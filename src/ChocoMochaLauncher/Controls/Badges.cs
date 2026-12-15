using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ChocoMochaLauncher.Controls;

public static class Badge
{
    public static Border Neutral(string text) => Create(text, StyleKeys.BrushCream200, StyleKeys.BrushCocoa700);
    public static Border Orange(string text) => Create(text, StyleKeys.BrushOrange100, StyleKeys.BrushOrange700);
    public static Border Success(string text) => Create(text, StyleKeys.BrushSuccessSoft, StyleKeys.BrushSuccess);
    public static Border Warning(string text) => Create(text, StyleKeys.BrushWarningSoft, StyleKeys.BrushWarning);
    public static Border Danger(string text) => Create(text, StyleKeys.BrushDangerSoft, StyleKeys.BrushDanger);

    public static Border Custom(string text, string backgroundKey, string foregroundKey, Thickness? margin = null)
    {
        var label = Type.SingleLine(text, 12, FontWeights.Medium, (Brush)Application.Current.FindResource(foregroundKey));
        return new Border
        {
            Height = 20,
            Padding = new Thickness(8, 0, 8, 0),
            Background = (Brush)Application.Current.FindResource(backgroundKey),
            CornerRadius = new CornerRadius(10),
            Margin = margin ?? new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = label
        };
    }

    public static Border Loader(string kind)
    {
        var colorKey = kind.ToLowerInvariant() switch
        {
            "forge" => StyleKeys.BrushOrange600,
            "neoforge" => StyleKeys.BrushSuccess,
            "fabric" => StyleKeys.BrushInfo,
            "quilt" => StyleKeys.BrushOrange700,
            "optifine" => StyleKeys.BrushWarning,
            _ => StyleKeys.BrushCocoa500
        };
        return Create(kind, StyleKeys.BrushCream200, StyleKeys.BrushCocoa700, colorKey);
    }

    private static Border Create(string text, string backgroundKey, string foregroundKey, string? markerKey = null)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (markerKey is not null)
        {
            content.Children.Add(new Ellipse
            {
                Width = 6,
                Height = 6,
                Fill = (Brush)Application.Current.FindResource(markerKey),
                Margin = new Thickness(0, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        var label = Type.Caption(text);
        label.Foreground = (Brush)Application.Current.FindResource(foregroundKey);
        content.Children.Add(label);
        return new Border
        {
            Height = 20,
            Padding = new Thickness(8, 0, 8, 0),
            Background = (Brush)Application.Current.FindResource(backgroundKey),
            CornerRadius = new CornerRadius(10),
            Child = content
        };
    }
}
