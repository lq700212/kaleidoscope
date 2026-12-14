using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// KxSettingsButton —— "打开设置"齿轮图标按钮（开箱即用）【V2.10.0】。
    ///
    /// 【干什么】
    ///   一个语义固定的设置按钮：32px 圆形图标钮（外壳与悬停/按压/涟漪动效继承
    ///   <see cref="KxIconButton"/>），图标是**字体齿轮字形**（Segoe MDL2 Assets 的
    ///   E713，Windows 系统设置同款：粗环 + 8 枚宽方齿 + 中心点，16px），点击时
    ///   齿轮顺时针转一圈（<see cref="KxIconMotion.Spin"/> = "打开设置面板"的语义），
    ///   鼠标悬停时齿轮预转一个齿距（45°）、离开转回（"机械咬合"手感，V1.14.1 新增）。
    ///
    /// 【为什么用字体字形而不是矢量路径（2026-12-14 宿主定稿）】
    ///   26~34px 的小图标里，手工矢量齿轮的齿形/环厚很难做得自然；用户给了一张
    ///   Windows 设置齿轮的样式图，明确要求"用这个样式"——即 MDL2 的 E713 字形
    ///   （宽方齿、粗环），此前用 U+2699（Segoe UI Symbol）的齿太细、环太薄，
    ///   小尺寸下像太阳。本控件按该字形沉淀：32px 壳、16px 字、Segoe MDL2 Assets
    ///   （显式指定，私有区码位不能靠字体回退）。
    ///   早先"字体没法绕中心旋转"的结论只适用于与线性图标族混用；本控件走 Content
    ///   模式，TextBlock 就在模板的 PART_Glyph 层内，旋转由同一套动效引擎驱动。
    ///
    /// 【与 WinForms 版同源】
    ///   壳尺寸、字形码位、字体与字号全部取 <see cref="KxIconButtonCore"/> 的预设常量
    ///   （与 WinForms 侧链接同一份源文件），宿主换栈后观感不漂移。
    ///   WinForms 对等物 = <c>Kaleidoscope.UI.WinForms.KxSettingsButton</c>。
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
        /// <summary>齿轮字形（MDL2 E713，两栈共享常量）。</summary>
        private const string GearGlyph = KxIconButtonCore.SettingsGlyphChar;

        /// <summary>
        /// 字形字体：Segoe MDL2 Assets（Win10+ 自带图标字，E713 = Windows 系统设置同款齿轮）。
        /// 显式指定而不靠宿主字体回退——私有区码位回退不到就显示方框。
        /// </summary>
        private const string GearFontFamily = KxIconButtonCore.SettingsGlyphFontFamily;

        /// <summary>
        /// 齿轮字号（DIP，16）：MDL2 字形墨迹约为字号的 0.87（约 14px 齿轮），
        /// 在 32px 壳里与旧版顶栏观感一致，齿宽、环厚，正是用户指定样式。
        /// </summary>
        private const double GearFontSize = KxIconButtonCore.SettingsGlyphFontSize;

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
        /// 构造：固定壳尺寸、字体字形、旋转动效与无障碍名。
        /// <para>壳尺寸取 <see cref="KxIconButtonCore.SettingsButtonSide"/>（32px），
        /// 与 WinForms 版 <c>KxSettingsButton</c> 同值。</para>
        /// </summary>
        public KxSettingsButton()
        {
            Width = KxIconButtonCore.SettingsButtonSide;
            Height = KxIconButtonCore.SettingsButtonSide;

            // 字体字形走模板的 Content 模式：TextBlock 在 PART_Glyph 层里，
            // 点击转圈/悬停预转/悬停放大全部由同一套动效引擎驱动。
            // 不设 Foreground：TextBlock 的 Foreground 是继承属性，会跟随控件
            // Foreground（宿主主题与悬停/菜单展开触发器改按钮前景，字形自动变色）。
            Content = new TextBlock
            {
                Text = GearGlyph,
                FontFamily = new FontFamily(GearFontFamily),
                FontSize = GearFontSize
            };

            // 图标框与壳同宽：Content 模式需要完整壳宽做布局与旋转中心，
            // 字号已由 TextBlock.FontSize 控制，不再经过"图标占比"换算。
            IconSize = KxIconButtonCore.SettingsButtonSide;

            ClickMotion = KxIconMotion.Spin;
            // 悬停预转一个齿距（45°）：该齿轮是 8 齿、45° 对称，转一格视觉等价。
            HoverSpinDegrees = 45.0;
            ToolTip = "设置";
            AutomationProperties.SetName(this, "设置");
        }
    }
}
