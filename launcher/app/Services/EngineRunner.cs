using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ZarpLauncher.Services;

/// <summary>
/// Drives the Zarp-GTA6 engine (bin/larp.exe) directly, rebuilding the exact environment and
/// argument list that bin/launch.ps1 assembles, but without a PowerShell hop: the launcher is then
/// the single source of truth for output and can stream it live.
///
/// Kept deliberately close to launch.ps1's mapping so a regression in one is easy to spot against
/// the other. Anything launch.ps1 sets that a GUI must not (a clean LARP_* environment) is honoured
/// by constructing the child environment from scratch rather than inheriting.
/// </summary>
public sealed class EngineRunner
{
    private readonly LauncherConfig _cfg;
    private Process? _proc;
    private readonly ConcurrentQueue<string> _pending = new();

    public event Action<string>? Output;
    public event Action<int>? Exited;
    public event Action? Started;

    public bool IsRunning => _proc is { HasExited: false };

    public EngineRunner(LauncherConfig cfg) => _cfg = cfg;

    /// <summary>Raised once the process is live, so the UI can flip out of "preparing".</summary>
    public async Task<bool> LaunchAsync(CancellationToken token = default)
    {
        var paths = EnginePaths.From(_cfg);
        if (!paths.IsValid(out string why))
        {
            Emit($"[zarp] {why}");
            return false;
        }

        var env = EngineRunnerTestHooks.BuildEnvironment(_cfg, paths);
        var args = EngineRunnerTestHooks.BuildArguments(_cfg, paths);

        Emit($"[zarp] engine: {paths.Exe}");
        Emit($"[zarp] game:   {paths.GameExe}");
        Emit($"[zarp] console: {(_cfg.Console == "series-s" ? "Series S" : "Series X")}");
        Emit($"[zarp] log:    {paths.LogFile}");

        var psi = new ProcessStartInfo
        {
            FileName = paths.Exe,
            WorkingDirectory = paths.PackageRoot,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        // A fresh environment: launch.ps1's rule that the shell's LARP_* must not leak in.
        psi.Environment.Clear();
        foreach (var kv in env) psi.Environment[kv.Key] = kv.Value;

        try
        {
            Directory.CreateDirectory(paths.LogsDir);
            Directory.CreateDirectory(paths.CacheDir);
            Directory.CreateDirectory(paths.DataDir);
            if (_cfg.AutoBackupSaves) BackupSaves(paths);

            _proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _proc.OutputDataReceived += (_, e) => { if (e.Data is not null) Emit(e.Data); };
            _proc.ErrorDataReceived += (_, e) => { if (e.Data is not null) Emit(e.Data); };
            _proc.Exited += (_, _) =>
            {
                int code = 0;
                try { code = _proc!.ExitCode; } catch { }
                Emit($"[zarp] exit {code}");
                string note = ExplainExit(code);
                if (note.Length > 0) Emit(note);
                Exited?.Invoke(code);
            };

            if (!_proc.Start()) { Emit("[zarp] engine refused to start"); return false; }
            _proc.BeginOutputReadLine();
            _proc.BeginErrorReadLine();
            Started?.Invoke();

            // The launcher process is cheap; poll it so the UI knows when the game quits even if
            // the engine stops writing output before exiting.
            _ = WatchAsync(_proc, token);
            await Task.CompletedTask;
            return true;
        }
        catch (Exception ex)
        {
            Emit($"[zarp] could not start the engine: {ex.Message}");
            return false;
        }
    }

    private async Task WatchAsync(Process p, CancellationToken token)
    {
        try
        {
            while (!p.HasExited)
            {
                if (token.IsCancellationRequested) { TryKill(p); break; }
                await Task.Delay(700, token);
            }
        }
        catch (OperationCanceledException) { TryKill(p); }
        catch { /* process vanished */ }
    }

    public void Stop()
    {
        if (_proc is { HasExited: false })
        {
            Emit("[zarp] stopping the game...");
            TryKill(_proc);
        }
    }

    private static void TryKill(Process p)
    {
        try { p.Kill(entireProcessTree: true); } catch { }
    }

    private void Emit(string line) => Output?.Invoke(line);

    // ============================ argument / env builders ============================

    private void BackupSaves(EnginePaths p)
    {
        try
        {
            var title = Path.Combine(p.DataDir, "7952987A");
            if (!Directory.Exists(Path.Combine(title, "saves"))) return;
            var dest = Path.Combine(p.HomeDir, "save-backups", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            Directory.CreateDirectory(dest);
            foreach (var name in new[] { "saves", "storage", "settings.ini" })
            {
                var src = Path.Combine(title, name);
                if (File.Exists(src)) File.Copy(src, Path.Combine(dest, name), overwrite: true);
                else if (Directory.Exists(src)) CopyDir(src, Path.Combine(dest, name));
            }
            // Keep the last 5.
            var backups = Directory.GetDirectories(Path.Combine(p.HomeDir, "save-backups"));
            Array.Sort(backups, StringComparer.Ordinal);
            for (int i = 0; i < backups.Length - 5; i++)
                try { Directory.Delete(backups[i], true); } catch { }
        }
        catch (Exception ex) { Emit($"[zarp] save backup skipped: {ex.Message}"); }
    }

    private static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from)) File.Copy(f, Path.Combine(to, Path.GetFileName(f)), true);
        foreach (var d in Directory.GetDirectories(from)) CopyDir(d, Path.Combine(to, Path.GetFileName(d)));
    }

    private static string ExplainExit(int code) => code switch
    {
        -1073741510 => "[zarp] the game window was closed.",
        -1073741819 => "[zarp] memory access crash. Try play-safe, disable overlays (Afterburner/ReShade), or Series X.",
        -1073740791 => "[zarp] the graphics driver stopped the game. Update the driver, then retry.",
        -2147483645 => "[zarp] stopped at start (ultrawide/module conflict). Pick Series X and retry.",
        -2005270523 => "[zarp] the graphics card was reset (device removed). Update the driver.",
        -2005270522 => "[zarp] the graphics card hung. Lower settings or remove any overclock.",
        -1073741515 => "[zarp] a required file is missing. Re-extract the engine folder.",
        199 => "[zarp] restart requested from F10.",
        0 => "",
        _ => $"[zarp] the engine closed with code {code}.",
    };
}
