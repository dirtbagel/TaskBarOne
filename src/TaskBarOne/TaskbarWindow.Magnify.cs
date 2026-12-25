using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TaskBarOne.Display;
using TaskBarOne.Settings;
using TaskBarOne.Theme;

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
    private const double Tremor = 4;           // design DIPs the cursor can wander before the swell goes with it
    private const double MagnifySpread = 1.1;  // in tiles: how far the swell reaches either side

    private static bool Magnifies => AppSettings.Current.Magnify;

    /// <summary>Extra clear space on the dock pills' inner side, in design DIPs. The bar has no gaps to put it in.</summary>
    private double Headroom => HeadroomFor(CoversWindows);

    // Room above the dock for magnified icons, only where the window doesn't reserve space (it would reserve that too).
    private static double HeadroomFor(bool coversWindows) => IsDock && Magnifies && coversWindows ? MagnifyHeadroom : 0;

    // The swell itself follows the cursor closely, and comes and goes as a whole: with each icon chasing a size of its own,
    // coming in over the middle of the row made all of them leap.
    private double? _magnifyX;                 // cursor x over the app icons, or null when away
    private double _heldX;                     // the same without the tremor of the hand on the mouse
    private Follower _swellX = new(quickness: 70); // where the swell is, a hair behind that
    private Follower _swell = new(quickness: 24); // how much of it there is, 0 to 1
    private bool _swellRests;                  // it's fully there, and still
    private bool _magnifying;                  // some icon is grown, or about to be

    private void InitMagnify()
    {
        if (!Magnifies) return;
        TaskPill.MouseMove += (_, e) => SetMagnifyTarget(e.GetPosition(TaskArea).X);
        TaskPill.MouseLeave += (_, _) => SetMagnifyTarget(null);
        Closed += (_, _) =>
        {
            Theme.Frames.Stop(OnMagnifyFrame);
            _magnifying = false;
            _overflow?.Close();
        };
    }

    private void SetMagnifyTarget(double? x)
    {
        _magnifyX = _resizing ? null : x;
        if (_magnifyX is null && !_magnifying) return;
        // At rest, and only the hand trembled: there's nothing to work out again.
        if (_swellRests && _magnifyX is double near && Curves.Towed(_heldX, near, Tremor) == _heldX) return;
        _swellRests = false;
        if (!_magnifying && _magnifyX is double entry) _swellX.Put(_heldX = entry); // it rises where the cursor came in
        _magnifying = true;
        Theme.Frames.Start(OnMagnifyFrame);
    }

    // Room above an icon inside the window, in design DIPs. Only growth past it needs the overflow strip.
    private double RoomInWindow =>
        (IsDock ? InnerGap : 0) + (ContentHeight - AppSettings.Current.IconMetrics.Icon) / 2;

    // A dock that reserves space has no headroom, so icons grow past its window into an overflow strip.
    private bool UsesOverflow => Magnifies && Headroom == 0;

    private MagnifyOverflow? _overflow;
    private bool _overflowing;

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
    private void PlaceOverflow(bool on, double amount)
    {
        if (!on || Handle == IntPtr.Zero || TaskArea.ActualWidth == 0)
        {
            _overflow?.Hide();
            return;
        }

        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX, scale = _appliedScale;
        // Design DIPs either side, for the end icons, their glow and the most the row can spread. Not what it's spread now:
        // the strip would be resized all the time, a step apart from the icons in it.
        double pad = 16 + 2.2 * (amount - 1) * AppSettings.Current.IconMetrics.Icon;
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

        // The pill's edges are on whole pixels, so less than half of one shows nothing but costs laying out and drawing all of
        // it again, which is most of the work while the cursor goes along the row.
        if (Math.Abs(total - _spread) < 0.5 && (total > 0 || _spread == 0)) return;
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

    private void OnMagnifyFrame(double ms)
    {
        bool settled = _swell.Step(_magnifyX is null ? 0 : 1, ms);
        if (_magnifyX is double cursor)
        {
            // Each pixel of the mouse changes the size and place of every icon near it. A hand is never quite still, and
            // without this the whole row trembled along with it.
            _heldX = Curves.Towed(_heldX, cursor, Tremor);
            settled &= _swellX.Step(_heldX, ms);
        }

        double amount = Math.Clamp(AppSettings.Current.MagnifyAmount, 1, MaxMagnify);
        double room = RoomInWindow - 3; // a little early, for the glow around the icon
        bool overflows = false;
        var tiles = _tiles;
        tiles.Clear();

        foreach (var (icon, container) in MagnifiedIcons())
        {
            // Each icon gets its own transforms; the template's is shared and read-only.
            if (icon.RenderTransform is not ScaleTransform scale || scale.IsFrozen)
                icon.RenderTransform = scale = new ScaleTransform();
            if (container.RenderTransform is not TranslateTransform shift || shift.IsFrozen)
                container.RenderTransform = shift = new TranslateTransform();

            double target = 1; // of its own size
            if (container.ActualWidth > 0)
            {
                // Measured where the tile sits in the layout, not where the spread has moved it, or it would chase the cursor.
                double centre = PlaceInRow(container) + container.ActualWidth / 2;
                double d = (_swellX.Value - centre) / container.ActualWidth / MagnifySpread;
                target = 1 + (amount - 1) * _swell.Value * Math.Exp(-d * d);
            }

            if (target != scale.ScaleX) scale.ScaleX = scale.ScaleY = target;

            // Icons draw pixel for pixel at rest (nearest-neighbour keeps them crisp). While magnifying they're grown or
            // slid by fractions of a pixel, which nearest-neighbour turns into whole-pixel jumps (a shake), so every
            // icon draws smoothly until the whole row has settled.
            SetIconScaling(icon, BitmapScalingMode.HighQuality);
            overflows |= (target - 1) * icon.ActualHeight > room;
            tiles.Add((shift, (target - 1) * icon.ActualWidth));
        }

        Spread(tiles);

        // The strip is a second window to repaint, so it shows only when needed. Once it does, it stays until the swell is
        // gone: an icon at the edge of needing it would make it come and go.
        bool over = settled && _magnifyX is null;
        _overflowing = !over && (_overflowing || overflows);
        if (UsesOverflow) PlaceOverflow(_overflowing, amount);

        if (!settled) return;
        Theme.Frames.Stop(OnMagnifyFrame); // until the cursor moves again
        _swellRests = _magnifyX is not null;
        if (_magnifyX is null)
        {
            _magnifying = false;
            // Back at rest: every icon at 1× and unshifted, so pixel-for-pixel drawing is crisp again.
            foreach (var (icon, _) in MagnifiedIcons()) SetIconScaling(icon, BitmapScalingMode.NearestNeighbor);
        }
    }

    private readonly List<(TranslateTransform Shift, double Extra)> _tiles = []; // kept, since it's filled on every frame

    // Where the layout puts a tile, along the row. WPF's own way of asking makes several objects each time, and with every
    // icon on every frame that soon has the memory tidied up in the middle of a movement.
    private double PlaceInRow(Visual tile)
    {
        double x = 0;
        for (var at = tile; at is not null && at != TaskArea; at = VisualTreeHelper.GetParent(at) as Visual) x += VisualTreeHelper.GetOffset(at).X;
        return x;
    }

    private static void SetIconScaling(FrameworkElement icon, BitmapScalingMode mode)
    {
        if (RenderOptions.GetBitmapScalingMode(icon) != mode) RenderOptions.SetBitmapScalingMode(icon, mode);
        if (icon is Tasks.StartMark mark) mark.Moving = mode == BitmapScalingMode.HighQuality;
    }
}
