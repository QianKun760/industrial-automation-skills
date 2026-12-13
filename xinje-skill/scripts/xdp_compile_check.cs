using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.Serialization.Formatters.Binary;
using System.Xml;
using Compile;
using Compile.CheckRules.LexRule;
using Compile.ModelInfo;

public class XdpModelDataSource : IGetDataSource {
    private readonly List<Inst> _insts;
    private readonly List<RegInfo> _regs;
    private readonly List<string> _cfgBlocks;
    private readonly List<string> _sBlocks;

    public XdpModelDataSource(List<Inst> insts, List<RegInfo> regs, List<string> cfgBlocks, List<string> sBlocks) {
        _insts = insts;
        _regs = regs;
        _cfgBlocks = cfgBlocks;
        _sBlocks = sBlocks;
    }

    public List<string> GetDefinedSBlocks() { return _sBlocks; }
    public List<string> GetDefinedCfgBlocks() { return _cfgBlocks; }
    public ModuleInfo GetSupportEXInfo() { return new ModuleInfo(); }
    public ModuleInfo GetSupportEDInfo() { return new ModuleInfo(); }
    public ModuleInfo GetSupportBDInfo() { return new ModuleInfo(); }
    public ModuleInfo GetSupportPulseInfo() { return new ModuleInfo(); }
    public ModuleInfo GetSupportSerialInfo() { return new ModuleInfo(); }
    public TgInfo GetSupportTGNum() { return new TgInfo(); }
    public List<string> GetUsedEXModules() { return new List<string>(); }
    public List<string> GetUsedEDModules() { return new List<string>(); }
    public List<string> GetUsedBDModules() { return new List<string>(); }
    public List<string> GetUsedPulses() { return new List<string>(); }
    public List<string> GetUsedSerials() { return new List<string>(); }
    public TgInfo GetUsedTGNum() { return new TgInfo(); }
    public List<Inst> GetDefinedCFuncs() { return new List<Inst>(); }
    public List<Inst> GetInstInfo() { return _insts; }
    public List<Inst> GetCfgBlocks() { return new List<Inst>(); }
    public List<RegInfo> GetRegInfos() { return _regs; }
    public Dictionary<string, InstLimits> GetSpecialLimit() { return new Dictionary<string, InstLimits>(); }
}

public class XdpCompileChecker : MarshalByRefObject {
    public int Verify(string xdpPath, string xdpDir) {
        try {
            if (!File.Exists(xdpPath)) {
                Console.WriteLine("ERROR: File not found: " + xdpPath);
                return 2;
            }

            // 1. Read plcinfo.xmd, ladmodules.xmd, and usertypelist.xmd from XDP archive
            string plcInfoXml = null;
            string ladModXml = null;
            string userTypeXml = null;
            using (var zip = ZipFile.OpenRead(xdpPath)) {
                foreach (var entry in zip.Entries) {
                    string fn = entry.FullName.Replace('\\', '/');
                    if (fn.Equals("plc1/plcinfo.xmd", StringComparison.OrdinalIgnoreCase)) {
                        using (var sr = new StreamReader(entry.Open())) plcInfoXml = sr.ReadToEnd();
                    } else if (fn.Equals("plc1/ladmodules.xmd", StringComparison.OrdinalIgnoreCase)) {
                        using (var sr = new StreamReader(entry.Open())) ladModXml = sr.ReadToEnd();
                    } else if (fn.Equals("plc1/usertypelist.xmd", StringComparison.OrdinalIgnoreCase)) {
                        using (var sr = new StreamReader(entry.Open())) userTypeXml = sr.ReadToEnd();
                    }
                }
            }
            if (plcInfoXml == null || ladModXml == null) {
                Console.WriteLine("ERROR: Missing plc1/plcinfo.xmd or plc1/ladmodules.xmd");
                return 2;
            }
            int preErrors = 0;
            if (userTypeXml != null) {
                var utDoc = new XmlDocument();
                utDoc.LoadXml(userTypeXml);
                var utNodes = utDoc.SelectNodes("//UserStructTypeList/*");
                if (utNodes != null) {
                    foreach (XmlNode ut in utNodes) {
                        var tName = ut.SelectSingleNode(".//TypeName");
                        var mems = ut.SelectNodes(".//Members/*");
                        if (tName == null || string.IsNullOrWhiteSpace(tName.InnerText) || mems == null || mems.Count == 0) {
                            Console.WriteLine("  [USERTYPE ERROR] Empty or 0-member struct entry in plc1/usertypelist.xmd!");
                            preErrors++;
                        }
                    }
                }
            }

            var piDoc = new XmlDocument();
            piDoc.LoadXml(plcInfoXml);
            ushort devId = ushort.Parse(piDoc.SelectSingleNode("//SelInfo/DeviceType").InnerText);
            ushort grpId = ushort.Parse(piDoc.SelectSingleNode("//SelInfo/GroupNo").InnerText);
            ushort serId = ushort.Parse(piDoc.SelectSingleNode("//SelInfo/SerialNo").InnerText);
            ushort modId = ushort.Parse(piDoc.SelectSingleNode("//SelInfo/ModelNo").InnerText);
            string modName = piDoc.SelectSingleNode("//SelInfo/ModelName").InnerText;
            Console.WriteLine(string.Format("Model: {0} (Dev={1}, Grp={2}, Ser={3}, Mod={4})", modName, devId, grpId, serId, modId));

            // 2. Load official XDPPro ModelManager and InstInfo.data
            var mfAsm = Assembly.LoadFrom(Path.Combine(xdpDir, "ModelFuncVersionManager.dll"));
            var xdpAsm = Assembly.LoadFrom(Path.Combine(xdpDir, "XDPPro.exe"));

            var mmType = mfAsm.GetType("ModelFuncVersionManager.Core.ModelManager");
            var mm = mmType.GetMethod("GetInstance").Invoke(null, null);
            var mLat = mmType.GetMethod("TryGetLatestModelInfoId");
            var mnidType = mLat.GetParameters()[0].ParameterType;
            var nid = Activator.CreateInstance(mnidType);
            mnidType.GetField("DeviceId").SetValue(nid, devId);
            mnidType.GetField("GroupId").SetValue(nid, grpId);
            mnidType.GetField("SerialId").SetValue(nid, serId);
            mnidType.GetField("ModelId").SetValue(nid, modId);
            object[] latArgs = new object[] { nid, null };
            bool modelOk = (bool)mLat.Invoke(mm, latArgs);
            if (!modelOk) {
                Console.WriteLine("ERROR: Model not found in XDPPro ModelManager!");
                return 2;
            }
            object mid = latArgs[1];

            // Supported instruction codes for this exact PLC model
            object[] sargs = new object[] { mid, null };
            mmType.GetMethod("GetSupportInsts").Invoke(mm, sargs);
            var supSet = new HashSet<ushort>();
            foreach (ushort code in (IList)sargs[1]) supSet.Add(code);

            // Load official instruction table from Serial/InstInfo.xml + Serial/InstCode.ini (100% read-only, no binary cache needed)
            var codeMap = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase);
            string instCodeIni = Path.Combine(xdpDir, "Serial", "InstCode.ini");
            if (File.Exists(instCodeIni)) {
                foreach (var ln in File.ReadAllLines(instCodeIni)) {
                    var s = ln.Trim();
                    int eq = s.IndexOf('=');
                    if (eq > 0 && !s.StartsWith(";") && !s.StartsWith("[")) {
                        string k = s.Substring(0, eq).Trim();
                        string v = s.Substring(eq + 1).Split(';')[0].Trim();
                        ushort num;
                        if (ushort.TryParse(v, out num)) codeMap[k] = num;
                    }
                }
            }
            var instDoc = new XmlDocument();
            instDoc.Load(Path.Combine(xdpDir, "Serial", "InstInfo.xml"));
            var instList = new List<Inst>();
            var instCodeByName = new Dictionary<string, ushort>(StringComparer.OrdinalIgnoreCase);

            foreach (XmlNode item in instDoc.SelectNodes("//InstInfoStruct")) {
                string interName = item.SelectSingleNode("OperatorCode") != null ? item.SelectSingleNode("OperatorCode").InnerText.Trim() : "";
                string userName = item.SelectSingleNode("UserOperatorStr") != null ? item.SelectSingleNode("UserOperatorStr").InnerText.Trim() : "";
                if (string.IsNullOrEmpty(userName)) userName = interName;
                if (string.IsNullOrEmpty(interName) || interName == "None") continue;

                ushort code;
                if (!codeMap.TryGetValue(interName, out code)) code = 0;
                if (code != 0 && !supSet.Contains(code)) continue;

                var ci = new Inst();
                ci.InstCode = code;
                ci.InstName = userName;
                ci.InterInstName = interName;
                ci.InstClass = int.Parse(item.SelectSingleNode("InstClass").InnerText);
                ci.OperatorClass = (Support.InstInfoNS.OperatorClassEnum)Enum.Parse(typeof(Support.InstInfoNS.OperatorClassEnum), item.SelectSingleNode("OperatorClass").InnerText);
                ci.InstType = (Support.InstInfoNS.InstTypeEnum)Enum.Parse(typeof(Support.InstInfoNS.InstTypeEnum), item.SelectSingleNode("InstType").InnerText);
                ci.InputType = (Support.InstInfoNS.InputTypeEnum)Enum.Parse(typeof(Support.InstInfoNS.InputTypeEnum), item.SelectSingleNode("InputType").InnerText);
                ci.TriggerType = (Support.InstInfoNS.TriggerTypeEnum)Enum.Parse(typeof(Support.InstInfoNS.TriggerTypeEnum), item.SelectSingleNode("TriggerType").InnerText);
                ci.ConditionNum = byte.Parse(item.SelectSingleNode("ConditionNum").InnerText);
                ci.IsHTG = byte.Parse(item.SelectSingleNode("TGPos").InnerText);
                ci.InstPermit = (Support.InstInfoNS.InstPermitType)Enum.Parse(typeof(Support.InstInfoNS.InstPermitType), item.SelectSingleNode("InstPermit").InnerText);
                ci.Operands = new List<Operand>();

                foreach (XmlNode op in item.SelectNodes("Operand/Operand_InfoStruct")) {
                    var co = new Operand();
                    co.DataUnit = byte.Parse(op.SelectSingleNode("DataUnit").InnerText);
                    co.ConstType = byte.Parse(op.SelectSingleNode("ConstantType").InnerText);
                    var lt = op.SelectSingleNode("LabelType");
                    co.LabelType = (lt != null && !string.IsNullOrEmpty(lt.InnerText)) ? byte.Parse(lt.InnerText) : (byte)0;
                    co.OperandInfos = new OperandInfo();
                    co.OperandInfos.OperTypes = new List<Support.InstInfoNS.OperandTypeEnum>();
                    co.OperandInfos.BitTypes = new List<Support.InstInfoNS.InternalRegTypeEnum>();
                    co.OperandInfos.WordTypes = new List<Support.InstInfoNS.InternalRegTypeEnum>();
                    foreach (XmlNode x in op.SelectNodes("Object/OperandType/OperandTypeEnum")) {
                        try { co.OperandInfos.OperTypes.Add((Support.InstInfoNS.OperandTypeEnum)Enum.Parse(typeof(Support.InstInfoNS.OperandTypeEnum), x.InnerText)); } catch {}
                    }
                    foreach (XmlNode x in op.SelectNodes("Object/BitObjType/InternalRegTypeEnum")) {
                        try { co.OperandInfos.BitTypes.Add((Support.InstInfoNS.InternalRegTypeEnum)Enum.Parse(typeof(Support.InstInfoNS.InternalRegTypeEnum), x.InnerText)); } catch {}
                    }
                    foreach (XmlNode x in op.SelectNodes("Object/WordObjType/InternalRegTypeEnum")) {
                        try { co.OperandInfos.WordTypes.Add((Support.InstInfoNS.InternalRegTypeEnum)Enum.Parse(typeof(Support.InstInfoNS.InternalRegTypeEnum), x.InnerText)); } catch {}
                    }
                    ci.Operands.Add(co);
                }
                instList.Add(ci);
                if (!instCodeByName.ContainsKey(userName)) instCodeByName[userName] = code;
            }

            // Build Register Infos from ModelManager.GetCommonRegRanges
            var regMap = new Dictionary<int, RegInfo>();
            object[] rargs = new object[] { mid, null };
            foreach (var m in mmType.GetMethods()) {
                if (m.Name == "GetCommonRegRanges" && m.GetParameters().Length == 2) {
                    m.Invoke(mm, rargs);
                    break;
                }
            }
            var rawRegs = (IList)rargs[1];
            foreach (var r in rawRegs) {
                var rt = r.GetType();
                var regEnumVal = rt.GetField("RegType").GetValue(r);
                int rtype = Convert.ToInt32(regEnumVal);
                string rname = regEnumVal.ToString();
                int rmin = Convert.ToInt32(rt.GetField("Min").GetValue(r));
                int rmax = Convert.ToInt32(rt.GetField("Max").GetValue(r));
                RegInfo ri;
                if (!regMap.TryGetValue(rtype, out ri)) {
                    ri = new RegInfo();
                    ri.RegType = rtype;
                    ri.RegName = rname;
                    ri.InterRegName = rname;
                    ri.IsBit = (rtype < 128) ? 1 : 0;
                    ri.CarryUnit = (rname == "X" || rname == "Y") ? 8 : 10;
                    ri.RegRanges = new List<RegRange>();
                    regMap[rtype] = ri;
                }
                var rr = new RegRange();
                rr.Min = rmin;
                rr.Max = rmax;
                ri.RegRanges.Add(rr);
            }
            var regList = new List<RegInfo>(regMap.Values);

            var ds = new XdpModelDataSource(instList, regList, new List<string>(), new List<string>());
            ModelInfos.SetGetDataFunc(ds);
            Console.WriteLine(string.Format("Loaded {0} model instructions, {1} register families.", instList.Count, regList.Count));

            // 3. Parse ladder modules and verify EVERY node + full LadToInst
            var lmDoc = new XmlDocument();
            lmDoc.LoadXml(ladModXml);
            var mods = lmDoc.SelectNodes("//LadModuleInfo");
            int totalErrors = preErrors;

            foreach (XmlNode mod in mods) {
                string cap = mod.SelectSingleNode("Caption").InnerText;
                string cn = mod.SelectSingleNode("LadNodes/CompressLadNodes").InnerText;
                string cl = mod.SelectSingleNode("LadNodes/CompressLines").InnerText;

                var nodeGrid = new List<Node>();
                int editErrors = 0;

                // Parse CompressLadNodes
                foreach (var rawLine in cn.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)) {
                    int colon = rawLine.IndexOf(':');
                    if (colon < 0) continue;
                    int row = int.Parse(rawLine.Substring(0, colon));
                    string body = rawLine.Substring(colon + 1);
                    var tokens = body.Split(',');
                    for (int i = 0; i + 3 < tokens.Length; i += 4) {
                        if (string.IsNullOrEmpty(tokens[i])) break;
                        int col = int.Parse(tokens[i]);
                        int bf = int.Parse(tokens[i + 1]);
                        int ntype = int.Parse(tokens[i + 2]);
                        string instRaw = tokens[i + 3];
                        string instClean = instRaw.Replace('\t', ' ').Trim();

                        var node = new Node();
                        node.Position = new Point(row, col);
                        node.ConnectLineType = (Support.LadNodeNS.ConnectLineTypeEnum)bf;
                        node.NodeType = (Support.LadNodeNS.NodeTypeEnum)ntype;
                        node.StrInstList = instClean;

                        // Skip comments (25) and GROUP/GROUPE (14) and right half of 2-cell compare contacts for EditNode
                        bool isRightHalf = (ntype == 5 || ntype == 7 || ntype == 9 || ntype == 11 || ntype == 27 || ntype == 29 ||
                                            ntype == 34 || ntype == 36 || ntype == 38 || ntype == 40 || ntype == 42 || ntype == 44 ||
                                            ntype == 47 || ntype == 49 || ntype == 51 || ntype == 53 || ntype == 55 || ntype == 57);
                        if (ntype != 25 && ntype != 14 && !isRightHalf) {
                            string opHead = instClean.Split(' ')[0].ToUpperInvariant();
                            if (modName.StartsWith("XD2", StringComparison.OrdinalIgnoreCase) &&
                                (opHead == "ELD=" || opHead == "ELD<>" || opHead == "ELD>" || opHead == "ELD>=" || opHead == "ELD<" || opHead == "ELD<=")) {
                                Console.WriteLine(string.Format("  [FW COMPAT ERROR] Mod={0} Row={1} Col={2} Inst='{3}' -> XD2 firmware 3.4.7i does not support {4}; use ECMP instead.", cap, row, col, instClean, opHead));
                                editErrors++;
                                totalErrors++;
                            }
                            InstToken tok = null;
                            string errInfo = "";
                            bool ok = Compiler.EditNode(instClean, out tok, out errInfo);
                            if (!ok) {
                                Console.WriteLine(string.Format("  [EDIT ERROR] Mod={0} Row={1} Col={2} Type={3} Inst='{4}' -> {5}", cap, row, col, ntype, instClean, errInfo));
                                editErrors++;
                                totalErrors++;
                            } else {
                                string opName = instClean.Split(' ')[0];
                                ushort code;
                                if (instCodeByName.TryGetValue(opName, out code)) node.InstCode = code;
                            }
                        } else if (isRightHalf) {
                            string opName = instClean.Split(' ')[0];
                            ushort code;
                            if (instCodeByName.TryGetValue(opName, out code)) node.InstCode = code;
                        }
                        nodeGrid.Add(node);
                    }
                }

                // Parse CompressLines (wires)
                foreach (var rawLine in cl.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)) {
                    int colon = rawLine.IndexOf(':');
                    if (colon < 0) continue;
                    int row = int.Parse(rawLine.Substring(0, colon));
                    string body = rawLine.Substring(colon + 1);
                    var tokens = body.Split(',');
                    for (int i = 0; i + 1 < tokens.Length; i += 2) {
                        if (string.IsNullOrEmpty(tokens[i])) break;
                        int col = int.Parse(tokens[i]);
                        int lcode = int.Parse(tokens[i + 1]);
                        var node = new Node();
                        node.Position = new Point(row, col);
                        if (lcode >= 10) {
                            node.NodeType = Support.LadNodeNS.NodeTypeEnum.ND_LIN;
                            node.ConnectLineType = (Support.LadNodeNS.ConnectLineTypeEnum)(lcode - 10);
                        } else {
                            node.NodeType = Support.LadNodeNS.NodeTypeEnum.ND_NONE;
                            node.ConnectLineType = (Support.LadNodeNS.ConnectLineTypeEnum)lcode;
                        }
                        nodeGrid.Add(node);
                    }
                }

                // Sort nodeGrid by (row, col) and skip comments/GROUP for LadToInst if needed
                nodeGrid.Sort((a, b) => a.Position.X != b.Position.X ? a.Position.X.CompareTo(b.Position.X) : a.Position.Y.CompareTo(b.Position.Y));

                // Run CheckAllRules and LadToInst
                string ruleErr = "";
                int errRow = -1, errCol = -1;
                bool rulesOk = Compiler.CheckAllRules(nodeGrid, out ruleErr, out errRow, out errCol);
                if (!rulesOk) {
                    Console.WriteLine(string.Format("  [RULE ERROR] Mod={0} Row={1} Col={2} -> {3}", cap, errRow, errCol, ruleErr));
                    totalErrors++;
                }

                string instOut = "";
                int lRow = -1, lCol = -1;
                bool ladOk = Compiler.LadToInst(nodeGrid, out instOut, out lRow, out lCol);
                if (!ladOk) {
                    Console.WriteLine(string.Format("  [LAD2INST ERROR] Mod={0} Row={1} Col={2} -> {3}", cap, lRow, lCol, instOut));
                    totalErrors++;
                } else {
                    int lineCnt = instOut.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Length;
                    Console.WriteLine(string.Format("  [OK] Mod={0}: EditErrors={1}, CheckAllRules={2}, LadToInst=OK ({3} IL lines)", cap, editErrors, rulesOk, lineCnt));
                }
            }

            Console.WriteLine(totalErrors == 0 ? "COMPILE_CHECK: PASS (0 errors)" : string.Format("COMPILE_CHECK: FAIL ({0} errors)", totalErrors));
            return totalErrors == 0 ? 0 : 1;
        } catch (Exception ex) {
            Console.WriteLine("EXCEPTION: " + ex);
            return 2;
        }
    }

    public static int Main(string[] args) {
        if (args.Length < 1) {
            Console.WriteLine("Usage: xdp_compile_check.exe <project.xdp> [xdppro_dir]");
            return 2;
        }
        string xdpPath = Path.GetFullPath(args[0]);
        string xdpDir = args.Length >= 2 ? args[1] : @"D:\XINJE\XDPPro\3.8.1a_20260422";
        var setup = new AppDomainSetup {
            ApplicationBase = xdpDir,
            PrivateBinPath = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)
        };
        var dom = AppDomain.CreateDomain("XdpCompileVerify", null, setup);
        try {
            var runner = (XdpCompileChecker)dom.CreateInstanceFromAndUnwrap(Assembly.GetExecutingAssembly().Location, "XdpCompileChecker");
            return runner.Verify(xdpPath, xdpDir);
        } finally {
            AppDomain.Unload(dom);
        }
    }
}
