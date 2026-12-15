using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace ChocoMochaLauncher.Controls;

public static class ChocoIconButton
{
    public static Button Create(UIElement icon, string tooltip, RoutedEventHandler onClick)
    {
        var button = new Button
        {
            Width = 32,
            Height = 32,
            MinWidth = 32,
            Padding = new Thickness(0),
            Content = icon,
            ToolTip = tooltip,
            Style = (Style)Application.Current.FindResource("ChocoIconButton")
        };
        AutomationProperties.SetName(button, tooltip);
        button.Click += onClick;
        return button;
    }
}
