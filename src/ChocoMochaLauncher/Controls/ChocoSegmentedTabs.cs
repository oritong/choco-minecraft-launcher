using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace ChocoMochaLauncher.Controls;

public static class ChocoSegmentedTabs
{
    public static Border Create(IEnumerable<string> labels, string selected, Action<string> onSelectionChanged)
    {
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(onSelectionChanged);

        var buttons = new Dictionary<string, Button>(StringComparer.Ordinal);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var label in labels)
        {
            var button = new Button
            {
                Content = label,
                Height = 32,
                Tag = string.Equals(label, selected, StringComparison.Ordinal) ? "Selected" : null,
                Style = (Style)Application.Current.FindResource("ChocoSegmentedTabButton")
            };
            AutomationProperties.SetName(button, label);
            button.Click += (_, _) =>
            {
                foreach (var (itemLabel, itemButton) in buttons)
                {
                    itemButton.Tag = string.Equals(itemLabel, label, StringComparison.Ordinal) ? "Selected" : null;
                }
                onSelectionChanged(label);
            };
            buttons.Add(label, button);
            row.Children.Add(button);
        }

        return new Border
        {
            Height = 40,
            Padding = new Thickness(4),
            Background = (Brush)Application.Current.FindResource(StyleKeys.BrushCream200),
            CornerRadius = new CornerRadius(12),
            Child = row
        };
    }
}
