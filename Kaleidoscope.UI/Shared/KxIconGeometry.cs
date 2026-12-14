// =========================================================================
// KxIconGeometry：跨栈图标几何的唯一事实来源（V1.14.0 / V2.10.0 新增）
//
// 【为什么要有它】
//   同一个"齿轮"图标，WinForms 侧用 GDI+ 的 GraphicsPath（AddEllipse/AddLine），
//   WPF 侧用 Geometry.Parse 解析矢量 path 字符串——两套绘制 API 无法共享同一份
//   "代码"，但可以共享同一份"几何参数"。过去这类图标靠"两边各写一遍数值"，
//   改一处忘另一处就会慢慢走形（例如一边 8 齿、另一边 6 齿）。
//
//   本文件给出 24 网格坐标系下的图标几何参数与矢量 path 生成：
//     · WinForms：KxIconGlyph.Build(Gear) 读本文件的半径/齿数常量构建 GraphicsPath；
//     · WPF：KxSettingsButton 构造里 Geometry.Parse(KxIconGeometry.BuildGearPath())。
//   两端数值同源，形状口径唯一。
//
// 【两条纪律（改本文件先读）】
//   ① 不许引用任何 UI 框架（与 KxIconButtonCore 同一策略）：不 using System.Drawing /
//      System.Windows / System.Windows.Forms。一旦引了，另一栈就编译不过。只输出数值与纯文本。
//   ② 改图标形状只改这里，不要在两端控件里各写一份数值——那正是本文件要消灭的问题。
//
// 【线程】只读常量 + 纯函数，任意线程可调用。
// =========================================================================

using System;
using System.Globalization;
using System.Text;

namespace Kaleidoscope.UI;

/// <summary>
/// 跨栈图标几何参数（24 网格坐标系）与矢量 path 生成。
/// <para>WinForms 与 WPF 两侧的图标绘制都从这里取数值，保证同一图标在两栈形状一致。</para>
/// </summary>
public static class KxIconGeometry
{
    // =====================================================================
    // 1. 网格基准
    // =====================================================================

    /// <summary>图标网格边长（两栈统一 24×24，描边 2.0 圆头）。</summary>
    public const float GridSize = 24f;

    /// <summary>网格中心坐标（12,12）：所有图标以它为几何中心。</summary>
    public const float Center = 12f;

    // =====================================================================
    // 2. 齿轮（设置按钮的图标）
    //
    //    形状构成 = 外圈圆 + 中心轴圆 + 8 枚径向短齿。
    //    齿不是"多边形齿"，而是从外圈外侧伸出的一小段直线——靠 2px 圆头描边
    //    的视觉重量形成齿轮轮廓。这是小尺寸（20px 上下）下最清晰的画法：
    //    多边形齿在 20px 里会糊成一圈实体圆。
    // =====================================================================

    /// <summary>齿轮外圈半径（8.4：24 网格里左右各留 3.6）。</summary>
    public const float GearOuterRadius = 8.4f;

    /// <summary>齿轮中心轴半径（3.0）：中间的"轴孔"，与外圈之间是齿轮盘面。</summary>
    public const float GearHubRadius = 3f;

    /// <summary>齿轮齿数（8 枚，每 45° 一枚）。</summary>
    public const int GearToothCount = 8;

    /// <summary>齿根半径（8.6）：略大于外圈半径，让齿从圈外长出来。</summary>
    public const float GearToothInnerRadius = 8.6f;

    /// <summary>齿尖半径（10.9）：24 网格边缘留 1.1，避免圆头描边被视窗裁掉。</summary>
    public const float GearToothOuterRadius = 10.9f;

    // =====================================================================
    // 3. 矢量 path 生成（WPF Geometry.Parse 用）
    // =====================================================================

    /// <summary>
    /// 构建齿轮的矢量 path 字符串（24×24 网格），供 WPF <c>Geometry.Parse</c> 使用。
    /// <para>形状 = 外圈 + 中心轴 + 8 枚径向短齿，与 WinForms <c>KxIconGlyph.Gear</c> 同参。</para>
    /// <para>为什么返回字符串而不是几何对象：本文件要同时被 WinForms/WPF 两个程序集编译，
    /// 不能引用任一 UI 框架的类型；字符串是唯一的公共载体。</para>
    /// <para>输出示例（节选）：<c>M12,3.6 A8.4,8.4 0 1 0 12,20.4 A8.4,8.4 0 1 0 12,3.6 Z …</c></para>
    /// </summary>
    public static string BuildGearPath()
    {
        var sb = new StringBuilder(384);

        // 外圈 + 中心轴：两段 180° 圆弧拼成整圆（A 命令 large-arc=1 / sweep=0）。
        AppendCircle(sb, Center, GearOuterRadius);
        AppendCircle(sb, Center, GearHubRadius);

        // 8 枚径向短齿：从齿根半径画到齿尖半径，起点逐个旋转 45°。
        // 与 WinForms 侧同一个循环口径（i * 2π / GearToothCount），保证齿的方向一致。
        for (int i = 0; i < GearToothCount; i++)
        {
            double angle = i * 2.0 * Math.PI / GearToothCount;
            float cos = (float)Math.Cos(angle);
            float sin = (float)Math.Sin(angle);
            sb.Append('M');
            AppendNumber(sb, Center + GearToothInnerRadius * cos);
            sb.Append(',');
            AppendNumber(sb, Center + GearToothInnerRadius * sin);
            sb.Append('L');
            AppendNumber(sb, Center + GearToothOuterRadius * cos);
            sb.Append(',');
            AppendNumber(sb, Center + GearToothOuterRadius * sin);
            sb.Append(' ');
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>
    /// 追加一个整圆子路径：从正上方起笔，两段 180° 圆弧闭合。
    /// <para>为什么从正上方起笔：0° 起点的 cos/sin 会带浮点尾数（如 12.0000001），
    /// 正上方只有一个半径加减，生成的字符串更短、也更易读。</para>
    /// </summary>
    private static void AppendCircle(StringBuilder sb, float center, float radius)
    {
        string r = Format(radius);
        sb.Append('M');
        AppendNumber(sb, center);
        sb.Append(',');
        AppendNumber(sb, center - radius);
        sb.Append('A').Append(r).Append(',').Append(r).Append(" 0 1 0 ");
        AppendNumber(sb, center);
        sb.Append(',');
        AppendNumber(sb, center + radius);
        sb.Append('A').Append(r).Append(',').Append(r).Append(" 0 1 0 ");
        AppendNumber(sb, center);
        sb.Append(',');
        AppendNumber(sb, center - radius);
        sb.Append(" Z ");
    }

    // =====================================================================
    // 4. 数字格式化
    // =====================================================================

    /// <summary>
    /// 把数值格式化成 path 可读文本：最多 3 位小数、去掉尾随零、固定小数点。
    /// <para><b>必须用 InvariantCulture</b>：德语/法语区域设置会把小数点写成逗号，
    /// 而 path 语法用逗号分隔坐标——一旦跟随系统区域，WPF 解析直接失败（静默不显示）。
    /// 这是跨栈生成矢量文本最容易踩的坑，不要改成 <c>value.ToString()</c>。</para>
    /// </summary>
    private static string Format(float value)
    {
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    /// <summary>追加格式化后的数值（见 <see cref="Format"/>）。</summary>
    private static void AppendNumber(StringBuilder sb, float value)
    {
        sb.Append(Format(value));
    }
}
