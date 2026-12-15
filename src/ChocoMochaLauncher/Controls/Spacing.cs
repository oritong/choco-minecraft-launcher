using System.Windows;

namespace ChocoMochaLauncher.Controls;

public static class Spacing
{
    public const double Xs = 4;
    public const double Sm = 8;
    public const double Md = 12;
    public const double Lg = 16;
    public const double Xl = 20;
    public const double Xxl = 24;
    public const double Xxxl = 32;
    public const double X4 = 40;
    public const double X5 = 48;
    public const double X6 = 64;

    public static readonly Thickness PagePadding = new(32, 24, 32, 48);
    public static readonly Thickness CompactPagePadding = new(24, 24, 24, 48);
    public static readonly Thickness CardPadding = new(20);
    public static readonly Thickness CardGap = new(0, 0, 0, 16);
    public static readonly Thickness SectionGap = new(0, 0, 0, 32);
    public static readonly Thickness LabelGap = new(0, 0, 0, 8);
}
