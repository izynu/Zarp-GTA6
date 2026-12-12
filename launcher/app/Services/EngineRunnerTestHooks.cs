using System;
using System.Collections.Generic;
using System.IO;

namespace ZarpLauncher.Services;

/// <summary>
/// The argument and environment mapping that drives the engine, split out of <see cref="EngineRunner"/>
/// so it can be checked without starting a game. It mirrors bin/launch.ps1 closely; if one changes,
/// the other should too.
/// </summary>
internal static class EngineRunnerTestHooks
{
    internal static List<string> BuildArguments(LauncherConfig cfg, EnginePaths? p = null)
    {
        var a = new List<string> { "run" };
        // Fall back to the game folder's exe when no resolved path is supplied.
        var exe = p?.GameExe ?? Path.Combine(cfg.GameFolder, EnginePaths.GameExeName);
        a.Add(exe);
        a.Add("--execute");
        if (cfg.Console == "series-s") { a.Add("--console"); a.Add("series-s"); }
        if (int.TryParse(cfg.StreamBudget, out _) && cfg.StreamBudget != "default")
        {
            a.Add("--stream-budget"); a.Add(cfg.StreamBudget);
        }
        a.Add("--");
        if (cfg.SkipIntro) a.Add("-skipToIIS");
        return a;
    }

    internal static Dictionary<string, string> BuildEnvironment(LauncherConfig cfg, EnginePaths p)
    {
        var e = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot") ?? @"C:\Windows",
            ["TEMP"] = Path.GetTempPath(),
            ["TMP"] = Path.GetTempPath(),
            ["USERPROFILE"] = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            ["APPDATA"] = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            ["LOCALAPPDATA"] = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            ["PATH"] = Environment.GetEnvironmentVariable("PATH") ?? "",
            ["LARP_CACHE_DIR"] = p.CacheDir,
            ["LARP_DATA_DIR"] = p.DataDir,
            ["LARP_DLSS_PATH"] = Path.Combine(p.Bin, "dlss"),
            ["LARP_FSR_PATH"] = Path.Combine(p.Bin, "fsr"),
        };

        if (cfg.RecordingThreads is "5" or "6" or "7" or "8")
            e["LARP_SUBRENDER_WORKERS"] = cfg.RecordingThreads;
        if (cfg.Keyboard)
            e["LARP_MNK_BINDINGS"] = Path.Combine(p.Bin, "bindings.ini");
        if (cfg.ShaderWait == "skip")
            e["LARP_PIPELINE_WAIT"] = "0";
        if (cfg.RayTracing is "reduced" or "off")
            e["LARP_RAY_TRACING"] = cfg.RayTracing;
        if (cfg.Graphics is "ultra" or "performance" or "low" or "smooth")
            e["LARP_GRAPHICS"] = cfg.Graphics;
        if (!string.IsNullOrWhiteSpace(cfg.Resolution) && cfg.Resolution != "monitor")
            e["LARP_RESOLUTION"] = cfg.Resolution;
        if (cfg.DetailedLog)
        {
            e["LARP_LOG"] = "info,larp=trace";
            e["LARP_CARD_TIMES"] = "1";
        }
        if (!cfg.SkipIntro) e["LARP_INTRO"] = "1";

        foreach (var raw in (cfg.ExtraEnv ?? "").Split('\n'))
        {
            var line = raw.Trim();
            int eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var val = line[(eq + 1)..].Trim();
            if (key.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase) && key.Length > 5)
                e[key] = val;
        }

        return e;
    }
}
