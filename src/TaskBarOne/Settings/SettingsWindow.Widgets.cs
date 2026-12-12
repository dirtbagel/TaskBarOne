using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using TaskBarOne.Widgets;

namespace TaskBarOne.Settings;

/// <summary>The Widgets page: a row per widget with ↑/↓ for the order, Apps or Tray, and on/off.</summary>
public partial class SettingsWindow
{
    private void BuildWidgetList()
    {
        WidgetList.Children.Clear();
        var entries = WidgetCatalog.Entries(_settings);
        for (int i = 0; i < entries.Count; i++)
        {
            if (i > 0) WidgetList.Children.Add(new Rectangle { Height = 1, Fill = new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(14, 0, 14, 0) });
            WidgetList.Children.Add(WidgetRow(entries, i));
        }
    }

    private Grid WidgetRow(List<WidgetEntry> entries, int index)
    {
        var entry = entries[index];
        var info = WidgetCatalog.Find(entry.Id)!;
        var row = new Grid { Style = (Style)FindResource("Row") };
        foreach (var width in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto, GridLength.Auto })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });

        row.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = info.Name },
                new TextBlock { Text = info.Description, FontSize = 11.5, Foreground = (Brush)FindResource("BarTextDim") },
            },
        });

        var order = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 8, 0) };
        order.Children.Add(OrderButton("", "Move up", index > 0, () => Move(index, -1)));
        order.Children.Add(OrderButton("", "Move down", index < entries.Count - 1, () => Move(index, 1)));
        Grid.SetColumn(order, 1);
        row.Children.Add(order);

        var apps = new RadioButton { Content = "Apps", GroupName = "Side_" + entry.Id, Style = (Style)FindResource("Segment"), IsChecked = entry.Side == WidgetSide.Apps };
        var tray = new RadioButton { Content = "Tray", GroupName = "Side_" + entry.Id, Style = (Style)FindResource("Segment"), IsChecked = entry.Side == WidgetSide.Tray };
        apps.Checked += (_, _) => Change(entry.Id, e => e with { Side = WidgetSide.Apps });
        tray.Checked += (_, _) => Change(entry.Id, e => e with { Side = WidgetSide.Tray });
        var side = new Border
        {
            Background = (Brush)FindResource("SegmentTrack"), CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { apps, tray } },
        };
        Grid.SetColumn(side, 2);
        row.Children.Add(side);

        var toggle = new CheckBox { Style = (Style)FindResource("Toggle"), IsChecked = entry.Enabled, VerticalAlignment = VerticalAlignment.Center };
        toggle.Click += (_, _) => Change(entry.Id, e => e with { Enabled = toggle.IsChecked == true });
        Grid.SetColumn(toggle, 3);
        row.Children.Add(toggle);
        return row;
    }

    private static Button OrderButton(string glyph, string tip, bool enabled, Action click)
    {
        var button = new Button
        {
            Style = (Style)Application.Current.FindResource("BarButton"),
            Padding = new Thickness(7, 5, 7, 5),
            ToolTip = tip,
            IsEnabled = enabled,
            Opacity = enabled ? 1 : 0.3,
            Content = new TextBlock
            {
                Text = glyph, FontSize = 11, FontFamily = (FontFamily)Application.Current.FindResource("IconFont"),
                Foreground = (Brush)Application.Current.FindResource("BarText"),
            },
        };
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
