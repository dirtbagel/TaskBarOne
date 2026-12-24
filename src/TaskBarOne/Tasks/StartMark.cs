using System.Windows;
using System.Windows.Media;

namespace TaskBarOne.Tasks;

/// <summary>
/// The four squares of the Start button, drawn on whole device pixels: equal squares, an even gap, every edge crisp.
/// As scaled artwork some edges fell between pixels and blurred while others didn't.
/// </summary>
public sealed class StartMark : FrameworkElement
{
    public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
        nameof(Fill), typeof(Brush), typeof(StartMark), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush? Fill
    {
        get => (Brush?)GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    private bool _moving;

    /// <summary>While magnified, edges may fall between pixels: snapped, a slowly growing logo would tremble.</summary>
    public bool Moving
    {
        get => _moving;
        set
        {
            if (_moving == value) return;
            _moving = value;
            InvalidateVisual();
        }
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        double deviceScale = VisualTreeHelper.GetDpi(this).DpiScaleX * CrispIcon.GetContentScale(this);
        var (square, gap) = PixelGrid.StartMark(Math.Min(ActualWidth, ActualHeight), deviceScale);
        double s = square / deviceScale, g = gap / deviceScale, size = 2 * s + g;
        double left = (ActualWidth - size) / 2, top = (ActualHeight - size) / 2, radius = s / 9;

        if (!_moving)
        {
            dc.PushGuidelineSet(new GuidelineSet([left, left + s, left + s + g, left + size], [top, top + s, top + s + g, top + size]));
        }
        foreach (double x in new[] { left, left + s + g })
            foreach (double y in new[] { top, top + s + g })
                dc.DrawRoundedRectangle(Fill, null, new Rect(x, y, s, s), radius, radius);
        if (!_moving) dc.Pop();
    }
}
