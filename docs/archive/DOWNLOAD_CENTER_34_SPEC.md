# Choco Minecraft Launcher · 下载中心 3.4 · 图标、置顶分组、命中区域、吸顶页签与崩溃修复规范

> 3.5 补充：3.4 四枚版本分类方块继续使用；加载器资产扩展至 3.5 明确列出的九枚 PNG，路径和动态安装页图标以 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` 为准。

> 本文件是 3.3 验收后的修正施工图，不是对下载中心信息架构的重写。3.0 的下载源、缓存、哈希校验、安装草稿、原子提交和安全限制继续有效；3.1 的当前实例、标题栏下载任务入口、独立下载任务页和返回状态继续有效；3.2 的 6 页签、44px 版本行、独立游戏安装页、加载器最新 / 稳定置顶、CurseForge + Modrinth 混合搜索和 64px 资源行继续有效；3.3 的像素滚动、滚动条比例、四分组、CML 默认游戏目录、`MC版本 加载器` 自动命名、加载器图标和 HMCL 风格安装架构继续有效。
>
> 本轮用户验收确认了五组实现缺陷：
>
> 1. 版本列表的“分类图标”实际是 3×3 小方块点阵，不是等轴渲染的 Minecraft 方块。
> 2. 置顶版本被从下面的「正式版」分组里排除了，展开正式版后看不到 26.3、26.1、1.21.1 等置顶项。
> 3. 版本行 / 分组头只有正中间一小块能点，整行和整条分组头没有形成完整命中区域。
> 4. 下载页滚到底部后，顶部「游戏 / 模组 / 整合包 / 资源包 / 光影包 / 数据包」分类栏跟着滚走，无法随时切换。
> 5. 除「游戏」外的五个下载分类一打开就闪退；已复现为 `System.InvalidOperationException: 无法同时设置 DisplayMemberPath 和 ItemTemplate。`
>
> 用户随后再次更正：**不要运行时渲染，直接把 PCL2 的四枚 64×64 预渲染 PNG 复制进 CML。** 本文件 §1 已按此改为：`Grass.png`、`CommandBlock.png`、`CobbleStone.png`、`GoldBlock.png` 放在 `src/ChocoMinecraftLauncher/Assets/Blocks/`，作为 WPF `Resource` 嵌入程序集，通过 pack URI 直接显示；不下载 client jar、不解析贴图、不在运行时生成。
>
> **与旧文档冲突时，本文件优先。** 本文件明确覆盖 3.3 §2 的方块图标画法、3.3 未明确规定的置顶项去重行为、3.3 的版本行命中方式、3.3 的下载页布局，以及 3.3 §5 的 ComboBox 模板落地方式。3.3 的其余内容继续有效。
>
> **3.5 覆盖（2026-10-25）：** `docs/INSTANCE_DOWNLOAD_35_SPEC.md` 已将资产例外从本文件的四枚版本分类图标扩展为九枚：保留 `Grass.png`、`CommandBlock.png`、`CobbleStone.png`、`GoldBlock.png`，新增 `Anvil.png`、`NeoForge.png`、`Fabric.png`、`GrassPath.png`、`Egg.png` 用于实例 / 安装页加载器图标。本文件 §1 的四枚版本分类映射、pack URI 和缓存方案继续有效；凡是本文件写「只允许四枚」「唯一例外」「不得复制其他图标」的地方，按 3.5 §3.2 / §10 扩展为这九枚，仍不得复制 `OptiFabric.png`、`RedstoneBlock.png` 或其他 PCL2 资产。默认目录命名 / 置顶、便携 `versions` + `CMLConfig`、实例加载器图标、安装页 Hero、社区 WebP 图片和版本解析均以 3.5 为准。

| 项目 | 内容 |
| --- | --- |
| 文档版本 | 3.4 |
| 日期 | 2026-10-25 |
| 文档性质 | 下载中心 3.3 验收缺陷修正施工图，可直接交给实现 AI |
| 适用代码 | `src\ChocoMinecraftLauncher` |
| 目标框架 | WPF / C# / .NET 9 / Windows x64 |
| 上游规范 | `docs/DOWNLOAD_INSTALL_SPEC.md` 3.0、`docs/DOWNLOAD_UI_REFINEMENT_SPEC.md` 3.1、`docs/DOWNLOAD_CENTER_32_SPEC.md` 3.2、`docs/DOWNLOAD_CENTER_33_SPEC.md` 3.3、`docs/UI_DESIGN_SPEC.md` |
| 参考实现 | PCL2 `<local-ref>\PCL2`（3.4 复制版本分类四枚 64×64 PNG，3.5 再复制五枚加载器 PNG，共九枚按用户要求复制；除这九枚外只参考交互、版本分组和图标语义，不复制其他图标或源码）；HMCL `<local-ref>\HMCL`（只参考安装架构与行为，不复制 GPL 代码） |
| 本轮主题 | 内置等轴方块图标、置顶版本保留、整行命中、吸顶分类栏、ComboBox 模板崩溃 |

---

## 0. 反馈映射、证据与范围

### 0.1 反馈到施工章节

| 编号 | 用户反馈 | 截图位置 | 直接根因 | 施工章节 |
| --- | --- | --- | --- | --- |
| 1 | 「图标也不对，不应该是等轴渲染的 MC 方块吗」 | 版本列表每一行左侧的绿色 / 棕色点阵 | `BlockMark()` 用 3×3 个 `Border` 拼成点阵，只换了颜色，没有任何等轴三面几何 | §1 |
| 2 | 「置顶的那些在下面的正式版二级栏里怎么没有了」 | 展开「正式版」后从 26.2 开始，26.3 / 26.1 / 1.21.1 等消失 | 分组过滤条件写了 `&& !pinned.Contains(item)`，把置顶项从分组里删掉了 | §2 |
| 3 | 「按钮在最中心才能正常识别，应该把这个按钮都做成能识别的」 | 44px 版本行 / 正式版分组头 | 点击事件挂在 `Grid` 上，而 `Grid.Background` 为 `null`，WPF 只对子元素做命中测试；空白区域落到父级 `Border`，事件路由不经过 `Grid` | §3 |
| 4 | 「在页面底部，画红圈的这几部分应该还留在最顶端方便切换」 | 滚到底部后六个分类页签消失 | 页签和结果卡一起放进了 `ScrollPage(content)`，页签在滚动内容内部 | §4 |
| 5 | 「除了实例下载以外，其他的下载界面打不开，打开直接闪退」 | 点模组 / 整合包 / 资源包 / 光影包 / 数据包 | `ShowCommunityTabAsync()` 同时设置 `DisplayMemberPath` 与 `ItemTemplate`，WPF 在 `ItemsControl.CheckTemplateSource()` 直接抛异常；页签点击是 `async void`，异常成为未观察异常并终止进程 | §5 |

### 0.2 已复现的崩溃证据

在 `WindowChecks` 同环境的 WPF 宿主中依次调用六个下载页签，得到完全一致的异常：

```text
System.InvalidOperationException: 无法同时设置 DisplayMemberPath 和 ItemTemplate。
   at System.Windows.Controls.ItemsControl.CheckTemplateSource()
   at System.Windows.Controls.ItemsControl.OnItemTemplateSelectorChanged(...)
   at System.Windows.DependencyObject.SetValue(...)
   at ChocoMinecraftLauncher.MainWindow.ShowCommunityTabAsync(CommunityResourceType type)
      in src\ChocoMinecraftLauncher\MainWindow.xaml.cs:line 931
   at ChocoMinecraftLauncher.MainWindow.ShowDownloadTabAsync(String tab)
      in src\ChocoMinecraftLauncher\MainWindow.xaml.cs:line 369
```

五个分类全部命中同一个异常点：

- 模组 → `ShowCommunityTabAsync(CommunityResourceType.Mod)` → 931 行
- 整合包 → `ShowModpackTabAsync()` → `ShowCommunityTabAsync(CommunityResourceType.Modpack)` → 931 行
- 资源包 → `ShowCommunityTabAsync(CommunityResourceType.ResourcePack)` → 931 行
- 光影包 → `ShowCommunityTabAsync(CommunityResourceType.ShaderPack)` → 931 行
- 数据包 → `ShowCommunityTabAsync(CommunityResourceType.DataPack)` → 931 行

这不是网络问题，也不是 CurseForge / Modrinth 接口问题；它在任何网络请求之前、构造筛选控件时同步抛出。

### 0.3 本轮范围

**必须完成：**

1. 用 **PCL2 同款 64×64 等轴方块 PNG** 替换 `BlockMark()`：四枚资产放入 `src/ChocoMinecraftLauncher/Assets/Blocks/`，作为 WPF `Resource` 打包，通过 pack URI 直接显示，四个分类图标必须一眼可区分。
2. 展开正式版后，置顶版本必须原样出现在分组内部，分组数量包含置顶项。
3. 版本行、分组头整块可点击，含图标、空白区、右侧「安装」区域和外边距内缘。
4. 下载页六个分类页签吸顶，滚动内容只发生在页签下方。
5. 移除全项目所有 `DisplayMemberPath` + `ItemTemplate` 同时设置的组合，修复五个下载分类闪退，并顺带修复同样潜伏的设置页 / 实例设置弹窗崩溃。

**不在本轮范围：**

- 不重做下载中心信息架构，不增加新页签。
- 不修改 3.3 的 HMCL 加载器安装流程。
- 不修改下载源、镜像、缓存和哈希策略。
- 除用户明确指定的九枚 PCL2 等轴 PNG（3.4 四枚版本分类 + 3.5 五枚加载器，见 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10）外，不复制 PCL2 / HMCL 的贴图、图标、源码或注释；不把 Mojang 原版方块贴图打包进仓库或发布物。本轮图标不是纯色矢量几何，也不是 3×3 点阵。

### 0.4 术语

| 术语 | 含义 |
| --- | --- |
| 等轴方块 | 2:1 等轴测投影的三面立方体，顶面菱形、左面平行四边形、右面平行四边形 |
| 置顶版本 | 搜索框下方「置顶版本 / 常用安装版本」九宫格里的快捷入口，不是独立分类 |
| 分组 | 正式版 / 预览版 / 远古版 / 愚人节版四个可展开分类 |
| 命中区域 | 鼠标按下后能命中的最外层可交互元素；不是视觉上画了背景的区域 |
| 吸顶 | 页面滚动时固定在页面顶部、不随 `ScrollViewer` 移动的区域 |
| 模板不变量 | 一个 `ItemsControl` 一旦设置 `ItemTemplate`，就绝不能同时设置 `DisplayMemberPath` |

---

## 1. 版本分类图标：内置 PCL2 等轴方块 PNG

### 1.1 改造前的现状与根因

3.3 落地时 `MainWindow.xaml.cs` 的实现：

```csharp
private Grid BlockMark(double size, int category)
{
    var mark = new Grid { Width = size, Height = size, ... };
    for (var index = 0; index < 3; index++)
    {
        mark.RowDefinitions.Add(new RowDefinition());
        mark.ColumnDefinitions.Add(new ColumnDefinition());
    }
    var palette = category switch
    {
        0 => new[] { "BrushSuccess", "BrushSuccess", "BrushCocoa600", ... },
        ...
    };
    for (var index = 0; index < palette.Length; index++)
    {
        var block = new Border { Background = ..., Margin = new Thickness(1.5), CornerRadius = new CornerRadius(2) };
        Grid.SetRow(block, index / 3);
        Grid.SetColumn(block, index % 3);
        mark.Children.Add(block);
    }
    return mark;
}
```

它输出的是 3×3 的九个圆角小方块，只是按分类换色，没有顶面 / 左面 / 右面的透视关系。24px 下看起来就是截图里的绿色 / 棕色点阵。

调用点只有三处：

| 位置 | 当前调用 | 用途 |
| --- | --- | --- |
| `LoadGameVersionCatalogAsync()` 分组头 | `BlockMark(24, category)` | 正式版 / 预览版 / 远古版 / 愚人节版组头 |
| `BuildGameVersionRow()` 行首 | `BlockMark(24, GameVersionCategory(version))` | 每个版本行 |
| `BuildGameVersionInstallPage()` 顶部 | `BlockMark(48, GameVersionCategory(version))` | 安装页 Hero 图标 |

> **3.4 图标方案最终定稿。** 初稿的 `Path` 纯色矢量已被用户否决。第二稿的 `BlockIconService` 运行时从客户端 jar 读取贴图并渲染，用户认为没有必要，明确要求「把资产复制过来，这块从简」。最终方案改为：直接复用 PCL2 已有的四枚 64×64 预渲染等轴方块 PNG，作为 CML 的 WPF `Resource` 嵌入程序集。不下载 client jar、不解析 zip、不在运行时渲染。

### 1.2 最终资产与来源

从本机 PCL2 安装目录的 `Images/Blocks/` 复制以下四个文件，原样使用，不重绘、不改色、不重新压缩：

| 分类 | 源文件 | CML 目标路径 | 视觉 |
| --- | --- | --- | --- |
| 0 正式版 | `Grass.png` | `src/ChocoMinecraftLauncher/Assets/Blocks/Grass.png` | 草方块 |
| 1 预览版 | `CommandBlock.png` | `src/ChocoMinecraftLauncher/Assets/Blocks/CommandBlock.png` | 命令方块 |
| 2 远古版 | `CobbleStone.png` | `src/ChocoMinecraftLauncher/Assets/Blocks/CobbleStone.png` | 圆石 |
| 3 愚人节版 | `GoldBlock.png` | `src/ChocoMinecraftLauncher/Assets/Blocks/GoldBlock.png` | 金块 |

四枚都是 **64×64、透明背景、PCL2 已预渲染好的等轴立方体**。文件名保持 PCL2 原样（`CobbleStone` 中间是大写 `S`），避免复制时改名后找不到资源。

素材边界：

1. 这九枚图标是用户明确要求复制的例外（3.4 四枚版本分类 + 3.5 五枚加载器），只用于版本分类 / 加载器图标；除此之外，不复制 PCL2 / HMCL 的源代码、XAML、类名、注释、其他图标、截图或配置文件。
2. 本文件 3.4 落地时原本不复制 `Anvil.png`、`Fabric.png`、`NeoForge.png`、`OptiFabric.png`、`GrassPath.png`、`Egg.png`、`RedstoneBlock.png`；**3.5 已覆盖这一点**：按 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 新增 `Anvil.png`、`Fabric.png`、`NeoForge.png`、`GrassPath.png`、`Egg.png` 五枚加载器图标，并接入实例列表 / 详情页 / 安装页。`OptiFabric.png`、`RedstoneBlock.png` 仍不得复制。
3. 不把 Mojang 的原版方块贴图（`grass_block_top.png`、`command_block_side.png`、`cobblestone.png`、`gold_block.png` 等）放进仓库或发布物；本轮没有运行时贴图读取，也不需要 `client.jar`。
4. 正式对外发布前，由项目所有者确认 PCL2 这九枚图标的授权范围；代码仓库中保留本节的来源说明，便于追溯。

### 1.3 WPF 资源打包

> **3.5 追加：** 以下四枚是版本分类图标；3.5 还会在同一个 `Assets\Blocks` 目录和同一个 `Resource` 组中加入 `Anvil.png`、`NeoForge.png`、`Fabric.png`、`GrassPath.png`、`Egg.png` 五枚加载器图标，最终共九个 `<Resource>` 项。加载器图标同样使用 pack URI 和冻结 `BitmapSource` 缓存。

四张 PNG 放在：

```text
src/ChocoMinecraftLauncher/
  Assets/
    Blocks/
      Grass.png
      CommandBlock.png
      CobbleStone.png
      GoldBlock.png
```

`ChocoMinecraftLauncher.csproj` 增加四个 `Resource` 项：

```xml
<ItemGroup>
  <Resource Include="Assets\Blocks\Grass.png" />
  <Resource Include="Assets\Blocks\CommandBlock.png" />
  <Resource Include="Assets\Blocks\CobbleStone.png" />
  <Resource Include="Assets\Blocks\GoldBlock.png" />
</ItemGroup>
```

必须使用 `Resource`，不要使用 `Content`、`None`、`CopyToOutputDirectory` 或复制到输出目录。`Resource` 会嵌入程序集，`PublishSingleFile=true` 时随单文件 EXE 一起分发，运行时不需要旁边存在 `Assets` 文件夹。

对应的 pack URI：

```text
pack://application:,,,/ChocoMinecraftLauncher;component/Assets/Blocks/Grass.png
pack://application:,,,/ChocoMinecraftLauncher;component/Assets/Blocks/CommandBlock.png
pack://application:,,,/ChocoMinecraftLauncher;component/Assets/Blocks/CobbleStone.png
pack://application:,,,/ChocoMinecraftLauncher;component/Assets/Blocks/GoldBlock.png
```

### 1.4 `MainWindow` 接入

在 `MainWindow.xaml.cs` 增加静态 URI 表、缓存和辅助方法。文件顶部若尚未导入 `System.Windows.Media.Imaging`，补一行 `using System.Windows.Media.Imaging;`。不要新增 `BlockIconService`，不要修改 `App.xaml.cs`，不要引入任何图片处理 NuGet 包。

```csharp
private static readonly string[] BlockIconUris =
[
    "pack://application:,,,/ChocoMinecraftLauncher;component/Assets/Blocks/Grass.png",
    "pack://application:,,,/ChocoMinecraftLauncher;component/Assets/Blocks/CommandBlock.png",
    "pack://application:,,,/ChocoMinecraftLauncher;component/Assets/Blocks/CobbleStone.png",
    "pack://application:,,,/ChocoMinecraftLauncher;component/Assets/Blocks/GoldBlock.png"
];

private static readonly Dictionary<int, BitmapSource> BlockIconCache = [];

private static Image BlockIcon(int category, double size)
{
    var image = new Image
    {
        Width = size,
        Height = size,
        Stretch = Stretch.Uniform,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
        SnapsToDevicePixels = true,
        UseLayoutRounding = true,
        Source = GetBlockIcon(category)
    };
    RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
    return image;
}

private static BitmapSource? GetBlockIcon(int category)
{
    var index = Math.Clamp(category, 0, BlockIconUris.Length - 1);
    lock (BlockIconCache)
    {
        if (BlockIconCache.TryGetValue(index, out var cached))
            return cached;

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.UriSource = new Uri(BlockIconUris[index], UriKind.Absolute);
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            bitmap.EndInit();
            bitmap.Freeze();
            BlockIconCache[index] = bitmap;
            return bitmap;
        }
        catch (Exception exception)
        {
            // 资源缺失属于打包错误；这里只记录，不让版本列表整体崩溃。
            Debug.WriteLine($"Block icon failed: {exception}");
            return null;
        }
    }
}
```

要点：

- `Image` 必须有固定 `Width` / `Height`，这样图标尚未显示时行布局不会跳动；24px 用于分组头和版本行，48px 用于安装页 Hero。
- `BitmapCacheOption.OnLoad` 让图片在 `EndInit()` 时立即解码，之后不依赖文件流；`Freeze()` 后可以跨 UI 线程共享。
- `BlockIconCache` 保证四个分类只解码一次；不要在每次创建版本行时重新 `new BitmapImage`。
- `RenderOptions.SetBitmapScalingMode(..., HighQuality)` 只负责 64→24/48 的显示缩放；源 PNG 是 64×64，已经是等轴渲染结果，不需要再做几何处理。
- `pack://application:,,,/ChocoMinecraftLauncher;component/...` 显式指定资源所在程序集，避免测试宿主或以后拆程序集时解析到错误的入口程序集；如果以后改 `AssemblyName`，要同步替换 URI 中的 `ChocoMinecraftLauncher`。

### 1.5 替换调用点并删除旧实现

三处调用替换为：

```csharp
// 分组头（30px 列内的 24px 图标）
title.Children.Add(BlockIcon(category, 24));

// 版本行行首（28px 列内的 24px 图标）
grid.Children.Add(BlockIcon(GameVersionCategory(version), 24));

// 安装页 Hero（48px）
hero.Children.Add(BlockIcon(GameVersionCategory(version), 48));
```

然后删除 `MainWindow.xaml.cs` 中的整个 `BlockMark(double size, int category)` 方法。不要保留一个“以后可能用”的空壳，也不要把旧方法改名为 `BlockIcon` 继续画点阵。

检查：

```powershell
rg "BlockMark\(" src/ChocoMinecraftLauncher
```

必须返回 0 行；再执行：

```powershell
rg "BlockIcon\(" src/ChocoMinecraftLauncher
```

必须匹配到 `BlockIcon` 定义和三处调用，共四处；不应出现 `ApplyBlockIconAsync`、`BlockIconService`、`BlockIconKind`。

### 1.6 验收标准

1. 打开下载 → 游戏：四个组头和每一行左侧必须是 **PCL2 同款等轴方块**，不是点阵、不是纯色矢量、不是 emoji。
2. 草方块：顶面是带草色噪点的绿色，侧面能看到棕色泥土与参差草边；命令方块：橙色边框与灰色命令屏；圆石：灰色不规则石纹；金块：黄色金属高光与暗部。
3. 24px 下四类并排仍能一眼区分；48px Hero 使用同一张 64×64 位图放大，不允许出现第二套画法或模糊色块。
4. 图标背景透明，放在 `BrushCream50` 卡片、白色对话框和深色遮罩上都不能出现白色方块底。
5. 断网、没有任何本地客户端 jar、删除 `<CML>\CMLConfig\cache` 后重启：图标仍然完整显示；本轮图标不依赖网络和客户端 jar。
6. 仓库检查：

   ```powershell
   rg --files src/ChocoMinecraftLauncher/Assets
   ```

   必须正好列出 `Grass.png`、`CommandBlock.png`、`CobbleStone.png`、`GoldBlock.png` 四个文件；`ChocoMinecraftLauncher.csproj` 必须有对应的四个 `<Resource Include="Assets\Blocks\...png" />`。

7. 仓库中不得出现 `grass_block_top.png`、`grass_top.png`、`command_block_side.png`、`command_block_front.png`、`cobblestone.png`、`gold_block.png` 等 Mojang 原版贴图；不得出现 `BlockIconService.cs`、`client.jar` 缓存代码或 `<local-ref>` 路径。
8. 24px 图标在 125% / 150% DPI 下不模糊、不被 28px 列裁切；`Image` 固定尺寸，加载前后行高不变。

---

## 2. 置顶版本必须保留在正式版分组内

### 2.1 现状与根因

`LoadGameVersionCatalogAsync()` 的 `Render()` 中：

```csharp
foreach (var category in new[] { 0, 1, 2, 3 })
{
    var items = filtered
        .Where(item => GameVersionCategory(item) == category && !pinned.Contains(item))
        .OrderByDescending(item => item.ReleaseTime)
        .ToArray();
    ...
}
```

`pinned.Contains(item)` 把置顶九宫格里的版本从分组里排除了。截图里「正式版 93」从 26.2 开始，26.3、26.1、1.21.1、1.20.1、1.19.2、1.18.2、1.16.5、1.12.2、1.7.10 全部消失，正是这个过滤条件造成的。

PCL2 的行为是：置顶区是「常用安装版本」的快捷入口，下面的正式版分组仍然包含完整版本清单。置顶不是「从分组里抽走」，而是「在分组上方再放一份快捷方式」。

### 2.2 修正规则

1. 分组数据源必须等于「按分类过滤后的完整版本集合」，不允许再排除 `pinned`。
2. 分组头计数必须等于该分组的完整数量；不能显示排除置顶后的 93，而应显示包含置顶的完整数量。
3. 置顶区仍然保留，顺序按用户给定的九个 ID；置顶区与分组内是同一批对象，不复制、不改 ID、不改发布时间。
4. 搜索状态不变：输入搜索词时隐藏置顶区，只显示匹配结果；清空搜索后恢复置顶区和四个分组。
5. 分组展开状态仍由 `_expandedGameVersionCategories` 保存；重绘后保持展开 / 折叠状态。

### 2.3 修改代码

把：

```csharp
var items = filtered
    .Where(item => GameVersionCategory(item) == category && !pinned.Contains(item))
    .OrderByDescending(item => item.ReleaseTime)
    .ToArray();
```

改为：

```csharp
var items = filtered
    .Where(item => GameVersionCategory(item) == category)
    .OrderByDescending(item => item.ReleaseTime)
    .ToArray();
```

分组头计数继续使用 `items.Length`：

```csharp
var count = Text($"{items.Length}  {(expanded ? "⌃" : "⌄")}", 11, FontWeights.Normal, "BrushTextSecondary");
```

`pinned` 仍然只用于上方九宫格：

```csharp
var visiblePinned = pinned.Where(filtered.Contains).ToArray();
if (visiblePinned.Length > 0)
{
    // 九宫格渲染，不变
}
```

### 2.4 验收清单

在真实 Mojang 清单（920 个版本左右）下逐项检查：

- [ ] 置顶区仍显示 26.3、26.1、1.21.1、1.20.1、1.19.2、1.18.2、1.16.5、1.12.2、1.7.10（清单中存在的项）。
- [ ] 展开「正式版」：26.3、26.1、1.21.1、1.20.1、1.19.2、1.18.2、1.16.5、1.12.2、1.7.10 全部再次出现。
- [ ] 正式版分组头数字等于 `versions.Count(v => GameVersionCategory(v) == 0)`，不是 93。
- [ ] 正式版第一项是 26.3（若清单有），第二项是 26.1，第三项是 26.2；顺序严格按 `ReleaseTime` 降序。
- [ ] 搜索 `1.20`：置顶区隐藏，结果包含 1.20、1.20.1、1.20.2……不因为曾经置顶而漏项。
- [ ] 搜索清空：置顶区恢复，四个分组恢复，之前展开的组仍展开。
- [ ] 置顶项点击「安装」和分组内同一版本点击「安装」都进入同一个安装页，选择状态一致。

---

## 3. 整行与分组头的完整命中区域

### 3.1 现状与根因

`BuildGameVersionRow()` 当前结构：

```csharp
var grid = new Grid { Height = 42, Cursor = Cursors.Hand, Focusable = true };
// grid.Background 默认为 null
...
var install = Text("安装 ›", 12, FontWeights.SemiBold, "BrushOrange700", new Thickness(8, 0, 4, 0));
...
var border = new Border
{
    Child = grid,
    Background = (Brush)FindResource("BrushCream50"),
    BorderBrush = (Brush)FindResource("BrushCream200"),
    BorderThickness = new Thickness(1),
    CornerRadius = new CornerRadius(8),
    Padding = new Thickness(8, 0, 8, 0)
};
grid.MouseEnter += ...;
grid.MouseLeave += ...;
grid.MouseLeftButtonUp += (_, _) => OpenGameVersionInstall(version);
grid.KeyDown += ...;
```

WPF 命中测试规则：`Panel` 的 `Background` 为 `null` 时，面板本身不参与命中测试，只有它的子元素参与。于是：

- 点图标 / 版本号文字 / `安装 ›` 文字：命中子 `TextBlock`，事件路由经过 `Grid`，能打开。
- 点行内空白、右侧「安装」周围、行左右 padding：命中父 `Border`，事件从 `Border` 向上冒泡，永远不经过 `Grid`，所以没反应。
- 用户感知就是「只有按钮正中心 / 文字那一小块能识别」。

`BuildGameVersionRow()` 的 `border.Height = 44`、`grid.Height = 42` 还会造成上下各 1px 的 `Border` 区域不属于 `Grid`，进一步缩小命中范围。

分组头同理：`SecondaryButton` 的模板把 `ContentPresenter` 固定为 `HorizontalAlignment="Center"`，内容只有中间一小块；虽然按钮 chrome 理论上覆盖全宽，但只要实现里把点击挂到内容 `Grid` 或依赖内容命中，就会出现「只有中心可用」。

### 3.2 修正规则

1. **版本行以最外层 `Border` 作为唯一交互面**：`MouseLeftButtonUp`、`MouseEnter`、`MouseLeave`、`KeyDown` 全部挂在 `Border` 上，不挂在 `Grid` 上。
2. `Grid.Background = Brushes.Transparent`，让 `Grid` 自身也参与命中测试；但不能把事件挂在 `Grid` 上作为唯一入口。
3. `Border` 设置 `Focusable = true`、`KeyboardNavigation.SetIsTabStop(border, true)`、`Cursor = Cursors.Hand`，使整行可 Tab 聚焦、Enter / Space 激活。
4. 右侧「安装 ›」只作为视觉提示，不单独做 `Button`；它的命中由整行 `Border` 接管。若保留独立按钮，必须把按钮 `Background` 设为透明且 `HorizontalContentAlignment=Stretch`，并阻止事件重复触发。
5. 行内所有装饰元素（图标、文字、间距）不得设置 `IsHitTestVisible=false` 来“让点击穿透”，否则会把命中又缩回父级；保持默认 `true`，由 `Border` 统一接收冒泡。
6. 分组头使用同样的「外层 `Border` 命中」模式，不要依赖 `SecondaryButton` 模板的居中 `ContentPresenter`。
7. `AutomationProperties.Name` 挂到外层 `Border`，不要挂到 `Grid`，屏幕阅读器和 UI 自动化点击才能命中完整区域。

### 3.3 版本行改写

```csharp
private FrameworkElement BuildGameVersionRow(MinecraftVersionEntry version, bool compact)
{
    var grid = new Grid
    {
        Height = 42,
        Background = Brushes.Transparent,
        Margin = new Thickness(0, 0, compact ? 4 : 0, 0)
    };
    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(28) });
    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
    grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

    grid.Children.Add(BlockIcon(GameVersionCategory(version), 24));

    var info = new StackPanel
    {
        Orientation = Orientation.Horizontal,
        VerticalAlignment = VerticalAlignment.Center
    };
    info.Children.Add(Text(version.Id, 14, FontWeights.SemiBold, "BrushTextPrimary"));
    info.Children.Add(Text(
        $"  ·  {GameVersionCategoryName(version)} · {version.ReleaseTime.LocalDateTime:yyyy-MM-dd}",
        11, FontWeights.Normal, "BrushTextSecondary"));
    Grid.SetColumn(info, 1);
    grid.Children.Add(info);

    var install = new Border
    {
        MinWidth = 64,
        Height = 28,
        Padding = new Thickness(10, 0, 10, 0),
        Background = Brushes.Transparent,
        CornerRadius = new CornerRadius(8),
        VerticalAlignment = VerticalAlignment.Center,
        Child = Text("安装 ›", 12, FontWeights.SemiBold, "BrushOrange700")
    };
    Grid.SetColumn(install, 2);
    grid.Children.Add(install);

    var border = new Border
    {
        Child = grid,
        Background = (Brush)FindResource("BrushCream50"),
        BorderBrush = (Brush)FindResource("BrushCream200"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(8),
        Padding = new Thickness(8, 0, 8, 0),
        Height = 44,
        Cursor = Cursors.Hand,
        Focusable = true,
        SnapsToDevicePixels = true
    };
    KeyboardNavigation.SetIsTabStop(border, true);

    border.MouseEnter += (_, _) =>
    {
        border.Background = (Brush)FindResource("BrushOrange100");
        install.Background = (Brush)FindResource("BrushOrange200");
    };
    border.MouseLeave += (_, _) =>
    {
        border.Background = (Brush)FindResource("BrushCream50");
        install.Background = Brushes.Transparent;
    };
    border.MouseLeftButtonUp += (_, args) =>
    {
        args.Handled = true;
        OpenGameVersionInstall(version);
    };
    border.KeyDown += (_, args) =>
    {
        if (args.Key is Key.Enter or Key.Space)
        {
            args.Handled = true;
            OpenGameVersionInstall(version);
        }
    };

    System.Windows.Automation.AutomationProperties.SetName(
        border,
        $"{version.Id}，{GameVersionCategoryName(version)}，安装");
    return border;
}
```

要点：

- `grid` 不再有 `Cursor`、`Focusable`、`MouseLeftButtonUp`、`KeyDown`；全部交给 `border`。
- `install` 是透明 `Border` + 文字，不再用裸 `TextBlock`，这样视觉上右侧有 64×28 的明确按钮区，但事件仍由整行处理。
- `args.Handled = true` 防止未来外层再加点击时重复触发。
- `border.Height = 44`，`grid.Height = 42`，上下各 1px 仍在 `Border` 内，命中完整。

### 3.4 分组头改写

当前分组头用 `Button` + `SecondaryButton`，模板内容居中。改成与其他卡片一致的 `Border` 命中：

```csharp
var title = new Grid { Background = Brushes.Transparent };
title.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(30) });
title.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
title.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

title.Children.Add(BlockIcon(category, 24));

var titleText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
titleText.Children.Add(Text(GameVersionCategoryName(items[0]), 13, FontWeights.SemiBold, "BrushTextPrimary"));
titleText.Children.Add(Text(expanded ? "点击收起" : "点击展开", 10, FontWeights.Normal, "BrushTextTertiary"));
Grid.SetColumn(titleText, 1);
title.Children.Add(titleText);

var count = Text($"{items.Length}  {(expanded ? "⌃" : "⌄")}", 11, FontWeights.Normal, "BrushTextSecondary");
Grid.SetColumn(count, 2);
title.Children.Add(count);

var toggle = new Border
{
    Child = title,
    Height = 44,
    Background = (Brush)FindResource("BrushCream50"),
    BorderBrush = (Brush)FindResource("BrushCream200"),
    BorderThickness = new Thickness(1),
    CornerRadius = new CornerRadius(8),
    Padding = new Thickness(10, 0, 10, 0),
    Margin = new Thickness(0, 4, 0, 6),
    Cursor = Cursors.Hand,
    Focusable = true,
    SnapsToDevicePixels = true
};
KeyboardNavigation.SetIsTabStop(toggle, true);

toggle.MouseEnter += (_, _) =>
{
    toggle.Background = (Brush)FindResource("BrushOrange100");
    toggle.BorderBrush = (Brush)FindResource("BrushOrange300");
};
toggle.MouseLeave += (_, _) =>
{
    toggle.Background = (Brush)FindResource("BrushCream50");
    toggle.BorderBrush = (Brush)FindResource("BrushCream200");
};
toggle.MouseLeftButtonUp += (_, args) =>
{
    args.Handled = true;
    if (!_expandedGameVersionCategories.Add(category)) _expandedGameVersionCategories.Remove(category);
    Render();
};
toggle.KeyDown += (_, args) =>
{
    if (args.Key is Key.Enter or Key.Space)
    {
        args.Handled = true;
        if (!_expandedGameVersionCategories.Add(category)) _expandedGameVersionCategories.Remove(category);
        Render();
    }
};

host.Children.Add(toggle);
```

如果实现坚持使用 `Button`，则必须给分组头单独写一个模板：`ContentPresenter HorizontalAlignment="{TemplateBinding HorizontalContentAlignment}" VerticalAlignment="Center"`，并设置 `HorizontalContentAlignment=Stretch`、`Background=Transparent`、`Padding=0`；否则 `SecondaryButton` 的居中 `ContentPresenter` 会让内容只占中间一段。

### 3.5 命中测试验收矩阵

用窗口宽度 1600、内容宽度约 1160 的版本行测试，点击以下位置都必须**恰好一次**打开安装页：

| 位置 | x 坐标（相对行左） | y 坐标 | 预期 |
| --- | --- | --- | --- |
| 左内边距 | 3px | 22px | 打开 |
| 图标中心 | 22px | 22px | 打开 |
| 版本号文字 | 90px | 22px | 打开 |
| 行中空白 | 500px | 22px | 打开 |
| 右侧安装文字 | 行宽 - 55px | 22px | 打开 |
| 右内边距 | 行宽 - 2px | 22px | 打开 |
| 行顶部边缘 | 80px | 1px | 打开 |
| 行底部边缘 | 80px | 43px | 打开 |

分组头同样测试左、中、右三点，展开 / 收起各一次，不能出现「点中间才展开」。

键盘验收：

- [ ] Tab 能依次聚焦每一个版本行和每一个分组头。
- [ ] 聚焦后 Enter 打开安装页 / 切换分组。
- [ ] Space 与 Enter 行为一致。
- [ ] 鼠标悬停整行时整行变橙色，而不是只有文字周围变色。

---

## 4. 下载分类页签吸顶

### 4.1 现状与根因

`BuildDownloadsPage()` 当前：

```csharp
var content = NewPageContent();
var tabs = new UniformGrid { ... };
...
content.Children.Add(tabs);
content.Children.Add(resultsCard);
_downloadScrollViewer = ScrollPage(content);
return _downloadScrollViewer;
```

`tabs` 是 `content` 的第一个子元素，`content` 被 `ScrollPage()` 包进 `ScrollViewer`。所以页面一滚，六个页签跟着离开视口。用户滚到版本列表底部时，就无法切换「模组 / 整合包 / 资源包 / 光影包 / 数据包」。

### 4.2 目标布局

```text
┌──────────────────────────────────────────────────────────────┐
│ 下载中心（PageHost 外部标题，固定）                            │
├──────────────────────────────────────────────────────────────┤
│  [游戏] [模组] [整合包] [资源包] [光影包] [数据包]   ← 吸顶    │
├──────────────────────────────────────────────────────────────┤
│  ┌────────────────────────────────────────────────────────┐  │
│  │ ScrollViewer（只有这一块滚动）                          │  │
│  │  搜索框 / 置顶版本 / 分组 / 结果卡片                     │  │
│  │                                                        │  │
│  └────────────────────────────────────────────────────────┘  │
└──────────────────────────────────────────────────────────────┘
```

页签栏必须在 `ScrollViewer` **外面**，不能靠 `StickyHeader`、`Panel.ZIndex` 或负 margin 在滚动内容里“假装吸顶”；WPF 的 `ScrollViewer` 不提供 CSS `position: sticky`。

### 4.3 实现

`BuildDownloadsPage()` 返回类型保持 `UIElement`，但返回根 `Grid`：

```csharp
private UIElement BuildDownloadsPage()
{
    var root = new Grid();
    root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
    root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

    var tabs = new UniformGrid
    {
        Columns = 6,
        MaxWidth = 720,
        HorizontalAlignment = HorizontalAlignment.Left,
        Margin = new Thickness(0)
    };
    var resultsCard = Card(new StackPanel(), new Thickness(16));
    var body = (StackPanel)resultsCard.Child;
    _downloadResultsStatus = Text("选择一个下载分类。", 13, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 0, 0, 10));
    _downloadResults = new StackPanel();
    body.Children.Add(_downloadResultsStatus);
    body.Children.Add(_downloadResults);

    if (_downloadActiveTab == "加载器") _downloadActiveTab = "游戏";
    _downloadTabButtons.Clear();
    foreach (var tab in new[] { "游戏", "模组", "整合包", "资源包", "光影包", "数据包" })
    {
        var tabButton = ActionButton(tab, tab == _downloadActiveTab ? "PrimaryButton" : "SecondaryButton", async (_, _) =>
        {
            try
            {
                _downloadActiveTab = tab;
                foreach (var pair in _downloadTabButtons)
                    pair.Value.Style = (Style)FindResource(pair.Key == tab ? "PrimaryButton" : "SecondaryButton");
                _downloadScrollViewer?.ScrollToTop();
                await ShowDownloadTabAsync(tab);
            }
            catch (Exception exception)
            {
                ShowChocoMessage("无法打开下载分类", exception.Message);
            }
        }, new Thickness(0, 0, 5, 0));
        tabButton.MinWidth = 88;
        _downloadTabButtons[tab] = tabButton;
        tabs.Children.Add(tabButton);
    }

    var header = new Border
    {
        Background = (Brush)FindResource("BrushCream100"),
        BorderBrush = (Brush)FindResource("BrushCream200"),
        BorderThickness = new Thickness(0, 0, 0, 1),
        Padding = new Thickness(32, 24, 32, 12),
        Child = tabs,
        SnapsToDevicePixels = true
    };
    Grid.SetRow(header, 0);
    root.Children.Add(header);

    var content = new StackPanel { Margin = new Thickness(32, 12, 32, 48) };
    content.Children.Add(resultsCard);

    var scroll = ScrollPage(content);
    Grid.SetRow(scroll, 1);
    root.Children.Add(scroll);
    _downloadScrollViewer = scroll;
    return root;
}
```

关键点：

1. `tabs` 不再放进 `content`，而是放进固定 `header`；`header` 占 `Row 0`，`ScrollViewer` 占 `Row 1`。
2. `header.Background` 必须是**不透明**的 `BrushCream100`，否则滚动内容会从页签后面透出来。
3. `header` 底部 1px `BrushCream200` 分隔线，滚动时页签与内容有清晰边界。
4. `ScrollViewer` 的滚动条从页签下方开始，不再贯穿整个页面高度；这是可接受的，也是吸顶布局的自然结果。
5. `resultsCard` 的 `Margin` 由原来的 `NewPageContent()` 承担改为 `content.Margin`，避免双重 24px 顶部间距。
6. `_downloadScrollViewer` 仍然指向内部 `ScrollViewer`，用于滚动位置恢复。

### 4.4 滚动位置辅助函数必须同步修改

`PageHost.Content` 从 `ScrollViewer` 变成 `Grid` 后，原来的：

```csharp
private double GetCurrentScrollOffset()
{
    return PageHost.Content is ScrollViewer viewer ? viewer.VerticalOffset : 0;
}

private void RestoreScrollOffsetAfterLoad(double offset)
{
    if (offset <= 0) return;
    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
    {
        if (PageHost.Content is ScrollViewer viewer) viewer.ScrollToVerticalOffset(offset);
    }));
}
```

会永远返回 0，导致从安装页 / 资源详情页返回下载页时丢失滚动位置。改为：

```csharp
private double GetCurrentScrollOffset()
{
    if (PageHost.Content is ScrollViewer viewer) return viewer.VerticalOffset;
    return _downloadScrollViewer?.VerticalOffset ?? 0;
}

private void RestoreScrollOffsetAfterLoad(double offset)
{
    if (offset <= 0) return;
    Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
    {
        var viewer = PageHost.Content as ScrollViewer ?? _downloadScrollViewer;
        if (viewer is null) return;
        viewer.ScrollToVerticalOffset(Math.Clamp(offset, 0, viewer.ScrollableHeight));
    }));
}
```

验收：

- [ ] 滚到版本列表底部：六个页签仍在窗口顶部，可直接点击切换。
- [ ] 切换分类后新内容从顶部开始（`ScrollToTop`）。
- [ ] 从版本安装页返回：回到原来的下载页滚动位置，页签仍吸顶。
- [ ] 下载任务页、实例页等仍使用原来的 `ScrollViewer` 根，不受影响。
- [ ] 1024×640、1280×800、1600×1000 三种窗口尺寸下，页签不换行、不遮挡内容。
- [ ] 125% / 150% DPI 下，页签高度和分隔线不出现半像素模糊。

---

## 5. 五个下载分类闪退：`DisplayMemberPath` + `ItemTemplate`

### 5.1 根因

WPF 的 `ItemsControl` 有一个硬性约束：`DisplayMemberPath` 与 `ItemTemplate` 不能同时设置。`ItemsControl.CheckTemplateSource()` 会在属性变更时直接抛出：

```text
System.InvalidOperationException: 无法同时设置 DisplayMemberPath 和 ItemTemplate。
```

当前 `ShowCommunityTabAsync()`：

```csharp
_downloadCategoryFilter.ItemTemplate = (DataTemplate)FindResource("CommunityCategoryTemplate");
_downloadCategoryFilter.DisplayMemberPath = nameof(CommunityCategory.DisplayName);
_downloadCategoryFilter.SelectedIndex = 0;
```

第 930 行先设置 `ItemTemplate`，第 931 行再设置 `DisplayMemberPath`，立即抛异常。这个异常发生在 `try` 块之前（版本列表的 `try` 从第 939 行才开始），所以不会被社区搜索的 `catch` 捕获。

页签点击处理器是 `async void`：

```csharp
var tabButton = ActionButton(tab, ..., async (_, _) =>
{
    _downloadActiveTab = tab;
    ...
    await ShowDownloadTabAsync(tab);
}, ...);
```

`async void` 中未捕获的异常会直接抛到 WPF `Dispatcher`，默认行为是终止进程，所以用户看到的是「打开直接闪退」，而不是页面内错误提示。

### 5.2 全项目审计

当前 `rg "DisplayMemberPath"` 命中如下，全部属于同一类错误，必须一次清理：

| 文件 | 行 | 当前代码 | 处理 |
| --- | --- | --- | --- |
| `MainWindow.xaml.cs` | 931 | `_downloadCategoryFilter.DisplayMemberPath = nameof(CommunityCategory.DisplayName);` | 删除该行；`ItemTemplate` 已负责显示 |
| `MainWindow.xaml.cs` | 953 | `_downloadMinecraftFilter.DisplayMemberPath = nameof(CommunityVersionOption.Label);` | 删除该行 |
| `MainWindow.xaml.cs` | 956 | `catch` 内重复设置 `ItemTemplate` 后又设 `DisplayMemberPath` | 删除 `DisplayMemberPath`，只保留 `ItemTemplate` |
| `MainWindow.xaml.cs` | 3199 | 实例设置「版本隔离」ComboBox：`ItemTemplate = SettingOptionTemplate` + `DisplayMemberPath = "Label"` | 删除 `DisplayMemberPath`，保留 `SelectedValuePath` |
| `MainWindow.xaml.cs` | 3210 | 实例设置「Java 选择」同上 | 删除 `DisplayMemberPath` |
| `MainWindow.xaml.cs` | 3213 | 实例设置「内存模式」同上 | 删除 `DisplayMemberPath` |
| `MainWindow.xaml.cs` | 3215 | 实例设置「内存优化」同上 | 删除 `DisplayMemberPath` |
| `MainWindow.xaml.cs` | 3238 | 实例设置「GC 模式」同上 | 删除 `DisplayMemberPath` |
| `MainWindow.xaml.cs` | 3635 | 通用设置行 `SettingOption<T>`：`ItemTemplate = SettingOptionTemplate` + `DisplayMemberPath = nameof(SettingOption<T>.Label)` | 删除 `DisplayMemberPath` |

修正后：

```powershell
rg "DisplayMemberPath" src/ChocoMinecraftLauncher -g "*.cs" -g "*.xaml"
```

必须返回 0 行（包括 XAML）。如果未来确实需要 `DisplayMemberPath`，就不能再设置 `ItemTemplate`；二者只能选一个。本项目统一选择 `ItemTemplate`，因为需要自定义多行 / 图标 / 副标题，`ToString()` 只作为兜底。

### 5.3 记录类型必须提供 `ToString()` 兜底

即使 `ItemTemplate` 正常，以下场景仍可能绕过模板显示对象：

- `ComboBox` 的可编辑文本、自动化读屏、调试器、异常日志。
- 某些 WPF 主题在 `SelectionBoxItemTemplate` 尚未更新时短暂回退到 `ToString()`。
- 第三方 UI 自动化读取 `SelectionBoxItem`。

因此所有会进入 ComboBox 的记录类型必须有 `ToString()`：

| 类型 | 当前状态 | 要求 |
| --- | --- | --- |
| `GameFolder` | 已有 `ToString() => DisplayLabel` | 保持 |
| `CommunityCategory` | 已有 `ToString() => DisplayName` | 保持 |
| `SettingOption<T>` | 已有 `ToString() => Label` | 保持 |
| `CommunityVersionOption` | **没有** | 增加 `public override string ToString() => Label;` |

`CommunityVersionOption` 定义在 `MainWindow.xaml.cs` 第 158 行附近：

```csharp
private sealed record CommunityVersionOption(string Label, string? VersionId, bool IsAll = false)
{
    public override string ToString() => Label;
}
```

### 5.4 统一模板设置方式

为了避免再次出现「先设模板、后设路径」的顺序错误，增加一个只做一件事的辅助方法：

```csharp
private void ApplyItemTemplate(ComboBox combo, string resourceKey)
{
    combo.DisplayMemberPath = null; // 先清空，保证不变量
    combo.ItemTemplate = (DataTemplate)FindResource(resourceKey);
}
```

使用：

```csharp
ApplyItemTemplate(_downloadCategoryFilter, "CommunityCategoryTemplate");
ApplyItemTemplate(_downloadMinecraftFilter, "CommunityVersionOptionTemplate");
```

实例设置中的 ComboBox 可以继续用对象初始化器，但对象初始化器里**不要写** `DisplayMemberPath`：

```csharp
var isolation = new ComboBox
{
    ItemsSource = SettingOptions.Inherit,
    ItemTemplate = (DataTemplate)FindResource("SettingOptionTemplate"),
    SelectedValuePath = "Value",
    SelectedValue = existing.VersionIsolation,
    Style = (Style)FindResource("ChocoComboBox"),
    Margin = new Thickness(0, 8, 0, 0)
};
```

### 5.5 崩溃兜底

即使修复了本轮的根因，也不应该让任何一个页签的异常直接杀进程。页签点击处理器必须包 `try/catch`（见 §4.3 代码），并在下载页内显示可读错误：

```csharp
catch (Exception exception)
{
    ShowChocoMessage("无法打开下载分类", exception.Message);
    if (_downloadResultsStatus is not null)
    {
        _downloadResultsStatus.Text = $"无法打开{tab}：{exception.Message}";
        _downloadResultsStatus.Foreground = (Brush)FindResource("BrushDanger");
    }
}
```

建议同时在 `App.xaml.cs` 注册 `DispatcherUnhandledException` 写崩溃日志（只记录异常，不吞掉异常，不记录 API Key）：

```csharp
DispatcherUnhandledException += (_, args) =>
{
    try
    {
        var logDirectory = ChocoMinecraftLauncher.Services.LauncherPaths.LogsDirectory;
        Directory.CreateDirectory(logDirectory);
        File.AppendAllText(
            Path.Combine(logDirectory, "crash.log"),
            $"[{DateTimeOffset.Now:O}] {args.Exception}\n");
    }
    catch
    {
        // 日志失败不能覆盖原始异常。
    }
    // 不设置 args.Handled = true，保留 WPF 默认崩溃行为。
};
```

### 5.6 验收清单

- [ ] 点击「游戏」：正常显示版本列表。
- [ ] 点击「模组」：正常显示筛选栏、热门推荐和结果，不闪退。
- [ ] 点击「整合包」：正常显示导入按钮和整合包结果，不闪退。
- [ ] 点击「资源包」：正常显示筛选栏和结果，不闪退。
- [ ] 点击「光影包」：正常显示筛选栏和结果，不闪退。
- [ ] 点击「数据包」：正常显示筛选栏、存档选择器和结果，不闪退。
- [ ] 六个页签来回切换至少三轮，不出现 `InvalidOperationException`。
- [ ] 分类下拉显示「全部类型」「世界元素」「科技」等中文，不显示 `CommunityCategory { Key = ... }`。
- [ ] 版本下拉显示「全部版本」「1.20.1（当前实例）」等中文，不显示 `CommunityVersionOption { ... }`。
- [ ] 来源下拉显示「全部来源 / CurseForge / Modrinth」。
- [ ] 打开「设置」页：所有下拉正常渲染，不闪退。
- [ ] 打开任意实例详情 → 设置：版本隔离、Java、内存、GC 下拉正常，不闪退。
- [ ] `rg "DisplayMemberPath" src/ChocoMinecraftLauncher -g "*.cs" -g "*.xaml"` 返回 0 行。

---

## 6. 代码落点与实施顺序

### 6.1 代码落点

| 文件 | 改动 |
| --- | --- |
| `src/ChocoMinecraftLauncher/Assets/Blocks/Grass.png` | 从 PCL2 `Images/Blocks/Grass.png` 原样复制，64×64 透明 PNG |
| `src/ChocoMinecraftLauncher/Assets/Blocks/CommandBlock.png` | 从 PCL2 `Images/Blocks/CommandBlock.png` 原样复制，64×64 透明 PNG |
| `src/ChocoMinecraftLauncher/Assets/Blocks/CobbleStone.png` | 从 PCL2 `Images/Blocks/CobbleStone.png` 原样复制，64×64 透明 PNG |
| `src/ChocoMinecraftLauncher/Assets/Blocks/GoldBlock.png` | 从 PCL2 `Images/Blocks/GoldBlock.png` 原样复制，64×64 透明 PNG |
| `src/ChocoMinecraftLauncher/ChocoMinecraftLauncher.csproj` | 增加四个 `<Resource Include="Assets\Blocks\...png" />` |
| `src/ChocoMinecraftLauncher/MainWindow.xaml.cs` | 新增 `BlockIcon` / `GetBlockIcon` 和静态缓存；删除旧 `BlockMark`；替换三处调用 |
| 同上 | `BuildGameVersionRow()` 改为外层 `Border` 命中；`LoadGameVersionCatalogAsync()` 分组去掉 `!pinned.Contains(item)`；分组头改为 `Border` 命中 |
| 同上 | `BuildDownloadsPage()` 改为 `Grid` 根 + 吸顶 `header` + 内部 `ScrollViewer`；`GetCurrentScrollOffset()` / `RestoreScrollOffsetAfterLoad()` 增加 `_downloadScrollViewer` 回退 |
| 同上 | 删除全部 `DisplayMemberPath`；`CommunityVersionOption` 增加 `ToString()`；页签点击增加 `try/catch` |
| `tests/ChocoMinecraftLauncher.WindowChecks/Program.cs` | 新增六个下载页签打开冒烟、四个内置图标资源加载、版本行命中、吸顶页签、置顶重复出现检查 |
| `docs/AI_HANDOFF.md` | 实现完成后把 3.4 从「施工目标」改为「当前实现」并记录验证结果 |

### 6.2 实施顺序

1. **先修崩溃（§5）**：删除全部 `DisplayMemberPath`，加 `ToString()` 和页签 `try/catch`。没有这一步，其他页面无法验收。
2. **图标（§1）**：确认四枚 PNG 已在 `Assets/Blocks`，csproj 已加入四个 `Resource`；新增 `BlockIcon` / `GetBlockIcon`，替换三处调用并删除旧 `BlockMark`。不新增服务、不访问网络、不读取客户端 jar。
3. **置顶分组（§2）**：去掉 `!pinned.Contains(item)`，核对分组计数。
4. **命中区域（§3）**：重写版本行和分组头交互面。
5. **吸顶页签（§4）**：重构 `BuildDownloadsPage()`，同步滚动位置辅助函数。
6. **WindowChecks 与手工验收**：见 §7。
7. **打包**：固定命令，见 §7.4。

---

## 7. 构建、检查与打包

### 7.1 构建

```powershell
dotnet build src/ChocoMinecraftLauncher/ChocoMinecraftLauncher.csproj --no-restore
dotnet build tests/ChocoMinecraftLauncher.WindowChecks/ChocoMinecraftLauncher.WindowChecks.csproj --no-restore
```

### 7.2 WindowChecks 新增覆盖

在 `tests/ChocoMinecraftLauncher.WindowChecks/Program.cs` 增加：

1. `CheckDownloadTabsOpenAsync()`：依次调用 `ShowDownloadTabAsync("游戏"/"模组"/"整合包"/"资源包"/"光影包"/"数据包")`，每个等待完成，断言不抛异常、`_downloadResults.Children.Count > 0`。
2. `CheckBlockIconsAsync()`：对四个 pack URI 调用 `Application.GetResourceStream()`，断言流非空；用 `BitmapDecoder` 解码并转 `Bgra32`，断言 `PixelWidth == 64`、`PixelHeight == 64`；统计非透明像素数量必须大于 1200；四张图的像素哈希必须两两不同。该检查不依赖网络或客户端 jar；任何一项失败都算图标资源缺失，不允许跳过。
3. `CheckPinnedVersionsRemainInGroupAsync()`：展开正式版，断言 26.3 / 26.1 / 1.21.1 / 1.20.1 等同时存在于置顶区和分组内；分组计数等于完整正式版数量。
4. `CheckVersionRowHitTargetAsync()`：对版本行做 `InputHitTest`，至少在左内边距、图标、文字、行中空白、安装文字、右内边距六个点返回同一外层 `Border` 或其子元素，且点击只触发一次。
5. `CheckStickyDownloadTabsAsync()`：滚动内部 `ScrollViewer` 到 `ScrollableHeight`，断言页签 `header` 仍在视口内、`TranslatePoint` 的 Y 坐标不随滚动变化。
6. `CheckComboTemplateInvariantAsync()`：反射构造下载页和设置页的 ComboBox，断言所有 `ItemTemplate != null` 的控件 `DisplayMemberPath` 为空。

WindowChecks 运行：

```powershell
dotnet run --project tests/ChocoMinecraftLauncher.WindowChecks/ChocoMinecraftLauncher.WindowChecks.csproj -c Release --no-restore
```

### 7.3 手工验收矩阵

| 场景 | 操作 | 预期 |
| --- | --- | --- |
| 图标 | 打开下载 → 游戏 | 四个组头和每个版本行左侧是 PCL2 同款内置等轴方块，不是点阵、不是纯色矢量 |
| 图标纹理 | 放大截图看 24px / 48px | 草方块有草色噪点与泥土草边；命令方块有橙色边框与灰色命令屏；圆石有石纹；金块有金属高光 |
| 图标缩放 | 安装页顶部 48px | 与列表 24px 来自同一张 64×64 位图，不是第二套画法 |
| 图标离线 | 断网且无本地客户端 jar | 图标仍完整显示；本轮图标只来自程序集内四枚 PNG，不依赖网络 |
| 置顶分组 | 展开正式版 | 26.3 / 26.1 / 1.21.1 等置顶项在分组内再次出现 |
| 分组计数 | 看正式版右侧数字 | 等于完整正式版数量，不因置顶减少 |
| 行命中 | 点行左、中、右、上下边缘 | 都进入安装页，只进入一次 |
| 分组头命中 | 点分组头左、中、右 | 都展开 / 收起 |
| 吸顶 | 滚到页面底部 | 六个页签仍在顶部，可点击 |
| 返回恢复 | 进入安装页再返回 | 回到原滚动位置，页签仍吸顶 |
| 模组页 | 点击模组 | 筛选栏和热门结果正常，不闪退 |
| 整合包页 | 点击整合包 | 导入按钮和结果正常，不闪退 |
| 资源包页 | 点击资源包 | 正常，不闪退 |
| 光影包页 | 点击光影包 | 正常，不闪退 |
| 数据包页 | 点击数据包 | 正常，不闪退 |
| 设置页 | 打开设置 | 所有下拉正常，不闪退 |
| 实例设置 | 实例详情 → 设置 | 版本隔离 / Java / 内存 / GC 下拉正常，不闪退 |
| 下拉文案 | 展开分类、版本、来源 | 只显示中文标签，不显示内部记录类型 |
| DPI | 125% / 150% | 页签、图标、行高不模糊、不裁切 |

### 7.4 固定打包命令

完成任何代码、界面、资源或配置改动后，必须执行：

```powershell
dotnet publish src/ChocoMinecraftLauncher/ChocoMinecraftLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/publish/win-x64
```

确认：

```powershell
Test-Path artifacts/publish/win-x64/ChocoMinecraftLauncher.exe
Get-Item artifacts/publish/win-x64/ChocoMinecraftLauncher.exe | Select-Object Length, LastWriteTime
```

若 `win-x64` 被运行中的 EXE 锁定，发布到 `artifacts/publish/win-x64-next`，并在交付说明中写明替换步骤；不得跳过打包。发布完成后，按 `docs/AI_HANDOFF.md` 顶部要求，将 EXE 复制到 `D:\CML\` 并替换同名文件；如果 `ChocoMinecraftLauncher` 进程正在运行，先结束进程再替换。

---

## 8. 禁止事项

1. **禁止**继续用 3×3 `Border` 点阵冒充方块图标；也禁止用纯色矢量三面块、emoji（🟩、🟫、🟨）或字符画替代 §1 的四枚内置 PNG。
2. **只允许**复制 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 明确枚举的九枚 PCL2 等轴 PNG：本文件 §1 的 `Grass.png`、`CommandBlock.png`、`CobbleStone.png`、`GoldBlock.png`，加上 3.5 的 `Anvil.png`、`NeoForge.png`、`Fabric.png`、`GrassPath.png`、`Egg.png`；禁止复制 PCL2 / HMCL 的其他图标、贴图、XAML、类名、注释、源代码或配置文件。禁止把 Mojang 原版方块 PNG 提交到仓库或打包进安装包。
3. **禁止**在运行时从 PCL2 / HMCL 目录、第三方资源包、Minecraft Wiki、图床或客户端 jar 抓取 / 读取图标；本轮图标只来自程序集内的九枚 PNG。
4. **禁止**在分组过滤里再次排除 `pinned`；置顶是快捷入口，不是独立分类。
5. **禁止**把点击事件只挂在 `Grid`、`StackPanel`、`TextBlock` 等 `Background=null` 的元素上；必须挂到有背景的外层 `Border` 或 `Button`。
6. **禁止**把六个下载页签放进 `ScrollViewer` 内部；吸顶只能通过「页签在外、内容在内」的布局实现。
7. **禁止**在任何 `ItemsControl` 上同时设置 `DisplayMemberPath` 和 `ItemTemplate`；本项目统一只用 `ItemTemplate` + `ToString()` 兜底。
8. **禁止**用 `async void` 直接吞掉异常；页签点击必须 `try/catch` 并给出可读提示。
9. **禁止**跳过 WindowChecks、手工验收或打包；打包后必须确认 EXE 存在且可启动。
