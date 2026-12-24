using System.ComponentModel;
using System.Windows;
using TaskBarOne.Updates;

namespace TaskBarOne;

// An update that's ready shows a small button by the tray and an entry at the top of the bar's menu, on the main bar.
public partial class TaskbarWindow
{
    private void InitUpdateButton()
    {
        if (!_isPrimary || App.Updates is not { } updates) return;
        updates.PropertyChanged += OnUpdateChanged;
        Closed += (_, _) => updates.PropertyChanged -= OnUpdateChanged;
        ShowUpdate();
    }

    private void OnUpdateChanged(object? sender, PropertyChangedEventArgs e) => ShowUpdate();

    private void ShowUpdate()
    {
        bool ready = App.Updates?.State == UpdateState.Ready;
        var visibility = ready ? Visibility.Visible : Visibility.Collapsed;
        if (UpdateButton.Visibility == visibility) return;
        UpdateButton.Visibility = UpdateMenuItem.Visibility = UpdateMenuLine.Visibility = visibility;
        if (!ready) return;
        string version = App.Updates!.NewVersion!.ToString(3);
        UpdateMenuItem.Header = $"Update to {version}";
        UpdateButton.ToolTip = $"Update to TaskBarOne {version}. The taskbar goes away for a few seconds.";
    }

    private async void Update_Click(object sender, RoutedEventArgs e) => await App.InstallUpdateAsync();
}
