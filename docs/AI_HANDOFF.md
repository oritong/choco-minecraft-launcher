<!--
【固定交接要求 · 禁止删除或修改本段】
每次完成制作（包括任何代码、界面、资源或配置改动）后，都必须在结束本轮工作前打包 Windows x64 自包含单文件，并确认产物存在、可启动。标准打包命令：

dotnet publish src/ChocoMochaLauncher/ChocoMochaLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/publish/win-x64

打包输出目录固定为 artifacts/publish/win-x64。若目标 EXE 正在运行导致文件被占用，先发布到 artifacts/publish/win-x64-next，再在交付说明中写明替换步骤；不得跳过打包。本段是固定交接约束，后续任何 AI 都不得删除、改写、移动或覆盖。
-->

<!--
【打包产物替换要求】
每次完成打包后，将标准发布目录中的 `artifacts\publish\win-x64\ChocoMochaLauncher.exe` 复制到 `D:\CML\`，并替换其中的同名 EXE。替换前先检查 `ChocoMochaLauncher` 进程：如果正在运行，先结束进程再替换，避免文件被占用。替换完成后确认 `D:\CML\ChocoMochaLauncher.exe` 存在且可启动。若因占用先发布到 `artifacts\publish\win-x64-next`，则从该目录复制最终 EXE。
-->

# Choco Mocha Launcher AI 交接文档

> **这份文档是唯一入口。** 下面「开工必读」讲完你这一轮该怎么做、边界在哪、验收怎么跑；细节才需要点进各规范。
> 读的顺序：① 开工必读 → ② 本轮任务对应的「分域规范 / 代码入口」→ ③ 修改并跑通四步检查。历史版本（2.0–4.0）迭代施工图已归档到 `docs/archive/`，无需按版本号通读。

---

## 开工必读

### 0. 你这一轮该干什么

- 用户会直接告诉你做什么。**没提到的东西不要顺手改**，尤其不要「顺便优化」其他页面。
- 动 UI 之前，必须先读 `docs/FRONTEND_IMPLEMENTATION_SPEC.md`。它规定了组件、辅助方法、字号/间距白名单、禁止写法和 12 条自检；违反它的改动一律算回归，即使「看起来更好」。
- 动下载 / 安装 / 社区资源之前，参考 `docs/archive/DOWNLOAD_INSTALL_SPEC.md` 与 `3.1–3.5` 对应归档规范及现有服务层边界。
- 动设置页、Java 相关之前，参考 `docs/archive/JAVA_SETTINGS_SPEC.md` 与现有 `Pages/*SettingsPage.cs`。

### 1. 四条不可破的底线

1. **不伪造成功。** 下载 200 ≠ 成功；安装器没通过安全校验就明确失败并清理草稿；`login_with_xbox` 返回 403 时只报告链路验证状态而不伪造可启动游戏账户；未接入的服务（AI 后端）保持明确的占位说明，不留假成功。
2. **不动用户数据。** 删除只进回收站；旧数据只读迁移、不删除；不读写 `PCL\Setup.ini`、不修改 HMCL / PCL 的外部实例目录。
3. **不违反视觉 token。** 颜色只能来自 `FindResource("Brush…")` / `StyleKeys`；字号通过 `Type.*` 仅取 `32/24/20/16/14/13/12`；间距尽量使用 4px 网格。详见 `docs/FRONTEND_IMPLEMENTATION_SPEC.md`。
4. **不改固定交接段。** 本文件顶部的两段 HTML 注释（打包与 EXE 替换要求）禁止删除或改写。

### 2. 交付前必须跑完的四步

```powershell
dotnet build src/ChocoMochaLauncher/ChocoMochaLauncher.csproj -c Release
dotnet run --project tests/ChocoMochaLauncher.WindowChecks -c Release
dotnet run --project tests/ChocoMochaLauncher.MetadataChecks -c Release
dotnet publish src/ChocoMochaLauncher/ChocoMochaLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/publish/win-x64
```

然后按文件顶部第二段注释，将 EXE 复制到 `D:\CML\` 覆盖同名文件，并启动确认窗口正常后再关闭。

**只改了文档或测试时**也要跑前三条；改了 UI 必须跑 `WindowChecks`；改了下载 / 安装 / 启动 / 解析必须跑 `MetadataChecks`。任何一条 FAIL 都不算完成。

### 3. 前端现状与红线

- `MainWindow.xaml.cs` 已在 P0 重构中从 4403 行拆分至 443 行，页面代码分散在 `Pages/*.cs` 中。**不要再往 `MainWindow.xaml.cs` 堆积新页面**。
- `Pages/*.cs` 单文件应保持 ≤ 600 行（目前仅 `AppearanceSettingsPage.cs` 为 804 行待后续拆分）。
- `docs/FRONTEND_REVIEW_CHECKLIST.md` 是审阅用勾选表，交付前应核对与本轮相关的条目。

### 4. 什么时候停下来问用户

- 需要新增第三方依赖（当前使用 `SkiaSharp` 与 `SkiaSharp.NativeAssets.Win32`）。
- 需要删除或迁移用户可见的数据格式（`library.json` / `settings.json` / `download-tasks.json` 的 schema 变更必须带向后兼容与迁移）。
- 规范之间冲突，且现有实现与文档都没写清楚。
- 手感 / 审美类的主观调整（间距、配色微调等），先问再改。

---

## 分域规范与归档索引

| 你要改的东西 | 查阅文档 | 主要约束 |
| --- | --- | --- |
| 任何 UI 代码 | `docs/FRONTEND_IMPLEMENTATION_SPEC.md` | 公共设施、字号间距白名单、控件模板、滚动、命中、空态、自检清单 |
| 视觉 token / 页面设计 | `docs/UI_DESIGN_SPEC.md` | 颜色、字体、圆角、阴影、组件规格的视觉基础 |
| 设置页 / Java | `docs/archive/JAVA_SETTINGS_SPEC.md` | 两栏锚点导航、`JavaManager` / 5 路扫描 / PE 头解析、`settings.json` 的 `java` 段、实例偏好迁移 |
| 实例列表 / 详情 / 排序 | `docs/archive/INSTANCE_UI_SPEC.md`、`INSTANCE_UI_POLISH_SPEC.md`、`INSTANCE_DETAILS_SPEC.md`、`INSTANCE_LIST_SORT_SPEC.md` | 源栏、详情页签、自然排序算法、回收站删除 |
| 下载中心 / 安装 / 队列 | `docs/archive/DOWNLOAD_INSTALL_SPEC.md` 及 `3.1–3.4` 归档 | 6 页签、44px 版本行、草稿 + 原子提交、哈希校验、源回退、持久化任务页 |
| 便携路径 / 图标 / 社区图片 | `docs/archive/INSTANCE_DOWNLOAD_35_SPEC.md` | `<CML>` + `versions` + `CMLConfig`、九枚等轴 PNG、WebP 解码限制 |

冲突时以**当前代码实现与最新规范**为准（现行规范 > 4.0 > 3.5 > 3.4 > 3.3 > 3.2 > 3.1 > 3.0 > 2.x）；本文件的「开工必读」优先级高于以上所有。

---

## 实现现状（2026-12 整理）

- **技术栈与许可**：WPF / C# / .NET 9，Windows x64 桌面应用。社区 WebP / 背景模糊依赖 `SkiaSharp`（MIT）；游戏启动核心移植自 `HMCL / HMCLCore`（GPLv3），许可文本位于 `THIRD_PARTY_NOTICES.md`、`THIRD-PARTY-NOTICES-SKIA.txt`、`THIRD-PARTY-NOTICES-HMCL-GPLv3.txt`。
- **便携目录与配置存储（`Services/LauncherPaths.cs`, `Services/SettingsStore.cs`）**：
  - 默认游戏目录为 EXE 同级 `<CML>`，实例位于 `<CML>/versions`，配置 / 缓存 / 日志位于 `<CML>/CMLConfig`。
  - `library.json` 保存游戏文件夹、实例覆写、当前实例与只读 `LegacyProfiles`；`settings.json` 按分区承载 `download`、`java`、`appearance`、`accounts`、`tools`、`launcher`、`ui.lastSettingsSection`；`download-tasks.json` 持久化下载任务队列。
  - 旧 `%LOCALAPPDATA%/ChocoMinecraftLauncher`（改名前历史目录）数据只读迁移副本并保留原件（`LegacyDataMigrator`）。
- **实例库与实例资源管理（`Services/InstanceCatalog.cs`, `Services/InstanceResourceManager.cs`, `Pages/InstancesPage.cs`, `Pages/InstanceDetailsPage.cs`, `Pages/InstanceResourcesPage.cs`）**：
  - 扫描多来源游戏目录，识别原版 / Forge / NeoForge / Fabric / Quilt / LiteLoader / OptiFine（含 HMCL patches、继承链、损坏 JSON 状态）；支持搜索、自然排序、收藏、回收站删除、重命名与打开路径。
  - 实例详情包含「概览 / 设置 / 资源管理」三个页签：概览含快捷目录打开；设置涵盖版本隔离、Java 双级偏好、内存、GC、分辨率、启动选项、参数与保留配置项；资源管理支持虚拟化浏览与搜索 Mods / 资源包 / 光影包 / 存档，并支持启停、导入和回收站删除。
- **下载中心、加载器安装与队列（`Services/DownloadQueue.cs`, `DownloadTransport.cs`, `GameInstallService.cs`, `LoaderInstallService.cs`, `ModpackInstaller.cs`, `CommunityImageService.cs`）**：
  - 6 个固定吸顶页签（「游戏 / 模组 / 整合包 / 资源包 / 光影包 / 数据包」），独立 `GameVersionInstallPage`、`CommunityDownloadPage`（详情与文件筛选）与全局 `DownloadTasksPage`。
  - 加载器支持 Fabric / Quilt 元数据安装、LiteLoader 补丁、Forge / NeoForge 旧式及现代 processors 安装（依赖下载、有序执行、outputs SHA-1 校验），以及 OptiFine 独立/叠加安装（`Config.class` 校验与 Patcher 执行）；失败时清理草稿，不伪造成功。
  - 社区搜索使用 CurseForge 镜像（`mod.mcimirror.top/curseforge/`）与 Modrinth 混合查询，可选官方 API Key 通过 DPAPI 加密保存（仅发往 `api.curseforge.com`）；>= 8 MiB 支持 Range 分段与慢速回退；下载队列支持持久化、断点续传、暂停/继续/取消/重试。
- **HMCL 游戏启动核心与离线账户（`Services/Launch/*`, `Assets/Launch/*`, `Services/AccountManager.cs`, `Pages/GameLaunchPage.cs`, `Pages/AccountsPage.cs`）**：
  - 完整接入 `GameLaunchService`、`HmclDefaultLauncher`、`HmclCommandBuilder`、`HmclCompletionService`、`HmclJavaResolver`、`HmclCrashAnalyzer`、`HmclManifestNormalizer` 等：支持资源/依赖/Native 自动补全、异常退出后的完整性重检、实时日志流（自动脱敏 accessToken）、日志筛选、崩溃诊断建议及导出启动脚本。
  - 账户页支持离线玩家名管理与 HMCL MD5 v3 UUID 生成，启动时无默认账户会自动弹出「快速离线启动」弹窗；已接入 Microsoft OAuth 设备代码流（Xbox Live → XSTS → `login_with_xbox`，令牌由 Windows DPAPI 加密保存并支持刷新）。
- **Java / 外观 / 通用 / 启动器设置（`Services/Java/*`, `ThemeManager.cs`, `WindowBackdropService.cs`, `BackdropImageService.cs`, `VsCodeLocator.cs`, `Pages/*SettingsPage.cs`）**：
  - 设置页采用左侧锚点导航（`通用 / 外观 / Java / 下载 / 启动器 / 关于`）与右侧单滚动容器。
  - 通用页接入 `VsCodeLocator`（注册表 / 安装目录 / PATH / where / WindowsApps / 盘符扫描及手动指定）；外观页接入浅色暖奶霜 / 深色烟熏可可 / 跟随系统、亚克力 / 云母 / 纯色 DWM 材质、环境光与 SkiaSharp 预模糊背景图；Java 页支持 5 路扫描、PE 头位数识别与启停管理；启动器页支持默认版本隔离、默认内存、启动后行为、最大并发下载数和退出前确认开关。

---

## 构建与回归检查入口

- `tests/ChocoMochaLauncher.WindowChecks`：默认以纯后台静默模式运行（DWM cloak + 无激活 / 透明扩展样式，不弹窗也不抢焦点；如需桌面可视化调试可传 `--visible` 或设 `CML_WINDOWCHECK_VISIBLE=1`），覆盖原生窗口帧与最小轨迹尺寸、主题/材质 Matrix 切换、共享控件模板、设置页 6 分区 1024/1280 几何与长路径边界、账户与启动日志页、实例资源虚拟化与滚动条缩略块渲染、下载中心 3.2–3.5 回归等。
- `tests/ChocoMochaLauncher.MetadataChecks`：`Program.cs` 与 `HmclLaunchCoreChecks.cs` 覆盖版本元数据解析、继承链、HMCL 启动核心（含真实 JVM E2E）、Forge/NeoForge/OptiFine 安装与 `Config.class` 校验、Java 发现与选择、VS Code 定位、启动器设置、持久化 Range 下载队列、实例资源管理、旧版迁移、CurseForge 镜像/分段下载及 WebP/PNG/JPEG 图像缓存。

---

## 关键代码入口

- `App.xaml` / `Styles/ChocoControls.xaml` / `Controls/*`：主题 token、控件模板、`Type`、`StyleKeys`、`Spacing`、`Badges`、`ChocoBanner`、`ChocoIconButton`、`ChocoSegmentedTabs`、`ScrollFactories`、`InstanceIconAssets`。
- `MainWindow.xaml` / `MainWindow.xaml.cs`：窗口壳层、原生边框消息钩子（`WM_GETMINMAXINFO`）、页面导航调度。
- `Dialogs/DialogShell.cs`：统一无边框弹窗外壳（`CreateChocoDialogShell`）、确认框、输入框、删除进回收站确认与右上/右下 Toast 提示。
- `Pages/*.cs`：各功能页与设置分区构建器（`HomePage`、`InstancesPage`、`InstanceRows`、`InstanceDetailsPage`、`InstanceResourcesPage`、`DownloadsPage`、`GameVersionInstallPage`、`CommunityDownloadPage`、`DownloadTasksPage`、`AccountsPage`、`GameLaunchPage`、`SettingsPage`、`GeneralSettingsPage`、`AppearanceSettingsPage`、`JavaSettingsPage`、`LauncherSettingsPage`、`PageVisualHelpers`）。
- `Services/Launch/*`：HMCL 启动核心（`GameLaunchService`、`HmclDefaultLauncher`、`HmclCommandBuilder`、`HmclCompletionService`、`HmclJavaResolver`、`HmclCrashAnalyzer`、`HmclGameComponentAnalyzer`、`HmclManifestModels`、`HmclManifestNormalizer`、`HmclVersionNumber`）。
- `Services/Java/*`：`JavaManager`、`JavaSelector`、`PeHeaderParser`、`PeHeaderReader`、`Scanners`。
- `Services/*`：`LauncherPaths`、`SettingsStore`、`InstanceCatalog`、`InstanceScanner`、`InstanceSorting`、`InstanceResourceManager`、`JsonInstanceLibraryStore`、`LegacyDataMigrator`、`AccountManager`、`ThemeManager`、`WindowBackdropService`、`BackdropImageService`、`VsCodeLocator`、`DownloadEndpoints`、`DownloadTransport`、`DownloadQueue`、`DownloadSettingsStore`、`VersionCatalog`、`VersionMetadataParser`、`GameInstallService`、`LoaderInstallService`、`ModpackInstaller`、`ModrinthCatalog`、`CurseForgeCatalog`、`CommunitySearchService`、`CommunityResourceService`、`CommunityCategoryCatalog`、`CommunityImageService`。

---

## 当前限制与后续建议

1. **未接入能力**：AI 助手真实模型后端（当前 `AI/*` 为离线占位）；`PreLaunchCommand` 任意外部命令执行（安全策略有意拦截并记录提示）；Mod 自动更新检查。
2. **前端规范技术债务**：
   - `Pages/AppearanceSettingsPage.cs` 当前 804 行，后续可拆分预览/辅助方法以符合单文件 ≤ 600 行约束。
   - 多个页面仍直接赋值 `PageHost.Content = ...`，尚未统一收口到独立 `NavigationService`；部分页面仍残留非 4 倍数 `Thickness` 或局部 `Height = 36/38`。
3. **九枚等轴方块 PNG**：`Assets/Blocks/README.md` 已注明五枚加载器 PNG 源于外部提取，公开发布前需由项目所有者确认许可范围或替换原创素材。

---

## 基线数字（2026-12-14 整理记录）

| 指标 | 当前值 | 目标 |
| --- | --- | --- |
| `MainWindow.xaml.cs` 行数 | **443**（原基线 4403） | 保持不回涨 |
| `Dialogs/DialogShell.cs` 行数 | **249** | ≤ 600 |
| `Pages/*.cs` 单文件行数 | 16 个文件 ≤ 595；`AppearanceSettingsPage.cs` **804** | 全部 ≤ 600 |
| `FontSize = ` 出现位置 | 仅 `Controls/Type.cs` | 仅 `Controls/Type.cs` |
| `DisplayMemberPath` 出现次数 | **0** | 0 |
| `new ScrollViewer` 出现位置 | 仅 `Controls/ScrollFactories.cs` | 仅 `Controls/ScrollFactories.cs` |
| 回归检查 | `WindowChecks` / `MetadataChecks` PASS | 每轮修改必过 |

## 非官方声明

本产品为非官方第三方启动器，与 Mojang Studios 及 Microsoft 无关联。

`NOT AN OFFICIAL MINECRAFT PRODUCT. NOT APPROVED BY OR ASSOCIATED WITH MOJANG OR MICROSOFT.`
