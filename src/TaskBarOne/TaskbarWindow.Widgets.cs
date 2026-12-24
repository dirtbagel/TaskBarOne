using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;
using TaskBarOne.Settings;
using TaskBarOne.Widgets;

namespace TaskBarOne;

/// <summary>
/// Widgets, on the main bar only: each sits after the app icons or before the tray, in the saved order.
/// They run only while the bar is on screen; a switched-off widget doesn't exist at all.
/// </summary>
public partial class TaskbarWindow
{
    private readonly Dictionary<string, (IWidget Widget, Border Host)> _widgets = [];
    private readonly DispatcherTimer _widgetFlyoutClose = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private string _widgetLayout = "";
    private bool _widgetsRunning;

    private void InitWidgets()
    {
        if (!_isPrimary) return;

        if (IsTop)
        {
            WidgetFlyout.Placement = PlacementMode.Bottom;
            WidgetFlyout.VerticalOffset = 4;
        }
        // The flyout stays while the cursor is on it, so it can hold controls.
        WidgetFlyoutBody.MouseEnter += (_, _) => _widgetFlyoutClose.Stop();
        WidgetFlyoutBody.MouseLeave += (_, _) => _widgetFlyoutClose.Start();
        _widgetFlyoutClose.Tick += (_, _) => CloseWidgetFlyout();

        Closed += (_, _) =>
        {
            foreach (var (widget, _) in _widgets.Values) widget.Dispose();
            _widgets.Clear();
            _widgetFlyoutClose.Stop();
        };
    }

    /// <summary>Creates, removes and arranges widgets to match the settings. Cheap when nothing changed.</summary>
    private void ApplyWidgets()
    {
        if (!_isPrimary) return;

        var shown = WidgetCatalog.Entries(AppSettings.Current).Where(e => e.Enabled).ToList();
        string layout = string.Join(",", shown.Select(e => $"{e.Id}:{e.Side}"));
        if (layout == _widgetLayout) return;
        _widgetLayout = layout;

        CloseWidgetFlyout();
        foreach (var id in _widgets.Keys.Where(id => !shown.Any(e => e.Id == id)).ToList())
        {
            _widgets[id].Widget.Dispose();
            _widgets.Remove(id);
        }

        AppWidgets.Children.Clear();
        TrayWidgets.Children.Clear();
        foreach (var entry in shown)
        {
            if (!_widgets.TryGetValue(entry.Id, out var pair))
            {
                var widget = WidgetCatalog.Find(entry.Id)!.Create();
                var host = new Border
                {
                    Style = (Style)FindResource("HoverTile"),
                    Margin = new Thickness(1, 6, 1, 6),
                    Child = widget.Tile,
                };
                // A widget can hide itself (nothing playing, say): its tile's visibility is the host's.
                host.SetBinding(VisibilityProperty, new System.Windows.Data.Binding(nameof(Visibility)) { Source = widget.Tile });
                host.MouseEnter += (_, _) => OpenWidgetFlyout(widget, host);
                host.MouseLeave += (_, _) => _widgetFlyoutClose.Start();
                _widgets[entry.Id] = pair = (widget, host);
                if (_widgetsRunning) widget.Start();
            }
            (entry.Side == WidgetSide.Apps ? AppWidgets : TrayWidgets).Children.Add(pair.Host);
        }

        UpdateWidgetsRunning();
    }

    /// <summary>Widgets work only while they can be seen: the bar is showing, and not behind a game.</summary>
    private void UpdateWidgetsRunning() => SetWidgetsRunning((!AutoHides || _shown) && (BehindApp is null || _upForStart));

    private void SetWidgetsRunning(bool on)
    {
        if (!_isPrimary || on == _widgetsRunning) return;
        _widgetsRunning = on;
        if (!on) CloseWidgetFlyout();
        foreach (var (widget, _) in _widgets.Values)
        {
            if (on) widget.Start();
            else widget.Stop();
        }
    }

    private void OpenWidgetFlyout(IWidget widget, FrameworkElement host)
    {
        _widgetFlyoutClose.Stop();
        if (widget.Details is null || host.Visibility != Visibility.Visible) return;
        HidePreviews();
        if (WidgetFlyoutBody.Child != widget.Details)
        {
            WidgetFlyoutBody.Child = null;
            WidgetFlyoutBody.Child = widget.Details;
        }
        WidgetFlyout.PlacementTarget = host;
        WidgetFlyout.IsOpen = true;
    }

    private void CloseWidgetFlyout()
    {
        _widgetFlyoutClose.Stop();
        if (!WidgetFlyout.IsOpen) return;
        WidgetFlyout.IsOpen = false;
        RestartHideTimer();
    }
}
