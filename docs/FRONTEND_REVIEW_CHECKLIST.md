# 前端交付自检 / 审阅清单

> 配合 `docs/FRONTEND_IMPLEMENTATION_SPEC.md` 使用。**交付前作者自己先勾一遍，审阅时再勾一遍。**
> 任何一条 `[ ]` 都不算完成。勾选时必须能说出「在哪一行改的」。

## A. 结构（6）

- [x] A1 没有新增页面到 `MainWindow.xaml.cs`；本轮改动后该文件行数处于低位（443 行；原始基线 4403 行）
- [ ] A2 新增的页面 / 对话框放在独立文件里，单文件 ≤ 600 行（`Pages/*.cs` 中 16 个文件 ≤ 595 行，`Dialogs/DialogShell.cs` 249 行；仅 `Pages/AppearanceSettingsPage.cs` 为 804 行待后续拆分）
- [x] A3 没有内联 `<Button.Template>`（`MainWindow.xaml` 里 0 处）
- [ ] A4 没有 `new Window { … }` 自建弹窗，全部继承 `DialogShell`（`DownloadsPage.cs` / `InstanceDetailsPage.cs` 已收口到 `CreateChocoDialogShell`，仅 `Dialogs/DialogShell.cs` 内部保留 `new Window` 壳工厂）
- [ ] A5 页面跳转只走 `NavigationService`，没有 `PageHost.Content = …`
- [x] A6 删掉的死代码零引用（`rg` 确认过），且编译通过

## B. 排版（8）

- [x] B1 `rg "FontSize\s*=" src/ChocoMochaLauncher` 只命中 `Controls/Type.cs`
- [ ] B2 字号只在 `32/24/20/16/14/13/12` 内，没有 9 / 10 / 10.5 / 11 / 15 / 18 / 22 / 28
- [ ] B3 页面主标题 24/32，页头 `PageTitle` 24、`PageSubtitle` 13
- [ ] B4 行高由 `Type.*` 提供，没有 `fontSize + 8` 之类计算
- [ ] B5 列表行标题 / 副标题 / meta / 按钮文字全部 `NoWrap + CharacterEllipsis + ToolTip`
- [ ] B6 没有任何地方同时设 `Wrap` 和 `CharacterEllipsis`
- [ ] B7 多行文本用 `MaxHeight = 行高 × 行数` 截断，没有靠 Trim
- [ ] B8 等宽字体只出现在 `Type.Mono`，页面里没有 `new FontFamily("Consolas")`

## C. 颜色与 token（5）

- [ ] C1 代码里没有 `#RRGGBB` 字面量
- [ ] C2 代码里没有 `Color.FromRgb`
- [ ] C3 `Brushes.*` 只出现 `Brushes.Transparent`
- [ ] C4 语义色用的是 `BrushSuccess` / `BrushWarning` / `BrushDanger` / `BrushInfo` 及 `*Soft` 变体
- [ ] C5 没有为了「好看」临时调色

## D. 间距与尺寸（7）

- [ ] D1 `new Thickness(...)` 里的数字只在 `0 4 8 12 16 20 24 32 40 48 64` 内
- [ ] D2 页面内边距 `32,24,32,48`（窄屏 24 左右）
- [ ] D3 卡片内边距 20、卡片间距 16、区块间距 32
- [ ] D4 行高符合：导航 44（侧栏）/ 36（设置锚点）、列表 56、资源 64、版本 44、Java 行 64、页签项 32
- [ ] D5 按钮：次要 40 / 主要 44 / 图标 32
- [ ] D6 `ComboBox` / `TextBox` / `PasswordBox` / 搜索框高度全部 40（没有 36 / 38）
- [ ] D7 徽章高度 20、字号 12/500、圆角 full（没有高 12 的小徽章残留）

## E. 控件与样式（6）

- [ ] E1 用到的每个控件都有 Choco 模板（`Button` / `TextBox` / `PasswordBox` / `ProgressBar` / `Expander` / `ComboBox` / `ContextMenu` / `ScrollBar` / `CheckBox` / `RadioButton` / `ToolTip`）
- [ ] E2 行内图标按钮一律 `ChocoIconButton`（32×32），没有手搓
- [ ] E3 页签一律 `ChocoSegmentedTabs`（容器 40 / 项 32），没有用 `PrimaryButton` 冒充
- [ ] E4 徽章一律 `Badge.*`
- [ ] E5 搜索框一律 `ChocoSearchBox`，caret 逻辑只有一份
- [x] E6 全项目 `DisplayMemberPath` 0 命中（3.4 不变量）

## F. 滚动（5）

- [x] F1 `rg "new ScrollViewer"` 只命中 `Controls/ScrollFactories.cs`
- [ ] F2 所有滚动容器 `CanContentScroll = false`、横向 `Disabled`
- [ ] F3 页面级滚动器 `Focusable = false`、`IsTabStop = false`
- [ ] F4 滚轮步长 48（由 `ChocoScrollBehavior` 保证，没有页面自行改）
- [ ] F5 超过 50 行的列表用 `ListBox` + `VirtualizingStackPanel`（实例列表必须已虚拟化）

## G. 交互（8）

- [ ] G1 可点击行的 `Background` 非空、`Focusable = true`、`Cursor = Hand`
- [ ] G2 `Enter` 和 `Space` 都能触发（不是只处理 Enter）
- [ ] G3 行内按钮 `args.Handled = true`，不会触发外层行点击
- [ ] G4 键盘焦点有 2px `BrushOrange300` 描边，鼠标 focus 不显示
- [ ] G5 `AutomationProperties.Name` 挂在交互元素上
- [ ] G6 hover 只改背景 / 边框，位移 ≤ 1px，无缩放，无 Tooltip 弹出，时长 ≤ 160ms
- [ ] G7 没有死按钮（视觉是按钮 → 必须可点）
- [ ] G8 `async void` 事件处理器全部包了 `try/catch`

## H. 状态（6）

- [ ] H1 有骨架屏（延迟 300ms 显示，行高与真行一致，呼吸动画）
- [ ] H2 有空态（插画 + H3 标题 + Small 说明 + 可选主按钮）
- [ ] H3 四种空态文案齐全（无文件夹 / 无实例 / 收藏为空 / 搜索无结果）
- [ ] H4 有错误态（`ChocoBanner(Danger)` + 重试）
- [ ] H5 Toast 在右上角、带左侧 3px 语义色条、4s、可手动关闭
- [ ] H6 加载中不显示「还没有…」这类误导性空态

## I. 布局与响应式（6）

- [ ] I1 可能超长的文本列用 `*`，没有用 `Auto`
- [ ] I2 「图标 + 文本 + 右侧操作」用 `Grid`，没有用横向 `StackPanel` 装可变长文本
- [ ] I3 1024×640 下所有页面无横向裁切（`WindowChecks` 断言通过）
- [ ] I4 1024×640 下无元素重叠、无文字被切
- [ ] I5 `ScrollViewer.Content` 不是定宽元素（不会因滚动条出现而横向裁切）
- [ ] I6 固定宽度符合：源栏 216、搜索 280（窄 220）、排序 190（窄 156）

## J. 验证（5）

- [x] J1 `dotnet build` 0 警告 0 错误
- [x] J2 `WindowChecks` PASS
- [x] J3 `MetadataChecks` PASS（改了下载 / 安装 / 解析时必跑）
- [x] J4 `dotnet publish` 成功，产物位于 `artifacts/publish/win-x64/`
- [x] J5 `MainWindow.xaml.cs` 行数已记录（443 行）

---

## 交付说明模板（回复用户时用）

```
本轮改动：<一句话>
规范依据：<读了哪份文档的哪一节>
涉及文件：<列表，含行数变化>
检查结果：build ✅ / WindowChecks ✅ / MetadataChecks ✅ / publish ✅ / EXE 已替换 ✅
未做 / 遗留：<明确列出，方便下一轮接手>
```

## 2026-12-14 整理更新记录

- 已重新核对：A3（`MainWindow.xaml` 已无内联 `<Button.Template>`）、E6（全项目 `DisplayMemberPath` 0 命中）、B1（`FontSize =` 仅命中 `Controls/Type.cs`）、F1（`new ScrollViewer` 仅命中 `Controls/ScrollFactories.cs`）。
- A4 说明：`DownloadsPage.cs` 与 `InstanceDetailsPage.cs` 已改用 `CreateChocoDialogShell`，当前全项目仅 `Dialogs/DialogShell.cs` 内部通过 `new Window` 构建模态框外壳；A2 中新增的 `Pages/AppearanceSettingsPage.cs` 为 804 行，超出 600 行目标。
- J1–J3 均在本轮整理后重新编译与运行验证通过（Release build 0 警告 0 错误，`WindowChecks` PASS，`MetadataChecks` PASS）；历史 `docs/` 2.0–4.0 规范已归档至 `docs/archive/`。

## 2026-10-27 历史自检记录（归档）

此前检查只验证设置控件存在，漏掉内容与导航重叠，验收结论不充分。本次新增 `CheckSettingsLayoutAsync`，先复现旧版 FAIL，再修复并验证 1024×640、1280×800 两种真实窗口尺寸下全部 6 个设置分区的左右边界、可用宽度和交互控件边界，另检查 Java 长路径与关于状态标签。已检查 WPF 渲染图及窄屏滚动到底部的画面；这些是测试 fixture 的实际控件渲染。此验证仅覆盖设置页，不能据此勾选 I3 / I4 的「所有页面」。
