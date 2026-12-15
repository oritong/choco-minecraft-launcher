# Choco Minecraft Launcher · 实例界面 2.1 补充设计规范

> 本文件是对 `docs/INSTANCE_UI_SPEC.md` 的补充修订，针对当前版本验收反馈中的四类问题：
>
> 1. 收藏必须点击星标一次直接完成，不进入右键菜单；
> 2. 鼠标悬停实例卡片要有明显但不浮夸的强调状态；
> 3. 右键菜单、下拉菜单、滚动条、复选框等原生控件必须统一为 Choco 内置配色；
> 4. 详情页中原生控件和英文枚举值造成的割裂感必须消除。
>
> 本文档与 `INSTANCE_UI_SPEC.md` 冲突时，以本文档为准；本文档未涉及的布局、数据、扫描、实例设置分组等，继续按 `INSTANCE_UI_SPEC.md` 执行。
>
> **2.2 后续修订：** 详情页概览快捷操作、页签、加载器版本、右键「删除该实例」和收藏计数修复见 `docs/INSTANCE_DETAILS_SPEC.md`；该文件与本文件冲突时，以 2.2 为准。
>
> **2.3 后续修订：** 实例列表排序（默认名称自然升序、游戏版本 / 模组加载器 / 最近启动 / 实例来源、方向切换）见 `docs/INSTANCE_LIST_SORT_SPEC.md`；该文件与本文件冲突时，以 2.3 为准。

| 项目 | 内容 |
| --- | --- |
| 文档版本 | 2.1 |
| 日期 | 2026-10-24 |
| 适用代码 | `src\ChocoMinecraftLauncher` |
| 目标框架 | WPF / C# / .NET 9 / Windows x64 |
| 补充范围 | 实例列表、收藏按钮、卡片悬停、右键菜单、ComboBox、ScrollBar、CheckBox、ToolTip、MessageBox |
| 视觉基线 | `docs/UI_DESIGN_SPEC.md` + `docs/INSTANCE_UI_SPEC.md` |
| 验收重点 | 不允许再出现 Windows 原生的白底/灰底/系统蓝高亮 |

---

## 0. 反馈截图与问题定位

三张验收截图已经保存到：

- `artifacts/ui-smoke/current-instance-list-issue.png`
- `artifacts/ui-smoke/current-instance-settings-native-combo.png`
- `artifacts/ui-smoke/current-instance-context-menu-native.png`

### 0.1 图一：实例列表

![实例列表反馈](../artifacts/ui-smoke/current-instance-list-issue.png)

观察到的现象：

- 星标按钮是一个 36px 的文字符号 `☆`，视觉重量太轻，不像一个可以一键操作的按钮。
- 星标与卡片点击区域没有明确隔离；点击星标容易让用户以为进入了某个菜单或详情。
- 列表右侧滚动条是 Windows 原生灰色滚动条，带上下箭头，和奶油色页面完全不协调。
- 实例卡片默认是静态的；鼠标移上去没有背景、边框、阴影或位移变化。
- 目前右键菜单中还有“收藏”项，进一步削弱了星标作为快捷操作的唯一性。

### 0.2 图二：实例详情设置

![实例详情原生下拉反馈](../artifacts/ui-smoke/current-instance-settings-native-combo.png)

观察到的现象：

- “版本隔离”“Java 选择”等下拉框展开后是 Windows 原生白底菜单。
- 当前项使用系统蓝色高亮，和 Choco 的橙/棕/奶油色冲突。
- 下拉项显示 `Inherit / On / Off / Auto` 等英文枚举名，产品语言不统一。
- “收藏此实例”的复选框是原生 Windows 方块，和整体圆角风格不一致。
- 下拉菜单的滚动条同样是原生样式。

### 0.3 图三：右键菜单

![实例右键菜单反馈](../artifacts/ui-smoke/current-instance-context-menu-native.png)

观察到的现象：

- 右键菜单是系统默认的浅灰白菜单，字体、分隔线、圆角、阴影都不属于 Choco。
- “用 VS Code 打开（未接入）”用了不准确的“未接入”文案；应该区分“已安装但未实现”和“电脑未安装 VS Code”。
- 菜单中的“收藏”与行尾星标重复，造成交互路径歧义。
- 菜单没有图标列，操作层级不清晰。

### 0.4 结论

这不是简单地换几个颜色就能解决的问题。需要：

1. 重新定义星标按钮的点击语义和事件路由；
2. 为实例卡片增加真正的 hover 状态；
3. 为 WPF 的原生 `ContextMenu`、`MenuItem`、`ComboBox`、`ComboBoxItem`、`ScrollBar`、`CheckBox`、`ToolTip` 提供完整的自定义模板；
4. 把详情页枚举值改成中文显示，底层仍存枚举。

---

## 1. 设计目标

### 1.1 总体目标

- 让用户一眼看出“星标 = 一键收藏”，而不是“星标 = 打开菜单”。
- 鼠标扫过实例列表时，当前行有清晰、温暖、轻量的强调。
- 所有浮层（右键菜单、下拉菜单、Tooltip）看起来像 Choco 自己的一部分，而不是 Windows 系统控件。
- 所有滚动条、复选框、单选框、下拉箭头都使用同一套暖色 token。
- 不改变已经确认的信息架构、数据模型和 P0/P1 范围。

### 1.2 三条交互原则

1. **高频动作直接做**：收藏是高频、低风险动作，点击星标立即完成，不经过菜单、不打开详情。
2. **悬停是预览，不是状态**：hover 只表达“这一行可以点”，不改变选中、不触发数据写入。
3. **浮层统一表面**：所有 Popup 使用同一张奶油色“纸”，统一的圆角、边框、阴影和橙色高亮。

### 1.3 必须禁止

- 禁止 `SystemColors.HighlightBrush`、`SystemColors.ControlBrush` 等系统色出现在实例 UI。
- 禁止原生 `ContextMenu` 默认模板直接显示。
- 禁止原生 `ComboBox` 的白色下拉框和蓝色选中条。
- 禁止在菜单里出现“收藏”作为主要入口。
- 禁止只把控件 `Opacity` 调低来表示禁用；必须有颜色、徽章、Tooltip 三层区分。
- 禁止用 `MessageBox` 承载实例页面的表单错误；改用统一风格的自定义弹窗。

---

## 2. 新增设计 Token

### 2.1 颜色

在 `App.xaml` 中补充以下 brush（命名可按项目现有规则调整，但值必须一致）：

| Token | 值 | 用途 |
| --- | --- | --- |
| `BrushSurfaceHover` | `#FDF4E8` | 卡片 hover 的暖奶油底，比页面底色更有“被点亮”感 |
| `BrushSurfacePressed` | `#F3E6D2` | 卡片按下态 |
| `BrushBorderHover` | `#FBBE7E` | hover 边框，`Orange300` |
| `BrushBorderFocus` | `#F08A24` | 键盘焦点、展开态边框，`Orange500` |
| `BrushMenuHover` | `#FDEBD7` | 菜单/下拉项 hover，`Orange100` |
| `BrushMenuSelected` | `#FDD9B4` | 菜单/下拉项选中，`Orange200` |
| `BrushMenuDisabledText` | `#96704F` | 禁用菜单文字，`Cocoa400` |
| `BrushMenuDisabledIcon` | `#B99272` | 禁用菜单图标，`Cocoa300` |
| `BrushMenuBadgeSurface` | `#F3E6D2` | 「未安装」徽章底，`Cream200` |
| `BrushScrollThumb` | `#99B99272` | 滚动条滑块，`Cocoa300` 60% 透明 |
| `BrushScrollThumbHover` | `#CC96704F` | 滚动条滑块 hover，`Cocoa400` 80% 透明 |
| `BrushScrollTrack` | `#00E9D8BE` | 滚动条轨道透明 |
| `BrushMenuBorder` | `#E9D8BE` | 菜单/下拉外边框，`Cream300` |

如果项目已有 `BrushCream100` / `BrushCream200` / `BrushOrange100` / `BrushOrange200` / `BrushOrange300` / `BrushCocoa300` / `BrushCocoa400`，优先复用，不要重复造 token。新增 token 主要用于语义命名和后续换肤。

### 2.2 阴影

| Token | 参数 | 用途 |
| --- | --- | --- |
| `ShadowHover` | 颜色 `#3A261A`，Blur 18，Depth 5，Opacity 0.10，Direction 270 | 实例卡片 hover |
| `ShadowMenu` | 颜色 `#3A261A`，Blur 22，Depth 6，Opacity 0.16，Direction 270 | 右键菜单、下拉菜单 |
| `ShadowFocus` | 颜色 `#F08A24`，Blur 10，Depth 0，Opacity 0.35 | 键盘焦点 / 打开态柔光 |

WPF 的 `DropShadowEffect` 如果作为共享资源被多个控件使用，必须确保已冻结；如果某个控件需要动画，使用独立实例，避免修改共享 effect 影响其他控件。

### 2.3 圆角与尺寸

| 元素 | 规格 |
| --- | --- |
| 菜单外框 | 圆角 12 |
| 菜单内边距 | 6 |
| 菜单项 | 高 36，圆角 8，左右内边距 10 |
| 下拉框闭合态 | 高 40，圆角 12 |
| 下拉菜单外框 | 圆角 12，内边距 6，最大高度 280 |
| 下拉选项 | 高 36，圆角 8，左右内边距 10 |
| 滚动条宽/高 | 10px |
| 滚动条滑块 | 圆角 5，最小长度 32 |
| 复选框 | 18×18，圆角 6 |
| Tooltip | 圆角 8，内边距 6×8 |

---

## 3. 收藏：一次点击，直接完成

### 3.1 交互定义

**左键单击星标 = 立即切换收藏状态。**

不打开右键菜单，不打开详情页，不弹出确认框，不要求二次点击。

行为：

1. 点击瞬间切换按钮视觉（空心星 → 实心星）。
2. 立即写入 `library.json`。
3. 立即更新“收藏夹”计数。
4. 如果当前在“收藏夹”视图，取消收藏后该行淡出并移除。
5. 如果当前在“全部实例”视图，收藏后只更新星标和左侧「收藏夹」计数，不按“收藏优先”置顶，也不复制一行；排序规则以 `docs/INSTANCE_LIST_SORT_SPEC.md` 为准。
6. 写入失败则回滚视觉状态，并 Toast「收藏失败，请重试」。

### 3.2 星标按钮规格

| 属性 | 未收藏 | 已收藏 |
| --- | --- | --- |
| 尺寸 | 38×38 | 38×38 |
| 图标 | 20px 空心星 | 20px 实心星 |
| 图标色 | `BrushCocoa400` | `BrushOrange500` |
| 背景 | 透明 | `BrushOrange100` |
| 边框 | 1px 透明 | 1px `BrushOrange200` |
| hover 背景 | `BrushCream200` | `BrushOrange200` |
| hover 边框 | `BrushCream300` | `BrushOrange300` |
| 按下 | 背景 `BrushCream300` | 背景 `BrushOrange300` |
| Tooltip | 「收藏」 | 「取消收藏」 |
| Automation Name | `收藏 {实例名}` | `取消收藏 {实例名}` |

视觉要求：

- 使用矢量星形 Path，不使用 `★` / `☆` 文本字符；文本字符在不同字体下大小和基线不一致。
- 未收藏时虽然图标是次级色，但按钮仍有可见的 1px 透明边框，hover 时出现背景，确保用户知道它是按钮。
- 已收藏时橙底浅橙，不要使用大面积高饱和橙色；橙色面积仍控制在整屏 10% 以内。
- 按钮与“更多”按钮间距 4，与行右边缘间距 12。

### 3.3 点击事件隔离（必须）

当前实现中星标是卡片内部的一个 `Button`，卡片本身有 `MouseLeftButtonUp` 打开详情。必须保证：

```csharp
private static bool IsInsideButton(DependencyObject? source)
{
    while (source is not null)
    {
        if (source is ButtonBase) return true;
        source = VisualTreeHelper.GetParent(source);
    }
    return false;
}

card.MouseLeftButtonUp += (_, e) =>
{
    if (e.OriginalSource is DependencyObject source && IsInsideButton(source))
        return;
    OpenInstanceDetails(instance);
};
```

星标自己：

```csharp
favorite.Click += async (_, e) =>
{
    e.Handled = true;
    await ToggleFavoriteAsync(instance);
};
```

“更多”按钮同理：

- 点击“更多”只打开菜单，不进入详情。
- 右键整行打开菜单。
- 右键星标也允许冒泡到行菜单，但左键必须直接切换收藏。
- 卡片上的 `ContextMenu` 不能拦截左键点击；不要让星标打开 `ContextMenu`。

### 3.4 收藏反馈

- 星标切换动画：0.85 → 1.12 → 1，160ms，`CubicEase`；初次绑定不做动画。
- 收藏夹计数在左侧栏即时更新，字体使用 tabular-nums，避免数字跳动。
- 不弹成功 Toast；星标填充 + 计数变化已经足够。
- 失败时 Toast，且星标恢复原状。
- 屏幕阅读器通过 `AutomationProperties.LiveSetting="Polite"` 播报「已收藏 {实例名}」/「已取消收藏 {实例名}」。

### 3.5 右键菜单中的“收藏”项

**删除。** 右键菜单不再提供“收藏 / 取消收藏”。收藏只通过行尾星标和详情页收藏复选框完成。

理由：

- 用户反馈已经明确指出“收藏应该点击一下直接加入，而不是跳进右键菜单”。
- 星标是高频入口，右键菜单是低频操作集合；重复入口只会让用户犹豫。
- 删除后右键菜单更短、更聚焦于“启动、改名、打开、VS Code、设置、复制路径”。

### 3.6 收藏验收

- [ ] 左键点星标一次，星标变成实心橙色，收藏夹计数 +1。
- [ ] 不打开右键菜单，不进入详情页，不触发行点击。
- [ ] 再次点击一次，取消收藏，计数 -1。
- [ ] 在收藏夹视图中取消收藏，行淡出，空状态出现。
- [ ] 重启应用后收藏状态保留。
- [ ] 星标按钮可用键盘 Space / Enter 操作。
- [ ] 星标有 Tooltip 和 Automation Name。

---

## 4. 实例卡片 hover 强调

### 4.1 设计目标

鼠标在卡片上时，用户应该感到“这张卡片被点亮了，可以点击”，但不要出现明显位移、闪烁或彩色描边噪音。

强调层级从弱到强：

```text
静态卡片
  → 鼠标悬停：暖色底 + 橙色细边框 + 柔和阴影 + 轻微上浮 + 左侧橙色细条
  → 鼠标按下：底色加深，阴影收回，位移归零
  → 键盘焦点：橙色焦点柔光 + 橙色边框
  → 收藏：星标高亮（不改变整行底色）
```

### 4.2 状态规格

| 状态 | 背景 | 边框 | 阴影 | 位移 | 左侧强调条 |
| --- | --- | --- | --- | --- | --- |
| 默认 | `BrushCream50` | 1px `BrushCream300` | 无 | 0 | 透明 |
| Hover | `BrushSurfaceHover` `#FDF4E8` | 1px `BrushBorderHover` `#FBBE7E` | `ShadowHover` | `TranslateY(-1px)` | 3px `BrushOrange500`，透明度 100% |
| Pressed | `BrushSurfacePressed` `#F3E6D2` | 1px `BrushOrange400` | 无 / `ShadowSmall` | 0 | 3px `BrushOrange500` |
| Keyboard focus | `BrushCream50` 或 hover 色 | 1px `BrushOrange500` | `ShadowFocus` | 0 | 3px `BrushOrange500` |
| Broken | `BrushCream50` | 1px `BrushCream300` | 无 | 0 | 警告色仅出现在徽章 |
| Broken hover | `BrushCream100` | 1px `BrushCocoa300` | `ShadowSmall` | 0 | 无橙色条 |

注意：

- **边框始终 1px**，不要在 hover 时改成 2px，否则会触发布局跳动。
- Hover 的位移最多 1px，不要做 4px 以上的“卡片跳起来”，否则列表滚动时会显得晕。
- 左侧强调条用预留 3px 列的 Grid 实现，默认透明；不要通过增加 Margin 实现，避免行宽变化。
- 圆角保持 16，与现有 `CardBorder` 一致。

### 4.3 行内其他 hover 联动

| 元素 | 默认 | 行 hover 时 |
| --- | --- | --- |
| 实例图标 | `BrushOrange100` 底 | `BrushOrange200` 底，图标不变 |
| 星标按钮 | 透明底 | `BrushCream200` 底，图标仍按收藏状态 |
| 更多按钮 | 40% 透明度 | 100% 透明度，背景 `BrushCream200` |
| 实例名 | `BrushTextPrimary` | 不变 |
| 副标题 | `BrushTextSecondary` | 可提升到 `BrushTextPrimary` 80% 或保持不变 |
| 加载器徽章 | 原色 | 不变；不要跟着整行变橙 |

### 4.4 WPF 实现建议

推荐用自定义 `ContentControl` / `InstanceCard` + `ControlTemplate`，而不是在 code-behind 里手动监听 `MouseEnter` / `MouseLeave`：

```xml
<Style x:Key="InstanceCardStyle" TargetType="{x:Type local:InstanceCard}">
  <Setter Property="Background" Value="{StaticResource BrushCream50}" />
  <Setter Property="BorderBrush" Value="{StaticResource BrushCream300}" />
  <Setter Property="BorderThickness" Value="1" />
  <Setter Property="Padding" Value="14,14,12,14" />
  <Setter Property="Margin" Value="2,0,2,10" />
  <Setter Property="RenderTransformOrigin" Value="0.5,0.5" />
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="{x:Type local:InstanceCard}">
        <Grid>
          <Border x:Name="ShadowHost"
                  Background="{TemplateBinding Background}"
                  BorderBrush="{TemplateBinding BorderBrush}"
                  BorderThickness="{TemplateBinding BorderThickness}"
                  CornerRadius="16"
                  Padding="{TemplateBinding Padding}">
            <Grid>
              <Grid.ColumnDefinitions>
                <ColumnDefinition Width="3" />
                <ColumnDefinition Width="*" />
              </Grid.ColumnDefinitions>
              <Border x:Name="HoverAccent"
                      Width="3"
                      CornerRadius="2"
                      Background="{StaticResource BrushOrange500}"
                      Opacity="0"
                      Margin="0,8,0,8"
                      HorizontalAlignment="Left" />
              <ContentPresenter Grid.Column="1"
                                Content="{TemplateBinding Content}"
                                ContentTemplate="{TemplateBinding ContentTemplate}" />
            </Grid>
          </Border>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property="IsMouseOver" Value="True">
            <Setter TargetName="ShadowHost" Property="Background"
                    Value="{StaticResource BrushSurfaceHover}" />
            <Setter TargetName="ShadowHost" Property="BorderBrush"
                    Value="{StaticResource BrushBorderHover}" />
            <Setter TargetName="ShadowHost" Property="Effect"
                    Value="{StaticResource ShadowHover}" />
            <Setter TargetName="HoverAccent" Property="Opacity" Value="1" />
            <Setter TargetName="ShadowHost" Property="RenderTransform">
              <Setter.Value>
                <TranslateTransform Y="-1" />
              </Setter.Value>
            </Setter>
          </Trigger>
          <Trigger Property="IsKeyboardFocusWithin" Value="True">
            <Setter TargetName="ShadowHost" Property="BorderBrush"
                    Value="{StaticResource BrushOrange500}" />
            <Setter TargetName="ShadowHost" Property="Effect"
                    Value="{StaticResource ShadowFocus}" />
            <Setter TargetName="HoverAccent" Property="Opacity" Value="1" />
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
```

如果实现 `Pressed` 状态，自定义 `InstanceCard` 需要提供自己的 `IsPressed` 依赖属性（`ContentControl` 本身没有 `IsPressed`），或用 `PreviewMouseLeftButtonDown` / `Up` 临时切换背景；不要直接在标准 `ContentControl` 上写 `Trigger Property="IsPressed"`，否则 XAML 会报错。`Pressed` 属于细节反馈，不影响 hover 验收。

如果暂时不引入 `InstanceCard` 自定义控件，可以用 `Border` + `Style.Triggers` 实现同样的视觉，但必须给 `Border` 外层留出 2px 边距，防止 `DropShadowEffect` 被父容器裁切。

### 4.5 不要做的 hover

- 不改变行高、字号、内边距。
- 不把整行背景变成品牌橙色。
- 不让卡片缩放超过 1.01，不要用 3D 旋转。
- 不在 hover 时弹出 Tooltip（Tooltip 只在悬停 600ms 后出现，且不能遮挡下一行）。
- 不在 hover 时刷新数据或触发扫描。

### 4.6 应覆盖的卡片

- 实例列表的每一行。
- 首页“我的实例”卡片。
- 空状态中的可选卡片（如无）。
- 实例源栏的文件夹项使用更轻的 hover：`BrushCream200` 背景 + `BrushOrange300` 左侧点，不使用大阴影。

### 4.7 Hover 验收

- [ ] 鼠标移入卡片：背景、边框、阴影、左侧橙条、星标/更多按钮同时响应。
- [ ] 鼠标移出：全部恢复默认，无残留阴影。
- [ ] 快速扫过 10 行，只有当前行高亮，无闪烁。
- [ ] 滚动列表时，hover 不粘滞在旧位置。
- [ ] 键盘 Tab 到行时，用焦点态而不是 hover 态。
- [ ] 1024×640 下阴影不裁切，行高不变。

---

## 5. 浮层统一表面（Popup Surface）

### 5.1 适用范围

以下所有浮层必须使用同一套表面样式：

- 实例右键菜单。
- 文件夹右键菜单。
- 旧版条目右键菜单。
- ComboBox 下拉菜单。
- ToolTip。
- 后续的筛选下拉、排序下拉、更多操作菜单。
- 后续的自动完成 / 建议列表。

### 5.2 表面规格

| 属性 | 规格 |
| --- | --- |
| 背景 | `BrushCream50` `#FFFAF1` |
| 边框 | 1px `BrushCream300` `#E9D8BE` |
| 圆角 | 12 |
| 内边距 | 6 |
| 阴影 | `ShadowMenu` |
| 最小宽度 | 菜单 264（2.2 起，为「删除该实例」留出快捷键提示空间；原 248）；ComboBox 跟随触发器宽度 |
| 最大高度 | 菜单不限（超过屏幕自动滚动）；ComboBox 280 |
| 文本 | `BrushTextPrimary`，13/500 |
| 图标 | 18px，`BrushCocoa500` / 当前状态色 |
| 高亮 | `BrushMenuHover` `#FDEBD7` |
| 选中 | `BrushMenuSelected` `#FDD9B4` |
| 分割线 | 1px `BrushCream300`，上下 4px |

### 5.3 浮层通用规则

- 不使用系统 `SystemColors.MenuBrush` / `MenuHighlightBrush`。
- 不使用系统蓝色焦点框。
- 菜单项默认 36 高；不要用 28 或 32，中文 13px 会显得拥挤。
- 菜单项 hover 使用 `BrushMenuHover`，不要用 `BrushCream200`（对比度太弱，菜单里看不清）。
- 菜单项按下使用 `BrushMenuSelected`。
- 菜单打开时，`Popup` 的 `AllowsTransparency=True`、`HasDropShadow=False`（阴影由内部 Border 绘制），防止系统再叠一层灰色边框。
- 菜单边缘距离屏幕至少 8px；WPF `ContextMenu` 自带屏幕边缘翻转，不要手写屏幕坐标。
- 所有菜单/下拉打开动画 100–120ms 淡入 + 4px 位移；关闭立即，不做长动画。

---

## 6. 右键菜单主题化

### 6.1 新菜单结构

删除“收藏”项后，实例右键菜单固定为：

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

顺序和分组固定：

1. 启动（单独一组，最高优先级）。
2. 编辑与打开（改名、打开文件夹、VS Code）。
3. 详情与复制（实例设置、复制路径）。
4. 危险操作（删除该实例，浅红底，独立成组）。

删除项的具体样式、二次确认和 `Shift + 左键` 行为见 `docs/INSTANCE_DETAILS_SPEC.md` §6；本节只负责菜单表面主题化。

### 6.2 菜单项布局

每一行 `MenuItem` 使用统一 Grid：

```text
[ 20px 图标列 ][ 文字 * ][ 右侧 accessory Auto ]
```

| 元素 | 规格 |
| --- | --- |
| 高度 | 36 |
| 左右内边距 | 10 |
| 图标列 | 20 |
| 图标尺寸 | 18 |
| 图标颜色 | `BrushCocoa500`；危险项 `BrushDanger` |
| 文字 | 13/500 `BrushTextPrimary` |
| 文字超长 | 省略 + Tooltip |
| 右侧 accessory | 「未安装」徽章 / 「路径不存在」徽章 / 快捷键 |
| 行间距 | 2 |
| 圆角 | 8 |

### 6.3 菜单项状态

| 状态 | 背景 | 文字 | 图标 | 备注 |
| --- | --- | --- | --- | --- |
| 默认 | 透明 | `BrushTextPrimary` | `BrushCocoa500` | — |
| Hover | `BrushMenuHover` | `BrushTextPrimary` | `BrushOrange700` | 左侧 2px 橙色指示条可选 |
| 键盘高亮 | `BrushMenuHover` | `BrushTextPrimary` | `BrushOrange700` | 与 hover 相同 |
| 按下 | `BrushMenuSelected` | `BrushTextPrimary` | `BrushOrange700` | — |
| 禁用 | 透明 | `BrushMenuDisabledText` | `BrushMenuDisabledIcon` | 无 hover、无按下 |
| 危险 | 透明 | `BrushDanger` | `BrushDanger` | hover 底 `BrushDangerSoft` |

### 6.4 菜单外框模板

```xml
<Style x:Key="ChocoContextMenu" TargetType="{x:Type ContextMenu}">
  <Setter Property="Background" Value="{StaticResource BrushCream50}" />
  <Setter Property="BorderBrush" Value="{StaticResource BrushCream300}" />
  <Setter Property="BorderThickness" Value="1" />
  <Setter Property="Padding" Value="6" />
  <Setter Property="HasDropShadow" Value="False" />
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="{x:Type ContextMenu}">
        <Border x:Name="Root"
                Background="{TemplateBinding Background}"
                BorderBrush="{TemplateBinding BorderBrush}"
                BorderThickness="{TemplateBinding BorderThickness}"
                CornerRadius="12"
                Padding="{TemplateBinding Padding}"
                Margin="0,0,8,8"
                Effect="{StaticResource ShadowMenu}"
                SnapsToDevicePixels="True">
          <ScrollViewer CanContentScroll="True"
                        VerticalScrollBarVisibility="Auto"
                        HorizontalScrollBarVisibility="Disabled">
            <ItemsPresenter />
          </ScrollViewer>
        </Border>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
```

`ContextMenu` 默认模板的 `Popup` 可能仍会绘制系统边框，因此 `HasDropShadow=False` 并让内部 `Border` 负责阴影；如果仍有 1px 灰边，检查 `ContextMenu` 是否被局部样式覆盖，或把 `Popup` 的 `AllowsTransparency` 打开。

### 6.5 菜单项模板示意

```xml
<Style x:Key="ChocoMenuItem" TargetType="{x:Type MenuItem}">
  <Setter Property="Foreground" Value="{StaticResource BrushTextPrimary}" />
  <Setter Property="FontSize" Value="13" />
  <Setter Property="Height" Value="36" />
  <Setter Property="Padding" Value="10,0" />
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="{x:Type MenuItem}">
        <Border x:Name="Root" Background="Transparent" CornerRadius="8" Padding="{TemplateBinding Padding}">
          <Grid>
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width="20" />
              <ColumnDefinition Width="*" />
              <ColumnDefinition Width="Auto" />
            </Grid.ColumnDefinitions>
            <ContentPresenter Grid.Column="0"
                              ContentSource="Icon"
                              Width="18" Height="18"
                              VerticalAlignment="Center" />
            <ContentPresenter Grid.Column="1"
                              ContentSource="Header"
                              Margin="8,0,0,0"
                              VerticalAlignment="Center"
                              RecognizesAccessKey="True" />
            <ContentPresenter Grid.Column="2"
                              ContentSource="Tag"
                              VerticalAlignment="Center" />
          </Grid>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property="IsHighlighted" Value="True">
            <Setter TargetName="Root" Property="Background" Value="{StaticResource BrushMenuHover}" />
          </Trigger>
          <Trigger Property="IsPressed" Value="True">
            <Setter TargetName="Root" Property="Background" Value="{StaticResource BrushMenuSelected}" />
          </Trigger>
          <Trigger Property="IsEnabled" Value="False">
            <Setter Property="Foreground" Value="{StaticResource BrushMenuDisabledText}" />
            <Setter TargetName="Root" Property="Background" Value="Transparent" />
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
```

注意：

- `Tag` 不是 WPF `MenuItem` 默认显示的属性；如果实现 accessory 徽章，建议在 `Header` 里放一个 Grid 同时包含文字和徽章，或者自定义 `ChocoMenuItem` 增加 `Accessory` 依赖属性。不要为了省事把徽章直接塞进 Header 字符串。
- 菜单图标如果是 `Path`，把 `Stroke` 绑定到 `MenuItem.Foreground`（`RelativeSource AncestorType=MenuItem`），否则禁用态的图标不会跟着变灰。
- 如果使用自定义 `Accessory`，模板中放 `ContentPresenter ContentSource="Accessory"`。
- `MenuItem` 的子菜单箭头和子菜单 `Popup` 当前菜单不需要；如果后续有子菜单，沿用同一个 `ChocoContextMenu` 表面样式。

### 6.6 VS Code 菜单项

- 文案：`用 VS Code 打开`。
- 已安装：启用，图标 `</>`，无 accessory。
- 未安装：禁用，右侧显示 `未安装` 徽章：
  - 背景 `BrushMenuBadgeSurface`。
  - 文字 `BrushMenuDisabledText`，11/500。
  - 圆角 6，内边距 5×2。
  - Tooltip：`未检测到 Visual Studio Code。安装后重启 Choco，或在「设置 → 工具」中指定 Code.exe。`
  - `ToolTipService.ShowOnDisabled="True"`。
- 不再使用「未接入」文案。当前反馈中的 `用 VS Code 打开（未接入）` 必须改为按检测结果显示 `未安装`，已安装时直接可用。
- 点击已经安装的项：
  - `Code.exe --reuse-window "<实例目录>"`。
  - 失败时 Toast「无法启动 VS Code，请在设置中检查路径」，并重新检测。

### 6.7 右键菜单验收

- [ ] 右键实例行，菜单是奶油底、暖棕文字、橙色 hover，不是系统白/灰菜单。
- [ ] 菜单无系统蓝色高亮、无系统边框、无系统勾选标记。
- [ ] 菜单项高 36，图标列对齐，文字和图标垂直居中。
- [ ] “启动该实例”在菜单顶部，视觉权重最高。
- [ ] “用 VS Code 打开”在未安装时禁用、显示「未安装」徽章、Tooltip 可读、键盘跳过。
- [ ] 文件夹右键菜单和旧版条目菜单使用同一套样式。
- [ ] 菜单阴影不被窗口边缘裁切。

---

## 7. ComboBox / 下拉菜单主题化

### 7.1 当前问题

图二中的下拉菜单是 WPF `ComboBox` 默认模板：

- 白底。
- 系统蓝色选中条。
- 默认灰色边框和滚动条。
- 显示 `Inherit / On / Off / Auto` 英文枚举。

### 7.2 闭合态

| 状态 | 背景 | 边框 | 文字 | 箭头 |
| --- | --- | --- | --- | --- |
| 默认 | `BrushCream50` | 1px `BrushCream300` | `BrushTextPrimary` | `BrushCocoa500` |
| Hover | `BrushSurfaceHover` | 1px `BrushCream400` | `BrushTextPrimary` | `BrushCocoa600` |
| Open / Focus | `BrushCream50` | 1px `BrushOrange500` | `BrushTextPrimary` | `BrushOrange600`，可旋转 180° |
| Disabled | `BrushCream200` | 1px `BrushCream300` | `BrushCocoa300` | `BrushCocoa300` |

尺寸：

- 高 40，圆角 12。
- 左右内边距 12。
- 箭头区域 28×28，居中。
- 下拉框宽度与控件宽度一致；不要出现比控件窄的下拉。

### 7.3 下拉面板

- 背景 `BrushCream50`，边框 `BrushCream300`，圆角 12，内边距 6。
- 阴影 `ShadowMenu`。
- 与触发器间距 4px。
- `MaxDropDownHeight = 280`。
- 选项超过高度时显示自定义滚动条（§8）。
- 打开/关闭动画 100ms fade + 4px slide。
- `Popup` 不显示系统阴影或系统边框。

### 7.4 下拉选项

| 状态 | 背景 | 文字 | 左侧标记 |
| --- | --- | --- | --- |
| 默认 | 透明 | `BrushTextPrimary` | 无 |
| Hover | `BrushMenuHover` | `BrushTextPrimary` | 无 |
| 选中 | `BrushMenuSelected` | `BrushOrange700`，600 | 勾选图标或 3px 橙色竖条 |
| 选中 + hover | `BrushOrange200` | `BrushOrange700` | 勾选图标 |
| 禁用 | 透明 | `BrushCocoa300` | 无 |

选项高 36，圆角 8，左右内边距 10。文字 13/400；选中时 13/600。不要用系统蓝色。

### 7.5 中文枚举值（必须修正）

当前详情页直接绑定 `Enum.GetNames<T>()`，导致 `Inherit / On / Off / Auto`。必须改成显示中文，底层保存枚举。

建议定义：

```csharp
public sealed record SettingOption<T>(string Label, T Value);

public static class SettingOptions
{
    public static readonly IReadOnlyList<SettingOption<InheritChoice>> Inherit =
    [
        new("跟随全局", InheritChoice.Inherit),
        new("开启", InheritChoice.On),
        new("关闭", InheritChoice.Off)
    ];

    public static readonly IReadOnlyList<SettingOption<JavaMode>> Java =
    [
        new("自动选择", JavaMode.Auto),
        new("自动选择指定版本", JavaMode.VersionRange),
        new("使用实例文件夹中的 Java", JavaMode.InstanceBundled),
        new("使用指定的 Java", JavaMode.CustomPath)
    ];

    public static readonly IReadOnlyList<SettingOption<MemoryMode>> Memory =
    [
        new("跟随全局", MemoryMode.Inherit),
        new("自动配置", MemoryMode.Auto),
        new("自定义", MemoryMode.Custom)
    ];

    public static readonly IReadOnlyList<SettingOption<GcMode>> Gc =
    [
        new("跟随全局", GcMode.Inherit),
        new("自动", GcMode.Auto),
        new("G1GC", GcMode.G1),
        new("ZGC", GcMode.Zgc),
        new("自定义", GcMode.Custom)
    ];
}
```

ComboBox 绑定：

```xml
<ComboBox ItemsSource="{Binding InheritOptions}"
          DisplayMemberPath="Label"
          SelectedValuePath="Value"
          SelectedValue="{Binding Settings.VersionIsolation}" />
```

映射表：

| 枚举 | 显示 |
| --- | --- |
| `Inherit` | 跟随全局 |
| `On` | 开启 |
| `Off` | 关闭 |
| `Auto` | 自动 / 自动选择（按字段上下文） |
| `VersionRange` | 自动选择指定版本 |
| `InstanceBundled` | 使用实例文件夹中的 Java |
| `CustomPath` | 使用指定的 Java |
| `MemoryMode.Auto` | 自动配置 |
| `MemoryMode.Custom` | 自定义 |
| `GcMode.G1` | G1GC |
| `GcMode.Zgc` | ZGC |

### 7.6 ComboBox 模板示意

```xml
<Style x:Key="ChocoComboBox" TargetType="{x:Type ComboBox}">
  <Setter Property="Height" Value="40" />
  <Setter Property="Padding" Value="12,0" />
  <Setter Property="Background" Value="{StaticResource BrushCream50}" />
  <Setter Property="BorderBrush" Value="{StaticResource BrushCream300}" />
  <Setter Property="BorderThickness" Value="1" />
  <Setter Property="Foreground" Value="{StaticResource BrushTextPrimary}" />
  <Setter Property="FontSize" Value="13" />
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="{x:Type ComboBox}">
        <Grid>
          <ToggleButton x:Name="Toggle"
                        Focusable="False"
                        ClickMode="Press"
                        Background="{TemplateBinding Background}"
                        BorderBrush="{TemplateBinding BorderBrush}"
                        BorderThickness="{TemplateBinding BorderThickness}"
                        Padding="{TemplateBinding Padding}"
                        IsChecked="{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}">
            <ToggleButton.Template>
              <ControlTemplate TargetType="{x:Type ToggleButton}">
                <Border x:Name="Chrome"
                        Background="{TemplateBinding Background}"
                        BorderBrush="{TemplateBinding BorderBrush}"
                        BorderThickness="{TemplateBinding BorderThickness}"
                        CornerRadius="12">
                  <Grid>
                    <ContentPresenter Margin="{TemplateBinding Padding}"
                                      VerticalAlignment="Center"
                                      HorizontalAlignment="Left"
                                      Content="{Binding SelectionBoxItem, RelativeSource={RelativeSource AncestorType=ComboBox}}"
                                      ContentTemplate="{Binding SelectionBoxItemTemplate, RelativeSource={RelativeSource AncestorType=ComboBox}}" />
                    <Path x:Name="Arrow"
                          Width="10" Height="6"
                          HorizontalAlignment="Right"
                          VerticalAlignment="Center"
                          Margin="0,0,12,0"
                          Data="M 0 0 L 5 5 L 10 0"
                          Stroke="{StaticResource BrushCocoa500}"
                          StrokeThickness="1.5" />
                  </Grid>
                </Border>
                <ControlTemplate.Triggers>
                  <Trigger Property="IsMouseOver" Value="True">
                    <Setter TargetName="Chrome" Property="Background" Value="{StaticResource BrushSurfaceHover}" />
                    <Setter TargetName="Chrome" Property="BorderBrush" Value="{StaticResource BrushCream400}" />
                  </Trigger>
                  <Trigger Property="IsChecked" Value="True">
                    <Setter TargetName="Chrome" Property="BorderBrush" Value="{StaticResource BrushOrange500}" />
                    <Setter TargetName="Arrow" Property="Stroke" Value="{StaticResource BrushOrange600}" />
                  </Trigger>
                </ControlTemplate.Triggers>
              </ControlTemplate>
            </ToggleButton.Template>
          </ToggleButton>
          <Popup x:Name="PART_Popup"
                 Placement="Bottom"
                 VerticalOffset="4"
                 AllowsTransparency="True"
                 StaysOpen="False"
                 IsOpen="{TemplateBinding IsDropDownOpen}">
            <Border Background="{StaticResource BrushCream50}"
                    BorderBrush="{StaticResource BrushCream300}"
                    BorderThickness="1"
                    CornerRadius="12"
                    Padding="6"
                    Margin="0,0,8,8"
                    Effect="{StaticResource ShadowMenu}"
                    MinWidth="{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}"
                    MaxHeight="280">
              <ScrollViewer VerticalScrollBarVisibility="Auto"
                            HorizontalScrollBarVisibility="Disabled">
                <ItemsPresenter />
              </ScrollViewer>
            </Border>
          </Popup>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property="IsEnabled" Value="False">
            <Setter TargetName="Toggle" Property="Background" Value="{StaticResource BrushCream200}" />
            <Setter Property="Foreground" Value="{StaticResource BrushCocoa300}" />
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>

<Style x:Key="ChocoComboBoxItem" TargetType="{x:Type ComboBoxItem}">
  <Setter Property="Height" Value="36" />
  <Setter Property="Padding" Value="10,0" />
  <Setter Property="Margin" Value="0,1" />
  <Setter Property="Foreground" Value="{StaticResource BrushTextPrimary}" />
  <Setter Property="FontSize" Value="13" />
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="{x:Type ComboBoxItem}">
        <Border x:Name="Root" Background="Transparent" CornerRadius="8" Padding="{TemplateBinding Padding}">
          <Grid>
            <Grid.ColumnDefinitions>
              <ColumnDefinition Width="18" />
              <ColumnDefinition Width="*" />
            </Grid.ColumnDefinitions>
            <Path x:Name="Check"
                  Width="12" Height="10"
                  Data="M 0 5 L 4 9 L 11 0"
                  Stroke="{StaticResource BrushOrange700}"
                  StrokeThickness="1.8"
                  Visibility="Hidden"
                  VerticalAlignment="Center" />
            <ContentPresenter Grid.Column="1" VerticalAlignment="Center" />
          </Grid>
        </Border>
        <ControlTemplate.Triggers>
          <Trigger Property="IsHighlighted" Value="True">
            <Setter TargetName="Root" Property="Background" Value="{StaticResource BrushMenuHover}" />
          </Trigger>
          <Trigger Property="IsSelected" Value="True">
            <Setter TargetName="Root" Property="Background" Value="{StaticResource BrushMenuSelected}" />
            <Setter TargetName="Check" Property="Visibility" Value="Visible" />
            <Setter Property="Foreground" Value="{StaticResource BrushOrange700}" />
            <Setter Property="FontWeight" Value="SemiBold" />
          </Trigger>
          <Trigger Property="IsEnabled" Value="False">
            <Setter Property="Foreground" Value="{StaticResource BrushCocoa300}" />
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
```

实现提示：

- 当前代码是用 `new ComboBox { Height = 34, ... }` 创建的，局部 `Height` 会覆盖样式。改为 `Style = (Style)FindResource("ChocoComboBox")`，不要在局部设置 `Background`、`BorderBrush`、`Height`。
- 所有 ComboBox 使用 `ItemsSource` + `DisplayMemberPath="Label"` + `SelectedValuePath="Value"`，不要直接 `Enum.GetNames`。
- 如果项目暂时不想引入 `SettingOption<T>`，至少用一个 `Dictionary<Enum,string>` 或转换器把显示文案映射为中文；禁止英文枚举直接出现在 UI。
- `ComboBox` 需要 `IsTextSearchEnabled="True"` 保持键盘首字母跳转；非可编辑。
- 下拉打开时，选中项要滚动到可见位置（WPF 默认行为，确保自定义模板没有丢失）。
- `Popup` 的 `MinWidth` 绑定可能需要在 `Loaded` 后更新；如果宽度不对，监听 `ActualWidth` 变化并设置 `Popup.Width`，不要在 XAML 里写死 200。

### 7.7 下拉验收

- [ ] 详情页所有 ComboBox 都是奶油底、暖棕字、橙色 hover。
- [ ] 展开菜单无系统白底、无系统蓝高亮、无系统滚动条。
- [ ] 选项文字全部中文，不再出现 `Inherit / On / Off / Auto`。
- [ ] 选中项有橙色浅底 + 勾选/竖条。
- [ ] 下拉高度超过 280 时出现自定义滚动条。
- [ ] 键盘：Alt+Down 打开、Up/Down 移动、Enter 选择、Esc 关闭。
- [ ] 禁用态为奶油深底 + 灰棕文字，不可点击。

---

## 8. ScrollBar 主题化

### 8.1 当前问题

图一的滚动条是系统原生滚动条：灰色轨道、上下箭头、方形滑块，和卡片圆角风格严重冲突。

### 8.2 规格

| 属性 | 垂直滚动条 | 水平滚动条 |
| --- | --- | --- |
| 宽度/高度 | 10px | 10px |
| 轨道 | 透明；hover 时 `BrushCream200` | 同左 |
| 滑块 | `BrushScrollThumb`，圆角 5，最小长度 32 | 同左 |
| 滑块 hover | `BrushScrollThumbHover` | 同左 |
| 滑块拖动 | `BrushScrollThumbHover`，无阴影 | 同左 |
| 箭头按钮 | 不显示 | 不显示 |
| 边距 | 上下 2px，右侧 2px | 左右 2px，底部 2px |
| 自动隐藏 | 不自动隐藏；内容超出时显示 | 默认禁用水平滚动 |

### 8.3 行为

- 点击轨道空白：向上/向下翻页，使用透明 `RepeatButton` 保留 `PageUp` / `PageDown` 命令。
- 鼠标滚轮：沿用 `ScrollViewer` 默认。
- 拖动滑块：实时滚动，不显示 Tooltip。
- 禁用：内容不足时隐藏。
- 滚动条不遮挡内容：使用 `ScrollViewer` 预留 10px 宽度，不要覆盖在卡片上。
- 所有滚动条（实例列表、实例源栏、详情页、ComboBox 下拉、将来的日志）统一应用。

### 8.4 WPF 模板示意

```xml
<Style x:Key="ChocoScrollThumb" TargetType="{x:Type Thumb}">
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="{x:Type Thumb}">
        <Border x:Name="ThumbBorder"
                Background="{StaticResource BrushScrollThumb}"
                CornerRadius="5"
                Margin="2" />
        <ControlTemplate.Triggers>
          <Trigger Property="IsMouseOver" Value="True">
            <Setter TargetName="ThumbBorder" Property="Background"
                    Value="{StaticResource BrushScrollThumbHover}" />
          </Trigger>
          <Trigger Property="IsDragging" Value="True">
            <Setter TargetName="ThumbBorder" Property="Background"
                    Value="{StaticResource BrushScrollThumbHover}" />
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>

<Style x:Key="ChocoScrollBar" TargetType="{x:Type ScrollBar}">
  <Setter Property="Width" Value="10" />
  <Setter Property="Background" Value="{StaticResource BrushScrollTrack}" />
  <Setter Property="Template">
    <Setter.Value>
      <ControlTemplate TargetType="{x:Type ScrollBar}">
        <Grid Background="{TemplateBinding Background}">
          <Track x:Name="PART_Track"
                 IsDirectionReversed="True"
                 Orientation="{TemplateBinding Orientation}">
            <Track.DecreaseRepeatButton>
              <RepeatButton x:Name="DecreaseButton"
                            Command="ScrollBar.PageUpCommand"
                            Focusable="False"
                            Opacity="0"
                            Background="Transparent" />
            </Track.DecreaseRepeatButton>
            <Track.Thumb>
              <Thumb Style="{StaticResource ChocoScrollThumb}" />
            </Track.Thumb>
            <Track.IncreaseRepeatButton>
              <RepeatButton x:Name="IncreaseButton"
                            Command="ScrollBar.PageDownCommand"
                            Focusable="False"
                            Opacity="0"
                            Background="Transparent" />
            </Track.IncreaseRepeatButton>
          </Track>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property="Orientation" Value="Horizontal">
            <Setter Property="Height" Value="10" />
            <Setter Property="Width" Value="Auto" />
            <Setter TargetName="PART_Track" Property="IsDirectionReversed" Value="False" />
            <Setter TargetName="DecreaseButton" Property="Command" Value="ScrollBar.PageLeftCommand" />
            <Setter TargetName="IncreaseButton" Property="Command" Value="ScrollBar.PageRightCommand" />
          </Trigger>
        </ControlTemplate.Triggers>
      </ControlTemplate>
    </Setter.Value>
  </Setter>
</Style>
```

注意：

- `IsDirectionReversed="True"` 适用于垂直滚动条；水平滚动条要设为 `False` 并调整命令。
- 模板中的 `RepeatButton` 必须保留 `PageUp` / `PageDown` 命令，否则点击轨道空白无法翻页。
- 不要在模板里放 `Path` 箭头；Choco 滚动条没有箭头。
- 当前列表使用 `StackPanel` + `ScrollViewer`，滚动条样式仍会生效，但建议后续换 `ListBox` 虚拟化，避免 40+ 实例时性能下降。这个属于 P1 性能优化，不影响本补充验收。

### 8.5 滚动条验收

- [ ] 实例列表滚动条是 10px 暖棕色圆角滑块，无上下箭头。
- [ ] Hover 滑块变深，拖动时颜色保持。
- [ ] 点击轨道空白能翻页。
- [ ] 实例源栏、详情页、ComboBox 下拉的滚动条样式一致。
- [ ] 滚动条不遮住卡片内容。

---

## 9. 其他原生控件主题化

### 9.1 CheckBox

用于「收藏此实例」和高级选项。

| 状态 | 外观 |
| --- | --- |
| 默认 | 18×18，1.5px `BrushCream400` 边框，`BrushCream50` 底，圆角 6 |
| Hover | 边框 `BrushOrange400`，背景 `BrushCream100` |
| Checked | 背景 `BrushOrange500`，边框 `BrushOrange500`，白色/奶油色对勾 |
| Checked hover | 背景 `BrushOrange600`，边框 `BrushOrange600` |
| Disabled | 背景 `BrushCream200`，边框 `BrushCream300`，对勾 `BrushCocoa300` |
| Focus | 橙色柔光 `ShadowFocus` 或 2px 外焦点环 |

文字：

- 13/400 `BrushTextPrimary`，与框间距 8。
- 不可用 `BrushCocoa300`。
- 整个 CheckBox 可点击，不只点小方块。

### 9.2 RadioButton

用于内存模式、Java 模式等单选。

- 18×18 圆，1.5px `BrushCream400` 边框。
- 选中：边框 `BrushOrange500`，内部 8px `BrushOrange500` 圆点。
- Hover：边框 `BrushOrange400`，背景 `BrushCream100`。
- Focus：`ShadowFocus`。
- 文字 13/400，间距 8。
- 不要使用系统默认的蓝色圆点。

### 9.3 ToolTip

- 背景 `BrushCocoa900`。
- 文字 `BrushTextOnDark`，12/400。
- 圆角 8，内边距 8×6。
- 阴影 `ShadowSmall`。
- 最大宽度 320，自动换行。
- 延迟 400ms；禁用菜单项的 Tooltip 必须 `ShowOnDisabled=True`。
- Tooltip 不用于唯一关键信息；VS Code 禁用原因同时放在徽章和帮助文本里。

### 9.4 TextBox 选择与光标

- `LauncherTextBox` 增加：
  - `SelectionBrush = BrushOrange200`
  - `CaretBrush = BrushOrange700`
- 聚焦边框使用 `BrushOrange400`，已有样式保持一致。
- 禁用态背景 `BrushCream200`，文字 `BrushCocoa300`。

### 9.5 MessageBox

- 实例页内的错误/确认不再使用 `MessageBox.Show`。
- 新增 `ChocoMessageDialog`（440 宽）：
  - 奶油底、圆角 20、`ShadowMedium`。
  - 标题 18/600，正文 13/400。
  - 主按钮 `PrimaryButton` / 危险操作 `DangerOutlineButton`。
  - Esc 取消，Enter 默认按钮。
- 需要替换的现有调用包括：刷新失败、重命名失败、文件夹添加失败、删除确认等。
- 系统 `MessageBox` 的白色/灰色外观不符合本补充规范。

### 9.6 ListBoxItem（如果后续使用 ListBox）

- 选中背景 `BrushOrange100`，左侧 3px `BrushOrange500`。
- Hover `BrushSurfaceHover`。
- 焦点边框 `BrushOrange500`。
- 不使用系统蓝选中。

---

## 10. 实现落地

### 10.1 资源字典

新增：

`src/ChocoMinecraftLauncher/Styles/ChocoControls.xaml`

包含：

- `ChocoContextMenu`
- `ChocoMenuItem`
- `ChocoComboBox`
- `ChocoComboBoxItem`
- `ChocoScrollBar`
- `ChocoScrollThumb`
- `ChocoCheckBox`
- `ChocoRadioButton`
- `ChocoToolTip`
- `InstanceCardStyle`
- `FavoriteButton`
- `IconButtonSmall`
- `ChocoMessageDialog` 相关样式

在 `App.xaml` 中合并：

```xml
<ResourceDictionary>
  <ResourceDictionary.MergedDictionaries>
    <ResourceDictionary Source="Styles/ChocoControls.xaml" />
  </ResourceDictionary.MergedDictionaries>
</ResourceDictionary>
```

为了确保代码中 `new ComboBox()` / `new ContextMenu()` 也自动应用，资源字典内提供隐式样式：

```xml
<Style TargetType="{x:Type ContextMenu}" BasedOn="{StaticResource ChocoContextMenu}" />
<Style TargetType="{x:Type MenuItem}" BasedOn="{StaticResource ChocoMenuItem}" />
<Style TargetType="{x:Type ComboBox}" BasedOn="{StaticResource ChocoComboBox}" />
<Style TargetType="{x:Type ComboBoxItem}" BasedOn="{StaticResource ChocoComboBoxItem}" />
<Style TargetType="{x:Type ScrollBar}" BasedOn="{StaticResource ChocoScrollBar}" />
<Style TargetType="{x:Type CheckBox}" BasedOn="{StaticResource ChocoCheckBox}" />
<Style TargetType="{x:Type RadioButton}" BasedOn="{StaticResource ChocoRadioButton}" />
<Style TargetType="{x:Type ToolTip}" BasedOn="{StaticResource ChocoToolTip}" />
```

注意：

- `ContextMenu` 位于独立的 `Popup` 可视化树里，必须使用 App 级资源；不要只在 `MainWindow.Resources` 里定义。
- 隐式样式会覆盖 WPF 默认模板，但不会覆盖你在代码里显式设置的 `Background` / `BorderThickness` 等局部值。现有 `BuildInstanceRow` 里大量 `new Button { Background = Brushes.Transparent, ... }` 的地方要改为使用命名样式，或删掉局部配色，交给模板处理。
- 现有 `BuildInstanceSettingsPanel` 的 `new ComboBox { Height = 34, ... }` 必须改成 `Style = (Style)FindResource("ChocoComboBox")`，不要设置局部高度和背景。

### 10.2 代码层改造点

结合当前实现，至少修改以下位置：

先修掉当前实现里的硬伤：

- `BuildInstanceRow` 只定义了 4 个 `ColumnDefinition`，却使用 `Grid.SetColumn(more, 4)`。必须补第 5 个 `Auto` 列，或把“星标 + 更多”合并进一个 `StackPanel` 动作区；否则“更多”按钮会落在不存在的列上，和星标/右侧边缘重叠。
- 星标 `Click` 没有设置 `e.Handled = true`；卡片 `MouseLeftButtonUp` 也没有排除 `ButtonBase` 来源。结果是点星标可能同时打开详情。必须按 §10.3 的事件路由处理。
- “更多”按钮的 `Click` 也没有阻止冒泡；点更多可能同时打开详情。
- `vsCode` 菜单项当前无条件 `IsEnabled = false`，Header 写死「未接入」。必须替换为 VS Code 检测结果；未安装显示「未安装」，已安装启用并真正打开目录。
- 星标当前是 `★` / `☆` 文本字符；替换为矢量星形。
- `ContextMenu` 中仍有“收藏 / 取消收藏”菜单项；删除。
- `BuildInstanceSettingsPanel` 的 `ComboBox` 局部 `Height = 34` 会覆盖样式高度；删除局部尺寸和配色，统一用 `ChocoComboBox`。
- 实例页的 `MessageBox.Show` 替换为 `ChocoMessageDialog`。

| 位置 | 修改 |
| --- | --- |
| `BuildInstanceRow` 的星标 | 用 `FavoriteButton` 样式 + 矢量星形；左键直接切换；阻止冒泡到卡片 |
| `BuildInstanceRow` 的卡片 | 使用 `InstanceCardStyle` / 自定义 `InstanceCard`；不要只套 `CardBorder` |
| `BuildInstanceRow` 的 `ContextMenu` | 去掉收藏项；所有 `MenuItem` 由 `ChocoMenuItem` 接管；VS Code 项按检测状态启用 |
| `BuildInstanceLibraryPage` 的 `ScrollViewer` | 应用主题滚动条；保留 `VerticalScrollBarVisibility=Auto` |
| `BuildInstanceSettingsPanel` 的 `ComboBox` | 全部换 `ChocoComboBox` + 中文选项数据源 |
| `BuildInstanceSettingsPanel` 的 `CheckBox` | 应用 `ChocoCheckBox` |
| 所有 `MessageBox.Show` | 替换为 `ChocoMessageDialog`（实例页范围内） |
| `BuildInstanceDetailsPage` 的 `ScrollViewer` | 主题滚动条；不要用系统滚动条 |
| 文件夹 `ContextMenu` / 旧版条目 `ContextMenu` | 自动继承 App 级 `ChocoContextMenu`，并检查是否有局部样式覆盖 |

### 10.3 事件路由伪代码

```csharp
private static bool IsInsideButton(DependencyObject? source)
{
    while (source is not null)
    {
        if (source is ButtonBase) return true;
        source = VisualTreeHelper.GetParent(source);
    }
    return false;
}

private Border BuildInstanceCard(MinecraftInstance instance)
{
    var card = new Border { Style = (Style)FindResource("InstanceCardStyle") };
    card.MouseLeftButtonUp += (_, e) =>
    {
        if (e.OriginalSource is DependencyObject source && IsInsideButton(source))
            return;
        OpenInstanceDetails(instance);
    };
    // ...
    return card;
}
```

星标按钮：

```csharp
favorite.Click += async (_, e) =>
{
    e.Handled = true;
    await _services.InstanceCatalog.SetFavoriteAsync(instance, !_services.InstanceCatalog.IsFavorite(instance));
    refreshRows();
};
```

“更多”按钮：

```csharp
more.Click += (_, e) =>
{
    e.Handled = true;
    menu.PlacementTarget = more;
    menu.IsOpen = true;
};
```

### 10.4 实施顺序

1. **先做基础控件模板**：`ChocoControls.xaml` 的 ScrollBar、ContextMenu、ComboBox、CheckBox、ToolTip。
2. **再替换实例行**：卡片 hover、星标直连、更多按钮样式。
3. **再替换详情页控件**：ComboBox 中文选项、CheckBox、ScrollViewer。
4. **最后做全局审查**：所有 `ContextMenu`、`ComboBox`、`ScrollBar`、`MessageBox`、`ToolTip` 是否还有原生样式残留。

不要先改颜色再补模板；原生控件必须用模板替换，否则蓝色高亮和系统边框仍会出现。

---

## 11. 文案与本地化

### 11.1 实例设置枚举

| 位置 | 旧显示 | 新显示 |
| --- | --- | --- |
| 版本隔离 | Inherit | 跟随全局 |
| 版本隔离 | On | 开启 |
| 版本隔离 | Off | 关闭 |
| Java 选择 | Auto | 自动选择 |
| Java 选择 | VersionRange | 自动选择指定版本 |
| Java 选择 | InstanceBundled | 使用实例文件夹中的 Java |
| Java 选择 | CustomPath | 使用指定的 Java |
| 内存模式 | Auto | 自动配置 |
| 内存模式 | Custom | 自定义 |
| GC | Inherit | 跟随全局 |
| GC | Auto | 自动 |
| GC | G1 | G1GC |
| GC | Zgc | ZGC |

### 11.2 菜单文案

| 位置 | 文案 |
| --- | --- |
| 右键菜单 | 启动该实例 |
| 右键菜单 | 改名… |
| 右键菜单 | 打开实例所在文件夹 |
| 右键菜单 | 用 VS Code 打开 |
| 右键菜单 | 实例设置… |
| 右键菜单 | 复制实例路径 |
| VS Code 未安装徽章 | 未安装 |
| VS Code 禁用 Tooltip | 未检测到 Visual Studio Code。安装后重启 Choco，或在「设置 → 工具」中指定 Code.exe。 |

删除旧文案：

- `用 VS Code 打开（未接入）`
- `收藏` / `取消收藏`（右键菜单中）
- `Inherit` / `On` / `Off` / `Auto`（界面显示）

### 11.3 收藏提示

- 星标 Tooltip：`收藏` / `取消收藏`。
- 不弹成功 Toast；失败 Toast：`收藏失败，请重试`。
- 无障碍播报：`已收藏 {实例名}` / `已取消收藏 {实例名}`。

---

## 12. 验收清单

### 12.1 收藏

- [ ] 左键点击星标一次直接收藏，不打开右键菜单、不进入详情。
- [ ] 再次点击一次直接取消收藏。
- [ ] 星标是矢量图标，不是 `★` / `☆` 文本。
- [ ] 收藏状态重启后保留。
- [ ] 收藏夹计数即时更新。
- [ ] 右键菜单中不再出现“收藏”。
- [ ] 键盘可操作星标，Tooltip 和 Automation Name 正确。

### 12.2 Hover

- [ ] 鼠标移入实例卡片，背景、边框、阴影、左侧橙条、按钮透明度同时变化。
- [ ] 鼠标移出后完全恢复，无残留阴影。
- [ ] 卡片尺寸不变，列表无抖动。
- [ ] 1024×640 和 150% DPI 下阴影不被裁切。
- [ ] 首页实例卡片也有同样的 hover 语言。

### 12.3 右键菜单

- [ ] 奶油底、暖棕字、橙色 hover，不是系统白/灰。
- [ ] 无系统蓝高亮、无系统边框。
- [ ] 菜单项 36 高，图标 18，左对齐。
- [ ] VS Code 未安装时禁用、显示「未安装」徽章、Tooltip 可见。
- [ ] VS Code 已安装时启用并可打开实例目录。
- [ ] 文件夹菜单和旧版菜单同样主题化。

### 12.4 下拉与滚动条

- [ ] 所有 ComboBox 下拉都是 Choco 表面，无白色系统面板。
- [ ] 下拉项选中态是橙色浅底 + 勾选/竖条，不是系统蓝。
- [ ] 下拉项显示中文，不再显示英文枚举。
- [ ] 所有 ScrollBar 是 10px 暖棕色圆角滑块，无箭头。
- [ ] 滚动条在实例列表、源栏、详情页、下拉菜单中一致。
- [ ] 点击滚动条轨道可翻页。

### 12.5 其他

- [ ] CheckBox 是 18×18 圆角 6，选中橙色填充 + 对勾。
- [ ] RadioButton 选中橙色圆点，不是系统蓝。
- [ ] ToolTip 是深可可底、奶油字。
- [ ] 实例页不再使用原生 MessageBox。
- [ ] 没有 `SystemColors.HighlightBrush` 等系统色残留。

---

## 13. 与 2.0 主规范的关系

本文档对以下内容进行覆盖或补充：

| 2.0 章节 | 变更 |
| --- | --- |
| §7.4 实例行 | 新增 hover 状态和实例卡片模板 |
| §8 收藏夹 | 星标改为 38×38 矢量按钮，左键直接切换，删除右键菜单中的收藏项 |
| §9.1 右键菜单 | 删除“收藏”项；菜单全面主题化；VS Code 文案改为“未安装” |
| §10.4–10.9 设置页 | ComboBox、CheckBox 全部主题化；枚举值中文化 |
| §12 状态与反馈 | 增加菜单/下拉/ToolTip/滚动条主题规范 |
| §14 WPF 实现 | 新增 `ChocoControls.xaml` 资源字典和隐式样式 |

其他章节保持不变。

---

## 14. 给实现 AI 的直接指令

```text
请按 docs/INSTANCE_UI_POLISH_SPEC.md 修复当前实例界面：

1. 收藏星标改成 38×38 矢量按钮，左键单击直接收藏/取消收藏；不打开右键菜单、不进入详情；阻止事件冒泡到卡片。右键菜单删除“收藏”项。
2. 实例卡片增加 hover 强调：BrushSurfaceHover 背景、BrushBorderHover 1px 边框、ShadowHover、向上 1px、左侧 3px 橙色条；行高不变。
3. 新建 Styles/ChocoControls.xaml，提供 ChocoContextMenu、ChocoMenuItem、ChocoComboBox、ChocoComboBoxItem、ChocoScrollBar、ChocoCheckBox、ChocoRadioButton、ChocoToolTip 的完整 ControlTemplate，并在 App.xaml 注册隐式样式。
4. 右键菜单、下拉菜单、ToolTip、滚动条、复选框全部使用 Choco 内置奶油/可可/橙色配色，禁止系统白底、系统蓝高亮、原生箭头滚动条。
5. 详情页 ComboBox 的英文枚举改为中文显示，底层仍保存枚举值。
6. 用 ChocoMessageDialog 替换实例页范围内的 MessageBox。
7. 完成后按本文档 §12 验收，并截图确认实例列表 hover、右键菜单、下拉菜单、滚动条四种状态。

不要只改颜色；必须替换 ControlTemplate，否则系统蓝色和原生边框仍会出现。
```

---

*本补充规范结束。*
