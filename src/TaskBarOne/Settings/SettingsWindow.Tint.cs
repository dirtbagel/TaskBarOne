using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TaskBarOne.Backdrop;

namespace TaskBarOne.Settings;

/// <summary>The taskbar colour: a few swatches, dark or light to suit the theme, or any #RRGGBB.</summary>
public partial class SettingsWindow
{
    private static readonly (string Name, string Hex)[] DarkTints =
    [
        ("Graphite", BarBackdrop.DefaultTint), ("Black", "#000000"), ("Slate", "#1E2633"), ("Navy", "#14213D"),
        ("Forest", "#16302B"), ("Plum", "#2E1A33"), ("Wine", "#3A1620"), ("Rust", "#3A2216"),
    ];

    private static readonly (string Name, string Hex)[] LightTints =
    [
        ("Paper", "#F3F3F5"), ("White", "#FFFFFF"), ("Sand", "#F1EAE0"), ("Peach", "#FBE8DA"),
        ("Rose", "#F8E4E9"), ("Lilac", "#EBE5F6"), ("Sky", "#E1EDFA"), ("Mint", "#DFF1E8"),
    ];

    private (string Name, string Hex)[]? _tints; // the row of swatches showing now

    // The chosen swatch is ringed; the box always shows the colour in use.
    private void ShowTint()
    {
        var tints = _settings.UsesLight ? LightTints : DarkTints;
        if (_tints != tints)
        {
            _tints = tints;
            TintSwatches.Children.Clear();
            foreach (var (name, hex) in tints)
            {
                var swatch = new RadioButton
                {
                    Style = (Style)FindResource("Swatch"), Background = new SolidColorBrush(BarBackdrop.ParseTint(hex)), ToolTip = name, Tag = hex,
                };
                AutomationProperties.SetName(swatch, name);
                swatch.Click += (_, _) => _settings.CurrentTint = hex;
                TintSwatches.Children.Add(swatch);
            }
        }
        string current = Hex(_settings.CurrentTint);
        foreach (RadioButton swatch in TintSwatches.Children) swatch.IsChecked = (string)swatch.Tag == current;
        TintHex.Text = current;
    }

    private static string Hex(string tint) => "#" + BarBackdrop.ParseTint(tint).ToString()[3..]; // from #AARRGGBB

    private void TintHex_Commit(object sender, RoutedEventArgs e)
    {
        string text = "#" + TintHex.Text.Trim().TrimStart('#').ToUpperInvariant();
        // Anything that isn't a colour just snaps back to the current one.
        if (text.Length == 7 && Hex(text) == text) _settings.CurrentTint = text;
        ShowTint();
    }

    private void TintHex_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) TintHex_Commit(sender, e);
    }
}
