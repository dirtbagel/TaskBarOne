using System.Windows;
using ManagedShell.AppBar;

namespace TaskBarOne.Settings;

/// <summary>Shown once after installing, and once after the update that brought the looks: the few choices worth making at the start.</summary>
public partial class WelcomeWindow : Window
{
    private readonly AppSettings _settings = AppSettings.Current;

    public static void ShowOnce()
    {
        var settings = AppSettings.Current;
        if (settings.WelcomedFor.Length > 0) return;
        bool isNew = settings.IsFirstRun;
        settings.WelcomedFor = Edition.Version.ToString(3);
        new WelcomeWindow(isNew).Show();
    }

    private WelcomeWindow(bool isNew)
    {
        InitializeComponent();
        WindowLook.Follow(this);
        MaxHeight = AppBarScreen.FromAllScreens()
            .Select(s => s.WorkingArea.Height / Display.MonitorMetrics.DpiScale(s.HMonitor)).DefaultIfEmpty(double.PositiveInfinity).Min();

        Heading.Text = isNew ? "Welcome to TaskBarOne" : "TaskBarOne has a new look";
        Intro.Text = isNew
            ? "Pick a look to start with. The taskbar changes as you choose."
            : "Pick one, or press Done to keep the colours you had. Each app now lights up in its own colour, and there's a lot more in settings.";
        (_settings.Layout == LayoutOption.Dock ? LayoutDock : LayoutBar).IsChecked = true;
        (_settings.Position == PositionOption.Top ? PositionTop : PositionBottom).IsChecked = true;
        StartWithWindows.IsChecked = _settings.StartWithWindows;
        StartRow.IsEnabled = !Edition.IsTest;
    }

    private void Layout_Click(object sender, RoutedEventArgs e) => _settings.Layout = LayoutDock.IsChecked == true ? LayoutOption.Dock : LayoutOption.Bar;

    private void Position_Click(object sender, RoutedEventArgs e) => _settings.Position = PositionTop.IsChecked == true ? PositionOption.Top : PositionOption.Bottom;

    private void Start_Click(object sender, RoutedEventArgs e) => _settings.StartWithWindows = StartWithWindows.IsChecked == true;

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        SettingsWindow.ShowSingle();
        Close();
    }

    private void Done_Click(object sender, RoutedEventArgs e) => Close();
}
