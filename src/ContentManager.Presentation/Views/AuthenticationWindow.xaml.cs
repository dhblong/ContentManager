using System.Windows;
using ContentManager.Presentation.ViewModels;

namespace ContentManager.Presentation.Views;

public partial class AuthenticationWindow : Window
{
    public AuthenticationWindow(AuthenticationViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        viewModel.AuthenticationCompleted += OnAuthenticationCompleted;
        viewModel.AuthenticationCancelled += OnAuthenticationCancelled;
    }

    private void OnAuthenticationCompleted(object? sender, EventArgs e) => DialogResult = true;

    private void OnAuthenticationCancelled(object? sender, EventArgs e) => DialogResult = false;
}
