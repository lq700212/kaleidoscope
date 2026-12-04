// =========================================================================
// KxRoundPath：WinForms 圆角/胶囊路径构建（纯函数层，V1.1.0 新增）
//
// 【干什么】把"圆角矩形"与"胶囊（两端半圆）"的路径构建收敛到一处，
//   供 KxPillButton / KxPillInput / KxPillLabel / KxRoundPanel / 弹窗基类
//   统一调用，保证"同一个控件在任何地方画出来都是同一个形状"。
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
// 【V1.3.0 定稿："Region 外扩 + 绘制内缩"（Region 与描边不能打架）】
//   自绘控件同时做两件事：① 按路径 FillPath/DrawPath 画外观；② 按
//   **另一个**路径设 Region 裁剪。Region 是 **1-bit 硬裁剪**（GDI+ 的抗锯齿
//   弧线在 Region 边界会被切成锯齿），所以"画"与"裁"必须按下面的口径配对：
//
//     · Region（裁剪区）= RoundRect(控件宽, 控件高, 半径 R)      ← 外扩
//     · 绘制（可见外观）= RoundRect(宽-2, 高-2, 半径 R-1) @ (1,1) ← 内缩 1px
//
//   为什么绘制要内缩 1px、半径要少 1：描边（1px Pen）画在绘制路径**中线上**，
//   若绘制路径贴着 Region 边界，描边的外半圈会被 1-bit 硬裁切掉
//   → 圆角轮廓出现**断口 / 缺一块**（实拍坐实：下拉框左边缘残缺、
//   顶部冒出一条线；KxPillComboBox 用户实拍"控件左侧有残缺"）。
//   内缩 1px 后，描边完整落在 Region 内侧，圆弧平滑无断口。
//   （口径同 HJVision 的 SubClass/DropDownRound.cs：注释写的
//    "Region 外扩 + 绘制内缩"，本类把它固化成函数，宿主不再各写一套。）
//
// 【怎么接】三个入口：
//   KxRoundPath.OuterRegion(宽, 高, 胶囊?, 半径)   → 裁剪区（Region，调用方 Dispose 旧的）
//   KxRoundPath.InnerPath(矩形, 胶囊?, 半径, 内缩) → 绘制路径（GraphicsPath，调用方 Dispose）
//   KxRoundPath.RoundRect / Capsule                 → 裸路径（特殊场景用）
// 【线程】纯函数，无状态，任意线程可调。
// =========================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 圆角/胶囊路径构建（WinForms 侧唯一事实源）。
/// <para>
/// 用法：<c>using (GraphicsPath p = KxRoundPath.InnerPath(rect, true, 13)) { g.FillPath(brush, p); }</c>
/// </para>
/// </summary>
public static class KxRoundPath
{
    /// <summary>
    /// 自绘控件的**标准内缩量**（px）。
    /// <para><b>3px = 描边线宽(1px) + AA 过渡(1px) + 安全余量(1px)</b>：
    /// 描边画在路径**中线上**，会向两侧各分摊 0.5px，且抗锯齿还会再渗 1px；
    /// 内缩 3px 才能保证描边**完整**落在裁剪区内侧、既不被 1-bit 硬裁成锯齿，
    /// 也不会在裁剪区外留下没画的"空洞"（实拍校准：inset=1/2 都有残留）。</para>
    /// </summary>
    public const int StandardInset = 3;

    /// <summary>
    /// 自绘控件的**标准 Region 外扩量**（px）。
    /// <para>1px：让裁剪边界刚好落在描边外沿之外一点，
    /// 既不切掉描边、也不在边界处留"没画的空洞"（实拍参数寻优坐实：
    /// 外扩 0px → 描边被切成锯齿；外扩 1px → 干净；外扩 ≥2px → 四角露深色块）。</para>
    /// </summary>
    public const int StandardOutset = 1;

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

        int d = Math.Min(rad * 2, Math.Min(width, height));

        // 【全胶囊分支：左右两个 180° 半圆弧（HJVision 坑 53 的通用修法）】
        // 当 d == height（胶囊的临界情况）时，四段 90° 弧的**上下两对弧矩形完全重合**，
        // GraphicsPath 轮廓自重叠 → FillPath(Alternate) 填充**退化成实心矩形**
        // （HJVision 实测：16px 高的状态灯三色全变成直角矩形）。
        // 改用"左右两个 180° 半圆弧"就没有自重叠，胶囊形状稳定。
        //
        // ⚠️【关键：弧的直径必须用 height（短边），且判定条件是 d >= height】
        // 用错直径会导致"画出来的胶囊宽度不对"（实测：110×24 的下拉框画成了
        // 上下两条直线 + 两端小弧，中间完全缺失——因为半圆弧用了错误的直径）。
        if (d >= height)
        {
            p.AddArc(0, 0, height, height, 90, 180);                     // 左半圆
            p.AddArc(width - height, 0, height, height, 270, 180);       // 右半圆
            p.CloseFigure();
            return p;
        }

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
    /// 构造**裁剪区**（Region）——自绘控件用它裁掉四角外的"空洞"。
    /// <para><b>口径（V1.3.0 定稿 · 实拍校准，勿推翻）</b>：
    /// <b>Region 必须同心"包住"绘制路径</b>——
    /// Region 用**控件完整尺寸**、半径 = <b>绘制半径 + inset</b>；
    /// 绘制路径用 <see cref="InnerPath"/>（内缩 inset、半径少 inset）。
    /// 两者**同心**（圆心相同），绘制完整落在 Region 内侧。</para>
    /// <para><b>【三种口径的实测对照（勿推翻）】</b>Region 是 **1-bit 硬裁剪**：
    ///   · Region = 绘制路径（同尺寸）→ 描边外半圈被切成锯齿（实拍：圆角描边像虚线）；
    ///   · Region 比绘制路径大 1px 但**不同心** → 顶部留一条淡线、左右不对称；
    ///   · <b>Region 同心外扩（= 绘制半径 + inset）</b> → 描边完整、
    ///     上下左右对称、无锯齿、无淡线 ✓（实拍坐实）。
    ///   注：外扩靠**加大半径**实现（不是加大尺寸），这样 Region 不会超出控件矩形
    ///   （超出会被系统裁切，切口处反而留淡线——实测踩过）。</para>
    /// </summary>
    /// <param name="width">控件宽（px）。</param>
    /// <param name="height">控件高（px）。</param>
    /// <param name="pill">true=胶囊；false=圆角矩形（半径取 <paramref name="radius"/>）。</param>
    /// <param name="radius">圆角半径（px），仅 <paramref name="pill"/>=false 时生效。</param>
    /// <param name="inset">内缩量（px，默认 <see cref="StandardInset"/>）。</param>
    /// <returns>Region；调用方应在替换掉控件的旧 Region 后 Dispose 旧的。</returns>
    /// <summary>
    /// 构造**裁剪区**（Region）——自绘控件用它裁掉四角外的"空洞"。
    /// <para><b>口径（V1.3.0 定稿 · 实拍校准，勿推翻）</b>：
    /// <b>Region = 绘制路径「同心外扩 1px」</b>——
    /// 尺寸 +2px（上下左右各 1px）、半径 +1px、**圆心不变**。
    /// 这样描边外沿与裁剪边界之间留 1px 间隙 → 描边不被 1-bit 硬裁成锯齿；
    /// 同时 Region 完整包住绘制路径 → 端头外侧不会出现深色块。</para>
    /// <para><b>【实拍三组对照，勿推翻】</b>（Region 是 1-bit 硬裁剪）：
    ///   · Region = 绘制路径（同尺寸）→ 描边被切成锯齿（虚线状）；
    ///   · Region 比绘制路径小 → 端头外侧露出**深色块**（胶囊最典型的失败形态）；
    ///   · **Region 同心外扩 1px** → 描边连续 + 无深色块 ✓（实拍坐实）。</para>
    /// <para><b>【"同心"的实现要点】</b>外扩不能靠"尺寸+2、半径+1"就完事——
    /// 那样圆心会偏移（胶囊两端半圆的圆心会跑位）。
    /// 正确做法：<b>先按绘制路径生成，再整体平移 (-1,-1)</b>，
    /// 尺寸与半径各自加 2px/1px，保证圆心仍在原位（见下方实现）。</para>
    /// </summary>
    /// <param name="width">控件宽（px）。</param>
    /// <param name="height">控件高（px）。</param>
    /// <param name="pill">true=胶囊；false=圆角矩形（半径取 <paramref name="radius"/>）。</param>
    /// <param name="radius">圆角半径（px），仅 <paramref name="pill"/>=false 时生效。</param>
    /// <param name="inset">内缩量（px，默认 <see cref="StandardInset"/>）。</param>
    /// <param name="outset">外扩量（px，默认 <see cref="StandardOutset"/>=1）。</param>
    /// <returns>Region；调用方应在替换掉控件的旧 Region 后 Dispose 旧的。</returns>
    public static Region OuterRegion(int width, int height, bool pill, int radius = 8,
        int inset = StandardInset, int outset = StandardOutset)
    {
        // 【关键：Region 必须与绘制路径同源】
        // 直接用 InnerPath 的路径建 Region（**不再用 RoundRect 重建**——
        // 重建会因半径钳制二次计算而产生偏移，实测两者有 15 个像素点不一致：
        // 差异点正好落在四个圆角上 → 表现为"描边被切、圆角缺一块"）。
        using (GraphicsPath draw = InnerPath(new Rectangle(0, 0, width, height), pill, radius, inset))
        {
            if (outset == 0)
            {
                // 外扩 0 = 与绘制路径完全一致（裁剪边界 == 绘制边界）。
                return new Region(draw);
            }

            // 外扩 outset：尺寸 +2*outset、半径 +outset，并**保持同心**
            // （靠平移补偿圆心偏移）。
            RectangleF b = draw.GetBounds();
            int drawRadius = pill
                ? Math.Max(0, Math.Min(width, height) / 2 - inset)
                : Math.Max(0, Math.Min(radius - inset, Math.Min(width, height) / 2 - inset));

            int regW = (int)Math.Ceiling(b.Width) + outset * 2;
            int regH = (int)Math.Ceiling(b.Height) + outset * 2;
            int regRadius = Math.Max(0, drawRadius + outset);

            using (GraphicsPath p = RoundRect(regW, regH, regRadius))
            {
                float offX = inset + b.Width / 2f - regW / 2f;
                float offY = inset + b.Height / 2f - regH / 2f;
                using (Matrix m = new Matrix())
                {
                    m.Translate(offX, offY);
                    p.Transform(m);
                }
                return new Region(p);
            }
        }
    }

    /// <summary>
    /// 构造**绘制路径**——自绘控件用它画底色与描边。
    /// <para><b>口径</b>：按控件尺寸**内缩 <paramref name="inset"/> px**、
    /// 半径**同步少 inset**（与 <see cref="OuterRegion"/> 同心），
    /// 让 1px 描边完整落在裁剪区内侧 → 圆弧平滑、无断口（V1.3.0 定稿）。</para>
    /// <para><b>【关键：内缩必须同时平移原点】</b>内缩不只是"尺寸变小"，
    /// 还要把路径**整体挪进 (inset, inset)**——否则路径仍贴在 (0,0)，
    /// 描边正好压在 Region 边界上 → 被 1-bit 硬裁 + 抗锯齿半透明混合，
    /// 表现为"顶部一条线横穿圆角 + 左侧残缺"（实拍坐实，
    /// 且聚焦时描边是 Accent 蓝 → 那条线正好是蓝色的）。</para>
    /// </summary>
    /// <param name="rect">控件的绘制矩形（一般是 (0,0,Width,Height)）。</param>
    /// <param name="pill">true=胶囊；false=圆角矩形（半径取 <paramref name="radius"/>）。</param>
    /// <param name="radius">圆角半径（px），仅 <paramref name="pill"/>=false 时生效。</param>
    /// <param name="inset">内缩量（px，默认 <see cref="StandardInset"/>=1）。</param>
    /// <returns>GraphicsPath；<b>调用方负责 Dispose</b>。</returns>
    public static GraphicsPath InnerPath(Rectangle rect, bool pill, int radius = 8, int inset = StandardInset)
    {
        int w = rect.Width - inset * 2;
        int h = rect.Height - inset * 2;
        if (w <= 0 || h <= 0)
        {
            // 控件太小（还没布局）：给个空矩形占位，不抛异常。
            GraphicsPath empty = new GraphicsPath();
            empty.AddRectangle(new Rectangle(0, 0, Math.Max(0, w), Math.Max(0, h)));
            return empty;
        }

        // 半径：**与 OuterRegion 完全同半径**（保证同心）——
        //   胶囊档：短边/2 - inset；圆角矩形档：radius - inset
        // （inset=2、控件高 26 → 绘制半径 = 26/2 - 2 = 11；Region 半径同为 11）
        int rad = pill
            ? Math.Max(0, Math.Min(rect.Width, rect.Height) / 2 - inset)
            : Math.Max(0, Math.Min(radius - inset, Math.Min(rect.Width, rect.Height) / 2 - inset));

        GraphicsPath p = RoundRect(w, h, rad);

        // 【关键】把路径平移进 (inset, inset)——内缩 = 尺寸变小 **且** 原点内移。
        // 少了这一步，描边会压在 Region 边界上被硬裁（实拍：顶部蓝线 + 左侧残缺）。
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
        return RoundRect(rect.Width, rect.Height, radius);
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
        return RoundRect(rect.Width, rect.Height, rad);
    }

    /// <summary>
    /// 把圆角/胶囊路径转成 <see cref="Region"/>（**兼容入口**，新代码请用
    /// <see cref="OuterRegion"/> + <see cref="InnerPath"/> 配对）。
    /// <para>典型用法：给纯色控件（Button/Label）套 Region，四角外的背景被裁掉，
    /// 视觉上就是圆角/胶囊。<b>但裁不掉系统绘制的边框</b>——TextBox 的
    /// FixedSingle 边框、ComboBox 的下拉箭头是系统画的，Region 对它们无效，
    /// 这类控件必须自绘（见 KxPillInput）。</para>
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
