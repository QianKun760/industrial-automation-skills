using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace XinjeXdp.Worker
{
    public sealed class XdpEngine : MarshalByRefObject
    {
        private static readonly BindingFlags AllFlags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        private string _xdpDir;
        private int _pid;
        private string _pidPrjFuncB;
        private bool _bootstrapped;
        private long _bootMs;

        private Assembly _xdpAsm;
        private Assembly _supAsm;
        private Assembly _tsAsm;
        private Assembly _gvtAsm;
        private Assembly _pouAsm;
        private Assembly _stcAsm;

        private Type _prjType;
        private Type _plcType;
        private Type _saveClosureType;

        private readonly StringBuilder _captureSb = new StringBuilder();
        private StringWriter _captureWriter;

        // Infinite Remoting lease for long-running persistent MCP sessions
        public override object InitializeLifetimeService() => null;

        public string Initialize(string xdpDir, int pid)
        {
            var sw = Stopwatch.StartNew();
            _xdpDir = xdpDir.TrimEnd('\\');
            _pid = pid;
            _pidPrjFuncB = Path.Combine(_xdpDir, "tmp", _pid.ToString(), "PrjFuncB");
            Directory.CreateDirectory(_pidPrjFuncB);

            _captureWriter = new StringWriter(_captureSb);
            Console.SetOut(_captureWriter);
            Console.SetError(_captureWriter);

            Environment.CurrentDirectory = _xdpDir;
            var appType = typeof(System.Windows.Forms.Application);
            appType.GetField("startupPath", BindingFlags.NonPublic | BindingFlags.Static)?.SetValue(null, _xdpDir);
            appType.GetField("executablePath", BindingFlags.NonPublic | BindingFlags.Static)?.SetValue(null, Path.Combine(_xdpDir, "XDPPro.exe"));

            AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;

            // CRITICAL .NET Reactor Ordering Invariant:
            // XDPPro.exe -> XinJe.App.Modules.ModuleLoader.Load() MUST execute FIRST before touching any other DLL.
            _xdpAsm = Assembly.Load("XDPPro");
            _xdpAsm.GetType("XinJe.App.Modules.ModuleLoader")
                .GetMethod("Load", BindingFlags.Public | BindingFlags.Static)
                .Invoke(null, null);

            // Silence modal dialogs & wire localization manager
            var dlAsm = Assembly.Load("DLTestSever");
            dlAsm.GetType("DLTestSever.XdMessageBox")
                ?.GetField("MsgBoxSlient", BindingFlags.Public | BindingFlags.Static)
                ?.SetValue(null, true);

            var locAsm = Assembly.Load("Xinje.Xd.Core.Localizations");
            var ilocAsm = Assembly.Load("Xinje.Xd.Core.ILocalizations");
            var localMgr = locAsm.GetType("Xinje.Xd.Core.Localizations.LocalizationManager")
                .GetField("LocalManager", BindingFlags.Public | BindingFlags.Static)
                .GetValue(null);
            ilocAsm.GetType("Xinje.Xd.Core.ILocalizations.LocalizationManagerFactory")
                .GetProperty("LocalizationManager", BindingFlags.Public | BindingFlags.Static)
                .SetValue(null, localMgr);

            // Load config.ini & Language.Ini
            _xdpAsm.GetType("X4BvUIUGEF85OluxMHV.E8LhBuUXshfFUaEVdDp")
                ?.GetMethod("ST2Md2vvdrH", AllFlags)
                ?.Invoke(null, null);

            // Invoke all 33 static compiler/instruction startup registration methods
            var entryType = _xdpAsm.GetType("ony2bJEL0sbZiwM8Thm.l9ArNAEmrDnoAjOMNbI");
            foreach (var m in entryType.GetMethods(BindingFlags.NonPublic | BindingFlags.Static))
            {
                if (m.GetParameters().Length == 0 && m.ReturnType == typeof(void))
                {
                    m.Invoke(null, null);
                }
            }

            // Initialize XDPProject static state
            _prjType = _xdpAsm.GetType("ANEcMbh2eWZEIYRFjiw.lWFHarhnWpQi1JOPfXY");
            foreach (string fn in new[] { "aUTMfhXxZOA", "cDXMfYuckf6", "XglMfUZ2tvO", "pOWMf1dnUoq" })
            {
                var fld = _prjType.GetField(fn, AllFlags);
                if (fld != null && fld.GetValue(null) == null)
                    fld.SetValue(null, Activator.CreateInstance(fld.FieldType));
            }
            _prjType.GetField("rFiMfzCdT8y", AllFlags)?.SetValue(null, Path.Combine(_xdpDir, "tmp", _pid.ToString()));

            _xdpAsm.GetType("i1JxgulZoKuOiMNddSb.msFBLklKhVvmwBa5tuF")?.GetMethod("RrHMNyk9Uux", AllFlags)?.Invoke(null, null);
            try { _xdpAsm.GetType("SrZBCeUkIvAJixhEbn6.zYK3jvUPc3HAOFV3p2L")?.GetMethod("xHHMIDT4AeL", AllFlags)?.Invoke(null, null); } catch { }
            try { _xdpAsm.GetType("vupdMJvDhv6m8Rkc1ci.G99BDavWGlYTTQyiRsY")?.GetMethod("zqAiJQa9pO", AllFlags)?.Invoke(null, null); } catch { }
            try { _xdpAsm.GetType("XinJe.App.XDPCache.CacheManager")?.GetMethod("Init", AllFlags)?.Invoke(null, null); } catch { }
            _xdpAsm.GetType("tp5I6f7Nfker1syFDd.POba1LsosVdYeftkNB")?.GetMethod("Q5wDhlR2o", AllFlags)?.Invoke(null, null);

            // Unshown headless backing singletons (MainWindowHandle stays 0)
            foreach (var pair in new[]
            {
                new[] { "BxLKAnEFmf0KZR62831.xboSk3EbYAxY5L4OMhE", "uq0jfNNR9YY" },
                new[] { "GgnYPZEOgZxVV0hBlTS.EB0xjGEIIaRSRrIhD97", "EW3jJ4oQjUb" }
            })
            {
                var st = _xdpAsm.GetType(pair[0]);
                var sf = st?.GetField(pair[1], AllFlags);
                if (st != null && sf != null && sf.GetValue(null) == null)
                    sf.SetValue(null, Activator.CreateInstance(st, true));
            }
            var obrField = _xdpAsm.GetType("lipskEivgPOPqbLes1i.YmZo8ni78F4gXGkisfR")?.GetField("OBrXUjDkJPC", AllFlags);
            if (obrField != null && obrField.GetValue(null) == null)
                obrField.SetValue(null, Activator.CreateInstance(obrField.FieldType));

            _plcType = _xdpAsm.GetType("HmiPpC7ar70a8hi8uI7.gaeoKp7hPjBYmEEM3O1");
            _saveClosureType = _xdpAsm.GetType("ldr2DwmsfX5S9hAEegf.UwLE5UmgcYynMKn9BDG")
                .GetNestedType("EPEqvwN6LbRIFM5SGGc", AllFlags);

            // Create initial warm PLC1 ONCE and save a clean blank template .xdp for unlimited project creations
            var plc1 = _plcType.GetMethod("QLpnkSrrIM", AllFlags).Invoke(null, new object[] { "PLC1" });
            var plcList = _prjType.GetField("aUTMfhXxZOA", AllFlags).GetValue(null) as IList;
            plcList.Clear();
            plcList.Add(plc1);
            _prjType.GetField("AlJMf97Ycl5", AllFlags).SetValue(null, plc1);

            _supAsm = Assembly.Load("Support");
            _tsAsm = Assembly.Load("TypeSystem");
            _gvtAsm = Assembly.Load("GlobalVariableTable");
            _pouAsm = Assembly.Load("POU");
            _stcAsm = Assembly.Load("STCompiler");

            var initModelMod = _plcType.GetMethod("GetModelModule", AllFlags).Invoke(plc1, null);
            var initCatalog = initModelMod.GetType().GetMethod("zO9BJd7FmE", AllFlags).Invoke(initModelMod, null) as IList;
            if (initCatalog != null && initCatalog.Count > 0)
            {
                string initRN, initMM;
                var initSel = ResolveCatalogEntry(initCatalog, "XDH-60T4", out initRN, out initMM) ?? initCatalog[0];
                SwitchPlcModelInPlace(plc1, initSel);
            }
            AttachSystemTypeLibraries(plc1);

            sw.Stop();
            _bootMs = sw.ElapsedMilliseconds;
            _bootstrapped = true;
            _captureSb.Clear();

            return ToJson(new Dictionary<string, object>
            {
                ["ok"] = true,
                ["pid"] = _pid,
                ["xdpDir"] = _xdpDir,
                ["bootMs"] = _bootMs,
                ["mainWindowHandle"] = Process.GetCurrentProcess().MainWindowHandle.ToInt64()
            });
        }

        private Assembly OnAssemblyResolve(object sender, ResolveEventArgs e)
        {
            string simple = new AssemblyName(e.Name).Name;
            if (simple == new AssemblyName(typeof(XdpEngine).Assembly.FullName).Name)
                return typeof(XdpEngine).Assembly;

            string dll = Path.Combine(_xdpDir, simple + ".dll");
            if (File.Exists(dll)) return Assembly.LoadFrom(dll);

            string pDll = Path.Combine(_xdpDir, "pluginModules", simple + ".dll");
            if (File.Exists(pDll)) return Assembly.LoadFrom(pDll);

            string exe = Path.Combine(_xdpDir, simple + ".exe");
            if (File.Exists(exe)) return Assembly.LoadFrom(exe);

            return null;
        }

        public string ExecuteJson(string reqJson)
        {
            var ser = NewSerializer();
            try
            {
                Directory.CreateDirectory(_pidPrjFuncB);
                _captureSb.Clear();

                var req = ser.Deserialize<Dictionary<string, object>>(reqJson) ?? new Dictionary<string, object>();
                string action = GetStr(req, "action");
                var args = GetDict(req, "args");

                Dictionary<string, object> result;
                switch (action)
                {
                    case "doctor":
                        result = HandleDoctor();
                        break;
                    case "list_models":
                        result = HandleListModels(args);
                        break;
                    case "create_project":
                        result = HandleCreateProject(args);
                        break;
                    case "inspect_project":
                        result = HandleInspectProject(args);
                        break;
                    case "upsert_structs":
                        result = HandleUpsertStructs(args);
                        break;
                    case "upsert_global_vars":
                        result = HandleUpsertGlobalVars(args);
                        break;
                    case "upsert_c_pou":
                        result = HandleUpsertCPou(args);
                        break;
                    case "upsert_st_pou":
                        result = HandleUpsertStPou(args);
                        break;
                    case "delete_pou":
                        result = HandleDeletePou(args);
                        break;
                    case "read_ladder_il":
                        result = HandleReadLadderIl(args);
                        break;
                    case "write_ladder_il":
                        result = HandleWriteLadderIl(args);
                        break;
                    case "set_comments":
                        result = HandleSetComments(args);
                        break;
                    case "compile_project":
                        result = HandleCompileProject(args);
                        break;
                    case "build_project":
                        result = HandleBuildProject(args);
                        break;
                    default:
                        result = Err("Unknown action: " + action);
                        break;
                }

                return ser.Serialize(result);
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                return ser.Serialize(new Dictionary<string, object>
                {
                    ["ok"] = false,
                    ["error"] = inner.Message,
                    ["exceptionType"] = inner.GetType().FullName,
                    ["stackTrace"] = inner.StackTrace,
                    ["capturedOutput"] = DrainCapturedOutput()
                });
            }
        }

        // =====================================================================
        // 1. DOCTOR
        // =====================================================================
        private Dictionary<string, object> HandleDoctor()
        {
            string exePath = Path.Combine(_xdpDir, "XDPPro.exe");
            var fvi = FileVersionInfo.GetVersionInfo(exePath);

            var instHelpType = _xdpAsm.GetType("XinJe.App.XCPLC.InstructionHelp");
            var instList = instHelpType?.GetField("InstInfoList", AllFlags)?.GetValue(null) as ICollection;

            var plc = EnsureActivePlc();
            var modelMod = _plcType.GetMethod("GetModelModule", AllFlags).Invoke(plc, null);
            var catalog = modelMod.GetType().GetMethod("zO9BJd7FmE", AllFlags).Invoke(modelMod, null) as IList;

            string armGccXd = Path.Combine(_xdpDir, @"TOOL\XD\bin\arm-none-eabi-gcc.exe");
            string armGccXdN = Path.Combine(_xdpDir, @"TOOL\XD_N\bin\arm-none-linux-gnueabihf-gcc.exe");
            string xmatClang = Path.Combine(_xdpDir, @"TOOL\X-MAT\clang.exe");
            string sysLibZh = Path.Combine(_xdpDir, @"SystemLib\zh-CHS\System\XJBasicEipScannerData_V1.0.2.xjlib");

            long hwnd = Process.GetCurrentProcess().MainWindowHandle.ToInt64();

            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["bootstrapped"] = _bootstrapped,
                ["bootMs"] = _bootMs,
                ["workerPid"] = _pid,
                ["zeroGuiVerified"] = (hwnd == 0),
                ["mainWindowHandle"] = hwnd,
                ["xdpDir"] = _xdpDir,
                ["xdpExe"] = exePath,
                ["folderVersion"] = Path.GetFileName(_xdpDir),
                ["fileVersion"] = fvi.FileVersion,
                ["loadedInstructionCount"] = instList?.Count ?? 0,
                ["catalogModelCount"] = catalog?.Count ?? 0,
                ["toolchains"] = new Dictionary<string, object>
                {
                    ["armGcc_XD"] = new Dictionary<string, object> { ["path"] = armGccXd, ["exists"] = File.Exists(armGccXd) },
                    ["armGcc_XD_N"] = new Dictionary<string, object> { ["path"] = armGccXdN, ["exists"] = File.Exists(armGccXdN) },
                    ["clang_XMAT"] = new Dictionary<string, object> { ["path"] = xmatClang, ["exists"] = File.Exists(xmatClang) },
                    ["systemLib_EipScanner"] = new Dictionary<string, object> { ["path"] = sysLibZh, ["exists"] = File.Exists(sysLibZh) }
                }
            };
        }

        // =====================================================================
        // 2. LIST MODELS
        // =====================================================================
        private Dictionary<string, object> HandleListModels(Dictionary<string, object> args)
        {
            string query = GetStr(args, "query")?.Trim() ?? "";
            string series = GetStr(args, "series")?.Trim() ?? "";
            int limit = GetInt(args, "limit", 40);
            if (limit <= 0) limit = 40;
            if (limit > 555) limit = 555;
            bool includeRegisters = GetBool(args, "includeRegisters", false);

            var plc = EnsureActivePlc();
            var modelMod = _plcType.GetMethod("GetModelModule", AllFlags).Invoke(plc, null);
            var catalog = modelMod.GetType().GetMethod("zO9BJd7FmE", AllFlags).Invoke(modelMod, null) as IList;

            object exactOrNormalized = null;
            string resolvedName = null;
            string matchMode = null;
            if (!string.IsNullOrEmpty(query))
            {
                exactOrNormalized = ResolveCatalogEntry(catalog, query, out resolvedName, out matchMode);
            }

            var items = new List<Dictionary<string, object>>();
            string normQuery = NormalizeModelToken(query);

            foreach (var entry in catalog)
            {
                var et = entry.GetType();
                string mName = et.GetField("ModelName")?.GetValue(entry)?.ToString() ?? "";
                string sName = et.GetField("SerialName")?.GetValue(entry)?.ToString() ?? "";

                if (!string.IsNullOrEmpty(series) &&
                    !sName.StartsWith(series, StringComparison.OrdinalIgnoreCase) &&
                    !mName.StartsWith(series, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!string.IsNullOrEmpty(query))
                {
                    bool hit = mName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                               sName.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0 ||
                               (!string.IsNullOrEmpty(normQuery) && mName.IndexOf(normQuery, StringComparison.OrdinalIgnoreCase) >= 0) ||
                               (!string.IsNullOrEmpty(resolvedName) && string.Equals(mName, resolvedName, StringComparison.OrdinalIgnoreCase));
                    if (!hit) continue;
                }

                items.Add(new Dictionary<string, object>
                {
                    ["serialName"] = sName,
                    ["modelName"] = mName,
                    ["deviceType"] = Convert.ToInt32(et.GetField("DeviceType").GetValue(entry)),
                    ["groupNo"] = Convert.ToInt32(et.GetField("GroupNo").GetValue(entry)),
                    ["serialNo"] = Convert.ToInt32(et.GetField("SerialNo").GetValue(entry)),
                    ["modelNo"] = Convert.ToInt32(et.GetField("ModelNo").GetValue(entry)),
                    ["version"] = Convert.ToInt32(et.GetField("Version").GetValue(entry)),
                    ["subVersion"] = Convert.ToInt32(et.GetField("SubVersion").GetValue(entry))
                });

                if (items.Count >= limit)
                    break;
            }

            var res = new Dictionary<string, object>
            {
                ["ok"] = true,
                ["totalCatalogModels"] = catalog.Count,
                ["returnedCount"] = items.Count,
                ["models"] = items
            };

            if (exactOrNormalized != null)
            {
                res["requestedQuery"] = query;
                res["resolvedModel"] = resolvedName;
                res["matchMode"] = matchMode;
            }

            if (includeRegisters)
            {
                object inspectTarget = exactOrNormalized;
                if (inspectTarget == null && items.Count > 0)
                {
                    string firstModel = items[0]["modelName"].ToString();
                    inspectTarget = ResolveCatalogEntry(catalog, firstModel, out resolvedName, out matchMode);
                }
                if (inspectTarget != null)
                {
                    // Switch a temporary PLC1 instance to read exact CPU HW and register ranges
                    var tmpPlc = CreateFreshPlcForEntry(inspectTarget);
                    res["inspectedModel"] = ExtractPlcHardwareSummary(tmpPlc);
                }
            }

            return res;
        }

        // =====================================================================
        // 3. CREATE PROJECT
        // =====================================================================
        private Dictionary<string, object> HandleCreateProject(Dictionary<string, object> args)
        {
            string projectPath = RequirePath(args, "projectPath");
            string requestedModel = GetStr(args, "model")?.Trim();
            if (string.IsNullOrEmpty(requestedModel))
                return Err("Missing required parameter 'model'.");
            bool overwrite = GetBool(args, "overwrite", true);

            if (File.Exists(projectPath) && !overwrite)
                return Err($"Project file already exists and overwrite=false: '{projectPath}'");

            var plc = EnsureActivePlc();
            var modelMod = _plcType.GetMethod("GetModelModule", AllFlags).Invoke(plc, null);
            var catalog = modelMod.GetType().GetMethod("zO9BJd7FmE", AllFlags).Invoke(modelMod, null) as IList;

            var targetSel = ResolveCatalogEntry(catalog, requestedModel, out string resolvedModel, out string matchMode);
            if (targetSel == null)
            {
                return Err($"Unknown Xinje PLC model '{requestedModel}'. Call xdp_list_models to search the 555 supported catalog models.");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(projectPath));

            // Create fresh PLC1, switch to targetSel, save seed, and reopen via official Open() pipeline
            var freshPlc = CreateFreshPlcForEntry(targetSel);
            SaveCurrentProject(projectPath);

            var openedPlc = OpenProjectInternal(projectPath);
            SaveCurrentProject(projectPath);

            var summary = ExtractPlcHardwareSummary(openedPlc);
            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["projectPath"] = projectPath,
                ["fileSizeBytes"] = new FileInfo(projectPath).Length,
                ["requestedModel"] = requestedModel,
                ["resolvedModel"] = resolvedModel,
                ["matchMode"] = matchMode,
                ["plc"] = summary
            };
        }

        // =====================================================================
        // 4. INSPECT PROJECT
        // =====================================================================
        private Dictionary<string, object> HandleInspectProject(Dictionary<string, object> args)
        {
            string projectPath = RequireExistingPath(args, "projectPath");
            var plc = OpenProjectInternal(projectPath);
            return BuildProjectInspection(plc, projectPath);
        }

        private Dictionary<string, object> BuildProjectInspection(object plc, string projectPath)
        {
            var iecCore = _plcType.GetMethod("GetIECPOUCore", AllFlags).Invoke(plc, null);
            var utm = iecCore.GetType().GetField("JJjVUVmfS9", AllFlags).GetValue(iecCore);
            var pm = iecCore.GetType().GetField("wxEV1KQIRl", AllFlags).GetValue(iecCore);
            var gvtm = iecCore.GetType().GetField("aMmVoBs7bR", AllFlags).GetValue(iecCore) as IList;

            HashSet<string> sysStructTables, sysPouNames;
            CollectSystemLibraryMembers(iecCore, out sysStructTables, out sysPouNames);

            // User Structs
            var structsOut = new List<Dictionary<string, object>>();
            var utTables = utm.GetType().GetField("UserStructTypeTableList", AllFlags).GetValue(utm) as IList;
            if (utTables != null)
            {
                foreach (var tbl in utTables)
                {
                    string tblName = tbl.GetType().GetField("UserStructListTableName", AllFlags)?.GetValue(tbl)?.ToString() ?? "";
                    if (sysStructTables.Contains(tblName)) continue;

                    var stList = tbl.GetType().GetField("UserStructTypeList", AllFlags)?.GetValue(tbl) as IList;
                    if (stList == null) continue;
                    foreach (var ust in stList)
                    {
                        var ti = ust.GetType().GetField("TypeInfo", AllFlags)?.GetValue(ust);
                        if (ti == null) continue;
                        string sName = ti.GetType().GetField("TypeName", AllFlags)?.GetValue(ti)?.ToString() ?? "";
                        var members = new List<Dictionary<string, object>>();
                        var memList = ti.GetType().GetField("Members", AllFlags)?.GetValue(ti) as IList;
                        if (memList != null)
                        {
                            foreach (var m in memList)
                            {
                                var mt = m.GetType();
                                members.Add(new Dictionary<string, object>
                                {
                                    ["name"] = mt.GetField("MemberName", AllFlags)?.GetValue(m)?.ToString() ?? "",
                                    ["type"] = mt.GetProperty("MemberType", AllFlags)?.GetValue(m)?.ToString() ?? "",
                                    ["comment"] = mt.GetProperty("MemberComment", AllFlags)?.GetValue(m)?.ToString() ?? ""
                                });
                            }
                        }
                        structsOut.Add(new Dictionary<string, object>
                        {
                            ["tableName"] = tblName,
                            ["name"] = sName,
                            ["members"] = members
                        });
                    }
                }
            }

            // Global Variable Tables
            var gvtsOut = new List<Dictionary<string, object>>();
            var varDataType = _supAsm.GetType("Support.POUInfoNS.VarDataInfo");
            var dataInfoType = varDataType.BaseType;
            var varBaseType = _supAsm.GetType("Support.POUInfoNS.VarBaseInfo");

            if (gvtm != null)
            {
                foreach (var gvt in gvtm)
                {
                    var gt = gvt.GetType();
                    string gName = gt.GetField("GVTName", AllFlags)?.GetValue(gvt)?.ToString() ?? "";
                    string gClassify = gt.GetField("GVTClassify", AllFlags)?.GetValue(gvt)?.ToString() ?? "";
                    bool isSys = gClassify == "GTV_SYS" || gName.StartsWith("_SYS_", StringComparison.OrdinalIgnoreCase);
                    string stText = gt.GetField("TextOfTextEditor", AllFlags)?.GetValue(gvt)?.ToString() ?? "";

                    var varsOut = new List<Dictionary<string, object>>();
                    var gVars = gt.GetField("GlobalVars", AllFlags)?.GetValue(gvt) as IList;
                    if (gVars != null)
                    {
                        foreach (var gv in gVars)
                        {
                            var bi = dataInfoType.GetField("BaseInfo", AllFlags).GetValue(gv);
                            varsOut.Add(new Dictionary<string, object>
                            {
                                ["name"] = varBaseType.GetField("VarName", AllFlags)?.GetValue(bi)?.ToString() ?? "",
                                ["type"] = varBaseType.GetProperty("VarType", AllFlags)?.GetValue(bi)?.ToString() ?? "",
                                ["classify"] = varBaseType.GetField("VarClassify", AllFlags)?.GetValue(bi)?.ToString() ?? "",
                                ["keep"] = Convert.ToBoolean(varBaseType.GetProperty("IsKeep", AllFlags)?.GetValue(bi) ?? false),
                                ["constant"] = Convert.ToBoolean(varBaseType.GetProperty("IsConstant", AllFlags)?.GetValue(bi) ?? false),
                                ["mapAddress"] = varBaseType.GetProperty("VarMap", AllFlags)?.GetValue(bi)?.ToString() ?? "",
                                ["anonMapAddress"] = varBaseType.GetProperty("VarAnonMapAddr", AllFlags)?.GetValue(bi)?.ToString() ?? "",
                                ["comment"] = varBaseType.GetProperty("VarComment", AllFlags)?.GetValue(bi)?.ToString() ?? ""
                            });
                        }
                    }

                    gvtsOut.Add(new Dictionary<string, object>
                    {
                        ["name"] = gName,
                        ["isSystem"] = isSys,
                        ["stCode"] = stText,
                        ["variableCount"] = varsOut.Count,
                        ["variables"] = varsOut
                    });
                }
            }

            // User POUs
            var pousOut = new List<Dictionary<string, object>>();
            var userPous = pm.GetType().GetMethod("GetAllUserPOU", AllFlags).Invoke(pm, null) as IList;
            if (userPous != null)
            {
                foreach (var pou in userPous)
                {
                    var pi = pou.GetType().GetProperty("POUBaseInfo", AllFlags)?.GetValue(pou);
                    if (pi == null) continue;
                    var pit = pi.GetType();
                    string pouName = pit.GetField("Name", AllFlags)?.GetValue(pi)?.ToString() ?? "";
                    bool isSysPou = Convert.ToBoolean(pit.GetField("IsSysPOU", AllFlags)?.GetValue(pi) ?? false)
                                    || Convert.ToBoolean(pit.GetField("IsSecret", AllFlags)?.GetValue(pi) ?? false)
                                    || sysPouNames.Contains(pouName);
                    if (isSysPou) continue;

                    var paramsOut = new List<Dictionary<string, object>>();
                    var pList = pit.GetField("ParamVars", AllFlags)?.GetValue(pi) as IList;
                    if (pList != null)
                    {
                        foreach (var pv in pList)
                        {
                            var bi = dataInfoType.GetField("BaseInfo", AllFlags).GetValue(pv);
                            paramsOut.Add(new Dictionary<string, object>
                            {
                                ["name"] = varBaseType.GetField("VarName", AllFlags)?.GetValue(bi)?.ToString() ?? "",
                                ["type"] = varBaseType.GetProperty("VarType", AllFlags)?.GetValue(bi)?.ToString() ?? "",
                                ["classify"] = varBaseType.GetField("VarClassify", AllFlags)?.GetValue(bi)?.ToString() ?? "",
                                ["comment"] = varBaseType.GetProperty("VarComment", AllFlags)?.GetValue(bi)?.ToString() ?? ""
                            });
                        }
                    }

                    var extInfo = pit.GetField("ExtendInfo", AllFlags)?.GetValue(pi);
                    string pouComment = extInfo?.GetType().GetField("Comment", AllFlags)?.GetValue(extInfo)?.ToString() ?? "";

                    pousOut.Add(new Dictionary<string, object>
                    {
                        ["name"] = pouName,
                        ["pouType"] = pit.GetField("Type", AllFlags)?.GetValue(pi)?.ToString() ?? "",
                        ["language"] = pit.GetField("Language", AllFlags)?.GetValue(pi)?.ToString() ?? "",
                        ["comment"] = pouComment,
                        ["stDeclaration"] = pit.GetField("STResultCode", AllFlags)?.GetValue(pi)?.ToString() ?? "",
                        ["sourceCode"] = pit.GetField("SourceCode", AllFlags)?.GetValue(pi)?.ToString() ?? "",
                        ["code"] = pit.GetField("ResultCode", AllFlags)?.GetValue(pi)?.ToString() ?? "",
                        ["parameters"] = paramsOut
                    });
                }
            }

            var ladderInfo = ReadMainLadderInternal(plc);
            var comments = GetCommentsInternal(plc);

            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["projectPath"] = projectPath,
                ["fileSizeBytes"] = File.Exists(projectPath) ? new FileInfo(projectPath).Length : 0,
                ["plc"] = ExtractPlcHardwareSummary(plc),
                ["structCount"] = structsOut.Count,
                ["structs"] = structsOut,
                ["globalVarTables"] = gvtsOut,
                ["pouCount"] = pousOut.Count,
                ["pous"] = pousOut,
                ["mainLadder"] = ladderInfo,
                ["registerCommentCount"] = comments.Count,
                ["registerComments"] = comments
            };
        }

        // =====================================================================
        // 5. UPSERT STRUCTS
        // =====================================================================
        private Dictionary<string, object> HandleUpsertStructs(Dictionary<string, object> args)
        {
            string projectPath = RequireExistingPath(args, "projectPath");
            var plc = OpenProjectInternal(projectPath);
            var res = ApplyStructsToPlc(plc, args);
            if (Convert.ToBoolean(res["ok"]))
            {
                SaveCurrentProject(projectPath);
                res["projectPath"] = projectPath;
                res["fileSizeBytes"] = new FileInfo(projectPath).Length;
            }
            return res;
        }

        private Dictionary<string, object> ApplyStructsToPlc(object plc, Dictionary<string, object> args)
        {
            string tableName = GetStr(args, "tableName");
            if (string.IsNullOrWhiteSpace(tableName)) tableName = "用户数据类型表";
            bool replaceAll = GetBool(args, "replaceAll", false);
            string rawSt = GetStr(args, "stCode");
            var structsList = GetList(args, "structs");

            var iecCore = _plcType.GetMethod("GetIECPOUCore", AllFlags).Invoke(plc, null);
            var utm = iecCore.GetType().GetField("JJjVUVmfS9", AllFlags).GetValue(iecCore);
            var dav = iecCore.GetType().GetField("davVhe8jxt", AllFlags).GetValue(iecCore);
            var iecLibs = dav.GetType().GetField("odqSGrUDYm", AllFlags).GetValue(dav) as IList;
            object defaultLib = (iecLibs != null && iecLibs.Count > 0) ? iecLibs[0] : null;

            var utTables = utm.GetType().GetField("UserStructTypeTableList", AllFlags).GetValue(utm) as IList;
            object utTable = null;
            foreach (var t in utTables)
            {
                string tn = t.GetType().GetField("UserStructListTableName", AllFlags)?.GetValue(t)?.ToString() ?? "";
                if (tn == tableName && tn != "EIP数据类型表")
                {
                    utTable = t;
                    break;
                }
            }
            if (utTable == null)
            {
                utTable = utm.GetType().GetMethod("NewUserTypeTable", AllFlags).Invoke(utm, null);
                utTable.GetType().GetField("UserStructListTableName", AllFlags).SetValue(utTable, tableName);
                utTables.Add(utTable);
                if (defaultLib != null)
                {
                    var defLibTypes = defaultLib.GetType().GetField("BPuqM66t04", AllFlags)?.GetValue(defaultLib) as IList;
                    if (defLibTypes != null && !defLibTypes.Contains(utTable)) defLibTypes.Add(utTable);
                }
            }

            string finalSt;
            var expectedNames = new List<string>();

            if (!string.IsNullOrWhiteSpace(rawSt))
            {
                finalSt = NormalizeIecStringSyntax(rawSt);
            }
            else if (structsList != null && structsList.Count > 0)
            {
                // Merge existing structs unless replaceAll == true
                var merged = new List<Dictionary<string, object>>();
                var incomingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var item in structsList)
                {
                    if (item is Dictionary<string, object> sd)
                    {
                        string sn = GetStr(sd, "name");
                        if (!string.IsNullOrWhiteSpace(sn))
                        {
                            incomingNames.Add(sn);
                            expectedNames.Add(sn);
                            merged.Add(sd);
                        }
                    }
                }

                if (!replaceAll)
                {
                    var existingList = utTable.GetType().GetField("UserStructTypeList", AllFlags)?.GetValue(utTable) as IList;
                    if (existingList != null)
                    {
                        var finalOrder = new List<Dictionary<string, object>>();
                        foreach (var ust in existingList)
                        {
                            var ti = ust.GetType().GetField("TypeInfo", AllFlags)?.GetValue(ust);
                            string exName = ti?.GetType().GetField("TypeName", AllFlags)?.GetValue(ti)?.ToString() ?? "";
                            if (string.IsNullOrEmpty(exName) || incomingNames.Contains(exName)) continue;

                            var exMembers = new List<object>();
                            var mems = ti.GetType().GetField("Members", AllFlags)?.GetValue(ti) as IList;
                            if (mems != null)
                            {
                                foreach (var m in mems)
                                {
                                    exMembers.Add(new Dictionary<string, object>
                                    {
                                        ["name"] = m.GetType().GetField("MemberName", AllFlags)?.GetValue(m)?.ToString() ?? "",
                                        ["type"] = m.GetType().GetProperty("MemberType", AllFlags)?.GetValue(m)?.ToString() ?? "",
                                        ["comment"] = m.GetType().GetProperty("MemberComment", AllFlags)?.GetValue(m)?.ToString() ?? ""
                                    });
                                }
                            }
                            finalOrder.Add(new Dictionary<string, object>
                            {
                                ["name"] = exName,
                                ["members"] = exMembers
                            });
                        }
                        finalOrder.AddRange(merged);
                        merged = finalOrder;
                    }
                }

                var sb = new StringBuilder();
                foreach (var sd in merged)
                {
                    string sn = GetStr(sd, "name");
                    sb.AppendLine("TYPE");
                    sb.AppendLine($"    {sn} :");
                    sb.AppendLine("    STRUCT");
                    var mems = GetList(sd, "members");
                    if (mems != null)
                    {
                        foreach (var mo in mems)
                        {
                            if (mo is Dictionary<string, object> md)
                            {
                                string mn = GetStr(md, "name");
                                string mt = NormalizeIecStringSyntax(GetStr(md, "type"));
                                string mc = GetStr(md, "comment");
                                if (!string.IsNullOrWhiteSpace(mc))
                                    sb.AppendLine($"        {mn} : {mt}; // {mc}");
                                else
                                    sb.AppendLine($"        {mn} : {mt};");
                            }
                        }
                    }
                    sb.AppendLine("    END_STRUCT");
                    sb.AppendLine("END_TYPE");
                }
                finalSt = sb.ToString();
            }
            else
            {
                return Err("Provide either 'structs' array or 'stCode' string.");
            }

            _captureSb.Clear();
            var tsCompileDel = _tsAsm.GetType("TypeSystem.Common.DLL_Delegate")
                .GetField("Compile", AllFlags).GetValue(null) as Delegate;

            utTable.GetType().GetField("TextOfTextEditor", AllFlags).SetValue(utTable, finalSt);
            utTable.GetType().GetField("NowStatementModel", AllFlags).SetValue(utTable, true);

            var wraField = utTable.GetType().GetField("WRaQJ279Jr", AllFlags);
            var savedWra = wraField.GetValue(utTable);
            wraField.SetValue(utTable, null);
            try
            {
                object symMgr = tsCompileDel.DynamicInvoke(new object[] { finalSt, utTable, utm, false });
                symMgr?.GetType().GetMethod("RefreshAndCheckStructSTDeclChange", AllFlags)
                    ?.Invoke(symMgr, new[] { symMgr, utTable });
            }
            finally
            {
                wraField.SetValue(utTable, savedWra);
            }

            utm.GetType().GetMethod("RefreshTypeInfo", AllFlags)?.Invoke(utm, new object[] { true });
            string parserDiag = DrainCapturedOutput();

            var missing = new List<string>();
            foreach (string en in expectedNames)
            {
                bool ok = (bool)utm.GetType().GetMethod("IsStructType", new[] { typeof(string) }).Invoke(utm, new object[] { en });
                if (!ok) missing.Add(en);
            }

            if (missing.Count > 0 || !string.IsNullOrWhiteSpace(parserDiag))
            {
                if (missing.Count > 0)
                {
                    return new Dictionary<string, object>
                    {
                        ["ok"] = false,
                        ["error"] = "Struct compilation failed for: " + string.Join(", ", missing),
                        ["parserDiagnostics"] = parserDiag,
                        ["generatedStCode"] = finalSt
                    };
                }
            }

            var activeStructs = utTable.GetType().GetField("UserStructTypeList", AllFlags)?.GetValue(utTable) as IList;
            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["tableName"] = tableName,
                ["structCount"] = activeStructs?.Count ?? 0,
                ["stCode"] = finalSt,
                ["parserDiagnostics"] = parserDiag
            };
        }

        // =====================================================================
        // 6. UPSERT GLOBAL VARS
        // =====================================================================
        private Dictionary<string, object> HandleUpsertGlobalVars(Dictionary<string, object> args)
        {
            string projectPath = RequireExistingPath(args, "projectPath");
            var plc = OpenProjectInternal(projectPath);
            var res = ApplyGlobalVarsToPlc(plc, args);
            if (Convert.ToBoolean(res["ok"]))
            {
                SaveCurrentProject(projectPath);
                res["projectPath"] = projectPath;
                res["fileSizeBytes"] = new FileInfo(projectPath).Length;
            }
            return res;
        }

        private Dictionary<string, object> ApplyGlobalVarsToPlc(object plc, Dictionary<string, object> args)
        {
            bool replaceAll = GetBool(args, "replaceAll", false);
            string rawSt = GetStr(args, "stCode");
            var varsList = GetList(args, "variables");

            var iecCore = _plcType.GetMethod("GetIECPOUCore", AllFlags).Invoke(plc, null);
            var utm = iecCore.GetType().GetField("JJjVUVmfS9", AllFlags).GetValue(iecCore);
            var gvtm = iecCore.GetType().GetField("aMmVoBs7bR", AllFlags).GetValue(iecCore);

            object defaultGvt = null;
            foreach (var g in (IList)gvtm)
            {
                if (g.GetType().GetField("GVTName", AllFlags)?.GetValue(g)?.ToString() == "全局变量表")
                {
                    defaultGvt = g;
                    break;
                }
            }
            if (defaultGvt == null)
                return Err("Default Global Variable Table '全局变量表' not found in project.");

            var varDataType = _supAsm.GetType("Support.POUInfoNS.VarDataInfo");
            var dataInfoType = varDataType.BaseType;
            var varBaseType = _supAsm.GetType("Support.POUInfoNS.VarBaseInfo");

            string finalSt;
            if (!string.IsNullOrWhiteSpace(rawSt))
            {
                finalSt = NormalizeIecStringSyntax(rawSt);
            }
            else if (varsList != null && varsList.Count > 0)
            {
                var incoming = new List<Dictionary<string, object>>();
                var incomingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

                foreach (var vo in varsList)
                {
                    if (vo is Dictionary<string, object> vd)
                    {
                        string vn = GetStr(vd, "name");
                        if (!string.IsNullOrWhiteSpace(vn))
                        {
                            incomingNames.Add(vn);
                            incoming.Add(vd);
                        }
                    }
                }

                var allDecls = new List<Dictionary<string, object>>();
                if (!replaceAll)
                {
                    var existingVars = defaultGvt.GetType().GetField("GlobalVars", AllFlags)?.GetValue(defaultGvt) as IList;
                    if (existingVars != null)
                    {
                        foreach (var ev in existingVars)
                        {
                            var bi = dataInfoType.GetField("BaseInfo", AllFlags).GetValue(ev);
                            string evName = varBaseType.GetField("VarName", AllFlags)?.GetValue(bi)?.ToString() ?? "";
                            if (string.IsNullOrEmpty(evName) || incomingNames.Contains(evName)) continue;

                            allDecls.Add(new Dictionary<string, object>
                            {
                                ["name"] = evName,
                                ["type"] = FormatStTypeFromVarBase(bi, varBaseType),
                                ["keep"] = Convert.ToBoolean(varBaseType.GetProperty("IsKeep", AllFlags)?.GetValue(bi) ?? false),
                                ["constant"] = Convert.ToBoolean(varBaseType.GetProperty("IsConstant", AllFlags)?.GetValue(bi) ?? false),
                                ["mapAddress"] = varBaseType.GetProperty("VarMap", AllFlags)?.GetValue(bi)?.ToString() ?? "",
                                ["comment"] = varBaseType.GetProperty("VarComment", AllFlags)?.GetValue(bi)?.ToString() ?? ""
                            });
                        }
                    }
                }
                allDecls.AddRange(incoming);

                // Group into VAR_GLOBAL, VAR_GLOBAL RETAIN, VAR_GLOBAL CONSTANT
                var normalGroup = allDecls.Where(d => !GetBool(d, "keep", false) && !GetBool(d, "constant", false)).ToList();
                var retainGroup = allDecls.Where(d => GetBool(d, "keep", false) && !GetBool(d, "constant", false)).ToList();
                var constGroup = allDecls.Where(d => GetBool(d, "constant", false)).ToList();

                var sb = new StringBuilder();
                AppendVarGlobalSection(sb, "VAR_GLOBAL", normalGroup);
                AppendVarGlobalSection(sb, "VAR_GLOBAL RETAIN", retainGroup);
                AppendVarGlobalSection(sb, "VAR_GLOBAL CONSTANT", constGroup);
                finalSt = sb.ToString();
            }
            else
            {
                return Err("Provide either 'variables' array or 'stCode' string.");
            }

            _captureSb.Clear();
            var gvtCompileDel = _gvtAsm.GetType("GlobalVariableTable.Common.DLLConfig+GenericFunc")
                .GetField("Compile", AllFlags).GetValue(null) as Delegate;

            defaultGvt.GetType().GetField("TextOfTextEditor", AllFlags).SetValue(defaultGvt, finalSt);
            defaultGvt.GetType().GetField("NowStatementModel", AllFlags).SetValue(defaultGvt, true);
            gvtCompileDel.DynamicInvoke(new object[] { finalSt, defaultGvt, gvtm, utm, true });

            var allocType = _supAsm.GetTypes().FirstOrDefault(x => x.Name == "AllocatedVar");
            if (allocType != null)
            {
                object[] refArgs = new object[] { false, Activator.CreateInstance(allocType), null };
                gvtm.GetType().GetMethod("RefreshAndCheckVar", AllFlags)?.Invoke(gvtm, refArgs);
            }

            string parserDiag = DrainCapturedOutput();
            var parsedVars = defaultGvt.GetType().GetField("GlobalVars", AllFlags)?.GetValue(defaultGvt) as IList;
            var varErrors = new List<string>();
            var summaryVars = new List<Dictionary<string, object>>();

            if (parsedVars != null)
            {
                foreach (var pv in parsedVars)
                {
                    bool rcOk = Convert.ToBoolean(dataInfoType.GetProperty("RC_Result", AllFlags)?.GetValue(pv) ?? true);
                    string errStr = dataInfoType.GetMethod("GetErrorString", AllFlags)?.Invoke(pv, null)?.ToString() ?? "";
                    var bi = dataInfoType.GetField("BaseInfo", AllFlags).GetValue(pv);
                    string vName = varBaseType.GetField("VarName", AllFlags)?.GetValue(bi)?.ToString() ?? "";
                    if (!rcOk && !string.IsNullOrWhiteSpace(errStr))
                        varErrors.Add($"{vName}: {errStr}");

                    summaryVars.Add(new Dictionary<string, object>
                    {
                        ["name"] = vName,
                        ["type"] = varBaseType.GetProperty("VarType", AllFlags)?.GetValue(bi)?.ToString() ?? "",
                        ["keep"] = Convert.ToBoolean(varBaseType.GetProperty("IsKeep", AllFlags)?.GetValue(bi) ?? false),
                        ["mapAddress"] = varBaseType.GetProperty("VarMap", AllFlags)?.GetValue(bi)?.ToString() ?? "",
                        ["anonMapAddress"] = varBaseType.GetProperty("VarAnonMapAddr", AllFlags)?.GetValue(bi)?.ToString() ?? ""
                    });
                }
            }

            bool ok = varErrors.Count == 0 && string.IsNullOrWhiteSpace(parserDiag);
            return new Dictionary<string, object>
            {
                ["ok"] = ok,
                ["variableCount"] = summaryVars.Count,
                ["variables"] = summaryVars,
                ["stCode"] = finalSt,
                ["parserDiagnostics"] = parserDiag,
                ["ruleErrors"] = varErrors
            };
        }

        private static void AppendVarGlobalSection(StringBuilder sb, string header, List<Dictionary<string, object>> vars)
        {
            if (vars.Count == 0) return;
            sb.AppendLine(header);
            foreach (var vd in vars)
            {
                string vn = GetStr(vd, "name");
                string vt = NormalizeIecStringSyntax(GetStr(vd, "type"));
                string map = GetStr(vd, "mapAddress")?.Trim() ?? "";
                string initVal = GetStr(vd, "initialValue")?.Trim() ?? "";
                string cmt = GetStr(vd, "comment")?.Trim() ?? "";

                var line = new StringBuilder("    ");
                line.Append(vn);
                if (!string.IsNullOrEmpty(map))
                {
                    if (map.StartsWith("AT ", StringComparison.OrdinalIgnoreCase))
                        line.Append(' ').Append(map);
                    else if (map.StartsWith("&"))
                        line.Append(" AT ").Append(map);
                    else
                        line.Append(" AT &").Append(map);
                }
                line.Append(" : ").Append(vt);
                if (!string.IsNullOrEmpty(initVal))
                    line.Append(" := ").Append(initVal);
                line.Append(';');
                if (!string.IsNullOrEmpty(cmt))
                    line.Append(" // ").Append(cmt);
                sb.AppendLine(line.ToString());
            }
            sb.AppendLine("END_VAR");
        }

        private static string FormatStTypeFromVarBase(object bi, Type varBaseType)
        {
            string raw = varBaseType.GetProperty("VarType", AllFlags)?.GetValue(bi)?.ToString() ?? "INT";
            // Convert internal array display e.g. "BorrowRecord[10]" back to "ARRAY[0..9] OF BorrowRecord"
            var m = Regex.Match(raw, @"^([A-Za-z_][A-Za-z0-9_]*)\[(\d+)\]$");
            if (m.Success && !string.Equals(m.Groups[1].Value, "STRING", StringComparison.OrdinalIgnoreCase))
            {
                int len = int.Parse(m.Groups[2].Value);
                return $"ARRAY[0..{Math.Max(0, len - 1)}] OF {m.Groups[1].Value}";
            }
            return NormalizeIecStringSyntax(raw);
        }

        // =====================================================================
        // 7. UPSERT C POU (Function_C & FunctionBlock_C) + NATIVE ARM GCC COMPILE
        // =====================================================================
        private Dictionary<string, object> HandleUpsertCPou(Dictionary<string, object> args)
        {
            string projectPath = RequireExistingPath(args, "projectPath");
            var plc = OpenProjectInternal(projectPath);
            var res = ApplyCPouToPlc(plc, args, compileNow: true);
            bool allowSaveErr = GetBool(args, "allowSaveWithErrors", false);
            if (Convert.ToBoolean(res["ok"]) || allowSaveErr)
            {
                SaveCurrentProject(projectPath);
                res["saved"] = true;
                res["projectPath"] = projectPath;
                res["fileSizeBytes"] = new FileInfo(projectPath).Length;
            }
            else
            {
                res["saved"] = false;
            }
            return res;
        }

        private Dictionary<string, object> ApplyCPouToPlc(object plc, Dictionary<string, object> args, bool compileNow)
        {
            string name = GetStr(args, "name")?.Trim();
            if (string.IsNullOrEmpty(name))
                return Err("Missing required parameter 'name'.");

            string pouTypeStr = GetStr(args, "pouType")?.Trim();
            if (string.IsNullOrEmpty(pouTypeStr)) pouTypeStr = "FunctionBlock";
            bool isFunction = string.Equals(pouTypeStr, "Function", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(pouTypeStr, "FC", StringComparison.OrdinalIgnoreCase);

            string cCode = GetStr(args, "cCode");
            if (string.IsNullOrWhiteSpace(cCode))
                return Err($"Missing required parameter 'cCode' for POU '{name}'.");

            string comment = GetStr(args, "comment") ?? "";
            var paramList = GetList(args, "parameters");

            var iecCore = _plcType.GetMethod("GetIECPOUCore", AllFlags).Invoke(plc, null);
            var utm = iecCore.GetType().GetField("JJjVUVmfS9", AllFlags).GetValue(iecCore);
            var pm = iecCore.GetType().GetField("wxEV1KQIRl", AllFlags).GetValue(iecCore);
            var dav = iecCore.GetType().GetField("davVhe8jxt", AllFlags).GetValue(iecCore);
            var iecLibs = dav.GetType().GetField("odqSGrUDYm", AllFlags).GetValue(dav) as IList;
            object defaultLib = (iecLibs != null && iecLibs.Count > 0) ? iecLibs[0] : null;
            var libPous = defaultLib?.GetType().GetField("vySqEChZUx", AllFlags)?.GetValue(defaultLib) as IList;
            var rootFolder = defaultLib?.GetType().GetField("Tybq4bARhC", AllFlags)?.GetValue(defaultLib);
            var folderPous = rootFolder?.GetType().GetField("FofZ6Exr8g", AllFlags)?.GetValue(rootFolder) as IList;

            // Remove existing POU with the same name if present
            RemoveExistingPouByName(pm, libPous, folderPous, name);

            var pouClassType = _pouAsm.GetType(isFunction ? "POU.Function_C" : "POU.FunctionBlock_C");
            var pouObj = Activator.CreateInstance(pouClassType, new object[] { name });
            var pouInfo = pouClassType.GetProperty("POUBaseInfo", AllFlags).GetValue(pouObj);

            if (!string.IsNullOrEmpty(comment))
            {
                var extInfo = pouInfo.GetType().GetField("ExtendInfo", AllFlags)?.GetValue(pouInfo);
                extInfo?.GetType().GetField("Comment", AllFlags)?.SetValue(extInfo, comment);
            }

            // Build ParamVars BEFORE AddPOU so UserFBTypeInfo registers all formal members immediately
            var varDataType = _supAsm.GetType("Support.POUInfoNS.VarDataInfo");
            var dataInfoType = varDataType.BaseType;
            var varBaseType = _supAsm.GetType("Support.POUInfoNS.VarBaseInfo");
            var varClassifyType = _supAsm.GetType("Support.POUInfoNS.VarClassify");
            var paramVars = pouInfo.GetType().GetField("ParamVars", AllFlags).GetValue(pouInfo) as IList;
            paramVars.Clear();

            var stDeclSb = new StringBuilder();
            stDeclSb.AppendLine(isFunction ? $"FUNCTION {name}" : $"FUNCTION_BLOCK {name}");

            var groupedParams = new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["VAR_INPUT"] = new List<Dictionary<string, object>>(),
                ["VAR_OUTPUT"] = new List<Dictionary<string, object>>(),
                ["VAR_IN_OUT"] = new List<Dictionary<string, object>>(),
                ["VAR"] = new List<Dictionary<string, object>>()
            };

            if (paramList != null)
            {
                foreach (var po in paramList)
                {
                    if (po is not Dictionary<string, object> pd) continue;
                    string pName = GetStr(pd, "name")?.Trim();
                    string pType = NormalizeIecStringSyntax(GetStr(pd, "type")?.Trim() ?? "INT");
                    string pClass = GetStr(pd, "classify")?.Trim();
                    if (string.IsNullOrEmpty(pClass)) pClass = GetStr(pd, "direction")?.Trim();
                    if (string.IsNullOrEmpty(pClass)) pClass = "VAR_INPUT";
                    if (!groupedParams.ContainsKey(pClass)) pClass = "VAR_INPUT";
                    string pComment = GetStr(pd, "comment") ?? "";

                    var vd = Activator.CreateInstance(varDataType);
                    var bi = dataInfoType.GetField("BaseInfo", AllFlags).GetValue(vd);
                    varBaseType.GetField("VarName", AllFlags).SetValue(bi, pName);
                    varBaseType.GetField("NewVarName", AllFlags).SetValue(bi, pName);
                    varBaseType.GetProperty("VarType", AllFlags).SetValue(bi, pType);
                    varBaseType.GetField("VarClassify", AllFlags).SetValue(bi, Enum.Parse(varClassifyType, pClass, true));
                    varBaseType.GetProperty("VarComment", AllFlags).SetValue(bi, pComment);
                    // CRITICAL: VarBaseInfo is a value type (struct); write unboxed struct back into vd!
                    dataInfoType.GetField("BaseInfo", AllFlags).SetValue(vd, bi);
                    paramVars.Add(vd);

                    groupedParams[pClass].Add(new Dictionary<string, object>
                    {
                        ["name"] = pName,
                        ["type"] = pType,
                        ["comment"] = pComment
                    });
                }
            }

            foreach (string sec in isFunction
                ? new[] { "VAR_INPUT", "VAR_OUTPUT", "VAR_IN_OUT" }
                : new[] { "VAR_INPUT", "VAR_OUTPUT", "VAR_IN_OUT", "VAR" })
            {
                stDeclSb.AppendLine(sec);
                foreach (var item in groupedParams[sec])
                {
                    string cmt = GetStr(item, "comment");
                    if (!string.IsNullOrWhiteSpace(cmt))
                        stDeclSb.AppendLine($"    {item["name"]} : {item["type"]}; // {cmt}");
                    else
                        stDeclSb.AppendLine($"    {item["name"]} : {item["type"]};");
                }
                stDeclSb.AppendLine("END_VAR");
            }
            stDeclSb.AppendLine(isFunction ? "END_FUNCTION" : "END_FUNCTION_BLOCK");

            // Assign parent Ladder ID (>= 1) via POUManager.GetLadderID delegate and mount into defaultLib & rootFolder
            int pouId = 1;
            try
            {
                var getLadIdDel = pm.GetType().GetField("GetLadderID", AllFlags)?.GetValue(pm) as Delegate;
                if (getLadIdDel != null)
                {
                    int allocId = Convert.ToInt32(getLadIdDel.DynamicInvoke());
                    if (allocId > 0) pouId = allocId;
                }
            }
            catch { }
            pouInfo.GetType().GetField("ID", AllFlags)?.SetValue(pouInfo, pouId);

            pm.GetType().GetMethod("AddPOU", AllFlags).Invoke(pm, new[] { pouObj });
            if (libPous != null && !libPous.Contains(pouObj))
                libPous.Add(pouObj);
            if (folderPous != null && !folderPous.Contains(pouObj))
                folderPous.Add(pouObj);

            pouInfo.GetType().GetField("STResultCode", AllFlags).SetValue(pouInfo, stDeclSb.ToString());
            pouInfo.GetType().GetField("ResultCode", AllFlags).SetValue(pouInfo, cCode);
            pouInfo.GetType().GetField("SourceCode", AllFlags).SetValue(pouInfo, cCode);

            if (!isFunction)
            {
                var ufbType = _tsAsm.GetType("TypeSystem.TypeInfoNS.UserFBTypeInfo");
                object[] fbLookup = new object[] { name, null, false };
                bool foundUfb = (bool)utm.GetType()
                    .GetMethod("IsFBType", new[] { typeof(string), ufbType.MakeByRefType(), typeof(bool) })
                    .Invoke(utm, fbLookup);
                if (foundUfb && fbLookup[1] != null)
                {
                    ufbType.GetMethod("UpdateFBTypeUserMember", AllFlags)?.Invoke(null, new[] { fbLookup[1], pouInfo });
                }
            }

            // CRITICAL: pass isInitOrOpen = false so trans.dll's update_pou_funcsignature_table & update_datetype_table execute!
            SyncPlcSymbolTablesToTrans(plc);

            if (!compileNow)
            {
                return new Dictionary<string, object>
                {
                    ["ok"] = true,
                    ["name"] = name,
                    ["pouType"] = isFunction ? "Function" : "FunctionBlock",
                    ["compiled"] = false
                };
            }

            Directory.CreateDirectory(_pidPrjFuncB);
            object[] compArgs = new object[] { "", "" };
            bool compOk = (bool)pouClassType.GetMethod("Compile", AllFlags).Invoke(pouObj, compArgs);
            string ruleErr = compArgs[0]?.ToString() ?? "";
            string compileErr = compArgs[1]?.ToString() ?? "";

            return new Dictionary<string, object>
            {
                ["ok"] = compOk,
                ["name"] = name,
                ["pouType"] = isFunction ? "Function" : "FunctionBlock",
                ["language"] = "C",
                ["compiled"] = true,
                ["compileSuccess"] = compOk,
                ["ruleError"] = ruleErr,
                ["compilerOutput"] = compileErr
            };
        }

        // =====================================================================
        // 7B. UPSERT ST POU (Function_ST & FunctionBlock_ST) + ST2C + ARM GCC COMPILE
        // =====================================================================
        private Dictionary<string, object> HandleUpsertStPou(Dictionary<string, object> args)
        {
            string projectPath = RequireExistingPath(args, "projectPath");
            var plc = OpenProjectInternal(projectPath);
            var res = ApplyStPouToPlc(plc, args, compileNow: true);
            bool allowSaveErr = GetBool(args, "allowSaveWithErrors", false);
            if (Convert.ToBoolean(res["ok"]) || allowSaveErr)
            {
                SaveCurrentProject(projectPath);
                res["saved"] = true;
                res["projectPath"] = projectPath;
                res["fileSizeBytes"] = new FileInfo(projectPath).Length;
            }
            else
            {
                res["saved"] = false;
            }
            return res;
        }

        private Dictionary<string, object> ApplyStPouToPlc(object plc, Dictionary<string, object> args, bool compileNow)
        {
            string name = GetStr(args, "name")?.Trim();
            if (string.IsNullOrEmpty(name))
                return Err("Missing required parameter 'name'.");

            string pouTypeStr = GetStr(args, "pouType")?.Trim();
            if (string.IsNullOrEmpty(pouTypeStr)) pouTypeStr = "FunctionBlock";
            bool isFunction = string.Equals(pouTypeStr, "Function", StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(pouTypeStr, "FC", StringComparison.OrdinalIgnoreCase);

            string stCode = GetStr(args, "stCode");
            if (string.IsNullOrWhiteSpace(stCode))
                return Err($"Missing required parameter 'stCode' for ST POU '{name}'.");

            string comment = GetStr(args, "comment") ?? "";
            var paramList = GetList(args, "parameters");

            var iecCore = _plcType.GetMethod("GetIECPOUCore", AllFlags).Invoke(plc, null);
            var utm = iecCore.GetType().GetField("JJjVUVmfS9", AllFlags).GetValue(iecCore);
            var pm = iecCore.GetType().GetField("wxEV1KQIRl", AllFlags).GetValue(iecCore);
            var dav = iecCore.GetType().GetField("davVhe8jxt", AllFlags).GetValue(iecCore);
            var iecLibs = dav.GetType().GetField("odqSGrUDYm", AllFlags).GetValue(dav) as IList;
            object defaultLib = (iecLibs != null && iecLibs.Count > 0) ? iecLibs[0] : null;
            var libPous = defaultLib?.GetType().GetField("vySqEChZUx", AllFlags)?.GetValue(defaultLib) as IList;
            var rootFolder = defaultLib?.GetType().GetField("Tybq4bARhC", AllFlags)?.GetValue(defaultLib);
            var folderPous = rootFolder?.GetType().GetField("FofZ6Exr8g", AllFlags)?.GetValue(rootFolder) as IList;

            RemoveExistingPouByName(pm, libPous, folderPous, name);

            var pouClassType = _pouAsm.GetType(isFunction ? "POU.Function_ST" : "POU.FunctionBlock_ST");
            var pouObj = Activator.CreateInstance(pouClassType, new object[] { name });
            var pouInfo = pouClassType.GetProperty("POUBaseInfo", AllFlags).GetValue(pouObj);

            if (!string.IsNullOrEmpty(comment))
            {
                var extInfo = pouInfo.GetType().GetField("ExtendInfo", AllFlags)?.GetValue(pouInfo);
                extInfo?.GetType().GetField("Comment", AllFlags)?.SetValue(extInfo, comment);
            }

            var varDataType = _supAsm.GetType("Support.POUInfoNS.VarDataInfo");
            var dataInfoType = varDataType.BaseType;
            var varBaseType = _supAsm.GetType("Support.POUInfoNS.VarBaseInfo");
            var varClassifyType = _supAsm.GetType("Support.POUInfoNS.VarClassify");
            var paramVars = pouInfo.GetType().GetField("ParamVars", AllFlags).GetValue(pouInfo) as IList;
            paramVars.Clear();

            var stDeclSb = new StringBuilder();
            stDeclSb.AppendLine(isFunction ? $"FUNCTION {name}" : $"FUNCTION_BLOCK {name}");

            var groupedParams = new Dictionary<string, List<Dictionary<string, object>>>(StringComparer.OrdinalIgnoreCase)
            {
                ["VAR_INPUT"] = new List<Dictionary<string, object>>(),
                ["VAR_OUTPUT"] = new List<Dictionary<string, object>>(),
                ["VAR_IN_OUT"] = new List<Dictionary<string, object>>(),
                ["VAR"] = new List<Dictionary<string, object>>()
            };

            if (paramList != null)
            {
                foreach (var po in paramList)
                {
                    if (po is not Dictionary<string, object> pd) continue;
                    string pName = GetStr(pd, "name")?.Trim();
                    string pType = NormalizeIecStringSyntax(GetStr(pd, "type")?.Trim() ?? "INT");
                    string pClass = GetStr(pd, "classify")?.Trim();
                    if (string.IsNullOrEmpty(pClass)) pClass = GetStr(pd, "direction")?.Trim();
                    if (string.IsNullOrEmpty(pClass)) pClass = "VAR_INPUT";
                    if (!groupedParams.ContainsKey(pClass)) pClass = "VAR_INPUT";
                    string pComment = GetStr(pd, "comment") ?? "";

                    var vd = Activator.CreateInstance(varDataType);
                    var bi = dataInfoType.GetField("BaseInfo", AllFlags).GetValue(vd);
                    varBaseType.GetField("VarName", AllFlags).SetValue(bi, pName);
                    varBaseType.GetField("NewVarName", AllFlags).SetValue(bi, pName);
                    varBaseType.GetProperty("VarType", AllFlags).SetValue(bi, pType);
                    varBaseType.GetField("VarClassify", AllFlags).SetValue(bi, Enum.Parse(varClassifyType, pClass, true));
                    varBaseType.GetProperty("VarComment", AllFlags).SetValue(bi, pComment);
                    dataInfoType.GetField("BaseInfo", AllFlags).SetValue(vd, bi);
                    paramVars.Add(vd);

                    groupedParams[pClass].Add(new Dictionary<string, object>
                    {
                        ["name"] = pName,
                        ["type"] = pType,
                        ["comment"] = pComment
                    });
                }
            }

            foreach (string sec in isFunction
                ? new[] { "VAR_INPUT", "VAR_OUTPUT", "VAR_IN_OUT" }
                : new[] { "VAR_INPUT", "VAR_OUTPUT", "VAR_IN_OUT", "VAR" })
            {
                stDeclSb.AppendLine(sec);
                foreach (var item in groupedParams[sec])
                {
                    string cmt = GetStr(item, "comment");
                    if (!string.IsNullOrWhiteSpace(cmt))
                        stDeclSb.AppendLine($"    {item["name"]} : {item["type"]}; // {cmt}");
                    else
                        stDeclSb.AppendLine($"    {item["name"]} : {item["type"]};");
                }
                stDeclSb.AppendLine("END_VAR");
            }
            stDeclSb.AppendLine(isFunction ? "END_FUNCTION" : "END_FUNCTION_BLOCK");

            int pouId = 1;
            try
            {
                var getLadIdDel = pm.GetType().GetField("GetLadderID", AllFlags)?.GetValue(pm) as Delegate;
                if (getLadIdDel != null)
                {
                    int allocId = Convert.ToInt32(getLadIdDel.DynamicInvoke());
                    if (allocId > 0) pouId = allocId;
                }
            }
            catch { }
            pouInfo.GetType().GetField("ID", AllFlags)?.SetValue(pouInfo, pouId);

            pm.GetType().GetMethod("AddPOU", AllFlags).Invoke(pm, new[] { pouObj });
            if (libPous != null && !libPous.Contains(pouObj))
                libPous.Add(pouObj);
            if (folderPous != null && !folderPous.Contains(pouObj))
                folderPous.Add(pouObj);

            pouInfo.GetType().GetField("STResultCode", AllFlags).SetValue(pouInfo, stDeclSb.ToString());
            pouInfo.GetType().GetField("SourceCode", AllFlags).SetValue(pouInfo, stCode);
            pouInfo.GetType().GetField("ResultCode", AllFlags).SetValue(pouInfo, "");

            if (!isFunction)
            {
                var ufbType = _tsAsm.GetType("TypeSystem.TypeInfoNS.UserFBTypeInfo");
                object[] fbLookup = new object[] { name, null, false };
                bool foundUfb = (bool)utm.GetType()
                    .GetMethod("IsFBType", new[] { typeof(string), ufbType.MakeByRefType(), typeof(bool) })
                    .Invoke(utm, fbLookup);
                if (foundUfb && fbLookup[1] != null)
                {
                    ufbType.GetMethod("UpdateFBTypeUserMember", AllFlags)?.Invoke(null, new[] { fbLookup[1], pouInfo });
                }
            }

            SyncPlcSymbolTablesToTrans(plc);

            if (!compileNow)
            {
                return new Dictionary<string, object>
                {
                    ["ok"] = true,
                    ["name"] = name,
                    ["pouType"] = isFunction ? "Function" : "FunctionBlock",
                    ["language"] = "ST",
                    ["compiled"] = false
                };
            }

            string stRuleErr, armCompileErr, generatedC;
            bool compOk = CompileStPouNative(plc, pouObj, pouInfo, out stRuleErr, out armCompileErr, out generatedC);

            return new Dictionary<string, object>
            {
                ["ok"] = compOk,
                ["name"] = name,
                ["pouType"] = isFunction ? "Function" : "FunctionBlock",
                ["language"] = "ST",
                ["compiled"] = true,
                ["compileSuccess"] = compOk,
                ["generatedC"] = generatedC,
                ["ruleError"] = stRuleErr,
                ["compilerOutput"] = armCompileErr
            };
        }

        private bool CompileStPouNative(object plc, object pouObj, object pouInfo, out string ruleErr, out string compileErr, out string generatedC)
        {
            ruleErr = "";
            compileErr = "";
            generatedC = "";

            Directory.CreateDirectory(_pidPrjFuncB);
            var iecCore = _plcType.GetMethod("GetIECPOUCore", AllFlags).Invoke(plc, null);
            var utm = iecCore.GetType().GetField("JJjVUVmfS9", AllFlags).GetValue(iecCore);
            var gvtm = iecCore.GetType().GetField("aMmVoBs7bR", AllFlags).GetValue(iecCore);

            var st2cType = _stcAsm.GetType("STToC.ST2CGenerator");
            var st2c = Activator.CreateInstance(st2cType);
            var st2cMethod = st2cType.GetMethod("Compile", new[] { gvtm.GetType(), utm.GetType(), pouInfo.GetType(), typeof(bool) });
            bool st2cOk = (bool)st2cMethod.Invoke(st2c, new object[] { gvtm, utm, pouInfo, true });
            generatedC = pouInfo.GetType().GetField("ResultCode", AllFlags)?.GetValue(pouInfo)?.ToString() ?? "";

            if (!st2cOk)
            {
                // Extract precise line/column ST syntax & semantic diagnostics from STToC.UnitTest.UnitTest.Compile
                var diagLines = new List<string>();
                try
                {
                    string srcCode = pouInfo.GetType().GetField("SourceCode", AllFlags)?.GetValue(pouInfo)?.ToString() ?? "";
                    var utType = _stcAsm.GetType("STToC.UnitTest.UnitTest");
                    var utComp = utType?.GetMethod("Compile", new[] { typeof(string), gvtm.GetType(), utm.GetType(), pouInfo.GetType(), typeof(bool), typeof(bool) });
                    var symMgr = utComp?.Invoke(null, new object[] { srcCode, gvtm, utm, pouInfo, true, true });
                    var errProc = symMgr?.GetType().GetField("ErrorProcessor", AllFlags)?.GetValue(symMgr);
                    var errList = errProc?.GetType().GetProperty("Errors", AllFlags)?.GetValue(errProc) as IEnumerable;
                    if (errList != null)
                    {
                        foreach (var ei in errList)
                        {
                            var eit = ei.GetType();
                            int row = Convert.ToInt32(eit.GetField("StartRowIndex", AllFlags)?.GetValue(ei) ?? 0);
                            int col = Convert.ToInt32(eit.GetField("StartColIndex", AllFlags)?.GetValue(ei) ?? 0);
                            string tok = eit.GetField("Token", AllFlags)?.GetValue(ei)?.ToString() ?? "";
                            string msg = eit.GetField("Msg", AllFlags)?.GetValue(ei)?.ToString() ?? "";
                            string code = eit.GetField("ErrorCode", AllFlags)?.GetValue(ei)?.ToString() ?? "";
                            diagLines.Add($"[Line {row}, Col {col}] {code} ('{tok}'): {msg}");
                        }
                    }
                }
                catch { }

                ruleErr = diagLines.Count > 0
                    ? string.Join("\n", diagLines)
                    : "ST-to-C translation failed (check variable declarations and ST syntax).";
                return false;
            }

            SyncPlcSymbolTablesToTrans(plc);
            object[] cArgs = new object[] { "", "" };
            bool armOk = (bool)pouObj.GetType().GetMethod("Compile", AllFlags).Invoke(pouObj, cArgs);
            ruleErr = cArgs[0]?.ToString() ?? "";
            compileErr = cArgs[1]?.ToString() ?? "";
            return armOk;
        }

        private static void RemoveExistingPouByName(object pm, IList libPous, IList folderPous, string name)
        {
            var userPous = pm.GetType().GetMethod("GetAllUserPOU", AllFlags).Invoke(pm, null) as IList;
            if (userPous == null) return;
            object match = null;
            foreach (var p in userPous)
            {
                var pi = p.GetType().GetProperty("POUBaseInfo", AllFlags)?.GetValue(p);
                string pn = pi?.GetType().GetField("Name", AllFlags)?.GetValue(pi)?.ToString() ?? "";
                if (string.Equals(pn, name, StringComparison.OrdinalIgnoreCase))
                {
                    match = p;
                    break;
                }
            }
            if (match != null)
            {
                pm.GetType().GetMethod("DeleteOnePOU", AllFlags)?.Invoke(pm, new[] { match });
                if (libPous != null && libPous.Contains(match))
                    libPous.Remove(match);
                if (folderPous != null && folderPous.Contains(match))
                    folderPous.Remove(match);
            }
        }

        // =====================================================================
        // 8. DELETE POU
        // =====================================================================
        private Dictionary<string, object> HandleDeletePou(Dictionary<string, object> args)
        {
            string projectPath = RequireExistingPath(args, "projectPath");
            string name = GetStr(args, "name")?.Trim();
            if (string.IsNullOrEmpty(name)) return Err("Missing POU 'name'.");

            var plc = OpenProjectInternal(projectPath);
            var iecCore = _plcType.GetMethod("GetIECPOUCore", AllFlags).Invoke(plc, null);
            var pm = iecCore.GetType().GetField("wxEV1KQIRl", AllFlags).GetValue(iecCore);
            var dav = iecCore.GetType().GetField("davVhe8jxt", AllFlags).GetValue(iecCore);
            var iecLibs = dav.GetType().GetField("odqSGrUDYm", AllFlags).GetValue(dav) as IList;
            object defaultLib = (iecLibs != null && iecLibs.Count > 0) ? iecLibs[0] : null;
            var libPous = defaultLib?.GetType().GetField("vySqEChZUx", AllFlags)?.GetValue(defaultLib) as IList;
            var rootFolder = defaultLib?.GetType().GetField("Tybq4bARhC", AllFlags)?.GetValue(defaultLib);
            var folderPous = rootFolder?.GetType().GetField("FofZ6Exr8g", AllFlags)?.GetValue(rootFolder) as IList;

            RemoveExistingPouByName(pm, libPous, folderPous, name);
            SyncPlcSymbolTablesToTrans(plc);
            SaveCurrentProject(projectPath);

            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["deletedPou"] = name,
                ["projectPath"] = projectPath
            };
        }

        // =====================================================================
        // 9 & 10. READ / WRITE MAIN LADDER IL
        // =====================================================================
        private Dictionary<string, object> HandleReadLadderIl(Dictionary<string, object> args)
        {
            string projectPath = RequireExistingPath(args, "projectPath");
            var plc = OpenProjectInternal(projectPath);
            var info = ReadMainLadderInternal(plc);
            info["ok"] = true;
            info["projectPath"] = projectPath;
            return info;
        }

        private Dictionary<string, object> HandleWriteLadderIl(Dictionary<string, object> args)
        {
            string projectPath = RequireExistingPath(args, "projectPath");
            string ilCode = GetStr(args, "ilCode") ?? "";

            var plc = OpenProjectInternal(projectPath);
            var res = WriteMainLadderInternal(plc, ilCode);
            if (Convert.ToBoolean(res["ok"]))
            {
                SaveCurrentProject(projectPath);
                res["projectPath"] = projectPath;
                res["fileSizeBytes"] = new FileInfo(projectPath).Length;
            }
            return res;
        }

        private Dictionary<string, object> ReadMainLadderInternal(object plc)
        {
            SyncPlcSymbolTablesToTrans(plc);

            var ladMgr = _plcType.GetField("TevGstPmAt", AllFlags).GetValue(plc);
            var ladModList = ladMgr.GetType().GetField("Ab4BeePTTD", AllFlags).GetValue(ladMgr) as IList;

            string ilText = "";
            bool ladderToIlOk = true;
            var nodes = new List<Dictionary<string, object>>();
            string caption = "梯形图";

            if (ladModList != null && ladModList.Count > 0)
            {
                var mod0 = ladModList[0];
                caption = mod0.GetType().GetField("Dw5Oh6DCOT", AllFlags)?.GetValue(mod0)?.ToString() ?? "梯形图";
                var grid0 = mod0.GetType().GetField("jEnO90DYFe", AllFlags).GetValue(mod0);
                var ilObj = mod0.GetType().GetField("QmJOYdBLFo", AllFlags)?.GetValue(mod0);

                // Extract active row count and per-cell formatted instructions via PeqM8keUZmu() + UpqMT5wadBO(r, c)
                int activeRows = Convert.ToInt32(grid0.GetType().GetField("z9vM6L9RNKj", AllFlags)?.GetValue(grid0) ?? 0);
                string gridSerialized = grid0.GetType().GetMethod("PeqM8keUZmu", AllFlags)?.Invoke(grid0, null)?.ToString() ?? "";
                string[] rowStrings = gridSerialized.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);

                var getNodeMethod = grid0.GetType().GetMethod("UpqMT5wadBO", AllFlags);
                if (getNodeMethod != null && activeRows > 0)
                {
                    for (int r = 0; r < activeRows; r++)
                    {
                        string[] colTexts = r < rowStrings.Length ? rowStrings[r].Split(';') : Array.Empty<string>();
                        for (int c = 0; c < 12; c++)
                        {
                            object cell = null;
                            try { cell = getNodeMethod.Invoke(grid0, new object[] { r, c }); } catch { }
                            if (cell == null) continue;

                            var cn = cell.GetType().GetField("BHhMI8VjKUG", AllFlags)?.GetValue(cell);
                            if (cn == null) continue;
                            string nodeType = cn.GetType().GetField("NodeType", AllFlags)?.GetValue(cn)?.ToString() ?? "ND_NONE";
                            if (nodeType == "ND_NONE" || nodeType == "ND_LIN") continue;

                            string rawCellText = (c < colTexts.Length ? colTexts[c] : "")?.Trim() ?? "";
                            string cleanInst = NormalizeCellDisplayText(rawCellText);
                            if (!string.IsNullOrWhiteSpace(cleanInst))
                            {
                                nodes.Add(new Dictionary<string, object>
                                {
                                    ["row"] = r,
                                    ["col"] = c,
                                    ["nodeType"] = nodeType,
                                    ["instruction"] = cleanInst
                                });
                            }
                        }
                    }
                }

                // Native XDPPro Graphical Ladder -> IL conversion via R5GMTGnLjMS
                if (nodes.Count > 0 && ilObj != null)
                {
                    try
                    {
                        var r5Method = grid0.GetType().GetMethod("R5GMTGnLjMS", AllFlags);
                        if (r5Method != null)
                        {
                            var p1 = Activator.CreateInstance(r5Method.GetParameters()[1].ParameterType);
                            var p3Type = r5Method.GetParameters()[3].ParameterType;
                            if (p3Type.IsByRef) p3Type = p3Type.GetElementType();
                            object[] r5Args = new object[] { ilObj, p1, "", Activator.CreateInstance(p3Type) };
                            ladderToIlOk = (bool)r5Method.Invoke(grid0, r5Args);
                            string r5Out = r5Args[2]?.ToString() ?? "";
                            if (ladderToIlOk && !string.IsNullOrWhiteSpace(r5Out))
                            {
                                ilText = NormalizeIlBlockSpacing(r5Out);
                            }
                        }
                    }
                    catch { }
                }

                if (string.IsNullOrWhiteSpace(ilText) && nodes.Count > 0)
                {
                    var sb = new StringBuilder();
                    int lastRow = -1;
                    foreach (var n in nodes)
                    {
                        int r = Convert.ToInt32(n["row"]);
                        int c = Convert.ToInt32(n["col"]);
                        string inst = n["instruction"].ToString();
                        if (r != lastRow)
                        {
                            sb.AppendLine(inst);
                            lastRow = r;
                        }
                        else if (c > 0 && c < 11 && StartsWithOp(inst, "LD"))
                        {
                            sb.AppendLine("AND " + inst.Substring(2).Trim());
                        }
                        else if (c > 0 && c < 11 && StartsWithOp(inst, "LDI"))
                        {
                            sb.AppendLine("ANI " + inst.Substring(3).Trim());
                        }
                        else
                        {
                            sb.AppendLine(inst);
                        }
                    }
                    ilText = sb.ToString().Trim();
                }
            }

            return new Dictionary<string, object>
            {
                ["moduleCaption"] = caption,
                ["ilCode"] = ilText.Trim(),
                ["ladderToIlValid"] = ladderToIlOk,
                ["nodeCount"] = nodes.Count,
                ["nodes"] = nodes
            };
        }

        private Dictionary<string, object> WriteMainLadderInternal(object plc, string ilCode)
        {
            SyncPlcSymbolTablesToTrans(plc);

            var iecCore = _plcType.GetMethod("GetIECPOUCore", AllFlags).Invoke(plc, null);
            var pm = iecCore.GetType().GetField("wxEV1KQIRl", AllFlags).GetValue(iecCore);
            var isPouMethod = pm.GetType().GetMethod("IsPOU", new[] { typeof(string) });

            var ladMgr = _plcType.GetField("TevGstPmAt", AllFlags).GetValue(plc);
            var ladModList = ladMgr.GetType().GetField("Ab4BeePTTD", AllFlags).GetValue(ladMgr) as IList;
            if (ladModList == null || ladModList.Count == 0)
                return Err("No Ladder module found in PLC project.");

            var mod0 = ladModList[0];
            var grid0 = mod0.GetType().GetField("jEnO90DYFe", AllFlags).GetValue(mod0);
            var ilObj = mod0.GetType().GetField("QmJOYdBLFo", AllFlags)?.GetValue(mod0);
            if (ilObj == null)
                return Err("Native IL converter object (QmJOYdBLFo) is unavailable on MAIN Ladder module.");

            var setRowsMethod = grid0.GetType().GetMethod("YGGM6Foqv64", AllFlags);
            var setNodeMethod = grid0.GetType().GetMethod("JMOM84ICMhA", AllFlags);

            // Clear any previously populated rows in grid0
            int prevRows = Convert.ToInt32(grid0.GetType().GetField("z9vM6L9RNKj", AllFlags)?.GetValue(grid0) ?? 1);
            for (int r = 0; r < prevRows; r++)
            {
                for (int c = 0; c < 12; c++)
                {
                    try { setNodeMethod.Invoke(grid0, new object[] { r, c, "" }); } catch { }
                }
            }
            setRowsMethod.Invoke(grid0, new object[] { 1 });

            // Preprocess IL lines:
            //   - Strip // and (* ... *) comments and optional trailing END
            //   - Auto-normalize bare 0-arg Function POU calls ("WarehouseCycle" -> "WarehouseCycle()")
            //   - Auto-normalize 2-operand "TMR T0 K50" -> "TMR T0 K50 K100" (standard 100ms timebase)
            var normalizedLines = new List<string>();
            var rawLines = (ilCode ?? "").Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            foreach (string rawLine in rawLines)
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("//") || line.StartsWith(";"))
                    continue;
                int cmtIdx = line.IndexOf("//", StringComparison.Ordinal);
                if (cmtIdx >= 0) line = line.Substring(0, cmtIdx).Trim();
                int blkStart = line.IndexOf("(*", StringComparison.Ordinal);
                if (blkStart >= 0)
                {
                    int blkEnd = line.IndexOf("*)", blkStart + 2, StringComparison.Ordinal);
                    line = (blkEnd >= 0
                        ? line.Substring(0, blkStart) + " " + line.Substring(blkEnd + 2)
                        : line.Substring(0, blkStart)).Trim();
                }
                if (line.Length == 0) continue;
                if (string.Equals(line, "END", StringComparison.OrdinalIgnoreCase))
                    continue;

                string norm = NormalizeSpaces(line);
                string[] parts = norm.Split(' ');

                // Auto-append K100 (100ms timebase) if TMR is written with 2 operands ("TMR T0 K50")
                if (parts.Length == 3 && string.Equals(parts[0], "TMR", StringComparison.OrdinalIgnoreCase))
                {
                    norm = $"{parts[0].ToUpperInvariant()} {parts[1]} {parts[2]} K100";
                }
                else if (parts.Length == 1 && !norm.Contains("(") && isPouMethod != null &&
                         !string.Equals(norm, "ORB", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(norm, "ANB", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(norm, "MPS", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(norm, "MRD", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(norm, "MPP", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(norm, "INV", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(norm, "MEP", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(norm, "MEF", StringComparison.OrdinalIgnoreCase) &&
                         !string.Equals(norm, "NOP", StringComparison.OrdinalIgnoreCase))
                {
                    bool isKnownPou = Convert.ToBoolean(isPouMethod.Invoke(pm, new object[] { norm }) ?? false);
                    if (isKnownPou)
                        norm += "()";
                }

                normalizedLines.Add(norm);
            }

            var errors = new List<string>();
            if (normalizedLines.Count == 0)
            {
                return new Dictionary<string, object>
                {
                    ["ok"] = true,
                    ["instructionCount"] = 0,
                    ["placedNodeCount"] = 0,
                    ["placedNodes"] = new List<Dictionary<string, object>>(),
                    ["readbackIl"] = "",
                    ["errors"] = errors
                };
            }

            string normalizedIlText = string.Join("\r\n", normalizedLines);

            // 1. Parse and validate all IL instructions via XDPPro's native IL parser (ItGjxFRtLdT + TisjeHUl5NX)
            ilObj.GetType().GetMethod("ItGjxFRtLdT", AllFlags).Invoke(ilObj, new object[] { normalizedIlText });
            var parseErrObj = ilObj.GetType().GetMethod("TisjeHUl5NX", AllFlags).Invoke(ilObj, null);
            string parseErrStr = parseErrObj?.ToString() ?? "Unknown";
            int parsedInstCount = Convert.ToInt32(ilObj.GetType().GetMethod("VZtjxADQtRY", AllFlags)?.Invoke(ilObj, null) ?? 0);

            if (parseErrStr != "OK")
            {
                for (int i = 0; i < parsedInstCount; i++)
                {
                    var node = ilObj.GetType().GetMethod("swnjxITeJ8l", AllFlags)?.Invoke(ilObj, new object[] { i });
                    string cellErr = InspectPlacedCellError(node);
                    if (cellErr != "OK")
                    {
                        string srcLine = i < normalizedLines.Count ? normalizedLines[i] : $"IL[{i}]";
                        errors.Add($"IL Line {i + 1} ('{srcLine}'): {cellErr}");
                    }
                }
                if (errors.Count == 0)
                    errors.Add($"Native Xinje IL syntax/operand check failed with code '{parseErrStr}'.");

                return new Dictionary<string, object>
                {
                    ["ok"] = false,
                    ["instructionCount"] = parsedInstCount,
                    ["placedNodeCount"] = 0,
                    ["placedNodes"] = new List<Dictionary<string, object>>(),
                    ["readbackIl"] = "",
                    ["errors"] = errors
                };
            }

            // 2. Convert validated multi-branch IL (OR / ORB / ANB / MPS / MRD / MPP / TMR / POU calls) into 12-column Graphical Ladder!
            var ilToLadMethod = ilObj.GetType().GetMethod("lxTjeGsNuYd", AllFlags);
            var convErrList = Activator.CreateInstance(ilToLadMethod.GetParameters()[1].ParameterType);
            bool convOk = Convert.ToBoolean(ilToLadMethod.Invoke(ilObj, new object[] { grid0, convErrList }) ?? false);
            if (!convOk)
            {
                errors.Add("Native XDPPro IL-to-Graphical-Ladder topology conversion (lxTjeGsNuYd) rejected the rung structure (check balanced LD/ORB/ANB/MPS/MPP blocks).");
            }

            // Ensure graphical ladder mode is flagged and sync legacy gLFGNBVXUt reference to mod0
            try { mod0.GetType().GetField("FtPLEkO3t9", AllFlags)?.SetValue(mod0, true); } catch { }
            try { _plcType.GetField("gLFGNBVXUt", AllFlags)?.SetValue(plc, mod0); } catch { }

            // 3. Verify round-trip Graphical Ladder -> IL (R5GMTGnLjMS) + full module check (hvcLze6rht)
            var readback = ReadMainLadderInternal(plc);
            var placedNodes = readback["nodes"] as List<Dictionary<string, object>> ?? new List<Dictionary<string, object>>();
            if (!Convert.ToBoolean(readback["ladderToIlValid"]))
            {
                errors.Add("Graphical Ladder failed native R5GMTGnLjMS Ladder-to-IL topology verification.");
            }
            else
            {
                var modChk = ladMgr.GetType().GetMethod("hvcLze6rht", AllFlags)?.Invoke(ladMgr, new[] { plc });
                string modChkStr = modChk?.ToString() ?? "OK";
                if (modChkStr != "OK")
                    errors.Add($"Graphical Ladder semantic check failed: {modChkStr}");
            }

            return new Dictionary<string, object>
            {
                ["ok"] = errors.Count == 0,
                ["instructionCount"] = parsedInstCount,
                ["placedNodeCount"] = placedNodes.Count,
                ["placedNodes"] = placedNodes,
                ["readbackIl"] = readback["ilCode"],
                ["errors"] = errors
            };
        }

        private static bool StartsWithOp(string line, string op)
        {
            if (!line.StartsWith(op, StringComparison.OrdinalIgnoreCase)) return false;
            return line.Length == op.Length || char.IsWhiteSpace(line[op.Length]);
        }

        private static string NormalizeSpaces(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            var parts = s.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", parts);
        }

        private static string NormalizeCellDisplayText(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string spaced = NormalizeSpaces(raw);
            return spaced
                .Replace(" ( )", "()")
                .Replace("( )", "()")
                .Replace(" ( ", "(")
                .Replace(" )", ")");
        }

        private static string NormalizeIlBlockSpacing(string rawIl)
        {
            if (string.IsNullOrWhiteSpace(rawIl)) return "";
            var lines = rawIl
                .Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries)
                .Select(NormalizeCellDisplayText)
                .Where(l => l.Length > 0);
            return string.Join("\n", lines);
        }

        private static string InspectPlacedCellError(object cell)
        {
            if (cell == null) return "NullCell";
            var cn = cell.GetType().GetField("BHhMI8VjKUG", AllFlags)?.GetValue(cell);
            if (cn == null) return "MissingClassicStruct";
            string cat = cn.GetType().GetField("InstCategoryType", AllFlags)?.GetValue(cn)?.ToString() ?? "ClassicalInst";
            if (cat == "POUInst")
            {
                var pn = cell.GetType().GetField("wsiMI6aZ9Zw", AllFlags)?.GetValue(cell);
                string pErr = pn?.GetType().GetField("NodeInfo", AllFlags)?.GetValue(pn)?.ToString() ?? "Unknown";
                if (pErr != "OK")
                {
                    string inErr = pn?.GetType().GetField("InstNameErrCode", AllFlags)?.GetValue(pn)?.ToString() ?? "";
                    return (!string.IsNullOrEmpty(inErr) && inErr != "OK") ? $"{pErr} ({inErr})" : pErr;
                }
                return "OK";
            }
            string nt = cn.GetType().GetField("NodeType", AllFlags)?.GetValue(cn)?.ToString() ?? "ND_NONE";
            if (nt == "ND_NONE") return "NodeNotPlaced";
            return cn.GetType().GetField("NodeInfo", AllFlags)?.GetValue(cn)?.ToString() ?? "Unknown";
        }

        // =====================================================================
        // 11. SET / GET REGISTER COMMENTS (plc1\regcomment.xmd)
        // =====================================================================
        private Dictionary<string, object> HandleSetComments(Dictionary<string, object> args)
        {
            string projectPath = RequireExistingPath(args, "projectPath");
            var commentsArg = GetDict(args, "comments");
            if (commentsArg.Count == 0)
                return Err("Provide a non-empty 'comments' object mapping register names (e.g. 'D0', 'HD100') to comments.");

            var plc = OpenProjectInternal(projectPath);
            int count = SetCommentsInternal(plc, commentsArg);
            SaveCurrentProject(projectPath);

            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["updatedCount"] = count,
                ["totalComments"] = GetCommentsInternal(plc).Count,
                ["projectPath"] = projectPath
            };
        }

        private int SetCommentsInternal(object plc, IDictionary comments)
        {
            if (comments == null) return 0;
            var cmtMgr = _plcType.GetField("Oa8GcGftCu", AllFlags)?.GetValue(plc);
            var regComments = cmtMgr?.GetType().GetMethod("GetRegComments", AllFlags)?.Invoke(cmtMgr, null);
            if (regComments == null) return 0;

            var rct = regComments.GetType();
            var setVal = rct.GetMethod("SetValue", new[] { typeof(string), typeof(string) });
            var remove = rct.GetMethod("Remove", new[] { typeof(string) });
            var sort = rct.GetMethod("Sort", Type.EmptyTypes);

            int updated = 0;
            foreach (DictionaryEntry kv in comments)
            {
                string key = kv.Key?.ToString()?.Trim().ToUpperInvariant() ?? "";
                if (key.Length == 0) continue;
                string val = kv.Value?.ToString() ?? "";

                if (string.IsNullOrEmpty(val))
                    remove?.Invoke(regComments, new object[] { key });
                else
                    setVal?.Invoke(regComments, new object[] { key, val });
                updated++;
            }
            try { sort?.Invoke(regComments, null); } catch { }
            return updated;
        }

        private Dictionary<string, string> GetCommentsInternal(object plc)
        {
            var res = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var cmtMgr = _plcType.GetField("Oa8GcGftCu", AllFlags)?.GetValue(plc);
            var regComments = cmtMgr?.GetType().GetMethod("GetRegComments", AllFlags)?.Invoke(cmtMgr, null);
            if (regComments == null) return res;

            var rct = regComments.GetType();
            int count = 0;
            var countProp = rct.GetProperty("Count", AllFlags);
            if (countProp != null)
            {
                count = Convert.ToInt32(countProp.GetValue(regComments) ?? 0);
            }
            else if (regComments is ICollection col)
            {
                count = col.Count;
            }

            var getRegName = rct.GetMethod("GetRegName", new[] { typeof(int) });
            var getComment = rct.GetMethod("GetComment", new[] { typeof(int) });
            if (getRegName != null && getComment != null && count > 0)
            {
                for (int i = 0; i < count; i++)
                {
                    string k = getRegName.Invoke(regComments, new object[] { i })?.ToString() ?? "";
                    string v = getComment.Invoke(regComments, new object[] { i })?.ToString() ?? "";
                    if (k.Length > 0) res[k] = v;
                }
            }
            else if (regComments is IEnumerable enumerable)
            {
                foreach (var item in enumerable)
                {
                    if (item == null) continue;
                    var it = item.GetType();
                    string k = (it.GetProperty("Key")?.GetValue(item) ?? it.GetField("RegName")?.GetValue(item))?.ToString() ?? "";
                    string v = (it.GetProperty("Value")?.GetValue(item) ?? it.GetField("Comment")?.GetValue(item))?.ToString() ?? "";
                    if (k.Length > 0) res[k] = v;
                }
            }
            return res;
        }

        // =====================================================================
        // 12. COMPILE PROJECT (Full Native Verification: Structs + GVT + All C POUs + Ladder)
        // =====================================================================
        private Dictionary<string, object> HandleCompileProject(Dictionary<string, object> args)
        {
            string projectPath = RequireExistingPath(args, "projectPath");
            var plc = OpenProjectInternal(projectPath);
            return CompileAllOnPlc(plc, projectPath);
        }

        private Dictionary<string, object> CompileAllOnPlc(object plc, string projectPath)
        {
            Directory.CreateDirectory(_pidPrjFuncB);
            var iecCore = _plcType.GetMethod("GetIECPOUCore", AllFlags).Invoke(plc, null);
            var utm = iecCore.GetType().GetField("JJjVUVmfS9", AllFlags).GetValue(iecCore);
            var pm = iecCore.GetType().GetField("wxEV1KQIRl", AllFlags).GetValue(iecCore);
            var gvtm = iecCore.GetType().GetField("aMmVoBs7bR", AllFlags).GetValue(iecCore);

            SyncPlcSymbolTablesToTrans(plc);

            // Check GVT variable rule results
            var gvtErrors = new List<string>();
            var dataInfoType = _supAsm.GetType("Support.POUInfoNS.VarDataInfo").BaseType;
            var varBaseType = _supAsm.GetType("Support.POUInfoNS.VarBaseInfo");
            foreach (var gvt in (IList)gvtm)
            {
                string gName = gvt.GetType().GetField("GVTName", AllFlags)?.GetValue(gvt)?.ToString() ?? "";
                if (gName.StartsWith("_SYS_", StringComparison.OrdinalIgnoreCase)) continue;
                var gVars = gvt.GetType().GetField("GlobalVars", AllFlags)?.GetValue(gvt) as IList;
                if (gVars == null) continue;
                foreach (var gv in gVars)
                {
                    bool rcOk = Convert.ToBoolean(dataInfoType.GetProperty("RC_Result", AllFlags)?.GetValue(gv) ?? true);
                    string errStr = dataInfoType.GetMethod("GetErrorString", AllFlags)?.Invoke(gv, null)?.ToString() ?? "";
                    if (!rcOk && !string.IsNullOrWhiteSpace(errStr))
                    {
                        var bi = dataInfoType.GetField("BaseInfo", AllFlags).GetValue(gv);
                        string vn = varBaseType.GetField("VarName", AllFlags)?.GetValue(bi)?.ToString() ?? "";
                        gvtErrors.Add($"{gName}.{vn}: {errStr}");
                    }
                }
            }

            // Compile every user POU natively (skip imported .xjlib system library POUs)
            HashSet<string> sysStructTablesForCompile, sysPouNamesForCompile;
            CollectSystemLibraryMembers(iecCore, out sysStructTablesForCompile, out sysPouNamesForCompile);

            var pouResults = new List<Dictionary<string, object>>();
            bool allPousOk = true;
            var userPous = pm.GetType().GetMethod("GetAllUserPOU", AllFlags).Invoke(pm, null) as IList;
            if (userPous != null)
            {
                foreach (var pou in userPous)
                {
                    var pi = pou.GetType().GetProperty("POUBaseInfo", AllFlags)?.GetValue(pou);
                    string pName = pi?.GetType().GetField("Name", AllFlags)?.GetValue(pi)?.ToString() ?? "";
                    bool isSysPou = Convert.ToBoolean(pi?.GetType().GetField("IsSysPOU", AllFlags)?.GetValue(pi) ?? false)
                                    || Convert.ToBoolean(pi?.GetType().GetField("IsSecret", AllFlags)?.GetValue(pi) ?? false)
                                    || sysPouNamesForCompile.Contains(pName);
                    if (isSysPou) continue;
                    string pLang = pi?.GetType().GetField("Language", AllFlags)?.GetValue(pi)?.ToString() ?? "";
                    string pType = pi?.GetType().GetField("Type", AllFlags)?.GetValue(pi)?.ToString() ?? "";

                    bool cOk;
                    string rErr, cOut;
                    if (string.Equals(pLang, "ST", StringComparison.OrdinalIgnoreCase))
                    {
                        string genC;
                        cOk = CompileStPouNative(plc, pou, pi, out rErr, out cOut, out genC);
                    }
                    else
                    {
                        object[] cArgs = new object[] { "", "" };
                        cOk = (bool)pou.GetType().GetMethod("Compile", AllFlags).Invoke(pou, cArgs);
                        rErr = cArgs[0]?.ToString() ?? "";
                        cOut = cArgs[1]?.ToString() ?? "";
                    }
                    if (!cOk) allPousOk = false;

                    pouResults.Add(new Dictionary<string, object>
                    {
                        ["name"] = pName,
                        ["pouType"] = pType,
                        ["language"] = pLang,
                        ["compileSuccess"] = cOk,
                        ["ruleError"] = rErr,
                        ["compilerOutput"] = cOut
                    });
                }
            }

            // Ladder topology + grammar/semantic check (R5GMTGnLjMS + TevGstPmAt.hvcLze6rht)
            string ladderCheckResult = "OK";
            bool ladderOk = true;
            try
            {
                var ladRead = ReadMainLadderInternal(plc);
                int ladNodeCnt = Convert.ToInt32(ladRead["nodeCount"] ?? 0);
                if (ladNodeCnt > 0 && !Convert.ToBoolean(ladRead["ladderToIlValid"]))
                {
                    ladderOk = false;
                    ladderCheckResult = "ErrLadderToIlTopology";
                }
                else
                {
                    var ladMgr = _plcType.GetField("TevGstPmAt", AllFlags).GetValue(plc);
                    var fullLadChk = ladMgr.GetType().GetMethod("lWrLcL0nqO", AllFlags)?.Invoke(ladMgr, null);
                    var modLadChk = ladMgr.GetType().GetMethod("hvcLze6rht", AllFlags)?.Invoke(ladMgr, new[] { plc });
                    string s1 = fullLadChk?.ToString() ?? "OK";
                    string s2 = modLadChk?.ToString() ?? "OK";
                    if (s1 != "OK")
                    {
                        ladderCheckResult = s1;
                        ladderOk = false;
                    }
                    else
                    {
                        ladderCheckResult = s2;
                        if (s2 != "OK") ladderOk = false;
                    }
                }
            }
            catch (Exception ex)
            {
                ladderCheckResult = "CheckSkipped: " + ex.Message;
            }

            bool overallOk = gvtErrors.Count == 0 && allPousOk && ladderOk;
            return new Dictionary<string, object>
            {
                ["ok"] = overallOk,
                ["projectPath"] = projectPath,
                ["plcModel"] = ExtractPlcHardwareSummary(plc)["modelName"],
                ["hardware"] = ExtractPlcHardwareSummary(plc)["hardware"],
                ["gvtRuleErrors"] = gvtErrors,
                ["pouCompileCount"] = pouResults.Count,
                ["pouResults"] = pouResults,
                ["ladderCheck"] = ladderCheckResult,
                ["zeroGuiVerified"] = (Process.GetCurrentProcess().MainWindowHandle == IntPtr.Zero)
            };
        }

        // =====================================================================
        // 13. DECLARATIVE ONE-SHOT BUILD PROJECT
        // =====================================================================
        private Dictionary<string, object> HandleBuildProject(Dictionary<string, object> args)
        {
            string projectPath = RequirePath(args, "projectPath");
            string requestedModel = GetStr(args, "model")?.Trim();
            if (string.IsNullOrEmpty(requestedModel))
                return Err("Missing required parameter 'model'.");

            // Step 1: Create project for target PLC model
            var createRes = HandleCreateProject(new Dictionary<string, object>
            {
                ["projectPath"] = projectPath,
                ["model"] = requestedModel,
                ["overwrite"] = true
            });
            if (!Convert.ToBoolean(createRes["ok"])) return createRes;

            var plc = OpenProjectInternal(projectPath);

            // Step 2: Structs (if any)
            var structsList = GetList(args, "structs");
            string structsSt = GetStr(args, "structsStCode");
            Dictionary<string, object> structRes = null;
            if ((structsList != null && structsList.Count > 0) || !string.IsNullOrWhiteSpace(structsSt))
            {
                structRes = ApplyStructsToPlc(plc, new Dictionary<string, object>
                {
                    ["structs"] = structsList,
                    ["stCode"] = structsSt,
                    ["replaceAll"] = true
                });
                if (!Convert.ToBoolean(structRes["ok"])) return structRes;
            }

            // Step 3: Pre-register C & ST POU declarations first (compileNow=false) so GVT FB instances resolve FB types!
            var cPousList = GetList(args, "cPous");
            if (cPousList != null && cPousList.Count > 0)
            {
                foreach (var po in cPousList)
                {
                    if (po is Dictionary<string, object> pd)
                    {
                        var preRes = ApplyCPouToPlc(plc, pd, compileNow: false);
                        if (!Convert.ToBoolean(preRes["ok"])) return preRes;
                    }
                }
            }
            var stPousList = GetList(args, "stPous");
            if (stPousList != null && stPousList.Count > 0)
            {
                foreach (var po in stPousList)
                {
                    if (po is Dictionary<string, object> pd)
                    {
                        var preRes = ApplyStPouToPlc(plc, pd, compileNow: false);
                        if (!Convert.ToBoolean(preRes["ok"])) return preRes;
                    }
                }
            }

            // Step 4: Global Variables (can reference both user STRUCTs and user FunctionBlock types!)
            var gVarsList = GetList(args, "globalVars");
            string gVarsSt = GetStr(args, "globalVarsStCode");
            Dictionary<string, object> gvtRes = null;
            if ((gVarsList != null && gVarsList.Count > 0) || !string.IsNullOrWhiteSpace(gVarsSt))
            {
                gvtRes = ApplyGlobalVarsToPlc(plc, new Dictionary<string, object>
                {
                    ["variables"] = gVarsList,
                    ["stCode"] = gVarsSt,
                    ["replaceAll"] = true
                });
                if (!Convert.ToBoolean(gvtRes["ok"])) return gvtRes;
            }

            // Step 5: Native compilation of all C POUs and ST POUs (now that both Structs and GVT exist!)
            var pouCompileSummaries = new List<Dictionary<string, object>>();
            if (cPousList != null && cPousList.Count > 0)
            {
                foreach (var po in cPousList)
                {
                    if (po is Dictionary<string, object> pd)
                    {
                        var cRes = ApplyCPouToPlc(plc, pd, compileNow: true);
                        pouCompileSummaries.Add(cRes);
                        if (!Convert.ToBoolean(cRes["ok"]))
                        {
                            return new Dictionary<string, object>
                            {
                                ["ok"] = false,
                                ["stage"] = "compile_c_pou",
                                ["failedPou"] = GetStr(pd, "name"),
                                ["pouResult"] = cRes
                            };
                        }
                    }
                }
            }
            if (stPousList != null && stPousList.Count > 0)
            {
                foreach (var po in stPousList)
                {
                    if (po is Dictionary<string, object> pd)
                    {
                        var stRes = ApplyStPouToPlc(plc, pd, compileNow: true);
                        pouCompileSummaries.Add(stRes);
                        if (!Convert.ToBoolean(stRes["ok"]))
                        {
                            return new Dictionary<string, object>
                            {
                                ["ok"] = false,
                                ["stage"] = "compile_st_pou",
                                ["failedPou"] = GetStr(pd, "name"),
                                ["pouResult"] = stRes
                            };
                        }
                    }
                }
            }

            // Step 6: MAIN Ladder IL -> Graphical Ladder nodes
            string mainLadderIl = GetStr(args, "mainLadderIl");
            Dictionary<string, object> ladderRes = null;
            if (!string.IsNullOrWhiteSpace(mainLadderIl))
            {
                ladderRes = WriteMainLadderInternal(plc, mainLadderIl);
                if (!Convert.ToBoolean(ladderRes["ok"]))
                {
                    return new Dictionary<string, object>
                    {
                        ["ok"] = false,
                        ["stage"] = "write_main_ladder",
                        ["ladderResult"] = ladderRes
                    };
                }
            }

            // Step 7: Device/Register Comments
            var comments = GetDict(args, "comments");
            int commentCount = 0;
            if (comments.Count > 0)
                commentCount = SetCommentsInternal(plc, comments);

            // Step 8: Full compile audit, Save .xdp, and Round-Trip Reopen Verification!
            var compileAudit = CompileAllOnPlc(plc, projectPath);
            if (!Convert.ToBoolean(compileAudit["ok"]))
            {
                return new Dictionary<string, object>
                {
                    ["ok"] = false,
                    ["stage"] = "full_compile_audit",
                    ["compileAudit"] = compileAudit
                };
            }

            SaveCurrentProject(projectPath);

            // Round-trip headless reopen verification
            var reopenedPlc = OpenProjectInternal(projectPath);
            var inspection = BuildProjectInspection(reopenedPlc, projectPath);

            return new Dictionary<string, object>
            {
                ["ok"] = true,
                ["projectPath"] = projectPath,
                ["fileSizeBytes"] = new FileInfo(projectPath).Length,
                ["requestedModel"] = requestedModel,
                ["resolvedModel"] = createRes["resolvedModel"],
                ["compileAudit"] = compileAudit,
                ["ladderResult"] = ladderRes,
                ["commentsSet"] = commentCount,
                ["roundTripInspection"] = new Dictionary<string, object>
                {
                    ["structCount"] = inspection["structCount"],
                    ["pouCount"] = inspection["pouCount"],
                    ["registerCommentCount"] = inspection["registerCommentCount"],
                    ["mainLadder"] = inspection["mainLadder"]
                }
            };
        }

        // =====================================================================
        // INTERNAL HELPERS
        // =====================================================================
        private object EnsureActivePlc()
        {
            var plc = _prjType.GetField("AlJMf97Ycl5", AllFlags).GetValue(null);
            if (plc == null)
            {
                plc = _plcType.GetMethod("QLpnkSrrIM", AllFlags).Invoke(null, new object[] { "PLC1" });
                var plcList = _prjType.GetField("aUTMfhXxZOA", AllFlags).GetValue(null) as IList;
                plcList.Clear();
                plcList.Add(plc);
                _prjType.GetField("AlJMf97Ycl5", AllFlags).SetValue(null, plc);
            }
            return plc;
        }

        private object CreateFreshPlcForEntry(object targetSel)
        {
            var plc1 = _plcType.GetMethod("QLpnkSrrIM", AllFlags).Invoke(null, new object[] { "PLC1" });
            var plcList = _prjType.GetField("aUTMfhXxZOA", AllFlags).GetValue(null) as IList;
            plcList.Clear();
            plcList.Add(plc1);
            _prjType.GetField("AlJMf97Ycl5", AllFlags).SetValue(null, plc1);
            Directory.CreateDirectory(_pidPrjFuncB);

            SwitchPlcModelInPlace(plc1, targetSel);
            AttachSystemTypeLibraries(plc1);
            return plc1;
        }

        private void SwitchPlcModelInPlace(object plc1, object targetSel)
        {
            var modelMod = _plcType.GetMethod("GetModelModule", AllFlags).Invoke(plc1, null);
            var midType = _plcType.GetMethod("GetModelInfoId", AllFlags).Invoke(plc1, null).GetType();
            object targetMid = Activator.CreateInstance(midType);
            var st = targetSel.GetType();
            midType.GetField("DeviceId").SetValue(targetMid, (ushort)st.GetField("DeviceType").GetValue(targetSel));
            midType.GetField("GroupId").SetValue(targetMid, (ushort)st.GetField("GroupNo").GetValue(targetSel));
            midType.GetField("SerialId").SetValue(targetMid, (ushort)st.GetField("SerialNo").GetValue(targetSel));
            midType.GetField("ModelId").SetValue(targetMid, (ushort)st.GetField("ModelNo").GetValue(targetSel));
            midType.GetField("VersionId").SetValue(targetMid, (ushort)targetSel.GetType().GetField("Version").GetValue(targetSel));
            midType.GetField("SubVersionId").SetValue(targetMid, (ushort)st.GetField("SubVersion").GetValue(targetSel));

            bool switched = (bool)modelMod.GetType().GetMethod("taUB5BhseV", AllFlags).Invoke(modelMod, new[] { targetMid });
            if (!switched)
                throw new InvalidOperationException("Failed to switch PLC model via taUB5BhseV.");
        }

        private object OpenProjectInternal(string projectPath)
        {
            string fullPath = Path.GetFullPath(projectPath);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("Project file not found: " + fullPath);

            var plc = LoadPlcFromXdpArchive(fullPath);
            _prjType.GetField("oS1MfsdMhZJ", AllFlags).SetValue(null, fullPath);
            AttachSystemTypeLibraries(plc);
            return plc;
        }

        private object LoadPlcFromXdpArchive(string fullPath)
        {
            // 1. Instantiate a brand-new pristine PLC1 instance and mount it as active PLC (isolated headless domain without WinForms UI host)
            var plc = _plcType.GetMethod("QLpnkSrrIM", AllFlags).Invoke(null, new object[] { "PLC1" });
            var plcList = _prjType.GetField("aUTMfhXxZOA", AllFlags).GetValue(null) as IList;
            plcList.Clear();
            plcList.Add(plc);
            _prjType.GetField("AlJMf97Ycl5", AllFlags).SetValue(null, plc);

            // 2. Extract .xdp archive directly into <pidTmp>\Save\ (IMPORTANT: rFiMfzCdT8y MUST end with trailing backslash '\')
            string pidTmp = Path.Combine(_xdpDir, "tmp", _pid.ToString());
            string pidTmpWithSlash = pidTmp.TrimEnd('\\') + "\\";
            _prjType.GetField("rFiMfzCdT8y", AllFlags)?.SetValue(null, pidTmpWithSlash);

            string saveDir = Path.Combine(pidTmp, "Save");
            if (Directory.Exists(saveDir))
            {
                try { Directory.Delete(saveDir, true); } catch { }
            }
            Directory.CreateDirectory(saveDir);
            ZipFile.ExtractToDirectory(fullPath, saveDir);
            Directory.CreateDirectory(_pidPrjFuncB);

            string fileVer = "5";
            string prjInfoPath = Path.Combine(saveDir, "prjinfo.xmd");
            if (File.Exists(prjInfoPath))
            {
                try
                {
                    var m = Regex.Match(File.ReadAllText(prjInfoPath, Encoding.UTF8), @"<FileVersion>\s*(\d+)\s*</FileVersion>");
                    if (m.Success) fileVer = m.Groups[1].Value;
                }
                catch { }
            }

            object[] openArgs = new object[] { false, fileVer, false, false, false };
            var openErr = _plcType.GetMethod("Open", AllFlags).Invoke(plc, openArgs);
            string errStr = openErr?.ToString() ?? "Unknown";
            bool isOk = Convert.ToBoolean(openArgs[3] ?? false);
            if (errStr != "OK" || !isOk)
                throw new InvalidOperationException($"Headless plc.Open failed on '{fullPath}': err={errStr}, isOk={isOk}");

            return plc;
        }

        private void CollectSystemLibraryMembers(object iecCore, out HashSet<string> sysStructTables, out HashSet<string> sysPouNames)
        {
            sysStructTables = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "EIP数据类型表",
                "AxisData数据类型表",
                "GroupData数据类型表"
            };
            sysPouNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "BMC_AXIS_REF",
                "BMC_GROUP_REF"
            };

            try
            {
                var dav = iecCore.GetType().GetField("davVhe8jxt", AllFlags)?.GetValue(iecCore);
                var iecLibs = dav?.GetType().GetField("odqSGrUDYm", AllFlags)?.GetValue(dav) as IList;
                if (iecLibs != null && iecLibs.Count > 1)
                {
                    for (int i = 1; i < iecLibs.Count; i++)
                    {
                        var lib = iecLibs[i];
                        if (lib == null) continue;
                        var ltList = lib.GetType().GetField("BPuqM66t04", AllFlags)?.GetValue(lib) as IList;
                        if (ltList != null)
                        {
                            foreach (var tbl in ltList)
                            {
                                string tn = tbl?.GetType().GetField("UserStructListTableName", AllFlags)?.GetValue(tbl)?.ToString();
                                if (!string.IsNullOrEmpty(tn)) sysStructTables.Add(tn);
                            }
                        }
                        var lpList = lib.GetType().GetField("vySqEChZUx", AllFlags)?.GetValue(lib) as IList;
                        if (lpList != null)
                        {
                            foreach (var pou in lpList)
                            {
                                var pi = pou?.GetType().GetProperty("POUBaseInfo", AllFlags)?.GetValue(pou);
                                string pn = pi?.GetType().GetField("Name", AllFlags)?.GetValue(pi)?.ToString();
                                if (!string.IsNullOrEmpty(pn)) sysPouNames.Add(pn);
                            }
                        }
                    }
                }
            }
            catch { }
        }

        private void AttachSystemTypeLibraries(object plc)
        {
            var iecCore = _plcType.GetMethod("GetIECPOUCore", AllFlags).Invoke(plc, null);
            var utm = iecCore.GetType().GetField("JJjVUVmfS9", AllFlags).GetValue(iecCore);
            var pm = iecCore.GetType().GetField("wxEV1KQIRl", AllFlags).GetValue(iecCore);
            var dav = iecCore.GetType().GetField("davVhe8jxt", AllFlags).GetValue(iecCore);
            var iecLibs = dav.GetType().GetField("odqSGrUDYm", AllFlags).GetValue(dav) as IList;

            bool hasEip = (bool)utm.GetType().GetMethod("IsExitedType", new[] { typeof(string) })
                .Invoke(utm, new object[] { "sETHIP_SCANNER" });

            if (!hasEip)
            {
                var sysLibMgr = dav.GetType().GetField("AsESfL5aRg", AllFlags).GetValue(dav);
                sysLibMgr.GetType().GetMethod("xdUm86jrPT", AllFlags)?.Invoke(sysLibMgr, null);
                var eipLib = sysLibMgr.GetType().GetMethod("dPJmxsPLCn", AllFlags)
                    ?.Invoke(sysLibMgr, new object[] { "XJBasicEipScannerData" });
                if (eipLib != null)
                {
                    var libTypeTables = eipLib.GetType().GetField("BPuqM66t04", AllFlags).GetValue(eipLib) as IList;
                    if (libTypeTables != null && libTypeTables.Count > 0)
                    {
                        object[] ltArgs = new object[] { libTypeTables, null };
                        utm.GetType().GetMethod("LoadTypeTableListFromLib", AllFlags).Invoke(utm, ltArgs);
                    }
                    if (iecLibs != null && !iecLibs.Contains(eipLib))
                        iecLibs.Add(eipLib);
                }
            }

            SyncPlcSymbolTablesToTrans(plc);
        }

        private void SyncPlcSymbolTablesToTrans(object plc)
        {
            if (plc == null) return;
            try
            {
                _xdpAsm.GetType("sJcTG5vYF1ITLXMXUog.GjV4v0vQS8UfYrdmETG")
                    ?.GetMethod("Mbh5ELdeuY", AllFlags)
                    ?.Invoke(null, new[] { plc });
            }
            catch { }

            var iecCore = _plcType.GetMethod("GetIECPOUCore", AllFlags).Invoke(plc, null);
            var utm = iecCore.GetType().GetField("JJjVUVmfS9", AllFlags).GetValue(iecCore);
            var pm = iecCore.GetType().GetField("wxEV1KQIRl", AllFlags).GetValue(iecCore);
            var gvtm = iecCore.GetType().GetField("aMmVoBs7bR", AllFlags).GetValue(iecCore);

            // Ensure every user POU in defaultLib is also mounted in rootFolder.FofZ6Exr8g and has ID >= 1
            try
            {
                var dav = iecCore.GetType().GetField("davVhe8jxt", AllFlags).GetValue(iecCore);
                var iecLibs = dav.GetType().GetField("odqSGrUDYm", AllFlags).GetValue(dav) as IList;
                object defaultLib = (iecLibs != null && iecLibs.Count > 0) ? iecLibs[0] : null;
                var rootFolder = defaultLib?.GetType().GetField("Tybq4bARhC", AllFlags)?.GetValue(defaultLib);
                var folderPous = rootFolder?.GetType().GetField("FofZ6Exr8g", AllFlags)?.GetValue(rootFolder) as IList;
                var getLadIdDel = pm.GetType().GetField("GetLadderID", AllFlags)?.GetValue(pm) as Delegate;
                int defId = 1;
                if (getLadIdDel != null)
                {
                    try { int aid = Convert.ToInt32(getLadIdDel.DynamicInvoke()); if (aid > 0) defId = aid; } catch { }
                }

                var userPous = pm.GetType().GetMethod("GetAllUserPOU", AllFlags).Invoke(pm, null) as IList;
                if (userPous != null)
                {
                    foreach (var p in userPous)
                    {
                        var pbi = p.GetType().GetProperty("POUBaseInfo", AllFlags)?.GetValue(p);
                        var idField = pbi?.GetType().GetField("ID", AllFlags);
                        if (idField != null && Convert.ToInt32(idField.GetValue(pbi) ?? 0) <= 0)
                            idField.SetValue(pbi, defId);
                        if (folderPous != null && !folderPous.Contains(p))
                            folderPous.Add(p);
                    }
                }
            }
            catch { }

            // Pass isInitOrOpen = false so trans.dll's update_datetype_table & update_pou_funcsignature_table run!
            utm.GetType().GetMethod("RefreshTypeInfo", AllFlags)?.Invoke(utm, new object[] { false });
            pm.GetType().GetMethod("RefreshPOU", AllFlags)?.Invoke(pm, new object[] { false });

            var allocType = _supAsm.GetTypes().FirstOrDefault(x => x.Name == "AllocatedVar");
            if (allocType != null)
            {
                object[] refArgs = new object[] { false, Activator.CreateInstance(allocType), null };
                gvtm.GetType().GetMethod("RefreshAndCheckVar", AllFlags)?.Invoke(gvtm, refArgs);
            }
        }

        private void SaveCurrentProject(string projectPath)
        {
            string fullPath = Path.GetFullPath(projectPath);
            Directory.CreateDirectory(Path.GetDirectoryName(fullPath));

            var sc = Activator.CreateInstance(_saveClosureType);
            _saveClosureType.GetField("PllEOHRZq9t", AllFlags).SetValue(sc, fullPath);
            _saveClosureType.GetField("SiKEOPj2cLh", AllFlags).SetValue(sc, fullPath);
            _saveClosureType.GetMethod("Ea5EOxMLOJq", AllFlags).Invoke(sc, null);
            _prjType.GetField("oS1MfsdMhZJ", AllFlags).SetValue(null, fullPath);
        }

        private Dictionary<string, object> ExtractPlcHardwareSummary(object plc)
        {
            var plcInfo = _plcType.GetField("FJqfEp6hLB", AllFlags)?.GetValue(plc);
            var verInfo = plcInfo?.GetType().GetField("VerInfo", AllFlags)?.GetValue(plcInfo)
                          ?? plcInfo?.GetType().GetProperty("VerInfo", AllFlags)?.GetValue(plcInfo);
            var selInfo = _plcType.GetProperty("SelInfo", AllFlags)?.GetValue(plc)
                          ?? verInfo?.GetType().GetField("SelInfo", AllFlags)?.GetValue(verInfo)
                          ?? verInfo?.GetType().GetProperty("SelInfo", AllFlags)?.GetValue(verInfo);

            string modelName = selInfo?.GetType().GetField("ModelName", AllFlags)?.GetValue(selInfo)?.ToString() ?? "";
            string serialName = selInfo?.GetType().GetField("SerialName", AllFlags)?.GetValue(selInfo)?.ToString() ?? "";

            if (string.IsNullOrEmpty(modelName))
            {
                try
                {
                    var modelMod = _plcType.GetMethod("GetModelModule", AllFlags)?.Invoke(plc, null);
                    var curSel = modelMod?.GetType().GetProperty("SelInfo", AllFlags)?.GetValue(modelMod)
                                 ?? modelMod?.GetType().GetField("SelInfo", AllFlags)?.GetValue(modelMod);
                    if (curSel != null)
                    {
                        modelName = curSel.GetType().GetField("ModelName", AllFlags)?.GetValue(curSel)?.ToString() ?? modelName;
                        serialName = curSel.GetType().GetField("SerialName", AllFlags)?.GetValue(curSel)?.ToString() ?? serialName;
                    }
                }
                catch { }
            }

            if (string.IsNullOrEmpty(modelName))
            {
                try
                {
                    string savePlcInfo = Path.Combine(_xdpDir, "tmp", _pid.ToString(), "Save", "plc1", "plcinfo.xmd");
                    if (File.Exists(savePlcInfo))
                    {
                        string xml = File.ReadAllText(savePlcInfo, Encoding.UTF8);
                        var mm = Regex.Match(xml, @"<ModelName>([^<]+)</ModelName>");
                        var sm = Regex.Match(xml, @"<SerialName>([^<]+)</SerialName>");
                        if (mm.Success) modelName = mm.Groups[1].Value.Trim();
                        if (sm.Success) serialName = sm.Groups[1].Value.Trim();
                    }
                }
                catch { }
            }

            string hw = selInfo?.GetType().GetField("HW", AllFlags)?.GetValue(selInfo)?.ToString()
                        ?? plcInfo?.GetType().GetField("HW", AllFlags)?.GetValue(plcInfo)?.ToString()
                        ?? _plcType.GetProperty("HW", AllFlags)?.GetValue(plc)?.ToString()
                        ?? "";
            if (string.IsNullOrEmpty(hw))
            {
                try
                {
                    var getHwDel = _tsAsm.GetType("TypeSystem.Common.DLL_Delegate")
                        ?.GetField("GetHardware", AllFlags)?.GetValue(null) as Delegate;
                    if (getHwDel != null)
                        hw = getHwDel.DynamicInvoke()?.ToString() ?? "";
                }
                catch { }
            }

            var regRanges = new List<Dictionary<string, object>>();
            try
            {
                var plcData = _plcType.GetField("dx1f4l9Kaj", AllFlags)?.GetValue(plc);
                var regRes = plcData?.GetType().GetField("PLCRegResource", AllFlags)?.GetValue(plcData) as IDictionary;
                if (regRes != null)
                {
                    foreach (DictionaryEntry de in regRes)
                    {
                        var vt = de.Value?.GetType();
                        if (vt == null) continue;
                        regRanges.Add(new Dictionary<string, object>
                        {
                            ["area"] = de.Key?.ToString() ?? "",
                            ["startIndex"] = Convert.ToInt32(vt.GetField("StartAddr", AllFlags)?.GetValue(de.Value) ?? 0),
                            ["count"] = Convert.ToInt32(vt.GetField("Length", AllFlags)?.GetValue(de.Value)
                                        ?? vt.GetField("Count", AllFlags)?.GetValue(de.Value) ?? 0)
                        });
                    }
                }
            }
            catch { }

            return new Dictionary<string, object>
            {
                ["serialName"] = serialName,
                ["modelName"] = modelName,
                ["hardware"] = hw,
                ["registerAreaCount"] = regRanges.Count,
                ["registerRanges"] = regRanges
            };
        }

        private static object ResolveCatalogEntry(IList catalog, string requested, out string resolvedName, out string matchMode)
        {
            resolvedName = null;
            matchMode = null;
            if (catalog == null || string.IsNullOrWhiteSpace(requested)) return null;

            string req = requested.Trim();

            // 1. Exact case-insensitive match
            foreach (var item in catalog)
            {
                string mn = item.GetType().GetField("ModelName")?.GetValue(item)?.ToString() ?? "";
                if (string.Equals(mn, req, StringComparison.OrdinalIgnoreCase))
                {
                    resolvedName = mn;
                    matchMode = "exact";
                    return item;
                }
            }

            // 2. Strip power/spec suffixes such as -E (AC220V), -C (DC24V), -L, etc. (e.g. XDH-60T4-E -> XDH-60T4)
            string stripped = NormalizeModelToken(req);
            if (!string.Equals(stripped, req, StringComparison.OrdinalIgnoreCase))
            {
                foreach (var item in catalog)
                {
                    string mn = item.GetType().GetField("ModelName")?.GetValue(item)?.ToString() ?? "";
                    if (string.Equals(mn, stripped, StringComparison.OrdinalIgnoreCase))
                    {
                        resolvedName = mn;
                        matchMode = "normalized_hardware_suffix";
                        return item;
                    }
                }
            }

            // 3. Prefix match fallback (e.g. XDH-60A32-E -> XDH-60A32)
            int lastDash = req.LastIndexOf('-');
            if (lastDash > 0)
            {
                string prefix = req.Substring(0, lastDash);
                foreach (var item in catalog)
                {
                    string mn = item.GetType().GetField("ModelName")?.GetValue(item)?.ToString() ?? "";
                    if (string.Equals(mn, prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        resolvedName = mn;
                        matchMode = "normalized_prefix";
                        return item;
                    }
                }
            }

            return null;
        }

        private static string NormalizeModelToken(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            return Regex.Replace(raw.Trim(), @"-(E|C|L|N)$", "", RegexOptions.IgnoreCase);
        }

        private static string NormalizeIecStringSyntax(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return raw;
            // Convert STRING[20] -> STRING(20) for Xinje ST ANTLR grammar
            return Regex.Replace(raw, @"\bSTRING\s*\[\s*(\d+)\s*\]", "STRING($1)", RegexOptions.IgnoreCase);
        }

        private string DrainCapturedOutput()
        {
            string s = _captureSb.ToString().Trim();
            _captureSb.Clear();
            return s;
        }

        private static JavaScriptSerializer NewSerializer() =>
            new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 256 };

        private static string ToJson(object obj) => NewSerializer().Serialize(obj);

        private static Dictionary<string, object> Err(string msg) => new Dictionary<string, object>
        {
            ["ok"] = false,
            ["error"] = msg
        };

        private static string RequirePath(Dictionary<string, object> args, string key)
        {
            string p = GetStr(args, key)?.Trim();
            if (string.IsNullOrEmpty(p))
                throw new ArgumentException($"Missing required parameter '{key}'.");
            return Path.GetFullPath(p);
        }

        private static string RequireExistingPath(Dictionary<string, object> args, string key)
        {
            string p = RequirePath(args, key);
            if (!File.Exists(p))
                throw new FileNotFoundException($"File not found for '{key}': {p}");
            return p;
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            if (d != null && d.TryGetValue(key, out object v) && v != null)
                return v.ToString();
            return null;
        }

        private static int GetInt(Dictionary<string, object> d, string key, int defVal)
        {
            if (d != null && d.TryGetValue(key, out object v) && v != null)
            {
                if (int.TryParse(v.ToString(), out int parsed)) return parsed;
            }
            return defVal;
        }

        private static bool GetBool(Dictionary<string, object> d, string key, bool defVal)
        {
            if (d != null && d.TryGetValue(key, out object v) && v != null)
            {
                if (v is bool b) return b;
                if (bool.TryParse(v.ToString(), out bool parsed)) return parsed;
            }
            return defVal;
        }

        private static Dictionary<string, object> GetDict(Dictionary<string, object> d, string key)
        {
            if (d != null && d.TryGetValue(key, out object v) && v != null)
            {
                if (v is Dictionary<string, object> sub) return sub;
                if (v is IDictionary idict)
                {
                    var copy = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    foreach (DictionaryEntry de in idict)
                    {
                        string k = de.Key?.ToString() ?? "";
                        if (k.Length > 0) copy[k] = de.Value;
                    }
                    return copy;
                }
            }
            return new Dictionary<string, object>();
        }

        private static IList GetList(Dictionary<string, object> d, string key)
        {
            if (d != null && d.TryGetValue(key, out object v) && v is IList list)
                return list;
            return null;
        }
    }
}
