using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace ZarpLauncher.Services;

/// <summary>
/// Reads and writes the engine's <c>options.ini</c>, the file bin/launch.ps1 parses at each launch.
/// The launcher owns the values it exposes (frame rate, graphics, ray tracing, stream budget,
/// thread count, keyboard, shader wait, detailed log) and leaves every other key exactly as it was,
/// including the file's comments.
/// </summary>
public static class OptionsIni
{
    /// <summary>Keys the launcher writes. Anything else in the file is preserved untouched.</summary>
    private static readonly string[] Owned =
    {
        "frame_rate", "stream_budget", "recording_threads", "keyboard",
        "shader_wait", "ray_tracing", "graphics", "detailed_log",
    };

    public static void Write(LauncherConfig cfg)
    {
        string path = Path.Combine(cfg.EngineFolder, "options.ini");
        if (!File.Exists(path)) return;

        var desired = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["frame_rate"] = Allowed(cfg.FrameRate, "30", "40", "60") ? cfg.FrameRate : "60",
            ["stream_budget"] = cfg.StreamBudget == "default" || int.TryParse(cfg.StreamBudget, out _) ? cfg.StreamBudget : "5120",
            ["recording_threads"] = cfg.RecordingThreads is "default" or "5" or "6" or "7" or "8" ? cfg.RecordingThreads : "6",
            ["keyboard"] = cfg.Keyboard ? "on" : "off",
            ["shader_wait"] = cfg.ShaderWait == "skip" ? "skip" : "full",
            ["ray_tracing"] = cfg.RayTracing is "full" or "reduced" or "off" ? cfg.RayTracing : "reduced",
            ["graphics"] = cfg.Graphics is "ultra" or "performance" or "low" or "smooth" or "default" ? cfg.Graphics : "smooth",
            ["detailed_log"] = cfg.DetailedLog ? "on" : "off",
        };

        string[] lines;
        try { lines = File.ReadAllLines(path); }
        catch { return; }

        var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sb = new StringBuilder(lines.Length + 4);
        foreach (var line in lines)
        {
            string trimmed = line.TrimStart();
            if (trimmed.StartsWith(";") || trimmed.StartsWith("#") || !line.Contains('='))
            {
                sb.AppendLine(line);
                continue;
            }
            int eq = line.IndexOf('=');
            string key = line[..eq].Trim();
            if (desired.TryGetValue(key, out var value) && Array.Exists(Owned, k => k.Equals(key, StringComparison.OrdinalIgnoreCase)))
            {
                sb.Append(key).Append(" = ").AppendLine(value);
                written.Add(key);
            }
            else
            {
                sb.AppendLine(line);
            }
        }

        // Append any owned key the file did not already carry, so older packages gain the
        // settings the launcher exposes instead of silently ignoring them.
        foreach (var key in Owned)
        {
            if (!written.Contains(key) && desired.TryGetValue(key, out var value) && value.Length > 0)
                sb.Append(key).Append(" = ").AppendLine(value);
        }

        try { File.WriteAllText(path, sb.ToString()); }
        catch { /* a read-only package is not fatal: the launcher still passes the values by environment */ }
    }

    private static bool Allowed(string value, params string[] allowed)
        => Array.Exists(allowed, a => a == value);
}
