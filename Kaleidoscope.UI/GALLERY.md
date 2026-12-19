# 控件画廊 — 全库长什么样

**这一页只回答一个问题：库里的控件到底长什么样、叫什么名字。**
找控件（"我要做个状态灯" → 用哪个）请用 `kx_ui_index.py --find`；这一页是它的图册版。

所有图都是**真实控件渲染**，不是设计稿：WPF 侧用 `tools/KxGallery` 离屏渲染（缺省浅色键板，
2× 像素），WinForms 侧用 `tools/KxGalleryWin` 真窗体 `PrintWindow` 抓图。图中文案是演示数据。

| 项 | 值 |
| --- | --- |
| 库版本 | WPF **2.10.9** / WinForms **1.13.2** |
| 键板 | `Themes/DefaultLight.xaml`（宿主可同名覆盖换品牌色） |
| 重新生成 | `dotnet build Kaleidoscope.UI/tools/KxGallery/KxGallery.csproj` → 跑 exe 输出到 `docs/gallery/` |
| 图里的控件名 | 都是**样式键**（`Style="{StaticResource 键}"`）或**控件类**（`<ui:类名>`） |

**目录**

| 段 | 内容 |
| --- | --- |
| [0. 弹窗骨架](#0-弹窗骨架) | 圆角弹窗基类（最常用的一件） |
| [1. 按钮族](#1-按钮族) | Kx 六档 / Fresh 三档 / 幽灵钮 / 窗口三钮 |
| [2. 状态与徽标](#2-状态与徽标) | 两种胶囊形状 / 状态灯 / 提示条 |
| [3. 输入族](#3-输入族) | 输入框 / 密码 / 下拉 / 日期 / 开关 / 勾选 |
| [4. 卡片与指标](#4-卡片与指标) | 卡片 / KPI / 图标方块 / 独立投影阴影卡片 |
| [5. 数据表格](#5-数据表格) | 列头 / 行 / 单元格 |
| [6. 表单标签体系](#6-表单标签体系) | 标签列宽 / 必填星标 / 提示文字 / 表单行 |
| [7. 页签与分段](#7-页签与分段) | 常规 Tab / 双行班次页签 / 单选胶囊 |
| [8. 图标按钮与工具组](#8-图标按钮与工具组) | 圆形图标钮 / 玻璃工具组 / 四个语义按钮 |
| [9. 导航](#9-导航) | 命令式导航按钮 |
| [10. 环形图](#10-环形图) | 占比分布 + 中心文字 |
| [11. 日期时间](#11-日期时间) | 一体选择器 / 日历 / 表盘 |
| [12. 取像舞台](#12-取像舞台) | 相机画面底 + 网格 + 扫描带 |
| [13. 胶囊容器](#13-胶囊容器) | 任意宽度真半圆 |
| [14. 圆角下拉](#14-圆角下拉) | 圆角下拉框（输入框 + 展开卡片结构 + 条目普通/选中态） |
| [WinForms 侧](#winforms-侧) | 胶囊按钮 / 圆角输入 / 分组卡片 |
| [没上图的件](#没上图的件为什么) | 需要真实交互或动画的控件 |

---

## 0. 弹窗骨架

![圆角弹窗](docs/gallery/00-dialog.png)

| 件 | 说明 |
| --- | --- |
| `ChromeDialogWindow`（控件类） | 圆角 + 标题条 + 三系统钮 + 投影留白 + 内容圆角裁剪。**XAML 根标签换成它、code-behind 基类同步改，骨架就全有了**，不用手抄 15 行 |
| `TitleBackground` | 标题条底色。浅色主题下**必须显式给**（不给会被库 `ClearValue` 清成白色、白字看不见） |
| `Subtitle` | 标题右侧副题（图中的"读写器一 · 192.168.0.171"） |
| 内容区 | 就是普通 WPF 内容，`FormField` / `KxInfoBox` / 按钮直接往里放 |

> 26 个弹窗手抄同一段骨架（CureLine 单仓实测）就是这件存在的理由。`KxShellDefaults.UseContentClip = true` 是"弹窗四角全圆"的唯一开关。

---

## 1. 按钮族

![按钮族](docs/gallery/01-buttons.png)

| 位置 | 样式键 | 用途 |
| --- | --- | --- |
| 第 1 行 | `KxPrimaryButton` / `KxSecondaryButton` / `KxDangerButton` / `KxOkButton` / `KxWarnButton` / `KxSuccessButton` | Kx 族按钮六档：主 / 次 / 危险 / 成功 / 警告 / 成功描边 |
| 第 2 行 | `FreshPrimaryButton` / `FreshButton` / `FreshDangerButton` | Fresh 族（CureLine 视觉语言）。**同宿主只选一族，不要混用** |
| 深色条 | `PrimaryGhostButton` / `GhostButton` | 幽灵钮，配色是**白色半透明**，只能放在深色标题条上 |
| 深色条右 | `KxTitleMinButton` / `KxTitleMaxButton` / `KxTitleCloseButton` | 窗口三系统钮（— ▢ ✕），hover 内置（关闭=红底），glyph 由宿主 `Content` 给 |

---

## 2. 状态与徽标

![状态与徽标](docs/gallery/02-status.png)

| 行 | 件 | 说明 |
| --- | --- | --- |
| 1 | `KxChip` + `KxChipText` | 圆角矩形档（CornerRadius=7），多数宿主首选。`Tag` 取 `Ok`/`Warn`/`Ng`/`Err`/`Pri` |
| 2 | `StatusChip` + `StatusChipText` | 纯药丸档（两端半圆），HJVision 口径，`Tag` 语义同上 |
| 3 | `KxStatusDot` | 语义状态灯，套在 `Ellipse`/`Border` 上，`Tag` 同上 |
| 4 | `KxInfoBox` | 语义提示条（弱底 + 同色描边），`Tag` 同上 |

> **禁止宿主手写 `CornerRadius`**：AIris 曾 7 处手写 `99` 被判"太尖锐"返工。两档胶囊形状不同，别用一个套另一个。

---

## 3. 输入族

![输入族](docs/gallery/03-inputs.png)

| 位置 | 件 | 说明 |
| --- | --- | --- |
| 行 1 | `KxTextBox` | 圆角输入框。**禁设非零垂直 `Padding`**（会裁掉文本行） |
| 行 1 | `PasswordInput`（控件类） | 密码框 + 内置眼睛图标，可切换明文 |
| 行 1 | `NumericUpDownLite`（控件类） | 数字微调框（WinForms NumericUpDown 的 WPF 替身） |
| 行 2 | `KxComboBox` | 圆角下拉框。`Items` 请给**字符串集合**，别给 `ComboBoxItem` |
| 行 2 | `KxDatePicker` | 日期框（只到日期；要时分用 `KxDateTimePicker`） |
| 行 3 | `KxSwitch` | 胶囊开关，`ToggleButton` 语义，`IsChecked` 双向绑 |
| 行 3 | `KxCheckBox` / `KxRadioButton` | 勾选 / 单选 |

---

## 4. 卡片与指标

![卡片与指标](docs/gallery/04-cards.png)

| 位置 | 件 | 说明 |
| --- | --- | --- |
| 左 1 | `KxCard` | 圆角 + 投影内容卡片。卡里放 DataGrid / 图片等方角子元素时，卡片 Border 加 `ui:KxRoundedClip.ContentClip="True"` 自动裁内容（半径按圆角−边框−内边距算） |
| 左 2 | `KpiCard` + `KpiLabel` + `KpiValue` + `KpiSub` | KPI 数字卡四件套（指标名 / 大数字 / 补充说明） |
| 左 3 | `KxIconBox` | 26×26 主色弱底图标方块，常与卡片组合 |
| 右 | `KxShadowCard` | 圆角 + 独立投影层 + 自动阴影留白的浮层卡片（Popup / 菜单 / 弹层共用），内容不被 Effect 位图化 |

---

## 5. 数据表格

![数据表格](docs/gallery/05-grid.png)

| 样式键 | 目标类型 | 说明 |
| --- | --- | --- |
| `BrandGridHeader` | `DataGridColumnHeader` | 列头。**自定义模板必须补 `PART_RightHeaderGripper`**，否则列宽拖不动 |
| `BrandGridRow` | `DataGridRow` | 行样式（含交替行与选中态） |
| `BrandGridCell` | `DataGridCell` | 单元格样式 |

---

## 6. 表单标签体系

![表单标签](docs/gallery/06-typography.png)

| 位置 | 件 | 说明 |
| --- | --- | --- |
| 行 1 | `FormLabel118` / `FormLabel86` | 表单标签，两种标签列宽（118 / 86） |
| 行 1 | `RequiredMark` | 必填星标 |
| 行 1 | `SectionTitle` | 区块小标题 |
| 行 1 | `HintText` / `HintWarnText` | 弱化提示 / 警告色提示 |
| 行 2 | `FormField`（控件类） | 表单行：标签列 + 必填星标 + 右侧编辑器 + 错误提示。`LabelWidth` / `Required` / `EditorHeight` |

---

## 7. 页签与分段

![页签与分段](docs/gallery/07-tabs.png)

| 位置 | 件 | 说明 |
| --- | --- | --- |
| 上 | `BrandTabControl` + `BrandTabItem` | 常规页签（选中项底边指示条） |
| 中 | `KxShiftTab` | 双行页签（主标题 + 副标题），`ToggleButton` 语义，适合班次切换 |
| 下 | `KxLangButton` | 单选组语义的胶囊分段（`RadioButton`）。选中实底 + 白字 |

---

## 8. 图标按钮与工具组

![图标按钮与工具组](docs/gallery/08-iconbuttons.png)

| 行 | 件 | 说明 |
| --- | --- | --- |
| 1 | `KxIconButton`（控件类） | 26px 圆形图标按钮。图标由宿主给 `Icon`（24 网格 `Geometry`），`ClickMotion` 选动效：`None`/`Spin`/`Wobble`/`Flip`/`Nod` |
| 2 | `KxToolGroup`（控件类） | 把 2~5 个小控件装进一个玻璃胶囊（底/边框/间距统一） |
| 3 | `KxThemeSwitchButton` | 深/浅主题开关（月亮↔太阳形变）。**只绑 `IsDarkTheme`，不要再绑切换命令** |
| 3 | `KxRefreshButton` | 刷新（图标转一圈），只绑 `Command` |
| 3 | `KxSettingsButton` | 设置（字体齿轮 MDL2 E713，点击续转 + 悬停预转一齿） |
| 3 | `KxPairPhoneButton` | 手机扫码配对（图标摇摆） |

> 四个语义按钮的尺寸/图标/动效/无障碍名都在控件里，宿主只给配色五件套（`Foreground` / `HoverForeground` / `GlowBrush` / `RingBrush` / `RippleBrush`）+ 业务绑定。

---

## 9. 导航

![导航](docs/gallery/09-navigation.png)

| 件 | 说明 |
| --- | --- |
| `KxNavButton`（控件类） | 命令式导航按钮，`IsActive` 表达选中态（胶囊底自动真半圆 + 文字加粗）。四色由宿主注入：`HoverBackground` / `HoverForeground` / `ActiveBackground` / `ActiveForeground` |

> 整条导航要做"一块玻璃 + 弹簧滑动胶囊"时用 `KxLiquidGlassBar`（需作为 `ItemsControl.ItemsPanel`，见库 README 场景表）。

---

## 10. 环形图

![环形图](docs/gallery/10-donut.png)

| 件 | 说明 |
| --- | --- |
| `KxDonutChart`（控件类） | 按 `Value` 切段，悬停段浮起 + 提亮 + 环绕气泡。段数据给 `Value` / `Brush` / `Label` / `Detail` / `PercentText` |
| 中心文字 | **库不画**，宿主叠一个 `TextBlock`（图里就是这种标准用法） |
| 图例 | 宿主自建，`SetHoverAt` / `HoverChanged` 可与图双向联动 |

> 折线 / 柱状 / 趋势图库里没有——别把它当通用图表库。

---

## 11. 日期时间

![日期时间](docs/gallery/11-datetime.png)

| 位置 | 件 | 说明 |
| --- | --- | --- |
| 上 | `KxDateTimePicker`（控件类） | 日期 + 时钟一体：点整个输入框弹下拉卡片（左日历右表盘），选择即生效。**自带 190×40 默认尺寸，宿主不要再写 `Width`** |
| 左下 | `KxCalendarGrid`（控件类） | 42 格日历（月份标题 + 切月 + 星期表头），可单独用 |
| 右下 | `KxClockDial`（控件类） | 单环 1~12 + 刻度 + 长短双针，拖动改时间（上午/下午靠转圈或点标签） |

---

## 12. 取像舞台

![取像舞台](docs/gallery/12-stage.png)

| 件 | 说明 |
| --- | --- |
| `KxImageStage`（控件类） | 替代普通 `Grid` 的相机画面区：底 + 网格底纹 + 主色扫描光带。喂帧 `FrameSource` 绑定或 `ShowFrame()`（任意线程安全）；有帧自动停扫描、清帧回空态 |
| 配色 | 默认走 `Brush.Shell.Stage*` 三键随主题变；`ScanEnabled` / `GridStep` / `ScanDuration` / `IdleText` 可配 |

> **纯 WPF 适用**。WinForms / HWND airspace（ActiveX 盖住 WPF 元素）场景不适用。

---

## 13. 胶囊容器

![胶囊容器](docs/gallery/13-capsule.png)

| 件 | 说明 |
| --- | --- |
| `KxCapsuleBorder`（控件类） | 替代 `<Border>`，构造即绑 `ActualHeight/2`，任意宽度都是**真半圆**。竖向窄条（滚动条 Thumb 等）用 `Axis="Width"`（图下方竖条） |

> **禁写 `CornerRadius="99"`**：WPF 把横/纵半径分别钳到宽/高的一半，宽按钮会画成椭圆急收弧——HJVision / AIris / Sinan 三家宿主先后踩过。

---

## 14. 圆角下拉

![圆角下拉](docs/gallery/14-select.png)

| 位置 | 件 | 说明 |
| --- | --- | --- |
| 左 | `KxSelectBox`（控件类，V2.10.9） | 圆角下拉输入框：圆角框 + 矢量箭头 + 选中值文本，悬停/键盘聚焦/展开叠 `AccentBrush` 描边。配色全走 DP（零主题键），默认 `Height=34` / `Padding=12,0` / `MaxDropDownHeight=260` |
| 右 | `KxShadowCard` + `KxSelectItem`（下拉卡片结构） | 下拉层 = Popup 内 `KxShadowCard`（独立投影 + 自动留白）；条目 `KxSelectItem` 圆角 7：普通 / 选中（`SelectedBrush` + `SelectedForegroundBrush`），悬停态用 `RowHoverBrush`。图为静态展开示意，真实展开由 Popup 呈现并由控件自动补偿阴影留白偏移 |

> 先查库：新增下拉框直接用 `KxSelectBox`，**不要手写 ComboBox 模板**。条目容器由 `GetContainerForItemOverride` 自动生成，无需在 XAML 里写 `KxSelectItem`。

---

## WinForms 侧

![WinForms 按钮](docs/gallery/win-01-buttons.png)

| 位置 | 件 | 说明 |
| --- | --- | --- |
| 行 1 | `KxPillButton`（`Variant`=`Default`/`Ghost`/`Ok`/`Danger`/`Warn`） | 自绘胶囊按钮，语义档实底/描边；`PillShape`=`Capsule`（默认）/`Rounded`/`Auto` |
| 行 2 | `OkLine` / `DangerLine` / `Rounded` | 语义描边两档 + 圆角矩形档（图右） |

![WinForms 输入](docs/gallery/win-02-inputs.png)

| 件 | 说明 |
| --- | --- |
| `KxPillInput` | 圆角/胶囊输入框：外壳自绘 + 内嵌原生 `TextBox`，光标/IME/选区全原生。`Text` / `PlaceholderText` / `PasswordChar` 透传 |
| `KxPillComboBox` | 圆角下拉框：外壳自绘 + 隐藏原生 `ComboBox` 管数据。`Items` / `SelectedIndex` / `SelectedIndexChanged` 与原生一致 |
| `KxPillDisplay` | 圆角只读展示框 |

![WinForms 卡片](docs/gallery/win-03-cards.png)

| 件 | 说明 |
| --- | --- |
| `KxGroupCard`（控件类） | 带**悬浮胶囊标题**的分组卡片（替代系统 GroupBox）。`new KxGroupCard("设备通讯")` → `Add` 之后调 `EnsureTitlePill()`；改标题 `SetTitle()` |
| `KxStatusPill`（控件类） | 语义状态胶囊：`SetState(KxStatusKind.Ok, "运行中")`，宽度随文本自动量算（第三参可给宽度上限） |
| `KxPillButton` | 同上 |

> WinForms 侧共 32 件（含 `KxRoundForm` / `ShellDialogForm` 圆角窗体基类、`KxFrost` 毛玻璃、`KxDropList` 圆角下拉列表、`KxTitleBar` 标题栏控件）。完整清单见 `agent-index/UI_INDEX.md`，用法细节见 `WinForms/README.md`。

---

## 没上图的件（为什么）

| 件 | 为什么没图 |
| --- | --- |
| `ChromeBorderlessWindow` | 无边框主窗是**行为骨架**（零键板、视觉全宿主自绘），单看它是空窗口 |
| `KxLiquidGlassBar` | 必须作为 `ItemsControl.ItemsPanel` 才有内容，且选中胶囊是弹簧动画 |
| `KxWaterRippleLayer` | 常驻波 + 点击浪花是动画，静态帧说明不了效果 |
| `KxImageStage` 的扫描带 | 图里是空态；扫描光带在动画相位上，静态截不到 |
| `KxFrost` / `KxWpfFrost` | 毛玻璃要"有背景可模糊"才看得出，脱离宿主背景是灰片 |
| `KxDropList` / `KxDropDownRound` / `KxTitleBar` | 需要真实弹出/窗口上下文，单独实例化不渲染 |
| `KxRoundForm` / `ShellDialogForm` / `KxDialogChrome` | 同弹窗基类：需要真实窗体交互（WinForms 侧另有 `win-03` 的卡片与状态胶囊） |
| 转换器 / 附加属性（`KxRoundedClip` / `KxScreenFit` / `KxRadiusAudit` …） | 无外观，是行为/工具 |

> 这些件的"长什么样"由宿主决定，看它们的详情卡（`agent-index/cards/`）比看截图更有用。
