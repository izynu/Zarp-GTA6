using System;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using ZarpLauncher.Services;

namespace ZarpLauncher;

/// <summary>
/// First-run setup: point at the engine and the game, pick a console, done. Each field is checked as
/// it is entered, so Finish only unlocks when the launcher can actually start a game.
/// </summary>
public partial class SetupWindow : Window
{
    public LauncherConfig Config { get; }

    public SetupWindow(LauncherConfig cfg)
    {
        InitializeComponent();
        Config = cfg;
        EnginePath.Text = cfg.EngineFolder;
        GamePath.Text = cfg.GameFolder;
        ConsoleS.IsChecked = cfg.Console == "series-s";
        ConsoleX.IsChecked = cfg.Console != "series-s";
        Validate();
    }

    private void Header_Drag(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void BrowseEngine_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose the engine package folder (holds bin\\larp.exe)" };
        if (dlg.ShowDialog() == true) EnginePath.Text = dlg.FolderName;
    }

    private void BrowseGame_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Choose the game folder (holds game_scarlett_master.exe)" };
        if (dlg.ShowDialog() == true) GamePath.Text = dlg.FolderName;
    }

    private void Engine_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e) => Validate();
    private void Game_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e) => Validate();

    private void Validate()
    {
        if (!IsLoaded && EngineStatus is null) return;
        if (EngineStatus is null || GameStatus is null || FinishButton is null) return;

        string engine = EnginePath.Text.Trim().Trim('"');
        bool engineOk = !string.IsNullOrEmpty(engine)
                        && File.Exists(Path.Combine(engine, "bin", "larp.exe"));
        Set(EngineStatus, engineOk, engineOk ? "bin\\larp.exe is present" : "bin\\larp.exe is not in this folder");

        string game = GamePath.Text.Trim().Trim('"');
        bool gameOk = !string.IsNullOrEmpty(game)
                      && File.Exists(Path.Combine(game, EnginePaths.GameExeName));
        Set(GameStatus, gameOk, gameOk
            ? $"{EnginePaths.GameExeName} is present"
            : $"{EnginePaths.GameExeName} is not in this folder");

        FinishButton.IsEnabled = engineOk && gameOk;
        FooterNote.Text = engineOk && gameOk
            ? "Ready. Your saves and shader cache are kept between launches."
            : "No game files are included. Use your own copy.";
    }

    private static void Set(System.Windows.Controls.TextBlock t, bool ok, string text)
    {
        t.Text = (ok ? "Found: " : "Missing: ") + text;
        t.Foreground = ok
            ? (Brush)Application.Current.FindResource("Status.Success")
            : (Brush)Application.Current.FindResource("Text.Muted");
    }

    private void Finish_Click(object sender, RoutedEventArgs e)
    {
        Config.EngineFolder = EnginePath.Text.Trim().Trim('"');
        Config.GameFolder = GamePath.Text.Trim().Trim('"');
        Config.Console = ConsoleS.IsChecked == true ? "series-s" : "series-x";
        ConfigStore.Save(Config);
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
