using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// KxPairPhoneButton —— "手机扫码配对"图标按钮（开箱即用）【V2.6.1】。
    ///
    /// 【干什么】
    ///   一个语义固定的手机配对按钮：26px 圆形图标钮（外壳与悬停/按压/涟漪动效继承
    ///   <see cref="KxIconButton"/>），图标是手机轮廓，点击时左右摇摆（"唤醒 / 呼叫"语义）。
    ///
    /// 【为什么需要它（Sinan 2026-11-30 实机反馈）】
    ///   这个按钮的几何是一段手写的手机轮廓路径（圆角机身 + Home 条），
    ///   符号字体里没有完全一致的版本（📱 是彩色 emoji、MDL2 的手机线条比例不对）。
    ///   每个项目重画一次既费时又不一致，索性连路径一起下沉。
    ///   宿主只需要给 Command：
    ///   <code>
    ///   &lt;views:KxPairPhoneButton Command="{Binding ShowPairQrCommand}"/&gt;
    ///   </code>
    ///
    /// 【动效语义】
    ///   Wobble（-14° → 12° → -7° → 0）而不是 Spin：配对是"招呼手机过来"，
    ///   摇摆比整圈旋转更像在"招手"；旋转留给刷新/重新加载语义。
    ///
    /// 【配色】
    ///   默认样式在 Themes/Generic.xaml，走库键板 Brush.Shell.*；
    ///   用自己色板的宿主覆盖 Foreground/HoverForeground 等属性即可。
    /// </summary>
    public class KxPairPhoneButton : KxIconButton
    {
        /// <summary>
        /// 手机图标（24×24 网格）：圆角机身 + 底部 Home 条。
        /// <para>与设计稿 14px 图标位逐点对齐；圆角用 A2,2 而不是 A3,3，避免小尺寸下发胖。</para>
        /// </summary>
        private const string PhoneIconPath =
            "M7,2 H17 A2,2 0 0 1 19,4 V20 A2,2 0 0 1 17,22 H7 A2,2 0 0 1 5,20 V4 A2,2 0 0 1 7,2 Z " +
            "M10.5,18.5 H13.5";

        /// <summary>
        /// 静态构造：把默认样式键指向自己的类型（理由同 <see cref="KxRefreshButton"/>，
        /// 不重设的话 Generic.xaml 里的子类默认样式永远不生效）。
        /// </summary>
        static KxPairPhoneButton()
        {
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(KxPairPhoneButton),
                new FrameworkPropertyMetadata(typeof(KxPairPhoneButton)));
        }

        /// <summary>构造：固定尺寸、图标、摇摆动效、提示与无障碍名。</summary>
        public KxPairPhoneButton()
        {
            Width = 26;
            Height = 26;
            Icon = Geometry.Parse(PhoneIconPath);
            ClickMotion = KxIconMotion.Wobble;
            ToolTip = "手机扫码配对";
            AutomationProperties.SetName(this, "手机扫码配对");
        }
    }
}
