# Choco Minecraft Launcher · 实例列表排序 2.3 补充设计规范

> 本文件是 `docs/INSTANCE_UI_SPEC.md` 与 `docs/INSTANCE_UI_POLISH_SPEC.md` 的后续补充，专门处理实例列表的排序功能：
>
> 1. 默认按「名称」升序排列，版本号按自然数值比较，而不是普通字符串比较；
> 2. 支持切换为「游戏版本 / 模组加载器 / 最近启动 / 实例来源」排序；
> 3. 增加升序 / 降序切换；
> 4. 排序控件使用 Choco 自己的奶油 / 橙色 / 可可配色，不允许出现系统原生 `ComboBox`；
> 5. 搜索结果、来源筛选、收藏夹视图与排序可以组合使用，互不覆盖。
>
> 与既有文档冲突时，本文件优先；本文件未涉及的数据模型、扫描、实例详情页和删除流程继续按 `INSTANCE_UI_SPEC.md`、`INSTANCE_UI_POLISH_SPEC.md` 和 `INSTANCE_DETAILS_SPEC.md` 执行。

| 项目 | 内容 |
| --- | --- |
| 文档版本 | 2.3 |
| 日期 | 2026-10-24 |
| 适用代码 | `src\ChocoMinecraftLauncher` |
| 目标框架 | WPF / C# / .NET 9 / Windows x64 |
| 关联截图 | `artifacts/ui-smoke/current-instance-list-sort-missing.png` |
| 优先级 | 本轮 P0 |
| 视觉基线 | `docs/UI_DESIGN_SPEC.md` + `docs/INSTANCE_UI_SPEC.md` + `docs/INSTANCE_UI_POLISH_SPEC.md` |

---

## 0. 反馈截图与现状

### 0.1 当前实例列表

![当前实例列表，搜索框右侧缺少排序控件](../artifacts/ui-smoke/current-instance-list-sort-missing.png)

红框位置目前是空白。当前第二行只有搜索框和右侧的「40 个实例」计数，没有排序入口。

### 0.2 当前实现情况

- `BuildInstanceLibraryPage` 的筛选行只创建了搜索框和计数文本，没有排序控件。
- `InstanceCatalog.AllInstancesCore()` 当前按 `GetDisplayName` + `StringComparer.CurrentCultureIgnoreCase` 排序。
  - 这是普通字符串比较，不是自然版本比较。
  - `1.10.2` 会被排在 `1.9` 前面；`1.21.10` 会被排在 `1.21.9` 前面；
  - 页面里的 `RenderInstances()` 也没有自己维护排序状态。
- 现有文档的默认排序是「收藏优先」，与本轮「默认按名称」的要求冲突，需要同步修正。

### 0.3 本轮要解决的问题

- 用户能明确看到「按什么排序」以及「升序还是降序」。
- 默认打开实例页时，按名称自然升序展示，版本数字必须按数值大小比较。
- 可以按游戏版本、模组加载器、最近启动、实例来源等维度切换排序。
- 排序控件不能再是系统原生白底 / 蓝底样式。
- 切换来源、搜索、刷新、收藏之后，排序选择不能被悄悄重置。

---

## 1. 目标与边界

### 1.1 目标

- 默认排序：**名称升序**。
- 名称排序必须使用自然排序，能够正确识别名称里的版本数字：
  - `26.1` 大于 `1.21`；
  - `1.20` 大于 `1.12`；
  - `1.10.2` 大于 `1.9`。
- 提供以下排序选项：
  1. 名称（默认）
  2. 游戏版本
  3. 模组加载器
  4. 最近启动
  5. 实例来源
- 提供升序 / 降序切换按钮。
- 排序控件使用 Choco 内置主题，与搜索框、按钮、下拉菜单一致。
- 排序只影响显示顺序，不修改 `library.json`、不移动磁盘文件、不改变实例扫描结果。

### 1.2 不做

- 不实现「按文件大小」「按最后修改时间」「按 Mod 数量」排序；这些需要额外扫描成本，本轮不做。
- 不单独提供「加载器版本」全局排序。不同加载器的版本号没有可比性（Forge 52.x 与 NeoForge 21.x 不能横向比大小），加载器版本只在「模组加载器」分组内部比较。
- 不把排序偏好写进 `library.json`，避免实例库 schema 因为一个 UI 偏好而升级。
- 不改变收藏夹的过滤语义，也不改变星标按钮的行为。

### 1.3 安全与稳定底线

- 排序是纯内存操作，不能在排序过程中访问网络或写入磁盘。
- 任何无法解析的版本号、快照版本、损坏实例都不能让排序抛异常；统一放到列表末尾并保持稳定顺序。
- 排序不能改变实例的 `Key`、收藏状态、显示名或设置。
- 排序后仍然保留搜索词、来源筛选、收藏夹筛选和计数逻辑。
- 不能为了排序而复制实例行或伪造额外实例。

---

## 2. 排序选项与默认方向

### 2.1 选项表

| 顺序 | 选项 | 默认方向 | 主排序键 | 适用场景 |
| --- | --- | --- | --- | --- |
| 1 | 名称（默认） | 升序 `↑` | `GetDisplayName()` 的自然排序 | 日常浏览、按版本名查找 |
| 2 | 游戏版本 | 降序 `↓` | `MinecraftVersion`，缺失时取版本文件夹名前缀 | 想先看最新 MC 版本 |
| 3 | 模组加载器 | 升序 `↑` | 加载器家族固定顺序，同组内加载器版本降序 | 按 Forge / NeoForge / Fabric 分组查看 |
| 4 | 最近启动 | 降序 `↓` | `LastLaunchedAt`，无记录最后 | 继续最近玩过的实例 |
| 5 | 实例来源 | 升序 `↑` | 来源文件夹的 `SortOrder`，同来源内按名称自然排序 | 多文件夹聚合时按来源浏览 |

### 2.2 默认状态

- 首次进入实例页：`名称` + `升序`。
- 不默认「收藏优先」。收藏夹已经是左侧独立智能视图；默认名称排序时收藏实例不置顶，星标只改变星标状态和左侧收藏计数，不改变当前行位置。
- 当前排序状态应在页面存活期间保留；切换全部 / 收藏夹 / 单个文件夹、输入搜索词、刷新列表时都不重置。
- 本轮不要求跨应用重启保留排序偏好；重启后回到「名称升序」即可。

### 2.3 方向切换规则

- 用户从下拉框选择一个新的排序字段时，自动应用该字段的默认方向。
- 用户再次点击方向按钮时，只翻转当前字段的方向，不清空搜索、不切换来源。
- 方向按钮图标：
  - 升序：向上箭头 `↑`；
  - 降序：向下箭头 `↓`。
- 方向按钮 Tooltip 必须带当前状态，例如：
  - `当前按名称升序，点击改为降序`
  - `当前按游戏版本降序，点击改为升序`
- 从「游戏版本」切回「名称」时，重新使用名称的默认升序；不要沿用上一个字段的降序状态。

---

## 3. 名称排序（默认）

### 3.1 排序键

- 优先使用 `InstanceCatalog.GetDisplayName(instance)`。
- 如果显示名称为空，退回 `instance.VersionFolderName`。
- 排序前对名称做 `Trim()`；连续空白折叠为一个空格。
- 名称比较大小写不敏感；中文名称按当前系统中文区域规则比较。

### 3.2 自然排序规则

不能直接使用 `string.Compare` 或 `StringComparer.CurrentCultureIgnoreCase`。需要实现 `NaturalVersionComparer`：

1. 把字符串切成「数字段」和「文本段」。
2. 数字段按整数比较，而不是逐字符比较：
   - 去掉前导零后先比长度，再比字典序；
   - 超出 `long` 范围时按数字字符串长度 + 字典序比较，不能溢出。
3. 文本段使用 `CompareInfo.Compare(..., CompareOptions.IgnoreCase)` 比较，保留中文区域排序。
4. 点号、短横线、空格、方括号等作为文本段的一部分参与比较；它们不能阻断数字识别。
5. 全部 token 相同则短字符串在前；再相同则用 `instance.Key` 的 `OrdinalIgnoreCase` 做最终稳定排序。

### 3.3 必须通过的示例

升序结果必须满足：

```text
1.7.10
1.8.9
1.9
1.10.2
1.12.2
1.20
1.20.1
1.21
1.21.1
26.1
```

关键比较：

| 左值 | 右值 | 正确关系 | 说明 |
| --- | --- | --- | --- |
| `26.1` | `1.21` | `26.1 > 1.21` | 第一段数字 26 > 1 |
| `1.20` | `1.12` | `1.20 > 1.12` | 第二段数字 20 > 12 |
| `1.10.2` | `1.9` | `1.10.2 > 1.9` | 第二段数字 10 > 9，不能按字符 `'1' < '9'` |
| `1.21.10` | `1.21.9` | `1.21.10 > 1.21.9` | 第三段数字 10 > 9 |
| `1.20.1` | `1.20` | `1.20.1 > 1.20` | 缺失段按 0 处理 |
| `26.10` | `26.9` | `26.10 > 26.9` | 不能按字符串逐字符比较 |

### 3.4 名称里带加载器 / 中文的情况

真实实例名经常是：

```text
1.20.1 forge [ATT]All The Tech 嘉豪工业水槽包
1.20.1 forge [EMI] Easy Modpack Industrialization 适合萌新宝宝体质的空岛工业包
1.12.2
暖暖生存
```

排序规则：

- 先比较名称里的数字段，数字相同再比较后面的文本段。
- 中文文本用 `CompareInfo` 的当前区域规则，不强行按拼音或 Unicode 码点排序。
- 不解析名称中的加载器、整合包名或括号内容；名称排序只负责自然顺序。
- 自定义显示名如果以中文开头，就按中文文本规则排在数字开头的名称之后或之前（由系统区域比较决定），不额外做「版本优先」的特殊分组。

### 3.5 不要使用 `Version.Parse`

`Version.Parse` 不适合 Minecraft 版本：

- `26.1` 可以被解析，但 `1.21.5-pre1`、`25w14a`、`a1.2.6` 会失败；
- `Version` 对缺失段、预发布后缀的语义不符合 MC 的实际版本顺序；
- 任何解析异常都不能冒泡到 UI。

名称排序以自然排序为准；游戏版本排序才使用第 4 节的版本解析器。

---

## 4. 游戏版本排序

### 4.1 版本来源

1. 优先使用 `MinecraftInstance.MinecraftVersion`。
2. 如果为空，从 `VersionFolderName` 开头提取版本前缀：
   - 允许 `v` / `V` 前缀；
   - 只取开头的数字和点，例如 `1.20.1-forge` 取 `1.20.1`；
   - 提取不到则视为「未知版本」。
3. 不根据加载器名称猜版本，不伪造版本号。

### 4.2 版本键

建议定义：

```csharp
public readonly record struct MinecraftVersionKey(
    bool IsParsed,
    int[] ReleaseParts,
    VersionStage Stage,
    int StageNumber,
    int? SnapshotYear,
    int? SnapshotWeek,
    char? SnapshotLetter);

public enum VersionStage
{
    Release = 3,
    ReleaseCandidate = 2,
    PreRelease = 1
}
```

### 4.3 发行版解析

- 匹配开头 `^[vV]?(\d+(?:\.\d+)*)(.*)$`。
- `1.21` → `[1, 21]`。
- `26.1` → `[26, 1]`。
- `1.20.1` → `[1, 20, 1]`。
- 缺失段按 0 处理：`1.20 == 1.20.0`，但 `1.20.1 > 1.20`。
- 后缀：
  - 空 → `Release`；
  - `-rc1` / `rc1` → `ReleaseCandidate`，阶段号 1；
  - `-pre1` / `pre1` → `PreRelease`，阶段号 1；
  - 同一基础版本：`Release > ReleaseCandidate > PreRelease`；
  - 同阶段：阶段号大的更新，例如 `pre2 > pre1`。

### 4.4 快照与未知格式

- `25w14a` 这类快照可以解析为 `(year=25, week=14, letter=a)`，但快照与正式版之间没有可靠的本地先后关系。
- 为避免伪造顺序，快照和无法解析的版本统一进入「其他版本」组，放在所有已解析发行版之后。
- 「其他版本」组内部按名称自然排序；降序时也不把未知版本放到列表最前面。
- 版本排序必须稳定，不允许因为比较器返回 0 而导致随机顺序。

### 4.5 版本排序默认降序

「游戏版本」默认降序，最新版本在前：

```text
26.1
1.21.1
1.21
1.20.1
1.20
1.12.2
1.9
1.7.10
```

点击方向按钮改为升序后，顺序反转；「其他版本」组仍然在最后。

### 4.6 版本排序的 tie-breaker

同版本时按以下顺序继续比较：

1. 加载器家族顺序（原版 → Forge → NeoForge → Fabric → Quilt → LiteLoader → 其他）；
2. 加载器版本降序（有 `LoaderVersion` 时）；
3. 显示名称自然升序；
4. `instance.Key` 的 `OrdinalIgnoreCase`，保证稳定。

---

## 5. 模组加载器排序

### 5.1 加载器家族顺序

固定为：

```text
原版 → Forge → NeoForge → Fabric → Quilt → LiteLoader → 其他
```

说明：这是「分组顺序」，不是按名称字母排序。原版放最前是产品选择，便于把无加载器实例和模组实例分开。

### 5.2 同组内排序

同一加载器家族内：

1. `LoaderVersion` 降序：`NeoForge 21.1.247` 在 `NeoForge 21.1.100` 前；
2. 无 `LoaderVersion` 的实例排在有版本的实例之后；
3. 再按 Minecraft 版本降序；
4. 再按显示名称自然升序；
5. 最后按 `instance.Key` 稳定排序。

### 5.3 方向按钮对加载器排序的含义

- 加载器家族顺序固定，不因升序 / 降序而翻转。
- 方向按钮只翻转「同组内加载器版本」的比较方向。
- Tooltip 要写清楚：`当前按加载器分组，同组内版本降序；点击改为同组内升序`。
- 不要提供独立的「加载器版本」全局排序，因为不同加载器的版本号不可横向比较。

### 5.4 未知加载器

- `Loader` 为空、未知或无法归类 → 归入「其他」组。
- 「其他」组永远在最后。
- 不把 `原版` 与空加载器混为一谈；如果扫描器已识别为 `原版`，按原版处理。

---

## 6. 最近启动排序

- 数据来源：`InstanceOverride.LastLaunchedAt`。
- 通过 `InstanceCatalog.GetLastLaunchedAt(instance)` 读取，不在 UI 层直接操作字典。
- 降序：最近启动的在前。
- `null`（从未启动）永远在最后；即使切换为升序，也不把从未启动的实例放到最前。
- 同时间或都为空时，按名称自然升序。
- 启动核心尚未接入时，该字段通常为空；排序仍要正常工作，列表顺序退回名称排序。

---

## 7. 实例来源排序

- 按 `InstanceLibrary.Folders` 的 `SortOrder` 升序。
- 同一个来源内按名称自然升序。
- 来源文件夹失联时仍保留其位置，不因为不可用而排到最后；失联状态由行内徽章说明。
- 来源排序使用 `FolderId` 做最终 tie-breaker，避免同名文件夹导致顺序抖动。
- 方向按钮切换时翻转来源文件夹顺序；同来源内名称方向也跟随翻转。

---

## 8. 排序控件设计

### 8.1 位置

排序控件放在实例列表第二行，搜索框右侧，计数文本左侧：

```text
┌ 实例 ───────────────────────────────────────────────────────────────────┐
│ 全部实例                                          [＋ 添加文件夹] [刷新] │
│ 从已添加的游戏文件夹中扫描版本实例                                      │
│ [🔍 搜索实例、版本或加载器]  [≡ 名称（默认）▾] [↑]          40 个实例  │
│ ┌─────────────────────────────────────────────────────────────────────┐ │
│ │  [icon] 1.12.2                                      [原版]  ☆  ⋯   │ │
│ └─────────────────────────────────────────────────────────────────────┘ │
└─────────────────────────────────────────────────────────────────────────┘
```

- 排序控件与搜索框同一水平线，垂直居中对齐。
- 控件组与搜索框间距 12。
- 方向按钮与排序下拉间距 8。
- 计数文本保持右对齐，不因排序控件出现而被挤到换行。

### 8.2 尺寸

| 元素 | 宽屏（≥1180） | 窄屏（<1180） |
| --- | --- | --- |
| 搜索框 | 280 × 40 | 220 × 40 |
| 排序下拉 | 190 × 40 | 156 × 40 |
| 方向按钮 | 40 × 40 | 40 × 40 |
| 排序控件组与搜索间距 | 12 | 8 |
| 下拉项高度 | 40 | 40 |
| 下拉面板最大高度 | 280 | 240 |

### 8.3 配色

| 部位 | 颜色 |
| --- | --- |
| 排序下拉背景 | `BrushCream50` |
| 排序下拉边框 | `BrushCream300`，1px |
| 排序下拉文字 | `BrushTextPrimary`，13/500 |
| 排序下拉 hover 边框 | `BrushOrange400` |
| 排序下拉键盘焦点 | `BrushOrange500` 2px 外框 / `ShadowFocus` |
| 下拉面板背景 | `BrushCream50` |
| 下拉面板边框 | `BrushCream300` |
| 下拉项 hover 背景 | `BrushCream200` |
| 下拉项选中背景 | `BrushOrange100` |
| 下拉项选中文字 | `BrushOrange700` |
| 下拉项普通文字 | `BrushTextPrimary` |
| 选中勾选图标 | `BrushOrange500` |
| 方向按钮背景 | `BrushCream50` |
| 方向按钮边框 | `BrushCream300` |
| 方向按钮图标 | `BrushCocoa600` |
| 方向按钮 hover | `BrushCream200` |
| 方向按钮按下 | `BrushCream300` |

禁止出现：

- 系统原生 `ComboBox` 的白色面板；
- 系统蓝色选中条；
- 系统默认灰色箭头；
- 任何局部 `Background`、`BorderBrush`、`Foreground` 覆盖主题的写法。

### 8.4 控件实现

- 排序下拉必须使用 2.1 已定义的 `ChocoComboBox` / `ChocoComboBoxItem` 样式。
- 方向按钮使用 `IconButtonSmall` 或基于它新建 `SortDirectionButton`，只覆盖尺寸，不覆盖配色。
- 下拉框数据源使用 `InstanceSortOption`：
  ```csharp
  public sealed record InstanceSortOption(
      InstanceSortField Field,
      string Label,
      bool DefaultDescending,
      string Description);
  ```
- 不允许直接把 `Enum.GetNames` 绑定到界面；必须使用中文 `Label`，底层保存枚举值。
- 下拉项内容为单行：
  - 左侧 16×16 排序字段图标；
  - 中间 `Label`；
  - 右侧选中时显示 16×16 橙色勾选。
- 选中项在关闭状态下显示「名称（默认）」这类带默认提示的文案。

### 8.5 图标

- 排序图标：16×16 矢量，三条横线长度递减，颜色 `BrushCocoa600`。
- 升序图标：16×16 向上箭头。
- 降序图标：16×16 向下箭头。
- 所有图标用 WPF `Path` / `Geometry` 绘制，不使用外部图片、Emoji 或系统字体符号。
- 禁用状态统一 `Opacity=0.45`，但本轮排序控件始终可用。

### 8.6 键盘与无障碍

- `Tab` 顺序：搜索框 → 排序下拉 → 方向按钮 → 列表。
- 排序下拉：
  - `Alt + ↓` 打开；
  - `↑` / `↓` 切换选项；
  - `Enter` 应用；
  - `Esc` 关闭并保持原选择。
- 方向按钮：`Space` / `Enter` 切换方向。
- `AutomationProperties.Name`：
  - 下拉：`实例排序方式`
  - 方向按钮：`当前按名称升序，点击改为降序`（动态更新）
- 焦点环必须是橙色，不允许系统虚线框。

---

## 9. 交互与状态规则

### 9.1 应用顺序

每次刷新列表按以下顺序执行：

1. 按当前来源（全部 / 收藏夹 / 单个文件夹）过滤；
2. 按搜索词过滤；
3. 计算可见实例数组；
4. 对可见数组排序；
5. 渲染列表、更新计数、更新空状态。

排序必须发生在过滤之后，不能先排全量再过滤，否则分页 / 虚拟化接入后会出现顺序错误。

### 9.2 切换排序时

- 只重建右侧实例列表，不重建整个页面。
- 列表滚动位置回到顶部；这是排序结果变化后的预期行为。
- 搜索词、来源选择、收藏状态、计数保持不变。
- 焦点停留在当前排序控件上，方便继续用键盘操作。
- 不要触发实例重新扫描，不要调用 `RefreshAsync()`。

### 9.3 页面切换与刷新

排序状态在以下操作后保持：

- 点击全部实例 / 收藏夹 / 某个来源；
- 输入或清空搜索词；
- 点击行尾星标；
- 点击「刷新」重新扫描（刷新后仍使用当前排序）；
- 从详情页返回实例页；
- 改名、删除、取消收藏后重新渲染。

本轮应用重启后重置为「名称升序」。

### 9.4 与收藏的关系

- 默认排序不再是「收藏优先」。
- 点击星标不会让行跳到顶部，也不会让行消失（除非当前在收藏夹里取消收藏）。
- 左侧「收藏夹」计数仍按 2.2 的要求实时更新。
- 收藏夹视图内部使用当前选择的排序；默认仍是名称升序。

### 9.5 与损坏实例的关系

- 损坏实例始终排在所有正常实例之后，无论选择哪种排序、升序还是降序。
- 损坏实例内部按当前排序字段比较；无法比较时按名称自然升序。
- 损坏徽章、错误 Tooltip、启动禁用逻辑不变。

### 9.6 与空状态的关系

- 没有实例或搜索无结果时，排序控件仍然显示，不能因为列表为空而消失。
- 空状态卡片不参与排序，不显示计数错误。
- 搜索无结果时，排序切换后仍然是空状态，不得错误显示全量列表。

---

## 10. 数据模型与实现落点

### 10.1 新增类型

建议新增 `src/ChocoMinecraftLauncher/Services/InstanceSorting.cs`：

```csharp
public enum InstanceSortField
{
    Name,
    MinecraftVersion,
    Loader,
    LastLaunched,
    Source
}

public sealed record InstanceSortOption(
    InstanceSortField Field,
    string Label,
    bool DefaultDescending,
    string Description);

public sealed class NaturalVersionComparer : IComparer<string> { ... }

public readonly record struct MinecraftVersionKey(...);

public sealed class InstanceSortComparer : IComparer<MinecraftInstance> { ... }

public static class InstanceSorter
{
    public static IReadOnlyList<MinecraftInstance> Sort(
        IEnumerable<MinecraftInstance> source,
        InstanceSortField field,
        bool descending,
        Func<MinecraftInstance, string> displayName,
        Func<MinecraftInstance, DateTimeOffset?> lastLaunchedAt)
    { ... }
}
```

### 10.2 排序器伪代码

```csharp
var filtered = instances.AsEnumerable();

if (showFavorites)
    filtered = filtered.Where(i => _services.InstanceCatalog.IsFavorite(i));
else if (selectedFolder is not null)
    filtered = filtered.Where(i => i.FolderId == selectedFolder.Value);

if (query.Length > 0)
    filtered = filtered.Where(MatchesSearch);

var visible = InstanceSorter.Sort(
    filtered,
    _instanceSortField,
    _instanceSortDescending,
    i => _services.InstanceCatalog.GetDisplayName(i),
    i => _services.InstanceCatalog.GetLastLaunchedAt(i)).ToArray();
```

`InstanceSorter.Sort` 内部必须：

```csharp
source
    .OrderBy(i => i.IsBroken ? 1 : 0)                 // 损坏实例最后
    .ThenBy(i => i, new InstanceSortComparer(...))    // 当前排序字段
    .ThenBy(displayName, NaturalVersionComparer.Instance)
    .ThenBy(i => i.Key, StringComparer.OrdinalIgnoreCase)
    .ToArray();
```

注意：`InstanceSortComparer` 内部已经处理「游戏版本降序」和「最近启动空值最后」等字段规则，不要在外层重复 `OrderByDescending` 造成双重反转。

### 10.3 `MainWindow.xaml.cs`

当前相关位置：

| 位置 | 现状 | 需要做什么 |
| --- | --- | --- |
| `BuildInstanceLibraryPage` 约 656–704 行 | `filterRow` 只有搜索框和计数 | 增加排序列、下拉框、方向按钮 |
| `BuildInstanceLibraryPage` 约 716–721 行 | `search.TextChanged` 只更新搜索 | 保留搜索逻辑，排序状态独立 |
| `RenderInstances` 约 882–924 行 | 过滤后按输入顺序渲染 | 在渲染前调用 `InstanceSorter.Sort` |
| 页面字段区 | 没有排序状态 | 增加 `_instanceSortField` / `_instanceSortDescending` |
| `InstanceCatalog` 约 293 行 | 默认按显示名字符串排序 | 保留稳定基线，但 UI 必须按当前排序重新排序 |

建议页面状态：

```csharp
private InstanceSortField _instanceSortField = InstanceSortField.Name;
private bool _instanceSortDescending; // false = 升序
```

### 10.4 `InstanceCatalog`

新增：

```csharp
public DateTimeOffset? GetLastLaunchedAt(MinecraftInstance instance)
{
    return _library is not null
        && _library.Instances.TryGetValue(instance.Key, out var value)
        && value is not null
            ? value.LastLaunchedAt
            : null;
}
```

不修改 `library.json` schema。`LastLaunchedAt` 已存在于 `InstanceOverride`，本轮只是补一个只读访问器。

### 10.5 样式文件

- `Styles/ChocoControls.xaml` 已有 `ChocoComboBox`、`ChocoComboBoxItem`、`IconButtonSmall`。
- 排序下拉必须直接使用这些资源，不要在代码里 `new ComboBox { Height = 34, Background = ... }`。
- 如 `IconButtonSmall` 的 38×38 与设计不符，可新增 `SortDirectionButton` 基于它设置 `Width=40` / `Height=40`，但不得重写颜色模板。
- 若 `ChocoComboBoxItem` 尚未支持左侧图标 + 右侧勾选，使用 `ItemTemplate` 实现，不要改掉全局模板的 hover / 选中颜色。

### 10.6 性能要求

- 40 个实例必须即时响应，无可见卡顿。
- 200 个实例切换排序不超过 100ms。
- 版本键和自然排序 token 应按 `instance.Key` 缓存，避免每次比较重复正则解析。
- 排序只对过滤后的数组执行一次，不要在 `IComparer` 内部调用 `GetDisplayName` 的昂贵逻辑。
- 搜索结果有 200ms 防抖；排序切换不需要防抖。

---

## 11. 排序算法细节

### 11.1 自然排序比较器

```csharp
public sealed class NaturalVersionComparer : IComparer<string>
{
    public static readonly NaturalVersionComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y)) return 0;
        if (x is null) return -1;
        if (y is null) return 1;

        var i = 0;
        var j = 0;
        while (i < x.Length && j < y.Length)
        {
            if (char.IsDigit(x[i]) && char.IsDigit(y[j]))
            {
                var startX = i;
                var startY = j;
                while (i < x.Length && char.IsDigit(x[i])) i++;
                while (j < y.Length && char.IsDigit(y[j])) j++;

                var numberX = x.AsSpan(startX, i - startX).TrimStart('0');
                var numberY = y.AsSpan(startY, j - startY).TrimStart('0');

                var lengthCompare = numberX.Length.CompareTo(numberY.Length);
                if (lengthCompare != 0) return lengthCompare;

                var digitCompare = numberX.SequenceCompareTo(numberY);
                if (digitCompare != 0) return digitCompare;
            }
            else
            {
                var startX = i;
                var startY = j;
                while (i < x.Length && !char.IsDigit(x[i])) i++;
                while (j < y.Length && !char.IsDigit(y[j])) j++;

                var textCompare = CultureInfo.CurrentCulture.CompareInfo.Compare(
                    x.AsSpan(startX, i - startX),
                    y.AsSpan(startY, j - startY),
                    CompareOptions.IgnoreCase);
                if (textCompare != 0) return textCompare;
            }
        }

        return (x.Length - i).CompareTo(y.Length - j);
    }
}
```

实现注意：

- 不要用 `int.Parse` 解析可能很长的数字段；按长度 + 字符串比较。
- `TrimStart('0')` 后空字符串表示 0，长度按 1 处理或直接按空串比较，必须保证 `001 == 1`。
- 文本段比较要保留中文排序，不要改成 `Ordinal`。
- 最后剩余长度比较保证短字符串（前缀）在前，例如 `1.20` 在 `1.20.1` 前。

### 11.2 版本比较器

```csharp
public sealed class MinecraftVersionComparer : IComparer<MinecraftInstance>
{
    public int Compare(MinecraftInstance? x, MinecraftInstance? y)
    {
        // 1. 解析 MinecraftVersionKey；解析失败进入 Unknown 组
        // 2. 两边都是 Release：逐段比较数字，缺失补 0
        // 3. 同基础版本：Stage 数值大者更新（Release > RC > Pre）
        // 4. 同 Stage：StageNumber 大者更新
        // 5. Unknown 组永远最后
        // 6. 完全相等返回 0，由外层 tie-breaker 决定
    }
}
```

### 11.3 加载器比较器

`Loader` 字符串规范化后映射到固定 rank：

```csharp
原版 = 0
Forge = 1
NeoForge = 2
Fabric = 3
Quilt = 4
LiteLoader = 5
其他 = 6
```

- 用 `OrdinalIgnoreCase` 匹配加载器名；允许 `NeoForge` / `Neo Forge` / `neoforge` 等写法归一化。
- `LoaderVersion` 为空时，同组内排在有版本的实例之后。
- 加载器版本比较可以复用自然数字比较逻辑，不要求完整语义版本。
- 不要从显示名称猜加载器版本。

### 11.4 最近启动比较器

```csharp
var left = lastLaunchedAt(x);
var right = lastLaunchedAt(y);

if (left is null && right is null) return 0;
if (left is null) return 1;   // 空值永远最后
if (right is null) return -1;
return Nullable.Compare(left, right); // 外层根据方向处理
```

方向处理必须保证空值不被翻到最前。

### 11.5 来源比较器

- 通过 `FolderId` 找到 `GameFolder.SortOrder`。
- 找不到来源时 rank 设为 `int.MaxValue`，排最后。
- 同来源比较 `DisplayName` 自然升序。
- 最后比较 `FolderId`。

---

## 12. 交互文案

| 位置 | 文案 |
| --- | --- |
| 排序下拉默认值 | 名称（默认） |
| 排序选项 | 名称（默认） / 游戏版本 / 模组加载器 / 最近启动 / 实例来源 |
| 方向按钮升序 Tooltip | 当前按{字段}升序，点击改为降序 |
| 方向按钮降序 Tooltip | 当前按{字段}降序，点击改为升序 |
| 排序下拉 Tooltip | 选择实例列表的排序方式 |
| 加载器分组 Tooltip | 按加载器分组，同组内版本{升序/降序} |
| 空结果 | 没有找到相关实例 |
| 搜索占位 | 搜索实例、版本或加载器（保持不变） |

标点统一使用中文全角；技术名词 `Forge`、`NeoForge`、`Fabric`、`Quilt`、`LiteLoader` 保持原样。

---

## 13. 测试与验收

### 13.1 `NaturalVersionComparer` 单元测试

至少覆盖：

- `26.1 > 1.21`
- `1.20 > 1.12`
- `1.10.2 > 1.9`
- `1.21.10 > 1.21.9`
- `1.20.1 > 1.20`
- `1.0 == 1.00`
- `1.20 < 1.20.1`
- 空字符串、null、中文名称不抛异常
- 排序结果稳定（相同输入多次排序结果一致）

### 13.2 `InstanceSorter` 单元测试

- 名称升序：默认结果符合 §3.3。
- 游戏版本降序：`26.1` 在 `1.21.1` 前，`1.21` 在 `1.12.2` 前。
- 游戏版本升序：顺序反转，未知版本仍在最后。
- 模组加载器：原版 → Forge → NeoForge → Fabric → Quilt → LiteLoader → 其他。
- 同加载器内 `NeoForge 21.1.247` 在 `NeoForge 21.1.100` 前。
- 最近启动：有时间的在前，null 最后，升序时 null 仍在最后。
- 实例来源：按 `SortOrder`，同来源内按名称。
- 损坏实例始终最后。
- 收藏状态不影响排序结果（收藏夹视图除外）。

### 13.3 UI 验收

- [ ] 默认进入实例页显示「名称（默认）」+ 升序，列表第一个是自然序最小的名称。
- [ ] `1.12.2` 排在 `1.20.1` 前；`1.20` 排在 `1.12` 前；`1.21` 排在 `26.1` 前（升序）。
- [ ] `1.9` 排在 `1.10.2` 前，证明不是字符串排序。
- [ ] 排序下拉有 5 个选项，均为中文。
- [ ] 切换「游戏版本」后默认降序，最新版本在前。
- [ ] 切换「模组加载器」后，原版、Forge、NeoForge、Fabric 等按固定组顺序排列。
- [ ] 切换「最近启动」后，最近启动的实例在前，从未启动的在最后。
- [ ] 切换「实例来源」后，按左侧来源顺序排列。
- [ ] 点击方向按钮后箭头翻转，列表顺序翻转，搜索词和来源筛选不丢失。
- [ ] 排序控件是奶油底、暖棕字、橙色选中，无系统白底 / 蓝底。
- [ ] 排序下拉可以用键盘打开、选择、确认和关闭。
- [ ] 在 1024×640 窗口下，搜索框、排序下拉、方向按钮、计数不重叠、不换行。
- [ ] 200 个实例连续切换排序无可见卡顿。
- [ ] 点击星标不会把行置顶，收藏计数仍然实时更新。
- [ ] 损坏实例、未知版本、无加载器版本均排在合理位置，不崩溃。
- [ ] 刷新页面后保留当前排序选项。
- [ ] 整个排序过程不写 `library.json`，不访问网络，不修改实例文件。

### 13.4 回归检查

- [ ] 原有搜索、来源筛选、收藏夹、右键菜单、详情页、删除流程无回归。
- [ ] 2.2 的收藏计数实时更新仍然生效。
- [ ] 2.2 的加载器版本显示仍然生效。
- [ ] 实例行 hover、星标、更多按钮和滚动条样式不因新增排序控件而改变。

---

## 14. 实现顺序建议

1. 新增 `InstanceSorting.cs`，先写 `NaturalVersionComparer` 和单元测试。
2. 实现 `MinecraftVersionComparer`、`LoaderComparer`、`LastLaunchedComparer`、`SourceComparer`。
3. 实现 `InstanceSorter.Sort`，覆盖损坏实例、未知版本、null 时间。
4. 在 `InstanceCatalog` 增加 `GetLastLaunchedAt` 只读方法。
5. 在 `BuildInstanceLibraryPage` 的 `filterRow` 加排序下拉和方向按钮，使用现有 `ChocoComboBox` / `IconButtonSmall`。
6. 在 `RenderInstances` 中接入 `InstanceSorter.Sort`，过滤后再排序。
7. 用页面字段保存排序状态，刷新 / 切换来源 / 搜索后保持。
8. 做 1024×640、1280×800、150% DPI 截图验收。
9. 更新 `README.md` 与 `docs/AI_HANDOFF.md` 的文档索引。

---

## 15. 设计理由

- **为什么默认按名称而不是收藏优先**：用户明确要求默认按名称；收藏夹已经是独立视图。如果默认收藏优先，星标会让行突然跳到顶部，反而干扰浏览。
- **为什么必须自然排序**：Minecraft 版本号不是普通字符串，`1.10` 与 `1.9`、`1.21.10` 与 `1.21.9` 的字典序都是错的；自然排序是成本最低且对所有名称都有效的方案。
- **为什么游戏版本排序默认降序**：用户选择「游戏版本」通常是想看最新版本，最新在前更符合直觉；需要旧版本时点方向按钮即可。
- **为什么不单独做「加载器版本」排序**：不同加载器的版本号不可横向比较，单独排序会产生「Forge 52 > NeoForge 21」这类无意义结果；按加载器分组、组内比较版本更合理。
- **为什么排序状态不写库**：本轮只是一个 UI 偏好，写进 `library.json` 会升级 schema 并增加迁移风险；页面存活期间保持即可，后续需要跨重启时再单独加 UI 状态文件。
- **为什么未知版本和损坏实例最后**：用户最需要的是可启动、可识别的实例；把未知项放在最后比让它们占据列表顶部更安全，也不会因为排序把损坏实例误认为可用。

---

## 16. 给实现 AI 的短指令

请按本文件实现实例列表排序：

1. 新增 `InstanceSorting.cs`，实现自然排序和 5 种排序字段。
2. 默认「名称」升序；`26.1 > 1.21`、`1.20 > 1.12`、`1.10.2 > 1.9` 必须成立。
3. 在搜索框右侧加入 `ChocoComboBox` 排序下拉和 40×40 方向按钮，禁止原生 ComboBox 样式。
4. 在 `RenderInstances` 过滤后、渲染前排序；搜索、来源、收藏夹、刷新后保持当前排序。
5. 损坏实例、未知版本、无启动记录始终排在合理末尾。
6. 完成后按 §13 验收，并截图确认默认排序、游戏版本降序、模组加载器分组和窄窗口布局。

---

*本规范到此结束。实现时如果发现文档没有覆盖的边界，保持三条底线：不破坏用户文件、不伪造版本数据、不引入未实现功能。*
