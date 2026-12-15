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
    private UIElement BuildHomePage(IReadOnlyList<MinecraftInstance> instances)
    {
        var content = NewPageContent();
        content.Children.Add(TextSingle("欢迎来到 Choco", 24, FontWeights.Bold, "BrushTextPrimary"));
        content.Children.Add(TextMulti("暖暖地，开一局。先添加游戏文件夹，Choco 会自动识别其中的 Minecraft 实例。", 14, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 20)));
        var heroInstance = _services.InstanceCatalog.ResolveCurrentInstance(instances) ?? instances.FirstOrDefault();
        content.Children.Add(BuildCatalogHero(heroInstance));
        content.Children.Add(SectionHeading("我的实例", $"{instances.Count} 个", "查看全部", async (_, _) => await NavigateAsync(LauncherPage.Instances)));
        if (instances.Count == 0)
        {
            content.Children.Add(BuildEmptyGameFoldersCard());
        }
        else
        {
            var cards = new WrapPanel();
            foreach (var instance in instances.Take(6)) cards.Children.Add(BuildInstanceCard(instance, 284));
            content.Children.Add(cards);
        }

        content.Children.Add(SectionHeading("快捷入口", null, null, null, new Thickness(0, 24, 0, 12)));
        var tips = new UniformGrid { Columns = 3 };
        tips.Children.Add(HomeShortcutCard("管理游戏实例", "查看本地所有游戏目录与版本，调整内存、Java 与隔离设置。", "BrushOrange100", () => _ = NavigateAsync(LauncherPage.Instances), new Thickness(0, 0, 12, 0)));
        tips.Children.Add(HomeShortcutCard("下载游戏与资源", "获取原版、加载器，或搜索 Modrinth / CurseForge 社区模组。", "BrushCream200", () => _ = NavigateAsync(LauncherPage.Downloads), new Thickness(0, 0, 12, 0)));
        tips.Children.Add(HomeShortcutCard("检查 Java 运行时", "扫描或手动指定电脑上的 JDK / JRE，为不同版本匹配环境。", "BrushOrange100", async () =>
        {
            await _services.Settings.SaveLastSettingsSectionAsync(SettingsSection.Java);
            await NavigateAsync(LauncherPage.Settings);
        }, new Thickness(0)));
        content.Children.Add(tips);
        return ScrollPage(content);
    }

    private UIElement HomeShortcutCard(string title, string description, string backgroundKey, Action onClick, Thickness? margin = null)
    {
        var stack = new StackPanel();
        stack.Children.Add(TextMulti(title, 14, FontWeights.SemiBold, "BrushTextPrimary"));
        stack.Children.Add(TextMulti(description, 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 6, 0, 0)));
        var border = new Border
        {
            Background = (Brush)FindResource(backgroundKey),
            BorderBrush = (Brush)FindResource("BrushCardBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusLarge"),
            Padding = new Thickness(16),
            Margin = margin ?? new Thickness(0, 0, 12, 12),
            Effect = (System.Windows.Media.Effects.Effect)FindResource("ShadowCard"),
            Cursor = Cursors.Hand,
            Focusable = true,
            Child = stack
        };
        border.MouseEnter += (_, _) => border.BorderBrush = (Brush)FindResource("BrushOrange400");
        border.MouseLeave += (_, _) => border.BorderBrush = (Brush)FindResource("BrushCardBorder");
        border.MouseLeftButtonUp += (_, _) => onClick();
        border.KeyDown += (_, args) =>
        {
            if (args.Key is Key.Enter or Key.Space) { args.Handled = true; onClick(); }
        };
        return border;
    }

    private UIElement BuildCatalogHero(MinecraftInstance? instance)
    {
        var hero = new Border
        {
            Background = (Brush)FindResource("HeroGradient"),
            BorderBrush = (Brush)FindResource("BrushHeroBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusHero"),
            Padding = new Thickness(24),
            Margin = new Thickness(0, 0, 0, 24),
            Effect = (System.Windows.Media.Effects.Effect)FindResource("ShadowCard")
        };
        var layout = new Grid();
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(184) });
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var isRunning = instance is not null && _services.GameLauncher.IsInstanceRunning(instance.Key);
        left.Children.Add(Badge(instance is null ? "开始整理实例" : isRunning ? "运行中" : "当前实例", isRunning ? "BrushSuccessSoft" : "BrushOrange200", isRunning ? "BrushSuccess" : "BrushOrange700"));
        left.Children.Add(TextSingle(instance is null ? "还没有添加游戏文件夹" : _services.InstanceCatalog.GetDisplayName(instance), 20, FontWeights.SemiBold, "BrushTextPrimary", new Thickness(0, 8, 0, 4)));
        left.Children.Add(TextMulti(instance is null ? "选择一个或多个 .minecraft 文件夹，Choco 只读取 versions 中的版本描述。" : $"{instance.LoaderDisplay} · {instance.MinecraftVersion ?? "Minecraft 版本未知"} · {instance.FolderName}", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 0, 0, 12)));
        var actions = new StackPanel { Orientation = Orientation.Horizontal };
        if (instance is null)
        {
            actions.Children.Add(ActionButton("添加游戏文件夹", "PrimaryButton", async (_, _) => await AddGameFoldersFromDialogAsync()));
        }
        else
        {
            var playBtn = ActionButton(isRunning ? "查看运行日志" : "启动游戏", "PrimaryButton", async (_, _) => await StartLaunchInstanceAsync(instance));
            playBtn.IsEnabled = !instance.IsBroken;
            actions.Children.Add(playBtn);
            actions.Children.Add(ActionButton("查看实例", "SecondaryButton", async (_, _) => await OpenInstanceDetailsAsync(instance), new Thickness(8, 0, 0, 0)));
        }
        left.Children.Add(actions);
        Grid.SetColumn(left, 0);
        layout.Children.Add(left);
        UIElement heroArtwork = instance is null || instance.IsBroken || instance.MinecraftVersion is null
            ? PixelMark(72)
            : InstanceIconAssets.CreateForInstance(instance, _services.InstanceCatalog.GetIcon(instance), 68);
        var illustration = new Border
        {
            Background = (Brush)FindResource("BrushCream50"),
            BorderBrush = (Brush)FindResource("BrushCardBorder"),
            BorderThickness = new Thickness(1),
            CornerRadius = (CornerRadius)FindResource("RadiusLarge"),
            Margin = new Thickness(12, 0, 0, 0),
            Padding = new Thickness(12),
            Child = heroArtwork
        };
        Grid.SetColumn(illustration, 1);
        layout.Children.Add(illustration);
        hero.Child = layout;
        return hero;
    }

    private UIElement BuildEmptyGameFoldersCard()
    {
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(PixelMark(44));
        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 12, 0) };
        text.Children.Add(TextMulti("还没有实例", 16, FontWeights.SemiBold, "BrushTextPrimary"));
        text.Children.Add(TextMulti("添加游戏文件夹后，这里会显示扫描到的版本。", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 0)));
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        var add = ActionButton("添加文件夹", "SecondaryButton", async (_, _) => await AddGameFoldersFromDialogAsync());
        add.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(add, 2);
        row.Children.Add(add);
        return Card(row, new Thickness(20), new Thickness(0, 0, 0, 20));
    }

    private UIElement BuildInstanceCard(MinecraftInstance instance, double width)
    {
        var body = new StackPanel();
        UIElement cardArtwork = instance.IsBroken || instance.MinecraftVersion is null
            ? PixelMark(52)
            : InstanceIconAssets.CreateForInstance(instance, _services.InstanceCatalog.GetIcon(instance), 52);
        body.Children.Add(new Border { Background = (Brush)FindResource("BrushOrange100"), CornerRadius = (CornerRadius)FindResource("RadiusMedium"), Height = 92, Child = cardArtwork, Margin = new Thickness(0, 0, 0, 12) });
        if (string.Equals(instance.InstallKind, "modpack", StringComparison.OrdinalIgnoreCase))
            body.Children.Add(Badge("整合包", "BrushOrange200", "BrushOrange700", new Thickness(0, 0, 0, 8)));
        body.Children.Add(TextSingle(_services.InstanceCatalog.GetDisplayName(instance), 16, FontWeights.SemiBold, "BrushTextPrimary"));
        body.Children.Add(TextSingle($"{instance.LoaderDisplay} · {instance.MinecraftVersion ?? "Minecraft 版本未知"}", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 4)));
        body.Children.Add(TextSingle(instance.FolderName, 12, FontWeights.Normal, "BrushTextTertiary", new Thickness(0, 0, 0, 12)));
        var isRunning = _services.GameLauncher.IsInstanceRunning(instance.Key);
        var displayName = _services.InstanceCatalog.GetDisplayName(instance);
        var actions = new Grid();
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var quickLaunch = ActionButton(
            isRunning ? "运行日志" : "启动",
            isRunning ? "SecondaryButton" : "PrimaryButton",
            async (_, args) =>
            {
                args.Handled = true;
                await StartLaunchInstanceAsync(instance);
            });
        quickLaunch.Height = 36;
        quickLaunch.Padding = new Thickness(10, 0, 10, 0);
        quickLaunch.IsEnabled = !instance.IsBroken || isRunning;
        quickLaunch.ToolTip = instance.IsBroken && !isRunning
            ? instance.Error ?? "实例已损坏，无法启动"
            : isRunning ? "查看运行日志" : $"启动 {displayName}";
        System.Windows.Automation.AutomationProperties.SetName(quickLaunch, $"{(isRunning ? "查看运行日志" : "启动")} {displayName}");
        actions.Children.Add(quickLaunch);

        var view = ActionButton("详情", "SecondaryButton", (_, args) =>
        {
            args.Handled = true;
            _ = OpenInstanceDetailsAsync(instance);
        });
        view.Height = 36;
        view.Padding = new Thickness(12, 0, 12, 0);
        System.Windows.Automation.AutomationProperties.SetName(view, $"查看详情 {displayName}");
        Grid.SetColumn(view, 2);
        actions.Children.Add(view);
        body.Children.Add(actions);
        var card = new Border
        {
            Style = (Style)FindResource("InstanceCardStyle"),
            Padding = new Thickness(16),
            Margin = new Thickness(0, 0, 12, 12),
            Child = body,
            Focusable = true
        };
        KeyboardNavigation.SetIsTabStop(card, true);
        card.Width = width;
        card.Cursor = Cursors.Hand;
        card.MouseLeftButtonUp += (_, args) =>
        {
            if (args.OriginalSource is DependencyObject source && IsInsideButton(source)) return;
            _ = OpenInstanceDetailsAsync(instance);
        };
        return card;
    }

}
