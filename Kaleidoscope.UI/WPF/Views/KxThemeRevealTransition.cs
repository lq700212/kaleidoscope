using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// KxThemeRevealTransition —— 深浅主题切换的圆形揭示过渡（WPF）【V2.11.9；V2.11.12 收缩方向实时投影按钮；V2.11.13 按钮光芒段加长】。
    ///
    /// 【干什么】
    ///   点击顶栏主题开关时，先给当前界面拍一张旧主题快照盖在最上层，再立刻调用宿主传入的
    ///   <c>applyTheme</c> 把主题字典换成新主题；随后用径向遮罩围绕 <see cref="KxThemeSwitchButton"/>
    ///   圆心做圆形过渡：深→浅（太阳→月亮）从按钮向外扩散；浅→深（月亮→太阳）从四周向按钮圆心收缩。
    ///   两个方向都配一圈跟着边界同步移动并渐隐的主色柔光带，整窗揭示 560ms（前 140ms 贴按钮蓄力 + 后 420ms 铺开柔收）。
    ///   V2.11.13 起按钮形变总长 0.82s（圆 / 月相段各 0.18s，光芒段单独加长 0.46s），揭示只负责整窗换色，
    ///   揭示结束后按钮继续在已换好的主题上把光芒 / 月相形变做完（不再要求两者同拍收尾）。
    ///
    /// 【两个方向（`converge` 参数）】
    ///   · <b>扩散（converge = false，默认；深→浅 / 太阳→月亮）</b>：旧图盖在最上层，圆心是
    ///     刚好包住按钮的透明孔（按钮自身形变全程可见），透明孔从按钮轮廓向外涨到铺满窗口，
    ///     把旧图推开、露出新主题。
    ///   · <b>收缩（converge = true；浅→深 / 月亮→太阳）</b>：旧图<b>完整覆盖整窗</b>，外圆半径
    ///     从全屏收到按钮圆心后移除覆盖层，新主题从窗口四周先露出来、逐步向按钮圆心合拢，
    ///     旧画面像被吸回按钮圆心。V2.11.12 起：找到 <see cref="KxThemeSwitchButton"/> 时，
    ///     在旧图**上方**叠一层「旧顶栏底色 + 按钮图标镜像（独立 SunMoonGlyph，旧前景色）」——底板擦掉旧图里的旧按钮，
    ///     镜像把按钮正在播放的三段形变实时投影出来（不镜像按钮外壳，避免提前露出新主题深色圆壳），因此按钮在旧背景上完成月亮→太阳的形变、
    ///     不会露出突兀的深色小洞，也不会再被旧图挡住看不见（V2.11.9 曾整块遮住按钮，
    ///      实机表现是"改了动画没生效"）。收缩完成后覆盖层移除，露出真实新主题按钮，位置与终态一致。
    ///   · 方向由宿主按实际切换方向传入（例如宿主切到深色时传 `converge: true`）；两个方向共用
    ///     同一套总时长/柔边/光晕与节奏参数，互为倒放。
    ///
    /// 【从按钮轮廓起跳，与形变同节奏（V2.11.7 实机反馈修复；V2.11.9 修正收缩提前变深；V2.11.12 收缩可见形变）】
    ///   · 扩散的起始透明孔刚好包住按钮轮廓（按钮半径 + 1px 余量），圆心透明区全程覆盖按钮，
    ///     按钮自身的太阳↔月亮形变完整可见，不会再被旧图快照盖住；
    ///   · 收缩不挖孔（V2.11.8 挖孔让按钮提前露出深色，实机反馈突兀），改为在旧图上方叠
    ///     「旧按钮区底色圆片 + 独立 SunMoonGlyph 图标镜像（旧前景色，绑定真实图标形态属性）」，旧背景不变、按钮形变全程可见；
    ///   · 起始半径不为 0：扩散从按钮外缘（约 14px）接棒按钮涟漪（最大半径约 14.5px），
    ///     不再像从右上角"拉窗帘"；
    ///   · 节奏分两段贴合按钮起手：扩散是前 140ms 跟着按钮形变第一段起手（圆 / 月相段 0.18s；
    ///     深→浅的光芒段 0.46s 用 EaseIn，前段同样轻缓）在按钮外缘蓄力晕开（透明孔 14→约 43px），
    ///     随后 420ms `SineEase EaseInOut` 平缓铺满窗口、尾段柔收；
    ///     收缩是它的倒放：前 420ms 从全屏 `SineEase EaseInOut` 收近按钮，最后 140ms
    ///     `QuadraticEase EaseIn` 收束到按钮圆心、移除覆盖层；按钮总形变 0.82s，余下部分在揭示结束后继续；
    ///   · 柔边放宽到半径的 14%（S 曲线渐隐）并取消独立粗描边圆环：改用一层贴着边界的
    ///     主色柔光带（`RadialGradientBrush` 填充铺满层，随边界同步移动并渐隐），边界像光波
    ///     漫开而不是一圈硬圆线；按钮自身的涟漪/形变就是这圈光波的起点/终点。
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
    /// 【为什么只拍旧图，不拍新图】
    ///   换肤后真实视觉树已经是新主题了，只要旧图盖在上面、用遮罩从中心把它擦除即可；
    ///   少一次全窗栅格化，也不需要等新主题渲染完再截第二张（避免中间闪一帧新主题）。
    ///
    /// 【必须拍内容根（含底色的 Border）而不是内部 Grid】
    ///   窗口底色通常挂在内容根的 Border.Background 上，只拍内部 Grid 会丢掉旧主题底色，
    ///   换肤后整片背景会先闪成新主题。库自动取 <c>Window.Content</c> 做捕获源
    ///   （推荐窗口根结构：<c>Border Background=… → Grid（覆盖层宿主）</c>，
    ///   <see cref="ChromeBorderlessWindow"/> 宿主即此结构）。
    ///
    /// 【单次同步链，不能插入渲染帧】
    ///   捕获旧图 → 旧图入树 → applyTheme → 启动动画，必须在同一 UI 线程调用里同步完成，
    ///   中间绝不能 await / 让出线程，否则屏幕会先闪一下新主题再盖上旧图。
    ///
    /// 【失败必须兜底】
    ///   捕获/准备阶段失败返回 false（此时尚未调用 applyTheme，调用方应立即自己换肤）；
    ///   返回 true 表示 applyTheme 已被调用（无论装饰动画是否启动成功）；
    ///   applyTheme 抛异常会撤掉覆盖层并原样抛出；装饰动画失败只清理装饰、保留新主题。
    ///   连点或快捷键打断时自动先清理上一轮（代际号防止旧 Completed 回调误删新覆盖层）。
    /// </summary>
    public static class KxThemeRevealTransition
    {
        /// <summary>
        /// 揭示动画总时长（毫秒）：前 140ms 蓄力贴按钮、后 420ms 铺开并柔收。
        /// V2.11.13 起按钮太阳/月亮形变总长 0.82s（光芒段单独 0.46s），揭示只负责整窗换色，
        /// 先于按钮形变结束；余下的光芒 / 月相形变在新主题上继续完成，视觉上更长更从容。
        /// </summary>
        private const double DurationMs = 560.0;

        /// <summary>
        /// 蓄力段时长（毫秒）：对应按钮形变第一段起手（圆 / 月相段 0.18s；深→浅的光芒段 0.46s 用 EaseIn），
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

        /// <summary>递增代际：旧动画的 Completed 回调在被打断/替换后不得误删新覆盖层。</summary>
        private static int _generation;

        private static Panel? _host;
        private static Image? _overlay;
        private static Rectangle? _glowLayer;
        private static RadialGradientBrush? _mask;
        private static RadialGradientBrush? _glowBrush;

        /// <summary>
        /// 收缩方向时叠在旧图上方的「按钮实时投影」层（Canvas：旧底色圆片 + 旧前景色独立 SunMoonGlyph 镜像）。
        /// 旧图会原样保留顶栏背景，按钮自己的三段形变由这层实时显示出来。
        /// </summary>
        private static Canvas? _buttonStage;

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
        /// 收缩方向用它做实时镜像，让按钮三段形变在旧图上可见。
        /// </param>
        /// <param name="oldForeground">
        /// 换肤前按钮的前景色（旧主题配色）：收缩方向的图标镜像用它着色，避免形变图标提前变新主题色。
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

            // 打断上一轮还在播的揭示：先清理再截图，否则旧覆盖层会被拍进新快照。
            CancelCurrent();

            FrameworkElement source = captureSource ?? host;
            RenderTargetBitmap snapshot;
            try
            {
                snapshot = Capture(source, host);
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

            Image overlay = new Image
            {
                Source = snapshot,
                Stretch = Stretch.Fill,
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                IsHitTestVisible = false,
                Focusable = false,
                SnapsToDevicePixels = true
            };
            RenderOptions.SetBitmapScalingMode(overlay, BitmapScalingMode.HighQuality);

            // 收缩方向：旧图完整盖住整窗（不挖按钮透明孔，避免中心提前露出深色主题背景），
            // 由装饰阶段在旧图之上叠「旧底色 + 按钮实时镜像」层显示形变；扩散方向靠遮罩中心的透明孔露出按钮。

            // 径向遮罩（绝对坐标，以 host 左上角为原点）：
            // · 扩散：中心透明（新主题露出）→ SolidEdgeStart（0.86）比例内透明 → 1.0 不透明（旧图保留），
            //   动画把 Radius 从按钮轮廓涨到 endRadius，透明孔向外扩大；
            // · 收缩：中心不透明（旧图保留，含按钮本身）→ 0.86 不透明 → 1.0 透明
            //   （外圈新主题露出），动画把 Radius 从 endRadius 缩到 ConvergeEndRadius，旧图从四周向按钮收缩。
            // 柔边内用近似 smoothstep 的多档 alpha，两个方向的渐变互为镜像，不会出现硬边圆弧。
            RadialGradientBrush mask = CreateMaskBrush(origin, converge ? endRadius : start, converge);
            overlay.OpacityMask = mask;

            SpanAcross(host, overlay, OverlayZIndex);

            // 关键时刻：旧图已经压在最上层，此时换主题字典，屏幕不会闪出新主题一帧。
            try
            {
                applyTheme();
            }
            catch
            {
                // 换肤本身失败：撤掉覆盖层，异常交给调用方记录，不能静默吞掉。
                RemoveChild(host, overlay);
                throw;
            }

            // 换肤已成功。下面都是装饰动画，出任何问题只清理装饰、不能回滚主题。
            try
            {
                // 先登记已入树的覆盖层，后面任何一步抛异常时 CleanupCurrent 都能把它们撤干净。
                int gen = ++_generation;
                _host = host;
                _overlay = overlay;
                _mask = mask;

                // 收缩方向：在旧图之上叠按钮实时投影层（旧按钮区底色圆片 + 独立 SunMoonGlyph 图标镜像）。
                // 旧图继续保持旧背景，按钮的三段形变在旧背景上完整可见，收完移除覆盖层无缝衔接真实按钮。
                if (converge && button != null)
                {
                    Canvas? buttonStage = BuildButtonStage(button, origin, host, snapshot, oldForeground);
                    if (buttonStage != null)
                    {
                        _buttonStage = buttonStage;
                        SpanAcross(host, buttonStage, OverlayZIndex + 2);
                    }
                }

                // 柔光带：铺满层上的径向渐变，渐变半径与遮罩同源、同关键帧同步扩散，
                // 在主色里形成一圈贴着扩散边界的半透明光波（中心与远处都透明）。
                // 不用独立的粗描边圆环（硬圆弧=拉帘感），也不用 DropShadowEffect
                // （全窗大小的元素挂 Effect 会整块位图化再模糊，每帧代价高、容易拖慢动画）。
                Color accent = ResolveAccentColor(accentColorProvider);
                // 柔光带初始半径必须与遮罩初始半径一致：扩散从按钮外缘起，收缩从全屏外圈起。
                RadialGradientBrush glowBrush = CreateGlowBrush(origin, converge ? endRadius : start, accent);
                Rectangle glowLayer = new Rectangle
                {
                    Fill = glowBrush,
                    IsHitTestVisible = false,
                    Focusable = false,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch
                };
                _glowLayer = glowLayer;
                _glowBrush = glowBrush;
                SpanAcross(host, glowLayer, OverlayZIndex + 1);

                TimeSpan leadIn = TimeSpan.FromMilliseconds(LeadInMs);
                TimeSpan duration = TimeSpan.FromMilliseconds(DurationMs);

                // 半径轨道：扩散是前 140ms 在按钮外缘蓄力晕开（对应按钮形变第一段起手），
                // 之后平缓加速铺满窗口并柔收（旧版 EaseOut 起手一帧掀半屏 = 拉帘感来源）；
                // 收缩是它的倒放：先 420ms 从全屏收近按钮外圈，最后 140ms 加速收束到按钮圆心（收完移除覆盖层）。
                DoubleAnimationUsingKeyFrames radiusX = CreateRadiusTrack(start, leadInEnd, endRadius, leadIn, duration, converge);
                DoubleAnimationUsingKeyFrames radiusY = CreateRadiusTrack(start, leadInEnd, endRadius, leadIn, duration, converge);
                radiusX.Completed += (s, e) =>
                {
                    // 被新一轮揭示打断/替换后，旧回调不得清掉新元素。
                    if (gen == _generation)
                        CleanupCurrent();
                };
                mask.BeginAnimation(RadialGradientBrush.RadiusXProperty, radiusX);
                mask.BeginAnimation(RadialGradientBrush.RadiusYProperty, radiusY);

                // 柔光带半径与遮罩严格同步（同一套关键帧数据），光波始终贴着柔边。
                glowBrush.BeginAnimation(RadialGradientBrush.RadiusXProperty,
                    CreateRadiusTrack(start, leadInEnd, endRadius, leadIn, duration, converge));
                glowBrush.BeginAnimation(RadialGradientBrush.RadiusYProperty,
                    CreateRadiusTrack(start, leadInEnd, endRadius, leadIn, duration, converge));

                // 柔光渐隐：扩散全程从按钮外缘起亮、随后淡到 0（起点接按钮涟漪）；
                // 收缩从 0 渐入（避免第一帧四角突然冒出紫光），收束尾段与边界一起淡出。
                DoubleAnimationUsingKeyFrames glowFade = new DoubleAnimationUsingKeyFrames();
                if (converge)
                {
                    glowFade.KeyFrames.Add(new LinearDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    glowFade.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(LeadInMs * 0.8)),
                        new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                    glowFade.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(duration),
                        new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                }
                else
                {
                    glowFade.KeyFrames.Add(new LinearDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                    glowFade.KeyFrames.Add(new EasingDoubleKeyFrame(1.0, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(LeadInMs * 0.6)),
                        new QuadraticEase { EasingMode = EasingMode.EaseOut }));
                    glowFade.KeyFrames.Add(new EasingDoubleKeyFrame(0.0, KeyTime.FromTimeSpan(duration),
                        new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                }
                glowLayer.BeginAnimation(UIElement.OpacityProperty, glowFade);

                return true;
            }
            catch
            {
                CleanupCurrent();
                return true;
            }
        }

        /// <summary>
        /// 立即结束并清理当前揭示过渡（窗口关闭 / 页面切换 / 打断重播 / 离屏截图兜底）。
        /// 递增代际让旧动画回调失效，再停动画并把覆盖层与光晕移出视觉树。
        /// </summary>
        public static void CancelCurrent()
        {
            _generation++;
            CleanupCurrent();
        }

        private static void CleanupCurrent()
        {
            Panel? host = _host;
            Image? overlay = _overlay;
            Rectangle? glowLayer = _glowLayer;
            Canvas? buttonStage = _buttonStage;
            RadialGradientBrush? mask = _mask;
            RadialGradientBrush? glowBrush = _glowBrush;

            _host = null;
            _overlay = null;
            _glowLayer = null;
            _buttonStage = null;
            _mask = null;
            _glowBrush = null;

            try
            {
                if (mask != null)
                {
                    mask.BeginAnimation(RadialGradientBrush.RadiusXProperty, null);
                    mask.BeginAnimation(RadialGradientBrush.RadiusYProperty, null);
                }
                if (glowBrush != null)
                {
                    glowBrush.BeginAnimation(RadialGradientBrush.RadiusXProperty, null);
                    glowBrush.BeginAnimation(RadialGradientBrush.RadiusYProperty, null);
                }
                if (glowLayer != null)
                {
                    glowLayer.BeginAnimation(UIElement.OpacityProperty, null);
                }
            }
            catch { }

            try
            {
                if (host != null)
                {
                    if (glowLayer != null) host.Children.Remove(glowLayer);
                    if (buttonStage != null) host.Children.Remove(buttonStage);
                    if (overlay != null) host.Children.Remove(overlay);
                }
            }
            catch { }
        }

        /// <summary>
        /// 收缩方向在旧图上方搭「按钮实时投影」层【V2.11.12】。
        ///
        /// 【为什么】
        ///   收缩时旧图必须完整覆盖窗口（挖按钮透明孔会让中心提前露出深色主题背景，实机反馈突兀），
        ///   但整块盖住按钮又会让按钮的三段形变完全看不见（实机反馈"改了动画没生效"）。
        ///   这里在旧图之上放一层 Canvas：先用采样到的旧按钮区底色圆片擦掉旧图里的旧按钮，
        ///   再叠一个独立 <see cref="SunMoonGlyph"/> 镜像——它用旧主题前景色、形态属性单向绑定
        ///   真实按钮的图标，按钮的三段形变逐帧反映到镜像上，背景保持旧主题外观。
        ///
        /// 【为什么不用 VisualBrush 镜像整个按钮（V2.11.12 首版踩坑）】
        ///   ① 换肤后按钮 chrome（圆壳边框 / 悬停底 / 前景色）立即变成新主题配色，
        ///      镜像到旧浅色底上会看到一个深色粗边圆环——像按钮提前变深色，很突兀；
        ///   ② VisualBrush 用绝对 Viewbox 时坐标相对 Visual 根而不是按钮本身，取错区域会整块空白。
        ///   独立 glyph 只复制图标本身并保留旧前景色，旧背景上就是原来那颗图标在演形变。
        ///
        /// 【怎么改】
        ///   · 底板只盖图标区（22px 圆 = 模板里的悬停柔光 Glow，按钮 26px 减去四周 2px），
        ///     保留外侧 26px 的按钮描边环不被盖掉，点击瞬间按钮外壳不闪；
        ///   · 底色从旧快照按钮内环（半径 ≈ 按钮半径 × 0.76，图标外沿与圆壳描边之间）8 方向采样平均：
        ///     悬停态采到旧浅紫柔光底，非悬停态采到旧顶栏底色；
        ///   · 图标镜像用旧主题前景色绘制，三形态属性（Phase/Radius/RayProgress）单向绑定真实图标的 DP，
        ///     尺寸与描边粗细沿用真实图标；
        ///   · 采样不到完全不透明像素 / 找不到图标 / 旧前景色为空时返回 null，退回原行为（不显示投影）。
        /// </summary>
        private static Canvas? BuildButtonStage(
            KxThemeSwitchButton button,
            Point origin,
            FrameworkElement host,
            RenderTargetBitmap snapshot,
            Brush? oldForeground)
        {
            try
            {
                double w = button.ActualWidth;
                double h = button.ActualHeight;
                if (w <= 0 || h <= 0) return null;

                SunMoonGlyph? sourceGlyph = button.Content as SunMoonGlyph;
                if (sourceGlyph == null || oldForeground == null) return null;

                // 底板只盖住图标区（22px 圆 = 模板里的悬停柔光层 Glow），
                // 用旧快照按钮内环采样的底色填圆：悬停态就是旧浅紫柔光色，非悬停态就是顶栏底色；
                // 保留外侧 26px 的按钮描边环（Ring）不被盖掉，点击瞬间按钮外壳不闪。
                double glow = Math.Min(w, h) - 4.0;
                if (glow < 12.0) glow = Math.Min(w, h);
                Color fill = SampleButtonFill(snapshot, host, origin.X, origin.Y, Math.Min(w, h) * 0.5);
                if (fill.A == 0) return null;

                Border plate = new Border
                {
                    Width = glow,
                    Height = glow,
                    CornerRadius = new CornerRadius(glow * 0.5),
                    Background = new SolidColorBrush(fill),
                    IsHitTestVisible = false,
                    Focusable = false
                };
                Canvas.SetLeft(plate, origin.X - glow * 0.5);
                Canvas.SetTop(plate, origin.Y - glow * 0.5);

                // 图标镜像：用旧前景色绘制，三形态属性单向绑定真实图标的 DP（动画实时同步）。
                double gw = sourceGlyph.ActualWidth > 0 ? sourceGlyph.ActualWidth : sourceGlyph.Width;
                double gh = sourceGlyph.ActualHeight > 0 ? sourceGlyph.ActualHeight : sourceGlyph.Height;
                if (double.IsNaN(gw) || gw <= 0) gw = 14.0;
                if (double.IsNaN(gh) || gh <= 0) gh = 14.0;

                SunMoonGlyph mirrorGlyph = new SunMoonGlyph
                {
                    Width = gw,
                    Height = gh,
                    StrokeThickness = sourceGlyph.StrokeThickness,
                    Stroke = oldForeground,
                    IsHitTestVisible = false,
                    Focusable = false
                };
                mirrorGlyph.SetBinding(
                    SunMoonGlyph.PhaseProperty,
                    new System.Windows.Data.Binding(nameof(SunMoonGlyph.Phase)) { Source = sourceGlyph, Mode = System.Windows.Data.BindingMode.OneWay });
                mirrorGlyph.SetBinding(
                    SunMoonGlyph.RadiusProperty,
                    new System.Windows.Data.Binding(nameof(SunMoonGlyph.Radius)) { Source = sourceGlyph, Mode = System.Windows.Data.BindingMode.OneWay });
                mirrorGlyph.SetBinding(
                    SunMoonGlyph.RayProgressProperty,
                    new System.Windows.Data.Binding(nameof(SunMoonGlyph.RayProgress)) { Source = sourceGlyph, Mode = System.Windows.Data.BindingMode.OneWay });
                Canvas.SetLeft(mirrorGlyph, origin.X - gw * 0.5);
                Canvas.SetTop(mirrorGlyph, origin.Y - gh * 0.5);

                Canvas stage = new Canvas
                {
                    IsHitTestVisible = false,
                    Focusable = false
                };
                stage.Children.Add(plate);
                stage.Children.Add(mirrorGlyph);
                return stage;
            }
            catch
            {
                return null;
            }
        }

        /// <summary>
        /// 从旧主题快照采样按钮圆内一圈（半径 ≈ 按钮半径 × 0.76，图标外沿与圆壳描边之间的底色：
        /// 悬停态采到柔光浅紫底，非悬停态采到顶栏底色），8 方向平均后作为收缩投影底板的填充色。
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
                byte[] pixel = new byte[4];
                int r = 0, g = 0, b = 0, n = 0;

                for (int i = 0; i < 8; i++)
                {
                    double angle = (i * Math.PI / 4.0) + Math.PI / 8.0;
                    int px = (int)Math.Round((centerX + Math.Cos(angle) * ring) * scaleX);
                    int py = (int)Math.Round((centerY + Math.Sin(angle) * ring) * scaleY);
                    if (px < 0 || py < 0 || px >= pixelWidth || py >= pixelHeight) continue;
                    snapshot.CopyPixels(new Int32Rect(px, py, 1, 1), pixel, 4, 0);
                    if (pixel[3] != 255) continue;
                    b += pixel[0];
                    g += pixel[1];
                    r += pixel[2];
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
        /// 创建柔光带径向渐变：中心与远处都透明，只有运动边界附近（半径 78%~100%）
        /// 叠一圈主色半透明光波，边界像光漫开而不是硬圆弧（扩散/收缩共用，半径由调用方按方向传入）。
        /// </summary>
        private static RadialGradientBrush CreateGlowBrush(Point origin, double radius, Color accent)
        {
            byte r = accent.R;
            byte g = accent.G;
            byte b = accent.B;
            return new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                Center = origin,
                GradientOrigin = origin,
                RadiusX = Math.Max(0.0, radius),
                RadiusY = Math.Max(0.0, radius),
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0, r, g, b), 0.0),
                    new GradientStop(Color.FromArgb(0, r, g, b), 0.78),
                    new GradientStop(Color.FromArgb(28, r, g, b), 0.86),
                    new GradientStop(Color.FromArgb(110, r, g, b), 0.92),
                    new GradientStop(Color.FromArgb(64, r, g, b), 0.97),
                    new GradientStop(Color.FromArgb(0, r, g, b), 1.0)
                }
            };
        }

        /// <summary>
        /// 创建径向遮罩：扩散=中心透明、外缘不透明（透明孔向外涨，旧图被推开）；
        /// 收敛=中心不透明、外缘透明（旧图圆向内缩，外圈先露出新主题）。
        /// 两个方向的渐变互为镜像，柔边内用近似 smoothstep 的多档 alpha，不会出现硬边圆弧。
        /// </summary>
        private static RadialGradientBrush CreateMaskBrush(Point origin, double initialRadius, bool converge)
        {
            double radius = Math.Max(0.0, initialRadius);
            RadialGradientBrush brush = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                Center = origin,
                GradientOrigin = origin,
                RadiusX = radius,
                RadiusY = radius
            };

            double s = SolidEdgeStart;
            if (converge)
            {
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 0.0));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), s));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(170, 0, 0, 0), s + 0.035));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(64, 0, 0, 0), s + 0.07));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(12, 0, 0, 0), s + 0.11));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 1.0));
            }
            else
            {
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.0));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, 0, 0, 0), s));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(12, 0, 0, 0), s + 0.03));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(64, 0, 0, 0), s + 0.07));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(170, 0, 0, 0), s + 0.105));
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, 0, 0, 0), 1.0));
            }

            return brush;
        }

        /// <summary>
        /// 生成半径轨道（遮罩与柔光带共用同一套数值，保证边界严格重合）。
        /// 扩散：0 → leadIn 按钮外缘蓄力晕开（QuadraticEase EaseOut），
        /// leadIn → 总时长 平缓加速铺满窗口并柔收（SineEase EaseInOut）。
        /// 收缩是它的倒放：0 → (总时长−leadIn) 由 SineEase EaseInOut 从全屏收近到按钮外圈，
        /// 最后 leadIn 由 QuadraticEase EaseIn 加速收束到按钮圆心（ConvergeEndRadius），
        /// 旧图不透明区随之缩成圆心一点后由清理回调移除。
        /// </summary>
        private static DoubleAnimationUsingKeyFrames CreateRadiusTrack(
            double start,
            double leadInEnd,
            double endRadius,
            TimeSpan leadIn,
            TimeSpan duration,
            bool converge)
        {
            DoubleAnimationUsingKeyFrames track = new DoubleAnimationUsingKeyFrames();
            if (converge)
            {
                // 终点半径收到按钮圆心：不挖按钮孔，旧图整体缩到中心点后消失；按钮区域由
                // 上方实时投影层（旧底色圆片 + 独立 SunMoonGlyph 图标镜像）呈现形变，收完移除覆盖层露出真实按钮。
                track.KeyFrames.Add(new LinearDoubleKeyFrame(endRadius, KeyTime.FromTimeSpan(TimeSpan.Zero)));
                track.KeyFrames.Add(new EasingDoubleKeyFrame(leadInEnd, KeyTime.FromTimeSpan(duration - leadIn),
                    new SineEase { EasingMode = EasingMode.EaseInOut }));
                track.KeyFrames.Add(new EasingDoubleKeyFrame(ConvergeEndRadius, KeyTime.FromTimeSpan(duration),
                    new QuadraticEase { EasingMode = EasingMode.EaseIn }));
                return track;
            }

            track.KeyFrames.Add(new LinearDoubleKeyFrame(start, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            track.KeyFrames.Add(new EasingDoubleKeyFrame(leadInEnd, KeyTime.FromTimeSpan(leadIn),
                new QuadraticEase { EasingMode = EasingMode.EaseOut }));
            track.KeyFrames.Add(new EasingDoubleKeyFrame(endRadius, KeyTime.FromTimeSpan(duration),
                new SineEase { EasingMode = EasingMode.EaseInOut }));
            return track;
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
        /// 放回 Image 时尺寸就与 host 的 DIP 宽高 1:1 对齐。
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

        private static void RemoveChild(Panel panel, UIElement child)
        {
            try
            {
                if (panel != null && child != null) panel.Children.Remove(child);
            }
            catch { }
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
