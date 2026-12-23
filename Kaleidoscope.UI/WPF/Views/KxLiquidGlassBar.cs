using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Kaleidoscope.UI.Frost;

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

    /// <summary>下沉柔影绘制缓存（V2.7.1）：必须画在磨砂层**之下**，单独缓存。</summary>
    private DrawingGroup? _shadowCache;

    /// <summary>缓存对应的控件尺寸（DIP）；尺寸变了才重建。</summary>
    private Size _glassCacheSize;

    /// <summary>胶囊填充（ActiveFill 的冻结克隆）。空＝不画胶囊。</summary>
    private Brush? _pillFill;

    /// <summary>胶囊顶部柔光（从 ActiveRim 颜色派生的竖向渐变）。空＝不画柔光。</summary>
    private Brush? _pillSheen;

    /// <summary>胶囊 1px 亮边（ActiveRim 派生的冻结 Pen）。空＝不画亮边。</summary>
    private Pen? _pillRimPen;

    // ==================== 磨砂背景（V2.7.1 真 backdrop-filter 近似） ====================
    /// <summary>
    /// 背后内容的磨砂快照（已冻结位图）。null＝不画磨砂层，退化为 V2.7.0 的纯色玻璃。
    /// 只在 <see cref="RefreshFrost"/> 时重建，绘制路径上零计算。
    /// </summary>
    private BitmapSource? _frostImage;

    /// <summary>磨砂快照是否需要重截（尺寸/位置/参数/主题变化时置位）。</summary>
    private bool _frostDirty = true;

    /// <summary>刷新已排队（同一消息泵内多次请求只截一次）。</summary>
    private bool _frostRefreshQueued;

    /// <summary>已挂 ScrollChanged 的源元素（换源时用于退订，防泄漏）。</summary>
    private FrameworkElement? _frostHookedSource;

    /// <summary>正在截取磨砂（此期间不画磨砂层，双保险防"磨砂套磨砂"）。</summary>
    private bool _capturingFrost;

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

    /// <summary>上一次 Arrange 的尺寸（磨砂取样矩形变化判定，避免同尺寸重复重截）。</summary>
    private Size _lastFrostArrangeSize;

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

    /// <summary>
    /// 选中标记变更：true / false 都要通知。
    /// 【为什么 false 也要通知】导航条可能有"无选中项"的页面（例如宿主切到不在顶栏导航里的
    /// 设置页）：此时所有子项的 IsActive 都变成 false，胶囊必须收起来。如果只通知 true，
    /// 最后一次 false 会被漏掉，胶囊就停在旧 tab 上不消失。多次变更由 OnAnyActiveElementChanged
    /// 合并到下一次渲染前统一扫描。
    /// </summary>
    private static void OnIsActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is bool && d is UIElement element)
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

    /// <summary>
    /// 选中胶囊圆角（DIP）。默认 NaN＝按高度自动取半圆（真胶囊）。
    /// <para>【为什么需要】宿主把胶囊当"tab 的选中底色"用时（导航项本身有 10px 圆角），
    /// 半圆胶囊会改变按钮的静态形状——那就不是"只加滑动动效"了。传按钮自身的圆角
    /// （如 `BtnCornerRadius`），胶囊静态形状与旧选中底色完全一致，只多出滑动。
    /// 抬升缩放时圆角同步乘 scale，避免放大后形状变方。</para>
    /// </summary>
    public static readonly DependencyProperty PillCornerRadiusProperty = DependencyProperty.Register(
        nameof(PillCornerRadius), typeof(double), typeof(KxLiquidGlassBar),
        new PropertyMetadata(double.NaN, OnPillShapeChanged));

    // ==================== 磨砂背景依赖属性（V2.7.1） ====================

    /// <summary>
    /// 磨砂取样源元素（通常是"导航条背后的页面容器"）。null＝不磨砂，退回纯色玻璃。
    /// <para>传**背后的内容元素**，不要传导航条自己：控件会用
    /// <c>KxWpfFrost.TryCreateRegionBackdrop</c> 把该元素在自己这一块区域里的像素
    /// 截下来做模糊，再贴在玻璃底上——这就是 WPF 版 `backdrop-filter: blur()`。</para>
    /// </summary>
    public static readonly DependencyProperty FrostSourceProperty = DependencyProperty.Register(
        nameof(FrostSource), typeof(FrameworkElement), typeof(KxLiquidGlassBar),
        new PropertyMetadata(null, OnFrostSourceChanged));

    /// <summary>
    /// 磨砂参数（缩放/半径/轮数/磨砂色）。null＝按宿主主题深浅取默认档
    /// （<c>KxFrostSettings.ForTheme</c>，浅色偏白 α90 / 深色深蓝黑 α100）。
    /// </summary>
    public static readonly DependencyProperty FrostSettingsProperty = DependencyProperty.Register(
        nameof(FrostSettings), typeof(KxFrostSettings), typeof(KxLiquidGlassBar),
        new PropertyMetadata(null, OnFrostSettingsChanged));

    /// <summary>
    /// 磨砂层不透明度（0~1，默认 0.55）。
    /// <para>【V2.7.2 修正】磨砂层是**不透明的背后内容快照**，玻璃填充是半透明白，
    /// 合成公式是「内容 × (1 - a填充) + 填充色 × a填充」——所以"能不能看见背后内容"
    /// **由 <see cref="GlassFill"/> 的 alpha 决定**，与这里的值几乎无关。
    /// 宿主把填充降到 ~30% 做真半透明玻璃时，这里应当设 **1.0**（给全量内容）；
    /// 只有填充接近不透明、需要额外压淡内容时，才降到 0.5 左右。</para>
    /// </summary>
    public static readonly DependencyProperty FrostOpacityProperty = DependencyProperty.Register(
        nameof(FrostOpacity), typeof(double), typeof(KxLiquidGlassBar),
        new PropertyMetadata(0.55, OnFrostSettingsChanged));

    /// <summary>
    /// 暖棕细外圈颜色（设计稿 <c>--glass-ring</c>，浅色 rgba(180,120,60,.12)）。
    /// 空＝不画外圈。这是玻璃"有边界"的关键：白底上只有白边等于没有边。
    /// </summary>
    public static readonly DependencyProperty RingBrushProperty = DependencyProperty.Register(
        nameof(RingBrush), typeof(Brush), typeof(KxLiquidGlassBar),
        new PropertyMetadata(null, OnGlassChanged));

    /// <summary>
    /// 下沉柔影颜色（设计稿 <c>0 12px 34px rgba(120,72,20,.14)</c>）。
    /// 空＝不画影子。手绘多层圆角矩形实现，**不走 Effect**（保 ClearType）。
    /// </summary>
    public static readonly DependencyProperty ShadowBrushProperty = DependencyProperty.Register(
        nameof(ShadowBrush), typeof(Brush), typeof(KxLiquidGlassBar),
        new PropertyMetadata(null, OnGlassChanged));

    /// <summary>
    /// 磨砂取样的打底色（V2.7.1）。**必须给不透明色**，通常就是页面底色
    /// （司南传 <c>Brush.Bg</c>）。
    /// <para>【为什么】RenderTargetBitmap 渲染透明区域得到透明黑，模糊内核按非预乘
    /// 空间求平均会把这块拉暗，玻璃条就变深灰。先铺页面底色再取内容即可根治。</para>
    /// 空＝按白色兜底。
    /// </summary>
    public static readonly DependencyProperty FrostBackdropProperty = DependencyProperty.Register(
        nameof(FrostBackdrop), typeof(Brush), typeof(KxLiquidGlassBar),
        new PropertyMetadata(null, OnFrostSettingsChanged));

    /// <summary>磨砂取样源元素。</summary>
    public FrameworkElement? FrostSource
    {
        get => (FrameworkElement?)GetValue(FrostSourceProperty);
        set => SetValue(FrostSourceProperty, value);
    }

    /// <summary>磨砂参数；null 走主题默认档。</summary>
    public KxFrostSettings? FrostSettings
    {
        get => (KxFrostSettings?)GetValue(FrostSettingsProperty);
        set => SetValue(FrostSettingsProperty, value);
    }

    /// <summary>磨砂层不透明度。</summary>
    public double FrostOpacity
    {
        get => (double)GetValue(FrostOpacityProperty);
        set => SetValue(FrostOpacityProperty, value);
    }

    /// <summary>暖棕细外圈颜色；空＝不画。</summary>
    public Brush? RingBrush
    {
        get => (Brush?)GetValue(RingBrushProperty);
        set => SetValue(RingBrushProperty, value);
    }

    /// <summary>下沉柔影颜色；空＝不画。</summary>
    public Brush? ShadowBrush
    {
        get => (Brush?)GetValue(ShadowBrushProperty);
        set => SetValue(ShadowBrushProperty, value);
    }

    /// <summary>磨砂取样打底色；空＝白色兜底。</summary>
    public Brush? FrostBackdrop
    {
        get => (Brush?)GetValue(FrostBackdropProperty);
        set => SetValue(FrostBackdropProperty, value);
    }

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

    /// <summary>选中胶囊圆角（DIP）；NaN＝按高度自动半圆。</summary>
    public double PillCornerRadius
    {
        get => (double)GetValue(PillCornerRadiusProperty);
        set => SetValue(PillCornerRadiusProperty, value);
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

        // 磨砂源可能比本控件先/后 Loaded，这里兜底重订一次并首截。
        DetachFrostSource();
        AttachFrostSource(FrostSource);
        RequestFrostRefresh();
    }

    /// <summary>卸载：退订信号、停掉弹簧，避免后台空转与实例泄漏。</summary>
    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ActiveElementChanged -= OnAnyActiveElementChanged;
        DetachFrostSource();
        _frostImage = null;
        _frostRefreshQueued = false;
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

        // 尺寸变化 → 磨砂取样矩形也变了，必须重截（窗口缩放/DPI 变化走这里）。
        if (FrostSource != null && _lastFrostArrangeSize != finalSize)
        {
            _lastFrostArrangeSize = finalSize;
            RequestFrostRefresh();
        }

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

        // 1.1) 下沉柔影：必须最先画（在磨砂之下），否则被不透明磨砂盖掉。
        if (_shadowCache != null)
            dc.DrawDrawing(_shadowCache);

        // 1.2) 磨砂层：垫在玻璃填充之下、胶囊之上。
        //      【层次关系】磨砂 = 背后内容的模糊像素（不透明），玻璃填充 = 半透明白，
        //      两者叠加后的合成公式是「内容 × (1-a填充) + 白 × a填充」，
        //      所以"能不能看见背后内容"完全由**玻璃填充的 alpha**决定，
        //      磨砂只负责把内容打糊成柔和的色块（这才是磨砂玻璃，不是磨砂白板）。
        //      v0.1.11 把 Brush.NavGlass 从 96% 白降到 ~30% 白，内容透出率从 4% 提到 70%。
        DrawFrost(dc, size);

        // 1.3) 玻璃边（填充/外圈/亮边/顶缘高光）
        if (_glassCache != null)
            dc.DrawDrawing(_glassCache);

        // 2) 选中胶囊：位置/宽度/抬升变了每帧重画（几帧到几十帧，不是常驻）
        DrawPill(dc);
    }

    /// <summary>
    /// 画磨砂层（V2.7.1）。没配 <see cref="FrostSource"/> 或快照还没生成时什么都不画，
    /// 控件行为与 V2.7.0 完全一致（纯色玻璃）。
    /// <para>绘制内容被裁成与玻璃底同样的圆角胶囊，避免方角磨砂从圆角处戳出去。</para>
    /// <para>【层次关系（V2.7.2 修正说明）】磨砂 = 背后内容的模糊像素（不透明），
    /// 玻璃填充 = 半透明白，两者叠加后合成公式是
    /// 「内容 × (1 - a填充) + 白 × a填充」。所以"能不能看见背后内容"完全由
    /// <see cref="GlassFill"/> 的 alpha 决定，磨砂只负责把内容打糊成柔和的色块
    /// （这才是磨砂玻璃，不是磨砂白板）。宿主做真半透明玻璃时把填充降到 ~30%、
    /// 这里设 1.0；填充接近不透明时再靠这里压淡。</para>
    /// </summary>
    private void DrawFrost(DrawingContext dc, Size size)
    {
        if (_capturingFrost || _frostImage == null || size.Width <= 1 || size.Height <= 1)
            return;

        double opacity = FrostOpacity;
        if (opacity <= 0)
            return;
        if (opacity > 1) opacity = 1;

        double radius = size.Height / 2;
        var rect = new Rect(0, 0, size.Width, size.Height);

        dc.PushClip(new RectangleGeometry(rect, radius, radius));

        if (opacity < 1)
            dc.PushOpacity(opacity);

        dc.DrawImage(_frostImage, rect);

        if (opacity < 1)
            dc.Pop();

        dc.Pop();
    }

    /// <summary>
    /// 生成玻璃底绘制指令：圆角胶囊填充 + 1px 亮边 + 顶缘内高光。
    /// 全部矢量化后 <see cref="DrawingGroup.Freeze"/>，动画期间只做一次 DrawDrawing。
    /// 高光颜色从宿主给的描边刷推导（不写死白色），暗色主题自动变淡。
    /// </summary>
    private void BuildGlassCache(Size size)
    {
        _glassCache = null;
        _shadowCache = null;
        _glassCacheSize = size;

        if (size.Width <= 0.5 || size.Height <= 0.5)
            return;

        var rect = new Rect(0, 0, size.Width, size.Height);
        double radius = size.Height / 2;

        // 0) 暖棕外圈 + 手绘柔影（V2.7.1）。
        //    【为什么手绘而不是 DropShadowEffect】项目红线（desktop/AGENTS.md 4.3-3）
        //    禁止给含文字的容器挂 Effect：Effect 会把整棵子树渲染到离屏位图，
        //    位图面不支持 ClearType，导航文字立刻发糊。这里改用"几层递减 alpha 的
        //    圆角矩形"模拟外发光，纯矢量绘制、零 Effect，文字仍是 ClearType。
        //    设计稿 .app-nav 的 box-shadow 是 `0 12px 34px rgba(120,72,20,.14)` +
        //    `0 0 0 1px var(--glass-ring)`——前者是下沉柔影，后者是暖棕细外圈。
        //    【为什么单独缓存】影子必须画在磨砂层**之下**（OnRender 里先画），
        //    否则不透明磨砂会把影子盖掉，玻璃又"贴"回背景上。
        if (ShadowBrush is SolidColorBrush shadow && shadow.Color.A > 0)
        {
            var shadowGroup = new DrawingGroup();
            using (DrawingContext sdc = shadowGroup.Open())
                DrawSoftShadow(sdc, size, radius, shadow.Color);
            shadowGroup.Freeze();
            _shadowCache = shadowGroup;
        }

        var group = new DrawingGroup();
        using (DrawingContext dc = group.Open())
        {
            Brush? fill = FreezeClone(GlassFill);
            if (fill != null)
                dc.DrawRoundedRectangle(fill, null, rect, radius, radius);

            // 1) 暖棕细外圈（设计稿的 --glass-ring）：画在填充之外 0.5px，
            //    让玻璃在白底上有明确的"边界"，这是"看起来像一块玻璃"的关键之一。
            if (RingBrush is SolidColorBrush ring && ring.Color.A > 0)
            {
                var ringPen = new Pen(FreezeClone(RingBrush)!, 1);
                ringPen.Freeze();
                dc.DrawRoundedRectangle(null, ringPen,
                    new Rect(0.5, 0.5, size.Width - 1, size.Height - 1),
                    radius - 0.5, radius - 0.5);
            }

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
    /// 手绘柔和投影（V2.7.1）：从玻璃底向外扩 <paramref name="spread"/> 层圆角矩形，
    /// alpha 由内向外递减，模拟设计稿的 <c>0 12px 34px rgba(120,72,20,.14)</c>。
    /// <para>【为什么不用 DropShadowEffect】见 <see cref="BuildGlassCache"/> 内注释：
    /// Effect 会关掉子树 ClearType。纯矢量叠加虽不如真高斯柔和，但在 1x 下
    /// 8~10 层阶梯已看不出接缝，且零性能代价（一次冻结缓存）。</para>
    /// <para>【为什么向下偏移】设计稿阴影是 0 12px 34px（正下方），偏移让玻璃读成
    /// "浮在页面上"，而不是"贴在背景上的一块色"。向上不扩，避免盖住上方内容。</para>
    /// </summary>
    private static void DrawSoftShadow(DrawingContext dc, Size size, double radius, Color color)
    {
        const int layers = 9;
        const double spread = 9.0;     // 最外圈向外扩 9px（≈ 设计稿 34px 模糊的视觉半径）
        const double offsetY = 3.0;    // 整体下移 3px（视觉上"浮起"）

        for (int i = layers; i >= 1; i--)
        {
            double t = i / (double)layers;            // 1 = 最外圈
            double grow = spread * t;

            // alpha 从中心向外衰减：内层浓、外层淡（quadratic 更接近高斯尾部）。
            double alpha = color.A * 0.055 * (1 - t) * (1 - t) * 4;
            if (alpha < 0.6) continue;

            var brush = new SolidColorBrush(
                Color.FromArgb((byte)Math.Min(255, alpha), color.R, color.G, color.B));
            brush.Freeze();

            var rect = new Rect(
                -grow,
                -grow * 0.35 + offsetY,
                size.Width + grow * 2,
                size.Height + grow * 1.35 + offsetY);

            dc.DrawRoundedRectangle(brush, null, rect,
                radius + grow, radius + grow);
        }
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
        // 默认按高度取半圆（真胶囊）；宿主给了 PillCornerRadius 就保住按钮自身的圆角。
        double radius = double.IsNaN(PillCornerRadius) || PillCornerRadius <= 0
            ? h / 2
            : Math.Min(PillCornerRadius * scale, h / 2);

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

    // ==================== 磨砂快照（V2.7.1） ====================

    /// <summary>磨砂源换了：退订旧源的滚动事件、订新源、立即重截。</summary>
    private static void OnFrostSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var bar = (KxLiquidGlassBar)d;
        bar.DetachFrostSource();
        bar.AttachFrostSource(e.NewValue as FrameworkElement);
        bar.RequestFrostRefresh();
    }

    /// <summary>磨砂参数/不透明度变了：重截（参数影响像素，不只是重绘）。</summary>
    private static void OnFrostSettingsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((KxLiquidGlassBar)d).RequestFrostRefresh();

    /// <summary>
    /// 订阅磨砂源的滚动：页面滚起来时背后内容变了，玻璃底必须跟着重截，
    /// 否则磨砂会"冻住"在滚动前的画面上（这是 backdrop-filter 与静态贴图的分水岭）。
    /// <para>只挂 ScrollChanged 与 SizeChanged，不挂 LayoutUpdated——后者每帧都触发，
    /// 会导致持续重截把 UI 拖死。滚动事件本身有节流（见 <see cref="RequestFrostRefresh"/>）。</para>
    /// </summary>
    private void AttachFrostSource(FrameworkElement? source)
    {
        if (source == null) return;

        _frostHookedSource = source;
        source.SizeChanged += OnFrostSourceChangedInternal;
        source.AddHandler(ScrollViewer.ScrollChangedEvent,
            new ScrollChangedEventHandler(OnFrostSourceScrollChanged), handledEventsToo: true);
    }

    /// <summary>退订旧的磨砂源（防止换源后旧元素继续持有本控件）。</summary>
    private void DetachFrostSource()
    {
        if (_frostHookedSource == null) return;

        _frostHookedSource.SizeChanged -= OnFrostSourceChangedInternal;
        _frostHookedSource.RemoveHandler(ScrollViewer.ScrollChangedEvent,
            new ScrollChangedEventHandler(OnFrostSourceScrollChanged));
        _frostHookedSource = null;
    }

    private void OnFrostSourceChangedInternal(object sender, SizeChangedEventArgs e) =>
        RequestFrostRefresh();

    private void OnFrostSourceScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        // 只有纵向位移才影响磨砂取样区域；纯横向/内容高度变化不重截。
        if (Math.Abs(e.VerticalChange) > 0.01 || Math.Abs(e.ExtentHeightChange) > 0.01)
            RequestFrostRefresh();
    }

    /// <summary>
    /// 请求重截磨砂快照（合并到下一次渲染前统一执行）。
    /// <para>【为什么排队】一次页面切换会连着触发 SizeChanged + 多个 ScrollChanged，
    /// 每次都同步截屏会把切页拖慢几百毫秒。排队后同一消息泵内只截最后一次。</para>
    /// <para>【为什么要防自截】截取时如果导航条自己也在源元素的视觉树里（通常都在），
    /// 快照会把上一次的磨砂层也拍进去，形成"磨砂套磨砂"的脏圈。截取期间临时把
    /// 本控件 Opacity 置 0，截完立刻恢复——VisualBrush 渲染时会跳过不可见元素。</para>
    /// </summary>
    private void RequestFrostRefresh()
    {
        _frostDirty = true;

        if (_frostRefreshQueued) return;
        if (!IsLoaded) return;

        _frostRefreshQueued = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
        {
            _frostRefreshQueued = false;
            RefreshFrost();
        }));
    }

    /// <summary>
    /// 真正截取磨砂快照。源或尺寸缺失时清空快照（退回纯色玻璃），绝不抛异常。
    /// </summary>
    private void RefreshFrost()
    {
        if (!_frostDirty || !IsLoaded) return;

        FrameworkElement? source = FrostSource;
        if (source == null || source.ActualWidth <= 0 || source.ActualHeight <= 0)
        {
            ClearFrost();
            return;
        }

        Size size = RenderSize;
        if (size.Width < 2 || size.Height < 2)
            return;

        // 本控件在源元素里的位置 → 换算成源元素坐标系下的取样矩形。
        Point origin;
        try
        {
            origin = TranslatePoint(new Point(0, 0), source);
        }
        catch (InvalidOperationException)
        {
            // 两者不在同一视觉树（宿主把源配错了）：退回纯色玻璃，不抛。
            ClearFrost();
            return;
        }

        var region = new Rect(origin.X, origin.Y, size.Width, size.Height);

        KxFrostSettings settings = FrostSettings ?? DefaultFrostSettings();

        BitmapSource? shot;
        _capturingFrost = true;
        try
        {
            // 防自截：临时隐身自己，让快照只拍到"背后"的内容。
            double previous = Opacity;
            Opacity = 0;
            try
            {
                shot = KxWpfFrost.TryCreateRegionBackdrop(source, region, settings, FrostBackdrop);
            }
            finally
            {
                Opacity = previous;
            }
        }
        finally
        {
            _capturingFrost = false;
        }

        _frostDirty = false;

        if (shot == null)
        {
            ClearFrost();
            return;
        }

        _frostImage = shot;
        InvalidateVisual();
    }

    /// <summary>清空磨砂快照并退回纯色玻璃。</summary>
    private void ClearFrost()
    {
        _frostDirty = false;
        if (_frostImage == null) return;

        _frostImage = null;
        InvalidateVisual();
    }

    /// <summary>
    /// 主题默认磨砂档：从宿主给的玻璃填充亮度判断深浅。
    /// <para>库内不引宿主主题系统，所以用"玻璃填充的平均亮度"当代理指标：
    /// 深色主题的 GlassFill 是深棕半透明（平均亮度低），浅色主题接近纯白。
    /// 宿主想精确控制就直接给 <see cref="FrostSettings"/>。</para>
    /// </summary>
    private KxFrostSettings DefaultFrostSettings()
    {
        bool isDark = true;

        if (GlassFill is SolidColorBrush solid)
        {
            isDark = (solid.Color.R * 0.299 + solid.Color.G * 0.587 + solid.Color.B * 0.114) < 128;
        }
        else if (GlassFill is GradientBrush gradient && gradient.GradientStops.Count > 0)
        {
            double sum = 0;
            foreach (GradientStop stop in gradient.GradientStops)
            {
                Color c = stop.Color;
                sum += c.R * 0.299 + c.G * 0.587 + c.B * 0.114;
            }
            isDark = sum / gradient.GradientStops.Count < 128;
        }

        return KxFrostSettings.ForTheme(isDark);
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

    /// <summary>胶囊圆角变化：只影响绘制，不触发布局，重画一帧即可。</summary>
    private static void OnPillShapeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((KxLiquidGlassBar)d).InvalidateVisual();
}
