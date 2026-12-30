using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// SunMoonGlyph —— 主题切换按钮的"太阳 / 月亮"合一图形，静态图标与全部形变动画同源。
    ///
    /// 【干什么】
    ///   在 24 单位设计坐标系里只画描边（无填充），一个控件覆盖三种可连续演化的形态：
    ///     · 太阳：中心圆 R4 + 8 条放射光芒（内端 r9、外端 r11）；
    ///     · 满月：中心圆 R9（<see cref="Phase"/>=0，咬洞圆完全在外，是线描整圆）；
    ///     · 月牙：中心圆 R9 被右上咬洞 R7 切去一块（<see cref="Phase"/>=1）。
    ///
    /// 【形变链（V2.11.14：每段终点 = 下一段起点，无交叉淡入淡出、无填充）】
    ///   深→浅（太阳→月亮）：
    ///     ① 光芒外扩缩短（RayProgress 1→0：整条沿径向向外滑、长度越来越短）与太阳圆放大成满月
    ///        （Radius 4→9）同段并行（0.46s，同一 SineEase InOut 进度同步推进），圆长到满月 R9 时
    ///        光芒刚好在 r13 短到消失；
    ///     ② 满月变月牙（Phase 0→1，0.18s）。
    ///   浅→深（月亮→太阳）为严格时间倒放：
    ///     ① 月牙变满月（Phase 1→0，0.18s）；
    ///     ② 满月缩成太阳圆（Radius 9→4）与光芒从外围向内聚拢恢复（RayProgress 0→1）同段并行（0.46s）。
    ///   圆、光芒、月相都画在同一个控件上，两方向严格按阶段衔接，不再靠两个图层透明度交叉；
    ///   全部动画挂在同一条动画时间线上，由 <see cref="PlayToSunAsync"/> / <see cref="PlayToMoonAsync"/>
    ///   一次启动，段间没有等待空档。光芒主段 0.46s、月相段 0.18s，总时长 0.46 + 0.18 = 0.64s。
    ///
    /// 【为什么只有描边、没有填充（2026-12-30 口径）】
    ///   早前版本用"注墨/抽墨"（FillOpacity 与 StrokeOpacity 此消彼长）做空心↔实心过渡，
    ///   月亮在动画中途会变成实心色块。2026-12-30 确认：月亮全程保持线描月牙外观，
    ///   过渡只靠边缘线（月相轮廓）变化——所以本控件只画描边，不提供填充。
    ///
    /// 【怎么用】
    ///   通常由 <see cref="KxThemeSwitchButton"/> 内部使用，宿主不需要直接创建它：
    ///   <code>
    ///   &lt;views:SunMoonGlyph Width="14" Height="14" Stroke="..." StrokeThickness="2.2" /&gt;
    ///   </code>
    ///   静态太阳 = <see cref="ShowStaticSun"/>（Radius=4, Phase=0, RayProgress=1）；
    ///   静态月亮 = <see cref="ShowStaticMoon"/>（Radius=9, Phase=1, RayProgress=0）。
    ///
    /// 【实现要点】
    ///   · `Phase` / `Radius` / `RayProgress` 都是依赖属性 + AffectsRender，用 DoubleAnimation 驱动；
    ///   · 月相用 <see cref="CombinedGeometry"/>(Exclude) 做"圆 − 咬洞圆"差集（纯渲染，不参与命中）；
    ///   · 8 条光芒沿径向向外扩散并越来越短：progress=1 严格位于 r9~r11（静态太阳），progress→0 时
    ///     内端 r9→r13（行程 4 单位）、外端 r11→r13（行程 2 单位），长度 2→0，到 progress=0 在 r13
    ///     缩成一点消失（不画）；与太阳圆放大并行（R4→R9）时圆始终在光芒内侧，互不重叠；
    ///   · 描边宽度按 24 单位坐标系换算（2.2 单位 ≈ 14px 下 1.28px、20px 下 1.83px；
    ///   · 控件不碰主题；颜色由 Stroke 绑定，尺寸由宿主 Width/Height 决定。
    ///
    /// 【跨框架注意（net472 + net8.0-windows 双目标）】
    ///   net472 没有 <c>Math.Clamp</c>，所以内部统一用 <see cref="Clamp01"/>，
    ///   不要顺手改成 Math.Clamp——会让 net472 目标编译失败。
    /// </summary>
    public sealed class SunMoonGlyph : FrameworkElement
    {
        // 设计稿 24 单位坐标系下的固定几何：
        // 太阳圆 R4、月亮外圆 R9、咬洞圆 R7；Phase=1 时咬洞圆心距圆心 √(3.37²+3.37²)=4.77。
        private const double DesignSize = 24.0;

        /// <summary>太阳中心圆半径（24 单位坐标系）。</summary>
        public const double SunRadius = 4.0;

        /// <summary>月亮外圆半径（24 单位坐标系），也是月相形变时"满月"的半径。</summary>
        public const double MoonRadius = 9.0;

        private const double BiteRadius = 7.0;
        private const double BiteOffset = 4.77;
        private const double Diagonal = 0.7071;

        // 完整太阳光芒的两端半径（与设计稿太阳 Path 的 8 条短线一致：r9 ~ r11）。
        private const double RayInnerRadius = 9.0;
        private const double RayOuterRadius = 11.0;

        // 光芒外扩缩短的终点半径（24 单位坐标系）：内端 r9→r13、外端 r11→r13，长度 2→0，
        // 到满月时刚好在此归零消失。绘制允许超出图标框（内联控件与父级均不裁剪，
        // 26px 按钮内 r13 在 14px 图标下 ≈ 7.58px、20px 下 ≈ 10.8px，均小于按钮半径 13px）。
        private const double RayFadeRadius = 13.0;

        // 8 个放射方向（上/下/左/右 + 4 条 45° 斜线）；+Y 向下，所以 up = (0,-1)。
        private static readonly Vector[] RayDirections =
        {
            new Vector(0, -1),
            new Vector(0, 1),
            new Vector(-1, 0),
            new Vector(1, 0),
            new Vector(Diagonal, -Diagonal),
            new Vector(Diagonal, Diagonal),
            new Vector(-Diagonal, Diagonal),
            new Vector(-Diagonal, -Diagonal)
        };

        /// <summary>月相进度：0 = 满月（咬洞圆完全在外，线描整圆），1 = 月牙（咬洞圆错位到右上）。</summary>
        public static readonly DependencyProperty PhaseProperty = DependencyProperty.Register(
            nameof(Phase), typeof(double), typeof(SunMoonGlyph),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>中心圆半径（24 单位坐标系）：4 = 太阳圆，9 = 满月圆。超出范围按 0 起步/上限钳制。</summary>
        public static readonly DependencyProperty RadiusProperty = DependencyProperty.Register(
            nameof(Radius), typeof(double), typeof(SunMoonGlyph),
            new FrameworkPropertyMetadata(MoonRadius, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>
        /// 太阳光芒外扩进度：0 = 已缩到 r13 消失（不画光芒），1 = 完整 8 条放射光芒（r9~r11，静态外观）；
        /// 中间进度时内端 r9→r13、外端 r11→r13 同步向外滑，长度从 2 单位线性缩到 0。
        /// </summary>
        public static readonly DependencyProperty RayProgressProperty = DependencyProperty.Register(
            nameof(RayProgress), typeof(double), typeof(SunMoonGlyph),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>描边色。通常绑到按钮的 Foreground，跟随主题。</summary>
        public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
            nameof(Stroke), typeof(Brush), typeof(SunMoonGlyph),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>描边宽度，语义是设计稿 24 单位坐标系下的值（2.2 与旧 XAML Path 一致）。</summary>
        public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
            nameof(StrokeThickness), typeof(double), typeof(SunMoonGlyph),
            new FrameworkPropertyMetadata(2.2, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>月相进度（0..1），超出范围按 0/1 钳制。</summary>
        public double Phase
        {
            get => (double)GetValue(PhaseProperty);
            set => SetValue(PhaseProperty, value);
        }

        /// <summary>中心圆半径（24 单位坐标系）。</summary>
        public double Radius
        {
            get => (double)GetValue(RadiusProperty);
            set => SetValue(RadiusProperty, value);
        }

        /// <summary>太阳光芒展开进度（0..1），超出范围按 0/1 钳制。</summary>
        public double RayProgress
        {
            get => (double)GetValue(RayProgressProperty);
            set => SetValue(RayProgressProperty, value);
        }

        /// <summary>描边色。</summary>
        public Brush? Stroke
        {
            get => (Brush?)GetValue(StrokeProperty);
            set => SetValue(StrokeProperty, value);
        }

        /// <summary>描边宽度（24 单位坐标系语义）。</summary>
        public double StrokeThickness
        {
            get => (double)GetValue(StrokeThicknessProperty);
            set => SetValue(StrokeThicknessProperty, value);
        }

        /// <summary>月相段时长（秒）：满月 ↔ 月牙，保持原有 0.18s 节奏。</summary>
        private const double ShapeSegmentSeconds = 0.18;

        /// <summary>
        /// 光芒主段时长（秒）：太阳 ↔ 满月 期间"光芒外扩缩短 + 太阳圆放大 / 反向聚拢 + 缩小"同段并行，
        /// 0.46s 让默认 14px 图标下的光芒外扩行程（内端 4 单位 ≈ 2.3px；宿主设 20px 时 ≈ 3.3px）看得清。
        /// </summary>
        private const double RaySegmentSeconds = 0.46;

        /// <summary>一轮完整太阳 ↔ 月亮形变的总时长（秒）：光芒主段 0.46 + 月相段 0.18 = 0.64s。</summary>
        public const double SwitchDurationSeconds = RaySegmentSeconds + ShapeSegmentSeconds;

        /// <summary>
        /// 播放「月亮 → 太阳」（浅 → 深）：月牙变满月（0.00~0.18s）→ 满月缩成太阳圆 + 光芒从外围
        /// 聚拢恢复（0.18~0.64s，并行）。两段挂在同一时间线上，段与段首尾相接、没有等待空档；
        /// 返回的任务在整条时间线走完（0.64s）后完成。是 <see cref="PlayToMoonAsync"/> 的严格时间倒放。
        /// <para>要求调用时控件处于月亮静态形态（<see cref="ShowStaticMoon"/>），各段起点与上一段终点严格相等。</para>
        /// </summary>
        public Task PlayToSunAsync()
        {
            StopAnimations();
            // 先把各属性摆到本方向的初始形态（月亮）：不活动的后段动画在 BeginTime 前读的就是本地值。
            Phase = 1;
            Radius = MoonRadius;
            RayProgress = 0;

            // ① 月牙 → 满月：0.18s，SineEase InOut。
            BeginSegment(PhaseProperty, 1, 0, 0, ShapeSegmentSeconds,
                new SineEase { EasingMode = EasingMode.EaseInOut });                // ① 月牙 → 满月
            // ② 满月 → 太阳圆 + 光芒从 r13 聚拢恢复 r9~r11：同段并行 0.46s（正向主段的时间倒放），
            //    两者都用 SineEase InOut，圆缩小与光芒变长同步推进。
            BeginSegment(RadiusProperty, MoonRadius, SunRadius, ShapeSegmentSeconds, RaySegmentSeconds,
                new SineEase { EasingMode = EasingMode.EaseInOut });                // ② 满月 → 太阳圆
            BeginSegment(RayProgressProperty, 0, 1, ShapeSegmentSeconds, RaySegmentSeconds,
                new SineEase { EasingMode = EasingMode.EaseInOut });                // ② 光芒向内聚拢恢复

            return Task.Delay(TimeSpan.FromSeconds(SwitchDurationSeconds));
        }

        /// <summary>
        /// 播放「太阳 → 月亮」（深 → 浅）：光芒外扩缩短 + 太阳圆放大成满月（0.00~0.46s，并行，
        /// 圆长到满月 R9 时光芒刚好在 r13 短到消失）→ 满月变月牙（0.46~0.64s）。
        /// 两段同一时间线，返回的任务在整条时间线走完后完成。
        /// <para>要求调用时控件处于太阳静态形态（<see cref="ShowStaticSun"/>）。</para>
        /// </summary>
        public Task PlayToMoonAsync()
        {
            StopAnimations();
            // 先把各属性摆到本方向的初始形态（太阳）。
            Phase = 0;
            Radius = SunRadius;
            RayProgress = 1;

            // ① 光芒外扩缩短 + 太阳圆放大成满月：同段并行 0.46s，两者用同一 SineEase InOut 进度同步推进。
            //    光芒长度随进度线性缩短、外端始终向外扩，圆同步长大；同时到达终点
            //    （圆到 R9 时 RayProgress 归零、光芒刚好在 r13 短到消失，不会提前消失）。
            BeginSegment(RayProgressProperty, 1, 0, 0, RaySegmentSeconds,
                new SineEase { EasingMode = EasingMode.EaseInOut });                // ① 光芒外扩缩短
            BeginSegment(RadiusProperty, SunRadius, MoonRadius, 0, RaySegmentSeconds,
                new SineEase { EasingMode = EasingMode.EaseInOut });                // ① 太阳圆 → 满月
            // ② 满月 → 月牙：0.18s，SineEase InOut。
            BeginSegment(PhaseProperty, 0, 1, RaySegmentSeconds, ShapeSegmentSeconds,
                new SineEase { EasingMode = EasingMode.EaseInOut });                // ② 满月 → 月牙

            return Task.Delay(TimeSpan.FromSeconds(SwitchDurationSeconds));
        }

        /// <summary>
        /// 给某个形态属性挂上时间线上的一段动画：起始时刻 = <paramref name="beginSeconds"/>，
        /// 时长 <paramref name="durationSeconds"/>，用指定的缓动函数，<see cref="FillBehavior.HoldEnd"/> 保持终态。
        /// 各段用同一时钟起点（同一次 UI 线程调用里相继 BeginAnimation），所以段间无空档；
        /// 光芒与圆放大同段并行时两段起止时间一致，分别以独立缓动运行。
        /// </summary>
        private void BeginSegment(
            DependencyProperty property,
            double from,
            double to,
            double beginSeconds,
            double durationSeconds,
            IEasingFunction easing)
        {
            BeginAnimation(
                property,
                new DoubleAnimation(from, to, TimeSpan.FromSeconds(durationSeconds))
                {
                    BeginTime = TimeSpan.FromSeconds(beginSeconds),
                    EasingFunction = easing,
                    FillBehavior = FillBehavior.HoldEnd
                });
        }

        /// <summary>
        /// 立即收敛到静态太阳：清掉全部动画并把圆、月相、光芒摆到太阳形态
        /// （Radius=4、Phase=0、RayProgress=1）。
        /// </summary>
        public void ShowStaticSun()
        {
            StopAnimations();
            Phase = 0;
            Radius = SunRadius;
            RayProgress = 1;
        }

        /// <summary>
        /// 立即收敛到静态月亮：清掉全部动画并摆成线描月牙
        /// （Radius=9、Phase=1、RayProgress=0）。
        /// </summary>
        public void ShowStaticMoon()
        {
            StopAnimations();
            Phase = 1;
            Radius = MoonRadius;
            RayProgress = 0;
        }

        /// <summary>停掉三个形态属性上的所有动画（收敛到静态形态前调用）。</summary>
        private void StopAnimations()
        {
            BeginAnimation(PhaseProperty, null);
            BeginAnimation(RadiusProperty, null);
            BeginAnimation(RayProgressProperty, null);
        }

        /// <summary>
        /// 按设计稿 24 单位坐标系绘制：先画向外扩散的光芒，再画中心圆 / 月牙，只画描边（无填充）。
        /// 所有坐标先乘 <c>size / 24</c> 再落到实际像素，保证任意尺寸下轮廓比例不变。
        /// </summary>
        protected override void OnRender(DrawingContext dc)
        {
            double size = Math.Min(ActualWidth, ActualHeight);
            if (size <= 0)
                return;

            var stroke = Stroke;
            if (stroke == null || StrokeThickness <= 0)
                return;

            double scale = size / DesignSize;
            double cx = size / 2;
            double cy = size / 2;

            var pen = new Pen(stroke, StrokeThickness * scale)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };

            // ---------- 太阳光芒：progress=1 时严格 [r9, r11]；progress→0 向外扩散并越来越短 ----------
            // 外扩进度 spread = 1 - rays：内端 r9→r13（走 4 单位）、外端 r11→r13（走 2 单位），
            // 两端都向外滑而间距 2→0，线条越走越短；rays=0 时长度归零、不画（在 r13 缩成一点消失）。
            // 与圆放大同拍（0.46s）结束：圆长到满月 R9 时光芒刚好消失。
            // 绘制允许超出图标框（FrameworkElement 默认不裁剪，父级 Grid 也没裁剪，
            // 26px 按钮内 r13 在 14px 图标下 ≈ 7.58px、20px 下 ≈ 10.8px，均小于按钮半径 13px）。
            double rays = Clamp01(RayProgress);
            if (rays > 0)
            {
                double spread = 1.0 - rays;
                double inner = (RayInnerRadius + (RayFadeRadius - RayInnerRadius) * spread) * scale;
                double outer = (RayOuterRadius + (RayFadeRadius - RayOuterRadius) * spread) * scale;
                foreach (Vector dir in RayDirections)
                {
                    var p1 = new Point(cx + dir.X * inner, cy + dir.Y * inner);
                    var p2 = new Point(cx + dir.X * outer, cy + dir.Y * outer);
                    dc.DrawLine(pen, p1, p2);
                }
            }

            // ---------- 中心圆 / 月相：Radius 控制太阳圆 ↔ 满月圆，Phase 控制满月 → 月牙 ----------
            double radius = Math.Max(0, Radius) * scale;
            if (radius <= 0)
                return;

            double phase = Clamp01(Phase);
            Geometry shape;
            if (phase <= 0)
            {
                // 没有咬洞时直接画整圆：Radius 在 4 → 9 缩放期间只走这条分支。
                // 这里用 4 段三次贝塞尔（而不是 EllipseGeometry）：小半径下 WPF 的
                // EllipseGeometry 细分很粗（R4 在小尺寸图标上会渲染成八边形），
                // 贝塞尔能保持全程圆滑，动画从太阳圆长到满月时不出现"多边形变圆"。
                shape = CreateCircle(new Point(cx, cy), radius);
            }
            else
            {
                // 咬洞圆心距：Phase=1 → 4.77（月牙）；Phase=0 → 圆半径+咬洞半径+0.5 余量（完全移出，满月）。
                // 留 0.5 余量避免两圆相切时 Exclude 产生退化几何。
                double biteRadius = BiteRadius * scale;
                double near = BiteOffset * scale;
                double far = radius + biteRadius + 0.5 * scale;
                double distance = far + (near - far) * phase;

                // 开口朝右上（与设计稿线描月亮的缺口方向一致）。
                double bx = cx + distance * Diagonal;
                double by = cy - distance * Diagonal;

                var fullMoon = new EllipseGeometry(new Point(cx, cy), radius, radius);
                var bite = new EllipseGeometry(new Point(bx, by), biteRadius, biteRadius);

                // Exclude：满圆 - 咬洞 = 月牙。GeometryCombineMode 的 Exclude 就是差集。
                shape = new CombinedGeometry(GeometryCombineMode.Exclude, fullMoon, bite);
            }

            dc.DrawGeometry(null, pen, shape);
        }

        /// <summary>把 0..1 之外的值钳到边界（net472 没有 Math.Clamp，故手写）。</summary>
        private static double Clamp01(double value)
        {
            if (value < 0) return 0;
            if (value > 1) return 1;
            return value;
        }

        /// <summary>
        /// 用 4 段三次贝塞尔画一个整圆（kappa ≈ 0.5523），返回冻结的 <see cref="StreamGeometry"/>。
        /// <para>
        /// 为什么不用 <see cref="EllipseGeometry"/>：它在小半径下被渲染器粗分成八边形
        /// （实测 R4 在小尺寸图标上棱角明显），贝塞尔曲线会按像素自适应细分，全程圆滑。
        /// </para>
        /// </summary>
        private static StreamGeometry CreateCircle(Point center, double radius)
        {
            const double Kappa = 0.5522847498307936;
            double k = radius * Kappa;
            double x = center.X;
            double y = center.Y;

            var geometry = new StreamGeometry();
            using (StreamGeometryContext ctx = geometry.Open())
            {
                ctx.BeginFigure(new Point(x, y - radius), false, true);
                ctx.BezierTo(new Point(x + k, y - radius), new Point(x + radius, y - k), new Point(x + radius, y), true, false);
                ctx.BezierTo(new Point(x + radius, y + k), new Point(x + k, y + radius), new Point(x, y + radius), true, false);
                ctx.BezierTo(new Point(x - k, y + radius), new Point(x - radius, y + k), new Point(x - radius, y), true, false);
                ctx.BezierTo(new Point(x - radius, y - k), new Point(x - k, y - radius), new Point(x, y - radius), true, false);
            }
            geometry.Freeze();
            return geometry;
        }
    }
}
