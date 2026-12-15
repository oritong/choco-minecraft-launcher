using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ChocoMochaLauncher.AI;
using ChocoMochaLauncher.Controls;
using ChocoMochaLauncher.Models;
using ChocoMochaLauncher.Services;
using ChocoMochaLauncher.Services.Java;
using BadgeControls = ChocoMochaLauncher.Controls.Badge;
using Type = ChocoMochaLauncher.Controls.Type;

namespace ChocoMochaLauncher;

public partial class MainWindow
{
    private UIElement EmptyCard(string title, string description, string? buttonText, RoutedEventHandler? action)
    {
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(PixelMark(44));
        stack.Children.Add(TextMulti(title, 16, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(0, 12, 0, 0)));
        stack.Children.Add(TextMulti(description, 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 12)));
        if (buttonText is not null && action is not null)
        {
            var button = ActionButton(buttonText, "PrimaryButton", action);
            button.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(button);
        }
        return Card(stack, new Thickness(24));
    }

    private Border CreateSkeletonRow(double height = 64, Thickness? margin = null)
    {
        var content = new Grid { Margin = new Thickness(12, 8, 12, 8) };
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var icon = new Border
        {
            Width = 40,
            Height = 40,
            Background = (Brush)FindResource("BrushCream200"),
            CornerRadius = (CornerRadius)FindResource("RadiusMedium"),
            VerticalAlignment = VerticalAlignment.Center
        };
        content.Children.Add(icon);
        var lines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        lines.Children.Add(new Border { Height = 12, Width = 220, MaxWidth = 420, HorizontalAlignment = HorizontalAlignment.Left, Background = (Brush)FindResource("BrushCream200"), CornerRadius = new CornerRadius(6) });
        lines.Children.Add(new Border { Height = 8, Width = 160, MaxWidth = 320, HorizontalAlignment = HorizontalAlignment.Left, Background = (Brush)FindResource("BrushCream200"), CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 8, 0, 0) });
        Grid.SetColumn(lines, 1);
        content.Children.Add(lines);
        var row = new Border
        {
            Height = height,
            Margin = margin ?? new Thickness(0, 0, 0, 8),
            Background = (Brush)FindResource("BrushCream200"),
            CornerRadius = (CornerRadius)FindResource("RadiusMedium"),
            Child = content,
            Opacity = 0.55
        };
        var pulse = new System.Windows.Media.Animation.DoubleAnimation(0.55, 0.9, TimeSpan.FromMilliseconds(1200))
        {
            AutoReverse = true,
            RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever
        };
        row.BeginAnimation(UIElement.OpacityProperty, pulse);
        return row;
    }

    private UIElement BuildInstanceLoadingPage(out UIElement skeletonRows)
    {
        var content = NewPageContent();
        content.Children.Add(TextSingle("正在扫描实例", 24, FontWeights.SemiBold, "BrushTextPrimary"));
        content.Children.Add(TextMulti("正在读取已添加的游戏文件夹。", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 8, 0, 16)));
        var rows = new StackPanel { Visibility = Visibility.Collapsed };
        for (var index = 0; index < 3; index++) rows.Children.Add(CreateSkeletonRow(72));
        skeletonRows = rows;
        content.Children.Add(rows);
        return ScrollPage(content);
    }

    private UIElement BuildInstanceLoadErrorPage(string message)
    {
        var content = NewPageContent();
        content.Children.Add(TextSingle("实例", 24, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(0, 0, 0, 16)));
        content.Children.Add(ChocoBanner.Create(BannerTone.Danger, "无法读取实例", message,
            ActionButton("重试", "SecondaryButton", async (_, _) => await NavigateAsync(LauncherPage.Instances))));
        var rows = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        for (var index = 0; index < 3; index++) rows.Children.Add(CreateSkeletonRow(72));
        content.Children.Add(rows);
        return ScrollPage(content);
    }

    private UIElement InfoCard(string title, string description, string backgroundKey, Thickness? margin = null)
    {
        var stack = new StackPanel();
        stack.Children.Add(TextMulti(title, 14, FontWeights.SemiBold, "BrushTextPrimary"));
        stack.Children.Add(TextMulti(description, 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 8, 0, 0)));
        var border = new Border
        {
            Background = (Brush)FindResource(backgroundKey),
            BorderBrush = (Brush)FindResource("BrushCardBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusLarge"),
            Padding = new Thickness(16),
            Margin = margin ?? new Thickness(0, 0, 0, 12),
            Child = stack
        };
        return border;
    }

    private Border StatCard(string title, string value, string backgroundKey, Thickness? margin = null)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(TextMulti(title, 12, FontWeights.SemiBold, "BrushTextSecondary"));
        stack.Children.Add(TextMulti(value, 20, FontWeights.Bold, "BrushTextPrimary", new Thickness(0, 8, 0, 0)));
        return new Border
        {
            Background = (Brush)FindResource(backgroundKey),
            BorderBrush = (Brush)FindResource("BrushCardBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusLarge"),
            Padding = new Thickness(16),
            Height = 96,
            Margin = margin ?? new Thickness(0, 12, 12, 0),
            Child = stack
        };
    }

    private UIElement StatusRow(string label, string status, string statusBrushKey)
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MinWidth = 110 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(TextSingle(label, 14, FontWeights.Medium, "BrushTextPrimary"));
        var state = Type.MultiLine(status, 13, FontWeights.SemiBold, maxLines: 3, foreground: (Brush)FindResource(statusBrushKey));
        state.TextAlignment = TextAlignment.Right;
        Grid.SetColumn(state, 2);
        grid.Children.Add(state);
        return grid;
    }

    private UIElement SectionHeading(string title, string? meta, string? actionText, RoutedEventHandler? action, Thickness? margin = null)
    {
        var grid = new Grid { Margin = margin ?? new Thickness(0, 0, 0, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(TextSingle(title, 16, FontWeights.SemiBold, "BrushTextPrimary"));
        if (!string.IsNullOrEmpty(meta))
        {
            left.Children.Add(TextSingle(meta, 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(8, 4, 0, 0)));
        }
        grid.Children.Add(left);
        if (!string.IsNullOrEmpty(actionText) && action is not null)
        {
            var button = new Button
            {
                Content = actionText,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = (Brush)FindResource("BrushOrange700"),
                Cursor = Cursors.Hand,
                Padding = new Thickness(8, 4, 8, 4)
            };
            button.SetValue(Type.RoleProperty, TypeRole.Small);
            button.Click += action;
            Grid.SetColumn(button, 1);
            grid.Children.Add(button);
        }
        return grid;
    }

    private Border Card(UIElement child, Thickness padding, Thickness? margin = null)
    {
        return new Border
        {
            Style = (Style)FindResource("CardBorder"),
            Padding = padding,
            Margin = margin ?? new Thickness(0),
            Child = child
        };
    }

    private Border Badge(string text, string backgroundKey, string foregroundKey, Thickness? margin = null)
    {
        return BadgeControls.Custom(text, backgroundKey, foregroundKey, margin);
    }

    private Button ActionButton(string text, string styleKey, RoutedEventHandler action, Thickness? margin = null)
    {
        var button = new Button
        {
            Content = text,
            Style = (Style)FindResource(styleKey),
            Margin = margin ?? new Thickness(0),
            ToolTip = text
        };
        button.Click += action;
        return button;
    }

    private TextBlock TextSingle(string value, double fontSize, FontWeight weight, string foregroundKey, Thickness? margin = null)
    {
        return Type.SingleLine(value, fontSize, weight, (Brush)FindResource(foregroundKey), margin);
    }

    private TextBlock TextMulti(string value, double fontSize, FontWeight weight, string foregroundKey, Thickness? margin = null)
    {
        return Type.MultiLine(value, fontSize, weight, foreground: (Brush)FindResource(foregroundKey), margin: margin);
    }

    private StackPanel NewPageContent() => new() { Margin = new Thickness(32, 24, 32, 48) };

    private ScrollViewer ScrollPage(UIElement content)
    {
        return ScrollFactories.ChocoPage(content);
    }

    private Grid PixelMark(double size)
    {
        var mark = new Grid
        {
            Width = size,
            Height = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        for (var index = 0; index < 3; index++)
        {
            mark.RowDefinitions.Add(new RowDefinition());
            mark.ColumnDefinitions.Add(new ColumnDefinition());
        }

        var tiles = new (int Row, int Column, string BrushKey)[]
        {
            (0, 0, "BrushCocoa700"), (0, 1, "BrushOrange400"), (0, 2, "BrushCocoa600"),
            (1, 0, "BrushOrange500"), (1, 1, "BrushOrange200"), (1, 2, "BrushOrange500"),
            (2, 0, "BrushCocoa700"), (2, 1, "BrushOrange400"), (2, 2, "BrushCocoa600")
        };
        foreach (var tile in tiles)
        {
            var block = new Border
            {
                Background = (Brush)FindResource(tile.BrushKey),
                Margin = new Thickness(2),
                CornerRadius = (CornerRadius)FindResource("RadiusSmall")
            };
            Grid.SetRow(block, tile.Row);
            Grid.SetColumn(block, tile.Column);
            mark.Children.Add(block);
        }
        return mark;
    }

    private static Image BlockIcon(int category, double size) =>
        InstanceIconAssets.Create(InstanceIconAssets.AssetForVersionKind(GameVersionCategoryToKind(category)), size);

    private Border Bubble(string speaker, string message, string backgroundKey)
    {
        var stack = new StackPanel();
        stack.Children.Add(TextSingle(speaker, 12, FontWeights.SemiBold, "BrushCocoa600"));
        stack.Children.Add(TextMulti(message, 13, FontWeights.Normal, "BrushTextPrimary", new Thickness(0, 3, 0, 0)));
        return new Border
        {
            Background = (Brush)FindResource(backgroundKey),
            CornerRadius = (CornerRadius)FindResource("RadiusMedium"),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 8),
            Child = stack
        };
    }

}
