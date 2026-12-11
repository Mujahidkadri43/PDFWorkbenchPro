using System.Windows;
using PDFWorkbench.Presentation.ViewModels;

namespace PDFWorkbench.Presentation.Views;

public partial class MainWindow : Window
{
    public MainWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
