using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// 悬停变化回调：sender + 数据源行下标（null = 离开所有段）。
/// XAML 事件绑定要求带 sender 签名。
/// </summary>
public delegate void SegmentHoverEventHandler(object? sender, int? sourceIndex);

/// <summary>
/// KxDonutChart —— 交互式环形图 + 环绕气泡【V2.5.0 / V2.5.1 命中滞回】。
///
/// 【干什么】
///   按值把一圈环切成若干段，段间留白；鼠标悬停某段时该段沿中角浮起、提亮，
///   其余段压暗，并在环外侧弹出跟随气泡（标题 + 明细 + 占比）；支持图例反向驱动
///   （<see cref="SetHoverAt"/>），支持载入时从 12 点方向扫入。
///
/// 【为什么需要它（Sinan 2026-11-30 实机反馈）】
///   WPF 没有 CSS conic-gradient，也没有内置环形图；为一个 170px 的图引第三方图表库
///   要背一整套依赖。原实现写在 Sinan 项目里，颜色写死宿主主题键
///   （Brush.Primary / Brush.Panel / Brush.Fg…），换项目就得整段抄走再改键名。
///   沉淀到库后：
///   · 段颜色由数据项直接给 Brush（或给 PaletteKey 让控件查宿主字典），库内零主题键；
///   · 气泡底色/文字色/强调色全部是依赖属性，宿主传自己的主题 Brush；
///   · 交互（浮起/压暗/气泡滑动/入场）原样保留，调用方只给数据与颜色。
///
/// 【怎么用】
///   xmlns:ui="clr-namespace:Kaleidoscope.UI.Controls;assembly=Kaleidoscope.UI"
///
///   <ui:KxDonutChart Width="170" Height="170"
///                    Segments="{Binding Distribution}"
///                    Thickness="21"
///                    FallbackBrush="{DynamicResource Brush.Primary}"
///                    EmptyTrackBrush="{DynamicResource Brush.CardWell}"
///                    TooltipBackground="{DynamicResource Brush.Panel}"
///                    TooltipBorderBrush="{DynamicResource Brush.Border}"
///                    TooltipForeground="{DynamicResource Brush.Fg}"
///                    TooltipMutedForeground="{DynamicResource Brush.Muted}"
///                    TooltipAccentBrush="{DynamicResource Brush.Primary}"
///                    HoverChanged="OnDistributionHoverChanged"/>
///
///   <!-- 数据项（弱类型反射，ViewModel 不必引用 WPF 类型） -->
///   class Row {
///       double Value;          // 必需，段数值（0 不画、不参与命中）
///       Brush? Brush;          // 推荐，段颜色
///       string? PaletteKey;    // 可选，Brush 为空时用它查宿主资源字典（如 "Brush.Primary"）
///       string? Label;         // 气泡标题
///       string? Detail;        // 气泡明细
///       string? PercentText;   // 气泡右下角大字（如 "41.7%"）
///   }
///
/// 【纪律】
///   ① 段颜色优先级：数据项 Brush &gt; PaletteKey 查资源 &gt; <see cref="FallbackBrush"/>；
///   ② 气泡挂在窗口级 AdornerLayer，不用 Popup（Popup 是独立 HWND，窗口移动/DPI 变化
///      时重定位会失败，气泡随机飞到屏幕左上角——宿主实测）；
///   ③ 中心文字不在本控件内，调用方在同一个 Grid 里叠 TextBlock，用 HoverChanged 联动。
/// </summary>
public sealed class KxDonutChart : FrameworkElement
{
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(IEnumerable), typeof(KxDonutChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>环宽（像素）。设计稿 donut 环约 18–21px。</summary>
    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(
        nameof(Thickness), typeof(double), typeof(KxDonutChart),
        new FrameworkPropertyMetadata(18d, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>相邻段之间的空白角度；用细缝区分占比。</summary>
    public static readonly DependencyProperty GapDegreesProperty = DependencyProperty.Register(
        nameof(GapDegrees), typeof(double), typeof(KxDonutChart),
        new FrameworkPropertyMetadata(1.6d, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>数据项既没有 Brush 也没有 PaletteKey 时用的段颜色，默认暖橙。</summary>
    public static readonly DependencyProperty FallbackBrushProperty = DependencyProperty.Register(
        nameof(FallbackBrush), typeof(Brush), typeof(KxDonutChart),
        new FrameworkPropertyMetadata(Brushes.Orange, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>全 0 / 空数据时的底槽颜色；为空时用 <see cref="FallbackBrush"/> 的 12%。</summary>
    public static readonly DependencyProperty EmptyTrackBrushProperty = DependencyProperty.Register(
        nameof(EmptyTrackBrush), typeof(Brush), typeof(KxDonutChart),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>气泡底色；为空用系统窗口色。</summary>
    public static readonly DependencyProperty TooltipBackgroundProperty = DependencyProperty.Register(
        nameof(TooltipBackground), typeof(Brush), typeof(KxDonutChart),
        new PropertyMetadata(null));

    /// <summary>气泡描边；为空用系统控件暗色。</summary>
    public static readonly DependencyProperty TooltipBorderBrushProperty = DependencyProperty.Register(
        nameof(TooltipBorderBrush), typeof(Brush), typeof(KxDonutChart),
        new PropertyMetadata(null));

    /// <summary>气泡标题色；为空用系统控件文字色。</summary>
    public static readonly DependencyProperty TooltipForegroundProperty = DependencyProperty.Register(
        nameof(TooltipForeground), typeof(Brush), typeof(KxDonutChart),
        new PropertyMetadata(null));

    /// <summary>气泡明细色；为空用系统灰字。</summary>
    public static readonly DependencyProperty TooltipMutedForegroundProperty = DependencyProperty.Register(
        nameof(TooltipMutedForeground), typeof(Brush), typeof(KxDonutChart),
        new PropertyMetadata(null));

    /// <summary>气泡占比大字色；为空时用悬停段颜色。</summary>
    public static readonly DependencyProperty TooltipAccentBrushProperty = DependencyProperty.Register(
        nameof(TooltipAccentBrush), typeof(Brush), typeof(KxDonutChart),
        new PropertyMetadata(null));

    /// <summary>悬停段浮起距离（像素）。</summary>
    private const double LiftDistance = 5;

    // ---- 命中滞回（2026-11-30 宿主实测"边缘疯狂抖动"后加） ----
    // 现象：鼠标从圆心向外推到环内缘，刚选中扇区就沿中角外浮 5px，视觉内缘跳开，
    // 人手会下意识追着边缘微调；1px 的移动就让命中在"段内/段外"之间反复，
    // 扇区随之每帧浮起/回落，看起来就是疯狂切换。从圆外向内推没这个问题——
    // 浮起是迎着鼠标跳，鼠标更深地落在段里。
    // 解法：进入用严格边界（内侧只放 1px，外侧放 3px），退出用更宽的滞回带
    // （径向 9px、角度 3°）。边界变成"单向门"，鼠标停在边缘不再来回切换。

    /// <summary>进入环带时内侧的容差：必须真正压到环体才亮，空心区不误选。</summary>
    private const double EnterInnerSlack = 1;

    /// <summary>进入环带时外侧的容差：外缘略微宽容，从外向内好点中。</summary>
    private const double EnterOuterSlack = 3;

    /// <summary>已选中段的径向退出容差：超出环体 ±9px 才取消，覆盖浮起位移。</summary>
    private const double ExitRadialSlack = 9;

    /// <summary>已选中段的角度退出容差：越过段边界 3° 内仍保持，防切线方向抖动。</summary>
    private const double ExitAngleSlack = 3;

    /// <summary>非悬停段的透明度（聚焦效果：其他段让位给悬停段）。</summary>
    private const double DimmedAlpha = 0.42;

    /// <summary>悬停段颜色向白色混合的比例（提亮），比换 hover 专用色更贴主题。</summary>
    private const double HighlightMix = 0.18;

    /// <summary>入场时长（毫秒）：180ms 扫入，QuadraticEase 减速。</summary>
    private const int EntryDurationMs = 180;

    /// <summary>数据源集合；每项按上文约定反射读取字段。</summary>
    public IEnumerable? Segments
    {
        get => (IEnumerable?)GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    /// <summary>环宽（像素）。</summary>
    public double Thickness
    {
        get => (double)GetValue(ThicknessProperty);
        set => SetValue(ThicknessProperty, value);
    }

    /// <summary>段间空白角度。</summary>
    public double GapDegrees
    {
        get => (double)GetValue(GapDegreesProperty);
        set => SetValue(GapDegreesProperty, value);
    }

    /// <summary>兜底段颜色。</summary>
    public Brush? FallbackBrush
    {
        get => (Brush?)GetValue(FallbackBrushProperty);
        set => SetValue(FallbackBrushProperty, value);
    }

    /// <summary>空数据底槽颜色；为空时用兜底色 12%。</summary>
    public Brush? EmptyTrackBrush
    {
        get => (Brush?)GetValue(EmptyTrackBrushProperty);
        set => SetValue(EmptyTrackBrushProperty, value);
    }

    /// <summary>气泡底色。</summary>
    public Brush? TooltipBackground
    {
        get => (Brush?)GetValue(TooltipBackgroundProperty);
        set => SetValue(TooltipBackgroundProperty, value);
    }

    /// <summary>气泡描边。</summary>
    public Brush? TooltipBorderBrush
    {
        get => (Brush?)GetValue(TooltipBorderBrushProperty);
        set => SetValue(TooltipBorderBrushProperty, value);
    }

    /// <summary>气泡标题色。</summary>
    public Brush? TooltipForeground
    {
        get => (Brush?)GetValue(TooltipForegroundProperty);
        set => SetValue(TooltipForegroundProperty, value);
    }

    /// <summary>气泡明细色。</summary>
    public Brush? TooltipMutedForeground
    {
        get => (Brush?)GetValue(TooltipMutedForegroundProperty);
        set => SetValue(TooltipMutedForegroundProperty, value);
    }

    /// <summary>气泡占比大字色；为空用悬停段颜色。</summary>
    public Brush? TooltipAccentBrush
    {
        get => (Brush?)GetValue(TooltipAccentBrushProperty);
        set => SetValue(TooltipAccentBrushProperty, value);
    }

    /// <summary>
    /// 悬停变化通知。参数是数据源（<see cref="Segments"/>）里的行下标，null 表示离开所有段。
    /// 页面 glue 用它联动中心数字；图例行反向驱动走 <see cref="SetHoverAt"/>。
    /// </summary>
    public event SegmentHoverEventHandler? HoverChanged;

    // ------------------------------------------------------------------
    // 交互状态
    // ------------------------------------------------------------------

    /// <summary>段渲染快照：OnRender、命中测试、气泡共用同一份数据。</summary>
    private List<Segment>? _segments;

    private Point _center;
    private double _radius;
    private double _thickness;

    /// <summary>当前悬停段（_segments 下标；-1 = 无）。</summary>
    private int _hoverIndex = -1;

    /// <summary>悬停段当前实际浮起距离（插值趋近 LiftDistance / 0）。</summary>
    private double _liftOffset;

    /// <summary>非悬停段当前实际压暗程度（插值趋近 DimmedAlpha / 1）。</summary>
    private double _normalAlpha = 1;

    private readonly TextBlock _tipTitle = new();
    private readonly TextBlock _tipDetail = new();
    private readonly TextBlock _tipPercent = new();
    private readonly Ellipse _tipDot = new();
    private readonly StackPanel _tipHead = new();

    /// <summary>气泡装饰器（Loaded 时挂到窗口级 AdornerLayer；离屏测试可能拿不到 layer，保持 null 安全）。</summary>
    private TooltipAdorner? _adorner;

    /// <summary>气泡所在的 AdornerLayer：必须是窗口级那一层，不能是滚动态内部层。</summary>
    private AdornerLayer? _adornerLayer;

    private bool _subscribedRendering;
    private bool _entryAnimated;

    /// <summary>入场扫入进度 0→1（RenderingTick 驱动；起点由 PlayEntryAnimation 归零）。</summary>
    private double _sweepProgress = 1;
    private DateTime _entryStart = DateTime.UtcNow;

    public KxDonutChart()
    {
        // 气泡内容一次构建、每次悬停改文案/颜色；颜色在 FillTooltip 里按依赖属性解析，
        // 宿主主题切换后下一次悬停即生效（内容只建一份，不随主题重建）。
        _tipDot.Width = 8;
        _tipDot.Height = 8;
        _tipDot.VerticalAlignment = VerticalAlignment.Center;
        _tipTitle.FontSize = 12.5;
        _tipTitle.FontWeight = FontWeights.SemiBold;
        _tipTitle.VerticalAlignment = VerticalAlignment.Center;
        _tipHead.Orientation = Orientation.Horizontal;
        _tipHead.Children.Add(_tipDot);
        _tipHead.Children.Add(_tipTitle);

        _tipDetail.FontSize = 11;
        _tipDetail.Margin = new Thickness(0, 5, 0, 0);
        _tipPercent.FontSize = 17;
        _tipPercent.FontWeight = FontWeights.Bold;
        _tipPercent.Margin = new Thickness(0, 4, 0, 0);

        Loaded += (_, _) =>
        {
            PlayEntryAnimation();
            CompositionTarget.Rendering -= OnRenderingTick;
            CompositionTarget.Rendering += OnRenderingTick;
            _subscribedRendering = true;
            if (_adorner == null)
            {
                _adorner = new TooltipAdorner(this);
                _adornerLayer = FindWindowAdornerLayer(this);
                _adornerLayer?.Add(_adorner);
            }
        };
        Unloaded += (_, _) =>
        {
            if (_subscribedRendering)
            {
                CompositionTarget.Rendering -= OnRenderingTick;
                _subscribedRendering = false;
            }
            if (_adorner != null)
            {
                _adornerLayer?.Remove(_adorner);
                _adorner = null;
                _adornerLayer = null;
            }
        };
    }

    /// <summary>
    /// 取窗口级 AdornerLayer（Window 模板里的 AdornerDecorator 那一层）。
    ///
    /// 为什么不能直接用 `AdornerLayer.GetAdornerLayer(this)`：页面根是 ScrollViewer 时，
    /// 它内部的 ScrollContentPresenter 自带一层 AdornerLayer；GetAdornerLayer 返回最近的
    /// 这一层，气泡会被 ScrollViewer 视口裁剪——左侧段的气泡向左展开、贴到页面边距时
    /// 被切掉一半（宿主实测）。沿视觉树一路向上找最外层的 AdornerDecorator，
    /// 再取它自己的 AdornerLayer，气泡就能覆盖到卡片外/页面边距外而不被裁剪。
    /// </summary>
    private static AdornerLayer? FindWindowAdornerLayer(Visual from)
    {
        AdornerDecorator? outermost = null;
        DependencyObject? node = VisualTreeHelper.GetParent(from);
        while (node != null)
        {
            if (node is AdornerDecorator decorator) outermost = decorator; // 继续向上，取最外层
            node = VisualTreeHelper.GetParent(node);
        }
        if (outermost != null)
        {
            int count = VisualTreeHelper.GetChildrenCount(outermost);
            for (int i = 0; i < count; i++)
                if (VisualTreeHelper.GetChild(outermost, i) is AdornerLayer layer) return layer;
        }
        return AdornerLayer.GetAdornerLayer(from);
    }

    /// <summary>气泡外壳：圆角卡 + 柔投影（颜色在 FillTooltip 里按依赖属性刷新）。</summary>
    private Border BuildTooltipShell()
    {
        var stack = new StackPanel { MinWidth = 132 };
        stack.Children.Add(_tipHead);
        stack.Children.Add(_tipDetail);
        stack.Children.Add(_tipPercent);

        return new Border
        {
            CornerRadius = new CornerRadius(11),
            Padding = new Thickness(11, 9, 11, 10),
            Child = stack,
            Effect = new DropShadowEffect
            {
                BlurRadius = 14,
                ShadowDepth = 3,
                Opacity = 0.26
            }
        };
    }

    // ------------------------------------------------------------------
    // 悬停入口（鼠标 + 图例联动）
    // ------------------------------------------------------------------

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_segments == null || _segments.Count == 0) return;

        var pos = e.GetPosition(this);
        int index = HitTest(pos);
        if (index == _hoverIndex)
        {
            // 同段内移动：气泡锚定段外侧不动，无需任何更新（环绕式定位）。
            return;
        }

        _hoverIndex = index;
        InvalidateVisual();
        UpdatePopup();
        HoverChanged?.Invoke(this, index < 0 ? null : _segments[index].SourceIndex);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        SetHoverInternal(-1);
    }

    /// <summary>
    /// 自绘命中测试：按"环带"判定，不依赖绘制几何的描边命中。
    ///
    /// 【为什么必须重写】宿主 2026-11-30 实测：WPF 对 StreamGeometry 弧线 + 粗 Pen 的
    /// <c>StrokeContains</c> 在环带边缘不稳定——鼠标物理位置完全不动，<c>Mouse.DirectlyOver</c>
    /// 却在"图表"和下层卡片 Border 之间每 2~3ms 跳一次，触发 OnMouseLeave/OnMouseMove
    /// 无限循环，表现正是"贴内缘微调疯狂切换"。日志证据：MouseLeave 时
    /// <c>over=Border#</c>（卡片）、<c>selfOver=False</c>，而 <c>d=68</c> 明明在 64~85 的环体上。
    ///
    /// 【判定口径】与绘制共用同一组 <see cref="_center"/>/<see cref="_radius"/>/<see cref="_thickness"/>，
    /// 视觉与命中严格一致；范围含退出滞回带（径向 ±<see cref="ExitRadialSlack"/>），
    /// 保证从圆心向外推、或浮起动画期间鼠标短暂处于内缘附近时控件持续收到 MouseMove，
    /// 由 <see cref="HitTest"/> 的滞回逻辑决定"选中/保持/取消"。
    /// 空心区（r &lt; inner - 滞回）不命中，中心文字与卡片可正常接收鼠标。
    /// </summary>
    protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters)
    {
        if (_segments is { Count: > 0 })
        {
            var p = hitTestParameters.HitPoint;
            double dx = p.X - _center.X;
            double dy = p.Y - _center.Y;
            double d = Math.Sqrt(dx * dx + dy * dy);
            double inner = _radius - _thickness / 2;
            double outer = _radius + _thickness / 2;
            if (d >= inner - ExitRadialSlack && d <= outer + ExitRadialSlack)
                return new PointHitTestResult(this, p);
        }
        return base.HitTestCore(hitTestParameters);
    }

    /// <summary>
    /// 图例联动入口：按数据源行下标设置悬停（反射在 <see cref="BuildSegments"/> 时已缓存 SourceIndex）。
    /// 图例侧不弹气泡（气泡只跟鼠标走），只做扇区浮起与中心联动。
    /// </summary>
    public void SetHoverAt(int sourceIndex)
    {
        var index = _segments?.FindIndex(s => s.SourceIndex == sourceIndex) ?? -1;
        if (index == _hoverIndex) return;
        SetHoverInternal(index);
    }

    /// <summary>图例 MouseLeave / 页面 glue 的取消入口。</summary>
    public void ClearHover()
    {
        if (_hoverIndex >= 0) SetHoverInternal(-1);
    }

    private void SetHoverInternal(int index)
    {
        if (_hoverIndex == index) return;
        _hoverIndex = index;
        InvalidateVisual();
        HoverChanged?.Invoke(this,
            index >= 0 && index < (_segments?.Count ?? 0) ? _segments![index].SourceIndex : null);

        if (index < 0)
        {
            HidePopup();
        }
        else
        {
            // 图例联动也按段外侧锚定（不依赖鼠标位置）；鼠标不在图上时不弹。
            UpdatePopup(show: IsMouseOver);
        }
    }

    // ------------------------------------------------------------------
    // 段解析（OnRender / 命中测试 / 气泡共用）
    // ------------------------------------------------------------------

    private sealed class Segment
    {
        public double Value;
        public double Start;   // 起始角（度，12 点 = -90）
        public double Sweep;   // 占用角
        public Brush BaseBrush = default!;
        public Brush HoverBrush = default!;
        public int SourceIndex;
        public string Label = "";
        public string Detail = "";
        public string PercentText = "";
    }

    /// <summary>解析 Segments（反射弱类型）为渲染快照。Segments 变化时由 OnRender 重建。</summary>
    private List<Segment> BuildSegments()
    {
        var list = new List<Segment>();
        double total = 0;
        var pending = new List<Segment>();

        int sourceIndex = 0;
        foreach (var item in Segments ?? Array.Empty<object>())
        {
            var type = item!.GetType();
            double value = ReadDouble(type, item, "Value");
            var source = sourceIndex++;
            if (value <= 0) continue;

            var brush = ResolveSegmentBrush(type, item);
            pending.Add(new Segment
            {
                Value = value,
                BaseBrush = brush,
                SourceIndex = source,
                Label = type.GetProperty("Label")?.GetValue(item) as string ?? "",
                Detail = type.GetProperty("Detail")?.GetValue(item) as string ?? "",
                PercentText = type.GetProperty("PercentText")?.GetValue(item) as string ?? ""
            });
            total += value;
        }

        double start = -90; // 12 点方向顺时针，与设计稿 conic-gradient 一致
        foreach (var seg in pending)
        {
            seg.Start = start;
            seg.Sweep = 360 * seg.Value / total;
            seg.HoverBrush = Lighten(seg.BaseBrush, HighlightMix);
            start += seg.Sweep;
            list.Add(seg);
        }
        return list;
    }

    /// <summary>
    /// 段颜色解析顺序：数据项 Brush 属性 → PaletteKey 查宿主资源字典 → FallbackBrush → 暖橙。
    /// 同时支持两种约定，是为了让"ViewModel 不想引用 WPF Brush"的项目继续用字符串键，
    /// 而新项目可以直接给 Brush（主题切换由调用方负责）。
    /// </summary>
    private Brush ResolveSegmentBrush(Type type, object item)
    {
        if (type.GetProperty("Brush")?.GetValue(item) is Brush direct)
            return direct;

        if (type.GetProperty("PaletteKey")?.GetValue(item) is string key)
        {
            if (TryFindResource(key) is Brush fromKey)
                return fromKey;
        }

        return FallbackBrush ?? Brushes.Orange;
    }

    // ------------------------------------------------------------------
    // 渲染
    // ------------------------------------------------------------------

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 2 || h <= 2 || Segments == null) return;

        double size = Math.Min(w, h);
        _thickness = Math.Max(1, Math.Min(Thickness, size / 2 - 1));
        _radius = (size - _thickness) / 2;
        _center = new Point(w / 2, h / 2);

        _segments = BuildSegments();
        // 数据变化后段数可能减少：旧的悬停下标可能越界，先归一，避免渲染/气泡取错段。
        if (_hoverIndex >= _segments.Count) _hoverIndex = -1;
        if (_segments.Count == 0)
        {
            // 全 0 时画一圈空槽，避免中心文字悬空。
            var empty = EmptyTrackBrush
                        ?? WithAlpha(FallbackBrush ?? Brushes.Orange, 0.12);
            dc.DrawEllipse(null, new Pen(empty, _thickness), _center, _radius, _radius);
            return;
        }

        bool anyHover = _hoverIndex >= 0;
        // net472 没有 Math.Clamp，手写钳制保持双目标可编译。
        double progress = Math.Min(1, Math.Max(0, _sweepProgress));
        double sweepBudget = 360 * progress; // 入场扫入：从 12 点起累计可见角

        foreach (var seg in _segments)
        {
            // 入场裁剪：该段可见部分 = 全局扫入进度落在本段范围内的角度。
            double visible = Math.Min(seg.Sweep, Math.Max(0, sweepBudget - (seg.Start + 90)));
            if (visible < 0.2) continue;

            bool isHover = _hoverIndex >= 0 && _hoverIndex < _segments.Count
                           && seg == _segments[_hoverIndex];
            var brush = isHover ? seg.HoverBrush
                : anyHover ? WithAlpha(seg.BaseBrush, _normalAlpha)
                : seg.BaseBrush;

            // 悬停浮起：沿中角方向平移（位移向量随段角度变化，视觉是"扇区被顶出来"）。
            var center = _center;
            if (isHover && _liftOffset > 0.05)
            {
                var lift = Direction(seg.Start + seg.Sweep / 2, _liftOffset);
                center = new Point(_center.X + lift.X, _center.Y + lift.Y);
            }

            double drawn = Math.Max(0.4, visible - GapDegrees);
            var pen = new Pen(brush, _thickness)
            {
                StartLineCap = PenLineCap.Flat,
                EndLineCap = PenLineCap.Flat
            };

            // 悬停观感 = 沿中角浮起 5px + 颜色提亮 + 其余段压暗；不加投影——
            // DrawingContext.PushEffect 只接受已废弃的 BitmapEffect（.NET Core 里是 no-op），
            // 而整控件套 DropShadowEffect 会让空槽一起投影，得不偿失。
            DrawSegment(dc, center, pen, seg.Start, drawn);
        }
    }

    private void DrawSegment(DrawingContext dc, Point center, Pen pen, double start, double drawn)
    {
        if (drawn >= 359.4)
        {
            dc.DrawEllipse(null, pen, center, _radius, _radius);
        }
        else
        {
            dc.DrawGeometry(null, pen, BuildArc(center, _radius, start, drawn));
        }
    }

    // ------------------------------------------------------------------
    // 命中测试
    // ------------------------------------------------------------------

    /// <summary>
    /// 命中测试（带滞回）。返回值是 <see cref="_segments"/> 的下标，-1 = 不在任何段上。
    ///
    /// 判定顺序：
    /// ① 当前悬停段仍落在"退出带"内（径向 ±9px、角度自适应且 ≥3°）→ 原样保持。
    ///    这是防抖动的核心：鼠标停在浮起扇区的边缘时，即使静态几何已判出界，
    ///    也不会立刻取消，避免"选中→扇区外跳→视觉出界→再选中"的每帧振荡。
    ///    退出角度按半径放大到 atan2(浮起距离+2, 内缘半径)：内缘半径小，5px 平移
    ///    会让端点视觉旋转 4~7°，固定 3° 只够外缘用。
    /// ② 否则按严格进入边界（内侧 +1px、外侧 +3px）重新找段；
    /// ③ 段的有效角度扣掉半个绘制缝隙（缝隙中线即切换边界），
    ///    鼠标越过视觉缝隙的一半才换段，与眼睛看到的边界一致。
    /// </summary>
    private int HitTest(Point pos)
    {
        if (_segments == null || _segments.Count == 0) return -1;

        var dx = pos.X - _center.X;
        var dy = pos.Y - _center.Y;
        double distance = Math.Sqrt(dx * dx + dy * dy);

        // 屏幕 Y 向下，atan2 直接给屏幕角；换算成"12 点顺时针"角度再配段。
        double angle = Math.Atan2(dy, dx) * 180 / Math.PI; // -180..180，0 = 3 点方向
        double clock = ((angle + 90) % 360 + 360) % 360;   // 0..360，0 = 12 点

        double inner = _radius - _thickness / 2;
        double outer = _radius + _thickness / 2;

        // ① 滞回保持：已选中段只要还在放宽后的带内就继续选中。
        if (_hoverIndex >= 0 && _hoverIndex < _segments.Count)
        {
            var current = _segments[_hoverIndex];

            // 退出角度按当前半径自适应：浮起是"沿中角平移 5px"，内缘半径只有 ~55-70px，
            // 平移会把扇区内缘端点视觉旋转 ≈ atan(lift / inner)（约 4~7°）；
            // 固定 3° 在外缘够用、在内缘不够——这正是"贴内缘微调还抖"的根因。
            double exitAngle = Math.Max(
                ExitAngleSlack,
                Math.Atan2(_liftOffset + 2, Math.Max(1, inner)) * 180 / Math.PI);

            if (distance >= inner - ExitRadialSlack
                && distance <= outer + ExitRadialSlack
                && IsWithinSegment(current, clock, exitAngle))
            {
                return _hoverIndex;
            }
        }

        // ② 进入判定：内侧不放宽（空心区不误选），外侧略宽容。
        if (distance < inner + EnterInnerSlack || distance > outer + EnterOuterSlack)
            return -1;

        // ③ 按角度找段：段尾缝隙的中线是切换边界。
        for (int i = 0; i < _segments.Count; i++)
        {
            if (IsWithinSegment(_segments[i], clock, 0))
                return i;
        }
        return -1;
    }

    /// <summary>
    /// 判断"12 点顺时针角度"是否落在段内。
    ///
    /// 【区间定义】绘制时每段尾部留了 <see cref="GapDegrees"/> 的缝，命中把缝从中线劈开：
    /// 段的有效区间 = <c>[Start - Gap/2, Start + Sweep - Gap/2]</c>，相邻两段在缝隙中线
    /// 无缝衔接。旧实现只扣尾部、不补头部，缝隙后半是"谁都不选"的空洞——鼠标沿内缘
    /// 切线移动时会"选中→取消→选中"地闪，视觉上也是抖动。
    ///
    /// 【退出滞回】<paramref name="extraDegrees"/> 只由"已选中"的退出判定传入，头尾都要放宽：
    /// 浮起沿中角平移 5px，内缘半径小，端点会被视觉旋转 4~7°；只放尾不放头，
    /// 从段头一侧越界仍会立刻退出。
    /// </summary>
    private bool IsWithinSegment(Segment seg, double clock, double extraDegrees)
    {
        double relative = ((clock - (seg.Start + 90) + GapDegrees / 2) % 360 + 360) % 360;
        if (relative <= seg.Sweep + extraDegrees)
            return true;

        // 从段头方向越界：relative 接近 360，等价于负的小角度。
        return extraDegrees > 0 && relative >= 360 - extraDegrees;
    }

    // ------------------------------------------------------------------
    // 气泡
    // ------------------------------------------------------------------

    private void UpdatePopup(bool show = true)
    {
        if (_hoverIndex < 0 || _segments == null) { HidePopup(); return; }
        var seg = _segments[_hoverIndex];
        if (!show) { HidePopup(); return; }

        FillTooltip(seg);
        var adorner = _adorner;
        if (adorner == null) return; // Loaded 前不会触发悬停，null 仅出现在离屏测试
        adorner.Show();
        adorner.AnchorTo(SegmentAnchor(seg), seg);
    }

    /// <summary>
    /// 气泡锚点：悬停段中角方向、环外一点（半径 + 浮起距离 + 14px 间隙）。
    /// 气泡锚定在段外侧而不是跟随鼠标——"环绕扇形图"布局，永远不遮扇区；
    /// 同段内移动鼠标气泡不动，切段时气泡沿环平滑滑动（见 TooltipAdorner.Tick）。
    /// </summary>
    private Point SegmentAnchor(Segment seg)
    {
        var dir = Direction(seg.Start + seg.Sweep / 2, _radius + LiftDistance + 14);
        return new Point(_center.X + dir.X, _center.Y + dir.Y);
    }

    private void HidePopup() => _adorner?.Hide();

    /// <summary>
    /// 气泡装饰器：挂在控件所在窗口的 AdornerLayer 上，与控件同窗口同坐标系。
    /// 为什么不用 Popup：Popup 是独立 HWND，宿主窗口移动 / DPI 变化 / 关闭重开的间隙里
    /// 重定位失败时，会把 RelativePoint 的相对偏移当屏幕绝对坐标用——气泡随机飞到屏幕
    /// 左上角（宿主实测）。Adorner 只改一次 Arrange，不存在窗口级重定位 bug。
    ///
    /// 定位策略（环绕式）：气泡整体放在锚点的外侧象限——锚点在环右侧时气泡左缘贴锚点
    /// 向右展开，左侧时右缘贴锚点向左展开，上下同理；展开方向由段中角方向向量决定，
    /// 气泡矩形不与环外接圆重叠，扇区与图例都不被遮住。位置按窗口边界钳制（环绕布局
    /// 常超出控件范围，但不能出窗口），切换段时按指数平滑滑向新位置（≈150ms，与扇区
    /// 浮起同一节奏）。
    /// </summary>
    private sealed class TooltipAdorner : Adorner
    {
        private readonly Border _shell;
        private Point _position;
        private Point _target;
        private bool _visible;
        private bool _hasTarget;

        /// <summary>外壳供 FillTooltip 改文案/配色（KxDonutChart 持有内容控件，adorner 只管摆放）。</summary>
        public Border Shell => _shell;

        public TooltipAdorner(KxDonutChart adorned) : base(adorned)
        {
            // 气泡必须整体鼠标穿透（2026-11-30 宿主实测）：
            // Adorner 的 ArrangeOverride 覆盖整个被装饰控件，只要它参与命中测试，鼠标一选中
            // 扇区气泡弹出就会把鼠标从图表上抢走（MouseLeave → 气泡隐藏 → 再选中）。
            // 注意：本轮"贴内缘疯狂切换"的真正根因是自绘弧线 StrokeContains 不稳定（见
            // KxDonutChart.HitTestCore 注释），关闭气泡后仍会抖；气泡穿透是必要防御而非根因修复。
            // 这里三保险：Adorner 级穿透 + Shell 级穿透 + HitTestCore 返回 null。
            IsHitTestVisible = false;
            Focusable = false;
            _shell = adorned.BuildTooltipShell();
            _shell.IsHitTestVisible = false;
            _shell.Focusable = false;
            _shell.Visibility = Visibility.Collapsed;
            AddVisualChild(_shell);
        }

        /// <summary>
        /// 命中测试直接返回 null：VisualTreeHelper.HitTest 不检查 IsHitTestVisible，
        /// 只设属性仍可能被命中外层 Adorner 边界，这里从源头保证气泡绝不参与鼠标命中。
        /// 气泡是纯装饰，任何鼠标事件都应落到下方图表/卡片。
        /// </summary>
        protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters) => null;

        /// <summary>
        /// 环绕定位。先强制 Measure 拿气泡实测尺寸（首帧 DesiredSize 在 Arrange 前就能用）；
        /// 首次出现直接落在目标位（无滑动），后续切段只更新目标、由 Tick 平滑趋近。
        /// </summary>
        public void AnchorTo(Point anchor, Segment seg)
        {
            _shell.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = _shell.DesiredSize.Width > 0 ? _shell.DesiredSize.Width : 150;
            double h = _shell.DesiredSize.Height > 0 ? _shell.DesiredSize.Height : 84;

            // 段中角方向向量决定展开象限：dx≥0 气泡向右展开（左缘贴锚点），dy≥0 向下（顶贴锚点）。
            var dir = Direction(seg.Start + seg.Sweep / 2, 1);
            double x = dir.X >= 0 ? anchor.X : anchor.X - w;
            double y = dir.Y >= 0 ? anchor.Y : anchor.Y - h;

            _target = ClampToWindow(x, y, w, h);
            if (!_hasTarget)
            {
                _position = _target;
                _hasTarget = true;
                InvalidateArrange();
            }
        }

        /// <summary>渲染帧驱动（KxDonutChart.OnRenderingTick 调用）：向目标位置指数趋近，静止零开销。</summary>
        public void Tick()
        {
            if (!_visible || !_hasTarget) return;
            double dx = _target.X - _position.X;
            double dy = _target.Y - _position.Y;
            if (Math.Abs(dx) < 0.5 && Math.Abs(dy) < 0.5)
            {
                if (_position != _target)
                {
                    _position = _target;
                    InvalidateArrange();
                }
                return;
            }
            _position = new Point(_position.X + dx * 0.25, _position.Y + dy * 0.25);
            InvalidateArrange();
        }

        /// <summary>气泡可超出控件边界（环绕布局），但钳制在宿主窗口内，不出屏。</summary>
        private Point ClampToWindow(double x, double y, double w, double h)
        {
            if (AdornedElement is FrameworkElement fe && Window.GetWindow(fe) is Window win)
            {
                var origin = fe.TransformToVisual(win).Transform(new Point(0, 0));
                const double margin = 8;
                if (origin.X + x < margin) x = margin - origin.X;
                if (origin.X + x + w > win.ActualWidth - margin)
                    x = win.ActualWidth - margin - w - origin.X;
                if (origin.Y + y < margin) y = margin - origin.Y;
                if (origin.Y + y + h > win.ActualHeight - margin)
                    y = win.ActualHeight - margin - h - origin.Y;
            }
            return new Point(x, y);
        }

        public void Show()
        {
            if (_visible) return;
            _visible = true;
            _shell.Visibility = Visibility.Visible;
            InvalidateArrange();
        }

        public void Hide()
        {
            if (!_visible) return;
            _visible = false;
            _shell.Visibility = Visibility.Collapsed;
        }

        protected override int VisualChildrenCount => 1;

        protected override Visual GetVisualChild(int index) => _shell;

        protected override Size MeasureOverride(Size constraint)
        {
            _shell.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return constraint;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            _shell.Arrange(new Rect(_position, _shell.DesiredSize));
            return finalSize;
        }
    }

    /// <summary>
    /// 刷新气泡文案与配色。颜色优先取宿主注入的依赖属性，为空时退回系统色，
    /// 保证"不配颜色也能看"，同时暗色主题由宿主传 Brush 即可完全跟随。
    /// </summary>
    private void FillTooltip(Segment seg)
    {
        if (_adorner?.Shell is Border shell)
        {
            shell.Background = TooltipBackground ?? SystemColors.WindowBrush;
            shell.BorderBrush = TooltipBorderBrush ?? SystemColors.ControlDarkBrush;
            shell.BorderThickness = new Thickness(1);
        }

        _tipDot.Fill = seg.BaseBrush;
        _tipTitle.Foreground = TooltipForeground ?? SystemColors.ControlTextBrush;
        _tipTitle.Text = string.IsNullOrEmpty(seg.Label) ? "占比" : seg.Label;
        _tipDetail.Foreground = TooltipMutedForeground ?? SystemColors.GrayTextBrush;
        _tipDetail.Text = seg.Detail;
        _tipDetail.Visibility = string.IsNullOrEmpty(seg.Detail) ? Visibility.Collapsed : Visibility.Visible;
        _tipPercent.Foreground = TooltipAccentBrush ?? seg.BaseBrush;
        _tipPercent.Text = seg.PercentText;
        _tipPercent.Visibility = string.IsNullOrEmpty(seg.PercentText) ? Visibility.Collapsed : Visibility.Visible;
    }

    // ------------------------------------------------------------------
    // 平滑过渡（CompositionTarget.Rendering 指数平滑）
    // ------------------------------------------------------------------

    private void OnRenderingTick(object? sender, EventArgs e)
    {
        bool dirty = false;

        // 入场扫入：Linear 进度按 elapsed 转 QuadraticEase（与 DoubleAnimation 的 EaseOut 等价）。
        // 不用 DP 动画：readonly DP 不支持 BeginAnimation，且这里只有一个消费方，
        // 统一在 RenderingTick 里驱动，与悬停插值共用同一条重绘通道。
        if (_sweepProgress < 1)
        {
            var elapsed = (DateTime.UtcNow - _entryStart).TotalMilliseconds / EntryDurationMs;
            if (elapsed >= 1)
            {
                _sweepProgress = 1;
            }
            else
            {
                var t = Math.Min(1, Math.Max(0, elapsed));
                _sweepProgress = 1 - (1 - t) * (1 - t); // QuadraticEase EaseOut
            }
            dirty = true;
        }

        double liftTarget = _hoverIndex >= 0 ? LiftDistance : 0;
        if (Math.Abs(_liftOffset - liftTarget) > 0.05)
        {
            _liftOffset += (liftTarget - _liftOffset) * 0.25; // 每帧 25% 趋近：≈150ms 收敛
            dirty = true;
        }

        double alphaTarget = _hoverIndex >= 0 ? DimmedAlpha : 1;
        if (Math.Abs(_normalAlpha - alphaTarget) > 0.02)
        {
            _normalAlpha += (alphaTarget - _normalAlpha) * 0.25;
            dirty = true;
        }

        if (dirty) InvalidateVisual();

        // 气泡滑动插值：切段时气泡沿环平滑移动（与浮起同一节奏）。
        _adorner?.Tick();
    }

    /// <summary>入场：进度归零，随后的 RenderingTick 按 180ms 缓动推进到 1。</summary>
    private void PlayEntryAnimation()
    {
        if (_entryAnimated) return;
        _entryAnimated = true;

        _entryStart = DateTime.UtcNow;
        _sweepProgress = 0;
        InvalidateVisual();
    }

    // ------------------------------------------------------------------
    // 静态工具
    // ------------------------------------------------------------------

    private static double ReadDouble(Type type, object item, string property)
    {
        object? raw = type.GetProperty(property)?.GetValue(item);
        try
        {
            return raw == null ? 0 : Convert.ToDouble(raw, CultureInfo.InvariantCulture);
        }
        catch
        {
            return 0;
        }
    }

    private static StreamGeometry BuildArc(Point center, double radius, double startDegrees, double sweepDegrees)
    {
        var start = PointOn(center, radius, startDegrees);
        var end = PointOn(center, radius, startDegrees + sweepDegrees);
        bool largeArc = sweepDegrees > 180;

        var geometry = new StreamGeometry();
        using (var ctx = geometry.Open())
        {
            ctx.BeginFigure(start, isFilled: false, isClosed: false);
            ctx.ArcTo(end, new Size(radius, radius), 0, largeArc,
                SweepDirection.Clockwise, isStroked: true, isSmoothJoin: false);
        }
        geometry.Freeze();
        return geometry;
    }

    private static Point PointOn(Point center, double radius, double degrees)
    {
        double rad = degrees * Math.PI / 180;
        return new Point(center.X + radius * Math.Cos(rad), center.Y + radius * Math.Sin(rad));
    }

    private static Point Direction(double degrees, double distance)
    {
        double rad = degrees * Math.PI / 180;
        return new Point(distance * Math.Cos(rad), distance * Math.Sin(rad));
    }

    /// <summary>克隆纯色刷并改透明度；非纯色刷退化为半透明兜底色。</summary>
    private static Brush WithAlpha(Brush brush, double alpha)
    {
        if (brush is SolidColorBrush solid)
        {
            var clone = new SolidColorBrush(Color.FromArgb(
                (byte)Math.Round(solid.Color.A * alpha), solid.Color.R, solid.Color.G, solid.Color.B));
            clone.Freeze();
            return clone;
        }
        var fallback = new SolidColorBrush(Color.FromArgb((byte)Math.Round(255 * alpha), 217, 119, 6));
        fallback.Freeze();
        return fallback;
    }

    /// <summary>颜色向白色混合（悬停提亮），不做 HSL 变换——与主题色板的观感偏差最小。</summary>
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
}
