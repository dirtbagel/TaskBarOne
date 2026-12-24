using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TaskBarOne.Theme;

/// <summary>
/// What everything floating is made of: the dock, menus and pop-ups. A Border with one soft, even shadow around it, drawn
/// as a few thin outlines rather than a blur effect, which would redraw everything inside through a bitmap: slower, and
/// text comes out soft. Nothing is drawn underneath, so a see-through dock isn't darkened by its own shadow.
/// </summary>
public class Surface : Border
{
    public static readonly DependencyProperty ShadowReachProperty = DependencyProperty.Register(
        nameof(ShadowReach), typeof(double), typeof(Surface), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>How far the shadow spreads, in DIPs; 0 for none. Leave at least this much room around the surface.</summary>
    public double ShadowReach
    {
        get => (double)GetValue(ShadowReachProperty);
        set => SetValue(ShadowReachProperty, value);
    }

    private const double Strength = 0.17; // right at the edge; it fades to nothing from there

    protected override void OnRender(DrawingContext dc)
    {
        int rings = (int)Math.Ceiling(ShadowReach);
        for (int i = 0; i < rings; i++)
        {
            double left = 1 - (i + 0.5) / ShadowReach;
            if (left <= 0) break;
            var pen = new Pen(ThemeResources.Brush(Color.FromArgb((byte)(255 * Strength * left * left), 0, 0, 0)), 1);
            pen.Freeze();
            double off = i + 0.5, radius = CornerRadius.TopLeft + off;
            dc.DrawRoundedRectangle(null, pen, new Rect(-off, -off, ActualWidth + 2 * off, ActualHeight + 2 * off), radius, radius);
        }
        base.OnRender(dc);
    }
}
