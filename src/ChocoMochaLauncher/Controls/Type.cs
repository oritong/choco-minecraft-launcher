using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace ChocoMochaLauncher.Controls;

public enum TypeRole
{
    Display,
    H1,
    H2,
    H3,
    Body,
    Small,
    Caption
}

public static class Type
{
    public static readonly DependencyProperty RoleProperty = DependencyProperty.RegisterAttached(
        "Role",
        typeof(TypeRole),
        typeof(Type),
        new FrameworkPropertyMetadata(TypeRole.Body, FrameworkPropertyMetadataOptions.Inherits, OnRoleChanged));

    public static TypeRole GetRole(DependencyObject element) => (TypeRole)element.GetValue(RoleProperty);
    public static void SetRole(DependencyObject element, TypeRole value) => element.SetValue(RoleProperty, value);

    public static TextBlock Display(string text) => Create(text, 32, 40, FontWeights.Bold);
    public static TextBlock H1(string text) => Create(text, 24, 32, FontWeights.SemiBold);
    public static TextBlock H2(string text) => Create(text, 20, 28, FontWeights.SemiBold);
    public static TextBlock H3(string text) => Create(text, 16, 24, FontWeights.SemiBold);
    public static TextBlock Body(string text) => Create(text, 14, 22, FontWeights.Normal);
    public static TextBlock BodyStrong(string text) => Create(text, 14, 22, FontWeights.SemiBold);
    public static TextBlock Small(string text) => Create(text, 13, 20, FontWeights.Normal);
    public static TextBlock Caption(string text) => Create(text, 12, 18, FontWeights.Medium);

    public static TextBlock ForSize(string text, double requestedSize, FontWeight weight, Brush? foreground = null, Thickness? margin = null)
    {
        var size = NormalizeSize(requestedSize);
        var block = Create(text, size, LineHeightFor(size), weight);
        if (foreground is not null) block.Foreground = foreground;
        if (margin is not null) block.Margin = margin.Value;
        return block;
    }

    public static double NormalizeSize(double requestedSize) => requestedSize switch
    {
        <= 12 => 12,
        <= 13 => 13,
        <= 15 => 14,
        <= 18 => 16,
        <= 22 => 20,
        <= 28 => 24,
        _ => 32
    };

    public static readonly FontFamily MonoFontFamily = new("JetBrains Mono, Cascadia Code, Consolas");

    public static TextBlock Mono(string text)
    {
        var block = Create(text, 13, 20, FontWeights.Normal);
        block.FontFamily = MonoFontFamily;
        return block;
    }

    public static TextBlock SingleLine(string text, double fontSize, FontWeight weight, Brush? foreground = null, Thickness? margin = null)
    {
        var size = NormalizeSize(fontSize);
        var block = Create(text, size, LineHeightFor(size), weight);
        block.TextWrapping = TextWrapping.NoWrap;
        block.TextTrimming = TextTrimming.CharacterEllipsis;
        block.ToolTip = text;
        if (foreground is not null) block.Foreground = foreground;
        if (margin is not null) block.Margin = margin.Value;
        return block;
    }

    public static TextBlock MultiLine(string text, double fontSize, FontWeight weight, int maxLines = 2, Brush? foreground = null, Thickness? margin = null)
    {
        var size = NormalizeSize(fontSize);
        var block = Create(text, size, LineHeightFor(size), weight);
        block.TextWrapping = TextWrapping.Wrap;
        block.MaxHeight = block.LineHeight * Math.Max(1, maxLines);
        block.ToolTip = text;
        if (foreground is not null) block.Foreground = foreground;
        if (margin is not null) block.Margin = margin.Value;
        return block;
    }

    private static TextBlock Create(string text, double fontSize, double lineHeight, FontWeight weight) => new()
    {
        Text = text,
        FontSize = fontSize,
        LineHeight = lineHeight,
        FontWeight = weight,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static double LineHeightFor(double fontSize) => fontSize switch
    {
        32 => 40,
        24 => 32,
        20 => 28,
        16 => 24,
        14 => 22,
        13 => 20,
        _ => 18
    };

    private static void OnRoleChanged(DependencyObject element, DependencyPropertyChangedEventArgs args)
    {
        var size = (TypeRole)args.NewValue switch
        {
            TypeRole.Display => 32d,
            TypeRole.H1 => 24d,
            TypeRole.H2 => 20d,
            TypeRole.H3 => 16d,
            TypeRole.Small => 13d,
            TypeRole.Caption => 12d,
            _ => 14d
        };
        element.SetValue(TextElement.FontSizeProperty, size);
        if (element is TextBlock textBlock)
        {
            textBlock.LineHeight = LineHeightFor(size);
        }
    }
}
