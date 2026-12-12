using System;
using System.IO;

namespace ZarpLauncher.Services;

/// <summary>Resolves the on-disk layout of a Zarp-GTA6 engine package from a launcher config, and
/// validates it. A package is any folder that contains <c>bin\larp.exe</c> and a <c>game-dir.txt</c>
/// pointing at a folder with the game's executable.</summary>
public sealed class EnginePaths
{
    public const string GameExeName = "game_scarlett_master.exe";

    public required string PackageRoot { get; init; }
    public string Bin => Path.Combine(PackageRoot, "bin");
    public string Exe => Path.Combine(Bin, "larp.exe");
    public string GameDirFile => Path.Combine(PackageRoot, "game-dir.txt");
    public string OptionsIni => Path.Combine(PackageRoot, "options.ini");

    public string HomeDir { get; init; } = "";
    public string CacheDir { get; init; } = "";
    public string DataDir { get; init; } = "";
    public string LogsDir => Path.Combine(HomeDir, "logs");
    public string LogFile => Path.Combine(LogsDir, "play.log");
    public string GameFolder { get; init; } = "";
    public string GameExe => Path.Combine(GameFolder, GameExeName);

    public static EnginePaths From(LauncherConfig cfg)
    {
        string home = cfg.HomeDir;
        // Cache lives beside the package by default, as launch.ps1 sets it; honour a saved pointer.
        string cache = Path.Combine(cfg.EngineFolder, "cache");
        string pointer = Path.Combine(home, "cache-dir.txt");
        try
        {
            if (File.Exists(pointer))
            {
                var saved = File.ReadAllText(pointer).Trim();
                if (saved.Length > 0 && saved != "default") cache = saved;
            }
        }
        catch { }

        return new EnginePaths
        {
            PackageRoot = cfg.EngineFolder,
            HomeDir = home,
            CacheDir = cache,
            DataDir = Path.Combine(home, "data"),
            GameFolder = cfg.GameFolder,
        };
    }

    public bool IsValid(out string reason)
    {
        if (string.IsNullOrWhiteSpace(PackageRoot)) { reason = "Set the engine folder in Settings."; return false; }
        if (!Directory.Exists(PackageRoot)) { reason = $"Engine folder not found: {PackageRoot}"; return false; }
        if (!File.Exists(Exe)) { reason = $"bin\\larp.exe is missing under {PackageRoot}."; return false; }

        string game = GameFolder;
        if (string.IsNullOrWhiteSpace(game) && File.Exists(GameDirFile))
        {
            try { game = File.ReadAllText(GameDirFile).Trim(); } catch { }
        }
        if (string.IsNullOrWhiteSpace(game) || !Directory.Exists(game))
        {
            reason = "Set the game folder (the one holding game_scarlett_master.exe) in Settings.";
            return false;
        }
        if (!File.Exists(Path.Combine(game, GameExeName)))
        {
            reason = $"game_scarlett_master.exe was not found in {game}.";
            return false;
        }
        reason = "";
        return true;
    }

    /// <summary>Total bytes of the shader cache, for the dashboard's storage readout.</summary>
    public long CacheBytes()
    {
        try
        {
            if (!Directory.Exists(CacheDir)) return 0;
            long total = 0;
            foreach (var f in Directory.EnumerateFiles(CacheDir, "*", SearchOption.AllDirectories))
            {
                try { total += new FileInfo(f).Length; } catch { }
            }
            return total;
        }
        catch { return 0; }
    }
}
