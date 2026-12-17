using System.Windows;
using System.Windows.Input;

namespace Corefinity.Desktop.Views;

/// <summary>Confirmation dialog in the app's own style. The confirm button carries the action's name.</summary>
public partial class ConfirmDialog
{
    public ConfirmDialog(string title, string message)
    {
        InitializeComponent();
        Title = title;
        TitleText.Text = title;
        MessageText.Text = message;
        ConfirmButton.Content = title;
        Loaded += (_, _) => ConfirmButton.Focus();
    }

    private void OnConfirm(object sender, RoutedEventArgs e) => DialogResult = true;

    private void OnHeaderMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
