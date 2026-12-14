using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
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
    Flip,

    /// <summary>
    /// 图标轻轻向下点一下再回弹（"确认/打招呼"语义，例如账号、登录按钮）。
    /// 与整颗按钮的按压缩放分层：按钮缩、图标点头，动作更克制，不左右摇摆。
    /// </summary>
    Nod
}

/// <summary>
/// KxIconButton —— 带语义动效的 26px 圆形图标按钮【V2.5.1】。
///
/// 【干什么】
///   一个"图标按钮"的完整壳：透明圆底 + 悬停主色柔光 + 描边点亮 + 图标放大 +
///   按压缩小回弹 + 点击涟漪；再按 <see cref="ClickMotion"/> 给图标加一层语义动效
///   （旋转 / 摇摆 / 反向旋转 / 轻点头），可选扫过一道 90° 光弧。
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
/// 【尺寸】默认 26×26，图标 20×20（与 WinForms 侧 DefaultGlyphRatio 0.75 同口径：26×0.75≈19.5，
/// 取整 20 让 24 网格人形图标在 26px 圆钮里足够醒目）；两个值都是依赖属性，可按宿主需要调整。
/// </summary>
public class KxIconButton : Button
{
    /// <summary>图标几何（24×24 网格坐标）。为空时显示 <see cref="ContentControl.Content"/>。</summary>
    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon), typeof(Geometry), typeof(KxIconButton),
        new PropertyMetadata(null));

    /// <summary>
    /// 图标显示边长（DIP），默认 20（V1.11.2 由 14 调大：26px 圆钮里 14px 的人形图标
    /// 实际内容只有 ~10px，顶栏上太小；20 与 WinForms 侧 0.75 比例同口径）。
    /// Content 模式同样按这个尺寸约束内容区。
    /// </summary>
    public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(
        nameof(IconSize), typeof(double), typeof(KxIconButton),
        new PropertyMetadata(20.0));

    /// <summary>点击时图标的语义动效，默认 <see cref="KxIconMotion.None"/>。</summary>
    public static readonly DependencyProperty ClickMotionProperty = DependencyProperty.Register(
        nameof(ClickMotion), typeof(KxIconMotion), typeof(KxIconButton),
        new PropertyMetadata(KxIconMotion.None));

    /// <summary>
    /// 点击动效时长（秒），默认 0.6（唯一事实来源 = <see cref="KxIconButtonCore.DefaultMotionDurationSeconds"/>，
    /// 与 WinForms 版共用）。小于 0.05 按 0.05 处理，避免 0 时长动画异常。
    /// </summary>
    public static readonly DependencyProperty MotionDurationProperty = DependencyProperty.Register(
        nameof(MotionDuration), typeof(double), typeof(KxIconButton),
        new PropertyMetadata(KxIconButtonCore.DefaultMotionDurationSeconds));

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

    /// <summary>
    /// 悬停预转角度（度，默认 0 = 关闭）。大于 0 时鼠标进入按钮会把图标从当前角度
    /// 平滑转到该角度、离开时转回——设置按钮用它做"齿轮预转一个齿距"的机械咬合手感。
    /// 与点击动效（OnClick 一次性播放）分层：悬停期间点击 Spin 仍正常播放，
    /// 动画都打在同一个 <see cref="_motionRotate"/> 上，后启动的动画自然覆盖前一个。
    /// </summary>
    public static readonly DependencyProperty HoverSpinDegreesProperty = DependencyProperty.Register(
        nameof(HoverSpinDegrees), typeof(double), typeof(KxIconButton),
        new PropertyMetadata(0.0));

    /// <summary>悬停预转角度（度，默认 0 = 关闭，见 <see cref="HoverSpinDegreesProperty"/>）。</summary>
    public double HoverSpinDegrees
    {
        get => (double)GetValue(HoverSpinDegreesProperty);
        set => SetValue(HoverSpinDegreesProperty, value);
    }

    /// <summary>
    /// 是否循环播放点击动效（默认 false）。
    /// 置 true 后按 <see cref="ClickMotion"/> 的节奏反复播放"点击时的那一套"
    /// （图标动效 + 涟漪），用于气泡/未读提示出现时把用户视线引到该按钮；
    /// 置 false 立即停止并复位。用户点击按钮本身（<see cref="OnClick"/>）也会自动停止——
    /// 点击即视为"已确认收到提示"。
    /// </summary>
    public static readonly DependencyProperty IsNudgingProperty = DependencyProperty.Register(
        nameof(IsNudging), typeof(bool), typeof(KxIconButton),
        new PropertyMetadata(false, OnIsNudgingChanged));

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

    /// <summary>
    /// 点击转圈（Spin/Flip）是否正在播放。播放期间悬停预转不插队，
    /// 避免两条动画抢同一个 Angle 把整圈打断（表现为"转一半停住"）。
    /// </summary>
    private bool _clickSpinActive;

    /// <summary>图标自身的平移变换（Nod 用；与缩放/旋转分层，互不覆盖）。</summary>
    private TranslateTransform? _motionTranslate;

    /// <summary>
    /// 提醒循环的计时器：<see cref="IsNudging"/> 为 true 时按点击动效的节奏反复播放。
    /// 用 DispatcherTimer 而不是另写一套 Storyboard——直接复用 <see cref="PlayClickMotion"/>，
    /// 才能保证"提醒时看到的"与"用户点下去看到的"完全一致，不会两套动效慢慢走偏。
    /// </summary>
    private DispatcherTimer? _nudgeTimer;

    /// <summary>提醒循环当前是否已启动，避免重复 Start 打乱节奏。</summary>
    private bool _nudging;

    /// <summary>涟漪的缩放变换（起点/终点倍数见 <see cref="KxIconButtonCore.WpfRippleStartScale"/> / <see cref="KxIconButtonCore.WpfRippleEndScale"/>）。</summary>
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

    /// <summary>
    /// 实例构造只挂两个生命周期钩子：
    /// · Unloaded：切页/关窗时停掉提醒循环，避免 DispatcherTimer 在后台继续跑；
    /// · Loaded：如果 IsNudging 仍为 true（比如被临时移出视觉树），恢复循环。
    /// 点击动效本身由 OnClick 触发，不依赖这两个钩子。
    /// </summary>
    public KxIconButton()
    {
        Unloaded += (_, _) => StopNudgePlayback();
        Loaded += (_, _) =>
        {
            if (IsNudging) UpdateNudge();
        };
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
    /// 是否持续播放提醒晃动（默认 false）。典型用法：提示气泡弹出时置 true，
    /// 气泡关闭时置 false——用户一眼就能看出气泡指的是哪个按钮。
    /// </summary>
    public bool IsNudging
    {
        get => (bool)GetValue(IsNudgingProperty);
        set => SetValue(IsNudgingProperty, value);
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

        // 模板 Seal 时会把模板内的 Freezable（ScaleTransform/RotateTransform 等）自动冻结，
        // 冻结对象再 BeginAnimation 会抛"无法在 RotateTransform 上激活 Angle 属性，因为该对象
        // 已密封或已冻结"（Sinan 2026-11-30 点刷新按钮复现，整个 AsyncRelayCommand 兜底弹窗）。
        // 模板里的变换因此只能用于 XAML 触发器，代码动效必须换成自己 new 的可动画实例：
        // 数值按模板默认值重建（图标缩放 1 / 旋转 0、涟漪 0.6 倍、光弧 0°），行为不变。
        _motionScale = null;
        _motionRotate = null;
        _motionTranslate = null;
        if (_glyph != null)
        {
            _motionScale = new ScaleTransform(1, 1);
            _motionRotate = new RotateTransform(0);
            _motionTranslate = new TranslateTransform(0, 0);
            var group = new TransformGroup();
            group.Children.Add(_motionScale);
            group.Children.Add(_motionRotate);
            group.Children.Add(_motionTranslate);
            _glyph.RenderTransform = group;
        }

        _rippleScale = null;
        if (_ripple != null)
        {
            double start = KxIconButtonCore.WpfRippleStartScale;
            _rippleScale = new ScaleTransform(start, start);
            _ripple.RenderTransform = _rippleScale;
        }

        if (_arc != null)
        {
            // 光弧绕按钮圆心旋转（26 网格 → 13,13）。RenderTransformOrigin 必须清零，
            // 否则它会和 CenterX/CenterY 叠加，把圆心再偏移一次（模板里的 Path 同理）。
            _arc.RenderTransformOrigin = new Point(0, 0);
            _arc.RenderTransform = new RotateTransform(0) { CenterX = 13, CenterY = 13 };
        }

        // 提醒循环复用上面的图标变换：模板重应用后 _motionRotate/_ripple 已换成新的，
        // 计时器不用重建；如果仍在提醒状态，立即补一帧（否则要等下一个 tick 才看到动）。
        if (_nudging) PlayClickMotion();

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
        PlayHoverSpin(HoverSpinDegrees);
        if (HoverForeground == null || _hoverForegroundBound)
            return;

        SetBinding(ForegroundProperty, new Binding(nameof(HoverForeground)) { Source = this });
        _hoverForegroundBound = true;
    }

    /// <summary>鼠标离开：解除临时绑定，恢复样式/继承的前景色。</summary>
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        PlayHoverSpin(0);
        if (!_hoverForegroundBound)
            return;

        BindingOperations.ClearBinding(this, ForegroundProperty);
        _hoverForegroundBound = false;
    }

    /// <summary>
    /// 悬停预转：鼠标进入时把图标转到 <see cref="HoverSpinDegrees"/>，离开转回。
    /// FillBehavior.HoldEnd 让角度停在目标值（悬停期间保持）；离开的动画结束时
    /// 恰好回到 0，与基值一致，不会跳变。未启用（0）或模板未就绪时是纯空操作。
    /// </summary>
    private void PlayHoverSpin(double target)
    {
        if (HoverSpinDegrees <= 0 || _motionRotate == null)
            return;

        // 点击转圈期间不插队：让整圈完整走完（中途覆盖会看起来"卡一下"），
        // 动画结束的 Completed 会按鼠标是否仍悬停统一归位。
        if (_clickSpinActive)
            return;

        var duration = TimeSpan.FromMilliseconds(KxIconButtonCore.HoverSpinDurationMs);
        double from = _motionRotate.Angle is double a ? a : 0;
        if (Math.Abs(from - target) < 0.01)
            return;

        _motionRotate.BeginAnimation(
            RotateTransform.AngleProperty,
            new DoubleAnimation(from, target, duration)
            {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut },
                FillBehavior = FillBehavior.HoldEnd
            });
    }

    /// <summary>
    /// 点击：先播放图标语义动效与涟漪，再走基类（触发 Click 事件/Command）。
    /// 先动画后命令，保证即使命令同步切换页面，用户也已经看到这一下反馈。
    /// </summary>
    protected override void OnClick()
    {
        // 用户点这个按钮 = 已确认收到提示：先收掉提醒循环（它会把图标清零复位），
        // 再播一次正常的点击动效，最后交给 Command。
        if (IsNudging) IsNudging = false;
        PlayClickMotion();
        base.OnClick();
    }

    /// <summary>播放点击涟漪 + 当前 <see cref="ClickMotion"/> 对应的图标动效。</summary>
    private void PlayClickMotion()
    {
        PlayRipple();

        if (_glyph == null || ClickMotion == KxIconMotion.None)
            return;

        double seconds = Math.Max(KxIconButtonCore.MinMotionDurationSeconds, MotionDuration);
        var duration = TimeSpan.FromSeconds(seconds);

        switch (ClickMotion)
        {
            case KxIconMotion.Spin:
                PlayRotation(KxIconButtonCore.SpinDegrees, duration);
                if (ShowMotionArc)
                    PlayArc(seconds);
                break;

            case KxIconMotion.Flip:
                PlayRotation(KxIconButtonCore.FlipDegrees, duration);
                break;

            case KxIconMotion.Wobble:
                PlayWobble(duration);
                break;

            case KxIconMotion.Nod:
                PlayNod(duration);
                break;
        }
    }

    /// <summary>
    /// 图标旋转一圈，并从"当前实时角"起转、落到"齿位"（0° 或悬停预转角）。
    /// <para><b>为什么起点不是写死 0°</b>：悬停预转可能正停在 45°，写死 0 会先瞬跳回 0
    /// 再转（齿轮"闪一下"）。从当前角连续起转，观感是同一枚齿轮被继续拧动。</para>
    /// <para><b>为什么终点是 齿位+360°</b>：齿轮 8 齿、45° 对称，齿位之间视觉等价。
    /// 走满一圈后落回齿位，动画结束时把 Angle 归一到齿位不会产生可见跳变；
    /// 若鼠标已离开则归 0°，悬停移开再转回预转角也是一个完整齿距。</para>
    /// <para>缓动用 EaseInOut：起手和收尾都留一点加速/减速，中段匀速通过——
    /// 之前用 EaseOut（瞬间甩出半圈再黏住），Sinan 2026-11-30 实机反馈"看着不像转了一圈"。</para>
    /// </summary>
    private void PlayRotation(double angle, TimeSpan duration)
    {
        if (_motionRotate == null)
            return;

        // 落点齿位：鼠标悬停 = HoverSpinDegrees（设置按钮 45°），否则 0°。
        // 普通按钮 HoverSpinDegrees=0，终点仍是整圈，与旧版行为一致。
        double baseAngle = IsMouseOver ? HoverSpinDegrees : 0.0;
        double from = _motionRotate.Angle;
        double to = baseAngle + angle;

        _clickSpinActive = true;
        var animation = new DoubleAnimation(from, to, duration)
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseInOut },
            FillBehavior = FillBehavior.Stop
        };
        animation.Completed += (_, __) =>
        {
            _clickSpinActive = false;
            if (_motionRotate == null)
                return;

            // FillBehavior.Stop 会把角度退回基值 0；这里按鼠标当前状态落到齿位。
            // 0° 与 45° 对 8 齿齿轮视觉等价，不会看到跳变。
            _motionRotate.BeginAnimation(RotateTransform.AngleProperty, null);
            _motionRotate.Angle = IsMouseOver ? HoverSpinDegrees : 0.0;
        };

        _motionRotate.BeginAnimation(RotateTransform.AngleProperty, animation);
    }

    /// <summary>
    /// 图标左右摇摆：关键帧 -14° → 12° → -7° → 0。
    /// <para>V2.7.3：时间轴/角度/每帧缓动全部取自 <see cref="KxIconButtonCore"/>
    /// （与 WinForms 版共用同一张表），宿主改 <see cref="MotionDuration"/> 时节奏整体缩放。</para>
    /// </summary>
    private void PlayWobble(TimeSpan duration)
    {
        if (_motionRotate == null)
            return;

        _motionRotate.BeginAnimation(
            RotateTransform.AngleProperty,
            BuildKeyFrames(
                KxIconButtonCore.WobbleTimes,
                KxIconButtonCore.WobbleAngles,
                KxIconButtonCore.WobbleEases,
                duration));
    }

    /// <summary>
    /// 图标轻轻向下点一下再回弹（Nod）：0 → 2.2px → -0.4px → 0。
    /// 为什么不用 Wobble：左右摇摆适合"提醒/呼叫"，用在账号、登录这类
    /// 常规入口上像在抖动，反而抢注意力（2026-12-03 宿主实机反馈）。
    /// 垂直点头与按钮自身的按压缩放互不重叠，观感是"按了一下、人点了下头"。
    /// <para>V2.7.3：关键帧取自内核的 <see cref="KxIconButtonCore.NodTimes"/>、
    /// <see cref="KxIconButtonCore.NodOffsets"/> 与 <see cref="KxIconButtonCore.NodEases"/>。</para>
    /// </summary>
    private void PlayNod(TimeSpan duration)
    {
        if (_motionTranslate == null)
            return;

        _motionTranslate.BeginAnimation(
            TranslateTransform.YProperty,
            BuildKeyFrames(
                KxIconButtonCore.NodTimes,
                KxIconButtonCore.NodOffsets,
                KxIconButtonCore.NodEases,
                duration));
    }

    /// <summary>
    /// 把内核里的"时间轴 + 数值 + 缓动语义"三张表翻成 WPF 关键帧动画。
    /// <para><b>为什么要这个辅助方法</b>：WPF 的 <c>EasingDoubleKeyFrame</c> 需要
    /// (值, 时间百分比, 缓动函数) 三元组，而内核表把"缓动"抽象成
    /// <see cref="KxIconKeyEase"/>（平台无关）。转换只在这里做一次——
    /// 各动效方法里不要再手写时间点与角度值，否则两栈又会各写一份、慢慢走偏。</para>
    /// <para>三张表长度不一致时按最短的对齐（防御配置/手改代码造成的越界）。</para>
    /// </summary>
    private static DoubleAnimationUsingKeyFrames BuildKeyFrames(
        IReadOnlyList<float> times,
        IReadOnlyList<float> values,
        IReadOnlyList<KxIconKeyEase> eases,
        TimeSpan duration)
    {
        var animation = new DoubleAnimationUsingKeyFrames
        {
            Duration = duration,
            FillBehavior = FillBehavior.Stop
        };

        int count = Math.Min(times.Count, Math.Min(values.Count, eases.Count));
        for (int i = 0; i < count; i++)
        {
            IEasingFunction? ease = eases[i] switch
            {
                KxIconKeyEase.EaseOut => new CubicEase { EasingMode = EasingMode.EaseOut },
                KxIconKeyEase.EaseInOut => new CubicEase { EasingMode = EasingMode.EaseInOut },
                _ => null,
            };

            animation.KeyFrames.Add(ease == null
                ? new EasingDoubleKeyFrame(values[i], KeyTime.FromPercent(times[i]))
                : new EasingDoubleKeyFrame(values[i], KeyTime.FromPercent(times[i]), ease));
        }

        return animation;
    }

    // ------------------------------------------------------------------
    // 提醒晃动（IsNudging）：气泡提示挂在本按钮上时，把视线"晃"过来
    // ------------------------------------------------------------------

    /// <summary><see cref="IsNudging"/> 变更时启动/停止提醒循环。</summary>
    private static void OnIsNudgingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((KxIconButton)d).UpdateNudge();

    /// <summary>
    /// 按 <see cref="IsNudging"/> 启停提醒循环。
    /// "提醒"直接复用 <see cref="PlayClickMotion"/>：气泡里写着"扫码联机"，
    /// 按钮就按点击时的样子（摇摆 + 涟漪）一直演示这个动作，用户不用猜该点哪。
    /// </summary>
    private void UpdateNudge()
    {
        if (IsNudging)
        {
            if (_nudging) return;
            _nudging = true;

            EnsureNudgeTimer();
            // 立即播一次：气泡刚出现就看到按钮在动，不用等第一个间隔。
            PlayClickMotion();
            _nudgeTimer!.Start();
        }
        else
        {
            if (!_nudging) return;
            StopNudgePlayback();
        }
    }

    /// <summary>
    /// 懒创建提醒计时器，并按当前 <see cref="MotionDuration"/> 重算间隔。
    /// 间隔 = 点击动效时长 + 0.15s 留白：上一轮摇摆刚收尾，下一轮才起步，
    /// 节奏清楚；留白太短会糊成连续抽搐，太长又不够"在喊你"。
    /// </summary>
    private void EnsureNudgeTimer()
    {
        if (_nudgeTimer == null)
        {
            _nudgeTimer = new DispatcherTimer(DispatcherPriority.Render);
            _nudgeTimer.Tick += (_, _) => PlayClickMotion();
        }

        _nudgeTimer.Interval = TimeSpan.FromSeconds(
            Math.Max(KxIconButtonCore.NudgeMinIntervalSeconds, MotionDuration)
            + KxIconButtonCore.NudgeGapSeconds);
    }

    /// <summary>
    /// 停止提醒循环并把图标层复位。
    /// 必须显式清动画：FillBehavior.Stop 只保证动画结束回到基值，
    /// 中途停掉时 WPF 仍会把当前帧的值留在属性上（按钮会歪着停住）。
    /// </summary>
    private void StopNudgePlayback()
    {
        _nudgeTimer?.Stop();
        _nudging = false;
        StopIconMotion();
        StopRipple();
    }

    /// <summary>清除图标层动画，回到模板基值（旋转 0 / 缩放 1）。</summary>
    private void StopIconMotion()
    {
        _motionRotate?.BeginAnimation(RotateTransform.AngleProperty, null);
        _motionScale?.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        _motionScale?.BeginAnimation(ScaleTransform.ScaleYProperty, null);
    }

    /// <summary>清除涟漪动画；模板里 PART_Ripple 默认 Opacity=0，清除后自然消失。</summary>
    private void StopRipple()
    {
        _ripple?.BeginAnimation(OpacityProperty, null);
    }

    /// <summary>
    /// 点击涟漪：主色细环从内核起点倍数扩散到终点倍数并淡出
    /// （起点/终点/峰值透明度全部取自内核，与 WinForms 版的"半径比例"是同一套视觉语义的两种基准表达）。
    /// 用 FillBehavior.Stop 回到基值，连续点击每次都能重新扩散。
    /// </summary>
    private void PlayRipple()
    {
        if (_ripple == null || _rippleScale == null)
            return;

        double start = KxIconButtonCore.WpfRippleStartScale;
        double end = KxIconButtonCore.WpfRippleEndScale;
        double peak = KxIconButtonCore.WpfRipplePeakOpacity;
        var duration = TimeSpan.FromMilliseconds(KxIconButtonCore.RippleMs);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        _rippleScale.BeginAnimation(
            ScaleTransform.ScaleXProperty,
            new DoubleAnimation(start, end, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });
        _rippleScale.BeginAnimation(
            ScaleTransform.ScaleYProperty,
            new DoubleAnimation(start, end, duration) { EasingFunction = ease, FillBehavior = FillBehavior.Stop });

        var fade = new DoubleAnimationUsingKeyFrames
        {
            Duration = duration,
            FillBehavior = FillBehavior.Stop
        };
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(peak, KeyTime.FromPercent(0)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));

        _ripple.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>
    /// 90° 光弧：逆时针扫过一圈并淡出，比"整个按钮闪一下"更像在刷新。
    /// 光弧本身固定在模板里（Opacity=0），这里只负责播放，不参与布局。
    /// <para>V2.7.3：时长系数/总角度/峰值透明度/点亮占比全部取自内核
    /// （<see cref="KxIconButtonCore.ArcDurationFactor"/> 等），与 WinForms 版同源。</para>
    /// </summary>
    private void PlayArc(double seconds)
    {
        if (_arc == null)
            return;

        var duration = TimeSpan.FromSeconds(seconds * KxIconButtonCore.ArcDurationFactor);

        if (_arc.RenderTransform is RotateTransform rotate)
        {
            rotate.BeginAnimation(
                RotateTransform.AngleProperty,
                new DoubleAnimation(0, KxIconButtonCore.ArcTotalDegrees, duration)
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
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(
            KxIconButtonCore.WpfArcPeakOpacity, KeyTime.FromPercent(KxIconButtonCore.ArcRiseRatio)));
        fade.KeyFrames.Add(new LinearDoubleKeyFrame(0, KeyTime.FromPercent(1)));

        _arc.BeginAnimation(OpacityProperty, fade);
    }
}
