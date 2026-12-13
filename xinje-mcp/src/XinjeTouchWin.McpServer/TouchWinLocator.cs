using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace XinjeTouchWin.McpServer;

public sealed record PanelModelInfo(
    string Series,
    string Model,
    int PanelModelCode,
    int Width,
    int Height,
    int ColorBits,
    bool SupportsTcp,
    string IniPath,
    string? BlankHorizontalTxp,
    string? BlankVerticalTxp
);

public static class TouchWinLocator
{
    static TouchWinLocator()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static Encoding GbkEncoding => Encoding.GetEncoding(936);

    public static string? ResolveTouchWinDir(string? explicitDir = null)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(explicitDir))
            candidates.Add(explicitDir);

        string? envDir = Environment.GetEnvironmentVariable("TOUCHWIN_DIR");
        if (!string.IsNullOrWhiteSpace(envDir))
            candidates.Add(envDir);

        string? envExe = Environment.GetEnvironmentVariable("TOUCHWIN_EXE");
        if (!string.IsNullOrWhiteSpace(envExe) && File.Exists(envExe))
            candidates.Add(Path.GetDirectoryName(envExe)!);

        if (OperatingSystem.IsWindows())
        {
            foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                foreach (string subKey in new[]
                {
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                    @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
                })
                {
                    try
                    {
                        using var uk = root.OpenSubKey(subKey);
                        if (uk == null) continue;
                        foreach (string name in uk.GetSubKeyNames())
                        {
                            using var sk = uk.OpenSubKey(name);
                            string disp = sk?.GetValue("DisplayName")?.ToString() ?? "";
                            if (disp.Contains("TouchWin", StringComparison.OrdinalIgnoreCase))
                            {
                                string loc = sk?.GetValue("InstallLocation")?.ToString() ?? "";
                                if (!string.IsNullOrWhiteSpace(loc))
                                    candidates.Add(loc);
                                string icon = sk?.GetValue("DisplayIcon")?.ToString()?.Trim('"') ?? "";
                                if (File.Exists(icon))
                                    candidates.Add(Path.GetDirectoryName(icon)!);
                            }
                        }
                    }
                    catch { }
                }
            }
        }

        foreach (string drive in new[] { "C", "D", "E", "F", "G" })
        {
            candidates.Add($@"{drive}:\Xinje\TouchWin");
            candidates.Add($@"{drive}:\TouchWin");
            candidates.Add($@"{drive}:\Program Files (x86)\Xinje\TouchWin");
            candidates.Add($@"{drive}:\Program Files\Xinje\TouchWin");
        }

        foreach (string c in candidates)
        {
            if (string.IsNullOrWhiteSpace(c)) continue;
            string full = Path.GetFullPath(c.Trim().Trim('"'));
            if (File.Exists(Path.Combine(full, "TWinEx.exe")))
                return full;
        }

        return null;
    }

    public static List<PanelModelInfo> LoadPanelCatalog(string touchWinDir)
    {
        var list = new List<PanelModelInfo>();
        string panelRoot = Path.Combine(touchWinDir, "Panel");
        string chinesePanelRoot = Path.Combine(touchWinDir, "Chinese", "Panel");
        if (!Directory.Exists(panelRoot))
            return list;

        foreach (string seriesDir in Directory.GetDirectories(panelRoot))
        {
            string seriesName = Path.GetFileName(seriesDir);
            if (string.Equals(seriesName, "PanelImage", StringComparison.OrdinalIgnoreCase))
                continue;

            foreach (string modelDir in Directory.GetDirectories(seriesDir))
            {
                string modelName = Path.GetFileName(modelDir);
                string? iniPath = Directory.GetFiles(modelDir, "*.ini")
                    .FirstOrDefault(f => string.Equals(Path.GetFileNameWithoutExtension(f), modelName, StringComparison.OrdinalIgnoreCase))
                    ?? Directory.GetFiles(modelDir, "*.ini").FirstOrDefault();
                if (iniPath == null) continue;

                var ini = ParseIni(iniPath);
                int code = GetIniInt(ini, "Panel", "PanelModelCode", -1);
                int width = GetIniInt(ini, "Generate", "width", 800);
                int height = GetIniInt(ini, "Generate", "height", 480);
                int colorBits = GetIniInt(ini, "Generate", "colorlength", 24);
                bool supTcp = GetIniInt(ini, "Generate", "Support_Tcp", 0) != 0;

                string? blankH = null;
                string? blankV = null;
                string chDir = Path.Combine(chinesePanelRoot, seriesName, modelName);
                if (Directory.Exists(chDir))
                {
                    foreach (string txp in Directory.GetFiles(chDir, "*.txp"))
                    {
                        string fn = Path.GetFileNameWithoutExtension(txp);
                        if (fn.EndsWith("_V", StringComparison.OrdinalIgnoreCase))
                            blankV ??= txp;
                        else if (fn.EndsWith("_H", StringComparison.OrdinalIgnoreCase))
                            blankH ??= txp;
                        else
                            blankH ??= txp;
                    }
                }

                list.Add(new PanelModelInfo(
                    seriesName,
                    modelName,
                    code,
                    width,
                    height,
                    colorBits,
                    supTcp,
                    iniPath,
                    blankH,
                    blankV
                ));
            }
        }

        return list
            .OrderByDescending(p => p.BlankHorizontalTxp != null)
            .ThenBy(p => p.Series, StringComparer.OrdinalIgnoreCase)
            .ThenBy(p => p.Model, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// Resolves user-friendly Xinje screen names (including TD series hardware names like "TD", "TD43", "TD465", "TD765",
    /// "TD765-ET", "TG765S-MT", "TG765-ET", "TD10", etc.) to the exact TouchWin PanelModelInfo with an available blank template.
    /// Note: Physical Xinje TD/TM/TG series screens use TouchWin's TG60 panel series definitions.
    /// </summary>
    public static (PanelModelInfo? Panel, string MatchNote) ResolvePanelModel(IReadOnlyList<PanelModelInfo> catalog, string? requested)
    {
        if (catalog.Count == 0)
            return (null, "empty_catalog");

        string raw = (requested ?? "").Trim();
        if (string.IsNullOrEmpty(raw))
        {
            var def = catalog.FirstOrDefault(p => p.Model.Equals("TG765", StringComparison.OrdinalIgnoreCase)) ?? catalog[0];
            return (def, "default_7inch_TG765");
        }

        // 1. Exact match
        var exact = catalog.FirstOrDefault(p =>
            p.Model.Equals(raw, StringComparison.OrdinalIgnoreCase) && p.BlankHorizontalTxp != null)
            ?? catalog.FirstOrDefault(p => p.Model.Equals(raw, StringComparison.OrdinalIgnoreCase));
        if (exact != null)
            return (exact, "exact");

        // 2. Normalize Xinje hardware suffixes (-MT, -XT, -UT, -ET, -E, S, -C, etc.) and TD -> TG alias!
        string upper = raw.ToUpperInvariant()
            .Replace("系列", "")
            .Replace("屏幕", "")
            .Replace("触摸屏", "")
            .Trim();

        // Explicit TD-series hardware aliases -> TG60 equivalents in TouchWin
        string mappedTarget = upper switch
        {
            "TD" or "TD7" or "TD700" or "TD765" or "TD-765" => "TG765",
            "TD4" or "TD43" or "TD400" or "TD465" or "TD-465" => "TG465",
            "TD8" or "TD865" => "TG865",
            "TD10" or "TDA62" => "TGA62",
            "TDA63" => "TGA63",
            "TDC65" or "TD15" => "TGC65",
            _ => upper
        };

        // Strip common TouchWin hardware ordering suffixes: e.g. TG765S-MT, TD765-ET, TM765-MT -> TG765 / TM765
        string stripped = Regex.Replace(mappedTarget, @"(S)?[-_]*(MT|XT|UT|ET|NT|ZT|E|C|H|V)$", "", RegexOptions.IgnoreCase);
        if (stripped.StartsWith("TD", StringComparison.OrdinalIgnoreCase) && stripped.Length >= 4)
        {
            stripped = "TG" + stripped[2..];
        }

        foreach (string candidate in new[] { mappedTarget, stripped })
        {
            var hit = catalog.FirstOrDefault(p =>
                p.Model.Equals(candidate, StringComparison.OrdinalIgnoreCase) && p.BlankHorizontalTxp != null);
            if (hit != null)
                return (hit, $"normalized_td_or_suffix:{raw}->{hit.Series}\\{hit.Model}");
        }

        // 3. Substring match preferring templates with BlankHorizontalTxp
        var sub = catalog.FirstOrDefault(p =>
            p.BlankHorizontalTxp != null &&
            (p.Model.Contains(stripped, StringComparison.OrdinalIgnoreCase) ||
             stripped.Contains(p.Model, StringComparison.OrdinalIgnoreCase)));
        if (sub != null)
            return (sub, $"fuzzy:{raw}->{sub.Series}\\{sub.Model}");

        // Fallback for generic "TD..." -> standard 7-inch TG765 (800x480)
        if (upper.StartsWith("TD", StringComparison.OrdinalIgnoreCase))
        {
            var tg765 = catalog.FirstOrDefault(p => p.Model.Equals("TG765", StringComparison.OrdinalIgnoreCase) && p.BlankHorizontalTxp != null);
            if (tg765 != null)
                return (tg765, $"td_series_default_7inch:{raw}->TG60\\TG765");
        }

        return (null, $"not_found:{raw}");
    }

    private static Dictionary<string, Dictionary<string, string>> ParseIni(string path)
    {
        var res = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        string curSec = "";
        string text;
        try { text = File.ReadAllText(path, GbkEncoding); }
        catch { text = File.ReadAllText(path, Encoding.UTF8); }

        foreach (string rawLine in text.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None))
        {
            string line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#'))
                continue;
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                curSec = line[1..^1].Trim();
                if (!res.ContainsKey(curSec))
                    res[curSec] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                continue;
            }
            int eq = line.IndexOf('=');
            if (eq > 0)
            {
                string k = line[..eq].Trim();
                string v = line[(eq + 1)..].Split(';')[0].Trim();
                if (!res.ContainsKey(curSec))
                    res[curSec] = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                res[curSec][k] = v;
            }
        }
        return res;
    }

    private static int GetIniInt(Dictionary<string, Dictionary<string, string>> ini, string sec, string key, int defVal)
    {
        if (ini.TryGetValue(sec, out var d) && d.TryGetValue(key, out string? s) && int.TryParse(s, out int v))
            return v;
        return defVal;
    }
}
