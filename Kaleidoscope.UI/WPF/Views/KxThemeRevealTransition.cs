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
    /// KxThemeRevealTransition —— 深浅主题切换的"从按钮扩散"圆形揭示过渡（WPF）【V2.11.6】。
    ///
    /// 【干什么】
    ///   点击顶栏主题开关时，先给当前界面拍一张旧主题快照盖在最上层，再立刻调用宿主传入的
    ///   <c>applyTheme</c> 把主题字典换成新主题；随后用一个以 <see cref="KxThemeSwitchButton"/>
    ///   中心为圆心的 <see cref="RadialGradientBrush"/> 遮罩把旧快照从中心向外推开，
    ///   露出下方已经切好的新主题 + 一圈跟着扩散淡出的柔光圆环。
    ///   整段视觉：新主题像从按钮里"涌出来"逐步刷新整个窗口（双向通用：浅→深、深→浅）。
    ///
    /// 【怎么用】
    ///   宿主只写自己的换肤逻辑（替换资源字典 / 保存配置等），把"真正换字典"这一步作为回调传进来：
    ///   <code>
    ///   if (dark != IsDark
    ///       &amp;&amp; KxThemeRevealTransition.TryPlayForApplication(() =&gt; ApplyCore(dark)))
    ///   {
    ///       return;   // 已播揭示过渡（回调已被调用）
    ///   }
    ///   ApplyCore(dark);   // 启动阶段主窗未可见 / 无法播放过渡时直接换
    ///   </code>
    ///   · 可选第二个参数 <c>Func&lt;Color&gt;</c> 指定光晕主色（在换肤之后调用，可读新主题配色）；
    ///     不传时自动取 <see cref="KxThemeSwitchButton"/> 的 RippleBrush / GlowBrush /
    ///     HoverForeground，再回落库键板 <c>Brush.Shell.Primary</c> 与默认紫 #7C3AED。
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
        /// <summary>揭示动画时长（毫秒）：与按钮月相动画（0.44s）略有重叠，末尾收得干净。</summary>
        private const double DurationMs = 560.0;

        /// <summary>
        /// 径向遮罩里"完全透明"的半径占比：0 ~ 0.96 全透明（露出新主题），
        /// 0.96 ~ 1.0 过渡成不透明旧图。留 4% 柔边，扩散边缘像光波而不是硬圆。
        /// </summary>
        private const double SolidEdgeStart = 0.96;

        /// <summary>柔光环所在的半径占比：取柔边中点（0.98），跟着透明边界一起扩散。</summary>
        private const double RingRadiusRatio = 0.98;

        /// <summary>动画终点半径留 1% 余量，保证窗口最远角也完全透明。</summary>
        private const double EndOvershoot = 1.01;

        /// <summary>覆盖层 ZIndex（高于窗口内一切内容；Popup 是独立窗口不在此列）。</summary>
        private const int OverlayZIndex = 10000;

        /// <summary>光晕主色最终回落值（宿主与库键板都取不到色时使用）。</summary>
        private static readonly Color DefaultAccent = Color.FromRgb(0x7C, 0x3A, 0xED);

        /// <summary>递增代际：旧动画的 Completed 回调在被打断/替换后不得误删新覆盖层。</summary>
        private static int _generation;

        private static Panel? _host;
        private static Image? _overlay;
        private static Ellipse? _halo;
        private static Ellipse? _glow;
        private static Ellipse? _edge;
        private static RadialGradientBrush? _mask;
        private static ScaleTransform? _ringScale;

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
        /// <returns>
        /// true 表示 <paramref name="applyTheme"/> 已被调用（主题已切换）；
        /// false 表示尚未调用，调用方应立即自己执行换肤。
        /// </returns>
        public static bool TryPlayForApplication(Action applyTheme, Func<Color>? accentColorProvider = null)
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

            // 光晕主色在换肤之后再解析（按钮 DynamicResource 此时已换成新主题配色）。
            Func<Color> accentProvider = () => ResolveAccentColor(button, accentColorProvider);
            return TryPlay(captureSource, host, origin, applyTheme, accentProvider);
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
        public static bool TryPlay(
            FrameworkElement? captureSource,
            Panel host,
            Point origin,
            Action applyTheme,
            Func<Color>? accentColorProvider = null)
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
            double ringRadius = endRadius * RingRadiusRatio;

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

            // 径向遮罩（绝对坐标，以 host 左上角为原点）：
            // 中心透明 → 0.96 半径内透明（新主题露出）→ 1.0 处不透明（旧图保留）。
            // 动画只改 RadiusX/RadiusY，从 0 涨到 endRadius，透明圆孔随之扩大。
            RadialGradientBrush mask = new RadialGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                Center = origin,
                GradientOrigin = origin,
                RadiusX = 0,
                RadiusY = 0,
                GradientStops =
                {
                    new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.0),
                    new GradientStop(Color.FromArgb(0, 0, 0, 0), SolidEdgeStart),
                    new GradientStop(Color.FromArgb(255, 0, 0, 0), 1.0)
                }
            };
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
                // 光晕用三层同心描边椭圆（外层大柔光 + 中层光带 + 内层亮边），
                // 不用 DropShadowEffect：全窗大小的元素挂 Effect 会整块位图化再模糊，
                // 每帧代价高、容易拖慢动画。
                Color accent = ResolveAccentColor(accentColorProvider);
                double size = ringRadius * 2.0;
                Thickness margin = new Thickness(origin.X - ringRadius, origin.Y - ringRadius, 0, 0);

                Ellipse halo = CreateRing(size, margin, accent, 0x26, 26.0);
                Ellipse glow = CreateRing(size, margin, accent, 0x66, 10.0);
                Ellipse edge = CreateRing(size, margin, accent, 0xF0, 3.0);

                ScaleTransform ringScale = new ScaleTransform(0.0, 0.0);
                halo.RenderTransform = ringScale;
                glow.RenderTransform = ringScale;
                edge.RenderTransform = ringScale;

                SpanAcross(host, halo, OverlayZIndex + 1);
                SpanAcross(host, glow, OverlayZIndex + 2);
                SpanAcross(host, edge, OverlayZIndex + 3);

                int gen = ++_generation;
                _host = host;
                _overlay = overlay;
                _halo = halo;
                _glow = glow;
                _edge = edge;
                _mask = mask;
                _ringScale = ringScale;

                TimeSpan duration = TimeSpan.FromMilliseconds(DurationMs);
                CubicEase maskEase = new CubicEase { EasingMode = EasingMode.EaseOut };

                DoubleAnimation radiusX = new DoubleAnimation(0.0, endRadius, duration)
                {
                    EasingFunction = maskEase
                };
                DoubleAnimation radiusY = new DoubleAnimation(0.0, endRadius, duration)
                {
                    EasingFunction = maskEase
                };
                radiusX.Completed += (s, e) =>
                {
                    // 被新一轮揭示打断/替换后，旧回调不得清掉新元素。
                    if (gen == _generation)
                        CleanupCurrent();
                };
                mask.BeginAnimation(RadialGradientBrush.RadiusXProperty, radiusX);
                mask.BeginAnimation(RadialGradientBrush.RadiusYProperty, radiusY);

                // 光晕圆环与遮罩同一时长、同一缓动，正好贴在扩散柔边上。
                CubicEase ringEase = new CubicEase { EasingMode = EasingMode.EaseOut };
                DoubleAnimation scaleX = new DoubleAnimation(0.0, 1.0, duration)
                {
                    EasingFunction = ringEase
                };
                DoubleAnimation scaleY = new DoubleAnimation(0.0, 1.0, duration)
                {
                    EasingFunction = ringEase
                };
                ringScale.BeginAnimation(ScaleTransform.ScaleXProperty, scaleX);
                ringScale.BeginAnimation(ScaleTransform.ScaleYProperty, scaleY);

                // 光晕随扩散渐隐：开头最亮，末尾收到 0（此时圆环已放大出窗口）。
                QuadraticEase fadeEase = new QuadraticEase { EasingMode = EasingMode.EaseIn };
                DoubleAnimation haloFade = new DoubleAnimation(1.0, 0.0, duration)
                {
                    EasingFunction = fadeEase
                };
                DoubleAnimation glowFade = new DoubleAnimation(1.0, 0.0, duration)
                {
                    EasingFunction = fadeEase
                };
                DoubleAnimation edgeFade = new DoubleAnimation(1.0, 0.0, duration)
                {
                    EasingFunction = fadeEase
                };
                halo.BeginAnimation(UIElement.OpacityProperty, haloFade);
                glow.BeginAnimation(UIElement.OpacityProperty, glowFade);
                edge.BeginAnimation(UIElement.OpacityProperty, edgeFade);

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
            Ellipse? halo = _halo;
            Ellipse? glow = _glow;
            Ellipse? edge = _edge;
            RadialGradientBrush? mask = _mask;
            ScaleTransform? ringScale = _ringScale;

            _host = null;
            _overlay = null;
            _halo = null;
            _glow = null;
            _edge = null;
            _mask = null;
            _ringScale = null;

            try
            {
                if (mask != null)
                {
                    mask.BeginAnimation(RadialGradientBrush.RadiusXProperty, null);
                    mask.BeginAnimation(RadialGradientBrush.RadiusYProperty, null);
                }
            }
            catch { }

            try
            {
                if (ringScale != null)
                {
                    ringScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                    ringScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                }
            }
            catch { }

            try { if (halo != null) halo.BeginAnimation(UIElement.OpacityProperty, null); }
            catch { }

            try { if (glow != null) glow.BeginAnimation(UIElement.OpacityProperty, null); }
            catch { }

            try { if (edge != null) edge.BeginAnimation(UIElement.OpacityProperty, null); }
            catch { }

            try
            {
                if (host != null)
                {
                    if (edge != null) host.Children.Remove(edge);
                    if (glow != null) host.Children.Remove(glow);
                    if (halo != null) host.Children.Remove(halo);
                    if (overlay != null) host.Children.Remove(overlay);
                }
            }
            catch { }
        }

        /// <summary>创建一层同心光晕描边椭圆。</summary>
        private static Ellipse CreateRing(double size, Thickness margin, Color accent, byte alpha, double thickness)
        {
            SolidColorBrush brush = new SolidColorBrush(
                Color.FromArgb(alpha, accent.R, accent.G, accent.B));
            brush.Freeze();
            return new Ellipse
            {
                Width = size,
                Height = size,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = margin,
                Stroke = brush,
                StrokeThickness = thickness,
                IsHitTestVisible = false,
                Focusable = false,
                RenderTransformOrigin = new Point(0.5, 0.5),
                Opacity = 0.0,
                SnapsToDevicePixels = true
            };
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
