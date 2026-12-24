using System.ComponentModel;
using System.Windows;
using TaskBarOne.Updates;

namespace TaskBarOne.Settings;

/// <summary>The Updates card: this version, what the updater is doing, and one button for the next step.</summary>
public partial class SettingsWindow
{
    private void InitUpdates()
    {
        VersionRow.Title = $"TaskBarOne {Edition.Version.ToString(3)}";
        AutoUpdate.IsChecked = _settings.AutoUpdate;
        if (App.Updates is not { } updates)
        {
            VersionRow.Hint = "A test copy doesn't update itself";
            UpdatesCard.IsEnabled = false;
            UpdateAction.Content = "Check now";
            return;
        }
        updates.PropertyChanged += OnUpdateChanged;
        Closed += (_, _) => updates.PropertyChanged -= OnUpdateChanged;
        ShowUpdate(updates);
    }

    private void OnUpdateChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (App.Updates is { } updates) ShowUpdate(updates);
    }

    private void ShowUpdate(Updater updates)
    {
        VersionRow.Hint = updates.State switch
        {
            UpdateState.Checking => "Looking for a newer version…",
            UpdateState.UpToDate => "You have the latest version",
            UpdateState.Downloading => $"Downloading {updates.NewVersion?.ToString(3)}: {updates.Progress}%",
            UpdateState.Ready => $"{updates.NewVersion?.ToString(3)} is ready. The taskbar goes away for a few seconds.",
            UpdateState.Installing => "Installing…",
            UpdateState.Failed => updates.Problem,
            _ => "",
        };
        UpdateAction.Content = updates.State == UpdateState.Ready ? "Install" : "Check now";
        UpdateAction.Style = (Style)FindResource(updates.State == UpdateState.Ready ? "MainButton" : "PushButton");
        bool busy = updates.State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Installing;
        UpdateAction.IsEnabled = !busy;
    }

    private async void UpdateAction_Click(object sender, RoutedEventArgs e)
    {
        if (App.Updates is not { } updates) return;
        if (updates.State == UpdateState.Ready) await App.InstallUpdateAsync();
        else await updates.CheckAsync();
    }
}
