using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TaskBarOne.Tasks;

/// <summary>
/// An icon drawn pixel for pixel. The bar is laid out at a design size and scaled as one (taskbar size, matching
/// physical size), so a plain Image drew a 32 px app icon at, say, 28.8 device pixels, resampled and between
/// pixels: soft. This resamples the icon once, carefully, to the whole number of device pixels it covers, and draws
/// that 1:1. Draw it with nearest-neighbour scaling at rest (set on an ancestor) so it lands crisp wherever it sits;
/// switch to smooth scaling while a transform (magnification) grows it.
/// </summary>
public sealed class CrispIcon : FrameworkElement
{
    public static readonly DependencyProperty SourceProperty = DependencyProperty.Register(
        nameof(Source), typeof(ImageSource), typeof(CrispIcon),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// The scale the bar applies to its content (its LayoutTransform), set once on the bar's root and inherited.
    /// Read from here rather than from the visual tree, so a passing animation (an icon growing in from nothing)
    /// can't make the icon render at its momentary size.
    /// </summary>
    public static readonly DependencyProperty ContentScaleProperty = DependencyProperty.RegisterAttached(
        "ContentScale", typeof(double), typeof(CrispIcon),
        new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public static void SetContentScale(DependencyObject element, double value) => element.SetValue(ContentScaleProperty, value);
    public static double GetContentScale(DependencyObject element) => (double)element.GetValue(ContentScaleProperty);

    public ImageSource? Source
    {
        get => (ImageSource?)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        if (Source is not { } source || ActualWidth <= 0 || ActualHeight <= 0) return;

        double deviceScale = VisualTreeHelper.GetDpi(this).DpiScaleX * GetContentScale(this);
        int px = PixelGrid.Icon(Math.Min(ActualWidth, ActualHeight), deviceScale);
        double size = px / deviceScale;
        var rect = new Rect((ActualWidth - size) / 2, (ActualHeight - size) / 2, size, size);

        dc.DrawImage(source is BitmapSource bitmap ? Resampled(bitmap, px) : source, rect);
    }

    // Resampled copies, per source and size. Icons change rarely, and the table lets a dropped icon's copies go.
    private static readonly ConditionalWeakTable<BitmapSource, Dictionary<int, BitmapSource>> Cache = new();

    /// <summary>Hands over the app's own artwork for one size of an icon, so that size isn't resampled from it.</summary>
    public static void Supply(BitmapSource icon, int px, BitmapSource exact) =>
        Cache.GetOrCreateValue(icon)[px] = Resampled(exact, px);

    private static BitmapSource Resampled(BitmapSource bitmap, int px)
    {
        if (bitmap.PixelWidth == px && bitmap.PixelHeight == px) return bitmap;

        var sizes = Cache.GetOrCreateValue(bitmap);
        if (sizes.TryGetValue(px, out var cached)) return cached;

        // Drawn once at high quality into exactly px × px (96 DPI, so one unit is one pixel).
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            double w = bitmap.PixelWidth, h = bitmap.PixelHeight, fit = px / Math.Max(w, h);
            dc.DrawImage(bitmap, new Rect((px - w * fit) / 2, (px - h * fit) / 2, w * fit, h * fit));
        }
        var target = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
        target.Render(visual);
        target.Freeze();

        sizes[px] = target;
        return target;
    }
}
