using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace Kaleidoscope.UI.Converters;

/// <summary>
/// OpacityBrushConverter —— 把任意 Brush 复制一份并压到指定不透明度【V2.5.0】。
///
/// 【干什么】绑定到 <c>Foreground</c> 这类"只有一个颜色、没有透明度档位"的属性，
/// 输出一个同色但更淡的画刷。典型用途：
///   · KxIconButton 的悬停柔光（默认 Foreground 的 14%）；
///   · KxNavButton 的悬停/选中底（默认 Foreground 的 10% / 16%）；
/// 这样库内不需要主题键，也能得到"淡淡一层"而不是实心色块。
///
/// 【为什么用转换器而不是直接赋值】
///   Foreground 在宿主里通常是 <c>DynamicResource</c>，主题切换时整个 Brush 会换实例；
///   转换器挂在 Binding 上，Foreground 一变就自动重算，不需要控件手动订阅主题事件。
///
/// 【怎么用】
///   &lt;Binding Path="Foreground" Converter="{StaticResource ...}"
///            ConverterParameter="0.14"/&gt;（或 XAML 里 new 一个并设 Opacity）
/// </summary>
public sealed class OpacityBrushConverter : IValueConverter
{
    /// <summary>输出画刷的不透明度（0~1），默认 1（原样复制）。</summary>
    public double Opacity { get; set; } = 1;

    /// <summary>
    /// 把源 Brush 克隆一份并设置 <see cref="Brush.Opacity"/>。
    /// 非 Brush 输入返回 null（绑定目标自然回落默认值）。
    /// </summary>
    public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is not Brush brush)
            return null;

        var clone = brush.CloneCurrentValue();
        // net472 没有 Math.Clamp，手写钳制保持双目标可编译。
        clone.Opacity = Math.Min(1, Math.Max(0, Opacity));
        if (clone.CanFreeze)
            clone.Freeze();
        return clone;
    }

    /// <summary>单向绑定，不需要回转。</summary>
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
