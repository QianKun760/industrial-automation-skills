using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace XinjeTouchWin.McpServer;

public static class Program
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        WriteIndented = false
    };

    private static readonly JsonSerializerOptions PrettyJsonOpts = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        WriteIndented = true
    };

    public static int Main(string[] args)
    {
        var service = new TouchWinService();

        if (args.Length >= 2 && string.Equals(args[0], "cli", StringComparison.OrdinalIgnoreCase))
        {
            return RunCli(service, args);
        }

        RunMcpStdioLoop(service);
        return 0;
    }

    private static int RunCli(TouchWinService service, string[] args)
    {
        string toolName = args[1];
        string rawJson = "{}";
        if (args.Length >= 3)
        {
            string arg2 = args[2];
            if (arg2.StartsWith('@'))
                rawJson = File.ReadAllText(arg2[1..], Encoding.UTF8);
            else
                rawJson = arg2;
        }

        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            object result = DispatchTool(service, toolName, doc.RootElement);
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine(JsonSerializer.Serialize(result, PrettyJsonOpts));
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                ok = false,
                tool = toolName,
                error = ex.Message
            }, PrettyJsonOpts));
            return 1;
        }
    }

    private static object DispatchTool(TouchWinService service, string toolName, JsonElement toolArgs) =>
        toolName switch
        {
            "tw_doctor" => service.Doctor(toolArgs),
            "tw_list_panels" => service.ListPanels(toolArgs),
            "tw_create_project" => service.CreateProject(toolArgs),
            "tw_inspect_project" => service.InspectProject(toolArgs),
            "tw_upsert_screen" => service.UpsertScreen(toolArgs),
            "tw_delete_screen" => service.DeleteScreen(toolArgs),
            "tw_add_widgets" => service.AddWidgets(toolArgs),
            "tw_verify_project" => service.VerifyProject(toolArgs),
            "tw_build_project" => service.BuildProject(toolArgs),
            _ => throw new ArgumentException($"Unknown tool '{toolName}'.")
        };

    private static void RunMcpStdioLoop(TouchWinService service)
    {
        using Stream stdin = Console.OpenStandardInput();
        using Stream stdout = Console.OpenStandardOutput();

        while (true)
        {
            var (msg, useHeaderFraming) = ReadNextRpcMessage(stdin);
            if (msg == null)
                break;

            JsonNode? response = HandleRpcMessage(service, msg);
            if (response != null)
            {
                WriteRpcMessage(stdout, response, useHeaderFraming);
            }
        }
    }

    private static JsonNode? HandleRpcMessage(TouchWinService service, JsonDocument doc)
    {
        var root = doc.RootElement;
        string method = root.TryGetProperty("method", out var mProp) ? (mProp.GetString() ?? "") : "";
        bool hasId = root.TryGetProperty("id", out var idEl);

        if (!hasId)
            return null; // notification (e.g. notifications/initialized)

        JsonNode? idNode = JsonNode.Parse(idEl.GetRawText());

        try
        {
            switch (method)
            {
                case "initialize":
                {
                    string clientProto = "2024-11-05";
                    if (root.TryGetProperty("params", out var p) &&
                        p.TryGetProperty("protocolVersion", out var pv) &&
                        pv.ValueKind == JsonValueKind.String)
                    {
                        clientProto = pv.GetString() ?? clientProto;
                    }

                    return new JsonObject
                    {
                        ["jsonrpc"] = "2.0",
                        ["id"] = idNode,
                        ["result"] = new JsonObject
                        {
                            ["protocolVersion"] = clientProto,
                            ["capabilities"] = new JsonObject
                            {
                                ["tools"] = new JsonObject { ["listChanged"] = false }
                            },
                            ["serverInfo"] = new JsonObject
                            {
                                ["name"] = "xinje-touchwin-mcp",
                                ["version"] = "0.1.0"
                            }
                        }
                    };
                }

                case "ping":
                    return new JsonObject
                    {
                        ["jsonrpc"] = "2.0",
                        ["id"] = idNode,
                        ["result"] = new JsonObject()
                    };

                case "tools/list":
                    return new JsonObject
                    {
                        ["jsonrpc"] = "2.0",
                        ["id"] = idNode,
                        ["result"] = new JsonObject
                        {
                            ["tools"] = McpToolCatalog.BuildToolsList()
                        }
                    };

                case "tools/call":
                {
                    if (!root.TryGetProperty("params", out var p) || !p.TryGetProperty("name", out var nEl))
                        throw new ArgumentException("Missing params.name in tools/call.");

                    string toolName = nEl.GetString() ?? "";
                    JsonElement toolArgs;
                    using var emptyDoc = JsonDocument.Parse("{}");
                    toolArgs = (p.TryGetProperty("arguments", out var aEl) && aEl.ValueKind == JsonValueKind.Object)
                        ? aEl
                        : emptyDoc.RootElement;

                    try
                    {
                        object resObj = DispatchTool(service, toolName, toolArgs);
                        string resText = JsonSerializer.Serialize(resObj, PrettyJsonOpts);
                        return new JsonObject
                        {
                            ["jsonrpc"] = "2.0",
                            ["id"] = idNode,
                            ["result"] = new JsonObject
                            {
                                ["content"] = new JsonArray
                                {
                                    new JsonObject
                                    {
                                        ["type"] = "text",
                                        ["text"] = resText
                                    }
                                },
                                ["isError"] = false
                            }
                        };
                    }
                    catch (Exception toolEx)
                    {
                        string errText = JsonSerializer.Serialize(new
                        {
                            ok = false,
                            tool = toolName,
                            error = toolEx.Message
                        }, PrettyJsonOpts);

                        return new JsonObject
                        {
                            ["jsonrpc"] = "2.0",
                            ["id"] = idNode,
                            ["result"] = new JsonObject
                            {
                                ["content"] = new JsonArray
                                {
                                    new JsonObject
                                    {
                                        ["type"] = "text",
                                        ["text"] = errText
                                    }
                                },
                                ["isError"] = true
                            }
                        };
                    }
                }

                default:
                    return new JsonObject
                    {
                        ["jsonrpc"] = "2.0",
                        ["id"] = idNode,
                        ["error"] = new JsonObject
                        {
                            ["code"] = -32601,
                            ["message"] = $"Method not found: {method}"
                        }
                    };
            }
        }
        catch (Exception ex)
        {
            return new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = idNode,
                ["error"] = new JsonObject
                {
                    ["code"] = -32603,
                    ["message"] = ex.Message
                }
            };
        }
    }

    private static (JsonDocument? Doc, bool HeaderFraming) ReadNextRpcMessage(Stream stdin)
    {
        var lineBuf = new List<byte>(256);
        while (true)
        {
            int b = stdin.ReadByte();
            if (b < 0)
            {
                if (lineBuf.Count == 0)
                    return (null, false);
                string tail = Encoding.UTF8.GetString(lineBuf.ToArray()).Trim();
                return tail.Length > 0 ? (JsonDocument.Parse(tail), false) : (null, false);
            }

            if (b == '\n')
            {
                string line = Encoding.UTF8.GetString(lineBuf.ToArray()).Trim();
                lineBuf.Clear();
                if (line.Length == 0)
                    continue;

                if (line.StartsWith('{'))
                {
                    return (JsonDocument.Parse(line), false);
                }

                if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                {
                    int contentLen = int.Parse(line["Content-Length:".Length..].Trim());
                    // Consume remaining header lines until blank line
                    while (true)
                    {
                        string hdrLine = ReadAsciiLine(stdin);
                        if (hdrLine.Length == 0) break;
                    }
                    byte[] body = new byte[contentLen];
                    int read = 0;
                    while (read < contentLen)
                    {
                        int n = stdin.Read(body, read, contentLen - read);
                        if (n <= 0) throw new EndOfStreamException("Unexpected EOF reading MCP Content-Length body.");
                        read += n;
                    }
                    return (JsonDocument.Parse(body), true);
                }
            }
            else if (b != '\r')
            {
                lineBuf.Add((byte)b);
            }
        }
    }

    private static string ReadAsciiLine(Stream s)
    {
        var buf = new List<byte>(64);
        while (true)
        {
            int b = s.ReadByte();
            if (b < 0 || b == '\n') break;
            if (b != '\r') buf.Add((byte)b);
        }
        return Encoding.ASCII.GetString(buf.ToArray()).Trim();
    }

    private static void WriteRpcMessage(Stream stdout, JsonNode response, bool useHeaderFraming)
    {
        byte[] payload = Encoding.UTF8.GetBytes(response.ToJsonString(JsonOpts));
        if (useHeaderFraming)
        {
            byte[] hdr = Encoding.ASCII.GetBytes($"Content-Length: {payload.Length}\r\n\r\n");
            stdout.Write(hdr, 0, hdr.Length);
            stdout.Write(payload, 0, payload.Length);
        }
        else
        {
            stdout.Write(payload, 0, payload.Length);
            stdout.WriteByte((byte)'\n');
        }
        stdout.Flush();
    }
}
