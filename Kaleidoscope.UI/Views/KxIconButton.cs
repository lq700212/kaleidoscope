using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Kaleidoscope.UI.Converters;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// 图标按钮的点击动效类型（<see cref="KxIconButton"/> 专用）。
/// </summary>
public enum KxIconMotion
{
    /// <summary>只做悬停柔光/按压回弹，图标本身不额外运动。</summary>
    None,

    /// <summary>图标顺时针转一圈；配合 <see cref="KxIconButton.ShowMotionArc"/> 还会扫过一道光弧（刷新/重新加载语义）。</summary>
    Spin,

    /// <summary>图标左右摇摆后回正（"唤醒/呼叫"语义，例如手机配对、提示）。</summary>
    Wobble,

    /// <summary>图标逆时针转一圈（成对图标"翻面"语义，例如太阳/月亮、开/关）。</summary>
    Flip
}

/// <summary>
/// KxIconButton —— 带语义动效的 26px 圆形图标按钮【V2.5.0】。
///
/// 【干什么】
///   一个"图标按钮"的完整壳：透明圆底 + 悬停主色柔光 + 描边点亮 + 图标放大 +
///   按压缩小回弹 + 点击涟漪；再按 <see cref="ClickMotion"/> 给图标加一层语义动效
///   （旋转 / 摇摆 / 反向旋转），可选扫过一道 90° 光弧。
///
/// 【为什么需要它（Sinan 2026-11-30 实机反馈）】
///   顶栏的配对/刷新/主题三个按钮最初是三个手写 ControlTemplate：
///   · 每个按钮复制一遍 26px 圆钮的模板（悬停/按压/涟漪/动效各写一次，改一处漏两处）；
///   · 图标用字体字符（⟳ / ☾ / Segoe MDL2），不同机器渲染粗细不一致，也没法做旋转；
///   · 刷新按钮点下去"什么也没发生"——动效和命令没有绑定关系，纯靠 EventTrigger 碰运气。
///   本控件把"壳 + 动效"收成一个类：调用方只给图标和语义，动效由控件在 OnClick 里统一播放，
///   不会出现"加了命令忘了加动效"。
///
/// 【怎么用】
///   xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
///
///   <!-- 方式一：24 网格矢量路径（推荐，任意 DPI 线条一致） -->
///   <ui:KxIconButton Icon="M7,2 H17 A2,2 0 0 1 19,4 V20 ..."
///                    ClickMotion="Wobble" ToolTip="手机扫码配对"
///                    Foreground="{DynamicResource Brush.Muted}"
///                    HoverForeground="{DynamicResource Brush.Primary}"
///                    GlowBrush="{DynamicResource Brush.PrimaryDim}"
///                    RingBrush="{DynamicResource Brush.PrimaryLine}"
///                    RippleBrush="{DynamicResource Brush.Primary}"/>
///
///   <!-- 方式二：Content 放任意内容（例如太阳/月亮两个 Path 叠放） -->
///   <ui:KxIconButton ClickMotion="Flip">
///       <Grid Width="14" Height="14"> ... </Grid>
///   </ui:KxIconButton>
///
/// 【三条纪律】
///   ① Icon 与 Content 二选一：Icon 走内置 Path（24 网格、2.2 描边、圆头端点），
///      Content 走 ContentPresenter；同时给会重叠。
///   ② 图标动效由控件在 OnClick 里播放，不要在按钮上再挂 EventTrigger 重复动画。
///   ③ HoverForeground 由控件在鼠标进入时临时绑定到 Foreground、离开时解除绑定，
///      因此 Foreground 请通过 Style 设置（不要同时在实例上给 Foreground 设 Binding），
///      否则离开时原有绑定会被解除。
///
/// 【尺寸】默认 26×26，图标 14×14；两个值都是依赖属性，可按宿主需要调整。
/// </summary>
public class KxIconButton : Button
{
    /// <summary>图标几何（24×24 网格坐标）。为空时显示 <see cref="ContentControl.Content"/>。</summary>
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(Geometry), typeof(KxIconButton),
        new PropertyMetadata(null));

    /// <summary>图标显示边长（DIP），默认 14。Content 模式同样按这个尺寸约束内容区。</summary>
    public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(
        nameof(IconSize), typeof(double), typeof(KxIconButton),
        new PropertyMetadata(14.0));

    /// <summary>点击时图标的语义动效，默认 <see cref="KxIconMotion.None"/>。</summary>
    public static readonly DependencyProperty ClickMotionProperty = DependencyProperty.Register(
        nameof(ClickMotion), typeof(KxIconMotion), typeof(KxIconButton),
        new PropertyMetadata(KxIconMotion.None));

    /// <summary>点击动效时长（秒），默认 0.6。小于 0.05 按 0.05 处理，避免 0 时长动画异常。</summary>
    public static readonly DependencyProperty MotionDurationProperty = DependencyProperty.Register(
        nameof(MotionDuration), typeof(double), typeof(KxIconButton),
        new PropertyMetadata(0.6));

    /// <summary>
    /// 是否在 <see cref="KxIconMotion.Spin"/> 时扫过一道 90° 光弧，默认 false。
    /// 光弧颜色取 <see cref="RippleBrush"/>（为空时取 Foreground）。
    /// </summary>
    public static readonly DependencyProperty ShowMotionArcProperty = DependencyProperty.Register(
        nameof(ShowMotionArc), typeof(bool), typeof(KxIconButton),
        new PropertyMetadata(false));

    /// <summary>
    /// 悬停时的前景色（图标颜色）。为空则悬停不变色。
    /// 控件只在鼠标进入期间临时绑定，离开即解除，不会破坏原有主题绑定。
    /// </summary>
    public static readonly DependencyProperty HoverForegroundProperty = DependencyProperty.Register(
        nameof(HoverForeground), typeof(Brush), typeof(KxIconButton),
        new PropertyMetadata(null));

    /// <summary>悬停柔光填充；为空时模板自动退回 Foreground（再叠 12% 透明度由模板控制）。</summary>
    public static readonly DependencyProperty GlowBrushProperty = DependencyProperty.Register(
        nameof(GlowBrush), typeof(Brush), typeof(KxIconButton),
        new PropertyMetadata(null, OnBrushChanged));

    /// <summary>悬停描边色；为空时退回 Foreground。</summary>
    public static readonly DependencyProperty RingBrushProperty = DependencyProperty.Register(
        nameof(RingBrush), typeof(Brush), typeof(KxIconButton),
        new PropertyMetadata(null, OnBrushChanged));

    /// <summary>点击涟漪与光弧的颜色；为空时退回 Foreground。</summary>
    public static readonly DependencyProperty RippleBrushProperty = DependencyProperty.Register(
        nameof(RippleBrush), typeof(Brush), typeof(KxIconButton),
        new PropertyMetadata(null, OnBrushChanged));

    /// <summary>模板中的图标宿主（承载 Icon 的 Path 或调用方的 Content）。</summary>
    private FrameworkElement? _glyph;

    /// <summary>模板中的悬停柔光圆。</summary>
    private Shape? _glow;

    /// <summary>模板中的悬停描边圆环。</summary>
    private Shape? _ring;

    /// <summary>模板中的 90° 光弧 Path。</summary>
    private Shape? _arc;

    /// <summary>模板中的点击涟漪圆环。</summary>
    private Shape? _ripple;

    /// <summary>图标自身的缩放变换（Flip 用；与悬停放大分层，互不覆盖）。</summary>
    private ScaleTransform? _motionScale;

    /// <summary>图标自身的旋转变换（Spin / Wobble / Flip 共用）。</summary>
    private RotateTransform? _motionRotate;

    /// <summary>涟漪的缩放变换（每次点击从 0.6 扩散到 1.45）。</summary>
    private ScaleTransform? _rippleScale;

    /// <summary>当前是否已把 Foreground 临时绑定到 <see cref="HoverForeground"/>。</summary>
    private bool _hoverForegroundBound;

    /// <summary>
    /// 控件构造：把默认样式指向 Themes/Generic.xaml。
    /// 宿主可以 BasedOn 隐式样式再叠自己的主题色；也可以直接在实例上设属性。
    /// </summary>
    static KxIconButton()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(KxIconButton),
            new FrameworkPropertyMetadata(typeof(KxIconButton)));
    }

    /// <summary>24×24 网格矢量图标；为空时改用 <see cref="ContentControl.Content"/>。</summary>
    public Geometry? Icon
    {
        get => (Geometry?)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    /// <summary>图标显示边长（DIP），默认 14。</summary>
    public double IconSize
    {
        get => (double)GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    /// <summary>点击语义动效，默认无。</summary>
    public KxIconMotion ClickMotion
    {
        get => (KxIconMotion)GetValue(ClickMotionProperty);
        set => SetValue(ClickMotionProperty, value);
    }

    /// <summary>点击动效时长（秒），默认 0.6。</summary>
    public double MotionDuration
    {
        get => (double)GetValue(MotionDurationProperty);
        set => SetValue(MotionDurationProperty, value);
    }

    /// <summary>Spin 时是否附带 90° 光弧。</summary>
    public bool ShowMotionArc
    {
        get => (bool)GetValue(ShowMotionArcProperty);
        set => SetValue(ShowMotionArcProperty, value);
    }

    /// <summary>悬停前景色；为空则不变色。</summary>
    public Brush? HoverForeground
    {
        get => (Brush?)GetValue(HoverForegroundProperty);
        set => SetValue(HoverForegroundProperty, value);
    }

    /// <summary>悬停柔光填充；为空退回 Foreground。</summary>
    public Brush? GlowBrush
    {
        get => (Brush?)GetValue(GlowBrushProperty);
        set => SetValue(GlowBrushProperty, value);
    }

    /// <summary>悬停描边色；为空退回 Foreground。</summary>
    public Brush? RingBrush
    {
        get => (Brush?)GetValue(RingBrushProperty);
        set => SetValue(RingBrushProperty, value);
    }

    /// <summary>点击涟漪/光弧颜色；为空退回 Foreground。</summary>
    public Brush? RippleBrush
    {
        get => (Brush?)GetValue(RippleBrushProperty);
        set => SetValue(RippleBrushProperty, value);
    }

    /// <summary>
    /// 模板应用后缓存动效需要的元素与变换。
    /// 每次换模板（主题切换、重新应用样式）都会重新取，避免持有旧模板对象。
    /// </summary>
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        _glyph = GetTemplateChild("PART_Glyph") as FrameworkElement;
        _glow = GetTemplateChild("Glow") as Shape;
        _ring = GetTemplateChild("Ring") as Shape;
        _arc = GetTemplateChild("PART_Arc") as Shape;
        _ripple = GetTemplateChild("PART_Ripple") as Shape;

        _motionScale = null;
        _motionRotate = null;
        if (_glyph?.RenderTransform is TransformGroup group && group.Children.Count >= 2)
        {
            _motionScale = group.Children[0] as ScaleTransform;
            _motionRotate = group.Children[1] as RotateTransform;
        }

        _rippleScale = _ripple?.RenderTransform as ScaleTransform;
        UpdateBrushBindings();
    }

    /// <summary>
    /// 三个颜色依赖属性变更时重建模板元素的画刷绑定。
    /// 用代码绑定而不是模板 DataTrigger：模板触发器与 TemplateBinding 的优先级容易打架，
    /// 曾出现"GlowBrush 明明设了淡色，悬停却被兜底成 Foreground 的实心主色"。
    /// </summary>
    private static void OnBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((KxIconButton)d).UpdateBrushBindings();

    /// <summary>
    /// 把 Glow/Ring/Ripple/Arc 的画刷绑到对应属性；属性为空时退回 Foreground，
    /// 但会按元素语义自动降透明度（柔光 14%、描边 45%、涟漪/光弧 100%），
    /// 避免"没配颜色就糊成一坨实心圆"。
    /// 绑定会跟随 DynamicResource 的主题切换，不需要每次主题变更重新赋值。
    /// </summary>
    private void UpdateBrushBindings()
    {
        BindBrush(_glow, Shape.FillProperty, GlowBrush == null ? null : nameof(GlowBrush), 0.14);
        BindBrush(_ring, Shape.StrokeProperty, RingBrush == null ? null : nameof(RingBrush), 0.45);

        string? ripplePath = RippleBrush == null ? null : nameof(RippleBrush);
        BindBrush(_ripple, Shape.StrokeProperty, ripplePath, 1.0);
        BindBrush(_arc, Shape.StrokeProperty, ripplePath, 1.0);
    }

    /// <summary>
    /// 把一个模板元素的画刷属性绑到本控件的某个 Brush 属性；
    /// <paramref name="sourcePath"/> 为空时改用 Foreground，并按 <paramref name="fallbackOpacity"/> 降透明度。
    /// </summary>
    private void BindBrush(
        DependencyObject? target,
        DependencyProperty property,
        string? sourcePath,
        double fallbackOpacity)
    {
        if (target == null)
            return;

        BindingOperations.SetBinding(
            target,
            property,
            sourcePath == null
                ? new Binding(nameof(Foreground))
                {
                    Source = this,
                    Converter = new OpacityBrushConverter { Opacity = fallbackOpacity }
                }
                : new Binding(sourcePath) { Source = this });
    }

    /// <summary>
    /// 鼠标进入：把 Foreground 临时绑定到 <see cref="HoverForeground"/>。
    /// 用绑定而不是"保存旧值 + 恢复"是为了不破坏主题 DynamicResource：
    /// 离开时 ClearBinding 会自然回到样式里的动态资源，主题切换仍然跟手。
    /// </summary>
    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        if (HoverForeground == null || _hoverForegroundBound)
            return;

        SetBinding(ForegroundProperty, new Binding(nameof(HoverForeground)) { Source = this });
        _hoverForegroundBound = true;
    }

    /// <summary>鼠标离开：解除临时绑定，恢复样式/继承的前景色。</summary>
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (!_hoverForegroundBound)
            return;

        BindingOperations.ClearBinding(this, ForegroundProperty);
        _hoverForegroundBound = false;
    }

    /// <summary>
    /// 点击：先播放图标语义动效与涟漪，再走基类（触发 Click 事件/Command）。
    /// 先动画后命令，保证即使命令同步切换页面，用户也已经看到这一下反馈。
    /// </summary>
    protected override void OnClick()
    {
        PlayClickMotion();
        base.OnClick();
    }

    /// <summary>播放点击涟漪 + 当前 <see cref="ClickMotion"/> 对应的图标动效。</summary>
    private void PlayClickMotion()
    {
        PlayRipple();

        if (_glyph == null || ClickMotion == KxIconMotion.None)
            return;

        double seconds = Math.Max(0.05, MotionDuration);
        var duration = TimeSpan.FromSeconds(seconds);

        switch (ClickMotion)
        {
            case KxIconMotion.Spin:
                PlayRotation(360, duration);
                if (ShowMotionArc)
                    PlayArc(seconds);
                break;

            case KxIconMotion.Flip:
                PlayRotation(-360, duration);
                break;

            case KxIconMotion.Wobble:
                PlayWobble(duration);
                break;
        }
    }

    /// <summary>图标旋转一圈；FillBehavior.Stop 让角度回到 0，下一次点击才能重新转。</summary>
    private void PlayRotation(double angle, TimeSpan duration)
    {
        if (_motionRotate == null)
            return;

        _motionRotate.BeginAnimation(
            RotateTransform.AngleProperty,
            new DoubleAnimation(0, angle, duration)
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            });
    }

    /// <summary>
    /// 图标左右摇摆：-14° → 12° → -7° → 0。
    /// 关键帧按总时长百分比分布，宿主改 MotionDuration 时节奏整体缩放。
    /// </summary>
    private void PlayWobble(TimeSpan duration)
    {
        if (_motionRotate == null)
            return;

        var animation = new DoubleAnimationUsingKeyFrames
        {
            Duration = duration,
            FillBehavior = FillBehavior.Stop
        };

        animation.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(
            -14, KeyTime.FromPercent(0.18), new CubicEase { EasingMode = EasingMode.EaseOut }));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(12, KeyTime.FromPercent(0.42)));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(-7, KeyTime.FromPercent(0.64)));
        animation.KeyFrames.Add(new EasingDoubleKeyFrame(
            0, KeyTime.FromPercent(0.90), new CubicEase { EasingMode = EasingMode.EaseOut }));

        _motionRotate.BeginAnimation(RotateTransform.AngleProperty, animation);
    }

    /// <summary>
    /// 点击涟漪：主色细环从 0.6 倍扩散到 1.45 倍并淡出。
    /// 用 FillBehavior.Stop 回到基值，连续点击每次都能重新扩散。
    /// </summary>
    private void PlayRipple()
    {
        if (_ripple == null || _rippleScale == null)
            return;

        var duration = TimeSpan.FromSeconds(0.5);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        _rippleScale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            new DoubleAnimation(0.6, 1.45, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        _rippleScale.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            new DoubleAnimation(0.6, 1.45, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });

        var fade = new DoubleAnimationUsingKeyFrames
        {
            Duration = duration,
            FillBehavior = FillBehavior.Stop
        };
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.7, KeyTime.FromPercent(0)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));

        _ripple.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>
    /// 90° 光弧：逆时针扫过一圈并淡出，比"整个按钮闪一下"更像在刷新。
    /// 光弧本身固定在模板里（Opacity=0），这里只负责播放，不参与布局。
    /// </summary>
    private void PlayArc(double seconds)
    {
        if (_arc == null)
            return;

        var duration = TimeSpan.FromSeconds(seconds * 1.15);

        if (_arc.RenderTransform is RotateTransform rotate)
        {
            rotate.BeginAnimation(
                RotateTransform.AngleProperty,
                new DoubleAnimation(0, -360, duration)
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                });
        }

        var fade = new DoubleAnimationUsingKeyFrames
        {
            Duration = duration,
            FillBehavior = FillBehavior.Stop
        };
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(0)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0.9, KeyTime.FromPercent(0.14)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));

        _arc.BeginAnimation(OpacityProperty, fade);
    }
}
