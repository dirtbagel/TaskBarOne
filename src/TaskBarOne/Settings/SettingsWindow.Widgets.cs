using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TaskBarOne.Widgets;

namespace TaskBarOne.Settings;

/// <summary>The Widgets page: a row per widget with ↑/↓ for the order, Apps or Tray, and on/off.</summary>
public partial class SettingsWindow
{
    private void BuildWidgetList()
    {
        WidgetList.Children.Clear();
        var entries = WidgetCatalog.Entries(_settings);
        for (int i = 0; i < entries.Count; i++) WidgetList.Children.Add(WidgetRow(entries, i));
    }

    private SettingRow WidgetRow(List<WidgetEntry> entries, int index)
    {
        var entry = entries[index];
        var info = WidgetCatalog.Find(entry.Id)!;
        var controls = new StackPanel { Orientation = Orientation.Horizontal };

        var order = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0) };
        order.Children.Add(OrderButton("", "Move up", index > 0, () => Move(index, -1)));
        order.Children.Add(OrderButton("", "Move down", index < entries.Count - 1, () => Move(index, 1)));
        controls.Children.Add(order);

        var apps = new RadioButton { Content = "Apps", GroupName = "Side_" + entry.Id, Style = (Style)FindResource("Segment"), IsChecked = entry.Side == WidgetSide.Apps };
        var tray = new RadioButton { Content = "Tray", GroupName = "Side_" + entry.Id, Style = (Style)FindResource("Segment"), IsChecked = entry.Side == WidgetSide.Tray };
        apps.Checked += (_, _) => Change(entry.Id, e => e with { Side = WidgetSide.Apps });
        tray.Checked += (_, _) => Change(entry.Id, e => e with { Side = WidgetSide.Tray });
        var side = new Border
        {
            Style = (Style)FindResource("Segments"), Margin = new Thickness(0, 0, 14, 0),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { apps, tray } },
        };
        controls.Children.Add(side);

        var toggle = new CheckBox { Style = (Style)FindResource("Toggle"), IsChecked = entry.Enabled, VerticalAlignment = VerticalAlignment.Center };
        toggle.Click += (_, _) => Change(entry.Id, e => e with { Enabled = toggle.IsChecked == true });
        AutomationProperties.SetName(toggle, info.Name);
        controls.Children.Add(toggle);
        return new SettingRow { Title = info.Name, Hint = info.Description, Content = controls };
    }

    private Button OrderButton(string glyph, string tip, bool enabled, Action click)
    {
        var button = new Button
        {
            Style = (Style)FindResource("PushButton"),
            Background = Brushes.Transparent, BorderBrush = Brushes.Transparent,
            Padding = new Thickness(7, 8, 7, 8),
            ToolTip = tip,
            IsEnabled = enabled,
            Content = new TextBlock
            {
                Text = glyph, FontSize = 11, FontFamily = (FontFamily)Application.Current.FindResource("IconFont"),
            },
        };
        AutomationProperties.SetName(button, tip);
        button.Click += (_, _) => click();
        return button;
    }

    private void Change(string id, Func<WidgetEntry, WidgetEntry> change)
    {
        if (_loading) return;
        _settings.Widgets = WidgetCatalog.Entries(_settings).Select(e => e.Id == id ? change(e) : e).ToList();
    }

    private void Move(int index, int by)
    {
        var entries = WidgetCatalog.Entries(_settings);
        (entries[index], entries[index + by]) = (entries[index + by], entries[index]);
        _settings.Widgets = entries;
        BuildWidgetList();
    }

    // Apps the now-playing widget takes no notice of, chosen from the widget itself.
    private void BuildIgnoredList()
    {
        IgnoredList.Children.Clear();
        foreach (string app in _settings.IgnoredPlayers)
        {
            var undo = new Button { Content = "Stop ignoring", Style = (Style)FindResource("PushButton") };
            undo.Click += (_, _) => _settings.IgnoredPlayers = [.. _settings.IgnoredPlayers.Where(a => a != app)];
            IgnoredList.Children.Add(new SettingRow { Title = NowPlayingWidget.NameOf(app), Hint = "Ignored", Content = undo });
        }
        if (IgnoredList.Children.Count == 0)
            IgnoredList.Children.Add(new SettingRow { Title = "No apps are ignored", Hint = "Point at the widget and choose “Ignore this app” to skip one, such as a browser" });
    }

    private void PingHost_Commit(object sender, RoutedEventArgs e)
    {
        string host = PingHost.Text.Trim();
        if (host.Length == 0) PingHost.Text = host = "1.1.1.1";
        _settings.PingHost = host;
    }

    private void PingHost_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) PingHost_Commit(sender, e);
    }
}
