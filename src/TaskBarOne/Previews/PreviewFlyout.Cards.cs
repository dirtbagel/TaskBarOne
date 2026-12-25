using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using ManagedShell.WindowsTasks;
using TaskBarOne.Display;
using TaskBarOne.WindowMotion;

namespace TaskBarOne.Previews;

// What a card does: a click brings its window up, resting on it shows the window at full size where it is, the middle
// button closes it, and dragging it to another monitor moves the window there.
public partial class PreviewFlyout
{
    private readonly DispatcherTimer _peekDelay = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private readonly DispatcherTimer _peekEnd = new() { Interval = TimeSpan.FromMilliseconds(80) };
    private ApplicationWindow? _peekNext;
    private WindowPeek? _peek;

    private void InitCards()
    {
        _peekDelay.Tick += (_, _) =>
        {
            _peekDelay.Stop();
            if (_peekNext is { } window && !IsDragging) Peek(window);
        };
        _peekEnd.Tick += (_, _) => EndPeek();
    }

    private static ApplicationWindow? WindowOf(object sender) =>
        ((sender as FrameworkElement)?.DataContext as PreviewCard)?.Window;

    // ---- Peeking ----

    private void Card_Enter(object sender, MouseEventArgs e)
    {
        if (IsDragging || WindowOf(sender) is not { } window) return;
        _peekEnd.Stop();
        _peekNext = window;
        // Once one is shown, the next follows the cursor without another wait.
        if (_peek is not null) Peek(window);
        else
        {
            _peekDelay.Stop();
            _peekDelay.Start();
        }
    }

    // A moment's grace, for the gap between two cards.
    private void Card_Leave(object sender, MouseEventArgs e)
    {
        _peekDelay.Stop();
        _peekNext = null;
        if (_peek is not null) _peekEnd.Start();
    }

    private void Peek(ApplicationWindow window)
    {
        if (_peek?.Window == window.Handle || !IsVisible) return;
        var before = _peek;
        // Below the bar, so also below this.
        IntPtr bar = _anchor is not null && PresentationSource.FromVisual(_anchor) is HwndSource source ? source.Handle : _hwnd;
        _peek = WindowPeek.At(window.Handle, bar);
        before?.Leave();
    }

    private void EndPeek()
    {
        _peekDelay.Stop();
        _peekEnd.Stop();
        _peekNext = null;
        _peek?.Leave();
        _peek = null;
    }

    // ---- Clicks ----

    private void Card_Click(object sender, MouseButtonEventArgs e)
    {
        if (IsDragging)
        {
            EndCardDrag(true);
            return;
        }
        if (!_pressed || sender is not FrameworkElement card) return;
        _pressed = false;
        Mouse.Capture(null);
        // Let go beside the card isn't a click on it.
        if (!new Rect(card.RenderSize).Contains(e.GetPosition(card)) || WindowOf(sender) is not { } window) return;
        // While it's being peeked at, it's all there to see already: the window comes up behind that.
        if (_peek?.Window == window.Handle) window.BringToFront();
        else WindowSwitch.To(window);
        HideNow();
    }

    private void Card_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Middle || IsDragging) return;
        e.Handled = true;
        CloseWindow(sender);
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        CloseWindow(sender);
    }

    private void CloseWindow(object sender)
    {
        EndPeek(); // it may ask whether to save, which has to be seen
        WindowOf(sender)?.Close();
    }

    // ---- Dragging a window to another monitor ----

    private const double CopyWidth = 260, CopyHeight = 170;

    private CardDrag? _cardDrag;
    private bool _pressed;
    private Point _pressedAt;

    private sealed record CardDrag(ApplicationWindow Window, UIElement Card, LiveCopy Copy);

    /// <summary>A window is being dragged out: the previews stay up meanwhile.</summary>
    public bool IsDragging => _cardDrag is not null;

    public event EventHandler? DragEnded;

    private void Card_Press(object sender, MouseButtonEventArgs e)
    {
        // The card has the mouse until it's let go, so a quick pull out of the previews isn't lost.
        _pressed = Mouse.Capture((UIElement)sender);
        _pressedAt = e.GetPosition(this);
    }

    private void Card_Move(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _pressed = false;
            return;
        }
        if (IsDragging)
        {
            MoveCopy();
            return;
        }
        if (!_pressed || GetSystemMetrics(SM_CMONITORS) < 2 || WindowOf(sender) is not { } window || sender is not UIElement card) return;
        var gone = e.GetPosition(this) - _pressedAt;
        if (Math.Abs(gone.X) < 2 * SystemParameters.MinimumHorizontalDragDistance && Math.Abs(gone.Y) < 2 * SystemParameters.MinimumVerticalDragDistance) return;

        _pressed = false;
        EndPeek();
        if (LiveCopy.Of(window.Handle, rounded: true) is not { } copy)
        {
            Mouse.Capture(null);
            return;
        }
        _cardDrag = new CardDrag(window, card, copy);
        MoveCopy();
    }

    // The window itself, small, under the cursor. On another monitor, where letting go does something, it's larger and solid.
    private void MoveCopy()
    {
        if (_cardDrag is not { } drag || !GetCursorPos(out var at)) return;
        IntPtr monitor = WindowMover.MonitorAt(at.X, at.Y);
        bool lands = monitor != WindowMover.MonitorOf(drag.Window.Handle);
        double scale = MonitorMetrics.DpiScale(monitor) * (lands ? 1.2 : 1);
        var (w, h) = drag.Copy.Size;
        double fit = Math.Min(CopyWidth * scale / w, CopyHeight * scale / h);
        int width = (int)(w * fit), height = (int)(h * fit);
        drag.Copy.Place(at.X - width / 2, at.Y - height / 2, width, height, HWND_TOPMOST, lands ? (byte)255 : (byte)205);
    }

    private void Card_LostCapture(object sender, MouseEventArgs e)
    {
        _pressed = false;
        if (_cardDrag is { } drag && drag.Card == sender) EndCardDrag(false);
    }

    private void EndCardDrag(bool drop)
    {
        if (_cardDrag is not { } drag) return;
        _cardDrag = null; // first: letting go of the mouse comes back here
        if (Mouse.Captured == drag.Card) Mouse.Capture(null);
        drag.Copy.Dispose();
        if (drop && GetCursorPos(out var at))
        {
            IntPtr hwnd = drag.Window.Handle, monitor = WindowMover.MonitorAt(at.X, at.Y);
            // Off this thread: a window that's busy answers in its own time, and the bar shouldn't wait for it.
            Task.Run(() => WindowMover.Send(hwnd, monitor));
        }
        DragEnded?.Invoke(this, EventArgs.Empty);
    }

    private const int SM_CMONITORS = 80;
    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
}
