# Choco Mocha Launcher · 前端实现规范 1.0（强制执行）

> 这是给「写前端代码的 AI」的硬性规范，不是讨论稿。
> 上位文档仍然是 `UI_DESIGN_SPEC.md`（视觉 token 与页面设计）；本文件回答的是**「怎么落地」**：组件必须存在哪几个、辅助方法必须怎么签名、字号与间距只能取哪些值、哪些写法一律禁止。
>
> 判定原则：**本文件说的「禁止」是不可协商的**。想突破必须先改本文件，不能在代码里破例。

---

## 0. 先读这一段

现有代码的三个结构性问题是所有「前端烂」的根源：

1. **`MainWindow.xaml.cs` 一个文件 4400 行、程序化构建所有页面。** 改 A 页面必然波及 B 页面，AI 每次改动都在猜上下文。
2. **样式散落在三处且互不一致**：`App.xaml`（PrimaryButton / SecondaryButton / NavigationButton / LauncherTextBox / CardBorder）、`Styles/ChocoControls.xaml`（ContextMenu / ComboBox / ScrollBar / CheckBox / ToolTip 等模板）、`MainWindow.xaml`（内联 `Button.Template`）。同一个「次要按钮」有 3 种写法。
3. **没有共享的排版与尺寸常量。** 字号、行高、内边距全靠 `new Thickness(...)` 现猜，于是同一层级的文字在 8 个页面里有 8 种大小。

所以本规范的第一条不是「改某个页面」，而是**先建立 4 个公共设施**，再让页面只能通过这些设施产出 UI：

| 设施 | 位置 | 作用 |
| --- | --- | --- |
| `StyleKeys` 常量类 | `Controls/StyleKeys.cs`（新） | 所有 `FindResource("…")` 的 key 变成 `const string`，杜绝拼错的字符串 |
| `Type` 排版类 | `Controls/Type.cs`（新） | `Type.H1()` / `Type.Body()` / `Type.Caption()` / `Type.ListTitle()` 等，**页面不再直接写 FontSize** |
| `Spacing` 常量类 | `Controls/Spacing.cs`（新） | 4px 网格常量 + 常用 `Thickness`，**页面不再出现非 4 倍数的数字** |
| `ChocoControls.xaml` 补全 | 现有文件 | 缺的控件模板补齐（见 §3），保证「不存在系统默认外观的控件」 |

这四项是 P0。**在它们完成之前，不要新增任何页面。**

---

## 1. 文件与职责边界

### 1.1 必须拆分的文件

| 现状 | 目标 | 硬性要求 |
| --- | --- | --- |
| `MainWindow.xaml.cs` 4400 行 | 按页面拆成 `Pages/SettingsPage.cs`、`Pages/InstancesPage.cs`、`Pages/DownloadsPage.cs`、`Pages/InstanceDetailsPage.cs`、`Pages/HomePage.cs`、`Pages/AccountsPage.cs`、`Pages/DownloadTasksPage.cs`、`Pages/GameVersionInstallPage.cs`、`Pages/CommunityDetailsPage.cs` | 每个文件 ≤ 600 行；页面之间的跳转只能经由 `NavigationService`（见 1.3） |
| 页面内自建 `Window`（4 处：重命名、删除确认、实例设置、AI 提示） | `Dialogs/` 目录下每个对话框一个类 | 每个对话框必须继承 `DialogShell`（见 1.2），标题字号与内边距**不得**在调用处覆盖 |
| 页面内自建 `ContextMenu` 项 | `Menus/` 或就近的页面 partial | 菜单项文本与顺序必须来自页面常量数组，不允许逐条 `new MenuItem` 散落 |

### 1.2 `DialogShell`（唯一允许的对话框外观）

```csharp
// Dialogs/DialogShell.cs
public abstract class DialogShell : Window
{
    // 固定：Width 440（简单表单）/ 480（确认类）/ 760（设置类），
    //       SizeToContent = Height, ResizeMode = NoResize, WindowStyle = None,
    //       AllowsTransparency = true, Background = Transparent
    // 结构：外层 Border(CornerRadius=20, ShadowLarge) → 内层 Grid(标题行 56 / 内容 * / 底部按钮行 72)
    // 标题：18/600 BrushTextPrimary，左上内边距 24
    // 底部：右对齐按钮组，间距 8，内边距 24
}
```

禁止：直接 `new Window { … }`。禁止在对话框内部再写 `Border { CornerRadius = … }` 外壳。禁止把 `SizeToContent.Height` 用在带 `ScrollViewer` 的内容上（当前 `MainWindow.xaml.cs:4324` 就犯了这个错，会导致内容被裁）。

### 1.3 页面与导航

- 每个页面实现 `ILauncherPage { UIElement Build(); string Title { get; } string Subtitle { get; } }`。
- `NavigationService.Navigate(LauncherPage page, object? state = null)` 是**唯一**跳转入口；禁止页面内直接 `PageHost.Content = ...`（现在有 13 处）。
- 返回状态快照（3.1 的 `PageReturnState`）由 `NavigationService` 统一管理，页面不得自己存滚动位置。

---

## 2. 排版：只允许这 9 个字号

新建 `Controls/Type.cs`：

```csharp
public static class Type
{
    // 字号 / 行高 / 字重，全部来自 UI_DESIGN_SPEC §3.2
    public static TextBlock Display(string s)   // 32 / 40 / Bold
    public static TextBlock H1(string s)        // 24 / 32 / SemiBold     页面主标题
    public static TextBlock H2(string s)        // 20 / 28 / SemiBold     卡片大标题、Hero 标题
    public static TextBlock H3(string s)        // 16 / 24 / SemiBold     卡片标题、区块标题
    public static TextBlock Body(string s)      // 14 / 22 / Normal       正文、按钮
    public static TextBlock BodyStrong(string s)// 14 / 22 / SemiBold     强调、列表主标题
    public static TextBlock Small(string s)     // 13 / 20 / Normal       次要说明、列表副标题
    public static TextBlock Caption(string s)   // 12 / 18 / Medium       元信息、计数、徽章
    public static TextBlock Mono(string s)      // 13 / 20 / Normal + 等宽字体栈（JVM 参数、路径）
}
```

### 2.1 硬性规则

| 规则 | 说明 |
| --- | --- |
| 禁止在页面代码里写 `FontSize =` | 用 `Type.*`；确实需要特例时，在 `Type` 里加一个命名方法，不在页面里写数字 |
| 禁止 `fontSize + 8` 这类计算行高 | 行高由 `Type.*` 内固定 |
| 字号白名单 | `32 / 24 / 20 / 16 / 14 / 13 / 12`（正文最小 12）。**禁止 9 / 10 / 10.5 / 11 / 15 / 18 / 22 / 28** |
| 现有违规必须改 | 资源行简介 10px → 12px `Caption`；资源行 meta 9px → 12px `Caption`；页头 `PageTitle` 18px → 24px；`PageSubtitle` 11px → 13px；页面内 H1 22px（8 处）→ 24px；`FontSize=10.5`（`MainWindow.xaml.cs:3103`）→ 12px |
| 数字与时间 | 使用 `FontFeature` 关闭比例数字不做要求，但计数、进度、版本号必须右对齐或使用等宽数字 |

### 2.2 单行 vs 多行（这是当前最普遍的 bug）

`Text()` 辅助方法现在同时设 `TextWrapping.Wrap` + `TextTrimming.CharacterEllipsis`，**WPF 中 Wrap 下 Trim 完全不生效**，于是长文本必然换行、撑高卡片、把右侧按钮挤出可视区。

拆成两个方法，**必须二选一，不允许「两个都设」**：

```csharp
// 单行：列表行标题、meta、按钮文字、徽章、导航文字、表格单元格
//   TextWrapping = NoWrap, TextTrimming = CharacterEllipsis, ToolTip = 全文
// 多行：说明段落、Hero 简介、空态描述、错误详情
//   TextWrapping = Wrap, MaxLines = 2（默认）, TextTrimming = CharacterEllipsis
```

多行截断在 WPF 里要用 `MaxHeight = 行高 × 行数` 实现，不允许靠 Trim。

**必须改单行的位置**：实例列表标题/副标题（`MainWindow.xaml.cs:2970/2979`）、详情页标题（`:3219/3222`）、资源行标题/简介/meta（`:1183/1185`）、版本行版本号（`:537/538`）、Hero 标题（`:2114/2115`）、下载任务 meta（`:1895`）、`SectionHeading` 的 meta（`:4009`）、`Badge` 文本（`:4044`）、`CompactBadge`（`:1206`）。

---

## 3. 控件：不存在「系统默认外观」

`ChocoControls.xaml` 必须提供以下模板，并在 `App.xaml` 注册为**隐式样式**（无 `x:Key`，`TargetType` 隐式生效）。缺一个就等于是系统蓝/系统白漏出来。

### 3.1 必须补齐（P0，当前全缺）

| 控件 | 现状 | 必须做 |
| --- | --- | --- |
| `Button`（隐式） | 无 → 16 处按钮走 Aero2 默认模板，hover 是系统蓝 | 隐式样式 = 无边框、透明底、`Padding 12,0`、hover `BrushCream200`、键盘焦点 `BrushOrange300` 1px 描边 |
| `ProgressBar` | 只本地设 Background/Foreground，indeterminate 时是系统绿色扫光 | 自绘：轨道 `BrushCream200`、圆角 full、高度 6、确定态橙色实心 `BrushOrange500`、不确定态 `BrushOrange300→500` 渐变循环 1100ms |
| `PasswordBox` | 完全未主题化（白底 + 系统蓝焦点） | 与 `LauncherTextBox` 完全一致的外观（含 placeholder、焦点橙描边、Caret 颜色） |
| `TextBox`（隐式） | 只有 keyed 的 `LauncherTextBox`，有 1 处漏用（`:3753`） | 隐式样式复用 `LauncherTextBox` 模板，页面可省掉 Style 设置 |
| `Expander` | 系统三角 + 灰边框（2 处使用） | 自绘：头部高 44、右侧箭头 12×12（展开旋转 90°、120ms）、无边框、内容区无缩进 |

### 3.2 必须新增（P1）

| 控件 | 规格 |
| --- | --- |
| `ChocoIconButton` | 32×32，圆角 8，图标用 `Path` 20×20 或矢量，hover `BrushCream200`，按下 `BrushCream300`，禁用 opacity 0.4。**所有行内图标按钮必须用它**（现 `⋯` 是 28×28 手搓） |
| `ChocoSearchBox` | 组合控件：`TextBox` + 左侧 16×16 放大镜 + placeholder + **caret 行为只写一次**（现在这段逻辑被复制了两份，见 `:2321` 与 `:2560`） |
| `ChocoComboBox` 工厂方法 | `Controls/Factories.cs` → `ComboBox ChocoComboBox(IEnumerable items, double width = double.NaN)`，内部固定 `Style/ItemContainerStyle/Height 40`。**页面禁止再手写这 3 个属性**（现在有 10 处复制的 `Height=38`） |
| `ChocoSegmentedTabs` | 分段页签：容器高 40、`BrushCream200` 底、圆角 12、内边距 4；项高 32、圆角 8、选中 `BrushOrange500` 底 + `BrushTextOnDark` 字、未选中透明 + `BrushCocoa600` 字。**下载中心 6 页签、设置页锚点之外的页签一律用它**（现在是用 `PrimaryButton`/`SecondaryButton` 冒充，高度 44/40 混用导致行高抖动） |
| `ChocoBanner` | 语义横幅：左侧 3px 色条 + 24px 图标槽 + 标题 14/600 + 说明 13/20 + 可选右对齐操作。用于错误、警告、成功提示，替代现在各处手搓的 `InfoCard` 变体 |

### 3.3 徽章：只允许一套

现在有 `CompactBadge`（高 12、字号 9、圆角 3）、`Badge`（实际高 28、圆角 8）、手写徽章三种。

统一为 `Controls/Badges.cs`：

```csharp
Badge.Neutral(string)   // BrushCream200 / BrushCocoa700
Badge.Orange(string)    // BrushOrange100 / BrushOrange700
Badge.Success(string)   // BrushSuccessSoft / BrushSuccess
Badge.Warning(string)   // BrushWarningSoft / BrushWarning
Badge.Danger(string)    // BrushDangerSoft / BrushDanger
Badge.Loader(string kind) // 中性底 + 6px 彩点（颜色见 UI_DESIGN_SPEC §6.4）
```

规格：高 20、圆角 full、内边距 0 8、字号 12/500、单行 NoWrap。**禁止再出现高 12 的小徽章。**

---

## 4. 间距：4px 网格，只有 10 个值

`Controls/Spacing.cs`：

```csharp
public const double Xs = 4, Sm = 8, Md = 12, Lg = 16, Xl = 20, Xxl = 24, Xxxl = 32, X4 = 40, X5 = 48, X6 = 64;
// 常用组合
public static readonly Thickness PagePadding   = new(32, 24, 32, 48);  // 页面内容区
public static readonly Thickness CardPadding   = new(20);              // 卡片内
public static readonly Thickness CardGap       = new(0, 0, 0, 16);     // 卡片之间
public static readonly Thickness SectionGap    = new(0, 0, 0, 32);     // 区块之间
public static readonly Thickness LabelGap      = new(0, 0, 0, 8);      // 标题与内容
```

### 4.1 硬性规则

| 规则 | 说明 |
| --- | --- |
| `new Thickness(...)` 的数字只能来自白名单 | `0 4 8 12 16 20 24 32 40 48 64`。**禁止 5 6 7 9 10 11 13 18 26 28 34** |
| 页面内边距 | 统一 `32, 24, 32, 48`（宽 < 1100 时左右改 24）。当前实例页是 `24, 20, 24, 24`，**改** |
| 卡片内边距 | 统一 20。当前有 12/14/16 三种，**改** |
| 卡片间距 | 统一 16。当前有 5/6/10，**改** |
| 区块间距 | 统一 32。当前首页是 28，**改** |
| 行高 | 导航项 44（侧栏）/ 36（设置页锚点）、列表行 56、资源行 64、版本行 44、Java 行 64、页签项 32、按钮 40（次要）/ 44（主要）、图标按钮 32。**必须写死，不允许内容撑高** |
| 控件高度 | `ComboBox / TextBox / PasswordBox / 搜索框 = 40`。当前有 36/38 各若干处，**改** |

---

## 5. 颜色：只能来自 `FindResource("Brush…")`

| 规则 | 说明 |
| --- | --- |
| 禁止字面量 | 禁止 `#RRGGBB`、`Color.FromRgb`、`Brushes.*`（`Brushes.Transparent` 允许，用于命中层） |
| 禁止在 XAML 内联写颜色 | `MainWindow.xaml:141` 等处的内联 `Foreground="{StaticResource BrushTextPrimary}"` 允许；但内联 `<Button.Template>` 不允许（见 §1.1） |
| 语义色 | 成功 `BrushSuccess`、警告 `BrushWarning`、危险 `BrushDanger`、信息 `BrushInfo`；对应浅底 `BrushSuccessSoft` / `BrushWarningSoft` / `BrushDangerSoft` / `BrushInfoSoft`（后四个当前**不存在**，需在 `App.xaml` 补 token） |
| 字体 | UI 字体栈在 `App.xaml` 的 `Window.FontFamily` 统一设一次：`MiSans, HarmonyOS Sans SC, Noto Sans SC, Microsoft YaHei UI`；等宽只在 `Type.Mono` 内用 `JetBrains Mono, Cascadia Code, Consolas`。**禁止在页面写 `new FontFamily("Consolas")`** |

---

## 6. 滚动：一律像素滚动，并且只有一种写法

### 6.1 唯一允许的滚动容器

```csharp
// Controls/ScrollFactories.cs
ScrollViewer ChocoPage(UIElement content)      // 页面级：样式 ChocoPageScrollViewer + WheelStep 48 + IsTabStop=false
ScrollViewer ChocoNested(UIElement content, double maxHeight, int tabIndex)
```

页面里 **禁止** 手写 `new ScrollViewer { … }`。当前 3 处不合规：实例源栏（`:2492`）、实例列表（`:2625`，且让它进 Tab 序列）、加载器版本列表（`:907`）。

### 6.2 硬性属性

- `CanContentScroll = false`（像素滚动）
- `HorizontalScrollBarVisibility = Disabled`
- `Focusable = false`、`IsTabStop = false`（页面级滚动器不得抢 Tab 焦点）
- 滚轮步长 48（由 `ChocoScrollBehavior` 统一保证）
- 滚动条宽 10、Thumb 最小 28、圆角 5，hover 加深（当前 `ChocoScrollThumb` **缺 hover/drag 触发器**，需补）

### 6.3 列表虚拟化

超过 50 行的列表必须用 `ListBox` + `VirtualizingStackPanel`（`VirtualizationMode = Recycling`、`ScrollUnit = Pixel`）。

当前实例列表用 `StackPanel` 塞进 `ScrollViewer`（`:2625`），**200 个实例就会明显卡**。这是 P1 必须改的。

---

## 7. 命中区域与焦点（§6.16 的落地版）

| 规则 | 实现要求 |
| --- | --- |
| 整行可点 | 交互面是最外层 `Border`/`Button`，`Background` **必须非空**（透明也要写 `Brushes.Transparent`），`Focusable = true`，`KeyboardNavigation.SetIsTabStop(true)`，`Cursor = Hand` |
| 键盘等价 | `Enter` **和** `Space` 都要处理（当前实例行只处理了 Enter） |
| 行内按钮 | 点击必须 `args.Handled = true`；外层行不得再叠加 `MouseLeftButtonUp` 造成双触发（现在靠 `IsInsideButton` 兜，属于补丁） |
| 焦点可见 | 键盘焦点必须有 2px `BrushOrange300` 描边（`IsKeyboardFocused` 触发器），鼠标 focus 不显示 |
| 自动化 | `AutomationProperties.Name` 挂在**交互元素**上，不是内部 TextBlock |
| hover | 只改 `Background` / `BorderBrush`，位移 ≤ 1px，**禁止缩放、禁止弹 Tooltip、禁止动画超过 160ms** |
| 禁止死交互 | 视觉上是按钮的地方必须可点。当前 `MainWindow.xaml.cs:2855` 的 `⋯` 只挂了 ContextMenu，左键点击无反应，**必须改成点击也打开菜单** |

---

## 8. 空态 / 加载态 / 错误态

三类状态必须**成套**存在，不允许只有文本：

| 状态 | 规格 | 当前缺口 |
| --- | --- | --- |
| 骨架屏 | 延迟 300ms 才显示（快速加载不闪）；列表骨架 = 3 条行高同真行的占位块，背景 `BrushCream200`，圆角同上，带 1200ms 呼吸动画 | 实例扫描（`:2904`）、社区搜索（`:1340`）直接掉到文本空态 |
| 空态 | 72px 插画/`PixelMark` + H3 标题 + Small 说明 + 可选主按钮；居中，上下内边距 48 | 实例页 4 种空态只实现了 2 种文案分支 |
| 错误态 | `ChocoBanner(Danger)`：标题 + 原因 + 「重试」按钮；页面级错误保留页面骨架，不整页替换 | 只有行内 InfoCard，无页面级 |
| Toast | 右上角、距顶 16 距右 24、宽自适应最大 360、`BrushCocoa800` 底 + 左侧 3px 语义色条 + 13px 正文、4s 自动消失、可点击关闭 | 现在在**右下角**、无图标无语义条、3.6s、不能手动关 |

---

## 9. 尺寸与布局约束

| 规则 | 说明 |
| --- | --- |
| `Grid` 列宽 | 内容可变的文本列必须 `Width="*"` 或 `1*`，**禁止对可能超长的文本用 `Auto`**。当前详情页 header（`:3198`）用 `Auto` 装标题，长实例名会把启动按钮挤出屏幕 |
| 行内排版 | 「图标 + 标题 + 右侧操作」用 `Grid`（`Auto` / `*` / `Auto`），**禁止**用横向 `StackPanel` 装可变长文本（会无限宽测量，既不省略也不换行，直接把右侧元素推出） |
| 固定宽度 | 源栏 216、页头搜索 280（<1100 时 220）、排序下拉 190（<1100 时 156）、计数自适应；筛选栏在 1024 宽下必须完整可见（当前 496 < 518 溢出） |
| 滚动条占位 | 页面滚动条出现时内容宽度会缩 10px，横向对齐的卡片必须靠外层 `Grid` 撑满视口（社区行图标的旧 bug 就是这个），不允许 `ScrollViewer.Content = 固定宽元素` |
| 窗口最小 | 1024×640；所有页面在此尺寸下无横向裁切、无元素重叠、无文字被切 |

---

## 10. 一致性与去重

| 必须抽公用 | 说明 |
| --- | --- |
| 搜索框 caret 逻辑 | 两份复制（`:2321` / `:2560`）→ `ChocoSearchBox` |
| ComboBox 构造 | 10 处复制 → `ChocoComboBox()` 工厂 |
| 列表分割线 | `Border { BorderBrush = BrushCream200, BorderThickness = (0,0,0,1) }` 出现 3 次 → `ListDivider()` |
| 徽章 | 3 套 → `Badge.*`（见 §3.3） |
| 对话框外壳 | 4 套 → `DialogShell`（见 §1.2） |
| 区块小标题 | `Text(x, 11, Tertiary, 10,0,0,4)` 出现 6 次 → `Type.SectionLabel()` |
| 页面标题 + 副标题 | 8 处 H1 各自拼 → `PageHeader(title, subtitle)` |

### 10.1 死代码必须删除

以下方法**当前无任何引用**（约 250 行）且与现行页签规范冲突，属于「AI 改错地方」的主要风险源，必须删除：
`BuildHero`、`BuildEmptyInstancesCard`（旧）、`BuildProfileCard`、`BuildInstancesPage`（旧）、`BuildProfileRow`、`BuildHeroErrorCard`、`BuildHeroIllustration`、`RefreshDownloadTargetPickers`、`OrderedDownloadInstances`。

删除前用 `rg` 确认零引用；删除后必须能编译并跑通 `WindowChecks`。

---

## 11. 具体的「必改清单」（按收益排序，供 AI 逐条做）

每条都是独立可提交的单元，做完一条跑一次 `WindowChecks` + `MetadataChecks`。

| # | 内容 | 涉及位置 |
| --- | --- | --- |
| 1 | 补 `Button` / `TextBox` / `PasswordBox` / `ProgressBar` / `Expander` 隐式样式 | `ChocoControls.xaml`、`App.xaml` |
| 2 | 新建 `Type` / `Spacing` / `StyleKeys`，把 `Text()` 拆成单行/多行两个方法，并替换全部调用点 | 全项目 |
| 3 | 字号归位：PageTitle 24、PageSubtitle 13、页面 H1 24、资源行 12、去掉 9/10/10.5/11 号字 | `MainWindow.xaml:141`、`MainWindow.xaml.cs` 20 处 |
| 4 | 徽章统一为 `Badge.*`（高 20、12/500） | `:1206`、`:4042`、`:3103` |
| 5 | 按钮高度统一：次要 40 / 主要 44 / 图标 32，新增 `ChocoIconButton` | `:2855`、`:3752`、`:451` |
| 6 | ComboBox / 输入框全部 40（去掉 10 处 `Height=38`、2 处 36） | `:1027` 等 12 处 |
| 7 | 下载中心页签改用 `ChocoSegmentedTabs`（40/32），版本行统一 44 | `:358`–`:378`、`:531`、`:560` |
| 8 | 实例页：内边距 `32,24,32,48`、源栏 216、行高 76、`ListBox` 虚拟化 | `:2458`、`:2492`、`:2625`、`:3025` |
| 9 | 实例源栏行补 hover / 选中橙条 / `AutomationProperties` | `:2708` |
| 10 | 骨架屏 + Toast 改右上角 + 页面级错误 Banner | `:2904`、`:1340`、`MainWindow.xaml:165` |
| 11 | 删除 §10.1 的死代码，抽 `ChocoSearchBox` / `ChocoComboBox` / `ListDivider` | 见 §10.1 |
| 12 | 设置页改两栏锚点（P0，见 `JAVA_SETTINGS_SPEC.md` §6.1） | `:3711` |

---

## 12. 验收：AI 交活前必须自检这 12 条

> 逐条勾选表在 `docs/FRONTEND_REVIEW_CHECKLIST.md`（A–J 共 62 条，含交付说明模板）。本节给出可自动断言的脚本版，清单用于人工兜底。


每一条都能用脚本或 `WindowChecks` 自动断言，**不通过不得交付**：

1. `rg "FontSize\s*=\s*" src/ChocoMochaLauncher` 只允许出现在 `Controls/Type.cs`。
2. `rg "new Thickness\([^)]*\b(5|6|7|9|10|11|13|18|26|28|34)\b"` 无命中。
3. `rg "Brushes\.(?!Transparent)"` 无命中（除 `Controls/` 下的工厂）。
4. `rg "#[0-9A-Fa-f]{6}" src/ChocoMochaLauncher --glob '!*.xaml'` 无命中。
5. `rg "DisplayMemberPath"` 全项目 0 命中（3.4 已定，不得回退）。
6. `rg "TextWrapping\.Wrap"` 与 `TextTrimming` 不得在同一处同时出现。
7. 所有 `ScrollViewer` 都通过 `ChocoPage` / `ChocoNested` 创建：`rg "new ScrollViewer"` 只允许在 `Controls/ScrollFactories.cs`。
8. 所有 `ComboBox` 的 `Height` 为 40：`WindowChecks` 增加断言。
9. 所有可点击行的 `Background` 非空且 `Focusable == true`：`WindowChecks` 遍历断言。
10. 1024×640 下每页无横向溢出：`WindowChecks` 断言 `ScrollViewer.ExtentWidth <= ViewportWidth + 1`（已有 1 条，扩展到全部页面）。
11. 每个页面都有空态与骨架屏方法：静态检查 `Build*Page` 类文件中存在 `Skeleton` 与 `Empty` 调用。
12. `MainWindow.xaml.cs` 行数持续下降：每轮交付记录行数，**不得高于上一轮**。

---

## 13. 明确禁止的写法（AI 常犯）

| 禁止 | 原因 |
| --- | --- |
| 在页面里写 `new Border { CornerRadius = new CornerRadius(12) }` 当卡片 | 用 `Card()` 或 `CardBorder` 样式 |
| 用 `PrimaryButton` / `SecondaryButton` 当页签或导航项 | 高度与内边距语义不对，导致行高抖动 |
| 用 `Text()` 的默认 Wrap 输出列表行文字 | 撑高/撑宽，见 §2.2 |
| `Grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto })` 装文本 | 长文本撑破布局 |
| 横向 `StackPanel` 里放 `TextBlock` + 右侧按钮 | 无宽度约束，按钮被挤出 |
| 在 `ScrollViewer.Content` 放定宽元素 | 横向裁切（社区图标 bug 的根因） |
| 手写 `new ScrollViewer` | 样式与滚轮步长不一致 |
| 手写 `new Window` 弹窗 | 外观分裂，见 §1.2 |
| 为单个页面重写 `Button.Template` | 内联模板无法统一 hover/focus |
| `async void` 事件处理器不包 `try/catch` | 3.4 闪退的根因 |
| 为了让某处好看而临时调字号/间距 | 违反 §2/§4，属于回归 |
