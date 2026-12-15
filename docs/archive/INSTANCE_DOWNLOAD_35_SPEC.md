# Choco Minecraft Launcher · 实例 / 下载 3.5 · 默认目录、便携路径、等轴加载器图标、安装页图标、社区图片与版本识别规范

> 本文件是 3.4 验收后的下一轮施工图，不是对 3.0–3.4 信息架构的重写。3.0 的下载源、缓存、哈希校验、安装草稿、原子提交和安全限制继续有效；3.1 的当前实例、标题栏下载任务入口、独立下载任务页和返回状态继续有效；3.2 的 6 页签、44px 版本行、独立游戏安装页、加载器最新 / 稳定置顶、CurseForge + Modrinth 混合搜索和 64px 资源行继续有效；3.3 的像素滚动、滚动条比例、四分组、自动命名和 HMCL 风格安装继续有效；3.4 的四枚版本分类等轴 PNG、置顶版本保留、整行命中、吸顶页签和 ComboBox 修复继续有效。
>
> 本轮用户验收确认了六组问题：
>
> 1. 实例来源栏里的默认来源仍叫「Choco 游戏目录」，而且没有固定在最顶端；用户要求统一叫「默认目录」并置顶。
> 2. 实例列表和详情页仍显示 3.3 的「彩色圆角底 + 矢量字形」加载器标记，没有换成等轴渲染的 MC 方块；Forge / NeoForge / Fabric / Quilt / LiteLoader / OptiFine 都必须使用与 3.4 版本分类图标相同的等轴 PNG 风格，并参考 PCL2 的实例图标映射。
> 3. 默认游戏目录仍在 `%LOCALAPPDATA%\ChocoMinecraftLauncher\game`；用户要求默认游戏目录位于启动器 EXE 同级的 `versions` 文件夹所对应的游戏根目录，配置、缓存、日志等放到同级的 `CMLConfig` 文件夹，便于便携管理。
> 4. 安装游戏页在选择了 NeoForge 后，Hero 区仍是草方块；必须随已选加载器切换成对应加载器图标，OptiFine 勾选变化也要即时更新。
> 5. 下载中心的社区项目图片仍缺失；已确认不是网络问题，而是 Modrinth 返回 `.webp`，WPF 默认 `BitmapImage` 无 WebP 解码器，且当前代码是同步加载、没有缓存和失败回退。
> 6. 实例详情里的 Minecraft 版本和加载器版本无法识别；真实整合包 JSON 使用 `clientVersion`、`--fml.*`、`net.minecraftforge:fmlloader`、`net.neoforged.fancymodloader:loader` 等字段，而扫描器只读 `inheritsFrom` 和 `net.minecraftforge:forge` / `net.neoforged:neoforge`。
>
> **与旧文档冲突时，本文件优先。** 本文件明确覆盖 3.3 §3.1 的默认目录路径和「Choco 游戏目录」名称、3.3 §3.3 的实例加载器矢量图标、3.4 §1.2 的「只复制四枚图标」边界（3.5 扩展到九枚，见 §3.2）、3.0 / 3.2 / 3.3 中所有 `%LOCALAPPDATA%\ChocoMinecraftLauncher` 配置 / 缓存 / 日志路径，以及现有社区图片同步加载方式。3.0–3.4 中未被本文件点名的安装事务、下载源、哈希、回滚、布局和交互继续有效。

| 项目 | 内容 |
| --- | --- |
| 文档版本 | 3.5 |
| 日期 | 2026-10-25 |
| 文档性质 | 3.5 验收缺陷修正施工图，可直接交给实现 AI |
| 适用代码 | `src\ChocoMinecraftLauncher` |
| 目标框架 | WPF / C# / .NET 9 / Windows x64 |
| 上游规范 | `docs/UI_DESIGN_SPEC.md`、`docs/INSTANCE_UI_SPEC.md`、`docs/INSTANCE_DETAILS_SPEC.md`、`docs/DOWNLOAD_INSTALL_SPEC.md`、`docs/DOWNLOAD_CENTER_32_SPEC.md`、`docs/DOWNLOAD_CENTER_33_SPEC.md`、`docs/DOWNLOAD_CENTER_34_SPEC.md` |
| 参考实现 | PCL2 `<local-ref>\PCL2`（只参考实例 / 安装页的图标语义、版本识别顺序和图标资产；复制范围严格按 §3.2 和 §10）；HMCL `<local-ref>\HMCL`（只参考安装架构，不复制 GPL 代码） |
| 本轮主题 | 默认目录命名与置顶、便携 `versions` + `CMLConfig`、等轴加载器 PNG、安装页动态 Hero 图标、社区 WebP 图片、Minecraft / 加载器版本解析 |
| 优先级 | 六组问题全部 P0；路径迁移与版本识别必须先于后续启动核心和实例功能开发 |

---

## 0. 反馈映射、证据与范围

### 0.1 反馈到施工章节

| 编号 | 用户反馈 | 截图 | 直接根因 | 施工章节 |
| --- | --- | --- | --- | --- |
| 3.5-1 | 「这里应该叫默认目录，并且置顶在游戏文件夹栏里的顶端」 | 实例页左侧来源栏：`PCL2`、`Choco 游戏目录`，箭头指向后者 | `EnsureDefaultGameFolderAsync()` 把默认来源固定命名为「Choco 游戏目录」；`BuildInstanceLibraryPage()` 直接按 `SortOrder` 排序，没有默认来源优先规则 | §1 |
| 3.5-2 | 「实例这块的图标怎么没改……？这里的模组加载器图标要同样于刚做的原版图标都是等轴渲染的」 | 实例列表：1.12.2 绿色圆角字形、Forge 棕色圆角 X 字形 | `BuildInstanceRow()` 仍用 `LoaderMark()`：`Border` 圆角底色 + `Path` 矢量字形；详情页 `BuildInstanceDetailsPage()` 同样使用 `LoaderMark()` | §3 |
| 3.5-3 | 「默认目录应该位置……在该启动器的同一级目录中的 versions 文件夹里，配置……同一级目录的 CMLConfig 文件夹里」 | 安装页目标文件夹显示 `C:\Users\<user>\AppData\Local\ChocoMinecraftLaun...` | `InstanceCatalog.DefaultGameFolderPath` 和 `App.xaml.cs` 的 `dataDirectory` 都写死 `%LOCALAPPDATA%\ChocoMinecraftLauncher` | §2 |
| 3.5-4 | 「选择了加载器之后，也应该变成这个加载器对应的图标」 | 安装页：已选 NeoForge，Hero 仍是草方块；目标文件夹是 `Choco 游戏目录 C:\Users\...` | `BuildGameVersionInstallPage()` 的 Hero 无条件调用 `BlockIcon(GameVersionCategory(version), 48)`，完全不读 `_gameVersionInstallLoader` / `_gameVersionInstallOptiFine` | §4 |
| 3.5-5 | 「这里图片怎么还是缺失的……？」 | 模组列表：部分项目有图，Not Enough Animations、EMF、Xaero's、Sodium Extra 等空白 | Modrinth `icon_url` 返回 `.webp`；WPF `BitmapImage` 依赖 WIC，默认没有 WebP 解码器。PNG 项目正常显示，WebP 项目空白，正好对应截图 | §5 |
| 3.5-6 | 「现在这里 Minecraft 和加载器版本全都没法正确识别」 | 详情页：`Minecraft 未知 · Forge`、`Minecraft 版本 未知`、`加载器 Forge` | `InstanceScanner` 只用 `inheritsFrom` 作为 MC 版本，真实整合包只有 `clientVersion`；加载器只认 `net.minecraftforge:forge` / `net.neoforged:neoforge`，真实 JSON 用 `fmlloader` / `fancymodloader` 和 `--fml.*` 参数 | §6 |

### 0.2 已确认的证据

#### 社区图片

直接查询 Modrinth 项目元数据，截图中的显示结果与 `icon_url` 扩展名完全对应：

| 项目 | `icon_url` | 截图表现 |
| --- | --- | --- |
| Not Enough Animations | `https://cdn.modrinth.com/data/MPCX6s5C/b97fd5f7a893165052408b747286d6eb38d57abb_96.webp` | 空白 |
| AppleSkin | `https://cdn.modrinth.com/data/EsAfCjCV/icon.png` | 正常 |
| VeinMiner | `https://cdn.modrinth.com/data/OhduvhIc/5ea1f538e66ee4d4e5e571ad952cba0e06e0bd5c.png` | 正常 |
| Entity Model Features | `https://cdn.modrinth.com/data/4I1XuqiY/6e5bbd0d06b1741bfdab6c0cfab6de8fdaf0064c_96.webp` | 空白 |
| Xaero's Minimap | `https://cdn.modrinth.com/data/1bokaNcj/354080f65407e49f486fcf9c4580e82c45ae63b8_96.webp` | 空白 |
| Sodium Extra | `https://cdn.modrinth.com/data/PtjYWJkn/0df4fb22a11e1dcb5e83cb0aadd275b571aca7a9_96.webp` | 空白 |

结论：

- 不是 `IconUrl` 为空，也不是全部图片接口失效；
- 不是网络断开，因为同一屏的 PNG 能显示；
- 根因是 WPF 的 WIC 解码链没有 WebP codec，`new BitmapImage(iconUri)` 在后台解码时失败，异常被吞掉或图片源为空；
- 当前代码对每行同步 `new BitmapImage(uri)`，还会阻塞 UI；没有缓存、重试、占位图和 `ImageFailed` 兜底。

#### 版本识别

本机 `D:\MC\PCL2\.minecraft\versions` 中的真实整合包 JSON：

| 实例 | `id` | `inheritsFrom` | `clientVersion` | 关键参数 / 依赖 | 当前显示 | 目标显示 |
| --- | --- | --- | --- | --- | --- | --- |
| `1.20.1 forge [GTO]GregTech Odyssey 格雷科技：新征程 v0.4.7.5-beta` | 含 `1.20.1 forge ...` | 无 | `1.20.1` | `--fml.forgeVersion 47.4.6`、`--fml.mcVersion 1.20.1`、`net.minecraftforge:fmlloader:1.20.1-47.4.6` | `Minecraft 未知 · Forge` | `Minecraft 1.20.1 · Forge 47.4.6` |
| `1.21.1 neoforge [ATM10]All the Mods 10 v7.3` | 含 `1.21.1 neoforge ...` | 无 | `1.21.1` | `--fml.neoForgeVersion 21.1.247`、`--fml.fmlVersion 4.0.43`、`--fml.mcVersion 1.21.1`、`net.neoforged.fancymodloader:loader:4.0.43` | NeoForge 但版本空 | `Minecraft 1.21.1 · NeoForge 21.1.247` |
| `GregTech Odyssey` | `GregTech Odyssey` | 无 | `1.20.1` | `--fml.forgeVersion 47.4.13`、`--fml.mcVersion 1.20.1`、`net.minecraftforge:fmlloader:1.20.1-47.4.13` | `Minecraft 未知 · Forge` | `Minecraft 1.20.1 · Forge 47.4.13` |
| `1.12.2` | `1.12.2` | 无 | `1.12.2` | 无加载器 | `Minecraft 1.12.2 · 原版` | `Minecraft 1.12.2 · 原版` |

这些 JSON 的共同特征：

- `clientVersion` 是完整的 Minecraft 版本；
- `arguments.game` 中同时有 `--fml.mcVersion`，是更直接的证据；
- 加载器由 `--fml.forgeVersion` / `--fml.neoForgeVersion` 和 `fmlloader` / `fancymodloader` 表达；
- `inheritsFrom` 在导出的整合包中经常不存在；
- `net.neoforged.fancymodloader:loader` 的版本是 FML 版本（例如 `4.0.43`），**不是** NeoForge 版本，不能拿来显示成 `NeoForge 4.0.43`；
- `id` / 文件夹名可能包含整合包名、中文、空格、版本号，不能作为 Minecraft 版本的可靠来源。

### 0.3 本轮必须完成

1. 默认来源显示名统一为「默认目录」，固定在「游戏文件夹」分组顶部，且不能重命名 / 移出实例库。
2. 默认游戏目录改为启动器 EXE 同级的游戏根目录，其下使用 `versions`；配置、缓存、日志、旧数据迁移到同级 `CMLConfig`。
3. 实例列表和详情页的加载器图标改为等轴 PNG；版本分类继续使用 3.4 四枚 PNG；不再使用 `LoaderMark()` 的圆角底色 + 矢量字形。
4. 安装页 Hero 图标随已选加载器 / OptiFine 变化；加载器选项行带同风格小图标。
5. 社区项目图片支持 WebP，异步加载、缓存、占位、失败回退；PNG / JPEG / WebP 都能显示。
6. 扫描器按真实 JSON 解析 `clientVersion`、HMCL `patches`、`--fml.*`、`fmlloader`、`fancymodloader` 和加载器库，正确显示 Minecraft 版本与加载器版本。
7. 更新自动检查和手工验收，覆盖上述六项，不允许只做 UI 假数据。

### 0.4 本轮不负责

- 不实现 Minecraft 启动核心、Microsoft OAuth、账户系统、Mod 更新、整合包更新保护。
- 不重做 3.2 的下载中心布局、3.3 的滚动条、3.4 的页签吸顶和 ComboBox 模板。
- 不新增下载源、镜像策略或 CurseForge API Key。
- 不把旧的 `%LOCALAPPDATA%` 数据自动搬移、删除或覆盖；迁移必须可回退。
- 不复制 PCL2 的源代码、XAML、类名、注释、配置文件或九枚图标以外的任何资源。

### 0.5 术语

| 术语 | 含义 |
| --- | --- |
| `<CML>` / 启动器根目录 | `Environment.ProcessPath` 所在目录；单文件 EXE 在 `D:\CML\ChocoMinecraftLauncher.exe` 时就是 `D:\CML` |
| 默认游戏目录 | `<CML>` 本身。其下的 `versions` 是实例目录；**不是** `<CML>\versions` 作为游戏文件夹路径 |
| 配置根目录 | `<CML>\CMLConfig` |
| 默认来源 | `library.json` 中 `Path == <CML>` 的那个 `GameFolder` |
| 等轴图标 | 2:1 等轴测、透明背景、预渲染 PNG；不是 `Path` 几何，不是 3×3 `Border` 点阵 |
| Hero 图标 | 游戏安装页顶部版本号左侧的 48×48 图标 |
| 版本事实 | 从版本 JSON、父版本 JSON、HMCL patches、arguments 和 libraries 解析出的 Minecraft / 加载器 / 版本类别信息 |

---

## 1. 默认目录：命名、置顶与不可移除

### 1.1 当前实现与根因

`InstanceCatalog.EnsureDefaultGameFolderAsync()` 当前：

```csharp
public static string DefaultGameFolderPath => Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "ChocoMinecraftLauncher", "game");

// 已存在时
if (string.IsNullOrWhiteSpace(existing.DisplayName)
    || existing.DisplayName.Equals("game", StringComparison.OrdinalIgnoreCase))
    await RenameFolderAsync(existing.Id, "Choco 游戏目录", cancellationToken);

// 新建时
if (folder.DisplayName.Equals("game", StringComparison.OrdinalIgnoreCase))
    await RenameFolderAsync(folder.Id, "Choco 游戏目录", cancellationToken);
```

`BuildInstanceLibraryPage()` 当前：

```csharp
foreach (var folder in library.Folders.OrderBy(item => item.SortOrder))
```

这两处共同导致：

- 默认来源被强制命名成「Choco 游戏目录」；
- 默认来源的 `SortOrder` 是它第一次被添加时的值，用户后来添加的来源可能排在它前面；
- 用户可以通过右键菜单重命名 / 移出默认来源。

### 1.2 目标行为

#### 名称

- UI 中默认来源统一显示「默认目录」，不显示「Choco 游戏目录」「默认游戏目录」「game」。
- 常量只在一处定义：

```csharp
public const string DefaultGameFolderDisplayName = "默认目录";
```

- `EnsureDefaultGameFolderAsync()` 每次启动都把默认来源的 `DisplayName` 归一为「默认目录」。
- 如果用户之前手动把默认来源改成了别的名字，启动后恢复为「默认目录」；这是固定系统来源，不允许自定义名称。
- 迁移旧库时，旧默认来源如果保留为独立来源，显示「旧版游戏目录（AppData）」，不要占用「默认目录」这个名字。

> **实现注意：** 加入服务层保护后，`EnsureDefaultGameFolderAsync()` 不能再调用 `RenameFolderAsync()` 来归一默认来源名称——那会命中「默认目录不能重命名」的保护并抛异常。应在持有 `_library` 的同一段代码里直接设置 `existing.DisplayName = DefaultGameFolderDisplayName`，比较确实变化后再 `SaveAsync`；`RenameFolderAsync()` 只给非默认来源使用。

#### 置顶

`InstanceCatalog.GetGameFolders()` 必须保证默认来源永远第一：

```csharp
public IReadOnlyList<GameFolder> GetGameFolders() =>
    (_library?.Folders ?? [])
        .OrderBy(folder => IsDefaultGameFolderPath(folder.Path) ? 0 : 1)
        .ThenBy(folder => folder.SortOrder)
        .ToArray();
```

要求：

- 排序发生在「全部实例 / 收藏夹」之下、「游戏文件夹」分组内部；`全部实例`、`收藏夹` 仍在最上面，默认来源是「游戏文件夹」分组的第一行。
- 不依赖 `SortOrder = -1` 这种容易被用户数据破坏的写法；默认来源判定必须按规范化路径，不按名称。
- 用户新增的文件夹保持原 `SortOrder` 相对顺序；默认来源只抢第一，不影响其余来源。
- 任何页面 / 弹窗使用 `GetGameFolders()` 时都得到同一顺序；安装页的目标文件夹下拉也默认第一项为「默认目录」。

新增辅助方法：

```csharp
public static bool IsDefaultGameFolderPath(string? path)
{
    if (string.IsNullOrWhiteSpace(path)) return false;
    try
    {
        return string.Equals(
            JsonInstanceLibraryStore.NormalizePath(path),
            JsonInstanceLibraryStore.NormalizePath(LauncherPaths.DefaultGameFolderPath),
            StringComparison.OrdinalIgnoreCase);
    }
    catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
    {
        return false;
    }
}
```

如果 `path` 为空或非法，返回 `false`，不要抛异常。

#### 固定性

- 默认来源的右键菜单只允许：
  - `重新扫描`
  - `在资源管理器中打开`
  - `复制路径`（可选）
- 不显示 `重命名来源`、`移出实例库`、`删除`。
- `InstanceCatalog.RenameFolderAsync()` 和 `RemoveFolderAsync()` 也必须做服务层保护：

```csharp
if (IsDefaultGameFolderPath(folder.Path))
    throw new InvalidOperationException("默认目录是启动器的固定来源，不能重命名或移出实例库。");
```

不能只靠 UI 不显示菜单；其他调用点或未来功能也必须被服务层拦住。

#### 目录可用性

- `EnsureDefaultGameFolderAsync()` 必须先 `Directory.CreateDirectory(DefaultGameFolderPath)` 和 `Directory.CreateDirectory(VersionsDirectory)`。
- 如果目录无法创建（只读目录、权限不足、路径被文件占用），抛出带完整路径的异常；UI 显示「无法创建默认目录」并给出路径，不要静默降级到 AppData。
- 如果默认来源记录存在但目录被用户删除，启动时重建目录并保留来源记录；不要自动移出记录。
- 如果 `library.json` 中同一个路径有重复记录，`JsonInstanceLibraryStore.Normalize()` 已按路径去重；保留最早的一条并将其名称归一为「默认目录」。

#### 首次注册

- 在 `MainWindow.NavigateAsync()` 中，对 `Home`、`Instances`、`Downloads`、`GameVersionInstall`、`InstanceDetails` 页面，先调用：

```csharp
await _services.InstanceCatalog.EnsureDefaultGameFolderAsync();
```

再调用 `LoadAsync()` / 构建页面。不能只在 `RefreshDownloadContextAsync()` 里调用，否则用户第一次打开实例页时看不到默认来源。

- `EnsureDefaultGameFolderAsync()` 必须幂等；重复调用不重复添加、不重复保存。
- 保存前比较 `DisplayName`、`Path`、`SortOrder` 是否真的变化，没有变化就不写 `library.json`，避免每次启动都产生备份文件。

### 1.3 来源栏 UI

- 分组标题仍是「游戏文件夹」；默认来源第一行。
- 默认来源行文字：`默认目录`。
- 默认来源 Tooltip：`默认目录 · <CML>`；不要只显示 `D:\CML` 而丢掉名称。
- 可以在「默认目录」右侧加一个 12px `默认` 微徽章（`BrushOrange100` 底、`BrushOrange700` 字），但不是必须；不要用大图标或彩色圆角块。
- 来源计数仍显示该来源下的实例数。
- 如果默认来源暂时没有实例，计数显示 `0`，不要隐藏该行。

### 1.4 安装页默认选择

`DefaultGameFolder()` 和 `BuildGameVersionInstallPage()` 当前按字符串比较 `InstanceCatalog.DefaultGameFolderPath`。改为统一辅助方法：

```csharp
var initialFolder = folders.FirstOrDefault(folder =>
        InstanceCatalog.IsDefaultGameFolderPath(folder.Path))
    ?? folders.FirstOrDefault();
```

要求：

- 目标文件夹下拉第一次打开时选中「默认目录」；
- 显示 `默认目录` + 路径 `D:\CML`（或实际 EXE 目录）；
- 路径下方提示：`实例会创建在 D:\CML\versions\<实例名>`；
- 如果默认目录不可用，回退到第一个可用来源，并在下拉下方显示一条警告，不要把不可用路径当成已选。

### 1.5 验收

- [ ] 实例页「游戏文件夹」第一行是「默认目录」，第二行才是用户自己添加的 `PCL2` 等其他来源。
- [ ] 全项目 UI 文案搜索不到「Choco 游戏目录」；迁移产生的「旧版游戏目录（AppData）」除外。
- [ ] 默认目录右键菜单没有「重命名来源」「移出实例库」。
- [ ] 通过服务层直接调用重命名 / 移出默认目录会抛出明确异常，实例库不会被修改。
- [ ] 安装页目标文件夹默认选中「默认目录」，路径为 `<CML>`，不是 `%LOCALAPPDATA%`。
- [ ] 新增一个来源后，默认目录仍在「游戏文件夹」第一位。
- [ ] 删除 / 重建 `<CML>\versions` 后启动，默认来源仍存在且计数正确。

---

## 2. 便携目录：`versions` 与 `CMLConfig`

### 2.1 目标目录结构

以单文件 EXE 放在 `D:\CML\ChocoMinecraftLauncher.exe` 为例：

```text
D:\CML\
  ChocoMinecraftLauncher.exe
  versions\
    1.20.1\
    1.20.1 Forge\
    ...
  assets\
  libraries\
  CMLConfig\
    library.json
    settings.json
    instances.json          # 旧版 profiles，只读迁移用
    secrets.json            # 可选，DPAPI 保护
    cache\
      metadata\
        mojang\
        forge\
        neoforge\
        fabric\
        quilt\
        liteloader\
        optifine\
        modrinth\
        curseforge\
      modpacks\
      images\
    logs\
      downloads.log
    icons\                  # 自定义实例图标缓存（P1）
```

关键关系：

```text
默认游戏目录 = D:\CML
实例目录     = D:\CML\versions\<实例名>
配置目录     = D:\CML\CMLConfig
```

**不要把默认游戏目录设成 `D:\CML\versions`。** `InstanceScanner` 会自己拼 `Path.Combine(folder.Path, "versions")`；如果文件夹路径已经带 `versions`，扫描器会去找 `D:\CML\versions\versions`，所有实例都会消失。

`assets`、`libraries` 是游戏安装器使用的游戏数据目录，放在 `<CML>` 下，与 `versions` 同级；不要放进 `CMLConfig`。

### 2.2 `LauncherPaths` 服务

新增 `Services/LauncherPaths.cs`：

```csharp
using System.IO;

namespace ChocoMinecraftLauncher.Services;

public static class LauncherPaths
{
    private static readonly Lazy<string> Root = new(ResolveLauncherRoot);

    public static string LauncherRoot => Root.Value;
    public static string DefaultGameFolderPath => LauncherRoot;
    public static string VersionsDirectory => Path.Combine(LauncherRoot, "versions");
    public static string ConfigDirectory => Path.Combine(LauncherRoot, "CMLConfig");
    public static string LibraryPath => Path.Combine(ConfigDirectory, "library.json");
    public static string SettingsPath => Path.Combine(ConfigDirectory, "settings.json");
    public static string LegacyProfilesPath => Path.Combine(ConfigDirectory, "instances.json");
    public static string SecretsPath => Path.Combine(ConfigDirectory, "secrets.json");
    public static string CacheDirectory => Path.Combine(ConfigDirectory, "cache");
    public static string MetadataCacheDirectory => Path.Combine(CacheDirectory, "metadata");
    public static string ModpackCacheDirectory => Path.Combine(CacheDirectory, "modpacks");
    public static string ImageCacheDirectory => Path.Combine(CacheDirectory, "images");
    public static string LogsDirectory => Path.Combine(ConfigDirectory, "logs");
    public static string DownloadLogPath => Path.Combine(LogsDirectory, "downloads.log");
    public static string CustomIconsDirectory => Path.Combine(ConfigDirectory, "icons");

    public static void EnsureDirectories()
    {
        Directory.CreateDirectory(VersionsDirectory);
        Directory.CreateDirectory(ConfigDirectory);
        Directory.CreateDirectory(MetadataCacheDirectory);
        Directory.CreateDirectory(ModpackCacheDirectory);
        Directory.CreateDirectory(ImageCacheDirectory);
        Directory.CreateDirectory(LogsDirectory);
        Directory.CreateDirectory(CustomIconsDirectory);
    }

    private static string ResolveLauncherRoot()
    {
        // 单文件发布时 ProcessPath 是真正的 EXE 路径；Assembly.Location 在单文件里为空，
        // 不能使用。dotnet run / 调试宿主下 ProcessPath 可能是 dotnet.exe，此时退回
        // AppContext.BaseDirectory，避免把配置写到 dotnet 安装目录。
        var processPath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(processPath))
        {
            var name = Path.GetFileNameWithoutExtension(processPath);
            var directory = Path.GetDirectoryName(processPath);
            if (!name.Equals("dotnet", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(directory))
                return Path.GetFullPath(directory);
        }

        var baseDirectory = AppContext.BaseDirectory;
        if (!string.IsNullOrWhiteSpace(baseDirectory))
            return Path.GetFullPath(baseDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        throw new InvalidOperationException("无法确定启动器根目录：Environment.ProcessPath 和 AppContext.BaseDirectory 均为空。");
    }
}
```

实现要求：

- 只能使用 `Environment.ProcessPath` / `AppContext.BaseDirectory`；**禁止** `Assembly.GetExecutingAssembly().Location`。
- 返回绝对路径；不能返回相对路径。
- 路径拼接统一用 `Path.Combine`，不要硬编码 `\`。
- 不在静态构造函数里访问文件系统；`EnsureDirectories()` 由 `App` 显式调用。
- 如果 `Environment.ProcessPath` 为空（极端测试宿主），回退到 `AppContext.BaseDirectory`；如果两者都为空，抛出明确异常。
- 不提供「自动回退到 `%LOCALAPPDATA%`」逻辑。便携版必须让用户看到路径错误，而不是偷偷写回 AppData。

### 2.3 App 初始化顺序

`App.xaml.cs` 当前：

```csharp
var dataDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "ChocoMinecraftLauncher");

var legacyProfilesPath = Path.Combine(dataDirectory, "instances.json");
ProfileStore = new JsonProfileStore(legacyProfilesPath);
var libraryStore = new JsonInstanceLibraryStore(
    Path.Combine(dataDirectory, "library.json"),
    legacyProfilesPath);
InstanceCatalog = new InstanceCatalog(libraryStore, new InstanceScanner());
DownloadSettings = new DownloadSettingsStore(Path.Combine(dataDirectory, "settings.json"));
VersionCatalog = new VersionCatalog(DownloadTransport, DownloadSettings,
    Path.Combine(dataDirectory, "cache", "metadata", "mojang"));
```

改为：

```csharp
LauncherPaths.EnsureDirectories();

var legacyDataDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "ChocoMinecraftLauncher");

LegacyDataMigrator.MigrateIfNeeded(
    LauncherPaths.ConfigDirectory,
    LauncherPaths.DefaultGameFolderPath,
    legacyDataDirectory);

ProfileStore = new JsonProfileStore(LauncherPaths.LegacyProfilesPath);
var libraryStore = new JsonInstanceLibraryStore(
    LauncherPaths.LibraryPath,
    LauncherPaths.LegacyProfilesPath);
InstanceCatalog = new InstanceCatalog(libraryStore, new InstanceScanner());
DownloadSettings = new DownloadSettingsStore(LauncherPaths.SettingsPath);
DownloadTransport = new DownloadTransport(LauncherPaths.DownloadLogPath);
VersionCatalog = new VersionCatalog(DownloadTransport, DownloadSettings,
    LauncherPaths.MetadataCacheDirectory);
DownloadQueue = new DownloadQueue(LauncherPaths.DownloadLogPath);
```

注意顺序：

1. 先 `EnsureDirectories()`；
2. 再 `MigrateIfNeeded()`；
3. 再构造 `ProfileStore` / `JsonInstanceLibraryStore` / `DownloadSettingsStore` / `VersionCatalog`；
4. 任何一步失败都不能继续构造半套服务。

`LauncherPaths.EnsureDirectories()` 失败时：

- 捕获 `IOException` / `UnauthorizedAccessException` / `NotSupportedException`；
- 在主窗口显示前弹出**阻塞式** Choco 错误窗口：
  - 标题：`无法创建便携目录`
  - 正文：完整路径 + `请把启动器放到有写入权限的文件夹，或检查磁盘是否只读。`
  - 按钮：`退出`
- 不要显示主界面，不要自动改用 AppData，不要静默跳过。

### 2.4 路径引用清单

| 位置 | 旧路径 | 新路径 |
| --- | --- | --- |
| `InstanceCatalog.DefaultGameFolderPath` | `%LOCALAPPDATA%\ChocoMinecraftLauncher\game` | `LauncherPaths.DefaultGameFolderPath` = `<CML>` |
| `App` 实例库 | `%LOCALAPPDATA%\ChocoMinecraftLauncher\library.json` | `<CML>\CMLConfig\library.json` |
| `App` 旧 profiles | `%LOCALAPPDATA%\ChocoMinecraftLauncher\instances.json` | `<CML>\CMLConfig\instances.json` |
| `DownloadSettingsStore` | `%LOCALAPPDATA%\ChocoMinecraftLauncher\settings.json` | `<CML>\CMLConfig\settings.json` |
| `VersionCatalog` 元数据 | `%LOCALAPPDATA%\ChocoMinecraftLauncher\cache\metadata\mojang` | `<CML>\CMLConfig\cache\metadata\mojang` |
| `MainWindow` 整合包缓存 | `%LOCALAPPDATA%\ChocoMinecraftLauncher\cache\modpacks` | `<CML>\CMLConfig\cache\modpacks` |
| `DownloadQueue` 日志 | `%LOCALAPPDATA%\ChocoMinecraftLauncher\logs\downloads.log` | `<CML>\CMLConfig\logs\downloads.log` |
| `DownloadTransport` 日志 | 同上 | 同上 |
| `MainWindow` 日志入口 | 同上 | `LauncherPaths.DownloadLogPath` |
| `MainWindow` 自定义图标 | `%LOCALAPPDATA%\ChocoMinecraftLauncher\icons`（P1） | `<CML>\CMLConfig\icons` |
| VS Code 安装路径 | `%LOCALAPPDATA%\Programs\Microsoft VS Code\Code.exe` | **不变**，这是外部程序路径，不属于 CML 配置 |
| 用户「下载」文件夹 | `Environment.SpecialFolder.UserProfile\Downloads` | **不变**，这是用户选择的导入 / 导出位置，不属于 CML 配置 |

实现要求：

- `DownloadQueue` / `DownloadTransport` 增加可选构造参数 `string logPath`，由 `App` 注入；不要在服务内部再次拼 `%LOCALAPPDATA%`。
- `MainWindow` 不再出现任何 `Environment.SpecialFolder.LocalApplicationData` 的 CML 路径拼接；VS Code 路径保留并加注释说明。
- 允许 `%LOCALAPPDATA%` 只出现在：
  - `LegacyDataMigrator` 的旧目录常量；
  - VS Code 检测；
  - 其他明确的外部程序路径。
- `CMLConfig` 不存在时由 `EnsureDirectories()` 创建；不要在 `JsonInstanceLibraryStore` 里悄悄回退。

### 2.5 旧数据迁移

新增 `Services/LegacyDataMigrator.cs`。迁移原则：

- **只读旧数据，不删除、不移动、不覆盖**。
- 新 `CMLConfig` 已有 `library.json` 时，不合并旧库；只做缺失文件补齐。
- 旧库损坏时保留原文件，启动空库并提示；不要用空库覆盖旧库。
- 旧默认游戏目录里的实例继续可见，不能被“迁移”搞丢。

#### 迁移输入

```text
旧配置根：%LOCALAPPDATA%\ChocoMinecraftLauncher
旧实例库：<旧配置根>\library.json
旧 profiles：<旧配置根>\instances.json
旧设置：<旧配置根>\settings.json
旧默认游戏目录：<旧配置根>\game
新配置根：<CML>\CMLConfig
新默认游戏目录：<CML>
```

#### 迁移步骤

1. `Directory.CreateDirectory(newConfigRoot)`。
2. 如果 `<newConfigRoot>\library.json` 不存在且旧 `library.json` 存在：
   - 反序列化旧 `InstanceLibrary`；
   - 遍历 `Folders`：
     - 如果 `folder.Path` 等于旧默认游戏目录，按下面规则处理；
     - 其他来源保留 `Id`、`Path`、`DisplayName`、`SortOrder`。
   - 旧默认来源处理：
     - 如果 `<旧配置根>\game\versions` 中存在至少一个子目录：
       - 保留该来源，`DisplayName = "旧版游戏目录（AppData）"`；
       - `SortOrder = max(现有 SortOrder) + 1`；
       - 保留原 `Id`，因此该来源下的实例覆盖、收藏、当前实例都继续有效。
     - 如果不存在任何子目录：
       - 从 `Folders` 中移除该来源；
       - 如果 `CurrentInstanceKey` 属于该来源，清空 `CurrentInstanceKey`。
   - 新增默认来源（如果库中没有 `<CML>` 路径）：
     ```csharp
     new GameFolder
     {
         Path = JsonInstanceLibraryStore.NormalizePath(newDefaultGamePath),
         DisplayName = "默认目录",
         SortOrder = -1
     }
     ```
   - 保留 `Instances` 字典；旧默认来源的 `Id` 保留时，键前缀仍匹配。
   - 保留 `LegacyProfiles`。
   - 通过 `JsonInstanceLibraryStore` 的同一套 `JsonSerializerOptions` 写入新 `library.json`，原子写入。
3. 如果 `<newConfigRoot>\settings.json` 不存在且旧 `settings.json` 存在：复制字节。
4. 如果 `<newConfigRoot>\instances.json` 不存在且旧 `instances.json` 存在：复制字节；它只作为 legacy profiles 的迁移输入。
5. 不复制旧 `cache`、`logs`：新缓存可以重建；旧日志保留在原处，不删除。
6. 迁移完成后写一个可选标记 `CMLConfig\migration.json`：
   ```json
   {
     "from": "C:\\Users\\<user>\\AppData\\Local\\ChocoMinecraftLauncher",
     "to": "D:\\CML",
     "migratedAt": "2026-10-25T12:00:00+08:00",
     "keptLegacyGameFolder": true
   }
   ```
   用于只显示一次迁移提示，不参与业务判断。

`instances.json` 迁移为 `LegacyProfiles` 后只读：旧 `JsonProfileStore` 不得再向该文件写入新 profile；如果旧的“新建实例”入口仍存在，必须改为只读展示或隐藏，不能覆盖迁移源。新实例一律来自 `versions` 扫描 / 下载安装。

#### 迁移后的 UI 提示

如果保留了旧默认来源，第一次进入实例页时显示一次 Toast：

```text
已切换到便携目录。旧游戏目录已保留为「旧版游戏目录（AppData）」，不会删除你的存档。
```

只显示一次；`migration.json` 已存在时不再显示。不要用阻塞弹窗。

#### 迁移失败

- 旧 `library.json` JSON 损坏：捕获 `JsonException`，不写新 `library.json`；启动时创建空库，显示 Toast「旧实例库读取失败，原文件已保留」。
- 新目录写入失败：按 §2.3 的阻塞错误处理。
- 旧 `settings.json` 复制失败：记录日志，不阻止启动；下载设置使用默认值。
- 任何情况下都不能删除旧 `%LOCALAPPDATA%\ChocoMinecraftLauncher`。

### 2.6 便携版行为

- 把 EXE 复制到 `D:\CML\` 后启动，首次运行生成：
  - `D:\CML\versions\`
  - `D:\CML\CMLConfig\library.json`
  - `D:\CML\CMLConfig\settings.json`（首次保存时）
  - `D:\CML\CMLConfig\logs\`
- 用户把整个 `D:\CML` 文件夹复制到 `<repo>` 后启动：
  - 默认目录变成 `<repo>`；
  - 旧 `D:\CML` 如果仍在 `library.json` 中，会作为普通来源保留并显示失联 / 可用；
  - 不修改旧目录；
  - 新安装进入 `<repo>\versions`。
- 启动器在只读目录运行时，必须显示错误，不允许写入 `%LOCALAPPDATA%` 作为兜底。
- 单文件发布时，`Assembly.Location` 为空是正常现象；不要用它判断路径。

### 2.7 验收

- [ ] 把标准发布 EXE 放到空目录 `D:\CML\`，启动后生成 `D:\CML\versions` 和 `D:\CML\CMLConfig`。
- [ ] 安装页目标文件夹显示 `默认目录` / `D:\CML`，实际实例路径为 `D:\CML\versions\<名称>`。
- [ ] 扫描器能找到 `D:\CML\versions` 下的新实例；不会去找 `D:\CML\versions\versions`。
- [ ] `library.json`、`settings.json`、`cache`、`logs` 全部在 `CMLConfig` 下；`%LOCALAPPDATA%\ChocoMinecraftLauncher` 不再被新进程写入。
- [ ] 旧 `%LOCALAPPDATA%` 数据存在时首次启动完成迁移；旧目录和旧文件仍在。
- [ ] 旧默认目录有实例时，多出「旧版游戏目录（AppData）」来源，原实例仍可打开、收藏和启动记录不丢。
- [ ] 旧默认目录为空时，旧来源被移除，不产生空的「旧版游戏目录」。
- [ ] 把 EXE 移动到另一个目录后，默认目录跟随新位置；旧目录来源保留。
- [ ] `CMLConfig` 无法创建时，启动器显示阻塞错误并退出，不写 AppData。

---

## 3. 实例等轴加载器图标

### 3.1 当前实现与根因

`BuildInstanceRow()` 当前：

```csharp
var icon = new Border
{
    Width = 42,
    Height = 42,
    Background = (Brush)FindResource(instance.IsBroken ? "BrushCream200" : "BrushOrange100"),
    CornerRadius = (CornerRadius)FindResource("RadiusMedium"),
    Child = instance.IsBroken ? PixelMark(26) : LoaderMark(_services.InstanceCatalog.GetIcon(instance), 30),
    VerticalAlignment = VerticalAlignment.Center
};
```

`LoaderMark()` 当前：

- 根据 `forge` / `neoforge` / `fabric` / `quilt` / `liteloader` / `optifine` 选一个底色；
- 用 `Geometry.Parse()` 画 X、方框、十字、四格、羽毛、圆环；
- 外面套 `Border` 圆角。

这正是截图里的绿色圆角方块、棕色圆角 X。它和 3.4 已经做好的等轴 PNG 完全不是一套视觉，也没有使用加载器资产。

`BuildInstanceDetailsPage()` 同样：

```csharp
titleLine.Children.Add(LoaderMark(_services.InstanceCatalog.GetIcon(instance), 42));
```

### 3.2 资产：九枚 PCL2 等轴 PNG

3.4 已复制四枚版本分类图标：

```text
src/ChocoMinecraftLauncher/Assets/Blocks/Grass.png
src/ChocoMinecraftLauncher/Assets/Blocks/CommandBlock.png
src/ChocoMinecraftLauncher/Assets/Blocks/CobbleStone.png
src/ChocoMinecraftLauncher/Assets/Blocks/GoldBlock.png
```

3.5 按用户要求，从 PCL2 的 `Images/Blocks/` 再复制五枚加载器图标，原样使用，不重绘、不改色、不重新压缩。源目录：`<local-ref>\PCL2\Images\Blocks\`。

| 加载器 | 源文件 | CML 目标路径 | 源尺寸 | 视觉 |
| --- | --- | --- | --- | --- |
| Forge | `Anvil.png` | `src/ChocoMinecraftLauncher/Assets/Blocks/Anvil.png` | 64×64 | 等轴铁砧 |
| NeoForge | `NeoForge.png` | `src/ChocoMinecraftLauncher/Assets/Blocks/NeoForge.png` | 64×64 | 橙色狐狸脸方块 |
| Fabric | `Fabric.png` | `src/ChocoMinecraftLauncher/Assets/Blocks/Fabric.png` | 48×48 | 深色等轴方块 + Fabric 识别色 |
| OptiFine | `GrassPath.png` | `src/ChocoMinecraftLauncher/Assets/Blocks/GrassPath.png` | 64×64 | 等轴草径 |
| LiteLoader | `Egg.png` | `src/ChocoMinecraftLauncher/Assets/Blocks/Egg.png` | 48×48 | 等轴蛋 |

`ChocoMinecraftLauncher.csproj` 的 `Resource` 组必须新增：

```xml
<Resource Include="Assets\Blocks\Anvil.png" />
<Resource Include="Assets\Blocks\NeoForge.png" />
<Resource Include="Assets\Blocks\Fabric.png" />
<Resource Include="Assets\Blocks\GrassPath.png" />
<Resource Include="Assets\Blocks\Egg.png" />
```

保留原有四枚 `Resource`，不要用 `<Content>`、`CopyToOutputDirectory` 或运行时文件路径。必须使用 pack URI：

```csharp
private const string BlockAssetPrefix =
    "pack://application:,,,/ChocoMinecraftLauncher;component/Assets/Blocks/";
```

#### 资产边界

这是 3.5 对 3.4 的明确扩展：

- 允许复制且仅允许复制九枚：
  - `Grass.png`
  - `CommandBlock.png`
  - `CobbleStone.png`
  - `GoldBlock.png`
  - `Anvil.png`
  - `NeoForge.png`
  - `Fabric.png`
  - `GrassPath.png`
  - `Egg.png`
- 除上述九枚外，不复制 `OptiFabric.png`、`RedstoneBlock.png`、`RedstoneLampOn.png`、`RedstoneLampOff.png` 或任何其他 PCL2 资产。
- 不把 Mojang 原始方块贴图、客户端 jar 内的 PNG、Wiki 渲染图打包进仓库或发布物。
- PCL2 目录没有明确 LICENSE；这九枚资产是项目所有者按用户要求明确授权的例外。正式对外发布前，由项目所有者再次确认授权范围；代码仓库保留来源说明。
- `Assets/Blocks/README.md` 记录来源、文件名、尺寸、授权说明，便于追溯。

### 3.3 加载器 → 图标映射

PCL2 的实例图标语义（`ModMinecraft.vb:677-681`）与本项目映射：

| 实例类型 | `InstanceCatalog.GetIcon()` | 资产 | 说明 |
| --- | --- | --- | --- |
| 原版正式版 | `vanilla` | `Grass.png` | 草方块 |
| 原版预览版 / 快照 | `vanilla` + `VersionKind.Snapshot` | `CommandBlock.png` | 命令方块 |
| 原版远古版 | `vanilla` + `VersionKind.Old` | `CobbleStone.png` | 圆石 |
| 原版愚人节版 | `vanilla` + `VersionKind.AprilFools` | `GoldBlock.png` | 金块 |
| Forge | `forge` | `Anvil.png` | 铁砧 |
| NeoForge | `neoforge` | `NeoForge.png` | 狐狸脸 |
| Fabric | `fabric` | `Fabric.png` | Fabric 方块 |
| Quilt | `quilt` | `Fabric.png` | PCL2 将 Quilt 归入 Fabric 图标；徽章文字仍显示 `Quilt` |
| LiteLoader | `liteloader` | `Egg.png` | 蛋 |
| 仅 OptiFine | `optifine` | `GrassPath.png` | 草径 |
| 加载器 + OptiFine | 加载器优先 | 对应加载器资产 | 例如 Forge + OptiFine 仍是铁砧 |
| 损坏实例 | 无 | `PixelMark(26)` + `BrushCream200` | 只对损坏实例保留中性占位 |

硬性规则：

- 加载器图标优先于版本分类图标；只要 `Loader` 是 Forge / NeoForge / Fabric / Quilt / LiteLoader，就显示加载器资产，不再显示草方块。
- OptiFine 不是主加载器；只有 `Loader == "原版"` 且 `OptiFineVersion != null` 时才显示 `GrassPath.png`。
- Quilt 没有单独的 PCL2 资产；复用 `Fabric.png`，靠右侧 `Quilt` 徽章区分。不要新画一套 Quilt 矢量。
- 损坏实例不要显示错误的加载器图标；保留 `PixelMark` 占位。

`InstanceCatalog.InferIcon()` 必须同步修改：当前实现用 `LoaderVersion?.Contains("OptiFine")` 判断仅 OptiFine，3.5 后 `LoaderVersion` 不再拼接 OptiFine，这段会失效。改为：

```csharp
private static string InferIcon(MinecraftInstance instance)
{
    if (instance.Loader.Contains("NeoForge", StringComparison.OrdinalIgnoreCase)) return "neoforge";
    if (instance.Loader.Contains("Forge", StringComparison.OrdinalIgnoreCase)) return "forge";
    if (instance.Loader.Contains("Fabric", StringComparison.OrdinalIgnoreCase)) return "fabric";
    if (instance.Loader.Contains("Quilt", StringComparison.OrdinalIgnoreCase)) return "quilt";
    if (instance.Loader.Contains("LiteLoader", StringComparison.OrdinalIgnoreCase)) return "liteloader";
    if (instance.Loader == "原版" && !string.IsNullOrWhiteSpace(instance.OptFineVersion)) return "optifine";
    return "vanilla";
}
```

`GetIcon()` 的 `Value` 仍存图标语义（`forge` / `neoforge` / …），不存文件名；文件名映射只在 `InstanceIconAssets` 内做，避免把资产名写进 `library.json`。

### 3.4 新增 `InstanceIconAssets` 工厂

新增 `Controls/InstanceIconAssets.cs`，集中管理资产映射和缓存，避免实例列表、详情页、安装页三处各写一套。

建议接口：

```csharp
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ChocoMinecraftLauncher.Models;

namespace ChocoMinecraftLauncher.Controls;

public static class InstanceIconAssets
{
    private const string Prefix =
        "pack://application:,,,/ChocoMinecraftLauncher;component/Assets/Blocks/";

    private static readonly Dictionary<string, BitmapSource?> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    public static string AssetForLoader(string icon) => icon.Trim().ToLowerInvariant() switch
    {
        "forge" => "Anvil.png",
        "neoforge" => "NeoForge.png",
        "fabric" => "Fabric.png",
        "quilt" => "Fabric.png",
        "liteloader" => "Egg.png",
        "optifine" => "GrassPath.png",
        _ => "Grass.png"
    };

    public static string AssetForVersionKind(InstanceVersionKind kind) => kind switch
    {
        InstanceVersionKind.Snapshot => "CommandBlock.png",
        InstanceVersionKind.Old => "CobbleStone.png",
        InstanceVersionKind.AprilFools => "GoldBlock.png",
        _ => "Grass.png"
    };

    public static string ResolveAsset(MinecraftInstance instance, string icon) =>
        icon.Equals("vanilla", StringComparison.OrdinalIgnoreCase)
            ? AssetForVersionKind(instance.VersionKind)
            : AssetForLoader(icon);

    public static Image Create(string assetName, double size)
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
            Source = Get(assetName)
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return image;
    }

    public static Image CreateForInstance(MinecraftInstance instance, string icon, double size) =>
        Create(ResolveAsset(instance, icon), size);

    public static BitmapSource? GetSource(string assetName) => Get(assetName);

    private static BitmapSource? Get(string assetName)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(assetName, out var cached)) return cached;
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(Prefix + assetName, UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bitmap.EndInit();
                bitmap.Freeze();
                Cache[assetName] = bitmap;
                return bitmap;
            }
            catch (Exception exception)
            {
                System.Diagnostics.Debug.WriteLine($"Instance icon failed: {assetName}: {exception}");
                Cache[assetName] = null;
                return null;
            }
        }
    }
}
```

要求：

- 使用 `BitmapCacheOption.OnLoad` + `Freeze()`；图标在 UI 线程创建，但只加载一次。
- 资产缺失时返回 `null` 图片源，固定尺寸不变；不能抛异常导致实例列表崩溃。
- 资产名称大小写必须与文件系统一致：`CobbleStone.png` 的 `S` 大写。
- 不读取 `<local-ref>` 运行时目录；资产已经打包在 CML 程序集内。
- 不新增 `BlockIconService`，不做运行时渲染。

现有 `MainWindow.xaml.cs` 里的 `BlockIconUris` / `GetBlockIcon` 可以保留给版本列表的 `BlockIcon(category, size)`，但应改为调用 `InstanceIconAssets.Create`，避免两套缓存和两套 URI。

### 3.5 实例列表接入

`BuildInstanceRow()` 改为：

```csharp
FrameworkElement iconContent;
if (instance.IsBroken)
{
    iconContent = new Border
    {
        Width = 42,
        Height = 42,
        Background = (Brush)FindResource("BrushCream200"),
        CornerRadius = (CornerRadius)FindResource("RadiusMedium"),
        Child = PixelMark(26)
    };
}
else
{
    iconContent = new Border
    {
        Width = 42,
        Height = 42,
        Background = Brushes.Transparent,
        Child = InstanceIconAssets.CreateForInstance(
            instance,
            _services.InstanceCatalog.GetIcon(instance),
            38)
    };
}

var icon = new Border
{
    Width = 42,
    Height = 42,
    Child = iconContent,
    VerticalAlignment = VerticalAlignment.Center
};
```

视觉要求：

- 正常实例不再有 `BrushOrange100` 圆角背景；透明底直接显示等轴 PNG，彻底消除“彩色圆角块 + 字形”的旧观感。
- 列表图标显示尺寸 38px（42px 容器内留 2px 呼吸位）；PNG 本身 64×64 或 48×48，按 `Stretch.Uniform` 缩放。
- 不裁剪、不拉伸变形；`RenderOptions.BitmapScalingMode = HighQuality`。
- 行高、图标列 52px、文字间距不变；不要因为换图改列表布局。
- 加载器徽章（`Badge(instance.Loader)`）继续保留，ToolTip 用 `LoaderDisplay`；图标和文字徽章不重复表达同一个信息也没关系。

### 3.6 详情页接入

`BuildInstanceDetailsPage()` 的标题行改为：

```csharp
titleLine.Children.Add(
    InstanceIconAssets.CreateForInstance(
        instance,
        _services.InstanceCatalog.GetIcon(instance),
        42));
```

要求：

- 详情页图标与列表图标使用同一 `ResolveAsset`，不能一个显示铁砧、一个显示草方块。
- 损坏实例使用与列表一致的 `PixelMark` 占位。
- 详情页标题行高度不因图标变化跳动；42×42 容器固定。
- 删除 `LoaderMark()` 方法；如果还有非实例位置使用它，改为 `PixelMark` 或明确的品牌图形，不能继续保留“实例加载器矢量图标”语义。

### 3.7 版本类别 `VersionKind`

新增枚举：

```csharp
public enum InstanceVersionKind
{
    Release,
    Snapshot,
    Old,
    AprilFools,
    Unknown
}
```

`MinecraftInstance` 末尾追加可选字段：

```csharp
InstanceVersionKind VersionKind = InstanceVersionKind.Release
```

`InstanceScanner` 在读取版本 JSON 时按以下规则分类：

| 条件 | Kind |
| --- | --- |
| `type == "fool"`、命中已知愚人节版本 ID（`15w14a`、`1.rv-pre1`、`3d shareware v1.34`、`20w14∞`、`22w13oneblockatatime`、`23w13a_or_b`、`24w14potato`、`25w14craftmine`、`26w14a` 等），或 `releaseTime` 的月 / 日为 4 月 1 日且 `type` 为 `snapshot` / `fool` | `AprilFools` |
| `type == "old_beta"` 或 `"old_alpha"` | `Old` |
| `releaseTime.Year` 在 2000–2013 之间（PCL2 旧版语义） | `Old` |
| `type == "snapshot"` 且 `id` 以 `1.` 开头、不含 `combat` / `rc` / `experimental` / `pre` | `Release` |
| `type == "snapshot"` 或 `type == "pending"` | `Snapshot` |
| `type == "release"` | `Release` |
| 无类型但有合法 `MinecraftVersion` | `Release`（保守默认，避免全部变未知） |
| 损坏 / 无法读取 | `Unknown` |

注意：

- 愚人节判断优先于 `type == "release"`，因为部分愚人节版本 JSON 也写 `release`。
- `type == "fool"` 是 PCL2 的显式愚人节标记，必须优先于 `release` / `snapshot`。
- 版本名包含 `w`、`snapshot`、`rc`、`pre`、`experimental`、`-` 时按 `Snapshot` 处理（PCL2 `IsSnapshotName` 语义）；但 4 月 1 日 / 已知愚人节名称仍优先归入 `AprilFools`。
- 这个分类只影响原版实例的方块图标；加载器实例始终使用加载器图标。
- 不要把 `VersionKind` 写进 `library.json` 的用户覆盖；它是扫描派生字段。
- 如果 `MinecraftVersion` 为空但 `VersionKind` 能判定，仍显示 `Unknown` 图标占位，不要伪造版本号。

### 3.8 验收

- [ ] 实例列表中的 1.12.2 原版显示草方块，不再是绿色圆角字形。
- [ ] Forge 实例显示 `Anvil.png` 铁砧，不再是棕色 X。
- [ ] NeoForge 显示 `NeoForge.png` 狐狸脸；Fabric 显示 `Fabric.png`；Quilt 显示 `Fabric.png` + `Quilt` 徽章；LiteLoader 显示 `Egg.png`。
- [ ] 仅 OptiFine 的实例显示 `GrassPath.png`；Forge + OptiFine 仍显示铁砧。
- [ ] 详情页标题左侧图标与实例列表完全一致。
- [ ] 快照 / 远古 / 愚人节原版实例分别显示命令方块 / 圆石 / 金块。
- [ ] 损坏实例显示中性 `PixelMark`，不显示错误的加载器图标。
- [ ] 全项目搜索 `LoaderMark` 为 0 处；实例图标代码不再使用 `Geometry.Parse`。
- [ ] 断网、无客户端 jar、删除旧 AppData 缓存后，实例图标仍完整显示。

---

## 4. 安装游戏页的动态 Hero 图标

### 4.1 当前实现与根因

`BuildGameVersionInstallPage()` 当前：

```csharp
var hero = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 14) };
hero.Children.Add(BlockIcon(GameVersionCategory(version), 48));
```

这里只根据 Minecraft 版本分类选图，完全不读：

```csharp
_gameVersionInstallLoader
_gameVersionInstallOptiFine
```

所以选择 NeoForge 后，Hero 仍是草方块；勾选 OptiFine 后也不会变。

### 4.2 目标规则

Hero 图标按以下优先级选择，命中即停：

| 优先级 | 条件 | 图标 |
| --- | --- | --- |
| 1 | 已选 `Forge` | `Anvil.png` |
| 2 | 已选 `NeoForge` | `NeoForge.png` |
| 3 | 已选 `Fabric` | `Fabric.png` |
| 4 | 已选 `Quilt` | `Fabric.png` |
| 5 | 已选 `LiteLoader` | `Egg.png` |
| 6 | 未选加载器且 `_gameVersionInstallOptiFine == true` | `GrassPath.png` |
| 7 | 未选加载器且未勾选 OptiFine | 按 `GameVersionCategory(version)` 使用 `Grass` / `CommandBlock` / `CobbleStone` / `GoldBlock` |

注意：

- 加载器优先于 OptiFine；Forge + OptiFine 仍然显示铁砧，不是草径。
- 选择加载器但还没选具体版本时，Hero 已经显示加载器图标；不要等到选版本才变。
- 切换回「原版」时，如果 OptiFine 仍勾选，显示草径；取消 OptiFine 后回到版本分类方块。
- 加载器选项行的小图标也按同一规则，列表项不显示 OptiFine 覆盖主加载器。

### 4.3 实现方式

在 `BuildGameVersionInstallPage()` 中创建可更新的 Hero `Image`：

```csharp
var heroIcon = new Image
{
    Width = 48,
    Height = 48,
    Stretch = Stretch.Uniform,
    SnapsToDevicePixels = true,
    UseLayoutRounding = true
};
RenderOptions.SetBitmapScalingMode(heroIcon, BitmapScalingMode.HighQuality);

void RefreshHeroIcon()
{
    var asset = ResolveInstallHeroAsset(version);
    heroIcon.Source = InstanceIconAssets.GetSource(asset);
}

RefreshHeroIcon();
hero.Children.Add(heroIcon);
```

`InstanceIconAssets` 需要公开：

```csharp
public static BitmapSource? GetSource(string assetName);
```

- `ResolveInstallHeroAsset(MinecraftVersionEntry version)` 读取当前 `_gameVersionInstallLoader` 与 `_gameVersionInstallOptiFine`：

```csharp
private string ResolveInstallHeroAsset(MinecraftVersionEntry version)
{
    if (!string.IsNullOrWhiteSpace(_gameVersionInstallLoader))
        return InstanceIconAssets.AssetForLoader(_gameVersionInstallLoader);

    if (_gameVersionInstallOptiFine)
        return "GrassPath.png";

    return InstanceIconAssets.AssetForVersionKind(
        GameVersionCategoryToKind(GameVersionCategory(version)));
}
```

- `GameVersionCategoryToKind` 将现有 0/1/2/3 映射到 `Release/Snapshot/Old/AprilFools`；不要复制两套分类逻辑。
- Loader 选择事件当前会 `await NavigateAsync(LauncherPage.GameVersionInstall)` 重建页面；重建时 `_gameVersionInstallLoader` 已经更新，所以 Hero 会正确。不要改成只改文字不重建，除非同时调用 `RefreshHeroIcon()`。
- OptiFine 的 `Checked` / `Unchecked` 当前不会导航，必须在事件里调用 `RefreshHeroIcon()`：

```csharp
optiCheck.Checked += (_, _) =>
{
    _gameVersionInstallOptiFine = true;
    RefreshHeroIcon();
    RefreshInstallValidation();
};
optiCheck.Unchecked += (_, _) =>
{
    _gameVersionInstallOptiFine = false;
    RefreshHeroIcon();
    RefreshInstallValidation();
};
```

- 如果以后新增「加载器版本选择」影响 Hero（当前不影响），在对应事件里同样调用刷新；不要依赖页面重建。

### 4.4 加载器选项行的小图标

为了让用户在选择前就能预期图标，加载器单选行增加 20×20 等轴图标：

```text
[✓] [铁砧 20] Forge        47.4.6 · 稳定版
[ ] [狐狸 20] NeoForge     选择版本
[ ] [Fabric 20] Fabric     0.16.10 · 稳定版
[ ] [蛋 20] LiteLoader     选择版本
```

要求：

- `原版` 行使用当前版本分类方块（草 / 命令 / 圆石 / 金块），不是空白。
- `Forge` → `Anvil.png`；`NeoForge` → `NeoForge.png`；`Fabric` → `Fabric.png`；`Quilt` → `Fabric.png`；`LiteLoader` → `Egg.png`。
- `OptiFine（可选）` 小节标题左侧放 20×20 `GrassPath.png`。
- 小图标只做视觉提示，不改变单选逻辑、不改变自动命名、不改变安装版本列表。
- 图标垂直居中，和文字基线视觉对齐；行高保持 3.3 / 3.2 的紧凑密度，不因图标变高。

### 4.5 验收

- [ ] 未选加载器、未勾 OptiFine：Hero 显示当前版本分类方块。
- [ ] 选择 Forge → Hero 立即变铁砧；NeoForge → 狐狸；Fabric / Quilt → Fabric 方块；LiteLoader → 蛋。
- [ ] 选择 Fabric 后勾选 OptiFine，Hero 仍是 Fabric 方块；取消 Fabric、保留 OptiFine → 草径。
- [ ] 未选加载器时勾选 OptiFine，Hero 立即从草方块变草径；取消后恢复。
- [ ] 选择加载器但未选具体加载器版本时，Hero 已是加载器图标。
- [ ] 加载器选项行左侧小图标与 Hero 一致。
- [ ] 目标文件夹仍默认「默认目录」/`D:\CML`，没有因为换图标回退到 AppData。
- [ ] 切换加载器不会重置用户手动输入的实例名、目标文件夹和滚动位置（按 3.3 规则）。

---

## 5. 社区项目图片：WebP、异步、缓存与回退

### 5.1 当前实现与根因

`BuildCommunityProjectRow()` 当前：

```csharp
var icon = PixelMark(50);
if (Uri.TryCreate(project.IconUrl, UriKind.Absolute, out var iconUri) && iconUri.Scheme == Uri.UriSchemeHttps)
{
    var image = new Image
    {
        Width = 50,
        Height = 50,
        Stretch = Stretch.UniformToFill,
        Source = new System.Windows.Media.Imaging.BitmapImage(iconUri)
    };
    icon = new Grid { Width = 50, Height = 50, Children = { image } };
}
```

详情页同样：

```csharp
projectIcon = new Border
{
    Width = 56,
    Height = 56,
    CornerRadius = new CornerRadius(8),
    ClipToBounds = true,
    Child = new Image
    {
        Source = new System.Windows.Media.Imaging.BitmapImage(detailsIconUri),
        Stretch = Stretch.UniformToFill
    }
};
```

问题：

- `new BitmapImage(uri)` 同步发起网络 / 解码，阻塞列表构建；
- WPF 默认 WIC 解码链不支持 WebP；Modrinth 大量 `icon_url` 是 `.webp`；
- 没有 `BitmapCacheOption.OnLoad`、没有缓存、没有失败回退；
- 加载失败时 `Image.Source` 为空，留下透明 / 空白，看起来就是图片缺失；
- 没有并发限制，快速翻页会同时请求大量图片；
- `CommunitySearchService.Merge()` 用 `best.IconUrl`，当合并的 CF / MR 项目中最佳标题项没有图标时，会丢掉另一个来源的可用图标。

### 5.2 目标方案

#### 数据层

在 `CommunitySearchService.Merge()` 中改为从所有候选项目挑选第一个非空图标：

```csharp
var iconUrl = candidates
    .Select(candidate => candidate.Project.IconUrl)
    .FirstOrDefault(url => !string.IsNullOrWhiteSpace(url));
```

不要按标题排序选图标；图标和标题来源可以不同。仍保留 `ProjectId` / `Slug` 等来源字典，不能因为换图标改变下载来源。

`CommunityProjectCard.IconUrl` 保持现有字段，不做模型破坏性改动。CurseForge 的 `thumbnailUrl` 继续使用；Modrinth 的 `icon_url` 继续使用。

#### 新增 `CommunityImageService`

新增 `Services/CommunityImageService.cs`，单例，`App` 持有。建议接口：

```csharp
public sealed class CommunityImageService : IDisposable
{
    public Task<BitmapSource?> GetAsync(
        string? url,
        int decodeSize,
        CancellationToken cancellationToken = default);
}
```

职责：

1. 规范化 URL；
2. 查内存缓存 / 磁盘缓存；
3. 限制并发请求；
4. 下载原始字节；
5. 用 SkiaSharp 解码 PNG / JPEG / WebP；
6. 按显示尺寸等比缩放并居中裁切；
7. 冻结 `BitmapSource` 返回；
8. 失败返回 `null`，不抛到 UI。

#### NuGet 依赖

WPF 的 WIC 不能保证 WebP。使用 SkiaSharp（MIT）解码，不依赖系统 WebP codec：

```xml
<ItemGroup>
  <PackageReference Include="SkiaSharp" Version="4.153.1" />
  <PackageReference Include="SkiaSharp.NativeAssets.Win32" Version="4.153.1" />
</ItemGroup>
```

要求：

- 两个包版本必须一致；
- `SkiaSharp.NativeAssets.Win32` 必须随单文件发布一起打包；现有 `IncludeNativeLibrariesForSelfExtract=true` 保留；
- 在 `THIRD_PARTY_NOTICES.md` 增加 SkiaSharp 的 MIT 许可说明和版本；
- 不在 UI 线程调用 `SKBitmap.Decode`；
- 如果实现时 4.153.1 不可用，选用同一主版本的稳定版，并同步更新两个包，不要一个 3.x 一个 4.x。

### 5.3 下载与解码流程

```text
GetAsync(url, size, ct)
  │
  ├─ url null / 非 https / host 不在允许列表 → null
  ├─ 内存缓存 key = hash(url) + ":" + size → 命中直接返回
  ├─ 磁盘缓存 CMLConfig\cache\images\{sha256}.bin 且未过期 → 读取字节
  ├─ 否则 HTTP GET（8 秒超时，最大 4 MiB）
  │    ├─ 非 2xx → 记录负缓存 → null
  │    ├─ Content-Type 不是 image/* → null
  │    └─ 写入磁盘缓存（临时文件 + Move）
  ├─ SkiaSharp 解码 → 等比缩放到 size×size → PNG bytes
  ├─ BitmapImage(StreamSource, OnLoad) → Freeze()
  └─ 写内存缓存 → 返回
```

具体实现要求：

- `HttpClient` 使用独立的 `SocketsHttpHandler`，不要复用 CurseForge / Mojang API 的客户端；
- `User-Agent: ChocoMinecraftLauncher/0.1`；
- `Accept: image/avif,image/webp,image/png,image/jpeg,image/*;q=0.8`；
- `Timeout = TimeSpan.FromSeconds(8)`；
- 不发送 CurseForge API Key、Cookie、Authorization；
- `HttpCompletionOption.ResponseHeadersRead`；
- 先检查 `Content-Length`，超过 4 MiB 直接丢弃；没有 `Content-Length` 时用 `CopyToAsync` 限流读取，超过上限取消；
- 磁盘缓存 TTL 7 天；内存缓存随进程生命周期；
- 负缓存（404 / 解码失败）10 分钟内不重复请求同一 URL，避免列表反复闪烁；
- 磁盘文件名只使用 SHA-256，不把原始 URL 写进文件名；URL 本身不落日志明文（可记录 host + 状态码）；
- 写入磁盘缓存使用 `.tmp` + `File.Move(..., true)`；失败不影响图片返回；
- 并发上限 6；`SemaphoreSlim(6)`；页面切换时取消旧请求；
- `BitmapImage` 必须在后台线程创建后 `Freeze()`，再回到 UI 线程设置；不要在 UI 线程做 Skia 解码。

### 5.4 SkiaSharp 解码与 WPF 转换

示意实现（按实际 SkiaSharp 版本的 API 微调，保持行为一致）：

```csharp
private static BitmapSource? Decode(byte[] bytes, int size)
{
    using var source = SKBitmap.Decode(bytes);
    if (source is null || source.Width <= 0 || source.Height <= 0) return null;

    // 等比缩放并居中裁切到 size×size，避免非正方形图标被拉扁。
    var scale = Math.Max((double)size / source.Width, (double)size / source.Height);
    var width = Math.Max(1, (int)Math.Round(source.Width * scale));
    var height = Math.Max(1, (int)Math.Round(source.Height * scale));
    using var scaled = source.Resize(
        new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul),
        SKFilterQuality.High);
    if (scaled is null) return null;

    using var surface = SKSurface.Create(
        new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
    surface.Canvas.Clear(SKColors.Transparent);
    var left = (size - width) / 2f;
    var top = (size - height) / 2f;
    surface.Canvas.DrawBitmap(scaled, left, top);

    using var snapshot = surface.Snapshot();
    using var png = snapshot.Encode(SKEncodedImageFormat.Png, 100);
    if (png is null) return null;
    using var stream = png.AsStream();

    var bitmap = new BitmapImage();
    bitmap.BeginInit();
    bitmap.CacheOption = BitmapCacheOption.OnLoad;
    bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
    bitmap.StreamSource = stream;
    bitmap.EndInit();
    bitmap.Freeze();
    return bitmap;
}
```

补充：

- `Source` 为 `SKBitmap` 时，`Resize` / `SKFilterQuality` 的可用性随 SkiaSharp 版本变化；如果 4.x 已改为 `SKSamplingOptions`，按当前稳定 API 等价替换；
- 不要用 `System.Drawing.Common` 作为兜底：它在非 Windows / 单文件场景不可靠，也不保证 WebP；
- 不要用 `WebClient` / `Image.FromStream`；
- 解码尺寸固定为显示尺寸的 2 倍：列表 50 → 100，详情 56 → 112；避免 Retina / 高 DPI 模糊；
- 返回的 `BitmapSource` 必须 `Freeze()`，否则跨线程设置 `Image.Source` 会抛异常。

### 5.5 UI 接入

#### 列表行

`BuildCommunityProjectRow()` 改为：

```csharp
var placeholder = PixelMark(50);
var image = new Image
{
    Width = 50,
    Height = 50,
    Stretch = Stretch.UniformToFill,
    Opacity = 0
};
RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
var iconHost = new Grid
{
    Width = 50,
    Height = 50,
    Background = (Brush)FindResource("BrushCream100"),
    ClipToBounds = true,
    Children = { placeholder, image }
};

_ = LoadCommunityIconAsync(project.IconUrl, image, placeholder, 100);
```

`LoadCommunityIconAsync`：

```csharp
private async Task LoadCommunityIconAsync(
    string? url,
    Image image,
    FrameworkElement placeholder,
    int decodeSize)
{
    if (string.IsNullOrWhiteSpace(url)) return;
    try
    {
        var bitmap = await _services.CommunityImages.GetAsync(
            url, decodeSize, _communityImageCancellation.Token);
        if (bitmap is null) return;
        image.Source = bitmap;
        image.Opacity = 1;
        placeholder.Visibility = Visibility.Collapsed;
    }
    catch (OperationCanceledException)
    {
        // 页面切换 / 窗口关闭，正常取消。
    }
    catch (Exception exception)
    {
        Debug.WriteLine($"Community icon failed: {exception.Message}");
        // 保留占位图，不弹窗、不影响列表。
    }
}
```

- `_communityImageCancellation` 是下载中心 / 社区搜索页的 `CancellationTokenSource`，切换页签或离开页面时 `Cancel()` 并重建；
- 每行只发起一次请求；不要在每个 `ScrollChanged` / `MouseEnter` 里重复加载；
- 如果图片在控件卸载后才返回，设置 `Source` 也不会崩溃，但应尽量用取消令牌；
- `ImageFailed` 事件作为最后兜底：

```csharp
image.ImageFailed += (_, _) =>
{
    image.Visibility = Visibility.Collapsed;
    placeholder.Visibility = Visibility.Visible;
};
```

#### 详情页

`BuildCommunityProjectDetailsPage()` 同样改为占位 + 异步：

```csharp
var projectIcon = new Grid
{
    Width = 56,
    Height = 56,
    Background = (Brush)FindResource("BrushCream100"),
    ClipToBounds = true,
    Children = { PixelMark(56), detailImage }
};
_ = LoadCommunityIconAsync(project.IconUrl, detailImage, placeholder, 112);
```

要求：

- 详情页 56×56，圆角 8 由外层 `Border` 提供；`Grid` 只负责裁切；
- 列表 50×50，圆角 8；`ClipToBounds = true`；
- 占位图 `PixelMark` 使用 Choco 的橙色 / 棕色系，不能是空白透明块；
- 加载成功后占位图隐藏；失败后始终保留占位图；
- 不因为图片加载改变行高、列表滚动位置或点击区域。

### 5.6 安全与隐私

- 只允许 `https`；`http` 直接拒绝，不回退到明文。
- 只允许以下 host（含子域判断，必须用后缀匹配，不能用 `Contains`）：
  - `cdn.modrinth.com`
  - `media.forgecdn.net`
  - `edge.forgecdn.net`
- 拒绝 `localhost`、`127.0.0.1`、`::1`、私有网段和任意 IP 字面量。
- 如果项目图标 URL 来自其他 host，保留占位图并不请求；不要为了显示图片开放任意 URL。
- 不携带 CurseForge API Key；图片 CDN 是公开资源。
- 日志只记录 host、状态码、耗时；不记录完整 URL 查询串（当前图标 URL 没有敏感信息，但保持一致）。
- 缓存目录不写入用户凭据；`CMLConfig` 不应被同步到公共云盘时泄露敏感内容。

### 5.7 验收

- [ ] 搜索模组，截图中的 Not Enough Animations、Entity Model Features、Xaero's Minimap、Sodium Extra 全部显示图标。
- [ ] AppleSkin、VeinMiner 等 PNG 图标继续正常显示。
- [ ] 快速切换模组 / 整合包 / 资源包页签，不卡顿、不抛异常、不残留旧页面的图片。
- [ ] 断网启动并进入下载中心：列表显示占位图，不崩溃；恢复网络后重新搜索能显示图片。
- [ ] 单个图片 404：该行保持占位图，其他行不受影响。
- [ ] 详情页 Hero 图片与列表行图片一致；详情页返回列表不重新闪烁。
- [ ] 重启启动器后第二次打开同一项目，图片从磁盘缓存读取，不再发网络请求。
- [ ] 用 Fiddler / 代理确认请求头没有 CurseForge API Key，且只请求 HTTPS 允许 host。
- [ ] 100% 缩放和 150% DPI 下图标不模糊、不变形。

---

## 6. Minecraft 与加载器版本识别

### 6.1 当前实现与根因

`InstanceScanner.ReadVersion()` 当前：

```csharp
var versionId = StringProperty(root, "id") ?? versionFolderName;
var loader = DetectLoader(root, versionId);
var minecraftVersion = StringProperty(root, "inheritsFrom")
    ?? (loader.Loader.Equals("原版", StringComparison.OrdinalIgnoreCase) ? versionId : null);
```

问题：

- 只读 `inheritsFrom`；真实整合包没有这个字段，于是 `MinecraftVersion = null`；
- 对原版直接把 `id` 当版本；如果 `id` 是 `1.20.1 forge ...`，会显示错误的长名称；
- `DetectLoader()` 只查 `net.neoforged:neoforge` 和 `net.minecraftforge:forge`；
- 真实 Forge 1.20.1 使用 `net.minecraftforge:fmlloader:1.20.1-47.4.6`；
- 真实 NeoForge 1.21.1 使用 `net.neoforged.fancymodloader:loader:4.0.43`，但 FML 版本不是 NeoForge 版本；
- 真实加载器版本写在 `arguments.game` 的 `--fml.forgeVersion` / `--fml.neoForgeVersion` 中；
- HMCL 生成的版本可能使用 `patches` 数组，根本没有 `inheritsFrom`。

### 6.2 目标数据模型

`MinecraftInstance` 末尾增加可选字段（保持现有构造调用兼容）：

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
    public string Key => $"{FolderId:N}/{VersionFolderName.ToLowerInvariant()}";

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

要求：

- `LoaderVersion` 只保存主加载器版本，不拼接 `+ OptiFine`；
- `OptiFineVersion` 保存 OptiFine 原始版本（如 `1.20.1_HD_U_I6`），UI 只显示 `+ OptiFine`，Tooltip 可显示完整值；
- `VersionKind` 只用于图标分类；
- 损坏实例：`MinecraftVersion = null`、`Loader = "未知"`、`LoaderVersion = null`、`VersionKind = Unknown`；
- 原版：`Loader = "原版"`、`LoaderVersion = null`；
- 仅 OptiFine：`Loader = "原版"`、`LoaderVersion = null`、`OptiFineVersion != null`；
- 加载器 + OptiFine：`Loader = "Forge"`、`LoaderVersion = "47.4.6"`、`OptiFineVersion != null`。

### 6.3 Minecraft 版本解析优先级

按以下顺序取第一个通过校验的值：

1. `clientVersion`（字符串，且符合版本格式）；
2. HMCL `patches` 数组中 `id == "game"` 的 `version`；
3. `arguments.game` 中 `--fml.mcVersion` 的下一个字符串；
4. `inheritsFrom`：如果 `jar` 非空且通过版本校验，优先用 `jar`（PCL2 对 LiteLoader / 部分整合包的行为）；否则递归解析父链，取最终基础版本，不能显示中间加载器 profile 名；
5. `jar` 字段（没有 `inheritsFrom` 时，且通过版本格式校验）；
6. `libraries` 坐标中的 Minecraft 版本前缀：`net.minecraftforge:forge:1.20.1-47.4.6`、`net.minecraftforge:fmlloader:1.20.1-47.4.6`、`optifine:OptiFine:1.20.1_HD_U_I6`、`net.fabricmc:intermediary:1.20.1` 等，只取坐标版本的首个 MC 版本段；
7. `downloads.client.url` 中可提取的版本号（仅当正则明确捕获，如 `/1.20.1/`）；
8. `id` 字段，且只在它本身是纯版本格式时使用；
9. 无法确定 → `null`，UI 显示「未知」。

硬性规则：

- **禁止**把 `versionFolderName`、实例显示名、整合包名称当作 Minecraft 版本；
- **禁止**把 `id` 中的任意数字拼成版本；只有 `id` 整体符合版本格式时才可作为最后兜底；
- `clientVersion` 优先于 `inheritsFrom`，因为整合包经常没有 `inheritsFrom` 但有 `clientVersion`；
- `inheritsFrom` 可能指向一个加载器 profile（而非纯原版），必须递归解析到基础版本，不能直接显示加载器 profile 名；
- 版本格式校验建议（`26.1` / `26.3` 这类新版本号必须通过，`47.4.6` 这类加载器版本不能通过）：

```csharp
private static bool LooksLikeMinecraftVersion(string? value) =>
    !string.IsNullOrWhiteSpace(value) &&
    (Regex.IsMatch(value, @"^(?:1\.[0-9]+(?:\.[0-9]+)?(?:(?:-| )(?:pre|rc|snapshot-?)[0-9]*)?|(?:2[6-9]|3[0-9])\.[0-9]+(?:\.[0-9]+)?(?:[-_][A-Za-z0-9._-]+)?)$")
     || Regex.IsMatch(value, @"^[0-9]{2}w[0-9]{2}[a-z]$"));
```

允许：`1.20.1`、`1.7.10`、`1.20.1-rc1`、`1.20.1-pre1`、`24w14a`、`26.1`、`26.3`。
拒绝：`1.20.1 forge [GTO]...`、`GregTech Odyssey`、`All the Mods 10`、`47.4.6`、`21.1.247`。

### 6.4 `arguments.game` 解析

`arguments` 可能是对象：

```json
{
  "arguments": {
    "game": ["--username", "...", "--fml.forgeVersion", "47.4.6", "--fml.mcVersion", "1.20.1"]
  }
}
```

也可能是数组（1.13 以前 / 部分启动器）：

```json
{
  "arguments": ["--username", "...", "--fml.mcVersion", "1.20.1"]
}
```

必须实现：

```csharp
private static Dictionary<string, string> ReadGameArguments(JsonElement root)
{
    var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    IEnumerable<JsonElement> values = [];
    if (root.TryGetProperty("arguments", out var arguments))
    {
        if (arguments.ValueKind == JsonValueKind.Object
            && arguments.TryGetProperty("game", out var game)
            && game.ValueKind == JsonValueKind.Array)
            values = game.EnumerateArray();
        else if (arguments.ValueKind == JsonValueKind.Array)
            values = arguments.EnumerateArray();
    }

    var flattened = new List<string>();
    foreach (var value in values)
        FlattenArgumentValue(value, flattened);

    for (var index = 0; index < flattened.Count - 1; index++)
    {
        var key = flattened[index];
        if (!key.StartsWith("--", StringComparison.Ordinal)) continue;
        if (!result.ContainsKey(key)) result[key] = flattened[index + 1];
        index++;
    }
    return result;
}

private static void FlattenArgumentValue(JsonElement value, List<string> output)
{
    if (value.ValueKind == JsonValueKind.String)
    {
        var text = value.GetString();
        if (!string.IsNullOrWhiteSpace(text)) output.Add(text);
        return;
    }
    if (value.ValueKind == JsonValueKind.Array)
    {
        foreach (var item in value.EnumerateArray()) FlattenArgumentValue(item, output);
        return;
    }
    if (value.ValueKind == JsonValueKind.Object
        && value.TryGetProperty("value", out var nested))
    {
        FlattenArgumentValue(nested, output);
    }
}
```

要求：

- 只读 `arguments.game`，不要读 `arguments.jvm` 中的 `-D...` 参数来当版本；
- 参数值可能被包在 `{ "rules": ..., "value": [...] }` 对象里；递归展开；
- 参数 key 大小写不敏感；
- 同名参数以第一次出现为准，不要被后面的重复参数覆盖；
- 不对 `${...}` 占位符做替换。

### 6.5 HMCL `patches` 解析

HMCL 版本 JSON 可能：

```json
{
  "patches": [
    { "id": "game", "version": "1.12.2" },
    { "id": "forge", "version": "14.23.5.2859" }
  ]
}
```

解析规则：

- `id == "game"` → Minecraft 版本候选；
- `id == "forge"` → Forge 版本；
- `id == "neoforge"` → NeoForge 版本；
- `id == "fabric"` → Fabric 版本；
- `id == "quilt"` → Quilt 版本；
- `id == "liteloader"` → LiteLoader 版本；
- `id == "optifine"` → OptiFine 版本；
- `id` 大小写不敏感；
- `version` 必须是字符串；空字符串忽略。

`patches` 只是证据之一；如果 libraries / arguments 中有更具体版本，按 §6.6 的优先级合并。

### 6.6 加载器识别优先级

必须先合并当前 JSON 与 `inheritsFrom` 父链的 `libraries` 和 `arguments`，再按以下顺序判断：

| 优先级 | 加载器 | 识别依据 |
| --- | --- | --- |
| 1 | NeoForge | `--fml.neoForgeVersion` 存在；或 `net.neoforged:neoforge`；或 `net.neoforged:forge`；或 `net.neoforged.fancymodloader:loader`；或 `id` 符合 `^\d+\.\d+(?:\.\d+)?[ _-]neoforge\b` |
| 2 | Forge | `--fml.forgeVersion` 存在；或 `net.minecraftforge:forge`；或 `net.minecraftforge:minecraftforge`；或 `net.minecraftforge:fmlloader`；或 `id` 符合 `^\d+\.\d+(?:\.\d+)?[ _-]forge\b` |
| 3 | Quilt | `org.quiltmc:quilt-loader`；或 `id` 符合 `^\d+\.\d+(?:\.\d+)?[ _-]quilt\b` |
| 4 | Fabric | `net.fabricmc:fabric-loader`；或 `id` 符合 `^\d+\.\d+(?:\.\d+)?[ _-]fabric\b` |
| 5 | LiteLoader | `com.mumfrey:liteloader`；或 `id` 符合 `^\d+\.\d+(?:\.\d+)?[ _-]liteloader\b` |
| 6 | OptiFine（附加） | `optifine:OptiFine` / `optifine:optifine`；或 `id` 含独立 `optifine` token |
| 7 | 原版 | 以上都不命中 |

关键规则：

- NeoForge 必须在 Forge 之前判断。NeoForge 整合包可能带有 `net.minecraftforge:srgutils` 等库，不能看到 `net.minecraftforge:` 就判 Forge。
- 只有 `net.minecraftforge:forge` / `minecraftforge` / `fmlloader` 才算 Forge 证据；`srgutils`、`accesstransformers`、`coremods` 等是公共库，不是加载器。
- `net.neoforged.fancymodloader:loader` 是 NeoForge 的**标记**，但其版本 `4.0.43` 不是 NeoForge 版本；
- `--fml.fmlVersion` 同样不是 NeoForge 版本；
- `id` 兜底必须要求「纯版本前缀 + 分隔符 + 加载器 token」，不能用任意 `Contains("forge")`，否则 `Forge 整合包` 这样的显示名会误判；
- Quilt 在 Fabric 之前判断；Quilt 包可能同时包含 Fabric 相关库；
- 如果只有 OptiFine，主加载器仍是「原版」，`OptiFineVersion` 单独保存。

### 6.7 加载器版本提取

| 加载器 | 首选 | 次选 | 禁止 |
| --- | --- | --- | --- |
| NeoForge | `--fml.neoForgeVersion` | `net.neoforged:neoforge` 的版本；`net.neoforged:forge` 去掉 MC 前缀 | `--fml.fmlVersion`、`fancymodloader:loader` 版本 |
| Forge | `--fml.forgeVersion` | `net.minecraftforge:forge` / `fmlloader` / `minecraftforge` 去掉 MC 前缀 | `--fml.mcpVersion`、`srgutils` 版本 |
| Fabric | `net.fabricmc:fabric-loader` 版本 | HMCL `patches` 的 `fabric` | 空值显示 `0.0.0` |
| Quilt | `org.quiltmc:quilt-loader` 版本 | HMCL `patches` 的 `quilt` | 空值显示 `0.0.0` |
| LiteLoader | `com.mumfrey:liteloader` 版本 | HMCL `patches` 的 `liteloader` | 空值显示 `0.0.0` |
| OptiFine | `optifine:OptiFine` / `optifine:optifine` 版本 | HMCL `patches` 的 `optifine` | 把 OptiFine 版本当主加载器版本 |

Maven 坐标处理：

```csharp
// net.minecraftforge:forge:1.20.1-47.4.6 -> 47.4.6
// net.minecraftforge:fmlloader:1.20.1-47.4.6 -> 47.4.6
// net.neoforged:forge:1.20.1-47.1.106 -> 47.1.106
private static string? StripMinecraftPrefix(string? version)
{
    if (string.IsNullOrWhiteSpace(version)) return null;
    var separator = version.IndexOf('-');
    return separator >= 0 && separator + 1 < version.Length
        ? version[(separator + 1)..]
        : version;
}
```

- 只处理前三段 Maven 坐标，忽略 classifier；
- 版本号保留原始字符串，不补零、不改写；
- 空版本时 `LoaderVersion = null`，UI 只显示加载器名，不显示 `未知` 或 `0.0.0`；
- Forge 的 `1.21.1-52.0.1` 只显示 `52.0.1`；NeoForge 的 `21.1.247` 原样显示。

### 6.8 `inheritsFrom` 父链解析

即使大多整合包没有 `inheritsFrom`，以下情况仍必须支持：

```json
{
  "id": "1.20.1-forge-47.4.6",
  "inheritsFrom": "1.20.1",
  "libraries": [...]
}
```

规则：

- 从当前版本目录向上读 `Path.Combine(versionsRoot, inheritsFrom, inheritsFrom + ".json")`；
- 最多递归 4 层；用 `HashSet<string>` 检测循环；
- 父 JSON 不存在 / 损坏时，不阻止当前实例扫描；只用当前 JSON 的事实；
- 合并顺序：当前 JSON 优先，父 JSON 只补充缺失字段；
- `libraries` 取并集去重；
- `arguments.game` 取并集，同名参数当前优先；
- `MinecraftVersion` 取父链最终基础版本，而不是中间加载器 profile 名；
- 不访问网络，不读取 jar 内的 `version.json`（P1 再考虑）。

### 6.9 UI 展示修正

#### 实例列表行副标题

当前：

```csharp
$"{instance.FolderName} · {instance.MinecraftVersion ?? instance.VersionFolderName}"
```

如果 `MinecraftVersion` 为空，这里会把版本文件夹名当成版本显示。改为：

```csharp
instance.IsBroken
    ? $"{instance.FolderName} · {instance.Error ?? "无法读取版本"}"
    : $"{instance.FolderName} · {instance.MinecraftVersion ?? "Minecraft 版本未知"}"
```

要求：

- 不再用 `VersionFolderName` 冒充 Minecraft 版本；
- 加载器仍在右侧 `Badge(instance.Loader)`，Tooltip 显示 `LoaderDisplay`；
- 如果用户希望看到文件夹名，可在 Tooltip / 详情路径中显示，不要放进版本字段。

#### 详情页

当前：

```csharp
Text($"Minecraft {instance.MinecraftVersion ?? "未知"} · {instance.LoaderDisplay}", ...)
```

保持这个格式，但 `MinecraftVersion` / `LoaderDisplay` 必须来自 §6.3 / §6.7 的解析结果。

统计卡：

```csharp
infoGrid.Children.Add(StatCard(
    "Minecraft 版本",
    instance.MinecraftVersion ?? "未知",
    "BrushOrange100"));

var loaderCard = StatCard(
    "加载器",
    instance.LoaderDisplay,
    "BrushCream200");
```

要求：

- Forge + `0` 版本时显示 `Forge`，不显示 `Forge 未知`；
- NeoForge 显示 `NeoForge 21.1.247`，不是 `NeoForge 4.0.43`；
- Forge 显示 `Forge 47.4.6`，不是 `Forge 1.20.1-47.4.6`；
- 原版显示 `原版`；
- OptiFine 附加显示 `+ OptiFine`，不把 OptiFine 混进 `LoaderVersion`；
- 损坏实例显示 `Minecraft 未知 · 未知`，不伪造 `原版` 或 `Forge`。

### 6.10 扫描器实现落地

建议把解析从 `InstanceScanner` 拆到 `Services/VersionMetadataParser.cs`，保持扫描器只负责文件遍历和错误处理：

```csharp
public sealed record ParsedVersionMetadata(
    string? MinecraftVersion,
    string Loader,
    string? LoaderVersion,
    string? OptiFineVersion,
    InstanceVersionKind VersionKind);

public static class VersionMetadataParser
{
    public static ParsedVersionMetadata Parse(
        string versionDirectory,
        string versionFolderName,
        CancellationToken cancellationToken = default);
}
```

`InstanceScanner.ReadVersion()` 只负责：

1. 检查 JSON 存在 / 大小；
2. 调用 `VersionMetadataParser.Parse()`；
3. 读取 `.choco/install.json` 元数据；
4. 构造 `MinecraftInstance`；
5. 捕获 `JsonException` / `IOException` / `UnauthorizedAccessException` / `PathTooLongException` → `Broken`。

这样可以把版本解析做成纯 .NET 测试，不需要启动 WPF。

### 6.11 解析验收样例

新增 `tests/ChocoMinecraftLauncher.MetadataChecks`（纯控制台，不启动 WPF）或等价的 xUnit 项目，至少覆盖：

| Fixture | 关键内容 | 期望 |
| --- | --- | --- |
| `forge-client-version.json` | `clientVersion=1.20.1`，无 `inheritsFrom`，`--fml.forgeVersion 47.4.6`，`net.minecraftforge:fmlloader:1.20.1-47.4.6` | `1.20.1` / `Forge` / `47.4.6` |
| `neoforge-client-version.json` | `clientVersion=1.21.1`，`--fml.neoForgeVersion 21.1.247`，`fancymodloader:loader:4.0.43` | `1.21.1` / `NeoForge` / `21.1.247` |
| `neoforge-1.20.1.json` | `net.neoforged:forge:1.20.1-47.1.106`，`--fml.forgeVersion 47.1.106` | `1.20.1` / `NeoForge` / `47.1.106` |
| `forge-old-fmlloader.json` | `net.minecraftforge:fmlloader:1.20.1-47.4.6`，无 `forge` 坐标 | `Forge` / `47.4.6` |
| `fabric-inherits.json` | `inheritsFrom=1.20.1`，`fabric-loader:0.16.10` | `1.20.1` / `Fabric` / `0.16.10` |
| `quilt-inherits.json` | `inheritsFrom=1.20.1`，`quilt-loader:0.27.1` | `1.20.1` / `Quilt` / `0.27.1` |
| `liteloader.json` | `com.mumfrey:liteloader:1.12.2` | `1.12.2` / `LiteLoader` / `1.12.2` |
| `optifine-only.json` | `optifine:OptiFine:1.20.1_HD_U_I6`，无主加载器 | `1.20.1` / `原版` / `null` / `OptiFine != null` |
| `hmcl-forge-patches.json` | `patches: game 1.12.2, forge 14.23.5.2859` | `1.12.2` / `Forge` / `14.23.5.2859` |
| `vanilla-id.json` | `id=1.7.10`，无 `clientVersion` / `inheritsFrom` | `1.7.10` / `原版` |
| `pack-name-forge.json` | `id=1.20.1 forge [GTO]...`，无加载器库 / 参数 | `1.20.1` / `原版`（不能仅凭 id 里的 forge 判 Forge） |
| `broken.json` | 非法 JSON | `IsBroken=true`，不崩溃 |
| `missing-parent.json` | `inheritsFrom` 指向不存在的父版本 | 当前 JSON 能解析多少显示多少，不崩溃 |

### 6.12 验收

- [ ] 截图中的 GTO 实例显示 `Minecraft 1.20.1 · Forge 47.4.6`。
- [ ] ATM10 实例显示 `Minecraft 1.21.1 · NeoForge 21.1.247`。
- [ ] `GregTech Odyssey` 显示 `Minecraft 1.20.1 · Forge 47.4.13`。
- [ ] 所有本机真实整合包不再出现 `Minecraft 未知`。
- [ ] Forge 版本不带 `1.20.1-` 前缀；NeoForge 不显示 FML 的 `4.0.43`。
- [ ] 列表副标题、详情 Hero、统计卡三处版本完全一致。
- [ ] 没有加载器的纯 1.12.2 显示 `原版`，不显示 `Forge`。
- [ ] 损坏 JSON 的实例仍然出现在列表中，标注「无法读取」，不会导致整个文件夹无实例。
- [ ] 解析过程不读取网络、不读取 PCL2 / HMCL 运行时目录、不使用文件夹名猜版本。

---

## 7. 代码落点与实施顺序

### 7.1 新增文件

| 文件 | 作用 |
| --- | --- |
| `Services/LauncherPaths.cs` | 统一解析启动器根目录、`versions`、`CMLConfig`、缓存、日志路径 |
| `Services/LegacyDataMigrator.cs` | 旧 AppData 实例库 / 设置 / profiles 迁移，不删除旧数据 |
| `Services/VersionMetadataParser.cs` | 纯 .NET 版本 JSON 解析：MC 版本、加载器、版本号、Kind |
| `Services/CommunityImageService.cs` | WebP / PNG / JPEG 下载、Skia 解码、缓存、并发限制 |
| `Controls/InstanceIconAssets.cs` | 九枚等轴 PNG 的映射、pack URI 加载和缓存 |
| `Assets/Blocks/Anvil.png` | Forge 图标 |
| `Assets/Blocks/NeoForge.png` | NeoForge 图标 |
| `Assets/Blocks/Fabric.png` | Fabric / Quilt 图标 |
| `Assets/Blocks/GrassPath.png` | OptiFine 图标 |
| `Assets/Blocks/Egg.png` | LiteLoader 图标 |
| `Assets/Blocks/README.md` | 九枚资产来源、尺寸、授权说明 |
| `THIRD_PARTY_NOTICES.md` | SkiaSharp MIT 等第三方许可 |
| `tests/ChocoMinecraftLauncher.MetadataChecks/*` | 版本解析 fixture 和控制台检查 |

### 7.2 修改文件

| 文件 | 改动 |
| --- | --- |
| `ChocoMinecraftLauncher.csproj` | 新增五个 `Resource`；新增 SkiaSharp 两个 `PackageReference` |
| `App.xaml.cs` | 使用 `LauncherPaths`，调用 `EnsureDirectories()` 和 `LegacyDataMigrator.MigrateIfNeeded()`；注入日志路径、缓存路径 |
| `Models/InstanceModels.cs` | `MinecraftInstance` 增加 `OptiFineVersion` / `VersionKind`；新增 `InstanceVersionKind` |
| `Services/InstanceCatalog.cs` | 默认路径改 `LauncherPaths`；默认名称/排序/保护；`InferIcon` 改用 `OptiFineVersion` |
| `Services/InstanceScanner.cs` | 调用 `VersionMetadataParser`，构造新字段；列表不再用文件夹名冒充版本 |
| `Services/JsonInstanceLibraryStore.cs` | 保持路径注入；迁移时复用同一序列化选项和原子写入 |
| `Services/DownloadQueue.cs` | 日志目录改为构造参数 / `LauncherPaths` |
| `Services/DownloadTransport.cs` | 同上 |
| `MainWindow.xaml.cs` | 默认目录 UI、导航前 Ensure、实例图标、详情图标、安装 Hero、社区图片异步加载、列表副标题、所有旧路径清理 |
| `docs/AI_HANDOFF.md` | 将 3.5 标为最新施工目标；更新路径、图标、版本识别说明 |
| `docs/UI_DESIGN_SPEC.md` | 更新 §6.17 / §11 的资产边界和 §3.5 覆盖说明 |
| `docs/INSTANCE_UI_SPEC.md` | 更新路径、图标例外、版本解析说明 |
| `docs/INSTANCE_DETAILS_SPEC.md` | 更新加载器版本解析优先级 |
| `docs/DOWNLOAD_INSTALL_SPEC.md` | 更新 `CMLConfig` 路径、图标例外、缓存路径 |
| `docs/DOWNLOAD_CENTER_32_SPEC.md` / `33` / `34` | 加 3.5 覆盖说明，修正默认路径和九枚图标边界 |
| `README.md` | 添加 3.5 文档链接和便携路径说明 |

### 7.3 实施顺序

1. **路径基础**：`LauncherPaths` + `App` 初始化 + `CMLConfig` 目录 + 旧库迁移。先保证启动器能在 `D:\CML` 启动、默认目录存在、旧实例仍可见。
2. **版本解析**：`VersionMetadataParser` + `MinecraftInstance` 字段 + `InstanceScanner` 接入 + fixtures。先让详情页版本正确，避免 UI 基于错数据做验收。
3. **图标资产**：复制五枚 PNG、csproj `Resource`、`InstanceIconAssets`、实例列表 / 详情页接入、删除 `LoaderMark`。
4. **安装页**：Hero 动态图标、加载器行小图标、OptiFine 刷新。
5. **社区图片**：SkiaSharp、`CommunityImageService`、列表 / 详情异步接入、缓存和失败回退。
6. **UI 收尾**：默认目录名称 / 置顶 / 菜单保护、安装页默认文件夹、列表副标题、所有旧路径清理。
7. **自动检查**：WindowChecks + MetadataChecks + 手动截图验收。
8. **打包**：按交接文档固定命令发布，替换 `D:\CML\ChocoMinecraftLauncher.exe`。

不要先做图标再做路径：如果默认目录仍指向 AppData，图标验收会在错误的实例目录上做，容易把“没有实例”误判成“图标没加载”。

---

## 8. 自动检查与手工验收

### 8.1 WindowChecks 新增检查

在现有 WindowChecks 项目中增加：

1. **默认目录**
   - 启动后 `InstanceCatalog.GetGameFolders()` 第一项名称为「默认目录」；
   - 第一项路径等于 `LauncherPaths.DefaultGameFolderPath`；
   - 第二项为测试添加的来源；
   - 默认目录右键菜单没有「重命名来源」「移出实例库」。

2. **图标资源**
   - 通过 pack URI 加载九枚 PNG，`PixelWidth > 0`、`PixelHeight > 0`；
   - `InstanceIconAssets.AssetForLoader("forge") == "Anvil.png"`；
   - `AssetForLoader("quilt") == "Fabric.png"`；
   - `AssetForVersionKind(InstanceVersionKind.Snapshot) == "CommandBlock.png"`。

3. **安装页 Hero**
   - 构造 `GameVersionInstall` 页，选中 NeoForge，检查 Hero 的 `Image.Source` 对应 `NeoForge.png`；
   - 勾选 / 取消 OptiFine，检查 Hero 在 `GrassPath.png` 与原版分类方块之间切换；
   - 选择 Forge + OptiFine，Hero 仍为 `Anvil.png`。

4. **社区图片**
   - 用 fake HTTP handler 返回 1×1 WebP / PNG，`CommunityImageService.GetAsync` 返回非空 `BitmapSource`；
   - 404 返回 `null`，不抛异常；
   - 第二次同 URL 请求命中缓存，不增加 handler 调用次数。

5. **路径**
   - `LauncherPaths.ConfigDirectory` 位于 `LauncherPaths.LauncherRoot\CMLConfig`；
   - `LauncherPaths.VersionsDirectory` 位于 `LauncherPaths.LauncherRoot\versions`；
   - `LauncherPaths.DefaultGameFolderPath == LauncherPaths.LauncherRoot`。

### 8.2 MetadataChecks

用 §6.11 的 fixtures 逐项断言：

- `MinecraftVersion`
- `Loader`
- `LoaderVersion`
- `OptiFineVersion`
- `VersionKind`
- `IsBroken`

任何一项失败都必须输出 fixture 名、实际值、期望值，便于定位。

### 8.3 手工验收清单

- [ ] 把标准发布 EXE 放到 `D:\CML\`，删除同目录旧配置后启动：
  - `D:\CML\versions` 存在；
  - `D:\CML\CMLConfig\library.json` 存在；
  - 实例页来源第一位「默认目录」；
  - 安装页目标文件夹为「默认目录」`D:\CML`。
- [ ] 旧 AppData 目录存在时首次启动，旧实例仍可见；旧目录未被删除。
- [ ] 用含 GTO / ATM10 的真实实例文件夹添加来源，详情页显示正确 MC / 加载器版本。
- [ ] 实例列表图标：草方块、铁砧、狐狸、Fabric、蛋、草径都能区分。
- [ ] 安装页选择 NeoForge，Hero 变狐狸；选择 Forge，Hero 变铁砧；勾选 OptiFine 不覆盖主加载器图标。
- [ ] 下载中心搜索模组，WebP 项目全部显示图标；断网时显示占位图，不崩溃。
- [ ] 切换页签、返回、重新搜索，图片不串行、不残留、不闪烁。
- [ ] 150% DPI 下所有图标清晰，列表行高不变。

### 8.4 回归范围

- 3.2 的 6 个下载页签仍能打开；
- 3.3 的滚动条比例 / 滚轮 48px 仍正常；
- 3.4 的置顶版本仍保留在正式版分组、整行命中、页签吸顶仍正常；
- 3.1 的当前实例 / 下载任务页返回状态仍正常；
- 实例收藏、排序、重命名、删除、VS Code 打开不受影响；
- 旧 `instances.json` legacy profiles 仍只读迁移。

---

## 9. 禁止事项

1. **禁止**把默认来源继续叫「Choco 游戏目录」或「默认游戏目录」；UI 必须是「默认目录」。
2. **禁止**只在 UI 隐藏默认来源的重命名 / 移出菜单而不做服务层保护。
3. **禁止**把 `DefaultGameFolderPath` 设成 `<CML>\versions`；必须是 `<CML>`，否则扫描器会拼出 `versions\versions`。
4. **禁止**使用 `Assembly.Location` 解析单文件路径；必须用 `Environment.ProcessPath` / `AppContext.BaseDirectory`。
5. **禁止**在 `CMLConfig` 创建失败时静默回退到 `%LOCALAPPDATA%`。
6. **禁止**使用 3.3 的 `LoaderMark()` 矢量字形作为实例图标；必须用 §3.2 的等轴 PNG。
7. **禁止**只改实例列表而漏掉详情页；两处必须共用 `InstanceIconAssets`。
8. **禁止**把 Quilt 显示成独立新画的矢量图标；复用 `Fabric.png`，用徽章区分。
9. **禁止**在安装页只根据版本分类选 Hero 图标；必须读取 `_gameVersionInstallLoader` 和 `_gameVersionInstallOptiFine`。
10. **禁止**在 UI 线程同步 `new BitmapImage(uri)` 加载社区图片；必须异步 + 缓存 + 回退。
11. **禁止**依赖系统 WebP codec 作为唯一方案；必须使用 SkiaSharp 或等价的随包解码器。
12. **禁止**向图片 CDN 发送 CurseForge API Key、Cookie 或 Authorization。
13. **禁止**把 `versionFolderName`、显示名、整合包名当作 Minecraft 版本；必须按 §6.3 的顺序解析。
14. **禁止**把 `net.neoforged.fancymodloader:loader` 的版本当作 NeoForge 版本；必须优先 `--fml.neoForgeVersion`。
15. **禁止**把 `net.minecraftforge:fmlloader` 当成“没有 Forge”；它是 Forge 1.20.1+ 的有效证据。
16. **禁止**在版本 JSON 解析失败时伪造版本号或加载器版本；未知就显示未知。

---

## 10. 资产与许可边界

### 10.1 PCL2 图标

- PCL2 目录没有明确 LICENSE。
- 3.4 已按用户要求复制四枚版本分类图标：
  `Grass.png`、`CommandBlock.png`、`CobbleStone.png`、`GoldBlock.png`。
- 3.5 再按用户要求复制五枚加载器图标：
  `Anvil.png`、`NeoForge.png`、`Fabric.png`、`GrassPath.png`、`Egg.png`。
- 以上九枚是**枚举式例外**，仅用于 CML 的版本分类 / 加载器图标；不得复制 `OptiFabric.png`、`RedstoneBlock.png` 或其他 PCL2 资产。
- 不复制 PCL2 的源代码、XAML、类名、注释、翻译、配置或 API Key。
- 正式发布前由项目所有者确认 PCL2 资产授权范围；`Assets/Blocks/README.md` 保留来源和授权说明。

### 10.2 Mojang / Microsoft

- 不把 Mojang 原始方块 PNG、客户端 jar 内的贴图、官方 Logo、字体、音效打包进仓库或发布物。
- 九枚 PCL2 预渲染 PNG 是用户指定的既有资产，不是从 Mojang 客户端 jar 直接提取的贴图；仍需在发布前确认授权。
- 继续展示：
  > NOT AN OFFICIAL MINECRAFT PRODUCT. NOT APPROVED BY OR ASSOCIATED WITH MOJANG OR MICROSOFT.

### 10.3 SkiaSharp

- SkiaSharp 为 MIT 许可；`SkiaSharp.NativeAssets.Win32` 随包分发。
- 在 `THIRD_PARTY_NOTICES.md` 记录包名、版本、版权声明和 MIT 文本。
- 不在代码中移除版权头；不在发布物中遗漏 native 依赖。

### 10.4 CurseForge / Modrinth

- 不把 CurseForge API Key 写入仓库、日志、UI 或图片请求。
- 继续按 3.0 / 3.2 的缓存、频率限制和来源标注规则执行。
- 社区图片只请求公开 CDN，不请求需要 Key 的 API。

---

## 11. 打包与交付

本轮实现完成后，按 `docs/AI_HANDOFF.md` 顶部的固定要求执行，不得跳过：

```powershell
dotnet publish src/ChocoMinecraftLauncher/ChocoMinecraftLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/publish/win-x64
```

然后：

1. 检查 `ChocoMinecraftLauncher` 进程；如果正在运行，先结束进程。
2. 将 `artifacts\publish\win-x64\ChocoMinecraftLauncher.exe` 复制到 `D:\CML\`，替换同名 EXE。
3. 确认 `D:\CML\ChocoMinecraftLauncher.exe` 存在且可启动。
4. 首次启动确认生成 `D:\CML\versions` 和 `D:\CML\CMLConfig`，且默认来源为「默认目录」。
5. 若因占用先发布到 `artifacts/publish/win-x64-next`，从该目录复制最终 EXE，并在交付说明中写明。

### 11.1 完成定义

以下全部满足才算 3.5 完成：

- [ ] 六组用户反馈全部在真实发布版中复验通过，不是只改文档或只改源码。
- [ ] WindowChecks / MetadataChecks 通过。
- [ ] 真实 GTO / ATM10 实例版本正确。
- [ ] WebP 图片在真实网络下显示。
- [ ] `D:\CML` 下便携目录结构正确，旧数据迁移不丢失。
- [ ] 标准发布 EXE 已生成并复制到 `D:\CML\ChocoMinecraftLauncher.exe`。
