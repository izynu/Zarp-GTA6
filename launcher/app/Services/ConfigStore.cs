using System;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZarpLauncher.Services;

/// <summary>A user-facing profile: which game, how to start it, and the tuning knobs that map onto
/// the engine's launch options. Persisted to %LOCALAPPDATA%\Zarp-GTA6\launcher.json.</summary>
public sealed class LauncherConfig
{
    public string GameFolder { get; set; } = "";
    public string EngineFolder { get; set; } = "";

    // Xbox Series S/X, matching launch.ps1's -SeriesS switch.
    public string Console { get; set; } = "series-x";

    // Mirrors options.ini. Kept as strings so an invalid legacy value is surfaced, not lost.
    public string FrameRate { get; set; } = "60";
    public string StreamBudget { get; set; } = "5120";
    public string RecordingThreads { get; set; } = "6";
    public bool Keyboard { get; set; } = true;
    public string ShaderWait { get; set; } = "full";
    public string RayTracing { get; set; } = "reduced";
    public string Graphics { get; set; } = "smooth";
    public bool DetailedLog { get; set; }
    public bool SkipIntro { get; set; } = true;

    // Resolution the engine should open at, e.g. "1920x1080" or "monitor".
    public string Resolution { get; set; } = "monitor";

    // Optional per-machine tuning. Empty means "let launch.ps1 decide".
    public string ExtraEnv { get; set; } = "";

    public bool AutoBackupSaves { get; set; } = true;
    public bool DiscordPresence { get; set; } = true;

    // UI
    public double UiScale { get; set; } = 1.0;
    public bool ReducedMotion { get; set; }

    [JsonIgnore]
    public string HomeDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Zarp-GTA6");
}

public static class ConfigStore
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Zarp-GTA6");

    public static string FilePath => Path.Combine(Dir, "launcher.json");

    public static LauncherConfig Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var cfg = JsonSerializer.Deserialize<LauncherConfig>(File.ReadAllText(FilePath), Json);
                if (cfg is not null) return cfg;
            }
        }
        catch (Exception ex) { Debug.WriteLine($"config load failed: {ex.Message}"); }
        return new LauncherConfig();
    }

    public static void Save(LauncherConfig cfg)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            // Write to a temp file and replace, so a crash mid-write cannot corrupt the profile.
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(cfg, Json));
            File.Move(tmp, FilePath, overwrite: true);
        }
        catch (Exception ex) { Debug.WriteLine($"config save failed: {ex.Message}"); }
    }
}
