using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Effects;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// KxShadowCard —— 圆角 + 独立投影层的通用卡片容器（V2.10.6）。
///
/// 【干什么】把 Popup 菜单、弹层卡片、页面卡片反复手抄的
///   “外层 Grid 留白 → 独立投影层 Border（IsHitTestVisible=False + Effect）→ 内容卡片 Border”
///   三层结构收进一个控件：宿主只写 <c>&lt;ui:KxShadowCard&gt;内容&lt;/ui:KxShadowCard&gt;</c>，
///   自动获得「投影不被 HWND 裁切 + 圆角四角干净 + 正文不被 Effect 位图化」的正确形态。
///
/// 【为什么需要它（RFIDPostPro 0.0.35 血泪）】
///   · WPF 的 <c>DropShadowEffect</c> 会超出元素矩形，而 Popup 是独立 HWND，窗口矩形等于
///     Child 的期望尺寸——直接把 Effect 挂在不留白的 Border 上，模糊/偏移被矩形硬裁，
///     圆角外侧变成直角灰边，看起来像“圆角没裁好”；
///   · Effect 挂载层会位图化整棵内容（文字发虚），所以投影必须与内容分层：
///     投影层只放一个同圆角的空 Border，内容卡片层不挂 Effect；
///   · 留白不能写死：投影大小随主题/宿主变化（浅色 Blur 36 / 深色 44），写死迟早被裁。
///     本控件默认<b>按 Shadow 的 BlurRadius / ShadowDepth 自动算留白</b>，换投影不用再改数字；
///     需要像素级锁定位置（已有 Popup 的偏移不能变）时再显式设 <c>ShadowMargin</c>。
///
/// 【怎么用】
///   xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
///   &lt;ui:KxShadowCard CornerRadius="13" Padding="6"
///                     Background="{DynamicResource PanelBrush}"
///                     BorderBrush="{DynamicResource CardLineBrush}"
///                     BorderThickness="1"
///                     Shadow="{DynamicResource Fx.DialogShadow}"
///                     CardWidth="372"&gt;
///       &lt;StackPanel&gt;…菜单内容…&lt;/StackPanel&gt;
///   &lt;/ui:KxShadowCard&gt;
///
///   · 页面/弹窗里直接用：给内容外面包一层即可，形状与 Popup 里完全一致；
///   · Popup 里：把本控件直接当 Popup.Child（不要在外面再手写 Margin 留白）；
///   · <c>Width</c> = 整体宽度（含阴影留白）；想固定“卡片本体宽度”请用 <c>CardWidth</c> /
///     <c>CardHeight</c>，控件会自动把留白加在外面；不设则随内容自适应。
///
/// 【纪律】
///   ① 颜色由宿主注入（Background / BorderBrush / Shadow），库内缺省走 Brush.Shell.* 与
///      Fx.WinShadow；方案 E 等自有键板宿主显式覆盖四件即可，缺键静默无投影属正常退化；
///   ② <c>Shadow</c> 只允许是 <see cref="DropShadowEffect"/>，不要额外给内容层挂 Effect；
///   ③ 已手写在 Popup 里的三层结构应替换为本控件，不要两套写法并存；
///   ④ 不要在内容层里用负 Margin 抵消留白——Popup 偏移以 Child 左上角为基准，
///      显式传 ShadowMargin 时必须同时核对原偏移（控件会自动把留白算进期望尺寸）。
/// </summary>
public class KxShadowCard : ContentControl
{
    /// <summary>阴影留白的默认值：自动按当前 <see cref="Shadow"/> 计算（NaN）。</summary>
    public const double AutoShadowMargin = double.NaN;

    /// <summary>卡片圆角（内容卡与投影层共用同一半径，保证阴影贴合圆角）。</summary>
    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(CornerRadius), typeof(KxShadowCard),
        new PropertyMetadata(new CornerRadius(13)));

    /// <summary>
    /// 阴影留白（四周一致，单位 DIP）。默认 <see cref="AutoShadowMargin"/>（NaN）=
    /// 按 <see cref="Shadow"/> 的 BlurRadius / ShadowDepth 自动计算；显式设 0 表示不留白
    /// （页面内不裁切场景可用，但投影边缘可能被父级 Clip 切到）。
    /// </summary>
    public static readonly DependencyProperty ShadowMarginProperty = DependencyProperty.Register(
        nameof(ShadowMargin), typeof(double), typeof(KxShadowCard),
        new PropertyMetadata(AutoShadowMargin, OnShadowGeometryChanged));

    /// <summary>
    /// 投影效果（只作用于独立的投影层，不会位图化正文）。缺省由 Generic.xaml 绑
    /// <c>Fx.WinShadow</c>；宿主用自有键板时可直接传自己的 <c>Fx.DialogShadow</c> 等。
    /// </summary>
    public static readonly DependencyProperty ShadowProperty = DependencyProperty.Register(
        nameof(Shadow), typeof(DropShadowEffect), typeof(KxShadowCard),
        new PropertyMetadata(null, OnShadowGeometryChanged));

    /// <summary>卡片本体宽度（不含阴影留白）；NaN=随内容自适应。</summary>
    public static readonly DependencyProperty CardWidthProperty = DependencyProperty.Register(
        nameof(CardWidth), typeof(double), typeof(KxShadowCard),
        new PropertyMetadata(double.NaN));

    /// <summary>卡片本体高度（不含阴影留白）；NaN=随内容自适应。</summary>
    public static readonly DependencyProperty CardHeightProperty = DependencyProperty.Register(
        nameof(CardHeight), typeof(double), typeof(KxShadowCard),
        new PropertyMetadata(double.NaN));

    private static readonly DependencyPropertyKey EffectiveShadowMarginPropertyKey =
        DependencyProperty.RegisterReadOnly(
            nameof(EffectiveShadowMargin), typeof(Thickness), typeof(KxShadowCard),
            new PropertyMetadata(new Thickness(0)));

    /// <summary>模板实际使用的留白（只读）：显式值优先，否则按投影参数自动计算。</summary>
    public static readonly DependencyProperty EffectiveShadowMarginProperty =
        EffectiveShadowMarginPropertyKey.DependencyProperty;

    static KxShadowCard()
    {
        // 子类必须重设 DefaultStyleKey，否则会继承 ContentControl 的样式键、
        // Generic.xaml 里给本控件写的模板永远不会应用（库内既有的子类坑位）。
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(KxShadowCard),
            new FrameworkPropertyMetadata(typeof(KxShadowCard)));
    }

    public KxShadowCard()
    {
        UpdateEffectiveShadowMargin();
    }

    /// <summary>卡片圆角，默认 13；投影层与内容卡共用。</summary>
    public CornerRadius CornerRadius
    {
        get => (CornerRadius)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    /// <summary>阴影留白；NaN=自动。</summary>
    public double ShadowMargin
    {
        get => (double)GetValue(ShadowMarginProperty);
        set => SetValue(ShadowMarginProperty, value);
    }

    /// <summary>投影效果（只挂在独立投影层）。</summary>
    public DropShadowEffect? Shadow
    {
        get => (DropShadowEffect?)GetValue(ShadowProperty);
        set => SetValue(ShadowProperty, value);
    }

    /// <summary>卡片本体宽度（不含留白）；NaN=自适应。</summary>
    public double CardWidth
    {
        get => (double)GetValue(CardWidthProperty);
        set => SetValue(CardWidthProperty, value);
    }

    /// <summary>卡片本体高度（不含留白）；NaN=自适应。</summary>
    public double CardHeight
    {
        get => (double)GetValue(CardHeightProperty);
        set => SetValue(CardHeightProperty, value);
    }

    /// <summary>模板实际使用的留白（只读依赖属性）。</summary>
    public Thickness EffectiveShadowMargin
        => (Thickness)GetValue(EffectiveShadowMarginProperty);

    private static void OnShadowGeometryChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((KxShadowCard)d).UpdateEffectiveShadowMargin();

    /// <summary>
    /// 重算模板留白。
    /// <para>显式值原样传；自动值 = <c>ceil(max(BlurRadius, ShadowDepth + 2))</c>——
    /// 实测 WPF <c>DropShadowEffect</c> 溢出边界主要由 BlurRadius 决定，再给偏移留 2px 余量。
    /// 例：浅色 Fx.DialogShadow(36, 12) → 36；深色(44, 14) → 44；
    /// 库缺省 Fx.WinShadow(24, 2) → 24。取不到投影时归零，不占无谓空白。</para>
    /// </summary>
    private void UpdateEffectiveShadowMargin()
    {
        double margin = ShadowMargin;
        if (double.IsNaN(margin))
        {
            DropShadowEffect? shadow = Shadow;
            if (shadow == null)
            {
                margin = 0;
            }
            else
            {
                double blur = double.IsNaN(shadow.BlurRadius) ? 0 : shadow.BlurRadius;
                double depth = double.IsNaN(shadow.ShadowDepth) ? 0 : shadow.ShadowDepth;
                margin = Math.Ceiling(Math.Max(blur, depth + 2));
                if (margin < 0) margin = 0;
            }
        }
        else if (double.IsNaN(margin) || margin < 0)
        {
            margin = 0;
        }

        SetValue(EffectiveShadowMarginPropertyKey, new Thickness(margin));
    }
}
