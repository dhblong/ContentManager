using System.ComponentModel;
using System.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ContentManager.Application.Security;
using ContentManager.Controllers;

namespace ContentManager.Presentation.ViewModels;

public partial class AuthenticationViewModel(SecurityController securityController) : ObservableObject
{
    [ObservableProperty]
    private bool isFirstRun;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string passwordHint = string.Empty;

    [ObservableProperty]
    private string passwordHintInput = string.Empty;

    [ObservableProperty]
    private string errorMessage = string.Empty;

    [ObservableProperty]
    private SecureString? password;

    [ObservableProperty]
    private SecureString? passwordConfirmation;

    public event EventHandler? AuthenticationCompleted;

    public event EventHandler? AuthenticationCancelled;

    public void Initialize(bool firstRun, string hint)
    {
        IsFirstRun = firstRun;
        PasswordHint = hint;
        ErrorMessage = string.Empty;
    }

    [RelayCommand]
    private async Task SubmitAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ErrorMessage = string.Empty;
        IsBusy = true;
        try
        {
            if (Password is null)
            {
                ErrorMessage = "Vui lòng nhập mật khẩu chính.";
                return;
            }

            if (IsFirstRun)
            {
                if (PasswordConfirmation is null)
                {
                    ErrorMessage = "Vui lòng xác nhận mật khẩu chính.";
                    return;
                }

                await securityController.CreateMasterPasswordAsync(
                    Password,
                    PasswordConfirmation,
                    PasswordHintInput);
            }
            else if (!await securityController.LoginAsync(Password))
            {
                ErrorMessage = "Mật khẩu chính không chính xác.";
                return;
            }

            AuthenticationCompleted?.Invoke(this, EventArgs.Empty);
        }
        catch (SecurityValidationException exception)
        {
            ErrorMessage = exception.Message;
        }
        catch (SecurityStoreException exception)
        {
            ErrorMessage = exception.Message;
        }
        catch (Win32Exception exception)
        {
            ErrorMessage = $"Lỗi Trình quản lý thông tin xác thực của Windows: {exception.Message}";
        }
        finally
        {
            ClearSecrets();
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        ClearSecrets();
        AuthenticationCancelled?.Invoke(this, EventArgs.Empty);
    }

    partial void OnPasswordChanging(SecureString? oldValue, SecureString? newValue)
    {
        if (!ReferenceEquals(oldValue, newValue))
        {
            oldValue?.Dispose();
        }
    }

    partial void OnPasswordConfirmationChanging(SecureString? oldValue, SecureString? newValue)
    {
        if (!ReferenceEquals(oldValue, newValue))
        {
            oldValue?.Dispose();
        }
    }

    private void ClearSecrets()
    {
        Password = null;
        PasswordConfirmation = null;
    }
}
