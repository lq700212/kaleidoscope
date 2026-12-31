# 版本改动记录

## V2.11.20（2026-12-31）新增 KxShadowPopup（自动补偿阴影留白）+ KxShadowCard 内容内缘圆角裁剪

### 改动（WPF 线 `2.11.19 → 2.11.20`）

- **新增控件 `KxShadowPopup`（继承 `Popup`，`WPF/Views/KxShadowPopup.cs`）**：
  - 背景（RFIDPostPro 登录弹窗历史账号下拉圆角被裁切）：宿主把 `KxShadowCard` 直接当 `Popup.Child` 时，
    Popup 定位原点是 Child 外框（含阴影留白 `EffectiveShadowMargin`）左上角；`Shadow` 按投影
    Blur/Depth 自动算留白（浅色 `Fx.DialogShadow` 36 / 深色 44），不补偿时可见卡片向右下各偏出一圈留白；
    留白还随主题切换变化，宿主写死常量会漂。此前 `KxSelectBox` 在控件内部手抄过同一段补偿逻辑，
    宿主自己写 Popup 只能照抄。
  - 行为：`Child` 为 `KxShadowCard` 时监听其 `EffectiveShadowMargin`（`DependencyPropertyDescriptor`）
    并在 `Opened` / `Gap` 变化时重算 `HorizontalOffset = -margin.Left`、
    `VerticalOffset = Gap - margin.Top`（默认 `Placement=Bottom` 左对齐、`Gap=4`）；
    `Child` 非 `KxShadowCard` 时不碰宿主自设偏移。
  - `KxSelectBox` 模板 `PART_Popup` 改用 `KxShadowPopup`（`Gap=4`），删除控件内重复的留白补偿字段 / 方法
    （`PopupGap`、`_popup`、`_cardMarginDescriptor`、`DetachCardListener` 等），只保留下拉最小宽同步。
- **`KxShadowCard` 模板 `PART_Card` 挂 `views:KxRoundedClip.ContentClip="True"`**：卡片内容自动获得内缘圆角裁剪
  （半径 = 圆角 − 边框 − 内边距，随主题/内边距/Child 同步），子元素的方角背景不再盖掉卡片圆角；
  有 `Padding` 的内容（如 `Padding=6` 的下拉卡片）内缘半径为 0，不会误裁内容。
- **文档/索引**：`overrides.json` 补 `KxShadowPopup` 条目并更新 `KxShadowCard` 说明；
  `WPF/AGENT_UI_GUIDE.md`、`WPF/README.md` 的 Popup 示例改用 `KxShadowPopup`。

#### 已验证

- 宿主构建 `dotnet build src\RFIDPostPro.App\RFIDPostPro.App.csproj` 0 error；
  `tools\UiShot` 浅色/深色登录弹窗历史下拉真机截图：四角圆润、阴影完整、左缘对齐账号框、顶边间距 4px；
  `KxSelectBox` 下拉真机目检偏移/宽正常（选择框最小宽同步保留）。
- `python tools\i18n\verify_packs.py` 全 PASS；`tests\RFIDPostPro.Tests` 全 PASS。

## V2.11.19（2026-12-31）KxThemeRevealTransition：旧图改 PrintWindow 捕获 + 四角 alpha 重建 + 快照像素缓冲复用，缩短换肤同步阻塞

### 改动（WPF 线 `2.11.18 → 2.11.19`）

- **背景（实机反馈）**：V2.11.18 之后仍有卡顿、不够丝滑、怀疑掉帧。临时探针（3 轮浅↔深、`CompositionTarget.Rendering`
  帧间隔统计）确认动画中段多数帧 16ms 左右但 p90 仍 21~31ms，且每次换肤同步链耗时 93~128ms
  （旧图 RTB 约 40~54ms + 换肤 + `UpdateLayout` + 新图 RTB 约 40~54ms + `StartReveal`），
  其间分配 2 张约 7.4MB 的 `byte[]` 大对象堆数组，带来额外 GC 压力。
- **新增 `KxThemeRevealTransition.Capture.cs`（快照捕获从主文件拆出）**：
  - 统一快照表示 `SnapshotData`（`Pixels` / `PixelWidth` / `PixelHeight` / `DpiX` / `DpiY`），
    字节为紧密排列的 32bpp 预乘 BGRA（stride = PixelWidth × 4），`StartReveal` / `BuildButtonStage` /
    `SampleButtonFill` 直接使用，不再从 `BitmapSource` 二次 `CopyPixels`；
  - `CaptureOldSnapshot`：**旧图优先 `PrintWindow(hwnd, hdc, PW_RENDERFULLCONTENT=2)`** 直接抓窗口合成表面
    （本机 1800×1030@125% 实测 12.9~25.0ms，比 RTB 40~54ms 省 20~30ms；窗口失焦/被遮挡/移出屏幕仍能抓到）；
    仅当 `GetWindowRect` 与 host 物理像素、屏幕坐标完全一致且能确定根圆角（`source.Clip` 的
    `RectangleGeometry` 或 `Border.CornerRadius`）时采用，否则或失败/异常一律回退 `CaptureWithRtb`；
    PrintWindow 输出 alpha 恒为 255（RGB 已预乘），仅四角按圆角椭圆几何做 4×4 超采样重建 alpha、
    alpha=0 同时清零 RGB（实测四角与 RTB 的 alpha 平均绝对差 3.63 → 0.20）；
  - `CaptureNewSnapshot`：换肤后窗口表面尚未重呈递，PrintWindow 仍返回旧图（实测强制 Render /
    `RedrawWindow` / 等一帧 Rendering 都无改善或耗时持平），新图继续走同步 RTB；
  - `TryResolveCornerRadiiDip` 支持逐角半径（Clip 按统一椭圆夹到半边长，Border 取四角 CornerRadius）。
- **快照像素缓冲池**：`s_oldSnapshotBuffer` / `s_newSnapshotBuffer` 两块静态缓冲分别容纳旧/新快照，
  尺寸不变时零分配复用（仅窗口尺寸变化时重建），消除每次换肤 2 次 LOH 大对象分配；单 UI 线程顺序调用，
  `StopReveal` 同步释放会话，复用安全。
- **清理**：删除临时计时 trace（`_RevealTrace.cs` 及所有 mark 打点），`FinishTailMs` 保持 `120.0`；
  主文件 `KxThemeRevealTransition.cs` 删除旧私有 `Capture()`/`ReadPixels()` 与 `System.Windows.Media.Imaging` 引用；
  `.Bitmap.cs` 删除 `ReadPixels`；`.Native.cs` 删除 trace 相关字段与计时残留（保留 `_clock` / `finishElapsed`）。
- **节奏与语义不变**：揭示 560ms、按钮形变 0.64s、双 stage 权重混合、收尾 120ms 驻留、原生覆盖窗降级路径均不动。

#### 已验证

- 构建：`dotnet build src\RFIDPostPro.App\RFIDPostPro.App.csproj --nologo -v q` 0 error（仅既有警告）；
  `dotnet build tools\_RevealProbe\RevealProbe.csproj` 0 error（临时探针已删除）。
- 临时探针实测（`00_ExeBuild\RFIDPostPro.exe` 同款主窗，1800×1030 @125% DPI，1920×1080@60Hz）：
  - 分步耗时（3 轮）：旧图 PrintWindow 16~25ms（原 RTB 约 40~54ms）、`applyCore` 5~7ms、
    `UpdateLayout` 16~18ms、新图 RTB 40~42ms、`StartReveal` 7~8ms（首轮 16.9ms），同步链合计 85~125ms；
  - 动画阶段（t < 780ms）帧间隔中位数 16.1~16.3ms、p90 17.6~18.5ms（V2.11.18 p90 21~31ms），
    绝大多数帧落在 15~18ms；偶发个别 27~35ms 尖刺；t≈790~830ms 的 31~46ms 尖刺为收尾恢复主窗可见后
    WPF 首次整窗呈递（此时覆盖窗已整窗新主题终态，无视觉变化），之后空闲期约 30ms 间隔为无动画时的
    呈递节拍，非揭示期掉帧；
  - 更换缓冲池后同步链期间不再产生快照数组大对象分配。
- 其他捕获方案已排除：ScreenBitBlt（受前台窗口遮挡）、VisualBrush RTB（83~88ms）、
  PrintWindow(0/1) 内容不正确（与 RTB 差异 247）、换肤后 PrintWindow 拿不到新图。
- 真机双向切换目检（浅→深、深→浅）通过：四角圆角正确、按钮太阳/月亮态与收尾无旧浅色圆盘/残影。

## V2.11.18（2026-12-31）KxThemeRevealTransition：双按钮 stage 按揭示权重混合 + 收尾改新主题终态，修浅→深收尾浅色圆盘/衔接生硬与卡顿

### 改动（WPF 线 `2.11.17 → 2.11.18`）

- **背景（实机反馈）**：
  - 浅→深（收缩）收尾到太阳按钮时，按钮区出现一整块旧浅色圆盘（21×21px，约等于顶栏旧底色 `#F3EFFE`），
    与收缩回深色的揭示圆不连贯，驻留 300ms 后才突然跳成深色真实按钮；
  - 整体动画不如上一版丝滑：点击后有长同步阻塞（旧图/新图两次整窗捕获 + `UpdateLayout`），
    开头约 176ms 帧间隔抖动并出现 40ms 级尖刺，收尾驻留期（300ms）与主窗恢复呈递争抢也出现尖刺。
- **根因**：
  1. 揭示期间按钮叠层始终是同一个「旧快照采样底色 + 旧前景色」的不透明 22 DIP 圆盘 stage，
     不随揭示半径收缩/裁切；收缩末段半径（收到 `ConvergeEndRadius=0.5`）已小于按钮圆盘时，
     圆盘仍整块盖在新主题之上，形成浅色圆盘；
  2. `BeginFinish`/收尾驻留每帧用收缩终态半径 `EvaluateRadius(1.0)` 对按钮区 `RecomputeRect`
     后再叠同一个旧 stage，底色被重新算回旧图并持续重涂，直到覆盖窗销毁才跳变；
  3. 收尾无条件驻留 300ms 且每帧无条件重渲按钮 + `UpdateLayeredWindowIndirect` 局部提交，
     此时按钮 0.64s 形变早已走完，纯属与主窗恢复呈递争抢 UI 线程；
  4. 收缩前段外圆半径大于窗口最远角时，环带完全在窗口外，仍每帧整窗重写 + 整窗提交；扩散末段同理。
- **改动文件**：
  - `Kaleidoscope.UI/WPF/Views/KxThemeRevealTransition.cs`：按钮 stage 不再按方向只建一套，
    `StartReveal` 同时构建「旧主题 stage（旧快照采底色 + 旧前景色）」与「新主题 stage
    （新快照采底色 + 换肤后新前景色）」；`ButtonStageInfo` 结构不变；文档注释同步双 stage 口径；
    换肤后拍新快照前保留 `source.UpdateLayout()`；`SampleButtonFill` 由 8 次单像素
    `CopyPixels` 改为一次按钮外接方框 `CopyPixels` 再取样。
  - `Kaleidoscope.UI/WPF/Views/KxThemeRevealTransition.Bitmap.cs`：
    - `RevealSynthesis` 新增 `OverlayButtonStages`：按当前揭示遮罩静态 LUT 的旧图权重（`_maskLut`）
      逐像素混合旧/新按钮 stage 再 source-over 叠到按钮矩形——揭示半径大于按钮时整块显示旧按钮，
      半径收进按钮区时圆内保留旧按钮、圆外已是新按钮，随揭示圆一起收束到新按钮；扩散方向按钮区
      权重全在新图侧，与旧行为一致；
    - 新增 `CopyNewRect`（收尾按钮区底色直接恢复为新图）；
    - `UpdateRingCore` 增加环带完全在窗口外时早退（仍刷新帧权重 LUT，返回空脏区），
      去掉收缩前段/扩散末段的整窗无效重写；
    - 降级 `WpfRevealSession` 改为挂新旧两层 stage（新在下、旧在上），收缩方向按半径线性淡出旧 stage，
      扩散方向隐藏旧 stage，与原生路径同口径（降级路径用整层淡出近似逐像素混合）。
  - `Kaleidoscope.UI/WPF/Views/KxThemeRevealTransition.Native.cs`：
    - 持有新旧两套 stage 与各自离屏 RTB/像素缓冲，`RenderButtonOverlay` 双 stage 渲染 + 权重混合；
    - 新增 `RenderButtonNewOnly`：`BeginFinish` 与收尾驻留强制新主题 stage（新图底色 + 新前景色），
      彻底消除收尾旧浅色圆盘；
    - 收尾驻留 `FinishTailMs` 300ms → 120ms，且仅在真实按钮形变 DP 真的变化时才重渲按钮并局部提交，
      形变已结束时驻留期零工作；
    - `Dispose` 清理双 stage 缓冲。

#### 已验证

- 构建：`dotnet build src\RFIDPostPro.App\RFIDPostPro.App.csproj --nologo -v q` 0 error（仅既有 nullable 警告）；
  `kx_ui_index.py --check` 类 67｜样式键 172｜别名覆盖 67/67 PASS；`kx_ui_audit.py src --strict` PASS（0 命中）。
- 实机耗时（`00_ExeBuild\RFIDPostPro.exe`，1800×1030 物理快照 @125% DPI，临时打点测量后已删除）：
  - 浅→深 SYNC 总阻塞约 `136ms`（old≈44.6 / apply≈7.0 / UpdateLayout≈23 / new≈39.3 / start≈26.8）；
    深→浅 `97ms`（old≈38.2 / apply≈8.8 / UpdateLayout 内含 / new≈37.9 / start≈12.6）。
    `UpdateLayout()` 的 18~44ms 是必要代价：曾试删掉它，结果 `DynamicResource` 延迟求值导致
    换肤后新快照仍拍到旧主题（实测 old/new 中心像素同为旧主题 `#12203A`），整段揭示播放旧图、
    结束时才瞬间变色，用户观感就是“深色和浅色页面切换的颜色刷新动效没有了”；恢复后新快照为
    新主题像素，真机抓帧可见完整过渡（过渡帧在点击后约 0.25s 出现、约 0.45s 完成）。
  - 动画期每帧合成 work：环带中位 0.8ms / p90 2.0ms、按钮 stage 中位 0.4ms / p90 0.5ms、`Present` 中位 0.8ms / p90 1.2ms；
    帧间隔中位 16.0ms（两轮合并；第二段切换首帧 60.8ms 为覆盖窗创建冷启动）。
  - 收尾驻留 `FinishTailMs=120ms` 实测约 126~133ms；按钮形变走完后驻留期 work 恒 0.0（中位 0.0ms），
    不再无意义重渲/局部提交（旧版 300ms 驻留每帧 work 0.3~0.5ms）。
- 实机逐帧抓帧（浅→深，32×32 按钮区 16ms 间隔抓 60 帧）：`b000~b044` 浅色阶段按钮底色正常，
  `b045` 起按钮区统一变为新深色 `(10,10,19)` 并随后渐变至悬停深色 `(32,28,51)`，收尾无旧浅色圆盘残留。
- `tools\UiShot` 全页离屏渲染正常（`Docs/images/desktop/*.png` 已重生成）。

## V2.11.17（2026-12-30）KxThemeSwitchButton：图标位默认恢复 14px，宿主按需设 IconSize（司南显式 20px）

### 改动（WPF 线 `2.11.16 → 2.11.17`）

- **纠正 V2.11.15 的默认值方向**：V2.11.15 把库默认图标位从 14 调到 20，是司南单个项目的
  顶栏等大诉求，不应成为所有宿主的默认。库默认恢复 14px；司南改由宿主实例显式设
  `IconSize="20"` 保持与同组手机 / 刷新图标视觉等大（宿主侧改动在 Sinan 仓）。
- **`Kaleidoscope.UI/WPF/Views/KxThemeSwitchButton.cs`**：静态构造对继承来的 `IconSizeProperty`
  覆盖默认值 20 → 14（`KxIconButton` 其它按钮仍默认 20）；`SunMoonGlyph` 的 Width/Height 由
  写死常量改为绑定本按钮 `IconSize`，模板 `PART_Glyph` 仍随 `TemplateBinding IconSize`，宿主在
  实例上设 `IconSize="20"` 即整体放大（形变动画 / 悬停 / 揭示镜像自动跟随）。
- **`Kaleidoscope.UI/WPF/Views/KxThemeRevealTransition.cs`**：按钮镜像尺寸兜底不再写死 20，
  改为读 `button.IconSize`（无效时回落 14）；正常路径仍读真实图标 `ActualWidth/Height`，
  默认 14px 与宿主显式 20px 都能自适应。
- **注释同步**：`SunMoonGlyph.cs` 换算示例恢复按 14px 默认（并注明 20px 对应数值）；
  `WPF/README.md`、`WPF/AGENT_UI_GUIDE.md` §4.4、`agent-index/overrides.json` 与重建卡片同步，
  库版本 2.11.17。

#### 已验证

- `dotnet build Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj -f net472` 0 error（仅既有 nullable 警告）；
- `python Kaleidoscope.UI/WPF/tools/kx_ui_index.py --build` / `--check`：类 67｜样式键 172｜别名覆盖 67/67 PASS。

## V2.11.16（2026-12-30）KxThemeRevealTransition：原生分层覆盖窗 + 双快照位图合成重写，消除软件渲染换肤卡顿

### 改动（WPF 线 `2.11.15 → 2.11.16`）

- **背景**：实机反馈主题切换揭示过渡卡顿。逐段定位（物理点击 + 分层窗 2560×1400 软件渲染）：
  - 旧实现（V2.11.9~V2.11.14，整窗 Image 盖顶 + `RadialGradientBrush` 遮罩/柔光动画）**175~220ms/帧（约 5fps）**；
  - 仅去掉渐变、让整窗覆盖层做 Opacity 动画仍需 130~170ms/帧——根因不是渐变计算，而是 WPF 在
    软件渲染 / 分层透明窗下每帧重栅格化整棵视觉树并整窗呈递；
  - 中间版 WPF 位图覆盖层（`WriteableBitmap` 局部脏区）每次整窗呈递仍约 27~29ms/帧（约 35fps）；
    仅剩 `CompositionTarget.Rendering` 节拍时回调间隔 7.5~8ms。
  结论：画面只要走 WPF 呈递管线就撞 28ms/帧地板，必须绕开 WPF 呈递。本轮彻底重写
  （删除旧径向渐变路径，不保留新旧兼容分支/开关）。
- **文件拆分（`Kaleidoscope.UI/WPF/Views/`）**：
  - `KxThemeRevealTransition.cs`：公开 API（`TryPlayForApplication`/`TryPlay`/`CancelCurrent`）、
    新旧快照捕获、`BuildButtonStage`/`ButtonStageInfo`、几何与配色解析（节奏曲线与参数不变，仍 560ms 双向揭示）；
  - `KxThemeRevealTransition.Bitmap.cs`：`IRevealSession`、`StartReveal`/`StopReveal`/`CompleteSession`、
    `RevealSynthesis`（与渲染介质无关的像素合成核心：1024 档 LUT、半径/柔光轨道、环带重写、矩形重算）
    与 `WpfRevealSession`（WPF 位图覆盖层降级路径）；
  - `KxThemeRevealTransition.Native.cs`：`NativeRevealSession`（主路径：原生分层覆盖窗）。
- **双快照 + 位图合成（`RevealSynthesis`）**：
  - 换肤前拍旧图、`applyTheme` 后拍新图，两张冻结快照转 32bpp 预乘 BGRA 字节；每帧按时间轴
    查 LUT 只重写「上一帧边界 → 本帧边界」环带像素，`ParallelRowThreshold = 96` 时按行
    `Parallel.For` + `ProcessRingRow` + `DrawSpan` 一阶差分递推 `dx²`，每帧合成成本从
    175~220ms 降到 1.4~1.7ms；
  - `BlendPixel` 保留圆角 shape alpha 修正（`shape = max(po[3], pn[3])`，圆角外沿避免透明边溢出）；
  - `CopyOldTo`/`CopyNewTo`/`RecomputeRect` 供首帧、终态与按钮区域底色重算复用。
- **原生分层覆盖窗主路径（`NativeRevealSession`）**：
  - 独立 owned 顶层窗口（`WS_POPUP` + `WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW |
    WS_EX_NOACTIVATE`，点击穿透不抢焦点、不进任务栏/Alt-Tab），与主窗口内容根屏幕像素矩形 1:1 对齐；
  - `CreateDIBSection` 32bpp top-down 预乘 BGRA 内存 + 兼容 DC；首帧整窗
    `UpdateLayeredWindowIndirect`（`ULW_ALPHA`），之后每帧只提交「环带脏区 ∪ 按钮矩形」局部脏区；
  - 动画期间将主窗口内容根 `_host` 设为 `Visibility.Hidden`，停掉主窗背后 WPF 软件呈递；
    真实按钮太阳/月亮形变仍由 WPF 动画时钟正常推进 DP（不冻结按钮控件），覆盖窗每帧把
    26×26 DIP 局部 stage（底板 + 独立 `SunMoonGlyph` 镜像，同步 `Phase`/`Radius`/`RayProgress`）
    用 `RenderTargetBitmap` 离屏渲染后按预乘 alpha `OverlayBlend` 叠进 DIB，原位底色先用当前帧
    LUT 重算（`RecomputeRect`），按钮形变与真实控件同源逐帧可见；
  - **收尾防空白帧**：`t ≥ 1` 时 `BeginFinish` 先把覆盖窗整窗替换为新主题终态（`CopyNewTo` +
    `PrepareFrameLuts(0)` + 终态按钮镜像 + 整窗提交），再恢复 `_host` 可见并进入 `_finishing`
    驻留（`FinishTailMs = 300ms` 且至少再等 2 帧 `Rendering`），期间继续刷新按钮镜像同步
    0.64s 形变的最后 80ms，之后 `CompleteSession` 销毁覆盖窗——修复主窗口尚未呈递时提前关
    覆盖窗露出的整窗空白帧（抓帧末尾帧 ~20KB 空白底色 → ~47KB 正常新主题界面）；
  - 任何 Win32/渲染异常按立即结束处理（`CompleteSession`），`Dispose` 幂等恢复宿主可见性并
    释放 HWND/DIB/DC/RTB；窗口类进程内只注册一次，窗口过程鼠标穿透、不激活、不擦背景
    （不发 `PostQuitMessage`）。
- **降级路径（`WpfRevealSession`）**：仅当原生覆盖窗创建/提交失败时使用——隐藏宿主子元素 +
  `WriteableBitmap` 整窗覆盖层，仍是位图合成（比旧径向渐变实现快约 6 倍），但受 WPF 呈递
  地板限制约 27~29ms/帧（约 35fps）。
- **实测（2560×1400 分层透明主窗，软件渲染，物理点击顶栏主题按钮双向 2 轮）**：
  - 每场总耗时（含 300ms 收尾驻留）870~911ms、帧数 57~73；
  - 动画阶段（t ≤ 570ms）帧间隔中位数 6.9~8.5ms、平均 7.7~9.5ms、p90 13.2~17.2ms、
    >16ms 帧 3~7 个/场（偶发长尾在换肤初始呈递 0~200ms）；每帧合成 + 提交
    avgWork 1.4~1.7ms、avgPres 0.9~1.2ms；
  - 抓帧目检：深浅双向揭示圆边/柔光正常，过程帧与收尾帧均为正常新主题画面（无空白闪屏），
    按钮太阳/月亮镜像形变连续；
  - 与旧实现对比：单帧 175~220ms → 平均 <10ms 帧间隔，动画流畅无卡顿。
- **与 V2.11.15 合线**：图标镜像尺寸兜底同步为 20px（与 `KxThemeSwitchButton.GlyphSize = 20` 一致）；
  V2.11.15 已用于图标位 20px 改动，故本重写条目顺延为 V2.11.16。
- **文档同步**：`WPF/README.md`、`WPF/AGENT_UI_GUIDE.md` §4.4、`agent-index/overrides.json`
  与重建卡片，库版本 2.11.16。
- **索引工具修复（`WPF/tools/kx_ui_audit.py` / `kx_ui_index.py`）**：`collect_library_classes`
  对 partial 类去重（同名只保留一条，优先主文件 `Name.cs`，否则拆分后的三个 partial 文件会各出
  一条重复类记录且索引指向错误文件），基类只在类声明头（到 `{` 之前）解析避免误抓嵌套类；
  写生成物（UI_INDEX.md / ui-index.json / 卡片）固定 `newline="\n"`，不再在 Windows 下把全部
  卡片行尾刷成 CRLF（否则每次重建都污染整库 120+ 卡片 diff）。

#### 已验证

- `Kaleidoscope.UI.csproj`（net472）与宿主 `AIris.WPF`（net472）MSBuild 0 error；
- 索引 `kx_ui_index.py --build` / `--check`：类 67｜样式键 172｜别名覆盖 67/67 PASS；
  `kx_ui_audit.py --strict` 0 命中 PASS；重建后仅 `KxThemeRevealTransition`/`KxThemeSwitchButton`
  两张卡片有实际内容变更（无全库行尾污染）；
- 物理点击顶栏主题按钮抓帧目检：浅↔深双向揭示、按钮镜像形变、收尾衔接正常；
  `MainSetting.ini [Theme] IsDark` 往返落盘一致。

## V2.11.15（2026-12-30）KxThemeSwitchButton：图标位 14px → 20px，与同组 KxRefreshButton / KxPairPhoneButton 等大

### 改动（WPF 线 `2.11.14 → 2.11.15`）

- **背景**：司南顶栏实机反馈主题切换按钮"比左边两个明显小一圈"。根因：`KxIconButton.IconSize`
  默认值早在 V1.11.2 已从 14 调大到 20（26px 圆钮里 14px 图标实际内容只有 ~10px），
  但 V2.6.1 新增的 `KxThemeSwitchButton` 里 `GlyphSize` 仍写死 14；`SunMoonGlyph` 在 24 单位
  坐标系里月亮外圆 R9（含描边约 20.2 单位），缩到 14px 框后实际只有 ~12px，而手机 / 刷新图标
  走 `PART_Glyph`（IconSize=20）在 24 网格里画满（视觉约 16~18px），三个按钮并排明显不等大。
- **`Kaleidoscope.UI/WPF/Views/KxThemeSwitchButton.cs`**：`GlyphSize` 14 → 20（与
  `KxIconButton.IconSize` 默认值 20 一致）；月亮外径约 17px、太阳光芒外径约 20px，
  与同组图标按钮视觉等大；模板 `PART_Glyph`（20×20）正好容纳，悬停 1.1 放大 / 按压 0.86 /
  揭示镜像层（读取真实图标 `ActualWidth/Height`）自动跟随。
- **`Kaleidoscope.UI/WPF/Views/KxThemeRevealTransition.cs`**：镜像层尺寸兜底 14 → 20
  （正常路径仍读真实图标 ActualWidth/Height）。
- **注释同步**：`SunMoonGlyph.cs` 中 14px 换算示例改按 20px 计（描边 2.2 单位 ≈ 1.83px、
  光芒行程 4 单位 ≈ 3.3px、r13 ≈ 10.8px 仍 < 按钮半径 13px）。
- **文档同步**：`WPF/README.md`、`WPF/AGENT_UI_GUIDE.md` §4.4 补图标位 20px 口径，重建 `agent-index`，库版本 2.11.15。

#### 已验证

- `dotnet build Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj -f net472` 0 error（仅既有 nullable 警告）。
- 司南桌面端 `dotnet build` 0 错 0 警；实机顶栏截图放大目检：月牙与左侧手机 / 刷新图标视觉等大，
  悬停放大与揭示镜像层无裁剪、无错位。
- `python Kaleidoscope.UI/WPF/tools/kx_ui_index.py --check` PASS。

## V2.11.14（2026-12-30）KxThemeSwitchButton：深→浅改光芒向外扩散缩短 + 太阳圆同步放大成满月

### 改动（WPF 线 `2.11.13 → 2.11.14`）

- **背景**：用户明确深→浅（太阳→月亮）的动效口径——光芒不要往回收，改为向外发射；太阳圆
  同时放大，光芒外扩时越来越短、圆越来越大，圆达到满月大小时光芒刚好短到消失，随后圆再变为月牙。
- **`Kaleidoscope.UI/WPF/Views/SunMoonGlyph.cs`**：
  - **删除 `RaySwell` 中段外冲包络**，`RayProgress` 语义改为"光芒外扩进度"：`progress=1` 严格为
    静态太阳光芒 r9~r11；`progress→0` 时内端 r9→r13（走 4 单位）、外端 r11→r13（走 2 单位），
    长度 2→0 线性缩短，在 `RayFadeRadius = 13` 归零不画（静态太阳 r9~r11 与静态月亮外观完全不变）。
    `spread = 1 - rays`，`inner = (9 + 4*spread) * scale`，`outer = (11 + 2*spread) * scale`。
  - **`PlayToMoonAsync`（深→浅）改两段**：
    ① `RayProgress 1→0` 与 `Radius 4→9` 同段并行（0.00~0.46s，同用 `SineEase InOut` 同步推进，
    圆到满月 R9 时光芒刚好在 r13 消失）→ ② `Phase 0→1`（0.46~0.64s，`SineEase InOut`）。
  - **`PlayToSunAsync`（浅→深）为严格时间倒放**：① `Phase 1→0`（0.00~0.18s）→
    ② `Radius 9→4` 与 `RayProgress 0→1` 同段并行（0.18~0.64s，光芒从 r13 由零长出向内聚拢恢复 r9~r11）。
  - `SwitchDurationSeconds = RaySegmentSeconds(0.46) + ShapeSegmentSeconds(0.18) = 0.64`。
- **注释同步**：`SunMoonGlyph.cs`、`KxThemeSwitchButton.cs`、`KxThemeRevealTransition.cs`
  （按钮总形变 0.64s、光芒外扩缩短、连续形变，揭示过渡仍 560ms / 140ms 未动）、
  `Themes/Generic.xaml` 语义按钮注释。
- **文档同步**：`WPF/README.md`、`WPF/AGENT_UI_GUIDE.md` §4.4、`agent-index/overrides.json`
  （`SunMoonGlyph` / `KxThemeSwitchButton` / `KxThemeRevealTransition` 意图）、重建 `agent-index`，库版本 2.11.14。

#### 已验证

- 构建：`Kaleidoscope.UI.csproj -f net472` 0 error（仅既有 nullable 警告）。
- 索引：`kx_ui_index.py --build` / `--check` 退出码 0（类 67｜样式键 172｜别名覆盖 67/67）。
- 真机逐帧目检（`00_ExeBuild\RFIDPostPro.exe`，BitBlt 92×66 小区域约 7ms/帧连续抓帧、放大 4× 抽查）：
  - 深→浅：太阳 R4 + 8 条光芒（r9~r11）→ 光芒向外扩散并越来越短、太阳圆同步放大 →
    约 0.46s 处圆到满月 R9、光芒在 r13 缩尽消失（不提前消失、无外冲包络）→
    0.46~0.64s 满月切出缺口变月牙，之后稳定静态月牙；全程线描无填充。
  - 浅→深：0~0.18s 月牙→满月 → 0.18~0.64s 圆从 R9 缩回 R4 + 光芒从 r13 由零长出
    并向内聚拢恢复 r9~r11（严格时间倒放）；`KxThemeRevealTransition` 揭示结束后按钮
    继续完成剩余形变，与真实图标衔接一致。

## V2.11.13（2026-12-30）KxThemeSwitchButton：太阳光芒段加长到 0.46s + 中段外冲包络，收起/发散肉眼清晰可见

### 改动（WPF 线 `2.11.12 → 2.11.13`）

- **背景**：实机反馈太阳光芒的收起（深→浅）和发散（浅→深）太快，基本看不到动画。
  根因：此前三段各 0.18s（总 0.54s），光芒段与圆/月相段同长，而光芒绘制从 0↔r11
  且没有幅度变化，14px 图标上 0.18s 的细线短行程几乎一闪而过。
- **`Kaleidoscope.UI/WPF/Views/SunMoonGlyph.cs`**：
  - **时长拆开**：`ShapeSegmentSeconds = 0.18`（圆放大/缩小、月相）、
    `RaySegmentSeconds = 0.46`（光芒收起/发散单独加长）、
    `SwitchDurationSeconds = 0.18 + 0.18 + 0.46 = 0.82`。
  - **`BeginSegment(property, from, to, beginSeconds, durationSeconds, IEasingFunction)`**：
    显式传起止时间与缓动（原只有 beginSeconds，段长取统一常量）。
  - **`PlayToSunAsync`**（浅→深，月亮→太阳）：
    `Phase 1→0` @0s 0.18s `SineEase EaseInOut` → `Radius 9→4` @0.18s 0.18s `SineEase EaseInOut`
    → `RayProgress 0→1` @0.36s **0.46s `QuadraticEase EaseOut`**（先快速甩出再缓缓落位）。
  - **`PlayToMoonAsync`**（深→浅，太阳→月亮）：
    `RayProgress 1→0` @0s **0.46s `QuadraticEase EaseIn`**（发散的时间倒放，先蓄势后加速收拢）
    → `Radius 4→9` @0.46s 0.18s `SineEase EaseInOut` → `Phase 0→1` @0.64s 0.18s `SineEase EaseInOut`。
  - **`OnRender` 光芒中段外冲包络**：`RaySwell = 4.4`（设计单位）；
    `inner = (4 + 5 * rays) * scale`，`outer = (4 + 7 * rays + RaySwell * Math.Sin(Math.PI * rays)) * scale`。
    `rays = 0` 不画、`rays = 1` 严格 r9~r11（**静态太阳/月亮外观完全不变**）；中段外端冲到约 r12.5、
    线长拉长约 1 倍，先外冲再回落，动势明显。绘制允许中段超出 14×14 图标框（`KxIconButton` 模板与控件
    全链路无 `ClipToBounds`/Clip，26px 按钮内峰值半径约 7.9px < 按钮半径 13px，不会被裁）。
- **`KxThemeSwitchButton.cs` / `KxThemeRevealTransition.cs` 注释同步**：按钮总形变 0.82s；
  揭示过渡仍 560ms（`DurationMs=560`、`LeadInMs=140` 未动），只负责整窗换色——深→浅在 560ms 时处于
  光芒收起段中段、浅→深处于收缩揭示末尾，揭示结束后按钮继续完成剩余光芒/月相形变；
  浅→深收缩方向旧图上方镜像层（V2.11.12）与真实图标绑定同一组 DP，移除覆盖层后无缝衔接。
- **文档同步**：`WPF/README.md`、`WPF/AGENT_UI_GUIDE.md` §4.4、`agent-index/overrides.json`
  （`SunMoonGlyph` / `KxThemeSwitchButton` / `KxThemeRevealTransition` 意图）、重建 `agent-index` 卡片，库版本 2.11.13。

#### 已验证

- `dotnet build Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj -f net472`、宿主 App / UiShot 0 error。
- 真机 `00_ExeBuild\RFIDPostPro.exe` 鼠标点击顶栏主题按钮抓帧（10~15ms 间隔，裁按钮区 92×66，8× 放大逐帧比对）：
  - 浅→深（收缩）：月牙→满月→太阳圆缩小→光芒 0.46s 内从圆壳逐条甩出、中段外冲伸展更长、
    再回落成静态太阳（r9~r11），揭示扩散结束后按钮继续完成光芒落位；
  - 深→浅（扩散）：静态太阳 8 条光芒先外冲再逐条收回圆壳→圆放大成满月→切出月牙，三段衔接连续无跳变；
  - 两方向结束后 `00_ExeBuild\appsettings.json` 的 `Ui.Theme` 回写 `light`。
- `python Kaleidoscope.UI/WPF/tools/kx_ui_index.py --check` PASS；宿主 `kx_ui_audit.py src --strict` 0 命中 PASS。

## V2.11.12（2026-12-30）KxThemeRevealTransition：收缩方向旧图上方叠「旧按钮区底色 + 独立 SunMoonGlyph 图标镜像」，按钮形变全程可见

### 改动（WPF 线 `2.11.11 → 2.11.12`）

- **`Kaleidoscope.UI/WPF/Views/KxThemeRevealTransition.cs`**：
  - **背景（V2.11.9 遗留）**：收缩方向（浅→深）旧图完整覆盖整窗（不挖按钮透明孔，避免 V2.11.8 按钮中心提前
    露出深色突兀），但按钮自己的月亮→太阳三段形变被旧图整块遮住，实机反馈“改了动画没生效”。
  - **V2.11.12 修复**：换肤成功后、旧图与柔光之间叠一层 `Canvas _buttonStage`（`SpanAcross(host, stage, OverlayZIndex + 2)`，
    高于旧图 `OverlayZIndex` 与柔光 `+1`），含两件：
    - **底板**：只盖 22px 图标区圆片（`min(w,h) - 4`，即 `KxIconButton` 模板悬停柔光 `Glow` 的 22px 尺寸），
      保留外侧 26px 按钮描边环不被盖掉、点击瞬间按钮外壳不闪；底色 `SampleButtonFill` 从旧快照按钮内环
      （半径 `按钮半径 × 0.76`，图标外沿与圆壳描边之间）8 方向采样平均（只取 alpha=255 像素）——
      悬停态采到旧浅紫柔光底、非悬停态采到旧顶栏底色，纯色顶栏零误差、渐变顶栏接近周边。
    - **图标镜像**：独立 `SunMoonGlyph`（尺寸/描边沿用真实图标，`Stroke` 用 `applyTheme` 之前抓到的旧
      `button.Foreground`），`Phase` / `Radius` / `RayProgress` 三个 DP 单向绑定真实图标（`button.Content as SunMoonGlyph`），
      按钮三段形变逐帧同步到镜像；不镜像按钮外壳。
  - **踩坑记录（V2.11.12 首版 `VisualBrush` 镜像，已删）**：
    ① `VisualBrush(button)` 换肤后立刻画出新主题 chrome（深色 `RingBrush` 粗边 + 新悬停底/前景），
       在旧浅色背景上出现“白底灰框”圆钮，像按钮提前变深色；改为独立 glyph 保留旧前景色；
    ② `VisualBrush` 用 `ViewboxUnits=Absolute + (0,0,w,h)` 时坐标系相对 `Visual` 根而不是按钮局部，
       按钮在窗口右上角会取到窗口左上空白块（镜像全空白）；必须用 `RelativeToBoundingBox`——最终方案不再用 VisualBrush。
  - `TryPlayCore` 增 `KxThemeSwitchButton? button` 与 `Brush? oldForeground` 两参：
    `TryPlayForApplication` 传入 `FindThemeSwitchButton(target)` 与 `button?.Foreground`（换肤前抓取）；
    公开 `TryPlay` 两参传 `null`；`CleanupCurrent` 移除 `_buttonStage` 并清空引用；
    采样不到完全不透明像素 / 找不到 `SunMoonGlyph` / 旧前景色为空时返回 `null`，退回仅旧图覆盖的原行为。
  - 旧图遮罩、柔光带、半径轨道与节奏均不变（与按钮 0.54s 三段形变同拍）。
- 文档同步：`WPF/README.md`（`KxThemeRevealTransition` 段收缩口径）、`WPF/AGENT_UI_GUIDE.md` §4.4、
  `KxThemeSwitchButton.cs` / `KxThemeRevealTransition.cs` 注释、`agent-index/overrides.json` 与重建卡片。

#### 已验证

- `dotnet build Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj -f net472`、宿主 App / UiShot 0 error。
- 真机 `00_ExeBuild\RFIDPostPro.exe` 鼠标点击顶栏主题按钮抓帧（10~15ms 间隔，裁按钮区 92×66）：
  - 浅→深（收缩）：全程旧浅色顶栏背景不变，按钮在旧背景上完成月牙→满月（R9）→太阳圆（R4）→光芒发散→太阳，
    光晕收束结束后移除覆盖层露出深色新主题按钮；无白底灰框、无提前变深；
  - 深→浅（扩散）：透明孔从按钮轮廓向外涨开，中心露出浅色悬停底 + 月牙，与静态终态一致；
  - 两方向结束后 `00_ExeBuild\appsettings.json` 的 `Ui.Theme` 回写 `light`（验证前先回 light）。
- `python Kaleidoscope.UI/WPF/tools/kx_ui_index.py --check` PASS；宿主 `kx_ui_audit.py src --strict` 0 命中 PASS。

## V2.11.11（2026-12-30）KxThemeSwitchButton：太阳/月亮统一为 SunMoonGlyph，双向三段连续形变（全程线描无填充）

### 改动（WPF 线 `2.11.9 → 2.11.11`）

- **新增 `Kaleidoscope.UI/WPF/Views/SunMoonGlyph.cs`（替换已删除的 `MoonPhaseGlyph.cs`）**：
  - 主题按钮的太阳/月亮合一图形，24 单位设计坐标系里只画描边（无填充）：
    `Radius`（太阳圆 R4 ↔ 满月圆 R9）、`Phase`（满月 0 ↔ 月牙 1：外圆 R9 − 右上 45° 咬洞圆 R7，距 4.77）、
    `RayProgress`（8 条放射光芒 r9~r11 收起/展开）三个 `AffectsRender` 依赖属性；
    描边 `Stroke` / `StrokeThickness`（默认 2.2 设计单位，圆帽）。
  - **三段同一条时间线**：`PlayToSunAsync()`（月牙→满月→太阳圆→光芒）与 `PlayToMoonAsync()`
    （光芒→太阳圆→满月→月牙）一次挂上三段 `DoubleAnimation`（`BeginTime` 0 / 0.18 / 0.36s，
    每段 0.18s、`SineEase EaseInOut`、`FillBehavior.HoldEnd`），三段用同一时钟起点、段间没有线程等待空档；
    每段终点 = 下一段起点，总时长 0.54s（`SwitchDurationSeconds`）。
    旧 `PlayPhaseAsync` / `PlayRadiusAsync` / `PlayRaysAsync` 分步驱动与 `AnimateAsync` 已删除。
  - **整圆改 4 段三次贝塞尔 `CreateCircle`（kappa≈0.5523）**：`EllipseGeometry` 在 R4 小半径下被渲染器粗分
    （14px 图标上略呈八边形），贝塞尔按像素自适应细分，`Radius` 4→9 缩放全程圆滑
    （`Phase>0` 的月牙分支仍用 `CombinedGeometry(Exclude)` + `EllipseGeometry`，外圆 R9 不受影响）。
  - `ShowStaticSun()`（R4 + 8 光芒 + Phase 0）/ `ShowStaticMoon()`（R9 + Phase 1 + 无光芒）。
  - 删除上一版的 `MoonPhaseGlyph`（已无填充层，`Fill` / `FillOpacity` / `StrokeOpacity` / `PlayInkAsync` 在上一版即移除）。
- **重写 `Kaleidoscope.UI/WPF/Views/KxThemeSwitchButton.cs`**：
  - 视觉树由「太阳层 + 月亮层 + Viewbox 缩放 + 交叉淡入淡出」改为单个 `SunMoonGlyph`（14px、描边 2.2、
    `Stroke` 绑 `Foreground`，点击涟漪与悬停配色仍继承 `KxIconButton`）；删除 `_sunGlyph` / `_moonGlyph` /
    `_sunScale` / `_moonScale` / `FadeTo` / `ScaleTo` / `SegmentSeconds` 等旧图层与缩放实现。
  - 双向三段链式形变（每段 0.18s 共 0.54s，与 560ms 揭示过渡同拍；每段终点 = 下一段起点，无交叉淡入淡出）：
    - 深 → 浅（太阳 → 月亮）：收起光芒 `RayProgress 1→0` → 太阳圆放大成满月 `Radius 4→9` → 满月切开缺口 `Phase 0→1` 成月牙；
    - 浅 → 深（月亮 → 太阳）：月牙铺平 `Phase 1→0` 成满月 → 满月缩小成太阳圆 `Radius 9→4` → 发散光芒 `RayProgress 0→1`。
  - 月亮全程只描边、无任何填充；两方向都在点击瞬间换肤（播放第一段前 `SetCurrentValue(IsDarkThemeProperty, …)`）；
    `_switching` 防连点重入，`finally` 收敛到 `ShowStaticSun` / `ShowStaticMoon`；外部改 `IsDarkTheme` 只在非动画中直接切静态图标；
    静态外观不变（深色 = 太阳 R4 + 8 光芒，浅色 = 线描月牙，画廊截图无需重跑）。
- 文档同步：`WPF/README.md`、`WPF/AGENT_UI_GUIDE.md` §4.4（三段时序 / 0.54s 同一时间线）、
  `KxThemeRevealTransition.cs` 注释（按钮形变 0.54s 同拍，去掉月相旧措辞）、`agent-index/overrides.json`
  （`MoonPhaseGlyph` → `SunMoonGlyph`、`KxThemeSwitchButton` 意图更新）、`Themes/Generic.xaml` 注释，重建 `agent-index`
  （删除 `MoonPhaseGlyph` 旧卡片、生成 `SunMoonGlyph` 卡片，库版本 2.11.11）。

#### 已验证

- `dotnet build Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj -f net472` 0 error；宿主 App / UiShot 构建 0 error。
- 4× 放大逐帧抓图（127 帧、约 15ms 间隔、`RenderTargetBitmap` 384 DPI，渲染后读 DP 与帧同步）：
  - 月亮→太阳：`Phase 1→0`（0~180ms 区间采样 36~161ms）→ `Radius 9→4`（180~360ms 区间采样 178~348ms）
    → `RayProgress 0→1`（360~540ms 区间采样 366~523ms），三段零重叠，终态 `P0 R4 Y1 IsDarkTheme=True`；
  - 太阳→月亮：`RayProgress 1→0`（0~180ms 区间采样 29~153ms）→ `Radius 4→9`（180~360ms 区间采样 172~346ms）
    → `Phase 0→1`（360~540ms 区间采样 364~523ms），三段零重叠，终态 `P1 R9 Y0 IsDarkTheme=False`；
  - 目检：静态太阳 / 月牙正确，月亮全程只描边无实心填充（过渡帧中心像素变深系 R7 咬洞圆内弧描边扫过圆心，非填充），
    R4 圆环改贝塞尔后放大圆滑无八边形棱角，三段首尾相接无 >1 帧等待空档。
- 实机 `tools\UiShot.exe --live`（v1.0.7）点击顶栏主题按钮两次（浅→深→浅）：深色整窗 + 太阳、浅色整窗 + 线描月牙，
  无覆盖层残留，`00_ExeBuild\appsettings.json` 的 `Ui.Theme` 落盘 `light`。
- `python Kaleidoscope.UI/WPF/tools/kx_ui_index.py --check` PASS（67 类｜172 样式键｜67/67 别名覆盖）；
  宿主 `kx_ui_audit.py src --strict` 命中 0 PASS。

## V2.11.10（2026-12-30）KxThemeRevealTransition 双向揭示（收缩不挖孔、按钮保持旧外观）+ 动效融合修复

### 双向揭示与收缩不挖孔：Kaleidoscope.UI WPF 线 2.11.7 → 2.11.9

#### 新增 / 修复

- **`Kaleidoscope.UI/WPF/Views/KxThemeRevealTransition.cs`**：
  - **双向揭示（`converge` 参数）**：`TryPlayForApplication(Action applyTheme, Func<Color>? accentColorProvider = null, bool converge = false)`
    与 `TryPlay(FrameworkElement? captureSource, Panel host, Point origin, Action applyTheme, Func<Color>? accentColorProvider = null, bool converge = false)`
    新增可选第三参 `converge`。`false`（默认）= 正向扩散（深→浅 / 太阳→月亮，旧图从按钮圆心向外推开）；
    `true` = 反向收缩（浅→深 / 月亮→太阳，旧图从窗口四周向按钮圆心收缩消失，露出新主题）。
    宿主按切换方向传：`converge: dark`（切深色收缩、切浅色扩散）。
  - **收缩模式不挖按钮孔、按钮保持旧外观（2.11.9 修正）**：覆盖层 `Image` 不加 `Clip`（不再用
    EvenOdd 复合几何挖按钮透明圆孔）——旧主题快照完整覆盖整窗（含按钮本身）；径向遮罩渐变与扩散
    互为镜像（中心不透明 → `SolidEdgeStart` → 多档 alpha 衰减 → 外缘透明），初始半径 = `endRadius`
    （全窗不透明旧图），收向 `ConvergeEndRadius = 0.5` 后由清理回调移除。收缩全程按钮维持旧浅色月亮
    外观，完全收缩结束后才露出新主题深色太阳（按钮月相形变仍在后台 0.44s 同拍完成，被旧图遮挡）。
    （UI 线 2.11.8 曾挖按钮圆孔让按钮提前露出深色，实机反馈突兀，2.11.9 改为不挖孔。）
  - **半径轨道倒放**：`CreateRadiusTrack` 新增 `converge` 分支——扩散 `start → leadInEnd`（前 140ms
    `QuadraticEase EaseOut` 蓄力）`→ endRadius`（`SineEase EaseInOut`）；收缩倒放
    `endRadius → leadInEnd`（前 420ms `SineEase EaseInOut`）`→ ConvergeEndRadius`（最后 140ms
    `QuadraticEase EaseIn` 收束到按钮圆心）；柔光带共用同一轨道、初始半径与遮罩一致
    （`converge ? endRadius : start`）。
  - **收缩柔光渐隐**：收缩模式从 0 渐入（避免首帧四角突现紫光），尾段与边界一起淡出；扩散保持原口径。
- 文档同步：`WPF/README.md`、`WPF/AGENT_UI_GUIDE.md`、`KxThemeSwitchButton.cs` 头部接线说明、
  `agent-index` 卡片/索引与库 `CHANGELOG.md`。
- 宿主 RFIDPostPro `ThemeService.Apply` 传 `converge: dark`；`AGENTS.md` 坑位行、`CHANGELOG.md`、
  `README.md` 与 `Docs/00_项目总纲.md` 同步。

#### 已验证

- 宿主 `dotnet build src\RFIDPostPro.App\RFIDPostPro.App.csproj` 与 `dotnet build tools\UiShot\UiShot.csproj` 0 error。
- 真机鼠标点击顶栏主题按钮双向抓帧（10~15ms 间隔）：
  - 浅→深（收缩）：四周先露深色新主题、旧浅色圆向按钮圆心收拢；按钮中心在 0~约 690ms 全程保持浅色
    旧外观（亮度约 241），无提前变深；收缩结束覆盖层移除后才露出深色太阳，最终界面完整。
  - 深→浅（扩散）：从按钮轮廓蓄力晕开后光波边界单调外扩，约 560ms 铺满窗口。
- 快速连点可打断上一轮（代际号保护），结束后 `CancelCurrent` 清理干净。

### 动效融合修复：从按钮轮廓起跳、光波与月相形变同拍（4af07f4 未发布条目归档）

#### 修复

- **`Kaleidoscope.UI/WPF/Views/KxThemeRevealTransition.cs`**（主题切换揭示过渡，4af07f4 未发布条目，WPF 线 `2.11.6 → 2.11.7`，随 2.11.9 一并定版）：
  - **揭示从按钮轮廓起跳、按钮自身动画全程可见**：`TryPlayForApplication` 找到
    `KxThemeSwitchButton` 时按按钮实际尺寸算起始遮罩半径（透明孔 = 按钮半径 + 1px 余量，
    `clearRadius / SolidEdgeStart`），圆心透明区全程覆盖按钮，旧主题快照不再盖住按钮；
    按钮自身的月亮↔太阳形变（0.44s）与涟漪全程可见，成为扩散光波的起点。
    找不到按钮 / 公开 `TryPlay` 时退回小半径 `DefaultStartRadius = 16`。
  - **两段式节奏与按钮点击动画同拍**：总时长 560ms（与按钮月相形变 0.44s + 涟漪 0.5s 同节拍）。
    前 140ms 为蓄力段（`QuadraticEase EaseOut`）：透明孔只从按钮边缘（约 14px）涨到约 43px，
    贴合按钮"注墨/收光"先在小范围晕开；随后 420ms `SineEase EaseInOut` 平缓加速铺满窗口并柔收。
    旧版 560ms `CubicEase EaseOut` 起手一帧就掀开半屏，观感像从右上角"拉窗帘"。
  - **取消硬边描边圆环，改为贴边主色柔光带**：去掉三层同心 `Ellipse` 描边（固定线宽形成硬圆弧），
    改为铺满层的 `Rectangle` + `RadialGradientBrush`（相对半径 78%~100%、峰值 alpha 110 的主色
    光带），半径与遮罩共用同一套关键帧轨道（`CreateRadiusTrack`）严格同步，前段保持亮度、
    后段 `QuadraticEase EaseIn` 淡出。依然**禁用 `DropShadowEffect`**（全窗挂 Effect 会整块
    位图化，卡顿且发糊）。
  - **柔边放宽**：`SolidEdgeStart` 0.96 → 0.86（14% 宽渐隐带，遮罩内用多档 alpha 近似 S 曲线），
    扩散边界呈现光波漫开而非一条硬圆弧。
- 文档同步：`WPF/README.md`、`AGENT_UI_GUIDE.md`、`agent-index` 卡片/索引与库 `CHANGELOG.md` 参数口径更新。

#### 已验证

- 宿主 RFIDPostPro `tools/UiShot --live` 实机抓帧（顶栏主题按钮真实鼠标点击，30ms 间隔）：
  浅→深 / 深→浅双向均为 0~140ms 按钮轮廓内月相形变 + 小范围光晕蓄力，随后光波边界单调外扩，
  约 560ms 收尾；按钮在透明孔内全程无遮挡，无覆盖层残留。

## V2.11.9（2026-12-30）IntegrityGuard 中文验签修复 + LicenseIssuer 状态路径拆行 + 主题揭示过渡 + 相机并行枚举 + confuse-host 去水印

> 把 V2.11.8 之后累积的 5 条改动（2026-12-26 ~ 12-30）一并定版；宿主 AgingTestSystem 2.0.8 起升级接入。

### LicenseIssuer：私钥状态与路径拆两行，修路径整段被裁掉（2026-12-30）

#### 修复

- **`Tools/LicenseIssuer/IssuerForm.cs`**：底部 `_lblKeyStatus` 原先把"私钥状态… —— 完整路径"
  拼成一条放在 592px 宽的 Label 里，实测整串约 603px 越界；Label（非 AutoSize）超宽会按空格
  断行，而路径无空格被整体挤到第二行，Label 只有 20px 一行高 → 路径整段被裁掉，界面上只剩
  状态文案和破折号（看起来像一条横线）。改为**状态一行 + 路径一行**：`_lblKeyStatus` 只显示
  状态，新增 `_lblKeyPath` 独占整行显示"路径：<完整路径>"（约 390px 可完整显示）；两行都设
  `AutoEllipsis = true` 强制单行省略（路径再长也只省略尾部，不再自动换行吞字），路径行挂
  `ToolTip` 悬停看完整文本（`Dispose` 释放）。窗体 `ClientSize` 640×560 → 640×580，
  按钮行/消息行同步下移 24px，头部 ASCII 布局图同步更新。

#### 已验证

- 子模块 `Tools/LicenseIssuer/LicenseIssuer.csproj` Release 构建 0 error，产物复制回宿主
  `tools/LicenseIssuer/LicenseIssuer.exe`；实机启动截图复核：DPAPI 保护态（绿）与临时无密钥
  目录的缺失态（橙）都完整显示状态行 + 路径行，不再换行丢路径。

### KxThemeRevealTransition：主题切换"从按钮扩散"圆形揭示过渡下沉（2026-12-29）

#### 新增

- **`Kaleidoscope.UI/WPF/Views/KxThemeRevealTransition.cs`**（WPF 静态助手，RFIDPostPro 反哺）：
  点击主题开关时把当前界面旧主题快照盖最上层 → 立刻调用宿主传入的换皮回调替换资源字典 →
  以顶栏 `KxThemeSwitchButton` 圆心为原点的径向遮罩把旧图向外推开（0~0.96 全透明柔边、
  560ms `CubicEase EaseOut`），同时扩散三层同心描边光晕圆环（外层柔光/中层光带/内层亮边，
  同步放大并渐隐；**不用 `DropShadowEffect`**，避免全窗位图化拖慢动画），露出下方新主题。
  浅→深、深→浅双向通用。
  - `TryPlayForApplication(Action applyTheme, Func<Color>? accentColorProvider = null)`：
    宿主统一接线点。优先 `Application.MainWindow`、否则第一个可见未最小化窗口；自动取
    `Window.Content`（含底色的 Border/内容根）做捕获源并找内部 Panel 做覆盖宿主；自动在可见树里
    找 `KxThemeSwitchButton` 做揭示圆心（不依赖 x:Name）。窗口未显示/最小化/找不到合适窗口时
    返回 false（此时**尚未调用** `applyTheme`，调用方直接换肤即可，启动阶段不播动画）。
  - `TryPlay(FrameworkElement? captureSource, Panel host, Point origin, Action applyTheme, Func<Color>? accentColorProvider = null)`：
    自定义捕获源/覆盖宿主/圆心的高级入口；捕获失败或宿主不可用返回 false。
  - `CancelCurrent()`：打断/清理正在播的覆盖层与光晕（窗口关闭、页面切换、离屏截图前调用）；
    快速连点时自动先清上一轮，代际号防旧 Completed 回调误删新覆盖层。
  - 光晕主色解析顺序：宿主 `accentColorProvider`（换肤后调用，可取新主题色）→ 按钮
    `RippleBrush` / `GlowBrush` / `HoverForeground` → 库键板 `Brush.Shell.Primary` →
    默认紫 `#7C3AED`；**库内不引用任何宿主专有资源键或 x:Name**。
  - 兜底语义：捕获/准备失败返回 false；`applyTheme` 抛异常撤掉覆盖层后原样抛出；换肤成功后
    装饰动画异常只清理装饰、不回滚主题。
- **`Kaleidoscope.UI/WPF/Views/KxThemeSwitchButton.cs`**：类头注释补「换肤过渡」一节，说明控件
  自身只负责月相形变与 `IsDarkTheme`，揭幕过渡由 `KxThemeRevealTransition` 提供及标准接线方式。

#### 文档 / 索引

- `Kaleidoscope.UI/agent-index/overrides.json` 补 `KxThemeRevealTransition` 别名条目，
  `KxThemeSwitchButton` 意图补「配合 KxThemeRevealTransition」；重建 `agent-index`（类 67、别名覆盖 67/67）。
- `Kaleidoscope.UI/WPF/README.md` 新增 `KxThemeRevealTransition` 段；
  `Kaleidoscope.UI/WPF/AGENT_UI_GUIDE.md` §4.4 补扩散过渡接线；`Kaleidoscope.UI/README.md` 控件计数 66→67（WPF 33→34）。

#### 已验证

- 宿主 RFIDPostPro Debug 构建 0 error（`Kaleidoscope.UI` 双目标 net472 / net8.0-windows 均通过，新文件 0 警告）。
- 宿主实机复验（`tools/UiShot --live` 真实主窗）：鼠标点击顶栏主题按钮，浅→深 / 深→浅双向圆形揭示正常——
  100ms 见圆心外扩径向遮罩与三层光晕、300ms 旧主题被推至边缘、900ms 稳定态无覆盖层残留；
  快速连点（约 140ms 间隔）第二轮正常打断并收尾，无叠层或旧回调误删；离屏全量截图经 `CancelCurrent()` 无半截动画。
- 索引与审计：`kx_ui_index.py --build` / `--check` 类 67、别名覆盖 67/67 全 PASS；
  宿主 `kx_ui_audit.py src --strict` 命中 0 条 PASS。

#### 版本

- `Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj` `<Version>2.11.5 → 2.11.6`。

### KxCameraDiscovery 三品牌并行枚举提速（2026-12-27）

#### 优化

- **`Kaleidoscope/Cameras/KxCameraDiscovery.cs` `EnumAllCameras` 三品牌改为并行枚举**（对位 HJVision
  原版 V4.4.476 相机识别提速同步）：大恒/海康/海康 3D 三路 SDK 彼此独立，原串行耗时相加
  （大恒 200ms + 海康广播 1-2 秒 + 3D 数百 ms）；现各起独立后台线程（`IsBackground=true`，命名
  `CamEnum*`；不用线程池以免阻塞式原生调用挤占池线程）同时枚举，`Join` 等最慢一路，总耗时
  ≈ 海康广播 1-2 秒。返回顺序仍固定为大恒→海康→3D（与旧版一致），每品牌异常独立记日志返回
  空表不弹框（类头注释已同步）。

### confuse-host.ps1 支持 -RemoveProtections 去水印 + 发版链说明同步（2026-12-27）

#### 新增

- **`Tools/confuse-host.ps1` 新增 `-RemoveProtections` 参数**：可为动态生成的 ConfuserEx 工程追加
  `<protection id="..." action="remove" />` 规则，用于关闭 ConfuserEx 引擎强制插入的 `watermark`
  （产物不再含 `ConfusedByAttribute`）。宿主 HJVision 发版链已接入（`-RemoveProtections watermark`）
  并以 dnlib 断言双查；不传该参数时行为与原脚本完全一致。
- **`AGENTS.md` 发版链段同步**：更新为 Debug/Release 整编 → 十批回归（未混淆版）→ Obfuscar →
  全量 JIT 对比 → ConfuserEx 第二层（anti tamper/constants/ctrl flow/anti ildasm/anti debug/anti dump）→
  Authenticode 签名 + 完整性清单 `HuaJiVision.integrity` → 冒烟与混淆版功能验收 → zip + SHA256SUMS 的
  流程，明确原 `Tools\confuse_release.crproj` 已退役。

### IntegrityGuard 托管验签对非 ASCII 文件名宿主必失败（2026-12-26）

#### 修复

- **`Kaleidoscope/Security/IntegrityGuard.cs` `VerifyCore` 签名截取字符索引/字节索引混用**：
  `unsignedEnd` 来自 `content.LastIndexOf("\nSIG ")`（**字符**索引），原实现却用它当**字节**长度
  做 `Buffer.BlockCopy(bytes, 0, unsignedBytes, 0, unsignedEnd)`。清单里出现中文文件名（如
  AgingTestSystem 的 `烧屏测试控制中心.exe`，每个汉字 UTF-8 占 3 字节）时，字符串长度小于原
  字节长度，按字符数截字节会少截内容 → `ECDsaCng.VerifyData` 验签恒失败 → `LicenseGate.Refresh()`
  判「托管完整性校验未通过：完整性清单签名校验失败」→ 发布版软件被判未激活（native 侧按字节
  定位、签名端 PowerShell 按字符转 UTF-8 均正确，唯有托管侧一处错位）。
  修复：改为 `Encoding.UTF8.GetBytes(content.Substring(0, unsignedEnd))`，与签名端/native 字节
  口径一致。ASCII 文件名宿主（各现有宿主）行为不变；非 ASCII 文件名宿主（AgingTestSystem）恢复通过。

## V2.11.8（2026-12-26）放行票据（主判定令牌化）+ 反调试补强

### 背景（为什么改）

CureLine 宿主做了一次**加固强度实测评估**（6 组篡改对照实验 + ILSpy 反编译实测），
结论：文件级与反编译级防线已足够强，但**主判定路径**与**反调试**各有一个真实缺口：

1. **主判定是裸 bool**：`KxLicIsAllowed` 返回裸 int，托管侧拿到 bool 后无法辨别它是
   native 亲口说的，还是被内存 hook / IL patch 改成 true。feature 令牌
   （`CheckFeature` → MES 组帧回传核销）此前只覆盖"数据出口"，**主判定没有票据**。
2. **硬件断点检测漏判一种形态**：原实现只查 `Dr0~Dr3` 的**值**。调试器可以"下了断点但
   当前不在断点上"（寄存器值清零、Dr7 的使能位仍置位），只查值会漏判。
3. **线程对调试器可见**：调试器附加后能枚举到本进程线程 → 可挂线程下断点/改寄存器做动态补丁。

### 新增

- **放行票据（主判定令牌化，双向核销）**——新增两个导出（序号 31/32）：
  - `KxLicIssueGrant(nonce, outToken[16])`：当且仅当"授权态可用 + 完整性通过 + 无调试器"
    时**签发**一次性票据（HMAC over 域标签'G'||nonce||state||fp8||epoch||guardFlags），
    并把 nonce 记入 native 内部账本。
  - `KxLicVerifyGrant(nonce, inToken[16])`：native 重算 HMAC 比对 + 查账本 + **一次性消费**；
    三条全过才返回 0（放行成立）。
  - **独立密钥域**：新增 `kGrantKeySecret`（与 feature 令牌 `kTokenKeySecret` 取值不同）
    + 独立账本 `g_grantNonces` + 独立域标签 → **放行票据与 feature 令牌不可互相冒充**。
  - **双向核销的信任模型**：托管侧必须把 native 签发的票据**回传 native 核销**才算放行成立。
    伪造 bool 返回值失去意义（拿不到 native 签发的票据）；伪造票据也不可能
    （密钥只在 native 内存里，运行期还原、用完清零）。
  - **为什么不用非对称签名**：离线软件要自证就得把私钥随包分发（提取成本不为零），
    而"托管侧持公钥验签"防不住"托管侧被整体改写"。双向核销把信任锚点留在 native 内部。
  - **守卫名单**：两个新导出加入 `CheckModuleCodeIntact` 的入口字节比对名单
    （防"只 patch 签发或核销其中一处"的单点绕过）。
- **反调试补强**：
  - `DebuggerDetected()` 补查 **Dr7 使能位**（本地断点 L0~L3、全局断点 G0~G3、
    LE/GE 单步位）——补上"下了断点但当前不在断点上"的漏判形态。
  - 新增 `HideCurrentThreadFromDebugger()`（`NtSetInformationThread(ThreadHideFromDebugger)`），
    在 `KxLicInit` 时调用（**仅 `KX_RELEASE_GUARD` 发布态启用**，Debug 构建留给开发调试）。

### 跨宿主影响（改库前必读）

- 本节改动全部是**纯新增**：既有导出 1~30 的签名与行为**一行未改**；
  序号 31/32 追加在末尾，不影响既有导出。
- `LicenseGate.IsProductionAllowed()` 的**行为收紧**：改为"签发 + 回传核销"两步都成功才 true。
  - 旧版 native（无序号 31/32）→ 票据不可用 → **判不放行**（从严：宁可现场报错也不放过）。
    宿主若要跑旧 native，必须同时升级到含 V2.11.8 的版本。
  - 新增公开 API `LicenseGate.TryIssueGrant(out ulong nonce, out byte[] token)` 与
    `LicenseGate.VerifyGrant(ulong nonce, byte[] token)`（供宿主与回归探针驱动这两步）。
- 其余宿主（HJVision / RFIDPostPro / IrisVision / AgingTestSystem）**代码零改动**即可编译，
  但发布包必须换成含 V2.11.8 的 native——否则走上面那条"从严判不放行"。

## V2.11.7（2026-12-26）完整性校验"按项目隔离"：构建期注入清单 header 与验签公钥

### 背景（为什么改）

`integrity.dat`（受保护文件清单）由**厂商私钥**签名，程序内只放**公钥**验签。改动前：

- 全部宿主**共用同一把完整性签名私钥**（IrisVision 与 RFIDPostPro 的公钥同值）；
- 全部宿主**共用同一个清单首行 header**（`RFIDPOSTPRO-INTEGRITY-V1`）。

后果：① 任一项目私钥泄露 → **所有共用项目一起失守**（不是"该项目失守"，是"这一类项目全失守"）；
② 排障时看到别的项目的 header 会误判"这不是我们的包 / 是不是拿错了版本"。

> 注：完整性密钥**早已与激活码签发密钥分离**（V2.11.5 起，本次不动这一层）。本次要解决的是
> **完整性密钥在项目之间也分离**。

### 新增

- **库 csproj 的可选注入点（`Kaleidoscope.Security.csproj` 与 `Kaleidoscope.csproj` 各一份）**：
  宿主可在 `ProjectReference` 上传三个属性：
  ```xml
  <AdditionalProperties>KxIntegrityHeader=XXX-INTEGRITY-V1;KxIntegrityPubKeyB64=Base64公钥;KxIntegrityInjected=true</AdditionalProperties>
  ```
  - `KxIntegrityHeader` → 完整性清单首行 header；
  - `KxIntegrityPubKeyB64` → 清单验签公钥（CNG ECC public blob，Base64）；
  - `KxIntegrityInjected=true` → **开关**：只有显式打开才生成配置文件、才打开编译开关。
- **`GenerateKxIntegrityConfig` Target（两个 csproj 各一份）**：构建期生成
  `obj\$(Configuration)\KxIntegrityConfig.cs`（含 header 与公钥字面量）并编进本程序集。
  托管侧 `Kaleidoscope\Security\IntegrityGuard.cs` 改为读该类：
  ```csharp
  #if KX_INTEGRITY_CONFIG_GENERATED
      private static readonly string Header    = KxIntegrityConfig.Header;
      private static readonly string PubKeyB64 = KxIntegrityConfig.PubKeyB64;
  #else
      private static readonly string Header    = "RFIDPOSTPRO-INTEGRITY-V1";   // 历史回落值
      private static readonly string PubKeyB64 = "<历史完整性公钥>";            // 历史回落值
  #endif
  ```
- **native 侧同源支持**：
  - `native/KxSecurityNative/src/kx_security.cpp`：清单首行比较改用宏 `KX_INTEGRITY_HEADER`
    （未定义时回落 `RFIDPOSTPRO-INTEGRITY-V1`，**行为不变**）；
  - `Tools/build-native.ps1`：新增 `-IntegrityHeader`，与既有 `-IntegrityPubKeyB64` 一起写进
    构建期配置头（`kx_integrity_build.h`），并纳入增量编译 digest（防换参后误用旧产物）；
  - `Tools/harden-release.ps1`：把自身的 `$Header`（**同一个变量**）传给 `build-native.ps1`
    → **native 期望的 header 与清单实际首行永远一致**，不会出现"清单写了新 header、
    native 还认旧 header"的错配（那会让发布版完整性校验恒失败 → 软件被判未激活）。

### 跨宿主影响（改库前必读，本节的硬规矩）

- **本节改动全部是"纯新增 + 默认值不变"，对既有宿主零行为影响**（已实测验证，见下"验证"）：
  - `Kaleidoscope/Security/IntegrityGuard.cs`：只把两个字段的取值改成"有注入走注入、
    没注入走 #else 回落"；**#else 分支的值与改动前逐字节一致**（已用脚本比对 HEAD 版本确认）；
  - `Kaleidoscope.Security.csproj` / `Kaleidoscope.csproj`：**新增**属性块与 Target，
    原有 PropertyGroup / ItemGroup / Target 一行未改；`DefineConstants` 末尾追加
    `$(KxIntegrityConfigDefine)`，该属性**只在 `KxIntegrityInjected=true` 时**才有值
    → 不注入时 `DefineConstants` 与改动前**完全相同**；
  - `native/KxSecurityNative/src/kx_security.cpp`：**新增 5 行**默认宏，既有导出实现一行未改；
  - `Tools/build-native.ps1`：**新增**一个可选参数与一行配置头注入，默认值 = 历史 header；
  - `Tools/harden-release.ps1`：**新增**一行参数传递，`$Header` 缺省值不变。
- **库的 `#else` 回落值**（header = `RFIDPOSTPRO-INTEGRITY-V1`、公钥 = 历史完整性公钥）
  **故意保持不变**：它是"**没有注入的宿主**"的路径。这些宿主仍用历史私钥签清单，
  若把回落值换成某个项目的专属公钥 → 那些宿主的清单验签全失败（现场表现：软件被判未激活）。
  **任何宿主想用自己的密钥，走注入路径，不要改回落值。**
- **对其它宿主的影响：零代码适配**。
  - 不传 `KxIntegrityInjected` → 不生成任何文件、不追加任何编译开关、
    `IntegrityGuard` 走 #else 回落分支 → 与改动前**逐字节等价**；
  - 库内不存在对 `KxIntegrityConfig` 的其它引用；新类名足够独特，无同名冲突。
- **宿主适配义务**：想用自己的完整性密钥的宿主，需要做三件事（都在宿主侧，库不用再改）：
  ① 用 `Tools\IntegritySigner keygen <私钥路径>` 生成**本项目专属**密钥对
  （DPAPI / `KXLSK2` 格式，私钥只在厂商电脑、绝不入库）；公钥 Base64 打印到标准输出；
  ② 公钥写入仓库某个 `.txt`（公钥非秘密，可入库），宿主 csproj 从该文件读；
  ③ 宿主 csproj 的 `ProjectReference` 上传上面三个属性；
  ④ 宿主发布链调 `make-integrity.ps1 -Header <自己的 header> -PubKeyB64 <自己的公钥>`
  并用**自己的私钥**签名（`harden-release.ps1` 的 `-KeyFile`）。
  ⚠️ 换钥后**必须整体重跑发布链**（签名改字节 → 清单哈希需重算），不能只手改产物目录。
- ⚠️ **换钥的连带影响**：旧发布包的 `integrity.dat` 是用旧私钥签的 → **新程序**（内嵌新公钥）
  验旧包的清单会失败。**旧包自带旧程序则自洽**（旧程序内嵌旧公钥），不受影响；
  但"新程序 + 旧清单"的混装场景（例如现场只替换 exe）会失败 → 换钥要**整包一起换**，并告知现场。

### 踩坑

- **csc 不接受带引号的 `/define` 参数**（MSB3052「编译器的参数无效，将被忽略」）：
  `DefineConstants` 里写 `KX_INTEGRITY_HEADER="IRISVISION-INTEGRITY-V1"` 会被**静默忽略**，
  编译能过但宏没生效（表现为"注入看起来配了，实际没生效"）。
  → 字符串常量只能走"**构建期生成 C# 源文件**"这条路（`WriteLinesToFile` + `Compile Include`）。
- **`WriteLinesToFile` 的 `Lines` 是 item 列表，item 值里的 `;` 是分隔符**：
  C# 语句末尾的分号会把一行劈成两半 → 生成的文件语法错误（`error CS1002: 应输入 ;`）。
  → item 值里的分号必须写成 `%3B`（MSBuild 转义序列，写入文件时还原为 `;`）。
- **MSBuild 属性在"求值时"就展开了它引用的其它属性**：`<KxIntegrityConfigFile>$(IntermediateOutputPath)KxIntegrityConfig.cs</KxIntegrityConfigFile>`
  在 PropertyGroup 阶段求值，而 `IntermediateOutputPath` 由 `Microsoft.Common.CurrentVersion.targets`
  定义（在文件末尾导入）→ 那时为空 → 生成文件落到了**项目根目录**（污染源码树）。
  → 用 `$(BaseIntermediateOutputPath)$(Configuration)\`（`BaseIntermediateOutputPath` 由
  `Microsoft.Common.props` 定义，此时已可用）。
- ⚠️ **改脚本时最危险的一种错法：代码被粘到注释行末尾 → 被注释吞掉，语法检查却发现不了**：
  用 PowerShell here-string 拼接补丁时，若 here-string **结尾的换行丢失**，后续代码会被接到上一行
  注释的末尾（`...说明）。    if ($Header) { ... }`）→ **整行变成注释，逻辑从未执行**，
  而 **PowerShell 语法检查完全合法**（注释就是注释）。
  本次实例：`harden-release.ps1` 里新增的 `if ($Header) { $nativeArgs += @('-IntegrityHeader', $Header) }`
  被吞 → **guard 版 native 仍认旧 header** → 发布包"清单首行写新 header、native 认旧 header"→
  启动时完整性校验恒失败（现场表现：软件被判"未激活"、巡检 FAIL），
  **而 `make-integrity.ps1 -Verify` 却显示 PASS**（它只验清单自身，不校验 native 期望的 header）。
  **教训（三条）**：① 改脚本后**必须做行为验证**，不能只看语法检查或构建是否通过——
    读 `native\KxSecurityNative\obj\obj-*-guard\kx_integrity_build.h` 就能一眼看出 native 实际用的
    header/公钥；② 凡是"清单/协议/密钥"这类**跨组件契约**，必须有一条**端到端行为断言**
    （native 期望值 == 清单实际值），只验单侧会漏掉这类错配；③ 拼接补丁后**逐行回读**改动区域，
    确认没有代码被并进注释。
- **`DefineConstants` 拼接漏分号会静默失效**：
  `DEBUG;TRACE$(KxIntegrityConfigDefine)` → `DEBUG;TRACEKX_INTEGRITY_CONFIG_GENERATED`
  → csc 收到的是一个叫 `TRACEKX_INTEGRITY_CONFIG_GENERATED` 的符号 → 宏没定义、开关失效。
  → 拼接必须写成 `DEBUG;TRACE;$(...)`。

### 验证

- 库侧 Debug/Release 构建通过；宿主 IrisVision Debug/Rebuild 构建零 error、零 warning。
- **注入生效验证（反射读回编进 dll 的实际值）**：
  `IntegrityGuard.Header = IRISVISION-INTEGRITY-V1`、`IntegrityGuard.PubKeyB64` = 本项目专属公钥（96 字符），
  且与仓库公钥文件、宿主 csproj 读到值三者一致。
- **零影响验证（模拟"其它宿主"：单独构建库项目、不传注入属性）**：
  `IntegrityGuard.Header` 回落为 `RFIDPOSTPRO-INTEGRITY-V1`、`PubKeyB64` = 历史完整性公钥（96 字符），
  **产物中不含任何注入值**（别的项目的公钥不会出现在别人的包里）。
- **native 侧验证**：`build-native.ps1` 的增量 stamp digest 含注入的项目专属公钥、
  不含历史激活公钥 → 注入确实进了 native 编译。
- 生成物落 `obj\$(Configuration)\`（已被 .gitignore 排除），**不污染源码树**。
## V2.11.6（2026-12-26）PLC 协议语义层下沉 native（序号 25~30）+ 完整性巡检探针 + 模型描述去协议细节

### 新增

- **native 协议语义层（新增导出序号 25~30，通用可复用）**：把"协议语义与判定规则"下沉到
  `KxSecurityNative.dll`，托管侧只留调用点（脱壳也读不到规则与常量，改托管代码改不动语义）：
  - `KxLicPlcProtocolNo(index, out no)`：DataStore 索引 → PLC 协议号（基准常量只在 native）；
  - `KxLicPlcPackModel(modelUtf8, outRegs, regCap, outCount)`：字符串 → 寄存器数组
    （每寄存器 2 个 ASCII 字符、高字节在前、尾部补 0、超长截断、非 ASCII 替 `'?'`）；
  - `KxLicPlcResultCode(kind, out code)`：结果码语义（0=复位/1=OK/2=NG/3=点位跳过）；
  - `KxLicPlcHandshakeVerdict(channel, req, result, out verdict)`：握手不变量判定
    （0=非法组合 / 1=结果已写待复位 / 2=已复位可释放 / 3=点位跳过，只读不改状态）；
  - `KxLicPlcSeal(kind, value, out seal)` / `KxLicPlcSealVerify(...)`：审计封印与校验
    （HMAC，密钥编译期去明文 + 运行期栈上还原；绑定机器指纹 + 动作类型 + 动作值，
    同机跨进程稳定，托管无法伪造 → 可事后核验日志是否被改写）。
  所有入口先过 `KX_GUARD_CHECK`（integrity.dat 自校验 + 自身 `.text` 段比对 + 反调试）。
- **`Kaleidoscope.Security.PlcProtocolNative`（public 薄封装）**：调用转发 + 参数封送 + 失败兜底，
  **不含任何协议规则**（失败一律返回 false/0，不抛异常，宿主按"拿不到结果"处理）。
- **`Kaleidoscope.Security.IntegrityProbe`（public）**：`SelfCheck(out reason)` 调 native 序号 15
  强制全量自检（清单验签 + 全部受保护文件哈希 + native 代码段比对 + 反调试），
  给宿主在**生产关键路径**上做采样式巡检（宿主按自身节流策略调用；实测全量自检中位约 9 毫秒）。
- `KxNative` 新增 6 个导出委托与按序号加载（序号 25~30）；native 缺这组导出时
  `PlcAvailable=false`——**只是协议下沉能力不可用，授权与完整性判定照常**（旧版 native 不致命）。

### 跨宿主影响（改库前必读，本节的硬规矩）

- **本节改动全部是"纯新增"，对既有宿主零行为影响**（逐条核对过 `git diff`，无任何删除行）：
  - `native/KxSecurityNative/src/kx_security.cpp`：**新增 180 行**，既有 24 个导出的实现
    **一行未改**；新导出序号 25~30 追加在末尾，不占用旧序号；
  - `native/KxSecurityNative/KxSecurityNative.def`：只在末尾追加 6 条 `NONAME` 导出；
  - `native/KxSecurityNative/include/kx_license_api.h`：只追加函数声明；
  - `Kaleidoscope/Security/KxNative.cs`：只新增委托/字段/方法，`IsLoaded` / `LoadError`
    语义与旧版**完全一致**——缺新导出时 `PlcAvailable=false` 且 `LoadError` 仍为 `null`，
    **不会误触任何"授权组件异常"路径**（宿主按 `IsLoaded` 判定，不受影响）；
  - `Kaleidoscope.Security.csproj`：新增 2 条 `Compile Include`（两个新 public 类）。
- **协议编号归属修正（`Kaleidoscope/Models/CameraConfig.cs` / `PlcConfig.cs` 共 14 处
  `[Description]`）**：把"协议号=索引+40000""协议 40007 / 40008""0=复位/1=OK/2=NG"
  "T1[CR] / RT 帧格式""IV4 约定 0=OK、1=NG"等**协议编号与指令帧**从公共模型属性的描述里
  移走，只保留"这个字段是干什么的 / 取值范围 / 0=未配置"这类与协议无关的说明，
  并把协议细节指向权威出处（"见协议文档""见相机手册"）。
  **为什么这算修复、而不是"为某个宿主删文案"**：
  ① 协议编号在库里**本来就有第二份**——`Demo/MainForm.cs` 的地址说明 Label
     （"地址说明:PLC 用 DataStore 索引（协议号=索引+40000）"）与 `ConfigEditor` 界面里都写着，
     删掉模型里的**重复那一份**，界面照旧看得到，**信息不丢失**；
  ② 协议编号与指令帧的权威归属是**协议文档 / 相机手册**，公共配置模型不是它的正确位置
     （同一个 `PlcConfig` 里既有"从站 40000 基准"字段、又有 `MultiBrandPlcConfig` 那种
     多品牌主站模型，本身就说明"协议细节不该寄生在公共模型属性上"）；
  ③ `[Description]` 是特性参数、字面量会进托管程序集元数据 → 是发布产物里能被直接搜到的明文，
     **重复的第二份尤其没有保留价值**。
  **对其它宿主的影响：零代码适配**（已逐项核查 RFIDPostPro / CureLine / Sinan / YoloDetector /
  ProductionStatistics / AgingTestSystem / HJVision / AIris）：
  - 全库 grep 确认：**没有任何宿主对这些 Description 文本做断言**；
  - 不涉及任何 API、序列化字段名、默认值变更（`[Description]` 只用于显示）；
  - 各宿主界面上的协议编号说明由它们自己的 Label 提供（RFIDPostPro 的
    `MainForm.cs` 就写着"型号(40007~12)"与地址换算说明），不受影响；
  - `DeviceDescriptorRegistry` 导出的设备描述表里这一列会少掉协议编号（文案精简）；
    若某宿主要在导出表里保留协议编号，在**宿主侧**自行补一句即可，不要回写公共模型。
- 新增的两个 public 类（`Kaleidoscope.Security.PlcProtocolNative` / `IntegrityProbe`）
  类名与命名空间足够独特，库内及已知宿主均无同名冲突（已核查 AgingTestSystem 等）。
- **宿主同步义务**：pull 到本版本后，若宿主自己的 `AGENTS.md` / `CHANGELOG.md` 写了
  "库 Vx.y.z"，需同步到 **V2.11.6**；宿主若把**已编译的旧版 `KxSecurityNative.dll`**
  提交进自己仓库且不重新编译，托管层会判定 `PlcAvailable=false`——
  **不影响该宿主的任何既有功能**（它不调用这组新导出），但要用新能力就得跟着重编 native。

### 踩坑

- **native 侧字符串必须按 UTF-8 封送**：托管若用 ANSI 封送（中文系统上是 GBK），
  native 按 UTF-8 严格解码失败 → 内容全丢（本例：型号寄存器全 0，PLC 读不到型号）。
  正确做法：托管用 `Encoding.UTF8.GetBytes` + `AllocHGlobal` 手动拷贝；
  native 侧对非法 UTF-8 按 `'?'` 逐字节兜底（宁可内容脏一点，也不丢内容）。

### 验证

- 库侧 Debug/Release 构建通过；native `Release` 与 `Release-guard` 两档编译通过。
- 宿主 IrisVision 全量回归 1805 条用例 + UI 交互 + 两轮冒烟全绿；
  发布链 9 步全绿（明文扫描 0 命中、IL 探针 `BAD_METHODS=0`、清单 15 条验签通过）。

## V2.11.5（2026-12-25）P0 防逆向加固：托管侧独立完整性验签 + 全导出守卫内联 + .text 全段比对

### 新增

- **托管侧独立完整性校验 `Kaleidoscope.Security.IntegrityGuard`**：不再只信 native 自校验——托管层用内置完整性公钥
  （与 `tools/IntegrityKey/integrity-pubkey.txt` 同值）独立验证 `integrity.dat` 的 ECDSA P-256 签名 + SHA-256 文件清单 +
  入口 exe FileVersion 与 `VERSION` 比对。`LicenseGate.Refresh()` 走 Full（全文件，成功缓存 15~60s 随机窗口），
  `CheckFeatureCore()` / `IsProductionAllowed()` / `TryActivate()` 走 Fast（验签 + 版本 + native 哈希，成功缓存 1s）。
  Release 构建下缺清单一律判失败；Debug 构建无清单时跳过（有清单仍校验）；替换/伪造 native、内存 patch Guard、
  改写/删除清单都会在托管层被拦下。
- **native 守卫去单点（P0）**：删除集中式 `GuardOk` 函数，改为每个导出入口直接展开
  `KX_GUARD_CHECK`（`OpaqueAlwaysTrue + DebuggerDetected + EnsureIntegrity`）；全部 24 个导出（含
  `KxLicInit/Refresh/GetState/GetTrialExpiry/GetFingerprint/GetCpuSerial/NewChallenge/BuildDeviceCodeFor/GetDeviceCodePrefix/GetProductName/TryActivate/ClearActivation`）
  都加守卫（此前只有 `IsAllowed/CheckFeature/SelfCheck` 与协议 16~24 共 12 个）；管理类导出失败返回 `KXLIC_ERR_INTEGRITY`
  （`KxLicGetState` 输出置安全默认、`KxLicGetFingerprint` 清空输出缓冲），`KxLicCheckFeature` 保留 `SoftFailDelay`。
- **整段 `.text` 磁盘 vs 内存比对（P0）**：`CheckModuleCodeIntact` 一次读入磁盘 `KxSecurityNative.dll`，对整段 `.text`
  逐字节比对（防运行期内存 patch / inline hook，不再只查 6 个入口 32 字节）；同时比对全部 24 个导出入口 +
  `DebuggerDetected`/`SoftFailDelay`/`CheckIntegrityFresh`/`EnsureIntegrity`/`CheckModuleCodeIntact`/`EcdsaVerifyIntegrityP256`
  入口前 32 字节。

### 修复/改进

- `LicenseGate.Refresh()`：托管完整性校验失败先置 `NotActivated` 并写 `[License] 托管完整性校验未通过：<原因>` 日志；
  native `Refresh/GetState` 返回 `ErrIntegrity` 时提示「授权校验未通过（程序完整性校验失败或运行环境异常）」而非笼统的
  「授权判定异常」；`TryActivate()` 返回完整性失败明确文案。
- `Kaleidoscope.Security.csproj`（独立授权项目）同步链接编译 `IntegrityGuard.cs`。
- 注意：Release 构建本地直接跑 `00_ExeBuild`（无 `integrity.dat`）会被托管完整性校验判失败（界面可开、采集/上报被门禁拦）；
  开发调试用 Debug 构建，发布/联调走 `scripts/build-release.ps1` 产物（stage 目录自带清单）。

### 验证

- host golden：Debug 375/0、发布链（Obfuscar + ConfuserEx + ReleaseGuard native）375/0；`LicenseNativeTests` 47/0。
- `IntegrityGuard` Release 语义自测：正常清单 Full/Fast=True；改 native 一字节 Full/Fast=False；改 Business 哈希 Full=False、Fast=True；改清单 `VERSION` 行验签 False；篡改 native/清单在真机发布包日志可见 `[License] 托管完整性校验未通过：<原因>`。
- 性能（热缓存）：native `CheckFeature` 缓存命中 4.07 µs/次；native 全量 `SelfCheck` 中位 9.20 ms（15~60s 一次）；托管 `VerifyFull` 中位 61.34 ms（仅 `Refresh`）；`VerifyFast` 冷缓存中位 3.05 ms（每秒最多一次），缓存命中 0.07 µs。

## V2.11.4（2026-12-25）授权核协议核心下沉 + 令牌真消费 + 自校验/反调试加固 + 独立完整性密钥/ConfuserEx 入口

### 新增

- **协议核心下沉 `KxSecurityNative.dll`（新增导出序号 16~24）**：`KxLicMesRender` / `KxLicMesAppendLineEnding` /
  `KxLicMesClassifyReply` / `KxLicMesParseEcho` / `KxLicChecksum` / `KxLicFrameParse` / `KxLicFrameBuild` /
  `KxLicTagClassify` / `KxLicTagParse`。所有入口先过 `GuardOk`（完整性 + 自身代码页 + 反调试）；实现与托管
  `MesMessageCodec`/`ReaderFrame`/`FrameChecksum`/`TagReplyParser` 逐字节一致（宿主 golden 375 用例全过）。
- **令牌真消费**：`KxLicCheckFeature` 产出的 16 字节令牌现在与 `nonce` 一起由 `KxLicMesRender(featureId=3)`
  校验并一次性消费（HMAC 混入进程纪元/状态/指纹/完整性标记）；同一 nonce 二次使用被拒，托管层只判 bool
  不再能绕过上报组帧。新增 `LicenseGate.TryCheckFeatureWithToken(featureId, out nonce, out token)`。
- **`kTokenKey` 编译期去明文**（XOR 密文表 + 运行期栈上还原用完清零）。
- **自校验/反调试加固（ReleaseGuard）**：反调试增加 PEB `BeingDebugged`/`NtGlobalFlag`、内核调试器
  `NtQuerySystemInformation(35)`、已知注入工具模块（frida/SbieDll）；新增自身导出/关键函数入口 32 字节与
  磁盘 DLL 比对（防 inline hook）；自校验缓存 300s 固定窗口改为 15~60s 随机；清单支持 `VERSION` 行与子目录
  相对路径（如 `x64\SQLite.Interop.dll`）；版本水位 `MaxVersion`（ini+注册表取高值，低于即判 Expired，防降级）。
- **完整性验签密钥分离**：`build-native.ps1` 新增 `-IntegrityPubKeyB64` / `-RequireIntegrityVersion`
  （生成构建期头 `kx_integrity_build.h`，不注入时回落激活公钥保持兼容）；`make-integrity.ps1` 新增
  `-PubKeyB64` / `-Version`；`harden-release.ps1` 透传同参数。`IntegritySigner` 新增 `keygen <keyFile>`
  模式（生成独立 DPAPI 保护的完整性密钥对并打印公钥）。
- **`Tools/confuse-host.ps1`**：宿主第二层加固统一入口（ConfuserEx 1.6.0：anti tamper + constants +
  ctrl flow + anti ildasm，不改名）；工具目录 `Tools/ConfuserEx/` 已加入库 .gitignore。
- **手工控制流平坦化 + 不透明谓词**：`VerifyAndConsumeFeatureTokenLocked` / `StateAllowedLocked` 改成 switch
  状态机（无 LLVM/OLLVM 工具链下的源码级替代，不改变任何功能语义）。

### 修复/注意

- `make-integrity.ps1` 生成/校验清单允许子目录相对路径（拒绝 `..`/盘符/前导分隔符）。
- 清单 `VERSION` 行存在时必须与宿主 exe FileVersion（major.minor.build）一致，`KX_INTEGRITY_REQUIRE_VERSION`
  下缺失也判失败。
- 其它宿主升级本库后：若未传 `-IntegrityPubKeyB64`/`-PubKeyB64` 仍按原激活公钥校验；如需使用 updated
  `make-integrity.ps1 -Version`，请同步在 native 构建时加 `-RequireIntegrityVersion`。

## V2.11.3（2026-12-25）宿主混淆模板 + `obfuscate-host.ps1` `-ProjectDir` 约定模式 + 接入文档

### 新增

- **`Tools/obfuscate-host.template.xml`**（UTF-8）：宿主混淆配置模板（Obfuscar 2.2.50），配套 `Tools/obfuscate-host.ps1`。
  含 4 个占位符（`%IN_PATH%` / `%OUT_PATH%` / `%LOG_FILE%` / `%FRAMEWORK_PATH%`）、模块清单示例（宿主 exe +
  库分层 `Core`/`Stores`/`Hsl`/`Security`）、必须 `SkipNamespace`/`SkipType` 的契约（JSON 模型、按 `FullName` 判断的控件）、
  不可混淆范围（`Kaleidoscope.UI.WinForms.dll` / 第三方 dll / 原生 `KxSecurityNative.dll`）与 `HideStrings=true` 口径
  （注明旧版 2.2.010716 写坏 IL 的历史与 2.2.50 可用结论）。宿主复制后只改模块名/Skip 即可接入。
- **`Tools/obfuscate-host.ps1` 新增 `-ProjectDir` 约定模式**：传 `-ProjectDir <宿主工程根目录>` 时默认取
  `Config=<ProjectDir>\obfuscar.xml`、`InPath=<ProjectDir>\bin\Release`、`OutPath=<ProjectDir>\bin\Obfuscated`；
  显式传 `-Config/-InPath/-OutPath` 时以显式值为准（旧调用方式零破坏，三参不再标 `Mandatory`，缺参改为清晰中文报错）。
  读取模板后校验至少包含 `%IN_PATH%` 与 `%OUT_PATH%` 两个占位符，缺失提前 `Fail` 并提示从模板复制。
- **文档**：`README.md` 新增「宿主接入混淆发布链（`Tools/obfuscate-host.ps1`）」小节（区分完整库引用与分层库引用、
  三步接入、先混淆到干净目录再断言后补拷、JIT 探针与端到端冒烟、更新加固基础设施表中的脚本行）；
  `使用说明.md` 新增「十二、发布与混淆接入」精简章节与目录项。

### 为什么

- V2.10.12 的库 Release 自动混淆只挂在完整 `Kaleidoscope.csproj` 上、且只混淆 `Kaleidoscope.Security`；
  分层引用（Core / Stores / Hsl / Security 四个 csproj）没有混淆目标，分层宿主（如 IrisVision）误以为
  「宿主免配」已生效，发布包里仍是可读 IL。库侧此前又缺宿主模板与接入文档，宿主只能自备配置手填路径与断言名单。
- 本次补齐模板 + 约定模式 + 文档后，分层宿主只需维护一份 `obfuscar.xml`、一行 `-ProjectDir` 调用即可接入。

### 验证

- 临时最小宿主（模板复制改写模块名，`-ProjectDir` 约定模式）：Obfuscar 2.2.50 混淆 7 个模块成功，
  `-VerifyPlaintextGone` / `-RequireAscii` / `-ForbidAscii` 三类断言 PASS、产物可运行；
  缺任何必填参数与模板缺 `%IN_PATH%` 两个错误分支均 ExitCode=1 且给出中文提示；
  显式覆盖 `-OutPath` 生效（只补齐未显式传的路径）。
- 宿主 IrisVision 发布链（继续显式传三参 + `-LogFile`，模板 4 占位符）：5 模块混淆、
  IL 探针 `BAD_METHODS=0 TOTAL_METHODS=4997`、端到端 mock（含 S7）46/46 PASS、zip 15 项且不含 Mapping。

### 版本

- `Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj` `<Version>2.11.2 → 2.11.3`。

## V2.11.2（2026-12-23）修复 KxLiquidGlassBar 在「所有子项都取消选中」时胶囊残留

### 修复

- **`Kaleidoscope.UI/WPF/Views/KxLiquidGlassBar.cs`**：`OnIsActiveChanged` 原先只在 `IsActive` 变为 `true` 时
  发 `ActiveElementChanged`，全部子项都变成 `false` 时不发信号，导航条不会重新扫描，选中胶囊停在上一个 tab。
  宿主切到「不在顶栏导航里的页面」（工位映射 / 通用配置 / 调试助手等）时所有 tab 都变成 `false`，必然复现。
  改为 true / false 都发信号（`e.NewValue is bool`），由 `OnAnyActiveElementChanged` 合并到下一次渲染前
  `UpdateActiveTarget` 统一扫描；无激活项时目标宽 0，胶囊立即收起，再切回任意 tab 会重新吸附到新项。

### 验证

- 最小复现工程（WPF 窗口 + KxLiquidGlassBar，Sel=rec → Sel=none）：修复前 `pillW=72.74` 残留；修复后
  `pillW=0 / active=null`，再切回正常吸附。
- 宿主 RFIDPostPro 混淆发布包实机复测通过（顶栏胶囊清零 / 切回归位）。

### 版本

- `Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj` `<Version>2.11.1 → 2.11.2`。

## V2.11.1（2026-12-23）宿主加固入口通用化：`Tools/obfuscate-host.ps1` + 两处可靠性修复 + 改名不可读

### 新增

- **`Tools/obfuscate-host.ps1`**（UTF-8 BOM）：宿主发布链的唯一混淆入口。替换配置模板占位符
  （`%IN_PATH%` / `%OUT_PATH%` / `%LOG_FILE%` / `%FRAMEWORK_PATH%`）→ 调 Obfuscar 2.2.50（缺工具自动从 nuget 下载）
  → 断言三件事：`-VerifyPlaintextGone`（敏感明文按 ASCII + UTF-16LE 双偏移扫描必须消失）、
  `-RequireAscii`（SkipNamespace / KeepPublicApi 的契约名必须保留）、`-ForbidAscii`（如 `KX_DEV_LICENSE` 必须不存在）。
  宿主只维护自己的 `obfuscar.xml`（模块清单 + Skip 规则），脚本零改动即可复用。

### 修复

- **`Tools/build-native.ps1` 增量误跳过**：stamp 改为两行（第 1 行源指纹、第 2 行 `out=<产物 SHA256>`）。
  此前只比源指纹，宿主 Debug/Release 共用同一 `-OutDir`（如 `00_ExeBuild`）时，后一档覆盖同名 DLL 会让另一档
  误判「已是最新」而跳过，留下与当前配置不符的产物（Debug 跑 guard / Release 跑 Debug 版）且不易察觉。
- **`Tools/harden-release.ps1` 新增 `-SkipNative`**：宿主发布链要求「native → signtool 签名 → 签清单」顺序时，
  先自行产出 guard native，再带本开关调 harden；否则 harden 内部重编会改掉已签名文件的哈希，清单与产物不一致。
- **`Tools/harden-release.ps1` 新增 `-AllowRenamedPublicApi`**：宿主把 `Kaleidoscope.dll` 与自家程序集放进同一批
  Obfuscar 全量改名（`KeepPublicApi=false`）时，`LicenseGate` / `IsProductionAllowed` 会被二次改名；带上本开关
  只跳过这两条正向断言，负向断言（无 `KxSecurityNative.dll` 明文 / 无 `KxNative` / 无 `KX_DEV_LICENSE`）照旧生效。

### 强度

- **`Tools/obfuscate.xml`（库内模板）加 `UseUnicodeNames=true`**：内部类型/成员名改为不可读 Unicode；
  `KeepPublicApi=true` 保证 `LicenseGate` 等公开名仍是 ASCII，宿主按名引用不受影响（已实测宿主全链通过）。
- **`SuppressIldasm` 不写入配置**：实测 Obfuscar 2.2.50 不产出该模块属性（产物 `moduleAttrs` 为空），
  写了不生效，故不保留假防线。

### 验证

- 库 Release 构建 + 自动混淆通过（`Kaleidoscope.dll` 产物内无 `KxSecurityNative.dll` / `KxNative` 明文）。
- 宿主 RFIDPostPro 发布链全链通过：混淆后 golden 244/244、`LicenseNativeTests` 35/35、guard 篡改自校验 `-6`。

### 版本

- `Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj` `<Version>2.11.0 → 2.11.1`。

## V2.11.0（2026-12-23）本地加固基础设施入库：原生核去明文 + `-ReleaseGuard` 反调试/完整性签名链 + 通用加固工具链

> 背景：授权核 `KxSecurityNative.dll`、`integrity.dat` 签名生成与库混淆指纹校验此前散落在各宿主
> 仓库（CureLine / RFIDPostPro 各写一套脚本与 native 源码副本），每接一个宿主就要重做一遍且
> 容易漏配。用户拍板：把与库强相关的加固脚本与原生核**沉淀入库**，宿主只提供自身文件清单和私钥路径。

### 原生授权核迁入库（`native/KxSecurityNative/`）

- **三件套入库**：`include/kx_license_api.h`（C API 常量/导出声明，头注释中性化为"通用授权核（多产品共用）"）、
  `src/kx_security.cpp`、`KxSecurityNative.def`（15 个导出序号 1..15 `NONAME` 不变，宿主 `KxNative` 按序号绑定零改动）。
- **多产品合一**：在既有 HUAJI/CURE/IRIS/RFID 基础上并入 **AgingTestSystem**（`kProdAging = 0x4154`、
  设备码前缀 `AGING-`、展示名 `AgingTestSystem`），与托管 `LicenseCodec` 产品表一致；
  指纹/设备码/激活码/状态机语义逐字节不变。
- **去明文常量**：`static constexpr` 编译期 XOR 滚动密钥（`KX_STR`/`KX_WSTR` 宏 + `kx_obf::MakeNarrow/MakeWide`，
  `__declspec(noinline)` 的 `Reveal*` + `volatile` 种子防 `/GL /LTCG` 折叠）。Hex 表改算术生成；
  Base32 表、公钥、产品前缀/名称、注册表根、MachineGuid、WMI 查询、路径、`integrity.dat`/`SIG`/报文头、
  `FPR=`/`ERA|`、中文错误文案全部不再以明文出现在二进制内（ASCII + UTF-16LE 双偏移扫描命中 0）。
- **构建参数**：三档（Debug/Release/Release-guard）统一 `/O2 /GL /MT /GS /guard:cf /LD /EHsc /GR- /utf-8`
  + `/LTCG /OPT:REF /OPT:ICF /DYNAMICBASE /HIGHENTROPYVA /NXCOMPAT /GUARD:CF`（去明文一致性），不产 pdb。

### `-ReleaseGuard` 加固档（`KX_RELEASE_GUARD` 宏，仅发布链使用）

- **反调试**：`IsDebuggerPresent` / `CheckRemoteDebuggerPresent` / `NtQueryInformationProcess`
  （`ProcessDebugPort=7` / `ProcessDebugObjectHandle=30` / `ProcessDebugFlags=31`） / `Dr0..Dr3` 硬件断点。
- **完整性签名链**：`integrity.dat`（首行 `RFIDPOSTPRO-INTEGRITY-V1`，每行 `<64位hex SHA256>  <文件名>`，
  末尾 `\nSIG <base64>`，ECDSA P-256 64 字节 `r|s` 覆盖其前全部字节；`..`/`:` 路径拒绝；至少 1 条有效条目；
  公钥 `kPubKeyB64`）。校验结果 5 分钟缓存（`300000ULL`）且失败不粘滞。
- **门禁接线**：`KxLicIsAllowed` / `KxLicCheckFeature` 先过 `GuardOk(false)`；`KxLicCheckFeature` 失败时
  `SoftFailDelay()`（30s 节流日志 + `Sleep(200..800ms)`）返回 `KXLIC_ERR_INTEGRITY`（-6）；
  `KxLicSelfCheck` 强制 `GuardOk(true)`；普通 Debug/Release 构建不含 guard（恒通过、无需 `integrity.dat`）。
- **特性校验语义**：`KxLicCheckFeature(featureId, nonce, outToken, cap)` 成功写 16 字节不透明令牌
  （`KxNative.CheckFeature` 公开封装见 `LicenseGate.CheckFeature`）；featureId 约定
  `1=启动采集 2=周期巡检 3=上报发送 4=导出记录 5=保存配置 6=诊断探针`。

### 库通用加固工具链（`Tools/`）

- **`Tools/build-native.ps1`**（新增，UTF-8 with BOM）：通用 native 构建脚本；
  `-Configuration Debug|Release`、`-ReleaseGuard`、`-OutDir`、`-Force`；互斥锁 `KaleidoscopeBuildNative`；
  缺省输出分档隔离 `native/KxSecurityNative/bin/<Configuration>`（plain）与 `bin/<Configuration>-guard`（guard），
  中间目录 `obj/obj-<variant>/`；源哈希 stamp 增量。
- **`Tools/IntegritySigner/`**（新增，net472 控制台）：`IntegritySigner.exe <unsigned> <keyFile> <sigOut>`，
  源码链接 `Kaleidoscope/Security/LicenseCodec.Full.cs` 与 `LicenseIssuerCore.cs`（私钥支持 `KXLSK2:` DPAPI 与旧裸 Base64），
  只做 ECDSA 签名（64 字节 `r|s`），退出码 2/3/4。
- **`Tools/make-integrity.ps1`**（新增，UTF-8 with BOM）：生成/校验 `integrity.dat`；
  生成模式 `-TargetDir -Files <名列表> -KeyFile <私钥>`（自动 `dotnet build` IntegritySigner，写 `integrity.dat`）；
  校验模式 `-Verify -TargetDir`（逐条比对哈希与签名）。
- **`Tools/harden-release.ps1`**（新增，UTF-8 with BOM）：宿主发布链统一入口；
  `-TargetDir <最终输出目录> -Files <受保护文件名> -KeyFile <私钥> [-Header] [-ForceNative] [-SkipLibraryCheck]`：
  ① 按需构建 guard native 并补入目标目录；② 扫描 guard native 明文常量（命中即失败）；
  ③ 断言 `Kaleidoscope.dll` 为库 Release 自动混淆版且无 `KX_DEV_LICENSE`；
  ④ 调 `make-integrity.ps1` 生成签名 `integrity.dat`；⑤ 立即 `-Verify` 复核。任何一项失败即非 0 退出。

### 宿主接入说明

- 宿主引用 `Kaleidoscope.dll` 即可，**无需再复制 native 源码或自写混淆/签名脚本**：
  普通 `dotnet build` 自动调 `Tools/build-native.ps1` 产 plain native 拷贝到宿主输出；
  发布链在最终混淆定稿目录上调用 `Tools/harden-release.ps1` 生成 `integrity.dat` 并附带 guard native。
- `integrity.dat` 必须基于**最终定稿的已混淆文件**生成，生成后不得再改受保护文件。
- `LicenseGate.CheckFeature(featureId)` 语义：Debug 兜底直接 true；native 未加载 false；否则 `SyncConfig()` +
  nonce（`Interlocked.Increment` ^ `TickCount<<32`）+ native 16 字节令牌校验 `== Ok`。

### 版本与验证

- `Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj` `<Version>2.10.12 → 2.11.0`。
- 验证：库 Debug MSBuild 构建 + 173 回归全 PASS（FAIL=0）；三档 native 全部编译通过（Debug/Release plain 272896 字节、
  guard 285184 字节）；敏感明文扫描 hits=0；新旧 native 行为对比一致（既有产品设备码/指纹/文案/状态逐字节一致，
  新增 `AGING-8FB153AB-2D9A5FBA-DA1F` 属预期）；guard 档 `KxLicSelfCheck` 实测：合法 `integrity.dat`=0、
  篡改 `Kaleidoscope.dll` 1 字节=-6、缺 `integrity.dat`=-6、篡改 `SIG`=-6、还原后均恢复 0；
  `harden-release.ps1` 端到端跑通（构建 guard → 扫描 → 库混淆指纹 → 补 DLL → 签名 `integrity.dat` → `-Verify` PASS）。

## V2.10.12（2026-12-23）Release 自动混淆落进库构建：`Kaleidoscope.Security` 内部实现与字符串隐藏

> 背景：此前授权层的代码混淆只在个别宿主（RFIDPostPro）的发布链里用 Obfuscar 附带混淆
> `Kaleidoscope.dll`，每个宿主各配一套且容易漏配（CureLine 的 ConfuserEx 配置就漏了
> `Kaleidoscope.dll`）。用户拍板：库自己的 Release 构建直接产出混淆版，宿主引用即得。

### 库内混淆链（新增 `Tools/` + `Kaleidoscope.csproj` 接入）

- **`Tools/obfuscate.xml`**（新增）：Obfuscar 配置模板（占位符
  `IN_PATH`/`OUT_PATH`/`LOG_FILE`/`FRAMEWORK_PATH`/`LIBS_PATH`/`BIN_PATH`/`MODULE_FILE`）。
  `KeepPublicApi=true` + `HidePrivateApi=true` + `RenameProperties/Events/Fields=true` +
  `HideStrings=true` + `SkipEnums=true` + `ReuseNames=false`；**只混淆 `Kaleidoscope.Security`
  命名空间**，其余 10 个命名空间全部 `SkipNamespace` 原样保留；**保留 public API 名**
  （宿主按名引用 `LicenseGate.*`/`LicenseCodec.*`/`LicenseBridges`，改名会断宿主编译），
  隐藏并重命名内部/私有类型与成员（如 `KxNative` → `A.a`）、加密字符串常量
  （`KxSecurityNative.dll`/注册表根/错误提示等不再明文出现在 IL 中）。
- **`Tools/obfuscate-release.ps1`**（新增，UTF-8 BOM）：由 `Kaleidoscope.csproj` 的
  `ObfuscateRelease` 目标（`AfterTargets="Build"`，仅 `Configuration=Release` 且非设计时构建）调用。
  从 `obj\Release\Kaleidoscope.dll` 取未混淆输入，在临时目录 stage 后交给 Obfuscar 2.2.50，
  校验通过才写 `bin\Release\Kaleidoscope.dll`（失败直接令构建失败且不污染 `bin`）。校验项：
  `KxSecurityNative.dll`（ASCII/UTF-16LE 双偏移）与 `KxNative` 消失、`LicenseGate`/
  `IsProductionAllowed` 保留、无 `KX_DEV_LICENSE`。工具缓存 `Tools\obfuscar\2.2.50\`
  （已 gitignore），缺失自动从 nuget.org 下载 `obfuscar.2.2.50.nupkg` 解压；离线可用
  `-ObfuscarExe` 指定现成工具。`obj\Release\obfuscate-release.stamp` 记录
  plain/模板/输出三项哈希实现幂等，增量构建跳过不刷 `bin` 时间戳；`-Force` 强制重混淆。
  本机 .NET Framework 4.7.2 引用程序集目录动态定位（`Reference Assemblies\...\v4.7.2`）。
- **`Kaleidoscope/Kaleidoscope.csproj`**：追加 `ObfuscateRelease` 目标；Release 下设置
  `CopyBuildOutputToOutputDirectory=false`（避免标准构建把 plain DLL 反复覆盖 bin 混淆版，
  既造成每次增量重复混淆又刷新 DLL 时间戳引发宿主重编译）；`RegisterReleaseObfuscatedOutput`
  目标（`BeforeTargets="_CleanGetCurrentAndPriorFileWrites"`）把 bin 混淆产物以绝对路径登记进
  `FileWrites`，保证 `Clean`/`Rebuild` 能正常清掉旧混淆产物、随后重新生成。
- **Debug 构建不混淆**：保留可读 IL/pdb 与 `#if DEBUG` 开发授权兜底；`Kaleidoscope.UI` 独立
  版本线不受影响。

### 宿主兼容与叠加

- CureLine 等宿主按 `bin\$(Configuration)\Kaleidoscope.dll` 引用：Debug 拿 plain 版、Release
  自动拿混淆版，编译期无需任何改动（public API 名保留）。
- 宿主若需隐藏 public API 名，仍可把 `Kaleidoscope.dll` 与宿主程序集放进同一批 Obfuscar 全量
  改名（如 RFIDPostPro 现有发布链），与库内混淆可叠加（本机已实测二次混淆 + 运行通过）。

### 版本与验证

- `Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj` `<Version>2.10.11 → 2.10.12`。
- `README.md` 快速开始与「软件授权」节补充 Release 自动混淆说明。
- 验证：库 Debug 构建 + 173 用例回归全 PASS；Release Rebuild/增量/Clean/plain 覆盖恢复
  四种场景验证通过；混淆产物真机加载 `KxSecurityNative.dll` 探针通过
  （`IsProductionAllowed=False`、`LastReason=授权记录文件缺失`、`TryGetFingerprint=True`）。

## V2.10.11（2026-12-23）授权产品表登记 AgingTestSystem（`0x4154` / `AGING-`）

> 背景：AgingTestSystem（老化测试）接入同一套 ECDsa 授权，签发工具需要识别 `AGING-` 前缀的
> 设备码并把产品 ID `0x4154` 写入激活码 payload；原产品表只登记了 4 个产品。

### 授权核心（`Security/`）

- **新增产品身份 `ProductAgingTestSystem = 0x4154`（ASCII 'A''T'）**：设备码前缀 `AGING-`、
  展示名 `AgingTestSystem`；`LicenseCodec.Full.cs` 的 `GetDeviceCodePrefix` / `GetProductName` /
  `TryParseDeviceCode` 三处同步；`LicenseCodec.cs`（主库薄封装）补同名常量。
- **原生核产品表同步**：`KxSecurityNative.dll` 的产品表由各宿主仓库维护（AgingTestSystem 已在
  `native/KxSecurityNative/src/kx_security.cpp` 登记同一产品身份），原生核与托管签发端保持一致。
- **签发工具文案**：`LicenseIssuerCore` 设备码格式错误提示补 `RFID-` / `AGING-`；
  `IssuerForm` 解析失败示例改为通用 `前缀-XXXXXXXX-XXXXXXXX-XXXX`。

### 版本

- `Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj` `<Version>2.10.10 → 2.10.11`。

## V2.10.10（2026-12-22）授权核下沉原生 DLL：`Kaleidoscope.Security` 改 P/Invoke 薄封装

> 背景：原 `LicenseGate` / `LicenseCodec` 的验签/指纹/状态机/水位全在托管 IL 里，反编译可读、
> 改一条 `IsProductionAllowed` 返回 true 即可绕授权。按 RFIDPostPro 加固方案（D3=A，主仓库落地）
> 把授权核搬到纯 native `KxSecurityNative.dll`（C++ x64，/MT，.def 序号 NONAME 导出）。

### 改动范围

- **`Kaleidoscope/Security/KxNative.cs`**（新增）：以 `LoadLibraryEx`（exe 同目录绝对路径）加载
  `KxSecurityNative.dll`，按 `.def` 序号 1..15 `GetProcAddress` 取委托并手动封送字符串/缓冲区；
  加载失败从严返回失败（不报异常放行）。
- **`Kaleidoscope/Security/LicenseGate.cs`**：改为薄封装（保留原 public API：状态属性、
  `HostProductId`/`StateIniPathOverride`/`RegRootOverride`/`BuiltOnOverride`、`Warmup`/`TryGetFingerprint`/
  `GetCpuSerialNumber`/`NewChallenge`/`CurrentChallenge`/`Refresh`/`IsProductionAllowed`/`StateText`/`TryActivate`/
  `ClearActivation`、Debug `DevTrialDays`/`EnvKeyDebugLicenseOff`），全部判定转发 native；
  新增 `CheckFeature(int featureId)` 多点校验入口（native 写 16 字节 HMAC 令牌）。
  Debug 开发自动授权兜底保留在 `#if DEBUG`（Release 编译期剥除）。
- **`Kaleidoscope/Security/KxNative.cs` + `LicenseCodec.cs`**：`LicenseCodec` 只保留产品常量与
  `GetDeviceCodePrefix`/`GetProductName`/`BuildDeviceCode` 转发（native 计算校验位）；Base32/payload/验签
  的托管实现移出主库，原完整源码重命名 `LicenseCodec.Full.cs`（仅 `Tools/LicenseIssuer` 与
  `tools/IntegritySigner` 源码链接）。
- **删除 `Kaleidoscope/Security/LicenseStateIni.cs`**：状态文件读写已在 native 内实现（同六条 ini 语义）。
- **`Kaleidoscope/Security/LicenseBridges.cs`**：移除公开 mock 放行开关 `IsMockLicensedProvider`/`IsMockLicensed`；
  仅保留 SQLite 水位桥签名（旧接口保留，native 核不消费；RFIDPostPro 未接入）。
- **`Kaleidoscope/Kaleidoscope.csproj` / `Kaleidoscope.Security/Kaleidoscope.Security.csproj`**：
  不再编译 `LicenseStateIni.cs`、`LicenseIssuerCore.cs`；`LicenseIssuerCore.cs` 只在签发工具链接（私钥不进主库）；
  `Kaleidoscope.Security.csproj` 同步移除这两项并加入 `KxNative.cs`。
- **`Tools/LicenseIssuer/LicenseIssuer.csproj`**：`LicenseCodec` 链接改为 `LicenseCodec.Full.cs`（签发打包不受影响）。
- **升级注意（破坏性）**：新版 `Kaleidoscope.dll` 需要同目录部署 x64 `KxSecurityNative.dll`；其他宿主
  （IrisVision 等）升级到 V2.10.10 时必须同步带 native DLL，否则 `LicenseGate` 加载失败按未激活锁定。
  本次只对 RFIDPostPro 做了发布链与实测验证（D3=A）。
- **验证**：RFIDPostPro `tests/LicenseNativeTests` 35 断言全过（指纹与旧 WMI 实现逐字节一致、挑战/设备码一致、
  五态状态机+回拨、激活全链路、产品隔离/防重放/过期）；`tests/RFIDPostPro.Tests` 244 通过 / 0 失败（混淆后同）；
  `Kaleidoscope.Security` 工程与 `LicenseIssuer` 工程可编译。

### 版本

- `Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj` `<Version>2.10.9 → 2.10.10`。

## V2.10.9（2026-12-19）WPF 新增 `KxSelectBox` / `KxSelectItem`：零主题键圆角下拉选择框

> 来源：RFIDPostPro 0.0.54 逐一目检全部 WPF 下拉框，展开态存在圆角发毛/外侧灰边
> （Popup 内 Border 直接挂投影且无留白，被 HWND 裁切）、条目贴边、系统默认蓝色高亮块、
> 缺焦点态与光标处理。宿主希望把下拉框沉淀成库控件，宿主只传配色、不再手抄模板。

### 改动范围

- **`Kaleidoscope.UI/WPF/Views/KxSelectBox.cs`**（新增，继承 `ComboBox`）：
  - 保留 `ItemsSource` / `SelectedItem` / `DisplayMemberPath` / `ItemTemplate` 等全部原生 API；
  - 依赖属性全部带浅色中性默认值（零主题键，仿 `KxDateTimePicker`）：
    `AccentBrush`（悬停/聚焦/展开边框）、`ArrowBrush`、`PanelBrush`（下拉卡片底）、
    `PopupShadow`（Popup 投影，传 `DropShadowEffect`）、`RowHoverBrush`、`SelectedBrush`、
    `SelectedForegroundBrush`、`CornerRadius`（默认 8）；输入框复用 `Background/Foreground/
    BorderBrush/BorderThickness/Padding`，默认样式 `MaxDropDownHeight=260`、`Cursor=Hand`、
    `FocusVisualStyle=null`；
  - `GetContainerForItemOverride` 返回 `KxSelectItem`，`PrepareContainerForItemOverride` 把
    `RowHoverBrush/SelectedBrush/SelectedForegroundBrush` 绑定给每个条目容器（不再落到系统默认模板）；
  - 下拉层用库控件 `KxShadowCard` 当 `Popup.Child`（独立投影层 + 自动阴影留白，避免投影被裁切与正文被位图化）；
    代码监听 `KxShadowCard.EffectiveShadowMargin` 并在模板/尺寸/展开前补偿
    `Popup.HorizontalOffset = -margin`、`VerticalOffset = 4 - margin`，同时按
    `ActualWidth - 卡片内边距 - 边框` 设 `ScrollViewer.MinWidth` 保证下拉至少与输入框同宽
    （仅 `KxShadowCard.CardWidth = NaN` 自适应时）。
- **`Kaleidoscope.UI/WPF/Views/KxSelectItem.cs`**（新增，继承 `ComboBoxItem`）：
  - 新增 `RowHoverBrush` / `SelectedBrush` / `SelectedForegroundBrush` 三个依赖属性（浅色中性默认值）；
  - 重设 `DefaultStyleKey`，默认样式圆角 7、`Margin=3,1`、`Padding=11,8`、`FontSize=13`。
- **`Kaleidoscope.UI/WPF/Themes/Generic.xaml`**（追加两个默认样式）：
  - `KxSelectBox`：圆角输入框 + `ContentPresenter` 绑定 `SelectionBoxItem` 四件套
    （`SelectionBoxItemTemplate` / `ItemTemplateSelector` / `SelectionBoxItemStringFormat`）+
    `TextElement.Foreground` 继承；箭头改为 `Path` 矢量三角（`Fill=ArrowBrush`）；
    悬停/键盘聚焦/展开用 `AccentBrush` 描边层（静态触发器，不在 Setter 里写 `TemplateBinding`）；
    `IsEnabled=False` 整体 0.55；Popup 内 `KxShadowCard`（`Padding=4`）包 `ScrollViewer` + `ItemsPresenter`；
  - `KxSelectItem`：透明底 + 圆角 7 条目；`IsHighlighted` → `RowHoverBrush`，
    `IsSelected` 在后 → `SelectedBrush` + `SelectedForegroundBrush`（拖动/键盘高亮不盖过选中态）。
- **`agent-index/overrides.json`**：新增 `KxSelectBox` 与 `KxSelectItem` 条目（别名：圆角下拉、
  圆角下拉框、下拉选择、下拉框、组合框、select、combobox、零主题键下拉等；`not_for`：可编辑
  输入下拉 / 日期时间选择用 `KxDateTimePicker`），并补 `KxBackdrop` 的别名与意图（原缺中文别名），
  中文别名覆盖 66/66。
- **文档 / 索引 / 画廊**：`Kaleidoscope.UI/README.md`（控件类数量 66、画廊张数与索引版本）、
  `WPF/README.md`（场景表 + 内容清单 + 逐件细节）、`WPF/AGENT_UI_GUIDE.md`（决策树 + 控件表）
  补充 `KxSelectBox`；`GALLERY.md` 新增「14. 圆角下拉」节，`tools/KxGallery` 新增 `SelectBox`
  分组生成 `docs/gallery/14-select.png`；`kx_ui_index.py --build/--check` 全 PASS（0 FAIL / 0 WARN）。

### 兼容性

- 纯新增控件，不改既有控件与样式键；宿主接法：
  `<Style TargetType="{x:Type ui:KxSelectBox}" BasedOn="{StaticResource {x:Type ui:KxSelectBox}}">`
  覆盖配色 DP 即可，也可直接实例上设属性；
- 非可编辑下拉（与项目全部场景一致），不支持 `IsEditable=true` 的文本框通道。

### 验证

- `dotnet build Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj -f net472` 0 error；
- `tools/KxGallery` 构建并重跑：新增 `docs/gallery/14-select.png`（旧图无变化）；
- 宿主 RFIDPostPro 全部 WPF 下拉框切换到 `ui:KxSelectBox`（12 处），`dotnet build` 0 error；
- UiShot 离屏全页 + agent-desktop 真机截图目检：深/浅主题、展开态、输入框高度 28/30/32/34/40、
  `DisplayMemberPath` 与 `ItemTemplate` 两种写法、空态/长文案截断；含 `kx_ui_audit.py src --strict`、
  `kx_ui_index.py --build/--check` 全 PASS。

## V2.10.8（2026-12-18）`KxRoundedClip` 新增 `ContentClip`：卡片 Border 自动裁剪子内容（按圆角−边框−内边距算半径）

> 来源：RFIDPostPro 卡片圆角被卡头/表头/底栏的方角背景盖掉（“卡片圆角残缺”）。
> 上一轮宿主逐卡片给直接子元素挂 `KxRoundedClip.Radius="12"` 补救——半径手算、
> 每张卡片都要改、还容易挂到 Border 自身把 1px 边框圆弧裁掉。宿主希望沉淀进库，
> 不要再靠每个地方手写数字。

### 改动范围

- **`Kaleidoscope.UI/WPF/Views/KxRoundedClip.cs`**：
  - 新增附加属性 `ContentClip`（bool，默认 false，V2.10.8）：挂在带 `CornerRadius` 的
    `Border` 上，自动给 `Border.Child` 挂内缘圆角裁剪（等价于在 Child 上挂 `Radius`）。
  - 内缘半径自动计算：`CornerRadius − BorderThickness − Padding`（按四角各算、取最小值，
    ≤0 不裁）。贴边卡片（CornerRadius=13 / Border=1 / Padding=0）自动得到 12；
    带内边距的卡片内容离外弧已够远，自动不裁，不会误裁卡片内部内容。
  - 自动同步：订阅 Border 的 `Loaded` / `SizeChanged` / `LayoutUpdated` 与
    `CornerRadius`/`BorderThickness`/`Padding` 三个 DP 变更（`DependencyPropertyDescriptor`），
    切主题换圆角、换样式、Child 被换掉都会重新计算；Child 替换靠 `LayoutUpdated` 引用比较
    兜底（Border.Child 不是 DP、无变更事件）；关闭或换 Child 时先给旧 Child `SetRadius(0)` 摘裁。
  - 原 `Radius` 附加属性行为不变；`ContentClip` 只对 Border 生效，挂到其它类型静默忽略；
    会接管 Child 的 Clip（Child 若另有裁剪请套一层容器）。
- **`agent-index/overrides.json`**：`KxRoundedClip` 别名补“自动裁剪子内容 / 卡片圆角残缺 /
  内缘圆角”，intent 更新为优先 ContentClip；`kx_ui_index.py --build` 重建索引、
  `--check` 全绿。
- **文档同步**：`WPF/README.md`、`WPF/AGENT_UI_GUIDE.md`（决策树 / 控件表 / §4.7 / §4.14）、
  `GALLERY.md` 改为推荐 `ContentClip` 用法，保留 `Radius` 作为单元素手动裁剪。

### 兼容性

- `ContentClip` 默认 false，现有卡片行为零变化；`Radius` 用法照旧。
- `ContentClip` 推荐的卡片写法：`<Border CornerRadius="13" BorderThickness="1" Padding="0"
  ui:KxRoundedClip.ContentClip="True">`；宿主可放进卡片样式 Setter 里一次生效。
- 圆角四角不一致时按四角最小半径统一裁（`RectangleGeometry` 只支持统一半径）。

### 验证

- `dotnet build Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj -f net472` 0 error；
- `python Kaleidoscope.UI/WPF/tools/kx_ui_index.py --check` 全 PASS；
- 宿主 RFIDPostPro：`AppCard` 样式加 `ContentClip=True` Setter，14 处卡片（其中 12 处本轮
  改套 `AppCardPad0`，2 处原本已用该样式）移除逐子元素 `Radius="12"`，`dotnet build` 0 error
  + UiShot 浅/深色全页截图目检通过。

## V2.10.7（2026-12-16）窗口圆角策略升级：Win11 走 DWM 原生抗锯齿圆角，Win10 分层 AA / Region 回退双轨

> 来源：AIris 主窗（Win10 19044，100% DPI）还原态四角圆角有明显像素阶梯——非分层窗口
> 只能 `CreateRoundRectRgn + SetWindowRgn` 做 1bit 硬裁剪，16px 圆角在深色桌面上肉眼可见
> 毛刺。库此前只有 Region 一种实现，且没有把"Win10 非分层圆角必毛刺"写进契约，
> 宿主无从判断该关分层还是该换方案。

### 改动范围

- **`Kaleidoscope.UI/WPF/Views/KxShellInterop.cs`**：
  - 新增 `SupportsDwmRoundedCorners`（仅认 build ≥ 22000，Win10 19044/19045 与 Win11 都是
    NT 10.0，MajorVersion 判断会误判）；
  - 新增 `TrySetDwmRoundedCorners(window, round)`：`DwmSetWindowAttribute` +
    `DWMWA_WINDOW_CORNER_PREFERENCE`（ROUND / DONOTROUND），失败静默返回 false
    （Win10 / 句柄未建 / DWM 降级），绝不抛异常；新增 `dwmapi.dll` P-Invoke 一份。
- **`Kaleidoscope.UI/WPF/Views/ChromeBorderlessWindow.cs`**：
  - 非分层分支改为两轨：Win11 → `ApplyDwmCorners`（Loaded/StateChanged，还原 ROUND /
    最大化 DONOTROUND），**不再挂 SetWindowRgn**（Region 会覆盖系统抗锯齿边缘重新切出阶梯）；
    Win10 → 原 `ApplyWindowRegion`（Loaded/SizeChanged/StateChanged/DpiChanged 四入口）不变。
  - 类头 `UseLayeredWindow` 注释重写：明确 Win10 非分层圆角必然毛刺是 Win32 硬限制、
    追求平滑必须分层（AA 由 WPF 合成器画），并给出取舍口径，避免宿主再靠改小半径"柔化"。
- **`Kaleidoscope.UI/WPF/Views/ChromeDialogWindow.cs`**：非分层分支同口径两轨（Win11 DWM
  ROUND/DONOTROUND 联动 StateChanged；Win10 保留 Region 回退），新增 `_useDwmCorners` 字段；
  `ApplyRoundWindowRegion` 头注释标注"仅 Win10 回退路径"。
- **`Kaleidoscope.UI/WPF/AGENT_UI_GUIDE.md`**：窗口/弹窗决策树补圆角策略一行。
- **版本与索引同步**：`Kaleidoscope.UI.csproj` `<Version>` 升 2.10.7、`GALLERY.md`
  版本行同步；`kx_ui_index.py --build` 重建 agent-index（UI_INDEX / ui-index.json /
  ChromeDialogWindow 卡片随类注释更新）。

### 兼容性

- 分层窗口（`UseLayeredWindow=true`，库缺省）行为零变化——圆角本来就由 WPF 合成器抗锯齿；
- Win11 非分层窗口：由 1bit Region 圆角变为系统 DWM 圆角（更平滑、带系统阴影），
  最大化时置 DONOTROUND 保持贴边直角；
- Win10 非分层窗口：行为与旧版完全一致（Region 回退），只是文档明确了毛刺限制。

### 验证

- `dotnet build Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj -f net472` 0 error；
- AIris（Win10 19044）主窗改分层后真实屏幕截图四角像素连续渐变无阶梯；非分层分支在
  Win11 实机未测（本机为 Win10，DWM 分支按 API 契约与 build 号分流，待 Win11 宿主验证）。

## V2.10.6（2026-12-15）新增 `KxShadowCard`：圆角 + 独立投影层的通用卡片容器（Popup / 页面 / 弹窗共用）

> 来源：RFIDPostPro 0.0.35 修「设置与工具」菜单圆角时，必须在 Popup 里手写
> `Grid Margin=36` 留白 + 独立空 `Border` 投影层 + 内容卡三层结构。根因是 WPF 的
> `DropShadowEffect` 会超出元素矩形，而 Popup 是独立 HWND，窗口尺寸等于 Child 期望尺寸，
> 直接挂 Effect 会被矩形硬裁（圆角外侧出现直角灰边）；Effect 挂载层还会把正文位图化发虚。
> 这是所有 WPF 宿主都会撞上的通用坑，故把三层结构收成库控件。

### 改动范围

- **新增 `Kaleidoscope.UI/WPF/Views/KxShadowCard.cs`**（`ContentControl` 子类）：
  - `CornerRadius`（默认 13，投影层与内容卡共用）；`Shadow`（`DropShadowEffect`，只作用于独立投影层）；
  - `ShadowMargin`：默认 `NaN`＝按 `Shadow.BlurRadius` / `ShadowDepth` 自动算
    `ceil(max(BlurRadius, ShadowDepth + 2))`，换主题投影大小变化不用改数字；显式给值可锁定像素；
  - `CardWidth` / `CardHeight`：固定卡片本体尺寸（不含留白），`NaN`＝随内容自适应；
  - 只读 `EffectiveShadowMargin` 供模板使用。
- **`Kaleidoscope.UI/WPF/Themes/Generic.xaml`**：新增 `KxShadowCard` 隐式默认样式
  （`Brush.Shell.Panel2Bg` / `Brush.Shell.Border` / `Fx.WinShadow` 缺省，方案 E 等自有键板宿主
  显式注入 `Background` / `BorderBrush` / `Shadow` 即可）。
- 控件类头注释写清三层结构、自动留白公式与"Popup 偏移不要盲减留白"的纪律。

### 兼容性

- 纯新增控件，不影响既有控件与宿主；默认样式键走库键板，自有键板宿主缺键时静默无投影属正常退化。

### 验证

- `dotnet build Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj -f net472` 0 error；
- RFIDPostPro 0.0.36：`SettingsPopup` 改用 `KxShadowCard` 后浅/深色真机截图四角无直角灰边、正文清晰。

## V2.10.5（2026-12-15）KxLiquidGlassBar 新增 `PillCornerRadius`：只画胶囊时也能保住按钮自身的圆角

> 来源：RFIDPostPro 0.0.34 要求"三个导航项的静态样式一个字不动，只把切换动效换成
> 液态玻璃"。做法是复用 `KxLiquidGlassBar` 但把玻璃填充 / 亮边 / 外圈 / 柔影全部留空
> （库纪律：空刷子＝不画对应层），只留选中胶囊。问题：胶囊圆角固定 `h/2`，40px 高的
> 导航项会从原来的 10px 圆角矩形变成半圆胶囊——静态形状变了，就不叫"只加动效"。
> 宿主侧无法绕开（圆角是绘制代码里的常量），故把能力收进库。

### 改动范围

- **`Kaleidoscope.UI/WPF/Views/KxLiquidGlassBar.cs`**：
  - 新增依赖属性 `PillCornerRadius`（double，默认 `NaN`＝按高度自动半圆，保持既有宿主行为零变化）；
  - `DrawPill` 改用该属性：`NaN`/≤0 走 `h/2`，否则 `min(PillCornerRadius × scale, h/2)`；
    抬升缩放时圆角同步放大，避免"放大后变方"；
  - 属性变更只重画（不触发布局）。
- 类头注释补该属性用途与"tab 选中底色"场景。

### 兼容性

- 默认值 `NaN` 与原行为完全一致；不设该属性的宿主不受影响；
- 公开 API 只增不改。

### 验证

- `dotnet build Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj` 0 error；
- RFIDPostPro 0.0.34 实拍：选中底色与旧样式同为 10px 圆角、同色同尺寸，切换时胶囊滑动。

## V2.10.4（2026-12-15）KxNavButton 自定义内容（StackPanel / Grid）的选中、悬停配色修复

> 来源：RFIDPostPro 0.0.34 顶栏导航换成 `KxLiquidGlassBar + KxNavButton`（图标 + 文字用
> StackPanel 包着），实拍发现选中项文字仍是常态灰、字重也没变。诊断结果：`IsActive=true`、
> `ActiveForeground=#FFFF0000`，ContentPresenter 的 `TextElement.Foreground` 确实挂着
> BindingExpression，但内容里 TextBlock 的 Foreground 仍是宿主设置的 Muted。
> 根因：ContentPresenter 的 TextElement 属性只对**它自己生成的字符串文本**生效；Content
> 换成任意 FrameworkElement 后，内容的逻辑父级是按钮而不是 ContentPresenter，文本继承
> 落到了 `Button.Foreground` 上——这是库控件的真实缺陷，不是宿主用法问题。

### 改动范围

- **`Kaleidoscope.UI/WPF/Views/KxNavButton.cs`**：
  - `BindContentForeground` → `ApplyContentTextStyle`：自定义内容（FrameworkElement）把
    前景绑定与字重写到**内容根元素**上（子 TextBlock 才能继承）；字符串 / 空内容仍写
    `ContentPresenter`（它内部生成的 TextBlock 不在外部逻辑树里）。
  - 新增 `OnContentChanged` 重写：运行时换内容后补套一次当前状态，避免新内容停在常态色。
  - 类头纪律补一条：自定义内容也支持，但内容里的 TextBlock 仍**不要**显式设 Foreground
    （本地值会覆盖继承值——这正是"角标故意不跟随"的正确用法）。

### 兼容性

- 字符串内容的行为与之前完全一致（仍写 ContentPresenter）；
- 自定义内容从"颜色永远不跟随"变为"跟随选中 / 悬停 / 常态"，对已有宿主是修复不是破坏；
- 公开 API 与依赖属性零变化。

### 验证

- `dotnet build Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj` 0 error；
- RFIDPostPro 0.0.34 顶栏实拍：选中项文字变紫、未选中保持灰（见宿主 CHANGELOG）。

## V1.14.5（2026-12-15）渐变背景上的图标按钮垫底收进库：`IKxBackdropProvider` 自动发现 + `KxTitleBar` 自带实现 + `HostArea` 恒透明

> 来源：IrisVision V3.0.6 把自绘标题栏改成垂直渐变后，右上角【登录】【设置】两个
> `KxIconButton` 背后各出现一块"色差方板"——按钮矩形是纯色、四周是渐变，一眼就能看出边界。
> 根因不在宿主配色：`KxIconButton.OnPaint` 第 1 步必须先把整块矩形垫掉（否则圆边抗锯齿会
> 混入双缓冲位图的未初始化像素，端头一圈脏色），而旧实现垫的是"父容器第一个**不透明纯色**"
> ——`KxThemeTokens.ResolveOpaqueBackColor` 只能取到父控件的 `BackColor`，在渐变/图片背景上
> 必然与周边不一致。
>
> 宿主侧试过三条路：① `HostArea.BackColor = Transparent` 只让按钮间隙透出渐变，按钮自身覆盖区
> 仍被垫成纯色；② 给按钮套 `Region` 只能裁形状、不能换色，且 1px 抗锯齿会变硬边、hover 柔光/
> 涟漪被一并裁掉；③ 宿主手工接 `PadPainter` 能修好，但**每个宿主、每个按钮都要接一遍**，
> 且"平移方向写反 = 整块纯黑"这个坑要每个接入方各踩一次。
> **定稿：能力收进库**——容器声明"我能重画自己某块背景"，自绘控件自动沿父链找到它。
> 其它项目用 `KxTitleBar` + `KxIconButton` 时**零配置**就正确，不再需要 `PadPainter`。

### 改动范围

- **新增 `Kaleidoscope.UI/WinForms/KxBackdropProvider.cs`**：
  - `public interface IKxBackdropProvider { void PaintBackdropBehind(Graphics? g, Control? target); }`
    ——容器承诺"能在 `target` 的局部坐标系里画出它所在位置的背景"。
  - `public static class KxBackdrop { static IKxBackdropProvider? FindProvider(Control? source); }`
    ——从 `source.Parent` 起沿父链找最近的实现者（32 层防环），找不到返回 null。
  - **为什么做成接口**：将来别处把图标按钮放在渐变 Panel / 图片顶栏 / 卡片上，那些容器各自
    实现一次即可，按钮侧永不改动。库内**不写** `if (parent is KxTitleBar)` 这类硬编码。
- **`Kaleidoscope.UI/WinForms/KxIconButton.cs`**：垫底改**三级优先级**（从最具体到最兜底）：
  1. 宿主显式 `PadPainter`（保留，向后兼容；能画图片/任意背景）；
  2. **自动**：`KxBackdrop.FindProvider(this)` 命中容器 → 让它重画本控件位置（**新增，默认路径**）；
  3. `ResolveOpaqueBackColor` 纯色填充（纯色窗体/面板的老行为）。
  任一级抛异常就地吞掉并继续下一级（画坏垫底不能拖垮整个按钮）。
  `parentBg`（父容器底色）的计算仍在三级之前：第 7 步"状态圆点外环"用它做隔离，不属于垫底。
- **`Kaleidoscope.UI/WinForms/KxTitleBar.cs`**：
  - 实现 `IKxBackdropProvider`：新增 `PaintBackdropBehind`，内部用
    `KxBackdrop.ComputeOrigin(target, this)` **沿父链累加 `Left/Top`** 求子控件在本控件里的位置，
    `TranslateTransform(-origin)` 后调 `PaintGradientSlice`，`finally` 里 Restore。
    **不要改回 `PointToScreen`**——它依赖窗口句柄，控件未显示时返回伪值（离屏探针实测恒 `(0,0)`，
    整组断言误报 FAIL）；程序只在 target 不在本控件子树时才退回屏幕坐标换算。
    `AutoScroll` 本就靠移动子控件实现，累加在滚动容器里同样正确。
  - `PaintGradientSlice` 保持公开（`OnPaint` 与垫底共用同一份渐变算法，**渐变单源**）。
  - `EnsureHostArea`：`BackColor` 由"渐变尾色"改为 **恒 `Color.Transparent`**，并挂 `Paint`
    兜底切片（透明背景万一不生效时补上，不会露 DIB 脏像素）。
  - `SyncBackColorToGradientTail`：不再把 HostArea 同步成纯色，只在其被外部改脏时拨回透明。
  - **两者都必须是"透明"而不是"同色"**：WinForms 的 `Transparent` 是父控件背景**色**模拟 →
    不读父自绘内容，渐变上任何纯色都是方板；`Color.Transparent` 才会走
    `Control.PaintTransparentBackground` → 向父控件发 `WM_PRINTCLIENT` → 父自绘那一段。
- **`Kaleidoscope.UI/WinForms/Kaleidoscope.UI.WinForms.csproj`**：`<Version>` 1.13.1 → 1.13.2。

### 坐标系（改实现前必读，写反一次整块纯黑）

`PaintBackdropBehind` 收到的 `Graphics` 是**子控件局部坐标系**，裁剪区只有 `(0,0,宽,高)`。
要把"容器坐标系下子控件所在矩形"画回来，必须：

```csharp
// ComputeOrigin = 沿父链累加 Left/Top（不含 target 自身）；不用 PointToScreen
Point origin = KxBackdrop.ComputeOrigin(target, this);
GraphicsState state = g.Save();
g.TranslateTransform(-origin.X, -origin.Y);          // 世界坐标 = 容器坐标
PaintGradientSlice(g, new Rectangle(origin.X, origin.Y, target.Width, target.Height));
g.Restore(state);
```

**原点一律走父链累加，不要用 `PointToScreen`**：后者依赖窗口句柄，控件未显示/句柄未创建时
返回伪值（IrisVision 离屏探针实测：HostArea 里的按钮在无句柄时 `PointToScreen` 给出 `(8,31)`，
换算到标题栏恒为 `(0,0)`，垫底整块画错位置）。`AutoScroll` 本就是靠移动子控件实现滚动，
累加同样正确，且与句柄无关、可离线验证。

写反（`+origin` 平移 + 画 `(0,0,w,h)`）会把内容画到设备坐标 `origin` 处，整块落在裁剪区外
——一个像素都不画，双缓冲未初始化内容就是**纯黑按钮**（IrisVision 实拍坐实，排查花了一轮）。
宿主自己写 `PadPainter` 时同一条规矩。

### 验证

- IrisVision V3.0.6 真实屏幕截图（2560×1400，浅色 / 深色各一张），在同一 `y` 上采样
  `左外侧 | 左按钮内 | 按钮间隙 | 右按钮内 | 右外侧` 五点，逐行 `maxdiff = 0`
  （浅色 `252,253,254 → 236,242,249`、深色 `54,54,57 → 38,38,40`）；按钮内竖直方向跟随渐变
  逐级变化（深色 y=8..44：53 → 50 → 48 → 46 → 44 → 40 → 38），按钮区域与标题栏完全连续，
  无色差方板、无黑块；图标/hover 柔光/涟漪/光弧照常（垫底在它们之前绘制）。
- **宿主零配置**：IrisVision 已删除 `PadPainter` 赋值、HostArea 透明守卫、自绘切片三处手工接线，
  只保留渐变配色，实测浅/深两主题仍全绿。
- **离屏回归（不依赖桌面会话）**：IrisVision TestRunner ㊱ 组 39 条全绿——断言 `KxTitleBar`
  实现 `IKxBackdropProvider`、`KxBackdrop.FindProvider` 跨 `HostArea` 找到标题栏、
  `HostArea.BackColor.A == 0`、**不设 `PadPainter`** 的离屏 `OnPaint` 圆外像素等于该位置渐变且
  带方向性（证明父链累加坐标在无句柄时也正确），并锁死宿主源码不再出现 `PadPainter =` 接线。
- 不放在 `KxTitleBar` 上的 `KxIconButton`（其它窗体、工具栏）自动走第 ③ 级，零行为变化。

## V1.14.4（2026-12-15）LogHelper 写入策略定稿：每次"打开-追写-关闭" + UTF-8 with BOM

> 来源：IrisVision 现场反馈两件事——① 桌面上的 `运行日志_*.log` 用记事本 / Windows PowerShell 5.1
> 打开全是乱码；② 软件运行期间想打开日志看，提示文件被占用。
> 排查结论：① 文件实测是严格 UTF-8 **无 BOM**，文件本身没错，是读取端按 ANSI(GBK) 解释；
> ② 旧实现的常驻 `StreamWriter` 一直持有写句柄，而 Windows 文件共享是**双向**判定——读方
> （记事本 / `File.ReadAllLines`）通常只声明 `FileShare.Read`，不允许"别人正在写"，所以打不开。
> 定案：写入端加 BOM（一次修好所有读取端）+ 每条日志写完即关（把"随时可读"做到位）。

### 改动范围

- **`Kaleidoscope/Utils/LogHelper.cs`（由 `Kaleidoscope.Core` 以 `<Compile Link>` 链接编译，
  源码只有一份）**：
  - 删除常驻 `_writer` / `_writerDate` / `AutoFlush` 与按天滚动的旧逻辑；
  - `Write` 改为每次 `new FileStream(path, FileMode.Append, FileAccess.Write,
    FileShare.ReadWrite | FileShare.Delete)` + `new StreamWriter(fs, LogEncoding)`，
    `using` 结尾自动 Flush + 关闭，写完立刻释放句柄；
  - 编码常量 `LogEncoding = new UTF8Encoding(true)`：新文件位置 0 时写入 BOM；
    追加到已存在的当天文件时位置在末尾，**不会在文件中间插 BOM**；
  - 类头注释重写：把"为什么推翻常驻流""为什么加 BOM"的现场依据写进代码，
    避免以后有人为了省一次 Open/Close 又改回常驻流。
- **API 零变化**：`Info/Warn/Error/Error(string,Exception)` 与 `LogAction` 自定义出口
  全部保留，宿主调用点一行未改。

### 兼容性

- 编码从"UTF-8 无 BOM"变为"UTF-8 with BOM"：C# 的 `ReadAllLines(..., Encoding.UTF8)`、
  PowerShell `Get-Content -Encoding UTF8`、VS Code 均照常读取（BOM 被自动跳过）；
  依赖"首字节即内容"的二进制式解析若存在需自行跳过 BOM——本库与已知宿主都没有这种用法。
- 性能：日志量约每分钟几行到几十行，每条多一次 Open/Close 是微秒级开销；
  换来"软件开着也能随时打开日志"，现场排障价值远大于这点开销。

### 验证

- IrisVision（Debug 构建）真实启动 14 秒后检查当天日志：`SIZE=3266 BOM=True LINES=25`；
- **运行中**执行 `[IO.File]::ReadAllLines(path, UTF8)` 成功，无共享冲突
  （旧常驻流版本同样条件必抛 IOException，即使当天文件 0 字节）；
- 宿主侧新增 `TestRunner.TestLogAndDisplaySeq` 覆盖：BOM 存在 / 写完立即读回 / 内容命中 /
  `LogAction` 接管能力仍可用。

## V1.14.3 / V2.10.3（2026-12-14）控件画廊 GALLERY.md + 两个离屏截图工具（文档与工具链，无二进制变化）

> 来源：库已有 62 个控件、9 个宿主在用，但**没有任何一张图**——新宿主/新同事/Agent 只能读
> 表格描述去想象"胶囊状态标签"和"药丸状态标签"差在哪。README 里最该被看的东西是"长什么样"，
> 却是唯一缺失的东西。

### 改动范围

- **新增 `Kaleidoscope.UI/GALLERY.md`**：17 张实拍图的画廊页（弹窗、按钮、状态、输入、卡片、表格、
  标签体系、页签、图标按钮、导航、环形图、日期时间、取像舞台、胶囊、WinForms 三张），
  每张图配"件 / 一句话 / 什么时候用"三列表；末尾单列「没上图的件及原因」，不假装全覆盖。
- **新增 `Kaleidoscope.UI/tools/KxGallery`**（WPF，net472）：离屏渲染生成 WPF 图。
  12 组用 `Measure/Arrange + RenderTargetBitmap`（不开窗、不抢焦点）；弹窗组真 Show 一次
  （标题条在 Window 模板里，Content 里没有），用 `VisualBrush` 先铺画布色，避免分层窗的
  透明阴影留白在 GitHub 深色主题下变成黑框。
- **新增 `Kaleidoscope.UI/tools/KxGalleryWin`**（WinForms，net472）：真窗体 + `PrintWindow` 抓图。
  **不用 `DrawToBitmap`**：它按 `Controls` 索引顺序画，`KxGroupCard` 跨在卡片边框上的标题胶囊
  会被卡片盖住（实测三次都切掉半截）；`PrintWindow` 走 DWM 合成，Z 序正确。
  窗体也不能移出屏幕（-20000 时 PrintWindow 返回纯黑图）。
- **新增 `Kaleidoscope.UI/docs/gallery/*.png`**（17 张，2× 像素，共约 660 KB）。
- **`Kaleidoscope.UI/README.md` 重写为总入口**：一行定位 + 三个数字 + "我要做什么 → 去哪"导航表
  + 两张预览图 + 30 秒接入（WPF/WinForms 各一段）+ 画廊怎么生成 + 改库后要做什么。
- **`WPF/README.md` 重排**：场景索引提到第一节（宿主最需要它）；原来一张表里塞几百字的
  「内容清单」拆成"短表 + 逐件细节"（GitHub 上终于可读）；新增 `KxDateTimePicker`/`KxCapsuleBorder`/
  `KxFrameSurface` 等后来新增件的条目；下沉纪律补一条"改完外观要重跑画廊"。

### 兼容性

- 纯文档 + 工具链：不改任何控件/样式键的 API 与视觉，不产生二进制差异，宿主引用方式不变。
- 两个工具工程在 `Kaleidoscope.UI/tools/`（**不在任何工程的源码 glob 内**，不会被宿主或库编译）；
  `bin/obj` 已被根 `.gitignore` 的 `bin/`/`obj/` 规则忽略。

## V1.14.2 / V2.10.2（2026-12-14）控件语义索引 agent-index（工具链，无二进制变化）

> 来源：库已沉淀 62 个控件类 + 75 个可复用样式键，9 个宿主在复用；但库内标识符是英文
> （`KxStatusDot` / `BrandGridHeader`），宿主需求是中文（"状态灯""表格列头"），中间缺一张别名表。
> 实际后果：Agent 要么通读 532 行 `AGENT_UI_GUIDE.md`，要么多轮 grep 英文名，且分不清
> "库里有"与"库里没有"（把 `KxChip` 当成任意标签、把 `KxLangButton` 当成"控件"）。
> 每次新项目/新页面都要重新付一遍这个成本。

### 改动范围

- **新增 `WPF/tools/kx_ui_index.py`**（零第三方依赖）：`--build` 生成索引、`--find` 中文需求检索、
  `--check` 防腐烂门禁（别名覆盖 / overrides 悬空条目 / 源码路径失效 / 注释命名空间过时）。
  控件与样式键清单直接复用 `kx_ui_audit.collect_library_classes/styles`，不另写解析器。
- **新增 `agent-index/`**（生成物入库，Agent 可直接读，不必先跑脚本）：
  `UI_INDEX.md`（199 行单页速查，含中文别名）、`ui-index.json`（机器数据）、
  `cards/wpf|winforms/*.md`（62 张详情卡，含最小用法与"不要用于"）、
  `overrides.json`（**唯一手工文件**：中文别名 + 一句话意图 + 否定项）。
- **`WPF/tools/kx_ui_audit.py`**：`collect_library_classes()` 增补 `line` 字段（索引定位用，
  `--list-controls` 输出不变）；末尾提示改指向语义索引。
- **`WPF/AGENT_UI_GUIDE.md`**：顶部加"先跑 `--find`"入口与索引维护说明。
- **说明路标同步**：`Kaleidoscope.UI/README.md`（新增「Agent 语义索引」小节）、
  `WPF/README.md` 与 `WinForms/README.md`（顶部加检索入口）、仓库根 `README.md`
  （宿主接入必读节加一条命令）；`AGENTS.md` 顶部注明"本文件是 HJVision 指南、随子模块带入，
  不是库自身约定"（消除在库内改动时的误导）。
- **`WPF/Views/KxDonutChart.cs`**：注释里的 `clr-namespace` 由 `Kaleidoscope.UI.Controls`
  更正为 `Kaleidoscope.UI.Views`（`--check` 扫出来的过时注释，照抄会编译失败）。

### 兼容性

- 纯增量工具链：不改任何控件/样式键的 API 与视觉，不产生二进制差异，宿主引用方式不变。
- 宿主侧只需在 `AGENTS.md` 加一条"UI 开工第 0 步：先查索引"（RFIDPostPro / HJVision 已加）。
- 版本号随下一次功能发布统一推进；本节只记录工具链落地。

## V1.14.1（2026-12-14）设置按钮齿轮改为字体字形（MDL2 E713）+ 悬停/点击动效连续化（双栈）

> 来源：RFIDPostPro 宿主把顶栏设置按钮换成 `KxSettingsButton` 后，用户连续两轮反馈：
> ① 线性齿轮（无论"外圈短齿"还是"闭式轮廓"）在深色主题下都与旁边的
> `KxThemeSwitchButton` 太阳形态相近，分不清哪个是设置；② 换成字体 ⚙（U+2699，
> Segoe UI Symbol）后仍不满意——齿细、环薄，32px 下还是像太阳；最后用户给了一张
> **Windows 系统设置齿轮**的样式图，明确要求"用这个样式"。
> 结论：设置按钮字形定稿为 **`Segoe MDL2 Assets` 的 U+E713**（Windows 设置同款：
> 粗环 + 8 枚宽方齿 + 中心点），32px 壳 + 16px 字；并给图标族补一条"字体字形"绘制通道；
> 动效保留点击 Spin 一圈 + 悬停预转一齿距（45°），两条通道共用同一角度基准，交接不跳。
> （定稿前还试过按字形比例矢量复刻实心齿轮与 U+2699 两版，均被否决，相关代码已全部撤除。）

### 改动范围

- **公共库 `Shared/KxIconButtonCore.cs`（字形单一事实来源）**：
  - 新增 `SettingsGlyphChar`（`"\uE713"`）/ `SettingsGlyphFontFamily`
    （`"Segoe MDL2 Assets"`）/ `SettingsGlyphFontSize`（16）三个常量，两栈
    `KxSettingsButton` 都从这里取值，不再各写一份字形/字体/字号；
  - 新增 `HoverSpinDurationMs=220`（悬停预转时长；比点击 600ms 短得多，悬停反馈要"跟手"）；
  - `SettingsButtonSide` 34 → 32（与宿主旧版图标按钮同尺寸）、
    `SettingsButtonGlyphRatio=0.6`（WinForms 字体绘制框占壳 0.6，留出圆壳呼吸空间）；
    删除只为矢量 `IconSize` 换算存在的 `SettingsButtonIconSize`（字体字形不需要）。
- **WPF `Views/KxSettingsButton.cs`（重写为字体字形）**：
  - 图标由 `Icon`（24 网格矢量路径）改为 `Content`（`TextBlock` 显示 U+E713），字体与字号
    取共享常量（`Segoe MDL2 Assets`、16px）——E713 在私有区，不能靠字体回退，
    回退不到就显示方框，必须显式指定；
  - 壳 32px（`KxIconButtonCore.SettingsButtonSide`）、`IconSize=32`：Content 模式需要完整
    壳宽做布局与旋转中心；图标旋转发生在模板的 `PART_Glyph` 层，`TextBlock` 天然跟随；
  - 点击动效 `ClickMotion=Spin`，悬停预转 `HoverSpinDegrees=45°`（8 齿字形 45° 对称，
    转一格视觉等价）；
  - 按 WPF 自定义控件继承链的固定套路重设 `DefaultStyleKeyProperty`。
- **WPF `Views/KxIconButton.cs`（动效连续化）**：
  - 新增 `HoverSpinDegrees` 依赖属性（默认 0 = 关闭）：鼠标进入把图标从当前角度缓动到该
    角度、离开转回齿位（0°）；
  - 新增 `_clickSpinActive` 标记：点击转圈期间悬停预转不插队，避免两条动画抢同一个
    `RotateTransform.Angle` 把整圈打断；
  - `PlayRotation` 重写：从**当前实时角**起转（悬停停在 45° 时不再瞬跳回 0），终点 =
    落点齿位（悬停 45°/否则 0°）+ 360°，`Completed` 里按 `IsMouseOver` 把角度归一到齿位 ——
    落点与行进方向视觉连续，不会"点完跳一下"。
- **WinForms `KxIconButton.cs`（补字体字形通道 + 动效连续化）**：
  - 新增 `GlyphText` 属性（默认 null = 走原 24 网格路径）：非空时用
    `GraphicsPath.AddString` 生成字形轮廓、`FillPath` 填充到图标方框中心，字体由
    `GlyphFontFamily`（通用默认 `Segoe UI Symbol`；设置按钮显式传 `Segoe MDL2 Assets`）
    与 `GlyphFontSize`（0 = 按边长自动换算）决定；字体绘制与矢量路径共用同一个
    `_iconAngle` 旋转 / `_iconOffsetY` 位移通道，点击与悬停动效对字形同样生效；
  - **为什么不用 `Graphics.DrawString`**：GDI+ 文本输出在非恒等世界变换下不绘制
    （实测旋转 30°/45°/90°/180° 时字形整枚消失），图标动效必须旋转，所以走矢量轮廓；
    顺带没有 ClearType 子像素彩边；
  - 新增 `HoverSpinDegrees` 属性 + 悬停预转动画通道（复用 OnAnimTick 同一个动画时钟）；
  - 新增 `_motionFrom` / `_motionTo`：点击 Spin 从当前实时角转到"落点齿位 + 360°"；
  - `BeginHoverSpin` 在点击转圈期间直接返回（让整圈走完）；`ResetIconMotion` 按 `_hovered`
    落到 45°/0°（不再一律归 0），`OnEnabledChanged(false)` 先清悬停再复位。
- **WinForms `KxSettingsButton.cs`（重写为字体字形）**：`GlyphText` / `GlyphFontFamily` /
  `GlyphFontSize` 三个属性取共享常量（U+E713 / `Segoe MDL2 Assets` / 16）、
  `ClickMotion=Spin`、`HoverSpinDegrees=45°`、壳 32px（`DefaultSize` 同步）；无障碍名"设置"。
- **公共库 `Shared/KxIconGeometry.cs`**：文件恢复为只有描边齿轮 `Gear` 一套口径；
  本轮中途加入的实心齿轮参数组（`SolidGear*`）与 `BuildSolidGearPath()` 已全部撤除。

### 兼容性

- `HoverSpinDegrees` 默认 0：不设该属性的既有实例仍无悬停预转；
- WinForms `GlyphText` 默认 null：既有 `KxIconButton` 实例行为零变化；
- `KxIconGlyph.Gear`（描边齿轮）保留，供线性图标族使用；
- 设置按钮的观感变化（改回字体齿轮字形）正是本次目的，不留旧口径。

### 验证

- `Kaleidoscope.UI`（net472 + net8.0-windows）与 `Kaleidoscope.UI.WinForms`
  （net472 + net8.0-windows）双栈四目标构建 0 error（仅既有 nullable 警告）；
- RFIDPostPro 宿主构建 0 error + 真机截图目检（浅色主题）：静态态为 E713 齿轮、
  悬停态图标点亮并预转、点击中途处于旋转中、结束回到齿位，设置菜单正常弹出；
- WinForms 侧字回读断言（U+E713 / `Segoe MDL2 Assets` / 16px）与离屏截图目检
  （32px 与 40px 两种壳）。

## V1.14.0（2026-12-14）设置按钮预设 `KxSettingsButton`（双栈）+ 图标几何跨栈单源

> 来源：IrisVision 主界面标题栏的【设置】按钮（齿轮图标、点击后齿轮顺时针转一圈）是现场
> 认可的效果，但此前只活在该宿主的 `MainForm` 里——`Glyph=Gear` + `ClickMotion=Spin` +
> 34px 壳 + `GlyphRatio=0.6` 四个参数靠手工赋值。其它项目想用就得再抄一遍，抄漏任何一项
> 就会退化成"点下去什么也没发生"（动效没设）或"图标快贴到圆边"（占比用了默认 0.75）。

### 改动范围

- **公共层 `Shared/KxIconGeometry.cs`（新）**：24×24 网格图标几何的唯一事实来源。零 UI 框架
  依赖，只输出数值与矢量 path 文本：
  - 齿轮形状参数：外圈 `GearOuterRadius=8.4`、轴孔 `GearHubRadius=3`、齿数 `GearToothCount=8`、
    齿根 8.6 / 齿尖 10.9（从外圈外侧伸出 8 枚径向短齿，靠圆头描边形成齿轮轮廓——
    小尺寸下多边形齿会糊成一圈实体圆，这是 20px 图标最清晰的画法）；
  - `BuildGearPath()`：按上述参数生成 SVG path 文本（外圈 + 轴孔两段 180° 圆弧 + 8 段齿线），
    供 WPF `Geometry.Parse` 使用。**数值格式化必须用 `InvariantCulture`**——德语/法语区域会
    把小数点写成逗号，而 path 用逗号分隔坐标，跟着系统区域直接解析失败（静默不显示）。
- **公共层 `Shared/KxIconButtonCore.cs`**：新增设置按钮预设常量——
  `SettingsButtonSide=34`（与 `KxTitleBar` 44px 栏高配套，上下各留 5px）、
  `SettingsButtonGlyphRatio=0.6`（34px 壳 → 20.4px 图标框；0.75 会让齿尖几乎贴边）、
  `SettingsButtonIconSize=20.4`（WPF 的 `IconSize` 是绝对像素，两栈由此得到同一图标尺寸）。
- **WinForms `KxSettingsButton`（新，1.13.0）**：继承 `KxIconButton`，构造固定
  `Glyph=Gear` / `ClickMotion=Spin` / `GlyphRatio=0.6` / 壳 34px / `AccessibleName="设置"`；
  覆盖 `DefaultSize` 为 34×34（设计器拖控件时也画对尺寸）。配色不写死，由宿主按主题赋
  `GlyphColor` / `HoverGlyphColor`。
- **WPF `Views/KxSettingsButton.cs`（新，2.10.0）**：同一套参数（壳 34 / 图标 20.4 / Spin）；
  静态构造 `DefaultStyleKeyProperty.OverrideMetadata` 指向自身（下沉子类必写，否则
  Generic.xaml 的样式永远不生效）；齿轮 Geometry 静态只读 + `Freeze()`，全类型共享一份。
- **WPF `Themes/Generic.xaml`**：新增 `KxSettingsButton` 隐式样式（`BasedOn` `KxIconButton`，
  五个 Setter 与主题/刷新/配对三个语义按钮完全同口径）。
- **WinForms `KxIconGlyph.Gear`**：几何数值改读 `KxIconGeometry`（形状逐点零变化：
  外圈半径 8.4 / 轴孔 3 / 8 齿 8.6→10.9），此后改齿轮只改 `Shared` 一处。

### 验证

- 两栈实测（临时 STA 探针）：壳 34×34、`ClickMotion=Spin`、图标几何包围盒均为
  `(1.1, 1.1, 21.8, 21.8)`——跨栈形状同源坐实；WPF 侧 `IconSize=20.4`、`Icon.IsFrozen=True`。
- `Kaleidoscope.UI.WinForms`（net472 + net8.0-windows）与 `Kaleidoscope.UI`
  （net472 + net8.0-windows）双目标构建零 error（仅既有 nullable 警告）。

## V1.13.0（2026-12-14）KxDateTimePicker 表盘重做为真实双针时钟（两栈同口径）

> 来源：V1.12.0 首版表盘是"内外双环 24 数字 + 单针 + 圆泡"，用户现场否决：
> ① 要像真实时钟——只有一组 1~12 数字，时针短、分针长，两根同时显示、直接拖着走；
> ② 上午/下午不用单独选，靠"把时针转一圈"表达（上午 → 下午 → 次日同一时刻）；
> ③ 输入框要自带调好的默认宽度，宿主最多改颜色，样式与交互全部封在控件内。

### 改动范围

- **公共层 `Shared/KxClockDialCore.cs` 重写**（唯一几何/交互事实来源）：
  - 去内外双环与 `KxDialMode`，改为单环 12 数字 + 60 刻度 + 长短双针；
    时针 12 小时一圈（含分钟偏移，半点不跳），分针 60 分钟一圈；
  - `PickHand`：按下先选针（角度差明显更小就选它；两针重合时内圈=时针、外圈=分针，
    `HourPickRadiusRatio = 0.55`），按下本身不改值；
  - `HourFromDrag` / `TimeFromMinuteDrag`：按累计角度换算，时针每 30° 一小时、
    分针每 6° 一分钟；允许越界（25 = 明天 1 点、−1 = 昨天 23 点）；
  - `FloorDiv` / `Mod`：负数安全的跨日换算；`NormalizeDelta` 逐帧增量归一，
    支持连续转多圈；
  - `FormatHour12` / `FormatAmPm`：12 小时制大字与上午/下午文案，两栈共用。
- **公共层 `Shared/KxDateTimePickerLayout.cs`**：卡片 440×309 → **464×333**，
  表盘 186 → **210**（双针 + 刻度需要更大盘面），分针长度比例 0.70 → 0.66
  （原针尖戳穿"12"）、中心白点 1.8 → 1.2；新增 `FieldDefaultWidth = 190`，
  两栈构造函数直接设为输入框默认 `Width`（宿主显式赋值可覆盖）；
  新增 `BottomButtonCornerRadius = 8`（底部辅助键圆角，两栈同值）。
- **WPF `Views/KxClockDial.cs`**：双针 + 60 刻度绘制，拖动脉络与 WinForms 逐项一致；
  修"继承 `FontSize=12` 被当成宿主要求"（改看 `ReadLocalValue`）。
- **WPF `Views/KxDateTimePicker.cs`**：顶部大字改 12 小时制 + 可点击「上午/下午」标签；
  `_appliedDayOffset` 按"总偏移 − 已加偏移"增量加日期；松手先归零偏移再归一化 Hour；
  `PushToHost` 用 `Mod(Hour,24)` 合成 DateTime 与做一致性比较。
- **WinForms `KxClockDial.cs` / `KxDateTimePicker.cs`**：同一口径逐项落地（GDI+ 双针、
  内嵌弹层的「上午/下午」标签与跨日换算、`OnDragFinished`）。
- 两栈拖动入口加 `_dragging` 防御：重复按下不再重新选针。
- **WPF 卡片文字垂直居中**：「上午 / 下午」标签与底部预览文字原先比同行的大字/按钮
  高几个像素——`TextBlock` 显式设了 `Height` 后，文字仍从内容区顶部排，
  `VerticalAlignment=Center` 管不到文字自身。改为统一走 `PlaceCenteredText`：
  套一层同尺寸 `Grid`（`Background=Transparent` 保证整格可点）、`TextBlock` 保持自适应高度
  真正居中。WinForms 侧本是 `Label` + `MiddleCenter`，无需改动（两栈像素复测一致）。
- **删除底部「完成」键**（2026-12-14 用户反馈）：选择即生效，完成键只是收起弹层，
  与点外部 / `Esc` 完全等价，留着反而让人以为"要点它才算数"。两栈底部只留
  「今天」「现在」两键，按钮组宽 202 → 120（`BottomButtonsX` 由常量自动右移到 330）；
  WPF 侧同步删掉只服务主按钮的 `OnAccentBrush` 依赖属性。
- **底部辅助键改成自绘圆角按钮**（2026-12-14 用户截图反馈"这两个按钮最好也做成圆角的"）：
  - WinForms 由系统 `Button`（`FlatStyle.Flat`，直角 + 系统悬停灰 + 系统焦点虚线）改为
    库内 `KxPillButton`：`PillShape = Rounded`、`PillRadius = BottomButtonCornerRadius`，
    底色 / 字色 / 描边取 `ButtonSecondaryBg` / `Fore` / `InputBorder`，悬停底色
    `ButtonSecondaryHoverBg` 且描边转主色（离开恢复输入框边框色）；
  - WPF 的 `Border` 补 1px `InputBorderBrush` 描边、圆角改用同一常量；
    悬停描边转 `AccentBrush`（离开恢复绑定，换主题仍跟随），按下轻度透明；
  - 两栈并排放大目检为同一形态：圆角 8 + 1px 描边，文字不受悬停影响。

### 口径（宿主最少用法）

```xml
<!-- WPF：颜色按需覆盖，尺寸与弹卡全部内建。
     示例只列最常用的；输入框/卡片底色另有 InputBackgroundBrush /
     InputBorderBrush / PanelBrush / CardBorderBrush / ButtonSecondaryBackgroundBrush -->
<ui:KxDateTimePicker Value="{Binding StartTime, Mode=TwoWay}"
                     AccentBrush="{DynamicResource PrimaryBrush}"
                     ForeBrush="{DynamicResource FgBrush}"
                     MutedBrush="{DynamicResource MutedBrush}"
                     DialFaceBrush="{DynamicResource PanelBrush}"
                     DialFaceEdgeBrush="{DynamicResource BorderBrush}"
                     DialTrackBrush="{DynamicResource BorderBrush}" />
```

```csharp
// WinForms：只需给 Value（默认 Width 190、高 40）
var picker = new KxDateTimePicker { Value = DateTime.Now, Location = new Point(24, 24) };
Controls.Add(picker);
```

- 点输入框弹卡、日期/时分的即时写回、`Esc`/点外部收起、今天/现在两键全部在控件内
  （没有「完成」键：选择即生效）；宿主不写弹层代码、不需要自己摆日历与表盘。
- 上午/下午的操作口径：拖时针转过 12 点自动翻转；再转一圈到次日同一时刻。
  也可直接点大字旁的「上午 / 下午」标签平移 12 小时。

### 包版本

- `Kaleidoscope.UI`（WPF）2.8.0 → **2.9.0**
- `Kaleidoscope.UI.WinForms` 1.11.0 → **1.12.0**

### 验证

- 两栈各自构建 0 error；逻辑内核 16 项回归全 PASS（选针/越界拖动/跨日/格式化/增量归一）。
- WPF 真机：拖时针 780°（26 小时）→ 次日 02:00、日期高亮次日；拖分针一圈 → 分钟归零、
  小时 +1、日期不变；点「上午/下午」→ ±12 小时；「今天」「现在」正确。
- WinForms 真机：同一组交互结果一致（26 小时 → 次日 02:00；分针一圈 → 01:00；
  标签翻转 → 13:00）；深色/浅色渲染正常。
- 关键回归修复：拖动时针时日期反复变动——拖动中 Hour 必须保持连续越界值（不许归一化），
  松手才先归零偏移再归一化；`PushToHost` 合成与比较必须用 `Mod(Hour,24)`。
- 底部按钮圆角复测：WPF 4 倍放大目检「圆角 8 + 1px 描边」；程序化触发 `MouseEnter`
  读回边框 `#FFDCE6F0 → #FF9370DB`、`MouseLeave` 恢复 `#FFDCE6F0`。WinForms 像素扫描
  描边 `218,225,235 → 163,167,240`、底色 `236,240,245 → 226,232,239`；两栈按钮组
  宽度与位置一致（今天 56 + 8 + 现在 56，右缘距卡边 14）。

## V1.12.0（2026-12-14）新增 KxDateTimePicker 日期时间选择控件（WinForms + WPF 双栈）

> 来源：RFIDPostPro 数据查询页的日期筛选——原来的普通 DatePicker 只能选日期、
> 时间要另外敲，输入框还窄得显示不全 `yyyy/MM/dd HH:mm`。用户要求"点整个输入框
> 弹出日历 + 时钟表盘"（认可 IrisVision 的 WinForms 形态），并沉淀进库：
> 共用的逻辑放公共层、两栈不要写两遍，WPF 外观对齐 WinForms。

### 新增

- **公共层 `Shared/`（纯 C#，零 UI 框架依赖，两栈 csproj 链接同一份源文件）**：
  - `KxClockDialCore.cs`：表盘几何（外环/内环半径、圆泡、刻度长度、数字字号比例）、
    值↔角度换算、内外环归属、命中测试、缓动常量；
  - `KxCalendarGridCore.cs`：42 格日历计算（含前后月补格）、月份归一、全部文案模板；
  - `KxDateTimePickerLayout.cs`：卡片与输入框全部尺寸常量（卡片 440×309、阴影留白 14、
    表盘 186、日历列宽 210），两栈唯一事实来源。
- **WinForms 线**：`WinForms/KxClockDial.cs`（GDI+ 自绘，`KxThemeTokens` 取色）、
  `WinForms/KxCalendarGrid.cs`、`WinForms/KxDateTimePicker.cs`（内嵌无边框弹层 Form，
  Region 圆角 + `CS_DROPSHADOW` + 失焦关闭）。
- **WPF 线**：`WPF/Views/KxClockDial.cs`、`KxCalendarGrid.cs`、`KxDateTimePicker.cs`——
  自绘 `FrameworkElement` + `Popup`；颜色全走依赖属性由宿主传入（库内零主题键），
  自绘控件重写 `OnCreateAutomationPeer` 暴露 `IInvokeProvider`，UIA 可按无障碍名定位。

### 口径

- 输入框：点击整框弹出，`yyyy/MM/dd HH:mm` 单行完整显示（190px 起）；
- 下拉卡片：左日历右时钟表盘，顶部大号时分可点击切换"时/分"模式；
  当前环画数字、另一环只画弱化圆点；已选弧 + 指针 + 尖端圆泡；
- 底部三键：今天（只改日期）/ 现在（日期+时分取当前时间）/ 完成（收起）；
  `Esc` 与点击外部均可收起；日期与时分**即时写回** `Value` 并触发 `ValueChanged`。

### 包版本

- `Kaleidoscope.UI`（WPF）2.7.4 → **2.8.0**
- `Kaleidoscope.UI.WinForms` 1.10.4 → **1.11.0**

### 验证

- 两栈各自构建 0 error；RFIDPostPro 真机深色 / 浅色各跑一遍全部交互。

## V1.11.2（2026-12-12）KxIconButton 默认图标尺寸调大（双栈同口径）

> 来源：HJVision（WinForms）与 HJVision-WPF 双宿主顶栏账号徽标实机反馈——
> 24×24 徽标里 12px 图标框（`DefaultGlyphRatio 0.5`）太含蓄，24 网格的人形图形
> 实际只占 15×18，视觉内容只剩 ~9px，顶栏上几乎看不清；用户截图圈红要求
> "在库里把复用默认大小调大"。

### 改动范围

- **`Shared/KxIconButtonCore.cs`**：`DefaultGlyphRatio` 0.5 → **0.75**
  （24px 控件图标框 12 → 18px，28px 控件 14 → 21px）。仍夹在
  `MinGlyphRatio`~`MaxGlyphRatio` 之间，宿主可显式设 `GlyphRatio` 覆盖。
- **`WinForms/KxIconButton.cs`**：`GlyphRatio` 属性注释同步新默认值与换算。
- **`WPF/Views/KxIconButton.cs`**：`IconSize` 默认 14 → **20 DIP**
  （26px 圆钮 × 0.75 ≈ 19.5，取整 20 与 WinForms 同口径）；类头尺寸说明同步。

### 为什么 / 优化点

- 图标框按控件短边等比，12px 框在 22px 圆壳里只占一半，人形又只占网格 3/4，
  逐级缩小后"头 + 肩"糊成一团；0.75 后图标框 18px，人形视觉高 ~13px，与
  8.5pt/12px 的字号协调，且框仍比圆壳小 4px（Nod 2.2px 位移、基准描边 2.0 均放得下）。
- 双栈比例一致（WinForms 0.75 / WPF 0.77），同一枚顶栏徽标在两宿主上视觉同大，
  不再出现"WPF 调了 IconSize、WinForms 忘了改比例"的漂移。
- 以后其它宿主复用 KxIconButton 默认即是合适大小，不必逐个实例手调。

## V1.11.1（2026-12-12）新增 Reporting 库（Excel 多色高亮）+ KxIconButton 焦点环开关

### 一、新增 Reporting 库（Excel 多色高亮）

> 来源：HJVision（WinForms）/ HJVision-WPF 双宿主需求——视觉数据报表 Excel 导出
> 两边各写一份、高亮只会"红底白字"一种，需要库化成"同时支持多种语义色"的通用接口。
> 同轮两宿主顶栏账号入口复用现有 `KxIconButton` 圆图标 + 文字组合
> （沿用 RFIDPostPro 已沉淀做法；本轮进而收口为"未登录纯图标、登录只显等级"，
> 库侧只新增 `ShowFocusRing`，见本节末尾）。

#### 改动范围

- **新增独立库 `Kaleidoscope.Reporting`（源码 `Kaleidoscope/Reporting/*.cs`，csproj 用 `<Compile Include>` 链接）**
  - 不依赖 Kaleidoscope.Core / Comms，只依赖 EPPlus 4.5.3.1 + System.Drawing（netstandard 侧引用由宿主提供）；
  - **门面三层**：`KxExcelWorkbook`（打开/新建/保存/多 sheet）→ `KxExcelSheet`（按名取页、
    列宽/冻结、批量条件高亮）→ `KxExcelCell`（文本/数值/日期/公式 + 样式）；
  - **`KxExcelTone` 语义色档**（6 档）：`Normal` / `Header`（深底白字表头）/ `Danger`（红底白字 NG）/
    `DangerText`（红字加粗，不改底）/ `Success`（绿字）/ `Muted`（灰字）；
    同一条数据链上可**同时使用多种档位**（实心档与文字档互不干扰），默认 `DangerTextFore = Color.Red`
    与 HJVision 旧截断提示行逐像素一致；
  - 样式内部缓存（同档位复用 `ExcelStyle`，避免逐格 new 造成大表导出卡顿）；
    sheet 名重复自动追加 `(2)`/`(3)` 去重；`KxExcelSheet.HighlightIf(...)` 支持按条件批量套档。
- **宿主接入**
  - HJVision（WinForms）：`VisionReportExport` 全量改走 Reporting 库，csproj 用
    `Reference + HintPath 00_ExeBuild\Kaleidoscope.Reporting.dll` + 缺失/过期护栏；
    `Tools\build_kaleidoscope.ps1` 扩展构建 Reporting。
  - HJVision-WPF：`GYZVision.Core/Data/VisionReportExport.cs` 改走 Reporting 库（Danger 档替代红底白字、
    DangerText 档替代截断红字），csproj 加 `ProjectReference`；顶栏登录入口换成
    `KxIconButton` 纯图标 + 右侧 `TextBlock` 组合，两者都用 `Style` 内 `DataTrigger` 按
    `RoleBadgeTone`（string：Muted/Info/Warn）切主题键换色（沿用 RFIDPostPro 已沉淀做法，
    库控件零改动）；本轮收口为"未登录只留图标、登录只显等级文字"。

#### 为什么 / 优化点

- Excel 导出是"报表 → 客户"的最后一公里，颜色语义（NG 红/合格绿/提示灰）远比接口形状重要；
  把色档收进库层，两个宿主、新报表都只需说"这格是什么语义"，不再各写一份 `ExcelStyle`；
- 高亮从"只能一种红底"升级为"多档并存"——同一行里"判定 NG 红底 + 截断提示红字"可以同时存在，
  旧实现二选一会互相覆盖；
- WPF 登录入口不再自造胶囊，直接复用 RFIDPostPro 沉淀的"KxIconButton + TextBlock + DataTrigger"
  组合：图标换色只能走 Style/DataTrigger（实例属性绑定 Foreground 会被悬停动效解除，
  RFIDPostPro 实机踩过），该坑已写进宿主 XAML 注释，后续新宿主照抄即可，不必给控件加角色文字属性。

#### 验证

- Reporting 独立验收程序全 PASS：6 种实心档、同行红绿并存、文字档不改底、条件批量高亮、重名 sheet 去重。
- 宿主实测：HJVision 视觉报表探针 88 项全 PASS；HJVision-WPF 视觉报表批次 84 项 PASS；
  WPF 顶栏组合版真机像素级验证：浅色未登录灰 #8178A3、浅色 admin 蓝 #6366F1、浅色 dev 橙 #D97706、
  深色 admin 蓝 #3E8BFF、深色 dev 橙 #F59E0B；主题往返切换颜色即时跟随（DynamicResource），
  登录态文字随账号切换正确换色。

### 二、KxIconButton（WinForms）新增 ShowFocusRing 焦点环开关

> 来源：HJVision 顶栏账号入口用户实拍——未点击时常亮一圈圆环，误以为"没点就高亮"。
> 根因是 WinForms 窗体激活把焦点交给首个可选控件，KxIconButton 的焦点态与悬停态
> 共用第 3 步圆环绘制；入口本身纯鼠标操作，不需要键盘焦点环。

#### 改动范围

- **`Kaleidoscope.UI/WinForms/KxIconButton.cs`**
  - 新增属性 `ShowFocusRing`（bool，默认 `true`，保持既有宿主/键盘无障碍行为不变）；
  - 第 3 步圆环判定由 `Enabled && (_hovered || Focused)` 改为
    `Enabled && (_hovered || (Focused && _showFocusRing))`，`focusOnly` 同步加 `_showFocusRing`；
  - 悬停柔光/描边、按压涟漪、Nod 动效、Badge 绘制全部不受影响。

#### 为什么 / 优化点

- 默认 true = 不改变任何现有宿主行为；需要"未点击不亮环"的纯鼠标入口显式设 false 即可，
  不必宿主自绘或改 Template；
- 与 `TabStop=false` 配合使用：既不让窗体激活抢焦点，也不画焦点环，语义最干净。

#### 验证

- HJVision 真机实测：未登录/登录态未悬停无环，鼠标悬停出现柔光圆环；浅/深主题均正常。

## V1.10.5（2026-12-12）多级弹窗毛玻璃覆盖整个应用窗口（Owner 链上溯）

> 来源：IrisVision V2.18.73 —— 用户实拍"设置 → 图片存储结构"二级弹窗打开时，
> 毛玻璃只糊住中间一块、右侧整片留白。V1.10.3 的"遮罩只盖宿主 ∪ 弹窗矩形"方向是对的，
> 但**宿主取错了层级**：二级弹窗的 `Owner` 是上一级弹窗（再往外才是遮罩/主窗）。

### 改动范围

- **WinForms `KxFrostForm` 新增公共静态 `ResolveRootForm(Form? form)`**
  - 沿 `Form.Owner` 链上溯到最外层应用主窗体（32 层上限防 Owner 环）；
  - 真实链：`主窗 ← 遮罩A ← 设置窗 ← 遮罩B ← 二级弹窗`，上溯穿两层遮罩落在主窗；
  - **末端落在 `KxFrostForm` 遮罩上时返回 `null`**：说明主窗句柄未建/已释放、遮罩没挂上 owner，
    它可能正停在 `OffscreenOffset`（-32000）离场哨兵位——调用方遇到 `null` 必须退回
    "按传入宿主原样计算"，**绝不能拿遮罩坐标当覆盖区域**（会得到屏幕外怪矩形）；
  - 入参 `null` 返回 `null`，不抛异常。
- **WinForms `KxFrostDialog` 新增私有静态 `ResolveHostForm(IWin32Window? owner)`**
  - 先按既有口径解析直接宿主（`owner as Form ?? (owner as Control)?.FindForm()`，
    该字符串是宿主回归探针的反射锚点，不能删/改写），再调 `ResolveRootForm` 上溯；
  - `ResolveScreen` / `ResolveCoverBounds(coverSource, …)` / `overlay.Owner` 全部改用上溯后的
    `hostForm`；上溯返回 `null` 时退回直接宿主，行为与 V1.10.4 及以前一致；
  - `ResolveCoverBounds` 方法签名与内部逻辑**未动**（仍是宿主回归探针的反射锚点）。
- 宿主 `IrisVision` 侧：`PointWheelForm`（自己算覆盖矩形的全屏毛玻璃弹窗）同步上溯；
  其余弹窗走 `KxFrostDialog.ShowDialog` 自动获得修复，窗体零改动。

### 为什么 / 优化点

- 毛玻璃的用户心智是"把整个软件压暗、聚焦当前对话框"；只糊一级弹窗那一小块，
  视觉上像遮罩破了，用户第一反应是"软件显示异常"而不是"弹窗打开中"；
- 上溯放在库层而不是每个宿主窗体里各写一遍：入口统一（`ShowDialog` 只有一个），
  新弹窗天然正确，不会因为某窗体忘了上溯而复发；
- 纯静态函数，无 UI 依赖，可被宿主探针直接测试（真实模态 `ShowDialog` 在无桌面会话下跑不了）。

## V1.10.4 / WPF V2.7.4（2026-12-12）弹窗不占任务栏 + 切回应用弹窗回前台（跨栈共享窗口策略）

> 来源：IrisVision V2.18.70 —— 用户实诉"弹窗打开时任务栏多一个图标"、
> "从别的软件切回来，弹窗不在前台了"。两条问题在 WinForms / WPF 是同一套语义，
> 过去只能各写一份（`ResolveCoverBounds` 就只存在于 WinForms 侧）。

### 改动范围

- **新增 `Kaleidoscope.UI/Shared/KxDialogWindowPolicy.cs`（两栈链接同一份源文件）**
  - 零 UI 框架依赖（不引 `System.Drawing` / `System.Windows` / `System.Windows.Forms`），
    与 `Shared/KxFrostCore.cs`、`Shared/KxIconButtonCore.cs` 同范式；
  - `KxDialogStartPosition`：`Default`（按 owner 居中，无 owner 退回屏幕居中）/ `Manual` /
    `CenterScreen` / `CenterOwner`，两栈的定位枚举都映射到它；
  - `KxRect`：整数四元组 + `Right`/`Bottom`/`IsEmpty`/`Empty`、`Union`（任一为空直接返回另一个，
    不把原点算进并集）、`Intersect`（不重叠/相邻边返回 `Empty`）、`CenteredIn`；
  - 常量：`DialogShowsInTaskbar = false`（任务栏只留主窗）、`OffscreenOffset = -32000`
    （最小化离场哨兵，从 `KxFrostForm` 下沉）；
  - 纯函数：`ResolveDialogBounds`（宽高 ≤0 钳为 1）、`ResolveCoverBounds`（owner ∪ 弹窗 → 夹进
    屏幕，算不出返回 `Empty`）、`ResolveOverlayBounds`（最小化移屏幕外、尺寸不变）。
- **WinForms `KxFrostDialog`**
  - 正常路径与 `FrostOverlayEnabled=false` 早退路径都给弹窗设
    `ShowInTaskbar = KxDialogWindowPolicy.DialogShowsInTaskbar`；
  - **遮罩挂宿主 Form 当 owner**（`owner as Form ?? (owner as Control)?.FindForm()`，
    句柄未建/已释放跳过）——owned window 语义让"切回主窗时遮罩及其上的模态弹窗回前台"，不靠 TopMost；
  - `ResolveCoverBounds` / `SyncOverlayBounds` 的几何改调共享层纯函数，本类只留
    `Rectangle ↔ KxRect` 转换与 `FormStartPosition` 枚举映射（方法保留为探针反射锚点）。
- **WinForms `KxFrostForm`**：屏幕外哨兵改引用 `KxDialogWindowPolicy.OffscreenOffset`（数值不变）。
- **WPF `KxShellDefaults`**
  - `ShowInTaskbar` 缺省值改为 `KxDialogWindowPolicy.DialogShowsInTaskbar`（弹窗不进任务栏）；
    HJVision 原本显式 false 行为零变化，CureLine 从"进任务栏"变为"只留主窗"；
  - 新增 `AttachDialogOwner`（缺省 `true`）：弹窗创建时自动挂到 `Application.Current.MainWindow`。
- **WPF `ChromeDialogWindow`**：构造末尾调 `AttachOwnerToMainWindow()`——仅在 `Owner == null` 时补挂
  （宿主显式指定的 owner 优先），MainWindow 就是自己/尚未 Loaded/无 Application 时静默跳过。
  主窗 `ChromeBorderlessWindow` 不改。

### 为什么 / 优化点

- 任务栏是"应用级"入口：弹窗各占一个图标会抢焦点位，用户切回应用时点哪个都可能只露出半个界面；
- 弹窗"回前台"用 owned window 语义而不是 TopMost——TopMost 会压住任务栏/其它应用、
  截图工具拿不到焦点（V1.10.3 刚修过的问题）；
- 几何与常量收口到共享层，两栈不会漂移；纯函数可在无桌面会话语境直测（模态 `ShowDialog`
  在探针里跑不了）；
- 默认值只影响"缺省口径"，平台侧仍可显式覆盖（除 `DialogShowsInTaskbar` 常量外，
  通过控件/窗体属性覆盖即可），极罕见的"弹窗要独立进任务栏"宿主不受阻。

## V1.10.3（2026-12-12）毛玻璃遮罩支持"只覆盖宿主应用区域"（不再全屏置顶）

> 来源：IrisVision V2.18.69 —— 用户实诉"打开弹窗后切不到其它应用、微信截图拿不到焦点"。
> 根因 = 遮罩恒为全屏 + TopMost，把任务栏与其它程序一起压在下面。

### 改动范围

- **`KxFrostForm` 新增两个覆盖范围入口（默认 null = 保持全屏旧行为）**：
  - `CoverOwner`：遮罩跟随指定 `Form`/`Control` 的屏幕矩形（窗体用 `Bounds`、普通控件用
    `RectangleToScreen(ClientRectangle)`），订阅 `LocationChanged/SizeChanged` 自动同步；
    宿主最小化时移到屏幕外（不能 `Hide`——owner 隐藏会连带隐藏模态弹窗）；
  - `CoverBounds`：调用方直接给屏幕矩形（用于"宿主窗口 ∪ 弹窗内容区"这类并集，防止内容区
    比宿主窗口大时被裁）；两个入口互斥，设置后**自动 `TopMost=false`**；
  - `OnShown` 在截图前再同步一次宿主矩形；`Dispose` 退订事件，防宿主比遮罩活得久时泄漏。
- **`KxFrostDialog.ShowDialog` 改为按覆盖区域垫遮罩**：
  - 新增纯函数 `ResolveCoverBounds(owner, dialog, screenBounds)` = owner 窗口矩形 ∪ 弹窗按
    `StartPosition` 算出的最终矩形，夹进屏幕；owner 为空/不是控件时返回 `Empty` 并退回
    全屏 + TopMost 旧行为；
  - 删除 `dialog.TopMost = true` 与其恢复逻辑（owned window 天然在遮罩上，置顶会挡别人）；
  - `SyncOverlayBounds` 的"正常状态矩形"参数由整屏改为覆盖矩形，最小化仍移到屏幕外。
- **`FrostOverlay` 构造改为接收 `(coverBounds, topMost, options)`**：只有退回全屏时才置顶。

### 为什么 / 优化点

- 背景模糊只作用于本应用窗口，任务栏/其它程序/截图工具完全不受影响；
- 全屏截图变为应用区域截图，`TryCreateBackdrop` 工作量随区域缩小（大屏更明显）；
- 默认 null 路径逐字节保持旧行为，其它宿主（含回归探针）零改动。

## V1.10.2（2026-12-12）`KxIconButton` 动效内核跨栈下沉（WinForms + WPF 共用一份源文件）

> 来源：IrisVision V2.18.67 —— 用户要求"WPF 与 WinForms 两份 `KxIconButton` 的重复逻辑
> 抽成一份共用内核，避免以后两处各改一遍"；同时删除主界面【登录】按钮下方的绿色状态圆点。

### 改动范围

- **新增 `Kaleidoscope.UI/Shared/KxIconButtonCore.cs`（跨栈共用内核，命名空间 `Kaleidoscope.UI`）**
  - 零 UI 框架依赖（不引用 `System.Windows.Forms` / `System.Drawing` / WPF），
    只放"两栈必须完全一致"的数值与纯函数；与 `Shared/KxFrostCore.cs` 同一范式。
  - **几何/节拍**：`DefaultGlyphRatio=0.5`、`MinGlyphRatio=0.2`、`MaxGlyphRatio=0.9`、
    `DefaultPressScale=0.92`、`PressScale` 区间、`AnimIntervalMs=15`、`PressReleaseMs=130`、
    `RippleMs=500`、`DefaultMotionDurationMs=600`、`MinMotionDurationMs=80`、
    对应的 WPF 秒制常量（`DefaultMotionDurationSeconds` 等）、`NudgeGapMs=150`、
    `NudgeMinIntervalMs=200`、`ArcDurationFactor=1.15`。
  - **缓动**：`Clamp01` / `EaseOutCubic` / `EaseInOutQuad` / `Piecewise`（越界夹到首末值、
    表长不一致返回 0 的防御）。
  - **语义动效**：`SpinDegrees=360` / `FlipDegrees=-360`；
    `WobbleTimes/WobbleAngles/WobbleEases` 与 `NodTimes/NodOffsets/NodEases` 关键帧表，
    外加 `WobbleAngleAt(t)` / `NodOffsetAt(t)`（两栈若逐帧自算也能直接查）。
  - **涟漪**：`RippleStartRatio=0.55` / `RippleEndRatio=1` / `RipplePeakAlpha=190` /
    `RipplePenWidth=1.6` + `RippleRadiusFactor(t)` / `RippleAlpha(t)`（WinForms 半径/alpha 基准），
    `WpfRippleStartScale=0.6` / `WpfRippleEndScale=1.45` / `WpfRipplePeakOpacity=0.7`
    （WPF 缩放/透明度基准）。
  - **光弧**：`ArcPenWidth=1.8` / `ArcPeakAlpha=230` / `WpfArcPeakOpacity=0.9` /
    `ArcRiseRatio=0.14` / `ArcInset=1.5` / `ArcTotalDegrees=-360` / `ArcSweepDegrees=90` /
    `ArcStartAngleDegrees=-90` + `ArcAngleAt(t)` / `ArcIntensity(t)` / `ArcAlphaAt(t)` /
    `ArcOpacityAt(t)`。
  - **角色文字布局**：`RoleTextGap=6` / `RoleTextRightPad=2` / `MinRoleSide=12` +
    `MeasureRoleLayoutWidth(side,textWidth)` / `RoleShellCenterX(radius)` / `RoleTextLeft(...)`。
- **两个库工程链接同一份源文件**（与 `KxFrostCore` 同写法，改一处两栈同时生效）：
  - `Kaleidoscope.UI.WinForms.csproj`：`<Compile Include="..\Shared\KxIconButtonCore.cs" Link="Shared\KxIconButtonCore.cs" />`
  - `Kaleidoscope.UI.csproj`（WPF）：同上。
- **WinForms `KxIconButton` 全面接入内核**：
  - 删除本地私有 `Piecewise`/`EaseOutCubic`/`EaseInOutQuad`（改调内核，留注释说明）；
  - `AnimIntervalMs/PressReleaseMs/RippleMs/RoleTextGap/RoleTextRightPad/MinGlyphSidePx`
    改为 `const = KxIconButtonCore.*` 转发（绘制与测量共用同一数值）；
  - 动效时长/图标比例/按压缩放的默认值与夹紧、`MeasureRoleLayout`、角色模式圆心、
    涟漪半径与 alpha、光弧角度/亮度/时长、松手回弹缓动、`ApplyMotion` 的 Spin/Flip/Wobble/Nod
    全部改调内核。
- **WPF `KxIconButton` 接入同一内核**：
  - `MotionDuration` 默认值 → `DefaultMotionDurationSeconds`；`PlayClickMotion` 的时长下限
    （80ms）与 Spin/Flip 角度 → 内核；`PlayWobble`/`PlayNod` 改为用关键帧表 +
    新增的 `BuildKeyFrames(...)`（把每帧 `KxIconKeyEase` 映射成 `CubicEase` 或线性）；
  - `PlayRipple` 的时长/起止缩放/峰值透明度、`PlayArc` 的时长系数/总角度/峰值透明度/点亮占比、
    提醒循环的间隔全部改调内核；
  - 圆标尺寸/位置、悬停光晕等 WPF 模板级布局不动（模板与 WinForms 绘制模型不同，不强行合一）。

### 为什么

- **重复逻辑必须只剩一份**：两栈控件的动效参数（Wobble 关键帧、涟漪透明度、光弧角度…）
  此前各自硬编码，调整时极易漏改一侧（本轮 WPF 侧就有 `0.5s`/`1.15`/`-360` 等散落常量）。
  下沉到 `Shared/` 后，数值与纯函数只有一处事实来源，平台层只保留"怎么画"。
- **不强行合成一个控件**：WinForms 用 GDI+ `Graphics`/`Color`/`TextRenderer`，
  WPF 用 `DrawingContext`/`Brush`/`Geometry`/`Storyboard`，绘制模型根本不同；
  强行合并会让两边都变难读。共享"参数 + 数学"，分居"绘制 + 动画承载"，是两者的最优解。
- **行为零变化**：所有数值与接入前逐项等价（WinForms 600ms/0.5/0.92 不变，
  WPF 涟漪 0.5s、光弧 1.15 倍、峰值 0.9 不变），只是换了个"放常量的地方"。

### 回归锚点

- IrisVision `.opencode/skills/irisvision-test` 的 `TestRunner` ㉚ 组新增 **46 条**：
  - 常量表（默认比例/按压缩放/节拍/时长/关键帧数量/Wobble 各节点角度/Nod 各节点位移/
    缓动函数取值/Spin 与 Flip 角度/涟漪比例与 alpha/光弧角度与 alpha/角色布局算式）；
  - `Piecewise` 越界与坏表防御；`ArcIntensity` 先升后降（14% 为峰）；
  - **控件转发锚点**：WinForms `KxIconButton` 默认值等于内核、超出上限/下限时按内核夹紧
    （防止控件里又偷偷写死一份）。

## V2.7.3（2026-12-12）WPF `KxIconButton` 接入跨栈动效内核（与 WinForms 同源）

> 来源：IrisVision V2.18.67 —— 与 V1.10.2 同一次改动，WPF 线版本单列。
> 共享内核本体见 `Kaleidoscope.UI/Shared/KxIconButtonCore.cs`（WinForms `Kaleidoscope.UI.WinForms.csproj`
> 与 WPF `Kaleidoscope.UI.csproj` 用 `<Compile Link>` 链接同一份源文件）。

### 改动范围

- `Views/KxIconButton.cs`：
  - 新增 `using System.Collections.Generic;` 与 `BuildKeyFrames(times, values, eases, duration)`
    （`KxIconKeyEase` → 线性 / `CubicEase.EaseOut` / `CubicEase.EaseInOut`，`FillBehavior.Stop`）；
  - `MotionDurationProperty` 默认值 → `KxIconButtonCore.DefaultMotionDurationSeconds`；
    `PlayClickMotion` 时长下限 → `MinMotionDurationSeconds`；Spin/Flip 角度 → `SpinDegrees`/`FlipDegrees`；
  - `PlayWobble` / `PlayNod` 改用内核关键帧表（不再手写 6/4 组 `LinearDoubleKeyFrame`）；
  - `PlayRipple`：时长 → `RippleMs`、缩放 `WpfRippleStartScale → WpfRippleEndScale`、
    峰值 → `WpfRipplePeakOpacity`；
  - `PlayArc`：时长系数 → `ArcDurationFactor`、总角度 → `ArcTotalDegrees`、
    峰值 → `WpfArcPeakOpacity`、点亮占比 → `ArcRiseRatio`；
  - `EnsureNudgeTimer` 间隔 → `NudgeMinIntervalSeconds + NudgeGapSeconds`。
- 模板与视觉不变：`Themes/Generic.xaml` 的 `PART_Glyph`/`PART_Arc`/`PART_Ripple` 结构、
  圆标尺寸与悬停光晕均未改动。

### 回归锚点

- 与 V1.10.2 共用同一组 `TestRunner` 断言（内核常量/纯函数 + WinForms 控件转发）。
- WPF 侧无宿主测试工程，验证方式 = `Kaleidoscope.UI.csproj` 两个 TFM（net472 / net8.0-windows）
  构建零 error；动效数值与接入前等价由内核断言锁住。

## V1.10.0（2026-12-12）`KxIconButton` 角色/等级文字 + `KxTitleBar` 双击最大化修复

> 来源：IrisVision V2.18.66 —— 用户要求"【登录】图标按钮登录后要像 RFIDPostPro 那样
> 显示账号等级并用颜色区分；这套能力沉淀进库、带开关，关掉时一点都不能变"；
> 同时反馈"自绘标题栏双击不切换全屏/小窗，原生标题栏是能切的"。

### 改动范围

- **`KxIconButton` 新增"图标 + 角色/等级文字"模式（默认关闭）**
  - `ShowRoleText`（默认 `false`）、`RoleText`、`RoleTone`、`RoleTextColor`、
    `RoleGlyphColor`、`HasRoleText`、`MeasureRoleLayout(int side)`、`MeasureRoleTextWidth()`。
  - 新增 `KxRoleTone` 枚举：`Muted=0`（灰）/ `Info=1`（蓝）/ `Warn=2`（橙），
    默认色全部走 `KxThemeTokens`（`Muted` / `Accent` / `StatusWarnStrong`），
    宿主可用 `RoleTextColor` 显式覆盖以对齐自己的主题色。
  - **关闭时**：绘制代码路径与 V1.9.0 逐像素一致（圆标居中、无文字、无布局偏移）；
    `MeasureRoleLayout` 原样返回 `side×side`。老宿主零影响。
  - **开启时**：圆壳直径 = 控件高度、**左对齐**（`cx = 1 + r`），文字画在圆壳右侧
    垂直居中；文字**不参与按压缩放**（画在 `g.Restore(shellState)` 之后）；超宽自动省略号。
  - **图标本体默认跟随角色色**（`RoleGlyphColor`，null = 同 `RoleTextColor`）：
    "橙色图标 + 橙色开发者"一眼可辨身份档位（用户实拍要求"Icon 的颜色也要同步变化"）；
    需要图标恒为品牌色的宿主显式赋 `RoleGlyphColor` 即可，两个属性互不干扰。
  - **控件不自己改尺寸**：宽度由宿主按 `MeasureRoleLayout(side)` 赋值——`KxTitleBar`
    的 `HostArea` 只按子控件 `Width + Margin` 累加，控件自行改宽会和容器排布打架。
  - 测量与绘制共用 `RoleTextGap = 6` / `RoleTextRightPad = 2` 同一套常量
    （`NoPadding | SingleLine`），保证"量出来的宽度"就是"画得下"。

- **`KxTitleBar` 双击最大化修复**
  - 根因：`OnMouseDown` 按下即 `ReleaseCapture + SendMessage(WM_NCLBUTTONDOWN, HTCAPTION)`
    进入系统拖拽/非客户区循环，第一下就被系统接管，WinForms 收不到 `DoubleClick`。
  - 改法：按下只记 `_dragPending` + `_dragStartScreen`；鼠标移动超过
    `SystemInformation.DragSize` 阈值才真正 `DragHostWindow`；`MouseUp` / `MouseLeave`
    清理待定状态。单击不移动 = 正常冒泡到 `OnDoubleClick` → `MaximizeToggle`。
  - 系统三钮（最小化/最大化/关闭）仍是按下立即执行，不受影响；
    `HostArea` 空白处与标题栏本体走同一套逻辑（新增 `MouseDown/Move/Up` 三个转发）。

### 为什么

- **能力放库、开关默认关**：`KxIconButton` 已被多个宿主使用，角色文字是"可选增强"，
  默认关闭才能保证既有界面的像素与行为不变；开关打开后的尺寸交由宿主决定，
  是因为标题栏/工具栏的排布规则各不相同，控件内部改尺寸必然与容器打架。
- **图标与等级文字同色**（用户实拍要求"Icon 的颜色也要同步变化"）：图标是入口锚点，
  但身份档位需要"一眼可辨"——橙人像 + 橙"开发者"、蓝人像 + 蓝"管理员"；
  需要图标恒为品牌色的宿主显式赋 `RoleGlyphColor` 即可，两属性互不干扰。
- **双击必须先等"移动阈值"**：非客户区拖拽循环一旦进入就吞掉后续鼠标消息，
  这是 WinForms 自绘标题栏做"双击最大化"的通用坑；延迟到超过拖拽阈值既保留拖窗手感，
  又让双击能正常到达 `OnDoubleClick`。

### 回归锚点

- IrisVision `.opencode/skills/irisvision-test`：
  - `TestRunner` ㉚ 组新增 11 条（`KxRoleTone.Muted=0`、默认不显示、默认 Muted、
    未开启测量正方形、开启后文字宽>0、高=边长、宽=边长+6+文字宽+2、
    **角色模式图标色默认跟随文字色**、**显式 `RoleGlyphColor` 只覆盖图标不改文字色**、
    清空文字按关闭、回到正方形）；
  - `UiProbe` ⑯ 组新增 15 条（角色文字 10 条：默认关闭/默认 Muted/未开启测量正方形/
    Warn≠Muted 色/开关+文字进入角色模式/宽度=图标+间距+文字且高=边长/离屏红色墨迹>8px/
    **圆标内图标同步角色色**/**显式 `RoleGlyphColor` 覆盖后圆标变蓝且红墨迹消失**/
    关闭后恢复正方形；标题栏双击 5 条：`_dragPending` 字段存在/按下进待定/
    未移动松开=普通单击且不最大化/`OnDoubleClick` 触发最大化）。

## V1.9.0（2026-12-12）新增圆形图标按钮族 + 24 网格图标库 + 标题栏三处扩展
> 来源：IrisVision V2.18.64 —— 用户要求"删掉原生标题栏、改自绘菜单栏，
> 【登录】【设置】两个文字按钮移到标题栏并改成 icon 按钮，图标要有点击动效，
> 参考 WPF 版已沉淀的那套；顺便把共用逻辑重新沉淀，减少冗余"。
### 改动范围

- **新增 `KxIconButton`（WinForms，对标 WPF `Views/KxIconButton.cs`）**
  - 圆形图标按钮：悬停主色柔光（14%）+ 描边（45%）+ 按下整壳缩 0.92 → 130ms 弹回 +
    点击涟漪（0.55r→r 扩散淡出）。
  - 四种语义动效与 WPF 版同名同形：`Spin`（+360°）、`Flip`（-360°）、
    `Wobble`（-14°→12°→-7°→0，时间节点与 WPF 一致）、`Nod`（0→2.2px→-0.4px→0）。
  - `ShowMotionArc`（Spin 附 90° 光弧）、`IsNudging`（提醒循环，点一次即停）、
    `BadgeVisible`（右下角状态圆点，用于"已登录"）、`GlyphColor/HoverGlyphColor/
    GlowColor/RingColor/RippleColor/BadgeColor` 全部可显式覆盖主题色。
  - 一个 15ms 的 UI Timer 统一驱动"动效/涟漪/回弹"三条通道；句柄销毁与 Dispose 时停表
    （不让 Timer 在句柄销毁后继续跑）。
- **新增 `KxIconGlyph` + `KxIconPaths`（24 网格线性图标）**
  - 12 个常用图标：User/Gear/Settle/Refresh/Check/Close/Minimize/Maximize/Moon/Sun/Search/Menu；
  - 只描边（基准 2.0、圆头圆角），`CreateScaled(glyph, box)` 等比缩放并居中；
    `StrokeWidthFor(size)` 让任意尺寸下线宽视觉一致（最小 1px）；
  - 内部缓存"24 网格原始路径"，对外返回克隆（调用方 Dispose），不共享可变对象。
- **`KxTitleBar` 三处扩展（默认值不改，老宿主零影响）**
  - `HostArea`（FlowLayoutPanel，懒创建）+ `AddHostItem(Control)`：宿主自定义控件区
    **右对齐排在系统三钮左侧**，标题文字可用宽度自动扣掉它；容器空白处仍可拖窗/双击最大化。
  - `SystemButtonForeColor` / `SystemButtonHoverColor` / `SystemButtonCloseHoverColor`：
    浅色标题栏（白/淡蓝）上原来的白色系统钮墨看不见，改由宿主给深色；
  - `MaximizeToggle`（`Func<Form,bool>`，返回 true=宿主已处理）+ `IsMaximizedProvider`：
    无边框主窗体不能用 `WindowState.Maximized`（会盖任务栏），由宿主用 `Bounds=工作区`
    接管，控件只转发点击并按宿主的真实状态画"单矩形/还原双矩形"。
### 为什么

- **图标按钮必须自绘**：原生 Button 的焦点虚线框、系统绘制边缘 Region 裁不掉；
  字体图标在不同机器字形不全、粗细不一、没法做几何动效（与 WPF 版同一结论）。
- **"动效绑定在控件里"**：WPF 版 2026-11-30 实机踩过"刷新按钮点了什么也没发生"——
  动效靠 EventTrigger 外部挂、命令与动效会脱节。本版沿用"OnClick 里统一播放"。
- **标题栏三处扩展都做成可选**：KxTitleBar 是弹窗标题栏的公共件（HJVision 等在用），
  不配新属性时行为与 V1.8.8 逐像素一致。
### 回归锚点

- IrisVision `.opencode/skills/irisvision-test`：`TestRunner` ㉚ 组（图标路径几何 11 条）、
  `UiProbe` ⑯ 组（图标/按钮/标题栏 21 条）、`smoke.ps1`（无系统标题栏 + 启动铺满工作区 +
  点自绘最大化钮变窗口化 + 再点回全屏）。

## V1.8.8（2026-12-11）新增 `KxPillInputConverter.SyncShellFor(TextBox)`：宿主重摆输入框后手动同步外壳

> 来源：IrisVision V2.18.58 报表窗筛选条改造。宿主把整行控件改成"按实际高度垂直居中 +
> 按右缘串联"后，SN 输入框的 TextBox 被挪位，**胶囊外壳却留在原处**——胶囊与文字错位。

### 改动范围

- `KxPillInputConverter` 新增公开静态方法 `SyncShellFor(TextBox tb)`：
  - 按"外壳记录的目标对象"找到对应 `KxPillShell`，调内部 `SyncShellBounds` 重算一次；
  - 未套壳 / 已释放 / 内部异常一律安全返回 `false`，不抛。

### 为什么

- 外壳几何平时**只在 `TextBox.Resize` 时自动同步**（`ApplyShell` 里挂的回调），
  那只覆盖"尺寸变了"，**不覆盖"位置变了"**。宿主在布局阶段重摆输入框属于后者。
- 不把这段逻辑交给宿主自己算：壳的宽高涉及缩放比反推、内缩量、视觉下限一整套规则，
  宿主重算必然与库漂移（V2.18.43 报表窗"壳被撑到按钮上"就是这个坑）。
  库里只暴露"重新同步一次"这一个动作，宿主不碰任何几何公式。
- 方法**幂等**：未缩放时结果与套壳时的设计矩形完全一致，重复调用无副作用。

## V1.8.7（2026-12-11）输入框"太矮/文字偏上"根治 + 按钮边缘杂色 + 毛玻璃遮罩开关

> 来源：IrisVision V2.18.55 / V2.18.57 三处用户实拍——
> ① "输入框 height 太小了，软件里很多这种输入框都有这个问题"；
> ② "按钮的边缘有杂色，很多这种按钮都有"；
> ③ 按需关闭全屏毛玻璃（后又按要求恢复默认开启）。

### 改动范围

- **`KxPillInputConverter`：新增视觉下限 `MinShellHeight = 32`**
  - 壳高 = `max(宿主设计高 × 缩放比, 32, 字高 + 12)`；低于下限时**只加高壳、不动文本框**。
  - 根因：设计器里大批框只写 25px（96DPI 下系统 TextBox 自然高），与工程 34~48px 的按钮
    并排就是"一条细线"。这不是缩放算错，而是**设计原始高度就偏矮**。
  - 32 与工程最小号按钮（35px）协调，在设计器 25px 框上只长高 7px，四周净距够。
- **`KxPillInputConverter.SyncShellBounds`：缩放基准从"高度"改为"宽度"**
  - 单行 `TextBox` 高度**恒等于字体自然高、完全不随 `Control.Scale` 变化**
    （实测 1.25 倍下宽度 280→350、高度始终 20）。旧实现 `s = tb.Height / BaseTextBoxHeight`
    恒等于 1，壳永远停在设计高 23px —— 这才是"输入框比按钮矮一半"的**真正主因**。
  - 改用 `s = tb.Width / BaseTextBoxWidth`（新增字段 `BaseTextBoxWidth`）；
    高度基准仅作缺失兜底。**不要再改回按高度算**。
- **`KxPillInputConverter`：居中模式下文本框高度钉死在字高（新增 `CenterText`）**
  - `Control.Scale` 会把框高 18→22（凭空多 4px），而单行框文字恒定**顶部对齐**
    → 多出的空白全堆在下方 → 文字贴上边。改高度时同步把 `(旧高-新高)/2` 补到 `Top`，
    保证文字视觉中心不动；幂等（第二次调用增量 0）。
- **`KxPillInputConverter.ApplyShell`：绝不处理"表格/列表内部编辑控件"**
  - `DataGridView` 单元格编辑框、`ListView`/`TreeView` 重命名框都是系统临时生成的 TextBox。
    套壳会撑破单元格、并在编辑结束后留下幽灵色块。判据走**父链**
    （`p is DataGridView || ListView || TreeView`），比"看坐标是不是 (2,2)"可靠。
- **`KxPillButton.OnPaint`：开头先铺父容器底色（修"按钮边缘杂色"）**
  - 根因：抗锯齿时圆角边缘像素是"胶囊色 × 覆盖率 + **底层色** × (1-覆盖率)"的混合；
    底层若从未被填充，混进去的是**双缓冲位图的未初始化内容**（DIB 初值不定，实测暗灰蓝）
    → 端头一圈暗色带（主按钮边缘实测 26,76,110 / 45,133,192，脏像素占 45.3%）。
  - 修法 = 先铺 `KxThemeTokens.ResolveOpaqueBackColor(Parent, BackColor)` 再画胶囊本体。
    铺**父色**而非 BackColor：圆角外本来就该透出父色，铺 BackColor 会把四角也填上。
  - ⚠️ 两条踩过的坑：① 本控件设了 `AllPaintingInWmPaint`，Button 的 WndProc
    **根本不调用 `OnPaintBackground`**（实测调用次数恒 0）——写在那里完全不生效；
    ② 铺底前必须 `SmoothingMode.None`，否则 `FillRectangle` 边界也被 AA 混合
    （`KxCloseButton` 实测左边缘出现 1px 浅色竖线）。
  - 实测修复后脏像素 **45.3% → 0.0%**。
- **`KxFrostDialog`：新增 `FrostOverlayEnabled`（默认 `true`）**
  - 置 `false` 时 `ShowDialog` 早退为原生 `dialog.ShowDialog(owner)`：**不创建遮罩窗、
    不截屏、不淡入**，弹窗照常模态显示、尺寸/事件零变化。
  - 与 `KxFrostForm.FrostEnabled` 的区别：那个是"遮罩窗自己还要不要画模糊图"
    （关了仍是全屏纯色遮罩）；本属性是"**要不要遮罩这层窗**"。
  - IrisVision V2.18.55 曾按现场反馈关掉（盖住产线界面/老机器延迟/远程桌面糊成一片），
    V2.18.57 又按要求恢复默认开启——**默认值保持 `true`，宿主需要时才显式关**。
- `Kaleidoscope.UI.WinForms.csproj` 版本 1.8.6 → 1.8.8（V1.8.7 与 V1.8.8 同批改动，
  1.8.8 只多一个公开入口，合并到同一提交）。

### 为什么

- **"输入框太矮"与"文字偏上"是同一件事的两面**：框被 `Control.Scale` 放大后比字高，
  而单行框文字顶部对齐，多出来的空白全在下方。只加高壳不钉死框高，文字照样贴顶。
- **按钮边缘杂色不是配色问题**，是"抗锯齿混合到了未初始化位图"。这一条对任何
  自绘圆角控件都成立（`KxCloseButton` 早就在 OnPaint 开头铺底，只是当时没推广到按钮）。

### 兼容性

- `MinShellHeight` 让设计器 25px 的框长高到 32（+7px）；IrisVision 侧已逐窗体普查净距
  （V2.18.55），不会压邻居。
- 未加高的普通单行框仍走 `centerText` 判据（`壳高 >= 字高 + 8`），行为可预期。
- `FrostOverlayEnabled` 默认 `true` = 与 V1.8.6 行为一致，老宿主无需改动。

### 回归锚点

- IrisVision `.opencode/skills/irisvision-test` 的 `UiProbe`：⑨ 组（字体所有权）、
  ⑫ 组（NumericUpDown 左框不被套壳盖）、⑭ 组（壳不缩水 + 上下留白差 ≤2px）、
  ⑯ 组（按钮边缘脏像素，离屏调 `OnPaint` 取像素）、V2.18.58 组（筛选条紧凑档）。

## V1.8.6（2026-12-11）输入框文字垂直居中真正生效（两轮返工：先修壳内居中、再修正"自然高度"取值）

> 来源：IrisVision V2.18.51 用户**第二次**实拍——"还是没有上下居中对齐，你看看账号密码的输入框"。
> 首轮把文本框缩到"自然高度"并在壳内居中（框与壳上下留白 10/10 已正确），但**文字在文本框
> 内部仍偏上**：`naturalTextHeight` 取的是 `BorderStyle=FixedSingle` 的 `PreferredHeight`
> （10pt 雅黑 = **25px**），而单行 TextBox 去掉边框后的文字真实高度 = `PreferredHeight` =
> `Font.Height` = **18px**。框比字高 7px、文字又**恒定顶部对齐** → 空白全落在下方，
> 视觉上还是"文字贴上边"。

### 改动范围

- `KxPillInputConverter.ApplyShell`：
  - 文本框只占**去边框后的真实字高**、在壳内垂直居中；壳保持宿主设计高度（34×scale）；
  - **`tb.BorderStyle = BorderStyle.None` 上移到取自然高之前**，随后
    `naturalTextHeight = tb.PreferredHeight`（实测 10pt 雅黑 = 18px = `Font.Height`）；
  - 居中阈值 `bounds.Height >= naturalTextHeight + 8`：以 None 的 18px 为基准时，
    普通 25px 单行框（25 < 26）继续走旧几何，否则全工程普通输入框都会被压成 18px
    文字区（无谓回归）；
  - 位置按 `(框高 - 文本高) / 2` 居中；多行框（`Multiline=true`，如开发者模式日志区）
    与 `Dock=Fill` 框显式排除，几何不变；
  - 壳几何由 `KxPillShell` 的 `BaseTextBoxHeight / BaseHeight / BaseInset` 三个基准 +
    `s = tb.Height / BaseTextBoxHeight` 反推（`SyncShellBounds`），
    `UiLayout.FitDialog` 反复缩放幂等、不双重放大（`GetScaledBounds` 仍返回当前 Bounds，
    壳不参与外部 `Control.Scale`）。
- `Kaleidoscope.UI.WinForms.csproj` 版本 1.8.5 → 1.8.6。

### 为什么

- **不能只加高框**：单行 TextBox 的文字绘制原点由系统固定，控件变高不会让文字下移；
  `Padding` / `EM_SETRECT` 对单行框无效（实验坐实）。
- **不能直接缩壳**：V2.18.49 的"壳高 = 框高 + 4"依赖框被显式加高；框改回自然高度后
  壳会跟着缩到 29，又回到"输入框太矮"。故壳高固定取宿主设计值，文本框在壳内居中。
- `PreferredHeight` 是"刚好装下文字"的高度，比它高的部分全部堆在文字下方；
  FixedSingle 的 25px 含边框与内边距，是"控件自然高"、不是"文字高"，两者混用
  就会让文本区永远多出 7px 空白。

### 兼容性

- 未加高的普通单行框（≈25px）`centerText=false`，走原几何，逐像素零差异；
- 多行框与 `Dock=Fill` 框显式排除，几何不变。

### 回归锚点

- IrisVision `.opencode/skills/irisvision-test` 的 `UiProbe` ⑭ 组：
  壳不缩水（≥ 文本区高 + 8）、文字在壳内上下/左右留白差 ≤2px、
  **文本区高 ≤ Font.Height+6**（1.25 倍缩放后 22 ≤ 24；首轮口径的 31 会被当场抓出）。

## V2.7.2（2026-12-10）KxLiquidGlassBar 磨砂层说明修正：透过率由玻璃填充 alpha 决定

> 背景：Sinan v0.1.11 把导航条改成覆盖式悬浮后，发现 V2.7.1 的注释把"磨砂与玻璃填充
> 的职责"写反了，导致宿主按注释调参反而越调越白。本次只改注释与默认值说明，
> **算法与绘制顺序不变**（磨砂仍在玻璃填充之下、胶囊之上）。

### 修正的核心认知（宿主调参必读）

磨砂层是**不透明的背后内容快照**，玻璃填充是**半透明白**。两者叠加的合成公式是：

```
最终像素 = 磨砂(内容) × (1 - a玻璃填充) + 玻璃填充色 × a玻璃填充
```

所以"能不能看见背后内容"**完全由玻璃填充的 alpha 决定**，与磨砂自身的
`FrostOpacity` 几乎无关：

- V2.7.1 的注释写"`FrostOpacity` 默认 0.55、别设 1，否则变成背景截图"——
  这条在"玻璃填充近不透明"时成立，但一旦宿主把填充降到 30%，磨砂设 1.0
  才是对的（磨砂给全量内容，填充只做提亮）。**正确做法是两者一起看**：
  先定"想要多透"（填充 alpha），再让磨砂给全量内容。
- 磨砂的 `TintArgb` 是**叠在模糊内容上的雾化色**。库默认档 α90 白是给
  "整窗磨砂弹窗"用的（弹窗背后没有需要辨认的内容，雾化越白越干净）；
  浮在**可读内容**上的导航条应传 `TintArgb=0`，只模糊不叠色，
  否则白雾再叠一层，背后内容只剩不到 1/3。

### 宿主侧配套（Sinan v0.1.11）

- `FrostSource` 指向 `PageHost`（页面内容本身），不再指整窗背景层——
  指向背景层只能拍到留白与柔光斑，磨砂没有内容可透。
- `FrostSettings` 显式传 `TintArgb="0"` + `Radius="5"`；`FrostOpacity="1"`。
- `Brush.NavGlass` 从 96% 白降到 ~30% 白，内容透出率从 4% 提到约 70%。

## V2.7.1（2026-12-10）KxLiquidGlassBar 补真磨砂 + 双层边界：把"看不出来是玻璃"治掉

> 背景：宿主 Sinan v0.1.9 上线底部液态玻璃导航后，用户实机反馈"看不出来是液态玻璃"。
> 排查结论是**接上了但三层叠加全都太弱**，不是控件没生效（滑动胶囊一直是好的）：
> ① `Brush.GlassBgStrong`（56% 白）叠在 `#FBF6EE` 上合成 rgb(253,251,248)，
> 与底色只差 2~10 个色阶——1x 屏上肉眼不可见；
> ② 只有一条纯白 1px 边，白底上等于没有边界（设计稿是"暖棕外圈 + 白色内高光"双层）；
> ③ 全程零 Effect（ClearType 红线）导致**完全没有阴影**，玻璃贴在背景上，没有悬浮锚点。
> 另有一条根因：WPF 没有 `backdrop-filter`，V2.7.0 只有"玻璃的形"，没有"透过玻璃的内容"。

### 新增：真磨砂背景（WPF 版 backdrop-filter）

- 三个新依赖属性：
  - `FrostSource`（`FrameworkElement`）：磨砂取样源。传**导航条背后的内容元素**。
  - `FrostSettings`（`KxFrostSettings`）：模糊参数；null 时按 `GlassFill` 的平均亮度
    自动判深浅，取 `KxFrostSettings.ForTheme`（浅色偏白 α90 / 深色深蓝黑 α100）。
  - `FrostOpacity`（默认 **0.55**）：磨砂层不透明度。**不要设 1**——磨砂全不透明会把
    玻璃填充完全盖住，导航条变成"背景截图"（背后是白卡片就白、橙光斑就橙，割裂感极强）。
  - `FrostBackdrop`（`Brush`）：取样打底色。**必须给不透明色**（通常传页面底色）。
- 重截时机：`Loaded`、源元素 `SizeChanged`、源元素 `ScrollChanged`（纵向位移/内容高度变化）、
  自身 `Arrange` 尺寸变化。全部合并到一次 `DispatcherPriority.Render` 排队执行，
  同一消息泵内多次请求只截一次（切页会连着触发多次，同步截会把切页拖慢几百毫秒）。
- **防"磨砂套磨砂"**：截取期间临时把本控件 `Opacity` 置 0 再截，截完立刻恢复；
  同时 `DrawFrost` 用 `_capturingFrost` 跳过绘制（双保险）。否则快照会把上一次的
  磨砂层也拍进去，形成脏圈。
- 绘制顺序（重要）：**下沉柔影 → 磨砂层 → 玻璃填充/外圈/亮边 → 选中胶囊**。
  影子必须在磨砂之下，否则被不透明磨砂盖掉。

### 新增：设计稿的两层边界

- `RingBrush`：暖棕细外圈（设计稿 `--glass-ring`，浅色 `rgba(180,120,60,.12)`）。
  画在填充之外 0.5px。**白底上只有白边等于没有边**，这一圈是"玻璃有厚度"的关键。
- `ShadowBrush`：下沉柔影（设计稿 `box-shadow: 0 12px 34px rgba(120,72,20,.14)`）。
  用 **9 层递减 alpha 的圆角矩形**手绘模拟（向外扩 9px、整体下移 3px），
  **不用 `DropShadowEffect`**——Effect 会把整棵子树渲染到离屏位图，位图面不支持
  ClearType，导航文字立刻发糊（与宿主 `desktop/AGENTS.md` 4.3-3 同一条红线）。
  纯矢量叠加在 1x 下看不出层间接缝，且一次冻结缓存、零运行时代价。

### 新增：`KxWpfFrost.TryCreateRegionBackdrop`（区域版磨砂）

- 签名：`TryCreateRegionBackdrop(element, regionInElement, settings, backdropFill)`。
- **为什么需要区域版**：常驻悬浮条只要自己背后那一条 60px 高的磨砂底。
  用既有 `CreateBackdrop` 渲染整个主窗（1440×900）再裁，等于白算 90% 的像素。
  区域版用 `VisualBrush` + 绝对坐标 `Viewbox` 把指定区域一比一搬到"区域大小"的画布上，
  渲染量降到 1/10 以下。
- **`backdropFill` 是必需的**（这是本次踩到的真 bug）：`RenderTargetBitmap` 渲染
  透明区域得到**透明黑**（RGB=0, A=0）；模糊内核在非预乘 BGRA 空间做平均，
  透明像素的 RGB=0 会把平均值拖暗，叠磨砂色后再混合 → **玻璃条变成深灰**
  （背后恰好是页面底部空白时最明显）。先铺一层不透明页面底色即可根治。
- 区域先与元素实际范围求交：悬浮条可能探出容器（负 margin / 超出底部），
  `Viewbox` 越界会把内容缩扁。

### 兼容性

- 纯新增：不设 `FrostSource` 时行为与 V2.7.0 完全一致（纯色玻璃，零位图、零开销）。
- 不设 `RingBrush`/`ShadowBrush` 时不画外圈/影子（`BuildGlassCache` 里两个 `if` 短路）。
- 新增 `_shadowCache` 与 `_glassCache` 分离，玻璃缓存重建时机不变。

### 宿主侧配套（Sinan v0.1.10）

- 新增主题键 `Brush.NavGlass`（明：96% 白 → 极浅暖尾；暗：深棕比底色亮一档）、
  `Brush.NavShadow`（明 `#24784814` / 暗 `#66000000`）。
- `MainWindow.xaml`：`GlassFill` 换 `Brush.NavGlass`，补 `RingBrush` / `ShadowBrush` /
  `FrostBackdrop` / `FrostSource`（指向整窗背景层 `MeshLayer`）。
- **布局保持"页面 `*` + Dock `Auto`"独立两行**，不做覆盖式：覆盖会违反
  `desktop/AGENTS.md` 4.4（详情页主操作曾被 Dock 遮住），且背后是白卡片/橙光斑时
  玻璃左右割裂、文字发浅。磨砂在这里的作用是"让玻璃内部有真实的背景色偏移"，
  而不是"透出滚动内容"。

## V2.7.0（2026-12-08）新增 KxLiquidGlassBar：液态玻璃导航条（玻璃底 + 弹簧滑动选中胶囊）

> 背景：宿主 Sinan 的底部导航原来是 `KxCapsuleBorder` 里放一排 `KxNavButton`，选中态是按钮
> 自己的背景色——切页时"整块瞬间跳过去"，没有 Apple Liquid Glass 的连续感（用户点名要
> glisse 那种效果）。WPF 没有 CSS `backdrop-filter`，但 glisse 的核心其实不是模糊，而是
> ① 一块固定的半透明玻璃底；② 一颗弹簧驱动的选中胶囊，移动时像液滴一样被拖拽/拖长；
> ③ 按住时胶囊放大抬升成透镜、松手回弹。这三件事在纯 WPF 合成层可以做到零 Effect、零位图。

### 新增 `KxLiquidGlassBar`（`Views/KxLiquidGlassBar.cs`）

- **形态**：`Panel` 派生，专供 `ItemsControl.ItemsPanel`（横向排列、垂直居中、不换行不等分）。
  玻璃底与选中胶囊都画在 `OnRender` 里，导航按钮只负责 hover/文字状态。
- **用法**：`ItemsPanelTemplate` 里写 `<ui:KxLiquidGlassBar GlassFill=… GlassStroke=… ActiveFill=…
  ActiveRim=… ContentInset="9,7" ItemSpacing="4"/>`；`ItemTemplate` 里的导航按钮绑
  `ui:KxLiquidGlassBar.IsActive="{Binding IsActive}"`，并把 `KxNavButton.ActiveBackground`
  设为 `Transparent`（否则按钮自己的选中底色会盖住滑动胶囊）。
- **玻璃底**：半透明填充 + 1px 亮边 + 顶缘内高光（颜色从宿主注入的 `GlassStroke` 派生，
  库内零主题键、不写死白色）。整块缓存为冻结 `DrawingGroup`，只在尺寸/刷子变化时重建。
- **选中胶囊**：`ActiveFill` 填充 + 从 `ActiveRim` 派生的顶部柔光 + 1px 亮边。
  位置与宽度两路弹簧（与 glisse `spring.ts` 的解析解逐行同构，位置 `stiffness=1024/damping=58.9`，
  宽度稍软 `760/52`，切换不同宽度 tab 时会被"拖长"再回弹）；按住选中项再做 1.06 倍
  抬升（`LiftScale` 可调），松开回弹。
- **性能三条硬约束**（实测数据见下）：
  1. 玻璃底冻结缓存，动画期间零重建；胶囊刷子全部预生成并冻结，每帧零刷子分配，
     只画 2~3 个圆角矩形（纯绘制，不触发布局）；
  2. 全程零 `Effect`（不挂 `DropShadowEffect`/`BlurEffect`），文字保持 ClearType；
  3. 弹簧只在动画进行中订阅 `CompositionTarget.Rendering`，收敛后立即退订——静止零空转。
- **动效总闸**：`AnimationsEnabled=false` 或系统关闭窗口动画时全部直接吸附（省电路径）。

### 两条必须记住的坑（同类自绘容器直接照此办理）

1. **作为 `ItemsPanel` 的 `Panel` 绝不能自带额外视觉子层**。最初把胶囊做成独立
   `DrawingVisual`（重写 `VisualChildrenCount`/`GetVisualChild`），放进
   `ItemsControl.ItemsPanel` 立刻抛「ItemsPanelTemplate 的 VisualTree 必须是单个元素」。
   换程序集/BAML/自定义 Panel 对照排查两小时后，从 .NET 源码定位到真因：
   `ItemsPresenter.OnApplyTemplate()` 会做 `GetVisualChild(0) as Panel` 且
   `VisualTreeHelper.GetChildrenCount(panel) > 0` 即抛 `SR.ItemsPanelNotSingleNode`——
   它要求模板应用瞬间 ItemsPanel **一个视觉子元素都没有**。胶囊只能画在 `OnRender` 里
   （绘制内容不参与 `VisualChildrenCount`）。
2. **`CompositionTarget.Rendering` 不是无条件 60Hz 时钟**。它由渲染脏区驱动：窗口完全
   静止时渲染线程会跳过帧，即使已订阅也收不到回调。本项目第一版就踩了——布局微调把同一
   矩形又报一遍时 `EnsureTicking()` 挂上订阅，但没有任何脏区 → 永远等不到帧，
   `_ticking` 卡 true；下一次切页时 `EnsureTicking()` 直接 return 不再重绘 → 胶囊卡在旧位置。
   修法：① `EnsureTicking()` 里先 `InvalidateVisual()` 制造首帧脏区，`OnRendering` 每帧
   重绘把脏区续上形成自持循环；② 目标与当前值已在静止阈值内时直接对齐并停表，
   不订阅（`IsPillAtRest()`，带速度判据防高速经过目标点误判）。

### 性能实测（宿主 Sinan，1440×900，16 逻辑核）

| 指标 | 修复前（空转订阅） | 修复后（静止） |
| --- | --- | --- |
| 进程 CPU（`dotnet-counters`，全机） | 1.2% | 0 ~ 0.2% |
| 分配率 | ~2.9 MB/s | 24 ~ 65 KB/s |
| Gen 0 GC | 1 次/秒 | 0 次/秒 |

- 另有独立验证工程用反射读控件私有状态断言：首帧 `_ticking=false`；切换后 50ms
  `_ticking=true` 且胶囊在两项之间；1.25s 后 `_ticking=false` 且 `pillX==target`；
  再静置 800ms 仍为 false（无僵尸订阅）。全部 PASS 后删除临时工程。

### 兼容性

- 纯新增控件，不改任何现有控件/样式/键板；`KxNavButton` 仅作为子项使用，零改动。
- 目标框架跟随库现有配置（`net472;net8.0-windows` 及宿主注入的 TFM）。

## V1.8.5（2026-12-08）通用标题栏控件 `KxTitleBar`（0° 横向渐变，替代各处手写 Paint）

> 需求来源：HJVision V4.4.466 —— 项目里三套标题栏渐变各自手写（SunnyUI 标题区覆盖层、
> 存图浏览窗、脚本编辑器窗），45° 对角渐变在宽条/全屏时右半截断层（V4.4.461 血泪），
> 且配色/图标/字体每次改都要多处同步。统一收敛到库控件，一套 API 覆盖三种用法。

### 能力

- **渐变**：默认 0° 横向（`GradientAngle=0`，宽条/全屏不会断层）；`GradientFrom`/`GradientTo`
  可空——不设读 `KxThemeTokens` 语义色；也支持 `GradientResolver` 按宿主状态动态取色
  （主工程深浅主题切换用）。
- **文本**：`Title`/`Subtitle` 主副标题（`AutoHeight=true` 自动撑高），`TitleFont`/`SubtitleFont`
  字体 Size 是**点**单位（GDI 自动按 DPI 换算，控件内部不再乘 `DpiScale`）；`AutoTitleFromForm`
  从宿主 `Form.Text` 取标题，`AutoParseFormTag` 解析 `Form.Tag` 的 `Key=Value;` 片段
  （如 `Glyph=Shield;Sub=配置`）。
- **图标**：`Glyph` 15 种内置 GDI+ 图标（复用 `KxTitleGlyph`）+ `GlyphImage` 自定义图片 +
  `ShowGlyphBadge` 右下角状态点 + `ShowLeadingMarker` 白色 12×12 圆角小方块（无图标时的极简装饰）。
- **系统按钮**：`ShowSystemButtons` 一键内置 最小化/最大化/关闭（`ShowMinimizeButton` 等可单独关、
  `SystemButtonWidth` 定宽），标题栏空白区拖动移动窗体、双击最大化/还原
  （`AllowDragMove`/`AllowDoubleClickMaximize`）；不要内置按钮时关掉，自己往控件里 Add 子控件即可
  （`Dock=Right` 照常工作）。
- **细节**：`BarHeight`/`AutoHeight`/`DpiScale` 尺寸三件套；`LeftInset`/`RightInset` 内边距；
  `ShowBottomDivider` 底部 1px 半透明分隔线；`TitleColor`/`SubtitleColor`/`DividerColor`/
  `MarkerColor` 全可覆盖，默认色跟随主题。

### 迁移

- `KxDialogChrome` 内部的私有 `ChromeBar` 已删除，改用 `KxTitleBar`（同一套渐变/图标/系统按钮，
  少一份重复实现）。
- `KxThemeTokens.CreateTitleBrush` 角度 45° → 0°（对角渐变的水平投影只有 (W+H)/2，
  宽条标题栏右半截必成纯色）。

## V1.8.4（2026-12-07）修复 `KxRoundPath` 三个矩形入参入口丢失位置（X/Y）

> 背景：宿主（HJVision）V4.4.450 起把 `AppTheme.RoundRectPath` 转发到 `KxRoundPath.RoundRectPath`，
> 但本库该入口只取 `rect.Width/Height` 后从 (0,0) 起笔，**完全丢弃 `rect.X/Y`**。
> 后果是"凡是传非零坐标的圆角绘制全部漂到控件左上角"：标题图标的小图块框跑到窗体角上、
> 顶栏预览的渐变胶囊贴左上角、表格单元格右缘的状态徽标底画到了左边——多处界面错位
> 都指向这一个根因。V1.8.4 把位置语义补齐，与 HJVision 原版（AddArc 用 r.Left/Top）对齐。

### `KxRoundPath` 矩形入参入口补齐平移

- `RoundRectPath(Rectangle, radius)`、`CapsulePath(Rectangle, maxRad)`、`InnerPath(Rectangle, …)`
  三个入口统一走新增的私有 `TranslateTo`：矩形不在原点时把路径平移到 `rect.Left/Top`，
  在原点时零开销直返；空尺寸退化的占位矩形也按 `rect.X/Y` 落位。
- 库内调用方（`KxPillButton` / `KxPillInput` 等）传的都是 (0,0,W,H)，行为不变；
  只有真正传坐标的调用恢复正确。**该修复对 WPF 侧无影响**（WPF 不用 GraphicsPath）。
- 程序集版本 `1.8.3 → 1.8.4`（`Kaleidoscope.UI.WinForms.csproj`）。

## V2.6.5（2026-12-07）弹窗屏幕适配：`KxScreenFit` + 自动适配 + 隐式键冲突实测纠正

> 背景：宿主 HJVision-WPF 同步原版 V4.4.456"全部页面/弹窗屏幕适配"——现场 1366×768 /
> 1024×768 工控机上，数据中心（1032×930）、存图浏览（1180×760）、业务流编排（1368×720）
> 等弹窗超出屏幕，底部"保存/确定"被裁、右侧列看不见（WinForms 原版同诉求，那侧做的是
> UiLayout 缩放 + 45 窗 TableLayoutPanel 化）。WPF 侧内容本身按 Grid 行列自适应，缺的是
> "窗口整体按屏幕等比缩小"这一层，于是下沉为库能力。

### 新增（`Kaleidoscope.UI/Views/KxScreenFit.cs`）

- **L1 窗体尺寸适配工具类**，常量与算法口径照搬宿主 WinForms 原版 `SubClass/UiLayout.cs`：
  `MinScale=0.80`（字体可读下限）/`MaxScale=1.25`/`ScreenMargin=0.02`（四周留白）。
  API：`ScaleFor(工作区,设计尺寸)` 纯函数、`FitDialog(window, allowUpscale)`（幂等，
  ConditionalWeakTable 记状态）、`WorkingArea`（Owner 屏→自身屏→鼠标屏，绝不写死主屏）、
  `ClampToScreen`、`GetAppliedScale`。
- **`WorkingAreaOverride` 注入口**：回归探针/目检 harness 注入 1366×728 假工作区，
  不需要真把显示器切到小屏。
- `KxShellInterop` 补 `TryGetWorkingArea` / `TryGetWindowRect`（选屏策略与 Win32 取数收口，
  结构体/P-Invoke 全库仍只此一份）。

### 新增（`ChromeDialogWindow`）

- **自动适配**：`KxShellDefaults.AutoFitToScreen=true` 时，基类在 `OnSourceInitialized`
  （句柄已建、ShowWindow 之前）自动走 `KxScreenFit.FitDialog`——对应宿主 WinForms 原版
  `ThemeDialogForm.OnLoad` 统一调用，派生窗零改动。
- **内容等比缩放**：内容槽 `ContentPresenter` 挂 `LayoutTransform(ScaleTransform)`——内容按
  设计尺寸布局（像素级排版零改动、宿主 51 窗 XAML 一行不动），整体缩放后落进变小的窗口；
  鼠标命中由布局系统自动逆变换。HwndHost（VisionPro 显示区等）随之被子 HWND resize
  （宿主回归探针 SF51 实测比例一致）。标题条/三钮是固定像素不缩（对应原版"Sunny 35px
  标题栏不随 form.Scale"）；最大化时变换归 1、还原恢复。
- **`UseAutoFitDialog` 派生类钩子**（缺省 true）：自带自适应体系的窗 override 返回 false
  退出（对位原版同名开关，宿主开发者面板/按内容改尺寸的窗用）。
- `KxShellDefaults.AutoFitToScreen`（缺省 false=现有宿主行为一字不变）。

### 修复（实测纠正一条错误注释，4 个宿主窗因此打不开）

- **原注释"OnInitialized 时 XAML 已解析完，子类再声明同名隐式样式也不炸"是错的**：
  net472 上 `OnInitialized` 在 `Application.LoadComponent` 起步处触发，**早于**窗口
  `Resources` 的 BAML 延迟加载（打点实测：进入 OnInitialized 时 `Resources.Count=0`）。
  基类注入七类隐式键后，XAML 的 `Window.Resources` 被赋 `DeferrableContent`，
  `ResourceDictionary.SetKeys` 逐键 `Add` 时与注入键重名即抛"已添加项"。
  宿主 HJVision 的存图浏览/使用说明/片段库/软件主设置四窗因此开窗被 catch 吞掉、
  表现"点了没窗"（潜伏 17 天，V0.9.85 删冗余声明修复）。
  **红线写进 `ChromeDialogWindow` / `KxShellDefaults` 注释：弹窗 XAML 禁止声明与注入键
  重名的隐式样式**；宿主侧有静态探针锁死（W25 SF02）。

### 兼容性

- 未开 `AutoFitToScreen` 的宿主（CureLine / CureStation / RFIDPostPro 等）行为一字不变：
  不缩放、内容槽无 LayoutTransform、`Width/Height` 原样。
- 程序集版本 `2.5.3 → 2.6.5`（`Kaleidoscope.UI/WPF/Kaleidoscope.UI.csproj`；
  V2.6.0~V2.6.4 条目此前未同步该字段，本轮一并补齐）。


> **本文件自 V1.0.0（Kaleidoscope 库抽取之日）起记，只记录 Kaleidoscope 仓库自身的改动。**
> 更早的 V2.14.26 及以前版本均为 CommandCenter 原项目的历史记录（窗口徽标、点位配置、
> 产品型号弹窗等界面功能，与 Kaleidoscope 库代码无关），**不随本仓库迁移**；其中通讯相关的
> 血泪背景（PLC 从站释放 V2.14.23、相机判定即写 V2.13.7、PW 同程序号跳过 V2.14.19、
> 存图清理防误删 V2.14.12 等）已沉淀在 `AGENTS.md`「已知通讯关键点」（位于仓库根），需要
> 原始完整记录时查原 CommandCenter 项目的 CHANGELOG.md。

## V1.8.3（2026-12-06）输入框套壳不再吃 NumericUpDown/ComboBox 的内部编辑框（修"数字框左侧边框被遮挡"）

> 来源：IrisVision V2.18.46 用户实拍——"系统配置"页"显示窗口行/列"两个数字框
> **左侧边框整条消失**（顶/底/右都在，唯独左边没有），小窗放大后必现。
> 定位：`KxPillInputConverter.ApplyAll` 递归收集控件树时，把 NumericUpDown 内部的
> 系统编辑框 `UpDownEdit`（继承自 TextBox）也当成"宿主摆放的独立输入框"套了圆角壳。

### 改动范围

- **`KxPillInputConverter.ApplyShell` 增加父容器判定**：
  `if (parent is UpDownBase || parent is ComboBox) return false;`
  - **为什么必须跳过**：壳的几何是 `Left = tb.Left - inset`、`Width = tb.Width + inset*2`，
    对独立输入框是把壳"包"在框外；但 UpDownEdit 在 NumericUpDown 内部坐标只有 0~2，
    减掉 inset（13~19px）后壳左缘**跑到父控件左边界外十几像素**，白色不透明底
    把 NumericUpDown 自己绘制的左竖线整条盖成白色（右侧不出问题：壳右缘恰好与原
    UpDownEdit 右边界重合，落在箭头列左侧）。
  - **为什么"平时看不见、一放大就中招"**：默认 9pt 时 UpDownEdit 高 13px，被
    `tb.Height < 16` 的"太小不套"挡掉；IrisVision 的 `UiLayout.FitDialog` 在
    1366×768 等档位放大到 1.25 后 Edit 高 21px ≥ 16，套壳立刻生效 →
    表现成"只有某台机器 / 某档分辨率才丢边框"。
  - **ComboBox 一并跳过**：它的编辑框是原生子窗口，但 DropDown 风格在部分主题下会
    暴露内部 Edit（同类风险，一次性掐掉）。

### 回归锚点

- IrisVision `.opencode/skills/irisvision-test`：
  - `TestRunner` ㉖ 组新增"NumericUpDown 内部编辑框不套壳"——用 14pt 字体把 Edit
    撑到 24px，稳定复现高风险场景；断言子控件数量不变、无 `KxPillShell`、Region 仍为 null；
  - `UiProbe` ⑫ 组在**真实 SettingsForm**（已过 FitDialog）上断言
    `nudRows` / `nudCols` / `nudPlcPort` 内部均无 `KxPillShell`。

## V1.8.2（2026-12-06）毛玻璃默认改按需刷新（修"背景一直闪 + 截图时弹窗消失"）

> 背景：IrisVision V2.18.45 用户实测两条硬反馈——"**这个页面和上一级页面打开后背景一直闪**"
> 以及"**截图时打开的页面/弹窗会消失，只能截到上一级弹窗**"。
> 根因都在 V1.8.1 的每 300ms 实时刷新：
> ① 周期刷新必须反复用 `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` 把遮罩/弹窗
>    排除出屏幕捕获，V1.8.1 还把"模糊 ~95ms"包在排除作用域内 → 300ms 周期下约 1/3 时间
>    窗口对截图工具不可见；两层毛玻璃叠加时几乎必丢，用户截图只能截到下一层；
> ② 两层毛玻璃（窗口点位配置遮罩 + 光环转盘遮罩）各自轮询、只排除自己，A 的截图把 B 截进去、
>    B 的截图又截到 A 的新背景 → 两层互相驱动，帧帧都不同，肉眼就是"背景一直在闪"。

### 改动范围

- **`KxFrostForm.LiveRefresh` 默认值 true → false（V1.8.2 核心）**：
  - 默认走"按需刷新"：打开时 `PrepareBackdrop` 截一帧；`KxFrostDialog` 最小化恢复时
    `ResumeLiveRefresh()` 补一帧（V1.8.1 要解决的"最小化去关网页、切回来还是旧背景"
    场景仍满足）；宿主显式调 `RefreshLiveFrameNow()` 也可随时补帧。
  - 只有宿主显式 `LiveRefresh = true` 才启动 300ms 周期定时器——保留能力、不再默认开启。
  - `OnShown`（不淡入分支）与 `OnFadeTick`（淡入完成）仍调 `StartLiveRefresh()`，
    但该方法的首行 `if (!LiveRefresh ...) return;` 让默认模式自然跳过。
- **`OnResize` 补帧改"最小化→恢复"边沿判定（新增 `_wasMinimized`）**：
  V1.8.1 的 `_liveActive == false && !_livePausedByHost` 在默认按需模式下恒成立，
  会导致构造/布局/DPI 变化等每次 Resize 都白截一帧全屏。改为只有"上一拍最小化、这一拍不是"
  才补帧；宿主接管（`_livePausedByHost`）时由 `ResumeLiveRefresh()` 统一负责。
- **`ResumeLiveRefresh()` 不再要求周期刷新已启动**：恢复瞬间无条件补一帧（按需模式的唯一跟变入口）。
- **排除作用域只包"截屏"（`CaptureLiveFrame` 重构）**：
  - V1.8.1 的 `using (KxCaptureGuard.Exclude)` 同时包住采样 + 模糊（~95ms），
    窗口对用户截图不可见时间过长；V1.8.2 截完立即恢复 WDA，采样/模糊在作用域外做，
    不可见时间从 ~100ms 压到 ~10ms。
  - 抽出 `CaptureLiveFrame(force)` 供 `RefreshLiveFrameNow()`（force=true，跳过去重）
    与周期 Tick（force=false，帧去重）共用。
- **进程级共享排除表（新增）**：所有 `KxFrostForm` 遮罩在 `OnHandleCreated` 登记、
  `OnHandleDestroyed` / `Dispose` 注销；`BuildExcludeHandles()` 把"本窗体 + 全部遮罩 +
  宿主注册弹窗"一起排除。这样即使宿主显式开启周期刷新，多层毛玻璃也截到同一张干净底层，
  不再互相驱动。**注意：普通弹窗只进本遮罩的实例表（`RegisterExcludedWindow`），不进共享表**——
  内层遮罩的背景本来就该包含外层弹窗的内容。
- **`KxCaptureGuard` 注释同步**：明确"只在按需补帧时短暂生效"，并记录 V1.8.1 的两条副作用
  （用户截图丢窗口、多层互相驱动）作为默认关闭周期刷新的依据。
- **`KxFrostDialog` 注释同步**：最小化恢复补帧是默认模式下的唯一跟变入口；
  `RegisterExcludedWindow` 在补帧时同样必须排除弹窗自己。

### 优化点

- **用户截图恢复可见**：默认模式下 WDA 只在恢复补帧的 ~10ms 内生效，截图工具不再撞上"弹窗消失"。
- **背景不再闪**：不再每 300ms 全屏换图；多层毛玻璃静止时零重绘。
- **CPU 更省**：默认模式没有周期截屏/模糊（1920×1080 一帧 ~95ms）。
- 需要"背景跟着动"的宿主仍可显式开启 `LiveRefresh = true`，能力未删。

### 回归锚点

- `KxFrostForm.LiveRefresh` 默认 false、`LiveRefreshActive` 在默认模式下恒 false（不是故障）。
- `RefreshLiveFrameNow()` / `ResumeLiveRefresh()` 在 `LiveRefresh=false` 时仍能补帧。
- 共享表登记/注销幂等；句柄重建不残留。

## V1.8.1（2026-12-06）毛玻璃改真·实时刷新 + 自绘控件缩放重绘 + 输入框壳几何幂等化

> 背景：IrisVision V2.18.42 全部弹窗接入毛玻璃后，用户实测提了一条硬要求——
> "**我刚刚想办法将窗口最小化了，然后把背景的网页关掉了，但是我切回弹窗，还是模糊的旧背景，
> 所以这个毛玻璃不是实时毛玻璃吗？需要优化为实时的，即背景变了也能实时更新背景，就像真的有块
> 毛玻璃盖在上面，下面的内容变化了，也能实时看到，而不是现在这样**"。
> 旧版只在弹出瞬间截一张图（V1.8.0 的 `PrepareBackdrop` 一次性快照），背景变化后遮罩里永远是旧画面。
> 另外 IrisVision 的屏幕适配（`UiLayout.FitDialog` 整体 `Control.Scale`）暴露了两个库内缺陷：
> ① 自绘控件 `OnSizeChanged` 只重裁 `Region` 不 `Invalidate`，缩放后文字被裁；
> ② `KxPillInputConverter` 的胶囊外壳被"外部 Scale + tb.Resize 回调"双重放大，盖住旁边的按钮。

### 改动范围

- **`KxFrostForm` 升级为真·实时毛玻璃（V1.8.1 核心）**：
  - 新增 `System.Windows.Forms.Timer`（`LiveRefreshIntervalMs`，默认 **300ms**，钳 120~5000），
    每次 Tick 在**后台线程**重新截整屏 → `KxFrost.CreateBackdropFromCapture` 出模糊帧 →
    `BeginInvoke` 换掉缓存图 + `Invalidate`。UI 线程只做贴图，不参与截图/模糊。
  - **帧采样去重**：截完图先按固定网格采样 `KxFrost.SamplePixels`，与上一帧 `SamplesEqual`
    相同就整帧丢弃，不重算模糊、不重绘——静止桌面 CPU 占用接近零（实测 300ms 轮询下
    静止画面连续 100 帧全部命中缓存）。
  - **捕获排除（`KxCaptureGuard`，新增文件）**：遮罩自身是 `TopMost` 全屏窗，如果不排除，
    每一帧都会把"上一帧的毛玻璃"截进去 → 越糊越白（自反馈雪崩）。做法 = 截图前对
    "遮罩 + 所有已注册弹窗"句柄 `SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE=0x11)`
    + `DwmFlush`，截完立刻恢复 `WDA_NONE`。**只影响截图，不影响屏幕显示**，用户视觉无感。
  - **不支持的系统自动降级**：`WDA_EXCLUDEFROMCAPTURE` 需要 Win10 2004（build 19041）+；
    `KxCaptureGuard.EnsureSupported()` 检测失败（Win7 / 老 Win10 / 部分远程桌面）时
    整块关掉实时刷新（`_liveUnsupported`），退回 V1.8.0 的一次性快照——**绝不出现
    "半实时"（遮罩自己被糊进背景）的丑陋效果**。
  - **必须等淡入结束（`Opacity=1`）才启动**：WinForms 分层窗口（`Opacity<1`）期间
    `SetWindowDisplayAffinity` 可能不生效，截图会把遮罩自己框进去。`OnFadeTick` 淡入到 1
    之后才 `StartLiveRefresh()`；`PrepareBackdrop` 的首帧仍保留（保证弹窗一出现就有背景）。
  - **最小化暂停 / 恢复立即补帧**：`KxFrostDialog` 在弹窗最小化时把遮罩移出屏幕
    （`-32000,-32000`），此时截图会截到桌面空白/黑块，故 `SyncOverlayBounds` 同步调
    `SuspendLiveRefresh()`；恢复时 `ResumeLiveRefresh()` + `RefreshLiveFrameNow()` 立刻补
    一帧，用户切回来看到的就是最新背景，不用等 300ms。
  - **弹窗句柄注册**：`RegisterExcludedWindow/UnregisterExcludedWindow`（公开、线程安全）；
    `KxFrostDialog` 在 `dialog.Shown` 注册、`finally` 退订——否则弹窗自己会被糊进背景。
  - **重入保护**：`_liveBusy` 用 `Interlocked.CompareExchange` 令牌，上一帧截图/模糊没结束时
    本轮直接跳过（远程桌面下截屏可能 >300ms，不跳会堆积后台任务）。
  - 新增公开成员：`LiveRefresh`（默认 true）、`LiveRefreshIntervalMs`、`LiveRefreshActive`、
    `RefreshLiveFrameNow()`、`SuspendLiveRefresh()`、`ResumeLiveRefresh()`、
    `RegisterExcludedWindow()`、`UnregisterExcludedWindow()`。
- **`KxFrost` 扩展**：新增 `CreateBackdropFromCapture(Bitmap, Size, options)`——把"截屏 + 模糊 +
  预放大"拆开，实时刷新复用同一套算法内核；`SamplePixels`/`SamplesEqual` 改 public 供去重。
- **8 个自绘控件 `OnSizeChanged` 补 `Invalidate()`**（`KxPillButton` / `KxCloseButton` /
  `KxPillDisplay` / `KxPillInput` / `KxPillLabel` / `KxPillPanel` / `KxPillComboBox` /
  `KxStatusPill` / `KxPillInputConverter` 内部壳）：`ApplySelfRegion()` 只是重设窗口 Region，
  **Region 的差集失效区不足以覆盖"文字被裁掉/挪位"的区域**，外部 `Control.Scale` 把控件放大后
  文字仍按旧区域绘制 → 被裁一半。显式 `Invalidate()` 让整块重绘。
- **`KxPillInputConverter` 壳几何幂等化（V1.8.1 事故修复）**：
  - 新增 `ShellInsetFor(textBoxHeight)`：壳的左右内缩量**只由输入框高度推导**
    （`max(3, (h+4)/2+2)`），不再读 `shell.Height`（缩放中间态会漂移）。
  - 新增 `SyncShellBounds(shell, tb)`：壳矩形 = `tb.Bounds` 外扩固定内缩，**幂等**——
    同一 tb 尺寸不管调用多少次结果相同。原 `tb.Resize` 回调改为调它。
  - `KxPillShell` 重写 `GetScaledBounds(...)` 返回**当前 Bounds**：壳不参与外部 `Control.Scale`，
    几何完全由 tb 驱动。否则"壳被 Scale 放大一次 + 回调按放大后坐标再写一次"= 双重放大
    （实测 1.25 倍时壳从 `(558,14,248,24)` 跑到 `(701,18,305,25)`，盖住右侧【查询】【导出】按钮）。

### 实测修正（勿推翻）

- **`WDA_EXCLUDEFROMCAPTURE` 在 `Opacity=1` 之前不可靠**：先用 `FrostProbe.exe` 验证
  "背景蓝 → 遮罩显示后采样仍是蓝 → 背景改绿后 1.2s 采样变绿"；再用 `FrostProbe2.exe`
  验证 `KxFrostDialog` 场景中心是蓝灰（弹窗未糊进背景）。两次探针都确认"排除 + 实时"链路成立。
- **不能靠"截图后把自己贴回去"**：分层窗口 + `TopMost` 的组合下，GDI 截图与 DWM 合成不同步，
  贴回去必然错位；正确做法就是让系统在捕获层直接排除。
- **降级必须是"整块关"不是"降频"**：老系统上实时刷新会把遮罩自己糊进背景，一张比一张白，
  比一次性快照差得多。

## V1.8.0（2026-12-06）毛玻璃弹窗类 KxFrostForm + 存量弹窗助手 KxFrostDialog（IrisVision 反哺）

> 背景：IrisVision V2.18.40 把【窗口N】点位弹窗改成全屏毛玻璃后，用户又提两条要求——
> ① "**这个软件所有弹窗弹出来都增加毛玻璃的背景遮挡效果**"；② "**封装一个弹窗的类，沉淀到库里，
> 这个类直接就集成这个背景模糊的功能，其他项目用这个弹窗类，就直接能有这个效果**"。
> 于是把 V1.7.0 的 `KxFrost`（只给一张模糊图）升级成**两个开箱即用的弹窗入口**：
> 新弹窗继承基类、存量弹窗一行包装。

### 改动范围

- **新增 `Kaleidoscope.UI/WinForms/KxFrostForm.cs`（全屏毛玻璃弹窗基类）**：
  - 构造即设定"全屏无边框遮罩"：`FormBorderStyle=None`、`ShowInTaskbar=false`、
    `StartPosition=Manual`、`Bounds=Screen.FromPoint(Cursor.Position).Bounds`（多屏各糊各屏）、
    `TopMost=true`（连任务栏一起盖住）、`AutoScaleMode=None`（固定像素，自绘坐标不缩放）、
    `Opacity=0`（先以不可见状态显示，才能截到弹出前的界面）。
  - `PrepareBackdrop()`（**公开、幂等**）：`KxFrost.TryCreateBackdrop` 截整屏 → 缩小 + 盒式模糊 +
    叠磨砂色 → 预放大到 `ClientSize`；`OnShown` 里调它，随后回调 `OnFrostReady()`（子类启动
    开场动画）→ 淡入。
  - **`PrepareBackdrop` 必须允许调用方提前调（实测定稿，见下方"实测修正"）**：WinForms 的
    `Shown` 在 `Show()` 返回之后、下一次消息泵才触发——`KxFrostDialog` 的"遮罩 `Show()` →
    立刻显示弹窗"流程里，等 `OnShown` 再截图会把已经显示的弹窗自己糊进背景。`_backdropPrepared`
    保证只截一次（失败也不重试，避免远程桌面下拖慢弹窗打开）。
  - `OnPaintBackground` 直接 `DrawImageUnscaled` 贴缓存图（每帧零插值）；截图失败回退 `BackColor`。
  - 关闭统一走 `CloseWithResult(DialogResult)`：**第一次调用定调结果**（动画期间重复调用忽略）→
    130ms 确认窗口期（`OnFrostCloseRequested` 子类播确认动画）→ 淡出 → 设 `DialogResult`。
  - 可配置：`FrostEnabled`（关掉退纯色遮罩）、`FrostFade`（关掉直接显示/关闭）、
    `IsFrostClosing`（子类拦重复点击）、`FrostOptions`（virtual，宿主主题换磨砂色）。
  - 辅助：`CenterContent(Size)` 算"内容区在屏幕上的居中左上角"，子类控件坐标 = 偏移 + 内容坐标。
  - **资源释放**：背景图与两个 Timer 都在 `Dispose(bool)` 释放（探针/异常路径"构造后从未 Show
    就 Dispose"时 `OnFormClosed` 不触发，只靠它才不会泄漏）；`OnFormClosed` 只 Stop 不 Dispose。
  - **`Form.Opacity` 越界红线**：淡入先算 `next` 再夹 0~1（旧写法 `0.98+0.14=1.12` 会抛
    `ArgumentException`，已在本类内修正）。
- **新增 `Kaleidoscope.UI/WinForms/KxFrostDialog.cs`（存量弹窗一行包装）**：
  - `KxFrostDialog.ShowDialog(Form dialog, IWin32Window? owner = null)` 与带 `KxFrostOptions` 的重载：
    内部先 `new FrostOverlay(screen).Show()` → **立即 `overlay.PrepareBackdrop()`**（此刻弹窗还没
    显示，截到的是弹出前的干净界面）→ 再 `dialog.ShowDialog(overlay)`——**dialog 一行都不用改**
    （继承/边框/标题栏/尺寸/拖拽全不变），且 `StartPosition=CenterParent` 相对全屏遮罩天然等于
    "屏幕居中"。
  - 只临时 `dialog.TopMost = true`（遮罩是 TopMost，显式置顶最稳），`finally` 恢复原值；
    遮罩与背景图由本类释放，调用方原 `using` 写法不变。
  - `DefaultOptions` 静态属性：宿主有自己主题系统时在主题初始化/切换处设置一次，
    所有调用点不必逐个传参（库不依赖宿主主题类型）。
  - `ResolveScreen`：owner 句柄优先（多屏跟随弹窗宿主所在屏），失败退回鼠标所在屏，绝不抛异常。
  - **不做的事（红线）**：不手动改 dialog 的 `StartPosition/Location/Size`——否则会破坏
    `ReportForm` 这类自己 `Bounds=WorkingArea` 的全屏窗体；不用 `TransparencyKey`（点击穿透 +
    抗锯齿键色杂边）；不给已继承 `KxFrostForm` 的弹窗再套一层（会截两次屏、叠两层遮罩）。
- **程序集版本**：WinForms `1.7.0 → 1.8.0`（WPF 线不动）。

### 用法（两种入口）

```csharp
// ① 新弹窗从零写：继承基类（背景/淡入/关闭动画全部免费）
public sealed class MyDialog : KxFrostForm
{
    public MyDialog()
    {
        Point origin = CenterContent(new Size(560, 560));   // 内容区屏幕居中
        // …控件坐标 = origin + 内容区坐标
    }
    protected override void OnFrostReady() { /* 开场动画 */ }
}

// ② 存量弹窗不想动继承：只改调用这一行
using (var dlg = new SettingsForm(cfg))
    KxFrostDialog.ShowDialog(dlg, this);   // 原 dlg.ShowDialog(this)
```

### 实测修正（弹窗边缘光晕：截图必须先于弹窗显示）

> 背景：IrisVision 接入全站弹窗后，用户目检提出"**弹窗已经有了毛玻璃背景特效，那么弹窗的边框
> 就不用再添加阴影效果了**"。先按"系统投影"排查——无遮罩对照截图里弹窗边缘是硬切换
> （灰 128 → 白 240，无任何渐变），**弹窗本身没有阴影**；有遮罩时边缘外却出现约 12px 亮色
> 渐变（169 → 202），恰好等于模糊有效半径（`ScaleDown 2 × Radius 3 × Passes 2 ≈ 12px`）
> ——说明是**背景截图把弹窗自身糊进去了**，白色边缘被模糊向外扩散成光晕。

- **根因（时序实测坐实）**：WinForms `Form.Shown` 事件在 `Show()` 返回之后才触发
  （探针输出：`[1] before Show` → `[2] after Show, opacity=0` → `[Shown] fired` →
  `[3] after DoEvents`）。`KxFrostDialog` 原来 `overlay.Show()` 后紧接
  `dialog.ShowDialog(overlay)`，弹窗已经可见，`OnShown` 才截图 → 弹窗入镜。
- **修复**：`KxFrostForm` 新增**公开幂等**的 `PrepareBackdrop()`（`_backdropPrepared` 置位
  防重入，成功/失败都只截一次）；`OnShown` 改调它；`KxFrostDialog` 在 `overlay.Show()` 之后、
  `dialog.ShowDialog(overlay)` 之前显式调用——截到的是弹窗出现前的干净界面。
- **验证**：灰底对照（`gray_frost`）弹窗边缘恢复硬切换（169 → 240 无过渡）；真实桌面背景
  `frost_serial` 底/右边缘同样干净；`frost_wheel`（自身继承 `KxFrostForm`，`Opacity=0` 时截图
  本就不含自己）不受影响。
- **排查经验（可复用）**："有遮罩才出现的边缘光晕"先怀疑截图时机，不要先怀疑 DWM/系统投影
  ——无遮罩对照是零成本判别手段。

### 实测修正（二）：弹窗最小化后遮罩必须离场

> 背景：IrisVision 用户实拍反馈"**如果弹窗提供了最小化按钮，点击最小化后，全屏毛玻璃？
> 这个逻辑不对吧**"——报表窗口收进任务栏后，全屏 `TopMost` 遮罩仍盖住桌面和任务栏
> （连任务栏图标都点不到，只能 Alt+Tab 盲切）。

- **根因**：遮罩是独立全屏 `TopMost` 窗口，弹窗最小化只改变弹窗自身状态，遮罩不会跟随。
- **为什么不能 `overlay.Hide()`**：遮罩是弹窗的 owner，Win32 规则"owner 隐藏会连带隐藏
  owned windows"——弹窗会从任务栏一起消失、用户无法恢复（实测坐实）。
- **修复**：`KxFrostDialog.ShowDialog` 订阅 `dialog.Resize`（`finally` 先退订再关遮罩），
  最小化时把遮罩**移到屏幕外**（`-32000,-32000`，尺寸不变）、恢复时移回原屏幕矩形；
  逻辑收口在 `internal static SyncOverlayBounds(overlay, dialog, screenBounds)`（幂等 +
  已释放防御，回归探针直测）。
- **验证**（真实窗口探针三阶段像素采样）：显示中主界面 214,217,221（糊）→ 最小化后
  240,244,248（原色清晰）+ 任务栏 26,40,65 可见 → 恢复后 214,217,221（糊）；
  `overlay.Bounds` 日志 `(0,0,1920,1080) → (-32000,-32000) → (0,0,1920,1080)`。
- **适用范围**：所有走 `KxFrostDialog` 的弹窗自动获得该行为；继承 `KxFrostForm` 的弹窗
  本身即全屏窗体（无最小化按钮），不受影响。

### 兼容性

- 两个类型均为**新增**，不改任何既有控件/API；宿主不调用则零影响（`KxFrost` 原样保留）。
- `KxFrostDialog` 要求 dialog 尚未显示（已显示时抛可读的 `InvalidOperationException`，防误用）；
  系统对话框（`OpenFileDialog`/`FolderBrowserDialog`）不适用（不是 `Form`、有自己的模态循环）。
- 回归锚点：IrisVision UiProbe ⑫（`PointWheelForm` 改继承后关闭幂等/背景贴图断言改从
  `KxFrostForm` 反射）与冒烟（全屏遮罩不抢焦点、弹窗可正常打开关闭）。

## V1.7.0（2026-12-05）KxFrost 屏幕毛玻璃沉库 + 跨栈共享内核（IrisVision 全屏点位弹窗反哺）

> 背景：IrisVision V2.18.40 的【窗口N】点位弹窗要做"全屏毛玻璃模糊"遮罩——宿主先自建
> `Utils/ImageBlur.cs`（缩图 + 多遍盒式模糊 + 叠磨砂色），实拍调参后用户要求"抽出共用的逻辑，
> 让 WPF 和 WinForms 都能用"。于是把算法内核抽象成不依赖任何 UI 框架的共享层：两平台各自只留
> "截屏 / 位图搬运 / 放大"的薄适配，模糊算法只有一份实现。

### 改动范围

- **新增 `Kaleidoscope.UI/Shared/KxFrostCore.cs`（跨栈共享内核）**：
  - `KxFrostSettings` 参数模型：`ScaleDown`（1~8，默认 **2**）/ `Radius`（1~50，默认 **3**）/
    `Passes`（1~8，默认 **2**）/ `TintArgb`（uint ARGB；浅色 α90 `0x5AF4F8FC`、
    深色 α100 `0x64141A24`）；`ForTheme(bool)` 按主题给默认值。
  - `KxFrostCore` 纯函数：`Process`（BGRA32 → 缩小 → 多遍盒式模糊 → 叠磨砂色，输出
    `byte[]` + 宽高）、`Downscale`（块平均缩小）、`BoxBlur`（四通道合并的盒式模糊，
    多遍逼近高斯、耗时与半径无关 O(n)）、`ApplyTint`（逐像素 alpha 混合）。
  - **零 UI 框架依赖、零 `System.Drawing`**——只吃 `byte[]` 与 stride，WinForms / WPF
    以及 net8.0-windows 目标都能直接链接。
- **`Kaleidoscope.UI/WinForms/KxFrost.cs` 改为 WinForms 薄适配**：
  - 保留宿主友好的 `Color` 入口：`KxFrostOptions`（ScaleDown / Radius / Passes / Tint +
    `ForTheme`），内部转换成共享层 `KxFrostSettings`；
  - `Blur(Bitmap, …)`：LockBits（复用 `BitmapData` 的 stride）→ `KxFrostCore` → 新 Bitmap；
  - `CreateBackdrop(Control, …)`：截控件所在屏幕区域（`Graphics.CopyFromScreen`）；
    `TryCreateBackdrop` 失败返回 null（锁屏 / 远程桌面可能截不到，宿主回退纯色）；
  - `Upscale` 保留 GDI+ `HighQualityBicubic`（放大是平台职责，不进共享层）；
  - `BoxBlur(Bitmap, radius, passes)` 保留为公开工具（回归探针 / 单测直调）。
- **新增 `Kaleidoscope.UI/WPF/Views/KxWpfFrost.cs`（WPF 对等物）**：
  - `Blur(BitmapSource, …)` / `TryBlur`、`CreateBackdrop(FrameworkElement, …)` /
    `TryCreateBackdrop`：`RenderTargetBitmap` 取像素 → BGRA32 拷贝 → `KxFrostCore` →
    `BitmapSource.Create` + `Freeze()`（跨线程可安全绑定）；
  - DPI 感知：按 `VisualTreeHelper.GetDpi` 换算设备像素，图像不因缩放糊两次；
  - **WPF 侧不引 `System.Drawing.Common`**（net8 目标没有该程序集）——位图搬运全部走
    `BitmapSource.CopyPixels`（BGRA32）。
- **两工程 csproj 链接同一份源文件**（不复制）：
  `<Compile Include="..\Shared\KxFrostCore.cs" Link="Shared/KxFrostCore.cs" />`
  ——与库既有"源码只有一份"策略一致，杜绝两套实现漂移。
- **程序集版本**：WinForms `1.6.2 → 1.7.0`；WPF `2.5.3 → 2.6.0`（两条版本线独立演进。
  本文件另有一个 2026-12-01 的 V2.6.0 属主库 `Kaleidoscope` 授权线，按日期区分）。

### 用法（宿主一行）

```csharp
// WinForms
var bmp = KxFrost.TryCreateBackdrop(this, KxFrostOptions.ForTheme(AppTheme.IsDark));
// WPF（返回冻结 BitmapSource，可直接给 Image.Source）
var src = KxWpfFrost.TryCreateBackdrop(element, KxFrostOptions.ForTheme(isDark));
```

参数经四组离屏对照实拍定档：**2× 缩图 · 半径 3 · 2 遍 · 浅色 α90 / 深色 α100**——
再淡看不出糊、再浓白底糊成纯白（IrisVision V2.18.40 实拍坐实）。

### 兼容性

- `KxFrost` / `KxWpfFrost` 均为新增类型，不改任何既有控件/API；宿主不调用则零影响。
- 共享层只增加源文件，不改变两工程目标框架与依赖；WinForms net472 与 WPF net472/net8 均可编译。
- 回归锚点：IrisVision UiProbe ⑥（类型 / 默认参数 / 宿主旧 `ImageBlur` 已删）与 ⑫（`KxFrostCore.Process` 直测）。

## V2.6.0（2026-12-05）WPF 侧毛玻璃 KxWpfFrost（与 WinForms 共用 KxFrostCore）

> 本条是 **WPF UI 库**自身的版本记录（独立版本线 `2.5.3 → 2.6.0`），功能背景与参数定档
> 见上一条 V1.7.0（两平台同一轮改动）。

- 新增 `Kaleidoscope.UI/WPF/Views/KxWpfFrost.cs`：WPF 薄适配（`RenderTargetBitmap` 抓像素 →
  共享 `KxFrostCore` → 冻结 `BitmapSource`），API 与 WinForms `KxFrost` 一一对应：
  `Blur / TryBlur / CreateBackdrop / TryCreateBackdrop / Upscale`。
- `Kaleidoscope.UI.csproj` 链接 `..\Shared\KxFrostCore.cs`（与 WinForms 工程同一份源文件）；
  程序集版本 `2.5.3 → 2.6.0`。
- WPF 侧**不引 `System.Drawing.Common`**（net8 目标无此程序集），像素搬运走
  `BitmapSource.CopyPixels` / `BitmapSource.Create`（BGRA32），DPI 按 `VisualTreeHelper.GetDpi` 换算。
- 兼容性：纯新增类型，既有 WPF 控件/键板/宿主零改动。

## V1.6.2（2026-12-04）KxPillButton 字体所有权修复（误释放父容器字体）

> 背景：IrisVision 现场点【设置】→【软件调试】弹 `DeveloperModeForm` 报 WinForms 未处理异常
> 「参数无效」，堆栈 `Label.set_AutoSize → GroupBox.DisplayRectangle → Font.GetHeight →
> ArgumentException`。根因不在宿主窗体，而在本控件的字体缓存逻辑：**WinForms 控件继承父容器
> 字体时返回的是同一个 Font 对象引用（不是克隆）**。`RebuildBoldFont` 在 Font 本身为粗体时把
> 该引用当自己的加粗副本缓存（`_boldFont = Font`），下次字体变化时执行 `_boldFont.Dispose()`
> ——等于把父容器/窗体的字体对象释放了。宿主随后任何 `parent.Font.Height`
> （`GroupBox.DisplayRectangle` 内部必用）都会抛「参数无效」，整个窗体构造失败。

### 修复

- **新增 `_boldFontOwned` 所有权标志**：只有 `new Font(Font, FontStyle.Bold)` 自建的副本才允许
  Dispose；`Font.Bold == true` 时借用的 `Font` 引用一律不释放。
- **`RebuildBoldFont` / `Dispose` 两处同步**：释放条件加 `_boldFontOwned`，杜绝「借用引用被当
  副本释放」。
- **行为不变**：`BoldText` 加粗显示、字体重建时机、主题重绘均保持原样。

### 兼容性

- 纯内部资源所有权修正，公开 API 无变化；宿主无需改代码，重新引用本版本即可。
- 程序集版本 `1.6.1 → 1.6.2`（`Kaleidoscope.UI.WinForms.csproj`）。
- 回归锚点：IrisVision UiProbe ⑨ 组（GroupBox + KxPillButton + Label.AutoSize 复刻崩溃路径）。

### 文档

- `Kaleidoscope.UI/WinForms/README.md` 新增「字体所有权：借用引用绝不 Dispose」核心铁律小节：
  借用 vs 自建对照表 + 本次事故背景，供所有引用库的宿主（含 HuaJiVision）接入时对照；
  新增自绘控件缓存字体一律照此办理。

## V1.6.1（2026-12-04）下拉列表字体跟宿主 + 行高放宽

> 背景：V1.6.0 的自绘 `KxDropList` 是独立 `ToolStripDropDown` 窗口，**不在宿主控件树里**，
> 构造时又没把宿主 `Font` 传进去 → 列表退化成系统默认字体（中文 Windows = Microsoft YaHei UI
> **9pt**）。宿主下拉框是 10pt 时，展开列表明显"小一号、字虚、行挤"（IrisVision 现场实拍）——
> 圆角/描边其实一直是对的（`GetWindowRgn` 实测四角在外），观感问题主要来自字体与行高。

### 修复

- **`KxDropList.Font`（新增）**：列表文字字体，默认取 Panel 系统字体；宿主显式设置后
  `KxDropListPanel` 用该字体绘制行文本，并在字体变化时重排窗口尺寸。
- **`KxPillComboBox` 自动透传**：`EnsureDropList` 创建列表时、`OpenDropList` 每次展开前、
  `OnFontChanged` 运行时换字号/换语言后，三处同步 `_dropList.Font = Font`。
- **行高**：列表行高由 `max(18, 内层行高 + 2)` 放宽到 `max(24, 内层行高 + 4)`
  （10pt 雅黑下 22px → 24px，行内上下留白不再贴着字顶/字底）。

### 兼容性

- 只新增属性、调整默认行高；`KxDropList.ItemHeight` / `KxPillComboBox.DropDownItemHeight`
  显式设置的行为不变（显式值优先）。
- 程序集版本 `1.6.0 → 1.6.1`（`Kaleidoscope.UI.WinForms.csproj`）。

## V1.6.0（2026-12-04）目录按平台重构 + 下拉框能力补强 + `KxDropDownRound`

> 背景：宿主反复出现"下拉选择框重做也做不出圆角"的诉求——原生 ComboBox 的编辑区/箭头/
> 焦点框全是系统绘制，Region 裁不动；自绘复杂下拉（多列/勾选/富项）就算内容面板画圆了，
> 外层 `ToolStripDropDown` 窗口仍是直角。本轮把这两类能力一次性补进库，并顺手把
> `Kaleidoscope.UI` 按平台拆成 `WinForms/` 与 `WPF/` 两个子目录（引用方只改 csproj 路径）。

### 目录重构（破坏性仅限 csproj 路径）

- **新结构**：`Kaleidoscope.UI/` 成为跨平台 UI 控件库总目录，下分：
  - `Kaleidoscope.UI/WinForms/` → 程序集 `Kaleidoscope.UI.WinForms`
  - `Kaleidoscope.UI/WPF/` → 程序集 `Kaleidoscope.UI`
- **不变**：程序集名、命名空间、类型名、`using`、目标框架裁剪属性
  （`KaleidoscopeWinFormsTargetFrameworks` / `KaleidoscopeUITargetFrameworks`）全部保持原样。
- **引用方迁移**（只改 `ProjectReference` 一行）：
  - 旧 `...\Kaleidoscope.UI.WinForms\Kaleidoscope.UI.WinForms.csproj`
    → 新 `...\Kaleidoscope.UI\WinForms\Kaleidoscope.UI.WinForms.csproj`
  - 旧 `...\Kaleidoscope.UI\Kaleidoscope.UI.csproj`
    → 新 `...\Kaleidoscope.UI\WPF\Kaleidoscope.UI.csproj`
- 新增 `Kaleidoscope.UI/README.md` 作平台导航 + 迁移清单；两个平台 README 路径同步更新。

### `KxPillComboBox` 补强（只追加，不改既有签名与默认视觉）

- **占位提示**：`PlaceholderText` / `PlaceholderColor`（未选中时显示，不影响 `Text`）。
- **数据绑定**：`DataSource` / `DisplayMember` / `ValueMember` / `SelectedValue`，
  以及配套 `SelectedValueChanged` 事件——宿主可以直接把它当原生 ComboBox 用。
- **项数封顶**：`MaxDropDownItems`（默认 **8**，对齐原生 ComboBox）/ `DropDownHeight` /
  `DroppedDown` 读写；超出后弹出列表内部滚动，不再无限拉长。
- **常用 API**：`BeginUpdate` / `EndUpdate` / `FindString` / `FindStringExact` / `GetItemText`
  （显示文本统一走 `ItemFormatter > DisplayMember > ToString()` 链）。
- **事件补齐**：`DropDownClosed` / `SelectedValueChanged` / `SelectionChangeCommitted`。
- **禁用态跟主题**：底色 `InputReadOnlyBg`、文字与箭头 `Muted`（旧版 `SystemColors`
  在深色主题下是一块浅灰补丁）；展开中切换主题，已创建的列表同步换色。

### `KxDropList` 补强

- `MaxVisibleItems`（默认 10）：行数封顶 + 面板内滚动（`_scrollIndex` / `VisibleRows` /
  `EnsureSelectionVisible` / `ScrollBy` / 滚轮），右侧 3px 滚动条。
- `DisplayMember` / `Formatter` / `GetItemText`：数据对象直接入列表。
- `EndEllipsis`：长文本按可用宽度省略。
- `Closed` 事件：向 `KxPillComboBox.DropDownClosed` 透传。
- 窗口级圆角：构造与 `CornerRadius` 变化时调用 `KxDropDownRound.ApplyWindowRegion`。
- **事件顺序修正**：先触发 `ItemPicked` 再 `Hide()`，保证宿主收到
  `SelectedIndexChanged → SelectionChangeCommitted → DropDownClosed`（与原生一致，
  旧顺序在 `DropDownClosed` 里读到的还是旧值）。

### 新增 `KxDropDownRound`（下沉自 HJVision `SubClass/DropDownRound.cs`）

- `Apply(drop, content, radius96)`：窗口 Region 裁四角 + 面板圆角底 + AA 描边（自动配色）。
- `Apply(drop, content, radius96, scale, fill, border)`：显式配色档。
- `ApplyWindowRegion(drop, content, radius96)`：只裁窗口四角（内容已自绘的列表用）。
- `RefreshTheme(content)`：主题切换后刷新填充/描边。
- 实现要点：Region 与 `KxRoundPath` 同源；`Opened` / `SizeChanged` 重设 Region；
  半径按 96DPI × `DeviceDpi` 缩放；参数存 `ConditionalWeakTable`（不占 `Panel.Tag`、幂等）；
  主题订阅在 `Disposed` 精确退订。

### 验证

- `dotnet build Kaleidoscope.UI/WinForms/Kaleidoscope.UI.WinForms.csproj`：**0 警告 0 错误**
  （net472 + net8.0-windows 双目标）。
- 临时 WinForms 探针 **29 项断言全 PASS**：数据绑定读写、`FindString*`、占位、禁用态、
  20 项封顶 8 行（实测 `h=162=8×20+2`）、`KxDropDownRound` Region 跟随尺寸、深浅主题切换
  （含展开中列表跟色 / 深色禁用底）、滚动钳到 `maxScroll=12`、命中点选第 3 行、
  事件顺序 `ValueChanged,IndexChanged,Committed,Closed`、三张截图目检。

## V1.5.0（2026-12-04）WinForms 能力下沉：状态胶囊 + 组框卡 + 图标族 + 弹窗外壳挂件

> 背景：HJVision V4.4.x 里自研的四件增强控件（`ThemeStatusPill` / `ThemePillButton` /
> `ThemeGroupCard` + `ThemeDialogForm` 的弹窗外壳能力）已在 40+ 窗体、593 处引用上跑熟，
> 但一直长在宿主 `AppTheme.cs` 里，IrisVision 等其它 WinForms 宿主用不上。本轮把**能力**
> （不是形状）沉进库：宿主零改继承链、零引 SunnyUI，挂件/属性即可获得同款外观。
> HJVision 存量 593 处引用本轮**不换**（下轮按窗体分批迁移），先让库具备完整能力。

### 色板（`Kaleidoscope.UI.WinForms/KxThemeTokens.cs`）

- **新增 18 个语义键**：`Accent2`、`StatusOkBg/Fore`、`StatusWarnBg/Fore`、`StatusNgBg/Fore`、
  `LedMutedBg/Fore`、`StatusOkDim/WarnDim/NgDim`、`StatusOkStrong/WarnStrong/NgStrong`、
  `HintFg`、`CountBg`、`CountFore`——深浅两档色值与宿主定稿逐字节一致，离线宿主也不偏色。
- **新增取色辅助**：`GetStatusBg/GetStatusFore/GetStatusDim/GetStatusStrong(KxStatusKind)`、
  `ResolveOpaqueBackColor(start, fallback)`（沿父链跳过 Transparent 找第一个不透明底，
  伪透明自绘控件四角垫色的标准解）。
- **新增枚举 `KxStatusKind`**（Muted/Ok/Warn/Ng）：调用方只表达业务语义，深浅配色由色板负责。

### 新控件 `KxStatusPill`（状态胶囊）

- 圆点 + 文字 + 自动量宽（可设上限，超长省略）+ `PillHeight` 大号档。
- 两种四角配方：默认 **配方 A**（沿父链铺不透明底色，适合面板/卡片）；
  `PillOverImage=true` 切 **配方 B**（窗口 Region 硬裁胶囊轮廓，四角透出下层实时图像，
  适合叠在相机画面上——铺父色会在图像上绕一圈 halo）。
- `SetState(kind, text[, maxWidth])` 双载、`GetStateText()`、换肤自动重绘（句柄期订阅）。

### 新控件 `KxGroupCard`（组框卡）

- 圆角面板 + 1px 弱边框 + **悬浮胶囊标题**（跨在上边框上，mockup `.gb-t` 同款）。
- 标题胶囊挂卡片 `Parent`（WinForms 子控件裁剪限制，挂自己 Controls 里会被裁掉）；
  `EnsureTitlePill()` 在加入父容器后调，`SetTitle()` 运行中改标题，
  `ParentChanged/LocationChanged/VisibleChanged` 自动跟随。
- `CornerRadius` / `TitleForeColor` 可配；换肤自动跟随。

### 新控件 `KxTitleGlyph`（标题图标族）

- 15 种 GDI+ 手绘字形：Key/Swap/Gear/Signal/Camera/Cloud/Region/Laser/Vibration/Bolt/
  Chart/Globe/Tool/Logo/Chip（+ None）。
- `DrawBadge(g, bounds, kind)` 直接画"半透明白胶囊 + 字形"（18×18 设计基准），
  标题栏/卡片/按钮任意位置可复用；纯绘制函数、零资源依赖、任意线程可调。
- 为什么不用 emoji/字体图标：小字号锯齿、ClearType 彩边、环孔糊点、`.notdef` 方框
  （宿主两轮 8x 目检结论，见方法头注释）。

### 增量升级 `KxPillButton`（**只增不改，IrisVision 181 处零变化**）

- **`Variant`（语义档）**：`Default/Ghost/OkLine/DangerLine/Ok/Danger/Warn`。
  实底档 45° 渐变 + 白字，描边档语义边字 + 悬停弱底，Ghost 档父链底 + 主色悬停。
- **Tag 兼容**：`Variant=Default` 时识别宿主旧 Tag 字符串
  （`BtnGhost/BtnOkLine/BtnDangerLine/BtnOk/BtnDanger/BtnWarn`）——批量迁移时
  Designer 的 Tag 行原样保留、只换类型名，视觉逐像素同源。
- **`AutoLabel`（标签双模）**：反射检测是否订阅过 Click，没订阅 = 纯展示胶囊标签
  （悬停不变色、不出手型、不响应按下）；默认 false，存量按钮行为不变。
- **`GradientEndColor`**（45° 渐变尾色）、**`BoldText`**（语义档建议开）、
  `ForeColor` 显式设置优先于语义字色。

### 新控件 `KxDialogChrome`（挂件式弹窗外壳）

- **零 SunnyUI、不改继承链**：`KxDialogChrome.Attach(this)` 一行，给任意 Form 挂上
  圆角窗口 + 45° 渐变标题条 + 图标徽标 + 标题/副标题 + —/▢/✕ 自绘系统钮。
- 圆角：深色 10px / 浅色 14px 自动换档（`CornerRadius` 可覆盖），最大化自动取消；
  **WndProc 级自愈**（`GetWindowRgn != COMPLEXREGION` 时补设，治"显示/恢复后偶发变直角"）。
- 交互：标题条空白拖动（`WM_NCLBUTTONDOWN/HTCAPTION`）、双击最大化/还原、
  关闭钮悬停红（`CloseHover`）；`CloseOnEsc` 可选。
- 换肤：`KxThemeTokens.Changed` 实时跟随（窗底/字色/标题条/圆角档）。
- `Detach()` 还原窗体原始边框/底色；`Attach` 幂等（`ConditionalWeakTable` 弱表，
  重复调不叠两层）。
- 与 `KxRoundForm` 分工：新窗可继承 → 用基类；存量窗不能动继承 → 用挂件。

### 工程

- `Kaleidoscope.UI.WinForms.csproj` 的 `<Version>` 由 1.3.1 → **1.5.0**（V1.4.0 当时漏升，
  本轮一并补齐）：多宿主可直接按 DLL `AssemblyVersion` 判断能力档，不用再靠提交号。

### 验证

- `dotnet build` 双目标（net472 + net8.0-windows）**0 error 0 warning**。
- 临时 WinForms 探针实测（深浅双主题、真实屏幕截图）：
  4 档状态胶囊 + 叠图配方 B 四角透出图像无 halo、7 档语义按钮 + Tag 兼容档、
  4 张组框卡悬浮胶囊标题完整不截断、弹窗圆角/渐变/图标/副标题/系统钮全部正确，
  **模拟点击关闭钮 `close-button=True`**（命中 → Form.Close 全链通过）。

## V1.4.0（2026-12-04）KxPillButton 状态色块模式 + Auto 形状档自解析 + 多行文字

> 背景：IrisVision V2.18.16「所有按钮换库内 KxPillButton」实拍反馈——
> ① `WindowPointForm` 的点位格子按业务状态换色（浅黄=选中 / 天蓝=交换起点 / 绿=完成 / 灰=禁用），
> 换成本控件后宿主原来的 `b.BackColor = 状态色` 全部失效，格子高亮整片消失；
> ② 格子文字是 `"窗口 N\r\n已禁用"` 两行，旧实现固定 `SingleLine` 把第二行吃掉；
> ③ `PillShape=Auto` 档在 `KxPillApplier` 有实现、`KxPillButton` 自身没有——
> Region / InnerPath / StrokePath 三处都按 `_pillShape == Capsule` 布尔判断，Auto 永远走 Rounded。

### `Kaleidoscope.UI.WinForms/KxPillButton.cs`

- **新增 `UseBackColorAsAccent`（状态色块模式）**：为 true 时**常态底色直接取 `BackColor`**、
  忽略 `Accent`，悬停/按下仍按该底色自动派生（`Lighten 6%` / `Darken 10%`）。
  适用于"把按钮当会点击的彩色卡片"的宿主（窗口点位格子），宿主的 `BackColor` 赋值原样生效。
  默认 false（普通按钮继续走 `Accent`）。
- **禁用态配色分层**：状态色块模式下**保留宿主 `BackColor` 与 `ForeColor`**
  （格子禁用=灰底浅灰字，语义由宿主决定）；普通模式仍回落系统灰底/灰字。
- **`OnBackColorChanged` 重绘钩子**：状态色块模式下 `BackColor` 变化即 `Invalidate()`，
  否则宿主改色后界面不刷新（要等控件被遮住再露出来才变色）。
- **新增私有 `ResolveCapsule()` 统一形状解析**：`Region`（`ApplyRegion`）、
  填充路径（`InnerPath`）、描边路径（`StrokePath`）三处共用同一结论——
  `Capsule`→true、`Rounded`→false、**`Auto` 按"高 ≤44px 且长边/短边 ≤2.2"现算**
  （口径与 `KxPillApplierOptions.AutoShapeRatio` 一致）。杜绝三处各写一套布尔判断
  （V1.3.0 的 Region 与绘制路径一致口径，在 Auto 档上同样必须成立）。
- **多行文字支持**：`Text` 含换行（`\n`）时改用 `TextFormatFlags.WordBreak` 并内缩留白
  （左右 6px / 上下 4px），单行文本保持原 `SingleLine` 行为不变。

## V2.6.4（2026-12-03）弹窗系统钮悬停色 + KxIconButton 轻点头动效

> 背景：RFIDPostPro 实机目检——弹窗右上角 × 悬停是系统浅蓝，和宿主的红色关闭语义不搭；
> 顶栏账号按钮的 Wobble 左右摇摆用在常规入口上像在抖动，用户反馈"有点怪"。

### UI 修复（`Kaleidoscope.UI/Views/TitleBar.cs`）

- **×/▢/— 三钮自带最小 `ControlTemplate`**（Border + ContentPresenter + TemplateBinding Background）：
  原实现只设 `Background`，WPF 默认 Button 模板（Aero2）在悬停时由系统主题自己画一层浅蓝 chrome，
  代码在 `MouseEnter` 里设的红底被压在下面完全看不见。自带模板后悬停色只由 `Background` 决定，
  `Brush.Fresh.CloseHoverBg`（宿主配红）才真正落地；按下时整颗按钮压暗一档。
- 宿主零改动：全部 `ChromeDialogWindow` 弹窗自动生效。

### UI 控件（`Kaleidoscope.UI/Views/KxIconButton.cs`）

- **新增 `KxIconMotion.Nod`**：图标垂直轻点一下再回弹（0 → 2.2px → -0.4px → 0），
  与按钮自身的按压缩放分层。适合账号、登录等常规入口；Wobble 继续保留给"提醒/呼叫"语义
  （如手机配对按钮）。
- `OnApplyTemplate` 的图标变换组追加 `TranslateTransform`，模板重应用时与缩放/旋转一起重建。

## V2.6.3（2026-12-03）主题切换按钮：换肤提前到点击第一拍

> 背景：RFIDPostPro 实机反馈——点主题按钮后页面要等约 0.28s 才变色，
> 用户描述为"点了没反应、过一会儿卡一下"。按钮动画本身不卡，是换肤时机太晚。

### UI 修复（`Kaleidoscope.UI/Views/KxThemeSwitchButton.cs`）

- **浅 → 深**：`SetCurrentValue(IsDarkThemeProperty, true)` 从第三段开头（"满月"，0.28s 后）
  提前到方法第一行，页面点击即换色；"注墨 → 变圆 → 太阳绽放"动画继续在新主题上播放。
- **深 → 浅**：原本就在第一段开头，保持不变，两个方向行为一致。
- 动画期间 `_switching` 仍挡住连点与属性回写；`finally` 的 `UpdateStaticState`
  仍是唯一状态收敛点，异常/快速连点不会留下半透明中间态。
- 宿主零改动：所有使用 `KxThemeSwitchButton` 的项目自动生效。

## V2.6.2（2026-12-02）弹窗标题栏：图标与标题补 10px 间距（全部宿主弹窗统一生效）

> 背景：宿主弹窗标题栏的胶囊图标右边缘（x=28）直接贴住标题首字，视觉上像"标题压在图标上"。
> RFIDPostPro 的 11 个弹窗全部中招，逐个宿主各改一遍必然走样，收进基类一处修复。

### UI 修复（`Kaleidoscope.UI/Views/TitleBar.cs`）

- `BuildSkeleton` 的胶囊 `Loaded` 回调：有图标时给标题补 `Margin(10,0,0,0)`——
  root padding 12 + 胶囊 -2/宽 18 = 28，再加 10 = 38，与 HJVision 原布局口径一致；
  无图标时保持 0（CureLine x12 不变）。
- 间距判定与胶囊可见性同在 `Loaded`，同源同生命周期；图标隐藏时不会多出 10px 空洞。
- 宿主零改动：全部 `ChromeDialogWindow` 弹窗自动生效。

## V2.6.1（2026-12-02）语义图标按钮子类族（主题/刷新/配对三件套）+ RFIDPostPro 产品身份

> 背景：宿主反复手抄同一套「KxIconButton + Path 图形 + 一条 async 动画」，
> 每抄一次动效时序与配色就走样一次（Sinan 2026-11-30 主题按钮三次返工）。
> 本次把三个固定语义图标按钮收成子类，宿主只声明业务绑定。

### UI 控件（`Kaleidoscope.UI/Views/`）

- **新增 `KxThemeSwitchButton`**：深/浅主题切换，26px 圆形图标按钮；月亮↔太阳形变
  （注墨圆 → 实心圆 → 空心圆 → 四芒太阳），`IsDarkTheme` 双向绑定即自带状态机，
  宿主不得再绑任何切主题命令（与控件内部动画互相覆盖会"闪一下又变回去"）。
- **新增 `KxRefreshButton`**：刷新当前页，图标顺时针转一圈（不扫光弧）。
- **新增 `KxPairPhoneButton`**：手机扫码配对，图标左右摇摆。
- **新增 `MoonPhaseGlyph`**：主题按钮内部月相图形，不单独实例化。
- 尺寸、图标路径、动效时序、`ToolTip`、无障碍名全部固定在控件构造函数里，
  宿主只声明 `Command` / `IsDarkTheme` + 配色五件套
  （`Foreground` / `HoverForeground` / `GlowBrush` / `RingBrush` / `RippleBrush`）。
- `Themes/Generic.xaml` 补三条隐式样式（默认走 `Brush.Shell.*` 键板）；三个子类静态构造
  均重设 `DefaultStyleKeyProperty`，否则会继承 `KxIconButton` 的样式键、失去弱化层次。

### 文档与工具（Agent 复用机制，2026-12-02）

> 背景：控件沉淀了却没有"让 Agent 找得到"的入口，等于没沉淀——胶囊圆角三次返工、
> AIris 主窗漏查 `KxLangButton`、焦点虚线框重来，全是"没查库就自绘"。

- **新增 `Kaleidoscope.UI/AGENT_UI_GUIDE.md`**：面向 Agent 的 3 分钟决策树
  （窗口/按钮/导航/输入/状态/图表/圆角/转换器 → 库内对应物）、可直接粘的最小代码、
  禁止清单（会抓的反模式）、确无对应物时的自绘三条件。
- **新增 `Kaleidoscope.UI/tools/kx_ui_audit.py`**：零第三方依赖的复用审计。
  9 条启发式规则——超大圆角字面值 / 半高绑定 / 自写通用转换器 / 自绘 CheckBox /
  自绘圆角 RadioButton / 自绘无边框窗 / 手写系统三钮 / 手写 `WriteableBitmap` 帧缓冲 /
  主题按钮误绑命令；`--strict` 高置信命中退出码 1（可接 CI），`--json` 给 Agent 解析，
  `--list-controls` 现读源码列出全部控件类与资源键（当前 266 条），
  支持宿主 `.kx-ui-audit.json` 记录豁免理由。
- **入口挂接**：UI `README.md` 顶部、库 `AGENTS.md` 铁律 7、宿主 RFIDPostPro `AGENTS.md`
  「UI 开工前置」均指向该指引与审计命令；宿主仓库根放 `.kx-ui-audit.json` 说明
  "方案 E 自有键板只复用行为类资产"的豁免口径。

### 授权核心（`Security/LicenseCodec.cs`）

- **新增产品身份 `ProductRfid = 0x5246`（ASCII 'R''F'）**：设备码前缀 `RFID-`、
  展示名 `RFIDPostPro`；`GetDeviceCodePrefix` / `GetProductName` / `TryParseDeviceCode`
  三处同步。四产品共用同一把密钥，靠 payload 产品 ID 隔离。
## V1.2.0（2026-12-04）圆角控件族补强：关闭按钮 + 标题栏顶部圆角 + 形状自动分档

- **新增 `KxCloseButton`**——自绘关闭按钮（✕ 两条对角线自绘，**悬停整块变红**）。
  - **继承 Label 而非 Button/Control**（三次实拍踩坑的结论）：Button 有系统焦点框/
    边框（自绘横幅上露灰边、焦点框画成白方块）；Control 的自绘 OnPaint 在部分 Dock
    场景下不被稳定调用（位置正确却不显示）。
  - **✕ 用两条对角线自绘**，不用 "✕" 字符——U+2715 在部分微软雅黑版本里**没有字形**
    （实拍：右上角只剩一个白方块）。
  - **常态底色由 `NormalBackColor` 传入横幅实际色**，避免"右上角一块颜色略深的方块"。
- **新增 `KxTopCornerRegion`**——给标题栏套"顶部两角圆"的 Region（底边直角）。
  原因：窗体 Region 圆角会把右上角一起裁掉，而标题栏是**子控件**（独立 HWND），
  画到被裁的角上会露出窗体底色 → 右上角一块颜色不对的方块（实拍坐实）。
- **`KxPillApplier` 规则收紧**（三条实拍教训）：
  - **CheckBox / RadioButton 一律不裁**（方形控件裁不得，实拍：勾选方框四角全缺）；
  - **排除所有库内自绘件**（含 KxCloseButton——否则它被裁成胶囊 → 右上角白方块）；
  - **新增 `KxPillShape.Auto` 档 + `AutoShapeRatio`(2.2) / `AutoMaxPillHeight`(44)**：
    只有"高度 ≤44px 且长宽比 ≤2.2"的控件走胶囊，宽扁长条与大块卡片走圆角矩形
    （实拍：92×72 的点位格子卡片被裁成椭圆，像被压扁的球）。
- **`KxPillShape` 枚举新增 `Auto` 档**。

## V1.1.0（2026-12-04）WinForms 圆角/胶囊控件族首建 + 库按需分层（体积治理）

### 新增 `Kaleidoscope.UI.WinForms` 工程（圆角控件族）

- **控件族**：`KxRoundPath`（路径唯一事实源）/ `KxPillButton` / `KxPillPanel` /
  `KxPillDisplay`（只读展示框）/ `KxPillComboBox`（圆角下拉）/ `KxPillInput`（圆角输入框）/
  `KxPillApplier`（批量圆角应用器）/ `KxPillInputConverter`（运行时给原生 TextBox 套壳）/
  `KxRoundForm`（圆角弹窗基类）+ `KxThemeTokens`（双栈语义色板）。
- **零 SunnyUI 依赖**，独立版本线（与主库版本线并行），详见
  `Kaleidoscope.UI.WinForms/README.md`。
- **输入框用"套壳"而非"换控件"**：C# 禁止读取事件（CS0079），换控件会让宿主代码
  引用全部脱钩 + DataBindings 失效丢配置；套壳保持原控件原地不动、事件/绑定/焦点不变。

### 库按需分层（体积治理）

- 主库 `Kaleidoscope.csproj` **保留**（老宿主引用它不受影响），另拆出**六个独立工程**，
  **源码只有一份**——全部用 `<Compile Include="..\Kaleidoscope\...">` **链接**主库目录的
  同一份 .cs（不是复制），改一处两边同步、不会漂移：

  | 工程 | 内容 | 宿主典型场景 |
  | --- | --- | --- |
  | `Kaleidoscope.Core` | Utils + Threading + Models | **几乎所有宿主都要**（配置模型/日志） |
  | `Kaleidoscope.Stores` | SQLite 写入底座 | 本地报表/数据记录 |
  | `Kaleidoscope.Security` | ECDsa 授权 | **所有宿主都要**（授权门禁） |
  | `Kaleidoscope.Hsl` | HSL 商业授权注册 | 用 HSL 的宿主（会带 HslCommunication 4.8MB） |
  | `Kaleidoscope.Comms` | Services + Configuration + Flowing + Infer | 通讯/设备宿主（带 NModbus/HSL） |
  | `Kaleidoscope.Cameras` | 厂商相机 SDK（大恒/海康 2D/3D） | 用厂商相机的宿主（带 GxIAPINET 2.9MB） |

- **规矩**：① 宿主只引自己**真正用到**的层——引多了会把用不到的重 dll 拖进发布包
  （IrisVision 实测：拆分前 13.5MB，拆分后 10.36MB，省约 3.1MB）；
  ② `Utils/HslAuthorization.cs` 归 `Kaleidoscope.Hsl` **不归 Core**——它绑定
  `HslCommunication.dll`(4.8MB)，放 Core 会让"只要授权+报表"的宿主被迫拖上 4.8MB；
  ③ 新增宿主时按"它用得到什么引什么"的原则，**别整个引 `Kaleidoscope.csproj`**。

## V1.3.1（2026-12-04）宿主题桥接可用性：色板覆盖层 + 控件跟色 + 输入框套壳三修 + 告警清零

> 需求来源：HJVision 接入本库控件做真实落地时逐个撞出来的问题——
> ① 宿主有自己的调色板（AppTheme），库里缺省色写死，控件进宿主后与主题脱节；
> ② `KxPillComboBox` 宣称"API 转发"，实际缺 `Text`/`BackColor`/`ForeColor`，
>    宿主 `cmb.Text = ...` 直接 CS1061，替换根本编译不过；
> ③ `KxPillInputConverter` 把"已套壳"标记拼进宿主 `Tag`，对象 Tag 被整个覆盖、
>    同容器多输入框配对错乱；
> ④ 库内 5 个历史编译告警，缺省双目标构建不干净。
> 本轮全部修完，HJVision 首个真实落点 `mFormThresholdPairs` 两处下拉已换成
> `KxPillComboBox`，深/浅色与自绘下拉实测通过。

### `KxThemeTokens`：宿主色板覆盖层 + 版本号（本轮的地基）

- **新增覆盖层**：`SetToken(KxToken token, Color light, Color dark)` 让宿主把自有
  配色按语义键注入，`ResetOverrides()` 撤回，`Get()` 解析优先级＝覆盖层 → 内置缺省。
  **不这么做就只能改库源码**——每个宿主一套色值，库不可能预置全。
- **新增 `Version`（自增计数）与 `NotifyChanged()`**：主题变化从"只能靠事件"变成
  "事件 + 版本号"双通道。控件未上屏（句柄未建）时事件订阅还不存在，靠 `OnPaint`
  比对版本补同步，保证首次绘制就是新主题色。
- **缺省 `InputBg` 由 `Transparent` 改为实底**（浅 `#FAFAFF` / 深 `#0A1322`）：
  `TextBox`/`ComboBox` 不支持透明底色，赋值 `Color.Transparent` 会抛
  `ArgumentException`，套壳流程被 `catch` 吞掉后控件静默不变（探针实测）。

### `KxPillButton`：`Accent` 默认跟随主题

- `_accentFromTheme` 缺省 true，`Accent` getter 实时读 `KxToken.ButtonPrimaryBg`；
  宿主显式赋值后固定为该值。句柄存活期间订阅/退订 `KxThemeTokens.Changed`，
  **退订写在 `OnHandleDestroyed`**——静态事件常驻订阅会根住控件，整窗泄漏。
- 不设 `Accent` 的按钮从此跟着宿主换肤，不再要求每个窗体手工刷色。

### `KxPillComboBox`：补齐转发 + 全通道跟色 + 键盘可达

- **补 `Text` / `BackColor` / `ForeColor`**：`Text` 用 `new` 隐藏实现（net472/net8
  双目标下 `Control.Text` 的可空签名不同，`override` 会 CS8764/CS8765）；
  `BackColor`/`ForeColor` 走 `override` 并转发内层，解决"外壳深色、输入区白块"。
- **外观参数全部改为"缺省跟主题、宿主设过即固定"**：`Accent`←`Accent`、
  `BorderColor`←`InputBorder`、`ArrowColor`←`Fore`、底色←`InputBg`、前景←`Fore`；
  `OnPaint`/`DrawArrow`/`OnDrawItem`/`KxDropList` 同步**一律读属性**，不再直接摸
  私有字段（否则绕过主题解析）。构造期用 `base.*` 赋值 + `_initializing` 标记，
  避免库自己的初始化被当成"宿主定制"。
- **Tab 可达**：旧版 `Selectable=false + TabStop=false`，键盘用户按 Tab 只能落进
  内层那个 1×1 隐藏 `ComboBox`（焦点不可见、改了值没反馈）。现在外壳可聚焦、
  内层 `TabStop=false`，`OnKeyDown` 提供上下键选值、回车/空格展开；展开后的
  `KxDropList` 自己接管上下键与回车。鼠标点击逻辑抽成 `OpenDropList()` 共用。
- 非 `DropDownList`（可输入）样式本轮不做：内层 `ComboBox` 隐藏后无法输入，
  宿主需要可编辑下拉时仍用原生 `ComboBox`。

### `KxPillInputConverter`：三修 + 透明防御

- **不再碰宿主 `Tag`**：旧实现把 `|KxPillShell` 拼进 `tb.Tag`，对象 Tag 被覆盖成
  字符串、业务侧读 Tag 直接拿到 null；字符串 Tag 被追加脏后缀，按 Tag 相等判断的
  分支全部失配。改由外壳 `TargetTextBox` 记录目标对象，按对象身份精确判重/配对。
- **同容器多输入框不再配错**：`FindShell` 按目标对象匹配（旧实现按容器找第一个）。
- **全通道跟主题**：底色/描边缺省取 `InputBg`/`InputBorder`，句柄期订阅主题变化并
  同步上层 `TextBox.BackColor`；`FollowThemeBackColor=false` 时保留宿主定制底色。
  新增 `ResolveInputBg()` 把透明的非法值退回 `SystemColors.Window`（对宿主覆盖值防御）。
- 不再强制 `TextAlign=Left`（宿主右对齐数字框不受影响）。

### 告警清零（双目标 0 error 0 warning）

- `KxDropList`：`BackColor`/`ForeColor` 改 `override`；私有 `Move` 改名
  `MoveSelection`（与 `Control.Move` 事件 CS0108 撞名），两处调用同步。
- `KxPillComboBox`：`_focused` 接 `_inner.Enter/Leave`（原 CS0649 只写不读）；
  `_dropList` 显式判空；`Timer.Tick` 的 `sender` 用 `as` 收窄。
- `OnThemeTokensChanged` 参数统一 `object?`。

### 宿主可裁剪目标框架（沿用 V1.3.0 后续补丁）

- csproj 新增 `KaleidoscopeWinFormsTargetFrameworks`：设 `net472` 时只还原/构建
  net472，离线工厂机无需 net8 targeting pack；不设＝双目标（原行为不变）。

## V1.3.0（2026-12-04）圆角口径定稿 + 下拉框外壳化 + 自绘圆角下拉列表 + 真胶囊徽标

> 需求来源：IrisVision 现场反馈（实拍图）——
> ① 弹窗关闭按钮要**整个贴最右边**；② 关闭按钮左侧有**一条白色竖线**；
> ③ 下拉选项框（产品型号等）**左侧有残缺**，且所有下拉框要统一圆角；
> ④ **胶囊端头有锯齿、不圆润**，要求"丝滑"。

### 【核心定稿】Region 与绘制路径必须完全一致（离屏渲染四组对照定案）

自绘控件同时做两件事：① 按路径 FillPath 画外观；② 按**同一个**路径设 Region 裁剪。
两者若有任何偏差，1-bit 硬裁就会把描边切成锯齿：

| 口径 | 结果 |
| --- | --- |
| Region 半径比绘制大/小 | 端头错位（实拍：序列号框只剩上半圆） |
| Region 尺寸比绘制大（外扩） | 超出控件矩形被系统裁切 → 切口留淡边（实拍：MES 地址框右侧圆弧断开） |
| Region 尺寸比绘制小（内缩） | 描边被切、端头外露深色块 |
| **Region 与绘制完全一致** | **端头完整半圆、无锯齿、无残缺** ✓ |

- `OuterRegion`（裁剪区）与 `InnerPath`（绘制路径）现在**完全一致**（同尺寸同半径同圆心）。
- **描边不能画在路径中线上**（1px Pen 会有一半落在 Region 外 → 被切）：
  新增 `StrokePath`（描边路径 = 内缩 1px），整条描边都在区内。
  （曾试"外路径 - 内路径"环带，但 `AddPath + Alternate` 的掏空**依赖路径绕向**，
  胶囊路径与圆角矩形路径绕向不同 → 环带可能整个为空、描边完全不可见。）
- **胶囊分支判定修正**：`RoundRect` 原用 `d >= height` 判定（脆弱——Region 与绘制
  尺寸差 1~2px 时两者走**不同分支** → 形状不同 → 端头错位）；
  改为"半径 == 短边一半"，与尺寸无关 → 两者永远同形状。

### 新增 `KxPillLabel`：自绘圆角/胶囊色块标签

- **为什么必须自绘**：原生 Label 的底色是**系统按矩形画的**，Region 只是把四角
  "切掉"→ 切出来是"直线 + 一小段圆弧"，视觉上是**鼓包**而非圆角（实拍：OK/NG 徽标
  端头像被挤过的胶囊）。真圆角必须自己用 GraphicsPath 画（抗锯齿弧线）。
- ⇒ `KxPillApplier` **不再裁任何原生控件**（裁出来是假圆角），宿主改用自绘控件。

### `KxPillComboBox` 改为「外壳 Panel + 内嵌隐藏 ComboBox」

- 外壳自绘圆角底 + 描边 + 文字 + 箭头；内嵌原生 ComboBox 缩到 1×1 藏在 (-10,-10)，
  **只承担数据与事件**（Items / SelectedIndex / SelectedItem / SelectedText /
  DropDownStyle / DropDownWidth / ItemHeight / FormattingEnabled / SelectedIndexChanged
  全部转发，宿主业务代码零改动）。
- **为什么必须换外壳**（原生 ComboBox 的四条硬伤，均有实测/像素图坐实）：
  1. 系统 WM_PAINT 在我们的 OnPaint **之后**执行 → 把自绘圆角**擦掉**
     （像素图：rel=0/1 白、rel=2 才是我们的描边）；
  2. 拦截 WM_PAINT 后仍有**系统焦点框**（accent 蓝框，横穿圆角）——
     摘 `WS_BORDER`+`WS_EX_CLIENTEDGE` 还不够，必须 `SetWindowPos(SWP_FRAMECHANGED)`
     **刷新非客户区**；刷新后焦点框消失且**键盘焦点保留**（方向键照常，实测 ✓）；
     ⚠️ 对比方案"把焦点借给父控件"会让**方向键失效**（实测），故不采用；
  3. ComboBox 的**高度被系统钳制**（设 28 实际 26、PreferredHeight=28）；
  4. 内层 ComboBox 必须**完全隐藏**（1×1 且在控件外）——放在外壳下方会
     ① 露 1px 白条盖住下方内容 ② 出现在**无障碍树**里（自动化会把它当独立
     下拉框暴露，实测可访问名错位）③ 鼠标移上去误触发系统下拉。

### 新增 `KxDropList`：自绘圆角下拉列表

- **配方来自 HJVision**（`SubClass/DropDownRound.cs`）：`ToolStripDropDown` +
  `ToolStripControlHost` + 自绘 Panel + 圆角 Region + 面板内缩 1px 描边 ——
  本类是它的**通用化版本**（圆角路径统一走 `KxRoundPath`，半径/配色可配，行**完全自绘**）。
- **为什么不用系统 ComboBox 的弹出列表**（四组方案实测全部失败，勿推翻）：
  1. 系统列表自带直角边框 + 阴影，控件自身的 Region 管不到它；
  2. 它在绘制时**重设自己的 Region** → 立刻套 / 延迟套（60/140/260ms 各一次）
     / 摘掉 WS_BORDER+WS_EX_CLIENTEDGE+FRAMECHANGED —— **全部被抹掉**；
  3. 子类化列表窗口（`GWLP_WNDPROC`）+ WM_PAINT 前套 → **WM_PAINT 从不触发**
     （系统列表是直接绘制的，不走标准 WM_PAINT 路径）；
  4. 列表宽度取自内层 ComboBox 宽度 → 内层 1px 宽时列表也只有 1px 宽，
     套的 Region 宽度=1，视觉上看不出圆角。
- **行完全自绘**（不用 ListBox 承载）：.NET 的 `ListBox` **没有 ItemHeight 属性**
  （那是 ListView/ComboBox 才有的），行高不可控 → 故自行实现命中测试 / 键盘导航 / 悬停。
- 文字用 **灰度渲染**（`AntiAliasGridFit`）——ClearType 子像素渲染在自绘底色上会出彩色边。

### `KxPillInputConverter` 套壳修正

- 内层 TextBox 左右各内缩 **半径+2**，不再盖住外壳的端头圆角
  （实拍：输入框左侧缺一段弧 —— TextBox 是不透明矩形，会盖住壳的圆角）。

### `KxCloseButton` 修"左侧 1px 白竖线"

- **根因**：GDI+ 在 `SmoothingMode.AntiAlias` 下光栅化 `FillRectangle` 时，
  会把矩形**边界像素做半透明混合** → 控件最左那一列变成"底色与父底色的 50% 混合"，
  在蓝横幅上就是一条浅色竖线（实测 x=904 处像素 RGB(143,197,235)）。
- **修法**：铺底色用 `SmoothingMode.None`（矩形本不需要抗锯齿），
  画完矩形再切回 `AntiAlias` 画 ✕（✕ 是斜线，必须 AA 才平滑）。
  实测该像素变回纯品牌蓝 RGB(52,152,219) ✓。

### `KxTopCornerRegion` 路径闭合修正

- 补上左边线（原来只画两弧 + 底边 + CloseFigure）—— 路径不完整会让 Region 形状
  怪异，裁出来的关闭钮"被切掉看不见"。

## V2.6.0（2026-12-01）授权体系扩面：IrisVision 产品身份 + 签发核心沉库 + 通用签发工具（私钥 DPAPI 保护）

> 背景：IrisVision（光阑视界）接入同一套 ECDsa 授权，而原体系只认 HuaJiVision / CureLine 两个产品身份；
> 签发逻辑此前是每个产品各抄一份 `SignCore.cs`（HJVision `Tools/LicenseIssuer` 为独立副本），
> payload 布局一旦调整两端就会漂移。本次把"签发"下沉进库，并补第三个产品身份与通用签发工具。

### 授权核心（`Security/`）

- **新增产品身份 `ProductIrisVision = 0x4952`（ASCII 'I''R'）**：设备码前缀 `IRIS-`、展示名 `IrisVision`；
  `GetDeviceCodePrefix` / `GetProductName` / `TryParseDeviceCode` 三处同步。三产品共用同一把密钥、
  靠 payload 产品 ID 隔离，跨产品激活码互不可用（原有"该激活码属于 X"拒绝分支自动生效）。
- **新增产品身份 `ProductRfid = 0x5246`（ASCII 'R''F'）**：设备码前缀 `RFID-`、展示名 `RFIDPostPro`；
  `GetDeviceCodePrefix` / `GetProductName` / `TryParseDeviceCode` 三处同步。四产品共用同一把密钥、
  靠 payload 产品 ID 隔离，跨产品激活码互不可用。（RFIDPostPro 宿主接入，V2.6.0 内追加）
- **新增 `Security/LicenseIssuerCore.cs`（签发核心沉库，厂商内部用）**：
  - `IssueActivationCode(设备码, 永久|试用, 天数[, 签发日])` → 激活码；payload 布局/Base32/签名
    与 `LicenseCodec` 单一事实源，签发端与验签端永远同源；
  - 私钥文件默认 **DPAPI(CurrentUser)** 保护（`KXLSK2:` + Base64），拷到别的 Windows 用户/机器解不开；
    兼容旧明文 Base64，`ProtectKeyFile()` 走"临时文件→回读验证→原子替换"原地升级（失败绝不动原文件）；
  - `ExportPlainKey` / `ImportPlainKey` 供离线备份与迁移（导入拒绝覆盖已有私钥、落盘前先验证可用）；
  - `GenerateKeyPair` 拒绝覆盖已有私钥——换钥会让已发激活码全部失效，必须显式确认后手工删旧文件；
  - 私钥读取收口一处：缺失/解密失败/文件损坏一律抛明确异常，绝不静默签出空码。
- **csproj 增 `System.Security` 引用**（DPAPI `ProtectedData`）。

### 通用签发工具（`Tools/LicenseIssuer/`，厂商内部，不随主程序分发）

- 原生 WinForms GUI：粘贴设备码 → 实时解析（产品/指纹/挑战，抄错当场发现）→ 选永久/试用 →
  生成/复制激活码；底部常驻私钥状态（路径/是否存在/是否 DPAPI 保护）。
- 命令行：`--issue` / `--generate` / `--status` / `--protect` / `--export-key` / `--import-key`；
  WinExe 带参启动时 `AttachConsole` 附加父控制台（P/Invoke 显式 `EntryPoint`）。
- 工程用**源码链接** `LicenseCodec.cs` / `LicenseIssuerCore.cs`：单 exe、零 DLL 依赖、零 SunnyUI，
  库改布局工具自动跟上（重新编译即可）。
- **`.gitignore` 补 `LicenseSignKey.dat` / `LicenseSignKey.dat.tmp` / `*.plainkey`**：
  私钥是全部激活码的信任根，绝不入库、绝不随部署包分发。

### 防破解边界（写进注释，避免过度承诺）

- 主程序只有公钥：**无私钥在数学上无法伪造激活码**，这是本体系的核心保证；
- 签发工具不随主程序分发、不内置私钥；私钥文件 DPAPI 绑定当前 Windows 用户；
- 不做反调试/反注入（易绕过、误伤售后、无可证收益）；主程序侧防"重打包绕过验签"依赖宿主发布链的
  代码混淆 + 字符串加密，不在本库职责内。

## V2.5.3（2026-11-30）背景水面重做：静态同心圆 → 透视波脊 + 波光，点击出落水水花（Sinan 宿主）

> 宿主登录页原先的"常驻同心圆 + 点击涟漪"在实机被读成无线电波/等高线/指纹：完整圆环没有光、
> 没有透视；点击的水花又被压扁变换拍在"地面"上，立不起来。

### Kaleidoscope.UI（V2.5.3）

- **删除 `HighlightBrush` DP**（Sinan `LoginWindow.xaml` 同批去掉传参）：高光不再由宿主注入，
  波光统一由 `SplashBrush` 推导，宿主少配一个颜色口。
- **常驻水波重做**：7 道波脊改为径向渐变横截面（透明→柔光→亮脊→余晖→透明），
  按 `Perspective` 纵向压扁，读成俯视水面而不是一圈圈同心圆；沿波脊切线排
  18 条细长反光条 + 3 处柔光，波光随半径滚动，不再是"描边 + 圆点"。
- **新增 `Perspective` DP**（钳制 0.35~1.0，默认 0.45）：波半径按纵向压缩反向补偿，
  远端不会因为压扁而"提前撞墙"。
- **点击浪花拆成两段坐标系**：
  - 水面部分（中心压痕 + 3 道同心涟漪 + 沿脊光斑）在压扁空间里画；
  - 水花部分（主水锥 + 左右水翼 + 14 颗抛物线水珠）在屏幕空间画，
    竖直飞溅才立得起来，否则只是"地面上摊开的圈"。
- **点击必须立刻出画面**：`Splash()` 强制挂 `CompositionTarget.Rendering` 并重置帧门控。
  原先系统关闭窗口动画时整层静止，水花只出第一帧就停住。
- **只保留最新一组浪花**：渐次点击会累积多组，旧组涟漪还在扩、新组水花刚起，
  视觉上就是"水花和波纹分离"（Sinan 实机截图定位）；现在清空后只留一组。
- **第一道涟漪 0 延迟、起始半径 12px**：原先第一道延迟 90ms 且从 4px 起，
  点击瞬间只有水花、波纹慢半拍；后两道同步收到 60/140ms。
- **性能**：仍为零 Freezable 分配；无浪花 30fps、有浪花全帧率；
  单帧 7 道波脊 + 126 条反光条 + 18 处柔光，颜色刷按主题色缓存。

## V2.5.2（2026-11-30）刷新按钮旋转观感修正（Sinan 宿主三次反哺）

> 宿主把顶栏刷新按钮从 `Wobble` 换成 `Spin` 后连续两轮实机反馈"看着不像转了一圈"：
> ① 缓动用 `EaseOut`，起手瞬间甩掉大半圈、后面黏住慢慢挪，眼睛读到的是"抖一下"；
> ② 光弧绕自身包围盒中心旋转，圆心根本不在按钮中心，扫过时像图标被拉扯变形。

### Kaleidoscope.UI（V2.5.2）

- **`KxIconButton.PlayRotation` 缓动改为 `QuadraticEase EaseInOut`**：
  - 起手/收尾都留加速与减速、中段匀速通过，360° 的起点与落点角度严格重合；
  - 原先 `CubicEase EaseOut` 是第一帧就冲到接近终点再长时间停滞，14px 图标上
    读不出"转了一圈"（Sinan 2026-11-30 实机反馈，两轮否决）。
- **`ShowMotionArc` 光弧旋转圆心修正为按钮圆心 `(13,13)`**：
  - `Themes/Generic.xaml` 的 `PART_Arc` 是 `M13,1 A12,12 0 0 1 25,13`（1/4 圆弧），
    几何包围盒 `(13,1)-(25,13)` 的中心在 `(19,7)`；旧模板 `RotateTransform` 没给
    `CenterX/CenterY`，光弧绕包围盒中心整圈甩出按钮，扫过图标时看起来像"图标在变形"；
  - 模板改为 `RotateTransform CenterX="13" CenterY="13"` 且 `RenderTransformOrigin="0,0"`；
  - `OnApplyTemplate` 用代码重建光弧变换的路径同样给圆心，并显式清零
    `RenderTransformOrigin`——否则它会与 `CenterX/CenterY` 二次叠加，圆心再次偏移
    （与宿主页面模板的约定一致，两边都改才不复发）。

## V2.5.1（2026-11-30）循环提醒 / 背景水波 / 环形图命中重写（Sinan 宿主二次反哺）

> 同一批宿主实机反馈：① 气泡提示时按钮只每 2.4 秒轻摆一下，用户看不出"在喊我"；
> ② 登录页品牌区只有点击才起浪，静止时整块是死的；③ 环形图鼠标贴内缘微调会疯狂切换。

### Kaleidoscope.UI（V2.5.1）

- **`KxIconButton.IsNudging`（新增依赖属性）**：循环提醒。
  - 置 true 后按 `ClickMotion` 的节奏**反复播放点击时的那一套**（图标动效 + 涟漪），
    直到置 false 或用户点击按钮——`OnClick` 自动停止并复位，语义即"已确认收到提示"；
  - 复用 `PlayClickMotion` 而不是另写 Storyboard，保证"提醒时看到的"与"点下去看到的"完全一致；
    `DispatcherTimer` 间隔 = `MotionDuration + 0.15s`（上一轮收尾、下一轮起步，节奏清楚）；
  - 修掉模板 Seal 冻结 Freezable 后 `BeginAnimation` 抛"对象已密封或已冻结"的崩溃：
    `OnApplyTemplate` 用代码 `new` 可动画变换替换模板内的图标旋转 / 涟漪缩放 / 光弧旋转；
  - `Unloaded` 停止计时器、`Loaded` 按当前状态恢复，切页/关窗不留后台动画。
- **`KxWaterRippleLayer`（新控件，`Views/KxWaterRippleLayer.cs`）**：背景水波装饰层。
  - 常驻层：6 圈同心水波（11s 周期，铺满整个区域）+ 缓慢游走的径向水面反光（Lissajous 轨迹）
    + 24 点波光闪烁（黄金分割确定性分布，只明灭不乱飞）；
  - 点击层：`Splash(Point)` 激起 3 圈水面透视扁椭圆涟漪（主环 + 内缘水光）+ 中心水滴 +
    水光弧 + 6 颗带重力与拖尾的水珠 + 水珠落点小涟漪；0.28s 冷却、最多 6 组；
  - 三个 Brush DP（`RingBrush` / `SplashBrush` / `HighlightBrush`），**零主题键**；
    全自绘 + `CompositionTarget.Rendering`，不可见时退订（常驻水波 30fps、有浪花时全帧率）；
  - `IsHitTestVisible=false`，点击由宿主父级转发，接入样例写在类头 XML 注释。
- **`KxDonutChart` 命中重写 + 滞回**：修掉"鼠标从圆心向外贴内缘、沿段间缝隙微调时每帧
  反复切换"。两个根因叠加：
  - **主因（上一轮漏掉的）**：WPF 对 `StreamGeometry` 弧线 + 粗 `Pen` 的 `StrokeContains`
    判定不稳定——鼠标物理位置完全不动，`Mouse.DirectlyOver` 却在"图表"与下层卡片 `Border`
    之间每 2~3ms 跳一次，无限触发 `MouseLeave`/`MouseMove`。日志证据：`MouseLeave` 时
    `over=Border#`、`selfOver=False`，而 `d=68` 明明在 64~85 的环体上。滞回区间放多宽都没用，
    因为鼠标进出状态根本不受控。**重写 `HitTestCore`**：直接按 `_center`/`_radius`/`_thickness`
    算环带，绘制与命中共用同一组几何，彻底摆脱描边命中。
  - 次因：悬停扇区沿中角外浮 5px，而命中仍用未浮起的静态几何，视觉边界与命中边界错位。
  - 进入/退出不对称：进入要求内缘 +1px、外缘 +3px，角度严格在段内；已选中后径向放宽 ±9px、
    角度自适应（`max(3°, atan2(浮起+2, 内缘))`，内缘半径小、5px 平移会旋转 4~7°）才退出；
  - 命中边界对齐到绘制缝隙中线（有效角度扣 `GapDegrees/2`），缝两侧无缝衔接，
    不再有"谁都不选"的空洞；`_hoverIndex` 越界保护（数据变化段数减少时先归位）。
  - 气泡 `TooltipAdorner` 同时改为整体鼠标穿透（`IsHitTestVisible=false` + `Focusable=false`
    + `HitTestCore` 返回 null）：气泡覆盖整个控件，不穿透随时可能抢走鼠标；注释已标明
    它不是本次抖动根因。
- README「控件复用索引」补两行：图标按钮循环提醒（`IsNudging`）、背景水波/点击浪花（`KxWaterRippleLayer`）；
  检索命令的控件名单同步补新控件。

### 验证（宿主 Sinan）

- 库与 Sinan 全解决方案 0 警告 0 错误；`dotnet test` **256 通过**；
- 实机 1440×900：气泡出现时配对按钮持续循环摇摆 + 涟漪，点击按钮 / 关闭气泡后立即停止回正；
- 登录页品牌区常驻水波铺满整块区域（相邻两帧 33.5% 像素变化），点击任意位置起三层涟漪；
- 环形图实测：悬停后连续 24 帧（3.5s）**零像素变化**；从圆心向外 r=0..90 只在 r=66 进入、
  r=90 离开（各一次）；内缘径向 r=60..68 往返 13 步、段边界切向 ±2px 13 步均 **0 变化**；
  明/暗两主题复测结果一致；
- 暗色主题底部导航选中项为橙底白字，与设计稿 `--oncolor:#fff` 一致。

## V2.5.0（2026-11-30）交互控件族下沉：图标按钮 / 工具组 / 导航胶囊 / 环形图（Sinan 宿主反哺）

> 宿主 Sinan 主界面把"顶栏三个圆钮 + 底部导航胶囊 + 首页环形图"三块手写件一次性沉进库。
> 共同病根：视觉与交互都写在宿主 XAML 里，颜色写死宿主主题键，换项目只能整段抄走再改键名。
> 本轮把状态机与交互收进控件，颜色全部改为调用方注入，**库内零主题键**。

### Kaleidoscope.UI（V2.5.0）

- **`KxIconButton`**（`Views/KxIconButton.cs` + `Themes/Generic.xaml`）：圆形图标按钮。
  - `Icon`（Geometry）+ `IconSize`/`IconThickness`；`ClickMotion` = None / Spin / Wobble / Flip；
  - 悬停柔光 + 图标放大 1.1、按压缩放 0.86（BackEase 回弹）、点击涟漪；`ShowMotionArc` 旋转光弧；
  - 颜色口 `GlowBrush` / `RingBrush` / `RippleBrush` / `ArcBrush`，为空时按 `Foreground` 降透明度兜底
    （`OpacityBrushConverter`：柔光 14%、描边 45%、涟漪/光弧 100%），不再出现"悬停变成黄色一坨"的实心覆盖。
- **`KxToolGroup`**（`Views/KxToolGroup.cs`）：玻璃胶囊工具组。`KxCapsuleBorder` 外壳 + 横向排列 + `Spacing`；
  `IsItemItsOwnContainerOverride` 直接以子控件为容器，并覆盖 AutomationPeer 声明为 Group——
  修掉 ItemsControl 默认 ListItem 吞掉按钮 InvokePattern、语义点击落空的问题。
- **`KxNavButton`**（`Views/KxNavButton.cs`）：导航胶囊。`IsActive` 选中态替代 `Tag="True"` 约定；
  `HoverBackground` / `HoverForeground` / `ActiveBackground` / `ActiveForeground` / `ActiveFontWeight` 全可注入，
  为空时按 Foreground 10% / 16% 降透明度兜底。状态优先级：选中 > 悬停 > 常态；
  文字色挂 ContentPresenter，不改 `Button.Foreground`（宿主 DynamicResource 主题绑定不被破坏）。
- **`KxDonutChart`**（`Views/KxDonutChart.cs`）：交互式环形图 + 环绕气泡（自宿主 `DonutChart` 迁移）。
  - 段数据弱类型反射：`Value` / `Brush` / `PaletteKey` / `Label` / `Detail` / `PercentText`；
  - 段色优先级 `Brush` > `PaletteKey` 查宿主字典 > `FallbackBrush`；
  - 悬停浮起 5px + 提亮 18% + 其余段压暗 42%；入场 180ms 扫入；`HoverChanged` / `SetHoverAt` 图例双向联动；
  - 气泡 5 个颜色 DP（Background / BorderBrush / Foreground / MutedForeground / AccentBrush），为空回落系统色；
  - 气泡仍挂**窗口级 AdornerLayer**（不用 Popup，防窗口移动/DPI 变化后飞左上角），环绕定位 + 窗口边界钳制。
- **`OpacityBrushConverter`**（`Converters/OpacityBrushConverter.cs`）：克隆 Brush 并压不透明度，供上述控件兜底。
- **net472 兼容修复**：`Math.Clamp` 与 `string.Contains(…, StringComparison)` 在 net472 不存在，
  新控件改用 `Math.Min/Max`、`KxRadiusAudit` 改用 `IndexOf(...) >= 0`；此前 net472 目标实际编译不过
  （本轮双目标验证时暴露）。
- **`Properties/AssemblyInfo.cs`**：补 `[assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)]`——
  缺它 WPF 找不到 `Themes/Generic.xaml`，自绘控件全部不显示（本轮踩坑）。
- README「控件复用索引」新增图标按钮 / 工具组 / 导航胶囊 / 环形图四个场景行，检索命令补 `Generic.xaml`。

### 验证（宿主 Sinan）

- 库 `dotnet build` 0 警告 0 错误；Sinan 全解决方案 0 警告 0 错误；`dotnet test` 256 通过；
- 实机 1440×900 明/暗主题截图：顶栏三圆钮（UIA 已暴露为三个按钮，语义点击生效）、
  底部导航切换选中态、环形图渲染正常；
- 离屏探针渲染悬停气泡：themed 柔光 `#1FD97706`、fallback 半透明灰；
  气泡白色卡片 10480 像素、位置在环外侧、未飞出窗口。

## V2.4.8（2026-11-28）KxBackground 后台执行门面：异常必达 + 有界并发 + UI 封送（AIris 启动卡顿事故沉淀）

> 宿主 AIris 重启时窗口"鼠标转圈"假死 30 秒，根因是两处**同步网络 IO 跑在 UI 线程**：
> `HttpDetectionEngine.Load` 的 `ProbeAsync(...).GetAwaiter().GetResult()`（Magpie 卡超时 30s）
> 和 `RtspCameraSource.Start` 的 `cap.Start(url)`（RTSP 握手阻塞到 TCP 超时）。
> 这类错误的共同形态是"耗时操作没有离开 UI 线程"——缺的不是线程池，而是**统一出口**。

### Kaleidoscope（主库 V2.4.8，Threading\）

- **新增 `Threading/KxBackground.cs`**（静态门面，零第三方依赖）：
  - `Run(name, work)`：fire-and-forget，工作体异常**必达** `ErrorSink`（裸 Task 的异常
    没人 await 就被静默吞掉，是线上最难查的一类问题）；
  - `RunAsync<T>(name, func)`：要结果的链路，异常正常抛给 await 方；
  - `RunBounded(key, maxConcurrency, name, work)`：同 key 共享 `SemaphoreSlim`，
    超出并发**排队**而不是拒绝（多引擎探活限 2、缩略图生成限核数、设备重连限 1）；
  - `Post(action)`：后台结果回 UI 线程，优先宿主注入的 `UiPost`，其次
    `SynchronizationContext`，都没有才直接执行——库不引用 WPF，可跨 UI 框架复用；
  - `ErrorSink` / `UiPost` 两个注入点，宿主启动时接线（AIris 接到 AppLog 与 Dispatcher）。
- **线程池选型（2026-11-28 调研，勿再重复选型）**：
  | 候选 | Star | 状态 | 结论 |
  | --- | --- | --- | --- |
  | dotnet/runtime 自带 ThreadPool | 18.5k | 微软维护、每日更新 | ✅ `Task.Run` 底层就是它 |
  | Hangfire | 10.2k | 活跃，但定位是持久化作业调度（要存储/服务端） | ❌ 桌面单机过重 |
  | SmartThreadPool | 509 | 最后更新 2023-11，已停更 | ❌ 不维护 |
  | PowerThreadPool | 新项目 | .NET Foundation seed，太年轻 | ❌ 风险高 |
  结论：**线程池用 .NET 内置的（最稳、零依赖），`KxBackground` 只补"异常必达 /
  有界并发 / UI 封送"三件事**，不重复造调度器。
- **AGENTS.md 铁律 5 扩写**：从"UI 线程禁做网络 IO"升级为"UI 线程禁做任何耗时操作"，
  明确禁止 `.GetAwaiter().GetResult()` / `.Wait()` / `.Result` 出现在 UI 线程可达路径，
  并写明第三方线程池调研结论（防后来者重复踩坑选型）。

## V2.4.7（2026-11-28）Infer 模型目录发现：ListModelsAsync + InferModelCatalog（"服务上有哪些模型"变成一次调用，AIris 反哺）

> 宿主 AIris 接入 Magpie 反代网关（yetone/magpie，OpenAI 兼容，本机 127.0.0.1:3425）时，
> 模型名是一长串 id（`workbuddy/deepseek-v4.1-flash`、`trae-cn/glm-5.3-flash-max`…），
> 手抄极易拼错（错一字符就是 404/400），且用户需要频繁在不同提供方的同名模型间切换。
> 各家服务其实都提供模型列表端点，缺的只是"统一解析 + 图像能力识别"这一层——故沉库。

### Kaleidoscope（主库 V2.4.7，Infer\）

- **`InferClient.BuildGroundingPrompt`：纯中文类目被模型忽略 + label 照抄示例**——实测
  DeepSeek V4.1 Flash 在 prompt 只列中文目标（"杯子 / 手机"）时，回包框是鼠标键盘等
  无关物、label 直接照抄示例里的 `"name"`。两处修正：
  ① 补一句中英同义词提示（"If a target name is Chinese, also consider its common
  English equivalent (e.g. 杯子=cup, 手机=cell phone)"）——弱模型的视觉锚点更依赖英文词；
  ② 明确要求 `label` 必须是给定目标原名（"The label must be the target name exactly as
  given"）——否则宿主 `JudgeEngine` 按 label 匹配永远数不到件。
- **新增 `Infer/InferModelCatalog.cs`**：
  - `ParseOpenAi(json)`：解析 OpenAI 兼容 `GET /v1/models`（vLLM / llama.cpp server /
    LMDeploy / Magpie 反代网关通用），取 `id` / `display_name` / `owned_by` /
    `modalities.input`（含 `"image"` 即支持图像）；
  - `ParseOllamaTags(json)`：解析 Ollama `GET /api/tags`，视觉能力按模型名启发式猜测
    （vl / vision / llava / minicpm-v / moondream / gemma3 …）；
  - **图像能力三态**：`InferModelInfo.ImageSupportKnown` 区分"服务声明确定"与"服务未声明只能猜"
    ——UI 不要把"未知"误标成"纯文本"把可用模型挡掉；
  - 视觉模型优先排序（确定支持 → 未知 → 确定不支持，同档按 id 字典序）；
  - 自写括号深度切分（跳过字符串字面量）替代第三方 JSON 依赖，容忍各家网关字段差异。
- **新增 DTO `InferModelInfo`**：`Id` / `DisplayName` / `Owner` / `SupportsImage` /
  `ImageSupportKnown` + 两个展示文案 `Label`（下拉长文案，带图像/纯文本前缀）与
  `ChipLabel`（胶囊短文案，带 owner 区分同名模型的不同提供方）。
- **`InferClient.ListModelsAsync(ep, ct)`**：按协议选端点——OpenAI 兼容 `/v1/models`、
  Ollama `/api/tags`、Anthropic `/v1/models`、CustomJson 直接返回失败（无标准端点）；
  ApiKey 非空按协议带 `Authorization: Bearer` / `x-api-key + anthropic-version`；
  **失败不抛异常**（网络/超时/回包无模型一律 `Ok=false + Error`），超时沿用探活口径 ≤3s。
- **`InferTransportBase`**：`GetAsync` 增加回包文本读取（模型目录要解析 body；探活语义不变），
  新增 `internal GetCoreAsync(ep, url, setHeaders, ct)` 供门面转发，避免上层绕过 InferClient。

### 验证（宿主 AIris）

- 探针：`ListModelsAsync` 对 Magpie 38ms 返回 12 个模型，图像能力标记与排序全对
  （11 个确认支持图像 + 1 个纯文本 `opencode-zen-free/deepseek-v4.1-flash-free` 沉底）；
- 宿主引擎页「Magpie 模型」按钮点开 → 胶囊列表 → 点选即回填协议/地址/模型名全表单；
- 添加引擎弹窗「⟳ 拉取模型」→ 下拉选择 → 名称/许可证/协议/地址/模型名一次填好。

## V2.4.6（2026-11-28）KxFrameSurface 帧呈现面 + KxRenderPolicy 渲染策略 + RtspFrameCapturer 解码后下采样与限流修正（AIris/YoloDetector 双宿主视频卡顿与延时整改）

> 两宿主此前各自手写"每帧新建 BitmapSource"或"自管 WriteableBitmap"预览链路，
> 踩的坑一模一样：5MP 相机帧每帧 20~40MB 分配（GC/LOH 周期性卡顿）、每帧
> Dispatcher.BeginInvoke 无背压（渲染慢于采集时队列无限积压、延迟越拖越大）、
> 无条件软件渲染（叠加分层窗，视频缩放/合成全压 CPU）。本版把三条链路的解法
> 收口成两个库件 + 两处控件增强，宿主只留"推帧"一行。

### 新增 `Kaleidoscope.UI/Views/KxFrameSurface.cs`（帧呈现面）

- **复用 WriteableBitmap**：分辨率/格式不变时零重建、零新对象，每帧原地 `WritePixels`。
- **源格式直拷**：`PushFrame(IntPtr/byte[], w, h, stride, KxFramePixelFormat)`，
  枚举三档（Bgr24 / Bgra32 / Pbgra32）与 GDI+、Skia、OpenCV 内存布局一一对应，
  零格式转换（5MP 24bpp 实测 1~3ms）；支持负 stride（bottom-up）逐行翻转兜底。
- **丢帧背压**：UI 未渲染完时新帧覆盖旧帧，Dispatcher 队列永不堆积（`DroppedFrames`
  诊断计数）；多次推帧合并为一次 `DispatcherPriority.Render` 渲染。
- **`SurfaceChanged` 事件**：首帧/换分辨率/换格式触发一次，宿主挂一次 `Image.Source` 即可；
  `Clear()` 以 null 触发回空态；`MaxFps` 可选限流；`Dispose()` 幂等。
- **alpha 语义红线**（类头注释）：GDI Format32bppArgb / Skia Bgra8888 → `Bgra32`
  直通 alpha；Format32bppPArgb → `Pbgra32` 预乘；错配会让半透明像素爆白或发灰
  （AIris V0.1.5 实测记录）。

### 新增 `Kaleidoscope.UI/Rendering/KxRenderPolicy.cs`（进程渲染策略）

- **默认硬件渲染**（`RenderMode.Default`：硬件优先、驱动异常自动回落，不强制 Hardware）。
- **自动检测远程控制/串流软件**（进程名前缀匹配：GameViewer/向日葵/ToDesk/RustDesk/
  TeamViewer/AnyDesk/贝锐）才切软件渲染——避免远程画面双指针（YoloDetector v2.10.3
  现场结论的库化）。
- **三态覆盖**：`Apply(bool? forceSoftware)`，宿主可从 INI/JSON 注入强制软件/硬件。
- **`IsSoftwareRendering`** 供宿主主窗在基类构造期决定 `UseLayeredWindow`——
  硬件渲染关分层（分层窗强制整窗软件渲染，视频无法走 GPU），软件渲染保分层。

### `KxImageStage` 视频场景增强

- **`GridVisibleWhenFrame` DP**（默认 true 保旧观感）：有帧时是否仍绘制网格底纹。
  真机帧不透明，网格被完全遮挡却仍逐帧重绘（~500 tile/帧）；透明帧（Mock 空场）
  宿主要网格当台面底纹时设 true。
- **`FrameScalingMode` DP**（默认 `BitmapScalingMode.LowQuality` 双线性）：WPF 对缩小
  默认 Fant 高质量重采样，5MP→1MP 软件渲染下单帧 10ms+；视频预览用双线性视觉差异
  几乎不可见，静态大图可设 HighQuality。

### `KxRadiusAudit` net472 兼容修复

- `string.Contains(string, StringComparison)` 是 .NET Core 才有的重载，net472 编译
  报错（CS1501）；改用 `IndexOf(..., StringComparison) >= 0`（语义等价）。

### 新增 `RtspFrameCapturer.MaxPixelWidth`（解码后立即下采样，2026-11-28 追加）

- **问题**：5MP/3MP 主码流（AIris 真机 2304×1296 HEVC @20fps）全尺寸往下传时，
  订阅者每帧要多做三次大图操作：`Clone` 全尺寸 Mat（9MB）→ Mat→Bitmap（9MB）→
  呈现面缩放；合计 10~15ms/帧。消费速率被压到相机生产速率之下时，RTSP 缓冲会
  **永久积压**，画面延时随运行时间固定增大。
- **改法**：`RtspFrameCapturer` 新增 `MaxPixelWidth` 属性（默认 **0 = 不下采样**，
  对需要全尺寸的宿主零影响）。`>0` 时在 `ConvertToBgr` 之后立刻按宽度等比
  `INTER_AREA` 缩放到目标宽（5MP→1600 实测 2~3ms），后续 Clone / 转换 / 推帧
  全部只处理小图；`FrameWidth/FrameHeight` 报告下采样**之后**的尺寸，避免
  "报告尺寸与实际帧不符"。
- **为什么不放在 UI 层**：呈现面下采样发生在链路末端，前面的 Clone/转换已经付过
  大图成本；放在解码输出处一次搞定，整条链路都受益。
- **验证（AIris 真机）**：`cvprobe readstat` 实测 Read 返回间隔 48.2ms（相机帧间隔
  50ms）、立即返回占比 0.0% → 无积压；pair 对比（直连最新帧 vs 屏幕 OSD）14 对
  秒数零偏差 → 呈现层零额外延时。宿主显示帧率 9fps → 20fps（跑满相机）。

### 验证

- `dotnet build Kaleidoscope.UI.csproj`：net472 / net8.0-windows 双目标 0 error；
  `dotnet build Vision/Detection/Kaleidoscope.Detection.csproj`：net472/netstandard2.0
  双目标 0 error。
- 库验收：`run-smoke.ps1` PASS=173 FAIL=0（SKIP=3 为无 HSL 授权环境跳过）。
- 宿主侧：AIris V0.1.19（监控台 + 编辑页接入，单核 63.4%→45.3%；
  放开限流后 20fps 口径 185.9%）、YoloDetector v2.11.4（预览链路接入，
  真机 + YOLO 检测正常；`MaxPixelWidth` 默认 0，其全尺寸检测路径不受影响）。

## V2.4.5（2026-11-28）Infer 层两处真实模型链路修复（AIris 接入 Ollama qwen2.5vl:3b 实测）

> 宿主 AIris V0.1.17 首次用真实视觉模型（Ollama 原生 /api/chat）跑通引擎页，暴露两处
> "探活能过、检测必挂 / 判定必 NG"的库侧缺陷。

### Kaleidoscope（主库 V2.4.5，Infer\）

- **InferTransportBase：HttpClient.Timeout 二次修改异常**——.NET Framework 的 HttpClient
  在发出过第一个请求后禁止再改 `Timeout`（抛 InvalidOperationException："此实例已经启动了
  一个或多个请求。只能在发送第一个请求之前修改属性"）。旧实现每次请求都按 `ep.TimeoutMs`
  改 Timeout，而宿主调用顺序恰好是 ProbeAsync（GET /api/tags）→ DetectAsync（POST /api/chat），
  **第二个请求必炸**，表现为"探活在线、检测永远降级"。改为
  `HttpClient.Timeout = InfiniteTimeSpan`，PostJsonAsync / GetAsync 各自用
  `CancellationTokenSource.CreateLinkedTokenSource(ct)` + `CancelAfter` 控超时（探活仍 ≤3s）。
- **BoxParser：JSON bbox_2d 丢 label**——旧实现 `BuildBox(..., "")` 把模型返回的 label 丢掉，
  而宿主 `JudgeEngine.CountMatched` 明确跳过空 Label 框 → 真实模型即使出框正确也永远
  "缺件 NG"。新增 `FindLabelOfBox`：在 bbox_2d 所在 JSON 对象片段内取 label
  （字段前后顺序都兼容，只扫当前对象不串相邻框）。

### 验证（宿主 AIris V0.1.17）

- `InferClient` 探针：Ollama `/api/tags` 35ms 探活 → 800×600 图检测 22.1s，
  解析出 `blue rectangle (257,194)-(520,394)`，`LABEL_PARSED=True`；
- 宿主引擎页「测试连接」4ms 绿胶囊；监控台真实引擎出框（2592×1944 帧 39.3s），不再回落 Mock。

## V2.4.4（2026-11-28）PlcSyncWriteFloats 批量浮点写——三区回写 150 次 PLC 事务降为 3 次（HJVision 尺寸站完成超时治本）

> 宿主张 HJVision 现场实锤（2026-11-26 09:30 L型连接器 ST10 尺寸1"检测超时"）：PLC 人机屏
> 按自身 10s 完成窗判定，VPP 本地实测仅 0.79s，但 `WriteZoneAll` 逐项 `StepAddr(+2)` 逐 Float 写，
> 50 项 × 3 区 = 150 次独立 PLC 事务；ST10-1/ST13 两组并发共享 `PlcNetComm_Que` 单消费线程，
> 队列被灌满后单件回写段实测 4~7 秒（空闲单次写 10~14ms、拥塞 40~50ms），叠加消费延迟即超窗。

### 改动

- **`Kaleidoscope/Services/PlcNetCommQue.cs` 新增 `PlcSyncWriteFloats(devID, address, float[], timeoutMs=5000)`**：
  一次事务写连续 Float 块（三区各 50 项 = 100 字），复用既有 `DataTypeWR.IsFloat` 消费分支
  （`_PlcDevices[devID].Write(address, float[])`），字序/字节布局与单值 `PlcSyncWriteFloat` 同源，
  不做手工拆字；入队前 `Clone` 数组，防调用方复用缓冲区被消费线程读到改过的内容；
  参数校验（devID<0/地址空/数组空回 false）；Mock 分支逗号拼接 `FakePlcWrite`；失败语义同
  `PlcSyncWriteInt32`（已触发重连，调用方本轮放弃）。
- **为什么放在库而不是宿主**：批量浮点写是"PLC 队列 + HSL 同一 float[] 写分支"的通用能力，
  任何宿主做多区回写都会遇到同款事务风暴；放库内与 `PlcSyncWriteWords`（定长字块）成对，
  宿主脚本只负责组数组 + 重试策略。
- **宿主侧配套（HJVision）**：`RunScript_欧姆龙PLC.cs` 的 `WriteZoneAll` 改三份
  `float[SizeZonePlcPack.MaxItems]` 定长数组 + `WriteZoneBlock`（每区一次块写 + 3 轮重试，
  名单外槽位写 0 顺带清残留），"三区上报"日志行尾追加 `块写=XXms`（改造前 4000~7000ms，
  预期 <100ms）。

### 验证

- 主库 MSBuild 构建 0 error；acceptance-test 冒烟 `PASS=173 FAIL=0 SKIP=3`（SKIP=HSL 授权无环境）。
- HJVision 侧：主工程构建 0 error；一键回归 24 批全 PASS；现场首件按点表复核
  D3000/D4000/D5000（ST10）与 D3200/D4200/D5200（ST13）浮点值与 `块写=` 毫秒数
  （字序由 HSL 同一 float[] 写分支保证，首次上机仍按点表核对一遍）。

## V2.4.3（2026-11-25）无边框窗/弹窗支持"关分层保 ClearType"（Sinan 宿主反哺）

> 宿主 Sinan 反馈"整窗文字发虚"：WPF 分层窗（`AllowsTransparency=True`，`WS_EX_LAYERED`）
> 的最终呈现面是 32bpp ARGB 位图，系统会**强制关闭 ClearType**，9~11.5px 中文整窗退化为
> 灰度抗锯齿。第二层是 `DropShadowEffect` 把"元素 + 整棵子树"位图化，卡片内文字再糊一次。
> 本轮给两个基类补显式的非分层口径，宿主一行 override 即可切换，默认行为不变。

### Kaleidoscope.UI（V2.4.3）

- **`ChromeBorderlessWindow` 新增 `protected virtual bool UseLayeredWindow => true`**
  （`Views/ChromeBorderlessWindow.cs`）：构造期定格（`AllowsTransparency` 只能窗口初始化前设，
  XAML 属性太晚）。派生类 override 返回 `false` 即走非分层 + `SetWindowRgn` 物理圆角
  （半径取 `Fn.ShellRadius`，DIP×DPI 转物理像素），恢复窗口 ClearType；
  `Loaded/SizeChanged/StateChanged/DpiChanged` 四入口重裁（跨屏 DPI 变化必须重算）。
  非分层窗 `Background` **必须由宿主设不透明主题底色**（四角/首帧不露系统白底）。
- **`ChromeDialogWindow` 非分层分支补 `DpiChanged` 重算 Region**，且非分层时
  **不再给骨架卡片挂 `Fx.WinShadow`**：投影本就被 Region 裁掉（看不见），挂着只会把
  "卡片 + 整棵内容子树"位图化，弹窗文字退化为灰度抗锯齿（宿主实测亚像素色偏 1.32→5.84）。
- `ApplyRoundWindowRegion` 口径不变（最大化 `SetWindowRgn(hwnd, IntPtr.Zero)` 清 Region，
  还原时重挂），无边框窗与弹窗继续共用同一份 Win32 实现。

### 验证（宿主 Sinan）

- 库 `dotnet build` 0 error；Sinan 全解决方案 0 警告 0 错误，199 条测试全过；
- 登录页 / 主窗 / 6 个业务弹窗实机目检：ClearType 恢复、Region 圆角正常、
  最大化四角直角无白边、1280×800 布局无溢出；圆角自检 `[圆角自检·…]` 通过。

## V2.4.2（2026-11-24）标题条副题改走主题键 + 圆角自检不再误报胶囊（Sinan 宿主二次反哺）

> 宿主 Sinan 补齐详情页弹窗时暴露两个库内缺陷：一个是"硬编码白色"在浅色标题条上不可读，
> 一个是自检器把自己的正解当成了错。两个都属于"库替宿主做假设"的同类问题。

### Kaleidoscope.UI（V2.4.2）

- **`TitleBar` 副题颜色改走键 `Brush.Shell.TitleSubFg`**（`Views/TitleBar.cs`）：原先硬编码
  `0xB8FFFFFF`，只有"深色渐变标题条"（CureLine / HJVision 口径）看得见；Sinan 的标题条是
  浅米色渐变，白字几乎不可读。改为优先取宿主键，**取不到回落原白色**——老宿主零改动、
  零键板变更。宿主想调副题颜色只需在自己的 Light/Dark 键板各加一行。
- **`KxRadiusAudit` 排除 `KxCapsuleBorder`**（`Views/KxRadiusAudit.cs`）：胶囊控件构造即把
  半径绑到 `ActualHeight/2`，当元素"比高还窄"（单字状态徽标 18×20，半径 10）时必然满足
  "横向半径 > 宽/2"，但 WPF 把横向钳到 9 画出来**正是胶囊该有的样子**。不排除的话每块单字
  徽标都报一条 WARN——Sinan 实测一次扫描 6 条全属此类，真问题会被噪音淹没。

### 验证（宿主 Sinan）

- 库单独 `dotnet build` 0 警告 0 错误；Sinan 全解决方案 0 警告 0 错误。
- 修前日志：`[圆角自检·页面切换] 共 6 处会被画成椭圆`（全部是 `KxCapsuleBorder "Bd"`）；
  修后：`[圆角自检·页面切换] 通过：未发现会被画成椭圆的圆角。`
- 弹窗副题实机目检：浅色主题下 `P7391-027 · 接近开关动作节拍偏慢` 清晰可读。

## V2.4.1（2026-11-24）胶囊圆角从"记得写对"变成"默认正确"：KxCapsuleBorder + KxRadiusAudit（Sinan 宿主反哺）

> 宿主 Sinan 2026-11-24 再次复现"按钮圆角太尖锐"：设计稿 CSS `border-radius:99`，XAML 照抄
> `CornerRadius="99"`。这是 HJVision（2026-10-30）、AIris（V0.1.12）、Sinan 第三次同款返工；
> 库内早有 `CapsuleRadiusConverter` 和「禁手写 99」注释，但用法是一长串 Binding，新宿主查不到、
> 想不到——纪律只写在文档里等于没落地。本轮把"正确写法"做成一行控件，把"错误写法"做成可执行审计。

### Kaleidoscope.UI（V2.4.1）

- **KxCapsuleBorder**（`Views/KxCapsuleBorder.cs`）：Border 子类，构造即把 `CornerRadius` 绑定到自身
  `ActualHeight/2`（竖向窄条用 `Axis="Width"` 取宽度一半）；布局尺寸变化自动跟随，任意高度都是正圆端头。
  继承 Border，宿主模板只需替换标签，既有样式/触发器/`x:Name` 不受影响。
- **KxRadiusAudit**（`Views/KxRadiusAudit.cs`）：运行时圆角体检器，遍历可视树（含 ControlTemplate
  内部展开的元素），把 `CornerRadius > min(宽,高)/2` 的 Border 逐条报出（尺寸/四角值/模板父/Name），
  返回命中数；`failFast` 可抛异常接 CI，`Tag="KxRadiusAudit.Skip"` 白名单放行故意的大半径拱形。
- **UiConverters** 补 `CapsuleRadius` 静态单例（README 宣称五个单例，此前漏了这一个）。
- README「控件复用索引」新增胶囊圆角场景行 + 「圆角自检」接入说明。

### 验证（宿主 Sinan）

- 库单独 `dotnet build` 0 error；Sinan 全解决方案 0 warning / 0 error。
- 反向验证：临时放一个 124×30 / `CornerRadius="99"` 的 Border，Debug 自检在日志报出
  "124×30 的元素 CornerRadius=99，短边一半只有 15 → 会画成椭圆"；删除后复测 0 命中。

## V2.4.0（2026-11-22）新增 Infer 推理协议适配层：四视觉协议 + JEV Decisions 决策协议（AIris 宿主反哺）

> 宿主 AIris 引擎页调研定版：本地部署形态多元（vLLM / llama.cpp server / Ollama / 自研
> FastAPI / 云端），差异只在"信封"（端点/头/传图字段/回包结构）——信封收口成协议层，
> 上层门面统一，换部署形态只改下拉框。

### Kaleidoscope（主库 V2.4.0，新目录 Infer\，命名空间 Kaleidoscope.Infer）

- **零第三方依赖**：JSON 手拼/轻扫（Json.cs），HTTP 走 BCL System.Net.Http（TLS1.2 静态收口），
  图像以 JPEG byte[] 过接口（不引 System.Drawing，WinForms/WPF 宿主通用）。
- **协议传输器**（IInferTransport + InferTransportBase 共用基座，失败转 Ok=false 不抛异常）：
  OpenAiTransport（/v1/chat/completions，image_url=data URI，Bearer）、
  AnthropicTransport（/v1/messages，base64 source 块，x-api-key+anthropic-version，
  system 顶层字段，content[].text 拼接）、OllamaTransport（/api/chat stream:false，
  images=**裸 base64 数组**非 data URL）、CustomJsonTransport（POST /detect 自研契约框直出）、
  DecisionsTransport（JEV 决策协议：choice/score/noul 三题型，兼容 TypeSafe 原生
  /v1/systemone 与 OpenRouter /api/alpha/decisions 端点——云端文本决策模型，无图像输入，
  供宿主可选语义决策通道，不进生产主链路）。
- **BoxParser**：回包文本 → 0~1000 归一化框。策略①JSON bbox_2d 数组（Qwen2.5-VL grounding
  默认形态，容 ```json 围栏）；②\<box\> 标签（LocateAnything 文本形态，两种写法都收）。
  钳位/端点校正/零面积丢弃；**无置信度字段（宿主语义红线，全链路判定走 ROI-IoU）**。
- **InferClient 门面**：DetectAsync（组三句式 grounding prompt → transport → BoxParser）、
  ProbeAsync 探活（openai:/v1/models、ollama:/api/tags、custom:/health、anthropic:配置即就绪）。

### 验证（宿主 AIris V0.1.7）

- 编译 0 error；四协议组包格式对照官方文档逐字段核对；探活对无服务地址友好降级；
  JEV Decisions 组包/解包单测口径（choice/noul 回包扫描）通过。

## V2.3.7（2026-11-22）KxImageStage 叠加画布可交互修复（AIris 宿主 ROI 拖拽实踩）

> 宿主 AIris 配方编辑页要在取像舞台上放**可鼠标拖拽的 ROI 框**（移动/四角缩放/拖画新框），
> 发现内置 Overlay 画布构造为 `Collapsed + IsHitTestVisible=false` 且从未翻开——画上去的
> 元素既不显示也收不到鼠标，属 V2.3.6 引入的库侧遗留缺陷（监控台此前画检测框实际也没显示出来）。

### Kaleidoscope.UI（V2.3.7）

- **Overlay 恒可见 + 可命中**：构造改 `new Canvas()`（默认 Visible + IsHitTestVisible=true）。
  空画布无背景不拦截任何空白点击——监控台"纯画框"用法行为零变化；宿主可在画布上放
  可交互元素（拖拽框/角手柄），"空白处按下"由宿主在画布上自挂事件判命中元素为空实现。
- 类头注释补【V2.3.7 可交互口径】说明。

### 验证（宿主 AIris V0.1.7）

- 编译 0 error；监控台检测框叠加恢复显示；编辑页 ROI 拖拽三件（移动/缩放/画新框）实点验证通过。

## V2.3.6（2026-11-22）KxImageStage 内置帧显示管线：傻瓜式喂帧 + 扫描联动（AIris 宿主反哺）

> 宿主 AIris 第八~九轮反馈：①取像控件要对标 HJVision VisionPreviewHost 的"傻瓜式
> 复用"——黑盒逻辑全在控件内，宿主一行绑定即得完整取像显示（单图/实时视频通吃）；
> ②**显示图像/实时视频时自动关闭扫描动效，只有初始空态（无帧）才有扫描**——封装
> 进控件，外部调用自动保证；③全舞台"一层网格+扫描"（画面内容不带装饰网格）。

### Kaleidoscope.UI（V2.3.6）

- **KxImageStage 内置帧显示三件**：帧图 `Image`（ZIndex=0）/ 叠加画布
  `public Canvas Overlay`（ZIndex=5：画面上、扫描带下，宿主 code-behind 直接取用
  画检测框/标定框）/ 空态文本（弱化前景键 `Brush.Shell.FgDim`）。层序全 SetZIndex
  锁死不变；**纯装饰用法零破坏**——不喂帧=内置三件全 Collapsed，V2.3.5 用法原样可用。
- **双喂帧入口（二选一红线：同实例禁混用）**：
  ①绑定式 `FrameSource="{Binding FrameImage}"`（MVVM 口径，ImageSource DP）；
  ②命令式 `ShowFrame(ImageSource)` / `ClearFrame()`——**任意线程安全**（内部
  Dispatcher 封送，帧线程直调不崩，对标 HJVision"检测线程直调 VM"口径）。
- **新 DP**：`IdleText`（空态文本，null/空=不显示；有帧自动隐藏、无帧自动回来）、
  `FrameStretch`（默认 Uniform，letterbox 对齐网格舞台，监控画面口径）。
- **扫描联动（封装内建，宿主零接线）**：有效开关内含 `FrameSource == null`——
  有帧自动停扫描（带子收起 + 清动画时钟，防空转口径），清帧回空态自动恢复。
  扫描只属于"初始空态"：画面/视频不被光带干扰，帧流高频重绘期动画时钟不再叠加
  开销（分层窗软渲染性能口径的自然延伸）。

### 验证（宿主 AIris V0.1.5）

- 编译 0 error；浅色屏摄逐位采样：舞台底 #E9EEF8 命中、18px 网格透底、透明帧
  零件浮层清晰、无第二层台面网格；**有帧连拍 diff=0**（扫描停实锤——同参数
  V0.1.4 纯装饰版连拍 diff 显著）；Mock"空场透明帧"按契约即"有帧"，故宿主演示
  链路空态扫描只在"未启动检测"前出现——联动契约正确执行；存档链路 alpha 保留
  实测（零件半透明像素 A38 / 底 A0）。
- 宿主侧配套（AIris 主仓 V0.1.5）：Mock 帧透明化 + `Imaging.ToBitmapSource`
  保 alpha 改造（**alpha 语义红线：GDI 直通 alpha 必须配 `PixelFormats.Bgra32`，
  喂 Pbgra32 预乘会把半透明像素当预乘值解读、显示叠底溢出爆白**——实测教训）。

## V2.3.5（2026-11-22）取像舞台控件首件：KxImageStage（舞台底/网格/扫描光带动效，AIris 宿主反哺）

> 宿主 AIris（视觉检测防错平台）诉求：①取像区做出 UI 设计稿的扫描动效（深色舞台底
> + 网格 + 主色扫描光带 4.2s 循环——"工业视觉的经典视觉语言"）；②深色模式下取像区
> 不再透出面板色；③做在库基类控件上，其他项目引用直接复用。用户追加：**控件主体
> 颜色与扫描颜色做成可配置 DP**，复用性更高。

### Kaleidoscope.UI（V2.3.5）

- **新增圆角矩形档状态胶囊 `KxChip` + `KxChipText`**（ShellStyles.xaml，AIris 宿主
  反哺）：与既有 `StatusChip`（纯药丸，CapsuleRadiusConverter 半圆端）同 Tag 语义档
  （Ok/Warn/Ng/Err/Pri）/同默认底色，唯一差异=形状 `CornerRadius=7`（KxLangButton
  同口径圆角矩形）。**两档并存缘由**：纯药丸在矮胶囊上两端尖弧"太尖锐"（AIris 用户
  V0.1.1 否过顶栏、V0.1.4 又抓到页面 7 处手写 `CornerRadius=99` 残留漏改）——圆角
  矩形档成为多数宿主首选后沉库，宿主查复用索引直接拿正确形状，禁再手写；
  HJVision 等药丸口径宿主不受影响（StatusChip 原样保留）。

- **新增 `Views/KxImageStage.cs`**：取像"舞台"容器控件，继承 `Grid`——宿主 XAML
  子元素直接落 Children，宿主 code-behind 对 ActualWidth/Height、SizeChanged 的既有
  用法零改动。层序用 SetZIndex 锁死（不依赖 Children 顺序）：[ZIndex=-2] 舞台底
  Border → [ZIndex=-1] 网格 Rectangle（DrawingBrush Tile 平铺、1px 双向线、
  Viewport/Viewbox Absolute 按 GridStep 步距）→ [默认 0] 宿主子内容 → [ZIndex=10]
  扫描光带 Rectangle（TranslateTransform.Y 从 −h 扫到 +h，linear Forever）。
  WPF 负 ZIndex 子元素画在 Panel Background 之上、普通子元素之下，正好承载装饰层。
- **三色可配置 DP（复用核心）**：`StageBackground` / `GridLineBrush` / `ScanBrush`
  三个 Brush DP 默认 null → 构造期 SetResourceReference 主题键（`Brush.Shell.StageBg`
  / `StageGridLine` / `StageScan`，DynamicResource 跟随宿主深浅换肤）；宿主显式设
  本地值即覆盖（本地值优先级高于资源引用）——不配=主题自动配色，配了=项目自定义
  原色。内部元素接线用代码 Binding（Pen.Brush 也是 DP，未冻结 Freezable 可绑定）。
- **行为 DP**：`ScanEnabled`（默认 true）/ `GridStep`（默认 18=设计稿口径）/ 
  `ScanDuration`（默认 4.2s）；**库级总闸** `KxShellDefaults.EnableStageScanMotion`
  （缺省 true，宿主一键关全局动效）——有效开关 = 总闸 && ScanEnabled && IsVisible。
- **生命周期防空转**（分层窗软件渲染红线口径）：IsVisible=false / Unloaded 双停
  （BeginAnimation(null)），恢复可见/Loaded 且有效开关为真再 Begin；未布局
  （ActualHeight<1）跳过等 SizeChanged。
- **动画帧率降档（实测口径，性能关键）**：`Timeline.SetDesiredFrameRate(anim, 10)`
  ——WPF 动画时钟缺省 60fps，每 tick 触发分层窗整窗重绘，宿主 AIris 屏摄验证期间
  CPU 增量实测：60fps 动效稳态 ~85-90% 单核，最小化（IsVisible=false 双停）骤降
  ~15% 实锤主因；降 10fps 后稳态 ~50%（动画纯增量 ~10%）。扫描带慢位移
  （4.2s 一轮，10fps 每帧 ~38px）肉眼平滑无跳感。**通用红线：分层窗软渲染宿主的
  装饰性动画必须设 DesiredFrameRate（≤10fps 量级），60fps 时钟不可接受**。
- **缺省键板两板各补 3 键**（`DefaultLight|Dark.xaml`，两板键集一致）：`Brush.Shell.StageBg`
  （浅 #E9EEF8 / 深 #060B16，设计稿相机舞台口径）+ `StageGridLine`（浅 #1A5064A0 /
  深 #1A7E96BE，主蓝灰 10%）+ `StageScan`（各板主色 10% 透明度整面渐变，0.46 停靠
  最亮、92% 渐隐——浅板主色 #1E90FF、深板 #2E8FE0）；DefaultLight 头注释键名清单
  同步登记。
- **适用边界（登记进 README）**：纯 WPF 项目适用（半透明画刷直写，无 HWND 合成丢
  α 问题）；WinForms/HWND airspace 场景（Cognex ActiveX 等 HWND 盖住 WPF 元素）
  不适用——网格须 WinForms 侧自绘、半透明须预混实色（HJVision 口径）。

### 验证（宿主 AIris V0.1.4）

- AIris 主仓 MonitorPage 取像区 StageGrid（Grid）替换为 `ui:KxImageStage`，三子元素
  原样保留、code-behind 零改动；编译 0 error；深浅两模式屏摄目检舞台底+网格+扫描
  光带可见（深色 letterbox 像素采样 #060B16 逐位命中），间隔半周期连拍确认光带位移
  （动效在跑）；检测框叠加（Mock 放件贴合）/空态文本/页面切换（切走卸载→切回
  重启动画）/最小化-还原全回归无恙；
- **性能实测（CPU 增量采样）**：60fps 动效稳态 ~85-90% 单核 → DesiredFrameRate=10
  修复后 ~50%（动画纯增量 ~10%；最小化护栏实测 86%→15%）；

## V2.3.4（2026-11-22）UI 复用纪律多锚点沉淀：README 接入必读节 + 五字典/三基类类头路标（AIris 宿主实训反哺）

> 宿主 AIris 主窗导航胶囊漏查库内 `KxLangButton`（自绘 ControlTemplate 还漏清 WPF
> 默认焦点虚线框，"胶囊效果很奇怪"）。根因不是库缺控件，而是"开工先查索引"这个动作
> 没有可靠触发点——宿主 AGENTS.md 绑定单一仓库、AI 工具记忆绑定单一工具，换工具或
> 换宿主开发即失效。本版把路标埋进宿主接入库的**每一条必经之路**，任何 AI Agent
> 工具、任何宿主项目都绕不开：clone 库先读 README → App.xaml 合并字典开五文件 →
> 启动链设 KxShellDefaults → 建弹窗/主窗继承两个窗基类 → 查样式键 grep 五字典。

### Kaleidoscope（V2.3.4，纯文档无代码改动）

- **README.md** 新增「宿主项目 UI 接入必读（人 + AI Agent 通用）」节（快速开始之前，
  仓库入口第一屏）；
- **Themes/ 五字典**（DefaultLight / DefaultDark / ChromeStyles / FreshStyles /
  ShellStyles）文件头注释加「宿主 UI 开工必读」路标段——宿主合并字典与查键 grep
  的必经文件；
- **Views/ 三类头**（KxShellDefaults / ChromeDialogWindow / ChromeBorderlessWindow）
  注释加同款路标——宿主启动链与建窗的必经接触点；
- 路标只负责把人和 Agent 引过去，细则本体仍是 `Kaleidoscope.UI/README.md`
  「控件复用索引（按场景查）」节 + 仓库根 AGENTS.md 铁律 7。

## V2.3.3（2026-11-22）TitleBar 标题条渐变底被 Loaded 兜底 ClearValue 误杀——白标题栏根治（HJVision 宿主 51 窗目检抓获）

> 宿主张 HJVision 用户目检：弹窗标题栏渐变蓝（Brush.HeaderGrad）变白、白字白底几乎不可读。
> 对照实验（git bisect 式两轮构建）锁定：V2.1.0 迁库当轮即已白（非 V2.2.x~V2.3.x 引入），
> 沉库轮目检漏看了标题条颜色，潜伏三天。

### Kaleidoscope.UI（V2.3.3）

- **TitleBar.ApplyTitleBackground 的 null 分支由 ClearValue 改 SetResourceReference**：
  ClearValue 清的是本地值层——而 BuildSkeleton 里 `SetResourceReference` 放置的资源引用
  表达式**就在本地值层**，ClearValue 把 Brush.HeaderGrad 键引用一并清掉，Background 回落
  null（透明）→ 标题条露出白卡片底。构造函数的 Loaded 兜底对 null（绝大多数窗 XAML 未设
  TitleBackground）无条件触发，等于每窗必中。修复后 null=显式重装键引用（幂等，兜底反复
  触发无害）；显式 Brush 照旧打本地值压过键引用（MBox 四态语义渐变场景不受影响）。
- **血泪归档（TitleBar 类头【血泪随迁】）**：同一行代码跨架构换代要重审语义——宿主 XAML
  Setter 时代"null=ClearValue"正确（键引用在样式层，ClearValue 只清本地值层、值回落样式
  层键引用仍在）；2026-11-19 迁库去 XAML 化改代码 SetResourceReference 后语义悄然变化。
  ClearValue 语义=清本地值层**一切条目**，资源引用表达式也在其中。

## V2.3.2（2026-11-21）分层窗决策改虚属性钩子：`protected virtual bool UseLayeredWindow` 让派生类 override 真正关掉分层（HJVision 宿主反哺）

> 宿主张 HJVision（WPF 视觉检测）实测血泪：含 WindowsFormsHost/HwndHost 的弹窗内嵌
> 显示区**整块不渲染**——WinForms 侧连 WM_PAINT 都收不到、`GetWindowRgn` 报错、
> EXSTYLE=0x00080000 实锤带 WS_EX_LAYERED，预览区只剩纯底纹。根因是本基类构造函数里
> `_layered = UseLayeredTransparency` 读到的永远是 DP 缺省值 true：XAML 的
> `UseLayeredTransparency="False"` 要到 `InitializeComponent` 才赋值，晚于基类构造。

### Kaleidoscope.UI（V2.3.2）

- **新增派生类钩子 `protected virtual bool UseLayeredWindow`**（缺省 `=> UseLayeredTransparency`）：
  构造函数改 `_layered = UseLayeredWindow`。虚属性在基类构造期求值会派发到派生类 override，
  因此派生类写 `protected override bool UseLayeredWindow => false` 才真正关掉分层窗
  （子 HWND 恢复渲染）；非分层分支的 SetWindowRgn 物理圆角/投影留白归零逻辑不变。
  **红线**：窗内嵌 `WindowsFormsHost` / `HwndHost`（VisionPro 显示区、Cog 工具块编辑器等）
  必须 override 返回 false，否则子 HWND 整块不渲染。
- **`UseLayeredTransparency` DP 注释改口径**：该 DP 现在**只影响自身读取方，不决定窗模式**；
  要关分层请 override 钩子，XAML 里写 `UseLayeredTransparency="False"` 无效（构造期已定格，
  事后赋值只是改一个没人再读的 DP）。
- 宿主接线实况：HJVision 侧 DisplayMark / SearchRegion / ZeroCalib / JobEdit 四窗 override=false，
  另有六窗（无 HwndHost）删除 XAML 里那行无效属性；五处取像/预览显示区迁移到统一底座后，
  浅色 + 深色两轮真机目检全部正常，24 批回归 ALL-PASS。

## V2.3.1（2026-11-20）主窗内容块圆角化：`Fn.ShellRadiusBottom` 令牌 + `KxRoundedClip` 圆角裁剪附加属性（ProductionStatistics 宿主反哺）

> 宿主 ProductionStatistics 用户反馈"外壳圆角了，但内容块四角还是直角"：顶栏白块上缘、
> 页签带下缘、状态条四角、卡片内 DataGrid 表头/行底四角都是直角，与外壳圆弧错位。
> 本版把宿主需要的两件通用能力沉淀进库，宿主自身只写一行 XAML 挂接。

### Kaleidoscope.UI（V2.3.1）

- **新增语义键 `Fn.ShellRadiusBottom`**（`Themes/DefaultLight|Dark.xaml`）：底缘圆角
  `0,0,10,10`（深色板同口径取 `0,0,9,9`），与 `Fn.ShellRadiusTop` 成对补全"上缘/下缘"
  令牌组——页签带/底栏等内容块贴容器下缘时用，宿主挂 `CornerRadius="{DynamicResource Fn.ShellRadiusBottom}"`。
- **新增圆角裁剪附加属性 `Views/KxRoundedClip.cs`**：`Border.CornerRadius` 只裁自身背景
  **不裁子元素**（库内 `ChromeDialogWindow.cs` 类头注释早已记录此坑），卡片内放 DataGrid/
  图片等自带方角背景的子元素时四角盖过圆弧。本属性一行 XAML 收拢标准解法：
  `ui:KxRoundedClip.Radius="12"`——Loaded/SizeChanged 按元素实际尺寸同步圆角矩形 Clip
  （几何实例按元素复用，拖拽缩放零分配），Radius=0 摘除恢复方角；语义同
  `ChromeBorderlessWindow.UpdateRootClip`（元素自身坐标整体裁剪），与弹窗基类的
  "卡片内容内缘裁剪"是两种口径，类头已注明勿混用。宿主主表格/查询表格挂 12
  （=卡片 18 − 网格内边距 6，同心圆弧）。
- 宿主接线实况：顶栏 `CornerRadius={Fn.ShellRadiusTop}`、页签带 `{Fn.ShellRadiusBottom}`、
  状态条四角 `{Fn.ShellRadius}`（最大化归零/还原挂回由宿主 窗口_StateChanged 与根 Border
  同步处理）、主表格/查询表格 `ui:KxRoundedClip.Radius="12"`；还原态/最大化态截图目检
  四角全部跟随圆弧。

## V2.3.0（2026-11-19）业务壳族十一件：卡片式看板主窗全切反哺（ProductionStatistics 宿主）

> 宿主张 ProductionStatistics（WPF 生产统计看板）按"可迁的直接用库键、库没有的沉淀进库"
> 完成主窗 UI 真接入（上一轮只是引用程序集）。本版收下宿主验证过的**业务壳族**：
> 全部 keyed 样式、零硬编码色（走 `Brush.Shell.*` / `Fn.*` / `Fx.*` 语义键）、
> 视觉口径逐像素取自宿主现状（卡片圆角 18 / 主题开关 64×32 / 双行页签圆角 9 /
> 语言胶囊圆角 7 / 稼动率圆环 46px 描边 5）。

### Kaleidoscope.UI（V2.3.0）

- **新增业务壳族样式（`Themes/ShellStyles.xaml`）**：
  - `KxThemeSwitch`：主题开关滑动轨道（3D 轨道 + 月/日图标，两板同值刻意不随主题变，
    见 DefaultLight 注释）；`KxShiftTab`：双行班次页签（ToggleButton，选中主色弱底 +
    主色描边 + 加粗）；`KxLangButton`：语言单选胶囊（RadioButton，选中实主色）；
  - `KxCard`：投影卡片（`Fn.ShellCardRadius`=18 + `Fx.ShellCardShadow`）；
    `KxIconBox`：26×26 主色弱底图标方块；`KxTopBar`：顶栏容器（面板底 + 下边线 + 20,14）；
  - `KxInfoBox`：提示框（`Tag="Ok/Warn/Ng/Pri"` 语义弱底 + 同色描边）；
    `KxStatusDot`：状态灯圆点（Tag 语义换 Fill，宽高可覆盖）；
  - `KxRingBg` / `KxRingValue`：稼动率圆环底环/值环（描边 5，弧长由宿主代码设
    `StrokeDashArray`）；`KxSlimScrollBar`：10px 细滚动条（垂直/水平双模板，
    宿主隐式化用 `BasedOn="{StaticResource KxSlimScrollBar}"` 再造，不双份并存）。
- **`StatusChipText` 补 `Tag="Pri"` 触发**（原 Ok/Warn/Ng/Err 四态，主色提示文字复用同一件）。
- **缺省键板补 9 键**（`DefaultLight.xaml` / `DefaultDark.xaml` 各 90 键、两板键集一致）：
  `Brush.Shell.ThemeTrack/ThemeTrackOn/ThemeTrackBorder/ThemeKnob/ThemeKnobOn/ThemeMoonFg/ThemeSunFg`
  （主题开关七键，两板同值）+ `Fn.ShellCardRadius` + `Fx.ShellCardShadow`/`Fx.ShellTheme*Shadow`。
- **库内 `{StaticResource Fn.*}` 统一改 `{DynamicResource Fn.*}`（8 处）**：
  宿主题切换=替换键板字典，`StaticResource` 会把首次解析值固化在元素上，
  换主题后圆角/字体等不变——本版起库内样式对键一律 DynamicResource
  （**库新增样式红线：禁止 StaticResource 引用键板**）。
- **宿主反馈的键契约红线（写进 README）**：宿主两本主题字典的键集必须完全一致
  （只补一本 → 切主题时该处颜色不跟着变，编译期静默）；宿主补段必须写字面值、
  禁止 `<StaticResource ResourceKey=.../>` 元素转发（net472 BAML 键值错位）。

### 验证

- ProductionStatistics 主窗全切后：深浅双主题运行时切换、1280×900 / 1500×920 /
  1920×1080（真最大化）三档目检通过；宿主侧 `Run-ThemeContractTests.ps1`
  静态契约 `PASS=9 FAIL=0`（键集 133/133、库键 ⊆ 宿主键板、零元素转发）。
- 库工程 `dotnet build Kaleidoscope.UI/Kaleidoscope.UI.csproj` 0 error 0 warning（net472 + net8.0-windows 双目标）。

## V2.2.0（2026-11-19）主窗形态骨架基类首件：ChromeBorderlessWindow（宿主 YoloDetector 反哺）

> 宿主 YoloDetector（net472，v2.11.2）把 v2.10.2/v2.10.3 两轮实测沉淀的"真圆角
> 无边框主窗骨架"（自绘顶栏 + WindowChrome + 分层透明 + 最大化工作区钩子）整体
> 改继承库新基类，宿主 code-behind 删手抄骨架 ~130 行；全量回归 182 用例全绿 +
> GUI 冒烟通过 + desktop 三态像素级目检（正常/最大化/还原）零视觉变化。

### Kaleidoscope.UI（V2.2.0）

- **新基类 `Views/ChromeBorderlessWindow`**：无边框圆角窗**纯行为骨架**，与
  ChromeDialogWindow（弹窗形态，键板视觉一体）并列成对，补齐"主窗/自绘标题栏窗"
  形态（原第二波规划"主窗基类"的行为地基）：
  - **零键板依赖**：不引用任何 Brush.*/Fn.* 语义键、不插任何视觉元素——底色/圆角/
    顶栏全部由子类 XAML 根 Border 自绘，宿主不合并库字典即可使用（与弹窗基类的
    本质差异：弹窗吃库视觉体系，主窗吃宿主视觉体系）；
  - 行为集（全部 YoloDetector 生产验证、值一字未动）：WindowStyle=None +
    AllowsTransparency + Background=Transparent（分层真圆角三件套）；WindowChrome
    外壳（CaptionHeight=DP 缺省 34 / ResizeBorderThickness=DP 缺省 6 /
    GlassFrameThickness=0 / UseAeroCaptionButtons=false）；根 Border 圆角 Clip 同步
    （约定 Window.Content as Border；Loaded/SizeChanged/StateChanged 三入口，几何
    实例复用零分配）；最大化圆角归零/还原恢复（CornerRadius=DP 缺省 10，YoloDetector
    传 14）；
  - **WM_GETMINMAXINFO 最大化工作区修正**（`FixMaximizedToWorkArea` DP 缺省 true）：
    库内首件——WindowChrome 默认最大化盖任务栏（bounds 探出 7px/边，v2.10.2 实测），
    窗口过程钩子把最大化目标改写为最近显示器工作区（handled=true 阻止 DefWindowProc
    覆盖）。弹窗基类的可最大化窗（Resizeable=true 的日志/报警窗）暂未带此修正，
    等 HJVision 诉求再融（不主动改已有宿主行为）；
  - 刻意不做：标题条/系统三钮（各宿主样式差异大，留宿主自绘）、非分层
    SetWindowRgn 分支（无验证过的口径不收，含 HWND 的窗勿用本类——分层窗 HWND
    不渲染红线写进类头，走 ChromeDialogWindow.UseLayeredTransparency=false 形态）。
  - 接法：子类 XAML 根元素类名改为本类 + 根内容包圆角 Border + 根元素传
    `CaptionHeight`/`CornerRadius` DP；WindowStyle/AllowsTransparency/Background/
    WindowChrome 由基类构造设置，子类 XAML 不重复声明。

### 宿主接入实录（YoloDetector v2.11.2）

- 主窗 MainWindow 改继承基类：XAML 删 WindowStyle/AllowsTransparency/Background
  三属性 + WindowChrome 节点（根元素传 CaptionHeight=62/CornerRadius=14 DP）；
  code-behind 删手抄骨架 ~130 行（圆角常量/裁剪几何/UpdateFrameClip/
  WM_GETMINMAXINFO 整段含 Win32 结构体与 P/Invoke）；StateChanged 只剩宿主图标
  切换行为。
- 【坑】宿主主 csproj 的 submodule 排除规则**必须补 `<Page Remove="submodules\**" />`**：
  UI 库新增 .xaml 样式字典后，UseWPF 的 SDK 默认通配会把它们当 Page 扫进主项目
  XAML 编译（实测 MC3074 主程序集解析不到库内 clr-namespace 类型；此前 submodule
  无 .xaml 所以三件排除够用，四件缺一不可）。
- 验证：YoloDetector 全量回归 182/182 全绿（含"UI-无边框窗口WindowChrome配置"
  运行时断言用例——WindowChrome 参数/三件套/rootFrame Clip 全部由基类承担后
  断言原样通过）+ GUI 冒烟 + desktop 三态目检（最大化贴合工作区任务栏可见/
  圆角归零，还原 14px 圆角恢复，像素采样证实）。

### Kaleidoscope.UI（V2.2.1）同日去重优化：外壳共享互操作收拢

- **新静态类 `Views/KxShellInterop`**：两窗基类重复面去重收口——① `BuildChrome`
  （WindowChrome 库口径构造：GlassFrameThickness=0/CornerRadius=0/
  UseAeroCaptionButtons=false 固定，CaptionHeight/缩放边参数化），ChromeDialogWindow
  与 ChromeBorderlessWindow 的 ApplyChrome 各自手抄的同一段构造改为共用一份；
  ② `EnableMaximizedWorkAreaFix`（WM_GETMINMAXINFO 最大化工作区修正的 Win32
  互操作全套：钩子/WndProc/结构体/P-Invoke 自无边框窗基类收拢，带幂等闸）。
- **ChromeDialogWindow 补 `FixMaximizedToWorkArea` DP（缺省 false=两宿主现状
  一字不变，additive 向后兼容）**：可缩放弹窗（Resizeable=true 的日志/报警窗）
  最大化同样盖任务栏，修正能力经共享实现备好，HJVision 诉求到了逐窗设 true 即开。
- **语义差异注释互指（防误合并）**：两基类的 Clip（弹窗=卡片内缘裁剪/主窗=根
  框架整体裁剪）与最大化圆角归零（弹窗=骨架 card/主窗=子类根 Border）看似同构、
  实则挂载对象与半径口径不同，双方注释明确"勿合并"。
- 验证：UI 库双目标 0 错误零新增警告；宿主 YoloDetector 全量回归 182/182 全绿
  + GUI 冒烟 + desktop 像素复核（最大化贴合工作区/圆角归零与改造前一致）。

## V2.1.1（2026-11-20）宿主可裁剪目标框架（离线构建根治）

> 宿主 HJVision-WPF（net472）反馈：`git pull` 后 VS 编译报 NU1105 / NETSDK1004，根因是该
> 工程不在宿主 sln 内、`obj/project.assets.json` 跟机器走；且双目标 restore 会连带拉 net8
> targeting pack（3 个 ref 包），工厂离线机无法还原。需求：宿主侧只构建 net472、彻底不碰
> net8，同时 CureLine（net8）默认行为一字不变。

### 变更

- **`Kaleidoscope.UI.csproj`**：`TargetFrameworks` 改为宿主可配置——`KaleidoscopeUITargetFrameworks`
  为空时仍是 `net472;net8.0-windows`（CureLine 等 net8 宿主零改动）；宿主设 `net472` 时只还原/
  构建该目标。外部 `ProjectReference` 写法不变（MSBuild NearestTargetFramework 自动选目标）。
- **实测（2026-11-20）**：
  - HJVision 侧（设 `net472`）：`project.assets.json` 仅 `frameworks: net472`、`libraries` 为空
    （零 NuGet 包）；`-Clean -Offline` 全量清空重建 10s 通过。
  - 不设属性（CureLine 口径）：`TargetFrameworks` 仍为 `net472;net8.0-windows`，且双目标真实
    构建成功——net472 与 net8.0-windows 两个 `Kaleidoscope.UI.dll` 均生成，exit 0。
- **宿主落地**：HJVision 在**主仓根** `Directory.Build.props` 设
  `<KaleidoscopeUITargetFrameworks>net472</KaleidoscopeUITargetFrameworks>`（该文件属主仓，不入本库）。
- **注意**：在设置了该属性的宿主仓库内单独构建本工程也会被裁到 net472；需要双目标时显式
  `-p:KaleidoscopeUITargetFrameworks="net472;net8.0-windows"`。

## V2.1.0（2026-11-19）弹窗基类融合 + net472 多目标 + WinForms 骨架（宿主 HJVision-WPF 一条龙接入）

> 宿主 HJVision-WPF（net472，51 窗）提出"基类沉库+两宿主类似基类只留一份"诉求：
> ①本地 SunnyDialog（36 窗）/ChromeDialog（9 窗）两基类与库 ChromeDialogWindow 融合；
> ②UI 库加 net472 多目标打通 net472 宿主接入；③开 WinForms 骨架工程（双栈 UI 基类
> 储备）。宿主侧 51 窗全切库版+全量回归 24 批 PASS+冒烟+真机目检（主窗/登录窗/
> 真实登录交互）；CureLine 侧 652 测试全绿+DocShot 全窗 PASS+灰度 3 窗目检零变化
> （缺省值=CureLine 现状原则）。E:\Project\kaleidoscope 独立副本请 `git pull` 同步。

### Kaleidoscope.UI（V2.1.0）

- **多目标** `net472;net8.0-windows`：宿主 net472 用 ProjectReference 自动选 net472
  产物（MSBuild NearestTargetFramework）；CureLine HintPath net8 产物路径不变。
  【坑】LangVersion 必须显式 12（net472 TFM 缺省 7.3 会炸文件范围命名空间）。
- **弹窗基类融合** `ChromeDialogWindow` 参数化吸收 HJVision 两基类全部能力，缺省值
  =CureLine 现状：`ShowMinButton/ShowMaxButton/IsMaxButtonEnabled/CloseCommand/Subtitle/
  TitleIconChar/TitleIcon/TitleBackground/CancelCommand(ESC→命令，缺省无行为)/
  UseLayeredTransparency(缺省 true，false=HWND 窗 SetWindowRgn 物理圆角)/
  ResizeBorderThickness(缺省 6)/ShowTitleBar(缺省 true，false=自绘标题栏窗不装内建条)。
  宿主级常量走新 `KxShellDefaults` 静态配置类（ShadowMargin/UseContentClip/
  ImplicitStyleKeys/Font/FontSize/ShowInTaskbar/StartupLocation/SysButtonWidth/
  CloseFontWeight——HJVision 启动一行配置，CureLine 零改动）。
- **标题条控件** `TitleBar`（自 HJVision SunnyTitleBar 迁入去 Sunny 化）：三钮/副题/
  图标胶囊 DP 面齐备；CureLine 口径=ShowMin/Max 缺省 false 复现 ✕ 单钮；对位修补三处
  （✕ 字重 CloseFontWeight 参数化、TopbarBorder 底边线回归、标题左距根 Padding 12）。
- **ShellStyles.xaml**（新）：Kx 族控件样式 ~50 键（按钮六档 KxPrimaryButton 等/
  StatusChip 对/输入四件 KxTextBox·KxPasswordBox·KxDatePicker·KxComboBox/KxSwitch/
  标题钮三件/BrandTab/BrandGrid/WinMenu 族/勾选三件/KxGroupBoxImplicit/FormLabel 族/
  Kpi 四件/ChromeDialogRootBorder 对/KxDialog*Implicit 七类兜底/FormField 隐式模板），
  自 HJVision SunnyTheme 通用段迁入**去 Sunny 化**（"Sunny"是原版第三方库 SunnyUI
  品牌致敬，公司级控件库不带第三方前缀，样式键统一 Kx 前缀）。键名契约=复用键
  （Brush.Fresh.*等）+新 Shell 族键（Brush.Shell.*38 键+Fn.Shell*4+Fx.Shell*3），
  键板三方对齐（库 Default 板扩到全键集 / CureStation·CimGateway 键板补 Shell 段 /
  HJVision ThemeLight|Dark 追加段）。
- **控件沉库**：FormField/NumericUpDownLite/PasswordInput/EyeIconView（自 HJVision
  迁入，血泪注释随迁）+ CapsuleRadiusConverter 并入 UiConverters。
- **顺手修复**：ThemePanelBgBrush 悬空键（原 SunnyTheme Calendar 隐式引用——迁宿主
  AppStyles 时改正 ThemePanelBg）。
- **宿主切换记录**（HJVision-WPF）：51 窗根元素改 ui:ChromeDialogWindow+删手写骨架
  （根 Border/TitleBar/底栏）；6 直连窗静态方法借用点改库版；SunnyTheme.xaml 拆壳
  （通用段沉库、Script* 三段+App 级隐式四段留宿主 AppStyles.xaml）；本地基类/控件/
  CapsuleRadiusConverter 九件删除（不双轨）；键名全局替换 Sunny*→Kx*。
- 【net472 BAML 血泪】宿主主题字典追加段**禁止 StaticResource 元素转发**（`<StaticResource
  x:Key="A" ResourceKey="B"/>` 在 net472 BAML 实测键值错位——Effect 拿到相邻键值，
  主窗首帧崩，冒烟抓包）；改写字面值后正常。CureLine 键板补段同此口径。

### Kaleidoscope.UI.WinForms（V1.0.0 新工程骨架）

- 双栈 UI 基类储备（宿主 HJVision 提"同时支持 WinForms 和 WPF 基类控件"，原版短期
  挂 SunnyUI 不切库——按下沉纪律只放骨架不扩面，等真实宿主）：`KxThemeTokens`
  双栈语义色板 Token 层（IsDark+语义键→Color+Changed 事件，原版 AppTheme 色板
  同源）+ `ShellDialogForm` 圆角自绘弹窗基类（Region 圆角深 10/浅 14 对位原版
  TryRoundWindow + GDI 渐变标题栏 + OnShown→OnFirstShow→ApplyTo→OnAfterThemeApply
  模板时序一比一对位原版 ThemeDialogForm，**零 SunnyUI 依赖**；静态事件双出口退订
  模板内置）。多目标 net472;net8.0-windows + UseWindowsForms，独立版本线 V1.0.0。

## V2.0.0（2026-11-18）Kaleidoscope.UI 首建：WPF 复用控件库（宿主 CureLine V0.0.109 反哺）

> 对应宿主 CureLine V0.0.109：UI 资产下沉调研（两程序 26 个弹窗手抄骨架 /
> 按钮/输入族 / 主题键板三处重复盘点）后首建 WPF 控件库。SDK 风格
> net8.0-windows + UseWPF 单目标（与主库 Kaleidoscope net472 并行的独立工程，
> 各自版本线；HJVision-WPF 等 net472 宿主接入需后续加多目标，见 UI README 路线图）。

### 新增

- `Kaleidoscope.UI/Views/ChromeDialogWindow.cs`：**圆角自绘弹窗基类**——WindowStyle=None
  + WindowChrome（CaptionHeight/Resizeable DP，缩放边 0/6）+ 透明分层 + 根 Grid Margin=14
  （投影留白）+ 圆角 10 卡片 Border（WinBg/Border/Fx.WinShadow）+ 品牌标题条（HeaderGrad
  + TopbarBorder 底边 + 顶角圆 10）+ 标题绑 Window.Title + ✕ 关闭钮（悬停红换白字，
  chrome 命中豁免）。子类 XAML 根内容自动进骨架内容槽（OnContentChanged 转移，重入闸防递归）。
  零 StaticResource 依赖（全 SetResourceReference 语义键）；按宿主 CureLine 现行 26 窗口径
  逐像素一致（无 ContentClip、无隐式样式注入——HJVision SunnyDialog 两坑绕行）。
- `Kaleidoscope.UI/Themes/ChromeStyles.xaml`：圆角窗骨架 keyed 样式 6 键（Fx.WinShadow +
  WinTitleBar/WinTitleText/WinTitleClose/WinSysBtn/WinSysClose）——与基类同口径，供不继承
  基类的窗（主窗/定制标题条窗）手抄用；像素口径来源=CureLine 两程序逐字相同值。
- `Kaleidoscope.UI/Themes/FreshStyles.xaml`：按钮/输入族 keyed 10 键（GhostButton/
  PrimaryGhostButton/FreshButton/FreshPrimaryButton/FreshDangerButton/FreshSuccessButton/
  FreshInput/FreshPwdInput/FreshCombo/FreshComboItem）——零硬编码色全 DynamicResource；
  【隐式样式绝不下沉】纪律入注释；FreshPwdInput Padding 库缺省取通用值 10,0,8,0，
  宿主像素契约走本地覆盖通道。
- `Kaleidoscope.UI/Themes/DefaultLight|Dark.xaml`：缺省键板 36 语义键（值取宿主
  CureStation Light/Dark 一字未动）——新宿主开箱即用；键名=契约（缺键=DynamicResource
  静默空白），键值可换皮。
- `Kaleidoscope.UI/Converters/UiConverters.cs`：InverseBoolConverter（互斥 Radio 单向显示）
  + StringEqualsConverter（MultiBinding 徽标比对）——语义零改动提炼。
- `Kaleidoscope.UI/README.md`：调研结论沉淀（候选清单/技术障碍/三波路线图/net472 多目标
  评估）+ 两步接入指南 + 键名契约清单 + 下沉纪律（口径来源明确的才收、隐式不做、
  零硬编码色）。

### 接入（宿主侧事实）

- 宿主 CureLine：两程序 App.xaml 合并库字典（宿主键板供语义键值，缺省键板不并入），
  本地已下沉键删除（CureStation 866→462 行 / CimGateway 766→344 行；FreshPwdInput 与
  隐式族按契约保留）；灰度迁移 3 窗（MesPostConfigWindow / ScannerConfigWindow /
  MesDebugWindow 可缩放变体）——其余 23 窗第二波。键契约测试在宿主
  （KaleidoscopeUiContractTests：库引用语义键 ⊆ 两程序键板、缺省键板 Light/Dark 全等、
  库样式键清单锁）。
## V1.12.0（2026-11-17）双域扩容：Stores 落库引擎 + Cameras 相机层（HJVision V0.9.68 反哺）

- **新增 `Stores` 命名空间（SQLite 单写线程落库引擎）**：`KxSqliteStore`（Register/Close
  幂等状态机 + 单写线程批量事务 + WAL + 坏库自愈 `.bad_时间戳` 隔离 + 积压保险丝 +
  独立短连接读 + DbMeta 固有 kv + EnsureColumn 旧库补列迁移 + 增量空间回收）+
  `KxDbAction`（委托型写动作：引擎对业务表零知识，宿主闭包捕获自己的行 DTO）。
  逻辑一比一对齐 HJVision `SqliteRecordQue` 骨架与全部血泪注释（PRAGMA 顺序铁律
  auto_vacuum 先于 WAL/提交防线/自愈只隔离真损坏等）；**Solo 独占通道的完成回执
  收敛为确定性语义**——Done 在 OnCommitted 之后才 Set，同步等待方读数无竞态
  （老版为尽力语义）。宿主 SqliteRecordQue 改壳后公开 API 零改动。
- **新增 `Cameras` 命名空间（三品牌工业相机层）**：`KxCamFrame`（中性帧 DTO：Mono8/
  Range16 + 尺度元数据，**解 ICogImage 焊点**——库零 VisionPro 依赖，换图像库宿主
  直接消费）+ `KxCameraDeviceBase`（抽象基类：生命周期/触发/回调/掉线/NoteNoDevice
  静默开关）+ `KxCameraDiscovery`（三品牌只发现不打开）+ `KxGigEIpAdmin`（改 IP
  执行体：校验与 SDK 执行分离/海康 GevPersistent 三键+DeviceReset 复位生效链/
  同网段前置检查）+ 三适配器 `KxDaHengCamera`（Init/Uninit 进程级配对计数/深拷
  防花屏/最优包大小/帧防抖）、`KxHik2DCamera`（Create/Destroy 配对/丢包重发使能/
  EnsureMono8 验真/特征名新旧回落/软触发武装兜底/探活断点）、`KxHik3DCamera`
  （Depth +32768 偏移重映射/Profile 高度钳 5/半成品空壳一比一保留并注明欠账）。
  宿主 `CameraAbstract` 组合壳 + `CogFrameBridge` 桥（KxCamFrame→ICogImage：Stride
  感知拷贝/占位黑图/3D 尺度变换/Profile 承载对象保活环形槽），存量调用点零改动。
- **依赖增量**：`libs/` 新增 System.Data.SQLite.dll（1.0.119）+ x64/x86 SQLite.Interop.dll
  （native 三件套，消费项目按进程位数部署）+ GxIAPINET.dll / MvCameraControl.Net.dll /
  Mv3dLpNet.dll（三相机 wrapper，均 AMD64；**原生运行库硬约束**：海康 MVS 客户端/
  大恒 Galaxy 驱动/Mv3dLP 运行库须现场安装，缺驱动机器上"校验与 SDK 执行分离"
  保证枚举/校验路径可用，SDK 执行路径走正常错误串不崩进程）。
- **验证**：库冒烟 173 全绿（FAIL=0 SKIP=3 基线不变）；宿主侧全量回归 22 批全绿
  （含新增 W22 探针 46 项：引擎直测 18 + 壳兼容 6 + 相机桥 12 + IP/发现/壳转发 10，
  含坏库自愈/坏 SQL 单条隔离/Solo 提交回执回滚修正/Stride 感知逐行拷像素逐位断言
  等负路径）；真机冒烟启动/登录/相机装配（4 台 SN 品牌识别）/掉线状态/Mock 桥/
  优雅退出全链正常。

## V1.11.0（2026-11-16）视觉检测核心沉库：YOLO 检测域入库（源自 YoloDetector 项目）

- **新增 `Vision/Detection/` 核心库**（Kaleidoscope.Detection.dll，多目标 net472/netstandard2.0，
  dotnet build 构建）：自 YoloDetector 项目 Detection 类库沉淀的通用视觉检测核心 19 个源文件——
  YOLO ONNX 检测器（YoloV26Detector：letterbox 预处理/双格式输出解析/NMS）+ 姿态检测器
  （YoloPoseDetector：逐人裁剪扩边→17 关键点）、RTSP 帧源（RtspFrameCapturer：断流两层自愈），
  检测域接口六件套（IYoloDetector/IPoseDetector/IDetectionPipeline/IFrameSource/
  IDetectionVisualizer/IDetectionResultProcessor 及后处理三实现），Mat↔SKBitmap 高性能互转
  （MatExtensions），可视化双方案（Skia 红框/OpenCV 绿框），ROI 框选状态机 + Zoom 坐标换算
  （RoiSelectionState/ZoomMapping/EsdRoiRect），分级日志门面（LogManager）。
- **命名空间保持 `YoloDetection` 不改**：源宿主（YoloDetector）以 git submodule 引用本库，
  同名命名空间类型无缝解析，两侧代码零 using 改动；接入指南见 `Vision/Detection/README.md`。
- **依赖 vendor 入库（约 201MB）**：托管 DLL（OpenCvSharp/OnnxRuntime/SkiaSharp/System.*）
  + native 运行库（Windows .dll + Linux .so），克隆即编译、运行全离线；与主库 MSBuild 老式
  工程并存，Vision 子库用 `dotnet build Vision/Detection/Kaleidoscope.Detection.csproj`。
- **管道实现留宿主**：YoloDetectionService（Monitor 生产者-消费者管道，带静电触摸/门监测
  业务旁路）留在源宿主业务层，本库只出 `IDetectionPipeline` 契约——依赖方向是管道→业务
  分析器，与"业务留宿主"的拆分一致，复用方按接口注释自行实现或参考源宿主。
- 验收：独立编译双目标 0 error 0 warning；源宿主 submodule 引用改造后全量回归全绿
  （记录见 YoloDetector 仓库 CHANGELOG）。

## V1.10.1（2026-11-15）使用说明 6.7 补双宿主回接先例（CureLine V0.0.106 回接落地）

- **纯文档变更，零代码/零 API 变化**（用例基线 173 不变）：`使用说明.md` 6.7 节补
  "回接先例（2026-11-15，双宿主对位）"——HJVision 侧 LineFlow 直消费发号器
  （`EntityTracker<uint>` 薄壳化，宿主 V0.9.66）+ CureLine 侧政策源四字段收口
  `PolicySource<T>`、灯写账本换 `DedupEffectSink` 并补 Attach/断连对齐清账口
  （宿主 V0.0.106，三期原语回接）。
- 沉淀三条对接纪律进使用说明：①宿主锁 → 库内部锁单向嵌套绝不反向；②带参查询
  （Func<r,l,…>）与函数桩（缺省=活时钟等）形态不对口 PolicySource 勿硬套；
  ③已有健壮轮询骨架（停机静默阀/重连节流）的宿主总线可保留骨架只对位契约，
  新信号源一律继承库基类 PollingSignalSource。
