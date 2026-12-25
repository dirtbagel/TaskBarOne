using System.Windows;
using System.Windows.Controls;

namespace TaskBarOne.Settings;

/// <summary>A question with a way back, in the app's own look rather than Windows' plain grey box.</summary>
internal static class ConfirmWindow
{
    public static bool Ask(Window owner, string question, string details, string yes)
    {
        var window = new Window { Title = "TaskBarOne", Owner = owner, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        WindowLook.MakeDialog(window);

        var ok = new Button { Content = yes, IsDefault = true, MinWidth = 84, Style = (Style)window.FindResource("MainButton") };
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 84, Margin = new Thickness(8, 0, 0, 0), Style = (Style)window.FindResource("PushButton") };
        ok.Click += (_, _) => window.DialogResult = true;
        var text = new TextBlock { Text = details, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
        text.SetResourceReference(TextBlock.ForegroundProperty, "BarTextDim");
        window.Content = new StackPanel
        {
            Width = 360,
            Margin = new Thickness(18),
            Children =
            {
                new TextBlock { Text = question, FontWeight = FontWeights.SemiBold, FontSize = 14 },
                text,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0), Children = { ok, cancel } },
            },
        };
        window.Loaded += (_, _) => ok.Focus();
        return window.ShowDialog() == true;
    }
}
