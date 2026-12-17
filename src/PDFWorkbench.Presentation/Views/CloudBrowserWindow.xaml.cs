using System.Windows;
using System.Windows.Input;
using PDFWorkbench.Presentation.ViewModels;

namespace PDFWorkbench.Presentation.Views;

public partial class CloudBrowserWindow : Window
{
    private readonly CloudBrowserViewModel _viewModel;

    public CloudBrowserWindow(CloudBrowserViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        _viewModel.RequestClose += () => DialogResult = true;
        Loaded += async (_, _) => await _viewModel.InitializeAsync();
    }

    private async void Items_MouseDoubleClick(object sender, MouseButtonEventArgs e) =>
        await _viewModel.ActivateAsync(_viewModel.SelectedItem);

    private async void Primary_Click(object sender, RoutedEventArgs e)
    {
        if (_viewModel.Mode == CloudBrowserMode.ChooseFolder)
        {
            // Upload into the highlighted folder, or the folder being viewed.
            _viewModel.ChooseCurrentFolder();
            return;
        }
        await _viewModel.ActivateAsync(_viewModel.SelectedItem);
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
