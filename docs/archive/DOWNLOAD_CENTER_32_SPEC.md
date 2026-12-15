# Choco Minecraft Launcher · 下载中心 3.2 · PCL2 对齐与安装流程规范

> 3.5 补充：3.2 页面结构保持不变；便携路径和安装页动态加载器图标以 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` 为准。

> 本文件是在 `docs/DOWNLOAD_UI_REFINEMENT_SPEC.md` 3.1 已实现之后的新一轮下载中心修正规范。目标不是重写下载与安装底层，而是把下载中心的页面结构、游戏安装流程、模组搜索与资源列表改成与 PCL2 一致的使用习惯。
>
> 本轮用户确认的重点：
>
> 1. 交接文档最顶部必须有固定打包要求，且该段注释永久不得删除或修改。
> 2. 「游戏」页签的版本行必须更紧凑；「安装到当前实例」不属于安装新实例的游戏页，必须删除。
> 3. 指定九个版本置顶；点击版本进入独立的游戏安装页，在页内选择模组加载器与 OptiFine，加载器的“最新版 / 稳定版”单独置顶并明显区分。
> 4. 删除下载中心顶部的「加载器」页签；加载器安装只从游戏安装页进入。
> 5. 「模组」页签默认 CurseForge + Modrinth 混合搜索；未输入搜索词时自动推荐热门模组；版本筛选改为 Minecraft 版本且默认与当前实例相同；增加来源、类型 / 标签筛选；资源行按参考图显示完整信息。
> 6. 「整合包」页签删除「安装到当前实例」文案，因为整合包创建新实例。
>
> **与旧文档冲突时，本文件优先。** 3.0 的安装事务、下载源、哈希校验、缓存、安全限制继续有效；3.1 的当前实例、标题栏下载任务入口、独立下载任务页和返回状态继续有效。本文件只覆盖下面明确点名的页面与交互。
>
> **3.3 覆盖：** `docs/DOWNLOAD_CENTER_33_SPEC.md` 已对本文件以下规则做出修正：§2.1 的「已安装」徽章全部删除；§2.3 的默认展开策略改为四个分组全部默认折叠、点击展开；§3.3 的默认文件夹改为 CML 自有目录 `%LOCALAPPDATA%\ChocoMinecraftLauncher\game`，实例名改为 `1.20.1 Forge` 这类不包含加载器版本号的格式；§3.4 的 Forge / NeoForge / LiteLoader / OptiFine 禁用边界改为真实安装。其余 3.2 规则继续有效。
>
> **3.5 覆盖（2026-10-25）：** `docs/INSTANCE_DOWNLOAD_35_SPEC.md` 已覆盖本文件的默认文件夹和资源例外：默认文件夹不再是 `%LOCALAPPDATA%\ChocoMinecraftLauncher\game`，而是启动器同级 `<CML>`（显示名「默认目录」，实例在 `<CML>\versions`）；配置、缓存、日志在 `<CML>\CMLConfig`。资产例外从四枚版本分类 PNG 扩展为九枚（新增五枚加载器 PNG）。安装页 Hero 图标必须随已选加载器 / OptiFine 变化。本文件其余下载中心结构、版本行、搜索和资源行规则继续有效。

| 项目 | 内容 |
| --- | --- |
| 文档版本 | 3.2 |
| 日期 | 2026-10-24 |
| 文档性质 | 下载中心 PCL2 对齐施工图，可直接交给实现 AI |
| 适用代码 | `src\ChocoMinecraftLauncher` |
| 目标框架 | WPF / C# / .NET 9 / Windows x64 |
| 上游规范 | `docs/DOWNLOAD_INSTALL_SPEC.md` 3.0、`docs/DOWNLOAD_UI_REFINEMENT_SPEC.md` 3.1、`docs/UI_DESIGN_SPEC.md` |
| PCL2 参考源码 | `<local-ref>\PCL2` |
| 本轮主题 | 游戏版本压缩与置顶、独立安装页、加载器选择、移除加载器页签、模组混合搜索、PCL2 资源行、整合包文案修正 |
| 优先级 | P0：页面结构和可观察交互必须全部完成；P1：未接入真实安装器的加载器只能禁用，禁止伪造安装成功 |

---

## 0. 本轮边界与验收目标

### 0.1 用户反馈与目标状态

| 编号 | 用户反馈 | 当前实现证据 | 3.2 目标 |
| --- | --- | --- | --- |
| 3.2-A | 游戏版本每一行占的地方太大；顶部「安装到当前实例」不要，因为这里是安装新实例 | `LoadGameVersionCatalogAsync()` 使用 `Card(grid, new Thickness(12))` 和两行文本；`BuildDownloadsPage()` 顶部统一插入 `_downloadCurrentInstanceStatus` | 版本行改为 44px 单行；游戏页与整合包页完全不显示当前实例长文案；点击版本进入独立安装页 |
| 3.2-B | 指定 26.3、26.1、1.21.1、1.20.1、1.19.2、1.18.2、1.16.5、1.12.2、1.7.10 置顶 | 当前列表只按类型和发布日期排序，无置顶区 | 新增「置顶版本」区，严格按用户给定顺序；不存在的版本跳过并保持其余顺序 |
| 3.2-C | 点版本进入新页面，可选择模组加载器和 OptiFine；加载器最新版、稳定版单独置顶并区分 | 当前点击直接弹文件夹与名称对话框，然后加入安装队列；加载器只能在「加载器」页签选 | 新增 `GameVersionInstall` 独立页面；加载器卡展开后固定「最新版」「稳定版」两行，带文字徽章 |
| 3.2-D | 下载里的「加载器」下载不要了 | `BuildDownloadsPage()` 仍有 7 个页签，包含「加载器」；`ShowDownloadTabAsync()` 有 `LoadLoaderCatalogAsync()` 分支 | 删除一级「加载器」页签及独立下载流程，页签变为 6 个；功能并入游戏安装页 |
| 3.2-E | 模组页按第二张图改：默认 CF+MR 混合、热门推荐、MC 版本、来源、类型标签 | 当前只搜索 Modrinth；`ModrinthCatalog.SearchAsync()` 在查询为空时直接返回空数组；版本下拉来自已安装实例而不是 Mojang 版本清单；结果行只有标题、作者和“查看版本”按钮 | 实现混合搜索聚合、空查询热门推荐、完整筛选栏和 PCL2 风格 64px 资源行 |
| 3.2-F | 模组详情像第三张图那样显示 | 当前结果只有 3 行文字和按钮，没有图标、中文名、分类胶囊、下载量、更新时间、来源 | 资源行按参考图实现：图标 50、中文 / 英文标题、类型标签、单行简介、加载器 + 版本、下载量、更新时间、来源 |
| 3.2-G | 整合包「安装到当前实例」也不要 | `_downloadCurrentInstanceStatus` 在所有页签顶部统一渲染 | 整合包页删除该文案；安装整合包始终是创建新实例，目标文件夹与实例名在安装确认中设置 |

### 0.2 反馈截图

图 1：游戏版本行过高，顶部「安装到当前实例」不属于安装新实例的场景。

![当前游戏版本列表](../artifacts/ui-smoke/download-game-version-list-before-3.2.png)

图 2：模组页当前只有 Modrinth、版本下拉误用实例名、筛选不足。

![当前模组页](../artifacts/ui-smoke/download-mods-modrinth-only-before-3.2.png)

图 3：PCL2 资源行的目标视觉，仅作为布局与信息层级参考。

![PCL2 模组行参考](../artifacts/ui-smoke/reference-mod-row-pcl.png)

> 图 3 中可以直接读出的尺寸基准：行高约 64px，图标 50×50，标题、标签、简介、元数据四层信息。Choco 必须采用同一信息层级，但颜色全部换成 Choco 的橙色、棕色、奶油色 token，不复制 PCL2 的图片、图标或配色。

### 0.3 本文件负责什么

- 「游戏」页签的版本行密度、置顶版本、分组、搜索和点击行为；
- 独立 `GameVersionInstall` 页面：文件夹、实例名、加载器、OptiFine、版本置顶、校验和开始安装；
- 删除一级「加载器」页签并把加载器能力迁移到游戏安装页；
- 删除游戏与整合包页的「安装到当前实例」长文案，模组类页面改用短目标 chip；
- 「模组」页签的默认推荐、混合来源、MC 版本、加载器、来源、类型标签筛选；
- CurseForge / Modrinth 搜索聚合的数据模型、接口、排序、去重和错误降级；
- PCL2 风格资源行与资源详情页；
- 「整合包」页签的文案与入口修正；
- 代码落点、实施顺序、手工验收和禁止项。

### 0.4 本文件不负责什么

- 不重新设计标题栏下载任务按钮、独立下载任务页、当前实例持久化；这些继续按 3.1 执行；
- 不重写 3.0 的下载源、镜像回退、哈希校验、草稿目录、原子提交和回滚机制；
- 不实现 Microsoft OAuth、Minecraft 启动核心、Mod 更新、整合包更新保护；
- 除 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 指定的九枚 PCL2 等轴 PNG 外，不复制 PCL2 的源代码、图片、图标、翻译数据库或 API Key；
- 不把未接入的加载器伪装成安装成功。Forge / NeoForge / LiteLoader / OptiFine 的真实安装能力按 3.0 §10 接入，未接入时只能禁用并说明。

### 0.5 规范优先级

1. 本文件 3.2 对下载中心页面结构、游戏安装页、模组搜索和资源行的规定；
2. `DOWNLOAD_UI_REFINEMENT_SPEC.md` 3.1 对当前实例、标题栏下载任务按钮、下载任务页和返回状态的规定；
3. `DOWNLOAD_INSTALL_SPEC.md` 3.0 对下载源、安装事务、哈希、安全、缓存和加载器安装计划的规定；
4. `UI_DESIGN_SPEC.md` 对 Design Tokens、通用控件和窗口规范的规定；
5. `INSTANCE_UI_SPEC.md` / `INSTANCE_DETAILS_SPEC.md` 对实例页和详情页的规定。

### 0.6 与 PCL2 源码的对应关系

本文件不是“凭印象仿 PCL2”，以下行为有明确源码依据：

| PCL2 位置 | 可复用结论 | Choco 3.2 对应 |
| --- | --- | --- |
| `Pages/PageDownload/PageDownloadLeft.xaml.vb` | 一级页只有安装游戏、模组、整合包、资源包、光影包、数据包，没有“加载器”页 | §1 删除「加载器」页签 |
| `Pages/PageDownload/ModDownloadLib.vb` 的 `McDownloadListItem` | 版本项高度 42，单行信息，点击进入组件选择 | §2 版本行压缩 + 点击进入新页 |
| `PageDownloadInstall.xaml.vb` 的 `ShowMinecraftVersionList` | 版本按正式 / 预览 / 远古 / 愚人节分组；最新版本单独卡片 | §2 分组与置顶 |
| `ModDownloadLib.vb` 的 `ForgeDownloadListItemPreload` | 推荐版与最新版单独置顶；同版本时合并 | §3 最新版 / 稳定版置顶 |
| `Pages/PageDownload/Resource/PageResource.xaml` | 两行筛选：名称 / 来源；版本 / 加载器 / 类型 | §4 筛选栏 |
| `Modules/Resource/ResourceSearcher.vb` | CF `sortField=2`、MR facets、双源并行、40/页、结果去重 | §4 混合搜索与聚合 |
| `Pages/PageDownload/Resource/PageDownloadMod.xaml` | CF categoryId 与 MR category slug 的成对映射 | §4 类型 / 标签表 |
| `Modules/Resource/ResourceProject.vb` 的 `ToResourceItem` | 资源行高 64；标题、标签、简介、版本、下载量、时间、来源 | §4 资源行 |

---

## 1. 下载中心信息架构

### 1.1 一级页签改为 6 个

`BuildDownloadsPage()` 中的页签顺序固定为：

```text
游戏 | 模组 | 整合包 | 资源包 | 光影包 | 数据包
```

实现要求：

- `UniformGrid.Columns` 从 `7` 改为 `6`；
- 页签文案使用「光影包」而不是「光影」，与 3.0 和现有页面保持一致；
- 页签等高、等宽，最小宽度 88，间距 5，不允许因为少一个页签而拉成超宽按钮；
- 默认页签仍为「游戏」；
- `_downloadActiveTab` 若读到旧值 `"加载器"`，归一化为 `"游戏"`，不能显示空白页。

### 1.2 删除一级「加载器」页签

必须删除或失去入口的内容：

- `BuildDownloadsPage()` 页签数组中的 `"加载器"`；
- `ShowDownloadTabAsync()` 的 `case "加载器"`；
- `LoadLoaderCatalogAsync()`；
- 下载页的 `RenderLoaderVersionsAsync()` / `EnqueueLoaderInstallAsync()` 旧入口；
- 任何写有「下载加载器」「单独下载 OptiFine」「加载器下载」的按钮和标题。

加载器能力不是删除，而是迁移：

```text
下载中心 → 游戏 → 点击某个 Minecraft 版本 → 安装游戏页 → 选择加载器 / OptiFine
```

不得保留第二个加载器入口。实例详情页里对已安装加载器的展示不受影响。

### 1.3 删除「安装到当前实例」长状态行

当前 `BuildDownloadsPage()` 在所有页签上方插入 `_downloadCurrentInstanceStatus`，`UpdateDownloadCurrentInstanceStatus()` 统一绘制：

```text
安装到当前实例：<实例名> · Minecraft <版本> · <加载器>
```

3.2 规则：

- 游戏页：完全删除，不显示任何当前实例目标；
- 整合包页：完全删除，整合包创建新实例；
- 模组 / 资源包 / 光影包 / 数据包：不再显示整行长文案，只在筛选栏右侧显示一个短 chip：

```text
目标：<实例名>  [更换]
```

短 chip 规则：

- 高度 28，`BrushCream200` 背景，`BrushCocoa600` 文字，圆角 14；
- 实例名超过 18 个字符时中间省略，Tooltip 显示完整名称；
- 没有当前实例时显示 `未选择当前实例`，点击跳转实例页；
- 不得显示 `安装到当前实例：` 这段固定前缀。

### 1.4 代码层的删除范围

| 旧成员 | 处理 |
| --- | --- |
| `_downloadCurrentInstanceStatus` | 删除字段 |
| `UpdateDownloadCurrentInstanceStatus()` | 删除；改为 `UpdateCommunityTargetChip()`，仅社区类页签使用 |
| `RefreshDownloadContextAsync()` 内对上述方法的调用 | 删除 |
| `ShowDownloadTabAsync()` 开头的目标状态更新 | 删除 |
| `LoadLoaderCatalogAsync()` | 删除 |
| 下载页 `RenderLoaderVersionsAsync()` / `EnqueueLoaderInstallAsync()` | 删除或迁移到 `GameVersionInstall` 页 |
| `_downloadMinecraftFilter` 由实例列表构建 | 改为 Mojang 版本清单构建，见 §4.3 |
| `OrderedDownloadInstances()` | 如无其他引用则删除；不得用它生成版本筛选 |

---

## 2. 「游戏」页签：版本列表

### 2.1 版本行压缩规范

> **3.3 覆盖：** 删除本节的「已安装」徽章与所有安装状态文案；版本行只显示分类图标、版本号、发布日期和「安装 ›」。详见 `docs/DOWNLOAD_CENTER_33_SPEC.md` §2.1、§2.4。

目标：让 1280×800 窗口的首屏能看到 10 个以上版本，而不是现在的 6～7 个。

| 属性 | 规定 |
| --- | --- |
| 行高 | 44px（内容区 40px + 上下外边距各 2px） |
| 行背景 | `BrushCream50`；hover `BrushOrange100`；按下 `BrushOrange200` |
| 边框 | 1px `BrushCream200`；hover 1px `BrushOrange300` |
| 圆角 | 8px |
| 左侧图标 | 24×24，原版草方块 / 预览命令方块 / 远古圆石 / 愚人节金块 |
| 版本号 | 14px / 600 / `BrushTextPrimary`，单独一行 |
| 元信息 | 11px / 400 / `BrushTextSecondary`；与版本号同一行，使用 `·` 分隔，不换行 |
| 右侧 | 一个 28px 的 `›` 或「安装」文字按钮；不使用 44px 大按钮 |
| 行内边距 | 左右 12px；图标与文本间距 8px |
| 行间距 | 4px |

单行结构：

```text
[图标] 1.21.1   [正式版] · 2024-08-08 · 已安装              [安装 ›]
```

规则：

- 所有信息必须在一行内，禁止恢复两行 `StackPanel`；
- 已安装版本显示 `已安装` 徽章，但仍可点击进入安装页创建同名实例；
- 安装按钮不是唯一点击目标，整行都可点击；
- 鼠标悬停整个行时显示 `Cursor = Hand`，按钮自身不再单独抢焦点；
- 不允许使用 `Card()` 默认的 12px 内边距 + 两行文本结构；
- 不允许在行内显示「安装到当前实例」；
- 版本号过长时只截断版本号，不截断右侧操作。

### 2.2 置顶版本

在「游戏」页签的搜索结果上方固定一个「置顶版本」区，顺序严格为：

```text
26.3
26.1
1.21.1
1.20.1
1.19.2
1.18.2
1.16.5
1.12.2
1.7.10
```

实现规则：

- 只显示 Mojang 清单中真实存在的版本；缺失的 ID 直接跳过，不生成假数据；
- 顺序按上表从左到右、从上到下；不得按发布时间重排；
- 置顶区为 3 列 `UniformGrid`，每个快捷项 44px 高，显示版本号和「正式版」/日期小字；
- 置顶项点击行为与普通版本行完全一致：进入 `GameVersionInstall` 页面；
- 置顶项不重复出现在下方「全部版本」分组中，避免同一版本出现两次；
- 搜索框有内容时，置顶区隐藏，搜索结果按匹配结果平铺显示；
- 置顶区标题使用 `置顶版本`，右侧显示 `常用安装版本`，不写“推荐”以免与加载器稳定版混淆；
- 置顶版本必须来自 `VersionCatalog.GetVersionsAsync()` 的真实清单，不允许硬编码发布日期。

伪代码：

```csharp
private static readonly string[] PinnedGameVersions =
[
    "26.3", "26.1", "1.21.1", "1.20.1", "1.19.2",
    "1.18.2", "1.16.5", "1.12.2", "1.7.10"
];

var pinned = PinnedGameVersions
    .Select(id => versions.FirstOrDefault(version =>
        string.Equals(version.Id, id, StringComparison.OrdinalIgnoreCase)))
    .Where(version => version is not null)
    .Cast<MinecraftVersionEntry>()
    .ToArray();
```

### 2.3 其余版本的分组与排序

> **3.3 覆盖：** 四个分组统一为 44px 可点击组头，默认全部折叠，点击向下展开；置顶区保留。详见 `docs/DOWNLOAD_CENTER_33_SPEC.md` §2.2。

搜索框为空时，置顶区下方按 PCL2 的四类分组：

```text
正式版
预览版
远古版
愚人节版
```

- 分组标题 13px / 600，右侧显示数量；
- 正式版、预览版默认展开；远古版、愚人节版默认折叠；
- 每组内部按 `ReleaseTime` 降序；
- 置顶版本从「正式版」中移除；
- 愚人节版本识别至少覆盖 3.0 §4.2 的已知 ID，并用 4 月 1 日发布时间兜底；
- 搜索框有内容时不再分组，所有匹配项平铺，仍按 44px 行高。

### 2.4 搜索框

- 位于置顶区上方，高度 36，占满可用宽度；
- Placeholder：`搜索版本号，例如 1.21 或 26.3`；
- 只做本地过滤，不发网络请求；
- 匹配规则：版本 ID 包含搜索串，忽略大小写；输入 `1.21` 能匹配 `1.21.1`、`1.21.11`；
- 无结果时显示空状态 `没有匹配的版本` + `清除搜索`；
- 清除搜索后恢复置顶区和分组。

### 2.5 点击版本后的行为

点击任意版本行或置顶项后：

1. 记录来源页 `Downloads`、来源页签 `"游戏"`、当前滚动位置；
2. 记录选中的 `MinecraftVersionEntry`；
3. 导航到 `LauncherPage.GameVersionInstall`；
4. 全局页头标题变为「安装游戏」，副标题「选择加载器与 OptiFine，创建独立实例。」；
5. 左侧导航仍高亮「下载」；
6. 不弹文件夹选择框，不弹实例名称框；这些全部在新页面内完成。

禁止：

- 点击版本后直接调用 `SelectGameFolderForInstall()`；
- 点击版本后直接 `ShowNamePrompt()`；
- 点击版本后立即入队；
- 点击版本后打开模态窗口挡住版本列表。

### 2.6 3.2-A / 3.2-B 验收

- [ ] 1280×800 下游戏页首屏至少显示 10 个版本行；
- [ ] 每个普通版本行高度不超过 44px，只有一行文本；
- [ ] 顶部没有「安装到当前实例」；
- [ ] 置顶区出现且顺序完全等于用户给定顺序；
- [ ] 不存在的置顶版本不显示假行；
- [ ] 置顶版本不在下方重复出现；
- [ ] 点击任意版本行进入独立安装页，而不是弹窗或直接入队；
- [ ] 返回下载中心后仍停留在「游戏」页签，滚动位置恢复；
- [ ] 搜索 `1.21` 时置顶区隐藏，搜索结果行高仍为 44px。

---

## 3. `GameVersionInstall` 独立安装页

### 3.1 路由与页面状态

新增页面枚举：

```csharp
private enum LauncherPage
{
    Home,
    Instances,
    InstanceDetails,
    Downloads,
    DownloadTasks,
    GameVersionInstall,
    CommunityProjectDetails,
    Accounts,
    Settings,
    Ai
}
```

新增字段：

```csharp
private MinecraftVersionEntry? _gameVersionInstallSelection;
private string? _gameVersionInstallInstanceName;
private bool _gameVersionInstallNameEdited;
private string? _gameVersionInstallLoader;
private string? _gameVersionInstallLoaderVersion;
private string? _gameVersionInstallOptiFineVersion;
private DownloadSubpageReturnState? _downloadSubpageReturnState;
```

返回状态至少保存：

```csharp
private sealed record DownloadSubpageReturnState(
    LauncherPage SourcePage,
    string DownloadTab,
    double ScrollOffset,
    string? GameVersionId,
    string? CommunityProjectKey);
```

要求：

- 从游戏页进入时 `SourcePage = Downloads`、`DownloadTab = "游戏"`；
- 返回时调用 `NavigateAsync(Downloads)`，恢复 `_downloadActiveTab = "游戏"` 和滚动位置；
- 按 Esc 与点击「← 返回下载中心」等价；
- 如果用户在安装页打开了下载任务页，下载任务页的 3.1 返回快照必须能回到安装页本身，而不是回下载中心。为此 `PageReturnState` 增加 `GameVersionId` 和 `CommunityProjectKey` 两个可空字段；
- 安装页不能因为窗口重绘而丢失已选加载器；页面重建时必须从上述字段恢复。

### 3.2 页面布局

```text
┌─ 内容区（ScrollViewer）──────────────────────────────────────────────┐
│ [← 返回下载中心]                                                       │
│                                                                       │
│ [草方块 48] 1.21.1    [正式版]  发布于 2024-08-08                      │
│              原版基础版本，将创建一个新的独立实例。                     │
│                                                                       │
│ ┌─ 安装目标 ───────────────────────────────────────────────────────┐  │
│ │ 游戏文件夹  [默认目录 · D:\CML                              ▾]       │  │
│ │ 实例名称    [1.21.1                                      ] [恢复] │  │
│ │             versions\1.21.1                                       │  │
│ └──────────────────────────────────────────────────────────────────┘  │
│                                                                       │
│ ┌─ 模组加载器（最多选择一个）───────────────────────────────────────┐  │
│ │ (●) 原版           不安装加载器，仅创建原版实例                    │  │
│ │ ( ) Forge          ▸ 选择版本   [推荐 52.0.1]                     │  │
│ │ ( ) NeoForge       ▸ 选择版本   [最新 21.1.247]                   │  │
│ │ ( ) Fabric         ▸ 选择版本   [稳定 0.16.10]                    │  │
│ │ ( ) Quilt          ▸ 选择版本                                     │  │
│ │ ( ) LiteLoader     ▸ 选择版本                                     │  │
│ └──────────────────────────────────────────────────────────────────┘  │
│                                                                       │
│ ┌─ OptiFine（可选）─────────────────────────────────────────────────┐  │
│ │ [ ] 安装 OptiFine   兼容性：可以添加 / 与当前加载器不兼容         │  │
│ │     稳定版 [HD U J1 ▾]   最新版 [HD U J2 pre1 ▾]                  │  │
│ └──────────────────────────────────────────────────────────────────┘  │
│                                                                       │
│ ┌─ 安装摘要 ───────────────────────────────────────────────────────┐  │
│ │ 1.21.1 · Fabric 0.16.10 · 无 OptiFine                              │  │
│ │ 目标：<game-dir>\.minecraft\versions\1.21.1-Fabric 0.16.10              │  │
│ │ 预计下载 286 MB · 需要磁盘 412 MB                                  │  │
│ │                                      [取消] [开始安装]             │  │
│ └──────────────────────────────────────────────────────────────────┘  │
└───────────────────────────────────────────────────────────────────────┘
```

页面宽度 760～860，居中；窄窗口下压缩到可用宽度，不允许横向滚动。标题和副标题由全局页头显示，内容区不再重复 H1「安装游戏」。

### 3.3 安装目标

> **3.3 / 3.5 覆盖：** 3.3 曾把默认游戏文件夹改为 `%LOCALAPPDATA%\ChocoMinecraftLauncher\game`（显示名「Choco 游戏目录」）；3.5 已进一步覆盖为启动器同级 `<CML>`，显示名「默认目录」，实例创建在 `<CML>\versions`，配置 / 缓存 / 日志在 `<CML>\CMLConfig`。默认实例名仍为 `1.20.1 Forge` 这类「MC 版本 + 加载器」格式，不包含加载器版本号。详见 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §1、§2。

#### 游戏文件夹

- 使用 `ComboBox`，`DisplayMemberPath = nameof(GameFolder.DisplayName)`，副标题显示路径；不得显示 `GameFolder` 类型名；
- 默认值顺序：
  1. 当前实例所在的可用游戏文件夹；
  2. 第一个可用游戏文件夹；
  3. 无可用文件夹时禁用开始安装，显示「先去实例页添加游戏文件夹」。
- 选择文件夹后，实例名下方的实际路径实时更新；
- 改变文件夹时重新做重名检查，不清空用户已输入的实例名。

#### 实例名称

- 默认按 3.0 §4.7 的 PCL2 命名规则生成；
- 用户编辑后 `_gameVersionInstallNameEdited = true`，组件变化不再覆盖用户输入；
- 点击「恢复默认」恢复自动命名并清除编辑标记；
- 最大 70 字符，实时校验非法字符、保留名、结尾空格 / 点、目标文件夹内重名；
- 默认名称示例：

| 选择 | 默认名称 |
| --- | --- |
| 原版 1.21.1 | `1.21.1` |
| Fabric 0.16.10 | `1.21.1-Fabric 0.16.10` |
| Forge 52.0.1 | `1.21.1-Forge_52.0.1` |
| NeoForge 21.1.247 | `1.21.1-NeoForge_21.1.247` |
| Forge 52.0.1 + OptiFine HD U J1 | `1.21.1-Forge_52.0.1-OptiFine_HD_U_J1` |

#### 禁止文案

以下文案不得出现在此页：

- `安装到当前实例`
- `当前选定实例`
- `将安装到 <当前实例名>`
- `覆盖当前实例`

本页永远创建新实例，所以只显示「目标游戏文件夹」和「实例名称」。

### 3.4 模组加载器选择

> **3.3 覆盖：** Forge / NeoForge / LiteLoader / OptiFine 不再显示「安装器尚未接入」；全部按 HMCL 风格真实安装。详见 `docs/DOWNLOAD_CENTER_33_SPEC.md` §4。

#### 布局

- 使用可展开的单选卡片，不是下拉框；
- 折叠状态 44px 高，左侧 `RadioButton` 或选中圆点，中间名称 + 版本摘要，右侧 `›`；
- 展开后显示版本列表，列表最大高度 280，内部滚动；
- 同一时间只允许一个主加载器；选中另一个时自动收起上一个；
- 「原版」是一张独立卡片，默认选中；
- 已安装的加载器名称旁可显示小徽章 `兼容 1.21.1`，不显示“已安装到某实例”（因为这里是新建实例）。

可选的加载器：

```text
原版
Forge
NeoForge
Fabric
Quilt
LiteLoader
```

OptiFine 不列在加载器里，它是可选补丁，见 §3.6。

#### 版本加载

- 选中卡片展开时才请求该加载器的真实版本列表，避免页面打开时并发 5 个请求；
- 同一 `(loader, minecraftVersion)` 的结果缓存在页面生命周期内；
- 切换 MC 版本不需要重新进入页面，因为版本由入口固定；若后续支持返回改版本，必须清空缓存；
- 无兼容版本：卡片显示 `这个 Minecraft 版本没有可用版本`，不可选择；
- 加载失败：显示 `版本读取失败` + `重试`，不清空已选原版；
- 未接入真实安装器的加载器：可以展开浏览真实版本，但选中后安装按钮禁用，摘要处显示 `安装器尚未接入`；不得伪造安装成功。

### 3.5 最新版与稳定版的置顶和区分

这是本轮 PCL2 对齐的 P1 重点。

#### 定义

```text
Latest = 该加载器对当前 MC 版本提供的最高版本（包含 beta / pre / 非稳定构建）
Stable = 该加载器对当前 MC 版本提供的最新稳定版
```

- Forge：`Stable` 使用 Forge promotion / recommended 版本；`Latest` 使用版本列表第一条；
- NeoForge：使用官方版本列表中的最新版本；如果只有稳定版，`Latest` 与 `Stable` 相同；
- Fabric / Quilt：使用 Fabric Meta / Quilt Meta 的 `stable` 布尔值；
- LiteLoader：按官方列表最新版；无稳定标记时仅显示「最新版」；
- OptiFine：`Stable` 为 release，`Latest` 为最新 preview 或 release。

#### 列表结构

展开任意加载器后，版本列表顶部固定两行（若同版本则合并为一行）：

```text
┌─ 置顶版本 ─────────────────────────────────────────┐
│ [↑] 最新版  0.17.2      [最新]  2026-10-20   [选择] │
│ [✓] 稳定版  0.16.10     [稳定]  2026-08-12   [选择] │
└────────────────────────────────────────────────────┘
全部版本 (34)
```

- 「最新版」「稳定版」是分组标题，不是版本号本身；
- 每行 42px，左侧 18px 状态图标，版本号 14/600，右侧徽章和日期；
- 如果 `Latest == Stable`，只显示一行，同时带 `最新` 和 `稳定` 两个徽章；
- 如果版本列表没有稳定版，只显示最新版，并在下方显示 `暂无稳定版`；
- 用户选择后，卡片折叠摘要显示 `Fabric 0.16.10 · 稳定版`；
- 已选中的置顶行与下方「全部版本」中同一版本只能有一个选中态，不能出现两个 radio 同时点亮。

#### 视觉区分

| 徽章 | 背景 | 文字 | 图标 |
| --- | --- | --- | --- |
| 最新 | `BrushOrange100` | `BrushOrange700` | `↑` |
| 稳定 | `BrushCream200` | `BrushSuccess` | `✓` |
| 测试 | `BrushCream100` | `BrushTextTertiary` | 无 |

- 不允许只用颜色区分，必须同时有文字「最新」「稳定」；
- 最新版用橙色，稳定版用奶油底 + 绿色文字，两者视觉层级明确；
- 徽章高度 18，圆角 9，水平内边距 6，11px 字。

#### `LoaderVersionEntry` 扩展

```csharp
public sealed record LoaderVersionEntry(
    string Loader,
    string Version,
    bool Stable,
    string MinecraftVersion,
    DateTimeOffset? ReleaseTime = null,
    bool Recommended = false);
```

- `Stable` 与 `Recommended` 任一为真都可视为稳定候选；
- 排序：先按 `ReleaseTime` 降序，缺失日期的按版本自然降序；
- 不得用字符串排序把 `1.10` 排到 `1.9` 前面；使用现有自然版本比较器或新建 `NaturalVersionComparer`。

### 3.6 OptiFine 可选补丁

- 位置在加载器列表之后，使用一个独立卡片；
- 卡片标题「OptiFine（可选）」，副标题「性能优化补丁，不是模组加载器」；
- 默认不勾选；
- 勾选后显示版本选择：
  - 第一行「稳定版」下拉；
  - 第二行「最新版」下拉（如果有 preview）；
  - 默认选中稳定版；
- 版本列表同样使用 42px 行高；
- OptiFine 版本必须与所选 MC 版本匹配；
- 与 Forge 组合时，检查 Forge 版本要求；
- 与 Fabric 组合时，1.20.4 及以下显示「需要 OptiFabric」提示，1.20.5+ 禁用并说明不兼容；
- 与 NeoForge / Quilt / LiteLoader 组合时，本轮默认禁用并显示原因；
- 未选择加载器（原版）时允许 OptiFine；
- 如果 OptiFine 版本加载失败，保留加载器选择，只禁用 OptiFine 并显示重试。

### 3.7 兼容性检查

开始安装前必须检查：

1. 游戏文件夹存在、可写；
2. 实例名合法且不重名；
3. 所选加载器版本支持当前 MC 版本；
4. 所选 OptiFine 版本与 MC 版本匹配；
5. OptiFine 与加载器组合兼容；
6. 所需安装器真实可用（未接入则禁用）；
7. 客户端、库、资源文件可解析；
8. 磁盘空间足够；
9. 同一目录没有同名安装锁。

失败时：

- 错误定位到具体控件，不用笼统“安装失败”；
- 文件夹错误显示在文件夹下拉下方；
- 实例名错误显示在名称输入框下方；
- 加载器错误显示在对应卡片内；
- OptiFine 错误显示在 OptiFine 卡片内；
- 「开始安装」禁用，并提供可操作的修复建议。

### 3.8 安装摘要与开始安装

摘要卡 3 行：

```text
<Minecraft 版本> · <加载器名 版本 / 原版> · <OptiFine 版本 / 不安装>
目标：<game folder>\versions\<instance name>
预计下载 <size> · 需要磁盘 <size>
```

- 右侧按钮：`取消`（返回下载中心）+ `开始安装`（Primary）；
- 点击开始安装后：
  - 冻结当前选择；
  - 创建安装任务，进入下载任务页或显示轻量进度；
  - 安装期间按钮变为 `正在安装…`，禁止重复点击；
  - 完成后显示 `安装完成`，提供 `查看实例` / `返回下载中心`；
  - 失败时保留选择并显示重试。
- 安装任务必须复用 3.0 的 `GameInstallService` / `LoaderInstallService` / 安装草稿与原子提交；
- 不得在 UI 线程直接下载或解压。

### 3.9 加载与空状态

| 状态 | 文案 | 操作 |
| --- | --- | --- |
| 正在读取版本清单 | `正在读取真实版本清单…` | 骨架行 |
| 加载器版本加载中 | `正在读取 Fabric 版本…` | 行内进度 |
| 无兼容版本 | `这个版本没有可用的 Forge` | 换加载器 / 仅原版 |
| 无游戏文件夹 | `还没有可用的游戏文件夹` | `去实例页添加` |
| 实例名重复 | `该名称已被占用` | 改名 / 恢复默认 |
| 安装器未接入 | `Forge 安装器尚未接入` | 禁用开始安装 |

### 3.10 3.2-C 验收

- [ ] 点击版本进入独立页面，不弹文件夹 / 名称对话框；
- [ ] 页面可选择原版 / Forge / NeoForge / Fabric / Quilt / LiteLoader；
- [ ] 展开任一有版本列表的加载器，顶部固定「最新版」「稳定版」；
- [ ] 同一版本时合并为一行，同时显示「最新」「稳定」徽章；
- [ ] 两个徽章除颜色外有文字和图标区分；
- [ ] OptiFine 独立可选，兼容性提示正确；
- [ ] 默认实例名符合 3.0 §4.7；
- [ ] 返回下载中心恢复「游戏」页签和滚动位置；
- [ ] 从安装页打开下载任务页再返回，仍回到同一安装页且选择不丢；
- [ ] 不出现「安装到当前实例」。

---

## 4. 「模组」页签：PCL2 对齐的混合搜索

### 4.1 默认状态

进入「模组」页签时，不要求用户先输入搜索词。页面必须自动执行一次“热门推荐”查询：

| 条件 | 默认值 |
| --- | --- |
| 搜索词 | 空 |
| 来源 | 全部来源（CurseForge + Modrinth） |
| Minecraft 版本 | 当前实例的 `MinecraftVersion`；没有当前实例时为「全部版本」 |
| 加载器 | 当前实例的加载器（Forge / NeoForge / Fabric / Quilt / LiteLoader）；原版实例或未知时为「全部加载器」 |
| 类型 | 全部类型 |
| 排序 | 热门（下载量 / popularity） |
| 分页 | 20 条 / 页，首屏 20 条 |
| 结果标题 | `热门模组` 或 `为你推荐` |

行为：

- 空查询时 `ModrinthCatalog.SearchAsync()` 不得直接 `return []`；必须允许空 query；
- 空查询的 CurseForge 请求使用 `sortField=2&sortOrder=desc`（Popularity）；
- 空查询的 Modrinth 请求使用 `index=downloads`（按下载量）；
- 结果加载完成后显示 `CurseForge + Modrinth · N 个结果` 或各源数量；
- 如果当前实例没有有效 MC 版本，不阻塞推荐，回退到「全部版本」；
- 如果 CF 官方 Key 与 CurseForge 镜像都不可用，只显示 Modrinth 推荐，并显示一行提示 `CurseForge 暂时不可用，当前仅显示 Modrinth`；不得显示“混合搜索成功”。

### 4.2 筛选栏布局

使用两行筛选卡，不使用一条拥挤的行：

```text
┌─ 筛选 ───────────────────────────────────────────────────────────────┐
│ [搜索模组、作者或英文名…                            ] [来源: 全部 ▾] [搜索] │
│ [Minecraft 版本: 1.21.1 ▾] [加载器: Fabric ▾] [类型: 全部 ▾] [重置]     │
│ 目标：FTB StoneBlock 4                                   [更换]        │
└──────────────────────────────────────────────────────────────────────┘
```

尺寸：

- 搜索框高度 38，占剩余宽度；最小 240；
- 来源下拉 150；搜索按钮 104；
- 第二行版本 200、加载器 160、类型 180、重置 88；
- 右侧目标 chip 高 28，不换行；
- 窗口宽度 < 1100 时，第二行允许换行，但不得把筛选控件压成 60px 以下；
- 所有下拉使用 `ChocoComboBox`，所有输入使用 `LauncherTextBox`；
- 搜索按钮文案固定为 `搜索`，不能写 `搜索 Modrinth`。

### 4.3 Minecraft 版本筛选

这是 3.2 的重点修正：版本下拉必须是 **Minecraft 版本**，不是实例列表。

数据来源：

- `VersionCatalog.GetVersionsAsync()` 返回的 Mojang 版本清单；
- 只显示 release 版本作为常用项，预览版可通过搜索输入访问；
- 第一项为 `全部版本`；
- 第二项开始依次插入：
  1. 当前实例 MC 版本（带 `当前实例` 标记；即使不在 release 列表也插入）；
  2. 常用版本：`26.3`、`26.1`、`1.21.11`、`1.21.8`、`1.21.4`、`1.21.1`、`1.20.1`、`1.19.2`、`1.18.2`、`1.16.5`、`1.12.2`、`1.7.10`；
  3. 其余 release 版本按自然版本降序；
- 默认选择当前实例版本；没有当前实例时选择 `全部版本`；
- 切换版本只改变搜索条件，不改变当前实例；
- 如果用户选择的版本与当前实例版本不同：
  - 结果照常显示；
  - `下载并安装` 按钮禁用，Tooltip `所选版本与当前实例不一致，请仅下载或切换当前实例`；
  - `仅下载` 仍可用。

代码要求：

```csharp
private string? SelectedCommunityGameVersion()
{
    if (_communityVersionFilter?.SelectedItem is not CommunityVersionOption option) return null;
    return option.IsAll ? null : option.VersionId;
}

private void ResetCommunityFiltersToCurrentInstance()
{
    var current = _services.InstanceCatalog.ResolveCurrentInstance(_downloadInstances);
    _communityVersionFilter.SelectedItem = current?.MinecraftVersion is { } version
        ? FindOrAddVersionOption(version, "当前实例")
        : AllVersionsOption;
    _communityLoaderFilter.SelectedItem = NormalizeLoaderOption(current?.Loader);
    _communitySourceFilter.SelectedItem = AllSourcesOption;
    _communityCategoryFilter.SelectedItem = AllCategoriesOption;
    _communitySearch.Text = string.Empty;
}
```

禁止：

- 用 `_downloadInstances.Select(instance => instance.MinecraftVersion)` 生成下拉；
- 显示实例显示名、FTB 整合包名或 `MinecraftInstance` 的 `ToString()`；
- 版本选项重复（`1.21.1` 出现两次）；
- 把 `全部版本` 当成字符串 `"全部版本"` 参与 API 查询。

### 4.4 来源筛选

选项固定为：

```text
全部来源
CurseForge
Modrinth
```

- 默认「全部来源」；
- `CommunitySource` 使用 flags：

```csharp
[Flags]
public enum CommunitySource
{
    None = 0,
    CurseForge = 1,
    Modrinth = 2,
    All = CurseForge | Modrinth
}
```

- 来源仅影响本次搜索的项目来源，不改变设置中的下载源策略；
- 单源筛选时，另一个来源不请求；
- CF 的可用性由「官方 Key 或 CurseForge 镜像」决定，不以 Key 缺失为禁用条件：
  - 有 Key：官方 API 优先，失败后按来源策略回退镜像；
  - 无 Key：直接使用 `https://mod.mcimirror.top/curseforge/` 的兼容 API；
  - 只有两条通道都失败时，`CurseForge` 选项禁用，Tooltip 说明 `CurseForge 暂时不可用`；
  - `全部来源` 在 CF 不可用时自动降级为 Modrinth，并显示黄色提示；
  - 不得让整个搜索失败。
- 资源行必须显示来源徽章；混合去重后的项目显示两个小徽章 `CF` `MR`。

### 4.5 类型 / 标签筛选

「类型」下拉不是资源种类（模组 / 整合包），而是社区标签分类。默认 `全部类型`。

Mod 的 CF categoryId 与 MR category slug 使用 PCL2 的成对映射：

| 显示 | CurseForge categoryId | Modrinth tag |
| --- | --- | --- |
| 全部类型 | 空 | 空 |
| 世界元素 | 406 | `worldgen` |
| 生物群系 | 407 | 空 |
| 维度 | 410 | 空 |
| 矿物与资源 | 408 | 空 |
| 天然结构 | 409 | 空 |
| 科技 | 412 | `technology` |
| 管道与物流 | 415 | 空 |
| 自动化 | 4843 | 空 |
| 能源 | 417 | 空 |
| 红石 | 4558 | 空 |
| 食物与烹饪 | 436 | `food` |
| 农业 | 416 | 空 |
| 游戏机制 | 空 | `game-mechanics` |
| 运输 | 414 | `transportation` |
| 仓储 | 420 | `storage` |
| 魔法 | 419 | `magic` |
| 冒险 | 422 | `adventure` |
| 装饰 | 424 | `decoration` |
| 生物 | 411 | `mobs` |
| 实用 | 5191 | `utility` |
| 装备与工具 | 434 | `equipment` |
| 创造模式 | 9026 | 空 |
| 性能优化 | 6814 | `optimization` |
| 信息显示 | 423 | 空 |
| 服务器 | 435 | `social` |
| 支持库 | 421 | `library` |

规则：

- 选项内部保存 `CategoryId` 与 `ModrinthTag`，不能把显示名当 API 参数；
- CF 请求只在 categoryId 非空时附加 `categoryId=`；
- MR 请求只在 tag 非空时附加 `categories:'<tag>'` facet；
- 一个类型映射到两个来源时，两边都筛选；只有一边有映射时，另一边返回空列表但不导致整个请求失败；
- 类型筛选与来源筛选、版本、加载器可叠加；
- 类型下拉支持输入过滤选项（可编辑 `ChocoComboBox`），输入只过滤显示项，不直接作为 API 参数；只有选中某个映射项后才发送 categoryId / ModrinthTag；
- 类型筛选变化后，若已有搜索词则立即重新搜索；无搜索词则重新获取热门推荐；
- 下拉项按上表顺序固定，不按字母排序；
- 当前实现中的 `_downloadLoaderFilter` 只用于模组页，资源包 / 光影包 / 数据包页隐藏加载器筛选。

### 4.6 加载器筛选

- 仅「模组」页签显示；
- 选项：`全部加载器`、`Forge`、`NeoForge`、`Fabric`、`Quilt`、`LiteLoader`；
- 默认值来自当前实例加载器；原版实例默认 `全部加载器`；
- 映射：
  - CurseForge `modLoaderType`：Forge 1、LiteLoader 3、Fabric 4、Quilt 5、NeoForge 6；
  - Modrinth facet：`categories:forge`、`categories:neoforge`、`categories:fabric`、`categories:quilt`、`categories:liteloader`；
- 切换版本时，如果当前加载器没有该版本支持，保留筛选但结果为空，显示 `该版本没有这个加载器的模组`；
- 选择加载器后，结果行中的加载器/版本信息仍需显示，不能隐藏。

### 4.7 搜索请求模型

新增统一请求与结果记录：

```csharp
public enum CommunitySort
{
    Relevance,
    Downloads,
    Updated,
    Name
}

public sealed record CommunitySearchRequest(
    CommunityResourceType Type,
    string? Query,
    string? MinecraftVersion,
    string? Loader,
    string? CategoryKey,
    CommunitySource Sources,
    CommunitySort Sort,
    int Offset,
    int Limit);

public sealed record CommunitySourceError(CommunitySource Source, string Message);

public sealed record CommunitySearchPage(
    IReadOnlyList<CommunityProjectCard> Projects,
    int TotalHits,
    IReadOnlyDictionary<CommunitySource, int> SourceTotals,
    IReadOnlyList<CommunitySourceError> Errors,
    bool CanLoadMore);
```

`CommunityProjectCard` 是聚合后的 UI 模型：

```csharp
public sealed record CommunityProjectCard(
    string StableKey,
    CommunityResourceType Type,
    string Title,
    string? TranslatedTitle,
    string? Description,
    string? IconUrl,
    string? Author,
    IReadOnlyList<string> CategoryLabels,
    IReadOnlyList<string> Loaders,
    IReadOnlyList<string> GameVersions,
    long DownloadCount,
    DateTimeOffset UpdatedAt,
    CommunitySource Sources,
    IReadOnlyDictionary<CommunitySource, string> ProviderProjectIds);
```

兼容策略：

- 现有 `CommunityProject` 继续由单个 Provider 返回；
- 聚合层把 `CommunityProject` 映射为 `CommunityProjectCard`；
- `ProviderProjectIds` 保存每个来源的真实项目 ID，用于详情页按来源取文件和安装；
- 不得把 CF 的数字 ID 和 MR 的 slug 混用；
- 现有 `CommunityFile` 保持不变，下载和安装仍走 `CommunityResourceInstaller`。

### 4.8 CurseForge / Modrinth 并行与合并

#### 请求

- `CommunitySearchService.SearchAsync()` 并行请求所有被选中的 Provider；
- 用 `Task.WhenAll`，每个 Provider 包在自己的 try/catch 中；
- 单源失败不阻塞另一源，失败写入 `Errors`；
- 全部失败才显示错误空状态；
- 取消令牌必须传递到 HTTP 请求；用户连续输入时取消上一次请求。

#### CurseForge

新增 `Services/CurseForgeCatalog.cs`。CurseForge 有两条元数据通道，响应结构相同：

```text
官方（需要用户 Key）:
GET https://api.curseforge.com/v1/mods/search
  ?gameId=432
  &classId=<6|4471|12|6552|6945>
  &sortField=2
  &sortOrder=desc
  &pageSize=<limit>
  &index=<offset>
  [&searchFilter=<urlencoded query>]
  [&gameVersion=<mc version>]
  [&categoryId=<category id>]
  [&modLoaderType=<1|3|4|5|6>]
Header: x-api-key: <user configured key>

镜像（无 Key，路径与官方兼容）:
GET https://mod.mcimirror.top/curseforge/v1/mods/search
  ?gameId=432
  &classId=<6|4471|12|6552|6945>
  &sortField=2
  &sortOrder=desc
  &pageSize=<limit>
  &index=<offset>
  [&searchFilter=<urlencoded query>]
  [&gameVersion=<mc version>]
  [&categoryId=<category id>]
  [&modLoaderType=<1|3|4|5|6>]
```

- `DownloadEndpoints.CurseForgeMirror` 已存在，路径为 `https://mod.mcimirror.top/curseforge/`；
- 无 Key 时使用镜像，`IsConfigured = true`；有 Key 时官方优先，镜像作为回退；
- API Key 从设置或环境变量读取，不得硬编码，不得写日志；**只能发给 `api.curseforge.com`，绝不能发给镜像或任何第三方主机**；
- 镜像不可达、返回非 JSON、429 或 5xx 时，作为该来源错误；有 Key 则回退官方，无 Key 则把 CF 标记为不可用；
- 响应字段映射：`id`、`name`、`slug`、`summary`、`downloadCount`、`dateModified`、`logo.thumbnailUrl`、`categories`、`latestFilesIndexes`、`links.websiteUrl`；
- `classId` 按资源类型映射；
- 只接受 HTTPS；
- 响应 JSON 解析失败作为该来源错误，不让整个页面崩溃。

#### Modrinth

修改 `Services/ModrinthCatalog.cs`：

```text
GET https://api.modrinth.com/v2/search
  ?limit=<limit>
  &offset=<offset>
  &index=<relevance|downloads|updated>
  [&query=<urlencoded query>]
  &facets=[
    ["project_type:mod"],
    ["versions:1.21.1"],
    ["categories:fabric"],
    ["categories:optimization"]
  ]
```

- 空 query 必须允许；空 query 时省略 `query` 参数；
- `index=downloads` 用于热门推荐；
- facets 使用 JSON 数组字符串并 `Uri.EscapeDataString`；
- `project_type` 按资源类型映射；
- `categories` 既可用于加载器，也可用于类型标签；同一 facet 内多个值使用 OR，不同 facet 组之间使用 AND；
- 解析 `total_hits`，用于“加载更多”；
- 现有 `GetFilesAsync` 保留。

#### 合并和去重

1. 对每个来源结果按 `(Type, NormalizeSlug(Slug))` 建键；
2. 同键项目合并：
   - `Sources` 取并集；
   - `ProviderProjectIds` 合并；
   - 标题优先使用有中文的；否则使用下载量较高来源的标题；
   - 下载量取各来源之和；
   - 更新时间取较新值；
   - 标签取并集并去重；
3. 若 slug 为空，回退到 `NormalizeTitle(Title)`；归一化规则：转小写、去空格、连字符、下划线、方括号和 `forge` / `fabric` / `neoforge` 后缀；
4. 不合并不同类型（Mod 与 Modpack 即使同名也不合并）；
5. 合并后按 RRF 排序：

```text
score(project) = Σ 1 / (60 + rank_in_source)
```

- `rank_in_source` 从 1 开始；
- 同分时先按合并后下载量降序，再按标题自然排序；
- 单源筛选时直接保留该来源顺序，不做 RRF；
- 空查询热门推荐也使用同样规则，但确保两个来源的前几条都能进入第一页，不允许第一页全部来自同一来源。

#### 分页

- 每页 20；
- 首次加载显示 20；
- 底部 `加载更多` 追加 20，直到 `CanLoadMore == false`；
- 切换筛选条件时清空旧结果和旧分页；
- 结果区顶部显示 `CurseForge X · Modrinth Y`（仅显示已启用的来源）；
- 一页没有结果时显示空状态，不显示空白卡片。

### 4.9 PCL2 风格资源行

每个模组结果显示为 64px 资源行，不使用现在的“标题 + 作者 + 描述 + 查看版本按钮”卡片。

```text
┌──────────────────────────────────────────────────────────────────────────────┐
│ [图标 50] 钠 | Sodium                    [性能优化]                           │
│           A high-performance rendering engine replacement ...                │
│           [加载器] Fabric / NeoForge 1.16+   [下载] 2.53 亿   [更新] 8 天前  [来源] Modrinth │
└──────────────────────────────────────────────────────────────────────────────┘
```

#### 尺寸

| 元素 | 规格 |
| --- | --- |
| 行高 | 64 |
| 左内边距 | 8 |
| 图标 | 50×50，圆角 8，缺图使用 Choco 默认模组图标 |
| 图标与文本间距 | 10 |
| 标题行 | 20px 高 |
| 标签行 | 18px 高 |
| 简介行 | 18px 高 |
| 元数据行 | 18px 高 |
| 行底部分隔 | 1px `BrushCream200` |
| hover | 背景 `BrushCream50`，边框 `BrushOrange300`，120ms |
| 选中 / 键盘焦点 | 2px `BrushOrange500` 外框，内缩 1px |

#### 内容

1. **标题行**
   - `TranslatedTitle` 存在时：`中文名 | English Name`；
   - 无翻译时只显示 `Title`，不能重复英文两次；
   - 中文 14/600 `BrushTextPrimary`；英文 12/400 `BrushTextTertiary`；
   - 不显示作者作为主标题；作者可放在 Tooltip 或详情页。
2. **标签行**
   - 最多显示 2 个标签，优先 `性能优化`、`科技`、`冒险` 等映射后的中文；
   - 标签胶囊 11px，背景 `BrushCream200`，文字 `BrushCocoa600`，圆角 4，高 18；
   - 没有标签时显示 `其他`；不显示原始英文 slug。
3. **简介行**
   - 单行，12/400 `BrushTextSecondary`；
   - 超出省略，Tooltip 显示完整；
   - 去除换行和 HTML 标签。
4. **元数据行**
   - 加载器 + 版本范围：`Fabric / NeoForge 1.16+`；
   - 下载量：按格式化规则 `2.53 亿` / `128 万` / `9,842`；
   - 更新时间：相对时间 `8 天前`，超过 180 天显示日期；
   - 来源：`CurseForge` / `Modrinth` / `CF + MR`；
   - 五项之间用 16px 间距，不显示竖线；文字 11/400 `BrushTextTertiary`。
5. **交互**
   - 整行可点击，不用行内「查看版本」按钮；
   - 点击打开 `CommunityProjectDetails` 页面；
   - 右键菜单可选：`在浏览器打开`、`复制项目链接`、`仅下载最新文件`；
   - 键盘 Tab 聚焦，Enter / Space 打开详情；
   - 行内不直接安装，避免误触。

#### 版本范围格式化

- 输入项目 `GameVersions` 数组；
- 先按自然版本降序；
- 连续版本段合并为 `1.20.1 ~ 1.21.1`；
- 如果覆盖最新版本，显示 `1.16+`；
- 只支持快照时显示 `仅快照`；
- 不允许直接把几十个版本号用逗号拼成一行。

#### 下载量格式化

```csharp
if (count >= 100_000_000) return $"{count / 100_000_000d:0.##} 亿";
if (count >= 10_000) return $"{count / 10_000d:0.#} 万";
return count.ToString("N0");
```

#### 相对时间

```text
< 1 分钟：刚刚
< 1 小时：N 分钟前
< 24 小时：N 小时前
< 30 天：N 天前
< 180 天：N 个月前
>= 180 天：yyyy-MM-dd
```

### 4.10 模组详情页

新增 `CommunityProjectDetails` 页面，点击资源行进入。布局：

```text
[← 返回模组搜索]
[图标 64] 钠 | Sodium                         [CF] [MR]
          [性能优化]
          A high-performance rendering engine ...
          [下载] 2.53 亿   [更新] 8 天前   [作者] ...

[简介] [版本] [依赖]
Minecraft 版本 [1.21.1 ▾]   加载器 [Fabric ▾]   来源 [全部 ▾]
┌─ 文件列表 ──────────────────────────────────────────────────────────┐
│ Sodium 0.6.13 for 1.21.1    [Release]  2026-08-12   [仅下载] [下载并安装] │
│ ...                                                                  │
└──────────────────────────────────────────────────────────────────────┘
```

要求：

- 顶部信息层级与资源行一致，不能回到“只有标题 + 版本列表”的旧样式；
- 版本选择默认继承进入详情前的筛选；
- 文件列表行 48px，显示文件名、版本、发布日期、releaseType；
- 「仅下载」始终可用；「下载并安装」只在目标实例有效且版本/加载器匹配时可用；
- 安装目标在按钮文案中显示为 `安装到「实例名」`，不超过 24 字符时截断并 Tooltip；
- 数据包详情需要额外选择存档；
- 依赖关系本轮只显示提示，不自动安装；如果无法确认依赖，显示“请查看来源页面”。

### 4.11 安装目标与按钮状态

`SelectedDownloadInstance()` 继续使用 3.1 规则：

```csharp
private MinecraftInstance? SelectedDownloadInstance()
{
    var current = _services.InstanceCatalog.ResolveCurrentInstance(_downloadInstances);
    return current is { IsBroken: false } && Directory.Exists(current.Path)
        ? current
        : null;
}
```

按钮状态：

| 条件 | 仅下载 | 下载并安装 |
| --- | --- | --- |
| 无当前实例 | 可用 | 禁用，提示先打开一个实例 |
| 当前实例损坏 / 目录不存在 | 可用 | 禁用，提示修复实例 |
| 所选 MC 版本 != 当前实例 MC 版本 | 可用 | 禁用，提示版本不一致 |
| 所选加载器与当前实例不匹配 | 可用 | 禁用，提示加载器不一致 |
| 数据包未选择存档 | 可用 | 禁用，提示选择存档 |
| 目标目录不可写 | 可用 | 禁用，提示权限 |

禁止：

- 搜索时自动把资源安装到非当前实例；
- 当前实例不匹配时静默安装；
- 伪装“已安装”；
- 在资源行直接安装，绕过详情确认。

### 4.12 状态与错误

| 状态 | 表现 |
| --- | --- |
| 首次进入 | 骨架行 + `正在获取热门模组…` |
| 搜索中 | 结果区半透明保留旧结果，顶部进度条；不显示全屏空白 |
| CF 不可用 | 黄色提示 `CurseForge 暂时不可用，当前仅显示 Modrinth`（官方 Key 与镜像都失败时） |
| MR 不可用 | 黄色提示 `Modrinth 暂时不可用` |
| 双源失败 | 错误卡 + `重试` + `检查网络 / 代理设置` |
| 无结果 | `没有找到匹配的模组` + `重置筛选` |
| 加载更多失败 | 保留已有结果，底部显示重试，不替换整页 |
| 请求取消 | 不显示错误、不闪空状态 |

### 4.13 3.2-E / 3.2-F 验收

- [ ] 进入模组页立即显示热门推荐，不需要输入搜索词；
- [ ] 默认来源为「全部来源」，CF 与 MR 都发出请求（CF 官方 Key 或镜像可用时）；
- [ ] 默认 MC 版本等于当前实例版本；
- [ ] 版本下拉内容是 Minecraft 版本，不是实例名；
- [ ] 来源筛选可切换 CF / MR / 全部；
- [ ] 类型筛选包含上表所有映射，能按 CF categoryId 和 MR tag 搜索；
- [ ] 资源行高度 64，显示图标、中文 | 英文、标签、简介、加载器 + 版本、下载量、更新时间、来源；
- [ ] 点击整行进入详情页；
- [ ] 版本不一致时安装按钮禁用，仅下载可用；
- [ ] 不显示 `搜索 Modrinth` 作为唯一搜索入口。

---

## 5. 「整合包」与其他资源页签

### 5.1 整合包

- 删除 `_downloadCurrentInstanceStatus` 对应的整行「安装到当前实例」；
- 整合包页不得调用 `SelectedDownloadInstance()` 作为安装目标；
- 搜索默认仍使用 CF + MR 混合、空查询热门推荐；
- 默认 MC 版本为「全部版本」，因为整合包可能运行在不同版本；
- 结果行复用 §4.9 的 64px 资源行，类型标签使用整合包分类映射；
- 点击结果进入详情页，按钮文案为 `安装整合包`，不是 `安装到当前实例`；
- 安装时弹窗选择：
  - 目标游戏文件夹；
  - 实例名称（默认为整合包名称 + 版本）；
  - 确认后创建新实例；
- 本地 `.mrpack` / `.zip` 导入保持 3.0 流程；
- 整合包 manifest 中声明的加载器优先于 UI 选择，UI 只显示只读摘要。

### 5.2 资源包 / 光影包 / 数据包

- 复用同一套混合搜索、热门推荐、来源筛选、MC 版本筛选、类型标签筛选；
- 资源包 / 光影包 / 数据包的「类型」使用各自的 PCL2 标签表，不复用模组的 26 项；
- 资源包 / 光影包 / 数据包继续安装到当前实例的对应目录；
- 只显示短目标 chip，不显示整行「安装到当前实例」；
- 数据包详情页必须选择存档；
- 资源行仍为 64px，字段按类型调整：
  - 资源包：分辨率标签（16x / 32x / …）+ 兼容版本；
  - 光影包：Iris / OptiFine 兼容标签；
  - 数据包：数据包标签、适用版本；
- 加载器筛选只在模组页显示；资源包 / 光影包 / 数据包隐藏加载器下拉，避免无效控件。

### 5.3 整合包文案禁止项

以下文案不得出现在整合包页和整合包详情：

- `安装到当前实例`
- `当前实例已选中`
- `将安装到当前实例`
- `替换当前实例`

正确文案：

- `安装整合包`
- `创建新实例`
- `选择游戏文件夹`
- `实例名称`

---

## 6. 数据、服务与实现落点

### 6.1 下载模型扩展

在 `Models/DownloadModels.cs` 增加：

```csharp
[Flags]
public enum CommunitySource
{
    None = 0,
    CurseForge = 1,
    Modrinth = 2,
    All = CurseForge | Modrinth
}

public enum CommunitySort
{
    Relevance,
    Downloads,
    Updated,
    Name
}

public sealed record CommunitySourceError(CommunitySource Source, string Message);
```

`CommunityProjectCard`、`CommunitySearchRequest`、`CommunitySearchPage` 的完整字段见 §4.7，本节不重复定义，避免两处签名漂移。

### 6.2 Provider 接口

新增：

```csharp
public interface ICommunityCatalog
{
    CommunitySource Source { get; }
    bool IsConfigured { get; }
    Task<CommunitySearchPage> SearchAsync(
        CommunitySearchRequest request,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<CommunityFile>> GetFilesAsync(
        CommunityProjectCard project,
        string? minecraftVersion,
        string? loader,
        CancellationToken cancellationToken = default);
}
```

实现：

- `ModrinthCatalog : ICommunityCatalog`
- `CurseForgeCatalog : ICommunityCatalog`
- `CommunitySearchService` 聚合两个 Provider。
- `CurseForgeCatalog.IsConfigured` 在「官方 Key 可用」或「镜像通道启用」时为 `true`；`ModrinthCatalog.IsConfigured` 默认 `true`。

约束：

- UI 不直接拼 CF / MR URL；
- UI 不直接读 API Key；
- Provider 只返回规范化数据，不返回 UI 控件；
- 下载文件仍由 `DownloadTransport` 和 `CommunityResourceInstaller` 负责；
- Provider 请求必须支持取消和超时（建议 15s 连接 / 30s 总超时）。

### 6.3 CurseForge 配置

CurseForge 默认通过镜像 `https://mod.mcimirror.top/curseforge/` 提供目录搜索，无需用户配置即可工作。官方 API Key 是可选增强：

```text
CurseForge API Key（可选）
用于 CurseForge 官方目录；未配置时自动使用 CurseForge 镜像。
```

- 输入框为密码样式，显示/隐藏按钮；
- 保存前去除首尾空白；
- 使用 Windows DPAPI (`ProtectedData.Protect`) 保存，不写入明文日志；
- 支持环境变量 `CHOCO_CURSEFORGE_API_KEY` 覆盖；
- 设置页显示连接状态：`镜像可用 / 官方可用 / 全部不可用 / Key 无效`；
- 目录镜像响应必须标记为 `CurseForge 镜像`，不得显示成官方源；目录镜像只提供搜索 / 项目元数据。文件下载按独立文件源策略尝试 ForgeCDN、`mediafilez.forgecdn.net` 和同路径 `https://mod.mcimirror.top/files/...` 候选；有备用源时小文件同样启用低速切换，大文件在 Range 可用时并行分段，成功后仍需校验清单大小 / 哈希；
- Key 只发送给 `api.curseforge.com`，不得发送给镜像；
- 不允许把 PCL2 或其他启动器的内置 Key 复制到 Choco；
- 镜像地址与官方地址都从 `DownloadEndpoints` 读取，UI 和 Provider 不硬编码字符串。

### 6.4 分类映射服务

新增 `Services/CommunityCategoryCatalog.cs`：

```csharp
public sealed record CommunityCategory(
    string Key,
    string DisplayName,
    int? CurseForgeId,
    string? ModrinthTag);

public static IReadOnlyList<CommunityCategory> For(CommunityResourceType type);
```

- 模组使用 §4.5 的 26 项；
- 整合包 / 资源包 / 光影包 / 数据包按 PCL2 `ResourceProject` 的分类映射补齐；
- 没有映射的标签不要硬编码成空字符串；
- 类型筛选的 Key 使用稳定英文 key，不使用中文显示名；
- 下拉显示 `DisplayName`，请求发送 `CurseForgeId` 和 `ModrinthTag`。

### 6.5 导航与页面状态

修改 `MainWindow.xaml.cs`：

| 位置 | 修改 |
| --- | --- |
| `LauncherPage` | 增加 `GameVersionInstall`、`CommunityProjectDetails` |
| `SetSelectedNavigation` | 这两个页面高亮 `NavDownloads` |
| `SetPageHeading` | 增加「安装游戏」「资源详情」标题和副标题 |
| `NavigateAsync` | 为两个新页面加载实例、版本或项目数据；不要重复加载无关数据 |
| `PreviewKeyDown` | Esc 支持 `GameVersionInstall` / `CommunityProjectDetails` 返回 |
| `PageReturnState` | 增加 `GameVersionId` / `CommunityProjectKey` |
| `OpenDownloadTasksPageAsync` | 从新页面进入任务页时保存新页面的 key |
| `ReturnFromDownloadTasksAsync` | 能恢复到新页面，而不只是 Downloads |

### 6.6 代码落点

| 文件 | 工作 |
| --- | --- |
| `Models/DownloadModels.cs` | 3.2 数据模型扩展 |
| `Services/ModrinthCatalog.cs` | 允许空查询、下载量排序、facets、分页、`ICommunityCatalog` |
| `Services/CurseForgeCatalog.cs` | 新建 CF Provider |
| `Services/CommunitySearchService.cs` | 新建并行聚合、去重、RRF、错误降级 |
| `Services/CommunityCategoryCatalog.cs` | 新建分类映射 |
| `Services/LoaderInstallService.cs` | 扩展版本列表；Forge / NeoForge / LiteLoader / OptiFine 真实安装能力按 3.0 接入 |
| `MainWindow.xaml.cs` | 6 页签、版本列表、游戏安装页、模组筛选、资源行、详情页、导航状态 |
| `MainWindow.xaml` | 默认无需改标题栏；如页头宽度不足，只调整内容区列宽，不改下载任务入口 |
| `tests/ChocoMinecraftLauncher.WindowChecks` | 增加版本行高度、6 页签、筛选控件、返回状态 smoke |

### 6.7 建议实施顺序

1. **基础清单与路由**：6 个页签；`GameVersionInstall` / `CommunityProjectDetails` 枚举、页头、返回快照；
2. **游戏页**：44px 版本行、置顶九版本、分组、点击进入新页；
3. **游戏安装页**：目标文件夹、实例名、加载器卡、最新 / 稳定置顶、OptiFine；
4. **模组数据层**：`CommunitySource`、请求模型、CF Provider、MR 空查询、聚合去重、分类映射；
5. **模组 UI**：两行筛选、目标 chip、热门推荐、64px 资源行、详情页；
6. **整合包 / 资源包 / 光影 / 数据包**：复用搜索组件，删除长文案；
7. **回归与打包**：运行 WindowChecks、UI smoke、手工验收，最后按交接文档顶部命令打包。

### 6.8 必做回归

- [ ] `dotnet build src/ChocoMinecraftLauncher/ChocoMinecraftLauncher.csproj --no-restore`
- [ ] `dotnet build tests/ChocoMinecraftLauncher.WindowChecks/ChocoMinecraftLauncher.WindowChecks.csproj --no-restore`
- [ ] `dotnet run --project tests/ChocoMinecraftLauncher.WindowChecks/ChocoMinecraftLauncher.WindowChecks.csproj -c Release --no-restore`
- [ ] 1280×800、1440×900、1920×1080 三档截图；
- [ ] 空当前实例、损坏当前实例、无游戏文件夹、无网络、CF 无 Key 五种降级场景；
- [ ] 按 `docs/AI_HANDOFF.md` 顶部固定命令打包，产物为 `artifacts/publish/win-x64/ChocoMinecraftLauncher.exe`。

---

## 7. 视觉规范

### 7.1 颜色

全部复用现有 Choco token，不新增第三方品牌色：

| 用途 | Token |
| --- | --- |
| 页面背景 | `BrushCream100` |
| 卡片 / 行背景 | `BrushCream50` |
| 分隔线 / 边框 | `BrushCream200` / `BrushCream300` |
| 主文字 | `BrushTextPrimary` |
| 次级文字 | `BrushTextSecondary` |
| 三级文字 | `BrushTextTertiary` |
| 主操作 | `BrushOrange500` / hover `BrushOrange600` |
| 柔和选中 | `BrushOrange100` / `BrushOrange200` |
| 最新徽章 | `BrushOrange100` + `BrushOrange700` |
| 稳定徽章 | `BrushCream200` + `BrushSuccess` |
| 错误 | `BrushDanger` / `BrushDangerSoft` |

### 7.2 尺寸

```text
游戏版本行              44
游戏版本图标            24
置顶版本快捷项          44
加载器折叠卡            44
加载器版本行            42
PCL2 风格资源行         64
资源图标                50
详情页顶部图标          64
文件列表行              48
筛选输入 / 下拉          38
主按钮                  36
次按钮                  32
```

### 7.3 文案

- 统一使用「模组」而不是「Mod」，除非是来源名称；
- 统一使用「光影包」而不是「光影」；
- 加载器名称使用 `Forge`、`NeoForge`、`Fabric`、`Quilt`、`LiteLoader`、`OptiFine` 官方拼写；
- 「最新版」与「稳定版」是两个明确名词，不能写成「最新 / 推荐」混用；
- 不用「安装到当前实例」作为游戏或整合包页标题。

---

## 8. 完整手工验收脚本

### 8.1 游戏版本列表

1. 启动应用，进入下载 → 游戏；
2. 确认页面顶部没有「安装到当前实例」；
3. 确认置顶版本顺序为 26.3、26.1、1.21.1、1.20.1、1.19.2、1.18.2、1.16.5、1.12.2、1.7.10；
4. 确认普通版本行高度 44，首屏至少 10 行；
5. 在搜索框输入 `1.21`，确认置顶区隐藏、结果行仍紧凑；
6. 点击 `1.21.1`，确认进入「安装游戏」新页面；
7. 点击返回，确认回到游戏页签且滚动位置恢复。

### 8.2 游戏安装页

1. 进入 `1.21.1` 安装页；
2. 确认没有「安装到当前实例」；
3. 选择 Fabric，展开版本列表；
4. 确认「最新版」「稳定版」在顶部，且有文字徽章；
5. 如果两者相同，确认合并为一行并同时显示两个徽章；
6. 选择稳定版，确认实例名自动变化为 `1.21.1-Fabric <version>`；
7. 手动修改实例名，再切换加载器，确认名称不被覆盖；
8. 点击恢复默认，确认名称回到自动值；
9. 勾选 OptiFine，确认版本选择与兼容提示；
10. 取消返回下载中心。

### 8.3 模组搜索

1. 进入下载 → 模组；
2. 不输入任何文字，确认自动显示热门模组；
3. 确认来源为「全部来源」，CF 与 MR 都有请求（CF 官方 Key 或镜像可用时）；
4. 确认版本下拉显示 `1.21.1` 等 Minecraft 版本，而不是实例名；
5. 切换来源为 CurseForge，确认只显示 CF 项目；
6. 切换来源为 Modrinth，确认只显示 MR 项目；
7. 选择类型「性能优化」，确认结果只包含对应标签；
8. 在搜索框输入 `sodium`，确认搜索结果；
9. 确认资源行高度 64，含图标、中文 / 英文标题、标签、简介、加载器 + 版本、下载量、更新时间、来源；
10. 点击整行进入详情页，确认版本列表与安装按钮；
11. 将版本筛选改为与当前实例不同的版本，确认「下载并安装」禁用、「仅下载」可用。

### 8.4 整合包

1. 进入下载 → 整合包；
2. 确认没有「安装到当前实例」；
3. 确认热门推荐和 CF/MR 混合来源；
4. 点击整合包进入详情，确认按钮是「安装整合包」；
5. 点击安装，确认弹窗选择文件夹和实例名，不出现当前实例目标。

### 8.5 加载器页签移除

1. 确认下载中心只有 6 个页签：游戏 / 模组 / 整合包 / 资源包 / 光影包 / 数据包；
2. 确认没有「加载器」页签、按钮或「单独下载加载器」入口；
3. 确认加载器只能从游戏安装页选择；
4. 确认实例详情仍然显示已安装加载器。

### 8.6 打包

完成全部修改后，按 `docs/AI_HANDOFF.md` 最顶部固定注释中的命令打包：

```powershell
dotnet publish src/ChocoMinecraftLauncher/ChocoMinecraftLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/publish/win-x64
```

确认 `artifacts/publish/win-x64/ChocoMinecraftLauncher.exe` 存在且可启动。若该目录被运行中的 EXE 占用，发布到 `artifacts/publish/win-x64-next` 并在交付说明中写明替换步骤，但仍然必须完成打包。

---

## 9. 明确禁止的实现方式

1. 禁止把游戏版本行继续做成 56/64px 的两行 Card；
2. 禁止在游戏页、整合包页显示「安装到当前实例」；
3. 禁止保留「加载器」一级页签或第二个加载器入口；
4. 禁止点击游戏版本直接弹文件夹 / 名称对话框；
5. 禁止把加载器版本直接平铺，最新版和稳定版必须单独置顶；
6. 禁止只靠颜色区分最新版和稳定版；
7. 禁止模组页默认只搜 Modrinth；
8. 禁止要求用户先输入搜索词才显示内容；
9. 禁止用已安装实例列表生成 Minecraft 版本筛选；
10. 禁止把 CurseForge / Modrinth 的标签显示成英文 slug；
11. 禁止资源行只有标题和按钮，缺少图标、标签、简介、下载量、更新时间、来源；
12. 禁止在资源行内直接安装；
13. 禁止当前实例版本 / 加载器不匹配时静默安装；
14. 禁止把未接入的 Forge / NeoForge / LiteLoader / OptiFine 安装伪装成成功；
15. 禁止把 API Key 写入日志、截图、源码或提交记录；
16. 禁止在本轮删除 3.1 已完成的标题栏下载任务按钮和独立下载任务页；
17. 禁止跳过 `docs/AI_HANDOFF.md` 顶部规定的打包步骤。

---

## 10. 与旧文档的冲突声明

| 旧位置 | 旧规定 | 3.2 新规定 |
| --- | --- | --- |
| `DOWNLOAD_INSTALL_SPEC.md` §2.1 | 7 个页签，含「加载器」 | 6 个页签，删除「加载器」 |
| `DOWNLOAD_INSTALL_SPEC.md` §4.4 | 版本行高 56，两行 | 版本行高 44，单行 |
| `DOWNLOAD_INSTALL_SPEC.md` §4.5 | 选中版本后走安装向导 / 确认框 | 进入独立 `GameVersionInstall` 页 |
| `DOWNLOAD_INSTALL_SPEC.md` §5 | 「加载器与 OptiFine 页签」 | 迁移到游戏安装页；一级页签删除 |
| `DOWNLOAD_INSTALL_SPEC.md` §6.3 | 社区资源搜索与筛选的泛化描述 | 按 §4 的 CF/MR 混合、热门推荐、标签表执行 |
| `DOWNLOAD_INSTALL_SPEC.md` §15.3 | 「安装到当前实例」文案 | 游戏 / 整合包页禁止使用 |
| `DOWNLOAD_UI_REFINEMENT_SPEC.md` §2.3.1 | 原版安装弹窗选择文件夹 | 游戏安装页内选择文件夹；不再先弹确认框 |
| `DOWNLOAD_UI_REFINEMENT_SPEC.md` §2.3.2 | 加载器安装弹窗 | 加载器在游戏安装页选择；无独立页签 |
| `DOWNLOAD_UI_REFINEMENT_SPEC.md` §2.3.3 | 整合包安装弹窗 | 保留弹窗，但文案不得写「安装到当前实例」 |
| `UI_DESIGN_SPEC.md` §7.6 | 下载中心 7 个页签、加载器页签 | 6 个页签，加载器并入游戏安装页 |
| `UI_DESIGN_SPEC.md` §7.6 资源行 | 标题 + 作者 + 两行描述 + 安装按钮 | 64px PCL2 风格资源行，整行点击进入详情 |

本文件未覆盖的 3.0 / 3.1 内容继续有效。若实现 AI 发现本文件与代码现状冲突，以本文件的用户可见行为为准，但不得破坏 3.0 的安装事务和 3.1 的当前实例 / 下载任务页。
