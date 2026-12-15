using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace ChocoMochaLauncher.Controls;

public static class ChocoIcons
{
    public const string Search = "M11 19A8 8 0 1 0 11 3A8 8 0 1 0 11 19ZM21 21L16.65 16.65";
    public const string Minimize = "M5 12H19";
    public const string Maximize = "M5.5 5.5H18.5V18.5H5.5Z";
    public const string Restore = "M5.5 8.5H15.5V18.5H5.5Z M8.5 8.5V5.5H18.5V15.5H15.5";
    public const string Close = "M6 6L18 18M18 6L6 18";
    public const string Info = "M12 21A9 9 0 1 0 12 3A9 9 0 1 0 12 21ZM12 11V16M12 8V8.1";
    public const string Folder = "M3 7A2 2 0 0 1 5 5H9L11 7H19A2 2 0 0 1 21 9V17A2 2 0 0 1 19 19H5A2 2 0 0 1 3 17Z";
    public const string Disable = "M12 21A9 9 0 1 0 12 3A9 9 0 1 0 12 21ZM6.5 6.5L17.5 17.5";
    public const string Check = "M5 12.5L9.5 17L19 7";
    public const string ChevronDown = "M6 9L12 15L18 9";
    public const string ChevronUp = "M6 15L12 9L18 15";
    public const string ArrowUp = "M12 19V5M6 11L12 5L18 11";
    public const string ArrowDown = "M12 5V19M6 13L12 19L18 13";
    public const string ArrowLeft = "M19 12H5M11 6L5 12L11 18";
    public const string Code = "M8 6L2 12L8 18M16 6L22 12L16 18M14 4L10 20";
    public const string CopyPath = "M9 9H19A2 2 0 0 1 21 11V19A2 2 0 0 1 19 21H11A2 2 0 0 1 9 19V11A2 2 0 0 1 11 9ZM5 15H4A2 2 0 0 1 2 13V5A2 2 0 0 1 4 3H12A2 2 0 0 1 14 5V6";
    public const string WorldSaves = "M12 21A9 9 0 1 0 12 3A9 9 0 1 0 12 21ZM3.6 9H20.4M3.6 15H20.4M12 3C14.5 5.8 15.8 8.8 15.8 12C15.8 15.2 14.5 18.2 12 21C9.5 18.2 8.2 15.2 8.2 12C8.2 8.8 9.5 5.8 12 3Z";
    public const string ModsModules = "M4 4H10V10H4V4ZM14 4H20V10H14V4ZM4 14H10V20H4V14ZM17 14V20M14 17H20";
    public const string ResourceImage = "M4 5A2 2 0 0 1 6 3H18A2 2 0 0 1 20 5V19A2 2 0 0 1 18 21H6A2 2 0 0 1 4 19V5ZM8.5 10A1.5 1.5 0 1 0 8.5 7A1.5 1.5 0 1 0 8.5 10ZM5 17L10 12L14 16L16.5 13.5L19 16.5";
    public const string ShaderSun = "M12 16A4 4 0 1 0 12 8A4 4 0 1 0 12 16ZM12 2V4M12 20V22M4.93 4.93L6.34 6.34M17.66 17.66L19.07 19.07M2 12H4M20 12H22M4.93 19.07L6.34 17.66M17.66 6.34L19.07 4.93";
    public const string ConfigSliders = "M4 7H20M9 4V10M4 17H20M15 14V20";
    public const string LogDocument = "M6 4A1 1 0 0 1 7 3H14L18 7V20A1 1 0 0 1 17 21H7A1 1 0 0 1 6 20V4ZM14 3V7H18M9 12H15M9 16H13";
    public const string SchematicsLayers = "M12 3L3 7.5L12 12L21 7.5L12 3ZM3 12L12 16.5L21 12M3 16.5L12 21L21 16.5";
    public const string ScreenshotCamera = "M4 8A2 2 0 0 1 6 6H8.5L10 4H14L15.5 6H18A2 2 0 0 1 20 8V18A2 2 0 0 1 18 20H6A2 2 0 0 1 4 18V8ZM12 16A3 3 0 1 0 12 10A3 3 0 1 0 12 16Z";
    public const string TerminalScript = "M4 5A2 2 0 0 1 6 3H18A2 2 0 0 1 20 5V19A2 2 0 0 1 18 21H6A2 2 0 0 1 4 19V5ZM8 9L11 12L8 15M13 15H17";

    public static Viewbox Create(string data, double size = 16, double strokeThickness = 1.6, Brush? stroke = null)
    {
        var path = new Path
        {
            Data = Geometry.Parse(data),
            Width = 24,
            Height = 24,
            Fill = Brushes.Transparent,
            StrokeThickness = strokeThickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round
        };
        if (stroke is not null)
        {
            path.Stroke = stroke;
        }
        else
        {
            path.SetBinding(Shape.StrokeProperty, new Binding("Foreground")
            {
                RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1)
            });
        }

        return new Viewbox
        {
            Width = size,
            Height = size,
            Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = path
        };
    }

    public static UIElement MoreDots(double size = 16, Brush? fill = null)
    {
        var grid = new Grid
        {
            Width = size,
            Height = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var dotSize = Math.Max(2.5, size * 0.2);
        var gap = Math.Max(1.5, size * 0.12);
        for (var index = 0; index < 3; index++)
        {
            var dot = new Ellipse
            {
                Width = dotSize,
                Height = dotSize,
                Margin = new Thickness(index == 0 ? 0 : gap, 0, 0, 0)
            };
            if (fill is not null)
            {
                dot.Fill = fill;
            }
            else
            {
                dot.SetBinding(Shape.FillProperty, new Binding("Foreground")
                {
                    RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1)
                });
            }
            row.Children.Add(dot);
        }
        grid.Children.Add(row);
        return grid;
    }
}
