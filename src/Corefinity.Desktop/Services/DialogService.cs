using System.Windows;

using Microsoft.Win32;

namespace Corefinity.Desktop.Services;

/// <summary>Native dialogs behind an interface, so view models contain no WPF window code.</summary>
public interface IDialogService
{
    string? PickFile(string title, string filter);

    string? PickSaveFile(string title, string filter, string defaultFileName);

    bool Confirm(string title, string message);
}

internal sealed class DialogService : IDialogService
{
    public string? PickFile(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true, Multiselect = false };
        return dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    public string? PickSaveFile(string title, string filter, string defaultFileName)
    {
        var dialog = new SaveFileDialog { Title = title, Filter = filter, FileName = defaultFileName, OverwritePrompt = true };
        return dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    public bool Confirm(string title, string message) =>
        MessageBox.Show(System.Windows.Application.Current.MainWindow, message, title, MessageBoxButton.OKCancel, MessageBoxImage.Question) == MessageBoxResult.OK;
}
