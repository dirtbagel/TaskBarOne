using System.Windows;
using System.Windows.Controls;

namespace TaskBarOne.Settings;

/// <summary>Asks for a name.</summary>
internal sealed class RenameWindow : Window
{
    private readonly TextBox _name;

    /// <summary>The new name, or null if it was called off.</summary>
    public static string? Ask(string title, string name)
    {
        var window = new RenameWindow(title, name);
        return window.ShowDialog() == true ? window._name.Text.Trim() : null;
    }

    private RenameWindow(string title, string name)
    {
        Title = title;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        ShowInTaskbar = false;
        UseLayoutRounding = true;
        FontSize = 13;
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Settings/Controls.xaml", UriKind.Relative) });
        SetResourceReference(BackgroundProperty, "WindowBackground");
        SetResourceReference(ForegroundProperty, "BarText");
        WindowLook.Follow(this);

        _name = new TextBox { Text = name, Width = 300, MaxLength = 60, Style = (Style)FindResource("Entry") };
        System.Windows.Automation.AutomationProperties.SetName(_name, "Name");
        var save = new Button { Content = "Save", IsDefault = true, Style = (Style)FindResource("MainButton") };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(8, 0, 0, 0), Style = (Style)FindResource("PushButton") };
        save.Click += (_, _) => DialogResult = true;
        Content = new StackPanel
        {
            Margin = new Thickness(18),
            Children =
            {
                _name,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0), Children = { save, cancel } },
            },
        };
        Loaded += (_, _) =>
        {
            Activate();
            _name.Focus();
            _name.SelectAll();
        };
    }
}
