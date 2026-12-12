using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Microsoft.Win32;
using ZarpLauncher.Services;

namespace ZarpLauncher;

public partial class MainWindow : Window
{
    private LauncherConfig _cfg = new();
    private EngineRunner? _runner;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool _loading;
    private bool _logDirty;
    private readonly StringBuilder _logBuffer = new();

    /// <summary>Set for headless screenshot/dump runs so the modal first-run dialog never opens.</summary>
    public bool SuppressSetup { get; set; }

    private static readonly (string Key, string Label, string Note)[] GraphicsOptions =
    {
        ("ultra", "Ultra", "Every quality setting at its highest"),
        ("smooth", "Smooth", "Tuned for 12 GB / 6 cores"),
        ("default", "Default", "The console's own levels"),
        ("performance", "Performance", "Heavy settings one level down"),
        ("low", "Low", "Heavy settings at their lowest"),
    };

    public MainWindow()
    {
        InitializeComponent();
        _cfg = ConfigStore.Load();

        SourceInitialized += (_, _) => WindowEffects.Apply(this);
        Loaded += OnLoaded;
        StateChanged += (_, _) => UpdateMaxGlyph();
        _clock.Tick += (_, _) => TickClock();
        _clock.Start();

        // Ctrl+Enter plays; Esc stops.
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { Play_Click(this, new RoutedEventArgs()); e.Handled = true; }
            if (e.Key == Key.Escape && _runner?.IsRunning == true) { Stop_Click(this, new RoutedEventArgs()); e.Handled = true; }
        };
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        BuildComboOptions();
        PopulateFromConfig();
        UpdateMaxGlyph();
        RefreshDashboard();

        if (!ValidPaths(out string why))
        {
            AppendLog($"[zarp] {why}");
            // First run opens the guided setup; if the user cancels, Settings is the fallback.
            if (!SuppressSetup) (Application.Current as App)?.MaybeRunSetup();
            else ShowPage(NavSettings);
        }
        else
        {
            AppendLog("[zarp] ready. Press Play to start the game.");
        }
    }

    /// <summary>Reload the profile from disk, e.g. after the setup dialog wrote it.</summary>
    public void ReloadConfig()
    {
        _cfg = ConfigStore.Load();
        PopulateFromConfig();
        RefreshDashboard();
        if (ValidPaths(out _)) ShowPage(NavHome);
    }

    // ============================ combos ============================
    private void BuildComboOptions()
    {
        foreach (var (key, label, _) in GraphicsOptions)
            SetGraphics.Items.Add(new ComboBoxItem { Content = label, Tag = key });

        foreach (var v in new[] { "default", "5", "6", "7", "8" })
            SetThreads.Items.Add(new ComboBoxItem { Content = v == "default" ? "Default" : v, Tag = v });

        foreach (var v in new[] { "default", "3600", "5120", "6236", "8192" })
            SetBudget.Items.Add(new ComboBoxItem { Content = v == "default" ? "Default" : v, Tag = v });

        foreach (var v in new[] { "30", "40", "60" })
            QuickFps.Items.Add(new ComboBoxItem { Content = v + " fps", Tag = v });

        foreach (var v in new[] { "full", "reduced", "off" })
            QuickRt.Items.Add(new ComboBoxItem { Content = char.ToUpper(v[0]) + v[1..], Tag = v });

        foreach (var v in new[] { "3600", "5120", "6236", "default" })
            QuickBudget.Items.Add(new ComboBoxItem { Content = v == "default" ? "Default" : $"{v} MB", Tag = v });
    }

    private void PopulateFromConfig()
    {
        _loading = true;
        SetEngine.Text = _cfg.EngineFolder;
        SetGame.Text = _cfg.GameFolder;
        SelectByTag(SetGraphics, _cfg.Graphics);
        SelectByTag(SetThreads, _cfg.RecordingThreads);
        SelectByTag(SetBudget, _cfg.StreamBudget);
        SelectByTag(QuickFps, _cfg.FrameRate);
        SelectByTag(QuickRt, _cfg.RayTracing);
        SelectByTag(QuickBudget, _cfg.StreamBudget);
        SetKeyboard.IsChecked = _cfg.Keyboard;
        SetWait.IsChecked = _cfg.ShaderWait == "full";
        SetLog.IsChecked = _cfg.DetailedLog;
        SetBackup.IsChecked = _cfg.AutoBackupSaves;
        SetSkipIntro.IsChecked = _cfg.SkipIntro;
        ConsoleX.IsChecked = _cfg.Console != "series-s";
        ConsoleS.IsChecked = _cfg.Console == "series-s";

        var paths = EnginePaths.From(_cfg);
        PathSaves.Text = paths.DataDir;
        PathCache.Text = paths.CacheDir;
        _loading = false;
    }

    private static void SelectByTag(ComboBox box, string tag)
    {
        foreach (ComboBoxItem item in box.Items)
        {
            if ((string)item.Tag == tag) { box.SelectedItem = item; return; }
        }
        if (box.Items.Count > 0) box.SelectedIndex = 0;
    }

    private static string? SelectedTag(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag as string;

    // ============================ nav ============================
    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        ShowPage(sender as RadioButton);
    }

    private void ShowPage(RadioButton? nav)
    {        PageHome.Visibility = NavHome.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageLibrary.Visibility = NavLibrary.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageLibrary2.Visibility = NavLibrary2.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageActivity.Visibility = NavActivity.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageSettings.Visibility = NavSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        if (NavActivity.IsChecked == true) FlushLog();
        if (NavLibrary2.IsChecked == true) RefreshPaths();
    }

    /// <summary>Diagnostic entry for the headless screenshot mode.</summary>
    public void ShowPageByName(string name)
    {
        var nav = name.ToLowerInvariant() switch
        {
            "tuning" => NavLibrary,
            "saves" => NavLibrary2,
            "log" => NavActivity,
            "settings" => NavSettings,
            _ => NavHome,
        };
        nav.IsChecked = true;
        // Nav_Checked is a no-op before Loaded; apply the switch directly so the capture is
        // deterministic regardless of load order.
        ShowPage(nav);
    }

    // ============================ dashboard ============================
    private void RefreshDashboard()
    {
        var paths = EnginePaths.From(_cfg);
        bool ok = ValidPaths(out _);

        ScreenLabel();
        StatFps.Text = $"{_cfg.FrameRate} fps";
        StatFpsNote.Text = Ok() ? "Set in game · F10" : ", ";
        StatGfx.Text = char.ToUpper(_cfg.Graphics[0]) + _cfg.Graphics[1..];
        StatGfxNote.Text = _cfg.Graphics == "smooth" ? "Tuned for 6 cores" : "Performance preset";

        long bytes = paths.CacheBytes();
        StatCache.Text = bytes > 0 ? Human(bytes) : ", ";
        StatCacheNote.Text = bytes > 0 ? "Ready · loads instantly" : "Compiles once";

        PlayButton.IsEnabled = ok;
        SidebarSub.Text = _runner?.IsRunning == true ? "Game running" : ok ? "All set" : "Set up required";
        HomeSubtitle.Text = ok
            ? "Your Xbox Series build, running natively on Windows."
            : "Point the launcher at your engine package and game files to begin.";

        bool Ok() => ValidPaths(out _);
    }

    private void RefreshPaths()
    {
        var paths = EnginePaths.From(_cfg);
        PathSaves.Text = paths.DataDir;
        PathCache.Text = paths.CacheDir;
    }

    private void ScreenLabel()
    {
        HeroTitle.Text = DateTime.Now.Hour switch
        {
            < 5 => "Still up?",
            < 12 => "Good morning.",
            < 18 => "Good afternoon.",
            _ => "Good evening.",
        };
    }

    private void TickClock()
    {
        if (_runner?.IsRunning == true)
        {
            TitleStatus.Text = "Game running";
            return;
        }
        TitleStatus.Text = "";
    }

    private bool ValidPaths(out string why)
    {
        var p = EnginePaths.From(_cfg);
        return p.IsValid(out why);
    }

    // ============================ actions ============================
    private void Console_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        _cfg.Console = ConsoleS.IsChecked == true ? "series-s" : "series-x";
        PersistConfig();
    }

    private void QuickFps_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var tag = SelectedTag(QuickFps); if (tag is null) return;
        _cfg.FrameRate = tag;
        PersistConfig();
        OptionsIni.Write(_cfg);
        RefreshDashboard();
    }

    private void QuickRt_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var tag = SelectedTag(QuickRt); if (tag is null) return;
        _cfg.RayTracing = tag; PersistConfig();
    }

    private void QuickBudget_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading) return;
        var tag = SelectedTag(QuickBudget); if (tag is null) return;
        _cfg.StreamBudget = tag;
        _loading = true; SelectByTag(SetBudget, tag); _loading = false;
        PersistConfig();
    }

    private void Setting_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || !IsLoaded) return;
        var g = SelectedTag(SetGraphics); if (g is not null) _cfg.Graphics = g;
        var t = SelectedTag(SetThreads); if (t is not null) _cfg.RecordingThreads = t;
        var b = SelectedTag(SetBudget); if (b is not null) { _cfg.StreamBudget = b; _loading = true; SelectByTag(QuickBudget, b); _loading = false; }
        _cfg.Keyboard = SetKeyboard.IsChecked == true;
        _cfg.ShaderWait = SetWait.IsChecked == true ? "full" : "skip";
        _cfg.DetailedLog = SetLog.IsChecked == true;
        _cfg.AutoBackupSaves = SetBackup.IsChecked == true;
        _cfg.SkipIntro = SetSkipIntro.IsChecked == true;

        PersistConfig();
        if (IsLoaded) RefreshDashboard();
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        _cfg.EngineFolder = SetEngine.Text.Trim().Trim('"');
        _cfg.GameFolder = SetGame.Text.Trim().Trim('"');
        PersistConfig();
        OptionsIni.Write(_cfg);
        RefreshDashboard();
        if (ValidPaths(out string why)) AppendLog("[zarp] settings saved.");
        else AppendLog($"[zarp] {why}");
    }

    private async void Play_Click(object sender, RoutedEventArgs e)
    {
        if (_runner?.IsRunning == true) return;
        if (!ValidPaths(out string why)) { AppendLog($"[zarp] {why}"); ShowPage(NavSettings); return; }

        OptionsIni.Write(_cfg);
        PlayButton.IsEnabled = false;
        StopButton.Visibility = Visibility.Visible;
        PlayHint.Text = "Starting…";
        AppendLog($"[zarp] launching · {_cfg.Console} · {_cfg.Graphics} graphics");

        _runner = new EngineRunner(_cfg);
        _runner.Output += OnEngineOutput;
        _runner.Exited += _ => Dispatcher.Invoke(() =>
        {
            PlayButton.IsEnabled = true;
            StopButton.Visibility = Visibility.Collapsed;
            PlayHint.Text = "Waits for shader compilation on first launch.";
            TitleStatus.Text = "";
            RefreshDashboard();
        });

        bool ok = await _runner.LaunchAsync();
        if (!ok)
        {
            PlayButton.IsEnabled = true;
            StopButton.Visibility = Visibility.Collapsed;
            PlayHint.Text = "Could not start. See the log.";
        }
        else
        {
            PlayHint.Text = "Running. Press Esc to stop.";
            TitleStatus.Text = "Game running";
        }
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => _runner?.Stop();

    private void ChangeCache_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose the shader cache folder" };
        if (dlg.ShowDialog() != true) return;
        try
        {
            Directory.CreateDirectory(EnginePaths.From(_cfg).HomeDir);
            File.WriteAllText(Path.Combine(EnginePaths.From(_cfg).HomeDir, "cache-dir.txt"), dlg.FolderName);
            RefreshPaths();
            RefreshDashboard();
            AppendLog($"[zarp] shader cache set to {dlg.FolderName}");
        }
        catch (Exception ex) { AppendLog($"[zarp] could not set cache: {ex.Message}"); }
    }

    private void BrowseEngine_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose the engine package folder (holds bin\\larp.exe)" };
        if (dlg.ShowDialog() == true) { SetEngine.Text = dlg.FolderName; SaveSettings_Click(sender, e); }
    }

    private void BrowseGame_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose the game folder (holds game_scarlett_master.exe)" };
        if (dlg.ShowDialog() == true) { SetGame.Text = dlg.FolderName; SaveSettings_Click(sender, e); }
    }

    private void PersistConfig()
    {
        _cfg.EngineFolder = SetEngine.Text.Trim().Trim('"');
        _cfg.GameFolder = SetGame.Text.Trim().Trim('"');
        ConfigStore.Save(_cfg);
    }

    // ============================ log ============================
    private void OnEngineOutput(string line)
    {
        AppendLog(line);
    }

    private void AppendLog(string line)
    {
        _logBuffer.AppendLine(line);
        _logDirty = true;
        // Coalesce: many engine lines per frame should cost one UI update.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (!_logDirty) return;
            _logDirty = false;
            string text = _logBuffer.ToString();
            // Cap to the last ~400 KB so a trace-level log cannot exhaust memory.
            if (_logBuffer.Length > 400_000) { _logBuffer.Clear(); _logBuffer.Append(text[^200_000..]); text = _logBuffer.ToString(); }
            LogBox.Text = text;
            LogScroll.ScrollToEnd();
            if (PageActivity.Visibility != Visibility.Visible && TitleStatus.Text != "Game running")
                TitleStatus.Text = line.Length > 80 ? line[..80] : line;
        }));
    }

    private void FlushLog()
    {
        LogBox.Text = _logBuffer.ToString();
        LogScroll.ScrollToEnd();
    }

    // ============================ chrome ============================
    private void Min_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void UpdateMaxGlyph() => MaxGlyph.Data = Geometry.Parse(
        WindowState == WindowState.Maximized
            ? "M0,3 L7,3 L7,10 M3,0 L10,0 L10,7"
            : "M0,0 L10,0 L10,10 L0,10 Z");

    private static string Human(long b)
    {
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        double v = b; int i = 0;
        while (v >= 1024 && i < u.Length - 1) { v /= 1024; i++; }
        return $"{v:0.#} {u[i]}";
    }
}
