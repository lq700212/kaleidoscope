using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// KxToolGroup —— 带边框的横向工具组容器【V2.5.0】。
///
/// 【干什么】
///   把一组小控件（典型是 2~5 个 <see cref="KxIconButton"/>）装进一个玻璃胶囊：
///   统一背景、1px 边框、胶囊圆角、内边距和项间距，视觉上归成"一个功能组"，
///   而不是一排散落的圆钮。
///
/// 【为什么需要它（Sinan 2026-11-30 实机反馈）】
///   顶栏"配对 / 刷新 / 主题"三个按钮原本各自散放，右侧紧挨着窗口控制按钮（— ▢ ✕），
///   用户会把它们误认成窗口按钮；三个按钮还要各自写 Margin 调间距。
///   本控件把"边框 + 胶囊 + 间距"收进一个 ItemsControl：
///   · 只用其中一个按钮 → 直接 new <see cref="KxIconButton"/>，不套组；
///   · 三个一起用 → 把它们作为子项放进 KxToolGroup，外观由宿主给 Background/BorderBrush。
///
/// 【怎么用】
///   xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
///
///   <ui:KxToolGroup Background="{DynamicResource Brush.PanelSoft}"
///                   BorderBrush="{DynamicResource Brush.Border}"
///                   BorderThickness="1" Padding="2" Spacing="1">
///       <ui:KxIconButton Icon="..." ClickMotion="Wobble"/>
///       <ui:KxIconButton Icon="..." ClickMotion="Spin" ShowMotionArc="True"/>
///       <ui:KxIconButton ClickMotion="Flip"> ... </ui:KxIconButton>
///   </ui:KxToolGroup>
///
/// 【纪律】
///   ① 组内项按横向排列，不支持换行/竖向；需要竖向请直接用 StackPanel。
///   ② 间距由 <see cref="Spacing"/> 统一管理，不要再给每个按钮写 Margin（会被本控件覆盖）。
///   ③ 背景/边框默认透明，颜色由宿主主题给（库内不写死品牌色）。
/// </summary>
public class KxToolGroup : ItemsControl
{
    /// <summary>
    /// 组内相邻项的右间距（DIP），默认 2。
    /// </summary>
    public static readonly DependencyProperty SpacingProperty = DependencyProperty.Register(
        nameof(Spacing), typeof(double), typeof(KxToolGroup),
        new PropertyMetadata(2.0, OnSpacingChanged));

    /// <summary>
    /// 控件构造：把默认样式指向 Themes/Generic.xaml。
    /// 默认模板 = KxCapsuleBorder（真胶囊）包 ItemsPresenter，项面板为横向 StackPanel。
    /// </summary>
    static KxToolGroup()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(KxToolGroup),
            new FrameworkPropertyMetadata(typeof(KxToolGroup)));
    }

    /// <summary>组内相邻项的右间距（DIP），默认 2。</summary>
    public double Spacing
    {
        get => (double)GetValue(SpacingProperty);
        set => SetValue(SpacingProperty, value);
    }

    /// <summary>
    /// 项本身就是按钮/控件时直接当容器，不再包一层 ContentPresenter。
    ///
    /// 为什么：ItemsControl 默认会给每项套 ContentPresenter（UIA 里是 ListItem），
    /// 读屏与自动化把整组识别成"列表 + 三个数据项"，按钮的 InvokePattern 被吞掉，
    /// 语义点击（含读屏回车）点不动（Sinan 2026-11-30 实测）。
    /// 直接把 KxIconButton 当容器后，UIA 树里就是三个真正的按钮。
    /// </summary>
    protected override bool IsItemItsOwnContainerOverride(object item) => item is UIElement;

    /// <summary>
    /// 用普通 Group peer 代替 ItemsControl 默认的"列表"peer。
    ///
    /// 为什么：ItemsControlAutomationPeer 会给每个项再套一层 ListItemAutomationPeer，
    /// 读屏/自动化看到的是"列表 + 三个数据项"，按钮的 InvokePattern 被这一层吞掉
    /// （Sinan 2026-11-30 实测：语义点击返回 skipped）。
    /// 换成 FrameworkElementAutomationPeer 后，子按钮按普通视觉子元素暴露，
    /// UIA 树里就是三个真正的按钮，读屏回车与自动化点击都能落到 Click。
    /// </summary>
    protected override AutomationPeer OnCreateAutomationPeer() => new KxToolGroupAutomationPeer(this);

    /// <summary>工具组的 UIA peer：控件类型声明为 Group，子项交给基类按视觉树枚举。</summary>
    private sealed class KxToolGroupAutomationPeer : FrameworkElementAutomationPeer
    {
        public KxToolGroupAutomationPeer(KxToolGroup owner) : base(owner)
        {
        }

        /// <summary>控件类型：一组按钮，而不是列表。</summary>
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

        /// <summary>类名：供自动化工具区分宿主自定义控件。</summary>
        protected override string GetClassNameCore() => nameof(KxToolGroup);
    }

    /// <summary>
    /// 生成容器时套上右间距。
    /// 容器可能是按钮自身，也可能是宿主自定义的 ContentPresenter；只改 Margin，
    /// 不影响按钮内部布局，也不要求宿主换 ItemsPanel。
    /// </summary>
    protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
    {
        base.PrepareContainerForItemOverride(element, item);

        if (element is FrameworkElement container)
            container.Margin = new Thickness(0, 0, Spacing, 0);
    }

    /// <summary>
    /// Spacing 变更：把已经生成的容器一起改掉。
    /// 尚未生成的容器会在 PrepareContainerForItemOverride 里拿到新值，无需处理。
    /// </summary>
    private static void OnSpacingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var group = (KxToolGroup)d;
        for (int i = 0; i < group.Items.Count; i++)
        {
            if (group.ItemContainerGenerator.ContainerFromIndex(i) is FrameworkElement container)
                container.Margin = new Thickness(0, 0, group.Spacing, 0);
        }
    }
}
