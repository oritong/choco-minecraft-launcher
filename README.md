# Choco Mocha Launcher

Choco Mocha Launcher 是一个面向 Windows 的第三方游戏启动器（支持 Minecraft Java Edition 实例管理、资源下载与启动），使用 WPF 与 .NET 9 构建。

## 当前已实现能力

- **实例管理与资源管理**：基于真实 `.minecraft/versions` 扫描多目录实例（兼容原版、Forge、NeoForge、Fabric、Quilt、LiteLoader、OptiFine），支持搜索、自然排序、收藏、独立设置、回收站删除，以及实例内 Mod / 资源包 / 光影包 / 存档的扫描、启停、导入与删除。
- **下载中心与安装事务**：接入 Mojang 版本清单、官方/镜像回退策略与哈希校验；支持原版、Fabric、Quilt、LiteLoader、Forge（含旧式 profile 与现代 processors）、NeoForge、OptiFine（含 `Config.class` 校验与 Patcher）安装，以及 Modrinth + CurseForge 混合社区搜索、整合包导入与可持久化断点续传（Range 分段）下载队列。
- **游戏启动与账户管理**：集成基于 HMCL / HMCLCore 移植的游戏启动核心（清单与继承解析、依赖/资源/Native 补全、Java 自动匹配、启动日志脱敏与实时查看、崩溃分析、启动脚本导出）、离线账户管理（MD5 v3 UUID / 快速离线启动弹窗）以及 Microsoft OAuth 2.0 登录与链路测试（设备代码流 → Xbox Live → XSTS → `login_with_xbox`，DPAPI 加密存储令牌）；AI 后端服务当前保留为预留占位。
- **Java / 外观 / 通用工具**：支持 5 路 Java 自动扫描、PE 头架构识别与全局/实例两级选择；支持浅色（暖奶霜）/ 深色（烟熏可可）/ 跟随系统、亚克力 / 云母 / 纯色材质及 SkiaSharp 预模糊自定义背景图；支持 VS Code 自动检测与启动器默认策略配置。

## 运行与打包

从项目根目录执行：

```powershell
dotnet run --project src/ChocoMochaLauncher/ChocoMochaLauncher.csproj
```

运行自动化回归检查：

```powershell
dotnet run --project tests/ChocoMochaLauncher.WindowChecks -c Release
dotnet run --project tests/ChocoMochaLauncher.MetadataChecks -c Release
```

生成 Windows x64 单文件 EXE：

```powershell
dotnet publish src/ChocoMochaLauncher/ChocoMochaLauncher.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/publish/win-x64
```

发布文件位于 `artifacts/publish/win-x64/ChocoMochaLauncher.exe`。默认便携游戏根目录为 EXE 同级 `<CML>`，实例位于 `<CML>/versions`，配置、缓存和日志位于 `<CML>/CMLConfig`。旧 `%LOCALAPPDATA%/ChocoMinecraftLauncher`（改名前历史目录）数据仅迁移副本并保留原文件。社区图片与背景模糊依赖 SkiaSharp（MIT），游戏启动核心移植自 HMCL / HMCLCore（GPLv3），许可说明见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

## 现行文档与历史归档

- [AI 交接文档](docs/AI_HANDOFF.md)（架构总览、约束底线与构建验收入口）
- [界面设计规范](docs/UI_DESIGN_SPEC.md)
- [前端实现规范 1.0](docs/FRONTEND_IMPLEMENTATION_SPEC.md)
- [前端交付自检清单](docs/FRONTEND_REVIEW_CHECKLIST.md)
- 历史迭代规范（2.0–4.0）已归档至 `docs/archive/`（包括 [2.0 实例](docs/archive/INSTANCE_UI_SPEC.md)、[2.1 润色](docs/archive/INSTANCE_UI_POLISH_SPEC.md)、[2.2 详情](docs/archive/INSTANCE_DETAILS_SPEC.md)、[2.3 排序](docs/archive/INSTANCE_LIST_SORT_SPEC.md)、[3.0 下载安装](docs/archive/DOWNLOAD_INSTALL_SPEC.md)、[3.1 队列交互](docs/archive/DOWNLOAD_UI_REFINEMENT_SPEC.md)、[3.2 下载中心](docs/archive/DOWNLOAD_CENTER_32_SPEC.md)、[3.3 验收修正](docs/archive/DOWNLOAD_CENTER_33_SPEC.md)、[3.4 缺陷修正](docs/archive/DOWNLOAD_CENTER_34_SPEC.md)、[3.5 便携路径与图标](docs/archive/INSTANCE_DOWNLOAD_35_SPEC.md)、[4.0 Java 管理](docs/archive/JAVA_SETTINGS_SPEC.md)）
