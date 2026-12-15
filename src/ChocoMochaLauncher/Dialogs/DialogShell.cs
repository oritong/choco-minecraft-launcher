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
using Type = ChocoMochaLauncher.Controls.Type;

namespace ChocoMochaLauncher;

public partial class MainWindow
{
    private DispatcherTimer? _toastTimer;

    private Window CreateChocoDialogShell(string title, double width, UIElement body)
    {
        var dialog = new Window
        {
            Title = title,
            Owner = this,
            Width = width,
            SizeToContent = SizeToContent.Height,
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Foreground = (Brush)FindResource("BrushTextPrimary"),
            FontFamily = FontFamily
        };
        var surface = new Border
        {
            Background = (Brush)FindResource("BrushPopupSurface"),
            BorderBrush = (Brush)FindResource("BrushCardBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(20),
            Padding = new Thickness(24),
            Effect = (System.Windows.Media.Effects.Effect)FindResource("ShadowMedium"),
            Child = body
        };
        surface.MouseLeftButtonDown += (_, args) =>
        {
            if (args.OriginalSource is DependencyObject source && !IsInteractiveInput(source) && args.ButtonState == MouseButtonState.Pressed)
            {
                try { dialog.DragMove(); } catch (InvalidOperationException) { }
            }
        };
        dialog.Content = surface;
        return dialog;
    }

    private static bool IsInteractiveInput(DependencyObject source)
    {
        while (source is not null)
        {
            if (source is ButtonBase or TextBoxBase or PasswordBox or ComboBox) return true;
            source = VisualTreeHelper.GetParent(source);
        }
        return false;
    }

    private bool? ShowChocoModal(Window dialog)
    {
        ModalScrim.Visibility = Visibility.Visible;
        try
        {
            return dialog.ShowDialog();
        }
        finally
        {
            ModalScrim.Visibility = Visibility.Collapsed;
        }
    }

    private string? ShowNamePrompt(string title, string initial)
    {
        var stack = new StackPanel();
        stack.Children.Add(TextMulti(title, 20, FontWeights.SemiBold, "BrushTextPrimary"));
        stack.Children.Add(TextMulti("只修改 Choco 中显示的名称，不会重命名磁盘上的文件夹。", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 8, 0, 12)));
        var input = new TextBox { Style = (Style)FindResource("LauncherTextBox"), Text = initial, Tag = "请输入名称", MaxLength = 40 };
        stack.Children.Add(input);
        var dialog = CreateChocoDialogShell(title, 460, stack);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 20, 0, 0) };
        footer.Children.Add(ActionButton("取消", "SecondaryButton", (_, _) => dialog.DialogResult = false));
        var ok = ActionButton("保存", "PrimaryButton", (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(input.Text)) return;
            dialog.Tag = input.Text.Trim();
            dialog.DialogResult = true;
        }, new Thickness(8, 0, 0, 0));
        footer.Children.Add(ok);
        stack.Children.Add(footer);
        dialog.Loaded += (_, _) =>
        {
            input.Focus();
            input.SelectAll();
        };
        dialog.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) dialog.DialogResult = false;
            if (args.Key == Key.Enter) ok.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        return ShowChocoModal(dialog) == true ? (string?)dialog.Tag : null;
    }

    private void ShowChocoMessage(string title, string message)
    {
        var dialog = CreateChocoMessageDialog(title, message, false);
        ShowChocoModal(dialog);
    }

    private bool ShowChocoConfirm(string title, string message)
    {
        var dialog = CreateChocoMessageDialog(title, message, true);
        return ShowChocoModal(dialog) == true;
    }

    private Window CreateChocoMessageDialog(string title, string message, bool isConfirm)
    {
        var stack = new StackPanel();
        stack.Children.Add(TextSingle(title, 16, FontWeights.SemiBold, "BrushTextPrimary"));
        stack.Children.Add(TextMulti(message, 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 8, 0, 0)));
        var dialog = CreateChocoDialogShell(title, 440, stack);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
        if (isConfirm)
        {
            footer.Children.Add(ActionButton("取消", "SecondaryButton", (_, _) => dialog.DialogResult = false));
        }
        var primary = ActionButton(isConfirm ? "确认" : "知道了", "PrimaryButton", (_, _) => dialog.DialogResult = true, new Thickness(isConfirm ? 8 : 0, 0, 0, 0));
        footer.Children.Add(primary);
        stack.Children.Add(footer);
        dialog.Loaded += (_, _) => primary.Focus();
        dialog.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) dialog.DialogResult = false;
            else if (args.Key == Key.Enter) dialog.DialogResult = true;
        };
        return dialog;
    }

    private void ShowToast(string message, BannerTone tone = BannerTone.Info)
    {
        ToastText.Text = message;
        var semanticBrush = tone switch
        {
            BannerTone.Success => "BrushSuccess",
            BannerTone.Warning => "BrushWarning",
            BannerTone.Danger => "BrushDanger",
            _ => "BrushInfo"
        };
        Toast.BorderBrush = (Brush)FindResource(semanticBrush);
        Toast.BeginAnimation(UIElement.OpacityProperty, null);
        Toast.Visibility = Visibility.Visible;
        Toast.Opacity = 1;
        if (SystemParameters.ClientAreaAnimation)
        {
            var fadeIn = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160))
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            };
            Toast.BeginAnimation(UIElement.OpacityProperty, fadeIn);
        }
        _toastTimer?.Stop();
        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _toastTimer.Tick += (_, _) =>
        {
            Toast.BeginAnimation(UIElement.OpacityProperty, null);
            Toast.Opacity = 0;
            Toast.Visibility = Visibility.Collapsed;
            _toastTimer?.Stop();
        };
        _toastTimer.Start();
    }

    private void ToastCloseButton_Click(object sender, RoutedEventArgs e)
    {
        _toastTimer?.Stop();
        Toast.BeginAnimation(UIElement.OpacityProperty, null);
        Toast.Visibility = Visibility.Collapsed;
        Toast.Opacity = 0;
    }

    private bool ShowDeleteConfirm(MinecraftInstance instance)
    {
        var body = new StackPanel();
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal };
        titleRow.Children.Add(new Border
        {
            Width = 44,
            Height = 44,
            CornerRadius = new CornerRadius(22),
            Background = (Brush)FindResource("BrushDangerSoft"),
            Child = new System.Windows.Shapes.Path { Data = Geometry.Parse("M6 6H18M9 6V4H15V6M8 9V18M12 9V18M16 9V18M6 6L7 20H17L18 6"), Stroke = (Brush)FindResource("BrushDanger"), StrokeThickness = 1.6, Width = 20, Height = 20, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        });
        titleRow.Children.Add(TextMulti("删除实例？", 20, FontWeights.Bold, "BrushTextPrimary", new Thickness(12, 8, 0, 0)));
        body.Children.Add(titleRow);
        body.Children.Add(TextMulti($"“{_services.InstanceCatalog.GetDisplayName(instance)}”", 14, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(0, 12, 0, 0)));
        var pathText = Type.Mono(instance.Path);
        pathText.Foreground = (Brush)FindResource("BrushTextSecondary");
        pathText.TextTrimming = TextTrimming.CharacterEllipsis;
        pathText.ToolTip = instance.Path;
        body.Children.Add(new Border { Background = (Brush)FindResource("BrushCream200"), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), Margin = new Thickness(0, 8, 0, 0), Child = pathText });
        body.Children.Add(new Border
        {
            Background = (Brush)FindResource("BrushDangerSoft"),
            BorderBrush = (Brush)FindResource("BrushDanger"),
            BorderThickness = new Thickness(3, 0, 0, 0),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 8, 12, 8),
            Margin = new Thickness(0, 12, 0, 0),
            Child = TextMulti("将把整个实例文件夹移到回收站，包括 Mod、资源包、光影包、配置、日志、投影和版本隔离存档。共享存档不会受影响。", 12, FontWeights.Normal, "BrushDanger")
        });
        body.Children.Add(TextMulti("文件会进入 Windows 回收站，可在回收站还原。不会删除同一来源下的其他实例。", 12, FontWeights.Normal, "BrushTextTertiary", new Thickness(0, 12, 0, 0)));
        var dialog = CreateChocoDialogShell("删除实例", 480, body);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 24, 0, 0) };
        var cancel = ActionButton("取消", "SecondaryButton", (_, _) => dialog.DialogResult = false);
        cancel.IsDefault = true;
        footer.Children.Add(cancel);
        var remove = ActionButton("移到回收站", "DangerButton", (_, _) => dialog.DialogResult = true, new Thickness(8, 0, 0, 0));
        footer.Children.Add(remove);
        body.Children.Add(footer);
        dialog.Loaded += (_, _) => cancel.Focus();
        dialog.PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                dialog.DialogResult = false;
            }
        };
        return ShowChocoModal(dialog) == true;
    }

}
