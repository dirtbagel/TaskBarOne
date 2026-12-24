using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TaskBarOne.Display;
using TaskBarOne.Settings;

namespace TaskBarOne;

/// <summary>
/// macOS-style magnification, for the dock and the bar: icons near the cursor grow from their screen-edge side,
/// falling off smoothly with distance. An auto-hiding dock reserves no space, so its window simply gets clear
/// headroom for icons to grow into. A window that reserves space can't (maximised windows would stop short of
/// it), so the part of an icon that grows past it is drawn by an overflow window.
/// </summary>
public partial class TaskbarWindow
{
    private const double MagnifyHeadroom = 22; // design DIPs, enough for Large icons at 2×
    private const double MagnifySpread = 1.1;  // in tiles: how far the swell reaches either side
    private const double MagnifyEaseMs = 45;   // time constant: icons cover ~63% of the way to their target in this time

    private static bool Magnifies => AppSettings.Current.Magnify;

    /// <summary>Extra clear space on the dock pills' inner side, in design DIPs. The bar has no gaps to put it in.</summary>
    private double Headroom => HeadroomFor(CoversWindows);

    // Room above the dock for magnified icons, only where the window doesn't reserve space (it would reserve that too).
    private static double HeadroomFor(bool coversWindows) => IsDock && Magnifies && coversWindows ? MagnifyHeadroom : 0;

    private double? _magnifyX; // cursor x over the app icons, or null when away
    private bool _magnifying;

    private void InitMagnify()
    {
        if (!Magnifies) return;
        TaskPill.MouseMove += (_, e) => SetMagnifyTarget(e.GetPosition(TaskArea).X);
        TaskPill.MouseLeave += (_, _) => SetMagnifyTarget(null);
        Closed += (_, _) =>
        {
            if (_magnifying) CompositionTarget.Rendering -= OnMagnifyFrame;
            _magnifying = false;
            _overflow?.Close();
        };
    }

    private void SetMagnifyTarget(double? x)
    {
        _magnifyX = _resizing ? null : x;
        if (_magnifying) return;
        _magnifying = true;
        _lastMagnifyFrame = null;
        CompositionTarget.Rendering += OnMagnifyFrame;
    }

    private TimeSpan? _lastMagnifyFrame;

    // Room above an icon inside the window, in design DIPs. Only growth past it needs the overflow strip.
    private double RoomInWindow =>
        (IsDock ? InnerGap : 0) + (ContentHeight - AppSettings.Current.IconMetrics.Icon) / 2;

    // A dock that reserves space has no headroom, so icons grow past its window into an overflow strip.
    private bool UsesOverflow => Magnifies && Headroom == 0;

    private MagnifyOverflow? _overflow;

    // The most an icon can grow: the space on its inner side (window plus any overflow strip), over its height.
    private double MaxMagnify
    {
        get
        {
            double icon = AppSettings.Current.IconMetrics.Icon;
            double room = RoomInWindow + (UsesOverflow ? MagnifyHeadroom : 0);
            return 1 + room / icon;
        }
    }

    /// <summary>Shows the overflow strip just beyond the bar's inner edge, over the app icons, while any is grown.</summary>
    private void PlaceOverflow(bool on)
    {
        if (!on || Handle == IntPtr.Zero || TaskArea.ActualWidth == 0)
        {
            _overflow?.Hide();
            return;
        }

        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX, scale = _appliedScale;
        double pad = 16 + _spread; // design DIPs either side, for the end icons, their glow and the spread
        var origin = TaskArea.TransformToAncestor(this).Transform(new Point());
        int left = (int)Math.Floor((origin.X - pad * scale) * dpi);
        int width = (int)Math.Ceiling((TaskArea.ActualWidth + 2 * pad) * scale * dpi);
        int height = (int)Math.Round(MagnifyHeadroom * scale * dpi);
        int top = IsTop ? (int)Math.Round(ActualHeight * dpi) : -height;

        // The same strip in the icons' coordinates, from the rounded pixels so it lines up with the bar. A
        // VisualBrush keeps its visual's offset within the parent, so the strip is shifted by that too.
        var offset = VisualTreeHelper.GetOffset(TaskArea);
        var viewbox = new Rect((left / dpi - origin.X) / scale + offset.X, (top / dpi - origin.Y) / scale + offset.Y,
                               width / dpi / scale, height / dpi / scale);
        (_overflow ??= new MagnifyOverflow(TaskArea, Handle)).Place(Handle, left, top, width, height, viewbox, dpi);
    }

    private double _spread; // total extra width of the grown icons, in design DIPs

    /// <summary>
    /// Pushes the tiles apart by the width each grown icon gained, as macOS does, keeping the row's anchor side
    /// (its centre, or the left or right end) where it was. The dock's pill widens by the same amount on that
    /// basis, which leaves the tiles' layout positions unchanged.
    /// </summary>
    private void Spread(List<(TranslateTransform Shift, double Extra)> tiles)
    {
        double total = tiles.Sum(t => t.Extra);
        double anchor = TaskPill.HorizontalAlignment switch
        {
            HorizontalAlignment.Left => 0,
            HorizontalAlignment.Right => 1,
            _ => 0.5,
        };

        double before = 0;
        foreach (var (shift, extra) in tiles)
        {
            double x = before + extra / 2 - anchor * total;
            if (Math.Abs(shift.X - x) > 0.001) shift.X = x;
            before += extra;
        }

        if (Math.Abs(total - _spread) < 0.01) return;
        _spread = total;
        if (IsDock) TaskPill.Padding = new Thickness(2 + anchor * total, 0, 2 + (1 - anchor) * total, 0);
    }

    /// <summary>Start, each app, then each folder stack: the element that grows, and the tile it sits in.</summary>
    private IEnumerable<(FrameworkElement Icon, FrameworkElement Tile)> MagnifiedIcons()
    {
        yield return (StartIcon, StartButton);
        for (int i = 0; i < TaskList.Items.Count; i++)
        {
            if (TaskList.ItemContainerGenerator.ContainerFromIndex(i) is ContentPresenter container
                && container.ContentTemplate?.FindName("IconBox", container) is FrameworkElement icon)
                yield return (icon, container);
        }
        foreach (var stack in StackIcons()) yield return stack;
    }

    private void OnMagnifyFrame(object? sender, EventArgs e)
    {
        // Eased by elapsed time, not per frame, so a slow frame doesn't make the icons jump or lag.
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (_lastMagnifyFrame == now) return; // Rendering can fire more than once per frame
        double ms = _lastMagnifyFrame is { } last ? Math.Min((now - last).TotalMilliseconds, 50) : 16;
        _lastMagnifyFrame = now;
        double ease = 1 - Math.Exp(-ms / MagnifyEaseMs);

        double amount = Math.Clamp(AppSettings.Current.MagnifyAmount, 1, MaxMagnify);
        double room = RoomInWindow - 3; // a little early, for the glow around the icon
        bool settled = true, overflows = false;
        var tiles = new List<(TranslateTransform Shift, double Extra)>();

        foreach (var (icon, container) in MagnifiedIcons())
        {
            // Each icon gets its own transforms; the template's is shared and read-only.
            if (icon.RenderTransform is not ScaleTransform scale || scale.IsFrozen)
                icon.RenderTransform = scale = new ScaleTransform();
            if (container.RenderTransform is not TranslateTransform shift || shift.IsFrozen)
                container.RenderTransform = shift = new TranslateTransform();

            double target = 1;
            if (_magnifyX is double x && container.ActualWidth > 0)
            {
                // Measured where the tile sits in the layout, not where the spread has moved it, or it would chase the cursor.
                double centre = container.TranslatePoint(new Point(container.ActualWidth / 2, 0), TaskArea).X - shift.X;
                double d = (x - centre) / container.ActualWidth / MagnifySpread;
                target = 1 + (amount - 1) * Math.Exp(-d * d);
            }

            double next = scale.ScaleX + (target - scale.ScaleX) * ease;
            if (Math.Abs(target - next) < 0.003) next = target;
            else settled = false;
            if (next != scale.ScaleX) scale.ScaleX = scale.ScaleY = next;

            // Icons draw pixel for pixel at rest (nearest-neighbour keeps them crisp). While magnifying they're grown or
            // slid by fractions of a pixel, which nearest-neighbour turns into whole-pixel jumps (a shake), so every
            // icon draws smoothly until the whole row has settled.
            SetIconScaling(icon, BitmapScalingMode.HighQuality);
            overflows |= (next - 1) * icon.ActualHeight > room;
            tiles.Add((shift, (next - 1) * icon.ActualWidth));
        }

        Spread(tiles);

        // The strip is a second window to repaint, and can trail the bar by a frame, so it shows only when needed.
        if (UsesOverflow) PlaceOverflow(overflows);

        if (settled && _magnifyX is null)
        {
            _magnifying = false;
            CompositionTarget.Rendering -= OnMagnifyFrame;
            // Back at rest: every icon at 1× and unshifted, so pixel-for-pixel drawing is crisp again.
            foreach (var (icon, _) in MagnifiedIcons()) SetIconScaling(icon, BitmapScalingMode.NearestNeighbor);
        }
    }

    private static void SetIconScaling(FrameworkElement icon, BitmapScalingMode mode)
    {
        if (RenderOptions.GetBitmapScalingMode(icon) != mode) RenderOptions.SetBitmapScalingMode(icon, mode);
        if (icon is Tasks.StartMark mark) mark.Moving = mode == BitmapScalingMode.HighQuality;
    }
}
