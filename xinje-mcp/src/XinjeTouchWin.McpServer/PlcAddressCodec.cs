using System.Text.RegularExpressions;

namespace XinjeTouchWin.McpServer;

public enum PlcDataKind
{
    Bit,
    Int16,
    UInt16,
    Int32,
    UInt32,
    Float32,
    String
}

public sealed record EncodedVarAddress(
    byte UnitType,       // 0=Bit, 1=Scalar Word/DWord, 2=Multi-Word String/Block
    int ComIndex,        // -1=Internal HMI (PSB/PSW/PFW/PCW), 1=PLC Serial COM, 4=Ethernet ModbusTCP
    byte RegType,        // TypeNo in xinje_xd / internal HMI
    byte AddrDescCount,  // 1=single addr, 2=word.bit
    int Addr,            // 0-based register index (octal converted to linear int for X/Y!)
    int? SubAddr,
    byte ValType,        // 1=Bit, 4=16-bit, 8=32-bit, 16=Multi-Word String
    byte StationNo,      // 0 for internal HMI, 1..255 for PLC
    int RegCount,        // 1 (or 0 for bit) for scalar, N words for String
    string CanonicalText
);

/// <summary>
/// Byte-exact encoder & decoder for Xinje TouchWin HMI internal registers (PSB/PSW/PFW/PCW)
/// and Xinje XD/XL/XG/XDH PLC registers (xinje_xd RS232/RS485 & xinje_xd_modbustcp Ethernet).
/// </summary>
public static class PlcAddressCodec
{
    private static readonly Dictionary<string, (bool IsInternal, bool IsBit, bool IsOctal, byte TypeNo)> SymbolMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            // Internal HMI Registers (com_idx = -1, station_no = 0)
            ["PSB"] = (true, true, false, 0),
            ["PSW"] = (true, false, false, 1),
            ["PFW"] = (true, false, false, 2),
            ["PCW"] = (true, false, false, 6),

            // Xinje XD/XDH Word Registers (xinje_xd & xinje_xd_modbustcp share identical TypeNo!)
            ["D"] = (false, false, false, 0),
            ["ID"] = (false, false, false, 1),
            ["QD"] = (false, false, false, 4),
            ["SD"] = (false, false, false, 7),
            ["TD"] = (false, false, false, 8),
            ["CD"] = (false, false, false, 9),
            ["ETD"] = (false, false, false, 10),
            ["HD"] = (false, false, false, 11),
            ["HSD"] = (false, false, false, 12),
            ["HTD"] = (false, false, false, 13),
            ["HCD"] = (false, false, false, 14),
            ["HSCD"] = (false, false, false, 15),
            ["FD"] = (false, false, false, 16),
            ["SFD"] = (false, false, false, 17),

            // Xinje XD/XDH Bit/Coil Registers
            ["M"] = (false, true, false, 19),
            ["X"] = (false, true, true, 20),  // Octal in UI -> linear integer in binary!
            ["Y"] = (false, true, true, 23),  // Octal in UI -> linear integer in binary!
            ["S"] = (false, true, false, 26),
            ["SM"] = (false, true, false, 27),
            ["T"] = (false, true, false, 28),
            ["C"] = (false, true, false, 29),
            ["ET"] = (false, true, false, 30),
            ["SE"] = (false, true, false, 31),
            ["HM"] = (false, true, false, 32),
            ["HS"] = (false, true, false, 33),
            ["HT"] = (false, true, false, 34),
            ["HC"] = (false, true, false, 35),
            ["HSC"] = (false, true, false, 36),
        };

    public static PlcDataKind ParseDataKind(string? raw, bool defaultBit = false)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return defaultBit ? PlcDataKind.Bit : PlcDataKind.Int16;

        return raw.Trim().ToUpperInvariant() switch
        {
            "BIT" or "BOOL" or "COIL" => PlcDataKind.Bit,
            "INT" or "INT16" or "WORD" or "SHORT" => PlcDataKind.Int16,
            "UINT" or "UINT16" or "UWORD" or "USHORT" => PlcDataKind.UInt16,
            "DINT" or "INT32" or "DWORD" or "LONG" => PlcDataKind.Int32,
            "UDINT" or "UINT32" or "UDWORD" => PlcDataKind.UInt32,
            "FLOAT" or "REAL" or "FLOAT32" => PlcDataKind.Float32,
            "STRING" or "STR" or "GBK" or "ASCII" or "TEXT" => PlcDataKind.String,
            _ => defaultBit ? PlcDataKind.Bit : PlcDataKind.Int16
        };
    }

    public static EncodedVarAddress Encode(
        string addressText,
        PlcDataKind dataKind,
        int defaultPlcComIdx = 1,
        byte defaultStationNo = 1,
        int stringWordCount = 10)
    {
        if (string.IsNullOrWhiteSpace(addressText))
            throw new ArgumentException("Register address cannot be empty.");

        string clean = addressText.Trim().ToUpperInvariant();
        int? explicitComOverride = null;
        if (clean.StartsWith("ETH:", StringComparison.OrdinalIgnoreCase))
        {
            explicitComOverride = 4;
            clean = clean[4..].Trim();
        }
        else if (clean.StartsWith("COM:", StringComparison.OrdinalIgnoreCase))
        {
            explicitComOverride = 1;
            clean = clean[4..].Trim();
        }

        var m = Regex.Match(clean, @"^([A-Z]+)(\d+)(?:\.(\d+))?$");
        if (!m.Success)
            throw new ArgumentException($"Invalid Xinje PLC/HMI register address '{addressText}' (examples: 'D80', 'HD200', 'M0', 'X10', 'PSB60', 'PSW10').");

        string prefix = m.Groups[1].Value;
        string digits = m.Groups[2].Value;
        string? bitPart = m.Groups[3].Success ? m.Groups[3].Value : null;

        if (!SymbolMap.TryGetValue(prefix, out var info))
            throw new ArgumentException($"Unsupported register prefix '{prefix}' in '{addressText}'.");

        int addr;
        if (info.IsOctal)
        {
            foreach (char ch in digits)
            {
                if (ch < '0' || ch > '7')
                    throw new ArgumentException($"Octal register '{addressText}' contains non-octal digit '{ch}'.");
            }
            addr = Convert.ToInt32(digits, 8);
        }
        else
        {
            addr = int.Parse(digits);
        }

        int comIdx = info.IsInternal ? -1 : (explicitComOverride ?? defaultPlcComIdx);
        byte station = info.IsInternal ? (byte)0 : defaultStationNo;

        if (bitPart != null)
        {
            int subBit = int.Parse(bitPart);
            return new EncodedVarAddress(
                UnitType: 0,
                ComIndex: comIdx,
                RegType: info.TypeNo,
                AddrDescCount: 2,
                Addr: addr,
                SubAddr: subBit,
                ValType: 1,
                StationNo: station,
                RegCount: 0,
                CanonicalText: $"{prefix}{digits}.{subBit}"
            );
        }

        if (info.IsBit || dataKind == PlcDataKind.Bit)
        {
            return new EncodedVarAddress(
                UnitType: 0,
                ComIndex: comIdx,
                RegType: info.TypeNo,
                AddrDescCount: 1,
                Addr: addr,
                SubAddr: null,
                ValType: 1,
                StationNo: station,
                RegCount: 0,
                CanonicalText: info.IsOctal ? $"{prefix}{Convert.ToString(addr, 8)}" : $"{prefix}{addr}"
            );
        }

        if (dataKind == PlcDataKind.String)
        {
            int words = Math.Clamp(stringWordCount, 1, 120);
            return new EncodedVarAddress(
                UnitType: 2,
                ComIndex: comIdx,
                RegType: info.TypeNo,
                AddrDescCount: 1,
                Addr: addr,
                SubAddr: null,
                ValType: 16,
                StationNo: station,
                RegCount: words,
                CanonicalText: $"{prefix}{addr}[{words}w]"
            );
        }

        byte valType = dataKind is PlcDataKind.Int32 or PlcDataKind.UInt32 or PlcDataKind.Float32
            ? (byte)8
            : (byte)4;

        return new EncodedVarAddress(
            UnitType: 1,
            ComIndex: comIdx,
            RegType: info.TypeNo,
            AddrDescCount: 1,
            Addr: addr,
            SubAddr: null,
            ValType: valType,
            StationNo: station,
            RegCount: 1,
            CanonicalText: $"{prefix}{addr}"
        );
    }

    public static string FormatDecoded(int comIdx, byte regType, int addr, int? subAddr, byte valType, int regCount)
    {
        bool isInternal = (comIdx == -1);
        string prefix = $"REG{regType}";
        bool isOctal = false;

        foreach (var kv in SymbolMap)
        {
            if (kv.Value.IsInternal == isInternal && kv.Value.TypeNo == regType)
            {
                prefix = kv.Key;
                isOctal = kv.Value.IsOctal;
                break;
            }
        }

        string numStr = isOctal ? Convert.ToString(addr, 8) : addr.ToString();
        string baseAddr = subAddr.HasValue ? $"{prefix}{numStr}.{subAddr.Value}" : $"{prefix}{numStr}";
        if (valType == 16 && regCount > 0)
            return $"{baseAddr} (STRING {regCount}w/{regCount * 2}B)";
        if (valType == 8)
            return $"{baseAddr} (32-bit)";
        return baseAddr;
    }
}
