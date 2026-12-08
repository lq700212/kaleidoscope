using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// KxLiquidGlassBar —— 液态玻璃导航条【V2.7.0】。
///
/// 【干什么】
///   底部/侧边导航条的"一整块玻璃"容器：半透明玻璃底 + 1px 亮边 + 顶缘内高光，
///   选中项下方一颗弹簧驱动的琥珀胶囊（颜色由宿主注入），胶囊在 tab 间滑动、
///   按压缩放抬升、松开回弹。搭配 <see cref="KxNavButton"/> 使用（胶囊由本控件画，
///   导航按钮只负责 hover/文字状态）。
///
/// 【为什么再做一个容器（Sinan 2026-12-08 实机反馈）】
///   原实现是 KxCapsuleBorder 里放 StackPanel + KxNavButton，选中胶囊是按钮自己的
///   背景色，切页时"整块瞬间跳过去"，没有 Apple Liquid Glass 的连续感。
///   glisse（Web 版 Apple Liquid Glass）的核心不是模糊，而是：
///   ① 一块固定的玻璃底；② 一颗弹簧驱动的选中胶囊，移动时像液滴一样拖拽；
///   ③ 按下时胶囊放大"抬升成透镜"，松开回弹。本控件把这三件事做成 WPF 版。
///
/// 【怎么用】
///   xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
///
///   &lt;ItemsControl ItemsSource="{Binding NavItems}"&gt;
///     &lt;ItemsControl.ItemsPanel&gt;
///       &lt;ItemsPanelTemplate&gt;
///         &lt;ui:KxLiquidGlassBar ContentInset="9,7" ItemSpacing="4"
///             GlassFill="{DynamicResource Brush.GlassBgStrong}"
///             GlassStroke="{DynamicResource Brush.GlassLine}"
///             ActiveFill="{DynamicResource Brush.NavActive}"
///             ActiveRim="{DynamicResource Brush.GlassHi}"/&gt;
///       &lt;/ItemsPanelTemplate&gt;
///     &lt;/ItemsControl.ItemsPanel&gt;
///     &lt;ItemsControl.ItemTemplate&gt;
///       &lt;DataTemplate&gt;
///         &lt;ui:KxNavButton IsActive="{Binding IsActive}"
///                         ui:KxLiquidGlassBar.IsActive="{Binding IsActive}"
///                         ActiveBackground="Transparent"&gt;...&lt;/ui:KxNavButton&gt;
///       &lt;/DataTemplate&gt;
///     &lt;/ItemsControl.ItemTemplate&gt;
///   &lt;/ItemsControl&gt;
///
/// 【纪律】
///   ① 选中按钮的 ActiveBackground 必须设 Transparent（或空），否则按钮自己的
///      选中底色会盖住本控件的滑动胶囊，动效就看不见了。选中文字色/字重仍由
///      KxNavButton 的 ActiveForeground / ActiveFontWeight 负责。
///   ② 附加属性 <see cref="IsActiveProperty"/> 必须与 KxNavButton.IsActive 绑同一份
///      数据；本控件不扫描 KxNavButton（保持零控件耦合），只认附加属性。
///   ③ 内容尺寸由子项自然尺寸决定：本控件不做等分/换行，横向排列、垂直居中。
///   ④ 颜色全部由宿主注入，库内不写死任何品牌色；空刷子＝不画对应层。
///
/// 【性能设计（60fps 丝滑的三条硬约束）】
///   ① 玻璃底缓存成冻结的 <see cref="DrawingGroup"/>，只在尺寸或刷子变化时重建，
///      动画期间零重建（glisse 在 Web 上每帧重画 backdrop-filter，WPF 不做这个傻事）。
///   ② 选中胶囊的刷子（填充 / 顶部柔光 / 1px 亮边 Pen）全部预生成并冻结，动画期间
///      零刷子分配；每帧只按弹簧值算出矩形，画 2~3 个圆角矩形（纯绘制，不触发布局）。
///   ③ 弹簧用解析解积分（与 glisse 同一套公式），只在动画进行中订阅
///      <see cref="CompositionTarget.Rendering"/>，琴弦停下来立刻退订——
///      不会出现"控件在页面上，整程序就常驻 60fps 空转"的经典事故。
///   另：全程零 Effect（不挂 DropShadowEffect / BlurEffect），保证文字 ClearType，
///   也避免每次动画把整棵子树重新离屏合成。
///
/// 【踩坑记录（2026-12-08，务必保留）】
///   最初把胶囊做成了独立 <see cref="DrawingVisual"/> 子层（重写 VisualChildrenCount /
///   GetVisualChild），结果放进 ItemsControl.ItemsPanel 立刻抛
///   「ItemsPanelTemplate 的 VisualTree 必须是单个元素」。排查两小时（换程序集、换 BAML、
///   换自定义 Panel 对照）后从 .NET 源码定位到真因：
///
///     ItemsPresenter.OnApplyTemplate():
///       Panel panel = GetVisualChild(0) as Panel;
///       if (panel == null || VisualTreeHelper.GetChildrenCount(panel) > 0)
///           throw new InvalidOperationException(SR.ItemsPanelNotSingleNode);
///
///   ItemsPresenter 要求 ItemsPanel 在模板应用瞬间"一个视觉子元素都没有"，
///   我们多挂的 DrawingVisual 正好让计数变成 1。**作为 ItemsPanel 的 Panel 绝不能
///   自带额外视觉子层**——胶囊只能画在 OnRender 里（视觉内容不参与 VisualChildrenCount）。
///   这条约束对任何"自绘 ItemsHost"都成立，后续做同类控件直接照此办理。
/// </summary>
public class KxLiquidGlassBar : Panel
{
    // ==================== 弹簧参数 ====================
    // 与 glisse segments.tsx 的 REST=[1024, 58.9] 对齐（阻尼比约 0.92，收尾带一丝回弹）。
    // 位置和宽度分开调：宽度稍软，切换不同宽度 tab 时会像液滴一样被"拖长"再回弹。
    private const double SpringStiffnessX = 1024.0;
    private const double SpringDampingX = 58.9;
    private const double SpringStiffnessW = 760.0;
    private const double SpringDampingW = 52.0;
    private const double SpringStiffnessLift = 1800.0;
    private const double SpringDampingLift = 64.0;

    /// <summary>停帧阈值：位移小于 0.08px 且速度小于 0.96px/s 视为已静止。</summary>
    private const double SpringRestOffset = 0.08;

    /// <summary>单帧最大积分步长（秒）。窗口被拖动/切后台再回来时防止一帧跳太远。</summary>
    private const double MaxFrameSeconds = 0.032;

    // ==================== 视觉缓存 ====================
    /// <summary>玻璃底绘制缓存：冻结后 DrawDrawing 复用，动画期间不重建。</summary>
    private DrawingGroup? _glassCache;

    /// <summary>缓存对应的控件尺寸（DIP）；尺寸变了才重建。</summary>
    private Size _glassCacheSize;

    /// <summary>胶囊填充（ActiveFill 的冻结克隆）。空＝不画胶囊。</summary>
    private Brush? _pillFill;

    /// <summary>胶囊顶部柔光（从 ActiveRim 颜色派生的竖向渐变）。空＝不画柔光。</summary>
    private Brush? _pillSheen;

    /// <summary>胶囊 1px 亮边（ActiveRim 派生的冻结 Pen）。空＝不画亮边。</summary>
    private Pen? _pillRimPen;

    // ==================== 弹簧状态 ====================
    private double _pillX;
    private double _pillXTarget;
    private double _pillXVelocity;

    private double _pillW;
    private double _pillWTarget;
    private double _pillWVelocity;

    /// <summary>胶囊高度（不参与弹簧：导航条高度基本恒定，直接跟随目标，少一路积分）。</summary>
    private double _pillH;

    /// <summary>胶囊顶部 Y（同上，直接跟随布局）。</summary>
    private double _pillY;

    /// <summary>按压抬升量 0..1。</summary>
    private double _lift;
    private double _liftTarget;
    private double _liftVelocity;

    /// <summary>是否已跑过第一次布局（首次直接吸附，不播滑动动画）。</summary>
    private bool _initialized;

    /// <summary>Rendering 回调是否已订阅。</summary>
    private bool _ticking;

    /// <summary>上一帧的渲染时刻（算 dt）。</summary>
    private TimeSpan _lastRenderingTime = TimeSpan.MinValue;

    /// <summary>ActiveElementChanged 合并用：同一消息泵内多次 IsActive 变更只处理一次。</summary>
    private bool _refreshQueued;

    // ==================== 布局缓存 ====================
    /// <summary>每个直接子项在本次 Arrange 中的矩形（相对本控件坐标），与 InternalChildren 同序。</summary>
    private readonly System.Collections.Generic.List<Rect> _childRects = new();

    /// <summary>当前选中项的直接子容器（找到后缓存，按下判定用）。</summary>
    private FrameworkElement? _activeChild;

    // ==================== 附加属性 ====================

    /// <summary>
    /// 附加到导航按钮上的"当前选中"标记。本控件只认这个标记，不依赖 KxNavButton 类型，
    /// 任何被包在 ItemsControl 里的元素都能用。
    /// </summary>
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.RegisterAttached(
        "IsActive", typeof(bool), typeof(KxLiquidGlassBar),
        new FrameworkPropertyMetadata(false, OnIsActiveChanged));

    /// <summary>取附加的选中标记。</summary>
    public static bool GetIsActive(DependencyObject element) => (bool)element.GetValue(IsActiveProperty);

    /// <summary>设附加的选中标记；置 true 会让所属导航条把胶囊滑过去。</summary>
    public static void SetIsActive(DependencyObject element, bool value) =>
        element.SetValue(IsActiveProperty, value);

    /// <summary>
    /// 全局的"有元素变成选中"信号。实例在 Loaded 时订阅、Unloaded 时退订，
    /// 避免静态事件长期持有控件实例造成泄漏。
    /// </summary>
    private static event Action<UIElement>? ActiveElementChanged;

    /// <summary>选中标记变更：只关心变成 true 的那一下，交给所属导航条合并处理。</summary>
    private static void OnIsActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is true && d is UIElement element)
            ActiveElementChanged?.Invoke(element);
    }

    // ==================== 依赖属性 ====================

    /// <summary>玻璃填充（通常给宿主的 GlassBgStrong 半透明渐变）。空＝不画填充。</summary>
    public static readonly DependencyProperty GlassFillProperty = DependencyProperty.Register(
        nameof(GlassFill), typeof(Brush), typeof(KxLiquidGlassBar),
        new PropertyMetadata(null, OnGlassChanged));

    /// <summary>玻璃 1px 亮边（通常给宿主的 GlassLine）。空＝不画描边与顶缘高光。</summary>
    public static readonly DependencyProperty GlassStrokeProperty = DependencyProperty.Register(
        nameof(GlassStroke), typeof(Brush), typeof(KxLiquidGlassBar),
        new PropertyMetadata(null, OnGlassChanged));

    /// <summary>
    /// 选中胶囊填充（通常给宿主的 NavActive 琥珀渐变）。
    /// 必须是 SolidColorBrush 或渐变刷；空＝不画胶囊。
    /// </summary>
    public static readonly DependencyProperty ActiveFillProperty = DependencyProperty.Register(
        nameof(ActiveFill), typeof(Brush), typeof(KxLiquidGlassBar),
        new PropertyMetadata(null, OnActiveBrushChanged));

    /// <summary>
    /// 选中胶囊的 1px 亮边与顶部柔光取色（通常给宿主的 GlassHi 白色）。
    /// 只支持 <see cref="SolidColorBrush"/>：渐变描边没法推导顶部柔光，会退化为纯描边。
    /// </summary>
    public static readonly DependencyProperty ActiveRimProperty = DependencyProperty.Register(
        nameof(ActiveRim), typeof(Brush), typeof(KxLiquidGlassBar),
        new PropertyMetadata(null, OnActiveBrushChanged));

    /// <summary>玻璃底与内容之间的内边距（设计稿 Padding 9,7 这种）。</summary>
    public static readonly DependencyProperty ContentInsetProperty = DependencyProperty.Register(
        nameof(ContentInset), typeof(Thickness), typeof(KxLiquidGlassBar),
        new FrameworkPropertyMetadata(default(Thickness), FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>相邻导航项之间的间距（DIP）。</summary>
    public static readonly DependencyProperty ItemSpacingProperty = DependencyProperty.Register(
        nameof(ItemSpacing), typeof(double), typeof(KxLiquidGlassBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>
    /// 按压缩放增量：0.06＝胶囊放大 6%。0 可关掉抬升但保留滑动。
    /// </summary>
    public static readonly DependencyProperty LiftScaleProperty = DependencyProperty.Register(
        nameof(LiftScale), typeof(double), typeof(KxLiquidGlassBar),
        new PropertyMetadata(0.06, OnLiftScaleChanged));

    /// <summary>
    /// 动效总闸。false 时所有切换直接吸附（也用于系统关闭动画时的省电路径）。
    /// </summary>
    public static readonly DependencyProperty AnimationsEnabledProperty = DependencyProperty.Register(
        nameof(AnimationsEnabled), typeof(bool), typeof(KxLiquidGlassBar),
        new PropertyMetadata(true, OnAnimationsEnabledChanged));

    /// <summary>玻璃填充。</summary>
    public Brush? GlassFill
    {
        get => (Brush?)GetValue(GlassFillProperty);
        set => SetValue(GlassFillProperty, value);
    }

    /// <summary>玻璃 1px 亮边。</summary>
    public Brush? GlassStroke
    {
        get => (Brush?)GetValue(GlassStrokeProperty);
        set => SetValue(GlassStrokeProperty, value);
    }

    /// <summary>选中胶囊填充。</summary>
    public Brush? ActiveFill
    {
        get => (Brush?)GetValue(ActiveFillProperty);
        set => SetValue(ActiveFillProperty, value);
    }

    /// <summary>选中胶囊亮边 / 顶部柔光取色。</summary>
    public Brush? ActiveRim
    {
        get => (Brush?)GetValue(ActiveRimProperty);
        set => SetValue(ActiveRimProperty, value);
    }

    /// <summary>玻璃底内边距。</summary>
    public Thickness ContentInset
    {
        get => (Thickness)GetValue(ContentInsetProperty);
        set => SetValue(ContentInsetProperty, value);
    }

    /// <summary>导航项间距。</summary>
    public double ItemSpacing
    {
        get => (double)GetValue(ItemSpacingProperty);
        set => SetValue(ItemSpacingProperty, value);
    }

    /// <summary>按压缩放增量。</summary>
    public double LiftScale
    {
        get => (double)GetValue(LiftScaleProperty);
        set => SetValue(LiftScaleProperty, value);
    }

    /// <summary>动效总闸。</summary>
    public bool AnimationsEnabled
    {
        get => (bool)GetValue(AnimationsEnabledProperty);
        set => SetValue(AnimationsEnabledProperty, value);
    }

    // ==================== 构造 ====================

    /// <summary>构造：挂生命周期事件，开启像素对齐（1x 下胶囊边缘更干净）。</summary>
    public KxLiquidGlassBar()
    {
        SnapsToDevicePixels = true;

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;

        // 刷子缓存与初始状态：即使宿主在 XAML 里一次性给齐属性，这里也保证
        // 第一次 OnRender 之前缓存就绪（DP 回调可能早于构造完成触发）。
        RebuildPillBrushes();
    }

    /// <summary>加载：订阅选中信号并贴合一次（防止 Loaded 前布局未带选中态）。</summary>
    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ActiveElementChanged -= OnAnyActiveElementChanged;
        ActiveElementChanged += OnAnyActiveElementChanged;
        UpdateActiveTarget(snap: true);
    }

    /// <summary>卸载：退订信号、停掉弹簧，避免后台空转与实例泄漏。</summary>
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ActiveElementChanged -= OnAnyActiveElementChanged;
        _refreshQueued = false;
        _liftTarget = 0;
        StopTicking();
    }

    // ==================== 布局 ====================

    /// <summary>
    /// 测量：子项按自然尺寸横排（不换行、不等分），总宽含间距与内边距，
    /// 高度取最高子项加内边距。
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        double totalWidth = 0;
        double maxHeight = 0;
        int count = 0;

        foreach (UIElement child in InternalChildren)
        {
            child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            totalWidth += child.DesiredSize.Width;
            maxHeight = Math.Max(maxHeight, child.DesiredSize.Height);
            count++;
        }

        if (count > 1)
            totalWidth += ItemSpacing * (count - 1);

        return new Size(
            totalWidth + ContentInset.Left + ContentInset.Right,
            maxHeight + ContentInset.Top + ContentInset.Bottom);
    }

    /// <summary>
    /// 排列：内容区从 ContentInset 起排，子项垂直居中；同时刷新胶囊目标。
    /// 注意——布局重排（含选中加粗导致的 1px 宽度变化）不吸附，让弹簧自己追，
    /// 否则点击瞬间胶囊会"瞬移"，动效就没了。只有第一次布局吸附。
    /// </summary>
    protected override Size ArrangeOverride(Size finalSize)
    {
        double contentHeight = Math.Max(0, finalSize.Height - ContentInset.Top - ContentInset.Bottom);
        double x = ContentInset.Left;
        int index = 0;

        foreach (UIElement child in InternalChildren)
        {
            Size desired = child.DesiredSize;
            double y = ContentInset.Top + (contentHeight - desired.Height) / 2;
            var rect = new Rect(x, y, desired.Width, desired.Height);
            child.Arrange(rect);

            if (index < _childRects.Count)
                _childRects[index] = rect;
            else
                _childRects.Add(rect);

            x += desired.Width + ItemSpacing;
            index++;
        }

        while (_childRects.Count > index)
            _childRects.RemoveAt(_childRects.Count - 1);

        UpdateActiveTarget(snap: !_initialized);
        _initialized = true;

        return finalSize;
    }

    // ==================== 绘制 ====================

    /// <summary>
    /// 统一绘制入口：玻璃底（缓存 DrawingGroup）+ 选中胶囊（每帧按弹簧值画）。
    ///
    /// 【为什么胶囊不单独建 DrawingVisual】
    ///   本控件要当 ItemsControl 的 ItemsPanel 用，而 ItemsPresenter.OnApplyTemplate
    ///   强制要求 ItemsPanel 的视觉子元素数量为 0（详见类头【踩坑记录】）。
    ///   所以胶囊只能画在 OnRender 的绘制内容里——绘制内容不参与 VisualChildrenCount。
    ///   每帧成本 = 一次 DrawDrawing（冻结组）+ 2~3 个圆角矩形，远低于一次布局。
    /// </summary>
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        // 1) 玻璃底：尺寸变了才重建缓存
        Size size = RenderSize;
        if (_glassCache == null || _glassCacheSize != size)
            BuildGlassCache(size);

        if (_glassCache != null)
            dc.DrawDrawing(_glassCache);

        // 2) 选中胶囊：位置/宽度/抬升变了每帧重画（几帧到几十帧，不是常驻）
        DrawPill(dc);
    }

    /// <summary>
    /// 生成玻璃底绘制指令：圆角胶囊填充 + 1px 亮边 + 顶缘内高光。
    /// 全部矢量化后 <see cref="DrawingGroup.Freeze"/>，动画期间只做一次 DrawDrawing。
    /// 高光颜色从宿主给的描边刷推导（不写死白色），暗色主题自动变淡。
    /// </summary>
    private void BuildGlassCache(Size size)
    {
        _glassCache = null;
        _glassCacheSize = size;

        if (size.Width <= 0.5 || size.Height <= 0.5)
            return;

        var group = new DrawingGroup();
        using (DrawingContext dc = group.Open())
        {
            var rect = new Rect(0, 0, size.Width, size.Height);
            double radius = size.Height / 2;

            Brush? fill = FreezeClone(GlassFill);
            if (fill != null)
                dc.DrawRoundedRectangle(fill, null, rect, radius, radius);

            Brush? stroke = FreezeClone(GlassStroke);
            if (stroke != null)
            {
                var pen = new Pen(stroke, 1);
                pen.Freeze();
                var rimRect = new Rect(0.5, 0.5, size.Width - 1, size.Height - 1);
                dc.DrawRoundedRectangle(null, pen, rimRect, radius - 0.5, radius - 0.5);

                // 顶缘内高光：描边色的 30% 从顶部往下 45% 渐隐，模拟光在玻璃内缘的折射带。
                if (stroke is SolidColorBrush solid)
                {
                    Color c = solid.Color;
                    var sheen = new LinearGradientBrush(
                        Color.FromArgb((byte)(c.A * 0.30), c.R, c.G, c.B),
                        Color.FromArgb(0, c.R, c.G, c.B),
                        new Point(0.5, 0), new Point(0.5, 0.45));
                    sheen.Freeze();

                    dc.PushClip(new RectangleGeometry(rect, radius, radius));
                    dc.DrawRectangle(sheen, null, rect);
                    dc.Pop();
                }
            }
        }

        group.Freeze();
        _glassCache = group;
    }

    /// <summary>
    /// 画选中胶囊。纯数学算矩形，不用 PushTransform（零变换对象分配）：
    /// 位置 = 弹簧 X/Y；抬升 = 以胶囊中心缩放 1+LiftScale。
    /// 内部依次画：填充 → 顶部柔光 → 1px 亮边（颜色顺序与 glisse 的 rim 光照一致）。
    /// </summary>
    private void DrawPill(DrawingContext dc)
    {
        if (_pillW <= 0.5 || _pillH <= 0.5)
            return;

        double scale = 1 + _lift * LiftScale;
        double w = _pillW * scale;
        double h = _pillH * scale;

        // 以胶囊中心为原点缩放：中心点不变，只有宽高变化。
        double x = _pillX - (w - _pillW) / 2;
        double y = _pillY - (h - _pillH) / 2;

        var rect = new Rect(x, y, w, h);
        double radius = h / 2;

        if (_pillFill != null)
            dc.DrawRoundedRectangle(_pillFill, null, rect, radius, radius);

        if (_pillSheen != null)
            dc.DrawRoundedRectangle(_pillSheen, null, rect, radius, radius);

        if (_pillRimPen != null)
        {
            // 1px 亮边：内缩 0.5px 画，1x DPI 下正好压满一个像素，不糊边。
            var rimRect = new Rect(x + 0.5, y + 0.5, w - 1, h - 1);
            dc.DrawRoundedRectangle(null, _pillRimPen, rimRect, radius - 0.5, radius - 0.5);
        }
    }

    /// <summary>
    /// 从 DP 重建胶囊的三个刷子缓存：填充克隆、顶部柔光、1px 亮边 Pen。
    /// 只在 ActiveFill/ActiveRim 变化时调用一次，动画期间零分配。
    /// </summary>
    private void RebuildPillBrushes()
    {
        _pillFill = FreezeClone(ActiveFill);
        _pillSheen = null;
        _pillRimPen = null;

        if (ActiveRim is SolidColorBrush rim && rim.Color.A > 0)
        {
            Color c = rim.Color;

            // 顶部柔光：rim 色的 40% 从顶部渐隐，把纯色胶囊读成"凸起的玻璃透镜"。
            // 用相对坐标（0.5,0 → 0.5,1）的竖向渐变，与胶囊尺寸无关，可长期复用。
            var sheen = new LinearGradientBrush(
                Color.FromArgb((byte)(c.A * 0.40), c.R, c.G, c.B),
                Color.FromArgb(0, c.R, c.G, c.B),
                new Point(0.5, 0), new Point(0.5, 1));
            sheen.Freeze();
            _pillSheen = sheen;

            var pen = new Pen(FreezeClone(ActiveRim)!, 1);
            pen.Freeze();
            _pillRimPen = pen;
        }

        InvalidateVisual();
    }

    /// <summary>克隆并冻结刷子，避免把宿主主题字典里的对象一起冻住（那是共享资源）。</summary>
    private static Brush? FreezeClone(Brush? brush)
    {
        if (brush == null)
            return null;

        Brush clone = brush.CloneCurrentValue();
        if (clone.CanFreeze)
            clone.Freeze();
        return clone;
    }

    // ==================== 目标与事件 ====================

    /// <summary>
    /// 刷新胶囊目标：找到当前选中项的直接子容器，取它在本次 Arrange 里的矩形。
    /// snap=true 直接吸附（首次布局/加载兜底），否则交给弹簧。
    /// </summary>
    private void UpdateActiveTarget(bool snap)
    {
        _activeChild = FindActiveContainer();

        Rect rect = Rect.Empty;
        if (_activeChild != null)
        {
            int index = InternalChildren.IndexOf(_activeChild);
            if (index >= 0 && index < _childRects.Count)
                rect = _childRects[index];
        }

        double targetW = rect.IsEmpty ? 0 : rect.Width;
        double targetX = rect.IsEmpty ? 0 : rect.X;
        double targetH = rect.IsEmpty ? 0 : rect.Height;
        double targetY = rect.IsEmpty ? 0 : rect.Y;

        _pillWTarget = targetW;
        _pillXTarget = targetX;
        _pillH = targetH;
        _pillY = targetY;

        // 首次布局、胶囊还没出现、或没有选中项：直接吸附（从 0 长出来会像"凭空冒泡"）。
        // 第三种情况：目标矩形与当前值已经重合（布局微调把同一矩形又报一遍）——直接
        // 对齐并停表。不能走 EnsureTicking：CompositionTarget.Rendering 由渲染脏区
        // 驱动，静止窗口不会产生帧，订阅了也收不到回调，白白挂一个 _ticking=true。
        if (snap || _pillW <= 0.5 || targetW <= 0.5 || IsPillAtRest())
        {
            _pillX = targetX;
            _pillW = targetW;
            _pillXVelocity = 0;
            _pillWVelocity = 0;
            InvalidateVisual();
            StopTicking();
            return;
        }

        EnsureTicking();
    }

    /// <summary>找当前选中项的直接子容器（附加属性可能设在模板内元素上，故向下扫视觉树）。</summary>
    private FrameworkElement? FindActiveContainer()
    {
        foreach (UIElement child in InternalChildren)
        {
            if (child is not FrameworkElement container)
                continue;

            if (container.GetValue(IsActiveProperty) is true)
                return container;

            if (HasActiveDescendant(container))
                return container;
        }

        return null;
    }

    /// <summary>视觉树向下找带附加选中标记的后代（深度很浅：容器→按钮→模板几层）。</summary>
    private static bool HasActiveDescendant(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            DependencyObject child = VisualTreeHelper.GetChild(root, i);
            if (child.GetValue(IsActiveProperty) is true)
                return true;
            if (HasActiveDescendant(child))
                return true;
        }

        return false;
    }

    /// <summary>
    /// 任意元素变成选中：只处理自己树里的，并合并到下一次渲染前统一扫描。
    /// 为什么合并：导航切换会把 6 个 IsActive 依次改写，逐个处理会读到中间态
    /// （旧项还没置 false），胶囊可能停在旧项上。等消息泵把绑定全部刷完再扫一次。
    /// </summary>
    private void OnAnyActiveElementChanged(UIElement element)
    {
        if (!IsAncestorOf(element))
            return;

        if (_refreshQueued)
            return;

        _refreshQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
        {
            _refreshQueued = false;

            // 排队期间控件可能已被卸载（切窗/关页），此时视觉树已不在，
            // 直接跳过；重新加载时 OnLoaded 还会再贴合一次。
            if (!IsLoaded)
                return;

            UpdateActiveTarget(snap: false);
        }));
    }

    // ==================== 按压抬升 ====================

    /// <summary>按下：只有按在"已选中项"上才抬升（按其它项不挪胶囊，避免 hover 淡底压在琥珀上）。</summary>
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);

        UIElement? child = FindMouseOverChild();
        if (child != null && ReferenceEquals(child, _activeChild))
        {
            _liftTarget = 1;
            EnsureTicking();
        }
    }

    /// <summary>松开：回弹。</summary>
    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);

        if (_liftTarget > 0)
        {
            _liftTarget = 0;
            EnsureTicking();
        }
    }

    /// <summary>鼠标离开整条导航：回弹（按下后拖出去的兜底）。</summary>
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);

        if (_liftTarget > 0)
        {
            _liftTarget = 0;
            EnsureTicking();
        }
    }

    /// <summary>鼠标当前落在哪个直接子项上（按钮捕获鼠标时仍然准确）。</summary>
    private UIElement? FindMouseOverChild()
    {
        foreach (UIElement child in InternalChildren)
        {
            if (child.IsMouseOver)
                return child;
        }

        return null;
    }

    // ==================== 弹簧动画 ====================

    /// <summary>
    /// 启动弹簧：系统关闭了窗口动画或本控件关了动效时直接吸附。
    /// 已经在跑就不重复订阅（一帧一个 Rendering 回调）。
    ///
    /// 【关键：Rendering 不是无条件 60Hz 时钟】
    ///   <see cref="CompositionTarget.Rendering"/> 由 WPF 渲染脏区驱动——窗口完全静止、
    ///   没有视觉变化时渲染线程会跳过帧，即使订阅了也收不到回调（2026-12-08 在测试工程
    ///   实测：_ticking=true 但 _lastRenderingTime 恒为 MinValue、弹簧寸步未动）。
    ///   所以每次启动/续跑都必须自己制造一帧脏区（InvalidateVisual），让渲染循环
    ///   转起来；OnRendering 内每帧重绘又把脏区续上，形成自持循环直到弹簧收敛。
    ///   忘了这一步的后果：订阅挂在空转状态，下一次目标变化时 _ticking 仍为 true，
    ///   EnsureTicking 直接 return 不再重绘 → 胶囊卡在旧位置不滑动。
    /// </summary>
    private void EnsureTicking()
    {
        if (!AnimationsEnabled || !SystemParameters.ClientAreaAnimation)
        {
            SnapToTargets();
            return;
        }

        // 制造首帧脏区（已在跑时也要，因为目标可能刚变，需要立刻按新目标重绘）。
        InvalidateVisual();

        if (_ticking)
            return;

        _ticking = true;
        _lastRenderingTime = TimeSpan.MinValue;
        CompositionTarget.Rendering += OnRendering;
    }

    /// <summary>
    /// 胶囊是否已静止在目标上（位置/宽度都在停帧阈值内且无残余速度）。
    /// 用于区分"真的需要动"和"布局把同一矩形又报了一遍"，后者不应订阅渲染回调。
    /// 带速度判据：弹簧高速经过目标点时位移可能很小，不能误判为静止。
    /// </summary>
    private bool IsPillAtRest() =>
        Math.Abs(_pillX - _pillXTarget) < SpringRestOffset &&
        Math.Abs(_pillW - _pillWTarget) < SpringRestOffset &&
        Math.Abs(_pillXVelocity) < SpringRestOffset * 12 &&
        Math.Abs(_pillWVelocity) < SpringRestOffset * 12;

    /// <summary>停止弹簧并退订渲染回调——静止后绝不空转。</summary>
    private void StopTicking()
    {
        if (!_ticking)
            return;

        CompositionTarget.Rendering -= OnRendering;
        _ticking = false;
    }

    /// <summary>直接吸附到目标（关闭动效/系统禁动画时用）。</summary>
    private void SnapToTargets()
    {
        _pillX = _pillXTarget;
        _pillW = _pillWTarget;
        _pillXVelocity = 0;
        _pillWVelocity = 0;
        _lift = _liftTarget;
        _liftVelocity = 0;

        InvalidateVisual();
        StopTicking();
    }

    /// <summary>
    /// 每帧推进三路弹簧（位置 / 宽度 / 抬升）。
    /// dt 用渲染时刻的真实间隔，高刷屏（120/144Hz）自动更细腻；
    /// 上限 32ms，防止窗口拖动或切后台回来一帧跳太远。
    /// </summary>
    private void OnRendering(object? sender, EventArgs e)
    {
        TimeSpan now = ((RenderingEventArgs)e).RenderingTime;
        double dt = _lastRenderingTime == TimeSpan.MinValue
            ? 1.0 / 60.0
            : (now - _lastRenderingTime).TotalSeconds;
        _lastRenderingTime = now;

        if (dt <= 0)
            return;
        if (dt > MaxFrameSeconds)
            dt = MaxFrameSeconds;

        bool moving = false;

        if (AdvanceSpring(ref _pillX, ref _pillXVelocity, _pillXTarget,
                SpringStiffnessX, SpringDampingX, dt))
            moving = true;

        if (AdvanceSpring(ref _pillW, ref _pillWVelocity, _pillWTarget,
                SpringStiffnessW, SpringDampingW, dt))
            moving = true;

        if (AdvanceSpring(ref _lift, ref _liftVelocity, _liftTarget,
                SpringStiffnessLift, SpringDampingLift, dt))
            moving = true;

        // 每帧都安排重绘（含弹簧吸附的最后一帧）；静止后立刻停表。
        InvalidateVisual();

        if (!moving)
            StopTicking();
    }

    /// <summary>
    /// 弹簧解析解（与 glisse spring.ts 的 advance 逐行同构）：
    /// 按阻尼比分欠阻尼 / 临界 / 过阻尼三种情况直接算精确解，
    /// 任意 dt 都稳定，不会像显式欧拉那样在大步长下数值爆炸。
    /// 返回 true 表示还在动；到阈值就吸附并置零。
    /// </summary>
    private static bool AdvanceSpring(
        ref double value,
        ref double velocity,
        double target,
        double stiffness,
        double damping,
        double dt)
    {
        double offset = value - target;

        if (Math.Abs(offset) < SpringRestOffset && Math.Abs(velocity) < SpringRestOffset * 12)
        {
            value = target;
            velocity = 0;
            return false;
        }

        double half = damping * 0.5;
        double discriminant = half * half - stiffness;

        if (Math.Abs(discriminant) < 1e-4)
        {
            // 临界阻尼
            double decay = Math.Exp(-half * dt);
            double b = velocity + half * offset;
            value = target + decay * (offset + b * dt);
            velocity = decay * (velocity - half * b * dt);
        }
        else if (discriminant > 0)
        {
            // 过阻尼
            double root = Math.Sqrt(discriminant);
            double r1 = -half + root;
            double r2 = -half - root;
            double a = (velocity - r2 * offset) / (r1 - r2);
            double b = offset - a;
            value = target + a * Math.Exp(r1 * dt) + b * Math.Exp(r2 * dt);
            velocity = a * r1 * Math.Exp(r1 * dt) + b * r2 * Math.Exp(r2 * dt);
        }
        else
        {
            // 欠阻尼（默认参数走这里：有一点回弹，像液滴）
            double omega = Math.Sqrt(-discriminant);
            double decay = Math.Exp(-half * dt);
            double cos = Math.Cos(omega * dt);
            double sin = Math.Sin(omega * dt);
            value = target + decay * (offset * cos + ((velocity + half * offset) / omega) * sin);
            velocity = decay * (velocity * cos - ((half * velocity + stiffness * offset) / omega) * sin);
        }

        return true;
    }

    // ==================== 依赖属性回调 ====================

    /// <summary>玻璃刷子变化：重画玻璃底（胶囊不动）。</summary>
    private static void OnGlassChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var bar = (KxLiquidGlassBar)d;
        bar._glassCache = null;
        bar.InvalidateVisual();
    }

    /// <summary>胶囊刷子变化：重建刷子缓存并重画。</summary>
    private static void OnActiveBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((KxLiquidGlassBar)d).RebuildPillBrushes();

    /// <summary>抬升幅度变化：重画一次即可（若正按着会立即反映新幅度）。</summary>
    private static void OnLiftScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((KxLiquidGlassBar)d).InvalidateVisual();

    /// <summary>动效总闸关闭：立即吸附并停表。</summary>
    private static void OnAnimationsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var bar = (KxLiquidGlassBar)d;
        if (!(bool)e.NewValue)
            bar.SnapToTargets();
    }
}
