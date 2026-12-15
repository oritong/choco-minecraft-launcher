# Choco Minecraft Launcher · 资源下载与实例安装 3.0 设计规范

> 3.5 补充：默认游戏根目录为启动器 EXE 同级 `<CML>`，实例在 `<CML>/versions`，配置 / 缓存 / 日志位于 `<CML>/CMLConfig`；安装页加载器图标与社区 WebP 图片按 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` 执行。

> 本文件是 Choco Minecraft Launcher 从「实例管理原型」进入「可真正下载、安装和创建实例」阶段的主施工图。
>
> 本轮要解决的问题：
>
> 1. 下载中心提供完整入口：安装游戏（在独立安装页内选择加载器和 OptiFine）、模组、整合包、资源包、光影包、数据包；
> 2. 安装游戏时可以选择 Forge / NeoForge / Fabric / Quilt / LiteLoader / OptiFine，并自动生成 PCL2 风格的默认实例名；
> 3. 模组默认安装到当前实例的 `mods` 文件夹，而不是只保存到下载目录；
> 4. 整合包下载后默认自动创建实例并安装；
> 5. 设置中新增「文件下载源」「版本列表源」「社区资源来源」，三者默认都是「优先使用官方源，在加载缓慢时换用镜像源」；
> 6. 社区资源文件名和下拉选项与 PCL2 对齐；
> 7. 原版游戏与整合包安装采用 HMCL 风格的「组件解析 + 补丁清单 + 安装草稿 + 原子提交」架构，方便兼容不同来源的整合包；
> 8. 从本轮开始铺设下载队列、源回退、缓存、哈希校验、安装事务、实例元数据和失败恢复等基础设施，而不是只做一层按钮。
>
> 与既有文档冲突时，本文件在「下载与安装」范围内优先；本文件未覆盖的实例列表、详情页、设置页通用视觉和删除流程，继续按 `INSTANCE_UI_SPEC.md`、`INSTANCE_UI_POLISH_SPEC.md`、`INSTANCE_DETAILS_SPEC.md`、`INSTANCE_LIST_SORT_SPEC.md` 执行。`UI_DESIGN_SPEC.md` 第 7.6、7.7、7.9 节中关于下载中心、下载队列和下载设置的旧描述，以本文件为准。
>
> **3.1 交互修正：** `docs/DOWNLOAD_UI_REFINEMENT_SPEC.md` 已对「当前实例」「下载页顶部目标选择」「下载队列入口与独立任务页」做出最新规定。本文件 §2.2 的「当前目标」行、§2.4 末条的悬浮任务球 / 抽屉、§7.1 的实例选择顺序、§8.1 的队列入口，均以 3.1 为准；本文件的安装事务、源策略、安全限制和其余流程继续有效。
>
> **3.2 下载中心对齐：** `docs/DOWNLOAD_CENTER_32_SPEC.md` 已对下载中心页签、游戏版本列表、独立游戏安装页、加载器 / OptiFine 入口、模组混合搜索、资源行和整合包文案做出最新规定。本文件 §2.1、§2.4、§4.4、§4.5、§5、§6.3、§6.4、§15.3 中与 3.2 冲突的旧描述以 3.2 为准；3.0 的下载源、安装事务、哈希、缓存、安全与回滚继续有效。本文件保留原文作为历史基线，不要求实现 AI 按旧页签结构施工。
>
> **3.3 验收修正：** `docs/DOWNLOAD_CENTER_33_SPEC.md` 已对 §4.7 的 PCL2 实例命名规则、§10 的加载器安装计划、§4.6 的默认游戏文件夹和 ComboBox 选项展示做出最新规定。`1.21.1-Forge_52.0.1` 等旧命名改为 `1.21.1 Forge`；Forge / NeoForge / LiteLoader / OptiFine 不再是「计划 / 未接入」，必须按 3.3 §4 真实安装。3.0 的安装事务、下载源、哈希、缓存、安全与回滚继续有效。
>
> **3.5 便携路径与图标：** `docs/INSTANCE_DOWNLOAD_35_SPEC.md` 已覆盖本文件所有 CML 配置 / 缓存 / 日志路径：默认游戏目录改为启动器同级 `<CML>`（显示名「默认目录」，实例在 `<CML>\versions`），`library.json`、`settings.json`、`instances.json`、`cache`、`logs` 移到 `<CML>\CMLConfig`；旧 `%LOCALAPPDATA%\ChocoMinecraftLauncher` 只读迁移、不删除。资产例外从四枚版本分类 PNG 扩展为九枚（新增 `Anvil.png`、`NeoForge.png`、`Fabric.png`、`GrassPath.png`、`Egg.png` 用于实例 / 安装页加载器）。本文件安装事务、源策略、安全与哈希规则继续有效。

| 项目 | 内容 |
| --- | --- |
| 文档版本 | 3.0 |
| 日期 | 2026-10-24 |
| 适用代码 | `src\ChocoMinecraftLauncher` |
| 目标框架 | WPF / C# / .NET 9 / Windows x64 |
| 本迭代主题 | 下载中心、源选择、游戏安装、加载器 / OptiFine、社区资源、整合包、下载队列 |
| 视觉基线 | `docs/UI_DESIGN_SPEC.md` + `docs/INSTANCE_UI_SPEC.md` + `docs/INSTANCE_UI_POLISH_SPEC.md` |
| 安装架构参考 | HMCL 的组件 / 补丁 / 草稿 / 提交思路（只参考行为与架构，不复制 GPL 代码） |
| 交互参考 | `<local-ref>\PCL2`（只参考交互、默认值和命名规则，不复制代码、XAML、图标、图片或文案模板） |
| 优先级 | 本阶段 P0；按 §18 分阶段交付 |

---

## 0. 当前实现与本轮边界

### 0.1 当前下载页的真实状态

当前 `MainWindow.xaml.cs` 的 `BuildDownloadsPage()` 只是占位页：

- 标题为「资源下载将在后续版本开放」；
- 没有下载源设置；
- 没有版本清单、加载器列表、社区资源搜索；
- 没有下载队列、缓存、哈希校验或安装逻辑；
- 三个 `InfoCard` 只显示「官方版本清单尚未连接」「加载器接口待接入」「社区资源接口待接入」。

因此本轮不能在占位页上继续堆静态卡片，必须建立独立的下载与安装服务层。

### 0.2 本文件负责什么

- 下载中心的页面结构、页签、筛选、空状态、错误状态和交互；
- 全局下载源策略、镜像回退、缓存、重试和日志；
- Minecraft 原版、加载器、OptiFine、模组、整合包、资源包、光影包、数据包的下载与安装；
- 安装事务、实例目录写入、补丁清单、整合包 overrides、失败清理、更新保护；
- 与现有 `InstanceLibrary` / `InstanceCatalog` / `InstanceScanner` 的衔接；
- 分阶段落地顺序和验收清单。

### 0.3 本文件不负责什么

- 不实现 Microsoft OAuth 登录和令牌存储；
- 不实现 Java 运行时自动下载（但必须检测 Java，并在缺失时给出明确错误）；
- 不实现游戏启动核心；安装完成只保证实例可被扫描、可被后续启动核心识别；
- 除 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 指定的九枚 PCL2 等轴 PNG 外，不复制 PCL2 / HMCL 的代码、XAML、图标、截图、文案模板；
- 不把「下载完成」当作「安装成功」；两者必须有独立状态和校验。

### 0.4 本轮最重要的三条底线

1. **安装必须是事务性的。** 失败不能留下一个「看起来存在、实际打不开」的实例。
2. **下载源不是全局开关。** 文件、版本列表、社区资源三类请求分别受三个设置控制；改变设置不能中断正在写入的安装事务。
3. **不能伪造下载结果。** 网络未连接、API Key 未配置、源不可达时，UI 必须明确说明原因，禁止用假数据填满列表。

---

## 1. 术语与总体架构

### 1.1 术语

| 术语 | 含义 |
| --- | --- |
| 游戏文件夹 / GameFolder | 用户加入 Choco 的 `.minecraft` 根目录，内部有 `versions`、`libraries`、`assets` 等 |
| 基础版本 / Base Version | 从 Mojang 清单安装的原版版本，例如 `1.21.1`；既可作为加载器实例的依赖，也可直接作为原版实例 |
| 实例 / Instance | 用户可见的版本文件夹，例如 `1.21.1-NeoForge_21.1.247`；可以包含加载器、OptiFine 和整合包内容 |
| 组件 / Component | 可安装的游戏组成：原版、Forge、NeoForge、Fabric、Quilt、LiteLoader、OptiFine、整合包资源 |
| 补丁清单 / Patch Manifest | Choco 创建的版本 JSON，通过 `inheritsFrom` 继承基础版本，只记录组件带来的库、主类、参数和元数据 |
| 安装草稿 / Draft | 在正式提交前写入的临时目录；未提交的草稿可整体删除 |
| 提交 / Commit | 将草稿中的版本目录和清单原子地移动到正式位置，并让实例对扫描器可见 |
| 源策略 / Source Policy | 官方源与镜像源的优先顺序和回退规则 |
| 资源目标 / Resource Target | Mod、资源包、光影包、数据包最终写入的目录或存档 |

### 1.2 分层架构

```text
┌──────────────────────────────────────────────────────────────┐
│ WPF 下载中心 / 安装向导 / 独立下载任务页 / 设置页            │
├──────────────────────────────────────────────────────────────┤
│ Application Services                                        │
│  DownloadCoordinator  InstallCoordinator  ResourceTarget      │
│  VersionCatalog       LoaderCatalog       CommunityCatalog    │
│  OptiFineCatalog      ModpackReader       InstancePublisher   │
├──────────────────────────────────────────────────────────────┤
│ Infrastructure                                              │
│  HttpTransport  SourceSelector  CacheStore  HashVerifier      │
│  DownloadQueue  InstallDraft   ArchiveExtractor  Logger       │
├──────────────────────────────────────────────────────────────┤
│ Providers                                                   │
│  MojangProvider  ForgeProvider  NeoForgeProvider             │
│  FabricProvider  QuiltProvider  LiteLoaderProvider           │
│  OptiFineProvider  ModrinthProvider  CurseForgeProvider      │
└──────────────────────────────────────────────────────────────┘
```

### 1.3 关键设计原则

- **Provider 只负责「拿到数据/文件地址」**，不直接决定 UI，也不直接写实例目录。
- **Installer 只负责「把计划变成文件」**，所有下载都通过统一的 `DownloadQueue`。
- **UI 只订阅状态**，不自行拼 URL、不自行解压、不自行判断加载器兼容性。
- **所有远程数据先验证再使用**：JSON 先解析校验，压缩包先检查路径与大小，文件先校验哈希。
- **所有写实例的操作先进入草稿**，提交是最后一步，且提交动作尽量短。
- **实例自身携带安装元数据**（`.choco/install.json`），不把安装来源只存在全局 `library.json` 中，保证移动游戏文件夹后仍能识别。

---

## 2. 下载中心信息架构

### 2.1 一级页签

下载中心使用 6 个页签，顺序固定（3.2 覆盖本节旧版 7 页签结构）：

| 顺序 | 页签 | 说明 |
| --- | --- | --- |
| 1 | 游戏 | 浏览 Minecraft 版本；点击版本进入独立安装页，在页内选择加载器与 OptiFine |
| 2 | 模组 | 搜索、下载 Mod，默认安装到当前实例 `mods` |
| 3 | 整合包 | 搜索、下载整合包，安装时创建新实例 |
| 4 | 资源包 | 搜索、下载资源包，默认安装到当前实例 `resourcepacks` |
| 5 | 光影包 | 搜索、下载光影包，默认安装到当前实例 `shaderpacks` |
| 6 | 数据包 | 搜索、下载数据包，默认安装到当前实例的指定存档 `datapacks` |

> **3.2 覆盖：** 一级「加载器」页签已删除；Forge / NeoForge / Fabric / Quilt / LiteLoader / OptiFine 的版本选择全部进入 `GameVersionInstall` 独立页面。详见 `docs/DOWNLOAD_CENTER_32_SPEC.md` §1、§3。
>
> 说明：`UI_DESIGN_SPEC.md` 旧版写的是「游戏版本 / 加载器 / 模组 / 整合包 / 资源包 / 光影 / 数据包」，该结构已被 3.2 废止。

### 2.2 页内布局

> **3.1 覆盖：** 下载页不再有「当前目标」选择行。当前实例由实例详情页的最后打开记录决定，下载页不提供游戏文件夹 / 实例下拉，也不显示「管理游戏文件夹」。完整规则见 `docs/DOWNLOAD_UI_REFINEMENT_SPEC.md` §1、§2。

```text
┌ 下载中心 ─────────────────────────────────────────────────────────────┐
│ 游戏、模组、整合包，一站装好。                                [全局搜索 480] │
│                                                                        │
│ [游戏] [模组] [整合包] [资源包] [光影包] [数据包]                       │
├────────────────────────────────────────────────────────────────────────┤
│ ┌ 筛选栏 ────────────────────────────────────────────────────────────┐ │
│ │ [搜索资源…] [Minecraft 版本 ▾] [加载器 ▾] [来源 ▾] [排序 ▾]  129 项 │ │
│ └────────────────────────────────────────────────────────────────────┘ │
│                                                                        │
│ ┌ 结果列表 / 版本列表 / 向导 ────────────────────────────────────────┐ │
│ │                                                                    │ │
│ └────────────────────────────────────────────────────────────────────┘ │
└────────────────────────────────────────────────────────────────────────┘
```

### 2.3 页面尺寸与视觉

- 页面内容左右边距 32，顶部 24，底部 48；沿用 `NewPageContent()` 的现有节奏。
- 页签栏高 52；每个页签最小 88 宽，左右内边距 18；选中态使用 `BrushOrange500` 胶囊 + `BrushTextOnDark`，未选中使用 `BrushCocoa700` 文字。
- 筛选栏高 44；搜索框高 40，圆角 12；所有下拉必须使用现有 `ChocoComboBox` 主题，不允许系统原生白底/蓝高亮。
- 结果卡片圆角 14，边框 1px `BrushCream300`，背景 `BrushCream50`，hover 背景 `BrushOrange100`、边框 `BrushOrange400`、阴影 `ShadowSmall`。
- 主按钮使用 `PrimaryButton`；次按钮使用 `SecondaryButton`；危险操作只用于删除实例或清理缓存，不使用橙色主按钮伪装。
- 所有图标使用 Choco 自己的像素标记或矢量路径；禁止直接使用 PCL2 / HMCL 的图标和图片。**唯一例外：** 按 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10，从 PCL2 的 `Images/Blocks/` 原样复制九枚等轴 PNG 到 `src/ChocoMinecraftLauncher/Assets/Blocks/`，作为 WPF `Resource` 打包：3.4 的 `Grass.png`、`CommandBlock.png`、`CobbleStone.png`、`GoldBlock.png`（版本分类），3.5 的 `Anvil.png`、`NeoForge.png`、`Fabric.png`、`GrassPath.png`、`Egg.png`（加载器 / OptiFine / LiteLoader）。不得复制 PCL2 的其他图标，也不得把 Mojang 原版方块贴图打包进发布物。

### 2.4 页签内的二级导航

- 「游戏」页签：版本列表 → 点击版本进入独立 `GameVersionInstall` 页面（组件选择 + 目标文件夹 + 实例名）。
- 「加载器」页签：**3.2 已删除**。加载器与 OptiFine 只在游戏安装页内选择，不再有一级页签或第二个入口。
- 「模组 / 整合包 / 资源包 / 光影包 / 数据包」：统一资源搜索页；结果点击打开详情，详情中下载。3.2 起默认 CurseForge + Modrinth 混合搜索，空查询显示热门推荐。
- 「整合包」额外支持「本地整合包」入口：选择一个 `.zip` / `.mrpack` 文件后直接进入安装确认。
- 「数据包」额外要求选择存档；没有存档时只允许「仅下载」。
- 下载队列不在页签里，也不在下载页底部；入口是标题栏唯一的下载任务按钮，点击进入独立「下载任务」页，见 `docs/DOWNLOAD_UI_REFINEMENT_SPEC.md` §3–§5。

---

## 3. 下载源设置

### 3.1 设置项

在设置页新增「下载」分组卡片，至少包含：

| 设置项 | 控件 | 默认值 | 作用范围 |
| --- | --- | --- | --- |
| 文件下载源 | Choco 下拉，3 项 | 优先使用官方源，在加载缓慢时换用镜像源 | 客户端 JAR、libraries、assets、加载器文件、OptiFine、社区资源文件 |
| 版本列表源 | Choco 下拉，3 项 | 优先使用官方源，在加载缓慢时换用镜像源 | Mojang 版本清单、Forge/NeoForge/Fabric/Quilt/LiteLoader 版本列表、OptiFine 列表 |
| 社区资源来源 | Choco 下拉，3 项 | 优先使用官方源，在加载缓慢时换用镜像源 | Modrinth / CurseForge 的搜索、项目、版本、依赖 API |
| 文件名格式 | Choco 下拉，5 项 | `[机械动力] create-1.21.1-6.0.4` | 社区资源默认文件名 |

> 用户明确要求三个来源都默认「官方优先，加载缓慢时换镜像」。不得把「社区资源」默认设为镜像优先。

### 3.2 下拉选项文案

#### 文件下载源

1. 尽量使用镜像源
2. **优先使用官方源，在加载缓慢时换用镜像源（默认）**
3. 尽量使用官方源

#### 版本列表源

1. 尽量使用镜像源（可能缺少刚刚更新的版本）
2. **优先使用官方源，在加载缓慢时换用镜像源（默认）**
3. 尽量使用官方源

#### 社区资源来源

1. 尽量使用镜像源（可能缺少刚刚更新的版本）
2. **优先使用官方源，在加载缓慢时换用镜像源（默认）**
3. 尽量使用官方源

### 3.3 策略语义

| 策略 | 首选 | 失败 / 缓慢时 | 备注 |
| --- | --- | --- | --- |
| 尽量使用镜像源 | 镜像 | 镜像不可用或校验失败 → 官方 | 适合官方源长期不可达的网络 |
| 优先使用官方源，加载缓慢时换用镜像源 | 官方 | 官方超时/慢速/5xx → 镜像 | 默认；必须在队列中显示已切换 |
| 尽量使用官方源 | 官方 | 不自动切换；重试后失败即报错 | 用户可手动「改用镜像重试」 |

### 3.4 什么算「加载缓慢」

用于源选择器的默认阈值，必须集中配置，不能散落在各 Provider：

- 连接超时：5 秒；
- 等待响应头：2.5 秒无响应视为慢；
- 首字节：8 秒无首字节视为失败；
- 连续 4 秒吞吐低于 64 KiB/s，且已接收至少 256 KiB：判定为慢；
- 读取停顿：15 秒没有任何字节：判定连接失效；
- 单个请求最多重试 3 次，指数退避 400ms / 1.2s / 3s；
- 同一主机在 5 分钟内被判定为慢或失败后，后续请求直接优先使用备用源，但 UI 仍显示「官方源最近较慢」而不是永久改设置。

> 小文件（< 4 MiB）只看超时和 HTTP 状态，不做吞吐判定，避免把正常的小文件误判为慢。

### 3.5 官方源 / 镜像源端点

端点必须集中在 `DownloadEndpoints` 或等价配置类中，不能在各处硬编码字符串。首批至少支持：

| 数据 | 官方源 | 镜像源 |
| --- | --- | --- |
| Mojang 版本清单 | `https://launchermeta.mojang.com/mc/game/version_manifest.json` | `https://bmclapi2.bangbang93.com/mc/game/version_manifest.json` |
| Mojang 资源文件 | `https://resources.download.minecraft.net` | `https://bmclapi2.bangbang93.com/assets` |
| Mojang libraries / piston 文件 | `https://libraries.minecraft.net`、`https://piston-data.mojang.com`、`https://piston-meta.mojang.com` | `https://bmclapi2.bangbang93.com/maven` |
| Forge 版本列表 | `https://files.minecraftforge.net` / `https://maven.minecraftforge.net` | `https://bmclapi2.bangbang93.com/forge`、`https://bmclapi2.bangbang93.com/maven` |
| NeoForge 版本列表 | `https://maven.neoforged.net` | `https://bmclapi2.bangbang93.com/neoforge/meta` |
| Fabric 元数据 | `https://meta.fabricmc.net/v2` | `https://bmclapi2.bangbang93.com/fabric-meta/v2` |
| Quilt 元数据 | `https://meta.quiltmc.org/v3` | 无稳定镜像时只用官方，UI 标记「无镜像」 |
| LiteLoader | `https://dl.liteloader.com` / Maven | `https://bmclapi2.bangbang93.com/maven/com/mumfrey/liteloader` |
| OptiFine 版本列表 | `https://optifine.net` | `https://bmclapi2.bangbang93.com/optifine` |
| Modrinth API | `https://api.modrinth.com/v2` | `https://mod.mcimirror.top/modrinth` |
| CurseForge API | `https://api.curseforge.com/v1` | `https://mod.mcimirror.top/curseforge` |

实现时以适配器返回的候选 URL 为准；上表是默认映射，不允许在下载业务中做无约束的字符串替换。

### 3.6 CurseForge 的现实约束

> **3.2 覆盖：** 未配置官方 Key 时，默认启用 `https://mod.mcimirror.top/curseforge/` 的只读兼容 API，不再把 CurseForge 来源整体禁用；只有官方 Key 与镜像都失败时才降级为 Modrinth。镜像必须标注为「CurseForge 镜像」，不能假装官方 API。详见 `docs/DOWNLOAD_CENTER_32_SPEC.md` §4.8、§6.3。

- CurseForge 官方 API 需要合法 API Key；**不得把第三方启动器的 Key 复制进 Choco，也不得在仓库中硬编码 Key**。
- 未配置 Key 时：
  - 搜索页仍可用 Modrinth；
  - 优先使用 CurseForge 镜像只读代理；来源显示为「CurseForge 镜像」，不能显示成官方 API；
  - 只有官方 Key 与镜像都不可用时，才把 CurseForge 来源显示为禁用状态；
  - 不得偷偷改用网页抓取伪装成 API。
- Key 若由开发者或用户配置，存入 Windows DPAPI 保护的 `secrets.json` 或 Windows Credential Manager，不能写入 `library.json`、日志或 UI 明文。
- 第三方整合包 manifest 中的 CurseForge 文件若没有 `downloadUrl`，必须明确提示「作者未允许第三方下载」，不能自动跳过且假装安装成功。

### 3.7 设置的持久化

- 使用独立文件：`<CML>\CMLConfig\settings.json`（3.5 起；旧 `%LOCALAPPDATA%\ChocoMinecraftLauncher\settings.json` 只读迁移）。
- 结构包含 `schemaVersion: 1` 和 `download` 节点；不要为了下载偏好升级 `library.json` 的实例 schema。
- 写入采用与 `JsonInstanceLibraryStore` 相同的原子写入 + 备份策略。
- 修改源设置立即保存，但**只影响之后发起的请求**；正在下载的文件不因设置变化而中途换源。
- 设置页提供「恢复默认」文字按钮，恢复后三项均为「优先使用官方源，在加载缓慢时换用镜像源」。

### 3.8 设置页线框

```text
下载与来源
┌──────────────────────────────────────────────────────────────┐
│ 文件下载源    [优先使用官方源，在加载缓慢时换用镜像源 ▾]      │
│               客户端、库、资源文件与加载器文件               │
│                                                              │
│ 版本列表源    [优先使用官方源，在加载缓慢时换用镜像源 ▾]      │
│               Minecraft 与加载器版本清单                     │
│                                                              │
│ 社区资源来源  [优先使用官方源，在加载缓慢时换用镜像源 ▾]      │
│               Modrinth / CurseForge 搜索与项目信息            │
│                                                              │
│ 文件名格式    [[机械动力] create-1.21.1-6.0.4          ▾]    │
│               仅影响社区资源的默认保存名                     │
│                                                              │
│ [恢复默认]                                                    │
└──────────────────────────────────────────────────────────────┘
```

---

## 4. 版本清单与「游戏」页签

### 4.1 数据来源

- 打开「游戏」页签时才请求 Mojang 版本清单；不得在启动器启动时无条件请求。
- 请求成功后缓存到 `<CML>\CMLConfig\cache\metadata\mojang\version_manifest.json`。
- 缓存 TTL：10 分钟；带 ETag / If-Modified-Since，304 时复用缓存。
- 网络失败时：
  - 有缓存：展示缓存并显示「离线缓存 · 更新于 …」；
  - 无缓存：显示错误状态 +「重试」+「打开下载设置」。

### 4.2 版本分类

必须复现 PCL2 的四类版本，而不是只显示 release：

| 分类 | 规则 | 展示 |
| --- | --- | --- |
| 正式版 | `type = release`；以及被 Mojang 误标为 snapshot、但版本号形如 `1.x` 且不含 `combat / rc / experimental / pre` 的版本 | 默认展开 |
| 预览版 | `type = snapshot`，且不是愚人节版 | 默认展开 |
| 远古版 | 其他旧版本 / `old_alpha` / `old_beta` 等 | 默认折叠 |
| 愚人节版 | 已知愚人节版本，或发布时间为 4 月 1 日的版本 | 默认折叠，带「愚人节」徽章 |

已知愚人节版本至少包括：`20w14infinite` / `20w14∞`、`3d shareware v1.34`、`1.rv-pre1`、`15w14a`、`2.0`、`22w13oneblockatatime`、`23w13a_or_b`、`24w14potato`、`25w14craftmine`、`26w14a`。后续版本用「4 月 1 日」规则兜底。

### 4.3 排序与「最新版本」卡片

> **3.2 覆盖：** 顶部固定「最新版本」卡片由「置顶版本」区取代，置顶顺序为 26.3、26.1、1.21.1、1.20.1、1.19.2、1.18.2、1.16.5、1.12.2、1.7.10；普通版本按正式 / 预览 / 远古 / 愚人节分组。详见 `docs/DOWNLOAD_CENTER_32_SPEC.md` §2.2–§2.3。

- 每个分类内部按 `releaseTime` 降序。
- 页面顶部固定「最新版本」卡片：
  - 最新正式版永远显示；
  - 如果最新预览版的发布时间晚于最新正式版，再追加最新预览版。
- 每个版本行显示：版本号（mono 14/600）、类型徽章、发布日期、是否已安装、右侧「安装」。
- 已安装判断以目标游戏文件夹中的 `versions/<id>` 为准；已安装显示「已安装」+「创建实例」文字按钮，不隐藏。
- 搜索框按版本号本地过滤，支持 `1.21`、`1.21.1`、`26.1` 等前缀；不请求网络。

### 4.4 版本行尺寸

> **3.2 覆盖：** 行高改为 44px，单行显示，图标 24，行内边距左右 12；右侧只保留 28px 的「安装 ›」文字按钮。旧版 56px 两行尺寸已废止。详见 `docs/DOWNLOAD_CENTER_32_SPEC.md` §2.1。

- 行高 44；左图标 24；版本号、类型、日期、安装状态同一行；
- 右侧按钮高 28，宽度按文案自适应；
- 行 hover 背景 `BrushOrange100`，不改变行高，不产生布局跳动。

### 4.5 选中版本后的安装向导

安装向导第 2 步必须包含以下区块，顺序固定：

```text
┌ 安装 1.21.1 ────────────────────────────────────────────────┐
│ 目标游戏文件夹  [Choco 游戏文件夹 ▾]  [添加文件夹]            │
│ 实例名称        [1.21.1-NeoForge_21.1.247          ] [恢复] │
│                                                              │
│ 模组加载器                                                   │
│ ┌ 不安装 ┐ ┌ Forge ┐ ┌ NeoForge ┐ ┌ Fabric ┐ ┌ Quilt ┐ ...  │
│ 版本 [21.1.247 ▾]  推荐  发布日期 …                          │
│                                                              │
│ OptiFine                                                     │
│ [不安装 / 添加 OptiFine ▾]   兼容性提示                      │
│                                                              │
│ 附加组件                                                     │
│ [ ] Fabric API（Fabric 推荐）  [ ] OptiFabric（仅兼容版本）  │
│                                                              │
│ ┌ 安装摘要 ────────────────────────────────────────────────┐ │
│ │ 基础版本 1.21.1 · NeoForge 21.1.247 · 隔离 On            │ │
│ │ 预计下载 186 MB · 预计占用 512 MB · 需要 Java 21         │ │
│ └──────────────────────────────────────────────────────────┘ │
│                                          [取消] [开始安装]   │
└──────────────────────────────────────────────────────────────┘
```

### 4.6 目标游戏文件夹

> **3.1 覆盖默认值：** 下载页不再有常驻文件夹下拉。游戏 / 加载器 / 整合包安装改为在安装确认弹窗中选择文件夹；默认优先当前实例所在文件夹，其次第一个可用文件夹。见 `docs/DOWNLOAD_UI_REFINEMENT_SPEC.md` §2.3。
>
> **3.5 覆盖：** 游戏安装页的目标游戏文件夹固定默认「默认目录」＝启动器同级 `<CML>`，实例创建在 `<CML>\versions`；不再按上次使用或当前实例选择。用户仍可手动切换到其他来源。安装页默认选择必须用 `InstanceCatalog.IsDefaultGameFolderPath()` 按规范化路径判断。

- 下拉只列出 `InstanceLibrary.Folders` 中当前可用的游戏文件夹。
- 默认选择上次安装使用的文件夹；没有记录时选择第一个可用文件夹。
- 文件夹不可用时置灰并显示「文件夹不存在」，不能静默跳过。
- 「添加文件夹」复用实例页的多文件夹选择逻辑；新增后立即出现在下拉中。
- 若目标文件夹不存在 `versions`，安装时创建；但必须先把该文件夹注册到 `library.json`。
- 安装前检查写权限：在 `<gameRoot>/.choco` 创建并删除探测文件；失败则阻止安装并提示权限问题。

### 4.7 实例名称规则（PCL2 对齐）

> **3.3 覆盖：** 本节命名规则已废止。3.3 起默认名称为 `${MC版本} ${加载器}`，例如 `1.20.1 Forge`、`1.12.2 LiteLoader`，不包含加载器版本号；OptiFine 叠加在主加载器上时不追加名称。详见 `docs/DOWNLOAD_CENTER_33_SPEC.md` §3.2。

默认名称必须严格按以下顺序拼接，不能自行「美化」空格和下划线：

```text
Name = VanillaName
if Fabric:    Name += "-Fabric " + FabricVersion.split("+")[0]
if Forge:     Name += "-Forge_" + ForgeVersionName
if NeoForge: Name += "-NeoForge_" + NeoForgeVersionName.split("+")[0]
if LiteLoader:Name += "-LiteLoader"
if OptiFine:  Name += "-OptiFine_" + OptiFineDisplayName
                                  .Replace(VanillaName + " ", "")
                                  .Replace(" ", "_")
```

示例：

| 选择 | 默认实例名 |
| --- | --- |
| 仅原版 1.21.1 | `1.21.1` |
| Fabric 0.16.10 | `1.21.1-Fabric 0.16.10` |
| Forge 52.0.1 | `1.21.1-Forge_52.0.1` |
| NeoForge 21.1.247 | `1.21.1-NeoForge_21.1.247` |
| LiteLoader 1.12.2 | `1.12.2-LiteLoader` |
| OptiFine HD U J1 | `1.21.1-OptiFine_HD_U_J1` |
| Forge 52.0.1 + OptiFine HD U J1 | `1.21.1-Forge_52.0.1-OptiFine_HD_U_J1` |

**重要：** Fabric 名称里是 `-Fabric `（一个空格），Forge / NeoForge / OptiFine 名称里是下划线。不要统一替换，否则用户从 PCL2 迁移实例时会得到不同文件夹名。

### 4.8 实例名称校验

- 最大长度 70 个字符（与 PCL2 的输入限制一致）。
- 禁止 Windows 非法字符：`\ / : * ? " < > |`；禁止控制字符。
- 禁止结尾是空格或点；禁止保留名称 `CON`、`PRN`、`AUX`、`NUL`、`COM1`…`COM9`、`LPT1`…`LPT9`。
- 在目标 `versions` 目录中做大小写不敏感重名检查。
- 名称被用户手动修改后，不再自动跟随组件变化；提供「恢复默认名称」按钮。
- 组件变化时，如果用户没改过名称，则自动重算并更新；如果用户改过，只在摘要中提示「名称已自定义」。

### 4.9 开始安装前的检查清单

1. 游戏文件夹存在且可写；
2. 实例名合法且不重复；
3. 版本清单中的客户端 JAR、libraries、assets 都能解析到下载 URL 或缓存；
4. 加载器版本与 Minecraft 版本兼容；
5. OptiFine 与加载器组合兼容；
6. 需要 Java 的安装步骤有可用 Java；
7. 磁盘剩余空间 ≥ 预计下载大小 × 1.15 + 预计解压大小；
8. 没有同名实例正在安装（同一目标的安装锁）。

任何一项失败都不能点击「开始安装」；错误必须定位到具体字段，而不是只弹一个「安装失败」。

---

## 5. 加载器与 OptiFine（3.2 起并入游戏安装页）

> **3.2 覆盖：** 本节描述的独立「加载器」页签已删除。加载器选择、最新版 / 稳定版置顶、OptiFine 可选补丁全部迁移到 `GameVersionInstall` 页面；本节 §5.1–§5.5 仅保留加载器版本规则、兼容性矩阵和安装语义作为底层参考，页面结构与入口以 `docs/DOWNLOAD_CENTER_32_SPEC.md` §1、§3 为准。

### 5.1 结构

「加载器」页签顶部为两段切换：

```text
[ 加载器 ] [ OptiFine ]
```

#### 加载器段

- 目标 Minecraft 版本下拉（默认最新正式版；若从「游戏」向导跳入则带入已选版本）。
- 五个加载器卡：Forge、NeoForge、Fabric、Quilt、LiteLoader。
- 每个卡片显示：名称、简介、该 MC 版本下的最新稳定版本、状态徽章（可用 / 不兼容 / 无镜像）。
- 点击「选择版本」展开版本下拉；选中后显示两个操作：
  - 主操作：`下载并创建实例`
  - 次操作：`仅下载安装器`
- Fabric / Quilt 没有传统安装器，`仅下载安装器` 禁用并解释「通过元数据安装，无需安装器」。
- Forge / NeoForge / LiteLoader 可保存 `.jar` 或 `.zip` 安装器；保存路径由系统文件对话框选择，默认文件名使用源站原始文件名。
- `安装到现有实例` 作为次操作放在高级区，只对非整合包实例开放；必须走同一套草稿和回滚。

#### OptiFine 段

- 目标 MC 版本下拉。
- 版本列表：稳定版优先，preview 标注「预览」；默认选择最新稳定版。
- 显示 PCL2 风格名称：`1.21.1 HD U J1`；安装卡片中去掉 MC 版本前缀后用于实例名。
- 操作：
  - `下载并创建实例`
  - `仅保存安装器`
  - `安装到现有实例`（仅兼容实例）
- 兼容性提示：
  - 与 NeoForge：不兼容；
  - Forge 1.13–1.14.3：不兼容；
  - Fabric：需要 OptiFabric，且只在支持 OptiFabric 的版本区间提供；
  - OptiFine 与部分 Mod 兼容性不佳：黄色提示，不阻止但要求用户确认。
- OptiFine 安装器只从官方源或镜像源下载，不能打包进 Choco 安装包，也不能在缓存之外再分发。

### 5.2 加载器版本列表规则

| 加载器 | 版本来源 | 排序 | 默认选择 | 特别注意 |
| --- | --- | --- | --- | --- |
| Forge | 官方 promotions / Maven，镜像 BMCLAPI | 推荐版置顶，其余按版本降序 | 推荐版 | 记录 `recommended` 标记；旧版可能只有 installer/universal |
| NeoForge | 官方 Maven 元数据，镜像 BMCLAPI | 稳定版降序，beta/alpha 标徽章 | 最新稳定版 | 1.20.1 为 legacy 分支，路径与包名不同 |
| Fabric | Fabric Meta `/v2/versions/loader/{game}` | loader 版本降序，稳定版优先 | 最新稳定版 | 加载器版本与 installer 版本区分 |
| Quilt | Quilt Meta | 版本降序 | 最新稳定版 | 无稳定镜像时明确标注 |
| LiteLoader | LiteLoader versions JSON / Maven | 版本降序 | 该 MC 版本最新 | 只支持 1.5.2–1.12.2；新版本隐藏 |
| OptiFine | OptiFine 官方列表 / BMCLAPI `versionList` | 稳定版优先，preview 后置，再按版本降序 | 最新稳定版 | 显示名去掉 `HD_U` 前缀 |

### 5.3 加载器兼容性矩阵（最低要求）

```text
Forge      : 允许与原版组合；可与兼容的 OptiFine 组合
NeoForge   : 允许与原版组合；禁止与 OptiFine 组合
Fabric     : 允许与原版组合；OptiFine 需 OptiFabric，且仅在支持区间
Quilt      : 允许与原版组合；OptiFine 组合默认不提供
LiteLoader : 仅旧版 MC；不与其他现代加载器组合
```

- 同一实例最多选择一个主加载器；禁止 Forge + NeoForge、Forge + Fabric 等叠加。
- 加载器版本必须由 Provider 的兼容列表确认，不能只按「版本号看起来差不多」推断。
- 如果用户从外部导入的实例已经有多个加载器补丁，扫描器只做识别，不在本轮尝试修复；详情页显示「组合加载器（只读识别）」。

### 5.4 单独下载 vs 安装

> **3.2 覆盖：** 一级「加载器」页签删除后，`仅下载安装器` 与 `安装到现有实例` 不再有独立入口。若产品仍保留这两种能力，只能作为 `GameVersionInstall` 页的高级折叠项，且不得新增页签、按钮组或第二个加载器入口；默认流程是「下载并创建实例」。

必须区分三种语义，UI 文案不能混用：

| 操作 | 结果 | 是否写实例 |
| --- | --- | --- |
| 仅下载安装器 | 保存 `.jar` / `.zip` 到用户选择的位置 | 否 |
| 下载并创建实例 | 下载基础版本 + 加载器，创建新实例 | 是 |
| 安装到现有实例 | 在现有实例上增加/替换加载器补丁 | 是，必须可回滚 |

「仅下载安装器」完成后只显示 Toast「已保存到 …」和「打开所在文件夹」，不能显示「安装成功」。

### 5.5 安装到现有实例的限制

- 整合包实例：本轮禁止直接改加载器，提示「请使用整合包更新或新建实例」。
- 已有其他主加载器：禁止替换，除非用户明确选择「新建实例」。
- 已有同加载器：允许升级 / 降级版本，但必须先备份旧补丁清单。
- 实例正在运行：禁止写入，提示先关闭游戏。
- 目标实例目录不可写：禁止。
- 任何失败都恢复旧清单；不能留下半套 libraries 或半套参数。

---

## 6. 社区资源通用模型

### 6.1 支持的类型

| 类型 | 来源 | 默认目标 |
| --- | --- | --- |
| Mod | Modrinth、CurseForge | 当前实例 `mods` |
| 整合包 | Modrinth、CurseForge、本地文件 | 新建实例 |
| 资源包 | Modrinth、CurseForge | 当前实例 `resourcepacks` |
| 光影包 | Modrinth、CurseForge | 当前实例 `shaderpacks` |
| 数据包 | Modrinth、CurseForge | 当前存档 `saves/<world>/datapacks` |

### 6.2 统一资源模型

```csharp
public enum CommunityResourceType
{
    Mod,
    Modpack,
    ResourcePack,
    ShaderPack,
    DataPack
}

public sealed record CommunityProject(
    string ProviderId,             // "modrinth" / "curseforge"
    string ProjectId,
    CommunityResourceType Type,
    string Slug,
    string Title,
    string? TranslatedTitle,
    string Author,
    string? Description,
    string? IconUrl,
    long DownloadCount,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> GameVersions,
    IReadOnlyList<ModLoaderKind> Loaders);

public sealed record CommunityFile(
    string ProviderId,
    string ProjectId,
    string FileId,
    string DisplayName,
    string FileName,
    string DownloadUrl,
    string? MirrorUrl,
    long Size,
    IReadOnlyList<HashValue> Hashes,
    IReadOnlyList<string> GameVersions,
    IReadOnlyList<ModLoaderKind> Loaders,
    string ReleaseType,
    DateTimeOffset PublishedAt,
    bool IsPrimary);
```

### 6.3 搜索与筛选

- 搜索使用 350ms 防抖；用户停止输入后才请求。空查询时直接加载热门推荐，不要求先输入关键词。
- Modrinth / CurseForge 来源默认全选；CurseForge 官方 Key 不可用时自动使用 CurseForge 镜像，只有官方与镜像都失败时才降级为 Modrinth 并显示说明。
- 通用筛选：
  - Minecraft 版本（模组页默认当前实例版本；整合包 / 资源包 / 光影 / 数据包默认全部版本）；
  - 加载器（Mod 页签显示；资源包/光影/数据包隐藏或只显示兼容项）；
  - 来源（全部 / CurseForge / Modrinth）；
  - 类型 / 标签（按 PCL2 的 CF categoryId 与 MR tag 映射）；
  - 排序：相关性 / 下载量 / 最近更新 / 名称；
  - 结果数显示在右侧，12px 次要色。
- 「只看兼容」默认开启。关闭后不兼容文件显示橙色「可能不兼容」徽章，但下载前仍需二次确认。
- 搜索请求失败时保留上一次成功结果，并在顶部显示错误条；不要清空列表。

### 6.4 资源详情

> **3.2 覆盖：** 资源详情固定为独立 `CommunityProjectDetails` 页面，不再使用 520 宽抽屉；顶部信息层级和 64px 资源行按 `docs/DOWNLOAD_CENTER_32_SPEC.md` §4.9–§4.10 执行。本节其余版本列表、依赖和下载按钮语义继续有效。

- 右侧抽屉 520 宽，或独立详情页；沿用现有 Choco 抽屉/卡片视觉。
- 内容：图标、标题、作者、来源徽章、下载量、关注数、简介、画廊（可选）、版本列表、依赖列表。
- 版本列表每行：
  - 文件名（mono 12）；
  - 版本号 / 文件 ID；
  - 适用 MC 版本；
  - 加载器；
  - 发布日期；
  - 文件大小；
  - 稳定/测试徽章；
  - 右侧「安装」。
- 默认选中「最新兼容稳定版」；没有兼容版本时禁用安装并显示原因。
- 说明文字与描述使用纯文本/Markdown 的安全子集渲染；不允许执行 HTML、脚本或外部命令。

### 6.5 下载按钮语义

资源详情底部提供：

- 主按钮：`下载并安装`（Mod / 资源包 / 光影包 / 数据包）；
- 主按钮：`下载并安装整合包`（整合包）；
- 下拉次操作：`仅下载文件`；
- 目标实例选择器：默认当前实例；不符合兼容性时置灰并显示原因；
- 安装前确认弹窗包含：目标实例、目标路径、文件名、版本、依赖、磁盘占用、是否覆盖。

### 6.6 依赖处理

- Modrinth：读取 `dependencies` 中 `dependency_type = required` 的项目；展示「必需依赖」列表。
- CurseForge：读取 `dependencies` 中 `relationType = 3`（RequiredDependency）；无法解析的项目显示项目 ID 与「需要手动安装」。
- 默认勾选必需依赖；可选依赖不自动勾选。
- 依赖解析最多递归 3 层，防止循环；重复依赖按项目 ID 去重。
- 安装完成后在实例 `.choco/resource-installs.json` 记录已安装文件与来源，便于后续更新/卸载；本轮不实现完整 Mod 管理器，但必须先写入记录。

### 6.7 文件名格式（PCL2 对齐）

PCL2 的五种社区资源文件名格式必须原样支持：

| 序号 | 格式 | 示例 |
| --- | --- | --- |
| 0 | `【中文名】原文件名` | `【机械动力】create-1.21.1-6.0.4.jar` |
| 1 | `[中文名] 原文件名`（默认） | `[机械动力] create-1.21.1-6.0.4.jar` |
| 2 | `中文名-原文件名` | `机械动力-create-1.21.1-6.0.4.jar` |
| 3 | `原文件名-中文名` | `create-1.21.1-6.0.4-机械动力.jar` |
| 4 | `原文件名` | `create-1.21.1-6.0.4.jar` |

规则：

- 默认使用序号 1；设置页下拉必须显示完整示例，而不是只写「格式 1/2/3」。
- 若没有中文译名，或译名与原名相同，直接使用原文件名，不生成空的 `【】` / `[]`。
- 只替换文件名，不改变 URL 中的原始文件名。
- Windows 非法字符替换为 `_`；去掉控制字符和首尾空格/点。
- Mod 文件名中的 `~` 替换为 `-`，避免部分 Mixin 环境加载失败；其他资源类型不做此替换。
- 保留原扩展名（`.jar`、`.zip`、`.litemod`、`.mrpack` 等）。
- 文件名总长度限制 180 字符；超长时截断原名部分，保留扩展名。
- 同名文件：
  - 哈希相同：复用，不重复下载；
  - 哈希不同：追加 ` (2)`、` (3)`，不覆盖已有文件。

### 6.8 来源与翻译

- 社区资源的「中文名」优先使用项目译名；没有官方译名时使用项目标题。
- 不调用在线翻译服务；不做自动机翻。
- 资源详情必须显示原始文件名，避免用户只看到译名而不知道实际文件。

---

## 7. 各类资源的安装目标

### 7.1 当前实例上下文

> **3.1 覆盖：** 当前实例改为「用户最后一次主动打开详情页的实例」，并持久化到 `library.json` 的 `CurrentInstanceKey`。下载页不再手动选择实例，也不存在「手动选择后本会话记住」的顶部下拉。只有在没有有效记录时才按最近启动 / 收藏 / 名称回退。完整规则见 `docs/DOWNLOAD_UI_REFINEMENT_SPEC.md` §1。

下载页需要一个明确的「当前目标实例」：

- 用户从实例详情页进入下载时，该实例成为当前目标；
- 用户在下载页手动选择实例后，本次会话记住该选择；
- 没有当前目标时，默认选择：
  1. 最近启动的实例（`LastLaunchedAt` 最大）；
  2. 否则第一个收藏实例；
  3. 否则按名称自然升序的第一个实例。
- 没有可用实例时，Mod / 资源包 / 光影包 / 数据包页签显示「先添加或安装一个实例」空状态；整合包页签仍可用（会创建新实例）。

### 7.2 路径解析

必须复用 2.2 的实例路径隔离规则：

| 资源 | 隔离 `On` | 隔离 `Off` | `Inherit` |
| --- | --- | --- | --- |
| Mod | `<InstanceRoot>/mods` | `<GameRoot>/mods` | 按全局默认（默认 On） |
| 资源包 | `<InstanceRoot>/resourcepacks` | `<GameRoot>/resourcepacks` | 按全局默认 |
| 光影包 | `<InstanceRoot>/shaderpacks` | `<GameRoot>/shaderpacks` | 按全局默认 |
| 数据包 | `<存档根>/datapacks` | `<存档根>/datapacks` | 存档仍按实例隔离规则定位 |
| 整合包 | 新实例根目录 | 新实例根目录 | 新实例默认强制 `On` |

> 数据包的 `<存档根>` 必须是用户选中的具体世界：`saves/<world>/datapacks`。不能把数据包直接丢到实例根目录后声称「已安装」。

### 7.3 Mod

- 默认目标：当前实例 `mods`。
- 兼容性：必须匹配实例的 Minecraft 版本和加载器；Forge Mod 不能装进 Fabric 实例。
- 安装前若检测到同名文件：
  - 同哈希：提示「已存在，无需重复安装」；
  - 不同哈希：询问「替换 / 保留两者 / 取消」。
- 下载完成后写入 `mods`，并记录来源与哈希。
- 安装后提示「下次启动生效」；若实例正在运行，只提示，不尝试热加载。

### 7.4 资源包

- 默认目标：当前实例 `resourcepacks`。
- 读取 `pack.mcmeta` 的 `pack_format` 做兼容提示；不阻止用户安装「可能不兼容」的资源包，但需显示黄色提示。
- 不自动启用资源包；只复制文件。后续可在实例设置中提供「启用」按钮。

### 7.5 光影包

- 默认目标：当前实例 `shaderpacks`。
- 默认按光影包处理 `.zip`；不尝试解析内部结构作为硬性门槛。
- 提示「需要 Iris 或 OptiFine 才能生效」，但不自动安装光影加载器。
- 与 OptiFine 的兼容性只做提示，不做强制阻止。

### 7.6 数据包

- 必须先选择存档：
  - 列出当前实例 `saves` 下包含 `level.dat` 的目录；
  - 默认选择最近修改的存档；
  - 没有存档时禁用「安装」，只提供「仅下载」。
- 目标路径：`<saves>/<world>/datapacks/<filename>.zip`。
- 不自动执行 `/datapack enable`；在 UI 中提示「进入游戏后使用 `/datapack list` 启用」。
- 数据包文件必须是 `.zip`；其他扩展名只允许「仅下载」。

### 7.7 整合包

- 默认行为：下载完成后自动安装到新实例。
- 默认目标游戏文件夹：当前选择的游戏文件夹；没有时使用最近使用的安装文件夹。
- 实例名默认使用整合包名称 + 版本；允许用户修改。
- 整合包安装完成后必须在实例详情中显示「整合包」来源徽章和版本。
- 若整合包声明的加载器版本与用户选择的不同，以整合包 manifest 为准；用户只能选择「安装 / 取消」，不能悄悄替换加载器版本。

---

## 8. 下载队列与任务状态

### 8.1 全局队列

> **3.1 覆盖：** 不再使用右下角悬浮任务球和右侧抽屉。标题栏唯一的下载任务按钮承担入口、进行中动画、角标和状态提示；点击进入独立「下载任务」页，返回时恢复来源页、下载页签和滚动位置。完整页面与导航规则见 `docs/DOWNLOAD_UI_REFINEMENT_SPEC.md` §3–§5。

- 下载队列是应用级服务，不绑定下载页。
- 用户切换页面、进入实例详情、打开设置时，任务继续执行。
- 标题栏下载任务按钮（详见 3.1 §3）：
  - 有进行中任务：显示任务数角标，图标播放轻量上下位移动画；
  - 暂停、失败或空闲：停止动画；失败时显示危险色 `!` 角标；
  - 点击进入独立「下载任务」页，页内包含总览、筛选、任务操作、日志与空状态。
- 独立页返回时恢复进入前的页面、下载页签和滚动位置；再次点击按钮或按 Esc 均不会打开旧抽屉。

### 8.2 任务状态机

```text
Queued
  ↓
Resolving       解析元数据 / 依赖 / 目标路径
  ↓
Downloading     下载一个或多个文件
  ↓
Verifying       哈希 / 大小 / 压缩包结构校验
  ↓
Extracting      解压 overrides / natives
  ↓
Installing      写入草稿 / 运行安装处理器 / 生成补丁清单
  ↓
Committing      原子移动到正式目录
  ↓
Completed

任意阶段 → Failed
Queued / Downloading → Paused → Downloading
任意阶段（提交前）→ Canceled
```

- `Verifying`、`Extracting`、`Installing`、`Committing` 阶段不允许「暂停」，只能取消；取消后进入回滚流程。
- `Committing` 是短临界区：只做重命名/移动和少量元数据写入，不做网络请求。
- 失败状态必须携带：
  - 用户可读原因；
  - 技术错误码（可展开复制）；
  - 是否可重试；
  - 已保留的缓存/已清理的草稿；
  - 日志路径。

### 8.3 任务行信息

- 图标：资源类型图标（游戏 / 加载器 / Mod / 整合包 / 资源包 / 光影 / 数据包）。
- 标题：默认文件名或实例名。
- 来源徽章：`官方` / `镜像` / `缓存`；发生回退时在子信息中显示「官方源较慢，已切换」。
- 子信息：阶段、已下载 / 总大小、速度、剩余时间。
- 进度条 4px；整体任务进度和当前文件进度分开显示。
- 操作：
  - 进行中：暂停 / 取消；
  - 暂停：继续 / 取消；
  - 失败：重试 / 查看日志 / 删除任务；
  - 完成：打开文件夹 / 查看实例。

### 8.4 并发与限速

- 默认同时下载 4 个文件；单个大文件可分 4 段 Range 下载。
- 默认不限速；设置页后续可加限速（本轮可选）。
- 所有 UI 进度更新通过 100ms 节流，避免每收到一个数据块就刷新 WPF。
- 网络请求使用单个长生命周期 `HttpClient`，不每次 new。
- 应用退出时：
  - 只有下载任务：提示「退出将中断 N 个任务」，允许取消并退出；
  - 正在 `Committing`：提示「正在写入实例，请稍候」，完成或回滚后再退出。

### 8.5 断点续传

- 单文件下载先写 `<target>.part`，支持 `Range` 时从已有长度继续。
- 服务器不支持 Range 时，删除 `.part` 重下。
- 校验通过后原子重命名为最终文件；校验失败删除 `.part`，重试一次另一个源。
- 队列本身本轮不要求跨重启恢复；但 `.part` 文件必须能被下一次同 URL 任务复用。
- 安装草稿不跨重启恢复：启动时发现孤立的 `.choco/tmp/<id>` 且超过 24 小时，提示用户清理；不能自动删除可能正在被另一个进程使用的目录。

---

## 9. 原版游戏安装流程（HMCL 风格）

### 9.1 目标

安装一个 Choco 管理的原版实例时，不能把 Mojang 版本 JSON 直接复制成实例 JSON 后再随手改字段；必须采用：

1. 下载并校验基础版本；
2. 原版-only 实例可直接使用该基础版本目录，带加载器时生成独立补丁清单；
3. 在草稿中完成所有文件写入；
4. 成功后原子提交；
5. 失败或取消时整体回滚。

### 9.2 安装计划

`GameInstallPlanner` 输入：

```csharp
public sealed record GameInstallRequest(
    Guid GameFolderId,
    string InstanceName,
    string MinecraftVersion,
    ModLoaderSelection Loader,
    OptiFineSelection? OptiFine,
    bool InstallFabricApi,
    bool InstallOptiFabric,
    string? IconOverride,
    CancellationToken CancellationToken);

public sealed record GameInstallPlan(
    string BaseVersionId,
    string InstanceName,
    IReadOnlyList<InstallComponent> Components,
    IReadOnlyList<DownloadArtifact> Artifacts,
    long EstimatedDownloadBytes,
    long EstimatedDiskBytes,
    int RequiredJavaMajor,
    IReadOnlyList<string> Warnings);
```

`InstallComponent` 顺序固定：

1. `GAME`（基础版本）
2. `LOADER`（Forge / NeoForge / Fabric / Quilt / LiteLoader，最多一个）
3. `OPTIFINE`（如果有，必须最后）
4. `MODS`（Fabric API / OptiFabric 等可选 Mod，最后写入）

### 9.3 基础版本解析

从版本 JSON 解析并规划：

- `client` 下载（JAR + SHA1 + size）；
- `libraries`：
  - 按 `rules` 过滤当前 Windows x64；
  - 解析 `downloads.artifact`；
  - 解析 `downloads.classifiers` 中的 natives；
  - 处理 `extract.exclude`；
- `assetIndex`：
  - 下载索引 JSON；
  - 按 `objects` 的 hash 生成 `assets/objects/<前两位>/<hash>` 路径；
  - 去重，按哈希缓存；
- `logging.client.file`（如果有）；
- `javaVersion.majorVersion`；
- `mainClass`、`arguments`、`type`、`releaseTime`。

> 不要假设所有版本都有 `downloads`；旧版本可能只有 URL 字段，必须由 `MojangProvider` 归一化为统一的 `DownloadArtifact`。

### 9.3.1 补丁清单解析顺序

扫描器、安装器和后续启动核心必须使用同一套继承解析：

1. 递归读取 `inheritsFrom`，最多 3 层；超过则标记损坏，防止循环引用。
2. 先加载基础版本，再按「加载器补丁 → OptiFine 补丁」顺序合并。
3. `libraries` 追加并去重（按 groupId:artifactId:version + classifier）。
4. `arguments.game` / `arguments.jvm` 追加；旧的 `minecraftArguments` 先转成参数列表再追加。
5. `mainClass` 由最后一个非空补丁覆盖。
6. `assetIndex` 默认继承基础版本；补丁显式提供时才覆盖。
7. `client` JAR 默认使用基础版本；补丁有独立 JAR 时才使用补丁 JAR。
8. 合并结果只用于内存中的安装/启动视图，不回写基础版本 JSON。

### 9.4 补丁清单结构

Choco 创建的实例清单建议如下（字段名可与实现微调，但语义必须保留）：

```json
{
  "id": "1.21.1-NeoForge_21.1.247",
  "inheritsFrom": "1.21.1",
  "type": "release",
  "mainClass": "cpw.mods.bootstraplauncher.BootstrapLauncher",
  "arguments": {
    "game": [],
    "jvm": []
  },
  "libraries": [],
  "choco": {
    "schema": 1,
    "installId": "01J...",
    "createdAt": "2026-10-24T12:00:00+08:00",
    "components": [
      { "type": "game", "version": "1.21.1" },
      { "type": "neoforge", "version": "21.1.247" }
    ],
    "isolation": "on",
    "source": "choco-install"
  }
}
```

规则：

- `inheritsFrom` 指向真实存在的基础版本 ID，不能指向另一个 Choco 实例，避免链式补丁难以解析。
- 不把基础版本的全部 libraries 复制到实例 JSON；只记录加载器/OptiFine 追加的部分。
- `choco.components` 是扫描器和详情页的**权威组件来源**；外部版本没有这个字段时回退到 libraries 检测。
- 清单写入必须是 UTF-8 无 BOM、缩进 2 空格，便于排查。
- 不允许写入绝对路径、用户目录、临时目录或下载 URL 中的隐私参数。

**原版-only 特例：**

- 只安装原版、没有加载器和 OptiFine 时，默认实例名就是基础版本 ID（例如 `1.21.1`），目标目录会与基础版本目录重合。
- 这种情况下不要创建第二个 `versions/1.21.1` 补丁目录；直接把 `versions/1.21.1` 作为可见实例，写入 `.choco/install.json`，保留 Mojang 原始版本 JSON。
- 如果该基础版本已被其他实例作为依赖使用，仍然可以同时作为独立可见实例存在，不写 `.choco-dependency.json`；若它原本带有该标记，安装确认后移除标记即可，不影响其他实例继续 `inheritsFrom` 它。
- 如果用户选择了加载器但把名称手动改成基础版本 ID，必须阻止并提示「该名称已被基础版本占用」。默认 PCL2 名称会自然避免此冲突。

### 9.5 基础版本目录与隐藏

- 基础版本放在目标游戏文件夹的 `versions/<BaseVersionId>`。
- 如果该目录是 Choco 为「带加载器 / 整合包」安装而新建的依赖，写入 `<BaseVersionId>/.choco-dependency.json`；**原版-only 实例不写此文件**：

```json
{
  "schema": 1,
  "kind": "dependency",
  "createdBy": "choco"
}
```

- `usedBy` 如需要可由扫描器实时计算，不要把它作为删除保护的唯一依据；删除保护以当前扫描到的 `inheritsFrom` 引用为准。

- `InstanceScanner` 默认不把带 `.choco-dependency.json` 且没有被用户标记为可见的基础版本列入实例列表；详情页的「依赖版本」区域可以显示。
- 如果基础版本是用户已有的外部版本，绝不写标记、绝不修改其 JSON。
- 如果基础版本已存在且哈希/大小校验不一致：
  - 不覆盖外部版本；
  - 提示「基础版本文件损坏或来源不同」，让用户选择「重新下载到 Choco 实例」或取消。

### 9.6 安装草稿

- 草稿目录：`<GameRoot>/.choco/tmp/<installId>/`，与目标 `versions` 同一卷，保证最终移动是同一文件系统内的重命名。
- 草稿内结构：

```text
<installId>/
  version/
    <InstanceName>.json        （原版-only 为完整 Mojang 清单；带加载器为补丁清单）
    <InstanceName>.jar         （原版客户端 JAR；带加载器且继承基础 JAR 时通常不需要）
  instance/
    mods/
    config/
    resourcepacks/
    shaderpacks/
    saves/
  metadata/
    install.json
```

- 下载的共享文件（libraries/assets/client jar）直接进入正式共享目录的缓存或目标路径，但**只有校验通过才可见**。推荐先写 `.part` 再原子改名。
- 草稿只保存实例私有的文件；不要把整个 `assets` 复制进草稿。

### 9.7 提交

提交顺序必须固定：

1. 确认草稿完整、清单可解析、所有哈希通过；
2. 确认目标 `versions/<InstanceName>` 仍不存在；
3. 将 `draft/version` 重命名为 `versions/<InstanceName>`；
4. 将 `draft/instance` 中的目录合并到实例根目录（如果实例目录已在版本目录内，则直接使用）；
5. 写入 `versions/<InstanceName>/.choco/install.json`；
6. 刷新 `InstanceCatalog`；
7. 发出「实例安装完成」事件。

如果第 3 步成功、第 4 步失败：

- 不删除已提交的版本目录；
- 标记实例为「安装不完整」；
- 允许「修复安装」重新执行草稿合并；
- 绝不把失败状态伪装成成功。

### 9.8 回滚

- 提交前失败：删除整个草稿；保留共享缓存。
- 提交后失败：保留实例目录，写 `.choco/install-error.json`，在实例列表显示损坏状态，提供「重试修复 / 删除」。
- 同一目标安装锁：`<GameRoot>/.choco/locks/<InstanceName>.lock`，进程退出或超时释放；不能用全局锁阻塞不同实例的安装。

---

## 10. 加载器安装计划

> **3.3 细化：** 本节从「计划」升级为必须实现的真实安装。Forge / NeoForge 的 installer / `install_profile.json` / processor / outputs 校验、Fabric / Quilt 的 Meta profile、LiteLoader 的元数据补丁、OptiFine 的 `Config.class` 校验与 patcher、Java 探测、processor 安全边界和 UI 阶段，全部按 `docs/DOWNLOAD_CENTER_33_SPEC.md` §4 执行。本节保留作为底层原则，冲突时以 3.3 为准。

### 10.1 Forge / NeoForge

- 从 Provider 获取：
  - 版本列表与推荐版本；
  - `install_profile.json` / `version.json`；
  - installer JAR / universal ZIP；
  - Maven 依赖。
- 解析 installer 的 processors：
  - 只执行清单声明的、带 SHA1 校验的 processor JAR；
  - 参数中的 `{MINECRAFT_JAR}`、`{SIDE}`、`{ROOT}` 等占位符由安装器在草稿路径内解析；
  - 不允许 processor 写入草稿和共享库目录之外的路径；
  - 记录每个 processor 的退出码与日志。
- 对不需要 processor 的版本，直接下载 `universal` / `client` artifact 并生成补丁。
- 生成补丁时保留：
  - `mainClass`；
  - `arguments.jvm` / `arguments.game`；
  - `libraries`；
  - `inheritsFrom`；
  - `choco.components` 中的 loader 版本。

### 10.2 Fabric / Quilt

- 通过 Meta API 获取指定 MC 版本 + loader 版本的 profile JSON。
- 将 profile 的 libraries、mainClass、arguments 合并到补丁清单。
- 不运行安装器。
- loader 版本号使用 `+` 前的构建号作为显示和默认实例名，例如 `0.16.10`；完整 build 号保留在 `choco.components` 中。

### 10.3 LiteLoader

- 只对支持范围内的旧版本显示。
- 通过 LiteLoader 元数据获取 installer / library。
- 与 OptiFine 组合按旧版兼容规则处理；现代版本不显示该选项。

### 10.4 OptiFine

- 下载官方 installer。
- 优先读取 installer 内的 `version.json` / patch 数据；需要运行 `optifine.Patcher` 时，使用隔离的 Java 子进程，工作目录指向草稿，并把输入 JAR 与输出 JAR 都放在草稿内。
- 禁止把安装器直接运行在用户现有实例目录上。
- 生成补丁：
  - OptiFine library；
  - launchwrapper / bootstrap launcher 相关 library；
  - `--tweakClass optifine.OptiFineTweaker` 或对应的新参数；
  - `mainClass`；
  - 兼容性标记。
- OptiFine 必须最后安装，因为它可能修改主类和启动参数。
- 失败时删除草稿中的 OptiFine 产物，不影响已安装的基础版本。

### 10.5 Java 运行时检查

- 从版本 JSON 的 `javaVersion.majorVersion` 和安装器 metadata 读取所需 Java 主版本。
- 依次检查：
  1. 实例设置中指定的 Java；
  2. 全局设置中的 Java；
  3. Choco 已知的 Java 列表；
  4. `JAVA_HOME` / PATH（只作为候选，不静默使用不兼容版本）。
- 没有满足要求的 Java 时：
  - 阻止安装；
  - 显示「需要 Java 21，当前找到 Java 17」；
  - 提供「选择 Java 路径」；
  - 不把 Java 自动下载塞进本轮范围。

### 10.6 Fabric API / OptiFabric

- 勾选 Fabric API 时，从 Modrinth/CurseForge 选择与 MC 版本、Fabric loader 兼容的最新稳定版本，下载到实例 `mods`。
- 勾选 OptiFabric 时，只在「Fabric + OptiFine」且版本区间支持时提供；下载到 `mods`。
- 这两个组件视为安装计划的组成部分：用户勾选后如果下载或校验失败，整个安装失败并回滚，不能留下「加载器装好了但 API 没装」的半成品。
- 未勾选时不得自动偷偷安装；UI 用推荐提示引导，而不是替用户做决定。

---

## 11. 整合包安装

### 11.1 支持格式

| 格式 | 入口 | 关键文件 | 说明 |
| --- | --- | --- | --- |
| Modrinth `.mrpack` | 在线 / 本地 | `modrinth.index.json`、`overrides/`、`client-overrides/` | 首选 |
| CurseForge ZIP | 在线 / 本地 | `manifest.json`、`overrides/` | 需要解析 projectID/fileID |
| HMCL 整合包 | 在线 / 本地 | `minecraft/pack.json`、`minecraft/` | 用组件分析器读取 |
| 纯 ZIP 整合包 | 本地 | 无标准 manifest | 只允许作为「导入实例」并提示风险，不自动安装 |

### 11.2 HMCL 风格组件分析

`ModpackReader` 读取 manifest 后产出：

```csharp
public sealed record ModpackDescriptor(
    string Provider,
    string? ProjectId,
    string? VersionId,
    string Name,
    string Version,
    string MinecraftVersion,
    ModLoaderSelection? Loader,
    OptiFineSelection? OptiFine,
    IReadOnlyList<ModpackFile> Files,
    IReadOnlyList<string> OverridePrefixes,
    IReadOnlyList<string> Warnings);
```

分析规则：

- `pack.json` 中检测游戏版本、加载器组件和 OptiFine 组件；
- `manifest.json` 中读取 `minecraft.version` 与 `modLoaders[].id`；
- `modrinth.index.json` 中读取 `dependencies.minecraft`、`dependencies.fabric-loader` / `forge` / `neoforge` / `quilt-loader`；
- 统一映射为 `InstallComponent`，不直接执行整合包自带的启动脚本；
- 无法识别的组件不猜测，列入 `Warnings` 并要求用户确认。

### 11.3 安装步骤

1. **下载整合包文件**（如果是在线资源）并校验哈希；
2. **安全检查压缩包**：路径穿越、符号链接、条目数、解压后大小、压缩比；
3. **解析 manifest**，确定 MC 版本和加载器；
4. **构建基础游戏 + 加载器**，与 §9、§10 共用 `GameInstaller`；
5. **下载 manifest 中列出的 Mod 文件**：
   - Modrinth：按 `downloads[0]` 与 `hashes.sha256`；
   - CurseForge：按 projectID/fileID 解析下载 URL，校验 `hashes.sha1` / `md5`；
   - 遵循 `env.client == "unsupported"` 跳过客户端不需要的文件；
6. **解压 overrides**：
   - 先解压 `overrides/`，再用 `client-overrides/` 覆盖；
   - HMCL 包将 `minecraft/` 下的内容映射到实例根目录，跳过 `pack.json` 本身；
   - 所有路径必须归一化到实例根目录内，拒绝 `..`、绝对路径、盘符路径、符号链接；
7. **写入整合包元数据** `.choco/modpack.json`；
8. **提交实例**；
9. **刷新实例列表**，显示「整合包」徽章。

### 11.4 整合包元数据

```json
{
  "schema": 1,
  "provider": "modrinth",
  "projectId": "AABBCC",
  "versionId": "DDEEFF",
  "name": "Example Pack",
  "version": "1.2.0",
  "minecraftVersion": "1.21.1",
  "loader": { "kind": "neoforge", "version": "21.1.247" },
  "installedAt": "2026-10-24T12:00:00+08:00",
  "overrideFiles": [
    { "path": "config/example.toml", "sha1": "..." }
  ]
}
```

- 元数据放在实例目录 `.choco/modpack.json`，随实例移动。
- 不把整合包来源写入 `library.json` 作为唯一记录；`library.json` 只负责显示名、收藏、设置等用户覆盖。
- `overrideFiles` 用于判断用户是否修改过包内文件。

### 11.5 用户修改保护

更新整合包时：

- 若新包要覆盖的文件存在且哈希等于旧包记录的哈希 → 可以覆盖；
- 若哈希不等于旧包记录 → 视为用户修改，跳过并记录警告；
- 若用户删除了旧包文件 → 不自动恢复，除非用户勾选「修复缺失文件」；
- 新包删除旧包文件时，只有旧文件仍等于旧包哈希才删除；用户修改过的文件保留；
- 永不删除：
  - `saves/`
  - `screenshots/`
  - `logs/`
  - `crash-reports/`
  - `options.txt`
  - `servers.dat`
  - `usercache.json`
  - `launcher_profiles.json`
- 更新失败时恢复旧清单和旧覆盖文件记录；旧游戏文件不被破坏。

### 11.6 安装完成后的行为

- 不强制跳转实例详情；在下载队列显示「安装完成」，提供「查看实例」「打开文件夹」。
- 实例列表自动刷新，新实例按当前排序规则出现在正确位置。
- 如果安装的是整合包，实例卡显示「整合包」来源徽章（与收藏星标、加载器版本并列时不得挤压标题）。
- 若整合包带有自定义图标，复制到实例 `.choco/icon.png` 并在列表中显示；失败则回退到默认像素图标。

---

## 12. 与实例库 / 扫描器的衔接

### 12.1 `MinecraftInstance` 扩展

当前模型已经有 `LoaderVersion` 和 `LoaderDisplay`。安装完成后扫描器至少还要能识别：

- `BaseVersionId`（来自 `inheritsFrom`）；
- `InstanceKind`：`Vanilla` / `Modded` / `Modpack` / `Dependency`；
- `IsManagedByChoco`；
- `InstallSource`（`choco` / `external`）；
- `ModpackName` / `ModpackVersion`（从 `.choco/modpack.json` 读取，可空）。

这些字段可以是扫描时计算的只读属性，不必全部写入 `library.json`。示意新增字段（`LoaderVersion` 当前已存在，不要重复添加）：

```csharp
public enum InstanceKind { Vanilla, Modded, Modpack, Dependency }

// 在现有 MinecraftInstance 上追加；具体是构造参数还是 init 属性由实现决定
public string? BaseVersionId { get; init; }
public InstanceKind Kind { get; init; }
public bool IsManagedByChoco { get; init; }
public string? ModpackName { get; init; }
public string? ModpackVersion { get; init; }
```

### 12.2 扫描顺序

`InstanceScanner` 读取 `versions/<folder>/<folder>.json` 时：

1. 如果存在 `.choco/install.json`，以其中的组件信息为准；
2. 否则解析 `choco.components`；
3. 否则解析 `inheritsFrom`，继续读取基础版本清单；
4. 否则按现有方式从 libraries、文件名、`mainClass` 推断加载器；
5. 任何一步失败都标记 `IsBroken`，保留错误原因，不抛出到 UI 线程。

### 12.3 基础版本隐藏

- `.choco-dependency.json` 标记的目录默认不出现在实例列表；
- 如果用户主动在设置中打开「显示依赖版本」，则显示但弱化，不参与收藏、启动和排序主列表；
- 依赖版本被某个实例引用时，不允许普通删除；删除实例时提示「仍有 N 个实例依赖此基础版本」。

### 12.4 删除与卸载

- 删除整合包实例：仍按 2.2 的回收站语义，不移除共享基础版本；
- 删除 Choco 管理的实例：移入回收站；共享 libraries/assets 不删除；
- 卸载单个 Mod / 资源包：属于后续 Mod 管理功能，本轮只记录文件，不实现批量卸载 UI；
- 清理下载缓存：只删除缓存目录，不删除实例文件；二次确认并显示可释放空间。

### 12.5 安装后的刷新

- 提交成功后调用 `InstanceCatalog.RefreshAsync()`；
- 如果刷新失败，不回滚安装，但显示「实例已安装，列表刷新失败」并提供「重新扫描」；
- 安装事件不得直接操作 `MainWindow` 的控件，使用服务事件或 `Dispatcher` 回主线程。

---

## 13. 下载与安装服务接口

### 13.1 源选择器

```csharp
public enum DownloadSourceMode
{
    PreferMirror,
    PreferOfficialFallbackMirror,
    OfficialOnly
}

public sealed record DownloadSourceSettings(
    DownloadSourceMode FileSource,
    DownloadSourceMode VersionListSource,
    DownloadSourceMode CommunitySource,
    CommunityFileNameFormat FileNameFormat);

public interface ISourceSelector
{
    IReadOnlyList<Uri> GetCandidates(
        DownloadResourceKind kind,
        Uri canonicalUri,
        DownloadSourceSettings settings);

    Task<SourceChoice> ChooseAsync(
        DownloadResourceKind kind,
        IReadOnlyList<Uri> candidates,
        SourceSelectionContext context,
        CancellationToken cancellationToken);
}
```

要求：

- `GetCandidates` 只做静态映射，不发网络请求；
- `ChooseAsync` 负责探测与健康缓存；
- 每个候选带 `IsOfficial`、`Host`、`AdapterId`，日志中记录实际使用源；
- 任何 Provider 不得绕过 `ISourceSelector` 直接 `HttpClient.GetAsync`。

### 13.2 下载传输

```csharp
public interface IFileDownloader
{
    Task<DownloadedFile> DownloadAsync(
        DownloadArtifact artifact,
        string destinationPath,
        DownloadOptions options,
        IProgress<DownloadProgress> progress,
        CancellationToken cancellationToken);
}
```

- `DownloadArtifact` 至少包含：URL、备用 URL、期望哈希算法、期望哈希、大小、文件名、内容类型。
- 下载后必须返回实际哈希和实际大小；调用方再次确认。
- 不允许「HTTP 200 即成功」；必须校验长度和哈希（若元数据提供哈希）。

### 13.3 下载队列

```csharp
public interface IDownloadQueue
{
    event EventHandler<DownloadTaskChangedEventArgs> TaskChanged;
    IReadOnlyList<DownloadTaskSnapshot> Snapshot { get; }

    DownloadTaskHandle Enqueue(DownloadTaskRequest request);
    void Pause(Guid taskId);
    void Resume(Guid taskId);
    void Cancel(Guid taskId);
    void Retry(Guid taskId);
}
```

- `DownloadTaskRequest` 指向一个 `ITaskExecutor`，而不是把安装逻辑写进队列。
- 队列只负责调度、状态、取消、进度聚合；安装器负责实际业务。
- 任务完成/失败事件必须带 `TaskId`，UI 通过 ID 更新对应行，不能靠标题匹配。

### 13.4 安装协调器

```csharp
public interface IInstallCoordinator
{
    Task<InstallPlan> PlanGameAsync(GameInstallRequest request, CancellationToken ct);
    Task<InstallResult> InstallGameAsync(InstallPlan plan, IProgress<InstallProgress> progress, CancellationToken ct);
    Task<InstallResult> InstallModpackAsync(ModpackInstallRequest request, IProgress<InstallProgress> progress, CancellationToken ct);
    Task<InstallResult> InstallResourceAsync(ResourceInstallRequest request, IProgress<InstallProgress> progress, CancellationToken ct);
}
```

- `PlanGameAsync` 只读网络元数据、计算大小和兼容性，不写实例目录。
- `InstallGameAsync` 负责草稿、提交、回滚。
- UI 在点击「开始安装」后先 `PlanGameAsync`，计划成功后才入队。
- 计划结果可用于展示预计大小和 Java 需求；计划失败不产生任务。

### 13.5 缓存

```text
<CML>\
  ChocoMinecraftLauncher.exe
  versions\
  assets\
  libraries\
  CMLConfig\
    settings.json
    library.json
    instances.json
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
      downloads\
        <sha1-or-sha256>\
      modpacks\
      images\
      icons\
    logs\
```

- 3.5 起配置、缓存、日志都在 `<CML>\CMLConfig`；旧 `%LOCALAPPDATA%\ChocoMinecraftLauncher` 只读迁移、不删除；
- 元数据缓存按 TTL + ETag 管理；
- 文件缓存按内容哈希寻址，命中后仍需校验大小；
- 图标缓存 7 天，失败不阻塞主流程；
- 清理缓存时跳过正在被任务使用的文件；清理前显示占用空间。

---

## 14. 安全与错误处理

### 14.1 压缩包安全

- 拒绝绝对路径、盘符路径、`..` 路径、符号链接、硬链接、设备文件。
- 解压前检查：
  - 条目数上限（默认 100,000）；
  - 单文件解压上限（默认 8 GiB）；
  - 总解压上限（默认 32 GiB，或按压缩包大小的合理倍数）；
  - 压缩比异常（> 1000:1）警告或拒绝。
- 解压时使用临时目录，完成后合并；合并时再次验证最终路径在目标根目录内。
- 不执行整合包内的 `.bat`、`.ps1`、`.sh`、`.exe`。

### 14.2 网络与 URL

- 只允许 HTTPS；拒绝 `http://` 降级。
- 所有请求带明确的 `User-Agent`（例如 `ChocoMinecraftLauncher/0.1`）和 `Accept`；社区 API 遵守其速率限制与退避要求。
- 远程 manifest 中的下载 URL 若不在已知 CDN 白名单，要求用户明确确认，并显示域名。
- 不跟随跨域重定向到非 HTTPS；重定向最多 5 次。
- 不把 API Key、OAuth token、系统用户名写入日志。
- 对用户提供的本地文件路径做规范化，防止把文件写到实例目录之外。

### 14.3 错误分类

| 错误 | UI 文案方向 | 是否可重试 |
| --- | --- | --- |
| 官方源慢 / 超时 | 已切换到镜像源 | 自动 |
| 镜像源 404 | 该文件在镜像中缺失，已回退官方 | 自动 / 可重试 |
| 哈希不匹配 | 文件校验失败，已删除临时文件 | 可重试 |
| 磁盘空间不足 | 需要 X GB，当前可用 Y GB | 用户清理后重试 |
| 权限拒绝 | 无法写入游戏文件夹，请检查权限 | 用户处理后重试 |
| Java 缺失 | 需要 Java 21，当前未找到 | 用户选择 Java 后重试 |
| 整合包 manifest 损坏 | 无法识别整合包 | 否，需更换文件 |
| CurseForge 未配置 | 需要配置 API Key | 配置后重试 |
| 实例名重复 | 请修改实例名称 | 用户修改后重试 |
| 安装提交冲突 | 目标实例已存在或被其他任务占用 | 刷新后重试 |

### 14.4 日志

- 每次应用运行写 `logs/download-YYYYMMDD.log`。
- 记录：时间、任务 ID、Provider、请求 URL（去除敏感 query）、HTTP 状态、耗时、重试次数、使用源、哈希结果、草稿路径、提交结果。
- 不记录完整响应体；错误响应只记录前 2 KiB。
- 日志按天滚动，保留 14 天；用户可在设置页打开日志文件夹。

---

## 15. 页面状态与文案

### 15.1 加载状态

- 版本列表：6 行骨架，避免空白闪烁；
- 社区搜索：6 张结果骨架卡，300ms 后才显示；
- 资源详情：标题/图标/版本列表分区骨架；
- 安装计划：显示「正在解析版本与依赖…」，不显示假进度。

### 15.2 空状态

| 场景 | 主文案 | 次文案 / 操作 |
| --- | --- | --- |
| 版本清单为空 | 没有可安装的版本 | 检查版本列表源，或稍后重试 |
| 搜索无结果 | 没有找到相关资源 | 换个关键词，或关闭「只看兼容」 |
| 没有实例 | 先添加或安装一个实例 | 去「游戏」页签安装；整合包仍可直接安装 |
| 没有存档 | 这个实例还没有存档 | 仅下载数据包，或先进入游戏创建世界 |
| 下载队列为空 | 下载队列是空的 | 去下载中心逛逛，或在实例里添加模组 |
| 没有加载器版本 | 这个版本没有可用的加载器 | 换一个 MC 版本，或仅安装原版 |

### 15.3 关键文案

| 场景 | 文案 |
| --- | --- |
| 源切换 | 官方源响应较慢，已切换到镜像源。 |
| 仅保存 | 已保存到「{path}」。 |
| 安装完成 | 「{name}」已安装完成。 |
| 安装失败 | 安装未完成：{reason}。已保留可复用的下载缓存。 |
| 重复文件 | 已存在同名文件，是否替换？ |
| 数据包 | 安装后请在游戏内使用 `/datapack list` 启用。 |
| OptiFine 警告 | OptiFine 与部分 Mod 兼容性不佳，请谨慎安装。 |
| 仅下载安装器 | 安装器已保存；尚未安装到任何实例。 |

### 15.4 不允许的文案

- 「下载成功」但实际未校验；
- 「安装成功」但实例未出现在扫描结果中；
- 「已完成」但存在未处理的必需依赖；
- 用「官方源」描述镜像文件；必须显示实际来源。

---

## 16. 代码落点建议

当前项目仍以 `MainWindow.xaml.cs` 程序化构建 UI。本轮不建议继续把下载逻辑塞进同一个文件。建议新增：

```text
src/ChocoMinecraftLauncher/
  Models/
    DownloadModels.cs
    LauncherSettings.cs
    CommunityModels.cs
    InstallModels.cs
  Services/
    Downloads/
      DownloadEndpoints.cs
      DownloadSourceSettings.cs
      SourceSelector.cs
      HttpTransport.cs
      FileDownloader.cs
      DownloadQueue.cs
      DownloadCache.cs
      HashVerifier.cs
    Metadata/
      MojangVersionCatalog.cs
      ForgeCatalog.cs
      NeoForgeCatalog.cs
      FabricCatalog.cs
      QuiltCatalog.cs
      LiteLoaderCatalog.cs
      OptiFineCatalog.cs
    Community/
      ModrinthProvider.cs
      CurseForgeProvider.cs
      CommunityCatalog.cs
      CommunityFileNameFormatter.cs
    Install/
      GameInstallPlanner.cs
      GameInstaller.cs
      LoaderInstallPlanner.cs
      OptiFineInstaller.cs
      ModpackReader.cs
      ModpackInstaller.cs
      InstallDraft.cs
      InstancePublisher.cs
      JavaRuntimeResolver.cs
    Targets/
      ResourceTargetResolver.cs
      WorldDiscovery.cs
```

UI 建议拆分：

```text
Views/Downloads/DownloadCenterView.xaml
Views/Downloads/GameInstallView.xaml
Views/Downloads/LoaderDownloadView.xaml
Views/Downloads/CommunityBrowserView.xaml
Views/Downloads/ResourceDetailView.xaml
Views/Downloads/DownloadQueueView.xaml
```

如果本轮仍保留程序化 UI，至少把每个页签的构建方法拆成独立方法，并把数据加载移到服务层；**不要把 HTTP、解压、写文件放进点击事件处理器**。

### 16.1 与现有服务的边界

- `InstanceCatalog`：继续负责 `library.json`、显示名、收藏、设置；新增 `RefreshAsync()` 后由安装器调用。
- `InstanceScanner`：新增补丁清单解析和 `.choco` 元数据读取；不负责下载。
- `MainWindow`：只负责导航、展示、用户确认；不负责 URL 拼接。
- `JsonInstanceLibraryStore`：不改现有 schema 语义；下载偏好放独立 `settings.json`。

---

## 17. 测试与验收

### 17.1 单元测试

至少覆盖：

- 默认实例名：
  - 仅原版 → `1.21.1`
  - Fabric → `1.21.1-Fabric 0.16.10`
  - Forge → `1.21.1-Forge_52.0.1`
  - NeoForge → `1.21.1-NeoForge_21.1.247`
  - OptiFine → `1.21.1-OptiFine_HD_U_J1`
  - Forge + OptiFine → 顺序正确；
- 文件名格式 5 种，中文名缺失、非法字符、`~`、保留名、长度截断、同名冲突；
- 源策略：
  - 官方优先时官方超时 → 镜像；
  - 镜像优先时镜像 404 → 官方；
  - 官方-only 时不使用镜像；
- 版本清单解析：
  - `inheritsFrom` 链；
  - Windows x64 rules；
  - natives classifier；
  - 旧版本无 downloads 字段；
- 资源目标：
  - 隔离 On/Off/Inherit；
  - 数据包世界路径；
  - 实例不存在时的回退；
- 压缩包安全：
  - `../`、绝对路径、符号链接、超大条目；
- 安装草稿：
  - 成功提交；
  - 失败清理；
  - 提交冲突；
- 整合包：
  - Modrinth / CurseForge / HMCL pack 解析；
  - overrides 合并；
  - 用户修改保护。

### 17.2 集成测试

使用本地假 HTTP 服务器，不依赖真实网络：

1. 官方源慢、镜像正常：任务自动切换并完成；
2. 官方源 404、镜像正常：自动回退；
3. 官方和镜像都失败：任务失败，错误可读；
4. 哈希不匹配：删除 `.part`，重试另一个源，仍失败则报错；
5. 取消下载：`.part` 保留或清理符合策略，任务状态为已取消；
6. 磁盘不足模拟：安装前阻止；
7. 压缩包路径穿越：拒绝解压，实例不创建；
8. 安装提交失败模拟：草稿清理，目标目录不残留；
9. 整合包更新：用户修改文件不被覆盖。

### 17.3 手工验收清单

#### 源设置

- [ ] 设置页有三个来源下拉，默认均为「优先使用官方源，在加载缓慢时换用镜像源」；
- [ ] 下拉使用 Choco 主题，不出现系统原生 ComboBox；
- [ ] 修改设置后立即持久化，重启后保留；
- [ ] 官方源慢时自动切换镜像，UI 有提示；
- [ ] 官方源-only 时不会偷偷使用镜像。

#### 游戏安装

- [ ] 版本清单按正式版 / 预览版 / 远古版 / 愚人节版分类；
- [ ] 最新正式版置顶，最新预览版在更新时追加；
- [ ] 选择原版后可直接安装，实例出现在列表中；
- [ ] 选择 Forge / NeoForge / Fabric / Quilt / LiteLoader 后默认名称正确；
- [ ] 选择 OptiFine 后默认名称正确，且安装顺序在加载器之后；
- [ ] 安装过程中可取消，取消后不留下半成品实例；
- [ ] 安装失败后保留缓存，可重试；
- [ ] 安装完成后 `InstanceScanner` 能识别加载器版本并显示 `LoaderDisplay`。

#### 加载器 / OptiFine

- [ ] 单独下载安装器只保存文件，不创建实例；
- [ ] 下载并创建实例能正确生成实例；
- [ ] 安装到现有实例失败可回滚；
- [ ] NeoForge + OptiFine 被阻止并说明原因；
- [ ] Fabric + OptiFine 只在支持区间提供 OptiFabric；
- [ ] 无 Java 时阻止安装并给出所需版本。

#### 社区资源

- [ ] Mod 搜索可按 MC 版本和加载器筛选；
- [ ] 默认目标为当前实例 `mods`；
- [ ] 无当前实例时不会误写到其他目录；
- [ ] 资源包安装到 `resourcepacks`；
- [ ] 光影包安装到 `shaderpacks`；
- [ ] 数据包要求选择存档并安装到 `saves/<world>/datapacks`；
- [ ] 文件名格式 5 种与 PCL2 一致；
- [ ] 同名文件不会静默覆盖；
- [ ] 必需依赖可见，循环依赖不崩溃。

#### 整合包

- [ ] 在线整合包下载后自动安装；
- [ ] 本地 `.mrpack` / CurseForge ZIP / HMCL 包可导入；
- [ ] 整合包声明的加载器被正确识别；
- [ ] overrides 路径安全；
- [ ] 安装失败不留下实例；
- [ ] 更新时用户修改的文件不被覆盖；
- [ ] 实例卡显示整合包徽章。

#### 下载队列

- [ ] 关闭下载页后任务继续；
- [ ] 进度、速度、剩余时间更新平滑；
- [ ] 暂停 / 继续 / 取消 / 重试可用；
- [ ] 应用退出时对进行中任务有明确提示；
- [ ] 失败任务显示可读原因和日志入口。

### 17.4 验收底线

- 不允许使用假数据通过验收；
- 不允许只用 `Thread.Sleep` 模拟下载；
- 不允许把「文件已保存」显示成「实例已安装」；
- 不允许在安装失败后留下可被扫描器识别的残缺实例；
- 不允许将 PCL2 / HMCL 的代码、XAML、图标、截图直接复制进项目；`docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 枚举的九枚等轴 PNG 是唯一例外。

---

## 18. 分阶段实施

### 阶段 3.0-A：源设置与只读清单

目标：先把地基和网络层跑通，不做任何安装。

- 新增 `settings.json`、`DownloadSourceSettings`、`SourceSelector`、`HttpTransport`、`DownloadCache`；
- 设置页加入三个来源下拉和文件名格式；
- 「游戏」页签显示真实 Mojang 版本清单；
- 「加载器」页签显示真实 Forge / NeoForge / Fabric / Quilt / LiteLoader / OptiFine 版本；
- 所有请求支持官方优先/镜像回退；
- 无网络时有错误状态和缓存回退；
- 不写任何实例文件。

退出标准：版本列表和加载器列表来自真实源；切换设置后请求顺序可观察；无假数据。

### 阶段 3.0-B：原版安装与下载队列

目标：能安装原版并创建可扫描实例。

- 实现 `GameInstallPlanner`、`GameInstaller`、`InstallDraft`、`InstancePublisher`；
- 实现下载队列、进度、取消、重试；
- 原版 base 目录、补丁清单、`.choco` 元数据；
- 实例扫描器能识别 Choco 实例；
- 失败回滚和启动清理。

退出标准：安装原版 1.21.x 成功；取消/失败不留残缺实例；重启后实例仍可识别。

### 阶段 3.0-C：加载器 / OptiFine

目标：完成游戏安装向导的加载器和 OptiFine 分支。

- Forge / NeoForge processors；
- Fabric / Quilt 元数据安装；
- LiteLoader 旧版；
- OptiFine patcher；
- Java 检查；
- 加载器版本显示和兼容性矩阵；
- 单独下载安装器。

退出标准：至少完成 NeoForge + 原版、Fabric + 原版、Forge + OptiFine 三条真实安装路径。

### 阶段 3.0-D：社区资源

目标：Mod / 资源包 / 光影包 / 数据包下载安装。

- Modrinth Provider；
- CurseForge Provider（有 Key 才启用）；
- 资源搜索、详情、版本列表、依赖；
- 文件名格式；
- 目标实例与路径解析；
- 数据包存档选择；
- 资源安装记录。

退出标准：Mod 能安装到当前实例 `mods`；四类资源目标路径正确；文件名格式与 PCL2 一致。

### 阶段 3.0-E：整合包

目标：在线/本地整合包自动安装。

- `ModpackReader` 支持 `.mrpack` / CurseForge ZIP / HMCL pack；
- `ModpackInstaller` 复用游戏安装器；
- overrides 安全解压；
- 更新保护；
- 实例徽章和元数据。

退出标准：至少成功安装一个 Modrinth 整合包和一个 CurseForge 整合包；失败可回滚；更新不覆盖用户修改。

---

## 19. PCL2 / HMCL 对齐说明与许可边界

### 19.1 PCL2 对齐项

| 项目 | 对齐内容 |
| --- | --- |
| 版本分类 | 正式版 / 预览版 / 远古版 / 愚人节版 |
| 默认实例名 | `GetSelectName()` 的顺序、空格与下划线规则 |
| 文件名格式 | 5 种选项及默认第 2 种 |
| 源设置 | 三类来源、三档策略、默认官方优先回退镜像 |
| 加载器列表 | Forge 推荐版、NeoForge beta 标记、Fabric / Quilt 版本降序、OptiFine 预览标记 |
| 交互习惯 | 先选 MC 版本，再选加载器/OptiFine，最后开始安装 |

### 19.2 HMCL 对齐项

| 项目 | 对齐内容 |
| --- | --- |
| 组件分析 | 从整合包 manifest 识别 game / loader / OptiFine 组件 |
| 清单结构 | patch / `inheritsFrom`，不把旧 flattened manifest 直接改写 |
| 安装事务 | draft 安装，成功后 commit，失败/取消 abort |
| 组件顺序 | 原版 → 加载器 → OptiFine，OptiFine 最后 |
| overrides | 解压整合包指定目录，记录文件哈希 |
| 更新保护 | 用户修改过的文件不覆盖，旧包删除文件时只删未修改的 |
| 实例隔离 | 新建实例默认启用隔离，Mod 写在实例目录 |

### 19.3 许可边界

- PCL2 目录没有明确 LICENSE；只能参考交互、默认值和命名规则，不得复制源代码、XAML、图标、图片、文案模板。**唯一例外：** 按 `docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 复制九枚等轴 PNG，仅用于版本分类和加载器图标；正式发布前需由项目所有者确认授权。
- HMCL 是 GPL-3.0；只能参考架构思路，不得复制 Java 源码、类名、注释或资源。
- 所有图标、插画、像素标记由 Choco 自己绘制或使用已授权资源。
- 若未来引入第三方库，必须单独记录许可证和版本。

---

## 20. 最终验收定义

当且仅当以下条件全部满足，才可以把本阶段标记为「完成」：

1. 设置页三个来源均存在，默认官方优先回退镜像，并且真实影响请求；
2. 「游戏」页签能显示真实版本清单并完成原版安装；
3. `GameVersionInstall` 页面能选择一个加载器和可选 OptiFine，默认实例名符合 PCL2 规则；
4. 加载器 / OptiFine 版本在游戏安装页可选；未接入真实安装器的加载器保持明确禁用，不伪造成功；
5. Mod 默认安装到当前实例 `mods`；
6. 整合包下载后默认自动创建实例并安装；
7. 资源包、光影包、数据包有正确的实例/存档目标；
8. 安装失败不留下可被误认为完整的实例；
9. 下载队列可见、可取消、可重试，任务状态真实；
10. 所有网络错误、源回退、校验失败都有可读提示和日志；
11. 实例扫描器能识别 Choco 安装的实例、基础版本依赖和整合包；
12. 没有复制 PCL2 / HMCL 的代码或资源；`docs/INSTANCE_DOWNLOAD_35_SPEC.md` §3.2 / §10 枚举的九枚等轴 PNG 除外。

---

## 21. 附：给实现 AI 的施工顺序

1. 先读本文件 §3、§9、§13、§18；
2. 先实现设置模型和 `SourceSelector`，不要先画下载页；
3. 用假 HTTP 服务器写源回退测试，再接入真实 Mojang 清单；
4. 实现原版安装计划和草稿，先不接加载器；
5. 原版安装通过后，再实现 Forge / NeoForge / Fabric；
6. 再接 OptiFine；
7. 再接 Modrinth / CurseForge；
8. 最后接整合包；
9. 每完成一个阶段，更新 `README.md` 与 `docs/AI_HANDOFF.md`；
10. 任何与现有实例扫描、`library.json`、详情页的冲突，先停下来说明，不要静默改数据结构。
