using System.Windows;
using System.Windows.Controls;

namespace ChocoMochaLauncher.Controls;

public static class ComboBoxPlaceholder
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text",
        typeof(string),
        typeof(ComboBoxPlaceholder),
        new FrameworkPropertyMetadata(string.Empty));

    public static string GetText(DependencyObject element) => (string)element.GetValue(TextProperty);
    public static void SetText(DependencyObject element, string value) => element.SetValue(TextProperty, value);
}
