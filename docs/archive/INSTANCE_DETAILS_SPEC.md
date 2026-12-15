# Choco Minecraft Launcher · 实例详情页 2.2 补充设计规范

> 3.5 补充：Minecraft / 加载器版本字段、OptiFine 显示和详情标题等轴图标统一以 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` 为准。

> 本文件是 `docs/INSTANCE_UI_SPEC.md` 与 `docs/INSTANCE_UI_POLISH_SPEC.md` 的后续补充，专门处理实例详情页本轮验收反馈：
>
> 1. 把设置页底部的「高级管理」按钮组移动到概览页；
> 2. 新增资源包、光影包、配置、日志、投影（`schematics`）文件夹入口；
> 3. 实例右键菜单新增浅红色「删除该实例」，普通点击二次确认，`Shift + 左键`跳过确认直接删除；
> 4. 「概览 / 设置」页签改大，并换成 Choco 自己的奶油 / 橙色 / 可可配色；
> 5. 加载器显示模组加载器版本，例如 `NeoForge 21.1.247`；
> 6. 删除详情页的「来源文件夹」大框；
> 7. 修复收藏实例后左侧「收藏夹」数字不实时更新的问题。
>
> 与既有文档冲突时，本文件优先；本文件未涉及的数据模型、扫描、实例设置分组继续按 `INSTANCE_UI_SPEC.md` 执行。实例列表排序不属于本文件范围，见 `docs/INSTANCE_LIST_SORT_SPEC.md`；如两者在列表排序上有交集，以 2.3 为准。
>
> **3.1 补充：** 打开详情页会把该实例写为全局「当前实例」，并在详情页标题旁显示「当前实例」徽章。该选择会持久化到 `library.json`，并决定 Mod / 资源包 / 光影包 / 数据包的默认安装目标。详见 `docs/DOWNLOAD_UI_REFINEMENT_SPEC.md` §1。
>
> **3.5 覆盖（2026-10-25）：** 本文件 §5.2 的「只从 `libraries[].name` 解析」已不足以保证真实整合包识别。Minecraft 版本按 `clientVersion` → HMCL `patches` → `--fml.mcVersion` → `inheritsFrom`（有 `jar` 时优先 `jar`）→ `libraries` 坐标 / 下载 URL / 纯版本 `id` 兜底解析；加载器按 `--fml.neoForgeVersion` / `--fml.forgeVersion` 与 `neoforge` / `forge` / `fmlloader` / `fancymodloader` / `fabric-loader` / `quilt-loader` / `liteloader` / `optifine` 识别；`LoaderVersion` 只存主加载器版本，OptiFine 单独存 `OptiFineVersion`。详情页标题图标改为九枚 PCL2 等轴 PNG，与实例列表共用 `InstanceIconAssets`。完整规则见 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3、§6。

| 项目 | 内容 |
| --- | --- |
| 文档版本 | 2.2 |
| 日期 | 2026-10-24 |
| 适用代码 | `src\ChocoMinecraftLauncher` |
| 目标框架 | WPF / C# / .NET 9 / Windows x64 |
| 关联截图 | `artifacts/ui-smoke/current-instance-advanced-management.png`、`artifacts/ui-smoke/current-instance-detail-overview.png` |
| 优先级 | 本轮 P0 |
| 视觉基线 | `docs/UI_DESIGN_SPEC.md` + `docs/INSTANCE_UI_SPEC.md` + `docs/INSTANCE_UI_POLISH_SPEC.md` |

---

## 0. 反馈截图与现状

### 0.1 当前「高级管理」

![当前高级管理](../artifacts/ui-smoke/current-instance-advanced-management.png)

当前按钮组位于设置页底部：

```text
高级管理
[打开实例文件夹] [复制实例路径] [打开存档] [打开 Mod] [打开截图]
```

问题：

- 这些是高频操作，却被放在设置页最底部，用户需要先进入详情、再切到设置、再滚到底部。
- 按钮使用默认 `SecondaryButton` 外观，尺寸、间距和图标不统一。
- 缺少资源包、光影包、配置、日志、投影等常用目录。
- 这些按钮和「设置」页的表单混在一起，职责不清。

### 0.2 当前实例详情页

![当前实例详情页](../artifacts/ui-smoke/current-instance-detail-overview.png)

问题：

- 「概览 / 设置」页签是 WPF 默认 TabControl，尺寸小、白底、直角感明显，和 Choco 不统一。
- 加载器卡片只显示 `NeoForge`，没有版本号。
- 第三个「来源文件夹」大框占据整行空间，信息价值低。
- 实例信息卡里已经有路径，来源文件夹在实例列表页已经可见，详情页无需重复。
- 详情页没有快捷操作区。

---

## 1. 本轮目标与边界

### 1.1 目标

- 详情页打开后，用户无需切到设置页就能完成所有“打开文件夹 / 复制路径”操作。
- 所有常用目录入口在同一张「快捷操作」卡里，数量和顺序固定，避免以后每加一个文件夹就重新排版。
- 页签更明显、更大、更像 Choco 自己组件。
- 加载器名称必须带版本；无版本时只显示名称，不伪造版本。
- 删除是显眼但受控的危险操作：浅红菜单项 + 二次确认；`Shift + 左键`只跳过确认，不改变“移入回收站”的安全语义。
- 收藏数字与收藏状态同步，点击星标后左侧立即变化，不需要刷新页面。

### 1.2 不做

- 不在这一轮实现永久删除（`Shift + 左键`也不永久删除）。
- 不在这一轮新增 Mod / 资源包 / 光影包的实际管理列表；只提供文件夹入口。
- 不把「打开文件夹」按钮重新放回设置页。
- 不改变实例扫描、`library.json` schema、版本隔离语义。
- 不删除来源文件夹记录或磁盘文件夹，除非用户明确删除的是实例本身。

### 1.3 安全底线

- 删除实例默认移入 Windows 回收站，不直接永久删除。
- `Shift + 左键`只跳过二次确认，仍然移入回收站。
- 实例正在运行时禁止删除。
- 删除只影响该实例目录，不影响同一来源下的其他实例。
- 版本隔离关闭时，共享的 `saves` / `mods` / `resourcepacks` 等目录不在实例目录下；删除实例不应删除共享目录。
- 所有路径必须来自固定枚举映射，不接受用户输入的相对路径或命令行拼接。

---

## 2. 概览页新布局

### 2.1 页面结构

```text
实例详情
┌────────────────────────────────────────────────────────────────────┐
│ ← 返回实例   1.21.1 NeoForge 测试                       [启动]      │
│              Minecraft 1.21.1 · NeoForge 21.1.247                 │
│                                                                    │
│  [ 概览 ] [ 设置 ]   ← 56px 高的 Choco 胶囊页签                    │
├────────────────────────────────────────────────────────────────────┤
│ ┌ 实例信息 ────────────────────────────────────────────────────┐   │
│ │ 版本文件已识别，可以继续调整 Choco 的单实例设置。             │   │
│ │ 实例路径：<external-launcher>\PCL2\.minecraft\versions\1.21.1 NeoForge 测试│   │
│ │                                                    [复制]     │   │
│ └──────────────────────────────────────────────────────────────┘   │
│                                                                    │
│ ┌ Minecraft 版本 ─────────────┐  ┌ 加载器 ──────────────────────┐  │
│ │ 1.21.1                      │  │ NeoForge 21.1.247            │  │
│ └─────────────────────────────┘  └──────────────────────────────┘  │
│                                                                    │
│ ┌ 快捷操作 ────────────────────────────────────────────────────┐   │
│ │ [打开实例文件夹] [复制实例路径] [打开存档] [打开 Mod]        │   │
│ │ [打开资源包] [打开光影包] [打开配置] [打开日志]              │   │
│ │ [打开投影] [打开截图]                                        │   │
│ └──────────────────────────────────────────────────────────────┘   │
└────────────────────────────────────────────────────────────────────┘
```

### 2.2 布局要求

- 详情页内容宽度撑满可用区域，左右内边距 32（窄窗口 24）。
- Hero / 标题区与页签栏间距 16；页签栏与内容间距 16。
- 实例信息卡：全宽，圆角 16，`BrushCream50` 背景，1px `BrushCream300` 边框，内边距 20。
- 两个统计卡：两列等宽，间距 12；左侧 `BrushOrange100`，右侧 `BrushCream200`；高度 96；圆角 16；内边距 18。
- 快捷操作卡：全宽，圆角 16，`BrushCream50` 背景，1px `BrushCream300`，内边距 20。
- 卡片之间纵向间距 12；不再保留第三个「来源文件夹」统计卡。

### 2.3 删除来源文件夹卡

- 移除 `InfoCard("来源文件夹", instance.FolderName, ...)`。
- 概览页不再展示来源文件夹名称、来源路径或来源徽章。
- 来源筛选仍然保留在实例库左侧源栏；详情页不再重复。
- Hero 副标题不要拼接来源名；改为 `Minecraft {版本} · {LoaderDisplay}`。
- 实例列表行仍可保留来源名（用于筛选上下文），这不属于详情页改动。

### 2.4 两个统计卡

| 卡片 | 主值 | 视觉 |
| --- | --- | --- |
| Minecraft 版本 | `instance.MinecraftVersion ?? "未知"`，如 `1.21.1` | 背景 `BrushOrange100`；标签 12/600 `BrushTextSecondary`；值 20/700 `BrushTextPrimary` |
| 加载器 | `instance.LoaderDisplay`，如 `NeoForge 21.1.247` | 背景 `BrushCream200`；标签 12/600 `BrushTextSecondary`；值 20/700 `BrushTextPrimary`；版本号与名称同字号，不用小号上标 |

注意：不要用实例显示名或版本文件夹名冒充 Minecraft 版本。截图里的 `1.21.1 NeoForge 测试` 是文件夹名，应只作为实例名称；`Minecraft 版本`卡必须显示解析出的 `1.21.1`。

---

## 3. 快捷操作卡

### 3.1 操作清单（顺序固定）

| # | 按钮文字 | 目标目录 / 行为 | 图标语义 |
| --- | --- | --- | --- |
| 1 | 打开实例文件夹 | 实例根目录 `instance.Path` | folder |
| 2 | 复制实例路径 | 复制 `instance.Path` 到剪贴板 | copy |
| 3 | 打开存档 | `saves` | archive / save |
| 4 | 打开 Mod | `mods` | puzzle / mod |
| 5 | 打开资源包 | `resourcepacks` | package |
| 6 | 打开光影包 | `shaderpacks` | sun / shader |
| 7 | 打开配置 | `config` | sliders |
| 8 | 打开日志 | `logs` | file-text |
| 9 | 打开投影 | `schematics` | layers / cube |
| 10 | 打开截图 | `screenshots` | camera |

补充：

- 「打开投影」的 Tooltip 固定为 `打开 schematics 文件夹`；不要写成 `schematic`。
- 「打开光影包」的目录是 `shaderpacks`，不是 `shaders`。
- 「打开配置」是 `config`，不是 `configs`。
- 「打开日志」是 `logs`，不是 `log`。
- 「打开截图」是 `screenshots`，不是 `screenshot`。
- 「复制实例路径」不打开文件夹，只复制；成功后 Toast「实例路径已复制」。

### 3.2 按钮视觉

`QuickActionButton`：

| 状态 | 背景 | 边框 | 文字 | 图标 |
| --- | --- | --- | --- | --- |
| 默认 | `BrushCream50` | 1px `BrushCream300` | `BrushTextPrimary` 13/500 | `BrushCocoa500` |
| Hover | `BrushSurfaceHover` | 1px `BrushOrange300` | `BrushTextPrimary` | `BrushOrange600` |
| Pressed | `BrushCream200` | 1px `BrushOrange400` | `BrushTextPrimary` | `BrushOrange700` |
| Focus | `BrushCream50` | 1px `BrushOrange500` + `ShadowFocus` | `BrushTextPrimary` | `BrushOrange600` |
| Disabled | `BrushCream200` | 1px `BrushCream300` | `BrushCocoa300` | `BrushCocoa300` |

尺寸：

- 高 44，最小宽度 150，左右内边距 14。
- 圆角 12。
- 图标 18×18，图标和文字间距 8。
- 按钮间距 8；行间距 8。
- 使用 `WrapPanel` 自动换行，不要用固定 5 列的 `UniformGrid`：
  - 内容宽 ≥ 900：每行 5 个。
  - 内容宽 720–899：每行 4 个。
  - 内容宽 < 720：每行 3 个（本项目最小窗口 1024 时通常仍有 4 个）。
- 按钮文字不能截断；最小宽度 150 下「打开实例文件夹」为 6 个汉字，13px 足够。

### 3.3 目录不存在时的行为

为兼容首次启动、尚未生成日志 / 截图的实例，采用“按需创建空目录”：

| 条件 | 行为 |
| --- | --- |
| 实例根目录存在，子目录存在 | 直接打开 |
| 实例根目录存在，子目录不存在 | 点击时创建空目录，然后打开；不写入任何文件 |
| 实例根目录不存在 / 实例损坏 | 所有文件夹按钮禁用；Tooltip「实例文件夹不存在」；「复制实例路径」仍可用 |
| 版本隔离关闭 | 打开游戏根目录下对应的共享文件夹，并在 Tooltip 标明「共享目录」 |
| 版本隔离跟随全局 | 按全局默认值解析；默认按开启处理 |
| 创建目录失败 | 不打开；Toast「无法创建文件夹：{原因}」 |

说明：

- 只创建固定白名单目录：`saves`、`mods`、`resourcepacks`、`shaderpacks`、`config`、`logs`、`schematics`、`screenshots`。
- 不对 `instance.Path` 之外的用户输入做拼接；子目录名来自枚举。
- 如果版本隔离关闭，创建的是共享游戏目录，可能影响其他实例；Tooltip 必须明确显示「共享目录」。
- 不自动生成 `latest.log`、截图、投影文件或任何占位文件。

### 3.4 路径解析规则

新增 `InstanceFolderKind`：

```csharp
public enum InstanceFolderKind
{
    InstanceRoot,
    Saves,
    Mods,
    ResourcePacks,
    ShaderPacks,
    Config,
    Logs,
    Schematics,
    Screenshots
}
```

解析优先级：

1. `InstanceRoot` 永远返回 `instance.Path`。
2. `VersionIsolation == On`：返回 `Path.Combine(instance.Path, subfolder)`。
3. `VersionIsolation == Off`：返回 `Path.Combine(gameFolder.Path, subfolder)`；`gameFolder` 由 `instance.FolderId` 在 `InstanceCatalog.Library.Folders` 中查找。
4. `VersionIsolation == Inherit`：读取 `GlobalLaunchDefaults.VersionIsolation`；当前默认开启，按第 2 条处理。
5. 如果 `instance.IsBroken` 或根目录不存在：返回 `null`，按钮禁用。
6. 返回前用 `Path.GetFullPath` 归一化，并确认结果位于允许的 `instance.Path` 或 `gameFolder.Path` 下；不合法则禁用并记录日志。

打开：

```csharp
if (!Directory.Exists(path))
    Directory.CreateDirectory(path);

Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"")
{
    UseShellExecute = true
});
```

只允许 `explorer.exe` 打开目录；不要把路径传给 `cmd.exe` 或未转义的命令行。

### 3.5 从设置页迁移

当前 `BuildInstanceSettingsPanel` 中的 `management` 卡片：

```csharp
management.Children.Add(Text("高级管理", ...));
managementButtons.Children.Add(ActionButton("打开实例文件夹", ...));
// 打开存档 / Mod / 截图...
stack.Children.Add(Card(management, ...));
```

处理：

- 删除设置页的「高级管理」卡片及这组文件夹按钮。
- 设置页不再出现「打开实例文件夹 / 复制实例路径 / 打开存档 / 打开 Mod / 打开截图」。
- 原有 P1 的「重命名版本文件夹」「导出启动脚本」如果尚未实现，不要留下空卡片；实现时放在设置页底部的「高级工具」折叠卡，不与快捷操作重复。
- 删除实例不再放在设置页危险区，移动到实例右键菜单（见 §6）。

---

## 4. 页签（Tab）改版

### 4.1 目标

当前 `TabControl` 使用 WPF 默认样式，页签小、直角、白底。改为 Choco 胶囊页签：

```text
┌────────────────────────────────────────────┐
│  ┌────────────┐  ┌────────────┐            │
│  │   概览     │  │   设置     │            │
│  └────────────┘  └────────────┘            │
│   橙色胶囊         奶油底、可可字           │
└────────────────────────────────────────────┘
```

### 4.2 规格

| 属性 | 规格 |
| --- | --- |
| 页签栏容器 | 背景 `BrushCream200`，圆角 12，内边距 4，高度 56，左对齐 |
| 页签项 | 高 44，最小宽度 104，左右内边距 20，圆角 9，间距 4 |
| 字号 | 15 / 600 |
| 默认文字 | `BrushCocoa600` |
| 默认背景 | 透明 |
| Hover 背景 | `BrushCream100` |
| Hover 文字 | `BrushOrange700` |
| 选中背景 | `BrushOrange500` |
| 选中文字 | `BrushTextOnDark` |
| 选中 Hover 背景 | `BrushOrange600` |
| 选中阴影 | `ShadowSmall` |
| 禁用 | 背景透明，文字 `BrushCocoa300` |
| 焦点 | `ShadowFocus`，不改变尺寸 |
| 内容区 | 距页签栏 16，背景透明，无系统边框 |

- 不要使用默认 `TabControl` 的白色内容边框、3D 阴影或系统蓝色选中线。
- 页签栏必须左对齐，不拉伸到整行。
- P0 只显示「概览 / 设置」；P1 页签（模组 / 资源 / 存档 / 日志 / 导出）实现后再出现。
- 页面切换动画 120ms 淡入；不要横向滑动。
- 键盘：Left / Right 切换，Home / End 到首尾，Enter / Space 选中；焦点环可见。

### 4.3 XAML 结构示意

```xml
<Style x:Key="ChocoTabControl" TargetType="{x:Type TabControl}">
  <Setter Property="Background" Value="Transparent" />
  <Setter Property="BorderThickness" Value="0" />
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="{x:Type TabControl}">
        <Grid KeyboardNavigation.TabNavigation="Local">
          <Grid.RowDefinitions>
            <RowDefinition Height="Auto" />
            <RowDefinition Height="*" />
          </Grid.RowDefinitions>
          <Border Background="{StaticResource BrushCream200}"
                  CornerRadius="12"
                  Padding="4"
                  HorizontalAlignment="Left">
            <TabPanel x:Name="HeaderPanel"
                      IsItemsHost="True"
                      KeyboardNavigation.TabIndex="1"
                      Panel.ZIndex="1" />
          </Border>
          <ContentPresenter x:Name="PART_SelectedContentHost"
                            Grid.Row="1"
                            Margin="0,16,0,0"
                            Content="{TemplateBinding SelectedContent}"
                            ContentTemplate="{TemplateBinding SelectedContentTemplate}" />
        </Grid>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>

<Style x:Key="ChocoTabItem" TargetType="{x:Type TabItem}">
  <Setter Property="Height" Value="44" />
  <Setter Property="MinWidth" Value="104" />
  <Setter Property="Padding" Value="20,0" />
  <Setter Property="Margin" Value="0,0,4,0" />
  <Setter Property="FontSize" Value="15" />
  <Setter Property="FontWeight" Value="SemiBold" />
  <Setter Property="Foreground" Value="{StaticResource BrushCocoa600}" />
  <Setter Property="Cursor" Value="Hand" />
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="{x:Type TabItem}">
        <Border x:Name="Root"
                Background="Transparent"
                CornerRadius="9"
                Padding="{TemplateBinding Padding}">
          <ContentPresenter ContentSource="Header"
                            HorizontalAlignment="Center"
                            VerticalAlignment="Center" />
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property="IsMouseOver" Value="True">
            <Setter TargetName="Root" Property="Background" Value="{StaticResource BrushCream100}" />
            <Setter Property="Foreground" Value="{StaticResource BrushOrange700}" />
          </Trigger>
          <Trigger Property="IsSelected" Value="True">
            <Setter TargetName="Root" Property="Background" Value="{StaticResource BrushOrange500}" />
            <Setter TargetName="Root" Property="Effect" Value="{StaticResource ShadowSmall}" />
            <Setter Property="Foreground" Value="{StaticResource BrushTextOnDark}" />
          </Trigger>
          <MultiTrigger>
            <MultiTrigger.Conditions>
              <Condition Property="IsSelected" Value="True" />
              <Condition Property="IsMouseOver" Value="True" />
            </MultiTrigger.Conditions>
            <Setter TargetName="Root" Property="Background" Value="{StaticResource BrushOrange600}" />
            <Setter Property="Foreground" Value="{StaticResource BrushTextOnDark}" />
          </MultiTrigger>
          <Trigger Property="IsEnabled" Value="False">
            <Setter Property="Foreground" Value="{StaticResource BrushCocoa300}" />
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
```

注意：

- 触发器顺序很重要：`IsSelected` 必须放在 `IsMouseOver` 之后，`MultiTrigger` 放在最后；否则选中项 hover 时会被奶油底色覆盖。
- `TabControl` 的 `ContentPresenter` 使用 `SelectedContent` / `SelectedContentTemplate`，不要只写 `ContentSource="SelectedContent"`。
- 在 `App.xaml` 或 `Styles/ChocoControls.xaml` 注册隐式样式：

```xml
<Style TargetType="{x:Type TabControl}" BasedOn="{StaticResource ChocoTabControl}" />
<Style TargetType="{x:Type TabItem}" BasedOn="{StaticResource ChocoTabItem}" />
```

- 现有代码 `new TabControl { Background = Brushes.Transparent, BorderThickness = new Thickness(0) }` 要删除局部样式覆盖，改成 `Style = (Style)FindResource("ChocoTabControl")`。
- 现有 `TabItem` 也要显式应用 `ChocoTabItem`，或依赖隐式样式。

---

## 5. 加载器版本显示

### 5.1 数据模型

当前 `MinecraftInstance` 只有 `string Loader`：

```csharp
public sealed record MinecraftInstance(
    Guid FolderId,
    string FolderName,
    string VersionFolderName,
    string Path,
    string DisplayName,
    string? MinecraftVersion,
    string Loader,
    bool IsBroken,
    string? Error,
    DateTimeOffset DiscoveredAt);
```

增加 `LoaderVersion` 和只读显示属性：

```csharp
public sealed record MinecraftInstance(
    Guid FolderId,
    string FolderName,
    string VersionFolderName,
    string Path,
    string DisplayName,
    string? MinecraftVersion,
    string Loader,
    string? LoaderVersion,
    bool IsBroken,
    string? Error,
    DateTimeOffset DiscoveredAt,
    string? InstallKind = null,
    string? InstallStatus = null,
    string? OptiFineVersion = null,
    InstanceVersionKind VersionKind = InstanceVersionKind.Release)
{
    public string LoaderDisplay
    {
        get
        {
            var value = string.IsNullOrWhiteSpace(LoaderVersion)
                ? Loader
                : $"{Loader} {LoaderVersion}";
            return string.IsNullOrWhiteSpace(OptiFineVersion)
                ? value
                : $"{value} + OptiFine";
        }
    }
}
```

所有构造 `MinecraftInstance` 的位置（包括 `Broken` 工厂方法）都要补 `LoaderVersion` / `OptiFineVersion` / `VersionKind` 参数。不要用 `DisplayName` 或 `VersionFolderName` 顶替版本号。`LoaderVersion` 不得拼接 `+ OptiFine`，否则统计卡和安装版本列表会被污染。

### 5.2 解析规则

> **3.5 覆盖：** 本节只保留 Maven 版本提取的表格；加载器识别和 Minecraft 版本解析以 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §6 为准。真实实现不得只查 `libraries[].name`，必须先合并 `arguments.game`、HMCL `patches`、`clientVersion` 和 `inheritsFrom` 父链。

在 `VersionMetadataParser`（3.5 新增）内返回 `ParsedVersionMetadata(string? MinecraftVersion, string Loader, string? LoaderVersion, string? OptiFineVersion, InstanceVersionKind VersionKind)`。主加载器版本从 `arguments.game` 和 `libraries[].name` 提取：

| 加载器 | 依赖库示例 | 提取规则 | 显示 |
| --- | --- | --- | --- |
| NeoForge | `net.neoforged:neoforge:21.1.247` | `groupId:artifactId:version` 的第三段 | `NeoForge 21.1.247` |
| Forge | `net.minecraftforge:forge:1.21.1-52.0.1` | 第三段按最后一个 `-` 取后缀 | `Forge 52.0.1` |
| Fabric | `net.fabricmc:fabric-loader:0.16.10` | 第三段 | `Fabric 0.16.10` |
| Quilt | `org.quiltmc:quilt-loader:0.27.1` | 第三段 | `Quilt 0.27.1` |
| LiteLoader | `com.mumfrey:liteloader:1.12.2` | 第三段 | `LiteLoader 1.12.2` |
| 原版 | 无 | 无 | `原版` |
| OptiFine 附加 | `optifine:OptiFine:1.21.1_HD_U_I6` | 能解析则附加在加载器后 | `NeoForge 21.1.247 + OptiFine` |

补充规则：

- **NeoForge 版本优先 `--fml.neoForgeVersion`**；其次 `net.neoforged:neoforge`，再次 `net.neoforged:forge` 去掉 MC 前缀。`net.neoforged.fancymodloader:loader` 的版本是 FML 版本，不能当 NeoForge 版本；`--fml.fmlVersion` 同样不能。
- **Forge 版本优先 `--fml.forgeVersion`**；其次 `net.minecraftforge:forge`、`net.minecraftforge:minecraftforge`、`net.minecraftforge:fmlloader`。1.20.1+ 的 `fmlloader:1.20.1-47.4.6` 是有效 Forge 证据，显示 `47.4.6`。
- NeoForge 必须在 Forge 之前判断；`net.minecraftforge:srgutils`、`accesstransformers`、`coremods` 等公共库不是 Forge 证据。
- Minecraft 版本按 `clientVersion` → HMCL `patches[id="game"]` → `--fml.mcVersion` → `inheritsFrom` 父链解析；`id` 只有整体符合版本格式时才可兜底，禁止从整合包名 / 文件夹名截取数字。
- `libraries[].name` 可能是三段或四段 Maven 坐标；只处理前三段，忽略 classifier。
- 解析失败返回 `null`，UI 只显示加载器名，不显示假版本。
- 版本号保留原始字符串，不自行补零或改写。
- OptiFine 版本存 `OptiFineVersion`，`LoaderDisplay` 只追加一次 `+ OptiFine`；把 OptiFine 当主加载器时 `Loader = "原版"`。
- 完整 fixtures 和验收样例见 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §6.11。

### 5.3 UI 展示

- 概览统计卡：`加载器` 值使用 `LoaderDisplay`，例如 `NeoForge 21.1.247`。
- Hero 副标题：`Minecraft {MinecraftVersion} · {LoaderDisplay}`，例如 `Minecraft 1.21.1 · NeoForge 21.1.247`。
- 实例列表行：加载器徽章可只显示 `NeoForge`，Tooltip 显示 `NeoForge 21.1.247`；列表空间不足时不要挤掉实例名。
- 详情页不要显示单独的 `来源文件夹`，因此副标题只保留游戏版本和加载器。
- 未知加载器显示 `未知`，不显示 `未知 0.0.0`。
- 原版显示 `原版`，不加版本号。

### 5.4 验收示例

| 版本 JSON 依赖 | 期望显示 |
| --- | --- |
| `net.neoforged:neoforge:21.1.247` | `NeoForge 21.1.247` |
| `net.minecraftforge:forge:1.21.1-52.0.1` | `Forge 52.0.1` |
| `net.fabricmc:fabric-loader:0.16.10` | `Fabric 0.16.10` |
| `org.quiltmc:quilt-loader:0.27.1` | `Quilt 0.27.1` |
| 只有 `id` 含 `neoforge`，无版本库 | `NeoForge` |
| 无加载器依赖 | `原版` |

---

## 6. 右键菜单删除实例

### 6.1 菜单结构

在 `INSTANCE_UI_POLISH_SPEC.md` 的菜单基础上，底部新增删除项：

```text
┌──────────────────────────────────────┐
│  ▶   启动该实例                      │
│  ──────────────────────────────────  │
│  ✎   改名…                           │
│  ▣   打开实例所在文件夹              │
│  </> 用 VS Code 打开          [未安装]│
│  ──────────────────────────────────  │
│  ⚙   实例设置…                       │
│  ⧉   复制实例路径                    │
│  ──────────────────────────────────  │
│  🗑   删除该实例          [Shift+左键]│  ← 浅红底、红字、独立一整行
└──────────────────────────────────────┘
```

- 菜单宽度从 248 改为 264，给「删除该实例」和快捷键提示留空间。
- 删除项必须独立成组，上方有 1px `BrushCream300` 分隔线，不能混在普通操作里。
- 删除项在菜单打开时就显示浅红背景，不要只在 hover 时才变红。
- 不新增「永久删除」项；`Shift + 左键`只跳过确认，不改变回收站语义。

### 6.2 删除项视觉

| 属性 | 值 |
| --- | --- |
| 高度 | 40（比其他菜单项高 4px，形成强调） |
| 背景 | `BrushDangerSoft` `#F8E4DE` |
| 边框 | 1px `BrushDangerBorder` `#E5B7AB` |
| 圆角 | 8 |
| 图标 | 18px 垃圾桶，`BrushDanger` `#A83E2C` |
| 文字 | `删除该实例`，13/600，`BrushDanger` |
| 右侧提示 | `Shift+左键`，10.5/500，`#8C2F20`，可用浅红胶囊底 |
| Hover 背景 | `BrushDangerSoftHover` `#F2D1C9` |
| Pressed 背景 | `BrushDangerSoftPressed` `#EBC3B9` |
| Disabled 背景 | `BrushCream200` |
| Disabled 文字 | `BrushCocoa300` |
| 焦点 | 1px `BrushDanger` 内描边或 `ShadowFocus`，不改变尺寸 |

新增颜色 token：

```xml
<SolidColorBrush x:Key="BrushDangerSoft" Color="#F8E4DE" />
<SolidColorBrush x:Key="BrushDangerSoftHover" Color="#F2D1C9" />
<SolidColorBrush x:Key="BrushDangerSoftPressed" Color="#EBC3B9" />
<SolidColorBrush x:Key="BrushDangerBorder" Color="#E5B7AB" />
```

如果 `BrushDangerSoft` 已存在，复用；不要重复定义。

WPF 提示：

- `ChocoMenuItem` 模板根 Border 必须使用 `Background="{TemplateBinding Background}"`，否则样式里的浅红背景不会显示。
- 为危险项单独提供 `ChocoDangerMenuItem`（`BasedOn="{StaticResource ChocoMenuItem}"` 或独立模板），不要给所有菜单项设置红色。
- 图标 `Path.Stroke` 绑定 `Foreground`，确保 hover / disabled 时变色。
- 右侧 `Shift+左键` 建议放在 Header 的 Grid 内，避免 `MenuItem.Tag` 布局在不同 DPI 下错位。

### 6.3 点击行为

| 操作 | 行为 |
| --- | --- |
| 普通左键点击「删除该实例」 | 打开二次确认弹窗；确认后移入回收站 |
| `Shift + 左键`点击「删除该实例」 | 不打开弹窗，直接移入回收站；Toast「实例已移到回收站」 |
| 键盘 Enter / Space 激活 | 始终打开确认弹窗，不因键盘 Shift 状态跳过 |
| 实例正在运行 | 菜单项禁用，Tooltip「请先关闭游戏」 |
| 实例文件夹不存在 | 菜单项文字改为「从实例库移除」；确认后只删除 `library.json` 记录，不操作磁盘 |
| 删除失败 | 保留实例和记录，显示 `ChocoMessageDialog` 错误，不刷新掉行 |

`Shift` 只对鼠标左键生效，避免用户按住 Shift 键盘操作时误删。

### 6.4 二次确认弹窗

新增 `DeleteInstanceDialog`（自定义无边框 Window，不使用 `MessageBox`）。

尺寸：480×自动高度（约 340），圆角 20，背景 `BrushCream50`，`ShadowMedium`，遮罩 `rgba(36,22,16,.45)`。

结构：

1. 左上 44×44 圆形 `BrushDangerSoft` 底 + 红色垃圾桶图标。
2. 标题「删除实例？」20/700 `BrushTextPrimary`。
3. 实例名：`「1.21.1 NeoForge 测试」` 14/600。
4. 路径胶囊：`BrushCream200` 背景，12px 等宽，单行省略，Tooltip 显示完整路径。
5. 警告条：`BrushDangerSoft` 背景，左侧 3px `BrushDanger`，文字 12/400 `BrushDanger`：
   > 将把整个实例文件夹移到回收站，包括 Mod、资源包、光影包、配置、日志、投影和版本隔离存档。共享存档不会受影响。
6. 辅助说明 11px `BrushTextTertiary`：
   > 文件会进入 Windows 回收站，可在回收站还原。不会删除同一来源下的其他实例。
7. 底部按钮右对齐：
   - `取消`：`SecondaryButton`，默认焦点。
   - `移到回收站`：`DangerButton`，背景 `BrushDanger`，文字 `BrushTextOnDark`，圆角 12，高 40。危险操作明确，但不使用发光或闪烁。

行为：

- `Esc` / 右上角关闭 / 点击遮罩：取消。
- 默认焦点在「取消」；`Enter` 不默认执行删除。
- 只有点击「移到回收站」才执行。
- 弹窗打开时禁用背后的实例列表滚动和右键菜单。
- 删除成功后：行 150ms 淡出移除；更新全部/收藏夹/文件夹计数；如果当前列表为空，显示空状态；Toast「实例已移到回收站」。
- 删除失败：弹窗关闭但保留实例；显示错误原因，不清空 `library.json`。

### 6.5 删除实现

建议在 `InstanceCatalog` 增加：

```csharp
public async Task DeleteInstanceAsync(MinecraftInstance instance, bool moveToRecycleBin = true)
{
    if (moveToRecycleBin && Directory.Exists(instance.Path))
    {
        Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(
            instance.Path,
            Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
            Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
    }

    await RemoveOverrideAsync(instance);
}
```

要求：

- 删除前检查 `IInstanceLaunchService` 是否正在运行；运行中直接返回“请先关闭游戏”。
- `Directory.Exists(instance.Path)` 为 false 时，只移除记录，不调用回收站 API。
- 回收站 API 失败时不要删除 `InstanceOverride`；先移动成功，再清理记录。
- 删除后清理该实例的 `InstanceOverride`、收藏状态和实例设置；不要删除其他实例。
- 版本隔离关闭时，共享 `saves` / `mods` / `resourcepacks` 等目录不在 `instance.Path` 下，不会被本次删除影响；弹窗中要说明。
- 不直接调用 `Directory.Delete(path, recursive: true)`；必须走回收站。
- 不删除 `library.json` 整个文件，只更新对应条目并原子写入。

### 6.6 事件路由（避免双触发）

```csharp
var shiftDelete = false;

deleteItem.PreviewMouseLeftButtonDown += (_, e) =>
{
    shiftDelete = e.ChangedButton == MouseButton.Left
        && Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
};

deleteItem.Click += async (_, _) =>
{
    var skipConfirmation = shiftDelete;
    shiftDelete = false;
    await DeleteInstanceAsync(instance, skipConfirmation);
};
```

- 不要用 `Keyboard.Modifiers` 在 `Click` 里直接判断，因为键盘 Enter 也可能带着 Shift；只在鼠标左键按下时记录。
- `PreviewMouseLeftButtonDown` 不设置 `e.Handled = true`，让菜单项正常关闭并触发 `Click`。
- 如果改用 `PreviewMouseLeftButtonUp` 直接执行，必须设置 `e.Handled = true` 并关闭菜单，避免 `Click` 再执行一次。
- `DeleteInstanceAsync` 内部再次检查 running 状态，不依赖菜单项的 `IsEnabled`。

---

## 7. 收藏计数实时更新（缺陷修复）

### 7.1 当前问题

当前 `BuildInstanceLibraryPage` 中：

```csharp
var favoriteCount = instances.Count(instance => _services.InstanceCatalog.IsFavorite(instance));
var favoritesButton = CreateSourceButton("收藏夹", favoriteCount, () => { ... });
```

`favoriteCount` 是页面构建时算出的局部 `int`，被 `CreateSourceButton` 捕获成固定文本。星标点击后：

```csharp
await _services.InstanceCatalog.SetFavoriteAsync(instance, !oldValue);
refreshRows();
```

`refreshRows()` 只重建右侧实例列表，不会重建左侧源栏，所以「收藏夹」后面的数字保持不变，直到切换页面或重新进入实例页。

### 7.2 修复要求

- 左侧源栏的「收藏夹」计数必须绑定到一个可更新的 `TextBlock` 或 ViewModel 属性，不能只捕获 `int`。
- 星标点击成功后立即更新计数：`+1` / `-1`，不需要刷新页面。
- 详情页「收藏此实例」CheckBox 变化也要更新（如果详情页返回实例列表，重新计算即可；如果详情页与源栏同时存在，则同步更新）。
- 删除实例后更新收藏夹计数（如果删除的是收藏实例）。
- 刷新、添加/移除文件夹、重启后重新计算，不能使用缓存旧值。
- 失败回滚：`SetFavoriteAsync` 抛异常时计数不能变；先 await 成功，再更新 UI 文本。
- 当前 `收藏夹` 计数把损坏实例也计入；保持现有语义，不在本次修改。

### 7.3 推荐实现

代码隐藏方案（最小改动）：

```csharp
Button CreateSourceButton(string label, int itemCount, out TextBlock countLabel, Action click)
{
    // ...
    countLabel = Text(itemCount.ToString(), 12, FontWeights.SemiBold, "BrushTextSecondary");
    // ...
}

var favoriteCountText = default(TextBlock);
var favoritesButton = CreateSourceButton(
    "收藏夹",
    instances.Count(i => _services.InstanceCatalog.IsFavorite(i)),
    out favoriteCountText,
    () => { ... });

void UpdateFavoriteCount()
{
    if (favoriteCountText is not null)
        favoriteCountText.Text = instances.Count(i => _services.InstanceCatalog.IsFavorite(i)).ToString();
}
```

星标点击：

```csharp
favorite.Click += async (_, args) =>
{
    args.Handled = true;
    var oldValue = _services.InstanceCatalog.IsFavorite(instance);
    try
    {
        await _services.InstanceCatalog.SetFavoriteAsync(instance, !oldValue);
        UpdateFavoriteCount();
        refreshRows();
    }
    catch
    {
        ShowToast("收藏失败，请重试");
    }
};
```

如果项目已经拆成 ViewModel，则使用：

```csharp
public int FavoriteCount => Instances.Count(i => i.IsFavorite);
```

并在 `InstanceCatalog.Changed` 或 `SetFavoriteAsync` 后 `OnPropertyChanged(nameof(FavoriteCount))`；源栏用 `{Binding FavoriteCount}`。

### 7.4 验收

- [ ] 在「全部实例」点击星标：星标立即填充，左侧「收藏夹」数字立即 +1。
- [ ] 再次点击：数字立即 -1。
- [ ] 在「收藏夹」视图取消收藏：行移除，数字立即 -1；空状态正确。
- [ ] 收藏失败：星标和数字都不变，显示 Toast。
- [ ] 切换页面再回来，数字与收藏状态一致。
- [ ] 删除一个收藏实例后，数字立即减少。
- [ ] 不通过整页重建来刷新数字；滚动位置和搜索条件不应丢失。

---

## 8. 实现落点

### 8.1 文件级改动

| 文件 | 改动 |
| --- | --- |
| `Models/InstanceModels.cs` | `MinecraftInstance` 增加 `string? LoaderVersion`、`string? OptiFineVersion`、`VersionKind`、`LoaderDisplay`；所有构造调用补参数 |
| `Services/VersionMetadataParser.cs`（3.5 新增） | 按 §5.2 / `INSTANCE_DOWNLOAD_35_SPEC.md` §6 解析 `clientVersion`、`patches`、`--fml.*`、`inheritsFrom`、`fmlloader`、`fancymodloader` 与各加载器 Maven 坐标 |
| `Services/InstanceScanner.cs` | 调用 `VersionMetadataParser`，不再自行用 `inheritsFrom` + `id` 猜版本 |
| `Controls/InstanceIconAssets.cs`（3.5 新增） | 详情页标题图标与实例列表共用九枚 PCL2 等轴 PNG |
| `Services/InstanceCatalog.cs` | 增加删除实例/移除记录方法；收藏变更后触发计数刷新事件 |
| `MainWindow.xaml.cs` | 概览布局、快捷操作、删除菜单、收藏计数、页签样式应用 |
| `Styles/ChocoControls.xaml` | `ChocoTabControl`、`ChocoTabItem`、`QuickActionButton`、`ChocoDangerMenuItem`、`DangerButton` |
| `App.xaml` | 注册隐式 TabControl/TabItem 样式；补充危险色 token |

### 8.2 当前代码对应位置

- `BuildInstanceDetailsPage`：
  - `new TabControl { ... }` → `Style = (Style)FindResource("ChocoTabControl")`。
  - `infoGrid.Columns = 3` → `2`。
  - 删除 `InfoCard("来源文件夹", instance.FolderName, ...)`。
  - 加载器 `instance.Loader` → `instance.LoaderDisplay`。
  - 在 `overviewStack` 末尾加入 `BuildQuickActionsCard(instance)`。
- `BuildInstanceSettingsPanel`：
  - 删除 `management` 卡片和 `managementButtons` 循环。
  - 不保留空的「高级管理」标题。
- `BuildInstanceRow` / `BuildInstances...`：
  - 在 `copy` 菜单项之后加 `deleteItem`。
  - 应用 `ChocoDangerMenuItem`。
  - 用 §6.6 的事件路由。
- `BuildInstanceLibraryPage`：
  - `CreateSourceButton` 返回/输出 `countLabel`。
  - 星标 handler 调用 `UpdateFavoriteCount()`。
  - 详情页收藏 CheckBox 保存后也调用同一个计数刷新方法。
- `OpenInExplorer`：
  - 继续使用 `explorer.exe`；增加目录不存在时创建白名单子目录的逻辑（按 §3.3）。

### 8.3 快捷操作代码结构

```csharp
private UIElement BuildQuickActionsCard(MinecraftInstance instance)
{
    var card = Card(new StackPanel
    {
        Children =
        {
            Text("快捷操作", 16, FontWeights.SemiBold, "BrushTextPrimary"),
            Text("常用文件夹与路径", 12, FontWeights.Normal, "BrushTextSecondary", new Thickness(0, 4, 0, 14)),
            BuildQuickActionButtons(instance)
        }
    }, new Thickness(20), new Thickness(0, 0, 0, 12));
    return card;
}
```

`BuildQuickActionButtons` 用一个 `WrapPanel`，每个按钮套 `QuickActionButton` 样式；按钮的 `Tag` 存 `InstanceFolderKind`，统一在一个 `Click` handler 中解析路径并打开：

```csharp
button.Tag = InstanceFolderKind.ResourcePacks;
button.Click += (_, _) => OpenInstanceFolder(instance, (InstanceFolderKind)button.Tag);
```

不要在 10 个按钮里复制 10 份路径拼接逻辑。

---

## 9. 验收清单

### 9.1 概览

- [ ] 设置页底部不再有「高级管理」文件夹按钮组。
- [ ] 概览页出现「快捷操作」卡，包含 10 个按钮，顺序固定。
- [ ] 「打开资源包」「打开光影包」「打开配置」「打开日志」「打开投影」均可用。
- [ ] 投影目录是 `schematics`，不是 `schematic`。
- [ ] 子目录不存在时点击创建空目录并打开；根目录不存在时按钮禁用、Tooltip 说明。
- [ ] 版本隔离关闭时打开共享游戏目录，Tooltip 标明「共享目录」。
- [ ] 复制路径成功 Toast，且不打开文件夹。
- [ ] 详情页没有「来源文件夹」统计卡。
- [ ] 概览统计卡只剩 Minecraft 版本和加载器两个。

### 9.2 页签

- [ ] 「概览 / 设置」页签高 44，容器高 56，字号 15/600。
- [ ] 选中页签是 `BrushOrange500` 胶囊，文字奶油色，不是系统蓝/白。
- [ ] 未选中页签是透明底、可可用语，hover 奶油底。
- [ ] 页签栏左对齐，内容区无系统边框、无 3D 阴影。
- [ ] 1024×640 和 150% DPI 下文字不截断、按钮不重叠。

### 9.3 加载器

- [ ] NeoForge 示例显示 `NeoForge 21.1.247`。
- [ ] Forge 示例显示 `Forge 52.0.1`，不带 Minecraft 版本前缀。
- [ ] Fabric / Quilt / LiteLoader 版本解析正确。
- [ ] 无版本号时只显示加载器名，不显示假版本。
- [ ] Hero 副标题不再包含来源文件夹名称。

### 9.4 删除

- [ ] 实例右键菜单底部有浅红色「删除该实例」，视觉上明显区别于普通项。
- [ ] 普通点击弹出二次确认，默认焦点在「取消」。
- [ ] 确认后实例文件夹进入回收站，`library.json` 清理对应记录。
- [ ] `Shift + 左键`不弹确认，直接移入回收站；Toast 提示可在回收站还原。
- [ ] 键盘 Enter / Space 激活始终弹确认，不跳过。
- [ ] 运行中实例的删除项禁用，Tooltip 可读。
- [ ] 实例文件夹不存在时显示「从实例库移除」，只清记录。
- [ ] 删除失败保留实例和记录，显示错误。
- [ ] 删除收藏实例后，左侧收藏夹计数立即减少。

### 9.5 收藏计数

- [ ] 点击星标后左侧「收藏夹」数字立即变化，不需要刷新页面。
- [ ] 取消收藏后立即减少。
- [ ] 收藏失败时数字不变。
- [ ] 删除收藏实例后数字立即减少。
- [ ] 切换页面/重启后数字与状态一致。

### 9.6 视觉与回归

- [ ] 没有系统白底、系统蓝高亮、原生 TabControl 边框。
- [ ] 快捷操作按钮 hover / pressed / disabled 状态符合 §3.2。
- [ ] 删除项 hover / pressed / disabled 状态符合 §6.2。
- [ ] 1024×640、125%、150% DPI 下均无裁切。
- [ ] 现有实例列表、收藏、设置页、右键菜单功能无回归。

---

## 10. 给实现 AI 的直接指令

```text
请按 docs/INSTANCE_DETAILS_SPEC.md 修改实例详情页：

1. 把设置页底部的「高级管理」文件夹按钮组移动到概览页，做成「快捷操作」卡。
   按钮固定为：打开实例文件夹、复制实例路径、打开存档、打开 Mod、打开资源包、打开光影包、打开配置、打开日志、打开投影（schematics）、打开截图。
   按版本隔离解析目录；子目录不存在时创建空目录后打开；根目录不存在时禁用。
2. 概览页删除「来源文件夹」统计卡；只保留 Minecraft 版本（如 1.21.1）和加载器（如 NeoForge 21.1.247）两个卡。
3. TabControl 改为 ChocoTabControl：容器高 56、背景 Cream200、圆角 12；TabItem 高 44、字号 15/600、选中 Orange500 胶囊 + 奶油字；禁止系统白底/蓝色。
4. MinecraftInstance 增加 LoaderVersion / OptiFineVersion / VersionKind / LoaderDisplay；VersionMetadataParser 按 `clientVersion` → `patches` → `--fml.mcVersion` → `inheritsFrom` 解析 MC 版本，从 `--fml.neoForgeVersion` / `--fml.forgeVersion` 和 `neoforge` / `forge` / `fmlloader` / `fancymodloader` / `fabric-loader` / `quilt-loader` / `liteloader` 解析加载器；解析不到只显示名称。详情页标题图标使用 `InstanceIconAssets` 的等轴 PNG。
5. 实例右键菜单底部新增浅红色「删除该实例」；普通点击弹 DeleteInstanceDialog 二次确认，Shift+左键跳过确认直接移入回收站。运行中禁用；文件夹不存在时改为「从实例库移除」。Shift 不等于永久删除。
6. 修复收藏计数：BuildInstanceLibraryPage 的 favoriteCount 不能是只计算一次的局部 int；星标切换成功后立即更新左侧「收藏夹」TextBlock，不重建整页。
7. 删除设置页的空「高级管理」卡；P1 的重命名/导出如未实现不要留空壳。
8. 按 §9 验收，并截图确认概览快捷操作、页签、删除菜单、删除弹窗、收藏计数五个状态。

不要用系统 MessageBox；删除确认使用 Cream/Cocoa/Danger 自定义弹窗。
```

---

*本补充规范结束。*
