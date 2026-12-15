# Choco Minecraft Launcher · 实例界面 2.0 前端实现规范

> 3.5 补充：默认来源显示为「默认目录」并置顶；实例 / 详情加载器图标和版本识别以 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` 为准。

> 本文档是交给实现前端 / WPF 界面的 AI 的施工图，不是讨论稿。  
> 除明确标注 **P1 / P2** 的条目外，其余内容均为本迭代 **P0 验收范围**。
>
> **2.1 补充修订：** `docs/INSTANCE_UI_POLISH_SPEC.md` 已对收藏星标、实例卡片 hover、右键菜单、ComboBox / ScrollBar 等原生控件的主题化做出最新规定。本文档与补充规范冲突时，以补充规范为准；尤其注意右键菜单已删除“收藏”项。
>
> **2.2 补充修订：** `docs/INSTANCE_DETAILS_SPEC.md` 已对详情页概览快捷操作、页签、加载器版本、右键删除和收藏计数做出最新规定。详情页相关排版、删除流程和 Tab 样式以 2.2 为准。
>
> **2.3 补充修订：** `docs/INSTANCE_LIST_SORT_SPEC.md` 已对实例列表排序做出最新规定：默认按名称自然升序，支持按游戏版本、模组加载器、最近启动、实例来源排序，并提供升序 / 降序切换。排序相关规则以 2.3 为准。
>
> **3.0 后续阶段：** 下载中心、下载源、游戏 / 加载器 / OptiFine / 社区资源 / 整合包安装见 `docs/DOWNLOAD_INSTALL_SPEC.md`。该文件不改变实例列表与详情页的既有视觉规范，但会新增「从下载完成到实例出现在列表」的流程。
>
> **3.1 当前实例修正：** 用户最后一次主动打开详情页的实例成为全局「当前实例」，并在实例列表显示「当前」徽章、在详情页显示「当前实例」标记；Mod / 资源包 / 光影包 / 数据包默认安装到该实例。下载页不再提供实例下拉。详见 `docs/DOWNLOAD_UI_REFINEMENT_SPEC.md` §1。
>
> **3.5 覆盖（2026-10-25）：** 默认来源统一显示「默认目录」，固定在「游戏文件夹」分组第一位，且不能重命名 / 移出实例库；默认游戏目录改为启动器同级 `<CML>`（实例在 `<CML>\versions`），`library.json`、`settings.json`、`instances.json`、缓存和日志移到 `<CML>\CMLConfig`；实例列表 / 详情页加载器图标改为九枚 PCL2 等轴 PNG；扫描器按 `clientVersion` / `--fml.*` / `fmlloader` 等真实字段识别版本。详见 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §1–§3、§6。

| 项目 | 内容 |
| --- | --- |
| 文档版本 | 2.0 |
| 日期 | 2026-10-23 |
| 适用代码 | `src\ChocoMinecraftLauncher` |
| 目标框架 | WPF / C# / .NET 9 / Windows x64 |
| 上游设计 | `docs/UI_DESIGN_SPEC.md`（视觉 token、通用组件、全局壳层） |
| 当前发布版 | `<repo>\artifacts\publish\win-x64\ChocoMinecraftLauncher.exe` |
| 本迭代主题 | 多文件夹实例库、收藏夹、实例右键菜单、单实例设置 |
| 设计参考 | `<local-ref>\PCL2`（只参考交互与功能；仅按 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 复制九枚等轴 PNG，不复制代码或其他资源） |

## 0. 给实现 AI 的阅读顺序

1. 先读本文档，明确本迭代要交付什么、哪些东西不能碰。
2. 再读 `docs/UI_DESIGN_SPEC.md` 的第 2–6 章，复用其中的颜色、字号、圆角、阴影、按钮、弹窗、Toast 规范。
3. 再看 `README.md` 和 `docs/AI_HANDOFF.md` 的项目边界。
4. 需要理解某个交互的来源时，再看 PCL 对应文件；**PCL 只作为行为参考，不要直接复制其 VB.NET 代码、XAML 模板、图标或图片资源**。唯一例外是 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 枚举的九枚 PCL2 等轴 PNG。

如果本文档和 `UI_DESIGN_SPEC.md` 在实例页面上有冲突，**以本文档为准**；本文档没有覆盖的通用组件，仍按 `UI_DESIGN_SPEC.md` 执行。

---

## 1. 当前版本审计结论

已打开 `<repo>\artifacts\publish\win-x64\ChocoMinecraftLauncher.exe` 并截图检查。当前实例页截图：

![当前实例页](../artifacts/ui-smoke/current-instances.png)

### 1.1 已经做得好的部分

- 深可可标题栏 + 侧边栏、奶油背景、橙色主按钮的整体视觉已经成立。
- 页面留白、卡片圆角、字号层级与 `UI_DESIGN_SPEC.md` 基本一致。
- 空状态、Toast、窗口控制按钮等壳层组件可以继续复用。

### 1.2 当前实例页的真实状态

当前实例页不是“实例库”，只是一个本地元数据 CRUD 占位页：

- 只有一个标题「你的本地配置」、搜索框、计数和空状态卡片。
- 点击「新建实例」只会创建一个 `LauncherProfile`，保存名称和创建时间。
- 数据只存在 `%LOCALAPPDATA%\ChocoMinecraftLauncher\instances.json`。
- 没有文件夹概念，没有扫描真实 `.minecraft`，没有收藏，没有右键菜单，没有实例详情页。
- 当前 `MainWindow.xaml.cs` 里的 `BuildInstancesPage` / `BuildProfileRow` 是为占位数据写的，不能在这上面继续叠加功能。

### 1.3 结论

本迭代必须把实例页**重做为“真实实例库”**，而不是给现有空状态打补丁。保留壳层、配色和导航，替换实例页的数据模型、服务层和页面实现。

同时要清理旧的“假实例”入口：

- 实例页不再提供“新建实例”来创建只有名字的配置。
- 首页的“新建实例”改为“添加游戏文件夹”；真正的“新建实例（下载并安装）”等下载核心接入后再恢复。
- 旧 `instances.json` 的数据不能静默删除，按 §4.6 迁移为“旧版条目”。

---

## 2. 目标与非目标

### 2.1 本迭代目标

用户进入实例页后，可以：

1. 一次选择多个游戏文件夹（`.minecraft` 根目录或包含 `versions` 的目录）。
2. Choco 自动读取每个文件夹 `versions` 下的实例，并以统一列表展示。
3. 在“全部实例”和“收藏夹”之间切换；每个实例右侧有星标按钮，一键收藏 / 取消收藏。
4. 右键实例弹出菜单，包含：
   - 启动该实例
   - 改名
   - 打开实例所在文件夹
   - 用 VS Code 打开实例文件夹（未安装 VS Code 时禁用，并有明确的颜色/状态区分）
5. 点击实例进入实例详情页，查看概览，并单独修改这个实例的设置。
6. 设置项覆盖 PCL 中与单实例相关的核心内容：启动选项、Java、内存、账户/服务器、高级参数、文件夹快捷入口等。
7. 设置按实例持久化，重启应用后仍然保留。
8. 文件夹失联、实例损坏、没有收藏、搜索无结果等情况都有完整状态页。
9. 实例列表支持排序：默认按名称自然升序（版本数字按数值比较），可切换游戏版本、模组加载器、最近启动、实例来源，并可切换升序 / 降序。

### 2.2 非目标（本迭代不做）

- **不实现真正的 Minecraft 启动核心**。右键“启动该实例”和详情页“启动游戏”只调用 `IInstanceLaunchService`；当前注入 `UnavailableInstanceLaunchService`，点击后显示明确提示，不伪造启动进度。
- **不实现 Microsoft OAuth 登录**。账户相关区域只展示当前账户状态，并保留“去登录”入口；不要把 PCL 的第三方登录方式搬过来。
- **不实现游戏 / 加载器 / Mod 下载**。下载页维持占位；实例页的“下载新 Mod”“补全文件”等入口隐藏或禁用。
- **不读取或写入 PCL 的 `PCL\Setup.ini`**。Choco 的实例设置保存在自己的 `library.json`，避免接管 PCL 配置。
- **不删除磁盘上的游戏文件夹**。文件夹菜单只有“移出实例库”，没有“删除文件夹”。
- **不复制 PCL 的代码、XAML、图标、图片、Logo 或文案模板**。PCL 目录未附明确开源许可证，按只读参考处理；唯一例外是 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 枚举的九枚等轴 PNG。

### 2.3 本迭代的边界原则

- 只改实例相关页面、数据层、服务层、样式资源，以及首页中读取实例数据的部分。
- 不改下载页、账户页、AI 页的功能范围。
- 不引入新的 UI 框架或大型依赖；使用现有 WPF / .NET 9 能力。
- 不把业务逻辑写进 `MainWindow.xaml.cs`。实例页拆成独立 `UserControl` + ViewModel + Service。
- 不伪造真实数据：扫描不到实例就显示空状态，不生成假实例。

---

## 3. 核心概念与已定决策

| 概念 | 定义 |
| --- | --- |
| 游戏文件夹 / 实例源 | 一个包含 `versions` 目录的 Minecraft 根目录，通常是 `...\.minecraft` |
| 实例 | `versions\<实例文件夹名>\<实例文件夹名>.json` 所代表的一个版本 |
| 实例库 | Choco 管理的所有游戏文件夹 + 所有扫描到的实例的集合 |
| 收藏 | Choco 自己的覆盖数据，不写进游戏文件夹 |
| 实例设置 | 只对当前实例生效的配置，存储在 `library.json` |
| 旧版条目 | 从旧 `instances.json` 迁移来的、只有名称和创建时间的占位配置，不可启动 |

### 3.1 已定决策

| 决策 | 结论 | 理由 |
| --- | --- | --- |
| 多文件夹如何展示 | 聚合到同一个实例库；左侧实例源栏可筛选单个文件夹 | 用户一次添加多个文件夹后不应来回切换“当前文件夹” |
| 收藏夹如何展示 | “收藏夹”是智能视图，不在“全部实例”里重复出现同一实例 | 避免 PCL 式“收藏夹卡片 + 原卡片”重复，减少困惑 |
| 右键“改名” | 只改 Choco 显示名称，不改磁盘文件夹 | 安全、即时；物理重命名放到设置页「高级工具」（P1） |
| 启动按钮 | 先接占位服务，明确提示“启动核心尚未接入” | 当前版本没有启动能力，不能欺骗用户 |
| 实例设置存储位置 | `<CML>\CMLConfig\library.json`（3.5 起；旧 `%LOCALAPPDATA%\ChocoMinecraftLauncher\library.json` 只读迁移） | 便携目录，便于备份和迁移；不污染游戏目录 |
| 实例设置保存方式 | 自动保存（文本 500ms 防抖，开关/下拉即时） | 与 PCL 的即时设置体验一致 |
| 详情页页签 | P0 只显示“概览 / 设置”；P1 再增加“模组 / 资源 / 存档 / 日志 / 导出” | 不展示点进去是空白的死页签 |
| 文件夹删除 | 只提供“移出实例库”，不删除磁盘文件 | 防止误删存档和整合包 |
| 旧数据 | 保留并显示为“旧版条目”，不静默删除 | 不破坏用户已有配置 |

---

## 4. 数据模型与持久化

### 4.1 数据文件

新增：

`<CML>\CMLConfig\library.json`

旧文件（只读迁移）：

`<CML>\CMLConfig\instances.json`（迁移前位于 `%LOCALAPPDATA%\ChocoMinecraftLauncher\instances.json`）

> **3.5 覆盖：** 本节所有 `%LOCALAPPDATA%\ChocoMinecraftLauncher` 路径均以 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §2 为准：配置在 `<CML>\CMLConfig`，默认游戏目录为 `<CML>`，实例在 `<CML>\versions`；旧 AppData 文件只读迁移、不删除。

### 4.2 核心 C# 类型

实现时可以调整命名空间，但字段语义必须一致。

```csharp
public sealed class InstanceLibrary
{
    public int SchemaVersion { get; init; } = 2;
    public List<GameFolder> Folders { get; init; } = [];
    public Dictionary<string, InstanceOverride> Instances { get; init; } =
        new(StringComparer.OrdinalIgnoreCase);
    public List<LegacyProfile> LegacyProfiles { get; init; } = [];
}

public sealed class GameFolder
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Path { get; set; } = "";          // 规范化后的绝对路径
    public string DisplayName { get; set; } = "";   // 用户可改
    public int SortOrder { get; set; }
    public DateTimeOffset AddedAt { get; init; } = DateTimeOffset.Now;
}

public sealed class InstanceOverride
{
    public string? DisplayName { get; set; }        // null = 使用文件夹名
    public string? Description { get; set; }
    public bool IsFavorite { get; set; }
    public InstanceIcon Icon { get; set; } = new();
    public DateTimeOffset? LastLaunchedAt { get; set; }
    public InstanceSettings Settings { get; set; } = new();
}

public sealed class InstanceIcon
{
    public string Kind { get; set; } = "auto";      // auto | preset | custom
    public string? Value { get; set; }              // preset 名称或自定义图标文件名
}

public sealed class LegacyProfile
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public DateTimeOffset CreatedAt { get; init; }
}
```

扫描结果不持久化。每次启动 / 刷新时重新扫描，避免显示已经被外部删除或移动的实例。扫描结果放在内存中的 `InstanceCatalog` 缓存里，供首页和实例页共享。

### 4.3 实例标识

不要用完整路径作为设置键；完整路径会因文件夹迁移而失效。使用：

```text
instanceKey = $"{folderId:N}/{versionFolderName.ToLowerInvariant()}"
```

示例：

```text
6c5b2f5e8d6a4f0db1a7c2d3e4f5a6b7/1.20.1-fabric
```

规则：

- `folderId` 是 `GameFolder.Id` 的 `N` 格式 GUID。
- `versionFolderName` 是 `versions` 下的文件夹名；JSON 里的 `id` 不参与键。
- 如果物理重命名了版本文件夹（P1），同步把 `InstanceOverride` 从旧键移到新键。
- 如果“重新定位”了游戏文件夹，只更新 `GameFolder.Path`，保留 `FolderId` 和所有实例设置/收藏。

### 4.4 单实例设置模型

```csharp
public enum InheritChoice { Inherit, On, Off }
public enum JavaMode { Auto, VersionRange, InstanceBundled, CustomPath }
public enum MemoryMode { Inherit, Auto, Custom }
public enum GcMode { Inherit, Auto, G1, Zgc, Custom }

public sealed class InstanceSettings
{
    // 启动选项
    public InheritChoice VersionIsolation { get; set; } = InheritChoice.Inherit;
    public string? WindowTitle { get; set; }
    public string? CustomInfo { get; set; }

    // Java
    public JavaMode JavaMode { get; set; } = JavaMode.Auto;
    public string? JavaVersionRange { get; set; }
    public string? JavaPath { get; set; }

    // 内存
    public MemoryMode MemoryMode { get; set; } = MemoryMode.Inherit;
    public int? MemoryMb { get; set; }
    public InheritChoice MemoryOptimization { get; set; } = InheritChoice.Inherit;

    // 账户与服务器
    public string? AccountId { get; set; }            // null = 默认账户
    public string? AutoJoinServer { get; set; }       // host 或 host:port

    // 高级
    public string? JvmArgs { get; set; }
    public string? GameArgs { get; set; }
    public GcMode GcMode { get; set; } = GcMode.Inherit;
    public string? PreLaunchCommand { get; set; }
    public bool WaitForPreLaunch { get; set; }
    public bool DisableModUpdate { get; set; }
    public bool SkipFileCheck { get; set; }
    public bool DisableJavaLaunchWrapper { get; set; }
    public bool DisableLwjglUnsafeAgent { get; set; }

    // 窗口
    public int? ResolutionWidth { get; set; }
    public int? ResolutionHeight { get; set; }
    public bool Fullscreen { get; set; }
}
```

### 4.5 `library.json` 示例

```json
{
  "schemaVersion": 2,
  "folders": [
    {
      "id": "6c5b2f5e8d6a4f0db1a7c2d3e4f5a6b7",
      "path": "E:\\Minecraft\\.minecraft",
      "displayName": "主文件夹",
      "sortOrder": 0,
      "addedAt": "2026-10-23T20:10:00+08:00"
    }
  ],
  "instances": {
    "6c5b2f5e8d6a4f0db1a7c2d3e4f5a6b7/1.20.1-fabric": {
      "displayName": "暖暖生存",
      "description": "自己用的 Fabric 生存整合",
      "isFavorite": true,
      "icon": { "kind": "preset", "value": "fabric" },
      "lastLaunchedAt": "2026-10-23T19:32:00+08:00",
      "settings": {
        "versionIsolation": "On",
        "windowTitle": "",
        "customInfo": "",
        "javaMode": "Auto",
        "javaVersionRange": null,
        "javaPath": null,
        "memoryMode": "Custom",
        "memoryMb": 4096,
        "memoryOptimization": "Inherit",
        "accountId": null,
        "autoJoinServer": "",
        "jvmArgs": "",
        "gameArgs": "",
        "gcMode": "Auto",
        "preLaunchCommand": "",
        "waitForPreLaunch": false,
        "disableModUpdate": false,
        "skipFileCheck": false,
        "disableJavaLaunchWrapper": false,
        "disableLwjglUnsafeAgent": false,
        "resolutionWidth": 854,
        "resolutionHeight": 480,
        "fullscreen": false
      }
    }
  },
  "legacyProfiles": []
}
```

### 4.6 旧数据迁移

> **3.5 覆盖：** 本节只描述旧 `instances.json` → `legacyProfiles` 的最小迁移；完整的旧 `%LOCALAPPDATA%\ChocoMinecraftLauncher\library.json` / `settings.json` / `instances.json` 到 `<CML>\CMLConfig` 的迁移规则、旧默认游戏目录保留策略和失败处理，以 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §2.5 为准。3.5 迁移同样必须保留旧文件、不覆盖、不删除。

在首次创建 `library.json` 时：

1. 如果 `library.json` 不存在，创建一个空的 `InstanceLibrary`。
2. 如果旧的 `instances.json` 存在且能解析：
   - 把每个 `LauncherProfile` 转为 `LegacyProfile`，保留 `Id`、`Name`、`CreatedAt`。
   - 写入新 `library.json` 的 `legacyProfiles`。
   - **不要删除、不要覆盖 `instances.json`**。
3. 如果旧 JSON 损坏：不要阻止应用启动；记录日志，忽略旧文件，并让实例页显示一条可关闭的提示。
4. 迁移只发生一次。之后再启动不再扫描旧文件。

旧版条目的 UI：

- 只在 `LegacyProfiles.Count > 0` 时显示。
- 在实例源栏底部显示一个分组「旧版条目 (N)」。
- 条目行显示名称、创建时间、徽章「旧版 · 无游戏文件」。
- 只允许“改名”（只改 legacy 记录）和“删除”（删除 legacy 记录，不动磁盘）。
- 不显示收藏、启动、VS Code、设置。
- 当用户删除全部旧版条目后，隐藏该分组。

### 4.7 写入策略

沿用现有 `JsonProfileStore` 的良好做法：

- `SemaphoreSlim` 串行化读写。
- 先写临时文件 `library.json.tmp`，再 `File.Move(..., overwrite: true)`。
- 写入前把旧文件复制为 `library.json.bak`。
- 读取失败时尝试读 `.bak`；再失败则返回空库并显示错误状态。
- JSON 使用缩进输出，枚举用字符串（`JsonStringEnumConverter`），方便人工排查。
- 所有路径必须 `Path.GetFullPath` 规范化，去掉末尾分隔符后再比较；比较使用 `OrdinalIgnoreCase`。

---

## 5. 游戏文件夹管理

### 5.1 添加入口

三个入口都打开同一个“添加游戏文件夹”弹窗：

- 实例页左侧栏底部「添加文件夹」。
- 实例页工具栏「添加文件夹」。
- 空状态主按钮「添加文件夹」。

弹窗关闭后，若成功添加了文件夹，实例页自动切换到第一个新增文件夹并开始扫描。

### 5.2 多选文件夹选择器

.NET 9 WPF 已内置 `Microsoft.Win32.OpenFolderDialog`，并且支持 `Multiselect`。直接使用它，不要用只支持单选的传统 `FolderBrowserDialog`。

```csharp
var dialog = new OpenFolderDialog
{
    Title = "选择 Minecraft 文件夹",
    Multiselect = true,
    InitialDirectory = Environment.GetFolderPath(
        Environment.SpecialFolder.ApplicationData)
};

if (dialog.ShowDialog(Window.GetWindow(this)) == true)
{
    foreach (var folder in dialog.FolderNames)
    {
        // 验证 + 去重 + 加入待添加列表
    }
}
```

已验证：

- `OpenFolderDialog` 在 `net9.0-windows` 下可用。
- `Multiselect = true` 可编译、可运行。
- 多选结果从 `FolderNames` 读取（`string[]`）。

### 5.3 路径识别算法

用户可能选到三种路径，必须自动识别：

1. 直接选中 `.minecraft` 根目录（包含 `versions`）。
2. 选中 `.minecraft` 的父目录（例如 `E:\Minecraft`，里面有 `.minecraft`）。
3. 选到空的或新建的文件夹。

算法：

```text
NormalizeCandidate(raw):
    full = Path.GetFullPath(raw).TrimEnd('\\', '/')
    if HasVersions(full): return full
    if HasVersions(full + "\\.minecraft"): return full + "\\.minecraft"
    if Path.GetFileName(full) == ".minecraft": return full   // 允许空文件夹
    if Directory.Exists(full) and IsMinecraftLike(full): return full
    return null

HasVersions(p):
    Directory.Exists(p + "\\versions")

IsMinecraftLike(p):
    exists launcher_profiles.json
    or exists launcher_profiles_microsoft_store.json
    or exists assets\
    or exists libraries\
```

规则：

- 如果用户选中了 `versions` 目录本身，自动取其父目录。
- 如果选中的父目录下同时有多个 `.minecraft` 候选，**不要猜**；弹窗中逐条列出，让用户选择要添加的那一个。
- 如果路径不存在、没有访问权限、或既不是 Minecraft 目录也不是空目录：标为无效，不允许添加。
- 空目录允许添加，但状态标为「空文件夹」，添加后实例数为 0，并显示引导。

### 5.4 验证状态

弹窗中每个待添加项必须处于以下状态之一：

| 状态 | 显示 | 是否可添加 |
| --- | --- | --- |
| `Checking` | 「检测中…」 | 否 |
| `Valid` | 「可添加 · N 个实例」 | 是 |
| `Empty` | 「空文件夹 · 暂无实例」 | 是 |
| `Duplicate` | 「已在实例库中」 | 否 |
| `Invalid` | 「不是有效的 Minecraft 文件夹」 | 否 |
| `NoAccess` | 「没有访问权限」 | 否 |

去重规则：

- 按规范化后的完整路径去重，忽略大小写。
- 如果与已存在的文件夹重复：不新增；把已有文件夹选中，Toast 提示「该文件夹已经在实例库中」。
- 同一次多选里重复的路径只保留一条。

### 5.5 显示名称

默认名称：

- 如果路径最后一段是 `.minecraft`，取父目录名；父目录是盘符根时用盘符（例如 `D:`）。
- 否则取最后一段目录名。
- 超过 30 个字符截断到 29 + `…`。

规则：

- 显示名称 1–40 字符，不能为空白、不能包含控制字符。
- 同一实例库中不允许两个文件夹使用完全相同的显示名称；重复时提示「已有同名文件夹，请换一个名称」。
- 显示名称只影响 Choco，不重命名磁盘目录。
- 用户可以在添加弹窗中逐项修改；之后也可以在实例源栏右键「重命名显示名称…」修改。

### 5.6 “添加游戏文件夹”弹窗

尺寸：`680 × 560`，自定义无边框弹窗，圆角 20，`BrushCream50` 背景，遮罩 `rgba(36,22,16,.45)`。

线框：

```text
┌─ 添加游戏文件夹 ─────────────────────────────────────── × ┐
│  选择包含 versions 目录的 .minecraft 文件夹，可一次选择多个。│
│  Choco 不会修改其中的游戏文件。                             │
│                                                              │
│  ┌────────────────────────────────────────────────────────┐ │
│  │  ＋ 选择文件夹…                                         │ │
│  └────────────────────────────────────────────────────────┘ │
│  已选择 3 个                                                │
│  ┌────────────────────────────────────────────────────────┐ │
│  │ [icon] 主文件夹            可添加 · 12 个实例       [×] │ │
│  │        E:\Minecraft\.minecraft                          │ │
│  ├────────────────────────────────────────────────────────┤ │
│  │ [icon] 整合包              已在实例库中              [×] │ │
│  │        F:\Packs\.minecraft                              │ │
│  ├────────────────────────────────────────────────────────┤ │
│  │ [icon] 新文件夹            空文件夹 · 暂无实例       [×] │ │
│  │        G:\NewMC                                         │ │
│  └────────────────────────────────────────────────────────┘ │
│                                                              │
│  ☑ 添加后打开第一个文件夹                                    │
│                                          [取消]  [添加 2 个] │
└──────────────────────────────────────────────────────────────┘
```

交互细节：

- 初始未选择任何项时，主按钮禁用，文案「添加文件夹」。
- 主按钮文案随有效数量变化：「添加 1 个文件夹」「添加 3 个文件夹」。
- 每个待添加项的显示名称是一个可直接编辑的 TextBox（宽度 160），路径单独一行 12px 次级色，超出省略，Tooltip 显示完整路径。
- 每行右侧 `×` 移除该项。
- 选择文件夹后立即异步检测（不要阻塞 UI），检测中显示小号进度圈。
- 支持把文件夹拖进弹窗或实例页：拖入时显示橙色虚线高亮区，释放后走同一套验证流程（P1）。
- 点击遮罩或 Esc：如果有未添加的有效项，弹确认「放弃添加这些文件夹？」；否则直接关闭。
- 添加成功后：关闭弹窗，Toast「已添加 N 个文件夹，读取到 M 个实例」，并选中第一个新增源。

### 5.7 实例源栏

实例页左侧栏宽 `216`（窗口宽度 < 1180 时收窄到 `188`），不是全局导航侧栏。它位于奶油内容区内，是一张浅色卡片：

- 背景 `BrushCream50`，1px `BrushCream300` 边框，圆角 16，内边距 10。
- 顶部 12/600 小标题「实例库」。
- 智能视图：
  - 「全部实例」：图标为四宫格，右侧计数。
  - 「收藏夹」：星形图标，右侧计数。
- 分组标题「游戏文件夹」+ 右侧 `＋` 图标按钮（Tooltip「添加文件夹」）。
- 文件夹列表：每行 48，两行文本：
  - 第一行：状态点 + 显示名称 13/600，选中时 `BrushOrange700`。
  - 第二行：实例数 11/400 次级色，例如「12 个实例」。
- 底部固定「＋ 添加文件夹」虚线按钮，高 36。
- 最底部一行小字「3 个文件夹 · 12 个实例」12px 三级色。

状态点：

- 可用：`BrushSuccess`，6px 圆点。
- 扫描中：`BrushOrange500`，6px 圆点 + 轻微呼吸动画。
- 失联 / 无权限：`BrushDanger`，6px 圆点。
- 空文件夹：`BrushCocoa300`。

选中态：

- 背景 `BrushOrange100`。
- 左侧 3px `BrushOrange500` 圆角竖条，距左 2、上下各 10。
- 文本 `BrushOrange700`，图标 `BrushOrange600`。
- 悬停未选中：背景 `BrushCream200`。

文件夹右键菜单：

| 菜单项 | 行为 |
| --- | --- |
| 重命名显示名称… | 打开 440 宽输入弹窗，只改 `DisplayName` |
| 在资源管理器中打开 | 用 Explorer 打开该 `.minecraft` 根目录 |
| 重新扫描 | 只刷新这个文件夹，显示行内扫描状态 |
| 复制文件夹路径 | 复制规范化后的完整路径到剪贴板 |
| 移出实例库 | 二次确认，只删 `library.json` 里的文件夹记录和该源的实例设置/收藏；**不删除磁盘文件** |

「移出实例库」确认文案：

> 移出实例库？  
> 这不会删除磁盘上的任何文件。该文件夹的收藏与实例设置会从 Choco 中移除。

### 5.8 文件夹失联

当 `Directory.Exists(folder.Path) == false` 或 `versions` 无法访问：

- 左侧对应文件夹状态点变红，名称后加小徽章「失联」。
- 右侧内容区顶部显示行内错误条：
  > 找不到文件夹 `D:\Games\.minecraft`。它可能被移动、重命名，或所在磁盘未连接。
  > [重新定位] [移出实例库]
- 该文件夹下的实例不显示在“全部实例”中，避免展示过期数据。
- 点「重新定位」打开单选文件夹选择器；选到新路径后：
  - 更新 `GameFolder.Path`。
  - 保留 `FolderId`、收藏、显示名称和所有实例设置。
  - 重新扫描。
- 如果只是临时拔掉移动硬盘，下次刷新自动恢复；不要因为一次扫描失败就删除文件夹记录。

### 5.9 刷新与扫描时机

必须触发的时机：

- 添加文件夹成功后。
- 进入实例页时（如果缓存超过 30 秒，或上次扫描失败）。
- 点击工具栏刷新按钮。
- 文件夹右键「重新扫描」。
- 从实例文件夹操作返回后（可选，节流 2 秒）。
- 应用启动后后台预热一次（供首页使用）。

P1 可选：为每个文件夹的 `versions` 目录挂 `FileSystemWatcher`，800ms 防抖；网络盘 / 无权限时自动降级为手动刷新。不要让 Watcher 阻塞 UI，也不要因为 Watcher 异常弹错误。

扫描时：

- 显示骨架屏 + 顶部细进度条。
- 不阻塞窗口拖动、导航和搜索。
- 多个文件夹并行扫描，最多 4 个并发；单个文件夹失败不影响其他文件夹。
- 扫描结果先放入内存缓存，再刷新 UI；不要在后台线程直接改 `ObservableCollection`。

---

## 6. 实例扫描

### 6.1 扫描算法

对每个可用的 `GameFolder`：

```text
versionsDir = folder.Path + "\versions"
if (!Directory.Exists(versionsDir)) -> 返回空列表 + Empty 状态

foreach (versionDir in Directory.EnumerateDirectories(versionsDir)):
    folderName = Path.GetFileName(versionDir)
    jsonPath = versionDir + "\" + folderName + ".json"

    if (!File.Exists(jsonPath)):
        yield Broken(folderName, "缺少版本 JSON")
        continue

    if (new FileInfo(jsonPath).Length > 4MB):
        yield Broken(folderName, "版本 JSON 过大")
        continue

    try parse JSON:
        gameVersion = ReadGameVersion(json)
        loaderInfo = DetectLoader(json)
        versionId = json.id ?? folderName
        yield Ready(..., loaderInfo.Loader, loaderInfo.Version, ...)
    catch JsonException:
        yield Broken(folderName, "版本 JSON 格式错误")
```

补充规则：

- `versions` 下没有同名 JSON 的目录仍然列出来，标记为「无法读取」，方便用户打开文件夹修复或删除；不要静默隐藏。
- 不扫描 `versions` 以外的目录。
- 不读取 `libraries`、`assets`、`natives` 的内容来做列表展示。
- 不计算目录大小；目录大小在详情页异步计算，卡片不显示大小。
- 不解析 `.jar` 内容（Mod 数量等留到 P1）。
- JSON 解析使用 `JsonDocument` 或 `JsonNode`；不要执行任何反射/类型加载。

### 6.2 加载器识别

按以下顺序识别，命中即停；OptiFine 作为附加标记：

> **3.5 覆盖：** 下面的宽松 `Contains` 规则和「从 id 正则提取第一个版本号」已作废，真实实现按 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §6 执行：
>
> - Minecraft 版本顺序：`clientVersion` → HMCL `patches[id=="game"].version` → `--fml.mcVersion` → `inheritsFrom`（递归到基础版本）→ `jar` → 客户端下载 URL → 仅在 `id` 整体是版本格式时兜底；禁止从 `id` 中截取任意数字，禁止用文件夹名 / 整合包名冒充版本。
> - 加载器顺序：NeoForge（`--fml.neoForgeVersion` / `net.neoforged:neoforge` / `net.neoforged:forge` / `fancymodloader:loader`）→ Forge（`--fml.forgeVersion` / `net.minecraftforge:forge` / `minecraftforge` / `fmlloader`）→ Quilt → Fabric → LiteLoader → OptiFine（仅附加）。
> - `net.neoforged.fancymodloader:loader` 的版本不是 NeoForge 版本；`--fml.fmlVersion` 也不能当 NeoForge 版本。NeoForge 版本优先 `--fml.neoForgeVersion`。
> - `net.minecraftforge:fmlloader:1.20.1-47.4.6` 是 Forge 1.20.1+ 的有效证据，加载器版本显示 `47.4.6`。
> - 解析不到版本时 `LoaderVersion = null`，只显示加载器名；不能显示 `0.0.0` 或伪造版本。
> - `MinecraftInstance` 增加 `LoaderVersion`、`OptiFineVersion` 和 `VersionKind`；`LoaderDisplay` 只在有 OptiFine 时追加 `+ OptiFine`，详情页统计卡与 Hero 副标题使用同一字段。
>
> 完整优先级、Maven 坐标处理、fixtures 和验收见 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §6。

### 6.3 实例状态

| 状态 | 判定 | UI |
| --- | --- | --- |
| `Ready` | JSON 可解析，基础信息完整 | 正常行；可启动 |
| `Warning` | JSON 可解析，但缺少 client jar 或加载器信息不完整 | 警告徽章「可能不完整」；启动仍可用 |
| `Broken` | 缺少 JSON / JSON 损坏 / 无法读取 | 弱化行 + 「无法读取」；启动菜单禁用 |
| `Running` | P1 以后由启动服务提供 | 行内显示「运行中」；改名/删除禁用 |

本迭代只实现 `Ready / Warning / Broken`。`Running` 先留接口，不能伪造。

### 6.4 缓存

- `InstanceCatalog` 是单例服务，持有最近一次扫描结果 `IReadOnlyList<MinecraftInstance>`。
- 首页和实例页共享这份缓存。
- 缓存只存在内存，不写磁盘。
- 进入实例页时：先渲染缓存（如有），再后台刷新；如果缓存为空且正在扫描，显示骨架屏。
- 扫描失败保留上一份缓存，并显示顶部警告条「部分文件夹扫描失败」，不要清空整个列表。

---

## 7. 实例页布局

### 7.1 页面结构

```text
┌ 全局侧边栏 236 ┬──────────────────────────────────────────────────────┐
│                │ 实例页内容区（Padding 32, 24, 32, 24）                │
│                │ ┌──────────────┬──────────────────────────────────┐ │
│                │ │ 实例库        │ 全部实例   共 12 个   [↻] [＋添加]│ │
│                │ │              │ [搜索…] [名称（默认）▾] [↑]  12 个 │ │
│                │ │ ★ 全部实例 12│ ┌──────────────────────────────┐ │ │
│                │ │ ☆ 收藏夹 3   │ │ [icon] 暖暖生存        ☆  ⋯ │ │ │
│                │ │              │ │ 1.20.1 · Fabric · 主文件夹    │ │ │
│                │ │ 游戏文件夹 ＋│ ├──────────────────────────────┤ │ │
│                │ │ ● 主文件夹 8 │ │ ...                          │ │ │
│                │ │ ● 整合包 4   │ │                              │ │ │
│                │ │              │ │                              │ │ │
│                │ │ ＋添加文件夹 │ │                              │ │ │
│                │ │ 3 个文件夹…  │ └──────────────────────────────┘ │ │
│                │ └──────────────┴──────────────────────────────────┘ │
└────────────────┴──────────────────────────────────────────────────────┘
```

- 全局侧边栏和 64px 页头保持现状，不改。
- 页头 `PageTitle` 保持「实例」，副标题改为「管理这台设备上的游戏实例。」。
- 实例页内部不再重复大标题「你的本地配置」。
- 实例源栏固定在左侧，列表区域独立滚动。
- 窗口最小尺寸 1024×640；不得出现横向滚动条。

### 7.2 尺寸与间距

| 元素 | 规格 |
| --- | --- |
| 内容区内边距 | 上 24 / 左右 32 / 下 24 |
| 源栏宽度 | 216（<1180 窗口时 188） |
| 源栏与列表间距 | 24（<1180 时 16） |
| 工具栏高度 | 44 |
| 搜索框高度 | 40，宽度 280（窄窗口 220） |
| 筛选 / 排序下拉高度 | 排序下拉 40（宽 190；窄窗口 156）；方向按钮 40×40 |
| 列表容器圆角 | 16 |
| 实例行高度 | 76（窄窗口 72） |
| 实例图标 | 48 × 48，圆角 12 |
| 收藏按钮 | 38 × 38 |
| 更多按钮 | 36 × 36 |
| 行内边距 | 14 16 |
| 行间距 | 0；用 1px 分割线，最后一行无线 |
| 右键菜单宽度 | 248 |
| 详情页 Hero 高度 | 196 |

### 7.3 工具栏

左侧：

- 标题 20/600「全部实例」或「收藏夹」或文件夹名。
- 下方或右侧 12px 三级色计数「共 12 个实例」。

右侧操作：

- 刷新图标按钮 32×32，Tooltip「重新扫描文件夹」；扫描中变成旋转图标并禁用。
- 「添加文件夹」Secondary 按钮，高 36，带 `＋` 图标。
- 窄窗口时按钮只保留图标 + Tooltip。

第二行：

- 搜索框 280×40，占位「搜索实例、版本或加载器」。
- 加载器筛选下拉：全部加载器 / 原版 / Forge / NeoForge / Fabric / Quilt / LiteLoader / 其他。
- 排序下拉：名称（默认） / 游戏版本 / 模组加载器 / 最近启动 / 实例来源；默认名称升序。
- 排序方向按钮 40×40：升序 `↑` / 降序 `↓`；切换字段时应用该字段的默认方向。
- 排序规则（自然排序、版本比较、加载器分组、空值位置）以 `docs/INSTANCE_LIST_SORT_SPEC.md` 为准。
- 搜索结果计数右对齐 12px 三级色，例如「12 / 24」。

筛选与搜索规则：

- 搜索匹配：显示名称、版本文件夹名、游戏版本、加载器、描述、文件夹显示名。
- 大小写不敏感，使用 `OrdinalIgnoreCase`；搜索词 trim。
- 搜索 200ms 防抖；不要每个按键都重建 UI。
- 切换智能视图 / 文件夹时保留搜索词和筛选条件。
- 无结果时显示搜索空状态，不清空源栏。

### 7.4 实例行

线框（宽屏）：

```text
┌────────────────────────────────────────────────────────────────────┐
│ [ 48 ]  暖暖生存                            1.20.1  [Fabric]  ☆  ⋯ │
│  icon   1.20.1-fabric · 主文件夹 · 上次启动 2 天前                  │
└────────────────────────────────────────────────────────────────────┘
```

窄屏（<1180）：

```text
┌──────────────────────────────────────────────────────────┐
│ [ 44 ]  暖暖生存                                  ☆  ⋯ │
│         1.20.1 · Fabric · 主文件夹                       │
└──────────────────────────────────────────────────────────┘
```

字段：

- 图标 48×48，圆角 12；自动图标按加载器生成，不使用外部素材。
- 名称：显示名称优先，否则版本文件夹名；15/600，单行省略。
- 第二行：实际文件夹名 · 来源文件夹名 · 上次启动时间；12/400 三级色，单行省略。
- 游戏版本徽章：等宽字体 12，`BrushCream200` 背景，`BrushTextSecondary`。
- 加载器徽章：12/600，`BrushOrange100` 背景，`BrushOrange700` 文字；原版用 `BrushCocoa100` / `BrushCocoa700`。
- 收藏按钮：始终可见（未收藏时弱化），见 §8。
- 更多按钮：默认 40% 透明度，行悬停 / 键盘聚焦时 100%；点击打开同一个右键菜单。
- 行点击（不含按钮区域）进入实例详情。
- 右键行：先把该行设为上下文目标，再打开菜单；不要打开详情页。

行状态：

| 状态 | 视觉 |
| --- | --- |
| 默认 | 透明背景；容器分割线 |
| 悬停 | `BrushCream100` / `#FDF4E8`，120ms |
| 键盘聚焦 | 2px `BrushOrange500` 内描边，圆角 10 |
| 收藏 | 星标实心；行本身不加额外背景 |
| 损坏 | 图标 55% 透明度；名称 70%；徽章「无法读取」警告色；启动菜单禁用 |
| 运行中 | 右侧显示「运行中」成功色小徽章；启动按钮变「运行中」并禁用（P1） |
| 当前右键目标 | 背景 `BrushOrange100`；菜单关闭后恢复 |

图标自动生成规则（不使用 Mojang 素材）：

- 使用 3×3 或 4×4 像素方块图案，奶油底 + 可可色边框。
- 按加载器取主色：原版 `BrushOrange500`、Forge `BrushCocoa500`、NeoForge `BrushOrange700`、Fabric `BrushOrange300`、Quilt `BrushCocoa300`、OptiFine `BrushWarning`。
- 中央可放 2–3 个字母缩写（如 `FG`、`NF`、`FA`），字体 11/700。
- 自定义图标 P1：复制到 `<CML>\CMLConfig\icons\`，不要写进实例目录；解码时限制 64px。

### 7.5 列表容器与空状态

列表容器：

- `Border` / `ListBox` 背景 `BrushCream50`，1px `BrushCream300` 边框，圆角 16，`ClipToBounds=True`。
- 行之间 1px `BrushCream200` 分割线，最后一行不显示。
- 内容超出时垂直滚动；不要整页滚动。
- 使用 `ListBox` + `VirtualizingStackPanel`，开启 `VirtualizingPanel.IsVirtualizing=True`、`VirtualizationMode=Recycling`、`ScrollViewer.CanContentScroll=True`。不要用 `StackPanel` 套 `ScrollViewer` 装长列表。

空状态分四种：

1. **没有游戏文件夹**
   - 插画：奶油文件夹 + 橙色星标（自制像素/几何图形）。
   - 标题「还没有游戏文件夹」。
   - 描述「选择一个或多个 .minecraft 文件夹，Choco 会自动读取其中的实例。」
   - 主按钮「添加文件夹」；次按钮「了解文件夹结构」可打开帮助（可先不做，隐藏）。
2. **文件夹存在但没有实例**
   - 标题「这个文件夹里还没有实例」。
   - 描述「请确认文件夹中包含 versions 目录，或点击重新扫描。」
   - 按钮「重新扫描」「打开文件夹」。
3. **收藏夹为空**
   - 标题「收藏夹还是空的」。
   - 描述「在实例右侧点击星标，就能把常玩的实例放进来。」
   - 按钮「浏览全部实例」。
4. **搜索 / 筛选无结果**
   - 标题「没有找到匹配的实例」。
   - 描述「试试搜索版本号、加载器，或清除筛选。」
   - 按钮「清除筛选」。

加载状态：

- 扫描超过 300ms 才显示骨架屏，避免闪烁。
- 骨架行 3 条，高 76，背景 `BrushCream200`，1.4s 微光。
- 顶部显示细进度条和「正在读取 2 个文件夹…」13px 文案。
- 如果超过 8 秒：显示「仍在扫描…」+「取消」Ghost 按钮。
- 扫描失败：顶部行内错误条，列出失败文件夹名称；提供「重试」「移出实例库」。

---

## 8. 收藏夹

### 8.1 交互

- 每个实例行右侧固定显示星标按钮，不要求悬停才出现。
- 点击星标立即切换收藏状态，不打开右键菜单、不进入详情：
  - 未收藏：空心星，颜色 `BrushCocoa400`。
  - 已收藏：实心星，颜色 `BrushOrange500`，按钮底色 `BrushOrange100`。
- 星标使用 38×38 矢量按钮，具体状态、hover 和事件路由以 `INSTANCE_UI_POLISH_SPEC.md` §3 为准。
- 点击星标不能触发行点击 / 打开详情，必须 `e.Handled = true`。
- 切换时做 160ms 缩放动画（0.8 → 1.15 → 1）；初次渲染不做动画。
- 成功不弹 Toast（避免噪音）；失败回滚并 Toast「收藏失败，请重试」。
- 收藏状态写入 `library.json` 的 `InstanceOverride.IsFavorite`，立即持久化。
- 收藏夹计数实时更新。
- 在“收藏夹”视图中取消收藏：该行 150ms 淡出后移除；如果移除最后一条，显示收藏夹空状态。
- 在“全部实例”中收藏：星标立即填充，左侧「收藏夹」数字立即变化；默认按名称排序时该行不置顶、不跳位，避免打断浏览。排序规则以 `docs/INSTANCE_LIST_SORT_SPEC.md` 为准。

### 8.2 视觉规格

| 属性 | 未收藏 | 已收藏 |
| --- | --- | --- |
| 按钮尺寸 | 38×38 | 38×38 |
| 图标 | 20px 空心星（矢量） | 20px 实心星（矢量） |
| 图标色 | `BrushCocoa400` | `BrushOrange500` |
| 背景 | 透明 | `BrushOrange100` |
| 悬停背景 | `BrushCream200` | `BrushOrange200` |
| Tooltip | 「收藏」 | 「取消收藏」 |
| Automation Name | `收藏 {实例名}` | `取消收藏 {实例名}` |

详情页 Hero 中也放一个 40×40 的收藏按钮，状态同步。

### 8.3 排序

默认「名称」升序，使用自然排序比较名称中的数字段，必须满足 `26.1 > 1.21`、`1.20 > 1.12`、`1.10.2 > 1.9`。可选字段：

1. 名称（默认，升序）
2. 游戏版本（默认降序，最新版本在前）
3. 模组加载器（按固定加载器分组，同组内版本降序）
4. 最近启动（默认降序，从未启动在最后）
5. 实例来源（按来源顺序，其次名称）

排序控件为搜索框右侧的 `ChocoComboBox` + 升序 / 降序按钮，禁止系统原生 ComboBox 样式。损坏实例、未知版本和无法解析的项始终排在列表末尾；“收藏夹”视图使用当前排序，默认同样是名称升序，不再默认按 `LastLaunchedAt` 排序。完整规则、尺寸、颜色和验收用例见 `docs/INSTANCE_LIST_SORT_SPEC.md`。

---

## 9. 实例右键菜单

### 9.1 菜单结构

右键实例行 / 点击行尾 `⋯` 都打开同一个菜单。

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
│  🗑   删除该实例          [Shift+左键]│
└──────────────────────────────────────┘
```

菜单项顺序固定。收藏只通过行尾星标操作，右键菜单不再包含“收藏 / 取消收藏”，避免交互路径歧义。菜单底部增加独立的浅红色危险项「删除该实例」，普通点击二次确认，`Shift + 左键`跳过确认直接移入回收站；具体样式和删除流程以 `INSTANCE_DETAILS_SPEC.md` §6 为准。

### 9.2 菜单项行为

| 菜单项 | 启用条件 | 行为 |
| --- | --- | --- |
| 启动该实例 | 实例 `Ready` / `Warning`；未在运行 | 调 `IInstanceLaunchService.LaunchAsync`；当前注入占位服务，显示信息级提示「启动核心尚未接入，本版本仅完成实例管理。」 |
| 改名… | 总是可用（损坏实例也可改显示名） | 打开改名弹窗，只改显示名称 |
| 打开实例所在文件夹 | 实例目录存在 | Explorer 打开 `versions\<folderName>` 目录 |
| 用 VS Code 打开 | VS Code 已检测到 | `Code.exe --reuse-window "<实例目录>"`；失败时 Toast 并重新检测 |
| 实例设置… | 总是可用 | 进入详情页的「设置」页签 |
| 复制实例路径 | 实例目录存在 | 复制完整路径到剪贴板 |
| 删除该实例 | 实例未运行 | 普通点击打开二次确认；`Shift + 左键`跳过确认并移入回收站；文件夹不存在时改为「从实例库移除」 |

### 9.3 视觉规格

- 宽 264，最小高 0，背景 `BrushCream50`，1px `BrushCream300` 边框，圆角 12，`ShadowMedium`。
- 内边距 6；普通菜单项高 36，圆角 8，左内边距 10，右内边距 10。
- 图标列 20，图标 16，文字 13/500，图标与文字间距 8。
- 右侧 accessory（「未安装」徽章）宽度自适应。
- 「删除该实例」高 40，浅红底 `BrushDangerSoft`、1px `BrushDangerBorder`、红色垃圾桶图标、13/600 红字；与普通项之间用分隔线隔开，具体见 `INSTANCE_DETAILS_SPEC.md` §6.2。
- 悬停：背景 `BrushCream200`；按下：`BrushCream300`。
- 分割线 1px `BrushCream300`，上下 4。
- 打开动画：120ms 淡入 + 4px 上移，禁止弹跳。
- 菜单位置：鼠标点右下方；靠近屏幕边缘时自动翻转。

### 9.4 VS Code 禁用状态（重点）

这是本迭代必须明确验收的状态。

未安装 VS Code 时：

- `MenuItem.IsEnabled = false`，鼠标点击无效，键盘上下键跳过。
- 文字颜色 `BrushCocoa400`（`#96704F`），图标颜色 `BrushCocoa300`（`#B99272`）。
- 背景保持 `BrushCream50`，**没有悬停高亮**。
- 右侧显示小徽章「未安装」：
  - 背景 `BrushCream200`。
  - 文字 `BrushTextTertiary`，11/500。
  - 圆角 6，内边距 5×2。
- 整项不透明度保持 100%，不要用 40% 透明度把文字变得不可读；用颜色 + 徽章 + 无悬停共同表达禁用。
- 必须显示 Tooltip（WPF 默认禁用项不显示，需要 `ToolTipService.ShowOnDisabled="True"`）：
  > 未检测到 Visual Studio Code。安装后重启 Choco，或在「设置 → 工具」中指定 Code.exe。
- Automation HelpText 与 Tooltip 相同。

已安装时：

- 文字 `BrushTextPrimary`，图标 `BrushCocoa600`。
- 悬停 `BrushCream200`。
- 不显示「未安装」徽章。
- Tooltip：「在 VS Code 中打开此实例文件夹」。

WPF 样式提示：

```xml
<MenuItem Header="用 VS Code 打开"
          IsEnabled="{Binding IsVsCodeAvailable}"
          ToolTipService.ShowOnDisabled="True"
          ToolTip="未检测到 Visual Studio Code。安装后重启 Choco，或在「设置 → 工具」中指定 Code.exe。">
  <MenuItem.Style>
    <Style TargetType="MenuItem" BasedOn="{StaticResource ChocoMenuItem}">
      <Style.Triggers>
        <Trigger Property="IsEnabled" Value="False">
          <Setter Property="Foreground" Value="{StaticResource BrushCocoa400}" />
        </Trigger>
      </Style.Triggers>
    </Style>
  </MenuItem.Style>
</MenuItem>
```

如果自定义 `MenuItem` 模板，必须让模板中的 TextBlock 使用 `{TemplateBinding Foreground}`，否则 Trigger 不会生效。

### 9.5 VS Code 检测

检测顺序（按优先级）：

1. 用户在设置中手动指定的路径（`Settings.VsCodePath`），必须是存在的 `Code.exe`。
2. `HKCU\Software\Microsoft\Windows\CurrentVersion\App Paths\code.exe` 的默认值。
3. `HKLM\Software\Microsoft\Windows\CurrentVersion\App Paths\code.exe` 的默认值。
4. `%LOCALAPPDATA%\Programs\Microsoft VS Code\Code.exe`。
5. `%ProgramFiles%\Microsoft VS Code\Code.exe`。
6. `%ProgramFiles(x86)%\Microsoft VS Code\Code.exe`。
7. `where.exe code` 找到的 `code.cmd`，推导同目录/上级目录的 `Code.exe`。
8. `%LOCALAPPDATA%\Microsoft\WindowsApps\code.exe`。

规则：

- 启动应用时异步检测一次，结果缓存；不要每次右键都查注册表。
- 设置页修改路径后立即重新检测。
- 缓存超过 5 分钟可在下次打开菜单时后台刷新，但不阻塞菜单显示。
- 找到 `code.cmd` 但没有 `Code.exe` 时，可以用 `cmd.exe /d /s /c ""code.cmd" "路径""` 启动，必须正确加引号；优先使用 `Code.exe`。
- 文件存在但不可执行 / 路径无效：按未安装处理，并让设置页显示原因。
- 不使用 VS Code 官方 Logo 作为图标，避免商标问题；用通用 `</>` 代码括号图标。

### 9.6 打开实例文件夹

- 使用 `explorer.exe` 打开实例目录本身，而不是父目录。
- 如果目录不存在：菜单项禁用（右侧显示「路径不存在」），并在 Tooltip 说明可能被移动。
- 只允许打开已注册文件夹下的路径；不要把用户输入拼进命令行。
- 打开成功不弹 Toast；失败用错误 Toast。

### 9.7 改名弹窗

尺寸 440×260，标题「改名」。

内容：

- 说明：「只修改 Choco 中显示的实例名称，不会重命名磁盘文件夹。」
- 输入框：预填当前显示名称，自动聚焦并全选。
- 计数：`0 / 40`，实时更新。
- 校验：trim 后 1–40 字符；不能全是空白；允许中文、空格、标点；不允许换行。
- 辅助链接「恢复默认名称」：把输入框填回版本文件夹名。
- 底部：取消（Secondary）/ 保存（Primary，非法时禁用）。

保存后：

- 更新 `InstanceOverride.DisplayName`。
- 行、详情 Hero、首页卡片同步刷新。
- 不修改 `library.json` 以外的文件。
- 如果输入与默认文件夹名相同，可将 `DisplayName` 设为 `null`，减少冗余。

---

## 10. 实例详情页

### 10.1 导航与状态保留

- 点击实例行进入详情页；详情页仍在 `PageHost` 内，不新开窗口。
- 顶部显示面包屑：`实例库 / 全部实例 / 暖暖生存`，左侧 32×32 返回箭头。
- 返回时恢复：
  - 之前选中的智能视图 / 文件夹。
  - 搜索词、筛选、排序。
  - 列表滚动位置。
  - 右键菜单不保留。
- 进入详情页不改变全局侧栏选中项（仍是「实例」）。
- 从首页点击实例卡片也进入同一详情页；实例页需要提供 `OpenInstance(instanceKey)` 方法给 `MainWindow` 调用。

### 10.2 详情页布局

```text
← 实例库 / 全部实例 / 暖暖生存

┌────────────────────────────────────────────────────────────────────┐
│  [icon 64]  暖暖生存                             [启动游戏] [打开文件夹] │
│             1.20.1 · Fabric 0.15.11 · 主文件夹          [VS Code] ☆ ⋯ │
│             E:\Minecraft\.minecraft\versions\1.20.1-fabric          │
└────────────────────────────────────────────────────────────────────┘

  概览   设置   模组   资源   存档   日志   导出
  ─────
  ┌──────────────────────────────────────────────────────────────┐
  │ 概览内容 / 设置内容                                           │
  └──────────────────────────────────────────────────────────────┘
```

- Hero 高 196，圆角 20，深可可渐变 `linear-gradient(135deg, #452E21 0%, #33211A 60%, #241610 100%)`，可叠加 6% 橙色像素纹理。
- Hero 内边距 24；图标 64，圆角 16，2px 奶油描边；名称 26/700 奶油色；元信息 13px 奶油 75%。
- Hero 右侧操作：Primary「启动游戏」高 40；Secondary「打开文件夹」高 40；VS Code Secondary 高 40；星标 40×40；更多 40×40。
- 窗口 <1180 时，VS Code 按钮收成 40×40 图标按钮，Tooltip 保留完整文案。
- Hero 下方页签栏高 56，容器背景 `BrushCream200`、圆角 12、内边距 4；页签项高 44，字号 15/600，选中为 `BrushOrange500` 胶囊 + `BrushTextOnDark` 文字。具体样式以 `INSTANCE_DETAILS_SPEC.md` §4 的 `ChocoTabControl` / `ChocoTabItem` 为准。
- 页签栏固定，只有下方内容滚动；不要让整个详情页（含 Hero）一起滚到看不见页签。

页签优先级：

| 页签 | 优先级 | 本迭代内容 |
| --- | --- | --- |
| 概览 | P0 | 实例信息、两张统计卡、快捷操作卡、描述 |
| 设置 | P0 | 基本信息、启动、内存、账户/服务器、高级；不再包含“高级管理”文件夹按钮组 |
| 模组 | P1 | 搜索、筛选、启用/禁用、打开文件夹、从文件安装 |
| 资源 | P1 | 子页签「资源包 / 光影」；列表、打开文件夹、删除（回收站） |
| 存档 | P1 | 世界列表、大小、最后修改、打开文件夹 |
| 日志 | P2 | 读取 latest.log，级别过滤、搜索、复制 |
| 导出 | P2 | PCL 式整合包导出；本迭代只保留入口或隐藏 |

**P0 不要渲染 P1/P2 页签**，避免用户点进去看到空白。等对应阶段实现后再加入，保证每个可见页签都有内容。

### 10.3 概览页

本轮概览页布局以 `docs/INSTANCE_DETAILS_SPEC.md` §2–§3 为准：

- **实例信息卡（全宽）**：版本文件状态、实例路径、最后启动、占用空间、描述。路径行提供「复制」图标按钮；**不再显示来源文件夹**。
- **统计卡（两列等宽）**：
  - `Minecraft 版本`：显示解析出的游戏版本，如 `1.21.1`，不能用实例文件夹名冒充。
  - `加载器`：显示 `LoaderDisplay`，如 `NeoForge 21.1.247`；解析不到版本时只显示加载器名。
- **快捷操作卡（通栏）**：固定 10 个按钮：
  - 打开实例文件夹、复制实例路径、打开存档、打开 Mod、打开资源包、打开光影包、打开配置、打开日志、打开投影（`schematics`）、打开截图。
  - 使用 `WrapPanel` 自动换行；子目录不存在时创建空目录后打开；实例根目录不存在时禁用文件夹按钮。
  - 具体按钮尺寸、颜色、目录解析和验收见 `INSTANCE_DETAILS_SPEC.md` §3。
- **启动速览卡（如当前版本已实现）**：可保留在实例信息卡右侧或统计卡下方；Java、内存、版本隔离、账户信息可按原设计展示，但不得挤占快捷操作卡。
- **最近日志卡（P2）**：深可可面板，显示最后 5 行；本迭代可以隐藏。

设置页底部不再有「高级管理」文件夹按钮组；原文件夹操作全部迁到上述快捷操作卡。P1 的物理重命名 / 导出启动脚本如未实现，不要留下空卡片。

### 10.4 设置页总体布局

- 顶部信息条：「这些设置只对当前实例生效，不会影响其他实例。」
- 信息条使用 info-soft 背景 `#E4EDF2`，文字 `BrushInfo`，圆角 12，内边距 12×10，左侧信息图标。
- 设置卡片纵向排列，卡片间距 16；每张卡片：
  - 背景 `BrushCream50`，1px `BrushCream300`，圆角 16，内边距 24。
  - 标题 16/600；右侧可放「恢复默认」Ghost 文字按钮。
  - 表单行：左侧标签宽 140，右侧控件自适应；行最小高 48。
  - 帮助文字 12px `BrushTextTertiary`，位于控件下方，间距 4。
  - 同一行多个控件用 12px 间距。
- 小于 1100 窗口时，标签宽度降到 120；不要改成上下堆叠，除非窗口 < 1024（本项目最小 1024）。
- 底部不需要“保存”按钮；自动保存。设置页顶部右侧显示保存状态：
  - 「保存中…」带小旋转图标。
  - 「已自动保存」`BrushSuccess` 小对勾，2 秒后淡出。
  - 保存失败：红色行内条 + 「重试」按钮。

自动保存规则：

- 开关、下拉、单选：变化后立即保存。
- 文本输入：500ms 防抖后保存。
- 滑块：拖动结束后保存（`Thumb.DragCompleted`）；拖动中只更新数值显示。
- 离开页面 / 切换实例前 flush 未保存的文本；保存失败时弹「设置尚未保存，仍要离开吗？」。
- 每次保存只写当前实例的 `InstanceOverride`，不要整库重写导致其他实例的未保存改动丢失（可以整库原子写，但必须先合并内存状态）。

“跟随全局”的默认值：

- 本迭代全局设置页尚未完整接入时，使用内置默认值：默认内存 4096 MB、Java 自动选择、版本隔离开启、内存优化开启。
- 这些默认值集中放在 `GlobalLaunchDefaults`（可先并入 `InstanceLibrary.Defaults`），不要在多个页面里散落硬编码。
- 全局设置页接入后，`Inherit` 项从该对象读取；实例页只负责显示和保存“跟随全局”的选择，不复制全局值。

### 10.5 基本信息

| 字段 | 控件 | 默认 | 说明 / 校验 |
| --- | --- | --- | --- |
| 显示名称 | TextBox | 版本文件夹名 | 1–40 字符；只影响 Choco 显示 |
| 描述 | 多行 TextBox | 空 | 最多 200 字符；显示在概览 |
| 图标 | 预设图标网格 | 自动 | 8 个预设 +「自动」；自定义 P1 |
| 收藏 | Toggle / CheckBox | 关闭 | 与星标同步 |
| 文件夹名称 | 只读文本 | 版本文件夹名 | 旁边「在资源管理器中显示」 |
| 实例路径 | 只读文本 + 复制 | — | 等宽字体 12 |

图标预设（P0 可只做 Auto + 6 个）：

- 自动、原版、Forge、NeoForge、Fabric、Quilt、OptiFine、自定义（P1）。
- 预设图标尺寸 40×40，选中 2px `BrushOrange500` 描边，圆角 10。

### 10.6 启动选项（参考 PCL `PageInstanceSetup.xaml` 的「启动选项」）

| 字段 | 控件 | 选项 / 默认 | 说明 |
| --- | --- | --- | --- |
| 版本隔离 | 三段单选 / Segmented | 跟随全局 / 开启 / 关闭，默认跟随全局 | 开启后存档、Mod、资源包等与实例独立；关闭则与其他关闭隔离的版本共享 |
| 游戏窗口标题 | TextBox | 空 = 跟随全局 | 最多 100 字符；支持后续替换标记 |
| 自定义信息 | TextBox | 空 = 跟随全局 | 显示在游戏主界面左下 / F3；新版本 MC 可能已移除 |
| Java | 单选组 | 自动选择 | 见下方 Java 子项 |
| Java 版本范围 | TextBox | 空 | 仅「自动选择指定版本范围」时显示；格式如 `[17,25)` |
| Java 路径 | 路径选择器 | 空 | 仅「使用指定的 Java」时显示；校验文件存在 |
| 实例内 Java | 只读提示 | — | 选择「使用版本文件夹中的 Java」时提示会搜索实例目录 |

Java 选项（与 PCL 对齐，但只保留四种）：

1. 自动选择（推荐）。
2. 自动选择指定版本的 Java（显示版本范围输入）。
3. 使用版本文件夹中的 Java。
4. 使用指定的 Java（显示路径选择 + 检测到的版本）。

辅助行为：

- 「重新检测 Java」文字按钮，扫描 `JAVA_HOME`、PATH、注册表和常见安装目录，返回 Java 8/17/21/25 等版本列表。
- 如果实例 JSON 的 `javaVersion.majorVersion` 存在，显示提示「此版本建议 Java {n}」。
- Java 路径无效时，行内错误「找不到该 Java，请重新选择」；不保存无效值。

### 10.7 内存分配（参考 PCL `PageInstanceSetup.xaml` 的「内存分配」）

| 字段 | 控件 | 默认 | 说明 |
| --- | --- | --- | --- |
| 内存模式 | 单选 | 跟随全局 | 跟随全局 / 自动配置 / 自定义 |
| 分配内存 | Slider + 数值 | 4096 MB | 仅自定义显示；1024–32768 MB，步长 256 |
| 内存优化 | 下拉 | 跟随全局 | 跟随全局 / 开启 / 关闭 |

内存可视化：

- 横向堆叠条，高 8，圆角 4。
- 分段：系统已用（`BrushCocoa300`）、游戏分配（`BrushOrange500`）、剩余（`BrushCream200`）。
- 下方文字：`系统 16 GB · 已用 6.2 GB · 游戏分配 4 GB`，12px。
- 当分配超过物理内存的 80% 时，显示 warning 提示「分配内存过高，可能导致系统卡顿」，但允许保存（除非超过物理内存）。

推荐值：

- 自动配置：`max(2048, min(8192, 物理内存 / 2))`，按 256 取整。
- 默认自定义值 4096 MB。

### 10.8 账户与服务器

| 字段 | 控件 | 默认 | 说明 |
| --- | --- | --- | --- |
| 登录账户 | 下拉 | 默认账户 | 列出已登录的 Microsoft 账户；当前无账户时显示「尚未登录」+「去登录」 |
| 自动进入服务器 | TextBox | 空 | 格式 `host` 或 `host:port`；端口 1–65535 |

明确边界：

- 不实现 PCL 的「统一通行证」「Authlib Injector / LittleSkin」「仅离线」等登录方式。
- Choco 的账户体系只使用 Microsoft OAuth；第三方认证需要单独的安全评审，本迭代不接入。
- 账户下拉当前可以是禁用状态并显示「登录功能接入后可用」，但不要伪造账户列表。

### 10.9 高级选项（参考 PCL `PageInstanceSetup.xaml` 的「高级选项」）

默认折叠。卡片标题「高级选项」，右侧 chevron；展开后显示警告条：

> 不正确的参数可能导致游戏无法启动。不确定时请保持默认值。

| 字段 | 控件 | 默认 | 说明 |
| --- | --- | --- | --- |
| Java 虚拟机参数 | 多行 TextBox | 空 | 最多 4000 字符；等宽字体；空 = 跟随全局 |
| 游戏参数 | 多行 TextBox | 空 | 最多 1000 字符；直接拼在启动参数末尾 |
| 内存管理 / GC | 下拉 | 跟随全局 | 跟随全局 / 自动 / G1GC / ZGC / 自定义 |
| 启动前执行命令 | TextBox | 空 | 最多 1000 字符；当前只保存，不执行 |
| 等待命令执行完成后再继续启动 | CheckBox | 关闭 | 与上一项联动 |
| 禁止更新 Mod | CheckBox | 关闭 | P1 下载核心接入后生效 |
| 关闭文件校验 | CheckBox | 关闭 | 高级；默认关闭 |
| 禁用 Java Launch Wrapper | CheckBox | 关闭 | 高级；默认关闭 |
| 禁用 LWJGL Unsafe Agent | CheckBox | 关闭 | 高级；默认关闭 |
| 分辨率 | 两个数字输入 + 全屏 CheckBox | 854×480 / 否 | 宽高 320–7680；全屏时禁用宽高 |
| 恢复本节默认值 | Ghost 按钮 | — | 二次确认后重置本卡片 |

说明：

- 当前没有启动核心，以上字段只持久化，不执行。UI 不要显示“已应用”之类误导文案。
- 启动前命令属于高风险功能；在启动核心实现时必须单独确认，本迭代不执行任意命令。

### 10.10 高级工具（P1）

设置页不再包含「打开实例文件夹 / 复制实例路径 / 打开存档 / 打开 Mod / 打开截图」等文件夹按钮。它们全部迁到概览页的「快捷操作」卡，见 `INSTANCE_DETAILS_SPEC.md` §3。

如实现 P1，可在设置页底部放一个默认折叠的「高级工具」卡，仅保留：

| 操作 | 优先级 | 行为 |
| --- | --- | --- |
| 重命名版本文件夹… | P1 | 物理重命名版本目录和 JSON；见 §10.11 |
| 导出启动脚本 | P1 | 生成 `.bat`；启动核心接入后可用 |
| 补全文件 | P2 | 依赖下载核心；本迭代禁用 |

删除实例不在设置页，统一走实例右键菜单，见 §10.12 和 `INSTANCE_DETAILS_SPEC.md` §6。

### 10.11 物理重命名版本文件夹（P1）

只有设置页「高级工具」提供，和右键“改名”区分：

- 右键改名 = 显示名称，安全。
- 高级工具“重命名版本文件夹” = 真正改磁盘。

要求：

- 实例未运行；否则禁用并提示「请先关闭游戏」。
- 新名称校验 Windows 合法目录名：不能包含 `<>:"/\|?*`，不能是 `CON`、`PRN`、`AUX`、`NUL`、`COM1`…`LPT9` 等保留名，长度 1–64。
- 目标目录不能已存在。
- 按 PCL 的做法：
  1. 重命名 `versions\<旧名>` → `versions\<新名>`。
  2. 重命名 `<旧名>.jar`、`<旧名>-natives`（如果存在）。
  3. 更新版本 JSON 的 `id` 为 `新名`，并把 JSON 文件改名为 `<新名>.json`。
  4. 迁移 `library.json` 中的 `InstanceOverride` 键。
- 操作前弹确认，明确「会修改磁盘文件，建议先备份」。
- 失败时尽量回滚；不能回滚时保留旧数据并显示具体错误，不要静默吞异常。
- 该功能不影响 PCL 的 `PCL\Setup.ini`。

### 10.12 删除实例（P0）

- 入口：实例右键菜单底部「删除该实例」，浅红底、红字、垃圾桶图标，独立成组。视觉规格见 `INSTANCE_DETAILS_SPEC.md` §6.2。
- 普通左键点击：打开 `DeleteInstanceDialog` 二次确认；默认焦点在「取消」，不默认执行删除。
- `Shift + 左键`：跳过确认直接删除；仍然移入 Windows 回收站，不永久删除。
- 实例未运行才能删除；运行中禁用并提示「请先关闭游戏」。
- 实例文件夹不存在时，菜单项改为「从实例库移除」，只清理 `library.json` 记录。
- 删除文案必须写清楚：
  > 将把整个实例文件夹移到回收站，包括 Mod、资源包、光影包、配置、日志、投影和版本隔离存档。共享存档不会受影响。
- 不要求输入实例名称；用明确的危险色 + 二次确认 + 默认聚焦取消来防误触。
- 删除到回收站，不直接永久删除（使用 `Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(..., RecycleOption.SendToRecycleBin)`）。
- 删除成功后：清理 `library.json` 中该实例的覆盖数据、收藏状态和设置；返回实例库；Toast「实例已移到回收站」。
- 删除失败：保留记录，显示错误原因，不清空行。
- 完整流程、弹窗布局和事件路由见 `INSTANCE_DETAILS_SPEC.md` §6。

---

## 11. 模组 / 资源 / 存档 / 日志 / 导出（P1–P2）

这些页签不是 P0 验收项，但必须按下面的结构实现，避免后续返工。

### 11.1 模组（P1）

工具栏：

- 搜索框 240×36，占位「搜索 Mod」。
- 筛选胶囊：全部 / 已启用 / 已禁用 / 可更新（可更新 P2）。
- 右侧：「打开文件夹」「从文件安装…」；「下载新 Mod」在下载核心接入前隐藏。
- 底部信息：`共 24 个 Mod · 已启用 22 个`。

列表行：

- 高 64；左侧 Switch 启用；图标 32（加载器/默认方块）；名称 14/600 + 文件名 12px 次级；版本标签；右侧更多菜单。
- 禁用行整体 55% 透明度，不加删除线。
- 多选：行首 CheckBox；选中后底部浮条「已选 3 个」+ 启用 / 禁用 / 删除 / 取消。

文件规则：

- 只扫描实例解析后的 `mods` 目录中的 `.jar` 和 `.jar.disabled`，不递归子目录。
- 启用：`foo.jar.disabled` → `foo.jar`。
- 禁用：`foo.jar` → `foo.jar.disabled`。
- 删除：移到回收站，二次确认。
- 从文件安装：多选 `.jar`，复制到 `mods`；同名文件提示覆盖 / 跳过。
- 版本隔离关闭时，`mods` 目录是游戏根目录下的 `mods`；UI 中要显示实际路径 Tooltip。

### 11.2 资源（P1）

子页签：资源包 / 光影。

- 列表：图标 40、名称 14/600、文件大小、最后修改；操作「打开文件夹」「删除」。
- 顶部信息条：「资源包与光影需在游戏内启用；启动器只负责安装与文件管理。」
- 不修改 `options.txt` 的启用状态。
- 光影提示：Iris 需要 Fabric/NeoForge；OptiFine 需要对应版本。

### 11.3 存档（P1）

- 读取 `saves` 下的世界文件夹。
- 世界卡片 2–3 列：无缩略图时用像素占位；世界名 14/600；大小/最后修改 12px。
- 操作：打开文件夹；备份（P2）。
- 空状态：「这个实例还没有存档」+「启动游戏创建一个世界吧」。
- 版本隔离关闭时，存档路径为根目录 `saves`，需在标题旁注明。

### 11.4 日志（P2）

- 深可可面板铺满内容区，高 480；等宽 12/20，奶油文字 88%。
- ERROR `#F2A08F`，WARN `#F5C97A`。
- 顶部：级别筛选、搜索、复制、打开日志文件夹、自动滚动开关。
- 读取 `latest.log` 使用 `FileShare.ReadWrite`，不要锁文件。
- 自动刷新默认开，2s 间隔；用户滚动查看历史时暂停自动滚动。

### 11.5 导出（P2）

参考 PCL `PageInstanceExport.xaml`，但本迭代只保留入口/隐藏。实现时的最小字段：

- 名称、版本、作者、描述。
- 包含项：Mod、禁用 Mod、config、资源包、光影、存档、截图、`options.txt`、`servers.dat`、启动脚本。
- 格式：`.zip`；`.mrpack` 更后。
- 导出前显示预计大小；不包含账号 token、日志中的敏感信息。
- 不把 PCL 的完整导出页面照搬；按 Choco 的卡片式布局重做。

---

## 12. 状态、反馈与文案

### 12.1 Toast

沿用现有壳层 Toast，位置右下，最多同时 3 条，4 秒自动消失。

本迭代使用 Toast 的场景：

| 场景 | 类型 | 文案 |
| --- | --- | --- |
| 添加文件夹成功 | success | 「已添加 2 个文件夹，读取到 18 个实例」 |
| 文件夹重复 | info | 「该文件夹已经在实例库中」 |
| 移出文件夹 | success | 「已移出实例库，磁盘文件未受影响」 |
| 收藏失败 | danger | 「收藏失败，请重试」 |
| 改名成功 | success | 「实例名称已更新」 |
| 打开文件夹失败 | danger | 「无法打开文件夹，请检查路径是否存在」 |
| VS Code 启动失败 | danger | 「无法启动 VS Code，请在设置中检查路径」 |
| 启动核心未接入 | info | 「启动核心尚未接入，本版本仅完成实例管理。」 |
| 设置保存失败 | danger | 「设置保存失败，请重试」 |

不要为每次收藏成功弹 Toast。

### 12.2 行内错误条

用于文件夹失联、扫描失败、设置保存失败：

- 背景 `#F8E4DE`（danger-soft），边框 `#EBC3B9`，圆角 12，内边距 12×10。
- 左侧 18px 错误图标；文字 13px；右侧操作按钮。
- 同一条错误不要堆叠超过 2 个；多个失败文件夹合并为「2 个文件夹扫描失败」。

### 12.3 空状态与骨架屏

按 §7.5 执行。骨架屏只在加载超过 300ms 后显示，避免快速扫描时闪烁。

### 12.4 模态框通用规范

- 遮罩 `rgba(36,22,16,.45)`，点击遮罩关闭；有未保存内容时二次确认。
- 面板 `BrushCream50`，圆角 20，`ShadowMedium`，内边距 24。
- 标题 20/600；描述 13/400 `BrushTextSecondary`；右上角关闭按钮 32×32。
- 底部操作栏右对齐：取消在左，主按钮在右，间距 12。
- Esc 关闭；打开时焦点进入第一个可操作元素；关闭后回到触发按钮。
- 新建的添加文件夹、改名、确认弹窗都必须用自定义无边框 Window，与现有 `CreateProfileDialog` 的圆角/遮罩风格一致，不要用系统 MessageBox（现有删除流程可以后续替换）。

### 12.5 统一文案表

| 位置 | 文案 |
| --- | --- |
| 页头副标题 | 管理这台设备上的游戏实例。 |
| 源栏标题 | 实例库 |
| 智能视图 | 全部实例 / 收藏夹 |
| 源栏分组 | 游戏文件夹 |
| 添加按钮 | 添加文件夹 |
| 工具栏标题 | 全部实例 / 收藏夹 / {文件夹名} |
| 计数 | 共 {n} 个实例 / 共 {n} 个收藏 |
| 搜索占位 | 搜索实例、版本或加载器 |
| 加载器筛选 | 全部加载器 |
| 排序 | 名称（默认） / 游戏版本 / 模组加载器 / 最近启动 / 实例来源 |
| 排序方向 | 当前按{字段}升序，点击改为降序 / 当前按{字段}降序，点击改为升序 |
| 右键菜单 | 启动该实例 / 改名… / 打开实例所在文件夹 / 用 VS Code 打开 / 实例设置… / 复制实例路径 / 删除该实例 |
| 加载器显示 | `NeoForge 21.1.247`（无版本时只显示 `NeoForge`） |
| VS Code 禁用徽章 | 未安装 |
| VS Code Tooltip | 未检测到 Visual Studio Code。安装后重启 Choco，或在「设置 → 工具」中指定 Code.exe。 |
| 空文件夹 | 这个文件夹里还没有实例 |
| 收藏空状态 | 收藏夹还是空的 |
| 详情页页签 | 概览 / 设置 / 模组 / 资源 / 存档 / 日志 / 导出 |
| 设置信息条 | 这些设置只对当前实例生效，不会影响其他实例。 |
| 自动保存 | 保存中… / 已自动保存 / 保存失败 |
| 删除确认 | 将把整个实例文件夹移到回收站，包括 Mod、资源包、光影包、配置、日志、投影和版本隔离存档。共享存档不会受影响。 |

标点统一使用中文全角；英文技术名词（VS Code、Java、Mod、Fabric、Forge、NeoForge、Quilt、OptiFine）保持原样。

---

## 13. 首页联动

实例数据换成真实扫描结果后，首页不能继续读旧的 `ProfileStore`。

### 13.1 我的实例

- 首页「我的实例」使用 `InstanceCatalog` 的内存缓存。
- 如果缓存为空且首次扫描仍在进行，显示 2 条实例骨架行，不要立刻显示“没有实例”；扫描完成后再切换到内容或空状态。
- 订阅 `InstanceCatalog.Changed`，扫描完成 / 收藏变化后刷新首页，不需要用户手动切页。
- 数量显示真实实例数；没有实例时保留现有空状态，但主按钮从「新建实例」改为「添加文件夹」。
- 首页卡片最多显示 6 个；优先收藏、最近启动。
- 卡片内容：
  - 名称（显示名称优先）。
  - 元信息：`1.20.1 · Fabric · 主文件夹`。
  - 状态：可用 / 无法读取。
- 点击卡片进入实例详情；点击播放按钮调用同一个启动占位服务。
- 不再显示「空白配置 · 尚未安装游戏文件」——真实实例是扫描出来的，不会出现这种旧文案。

### 13.2 快速启动 Hero

- 选择规则：
  1. 有 `LastLaunchedAt` 的实例中取最近一个。
  2. 否则取收藏中第一个。
  3. 否则取扫描结果第一个。
- 没有实例时：Hero 显示「添加你的第一个游戏文件夹」，主按钮「添加文件夹」。
- 有实例时：显示名称、版本、加载器、来源文件夹；「启动游戏」调用占位服务；「查看实例」进入详情。
- 不伪造“上次游玩”时间；没有记录就不显示。

### 13.3 导航

- 首页「查看全部」→ 实例页。
- 首页实例卡片 → 实例详情。
- 全局搜索按钮 → 实例页（保持现有行为）。
- 首页新增「添加文件夹」入口时，直接打开同一添加弹窗；添加成功后刷新首页缓存。

---

## 14. WPF 实现结构

### 14.1 新增 / 修改文件

建议文件结构：

```text
src/ChocoMinecraftLauncher/
  Models/
    GameFolder.cs
    MinecraftInstance.cs
    InstanceOverride.cs
    InstanceSettings.cs
    InstanceLibrary.cs
    LegacyProfile.cs
  Services/
    IInstanceLibraryStore.cs
    JsonInstanceLibraryStore.cs
    IInstanceScanner.cs
    InstanceScanner.cs
    IInstanceCatalog.cs
    InstanceCatalog.cs
    IVsCodeLocator.cs
    VsCodeLocator.cs
    IInstanceLaunchService.cs
    UnavailableInstanceLaunchService.cs
    IInstanceActionService.cs
    InstanceActionService.cs
  ViewModels/
    InstanceLibraryViewModel.cs
    InstanceDetailViewModel.cs
  Views/Instances/
    InstanceLibraryView.xaml
    InstanceLibraryView.xaml.cs
    InstanceDetailView.xaml
    InstanceDetailView.xaml.cs
    AddFoldersDialog.xaml
    AddFoldersDialog.xaml.cs
    RenameInstanceDialog.xaml
    RenameInstanceDialog.xaml.cs
  Styles/
    InstanceStyles.xaml
    Icons.xaml
```

修改：

- `App.xaml`：合并 `InstanceStyles.xaml` / `Icons.xaml`；补充语义色 soft brush。
- `App.xaml.cs`：构造 `JsonInstanceLibraryStore`、`InstanceScanner`、`InstanceCatalog`、`VsCodeLocator`、`UnavailableInstanceLaunchService`。
- `MainWindow.xaml.cs`：把 `BuildInstancesPage` 替换为缓存 `InstanceLibraryView`；首页改为读 `InstanceCatalog`；提供 `OpenInstance(key)` 路由。
- 保留 `LauncherProfile` / `JsonProfileStore` 仅用于旧数据迁移和旧版条目，不要删除。

### 14.2 服务接口

```csharp
public interface IInstanceLibraryStore
{
    Task<InstanceLibrary> LoadAsync(CancellationToken ct = default);
    Task SaveAsync(InstanceLibrary library, CancellationToken ct = default);
}

public interface IInstanceScanner
{
    Task<FolderScanResult> ScanFolderAsync(GameFolder folder, CancellationToken ct = default);
}

public sealed record FolderScanResult(
    GameFolder Folder,
    IReadOnlyList<MinecraftInstance> Instances,
    string? Error);

public interface IInstanceCatalog
{
    IReadOnlyList<MinecraftInstance> Instances { get; }
    Task RefreshAsync(bool force, CancellationToken ct = default);
    event EventHandler? Changed;
}

public interface IVsCodeLocator
{
    Task<VsCodeInstallation?> DetectAsync(CancellationToken ct = default);
    Task<bool> OpenFolderAsync(string folderPath, CancellationToken ct = default);
}

public sealed record VsCodeInstallation(string ExecutablePath, string Source);

public interface IInstanceLaunchService
{
    bool IsAvailable { get; }
    Task<LaunchResult> LaunchAsync(MinecraftInstance instance, CancellationToken ct = default);
}
```

`UnavailableInstanceLaunchService`：

- `IsAvailable => false`。
- `LaunchAsync` 返回 `LaunchResult.Unavailable("启动核心尚未接入")`。
- UI 显示信息 Toast / 信息弹窗，不显示“启动失败”红色错误。

### 14.3 MainWindow 集成

```csharp
private InstanceLibraryView? _instancesView;

private async Task NavigateAsync(LauncherPage page)
{
    if (page == LauncherPage.Instances)
    {
        _instancesView ??= new InstanceLibraryView(_services);
        PageHost.Content = _instancesView;
        await _instancesView.EnsureLoadedAsync();
        return;
    }

    if (page == LauncherPage.Home)
    {
        // 从 InstanceCatalog 读取真实实例，再 BuildHomePage
    }

    // ... 其余页面保持现状
}
```

- 不要每次导航都重建实例页，保留筛选和滚动状态。
- 首页跳详情：先 `NavigateAsync(Instances)`，再 `_instancesView.OpenInstance(instanceKey)`。
- 详情页返回时由 `InstanceLibraryView` 内部状态完成，不需要新增全局路由框架。

### 14.4 ViewModel 要点

`InstanceLibraryViewModel`：

- `ObservableCollection<GameFolderViewModel> Folders`
- `ObservableCollection<MinecraftInstanceViewModel> AllInstances`
- `ICollectionView FilteredInstances`
- `SelectedView`（All / Favorites / Folder / Legacy）
- `SelectedFolderId`
- `SearchText`
- `LoaderFilter`
- `SortMode`
- `IsLoading`、`IsScanning`、`HasScanError`
- Commands：
  - `AddFoldersCommand`
  - `RefreshCommand`
  - `ToggleFavoriteCommand`
  - `OpenDetailCommand`
  - `RenameCommand`
  - `OpenFolderCommand`
  - `OpenInVsCodeCommand`
  - `LaunchCommand`
  - `CopyPathCommand`
  - `RemoveFolderCommand`
  - `RelocateFolderCommand`
  - `OpenSettingsCommand`

`InstanceDetailViewModel`：

- `Instance`、`Settings`、`DisplayName`、`Description`
- `IsSaving`、`SaveState`、`LastSavedAt`
- `JavaOptions`、`MemoryStats`
- `Tabs`（P0: Overview / Settings）
- `SaveSettingCommand`、`ResetSectionCommand`
- 每个字段的 `INotifyPropertyChanged` 包装；不要在 View 的 code-behind 里直接写 JSON。

使用手写 `ObservableObject` / `RelayCommand`，不要为了这个功能引入 CommunityToolkit.Mvvm 等新依赖；如果团队已有 MVVM 基础类，可复用。

### 14.5 新增样式资源

在 `InstanceStyles.xaml` 中至少提供：

- `InstanceSourceRail`
- `SourceRailItem`
- `SourceFolderItem`
- `InstanceListContainer`
- `InstanceRow`
- `InstanceIcon`
- `LoaderBadge`
- `GameVersionBadge`
- `FavoriteButton`
- `IconButtonSmall`
- `ChocoContextMenu`
- `ChocoMenuItem`
- `ChocoTabControl`
- `ChocoTabItem`
- `SettingsCard`
- `SettingsRowLabel`
- `SettingsHint`
- `DangerOutlineButton`
- `ChocoComboBox`
- `ChocoCheckBox`
- `ChocoToggleSwitch`
- `ChocoSlider`
- `SemanticSoftBanner`
- `StatusDot`

补充资源（`App.xaml`）：

```xml
<SolidColorBrush x:Key="BrushSuccessSoft" Color="#E9F0E2" />
<SolidColorBrush x:Key="BrushWarningSoft" Color="#FAEFD2" />
<SolidColorBrush x:Key="BrushDangerSoft" Color="#F8E4DE" />
<SolidColorBrush x:Key="BrushInfoSoft" Color="#E4EDF2" />
```

禁止在页面里大量写死十六进制颜色；统一进资源字典。

### 14.6 图标

- 新增 `Icons.xaml`，用 `PathGeometry` 或 `Path` Data 定义 16/20/24 三种尺寸。
- 必需图标：play、star-outline、star-fill、pencil、folder、code、settings、copy、more-horizontal、refresh、plus、chevron-down、check、warning、external-link、trash、search、close。
- 不使用 emoji 作为正式图标。
- 不使用 VS Code 官方 Logo；用通用代码括号图标。
- 所有纯图标按钮必须有 `AutomationProperties.Name` 和 ToolTip。

### 14.7 WPF 上下文菜单实现细节

- 行模板使用 `Border` / `Grid`，不要用 `Button` 包整行，避免右键被 Button 吞掉。
- 行上处理 `PreviewMouseRightButtonDown`：
  1. 设置 `SelectedInstance` 为当前 DataContext。
  2. `Focus()` 行。
  3. 让 `ContextMenu` 打开。
- 菜单命令通过 `Command` + `CommandParameter` 绑定到 ViewModel，不要把实例对象塞进全局静态变量。
- 菜单打开时 `PlacementTarget` 设置为行，`Placement=MousePoint`；靠近屏幕边缘时 WPF 会自动调整，不要手写屏幕坐标。
- 禁用项必须设置 `IsEnabled=false`，不要只把颜色变浅后仍可点击。
- `ContextMenu` 默认不在可视化树内，资源引用使用 `DynamicResource` 或显式 `StaticResource` 放在 `App.xaml` 全局资源中。

### 14.8 虚拟化与性能

- 实例列表使用 `ListBox`：
  - `VirtualizingPanel.IsVirtualizing="True"`
  - `VirtualizingPanel.VirtualizationMode="Recycling"`
  - `ScrollViewer.CanContentScroll="True"`
  - `ScrollViewer.HorizontalScrollBarVisibility="Disabled"`
- 不要在 `ScrollViewer` 里放 `StackPanel` 装实例行。
- 搜索 / 筛选使用 `ICollectionView.Filter`，200ms 防抖；不要在每次按键时重建列表控件。
- 文件夹扫描用 `Task.Run` + `CancellationToken`；结果回到 UI 线程后批量替换 `ObservableCollection`。
- 自定义图标解码限制 `DecodePixelWidth=64`；缓存 `BitmapImage`。
- 目录大小计算放到详情页后台任务；不要在列表扫描阶段算。
- 1000 个实例时列表滚动应保持流畅；测试至少 200 个。

### 14.9 文件与命令行安全

- Explorer / VS Code 使用 `ProcessStartInfo.ArgumentList`，不要手工拼接字符串。
- 打开路径前先 `Path.GetFullPath`，并确认在已注册文件夹内（文件操作限定在实例目录）。
- 不执行 `PreLaunchCommand`（本迭代只保存）。
- Mod 删除使用回收站，不直接永久删除。
- 所有文件枚举捕获 `UnauthorizedAccessException`、`IOException`、`PathTooLongException`，按文件夹显示错误，不要崩溃。

### 14.10 无障碍与键盘

- 行可键盘聚焦；Enter 打开详情；Shift+F10 / Menu 键打开右键菜单。
- 星标按钮 Space/Enter 切换；Tooltip 和 Automation Name 同步「收藏 / 取消收藏」。
- 右键菜单：Up/Down 移动，Enter 执行，Esc 关闭；禁用项跳过。
- 禁用 VS Code 项 Tooltip 必须对键盘和鼠标都可见（`ShowOnDisabled`）。
- 焦点环 2px `BrushOrange500`，偏移 2。
- 状态不能只靠颜色：文件夹状态有文字/Tooltip，VS Code 有「未安装」徽章，损坏实例有「无法读取」。
- 文本放大到 150% 不允许裁切按钮；测试 1024×640 与 150% DPI。

### 14.11 动效

- 行悬停 120ms；星标 160ms；菜单 120ms；详情切换 180ms fade + 8px 上移。
- 使用 `SystemParameters.ClientAreaAnimation` 判断是否允许动画；关闭时全部即时切换。
- 不要做持续漂浮、弹跳、闪烁等干扰动画。

---

## 15. PCL 参考映射

只参考功能与交互，不复制实现。

| PCL 文件 | 可借鉴内容 | Choco 的落地方式 | 优先级 |
| --- | --- | --- | --- |
| `Pages\PageSelectLeft.xaml.vb` | 文件夹列表、添加已有文件夹、显示名称、去重、权限检查、自动识别 `.minecraft`、文件夹右键菜单（重命名/打开/刷新/移出） | 实例源栏 + 添加多文件夹弹窗 + 文件夹右键菜单；增加多选和失联重定位 | P0 |
| `Pages\PageSelectRight.xaml.vb` | 实例卡片分组、收藏夹、星标/删除/设置按钮、点击卡片进入实例 | 收藏夹智能视图、行内星标、右键菜单、详情页 | P0 |
| `Pages\PageInstance\PageInstanceLeft.xaml` | 概览 / 设置 / 修改 / Mod 管理 / 导出 的子导航 | 详情页顶部页签；P0 只显示概览/设置 | P0 |
| `Pages\PageInstance\PageInstanceOverall.xaml` | 个性化（图标、名称、描述、收藏）、快捷方式（版本/存档/Mod/资源包/光影/配置/日志/投影/截图文件夹）、高级管理 | 概览 + 快捷操作卡 + 设置的基本信息；文件夹入口不再放设置页 | P0 |
| `Pages\PageInstance\PageInstanceSetup.xaml` | 版本隔离、窗口标题、自定义信息、Java、内存、服务器、JVM/游戏参数、启动前命令、高级开关 | 设置页 §10.6–10.9；去掉第三方登录；当前只持久化 | P0 |
| `Pages\PageInstance\PageInstanceMod.xaml` | Mod 搜索、全部/已启用/已禁用/可更新、批量启用/禁用/删除、从文件安装 | P1 模组页签 | P1 |
| `Pages\PageInstance\PageInstanceExport.xaml` | 整合包导出、包含项选择 | P2 导出页签；先做最小字段 | P2 |
| `Modules\Minecraft\ModMinecraft.vb` | 实例扫描、加载器识别、版本隔离、实例重命名 | 参考语义；用 C# 重写；不复制代码 | P0/P1 |

### 15.1 明确不要照搬的 PCL 内容

- **第三方登录**：统一通行证、Authlib Injector、LittleSkin 等。Choco 只做 Microsoft OAuth。
- **直接删除文件夹**：PCL 文件夹右键有“删除”，Choco 只提供“移出实例库”。
- **PCL 的完整界面模板 / 图标 / 颜色**：全部按 Choco 的奶油可可橙设计系统重做。
- **PCL 的 `PCL\Setup.ini` 读写**：Choco 用自己的 `library.json`。
- **PCL 的自动更新 / 下载器 / 启动参数拼装**：本迭代不涉及。

### 15.2 许可注意

`<local-ref>\PCL2` 目录未附明确的开源许可证文件。实现 AI 必须把它当作**行为参考**，不要复制其代码、XAML、图标、图片或文案。若后续需要复用任何代码，必须先由项目负责人确认许可证。

---

## 16. 实现顺序与验收

### 阶段 1：数据层与扫描（P0 基础）

交付：

- `GameFolder` / `MinecraftInstance` / `InstanceLibrary` / `InstanceSettings` 模型。
- `JsonInstanceLibraryStore`（原子写、备份、迁移）。
- `InstanceScanner`（vanilla / Forge / NeoForge / Fabric / Quilt / LiteLoader / 损坏 JSON）。
- `InstanceCatalog` 内存缓存。
- 单元测试：用临时目录构造 4 种实例夹具，验证扫描、解析、去重、迁移。

验收：

- 控制台 / 临时调试页能列出真实实例，不依赖 UI。
- `library.json` 重启后可读回。
- 旧 `instances.json` 不被删除，旧条目进入 `legacyProfiles`。

### 阶段 2：实例源栏与添加文件夹（P0）

交付：

- 实例页新布局：源栏 + 列表区域。
- 添加多文件夹弹窗、验证状态、显示名称、去重。
- 文件夹右键菜单、移出、重新扫描、失联状态。
- 加载 / 空 / 错误状态。

验收：

- 一次选择 3 个文件夹，全部正确读取。
- 重复添加同一个目录被阻止。
- 选中父目录时能自动找到 `.minecraft`。
- 重启应用后文件夹列表和显示名称保留。
- 手动改文件夹名 / 移动后显示失联，并能重新定位且保留收藏。

### 阶段 3：实例列表与搜索（P0）

交付：

- 实例行、加载器徽章、游戏版本徽章、来源文件夹、状态。
- 搜索、加载器筛选、排序、计数。
- 列表虚拟化、骨架屏、搜索空状态。

验收：

- 200 个实例滚动流畅。
- 搜索名称 / 版本 / 加载器 / 文件夹名都能命中。
- 切换全部 / 收藏 / 文件夹保留搜索条件。
- 默认名称自然升序：`1.9 < 1.10.2`、`1.12.2 < 1.20.1 < 1.21 < 26.1`。
- 游戏版本、模组加载器、最近启动、实例来源排序可用，方向切换正确。
- 损坏实例可见但启动禁用。

### 阶段 4：收藏与右键菜单（P0）

交付：

- 星标按钮、收藏夹视图、持久化、计数。
- 右键菜单全部项。
- VS Code 检测、禁用样式、Tooltip。
- 改名弹窗（显示名）。
- 打开文件夹、复制路径、启动占位。

验收：

- 收藏状态重启后保留。
- 在收藏夹取消收藏，行消失且空状态正确。
- VS Code 未安装时菜单项不可点击、键盘跳过、颜色和「未安装」徽章明显。
- VS Code 已安装时能打开实例目录。
- 右键不会误触发行点击。
- 改名后列表 / 详情 / 首页同步，磁盘文件夹名不变。

### 阶段 5：详情页与设置（P0）

交付：

- 详情页面包屑、Hero、概览、设置页签。
- 基本信息、启动选项、内存、账户/服务器、高级选项、高级工具。
- 自动保存、校验、恢复默认、保存失败提示。

验收：

- 每个设置字段修改后重启仍保留。
- 不同实例的设置互不影响。
- 「跟随全局」显示正确；无全局值时使用内置默认。
- Java 路径无效 / 内存越界 / 名称超长时不能保存并显示错误。
- 返回列表恢复搜索、筛选和滚动位置。

### 阶段 6：首页联动与旧版条目（P0）

交付：

- 首页读取真实实例；快速启动卡；卡片跳详情。
- 旧版条目分组和删除。
- 首页 / 实例页数据同步。

验收：

- 添加文件夹后首页出现真实实例。
- 删除 / 移动实例后首页刷新。
- 旧版条目不会出现在“启动”或“收藏”逻辑里。

### 阶段 7：P1 内容与打磨

交付：

- 模组页签、资源页签、存档页签。
- 物理重命名（P1）、导出启动脚本（P1）；删除实例已在 P0 右键菜单完成。
- 日志 / 导出（P2）按优先级排期。
- 键盘、无障碍、响应式、150% DPI、动效。

验收：

- P1 页签不出现空白。
- Mod 启用 / 禁用只改后缀，可逆。
- 物理重命名有完整回滚/错误处理。
- 删除实例移入回收站；`Shift + 左键`仅跳过确认，不永久删除；共享存档不受影响。

### 16.1 总验收清单

- [ ] 实例页不再出现「新建实例」创建假配置的入口。
- [ ] 一次可以选择多个文件夹。
- [ ] 自动扫描 `versions`，能识别原版 / Forge / NeoForge / Fabric / Quilt / LiteLoader。
- [ ] 实例源栏可切换全部 / 收藏 / 单个文件夹。
- [ ] 实例列表默认按名称自然升序；`1.9` 在 `1.10.2` 前，`1.12.2` 在 `1.20.1` 前，`1.21` 在 `26.1` 前。
- [ ] 排序下拉包含名称 / 游戏版本 / 模组加载器 / 最近启动 / 实例来源，方向按钮可升序 / 降序切换。
- [ ] 排序控件使用 Choco 主题的 ComboBox 与按钮，无系统白底 / 蓝底。
- [ ] 切换来源、搜索、刷新后保留当前排序选择；点击星标不改变当前行位置。
- [ ] 星标按钮始终可见，收藏 / 取消收藏即时生效并持久化。
- [ ] 点击星标后左侧「收藏夹」数字立即变化，不需要刷新页面。
- [ ] 右键菜单不包含“收藏 / 取消收藏”，收藏只通过星标和详情页完成。
- [ ] 右键菜单包含启动、改名、打开文件夹、用 VS Code 打开、实例设置、复制路径、删除该实例。
- [ ] 「删除该实例」是浅红色危险项；普通点击二次确认，`Shift + 左键`跳过确认并移入回收站。
- [ ] 加载器显示版本号，如 `NeoForge 21.1.247`；无版本时只显示名称。
- [ ] 详情页概览有「快捷操作」卡，包含 10 个文件夹 / 路径按钮；设置页不再有「高级管理」按钮组。
- [ ] 详情页不显示「来源文件夹」统计卡；概览只保留 Minecraft 版本和加载器两个统计卡。
- [ ] 详情页页签使用 `ChocoTabControl`：高 44、字号 15/600、选中橙色胶囊，无系统白底/蓝色。
- [ ] 未安装 VS Code 时，该项禁用、不可键盘选中、有颜色区分和「未安装」徽章、Tooltip 可读。
- [ ] 改名只改显示名，不破坏磁盘文件夹；物理重命名（P1）单独放在设置页「高级工具」。
- [ ] 点击实例进入详情，P0 概览与设置可用。
- [ ] 单实例设置包含启动选项、Java、内存、账户/服务器、高级选项。
- [ ] 设置自动保存，重启保留，不同实例隔离。
- [ ] 文件夹失联、扫描失败、损坏实例、空收藏、搜索无结果均有状态页。
- [ ] 首页使用真实实例数据，不再显示旧占位文案。
- [ ] 1024×640、1280×800、150% DPI 下无裁切、无横向滚动。
- [ ] 键盘可完成：打开菜单、收藏、进入详情、返回、保存设置。
- [ ] 构建 / 发布命令通过，未引入新的大型依赖。

### 16.2 构建与发布命令

```powershell
dotnet run --project src/ChocoMinecraftLauncher/ChocoMinecraftLauncher.csproj

dotnet publish src/ChocoMinecraftLauncher/ChocoMinecraftLauncher.csproj `
  -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:EnableCompressionInSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -o artifacts/publish/win-x64
```

发布后必须用截图检查：

- 实例页空状态。
- 添加 2 个文件夹后的列表。
- 收藏夹视图。
- 右键菜单（VS Code 正常 / 禁用两种）。
- 详情页概览。
- 设置页启动选项、内存、高级选项。
- 1024×640 窗口。

---

## 17. 快速自检（实现 AI 交付前）

1. 我有没有把“新建实例”当成“创建文件夹”？没有。
2. 我有没有把实例设置写进游戏目录？没有，只在 `library.json`。
3. 我有没有在右键菜单里放“删除实例”？有，但它是浅红危险项：普通点击二次确认，`Shift + 左键`跳过确认，仍然移入回收站，不永久删除。
4. 我有没有把 VS Code 未安装项做成可点击的浅色文字？没有，`IsEnabled=false` + 徽章 + Tooltip。
5. 我有没有在收藏夹和全部实例里重复显示同一行？没有，收藏夹是过滤视图。
6. 我有没有在列表里用 `StackPanel` 导致虚拟化失效？没有，用 `ListBox` + `VirtualizingStackPanel`。
7. 我有没有伪造启动进度或伪造账户？没有，启动服务明确返回未接入。
8. 我有没有读取 / 写入 PCL 的 `PCL\Setup.ini`？没有。
9. 我有没有把 PCL 的第三方登录搬进来？没有。
10. 我有没有验证 1024×640 和 150% DPI？有。

---

## 18. 备注：为什么这些决定是这样

- **多文件夹聚合而不是切换当前文件夹**：用户一次选多个文件夹，说明希望看到总览；如果仍要求来回切换，会抵消多选的价值。文件夹筛选放在左侧栏即可。
- **收藏夹不复制行**：PCL 的收藏夹卡片会把同一实例显示两次；在实例多时反而更难找。用过滤视图 + 星标更直接。
- **改名只改显示名**：物理重命名会动 JSON、jar、natives 和存档路径，风险高；把“显示名”和“磁盘文件夹名”分开，既满足日常改名，又保留高级能力。
- **VS Code 禁用项不做成灰到看不见**：用户需要知道“为什么不能点”。低对比文字 + “未安装”徽章 + Tooltip，比单纯 `Opacity=0.4` 更清楚。
- **启动按钮先做 UI 契约**：当前版本没有启动核心，UI 先把入口、状态和接口摆好；后端接入时只替换 `IInstanceLaunchService` 实现，不用重做页面。
- **设置自动保存**：PCL 的实例设置是即时生效的；Choco 采用自动保存，减少“忘记点保存”的挫败。文本用 500ms 防抖，避免每按一个字写盘。

---

*本规范到此结束。实现时如果发现本文档没有覆盖的边界情况，优先保持“不破坏用户文件、不伪造数据、不引入未实现功能”的三条底线，并在 `docs/AI_HANDOFF.md` 中记录决定。*

---

## 附录 A. 可直接粘贴给实现 AI 的启动指令

```text
你在 <repo> 的 WPF / .NET 9 项目中实现 Choco Minecraft Launcher 的实例界面 2.0。

先完整阅读：
1. docs/INSTANCE_UI_SPEC.md（本迭代施工图，实例页面以它为准）
2. docs/UI_DESIGN_SPEC.md（颜色、字号、圆角、通用组件）
3. docs/AI_HANDOFF.md（项目边界）
4. 需要时参考 <local-ref>\PCL2 的交互，但不要复制其代码、XAML、图标或资源。

请按 docs/INSTANCE_UI_SPEC.md 的 §16 实现顺序推进：
- 先完成数据层、扫描、迁移；
- 再做实例源栏、多文件夹添加、实例列表；
- 然后做收藏、右键菜单、VS Code 检测；
- 接着做详情页与单实例设置；
- 最后做首页联动、P1 内容和整体验收。

硬性要求：
- 选择多个文件夹使用 .NET 9 的 Microsoft.Win32.OpenFolderDialog，Multiselect = true。
- 每个实例右侧有收藏星标按钮，收藏状态写入 library.json。
- 右键菜单必须包含：启动该实例、改名、打开实例所在文件夹、用 VS Code 打开。
- 未安装 VS Code 时该项必须 IsEnabled=false，使用 §9.4 的颜色、徽章和 Tooltip，不可点击、键盘跳过。
- 不能创建只有名称的假实例；当前启动核心不存在，启动动作调用占位服务并明确提示。
- 不实现第三方登录，不读写 PCL\Setup.ini，不删除磁盘文件夹。
- 完成后按 §16.1 验收清单自检，并在 docs/AI_HANDOFF.md 记录实现状态。
```
