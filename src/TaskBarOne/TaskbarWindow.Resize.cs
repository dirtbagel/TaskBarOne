using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using TaskBarOne.Display;
using TaskBarOne.Settings;

namespace TaskBarOne;

/// <summary>Drag the top edge of the bar (or of the dock's app pill) to resize it, like the macOS dock.</summary>
public partial class TaskbarWindow
{
    public const double MinBarSize = 0.75, MaxBarSize = 1.5;
    private const double GripDips = 4; // design DIPs from the top that count as the edge

    private bool _resizing;
    private double _resizeStartY, _resizeStartSize;

    private FrameworkElement ResizeTarget => IsDock ? TaskPill : Root;

    private void InitResizeGrip()
    {
        var target = ResizeTarget;
        target.PreviewMouseMove += Grip_MouseMove;
        target.PreviewMouseLeftButtonDown += Grip_MouseDown;
        target.PreviewMouseLeftButtonUp += Grip_MouseUp;
        target.LostMouseCapture += (_, _) => _resizing = false;
    }

    // The grip is the inner edge: the top of a bottom bar, the bottom of a top bar.
    private bool OnGrip(MouseEventArgs e)
    {
        double y = e.GetPosition(ResizeTarget).Y;
        return IsTop ? y > ResizeTarget.ActualHeight - GripDips : y < GripDips;
    }

    private double CursorScreenY(MouseEventArgs e) => PointToScreen(e.GetPosition(this)).Y;

    private void Grip_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (!OnGrip(e)) return;
        _resizing = true;
        _resizeStartY = CursorScreenY(e);
        _resizeStartSize = AppSettings.Current.BarSize;
        HidePreviews();
        ResizeTarget.CaptureMouse();
        e.Handled = true;
    }

    private void Grip_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_resizing)
        {
            ResizeTarget.Cursor = OnGrip(e) ? Cursors.SizeNS : null;
            return;
        }

        // Screen coordinates, since the bar itself moves under the cursor as it grows.
        double startHeight = ContentHeight * _monitorScale * _resizeStartSize * VisualTreeHelper.GetDpi(this).DpiScaleY;
        double grown = (_resizeStartY - CursorScreenY(e)) * (IsTop ? -1 : 1);
        double size = _resizeStartSize * (1 + grown / startHeight);
        AppSettings.Current.BarSize = Math.Round(Math.Clamp(size, MinBarSize, MaxBarSize), 2);
        e.Handled = true;
    }

    private void Grip_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_resizing) return;
        _resizing = false;
        ResizeTarget.ReleaseMouseCapture();
        e.Handled = true;
    }
}
