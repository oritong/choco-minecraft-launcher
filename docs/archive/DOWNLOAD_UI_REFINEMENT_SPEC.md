# Choco Minecraft Launcher · 下载中心 3.1 交互修正规范

> 本文件是 `docs/DOWNLOAD_INSTALL_SPEC.md` 3.0 交付后的**修正施工图**，不是对下载与安装架构的重写。安装事务、下载源、哈希校验、缓存、加载器、OptiFine、社区资源和整合包流程继续按 3.0 执行。
>
> 本轮只修正三个已经确认的交互问题：
>
> 1. 在实例界面最后点进详情的那个实例，必须成为全局「当前实例」，并作为 Mod / 资源包 / 光影包 / 数据包的默认安装目标；
> 2. 删除下载页顶部被用户圈出的整块内容：重复标题、说明文字、游戏文件夹下拉、实例下拉和「管理游戏文件夹」按钮；
> 3. 把下载页底部的下载队列移入右上角原来跳转下载中心的按钮；有任务下载时按钮播放动画，没有下载时停止；点击按钮进入独立的下载任务页面，离开该页时回到进入前的页面和状态。
>
> **与旧文档冲突时，本文件优先。** 3.0 中被本文件明确点名的章节以本文件为准；3.0 未提及的安装细节、下载源策略、安全限制和验收底线继续有效。
>
> **3.2 覆盖：** `docs/DOWNLOAD_CENTER_32_SPEC.md` 已对下载中心页签、游戏版本列表、独立游戏安装页、加载器 / OptiFine 入口、模组混合搜索、资源行和整合包文案做出最新规定。本文件 §2.3.1、§2.3.2 的“安装确认弹窗”已被独立 `GameVersionInstall` 页面取代；其余当前实例、标题栏下载任务按钮、独立下载任务页和返回状态规则继续有效。两者冲突时以 3.2 为准。
>
> **3.3 覆盖：** `docs/DOWNLOAD_CENTER_33_SPEC.md` 已对全局像素滚动、安装页默认游戏文件夹、自动实例命名和 ComboBox 选项展示做出最新规定。本文件中的返回状态和滚动位置恢复继续有效，但滚动偏移单位改为像素；安装页默认文件夹改为 CML 自有目录，不再优先当前实例目录。与 3.3 冲突时以 3.3 为准。
>
> **3.5 覆盖：** 安装页默认游戏文件夹和所有 CML 配置 / 缓存 / 日志路径以 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` 为准：默认「默认目录」＝启动器同级 `<CML>`，实例在 `<CML>\versions`，日志在 `<CML>\CMLConfig\logs\downloads.log`；旧 `%LOCALAPPDATA%` 路径只读迁移。本文件当前实例、下载任务页和返回状态规则继续有效。

| 项目 | 内容 |
| --- | --- |
| 文档版本 | 3.1 |
| 日期 | 2026-10-24 |
| 文档性质 | 已交付实现的交互修正规范（可直接交给实现 AI） |
| 适用代码 | `src\ChocoMinecraftLauncher` |
| 目标框架 | WPF / C# / .NET 9 / Windows x64 |
| 上游规范 | `docs/DOWNLOAD_INSTALL_SPEC.md` 3.0、`docs/UI_DESIGN_SPEC.md`、`docs/INSTANCE_UI_SPEC.md` |
| 本迭代主题 | 当前实例、下载页去冗余、全局下载任务按钮、独立下载任务页、返回状态恢复 |
| 优先级 | P0：三项都必须在本轮完成，不能只做视觉占位 |
| 关联截图 | `artifacts/ui-smoke/current-download-redundant-target-block.png`、`artifacts/ui-smoke/current-download-inline-queue.png` |

---

## 0. 本轮边界与验收目标

### 0.1 三个问题与目标状态

| 编号 | 用户反馈 | 当前实现 | 本轮目标 |
| --- | --- | --- | --- |
| 3.1-A | 在实例界面点进的最新实例应确认为当前选定实例 | 打开详情页不记录任何选择；下载页用独立下拉选择实例，默认按收藏 / 最近启动排序 | 打开详情页即更新全局当前实例；持久化；所有社区资源默认安装到该实例；下载页不再提供顶层实例下拉 |
| 3.1-B | 图中圈起来的内容全部不要 | `BuildDownloadsPage()` 顶部再次显示「下载与安装」标题、说明和两个 ComboBox +「管理游戏文件夹」 | 删除整块；页面只保留全局页头的「下载中心」标题和页签内容；游戏文件夹选择移入安装确认对话框 |
| 3.1-C | 下载队列移到右上角按钮，下载时动画，点击进入独立页面，退出回原页 | 下载页底部内嵌「下载队列」卡片；右上角有两个 ↓ 按钮，都跳转下载中心 | 标题栏只保留一个全局下载任务按钮；队列只存在于独立「下载任务」页；按钮按状态动画；返回时恢复来源页和页签 / 滚动位置 |

### 0.2 反馈截图

图 1：顶部冗余区块。红框内所有元素都必须删除。

![当前下载页顶部冗余区块](../artifacts/ui-smoke/current-download-redundant-target-block.png)

图 2：下载页底部内嵌队列，以及红箭头指向的标题栏下载入口。

![当前下载页内嵌队列与标题栏下载按钮](../artifacts/ui-smoke/current-download-inline-queue.png)

> 截图还暴露了两个必须顺手修掉的实现缺陷：
>
> - 两个 ComboBox 显示 `ChocoMinecraftLauncher.Models.GameFolder`、`MinecraftInstance ( FolderId = ... )` 这类 .NET 类型名，而不是用户可读名称；
> - 标题栏和内容区右上角各有一个 ↓ 按钮，功能重复。3.1 只保留标题栏里的那一个。

### 0.3 本文件负责什么

- 「当前实例」的定义、触发时机、持久化、失效回退和界面标记；
- 下载页顶部冗余区块的精确删除范围；
- 删除后，游戏 / 整合包安装目标文件夹的替代交互（加载器安装随游戏安装页一并处理）；
- 标题栏全局下载任务按钮的结构、状态、动画和可访问性；
- 独立「下载任务」页的完整布局与队列操作；
- 进入 / 离开下载任务页时的来源页、下载页签、实例详情和滚动位置恢复；
- 上述改动的代码落点、实施顺序和验收清单。

### 0.4 本文件不负责什么

- 不重新设计下载源、镜像回退、哈希校验、安装事务、缓存和日志服务；
- 不新增 Forge / NeoForge / LiteLoader / OptiFine 安装器能力；
- 不实现 Minecraft 启动核心或 Microsoft 登录；
- 不把下载任务改成跨重启持久队列（3.0 §8.5 的现状继续有效）；
- 不重做下载中心的页签、搜索、版本列表和社区资源卡片。

### 0.5 规范优先级

1. 本文件 3.1 对「当前实例」「下载页顶部结构」「下载队列入口与页面」的规定；
2. `DOWNLOAD_INSTALL_SPEC.md` 3.0 对下载、安装、源策略、安全和事务的规定；
3. `UI_DESIGN_SPEC.md` 对 Design Tokens 和通用控件视觉的规定；
4. `INSTANCE_UI_SPEC.md`、`INSTANCE_DETAILS_SPEC.md` 对实例页视觉与交互的规定。

被本文件覆盖的旧条目：

| 旧位置 | 旧规定 | 3.1 新规定 |
| --- | --- | --- |
| 3.0 §2.2 | 页内「当前目标」实例行 | 删除；目标由当前实例隐式决定 |
| 3.0 §2.4 末条 | 下载队列使用悬浮任务球 + 右侧抽屉 | 改为标题栏按钮 + 独立页面 |
| 3.0 §4.6 | 默认选择上次安装使用的文件夹 | 安装确认弹窗默认选择当前实例所在的游戏文件夹；没有当前实例时选第一个可用文件夹；不新增「上次安装文件夹」持久化字段 |
| 3.0 §7.1 | 下载页手动选择实例；按最近启动 / 收藏回退 | 以最后打开详情的实例为准；只在无记录时回退 |
| 3.0 §8.1 | 右下角悬浮任务球 + 400 宽抽屉 | 标题栏按钮 + `DownloadTasks` 独立页面 |
| `UI_DESIGN_SPEC.md` §5.2 | 标题栏下载指示点开下载抽屉 | 点开独立下载任务页 |
| `UI_DESIGN_SPEC.md` §5.4 | 内容区页头另有下载按钮 | 删除内容区下载按钮，只保留标题栏入口 |
| `UI_DESIGN_SPEC.md` §5.5 | 下载悬浮任务球 | 删除 |
| `UI_DESIGN_SPEC.md` §7.7 | 下载队列抽屉 | 改为独立页面 |

---

## 1. 当前实例（3.1-A）

### 1.1 定义

「当前实例」是启动器全局唯一的实例上下文，用于：

- 在实例列表中标记用户正在使用的实例；
- 作为 Mod、资源包、光影包、数据包的默认安装目标；
- 作为社区资源「只看兼容」筛选的默认 Minecraft 版本 / 加载器来源；
- 作为数据包页签列出存档的实例来源。

定义必须写成下面这句，不能再用「最近启动」替代：

> **当前实例 = 用户最后一次主动打开详情页的实例。打开详情页这个动作本身完成选择，不需要再点「设为当前」。**

这里的「打开详情页」包括所有最终进入 `BuildInstanceDetailsPage()` 的入口，不区分是从列表、首页、右键菜单还是下载任务页进入。

### 1.2 什么会改变当前实例

| 用户动作 | 是否改变当前实例 | 说明 |
| --- | --- | --- |
| 单击实例行 | 是 | 进入详情页，同时写入当前实例 |
| 在实例行按 Enter | 是 | 与单击相同 |
| 首页实例卡片的「查看详情」 | 是 | 所有详情入口统一调用同一个方法 |
| 右键菜单「实例设置…」 | 是 | 该菜单项进入详情页 |
| 下载任务完成后的「查看实例」 | 是 | 进入新实例详情页时生效 |
| 安装向导选择「安装完成后打开实例」 | 是 | 本质仍是打开详情页 |
| 鼠标悬停实例卡片 | 否 | 只影响 hover 视觉 |
| 点击收藏星标 | 否 | 收藏不等于当前实例 |
| 排序、筛选、搜索、切换来源 | 否 | 不改变上下文 |
| 点击「启动该实例」 | 否 | 启动核心未接入；接入后也不应隐式改变当前实例，除非未来另有明确规范 |
| 在下载页选择实例 | 否 | 3.1 已删除下载页顶层实例下拉 |
| 重启启动器 | 否 | 恢复上次持久化的当前实例 |

### 1.3 持久化模型

当前实例必须跨启动器重启保留，不能只存在 `MainWindow` 的内存字段里。

在 `Models/InstanceModels.cs` 的 `InstanceLibrary` 根节点增加：

```csharp
public sealed class InstanceLibrary
{
    public int SchemaVersion { get; set; } = 3;
    public string? CurrentInstanceKey { get; set; }
    public List<GameFolder> Folders { get; set; } = [];
    public Dictionary<string, InstanceOverride> Instances { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<LegacyProfile> LegacyProfiles { get; set; } = [];
}
```

`CurrentInstanceKey` 的规则：

- 使用 `MinecraftInstance.Key`，即 `$"{FolderId:N}/{VersionFolderName.ToLowerInvariant()}"`；
- 不保存显示名称、不保存绝对路径；
- 比较使用 `StringComparer.OrdinalIgnoreCase`；
- 允许为 `null`，表示从未选择过或选择已失效；
- 重命名实例显示名称不影响 Key；
- 重命名磁盘上的版本文件夹会让旧 Key 失效，按 §1.4 回退。

`library.json` 示例：

```json
{
  "schemaVersion": 3,
  "currentInstanceKey": "6df902f1216f4878aa59a1c3d4e5f678/1.21.1-neoforge_21.1.247",
  "folders": [],
  "instances": {},
  "legacyProfiles": []
}
```

迁移要求：

- `JsonInstanceLibraryStore.Normalize()` 将 `SchemaVersion` 统一写为 `3`；
- 读取 schema 2 文件时，缺失的 `CurrentInstanceKey` 视为 `null`，不报错；
- 不修改 `InstanceOverride` 的既有字段；
- 写盘继续使用现有的临时文件 + 备份 + 原子替换逻辑，不能为了保存当前实例单独写一个非原子文件。

### 1.4 启动与失效回退

启动时在 `InstanceCatalog.LoadAsync()` 返回扫描结果后解析当前实例，不能在下载页每次构建时重新猜一个。

解析算法：

```text
输入：library.CurrentInstanceKey、扫描得到的 instances

1. 若 CurrentInstanceKey 非空：
   1.1 在 instances 中按 Key 查找；
   1.2 找到 → 当前实例 = 该实例（即使它 IsBroken，也保留选择，只标记不可用于安装）；
   1.3 找不到 → 清除过期 Key，进入第 2 步。

2. 没有有效 CurrentInstanceKey 时，按以下顺序选择一个「未损坏」实例：
   2.1 LastLaunchedAt 最大的实例；
   2.2 收藏实例中显示名称自然升序的第一个；
   2.3 全部未损坏实例中显示名称自然升序的第一个。
   若没有任何未损坏实例，则 CurrentInstanceKey = null。

3. 若第 2 步选中了实例，立即持久化该 Key。
```

几个不可妥协的点：

- **不能每次打开下载页都把选择重置为第一个文件夹 / 第一个实例。** 这是当前 `RefreshDownloadTargetPickers()` 的缺陷。
- 回退只发生在「没有有效选择」时；只要当前实例仍然存在，就不能因为收藏变化、最近启动变化或列表排序变化而自动改选。
- 回退结果要保留，下一次启动仍使用它。
- 回退选择过程不应自动跳转到实例详情页，只更新上下文；
- 实例列表、首页和下载页在首次加载扫描结果后都要调用一次 `EnsureCurrentInstanceAsync`，确保界面显示的选择与磁盘一致。

### 1.5 `InstanceCatalog` 服务接口

在 `Services/InstanceCatalog.cs` 增加以下方法；写操作通过现有 `_gate` 串行化：

```csharp
public async Task SetCurrentInstanceAsync(
    MinecraftInstance instance,
    CancellationToken cancellationToken = default);

public MinecraftInstance? ResolveCurrentInstance(
    IReadOnlyList<MinecraftInstance> instances);

public async Task<MinecraftInstance?> EnsureCurrentInstanceAsync(
    IReadOnlyList<MinecraftInstance> instances,
    CancellationToken cancellationToken = default);

public string? GetCurrentInstanceKey();
```

行为约定：

| 方法 | 行为 |
| --- | --- |
| `SetCurrentInstanceAsync` | 先确保库已加载；写入 `CurrentInstanceKey = instance.Key`；`SaveAsync`；保存失败时保留内存中的选择并抛出，由 UI 显示 Toast |
| `ResolveCurrentInstance` | 纯解析，不写盘；按 §1.4 返回实例或 `null` |
| `EnsureCurrentInstanceAsync` | 解析后，若 Key 被清除或因回退而变化，则写盘；用于启动、删除实例、移除文件夹、扫描刷新之后 |
| `GetCurrentInstanceKey` | 返回内存中的当前 Key，供列表绘制当前徽章；不触发扫描、不写盘 |

`SetCurrentInstanceAsync` 不得在持有其他信号量时调用，避免和扫描 / 安装刷新互相等待。

### 1.6 打开详情页的统一入口

当前 `OpenInstanceDetails()` 是同步 `void`，且只设置页面内容。改成异步入口，所有入口都必须走它：

```csharp
private async Task OpenInstanceDetailsAsync(MinecraftInstance instance)
{
    _currentPage = LauncherPage.InstanceDetails;
    _instanceDetailKey = instance.Key;
    SetSelectedNavigation(LauncherPage.InstanceDetails);

    try
    {
        await _services.InstanceCatalog.SetCurrentInstanceAsync(instance);
    }
    catch (Exception exception)
    {
        // 不阻断进入详情页：内存中的选择已经生效，下一次操作会再次尝试保存。
        ShowToast($"当前实例未能写入磁盘：{exception.Message}");
    }

    PageTitle.Text = "实例详情";
    PageSubtitle.Text = "查看概览并调整当前实例的独立设置";
    PageHost.Content = BuildInstanceDetailsPage(instance);
}
```

调用点全部改为 `_ = OpenInstanceDetailsAsync(instance)`，包括：

- `BuildInstanceRow` 的 `MouseLeftButtonUp`；
- `BuildInstanceRow` 的 Enter 键；
- 首页实例卡片的「查看详情」；
- 右键菜单「实例设置…」；
- 其他直接调用 `OpenInstanceDetails` 的位置。

> 不允许把保存失败当成导航失败。用户点击后必须能进入详情页；磁盘错误通过非阻塞 Toast 提示。

### 1.7 页面上的当前实例标记

当前实例必须有明确的视觉标记，否则用户无法确认下载会装到哪里。

#### 1.7.1 实例列表

在 `BuildInstanceRow()` 中：

- 当前实例左侧 3px 橙色强调条常驻，不因鼠标离开而消失；
- 非当前实例保持现有「hover 才显示强调条」的行为；
- 当前实例名称右侧增加小徽章：`当前`，使用 `BrushOrange200` 背景、`BrushOrange700` 文字；
- 徽章不能替代收藏星标，也不能改变行高；
- 行 Tooltip 增加「当前实例：Mod 与资源包将默认安装到此实例」。

实现建议：

```csharp
var isCurrent = string.Equals(
    _services.InstanceCatalog.GetCurrentInstanceKey(),
    instance.Key,
    StringComparison.OrdinalIgnoreCase);

accent.Opacity = isCurrent ? 1 : 0;

var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
nameRow.Children.Add(Text(displayName, 15, FontWeights.SemiBold, "BrushTextPrimary"));
if (isCurrent)
    nameRow.Children.Add(Badge("当前", "BrushOrange200", "BrushOrange700", new Thickness(8, 1, 0, 0)));
```

> 当前实例的强调条不能被 `MouseLeave` 重置为透明。给 `isCurrent` 的行走单独的 hover 处理分支，或在离开时恢复为「当前 ? 1 : 0」。

#### 1.7.2 实例详情页

`BuildInstanceDetailsPage()` 的标题旁增加 `当前实例` 徽章，颜色同上。它不是按钮，不可点击。

#### 1.7.3 下载中心

Mod / 资源包 / 光影包 / 数据包页签的筛选栏右侧显示一个**短目标 chip**，不提供下拉：

```text
目标：1.21.1-NeoForge 21.1.247  [更换]
```

- 高度 28，`BrushCream200` 背景，`BrushCocoa600` 文字，圆角 14；
- 实例名超过 18 个字符时中间省略，Tooltip 显示完整名称；
- `[更换]` 只跳转到实例页让用户打开另一个实例详情，不在下载页内展开下拉或选择器；
- 游戏页与整合包页**不显示**目标 chip，因为它们创建新实例；
- 没有当前实例时显示 `未选择当前实例`，点击跳转实例页；
- 当前实例损坏时显示 `当前实例不可用`，颜色 `BrushDanger`；安装按钮禁用；
- 不得再显示 `安装到当前实例：` 这段固定前缀。

> 3.2 已把 3.1 的整行只读状态压缩为上述短 chip；3.1 的“不提供下拉”原则继续有效。

### 1.8 各下载类型的目标规则

| 下载类型 | 目标来源 | 是否允许在下载页更换 |
| --- | --- | --- |
| Mod | 当前实例 `mods` | 否 |
| 资源包 | 当前实例 `resourcepacks` | 否 |
| 光影包 | 当前实例 `shaderpacks` | 否 |
| 数据包 | 当前实例的指定存档 `saves/<world>/datapacks` | 只能选择存档，不能换实例 |
| 整合包 | 安装确认框中选择游戏文件夹，创建新实例 | 是，在安装确认框中选择文件夹和实例名 |
| 原版游戏 | `GameVersionInstall` 页面选择游戏文件夹，创建新实例 | 是，在页面内选择文件夹和实例名 |
| 加载器 / OptiFine | `GameVersionInstall` 页面选择游戏文件夹与版本，创建新实例 | 是，在页面内选择文件夹、加载器和 OptiFine |

`SelectedDownloadInstance()` 必须改成：

```csharp
private MinecraftInstance? SelectedDownloadInstance()
{
    var current = _services.InstanceCatalog.ResolveCurrentInstance(_downloadInstances);
    return current is { IsBroken: false } && Directory.Exists(current.Path)
        ? current
        : null;
}
```

禁止再写：

```csharp
_downloadInstances.Where(...).OrderByDescending(IsFavorite).FirstOrDefault()
```

因为那会在当前实例失效时**静默换一个实例安装**，这比报错更危险。

注意区分两个概念：

- 「当前实例」可以是损坏实例，列表和详情页仍显示「当前」徽章；
- 「可用于安装的当前实例」必须同时满足 `!IsBroken` 且 `Directory.Exists(Path)`；不满足时资源安装按钮禁用，不能退回其他实例。

### 1.9 删除、移除与扫描变化

#### 1.9.1 删除当前实例

`DeleteInstanceFromMenuAsync()` 成功删除并 `RefreshAsync()` 后：

1. 再次加载实例列表；
2. 调用 `EnsureCurrentInstanceAsync(instances)`；
3. 如果原 Key 已消失，按 §1.4 回退；
4. 刷新实例页 / 详情页返回列表；
5. 如果删除的正是当前实例，显示 Toast：`当前实例已删除，已切换到「{新实例名}」`；没有剩余实例时显示 `当前实例已删除`。

#### 1.9.2 移除游戏文件夹

`RemoveFolderAsync()` 成功后同样调用 `EnsureCurrentInstanceAsync`。被移除文件夹内的所有实例 Key 都会失效。

#### 1.9.3 文件夹失联 / 版本文件夹改名

- 扫描结果中实例 Key 不存在 → 启动或刷新时按 §1.4 回退；
- 文件夹失联但实例对象仍存在 → 如果磁盘路径不存在，当前实例标记为不可用，不静默切换；
- 文件夹恢复后，原实例会重新出现在扫描结果中，但**不会自动夺回**当前实例；用户重新打开它的详情即可将其设为当前实例。

#### 1.9.4 安装完成

- 安装向导勾选「完成后打开实例」→ 调用 `OpenInstanceDetailsAsync(newInstance)`，该新实例自动成为当前实例；
- 没有勾选 → 新实例出现在列表中，但当前实例不变；
- 不得在安装服务内部直接修改 `CurrentInstanceKey`，选择动作只发生在 UI 的详情入口。

### 1.10 3.1-A 验收

- [ ] 依次打开实例 A、B 详情，再返回实例列表：B 带「当前」徽章，A 没有；
- [ ] 重启启动器：B 仍是当前实例；
- [ ] 打开 B 详情后直接进入 Mod 页签：安装目标显示 B，不是列表第一个或最近启动的实例；
- [ ] 收藏 A 或给 A 写入 `LastLaunchedAt`，当前实例仍是 B；
- [ ] 删除 B：当前实例自动回退到剩余实例之一，无异常，且该选择写入 `library.json`；
- [ ] 打开一个损坏实例详情：它成为当前实例并带「当前」徽章；Mod 页签显示不可用并禁用安装；
- [ ] 移除包含当前实例的游戏文件夹：回退发生，不残留已删除 Key；
- [ ] `library.json` 中不出现绝对路径或显示名称作为当前实例标识；
- [ ] 所有进入详情页的入口都会更新当前实例。

---

## 2. 删除下载页顶部冗余区块（3.1-B）

### 2.1 精确删除范围

以 `MainWindow.xaml.cs` 的 `BuildDownloadsPage()` 为准，删除以下全部内容：

| 顺序 | 当前代码 / 元素 | 处理 |
| --- | --- | --- |
| 1 | `Text("下载与安装", 22, FontWeights.SemiBold, ...)` | 删除 |
| 2 | `Text("从官方目录安装 Minecraft，或从 Modrinth 搜索并安装社区资源。", 13, ...)` | 删除 |
| 3 | `var targetCard = new Grid { ... }` 整块 | 删除 |
| 4 | `_downloadGameFolderPicker` 的创建、配置与添加 | 删除字段和代码 |
| 5 | `_downloadInstancePicker` 的创建、配置与添加 | 删除字段和代码 |
| 6 | `ActionButton("管理游戏文件夹", ...)` | 删除 |
| 7 | `content.Children.Add(Card(targetCard, ...))` | 删除 |
| 8 | `RefreshDownloadTargetPickers()` | 删除方法及所有调用 |
| 9 | `OrderedDownloadInstances()` | 删除方法（当前实例语义已取代它） |
| 10 | `_downloadGameFolderPicker`、`_downloadInstancePicker` 字段 | 删除 |

同时删除下载页底部的队列区块：

| 元素 | 处理 |
| --- | --- |
| `var queueHeading = new DockPanel ...` | 删除 |
| `ActionButton("打开下载日志", ...)` | 从下载页删除，移动到下载任务页 |
| `Text("下载队列", 16, ...)` | 删除 |
| `_downloadQueuePanel` | 从下载页删除，改为下载任务页的列表容器 |
| `RenderDownloadQueue()` 在下载页的调用 | 删除 |
| `DownloadsButton_Click` 跳转下载中心 | 改为打开下载任务页，见第 3、4 章 |

### 2.2 删除后页面结构

```text
应用页头（全局，始终只有一个）：
下载中心
从官方清单下载游戏与社区内容，并将安装过程放进可追踪队列。

页面内容（NewPageContent，顶部 24，左右 32，底部 48）：
┌──────────────────────────────────────────────────────────────┐
│ [游戏] [模组] [整合包] [资源包] [光影包] [数据包]              │
├──────────────────────────────────────────────────────────────┤
│ 筛选 / 搜索 / 结果列表 / 版本列表 / 安装向导                  │
│                                                              │
│ （页面到此结束，不再有下载队列）                              │
└──────────────────────────────────────────────────────────────┘
```

规则：

- 内容区**不得再次出现「下载中心」或「下载与安装」的 H1**；页面标题只由 `PageTitle` 承载；
- 页签栏是页面第一个内容元素，`Margin` 顶部为 0；
- 删除顶部卡片后，页签与页头之间保留 8–12px 呼吸空间，不额外加一张空白卡片；
- 页面底部不再渲染队列，也不保留「下载队列」占位；
- 下载页滚动区域只为下载内容服务，队列有自己的独立页面。

### 2.3 删除后的功能补位

删除两个 ComboBox 后，必须有明确的替代路径，不能把功能删没了。

#### 2.3.1 原版游戏安装

> **3.2 覆盖：** 原版游戏安装不再弹独立确认框，而是点击版本后进入 `GameVersionInstall` 独立页面；文件夹、实例名、加载器、OptiFine 和摘要全部在页内完成。下方旧弹窗字段仅保留其字段语义，页面结构以 `docs/DOWNLOAD_CENTER_32_SPEC.md` §3 为准。

点击「安装原版」或「创建同名实例」时打开 Choco 安装确认弹窗，包含：

- 目标游戏文件夹：ComboBox，显示 `DisplayName` + 路径副标题；
- 实例名称：默认按 3.0 §4.7 的 PCL2 命名规则；
- 版本号、预计下载大小、磁盘空间提示；
- 取消 / 开始安装。

默认目标文件夹规则：

1. 当前实例所在的游戏文件夹（若该文件夹仍可用）；
2. 否则第一个可用的 `InstanceLibrary.Folders`；
3. 没有任何文件夹时，禁用「开始安装」，显示「先去实例页添加游戏文件夹」。

文件夹下拉里的每一项必须是可读选项对象，不能直接绑定 `GameFolder` 后显示类型名：

```csharp
private sealed record FolderOption(Guid Id, string Label, string Path)
{
    public override string ToString() => Label;
}
```

可以用 `DisplayMemberPath = nameof(FolderOption.Label)`，也可以显式 `ItemTemplate`。若现有 `ChocoComboBox` 模板不能正确显示 `DisplayMemberPath`，必须修模板或使用 `ItemTemplate`，不能容忍类型名。

#### 2.3.2 加载器 / OptiFine 安装

> **3.2 覆盖：** 一级「加载器」页签已删除；加载器与 OptiFine 只能在 `GameVersionInstall` 页面内选择。加载器最新版 / 稳定版必须在页内单独置顶并带文字徽章。旧 `EnqueueLoaderInstallAsync()` 弹窗流程不再保留。

`EnqueueLoaderInstallAsync()` 不再读取顶部文件夹下拉。加入队列前弹出同一个安装确认弹窗，只显示：

- 目标游戏文件夹；
- Minecraft 基础版本（已选）；
- 加载器与版本（已选）；
- 预计磁盘占用；
- 取消 / 开始安装。

Fabric / Quilt 的实例名仍由现有服务按命名规则生成；Forge / NeoForge / LiteLoader / OptiFine 的不可用状态继续明确提示。

#### 2.3.3 整合包安装

- 在线整合包和「导入本地整合包」都必须在安装确认弹窗里选择目标游戏文件夹；
- 实例名默认取整合包名称 + 版本，允许修改；
- 默认文件夹规则同 §2.3.1；
- 不允许退回 `SelectedGameFolder()?.First()` 这种静默选择；
- 不得显示「安装到当前实例」；整合包始终创建新实例。

#### 2.3.4 Mod / 资源包 / 光影包 / 数据包

- 目标固定为当前实例；
- 不弹文件夹选择；
- 安装确认弹窗只显示目标实例、目标路径、文件名、版本、依赖和覆盖提示；
- 没有当前实例时，不打开确认弹窗，直接在结果区显示空状态与「去实例页」。

### 2.4 旧辅助方法的替换

| 旧方法 | 新做法 |
| --- | --- |
| `SelectedGameFolder()` 读取 `_downloadGameFolderPicker` | 改为 `DefaultGameFolder()`：当前实例的文件夹 → 第一个可用文件夹 → null |
| `SelectedDownloadInstance()` 读取 `_downloadInstancePicker` | 改为解析当前实例，不静默回退 |
| `LoadDownloadTargetsAsync()` 加载下拉并渲染队列 | 改为 `RefreshDownloadContextAsync()`：加载实例列表，调用 `EnsureCurrentInstanceAsync` 补齐 / 校正当前实例，更新只读目标状态；不碰队列 |
| `RefreshDownloadTargetPickers()` | 删除 |
| `OrderedDownloadInstances()` | 删除 |
| `RenderDownloadQueue()` | 改名并迁移为下载任务页专用，见第 4 章 |

`DefaultGameFolder()` 只用于版本清单读取和安装弹窗的初始值，**不能**被当作安装目标直接使用。真正安装前必须在弹窗里让用户确认。

### 2.5 文案与禁止项

删除的文案不得以任何形式重新出现：

- `下载与安装`
- `从官方目录安装 Minecraft，或从 Modrinth 搜索并安装社区资源。`
- `管理游戏文件夹`（下载页内）
- `ChocoMinecraftLauncher.Models.GameFolder`
- `MinecraftInstance ( FolderId = ... )`

新增文案统一：

| 场景 | 文案 |
| --- | --- |
| 目标实例 chip | `目标：{name}` |
| 无当前实例 | `未选择当前实例` |
| 当前实例损坏 | `当前实例不可用` |
| 游戏安装页标题 | `安装游戏` |
| 整合包安装弹窗标题 | `安装整合包` |

### 2.6 3.1-B 验收

- [ ] 下载页从页头下方直接开始页签，没有第二个标题或说明；
- [ ] 页面内没有任何游戏文件夹 ComboBox、实例 ComboBox 或「管理游戏文件夹」按钮；
- [ ] 页面底部没有「下载队列」「打开下载日志」或空队列卡片；
- [ ] 没有任何 UI 文本显示 .NET 类型名或记录 `ToString()`；
- [ ] 点击「安装原版」能在安装弹窗中选择游戏文件夹和实例名；
- [ ] 点击加载器安装能在弹窗中选择游戏文件夹；
- [ ] 导入本地整合包能选择游戏文件夹，不再依赖已删除的下拉；
- [ ] 没有游戏文件夹时，安装按钮禁用并给出可执行提示；
- [ ] 下载页页签仍能正常切换，版本列表和社区搜索不回归。

---

## 3. 标题栏全局下载任务按钮（3.1-C）

### 3.1 唯一入口

截图中红箭头指向的是**标题栏右侧的 ↓ 按钮**。同时内容区页头右侧还存在第二个 ↓ 按钮，这是重复入口，必须删除。

最终只保留：

- `MainWindow.xaml` 标题栏 `Grid.Column="2"` 的下载任务按钮；
- 内容区页头 `Grid.Column="3"` 的下载按钮及其 44px 列定义整体删除；
- 内容区页头的列定义从 `Auto / * / 216 / 44 / 44` 改为 `Auto / * / 216 / 44`，头像列从 `Grid.Column="4"` 改为 `Grid.Column="3"`，不留下空列。

标题栏按钮命名：

```xml
<Button x:Name="DownloadTasksButton"
        Grid.Column="2"
        Style="{StaticResource WindowButton}"
        ToolTip="下载任务"
        Click="DownloadTasksButton_Click"
        shell:WindowChrome.IsHitTestVisibleInChrome="True">
    <Grid Width="24" Height="24">
        <Path x:Name="DownloadTasksIcon"
              Data="M12 3V15M7 10L12 15L17 10M5 18V21H19V18"
              Stroke="{Binding Foreground, RelativeSource={RelativeSource AncestorType=Button}}"
              StrokeThickness="1.75"
              StrokeStartLineCap="Round"
              StrokeEndLineCap="Round"
              StrokeLineJoin="Round"
              RenderTransformOrigin="0.5,0.5" />
        <Border x:Name="DownloadTasksBadge"
                Visibility="Collapsed"
                HorizontalAlignment="Right"
                VerticalAlignment="Top"
                MinWidth="14"
                Height="14"
                Padding="3,0"
                CornerRadius="7"
                Background="{StaticResource BrushOrange500}">
            <TextBlock x:Name="DownloadTasksBadgeText"
                       FontSize="9"
                       FontWeight="Bold"
                       Foreground="{StaticResource BrushCocoa900}"
                       HorizontalAlignment="Center"
                       VerticalAlignment="Center" />
        </Border>
    </Grid>
</Button>
```

实现时可以把按钮内容包成单独的 `ControlTemplate` 或用户控件，但必须保留：

- 46 × 40 的 `WindowButton` 命中区域；
- 18–20px 的图标；
- 右上角 14px 状态角标；
- 标题栏深色背景上的可读对比度；
- `WindowChrome.IsHitTestVisibleInChrome="True"`，否则按钮会被拖拽区吞掉点击。

### 3.2 按钮状态机

先定义两个集合，所有 UI 和动画都只依赖它们：

```csharp
private static readonly DownloadTaskState[] BusyStates =
[
    DownloadTaskState.Queued,
    DownloadTaskState.Resolving,
    DownloadTaskState.Downloading,
    DownloadTaskState.Verifying,
    DownloadTaskState.Extracting,
    DownloadTaskState.Installing,
    DownloadTaskState.Committing
];

private static readonly DownloadTaskState[] PausedStates = [DownloadTaskState.Paused];
private static readonly DownloadTaskState[] FailedStates = [DownloadTaskState.Failed];
```

按钮状态按优先级判定：

| 优先级 | 状态 | 条件 | 角标 | 图标 | 动画 |
| --- | --- | --- | --- | --- | --- |
| 1 | 进行中 Busy | `BusyStates` 数量 > 0 | 橙色圆点 + 进行中任务数 | `BrushOrange300` | 播放 |
| 2 | 有失败 Failed | 无进行中，且 `Failed` 数量 > 0 | 危险色圆点 + `!` | `BrushDangerSoft` | 停止 |
| 3 | 已暂停 Paused | 无进行中、无失败，且 `Paused` 数量 > 0 | 奶油色圆点 + 暂停数 | `BrushCream100` | 停止 |
| 4 | 空闲 Idle | 其余情况 | 隐藏 | `BrushSidebarText` | 停止 |
| 过渡 | 刚刚全部完成 | 从 Busy 变为 Idle 的 2.4 秒内 | 隐藏，或短暂显示对勾 | `BrushSuccess` | 停止 |

补充规则：

- `Completed`、`Canceled` 不计入角标任务数；
- 角标数超过 99 显示 `99+`；
- 暂停任务不是「正在下载」，所以按钮必须停止动画；
- 失败任务没有自动重试，按钮不能继续晃动制造「还在下载」的假象；
- 仅排队（Queued）也算进行中，因为队列正在处理它；
- 应用启动时如果队列为空，按钮从 Idle 开始。

### 3.3 动画规范

动画只表达「任务正在推进」，不能变成永久装饰。

#### 3.3.1 进行中

- 对 ↓ 图标施加 `TranslateTransform`；
- Y 轴：`0 → 1.5px → 0`；
- 时长 1100ms；
- `QuadraticEase`，`EasingMode=EaseInOut`；
- `RepeatBehavior="Forever"`；
- 角标可选做 1.0 → 1.06 → 1.0 的轻微缩放，但不得改变布局尺寸；
- 鼠标悬停不重启动画，只叠加现有 `WindowButton` hover 背景。

#### 3.3.2 停止

- 当状态离开 Busy，立即 `BeginAnimation(..., null)` 或 `RemoveStoryboard`；
- 同时把 `TranslateTransform.Y` 重置为 0，`ScaleTransform` 重置为 1；
- 不能只把动画 `Pause()` 留着，因为暂停的 Storyboard 仍在占用渲染资源；
- 动画不能因为每次 `Changed` 事件都重新 `Begin()`，否则图标会抖动并持续占用 CPU。

#### 3.3.3 减少动态效果

尊重系统设置：

```csharp
var animationsEnabled = SystemParameters.ClientAreaAnimation;
```

- 关闭时：不创建 Storyboard，只更新角标和颜色；
- 这不影响任务执行和按钮点击；
- 不使用闪烁、旋转全屏或高对比频闪。

### 3.4 Tooltip、可访问性与键盘

动态 Tooltip：

| 状态 | Tooltip |
| --- | --- |
| Idle | `下载任务` |
| Busy | `下载任务 · {n} 个进行中` |
| Failed | `下载任务 · {n} 个任务失败` |
| Paused | `下载任务 · {n} 个任务已暂停` |
| 全部完成过渡 | `下载任务 · 全部完成` |

可访问性：

- `AutomationProperties.Name` 随状态更新，例如 `下载任务，2 个进行中`；
- `AutomationProperties.HelpText` 说明点击进入独立页面；
- 角标不是唯一信息载体，颜色之外必须有数字或 `!`；
- 按钮可通过 Tab 聚焦，有可见焦点框；
- Enter / Space 可激活；
- 标题栏其他窗口按钮的顺序保持不变：下载任务 / 最小化 / 最大化 / 关闭。

### 3.5 点击行为

```csharp
private async void DownloadTasksButton_Click(object sender, RoutedEventArgs e)
{
    if (_currentPage == LauncherPage.DownloadTasks) return;
    await OpenDownloadTasksPageAsync();
}
```

规则：

- 从任何页面点击都进入下载任务页；
- 已经在下载任务页时再次点击不重复入栈、不重新构建页面；
- 进入前记录来源页快照，见第 5 章；
- 按钮不直接跳转下载中心；
- 下载中心仍由左侧导航「下载」进入。

### 3.6 3.1-C 按钮验收

- [ ] 标题栏只有一个 ↓ 按钮，内容区页头没有第二个 ↓；
- [ ] 无任务时按钮静止、无角标；
- [ ] 有任务时按钮播放轻量上下位移动画；
- [ ] 暂停全部任务后动画停止；
- [ ] 失败后动画停止并显示危险色 `!`；
- [ ] 全部完成后 2.4 秒内显示完成态，然后回到静止；
- [ ] 动画不会因为进度事件重复重启动；
- [ ] 系统关闭动画时按钮完全静止；
- [ ] 点击按钮进入下载任务页，而不是下载中心；
- [ ] 在下载任务页再次点击按钮无副作用；
- [ ] 1024×640 和 150% 缩放下角标不裁切。

---

## 4. 独立「下载任务」页（3.1-C）

### 4.1 页面定位

新增页面枚举：

```csharp
private enum LauncherPage
{
    Home,
    Instances,
    InstanceDetails,
    Downloads,
    DownloadTasks,
    Accounts,
    Settings,
    Ai
}
```

`DownloadTasks` 是内容区的完整独立页面，不是抽屉、不是弹窗、不是悬浮卡片。

- 左侧导航仍然可见；
- 左侧导航在下载任务页不高亮任何一项（它不是「下载中心」的子页签）；
- 页面标题由全局页头显示：
  - `PageTitle.Text = "下载任务"`
  - `PageSubtitle.Text = "下载在后台继续；离开此页不会中断任务。"`
- 内容区不再重复 H1「下载任务」；
- 页面顶部有「← 返回」按钮；
- Esc 等同返回，前提是当前没有打开确认弹窗；
- 点击左侧任意导航离开时，正常导航并丢弃返回快照。

### 4.2 页面布局

```text
应用页头：下载任务 / 下载在后台继续；离开此页不会中断任务。

内容区：
┌────────────────────────────────────────────────────────────────────┐
│ [← 返回]                         [全部暂停] [全部继续] [打开日志] │
├────────────────────────────────────────────────────────────────────┤
│ 总览卡片                                                           │
│ 2 个进行中 · 1 个等待 · 12.4 MiB/s · 剩余约 03:12                  │
│ [████████████████████░░░░░░░░] 62%                                 │
├────────────────────────────────────────────────────────────────────┤
│ [全部 5] [进行中 2] [已暂停 1] [失败 1] [已完成 1]                 │
├────────────────────────────────────────────────────────────────────┤
│ 任务卡片                                                           │
│ 任务卡片                                                           │
│ ...                                                                │
├────────────────────────────────────────────────────────────────────┤
│ [清除已完成]                                                       │
└────────────────────────────────────────────────────────────────────┘
```

尺寸：

- 使用 `NewPageContent()` 的 32 / 24 / 32 / 48 边距；
- 总览卡片 `Card(..., new Thickness(16))`，圆角沿用 `RadiusLarge`；
- 任务卡片间距 8；
- 任务卡片内边距 14–16；
- 筛选行高 32–36；
- 内容最大宽度跟随主内容区，不额外居中成窄栏。

### 4.3 总览卡片

显示内容：

- 进行中任务数、排队任务数；
- 总下载速度（仅统计有 `BytesPerSecond` 的任务）；
- 所有进行中任务的总进度：`sum(BytesReceived) / sum(TotalBytes)`；
- 总进度无法计算（没有任何 `TotalBytes`）时显示不确定进度条，而不是假装 0%；
- 全部完成 / 空队列时显示「没有进行中的任务」；
- 失败任务数用危险色单独显示。

总进度不把 `Completed` 任务算进分母，也不把 `Failed` 的未知大小算进去。

### 4.4 筛选页签

固定 5 个筛选：

| 筛选 | 包含状态 |
| --- | --- |
| 全部 | 所有任务 |
| 进行中 | BusyStates |
| 已暂停 | Paused |
| 失败 | Failed |
| 已完成 | Completed + Canceled |

规则：

- 每个筛选显示数量；
- 默认选中「全部」；
- 空筛选显示对应空状态，不把筛选器隐藏；
- 筛选状态只在本次页面生命周期内保存，不写入设置。

### 4.5 任务行

每行结构：

```text
┌────────────────────────────────────────────────────────────────────┐
│ [类型图标]  任务标题                                    [状态徽章] │
│             阶段 · 已下载 34.2 MiB / 120.0 MiB · 3.1 MiB/s · 00:28 │
│             [████████████████░░░░░░░░░░░░] 28%                     │
│             来源：官方 / 镜像 / 缓存                               │
│             失败原因（仅失败时，危险色，可复制）                    │
│             [暂停] [取消] [重试] [删除任务]                        │
└────────────────────────────────────────────────────────────────────┘
```

必须保留 3.0 已有的队列功能：

- 标题；
- 状态：排队中 / 解析中 / 下载中 / 校验中 / 解压中 / 安装中 / 提交中 / 已暂停 / 已完成 / 失败 / 已取消；
- 来源：官方 / 镜像 / 缓存，未知时省略；
- 已下载 / 总大小；
- 速度；
- 剩余时间；
- 错误原因；
- 暂停 / 继续 / 取消 / 重试 / 删除任务；
- 打开下载日志；
- 退出启动器时仍有任务的确认；
- 队列为空的状态。

操作显示规则：

| 状态 | 操作 |
| --- | --- |
| Queued / Resolving / Downloading | 暂停、取消 |
| Verifying / Extracting / Installing / Committing | 只显示取消；点击取消时二次确认「取消安装并回滚？」 |
| Paused | 继续、取消 |
| Failed | 重试、删除任务、复制错误 |
| Canceled | 重试、删除任务 |
| Completed | 删除任务 |

`Pause()` 服务层目前对所有非终态都返回 true。3.1 要求 UI 在 `Verifying` 之后不显示暂停；服务层最好也拒绝这些状态的暂停请求，避免其他入口绕过。

### 4.6 稳定排序

当前 `DownloadQueue.Tasks` 按 `UpdatedAt` 倒序排列，任务下载时每次进度更新都会跳到最上面，页面会抖动。3.1 必须修复。

模型增加不变的时间戳：

```csharp
public sealed record DownloadTaskSnapshot(
    Guid Id,
    string Title,
    DownloadTaskState State,
    long BytesReceived,
    long? TotalBytes,
    string? Source,
    string? Error,
    DateTimeOffset UpdatedAt,
    double BytesPerSecond = 0,
    TimeSpan? EstimatedRemaining = null,
    DateTimeOffset CreatedAt = default);
```

- `Enqueue` 时写入 `CreatedAt = DateTimeOffset.Now`；
- `Retry` 保留原 `CreatedAt`（同一个任务）；
- 渲染顺序：分组顺序 `进行中 → 已暂停 → 失败 → 已完成/已取消`，同组内按 `CreatedAt` 升序；
- 任务状态变化时可以换组，但在同组内绝不因进度更新而跳动；
- 排序逻辑放在 UI 层或队列层的 `Tasks` 属性中，只保留一处。

### 4.7 空状态与错误

#### 4.7.1 无任务

- 图标：现有 Choco 像素标记；
- 标题：`还没有下载任务`；
- 说明：`从下载中心安装游戏、加载器或社区资源，任务会出现在这里。`；
- 主按钮：`去下载中心`，点击进入 `LauncherPage.Downloads`，并清除返回快照。

#### 4.7.2 筛选为空

- 标题：`这个分类里没有任务`；
- 说明：`切换到「全部」查看其他任务。`；
- 不显示「去下载中心」大按钮。

#### 4.7.3 任务失败

- 单行错误摘要，最多两行，超出省略；
- 展开按钮显示完整错误；
- `复制错误` 复制 `任务标题 + 异常消息`；
- 日志入口始终在页头，不在每行重复。

### 4.8 批量操作

- `全部暂停`：仅暂停处于 Queued / Resolving / Downloading 的任务；跳过校验、解压、安装、提交阶段；
- `全部继续`：恢复所有 Paused 任务；
- `清除已完成`：删除所有 Completed / Canceled 任务；若数量 > 0，弹 Choco 二次确认，文案 `清除 {n} 个已完成任务？这只会移除列表记录，不会删除已安装文件。`；
- 按钮根据当前数据启用 / 禁用；
- 批量操作不阻塞 UI，不逐条弹 Toast；完成后只显示一次汇总 Toast。

### 4.9 刷新与性能

- `DownloadQueue.Changed` 只保留**一个**全局订阅，位置在 `MainWindow` 构造或 `Loaded`；
- 删除 `NavigateAsync()` 中「仅当 page == Downloads 才订阅」的逻辑；
- 队列变化时：
  1. 始终刷新标题栏按钮；
  2. 只有 `_currentPage == DownloadTasks` 且页面已构建时才刷新任务列表；
  3. 不在下载任务页时只设置 `_downloadTasksDirty = true`；
- UI 更新节流 100ms；服务层已经按 100ms 左右触发进度，UI 再用 `DispatcherTimer` 合并连续事件；
- 不重建整个 `PageHost.Content`，只更新总览文本、进度条和任务行；
- 任务行数量大时考虑 `ItemsControl` + `VirtualizingStackPanel`，但本轮不强制；不得在每次进度事件里重新创建所有按钮。

### 4.10 日志

`打开日志` 按钮：

- 路径：`<CML>\CMLConfig\logs\downloads.log`（3.5 起；旧 `%LOCALAPPDATA%\ChocoMinecraftLauncher\logs\downloads.log` 只读保留）；
- 文件不存在时创建空文件；
- 用系统默认程序打开（当前实现使用 notepad 可接受）；
- 失败时 Toast：`无法打开下载日志：{reason}`；
- 日志按钮只在下载任务页出现，下载中心不再出现。

### 4.11 3.1-C 页面验收

- [ ] 下载任务页是独立页面，不是抽屉或悬浮层；
- [ ] 左侧导航不高亮「下载」，但页面标题是「下载任务」；
- [ ] 页头有返回按钮，Esc 可返回；
- [ ] 总览显示数量、速度、总进度；
- [ ] 任务行显示状态、大小、速度、剩余时间、来源和错误；
- [ ] 暂停 / 继续 / 取消 / 重试 / 删除全部可用；
- [ ] 校验、解压、安装、提交阶段不显示暂停；
- [ ] 全部暂停、全部继续、清除已完成可用；
- [ ] 任务下载时行顺序稳定，不因进度更新跳动；
- [ ] 空队列有「去下载中心」；
- [ ] 日志按钮能打开 `downloads.log`；
- [ ] 下载页底部不再出现队列。

---

## 5. 进入与返回：页面状态恢复（3.1-C）

### 5.1 原则

> 下载任务页是「从当前页面临时进入的全局任务页」。退出时必须回到进入前的页面，而不是固定回下载中心。

必须恢复：

1. 来源页面类型；
2. 如果来源是实例详情，恢复同一个实例；
3. 如果来源是下载中心，恢复原页签（游戏 / 模组 / 整合包 / 资源包 / 光影包 / 数据包）；
4. 来源页滚动位置；
5. 实例详情的当前页签（概览 / 设置）在可行时恢复；
6. 如果来源是 `GameVersionInstall`，恢复同一个 Minecraft 版本、加载器、加载器版本、OptiFine 选择和实例名草稿；
7. 如果来源是 `CommunityProjectDetails`，恢复同一个社区项目及来源页签；
8. 左侧导航高亮与页面标题。

### 5.2 返回快照模型

```csharp
private sealed record PageReturnState(
    LauncherPage Page,
    string? InstanceKey,
    string? DownloadTab,
    int? InstanceDetailTabIndex,
    double ScrollOffset);

private PageReturnState? _downloadTasksReturnState;
```

说明：

- `Page` 使用 `LauncherPage`，其中 `InstanceDetails` 是新增枚举值；
- `InstanceKey` 只在 `Page == InstanceDetails` 时有值；
- `DownloadTab` 只在 `Page == Downloads` 时有值；
- `ScrollOffset` 在进入下载任务页前从 `PageHost.Content as ScrollViewer` 读取；
- 快照只在进入下载任务页时写入一次，进度事件、任务完成、按钮刷新都不能覆盖它；
- 快照只保留一层，不需要完整前进 / 后退历史。

### 5.3 进入流程

```csharp
private async Task OpenDownloadTasksPageAsync()
{
    if (_currentPage == LauncherPage.DownloadTasks) return;

    _downloadTasksReturnState = new PageReturnState(
        _currentPage,
        _currentPage == LauncherPage.InstanceDetails ? _instanceDetailKey : null,
        _currentPage == LauncherPage.Downloads ? _downloadActiveTab : null,
        _currentPage == LauncherPage.InstanceDetails ? _instanceDetailTabIndex : null,
        GetCurrentScrollOffset());

    await NavigateAsync(LauncherPage.DownloadTasks, clearDownloadTasksReturn: false);
}
```

`NavigateAsync` 增加可选参数：

```csharp
private async Task NavigateAsync(
    LauncherPage page,
    bool clearDownloadTasksReturn = true)
```

- 普通页面跳转使用默认 `true`，进入前清空快照；
- `OpenDownloadTasksPageAsync` 必须传 `false`，否则刚写好的快照会被自己的导航清掉；
- `ReturnFromDownloadTasksAsync` 先消费快照，再调用普通导航或恢复方法；
- `NavigateAsync(DownloadTasks)` 只构建空任务页骨架，随后由 `RefreshDownloadTasksPage()` 填充，不能重新读取或覆盖返回快照。

### 5.4 返回流程

```csharp
private async Task ReturnFromDownloadTasksAsync()
{
    var state = _downloadTasksReturnState;
    _downloadTasksReturnState = null;

    if (state is null)
    {
        await NavigateAsync(LauncherPage.Downloads);
        return;
    }

    switch (state.Page)
    {
        case LauncherPage.InstanceDetails:
            await RestoreInstanceDetailsAsync(state.InstanceKey, state.InstanceDetailTabIndex, state.ScrollOffset);
            break;
        case LauncherPage.Downloads:
            _downloadActiveTab = state.DownloadTab ?? "游戏";
            await NavigateAsync(LauncherPage.Downloads);
            RestoreScrollOffsetAfterLoad(state.ScrollOffset);
            break;
        default:
            await NavigateAsync(state.Page);
            RestoreScrollOffsetAfterLoad(state.ScrollOffset);
            break;
    }
}
```

关键点：

- `ReturnFromDownloadTasksAsync` 是唯一允许保留快照的导航路径；
- 普通 `NavigateAsync`（左侧导航、页面内按钮、`去下载中心`）一律清除 `_downloadTasksReturnState`；
- 来源实例已被删除时，回退到实例列表并 Toast：`原实例已不存在，已返回实例列表`；
- 恢复滚动位置必须在内容 `Loaded` 或 `Dispatcher.BeginInvoke(DispatcherPriority.Loaded)` 后执行，否则 `ScrollViewer` 还没有测量出可滚动高度；
- 下载页签恢复必须等待该页签的异步加载完成后再设置滚动偏移，不能先滚到空内容。

### 5.5 下载页签状态

当前 `BuildDownloadsPage()` 无条件执行 `_ = ShowDownloadTabAsync("游戏")`，导致任何返回都会重置到「游戏」。必须改成：

```csharp
private string _downloadActiveTab = "游戏";
```

规则：

- 用户点击页签时先更新 `_downloadActiveTab`，再加载内容；
- 进入下载任务页时快照保存该值；
- 返回时用保存值调用 `ShowDownloadTabAsync(savedTab)`；
- 正常从左侧导航离开再回来，默认仍保留上次页签（会话内）；
- 若保存的页签已不存在，回退「游戏」；
- 页签加载要有取消 / 过期响应保护，避免快速切换时旧请求覆盖新页签。

### 5.6 实例详情状态

- 新增 `_instanceDetailKey` 字段，在 `OpenInstanceDetailsAsync` 中写入；
- 新增 `_instanceDetailTabIndex` 字段，在详情页 `TabControl.SelectionChanged` 时更新；
- 详情页的「← 返回实例」按钮必须同时把 `_currentPage` 改回 `LauncherPage.Instances`、清空 `_instanceDetailKey` 和 `_instanceDetailTabIndex`，否则返回快照会把列表误判成详情页；
- 返回详情时按 Key 从最新扫描结果中找实例并重新构建；
- 如果实例还在，选中原页签，恢复滚动；
- 如果实例已不存在，回实例列表；
- 不依赖 `_currentPage == Instances` 判断「是不是详情页」，列表和详情都可能是 Instances；使用 `LauncherPage.InstanceDetails` 明确区分；
- 普通 `NavigateAsync(page)` 进入任何非详情页时，都要清空 `_instanceDetailKey` 与 `_instanceDetailTabIndex`，避免陈旧 Key 污染返回快照。

### 5.7 导航规则汇总

| 动作 | 当前页 | 结果 | 返回快照 |
| --- | --- | --- | --- |
| 点击标题栏下载按钮 | 任意非任务页 | 打开下载任务页 | 记录 |
| 点击标题栏下载按钮 | 下载任务页 | 无操作 | 保留 |
| 点击「← 返回」 | 下载任务页 | 回来源页 | 消费并清空 |
| 按 Esc | 下载任务页且无弹窗 | 回来源页 | 消费并清空 |
| 点击左侧导航 | 下载任务页 | 正常去目标页 | 清空 |
| 点击「去下载中心」空状态 | 下载任务页 | 去下载中心 | 清空 |
| 点击左侧导航 | 任意普通页 | 正常导航 | 清空 |
| 进入实例详情 | 任意普通页 | 更新当前实例并进入详情 | 不变 |

### 5.8 返回状态验收

- [ ] 从设置页进入任务页，返回后仍是设置页，滚动位置不变；
- [ ] 从下载中心「模组」页签进入任务页，返回后仍是「模组」，不是「游戏」；
- [ ] 从下载中心滚到版本列表中部进入任务页，返回后滚动位置基本一致；
- [ ] 从实例详情进入任务页，返回后是同一个实例的详情，原页签不变；
- [ ] 实例在任务页期间被删除，返回时回实例列表并提示，不崩溃；
- [ ] 在任务页点左侧导航，之后不会错误地回到旧页面；
- [ ] 在任务页按 Esc 能返回；有确认弹窗时 Esc 只关闭弹窗；
- [ ] 任务进度更新不会重置返回快照或当前页签。

---

## 6. 视觉规范

### 6.1 复用已有 Tokens

不得新增颜色。使用：

| 用途 | Token |
| --- | --- |
| 页面背景 | `BrushCream100` |
| 卡片背景 | `BrushCream50` |
| 卡片边框 | `BrushCream300` |
| 主文字 | `BrushTextPrimary`（Cocoa900） |
| 次文字 | `BrushTextSecondary`（Cocoa500） |
| 弱文字 | `BrushTextTertiary`（Cocoa400） |
| 主强调 | `BrushOrange500` |
| 浅橙背景 | `BrushOrange100` / `BrushOrange200` |
| 危险 | `BrushDanger` / `BrushDangerSoft` |
| 标题栏图标 | `BrushSidebarText` / `BrushOrange300` |

### 6.2 标题栏按钮

| 属性 | 值 |
| --- | --- |
| 命中区域 | 46 × 40 |
| 图标 | 18 × 18，1.75px 描边，圆角线帽 |
| 角标 | 14px 高，最小 14px 宽，圆角 7，9px 粗体 |
| 角标偏移 | 右上角，距图标边缘 1–2px |
| hover | 沿用 `WindowButton` 的 `BrushSidebarHover` |
| 焦点 | 1px `BrushOrange300` 外框或等效可见焦点 |
| 禁用 | 不适用；按钮始终可点 |

### 6.3 下载任务页

- 总览卡片：`Card(..., new Thickness(16))`，背景 `BrushCream50`，边框 `BrushCream300`；
- 总进度条：6px 高，轨道 `BrushCream200`，进度 `BrushOrange500`；
- 任务卡片：背景 `BrushCream50`，边框 `BrushCream300`，hover 边框 `BrushOrange400`；
- 状态徽章：
  - 进行中：`BrushOrange200` 背景 / `BrushOrange700` 文字；
  - 已完成：`BrushCream200` 背景 / `BrushSuccess` 文字；
  - 失败：`BrushDangerSoft` 背景 / `BrushDanger` 文字；
  - 暂停 / 排队：`BrushCream200` 背景 / `BrushCocoa600` 文字；
- 主操作按钮 `PrimaryButton`，次操作 `SecondaryButton`，取消安装使用 `DangerButton` 或危险色描边；
- 不使用系统原生进度条、原生按钮或蓝色焦点。

### 6.4 文案语气

- 直接说明状态和下一步；
- 不使用「下载成功」描述未校验的文件；
- 不使用「安装成功」描述未提交的草稿；
- 不做人格化拟声词；
- 「当前实例」术语固定，不混用「活动实例」「选中实例」「默认实例」。

### 6.5 响应式与缩放

- 1024 × 640 下任务页不横向滚动；
- 总览卡片在窄宽度下允许状态文本换行；
- 任务行操作按钮可换到第二行，不能挤压标题到不可读；
- 150% / 200% 缩放时角标不裁切、按钮焦点框不被标题栏裁切；
- 长实例名、长文件名使用 `TextTrimming.CharacterEllipsis`，Tooltip 显示全名。

---

## 7. 代码落点与实施顺序

### 7.1 文件级改动清单

| 文件 | 改动 |
| --- | --- |
| `Models/InstanceModels.cs` | `InstanceLibrary.SchemaVersion = 3`；新增 `CurrentInstanceKey` |
| `Services/JsonInstanceLibraryStore.cs` | Normalize 写入 schema 3；保留旧字段；缺失 Key 视为 null |
| `Services/InstanceCatalog.cs` | 新增 `SetCurrentInstanceAsync`、`ResolveCurrentInstance`、`EnsureCurrentInstanceAsync`；删除或停止使用旧的排序选择逻辑 |
| `Models/DownloadModels.cs` | `DownloadTaskSnapshot` 增加 `CreatedAt` |
| `Services/DownloadQueue.cs` | 入队写 `CreatedAt`；重试保留；排序稳定 |
| `MainWindow.xaml` | 标题栏下载按钮命名与模板；删除内容区页头下载按钮及空列 |
| `MainWindow.xaml.cs` | 页面枚举、字段、导航、当前实例、删除顶部区块、下载任务页、全局订阅、返回快照 |

### 7.2 `MainWindow.xaml.cs` 的具体方法

| 方法 / 区域 | 处理 |
| --- | --- |
| `LauncherPage` | 增加 `InstanceDetails`、`DownloadTasks` |
| 字段区 | 删除两个 Picker 字段；增加 `_downloadActiveTab`、`_instanceDetailKey`、`_instanceDetailTabIndex`、`_downloadTasksReturnState`、`_downloadTasksDirty` |
| `MainWindow()` | 全局订阅 `DownloadQueue.Changed`；`Closed` 取消订阅；初始化按钮状态 |
| `NavigateAsync()` | `DownloadTasks` 分支；不再仅在 Downloads 订阅队列；普通导航清空返回快照 |
| `LoadDownloadTargetsAsync()` | 改为 `RefreshDownloadContextAsync()`，不刷新 Picker、不渲染队列 |
| `BuildDownloadsPage()` | 删除顶部标题、说明、targetCard、底部队列；页签是第一个元素；不再 fire-and-forget 默认页签 |
| `RefreshDownloadTargetPickers()` | 删除 |
| `OrderedDownloadInstances()` | 删除 |
| `SelectedGameFolder()` | 改为默认文件夹解析，仅用于初始化安装弹窗 |
| `SelectedDownloadInstance()` | 使用当前实例，禁止隐式回退 |
| `ShowDownloadTabAsync()` | 更新 `_downloadActiveTab`；加载前清理旧内容；防过期响应 |
| `DownloadQueueChanged()` | 刷新按钮 + 按需刷新任务页，不调用已删除的下载页队列 |
| `RenderDownloadQueue()` | 迁移为下载任务页的 `RenderDownloadTaskRows()` |
| `OpenInstanceDetails()` | 改为 `OpenInstanceDetailsAsync()`，写入当前实例和详情 Key |
| `DeleteInstanceFromMenuAsync()` | 删除后调用 `EnsureCurrentInstanceAsync` |
| `RemoveFolderAsync()` 调用点 | 移除后调用 `EnsureCurrentInstanceAsync` |
| `SetSelectedNavigation()` | `InstanceDetails` 高亮实例；`DownloadTasks` 不高亮任何导航 |
| `SetPageHeading()` | 增加 `DownloadTasks` 标题与副标题 |
| `DownloadsButton_Click()` | 改为 `DownloadTasksButton_Click()`，进入任务页，不再进入下载中心 |

### 7.3 建议实施顺序

**第一阶段：当前实例**

1. 模型 schema 3 + 持久化；
2. `InstanceCatalog` 三个 API；
3. `OpenInstanceDetailsAsync` 统一入口；
4. 列表 / 详情 / 下载页状态标记；
5. 删除、移除文件夹后的回退；
6. 验收 3.1-A。

**第二阶段：删除顶部区块**

1. 删除标题、说明、targetCard、两个 Picker 和按钮；
2. 删除 Picker 字段、刷新方法、排序方法；
3. 实现安装确认弹窗的文件夹选择；
4. 修正 `SelectedGameFolder`、`SelectedDownloadInstance`；
5. 验收 3.1-B。

**第三阶段：标题栏按钮**

1. 统一为标题栏唯一按钮；
2. 删除内容区按钮和列；
3. 状态机、角标、Tooltip、动画；
4. 全局订阅；
5. 验收按钮状态与动画。

**第四阶段：独立任务页**

1. 页面枚举、标题、导航；
2. 总览、筛选、任务行、操作；
3. 稳定排序；
4. 日志、空状态、批量操作；
5. 验收 3.1-C 页面。

**第五阶段：返回状态**

1. 快照模型；
2. 进入 / 返回流程；
3. 下载页签和滚动恢复；
4. 详情页 Key / 页签 / 滚动恢复；
5. 全量手工回归。

### 7.4 必做回归

- 下载中心 6 个页签（游戏 / 模组 / 整合包 / 资源包 / 光影包 / 数据包）都能打开；
- Mojang 版本列表仍能加载，安装原版仍进入队列；
- Modrinth 搜索、详情、仅下载、安装仍可用；
- 本地整合包导入可用；
- 数据包仍要求选择存档；
- 退出启动器时仍有活动任务的确认；
- 实例列表排序、收藏、右键菜单、删除、详情页页签不回归；
- `library.json` 备份与旧 schema 读取不回归。

---

## 8. 完整手工验收脚本

按顺序执行，全部通过才算 3.1 完成。

1. 启动器，实例页依次打开实例 A、B 的详情；
2. 返回列表，确认 B 显示「当前」徽章，A 不显示；
3. 关闭并重开启动器，确认 B 仍是当前实例；
4. 打开 A 的收藏，回到列表，确认当前仍是 B；
5. 打开 B 详情，切到「设置」页签，再点标题栏下载按钮；
6. 确认进入「下载任务」独立页面，左侧「下载」不高亮；
7. 点「← 返回」，确认回到 B 详情且仍在「设置」页签；
8. 返回实例列表，进入下载中心；
9. 确认页面顶部没有「下载与安装」、说明文字、两个 ComboBox 或「管理游戏文件夹」；
10. 切到「模组」页签，确认只读目标行显示 B；
11. 安装一个 Mod，确认队列出现在下载任务页，下载页底部没有队列；
12. 观察标题栏按钮有动画；暂停任务后动画立即停止；
13. 继续任务，动画恢复；任务完成或失败后动画停止；
14. 在下载中心「光影包」页签滚到中部，点标题栏按钮，再返回，确认仍在「光影包」且滚动位置基本一致；
15. 从设置页点标题栏按钮，再返回，确认回到设置页；
16. 在下载任务页点左侧「首页」，确认正常进入首页，之后不会错误返回旧页面；
17. 在任务页按 Esc，确认返回来源页；
18. 删除当前实例 B，确认自动回退到剩余实例且有 Toast；
19. 打开损坏实例详情，进入「模组」页签，确认显示不可用并禁用安装；
20. 在 1024×640、150% 缩放下重复第 5–14 步，确认无裁切、无横向滚动、角标完整。

---

## 9. 明确禁止的实现方式

1. **不要**在下载页保留任何实例 / 文件夹选择 ComboBox 作为「当前实例」的替代；
2. **不要**在当前实例失效时静默选列表第一个实例安装；
3. **不要**用显示名称作为当前实例持久化标识；
4. **不要**把下载队列重新塞回下载页底部；
5. **不要**保留右下角悬浮任务球或右侧抽屉；
6. **不要**保留两个 ↓ 按钮；
7. **不要**在暂停、失败或空闲时继续播放下载动画；
8. **不要**每次 `Changed` 事件都重建整个下载任务页；
9. **不要**把返回目标固定成下载中心；
10. **不要**返回下载中心时重置到「游戏」页签；
11. **不要**在 UI 上显示 `GameFolder` / `MinecraftInstance` 的 `ToString()`；
12. **不要**在 `Committing` 阶段允许暂停或取消后留下半成品实例；
13. **不要**用假进度、假完成或假安装成功填充空状态；
14. **不要**为了本轮改动破坏 3.0 的下载源、哈希校验和安装事务。

---

## 10. 与旧文档的冲突声明

- 本文件覆盖 `DOWNLOAD_INSTALL_SPEC.md` §2.2、§2.4 末条、§4.6 中「下载页下拉选择文件夹」的交互、§7.1、§8.1、§8.3 中与队列入口和行布局冲突的部分；
- 本文件覆盖 `UI_DESIGN_SPEC.md` §5.2 的标题栏下载指示、§5.4 的内容区下载按钮、§5.5 的悬浮任务球、§7.7 的下载队列抽屉；
- 本文件新增的当前实例规则覆盖 `INSTANCE_UI_SPEC.md` 中任何「默认选择第一个实例 / 最近启动实例」的下载上下文描述；
- 3.0 的安装事务、补丁清单、源回退、缓存、哈希校验、安全限制、整合包 overrides、日志与错误分类继续有效；
- 本文件没有重新定义颜色、字号、圆角、阴影和通用控件模板，全部沿用 `UI_DESIGN_SPEC.md` 的 Design Tokens。
