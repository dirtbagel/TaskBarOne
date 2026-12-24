using System.Windows;
using Microsoft.Win32;
using TaskBarOne.Saving;

namespace TaskBarOne.Settings;

/// <summary>Saving every choice to one file, and bringing them back.</summary>
public partial class SettingsWindow
{
    private const string BackupFiles = "TaskBarOne backup (*.json)|*.json";

    private void Backup_Click(object sender, RoutedEventArgs e)
    {
        var ask = new SaveFileDialog { Filter = BackupFiles, FileName = $"TaskBarOne {DateTime.Now:yyyy-MM-dd}.json" };
        if (ask.ShowDialog(this) != true) return;
        try
        {
            Backup.Write(Log.Folder, Edition.Version.ToString(3), ask.FileName);
            BackupRow.Hint = $"Saved as {Path.GetFileName(ask.FileName)}";
        }
        catch (Exception ex)
        {
            Log.Error("Couldn't save the backup", ex);
            BackupRow.Hint = "That didn't work. Try another folder.";
        }
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        var ask = new OpenFileDialog { Filter = BackupFiles };
        if (ask.ShowDialog(this) != true) return;
        if (Backup.Read(ask.FileName) is not { } backup)
        {
            BackupRow.Hint = "That file isn't a TaskBarOne backup";
            return;
        }
        var answer = MessageBox.Show(this, "This replaces your settings and pinned apps with the ones in the backup. The taskbar goes away for a moment while it restarts.",
            "Restore this backup?", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (answer == MessageBoxResult.OK) ((App)Application.Current).RestartWith(() => Backup.Restore(backup, Log.Folder));
    }
}
