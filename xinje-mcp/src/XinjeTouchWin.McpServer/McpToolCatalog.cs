using System.Text.Json.Nodes;

namespace XinjeTouchWin.McpServer;

public static class McpToolCatalog
{
    public static JsonArray BuildToolsList()
    {
        return new JsonArray
        {
            Tool(
                "tw_doctor",
                "Check local Xinje TouchWin HMI installation (TWinEx.exe, TD/TG/TM/TH panel templates, xinje_xd & xinje_xd_modbustcp PLC drivers) and zero-GUI engine readiness.",
                Obj(("touchWinDir", Str("Optional explicit path to Xinje TouchWin installation folder.")))
            ),
            Tool(
                "tw_list_panels",
                "List supported Xinje TouchWin HMI panel models (including TD -> TG60 hardware mapping for TD465/TD765/TD865/TD10, resolution, color depth, Ethernet support).",
                Obj(
                    ("filter", Str("Optional filter keyword (e.g. 'TD', 'TG765', '800x480', '480x272').")),
                    ("templatesOnly", Bool("Only return panel models with blank .txp templates installed (default true)."))
                )
            ),
            Tool(
                "tw_create_project",
                "Create a new Xinje TouchWin HMI project (.txp) headlessly with zero GUI, configuring TD/TG/TM screen model, RS232/RS485 (xinje_xd) & Ethernet Modbus TCP (xinje_xd_modbustcp) PLC communications, and multi-level password protection.",
                Obj(
                    ("projectPath", Str("Output .txp file path.")),
                    ("panelModel", Str("Panel model or TD hardware name (e.g. 'TD765', 'TG765', 'TD465', 'TG465', 'TM765', 'TGA63'). Default 'TD765' (800x480).")),
                    ("title", Str("Project title.")),
                    ("orientation", Str("'horizontal' (default) or 'vertical'.")),
                    ("plcProtocol", Str("'both' (default: COM1 xinje_xd + Ethernet xinje_xd_modbustcp), 'serial', or 'ethernet'.")),
                    ("plcBaudRate", Int("PLC serial port baud rate (default 19200).")),
                    ("plcStation", Int("PLC Modbus station number (default 1).")),
                    ("plcIp", Str("PLC IPv4 address for xinje_xd_modbustcp (default '192.168.6.6').")),
                    ("plcTcpPort", Int("PLC Modbus TCP port (default 502).")),
                    ("hmiIp", Str("Optional HMI static IPv4 address (e.g. '192.168.6.10').")),
                    ("adminPassword", Int("Optional Level-1 Admin numeric password (1..999999, e.g. 888888).")),
                    ("startupScreen", Int("Initial user screen number on boot (default 1)."))
                ),
                required: new[] { "projectPath" }
            ),
            Tool(
                "tw_inspect_project",
                "Inspect an existing Xinje TouchWin .txp project file (checksums, panel model, password settings, COM/Ethernet drivers, screens, widget counts, and bound PLC registers).",
                Obj(
                    ("projectPath", Str("Path to the .txp project file.")),
                    ("includeWidgets", Bool("Include per-widget text & PLC register bindings (default true)."))
                ),
                required: new[] { "projectPath" }
            ),
            Tool(
                "tw_upsert_screen",
                "Create or update a user screen (1..59999) in a .txp project and optionally add declarative HMI widgets.",
                Obj(
                    ("projectPath", Str("Path to the .txp project file.")),
                    ("screenNo", Int("User screen number (1..59999).")),
                    ("name", Str("Screen display name.")),
                    ("bgColor", Str("Screen background hex color (e.g. '#ECF0F4').")),
                    ("clearWidgets", Bool("Clear existing widgets on this screen before adding new ones (default false).")),
                    ("defaultPort", Str("'serial' (COM1 PLC port, default) or 'ethernet' (Modbus TCP).")),
                    ("widgets", Arr("Optional list of widget spec objects."))
                ),
                required: new[] { "projectPath", "screenNo" }
            ),
            Tool(
                "tw_delete_screen",
                "Delete a user screen by screenNo from a .txp project.",
                Obj(
                    ("projectPath", Str("Path to the .txp project file.")),
                    ("screenNo", Int("User screen number to delete (>= 1)."))
                ),
                required: new[] { "projectPath", "screenNo" }
            ),
            Tool(
                "tw_add_widgets",
                "Add declarative HMI widgets (rect, card, line, ellipse, label, numeric_display, numeric_input, string_display, string_input, write_button, bit_button, bit_lamp, multistate_text, nav_button) to a user screen.",
                Obj(
                    ("projectPath", Str("Path to the .txp project file.")),
                    ("screenNo", Int("Target user screen number (default 1).")),
                    ("replaceExisting", Bool("Replace existing widgets on the screen (default false).")),
                    ("defaultPort", Str("'serial' (COM1 PLC port) or 'ethernet' (Modbus TCP).")),
                    ("station", Int("PLC Modbus station ID (default 1).")),
                    ("widgets", Arr("Array of declarative widget objects."))
                ),
                required: new[] { "projectPath", "widgets" }
            ),
            Tool(
                "tw_verify_project",
                "Perform deep byte-level integrity, checksum (payload_sum32, tree_chk, stream_chk), and CUnit round-trip verification on a .txp file.",
                Obj(("projectPath", Str("Path to the .txp project file."))),
                required: new[] { "projectPath" }
            ),
            Tool(
                "tw_build_project",
                "Build a complete multi-screen Xinje TouchWin HMI .txp project from a single declarative JSON specification and automatically run byte-level verification.",
                Obj(
                    ("projectPath", Str("Output .txp file path.")),
                    ("panelModel", Str("Panel model or TD series name (e.g. 'TD765', 'TG765', 'TD465').")),
                    ("title", Str("Project title.")),
                    ("plcProtocol", Str("'both' (default), 'serial', or 'ethernet'.")),
                    ("defaultPort", Str("Default PLC port for widgets: 'serial' (COM1) or 'ethernet' (Modbus TCP).")),
                    ("plcBaudRate", Int("Serial baud rate (default 19200).")),
                    ("plcStation", Int("PLC station number (default 1).")),
                    ("plcIp", Str("PLC Ethernet IP (default '192.168.6.6').")),
                    ("plcTcpPort", Int("PLC Modbus TCP port (default 502).")),
                    ("hmiIp", Str("HMI Ethernet IP (default '192.168.6.10').")),
                    ("adminPassword", Int("Optional Level-1 Admin numeric password (e.g. 888888).")),
                    ("startupScreen", Int("Initial boot screen number (default 1).")),
                    ("screens", Arr("Array of screen objects: { screenNo, name, bgColor, widgets: [...] }."))
                ),
                required: new[] { "projectPath", "screens" }
            )
        };
    }

    private static JsonObject Tool(string name, string description, JsonObject properties, string[]? required = null)
    {
        var schema = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties
        };
        if (required is { Length: > 0 })
        {
            var reqArr = new JsonArray();
            foreach (string r in required) reqArr.Add(r);
            schema["required"] = reqArr;
        }
        return new JsonObject
        {
            ["name"] = name,
            ["description"] = description,
            ["inputSchema"] = schema
        };
    }

    private static JsonObject Obj(params (string Key, JsonNode Val)[] props)
    {
        var o = new JsonObject();
        foreach (var (k, v) in props) o[k] = v;
        return o;
    }

    private static JsonObject Str(string desc) => new() { ["type"] = "string", ["description"] = desc };
    private static JsonObject Int(string desc) => new() { ["type"] = "integer", ["description"] = desc };
    private static JsonObject Bool(string desc) => new() { ["type"] = "boolean", ["description"] = desc };
    private static JsonObject Arr(string desc) => new() { ["type"] = "array", ["description"] = desc, ["items"] = new JsonObject { ["type"] = "object" } };
}
