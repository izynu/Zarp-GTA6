using System;
using System.IO;
using System.Text.Json;
using ZarpLauncher.Services;

namespace ZarpLauncher.SelfTest;

/// <summary>
/// A dependency-free check that the launcher's core logic behaves, runnable without a test
/// framework on any Windows box: <c>ZarpLauncher.exe --selftest</c>. It exercises path resolution,
/// validation, configuration round-tripping and the engine's argument builder against a temporary
/// folder tree, and prints one line per check.
/// </summary>
public static class SelfTest
{
    private static int _pass, _fail;

    public static int Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "zarp-selftest-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(root);
            string pkg = Path.Combine(root, "engine");
            string game = Path.Combine(root, "game");
            Directory.CreateDirectory(Path.Combine(pkg, "bin"));
            Directory.CreateDirectory(game);
            File.WriteAllText(Path.Combine(pkg, "bin", "larp.exe"), "stub");
            File.WriteAllText(Path.Combine(game, EnginePaths.GameExeName), "stub");

            var cfg = new LauncherConfig { EngineFolder = pkg, GameFolder = game, Console = "series-x" };

            // 1. Valid paths resolve and validate.
            var paths = EnginePaths.From(cfg);
            Check("paths resolve larp.exe", File.Exists(paths.Exe));
            Check("valid tree passes IsValid", paths.IsValid(out _), paths.IsValid(out string r1) ? "" : r1);

            // 2. A missing game exe fails with a clear reason.
            File.Delete(Path.Combine(game, EnginePaths.GameExeName));
            bool ok = paths.IsValid(out string why);
            Check("missing game exe fails", !ok);
            Check("reason names the exe", why.Contains(EnginePaths.GameExeName), why);
            File.WriteAllText(Path.Combine(game, EnginePaths.GameExeName), "stub");

            // 3. A missing engine exe fails.
            cfg.EngineFolder = Path.Combine(root, "nope");
            Check("missing engine folder fails", !EnginePaths.From(cfg).IsValid(out _));
            cfg.EngineFolder = pkg;

            // 4. Empty folders are rejected, not silently accepted.
            var empty = new LauncherConfig();
            Check("empty config fails validation", !EnginePaths.From(empty).IsValid(out _));

            // 5. Arguments carry console and stream budget.
            var args = EngineRunnerTestHooks.BuildArguments(cfg, paths);
            Check("args start with run", args.Count >= 3 && args[0] == "run");
            Check("args include --execute", args.Contains("--execute"));
            Check("args include stream budget", args.Contains("--stream-budget") && args.Contains("5120"));
            cfg.Console = "series-s";
            var argsS = EngineRunnerTestHooks.BuildArguments(cfg, paths);
            Check("Series S adds --console series-s",
                argsS.Contains("--console") && argsS.Contains("series-s"));

            // 6. Environment is built fresh and maps options.
            var env = EngineRunnerTestHooks.BuildEnvironment(cfg, paths);
            Check("env sets cache dir", env.TryGetValue("LARP_CACHE_DIR", out var cd) && cd.Length > 0);
            Check("env sets data dir", env.TryGetValue("LARP_DATA_DIR", out _));
            Check("env maps graphics preset", env.TryGetValue("LARP_GRAPHICS", out var g) && g == "smooth");
            Check("env maps ray tracing", env.TryGetValue("LARP_RAY_TRACING", out var rt) && rt == "reduced");
            Check("env maps recording threads", env.TryGetValue("LARP_SUBRENDER_WORKERS", out var th) && th == "6");
            Check("env sets keyboard bindings", env.TryGetValue("LARP_MNK_BINDINGS", out _));

            // 7. Detail log maps both variables.
            cfg.DetailedLog = true;
            var envLog = EngineRunnerTestHooks.BuildEnvironment(cfg, paths);
            Check("detailed log sets LARP_LOG", envLog.TryGetValue("LARP_LOG", out var lg) && lg.Contains("larp=trace"));
            Check("detailed log sets LARP_CARD_TIMES", envLog.ContainsKey("LARP_CARD_TIMES"));

            // 8. Extra env only accepts LARP_ keys.
            cfg.ExtraEnv = "LARP_TEST=1\nEVIL=2\nnot a line";
            var envX = EngineRunnerTestHooks.BuildEnvironment(cfg, paths);
            Check("extra env accepts LARP_ key", envX.TryGetValue("LARP_TEST", out var t) && t == "1");
            Check("extra env rejects other keys", !envX.ContainsKey("EVIL"));

            // 9. Config round-trips through the store.
            string savePath = ConfigStore.FilePath;
            cfg.EngineFolder = pkg; cfg.DetailedLog = false; cfg.ExtraEnv = "";
            ConfigStore.Save(cfg);
            var loaded = ConfigStore.Load();
            Check("config round-trips engine folder", loaded.EngineFolder == pkg);
            Check("config round-trips console", loaded.Console == "series-s");
            Check("config file is valid json", IsJson(savePath));

            // 10. options.ini is updated in place, comments and unknown keys preserved.
            string ini = Path.Combine(pkg, "options.ini");
            File.WriteAllText(ini, "; header comment\nframe_rate = 30\nstream_budget = 6236\nmy_custom_key = untouched\n");
            cfg.FrameRate = "60"; cfg.Graphics = "smooth"; cfg.RayTracing = "reduced";
            cfg.StreamBudget = "5120"; cfg.RecordingThreads = "6"; cfg.Keyboard = true;
            cfg.ShaderWait = "full"; cfg.DetailedLog = false;
            OptionsIni.Write(cfg);
            string iniText = File.ReadAllText(ini);
            Check("options.ini keeps comments", iniText.Contains("; header comment"));
            Check("options.ini keeps unknown key", iniText.Contains("my_custom_key = untouched"));
            Check("options.ini updates frame_rate", iniText.Contains("frame_rate = 60") && !iniText.Contains("frame_rate = 30"));
            Check("options.ini adds graphics", iniText.Contains("graphics = smooth"));
            Check("options.ini sets detailed_log off", iniText.Contains("detailed_log = off"));

            // 11. A missing options.ini is a no-op, not a crash.
            File.Delete(ini);
            OptionsIni.Write(cfg);
            Check("options.ini missing is safe", !File.Exists(ini));

            // 12. A corrupt config falls back to defaults instead of throwing.
            File.WriteAllText(savePath, "{ not json");
            var fallback = ConfigStore.Load();
            Check("corrupt config falls back", fallback is not null);
        }
        finally
        {
            try { Directory.Delete(root, true); } catch { }
        }

        Console.WriteLine($"selftest: {_pass} passed, {_fail} failed");
        return _fail == 0 ? 0 : 1;
    }

    private static bool IsJson(string path)
    {
        try { using var d = JsonDocument.Parse(File.ReadAllText(path)); return true; }
        catch { return false; }
    }

    private static void Check(string name, bool ok, string detail = "")
    {
        if (ok) { _pass++; Console.WriteLine($"  ok   {name}"); }
        else { _fail++; Console.WriteLine($"  FAIL {name} {detail}"); }
    }
}
