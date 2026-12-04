using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// MoonPhaseGlyph —— 主题切换按钮的"月相"图形，同时承担静态线描月亮与动画月相。
    ///
    /// 【干什么】
    ///   在图标位按设计稿 24 单位坐标系画一个月牙：
    ///   外圆 R9（圆心 12,12）、咬洞圆 R7；Phase=1 时咬洞圆心错位到 (15.37,8.63)（右上 45°），
    ///   与外圆做布尔差集得到月牙——轮廓与设计稿线描月亮
    ///   （<c>M21,12.79 A9,9 0 1 1 11.21,3 A7,7 0 0 0 21,12.79 Z</c>）逐点重合。
    ///   Phase=0 时咬洞圆完全移出，得到满月。
    ///
    /// 【为什么静态图标也用它（Sinan 2026-11-30 用户反馈"实心和空心突然跳变"）】
    ///   原先静态线描月亮是 XAML 里的 Path、动画月相是另一个控件：两套月牙形状有细微差异，
    ///   "实心 ↔ 空心"靠两个图形交叉淡入淡出，填充面积与描边面积差一个数量级，看起来就是
    ///   "实心突然消失、只剩一根线"。现在两者同源——同一几何同时绘制填充与描边，
    ///   空心化/注墨只是同一轮廓的墨量渐变（FillOpacity 与 StrokeOpacity 此消彼长），
    ///   形状全程不动，不可能再跳。
    ///
    /// 【怎么用】
    ///   <code>
    ///   &lt;views:MoonPhaseGlyph x:Name="MoonPhase" Width="14" Height="14"
    ///                           Fill="..." Stroke="..." StrokeThickness="2.2"
    ///                           Phase="1" FillOpacity="0" StrokeOpacity="1"/&gt;
    ///   </code>
    ///   静态 = Phase=1 + FillOpacity=0 + StrokeOpacity=1（线描月牙）；
    ///   动画 = <see cref="PlayPhaseAsync"/> 驱动"圆 ↔ 缺"，<see cref="PlayInkAsync"/> 驱动"实心 ↔ 空心"。
    ///   通常由 <see cref="KxThemeSwitchButton"/> 内部使用，宿主不需要直接创建它。
    ///
    /// 【实现要点】
    ///   · Phase / FillOpacity / StrokeOpacity 都是依赖属性 + AffectsRender，用 DoubleAnimation 驱动；
    ///   · 咬洞圆用 <see cref="CombinedGeometry"/>(Exclude) 做差集——纯渲染，不参与命中；
    ///   · 描边宽度按 24 单位坐标系换算（2.2 单位 ≈ 14px 下的 1.28px，与 XAML Path 一致）；
    ///   · 控件不碰主题；颜色由 Fill/Stroke 绑定，Opacity 由调用方或 XAML 触发器控制。
    ///
    /// 【跨框架注意（net472 + net8.0-windows 双目标）】
    ///   net472 没有 <c>Math.Clamp</c>，所以内部统一用 <see cref="Clamp01"/>，
    ///   不要顺手改成 Math.Clamp——会让 net472 目标编译失败。
    /// </summary>
    public sealed class MoonPhaseGlyph : FrameworkElement
    {
        // 设计稿 24 单位坐标系下的固定几何（与 XAML 线描月亮的路径参数一致）：
        // 外圆 R9；咬洞圆 R7；Phase=1 时咬洞圆心距外圆圆心 √(3.37²+3.37²)=4.77。
        private const double DesignSize = 24.0;
        private const double MoonRadius = 9.0;
        private const double BiteRadius = 7.0;
        private const double BiteOffset = 4.77;
        private const double Diagonal = 0.7071;

        /// <summary>月相进度：0 = 满月（咬洞圆完全在外），1 = 月牙（咬洞圆错位到右上）。</summary>
        public static readonly DependencyProperty PhaseProperty = DependencyProperty.Register(
            nameof(Phase), typeof(double), typeof(MoonPhaseGlyph),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>月亮填充色。通常绑到按钮的 Foreground，跟随主题。</summary>
        public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
            nameof(Fill), typeof(Brush), typeof(MoonPhaseGlyph),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>月亮描边色。与 <see cref="Fill"/> 同色即可，实心/空心只靠两个 Opacity 切换。</summary>
        public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
            nameof(Stroke), typeof(Brush), typeof(MoonPhaseGlyph),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>描边宽度，语义是设计稿 24 单位坐标系下的值（2.2 与 XAML Path 一致）。</summary>
        public static readonly DependencyProperty StrokeThicknessProperty = DependencyProperty.Register(
            nameof(StrokeThickness), typeof(double), typeof(MoonPhaseGlyph),
            new FrameworkPropertyMetadata(2.2, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>填充不透明度：0 = 纯线描，1 = 实心。</summary>
        public static readonly DependencyProperty FillOpacityProperty = DependencyProperty.Register(
            nameof(FillOpacity), typeof(double), typeof(MoonPhaseGlyph),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>描边不透明度：与 <see cref="FillOpacity"/> 互补（0 = 无描边，1 = 线描）。</summary>
        public static readonly DependencyProperty StrokeOpacityProperty = DependencyProperty.Register(
            nameof(StrokeOpacity), typeof(double), typeof(MoonPhaseGlyph),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsRender));

        /// <summary>月相进度（0..1），超出范围按 0/1 钳制。</summary>
        public double Phase
        {
            get => (double)GetValue(PhaseProperty);
            set => SetValue(PhaseProperty, value);
        }

        /// <summary>月亮填充色。</summary>
        public Brush? Fill
        {
            get => (Brush?)GetValue(FillProperty);
            set => SetValue(FillProperty, value);
        }

        /// <summary>月亮描边色。</summary>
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

        /// <summary>填充不透明度（0..1）。</summary>
        public double FillOpacity
        {
            get => (double)GetValue(FillOpacityProperty);
            set => SetValue(FillOpacityProperty, value);
        }

        /// <summary>描边不透明度（0..1）。</summary>
        public double StrokeOpacity
        {
            get => (double)GetValue(StrokeOpacityProperty);
            set => SetValue(StrokeOpacityProperty, value);
        }

        /// <summary>
        /// 只驱动月相（Phase）：从 <paramref name="fromPhase"/> 平滑过渡到 <paramref name="toPhase"/>，
        /// 结束时用 <see cref="FillBehavior.HoldEnd"/> 保持终态，由调用方决定何时淡出/复位。
        /// 透明度与"实心/空心"不在这里管——那两件事分别属于 Opacity 与 <see cref="PlayInkAsync"/>。
        /// </summary>
        /// <param name="seconds">本段时长（秒），小于 0.05 按 0.05 处理。</param>
        /// <param name="fromPhase">起始月相：0 = 满月，1 = 月牙。</param>
        /// <param name="toPhase">结束月相：0 = 满月，1 = 月牙。</param>
        public async Task PlayPhaseAsync(double seconds, double fromPhase, double toPhase)
        {
            double total = Math.Max(0.05, seconds);
            var duration = TimeSpan.FromSeconds(total);
            double from = Clamp01(fromPhase);
            double to = Clamp01(toPhase);

            // 先清旧动画再赋起点，避免上一轮的 HoldEnd 帧盖住新动画第一帧。
            BeginAnimation(PhaseProperty, null);
            Phase = from;

            BeginAnimation(
                PhaseProperty,
                new DoubleAnimation(from, to, duration)
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut },
                    FillBehavior = FillBehavior.HoldEnd
                });

            await Task.Delay(duration);
        }

        /// <summary>
        /// 驱动"实心程度"：<see cref="FillOpacity"/> 从 <paramref name="fromFill"/> 过渡到
        /// <paramref name="toFill"/>，<see cref="StrokeOpacity"/> 同步取互补值（1 − 填充）。
        ///
        /// 这是"线描 ↔ 实心"唯一正确的做法：同一几何、同一轮廓，只换墨量。
        /// 两个不透明度加起来恒为 1，所以图形总墨量不变，视觉上是"墨从线里渗出来 / 收回去"，
        /// 而不是一个实心图形淡出、一个空心图形淡入（2026-11-30 用户反馈的跳变根因）。
        /// </summary>
        /// <param name="seconds">本段时长（秒），小于 0.05 按 0.05 处理。</param>
        /// <param name="fromFill">起始填充不透明度（0 = 线描，1 = 实心）。</param>
        /// <param name="toFill">结束填充不透明度（0 = 线描，1 = 实心）。</param>
        public async Task PlayInkAsync(double seconds, double fromFill, double toFill)
        {
            double total = Math.Max(0.05, seconds);
            var duration = TimeSpan.FromSeconds(total);
            double from = Clamp01(fromFill);
            double to = Clamp01(toFill);

            BeginAnimation(FillOpacityProperty, null);
            BeginAnimation(StrokeOpacityProperty, null);
            FillOpacity = from;
            StrokeOpacity = 1 - from;

            var ease = new QuadraticEase { EasingMode = EasingMode.EaseInOut };
            BeginAnimation(
                FillOpacityProperty,
                new DoubleAnimation(from, to, duration) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
            BeginAnimation(
                StrokeOpacityProperty,
                new DoubleAnimation(1 - from, 1 - to, duration) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });

            await Task.Delay(duration);
        }

        /// <summary>
        /// 复位成"静态线描月牙"：Phase=1、纯描边、无填充，并把 Opacity 交还给 XAML 主题触发器
        /// （浅色主题显示月亮，深色主题隐藏）。动画结束后统一调用，下一轮从干净状态开始。
        /// </summary>
        public void Reset()
        {
            BeginAnimation(PhaseProperty, null);
            BeginAnimation(FillOpacityProperty, null);
            BeginAnimation(StrokeOpacityProperty, null);
            BeginAnimation(OpacityProperty, null);
            ClearValue(OpacityProperty);   // 清掉动画期间留下的本地值，让 Style 触发器接管
            Phase = 1;
            FillOpacity = 0;
            StrokeOpacity = 1;
        }

        /// <summary>
        /// 按设计稿 24 单位坐标系绘制：满月与咬洞圆做差集得到月牙，
        /// 再分别以 <see cref="FillOpacity"/> 和 <see cref="StrokeOpacity"/> 绘制填充与描边。
        /// 所有坐标先乘 <c>size / 24</c> 再落到实际像素，保证任意尺寸下轮廓比例不变。
        /// </summary>
        protected override void OnRender(DrawingContext dc)
        {
            double size = Math.Min(ActualWidth, ActualHeight);
            if (size <= 0)
                return;

            double scale = size / DesignSize;
            double cx = size / 2;
            double cy = size / 2;
            double radius = MoonRadius * scale;
            double biteRadius = BiteRadius * scale;
            double progress = Clamp01(Phase);

            // 咬洞圆心距：Phase=1 → 4.77（月牙）；Phase=0 → 外圆+咬洞+0.5 余量（完全移出，满月）。
            // 留 0.5 余量避免两圆相切时 Exclude 产生退化几何。
            double near = BiteOffset * scale;
            double far = (MoonRadius + BiteRadius + 0.5) * scale;
            double distance = far + (near - far) * progress;

            // 开口朝右上（与设计稿线描月亮的缺口方向一致）。
            double bx = cx + distance * Diagonal;
            double by = cy - distance * Diagonal;

            var fullMoon = new EllipseGeometry(new Point(cx, cy), radius, radius);
            var bite = new EllipseGeometry(new Point(bx, by), biteRadius, biteRadius);

            // Exclude：满月 - 咬洞 = 月牙。GeometryCombineMode 的 Exclude 就是差集。
            var crescent = new CombinedGeometry(GeometryCombineMode.Exclude, fullMoon, bite);

            // 填充与描边是同一轮廓的两层墨：动画期间一个涨、一个消，轮廓始终不变。
            var fill = Fill;
            double fillOpacity = Clamp01(FillOpacity);
            if (fill != null && fillOpacity > 0)
            {
                dc.PushOpacity(fillOpacity);
                dc.DrawGeometry(fill, null, crescent);
                dc.Pop();
            }

            var stroke = Stroke;
            double strokeOpacity = Clamp01(StrokeOpacity);
            double thickness = StrokeThickness * scale;
            if (stroke != null && strokeOpacity > 0 && thickness > 0)
            {
                var pen = new Pen(stroke, thickness)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                };
                dc.PushOpacity(strokeOpacity);
                dc.DrawGeometry(null, pen, crescent);
                dc.Pop();
            }
        }

        /// <summary>把 0..1 之外的值钳到边界（net472 没有 Math.Clamp，故手写）。</summary>
        private static double Clamp01(double value)
        {
            if (value < 0) return 0;
            if (value > 1) return 1;
            return value;
        }
    }
}
