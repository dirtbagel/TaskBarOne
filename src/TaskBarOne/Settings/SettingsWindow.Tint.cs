using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TaskBarOne.Backdrop;

namespace TaskBarOne.Settings;

/// <summary>The taskbar colour: a few dark swatches that keep white icons readable, or any #RRGGBB.</summary>
public partial class SettingsWindow
{
    private static readonly (string Name, string Hex)[] TintPresets =
    [
        ("Graphite", BarBackdrop.DefaultTint), ("Black", "#000000"), ("Slate", "#1E2633"), ("Navy", "#14213D"),
        ("Forest", "#16302B"), ("Plum", "#2E1A33"), ("Wine", "#3A1620"), ("Rust", "#3A2216"),
    ];

    private void InitTint()
    {
        foreach (var (name, hex) in TintPresets)
        {
            var swatch = new Border
            {
                Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Margin = new Thickness(3, 0, 3, 0),
                Background = new SolidColorBrush(BarBackdrop.ParseTint(hex)), BorderThickness = new Thickness(2),
                Cursor = Cursors.Hand, ToolTip = name, Tag = hex,
            };
            swatch.MouseLeftButtonUp += (_, _) => SetTint(hex);
            TintSwatches.Children.Add(swatch);
        }
        ShowTint();
    }

    private void SetTint(string hex)
    {
        _settings.TintColor = hex.ToUpperInvariant();
        ShowTint();
    }

    // The chosen swatch gets a white ring; the box always shows the colour in use.
    private void ShowTint()
    {
        string current = BarBackdrop.ParseTint(_settings.TintColor).ToString(); // #AARRGGBB
        foreach (Border swatch in TintSwatches.Children)
        {
            bool chosen = BarBackdrop.ParseTint((string)swatch.Tag).ToString() == current;
            swatch.BorderBrush = chosen ? Brushes.White : new SolidColorBrush(Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF));
        }
        TintHex.Text = "#" + current[3..];
    }

    private void TintHex_Commit(object sender, RoutedEventArgs e)
    {
        string text = TintHex.Text.Trim();
        if (!text.StartsWith('#')) text = "#" + text;
        // Anything that isn't a colour just snaps back to the current one.
        if (text.Length == 7 && BarBackdrop.ParseTint(text).ToString()[3..] == text[1..].ToUpperInvariant()) SetTint(text);
        else ShowTint();
    }

    private void TintHex_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) TintHex_Commit(sender, e);
    }
}
