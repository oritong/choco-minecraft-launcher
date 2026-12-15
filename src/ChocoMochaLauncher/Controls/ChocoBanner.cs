using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ChocoMochaLauncher.Controls;

public enum BannerTone
{
    Info,
    Success,
    Warning,
    Danger
}

public static class ChocoBanner
{
    public static Border Create(BannerTone tone, string title, string description, UIElement? action = null)
    {
        var (foregroundKey, backgroundKey, glyph) = tone switch
        {
            BannerTone.Success => (StyleKeys.BrushSuccess, StyleKeys.BrushSuccessSoft, "M 2,8 L 6,12 L 14,3"),
            BannerTone.Warning => (StyleKeys.BrushWarning, StyleKeys.BrushWarningSoft, "M 8,2 L 14,14 L 2,14 Z M 8,6 L 8,10 M 8,12 L 8,12"),
            BannerTone.Danger => (StyleKeys.BrushDanger, StyleKeys.BrushDangerSoft, "M 3,3 L 13,13 M 13,3 L 3,13"),
            _ => (StyleKeys.BrushInfo, StyleKeys.BrushInfoSoft, "M 8,2 L 8,2 M 8,6 L 8,14")
        };
        var foreground = (Brush)Application.Current.FindResource(foregroundKey);
        var grid = new Grid { Margin = new Thickness(12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var icon = new Path
        {
            Data = Geometry.Parse(glyph),
            Stroke = foreground,
            StrokeThickness = 1.8,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 16,
            Height = 16,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top
        };
        grid.Children.Add(icon);

        var text = new StackPanel { Margin = new Thickness(8, 0, 8, 0) };
        text.Children.Add(Type.BodyStrong(title));
        var detail = Type.Small(description);
        detail.TextWrapping = TextWrapping.Wrap;
        detail.MaxHeight = 40;
        detail.VerticalAlignment = VerticalAlignment.Top;
        text.Children.Add(detail);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        if (action is not null)
        {
            Grid.SetColumn(action, 2);
            if (action is FrameworkElement frameworkElement)
            {
                frameworkElement.VerticalAlignment = VerticalAlignment.Center;
            }
            grid.Children.Add(action);
        }

        return new Border
        {
            Background = (Brush)Application.Current.FindResource(backgroundKey),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(3, 0, 0, 0),
            BorderBrush = foreground,
            Child = grid
        };
    }
}
