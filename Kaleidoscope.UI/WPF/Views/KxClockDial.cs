// =========================================================================
// KxClockDial：WPF 时钟表盘选择控件（V2.8.0 新增，与 WinForms 版同源）
//
// 【干什么】圆形盘面 + 指针 + 品牌色已选弧，用来选"时"或"分"：
//   · 小时模式：内环 0~11、外环 12~23（按鼠标到圆心的距离判定点的是哪一环）；
//   · 分钟模式：单环 + 60 根刻度，每 5 分一个数字；
//   · 视野里永远只有 12 个数字——非当前环只画小圆点。
//
// 【和 WinForms 版的关系】两个类名相同（各自命名空间下），几何/角度/命中/缓动
//   全部来自 `Shared/KxClockDialCore.cs`（两栈链接同一份源文件）。本类只做
//   DrawingContext 绘制与鼠标键盘事件；**不要在平台层另写一套同名算法**。
//
// 【零主题键纪律（与 KxDonutChart 一致）】
//   库内不引用任何 Brush.Shell.* / Brush.Fresh.* 资源键——宿主项目不一定合并
//   库键板（RFIDPostPro 就没有），DynamicResource 找不到键会退成黑色。
//   故所有颜色都是依赖属性，默认给"浅色安全"值，宿主用
//   `{DynamicResource 本项目键}` 显式传入，换肤自动跟随。
//
// 【怎么接】
//   xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
//   <ui:KxClockDial Width="186" Height="186"
//                   Hour="{Binding ...}" Minute="{Binding ...}" Mode="Hour"
//                   AccentBrush="{DynamicResource PrimaryBrush}"
//                   ForeBrush="{DynamicResource FgBrush}"
//                   MutedBrush="{DynamicResource MutedBrush}"
//                   SurfaceBrush="{DynamicResource PanelBrush}"
//                   TrackBrush="{DynamicResource BorderBrush}"
//                   FaceBrush="{DynamicResource PanelBrush}"
//                   DialValueChanged="OnDialChanged"/>
//
// 【线程】UI 线程；动画用 CompositionTarget.Rendering，停稳即自动退订。
// =========================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// 时钟表盘（WPF 版）：圆形盘面 + 指针 + 品牌色已选弧。
/// <para>几何/命中全部走 <see cref="KxClockDialCore"/>（与 WinForms 同源）。</para>
/// </summary>
public sealed class KxClockDial : FrameworkElement
{
    // =====================================================================
    // 依赖属性
    // =====================================================================

    /// <summary>当前小时（0~23）。</summary>
    public static readonly DependencyProperty HourProperty = DependencyProperty.Register(
        nameof(Hour), typeof(int), typeof(KxClockDial),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnValuePropertyChanged, CoerceHour));

    /// <summary>当前分钟（0~59）。</summary>
    public static readonly DependencyProperty MinuteProperty = DependencyProperty.Register(
        nameof(Minute), typeof(int), typeof(KxClockDial),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnValuePropertyChanged, CoerceMinute));

    /// <summary>当前编辑维度（时 / 分）。切换时指针平滑转到该维度的值。</summary>
    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(
        nameof(Mode), typeof(KxDialMode), typeof(KxClockDial),
        new FrameworkPropertyMetadata(KxDialMode.Hour, OnModeChanged));

    /// <summary>主色（已选弧 / 指针 / 尖端圆泡）。</summary>
    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(Brush), typeof(KxClockDial),
        new FrameworkPropertyMetadata(Brushes.MediumPurple, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>表盘中心色（径向渐变内圈）。</summary>
    public static readonly DependencyProperty FaceBrushProperty = DependencyProperty.Register(
        nameof(FaceBrush), typeof(Brush), typeof(KxClockDial),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>表盘边缘色（径向渐变外圈）。</summary>
    public static readonly DependencyProperty FaceEdgeBrushProperty = DependencyProperty.Register(
        nameof(FaceEdgeBrush), typeof(Brush), typeof(KxClockDial),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0xEE, 0xF5, 0xFC)),
            FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>轨道环颜色（内外环 / 外缘细边）。</summary>
    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(KxClockDial),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0xE2, 0xEC, 0xF6)),
            FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>当前环数字颜色。</summary>
    public static readonly DependencyProperty ForeBrushProperty = DependencyProperty.Register(
        nameof(ForeBrush), typeof(Brush), typeof(KxClockDial),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0x26, 0x38, 0x4C)),
            FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>非当前环（小圆点）与刻度颜色。</summary>
    public static readonly DependencyProperty MutedBrushProperty = DependencyProperty.Register(
        nameof(MutedBrush), typeof(Brush), typeof(KxClockDial),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0xA6, 0xB6, 0xC6)),
            FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>值变化（拖动 / 点击 / 键盘 / 赋值都会触发）。</summary>
    public event EventHandler? DialValueChanged;

    // =====================================================================
    // 状态
    // =====================================================================

    /// <summary>当前显示角度（度，0 = 12 点方向，顺时针）。</summary>
    private float _displayAngle;

    /// <summary>目标角度。</summary>
    private float _targetAngle;

    /// <summary>是否正在拖动（拖动时直接跟手，不走动画）。</summary>
    private bool _dragging;

    /// <summary>动画是否已挂上 CompositionTarget.Rendering。</summary>
    private bool _animating;

    /// <summary>上一帧时间戳（Stopwatch 刻度，由 Environment.TickCount 换算不够细）。</summary>
    private int _lastTick;

    /// <summary>数字字体（按表盘直径比例算；尺寸变化时重建）。</summary>
    private Typeface _typeface = CreateTypeface(null);

    /// <summary>上次构建字体用的尺寸（判重用，避免每帧重建）。</summary>
    private double _typefaceSide = -1;

    /// <summary>宿主字体族名（用于重建 Typeface；null = 用系统默认）。</summary>
    private string? _fontFamilyName;

    /// <summary>宿主字号（用于重建 Typeface；0 = 系统默认）。</summary>
    private double _fontSize;

    /// <summary>构造：可聚焦 + 键盘输入。</summary>
    public KxClockDial()
    {
        Focusable = true;
        FocusVisualStyle = null;   // 输入类控件不挂项目焦点框（项目铁律）
        Cursor = Cursors.Hand;
    }

    // =====================================================================
    // 属性包装 / 校验
    // =====================================================================

    /// <summary>当前小时（0~23）。</summary>
    public int Hour
    {
        get => (int)GetValue(HourProperty);
        set => SetValue(HourProperty, value);
    }

    /// <summary>当前分钟（0~59）。</summary>
    public int Minute
    {
        get => (int)GetValue(MinuteProperty);
        set => SetValue(MinuteProperty, value);
    }

    /// <summary>当前编辑维度。</summary>
    public KxDialMode Mode
    {
        get => (KxDialMode)GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    /// <summary>主色。</summary>
    public Brush AccentBrush
    {
        get => (Brush)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    /// <summary>表盘中心色。</summary>
    public Brush FaceBrush
    {
        get => (Brush)GetValue(FaceBrushProperty);
        set => SetValue(FaceBrushProperty, value);
    }

    /// <summary>表盘边缘色。</summary>
    public Brush FaceEdgeBrush
    {
        get => (Brush)GetValue(FaceEdgeBrushProperty);
        set => SetValue(FaceEdgeBrushProperty, value);
    }

    /// <summary>轨道环色。</summary>
    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    /// <summary>当前环数字色。</summary>
    public Brush ForeBrush
    {
        get => (Brush)GetValue(ForeBrushProperty);
        set => SetValue(ForeBrushProperty, value);
    }

    /// <summary>弱化色。</summary>
    public Brush MutedBrush
    {
        get => (Brush)GetValue(MutedBrushProperty);
        set => SetValue(MutedBrushProperty, value);
    }

    private static object CoerceHour(DependencyObject d, object baseValue)
    {
        return KxClockDialCore.ClampHour((int)baseValue);
    }

    private static object CoerceMinute(DependencyObject d, object baseValue)
    {
        return KxClockDialCore.ClampMinute((int)baseValue);
    }

    private static void OnValuePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var dial = (KxClockDial)d;
        bool isHour = ReferenceEquals(e.Property, HourProperty);
        // 只有"当前维度"的值变化才动指针；另一个维度的值变了不影响盘面
        if ((isHour && dial.Mode == KxDialMode.Hour) || (!isHour && dial.Mode == KxDialMode.Minute))
        {
            dial.SyncTargetAngle(true);
        }
        dial.InvalidateVisual();
        dial.RaiseDialValueChanged();
    }

    private static void OnModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var dial = (KxClockDial)d;
        // 换维度 = 指针指到另一个值，用动画转过去（不闪跳）
        dial.SyncTargetAngle(true);
        dial.InvalidateVisual();
    }

    // =====================================================================
    // 字体
    // =====================================================================

    /// <summary>按宿主字体族建 Typeface（null 用系统默认无衬线）。</summary>
    private static Typeface CreateTypeface(string? familyName)
    {
        FontFamily family = string.IsNullOrEmpty(familyName)
            ? new FontFamily("Microsoft YaHei UI")
            : new FontFamily(familyName);
        return new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
    }

    /// <summary>宿主字体变化：重建 Typeface 并按新字体重绘。</summary>
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == TextElementFontFamilyProperty || e.Property == FontSizeProperty)
        {
            FontFamily? family = e.Property == TextElementFontFamilyProperty ? e.NewValue as FontFamily : FontFamily;
            _fontFamilyName = family?.Source;
            _fontSize = e.Property == FontSizeProperty ? (double)e.NewValue : _fontSize;
            _typeface = CreateTypeface(_fontFamilyName);
            _typefaceSide = -1;
            InvalidateVisual();
        }
    }

    /// <summary>WPF 里 FrameworkElement 没有 FontFamily，这里借 TextBlock 的附加属性做入口。</summary>
    private static readonly DependencyProperty TextElementFontFamilyProperty =
        System.Windows.Documents.TextElement.FontFamilyProperty.AddOwner(typeof(KxClockDial));

    private static readonly DependencyProperty FontSizeProperty =
        System.Windows.Documents.TextElement.FontSizeProperty.AddOwner(typeof(KxClockDial));

    /// <summary>字号（DIP）；默认 0 = 按表盘直径自动算。</summary>
    public double FontSize
    {
        get => (double)GetValue(FontSizeProperty);
        set => SetValue(FontSizeProperty, value);
    }

    /// <summary>字体族。</summary>
    public FontFamily FontFamily
    {
        get => (FontFamily)GetValue(TextElementFontFamilyProperty);
        set => SetValue(TextElementFontFamilyProperty, value);
    }

    // =====================================================================
    // 绘制
    // =====================================================================

    /// <summary>每帧重建的几何（半径等）。</summary>
    private KxDialMetrics Metrics
    {
        get { return KxClockDialCore.Metrics(ActualWidth, ActualHeight); }
    }

    /// <summary>当前维度对应的值。</summary>
    private int CurrentValue
    {
        get { return Mode == KxDialMode.Hour ? Hour : Minute; }
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        // 透明底铺满：保证整块区域可命中（自绘 FrameworkElement 的命中测试靠绘制内容）
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

        KxDialMetrics m = Metrics;
        if (m.Radius < KxClockDialCore.MinDrawableRadius) return;

        double cx = KxDialMetrics.CenterX(ActualWidth);
        double cy = KxDialMetrics.CenterY(ActualHeight);

        DrawFace(dc, cx, cy, m.Radius);
        DrawTracks(dc, cx, cy, m);
        DrawSelectedArc(dc, cx, cy, m);
        DrawNumbers(dc, cx, cy, m);
        DrawHand(dc, cx, cy, m);
    }

    /// <summary>表盘底：径向渐变圆 + 一圈细边。</summary>
    private void DrawFace(DrawingContext dc, double cx, double cy, double r)
    {
        var brush = new RadialGradientBrush
        {
            GradientOrigin = new Point(0.5, 0.42),   // 光源略偏上，观感更立体
            Center = new Point(0.5, 0.42),
            RadiusX = 0.62,
            RadiusY = 0.62,
        };
        brush.GradientStops.Add(new GradientStop(GetColor(FaceBrush), 0));
        brush.GradientStops.Add(new GradientStop(GetColor(FaceEdgeBrush), 1));
        TryFreeze(brush);

        dc.DrawEllipse(brush, new Pen(TrackBrush, 1), new Point(cx, cy), r, r);
    }

    /// <summary>轨道环：小时画内外两条（当前值那条更实），分钟只画外环。</summary>
    private void DrawTracks(DrawingContext dc, double cx, double cy, KxDialMetrics m)
    {
        if (Mode == KxDialMode.Minute)
        {
            DrawTrackRing(dc, cx, cy, m.RingOuter, 1.0);
            return;
        }

        bool hourOuter = KxClockDialCore.IsOuterRingValue(Hour, Mode);
        DrawTrackRing(dc, cx, cy, m.RingOuter, hourOuter ? 1.0 : KxClockDialCore.TrackDimAlpha);
        DrawTrackRing(dc, cx, cy, m.RingInner, hourOuter ? KxClockDialCore.TrackDimAlpha : 1.0);
    }

    /// <summary>画一条轨道环（alpha 用于弱化非当前环）。</summary>
    private void DrawTrackRing(DrawingContext dc, double cx, double cy, double r, double alpha)
    {
        if (r <= 8) return;
        // 必须用 TrackBrush（与 WinForms 版的 _track 同语义）：这条环是"轨道"不是"文字"，
        // 用 MutedBrush 会让环带比数字还亮，把数字压得看不清（首版真机截图踩过）。
        Brush b = TrackBrush;
        if (b is SolidColorBrush scb)
        {
            var faded = new SolidColorBrush(scb.Color) { Opacity = Math.Max(0, Math.Min(1, alpha)) };
            TryFreeze(faded);
            b = faded;
        }
        var pen = new Pen(b, 4);
        TryFreeze(pen);
        dc.DrawEllipse(null, pen, new Point(cx, cy), r, r);
    }

    /// <summary>已选弧：从 12 点顺时针画到当前值（品牌色粗线 + 圆头）。</summary>
    private void DrawSelectedArc(DrawingContext dc, double cx, double cy, KxDialMetrics m)
    {
        double sweep = _displayAngle;
        if (sweep <= 0.4) return;    // 值为 0 不画（否则会画成一个点）

        double r = KxClockDialCore.RingForValue(CurrentValue, Mode, m);
        if (r <= 8) return;

        var pen = new Pen(AccentBrush, KxClockDialCore.ArcThickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        TryFreeze(pen);

        dc.DrawGeometry(null, pen, ArcGeometry(cx, cy, r, 0, sweep));
    }

    /// <summary>构造一段圆弧（0° = 12 点方向，顺时针为正）。</summary>
    private static Geometry ArcGeometry(double cx, double cy, double r, double startDeg, double sweepDeg)
    {
        var geo = new StreamGeometry();
        using (StreamGeometryContext ctx = geo.Open())
        {
            Point start = PointOnCircle(cx, cy, r, startDeg);
            Point end = PointOnCircle(cx, cy, r, startDeg + sweepDeg);
            ctx.BeginFigure(start, false, false);
            bool large = Math.Abs(sweepDeg) > 180;
            ctx.ArcTo(end, new Size(r, r), 0, large,
                sweepDeg >= 0 ? SweepDirection.Clockwise : SweepDirection.Counterclockwise, true, false);
        }
        TryFreeze(geo);
        return geo;
    }

    /// <summary>圆上一点（角度：0 = 12 点方向，顺时针）。</summary>
    private static Point PointOnCircle(double cx, double cy, double r, double angleDeg)
    {
        double rad = KxClockDialCore.AngleToRadians(angleDeg);
        return new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
    }

    /// <summary>
    /// 画数字（视野里永远 12 个）：
    /// <para>小时 = 当前环画数字，另一环只画小圆点；分钟 = 60 根刻度 + 每 5 分一个数字。</para>
    /// <para>当前值位置由指针尖端圆泡显示，这里跳过，避免与圆泡叠字。</para>
    /// </summary>
    private void DrawNumbers(DrawingContext dc, double cx, double cy, KxDialMetrics m)
    {
        double side = Math.Min(ActualWidth, ActualHeight);
        if (Math.Abs(side - _typefaceSide) > 0.5)
        {
            _typefaceSide = side;
            _typeface = CreateTypeface(_fontFamilyName);
        }
        double emSize = _fontSize > 0 ? _fontSize : side * KxClockDialCore.NumberFontRatio;
        if (emSize < 6) emSize = 6;

        int current = CurrentValue;

        if (Mode == KxDialMode.Minute)
        {
            // 60 根刻度：每 5 分一根长刻度（与数字对齐），其余短刻度
            for (int i = 0; i < KxClockDialCore.MinuteTicks; i++)
            {
                bool major = i % 5 == 0;
                double ang = i / (double)KxClockDialCore.MinuteTicks * 360.0;
                DrawTick(dc, cx, cy, m.RingOuter, ang, major);
            }

            // 每 5 分的 12 个数字
            for (int i = 0; i < KxClockDialCore.MinuteTicks; i += 5)
            {
                if (i == current) continue;    // 圆泡已显示
                double ang = i / (double)KxClockDialCore.MinuteTicks * 360.0;
                Point p = PointOnCircle(cx, cy, m.RingOuter, ang);
                DrawCenteredText(dc, i.ToString(CultureInfo.InvariantCulture), p, emSize, ForeBrush);
            }
            return;
        }

        // ── 小时模式：只给"当前那一环"画数字，另一环画小圆点 ──
        bool outerActive = KxClockDialCore.IsOuterRingValue(current, Mode);
        for (int ring = 0; ring < 2; ring++)
        {
            bool isOuter = ring == 0;
            double r = isOuter ? m.RingOuter : m.RingInner;
            bool active = isOuter == outerActive;

            for (int i = 0; i < KxClockDialCore.HourPositions; i++)
            {
                double ang = i / (double)KxClockDialCore.HourPositions * 360.0;
                Point p = PointOnCircle(cx, cy, r, ang);

                if (!active)
                {
                    // 非当前环：小圆点占位（不画数字 → 视野里只有 12 个数字）
                    var dotBrush = new SolidColorBrush(GetColor(MutedBrush))
                    {
                        Opacity = KxClockDialCore.DimDotAlpha / 255.0,
                    };
                    TryFreeze(dotBrush);
                    dc.DrawEllipse(dotBrush, null, p,
                        KxClockDialCore.DimDotRadius, KxClockDialCore.DimDotRadius);
                    continue;
                }

                DrawTick(dc, cx, cy, r, ang, i % 3 == 0);

                int value = isOuter ? i + 12 : i;
                if (value == current) continue;   // 圆泡已显示
                DrawCenteredText(dc, value.ToString(CultureInfo.InvariantCulture), p, emSize, ForeBrush);
            }
        }
    }

    /// <summary>画一根刻度（画在环外侧，长度按主/次）。</summary>
    private void DrawTick(DrawingContext dc, double cx, double cy, double r, double angleDeg, bool major)
    {
        double len = major ? KxClockDialCore.TickMajorLength : KxClockDialCore.TickMinorLength;
        double r1 = r + KxClockDialCore.TickGap;
        Point a = PointOnCircle(cx, cy, r1, angleDeg);
        Point b = PointOnCircle(cx, cy, r1 - len, angleDeg);

        var brush = new SolidColorBrush(GetColor(MutedBrush)) { Opacity = major ? 0.62 : 0.32 };
        TryFreeze(brush);
        var pen = new Pen(brush, major ? 1.5 : 1.0);
        TryFreeze(pen);
        dc.DrawLine(pen, a, b);
    }

    /// <summary>以某点为中心画一段文字。</summary>
    private void DrawCenteredText(DrawingContext dc, string text, Point center, double emSize, Brush brush)
    {
        FormattedText ft = MakeText(text, emSize, brush);
        dc.DrawText(ft, new Point(center.X - ft.Width / 2, center.Y - ft.Height / 2));
    }

    /// <summary>造一段 FormattedText（居中口径统一用它的 Width/Height）。</summary>
    private FormattedText MakeText(string text, double emSize, Brush brush)
    {
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            _typeface, emSize, brush, dpi);
    }

    /// <summary>从 Brush 取一个可用的纯色（渐变刷取首个 GradientStop；取不到用灰）。</summary>
    private static Color GetColor(Brush brush)
    {
        if (brush is SolidColorBrush scb) return scb.Color;
        if (brush is GradientBrush gb && gb.GradientStops.Count > 0) return gb.GradientStops[0].Color;
        return Colors.Gray;
    }

    /// <summary>
    /// 尝试冻结（性能优化）；宿主传进来的 Brush 可能带绑定/动画而不可冻结，
    /// 此时静默跳过——**绝不能因为优化失败让控件渲染抛异常**。
    /// </summary>
    private static void TryFreeze(Freezable f)
    {
        try { f.Freeze(); } catch (InvalidOperationException) { }
    }

    /// <summary>指针：中心 → 当前值细线 + 尖端圆泡（白字）+ 中心小圆点。</summary>
    private void DrawHand(DrawingContext dc, double cx, double cy, KxDialMetrics m)
    {
        double r = KxClockDialCore.RingForValue(CurrentValue, Mode, m);
        Point tip = PointOnCircle(cx, cy, r, _displayAngle);
        Point center = new Point(cx, cy);

        var pen = new Pen(AccentBrush, KxClockDialCore.HandThickness);
        TryFreeze(pen);
        dc.DrawLine(pen, center, tip);

        dc.DrawEllipse(AccentBrush, null, tip, KxClockDialCore.BubbleRadius, KxClockDialCore.BubbleRadius);

        // 圆泡里的值：按泡半径反推字号（直径 30 放两位数），比 NumberFontRatio 大一档
        double tipEm = Math.Max(9, KxClockDialCore.BubbleRadius * 0.86);
        FormattedText ft = MakeText(CurrentValue.ToString(CultureInfo.InvariantCulture),
            tipEm, Brushes.White);
        // 加粗：FormattedText 的 SetFontWeight 可改字形
        ft.SetFontWeight(FontWeights.Bold);
        dc.DrawText(ft, new Point(tip.X - ft.Width / 2, tip.Y - ft.Height / 2));

        dc.DrawEllipse(AccentBrush, null, center,
            KxClockDialCore.CenterDotRadius, KxClockDialCore.CenterDotRadius);
    }

    // =====================================================================
    // 状态同步 / 动画
    // =====================================================================

    /// <summary>把目标角同步到当前值；animate = 是否平滑过渡。</summary>
    private void SyncTargetAngle(bool animate)
    {
        _targetAngle = KxClockDialCore.ValueToAngle(CurrentValue, Mode);
        if (!animate)
        {
            _displayAngle = _targetAngle;
            return;
        }
        EnsureAnimating();
    }

    /// <summary>确保动画在跑（停稳后自动退订，空闲不占 CPU）。</summary>
    private void EnsureAnimating()
    {
        if (_animating) return;
        _animating = true;
        _lastTick = Environment.TickCount;
        System.Windows.Media.CompositionTarget.Rendering += OnRenderingTick;
    }

    /// <summary>每帧把显示角向目标角靠拢（缓动算法在共享内核）。</summary>
    private void OnRenderingTick(object? sender, EventArgs e)
    {
        int now = Environment.TickCount;
        double dt = Math.Min(0.1, (now - _lastTick) / 1000.0);
        _lastTick = now;

        if (KxClockDialCore.IsAngleSettled(_displayAngle, _targetAngle))
        {
            _displayAngle = _targetAngle;
            StopAnimating();
            InvalidateVisual();
            return;
        }

        _displayAngle = KxClockDialCore.StepAngle(_displayAngle, _targetAngle, dt);
        InvalidateVisual();
    }

    private void StopAnimating()
    {
        if (!_animating) return;
        _animating = false;
        System.Windows.Media.CompositionTarget.Rendering -= OnRenderingTick;
    }

    private void RaiseDialValueChanged()
    {
        DialValueChanged?.Invoke(this, EventArgs.Empty);
    }

    // =====================================================================
    // 鼠标 / 键盘
    // =====================================================================

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Keyboard.Focus(this);
        _dragging = true;
        CaptureMouse();
        StopAnimating();          // 拖动直接跟手，动画会让指针"追不上"
        ApplyPoint(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;
        ApplyPoint(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        SyncTargetAngle(true);    // 松手后吸到整刻度
    }

    /// <summary>把鼠标位置换算成值并写回（拖动 / 单击共用）。</summary>
    private void ApplyPoint(Point p)
    {
        KxDialMetrics m = Metrics;
        double cx = KxDialMetrics.CenterX(ActualWidth);
        double cy = KxDialMetrics.CenterY(ActualHeight);
        double dx = p.X - cx;
        double dy = p.Y - cy;
        double dist = Math.Sqrt(dx * dx + dy * dy);

        int v = KxClockDialCore.HitTestValue(dx, dy, dist, m.RingMid, Mode);

        if (Mode == KxDialMode.Hour)
        {
            if (v == Hour)
            {
                _displayAngle = KxClockDialCore.ValueToAngle(v, Mode);
                InvalidateVisual();
                return;
            }
            Hour = v;
        }
        else
        {
            if (v == Minute)
            {
                _displayAngle = KxClockDialCore.ValueToAngle(v, Mode);
                InvalidateVisual();
                return;
            }
            Minute = v;
        }

        _displayAngle = KxClockDialCore.ValueToAngle(v, Mode);   // 拖动时精确跟手
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int dir = 0;
        if (e.Key == Key.Left || e.Key == Key.Down) dir = -1;
        else if (e.Key == Key.Right || e.Key == Key.Up) dir = 1;
        if (dir == 0) return;

        e.Handled = true;
        int next = KxClockDialCore.StepValue(CurrentValue, dir, Mode);
        if (Mode == KxDialMode.Hour) Hour = next;
        else Minute = next;
    }

    /// <summary>控件卸载时一定要退订静态渲染事件（否则控件被静态事件根住，内存泄漏）。</summary>
    protected override void OnVisualParentChanged(DependencyObject oldParent)
    {
        base.OnVisualParentChanged(oldParent);
        if (VisualParent == null) StopAnimating();
    }
}
