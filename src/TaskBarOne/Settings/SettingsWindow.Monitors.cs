using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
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
            if (host.Children.Count > 0)
                host.Children.Add(new Rectangle { Height = 1, Fill = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(14, 0, 14, 0) });

            var label = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            label.Children.Add(new TextBlock { Text = screen.Primary ? "Main display" : $"Display {number++}" });
            label.Children.Add(new TextBlock
            {
                Text = $"{screen.Bounds.Width} × {screen.Bounds.Height}", FontSize = 11.5,
                Foreground = (Brush)FindResource("BarTextDim"),
            });

            string id = Display.MonitorMetrics.StableId(screen.DeviceName);
            var toggle = new CheckBox
            {
                Style = (Style)FindResource("Toggle"), HorizontalAlignment = HorizontalAlignment.Right,
                IsChecked = get(_settings.OptionsFor(id)),
            };
            toggle.Click += (_, _) => _settings.SetMonitorOptions(with(_settings.OptionsFor(id), toggle.IsChecked == true));

            var row = new Grid { Style = (Style)FindResource("Row") };
            row.Children.Add(label);
            row.Children.Add(toggle);
            host.Children.Add(row);
        }
    }
}
