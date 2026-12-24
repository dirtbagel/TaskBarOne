using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TaskBarOne.Theme;

namespace TaskBarOne.Tasks;

/// <summary>An app group's picture: its first few apps, small, on a plate.</summary>
internal static class FolderIcon
{
    /// <param name="px">The size it's shown at, in device pixels. Everything in it lands on whole ones.</param>
    public static ImageSource Draw(IReadOnlyList<ImageSource?> icons, int px)
    {
        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (var dc = visual.RenderOpen())
        {
            byte ink = ThemeResources.IsLight ? (byte)0 : (byte)255;
            var plate = ThemeResources.Brush(Color.FromArgb(ThemeResources.IsLight ? (byte)0x1C : (byte)0x2A, ink, ink, ink));
            var edge = new Pen(ThemeResources.Brush(Color.FromArgb(0x24, ink, ink, ink)), 1);
            double round = Math.Round(px * 0.24);
            dc.DrawRoundedRectangle(plate, edge, new Rect(0.5, 0.5, px - 1, px - 1), round, round);

            int margin = Math.Max(2, (int)Math.Round(px * 0.12)), gap = Math.Max(1, (int)Math.Round(px * 0.06));
            int small = (px - 2 * margin - gap) / 2;
            int far = px - margin - small;
            // Two sit corner to corner, which leaves neither row empty.
            var places = icons.Count == 2 ? new[] { (margin, margin), (far, far) }
                : [(margin, margin), (far, margin), (margin, far), (far, far)];
            for (int i = 0; i < Math.Min(icons.Count, places.Length); i++)
                if (icons[i] is { } icon) dc.DrawImage(icon, new Rect(places[i].Item1, places[i].Item2, small, small));
        }
        var picture = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        return picture;
    }
}
