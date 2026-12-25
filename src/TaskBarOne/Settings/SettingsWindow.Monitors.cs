using System.Windows;
using System.Windows.Controls;
using ManagedShell.AppBar;

namespace TaskBarOne.Settings;

/// <summary>Settings chosen per monitor: auto-hide, and the dock sitting over windows.</summary>
public partial class SettingsWindow
{
    private void InitMonitorRows()
    {
        var screens = AppBarScreen.FromAllScreens().OrderByDescending(s => s.Primary).ToList();
        BuildMonitorRows(AutoHideMonitors, screens, o => o.AutoHide, (o, on) => o with { AutoHide = on });
        BuildMonitorRows(OverWindowsMonitors, screens, o => o.OverWindows, (o, on) => o with { OverWindows = on });
    }

    private void BuildMonitorRows(Panel host, List<AppBarScreen> screens,
                                  Func<MonitorOptions, bool> get, Func<MonitorOptions, bool, MonitorOptions> with)
    {
        int number = 2;
        foreach (var screen in screens)
        {
            string id = Display.MonitorMetrics.StableId(screen.DeviceName);
            var toggle = new CheckBox
            {
                Style = (Style)FindResource("Toggle"), IsChecked = get(_settings.OptionsFor(id)),
            };
            toggle.Click += (_, _) =>
            {
                _settings.SetMonitorOptions(with(_settings.OptionsFor(id), toggle.IsChecked == true));
                ShowWhatApplies();
            };

            host.Children.Add(new SettingRow
            {
                Title = screen.Primary ? "Main display" : $"Display {number++}",
                Hint = $"{screen.Bounds.Width} × {screen.Bounds.Height}",
                Content = toggle,
            });
        }
    }
}
