using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using TaskBarOne.Previews;
using TaskBarOne.Tasks;

namespace TaskBarOne;

// Hover an open app's icon to see live previews of its windows, or a closed one's to see its name.
public partial class TaskbarWindow
{
    private PreviewFlyout? _previews;
    private readonly DispatcherTimer _previewShowDelay = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private readonly DispatcherTimer _previewHideDelay = new() { Interval = TimeSpan.FromMilliseconds(300) };
    private (BarItem Item, FrameworkElement Anchor)? _hovered;

    private void InitPreviews()
    {
        _previewShowDelay.Tick += (_, _) =>
        {
            _previewShowDelay.Stop();
            if (_hovered is { } h) Previews.ShowFor(h.Item, h.Anchor, NameClearance);
        };
        _previewHideDelay.Tick += (_, _) =>
        {
            _previewHideDelay.Stop();
            if (_previews?.IsDragging != true) HidePreviews(); // it stays while one of its windows is dragged off
        };
        // A pending show firing after the bar closed (rebuilt by a settings or display change) would show a closed
        // window, which throws and took the whole bar down.
        Closed += (_, _) =>
        {
            _previewShowDelay.Stop();
            _previewHideDelay.Stop();
            _hovered = null;
            _previews?.Close();
        };
    }

    private PreviewFlyout Previews
    {
        get
        {
            if (_previews is null)
            {
                _previews = new PreviewFlyout();
                _previews.MouseEnter += (_, _) => _previewHideDelay.Stop();
                _previews.MouseLeave += (_, _) => _previewHideDelay.Start();
                _previews.DragEnded += (_, _) => _previewHideDelay.Start();
            }
            return _previews;
        }
    }

    // How far a fully magnified icon reaches past its tile, in DIPs on screen.
    private double NameClearance
    {
        get
        {
            if (!Magnifies) return 0;
            double icon = Settings.AppSettings.Current.IconMetrics.Icon;
            double amount = Math.Clamp(Settings.AppSettings.Current.MagnifyAmount, 1, MaxMagnify);
            return Math.Max(0, icon * (amount - 1) - (ContentHeight - icon) / 2) * _appliedScale;
        }
    }

    private void Task_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is not FrameworkElement anchor || ItemOf(sender) is not { IsGap: false } item || _drag is not null) return;
        _hovered = (item, anchor);
        _previewHideDelay.Stop();

        // Already showing previews: switch straight to this app, like the stock taskbar.
        if (_previews?.IsVisible == true) Previews.ShowFor(item, anchor, NameClearance);
        else _previewShowDelay.Start();
    }

    private void Task_MouseLeave(object sender, MouseEventArgs e)
    {
        _hovered = null;
        _previewShowDelay.Stop();
        if (_previews?.IsVisible == true) _previewHideDelay.Start();
    }

    private void HidePreviews()
    {
        _previewShowDelay.Stop();
        _previewHideDelay.Stop();
        if (_previews?.IsVisible == true) _previews.HideNow();
    }
}
