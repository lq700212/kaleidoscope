// =========================================================================
// KxSelectBox：WPF 圆角下拉选择框（V2.10.9 新增，继承 ComboBox）
//
// 【解决什么问题（RFIDPostPro 0.0.54 逐框目检结论）】
//   旧宿主自写的 AppComboBox 模板有四个观感问题：
//     ① Popup 内的 Border 直接挂 DropShadowEffect 且没有留白，投影被 Popup 的窗口矩形
//        硬裁，圆角外侧露出一圈直角灰边（“圆角发毛”）；
//     ② 下拉卡片没有内衬，条目贴住卡片圆角；
//     ③ 缺 ItemContainer 模板，条目落到系统默认 ComboBoxItem 模板，出现蓝色高亮块/虚线焦点框；
//     ④ 缺 Cursor=Hand、FocusVisualStyle=null、MaxDropDownHeight 绑定与文本前景继承。
//   本控件把输入框模板、条目容器、Popup 投影留白全部收进库，宿主只传配色依赖属性。
//
// 【结构（三块）】
//   输入框：圆角 Border + 内容 ContentPresenter（SelectionBoxItem 四件套）+ 矢量箭头 Path
//           + 覆盖整块的透明 ToggleButton；悬停/键盘聚焦/展开时叠加 AccentBrush 描边层。
//   下拉层：Popup（AllowsTransparency + Placement=Bottom）内放库控件 KxShadowCard——
//           投影只挂在独立投影层（不被 HWND 裁切、正文不被位图化），Padding=4 作内衬，
//           里面是 ScrollViewer + ItemsPresenter。
//   条目：  GetContainerForItemOverride 返回 KxSelectItem；PrepareContainerForItemOverride
//           把本控件的 RowHoverBrush / SelectedBrush / SelectedForegroundBrush 绑定给容器。
//
// 【Popup 偏移为什么要代码补偿（关键坑位）】
//   KxShadowCard 为了容纳投影会在内容外自动留一圈白（EffectiveShadowMargin，随 Shadow 的
//   Blur/Depth 变化：浅色 36、深色 44）。Popup 的定位原点与 HorizontalOffset/VerticalOffset
//   都以 Child 外框左上角为准——若偏移留 0，可见卡片会比输入框右/下偏出一圈。
//   所以 OnApplyTemplate / 留白变化 / 尺寸变化 / 展开前都重算：
//     HorizontalOffset = -margin, VerticalOffset = 4 - margin，
//   让可见卡片本体左边贴输入框左边、顶边离输入框底 4px。
//   同时把卡片内 ScrollViewer.MinWidth 设为 ActualWidth 减去卡片内边距与边框，保证下拉
//   至少与输入框同宽（仅卡片 CardWidth=NaN 自适应时；内容更宽可继续撑开）。
//
// 【零主题键】所有颜色都是依赖属性，默认值是浅色安全的中性色（仿 KxDateTimePicker），
//   不引用 Brush.Shell.* 或宿主的方案 E 键名；宿主直接传自己的主题 Brush 即可切肤。
//
// 【怎么接】
//   xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
//   <ui:KxSelectBox Width="200"
//                   ItemsSource="{Binding Options}"
//                   SelectedItem="{Binding Selected, Mode=TwoWay}"
//                   DisplayMemberPath="Label"
//                   Foreground="{DynamicResource FgBrush}"
//                   Background="{DynamicResource InputBrush}"
//                   BorderBrush="{DynamicResource BorderBrush}"
//                   CornerRadius="{DynamicResource BtnCornerRadius}"
//                   AccentBrush="{DynamicResource PrimaryBrush}"
//                   ArrowBrush="{DynamicResource MutedBrush}"
//                   PanelBrush="{DynamicResource PanelBrush}"
//                   RowHoverBrush="{DynamicResource RowHoverBrush}"
//                   SelectedBrush="{DynamicResource PrimaryDimBrush}"
//                   SelectedForegroundBrush="{DynamicResource CodeFgBrush}"
//                   PopupShadow="{DynamicResource Fx.DialogShadow}"/>
//   （通常写成宿主样式 BasedOn="{StaticResource {x:Type ui:KxSelectBox}}" 集中设一次。）
// =========================================================================

using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// 圆角下拉选择框：库控件的零主题键版本，宿主传配色即可；原生 ComboBox API 全部保留。
/// </summary>
public class KxSelectBox : ComboBox
{
    /// <summary>下拉卡片顶边与输入框底边的视觉间距（DIP）。</summary>
    private const double PopupGap = 4;

    private static readonly Brush DefaultAccent = Brushes.MediumPurple;
    private static readonly Brush DefaultArrow = Freeze(new SolidColorBrush(Color.FromRgb(0x6B, 0x72, 0x80)));
    private static readonly Brush DefaultPanel = Brushes.White;
    private static readonly Brush DefaultRowHover = Freeze(new SolidColorBrush(Color.FromRgb(0xF3, 0xF5, 0xF9)));
    private static readonly Brush DefaultSelected = Freeze(new SolidColorBrush(Color.FromRgb(0xED, 0xE7, 0xFD)));
    private static readonly Brush DefaultSelectedForeground = Freeze(new SolidColorBrush(Color.FromRgb(0x5B, 0x3F, 0xD1)));

    /// <summary>悬停 / 键盘聚焦 / 展开时的输入框描边色。</summary>
    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(Brush), typeof(KxSelectBox),
        new FrameworkPropertyMetadata(DefaultAccent));

    /// <summary>箭头三角填充色。</summary>
    public static readonly DependencyProperty ArrowBrushProperty = DependencyProperty.Register(
        nameof(ArrowBrush), typeof(Brush), typeof(KxSelectBox),
        new FrameworkPropertyMetadata(DefaultArrow));

    /// <summary>下拉卡片底色。</summary>
    public static readonly DependencyProperty PanelBrushProperty = DependencyProperty.Register(
        nameof(PanelBrush), typeof(Brush), typeof(KxSelectBox),
        new FrameworkPropertyMetadata(DefaultPanel));

    /// <summary>下拉卡片投影（仅作用于 KxShadowCard 的独立投影层，不会位图化正文）。</summary>
    public static readonly DependencyProperty PopupShadowProperty = DependencyProperty.Register(
        nameof(PopupShadow), typeof(DropShadowEffect), typeof(KxSelectBox),
        new FrameworkPropertyMetadata(null));

    /// <summary>悬停条目底色（绑定给 KxSelectItem）。</summary>
    public static readonly DependencyProperty RowHoverBrushProperty = DependencyProperty.Register(
        nameof(RowHoverBrush), typeof(Brush), typeof(KxSelectBox),
        new FrameworkPropertyMetadata(DefaultRowHover));

    /// <summary>已选条目底色（绑定给 KxSelectItem）。</summary>
    public static readonly DependencyProperty SelectedBrushProperty = DependencyProperty.Register(
        nameof(SelectedBrush), typeof(Brush), typeof(KxSelectBox),
        new FrameworkPropertyMetadata(DefaultSelected));

    /// <summary>已选条目前景色（绑定给 KxSelectItem）。</summary>
    public static readonly DependencyProperty SelectedForegroundBrushProperty = DependencyProperty.Register(
        nameof(SelectedForegroundBrush), typeof(Brush), typeof(KxSelectBox),
        new FrameworkPropertyMetadata(DefaultSelectedForeground));

    /// <summary>输入框与下拉卡片的圆角（默认 8）。</summary>
    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(CornerRadius), typeof(KxSelectBox),
        new FrameworkPropertyMetadata(new CornerRadius(8)));

    private Popup? _popup;
    private KxShadowCard? _card;
    private ScrollViewer? _scrollViewer;
    private DependencyPropertyDescriptor? _cardMarginDescriptor;
    private EventHandler? _cardMarginChangedHandler;

    static KxSelectBox()
    {
        // 子类必须重设 DefaultStyleKey，Generic.xaml 的默认样式才会应用，而不是继承 ComboBox 的系统模板。
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(KxSelectBox),
            new FrameworkPropertyMetadata(typeof(KxSelectBox)));
    }

    public KxSelectBox()
    {
        Cursor = Cursors.Hand;
        FocusVisualStyle = null;
        DropDownOpened += OnDropDownOpened;
        SizeChanged += OnSizeChanged;
    }

    /// <summary>悬停 / 键盘聚焦 / 展开时的输入框描边色。</summary>
    public Brush AccentBrush
    {
        get => (Brush)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    /// <summary>箭头三角填充色。</summary>
    public Brush ArrowBrush
    {
        get => (Brush)GetValue(ArrowBrushProperty);
        set => SetValue(ArrowBrushProperty, value);
    }

    /// <summary>下拉卡片底色。</summary>
    public Brush PanelBrush
    {
        get => (Brush)GetValue(PanelBrushProperty);
        set => SetValue(PanelBrushProperty, value);
    }

    /// <summary>下拉卡片投影（DropShadowEffect；null 表示无投影）。</summary>
    public DropShadowEffect? PopupShadow
    {
        get => (DropShadowEffect?)GetValue(PopupShadowProperty);
        set => SetValue(PopupShadowProperty, value);
    }

    /// <summary>悬停条目底色（绑定给 KxSelectItem）。</summary>
    public Brush RowHoverBrush
    {
        get => (Brush)GetValue(RowHoverBrushProperty);
        set => SetValue(RowHoverBrushProperty, value);
    }

    /// <summary>已选条目底色（绑定给 KxSelectItem）。</summary>
    public Brush SelectedBrush
    {
        get => (Brush)GetValue(SelectedBrushProperty);
        set => SetValue(SelectedBrushProperty, value);
    }

    /// <summary>已选条目前景色（绑定给 KxSelectItem）。</summary>
    public Brush SelectedForegroundBrush
    {
        get => (Brush)GetValue(SelectedForegroundBrushProperty);
        set => SetValue(SelectedForegroundBrushProperty, value);
    }

    /// <summary>输入框与下拉卡片的圆角。</summary>
    public CornerRadius CornerRadius
    {
        get => (CornerRadius)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    // =====================================================================
    // 条目容器：统一换成库内 KxSelectItem，并把配色绑定给每个容器
    // =====================================================================

    protected override DependencyObject GetContainerForItemOverride()
        => new KxSelectItem();

    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);
        if (element is KxSelectItem container)
        {
            // 绑定而非拷贝：宿主/主题在运行期切换配色时，已经生成的条目也会跟着变。
            // Foreground 也要从控件继承：条目默认样式是浅色安全值，深色主题不改就会变成深字配深底。
            container.SetBinding(ForegroundProperty,
                new Binding(nameof(Foreground)) { Source = this });
            container.SetBinding(KxSelectItem.RowHoverBrushProperty,
                new Binding(nameof(RowHoverBrush)) { Source = this });
            container.SetBinding(KxSelectItem.SelectedBrushProperty,
                new Binding(nameof(SelectedBrush)) { Source = this });
            container.SetBinding(KxSelectItem.SelectedForegroundBrushProperty,
                new Binding(nameof(SelectedForegroundBrush)) { Source = this });
        }
    }

    // =====================================================================
    // 模板与 Popup 定位补偿
    // =====================================================================

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        // 模板可能被重新应用（换肤/手工换 Template）：先解除旧卡片的留白监听，避免悬挂引用。
        DetachCardListener();

        _popup = GetTemplateChild("PART_Popup") as Popup;
        _card = GetTemplateChild("PART_Card") as KxShadowCard;
        _scrollViewer = GetTemplateChild("PART_ScrollViewer") as ScrollViewer;

        if (_card != null)
        {
            // EffectiveShadowMargin 是只读 DP（随 Shadow 的 Blur/Depth 在模板应用后才算出来），
            // 必须监听变化才能把 Offset 从 0 修正到 -36 / -44。
            _cardMarginDescriptor = DependencyPropertyDescriptor.FromProperty(
                KxShadowCard.EffectiveShadowMarginProperty, typeof(KxShadowCard));
            if (_cardMarginDescriptor != null)
            {
                _cardMarginChangedHandler = OnCardMarginChanged;
                _cardMarginDescriptor.AddValueChanged(_card, _cardMarginChangedHandler);
            }
        }

        UpdatePopupLayout();
    }

    private void OnDropDownOpened(object? sender, EventArgs e) => UpdatePopupLayout();

    private void OnSizeChanged(object? sender, SizeChangedEventArgs e) => UpdatePopupLayout();

    private void OnCardMarginChanged(object? sender, EventArgs e) => UpdatePopupLayout();

    private void DetachCardListener()
    {
        if (_cardMarginDescriptor != null && _card != null && _cardMarginChangedHandler != null)
        {
            _cardMarginDescriptor.RemoveValueChanged(_card, _cardMarginChangedHandler);
        }
        _cardMarginDescriptor = null;
        _cardMarginChangedHandler = null;
    }

    /// <summary>
    /// 把 Popup 偏移补偿到「可见卡片本体贴输入框」，并按输入框实际宽度同步下拉最小宽度。
    /// </summary>
    private void UpdatePopupLayout()
    {
        if (_popup != null)
        {
            double marginLeft = 0;
            double marginTop = 0;
            if (_card != null)
            {
                marginLeft = _card.EffectiveShadowMargin.Left;
                marginTop = _card.EffectiveShadowMargin.Top;
            }
            // Popup 偏移原点在 KxShadowCard 外框（含阴影留白）左上角：
            // 左移 -margin 让卡片本体左缘对齐输入框左缘，上移 gap - margin 让卡片顶离输入框底 gap。
            _popup.HorizontalOffset = -marginLeft;
            _popup.VerticalOffset = PopupGap - marginTop;
        }

        if (_card != null && _scrollViewer != null)
        {
            if (double.IsNaN(_card.CardWidth))
            {
                double chrome = _card.Padding.Left + _card.Padding.Right
                              + _card.BorderThickness.Left + _card.BorderThickness.Right;
                double minWidth = ActualWidth - chrome;
                _scrollViewer.MinWidth = minWidth > 0 ? minWidth : 0;
            }
            else
            {
                // 宿主显式锁定卡片宽度时，下拉宽度由 CardWidth 决定，不再撑最小宽。
                _scrollViewer.MinWidth = 0;
            }
        }
    }

    private static Brush Freeze(Brush brush)
    {
        if (brush.CanFreeze)
        {
            brush.Freeze();
        }
        return brush;
    }
}
