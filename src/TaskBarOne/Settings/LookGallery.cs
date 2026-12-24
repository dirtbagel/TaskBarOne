using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TaskBarOne.Theme;

namespace TaskBarOne.Settings;

/// <summary>The looks to pick from, each shown as a little screen with the bar on it.</summary>
public class LookGallery : UniformGrid
{
    private readonly string _group = "Look" + Guid.NewGuid();

    public LookGallery()
    {
        Columns = 3;
        Margin = new Thickness(-5);
        foreach (var look in Look.All)
        {
            var card = new RadioButton { Tag = look, GroupName = _group, Content = new LookPicture(look) };
            card.SetResourceReference(StyleProperty, "LookCard");
            AutomationProperties.SetName(card, look.Name);
            card.Click += (_, _) => look.Apply(AppSettings.Current);
            Children.Add(card);
        }
        ShowChosen();
        // Taken off again when the window closes: the settings outlive it.
        Loaded += (_, _) =>
        {
            AppSettings.Current.PropertyChanged -= OnSettingChanged;
            AppSettings.Current.PropertyChanged += OnSettingChanged;
        };
        Unloaded += (_, _) => AppSettings.Current.PropertyChanged -= OnSettingChanged;
    }

    private void OnSettingChanged(object? sender, PropertyChangedEventArgs e)
    {
        ShowChosen();
        if (e.PropertyName is not (nameof(AppSettings.Layout) or nameof(AppSettings.Position) or nameof(AppSettings.Indicator))) return;
        foreach (RadioButton card in Children) ((LookPicture)card.Content).InvalidateVisual();
    }

    // None, once a colour or the opacity has been changed by hand.
    private void ShowChosen()
    {
        foreach (RadioButton card in Children) card.IsChecked = ((Look)card.Tag).IsOn(AppSettings.Current);
    }
}

/// <summary>A drawing of a screen with the bar in one look, in the layout and at the edge chosen now.</summary>
internal sealed class LookPicture(Look look) : FrameworkElement
{
    // A few app-like colours, so the picture shows how icons sit on the bar.
    private static readonly Color[] Apps = [Color.FromRgb(0x4C, 0xA8, 0xFF), Color.FromRgb(0xFF, 0x8A, 0x3D), Color.FromRgb(0x2F, 0xC2, 0x6E), Color.FromRgb(0xF0, 0x5A, 0x7E)];

    protected override Size MeasureOverride(Size room) => new(double.IsInfinity(room.Width) ? 160 : room.Width, 92);

    protected override void OnRender(DrawingContext dc)
    {
        var settings = AppSettings.Current;
        bool dock = settings.Layout == LayoutOption.Dock, top = settings.Position == PositionOption.Top;
        double w = ActualWidth, h = ActualHeight;
        var screen = new Rect(0, 0, w, h);
        dc.PushClip(new RectangleGeometry(screen, 7, 7));

        var wallpaper = look.Light
            ? new LinearGradientBrush(Color.FromRgb(0xA9, 0xC8, 0xEA), Color.FromRgb(0xF0, 0xC9, 0xB4), 35)
            : new LinearGradientBrush(Color.FromRgb(0x2B, 0x4A, 0x7F), Color.FromRgb(0x8A, 0x5A, 0x86), 35);
        dc.DrawRectangle(wallpaper, null, screen);

        const double tall = 20, icon = 10, step = 17;
        double wide = dock ? Apps.Length * step + 46 : w;
        double gap = dock ? 6 : 0;
        double x = Math.Round((w - wide) / 2), y = top ? gap : h - tall - gap;
        var bar = new Rect(x, y, wide, tall);
        var tint = Rgb.TryParse(look.Tint)!.Value;
        double round = dock ? 6 : 0;
        dc.DrawRoundedRectangle(ThemeResources.Brush(ThemeResources.ToColor(tint, (byte)(look.Opacity * 255))), null, bar, round, round);
        var ink = look.Light ? Colors.Black : Colors.White;
        var edge = new Pen(ThemeResources.Brush(Color.FromArgb(0x30, ink.R, ink.G, ink.B)), 1);
        if (dock) dc.DrawRoundedRectangle(null, edge, new Rect(x + 0.5, y + 0.5, wide - 1, tall - 1), round, round);

        double left = Math.Round(dock ? x + 10 : (w - Apps.Length * step) / 2);
        for (int i = 0; i < Apps.Length; i++)
        {
            double ix = left + i * step;
            if (i == 1)
                dc.DrawRoundedRectangle(ThemeResources.Brush(Color.FromArgb(0x48, Apps[i].R, Apps[i].G, Apps[i].B)), null, new Rect(ix - 3, y + 2, icon + 6, tall - 4), 3, 3);
            dc.DrawRoundedRectangle(ThemeResources.Brush(Apps[i]), null, new Rect(ix, y + 4, icon, icon), 2.5, 2.5);
            if (i > 1) continue;
            double mark = i == 1 && settings.Indicator == IndicatorOption.Pill ? 7 : 2;
            dc.DrawRoundedRectangle(ThemeResources.Brush(i == 1 ? Apps[i] : Color.FromArgb(0x90, ink.R, ink.G, ink.B)), null,
                new Rect(ix + (icon - mark) / 2, top ? y + 1 : y + tall - 3, mark, 2), 1, 1);
        }
        // The clock, as two lines too small to read.
        var text = ThemeResources.Brush(Color.FromArgb(0xB0, ink.R, ink.G, ink.B));
        dc.DrawRoundedRectangle(text, null, new Rect(bar.Right - 22, y + 6, 14, 2.5), 1, 1);
        dc.DrawRoundedRectangle(text, null, new Rect(bar.Right - 25, y + 11.5, 17, 2.5), 1, 1);
        dc.Pop();
    }
}
