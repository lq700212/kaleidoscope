# Kaleidoscope.UI — Agent UI 复用指引

> **给 AI Agent 的开工必读。**
> 目标只有一个：**先查库、再动手；库里有，就别自绘。**
>
> - **先跑一条命令**：`python WPF/tools/kx_ui_index.py --find "<中文需求>"`
>   —— 返回控件名 + 分数 + 卡片路径（命中后读 `agent-index/cards/<栈>/<名字>.md`）；
>   返回「无命中」才是真的库里没有，才能自绘。
> - [`agent-index/UI_INDEX.md`](../agent-index/UI_INDEX.md)：全部控件与样式键的单页速查（含中文别名）
> - 本文件：决策入口 + 最小可用代码（3 分钟能选对）
> - [`README.md`](README.md)：完整口径、版本演进、键契约细节（需要深读时再看）
> - `Themes/*.xaml`：样式键的真实定义
> - `Views/*.cs`：控件的公开 API
> - 审计脚本：[`tools/kx_ui_audit.py`](tools/kx_ui_audit.py)（查重复造轮子）
> - 索引维护：[`tools/kx_ui_index.py`](tools/kx_ui_index.py)（`--build` 重建 / `--check` 防腐烂，
>   人工只改 `agent-index/overrides.json`）
>
> 适用版本：Kaleidoscope.UI **V2.6.5**（2026-12-07，以 `Kaleidoscope.UI.csproj` 的 `<Version>` 为准）。
> 库更新后先同步本文件，再让宿主升级；控件/键清单可用 `--list-controls` 现查，不依赖本文抄写。

---

## 0. 三条硬规则（违反即返工）

1. **新建任何控件 / 样式 / 转换器之前**，先查本文件第 3 节场景表；表里没有，再跑
   `python tools/kx_ui_audit.py --list-controls` 和 `grep x:Key` 确认。
2. **库内有同职责 → 直接用；有近似形态 → `BasedOn` / 继承 / 组合；确无 → 才允许自绘。**
3. 自绘必须同时满足：① 走宿主主题 Token，禁止写死色值；② 焦点视觉统一（不要黑色虚线）；
   ③ 登记到宿主 `AGENTS.md` 的复用矩阵，并说明"为什么库内没有对应物"。

---

## 1. 30 秒决策树

```
我要做的 UI 元素是什么？
│
├─ 窗口 / 弹窗
│  ├─ 模态、圆角、标题条、三系统钮  → ChromeDialogWindow（继承）
│  ├─ 无边框主窗 / 自绘标题栏      → ChromeBorderlessWindow（继承）
│  └─ 窗口圆角策略（V2.10.7）      → 分层=WPF 合成器 AA（任何系统都平滑）；
│                                     非分层=Win11 DWM 原生 AA / Win10 SetWindowRgn 1bit（有阶梯）
│
├─ 按钮
│  ├─ 普通主/次/成功/警告/危险按钮  → KxPrimaryButton / KxSecondaryButton / KxOkButton / KxWarnButton / KxDangerButton / KxSuccessButton
│  ├─ 圆形图标按钮（26px、动效）   → KxIconButton
│  ├─ 顶栏主题/刷新/手机配对       → KxThemeSwitchButton / KxRefreshButton / KxPairPhoneButton
│  └─ 一组图标按钮装进玻璃胶囊     → KxToolGroup
│
├─ 导航 / 页签
│  ├─ 侧栏/底栏命令式导航（选中态）→ KxNavButton（IsActive）
│  ├─ 单选组语义的胶囊导航         → KxLangButton
│  ├─ 班次双行页签                 → KxShiftTab
│  └─ 常规 Tab                     → BrandTabControl + BrandTabItem
│
├─ 输入 / 表单
│  ├─ 文本框 / 密码 / 日期 / 样式系下拉 → KxTextBox / KxPasswordBox / KxDatePicker / KxComboBox
│  ├─ 圆角下拉选择（独立投影卡片）  → KxSelectBox（V2.10.9；配色走 DP，零主题键，保留原生 API）
│  ├─ 开关 / 勾选 / 单选           → KxSwitch（ToggleButton）/ KxCheckBox / KxRadioButton
│  ├─ 数字微调 / 密码带眼睛        → NumericUpDownLite / PasswordInput
│  └─ 标签 + 必填星 + 编辑器一行   → FormField
│
├─ 状态 / 提示 / 卡片
│  ├─ 状态胶囊（OK/WARN/NG）       → KxChip + KxChipText（圆角矩形）或 StatusChip + StatusChipText（药丸）
│  ├─ 状态灯 / 提示框              → KxStatusDot / KxInfoBox
│  ├─ 卡片 / KPI / 图标方块        → KxCard / KpiCard / KxIconBox
│  ├─ Popup / 菜单 / 浮层圆角阴影卡 → KxShadowPopup + KxShadowCard（自动留白/偏移补偿 + 独立投影层，别手写 Margin 留白）
│  └─ 细滚动条                     → KxSlimScrollBar
│
├─ 数据 / 图表 / 图像
│  ├─ DataGrid 列头 / 行 / 单元格  → BrandGridHeader / BrandGridRow / BrandGridCell
│  ├─ 环形图（悬停气泡 + 图例联动）→ KxDonutChart
│  ├─ 相机画面舞台（网格 + 扫描）  → KxImageStage
│  ├─ 高频帧呈现（RTSP/USB/工业相机）→ KxFrameSurface
│  └─ 卡片里放方角子元素           → ui:KxRoundedClip.ContentClip="True"（挂 Border，自动裁内容）
│
├─ 圆角 / 转换器 / 自检
│  ├─ 任何"两端半圆"               → KxCapsuleBorder（禁止 CornerRadius=99）
│  ├─ bool 取反 / 显隐 / 胶囊半径  → 库转换器（见 §4.13）
│  ├─ 背景水波装饰                 → KxWaterRippleLayer
│  └─ 圆角太大自检                 → KxRadiusAudit.Scan(...)
│
└─ 表里没有？
   → 先跑 --list-controls / grep 确认
   → 仍无 → 按 §6 自绘三条件执行，并登记宿主 AGENTS.md
```

---

## 2. 接入（新宿主两步）

### 2.1 命名空间

```xml
xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
xmlns:conv="clr-namespace:Kaleidoscope.UI.Converters;assembly=Kaleidoscope.UI"
```

### 2.2 合并字典

```xml
<Application.Resources>
  <ResourceDictionary>
    <ResourceDictionary.MergedDictionaries>
      <!-- ① 缺省键板：宿主没有自己的同名语义键时才需要 -->
      <ResourceDictionary Source="pack://application:,,,/Kaleidoscope.UI;component/Themes/DefaultLight.xaml"/>

      <!-- ② 骨架样式（WinTitleBar / WinSysBtn / Fx.WinShadow） -->
      <ResourceDictionary Source="pack://application:,,,/Kaleidoscope.UI;component/Themes/ChromeStyles.xaml"/>

      <!-- ③ 按钮/输入族（Fresh 族） -->
      <ResourceDictionary Source="pack://application:,,,/Kaleidoscope.UI;component/Themes/FreshStyles.xaml"/>

      <!-- ④ Kx 族：按钮/输入/状态/卡片/表格/菜单等 keyed 样式 -->
      <ResourceDictionary Source="pack://application:,,,/Kaleidoscope.UI;component/Themes/ShellStyles.xaml"/>
    </ResourceDictionary.MergedDictionaries>
  </ResourceDictionary>
</Application.Resources>
```

- **主题换肤**：宿主 ThemeManager 替换 `MergedDictionaries[0]` 的键板即可；控件引的是语义键，
  值变控件自动跟随。
- **键是契约，值是皮肤**：`DynamicResource` 缺键不会报错，只会静默空白。宿主必须提供键板，
  或合并 `DefaultLight.xaml`。
- **隐式样式一律不做**：库只出 keyed 样式，避免劫持宿主全局。宿主要隐式化，自己
  `BasedOn="{StaticResource 库键}"` 再造。

### 2.3 程序集引用

- net472 / net8 宿主都用 `ProjectReference`，MSBuild 自动选对应 TFM 产物。
- 工厂离线机不想装 net8 targeting pack：宿主根 `Directory.Build.props` 设
  `<KaleidoscopeUITargetFrameworks>net472</KaleidoscopeUITargetFrameworks>`。

---

## 3. 场景 → 控件 / 样式键（速查）

> 键名全部来自 `Themes/ShellStyles.xaml` / `FreshStyles.xaml` / `ChromeStyles.xaml` 的实际
> `x:Key`（2026-12-02 核对）。样式族选择：**同一宿主只用一族视觉**（Kx 或 Fresh），不要混搭。

| 场景 | 用什么 | 关键点 |
| --- | --- | --- |
| 圆角弹窗基类 | `ChromeDialogWindow` | XAML 根直接换成 `<ui:ChromeDialogWindow>`，code-behind 基类同步改；**小屏适配（V2.6.5）**：宿主设 `KxShellDefaults.AutoFitToScreen=true` 后全部弹窗自动等比缩放到工作区（内容槽 LayoutTransform，标题条不缩），自带自适应体系的窗 override `UseAutoFitDialog => false` |
| 无边框主窗基类 | `ChromeBorderlessWindow` | 纯行为骨架，零键板依赖；根 Border 自绘视觉 |
| 标题条控件 | `TitleBar` | 渐变底 + 图标 + 标题 + 三钮；直连窗可用样式版 |
| 系统三钮 | `KxTitleMinButton` / `KxTitleMaxButton` / `KxTitleCloseButton` | Content 给 glyph（—/▢/✕），hover 内置 |
| 普通按钮 | `KxPrimaryButton` / `KxSecondaryButton` / `KxOkButton` / `KxWarnButton` / `KxDangerButton` / `KxSuccessButton` | Fresh 族对应 `FreshPrimaryButton` / `FreshButton` / `FreshDangerButton` / `FreshSuccessButton` / `GhostButton` |
| 圆形图标按钮 | `KxIconButton`（控件） | `Icon` 给 Geometry，`ClickMotion`=None/Spin/Wobble/Flip/Nod（Nod=垂直轻点头） |
| 主题开关 | `KxThemeSwitchButton` | 只绑 `IsDarkTheme`（TwoWay），**不要再绑切换命令** |
| 刷新按钮 | `KxRefreshButton` | `Command` + 配色五件套（见 §8.2） |
| 手机配对按钮 | `KxPairPhoneButton` | `Command` + 配色五件套 |
| 玻璃胶囊工具组 | `KxToolGroup` | `Spacing`，内部直接放 `KxIconButton` |
| 导航胶囊 | `KxNavButton` | `IsActive`；四色注入 `Hover*` / `Active*` |
| 单选胶囊导航 | `KxLangButton` | RadioButton 语义，适合单选组 |
| 班次页签 | `KxShiftTab` | ToggleButton 语义 |
| 常规页签 | `BrandTabControl` + `BrandTabItem` | TabControl 结构 |
| 状态胶囊（圆角矩形） | `KxChip` + `KxChipText` | Tag=Ok/Warn/Ng/Err/Pri |
| 状态胶囊（药丸） | `StatusChip` + `StatusChipText` | 同上；不要手写 CornerRadius |
| 状态灯 | `KxStatusDot` | Tag 同上 |
| 提示框 | `KxInfoBox` | Tag=Ok/Warn/Ng/Pri |
| 卡片 / KPI | `KxCard` / `KpiCard` + `KpiLabel` + `KpiValue` + `KpiSub` | 圆角+投影；KPI 用四件套 |
| 圆角裁剪 | `KxRoundedClip.ContentClip`（V2.10.8，优先）/ `KxRoundedClip.Radius` | 卡片 Border 加 `ContentClip="True"` 自动裁子内容（半径=圆角−边框−内边距，自动跟随主题/Child）；单个方角元素手算裁才用 `Radius` |
| 浮层圆角阴影卡片 | `KxShadowCard`（控件，V2.10.6） | Popup / 菜单 / 弹层用；自动阴影留白 + 独立投影层；`CardWidth`/`CardHeight` 固定本体尺寸，`Shadow` 注入宿主投影键 |
| 图标方块 | `KxIconBox` | 26×26 主色弱底 |
| 环形图 | `KxDonutChart` | `Segments` 弱类型对象：Value/Brush/PaletteKey/Label/Detail/PercentText |
| 相机画面舞台 | `KxImageStage` | `FrameSource` 绑定 或 `ShowFrame()`；有帧自动停扫描 |
| 高频帧呈现 | `KxFrameSurface` | **不是 UIElement，不能进 XAML**；code-behind 持有，`SurfaceChanged` 挂 `Image.Source` |
| 圆角裁剪 | `KxRoundedClip.Radius` | 卡片里放 DataGrid/图片等方角子元素时用 |
| 文本框 / 密码 / 日期 | `KxTextBox` / `KxPasswordBox` / `KxDatePicker` | 垂直 Padding 禁设非零 |
| 下拉选择（圆角卡片 + 独立投影） | `KxSelectBox`（控件，V2.10.9）/ `KxSelectItem`（条目容器，自动生成）；样式族老件 `KxComboBox` / `FreshCombo` | 零主题键，配色走 DP（`AccentBrush` / `ArrowBrush` / `PanelBrush` / `PopupShadow` / `RowHoverBrush` / `SelectedBrush` / `SelectedForegroundBrush`）；下拉层内建 `KxShadowCard`，保留原生 ComboBox API；`SelectedItem` 绑字符串时 Items 给字符串集合 |
| 日期 + 时间选择器 | `KxDateTimePicker`（控件） | 自带 190×40 输入框 + 下拉卡片（日历 + 真实双针时钟）；宿主只给 `Value` 与配色，弹卡/表盘/三键全内建 |
| 开关 / 勾选 / 单选 | `KxSwitch`（ToggleButton）/ `KxCheckBox` / `KxRadioButton` | 注意 KxSwitch 的 TargetType 是 ToggleButton |
| 数字微调 / 密码带眼睛 | `NumericUpDownLite` / `PasswordInput` | 控件，不是样式 |
| 表单行 | `FormField` | `Label` / `LabelWidth` / `Required` / `EditorHeight` |
| 表格列头 / 行 / 单元格 | `BrandGridHeader`（DataGridColumnHeader）/ `BrandGridRow`（DataGridRow）/ `BrandGridCell`（DataGridCell） | 作用于 DataGrid |
| 表单标签 / 分组标题 / 提示 | `FormLabel86` / `FormLabel118` / `SectionTitle` / `HintText` / `HintWarnText` / `RequiredMark` | 86/118 = 标签列宽 |
| 右键/下拉菜单 | `WinContextMenu` / `WinMenuItem` / `WinMenuItemSub` / `WinMenuSeparator` | ContextMenu/MenuItem |
| 细滚动条 | `KxSlimScrollBar` | ScrollBar；宿主 BasedOn 再造隐式 |
| 顶栏容器 | `KxTopBar` | Border |
| 水波装饰 | `KxWaterRippleLayer` | `Splash(Point)`；控件本身不命中鼠标 |
| 转换器 | `InverseBoolConverter` / `StringEqualsConverter` / `CapsuleRadiusConverter` / `NullToVisibilityConverter` / `TrueToVisibilityConverter` | 见 §4.13 |

---

## 4. 高频场景最小代码

> 下面只给"能直接粘"的最小片段；完整 DP/事件见对应 `Views/*.cs` 头注释。

### 4.1 圆角弹窗

```xml
<ui:ChromeDialogWindow x:Class="YourApp.Views.SomeDialog"
    xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
    xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
    Title="标题" Width="720" Height="560"
    Resizeable="True"
    TitleBackground="{DynamicResource Brush.HeaderGrad}">
  <!-- 原根内容原样保留：骨架/标题条/三钮/ESC 已由基类提供 -->
</ui:ChromeDialogWindow>
```

```csharp
public partial class SomeDialog : ChromeDialogWindow
{
    public SomeDialog() { InitializeComponent(); }
}
```

- **浅色主题必写 `TitleBackground`**：库的 `ApplyTitleBackground` 在值为 null 时会
  `ClearValue`，把键引用清掉，导致浅色下标题栏发白、白字看不见。
- 定高弹窗 `Resizeable` 缺省 false；可缩放弹窗记得开。

### 4.2 无边框主窗

```xml
<ui:ChromeBorderlessWindow x:Class="YourApp.MainWindow"
    xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
    CaptionHeight="62" CornerRadius="14"
    FixMaximizedToWorkArea="True">
  <Border CornerRadius="14" Background="{DynamicResource BgBrush}">
    <!-- 顶栏 + 内容全部自绘 -->
  </Border>
</ui:ChromeBorderlessWindow>
```

- `WindowStyle` / `AllowsTransparency` / `Background` / `WindowChrome` 由基类设置，子类 XAML 不要重复声明。
- 根 Border 的 `CornerRadius` 必须与 `CornerRadius` DP 一致。
- 需要 ClearType 时派生类 `override UseLayeredWindow => false`，同时宿主必须给根 Border 不透明底色。
- `FixMaximizedToWorkArea` 缺省 true，别关（防最大化盖任务栏）。

### 4.3 圆形图标按钮 + 工具组

```xml
<ui:KxToolGroup Spacing="4"
                Background="{DynamicResource RowAltBrush}"
                BorderBrush="{DynamicResource SeplineBrush}"
                BorderThickness="1"
                Padding="4">
  <ui:KxIconButton Icon="M 4,12 H 20 M 12,4 V 20"
                   ClickMotion="Spin"
                   ShowMotionArc="True"
                   Foreground="{DynamicResource FgBrush}"
                   HoverForeground="{DynamicResource PrimaryBrush}"
                   GlowBrush="{DynamicResource PrimaryGlowBrush}"
                   RingBrush="{DynamicResource PrimaryBrush}"
                   RippleBrush="{DynamicResource PrimaryBrush}"
                   Command="{Binding RefreshCommand}"
                   ToolTip="刷新" />
</ui:KxToolGroup>
```

- `Icon` 是 `Geometry`，可直接写路径字符串。
- **配色五件套**：`Foreground` / `HoverForeground` / `GlowBrush` / `RingBrush` / `RippleBrush`。
  库默认走 `Brush.Shell.*` 键；宿主用自己的键板时，**每个按钮都显式给**，否则缺键退默认黑。
- `IsNudging="True"` = 循环播放点击动效（气泡/待处理提醒），用户点击会自动停。

### 4.4 三个顶栏语义按钮

```xml
<ui:KxThemeSwitchButton IsDarkTheme="{Binding IsDarkTheme, Mode=TwoWay}"
                        Foreground="{DynamicResource FgBrush}"
                        HoverForeground="{DynamicResource PrimaryBrush}"
                        GlowBrush="{DynamicResource PrimaryGlowBrush}"
                        RingBrush="{DynamicResource PrimaryBrush}"
                        RippleBrush="{DynamicResource PrimaryBrush}"
                        ToolTip="切换深浅主题" />

<ui:KxRefreshButton Command="{Binding RefreshCommand}" ...五件套... />
<ui:KxPairPhoneButton Command="{Binding PairCommand}" ...五件套... />
```

- 尺寸、图标、动效、ToolTip、无障碍名都在控件构造里，宿主只给业务绑定；三个语义按钮均为
  26px 圆钮。`KxRefreshButton` / `KxPairPhoneButton` 图标位默认 20px（`KxIconButton.IconSize`），
  `KxThemeSwitchButton` 图标位默认 14px（V2.11.17 起覆盖 `IconSize` 默认值）；司南顶栏需要与
  同组图标等大，在实例上显式设 `IconSize="20"`。
- **`KxThemeSwitchButton` 只绑 `IsDarkTheme`**。不要同时绑 `Click`/`Command` 去切主题，
  否则控件内部动画与宿主命令互相覆盖，表现为"闪一下又变回去"。
- 按钮太阳↔月亮形变全程**线描无填充**（`SunMoonGlyph` 一个图形承载太阳圆/光芒与满月/月牙，只画描边）：
  - 深→浅（太阳→月亮）= 光芒向外扩散并越来越短 + 太阳圆同步放大成满月 0.46s（同一 `SineEase InOut`；
    光芒内端 r9→r13、外端 r11→r13，圆到满月 R9 时刚好在 r13 缩尽消失）→ 满月切出缺口变月牙 0.18s；
  - 浅→深（月亮→太阳）= 月牙铺平成满月 0.18s → 满月缩小成太阳圆 + 光芒从外围向内聚拢恢复成 r9~r11 0.46s（严格时间倒放）；
  - 每段终点 = 下一段起点，无图层交叉淡入淡出；两方向都在点击瞬间换肤，共 0.64s（静态太阳/月亮外观不变）。
- **主题切换双向揭示过渡**用 `KxThemeRevealTransition`（库内静态助手，圆心自动取顶栏
  可见的 `KxThemeSwitchButton`）：宿主只传真正换主题字典的回调，并按方向传 `converge`
  （切深色 = 月亮→太阳反向收缩，切浅色 = 太阳→月亮正向扩散）：
  ```csharp
  if (dark != IsDark
      && KxThemeRevealTransition.TryPlayForApplication(() => ApplyCore(dark), null, converge: dark))
      return;       // 已播揭示过渡（回调已被调用）；可选第二参 Func<Color> 指定光晕主色
  ApplyCore(dark);  // 启动阶段窗口未显示/最小化时直接换
  ```
  动效要点（V2.11.16 性能根因重写，V2.11.18 修浅→深收尾浅色圆盘并优化同步阻塞，V2.11.19 旧图 PrintWindow
  捕获 + 四角 alpha 重建 + 快照缓冲复用）：旧径向渐变遮罩实现
  软件渲染下 175~220ms/帧（~5fps），已整体换成
  **双快照位图合成 + 原生分层覆盖窗**（拆 `KxThemeRevealTransition.cs` / `.Capture.cs` / `.Bitmap.cs` /
  `.Native.cs` 四文件，无旧路径兼容分支）：冻结新旧两张快照 → 每帧按时间轴查 1024 档 LUT 只重写环带像素
  （`RevealSynthesis`，并行阈值 96）→ 独立 layered owned 窗口 `UpdateLayeredWindowIndirect` 脏区提交
  （点击穿透不抢焦点），动画期间隐藏主窗口内容根 `_host` 停掉 WPF 软件呈递；原生失败才降级到
  WPF 位图覆盖层 `WpfRevealSession`（~27~29ms/帧）。
  **V2.11.18**：换肤后拍新快照前保留同步 `UpdateLayout()` 刷新 `DynamicResource`（18~44ms；删掉会让
  新快照仍是旧主题、揭示结束才瞬间变色），`SampleButtonFill` 改单次矩形 `CopyPixels`；环带完全在
  窗口外时 `UpdateRingCore` 早退。
  **V2.11.19**：旧图优先 `PrintWindow(PW_RENDERFULLCONTENT=2)` 直抓窗口表面（12.9~25ms，RTB 40~54ms；
  需窗口矩形与 host 物理尺寸/位置一致且根圆角可确定，四角按圆角几何 4×4 超采样重建 alpha），
  不满足/失败回退 RTB；新图换肤后表面未重呈递仍走 RTB；旧/新快照各复用一块静态像素缓冲（避免
  2×~7.4MB LOH 分配），`StartReveal` 直接复用 `SnapshotData.Pixels`；同步链 85~125ms、动画期帧间隔
  中位 16.1ms / p90 17.6~18.5ms。
  揭示 560ms 结束后先整窗换新主题终态（按钮区只用新主题 stage）并恢复 `_host` 可见，再驻留
  `FinishTailMs=120ms`（≥2 帧 `Rendering`；仅按钮形变 DP 还在变化时刷新镜像并局部提交，形变走完后
  零工作），等主窗口完成呈递才销毁覆盖窗（防结尾空白帧）。
  方向与按钮口径不变：扩散起始透明孔包住按钮轮廓（按钮半径 + 1px），按钮自身太阳/月亮形变/涟漪全程可见；
  收缩方向**不挖按钮孔**，旧图完整覆盖整窗；**V2.11.18 起**按钮投影为新旧两套 stage（旧：旧快照底色 +
  旧前景色；新：新快照底色 + 新前景色，均同步真实图标 Phase/Radius/RayProgress）按揭示遮罩权重逐像素
  混合——揭示圆大于按钮时显示旧按钮、收进按钮区后自然切到新按钮，收尾驻留只用新 stage（不再残留旧浅色
  圆盘）；**V2.11.14 起**按钮总形变 0.64s，揭示 560ms 只负责整窗换色、
  结束后按钮继续完成剩余光芒/月相形变；总 560ms 分两段（扩散：前 140ms 贴按钮蓄力晕开 + 后 420ms
  `SineEase EaseInOut` 铺满柔收；收缩倒放：前 420ms 从全屏收近 + 最后 140ms `QuadraticEase EaseIn`
  收束到按钮圆心后移除覆盖层）；柔边 `SolidEdgeStart=0.86`，边界是一圈同步移动的主色柔光带
  （像素合成柔光带，无硬描边圆环，禁 `DropShadowEffect`）。
  窗口关闭 / 离屏截图前调 `KxThemeRevealTransition.CancelCurrent()`。详见
  `WPF/README.md` 的 `KxThemeRevealTransition` 段与 `cards/wpf/KxThemeRevealTransition.md`。

### 4.5 导航胶囊

```xml
<ui:KxNavButton Content="运行总览"
                IsActive="{Binding IsOverviewSelected}"
                HoverBackground="{DynamicResource RowHoverBrush}"
                HoverForeground="{DynamicResource FgBrush}"
                ActiveBackground="{DynamicResource PrimaryDimBrush}"
                ActiveForeground="{DynamicResource PrimaryBrush}"
                Command="{Binding GoOverviewCommand}" />
```

### 4.6 胶囊 / 状态 / 提示

```xml
<!-- 任何两端半圆：替换 Border，禁止 CornerRadius=99 -->
<ui:KxCapsuleBorder Background="{DynamicResource WarnDimBrush}" Padding="12,0" Height="30">
  <TextBlock Text="6 台设备断线" Foreground="{DynamicResource WarnBrush}" />
</ui:KxCapsuleBorder>

<!-- 竖向窄条（滚动条 thumb 等） -->
<ui:KxCapsuleBorder Axis="Width" ... />

<!-- 状态胶囊（圆角矩形档） -->
<Border Style="{StaticResource KxChip}" Tag="Ok">
  <TextBlock Style="{StaticResource KxChipText}" Text="运行中" />
</Border>

<!-- 状态灯 -->
<Ellipse Style="{StaticResource KxStatusDot}" Tag="Warn" />

<!-- 提示框 -->
<Border Style="{StaticResource KxInfoBox}" Tag="Warn">
  <TextBlock Text="设备未连接，数据可能不是最新" />
</Border>
```

Tag 语义统一：`Ok` / `Warn` / `Ng` / `Err` / `Pri`。语义色走 Dim 键板，深浅主题自动跟随。

### 4.7 卡片 / KPI

```xml
<!-- 卡片内放方角子元素（DataGrid/图片/带方底色卡头）：挂在卡片 Border 上自动裁内容 -->
<Border Style="{StaticResource KxCard}" Padding="0" ui:KxRoundedClip.ContentClip="True">
  <Grid>…</Grid>
</Border>

<!-- 单个方角元素手动裁剪（不想挂 Border 时） -->
<DataGrid ui:KxRoundedClip.Radius="12" ... />

<!-- Popup 浮层：用 KxShadowPopup + KxShadowCard，不要手写 Grid Margin 留白 + 投影层；
     也不要自己算 -margin 偏移：KxShadowPopup 按卡片 EffectiveShadowMargin 自动补偿
     （可见卡片左对齐目标左缘、顶边距目标底边 Gap），浅 36 / 深 44 随主题自动跟 -->
<ui:KxShadowPopup PlacementTarget="{Binding ElementName=Anchor}" StaysOpen="False"
                  AllowsTransparency="True" Gap="4">
  <ui:KxShadowCard CardWidth="212" CornerRadius="13" Padding="6"
                   Background="{DynamicResource PanelBrush}"
                   BorderBrush="{DynamicResource CardLineBrush}"
                   Shadow="{DynamicResource Fx.DialogShadow}">
    <StackPanel>…菜单内容…</StackPanel>
  </ui:KxShadowCard>
</ui:KxShadowPopup>

<Border Style="{StaticResource KpiCard}">
  <StackPanel>
    <TextBlock Style="{StaticResource KpiLabel}" Text="今日读取" />
    <TextBlock Style="{StaticResource KpiValue}" Text="{Binding TodayCount}" />
    <TextBlock Style="{StaticResource KpiSub}" Text="最近 1 分钟 23 条" />
  </StackPanel>
</Border>
```

### 4.8 输入 / 开关 / 表单

```xml
<!-- 输入框：不要设非零垂直 Padding，居中交给 VerticalContentAlignment -->
<TextBox Style="{StaticResource KxTextBox}"
         Text="{Binding Keyword, UpdateSourceTrigger=PropertyChanged}" />

<!-- 开关：KxSwitch 的 TargetType 是 ToggleButton -->
<ToggleButton Style="{StaticResource KxSwitch}" IsChecked="{Binding Enabled}" />

<!-- 勾选 / 单选 -->
<CheckBox Style="{StaticResource KxCheckBox}" Content="启用" IsChecked="{Binding Enabled}" />
<RadioButton Style="{StaticResource KxRadioButton}" Content="深色" IsChecked="{Binding IsDarkSelected}" />

<!-- 下拉：Items 给字符串集合，SelectedItem 才绑得对 -->
<ComboBox Style="{StaticResource KxComboBox}"
          ItemsSource="{Binding DeviceNames}"
          SelectedItem="{Binding SelectedDevice}" />

<!-- 表单行 -->
<ui:FormField Label="设备地址" LabelWidth="86" Required="True">
  <TextBox Style="{StaticResource KxTextBox}" Text="{Binding Ip}" />
</ui:FormField>
```

### 4.9 表格

```xml
<DataGrid ColumnHeaderStyle="{StaticResource BrandGridHeader}"
          RowStyle="{StaticResource BrandGridRow}"
          CellStyle="{StaticResource BrandGridCell}"
          ... />
```

### 4.10 环形图

```xml
<ui:KxDonutChart Segments="{Binding Distribution}"
                 Thickness="18"
                 GapDegrees="2"
                 Width="220" Height="220" />
```

段对象是**弱类型**（任意类 / 匿名对象），按属性名读取：
`Value`(double)、`Brush`(Brush，优先)、`PaletteKey`(string，其次)、`Label`、`Detail`、`PercentText`。

- 悬停气泡：`HoverChanged` 事件给源下标；`SetHoverAt(int sourceIndex)` / `ClearHover()` 反向联动图例。
- 中心文字由宿主叠 TextBlock，不进控件。

### 4.11 相机画面舞台

```xml
<ui:KxImageStage FrameSource="{Binding FrameImage}"
                 IdleText="等待相机…"
                 FrameStretch="Uniform"
                 FrameScalingMode="LowQuality"
                 GridVisibleWhenFrame="False"
                 GridStep="18"
                 ScanDuration="0:0:4.2" />
```

- **二选一**：`FrameSource` 绑定（MVVM）或 `ShowFrame()` / `ClearFrame()`（命令式），同一实例禁混用。
- 有帧自动停扫描、清帧自动恢复；`ScanEnabled="False"` 可彻底关扫描。
- 叠加层：`stage.Overlay.Children.Add(...)`（Canvas，ZIndex=5，在扫描带下方）。
- 纯 WPF 适用；HWND/ActiveX airspace 场景不适用。

### 4.12 高频帧呈现

```csharp
var surface = new KxFrameSurface { MaxFps = 30, MaxPixelWidth = 1920 };
surface.SurfaceChanged += bmp => image.Source = bmp;   // 挂一次，UI 线程回调

// 任意线程可调；返回即表示像素已拷走
surface.PushFrame(scan0, width, height, stride, KxFramePixelFormat.Bgr24);
```

- 支持 `Bgr24` / `Bgra32` / `Pbgra32`；源格式直拷，零转换。
- **`KxFrameSurface` 是 `IDisposable` 的帧缓冲对象，不是 `UIElement`**：XAML 里放不进去，
  由 code-behind / VM 持有，把 `SurfaceChanged` 给出的 `WriteableBitmap?` 赋给一个 `Image.Source`。
- UI 慢时自动丢帧（只保留最新帧），不会积压队列。
- alpha 语义红线见类头注释，格式错配会爆白。

### 4.13 转换器

```xml
<conv:InverseBoolConverter x:Key="InverseBool" />
<conv:TrueToVisibilityConverter x:Key="BoolToVis" />
<conv:NullToVisibilityConverter x:Key="NullToCollapsed" />
<conv:CapsuleRadiusConverter x:Key="CapsuleRadius" />
<!-- StringEqualsConverter 是 IMultiValueConverter，按需声明 -->
```

- 不要再手写同款 `IValueConverter`。
- 胶囊优先用 `KxCapsuleBorder`；只有第三方模板内部无法换标签时，才用 `CapsuleRadiusConverter`。
- 代码里构建绑定可用静态单例：
  `UiConverters.NullToCollapsed` / `UiConverters.TrueToVisible` / `UiConverters.CapsuleRadius`。

### 4.14 圆角裁剪 / 水波 / 自检

```xml
<!-- 卡片自动内缘裁剪（推荐，V2.10.8）：挂 Border，自动裁 Child、自动算半径 -->
<Border CornerRadius="13" BorderThickness="1" Padding="0"
        ui:KxRoundedClip.ContentClip="True">
  <Grid>…卡头/表头/内容…</Grid>
</Border>

<!-- 单个元素圆角裁剪（手动指定半径，DataGrid/图片等） -->
<DataGrid ui:KxRoundedClip.Radius="12" ... />

<!-- 背景水波：控件不命中鼠标，父级转发点击 -->
<Grid Background="Transparent" MouseLeftButtonDown="OnWaterClick">
  <ui:KxWaterRippleLayer x:Name="Water"
                         RingBrush="{DynamicResource PrimaryBrush}"
                         SplashBrush="{DynamicResource PrimaryGlowBrush}" />
</Grid>
```

```csharp
private void OnWaterClick(object sender, MouseButtonEventArgs e)
    => Water.Splash(e.GetPosition(Water));
```

```csharp
// Debug 首窗 ContentRendered + 每次页面切换布局完成后调用：
int bad = KxRadiusAudit.Scan(root, msg => logger.Warn(msg));
// 测试里可直接 Assert.Equal(0, bad)
```

### 4.15 日期时间选择器（日历 + 真实双针时钟）

```xml
<ui:KxDateTimePicker Value="{Binding StartTime, Mode=TwoWay}"
                     AccentBrush="{DynamicResource PrimaryBrush}"
                     ForeBrush="{DynamicResource FgBrush}"
                     MutedBrush="{DynamicResource MutedBrush}"
                     InputBackgroundBrush="{DynamicResource PanelBrush}"
                     InputBorderBrush="{DynamicResource BorderBrush}"
                     PanelBrush="{DynamicResource PanelBrush}"
                     CardBorderBrush="{DynamicResource BorderBrush}"
                     ButtonSecondaryBackgroundBrush="{DynamicResource PanelBrush}"
                     DialFaceBrush="{DynamicResource PanelBrush}"
                     DialFaceEdgeBrush="{DynamicResource BorderBrush}"
                     DialTrackBrush="{DynamicResource BorderBrush}" />
```

- **输入框自带默认尺寸 190×40**（`KxDateTimePickerLayout.FieldDefaultWidth`），
  宿主**不要再写 `Width`**；确实要改宽/高时显式赋 `Width` / `Height` 覆盖默认值。
- 点整个输入框弹出卡片（左日历右时钟）；`Esc` 与点卡片外部都能收起；
  日期与时分**即时写回** `Value` 并触发 `ValueChanged`，宿主不写弹层代码。
- 表盘 = 一组 1~12 + 60 刻度 + 长短双针：按下后拖哪根由距离决定（两针重合时内圈时针、
  外圈分针），按下本身不改值；时针转过 12 点自动翻转上午/下午，转两圈到次日同一时刻。
  点顶部「上午 / 下午」标签可直接平移 12 小时。
- 底部两键：今天（只改日期）/ 现在（日期 + 时分取当前，分钟截断）。**没有「完成」键**：
  选择即生效，收起靠点卡片外部或 `Esc`。
- 底部两键是自绘圆角按钮（半径 `KxDateTimePickerLayout.BottomButtonCornerRadius` = 8，
  1px `InputBorderBrush` 描边，悬停描边转 `AccentBrush`）；宿主不用传按钮专用色。
- 可选 `MinValue` / `MaxValue`（超界自动夹紧并把界面同步回真实值）、`DisplayFormat`、
  `PlaceholderText`；事件 `PopupOpened` / `PopupClosed`。
- 几何与交互算法唯一事实来源是 `Shared/KxClockDialCore.cs`，平台层只负责画与收事件；
  改行为先改 Shared，禁止在某一栈单独改算法。WinForms 用法见 `WinForms/README.md`。

---

## 5. 禁止清单（审计脚本会抓）

| ❌ 不要写 | 为什么 | ✅ 改成 |
| --- | --- | --- |
| `CornerRadius="99"` / `"999"` | WPF 按横/纵分别钳制，宽按钮会画成椭圆（三家宿主返工） | `ui:KxCapsuleBorder`（或 `CapsuleRadiusConverter`） |
| 自绘 `CheckBox` 开关模板 | 库内已有 `KxSwitch` / `KxCheckBox`，尺寸/动效/主题已对齐 | `KxSwitch`（ToggleButton）/ `KxCheckBox` |
| 自绘圆形图标按钮 | 悬停柔光、按压缩放、涟漪、动效全在 `KxIconButton` | `KxIconButton` |
| 每个弹窗手抄圆角骨架 | 标题条/三钮/ESC/圆角/投影口径会漂移 | 继承 `ChromeDialogWindow` |
| **弹窗 `Window.Resources` 里声明隐式样式**（`<Style TargetType="TextBox">` 无 x:Key） | net472 上基类 OnInitialized 注入早于窗口 Resources 的 BAML 加载，与 `KxShellDefaults.ImplicitStyleKeys` 重名即抛"已添加项"→ 开窗被 catch 吞（HJVision 四窗潜伏 17 天，V2.6.5 实测） | 隐式样式一律交基类注入；定制用元素级显式样式或换 `x:Key` |
| 小屏工控机上弹窗底部按钮被裁 | 窗口按 96DPI 设计像素写死、屏幕放不下 | 宿主设 `KxShellDefaults.AutoFitToScreen=true`（V2.6.5）；自带自适应体系的窗 `UseAutoFitDialog => false` |
| 自写 `InverseBool` / `BoolToVis` / `CapsuleRadius` 转换器 | 口径漂移（Trim/大小写/null 处理不一致） | 库转换器（§4.13） |
| 自绘环形图 | 命中测试/滞回/气泡/图例联动都有现成实现 | `KxDonutChart` |
| 每帧 `new BitmapSource` | 分配爆炸、UI 卡顿 | `KxFrameSurface` |
| 隐式样式劫持全局 | 库明确不做隐式样式，宿主也不应劫持第三方控件 | keyed 样式 + `BasedOn` |
| 控件里写死颜色 | 换肤不跟随 | 宿主主题 Token + `DynamicResource` |
| 输入框设非零垂直 `Padding` | 库模板已接管 Padding，v>0 会裁文本 | 只设 `VerticalContentAlignment` |
| `SelectedItem` 绑 `ComboBoxItem` 集合 | 选中项永远对不上，显示空 | `ItemsSource` 给字符串集合 |
| `KxThemeSwitchButton` 同时绑 `Command` | 与内部动画互相覆盖，"闪一下又变回去" | 只绑 `IsDarkTheme`（TwoWay） |
| 子类控件不重设 `DefaultStyleKeyProperty` | 继承父类样式键，`Generic.xaml` 里给子类写的样式不生效 | 静态构造里 `OverrideMetadata` |
| 系统钮/图标钮只设 `Background` 不给 `Template` | WPF 默认 Button 模板由系统主题画 hover chrome，浅蓝会盖掉宿主配的红色/主色（2026-12-03 弹窗 × 目检） | 用库 `TitleBar`，或自带最小 `ControlTemplate`（Border + ContentPresenter + TemplateBinding） |

---

## 6. 确无对应物时：自绘三条件

1. **先证明没有**：跑 `python tools/kx_ui_audit.py --list-controls`，再 grep 场景关键词；
   在提交说明里写一句"已查库，无对应物"。
2. **自绘质量**：
   - 颜色/字号/圆角全部走宿主主题 Token（`DynamicResource`），禁止写死；
   - 焦点视觉不要用系统默认黑色虚线（宿主统一 `AppFocusVisual` 或等价实现）；
   - 胶囊圆角用 `KxCapsuleBorder`，不要手写半高 Binding。
3. **登记**：在宿主 `AGENTS.md` 的复用矩阵里加一行：
   `控件名 | 用途 | 为什么库内没有 | 计划是否沉库`。

---

## 7. 自动审计（让"不复用"有成本）

```powershell
# 在宿主仓库根执行（Windows / Linux / macOS 均可，Python 3.7+，零第三方依赖）
python ThirdParty/Kaleidoscope/Kaleidoscope.UI/tools/kx_ui_audit.py src

# 看库内全部可用样式键 / 控件类
python ThirdParty/Kaleidoscope/Kaleidoscope.UI/tools/kx_ui_audit.py --list-controls

# CI / 提交前：高置信命中即失败
python ThirdParty/Kaleidoscope/Kaleidoscope.UI/tools/kx_ui_audit.py src --strict

# JSON 输出（给 Agent 解析）
python ThirdParty/Kaleidoscope/Kaleidoscope.UI/tools/kx_ui_audit.py src --json
```

规则（启发式，人工确认后再改）：

| 规则 | 抓什么 | 推荐 |
| --- | --- | --- |
| KX001 | `CornerRadius="99"` / 三位数超大圆角 | `KxCapsuleBorder` |
| KX002 | `CornerRadius="{Binding ActualHeight...}"` | 优先 `KxCapsuleBorder` |
| KX003 | 自定义 `*InverseBool*` / `*BoolToVisibility*` / `*CapsuleRadius*` 转换器类 | 库转换器 |
| KX004 | 自定义 `ControlTemplate TargetType="CheckBox"` | `KxCheckBox` / `KxSwitch` |
| KX005 | 自定义 `ControlTemplate TargetType="RadioButton"` 且含圆角 | `KxLangButton` / `KxNavButton` |
| KX006 | `WindowStyle="None"` + `AllowsTransparency="True"` 的自绘窗 | `ChromeDialogWindow` / `ChromeBorderlessWindow` |
| KX007 | 同文件手写 `—` / `▢` / `✕` 三系统钮 | `KxTitleMin/Max/CloseButton` |
| KX008 | 手写 `WriteableBitmap` 帧呈现 | `KxFrameSurface` |
| KX009 | `KxThemeSwitchButton` 同时绑 `Command`/`Click` | 只绑 `IsDarkTheme` |

豁免：在扫描根放 `.kx-ui-audit.json`（脚本会自动向上级目录查找，放仓库根即可）：

```json
{
  "allowRules": ["KX004", "KX005"],
  "ignore": ["**/Legacy/**", "**/obj/**"],
  "note": "本项目使用自有键板，样式族不合并；行为/结构类仍按库实现"
}
```

**KX002 的合法例外**：`Style` 的 `Setter` 里（如 `StatusChip`、`AppSwitch` 轨道）没法放
`KxCapsuleBorder` 元素，只能用库的 `CapsuleRadiusConverter` 绑定 `ActualHeight` ——
这属于"已经用了库转换器"，不是重复造轮子，看到 KX002 先确认是不是这种模板内部场景。

**退出码**：默认 0（只报告）；`--strict` 时**高置信**规则（KX001/KX003/KX008/KX009）命中返回 1；
低置信提示（KX002/KX004/KX005/KX006/KX007）不参与失败判定，避免误报卡住提交；
参数/路径错误返回 2。

---

## 8. 主题与宿主键板

### 8.1 两族并存，选一族

- **Kx 族**（`ShellStyles.xaml`）：HJVision 视觉，键名 `Brush.Shell.*`。
- **Fresh 族**（`FreshStyles.xaml`）：CureLine 视觉，键名 `Brush.Fresh.*`。

同一宿主不要混用两族视觉；混用会让按钮/输入在同一页出现两套圆角与配色。

### 8.2 宿主自有键板（如方案 E）怎么复用

可以只复用**行为/结构类**，不复用样式族：

| 可复用 | 说明 |
| --- | --- |
| `ChromeDialogWindow` / `ChromeBorderlessWindow` | 零键板依赖或只读少量键，行为完整 |
| `KxCapsuleBorder` / `KxRoundedClip` | 纯几何/裁剪，不依赖键板 |
| `KxIconButton` / `KxNavButton` / `KxToolGroup` | 颜色全靠宿主注入五件套/四色，库内零主题键 |
| `KxThemeSwitchButton` / `KxRefreshButton` / `KxPairPhoneButton` | 同上，显式给配色五件套 |
| 转换器 | 无主题依赖 |
| `KxRadiusAudit` | 无主题依赖 |

**不要**为了用 Kx 样式族而强行合并整套键板——会和宿主品牌色串色。样式类自绘时，
按 §6 登记，并在宿主 `AGENTS.md` 写清"为什么不合并库键板"。

### 8.3 键缺失的症状

`DynamicResource` 找不到键 = 静默空白/黑色，不报错。表现为"按钮文字看不见""图标发黑"
"弹窗标题栏白底白字"。排查顺序：

1. 宿主是否合并了 `ShellStyles.xaml`；
2. 宿主键板是否有该 `Brush.Shell.*` / `Fn.*` 键；
3. 是否用了 `StaticResource`（换肤不生效）；
4. 是否在 VM 里用 `ThemeService.GetBrush` 拿了一次性快照（换肤不跟随）。

---

## 9. 常见坑（来自各宿主血泪）

| 症状 | 根因 | 处理 |
| --- | --- | --- |
| 子类控件设了 `Foreground` 不生效、图标发黑 | 子类没重设 `DefaultStyleKeyProperty`，继承了父类样式键 | 静态构造 `OverrideMetadata(typeof(子类), ...)` |
| 输入框文字被裁 | 宿主设了非零垂直 `Padding`，库模板已接管 | 去掉垂直 Padding，用 `VerticalContentAlignment` |
| 下拉框选中项永远空 | `ItemsSource` 是 `ComboBoxItem` 集合，`SelectedItem` 绑字符串 | Items 给字符串集合 |
| 换肤后某些文字还是旧色 | `StaticResource` 或 VM 画刷快照 | 全部 `DynamicResource` |
| 弹窗浅色下标题栏白底白字 | `TitleBackground` 为 null 被 `ClearValue` | 每个弹窗写 `TitleBackground="{DynamicResource ...}"` |
| 最大化盖住任务栏 | 自绘窗没走工作区修正 | 用 `ChromeBorderlessWindow`，`FixMaximizedToWorkArea=True` |
| 圆角出现"橄榄球" | `CornerRadius=99` | `KxCapsuleBorder` |
| 按 Tab/Alt 出现黑色虚线 | 自绘样式没设焦点视觉 | 宿主统一 `AppFocusVisual`（参考 RFIDPostPro `Controls.xaml`） |
| 高频日志/报文卡顿 | `ItemsControl` 不虚拟化 | 用虚拟化 `ListBox`（`VirtualizationMode=Recycling`） |

---

## 10. 新宿主接入 checklist

- [ ] `xmlns:ui` / `xmlns:conv` 已声明
- [ ] 合并 `ChromeStyles` + `ShellStyles`（或 `FreshStyles`）+ 键板
- [ ] 主窗继承 `ChromeBorderlessWindow`；弹窗继承 `ChromeDialogWindow`
- [ ] 顶栏主题/刷新/配对用三个语义按钮，并给配色五件套
- [ ] 胶囊全部用 `KxCapsuleBorder`，无 `CornerRadius=99`
- [ ] 转换器用库版本，无同款自写类
- [ ] `AGENTS.md` 写有"UI 开工先读本指引"与复用矩阵
- [ ] 收尾跑 `kx_ui_audit.py`，高置信命中已处理或豁免
- [ ] Debug 首窗调用 `KxRadiusAudit.Scan`，日志无圆角告警
- [ ] 深浅两主题各目检一次（标题栏/图标/状态色）

---

## 附：给 Agent 的自检话术

> 在提交 UI 改动前，逐条回答：
>
> 1. 我新建的每个控件/样式/转换器，库里有对应物吗？（查 §3 + 审计脚本）
> 2. 我写的每个颜色，都是宿主主题键吗？
> 3. 我写的每个"两端半圆"，都是 `KxCapsuleBorder` 吗？
> 4. 我写的每个弹窗，都继承了 `ChromeDialogWindow` 吗？
> 5. 我有没有自写 `InverseBool` / `BoolToVis` / `CapsuleRadius`？
> 6. 我有没有在 `KxThemeSwitchButton` 上同时绑 `Command`？
> 7. 我的自绘件登记到宿主 `AGENTS.md` 了吗？

---

*本文件与 `README.md` 的分工：本文件负责"让 Agent 3 分钟选对"，README 负责"让维护者查全"。*
*库新增/重命名控件或样式键时，两处必须同一轮更新，否则下一个宿主一定会再踩。*
