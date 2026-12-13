using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace XinjeTouchWin.McpServer;

public readonly record struct ExProp(byte Mode, int UnitIdx = 0, byte IsSelf = 0, int PropIdx = 0)
{
    public static readonly ExProp Fixed = new(0);
    public static ExProp Direct(int unitIdx) => new(1, unitIdx);
    public static ExProp Prop(int unitIdx, byte isSelf, int propIdx) => new(2, unitIdx, isSelf, propIdx);
}

public readonly record struct RefHandle(int IsNull, int BranchType = 0, int ItemId = 0)
{
    public static readonly RefHandle Null = new(1);
    public static RefHandle Of(int branchType, int itemId) => new(0, branchType, itemId);
}

public sealed record HavedProp(
    string Name,
    int DataType,
    ExProp Ex,
    List<(byte IsSelf, int TargetUnit, int TargetProp)> Members
);

public sealed class TxpDirNode
{
    public Guid ClassGuid { get; set; }
    public uint NodeFlags { get; set; } = 75;
    public byte[]? Data { get; set; }
    public List<TxpDirNode?> Children { get; set; } = new();

    // Populated during pack / parse
    public uint StartCluster { get; set; } = 0xFFFFFFFF;
    public uint ByteSize { get; set; }
    public uint StreamChecksum { get; set; } = 0x5AA55AA5;
}

public sealed class TxpDocument
{
    public ushort FileVersion { get; set; } = 0x78;
    public string VersionString { get; set; } = "v2.E.10\0";
    public string ModifiedTime { get; set; } = DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss");
    public TxpDirNode Root { get; set; } = new();
    public uint HeaderPayloadSum32 { get; set; }
    public bool HeaderPayloadSumValid { get; set; } = true;
    public bool DirTreeChecksumValid { get; set; } = true;
    public bool AllStreamChecksumsValid { get; set; } = true;
}

public sealed class CUnitNode
{
    public int DfsIndex { get; set; }
    public uint TypeId { get; set; }
    public string ClassName => TxpContainer.GetUnitClassName(TypeId);

    // Base CUnit fields (present when TypeId != 0x2730 CUnitNop)
    public List<CUnitNode> C1 { get; set; } = new();
    public List<CUnitNode> C2 { get; set; } = new();
    public List<HavedProp> Props { get; set; } = new();
    public byte VisibleFlag { get; set; } = 1;
    public int StatusFlags { get; set; }
    public int TemplateId { get; set; } = -1;
    public byte LockFlag { get; set; } = 1;
    public int Left { get; set; }
    public int Top { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public int RightPad { get; set; }
    public int BottomPad { get; set; }
    public string UnitName { get; set; } = "";
    public byte F88 { get; set; }
    public byte[] ScaleDoubles32 { get; set; } = new byte[32];
    public ExProp[] PosLinks { get; set; } = new[] { ExProp.Fixed, ExProp.Fixed, ExProp.Fixed, ExProp.Fixed };
    public List<HstyUnitStream> EmbeddedUnits { get; set; } = new();
    public byte F108 { get; set; }
    public int LayerId { get; set; }
    public ExProp VisibleLink { get; set; } = ExProp.Fixed;

    // Subclass payload stored in structured object or raw-preserving form
    public object? SubData { get; set; }
}

public sealed class HstyUnitStream
{
    public int IsNull { get; set; }
    public CUnitNode? Root { get; set; }
    public List<CUnitNode> FlatUnits { get; set; } = new();
    public int HasSubTrees { get; set; }
    public List<CUnitNode> SubTrees { get; set; } = new();
}

// Structured subclass payloads for clean inspection & manipulation
public sealed class VarRwPayload
{
    public byte UnitType { get; set; }
    public int ComIdx { get; set; }
    public byte RegType { get; set; }
    public byte SubMode { get; set; } = 1;
    public int Addr { get; set; }
    public int? SubAddr { get; set; }
    public ExProp AddrLink { get; set; } = ExProp.Fixed;
    public ExProp? SubLink { get; set; }
    public byte ValType { get; set; }
    public byte StationNo { get; set; }
    public ExProp StationLink { get; set; } = ExProp.Fixed;
    public int RegCount { get; set; }
    public byte IndirectStation { get; set; }
    // Only for CUnitActVarWrite (0x275a)
    public string WriteConst { get; set; } = "";
    public ExProp WriteLink { get; set; } = ExProp.Fixed;
}

public sealed class TextPayload
{
    public byte[] FmtB4 { get; set; } = new byte[] { 0, 1, 0, 0 };
    public string Text { get; set; } = "";
    public byte[] AlignB2 { get; set; } = new byte[] { 0, 1 };
    public uint FgColor { get; set; }
    public uint BgColor { get; set; } = 0x00FFFFFF;
    public byte[] LogFont92 { get; set; } = TxpContainer.MakeLogFont(-16, 400, "微软雅黑");
    public byte[] NumB3 { get; set; } = new byte[] { 2, 6, 1 };
    public ExProp[] Ex9 { get; set; } = Enumerable.Repeat(ExProp.Fixed, 9).ToArray();
    public byte[] StyleBox68 { get; set; } = TxpContainer.DefaultTextStyleBox68();
    public ExProp Ex10 { get; set; } = ExProp.Fixed;
    public byte[] PadB2 { get; set; } = new byte[2];
    public (RefHandle R0, RefHandle R1)? Refs { get; set; } = (RefHandle.Null, RefHandle.Null);
    public int MultiLangCount { get; set; }
    public (int CurLan, List<(string Str, byte[] Lf, RefHandle? Ref)> Items)? MultiLang { get; set; }
    public (int HasExt, (int F0, List<(uint Clr, ExProp Ex)> Items)? Ext)? Ext68 { get; set; } = (0, null);
    public int? Ext6A { get; set; } = 0;
}

public sealed class PaintPayload
{
    public uint LineColor { get; set; }
    public int LineWidth { get; set; } = 1;
    public byte LineStyle { get; set; }
    public byte BrushType { get; set; }
    public object BrushData { get; set; } = (0x00FFFFFFu, ExProp.Fixed);
    public byte FillEnable { get; set; } = 1;
    public ExProp[] Ex4 { get; set; } = Enumerable.Repeat(ExProp.Fixed, 4).ToArray();
    public RefHandle? CacheRef { get; set; } = RefHandle.Null;
    public object? ExtData { get; set; }
}

public sealed class KeyPayload
{
    public byte[] B2 { get; set; } = new byte[] { 1, 0 };
    public ExProp Ex1 { get; set; } = ExProp.Fixed;
    public byte PhysKey { get; set; } = 255;
    public ExProp Ex2 { get; set; } = ExProp.Fixed;
    public (int I0, ExProp Ex)? Old64 { get; set; }
    public (byte B0, ExProp Ex1, int Delay, ExProp Ex2)? V73 { get; set; } = (1, ExProp.Fixed, 0, ExProp.Fixed);
}

public sealed class InputDataPayload
{
    public (int Act0, ExProp ActEx) Act { get; set; } = (0, ExProp.Fixed);
    public byte[] CfgB9 { get; set; } = new byte[] { 0, 3, 0, 5, 0, 0xcd, 0, 0xcd, 0 };
    public ExProp[] Ex6 { get; set; } = Enumerable.Repeat(ExProp.Fixed, 6).ToArray();
    public (int HasExt, (int F0, List<(uint Clr, ExProp Ex)> Items)? Ext)? Ext68 { get; set; } = (0, null);
    public (byte Mask, ExProp Ex)? Ext6E { get; set; } = (0, ExProp.Fixed);
}

public sealed class RangePayload
{
    public int Act0 { get; set; }
    public ExProp ValLink { get; set; } = ExProp.Fixed;
    public byte[] FlagsB2 { get; set; } = new byte[] { 3, 0 };
    public int MaxVal { get; set; } = 65535;
    public ExProp MaxLink { get; set; } = ExProp.Fixed;
    public byte MinFlag { get; set; }
    public int MinVal { get; set; }
    public ExProp MinLink { get; set; } = ExProp.Fixed;
}

public sealed class ArchiveReader
{
    private readonly byte[] _buf;
    public int Pos { get; private set; }
    public int Length => _buf.Length;
    public int Remaining => _buf.Length - Pos;

    public ArchiveReader(byte[] buf, int startPos = 0)
    {
        _buf = buf;
        Pos = startPos;
    }

    public byte[] Raw(int n)
    {
        if (Pos + n > _buf.Length)
            throw new EndOfStreamException($"ArchiveReader EOF reading {n} bytes at 0x{Pos:X}/0x{_buf.Length:X}");
        var slice = new byte[n];
        Buffer.BlockCopy(_buf, Pos, slice, 0, n);
        Pos += n;
        return slice;
    }

    public byte U8() => _buf[Pos++];
    public ushort U16() { ushort v = BinaryPrimitives.ReadUInt16LittleEndian(_buf.AsSpan(Pos, 2)); Pos += 2; return v; }
    public int I32() { int v = BinaryPrimitives.ReadInt32LittleEndian(_buf.AsSpan(Pos, 4)); Pos += 4; return v; }
    public uint U32() { uint v = BinaryPrimitives.ReadUInt32LittleEndian(_buf.AsSpan(Pos, 4)); Pos += 4; return v; }

    public string CStringW()
    {
        if (Pos + 3 <= _buf.Length && _buf[Pos] == 0xFF && _buf[Pos + 1] == 0xFE && _buf[Pos + 2] == 0xFF)
        {
            Pos += 3;
            int b0 = U8();
            int nChars;
            if (b0 < 0xFF) nChars = b0;
            else
            {
                ushort w = U16();
                nChars = w < 0xFFFF ? w : (int)U32();
            }
            byte[] payload = Raw(nChars * 2);
            return Encoding.Unicode.GetString(payload);
        }
        else
        {
            int b0 = U8();
            int nBytes;
            if (b0 < 0xFF) nBytes = b0;
            else
            {
                ushort w = U16();
                nBytes = w < 0xFFFF ? w : (int)U32();
            }
            byte[] payload = Raw(nBytes);
            return TouchWinLocator.GbkEncoding.GetString(payload);
        }
    }

    public RefHandle ReadRefHandle()
    {
        int isNull = I32();
        return isNull == 0 ? new RefHandle(0, I32(), I32()) : new RefHandle(isNull);
    }

    public ExProp ReadExProp()
    {
        byte mode = U8();
        return mode switch
        {
            0 => ExProp.Fixed,
            1 => new ExProp(1, I32()),
            2 => new ExProp(2, I32(), U8(), I32()),
            _ => throw new InvalidDataException($"Invalid EXPROPERTY mode 0x{mode:X2} at 0x{Pos - 1:X}")
        };
    }
}

public sealed class ArchiveWriter
{
    private readonly MemoryStream _ms = new();

    public byte[] ToArray() => _ms.ToArray();
    public int Length => (int)_ms.Length;

    public void Raw(ReadOnlySpan<byte> b) => _ms.Write(b);
    public void U8(byte v) => _ms.WriteByte(v);

    public void U16(ushort v)
    {
        Span<byte> b = stackalloc byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(b, v);
        _ms.Write(b);
    }

    public void I32(int v)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(b, v);
        _ms.Write(b);
    }

    public void U32(uint v)
    {
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, v);
        _ms.Write(b);
    }

    public void CStringW(string s)
    {
        s ??= "";
        byte[] enc = Encoding.Unicode.GetBytes(s);
        int nChars = enc.Length / 2;
        _ms.WriteByte(0xFF);
        _ms.WriteByte(0xFE);
        _ms.WriteByte(0xFF);
        if (nChars < 0xFF)
        {
            _ms.WriteByte((byte)nChars);
        }
        else if (nChars < 0xFFFF)
        {
            _ms.WriteByte(0xFF);
            U16((ushort)nChars);
        }
        else
        {
            _ms.WriteByte(0xFF);
            U16(0xFFFF);
            U32((uint)nChars);
        }
        _ms.Write(enc);
    }

    public void WriteRefHandle(RefHandle h)
    {
        I32(h.IsNull);
        if (h.IsNull == 0)
        {
            I32(h.BranchType);
            I32(h.ItemId);
        }
    }

    public void WriteExProp(ExProp ex)
    {
        U8(ex.Mode);
        if (ex.Mode == 1)
        {
            I32(ex.UnitIdx);
        }
        else if (ex.Mode == 2)
        {
            I32(ex.UnitIdx);
            U8(ex.IsSelf);
            I32(ex.PropIdx);
        }
    }
}

public static class TxpContainer
{
    public const int HeaderSize = 0x10000;
    public const int ClusterSize = 0x400; // 1024B
    public const int ClustersPerGroup = 256;
    public const int GroupByteSize = ClusterSize * ClustersPerGroup; // 256 KB
    public const int TxpUnitFlags = 0x1E;

    private static readonly byte[] MagicBytes = Encoding.ASCII.GetBytes("xinje_display_file\0");

    private static readonly Dictionary<uint, uint> LegacyToNew = new()
    {
        [0x8021] = 0x2710, [0x8068] = 0x2711, [0x8075] = 0x2712, [0x800c] = 0x2713, [0x80cd] = 0x2714,
        [0x8083] = 0x2715, [0x8046] = 0x2716, [0x8069] = 0x2717, [0x8008] = 0x2718, [0x80cf] = 0x2719,
        [0x80d0] = 0x271a, [0x80dd] = 0x271b, [0x80df] = 0x271c, [0x80e4] = 0x271d, [0x80fb] = 0x271e,
        [0x8056] = 0x271f, [0x8102] = 0x2720, [0x8101] = 0x2721, [0x8078] = 0x2722, [0x8011] = 0x2723,
        [0x8073] = 0x2724, [0x80e3] = 0x2725, [0x80de] = 0x2726, [0x80e0] = 0x2727, [0x80e1] = 0x2728,
        [0x80ce] = 0x2729, [0x8049] = 0x272a, [0x80f4] = 0x272b, [0x80f6] = 0x272c, [0x80ba] = 0x272d,
        [0x8098] = 0x272e, [0x80b7] = 0x272f, [0x006d] = 0x2730, [0x809a] = 0x2731, [0x8048] = 0x2732,
        [0x8081] = 0x2733, [0x8072] = 0x2734, [0x800d] = 0x2736, [0x8022] = 0x2737, [0x8029] = 0x2738,
        [0x8071] = 0x2739, [0x8100] = 0x273a, [0x809e] = 0x273b, [0x80a0] = 0x273c, [0x80a3] = 0x273d,
        [0x80a6] = 0x273e, [0x80aa] = 0x273f, [0x8041] = 0x2740, [0x80ab] = 0x2741, [0x80b0] = 0x2742,
        [0x80b2] = 0x2743, [0x80af] = 0x2744, [0x80bd] = 0x2745, [0x80be] = 0x2746, [0x8106] = 0x2747,
        [0x80a7] = 0x2748, [0x80ae] = 0x2749, [0x006b] = 0x274a, [0x8023] = 0x274b, [0x8042] = 0x274c,
        [0x8043] = 0x274d, [0x8024] = 0x274e, [0x8045] = 0x274f, [0x8047] = 0x2750, [0x8058] = 0x2751,
        [0x80fc] = 0x2752, [0x8074] = 0x2753, [0x805b] = 0x2754, [0x805a] = 0x2755, [0x805c] = 0x2756,
        [0x8105] = 0x2757, [0x803b] = 0x2758, [0x805d] = 0x2759, [0x805e] = 0x275a, [0x805f] = 0x275b,
        [0x8044] = 0x275c, [0x808e] = 0x275d, [0x8085] = 0x275e, [0x808b] = 0x275f, [0x808f] = 0x2760,
        [0x8094] = 0x2761, [0x8161] = 0x2762, [0x819e] = 0x2763, [0x80a4] = 0x2764, [0x80a1] = 0x2765,
        [0x81cd] = 0x2766, [0x81dc] = 0x2767, [0x81df] = 0x2768, [0xf0a7] = 0x2769, [0xf0a9] = 0x276a,
    };

    private static readonly Dictionary<uint, string> UnitNames = new()
    {
        [0x2710] = "CUnitPaintLine", [0x2711] = "CUnitActIOExport", [0x2712] = "CUnitActIOImport",
        [0x2713] = "CUnitActInputchar", [0x2714] = "CUnitTrend", [0x2715] = "CUnitTimeChart",
        [0x2716] = "CUnitXYTrend", [0x2717] = "CUnitXYTrendEx", [0x2718] = "CUnitPaintFoldEx",
        [0x271c] = "CUnitActATriangle", [0x271d] = "CUnitActLcd", [0x271e] = "CUnitActFor",
        [0x2724] = "CUnitActRange", [0x2725] = "CUnitActBeep", [0x2726] = "CUnitActTriangle",
        [0x2727] = "CUnitActExponentPow", [0x2728] = "CUnitActExponentSqrt", [0x272a] = "CUnitTable",
        [0x272d] = "CUnitPrint", [0x272e] = "CUnitFrame", [0x272f] = "CUnitActLight",
        [0x2730] = "CUnitNop", [0x2731] = "CUnitActSpecial", [0x2732] = "CUnitActNot",
        [0x2733] = "CUnitActOpenpassword", [0x2734] = "CUnitActPassword", [0x2737] = "CUnitPaintRect",
        [0x2738] = "CUnitPaintRectRound", [0x2739] = "CUnitActCall", [0x273a] = "CUnitActCode",
        [0x273b] = "CUnitActOpteGeneral", [0x273c] = "CUnitActOpteLogic", [0x273d] = "CUnitActOpteCompare",
        [0x273e] = "CUnitActEdge", [0x273f] = "CUnitActConvert", [0x2740] = "CUnitActConvertEx",
        [0x2741] = "CUnitBlock", [0x2742] = "CUnitActCounter", [0x2743] = "CUnitActPulse",
        [0x2744] = "CUnitActRtc", [0x2745] = "CUnitActDataValue", [0x2746] = "CUnitActDataAssign",
        [0x2747] = "CUnitActCallMacroFunc", [0x2748] = "CUnitActWindow", [0x2749] = "CUnitWindow",
        [0x274a] = "CUnitGroup", [0x274b] = "CUnitPaintEllipse", [0x274c] = "CUnitPaintArc",
        [0x274d] = "CUnitPaintFold", [0x274e] = "CUnitText", [0x274f] = "CUnitMap",
        [0x2750] = "CUnitAlterSwitch", [0x2751] = "CUnitActInput", [0x2752] = "CUnitActDatalocationInput",
        [0x2753] = "CUnitActInputdata", [0x2754] = "CUnitActJump", [0x2755] = "CUnitKey",
        [0x2756] = "CUnitActArray", [0x2757] = "CUnitSimArray", [0x2759] = "CUnitActVarRead",
        [0x275a] = "CUnitActVarWrite", [0x275b] = "CUnitAlterIf", [0x275c] = "CUnitActBenchmark",
        [0x275d] = "CUnitActEnumerate", [0x275e] = "CUnitActCopyFile", [0x275f] = "CUnitActDelFile",
        [0x2760] = "CUnitActDownFile", [0x2761] = "CUnitOrbitProgress", [0x2762] = "CUnitCameraPic",
        [0x2763] = "CUnitMarcoDCMap", [0x2765] = "CUnitExplorer", [0x2766] = "CUnitActFormat",
        [0x2767] = "CUnitQRCode", [0x2768] = "CUnitHstyEventExport", [0x2769] = "CUnitActInputdataDDW",
        [0x276a] = "CUnitTextDDW",
    };

    public static string GetUnitClassName(uint tid) =>
        UnitNames.TryGetValue(tid, out var s) ? s : $"CUnit_0x{tid:X4}";

    public static byte[] DefaultTextStyleBox68()
    {
        byte[] b = new byte[68];
        b[28] = 1;
        return b;
    }

    public static byte[] MakeLogFont(int height = -16, int weight = 400, string faceName = "微软雅黑")
    {
        byte[] buf = new byte[92];
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(0, 4), height);
        BinaryPrimitives.WriteInt32LittleEndian(buf.AsSpan(16, 4), weight);
        buf[23] = 0x86; // GB2312_CHARSET
        byte[] fb = Encoding.Unicode.GetBytes(faceName ?? "宋体");
        int copyLen = Math.Min(62, fb.Length);
        Buffer.BlockCopy(fb, 0, buf, 28, copyLen);
        return buf;
    }

    /// <summary>
    /// Converts "#RRGGBB" CSS hex or "0xBBGGRR" into Win32 COLORREF (0x00BBGGRR).
    /// </summary>
    public static uint ParseColorRef(string? colorStr, uint defaultColorRef = 0x00000000)
    {
        if (string.IsNullOrWhiteSpace(colorStr))
            return defaultColorRef;
        string s = colorStr.Trim();
        if (s.StartsWith('#'))
        {
            string hex = s[1..];
            if (hex.Length == 6 && uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
            {
                uint r = (rgb >> 16) & 0xFF;
                uint g = (rgb >> 8) & 0xFF;
                uint b = rgb & 0xFF;
                return (b << 16) | (g << 8) | r;
            }
        }
        else if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                 uint.TryParse(s[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint raw))
        {
            return raw & 0x00FFFFFF;
        }
        else if (uint.TryParse(s, out uint dec))
        {
            return dec & 0x00FFFFFF;
        }
        return defaultColorRef;
    }

    public static string FormatColorHex(uint colorRef)
    {
        uint r = colorRef & 0xFF;
        uint g = (colorRef >> 8) & 0xFF;
        uint b = (colorRef >> 16) & 0xFF;
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    public static uint ComputeInvertedByteSum(ReadOnlySpan<byte> data)
    {
        uint sum = 0;
        foreach (byte b in data)
            sum += b;
        return ~sum;
    }

    public static uint ComputePayloadWordSum32(ReadOnlySpan<byte> payload)
    {
        uint sum = 0;
        for (int i = 0; i + 4 <= payload.Length; i += 4)
            sum += BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice(i, 4));
        return sum;
    }

    public static TxpDocument LoadTxp(string path)
    {
        byte[] raw = File.ReadAllBytes(path);
        if (raw.Length < HeaderSize + GroupByteSize)
            throw new InvalidDataException($"File '{path}' is too small to be a valid TouchWin .txp project.");

        for (int i = 0; i < MagicBytes.Length; i++)
        {
            if (raw[i] != MagicBytes[i])
                throw new InvalidDataException($"File '{path}' does not have 'xinje_display_file\\0' magic header.");
        }

        var hr = new ArchiveReader(raw, 0);
        hr.Raw(19);
        ushort fileVer = hr.U16();
        int verLen = hr.I32();
        string verStr = Encoding.ASCII.GetString(hr.Raw(verLen));
        uint cShift = hr.U32();
        if (cShift != 10)
            throw new InvalidDataException($"Unexpected cluster shift {cShift} (expected 10 = 1024B).");

        uint headerSum = 0;
        bool headerSumOk = true;
        if (fileVer >= 0x69)
        {
            headerSum = hr.U32();
            uint actualSum = ComputePayloadWordSum32(raw.AsSpan(HeaderSize));
            headerSumOk = (headerSum == actualSum);
        }

        string modTime = fileVer >= 0x6F ? hr.CStringW() : "";

        int numGroups = (raw.Length - HeaderSize) / GroupByteSize;
        var fat = new int[numGroups * ClustersPerGroup];
        for (int g = 0; g < numGroups; g++)
        {
            int baseOff = HeaderSize + g * GroupByteSize;
            for (int i = 0; i < ClustersPerGroup; i++)
                fat[g * ClustersPerGroup + i] = BinaryPrimitives.ReadInt32LittleEndian(raw.AsSpan(baseOff + i * 4, 4));
        }

        byte[] ReadClusterChain(uint startClus, uint? trimSize = null)
        {
            if (startClus == 0xFFFFFFFF)
                return Array.Empty<byte>();
            using var ms = new MemoryStream();
            int c = (int)startClus;
            int guard = 0;
            while (true)
            {
                if (c < 0 || c >= fat.Length || ++guard > fat.Length)
                    throw new InvalidDataException($"Corrupt FAT chain starting at cluster {startClus}.");
                ms.Write(raw, HeaderSize + c * ClusterSize, ClusterSize);
                int next = fat[c];
                if (next == -3) break;
                if (next <= 0)
                    throw new InvalidDataException($"Unexpected FAT value {next} at cluster {c}.");
                c = next;
            }
            byte[] full = ms.ToArray();
            if (trimSize.HasValue)
            {
                if (full.Length < trimSize.Value)
                    throw new InvalidDataException($"Cluster chain {startClus} shorter ({full.Length}) than stream size ({trimSize.Value}).");
                if (full.Length == trimSize.Value) return full;
                var trimmed = new byte[trimSize.Value];
                Buffer.BlockCopy(full, 0, trimmed, 0, (int)trimSize.Value);
                return trimmed;
            }
            return full;
        }

        byte[] c1Blob = ReadClusterChain(1);
        int d8 = BinaryPrimitives.ReadInt32LittleEndian(c1Blob.AsSpan(0, 4));
        int pos = 4;
        bool treeChkOk = true;
        if (fileVer >= 0x68)
        {
            uint expectedTreeChk = BinaryPrimitives.ReadUInt32LittleEndian(c1Blob.AsSpan(4, 4));
            int treeEnd = d8 + 4;
            uint actualTreeChk = ComputeInvertedByteSum(c1Blob.AsSpan(8, treeEnd - 8));
            treeChkOk = (expectedTreeChk == actualTreeChk);
            pos = 8;
        }

        bool allStreamsOk = true;

        TxpDirNode ReadDirNode(ref int p)
        {
            var guid = new Guid(c1Blob.AsSpan(p, 16));
            p += 16;
            uint f14 = BinaryPrimitives.ReadUInt32LittleEndian(c1Blob.AsSpan(p, 4));
            uint clus = BinaryPrimitives.ReadUInt32LittleEndian(c1Blob.AsSpan(p + 4, 4));
            uint sz = BinaryPrimitives.ReadUInt32LittleEndian(c1Blob.AsSpan(p + 8, 4));
            p += 12;
            uint chk = 0x5AA55AA5;
            if (fileVer >= 0x66)
            {
                chk = BinaryPrimitives.ReadUInt32LittleEndian(c1Blob.AsSpan(p, 4));
                p += 4;
            }
            int cnt = BinaryPrimitives.ReadInt32LittleEndian(c1Blob.AsSpan(p, 4));
            p += 4;

            byte[]? streamData = null;
            if (clus == 0xFFFFFFFF)
            {
                if (fileVer >= 0x66 && chk != 0x5AA55AA5)
                    allStreamsOk = false;
            }
            else
            {
                streamData = ReadClusterChain(clus, sz);
                if (fileVer >= 0x66 && chk != ComputeInvertedByteSum(streamData))
                    allStreamsOk = false;
            }

            var node = new TxpDirNode
            {
                ClassGuid = guid,
                NodeFlags = f14,
                StartCluster = clus,
                ByteSize = sz,
                StreamChecksum = chk,
                Data = streamData
            };

            for (int i = 0; i < cnt; i++)
            {
                int present = BinaryPrimitives.ReadInt32LittleEndian(c1Blob.AsSpan(p, 4));
                p += 4;
                node.Children.Add(present != 0 ? ReadDirNode(ref p) : null);
            }
            return node;
        }

        var rootNode = ReadDirNode(ref pos);

        return new TxpDocument
        {
            FileVersion = fileVer,
            VersionString = verStr,
            ModifiedTime = modTime,
            Root = rootNode,
            HeaderPayloadSum32 = headerSum,
            HeaderPayloadSumValid = headerSumOk,
            DirTreeChecksumValid = treeChkOk,
            AllStreamChecksumsValid = allStreamsOk
        };
    }

    public static void SaveTxp(TxpDocument doc, string outputPath)
    {
        // Upgrade modern 0x76/0x77 templates to 0x78 ("v2.E.10\0") so TWinEx v2.E.10 opens with zero backup prompts,
        // while preserving exact schema version for any legacy (< 0x76) panel templates.
        ushort ver = doc.FileVersion >= 0x76 ? (ushort)0x78 : doc.FileVersion;
        string verStr = doc.FileVersion >= 0x76 ? "v2.E.10\0" : doc.VersionString;
        doc.FileVersion = ver;
        doc.VersionString = verStr;
        string modTime = DateTime.Now.ToString("yyyy.MM.dd HH:mm:ss");

        int CountDirBytes(TxpDirNode nd)
        {
            int tot = 36 + 4 * nd.Children.Count;
            foreach (var ch in nd.Children)
            {
                if (ch != null)
                    tot += CountDirBytes(ch);
            }
            return tot;
        }

        int c1TotalLen = 8 + CountDirBytes(doc.Root);
        int c1Clusters = (c1TotalLen + ClusterSize - 1) / ClusterSize;

        var clusters = new Dictionary<int, byte[]>();
        var fat = new Dictionary<int, int> { [0] = 0 };

        var c1Chain = new List<int>(c1Clusters);
        int cur = 1;
        while (c1Chain.Count < c1Clusters)
        {
            if (cur % ClustersPerGroup == 0)
                fat[cur] = 0;
            else
                c1Chain.Add(cur);
            cur++;
        }
        for (int i = 0; i < c1Chain.Count; i++)
            fat[c1Chain[i]] = (i + 1 < c1Chain.Count) ? c1Chain[i + 1] : -3;

        int nextClus = cur;

        (uint Start, uint Size, uint Chk) AllocStream(byte[]? data)
        {
            if (data == null || data.Length == 0)
                return (0xFFFFFFFF, 0, 0x5AA55AA5);

            uint chk = ComputeInvertedByteSum(data);
            int nClus = (data.Length + ClusterSize - 1) / ClusterSize;
            var chain = new List<int>(nClus);
            while (chain.Count < nClus)
            {
                int c = nextClus++;
                if (c % ClustersPerGroup == 0)
                {
                    fat[c] = 0;
                    continue;
                }
                chain.Add(c);
            }

            for (int i = 0; i < chain.Count; i++)
            {
                int c = chain[i];
                var block = new byte[ClusterSize];
                int srcOff = i * ClusterSize;
                int copyLen = Math.Min(ClusterSize, data.Length - srcOff);
                Buffer.BlockCopy(data, srcOff, block, 0, copyLen);
                clusters[c] = block;
                fat[c] = (i + 1 < chain.Count) ? chain[i + 1] : -3;
            }

            return ((uint)chain[0], (uint)data.Length, chk);
        }

        void AssignStreamsRecursive(TxpDirNode nd)
        {
            (nd.StartCluster, nd.ByteSize, nd.StreamChecksum) = AllocStream(nd.Data);
            foreach (var ch in nd.Children)
            {
                if (ch != null)
                    AssignStreamsRecursive(ch);
            }
        }

        AssignStreamsRecursive(doc.Root);

        var dirWriter = new ArchiveWriter();
        void WriteDirRecursive(TxpDirNode nd)
        {
            Span<byte> gBytes = stackalloc byte[16];
            nd.ClassGuid.TryWriteBytes(gBytes);
            dirWriter.Raw(gBytes);
            dirWriter.U32(nd.NodeFlags);
            dirWriter.U32(nd.StartCluster);
            dirWriter.U32(nd.ByteSize);
            dirWriter.U32(nd.StreamChecksum);
            dirWriter.I32(nd.Children.Count);
            foreach (var ch in nd.Children)
            {
                if (ch == null)
                {
                    dirWriter.I32(0);
                }
                else
                {
                    dirWriter.I32(1);
                    WriteDirRecursive(ch);
                }
            }
        }

        WriteDirRecursive(doc.Root);
        byte[] dirNodesBytes = dirWriter.ToArray();
        uint treeChk = ComputeInvertedByteSum(dirNodesBytes);

        var c1Writer = new ArchiveWriter();
        c1Writer.I32(dirNodesBytes.Length + 4);
        c1Writer.U32(treeChk);
        c1Writer.Raw(dirNodesBytes);
        byte[] c1Full = c1Writer.ToArray();

        for (int i = 0; i < c1Chain.Count; i++)
        {
            var block = new byte[ClusterSize];
            int srcOff = i * ClusterSize;
            int copyLen = Math.Min(ClusterSize, c1Full.Length - srcOff);
            Buffer.BlockCopy(c1Full, srcOff, block, 0, copyLen);
            clusters[c1Chain[i]] = block;
        }

        int totalGroups = Math.Max(1, (nextClus + ClustersPerGroup - 1) / ClustersPerGroup);
        int totalClusters = totalGroups * ClustersPerGroup;
        byte[] payload = new byte[totalClusters * ClusterSize];

        for (int g = 0; g < totalGroups; g++)
            fat[g * ClustersPerGroup] = 0;

        for (int c = 0; c < totalClusters; c++)
        {
            if (c % ClustersPerGroup == 0) continue;
            if (clusters.TryGetValue(c, out byte[]? block))
            {
                Buffer.BlockCopy(block, 0, payload, c * ClusterSize, ClusterSize);
            }
            else
            {
                fat[c] = -2;
            }
        }

        for (int g = 0; g < totalGroups; g++)
        {
            int baseClus = g * ClustersPerGroup;
            int byteOff = baseClus * ClusterSize;
            for (int i = 0; i < ClustersPerGroup; i++)
            {
                int val = fat.TryGetValue(baseClus + i, out int fv) ? fv : -2;
                BinaryPrimitives.WriteInt32LittleEndian(payload.AsSpan(byteOff + i * 4, 4), val);
            }
        }

        uint payloadSum32 = ComputePayloadWordSum32(payload);

        byte[] header = new byte[HeaderSize];
        var hw = new ArchiveWriter();
        hw.Raw(MagicBytes);
        hw.U16(ver);
        byte[] verBytes = Encoding.ASCII.GetBytes(verStr);
        hw.I32(verBytes.Length);
        hw.Raw(verBytes);
        hw.U32(10);
        hw.U32(payloadSum32);
        hw.CStringW(modTime);
        byte[] hdrPrefix = hw.ToArray();
        Buffer.BlockCopy(hdrPrefix, 0, header, 0, hdrPrefix.Length);

        string? parentDir = Path.GetDirectoryName(Path.GetFullPath(outputPath));
        if (!string.IsNullOrEmpty(parentDir))
            Directory.CreateDirectory(parentDir);

        using var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write, FileShare.None);
        fs.Write(header, 0, header.Length);
        fs.Write(payload, 0, payload.Length);
    }

    // =========================================================================
    // FULL CUnit / CHstyUnit PARSER & SERIALIZER
    // =========================================================================
    public static HstyUnitStream ParseHstyUnit(byte[] streamBytes, ushort ver, int flags = TxpUnitFlags)
    {
        var r = new ArchiveReader(streamBytes);
        return ParseHstyUnitFromReader(r, ver, flags);
    }

    public static byte[] SerializeHstyUnit(HstyUnitStream hu, ushort ver = 0x78, int flags = TxpUnitFlags)
    {
        var w = new ArchiveWriter();
        WriteHstyUnitToWriter(w, hu, ver, flags);
        return w.ToArray();
    }

    private static HstyUnitStream ParseHstyUnitFromReader(ArchiveReader r, ushort ver, int flags)
    {
        var hu = new HstyUnitStream { IsNull = r.I32() };
        if (hu.IsNull == 0)
        {
            hu.Root = ParseUnitTree(r, ver, flags, hu.FlatUnits);
        }
        if ((flags & 2) != 0)
        {
            hu.HasSubTrees = r.I32();
            if (hu.HasSubTrees != 0)
            {
                int cnt = r.I32();
                for (int i = 0; i < cnt; i++)
                {
                    var subFlat = new List<CUnitNode>();
                    hu.SubTrees.Add(ParseUnitTree(r, ver, flags, subFlat));
                }
            }
        }
        return hu;
    }

    private static void WriteHstyUnitToWriter(ArchiveWriter w, HstyUnitStream hu, ushort ver, int flags)
    {
        w.I32(hu.IsNull);
        if (hu.IsNull == 0 && hu.Root != null)
        {
            WriteUnitTree(w, hu.Root, ver, flags);
        }
        if ((flags & 2) != 0)
        {
            w.I32(hu.HasSubTrees);
            if (hu.HasSubTrees != 0)
            {
                w.I32(hu.SubTrees.Count);
                foreach (var st in hu.SubTrees)
                    WriteUnitTree(w, st, ver, flags);
            }
        }
    }

    private static int Bgr24Size(int w, int h) => (((w * 24 + 31) / 32) * 4) * Math.Abs(h);
    private static int Mask1Size(int w, int h) => (((w + 15) / 16) * 2) * Math.Abs(h);

    private static (int F0, List<(uint Clr, ExProp Ex)> Items) ReadExtra4181C0(ArchiveReader r)
    {
        int f0 = r.I32();
        var items = new List<(uint, ExProp)>(4);
        for (int i = 0; i < 4; i++) items.Add((r.U32(), r.ReadExProp()));
        return (f0, items);
    }

    private static void WriteExtra4181C0(ArchiveWriter w, (int F0, List<(uint Clr, ExProp Ex)> Items) ext)
    {
        w.I32(ext.F0);
        foreach (var (clr, ex) in ext.Items) { w.U32(clr); w.WriteExProp(ex); }
    }

    private static object ReadBrush(ArchiveReader r, byte btype) => btype switch
    {
        0 => (r.U32(), r.ReadExProp()),
        1 or 2 => (r.U32(), r.ReadExProp(), r.I32()),
        3 => (r.U32(), r.U32(), r.I32(), r.I32(), r.U8(), r.ReadExProp(), r.ReadExProp()),
        4 => (r.Raw(20), r.Raw(12), r.U8(), r.U8(), r.U16(),
              new[] { r.ReadExProp(), r.ReadExProp(), r.ReadExProp(), r.ReadExProp(), r.ReadExProp() },
              r.U8(), r.U32()),
        5 => (r.U32(), r.U32(), r.Raw(16), r.ReadExProp(), r.ReadExProp()),
        _ => throw new InvalidDataException($"Unknown brush_type={btype} at 0x{r.Pos:X}")
    };

    private static void WriteBrush(ArchiveWriter w, byte btype, object br)
    {
        switch (btype)
        {
            case 0:
                var b0 = ((uint Clr, ExProp Ex))br;
                w.U32(b0.Clr); w.WriteExProp(b0.Ex);
                break;
            case 1:
            case 2:
                var b12 = ((uint Clr, ExProp Ex, int Sty))br;
                w.U32(b12.Clr); w.WriteExProp(b12.Ex); w.I32(b12.Sty);
                break;
            case 3:
                var b3 = ((uint C1, uint C2, int I1, int I2, byte F, ExProp E1, ExProp E2))br;
                w.U32(b3.C1); w.U32(b3.C2); w.I32(b3.I1); w.I32(b3.I2); w.U8(b3.F); w.WriteExProp(b3.E1); w.WriteExProp(b3.E2);
                break;
            case 4:
                var b4 = ((byte[] C20, byte[] F12, byte B1, byte B2, ushort Ang, ExProp[] Exs, byte B3, uint U4))br;
                w.Raw(b4.C20); w.Raw(b4.F12); w.U8(b4.B1); w.U8(b4.B2); w.U16(b4.Ang);
                foreach (var ex in b4.Exs) w.WriteExProp(ex);
                w.U8(b4.B3); w.U32(b4.U4);
                break;
            case 5:
                var b5 = ((uint C1, uint C2, byte[] F16, ExProp E1, ExProp E2))br;
                w.U32(b5.C1); w.U32(b5.C2); w.Raw(b5.F16); w.WriteExProp(b5.E1); w.WriteExProp(b5.E2);
                break;
        }
    }

    public static CUnitNode ParseUnitTree(ArchiveReader r, ushort ver, int flags, List<CUnitNode> flatList)
    {
        uint rawTid = r.U32();
        uint tid = LegacyToNew.TryGetValue(rawTid, out uint mapped) ? mapped : rawTid;
        var node = new CUnitNode
        {
            DfsIndex = flatList.Count,
            TypeId = tid
        };
        flatList.Add(node);
        if (tid == 0x2730) // CUnitNop
            return node;

        ushort c1Cnt = r.U16();
        for (int i = 0; i < c1Cnt; i++) node.C1.Add(ParseUnitTree(r, ver, flags, flatList));
        ushort c2Cnt = r.U16();
        for (int i = 0; i < c2Cnt; i++) node.C2.Add(ParseUnitTree(r, ver, flags, flatList));

        int propCnt = r.I32();
        for (int i = 0; i < propCnt; i++)
        {
            string pName = r.CStringW();
            int pType = r.I32();
            ExProp pEx = r.ReadExProp();
            int mCnt = r.I32();
            var mems = new List<(byte, int, int)>(mCnt);
            for (int m = 0; m < mCnt; m++) mems.Add((r.U8(), r.I32(), r.I32()));
            node.Props.Add(new HavedProp(pName, pType, pEx, mems));
        }

        node.VisibleFlag = r.U8();
        node.StatusFlags = r.I32();
        node.TemplateId = r.I32();
        node.LockFlag = r.U8();
        node.Width = r.I32();
        node.Height = r.I32();
        node.Left = r.I32();
        node.Top = r.I32();
        node.RightPad = r.I32();
        node.BottomPad = r.I32();
        node.UnitName = r.CStringW();
        node.F88 = r.U8();
        node.ScaleDoubles32 = r.Raw(32);
        node.PosLinks = new[] { r.ReadExProp(), r.ReadExProp(), r.ReadExProp(), r.ReadExProp() };
        if ((flags & 4) != 0)
        {
            int eCnt = r.I32();
            for (int i = 0; i < eCnt; i++)
                node.EmbeddedUnits.Add(ParseHstyUnitFromReader(r, ver, flags));
        }
        node.F108 = r.U8();
        if (ver >= 0x68)
        {
            node.LayerId = r.I32();
            node.VisibleLink = r.ReadExProp();
        }

        // Subclass payload
        switch (tid)
        {
            case 0x274a: // CUnitGroup
                node.SubData = null;
                break;

            case 0x274e: // CUnitText
            case 0x276a: // CUnitTextDDW
            {
                var tp = new TextPayload
                {
                    FmtB4 = r.Raw(4),
                    Text = r.CStringW(),
                    AlignB2 = r.Raw(2),
                    BgColor = r.U32(),
                    FgColor = r.U32(),
                    LogFont92 = r.Raw(92),
                    NumB3 = r.Raw(3),
                    Ex9 = Enumerable.Range(0, 9).Select(_ => r.ReadExProp()).ToArray(),
                    StyleBox68 = r.Raw(68),
                    Ex10 = r.ReadExProp(),
                    PadB2 = r.Raw(2),
                    Refs = (flags & 1) == 0 ? (r.ReadRefHandle(), r.ReadRefHandle()) : null,
                    MultiLangCount = r.I32()
                };
                if (tp.MultiLangCount > 0)
                {
                    int curLan = r.I32();
                    var items = new List<(string, byte[], RefHandle?)>(tp.MultiLangCount);
                    for (int i = 0; i < tp.MultiLangCount; i++)
                    {
                        string ms = r.CStringW();
                        byte[] mlf = r.Raw(92);
                        RefHandle? mr = (flags & 1) == 0 ? r.ReadRefHandle() : null;
                        items.Add((ms, mlf, mr));
                    }
                    tp.MultiLang = (curLan, items);
                }
                if (ver >= 0x68)
                {
                    int he = r.I32();
                    tp.Ext68 = (he, he != 0 ? ReadExtra4181C0(r) : null);
                }
                if (ver >= 0x6A)
                    tp.Ext6A = r.I32();
                node.SubData = tp;
                break;
            }

            case 0x2755: // CUnitKey
            {
                var kp = new KeyPayload
                {
                    B2 = r.Raw(2),
                    Ex1 = r.ReadExProp(),
                    PhysKey = r.U8(),
                    Ex2 = r.ReadExProp(),
                    Old64 = (ver >= 0x64 && ver < 0x68) ? (r.I32(), r.ReadExProp()) : null,
                    V73 = ver >= 0x73 ? (r.U8(), r.ReadExProp(), r.I32(), r.ReadExProp()) : ((byte)1, ExProp.Fixed, 0, ExProp.Fixed)
                };
                node.SubData = kp;
                break;
            }

            case 0x2710:
            case 0x2737:
            case 0x274b:
            case 0x2738:
            case 0x274d:
            case 0x2718:
            case 0x274c:
            {
                uint lclr = r.U32();
                int lw = r.I32();
                byte lsty = r.U8();
                byte btype = r.U8();
                object br = ReadBrush(r, btype);
                byte fillEn = r.U8();
                ExProp[] ex4 = new[] { r.ReadExProp(), r.ReadExProp(), r.ReadExProp(), r.ReadExProp() };
                RefHandle? cref = (flags & 1) == 0 ? r.ReadRefHandle() : RefHandle.Null;
                object? pext = tid switch
                {
                    0x2738 => r.I32(),
                    0x274d => ReadFoldExt(r),
                    0x2718 => ReadFoldExExt(r),
                    0x274c => (r.Raw(85), Enumerable.Range(0, 7).Select(_ => r.ReadExProp()).ToArray()),
                    _ => null
                };
                node.SubData = new PaintPayload
                {
                    LineColor = lclr, LineWidth = lw, LineStyle = lsty, BrushType = btype,
                    BrushData = br, FillEnable = fillEn, Ex4 = ex4, CacheRef = cref, ExtData = pext
                };
                break;
            }

            case 0x2759: // CUnitActVarRead
            case 0x275a: // CUnitActVarWrite
            {
                byte ut = r.U8();
                int pid = r.I32();
                byte rtype = r.U8();
                byte smode = r.U8();
                int addr = r.I32();
                int? saddr = smode == 2 ? r.I32() : null;
                ExProp alink = r.ReadExProp();
                ExProp? slink = smode == 2 ? r.ReadExProp() : null;
                byte vtype = r.U8();
                byte sta = r.U8();
                ExProp stLink = r.ReadExProp();
                int vlen = r.I32();
                byte indSta = r.U8();
                var vp = new VarRwPayload
                {
                    UnitType = ut, ComIdx = pid, RegType = rtype, SubMode = smode, Addr = addr,
                    SubAddr = saddr, AddrLink = alink, SubLink = slink, ValType = vtype,
                    StationNo = sta, StationLink = stLink, RegCount = vlen, IndirectStation = indSta
                };
                if (tid == 0x275a)
                {
                    vp.WriteConst = r.CStringW();
                    vp.WriteLink = r.ReadExProp();
                }
                node.SubData = vp;
                break;
            }

            case 0x2750: // CUnitAlterSwitch
            case 0x275b: // CUnitAlterIf
                node.SubData = (r.Raw(2), r.ReadExProp());
                break;

            case 0x2751:
            case 0x2752:
            case 0x2754: // CUnitActJump
            case 0x271d:
            case 0x2732: // CUnitActNot
            case 0x2733: // CUnitActOpenpassword
            case 0x2734: // CUnitActPassword
            case 0x2731:
            case 0x272f:
                node.SubData = (r.I32(), r.ReadExProp());
                break;

            case 0x2739: // CUnitActCall
                node.SubData = (r.I32(), r.ReadExProp(), r.U8(), r.ReadExProp());
                break;

            case 0x2753: // CUnitActInputdata
            case 0x2769:
            {
                var act = (r.I32(), r.ReadExProp());
                byte[] b9 = r.Raw(9);
                ExProp[] ex6 = Enumerable.Range(0, 6).Select(_ => r.ReadExProp()).ToArray();
                (int, (int, List<(uint, ExProp)>)? )? ext68 = (0, null);
                if (ver >= 0x68)
                {
                    int he = r.I32();
                    ext68 = (he, he != 0 ? ReadExtra4181C0(r) : null);
                }
                var ext6e = ver >= 0x6E ? (r.U8(), r.ReadExProp()) : ((byte)0, ExProp.Fixed);
                node.SubData = new InputDataPayload { Act = act, CfgB9 = b9, Ex6 = ex6, Ext68 = ext68, Ext6E = ext6e };
                break;
            }

            case 0x2724: // CUnitActRange
                node.SubData = new RangePayload
                {
                    Act0 = r.I32(), ValLink = r.ReadExProp(), FlagsB2 = r.Raw(2),
                    MaxVal = r.I32(), MaxLink = r.ReadExProp(), MinFlag = r.U8(),
                    MinVal = r.I32(), MinLink = r.ReadExProp()
                };
                break;

            case 0x273d: // CUnitActOpteCompare
                node.SubData = (r.I32(), r.ReadExProp(), r.U8(), r.I32(), r.ReadExProp(), r.U8());
                break;

            case 0x273c: // CUnitActOpteLogic
                node.SubData = (r.I32(), r.ReadExProp(), r.U8(), r.I32(), r.ReadExProp());
                break;

            case 0x273b: // CUnitActOpteGeneral
            {
                var opte = (r.I32(), r.ReadExProp(), r.U8(), r.I32(), r.ReadExProp());
                byte[] b2 = r.Raw(2);
                var gext = ver >= 0x68
                    ? (r.I32(), r.U32(), r.ReadExProp(), r.I32(), r.U32(), r.ReadExProp())
                    : (0, 0u, ExProp.Fixed, 0, 100u, ExProp.Fixed);
                node.SubData = (opte, b2, gext);
                break;
            }

            case 0x272e: // CUnitFrame
                node.SubData = (r.U32(), r.U8(), r.U32(), new[] { r.ReadExProp(), r.ReadExProp(), r.ReadExProp() });
                break;

            case 0x2749: // CUnitWindow
                node.SubData = (r.U8(), r.I32(), r.I32(), r.ReadExProp(), r.ReadExProp(), r.I32(), r.ReadExProp());
                break;

            case 0x2748: // CUnitActWindow
                node.SubData = (r.I32(), r.ReadExProp(), r.Raw(2), r.ReadExProp());
                break;

            case 0x274f: // CUnitMap
            {
                byte[] b2 = r.Raw(2);
                ExProp ex1 = r.ReadExProp();
                int f170 = r.I32();
                object picPart;
                if ((flags & 1) == 0)
                {
                    if (ver >= 0x76)
                    {
                        int rcnt = r.I32();
                        var rlist = Enumerable.Range(0, rcnt).Select(_ => r.ReadRefHandle()).ToList();
                        picPart = ("txp_v76", rlist, r.ReadRefHandle());
                    }
                    else
                    {
                        var r0 = r.ReadRefHandle();
                        var r1 = r.ReadRefHandle();
                        picPart = ("txp_v76", new List<RefHandle> { r0 }, r1);
                    }
                }
                else
                {
                    int ptype = r.I32();
                    if (ptype == 8)
                    {
                        int mw = r.I32(), mh = r.I32(), emp = r.I32();
                        byte[] pix = emp == 0 ? r.Raw(Bgr24Size(mw, mh)) : Array.Empty<byte>();
                        picPart = ("inl_8_old", ptype, (mw, mh, emp, pix));
                    }
                    else if (ptype is 0xb or 0xe)
                        picPart = ("inl_ref", ptype, r.ReadRefHandle(), r.ReadRefHandle());
                    else
                        picPart = ("inl_none", ptype);
                }
                byte hasMask = r.U8();
                (int W, int H, byte[] Data)? mask = null;
                if (hasMask != 0)
                {
                    int mw = r.I32(), mh = r.I32();
                    mask = (mw, mh, r.Raw(Mask1Size(mw, mh)));
                }
                int f174 = ver >= 0x6D ? r.I32() : 1;
                node.SubData = (b2, ex1, f170, picPart, hasMask, mask, f174);
                break;
            }

            case 0x2745:
            case 0x2725:
            case 0x273e:
            case 0x2744:
                node.SubData = (r.I32(), r.ReadExProp(), r.U8());
                break;

            case 0x2743: // CUnitActPulse
                node.SubData = (r.I32(), r.ReadExProp(), r.Raw(2), r.ReadExProp(), r.ReadExProp(), r.U8());
                break;

            case 0x2746: // CUnitActDataAssign
                node.SubData = (r.I32(), r.ReadExProp(), r.U8(), r.U8(), r.CStringW(), r.ReadExProp(), r.CStringW(), r.U8());
                break;

            case 0x2713: // CUnitActInputchar
                node.SubData = (r.U8(), r.ReadExProp());
                break;

            case 0x271b: // CUnitActSpell
                node.SubData = (r.I32(), r.ReadExProp(), r.I32());
                break;

            case 0x2741: // CUnitBlock
                node.SubData = (r.Raw(2), r.I32(), r.I32(), r.U32(), Enumerable.Range(0, 5).Select(_ => r.ReadExProp()).ToArray());
                break;

            case 0x275d: // CUnitActEnumerate
                node.SubData = (r.I32(), r.ReadExProp(), r.CStringW(), r.ReadExProp(), r.CStringW(), r.Raw(36));
                break;

            case 0x2760: // CUnitActDownFile
            case 0x275f: // CUnitActDelFile
                node.SubData = (r.I32(), r.ReadExProp(), r.CStringW(), r.ReadExProp(), r.CStringW(), r.ReadExProp(), r.Raw(tid == 0x275f ? 12 : 8));
                break;

            case 0x275e: // CUnitActCopyFile
                node.SubData = (
                    (r.I32(), r.ReadExProp(), r.CStringW(), r.ReadExProp(), r.CStringW(), r.ReadExProp(), r.Raw(8)),
                    (r.CStringW(), r.ReadExProp(), r.I32())
                );
                break;

            case 0x273f: // CUnitActConvert
            case 0x2740: // CUnitActConvertEx
                node.SubData = (
                    (r.I32(), r.ReadExProp()),
                    (r.U8(), r.U32(), r.ReadExProp(), r.U32(), r.ReadExProp(), r.U8(), r.U32(), r.ReadExProp(), r.U32(), r.ReadExProp()),
                    tid == 0x2740 ? (r.I32(), r.ReadExProp()) : ((int, ExProp)?)null
                );
                break;

            default:
                // Capture remaining bytes only if single unknown leaf; in practice all system & user widgets are covered above
                throw new NotSupportedException($"Unsupported TouchWin CUnit type 0x{tid:X4} ({node.ClassName}) at stream pos 0x{r.Pos:X}");
        }

        return node;
    }

    private static (byte, uint, int, byte[]) ReadFoldExt(ArchiveReader r)
    {
        byte fb = r.U8(); uint fu = r.U32(); int fn = r.I32();
        return (fb, fu, fn, r.Raw(8 * fn));
    }

    private static (byte, uint, int, byte[], int, uint, byte, ExProp, ExProp) ReadFoldExExt(ArchiveReader r)
    {
        byte fb = r.U8(); uint fu = r.U32(); int fn = r.I32(); byte[] pts = r.Raw(8 * fn);
        return (fb, fu, fn, pts, r.I32(), r.U32(), r.U8(), r.ReadExProp(), r.ReadExProp());
    }

    public static void WriteUnitTree(ArchiveWriter w, CUnitNode node, ushort ver = 0x78, int flags = TxpUnitFlags)
    {
        w.U32(node.TypeId);
        if (node.TypeId == 0x2730)
            return;

        w.U16((ushort)node.C1.Count);
        foreach (var ch in node.C1) WriteUnitTree(w, ch, ver, flags);
        w.U16((ushort)node.C2.Count);
        foreach (var ch in node.C2) WriteUnitTree(w, ch, ver, flags);

        w.I32(node.Props.Count);
        foreach (var p in node.Props)
        {
            w.CStringW(p.Name);
            w.I32(p.DataType);
            w.WriteExProp(p.Ex);
            w.I32(p.Members.Count);
            foreach (var (ms, mu, mp) in p.Members)
            {
                w.U8(ms); w.I32(mu); w.I32(mp);
            }
        }

        w.U8(node.VisibleFlag);
        w.I32(node.StatusFlags);
        w.I32(node.TemplateId);
        w.U8(node.LockFlag);
        w.I32(node.Width);
        w.I32(node.Height);
        w.I32(node.Left);
        w.I32(node.Top);
        w.I32(node.RightPad);
        w.I32(node.BottomPad);
        w.CStringW(node.UnitName);
        w.U8(node.F88);
        w.Raw(node.ScaleDoubles32);
        foreach (var ex in node.PosLinks) w.WriteExProp(ex);
        if ((flags & 4) != 0)
        {
            w.I32(node.EmbeddedUnits.Count);
            foreach (var eu in node.EmbeddedUnits) WriteHstyUnitToWriter(w, eu, ver, flags);
        }
        w.U8(node.F108);
        if (ver >= 0x68)
        {
            w.I32(node.LayerId);
            w.WriteExProp(node.VisibleLink);
        }

        switch (node.TypeId)
        {
            case 0x274a:
                break;

            case 0x274e:
            case 0x276a:
            {
                var tp = (TextPayload)node.SubData!;
                w.Raw(tp.FmtB4);
                w.CStringW(tp.Text);
                w.Raw(tp.AlignB2);
                w.U32(tp.BgColor);
                w.U32(tp.FgColor);
                w.Raw(tp.LogFont92);
                w.Raw(tp.NumB3);
                foreach (var ex in tp.Ex9) w.WriteExProp(ex);
                w.Raw(tp.StyleBox68);
                w.WriteExProp(tp.Ex10);
                w.Raw(tp.PadB2);
                if ((flags & 1) == 0)
                {
                    var refs = tp.Refs ?? (RefHandle.Null, RefHandle.Null);
                    w.WriteRefHandle(refs.R0);
                    w.WriteRefHandle(refs.R1);
                }
                w.I32(tp.MultiLangCount);
                if (tp.MultiLangCount > 0 && tp.MultiLang.HasValue)
                {
                    w.I32(tp.MultiLang.Value.CurLan);
                    foreach (var (ms, mlf, mr) in tp.MultiLang.Value.Items)
                    {
                        w.CStringW(ms);
                        w.Raw(mlf);
                        if ((flags & 1) == 0) w.WriteRefHandle(mr ?? RefHandle.Null);
                    }
                }
                if (ver >= 0x68)
                {
                    var e68 = tp.Ext68 ?? (0, null);
                    w.I32(e68.HasExt);
                    if (e68.HasExt != 0 && e68.Ext.HasValue)
                        WriteExtra4181C0(w, e68.Ext.Value);
                }
                if (ver >= 0x6A)
                    w.I32(tp.Ext6A ?? 0);
                break;
            }

            case 0x2755:
            {
                var kp = (KeyPayload)node.SubData!;
                w.Raw(kp.B2);
                w.WriteExProp(kp.Ex1);
                w.U8(kp.PhysKey);
                w.WriteExProp(kp.Ex2);
                if (ver >= 0x64 && ver < 0x68 && kp.Old64.HasValue)
                {
                    w.I32(kp.Old64.Value.I0);
                    w.WriteExProp(kp.Old64.Value.Ex);
                }
                if (ver >= 0x73)
                {
                    var v73 = kp.V73 ?? (1, ExProp.Fixed, 0, ExProp.Fixed);
                    w.U8(v73.B0);
                    w.WriteExProp(v73.Ex1);
                    w.I32(v73.Delay);
                    w.WriteExProp(v73.Ex2);
                }
                break;
            }

            case 0x2710:
            case 0x2737:
            case 0x274b:
            case 0x2738:
            case 0x274d:
            case 0x2718:
            case 0x274c:
            {
                var pp = (PaintPayload)node.SubData!;
                w.U32(pp.LineColor);
                w.I32(pp.LineWidth);
                w.U8(pp.LineStyle);
                w.U8(pp.BrushType);
                WriteBrush(w, pp.BrushType, pp.BrushData);
                w.U8(pp.FillEnable);
                foreach (var ex in pp.Ex4) w.WriteExProp(ex);
                if ((flags & 1) == 0) w.WriteRefHandle(pp.CacheRef ?? RefHandle.Null);
                if (node.TypeId == 0x2738)
                    w.I32(Convert.ToInt32(pp.ExtData ?? 6));
                else if (node.TypeId == 0x274d)
                {
                    var fe = ((byte B, uint U, int N, byte[] Pts))pp.ExtData!;
                    w.U8(fe.B); w.U32(fe.U); w.I32(fe.N); w.Raw(fe.Pts);
                }
                else if (node.TypeId == 0x2718)
                {
                    var fex = ((byte B, uint U, int N, byte[] Pts, int I, uint U2, byte B2, ExProp E1, ExProp E2))pp.ExtData!;
                    w.U8(fex.B); w.U32(fex.U); w.I32(fex.N); w.Raw(fex.Pts);
                    w.I32(fex.I); w.U32(fex.U2); w.U8(fex.B2); w.WriteExProp(fex.E1); w.WriteExProp(fex.E2);
                }
                else if (node.TypeId == 0x274c)
                {
                    var ae = ((byte[] Ab, ExProp[] Exs))pp.ExtData!;
                    w.Raw(ae.Ab);
                    foreach (var ex in ae.Exs) w.WriteExProp(ex);
                }
                break;
            }

            case 0x2759:
            case 0x275a:
            {
                var vp = (VarRwPayload)node.SubData!;
                w.U8(vp.UnitType);
                w.I32(vp.ComIdx);
                w.U8(vp.RegType);
                w.U8(vp.SubMode);
                w.I32(vp.Addr);
                if (vp.SubMode == 2) w.I32(vp.SubAddr ?? 0);
                w.WriteExProp(vp.AddrLink);
                if (vp.SubMode == 2) w.WriteExProp(vp.SubLink ?? ExProp.Fixed);
                w.U8(vp.ValType);
                w.U8(vp.StationNo);
                w.WriteExProp(vp.StationLink);
                w.I32(vp.RegCount);
                w.U8(vp.IndirectStation);
                if (node.TypeId == 0x275a)
                {
                    w.CStringW(vp.WriteConst);
                    w.WriteExProp(vp.WriteLink);
                }
                break;
            }

            case 0x2750:
            case 0x275b:
            {
                var aif = ((byte[] B2, ExProp Ex))node.SubData!;
                w.Raw(aif.B2);
                w.WriteExProp(aif.Ex);
                break;
            }

            case 0x2751:
            case 0x2752:
            case 0x2754:
            case 0x271d:
            case 0x2732:
            case 0x2733:
            case 0x2734:
            case 0x2731:
            case 0x272f:
            {
                var act = ((int P0, ExProp Ex))node.SubData!;
                w.I32(act.P0);
                w.WriteExProp(act.Ex);
                break;
            }

            case 0x2739:
            {
                var call = ((int WinNo, ExProp Ex1, byte Mode, ExProp Ex2))node.SubData!;
                w.I32(call.WinNo); w.WriteExProp(call.Ex1); w.U8(call.Mode); w.WriteExProp(call.Ex2);
                break;
            }

            case 0x2753:
            case 0x2769:
            {
                var idp = (InputDataPayload)node.SubData!;
                w.I32(idp.Act.Act0); w.WriteExProp(idp.Act.ActEx);
                w.Raw(idp.CfgB9);
                foreach (var ex in idp.Ex6) w.WriteExProp(ex);
                if (ver >= 0x68)
                {
                    var e68 = idp.Ext68 ?? (0, null);
                    w.I32(e68.HasExt);
                    if (e68.HasExt != 0 && e68.Ext.HasValue)
                        WriteExtra4181C0(w, e68.Ext.Value);
                }
                if (ver >= 0x6E)
                {
                    var e6e = idp.Ext6E ?? (0, ExProp.Fixed);
                    w.U8(e6e.Mask); w.WriteExProp(e6e.Ex);
                }
                break;
            }

            case 0x2724:
            {
                var rp = (RangePayload)node.SubData!;
                w.I32(rp.Act0); w.WriteExProp(rp.ValLink); w.Raw(rp.FlagsB2);
                w.I32(rp.MaxVal); w.WriteExProp(rp.MaxLink); w.U8(rp.MinFlag);
                w.I32(rp.MinVal); w.WriteExProp(rp.MinLink);
                break;
            }

            case 0x273d:
            {
                var cmp = ((int A0, ExProp L, byte Op, int RVal, ExProp REx, byte Flg))node.SubData!;
                w.I32(cmp.A0); w.WriteExProp(cmp.L); w.U8(cmp.Op); w.I32(cmp.RVal); w.WriteExProp(cmp.REx); w.U8(cmp.Flg);
                break;
            }

            case 0x273c:
            {
                var lg = ((int A0, ExProp L, byte Op, int RVal, ExProp REx))node.SubData!;
                w.I32(lg.A0); w.WriteExProp(lg.L); w.U8(lg.Op); w.I32(lg.RVal); w.WriteExProp(lg.REx);
                break;
            }

            case 0x273b:
            {
                var gen = (((int A0, ExProp L, byte Op, int RVal, ExProp REx) Opte, byte[] B2, (int I0, uint U1, ExProp E1, int I2, uint U2, ExProp E2) Gext))node.SubData!;
                w.I32(gen.Opte.A0); w.WriteExProp(gen.Opte.L); w.U8(gen.Opte.Op); w.I32(gen.Opte.RVal); w.WriteExProp(gen.Opte.REx);
                w.Raw(gen.B2);
                if (ver >= 0x68)
                {
                    w.I32(gen.Gext.I0); w.U32(gen.Gext.U1); w.WriteExProp(gen.Gext.E1);
                    w.I32(gen.Gext.I2); w.U32(gen.Gext.U2); w.WriteExProp(gen.Gext.E2);
                }
                break;
            }

            case 0x272e:
            {
                var fr = ((uint U0, byte B1, uint U2, ExProp[] Ex3))node.SubData!;
                w.U32(fr.U0); w.U8(fr.B1); w.U32(fr.U2);
                foreach (var ex in fr.Ex3) w.WriteExProp(ex);
                break;
            }

            case 0x2749:
            {
                var win = ((byte B0, int I1, int I2, ExProp E1, ExProp E2, int WinNo, ExProp E3))node.SubData!;
                w.U8(win.B0); w.I32(win.I1); w.I32(win.I2); w.WriteExProp(win.E1); w.WriteExProp(win.E2); w.I32(win.WinNo); w.WriteExProp(win.E3);
                break;
            }

            case 0x2748:
            {
                var aw = ((int WinNo, ExProp E1, byte[] B2, ExProp E2))node.SubData!;
                w.I32(aw.WinNo); w.WriteExProp(aw.E1); w.Raw(aw.B2); w.WriteExProp(aw.E2);
                break;
            }

            case 0x274f:
            {
                var mp = ((byte[] B2, ExProp Ex1, int F170, object PicPart, byte HasMask, (int W, int H, byte[] Data)? Mask, int F174))node.SubData!;
                w.Raw(mp.B2); w.WriteExProp(mp.Ex1); w.I32(mp.F170);
                if (mp.PicPart is ValueTuple<string, List<RefHandle>, RefHandle> v76)
                {
                    if (ver >= 0x76)
                    {
                        w.I32(v76.Item2.Count);
                        foreach (var rh in v76.Item2) w.WriteRefHandle(rh);
                        w.WriteRefHandle(v76.Item3);
                    }
                    else
                    {
                        w.WriteRefHandle(v76.Item2[0]);
                        w.WriteRefHandle(v76.Item3);
                    }
                }
                w.U8(mp.HasMask);
                if (mp.HasMask != 0 && mp.Mask.HasValue)
                {
                    w.I32(mp.Mask.Value.W); w.I32(mp.Mask.Value.H); w.Raw(mp.Mask.Value.Data);
                }
                if (ver >= 0x6D) w.I32(mp.F174);
                break;
            }

            case 0x2745:
            case 0x2725:
            case 0x273e:
            case 0x2744:
            {
                var a8 = ((int A0, ExProp Ex, byte B))node.SubData!;
                w.I32(a8.A0); w.WriteExProp(a8.Ex); w.U8(a8.B);
                break;
            }

            case 0x2743:
            {
                var pls = ((int A0, ExProp E0, byte[] B2, ExProp E1, ExProp E2, byte B3))node.SubData!;
                w.I32(pls.A0); w.WriteExProp(pls.E0); w.Raw(pls.B2); w.WriteExProp(pls.E1); w.WriteExProp(pls.E2); w.U8(pls.B3);
                break;
            }

            case 0x2746:
            {
                var da = ((int A0, ExProp E0, byte B1, byte B2, string S1, ExProp E1, string S2, byte B3))node.SubData!;
                w.I32(da.A0); w.WriteExProp(da.E0); w.U8(da.B1); w.U8(da.B2); w.CStringW(da.S1); w.WriteExProp(da.E1); w.CStringW(da.S2); w.U8(da.B3);
                break;
            }

            case 0x2713:
            {
                var ic = ((byte B0, ExProp Ex))node.SubData!;
                w.U8(ic.B0); w.WriteExProp(ic.Ex);
                break;
            }

            case 0x271b:
            {
                var sp = ((int A0, ExProp Ex, int I1))node.SubData!;
                w.I32(sp.A0); w.WriteExProp(sp.Ex); w.I32(sp.I1);
                break;
            }

            case 0x2741:
            {
                var blk = ((byte[] B2, int I1, int I2, uint U3, ExProp[] Ex5))node.SubData!;
                w.Raw(blk.B2); w.I32(blk.I1); w.I32(blk.I2); w.U32(blk.U3);
                foreach (var ex in blk.Ex5) w.WriteExProp(ex);
                break;
            }

            case 0x275d:
            {
                var en = ((int A0, ExProp E0, string S1, ExProp E1, string S2, byte[] Tail36))node.SubData!;
                w.I32(en.A0); w.WriteExProp(en.E0); w.CStringW(en.S1); w.WriteExProp(en.E1); w.CStringW(en.S2); w.Raw(en.Tail36);
                break;
            }

            case 0x2760:
            case 0x275f:
            {
                var df = ((int A0, ExProp E0, string S1, ExProp E1, string S2, ExProp E2, byte[] Tail))node.SubData!;
                w.I32(df.A0); w.WriteExProp(df.E0); w.CStringW(df.S1); w.WriteExProp(df.E1); w.CStringW(df.S2); w.WriteExProp(df.E2); w.Raw(df.Tail);
                break;
            }

            case 0x275e:
            {
                var cf = (((int A0, ExProp E0, string S1, ExProp E1, string S2, ExProp E2, byte[] Tail8) Base, (string S3, ExProp E3, int I4) Ext))node.SubData!;
                w.I32(cf.Base.A0); w.WriteExProp(cf.Base.E0); w.CStringW(cf.Base.S1); w.WriteExProp(cf.Base.E1);
                w.CStringW(cf.Base.S2); w.WriteExProp(cf.Base.E2); w.Raw(cf.Base.Tail8);
                w.CStringW(cf.Ext.S3); w.WriteExProp(cf.Ext.E3); w.I32(cf.Ext.I4);
                break;
            }

            case 0x273f:
            case 0x2740:
            {
                var cv = (((int A0, ExProp E0) Act, (byte B0, uint U1, ExProp E1, uint U2, ExProp E2, byte B3, uint U4, ExProp E4, uint U5, ExProp E5) Body, (int I0, ExProp E0)? Ext))node.SubData!;
                w.I32(cv.Act.A0); w.WriteExProp(cv.Act.E0);
                w.U8(cv.Body.B0); w.U32(cv.Body.U1); w.WriteExProp(cv.Body.E1); w.U32(cv.Body.U2); w.WriteExProp(cv.Body.E2);
                w.U8(cv.Body.B3); w.U32(cv.Body.U4); w.WriteExProp(cv.Body.E4); w.U32(cv.Body.U5); w.WriteExProp(cv.Body.E5);
                if (node.TypeId == 0x2740 && cv.Ext.HasValue)
                {
                    w.I32(cv.Ext.Value.I0); w.WriteExProp(cv.Ext.Value.E0);
                }
                break;
            }
        }
    }
}
