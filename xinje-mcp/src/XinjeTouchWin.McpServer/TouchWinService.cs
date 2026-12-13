using System.Buffers.Binary;
using System.Net;
using System.Text.Json;

namespace XinjeTouchWin.McpServer;

public sealed class TouchWinService
{
    private static readonly Guid ScreenClassGuid = Guid.Parse("6d6e73ec-2cbb-4e86-b657-280c9af7eeca");
    private static readonly Guid UnitClassGuid = Guid.Parse("651555c9-f878-4013-96a8-7d6516d0c0ee");
    private static readonly Guid DeviceInfoGuid = Guid.Parse("94bd41c6-a097-44df-a775-fbcdc26f9c0a");
    private static readonly Guid ComInfoGuid = Guid.Parse("29e47af2-6f3d-4c6f-b296-fb4b53c924e1");

    public object Doctor(JsonElement args)
    {
        string? explicitDir = WidgetBuilder.GetOptStr(args, "touchWinDir");
        string? twDir = TouchWinLocator.ResolveTouchWinDir(explicitDir);
        if (twDir == null)
        {
            return new
            {
                ok = false,
                zeroGuiEngine = true,
                message = "TouchWin installation not found. Set TOUCHWIN_DIR or install Xinje TouchWin.",
                searchedEnv = new[] { "TOUCHWIN_DIR", "TOUCHWIN_EXE" }
            };
        }

        string exePath = Path.Combine(twDir, "TWinEx.exe");
        var catalog = TouchWinLocator.LoadPanelCatalog(twDir);
        string xdIni = Path.Combine(twDir, "Device", "xinje_xd", "xinje_XD.ini");
        string xdTcpIni = Path.Combine(twDir, "Device", "xinje_xd_modbustcp", "xinje_xd_modbustcp.ini");

        return new
        {
            ok = true,
            zeroGuiEngine = true,
            touchWinDir = twDir,
            tWinExPath = exePath,
            tWinExSize = new FileInfo(exePath).Length,
            totalPanels = catalog.Count,
            panelsWithTemplates = catalog.Count(p => p.BlankHorizontalTxp != null || p.BlankVerticalTxp != null),
            drivers = new
            {
                xinje_xd = File.Exists(xdIni),
                xinje_xd_modbustcp = File.Exists(xdTcpIni)
            },
            tdSeriesMappingNote = "Xinje physical TD/TM/TG series screens map to TouchWin TG60 templates (e.g. TD465 -> TG60\\TG465 480x272, TD765 -> TG60\\TG765 800x480, TD865 -> TG60\\TG865 800x600, TD10 -> TG60\\TGA62/TGA63)."
        };
    }

    public object ListPanels(JsonElement args)
    {
        string twDir = RequireTouchWinDir(args);
        var catalog = TouchWinLocator.LoadPanelCatalog(twDir);
        string? filter = WidgetBuilder.GetOptStr(args, "filter");
        bool templatesOnly = WidgetBuilder.GetBool(args, "templatesOnly", true);

        IEnumerable<PanelModelInfo> q = catalog;
        if (templatesOnly)
            q = q.Where(p => p.BlankHorizontalTxp != null || p.BlankVerticalTxp != null);

        if (!string.IsNullOrWhiteSpace(filter))
        {
            string f = filter.Trim();
            var (resolved, _) = TouchWinLocator.ResolvePanelModel(catalog, f);
            q = q.Where(p =>
                p.Series.Contains(f, StringComparison.OrdinalIgnoreCase) ||
                p.Model.Contains(f, StringComparison.OrdinalIgnoreCase) ||
                $"{p.Width}x{p.Height}".Contains(f, StringComparison.OrdinalIgnoreCase) ||
                (resolved != null && p.Model.Equals(resolved.Model, StringComparison.OrdinalIgnoreCase)));
        }

        var items = q.Select(p => new
        {
            series = p.Series,
            model = p.Model,
            panelModelCode = p.PanelModelCode,
            resolution = $"{p.Width}x{p.Height}",
            width = p.Width,
            height = p.Height,
            colorBits = p.ColorBits,
            supportsTcp = p.SupportsTcp,
            hasHorizontalTemplate = p.BlankHorizontalTxp != null,
            hasVerticalTemplate = p.BlankVerticalTxp != null
        }).ToList();

        return new
        {
            ok = true,
            count = items.Count,
            tdSeriesAliases = new Dictionary<string, string>
            {
                ["TD43 / TD465 (4.3-inch 480x272)"] = "TG60\\TG465",
                ["TD / TD765 / TD765-ET (7.0-inch 800x480)"] = "TG60\\TG765",
                ["TD865 (8.0-inch 800x600)"] = "TG60\\TG865",
                ["TDA62 / TD10 (10.1-inch 800x480)"] = "TG60\\TGA62",
                ["TDA63 (10.1-inch 1024x600)"] = "TG60\\TGA63",
                ["TDC65 (15.6-inch 1366x768)"] = "TG60\\TGC65"
            },
            panels = items
        };
    }

    public object CreateProject(JsonElement args)
    {
        string twDir = RequireTouchWinDir(args);
        string projectPath = Path.GetFullPath(WidgetBuilder.GetRequiredStr(args, "projectPath"));
        string requestedModel = WidgetBuilder.GetStr(args, "panelModel", "TD765");
        bool vertical = string.Equals(WidgetBuilder.GetOptStr(args, "orientation"), "vertical", StringComparison.OrdinalIgnoreCase);

        var catalog = TouchWinLocator.LoadPanelCatalog(twDir);
        var (panel, matchNote) = TouchWinLocator.ResolvePanelModel(catalog, requestedModel);
        if (panel == null)
            throw new ArgumentException($"Could not resolve Xinje panel model '{requestedModel}'. Run tw_list_panels to view installed models.");

        string? tplPath = vertical ? (panel.BlankVerticalTxp ?? panel.BlankHorizontalTxp) : (panel.BlankHorizontalTxp ?? panel.BlankVerticalTxp);
        if (string.IsNullOrEmpty(tplPath) || !File.Exists(tplPath))
            throw new FileNotFoundException($"Blank template .txp not found for panel '{panel.Series}\\{panel.Model}'.");

        var doc = TxpContainer.LoadTxp(tplPath);

        string title = WidgetBuilder.GetStr(args, "title", Path.GetFileNameWithoutExtension(projectPath));
        int startupScreen = Math.Max(1, WidgetBuilder.GetInt(args, "startupScreen", 1));
        uint[] passwords = ExtractPasswords(args);
        bool usePwd = passwords.Any(p => p > 0);

        UpdateProjectHeaderStream(doc, title, usePwd, passwords, startupScreen);

        string plcProtocol = WidgetBuilder.GetStr(args, "plcProtocol", panel.SupportsTcp ? "both" : "serial").Trim().ToLowerInvariant();
        int baudRate = WidgetBuilder.GetInt(args, "plcBaudRate", 19200);
        byte station = (byte)Math.Clamp(WidgetBuilder.GetInt(args, "plcStation", 1), 1, 255);
        string plcIp = WidgetBuilder.GetStr(args, "plcIp", "192.168.6.6");
        int plcTcpPort = WidgetBuilder.GetInt(args, "plcTcpPort", 502);
        string? hmiIp = WidgetBuilder.GetOptStr(args, "hmiIp");

        ConfigurePlcCommunications(doc, panel.SupportsTcp, plcProtocol, baudRate, station, plcIp, plcTcpPort, hmiIp);

        // Optionally rename default Screen 1 if screen1Name provided
        string? sc1Name = WidgetBuilder.GetOptStr(args, "screen1Name");
        if (!string.IsNullOrWhiteSpace(sc1Name))
        {
            UpsertScreenNode(doc, 1, sc1Name, "#ECF0F4", "", clearWidgets: false);
        }

        TxpContainer.SaveTxp(doc, projectPath);

        return new
        {
            ok = true,
            projectPath,
            fileSize = new FileInfo(projectPath).Length,
            requestedModel,
            resolvedPanel = $"{panel.Series}\\{panel.Model}",
            matchNote,
            resolution = vertical ? $"{panel.Height}x{panel.Width}" : $"{panel.Width}x{panel.Height}",
            title,
            plcProtocol,
            plcStation = station,
            plcBaudRate = baudRate,
            plcEthernet = panel.SupportsTcp ? $"{plcIp}:{plcTcpPort}" : null,
            passwordEnabled = usePwd,
            startupScreen
        };
    }

    public object UpsertScreen(JsonElement args)
    {
        string projectPath = Path.GetFullPath(WidgetBuilder.GetRequiredStr(args, "projectPath"));
        var doc = TxpContainer.LoadTxp(projectPath);

        int screenNo = WidgetBuilder.GetInt(args, "screenNo", 1);
        if (screenNo < 1 || screenNo >= 60000)
            throw new ArgumentOutOfRangeException(nameof(screenNo), "User screenNo must be between 1 and 59999.");

        string name = WidgetBuilder.GetStr(args, "name", $"画面{screenNo}");
        string? bgColor = WidgetBuilder.GetOptStr(args, "bgColor");
        string comment = WidgetBuilder.GetStr(args, "comment", "");
        bool clearWidgets = WidgetBuilder.GetBool(args, "clearWidgets", false);

        var screenNode = UpsertScreenNode(doc, screenNo, name, bgColor, comment, clearWidgets);

        int addedCount = 0;
        if (args.TryGetProperty("widgets", out var widgetsEl) && widgetsEl.ValueKind == JsonValueKind.Array)
        {
            int defCom = ResolveDefaultComIdx(args, doc);
            byte station = (byte)Math.Clamp(WidgetBuilder.GetInt(args, "station", 1), 1, 255);
            ushort targetVer = doc.FileVersion >= 0x76 ? (ushort)0x78 : doc.FileVersion;
            foreach (var wSpec in widgetsEl.EnumerateArray())
            {
                var hu = WidgetBuilder.BuildFromJson(wSpec, defCom, station);
                screenNode.Children.Add(new TxpDirNode
                {
                    ClassGuid = UnitClassGuid,
                    NodeFlags = 75,
                    Data = TxpContainer.SerializeHstyUnit(hu, targetVer, TxpContainer.TxpUnitFlags)
                });
                addedCount++;
            }
        }

        TxpContainer.SaveTxp(doc, projectPath);
        return new
        {
            ok = true,
            projectPath,
            screenNo,
            name,
            widgetsAdded = addedCount,
            totalWidgetsOnScreen = screenNode.Children.Count(c => c != null)
        };
    }

    public object DeleteScreen(JsonElement args)
    {
        string projectPath = Path.GetFullPath(WidgetBuilder.GetRequiredStr(args, "projectPath"));
        int screenNo = WidgetBuilder.GetInt(args, "screenNo", -1);
        if (screenNo < 1)
            throw new ArgumentException("screenNo (>= 1) is required.");

        var doc = TxpContainer.LoadTxp(projectPath);
        var userScreens = doc.Root.Children[0] ?? throw new InvalidDataException("Missing CUserScreenList branch.");

        int removed = 0;
        for (int i = userScreens.Children.Count - 1; i >= 1; i--)
        {
            var sc = userScreens.Children[i];
            if (sc?.Data == null) continue;
            var info = ParseScreenHeader(sc.Data);
            if (info.ScreenNo == screenNo)
            {
                userScreens.Children.RemoveAt(i);
                removed++;
            }
        }

        TxpContainer.SaveTxp(doc, projectPath);
        return new
        {
            ok = removed > 0,
            projectPath,
            deletedScreenNo = screenNo,
            removedCount = removed,
            remainingUserScreens = userScreens.Children.Skip(1).Count(c => c != null)
        };
    }

    public object AddWidgets(JsonElement args)
    {
        string projectPath = Path.GetFullPath(WidgetBuilder.GetRequiredStr(args, "projectPath"));
        int screenNo = WidgetBuilder.GetInt(args, "screenNo", 1);
        bool replaceExisting = WidgetBuilder.GetBool(args, "replaceExisting", false);

        if (!args.TryGetProperty("widgets", out var widgetsEl) || widgetsEl.ValueKind != JsonValueKind.Array)
            throw new ArgumentException("tw_add_widgets requires a 'widgets' JSON array.");

        var doc = TxpContainer.LoadTxp(projectPath);
        var screenNode = FindScreenNode(doc, screenNo)
            ?? UpsertScreenNode(doc, screenNo, $"画面{screenNo}", "#ECF0F4", "", clearWidgets: true);

        if (replaceExisting)
            screenNode.Children.Clear();

        int defCom = ResolveDefaultComIdx(args, doc);
        byte station = (byte)Math.Clamp(WidgetBuilder.GetInt(args, "station", 1), 1, 255);
        ushort targetVer = doc.FileVersion >= 0x76 ? (ushort)0x78 : doc.FileVersion;

        int added = 0;
        foreach (var wSpec in widgetsEl.EnumerateArray())
        {
            var hu = WidgetBuilder.BuildFromJson(wSpec, defCom, station);
            screenNode.Children.Add(new TxpDirNode
            {
                ClassGuid = UnitClassGuid,
                NodeFlags = 75,
                Data = TxpContainer.SerializeHstyUnit(hu, targetVer, TxpContainer.TxpUnitFlags)
            });
            added++;
        }

        TxpContainer.SaveTxp(doc, projectPath);
        return new
        {
            ok = true,
            projectPath,
            screenNo,
            addedWidgets = added,
            totalWidgetsOnScreen = screenNode.Children.Count(c => c != null)
        };
    }

    public object InspectProject(JsonElement args)
    {
        string projectPath = Path.GetFullPath(WidgetBuilder.GetRequiredStr(args, "projectPath"));
        bool includeWidgets = WidgetBuilder.GetBool(args, "includeWidgets", true);
        var doc = TxpContainer.LoadTxp(projectPath);

        var projHeader = ParseProjectHeader(doc.Root.Data!);
        var devices = ParseDeviceList(doc.Root.Children[7]);
        var comPorts = ParseComList(doc.Root.Children[6], doc.FileVersion);

        var screensOut = new List<object>();
        var userScreens = doc.Root.Children[0];
        if (userScreens != null)
        {
            for (int i = 1; i < userScreens.Children.Count; i++)
            {
                var sc = userScreens.Children[i];
                if (sc?.Data == null) continue;
                var sh = ParseScreenHeader(sc.Data);

                var widgetSummaries = new List<object>();
                if (includeWidgets)
                {
                    int wIdx = 0;
                    foreach (var uNode in sc.Children)
                    {
                        if (uNode?.Data == null) continue;
                        var hu = TxpContainer.ParseHstyUnit(uNode.Data, doc.FileVersion, TxpContainer.TxpUnitFlags);
                        var r = hu.Root;
                        if (r != null)
                        {
                            var bindings = CollectBindings(hu.FlatUnits);
                            var texts = CollectTexts(hu.FlatUnits);
                            widgetSummaries.Add(new
                            {
                                index = wIdx++,
                                rootClass = r.ClassName,
                                templateId = r.TemplateId,
                                unitCount = hu.FlatUnits.Count,
                                rect = new { x = r.Left, y = r.Top, w = r.Width, h = r.Height },
                                texts,
                                bindings
                            });
                        }
                    }
                }

                screensOut.Add(new
                {
                    screenNo = sh.ScreenNo,
                    name = sh.Name,
                    bgColor = TxpContainer.FormatColorHex(sh.BgColor),
                    comment = sh.Comment,
                    widgetCount = sc.Children.Count(c => c != null),
                    widgets = includeWidgets ? widgetSummaries : null
                });
            }
        }

        return new
        {
            ok = doc.HeaderPayloadSumValid && doc.DirTreeChecksumValid && doc.AllStreamChecksumsValid,
            projectPath,
            fileSize = new FileInfo(projectPath).Length,
            fileVersionHex = $"0x{doc.FileVersion:X2}",
            versionString = doc.VersionString.TrimEnd('\0'),
            modifiedTime = doc.ModifiedTime,
            checksums = new
            {
                headerPayloadSumValid = doc.HeaderPayloadSumValid,
                dirTreeChecksumValid = doc.DirTreeChecksumValid,
                allStreamChecksumsValid = doc.AllStreamChecksumsValid
            },
            project = projHeader,
            devices,
            comPorts,
            sysScreenCount = doc.Root.Children[1]?.Children.Count(c => c != null) ?? 0,
            sysWindowCount = doc.Root.Children[3]?.Children.Count(c => c != null) ?? 0,
            userScreenCount = screensOut.Count,
            userScreens = screensOut
        };
    }

    public object VerifyProject(JsonElement args)
    {
        string projectPath = Path.GetFullPath(WidgetBuilder.GetRequiredStr(args, "projectPath"));
        var doc = TxpContainer.LoadTxp(projectPath);

        int totalUnitStreams = 0;
        int totalCUnits = 0;
        int roundTripMismatches = 0;
        var errors = new List<string>();
        var registerBindings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var classCounts = new Dictionary<string, int>(StringComparer.Ordinal);

        if (!doc.HeaderPayloadSumValid) errors.Add("Header payload_sum32 mismatch.");
        if (!doc.DirTreeChecksumValid) errors.Add("Cluster 1 directory tree_chk mismatch.");
        if (!doc.AllStreamChecksumsValid) errors.Add("One or more DirNode stream_chk checksums failed.");

        // Verify all unit streams across UserScreens[0], SysScreens[1], UserWindows[2], SysWindows[3]
        foreach (int branchIdx in new[] { 0, 1, 2, 3 })
        {
            var listNode = doc.Root.Children.ElementAtOrDefault(branchIdx);
            if (listNode == null) continue;

            for (int sIdx = 0; sIdx < listNode.Children.Count; sIdx++)
            {
                var scNode = listNode.Children[sIdx];
                if (scNode == null) continue;

                for (int uIdx = 0; uIdx < scNode.Children.Count; uIdx++)
                {
                    var uNode = scNode.Children[uIdx];
                    if (uNode?.Data == null || uNode.Data.Length == 0) continue;
                    totalUnitStreams++;

                    try
                    {
                        var hu = TxpContainer.ParseHstyUnit(uNode.Data, doc.FileVersion, TxpContainer.TxpUnitFlags);
                        totalCUnits += hu.FlatUnits.Count;

                        foreach (var cu in hu.FlatUnits)
                        {
                            classCounts[cu.ClassName] = classCounts.GetValueOrDefault(cu.ClassName) + 1;
                            ValidateExPropBounds(cu, hu.FlatUnits.Count, branchIdx, sIdx, uIdx, errors);

                            if (branchIdx == 0 && cu.SubData is VarRwPayload vp && vp.ComIdx >= 0)
                            {
                                registerBindings.Add(PlcAddressCodec.FormatDecoded(vp.ComIdx, vp.RegType, vp.Addr, vp.SubAddr, vp.ValType, vp.RegCount));
                            }
                        }

                        // Byte-exact re-serialization check at same file version
                        byte[] reser = TxpContainer.SerializeHstyUnit(hu, doc.FileVersion, TxpContainer.TxpUnitFlags);
                        if (!reser.AsSpan().SequenceEqual(uNode.Data))
                        {
                            roundTripMismatches++;
                            errors.Add($"Branch[{branchIdx}].Screen[{sIdx}].Unit[{uIdx}] re-serialization byte length {reser.Length} != original {uNode.Data.Length}.");
                        }
                    }
                    catch (Exception ex)
                    {
                        errors.Add($"Branch[{branchIdx}].Screen[{sIdx}].Unit[{uIdx}] parse failed: {ex.Message}");
                    }
                }
            }
        }

        bool ok = errors.Count == 0;
        return new
        {
            ok,
            projectPath,
            fileSize = new FileInfo(projectPath).Length,
            fileVersionHex = $"0x{doc.FileVersion:X2}",
            checksumsValid = doc.HeaderPayloadSumValid && doc.DirTreeChecksumValid && doc.AllStreamChecksumsValid,
            totalUnitStreamsVerified = totalUnitStreams,
            totalCUnitsVerified = totalCUnits,
            roundTripMismatches,
            plcRegistersReferenced = registerBindings.OrderBy(s => s, StringComparer.OrdinalIgnoreCase).ToList(),
            topUnitClasses = classCounts.OrderByDescending(kv => kv.Value).Take(15).ToDictionary(k => k.Key, v => v.Value),
            errors
        };
    }

    public object BuildProject(JsonElement args)
    {
        // 1. Create base project from panel template & configure communications + passwords
        var createRes = CreateProject(args);
        string projectPath = Path.GetFullPath(WidgetBuilder.GetRequiredStr(args, "projectPath"));

        var doc = TxpContainer.LoadTxp(projectPath);
        int defCom = ResolveDefaultComIdx(args, doc);
        byte station = (byte)Math.Clamp(WidgetBuilder.GetInt(args, "plcStation", 1), 1, 255);
        ushort targetVer = doc.FileVersion >= 0x76 ? (ushort)0x78 : doc.FileVersion;

        int screensBuilt = 0;
        int totalWidgetsBuilt = 0;

        if (args.TryGetProperty("screens", out var screensEl) && screensEl.ValueKind == JsonValueKind.Array)
        {
            // Keep dummy slot [0], replace user screens [1..N] cleanly with declared screens
            var userScreenList = doc.Root.Children[0] ?? throw new InvalidDataException("Missing CUserScreenList.");
            var dummy0 = userScreenList.Children[0];
            userScreenList.Children.Clear();
            userScreenList.Children.Add(dummy0);

            foreach (var scSpec in screensEl.EnumerateArray())
            {
                int scNo = WidgetBuilder.GetInt(scSpec, "screenNo", screensBuilt + 1);
                string scName = WidgetBuilder.GetStr(scSpec, "name", $"画面{scNo}");
                string bgHex = WidgetBuilder.GetStr(scSpec, "bgColor", "#ECF0F4");
                string comment = WidgetBuilder.GetStr(scSpec, "comment", "");

                var scNode = UpsertScreenNode(doc, scNo, scName, bgHex, comment, clearWidgets: true);
                screensBuilt++;

                if (scSpec.TryGetProperty("widgets", out var wArr) && wArr.ValueKind == JsonValueKind.Array)
                {
                    foreach (var wSpec in wArr.EnumerateArray())
                    {
                        var hu = WidgetBuilder.BuildFromJson(wSpec, defCom, station);
                        scNode.Children.Add(new TxpDirNode
                        {
                            ClassGuid = UnitClassGuid,
                            NodeFlags = 75,
                            Data = TxpContainer.SerializeHstyUnit(hu, targetVer, TxpContainer.TxpUnitFlags)
                        });
                        totalWidgetsBuilt++;
                    }
                }
            }
        }

        TxpContainer.SaveTxp(doc, projectPath);

        // 2. Run automatic full binary & CUnit verification!
        using var verifyDoc = JsonDocument.Parse(JsonSerializer.Serialize(new { projectPath }));
        var verification = VerifyProject(verifyDoc.RootElement);

        return new
        {
            ok = true,
            project = createRes,
            screensBuilt,
            totalWidgetsBuilt,
            verification
        };
    }

    // =========================================================================
    // Internal Helpers
    // =========================================================================
    private static string RequireTouchWinDir(JsonElement args)
    {
        string? explicitDir = WidgetBuilder.GetOptStr(args, "touchWinDir");
        return TouchWinLocator.ResolveTouchWinDir(explicitDir)
            ?? throw new DirectoryNotFoundException("Xinje TouchWin directory not found. Set TOUCHWIN_DIR environment variable or pass 'touchWinDir'.");
    }

    private static uint[] ExtractPasswords(JsonElement args)
    {
        var pwds = new uint[9];
        if (args.TryGetProperty("passwords", out var pArr) && pArr.ValueKind == JsonValueKind.Array)
        {
            int idx = 0;
            foreach (var item in pArr.EnumerateArray())
            {
                if (idx >= 9) break;
                if (item.ValueKind == JsonValueKind.Number && item.TryGetUInt32(out uint v))
                    pwds[idx] = v;
                else if (item.ValueKind == JsonValueKind.String && uint.TryParse(item.GetString(), out uint sv))
                    pwds[idx] = sv;
                idx++;
            }
        }
        if (args.TryGetProperty("adminPassword", out var adm))
        {
            if (adm.ValueKind == JsonValueKind.Number && adm.TryGetUInt32(out uint av))
                pwds[0] = av;
            else if (adm.ValueKind == JsonValueKind.String && uint.TryParse(adm.GetString(), out uint sav))
                pwds[0] = sav;
        }
        return pwds;
    }

    private static void UpdateProjectHeaderStream(TxpDocument doc, string title, bool usePassword, uint[] passwords, int startupScreen)
    {
        var r = new ArchiveReader(doc.Root.Data!);
        _ = r.CStringW();
        string series = r.CStringW();
        string model = r.CStringW();
        int orientation = r.I32();
        _ = r.I32(); // old use_password
        _ = r.Raw(36); // old passwords[9]
        _ = r.I32(); // old startup_screen_no
        byte[] tail = r.Raw(r.Remaining);

        var w = new ArchiveWriter();
        w.CStringW(title);
        w.CStringW(series);
        w.CStringW(model);
        w.I32(orientation);
        w.I32(usePassword ? 1 : 0);
        for (int i = 0; i < 9; i++)
            w.U32(i < passwords.Length ? passwords[i] : 0u);
        w.I32(startupScreen);
        w.Raw(tail);

        doc.Root.Data = w.ToArray();
    }

    private static void ConfigurePlcCommunications(
        TxpDocument doc,
        bool panelSupportsTcp,
        string plcProtocol,
        int baudRate,
        byte station,
        string plcIp,
        int plcTcpPort,
        string? hmiIp)
    {
        bool enableSerial = plcProtocol is "serial" or "both" or "rs485" or "rs232" || !panelSupportsTcp;
        bool enableEth = panelSupportsTcp && plcProtocol is "ethernet" or "eth" or "tcp" or "modbustcp" or "both";

        var devList = doc.Root.Children[7] ?? throw new InvalidDataException("Missing Branch[7] CDeviceList.");
        devList.Children.Clear();

        int serialDevIdx = -1;
        int ethDevIdx = -1;

        if (enableSerial)
        {
            serialDevIdx = devList.Children.Count;
            var dw = new ArchiveWriter();
            dw.CStringW("xinje_xd");
            devList.Children.Add(new TxpDirNode
            {
                ClassGuid = DeviceInfoGuid,
                NodeFlags = (uint)(2 + serialDevIdx),
                Data = dw.ToArray()
            });
        }

        if (enableEth)
        {
            ethDevIdx = devList.Children.Count;
            var dw = new ArchiveWriter();
            dw.CStringW("xinje_xd_modbustcp");
            devList.Children.Add(new TxpDirNode
            {
                ClassGuid = DeviceInfoGuid,
                NodeFlags = (uint)(2 + ethDevIdx),
                Data = dw.ToArray()
            });
        }

        var comList = doc.Root.Children[6] ?? throw new InvalidDataException("Missing Branch[6] CComList.");
        if (!string.IsNullOrWhiteSpace(hmiIp) && comList.Data is { Length: >= 20 })
        {
            uint ipVal = ParseIpv4ToTouchWinU32(hmiIp, 0xC0A8060Au);
            BinaryPrimitives.WriteInt32LittleEndian(comList.Data.AsSpan(0, 4), 0); // static IP
            BinaryPrimitives.WriteUInt32LittleEndian(comList.Data.AsSpan(4, 4), ipVal);
        }

        // Ensure 4 standard serial slots [0..3] exist; disable unused ports cleanly so default x_net is removed
        while (comList.Children.Count < 4)
            comList.Children.Add(new TxpDirNode { ClassGuid = ComInfoGuid, NodeFlags = 75 });

        // Keep only first 4 serial slots before appending Ethernet if configured
        while (comList.Children.Count > 4)
            comList.Children.RemoveAt(comList.Children.Count - 1);

        for (int portId = 0; portId < 4; portId++)
        {
            bool isPlcPort = (portId == 1) && enableSerial;
            var cw = new ArchiveWriter();
            cw.WriteRefHandle(isPlcPort ? RefHandle.Of(7, serialDevIdx) : RefHandle.Null);
            cw.CStringW(isPlcPort ? "xinje_xd" : "");
            cw.I32(0); // CLocalDevice
            cw.CStringW("");
            cw.I32(portId); // 0=Download, 1=PLC, 2=Ext1, 3=Ext2
            cw.I32(baudRate);
            cw.U8(2); // Even parity
            cw.U8(0); // 1 stop bit
            cw.U16(8); // 8 data bits
            cw.U16(0); // flow_ctrl = 0
            cw.U16((ushort)(isPlcPort ? 0 : 1)); // 0 = Active, 1 = Unused ("不使用此口")
            cw.U8(station);
            cw.U8(0);
            cw.U8(3); // 3 retries
            cw.U8(0);
            if (doc.FileVersion >= 0x70)
            {
                cw.U8(0);
                cw.Raw(new byte[3]);
            }

            comList.Children[portId] ??= new TxpDirNode { ClassGuid = ComInfoGuid, NodeFlags = 75 };
            comList.Children[portId]!.Data = cw.ToArray();
        }

        if (enableEth)
        {
            uint plcIpU32 = ParseIpv4ToTouchWinU32(plcIp, 0xC0A80606u);
            var ew = new ArchiveWriter();
            ew.WriteRefHandle(RefHandle.Of(7, ethDevIdx));
            ew.CStringW("xinje_xd_modbustcp");
            ew.I32(1); // CModbusDevice (Ethernet)
            ew.CStringW("xinje_xd_modbustcp_1");
            ew.U32(plcIpU32);
            ew.I32(plcTcpPort);
            ew.I32(0); // TCP
            ew.I32(0); // send_delay_ms
            ew.I32(1500); // timeout_ms
            ew.I32(3); // retry_times
            ew.I32(0); // change_word
            ew.I32(station);
            if (doc.FileVersion >= 0x68) ew.I32(0);
            if (doc.FileVersion >= 0x75) ew.I32(0);

            comList.Children.Add(new TxpDirNode
            {
                ClassGuid = ComInfoGuid,
                NodeFlags = 75,
                Data = ew.ToArray()
            });
        }
    }

    private static int ResolveDefaultComIdx(JsonElement args, TxpDocument doc)
    {
        string? portPref = WidgetBuilder.GetOptStr(args, "defaultPort") ?? WidgetBuilder.GetOptStr(args, "port");
        if (!string.IsNullOrWhiteSpace(portPref))
        {
            string p = portPref.Trim().ToLowerInvariant();
            if (p is "ethernet" or "eth" or "tcp" or "modbustcp") return 4;
            if (p is "serial" or "com" or "plc" or "rs485" or "rs232") return 1;
        }

        // Auto-detect from doc's CComList: prefer COM1 (index 1) if active, else Ethernet (index 4)
        var comList = doc.Root.Children.ElementAtOrDefault(6);
        if (comList != null)
        {
            if (comList.Children.Count > 1 && comList.Children[1]?.Data != null)
            {
                var r1 = new ArchiveReader(comList.Children[1]!.Data!);
                var rh = r1.ReadRefHandle();
                if (rh.IsNull == 0) return 1;
            }
            if (comList.Children.Count > 4 && comList.Children[4]?.Data != null)
            {
                var r4 = new ArchiveReader(comList.Children[4]!.Data!);
                var rh = r4.ReadRefHandle();
                if (rh.IsNull == 0) return 4;
            }
        }
        return 1;
    }

    private static TxpDirNode? FindScreenNode(TxpDocument doc, int screenNo)
    {
        var list = doc.Root.Children[0];
        if (list == null) return null;
        for (int i = 1; i < list.Children.Count; i++)
        {
            var sc = list.Children[i];
            if (sc?.Data == null) continue;
            if (ParseScreenHeader(sc.Data).ScreenNo == screenNo)
                return sc;
        }
        return null;
    }

    private static TxpDirNode UpsertScreenNode(TxpDocument doc, int screenNo, string name, string? bgHex, string comment, bool clearWidgets)
    {
        var list = doc.Root.Children[0] ?? throw new InvalidDataException("Missing CUserScreenList.");
        var existing = FindScreenNode(doc, screenNo);

        uint bgClr = TxpContainer.ParseColorRef(bgHex, existing?.Data != null ? ParseScreenHeader(existing.Data).BgColor : 0x00F4F0ECu);
        var sw = new ArchiveWriter();
        sw.CStringW(name);
        sw.I32(screenNo);
        sw.U32(bgClr);
        sw.CStringW(comment);

        if (existing != null)
        {
            existing.Data = sw.ToArray();
            if (clearWidgets)
                existing.Children.Clear();
            return existing;
        }

        var node = new TxpDirNode
        {
            ClassGuid = ScreenClassGuid,
            NodeFlags = 75,
            Data = sw.ToArray()
        };

        // Insert sorted by ScreenNo
        int insertAt = list.Children.Count;
        for (int i = 1; i < list.Children.Count; i++)
        {
            var sc = list.Children[i];
            if (sc?.Data != null && ParseScreenHeader(sc.Data).ScreenNo > screenNo)
            {
                insertAt = i;
                break;
            }
        }
        list.Children.Insert(insertAt, node);
        return node;
    }

    private static (string Name, int ScreenNo, uint BgColor, string Comment) ParseScreenHeader(byte[] data)
    {
        var r = new ArchiveReader(data);
        string name = r.CStringW();
        int no = r.I32();
        uint bg = r.U32();
        string cmt = r.Remaining > 0 ? r.CStringW() : "";
        return (name, no, bg, cmt);
    }

    private static object ParseProjectHeader(byte[] data)
    {
        var r = new ArchiveReader(data);
        string title = r.CStringW();
        string series = r.CStringW();
        string model = r.CStringW();
        int orientation = r.I32();
        int usePwd = r.I32();
        var pwds = new uint[9];
        for (int i = 0; i < 9; i++) pwds[i] = r.U32();
        int startupScreen = r.I32();

        return new
        {
            title,
            panelSeries = series,
            panelModel = model,
            orientation = orientation == 0 ? "horizontal" : "vertical",
            usePassword = usePwd != 0,
            level1AdminPassword = pwds[0],
            activePasswordLevels = pwds
                .Select((v, idx) => (Level: idx + 1, Value: v))
                .Where(x => x.Value != 0)
                .ToDictionary(x => $"L{x.Level}", x => x.Value),
            startupScreen
        };
    }

    private static List<string> ParseDeviceList(TxpDirNode? devBranch)
    {
        var res = new List<string>();
        if (devBranch == null) return res;
        foreach (var ch in devBranch.Children)
        {
            if (ch?.Data == null || ch.Data.Length == 0) continue;
            res.Add(new ArchiveReader(ch.Data).CStringW());
        }
        return res;
    }

    private static List<object> ParseComList(TxpDirNode? comBranch, ushort ver)
    {
        var res = new List<object>();
        if (comBranch == null) return res;
        for (int i = 0; i < comBranch.Children.Count; i++)
        {
            var ch = comBranch.Children[i];
            if (ch?.Data == null || ch.Data.Length == 0) continue;
            var r = new ArchiveReader(ch.Data);
            var devRef = r.ReadRefHandle();
            string drvName = r.CStringW();
            int devCat = r.I32();
            string alias = r.CStringW();

            if (devCat == 0)
            {
                int physId = r.I32();
                int baud = r.I32();
                byte parity = r.U8();
                byte stop = r.U8();
                ushort dataBits = r.U16();
                _ = r.U16();
                ushort unused = r.U16();
                byte station = r.U8();
                res.Add(new
                {
                    comIndex = i,
                    category = "serial",
                    portName = physId switch { 0 => "Download", 1 => "PLC", 2 => "Ext1", 3 => "Ext2", _ => $"COM{physId}" },
                    enabled = (unused == 0 && devRef.IsNull == 0),
                    driver = drvName,
                    baudRate = baud,
                    dataBits,
                    parity = parity switch { 1 => "Odd", 2 => "Even", _ => "None" },
                    stopBits = stop == 0 ? 1 : 2,
                    station
                });
            }
            else if (devCat == 1)
            {
                uint ip = r.U32();
                int port = r.I32();
                int proto = r.I32();
                _ = r.I32();
                int timeout = r.I32();
                int retries = r.I32();
                _ = r.I32();
                int station = r.I32();
                res.Add(new
                {
                    comIndex = i,
                    category = "ethernet",
                    alias,
                    enabled = devRef.IsNull == 0,
                    driver = drvName,
                    plcIp = FormatTouchWinIpv4(ip),
                    tcpPort = port,
                    protocol = proto == 0 ? "TCP" : "UDP",
                    timeoutMs = timeout,
                    retries,
                    station
                });
            }
        }
        return res;
    }

    private static List<string> CollectBindings(List<CUnitNode> flat)
    {
        var list = new List<string>();
        foreach (var n in flat)
        {
            if (n.SubData is VarRwPayload vp)
            {
                string rw = n.TypeId == 0x275A ? "W" : "R";
                string decoded = PlcAddressCodec.FormatDecoded(vp.ComIdx, vp.RegType, vp.Addr, vp.SubAddr, vp.ValType, vp.RegCount);
                string extra = (n.TypeId == 0x275A && !string.IsNullOrEmpty(vp.WriteConst)) ? $"={vp.WriteConst}" : "";
                string entry = $"{rw}:{decoded}{extra}";
                if (!list.Contains(entry))
                    list.Add(entry);
            }
        }
        return list;
    }

    private static List<string> CollectTexts(List<CUnitNode> flat)
    {
        var list = new List<string>();
        foreach (var n in flat)
        {
            if (n.SubData is TextPayload tp && !string.IsNullOrWhiteSpace(tp.Text) && tp.Text != "0" && tp.Text != "******")
            {
                if (!list.Contains(tp.Text))
                    list.Add(tp.Text);
            }
        }
        return list;
    }

    private static void ValidateExPropBounds(CUnitNode cu, int totalUnits, int branchIdx, int sIdx, int uIdx, List<string> errors)
    {
        void Check(ExProp ex, string field)
        {
            if (ex.Mode is 1 or 2)
            {
                if (ex.UnitIdx < 0 || ex.UnitIdx >= totalUnits)
                    errors.Add($"Branch[{branchIdx}].Screen[{sIdx}].Unit[{uIdx}] node#{cu.DfsIndex} ({cu.ClassName}).{field} references out-of-range DFS index {ex.UnitIdx} (count={totalUnits}).");
            }
        }

        foreach (var p in cu.PosLinks) Check(p, "PosLink");
        Check(cu.VisibleLink, "VisibleLink");
        if (cu.SubData is TextPayload tp)
        {
            foreach (var e in tp.Ex9) Check(e, "TextEx9");
            Check(tp.Ex10, "TextEx10");
        }
        else if (cu.SubData is VarRwPayload vp)
        {
            Check(vp.AddrLink, "AddrLink");
            Check(vp.WriteLink, "WriteLink");
        }
        else if (cu.SubData is ValueTuple<byte[], ExProp> aif)
        {
            Check(aif.Item2, "AlterIfCond");
        }
    }

    private static uint ParseIpv4ToTouchWinU32(string ipStr, uint fallback)
    {
        if (IPAddress.TryParse(ipStr.Trim(), out var ip))
        {
            byte[] b = ip.GetAddressBytes();
            if (b.Length == 4)
                return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        }
        return fallback;
    }

    private static string FormatTouchWinIpv4(uint ip) =>
        $"{(ip >> 24) & 0xFF}.{(ip >> 16) & 0xFF}.{(ip >> 8) & 0xFF}.{ip & 0xFF}";
}
