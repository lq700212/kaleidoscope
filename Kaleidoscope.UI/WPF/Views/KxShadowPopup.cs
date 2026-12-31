using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// KxShadowPopup —— 自动补偿阴影留白的 Popup（V2.11.20）。
///
/// 【干什么】Popup 的 Child 是 <see cref="KxShadowCard"/> 时，自动把卡片的
/// <see cref="KxShadowCard.EffectiveShadowMargin"/> 补偿进 <see cref="Popup.HorizontalOffset"/> /
/// <see cref="Popup.VerticalOffset"/>，让「可见卡片本体」（不含投影留白的外框）
/// 左缘对齐目标控件左缘、顶边距目标控件底边 <see cref="Gap"/>，无需宿主手算。
///
/// 【为什么需要它（RFIDPostPro 登录历史下拉的坑）】
///   · KxShadowCard 为了容纳投影，会在卡片本体外自动留一圈「阴影留白」
///     （按投影 Blur/Depth 算：浅色 Fx.DialogShadow=36、深色=44）；
///   · Popup 的定位原点是 Child 外框（含留白）的左上角，HorizontalOffset/VerticalOffset
///     也以它为基准——直接放 KxShadowCard 不补偿时，可见卡片会比目标控件向右下各偏出一圈留白；
///   · 留白还会随主题切换在 36 ↔ 44 之间变化，宿主写死 -36 之类的常量迟早漂移。
///   本控件监听卡片留白变化并随 Opened / Gap 变化重算，宿主只写 Gap。
///   （V2.10.9 的 KxSelectBox 在控件内部手抄过同一段补偿逻辑；V2.11.20 起下沉到这里，
///   KxSelectBox 模板与宿主 Popup 共用一份。）
///
/// 【怎么用】
///   &lt;ui:KxShadowPopup PlacementTarget="{Binding ElementName=TargetBox}"
///                     StaysOpen="False" AllowsTransparency="True" PopupAnimation="Fade"
///                     Gap="4"&gt;
///     &lt;ui:KxShadowCard CornerRadius="13" Padding="6"
///                      Background="{DynamicResource PanelBrush}"
///                      BorderBrush="{DynamicResource CardLineBrush}"
///                      BorderThickness="1"
///                      Shadow="{DynamicResource Fx.DialogShadow}"&gt;
///       …内容…
///     &lt;/ui:KxShadowCard&gt;
///   &lt;/ui:KxShadowPopup&gt;
///
/// 【纪律】
///   ① Child 直接放 KxShadowCard 本体（不要外包一层容器），否则找不到卡片、留白补偿不生效；
///   ② 偏移由本控件接管（默认 Placement=Bottom 左对齐），不要同时显式设
///      HorizontalOffset / VerticalOffset，也不要在宿主里再写一份 -margin 补偿；
///   ③ 只解决「留白造成的偏移」——卡片宽度/最小宽仍由宿主按需绑定（参考 KxSelectBox 的
///      ScrollViewer.MinWidth 写法，或把 KxShadowCard.CardWidth 绑到目标宽度）。
/// </summary>
public class KxShadowPopup : Popup
{
    /// <summary>可见卡片本体顶边与 PlacementTarget 底边的间距（DIP），默认 4。</summary>
    public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
        nameof(Gap), typeof(double), typeof(KxShadowPopup),
        new PropertyMetadata(4.0, OnGapChanged));

    private KxShadowCard? _card;
    private DependencyPropertyDescriptor? _marginDescriptor;
    private EventHandler? _marginChangedHandler;

    public KxShadowPopup()
    {
        // 绝对定位的 Placement 在没有 PlacementTarget 时会跑偏，对齐含义也按 Bottom 设计：
        // 卡片本体左缘对齐目标左缘、顶边在目标底边下方 Gap（宿主改 Placement 时仍只做留白补偿）。
        Placement = PlacementMode.Bottom;
        Opened += OnOpened;
    }

    /// <summary>可见卡片本体顶边与目标控件底边的间距（DIP），默认 4。</summary>
    public double Gap
    {
        get => (double)GetValue(GapProperty);
        set => SetValue(GapProperty, value);
    }

    private static void OnGapChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((KxShadowPopup)d).UpdateOffset();

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == ChildProperty)
        {
            // Child 在 XAML 里晚于构造赋值（模板里由模板实例化），只能在这里挂/摘留白监听。
            AttachCard(Child as KxShadowCard);
            UpdateOffset();
        }
    }

    private void OnOpened(object? sender, EventArgs e) => UpdateOffset();

    private void OnCardMarginChanged(object? sender, EventArgs e) => UpdateOffset();

    /// <summary>换绑卡片：先摘旧卡片的留白监听，再挂新卡片（避免换 Child 后悬挂引用）。</summary>
    private void AttachCard(KxShadowCard? card)
    {
        if (_card != null && _marginDescriptor != null && _marginChangedHandler != null)
        {
            _marginDescriptor.RemoveValueChanged(_card, _marginChangedHandler);
        }
        _marginDescriptor = null;
        _marginChangedHandler = null;
        _card = card;

        if (_card == null) return;

        // EffectiveShadowMargin 是只读 DP：Shadow 被主题 DynamicResource 换掉时会在卡片内部重算，
        // 必须监听变化（否则打开后切换主题，偏移仍停在旧留白 36）。
        _marginDescriptor = DependencyPropertyDescriptor.FromProperty(
            KxShadowCard.EffectiveShadowMarginProperty, typeof(KxShadowCard));
        if (_marginDescriptor != null)
        {
            _marginChangedHandler = OnCardMarginChanged;
            _marginDescriptor.AddValueChanged(_card, _marginChangedHandler);
        }
    }

    /// <summary>
    /// 把 Popup 偏移补偿到「可见卡片本体」：
    /// 卡片本体在外框内偏移 (margin.Left, margin.Top)，所以外框要反过来左移 margin.Left、
    /// 上移 margin.Top 再向下让出 Gap。Child 不是 KxShadowCard 时不碰宿主自设的偏移。
    /// </summary>
    private void UpdateOffset()
    {
        if (_card == null) return;

        Thickness margin = _card.EffectiveShadowMargin;
        double gap = double.IsNaN(Gap) ? 0 : Math.Max(0, Gap);
        HorizontalOffset = -margin.Left;
        VerticalOffset = gap - margin.Top;
    }
}
