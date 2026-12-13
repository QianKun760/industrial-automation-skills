using System.Text.Json;
using System.Text.Json.Nodes;

namespace XinjeXdp.McpServer;

public static class McpToolCatalog
{
    public sealed record ToolDef(string Name, string Action, string Description, JsonObject InputSchema);

    public static readonly IReadOnlyList<ToolDef> Tools = BuildTools();

    public static ToolDef? FindTool(string name) =>
        Tools.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.Ordinal));

    private static IReadOnlyList<ToolDef> BuildTools()
    {
        return new List<ToolDef>
        {
            new(
                "xdp_doctor",
                "doctor",
                "Inspect the local Xinje XDPPro installation, headless zero-GUI engine readiness (MainWindowHandle == 0), loaded instruction count, 555-model PLC catalog count, and ARM GCC / Clang cross-compiler toolchains.",
                Schema(new JsonObject(), Array.Empty<string>())
            ),
            new(
                "xdp_list_models",
                "list_models",
                "Search and list supported Xinje PLC models in XDPPro (XD1/XD2/XD3/XD5/XDM/XDC/XDH/XL1/XL3/XL5/XLM/XG, etc.). Automatically normalizes hardware suffix variants such as 'XDH-60T4-E' -> 'XDH-60T4'. Set includeRegisters=true to inspect CPU architecture and register ranges (D, HD, M, HM, SD, SFD, X, Y) for the best match.",
                Schema(new JsonObject
                {
                    ["query"] = Prop("string", "Optional model name or keyword filter, e.g. 'XDH-60T4-E', 'XD5', 'XL5E'."),
                    ["series"] = Prop("string", "Optional series prefix filter, e.g. 'XDH', 'XD5', 'XD3'."),
                    ["limit"] = Prop("integer", "Maximum models to return (default 40, max 555)."),
                    ["includeRegisters"] = Prop("boolean", "If true, inspect CPU hardware arch and device register ranges for the top matched model.")
                }, Array.Empty<string>())
            ),
            new(
                "xdp_create_project",
                "create_project",
                "Create a new Xinje XDPPro (.xdp) project headlessly (zero GUI) for a target PLC model (e.g. 'XDH-60T4' or 'XDH-60T4-E', auto-normalized to XDPPro catalog model).",
                Schema(new JsonObject
                {
                    ["projectPath"] = Prop("string", "Absolute path for the output .xdp project file."),
                    ["model"] = Prop("string", "Target Xinje PLC model, e.g. 'XDH-60T4', 'XDH-60T4-E', 'XD5-32T4'."),
                    ["overwrite"] = Prop("boolean", "Overwrite existing .xdp file if present (default true).")
                }, new[] { "projectPath", "model" })
            ),
            new(
                "xdp_inspect_project",
                "inspect_project",
                "Headlessly open an existing .xdp project file and return its complete structured metadata: PLC model, CPU hardware arch, register ranges, user STRUCT definitions, Global Variable Tables (RETAIN flags, explicit register maps, anonymous HD allocations), IEC POUs (C/ST/LAD declarations and source code), MAIN Ladder IL instructions, and device register comments.",
                Schema(new JsonObject
                {
                    ["projectPath"] = Prop("string", "Absolute path to the .xdp project file to inspect.")
                }, new[] { "projectPath" })
            ),
            new(
                "xdp_upsert_structs",
                "upsert_structs",
                "Create or update IEC 61131-3 user STRUCT data types in an .xdp project headlessly. Provide either structured `structs` or raw `stCode` (`TYPE ... STRUCT ... END_STRUCT END_TYPE`). Note: Xinje IEC strings use parentheses `STRING(20)` (in C: `_STRING_20` with `.STR[21]`); `STRING[20]` is auto-normalized to `STRING(20)` in structured mode.",
                Schema(new JsonObject
                {
                    ["projectPath"] = Prop("string", "Absolute path to the .xdp project file."),
                    ["tableName"] = Prop("string", "Target user struct table name (default '用户数据类型表')."),
                    ["replaceAll"] = Prop("boolean", "If true, replace all existing structs in the target table; if false (default), merge by struct name."),
                    ["stCode"] = Prop("string", "Optional raw IEC ST TYPE...END_TYPE block."),
                    ["structs"] = new JsonObject
                    {
                        ["type"] = "array",
                        ["description"] = "Structured list of user STRUCT definitions.",
                        ["items"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["name"] = Prop("string", "Struct type name, e.g. 'BorrowRecord'."),
                                ["members"] = new JsonObject
                                {
                                    ["type"] = "array",
                                    ["items"] = new JsonObject
                                    {
                                        ["type"] = "object",
                                        ["properties"] = new JsonObject
                                        {
                                            ["name"] = Prop("string", "Field name, e.g. 'name'."),
                                            ["type"] = Prop("string", "IEC data type, e.g. 'BOOL', 'INT', 'DINT', 'REAL', 'STRING(20)', 'ARRAY[0..9] OF INT'."),
                                            ["comment"] = Prop("string", "Optional member comment.")
                                        },
                                        ["required"] = new JsonArray("name", "type")
                                    }
                                }
                            },
                            ["required"] = new JsonArray("name", "members")
                        }
                    }
                }, new[] { "projectPath" })
            ),
            new(
                "xdp_upsert_global_vars",
                "upsert_global_vars",
                "Create or update global variables in `全局变量表` of an .xdp project. Supports power-loss retentive variables (`keep: true` -> `VAR_GLOBAL RETAIN`, automatically allocated into hardware `HD`/`HM` retentive memory by XDPPro), explicit register mapping (`mapAddress: 'HD100'` -> `AT &HD100`), arrays of structs (`ARRAY[0..9] OF BorrowRecord`), and FunctionBlock instances.",
                Schema(new JsonObject
                {
                    ["projectPath"] = Prop("string", "Absolute path to the .xdp project file."),
                    ["replaceAll"] = Prop("boolean", "If true, replace all user global variables; if false (default), merge by variable name."),
                    ["stCode"] = Prop("string", "Optional raw IEC ST VAR_GLOBAL / VAR_GLOBAL RETAIN declaration block."),
                    ["variables"] = new JsonObject
                    {
                        ["type"] = "array",
                        ["description"] = "Structured list of global variables to add or update.",
                        ["items"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["name"] = Prop("string", "Global variable identifier, e.g. 'g_BorrowTable'."),
                                ["type"] = Prop("string", "IEC type, e.g. 'INT', 'DINT', 'STRING(24)', 'ARRAY[0..9] OF BorrowRecord', or an FB type name."),
                                ["keep"] = Prop("boolean", "Power-loss retentive (RETAIN / Keep). Default false."),
                                ["constant"] = Prop("boolean", "CONSTANT flag. Default false."),
                                ["mapAddress"] = Prop("string", "Optional explicit Xinje register address, e.g. 'HD100', 'D0', 'HM0', 'M0'."),
                                ["initialValue"] = Prop("string", "Optional initial value literal."),
                                ["comment"] = Prop("string", "Optional variable comment.")
                            },
                            ["required"] = new JsonArray("name", "type")
                        }
                    }
                }, new[] { "projectPath" })
            ),
            new(
                "xdp_upsert_c_pou",
                "upsert_c_pou",
                "Create or update an IEC C-language Function (`pouType='Function'`, entry `void <Name>(...)`) or FunctionBlock (`pouType='FunctionBlock'`, entry `void <Name>_BODY(<Name>* self)`), natively cross-compile it with XDPPro's ARM GCC toolchain, and save the .xdp project. Inside C code, `#define SysRegAddr_HD_D_HM_M` exposes `D[]`, `HD[]`, `M[]`, `HM[]`, `SD[]`, `SFD[]`, and all `VAR_GLOBAL` variables/structs are directly accessible by name (`_STRING_N` fields use `.STR`).",
                Schema(new JsonObject
                {
                    ["projectPath"] = Prop("string", "Absolute path to the .xdp project file."),
                    ["name"] = Prop("string", "POU name (valid C identifier), e.g. 'WarehouseStep' or 'WarehouseEngine'."),
                    ["pouType"] = Prop("string", "'Function' (0-arg `void Name()` callable directly in MAIN Ladder as `LD SM0 / Name`) or 'FunctionBlock' (`void Name_BODY(Name* self)`). Default 'FunctionBlock'."),
                    ["cCode"] = Prop("string", "Complete C source code for the POU (may include helper static/inline C functions above the entry function)."),
                    ["comment"] = Prop("string", "Optional POU description comment."),
                    ["allowSaveWithErrors"] = Prop("boolean", "Save .xdp even if C cross-compilation fails (default false)."),
                    ["parameters"] = new JsonObject
                    {
                        ["type"] = "array",
                        ["description"] = "Optional POU formal parameters (VAR_INPUT, VAR_OUTPUT, VAR_IN_OUT, VAR).",
                        ["items"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["name"] = Prop("string", "Parameter name."),
                                ["type"] = Prop("string", "IEC type, e.g. 'INT', 'DINT', 'BOOL'."),
                                ["classify"] = Prop("string", "'VAR_INPUT', 'VAR_OUTPUT', 'VAR_IN_OUT', or 'VAR' (default 'VAR_INPUT')."),
                                ["comment"] = Prop("string", "Optional parameter comment.")
                            },
                            ["required"] = new JsonArray("name", "type")
                        }
                    }
                }, new[] { "projectPath", "name", "cCode" })
            ),
            new(
                "xdp_upsert_st_pou",
                "upsert_st_pou",
                "Create or update an IEC 61131-3 Structured Text (ST) Function (`pouType='Function'`) or FunctionBlock (`pouType='FunctionBlock'`), translate it via XDPPro's native STToC compiler, cross-compile the generated C code via ARM GCC, and save the .xdp project. Returns line/column ST diagnostics if syntax or type checking fails.",
                Schema(new JsonObject
                {
                    ["projectPath"] = Prop("string", "Absolute path to the .xdp project file."),
                    ["name"] = Prop("string", "POU name (valid IEC identifier), e.g. 'CalcFlow' or 'FountainStageFB'."),
                    ["pouType"] = Prop("string", "'Function' or 'FunctionBlock' (default 'FunctionBlock')."),
                    ["stCode"] = Prop("string", "IEC 61131-3 Structured Text body statements (e.g. `IF enable THEN outVal := inVal * 2; END_IF;`)."),
                    ["comment"] = Prop("string", "Optional POU description comment."),
                    ["allowSaveWithErrors"] = Prop("boolean", "Save .xdp even if ST/ARM compilation fails (default false)."),
                    ["parameters"] = new JsonObject
                    {
                        ["type"] = "array",
                        ["description"] = "Optional POU formal parameters (VAR_INPUT, VAR_OUTPUT, VAR_IN_OUT, VAR).",
                        ["items"] = new JsonObject
                        {
                            ["type"] = "object",
                            ["properties"] = new JsonObject
                            {
                                ["name"] = Prop("string", "Parameter name."),
                                ["type"] = Prop("string", "IEC type, e.g. 'INT', 'DINT', 'BOOL', 'REAL'."),
                                ["classify"] = Prop("string", "'VAR_INPUT', 'VAR_OUTPUT', 'VAR_IN_OUT', or 'VAR' (default 'VAR_INPUT')."),
                                ["comment"] = Prop("string", "Optional parameter comment.")
                            },
                            ["required"] = new JsonArray("name", "type")
                        }
                    }
                }, new[] { "projectPath", "name", "stCode" })
            ),
            new(
                "xdp_delete_pou",
                "delete_pou",
                "Delete a user POU by name from an .xdp project and save.",
                Schema(new JsonObject
                {
                    ["projectPath"] = Prop("string", "Absolute path to the .xdp project file."),
                    ["name"] = Prop("string", "Name of the user POU to remove.")
                }, new[] { "projectPath", "name" })
            ),
            new(
                "xdp_read_ladder_il",
                "read_ladder_il",
                "Read the MAIN Ladder program (or named Ladder module) from an .xdp project as Xinje Instruction List (IL) text and graphical node coordinates.",
                Schema(new JsonObject
                {
                    ["projectPath"] = Prop("string", "Absolute path to the .xdp project file.")
                }, new[] { "projectPath" })
            ),
            new(
                "xdp_write_ladder_il",
                "write_ladder_il",
                "Write full Xinje Instruction List (IL) code into the MAIN graphical Ladder module (`梯形图`) of an .xdp project using XDPPro's native multi-branch IL-to-Ladder layout engine. Supports all 607 Xinje instructions and arbitrary parallel/series branch topologies (`LD`, `LDI`, `LDP`, `LDF`, `AND`, `ANI`, `OR`, `ORI`, `ORB`, `ANB`, `MPS`, `MRD`, `MPP`, `LD>=`, `LD<`, `TMR T0 K50 K100`, `CNT`, `MOV`, `OUT`, `SET`, `RST`, and C/ST POU calls). Note: 2-operand `TMR T0 K50` is auto-normalized to `TMR T0 K50 K100` (100ms timebase; use `K10` for 10ms or `K1` for 1ms).",
                Schema(new JsonObject
                {
                    ["projectPath"] = Prop("string", "Absolute path to the .xdp project file."),
                    ["ilCode"] = Prop("string", "Multi-line Xinje IL instructions (supports `OR`, `ORB`, `ANB`, `MPS/MRD/MPP`, `TMR`, `MOV`, POU calls).")
                }, new[] { "projectPath", "ilCode" })
            ),
            new(
                "xdp_set_comments",
                "set_comments",
                "Batch set device/register comments (e.g. D0, HD0, M0, HM0, X0, Y0) in an .xdp project.",
                Schema(new JsonObject
                {
                    ["projectPath"] = Prop("string", "Absolute path to the .xdp project file."),
                    ["comments"] = new JsonObject
                    {
                        ["type"] = "object",
                        ["description"] = "Map of register name -> comment text, e.g. {\"D0\": \"命令字\", \"HD100\": \"借用记录数\"}."
                    }
                }, new[] { "projectPath", "comments" })
            ),
            new(
                "xdp_compile_project",
                "compile_project",
                "Open an .xdp project headlessly and execute full native verification & cross-compilation across all user STRUCTs, Global Variable Tables, C POUs (ARM GCC), and MAIN Ladder logic, returning zero-error confirmation or detailed compiler diagnostics.",
                Schema(new JsonObject
                {
                    ["projectPath"] = Prop("string", "Absolute path to the .xdp project file.")
                }, new[] { "projectPath" })
            ),
            new(
                "xdp_build_project",
                "build_project",
                "Declarative one-shot builder: headlessly creates a Xinje .xdp project for `model`, defines `structs`, defines retentive/mapped `globalVars`, creates & natively compiles all `cPous` via ARM GCC, writes `mainLadderIl` into graphical MAIN Ladder, sets `comments`, saves the .xdp file, and performs a round-trip reopen verification.",
                Schema(new JsonObject
                {
                    ["projectPath"] = Prop("string", "Absolute path for the output .xdp project file."),
                    ["model"] = Prop("string", "Target Xinje PLC model, e.g. 'XDH-60T4' or 'XDH-60T4-E'."),
                    ["structs"] = new JsonObject { ["type"] = "array", ["description"] = "User STRUCT definitions (same format as xdp_upsert_structs)." },
                    ["structsStCode"] = Prop("string", "Optional raw IEC ST TYPE...END_TYPE block."),
                    ["globalVars"] = new JsonObject { ["type"] = "array", ["description"] = "Global variable definitions (same format as xdp_upsert_global_vars)." },
                    ["globalVarsStCode"] = Prop("string", "Optional raw IEC ST VAR_GLOBAL...END_VAR block."),
                    ["cPous"] = new JsonObject { ["type"] = "array", ["description"] = "List of C POUs (`{ name, pouType, parameters, cCode, comment }`)." },
                    ["stPous"] = new JsonObject { ["type"] = "array", ["description"] = "List of Structured Text (ST) POUs (`{ name, pouType, parameters, stCode, comment }`)." },
                    ["mainLadderIl"] = Prop("string", "Optional MAIN Ladder IL instructions (full multi-branch `OR`/`ORB`/`ANB`/`MPS`/`MPP`/`TMR` supported)."),
                    ["comments"] = new JsonObject { ["type"] = "object", ["description"] = "Optional map of register name -> comment." }
                }, new[] { "projectPath", "model" })
            )
        };
    }

    private static JsonObject Prop(string type, string description) => new()
    {
        ["type"] = type,
        ["description"] = description
    };

    private static JsonObject Schema(JsonObject properties, IEnumerable<string> required)
    {
        var reqArr = new JsonArray();
        foreach (string r in required) reqArr.Add(r);
        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = reqArr
        };
    }
}
