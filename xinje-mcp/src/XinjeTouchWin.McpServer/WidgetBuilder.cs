using System.Text.Json;

namespace XinjeTouchWin.McpServer;

public static class WidgetBuilder
{
    public static HstyUnitStream BuildFromJson(JsonElement spec, int defaultPlcComIdx = 1, byte defaultStationNo = 1)
    {
        string type = GetStr(spec, "type", "label").Trim().ToLowerInvariant();
        CUnitNode root = type switch
        {
            "rect" or "box" or "panel" or "card" => BuildRectOrCard(spec),
            "line" or "divider" => BuildLine(spec),
            "ellipse" or "circle" => BuildEllipse(spec),
            "label" or "text" or "static_text" => BuildLabel(spec),
            "numeric_display" or "num_display" => BuildNumericDisplay(spec, defaultPlcComIdx, defaultStationNo),
            "numeric_input" or "num_input" => BuildNumericInput(spec, defaultPlcComIdx, defaultStationNo),
            "string_display" or "str_display" => BuildStringDisplay(spec, defaultPlcComIdx, defaultStationNo),
            "string_input" or "str_input" or "chinese_input" => BuildStringInput(spec, defaultPlcComIdx, defaultStationNo),
            "write_button" or "set_button" or "cmd_button" => BuildWriteButton(spec, defaultPlcComIdx, defaultStationNo),
            "bit_button" or "coil_button" => BuildBitButton(spec, defaultPlcComIdx, defaultStationNo),
            "bit_lamp" or "lamp" => BuildBitLamp(spec, defaultPlcComIdx, defaultStationNo),
            "multistate_text" or "status_badge" or "dyna_text" => BuildMultiStateText(spec, defaultPlcComIdx, defaultStationNo),
            "nav_button" or "jump_button" => BuildNavButton(spec),
            _ => throw new ArgumentException(
                $"Unsupported HMI widget type '{type}'. Supported types: rect, card, line, ellipse, label, " +
                "numeric_display, numeric_input, string_display, string_input, write_button, bit_button, bit_lamp, multistate_text, nav_button.")
        };

        var flat = new List<CUnitNode>();
        ReindexDfs(root, flat);

        return new HstyUnitStream
        {
            IsNull = 0,
            Root = root,
            FlatUnits = flat,
            HasSubTrees = 0
        };
    }

    public static void ReindexDfs(CUnitNode node, List<CUnitNode> flat)
    {
        node.DfsIndex = flat.Count;
        flat.Add(node);
        if (node.TypeId == 0x2730) return;
        foreach (var c1 in node.C1) ReindexDfs(c1, flat);
        foreach (var c2 in node.C2) ReindexDfs(c2, flat);
    }

    // =========================================================================
    // Primitive Node Factories
    // =========================================================================
    private static CUnitNode MakeBase(uint tid, int x, int y, int w, int h, int templateId = -1, byte lockFlag = 1, byte visible = 1)
    {
        return new CUnitNode
        {
            TypeId = tid,
            VisibleFlag = visible,
            StatusFlags = 0,
            TemplateId = templateId,
            LockFlag = lockFlag,
            Left = x,
            Top = y,
            Width = w,
            Height = h
        };
    }

    private static CUnitNode MakeNop() => new() { TypeId = 0x2730 };

    private static CUnitNode MakeShapeRect(
        int x, int y, int w, int h,
        uint fillColor, uint borderColor,
        int borderWidth = 1, bool fillEnable = true, int radius = 0, byte lockFlag = 1)
    {
        uint tid = radius > 0 ? 0x2738u : 0x2737u;
        var n = MakeBase(tid, x, y, w, h, templateId: -1, lockFlag: lockFlag);
        n.SubData = new PaintPayload
        {
            LineColor = borderColor,
            LineWidth = Math.Max(0, borderWidth),
            LineStyle = (byte)(borderWidth <= 0 ? 5 : 0),
            BrushType = 0,
            BrushData = (fillColor, ExProp.Fixed),
            FillEnable = (byte)(fillEnable ? 1 : 0),
            CacheRef = RefHandle.Null,
            ExtData = radius > 0 ? radius : null
        };
        return n;
    }

    private static CUnitNode MakeTextNode(
        int x, int y, int w, int h,
        string text,
        uint fgColor = 0x00202020,
        uint bgColor = 0x00FFFFFF,
        int fontSize = 15,
        bool bold = false,
        byte alignH = 0,
        byte alignV = 1,
        bool transparent = true,
        byte[]? fmtB4 = null,
        byte[]? numB3 = null,
        ExProp? valLink = null,
        string fontFamily = "微软雅黑",
        byte lockFlag = 1)
    {
        var n = MakeBase(0x274E, x, y, w, h, templateId: -1, lockFlag: lockFlag);
        int lfHeight = fontSize > 0 ? -fontSize : fontSize;
        var ex9 = Enumerable.Repeat(ExProp.Fixed, 9).ToArray();
        if (valLink.HasValue)
            ex9[7] = valLink.Value;

        n.SubData = new TextPayload
        {
            FmtB4 = fmtB4 ?? new byte[] { 0, 1, 0, 0 },
            Text = text ?? "",
            AlignB2 = new byte[] { alignH, alignV },
            FgColor = fgColor,
            BgColor = bgColor,
            LogFont92 = TxpContainer.MakeLogFont(lfHeight, bold ? 700 : 400, fontFamily),
            NumB3 = numB3 ?? new byte[] { 2, 6, (byte)(transparent ? 1 : 0) },
            Ex9 = ex9,
            StyleBox68 = TxpContainer.DefaultTextStyleBox68(),
            Ex10 = ExProp.Fixed,
            PadB2 = new byte[2],
            Refs = (RefHandle.Null, RefHandle.Null),
            MultiLangCount = 0,
            Ext68 = (0, null),
            Ext6A = 0
        };
        return n;
    }

    private static CUnitNode MakeVarRead(EncodedVarAddress enc)
    {
        var n = MakeBase(0x2759, 0, 0, 40, 16, templateId: -1, lockFlag: 0);
        n.SubData = new VarRwPayload
        {
            UnitType = enc.UnitType,
            ComIdx = enc.ComIndex,
            RegType = enc.RegType,
            SubMode = enc.AddrDescCount,
            Addr = enc.Addr,
            SubAddr = enc.SubAddr,
            AddrLink = ExProp.Fixed,
            SubLink = enc.AddrDescCount == 2 ? ExProp.Fixed : null,
            ValType = enc.ValType,
            StationNo = enc.StationNo,
            StationLink = ExProp.Fixed,
            RegCount = enc.RegCount,
            IndirectStation = 0
        };
        return n;
    }

    private static CUnitNode MakeVarWrite(EncodedVarAddress enc, string writeConst = "", ExProp? writeLink = null)
    {
        var n = MakeBase(0x275A, 0, 0, 40, 16, templateId: -1, lockFlag: 0);
        n.SubData = new VarRwPayload
        {
            UnitType = enc.UnitType,
            ComIdx = enc.ComIndex,
            RegType = enc.RegType,
            SubMode = enc.AddrDescCount,
            Addr = enc.Addr,
            SubAddr = enc.SubAddr,
            AddrLink = ExProp.Fixed,
            SubLink = enc.AddrDescCount == 2 ? ExProp.Fixed : null,
            ValType = enc.ValType,
            StationNo = enc.StationNo,
            StationLink = ExProp.Fixed,
            RegCount = enc.RegCount,
            IndirectStation = 0,
            WriteConst = writeConst,
            WriteLink = writeLink ?? ExProp.Fixed
        };
        return n;
    }

    // =========================================================================
    // Concrete Widget Builders
    // =========================================================================
    private static CUnitNode BuildRectOrCard(JsonElement spec)
    {
        var (x, y, w, h) = GetRect(spec, 0, 0, 120, 60);
        string? fillStr = GetOptStr(spec, "fillColor") ?? GetOptStr(spec, "bgColor");
        bool fillEnable = GetBool(spec, "fill", true) &&
                          !string.Equals(fillStr, "transparent", StringComparison.OrdinalIgnoreCase) &&
                          !string.Equals(fillStr, "none", StringComparison.OrdinalIgnoreCase);
        uint fillColor = TxpContainer.ParseColorRef(fillStr, 0x00FAF7F5); // default #F5F7FA
        uint borderColor = TxpContainer.ParseColorRef(GetOptStr(spec, "borderColor") ?? GetOptStr(spec, "lineColor"), 0x00DEC8B8);
        int borderWidth = GetInt(spec, "borderWidth", GetInt(spec, "lineWidth", 1));
        int radius = GetInt(spec, "radius", GetInt(spec, "cornerRadius", 0));

        string? title = GetOptStr(spec, "title");
        if (string.IsNullOrWhiteSpace(title))
            return MakeShapeRect(x, y, w, h, fillColor, borderColor, borderWidth, fillEnable, radius, lockFlag: 1);

        int headerH = GetInt(spec, "headerHeight", 26);
        uint headerBg = TxpContainer.ParseColorRef(GetOptStr(spec, "headerColor"), 0x004E351F); // deep industrial slate-navy
        uint titleFg = TxpContainer.ParseColorRef(GetOptStr(spec, "titleColor"), 0x00FFFFFF);
        int titleFont = GetInt(spec, "titleFontSize", 14);

        var grp = MakeBase(0x274A, x, y, w, h, templateId: -1, lockFlag: 1);
        grp.C2.Add(MakeShapeRect(x, y, w, h, fillColor, borderColor, borderWidth, fillEnable, radius, lockFlag: 0));
        grp.C2.Add(MakeShapeRect(x, y, w, headerH, headerBg, headerBg, 0, true, radius > 0 ? Math.Min(radius, 4) : 0, lockFlag: 0));
        grp.C2.Add(MakeTextNode(x + 8, y + 2, Math.Max(16, w - 16), Math.Max(14, headerH - 4), title,
            fgColor: titleFg, fontSize: titleFont, bold: true, alignH: 0, alignV: 1, transparent: true, lockFlag: 0));
        return grp;
    }

    private static CUnitNode BuildLine(JsonElement spec)
    {
        int x1 = GetInt(spec, "x", GetInt(spec, "x1", 0));
        int y1 = GetInt(spec, "y", GetInt(spec, "y1", 0));
        int x2 = spec.TryGetProperty("x2", out var px2) ? px2.GetInt32() : x1 + GetInt(spec, "w", GetInt(spec, "width", 100));
        int y2 = spec.TryGetProperty("y2", out var py2) ? py2.GetInt32() : y1 + GetInt(spec, "h", GetInt(spec, "height", 0));
        uint lineColor = TxpContainer.ParseColorRef(GetOptStr(spec, "color") ?? GetOptStr(spec, "lineColor"), 0x00DEC8C0);
        int lineWidth = GetInt(spec, "lineWidth", GetInt(spec, "borderWidth", 1));

        var n = MakeBase(0x2710, x1, y1, x2 - x1, y2 - y1, templateId: -1, lockFlag: 1);
        n.SubData = new PaintPayload
        {
            LineColor = lineColor,
            LineWidth = Math.Max(1, lineWidth),
            LineStyle = 0,
            BrushType = 0,
            BrushData = (lineColor, ExProp.Fixed),
            FillEnable = 0,
            CacheRef = RefHandle.Null
        };
        return n;
    }

    private static CUnitNode BuildEllipse(JsonElement spec)
    {
        var (x, y, w, h) = GetRect(spec, 0, 0, 24, 24);
        string? fillStr = GetOptStr(spec, "fillColor") ?? GetOptStr(spec, "bgColor");
        bool fillEnable = GetBool(spec, "fill", true) &&
                          !string.Equals(fillStr, "transparent", StringComparison.OrdinalIgnoreCase);
        uint fillColor = TxpContainer.ParseColorRef(fillStr, 0x004AD020);
        uint borderColor = TxpContainer.ParseColorRef(GetOptStr(spec, "borderColor") ?? GetOptStr(spec, "lineColor"), 0x00207010);
        int borderWidth = GetInt(spec, "borderWidth", 1);

        var n = MakeBase(0x274B, x, y, w, h, templateId: -1, lockFlag: 1);
        n.SubData = new PaintPayload
        {
            LineColor = borderColor,
            LineWidth = Math.Max(0, borderWidth),
            LineStyle = (byte)(borderWidth <= 0 ? 5 : 0),
            BrushType = 0,
            BrushData = (fillColor, ExProp.Fixed),
            FillEnable = (byte)(fillEnable ? 1 : 0),
            CacheRef = RefHandle.Null
        };
        return n;
    }

    private static CUnitNode BuildLabel(JsonElement spec)
    {
        var (x, y, w, h) = GetRect(spec, 0, 0, 100, 24);
        string text = GetStr(spec, "text", GetStr(spec, "label", ""));
        uint fg = TxpContainer.ParseColorRef(GetOptStr(spec, "fgColor") ?? GetOptStr(spec, "color"), 0x002A2018);
        string? bgStr = GetOptStr(spec, "bgColor") ?? GetOptStr(spec, "fillColor");
        bool hasBg = !string.IsNullOrWhiteSpace(bgStr) &&
                     !string.Equals(bgStr, "transparent", StringComparison.OrdinalIgnoreCase) &&
                     !GetBool(spec, "transparent", string.IsNullOrWhiteSpace(bgStr));
        uint bg = TxpContainer.ParseColorRef(bgStr, 0x00FFFFFF);
        int fontSize = GetInt(spec, "fontSize", 14);
        bool bold = GetBool(spec, "bold", false);
        byte alignH = ParseAlignH(GetOptStr(spec, "align"));
        byte alignV = ParseAlignV(GetOptStr(spec, "valign"));
        string fontFamily = GetStr(spec, "fontFamily", "微软雅黑");
        int radius = GetInt(spec, "radius", 0);

        if (hasBg && (radius > 0 || spec.TryGetProperty("borderColor", out _)))
        {
            uint borderClr = TxpContainer.ParseColorRef(GetOptStr(spec, "borderColor"), bg);
            int bw = spec.TryGetProperty("borderColor", out _) ? GetInt(spec, "borderWidth", 1) : 0;
            var grp = MakeBase(0x274A, x, y, w, h, templateId: -1, lockFlag: 1);
            grp.C2.Add(MakeShapeRect(x, y, w, h, bg, borderClr, bw, true, radius, lockFlag: 0));
            grp.C2.Add(MakeTextNode(x + 3, y + 1, Math.Max(8, w - 6), Math.Max(8, h - 2), text,
                fg, bg, fontSize, bold, alignH, alignV, transparent: true, fontFamily: fontFamily, lockFlag: 0));
            return grp;
        }

        return MakeTextNode(x, y, w, h, text, fg, bg, fontSize, bold, alignH, alignV,
            transparent: !hasBg, fontFamily: fontFamily, lockFlag: 1);
    }

    private static CUnitNode BuildNumericDisplay(JsonElement spec, int defaultComIdx, byte defaultStation)
    {
        var (x, y, w, h) = GetRect(spec, 0, 0, 80, 26);
        string addrStr = GetRequiredStr(spec, "address");
        PlcDataKind kind = PlcAddressCodec.ParseDataKind(GetOptStr(spec, "dataType"));
        int comIdx = GetComIndex(spec, defaultComIdx);
        byte station = (byte)GetInt(spec, "station", defaultStation);
        var enc = PlcAddressCodec.Encode(addrStr, kind, comIdx, station);

        bool is32 = kind is PlcDataKind.Int32 or PlcDataKind.UInt32 or PlcDataKind.Float32;
        int digits = Math.Clamp(GetInt(spec, "digits", is32 ? 8 : 5), 1, 12);
        int decimals = Math.Clamp(GetInt(spec, "decimals", kind == PlcDataKind.Float32 ? 2 : 0), 0, 6);
        byte[] fmtB4 = kind switch
        {
            PlcDataKind.Float32 => new byte[] { 0, 0, 2, 1 },
            PlcDataKind.UInt16 or PlcDataKind.UInt32 => new byte[] { 0, 0, 3, 0 },
            _ => new byte[] { 0, 0, 0, 0 }
        };

        uint fg = TxpContainer.ParseColorRef(GetOptStr(spec, "fgColor") ?? GetOptStr(spec, "color"), 0x00402008);
        uint bg = TxpContainer.ParseColorRef(GetOptStr(spec, "bgColor") ?? GetOptStr(spec, "fillColor"), 0x00FFFFFF);
        uint border = TxpContainer.ParseColorRef(GetOptStr(spec, "borderColor"), 0x00D8C8B8);
        bool showBox = GetBool(spec, "showBox", true);
        int radius = GetInt(spec, "radius", 3);
        int fontSize = GetInt(spec, "fontSize", 14);
        bool bold = GetBool(spec, "bold", false);
        byte alignH = ParseAlignH(GetOptStr(spec, "align") ?? "center");

        var vrNode = MakeVarRead(enc);
        if (!showBox)
        {
            // #0 Text -> C1[0] = #1 VarRead
            var txtOnly = MakeTextNode(x, y, w, h, "0", fg, bg, fontSize, bold, alignH, 1,
                transparent: true, fmtB4: fmtB4, numB3: new byte[] { (byte)decimals, (byte)digits, 1 },
                valLink: ExProp.Direct(1), lockFlag: 1);
            txtOnly.C1.Add(vrNode);
            return txtOnly;
        }

        // #0 Group -> C2[0]=#1 Rect, C2[1]=#2 Text (C1[0]=#3 VarRead)
        var boxNode = MakeShapeRect(x, y, w, h, bg, border, 1, true, radius, lockFlag: 0);
        var txtNode = MakeTextNode(x + 3, y + 1, Math.Max(8, w - 6), Math.Max(8, h - 2), "0", fg, bg,
            fontSize, bold, alignH, 1, transparent: true, fmtB4: fmtB4,
            numB3: new byte[] { (byte)decimals, (byte)digits, 1 }, valLink: ExProp.Direct(3), lockFlag: 0);
        txtNode.C1.Add(vrNode);

        var grp = MakeBase(0x274A, x, y, w, h, templateId: -1, lockFlag: 1);
        grp.C2.Add(boxNode);
        grp.C2.Add(txtNode);
        return grp;
    }

    private static CUnitNode BuildNumericInput(JsonElement spec, int defaultComIdx, byte defaultStation)
    {
        var (x, y, w, h) = GetRect(spec, 0, 0, 90, 28);
        string addrStr = GetRequiredStr(spec, "address");
        PlcDataKind kind = PlcAddressCodec.ParseDataKind(GetOptStr(spec, "dataType"));
        int comIdx = GetComIndex(spec, defaultComIdx);
        byte station = (byte)GetInt(spec, "station", defaultStation);
        var enc = PlcAddressCodec.Encode(addrStr, kind, comIdx, station);

        bool is32 = kind is PlcDataKind.Int32 or PlcDataKind.UInt32 or PlcDataKind.Float32;
        bool isUnsigned = kind is PlcDataKind.UInt16 or PlcDataKind.UInt32;
        int defMin = isUnsigned ? 0 : (is32 ? -99999999 : -32768);
        int defMax = isUnsigned ? (is32 ? 999999999 : 65535) : (is32 ? 999999999 : 32767);
        int minVal = GetInt(spec, "min", defMin);
        int maxVal = GetInt(spec, "max", defMax);
        bool allowNegative = minVal < 0;

        int digits = Math.Clamp(GetInt(spec, "digits", is32 ? 9 : 5), 1, 10);
        int decimals = Math.Clamp(GetInt(spec, "decimals", kind == PlcDataKind.Float32 ? 2 : 0), 0, 6);
        int pwdLevel = Math.Clamp(GetInt(spec, "passwordLevel", 0), 0, 9);
        bool masked = GetBool(spec, "masked", false);

        uint fg = TxpContainer.ParseColorRef(GetOptStr(spec, "fgColor") ?? GetOptStr(spec, "color"), 0x008A3A0A);
        uint bg = TxpContainer.ParseColorRef(GetOptStr(spec, "bgColor") ?? GetOptStr(spec, "fillColor"), 0x00F6FEFF);
        uint border = TxpContainer.ParseColorRef(GetOptStr(spec, "borderColor"), 0x00D87828);
        int radius = GetInt(spec, "radius", 4);
        int fontSize = GetInt(spec, "fontSize", 14);
        byte alignH = ParseAlignH(GetOptStr(spec, "align") ?? "center");

        var hu = TxpContainer.ParseHstyUnit(PrototypeTemplates.NumericInputHstyBytes, 0x78, TxpContainer.TxpUnitFlags);
        var ul = hu.FlatUnits;

        foreach (var n in ul)
        {
            if (n.TypeId == 0x2730) continue;
            n.Left = x;
            n.Top = y;
            n.Width = w;
            n.Height = h;
        }

        // #4 inner rect & #5 outer input box rect
        ul[4] = MakeShapeRect(x + 1, y + 1, Math.Max(4, w - 2), Math.Max(4, h - 2), bg, border, 0, true, 0, lockFlag: 0);
        ul[3].C2[0] = ul[4];
        ul[5] = MakeShapeRect(x, y, w, h, bg, border, 1, true, radius, lockFlag: 0);
        ul[2].C2[1] = ul[5];

        // #11 Password level
        ul[11].SubData = (pwdLevel, ExProp.Fixed);

        // #15 PSW112 max hint & #16 PSW120 min hint
        ((VarRwPayload)ul[15].SubData!).WriteConst = maxVal.ToString();
        ((VarRwPayload)ul[16].SubData!).WriteConst = minVal.ToString();

        // #18 CUnitActInputdata
        var idp = (InputDataPayload)ul[18].SubData!;
        if (kind == PlcDataKind.Float32)
            idp.CfgB9 = new byte[] { 0, 2, 1, (byte)digits, (byte)decimals, 0xCD, 0, 0xCD, 0 };
        else if (allowNegative)
            idp.CfgB9 = new byte[] { 0, 0, 1, (byte)digits, (byte)decimals, 0xCD, 0, 0xCD, 0 };
        else
            idp.CfgB9 = new byte[] { 0, 3, (byte)(masked ? 1 : 0), (byte)digits, (byte)decimals, 0xCD, 0, 0xCD, 0 };
        idp.Ext6E = ((byte)(masked ? 0xF0 : 0), ExProp.Fixed);

        // #19 CUnitActRange
        var rp = (RangePayload)ul[19].SubData!;
        rp.MaxVal = maxVal;
        rp.MinVal = minVal;

        // #21 CUnitActVarWrite (writes entered value via existing link (2, 17, 0, 0))
        var vw21 = (VarRwPayload)ul[21].SubData!;
        vw21.UnitType = enc.UnitType;
        vw21.ComIdx = enc.ComIndex;
        vw21.RegType = enc.RegType;
        vw21.SubMode = enc.AddrDescCount;
        vw21.Addr = enc.Addr;
        vw21.SubAddr = enc.SubAddr;
        vw21.ValType = enc.ValType;
        vw21.StationNo = enc.StationNo;
        vw21.RegCount = enc.RegCount;

        // #27 Live readback CUnitText & #28 CUnitActVarRead
        ul[27].Left = x + 3;
        ul[27].Top = y + 1;
        ul[27].Width = Math.Max(8, w - 6);
        ul[27].Height = Math.Max(8, h - 2);
        var tp27 = (TextPayload)ul[27].SubData!;
        tp27.FmtB4 = kind == PlcDataKind.Float32
            ? new byte[] { 0, 0, 2, 1 }
            : (allowNegative ? new byte[] { 0, 0, 0, 0 } : new byte[] { 0, 0, 3, 0 });
        tp27.Text = masked ? "******" : "0";
        tp27.AlignB2 = new byte[] { alignH, 1 };
        tp27.FgColor = fg;
        tp27.BgColor = bg;
        tp27.LogFont92 = TxpContainer.MakeLogFont(fontSize > 0 ? -fontSize : fontSize, 700, "微软雅黑");
        tp27.NumB3 = new byte[] { (byte)decimals, (byte)digits, 1 };

        var vr28 = (VarRwPayload)ul[28].SubData!;
        vr28.UnitType = enc.UnitType;
        vr28.ComIdx = enc.ComIndex;
        vr28.RegType = enc.RegType;
        vr28.SubMode = enc.AddrDescCount;
        vr28.Addr = enc.Addr;
        vr28.SubAddr = enc.SubAddr;
        vr28.ValType = enc.ValType;
        vr28.StationNo = enc.StationNo;
        vr28.RegCount = enc.RegCount;

        return hu.Root!;
    }

    private static CUnitNode BuildStringDisplay(JsonElement spec, int defaultComIdx, byte defaultStation)
    {
        var (x, y, w, h) = GetRect(spec, 0, 0, 140, 26);
        string addrStr = GetRequiredStr(spec, "address");
        int wordLen = Math.Clamp(GetInt(spec, "wordLength", GetInt(spec, "words", 10)), 1, 120);
        int comIdx = GetComIndex(spec, defaultComIdx);
        byte station = (byte)GetInt(spec, "station", defaultStation);
        var enc = PlcAddressCodec.Encode(addrStr, PlcDataKind.String, comIdx, station, wordLen);

        uint fg = TxpContainer.ParseColorRef(GetOptStr(spec, "fgColor") ?? GetOptStr(spec, "color"), 0x00241C16);
        uint bg = TxpContainer.ParseColorRef(GetOptStr(spec, "bgColor") ?? GetOptStr(spec, "fillColor"), 0x00FFFFFF);
        uint border = TxpContainer.ParseColorRef(GetOptStr(spec, "borderColor"), 0x00D8C8B8);
        bool showBox = GetBool(spec, "showBox", true);
        int radius = GetInt(spec, "radius", 3);
        int fontSize = GetInt(spec, "fontSize", 13);
        bool bold = GetBool(spec, "bold", false);
        byte alignH = ParseAlignH(GetOptStr(spec, "align") ?? "left");
        byte maxBytes = (byte)Math.Min(240, GetInt(spec, "displayBytes", wordLen * 2));

        var vrNode = MakeVarRead(enc);
        if (!showBox)
        {
            var txtOnly = MakeTextNode(x, y, w, h, "", fg, bg, fontSize, bold, alignH, 1,
                transparent: true, fmtB4: new byte[] { 1, 1, 0, 0 }, numB3: new byte[] { 0, maxBytes, 1 },
                valLink: ExProp.Direct(1), lockFlag: 1);
            txtOnly.C1.Add(vrNode);
            return txtOnly;
        }

        var boxNode = MakeShapeRect(x, y, w, h, bg, border, 1, true, radius, lockFlag: 0);
        var txtNode = MakeTextNode(x + 4, y + 1, Math.Max(8, w - 8), Math.Max(8, h - 2), "", fg, bg,
            fontSize, bold, alignH, 1, transparent: true, fmtB4: new byte[] { 1, 1, 0, 0 },
            numB3: new byte[] { 0, maxBytes, 1 }, valLink: ExProp.Direct(3), lockFlag: 0);
        txtNode.C1.Add(vrNode);

        var grp = MakeBase(0x274A, x, y, w, h, templateId: -1, lockFlag: 1);
        grp.C2.Add(boxNode);
        grp.C2.Add(txtNode);
        return grp;
    }

    private static CUnitNode BuildStringInput(JsonElement spec, int defaultComIdx, byte defaultStation)
    {
        var (x, y, w, h) = GetRect(spec, 0, 0, 160, 28);
        string addrStr = GetRequiredStr(spec, "address");
        int wordLen = Math.Clamp(GetInt(spec, "wordLength", GetInt(spec, "words", 10)), 1, 120);
        bool allowChinese = GetBool(spec, "allowChinese", true);
        int pwdLevel = Math.Clamp(GetInt(spec, "passwordLevel", 0), 0, 9);
        int comIdx = GetComIndex(spec, defaultComIdx);
        byte station = (byte)GetInt(spec, "station", defaultStation);
        var enc = PlcAddressCodec.Encode(addrStr, PlcDataKind.String, comIdx, station, wordLen);

        uint fg = TxpContainer.ParseColorRef(GetOptStr(spec, "fgColor") ?? GetOptStr(spec, "color"), 0x00783208);
        uint bg = TxpContainer.ParseColorRef(GetOptStr(spec, "bgColor") ?? GetOptStr(spec, "fillColor"), 0x00F6FEFF);
        uint border = TxpContainer.ParseColorRef(GetOptStr(spec, "borderColor"), 0x00D87828);
        int radius = GetInt(spec, "radius", 4);
        int fontSize = GetInt(spec, "fontSize", 13);
        byte alignH = ParseAlignH(GetOptStr(spec, "align") ?? "left");
        byte maxBytes = (byte)Math.Min(240, wordLen * 2);
        byte dispBytes = (byte)Math.Min(maxBytes, GetInt(spec, "displayBytes", maxBytes));

        var hu = TxpContainer.ParseHstyUnit(PrototypeTemplates.StringInputHstyBytes, 0x78, TxpContainer.TxpUnitFlags);
        var ul = hu.FlatUnits;

        foreach (var n in ul)
        {
            if (n.TypeId == 0x2730) continue;
            n.Left = x;
            n.Top = y;
            n.Width = w;
            n.Height = h;
        }

        // #4 inner fill & #5 vector input box
        ul[4] = MakeShapeRect(x + 1, y + 1, Math.Max(4, w - 2), Math.Max(4, h - 2), bg, border, 0, true, 0, lockFlag: 0);
        ul[3].C2[0] = ul[4];
        ul[5] = MakeShapeRect(x, y, w, h, bg, border, 1, true, radius, lockFlag: 0);
        ul[2].C2[1] = ul[5];

        // #12 Password level
        ul[12].SubData = (pwdLevel, ExProp.Fixed);

        // #14 CUnitActInputdata
        var idp = (InputDataPayload)ul[14].SubData!;
        idp.CfgB9 = new byte[] { 1, 3, 1, maxBytes, 0, 0xCD, 0, 0xCD, (byte)(allowChinese ? 1 : 0) };

        // #16 CUnitActVarWrite
        var vw16 = (VarRwPayload)ul[16].SubData!;
        vw16.UnitType = 2;
        vw16.ComIdx = enc.ComIndex;
        vw16.RegType = enc.RegType;
        vw16.SubMode = 1;
        vw16.Addr = enc.Addr;
        vw16.ValType = 16;
        vw16.StationNo = enc.StationNo;
        vw16.RegCount = wordLen;

        // #22 & #23 CUnitText
        foreach (var (idx, trans) in new[] { (22, (byte)0), (23, (byte)1) })
        {
            ul[idx].Left = x + 4;
            ul[idx].Top = y + 1;
            ul[idx].Width = Math.Max(8, w - 8);
            ul[idx].Height = Math.Max(8, h - 2);
            var tp = (TextPayload)ul[idx].SubData!;
            tp.Text = "";
            tp.AlignB2 = new byte[] { alignH, 1 };
            tp.FgColor = fg;
            tp.BgColor = bg;
            tp.LogFont92 = TxpContainer.MakeLogFont(fontSize > 0 ? -fontSize : fontSize, 400, "微软雅黑");
            tp.NumB3 = new byte[] { 0, dispBytes, trans };
        }

        // #24 CUnitActVarRead
        var vr24 = (VarRwPayload)ul[24].SubData!;
        vr24.UnitType = 2;
        vr24.ComIdx = enc.ComIndex;
        vr24.RegType = enc.RegType;
        vr24.SubMode = 1;
        vr24.Addr = enc.Addr;
        vr24.ValType = 16;
        vr24.StationNo = enc.StationNo;
        vr24.RegCount = wordLen;

        // #26 Chinese PinYin keyboard 60008 call (disable popup link when ASCII-only)
        if (!allowChinese)
        {
            ul[26].SubData = (60008, ExProp.Fixed, (byte)0, ExProp.Fixed);
        }

        return hu.Root!;
    }

    private static (CUnitNode KeyNode, CUnitNode UpGroup, CUnitNode DownGroup) MakeButtonShell(
        JsonElement spec, int templateId, uint defaultFill = 0x00BD5A12, uint defaultFg = 0x00FFFFFF)
    {
        var (x, y, w, h) = GetRect(spec, 0, 0, 100, 32);
        string label = GetStr(spec, "label", GetStr(spec, "text", "按钮"));
        int pwdLevel = Math.Clamp(GetInt(spec, "passwordLevel", 0), 0, 9);
        uint fill = TxpContainer.ParseColorRef(GetOptStr(spec, "fillColor") ?? GetOptStr(spec, "bgColor"), defaultFill);
        uint fg = TxpContainer.ParseColorRef(GetOptStr(spec, "fgColor") ?? GetOptStr(spec, "color"), defaultFg);
        uint border = TxpContainer.ParseColorRef(GetOptStr(spec, "borderColor"), DarkenColorRef(fill, 0.65));
        uint downFill = DarkenColorRef(fill, 0.62);
        int radius = GetInt(spec, "radius", 5);
        int fontSize = GetInt(spec, "fontSize", 14);
        bool bold = GetBool(spec, "bold", true);

        var pwd = MakeBase(0x2734, x, y, 28, 16, templateId: -1, lockFlag: 0);
        pwd.SubData = (pwdLevel, ExProp.Fixed);

        var upGrp = MakeBase(0x274A, x, y, w, h, templateId: -1, lockFlag: 0);
        upGrp.C2.Add(MakeShapeRect(x, y, w, h, fill, border, 1, true, radius, lockFlag: 0));
        upGrp.C2.Add(MakeTextNode(x + 2, y + 1, Math.Max(8, w - 4), Math.Max(8, h - 2), label,
            fg, fill, fontSize, bold, alignH: 1, alignV: 1, transparent: true, lockFlag: 0));

        var dnGrp = MakeBase(0x274A, x, y, w, h, templateId: -1, lockFlag: 0);
        dnGrp.C2.Add(MakeShapeRect(x, y, w, h, downFill, DarkenColorRef(border, 0.6), 1, true, radius, lockFlag: 0));
        dnGrp.C2.Add(MakeTextNode(x + 3, y + 2, Math.Max(8, w - 4), Math.Max(8, h - 2), label,
            0x00D8FFFF, downFill, fontSize, bold, alignH: 1, alignV: 1, transparent: true, lockFlag: 0));

        var key = MakeBase(0x2755, x, y, w, h, templateId: templateId, lockFlag: 1);
        key.SubData = new KeyPayload();
        key.C1.Add(pwd); // DFS #1!
        key.C2.Add(upGrp);
        key.C2.Add(dnGrp);
        return (key, upGrp, dnGrp);
    }

    private static CUnitNode BuildWriteButton(JsonElement spec, int defaultComIdx, byte defaultStation)
    {
        var (key, _, _) = MakeButtonShell(spec, templateId: 107);
        int comIdx = GetComIndex(spec, defaultComIdx);
        byte station = (byte)GetInt(spec, "station", defaultStation);

        var writeNodes = new List<CUnitNode>();
        if (spec.TryGetProperty("writes", out var writesEl) && writesEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in writesEl.EnumerateArray())
            {
                writeNodes.Add(BuildSingleVarWriteFromSpec(item, comIdx, station));
            }
        }
        else
        {
            writeNodes.Add(BuildSingleVarWriteFromSpec(spec, comIdx, station));
        }

        if (writeNodes.Count == 0)
            throw new ArgumentException("write_button requires 'address'/'value' or non-empty 'writes' array.");

        key.C2.Add(MakeNop()); // c2[2] OnPress = Nop
        var aif = MakeBase(0x275B, key.Left, key.Top, key.Width, key.Height, templateId: -1, lockFlag: 0);
        aif.SubData = (new byte[] { 0, 0 }, ExProp.Direct(1)); // gated by #1 CUnitActPassword

        if (writeNodes.Count == 1)
        {
            aif.C2.Add(writeNodes[0]);
        }
        else
        {
            var actGrp = MakeBase(0x274A, key.Left, key.Top, key.Width, key.Height, templateId: -1, lockFlag: 0);
            foreach (var wn in writeNodes)
                actGrp.C2.Add(wn);
            aif.C2.Add(actGrp);
        }

        key.C2.Add(aif); // c2[3] OnRelease
        return key;
    }

    private static CUnitNode BuildSingleVarWriteFromSpec(JsonElement item, int defaultComIdx, byte defaultStation)
    {
        string addrStr = GetRequiredStr(item, "address");
        PlcDataKind kind = PlcAddressCodec.ParseDataKind(GetOptStr(item, "dataType"));
        int wordLen = Math.Clamp(GetInt(item, "wordLength", GetInt(item, "words", 10)), 1, 120);
        int comIdx = GetComIndex(item, defaultComIdx);
        byte station = (byte)GetInt(item, "station", defaultStation);

        string valStr = "0";
        if (item.TryGetProperty("value", out var vEl))
        {
            valStr = vEl.ValueKind switch
            {
                JsonValueKind.String => vEl.GetString() ?? "",
                JsonValueKind.True => "1",
                JsonValueKind.False => "0",
                _ => vEl.GetRawText()
            };
            if (vEl.ValueKind == JsonValueKind.String && !item.TryGetProperty("dataType", out _))
                kind = PlcDataKind.String;
        }

        var enc = PlcAddressCodec.Encode(addrStr, kind, comIdx, station, wordLen);
        return MakeVarWrite(enc, writeConst: valStr);
    }

    private static CUnitNode BuildBitButton(JsonElement spec, int defaultComIdx, byte defaultStation)
    {
        var (key, _, _) = MakeButtonShell(spec, templateId: 105, defaultFill: 0x003D7A24);
        string addrStr = GetRequiredStr(spec, "address");
        int comIdx = GetComIndex(spec, defaultComIdx);
        byte station = (byte)GetInt(spec, "station", defaultStation);
        var enc = PlcAddressCodec.Encode(addrStr, PlcDataKind.Bit, comIdx, station);
        string mode = GetStr(spec, "mode", "toggle").Trim().ToLowerInvariant();

        if (mode == "momentary")
        {
            var pressIf = MakeBase(0x275B, key.Left, key.Top, key.Width, key.Height, lockFlag: 0);
            pressIf.SubData = (new byte[] { 0, 0 }, ExProp.Direct(1));
            pressIf.C2.Add(MakeVarWrite(enc, "1"));

            var relIf = MakeBase(0x275B, key.Left, key.Top, key.Width, key.Height, lockFlag: 0);
            relIf.SubData = (new byte[] { 0, 0 }, ExProp.Direct(1));
            relIf.C2.Add(MakeVarWrite(enc, "0"));

            key.C2.Add(pressIf);
            key.C2.Add(relIf);
        }
        else if (mode is "set_on" or "on" or "set")
        {
            key.C2.Add(MakeNop());
            var relIf = MakeBase(0x275B, key.Left, key.Top, key.Width, key.Height, lockFlag: 0);
            relIf.SubData = (new byte[] { 0, 0 }, ExProp.Direct(1));
            relIf.C2.Add(MakeVarWrite(enc, "1"));
            key.C2.Add(relIf);
        }
        else if (mode is "set_off" or "off" or "reset")
        {
            key.C2.Add(MakeNop());
            var relIf = MakeBase(0x275B, key.Left, key.Top, key.Width, key.Height, lockFlag: 0);
            relIf.SubData = (new byte[] { 0, 0 }, ExProp.Direct(1));
            relIf.C2.Add(MakeVarWrite(enc, "0"));
            key.C2.Add(relIf);
        }
        else // toggle / invert
        {
            key.C2.Add(MakeNop());
            var relIf = MakeBase(0x275B, key.Left, key.Top, key.Width, key.Height, lockFlag: 0);
            relIf.SubData = (new byte[] { 0, 0 }, ExProp.Direct(1));

            var vrBit = MakeVarRead(enc);
            var notNode = MakeBase(0x2732, key.Left, key.Top, 28, 16, lockFlag: 0);
            notNode.C1.Add(vrBit);
            var vwToggle = MakeVarWrite(enc, "");
            vwToggle.C1.Add(notNode);
            relIf.C2.Add(vwToggle);
            key.C2.Add(relIf);

            // Bind dynamic DFS indices after tree assembly
            var tmpFlat = new List<CUnitNode>();
            ReindexDfs(key, tmpFlat);
            notNode.SubData = (0, ExProp.Direct(vrBit.DfsIndex));
            ((VarRwPayload)vwToggle.SubData!).WriteLink = ExProp.Direct(notNode.DfsIndex);
        }

        return key;
    }

    private static CUnitNode BuildBitLamp(JsonElement spec, int defaultComIdx, byte defaultStation)
    {
        var (x, y, w, h) = GetRect(spec, 0, 0, 70, 26);
        string addrStr = GetRequiredStr(spec, "address");
        int comIdx = GetComIndex(spec, defaultComIdx);
        byte station = (byte)GetInt(spec, "station", defaultStation);
        var enc = PlcAddressCodec.Encode(addrStr, PlcDataKind.Bit, comIdx, station);

        string onText = GetStr(spec, "onText", "ON");
        string offText = GetStr(spec, "offText", "OFF");
        uint onColor = TxpContainer.ParseColorRef(GetOptStr(spec, "onColor"), 0x003EA016);
        uint offColor = TxpContainer.ParseColorRef(GetOptStr(spec, "offColor"), 0x008A7B6E);
        uint onFg = TxpContainer.ParseColorRef(GetOptStr(spec, "onFgColor"), 0x00FFFFFF);
        uint offFg = TxpContainer.ParseColorRef(GetOptStr(spec, "offFgColor"), 0x00FFFFFF);
        string shape = GetStr(spec, "shape", "round").ToLowerInvariant();
        int radius = GetInt(spec, "radius", 5);
        int fontSize = GetInt(spec, "fontSize", 13);

        CUnitNode MakeStateVisual(uint bgClr, uint fgClr, string txt)
        {
            var g = MakeBase(0x274A, x, y, w, h, lockFlag: 0);
            if (shape is "circle" or "ellipse")
            {
                var el = MakeBase(0x274B, x, y, w, h, lockFlag: 0);
                el.SubData = new PaintPayload
                {
                    LineColor = DarkenColorRef(bgClr, 0.7),
                    LineWidth = 1,
                    LineStyle = 0,
                    BrushType = 0,
                    BrushData = (bgClr, ExProp.Fixed),
                    FillEnable = 1,
                    CacheRef = RefHandle.Null
                };
                g.C2.Add(el);
            }
            else
            {
                g.C2.Add(MakeShapeRect(x, y, w, h, bgClr, DarkenColorRef(bgClr, 0.75), 1, true, shape == "rect" ? 0 : radius, lockFlag: 0));
            }
            if (!string.IsNullOrEmpty(txt))
                g.C2.Add(MakeTextNode(x + 2, y + 1, Math.Max(6, w - 4), Math.Max(6, h - 2), txt,
                    fgClr, bgClr, fontSize, bold: true, alignH: 1, alignV: 1, transparent: true, lockFlag: 0));
            return g;
        }

        // #0 AlterIf(cond = Direct(1)) -> C1[0]=#1 VarRead, C2[0]=ON, C2[1]=OFF
        var rootIf = MakeBase(0x275B, x, y, w, h, templateId: -1, lockFlag: 1);
        rootIf.SubData = (new byte[] { 0, 0 }, ExProp.Direct(1));
        rootIf.C1.Add(MakeVarRead(enc));
        rootIf.C2.Add(MakeStateVisual(onColor, onFg, onText));
        rootIf.C2.Add(MakeStateVisual(offColor, offFg, offText));
        return rootIf;
    }

    private static CUnitNode BuildMultiStateText(JsonElement spec, int defaultComIdx, byte defaultStation)
    {
        var (x, y, w, h) = GetRect(spec, 0, 0, 140, 26);
        string addrStr = GetRequiredStr(spec, "address");
        PlcDataKind kind = PlcAddressCodec.ParseDataKind(GetOptStr(spec, "dataType"));
        int comIdx = GetComIndex(spec, defaultComIdx);
        byte station = (byte)GetInt(spec, "station", defaultStation);
        var enc = PlcAddressCodec.Encode(addrStr, kind, comIdx, station);

        int fontSize = GetInt(spec, "fontSize", 13);
        bool bold = GetBool(spec, "bold", true);
        int radius = GetInt(spec, "radius", 4);
        byte alignH = ParseAlignH(GetOptStr(spec, "align") ?? "center");

        if (!spec.TryGetProperty("states", out var statesEl) || statesEl.ValueKind != JsonValueKind.Array || statesEl.GetArrayLength() == 0)
            throw new ArgumentException("multistate_text requires non-empty 'states' array.");

        var rootGrp = MakeBase(0x274A, x, y, w, h, templateId: -1, lockFlag: 1);
        var vrMain = MakeVarRead(enc);
        rootGrp.C1.Add(vrMain); // DFS #1!

        var pendingFixups = new List<(CUnitNode AlterIf, CUnitNode CmpNode, byte OpCode, int StateVal)>();

        foreach (var st in statesEl.EnumerateArray().Reverse())
        {
            int stVal = GetInt(st, "value", 0);
            string stText = GetStr(st, "text", stVal.ToString());
            uint bg = TxpContainer.ParseColorRef(GetOptStr(st, "bgColor") ?? GetOptStr(st, "fillColor"), 0x00645547);
            uint fg = TxpContainer.ParseColorRef(GetOptStr(st, "fgColor") ?? GetOptStr(st, "color"), 0x00FFFFFF);
            uint border = TxpContainer.ParseColorRef(GetOptStr(st, "borderColor"), DarkenColorRef(bg, 0.78));
            byte opCode = GetStr(st, "op", "==") switch
            {
                "!=" or "<>" => 2,
                ">" => 3,
                ">=" => 4,
                "<" => 5,
                "<=" => 6,
                _ => 1 // ==
            };

            var stIf = MakeBase(0x275B, x, y, w, h, lockFlag: 0);
            var cmp = MakeBase(0x273D, 0, 0, 32, 16, lockFlag: 0);
            stIf.C1.Add(cmp);

            var visGrp = MakeBase(0x274A, x, y, w, h, lockFlag: 0);
            visGrp.C2.Add(MakeShapeRect(x, y, w, h, bg, border, 1, true, radius, lockFlag: 0));
            visGrp.C2.Add(MakeTextNode(x + 3, y + 1, Math.Max(8, w - 6), Math.Max(8, h - 2), stText,
                fg, bg, fontSize, bold, alignH, 1, transparent: true, lockFlag: 0));
            stIf.C2.Add(visGrp);

            rootGrp.C2.Add(stIf);
            pendingFixups.Add((stIf, cmp, opCode, stVal));
        }

        var flat = new List<CUnitNode>();
        ReindexDfs(rootGrp, flat);
        foreach (var (stIf, cmp, opCode, stVal) in pendingFixups)
        {
            stIf.SubData = (new byte[] { 0, 0 }, ExProp.Direct(cmp.DfsIndex));
            cmp.SubData = (0, ExProp.Direct(vrMain.DfsIndex), opCode, stVal, ExProp.Fixed, (byte)0);
        }

        return rootGrp;
    }

    private static CUnitNode BuildNavButton(JsonElement spec)
    {
        bool active = GetBool(spec, "active", false);
        uint defFill = active ? 0x00B85A10u : 0x00523D2Cu;
        var (key, _, _) = MakeButtonShell(spec, templateId: 130, defaultFill: defFill, defaultFg: 0x00FFFFFF);
        int targetScreen = GetInt(spec, "targetScreen", GetInt(spec, "screenNo", 1));

        key.C2.Add(MakeNop());
        var aif = MakeBase(0x275B, key.Left, key.Top, key.Width, key.Height, lockFlag: 0);
        aif.SubData = (new byte[] { 0, 0 }, ExProp.Direct(1));

        var jmp = MakeBase(0x2754, key.Left, key.Top, 30, 16, lockFlag: 0);
        jmp.SubData = (targetScreen, ExProp.Fixed);
        aif.C2.Add(jmp);
        key.C2.Add(aif);
        return key;
    }

    // =========================================================================
    // JSON Helpers
    // =========================================================================
    private static (int X, int Y, int W, int H) GetRect(JsonElement el, int defX, int defY, int defW, int defH)
    {
        int x = GetInt(el, "x", GetInt(el, "left", defX));
        int y = GetInt(el, "y", GetInt(el, "top", defY));
        int w = GetInt(el, "w", GetInt(el, "width", defW));
        int h = GetInt(el, "h", GetInt(el, "height", defH));
        return (x, y, Math.Max(1, w), Math.Max(1, h));
    }

    private static int GetComIndex(JsonElement el, int defaultComIdx)
    {
        if (el.TryGetProperty("comIndex", out var p) && p.ValueKind == JsonValueKind.Number)
            return p.GetInt32();
        if (el.TryGetProperty("port", out var pStr) && pStr.ValueKind == JsonValueKind.String)
        {
            string s = pStr.GetString()!.Trim().ToLowerInvariant();
            if (s is "eth" or "ethernet" or "tcp" or "modbustcp") return 4;
            if (s is "com" or "plc" or "serial" or "rs485" or "rs232") return 1;
            if (s is "internal" or "hmi") return -1;
        }
        return defaultComIdx;
    }

    private static byte ParseAlignH(string? s) => (s ?? "").Trim().ToLowerInvariant() switch
    {
        "center" or "middle" => 1,
        "right" => 2,
        _ => 0
    };

    private static byte ParseAlignV(string? s) => (s ?? "").Trim().ToLowerInvariant() switch
    {
        "top" => 0,
        "bottom" => 2,
        _ => 1
    };

    private static uint DarkenColorRef(uint clr, double factor)
    {
        uint r = (uint)Math.Clamp((int)((clr & 0xFF) * factor), 0, 255);
        uint g = (uint)Math.Clamp((int)(((clr >> 8) & 0xFF) * factor), 0, 255);
        uint b = (uint)Math.Clamp((int)(((clr >> 16) & 0xFF) * factor), 0, 255);
        return (b << 16) | (g << 8) | r;
    }

    public static string GetRequiredStr(JsonElement el, string name)
    {
        string? s = GetOptStr(el, name);
        if (string.IsNullOrWhiteSpace(s))
            throw new ArgumentException($"Missing required property '{name}'.");
        return s;
    }

    public static string? GetOptStr(JsonElement el, string name)
    {
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v))
        {
            return v.ValueKind switch
            {
                JsonValueKind.String => v.GetString(),
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                _ => v.GetRawText()
            };
        }
        return null;
    }

    public static string GetStr(JsonElement el, string name, string defVal) => GetOptStr(el, name) ?? defVal;

    public static int GetInt(JsonElement el, string name, int defVal)
    {
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v))
        {
            if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n)) return n;
            if (v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), out int sn)) return sn;
        }
        return defVal;
    }

    public static bool GetBool(JsonElement el, string name, bool defVal)
    {
        if (el.ValueKind == JsonValueKind.Object && el.TryGetProperty(name, out var v))
        {
            if (v.ValueKind == JsonValueKind.True) return true;
            if (v.ValueKind == JsonValueKind.False) return false;
            if (v.ValueKind == JsonValueKind.String && bool.TryParse(v.GetString(), out bool b)) return b;
        }
        return defVal;
    }
}
