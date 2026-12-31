# Kaleidoscope.UI（WPF）— 维护者口径

> **AI Agent 开工必读：[`AGENT_UI_GUIDE.md`](AGENT_UI_GUIDE.md)** —— 3 分钟决策树 + 最小代码 + 禁止清单。
> **找控件先查语义索引**：`python tools/kx_ui_index.py --find "<中文需求>"`（中文别名 → 控件名，
> 命中读 `../agent-index/cards/<栈>/<名字>.md`；返回「无命中」才是库里真的没有）。
> **想看控件长什么样**：[`../GALLERY.md`](../GALLERY.md)（实拍图，按场景分组）。
> 新建任何控件 / 样式 / 转换器之前先读上面三份；提交前跑
> `python tools/kx_ui_index.py --check`（索引防腐烂）与
> `python tools/kx_ui_audit.py <宿主目录> --strict`（重复造轮子审计）。
>
> **红线（V2.6.5 实测）**：弹窗 XAML 的 `Window.Resources` 里**禁止**声明与
> `KxShellDefaults.ImplicitStyleKeys` 重名的隐式样式（TargetType=TextBox/Button 等无 x:Key）——
> net472 上基类 `OnInitialized` 的注入早于窗口 Resources 的 BAML 延迟加载，同名键会让
> 开窗抛"已添加项"并被宿主 catch 吞掉（HJVision 四窗潜伏 17 天）。隐式样式一律交基类注入。

公司级 WPF 复用控件库——把各宿主 WPF 项目重复手抄的"骨架级 UI 资产"收口成库。
首建：宿主 CureLine V0.0.109 反哺（2026-11-18），下沉前完成了两程序 UI 资产盘点调研。

## 为什么有这个库

"换新客户做新界面时底层服务一行不改"是 kaleidoscope 的定位（AGENTS.md），界面层此前没有对应物：

- **圆角窗骨架**：CureLine 单仓 26 个弹窗手抄同一段骨架 XAML（WindowStyle=None +
  WindowChrome + Margin 14 + 圆角 Border + 投影 + 标题条 + ✕，逐窗 ~15 行），
  圆角 10 / 标题条 34 / 投影 Blur 24 全靠人肉对齐必然漂移。
- **按钮/输入族**：GhostButton / FreshButton / FreshInput / FreshCombo 等两程序
  App.xaml 各抄一份（仅 FreshPwdInput Padding 一处像素契约差异）。
- **主题键板**：语义键（`Brush.*` / `Brush.Fresh.*`）+ 双主题同名异值 + ThemeManager
  换字典的机制在两程序同构重复，键集合靠文本级测试锁。

上游先例：HuaJiVision-WPF 的 `SunnyDialog`（圆角窗基类）+ `SunnyTheme.xaml`（1649 行
语义键板）已验证过"基类+键板"路线——本库是公司内第二次落地，吸收其血泪（隐式样式
注入时机、圆角裁内容 Clip），按 CureLine 现行口径实现（无 Clip、无隐式注入，迁移后
与手抄窗逐像素一致）。

---

## 一、我要做什么 → 用哪个（控件复用索引）

> **立节缘由（2026-11-22 AIris 实训）**：AIris 主窗导航胶囊自绘了 ControlTemplate（还漏清
> WPF 默认焦点虚线框），而库内 `KxLangButton` 本就是"语言单选胶囊"导航形态——**库里有对应物
> 却没查**。教训固化为纪律：宿主新建任何控件/样式前，先跑本节末尾的检索命令对着场景表查一遍。
> 本表按"我要做个 X"组织，`→` 后是推荐控件/样式键。

| 场景（我要做个…） | 推荐控件 / 样式键 | 备注 |
| --- | --- | --- |
| 模态/非模态弹窗 | 继承 `ChromeDialogWindow`（XAML 根直接 `<ui:ChromeDialogWindow>`） | 圆角/标题条/三系统钮/ESC 全内置，宿主零自绘；**小屏适配**（V2.6.5）：宿主设 `KxShellDefaults.AutoFitToScreen=true` 即全部弹窗自动缩放到工作区，自带自适应体系的窗 override `UseAutoFitDialog => false` |
| 无边框主窗 / 自绘标题栏窗 | 继承 `ChromeBorderlessWindow` | 纯行为骨架（零键板），视觉宿主自绘；WindowChrome+最大化修正内置 |
| 窗体标题条 | `TitleBar` 控件 或 `WinTitleBar`/`WinTitleText`/`WinSysBtn`/`WinSysClose` 样式 | 直连窗手抄用样式版 |
| **窗体右上三系统钮（—/▢/✕）** | `KxTitleMinButton` / `KxTitleMaxButton` / `KxTitleCloseButton` | hover 内置（关闭=红底），glyph 由宿主 Content 给（—/▢·❐/✕）；勿自绘 |
| **顶部/侧栏导航胶囊项** | `KxLangButton`（RadioButton 胶囊导航形态）；命令式导航（点击切页、需要 `IsActive` 选中态）用 **`KxNavButton`（V2.5.0）** | `KxLangButton` 适合单选组语义；`KxNavButton` 适合底部 Dock/侧栏命令导航，四色由宿主注入、选中加粗内置。AIris 曾漏查自绘（本节缘由） |
| **顶栏/工具栏圆形图标按钮（26px 圆钮，悬停柔光 + 点击动效）** | **`KxIconButton`（V2.5.0）** | `Icon` 给 Geometry；`ClickMotion`=None/Spin/Wobble/Flip/Nod（Nod=垂直轻点头，适合账号/登录等常规入口），`ShowMotionArc` 开旋转光弧；悬停柔光/放大、按压缩放、点击涟漪内置。颜色走 `Foreground` 或显式 `GlowBrush`/`RingBrush`，库内零主题键 |
| **一组图标按钮装进玻璃胶囊（配对/刷新/主题这类工具组）** | **`KxToolGroup`（V2.5.0）** | `KxCapsuleBorder` 外壳 + 横向排列 + `Spacing`；Background/BorderBrush/BorderThickness/Padding 由宿主给。UIA 暴露为 Group，内部按钮各自可点（不再套 ListItem 吞 Invoke） |
| **底部/侧栏导航胶囊项（选中实底 + 加粗）** | **`KxNavButton`（V2.5.0）** | `IsActive` 选中态；`HoverBackground`/`HoverForeground`/`ActiveBackground`/`ActiveForeground` 四色注入，为空时按 Foreground 降透明度兜底。**不再用 `Tag="True"` 约定** |
| **整条底部导航做成"一块玻璃 + 滑动选中胶囊"（Liquid Glass 观感）** | **`KxLiquidGlassBar`（V2.7.0）** | 当 `ItemsControl.ItemsPanel` 用：玻璃底 + 弹簧滑动胶囊由控件画，子项用 `KxNavButton` 且 `ActiveBackground="Transparent"`，附加属性 `ui:KxLiquidGlassBar.IsActive` 与 `IsActive` 绑同一份数据。**禁止给它加额外视觉子层**（ItemsPresenter 要求模板应用时视觉子元素为 0，详见 CHANGELOG V2.7.0 踩坑）；**Rendering 不是无条件时钟**，订阅后必须自造脏区，收敛即退订 |
| **环形图 / 占比分布 + 悬停气泡** | **`KxDonutChart`（V2.5.0）** | 段数据弱类型：`Value`/`Brush`/`PaletteKey`/`Label`/`Detail`/`PercentText`；段色 `Brush` &gt; `PaletteKey` &gt; `FallbackBrush`；气泡 5 个颜色 DP；气泡挂窗口级 Adorner（不用 Popup，防飞出屏幕）；中心文字由宿主叠 TextBlock，`HoverChanged` / `SetHoverAt` 双向联动。**V2.5.1 命中重写**：`HitTestCore` 直接按 `_center/_radius/_thickness` 算环带（不再依赖弧线 `StrokeContains`——鼠标不动也会反复跳 `MouseLeave`），叠加进入 +1/+3px、退出 ±9px + 角度自适应滞回，内缘微调不再反复切换 |
| **按钮需要"循环播放点击动效"提醒用户（气泡/未读/待处理）** | **`KxIconButton.IsNudging`（V2.5.1）** | 置 true 后按 `ClickMotion` 的节奏反复播放点击动效 + 涟漪，直到置 false 或用户点击按钮（`OnClick` 自动停并复位）。气泡关闭时记得置回 false |
| **背景水面 + 点击浪花装饰（登录页 / 空态页 / 大屏背景）** | **`KxWaterRippleLayer`（V2.5.3）** | 透视压扁（`Perspective` 默认 0.45）的 7 道渐变波脊从右下角原点向外扩散，沿波脊切线排细长反光条 + 柔光斑，读成"波光粼粼"的水面；`Splash(Point)` 点击落水：水面压痕 + 3 道同心涟漪 + 沿脊光斑，另在屏幕空间立起主水锥 / 水翼 / 抛物线水珠。`RingBrush`/`SplashBrush` 由宿主注入；控件 `IsHitTestVisible=false`，父级 `MouseLeftButtonDown` 转发坐标。系统关闭窗口动画时静止省电，点击仍会强制播完一次 |
| 页签/Tab | `BrandTabItem` + `BrandTabControl`；班次双行页签用 `KxShiftTab`（ToggleButton） | |
| 右键/下拉菜单 | `WinContextMenu`/`WinMenuItem`/`WinMenuItemSub`/`WinMenuSeparator` | |
| 普通按钮（主/次/成功/警告/危险/成功） | Kx 族：`KxPrimaryButton`/`KxSecondaryButton`/`KxOkButton`/`KxWarnButton`/`KxDangerButton`/`KxSuccessButton`；Fresh 族：`FreshPrimaryButton`/`FreshButton`/`FreshDangerButton`/`FreshSuccessButton`；幽灵钮：`GhostButton`/`PrimaryGhostButton` | 两族并存选择：同宿主视觉语言统一选一族，勿混用 |
| 输入框 | `KxTextBox`（Kx 族）或 `FreshInput`（Fresh 族）；**两者 Padding 模板都已接管**——宿主元素级 Padding 不再生效或垂直内缩会裁文本（AIris 实训：`Padding="h,v"` 的 v>0 裁掉 PART_ContentHost 文本行），**禁设非零垂直 Padding**，居中交给 VerticalContentAlignment | |
| 密码框 / 数字框 / 日期 | `FreshPwdInput` 或 `KxPasswordBox` / `NumericUpDownLite` 控件 / `KxDatePicker` | 表单行组合用 `FormField` 控件（标签列+必填星标+ToolTip 整行） |
| 下拉选择（圆角卡片 + 独立投影） | **`KxSelectBox`（控件，V2.10.9）**；样式族老件 `KxComboBox` / `FreshCombo` | 零主题键：配色走 DP（`AccentBrush` / `ArrowBrush` / `PanelBrush` / `RowHoverBrush` / `SelectedBrush` / `SelectedForegroundBrush` / `PopupShadow`），下拉层内建 `KxShadowCard`（独立投影 + 自动留白）、条目容器 `KxSelectItem` 自带圆角悬停/选中态；保留原生 ComboBox API。**SelectedItem 绑字符串时 Items 请给字符串集合**（绑 ComboBoxItem 集合会让 SelectedItem 永远对不上显示空——AIris 实训同款错误） |
| 状态胶囊（OK/WARN/NG 徽标） | **形状两档**：圆角矩形档 `KxChip` + `KxChipText`（CornerRadius=7，多数宿主首选）；纯药丸档 `StatusChip` + `StatusChipText`（半圆端，HJVision 口径）——两档同 Tag 语义（Ok/Warn/Ng/Err/**Pri**），禁宿主手写 CornerRadius（AIris 曾 7 处手写 99"太尖锐"返工） | 语义色走 Dim 键板，深浅主题自动跟随 |
| 状态灯圆点 / 提示框 | `KxStatusDot`（Tag 同上） / `KxInfoBox`（Tag=Ok/Warn/Ng/Pri） | |
| 卡片 / KPI / 圆环 | `KxCard`（圆角+投影）/ `KpiCard`+`KpiLabel`+`KpiValue`+`KpiSub` / `KxRingBg`+`KxRingValue` / `KxIconBox` | 卡内放方角子元素（DataGrid/图片）在卡片 Border 上挂 `KxRoundedClip.ContentClip="True"` 自动裁内容（V2.10.8，半径=圆角−边框−内边距，自动跟随主题/Child）；单个元素手动裁才用 `KxRoundedClip.Radius` |
| 圆角+独立投影的浮层卡片（Popup / 菜单 / 弹层） | `KxShadowCard`（控件，V2.10.6；V2.11.20 起模板自动内容内缘圆角裁剪）+ `KxShadowPopup`（控件，V2.11.20） | 自动阴影留白（按投影 Blur/Depth 计算）+ 独立投影层，正文不挂 Effect；`CornerRadius` / `Shadow` / `CardWidth` / `CardHeight` 可配。Popup 里用 `KxShadowPopup` 包 `KxShadowCard` 当 Child：自动补偿留白偏移（`HorizontalOffset=-margin.Left`、`VerticalOffset=Gap-margin.Top`，随浅/深主题 36↔44 自动跟），宿主不要再手算 `-margin`；`Child` 非 `KxShadowCard` 时不碰自设偏移 |
| 数据表格 | `BrandGridHeader`/`BrandGridRow`/`BrandGridCell` | ListView/GridView 列头+行样式 |
| 表单标签体系 | `FormLabel86`/`FormLabel118`/`RequiredMark`/`HintText`/`HintWarnText`/`SectionTitle` | 86/118=标签列宽两种口径 |
| 开关 / 勾选 / 单选 | `KxSwitch` / `KxCheckBox` / `KxRadioButton` / `KxGridCheckBox` / `KxThemeSwitch`（深浅主题切换滑动轨道） | |
| 细滚动条 | `KxSlimScrollBar`（隐式化由宿主 BasedOn 再造） | |
| 顶栏容器 | `KxTopBar` | |
| **相机画面显示区"舞台"（底 + 网格 + 扫描动效 + 喂帧）** | `KxImageStage` 控件（替代普通 Grid；喂帧用 `FrameSource` 绑定或 `ShowFrame()` 命令式，叠加取 `Overlay` 画） | 纯 WPF 适用；三色/步距/时长/空态文本/拉伸可配 DP，默认主题键 `Brush.Shell.Stage*` 自动配色；有帧自动停扫描、空态自动恢复（内建联动）；HWND airspace 场景不适用。**视频场景另设 `GridVisibleWhenFrame=false`（真机帧不透明，省网格重绘）+ `FrameScalingMode=LowQuality`（双线性比默认 Fant 快数倍，视觉差异几乎不可见）** |
| **高频相机帧呈现（RTSP/USB 视频流，任意源像素格式）** | **`KxFrameSurface`（V2.4.6，替代宿主手写"每帧 new BitmapSource"或自管 WriteableBitmap）** | 复用 WriteableBitmap + 源格式直拷（`KxFramePixelFormat.Bgr24/Bgra32/Pbgra32`，零格式转换）+ 丢帧背压（UI 慢时只保留最新帧，队列零积压）+ 合并调度；`PushFrame(IntPtr/byte[], w, h, stride, fmt)` 任意线程可调、返回即像素已拷走；`SurfaceChanged` 里挂一次 `Image.Source` 即可。**alpha 语义红线见类头注释**（直通 alpha 错配 Pbgra32 会爆白） |
| **全屏毛玻璃遮罩（模态弹窗压暗/雾化底层）** | **`KxWpfFrost.TryCreateBackdrop(element, KxFrostOptions.ForTheme(isDark))`（V2.6.0）** | 截元素/整屏 → 缩图 + 多遍盒式模糊 + 叠磨砂色 → 冻结 `BitmapSource`；WinForms 对等物 `KxFrost`，算法同一份 `Shared/KxFrostCore.cs`；默认 2×3·2、α90/α100 实拍定档。**不是 DWM/实时模糊**——一次截屏出静态背景图，任意 Windows 版本/远程桌面都稳定 |
| **进程渲染模式（GPU/CPU）/ 远程串流双指针** | **`KxRenderPolicy.Apply(bool? forceSoftware)`（V2.4.6）** | 默认硬件渲染；自动检测 UU远程/向日葵/ToDesk/RustDesk/TeamViewer/AnyDesk/贝锐 才切软件渲染（避免远程双指针）；宿主主窗用 `UseLayeredWindow => !KxRenderPolicy.IsSoftwareRendering` 联动（分层窗强制整窗软件渲染，硬件环境必须关）。**必须在任何 Window 创建前调用** |
| **胶囊圆角（按钮/输入框/Chip/导航项/进度条/任意 Border 的"两端半圆"）** | **`KxCapsuleBorder` 控件（替代 `<Border>`，一行标签，V2.4.1）**；竖向窄条（滚动条 Thumb 等按宽度取半的）用 `Axis="Width"` | **禁写 `CornerRadius="99"`**：WPF 把横/纵半径分别钳到 宽/2、高/2，宽按钮会画成椭圆急收弧（HJVision/AIris/Sinan 三家宿主先后踩过）。控件构造即绑 `ActualHeight/2`，任意高度自动正确 |
| **日期 + 时间一起选（筛选时间范围、计划时间）** | **`KxDateTimePicker`（V2.8.0）** | 点整框弹"日历 + 表盘"下拉卡片，选择即生效（无"完成"键）；自带 190×40 默认尺寸，**宿主不要再写 Width**；配色全走依赖属性 |
| 布尔/等值/胶囊半径转换器 | `UiConverters` 静态单例（InverseBool/StringEquals/NullToVisibility/TrueToVisibility/CapsuleRadius） | 勿再手写同款 IValueConverter；胶囊优先用 `KxCapsuleBorder`，无法换标签（第三方模板内部）才用转换器 |

**自绘三条件（不满足即回去查表/沉库）**：①先跑检索命令确认库内确无同职责控件；
②自绘必须走宿主主题 Token（禁写死色值）且 `FocusVisualStyle="{x:Null}"` 清焦点框；
③自绘件登记到宿主 AGENTS.md 索引表——下一轮评审"该不该沉库"。

**圆角自检（V2.4.1，不再靠记性）**：宿主在 Debug 构建的首窗 `ContentRendered`、以及页面切换
布局完成后调 `KxRadiusAudit.Scan(root, msg => logger.Warn(msg))`——遍历可视树（含 ControlTemplate
内部展开的元素），把 `CornerRadius > min(宽,高)/2` 的 Border 逐条报出（尺寸、四角值、模板父）。
返回命中数，可直接接测试断言 `Assert.Equal(0, ...)`；故意用超大半径画拱形的元素用
`Tag="KxRadiusAudit.Skip"` 白名单。**"圆角太尖"从此是日志里的一条 WARN，而不是用户的一句抱怨。**

> **V2.4.2 起自检器自动跳过 `KxCapsuleBorder`**：胶囊构造即绑半高，单字徽标（18×20）必然
> "横向半径 > 宽/2"，但画出来正是胶囊该有的样子。不排除的话每块单字徽标都报一条 WARN，
> 真问题会被噪音淹没（Sinan 实测一次 6 条全属此类）。

**标题条副题颜色（V2.4.2）**：`ChromeDialogWindow.Subtitle` 的文字色默认取宿主键
`Brush.Shell.TitleSubFg`，**取不到回落 72% 白色**（CureLine / HJVision 的深色渐变标题条口径）。
宿主标题条是浅色时，在自己的 Light/Dark 键板各加一行即可，无需改库：

```xml
<SolidColorBrush x:Key="Brush.Shell.TitleSubFg" Color="#9A7B5A"/>
```

**检索命令（宿主仓库根执行；开工先跑，改库后再跑防漂移）**：

```powershell
# 中文需求 → 控件名（首选，含中文别名）
python ThirdParty/Kaleidoscope/Kaleidoscope.UI/WPF/tools/kx_ui_index.py --find "状态灯"

# 列出全部对外样式键（对着上面场景表查；支持 grep 语义词，如 Button/Chip/Tab/Title）
grep -o 'x:Key="[^"]*"' ThirdParty/Kaleidoscope/Kaleidoscope.UI/WPF/Themes/ShellStyles.xaml | sort
grep -o 'x:Key="[^"]*"' ThirdParty/Kaleidoscope/Kaleidoscope.UI/WPF/Themes/FreshStyles.xaml | sort
grep -o 'x:Key="[^"]*"' ThirdParty/Kaleidoscope/Kaleidoscope.UI/WPF/Themes/ChromeStyles.xaml | sort
# 自绘控件的默认样式在 Generic.xaml
grep -o 'TargetType="[^"]*"' ThirdParty/Kaleidoscope/Kaleidoscope.UI/WPF/Themes/Generic.xaml | sort
# 看某键完整定义（模板结构/触发器/Tag 契约）
grep -n -A 30 'x:Key="KxLangButton"' ThirdParty/Kaleidoscope/Kaleidoscope.UI/WPF/Themes/ShellStyles.xaml
```

---

## 二、内容清单

> 只列"宿主会直接碰"的件；每件的完整意图/依赖属性/最小用法见 `../agent-index/cards/wpf/`。
> **看长相去 [`../GALLERY.md`](../GALLERY.md)**。

| 类 | 文件 | 一句话 |
| --- | --- | --- |
| 圆角弹窗基类 | `Views/ChromeDialogWindow.cs` | 标题条 + 三系统钮 + 内容圆角裁剪 + ESC，XAML 根换标签即可 |
| 无边框主窗基类 | `Views/ChromeBorderlessWindow.cs` | 纯行为骨架（零键板）：WindowChrome + 最大化工作区修正 + 根框圆角 Clip |
| 外壳互操作 | `Views/KxShellInterop.cs` | WindowChrome 构造 / `WM_GETMINMAXINFO` 工作区修正 / 取屏与窗口矩形 |
| 屏幕适配 | `Views/KxScreenFit.cs` | L1 窗体尺寸自适应：`ScaleFor` / `FitDialog` / `ClampToScreen`（小屏缩放下限 0.80，大屏只缩不放） |
| 标题条 | `Views/TitleBar.cs` | 渐变底 + 底边线 + 顶角圆 + 图标胶囊 + 主副标题 + 三钮 |
| 圆角窗骨架样式 | `Themes/ChromeStyles.xaml` | `Fx.WinShadow` + `WinTitleBar`/`WinTitleText`/`WinTitleClose`/`WinSysBtn`/`WinSysClose` |
| Fresh 族按钮/输入 | `Themes/FreshStyles.xaml` | `GhostButton`/`PrimaryGhostButton`/`FreshButton`/`FreshPrimaryButton`/`FreshDangerButton`/`FreshSuccessButton`/`FreshInput`/`FreshPwdInput`/`FreshCombo`/`FreshComboItem` |
| Kx 族样式（主力） | `Themes/ShellStyles.xaml` | 按钮六档 / 状态两档 / 输入四件 / 开关 / 三系统钮 / Tab / 表格 / 菜单 / 勾选单选 / 表单标签 / KPI / 业务壳族（详见下节） |
| 自绘控件默认样式 | `Themes/Generic.xaml` | `KxIconButton`/`KxToolGroup`/`KxNavButton`/`KxShadowCard`/`KxDonutChart`/`KxWaterRippleLayer`/`KxLiquidGlassBar`/`KxSelectBox`/`KxSelectItem` 等 |
| 缺省键板 | `Themes/DefaultLight.xaml` / `DefaultDark.xaml` | 全键集缺省值（两板键集一致），新宿主零配置开箱 |
| 交互控件族 | `Views/KxIconButton.cs`、`KxToolGroup.cs`、`KxNavButton.cs`、`KxDonutChart.cs`、`KxWaterRippleLayer.cs`、`KxLiquidGlassBar.cs` | 圆形图标按钮 / 玻璃工具组 / 导航胶囊 / 环形图 / 水波层 / 液态玻璃导航条 |
| 日期时间 | `Views/KxDateTimePicker.cs`、`KxCalendarGrid.cs`、`KxClockDial.cs` | 日期 + 时钟一体选择框；日历网格与表盘可单独用 |
| 胶囊 / 圆角裁剪 | `Views/KxCapsuleBorder.cs`、`Views/KxRoundedClip.cs` | 真半圆容器（禁 CornerRadius=99）/ `ContentClip` 挂 Border 自动裁子内容（推荐，V2.10.8）+ `Radius` 单元素手动裁剪 |
| 下拉选择（V2.10.9） | `Views/KxSelectBox.cs`、`KxSelectItem.cs` | 圆角下拉框：输入框 + `KxShadowCard` 下拉卡片（独立投影 + 自动留白）+ 圆角条目容器；配色全走 DP、零主题键，保留原生 ComboBox API；自动 Popup 偏移补偿与最小下拉宽 |
| 阴影卡片容器 | `Views/KxShadowCard.cs` | 圆角 + 独立投影层 + 自动阴影留白（Popup / 页面 / 弹窗共用，正文不被 Effect 位图化） |
| 取像舞台 / 帧呈现 | `Views/KxImageStage.cs`、`Views/KxFrameSurface.cs` | 相机画面底 + 网格 + 扫描带（含喂帧）；高频帧呈现（WriteableBitmap 复用 + 丢帧背压） |
| 表单控件 | `Views/FormField.cs`、`NumericUpDownLite.cs`、`PasswordInput.cs`、`EyeIconView.cs` | 表单行 / 数字微调 / 带眼睛密码框 / 矢量眼 |
| 转换器 | `Converters/UiConverters.cs` | `InverseBoolConverter`/`StringEqualsConverter`/`CapsuleRadiusConverter`/`NullToVisibility`/`TrueToVisibility` + 静态单例 |
| 毛玻璃 | `Views/KxWpfFrost.cs` | 截屏 → 缩图 + 多遍盒式模糊 → 冻结 `BitmapSource` |
| 工具 | `Views/KxRadiusAudit.cs`、`Views/KxRenderPolicy.cs`、`Views/KxShellDefaults.cs` | 圆角自检 / GPU-CPU 渲染策略 / 宿主级常量 |

### 逐件细节（V2.1.0 → 当前）

**`ChromeDialogWindow`（圆角弹窗基类）**
- 内容槽自动：子类 XAML 根内容进骨架内容槽；`WindowStyle`/`AllowsTransparency`/`WindowChrome` 由基类构造设置。
- DP：`CaptionHeight`(34) / `Resizeable` / `ResizeBorderThickness`(6) / `ShowTitleBar`(false=自绘标题栏窗) /
  `ShowMinButton` / `ShowMaxButton` / `IsMaxButtonEnabled` / `CloseCommand` / `CancelCommand`(ESC→命令) /
  `Subtitle` / `TitleIconChar` / `TitleIcon` / `TitleBackground` / `UseLayeredTransparency`(false=HWND 窗物理 Region 圆角) /
  `FixMaximizedToWorkArea`（V2.2.1，缺省 false=老宿主不变；可缩放弹窗最大化盖任务栏的修正开关）。
- 宿主级常量走 `KxShellDefaults`：`ShadowMargin`(14) / `UseContentClip`(false) / `ImplicitStyleKeys`(null) /
  `Font`(null) / `ShowInTaskbar`(true) / `StartupLocation`(Manual) / `SysButtonWidth`(44) / `CloseFontWeight`(Normal) /
  `AutoFitToScreen`(false) / `EnableStageScanMotion`。缺省全部 = CureLine 现状；HJVision 启动一行配置切到 HJVision 口径。
- **V2.1.0 三合一**：融合宿主 HJVision 的 `SunnyDialog` / `ChromeDialog` 两基类全部能力
  （内容 Clip / 非分层 HWND 分支 / 窗级隐式样式注入 / ESC→Cancel / 标题副题与图标 / —/▢/× 三钮）。

**`ChromeBorderlessWindow`（无边框主窗，V2.2.0，YoloDetector 反哺）**
- 纯行为骨架：WindowStyle=None + 分层透明三件套 + WindowChrome 外壳 + 根 Border 圆角 Clip 同步 +
  最大化圆角归零 + `WM_GETMINMAXINFO` 最大化工作区修正（库内首件，防最大化盖任务栏）。
- **零键板依赖**（不引语义键不插视觉）；刻意不做标题条/系统三钮（留宿主自绘）；含 HWND 的窗禁用。
- `UseLayeredWindow` 虚属性（V2.4.3）：override 返回 false 即关分层、改走 `SetWindowRgn` 物理圆角，
  恢复窗口 ClearType（分层窗强制灰度抗锯齿；非分层窗 Background 须由宿主设不透明底色）。

**`KxScreenFit`（V2.6.5，HJVision-WPF 原版 V4.4.456 反哺）**
- `ScaleFor` 纯函数 / `FitDialog`（幂等，小屏等比缩小下限 0.80、大屏只缩不放）/ `WorkingArea` /
  `ClampToScreen` / `GetAppliedScale`；`WorkingAreaOverride` 供回归探针注入 1366×728 假工作区。
- `ChromeDialogWindow` 在 `KxShellDefaults.AutoFitToScreen=true` 时自动调用，并给内容槽挂 `LayoutTransform`
  （标题条/窗钮固定像素不缩）；自带自适应体系的窗 override `UseAutoFitDialog => false`。

**`ShellStyles.xaml` 的业务壳族（V2.3.0，ProductionStatistics 反哺）**
- 值逐像素取自宿主：`KxThemeSwitch`（主题开关滑动轨道）/ `KxShiftTab`（双行班次页签）/
  `KxLangButton`（语言单选胶囊）/ `KxCard`（圆角 18 + 投影）/ `KxIconBox`（26×26 主色弱底图标方块）/
  `KxTopBar`（顶栏容器）/ `KxInfoBox`（Tag 语义弱底 + 同色描边）/ `KxStatusDot`（Tag 语义状态灯）/
  `KxRingBg`+`KxRingValue`（稼动率圆环底环/值环）/ `KxSlimScrollBar`（10px 细滚动条）。
- 另补 `StatusChipText` 的 `Tag="Pri"` 触发（原仅 Ok/Warn/Ng/Err）。
- V2.3.1 补 `Fn.ShellRadiusBottom`（底缘圆角，与 `ShellRadiusTop` 成对）；V2.3.5 补取像舞台三键
  `Brush.Shell.Stage*`（两板键集一致）。

**`KxIconButton`（V2.5.0，Sinan 反哺）**
- 圆形图标按钮：`Icon`(Geometry) + `ClickMotion`(None/Spin/Wobble/Flip/Nod) + 悬停柔光/放大 +
  按压缩放 + 点击涟漪 + `ShowMotionArc` 光弧 + `IsNudging` 循环提醒（V2.5.1）。
- 颜色全由调用方注入（`Foreground`/`HoverForeground`/`GlowBrush`/`RingBrush`/`RippleBrush`），库内零主题键。
- 派生：`KxThemeSwitchButton`（太阳↔月亮连续形变，全程线描无填充：光芒外扩缩短 + 太阳圆放大成满月并行 0.46s（圆到满月时光芒刚好在 r13 缩尽消失）→ 满月变月牙 0.18s，共 0.64s；反向为月牙→满月→圆缩小 + 光芒向内聚拢恢复；**V2.11.17 起图标位默认 14px**——覆盖 `IconSize` 默认值，`KxIconButton` 其它按钮仍默认 20；需要与同组手机 / 刷新图标（20px）视觉等大的宿主在实例上显式设 `IconSize="20"`，司南顶栏即此做法）/ `KxRefreshButton` / `KxSettingsButton`（字体齿轮 MDL2 E713）/
  `KxPairPhoneButton`；动效参数收在 `Shared/KxIconButtonCore.cs`（两栈单源）。

**`KxThemeRevealTransition`（V2.11.9；V2.11.16 原生分层覆盖窗 + 双快照位图合成重写；V2.11.18 双按钮 stage 权重混合 + 收尾新主题终态；V2.11.19 旧图 PrintWindow 捕获 + 四角 alpha 重建 + 快照缓冲复用，RFIDPostPro 反哺）**
- 主题切换的双向圆形揭示过渡（静态类，非控件）：`TryPlayForApplication(applyTheme, accentColorProvider?, converge = false)`
  自动找可见应用窗口 → 拍 `Window.Content`（含底色的 Border/根元素）旧主题快照 → 调宿主的
  `applyTheme` 换资源字典 → 拍新主题快照 → 以顶栏 `KxThemeSwitchButton` 为圆心做圆形揭示；
  `TryPlay` 供自定义捕获源/宿主/圆心；`CancelCurrent` 打断/窗口关闭/离屏截图前清理（代际号防旧回调误删）。
- 实现（V2.11.16 性能根因重写；V2.11.19 起四文件分工：`KxThemeRevealTransition.cs` 公开 API/按钮 stage/几何、
  `.Capture.cs` 快照捕获、`.Bitmap.cs` 位图合成核心 `RevealSynthesis` + 降级会话 `WpfRevealSession`、
  `.Native.cs` 原生覆盖窗 `NativeRevealSession`）：
  - **双快照 + LUT 环带合成**：两张冻结快照转 32bpp 预乘 BGRA，每帧按时间轴查 1024 档 LUT 只重写
    「上一帧边界 → 本帧边界」环带像素（`ParallelRowThreshold=96` 按行 `Parallel.For` + 一阶差分递推 `dx²`），
    含圆角 shape alpha 修正；每帧合成约 1.4~1.7ms（旧径向渐变实现 175~220ms/帧）；
  - **主路径 = 原生分层覆盖窗**：独立 owned 窗口（`WS_EX_LAYERED|TRANSPARENT|TOOLWINDOW|NOACTIVATE`，
    点击穿透不抢焦点）+ `CreateDIBSection` 32bpp 内存 + 首帧整窗 / 后续 `UpdateLayeredWindowIndirect`
    脏区提交；动画期间隐藏主窗口内容根 `_host` 停掉 WPF 软件呈递（按钮形变 DP 仍由 WPF 动画时钟
    推进），覆盖窗每帧离屏渲染 26×26 DIP 局部 stage（V2.11.18 起新旧两套 stage：底板 + 独立
    `SunMoonGlyph` 镜像同步三形态 DP，按遮罩旧图权重混合）按预乘 alpha 叠到 DIB；V2.11.18 起
    环带完全在窗口外时 `UpdateRingCore` 早退（收缩前段/扩散末段不再整窗无效重写）；
  - **收尾防空白帧（V2.11.18）**：`t ≥ 1` 先把覆盖窗整窗换成新主题终态（按钮区直接新 stage，
    不再按收缩终态半径重涂旧浅色 stage）并恢复 `_host` 可见，再驻留 `FinishTailMs=120ms`（至少 2 帧
    `Rendering`；仅真实按钮形变 DP 还在变化时重渲镜像并局部提交，形变走完后零工作），等主窗口完成
    呈递才销毁覆盖窗；
  - **同步耗时（V2.11.18 口径）**：换肤后拍新快照前必须保留 `UpdateLayout()` 同步刷新 `DynamicResource`
    （实测 18~44ms；删掉会导致新快照仍为旧主题、过渡期间只播旧图，用户反馈“切换动效没有了”），
    `SampleButtonFill` 单次矩形 `CopyPixels` 采样；V2.11.18 时 SYNC 总阻塞约 136ms（浅→深）/ 97ms（深→浅）；
  - **快照捕获与缓冲复用（V2.11.19）**：旧图改 `PrintWindow(PW_RENDERFULLCONTENT=2)` 直抓窗口合成表面
    （1800×1030 @125% 12.9~25ms，比 RTB 40~54ms 省 20~30ms；失焦/遮挡/移屏仍可抓）；只在窗口矩形与
    host 物理尺寸/屏幕位置一致、且能确定根圆角（`source.Clip` 的 `RectangleGeometry` 或
    `Border.CornerRadius`）时采用，四角按圆角椭圆 4×4 超采样重建 alpha（alpha=0 清 RGB），条件不满足/
    失败/异常回退 RTB；新图换肤后窗口表面尚未重呈递，继续走 RTB；旧/新快照各复用一块静态像素缓冲
    （尺寸不变零分配，避免 2×~7.4MB LOH 数组），`SnapshotData.Pixels` 直接供合成与按钮 stage 使用；
    同步链实测 85~125ms（旧图 16~25 / apply 5~7 / `UpdateLayout` 16~18 / 新图 40~42 / `StartReveal` 7~8ms），
    动画期帧间隔中位 16.1ms、p90 17.6~18.5ms；
  - **降级路径 `WpfRevealSession`**（原生覆盖窗创建/提交失败时）：隐藏宿主子元素 + `WriteableBitmap`
    整窗覆盖层，仍是位图合成（比旧径向渐变快约 6 倍），受 WPF 呈递地板限制约 27~29ms/帧；
    V2.11.18 起按钮镜像同口径为新旧两层 stage（新在下、旧在上按半径线性淡出）。
- 方向（`converge` 参数）：`false`（默认）= 正向扩散（深→浅 / 太阳→月亮），旧图被从按钮圆心向外推开的
  透明孔擦除；`true` = 反向收缩（浅→深 / 月亮→太阳），旧图完整覆盖整窗（不挖按钮孔），外圆半径从
  全屏收到按钮圆心（`ConvergeEndRadius=0.5`）后移除覆盖层、新主题从窗口四周先露出。
  **V2.11.12 起**收缩方向叠按钮实时投影（独立 `SunMoonGlyph` 镜像，形态 DP 同源同步真实图标），
  **V2.11.16 起**该投影由位图合成器/原生覆盖窗统一渲染；**V2.11.18 起**改新旧两套 stage
  （旧：旧快照底色 + 旧前景色；新：新快照底色 + 新前景色）按揭示遮罩权重逐像素混合——揭示圆大于
  按钮时显示旧按钮、收进按钮区后自然切到新按钮，收尾驻留只用新 stage，消除浅→深收尾旧浅色圆盘；
  **V2.11.14 起**按钮总形变 0.64s（光芒/圆主段 0.46s + 月相段 0.18s），揭示 560ms 先结束、
  按钮在揭示后继续完成剩余光芒/月相形变（收尾驻留期间镜像继续同步）。
- 动效口径（节奏不变）：扩散起始透明孔包住按钮轮廓（按钮半径 + 1px，遮罩 Radius 除以
  `SolidEdgeStart`；找不到按钮/`TryPlay` 退回 `DefaultStartRadius=16`），按钮自身太阳/月亮形变与涟漪
  全程在新主题下可见；收缩方向不挖孔，旧图完整盖住窗口、只有按钮图标区由实时投影显示形变；
  总时长 560ms 分两段——扩散前 140ms 贴按钮蓄力晕开（透明孔约 14→43px，`QuadraticEase EaseOut`，
  对应按钮形变第一段起手），随后 420ms `SineEase EaseInOut` 扩散铺满并柔收；收缩为倒放（前 420ms
  `SineEase EaseInOut` 从全屏收近按钮，最后 140ms `QuadraticEase EaseIn` 加速收束到按钮圆心后移除
  覆盖层）；柔边 `SolidEdgeStart=0.86`（LUT 内多档 alpha 近似 S 曲线）；贴边一圈主色柔光带随边界
  同步移动（扩散尾段渐隐、收缩从 0 渐入后尾段淡出）。
- 与 `KxThemeSwitchButton` 的关联：圆心与默认光晕色来源自动从可见树里取 `KxThemeSwitchButton`
  （`RippleBrush` → `GlowBrush` → `HoverForeground`），找不到按钮回落内容中心；宿主不传色时再回落库键板
  `Brush.Shell.Primary` 与默认紫 `#7C3AED`。库内不出现任何宿主专有资源键 / x:Name。
- 纪律：捕获源必须拍窗口内容根（含底色），不能拍内部 Grid（会丢旧底色闪新主题）；柔光为像素合成柔光带
  （不用硬线描边圆环 / `DropShadowEffect`）；`applyTheme` 与入树/启动动画必须同一同步调用链；
  捕获失败返回 false 由调用方直接换肤，`applyTheme` 异常撤覆盖层后原样抛出；原生覆盖窗异常自动
  `CompleteSession` 并恢复宿主可见性，不残留顶层窗口。
- 启动阶段窗口未显示/最小化 → `TryPlayForApplication` 返回 false（启动不播动画）。
- 宿主用法：`ThemeService.Apply/SetDark` 里 `KxThemeRevealTransition.TryPlayForApplication(() => ApplyCore(dark), ResolveRevealAccentColor, converge: dark)`；
  `MainWindow.OnClosed` 调 `CancelCurrent()`；离屏截图 harness 在换肤后调 `CancelCurrent()`。

**`KxDonutChart` / `KxWaterRippleLayer` / `KxLiquidGlassBar`**
- 环形图：段数据弱类型 + 悬停浮起/气泡/入场扫入/图例联动的细节见上表「环形图」行。
- 水波层：透视压扁波脊 + 沿脊反光条 + `Splash(Point)` 点击浪花；`IsHitTestVisible=false`，父级转发坐标。
- 液态玻璃导航条（V2.7.0）：`Panel` 派生专供 `ItemsControl.ItemsPanel`；玻璃底 + 1px 亮边 + 顶缘内高光
  缓存为冻结 `DrawingGroup`；选中胶囊按两路弹簧（位置/宽度）滑动、按住放大抬升；静止后立即退订
  `CompositionTarget.Rendering`（库内实测静止 CPU≈0）。

**`KxImageStage`（V2.3.5 / V2.3.6，AIris 反哺）**
- 继承 `Grid`：舞台底 + 网格底纹 + 主色扫描光带（4.2s 循环）；宿主 XAML 子元素直接落 `Children`，
  code-behind 的 `ActualWidth`/`SizeChanged` 用法零改动。
- 三色 DP `StageBackground`/`GridLineBrush`/`ScanBrush`（默认 null = 取 `Brush.Shell.Stage*` 随主题）；
  行为 DP `ScanEnabled`/`GridStep`(18)/`ScanDuration`(4.2s)；生命周期防空转（不可见/卸载停动画）。
- 喂帧：`FrameSource` 绑定（MVVM）或 `ShowFrame()`/`ClearFrame()`（**任意线程安全**）；
  `IdleText` / `FrameStretch` / `Overlay`。**二选一红线**：同实例禁混用两种喂帧方式。

**`KxFrameSurface`（V2.4.6）**：WriteableBitmap 复用 + 源格式直拷 + 丢帧背压 + 合并调度，
`PushFrame` 任意线程；适用 RTSP/USB 视频流。

**`KxSelectBox` / `KxSelectItem`（V2.10.9，RFIDPostPro 反哺）**
- 继承 `ComboBox` / `ComboBoxItem`：保留 `ItemsSource` / `SelectedItem` / `DisplayMemberPath` / `ItemTemplate`
  等原生 API，非可编辑下拉；
- `KxSelectBox`：输入框 = 圆角 Frame + 悬停/键盘聚焦/展开 `AccentBrush` 描边层 + `ContentPresenter`
  （SelectionBoxItem 四件套）+ 矢量箭头 Path + 覆盖整块透明 ToggleButton；默认 `Height=34` /
  `Padding=12,0` / `MaxDropDownHeight=260` / `Cursor=Hand` / `FocusVisualStyle=null`；
- 下拉层 `Popup` 内放 `KxShadowCard`（独立投影 + 自动留白），代码按 `EffectiveShadowMargin` 补偿
  `HorizontalOffset=-margin` / `VerticalOffset=4-margin`，并按 `ActualWidth` 设 `ScrollViewer.MinWidth`
  （仅 `CardWidth=NaN` 自适应时）；配色 DP：`AccentBrush` / `ArrowBrush` / `PanelBrush` /
  `PopupShadow` / `RowHoverBrush` / `SelectedBrush` / `SelectedForegroundBrush` / `CornerRadius`；
- `KxSelectItem`：圆角 7 透明底，`IsHighlighted` → `RowHoverBrush`、`IsSelected` 在后 →
  `SelectedBrush` + `SelectedForegroundBrush`；`PrepareContainerForItemOverride` 绑定前景色与三个 Brush；
- **选中前景色坑位**：`ContentPresenter` 直接写 `TextElement.Foreground="{TemplateBinding Foreground}"`
  时模板触发器优先级低于元素上的本地 TemplateBinding，选中项文字不会变色（实测变纯黑）；
  改为内嵌本地 Style（默认绑 `TemplatedParent.Foreground`，`DataTrigger IsSelected=True` 切
  `SelectedForegroundBrush`）。

**`KxWpfFrost`（V2.6.0，IrisVision 反哺）**：`Blur` / `TryBlur` / `CreateBackdrop` / `TryCreateBackdrop` /
`Upscale`，与 WinForms `KxFrost` 共用 `../Shared/KxFrostCore.cs`；`RenderTargetBitmap` 抓像素 → 内核 →
冻结 `BitmapSource`，DPI 感知；**不引 `System.Drawing.Common`**（net8 目标无此程序集）。

**兄弟工程**：`../WinForms` —— WinForms 侧圆角/胶囊控件族（`KxThemeTokens` 色板 Token 层 +
`KxPillButton`/`KxPillInput`/`KxPillComboBox`/`KxGroupCard`/`KxStatusPill` 等，零 SunnyUI 依赖，
net472+net8.0-windows 多目标），详见 [`../WinForms/README.md`](../WinForms/README.md)。

---

## 三、接入指南

### ① 合并字典（App.xaml）

```xml
<Application.Resources>
  <ResourceDictionary>
    <ResourceDictionary.MergedDictionaries>
      <!-- 缺省键板（可省：宿主自带同名语义键时不必合并） -->
      <ResourceDictionary Source="pack://application:,,,/Kaleidoscope.UI;component/Themes/DefaultLight.xaml"/>
      <!-- 骨架样式 + 控件族 -->
      <ResourceDictionary Source="pack://application:,,,/Kaleidoscope.UI;component/Themes/ChromeStyles.xaml"/>
      <ResourceDictionary Source="pack://application:,,,/Kaleidoscope.UI;component/Themes/FreshStyles.xaml"/>
      <ResourceDictionary Source="pack://application:,,,/Kaleidoscope.UI;component/Themes/ShellStyles.xaml"/>
    </ResourceDictionary.MergedDictionaries>
  </ResourceDictionary>
</Application.Resources>
```

主题换皮：宿主 `ThemeManager` 替换宿主键板字典（`MergedDictionaries[0]`）即可——
控件引的是语义键，宿主键板值变、控件自动跟随（CureLine 同款机制）。

### ② 弹窗改继承基类

```xml
<ui:ChromeDialogWindow x:Class="YourApp.SomeWindow"
    xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
    Title="标题" Width="720" Height="560"
    Resizeable="True">          <!-- 可缩放窗才写；定高弹窗缺省 false -->
  <!-- 原根内容原样保留（手抄骨架删除） -->
</ui:ChromeDialogWindow>
```

```csharp
public partial class SomeWindow : ChromeDialogWindow   // code-behind 基类同步改
```

### ②' 主窗/自绘标题栏窗改继承 `ChromeBorderlessWindow`

顶栏是宿主业务内容、视觉自成体系的窗（主窗等）走纯行为基类——零键板依赖，
宿主不合并库字典也可用：

```xml
<ui:ChromeBorderlessWindow x:Class="YourApp.MainWindow"
    xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
    CaptionHeight="62" CornerRadius="14">   <!-- 标题区高度/圆角半径按宿主顶栏传 -->
  <Border CornerRadius="14">                <!-- 根 Border：视觉圆角与溢出裁剪的载体 -->
    ...（顶栏/内容全部自绘）
  </Border>
</ui:ChromeBorderlessWindow>
```

WindowStyle/AllowsTransparency/Background/WindowChrome 由基类构造设置（子类 XAML 不重复声明）；
根 Border 的 CornerRadius 应与 CornerRadius DP 一致（基类在最大化/还原时直接改写根 Border 本地值，
还原恢复取 DP 值）；最大化工作区修正缺省内建（`FixMaximizedToWorkArea`，勿关）。

> 宿主主 csproj 若用 submodule/子目录方式引用，submodule 排除规则必须含 `<Page Remove="...">`
> （UseWPF 默认通配会把库 .xaml 当 Page 扫进宿主编译，实测 MC3074）。

### ③ 裁剪目标框架（离线构建用）

默认 `TargetFrameworks=net472;net8.0-windows`，net8 宿主（CureLine/CureStation/CimGateway）行为不变。
net472 宿主若想彻底不碰 net8 targeting pack（工厂离线机），在**宿主仓库根**的
`Directory.Build.props` 设一行即可：

```xml
<PropertyGroup>
  <KaleidoscopeUITargetFrameworks>net472</KaleidoscopeUITargetFrameworks>
</PropertyGroup>
```

效果：restore/build 只走 net472，`project.assets.json` 的 `libraries` 为空（零 NuGet 包）；
宿主 csproj 的 `ProjectReference` 写法完全不变。需要临时恢复双目标时显式传
`-p:KaleidoscopeUITargetFrameworks="net472;net8.0-windows"`。

---

## 四、键名契约（改 = 全库宿主回归）

控件引用的语义键清单见 [Themes/DefaultLight.xaml](Themes/DefaultLight.xaml) 头注释
（V2.1.0 全键集：Fresh 36 键 + Shell 族 45 键——`Brush.Shell.*` / `Fn.Shell*` /
`Fx.Shell*` 为 Kx 族控件样式键；V2.3.0 再补业务壳族 9 键：`Brush.Shell.Theme*` 七键
+ `Fn.ShellCardRadius` + `Fx.ShellCardShadow`/`Fx.ShellTheme*Shadow`，缺省板共 90 键）。

**键名是契约、键值可换皮**——`DynamicResource` 缺键 = 静默空白（不报错，现场肉眼难查），
宿主必须提供键板或合并缺省键板。宿主侧应有"库字典引用的语义键 ⊆ 宿主键板键集"
的文本级契约测试（参考 CureLine `KaleidoscopeUiContractTests`，照搬其
`ThemeDictionaryTests` 模式；ProductionStatistics 侧为
`tools/E2ETests/Run-ThemeContractTests.ps1`，同时校验两本主题键集一致）。

【V2.1.0 宿主键板补段红线】宿主主题字典追加库契约键段时**必须写字面值、禁止
`<StaticResource x:Key="A" ResourceKey="B"/>` 元素转发**——net472 BAML 下转发元素
实测键值错位（Effect 拿到相邻键值，宿主主窗首帧崩，HJVision 冒烟抓包）；
CureStation/CimGateway 键板补 Shell 段已按字面值落。

### 程序私有像素契约（宿主覆盖通道）

`FreshPwdInput` 的 `Padding`（库缺省 `10,0,8,0`）这类逐程序校准值，宿主在本地
App.xaml 重定义同名键覆盖即可（CureStation=`3,0,8,0`，来历：PasswordBox 内部渲染
无 TextBoxView 内缩，做"账号/密码首字符左缘对齐"校准的值；动值须目检截图像素比对）。

### 接入实况（V2.2.0 起三宿主，现 9 个）

| 宿主 | 框架 | 接法 | 状态 |
| --- | --- | --- | --- |
| CureLine（CureStation/CimGateway） | net8.0-windows | HintPath net8 DLL，合并 ChromeStyles+FreshStyles（缺省板不并），宿主键板 143/74 键 | 灰度 3 窗，23 窗待第二波 |
| HJVision-WPF | net472 | ProjectReference（自动选 net472 产物），合并 ChromeStyles+FreshStyles+ShellStyles，宿主 ThemeLight/Dark 追加库契约键段（字面值），KxShellDefaults 一行配置切 HJVision 口径 | **51 窗全切**（36 SunnyDialog+9 ChromeDialog+6 直连窗借用静态方法） |
| YoloDetector | net472 | ProjectReference，**只继承 ChromeBorderlessWindow 不合并任何字典**（零键板基类） | 主窗 1 窗全切，全量回归 182 用例+三态目检零变化 |
| ProductionStatistics | net472 | ProjectReference，合并 DefaultLight+FreshStyles+ShellStyles，宿主主题追加库契约键段（字面值，133/133 键） | **V2.3.0 主窗全切**（除 KPI 卡片外壳/DataGrid 刻意保留） |
| AIris / IrisVision / Sinan / RFIDPostPro | net472 | ProjectReference，按需合并四字典 | 按页接入中 |
| 新宿主 | 任意 | 合并 DefaultLight+ChromeStyles+FreshStyles+ShellStyles 四字典零配置开箱 | — |

---

## 五、路线图

| 波次 | 内容 | 状态 |
| --- | --- | --- |
| 第一波 | 圆角弹窗基类 + 骨架样式 + 按钮/输入族 + 缺省键板 + 转换器 + 契约测试 | ✅ V2.0.0 |
| 1.5 波 | net472 多目标 + 弹窗基类三合一（HJVision SunnyDialog/ChromeDialog）+ TitleBar/ShellStyles/表单控件迁入去 Sunny 化 + KxShellDefaults + HJVision 51 窗全切 | ✅ V2.1.0 |
| 第二波 | 主窗基类 + ThemeManager 沉库 + ViewModelBase——主窗行为地基已落地（`ChromeBorderlessWindow` V2.2.0；带键板视觉的品牌主窗基类仍待 CureLine 口径） | 部分落地 |
| 2.5 波 | 业务壳族反哺（`KxThemeSwitch`/`KxShiftTab`/`KxLangButton`/`KxCard`/`KxIconBox`/`KxTopBar`/`KxInfoBox`/`KxStatusDot`/`KxRingBg`·`KxRingValue`/`KxSlimScrollBar` 十一件 + 缺省键板补 9 键；库内 `{StaticResource Fn.*}` 统一改 `{DynamicResource}`） | ✅ V2.3.0 |
| 第三波 | 状态徽章族（StateBadge：状态枚举 DP + `Brush.Tint{State}`/`Pill{State}` 同名键约定）；卡片双层骨架控件；分页条控件 | 规划 |
| WinForms 双栈 | `../WinForms` 已建（KxThemeTokens 色板 + 圆角控件族），扩面等真实宿主诉求 | 骨架 ✅ V2.1.0 同轮 |

## 六、下沉纪律

- 沉进来的件必须是"口径来源明确"的（哪个宿主验证过、值一字未动）；凭空新设计的
  控件不收——库是提炼器不是设计稿。
- 隐式样式一律不做（全局劫持宿主是最大坑）；宿主要隐式化在宿主内
  `BasedOn="{StaticResource 库键}"` 再造。
- 零硬编码色：颜色全走语义键 DynamicResource；新键先加进 Default 键板 + 契约测试。
- 改口径（圆角/高度/投影参数/键名）= 影响所有宿主，先在宿主侧目检像素再动，
  CHANGELOG 记一笔。
- **改完外观要重跑画廊**：`tools/KxGallery`（WPF）/ `tools/KxGalleryWin`（WinForms）
  重新生成 `docs/gallery/`，否则 `../GALLERY.md` 的图与代码不符。
