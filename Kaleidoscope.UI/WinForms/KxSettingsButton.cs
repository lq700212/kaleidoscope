// =========================================================================
// KxSettingsButton：打开设置的齿轮图标按钮（WinForms 版，V1.13.0 新增）
//
// 【干什么】
//   一个语义固定的"设置"按钮：34px 圆形图标钮（外壳、悬停柔光、按压回弹、
//   点击涟漪全部继承 KxIconButton），图标是齿轮，点击时齿轮顺时针转一圈
//   （Spin = "打开设置面板"的语义，与 WPF 版 KxSettingsButton 完全一致）。
//
// 【为什么要有它（IrisVision 主界面实拍定稿后沉淀）】
//   【设置】是每个宿主都有的按钮，但每个项目都要手抄一遍：
//     Glyph = Gear + ClickMotion = Spin + GlyphRatio = 0.6 + 34px 壳 + 无障碍名。
//   抄错一个就出现"点下去什么也没发生"（动效没设）或"图标快贴到圆边了"
//   （GlyphRatio 用了默认 0.75）——用户 2026-12 在 IrisVision V2.18.65
//   实拍反馈"太小、不醒目"之后，才把 34px + 0.6 定为标题栏档的观感。
//   本控件把这套参数固定成一个类，宿主零配置即可得到同一观感。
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
//   默认 34×34（KxIconButtonCore.SettingsButtonSide），图标占 0.6
//   （SettingsButtonGlyphRatio）。放进普通工具栏觉得大，宿主可直接改 Size，
//   图标会按 GlyphRatio 自动跟随，不需要另设任何参数。
//
// 【线程】只能 UI 线程使用（WinForms 通用约束）。
// =========================================================================

using System.Drawing;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// "打开设置"齿轮图标按钮（开箱即用，WinForms 侧）。
/// <para>外壳与全部动效继承 <see cref="KxIconButton"/>，本类只固定语义参数：
/// 图标=<see cref="KxIconGlyph.Gear"/>、点击动效=<see cref="KxIconMotion.Spin"/>、
/// 壳 34px、图标占比 0.6、无障碍名"设置"。</para>
/// <para>对应 WPF 版 <c>Kaleidoscope.UI.Views.KxSettingsButton</c>，两栈参数同源
/// （壳尺寸与图标占比都取自 <see cref="KxIconButtonCore"/>）。</para>
/// </summary>
public class KxSettingsButton : KxIconButton
{
    /// <summary>
    /// 构造：固定齿轮图标、旋转动效、壳尺寸、图标占比与无障碍名。
    /// <para>配色不在这里设——宿主按自己的主题赋 <see cref="KxIconButton.GlyphColor"/> /
    /// <see cref="KxIconButton.HoverGlyphColor"/>；不设则走库内 KxThemeTokens 的 Fore/Accent。</para>
    /// </summary>
    public KxSettingsButton()
    {
        Glyph = KxIconGlyph.Gear;
        ClickMotion = KxIconMotion.Spin;
        GlyphRatio = KxIconButtonCore.SettingsButtonGlyphRatio;
        Size = DefaultSize;

        // 读屏软件能念出"设置"（无文字控件的可发现性底线）。
        // WinForms 的 AccessibleName 是语言相关文案，宿主切中英文时应覆盖成对应语言。
        AccessibleName = "设置";
    }

    /// <summary>
    /// 设计器/未显式设 Size 时的默认尺寸：34×34（标题栏档）。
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
