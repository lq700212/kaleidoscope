# Kaleidoscope.UI 控件索引（自动生成，勿手改）

> 库版本 2.11.20｜类 68｜可检索样式键 56｜生成命令 `python WPF/tools/kx_ui_index.py --build`
>
> **Agent 用法**：先 `--find "<需求>"` → 命中后读 `cards/<栈>/<名字>.md` 拿最小示例 →
> 完整源码与调用方用 codegraph。本页是兜底：`--find` 未命中时才从头扫一遍。

## WPF 控件类（Kaleidoscope.UI.Views）（35）

- **ChromeBorderlessWindow** `Window` — WPF 无边框主窗基类：WindowChrome 拖拽区+最大化工作区修正+根框圆角。｜别名：无边框主窗 / 主窗口 / 自绘标题栏 / borderless / 定制窗体  
  `WPF/Views/ChromeBorderlessWindow.cs:76`
- **ChromeDialogWindow** `Window` — WPF 圆角弹窗基类：标题栏+三系统钮+阴影留白+内容圆角裁剪，XAML 根换标签即可。｜别名：弹窗 / 对话框 / 模态窗 / 圆角弹窗 / dialog / modal  
  `WPF/Views/ChromeDialogWindow.cs:91`
- **EyeIconView** `FrameworkElement` — 密码框内嵌的眼睛矢量图标（显示/隐藏两态）。｜别名：眼睛图标 / 密码可见 / eye icon  
  `WPF/Views/EyeIconView.cs:23`
- **FormField** `ContentControl` — 表单字段行：标签+必填标记+右侧输入控件容器+错误提示。｜别名：表单项 / 字段行 / 标签输入 / 必填 / form field  
  `WPF/Views/FormField.cs:22`
- **KxCalendarGrid** `FrameworkElement` — 日历网格（月份标题+切月+星期表头+42 日格），日期选择器内部件，也可单独用。｜别名：日历 / 月历 / 日期网格 / calendar  
  `WPF/Views/KxCalendarGrid.cs:44`
- **KxCapsuleBorder** `Border` — 两端半圆的胶囊容器，任何宽度都保持真半圆，禁止手写 CornerRadius=99。｜别名：胶囊 / 半圆 / 药丸 / 圆角条 / capsule / pill / 标签底  
  `WPF/Views/KxCapsuleBorder.cs:58`
- **KxClockDial** `FrameworkElement` — 时钟表盘：单环 1~12+60 刻度+长短双针，拖动改时间。｜别名：表盘 / 时钟 / 时间盘 / clock dial  
  `WPF/Views/KxClockDial.cs:51`
- **KxDateTimePicker** `FrameworkElement` — 日期+时钟一体选择框：点整个输入框弹下拉卡片，左日历右表盘，选择即生效。｜别名：日期选择 / 时间选择 / 日期时间 / 选时间 / 选择时间 / 时间输入框 / 日历 / 时钟 / datetime / datepicker / 筛选时间 / 时间范围  
  `WPF/Views/KxDateTimePicker.cs:63`
- **KxDonutChart** `FrameworkElement` — 交互式环形图：按值切段，悬停段浮起+提亮+环绕气泡，支持图例反向驱动。｜别名：环形图 / 饼图 / 占比 / donut / pie / 统计图 / 分布图  
  `WPF/Views/KxDonutChart.cs:69`
- **KxFrameSurface** `IDisposable` — 高频帧呈现（复用 WriteableBitmap，低开销），适合相机/视频流。｜别名：高频帧 / 视频帧 / 实时画面 / frame / 预览  
  `WPF/Views/KxFrameSurface.cs:92`
- **KxIconButton** `Button` — 圆形图标按钮（26px），自带悬停柔光/按压回弹/点击涟漪，ClickMotion 选动效。｜别名：图标按钮 / 圆形按钮 / 小按钮 / icon button / 动效按钮 / 圆形入口  
  `WPF/Views/KxIconButton.cs:84`
- **KxImageStage** `Grid` — 相机画面舞台：网格背景+扫描线+占位态。｜别名：取像区 / 相机画面 / 图像显示 / 扫描线 / image stage  
  `WPF/Views/KxImageStage.cs:73`
- **KxLiquidGlassBar** `Panel` — 整块玻璃质感的导航条容器，选中项下方弹簧胶囊（所有子项 IsActive=false 时自动收起胶囊）。｜别名：玻璃导航条 / 底部导航 / 侧边导航 / glass bar / dock  
  `WPF/Views/KxLiquidGlassBar.cs:86`
- **KxNavButton** `Button` — 命令式导航按钮，IsActive 表达选中态（胶囊底自动半圆）。｜别名：导航按钮 / 侧栏项 / 菜单项 / nav / 选中态导航  
  `WPF/Views/KxNavButton.cs:54`
- **KxPairPhoneButton** `KxIconButton` — 顶栏手机配对按钮：图标摇摆提醒。｜别名：手机配对 / 扫码配对 / pair phone / 二维码  
  `WPF/Views/KxPairPhoneButton.cs:31`
- **KxRadiusAudit** `-` — 遍历可视树检查圆角是否超出容器（开发期自检工具）。｜别名：圆角自检 / 圆角扫描 / radius audit / 检查圆角  
  `WPF/Views/KxRadiusAudit.cs:52`
- **KxRefreshButton** `KxIconButton` — 顶栏刷新按钮：图标转一圈，只绑 Command。｜别名：刷新按钮 / 重新加载 / refresh  
  `WPF/Views/KxRefreshButton.cs:35`
- **KxRoundedClip** `-` — 附加属性：ContentClip=True 挂在带 CornerRadius 的 Border 上，自动给 Child 挂内缘圆角裁剪（半径=圆角−边框−内边距，随主题/Child 变化自动同步）；Radius 用于给单个方角元素手算裁剪。｜别名：圆角裁剪 / 裁剪 / 子元素圆角 / clip / 卡片内容圆角 / 卡片圆角残缺 / 自动裁剪子内容 / 内缘圆角 / border 圆角裁剪  
  `WPF/Views/KxRoundedClip.cs:42`
- **KxScreenFit** `-` — 窗口按屏幕工作区等比缩放（小屏适配），内容 LayoutTransform、标题条不缩。｜别名：屏幕适配 / 小屏适配 / 窗口缩放 / DPI / 分辨率适配  
  `WPF/Views/KxScreenFit.cs:54`
- **KxSelectBox** `ComboBox` — 零主题键圆角下拉选择框（控件）：输入框 + KxShadowCard 下拉卡片（独立投影 + 自动留白）+ 圆角条目容器 KxSelectItem；配色全走依赖属性，保留原生 ComboBox API。｜别名：圆角下拉 / 圆角下拉框 / 下拉选择 / 下拉框 / 组合框 / select / combobox / 零主题键下拉 / 展开卡片  
  `WPF/Views/KxSelectBox.cs:65`
- **KxSelectItem** `ComboBoxItem` — KxSelectBox 的默认条目容器：透明底圆角 7，悬停按 RowHoverBrush、选中按 SelectedBrush + SelectedForegroundBrush，三个配色由宿主下拉控件自动绑定。｜别名：下拉条目 / 下拉选项 / 选项容器 / 圆角条目 / select item / 选中项  
  `WPF/Views/KxSelectItem.cs:28`
- **KxSettingsButton** `KxIconButton` — 顶栏设置按钮：字体齿轮字形（MDL2 E713），点击续转+悬停预转一齿。｜别名：设置按钮 / 齿轮按钮 / 配置入口 / settings  
  `WPF/Views/KxSettingsButton.cs:50`
- **KxShadowCard** `ContentControl` — 圆角+独立投影层+自动阴影留白的通用卡片容器，Popup/页面/弹窗共用，避免 DropShadowEffect 被窗口矩形裁切或正文被位图化；模板自动给 PART_Card 挂 KxRoundedClip.ContentClip 裁内缘圆角（V2.11.20），子元素方角背景不会盖圆角。｜别名：阴影卡片 / 投影卡片 / 浮动卡片 / Popup 卡片 / 弹层卡片 / 菜单卡片 / 圆角阴影 / 阴影留白 / shadow card  
  `WPF/Views/KxShadowCard.cs:50`
- **KxShadowPopup** `Popup` — 自动补偿 KxShadowCard 阴影留白的 Popup（V2.11.20）：Child 为 KxShadowCard 时按 EffectiveShadowMargin 自动设 HorizontalOffset/VerticalOffset，可见卡片左对齐目标左缘、顶边距目标底边 Gap（默认 4），随主题留白（浅 36/深 44）自动跟随；偏移归控件管，不要在宿主手算 -margin。｜别名：阴影弹层 / Popup 留白补偿 / 下拉弹层 / 弹出卡片容器 / 阴影卡片弹窗 / shadow popup  
  `WPF/Views/KxShadowPopup.cs:47`
- **KxShellDefaults** `-` — 随宿主走的壳参数缺省值（UseContentClip 弹窗四角全圆、ShadowMargin 投影留白）。｜别名：壳参数 / 全局开关 / 内容圆角裁剪开关 / shell defaults  
  `WPF/Views/KxShellDefaults.cs:33`
- **KxShellInterop** `-` — 壳层 Win32 互操作封装（拖动/最大化/DPI），一般不直接用。｜别名：Win32 互操作 / 窗口句柄 / shell interop  
  `WPF/Views/KxShellInterop.cs:41`
- **KxThemeRevealTransition** `-` — 主题切换双向圆形揭示过渡（静态助手）：深→浅从顶栏主题按钮轮廓向外扩散、浅→深从窗口四周向按钮圆心反向收缩（整窗 560ms = 前 140ms 贴按钮蓄力 + 后 420ms 铺开柔收；收缩不挖按钮孔，旧图完整覆盖整窗；V2.11.18 起按钮投影为新旧两套 stage（旧快照底色+旧前景色 / 新快照底色+新前景色，均同步真实图标 Phase/Radius/RayProgress）按揭示遮罩权重混合，收尾只用新 stage，消除浅→深收尾旧浅色圆盘；V2.11.14 起按钮总形变 0.64s（光芒外扩/圆放大主段 0.46s + 月相段 0.18s），揭示先结束、按钮光芒/月相在其后继续；V2.11.16 起重写为双快照 LUT 环带位图合成 + 独立原生分层覆盖窗 UpdateLayeredWindowIndirect 脏区提交，动画期隐藏主窗内容根停掉 WPF 软件呈递、环带在窗外早退、收尾 120ms 驻留（仅形变 DP 变化才刷新按钮镜像），原生失败才降级 WPF 位图覆盖层；V2.11.19 起旧图优先 PrintWindow 直抓 + 四角圆角 alpha 重建（不满足回退 RTB）、新图走 RTB、旧/新快照复用静态像素缓冲，捕获拆到 KxThemeRevealTransition.Capture.cs；按钮图标镜像尺寸读真实图标 ActualWidth/Height、兜底取按钮 IconSize（14/20 自适应）），宿主只传换主题字典回调并按方向传 converge。｜别名：主题切换过渡 / 换肤动画 / 换肤过渡 / 圆形揭示 / 从按钮扩散 / 反向收缩 / 扩散换色 / theme reveal / reveal transition  
  `WPF/Views/KxThemeRevealTransition.cs:109`
- **KxThemeSwitchButton** `KxIconButton` — 顶栏主题开关：太阳↔月亮单链连续形变（深→浅：光芒向外扩散并越来越短 + 太阳圆同步放大成满月，圆到满月 R9 时在 r13 缩尽消失→满月变月牙；浅→深：月牙→满月→圆缩小 + 光芒从外围聚拢恢复成 r9~r11；全程线描无填充，光芒/圆主段 0.46s、月相段 0.18s，共 0.64s），只绑 IsDarkTheme，不要再绑切换命令；V2.11.17 起图标位默认 14px（覆盖 IconSize 默认值，KxIconButton 其它按钮仍默认 20；需要与同组 20px 图标按钮视觉等大的宿主在实例上显式设 IconSize="20"，司南顶栏做法；V2.11.15 曾把库默认改 20，已回退）；换肤过渡配合 KxThemeRevealTransition（V2.11.16 起揭示由原生分层覆盖窗位图合成驱动；V2.11.18 起新旧两套按钮 stage 按揭示权重混合、收尾驻留只用新主题 stage，浅→深收尾不再残留旧浅色圆盘；V2.11.19 起旧图 PrintWindow 捕获 + 四角 alpha 重建 + 快照缓冲复用；V2.11.14 起按钮形变在揭示结束后继续完成，收尾驻留期间镜像继续同步）。｜别名：主题切换 / 深浅色切换 / 暗黑模式 / 换肤按钮 / 月亮太阳 / theme toggle  
  `WPF/Views/KxThemeSwitchButton.cs:90`
- **KxToolGroup** `ItemsControl` — 把 2~5 个小控件装进一个玻璃胶囊（统一底/边框/圆角）。｜别名：工具组 / 图标组 / 玻璃胶囊 / toolbar  
  `WPF/Views/KxToolGroup.cs:38`
- **KxWaterRippleLayer** `FrameworkElement` — 自绘水波背景装饰层（常驻波+点击波）。｜别名：水波纹 / 背景动画 / ripple / 装饰动效  
  `WPF/Views/KxWaterRippleLayer.cs:48`
- **KxWpfFrost** `-` — WPF 侧毛玻璃背景工具。｜别名：毛玻璃 / 模糊 / 亚克力 / frost / blur  
  `WPF/Views/KxWpfFrost.cs:66`
- **NumericUpDownLite** `TextBox` — 轻量数字微调框（WinForms NumericUpDown 的 WPF 替身）。｜别名：数字微调 / 数字框 / 上下箭头 / numeric / spinner / 步进  
  `WPF/Views/NumericUpDownLite.cs:28`
- **PasswordInput** `UserControl` — 密码输入控件，内嵌眼睛图标可切换明文。｜别名：密码输入 / 密码框带眼睛 / password / 切换明文  
  `WPF/Views/PasswordInput.cs:28`
- **SunMoonGlyph** `FrameworkElement` — 设计稿 24 单位坐标系的太阳/月亮合一纯线描图形（无填充）：Radius 控制太阳圆 R4↔满月圆 R9，Phase 控制满月↔月牙，RayProgress 控制 8 条光芒外扩缩短（r9~r11→r13 缩短到消失，不再往回收；静态太阳/月亮外观不变），内置 PlayToSunAsync/PlayToMoonAsync 两段链式动画（光芒外扩/圆放大与反向并行的主段 0.46s + 月相段 0.18s，总 0.64s）；主题按钮内部件，一般不当独立控件用。｜别名：月牙 / 月亮图形 / 月相 / 太阳图形 / 太阳光芒 / 满月 / moon / sun / sun moon glyph  
  `WPF/Views/SunMoonGlyph.cs:57`
- **TitleBar** `UserControl` — 圆角自绘窗的标题条：品牌渐变底+图标+主副标题+三系统钮。｜别名：标题栏 / 标题条 / title bar / 拖拽区  
  `WPF/Views/TitleBar.cs:53`

## WinForms 控件类（Kaleidoscope.UI.WinForms）（33）

- **KxBackdrop** `-` — WinForms 自绘控件沿父链找 IKxBackdropProvider 重画真实父级背景，避免纯色铺底在渐变/图片上露出色块。｜别名：父级背景 / 背景提供器 / 自绘铺底 / backdrop / 渐变背景绘制  
  `WinForms/KxBackdropProvider.cs:78`
- **KxCalendarGrid** `Control` — 日历网格（月份标题+切月+星期表头+42 日格），日期选择器内部件，也可单独用。｜别名：日历 / 月历 / 日期网格 / calendar  
  `WinForms/KxCalendarGrid.cs:44`
- **KxClockDial** `Control` — 时钟表盘：单环 1~12+60 刻度+长短双针，拖动改时间。｜别名：表盘 / 时钟 / 时间盘 / clock dial  
  `WinForms/KxClockDial.cs:39`
- **KxCloseButton** `Label` — 自绘关闭按钮（✕，悬停变红）。｜别名：关闭按钮 / 叉号 / close  
  `WinForms/KxCloseButton.cs:43`
- **KxDateTimePicker** `Control` — 日期+时钟一体选择框：点整个输入框弹下拉卡片，左日历右表盘，选择即生效。｜别名：日期选择 / 时间选择 / 日期时间 / 选时间 / 选择时间 / 时间输入框 / 日历 / 时钟 / datetime / datepicker / 筛选时间 / 时间范围  
  `WinForms/KxDateTimePicker.cs:52`
- **KxDialogChrome** `IDisposable` — 挂件式弹窗外壳：不改继承链，给任意窗体加圆角+渐变标题条+系统钮。｜别名：弹窗外壳挂件 / 给现有窗体加圆角标题 / dialog chrome  
  `WinForms/KxDialogChrome.cs:64`
- **KxDropDownRound** `-` — ToolStripDropDown 圆角外壳（Region 裁剪+内缩描边）。｜别名：下拉圆角外壳 / ToolStripDropDown 圆角 / dropdown round  
  `WinForms/KxDropDownRound.cs:55`
- **KxDropList** `IDisposable` — 自绘圆角下拉列表（圆角底+描边+全自绘行）。｜别名：下拉列表 / 选择列表 / drop list / 下拉菜单  
  `WinForms/KxDropList.cs:48`
- **KxFrostOptions** `-` — WinForms 毛玻璃参数（模糊半径/着色等友好入口）。｜别名：毛玻璃参数 / 模糊参数 / frost options  
  `WinForms/KxFrost.cs:73`
- **KxFrost** `-` — WinForms 侧毛玻璃参数与底层实现。｜别名：毛玻璃参数 / 毛玻璃底层 / frost  
  `WinForms/KxFrost.cs:173`
- **KxFrostDialog** `-` — 给既有弹窗套全屏毛玻璃背景遮罩的静态助手。｜别名：弹窗毛玻璃遮罩 / 毛玻璃背景 / frost dialog  
  `WinForms/KxFrostDialog.cs:89`
- **KxFrostForm** `Form` — WinForms 全屏毛玻璃遮罩窗体（可实时刷新）。｜别名：毛玻璃窗体 / 毛玻璃弹窗 / frost form / 模糊背景窗  
  `WinForms/KxFrostForm.cs:144`
- **KxGroupCard** `Panel` — 带悬浮胶囊标题的分组卡片，替代系统 GroupBox。｜别名：分组卡片 / 组框 / 标题卡 / group box / card  
  `WinForms/KxGroupCard.cs:45`
- **KxIconButton** `Button` — 圆形图标按钮（26px），自带悬停柔光/按压回弹/点击涟漪，ClickMotion 选动效。｜别名：图标按钮 / 圆形按钮 / 小按钮 / icon button / 动效按钮 / 圆形入口  
  `WinForms/KxIconButton.cs:123`
- **KxIconPaths** `-` — WinForms 内置线性图标（24×24 网格，描边风格），避免字体缺字变豆腐块。｜别名：内置图标 / 线性图标 / 图标集 / icon paths / 24网格图标  
  `WinForms/KxIconGlyph.cs:84`
- **KxPillApplierOptions** `-` — 圆角应用参数（配合 KxPillApplier）。｜别名：圆角参数 / 批量圆角配置 / pill options  
  `WinForms/KxPillApplier.cs:37`
- **KxPillApplier** `-` — WinForms 圆角/胶囊批量应用器（静态工具类，给已有控件套圆角）。｜别名：批量圆角 / 给原生控件套圆角 / 圆角应用器 / pill applier  
  `WinForms/KxPillApplier.cs:88`
- **KxPillButton** `Button` — WinForms 自绘胶囊/圆角按钮，Variant 语义档（Ok/Danger/Warn/Ghost），抗锯齿边缘。｜别名：胶囊按钮 / 圆角按钮 / 自绘按钮 / pill button / 语义按钮  
  `WinForms/KxPillButton.cs:123`
- **KxPillComboBox** `Panel` — WinForms 自绘圆角下拉框（外壳自绘+内嵌隐藏 ComboBox 管数据与事件）。｜别名：圆角下拉 / 下拉框 / combo / 选择框 / 枚举选择  
  `WinForms/KxPillComboBox.cs:57`
- **KxPillDisplay** `Control` — WinForms 自绘圆角/胶囊只读展示框（显示文本，不可编辑）。｜别名：只读展示框 / 圆角只读框 / display box  
  `WinForms/KxPillDisplay.cs:40`
- **KxPillInput** `Panel` — WinForms 自绘圆角输入框（系统 TextBox 边框无法裁圆角）。｜别名：圆角输入框 / 自绘输入框 / pill input / 文本框  
  `WinForms/KxPillInput.cs:62`
- **KxPillInputConverter** `-` — 运行时给原生 TextBox 套自绘圆角外壳。｜别名：输入框圆角化 / 运行时套圆角 / pill converter  
  `WinForms/KxPillInputConverter.cs:62`
- **KxPillLabel** `Label` — WinForms 自绘圆角/胶囊色块标签（继承 Label，属性与原生一致）。｜别名：胶囊标签 / 色块标签 / 圆角标签 / pill label  
  `WinForms/KxPillLabel.cs:34`
- **KxPillPanel** `Control` — WinForms 自绘圆角/胶囊面板（纯色块+可选文字+可选描边）。｜别名：圆角面板 / 色块面板 / pill panel  
  `WinForms/KxPillPanel.cs:48`
- **KxRoundForm** `Form` — WinForms 圆角弹窗基类（Region 圆角 + 自绘标题栏）。｜别名：圆角窗体 / 圆角弹窗基类 / 无边框窗 / round form  
  `WinForms/KxRoundForm.cs:50`
- **KxRoundPath** `-` — WinForms 圆角/胶囊路径构建（唯一事实源）。｜别名：圆角路径 / 胶囊路径 / GraphicsPath / round path  
  `WinForms/KxRoundPath.cs:57`
- **KxSettingsButton** `KxIconButton` — 顶栏设置按钮：字体齿轮字形（MDL2 E713），点击续转+悬停预转一齿。｜别名：设置按钮 / 齿轮按钮 / 配置入口 / settings  
  `WinForms/KxSettingsButton.cs:57`
- **KxStatusPill** `Control` — WinForms 语义状态胶囊（圆点+文字，自动量宽）。｜别名：状态胶囊 / 状态标签 / status pill / 徽标 / 运行状态  
  `WinForms/KxStatusPill.cs:45`
- **KxThemeTokens** `-` — WinForms 语义色键枚举（与 WPF 键板语义一一对应）。｜别名：语义色键 / 主题色枚举 / theme tokens / 配色键  
  `WinForms/KxThemeTokens.cs:147`
- **KxTitleBar** `Control` — WinForms 通用标题栏控件：品牌渐变+图标+主副标题+可选系统钮。｜别名：标题栏 / 自绘标题条 / 标题栏控件 / title bar  
  `WinForms/KxTitleBar.cs:91`
- **KxTitleGlyph** `-` — 标题栏图标字形档位（决定标题左侧画什么）。｜别名：标题图标 / 窗口图标字形 / title glyph  
  `WinForms/KxTitleGlyph.cs:77`
- **KxTopCornerRegion** `-` — 顶部两角圆的 Region 构建器（弹窗标题栏专用）。｜别名：顶部两角圆 / Region 圆角 / top corner region  
  `WinForms/KxTopCornerRegion.cs:34`
- **ShellDialogForm** `Form` — WinForms 弹窗外壳基类（圆角+标题栏+阴影），宿主弹窗继承它。｜别名：弹窗外壳 / 对话框基类 / dialog shell / 模态窗  
  `WinForms/ShellDialogForm.cs:42`

## 样式键（可检索 56 个，用在 `Style="{StaticResource 键}"`）

- `GhostButton` → Button — 无底/描边幽灵按钮样式。｜别名：幽灵按钮 / 透明按钮 / ghost / 无底按钮
- `PrimaryGhostButton` → Button — 主色描边的幽灵按钮样式。｜别名：主色描边按钮 / 幽灵主按钮 / primary ghost
- `FreshButton` → Button — Fresh 样式族普通按钮（选族后不要与 Kx 族混用）。｜别名：Fresh 按钮 / 另一族按钮 / fresh button
- `FreshPrimaryButton` → Button — Fresh 族主按钮样式。｜别名：Fresh 主按钮 / fresh primary
- `CapsuleRadiusConverter` → conv:CapsuleRadiusConverter — 把高度换算成真半圆半径的转换器（模板内部/无法换标签时用）。｜别名：胶囊半径转换器 / 真半圆半径 / capsule radius converter
- `KxPrimaryButton` → Button — 主色实底按钮样式（WPF 样式键）。｜别名：主按钮 / 主要按钮 / 确定按钮 / primary button / 实底按钮 / 提交按钮
- `KxOkButton` → Button — 成功语义按钮样式（绿）。｜别名：成功按钮 / 确认按钮 / 绿按钮 / ok / 保存按钮
- `KxSecondaryButton` → Button — 次要/描边按钮样式。｜别名：次按钮 / 次要按钮 / 取消按钮 / secondary / 描边按钮
- `KxDangerButton` → Button — 危险语义按钮样式（红）。｜别名：危险按钮 / 删除按钮 / 红按钮 / danger
- `KxWarnButton` → Button — 警告语义按钮样式（黄）。｜别名：警告按钮 / 黄按钮 / warn
- `KxSuccessButton` → Button — 成功语义按钮样式。｜别名：成功按钮 / success
- `StatusChip` → Border — 药丸形状态胶囊样式（配 StatusChipText）。｜别名：药丸标签 / 状态药丸 / status chip / badge
- `StatusChipText` → TextBlock — 药丸胶囊内文字（配 StatusChip）。｜别名：药丸文字 / status chip text
- `KxChip` → Border — 圆角矩形状态胶囊（Tag=Ok/Warn/Ng/Err/Pri）。｜别名：状态胶囊 / 标签 / 徽标 / chip / badge / 圆角标签
- `KxChipText` → TextBlock — 状态胶囊内文字（配 KxChip）。｜别名：状态胶囊文字 / chip 文字
- `KxTitleCloseButton` → Button — 窗口关闭按钮样式（悬停红）。｜别名：关闭窗口按钮 / 标题栏关闭 / title close
- `KxTitleMinButton` → Button — 窗口最小化按钮样式。｜别名：最小化按钮 / 窗口最小化 / title min
- `KxTitleMaxButton` → Button — 窗口最大化/还原按钮样式。｜别名：最大化按钮 / 窗口最大化 / title max
- `KxTextBox` → TextBox — 圆角输入框样式（聚焦只靠模板边框，不要再挂焦点视觉）。｜别名：输入框 / 文本框 / textbox / 单行输入 / 编辑框
- `KxPasswordBox` → PasswordBox — 圆角密码框样式。｜别名：密码框 / 密码输入 / password box
- `KxDatePicker` → DatePicker — 日期选择框样式（只到日期）。｜别名：日期选择器 / 日期框 / datepicker / 选日期
- `KxComboBox` → ComboBox — 圆角下拉框样式（含下拉卡片）。｜别名：下拉框 / 下拉选择 / combo / 选择器 / 枚举选择
- `KxSwitch` → ToggleButton — 胶囊开关样式（ToggleButton 语义，IsChecked 双向绑）。｜别名：开关 / 切换开关 / toggle / switch / 启用禁用
- `BrandTabControl` → TabControl — 常规页签容器样式（配 BrandTabItem）。｜别名：页签容器 / 选项卡 / tabcontrol / tab
- `BrandTabItem` → TabItem — 常规页签项样式。｜别名：页签项 / 选项卡项 / tabitem
- `BrandGridHeader` → DataGridColumnHeader — DataGrid 列头样式（自定义模板必须补 PART_RightHeaderGripper 才能拖列宽）。｜别名：表格表头 / 列头 / datagrid 列头 / grid header
- `BrandGridCell` → DataGridCell — DataGrid 单元格样式。｜别名：表格单元格 / 单元格 / grid cell
- `BrandGridRow` → DataGridRow — DataGrid 行样式。｜别名：表格行 / 行样式 / grid row / datagrid
- `WinContextMenu` → ContextMenu — 圆角右键/上下文菜单样式。｜别名：右键菜单 / 上下文菜单 / context menu / menu
- `WinMenuItem` → MenuItem — 菜单项样式。｜别名：菜单项 / menuitem / 下拉项
- `WinMenuItemSub` → MenuItem — 二级菜单项样式。｜别名：子菜单项 / 二级菜单 / submenu
- `WinMenuSeparator` → Separator — 菜单分隔线样式。｜别名：菜单分隔线 / separator
- `KxCheckBox` → CheckBox — 圆角复选框样式。｜别名：复选框 / 勾选框 / 多选 / checkbox / 打勾
- `KxRadioButton` → RadioButton — 单选按钮样式。｜别名：单选框 / 单选 / radio / 选项
- `KxGridCheckBox` → CheckBox — 表格单元格内的复选框样式（紧凑尺寸）。｜别名：表格复选框 / 表格内勾选 / grid checkbox
- `FormLabel118` → TextBlock — 表单标签样式（118px 标签列）。｜别名：表单标签 / 标签列宽 118 / form label
- `FormLabel86` → TextBlock — 表单标签样式（86px 标签列）。｜别名：表单标签窄 / 标签列宽 86 / form label narrow
- `RequiredMark` → TextBlock — 必填星号样式。｜别名：必填标记 / 必填星号 / required
- `HintText` → TextBlock — 弱化提示文字样式。｜别名：提示文字 / 灰色小字 / 说明文字 / hint / 辅助说明
- `HintWarnText` → TextBlock — 警告色提示文字样式。｜别名：警告文字 / 红色提示 / warn text
- `SectionTitle` → TextBlock — 区块小标题样式。｜别名：小节标题 / 区块标题 / section title
- `KpiCard` → Border — KPI 数字卡样式，配 KpiLabel / KpiValue / KpiSub。｜别名：指标卡 / KPI / 数字卡 / 统计卡 / 大数字
- `KpiLabel` → TextBlock — KPI 卡上方的指标名称样式。｜别名：指标名称 / KPI 标签
- `KpiValue` → TextBlock — KPI 卡的大号数值样式。｜别名：指标数值 / KPI 数字
- `KpiSub` → TextBlock — KPI 卡的补充说明样式。｜别名：指标副标题 / KPI 补充说明
- `StatusDotPulse` → Storyboard — 状态灯呼吸动效（叠在 KxStatusDot 上）。｜别名：呼吸灯 / 脉冲灯 / 闪烁点 / pulse / 运行中动画
- `KxShiftTab` → ToggleButton — 双行页签（主标题+副标题），ToggleButton 语义。｜别名：双行页签 / 班次页签 / 带副标题的页签 / shift tab
- `KxLangButton` → RadioButton — 单选组语义的胶囊导航（RadioButton 语义）。｜别名：单选胶囊 / 分段控件 / 语言切换 / segment / 切换组
- `KxCard` → Border — 圆角+投影的内容卡片样式。｜别名：卡片 / 面板 / card / 圆角卡片 / 白底块
- `KxIconBox` → Border — 26×26 主色弱底图标方块。｜别名：图标底块 / 图标方块 / icon box
- `KxTopBar` → Border — 顶栏容器样式。｜别名：顶栏 / 顶部工具栏 / top bar
- `KxInfoBox` → Border — 语义提示条样式（Ok/Warn/Ng/Pri）。｜别名：提示条 / 信息框 / 警告条 / banner / info box
- `KxStatusDot` → Ellipse — 语义状态灯样式（Ok/Warn/Ng/Pri），套在 Ellipse/Border 上。｜别名：状态灯 / 指示灯 / 小圆点 / 在线离线 / 运行状态 / status dot / dot
- `KxRingBg` → Ellipse — 环形进度底槽（配 KxRingValue 画弧）。｜别名：环形进度底槽 / 圆环底 / 进度环背景 / ring bg
- `KxRingValue` → Ellipse — 环形进度值弧（配 KxRingBg）。｜别名：环形进度 / 圆环进度 / 进度环 / progress ring
- `KxSlimScrollBar` → ScrollBar — 细滚动条样式（替代系统滚动条）。｜别名：滚动条 / 细滚动条 / scrollbar / 滚动

## 未收录进检索的样式键 / 主题常量（116 个）

主题 Brush、圆角、投影等，见 `ui-index.json` 的 `keys`；同 key 在 DefaultDark/DefaultLight 各一份，宿主用 DynamicResource 引用。
