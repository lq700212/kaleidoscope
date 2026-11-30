using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// KxWaterRippleLayer —— 背景水波装饰层【V2.5.1】。
///
/// 【干什么】
///   两层效果，全部由 <see cref="OnRender"/> 自绘（不生成成百上千个 Ellipse 控件）：
///   ① 常驻水波：以控件右下角为圆心，4 圈圆环按 12 秒周期向外扩散，
///      中段最亮、两端淡出，像水面在缓慢呼吸；
///   ② 点击浪花：调用 <see cref="Splash"/> 后，从点击点扩散 3 圈扁椭圆涟漪
///      （主环 + 内缘水光）、一道扫过的水光弧、中心落下的水滴，以及 6 颗
///      带拖尾、受重力回落的小水珠。0.28 秒冷却，连点不会刷屏。
///
/// 【为什么自绘而不是 Storyboard + 一堆 Ellipse】
///   · 波纹是"连续相位变化"（半径、透明度同时变），Storyboard 要为每圈写关键帧、
///     错开 BeginTime，改一次周期得同步改 4 处；自绘只有一个公式。
///   · 点击浪花是动态生成的，临时 Ellipse 还要写"动画结束移除"，自绘用列表 +
///     到期清理更干净，也不会在视觉树里留垃圾。
///   · 控件只占背景一块，每帧画十来个椭圆的开销远小于创建/销毁控件的开销。
///
/// 【怎么用】
///   放到背景 Grid 的最底层（在静态装饰之后、正文之前），三个 Brush 依赖属性
///   由宿主用 DynamicResource 注入，主题切换自动重绘；控件本身
///   <see cref="UIElement.IsHitTestVisible"/> = false，点击由父级有背景的元素转发：
///   <code>
///   &lt;Border Background="{DynamicResource Brush.BrandPanel}"
///           MouseLeftButtonDown="OnBrandAreaMouseDown"&gt;
///       &lt;Grid ClipToBounds="True"&gt;
///           &lt;ui:KxWaterRippleLayer x:Name="BrandRipples"
///                   RingBrush="{DynamicResource Brush.PrimaryLine}"
///                   SplashBrush="{DynamicResource Brush.Primary}"
///                   HighlightBrush="{DynamicResource Brush.OnPrimary}"/&gt;
///       &lt;/Grid&gt;
///   &lt;/Border&gt;
///   ...
///   private void OnBrandAreaMouseDown(object sender, MouseButtonEventArgs e)
///       =&gt; BrandRipples.Splash(e.GetPosition(BrandRipples));
///   </code>
///
/// 【性能与生命周期】
///   Loaded / 可见时订阅 CompositionTarget.Rendering 逐帧重绘，Unloaded / 隐藏时
///   立刻退订，不留后台动画。没有点击浪花时常驻水波按 30fps 重绘（12 秒才走一圈，
///   肉眼分辨不出）；有浪花时恢复全帧率，保证水珠和涟漪顺滑。
/// </summary>
public sealed class KxWaterRippleLayer : FrameworkElement
{
    /// <summary>常驻水波颜色。建议给主色的低透明度变体（如宿主 Brush.PrimaryLine）。</summary>
    public static readonly DependencyProperty RingBrushProperty = DependencyProperty.Register(
        nameof(RingBrush), typeof(Brush), typeof(KxWaterRippleLayer),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>点击涟漪的主色。建议给宿主主色（如 Brush.Primary）。</summary>
    public static readonly DependencyProperty SplashBrushProperty = DependencyProperty.Register(
        nameof(SplashBrush), typeof(Brush), typeof(KxWaterRippleLayer),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>浪花高光色（水珠 / 中心水滴 / 水光弧）。建议给主色上的前景色（通常是白色）。</summary>
    public static readonly DependencyProperty HighlightBrushProperty = DependencyProperty.Register(
        nameof(HighlightBrush), typeof(Brush), typeof(KxWaterRippleLayer),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>常驻水波一圈走完的周期（秒）。6 圈相位各差 1/6 周期。</summary>
    private const double AmbientPeriodSeconds = 11.0;

    /// <summary>常驻水波圈数：6 圈才能让"整块水面"都有波纹在走，少于 4 圈会显得空。</summary>
    private const int AmbientRingCount = 6;

    /// <summary>常驻水波起始半径（像素），从右下角静态装饰圆附近起波。</summary>
    private const double AmbientStartRadius = 150;

    /// <summary>常驻水波扩散距离（像素）：150 → 1050，覆盖整个品牌区对角线。</summary>
    private const double AmbientTravel = 900;

    /// <summary>常驻水波峰值不透明度（还会再乘 Brush 自身的 alpha，实际很淡）。</summary>
    private const double AmbientPeakOpacity = 0.95;

    /// <summary>波光碎点数量：铺满品牌区，让"整个水面"都有细碎反光在闪。</summary>
    private const int GlimmerCount = 24;

    /// <summary>点击浪花从落下到完全散尽的总时长（秒），超过即可从列表移除。</summary>
    private const double SplashLifeSeconds = 1.7;

    /// <summary>两次点击浪花的最小间隔（秒）：防止用户连续点击把画面刷成一片。</summary>
    private const double SplashCooldownSeconds = 0.28;

    /// <summary>同时存在的浪花组上限，超出时淘汰最旧的一组。</summary>
    private const int MaxConcurrentSplashes = 6;

    /// <summary>水面的纵向透视压缩：涟漪画成正圆像雷达，压扁成椭圆才像俯视的水面。</summary>
    private const double PerspectiveScaleY = 0.68;

    /// <summary>水珠数量：6 颗足以形成"溅起"的观感，再多就乱。</summary>
    private const int DropletCount = 6;

    /// <summary>水珠存活时长（秒）。</summary>
    private const double DropletLifeSeconds = 0.9;

    /// <summary>水珠重力加速度（像素/秒²），调小一点让回落更慢、更飘逸。</summary>
    private const double DropletGravity = 330;

    /// <summary>逐帧时钟：用单调时钟而不是 DateTime.Now，避免系统改时间导致动画跳变。</summary>
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>当前存活的点击浪花（每组包含点击点、起始时间、随机相位）。</summary>
    private readonly List<SplashState> _splashes = new();

    /// <summary>CompositionTarget.Rendering 是否已订阅，保证重复 Loaded 不会重复挂。</summary>
    private bool _renderingHooked;

    /// <summary>上一次点击浪花的时间戳（秒），用于冷却判断。</summary>
    private double _lastSplashAt = double.NegativeInfinity;

    /// <summary>帧计数：没有浪花时用来隔帧重绘（30fps 足够常驻水波）。</summary>
    private int _frame;

    /// <summary>水面反光画刷（大范围径向渐变），主题主色变化时重建。</summary>
    private RadialGradientBrush? _sheenBrush;

    /// <summary>当前水面反光画刷对应的主色，用来判断是否需要重建。</summary>
    private Color _sheenColor;

    /// <summary>波光碎点的固定分布（构造时按确定性伪随机生成，不随帧变化）。</summary>
    private readonly Glimmer[] _glimmers = CreateGlimmers(GlimmerCount);

    /// <summary>三层涟漪的节奏参数（延迟、时长、最大半径、线宽），固定不变。</summary>
    private static readonly RippleSpec[] RippleSpecs =
    {
        new RippleSpec(0.00, 0.80, 105, 2.2),
        new RippleSpec(0.10, 1.00, 170, 1.8),
        new RippleSpec(0.22, 1.20, 240, 1.4)
    };

    public KxWaterRippleLayer()
    {
        // 装饰层不参与命中测试：点击统一由父级转发，避免挡住正文/拖动窗口。
        IsHitTestVisible = false;
        SnapsToDevicePixels = false;

        Loaded += (_, _) => HookRendering();
        Unloaded += (_, _) => UnhookRendering();
        IsVisibleChanged += (_, _) =>
        {
            if (IsVisible) HookRendering();
            else UnhookRendering();
        };
    }

    /// <summary>常驻水波颜色。</summary>
    public Brush? RingBrush
    {
        get => (Brush?)GetValue(RingBrushProperty);
        set => SetValue(RingBrushProperty, value);
    }

    /// <summary>点击涟漪主色。</summary>
    public Brush? SplashBrush
    {
        get => (Brush?)GetValue(SplashBrushProperty);
        set => SetValue(SplashBrushProperty, value);
    }

    /// <summary>浪花高光色（水珠 / 中心水滴 / 水光弧）。</summary>
    public Brush? HighlightBrush
    {
        get => (Brush?)GetValue(HighlightBrushProperty);
        set => SetValue(HighlightBrushProperty, value);
    }

    /// <summary>
    /// 在指定位置（本控件坐标）激起一组浪花。
    /// 冷却期内的重复调用会被忽略；坐标由调用方从鼠标事件取，不要用屏幕坐标。
    /// </summary>
    public void Splash(Point position)
    {
        double now = _clock.Elapsed.TotalSeconds;
        if (now - _lastSplashAt < SplashCooldownSeconds)
            return;

        _lastSplashAt = now;
        // 相位用时间做伪随机：每次点击的水珠飞散角度不同，且不用 Random（可复现、无锁）。
        // 主色先提亮 28%：品牌区本身就是暖橙渐变，直接用原色画涟漪对比度太低，
        // 提亮后仍属同一色相，主题切换（深色/浅色）也自然跟随。
        var accent = SplashBrush == null ? null : Lighten(SplashBrush, 0.28);
        _splashes.Add(new SplashState(position, now, (now * 1.7) % (Math.PI * 2), accent));
        if (_splashes.Count > MaxConcurrentSplashes)
            _splashes.RemoveAt(0);

        // 常驻动画本来就在逐帧重绘；这里显式请求一次，保证点击立即出第一帧。
        InvalidateVisual();
    }

    /// <summary>逐帧请求重绘（CompositionTarget.Rendering 与屏幕刷新同步，比 DispatcherTimer 顺滑）。</summary>
    private void OnRendering(object? sender, EventArgs e)
    {
        _frame++;

        // 没有点击浪花时 30fps 足够（常驻水波 12 秒才走一圈）；
        // 有浪花时全帧率，水珠和涟漪才顺滑。
        if (_splashes.Count == 0 && (_frame & 1) == 1)
            return;

        InvalidateVisual();
    }

    private void HookRendering()
    {
        if (_renderingHooked) return;
        CompositionTarget.Rendering += OnRendering;
        _renderingHooked = true;
    }

    private void UnhookRendering()
    {
        if (!_renderingHooked) return;
        CompositionTarget.Rendering -= OnRendering;
        _renderingHooked = false;
    }

    /// <summary>
    /// 每帧绘制：先画常驻水波（最底层），再画点击浪花（压在波纹上）。
    /// 画刷为空时直接跳过，避免主题资源未就绪时画出黑边。
    /// </summary>
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 0 || ActualHeight <= 0)
            return;

        double now = _clock.Elapsed.TotalSeconds;
        DrawWaterSheen(dc, now);   // 最底层：大范围水面反光，缓慢游走
        DrawAmbientRings(dc, now); // 中层：6 圈常驻水波，铺满整个区域
        DrawGlimmers(dc, now);     // 上层：波光碎点，细碎闪烁
        DrawSplashes(dc, now);     // 最上层：点击浪花
    }

    /// <summary>
    /// 水面反光：一块很大的径向渐变光斑，沿 Lissajous 曲线在品牌区里缓慢游走。
    /// 它是"整块区域都在动"的底子——水波是线，光斑是面；只有线会显得空，
    /// 有了缓慢漂移的亮部，静止看也像阳光落在水面上。
    /// </summary>
    private void DrawWaterSheen(DrawingContext dc, double now)
    {
        if (SplashBrush is not SolidColorBrush solid)
            return;

        if (_sheenBrush == null || _sheenColor != solid.Color)
        {
            _sheenColor = solid.Color;
            // 中心 12% 主色 → 边缘全透明；alpha 写死很小，大面积铺开也不会脏。
            var sheen = new RadialGradientBrush
            {
                GradientOrigin = new Point(0.5, 0.5),
                Center = new Point(0.5, 0.5),
                RadiusX = 0.5,
                RadiusY = 0.5,
                MappingMode = BrushMappingMode.RelativeToBoundingBox
            };
            sheen.GradientStops.Add(new GradientStop(
                Color.FromArgb(30, solid.Color.R, solid.Color.G, solid.Color.B), 0));
            sheen.GradientStops.Add(new GradientStop(
                Color.FromArgb(0, solid.Color.R, solid.Color.G, solid.Color.B), 1));
            sheen.Freeze();
            _sheenBrush = sheen;
        }

        // 横向与纵向用不同频率：轨迹不会重复成一条直线，像反光在水面上随意漂。
        double cx = ActualWidth * 0.50 + Math.Sin(now * 0.11) * ActualWidth * 0.34;
        double cy = ActualHeight * 0.44 + Math.Cos(now * 0.083) * ActualHeight * 0.30;
        double radius = Math.Min(ActualWidth, ActualHeight) * 0.62;

        dc.PushOpacity(0.55);
        dc.DrawEllipse(_sheenBrush, null, new Point(cx, cy), radius, radius * 0.82);
        dc.Pop();
    }

    /// <summary>
    /// 波光碎点：铺满整个品牌区的细小亮点，每个有独立相位与频率，像阳光在水面碎成
    /// 一闪一闪的鳞光。位置固定、只做明灭，所以不会"满屏乱飞"，安静但有生气。
    /// </summary>
    private void DrawGlimmers(DrawingContext dc, double now)
    {
        if (RingBrush is not { } ring)
            return;

        for (int i = 0; i < _glimmers.Length; i++)
        {
            var glimmer = _glimmers[i];
            double twinkle = Math.Sin(now * glimmer.Speed + glimmer.Phase);
            if (twinkle <= 0)
                continue; // 一半时间暗着，闪烁才有节奏

            double alpha = 0.10 + 0.55 * twinkle * twinkle;
            double radius = glimmer.Radius * (0.7 + 0.5 * twinkle);
            dc.PushOpacity(alpha);
            dc.DrawEllipse(ring, null,
                new Point(glimmer.XRatio * ActualWidth, glimmer.YRatio * ActualHeight),
                radius, radius);
            dc.Pop();
        }
    }

    /// <summary>
    /// 生成波光碎点的固定分布。用黄金分割比例的确定性伪随机，不用 Random：
    /// 每次启动分布一致（截图回归可复现），点与点之间也足够散，不会挤成一团。
    /// </summary>
    private static Glimmer[] CreateGlimmers(int count)
    {
        var glimmers = new Glimmer[count];
        for (int i = 0; i < count; i++)
        {
            double x = (i * 0.61803398875 + 0.07) % 1.0;
            double y = (i * 0.38196601125 + 0.13) % 1.0;
            double phase = (i * 1.7) % (Math.PI * 2);
            double radius = 1.0 + i % 3 * 0.55;
            double speed = 0.55 + i % 5 * 0.18;
            glimmers[i] = new Glimmer(x, y, phase, radius, speed);
        }
        return glimmers;
    }

    /// <summary>
    /// 常驻水波：圆心固定在右下角内侧 92px（与宿主静态同心圆同一视觉中心），
    /// 半径从 150 扩散到 1050，透明度按 sin(π·phase) 先亮后灭；
    /// 6 圈相位各差 1/6 周期，任意时刻整个品牌区都有波纹在走。
    /// </summary>
    private void DrawAmbientRings(DrawingContext dc, double now)
    {
        if (RingBrush is not { } ringBrush)
            return;

        var center = new Point(ActualWidth - 92, ActualHeight - 92);
        var pen = new Pen(ringBrush, 1.0);

        for (int i = 0; i < AmbientRingCount; i++)
        {
            // phase 落在 0~1：0 = 刚出生（半径最小、透明），0.5 = 最亮，1 = 散尽。
            double phase = (now / AmbientPeriodSeconds + (double)i / AmbientRingCount) % 1.0;
            double radius = AmbientStartRadius + phase * AmbientTravel;
            double opacity = AmbientPeakOpacity * Math.Sin(Math.PI * phase);
            if (opacity <= 0.012)
                continue;

            dc.PushOpacity(opacity);
            dc.DrawEllipse(null, pen, center, radius, radius);
            dc.Pop();
        }
    }

    /// <summary>逐组画点击浪花；过期的组在这里顺手移除，避免列表无限增长。</summary>
    private void DrawSplashes(DrawingContext dc, double now)
    {
        for (int i = _splashes.Count - 1; i >= 0; i--)
        {
            var splash = _splashes[i];
            double age = now - splash.Start;
            if (age >= SplashLifeSeconds)
            {
                _splashes.RemoveAt(i);
                continue;
            }

            DrawSplash(dc, splash, age);
        }
    }

    /// <summary>
    /// 画一组浪花。四层按时间错开：
    /// 中心水滴（0~0.34s）→ 三层涟漪（0~1.42s）→ 水光弧（0~0.62s）→ 水珠（0~0.9s）。
    /// </summary>
    private void DrawSplash(DrawingContext dc, SplashState splash, double age)
    {
        var center = splash.Center;

        // ① 水面压痕：点击处先出现一个很淡的扁椭圆，像水被轻轻压下又弹起。
        //    它填在第一帧里，解决"点击后前 0.1 秒屏幕上什么都没有"的空窗感。
        if (HighlightBrush is { } pressBrush && age < 0.5)
        {
            double p = age / 0.5;
            double rx = 22 + EaseOutCubic(p) * 58;
            double ry = rx * PerspectiveScaleY;
            dc.PushOpacity(0.16 * (1 - p) * (1 - p));
            dc.DrawEllipse(pressBrush, null, center, rx, ry);
            dc.Pop();
        }

        // ② 中心水滴：前 0.10s 从上方 26px 落下（纵向拉长），落点后压扁扩散消失。
        //    这一笔是"水花"的起点，没有它涟漪会像凭空出现。
        if (HighlightBrush is { } highlight && age < 0.34)
        {
            const double fallDuration = 0.10;
            if (age < fallDuration)
            {
                double fall = age / fallDuration;
                double y = center.Y - 26 * (1 - fall);
                double rx = 3.0 + 1.5 * fall;
                double ry = 3.0 + 5.0 * (1 - fall);
                dc.PushOpacity(0.95);
                dc.DrawEllipse(highlight, null, new Point(center.X, y), rx, ry);
                dc.Pop();
            }
            else
            {
                double p = (age - fallDuration) / (0.34 - fallDuration);
                double rx = 4.5 + 9 * EaseOutCubic(p);
                double ry = rx * (0.5 + 0.2 * p);
                dc.PushOpacity(0.9 * (1 - p));
                dc.DrawEllipse(highlight, null, center, rx, ry);
                dc.Pop();
            }
        }

        // ③ 涟漪：整体压扁成椭圆（水面透视）。每圈 = 主环 + 内缘一道细高光，
        //    高光模拟水面折射的亮边，比纯色圆环更像水。
        if ((splash.Accent ?? SplashBrush) is { } splashBrush)
        {
            dc.PushTransform(new ScaleTransform(1, PerspectiveScaleY, center.X, center.Y));

            for (int i = 0; i < RippleSpecs.Length; i++)
            {
                var spec = RippleSpecs[i];
                double t = (age - spec.Delay) / spec.Duration;
                if (t < 0 || t > 1)
                    continue;

                double radius = 6 + EaseOutCubic(t) * spec.MaxRadius;
                double alpha = (1 - t) * (1 - t) * 0.8;
                double width = spec.Width * (1 - 0.4 * t);

                dc.PushOpacity(alpha);
                dc.DrawEllipse(null, new Pen(splashBrush, width), center, radius, radius);
                dc.Pop();

                if (HighlightBrush is { } halo && radius > 8)
                {
                    dc.PushOpacity(alpha * 0.7);
                    dc.DrawEllipse(null, new Pen(halo, 0.9), center, radius - 2.2, radius - 2.2);
                    dc.Pop();
                }
            }

            dc.Pop();
        }

        // ④ 水光弧：从点击点扫过的一道弧线（不是整圈），起始角随每次点击变化。
        //    整圈涟漪偏"雷达"，一段弧才像水面反光被搅动。
        if (HighlightBrush is { } arcBrush && age < 0.62)
        {
            double p = age / 0.62;
            double radius = 34 + EaseOutCubic(p) * 158;
            double alpha = 0.55 * (1 - p) * (1 - p);
            if (alpha > 0.01)
            {
                dc.PushTransform(new ScaleTransform(1, PerspectiveScaleY, center.X, center.Y));
                dc.PushOpacity(alpha);
                dc.DrawGeometry(null, new Pen(arcBrush, 1.6),
                    BuildArc(center, radius, splash.Seed + p * 0.9, Math.PI * 0.62));
                dc.Pop();
                dc.Pop();
            }
        }

        // ⑤ 水珠：沿径向抛出、向上偏置 + 重力回落；奇偶交替主色/白色高光，
        //    浅色和深色主题下都能看清。每颗带 30ms 拖尾，避免像静止的小点。
        for (int i = 0; i < DropletCount; i++)
        {
            double t = age - i * 0.018;
            if (t < 0 || t > DropletLifeSeconds)
                continue;

            double angle = splash.Seed + i * Math.PI / 3;
            double speed = 92 + i % 3 * 24;
            double vx = Math.Cos(angle) * speed;
            double vy = Math.Sin(angle) * speed * 0.5 - 104;

            var position = Projectile(center, vx, vy, t);
            double life = 1 - t / DropletLifeSeconds;
            double radius = (2.0 + i % 3 * 0.6) * life;
            if (radius <= 0.15)
                continue;

            Brush? brush = i % 2 == 0 ? (splash.Accent ?? SplashBrush ?? HighlightBrush) : HighlightBrush;
            if (brush is null)
                continue;

            if (t > 0.03)
            {
                var previous = Projectile(center, vx, vy, t - 0.03);
                dc.PushOpacity(0.4 * life);
                dc.DrawLine(new Pen(brush, Math.Max(0.6, radius * 0.8)), previous, position);
                dc.Pop();
            }

            dc.PushOpacity(0.95 * life);
            dc.DrawEllipse(brush, null, position, radius, radius);
            dc.Pop();

            // 水珠落回水面：0.66s 起在落点激起一圈很小的椭圆涟漪（只画隔颗，避免乱）。
            if (i % 2 == 0 && age > 0.66 && age < 0.90 && HighlightBrush is { } landingBrush)
            {
                double p = (age - 0.66) / 0.24;
                var landing = Projectile(center, vx, vy, 0.66);
                double ringRadius = 4 + EaseOutCubic(p) * 12;
                dc.PushOpacity(0.30 * (1 - p));
                dc.DrawEllipse(null, new Pen(landingBrush, 0.8),
                    landing, ringRadius, ringRadius * PerspectiveScaleY);
                dc.Pop();
            }
        }
    }

    /// <summary>水珠的抛物线位置：水平匀速 + 垂直受重力，时间单位秒。</summary>
    private static Point Projectile(Point origin, double vx, double vy, double t)
        => new(origin.X + vx * t, origin.Y + vy * t + 0.5 * DropletGravity * t * t);

    /// <summary>三次缓出：起步快、尾段慢，涟漪边缘看起来像在水面上摊开。</summary>
    private static double EaseOutCubic(double t) => 1 - Math.Pow(1 - t, 3);

    /// <summary>
    /// 颜色向白色混合（提亮），用于涟漪主色。不做 HSL 变换——与主题色板的观感偏差最小。
    /// 非纯色刷原样返回（重建渐变刷代价不值，而且涟漪只是短暂特效）。
    /// </summary>
    private static Brush Lighten(Brush brush, double mix)
    {
        if (brush is not SolidColorBrush solid) return brush;
        var c = solid.Color;
        var lightened = Color.FromRgb(
            (byte)Math.Round(c.R + (255 - c.R) * mix),
            (byte)Math.Round(c.G + (255 - c.G) * mix),
            (byte)Math.Round(c.B + (255 - c.B) * mix));
        var clone = new SolidColorBrush(lightened);
        clone.Freeze();
        return clone;
    }

    /// <summary>构建一段圆弧几何（角度用弧度），用于水光弧。</summary>
    private static StreamGeometry BuildArc(Point center, double radius, double startRadians, double sweepRadians)
    {
        var start = new Point(
            center.X + radius * Math.Cos(startRadians),
            center.Y + radius * Math.Sin(startRadians));
        var end = new Point(
            center.X + radius * Math.Cos(startRadians + sweepRadians),
            center.Y + radius * Math.Sin(startRadians + sweepRadians));

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(start, isFilled: false, isClosed: false);
            ctx.ArcTo(end, new Size(radius, radius), 0,
                sweepRadians > Math.PI, SweepDirection.Clockwise,
                isStroked: true, isSmoothJoin: false);
        }
        geometry.Freeze();
        return geometry;
    }

    /// <summary>一组点击浪花的出生信息：位置、时间戳、随机相位（让每次水珠方向不同）。</summary>
    private readonly struct SplashState
    {
        public SplashState(Point center, double start, double seed, Brush? accent)
        {
            Center = center;
            Start = start;
            Seed = seed;
            Accent = accent;
        }

        /// <summary>点击点在控件内的坐标。</summary>
        public Point Center { get; }

        /// <summary>浪花出生时间（秒，取自单调时钟）。</summary>
        public double Start { get; }

        /// <summary>随机相位（0~2π），让每次点击的水珠飞散角度不同。</summary>
        public double Seed { get; }

        /// <summary>本次浪花提亮后的主色（点击时算一次，避免每帧重建画刷）。</summary>
        public Brush? Accent { get; }
    }

    /// <summary>波光碎点的固定分布信息。</summary>
    private readonly struct Glimmer
    {
        public Glimmer(double xRatio, double yRatio, double phase, double radius, double speed)
        {
            XRatio = xRatio;
            YRatio = yRatio;
            Phase = phase;
            Radius = radius;
            Speed = speed;
        }

        /// <summary>横向位置（0~1，相对控件宽度）。</summary>
        public double XRatio { get; }

        /// <summary>纵向位置（0~1，相对控件高度）。</summary>
        public double YRatio { get; }

        /// <summary>闪烁相位（0~2π）。</summary>
        public double Phase { get; }

        /// <summary>基础半径（像素）。</summary>
        public double Radius { get; }

        /// <summary>闪烁角速度（弧度/秒）。</summary>
        public double Speed { get; }
    }

    /// <summary>一层涟漪的固定节奏参数。</summary>
    private readonly struct RippleSpec
    {
        public RippleSpec(double delay, double duration, double maxRadius, double width)
        {
            Delay = delay;
            Duration = duration;
            MaxRadius = maxRadius;
            Width = width;
        }

        /// <summary>相对点击时刻的出场延迟（秒）。</summary>
        public double Delay { get; }

        /// <summary>从出现到散尽的时长（秒）。</summary>
        public double Duration { get; }

        /// <summary>扩散到的最大半径（像素，压扁前）。</summary>
        public double MaxRadius { get; }

        /// <summary>起始线宽（像素）。</summary>
        public double Width { get; }
    }
}
