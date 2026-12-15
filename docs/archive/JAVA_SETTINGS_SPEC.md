# Choco Minecraft Launcher · Java 运行时管理 4.0 设计规范

> 本文件是「设置 → Java」一整块的施工图，同时定义全局 / 实例两级 Java 选择与自动选择算法。
> 交互与数据模型对齐 PCL2（Plain Craft Launcher 2 CE）的 `PageSetupJava` + `ModJava` + `PCL.Core/Minecraft/Java/*`，但视觉、文案、控件、配置格式全部换成 Choco 自己的。

| 项目 | 内容 |
| --- | --- |
| 文档版本 | 4.0 |
| 文档性质 | 功能 + 界面 + 数据 + 算法施工图，可直接交给实现 AI |
| 优先级 | 与既有文档冲突时，本文件在「Java 运行时发现 / 选择 / 启动参数」范围内优先；视觉 token 仍以 `UI_DESIGN_SPEC.md` 第 3 章为准，下载传输仍以 `DOWNLOAD_INSTALL_SPEC.md` §13 为准 |
| 覆盖范围 | `UI_DESIGN_SPEC.md` §7.9「Java 与内存」一节的下拉式描述被本文件替换 |
| 参考来源 | PCL2 CE 源码（本地 `/tmp/PCL-CE-src`）：`Plain Craft Launcher 2/Pages/PageSetup/PageSetupJava.xaml(.cs)`、`Modules/Minecraft/ModJava.cs`、`PCL.Core/Minecraft/Java/{JavaManager,JavaService,JavaEntry,JavaInstallation,JavaBrandType,JavaSource,JavaConsts}.cs`、`Java/Parser/PeHeaderParser.cs`、`Java/Scanner/*.cs`、`Java/UserPreference/*.cs` |

---

## 0. 为什么需要这块

现在 Choco 的 Java 相关代码只有三处零散逻辑，互相不认识：

| 位置 | 现状 | 问题 |
| --- | --- | --- |
| `GameInstallService.EnsureJavaAvailable` | 只试 `JAVA_HOME\bin\java.exe` 和 PATH 上的 `java.exe`，用正则从 `-version` 输出猜主版本 | 找不到用户装在 `D:\Java\jdk-17` 的运行时；每次安装都 `Process.Start` 一次，慢且会闪黑窗 |
| `LoaderInstallService.FindJavaExecutable` | 再写了一遍 `JAVA_HOME` → PATH 的查找 | 与上一处重复，且用的是 PATH 上任意 `java`，可能和游戏要的版本不匹配 |
| 实例设置 `JavaMode` / `JavaVersionRange` / `JavaPath` | 有字段、有下拉，但**没有任何服务读取**（`JavaPath` 只存在 `library.json`） | 下拉里全是凭空的「自动 / 指定版本 / 实例自带 / 指定路径」，选完什么也不会发生 |

4.0 要做的事：**一个 Java 管理器服务** + **设置页的 Java 列表页** + **实例设置里真正生效的 Java 选择** + **安装 / 启动 / processor 三处统一取 Java**。

---

## 1. 术语与分层

| 层 | 职责 | 不做什么 |
| --- | --- | --- |
| `IJavaScanner`（多实现） | 从一个来源（注册表、默认目录、PATH、Microsoft Store、`where`）收集 `java.exe` 路径 | 不解析版本、不去重、不判断可用 |
| `IJavaParser` | 由 `java.exe` 路径解析出 `JavaInstallation`（版本、发行商、位数、JRE/JDK） | 不碰配置、不写盘 |
| `JavaManager` | 持有全部 `JavaEntry`、去重、启用状态、排序、持久化、可用性检查 | 不知道 UI |
| `JavaSelector` | 「给定版本范围 → 返回一个 Java」的纯决策逻辑，含实例偏好 → 全局 → 自动三级回退 | 不启动进程 |
| `SettingsPage`（Java 分区） | 列表、添加、启用/禁用、详细信息、打开目录、扫描 | 不写选择算法 |

所有服务通过 `App` 的 DI 属性暴露，与现有 `InstanceCatalog` / `DownloadTransport` 同级。

---

## 2. 数据模型

### 2.1 `JavaInstallation`（值对象，不可变）

```csharp
public sealed record JavaInstallation(
    string JavaFolder,          // java.exe 所在目录
    Version Version,            // 来自 FileVersionInfo.FileVersion
    JavaBrand Brand,
    MachineArchitecture Architecture,
    bool Is64Bit,
    bool IsJre)
{
    public string JavaExePath => Path.Combine(JavaFolder, "java.exe");
    public string? JavawExePath => File.Exists(Path.Combine(JavaFolder, "javaw.exe")) ? ... : null;
    public int MajorVersion => Version.Major == 1 ? Version.Minor : Version.Major;   // 1.8.0 → 8
    public bool IsStillAvailable => File.Exists(JavaExePath);
    public string DisplayName => $"{(IsJre ? "JRE" : "JDK")} {MajorVersion}";
    public string DisplayDetail => $"{DisplayName} · {Brand} · {(Is64Bit ? "64 Bit" : "32 Bit")} · {JavaFolder}";
}
```

规则：

- **`Version` 一律来自 `FileVersionInfo.GetVersionInfo(javaExe).FileVersion`**，不执行 `java -version`。PCL2 这么做的原因有三个：不闪窗、可在扫描阶段批量解析、多语言/多发行版输出格式不一致。
- `MajorVersion` 必须做 `1.x` → `x` 归一化，Java 8 的 manifest 是 `1.8.0_412`。
- `IsJre = !File.Exists(<JavaFolder>\javac.exe)`。
- `IsStillAvailable` 是**每次现查文件**，不是缓存字段。列表刷新时才用它过滤。

### 2.2 `JavaEntry`（可变包装）

```csharp
public sealed class JavaEntry
{
    public required JavaInstallation Installation { get; init; }
    public bool IsEnabled { get; set; } = true;
    public JavaSource Source { get; set; } = JavaSource.AutoScanned;
    public override string ToString() => $"{(IsEnabled ? "[✓]" : "[ ]")} {Installation.DisplayDetail}";
}
```

`ToString()` 是强制要求：`UI_DESIGN_SPEC` §6.16 规定下拉只能用 `ItemTemplate`，但记录型选项必须有 `ToString()` 兜底，否则日志与自动化断言里全是类型名。

### 2.3 枚举

```csharp
public enum JavaBrand { EclipseTemurin, Liberica, Zulu, Corretto, Microsoft, IBMSemeru,
                        Oracle, Dragonwell, TencentKona, OpenJDK, GraalVmCommunity, JetBrains, Unknown }
public enum JavaSource { AutoScanned, AutoInstalled, ManualAdded }
public enum MachineArchitecture { X86, X64, Arm64, Unknown }
```

### 2.4 配置归属（两级，与 PCL2 一致）

| 配置 | 位置 | 类型 | 说明 |
| --- | --- | --- | --- |
| 全局选中的 Java | `settings.json` → `java.selectedPath` | `string`，空 = 自动 | 对应 PCL2 `Config.Launch.SelectedJava` |
| Java 列表 | `settings.json` → `java.entries[]` | `[{ path, enabled, source }]` | 对应 PCL2 `States.Game.JavaList`；只存路径与状态，**不存解析结果** |
| 扫描缓存版本 | `settings.json` → `java.listVersion` | `int` | 对应 PCL2 `CacheJavaListVersion`，升级解析逻辑时递增以强制重扫 |
| 实例 Java 偏好 | `library.json` → `instances[key].settings.javaPreference` | 多态 JSON | 见 §2.5 |

`settings.json` 现状是 `{ "schemaVersion": 1, "download": {…} }`，4.0 追加同级 `java` 段，**`schemaVersion` 升到 2**，读取时缺 `java` 段即按默认值补齐，写回时保留未知字段（PCL2 的 `settings.json` 也允许未知键）。

### 2.5 实例 Java 偏好（多态）

PCL2 用 `System.Text.Json` 的多态序列化（`kind` 判别字段），Choco 采用同样结构，但字段名用 Choco 风格：

```jsonc
// 跟随全局（默认）
{ "kind": "global" }
// 自动选择（按实例需要的版本区间挑）
{ "kind": "auto" }
// 指定这个已登记的 Java
{ "kind": "exist", "path": "D:\\Java\\jdk-17\\bin\\java.exe" }
// 使用启动器目录下的相对路径（便携分发用）
{ "kind": "relative", "relativePath": "jre\\bin\\java.exe" }
```

落地形式：`InstanceSettings.JavaPreference` 为抽象 record + `[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]`，`Kind` 取值固定 `global` / `auto` / `exist` / `relative`。

**兼容旧数据**：现有 `JavaMode` + `JavaVersionRange` + `JavaPath` 三个字段迁移规则：

| 旧值 | 新值 |
| --- | --- |
| `JavaMode.Auto` | `{ kind: "auto" }` |
| `JavaMode.VersionRange` | `{ kind: "auto", "versionRange": "[17,25)" }`（`versionRange` 为 `auto` 的额外约束） |
| `JavaMode.InstanceBundled` | `{ kind: "relative", relativePath: "jre\\bin\\java.exe" }` |
| `JavaMode.CustomPath` + `JavaPath` | `{ kind: "exist", path: JavaPath }` |

迁移在 `JsonInstanceLibraryStore.Normalize` 里做一次，写完即清空旧字段（但读时仍认旧字段，防止旧版本回退）。解析出的 `exist` 路径若不是绝对路径、或 `relative` 解析后不在 `<CML>` 目录内，**静默降级为 `global`**（PCL2 `GetInstanceJavaPreference` 的做法，防配置被手动改坏后崩溃）。

### 2.6 磁盘布局

- **不新建目录**：Java 列表与选择存在已有的 `CMLConfig\settings.json`，不额外开 `java.json`。
- 自动下载的 Java 落到 `<CML>\runtime\<component>\`（例如 `<CML>\runtime\java-runtime-delta`），与 `versions` / `assets` / `libraries` 同级，符合 3.5 的便携根约定；`<CML>\runtime` 由 `LauncherPaths.EnsureDirectories()` 创建并在 `LauncherPaths` 增加 `RuntimeDirectory` 属性。
- **禁止**把 Java 下到 `%APPDATA%\.minecraft\runtime`（PCL2 的做法），因为 Choco 是便携启动器，3.5 已把全部状态收敛到 `<CML>`。

---

## 3. 扫描（对齐 PCL2 五个 Scanner）

`JavaManager.ScanJavaAsync(force)` 并行跑全部 `IJavaScanner`，收集路径 → 规范化 → 排除 → 解析 → 合并。**顺序与 PCL2 `JavaService` 的注册顺序一致**：

| # | Scanner | 规则（照抄 PCL2 的判定，换成 Choco 路径） |
| --- | --- | --- |
| 1 | `RegistryJavaScanner` | `HKLM\SOFTWARE\JavaSoft\Java Development Kit`、`Java Runtime Environment`、`WOW6432Node` 同名键 + `SOFTWARE\Azul Systems\Zulu`、`SOFTWARE\BellSoft\Liberica`；读 `JavaHome` / `InstallationPath`，拼 `bin\java.exe`，存在才收 |
| 2 | `DefaultPathsScanner` | 广度优先，**最大深度 6**。根目录：`%APPDATA%\.minecraft\runtime`、`%LOCALAPPDATA%`、`%USERPROFILE%`、`<CML>`、`<CML>\runtime`、每个就绪固定磁盘的 `Program Files` / `Program Files (x86)`、以及磁盘根目录下名字命中 `MostPossibleKeywords` 的文件夹（这套规则正好能找到 `D:\Java`、`<custom-java-dir>` 这类） |
| 3 | `PathEnvironmentScanner` | `PATH` 每一项拼 `java.exe` |
| 4 | `MicrosoftStoreJavaScanner` | `%LOCALAPPDATA%\Packages\Microsoft.4297127D64EC6_8wekyb3d8bbwe\LocalCache\Local\runtime\<java-runtime*>\<arch>\<version>\bin\java.exe` |
| 5 | `WhereCommandScanner` | `where java`（`ProcessStartInfo` + `CreateNoWindow`），逐行 `File.Exists` |

关键词常量（`JavaConsts`，PCL2 原样搬）：

```
ExcludeFolderNames = ["javapath", "java8path", "common files", "netease"]
MostPossibleKeywords = ["java","jdk","jre","dragonwell","azul","zulu","oracle","open","amazon","corretto",
                        "eclipse","temurin","hotspot","semeru","kona","bellsoft"]
PossibleKeywords = ["environment","env","runtime","x86_64","amd64","arm64","x64","pcl","hmcl","baka","minecraft"]
AllKeywords = PossibleKeywords + MostPossibleKeywords
```

`DefaultPathsScanner` 的深入规则：

- 命中 `ExcludeFolderNames` → 立刻停止深入；
- 命中 `AllKeywords` → 深入；
- 否则看**是否像版本号目录**：长度 ≤ 20，且只由数字和 `.` `_` `-` 组成并至少一个数字 → 深入。

路径规范化与去重：

- `Path.GetFullPath` + 去尾部 `\`，`OrdinalIgnoreCase` 字典去重（Windows 大小写不敏感）。
- 路径任一段命中 `ExcludeFolderNames` → 整条丢弃。
- 所有 Scanner 抛出的异常必须吞掉并写日志，**不能因为一个 `UnauthorizedAccessException` 让整个扫描失败**（默认路径 BFS 会撞到无数系统目录）。

限流：`SemaphoreSlim(1,1)` + `_lastScanTime`，非强制扫描时 **13 秒内不重复扫**（PCL2 `_MinScanInterval = 13s`）；`WaitAsync(7s)` 拿不到锁直接返回，避免 UI 卡住。

默认启用判定（`ShouldEnableByDefault`）：

```
libDir = <JavaFolder 的父目录>\lib
isUsable = (!IsJre && File.Exists(libDir\jvm.lib)) || (IsJre && File.Exists(libDir\rt.jar))
默认禁用 ⇔ (IsJre && MajorVersion > 8) || (Is64Bit != 操作系统是64位) || !isUsable
```

含义：Java 9+ 的 JRE 包、位数与系统不匹配的、缺 `jvm.lib`/`rt.jar` 的（典型是被删过文件的残留 JDK）默认不启用，但仍然列出来，让用户可以手动开。

---

## 4. 解析（`PeHeaderParser`）

逐项照 PCL2 做：

1. `FileVersionInfo.GetVersionInfo(javaExePath)`；取不到 → 解析失败，该路径不进列表（打 Trace 日志，不报错弹窗）。
2. `Version.Parse(FileVersion)`，失败按 `0.0.0.0`。
3. 发行商判定：先取 `CompanyName`，为空依次退 `FileDescription`、`ProductName`。**`CompanyName` 含 `Oracle` 或等于 `N/A` 时**：`FileDescription` 或 `ProductName` 含 `Java(TM)` → `Oracle`，否则 → `OpenJDK`（这是 PCL2 解决 Oracle 与 OpenJDK 混淆的补丁，必抄）。最后在品牌映射表里做 `Contains` 匹配：

```
Eclipse|Temurin → EclipseTemurin     Bellsoft → Liberica      Microsoft → Microsoft
Amazon → Corretto                    Azul → Zulu              IBM → IBMSemeru
Oracle → Oracle                      Tencent → TencentKona    OpenJDK → OpenJDK
Alibaba → Dragonwell                 GraalVM → GraalVmCommunity  JetBrains → JetBrains
无命中 → Unknown
```

4. 架构：读 PE 头 `Machine` 字段判 `X86` / `X64` / `Arm64`，`Is64Bit` 由 `Machine` 决定，**不用** `Environment.Is64BitProcess`。
5. `IsJre = !File.Exists(<JavaFolder>\javac.exe)`。

`PeHeaderReader` 是新写的轻量实现：读 DOS 头 `e_lfanew` → PE 签名 → `IMAGE_FILE_HEADER.Machine`（`0x8664`=x64、`0x014c`=x86、`0xAA64`=arm64）。只用 `FileStream` 读前 4 KiB，不引第三方库。

---

## 5. 选择算法（`JavaSelector`，对齐 `ModJava.JavaSelect`）

签名：

```csharp
JavaSelectionResult Select(
    Version? minVersion,                 // 含边界
    Version? maxVersion,                 // 含边界
    IReadOnlySet<int>? compatibleMajors, // 可接受的规范化主版本集合
    InstanceSettings? instance,          // 当前实例（可空）
    bool enforceVersionRange);           // 严格模式下越界即忽略该候选
```

三级回退，**顺序与 PCL2 完全一致**：

### 5.1 优先级 1：实例偏好

- `exist( path )`：`AddOrGet(path)`；存在且 `IsEnabled` → 返回它。版本越界时**只提示不拒绝**（除非 `enforceVersionRange`）。
- `relative( relativePath )`：解析为绝对路径，必须落在 `<CML>` 内，否则警告并继续往下走。
- `global` / `auto` / 空 → 不返回，继续优先级 2。

### 5.2 优先级 2：全局选中的 Java

`settings.json → java.selectedPath` 非空 → `AddOrGet` 拿 entry；`IsEnabled` 且版本合适 → 返回；若 `enforceVersionRange` 且不合适 → 记录日志并落到优先级 3。

### 5.3 优先级 3：自动搜索

```
候选 = 所有 entry
       .Where(e => e.Installation.IsStillAvailable && e.IsEnabled && 版本在 [min,max])
       .Where(e => compatibleMajors is null || compatibleMajors.Contains(e.MajorVersion))
       .OrderBy(MajorVersion)            // 1. 先保证大版本对
       .ThenBy(IsJre)                    // 2. JDK 优先于 JRE
       .ThenBy(Brand)                    // 3. 发行版枚举顺序即偏好顺序
       .ThenByDescending(Version)        // 4. 同发行版取小版本更高者
```

- 若候选为空 → 触发一次 `ScanJavaAsync()` 后重算一次；仍空 → 返回 `null`。
- 返回 `null` 时调用方必须给出可操作提示：「没有可用的 Java。请在 设置 → Java 中添加，或让 Choco 自动下载。」（对齐 PCL2 `Minecraft.Launch.Error.NoJava` 口径）
- 版本比较前统一 `NormalizeVersion`（`1.8.0` → `8.0.0`），范围判定为**闭区间**。
- 每个决策分支都要写 `[Java]` 前缀日志（PCL2 每个 return 前都有 `ModBase.Log`），日志进 `CMLConfig\logs\downloads.log` 或独立 `launch.log`。

### 5.4 版本需求来源（本轮只需实现读取，不实现启动）

| 场景 | min / max | 来源 |
| --- | --- | --- |
| 原版安装前置检查 | `majorVersion` 精确主版本 | 版本 JSON 的 `javaVersion.majorVersion`；现有 `GameInstallService` 已解析，改为调 `JavaSelector` |
| Forge / NeoForge processor | 无下限，上限 = 当前 | 沿用 `LoaderInstallService` 的 `FindJavaExecutable()` → 换成 `JavaSelector.Select(null, null, null, instance, false)` |
| 游戏启动（后续） | 版本 JSON + 加载器兼容矩阵 | 4.1 规范再定 |

已知兼容矩阵（写进代码常量，注释引用来源）：Minecraft ≤ 1.16.5 需要 Java 8；1.17–1.18.1 需要 Java 16；1.18.2 需要 Java 17；1.19.x 若用 Forge 需要 Java 17 到 1.19.4 为止；1.20.5+ 需要 Java 21。**这些只是兜底，优先用版本 JSON 自带的 `javaVersion`。**

---

## 6. 界面规范：设置 → Java

### 6.1 页面骨架（强制：左右两栏锚点导航）

设置页从「单个长滚动页」改为**左侧锚点导航 + 右侧内容**（`UI_DESIGN_SPEC` §7.9 原设计）。**本轮必须落地导航壳，不允许继续用长滚动页堆卡片。**

```
┌──────────────┬──────────────────────────────────────────────┐
│ 设置          │  Java                                        │
│              │  已发现 6 个 Java · 5 个已启用 · 全局：自动选择 │
│  通用         │  ┌────────────────────────────────────────┐  │
│  外观         │  │ ○ 自动选择                              │  │
│ ▌ Java        │  │ ● JDK 17  Temurin · 64 Bit   ⓘ 📂 ⊖ ✕ │  │
│  下载         │  │ ○ JDK 8   Zulu · 64 Bit      ⓘ 📂 ⊖ ✕ │  │
│  启动器       │  └────────────────────────────────────────┘  │
│  关于         │                                              │
└──────────────┴──────────────────────────────────────────────┘
```

锚点固定 6 项，顺序不可变：`通用 / 外观 / Java / 下载 / 启动器 / 关于`。

**现有设置内容的重新归属**（当前 `BuildSettingsPage` 里的 4 个区块必须拆开，不能整块塞进某一项）：

| 现有区块 | 新归属 |
| --- | --- |
| 下载与来源卡（3 个源策略 + CurseForge Key + 文件名格式 + 脚注） | **下载** |
| 关于 Choco 卡（Logo / 产品名 / 版本） | **关于** |
| 当前原型状态（7 行 `StatusRow`） | **关于** |
| 声明（非官方产品 `InfoCard`） | **关于** |
| （新增）Java 摘要卡 + Java 列表卡 | **Java** |

`通用`、`外观`、`启动器` 本轮为占位分区：显示 `InfoCard("还没有可调项", "这一分区会在后续版本提供。", "BrushCream200")`，**不允许**把未实现的开关做成假 UI。

### 6.1.1 左侧导航规范

| 属性 | 值 |
| --- | --- |
| 宽度 | 200px 固定（窗口 < 1100px 时 168px） |
| 位置 | 粘性，随内容区一起滚动时保持不动 |
| 容器 | `StackPanel`，`Margin = (0, 4, 0, 0)`，不画卡片边框，直接坐在页面奶油底上 |
| 导航项 | 高 36px，圆角 10，左内边距 12，字号 14/500 |
| 默认态 | 背景透明，文字 `BrushCocoa600` |
| 悬停态 | 背景 `BrushCream200`，文字 `BrushCocoa700`，120ms |
| 选中态 | 背景 `BrushOrange100`，文字 `BrushOrange700`，左侧 3px `BrushOrange500` 竖条（与 2.1 实例卡片 hover 语言一致） |
| 命中 | 整行可点：`Border` 带非空 `Background`、`Focusable = true`、`Cursor = Hand`，Tab + Enter/Space 与点击等价（§6.16） |
| 分隔 | 无分割线、无图标（设置项语义自明，加图标反而与侧边栏抢视觉） |

右侧内容区：

- 与左侧间距 32px，右侧沿用页面 32px 内边距。
- 只有**一个** `ScrollViewer`（`ChocoPageScrollViewer`，像素滚动、48px 滚轮），切换锚点时滚回顶部。
- 滚动位置**不跨分区记忆**（切走再切回从头显示）；从「实例详情 → 设置」返回时恢复原分区与原滚动位置，复用 3.1 的 `PageReturnState` 快照机制，新增 `SettingsSection` 字段。

### 6.1.2 实现方式

- 新增字段 `_settingsSection`（枚举 `SettingsSection { General, Appearance, Java, Download, Launcher, About }`，默认 `Java`，因为本轮只有它与下载有真实内容）。默认值挂到第一次进入设置页时的最近使用分区：写入 `settings.json → ui.lastSettingsSection`，读不到时用 `Java`。
- `BuildSettingsPage()` 拆成 `BuildSettingsPage()`（外壳：`Grid` 两列 + 导航 + 内容宿主）+ 6 个 `Build…SettingsSection()`（各自返回该分区的 `StackPanel`）。
- 导航点击：更新 `_settingsSection` → 重设导航项样式 → 只重建右侧内容宿主 → 滚动归零 → 异步保存 `lastSettingsSection`。
- `BuildDownloadsSettingsSection()` 直接搬运现有「下载与来源」代码，**逻辑与按钮不变**，只换容器；`BuildAboutSettingsSection()` 合并原「关于 Choco + 当前原型状态 + 声明」三块，中间用 24px 间距分隔。

Java 分区结构（自上而下）：

1. 分区标题行：`Java` + 右侧两个操作按钮 **「扫描」**（`SecondaryButton`，带旋转图标语义）与 **「添加」**（`PrimaryButton`）。
2. 摘要卡：`已发现 6 个 Java · 5 个已启用 · 全局：自动选择`，右侧显示 `自动选择` 当前会选中哪个（`JDK 17 · Eclipse Temurin`），鼠标悬停出 Tooltip 说明原因（`按主版本 17 自动匹配`）。
3. 列表卡（`CardBorder`，垂直内边距 8）：`自动选择` 单选行 + 每个 Java 一行。
4. 底部说明：「Choco 不会修改系统 Java。禁用只会让它不参与自动选择。」

### 6.2 「自动选择」行

| 属性 | 值 |
| --- | --- |
| 高度 | 56px（`UI_DESIGN_SPEC` §6.8 普通行高） |
| 控件 | `RadioButton`（`ChocoRadioButton` 样式），左侧 18px 图标槽放「咖啡杯」类语义的 `Path` 图形 |
| 标题 | `自动选择` 14/600 `BrushTextPrimary` |
| 说明 | `根据游戏需要自动挑选合适的 Java` 11/400 `BrushTextSecondary` |
| 行为 | 选中 → `java.selectedPath = ""`，Toast「已改为自动选择」 |

### 6.3 Java 行

| 属性 | 值 |
| --- | --- |
| 高度 | 64px（信息比资源行多一行，取列表行 56 与资源行 64 之间偏宽的一档） |
| 布局 | `Grid`：`Auto(单选)` `Auto(参数列 24)` `*(标题块)` `Auto(操作)` |
| 单选 | `RadioButton`，选中态即「全局使用的 Java」 |
| 标题 | `JDK 17` 14/600；禁用态整行标题加删除线（`TextDecorations.Strikethrough`）并转 `BrushCocoa300`，与 PCL2 一致 |
| 副标题 | `Eclipse Temurin · 17.0.9 · 64 Bit` 11/400 `BrushTextSecondary`，超宽省略号 |
| 路径 | `D:\Java\jdk-17` 11/400 `BrushTextTertiary`，等宽字体，超宽省略号 + Tooltip 全文 |
| 徽章 | 右侧两个 `CompactBadge`：来源（`手动添加` `BrushOrange100` / `自动扫描` `BrushCream200` / `自动下载` `BrushCream200`）；已全局选中时再一个 `使用中` `BrushSuccessSoft` |
| 行背景 | 默认透明；hover `BrushCream50`；选中 `BrushOrange100` 底 + 左侧 3px `BrushOrange500` 竖条（沿用 2.1 的 hover 语言） |
| 命中 | 整行可点选中（外围 `Border` 带 `Background`，`Focusable=true`，Enter/Space 同点击），行内按钮点击必须 `e.Handled = true` 不冒泡（`UI_DESIGN_SPEC` §6.16） |
| 不可用 | `IsStillAvailable == false` → 整行降透明度 0.5、单选禁用、Tooltip「此 Java 不可用，请重新扫描」，操作只剩「移除」 |

行内操作（右侧图标按钮，32×32，`ChocoIconButton` 新建样式）：

| 按钮 | 图标语义 | 行为 |
| --- | --- | --- |
| 详细信息 | ⓘ | 打开 `ChocoMessageDialog`：`类型：JDK / 版本：17.0.9+9 / 架构：AMD64 (64 Bit) / 发行商：Eclipse Temurin / 位置：D:\Java\jdk-17`（PCL2 `Setup.Java.Info.Format` 同款字段） |
| 打开文件夹 | 📂 | `explorer.exe <JavaFolder>`；不可用时提示「此 Java 不可用」并不打开 |
| 启用 / 禁用 | ✓ / ⊖ | 切换 `IsEnabled` 并立刻保存。**保护规则**：若要禁用当前全局选中的 Java → 拒绝并提示「请先取消选择此 Java 作为默认 Java 后再禁用」（PCL2 同款）；若是实例选中的 Java → 同样拒绝。 |
| 移除 | ✕（仅 `ManualAdded` 与 `AutoInstalled`） | 从列表移除，**不删磁盘文件**；若是全局选中项则回落到自动选择 |

### 6.4 「添加」对话框

1. `OpenFileDialog`，`Filter = "Java 程序 (java.exe)|java.exe"`，标题「选择 Java 程序」，`CheckFileExists = true`。
2. 用户选到 `javaw.exe` 或其它文件时，自动尝试同目录的 `java.exe`；都没有则提示「请选择 java.exe」。
3. 已存在（规范化路径相同）→ Toast「这个 Java 已经在列表里了」（PCL2 `AlreadyExists` 口径）。
4. 解析失败 → `ChocoMessageDialog`：「无法解析这个文件的 Java 信息，请确认它是有效的 Java 运行时，或换一个文件夹。」
5. 成功 → `Source = ManualAdded`，`IsEnabled` 走默认判定，列表重排、高亮新行、Toast「已添加 Java」。

### 6.5 「扫描」按钮

- 点击后按钮切「扫描中…」并禁用，行区显示 3 行骨架屏（`UI_DESIGN_SPEC` §6.13）。
- `ScanJavaAsync(force: true)`，完成后 Toast「已发现 N 个 Java（新增 M 个）」。
- 扫描期间不得阻塞 UI 线程：Scanner 全部在线程池执行，解析也一起并行；UI 只收最终列表。
- **首次进入 Java 分区**：若 `java.listVersion < 1` 或列表为空 → 自动扫一次，显示「正在查找本机 Java…」。

### 6.6 空状态

- 无任何 Java：卡片内「还没有找到 Java」+ 说明「请先安装一个 Java 运行时（推荐 Java 17 或 21），装好后点击扫描。」+ 两个按钮「扫描」「添加」。**不提供自动下载入口**（见 §8）。
- 扫描过但仍空：追加一行小字「已检查注册表、PATH、Program Files、用户目录与各磁盘根目录。」

### 6.7 文案（全部中文，遵循 `下载/安装` 口径）

| Key | 文案 |
| --- | --- |
| `java.add` | 添加 |
| `java.add.dialogTitle` | 选择 Java 程序 |
| `java.add.exists` | 这个 Java 已经在列表里了 |
| `java.add.failed` | 未能把 Java 加入列表 |
| `java.add.done` | 已添加 Java |
| `java.scan.done` | 已发现 {0} 个 Java（新增 {1} 个） |
| `java.scan.loading` | 正在查找本机 Java… |
| `java.auto.title` | 自动选择 |
| `java.auto.info` | 根据游戏需要自动挑选合适的 Java |
| `java.row.enable` | 启用此 Java |
| `java.row.disable` | 禁用此 Java |
| `java.row.enableFirst` | 请先启用此 Java，再把它设为默认 Java |
| `java.row.deselectFirst` | 请先取消选择此 Java 作为默认 Java 后再禁用 |
| `java.row.unavailable` | 此 Java 不可用，请重新扫描 |
| `java.row.info` | Java 信息 |
| `java.row.info.format` | 类型：{0}\n版本：{1}\n架构：{2}（{3}）\n发行商：{4}\n位置：{5} |
| `java.empty.title` | 还没有找到 Java |
| `java.empty.info` | 请先安装一个 Java 运行时（推荐 Java 17 或 21），装好后点击扫描。 |
| `java.empty.searched` | 已检查注册表、PATH、Program Files、用户目录与各磁盘根目录。 |
| `java.selector.none` | 没有可用的 Java。请安装 Java 后在 设置 → Java 中添加或点击扫描。 |
| `java.selector.outOfRange` | {0} 指定的 Java（{1}）超出版本要求 [{2}, {3}]，可能导致游戏崩溃。 |

---

## 7. 实例设置里的 Java（对齐 PCL2 `RefreshJavaComboBox`）

实例设置弹窗的「Java 与内存」卡片重做：

**Java 选择下拉（`ComboBox`，`MaxDropDownHeight = 240`）**，选项顺序固定：

| # | 选项 | `Tag` | 说明 |
| --- | --- | --- | --- |
| 0 | `跟随全局设置` | `global` | 显示当前全局解析结果作为 Tooltip |
| 1 | `自动选择合适的 Java` | `auto` | 默认值 |
| 2 | `启动器目录下的 Java` | `relative` | 有有效值 → `启动器目录下的 Java \| JDK 17 · Eclipse Temurin`；无效 → `选择启动器目录下的 Java（当前路径无效）`；选它才弹文件选择框，且必须落在 `<CML>` 内，否则不保存并提示「超出路径允许范围，请选择启动器文件夹或其子文件夹下的文件」 |
| 3… | 每个 `JavaEntry` 一行 | `JavaEntry` | 文本 = `JavaEntry.ToString()` 的短形式（`[✓] JDK 17 · Eclipse Temurin · 64 Bit`），Tooltip = `路径 / 版本 / 来源` |

规则：

- `IsEnabled == false` 的 entry 不出现（PCL2 同样只列可用项）。
- 无任何 Java 时列表只剩一项「未检测到可用的 Java 运行时」，`IsEnabled=false`，且**阻止展开下拉**（PCL2 `ComboArgumentJava_DropDownOpened` 的防展开逻辑），Tooltip 指向设置页。
- 加载异常时列表变一项「列表加载失败，请重试」并禁用展开。
- 选择变更 → 写 `library.json`（多态 JSON）→ 立刻刷新内存推荐值（32 位 Java 上限 1 GiB 的警告依赖它）。
- 旧的「Java 版本范围」文本框保留，但只在 `auto` 时启用，占位 `[17,25)`，留空表示不额外限制。
- 旧的「指定 Java 路径」文本框**删除**，由下拉的 `exist` 项取代。

---

## 8. 自动下载 Java（本轮不做，4.1 展望）

**明确决定：本轮不实现 Java 自动下载。** 设置页不出现「下载 Java」按钮，`JavaDownloadService` 不新建，`<CML>\runtime` 目录本轮不创建。用户需要在系统里自行安装 Java，Choco 只负责**发现、解析、登记、选择**。

空状态与错误提示统一引导用户「先安装 Java，再点击扫描 / 添加」，见 §6.6 与 §6.7 的文案表。

### 8.1 4.1 的实现备忘（已从 PCL2 `ModJava.GetJavaDownloadLoader` 对齐，供后续直接施工）

记录要点，避免将来重复调研：

| 步骤 | 规则 |
| --- | --- |
| 索引 | `https://piston-meta.mojang.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json`；镜像 `https://bmclapi2.bangbang93.com/v1/products/java-runtime/2ec0cc96c44e5a76b9c8b7c39df7210883d12871/all.json` |
| 选择组件 | 取 `windows-x64` / `windows-x86` 节点；先按组件名精确匹配（`java-runtime-delta`），再按 `version.name` 前缀模糊匹配；都没有 → 「Mojang 未提供所需的 Java」 |
| 清单 | 组件的 `manifest.url`（`piston-meta.mojang.com` 域替换为 `bmclapi2.bangbang93.com`）→ `files[*].downloads.raw` 的 `url` / `sha1` / `size`；`piston-data.mojang.com` 同样替换 |
| 跳过 | PCL2 记录的 3 个重复哈希：`12976a6c2b227cbac58969c1455444596c894656`、`c80e4bab46e34d02826eab226a4441d0970f2aba`、`84d2102ad171863db04e7ee22a259d1f6c5de4a5` |
| 落点 | `<CML>\runtime\<组件名>`（不学 PCL2 放 `%APPDATA%\.minecraft\runtime`，Choco 是便携启动器） |
| 校验 | 复用 `DownloadTransport.DownloadFileAsync`（`.part` + sha1 + 尺寸），已存在且校验通过则跳过 |
| 回滚 | 失败或取消时**删除整个本次目标目录**，否则会留下「`java.exe` 能跑但缺文件」的假可用运行时 |
| 完成 | `ScanJavaAsync()` 后把新 entry 标 `Source = AutoInstalled` 并默认启用 |
| UI | 走全局 `DownloadQueue`（任务标题「下载 Java 17」），复用下载任务页，不在设置页再造进度条 |

### 8.2 4.1 才需要补的东西

- `JavaSource.AutoInstalled` 的移除语义（删除 `<CML>\runtime` 下对应目录）。
- 启动前置检查失败时的「是否自动下载？」确认弹窗（PCL2 `Minecraft.Launch.Java.AutoDownload.*` 口径）。
- `LauncherPaths.RuntimeDirectory` 与 `EnsureDirectories` 的创建时机。


## 9. 代码落点

| 文件 | 内容 |
| --- | --- |
| `Models/JavaModels.cs`（新） | `JavaInstallation` / `JavaEntry` / `JavaBrand` / `JavaSource` / `MachineArchitecture` / `JavaScanResult`；`SettingsSection` 枚举也放这里 |
| `Models/JavaPreference.cs`（新） | 多态 preference + 旧字段迁移 |
| `Services/SettingsStore.cs`（新，可选重构） | 见上一行备注，统管 `download` + `java` + `ui.lastSettingsSection` |
| `Services/Java/IJavaScanner.cs`、`Services/Java/IJavaParser.cs`（新） | 接口 |
| `Services/Java/Scanners/*.cs`（新） | 5 个 scanner，逐个对应 PCL2 |
| `Services/Java/PeHeaderParser.cs`、`PeHeaderReader.cs`（新） | 解析与 PE 头读取 |
| `Services/Java/JavaManager.cs`（新） | 列表、去重、启用、持久化、限流扫描、排序 |
| `Services/Java/JavaSelector.cs`（新） | §5 的三级选择算法 |
| `Services/JavaSettingsStore.cs`（新）或并入 `DownloadSettingsStore` | `settings.json` 的 `java` 段读写；**推荐新建 `SettingsStore` 统管 `download` + `java` 两段**，`DownloadSettingsStore` 变成它的薄封装，避免两个 store 抢同一个文件 |
| `Services/LauncherPaths.cs` | 本轮不改路径（自动下载延后到 4.1 才需要 `RuntimeDirectory`） |
| `Services/GameInstallService.cs` | `EnsureJavaAvailable` 改为 `_javaSelector.Select(required, required, null, null, true)`；删除私有正则解析 |
| `Services/LoaderInstallService.cs` | `FindJavaExecutable` 删除，改调 `_javaSelector` |
| `App.xaml.cs` | 注册 `JavaManager` / `JavaSelector`，启动时异步 `ScanJavaAsync()`（不阻塞窗口显示） |
| `MainWindow.xaml.cs` | `BuildSettingsPage` 拆成外壳 + 6 个分区构建方法（§6.1.2），新增 `BuildJavaSettingsSection`；实例设置 Java 下拉重写；`JavaMode` 相关 UI 迁移到新 preference 模型 |
| `Styles/ChocoControls.xaml` | 新增 `ChocoRadioButton`（若缺）、`ChocoIconButton`（32×32 图标按钮，hover 底 `BrushCream200`） |
| `Models/SettingOptions.cs` | `SettingOptions.Java` 改为由 `JavaSelector` 动态生成，静态列表删除 |

---

## 10. 验收

### 10.1 `MetadataChecks`（新增，全部本地 fixture，不联网）

用临时目录伪造若干 `java.exe`（复制同一个真实 `java.exe` 或用最小 PE 文件 + 已知 `FileVersionInfo` 不可控时改用可注入的 `IJavaParser` 假实现）：

1. `NormalizeVersion`：`1.8.0` → `8.0.0`，`17.0.9` 不变。
2. 排序：`{8, 17, 21, 17.0.2}` → `8 → 17 → 17.0.2 → 21`；同版本 JDK 在 JRE 前。
3. 选择：范围 `[17,25)` 且候选 `{8, 17, 21}` → 17；`compatibleMajors={8}` → 8；全部越界 → `null`。
4. 实例 `exist` 指向禁用项 → 落到全局；全局为空 → 落到自动；实例 `relative` 指向 `<CML>` 外 → 降级 `global`。
5. `ShouldEnableByDefault`：JRE 11 → 禁用；32 位 Java 在 64 位系统 → 禁用；缺 `jvm.lib` 的 JDK → 禁用。
6. 旧字段迁移：4 种 `JavaMode` 各一个用例，含 `CustomPath` 指向相对路径 → 降级 `global`。
7. `settings.json` 读写：缺 `java` 段不抛异常并补齐默认；未知键被保留。
8. `ExcludeFolderNames`：路径含 `javapath` 被丢弃。
9. 版本号目录判定：`17.0.9` / `jdk-17` 深入，`downloads` 不深入。

### 10.2 `WindowChecks`（新增）

1. 设置页为左右两栏：左侧存在 6 个导航项且文本依次为 `通用 / 外观 / Java / 下载 / 启动器 / 关于`；右侧内容宿主只有 1 个 `ScrollViewer`。
2. 点击各导航项：右侧只渲染该分区，`下载` 分区含「文件下载源」行，`关于` 分区含「非官方产品」，`Java` 分区含「自动选择」行 + N 个 Java 行；切换后滚动位置归零。
3. 导航项：高度 36、`Border.Background != null`、`Focusable == true`；选中项背景为 `BrushOrange100`。
4. Java 行：高度 64、`RadioButton`、整行 `Border.Background != null`、`Focusable == true`。
5. 禁用项：标题 `TextDecorations` 含 `Strikethrough`、`RadioButton.IsEnabled == false`。
6. 点击「详细信息」行内按钮不改变当前选中项（事件不冒泡）。
7. 下拉不变量：Java 下拉满足 `ItemTemplate != null && DisplayMemberPath == ""`（沿用 `CheckComboTemplateInvariant`）。
8. 无 Java 时下拉只有 1 项且 `IsEnabled == false`，`DropDownOpened` 后 `IsDropDownOpen == false`。
9. 实例设置选 `exist` 项 → `library.json` 里 `javaPreference.kind == "exist"` 且路径正确。

### 10.3 手工验收

1. 本机装 3 个 Java（8 / 17 / 21），首次进设置 → Java 自动扫出 3 个，`JDK 21` 排最上。
2. 手动添加 `D:\Java\jdk-17\bin\java.exe` → 标「手动添加」，出现在列表。
3. 禁用 JDK 21（当前全局选中）→ 被拒绝并提示；先选「自动选择」再禁用 → 成功，标题变删除线。
4. 装一个 1.20.1 原版（要 Java 17）→ 安装前置检查自动用 JDK 17，不弹黑窗、不报「没有找到 Java」。
5. 实例 A 选 `exist = JDK 8`，实例 B 选「跟随全局」→ 两个实例的解析结果不同，Tooltip 与设置页摘要卡一致。
6. 删掉 `D:\Java\jdk-17` 文件夹 → 重新进设置，该项显示不可用态，可「移除」。
7. 设置页左侧点 `通用` / `外观` / `启动器` → 显示「还没有可调项」占位卡，不出现假开关；刷新后重新进入设置页仍停在上次的分区。
8. 从「实例详情 → 设置」进入再返回 → 回到原实例详情页，不落到首页。

---

## 11. 明确不做（本轮）

1. 不做游戏启动（没有启动核心）。
2. **不做 Java 自动下载**（用户已明确本轮不需要）：不新建 `JavaDownloadService`、不建 `<CML>\runtime`、设置页不出现「下载 Java」按钮；PCL2 的下载实现已整理成 §8.1 备忘，留到 4.1。
3. 不做 macOS / Linux 的 Java 发现（`Program Files` 分支与 PATH 分支写好了但只在 Windows 验收）。
4. 不做 Java 环境变量（`JAVA_HOME`）改写，绝不修改系统配置。
5. 不做实例级 JVM 参数合并（已在 `InstanceSettings.JvmArgs` 里，属于启动核心的范围）。
6. 不复用 PCL2 的任何代码、XAML、图标、文案；只对齐**行为与数据结构**。PCL 的本地副本仅作阅读参考，不进入仓库。
7. 不引入 PE 解析第三方库；`PeHeaderReader` 自写 40 行。
8. 设置页 `通用` / `外观` / `启动器` 三个分区只做占位，不实现语言、主题、缩放、更新通道等未定稿项。
