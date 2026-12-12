using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using TaskBarOne.Previews;
using TaskBarOne.Tasks;

namespace TaskBarOne;

// Hover an open app's icon to see live previews of its windows.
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
            if (_hovered is { } h && h.Item.IsRunning) Previews.ShowFor(h.Item, h.Anchor);
        };
        _previewHideDelay.Tick += (_, _) =>
        {
            _previewHideDelay.Stop();
            HidePreviews();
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
            }
            return _previews;
        }
    }

    private void Task_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is not FrameworkElement anchor || ItemOf(sender) is not { } item) return;
        _hovered = (item, anchor);
        _previewHideDelay.Stop();

        if (!item.IsRunning)
        {
            HidePreviews();
            return;
        }

        // Already showing previews: switch straight to this app, like the stock taskbar.
        if (_previews?.IsVisible == true) Previews.ShowFor(item, anchor);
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
