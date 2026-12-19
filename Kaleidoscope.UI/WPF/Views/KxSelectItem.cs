// =========================================================================
// KxSelectItem：KxSelectBox 的默认条目容器（V2.10.9 新增）
//
// 【干什么】替代 ComboBox 默认的 ComboBoxItem 模板：
//   · 透明底 + 圆角 7 的悬停/选中背景，不再出现系统默认的蓝色高亮块与焦点虚线；
//   · 颜色不写死：RowHoverBrush / SelectedBrush / SelectedForegroundBrush 三个依赖属性
//     由 KxSelectBox.PrepareContainerForItemOverride 绑定过来（宿主只给 KxSelectBox 传色）；
//   · 触发器顺序：IsHighlighted 在前、IsSelected 在后——鼠标/键盘高亮不覆盖选中态；
//   · ContentPresenter 挂内嵌本地 Style：默认前景色绑 TemplatedParent.Foreground，
//     DataTrigger IsSelected=True 时切 SelectedForegroundBrush（模板触发器优先级压不过
//     元素上的本地 TemplateBinding，必须用 Style 触发器才能让选中项文字变色）；
//     ItemTemplate 里若显式写了 Foreground 则仍以模板为准，属预期。
//
// 【怎么用】通常不需要直接实例化：给 KxSelectBox 设 ItemsSource 后自动生成；
//   也可单独放进 ItemsControl（此时需自行给三个 Brush 属性赋值）。
// =========================================================================

using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// 下拉选择框的条目容器：圆角悬停/选中底色 + 前景色随选中态切换。
/// </summary>
public class KxSelectItem : ComboBoxItem
{
    private static readonly Brush DefaultRowHover = Freeze(new SolidColorBrush(Color.FromRgb(0xF3, 0xF5, 0xF9)));
    private static readonly Brush DefaultSelected = Freeze(new SolidColorBrush(Color.FromRgb(0xED, 0xE7, 0xFD)));
    private static readonly Brush DefaultSelectedForeground = Freeze(new SolidColorBrush(Color.FromRgb(0x5B, 0x3F, 0xD1)));

    /// <summary>鼠标悬停 / 键盘高亮时的条目底色。</summary>
    public static readonly DependencyProperty RowHoverBrushProperty = DependencyProperty.Register(
        nameof(RowHoverBrush), typeof(Brush), typeof(KxSelectItem),
        new FrameworkPropertyMetadata(DefaultRowHover));

    /// <summary>已选中条目的底色。</summary>
    public static readonly DependencyProperty SelectedBrushProperty = DependencyProperty.Register(
        nameof(SelectedBrush), typeof(Brush), typeof(KxSelectItem),
        new FrameworkPropertyMetadata(DefaultSelected));

    /// <summary>已选中条目的前景色（文字颜色）。</summary>
    public static readonly DependencyProperty SelectedForegroundBrushProperty = DependencyProperty.Register(
        nameof(SelectedForegroundBrush), typeof(Brush), typeof(KxSelectItem),
        new FrameworkPropertyMetadata(DefaultSelectedForeground));

    static KxSelectItem()
    {
        // 子类必须重设 DefaultStyleKey，否则继承 ComboBoxItem 的样式键，
        // Generic.xaml 里给 KxSelectItem 写的默认模板永远不会应用。
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(KxSelectItem),
            new FrameworkPropertyMetadata(typeof(KxSelectItem)));
    }

    public KxSelectItem()
    {
        Cursor = Cursors.Hand;
        FocusVisualStyle = null;
    }

    /// <summary>鼠标悬停 / 键盘高亮时的条目底色。</summary>
    public Brush RowHoverBrush
    {
        get => (Brush)GetValue(RowHoverBrushProperty);
        set => SetValue(RowHoverBrushProperty, value);
    }

    /// <summary>已选中条目的底色。</summary>
    public Brush SelectedBrush
    {
        get => (Brush)GetValue(SelectedBrushProperty);
        set => SetValue(SelectedBrushProperty, value);
    }

    /// <summary>已选中条目的前景色（文字颜色）。</summary>
    public Brush SelectedForegroundBrush
    {
        get => (Brush)GetValue(SelectedForegroundBrushProperty);
        set => SetValue(SelectedForegroundBrushProperty, value);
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
