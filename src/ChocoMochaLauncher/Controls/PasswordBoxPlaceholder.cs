using System.Windows;
using System.Windows.Controls;

namespace ChocoMochaLauncher.Controls;

public static class PasswordBoxPlaceholder
{
    private static readonly DependencyPropertyKey IsEmptyPropertyKey = DependencyProperty.RegisterAttachedReadOnly(
        "IsEmpty",
        typeof(bool),
        typeof(PasswordBoxPlaceholder),
        new FrameworkPropertyMetadata(true));

    public static readonly DependencyProperty IsEmptyProperty = IsEmptyPropertyKey.DependencyProperty;

    public static readonly DependencyProperty IsEnabledProperty = DependencyProperty.RegisterAttached(
        "IsEnabled",
        typeof(bool),
        typeof(PasswordBoxPlaceholder),
        new PropertyMetadata(false, OnIsEnabledChanged));

    public static bool GetIsEmpty(DependencyObject element) => (bool)element.GetValue(IsEmptyProperty);

    public static bool GetIsEnabled(DependencyObject element) => (bool)element.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject element, bool value) => element.SetValue(IsEnabledProperty, value);

    private static void OnIsEnabledChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
    {
        if (element is not PasswordBox passwordBox)
        {
            return;
        }

        if ((bool)args.OldValue)
        {
            passwordBox.PasswordChanged -= OnPasswordChanged;
        }

        if ((bool)args.NewValue)
        {
            passwordBox.PasswordChanged += OnPasswordChanged;
            UpdateEmptyState(passwordBox);
        }
    }

    private static void OnPasswordChanged(object sender, RoutedEventArgs args)
    {
        if (sender is PasswordBox passwordBox)
        {
            UpdateEmptyState(passwordBox);
        }
    }

    private static void UpdateEmptyState(PasswordBox passwordBox)
    {
        using var password = passwordBox.SecurePassword;
        passwordBox.SetValue(IsEmptyPropertyKey, password.Length == 0);
    }
}
