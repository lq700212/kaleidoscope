using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// KxSettingsButton —— "打开设置"齿轮图标按钮（开箱即用）【V2.10.0】。
    ///
    /// 【干什么】
    ///   一个语义固定的设置按钮：34px 圆形图标钮（外壳与悬停/按压/涟漪动效继承
    ///   <see cref="KxIconButton"/>），图标是齿轮，点击时齿轮顺时针转一圈
    ///   （<see cref="KxIconMotion.Spin"/> = "打开设置面板"的语义）。
    ///
    /// 【为什么需要它（IrisVision 主界面实拍定稿后沉淀）】
    ///   【设置】是每个宿主都有的按钮，但每个项目都要手抄一遍：
    ///   24 网格齿轮路径 + ClickMotion="Spin" + 34px 壳 + 图标占比 0.6 + 无障碍名。
    ///   抄错一个就出现"点下去什么也没发生"（动效没设）或"图标快贴到圆边了"
    ///   （图标用了默认尺寸）。IrisVision V2.18.65 实拍反馈"太小、不醒目"之后，
    ///   把 34px 壳 + 0.6 占比定为标题栏档的观感，本控件原样沉淀该口径。
    ///
    /// 【与 WinForms 版同源】
    ///   壳尺寸、图标占比、齿轮几何数值全部来自 <see cref="KxIconButtonCore"/> 与
    ///   <see cref="KxIconGeometry"/>（与 WinForms 侧链接同一份源文件），
    ///   宿主换栈后观感不漂移。WinForms 对等物 = <c>Kaleidoscope.UI.WinForms.KxSettingsButton</c>。
    ///
    /// 【用法】
    ///   <code>
    ///   &lt;views:KxSettingsButton Click="OnSettingsClick"/&gt;
    ///   </code>
    ///   配色由宿主主题决定（<see cref="KxIconButton.Foreground"/> /
    ///   <see cref="KxIconButton.HoverForeground"/> 等），库只给中性默认值。
    ///
    /// 【刻意不扫光弧】
    ///   与 <see cref="KxRefreshButton"/> 同一口径：<see cref="KxIconButton.ShowMotionArc"/>
    ///   保持默认 false——光弧半径小于图标时会和齿轮齿叠在一起，看着像图标变形。
    ///   需要光弧的宿主可自行实例化 <see cref="KxIconButton"/> 并打开它。
    ///
    /// 【配色】
    ///   默认样式在 Themes/Generic.xaml：图标 FgDim、悬停主色、柔光 DimPriBg、
    ///   描边 PrimaryRing、涟漪 Primary（全部走库键板 Brush.Shell.*）。
    ///   宿主合并了 DefaultLight/DefaultDark 键板就自动跟随主题；
    ///   用自己色板的宿主覆盖 Foreground/HoverForeground 等属性即可。
    /// </summary>
    public class KxSettingsButton : KxIconButton
    {
        /// <summary>
        /// 齿轮图标（24×24 网格矢量路径）。
        /// <para>由跨栈的 <see cref="KxIconGeometry.BuildGearPath"/> 生成——与 WinForms
        /// <c>KxIconGlyph.Gear</c> 读同一份半径/齿数常量，两栈形状一致。</para>
        /// <para>静态只读 + <c>Freeze()</c>：Geometry 是不可变 Freezable，冻结后可以安全地
        /// 被同类型所有实例共享（WPF 会把它标记为"可跨线程/跨模板复用"，不再逐实例复制），
        /// 比每个按钮各 Parse 一次省内存，也不会被某处误改。</para>
        /// </summary>
        private static readonly Geometry GearIcon = CreateGearIcon();

        /// <summary>
        /// 静态构造：把默认样式键指向自己的类型。
        /// <para>
        /// 【为什么必须写】WPF 的 DefaultStyleKey 是"按类型查隐式样式"。父类
        /// KxIconButton 在静态构造里把它固定成了 typeof(KxIconButton)，子类会继承
        /// 这个键——于是 Generic.xaml 里给 KxSettingsButton 写的默认样式永远不会被
        /// 应用（表现为"设了 Foreground 没生效、按钮是黑图标"）。每个下沉子类都要
        /// 重新 OverrideMetadata 一次，这是 WPF 自定义控件继承链的固定套路。
        /// </para>
        /// </summary>
        static KxSettingsButton()
        {
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(KxSettingsButton),
                new FrameworkPropertyMetadata(typeof(KxSettingsButton)));
        }

        /// <summary>
        /// 构造：固定壳尺寸、图标、旋转动效、图标显示尺寸、提示与无障碍名。
        /// <para>尺寸与图标占比取 <see cref="KxIconButtonCore"/> 的预设常量，
        /// 与 WinForms 版 <c>KxSettingsButton</c> 同值（34px 壳 → 20.4px 图标）。</para>
        /// </summary>
        public KxSettingsButton()
        {
            Width = KxIconButtonCore.SettingsButtonSide;
            Height = KxIconButtonCore.SettingsButtonSide;
            Icon = GearIcon;
            // 取整到 0.1：预设常量是 float，直接赋给 double 会带 20.4000015… 的浮点尾数
            // （WPF 的 IconSize 是 double），UI 探针/设计器里显示一串尾数既难看也不好断言。
            IconSize = Math.Round((double)KxIconButtonCore.SettingsButtonIconSize, 1);
            ClickMotion = KxIconMotion.Spin;
            ToolTip = "设置";
            AutomationProperties.SetName(this, "设置");
        }

        /// <summary>
        /// 创建并冻结齿轮几何。
        /// <para><b>坐标口径</b>：24×24 网格、只描边不填充，StrokeThickness 由模板决定（2.2），
        /// 与 WinForms 侧 2.0 基准描边的视觉重量对齐——两栈的"形状坐标"同源，"线宽"各按
        /// 自身渲染器的最佳观感微调，这是 V2.6.1 图标族就定下的分工。</para>
        /// </summary>
        private static Geometry CreateGearIcon()
        {
            Geometry geometry = Geometry.Parse(KxIconGeometry.BuildGearPath());
            geometry.Freeze();
            return geometry;
        }
    }
}
