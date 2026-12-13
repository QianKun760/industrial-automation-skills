using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace XinjeXdp.Worker
{
    public static class Program
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string lpPathName);

        [STAThread]
        public static int Main(string[] args)
        {
            // Grab raw stdin/stdout streams immediately before XDPPro or ANTLR can write to Console.Out
            Stream rawIn = Console.OpenStandardInput();
            Stream rawOut = Console.OpenStandardOutput();
            var ipcIn = new StreamReader(rawIn, new UTF8Encoding(false));
            var ipcOut = new StreamWriter(rawOut, new UTF8Encoding(false)) { AutoFlush = true };

            // Redirect default Console.Out/Error in parent domain to Null so stray logs never corrupt IPC
            Console.SetOut(TextWriter.Null);
            Console.SetError(TextWriter.Null);

            string explicitDir = null;
            int parentPid = -1;
            for (int i = 0; i < args.Length; i++)
            {
                if ((args[i] == "--xdp-dir" || args[i] == "-d") && i + 1 < args.Length)
                {
                    explicitDir = args[++i];
                }
                else if (args[i] == "--parent-pid" && i + 1 < args.Length)
                {
                    int.TryParse(args[++i], out parentPid);
                }
            }

            string xdpDir = ResolveXdpDirectory(explicitDir);
            if (string.IsNullOrEmpty(xdpDir) || !File.Exists(Path.Combine(xdpDir, "XDPPro.exe")))
            {
                WriteEnvelope(ipcOut, "@@XDP_READY@@", new Dictionary<string, object>
                {
                    ["ok"] = false,
                    ["error"] = "XDPPro installation not found. Set XDPPRO_DIR or XDPPRO_EXE environment variable pointing to your Xinje XDPPro folder."
                });
                return 2;
            }

            int pid = Process.GetCurrentProcess().Id;
            string pidTmp = Path.Combine(xdpDir, "tmp", pid.ToString());
            AppDomain.CurrentDomain.ProcessExit += (s, e) => CleanupTemp(pidTmp);

            if (parentPid > 0)
            {
                var parentWatch = new System.Threading.Thread(() =>
                {
                    try
                    {
                        var parentProc = Process.GetProcessById(parentPid);
                        parentProc.WaitForExit();
                    }
                    catch { }
                    CleanupTemp(pidTmp);
                    Environment.Exit(0);
                })
                { IsBackground = true };
                parentWatch.Start();
            }

            int exitCode = 0;

            try
            {
                SetDllDirectory(xdpDir);
                Environment.CurrentDirectory = xdpDir;

                var setup = new AppDomainSetup
                {
                    ApplicationBase = xdpDir.TrimEnd('\\') + "\\",
                    PrivateBinPath = "pluginModules",
                    ConfigurationFile = Path.Combine(xdpDir, "XDPPro.exe.config")
                };

                AppDomain xdpDomain = AppDomain.CreateDomain("XdpHeadlessDomain", null, setup);
                var engine = (XdpEngine)xdpDomain.CreateInstanceFromAndUnwrap(
                    typeof(XdpEngine).Assembly.Location,
                    typeof(XdpEngine).FullName);

                string initJson = engine.Initialize(xdpDir, pid);
                ipcOut.WriteLine("@@XDP_READY@@" + Convert.ToBase64String(Encoding.UTF8.GetBytes(initJson)));

                string line;
                while ((line = ipcIn.ReadLine()) != null)
                {
                    line = line.Trim();
                    if (line.Length == 0) continue;
                    if (string.Equals(line, "EXIT", StringComparison.OrdinalIgnoreCase))
                        break;

                    if (!line.StartsWith("@@XDP_REQ@@", StringComparison.Ordinal))
                        continue;

                    string b64 = line.Substring("@@XDP_REQ@@".Length);
                    string reqJson;
                    try
                    {
                        reqJson = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                    }
                    catch (Exception ex)
                    {
                        WriteEnvelope(ipcOut, "@@XDP_RES@@", new Dictionary<string, object>
                        {
                            ["ok"] = false,
                            ["error"] = "Invalid Base64 request payload: " + ex.Message
                        });
                        continue;
                    }

                    string resJson = engine.ExecuteJson(reqJson);
                    ipcOut.WriteLine("@@XDP_RES@@" + Convert.ToBase64String(Encoding.UTF8.GetBytes(resJson)));
                }
            }
            catch (Exception ex)
            {
                WriteEnvelope(ipcOut, "@@XDP_RES@@", new Dictionary<string, object>
                {
                    ["ok"] = false,
                    ["error"] = "Fatal worker failure: " + ex.ToString()
                });
                exitCode = 1;
            }
            finally
            {
                CleanupTemp(pidTmp);
            }

            Environment.Exit(exitCode);
            return exitCode;
        }

        private static void CleanupTemp(string pidTmp)
        {
            try
            {
                if (!string.IsNullOrEmpty(pidTmp) && Directory.Exists(pidTmp))
                    Directory.Delete(pidTmp, true);
            }
            catch { }
        }

        private static void WriteEnvelope(StreamWriter writer, string prefix, Dictionary<string, object> payload)
        {
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            string json = ser.Serialize(payload);
            writer.WriteLine(prefix + Convert.ToBase64String(Encoding.UTF8.GetBytes(json)));
        }

        public static string ResolveXdpDirectory(string explicitDir)
        {
            var candidates = new List<string>();
            if (!string.IsNullOrWhiteSpace(explicitDir)) candidates.Add(explicitDir);

            string envDir = Environment.GetEnvironmentVariable("XDPPRO_DIR");
            if (!string.IsNullOrWhiteSpace(envDir)) candidates.Add(envDir);

            string envExe = Environment.GetEnvironmentVariable("XDPPRO_EXE");
            if (!string.IsNullOrWhiteSpace(envExe))
            {
                if (File.Exists(envExe)) candidates.Add(Path.GetDirectoryName(envExe));
                else if (Directory.Exists(envExe)) candidates.Add(envExe);
            }

            // Common Xinje installation roots across drives
            foreach (string drive in new[] { "F:\\", "D:\\", "C:\\", "E:\\" })
            {
                candidates.Add(Path.Combine(drive, "Xinje", "XDPPro"));
                candidates.Add(Path.Combine(drive, "Program Files (x86)", "Xinje", "XDPPro"));
                candidates.Add(Path.Combine(drive, "Program Files", "Xinje", "XDPPro"));
            }

            // Registry Uninstall lookup
            foreach (string regPath in new[]
            {
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"
            })
            {
                try
                {
                    using (var baseKey = Registry.LocalMachine.OpenSubKey(regPath))
                    {
                        if (baseKey != null)
                        {
                            foreach (string subName in baseKey.GetSubKeyNames())
                            {
                                using (var sub = baseKey.OpenSubKey(subName))
                                {
                                    string disp = sub?.GetValue("DisplayName")?.ToString() ?? "";
                                    if (disp.IndexOf("XDPPro", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                        disp.IndexOf("信捷", StringComparison.OrdinalIgnoreCase) >= 0)
                                    {
                                        string loc = sub?.GetValue("InstallLocation")?.ToString();
                                        if (!string.IsNullOrWhiteSpace(loc)) candidates.Add(loc);
                                        string icon = sub?.GetValue("DisplayIcon")?.ToString()?.Trim('"');
                                        if (!string.IsNullOrWhiteSpace(icon) && File.Exists(icon))
                                            candidates.Add(Path.GetDirectoryName(icon));
                                    }
                                }
                            }
                        }
                    }
                }
                catch { }
            }

            foreach (string raw in candidates)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                string dir = raw.Trim().Trim('"');
                if (File.Exists(Path.Combine(dir, "XDPPro.exe")))
                    return Path.GetFullPath(dir);

                if (Directory.Exists(dir))
                {
                    // Check versioned subdirectories such as 3.8.2_20261106 (pick newest)
                    try
                    {
                        var subMatch = Directory.GetDirectories(dir)
                            .Where(d => File.Exists(Path.Combine(d, "XDPPro.exe")))
                            .OrderByDescending(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)
                            .FirstOrDefault();
                        if (subMatch != null)
                            return Path.GetFullPath(subMatch);
                    }
                    catch { }
                }
            }

            return null;
        }
    }
}
