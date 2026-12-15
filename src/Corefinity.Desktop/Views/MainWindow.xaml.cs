using Corefinity.Desktop.ViewModels;

namespace Corefinity.Desktop.Views;

/// <summary>Shell window. Code-behind only wires the view model; it holds no logic.</summary>
public partial class MainWindow
{
    public MainWindow(MainWindowViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);
        InitializeComponent();
        DataContext = viewModel;
    }
}
