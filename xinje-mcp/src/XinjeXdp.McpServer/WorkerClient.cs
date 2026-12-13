using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace XinjeXdp.McpServer;

public sealed class WorkerClient : IDisposable
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private Process? _proc;
    private StreamWriter? _stdin;
    private StreamReader? _stdout;
    private JsonElement _readyInfo;
    private bool _disposed;

    public string? ExplicitXdpDir { get; }
    public string? ExplicitWorkerPath { get; }

    public WorkerClient(string? explicitXdpDir = null, string? explicitWorkerPath = null)
    {
        ExplicitXdpDir = explicitXdpDir;
        ExplicitWorkerPath = explicitWorkerPath;
    }

    public static string ResolveWorkerExePath(string? explicitPath = null)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(explicitPath)) candidates.Add(explicitPath);

        string? envWorker = Environment.GetEnvironmentVariable("XINJE_XDP_WORKER_EXE");
        if (!string.IsNullOrWhiteSpace(envWorker)) candidates.Add(envWorker);

        string baseDir = AppContext.BaseDirectory;
        candidates.Add(Path.Combine(baseDir, "XinjeXdp.Worker.exe"));
        candidates.Add(Path.Combine(baseDir, "worker", "XinjeXdp.Worker.exe"));
        candidates.Add(Path.GetFullPath(Path.Combine(baseDir, "..", "worker", "XinjeXdp.Worker.exe")));
        candidates.Add(Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "XinjeXdp.Worker", "bin", "Release", "net48", "XinjeXdp.Worker.exe")));
        candidates.Add(Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "XinjeXdp.Worker", "bin", "Debug", "net48", "XinjeXdp.Worker.exe")));

        foreach (string c in candidates)
        {
            if (File.Exists(c))
                return Path.GetFullPath(c);
        }

        throw new FileNotFoundException(
            "XinjeXdp.Worker.exe not found. Build the solution first (`dotnet build`) or set XINJE_XDP_WORKER_EXE.");
    }

    private async Task EnsureStartedAsync(CancellationToken ct)
    {
        if (_proc is { HasExited: false } && _stdin != null && _stdout != null)
            return;

        CleanupProcess();

        string workerExe = ResolveWorkerExePath(ExplicitWorkerPath);
        var psi = new ProcessStartInfo
        {
            FileName = workerExe,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        psi.ArgumentList.Add("--parent-pid");
        psi.ArgumentList.Add(Environment.ProcessId.ToString());

        if (!string.IsNullOrWhiteSpace(ExplicitXdpDir))
        {
            psi.ArgumentList.Add("--xdp-dir");
            psi.ArgumentList.Add(ExplicitXdpDir);
        }

        _proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start XinjeXdp.Worker.exe");
        // Drain stderr asynchronously so buffer never blocks
        _ = Task.Run(async () =>
        {
            try
            {
                while (_proc is { HasExited: false })
                {
                    string? errLine = await _proc.StandardError.ReadLineAsync();
                    if (errLine == null) break;
                }
            }
            catch { }
        });

        _stdin = new StreamWriter(_proc.StandardInput.BaseStream, new UTF8Encoding(false)) { AutoFlush = true };
        _stdout = _proc.StandardOutput;

        using var startCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        startCts.CancelAfter(TimeSpan.FromSeconds(60));

        while (true)
        {
            string? line = await ReadLineWithCancellationAsync(_stdout, startCts.Token);
            if (line == null)
                throw new InvalidOperationException("XinjeXdp.Worker exited before sending READY handshake.");

            int idx = line.IndexOf("@@XDP_READY@@", StringComparison.Ordinal);
            if (idx >= 0)
            {
                string b64 = line[(idx + "@@XDP_READY@@".Length)..].Trim();
                string json = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                using var doc = JsonDocument.Parse(json);
                _readyInfo = doc.RootElement.Clone();
                if (_readyInfo.TryGetProperty("ok", out var okProp) && !okProp.GetBoolean())
                {
                    string err = _readyInfo.TryGetProperty("error", out var ep) ? ep.GetString() ?? "Unknown worker init error" : "Unknown worker init error";
                    CleanupProcess();
                    throw new InvalidOperationException(err);
                }
                break;
            }
        }
    }

    public async Task<JsonElement> CallAsync(string action, JsonElement args, CancellationToken ct = default)
    {
        await _lock.WaitAsync(ct);
        try
        {
            await EnsureStartedAsync(ct);

            var reqObj = new Dictionary<string, object?>
            {
                ["action"] = action,
                ["args"] = args
            };
            string reqJson = JsonSerializer.Serialize(reqObj);
            string reqB64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(reqJson));

            await _stdin!.WriteLineAsync("@@XDP_REQ@@" + reqB64);
            await _stdin.FlushAsync();

            using var callCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            callCts.CancelAfter(TimeSpan.FromSeconds(120));

            while (true)
            {
                string? line = await ReadLineWithCancellationAsync(_stdout!, callCts.Token);
                if (line == null)
                {
                    CleanupProcess();
                    throw new InvalidOperationException("XinjeXdp.Worker terminated unexpectedly while handling action '" + action + "'.");
                }

                int idx = line.IndexOf("@@XDP_RES@@", StringComparison.Ordinal);
                if (idx >= 0)
                {
                    string b64 = line[(idx + "@@XDP_RES@@".Length)..].Trim();
                    string resJson = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                    using var doc = JsonDocument.Parse(resJson);
                    return doc.RootElement.Clone();
                }
            }
        }
        finally
        {
            _lock.Release();
        }
    }

    private static async Task<string?> ReadLineWithCancellationAsync(StreamReader reader, CancellationToken ct)
    {
        var readTask = reader.ReadLineAsync();
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var reg = ct.Register(() => tcs.TrySetCanceled(ct));
        var completed = await Task.WhenAny(readTask, tcs.Task);
        if (completed == tcs.Task)
        {
            ct.ThrowIfCancellationRequested();
        }
        return await readTask;
    }

    private void CleanupProcess()
    {
        try
        {
            if (_proc is { HasExited: false } && _stdin != null)
            {
                try { _stdin.WriteLine("EXIT"); _stdin.Flush(); } catch { }
                if (!_proc.WaitForExit(1500))
                {
                    try { _proc.Kill(entireProcessTree: true); } catch { }
                }
            }
        }
        catch { }
        finally
        {
            try { _stdin?.Dispose(); } catch { }
            try { _proc?.Dispose(); } catch { }
            _stdin = null;
            _stdout = null;
            _proc = null;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        CleanupProcess();
        _lock.Dispose();
    }
}
