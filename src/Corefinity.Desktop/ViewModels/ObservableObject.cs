using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Corefinity.Desktop.ViewModels;

/// <summary>
/// Minimal <see cref="INotifyPropertyChanged"/> base for view models.
/// Kept in-house until the MVVM toolkit decision (docs/DECISIONS.md, D-008) is made in Milestone 2.
/// </summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
