using System.Security;
using System.Windows;
using System.Windows.Controls;

namespace ContentManager.UI.Behaviors;

public static class SecurePasswordBox
{
    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(SecurePasswordBox),
        new PropertyMetadata(false, OnIsEnabledChanged));

    public static readonly DependencyProperty SecurePasswordProperty = DependencyProperty.RegisterAttached(
        "SecurePassword",
        typeof(SecureString),
        typeof(SecurePasswordBox),
        new FrameworkPropertyMetadata(
            null,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnSecurePasswordChanged));

    public static bool GetIsEnabled(DependencyObject element) =>
        (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) =>
        element.SetValue(IsEnabledProperty, value);

    public static SecureString? GetSecurePassword(DependencyObject element) =>
        (SecureString?)element.GetValue(SecurePasswordProperty);

    public static void SetSecurePassword(DependencyObject element, SecureString? value) =>
        element.SetValue(SecurePasswordProperty, value);

    private static void OnIsEnabledChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is not PasswordBox passwordBox)
        {
            throw new InvalidOperationException("SecurePasswordBox.IsEnabled can only be used with PasswordBox.");
        }

        if ((bool)args.NewValue)
        {
            passwordBox.PasswordChanged += OnPasswordChanged;
        }
        else
        {
            passwordBox.PasswordChanged -= OnPasswordChanged;
        }
    }

    private static void OnSecurePasswordChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs args)
    {
        if (dependencyObject is PasswordBox passwordBox && args.NewValue is null)
        {
            passwordBox.PasswordChanged -= OnPasswordChanged;
            passwordBox.Clear();
            passwordBox.PasswordChanged += OnPasswordChanged;
        }
    }

    private static void OnPasswordChanged(object sender, RoutedEventArgs args)
    {
        if (sender is PasswordBox passwordBox)
        {
            passwordBox.SetCurrentValue(SecurePasswordProperty, passwordBox.SecurePassword.Copy());
        }
    }
}
