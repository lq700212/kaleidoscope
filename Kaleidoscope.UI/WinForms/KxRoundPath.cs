// =========================================================================
// KxRoundPath：WinForms 圆角/胶囊路径构建（纯函数层，V1.1.0 新增）
//
// 【干什么】把"圆角矩形"与"胶囊（两端半圆）"的路径构建收敛到一处，
//   供 KxPillButton / KxPillInput / KxPillLabel / KxPillPanel / KxPillDisplay /
//   KxPillComboBox / KxDropList / 弹窗基类统一调用，
//   保证"同一个控件在任何地方画出来都是同一个形状"。
//
// 【为什么需要它（三个坑，都是实测出来的）】
//   ① WPF 与 WinForms 的圆角钳制口径不同：WPF 的 Border.CornerRadius 是
//      "横向/纵向各自钳到 宽/2、高/2"，照抄设计稿的 99 会把宽按钮画成椭圆
//      急收弧（HJVision/AIris/Sinan 三家宿主各返工一次）。WinForms 侧
//      我们自己画路径，就直接按"半径 = min(宽,高)/2"一次算准，天然是胶囊。
//   ② Region 裁剪只能裁"控件自身的绘制区域"，裁不掉系统绘制的边框：
//      TextBox 的 FixedSingle 边框、ComboBox 的下拉箭头都是系统画的，
//      Region 对它们无效（PoC 实测：箭头仍是直角）。所以输入框必须自绘。
//   ③ d = rad*2 必须钳到 min(宽,高)：若 d 恰好等于高（四段 90° 弧），
//      底弧的 y 会算到 -1，GraphicsPath 对重叠路径会退化（HJVision 原版
//      踩过，注释里明确写了"旧 Bottom-d-1 写法在 d==高时退化"）。
//
// 【V1.3.0 定稿：Region 与绘制路径必须完全一致（离屏像素对照定案，勿推翻）】
//   自绘控件同时做两件事：① 按路径 FillPath 画外观；② 按**同一个**路径设
//   Region 裁剪。两者若有任何偏差，1-bit 硬裁就会把描边切成锯齿：
//     · Region 半径比绘制大/小 → 端头错位（实拍：序列号框只剩上半圆）；
//     · Region 尺寸比绘制大（外扩）→ 超出控件矩形被系统裁切 → 切口留淡边
//       （实拍：MES 地址框右侧圆弧断开）；
//     · Region 尺寸比绘制小（内缩）→ 描边被切、端头外露深色块。
//   ⇒ **Region = 绘制路径（同尺寸、同半径、同圆心）**。
//   描边的完整性改由**把描边画在路径内侧**保证（见 <see cref="StrokedPath"/>），
//   而不是靠"Region 比绘制大一点"——后者必然与 Region/绘制一致性冲突。
//
// 【V1.3.0 关键修正：胶囊分支判定不能是 "d >= height"】
//   旧判定是**脆弱**的：绘制路径与 Region 的尺寸差 1~2px 时，
//   一个走半圆分支、另一个走四段弧分支 → **形状不同 → 端头错位**。
//   正解：判定条件改成"半径是否已钳到短边一半"（与尺寸无关）→ 两者永远同形状。
//
// 【怎么接】四个入口：
//   KxRoundPath.OuterRegion(宽, 高, 胶囊?, 半径)      → 裁剪区（Region，调用方 Dispose 旧的）
//   KxRoundPath.InnerPath(矩形, 胶囊?, 半径)           → 绘制路径（GraphicsPath，调用方 Dispose）
//   KxRoundPath.StrokedPath(宽, 高, 胶囊?, 半径, 宽) → 描边环带（路径内侧画描边）
//   KxRoundPath.RoundRect / CapsulePath / RoundRectPath → 裸路径（特殊场景用）
// 【线程】纯函数，无状态，任意线程可调。
// =========================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 圆角/胶囊路径构建（WinForms 侧唯一事实源）。
/// <para>
/// 用法：<c>using (GraphicsPath p = KxRoundPath.InnerPath(rect, true)) { g.FillPath(brush, p); }</c>
/// </para>
/// </summary>
public static class KxRoundPath
{
    /// <summary>
    /// 自绘控件的**标准内缩量**（px）。
    /// <para>当前实现里 Region 与绘制**完全一致**（不内缩尺寸），
    /// 该参数保留仅为兼容旧调用；新代码直接用默认即可。</para>
    /// </summary>
    public const int StandardInset = 0;

    /// <summary>
    /// 圆角矩形路径。
    /// </summary>
    /// <param name="width">控件宽（px）。</param>
    /// <param name="height">控件高（px）。</param>
    /// <param name="radius">圆角半径（px）。传 0 或负数 → 退化为直角矩形。</param>
    /// <returns>
    /// 供 FillPath/DrawPath 用的路径；<b>调用方负责 Dispose</b>。
    /// 宽或高为 0 时返回一个空的矩形路径（不抛异常，控件可能被隐藏/折叠）。
    /// </returns>
    public static GraphicsPath RoundRect(int width, int height, int radius)
    {
        GraphicsPath p = new GraphicsPath();

        if (width <= 0 || height <= 0)
        {
            // 控件未布局/被隐藏：给一个空矩形占位，避免调用方在 AddArc 时抛异常。
            p.AddRectangle(new Rectangle(0, 0, Math.Max(0, width), Math.Max(0, height)));
            return p;
        }

        // 半径钳制：不能超过短边的一半（超过就是"椭圆"，不是圆角矩形）。
        int rad = Math.Max(0, Math.Min(radius, Math.Min(width, height) / 2));
        if (rad <= 0)
        {
            p.AddRectangle(new Rectangle(0, 0, width, height));
            return p;
        }

        // 【胶囊分支判定：半径 == 短边一半（与尺寸无关）】
        // 判定"是否已钳到短边一半"而不是"d >= height"——
        // 后者在绘制与 Region 尺寸差 1~2px 时会让两者走**不同分支** →
        // 形状不同 → 端头错位（实拍：序列号框只剩上半圆）。
        // 胶囊分支用左右两个 180° 半圆弧，免疫"四段 90° 弧在 d==高 时
        // 上下弧矩形重合 → FillPath 退化成实心矩形"的坑（HJVision 坑 53）。
        if (rad >= Math.Min(width, height) / 2)
        {
            int diam = Math.Min(width, height);          // 半圆直径 = 短边
            p.AddArc(0, 0, diam, diam, 90, 180);                    // 左半圆
            p.AddArc(width - diam, 0, diam, diam, 270, 180);        // 右半圆
            p.CloseFigure();
            return p;
        }

        int d = Math.Min(rad * 2, Math.Min(width, height));
        p.AddArc(0, 0, d, d, 180, 90);                        // 左上
        p.AddArc(width - d, 0, d, d, 270, 90);                // 右上
        p.AddArc(width - d, height - d, d, d, 0, 90);         // 右下
        p.AddArc(0, height - d, d, d, 90, 90);                // 左下
        p.CloseFigure();
        return p;
    }

    /// <summary>
    /// 胶囊路径（两端半圆）：半径恒 = min(宽,高)/2。
    /// <para>
    /// 与 WPF 侧 <c>KxCapsuleBorder</c> 语义一致（按短边一半取半径），
    /// 两栈画出来的形状相同，宿主换栈不用重新调视觉。
    /// </para>
    /// </summary>
    /// <param name="width">控件宽（px）。</param>
    /// <param name="height">控件高（px）。</param>
    /// <returns>供 FillPath/DrawPath 用的路径；<b>调用方负责 Dispose</b>。</returns>
    public static GraphicsPath Capsule(int width, int height)
    {
        return RoundRect(width, height, Math.Min(width, height) / 2);
    }

    /// <summary>
    /// 圆角矩形路径（**矩形入参版**，与 HJVision 的 <c>AppTheme.RoundRectPath</c> 同口径）。
    /// <para>HJVision 侧的历史调用方全部传 <c>new Rectangle(0, 0, W-1, H-1)</c>
    /// （1px 边框才画得全），本入口保持该语义 → 两边共用同一份实现、
    /// 不会再出现"两个工程各写一套、形状慢慢漂移"的问题。</para>
    /// </summary>
    /// <param name="rect">目标矩形。</param>
    /// <param name="radius">圆角半径（px）；内部钳到 min(宽,高)/2。</param>
    /// <returns>GraphicsPath；<b>调用方负责 Dispose</b>。</returns>
    public static GraphicsPath RoundRectPath(Rectangle rect, int radius)
    {
        GraphicsPath p = RoundRect(rect.Width, rect.Height, radius);
        // 【V1.8.4 修复：矩形位置语义】RoundRect(w,h) 从 (0,0) 起笔，而本入口收的是
        // "目标矩形"——必须把路径平移到 rect.Left/Top。否则调用方传非零坐标时
        // （例：图标字形按胶囊中心算的小方块、单元格右缘的状态徽标），图形会被
        // 画到控件左上角，与文字/其它元素彻底错位。与 HJVision 原版
        // AppTheme.RoundRectPath（AddArc 用 r.Left/Top）语义对齐。
        TranslateTo(p, rect);
        return p;
    }

    /// <summary>
    /// 把"从 (0,0) 起笔"的路径平移到目标矩形的 Left/Top（V1.8.4 新增）。
    /// <para>矩形本来就在原点时直接返回（无额外开销）；路径为 null 时静默忽略。</para>
    /// </summary>
    private static void TranslateTo(GraphicsPath path, Rectangle rect)
    {
        if (path == null || (rect.X == 0 && rect.Y == 0)) return;
        using (Matrix m = new Matrix())
        {
            m.Translate(rect.X, rect.Y);
            path.Transform(m);
        }
    }

    /// <summary>
    /// 胶囊路径（**矩形入参版 + 半径上限**，与 HJVision 的
    /// <c>AppTheme.CapsulePath</c> 同口径）。
    /// <para><b>maxRad 语义</b>：&gt;0 = 半径上限（按钮类 hover 底沿用 8px 圆角语言）；
    /// ≤0 = 无上限（半径 = 高度一半，全胶囊；HJVision 的状态块/徽标走这档）。
    /// 半径上限与"全胶囊"两种形态**共用同一段实现**，故不存在
    /// "四段 90° 弧在 d==高 时自重叠退化成实心矩形"的坑（HJVision 坑 53）。</para>
    /// </summary>
    /// <param name="rect">目标矩形。</param>
    /// <param name="maxRad">半径上限（px）；≤0 = 无上限全胶囊。</param>
    /// <returns>GraphicsPath；<b>调用方负责 Dispose</b>。</returns>
    public static GraphicsPath CapsulePath(Rectangle rect, int maxRad)
    {
        int rad = maxRad > 0 ? Math.Min(rect.Height / 2, maxRad) : rect.Height / 2;
        if (rad <= 0 || rect.Width <= 0)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddRectangle(rect);
            return p;
        }
        GraphicsPath path = RoundRect(rect.Width, rect.Height, rad);
        TranslateTo(path, rect);   // V1.8.4：尊重矩形位置（同 RoundRectPath）
        return path;
    }

    /// <summary>
    /// 构造**裁剪区**（Region）——自绘控件用它裁掉四角外的"空洞"。
    /// <para><b>口径（V1.3.0 定稿 · 离屏像素对照定案，勿推翻）</b>：
    /// <b>Region 与绘制路径完全一致</b>（同尺寸、同半径、同圆心）。
    /// 离屏渲染四组对照（V1 半径差1 / V2 半圆分支 / V3 完全一致 / V4 尺寸内缩）实测：
    /// 只有 V3 的端头是**完整半圆、无锯齿、无残缺**；其余三组描边都被
    /// 1-bit 硬裁成断续的"虚线"。</para>
    /// <para><b>【描边完整性的保证】</b>：既然 Region 不能大于绘制路径，
    /// 描边就**不能画在路径中线上**——改为把描边**画在路径内侧**
    /// （见 <see cref="StrokedPath"/>：用"外路径 - 内路径"的环带填充，
    /// 整条描边都在路径内侧、绝不会被 Region 切到）。</para>
    /// </summary>
    /// <param name="width">控件宽（px）。</param>
    /// <param name="height">控件高（px）。</param>
    /// <param name="pill">true=胶囊；false=圆角矩形（半径取 <paramref name="radius"/>）。</param>
    /// <param name="radius">圆角半径（px），仅 <paramref name="pill"/>=false 时生效。</param>
    /// <param name="inset">保留参数（兼容旧调用）；当前实现**不使用**（Region 与绘制完全一致）。</param>
    /// <returns>Region；调用方应在替换掉控件的旧 Region 后 Dispose 旧的。</returns>
    public static Region OuterRegion(int width, int height, bool pill, int radius = 8,
        int inset = StandardInset)
    {
        // Region 半径与绘制路径**完全一致**（InnerPath 用同一公式）。
        int regRadius = pill
            ? Math.Min(width, height) / 2
            : Math.Max(0, Math.Min(radius, Math.Min(width, height) / 2));

        using (GraphicsPath p = RoundRect(width, height, regRadius))
        {
            // Region 构造时按路径快照，path Dispose 不影响已建 Region。
            return new Region(p);
        }
    }

    /// <summary>
    /// 构造**绘制路径**——自绘控件用它画底色与描边。
    /// <para><b>口径</b>：与 <see cref="OuterRegion"/> **完全一致**（同尺寸同半径同圆心），
    /// 保证裁剪边界 == 绘制边界 → 描边不会被 1-bit 硬裁出断口。</para>
    /// </summary>
    /// <param name="rect">控件的绘制矩形（一般是 (0,0,Width,Height)）。</param>
    /// <param name="pill">true=胶囊；false=圆角矩形（半径取 <paramref name="radius"/>）。</param>
    /// <param name="radius">圆角半径（px），仅 <paramref name="pill"/>=false 时生效。</param>
    /// <param name="inset">保留参数（兼容旧调用）；当前实现**不使用**。</param>
    /// <returns>GraphicsPath；<b>调用方负责 Dispose</b>。</returns>
    public static GraphicsPath InnerPath(Rectangle rect, bool pill, int radius = 8,
        int inset = StandardInset)
    {
        int w = rect.Width;
        int h = rect.Height;
        if (w <= 0 || h <= 0)
        {
            GraphicsPath empty = new GraphicsPath();
            empty.AddRectangle(new Rectangle(rect.X, rect.Y, Math.Max(0, w), Math.Max(0, h)));
            return empty;
        }
        // 半径与 OuterRegion 严格一致。
        int rad = pill
            ? Math.Min(w, h) / 2
            : Math.Max(0, Math.Min(radius, Math.Min(w, h) / 2));
        GraphicsPath path = RoundRect(w, h, rad);
        TranslateTo(path, rect);   // V1.8.4：尊重矩形位置（同 RoundRectPath）
        return path;
    }

    /// <summary>
    /// 生成"描边环带"路径（外路径减内路径）——用于**在路径内侧**画描边。
    /// <para><b>为什么需要它</b>：Region 与绘制路径必须完全一致（见
    /// <see cref="OuterRegion"/>），而 1px 的 <c>Pen</c> 描边画在路径**中线上**、
    /// 会有一半落在 Region 外 → 被硬裁 → 圆角处断口。改用环带填充，
    /// 整条描边都在路径内侧、绝不会被裁到 ✓。</para>
    /// </summary>
    /// <param name="width">控件宽（px）。</param>
    /// <param name="height">控件高（px）。</param>
    /// <param name="pill">true=胶囊；false=圆角矩形。</param>
    /// <param name="radius">圆角半径（px），仅 <paramref name="pill"/>=false 时生效。</param>
    /// <param name="strokeWidth">描边宽度（px，默认 1）。</param>
    /// <returns>可直接 FillPath 的环带路径；<b>调用方负责 Dispose</b>。</returns>
    /// <summary>
    /// 生成"描边路径"——在**内缩 1px** 的路径上画描边，整条描边都落在路径内侧，
    /// 绝不会被 Region 硬裁出断口。
    /// <para><b>为什么这么绕（实测踩坑记录）</b>：
    ///   · Region 与绘制路径必须**完全一致**（同尺寸同半径），否则描边被切成锯齿；
    ///   · 1px 的 <c>Pen</c> 画在路径**中线上**，会有一半落在 Region 外 → 被切；
    ///   · 用"外路径 - 内路径"的环带（Region 差集）虽几何正确，但
    ///     <c>GraphicsPath.AddPath + FillMode.Alternate</c> 的掏空效果
    ///     **依赖路径绕向**，胶囊路径与圆角矩形路径绕向不同 → 环带可能整个为空
    ///     （实测：环带全黑、描边完全不可见 → 控件看起来"缺一块"）。
    ///   ⇒ 最终采用**最朴素可靠**的方案：把描边画在**内缩 1px 的路径**上
    ///     （描边中线在内缩路径上 → 描边外沿距离 Region 边界还有 0.5px 余量）。</para>
    /// </summary>
    /// <param name="width">控件宽（px）。</param>
    /// <param name="height">控件高（px）。</param>
    /// <param name="pill">true=胶囊；false=圆角矩形。</param>
    /// <param name="radius">圆角半径（px），仅 <paramref name="pill"/>=false 时生效。</param>
    /// <param name="inset">描边路径的内缩量（px，默认 1）。</param>
    /// <returns>可在其上直接 DrawPath 的路径；<b>调用方负责 Dispose</b>。</returns>
    public static GraphicsPath StrokePath(int width, int height, bool pill, int radius = 8,
        int inset = 1)
    {
        int w = Math.Max(1, width - inset * 2);
        int h = Math.Max(1, height - inset * 2);
        int r = pill
            ? Math.Min(w, h) / 2
            : Math.Max(0, Math.Min(radius - inset, Math.Min(w, h) / 2));
        GraphicsPath p = RoundRect(w, h, r);
        if (inset != 0)
        {
            using (Matrix m = new Matrix())
            {
                m.Translate(inset, inset);
                p.Transform(m);
            }
        }
        return p;
    }

    /// <summary>
    /// 把圆角/胶囊路径转成 <see cref="Region"/>（**兼容入口**，新代码请用
    /// <see cref="OuterRegion"/> + <see cref="InnerPath"/> 配对）。
    /// <para>典型用法：给纯色控件（Button/Label）套 Region，四角外的背景被裁掉，
    /// 视觉上就是圆角/胶囊。<b>但裁不掉系统绘制的边框</b>——TextBox 的
    /// FixedSingle 边框、ComboBox 的下拉箭头是系统画的，Region 对它们无效，
    /// 这类控件必须自绘（见 KxPillInput）。</para>
    /// <para><b>⚠️ 纯色控件用 Region 裁出来的"圆角"是假圆角</b>：系统按矩形画底色，
    /// Region 只是把四角"切掉"→ 边缘是直线 + 一小段圆弧（实拍：徽标端头成"鼓包"）。
    /// 要真圆角请用库内自绘控件（KxPillLabel / KxPillButton / KxPillPanel）。</para>
    /// </summary>
    /// <param name="width">控件宽（px）。</param>
    /// <param name="height">控件高（px）。</param>
    /// <param name="pill">true=胶囊；false=圆角矩形（半径取 <paramref name="radius"/>）。</param>
    /// <param name="radius">圆角半径（px），仅 <paramref name="pill"/>=false 时生效。</param>
    /// <returns>Region；调用方应在替换掉控件的旧 Region 后 Dispose 旧的。</returns>
    public static Region ToRegion(int width, int height, bool pill, int radius = 8)
    {
        return OuterRegion(width, height, pill, radius);
    }
}
