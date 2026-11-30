using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// KxWaterRippleLayer —— 背景水波装饰层【V2.5.3】。
///
/// 【干什么】全部由 <see cref="OnRender"/> 自绘：
///   ① 常驻水波：7 道波从 <see cref="OriginXRatio"/>/<see cref="OriginYRatio"/> 指定的原点
///      （默认右下角）持续向外扩散，半径从 0 长到覆盖全区域；
///   ② 波光：每道波脊沿切线排一串细长反光条（18 条）+ 3 处柔光，连成断续游走的亮弧；
///   ③ 水面反光：一条很淡的椭圆光带沿 Lissajous 轨迹缓慢漂移；
///   ④ 点击浪花：水面部分（中心压痕 + 3 道衰减波列 + 沿脊光斑）在压扁空间里，
///      水花部分（主水锥 + 左右水翼 + 抛物线水珠）在屏幕空间立起来。
///
/// 【为什么这么画（V2.5.3 实机迭代：无线电波 → 等高线 → 定稿）】
///   · 等距纯色完整圆环 = 雷达/无线电波。真实水波的关键是**光**：波峰是一条柔和亮脊，
///     沿圆周明暗断续，越往外波长越长、能量越弱。
///   · 每道波用环形 <see cref="RadialGradientBrush"/> 画横截面（透明→柔光→亮脊→余晖→透明），
///     相对映射让环带宽度随半径等比放大。
///   · 亮脊不描边——描边出来的永远是"线"，实机上像指纹。改用"光区 + 光斑簇"打断完整圆环。
///
/// 【怎么用】放到背景 Grid 最底层，两个 Brush 由宿主用 DynamicResource 注入，
/// 主题切换自动重绘；控件 IsHitTestVisible=false，点击由父级有背景的元素转发：
///   <code>
///   &lt;Border Background="{DynamicResource Brush.BrandPanel}"
///           MouseLeftButtonDown="OnBrandAreaMouseDown"&gt;
///       &lt;Grid ClipToBounds="True"&gt;
///           &lt;ui:KxWaterRippleLayer x:Name="BrandRipples"
///                   RingBrush="{DynamicResource Brush.PrimaryLine}"
///                   SplashBrush="{DynamicResource Brush.Primary}"/&gt;
///       &lt;/Grid&gt;
///   &lt;/Border&gt;
///   ...
///   private void OnBrandAreaMouseDown(object sender, MouseButtonEventArgs e)
///       =&gt; BrandRipples.Splash(e.GetPosition(BrandRipples));
///   </code>
///
/// 【性能与生命周期】
///   · 所有 Brush 主题变化时构建一次并 Freeze，逐帧绘制零 Freezable 分配（不 new Pen、不建几何）；
///   · 无浪花时 30fps，有浪花时全帧率；隐藏/卸载立即退订 CompositionTarget.Rendering；
///   · 系统关闭窗口动画时整层静止省电，但点击会强制播完这一次浪花再自动退订；控件不参与命中测试。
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

    /// <summary>
    /// 波心横向位置，0~1 相对控件宽度（默认 0.98，即贴着右下角——波从画面外涌进来，
    /// 用户看到的是"一道道波横扫过画面"，而不是画面中间有个圆心）。
    /// </summary>
    public static readonly DependencyProperty OriginXRatioProperty = DependencyProperty.Register(
        nameof(OriginXRatio), typeof(double), typeof(KxWaterRippleLayer),
        new FrameworkPropertyMetadata(0.98, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>波心纵向位置，0~1 相对控件高度（默认 0.98）。</summary>
    public static readonly DependencyProperty OriginYRatioProperty = DependencyProperty.Register(
        nameof(OriginYRatio), typeof(double), typeof(KxWaterRippleLayer),
        new FrameworkPropertyMetadata(0.98, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// 水面纵向透视压缩（默认 0.66）：正圆涟漪在正视图里像雷达，压扁成椭圆才像俯视水面。
    /// 0.5 更"远"，0.85 更"正对"，一般 0.6~0.7。
    /// </summary>
    public static readonly DependencyProperty PerspectiveProperty = DependencyProperty.Register(
        nameof(Perspective), typeof(double), typeof(KxWaterRippleLayer),
        new FrameworkPropertyMetadata(0.45, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>
    /// 整体强度（0~1.5，默认 0.85）。宿主背景深浅不同时用它调味，
    /// 不要为调浓淡去改宿主主题色（主题色还被按钮/线条复用）。
    /// </summary>
    public static readonly DependencyProperty IntensityProperty = DependencyProperty.Register(
        nameof(Intensity), typeof(double), typeof(KxWaterRippleLayer),
        new FrameworkPropertyMetadata(0.85, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>常驻水波一道波从原点扩散到最远端的周期（秒）。7 道波均分相位。</summary>
    private const double AmbientPeriodSeconds = 11.0;

    /// <summary>常驻波列数：7 道。12 道时相邻波脊只差 90px，整块背景像等高线/指纹。</summary>
    private const int AmbientWaveCount = 7;

    /// <summary>每条光带上的反光线条数（细长条，沿波脊切线方向）。</summary>
    private const int SparklesPerBand = 18;

    /// <summary>散落在水面各处、只明灭不乱飞的柔光数量。</summary>
    private const int SurfaceGlimmerCount = 18;

    /// <summary>常驻水波在原点附近的最小半径（像素）：再小环带就被抗锯齿吃掉了。</summary>
    private const double AmbientMinRadius = 6;

    /// <summary>点击浪花从落下到完全散尽的总时长（秒），超过即可从列表移除。</summary>
    private const double SplashLifeSeconds = 1.25;

    /// <summary>两次点击浪花的最小间隔（秒）：0.12 秒内连点只保留第一下，防止刷屏。</summary>
    private const double SplashCooldownSeconds = 0.12;

    /// <summary>点击涟漪的波列数（0s / 0.06s / 0.14s 依次起波）。</summary>
    private const int SplashWaveCount = 3;

    /// <summary>点击涟漪每道波脊上的碎光数量。</summary>
    private const int SplashSparklesPerWave = 4;

    /// <summary>落点水翼数量：主水锥两侧各两根向外倾斜的水丝，像水幕溅开。</summary>
    private const int SplashWingCount = 4;

    /// <summary>抛物线水珠数量：向斜上方抛出、受重力落回水面。</summary>
    private const int SplashDropletCount = 14;

    /// <summary>水花（冠状水柱 + 水珠）的总时长（秒）：要撑到涟漪明显扩散之后，否则读成"水花一闪就没了"。</summary>
    private const double SplashCrownSeconds = 0.95;

    /// <summary>水珠下落的重力（像素/秒²）：调大落得快，水花更"实"。</summary>
    private const double SplashGravity = 300;

    /// <summary>常驻水波没有点击时的目标帧率（10 秒一圈，30fps 看不出阶梯）。</summary>
    private const double IdleFps = 30;

    /// <summary>逐帧时钟：用单调时钟而不是 DateTime.Now，避免系统改时间导致动画跳变。</summary>
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    /// <summary>当前存活的点击浪花（每组包含落点、起始时间、随机相位）。</summary>
    private readonly List<SplashState> _splashes = new();

    /// <summary>波光鳞光的固定分布（构造时确定性生成，不随帧变化）。</summary>
    private readonly Glimmer[] _glimmers = CreateGlimmers(SurfaceGlimmerCount);

    /// <summary>常驻波的透视变换（复用实例，避免每帧 new；不 Freeze，因为圆心随尺寸变）。</summary>
    private readonly ScaleTransform _ambientTransform = new(1, 1);

    /// <summary>点击浪花的透视变换（独立实例：圆心是每次点击的落点）。</summary>
    private readonly ScaleTransform _splashTransform = new(1, 1);

    /// <summary>
    /// 反光条旋转用的复用实例。按"波序号 × 条序号"各配一个，
    /// 避免同一帧内多个 PushTransform 共用实例导致矩阵互相覆盖。
    /// </summary>
    private readonly RotateTransform[] _sparkleRotations = CreateRotations(AmbientWaveCount * SparklesPerBand);

    /// <summary>水珠旋转实例：让水滴沿飞行方向拉长，读成"溅起来的一颗水"。</summary>
    private readonly RotateTransform[] _dropletRotations = CreateRotations(SplashDropletCount);

    /// <summary>CompositionTarget.Rendering 是否已订阅，保证重复 Loaded 不会重复挂。</summary>
    private bool _renderingHooked;

    /// <summary>上一帧的时间戳（秒），用于按目标帧率门控。</summary>
    private double _lastFrameAt = double.NegativeInfinity;

    /// <summary>上一次点击浪花的时间戳（秒），用于冷却判断。</summary>
    private double _lastSplashAt = double.NegativeInfinity;

    /// <summary>常驻波脊的环形渐变刷（按 RingBrush 颜色 + 强度缓存，主题变化才重建）。</summary>
    private RadialGradientBrush? _ringRidge;

    /// <summary>点击波的环形渐变刷（按 SplashBrush 颜色缓存）。</summary>
    private RadialGradientBrush? _splashRidge;

    /// <summary>水面反光带（按 SplashBrush 颜色缓存，relative 径向渐变）。</summary>
    private RadialGradientBrush? _sheenBrush;

    /// <summary>碎光/鳞光的主色刷（SplashBrush 提亮，按颜色缓存）。</summary>
    private SolidColorBrush? _sparkleBrush;

    /// <summary>水花主体刷（主色实心：在浅米底上，水花只有比背景暗才看得见）。</summary>
    private SolidColorBrush? _sprayBrush;

    /// <summary>构建当前 _ringRidge 时用的 RingBrush 颜色；用于判断是否要重建。</summary>
    private Color _ringRidgeKey;

    /// <summary>构建当前 _ringRidge 时用的峰值 alpha；强度变化时也要重建。</summary>
    private double _ringRidgePeak = double.NaN;

    /// <summary>构建当前 _splashRidge 时用的 SplashBrush 颜色。</summary>
    private Color _splashRidgeKey;

    /// <summary>构建当前 _sheenBrush 时用的 SplashBrush 颜色。</summary>
    private Color _sheenBrushKey;

    /// <summary>构建当前 _sparkleBrush 时用的 SplashBrush 颜色。</summary>
    private Color _sparkleBrushKey;

    /// <summary>构建当前 _sprayBrush 时用的 SplashBrush 颜色。</summary>
    private Color _sprayBrushKey;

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

    /// <summary>波心横向位置（0~1）。</summary>
    public double OriginXRatio
    {
        get => (double)GetValue(OriginXRatioProperty);
        set => SetValue(OriginXRatioProperty, value);
    }

    /// <summary>波心纵向位置（0~1）。</summary>
    public double OriginYRatio
    {
        get => (double)GetValue(OriginYRatioProperty);
        set => SetValue(OriginYRatioProperty, value);
    }

    /// <summary>水面纵向透视压缩（0.4~1.0）。</summary>
    public double Perspective
    {
        get => (double)GetValue(PerspectiveProperty);
        set => SetValue(PerspectiveProperty, value);
    }

    /// <summary>整体强度（0~1.5）。</summary>
    public double Intensity
    {
        get => (double)GetValue(IntensityProperty);
        set => SetValue(IntensityProperty, value);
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
        // 只保留最新一组：旧涟漪立即让位，水花与波纹永远来自同一次落水。
        _splashes.Clear();
        _splashes.Add(new SplashState(position, now, (now * 1.7) % (Math.PI * 2)));

        // 系统关闭窗口动画时 HookRendering 不会订阅；点击是显式交互，
        // 必须强制挂上渲染循环，否则水花只出第一帧就停住。
        HookRendering(force: true);
        _lastFrameAt = double.NegativeInfinity;
        InvalidateVisual();
    }

    /// <summary>
    /// 逐帧请求重绘。没有浪花时压到 30fps（常驻水波 11 秒才走一圈），
    /// 有浪花时用屏幕全帧率，保证涟漪与水花同步顺滑。
    /// </summary>
    private void OnRendering(object? sender, EventArgs e)
    {
        double now = _clock.Elapsed.TotalSeconds;

        // 浪花散尽且系统关了窗口动画：退订渲染事件，回到完全静止。
        if (_splashes.Count == 0 && !SystemParameters.ClientAreaAnimation)
        {
            UnhookRendering();
            return;
        }

        if (_splashes.Count == 0 && now - _lastFrameAt < 1.0 / IdleFps)
            return;

        _lastFrameAt = now;
        InvalidateVisual();
    }

    /// <summary>
    /// 订阅合成渲染事件。<paramref name="force"/> = true 用于点击水花这类显式交互：
    /// 即使系统关闭了窗口动画也要播完，散尽后由 <see cref="OnRendering"/> 自动退订。
    /// </summary>
    private void HookRendering(bool force = false)
    {
        if (_renderingHooked) return;

        if (!force && !SystemParameters.ClientAreaAnimation)
            return;

        CompositionTarget.Rendering += OnRendering;
        _renderingHooked = true;
    }

    /// <summary>退订合成渲染事件（卸载、隐藏、关动画时调用）。</summary>
    private void UnhookRendering()
    {
        if (!_renderingHooked) return;
        CompositionTarget.Rendering -= OnRendering;
        _renderingHooked = false;
    }

    /// <summary>
    /// 每帧绘制：反光带 → 常驻波脊 → 沿脊碎光 → 散落鳞光 → 点击涟漪。
    /// 画刷为空时直接跳过，避免主题资源未就绪时画出黑边。
    /// </summary>
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 0 || ActualHeight <= 0)
            return;

        double now = _clock.Elapsed.TotalSeconds;
        EnsureBrushes();

        Point origin = new(ActualWidth * OriginXRatio, ActualHeight * OriginYRatio);
        double perspective = Clamp(Perspective, 0.35, 1.0);
        double intensity = Clamp(Intensity, 0, 1.5);

        DrawWaterSheen(dc, now, intensity);                 // 最底层：大范围水面反光
        DrawAmbientWaves(dc, now, origin, perspective, intensity); // 中层：从原点扩散的波列
        DrawSurfaceGlimmers(dc, now, intensity);            // 上层：散落柔光
        DrawSplashes(dc, now, perspective, intensity);      // 最上层：点击涟漪
    }

    /// <summary>按主题色构建/复用全部画刷；只在颜色或强度变化时重建，逐帧零 Freezable 分配。</summary>
    private void EnsureBrushes()
    {
        double intensity = Clamp(Intensity, 0, 1.5);

        // ① 常驻波脊：RingBrush 是 35% 半透明主色，直接用太淡；
        //    取 RGB、按 alpha 放大 2.6 倍再乘 Intensity 得到峰值，单道波的衰减由绘制时的 PushOpacity 负责。
        if (RingBrush is SolidColorBrush ringSolid)
        {
            double peak = Clamp(ringSolid.Color.A / 255.0 * intensity * 2.6, 0.08, 0.95);
            if (_ringRidge == null || _ringRidgeKey != ringSolid.Color || !NearlyEqual(_ringRidgePeak, peak))
            {
                _ringRidgeKey = ringSolid.Color;
                _ringRidgePeak = peak;
                _ringRidge = BuildRidgeBrush(ringSolid.Color, peak);
            }
        }
        else
        {
            _ringRidge = null;
        }

        // ② 点击波脊：主色通常不透明，峰值压到 0.62——涟漪要看得见但不能糊住文字。
        if (SplashBrush is SolidColorBrush splashSolid)
        {
            double peak = Clamp(intensity * 0.62, 0.05, 0.95);
            if (_splashRidge == null || _splashRidgeKey != splashSolid.Color)
            {
                _splashRidgeKey = splashSolid.Color;
                _splashRidge = BuildRidgeBrush(splashSolid.Color, peak);
            }

            // 水面反光带：中心 10% 主色 → 边缘全透明。大面积铺开也不会脏。
            if (_sheenBrush == null || _sheenBrushKey != splashSolid.Color)
            {
                _sheenBrushKey = splashSolid.Color;
                var sheen = new RadialGradientBrush
                {
                    GradientOrigin = new Point(0.5, 0.5),
                    Center = new Point(0.5, 0.5),
                    RadiusX = 0.5,
                    RadiusY = 0.5,
                    MappingMode = BrushMappingMode.RelativeToBoundingBox
                };
                sheen.GradientStops.Add(new GradientStop(
                    Color.FromArgb((byte)Math.Round(32 * Clamp(intensity, 0, 1)),
                        splashSolid.Color.R, splashSolid.Color.G, splashSolid.Color.B), 0));
                sheen.GradientStops.Add(new GradientStop(
                    Color.FromArgb((byte)Math.Round(12 * Clamp(intensity, 0, 1)),
                        splashSolid.Color.R, splashSolid.Color.G, splashSolid.Color.B), 0.55));
                sheen.GradientStops.Add(new GradientStop(
                    Color.FromArgb(0, splashSolid.Color.R, splashSolid.Color.G, splashSolid.Color.B), 1));
                sheen.Freeze();
                _sheenBrush = sheen;
            }

            // ③ 碎光：接近纯白的高光。浅米底上白只能比背景亮几个色阶，
            //    所以必须与暗色波脊并排才读得出"反光"；单放白点等于看不见。
            if (_sparkleBrush == null || _sparkleBrushKey != splashSolid.Color)
            {
                _sparkleBrushKey = splashSolid.Color;
                var sparkle = new SolidColorBrush(MixTowardWhite(splashSolid.Color, 0.80));
                sparkle.Freeze();
                _sparkleBrush = sparkle;
            }

            // ④ 水花主体：主色提亮 25%、带 62% 透明——水花要"透"，
            //    实心主色在米底上是一坨橙色颜料，不是水。
            if (_sprayBrush == null || _sprayBrushKey != splashSolid.Color)
            {
                _sprayBrushKey = splashSolid.Color;
                var c = MixTowardWhite(splashSolid.Color, 0.25);
                var spray = new SolidColorBrush(Color.FromArgb(190, c.R, c.G, c.B));
                spray.Freeze();
                _sprayBrush = spray;
            }
        }
        else
        {
            _splashRidge = null;
            _sheenBrush = null;
            _sparkleBrush = null;
            _sprayBrush = null;
        }
    }

    /// <summary>
    /// 构建波脊的环形渐变：透明 → 柔光 → 亮脊 → 余晖 → 透明。
    /// 相对映射让环带宽度随半径等比放大（近处波长短、远处波长长）；
    /// 峰值 alpha 由强度算好后传入，绘制时只叠 PushOpacity，所以一张刷子可复用。
    /// </summary>
    private static RadialGradientBrush BuildRidgeBrush(Color color, double peakAlpha)
    {
        byte A(double ratio) => (byte)Math.Round(Clamp(peakAlpha * ratio, 0, 1) * 255);

        var brush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.5, 0.5),
            Center = new Point(0.5, 0.5),
            RadiusX = 0.5,
            RadiusY = 0.5,
            MappingMode = BrushMappingMode.RelativeToBoundingBox
        };

        // 从圆心到外缘：前 60% 是静水区，波能量集中在 89%~92% 这一圈。
        // 两侧留足渐隐档位——锐利细线在实机上读成"等高线"，柔化后才是水面阴影。
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 0.00));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 0.60));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.04), color.R, color.G, color.B), 0.750));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.20), color.R, color.G, color.B), 0.830));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.60), color.R, color.G, color.B), 0.885));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(A(1.00), color.R, color.G, color.B), 0.912));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.35), color.R, color.G, color.B), 0.945));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(A(0.06), color.R, color.G, color.B), 0.975));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1.00));
        brush.Freeze();
        return brush;
    }

    /// <summary>
    /// 水面反光带：扁椭圆柔光沿 Lissajous 曲线缓慢漂移。
    /// 波是线、光带是面，有面光垫底，静止看也像阳光落在水面上。
    /// </summary>
    private void DrawWaterSheen(DrawingContext dc, double now, double intensity)
    {
        if (_sheenBrush == null)
            return;

        // 横向与纵向用不同频率：轨迹不会重复成一条直线，像反光在水面上随意漂。
        double cx = ActualWidth * 0.52 + Math.Sin(now * 0.071) * ActualWidth * 0.26;
        double cy = ActualHeight * 0.52 + Math.Cos(now * 0.053) * ActualHeight * 0.22;
        double rx = ActualWidth * 0.56;
        double ry = ActualHeight * 0.30;

        dc.PushOpacity(Clamp(0.9 * intensity, 0, 1));
        dc.DrawEllipse(_sheenBrush, null, new Point(cx, cy), rx, ry);
        dc.Pop();
    }

    /// <summary>
    /// 常驻水波：7 道波从原点持续向外扩散。
    /// phase 0→1 = 出生→散尽，半径按 phase^1.12 增长（起步略快），
    /// 透明度假按"快速淡入 × 幂次淡出"——所以原点附近永远有新波涌出、远处慢慢散掉。
    /// 每道波再加 ±2.2% 椭圆度扰动与 ±2px 圆心漂移，避免叠成雷达屏。
    /// </summary>
    private void DrawAmbientWaves(DrawingContext dc, double now, Point origin, double perspective, double intensity)
    {
        if (_ringRidge == null)
            return;

        double maxRadius = MaxRadius(origin, perspective);
        _ambientTransform.ScaleX = 1;
        _ambientTransform.ScaleY = perspective;
        _ambientTransform.CenterX = origin.X;
        _ambientTransform.CenterY = origin.Y;

        dc.PushTransform(_ambientTransform);

        for (int i = 0; i < AmbientWaveCount; i++)
        {
            // 相位错开：均分基础上加一个随序号递增的固定偏置，波列不再严格等距。
            double phase = (now / AmbientPeriodSeconds + (double)i / AmbientWaveCount + i * 0.019) % 1.0;
            double radius = AmbientMinRadius + maxRadius * Math.Pow(phase, 1.12);

            // 淡入要快（从原点涌出不能突然出现一个满亮的圈）；淡出走 1 次方，
            // 远端只是变柔、不能消失——否则画面中部会空一大片。
            double fadeIn = Math.Min(1.0, phase / 0.055);
            double life = fadeIn * (1 - phase);
            if (life <= 0.012)
                continue;

            // 低频扰动：水面不是刚体，圆心和椭圆度都在极慢地晃。
            double wobble = Math.Sin(now * 0.17 + i * 2.1) * 0.022;
            double cx = origin.X + Math.Sin(now * 0.11 + i * 1.7) * 2.0;
            double cy = origin.Y + Math.Cos(now * 0.09 + i * 2.3) * 2.0;

            // 0.24：波脊是"暗纹"，光条是"高光"；没有暗纹陪衬，白色高光在米底上等于不存在。
            dc.PushOpacity(Clamp(life * 0.28 * intensity, 0, 1));
            dc.DrawEllipse(_ringRidge, null, new Point(cx, cy),
                radius * (1 + wobble), radius * (1 - wobble));
            dc.Pop();
        }

        dc.Pop();

        // 反光条在未压扁的屏幕坐标里画：只有这样才能按波脊切线旋转而不被拉歪。
        for (int i = 0; i < AmbientWaveCount; i++)
        {
            double phase = (now / AmbientPeriodSeconds + (double)i / AmbientWaveCount + i * 0.019) % 1.0;
            double radius = AmbientMinRadius + maxRadius * Math.Pow(phase, 1.12);
            double fadeIn = Math.Min(1.0, phase / 0.055);
            double life = fadeIn * (1 - phase);
            if (life <= 0.012)
                continue;

            DrawWaveSparkles(dc, now, i, phase, radius, origin, perspective, life, intensity);
        }
    }

    /// <summary>
    /// 波脊上的反光条：每道波一小段"光区"，区内 10 条细长光斑沿切线方向排列，
    /// 顺着水纹走、明暗参差，读起来是"一段被光照亮的波脊"。
    /// 光区各自摆动，不会叠成一条笔直的斜线。
    ///
    /// 【为什么必须是细长条 + 旋转】
    ///   在浅米色背景上，橙色实心小点无论多亮都是"污渍"；能读出"反光"的只有
    ///   横向拉长、顺着水纹走的细线。圆点像撒米，横线（不旋转）又和弯曲水纹交叉，
    ///   只有沿切线旋转的长条才像水面被光扫过的一条痕。
    /// </summary>
    private void DrawWaveSparkles(DrawingContext dc, double now, int waveIndex, double phase,
        double radius, Point origin, double perspective, double life, double intensity)
    {
        if (_sparkleBrush == null)
            return;

        double lifeAlpha = Math.Pow(Math.Max(life, 0), 0.55) * Math.Min(1.0, phase / 0.16);

        // 波从右下涌来，迎光面偏左上；但每道波的亮段各自摆动（相位差 2.1），
        // 不会叠成一条笔直的斜线——而是"这一圈这里亮、那一圈那里亮"。
        double center = -2.35
            + 1.15 * Math.Sin(waveIndex * 2.1 + phase * 2.4)
            + 0.15 * Math.Sin(now * 0.23 + waveIndex);
        double spread = 1.85 + 0.22 * Math.Sin(waveIndex * 2.3);

        for (int k = 0; k < SparklesPerBand; k++)
        {
            double t = (k + 0.5) / SparklesPerBand;
            double falloff = 1 - Math.Abs(t - 0.5) * 1.8;
            double angle = center + (t - 0.5) * spread
                + 0.03 * Math.Sin(now * 0.8 + k * 2.1 + waveIndex);
            double breath = Math.Sin(now * (0.85 + k % 4 * 0.23) + waveIndex * 2.0 + k * 1.7);
            double alpha = lifeAlpha * falloff * (0.22 + 0.78 * breath * breath);
            if (alpha <= 0.03)
                continue;

            // 径向抖 ±2.6%：光条散布在波脊两侧，不是钉在一条几何线上。
            double band = 0.912 + 0.026 * Math.Sin(k * 2.7 + waveIndex * 1.3);
            double r = radius * band;

            // 屏幕坐标：纵向乘 perspective 就是俯视水面的压扁。
            double sx = origin.X + Math.Cos(angle) * r;
            double sy = origin.Y + Math.Sin(angle) * r * perspective;

            // 切线方向（未压扁时是 (-sinθ, cosθ)，压扁后 y 分量同乘 perspective）。
            double theta = Math.Atan2(Math.Cos(angle) * perspective, -Math.Sin(angle)) * 180.0 / Math.PI;

            var rot = _sparkleRotations[waveIndex * SparklesPerBand + k];
            rot.CenterX = sx;
            rot.CenterY = sy;
            rot.Angle = theta;

            double rx = (5.5 + 8.5 * falloff) * (0.85 + 0.30 * breath);
            double ry = 1.0 + 0.8 * falloff;

            dc.PushTransform(rot);
            dc.PushOpacity(Clamp(alpha * 2.6 * intensity, 0, 1));
            dc.DrawEllipse(_sparkleBrush, null, new Point(sx, sy), rx, ry);
            dc.Pop();
            dc.Pop();
        }
    }

    /// <summary>
    /// 散落水面的柔光：位置固定、只做明灭。横向拉长、尺寸偏大、alpha 很低——
    /// 是"水面朦胧的反光"，不能画成小实心点，否则像撒了一把碎屑。
    /// </summary>
    private void DrawSurfaceGlimmers(DrawingContext dc, double now, double intensity)
    {
        if (_sparkleBrush == null)
            return;

        for (int i = 0; i < _glimmers.Length; i++)
        {
            var glimmer = _glimmers[i];
            double twinkle = Math.Sin(now * glimmer.Speed + glimmer.Phase);
            if (twinkle <= 0.35)
                continue;

            double alpha = (0.02 + 0.11 * twinkle * twinkle) * intensity;
            double rx = glimmer.Radius * (1.3 + 0.8 * twinkle);

            dc.PushOpacity(Clamp(alpha, 0, 1));
            dc.DrawEllipse(_sparkleBrush, null,
                new Point(glimmer.XRatio * ActualWidth, glimmer.YRatio * ActualHeight),
                rx, rx * 0.22);
            dc.Pop();
        }
    }

    /// <summary>逐组画点击浪花；过期的组在这里顺手移除，避免列表无限增长。</summary>
    private void DrawSplashes(DrawingContext dc, double now, double perspective, double intensity)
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

            DrawSplash(dc, splash, age, perspective, intensity);
        }
    }

    /// <summary>
    /// 画一组点击浪花：水面部分（中心压痕 + 3 道波列 + 沿脊光斑）在透视压扁空间里，
    /// 水花部分（冠状水丝 + 抛物线水珠）在屏幕空间，见 <see cref="DrawSplashCrown"/>。
    /// </summary>
    private void DrawSplash(DrawingContext dc, SplashState splash, double age, double perspective, double intensity)
    {
        Point center = splash.Center;

        _splashTransform.ScaleX = 1;
        _splashTransform.ScaleY = perspective;
        _splashTransform.CenterX = center.X;
        _splashTransform.CenterY = center.Y;
        dc.PushTransform(_splashTransform);

        // ① 中心压痕：水被砸下去的一瞬间，一个小亮点 + 一圈迅速扩大的暗色"凹坑"。
        //    先用亮色把注意力钉在落点，避免点击后前 0.1 秒"屏幕上什么都没有"。
        if (age < 0.30)
        {
            double p = age / 0.30;

            if (_sparkleBrush != null)
            {
                double coreR = 2.6 + 4.2 * EaseOutCubic(p);
                dc.PushOpacity(Clamp((1 - p) * (1 - p) * 1.5 * intensity, 0, 1));
                dc.DrawEllipse(_sparkleBrush, null, center, coreR, coreR * 0.62);
                dc.Pop();
            }

            if (_splashRidge != null)
            {
                double pit = 5 + EaseOutCubic(p) * 16;
                dc.PushOpacity(Clamp((1 - p) * 0.35 * intensity, 0, 1));
                dc.DrawEllipse(_splashRidge, null, center, pit, pit);
                dc.Pop();
            }
        }

        // ② 三道波列：第一道必须 0 延迟——否则点击瞬间只有水花、波纹慢半拍。
        //    起始半径 12px，落点当场就有水面破口；后两道只错开 60/140ms。
        for (int i = 0; i < SplashWaveCount; i++)
        {
            double delay = i == 0 ? 0 : (i == 1 ? 0.06 : 0.14);
            double duration = 0.72 + i * 0.18;
            double maxRadius = 118 + i * 86;
            double t = (age - delay) / duration;
            if (t < 0 || t > 1)
                continue;

            double radius = 18 + EaseOutCubic(t) * maxRadius;
            double life = Math.Pow(1 - t, 1.25);

            if (_splashRidge != null)
            {
                dc.PushOpacity(Clamp(life * 0.72 * intensity, 0, 1));
                dc.DrawEllipse(_splashRidge, null, center, radius, radius);
                dc.Pop();
            }

            DrawSplashSparkles(dc, splash, center, radius, t, life, intensity);
        }

        // ③ 水花在压扁变换之外绘制：竖直方向的飞溅一旦被压扁就"立"不起来，
        //    看起来只是地面上摊开的圈，不是水砸起来的样子。
        dc.Pop();

        DrawSplashCrown(dc, splash, age, intensity);
    }

    /// <summary>
    /// 石头落水的水花：中间一根主水锥 + 两侧水翼 + 抛物线水珠。
    /// ① 主水锥：落点正中、上窄下宽，0.46 秒冲到最高再落回；
    /// ② 水翼：左右各两根向外倾斜的水丝，长度递减；
    /// ③ 水珠：向斜上方抛出，受重力落回水面（dy 越过水面即停），沿速度方向拉长。
    /// 全部用确定性公式（Seed + 序号），不分配数组、不 new 画刷。
    /// </summary>
    private void DrawSplashCrown(DrawingContext dc, SplashState splash, double age, double intensity)
    {
        if (_sprayBrush == null || age > SplashCrownSeconds)
            return;

        Point center = splash.Center;
        double fade = Math.Pow(1 - age / SplashCrownSeconds, 0.9);

        // ① 主水锥：一根上窄下宽的竖椭圆，外加底部被顶起的水膜。
        double up = Math.Sin(Math.PI * Math.Min(1.0, age / 0.46));
        double stemH = 7 + up * 22;
        double stemW = 1.9 + up * 1.5;

        dc.PushOpacity(Clamp(fade * 0.85 * intensity, 0, 1));
        dc.DrawEllipse(_sprayBrush, null, new Point(center.X, center.Y - stemH * 0.52), stemW, stemH * 0.5);
        dc.DrawEllipse(_sprayBrush, null, new Point(center.X, center.Y - 1), stemW * 1.6, 0.5 + up * 1.0);
        if (_sparkleBrush != null)
        {
            dc.PushOpacity(0.55);
            dc.DrawEllipse(_sparkleBrush, null, new Point(center.X - 0.7, center.Y - stemH * 0.82), 0.9, 1.6);
            dc.Pop();
        }
        dc.Pop();

        // ② 水翼：左右交替，倾斜角随序号增大，长度按 sin(πt) 先扬后收。
        for (int i = 0; i < SplashWingCount; i++)
        {
            double t = (age - i * 0.014) / SplashCrownSeconds;
            if (t < 0 || t > 1)
                continue;

            double side = i % 2 == 0 ? 1 : -1;
            double lean = side * (0.34 + i * 0.11) * 180.0 / Math.PI;
            double len = (9 + i * 3.5) * Math.Sin(Math.PI * t);
            double bx = center.X + side * (2.5 + i * 1.6);
            double by = center.Y - len * 0.42;

            var rot = _dropletRotations[i];
            rot.CenterX = bx;
            rot.CenterY = by;
            rot.Angle = lean;

            dc.PushTransform(rot);
            dc.PushOpacity(Clamp(Math.Pow(1 - t, 1.1) * 0.72 * intensity, 0, 1));
            dc.DrawEllipse(_sprayBrush, null, new Point(bx, by), 0.85 + i * 0.15, len * 0.52);
            dc.Pop();
            dc.Pop();
        }

        // ② 抛物线水珠：横向按 cos/sin 散开，纵向 vy·t + ½g·t²。
        for (int i = 0; i < SplashDropletCount; i++)
        {
            double t = age - (0.02 + i % 5 * 0.012);
            if (t <= 0)
                continue;

            double angle = splash.Seed + i * (Math.PI * 2 / SplashDropletCount) + 0.37;
            double vx = 46 + i % 4 * 17;
            double vy = -74 - i % 3 * 21;

            double dx = Math.Cos(angle) * vx * t;
            double dy = Math.Sin(angle) * vx * t * 0.34 + vy * t + 0.5 * SplashGravity * t * t;

            // 落回水面（dy > 4）即止，水珠不会穿到水面下。
            if (dy > 4)
                continue;

            double life = 1 - t / SplashCrownSeconds;
            if (life <= 0)
                continue;

            double size = (1.15 + i % 3 * 0.40) * (0.55 + 0.45 * life);
            double deg = Math.Atan2(vy + SplashGravity * t, Math.Cos(angle) * vx) * 180.0 / Math.PI;
            var p = new Point(center.X + dx, center.Y + dy);

            var rot = _dropletRotations[i];
            rot.CenterX = p.X;
            rot.CenterY = p.Y;
            rot.Angle = deg;

            dc.PushTransform(rot);
            dc.PushOpacity(Clamp(life * 0.75 * intensity, 0, 1));
            // 主体沿速度方向拉长（运动中带短尾）：长宽比 1.35 是水滴，2 倍以上会变成短棒。
            dc.DrawEllipse(_sprayBrush, null, p, size * 1.35, size * 0.62);
            if (_sparkleBrush != null)
            {
                dc.PushOpacity(0.55);
                dc.DrawEllipse(_sparkleBrush, null, p, size * 0.75, size * 0.55);
                dc.Pop();
            }
            dc.Pop();
            dc.Pop();
        }
    }

    /// <summary>
    /// 点击波脊上的光斑：4 颗沿环游走，让每道涟漪"有光在跑"，而不是三条匀质圆环。
    /// </summary>
    private void DrawSplashSparkles(DrawingContext dc, SplashState splash, Point center,
        double radius, double t, double life, double intensity)
    {
        if (_sparkleBrush == null)
            return;

        for (int k = 0; k < SplashSparklesPerWave; k++)
        {
            double angle = splash.Seed + k * (Math.PI * 2 / SplashSparklesPerWave) + t * 1.8;
            double breath = Math.Sin(t * 7.5 + k * 2.1);
            double alpha = Math.Pow(Math.Max(life, 0), 0.7) * (0.38 + 0.50 * breath * breath);
            if (alpha <= 0.02)
                continue;

            double x = center.X + Math.Cos(angle) * radius * 0.93;
            double y = center.Y + Math.Sin(angle) * radius * 0.93;
            double size = (3.4 + k % 2 * 0.9) * (0.55 + 0.45 * life);

            dc.PushOpacity(Clamp(alpha * 2.3 * intensity, 0, 1));
            dc.DrawEllipse(_sparkleBrush, null, new Point(x, y), size, size * 0.42);

            double ox = Math.Cos(angle + 2.4) * size * 1.2;
            double oy = Math.Sin(angle + 2.4) * size * 0.5;
            dc.DrawEllipse(_sparkleBrush, null,
                new Point(x + ox, y + oy), size * 0.42, size * 0.18);
            dc.Pop();
        }
    }

    /// <summary>
    /// 波心到最远边缘的距离：纵向需求先除以透视压缩比，否则压扁后波到不了画面上缘。
    /// </summary>
    private double MaxRadius(Point origin, double perspective)
    {
        double dx = Math.Max(origin.X, ActualWidth - origin.X);
        double dy = Math.Max(origin.Y, ActualHeight - origin.Y) / perspective;
        return Math.Sqrt(dx * dx + dy * dy) * 1.02;
    }

    /// <summary>预建一批旋转实例（逐帧只改 Angle/Center，不 new）。</summary>
    private static RotateTransform[] CreateRotations(int count)
    {
        var rotations = new RotateTransform[count];
        for (int i = 0; i < count; i++)
            rotations[i] = new RotateTransform();
        return rotations;
    }

    /// <summary>
    /// 生成散落柔光的固定分布：黄金分割确定性伪随机，不用 Random——
    /// 每次启动分布一致（截图回归可复现），点与点之间也足够散。
    /// </summary>
    private static Glimmer[] CreateGlimmers(int count)
    {
        var glimmers = new Glimmer[count];
        for (int i = 0; i < count; i++)
        {
            // 鳞光集中在水面所在的下半区（右上留给标题/表单的干净底），
            // 但仍保留 22% 的横向余量，避免左上角出现硬邦邦的空白边界。
            double x = 0.22 + 0.78 * ((i * 0.61803398875 + 0.07) % 1.0);
            double y = 0.34 + 0.66 * ((i * 0.38196601125 + 0.13) % 1.0);
            double phase = (i * 1.7) % (Math.PI * 2);
            double radius = 4.0 + i % 4 * 1.6;
            double speed = 0.45 + i % 5 * 0.14;
            glimmers[i] = new Glimmer(x, y, phase, radius, speed);
        }
        return glimmers;
    }

    /// <summary>三次缓出：起步快、尾段慢，涟漪边缘看起来像在水面上摊开。</summary>
    private static double EaseOutCubic(double t) => 1 - Math.Pow(1 - t, 3);

    /// <summary>把值夹到区间内（net472 没有 Math.Clamp）。</summary>
    private static double Clamp(double value, double min, double max)
        => value < min ? min : value > max ? max : value;

    /// <summary>浮点"足够接近"：强度这种小数用来判断是否重建画刷，不需要严格相等。</summary>
    private static bool NearlyEqual(double a, double b) => Math.Abs(a - b) < 0.0005;

    /// <summary>颜色向白色混合（提亮）。不做 HSL 变换——与主题色板的观感偏差最小。</summary>
    private static Color MixTowardWhite(Color color, double mix)
    {
        double m = Clamp(mix, 0, 1);
        return Color.FromArgb(color.A,
            (byte)Math.Round(color.R + (255 - color.R) * m),
            (byte)Math.Round(color.G + (255 - color.G) * m),
            (byte)Math.Round(color.B + (255 - color.B) * m));
    }

    /// <summary>一组点击浪花的出生信息：位置、时间戳、随机相位（让每次碎光方向不同）。</summary>
    private readonly struct SplashState
    {
        public SplashState(Point center, double start, double seed)
        {
            Center = center;
            Start = start;
            Seed = seed;
        }

        /// <summary>点击点在控件内的坐标。</summary>
        public Point Center { get; }

        /// <summary>浪花出生时间（秒，取自单调时钟）。</summary>
        public double Start { get; }

        /// <summary>随机相位（0~2π），让每次点击的碎光散布角度不同。</summary>
        public double Seed { get; }
    }

    /// <summary>散落鳞光的固定分布信息。</summary>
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
}
