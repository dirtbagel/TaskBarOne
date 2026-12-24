using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace TaskBarOne.Settings;

/// <summary>One line of a settings card: what it is, a few words about it, and its control on the right.</summary>
public class SettingRow : ContentControl
{
    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(SettingRow), new PropertyMetadata(""));
    public static readonly DependencyProperty HintProperty = DependencyProperty.Register(nameof(Hint), typeof(string), typeof(SettingRow), new PropertyMetadata(""));
    public static readonly DependencyProperty IsFirstProperty = DependencyProperty.Register(nameof(IsFirst), typeof(bool), typeof(SettingRow), new PropertyMetadata(false));

    public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string Hint { get => (string)GetValue(HintProperty); set => SetValue(HintProperty, value); }

    /// <summary>The first of its card, so no line above it.</summary>
    public bool IsFirst { get => (bool)GetValue(IsFirstProperty); private set => SetValue(IsFirstProperty, value); }

    public SettingRow()
    {
        Focusable = false;
        Loaded += (_, _) =>
        {
            IsFirst = Parent is not Panel panel || panel.Children.IndexOf(this) == 0;
            // Screen readers say a control's name; on its own a switch or slider has none.
            if (Content is DependencyObject control && AutomationProperties.GetName(control).Length == 0) AutomationProperties.SetName(control, Title);
        };
    }
}

/// <summary>A slider that shows its value beside it.</summary>
public class SettingSlider : Slider
{
    public static readonly DependencyProperty FormatProperty = DependencyProperty.Register(
        nameof(Format), typeof(string), typeof(SettingSlider), new PropertyMetadata("{0:0}", (d, _) => ((SettingSlider)d).ShowValue()));
    public static readonly DependencyProperty ValueTextProperty = DependencyProperty.Register(nameof(ValueText), typeof(string), typeof(SettingSlider), new PropertyMetadata(""));

    /// <summary>How the value reads: "{0:P0}" for per cent, say.</summary>
    public string Format { get => (string)GetValue(FormatProperty); set => SetValue(FormatProperty, value); }
    public string ValueText { get => (string)GetValue(ValueTextProperty); private set => SetValue(ValueTextProperty, value); }

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        ShowValue();
    }

    protected override void OnMaximumChanged(double oldMaximum, double newMaximum)
    {
        base.OnMaximumChanged(oldMaximum, newMaximum);
        SmallChange = (Maximum - Minimum) / 20; // one press of an arrow key
        LargeChange = SmallChange * 4;
    }

    private void ShowValue() => ValueText = string.Format(CultureInfo.CurrentCulture, Format, Value);
}
