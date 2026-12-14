// =========================================================================
// KxClockDial：WPF 时钟表盘（V2.9.0 按"真实钟表"重做，与 WinForms 版同源）
//
// 【干什么】圆形盘面 + 一组 1~12 数字 + 60 根刻度 + 长短两根指针：
//   · 时针（短粗）与分针（长细）**同时显示**，用户直接拖任意一根；
//   · 按下时先选针（角度更近者优先，两针重合时内圈选时针、外圈选分针）；
//   · 拖动时针跨 12 点自动翻转上午/下午，转两圈到次日（Hour 临时越界，
//     由宿主换算日期，见 Shared/KxClockDialCore.cs 的数据模型说明）；
//   · 分针转一圈小时跟着 +1（真实钟表行为）。
//
// 【和 WinForms 版的关系】两个类名相同（各自命名空间下），几何/角度/选针/
//   拖动换算全部来自 `Shared/KxClockDialCore.cs`（两栈链接同一份源文件）。
//   本类只做 DrawingContext 绘制与鼠标键盘事件；**不要在平台层另写一套算法**。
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
//                   Hour="{Binding H}" Minute="{Binding M}"
//                   AccentBrush="{DynamicResource PrimaryBrush}"
//                   ForeBrush="{DynamicResource FgBrush}"
//                   MutedBrush="{DynamicResource MutedBrush}"
//                   FaceBrush="{DynamicResource PanelBrush}"
//                   FaceEdgeBrush="{DynamicResource CardWellBrush}"
//                   TrackBrush="{DynamicResource CardLineBrush}"
//                   DialValueChanged="OnDialChanged"
//                   HandDragCompleted="OnDragCompleted"/>
//   通常不需要直接用：日期时间选择器 `KxDateTimePicker` 已经把它包在卡片里。
//
// 【线程】UI 线程。
// =========================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// 时钟表盘（WPF 版）：单环 1~12 + 60 刻度 + 长短双针，直接拖动选时间。
/// <para>几何/选针/拖动换算全部走 <see cref="KxClockDialCore"/>（与 WinForms 同源）。</para>
/// </summary>
public sealed class KxClockDial : FrameworkElement
{
    // =====================================================================
    // 依赖属性
    // =====================================================================

    /// <summary>
    /// 当前小时（24 小时制）。
    /// <para>【允许越界】拖动时针跨过 24 圈时会出现 25、26…，表示"明天 1 点、2 点"；
    /// 宿主按 <see cref="KxClockDialCore.FloorDiv"/> 换算日期增量，拖动结束后归一化。</para>
    /// </summary>
    public static readonly DependencyProperty HourProperty = DependencyProperty.Register(
        nameof(Hour), typeof(int), typeof(KxClockDial),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnValuePropertyChanged));

    /// <summary>当前分钟（0~59，赋值会回绕）。</summary>
    public static readonly DependencyProperty MinuteProperty = DependencyProperty.Register(
        nameof(Minute), typeof(int), typeof(KxClockDial),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnValuePropertyChanged, CoerceMinute));

    /// <summary>主色（两根指针 / 中心轴 / 当前小时数字）。</summary>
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

    /// <summary>外圈描边与刻度底色。</summary>
    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(KxClockDial),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0xE2, 0xEC, 0xF6)),
            FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>数字颜色（非当前小时）。</summary>
    public static readonly DependencyProperty ForeBrushProperty = DependencyProperty.Register(
        nameof(ForeBrush), typeof(Brush), typeof(KxClockDial),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0x26, 0x38, 0x4C)),
            FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>刻度颜色（弱化）。</summary>
    public static readonly DependencyProperty MutedBrushProperty = DependencyProperty.Register(
        nameof(MutedBrush), typeof(Brush), typeof(KxClockDial),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0xA6, 0xB6, 0xC6)),
            FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>值变化（拖动 / 键盘 / 赋值都会触发；一次拖动内可能触发多次）。</summary>
    public event EventHandler? DialValueChanged;

    /// <summary>
    /// 一次拖动结束（松手）。
    /// <para>宿主收到后应把越界的 <see cref="Hour"/> 归一化（% 24），
    /// 因为跨出的天数已经通过 FloorDiv 加到日期上了。</para>
    /// </summary>
    public event EventHandler? HandDragCompleted;

    // =====================================================================
    // 状态
    // =====================================================================

    /// <summary>正在拖的针。</summary>
    private KxHand _dragHand = KxHand.Hour;

    /// <summary>是否正在拖动。</summary>
    private bool _dragging;

    /// <summary>上一帧鼠标角度（度，0 = 12 点方向）。</summary>
    private double _lastAngle;

    /// <summary>本次拖动累计角度（可超过 ±360，用于连续转圈）。</summary>
    private double _accumDegrees;

    /// <summary>拖动起点的时、分（分针拖动要按"起点 + 增量"换算）。</summary>
    private int _dragStartHour;
    private int _dragStartMinute;

    /// <summary>批量改值期间抑制逐次事件（一次拖动只播一次）。</summary>
    private bool _suppressValueChanged;

    /// <summary>数字字体（按表盘直径比例算；尺寸变化时重建）。</summary>
    private Typeface _typeface = CreateTypeface(null);

    /// <summary>上次构建字体用的尺寸（判重用，避免每帧重建）。</summary>
    private double _typefaceSide = -1;

    /// <summary>宿主字体族名（用于重建 Typeface；null = 用系统默认）。</summary>
    private string? _fontFamilyName;

    /// <summary>宿主要求的字号（0 = 按表盘直径自动算）。</summary>
    private double _fontSize;

    /// <summary>构造：可聚焦 + 手型光标。</summary>
    public KxClockDial()
    {
        Focusable = true;
        FocusVisualStyle = null;   // 输入类控件不挂项目焦点框（项目铁律）
        Cursor = Cursors.Hand;
    }

    // =====================================================================
    // 属性包装 / 校验
    // =====================================================================

    /// <summary>当前小时（24 小时制；拖动跨日时允许暂时越界）。</summary>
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

    /// <summary>外圈描边 / 刻度底色。</summary>
    public Brush TrackBrush
    {
        get => (Brush)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    /// <summary>数字色。</summary>
    public Brush ForeBrush
    {
        get => (Brush)GetValue(ForeBrushProperty);
        set => SetValue(ForeBrushProperty, value);
    }

    /// <summary>刻度色（弱化）。</summary>
    public Brush MutedBrush
    {
        get => (Brush)GetValue(MutedBrushProperty);
        set => SetValue(MutedBrushProperty, value);
    }

    private static object CoerceMinute(DependencyObject d, object baseValue)
    {
        return KxClockDialCore.WrapMinute((int)baseValue);
    }

    private static void OnValuePropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var dial = (KxClockDial)d;
        dial.InvalidateVisual();
        if (!dial._suppressValueChanged) dial.RaiseDialValueChanged();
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

            // 【为什么看本地值】TextElement.FontSize 是继承属性：控件一进可视树就继承到 12，
            // 若按 e.NewValue 记下"宿主要求的字号"，自动分支（0 = 按表盘直径算）永远走不到，
            // 实测 WPF 数字比 WinForms 小约 30%（12 DIP vs 设计 15.75 DIP）。
            // 只有宿主真的显式写了 FontSize（本地值）才算覆盖。
            if (e.Property == FontSizeProperty)
            {
                _fontSize = ReadLocalValue(FontSizeProperty) == DependencyProperty.UnsetValue
                    ? 0
                    : (double)e.NewValue;
            }

            _typeface = CreateTypeface(_fontFamilyName);
            _typefaceSide = -1;
            InvalidateVisual();
        }
    }

    /// <summary>WPF 里 FrameworkElement 没有 FontFamily，这里借 TextBlock 的附加属性做入口。</summary>
    private static readonly DependencyProperty TextElementFontFamilyProperty =
        TextElement.FontFamilyProperty.AddOwner(typeof(KxClockDial));

    private static readonly DependencyProperty FontSizeProperty =
        TextElement.FontSizeProperty.AddOwner(typeof(KxClockDial));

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

    /// <summary>当前尺寸下的一套半径。</summary>
    private KxDialMetrics Metrics
    {
        get { return KxClockDialCore.Metrics(ActualWidth, ActualHeight); }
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
        DrawTicks(dc, cx, cy, m);
        DrawNumbers(dc, cx, cy, m);
        DrawHands(dc, cx, cy, m);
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

    /// <summary>60 根刻度：每 5 分（整点）一根长刻度，其余短刻度。</summary>
    private void DrawTicks(DrawingContext dc, double cx, double cy, KxDialMetrics m)
    {
        double inner = m.Radius * KxClockDialCore.TickInnerRatio;

        for (int i = 0; i < KxClockDialCore.MinuteTicks; i++)
        {
            bool major = i % 5 == 0;
            double outer = m.Radius * (major
                ? KxClockDialCore.TickMajorOuterRatio
                : KxClockDialCore.TickMinorOuterRatio);

            double ang = i / (double)KxClockDialCore.MinuteTicks * 360.0;
            Point a = PointOnCircle(cx, cy, inner, ang);
            Point b = PointOnCircle(cx, cy, outer, ang);

            // 刻度必须用 TrackBrush（轨道色）而不是数字色，否则会压过数字
            var brush = new SolidColorBrush(GetColor(TrackBrush))
            {
                Opacity = major ? 0.95 : 0.55,
            };
            TryFreeze(brush);
            var pen = new Pen(brush, major ? 1.6 : 1.0);
            TryFreeze(pen);
            dc.DrawLine(pen, a, b);
        }
    }

    /// <summary>
    /// 画数字：只有一组 1~12（12 在正上方），当前小时用主色加粗，
    /// 其余用正文色常规字重——一眼能对上"现在选的是几点"。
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

        int currentHour12 = KxClockDialCore.Mod(Hour, 12);
        if (currentHour12 == 0) currentHour12 = 12;

        for (int n = 1; n <= KxClockDialCore.HourPositions; n++)
        {
            double ang = n / (double)KxClockDialCore.HourPositions * 360.0;
            Point p = PointOnCircle(cx, cy, m.NumberRadius, ang);

            bool active = n == currentHour12;
            FormattedText ft = MakeText(n.ToString(CultureInfo.InvariantCulture), emSize,
                active ? AccentBrush : ForeBrush);
            if (active) ft.SetFontWeight(FontWeights.Bold);
            dc.DrawText(ft, new Point(p.X - ft.Width / 2, p.Y - ft.Height / 2));
        }
    }

    /// <summary>长短双针 + 中心轴；正在拖的那根在针尖加一个实心小圆点。</summary>
    private void DrawHands(DrawingContext dc, double cx, double cy, KxDialMetrics m)
    {
        double tail = m.Radius * KxClockDialCore.HandTailRatio;

        // 先画时针（短粗）再画分针（长细）：分针压在时针上方，与真实钟表层次一致
        DrawHand(dc, cx, cy, KxClockDialCore.HourAngle(Hour, Minute),
            m.HourHandLength, KxClockDialCore.HourHandWidth, true, tail);
        DrawHand(dc, cx, cy, KxClockDialCore.MinuteAngle(Minute),
            m.MinuteHandLength, KxClockDialCore.MinuteHandWidth, false, tail);

        // 中心轴：主色圆点 + 表盘底色小点，做出"轴心"层次
        var center = new Point(cx, cy);
        dc.DrawEllipse(AccentBrush, null, center,
            KxClockDialCore.CenterDotRadius, KxClockDialCore.CenterDotRadius);
        dc.DrawEllipse(FaceBrush, null, center,
            KxClockDialCore.CenterPinRadius, KxClockDialCore.CenterPinRadius);
    }

    /// <summary>画一根指针（含反向短尾）；拖动中的那根在针尖加高亮圆点。</summary>
    private void DrawHand(DrawingContext dc, double cx, double cy, double angle,
        double length, double width, bool isHour, double tail)
    {
        Point tip = PointOnCircle(cx, cy, length, angle);
        Point back = PointOnCircle(cx, cy, -tail, angle);

        var pen = new Pen(AccentBrush, width)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
        };
        TryFreeze(pen);
        dc.DrawLine(pen, back, tip);

        if (_dragging && ((_dragHand == KxHand.Hour) == isHour))
        {
            dc.DrawEllipse(AccentBrush, null, tip,
                KxClockDialCore.DragTipDotRadius, KxClockDialCore.DragTipDotRadius);
        }
    }

    /// <summary>圆上一点（角度：0 = 12 点方向，顺时针；负半径表示反向）。</summary>
    private static Point PointOnCircle(double cx, double cy, double r, double angleDeg)
    {
        double rad = KxClockDialCore.AngleToRadians(angleDeg);
        return new Point(cx + r * Math.Cos(rad), cy + r * Math.Sin(rad));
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

    // =====================================================================
    // 鼠标 / 键盘
    // =====================================================================

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (!IsEnabled || _dragging) return;

        Keyboard.Focus(this);
        Point p = e.GetPosition(this);
        KxDialMetrics m = Metrics;
        double cx = KxDialMetrics.CenterX(ActualWidth);
        double cy = KxDialMetrics.CenterY(ActualHeight);
        double dx = p.X - cx;
        double dy = p.Y - cy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        double ratio = m.Radius <= 0 ? 0 : dist / m.Radius;

        // 先选针，再开始累计（按下本身不改值 → 防止误点改时间）
        _dragHand = KxClockDialCore.PickHand(
            KxClockDialCore.AngleOf(dx, dy),
            KxClockDialCore.HourAngle(Hour, Minute),
            KxClockDialCore.MinuteAngle(Minute),
            ratio);
        _dragStartHour = Hour;
        _dragStartMinute = Minute;
        _lastAngle = KxClockDialCore.AngleOf(dx, dy);
        _accumDegrees = 0;
        _dragging = true;
        CaptureMouse();
        InvalidateVisual();   // 让"正在拖的那根针"立刻出现针尖高亮
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;

        Point p = e.GetPosition(this);
        double cx = KxDialMetrics.CenterX(ActualWidth);
        double cy = KxDialMetrics.CenterY(ActualHeight);
        double angle = KxClockDialCore.AngleOf(p.X - cx, p.Y - cy);

        // 逐帧累计（归一化后的增量），这样才能连续转多圈
        _accumDegrees += KxClockDialCore.NormalizeDelta(angle - _lastAngle);
        _lastAngle = angle;
        ApplyDrag();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_dragging) return;
        _dragging = false;
        ReleaseMouseCapture();
        InvalidateVisual();
        HandDragCompleted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>按累计角度把值写回（时针只改时，分针转圈会带着小时走）。</summary>
    private void ApplyDrag()
    {
        _suppressValueChanged = true;
        try
        {
            if (_dragHand == KxHand.Hour)
            {
                Hour = KxClockDialCore.HourFromDrag(_dragStartHour, _accumDegrees);
            }
            else
            {
                KxClockDialCore.TimeFromMinuteDrag(_dragStartHour, _dragStartMinute,
                    _accumDegrees, out int h, out int mn);
                Hour = h;
                Minute = mn;
            }
        }
        finally
        {
            _suppressValueChanged = false;
        }
        RaiseDialValueChanged();
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        bool handled = true;
        switch (e.Key)
        {
            case Key.Up:
                Hour = KxClockDialCore.Mod(Hour + 1, 24);
                break;
            case Key.Down:
                Hour = KxClockDialCore.Mod(Hour - 1, 24);
                break;
            case Key.Right:
                Minute = KxClockDialCore.WrapMinute(Minute + 1);
                break;
            case Key.Left:
                Minute = KxClockDialCore.WrapMinute(Minute - 1);
                break;
            default:
                handled = false;
                break;
        }
        if (handled) e.Handled = true;
    }

    private void RaiseDialValueChanged()
    {
        DialValueChanged?.Invoke(this, EventArgs.Empty);
    }
}
