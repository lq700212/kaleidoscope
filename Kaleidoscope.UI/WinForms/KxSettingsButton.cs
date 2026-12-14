// =========================================================================
// KxSettingsButton：打开设置的齿轮图标按钮（WinForms 版，V1.13.0 新增）
//
// 【干什么】
//   一个语义固定的"设置"按钮：32px 圆形图标钮（外壳、悬停柔光、按压回弹、
//   点击涟漪全部继承 KxIconButton），图标是字体齿轮字形（Segoe MDL2 Assets 的
//   E713——Windows 系统设置同款：粗环 + 8 枚宽方齿 + 中心点，16px），点击时齿轮
//   顺时针转一圈（Spin = "打开设置面板"的语义），鼠标悬停时预转一个齿距（45°）、
//   离开转回（"机械咬合"手感），与 WPF 版 KxSettingsButton 完全一致。
//
// 【为什么用字体字形（2026-12-14 宿主定稿）】
//   用户给了一张 Windows 设置齿轮的样式图，明确要求"用这个样式"：宽方齿、粗环。
//   早期版本用过 U+2699（⚙，Segoe UI Symbol），齿细、环薄，32px 壳里看着像太阳，
//   与旁边的主题切换按钮（月亮/太阳）撞形态，已废弃。
//   现在的 E713 只存在于 MDL2 私有区，不能靠字体回退（回退不到就是方框），
//   所以字体必须显式指定；字形绘制走矢量轮廓再填充
//   （GraphicsPath.AddString + FillPath），与手工矢量相比轮廓直接取自字体，
//   齿形细节同源；手工矢量在 16px 上下反而容易糊。
//   本控件按该字形沉淀：32px 壳、16px 字、Segoe MDL2 Assets，动效仍由
//   KxIconButton 统一驱动（字体绘制也走同一个 _iconAngle 旋转通道）。
//
// 【用法】
//   <code>
//   var btn = new KxSettingsButton();
//   btn.Click += (s, e) =&gt; ShowSettingsMenu();
//   // 配色由宿主主题决定（GlyphColor / HoverGlyphColor），库只给中性默认值：
//   btn.GlyphColor = AppTheme.PrimaryBlue;
//   </code>
//
// 【三条纪律（与 KxIconButton 一致）】
//   ① 动效由控件在 OnClick 里统一播放，宿主不要自己在 Click 里再挂动画；
//   ② 配色（GlyphColor / HoverGlyphColor / 柔光/描边/涟漪）由宿主按主题覆盖，
//      库不写死任何品牌色；
//   ③ WinForms 的 ToolTip 是独立组件（Control 没有 ToolTip 属性），必须由宿主
//      持有并设置——本控件只给 AccessibleName 默认值，宿主随语言切换时覆盖它。
//
// 【尺寸】
//   默认 32×32（KxIconButtonCore.SettingsButtonSide）、字号 16px；放进普通工具栏
//   觉得大，宿主可直接改 Size（字号不随壳缩放，需要时改 GlyphFontSize）。
//
// 【线程】只能 UI 线程使用（WinForms 通用约束）。
// =========================================================================

using System.Drawing;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// "打开设置"齿轮图标按钮（开箱即用，WinForms 侧）。
/// <para>外壳与全部动效继承 <see cref="KxIconButton"/>，本类只固定语义参数：
/// 图标=字体齿轮字形（<see cref="KxIconButton.GlyphText"/>，Segoe MDL2 Assets 的 E713）、
/// 点击动效=<see cref="KxIconMotion.Spin"/>、悬停预转一个齿距（45°）、
/// 壳 32px、字号 16px、无障碍名"设置"。</para>
/// <para>对应 WPF 版 <c>Kaleidoscope.UI.Views.KxSettingsButton</c>，两栈参数同源
/// （壳尺寸、字形、字体、字号全部取自 <see cref="KxIconButtonCore"/> 的常量）。</para>
/// </summary>
public class KxSettingsButton : KxIconButton
{
    /// <summary>
    /// 构造：固定齿轮字形、旋转动效、壳尺寸、字号与无障碍名。
    /// <para>配色不在这里设——宿主按自己的主题赋 <see cref="KxIconButton.GlyphColor"/> /
    /// <see cref="KxIconButton.HoverGlyphColor"/>；不设则走库内 KxThemeTokens 的 Fore/Accent。</para>
    /// </summary>
    public KxSettingsButton()
    {
        // 字形/字体/字号全部取 KxIconButtonCore 的预设常量（与 WPF 版同源），
        // 避免两栈各写一份数值后慢慢走形。
        GlyphText = KxIconButtonCore.SettingsGlyphChar;              // MDL2 E713（Windows 设置同款齿轮）
        GlyphFontFamily = KxIconButtonCore.SettingsGlyphFontFamily;   // Segoe MDL2 Assets
        GlyphFontSize = KxIconButtonCore.SettingsGlyphFontSize;       // 16px
        ClickMotion = KxIconMotion.Spin;
        GlyphRatio = KxIconButtonCore.SettingsButtonGlyphRatio;       // 绘制框 0.6（字体墨迹留呼吸空间）
        // 悬停预转一个齿距（45°）：该齿轮是 8 齿、45° 对称，转一格视觉等价。
        HoverSpinDegrees = 45f;
        Size = DefaultSize;

        // 读屏软件能念出"设置"（无文字控件的可发现性底线）。
        // WinForms 的 AccessibleName 是语言相关文案，宿主切中英文时应覆盖成对应语言。
        AccessibleName = "设置";
    }

    /// <summary>
    /// 设计器/未显式设 Size 时的默认尺寸：32×32（标题栏档）。
    /// <para>为什么覆盖而不只依赖构造函数：Visual Studio 设计器往窗体上拖控件时
    /// 读的是 <see cref="Control.DefaultSize"/>，只设构造会让设计器画成基类的 28×28，
    /// 设计期与运行期观感不一致。</para>
    /// </summary>
    protected override Size DefaultSize
    {
        get
        {
            int side = (int)KxIconButtonCore.SettingsButtonSide;
            return new Size(side, side);
        }
    }
}
