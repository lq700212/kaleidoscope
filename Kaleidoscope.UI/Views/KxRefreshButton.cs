using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// KxRefreshButton —— "刷新当前页"图标按钮（开箱即用）【V2.6.1】。
    ///
    /// 【干什么】
    ///   一个语义固定的刷新按钮：26px 圆形图标钮（外壳与悬停/按压/涟漪动效继承
    ///   <see cref="KxIconButton"/>），图标是顺时针箭头，点击时图标干净地转一圈。
    ///
    /// 【为什么需要它（Sinan 2026-11-30 实机反馈）】
    ///   刷新是每个宿主都有的按钮，但每个项目都要手抄一遍：
    ///   24 网格路径 + ClickMotion="Spin" + ToolTip + 无障碍名。
    ///   抄错一个就出现"点下去什么也没发生"（图标没动效，用户以为没响应）。
    ///   本控件把这些固定成一个类，宿主只需要给 Command：
    ///   <code>
    ///   &lt;views:KxRefreshButton Command="{Binding RefreshCommand}"/&gt;
    ///   </code>
    ///
    /// 【刻意不扫光弧】
    ///   库的 KxIconButton 支持 ShowMotionArc（Spin 时扫一道 90° 光弧），但 Sinan
    ///   2026-11-30 两次实机反馈"光弧乱飞像图标变形"：26px 圆钮里光弧半径太小，
    ///   视觉上会和图标叠在一起。刷新按钮只保留图标自身旋转，最干净。
    ///   需要光弧的宿主可以自行实例化 KxIconButton 并开 ShowMotionArc。
    ///
    /// 【配色】
    ///   默认样式在 Themes/Generic.xaml：图标 FgDim、悬停主色、柔光 DimPriBg、
    ///   描边 PrimaryRing、涟漪 Primary（全部走库键板 Brush.Shell.*）。
    ///   宿主合并了 DefaultLight/DefaultDark 键板就自动跟随主题；
    ///   用自己色板的宿主覆盖 Foreground/HoverForeground 等属性即可。
    /// </summary>
    public class KxRefreshButton : KxIconButton
    {
        /// <summary>刷新图标（24×24 网格，顺时针开口圆 + 箭头）。</summary>
        private const string RefreshIconPath =
            "M23,4 L23,10 L17,10 M20.49,15 A9,9 0 1 1 18.36,5.64 L23,10";

        /// <summary>
        /// 静态构造：把默认样式键指向自己的类型。
        /// <para>
        /// 【为什么必须写】WPF 的 DefaultStyleKey 是"按类型查隐式样式"。父类
        /// KxIconButton 在静态构造里把它固定成了 typeof(KxIconButton)，子类会继承
        /// 这个键——于是 Generic.xaml 里给 KxRefreshButton 写的默认样式永远不会被
        /// 应用（表现为"设了 Foreground 没生效、按钮是黑图标"）。每个下沉子类都要
        /// 重新 OverrideMetadata 一次，这是 WPF 自定义控件继承链的固定套路。
        /// </para>
        /// </summary>
        static KxRefreshButton()
        {
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(KxRefreshButton),
                new FrameworkPropertyMetadata(typeof(KxRefreshButton)));
        }

        /// <summary>构造：固定尺寸、图标、旋转动效、提示与无障碍名。</summary>
        public KxRefreshButton()
        {
            Width = 26;
            Height = 26;
            Icon = Geometry.Parse(RefreshIconPath);
            ClickMotion = KxIconMotion.Spin;
            ToolTip = "刷新";
            AutomationProperties.SetName(this, "刷新");
        }
    }
}
