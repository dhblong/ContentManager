using System.Windows;
using System.Windows.Controls;
using ContentManager.Presentation.ViewModels;

namespace ContentManager.Presentation.Views;

public partial class CrawlerDashboardView : UserControl
{
    public CrawlerDashboardView()
    {
        InitializeComponent();
    }

    private async void ResultsTabControl_OnSelectionChanged(
        object sender,
        SelectionChangedEventArgs e)
    {
        if (e.OriginalSource != sender
            || sender is not TabControl tabControl
            || tabControl.SelectedIndex != 1
            || DataContext is not CrawlerDashboardViewModel viewModel
            || viewModel.IsRunning)
        {
            return;
        }

        await viewModel.LoadSelectedJobDetailsCommand.ExecuteAsync(null);
    }
}
