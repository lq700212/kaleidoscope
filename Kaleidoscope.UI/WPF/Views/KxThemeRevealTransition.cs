using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// KxThemeRevealTransition —— 深浅主题切换的圆形揭示过渡（WPF）【V2.11.9；V2.11.12 收缩方向实时投影按钮；V2.11.14 按钮形变改光芒外扩；V2.11.16 整窗重写为双快照位图合成 + 原生分层覆盖窗；V2.11.18 双按钮 stage 权重混合 + 收尾新主题终态 + 保留换肤后 UpdateLayout 刷新新快照】。
    ///
    /// 【干什么】
    ///   点击顶栏主题开关时拍下「旧主题快照」→ 调宿主 <c>applyTheme</c> 换资源字典并拍下
    ///   「新主题快照」→ 围绕 <see cref="KxThemeSwitchButton"/> 圆心做圆形过渡：
    ///   深→浅（太阳→月亮）从按钮向外扩散；浅→深（月亮→太阳）从四周向按钮圆心收缩。
    ///   两个方向都配一圈跟着边界同步移动并渐隐的主色柔光带，整窗揭示 560ms（前 140ms 贴按钮蓄力 +
    ///   后 420ms 铺开柔收）。V2.11.14 起按钮形变总长 0.64s（光芒外扩 / 圆放大主段 0.46s +
    ///   月相段 0.18s），揭示只负责整窗换色，揭示结束后按钮继续在已换好的主题上把余下形变做完。
    ///
    /// 【为什么整窗重写成双快照位图合成 + 原生分层覆盖窗（V2.11.16 性能根因修复）】
    ///   旧实现（V2.11.9~V2.11.14）是「旧图 Image 盖顶 + RadialGradientBrush 作 OpacityMask 动画 +
    ///   另一个 RadialGradientBrush 作柔光层动画」。在软件渲染 / 分层透明窗（WPF 的
    ///   AllowsTransparency=true 强制 CPU 合成）下实测 **175~220ms/帧（约 5fps）**；
    ///   去掉遮罩与柔光、只让整窗覆盖层做 Opacity 动画仍要 130~170ms/帧；即使只更新 64×64 脏区
    ///   的 WPF WriteableBitmap 覆盖层，每次呈递仍约 27~29ms/帧——根因是 WPF 在软件渲染下
    ///   整窗呈递有 ~28ms/帧的地板，**画面只要走 WPF 呈递管线就流畅不了**。
    ///   本实现从根上换掉整条渲染链路（三文件分工：本文件 = 公开 API/快照捕获/按钮 stage 几何；
    ///   `KxThemeRevealTransition.Bitmap.cs` = 位图合成核心 `RevealSynthesis` + 降级会话
    ///   `WpfRevealSession`；`KxThemeRevealTransition.Native.cs` = 原生覆盖窗 `NativeRevealSession`）：
    ///     ① 换肤瞬间拍「旧主题 / 新主题」两张冻结快照，转 32bpp 预乘 BGRA 字节；每帧在
    ///        `CompositionTarget.Rendering` 里按 560ms 时间轴（缓动曲线与旧关键帧逐段一致）算出
    ///        半径与柔光强度，查 1024 档预计算 LUT，只重写「上一帧边界 → 本帧边界」之间的环形带像素
    ///        （按行求圆内外 x 区间 + 一阶差分递推，像素级并行），其余像素不动；
    ///     ② 主路径把揭示画面直接合成进 `CreateDIBSection` 32bpp 内存，由独立 owned 原生分层
    ///        覆盖窗 `UpdateLayeredWindowIndirect` 首帧整窗、后续脏区提交（DWM 直接合成分层表面）；
    ///        动画期间把主窗口内容根 `_host` 设为 `Visibility.Hidden` 停掉主窗背后 WPF 软件呈递，
    ///        真实按钮的太阳/月亮形变仍由 WPF 动画时钟推进 DP，覆盖窗每帧离屏渲染 26×26 DIP
    ///        局部 stage（新旧两套底板 + 独立 `SunMoonGlyph` 镜像同步三形态 DP，按遮罩权重混合）
    ///        叠进 DIB；实测动画阶段帧间隔中位数 6.9~8.5ms、每帧合成+提交 ~1~3ms；
    ///     ③ t ≥ 1 收尾：覆盖窗先整窗换成新主题终态（按钮区直接新 stage）并恢复 `_host` 可见，
    ///        再驻留 `FinishTailMs`（120ms 且至少 2 帧 Rendering；仅在按钮形变 DP 还在变化时刷新
    ///        镜像并局部提交，形变走完即零工作）等主窗口完成呈递才销毁覆盖窗，避免结尾露出空白一帧；
    ///     ④ 原生覆盖窗创建/提交失败才降级 `WpfRevealSession`（隐藏宿主子元素 + `WriteableBitmap`
    ///        整窗覆盖层，仍是位图合成，受 WPF 呈递地板约 27~29ms/帧）。
    ///   代价：换肤瞬间同步拍新旧两张快照（本机 1800×1030 @125% 各约 38~45ms，比旧实现多拍一次新图），
    ///   换来动画期不再重绘整棵视觉树。
    ///
    /// 【两个方向（`converge` 参数）】
    ///   · <b>扩散（converge = false，默认；深→浅 / 太阳→月亮）</b>：旧图铺满整窗，圆心是刚好包住
    ///     按钮的透明孔（每帧合成时孔内切到新图），透明孔从按钮轮廓向外涨到铺满窗口，把旧图推开、
    ///     露出新主题；按钮镜像用新主题配色（底板底色采自新图、图标前景取换肤后的新主题色）。
    ///   · <b>收缩（converge = true；浅→深 / 月亮→太阳）</b>：旧图完整覆盖整窗（不挖按钮孔，避免
    ///     中心提前露出新主题背景），外圆半径从全屏收到按钮圆心后移除覆盖层，新主题从窗口四周先
    ///     露出来、逐步向按钮圆心合拢；按钮区同时叠新旧两套镜像 stage（旧：旧快照底色 + 换肤前
    ///     前景色；新：新快照底色 + 换肤后前景色），按当前揭示遮罩的旧图权重逐像素混合——揭示圆
    ///     大于按钮时显示旧按钮，圆收进按钮区后自然切到新按钮，收尾驻留只用新 stage，不再残留旧
    ///     浅色圆盘（V2.11.18）。
    ///   · 方向由宿主按实际切换方向传入（切到深色传 `converge: true`）；两个方向共用同一套总时长 /
    ///     柔边 / 光晕与节奏参数，互为倒放。
    ///
    /// 【节奏（必须与旧关键帧一致，改前先读）】
    ///   · 扩散：0→140ms 半径 `start → leadInEnd`（QuadraticEase EaseOut，贴按钮蓄力晕开）；
    ///     140→560ms `leadInEnd → endRadius`（SineEase EaseInOut，平缓铺满窗口并柔收）；
    ///     柔光透明度 0~84ms 保持 1，之后 QuadraticEase EaseIn 淡到 0；
    ///   · 收缩为倒放：0→420ms `endRadius → leadInEnd`（SineEase EaseInOut）；
    ///     420→560ms `leadInEnd → ConvergeEndRadius(0.5)`（QuadraticEase EaseIn 收束到圆心）；
    ///     柔光透明度 0→112ms 由 QuadraticEase EaseOut 渐入到 1，之后 QuadraticEase EaseIn 淡到 0；
    ///   · 柔边与柔光曲线全部收在 <see cref="ExpandMaskStops"/> / <see cref="ConvergeMaskStops"/> /
    ///     <see cref="GlowStops"/> 三张表里（单一事实来源，位图 LUT 由它们生成）。
    ///
    /// 【怎么用】
    ///   宿主只写自己的换肤逻辑（替换资源字典 / 保存配置等），把"真正换字典"这一步作为回调传进来：
    ///   <code>
    ///   if (dark != IsDark
    ///       &amp;&amp; KxThemeRevealTransition.TryPlayForApplication(
    ///           () =&gt; ApplyCore(dark),
    ///           accentColorProvider: null,
    ///           converge: dark))   // 切深色（月亮→太阳）反向收缩，切浅色向外扩散
    ///   {
    ///       return;   // 已播揭示过渡（回调已被调用）
    ///   }
    ///   ApplyCore(dark);   // 启动阶段主窗未可见 / 无法播放过渡时直接换
    ///   </code>
    ///   · 可选第二个参数 <c>Func&lt;Color&gt;</c> 指定光晕主色（在换肤之后调用，可读新主题配色）；
    ///     不传时自动取 <see cref="KxThemeSwitchButton"/> 的 RippleBrush / GlowBrush /
    ///     HoverForeground，再回落库键板 <c>Brush.Shell.Primary</c> 与默认紫 #7C3AED。
    ///   · 可选第三个参数 <c>converge</c>：false = 从按钮向外扩散；true = 从四周向按钮圆心收缩。
    ///   · 高级用法：自己指定捕获源与覆盖层宿主，用 <see cref="TryPlay"/>。
    ///   · 窗口关闭 / 切换页面 / 离屏截图前调用 <see cref="CancelCurrent"/> 清掉正在播的覆盖层。
    ///
    /// 【必须拍内容根（含底色的 Border）而不是内部 Grid】
    ///   窗口底色通常挂在内容根的 Border.Background 上，只拍内部 Grid 会丢掉主题底色。
    ///   库自动取 <c>Window.Content</c> 做捕获源（推荐窗口根结构：<c>Border Background=… →
    ///   Grid（覆盖层宿主）</c>，<see cref="ChromeBorderlessWindow"/> 宿主即此结构）。
    ///
    /// 【单次同步链，不能插入渲染帧】
    ///   拍旧图 → applyTheme → 拍新图 → 挂合成覆盖层，必须在同一 UI 线程调用里同步完成，
    ///   中间绝不能 await / 让出线程，否则屏幕会先闪一下新主题再盖上旧图。
    ///
    /// 【失败必须兜底】
    ///   拍旧图失败返回 false（尚未调用 applyTheme，调用方应立即自己换肤）；
    ///   返回 true 表示 applyTheme 已被调用（无论位图会话是否准备成功——准备失败只降级为
    ///   直接显示新主题、不播动画，不能回滚主题）；
    ///   applyTheme 抛异常会原样抛出（此时尚未挂任何覆盖层、未隐藏任何元素）；
    ///   连点或快捷键打断时自动先清理上一轮（<see cref="CancelCurrent"/>）。
    /// </summary>
    public static partial class KxThemeRevealTransition
    {
        /// <summary>
        /// 揭示动画总时长（毫秒）：前 140ms 蓄力贴按钮、后 420ms 铺开并柔收。
        /// V2.11.14 起按钮太阳/月亮形变总长 0.64s（光芒外扩/圆放大主段 0.46s + 月相段 0.18s），
        /// 揭示只负责整窗换色，先于按钮形变结束；余下的光芒 / 月相形变在新主题上继续完成。
        /// </summary>
        private const double DurationMs = 560.0;

        /// <summary>
        /// 蓄力段时长（毫秒）：对应按钮形变第一段起手（主段 0.46s 或月相段 0.18s），
        /// 透明孔只从按钮边缘（约 14px）涨到约 43px，不抢在按钮形变之前扫屏。
        /// </summary>
        private const double LeadInMs = 140.0;

        /// <summary>蓄力段额外扩出的遮罩半径（DIP）：约 34 × 透明占比 ≈ 29px 的透明孔增量。</summary>
        private const double LeadInExtraRadius = 34.0;

        /// <summary>
        /// 径向遮罩里"完全透明"的半径占比：0 ~ 0.86 全透明（露出新主题），
        /// 0.86 ~ 1.0 过渡成不透明旧图（14% 宽柔边，S 曲线 alpha）。
        /// 柔边足够宽时，扩散边界看起来是一道渐隐光波，而不是一条硬圆弧。
        /// </summary>
        private const double SolidEdgeStart = 0.86;

        /// <summary>
        /// 起始透明孔在按钮外轮廓之外再留的余量（DIP）：
        /// 26px 圆钮半径 13px + 1px = 14px 透明孔，完整盖住按钮本体（点击时按压缩小后的旧图快照
        /// 与按钮自身的太阳/月亮形变都在透明孔内）；涟漪最大半径约 14.5px，仅最外 0.5px 落在柔边带里。
        /// </summary>
        private const double ButtonClearance = 1.0;

        /// <summary>
        /// 找不到主题按钮（公开 <see cref="TryPlay"/> 自定义圆心 / 页面没放按钮）时的起始揭示半径
        /// （遮罩 Radius 值，透明半径约 13.8px）：从一个小光点起跳，不瞬间掀开半屏。
        /// </summary>
        private const double DefaultStartRadius = 16.0;

        /// <summary>
        /// 收缩方向终点半径（DIP，近似 0）：旧图收成按钮圆心一个亚像素点后由清理回调移除。
        /// 不用 0 是为了避免径向渐变半径为 0 时的退化/除零边界；0.5 的不透明核心不足半个像素。
        /// </summary>
        private const double ConvergeEndRadius = 0.5;

        /// <summary>
        /// 动画终点半径留 2% 余量，保证窗口最远角也完全透明。
        /// </summary>
        private const double EndOvershoot = 1.02;

        /// <summary>覆盖层 ZIndex（高于窗口内一切内容；Popup 是独立窗口不在此列）。</summary>
        private const int OverlayZIndex = 10000;

        /// <summary>光晕主色最终回落值（宿主与库键板都取不到色时使用）。</summary>
        private static readonly Color DefaultAccent = Color.FromRgb(0x7C, 0x3A, 0xED);

        /// <summary>柔边 / 柔光曲线的一个停靠点（Offset = 半径占比 0~1，Alpha = 0~255）。</summary>
        private readonly struct Stop
        {
            public readonly double Offset;
            public readonly double Alpha;

            public Stop(double offset, double alpha)
            {
                Offset = offset;
                Alpha = alpha;
            }
        }

        /// <summary>
        /// 扩散方向（深→浅）遮罩的旧图不透明度曲线：中心透明（新图露出）→ 0.86 起 S 曲线上台 → 外缘 255（旧图）。
        /// 与旧版 CreateMaskBrush 的 GradientStops 数值完全一致（位图 LUT 与文档共用这一张表）。
        /// </summary>
        private static readonly Stop[] ExpandMaskStops =
        {
            new Stop(0.0, 0),
            new Stop(SolidEdgeStart, 0),
            new Stop(SolidEdgeStart + 0.03, 12),
            new Stop(SolidEdgeStart + 0.07, 64),
            new Stop(SolidEdgeStart + 0.105, 170),
            new Stop(1.0, 255)
        };

        /// <summary>收缩方向（浅→深）遮罩的旧图不透明度曲线：中心与 0.86 内全不透明 → S 曲线下降 → 外缘透明。</summary>
        private static readonly Stop[] ConvergeMaskStops =
        {
            new Stop(0.0, 255),
            new Stop(SolidEdgeStart, 255),
            new Stop(SolidEdgeStart + 0.035, 170),
            new Stop(SolidEdgeStart + 0.07, 64),
            new Stop(SolidEdgeStart + 0.11, 12),
            new Stop(1.0, 0)
        };

        /// <summary>
        /// 主色柔光带 alpha 曲线：中心与 0.78 内透明、0.86~0.97 在边界附近形成光波、1.0 归零。
        /// 与旧版 CreateGlowBrush 的 GradientStops 数值完全一致。
        /// </summary>
        private static readonly Stop[] GlowStops =
        {
            new Stop(0.0, 0),
            new Stop(0.78, 0),
            new Stop(0.86, 28),
            new Stop(0.92, 110),
            new Stop(0.97, 64),
            new Stop(1.0, 0)
        };

        /// <summary>
        /// 在应用里找到目标窗口并播放揭示过渡（宿主所有换肤入口的统一接线点）。
        /// <para>
        /// 目标窗口优先取 <see cref="Application.MainWindow"/>（主窗可见且未最小化时），
        /// 否则取第一个可见且未最小化的窗口。启动阶段窗口尚未显示 / 最小化 / 找不到合适窗口时
        /// 返回 false，由调用方直接换字典（启动时本来也不该播动画）。
        /// </para>
        /// <para>
        /// 揭示圆心自动取窗口里可见的 <see cref="KxThemeSwitchButton"/> 中心（不依赖 x:Name），
        /// 找不到按钮（页面没放按钮 / 纯快捷键场景）则回落内容中心。
        /// </para>
        /// </summary>
        /// <param name="applyTheme">真正替换主题资源字典的回调（同步执行，禁止 await）。</param>
        /// <param name="accentColorProvider">
        /// 可选：光晕主色提供者，在 <paramref name="applyTheme"/> 之后调用（能取到新主题色）；
        /// 返回透明色或抛异常时自动回落按钮配色 / 库键板 / 默认紫。
        /// </param>
        /// <param name="converge">
        /// 过渡方向：false（默认）= 旧图被从按钮圆心推开的透明孔向外擦除（深→浅 / 太阳→月亮）；
        /// true = 旧图完整覆盖整窗（含按钮）从四周向按钮圆心收缩淡出，收完才露出新主题按钮（浅→深 / 月亮→太阳）。
        /// </param>
        /// <returns>
        /// true 表示 <paramref name="applyTheme"/> 已被调用（主题已切换）；
        /// false 表示尚未调用，调用方应立即自己执行换肤。
        /// </returns>
        public static bool TryPlayForApplication(
            Action applyTheme,
            Func<Color>? accentColorProvider = null,
            bool converge = false)
        {
            if (applyTheme == null) return false;

            Application? app = Application.Current;
            if (app == null) return false;
            if (app.Dispatcher == null || !app.Dispatcher.CheckAccess()) return false;
            if (app.Dispatcher.HasShutdownStarted) return false;

            Window? target = FindTargetWindow(app);
            if (target == null) return false;
            if (!target.IsVisible || target.WindowState == WindowState.Minimized) return false;

            // 捕获源必须取窗口内容根（含底色的 Border）；覆盖层放在内容根里的 Panel 上。
            FrameworkElement? captureSource = target.Content as FrameworkElement;
            if (captureSource == null) return false;

            Panel? host = FindOverlayHost(captureSource);
            if (host == null) return false;

            KxThemeSwitchButton? button = FindThemeSwitchButton(target);
            Point origin = ResolveOrigin(button, host);
            double startRadius = ResolveStartRadius(button);

            // 光晕主色在换肤之后再解析（按钮 DynamicResource 此时已换成新主题配色）。
            Func<Color> accentProvider = () => ResolveAccentColor(button, accentColorProvider);
            // 按钮当前前景色（旧主题）：收缩方向的图标镜像用它绘制，形变全程保持旧主题配色。
            Brush? oldForeground = button?.Foreground;
            return TryPlayCore(captureSource, host, origin, startRadius, applyTheme, accentProvider, converge, button, oldForeground);
        }

        /// <summary>
        /// 尝试在指定容器上播放揭示过渡并换肤。
        /// <para>
        /// 返回 true 表示 <paramref name="applyTheme"/> 已被调用（主题已切换，无论动画是否成功启动）；
        /// 返回 false 表示尚未调用 <paramref name="applyTheme"/>，调用方应立即自己执行换肤。
        /// </para>
        /// </summary>
        /// <param name="captureSource">拍摄旧主题快照的视觉根（含窗口底色的 Border / 内容根；传 null 用 host）。</param>
        /// <param name="host">承载覆盖层的根容器（建议为 Grid 且已可见，覆盖层会自动跨满所有行列）。</param>
        /// <param name="origin">揭示圆心，相对 host 左上角的 DIP 坐标。</param>
        /// <param name="applyTheme">真正替换资源字典的回调（同步执行，禁止 await）。</param>
        /// <param name="accentColorProvider">可选：光晕主色提供者（换肤之后调用）。</param>
        /// <param name="converge">
        /// 过渡方向：false（默认）= 从按钮向外扩散；true = 从四周向按钮圆心收缩（旧图完整覆盖含按钮，收完淡出）。
        /// </param>
        public static bool TryPlay(
            FrameworkElement? captureSource,
            Panel host,
            Point origin,
            Action applyTheme,
            Func<Color>? accentColorProvider = null,
            bool converge = false)
        {
            // 自定义圆心不知道触发控件的尺寸：从 DefaultStartRadius 的小光点起跳；
            // 收缩方向只借用该基准推导收近节奏，最终固定收到圆心点（ConvergeEndRadius）。
            return TryPlayCore(captureSource, host, origin, DefaultStartRadius, applyTheme, accentColorProvider, converge, null, null);
        }

        /// <summary>
        /// 揭示过渡核心实现（公开 <see cref="TryPlay"/> 与 <see cref="TryPlayForApplication"/> 共用）。
        /// <para>
        /// 流程：打断上一轮 → 拍旧主题快照（失败返回 false，此时尚未换肤）→ 调 <paramref name="applyTheme"/>（抛异常原样抛出）
        /// → 拍新主题快照 → 启动位图合成会话（<see cref="StartReveal"/>）。换肤后的准备工作失败只降级为
        /// "直接显示新主题、不播动画"并返回 true，绝不回滚主题。
        /// </para>
        /// </summary>
        /// <param name="startRadius">
        /// 遮罩 Radius 起始基准值：扩散方向决定起始透明按钮孔半径（= SolidEdgeStart × 该值），
        /// 需盖住触发控件外轮廓；收缩方向只用于推导前段收近的节奏半径（终点固定收到圆心）。
        /// 会被夹到终点半径的四分之一以内，避免小窗口/极端参数下溢出。
        /// </param>
        /// <param name="converge">
        /// false = 扩散（透明孔由 startRadius 涨到 endRadius）；true = 收缩（旧图完整覆盖整窗，
        /// 圆半径由 endRadius 收到 <see cref="ConvergeEndRadius"/> 后移除覆盖层；有按钮时另叠实时投影层）。
        /// </param>
        /// <param name="button">
        /// 触发的主题按钮（<see cref="TryPlayForApplication"/> 自动查找；自定义 <see cref="TryPlay"/> 不传）。
        /// 两个方向都用它做实时镜像，让按钮连续形变在旧图/新图上可见。
        /// </param>
        /// <param name="oldForeground">
        /// 换肤前按钮的前景色（旧主题配色）：构建旧主题按钮 stage 的图标镜像用它着色，
        /// 与换肤后的新主题 stage 按揭示遮罩权重混合，避免形变图标提前变新主题色。
        /// </param>
        private static bool TryPlayCore(
            FrameworkElement? captureSource,
            Panel host,
            Point origin,
            double startRadius,
            Action applyTheme,
            Func<Color>? accentColorProvider,
            bool converge,
            KxThemeSwitchButton? button,
            Brush? oldForeground)
        {
            if (applyTheme == null) return false;
            if (host == null || !host.IsVisible) return false;
            if (host.ActualWidth < 1 || host.ActualHeight < 1) return false;
            if (host.Dispatcher == null || !host.Dispatcher.CheckAccess()) return false;

            // 窗口最小化时没必要截全窗（也拿不到有意义的画面），直接普通切换。
            Window? window = Window.GetWindow(host);
            if (window != null && window.WindowState == WindowState.Minimized) return false;

            // 打断上一轮还在播的揭示：先清理并恢复被隐藏的原界面，否则旧覆盖层会被拍进新快照。
            CancelCurrent();

            FrameworkElement source = captureSource ?? host;
            RenderTargetBitmap oldSnapshot;
            try
            {
                oldSnapshot = Capture(source, host);
            }
            catch
            {
                return false;
            }

            double width = host.ActualWidth;
            double height = host.ActualHeight;
            double maxDx = Math.Max(origin.X, width - origin.X);
            double maxDy = Math.Max(origin.Y, height - origin.Y);
            double maxDistance = Math.Sqrt(maxDx * maxDx + maxDy * maxDy);
            double endRadius = maxDistance / SolidEdgeStart * EndOvershoot + 8.0;
            double start = Math.Max(0.0, startRadius);
            if (start > endRadius * 0.25) start = endRadius * 0.25;
            double leadInEnd = start + Math.Min(LeadInExtraRadius, (endRadius - start) * 0.08);

            // 关键时刻：同步换肤（此时屏幕仍停在旧主题画面，尚未让出 UI 线程，不会闪出新主题一帧）。
            try
            {
                applyTheme();
            }
            catch
            {
                // 换肤本身失败：未挂任何覆盖层/未改任何界面状态，异常交给调用方记录，不能静默吞掉。
                throw;
            }

            // 换肤已成功。下面准备位图揭示会话；出任何问题只降级为直接显示新主题、不播动画，不能回滚主题。
            try
            {
                // 换肤只替换资源字典里的画刷，但 DynamicResource 对已挂到视觉树的元素是延迟求值：
                // 不跑一遍布局/资源更新，RenderTargetBitmap.Render 拍到的仍是旧主题画面
                // （实测去 UpdateLayout 后 old/new 快照中心像素相同，整段揭示播放旧图，
                //  结束时才瞬间变色，用户观感就是“切换动效没有了”）。必须在这里同步刷新，
                // 实测同步阻塞约 18~44ms，是保证新快照正确的必要代价。
                source.UpdateLayout();
                RenderTargetBitmap newSnapshot = Capture(source, host);
                StartReveal(
                    host, window, oldSnapshot, newSnapshot, origin, start, leadInEnd, endRadius,
                    converge, button, oldForeground, accentColorProvider);
                return true;
            }
            catch
            {
                CancelCurrent();
                return true;
            }
        }

        /// <summary>
        /// 立即结束并清理当前揭示过渡（窗口关闭 / 页面切换 / 打断重播 / 离屏截图兜底）。
        /// 解绑渲染帧回调、关闭原生覆盖窗或移除 WPF 位图覆盖层，并恢复被临时隐藏的宿主原界面元素。
        /// </summary>
        public static void CancelCurrent()
        {
            StopReveal();
        }

        /// <summary>
        /// 收缩方向 / 扩散方向通用的「按钮实时投影」层。
        ///
        /// 【为什么需要】
        ///   过渡期间宿主原界面树被临时隐藏（只留整窗合成位图 + 本层），静态快照里的按钮图标不会动；
        ///   这里在按钮位置叠一层 Canvas：先用采样到的按钮区底色圆片盖住快照里的静态图标，
        ///   再叠一个独立 <see cref="SunMoonGlyph"/> 镜像——形态属性（Phase / Radius / RayProgress）
        ///   单向绑定真实按钮图标的 DP，真实按钮的连续形变逐帧反映到镜像上。
        ///   V2.11.18 起每次揭示同时构建「旧主题 stage（旧快照底色 + 旧前景色）」与「新主题 stage
        ///   （新快照底色 + 换肤后新前景色）」，按当前揭示遮罩权重在两者之间混合；收尾驻留只用新
        ///   stage，不再出现旧实现收尾固定不动的旧浅色圆盘。
        ///
        /// 【为什么不用 VisualBrush 镜像整个按钮（V2.11.12 首版踩坑）】
        ///   ① 换肤后按钮 chrome（圆壳边框 / 悬停底 / 前景色）立即变成新主题配色，
        ///      镜像到旧浅色底上会看到一个深色粗边圆环——像按钮提前变深色，很突兀；
        ///   ② VisualBrush 用绝对 Viewbox 时坐标相对 Visual 根而不是按钮本身，取错区域会整块空白。
        ///   独立 glyph 只复制图标本身并指定主题前景色，快照背景上就是那颗图标在演形变。
        ///
        /// 【怎么改】
        ///   · 底板只盖图标区（22px 圆 = 模板里的悬停柔光 Glow，按钮 26px 减去四周 2px），
        ///     保留外侧 26px 的按钮描边环不被盖掉，点击瞬间按钮外壳不闪；
        ///   · 底色从快照按钮内环（半径 ≈ 按钮半径 × 0.76，图标外沿与圆壳描边之间）8 方向采样平均：
        ///     悬停态采到同主题柔光底，非悬停态采到同主题顶栏底色；
        ///   · 图标镜像用指定主题前景色绘制，三形态属性（Phase/Radius/RayProgress）单向绑定真实图标 DP，
        ///     尺寸与描边粗细沿用真实图标；
        ///   · 采样不到完全不透明像素 / 找不到图标 / 前景色为空时返回 null（该按钮位置退回静态快照图标）。
        ///
        /// 【localCoordinates 两种坐标模式（V2.11.16 原生覆盖窗引入）】
        ///   · true = 局部坐标：stage 是固定边长正方形（plate / glyph 以 stage 中心为圆心）。
        ///     原生分层覆盖窗每帧把 stage 渲染成小位图，再按「origin − Half」叠回窗口像素；
        ///   · false = host 坐标：stage 不设宽高（在 host 里拉伸铺满），plate / glyph 直接放在按钮原点，
        ///     供 WPF 位图降级路径直接挂进 host（与原实现一致）。
        /// </summary>
        private static ButtonStageInfo? BuildButtonStage(
            KxThemeSwitchButton button,
            Point origin,
            FrameworkElement host,
            RenderTargetBitmap snapshot,
            Brush? glyphForeground,
            bool localCoordinates)
        {
            try
            {
                double w = button.ActualWidth;
                double h = button.ActualHeight;
                if (w <= 0 || h <= 0) return null;

                SunMoonGlyph? sourceGlyph = button.Content as SunMoonGlyph;
                if (sourceGlyph == null || glyphForeground == null) return null;

                // 底板只盖住图标区（22px 圆 = 模板里的悬停柔光层 Glow），
                // 用快照按钮内环采样的底色填圆：悬停态就是同主题柔光色，非悬停态就是顶栏底色；
                // 保留外侧 26px 的按钮描边环（Ring）不被盖掉，点击瞬间按钮外壳不闪。
                double glow = Math.Min(w, h) - 4.0;
                if (glow < 12.0) glow = Math.Min(w, h);
                Color fill = SampleButtonFill(snapshot, host, origin.X, origin.Y, Math.Min(w, h) * 0.5);
                if (fill.A == 0) return null;

                // 图标镜像：用指定主题前景色绘制，三形态属性与真实图标的 DP 同步。
                // 尺寸取真实图标 ActualWidth/Height；读不到时按按钮 IconSize 兜底
                // （KxThemeSwitchButton 默认 14px，宿主可设 IconSize="20"，不能再写死 20）。
                double gw = sourceGlyph.ActualWidth > 0 ? sourceGlyph.ActualWidth : sourceGlyph.Width;
                double gh = sourceGlyph.ActualHeight > 0 ? sourceGlyph.ActualHeight : sourceGlyph.Height;
                if (double.IsNaN(gw) || gw <= 0) gw = button.IconSize > 0 ? button.IconSize : 14.0;
                if (double.IsNaN(gh) || gh <= 0) gh = button.IconSize > 0 ? button.IconSize : 14.0;

                double stageSize = 0.0;
                double half = 0.0;
                if (localCoordinates)
                {
                    // 局部 stage：底板 / glyph 四周留 2px 透明安全边（留白给圆角抗锯齿与 glyph 超框绘制）。
                    stageSize = Math.Ceiling(Math.Max(glow, Math.Max(gw, gh)) + 4.0);
                    half = stageSize * 0.5;
                }
                double baseX = localCoordinates ? half : origin.X;
                double baseY = localCoordinates ? half : origin.Y;

                Border plate = new Border
                {
                    Width = glow,
                    Height = glow,
                    CornerRadius = new CornerRadius(glow * 0.5),
                    Background = new SolidColorBrush(fill),
                    IsHitTestVisible = false,
                    Focusable = false
                };
                Canvas.SetLeft(plate, baseX - glow * 0.5);
                Canvas.SetTop(plate, baseY - glow * 0.5);

                SunMoonGlyph mirrorGlyph = new SunMoonGlyph
                {
                    Width = gw,
                    Height = gh,
                    StrokeThickness = sourceGlyph.StrokeThickness,
                    Stroke = glyphForeground,
                    IsHitTestVisible = false,
                    Focusable = false
                };
                if (!localCoordinates)
                {
                    // WPF 降级路径挂进宿主树：用绑定实时跟随真实图标 DP；
                    // 原生路径由 NativeRevealSession 每帧手动拷贝 DP（覆盖窗不走 WPF 渲染，无需绑定）。
                    mirrorGlyph.SetBinding(
                        SunMoonGlyph.PhaseProperty,
                        new System.Windows.Data.Binding(nameof(SunMoonGlyph.Phase)) { Source = sourceGlyph, Mode = System.Windows.Data.BindingMode.OneWay });
                    mirrorGlyph.SetBinding(
                        SunMoonGlyph.RadiusProperty,
                        new System.Windows.Data.Binding(nameof(SunMoonGlyph.Radius)) { Source = sourceGlyph, Mode = System.Windows.Data.BindingMode.OneWay });
                    mirrorGlyph.SetBinding(
                        SunMoonGlyph.RayProgressProperty,
                        new System.Windows.Data.Binding(nameof(SunMoonGlyph.RayProgress)) { Source = sourceGlyph, Mode = System.Windows.Data.BindingMode.OneWay });
                }
                Canvas.SetLeft(mirrorGlyph, baseX - gw * 0.5);
                Canvas.SetTop(mirrorGlyph, baseY - gh * 0.5);

                Canvas stage = new Canvas
                {
                    IsHitTestVisible = false,
                    Focusable = false
                };
                if (localCoordinates)
                {
                    stage.Width = stageSize;
                    stage.Height = stageSize;
                    stage.HorizontalAlignment = HorizontalAlignment.Left;
                    stage.VerticalAlignment = VerticalAlignment.Top;
                    stage.ClipToBounds = false;
                }
                stage.Children.Add(plate);
                stage.Children.Add(mirrorGlyph);
                return new ButtonStageInfo
                {
                    Stage = stage,
                    Size = stageSize,
                    Half = half,
                    MirrorGlyph = mirrorGlyph,
                    SourceGlyph = sourceGlyph
                };
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 按钮镜像层的构建结果（<see cref="BuildButtonStage"/> 返回）：
        /// <see cref="Stage"/> 是承载底板 + 太阳/月亮镜像的 Canvas，<see cref="Size"/>/<see cref="Half"/>
        /// 仅在局部坐标模式下有意义（原生覆盖窗用它算小位图尺寸与居中偏移）。
        /// </summary>
        private sealed class ButtonStageInfo
        {
            public Canvas Stage = null!;
            public double Size;
            public double Half;
            public SunMoonGlyph? MirrorGlyph;
            public SunMoonGlyph? SourceGlyph;
        }

        /// <summary>
        /// 从快照采样按钮圆内一圈（半径 ≈ 按钮半径 × 0.76，图标外沿与圆壳描边之间的底色：
        /// 悬停态采到柔光底，非悬停态采到顶栏底色），8 方向平均后作为按钮镜像底板的填充色。
        /// 只取完全不透明像素；全采不到返回透明色（调用方放弃投影层）。
        /// </summary>
        private static Color SampleButtonFill(
            RenderTargetBitmap snapshot,
            FrameworkElement host,
            double centerX,
            double centerY,
            double buttonRadius)
        {
            try
            {
                int pixelWidth = snapshot.PixelWidth;
                int pixelHeight = snapshot.PixelHeight;
                double scaleX = host.ActualWidth > 0 ? pixelWidth / host.ActualWidth : 1.0;
                double scaleY = host.ActualHeight > 0 ? pixelHeight / host.ActualHeight : 1.0;
                double ring = buttonRadius * 0.76;
                // 一次把按钮外接方框拷进缓冲再取 8 个采样点（原先 8 次单像素 CopyPixels 跨层调用
                // 每次都有封送/锁定开销，两次 stage 共 16 次，实测能吃掉好几毫秒同步时间）。
                double reach = (buttonRadius + 1.0) * Math.Max(scaleX, scaleY);
                int x0 = (int)Math.Floor(centerX * scaleX - reach);
                int y0 = (int)Math.Floor(centerY * scaleY - reach);
                int x1 = (int)Math.Ceiling(centerX * scaleX + reach);
                int y1 = (int)Math.Ceiling(centerY * scaleY + reach);
                if (x0 < 0) x0 = 0;
                if (y0 < 0) y0 = 0;
                if (x1 > pixelWidth) x1 = pixelWidth;
                if (y1 > pixelHeight) y1 = pixelHeight;
                if (x1 <= x0 || y1 <= y0) return Colors.Transparent;
                int boxW = x1 - x0;
                int boxH = y1 - y0;
                int boxStride = boxW * 4;
                byte[] box = new byte[boxStride * boxH];
                snapshot.CopyPixels(new Int32Rect(x0, y0, boxW, boxH), box, boxStride, 0);

                int r = 0, g = 0, b = 0, n = 0;
                for (int i = 0; i < 8; i++)
                {
                    double angle = (i * Math.PI / 4.0) + Math.PI / 8.0;
                    int px = (int)Math.Round((centerX + Math.Cos(angle) * ring) * scaleX);
                    int py = (int)Math.Round((centerY + Math.Sin(angle) * ring) * scaleY);
                    if (px < x0 || py < y0 || px >= x1 || py >= y1) continue;
                    int off = (py - y0) * boxStride + (px - x0) * 4;
                    if (box[off + 3] != 255) continue;
                    b += box[off];
                    g += box[off + 1];
                    r += box[off + 2];
                    n++;
                }

                if (n == 0) return Colors.Transparent;
                return Color.FromArgb(255, (byte)(r / n), (byte)(g / n), (byte)(b / n));
            }
            catch
            {
                return Colors.Transparent;
            }
        }

        /// <summary>
        /// 在应用窗口里挑一个可承载揭示过渡的目标窗口：
        /// 优先 <see cref="Application.MainWindow"/>，否则第一个可见且未最小化的窗口。
        /// </summary>
        private static Window? FindTargetWindow(Application app)
        {
            try
            {
                Window? main = app.MainWindow;
                if (IsEligibleWindow(main)) return main;

                WindowCollection windows = app.Windows;
                for (int i = 0; i < windows.Count; i++)
                {
                    Window candidate = windows[i];
                    if (IsEligibleWindow(candidate)) return candidate;
                }
            }
            catch { }
            return null;
        }

        private static bool IsEligibleWindow(Window? window)
        {
            return window != null
                && window.IsVisible
                && window.WindowState != WindowState.Minimized
                && window.Content is FrameworkElement;
        }

        /// <summary>
        /// 找覆盖层宿主：内容根若非 Panel（典型是带底色的 Border），取它内部的第一层 Panel。
        /// 覆盖层必须挂在 Panel（通常是 Grid）上才能铺满并随窗口布局一起伸缩。
        /// </summary>
        private static Panel? FindOverlayHost(FrameworkElement root)
        {
            if (root is Panel panel) return panel;
            if (root is Border border) return FindPanel(border.Child);
            if (root is Decorator decorator) return FindPanel(decorator.Child);
            if (root is ContentControl contentControl) return FindPanel(contentControl.Content as DependencyObject);
            return null;
        }

        private static Panel? FindPanel(DependencyObject? node)
        {
            if (node is Panel panel) return panel;
            if (node is Border border) return FindPanel(border.Child);
            if (node is Decorator decorator) return FindPanel(decorator.Child);
            return null;
        }

        /// <summary>
        /// 在窗口视觉树里找可见的 <see cref="KxThemeSwitchButton"/> 作为揭示圆心与默认取色来源。
        /// 关联的是控件类型而不是宿主里的 x:Name，换项目复用无需改库。
        /// </summary>
        private static KxThemeSwitchButton? FindThemeSwitchButton(DependencyObject root)
        {
            try
            {
                int count = VisualTreeHelper.GetChildrenCount(root);
                for (int i = 0; i < count; i++)
                {
                    DependencyObject child = VisualTreeHelper.GetChild(root, i);
                    if (child is KxThemeSwitchButton button
                        && button.IsVisible
                        && button.ActualWidth > 0
                        && button.ActualHeight > 0)
                    {
                        return button;
                    }

                    KxThemeSwitchButton? nested = FindThemeSwitchButton(child);
                    if (nested != null) return nested;
                }
            }
            catch { }
            return null;
        }

        /// <summary>
        /// 揭示圆心：优先取顶栏主题按钮中心（Ctrl+D、外观弹窗等入口也从这里出发），
        /// 按钮还没布局/找不到时退回窗口内容中心。
        /// </summary>
        private static Point ResolveOrigin(KxThemeSwitchButton? button, FrameworkElement host)
        {
            try
            {
                if (button != null && button.IsVisible && button.ActualWidth > 0 && button.ActualHeight > 0)
                {
                    Point p = button.TranslatePoint(
                        new Point(button.ActualWidth * 0.5, button.ActualHeight * 0.5), host);
                    if (!double.IsNaN(p.X) && !double.IsNaN(p.Y)
                        && !double.IsInfinity(p.X) && !double.IsInfinity(p.Y))
                    {
                        return p;
                    }
                }
            }
            catch { }

            return new Point(host.ActualWidth * 0.5, host.ActualHeight * 0.5);
        }

        /// <summary>
        /// 起始揭示半径（遮罩 Radius 值）：有主题按钮时让起始透明孔刚好包住按钮外轮廓 +
        /// 涟漪/回弹余量；找不到按钮（自定义圆心 / 页面没放按钮）退回 <see cref="DefaultStartRadius"/>。
        /// <para>
        /// 返回的是遮罩 Radius 值而不是透明孔半径：透明孔半径 = SolidEdgeStart × Radius，
        /// 所以要除以 SolidEdgeStart 反推，确保第一帧透明区就完整盖住按钮。
        /// </para>
        /// </summary>
        private static double ResolveStartRadius(KxThemeSwitchButton? button)
        {
            if (button == null) return DefaultStartRadius;
            try
            {
                double width = button.ActualWidth;
                double height = button.ActualHeight;
                if (width <= 0 || height <= 0) return DefaultStartRadius;

                // 26×26 圆钮：外轮廓半径 13px；加 ButtonClearance 1px 得 14px 透明孔，
                // 点击瞬间按钮本体与太阳/月亮形变不被旧图遮挡（涟漪最大约 14.5px，最外 0.5px 落进柔边带）。
                double buttonRadius = Math.Max(width, height) * 0.5;
                double clearRadius = buttonRadius + ButtonClearance;
                return clearRadius / SolidEdgeStart;
            }
            catch
            {
                return DefaultStartRadius;
            }
        }

        /// <summary>
        /// 把当前界面捕获成一张冻结位图。
        /// <para>
        /// 【为什么要按 DPI 放大像素】RenderTargetBitmap 按物理像素栅格化；
        /// 125% 缩放下用 DIP 宽高截会发虚/裁掉右下角。按 DpiScale 放大像素并写入同一 DPI，
        /// 位图按 host 的 DIP 宽高铺回时与物理像素 1:1 对齐。
        /// </para>
        /// </summary>
        private static RenderTargetBitmap Capture(FrameworkElement source, FrameworkElement sizingTarget)
        {
            double width = sizingTarget.ActualWidth;
            double height = sizingTarget.ActualHeight;

            double scaleX = 1.0;
            double scaleY = 1.0;
            try
            {
                DpiScale dpi = VisualTreeHelper.GetDpi(source);
                if (dpi.DpiScaleX > 0) scaleX = dpi.DpiScaleX;
                if (dpi.DpiScaleY > 0) scaleY = dpi.DpiScaleY;
            }
            catch { }

            int pixelWidth = Math.Max(1, (int)Math.Ceiling(width * scaleX));
            int pixelHeight = Math.Max(1, (int)Math.Ceiling(height * scaleY));

            RenderTargetBitmap bitmap = new RenderTargetBitmap(
                pixelWidth, pixelHeight, 96.0 * scaleX, 96.0 * scaleY, PixelFormats.Pbgra32);
            bitmap.Render(source);
            bitmap.Freeze();
            return bitmap;
        }

        /// <summary>
        /// 把冻结快照拷成紧密排列的 Pbgra32 字节数组（stride = PixelWidth * 4），供位图合成逐帧读取。
        /// </summary>
        private static byte[] ReadPixels(RenderTargetBitmap bitmap, int stride)
        {
            int width = bitmap.PixelWidth;
            int height = bitmap.PixelHeight;
            byte[] buffer = new byte[stride * height];
            bitmap.CopyPixels(buffer, stride, 0);
            return buffer;
        }

        /// <summary>
        /// 把覆盖元素铺满整个根容器（Grid 要显式跨满所有行列，否则只会占第 0 行顶栏）。
        /// </summary>
        private static void SpanAcross(Panel panel, UIElement child, int zIndex)
        {
            Panel.SetZIndex(child, zIndex);
            Grid? grid = panel as Grid;
            if (grid != null)
            {
                Grid.SetRowSpan(child, Math.Max(1, grid.RowDefinitions.Count));
                Grid.SetColumnSpan(child, Math.Max(1, grid.ColumnDefinitions.Count));
            }
            panel.Children.Add(child);
        }

        /// <summary>
        /// 取光晕主色（换肤成功后调用）：宿主提供者 → 按钮 RippleBrush / GlowBrush /
        /// HoverForeground → 库键板 Brush.Shell.Primary → 默认紫。
        /// </summary>
        private static Color ResolveAccentColor(KxThemeSwitchButton? button, Func<Color>? accentColorProvider)
        {
            Color? custom = TryInvokeAccent(accentColorProvider);
            if (custom.HasValue) return custom.Value;

            if (button != null)
            {
                Color? fromButton = TryGetBrushColor(button.RippleBrush)
                    ?? TryGetBrushColor(button.GlowBrush)
                    ?? TryGetBrushColor(button.HoverForeground);
                if (fromButton.HasValue) return fromButton.Value;
            }

            return ResolveAccentColor((Func<Color>?)null);
        }

        /// <summary>取光晕主色：宿主提供者 → 库键板 Brush.Shell.Primary → 默认紫。</summary>
        private static Color ResolveAccentColor(Func<Color>? accentColorProvider)
        {
            Color? custom = TryInvokeAccent(accentColorProvider);
            if (custom.HasValue) return custom.Value;

            try
            {
                Application? app = Application.Current;
                if (app != null)
                {
                    Color? shell = TryGetBrushColor(app.TryFindResource("Brush.Shell.Primary") as Brush);
                    if (shell.HasValue) return shell.Value;
                }
            }
            catch { }

            return DefaultAccent;
        }

        private static Color? TryInvokeAccent(Func<Color>? accentColorProvider)
        {
            if (accentColorProvider == null) return null;
            try
            {
                Color c = accentColorProvider();
                if (c.A > 0) return Color.FromRgb(c.R, c.G, c.B);
            }
            catch { }
            return null;
        }

        private static Color? TryGetBrushColor(Brush? brush)
        {
            if (brush is SolidColorBrush solid)
            {
                Color c = solid.Color;
                if (c.A > 0) return Color.FromRgb(c.R, c.G, c.B);
            }
            return null;
        }
    }
}
