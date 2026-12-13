using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace XinjeXdp.McpServer;

public static class Program
{
    private static readonly JsonSerializerOptions WireJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };

    private static readonly JsonSerializerOptions PrettyJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver()
    };

    public static async Task<int> Main(string[] args)
    {
        Console.InputEncoding = new UTF8Encoding(false);
        Console.OutputEncoding = new UTF8Encoding(false);

        string? explicitXdpDir = null;
        string? explicitWorker = null;
        var positional = new List<string>();

        for (int i = 0; i < args.Length; i++)
        {
            if ((args[i] == "--xdp-dir" || args[i] == "-d") && i + 1 < args.Length)
                explicitXdpDir = args[++i];
            else if (args[i] == "--worker" && i + 1 < args.Length)
                explicitWorker = args[++i];
            else
                positional.Add(args[i]);
        }

        if (positional.Count > 0 && string.Equals(positional[0], "cli", StringComparison.OrdinalIgnoreCase))
        {
            return await RunCliAsync(positional.Skip(1).ToArray(), explicitXdpDir, explicitWorker);
        }

        if (positional.Count > 0 && (positional[0] == "--help" || positional[0] == "-h"))
        {
            PrintHelp();
            return 0;
        }

        // Default or "serve": run MCP JSON-RPC 2.0 stdio server
        using var worker = new WorkerClient(explicitXdpDir, explicitWorker);
        await RunMcpStdioLoopAsync(worker);
        return 0;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("xinje-xdppro-mcp - Zero-GUI Headless MCP Server for Xinje XDPPro PLC");
        Console.WriteLine("Usage:");
        Console.WriteLine("  xinje-xdppro-mcp [serve] [--xdp-dir <XDPProFolder>]");
        Console.WriteLine("  xinje-xdppro-mcp cli <tool_name> [json_args | @args_file.json] [--xdp-dir <XDPProFolder>]");
        Console.WriteLine("  xinje-xdppro-mcp cli list-tools");
    }

    private static async Task<int> RunCliAsync(string[] cliArgs, string? explicitXdpDir, string? explicitWorker)
    {
        if (cliArgs.Length == 0 || string.Equals(cliArgs[0], "list-tools", StringComparison.OrdinalIgnoreCase))
        {
            var list = McpToolCatalog.Tools.Select(t => new { t.Name, t.Description });
            Console.WriteLine(JsonSerializer.Serialize(list, PrettyJsonOptions));
            return 0;
        }

        string toolName = cliArgs[0];
        var tool = McpToolCatalog.FindTool(toolName);
        if (tool == null)
        {
            Console.Error.WriteLine($"Unknown tool '{toolName}'. Run `xinje-xdppro-mcp cli list-tools` to see available tools.");
            return 2;
        }

        string rawJson = "{}";
        if (cliArgs.Length >= 2)
        {
            string arg = cliArgs[1];
            if (arg.StartsWith('@'))
            {
                string filePath = arg[1..];
                rawJson = await File.ReadAllTextAsync(filePath, Encoding.UTF8);
            }
            else
            {
                rawJson = arg;
            }
        }

        using var argDoc = JsonDocument.Parse(rawJson);
        using var worker = new WorkerClient(explicitXdpDir, explicitWorker);
        JsonElement result = await worker.CallAsync(tool.Action, argDoc.RootElement);
        Console.WriteLine(JsonSerializer.Serialize(result, PrettyJsonOptions));

        bool ok = !result.TryGetProperty("ok", out var okProp) || okProp.ValueKind != JsonValueKind.False;
        return ok ? 0 : 1;
    }

    private enum FramingMode
    {
        NewlineJson,
        ContentLength
    }

    private static async Task RunMcpStdioLoopAsync(WorkerClient worker)
    {
        Stream inStream = Console.OpenStandardInput();
        Stream outStream = Console.OpenStandardOutput();
        var writeLock = new SemaphoreSlim(1, 1);

        while (true)
        {
            var (json, mode) = await ReadNextRpcMessageAsync(inStream);
            if (json == null)
                break;

            if (string.IsNullOrWhiteSpace(json))
                continue;

            JsonObject? response = await HandleJsonRpcAsync(json, worker);
            if (response != null)
            {
                await writeLock.WaitAsync();
                try
                {
                    await WriteRpcMessageAsync(outStream, response, mode);
                }
                finally
                {
                    writeLock.Release();
                }
            }
        }
    }

    private static async Task<(string? Json, FramingMode Mode)> ReadNextRpcMessageAsync(Stream stream)
    {
        var lineBytes = new List<byte>(256);
        var oneByte = new byte[1];

        while (true)
        {
            lineBytes.Clear();
            while (true)
            {
                int n = await stream.ReadAsync(oneByte.AsMemory(0, 1));
                if (n == 0)
                {
                    if (lineBytes.Count == 0)
                        return (null, FramingMode.NewlineJson);
                    break;
                }
                if (oneByte[0] == (byte)'\n')
                    break;
                lineBytes.Add(oneByte[0]);
            }

            string line = Encoding.UTF8.GetString(lineBytes.ToArray()).Trim('\r', ' ', '\t', '\uFEFF');
            if (line.Length == 0)
                continue;

            if (line.StartsWith('{'))
            {
                return (line, FramingMode.NewlineJson);
            }

            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
            {
                string lenPart = line["Content-Length:".Length..].Trim();
                if (!int.TryParse(lenPart, out int contentLength) || contentLength < 0)
                    continue;

                // Read remaining headers until empty line
                while (true)
                {
                    lineBytes.Clear();
                    while (true)
                    {
                        int n = await stream.ReadAsync(oneByte.AsMemory(0, 1));
                        if (n == 0 || oneByte[0] == (byte)'\n')
                            break;
                        lineBytes.Add(oneByte[0]);
                    }
                    string hdr = Encoding.UTF8.GetString(lineBytes.ToArray()).Trim('\r');
                    if (hdr.Length == 0)
                        break;
                }

                byte[] body = new byte[contentLength];
                int offset = 0;
                while (offset < contentLength)
                {
                    int read = await stream.ReadAsync(body.AsMemory(offset, contentLength - offset));
                    if (read == 0) break;
                    offset += read;
                }
                return (Encoding.UTF8.GetString(body, 0, offset), FramingMode.ContentLength);
            }
        }
    }

    private static async Task WriteRpcMessageAsync(Stream outStream, JsonObject payload, FramingMode mode)
    {
        string json = payload.ToJsonString(WireJsonOptions);
        byte[] bodyBytes = Encoding.UTF8.GetBytes(json);

        if (mode == FramingMode.ContentLength)
        {
            byte[] headerBytes = Encoding.ASCII.GetBytes($"Content-Length: {bodyBytes.Length}\r\n\r\n");
            await outStream.WriteAsync(headerBytes);
            await outStream.WriteAsync(bodyBytes);
        }
        else
        {
            await outStream.WriteAsync(bodyBytes);
            await outStream.WriteAsync(new byte[] { (byte)'\n' });
        }
        await outStream.FlushAsync();
    }

    private static async Task<JsonObject?> HandleJsonRpcAsync(string rawJson, WorkerClient worker)
    {
        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(rawJson);
        }
        catch (Exception ex)
        {
            return BuildError(null, -32700, "Parse error: " + ex.Message);
        }

        using (doc)
        {
            JsonElement root = doc.RootElement;
            bool hasId = root.TryGetProperty("id", out JsonElement idElem);
            JsonNode? idNode = hasId ? JsonNode.Parse(idElem.GetRawText()) : null;

            string method = root.TryGetProperty("method", out var mProp) ? mProp.GetString() ?? "" : "";

            // Notifications have no id and must not receive a response
            if (!hasId)
                return null;

            try
            {
                switch (method)
                {
                    case "initialize":
                    {
                        string clientProto = "2024-11-05";
                        if (root.TryGetProperty("params", out var initParams) &&
                            initParams.ValueKind == JsonValueKind.Object &&
                            initParams.TryGetProperty("protocolVersion", out var pv) &&
                            pv.ValueKind == JsonValueKind.String &&
                            !string.IsNullOrWhiteSpace(pv.GetString()))
                        {
                            clientProto = pv.GetString()!;
                        }

                        var res = new JsonObject
                        {
                            ["protocolVersion"] = clientProto,
                            ["capabilities"] = new JsonObject
                            {
                                ["tools"] = new JsonObject { ["listChanged"] = false }
                            },
                            ["serverInfo"] = new JsonObject
                            {
                                ["name"] = "xinje-xdppro-mcp",
                                ["version"] = "0.2.0"
                            },
                            ["instructions"] = "Zero-GUI headless MCP server for Xinje XDPPro PLCs (XD/XL/XG/XDH series). Creates, inspects, modifies, and natively compiles IEC STRUCTs, RETAIN Global Variables, C-language POUs (ARM GCC), Structured Text (ST) POUs (STToC + ARM GCC), and full multi-branch graphical MAIN Ladder logic (LD/OR/ORB/ANB/MPS/MPP/TMR) directly into ready-to-open .xdp project files."
                        };
                        return BuildResult(idNode, res);
                    }

                    case "ping":
                        return BuildResult(idNode, new JsonObject());

                    case "resources/list":
                        return BuildResult(idNode, new JsonObject { ["resources"] = new JsonArray() });

                    case "prompts/list":
                        return BuildResult(idNode, new JsonObject { ["prompts"] = new JsonArray() });

                    case "tools/list":
                    {
                        var toolsArray = new JsonArray();
                        foreach (var t in McpToolCatalog.Tools)
                        {
                            toolsArray.Add(new JsonObject
                            {
                                ["name"] = t.Name,
                                ["description"] = t.Description,
                                ["inputSchema"] = t.InputSchema.DeepClone()
                            });
                        }
                        return BuildResult(idNode, new JsonObject { ["tools"] = toolsArray });
                    }

                    case "tools/call":
                    {
                        if (!root.TryGetProperty("params", out var callParams) || callParams.ValueKind != JsonValueKind.Object)
                            return BuildError(idNode, -32602, "Missing params object for tools/call.");

                        string toolName = callParams.TryGetProperty("name", out var np) ? np.GetString() ?? "" : "";
                        var tool = McpToolCatalog.FindTool(toolName);
                        if (tool == null)
                            return BuildError(idNode, -32602, $"Unknown tool '{toolName}'.");

                        JsonElement toolArgs;
                        if (callParams.TryGetProperty("arguments", out var ap) && ap.ValueKind == JsonValueKind.Object)
                        {
                            toolArgs = ap;
                        }
                        else
                        {
                            using var emptyDoc = JsonDocument.Parse("{}");
                            toolArgs = emptyDoc.RootElement.Clone();
                        }

                        JsonElement workerRes = await worker.CallAsync(tool.Action, toolArgs);
                        bool isErr = workerRes.TryGetProperty("ok", out var okProp) && okProp.ValueKind == JsonValueKind.False;
                        string formattedText = JsonSerializer.Serialize(workerRes, PrettyJsonOptions);

                        var callResult = new JsonObject
                        {
                            ["content"] = new JsonArray
                            {
                                new JsonObject
                                {
                                    ["type"] = "text",
                                    ["text"] = formattedText
                                }
                            },
                            ["isError"] = isErr
                        };
                        return BuildResult(idNode, callResult);
                    }

                    default:
                        return BuildError(idNode, -32601, $"Method not found: {method}");
                }
            }
            catch (Exception ex)
            {
                var errContent = new JsonObject
                {
                    ["content"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["type"] = "text",
                            ["text"] = JsonSerializer.Serialize(new { ok = false, error = ex.Message }, PrettyJsonOptions)
                        }
                    },
                    ["isError"] = true
                };
                return BuildResult(idNode, errContent);
            }
        }
    }

    private static JsonObject BuildResult(JsonNode? id, JsonObject result) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["result"] = result
    };

    private static JsonObject BuildError(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["error"] = new JsonObject
        {
            ["code"] = code,
            ["message"] = message
        }
    };
}
