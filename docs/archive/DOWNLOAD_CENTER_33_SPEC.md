# Choco Minecraft Launcher · 下载中心 3.3 · 滚动条、版本分类、安装默认值与 HMCL 加载器安装规范

> 3.5 补充：本文默认路径与旧加载器矢量图标已被 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` 覆盖；下载布局、滚动和安装事务继续有效。

> 本文件是 3.2 验收后的修正施工图，不是对下载中心信息架构的重写。3.0 的下载源、缓存、哈希校验、安装草稿、原子提交和安全限制继续有效；3.1 的当前实例、标题栏下载任务入口、独立下载任务页和返回状态继续有效；3.2 的 6 页签、44px 版本行、独立游戏安装页、加载器最新 / 稳定置顶、CurseForge + Modrinth 混合搜索和 64px 资源行继续有效。
>
> 本轮用户验收确认了六组问题：
>
> 1. 除实例页外，所有页面右侧滚动条都不正常：滑块长度不随内容比例变化，滚动一次跳一页，拖动也不平滑。
> 2. 游戏版本列表不应再显示「已安装」；版本列表要改成 PCL2 的「正式版 / 预览版 / 远古版 / 愚人节版」四个可点击展开的分组。
> 3. 四个分组要使用对应的等轴方块图标：正式版草方块、预览版命令方块、远古版圆石、愚人节版金块。
> 4. 游戏安装页的目标文件夹默认使用 CML 自己的文件夹；选择加载器后，如果实例名仍是默认值，自动追加加载器名称，例如 `1.20.1 Forge`；创建实例后默认图标改为铁砧，其他加载器也要有对应图标。
> 5. 按 HMCL 的方式接入真实加载器安装，不能再以「安装器尚未接入」禁用 Forge / NeoForge / LiteLoader / OptiFine。
> 6. 模组下载页把内部检索对象泄露到了筛选框，例如 `CommunityVersionOption ...`、`CommunityCategory { Key = ..., DisplayName = 全部类型, CurseForg... }`；其他页面同类问题要一起修。
>
> **与旧文档冲突时，本文件优先。** 本文件明确覆盖 3.2 §2.1 的「已安装」徽章、§2.3 的默认展开策略、§3.3 的默认文件夹与实例命名、§3.4 的加载器禁用边界，以及 3.0 §4.7 的 PCL2 命名规则和 §10 的加载器安装计划。3.0 的安装事务、下载源、哈希、缓存、安全与回滚继续有效。
>
> **3.4 覆盖：** `docs/DOWNLOAD_CENTER_34_SPEC.md` 已修正本文件落地后验收发现的五处实现缺陷：§2 的方块图标改为直接复制 PCL2 的四枚 64×64 预渲染 PNG，放入 `Assets/Blocks` 作为 WPF `Resource` 打包，不能再用 3×3 点阵或纯色矢量；置顶版本必须保留在正式版分组内；版本行 / 分组头必须整块可点击；下载分类页签必须吸顶；`DisplayMemberPath` + `ItemTemplate` 同时设置导致的五个分类闪退必须修复。本文件 §2 的图标画法、§1 的滚动页布局和 §5 的 ComboBox 落地方式以 3.4 为准，其余继续有效。
>
> **3.5 覆盖（2026-10-25）：** `docs/INSTANCE_DOWNLOAD_35_SPEC.md` 已进一步覆盖本文件 §3.1 的默认目录路径与名称、§3.3 的实例加载器图标，以及所有 `%LOCALAPPDATA%\ChocoMinecraftLauncher` 配置 / 缓存 / 日志路径。默认目录改为 `<CML>`、显示名「默认目录」并置顶；实例加载器图标从矢量改为九枚 PCL2 等轴 PNG；安装页 Hero 随加载器 / OptiFine 动态切换。资产例外从四枚扩展为九枚（本文件提到的「四枚」均按 3.5 §3.2 / §10 理解）。

| 项目 | 内容 |
| --- | --- |
| 文档版本 | 3.3 |
| 日期 | 2026-10-25 |
| 文档性质 | 下载中心 3.3 验收修正施工图，可直接交给实现 AI |
| 适用代码 | `src\ChocoMinecraftLauncher` |
| 目标框架 | WPF / C# / .NET 9 / Windows x64 |
| 上游规范 | `docs/DOWNLOAD_INSTALL_SPEC.md` 3.0、`docs/DOWNLOAD_UI_REFINEMENT_SPEC.md` 3.1、`docs/DOWNLOAD_CENTER_32_SPEC.md` 3.2、`docs/UI_DESIGN_SPEC.md` |
| 参考实现 | PCL2 `<local-ref>\PCL2`（只参考交互）；HMCL `<local-ref>\HMCL`（只参考安装架构与行为，不复制 GPL 代码） |
| 本轮主题 | 全局像素滚动、版本四分组与分类图标、安装页默认文件夹 / 名称 / 实例图标、HMCL 风格加载器安装、ComboBox 对象泄漏 |
| 优先级 | P0：六组问题全部完成；P1：加载器安装必须真实可用，不允许用禁用按钮或假成功绕过 |

---

## 0. 本轮边界与验收目标

### 0.1 用户反馈逐条映射

| 编号 | 用户看到的现象 | 目标状态 | 本文件章节 |
| --- | --- | --- | --- |
| 3.3-1 | 除实例页外，右侧滚动条滑块长度不对，滚动一次跳一页，拖动不平滑 | 所有页面使用像素滚动；滑块长度 = 可视区域 / 全部内容；滚轮 48px / 格；拖动 Thumb 连续移动 | §1 |
| 3.3-2 | 游戏版本列表显示「已安装」 | 版本行、置顶项、Tooltip、自动化名称中都不再出现「已安装」 | §2.1 |
| 3.3-3 | 当前是所有版本平铺或只有部分分组可展开 | 四个分组全部是 44px 可点击组头，点击向下展开；默认全部折叠 | §2.2 |
| 3.3-4 | 版本图标是通用占位块 | 正式版等轴草方块、预览版命令方块、远古版圆石、愚人节版金块；置顶项同图标 | §2.3 |
| 3.3-5 | 安装页目标文件夹默认是当前实例文件夹 | 3.5 起默认使用启动器同级 `<CML>`（显示名「默认目录」，实例在 `<CML>\versions`）；旧 `%LOCALAPPDATA%` 规则已作废 | §3.1 / 3.5 §1–§2 |
| 3.3-6 | 选择加载器后实例名仍是 `1.20.1` | 自动名改为 `1.20.1 Forge`；加载器名不带版本号；用户手动改名后不覆盖 | §3.2 |
| 3.3-7 | 创建后的实例图标仍是通用占位块 | 3.5 起 Forge 铁砧、NeoForge 狐狸、Fabric / Quilt Fabric 方块、LiteLoader 蛋、仅 OptiFine 草径、原版按类别用草 / 命令 / 圆石 / 金块，全部为 PCL2 等轴 PNG | §3.3 / 3.5 §3 |
| 3.3-8 | Forge / NeoForge / LiteLoader / OptiFine 显示「安装器尚未接入」 | 按 HMCL 架构真实安装六类加载器；失败给出真实原因，不伪造成功 | §4 |
| 3.3-9 | 模组筛选框显示 `CommunityVersionOption ...` | 所有记录型选项通过显式 `ItemTemplate` + `ToString()` 显示人类可读文本 | §5 |
| 3.3-10 | 其他页面也可能有同类对象泄漏 | 审计所有 ComboBox / ListBox 的对象选项，统一修复 | §5.3 |

### 0.2 本文件负责什么

1. 统一所有页面的滚动容器、滚动条模板、滚轮步长和滚动位置恢复。
2. 重做游戏版本列表的分组、图标、行内容和排序。
3. 补齐游戏安装页的默认文件夹、自动实例名和实例图标体系。
4. 把 `LoaderInstallService` 从「Fabric / Quilt 专用」扩展成 HMCL 风格的加载器安装框架，真实接入 Forge、NeoForge、Fabric、Quilt、LiteLoader、OptiFine。
5. 修复所有 ComboBox 的内部对象泄漏，并给出自动化检查。
6. 给出代码落点、实施顺序、回归清单和验收标准。

### 0.3 本文件不负责什么

- 不实现 Minecraft 启动核心、Microsoft OAuth、账户系统、Mod 更新、整合包更新保护。
- 不新增一级「加载器」页签；加载器仍然只从 `GameVersionInstall` 页面进入。
- 不重做实例列表、实例详情、设置页的视觉结构；只修滚动条和 ComboBox 泄漏。
- 不把 Java 运行时自动下载塞进本轮；没有可用 Java 时阻止安装并给出明确提示。
- 除 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 明确枚举的九枚 PCL2 等轴 PNG 外，不复制 PCL2 / HMCL 的源代码、类名、注释、纹理、图标或配置文件。HMCL 是 GPL-3.0，只参考其安装流程、格式解析顺序和安全边界，用 Choco 自己的命名和实现重写。

### 0.4 覆盖关系

| 旧规则 | 旧位置 | 3.3 新规则 |
| --- | --- | --- |
| 已安装版本显示「已安装」徽章 | 3.2 §2.1 | 全部删除；版本是否已安装不再出现在下载页 UI |
| 正式版、预览版默认展开；远古版、愚人节版默认折叠 | 3.2 §2.3 | 四个分组统一为可点击组头，默认全部折叠；置顶区保留 |
| 默认文件夹优先当前实例所在文件夹 | 3.2 §3.3 / 3.0 §4.6 | 安装页默认使用 CML 自有游戏目录；其他下载流程不改 |
| `1.21.1-Forge_52.0.1` 式命名 | 3.2 §3.3 / 3.0 §4.7 | 改为 `${MC版本} ${加载器}`，例如 `1.20.1 Forge`；不包含加载器版本号 |
| Forge / NeoForge / LiteLoader / OptiFine 安装器禁用 | 3.2 §3.4 / 3.2 优先级 P1 | 全部接入真实安装；禁止再显示「安装器尚未接入」 |
| ComboBox 只设 `DisplayMemberPath` | UI_DESIGN_SPEC §6.2 | 记录型选项必须显式 `ItemTemplate`，并实现 `ToString()` 兜底 |
| `ScrollPage()` 使用 `CanContentScroll = true` | `MainWindow.xaml.cs` | 改为 `false`，全站像素滚动 |

### 0.5 术语

- **像素滚动**：`ScrollViewer.CanContentScroll = false`，`VerticalOffset` 单位是像素，滑块按 `ViewportSize / ExtentHeight` 计算比例。
- **逻辑滚动**：`CanContentScroll = true`，滚动单位是 `StackPanel` 的子项；高卡片会表现为「一次跳一页」。
- **草稿**：安装期间写在 `<游戏目录>/.choco/drafts/<guid>/` 下的临时版本目录，成功后整体移动到 `versions/<实例名>/`。
- **原子提交**：同一卷内 `Directory.Move`，要么完整出现，要么完全不存在；失败只删除草稿。
- **processor**：Forge / NeoForge 安装器 `install_profile.json` 声明的 Java 处理器，按顺序运行并校验 `outputs` 的 SHA-1。
- **patcher**：OptiFine 安装器内的 `optifine.Patcher`，把 OptiFine 补丁打进基础客户端 JAR。
- **tweakClass**：旧版启动链的 `--tweakClass` 参数，例如 `optifine.OptiFineTweaker`、`com.mumfrey.liteloader.launch.LiteLoaderTweaker`。

---

## 1. 全局滚动条

### 1.1 现象与根因

当前 `MainWindow.ScrollPage()` 的实现是：

```csharp
private static ScrollViewer ScrollPage(UIElement content) => new()
{
    Content = content,
    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
    HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
    CanContentScroll = true,
    Focusable = false
};
```

`CanContentScroll = true` 会启用 WPF 的逻辑滚动：

- 滚动单位是 `StackPanel` 的直接子项，不是像素；
- 页面内容越多，滑块长度按「可见项数 / 总项数」变化，而不是按「可视高度 / 总高度」变化；
- 滚轮和键盘一次移动一个子项；一个子项如果是 100–200px 高的卡片，看起来就是「一次跳一页」；
- 拖动 Thumb 时也会按逻辑项吸附，无法连续平滑移动。

实例页使用的是自己的 `instanceScroll`（`BuildInstanceLibraryPage` 内），没有设置 `CanContentScroll`，默认就是 `false`，所以实例页没有同类问题。这与用户「除了实例页面」的观察完全一致。

另外两个问题会放大症状：

1. `ChocoScrollBar` 模板的 `Track` 没有显式绑定 `ViewportSize`，滑块比例在部分嵌套滚动容器中不正确；
2. `ChocoScrollThumb` 没有最小高度，内容特别长时滑块会缩成几像素，难以拖动。

### 1.2 目标行为

| 行为 | 规定 |
| --- | --- |
| 滚动模式 | 所有页面滚动容器一律 `CanContentScroll = false`（像素滚动） |
| 滑块长度 | `Thumb.ActualHeight ≈ Track.ActualHeight × ViewportSize / ExtentHeight`；误差不超过 2px |
| 滑块最小长度 | 垂直滚动条 `MinHeight = 28`；只有按比例计算小于 28px 时才使用 28px |
| 滚轮 | 每 120 单位滚轮增量滚动 48px；触控板的小增量按比例换算 |
| 拖动 Thumb | 连续 1:1 移动，不按项吸附，不跳页 |
| 点击轨道空白 | 滚动一个可视高度（标准 `PageUp` / `PageDown` 行为），不是跳到底 |
| 键盘 | `PageUp` / `PageDown` 滚动一个可视高度；`Home` / `End` 到顶 / 底 |
| 滚动位置恢复 | 使用像素 `VerticalOffset` 保存和恢复；恢复后夹在 `[0, ScrollableHeight]` |
| 横向滚动 | 页面内容区一律禁用横向滚动；内容必须自适应宽度 |

### 1.3 统一页面滚动容器

在 `Styles/ChocoControls.xaml` 新增：

```xml
<Style x:Key="ChocoPageScrollViewer" TargetType="ScrollViewer">
    <Setter Property="VerticalScrollBarVisibility" Value="Auto" />
    <Setter Property="HorizontalScrollBarVisibility" Value="Disabled" />
    <Setter Property="CanContentScroll" Value="False" />
    <Setter Property="PanningMode" Value="VerticalOnly" />
    <Setter Property="IsDeferredScrollingEnabled" Value="False" />
    <Setter Property="Focusable" Value="False" />
    <Setter Property="IsTabStop" Value="False" />
</Style>
```

`ScrollPage()` 改为：

```csharp
private static ScrollViewer ScrollPage(UIElement content)
{
    var viewer = new ScrollViewer { Content = content, Focusable = false };
    if (Application.Current.TryFindResource("ChocoPageScrollViewer") is Style style)
        viewer.Style = style;
    return viewer;
}
```

必须逐页检查下列创建点，不能只改 `ScrollPage()`：

| 页面 / 容器 | 当前创建位置 | 处理 |
| --- | --- | --- |
| 首页 | `BuildHomePage` 末尾 `ScrollPage(content)` | 自动继承 `ChocoPageScrollViewer` |
| 旧实例配置页 | `BuildInstancesPage` 末尾 `ScrollPage(content)` | 自动继承；如果该页已废弃，保留但不要回退 |
| 实例库主列表 | `BuildInstanceLibraryPage` 的 `instanceScroll` | 保持现有布局，显式补 `CanContentScroll = false`，不要套 `ScrollPage` |
| 实例库来源列表 | `BuildInstanceLibraryPage` 的 `sourceScroll` | 显式补 `CanContentScroll = false` |
| 实例详情 | `BuildInstanceDetailsPage` 直接 `new ScrollViewer` | 套 `ChocoPageScrollViewer`，保留 `Content` |
| 下载中心 | `BuildDownloadsPage` 的 `_downloadScrollViewer = ScrollPage(content)` | 自动继承；保存 / 恢复偏移仍是像素 |
| 下载任务 | `BuildDownloadTasksPage` 的 `ScrollPage(content)` | 自动继承 |
| 游戏安装 | `BuildGameVersionInstallPage` 的 `ScrollPage(content)` | 自动继承 |
| 社区资源详情 | `BuildCommunityProjectDetailsPage` 的 `ScrollPage(content)` | 自动继承 |
| 账户 | `BuildAccountsPage` 的 `ScrollPage(content)` | 自动继承 |
| 设置 | `BuildSettingsPage` 的 `ScrollPage(content)` | 自动继承 |
| AI | `BuildAiPage` 的 `ScrollPage(content)` | 自动继承 |
| 存储错误页 | `BuildStorageErrorPage` 的 `ScrollPage(content)` | 自动继承 |
| 加载器版本列表 | `BuildLoaderVersionList` 的 `new ScrollViewer { MaxHeight = 280 }` | 显式 `CanContentScroll = false`，并应用滚轮行为 |
| 右键菜单 | `ChocoContextMenu` 模板中的 `ScrollViewer` | `CanContentScroll` 从 `True` 改为 `False` |
| ComboBox 下拉 | `ChocoComboBox` 模板 Popup 内的 `ScrollViewer` | 显式 `CanContentScroll = false` |

搜索代码时以 `new ScrollViewer` 和 `ScrollPage(` 为准，确保没有遗漏。新增页面必须使用 `ChocoPageScrollViewer`，代码评审时检查。

### 1.4 `ChocoScrollBar` 模板

当前模板没有绑定 `ViewportSize`，`Thumb` 也没有最小高度。替换为：

```xml
<Style x:Key="ChocoScrollThumb" TargetType="Thumb">
    <Setter Property="OverridesDefaultStyle" Value="True" />
    <Setter Property="Template">
        <Setter.Value>
            <ControlTemplate TargetType="Thumb">
                <Border x:Name="ThumbBorder"
                        Background="{StaticResource BrushScrollThumb}"
                        CornerRadius="5"
                        Margin="2" />
                <ControlTemplate.Triggers>
                    <Trigger Property="IsMouseOver" Value="True">
                        <Setter TargetName="ThumbBorder" Property="Background" Value="{StaticResource BrushScrollThumbHover}" />
                    </Trigger>
                    <Trigger Property="IsDragging" Value="True">
                        <Setter TargetName="ThumbBorder" Property="Background" Value="{StaticResource BrushScrollThumbHover}" />
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>

<Style x:Key="ChocoScrollBar" TargetType="ScrollBar">
    <Setter Property="Width" Value="10" />
    <Setter Property="Background" Value="{StaticResource BrushScrollTrack}" />
    <Setter Property="Template">
        <Setter.Value>
            <ControlTemplate TargetType="ScrollBar">
                <Grid Background="{TemplateBinding Background}" SnapsToDevicePixels="True">
                    <Track x:Name="PART_Track"
                           Orientation="{TemplateBinding Orientation}"
                           IsDirectionReversed="True"
                           ViewportSize="{TemplateBinding ViewportSize}">
                        <Track.DecreaseRepeatButton>
                            <RepeatButton Command="ScrollBar.PageUpCommand"
                                          Focusable="False"
                                          Opacity="0"
                                          Background="Transparent" />
                        </Track.DecreaseRepeatButton>
                        <Track.Thumb>
                            <Thumb x:Name="Thumb"
                                   MinHeight="28"
                                   Style="{StaticResource ChocoScrollThumb}" />
                        </Track.Thumb>
                        <Track.IncreaseRepeatButton>
                            <RepeatButton Command="ScrollBar.PageDownCommand"
                                          Focusable="False"
                                          Opacity="0"
                                          Background="Transparent" />
                        </Track.IncreaseRepeatButton>
                    </Track>
                </Grid>
                <ControlTemplate.Triggers>
                    <Trigger Property="Orientation" Value="Horizontal">
                        <Setter Property="Height" Value="10" />
                        <Setter Property="Width" Value="Auto" />
                        <Setter TargetName="PART_Track" Property="IsDirectionReversed" Value="False" />
                        <Setter TargetName="Thumb" Property="MinHeight" Value="0" />
                        <Setter TargetName="Thumb" Property="MinWidth" Value="28" />
                    </Trigger>
                    <Trigger Property="IsEnabled" Value="False">
                        <Setter Property="Opacity" Value="0" />
                    </Trigger>
                </ControlTemplate.Triggers>
            </ControlTemplate>
        </Setter.Value>
    </Setter>
</Style>
```

要求：

- `ViewportSize` 必须通过 `TemplateBinding` 传给 `Track`，否则滑块比例依赖 `ScrollBar` 内部默认值，在嵌套容器里会偏大或偏小。
- `MinHeight = 28` 是滑块的可拖动下限；正常内容下不得强制 28px 而破坏比例。
- 垂直滚动条宽 10px；Thumb 左右各留 2px，实际可见宽度 6px，符合 Choco 的细滚动条风格。
- 轨道点击保留 `ScrollBar.PageUpCommand` / `PageDownCommand`，不要改成 `ScrollToTop` / `ScrollToBottom`。
- `Opacity = 0` 的 RepeatButton 仍然可以命中测试，不要改成 `Visibility = Collapsed`。

### 1.5 滚轮与触控板

在 `Services` 或 `Controls` 新增 `ChocoScrollBehavior`：

```csharp
public static class ChocoScrollBehavior
{
    public const double DefaultWheelStep = 48;

    public static readonly DependencyProperty WheelStepProperty = DependencyProperty.RegisterAttached(
        "WheelStep", typeof(double), typeof(ChocoScrollBehavior), new PropertyMetadata(DefaultWheelStep, OnWheelStepChanged));

    public static void SetWheelStep(DependencyObject element, double value) => element.SetValue(WheelStepProperty, value);
    public static double GetWheelStep(DependencyObject element) => (double)element.GetValue(WheelStepProperty);

    private static void OnWheelStepChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ScrollViewer viewer) return;
        viewer.PreviewMouseWheel -= OnPreviewMouseWheel;
        if (e.NewValue is double step && step > 0)
            viewer.PreviewMouseWheel += OnPreviewMouseWheel;
    }

    private static void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (e.Handled || sender is not ScrollViewer viewer) return;
        var step = GetWheelStep(viewer);
        var delta = -e.Delta / 120d * step;
        if (Math.Abs(delta) < 0.01) return;
        var target = Math.Clamp(viewer.VerticalOffset + delta, 0, viewer.ScrollableHeight);
        if (Math.Abs(target - viewer.VerticalOffset) < 0.5) return;
        viewer.ScrollToVerticalOffset(target);
        e.Handled = true;
    }
}
```

应用规则：

- `ChocoPageScrollViewer` 样式加 `<Setter Property="local:ChocoScrollBehavior.WheelStep" Value="48" />`；如果 `local` 命名空间不方便，就在 `ScrollPage()` 里调用 `ChocoScrollBehavior.SetWheelStep(viewer, 48)`。
- 嵌套滚动容器（加载器版本列表、ComboBox 下拉、右键菜单）也要设置 48px；如果内层已经滚到尽头，事件不处理，让外层继续滚动。
- 不允许用 `SystemParameters.WheelScrollLines` 的默认值；默认值可能是「一屏」或 3 行，不同机器不一致。
- 触控板的小 `Delta` 按比例计算，不额外做动画；不要用 `DoubleAnimation` 追赶目标值，避免快速滚动时排队和卡顿。

### 1.6 滚动位置恢复

- `GetCurrentScrollOffset()` 仍然返回 `ScrollViewer.VerticalOffset`，改为像素后单位天然一致。
- `RestoreScrollOffsetAfterLoad(double offset)` 必须在页面布局完成后执行：`Dispatcher.BeginInvoke(DispatcherPriority.Loaded, ...)`，然后 `ScrollToVerticalOffset(Math.Clamp(offset, 0, viewer.ScrollableHeight))`。
- 实例库的 `_instanceLibraryScrollOffset` 已经是像素；不要改成逻辑项索引。
- 搜索、筛选、切换页签导致内容高度变化时，恢复值要夹紧，不允许抛异常或滚到负数。
- 从下载任务页、社区详情页返回下载页时，恢复的是进入前的页签 + 像素偏移；与 3.1 的返回状态规则一致。

### 1.7 滚动条验收

- [ ] `ScrollPage()` 返回的 `ScrollViewer.CanContentScroll == false`。
- [ ] 首页、下载、下载任务、游戏安装、社区详情、账户、设置、AI、实例详情都使用 `ChocoPageScrollViewer` 或显式 `CanContentScroll = false`。
- [ ] 实例页主列表仍可正常滚动，布局没有因为统一改样式而变化。
- [ ] 1280×800 下，内容高度约为视口 4 倍时，滑块高度约为轨道的 1/4；误差 ≤ 2px。
- [ ] 滚轮一格滚动约 48px，不是一屏；连续滚轮不会跳项。
- [ ] 拖动 Thumb 从顶部到底部连续移动，不出现「一次一页」的吸附。
- [ ] 点击轨道空白滚动一屏，不是跳到底。
- [ ] 右键菜单、ComboBox 下拉、加载器版本列表的滚动条也按比例显示。
- [ ] 从详情页 / 任务页返回后，滚动位置与离开前一致（像素级，误差 ≤ 2px）。

---

## 2. 游戏版本列表

### 2.1 删除「已安装」

当前 `BuildGameVersionRow()` 的元信息是：

```csharp
info.Children.Add(Text($"  ·  {GameVersionCategoryName(version)} · {version.ReleaseTime.LocalDateTime:yyyy-MM-dd}{(version.IsInstalled ? " · 已安装" : string.Empty)}", 11, FontWeights.Normal, "BrushTextSecondary"));
```

自动化名称也包含：

```csharp
System.Windows.Automation.AutomationProperties.SetName(grid, $"{version.Id}，{GameVersionCategoryName(version)}，{(version.IsInstalled ? "已安装" : "可安装")}");
```

必须删除：

- 版本行文本中的 `· 已安装`；
- 置顶项文本中的 `已安装`；
- Tooltip、AutomationProperties、状态栏、空状态中的 `已安装`；
- 版本列表顶部的「已安装数量」或任何暗示安装状态的徽章；
- 任何根据 `version.IsInstalled` 改变行颜色、图标、按钮文案的逻辑。

`MinecraftVersionEntry.IsInstalled` 可以保留在模型和 `VersionCatalog` 中作为内部信息，但下载页 UI 不得读取它。全局搜索 `已安装` 时，实例详情、整合包安装状态等非版本列表文案可以保留；`LoadGameVersionCatalogAsync`、`BuildGameVersionRow`、置顶区、搜索区必须为零。

版本行只显示：

```text
[分类图标] 1.21.1   · 2024-08-08                    安装 ›
```

置顶项只显示：

```text
[分类图标] 1.21.1
正式版 · 2024-08-08
```

不再显示「已安装」「可安装」「当前实例已拥有」等文案。

### 2.2 四个可点击分组

#### 分组顺序

固定为：

```text
正式版
预览版
远古版
愚人节版
```

不得按数量、发布时间或字母重排。空分组不显示组头。

#### 默认状态

四个分组全部默认折叠。用户点击组头后，内容向下展开；再次点击收起。3.2 §2.3 的「正式版、预览版默认展开」在此废止。

置顶区仍然保留在分组上方（搜索为空时显示），不受分组折叠影响。置顶区顺序仍是：

```text
26.3、26.1、1.21.1、1.20.1、1.19.2、1.18.2、1.16.5、1.12.2、1.7.10
```

置顶版本从「正式版」分组中排除，不重复出现。置顶区隐藏时（搜索有内容），四个分组也不显示，搜索结果平铺。

#### 组头

| 属性 | 规定 |
| --- | --- |
| 高度 | 44px |
| 背景 | `BrushCream50`；hover `BrushOrange100`；展开 `BrushOrange100` |
| 边框 | 1px `BrushCream200`；hover / 展开 1px `BrushOrange300` |
| 圆角 | 10px |
| 内边距 | 左右 14px |
| 标题 | 14px / 600 / `BrushTextPrimary` |
| 数量 | 11px / 400 / `BrushTextTertiary`，显示 `N 个版本` |
| 箭头 | 右侧 12×12 Chevron；折叠朝右，展开朝下；`RenderTransform` 旋转 90°，过渡 120ms |
| 间距 | 组头之间 6px；组头与展开内容之间 4px |
| 点击 | 整个组头可点击，`Cursor = Hand`；`Enter` / `Space` 等价 |
| 自动化 | `AutomationProperties.Name = "正式版，N 个版本，已折叠/已展开"` |

展开内容用普通 `StackPanel`，里面放 44px 版本行；不要用系统默认 `Expander` 的箭头和边框，必须保持 Choco 的卡片风格。可以用自定义 `ToggleButton` + `StackPanel`，也可以重写 `Expander` 模板，但视觉必须按上表。

#### 排序与分类

- 每组内部按 `ReleaseTime` 降序；
- 置顶版本从正式版中移除；
- 愚人节版本优先按已知 ID 识别，再用 4 月 1 日发布时间兜底；
- `type = snapshot` 但 ID 以 `1.` 开头，且不包含 `combat` / `rc` / `experimental` / `pre` 的，按 PCL2 的误分类修正归入正式版；
- 其他未知类型归入远古版，不能默认归入愚人节版。

分类函数建议改为：

```csharp
private static int GameVersionCategory(MinecraftVersionEntry entry)
{
    var id = entry.Id.ToLowerInvariant();
    var isAprilFools = id is "20w14infinite" or "20w14∞" or "3d shareware v1.34"
        or "1.rv-pre1" or "15w14a" or "2.0" or "22w13oneblockatatime"
        or "23w13a_or_b" or "24w14potato" or "25w14craftmine" or "26w14a";
    if (!isAprilFools)
    {
        var release = entry.ReleaseTime.ToUniversalTime().AddHours(2);
        isAprilFools = release.Month == 4 && release.Day == 1;
    }
    if (isAprilFools) return 3;

    if (entry.Type == "snapshot"
        && entry.Id.StartsWith("1.", StringComparison.Ordinal)
        && !id.Contains("combat") && !id.Contains("rc")
        && !id.Contains("experimental") && !id.Contains("pre"))
        return 0;

    return entry.Type switch
    {
        "release" => 0,
        "snapshot" => 1,
        "old_beta" or "old_alpha" => 2,
        "special" => 3,
        _ => 2
    };
}
```

#### 搜索

- 搜索框位于置顶区上方，高度 36，占满可用宽度；
- Placeholder：`搜索版本号，例如 1.21 或 26.3`；
- 只做本地过滤，不发网络请求；
- 匹配规则：版本 ID 包含搜索串，忽略大小写；
- 搜索有内容时：隐藏置顶区、隐藏四个组头，所有匹配项按 `ReleaseTime` 降序平铺；
- 无结果时显示 `没有匹配的版本` + `清除搜索`；
- 清除搜索后恢复置顶区和四个折叠组头。

#### 分组状态保持

- 在同一次 `LoadGameVersionCatalogAsync()` 构建的页面生命周期内，用户展开 / 折叠的状态要保留；
- 搜索输入导致 `Render()` 重绘时，不要把用户已展开的分组重置为折叠；
- 离开下载页再回来，可以重新从全部折叠开始（不要求跨页面持久化）。

### 2.3 分类图标

> **3.4 / 3.5 覆盖：** 本节原有的 24×24 矢量几何、配色表和 `BlockMark` 方案全部作废。实际实现必须按 `docs/DOWNLOAD_CENTER_34_SPEC.md` §1 执行：直接把 PCL2 的版本分类 64×64 预渲染 PNG（`Grass.png`、`CommandBlock.png`、`CobbleStone.png`、`GoldBlock.png`）复制到 `src/ChocoMinecraftLauncher/Assets/Blocks/`，在 csproj 中作为 `Resource` 嵌入程序集，用 `BlockIcon` / `GetBlockIcon` 通过 pack URI 显示。3.5 再增加五枚加载器 PNG（`Anvil.png`、`NeoForge.png`、`Fabric.png`、`GrassPath.png`、`Egg.png`），共九枚按 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 执行。不要新增 `BlockIconService`，不要下载 client jar，不要在运行时渲染。
>
> 硬性边界：
>
> - 只允许复制 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 枚举的九枚 PCL2 等轴 PNG；不得复制 PCL2 的其他图标、源码、XAML 或配置文件；
> - 不得把 Mojang 原版 PNG 提交到仓库或打包进安装包；
> - 不得用纯色矢量三面块、3×3 `Border` 点阵、emoji 或字符画替代；
> - `Grass.png`、`CommandBlock.png`、`CobbleStone.png`、`GoldBlock.png` 保持 64×64 透明背景，原样使用，不重绘、不改色。

使用位置不变：

| 位置 | 尺寸 | 说明 |
| --- | --- | --- |
| 普通版本行左侧 | 24×24 | 由 `BlockIcon(GameVersionCategory(version), 24)` 生成 |
| 置顶版本项左侧 | 24×24 | 与普通行同一图标 |
| 游戏安装页 Hero | 48×48 | 同一张 64×64 位图放大，不另画一套 |
| 搜索结果显示行 | 24×24 | 同上 |

所有图标必须按 `GameVersionCategory(version)` 选择，不能一律草方块。图标从程序集内的 `Assets/Blocks` PNG 同步加载并缓存；资源缺失时保持固定尺寸空白，不得阻塞版本列表。

### 2.4 版本行布局

保留 3.2 的 44px 单行规范，但调整内容：

```text
┌──────────────────────────────────────────────────────────────┐
│ [24 图标] 1.21.1   · 2024-08-08                    安装 ›   │  44px
└──────────────────────────────────────────────────────────────┘
```

- 外层 `Border.Height = 44`；内部 `Grid.Height = 42`；
- 左侧列 28px，图标 24×24 居中；
- 版本号 14px / 600 / `BrushTextPrimary`；
- 元信息 11px / 400 / `BrushTextSecondary`，只显示 `yyyy-MM-dd`；分组已经表达类型，行内不再重复「正式版」；
- 置顶项可以显示 `正式版 · yyyy-MM-dd`，因为它不在分组内；
- 右侧 `安装 ›` 12px / 600 / `BrushOrange700`；
- 行内边距左右 8px；图标与文字间距 8px；
- hover `BrushOrange100`，按下 `BrushOrange200`，边框 hover `BrushOrange300`；
- 整行可点击，`Cursor = Hand`，`Enter` / `Space` 进入安装页；
- 不允许显示「已安装」；
- 不允许恢复两行 `StackPanel`。

`AutomationProperties.Name` 改为：

```csharp
$"{version.Id}，{GameVersionCategoryName(version)}，发布于 {version.ReleaseTime.LocalDateTime:yyyy-MM-dd}"
```

不包含安装状态。

### 2.5 加载、失败与空状态

- 加载中：`正在读取 Mojang 版本清单…`；
- 成功：`来自 Mojang 的真实版本清单 · N 个版本。`；
- 失败：`无法获取版本清单：<message>`，使用 `BrushDanger`，提供重试按钮；
- 无匹配：`没有匹配的版本` + `清除搜索`；
- 不允许为了填满界面生成假版本行；
- 置顶版本只显示真实存在的 ID，缺失就跳过。

### 2.6 版本列表验收

- [ ] `BuildGameVersionRow` 不再引用 `version.IsInstalled`。
- [ ] 全局搜索下载页代码，不出现 `已安装` 文案。
- [ ] 四个组头都显示，名称和顺序固定。
- [ ] 四个组头默认折叠，点击后向下展开，再次点击收起。
- [ ] 组头显示数量，数量等于该组实际行数（不含置顶）。
- [ ] 置顶区仍在，顺序不变，置顶项不重复出现在正式版。
- [ ] 四类图标分别为草方块、命令方块、圆石、金块，24px 下可辨认。
- [ ] 搜索 `1.21` 时置顶区和组头隐藏，结果平铺。
- [ ] 版本行仍是 44px，单行，不换行。
- [ ] 点击任意行进入 `GameVersionInstall` 页面。
- [ ] 返回下载页后页签和滚动位置恢复。

---

## 3. 安装页默认值与实例图标

### 3.1 目标游戏文件夹默认使用 CML 目录

#### 目录定义

> **3.5 覆盖：** 本节旧的 `%LOCALAPPDATA%\ChocoMinecraftLauncher\game`、「Choco 游戏目录」以及“失败不要阻止启动”的规则已全部作废。默认游戏目录改为启动器 EXE 同级根目录 `<CML>`，实例位于 `<CML>\versions`；配置、缓存、日志位于 `<CML>\CMLConfig`；显示名统一为「默认目录」，固定在「游戏文件夹」分组第一位，服务层禁止重命名 / 移出。完整路径、迁移和失败处理见 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §1 / §2。

#### 安装页默认选择

`BuildGameVersionInstallPage()` 中当前是：

```csharp
var current = SelectedDownloadInstance();
var initialFolder = folders.FirstOrDefault(folder => folder.Id == current?.FolderId) ?? folders.FirstOrDefault();
```

改为：

```csharp
var initialFolder = folders.FirstOrDefault(folder =>
        InstanceCatalog.IsDefaultGameFolderPath(folder.Path))
    ?? folders.FirstOrDefault();
```

不再读取 `SelectedDownloadInstance()` 作为默认文件夹。安装页只创建新实例，不应假设用户想装到当前实例所在目录。默认来源判定必须按规范化路径，不能按显示名或 `SortOrder`。

#### 文件夹选择器

- 使用显式 `ItemTemplate`，不能只设 `DisplayMemberPath`；
- 选项显示 `DisplayName`（13px / 600）和路径（11px / 400 /  tertiary，右侧省略）；
- 选中框高度 40，只显示 `DisplayName`，路径放在 Tooltip；
- `GameFolder` 新增 `[JsonIgnore] public string DisplayLabel`，规则：
  1. `DisplayName` 非空 → `DisplayName`；
  2. 否则取路径最后一段；
  3. 再否则返回完整路径；
- `GameFolder.ToString()` 返回 `DisplayLabel`，作为最后兜底；
- 文件夹为空时显示「先去实例页添加游戏文件夹」，并禁用开始安装；正常情况下 CML 目录应已自动创建，不应出现空列表。

### 3.2 默认实例名称

#### 新规则

3.0 §4.7 和 3.2 §3.3 的 PCL2 命名规则在本轮废止。默认名称只由「MC 版本 + 主加载器名称」组成，不包含加载器版本号：

| 选择 | 默认实例名 |
| --- | --- |
| 原版 1.20.1 | `1.20.1` |
| Forge 任意版本 | `1.20.1 Forge` |
| NeoForge 任意版本 | `1.20.1 NeoForge` |
| Fabric 任意版本 | `1.20.1 Fabric` |
| Quilt 任意版本 | `1.20.1 Quilt` |
| LiteLoader 任意版本 | `1.20.1 LiteLoader` |
| 原版 + OptiFine | `1.20.1 OptiFine` |
| Forge + OptiFine | `1.20.1 Forge`（OptiFine 不追加） |
| NeoForge + OptiFine | `1.20.1 NeoForge` |
| Fabric + OptiFine | `1.20.1 Fabric` |

规则：

- 选择加载器卡片后立即更新名称，即使还没有选加载器版本；
- 选择具体加载器版本不改变名称（名称不带版本号）；
- 切换加载器时，如果名称仍是自动值，更新为新加载器名；
- 用户手动编辑名称后，不再自动更新；
- 点击「恢复默认」清除编辑状态，按当前加载器和 OptiFine 状态重新生成；
- 最大 70 字符、非法字符、保留名、结尾空格 / 点、目标文件夹重名检查继续按 3.0 §4.8 执行；
- 摘要区域可以显示加载器版本（例如 `Forge 52.0.1`），但实例名输入框只显示 `1.20.1 Forge`。

#### 自动名基线

只用 `_gameVersionInstallNameEdited` 不够：用户可能手动输入了一个和自动值相同的名称，之后切换加载器却被当成「已编辑」。改为记录自动名基线：

```csharp
private string? _gameVersionInstallAutoName;
private bool _gameVersionInstallNameSuppressed;

private void SetAutomaticInstallName(TextBox input, MinecraftVersionEntry version)
{
    var auto = BuildGameInstallName(version, _gameVersionInstallLoader, _gameVersionInstallOptiFine);
    _gameVersionInstallAutoName = auto;
    if (_gameVersionInstallNameEdited) return;
    _gameVersionInstallNameSuppressed = true;
    input.Text = auto;
    _gameVersionInstallNameSuppressed = false;
}
```

`nameInput.TextChanged`：

```csharp
if (_gameVersionInstallNameSuppressed) return;
_gameVersionInstallNameEdited = !string.Equals(nameInput.Text, _gameVersionInstallAutoName, StringComparison.Ordinal);
```

这样：

- 用户把名称改回自动值后，后续加载器变化仍会跟随；
- 用户输入任何不同的值后，加载器变化不覆盖；
- 程序设置文本时用 `_gameVersionInstallNameSuppressed` 避免误判。

```csharp
private static string BuildGameInstallName(MinecraftVersionEntry version, string? loader, bool optiFine)
{
    var suffix = loader ?? (optiFine ? "OptiFine" : null);
    return suffix is null ? version.Id : $"{version.Id} {suffix}";
}
```

`OpenGameVersionInstall` 初始化时：

```csharp
_gameVersionInstallNameEdited = false;
_gameVersionInstallAutoName = version.Id;
_gameVersionInstallInstanceName = version.Id;
```

切换加载器、切换 OptiFine、点击「恢复默认」都调用 `SetAutomaticInstallName`。

### 3.3 实例图标

> **3.5 覆盖：** 本节原定的 `ChocoMarks.Loader` 24×24 矢量几何、铁砧 / 锻造台 / 织布机 / 拼布 / 羽毛 / 望远镜画法全部作废。实例列表和详情页改为使用 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3 的 PCL2 等轴 PNG：Forge `Anvil.png`、NeoForge `NeoForge.png`、Fabric / Quilt `Fabric.png`、LiteLoader `Egg.png`、仅 OptiFine `GrassPath.png`，原版按版本类别使用 `Grass.png` / `CommandBlock.png` / `CobbleStone.png` / `GoldBlock.png`。不再使用 `Path` 矢量字形，不再用彩色圆角底。

`InstanceIcon` 的 `Kind` / `Value` 数据结构和 `InstanceCatalog.GetIcon()` / `SetIconAsync()` 接口保留；`Value` 仍为 `vanilla` / `forge` / `neoforge` / `fabric` / `quilt` / `liteloader` / `optifine`。显示映射由 `Controls/InstanceIconAssets.cs` 统一完成，实例列表、详情页和安装页共用同一资产缓存。

#### 图标映射

| 加载器 | Value | 资产 |
| --- | --- | --- |
| 原版正式版 | `vanilla` + `Release` | `Grass.png` |
| 原版预览版 | `vanilla` + `Snapshot` | `CommandBlock.png` |
| 原版远古版 | `vanilla` + `Old` | `CobbleStone.png` |
| 原版愚人节版 | `vanilla` + `AprilFools` | `GoldBlock.png` |
| Forge | `forge` | `Anvil.png` |
| NeoForge | `neoforge` | `NeoForge.png` |
| Fabric | `fabric` | `Fabric.png` |
| Quilt | `quilt` | `Fabric.png`（徽章文字仍为 Quilt） |
| LiteLoader | `liteloader` | `Egg.png` |
| 仅 OptiFine | `optifine` | `GrassPath.png` |

#### 安装完成后写入图标

沿用原逻辑：

1. 加载器安装成功、刷新实例库后找到新实例；
2. 调用 `SetIconAsync(instance, new InstanceIcon { Kind = "loader", Value = LoaderIconValue(loader) })`；
3. 原版安装写入 `vanilla`；
4. 写图标失败只记录日志，不让安装失败；下次扫描的 `auto` 推断仍应得到正确图标。

导入实例没有显式图标时，`auto` 根据 `MinecraftInstance.Loader` 和 `OptiFineVersion` 推断；3.5 的 `InferIcon` 必须优先判断 NeoForge，再判断 Forge，并在主加载器为「原版」且存在 OptiFine 时返回 `optifine`。

#### 图标验收

- [ ] 新建 Forge 实例后显示 `Anvil.png` 铁砧，不是矢量 X 或通用块。
- [ ] NeoForge / Fabric / Quilt / LiteLoader / 仅 OptiFine 分别显示狐狸 / Fabric 方块 / Fabric 方块 + Quilt 徽章 / 蛋 / 草径。
- [ ] 原版实例按版本类别显示草方块 / 命令方块 / 圆石 / 金块。
- [ ] 详情页头图标与实例列表完全一致。
- [ ] 图标在 38px / 42px 下不模糊、不变形。
- [ ] `library.json` 中新增实例的 `icon.kind = "loader"`，`icon.value` 为对应小写值。

---

## 4. HMCL 风格加载器真实安装

### 4.1 目标与底线

本轮必须真实接入：

- Forge；
- NeoForge（含 1.20.1 旧坐标和现代坐标）；
- Fabric；
- Quilt；
- LiteLoader；
- OptiFine（可作为主加载器安装，也可叠加在 Forge / Fabric 等之上）。

底线：

1. 不允许再出现「安装器尚未接入」「暂不能安装」的禁用文案作为最终状态；
2. 不允许伪造成功：没有生成完整版本 JSON、没有下载完库、没有通过 processor / patcher 校验，就不能提交实例；
3. 所有安装走草稿 + 原子提交；失败不能留下可被扫描成实例的半成品；
4. 安装器 / processor 只能在受限目录内读写，不能执行任意命令；
5. Java 不满足时阻止安装并给出具体版本要求，不能静默使用不兼容 Java；
6. 不复制 HMCL 的 Java 源码、类名、注释和资源；按本规范的类名和流程重写。

### 4.2 架构与代码落点

把现有 `LoaderInstallService` 拆成「注册表 + 各加载器安装器 + 通用事务」：

```text
Services/Loaders/
  LoaderInstallModels.cs       请求、进度、结果、阶段、组件
  ILoaderInstaller.cs          加载器安装器接口
  LoaderInstallerRegistry.cs   按名称分发
  LoaderInstallContext.cs      本次安装的路径、Java、传输、设置
  InstallTransaction.cs        草稿、提交、回滚、清理
  FabricLikeInstaller.cs       Fabric / Quilt
  ForgeInstaller.cs            Forge 新旧格式
  NeoForgeInstaller.cs         NeoForge 新旧坐标
  LiteLoaderInstaller.cs       LiteLoader 元数据补丁
  OptiFineInstaller.cs         OptiFine patcher
  ProcessorRunner.cs           Forge / NeoForge processor 执行与校验
  JavaRuntimeLocator.cs        Java 探测与版本判断
```

接口建议：

```csharp
public interface ILoaderInstaller
{
    string Loader { get; }
    Task<IReadOnlyList<LoaderVersionEntry>> GetVersionsAsync(string minecraftVersion, CancellationToken ct);
    Task<LoaderInstallResult> InstallAsync(LoaderInstallContext context, CancellationToken ct);
}
```

`LoaderInstallerRegistry` 根据 `Loader` 字符串返回实现；`LoaderInstallService` 只保留对外门面：

```csharp
public Task<IReadOnlyList<LoaderVersionEntry>> GetVersionsAsync(string loader, string minecraftVersion, CancellationToken ct);
public Task<InstallResult> InstallAsync(LoaderInstallRequest request, Action<long, long?, string?>? progress, CancellationToken ct);
```

`LoaderInstallRequest` 扩展为：

```csharp
public sealed record LoaderInstallRequest(
    string GameRoot,
    MinecraftVersionEntry Minecraft,
    string Loader,
    string LoaderVersion,
    string InstanceName,
    string? OptiFineVersion = null,
    bool InstallOptiFine = false);
```

`LoaderVersionEntry` 继续使用：

```csharp
public sealed record LoaderVersionEntry(
    string Loader,
    string Version,
    bool Stable,
    string MinecraftVersion,
    DateTimeOffset? ReleaseTime = null,
    bool Recommended = false);
```

### 4.3 通用安装事务

#### 阶段

所有加载器共用以下阶段，UI 和下载任务页按阶段显示：

```text
Resolving  解析版本与兼容性
Downloading 下载安装器 / 元数据 / 库
Installing  运行 processor / patcher / 生成补丁
Committing  写入元数据并原子移动
Completed   完成
Failed      失败
Canceled    取消
```

#### 草稿

```text
<GameRoot>/.choco/drafts/<guid>/
  versions/<InstanceName>/
    <InstanceName>.json
    .choco/install.json
  work/                  processor 临时文件
  logs/                  本次安装日志
```

- 草稿目录必须在开始前创建，并写入 `.lock` 文件；
- 同一时间只允许一个安装任务修改同一个 `GameRoot`（`SemaphoreSlim` 或文件锁）；
- 基础版本 `versions/<MC>/<MC>.json` 和 `<MC>.jar` 如果不存在，先调用现有 `GameInstallService.InstallAsync()` 安装；基础版本是共享的，失败时保留，不算半成品实例；
- 加载器产物全部写到草稿的 `versions/<InstanceName>/` 和共享 `libraries/`；
- 共享 `libraries/` 的写入必须先写 `.tmp` 再原子 `File.Move`；不允许写一半覆盖已有库。

#### 提交

1. 校验草稿版本 JSON 存在且可解析；
2. 校验所有声明的库文件存在且哈希匹配（有哈希的）；
3. 写入 `.choco/install.json`；
4. 再次检查 `versions/<InstanceName>` 不存在；
5. `Directory.Move(draftVersion, finalVersion)`；
6. `InstanceCatalog.RefreshAsync()`；
7. 按 §3.3 写入实例图标。

#### 回滚

- 任何异常：删除整个草稿目录，不移动任何文件；
- 取消：同回滚，并杀掉正在运行的 processor / patcher 进程树；
- 提交阶段失败：如果 `finalVersion` 尚未出现，删除草稿；如果已经出现但不完整，记录错误并保留现场供诊断，不要静默删除用户目录；
- 启动时清理 `.choco/drafts` 下超过 24 小时且没有活动锁的草稿；不要删除正在使用的草稿。

#### `install.json`

```json
{
  "schemaVersion": 1,
  "kind": "loader",
  "status": "completed",
  "loader": "Forge",
  "loaderVersion": "52.0.1",
  "minecraftVersion": "1.20.1",
  "instanceName": "1.20.1 Forge",
  "optiFineVersion": null,
  "installedAt": "2026-10-25T12:00:00+08:00",
  "components": [
    { "type": "forge", "version": "52.0.1" }
  ]
}
```

- 字段名保持 camelCase；
- `status` 只有 `completed` 才会出现在最终实例目录里；草稿中可以是 `installing`；
- 不要把 CurseForge API Key、临时下载 URL、Java 路径写进 `install.json`。

### 4.4 版本源与端点

所有端点必须 HTTPS；下载走现有 `DownloadTransport`，遵守 `DownloadPolicy` 的官方 / 镜像策略和缓存。

| 加载器 | 版本列表 | 安装器 / 元数据 | 镜像 |
| --- | --- | --- | --- |
| Forge | `https://maven.minecraftforge.net/net/minecraftforge/forge/maven-metadata.xml`，`https://files.minecraftforge.net/net/minecraftforge/forge/promotions_slim.json` | `https://maven.minecraftforge.net/net/minecraftforge/forge/{mc}-{ver}/forge-{mc}-{ver}-installer.jar` | `https://bmclapi2.bangbang93.com/maven/net/minecraftforge/forge/...` |
| NeoForge 现代 | `https://maven.neoforged.net/api/maven/versions/releases/net/neoforged/neoforge` | `https://maven.neoforged.net/releases/net/neoforged/neoforge/{ver}/neoforge-{ver}-installer.jar` | `https://bmclapi2.bangbang93.com/neoforge/version/{ver}/download/installer.jar` |
| NeoForge 旧版 1.20.1 | `.../net/neoforged/forge` | `.../net/neoforged/forge/{ver}/forge-{ver}-installer.jar` | 同上，按 BMCLAPI 可用路径 |
| Fabric | `https://meta.fabricmc.net/v2/versions/loader/{mc}` | `https://meta.fabricmc.net/v2/versions/loader/{mc}/{ver}/profile/json` | `https://bmclapi2.bangbang93.com/fabric-meta/v2/...` |
| Quilt | `https://meta.quiltmc.org/v3/versions/loader/{mc}` | `https://meta.quiltmc.org/v3/versions/loader/{mc}/{ver}/profile/json` | 官方优先；镜像不可用时只用官方 |
| LiteLoader | `https://dl.liteloader.com/versions/versions.json` | 元数据中的 `url` | `https://bmclapi2.bangbang93.com/maven/...` |
| OptiFine | `https://bmclapi2.bangbang93.com/optifine/{mc}` | `https://bmclapi2.bangbang93.com/optifine/{mc}/{type}/{patch}`，或官方 `downloadx` 链接 | BMCLAPI 即镜像；官方优先时解析 `https://optifine.net/downloads` |

要求：

- Forge 版本列表解析 `maven-metadata.xml` 的 `<version>`，格式为 `{mc}-{forge}`；按 `{mc}` 精确过滤；`promotions_slim.json` 提供 `{mc}-recommended` 和 `{mc}-latest`，分别映射 `Stable` / `Recommended` 徽章；
- NeoForge 现代版本号 `21.1.247` 对应 MC `1.21.1`（取前两段 `21.1` → `1.21.1`；`20.4` → `1.20.4`）；1.20.1 走 `net.neoforged:forge` 旧坐标，版本号形如 `1.20.1-47.1.106`；
- Fabric 的 `loader.stable` 映射 `Stable`；Quilt 没有 `stable` 字段时，版本号不含 `-beta` / `-pre` / `-snapshot` 视为稳定；
- 所有版本列表按自然版本降序；同一版本去重；失败时保留错误信息，允许重试，不返回空列表冒充成功。

### 4.5 Fabric / Quilt

现有 `LoaderInstallService` 的 Fabric / Quilt 逻辑保留，重构进 `FabricLikeInstaller`：

1. 读取 profile JSON；
2. 设置 `id = InstanceName`、`inheritsFrom = Minecraft.Id`；
3. 下载 `libraries`，校验每个库的 SHA-1；
4. 写入草稿版本 JSON；
5. 写入 `.choco/install.json`；
6. 原子提交。

补充要求：

- 版本列表从 Meta 读取真实 loader 版本，不使用硬编码；
- 安装器名使用 `Fabric` / `Quilt`，实例名按 §3.2 生成 `1.20.1 Fabric`；
- 不运行外部安装器；
- profile JSON 中的 `mainClass`、`arguments`、`libraries` 必须原样保留；
- 加载器库下载失败时整个安装失败，不允许只写 JSON 就提交；
- 基础版本 Java 要求从 `versions/<MC>/<MC>.json` 的 `javaVersion.majorVersion` 读取。

### 4.6 Forge

#### 版本与安装器

- 按 §4.4 获取版本列表和 installer JAR；
- installer 下载到 `cache/installers/forge/{mc}-{ver}/installer.jar`；
- 尽量校验 Maven 的 `.sha1` sidecar；如果服务端没有 sidecar，记录实际 SHA-1 到日志，不跳过大小校验；
- 安装器必须是有效 ZIP，拒绝路径穿越条目。

#### 两种格式

读取 installer 根目录的 `install_profile.json`：

1. **新格式（1.13+）**：包含 `spec` 字段，使用 `processors`；
2. **旧格式（1.12.2 及更早）**：包含 `install` 和 `versionInfo`，不运行 processor，复制 `install.filePath` 指向的 universal jar。

同时读取 installer 内的 `version.json`（如果存在），它通常比 `install_profile.json` 里的 `versionInfo` 更完整。

#### 新格式流程

1. 解析 `install_profile.json` 的 `minecraft`、`json`、`version`、`path`、`libraries`、`processors`、`data`；
2. 把安装器内 `maven/` 下的库复制到 `libraries/`，路径必须归一化到 `libraries/` 内；
3. 下载 `version.json` 声明的库，校验 SHA-1；
4. 构造 processor 变量：
   - `SIDE = client`
   - `MINECRAFT_JAR = <GameRoot>/versions/<MC>/<MC>.jar`
   - `MINECRAFT_VERSION = <MC>`
   - `ROOT = <GameRoot>`
   - `INSTALLER = <installer.jar>`
   - `LIBRARY_DIR = <GameRoot>/libraries`
   - `data` 中每个键的 `client` 值：
     - `[group:artifact:version]` → 解析为 Maven 路径，必要时下载；
     - `'literal'` → 去掉单引号；
     - `{KEY}` → 递归解析为另一个变量；
5. 对每个 `sides` 包含 `client` 的 processor，按声明顺序：
   - 解析 `jar`（安装器内 `maven/` 或 `libraries/`）；
   - 解析 `classpath` 的每一项；
   - 替换 `args` 中的 `{KEY}`、`[coord]`、`'literal'`；
   - 用外部 Java 运行 processor 主类；
   - 退出码必须为 0；
6. 每个 processor 运行后校验 `outputs`：键是相对 `GameRoot` 的路径，值是 SHA-1；文件不存在或哈希不匹配立即失败；
7. 生成最终版本 JSON：
   - `id = InstanceName`；
   - `inheritsFrom = MC`；
   - 保留 `mainClass`、`arguments`、`libraries`、`logging` 等字段；
   - 写入草稿；
8. 提交。

#### 旧格式流程

1. 读取 `install_profile.install.filePath` 和 `install_profile.versionInfo`；
2. 从 installer 中复制 universal jar 到 `libraries/` 的对应 Maven 路径；
3. 把 `versionInfo` 写成版本 JSON，设置 `id` / `inheritsFrom`；
4. 确认 `mainClass` 和 `--tweakClass net.minecraftforge.fml.common.launcher.FMLTweaker`（或该版本声明的 tweaker）存在；
5. 提交。

#### 版本 JSON 最低要求

- `id` 等于实例名；
- `inheritsFrom` 等于基础 MC 版本；
- `mainClass` 非空；
- `libraries` 至少包含 Forge universal / processor 产物；
- `arguments.game` 或 `minecraftArguments` 包含 Forge 的 tweakClass / launch 参数；
- 不允许写一个只有 `inheritsFrom` 的空壳 JSON。

### 4.7 NeoForge

- 现代 NeoForge 复用 `ForgeInstaller` 的 processor 逻辑，因为 installer 格式与 Forge 新格式同源；
- 1.20.1 使用 `net.neoforged:forge` 旧坐标，版本号 `1.20.1-47.1.106` 形式，installer 文件名为 `forge-{ver}-installer.jar`；
- 现代版本使用 `net.neoforged:neoforge`，版本号 `21.1.247`，installer 文件名为 `neoforge-{ver}-installer.jar`；
- 版本列表必须区分两条坐标，不能把旧版 `forge` 版本混进现代 `neoforge` 列表；
- 安装后 `install.json` 的 `loader` 写 `NeoForge`，`components.type` 写 `neoforge`；
- 图标值 `neoforge`（锻造台），不是 Forge 铁砧。

### 4.8 LiteLoader

LiteLoader 不运行安装器，按 HMCL 的元数据补丁方式生成版本 JSON：

1. 从 `https://dl.liteloader.com/versions/versions.json` 读取数组；
2. 过滤 `gameVersion` 等于目标 MC 的条目；
3. 版本字段映射：
   - `version` → `LoaderVersionEntry.Version`；
   - `snapshot = true` → `Stable = false`；
   - `url` → universal jar 下载地址；
   - `tweakClass` → 默认 `com.mumfrey.liteloader.launch.LiteLoaderTweaker`；
   - `libraries` → 追加库列表；
4. 仅显示 1.5.2–1.12.2 的 LiteLoader 条目；现代版本不显示该加载器；
5. 下载 universal jar，放到 `libraries/com/mumfrey/liteloader/{version}/liteloader-{version}.jar`；
6. 生成版本 JSON：

```json
{
  "id": "1.12.2 LiteLoader",
  "inheritsFrom": "1.12.2",
  "mainClass": "net.minecraft.launchwrapper.Launch",
  "arguments": {
    "game": ["--tweakClass", "com.mumfrey.liteloader.launch.LiteLoaderTweaker"]
  },
  "libraries": [
    {
      "name": "com.mumfrey:liteloader:1.12.2",
      "url": "https://dl.liteloader.com/versions/"
    }
  ]
}
```

7. 如果基础版本 JSON 没有 launchwrapper，补充 `net.minecraft:launchwrapper:1.12` 库；
8. 不运行 LiteLoader installer，不执行 `liteloader.jar` 的 main；
9. 与 OptiFine 组合时，先安装 LiteLoader，再按 §4.9 追加 OptiFine tweak；OptiFine 必须最后安装。

### 4.9 OptiFine

#### 版本与下载

- 从 `https://bmclapi2.bangbang93.com/optifine/{mc}` 获取版本数组；
- 字段：`type`（如 `HD_U`）、`patch`（如 `J1`）、`mcversion`、`dl`、`mirror`；
- 显示名 `HD U J1`；`patch` 以 `pre` / `alpha` 开头视为预览版，`Stable = false`；
- installer URL 优先 `https://bmclapi2.bangbang93.com/optifine/{mc}/{type}/{patch}`；官方优先模式下解析 `https://optifine.net/downloads` 的 `downloadx` 链接，并带 `Referer: https://optifine.net/`；
- 下载到 `cache/installers/optifine/{mc}/{type}_{patch}/installer.jar`；
- installer 必须存在 `Config.class`、`net/optifine/Config.class` 或 `notch/net/optifine/Config.class`。

#### 校验

解析 `Config.class` 的常量池 UTF8 项：

1. 找到字符串 `MC_VERSION`，取紧随其后的 UTF8 常量作为 MC 版本；
2. 找到 `OF_EDITION`，取紧随其后的 UTF8 常量作为 edition；
3. 找到 `OF_RELEASE`，取紧随其后的 UTF8 常量作为 release；
4. 与用户选择的 MC 版本、edition、release 比较；不一致立即失败，不允许安装错版本。

#### patch

1. 复制 installer 到 `libraries/optifine/OptiFine/{mc}_{ver}/OptiFine-{mc}_{ver}-installer.jar`；
2. 从这个副本中删除 `META-INF/mods.toml` 和签名文件（避免 mod 加载器冲突），保持 ZIP 可读；
3. 如果 installer 内有 `optifine/Patcher.class`：
   - 运行 `java -cp <installer> optifine.Patcher <baseJar> <installer> <outputJar>`；
   - `outputJar` 放在 `libraries/optifine/OptiFine/{mc}_{ver}/OptiFine-{mc}_{ver}.jar`；
   - 退出码非 0 或输出不是有效 ZIP → 失败；
4. 否则把 installer 复制为 OptiFine library jar；
5. 处理 launchwrapper：
   - installer 内有 `launchwrapper-2.0.jar` → 复制到 `libraries/optifine/launchwrapper/2.0/launchwrapper-2.0.jar`，追加库；
   - 有 `launchwrapper-of.txt` → 读取版本，复制 `launchwrapper-of-{version}.jar` 到 `libraries/optifine/launchwrapper-of/{version}/`，追加库；
   - 两者都没有 → 追加 `net.minecraft:launchwrapper:1.12`；
6. 读取 `buildof.txt`；如果基础加载器是 Forge 1.17+，要求 build ≥ `20210924-190833`，否则拒绝并提示 OptiFine 版本过旧；
7. 版本 JSON：
   - 保留基础加载器的 `mainClass`；只有当基础是原版 / 旧版 launchwrapper 时才设为 `net.minecraft.launchwrapper.Launch`；
   - 在 `arguments.game` 追加 `--tweakClass optifine.OptiFineTweaker`；
   - 追加 OptiFine library、launchwrapper library；
   - 不覆盖 Forge 的 `--tweakClass`，而是追加；如果有多个 tweakClass，保持基础加载器在前、OptiFine 在后；
8. OptiFine 必须最后安装；如果同时选择 Forge + OptiFine，先完成 Forge，再应用 OptiFine patch；
9. 失败时只删除 OptiFine 产物和草稿中的修改，不影响已安装的基础版本 / 加载器（如果加载器也在同一草稿中，整体回滚）。

#### 兼容性

沿用并明确以下规则：

- OptiFine 不与 NeoForge 组合；
- OptiFine 不与 Forge 1.13–1.14.3 组合；
- OptiFine 不与 Fabric 1.20.5+ 组合；
- OptiFine 与 Forge 组合时，如果元数据声明 `requiredForgeVersion`，必须匹配；不匹配时禁用并显示原因；
- OptiFine 版本必须与 MC 版本一致；
- 无法确认兼容性时，不允许「先装上再说」，必须在 UI 中阻止并说明原因。

### 4.10 Java 运行时

新增 `JavaRuntimeLocator`：

1. 实例设置中的 `JavaPath`（新建实例没有，安装完成后可写）；
2. 全局设置中的 Java 路径（如果后续新增；本轮可以只用候选扫描）；
3. 已知安装目录：
   - `%ProgramFiles%\Java\*`
   - `%ProgramFiles%\Eclipse Adoptium\*`
   - `%ProgramFiles%\Microsoft\jdk-*`
   - `%LOCALAPPDATA%\Programs\Eclipse Adoptium\*`
4. `JAVA_HOME\bin\java.exe`；
5. `PATH` 中的 `java.exe`。

版本判断：

- 运行 `java -version`，同时读 stderr 和 stdout；
- 解析 `version "21.0.1"` / `version "1.8.0_402"`；
- `1.x` 映射为 `x`（1.8 → 8）；
- 取所有候选中满足 `major >= requiredMajor` 的最高版本；
- 没有候选时提示「需要 Java 21，当前没有找到可用的 Java。请安装 Java 21 后重试。」；
- 找到但不满足时提示「需要 Java 21，当前找到 Java 17。请选择兼容的 Java 路径。」；
- 安装页提供「选择 Java 路径」按钮，只用于本次安装；选择后立即重新校验，不写注册表。

### 4.11 Processor 安全

- 只运行 `install_profile.json` 明确声明的 processor；
- 只运行来自所选官方 installer 的 `maven/` 或已校验库中的 processor JAR；
- 所有路径归一化，拒绝 `..`、绝对路径、盘符路径、符号链接；
- processor 的 `args` 使用 `ProcessStartInfo.ArgumentList` 逐项传入，不拼 shell 字符串，不经过 `cmd.exe`；
- 工作目录设为草稿的 `work/` 或 `GameRoot`，不设为用户主目录；
- 重定向 stdout / stderr，写入本次安装日志；
- 单个 processor 超时 10 分钟；取消或超时杀掉整个进程树；
- 处理器结束后校验所有 `outputs` 的 SHA-1；缺失或错误立即失败；
- 不允许 processor 写入 `GameRoot/libraries` 和草稿目录之外的路径；如果 processor 声明了绝对输出路径，拒绝；
- 记录每个 processor 的命令、退出码、耗时和输出摘要，便于用户反馈。

### 4.12 UI 集成

#### 加载器卡片

`BuildGameVersionInstallPage()` 当前对非 Fabric / Quilt 显示：

```text
{loader} 的真实安装流程尚未接入，开始安装会保持禁用。
```

必须删除。改为：

- 所有加载器卡片都可选中；
- 选中后显示 `正在读取版本…`，读取完成后显示「置顶版本 / 全部版本」；
- 读取失败显示具体错误 + `重试`；
- 没有可用版本时显示「这个 Minecraft 版本没有可用的 {loader} 版本」；
- 兼容性不满足时显示原因并禁用该加载器（例如 OptiFine + NeoForge），但这是兼容性禁用，不是「安装器未接入」；
- 不能用一个全局的「尚未接入」状态覆盖所有加载器。

#### 开始安装

`StartGameVersionInstall()` 改为：

```csharp
var taskId = _services.LoaderInstaller.EnqueueInstall(new LoaderInstallRequest(
    folder.Path, version, loader, selected.Version, name.Trim(),
    OptiFineVersion: _gameVersionInstallOptiFine ? selectedOptiFineVersion : null,
    InstallOptiFine: _gameVersionInstallOptiFine));
```

要求：

- 原版（无加载器、无 OptiFine）仍走 `GameInstaller.EnqueueInstall`；
- 原版 + OptiFine 走 `OptiFineInstaller` 的「原版 + patch」路径；
- 加载器 + OptiFine 走「加载器安装 → OptiFine patch」组合；
- 开始前重新校验 Java、目标文件夹、实例名、重名；
- 失败时下载任务页显示错误，不关闭安装页；安装页保留用户选择，允许修改后重试；
- 成功后刷新实例列表，写入图标，提示「实例已创建」；不要伪造「启动游戏」。

#### 任务页

- 任务标题：`安装 1.20.1 · Forge 52.0.1`；
- 进度阶段映射：
  - `Resolving` → 「解析版本」
  - `Downloading` → 「下载文件」
  - `Installing` → 「安装加载器」
  - `Committing` → 「提交实例」
- 失败日志入口可打开本次安装日志；
- 取消任务必须触发 `CancellationToken`，processor / patcher 进程被终止，草稿被清理。

### 4.13 加载器安装验收

#### 通用

- [ ] 六个加载器入口都不再显示「安装器尚未接入」。
- [ ] 每个加载器都能读取真实版本列表，版本号来自官方 / 镜像端点。
- [ ] 安装成功后 `versions/<实例名>/<实例名>.json` 存在且可解析。
- [ ] `inheritsFrom` 正确指向基础 MC 版本。
- [ ] `install.json` 的 `loader` / `loaderVersion` / `minecraftVersion` 正确。
- [ ] 安装失败不会留下 `versions/<实例名>` 目录。
- [ ] 安装取消不会留下可扫描的半成品。
- [ ] 安装日志存在，包含阶段和错误原因。
- [ ] Java 不满足时在开始安装前阻止，并给出具体版本号。

#### 各加载器

- [ ] Fabric：`profile/json` 的库全部下载，`mainClass` 保留，实例可被扫描为 Fabric。
- [ ] Quilt：同上，扫描为 Quilt。
- [ ] Forge 1.20.1：processor 全部退出码 0，`outputs` 哈希全部匹配，版本 JSON 含 Forge 库和启动参数。
- [ ] Forge 1.12.2：旧格式 universal jar 复制成功，版本 JSON 含 FML tweakClass。
- [ ] NeoForge 1.21.1：现代坐标安装成功，扫描为 NeoForge。
- [ ] NeoForge 1.20.1：旧 `net.neoforged:forge` 坐标安装成功。
- [ ] LiteLoader 1.12.2：生成 `com.mumfrey:liteloader` 库和 `LiteLoaderTweaker` 参数，不运行安装器。
- [ ] OptiFine 1.20.1 / 1.12.2：`Config.class` 校验通过，patcher 退出码 0，OptiFine 库和 `--tweakClass optifine.OptiFineTweaker` 存在。
- [ ] Forge + OptiFine：先 Forge 后 OptiFine，最终版本 JSON 同时含 Forge 和 OptiFine 的启动参数；不覆盖 Forge 的 mainClass。
- [ ] 全部安装完成后，实例图标按 §3.3 写入。

---

## 5. ComboBox 内部对象泄漏

### 5.1 根因

`ChocoComboBox` 的模板使用：

```xml
<ContentPresenter
    Content="{Binding SelectionBoxItem, RelativeSource={RelativeSource AncestorType=ComboBox}}"
    ContentTemplate="{Binding SelectionBoxItemTemplate, RelativeSource={RelativeSource AncestorType=ComboBox}}" />
```

当 `ItemsSource` 是记录对象且只设置 `DisplayMemberPath` 时：

- `SelectionBoxItem` 是对象本身；
- `SelectionBoxItemTemplate` 可能为 `null`；
- `ContentPresenter` 回退到 `ToString()`；
- record 默认 `ToString()` 输出 `CommunityVersionOption { Label = ..., VersionId = ... }`、`CommunityCategory { Key = ..., DisplayName = ..., CurseForgeId = ..., ModrinthTag = ... }`、`ChocoMinecraftLauncher.Models.GameFolder`。

这就是模组页和安装页截图里的泄漏。

### 5.2 强制修复

#### 1. 所有记录型选项必须有 `ToString()`

```csharp
public sealed record CommunityCategory(string Key, string DisplayName, int? CurseForgeId, string? ModrinthTag)
{
    public override string ToString() => DisplayName;
}

private sealed record CommunityVersionOption(string Label, string? VersionId, bool IsAll = false)
{
    public override string ToString() => Label;
}

public sealed record SettingOption<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

public sealed class GameFolder
{
    [JsonIgnore]
    public string DisplayLabel
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(DisplayName)) return DisplayName;
            var trimmed = Path.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
            return trimmed.Split(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar)
                          .LastOrDefault(part => !string.IsNullOrWhiteSpace(part)) ?? Path;
        }
    }

    public override string ToString() => DisplayLabel;
}
```

`ToString()` 是最后兜底，不允许作为唯一方案；显式 `ItemTemplate` 仍然必须设置。

#### 2. 所有记录型 ComboBox 必须显式设置 `ItemTemplate`

在 `Styles/ChocoControls.xaml` 增加：

```xml
<DataTemplate x:Key="GameFolderOptionTemplate">
    <StackPanel Orientation="Horizontal">
        <TextBlock Text="{Binding DisplayLabel}" FontSize="13" FontWeight="SemiBold"
                   Foreground="{DynamicResource BrushTextPrimary}" VerticalAlignment="Center" />
        <TextBlock Text="{Binding Path}" FontSize="11" Margin="10,0,0,0" MaxWidth="280"
                   TextTrimming="CharacterEllipsis" Foreground="{DynamicResource BrushTextTertiary}"
                   VerticalAlignment="Center" />
    </StackPanel>
</DataTemplate>

<DataTemplate x:Key="CommunityVersionOptionTemplate">
    <TextBlock Text="{Binding Label}" VerticalAlignment="Center" />
</DataTemplate>

<DataTemplate x:Key="CommunityCategoryTemplate">
    <TextBlock Text="{Binding DisplayName}" VerticalAlignment="Center" />
</DataTemplate>

<DataTemplate x:Key="SettingOptionTemplate">
    <TextBlock Text="{Binding Label}" VerticalAlignment="Center" />
</DataTemplate>
```

每个 ComboBox 创建时设置：

```csharp
ItemTemplate = (DataTemplate)FindResource("GameFolderOptionTemplate")
```

不能只依赖 `DisplayMemberPath`。`DisplayMemberPath` 可以保留作为辅助，但必须有 `ItemTemplate`。

#### 3. ComboBox 模板兜底

`ChocoComboBox` 的 `ContentPresenter` 增加：

```xml
ContentStringFormat="{TemplateBinding SelectionBoxItemStringFormat}"
```

如果后续增加 `ItemTemplateSelector`，同时绑定 `ContentTemplateSelector`。不要删除 `SelectionBoxItemTemplate` 绑定。

#### 4. 文本搜索

对对象选项，设置 `IsTextSearchEnabled = false`，避免 WPF 用 `ToString()` 做前缀搜索时出现意外匹配；需要搜索的下拉框（如文件夹）保留 `IsTextSearchEnabled = true`，但 `TextSearch.TextPath` 指向 `DisplayLabel`。

### 5.3 全量审计

| 位置 | 选项类型 | 当前问题 | 修复 |
| --- | --- | --- | --- |
| 游戏安装页目标文件夹 `folderPicker` | `GameFolder` | 只设 `DisplayMemberPath` | `ItemTemplate = GameFolderOptionTemplate` |
| 旧安装确认弹窗 `SelectGameFolderForInstall` 的 `picker` | `GameFolder` | 只设 `DisplayMemberPath` | 同上 |
| 模组页 Minecraft 版本 `_downloadMinecraftFilter` | `CommunityVersionOption` | 只设 `DisplayMemberPath` | `ItemTemplate = CommunityVersionOptionTemplate` |
| 模组页类型 `_downloadCategoryFilter` | `CommunityCategory` | 只设 `DisplayMemberPath` | `ItemTemplate = CommunityCategoryTemplate` |
| 设置页下载偏好 `DownloadPreferenceRow<T>` | `SettingOption<T>` | 只设 `DisplayMemberPath` | `ItemTemplate = SettingOptionTemplate` |
| 实例设置「版本隔离」 | `SettingOption<InheritChoice>` | 只设 `DisplayMemberPath` | 同上 |
| 实例设置「Java 选择」 | `SettingOption<JavaMode>` | 只设 `DisplayMemberPath` | 同上 |
| 实例设置「内存模式」 | `SettingOption<MemoryMode>` | 只设 `DisplayMemberPath` | 同上 |
| 实例设置「内存优化」 | `SettingOption<InheritChoice>` | 只设 `DisplayMemberPath` | 同上 |
| 实例设置「GC 模式」 | `SettingOption<GcMode>` | 只设 `DisplayMemberPath` | 同上 |
| 实例排序 `sortCombo` | `InstanceSortOption` | 已设 `ItemTemplate` | 保留，检查 `ToString` 不作为唯一显示 |
| 下载来源 / 加载器 / 世界选择 | `string` | 无泄漏 | 不需要改 |
| 资源详情版本 / 加载器 / 来源 | `string` | 无泄漏 | 不需要改 |

审计方法：

```powershell
rg -n "new ComboBox|DisplayMemberPath|ItemsSource =" src/ChocoMinecraftLauncher/MainWindow.xaml.cs
```

每个 `DisplayMemberPath` 都要确认对应 `ItemTemplate`，或确认选项是 `string`。新增 ComboBox 必须按此表执行。

### 5.4 自动化 smoke

在 `tests/ChocoMinecraftLauncher.WindowChecks` 增加：

1. 打开 `Downloads` → `模组`；
2. 等待筛选栏构建完成；
3. 遍历页面内所有 `ComboBox`，对每个 `SelectionBoxItem` 的可视文本做检查；
4. 断言不包含以下字符串：
   - `CommunityVersionOption`
   - `CommunityCategory`
   - `ChocoMinecraftLauncher.Models`
   - `{ Key =`
   - `DisplayName =`
   - `CurseForgeId =`
   - `ModrinthTag =`
   - `SettingOption`
   - `GameFolder`
5. 打开每个下拉框（`IsDropDownOpen = true`），遍历 `ComboBoxItem` 的可视文本，重复同样断言；
6. 打开 `GameVersionInstall` 页面，检查文件夹下拉框不显示 `ChocoMinecraftLauncher.Models.GameFolder`；
7. 打开设置页，检查所有设置下拉框不显示 `SettingOption`。

如果无法直接读取 `SelectionBoxItem` 的渲染文本，使用 `VisualTreeHelper` 找到 `ContentPresenter` 下的 `TextBlock`，拼接 `Text` 后断言。

---

## 6. 代码落点

| 文件 | 改动 |
| --- | --- |
| `Styles/ChocoControls.xaml` | `ChocoPageScrollViewer`、`ChocoScrollBar` / `ChocoScrollThumb`、ContextMenu / ComboBox 的 `CanContentScroll`、选项 `DataTemplate` |
| `MainWindow.xaml.cs` | `ScrollPage()`、所有 `new ScrollViewer`、版本分组与图标、安装页默认值 / 名称 / 图标、ComboBox `ItemTemplate`、加载器卡片与安装入口 |
| `Models/InstanceModels.cs` | `GameFolder.DisplayLabel` / `ToString()`、`InstanceIcon` 注释、实例图标值 |
| `Models/DownloadModels.cs` | `CommunityCategory.ToString()`、必要时补充 `LoaderVersionEntry` 字段 |
| `Models/SettingOptions.cs` | `SettingOption<T>.ToString()` |
| `Services/InstanceCatalog.cs` | `DefaultGameFolderPath`、`EnsureDefaultGameFolderAsync`、`GetIcon`、`SetIconAsync` |
| `Services/JsonInstanceLibraryStore.cs` | 图标字段规范化（未知 kind/value 回退 `auto` / `vanilla`） |
| `Services/DownloadEndpoints.cs` | Forge / NeoForge / LiteLoader / OptiFine 端点与镜像映射 |
| `Services/LoaderInstallService.cs` | 改为注册表门面，保留对外 API |
| `Services/Loaders/*` | 新增各加载器安装器、事务、processor、Java 定位 |
| `tests/ChocoMinecraftLauncher.WindowChecks` | 滚动条比例、版本分组、ComboBox 泄漏、安装页默认值检查 |
| `docs/AI_HANDOFF.md` | 增加 3.3 规范链接、完成状态和代码入口 |
| `README.md` | 增加 3.3 规范链接 |

---

## 7. 建议实施顺序

1. **滚动条**：改 `ScrollPage()`、`ChocoPageScrollViewer`、`ChocoScrollBar`、滚轮行为；这一步独立，先做可以先验收。
2. **版本列表**：删除「已安装」、四分组、分类方块图标（实现按 3.4 §1 使用内置 PCL2 版本分类 PNG）、行布局；3.5 起实例 / 安装页加载器图标改用同一套九枚等轴 PNG。
3. **安装页默认值**：CML 默认目录、自动名基线、`GameFolder.DisplayLabel`。
4. **ComboBox 泄漏**：`ToString()` + 所有 `ItemTemplate` + smoke。
5. **安装事务框架**：抽取 `InstallTransaction`、`ILoaderInstaller`、`LoaderInstallerRegistry`，先把 Fabric / Quilt 迁进去，保持行为不变。
6. **LiteLoader**：元数据补丁路径，最简单，先打通「非 Fabric 加载器」。
7. **Forge / NeoForge**：processor 框架、两种安装器格式、版本源。
8. **OptiFine**：patcher、launchwrapper、tweakClass、兼容性矩阵。
9. **实例图标**：安装完成写入 + 卡片 / 详情渲染 + 导入推断。
10. **回归与发布**：构建、WindowChecks、手动安装矩阵、固定命令打包。

每一步都要能单独构建通过；不要一次性改完再排查。

---

## 8. 回归与验收

### 8.1 构建

```powershell
dotnet build src/ChocoMinecraftLauncher/ChocoMinecraftLauncher.csproj --no-restore
dotnet build tests/ChocoMinecraftLauncher.WindowChecks/ChocoMinecraftLauncher.WindowChecks.csproj --no-restore
```

### 8.2 WindowChecks

```powershell
dotnet run --project tests/ChocoMinecraftLauncher.WindowChecks/ChocoMinecraftLauncher.WindowChecks.csproj -c Release --no-restore
```

新增检查至少覆盖：

- [ ] 每个页面 `ScrollViewer.CanContentScroll == false`；
- [ ] 滚动条 Thumb 比例与 `ViewportSize / ExtentHeight` 一致；
- [ ] 滚轮一格约 48px；
- [ ] 版本列表四个组头存在且默认折叠；
- [ ] 点击组头后版本行出现；
- [ ] 版本行不包含「已安装」；
- [ ] 安装页默认文件夹为 CML 目录；
- [ ] 选择 Forge 后实例名变为 `1.20.1 Forge`；
- [ ] 模组筛选框不包含内部类型名。

### 8.3 手动安装矩阵

至少验证：

| 用例 | 期望 |
| --- | --- |
| 原版 1.20.1 | 创建 `1.20.1`，草方块图标 |
| Forge 1.20.1 | 创建 `1.20.1 Forge`，铁砧图标，processor 日志完整 |
| NeoForge 1.21.1 | 创建 `1.21.1 NeoForge`，NeoForge 狐狸图标 |
| Fabric 1.21.1 | 创建 `1.21.1 Fabric`，Fabric 方块图标 |
| Quilt 1.21.1 | 创建 `1.21.1 Quilt`，Fabric 方块图标 + `Quilt` 徽章 |
| LiteLoader 1.12.2 | 创建 `1.12.2 LiteLoader`，蛋图标 |
| OptiFine 1.20.1 原版 | 创建 `1.20.1 OptiFine`，草径图标 |
| Forge 1.12.2 + OptiFine | 创建 `1.12.2 Forge`，最终 JSON 同时含两者参数 |
| 断网安装 | 失败，草稿清理，任务页显示错误 |
| 取消安装 | 失败状态为 Canceled，草稿清理，无最终目录 |
| Java 17 安装需要 Java 21 的版本 | 开始前阻止，提示具体版本 |

### 8.4 全局检查

```powershell
rg -n "已安装" src/ChocoMinecraftLauncher/MainWindow.xaml.cs
rg -n "安装器尚未接入|尚未接入" src/ChocoMinecraftLauncher
rg -n "DisplayMemberPath" src/ChocoMinecraftLauncher/MainWindow.xaml.cs
rg -n "new ScrollViewer" src/ChocoMinecraftLauncher/MainWindow.xaml.cs
```

要求：

- 第一条：下载页相关位置为零；实例详情等非下载页文案可以保留；
- 第二条：加载器安装 UI 为零；
- 第三条：每个 `DisplayMemberPath` 都有对应 `ItemTemplate` 或选项是 `string`；
- 第四条：每个 `new ScrollViewer` 都显式设置 `CanContentScroll = false` 或使用 `ChocoPageScrollViewer`。

### 8.5 文档校验

- Markdown 链接全部存在；
- 代码围栏成对；
- 修改文件无行尾空格；
- `docs/AI_HANDOFF.md` 顶部固定 HTML 注释保持不变。

### 8.6 打包

代码改动完成后必须按交接文档顶部固定命令打包：

```powershell
dotnet publish src/ChocoMinecraftLauncher/ChocoMinecraftLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/publish/win-x64
```

如果 `win-x64` 被占用，发布到 `artifacts/publish/win-x64-next` 并在交付说明中写替换步骤；不得跳过打包。

---

## 9. 禁止项

- 禁止伪造加载器安装成功，禁止只写一个 `inheritsFrom` 空壳 JSON 就显示「已完成」。
- 禁止继续用「安装器尚未接入」禁用 Forge / NeoForge / LiteLoader / OptiFine；兼容性不允许的除外，必须给出具体原因。
- 禁止把 `CanContentScroll` 改回 `true` 来「修复」滚动条。
- 禁止用 `Thumb.MinHeight` 强制所有页面滑块一样长；比例优先，28px 只是下限。
- 禁止在版本列表恢复「已安装」徽章或任何安装状态文案。
- 禁止只给 ComboBox 设置 `DisplayMemberPath` 就认为修好；必须显式 `ItemTemplate` + `ToString()` 兜底。
- 禁止把 CurseForge API Key 写进代码、日志、截图或提交；加载器安装不得使用 CurseForge Key。
- 禁止复制 PCL2 / HMCL 的源代码、类名、注释、纹理、图标和配置文件；只参考行为与架构。**唯一例外：** 按 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 复制九枚 PCL2 等轴 PNG（`Grass.png`、`CommandBlock.png`、`CobbleStone.png`、`GoldBlock.png`、`Anvil.png`、`NeoForge.png`、`Fabric.png`、`GrassPath.png`、`Egg.png`），只用于版本分类和加载器图标。
- 禁止删除、改写或移动 `docs/AI_HANDOFF.md` 顶部的固定 HTML 注释。
- 禁止跳过构建、WindowChecks 和最终打包。
