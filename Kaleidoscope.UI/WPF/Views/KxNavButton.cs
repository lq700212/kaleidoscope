using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Kaleidoscope.UI.Converters;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// KxNavButton —— 底部/侧边导航用的胶囊按钮【V2.5.0】。
///
/// 【干什么】
///   把"导航项"这件小事收成一个按钮：胶囊底（KxCapsuleBorder 自动半高）+
///   悬停淡底 + 选中实底 + 选中加粗，内容由调用方放（图标 + 文字 + 角标）。
///   选中态不再靠 <c>Tag="True"</c> 这种约定，而是明确的 <see cref="IsActive"/>。
///
/// 【为什么需要它（Sinan 2026-11-30 实机反馈）】
///   底部悬浮 Dock 的导航项原来是宿主里一份手写 ControlTemplate：
///   · 选中态用 <c>Tag="True"</c> 传，语义靠约定，换个项目就忘；
///   · 悬停/选中的颜色全写死宿主主题键（Brush.PrimaryDim / Brush.PrimaryGrad），
///     别的项目想复用只能整段抄走再改键名；
///   · 模板里塞了 Tag 触发器，选中态与悬停态同时命中时谁覆盖谁取决于触发器顺序，
///     想加"当前页禁用悬停"之类的规则无处下手。
///   本控件把状态收敛成 3 个依赖属性（IsActive / Hover* / Active*），
///   颜色全部由调用方注入，库内零主题键依赖。
///
/// 【怎么用】
///   xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
///
///   <!-- 最省事：只给 IsActive，颜色用 Foreground 自动派生（悬停 10% / 选中 16%） -->
///   <ui:KxNavButton IsActive="{Binding IsActive}" Command="{Binding NavigateCommand}"
///                   CommandParameter="{Binding Key}">
///       <StackPanel Orientation="Horizontal">
///           <TextBlock Text="{Binding Icon}" Margin="0,0,7,0"/>
///           <TextBlock Text="{Binding Label}"/>
///       </StackPanel>
///   </ui:KxNavButton>
///
///   <!-- 要品牌色：显式给四个 Brush（通常来自宿主主题键） -->
///   <ui:KxNavButton IsActive="{Binding IsActive}"
///                   HoverBackground="{DynamicResource Brush.PrimaryDim}"
///                   HoverForeground="{DynamicResource Brush.Fg}"
///                   ActiveBackground="{DynamicResource Brush.PrimaryGrad}"
///                   ActiveForeground="{DynamicResource Brush.OnPrimary}"/>
///
/// 【纪律】
///   ① 内容里的 TextBlock 不要显式设 Foreground，否则不会跟随选中/悬停变色；
///      角标这类"故意不跟随"的文字可以单独设。
///   ② 颜色优先级：IsActive &gt; 悬停 &gt; 常态；IsActive 时不响应悬停（选中项不再闪）。
///   ③ 选中加粗由 <see cref="ActiveFontWeight"/> 控制，默认 Bold。
/// </summary>
public class KxNavButton : Button
{
    /// <summary>是否当前页（选中态）。默认 false。</summary>
    public static readonly DependencyProperty IsActiveProperty = DependencyProperty.Register(
        nameof(IsActive), typeof(bool), typeof(KxNavButton),
        new PropertyMetadata(false, OnVisualStateChanged));

    /// <summary>悬停背景；为空时用 Foreground 的 10%。</summary>
    public static readonly DependencyProperty HoverBackgroundProperty = DependencyProperty.Register(
        nameof(HoverBackground), typeof(Brush), typeof(KxNavButton),
        new PropertyMetadata(null, OnVisualStateChanged));

    /// <summary>悬停前景（文字/图标色）；为空时保持原 Foreground。</summary>
    public static readonly DependencyProperty HoverForegroundProperty = DependencyProperty.Register(
        nameof(HoverForeground), typeof(Brush), typeof(KxNavButton),
        new PropertyMetadata(null, OnVisualStateChanged));

    /// <summary>选中背景；为空时用 Foreground 的 16%。支持渐变刷（设计稿的琥珀渐变胶囊）。</summary>
    public static readonly DependencyProperty ActiveBackgroundProperty = DependencyProperty.Register(
        nameof(ActiveBackground), typeof(Brush), typeof(KxNavButton),
        new PropertyMetadata(null, OnVisualStateChanged));

    /// <summary>选中前景（文字/图标色）；为空时保持原 Foreground。</summary>
    public static readonly DependencyProperty ActiveForegroundProperty = DependencyProperty.Register(
        nameof(ActiveForeground), typeof(Brush), typeof(KxNavButton),
        new PropertyMetadata(null, OnVisualStateChanged));

    /// <summary>选中时的字重，默认 Bold（设计稿选中项加粗）。</summary>
    public static readonly DependencyProperty ActiveFontWeightProperty = DependencyProperty.Register(
        nameof(ActiveFontWeight), typeof(FontWeight), typeof(KxNavButton),
        new PropertyMetadata(FontWeights.Bold, OnVisualStateChanged));

    /// <summary>模板里的胶囊外壳（KxCapsuleBorder 是 Border 子类）。</summary>
    private Border? _shell;

    /// <summary>模板里的内容宿主（文字颜色/字重挂在它身上，不动 Button.Foreground）。</summary>
    private ContentPresenter? _content;

    /// <summary>把默认样式指向 Themes/Generic.xaml。</summary>
    static KxNavButton()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(KxNavButton),
            new FrameworkPropertyMetadata(typeof(KxNavButton)));
    }

    /// <summary>是否当前页（选中态）。</summary>
    public bool IsActive
    {
        get => (bool)GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    /// <summary>悬停背景；为空用 Foreground 的 10%。</summary>
    public Brush? HoverBackground
    {
        get => (Brush?)GetValue(HoverBackgroundProperty);
        set => SetValue(HoverBackgroundProperty, value);
    }

    /// <summary>悬停前景；为空保持原 Foreground。</summary>
    public Brush? HoverForeground
    {
        get => (Brush?)GetValue(HoverForegroundProperty);
        set => SetValue(HoverForegroundProperty, value);
    }

    /// <summary>选中背景；为空用 Foreground 的 16%。</summary>
    public Brush? ActiveBackground
    {
        get => (Brush?)GetValue(ActiveBackgroundProperty);
        set => SetValue(ActiveBackgroundProperty, value);
    }

    /// <summary>选中前景；为空保持原 Foreground。</summary>
    public Brush? ActiveForeground
    {
        get => (Brush?)GetValue(ActiveForegroundProperty);
        set => SetValue(ActiveForegroundProperty, value);
    }

    /// <summary>选中字重，默认 Bold。</summary>
    public FontWeight ActiveFontWeight
    {
        get => (FontWeight)GetValue(ActiveFontWeightProperty);
        set => SetValue(ActiveFontWeightProperty, value);
    }

    /// <summary>模板应用后缓存外壳与内容宿主，并立即套一遍当前状态。</summary>
    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();

        _shell = GetTemplateChild("PART_Shell") as Border;
        _content = GetTemplateChild("PART_Content") as ContentPresenter;
        UpdateVisualState();
    }

    /// <summary>鼠标进入：选中项不变色，未选中项显示悬停淡底。</summary>
    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        UpdateVisualState();
    }

    /// <summary>鼠标离开：回到常态或选中态。</summary>
    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        UpdateVisualState();
    }

    /// <summary>
    /// 内容换了要重新套一遍当前状态：新内容里的 TextBlock 还没有颜色/字重，
    /// 不补这一步会停留在继承的常态灰（导航项内容是 StackPanel 时的常见场景）。
    /// </summary>
    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        UpdateVisualState();
    }

    /// <summary>状态属性变更时重算（模板尚未应用时由 OnApplyTemplate 补一次）。</summary>
    private static void OnVisualStateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((KxNavButton)d).UpdateVisualState();

    /// <summary>
    /// 按"选中 &gt; 悬停 &gt; 常态"更新外壳底色、文字色与字重。
    /// 用代码设绑定而不是模板触发器：触发器与 TemplateBinding 的优先级容易打架，
    /// 且"属性为空时降透明度"这种运算 XAML 触发器表达不了（KxIconButton 同款教训）。
    /// </summary>
    private void UpdateVisualState()
    {
        if (_shell == null || _content == null)
            return;

        if (IsActive)
        {
            BindBrush(_shell, Border.BackgroundProperty, nameof(ActiveBackground), ActiveBackground, 0.16);
            ApplyContentTextStyle(nameof(ActiveForeground), ActiveForeground, ActiveFontWeight);
            return;
        }

        if (IsMouseOver)
        {
            BindBrush(_shell, Border.BackgroundProperty, nameof(HoverBackground), HoverBackground, 0.10);
            ApplyContentTextStyle(nameof(HoverForeground), HoverForeground, FontWeights.Normal);
            return;
        }

        BindBrush(_shell, Border.BackgroundProperty, nameof(Background), Background, 0);
        ApplyContentTextStyle(null, null, FontWeights.Normal);
    }

    /// <summary>
    /// 把外壳的某个 Brush 属性绑到本控件的指定画刷属性；
    /// 显式画刷为空时退回 Foreground，并按 <paramref name="fallbackOpacity"/> 降透明度。
    /// </summary>
    private void BindBrush(
        DependencyObject target,
        DependencyProperty property,
        string sourcePath,
        Brush? explicitBrush,
        double fallbackOpacity)
    {
        BindingOperations.SetBinding(
            target,
            property,
            explicitBrush != null
                ? new Binding(sourcePath) { Source = this }
                : new Binding(nameof(Foreground))
                {
                    Source = this,
                    Converter = new OpacityBrushConverter { Opacity = fallbackOpacity }
                });
    }

    /// <summary>
    /// 内容文字色与字重：有显式前景色就绑过去，没有就清除本地值、回落到继承的 Foreground。
    /// 不动 Button.Foreground 本身，避免破坏宿主用 DynamicResource 设的主题绑定。
    ///
    /// 【为什么写到内容根元素上（V2.10.4 修正）】
    ///   <see cref="ContentPresenter"/> 的 TextElement.Foreground / FontWeight 只对
    ///   它自己生成的文本（Content 是 string）生效。Content 换成 StackPanel / Grid 这类
    ///   自定义元素后，内容元素的逻辑父级是**按钮**而不是 ContentPresenter，属性继承会
    ///   落到 Button.Foreground 上——选中/悬停配色完全不生效（2026-12-15 RFIDPostPro
    ///   顶栏实拍：选中项文字仍是常态灰，ContentPresenter 的绑定值明明正确）。
    ///   所以自定义内容必须把样式写到内容根元素，子 TextBlock 才能继承到；字符串内容
    ///   仍写 ContentPresenter（它内部生成的 TextBlock 不在外部逻辑树里）。
    /// </summary>
    private void ApplyContentTextStyle(string? sourcePath, Brush? explicitBrush, FontWeight weight)
    {
        if (_content == null)
            return;

        // 自定义内容优先用内容根；string / null 内容回落到 ContentPresenter。
        DependencyObject target = Content as FrameworkElement ?? (DependencyObject)_content;

        if (sourcePath == null || explicitBrush == null)
        {
            target.ClearValue(TextElement.ForegroundProperty);
        }
        else
        {
            BindingOperations.SetBinding(
                target,
                TextElement.ForegroundProperty,
                new Binding(sourcePath) { Source = this });
        }

        target.SetValue(TextElement.FontWeightProperty, weight);
    }
}
