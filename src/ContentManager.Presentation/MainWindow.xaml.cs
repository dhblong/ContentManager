using System.Windows;
using ContentManager.Presentation.ViewModels;

namespace ContentManager.Presentation;

public partial class MainWindow : Window
{
    public MainWindow(MainWindowViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}