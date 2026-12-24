using System.Windows;
using System.Windows.Media;
using TaskBarOne.Backdrop;

namespace TaskBarOne;

/// <summary>Bar style: the fill behind the content, and Windows' blur for the frosted style.</summary>
public partial class TaskbarWindow
{
    private bool _blurOn;
    private bool _wantsBlur;
    private readonly BlurHost?[] _blurHosts = new BlurHost?[2]; // one per pill
    private (int, int, int, int)[] _blurRects = [];
    private double[] _blurRadii = [];
    private byte _blurAlpha;

    private void InitBackdrop()
    {
        SourceInitialized += (_, _) => UpdateBlur();
        // The pills move as apps open and close; the blur has to follow them.
        LayoutUpdated += (_, _) =>
        {
            if (_blurOn && UsesBlurHosts) ClipBlur();
        };
        Closed += (_, _) =>
        {
            TrackBlur(false);
            foreach (var host in _blurHosts) host?.Dispose();
        };
    }

    private void ApplyBackdrop()
    {
        var backdrop = BarBackdrop.From(Settings.AppSettings.Current);
        if (IsDock)
        {
            TaskPill.Background = backdrop.Fill;
            StatusPill.Background = backdrop.Fill;
        }
        else
        {
            LayoutGrid.Background = backdrop.Fill;
            // Hit-testable, so the cursor stays "over the icons" in the gaps between them and magnify doesn't drop.
            TaskPill.Background = Brushes.Transparent;
        }
        // The auto-hide clock pill floats alone over windows, so it stays nearly opaque, in the bar's colour.
        var tint = BarBackdrop.ParseTint(Settings.AppSettings.Current.TintColor);
        var pill = new SolidColorBrush(Color.FromArgb(0xE6, tint.R, tint.G, tint.B));
        pill.Freeze();
        ClockPill.Background = pill;

        _wantsBlur = backdrop.BlursBehind;
        UpdateBlur();
    }

    // The fixed bar blurs its own window; anything that moves or has gaps needs blur windows that can follow it.
    private bool UsesBlurHosts => IsDock || AutoHides;

    /// <summary>
    /// The fixed full-width bar blurs itself. Otherwise the blur lives in separate windows beneath the pills (or
    /// the auto-hiding bar), shown whenever they are, and tracked frame by frame while they animate.
    /// </summary>
    private void UpdateBlur()
    {
        if (Handle == IntPtr.Zero) return;

        bool on = _wantsBlur && LayoutGrid.Visibility == Visibility.Visible;
        if (on == _blurOn) return;
        _blurOn = on;

        if (!UsesBlurHosts)
        {
            BlurBehind.Set(Handle, on);
        }
        else if (on)
        {
            _blurRects = [];
            ClipBlur();
        }
        else
        {
            foreach (var host in _blurHosts) host?.Hide();
        }
    }

    // Called when the bar moves or changes z-order (fullscreen apps), so the blur stays glued beneath it.
    private void FollowBlur()
    {
        foreach (var host in _blurHosts) host?.Follow(Handle);
    }

    private bool _trackingBlur;

    /// <summary>While the dock animates, move, size and fade the blur with the pills on every frame.</summary>
    private void TrackBlur(bool on)
    {
        if (on == _trackingBlur) return;
        _trackingBlur = on;
        if (on) CompositionTarget.Rendering += OnBlurFrame;
        else CompositionTarget.Rendering -= OnBlurFrame;
    }

    private void OnBlurFrame(object? sender, EventArgs e)
    {
        if (_blurOn && UsesBlurHosts) ClipBlur();
    }

    // The corners of a blur window that can't follow the pill's own: Windows rounds it by a fixed 8 px (scaled by DPI).
    private const double BlurHostRadius = 8;

    private void ClipBlur()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var pills = Sliders;
        var rects = new (int, int, int, int)[pills.Length];
        var radii = new double[pills.Length];
        for (int i = 0; i < pills.Length; i++)
        {
            var pill = pills[i];
            if (!pill.IsVisible || pill.ActualHeight == 0) continue;
            var b = pill.TransformToAncestor(this).TransformBounds(new Rect(pill.RenderSize));

            // A blur that can't follow the pill's corners is inset just enough to keep its own inside them, which leaves a
            // thin band without blur: wider for a rounder pill. The radius drawn is capped at half the height.
            double pillRadius = Math.Min(DockCornerRadius * b.Height / pill.ActualHeight, b.Height / 2) * dpi.DpiScaleX;
            double hostRadius = BlurHostRadius * dpi.DpiScaleX;
            var host = _blurHosts[i] ??= new BlurHost(rounded: IsDock);
            int inset = !IsDock || host.FitsAnyCorner ? 0 : Math.Max(1, (int)Math.Ceiling((pillRadius - hostRadius) * (1 - 1 / Math.Sqrt(2))));

            radii[i] = pillRadius;
            rects[i] = ((int)Math.Round(b.Left * dpi.DpiScaleX) + inset, (int)Math.Round(b.Top * dpi.DpiScaleY) + inset,
                        (int)Math.Round(b.Right * dpi.DpiScaleX) - inset, (int)Math.Round(b.Bottom * dpi.DpiScaleY) - inset);
        }

        byte alpha = (byte)Math.Round(Math.Clamp(LayoutGrid.Opacity, 0, 1) * 255);
        if (rects.SequenceEqual(_blurRects) && radii.SequenceEqual(_blurRadii) && alpha == _blurAlpha) return;
        _blurRects = rects;
        _blurRadii = radii;
        _blurAlpha = alpha;
        for (int i = 0; i < rects.Length; i++)
        {
            if (rects[i] == default) _blurHosts[i]?.Hide();
            else _blurHosts[i]!.Show(Handle, rects[i], radii[i], alpha);
        }
    }
}
