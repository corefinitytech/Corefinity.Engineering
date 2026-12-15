using System.Windows.Controls;
using System.Windows.Input;

using Corefinity.Desktop.ViewModels;

namespace Corefinity.Desktop.Views;

/// <summary>Shell window. Code-behind only forwards navigation clicks to the view model; it holds no logic.</summary>
public partial class MainWindow
{
    private readonly MainWindowViewModel _viewModel;

    public MainWindow(MainWindowViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = _viewModel = viewModel;
    }

    private void OnNavigationItemClicked(object sender, MouseButtonEventArgs e)
    {
        if (sender is ListBoxItem { DataContext: NavigationItem item })
        {
            _viewModel.NavigateCommand.Execute(item);
        }
    }
}
