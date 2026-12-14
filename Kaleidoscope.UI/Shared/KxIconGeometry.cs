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
//     · 描边齿轮（线性图标族）：KxIconGlyph.Gear / BuildGearPath()。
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
    //    形状构成 = 经典闭式齿轮轮廓 + 中心轴孔。
    //    V1.14.1 重制：旧版是"外圈圆 + 中心圆 + 8 枚放射短齿"，齿与盘面断开，
    //    在深色主题下与太阳/月亮形变按钮的太阳形态几乎同构，用户反馈分不清。
    //    新版改成机械齿轮的标准画法：齿从盘面连体长出（齿根弧 → 齿侧径向线 →
    //    齿顶弧 → 齿侧径向线，绕一圈闭合），一眼是"齿轮"而不是"太阳"。
    //    所有半径/角度参数在下方常量里，两端控件只按常量画，不许另写数值。
    // =====================================================================

    /// <summary>齿尖半径（10.2）：24 网格边缘留 1.8，避开 2.2 圆头描边的外沿（10.2+1.1=11.3 &lt; 12）。</summary>
    public const float GearTipRadius = 10.2f;

    /// <summary>齿根半径（7.5）：齿之间的盘面外沿。</summary>
    public const float GearRootRadius = 7.5f;

    /// <summary>齿轮中心轴孔半径（2.8）。</summary>
    public const float GearHubRadius = 2.8f;

    /// <summary>齿轮齿数（8 枚，每 45° 一枚；360/8=45° 也正好是设置按钮悬停预转的角度）。</summary>
    public const int GearToothCount = 8;

    /// <summary>齿顶半角（度，7）：齿顶弧每齿占 14°。</summary>
    public const float GearTipHalfAngle = 7f;

    /// <summary>齿侧半角（度，13）：齿根弧每齿占 45°−2×13°=19°，齿侧线两端角度差 13°−7°=6°。</summary>
    public const float GearFlankHalfAngle = 13f;

    /// <summary>齿的相位（度，−90）：让一枚齿正对正上方，与常见系统齿轮图标的朝向一致。</summary>
    public const float GearPhaseDegrees = -90f;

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
        var sb = new StringBuilder(1024);

        // 中心轴孔：整圆子路径。fill-rule 用 EvenOdd 时孔是"空"的，
        // stroke 模式下 WPF Path 默认不填色，只有描边，两种子路径都只是轮廓线。
        AppendCircle(sb, Center, GearHubRadius);

        // 齿轮本体：闭式轮廓绕一圈闭合。
        // 每枚齿四段：齿根弧（盘面外沿）→ 齿侧径向线（升至齿尖）→ 齿顶弧 → 齿侧线（落回齿根）。
        // 与 WinForms 侧同一个循环口径（相位 + i * 2π / GearToothCount），保证齿的方向一致。
        double step = 2.0 * Math.PI / GearToothCount;
        double phase = GearPhaseDegrees * Math.PI / 180.0;
        double tipHalf = GearTipHalfAngle * Math.PI / 180.0;
        double flankHalf = GearFlankHalfAngle * Math.PI / 180.0;

        for (int i = 0; i < GearToothCount; i++)
        {
            // 本枚齿的中心角；齿以它为对称轴向两侧展开。
            // 齿根弧从"上一枚齿的齿侧落点"（mid-step+flankHalf）一路扫到本齿侧根部
            // （mid-tipHalf），扫过 step−flankHalf−tipHalf = 25°——这样整圈首尾自然
            // 闭合，不需要额外的收尾段（最后一齿的落点角度 = 第一齿齿根弧起点角度）。
            double mid = phase + i * step;
            double aRootStart = mid - step + flankHalf;  // 齿根弧起点 = 上一齿落点
            double aFlankL = mid - tipHalf;              // 齿侧线在齿根处的角度
            double aFlankR = mid + tipHalf;              // 齿侧线在齿尖处的角度（齿顶弧两端）
            double aRootEnd = mid + flankHalf;           // 齿侧落点角度

            double cosS = Math.Cos(aRootStart), sinS = Math.Sin(aRootStart);
            double cosFL = Math.Cos(aFlankL), sinFL = Math.Sin(aFlankL);
            double cosTL = Math.Cos(aFlankL), sinTL = Math.Sin(aFlankL);
            double cosTR = Math.Cos(aFlankR), sinTR = Math.Sin(aFlankR);
            double cosRE = Math.Cos(aRootEnd), sinRE = Math.Sin(aRootEnd);

            // ① 齿根弧：上一齿落点 → 本齿侧根部（第一枚齿之前先落笔到弧起点）。
            if (i == 0)
            {
                sb.Append('M');
                AppendNumber(sb, Center + GearRootRadius * (float)cosS);
                sb.Append(',');
                AppendNumber(sb, Center + GearRootRadius * (float)sinS);
            }
            sb.Append(" A").Append(Format(GearRootRadius)).Append(',').Append(Format(GearRootRadius))
              .Append(" 0 0 1 ");
            AppendNumber(sb, Center + GearRootRadius * (float)cosFL);
            sb.Append(',');
            AppendNumber(sb, Center + GearRootRadius * (float)sinFL);

            // ② 齿侧线（升）：齿根 → 齿尖。
            sb.Append(" L");
            AppendNumber(sb, Center + GearTipRadius * (float)cosTL);
            sb.Append(',');
            AppendNumber(sb, Center + GearTipRadius * (float)sinTL);

            // ③ 齿顶弧：齿尖之间的小弧（sweep=1 顺时针短弧）。
            sb.Append(" A").Append(Format(GearTipRadius)).Append(',').Append(Format(GearTipRadius))
              .Append(" 0 0 1 ");
            AppendNumber(sb, Center + GearTipRadius * (float)cosTR);
            sb.Append(',');
            AppendNumber(sb, Center + GearTipRadius * (float)sinTR);

            // ④ 齿侧线（落）：齿尖 → 齿根。
            sb.Append(" L");
            AppendNumber(sb, Center + GearRootRadius * (float)cosRE);
            sb.Append(',');
            AppendNumber(sb, Center + GearRootRadius * (float)sinRE);
            sb.Append(' ');
        }

        // 闭合：最后一齿的落点角度（phase+(n−1)·step+flankHalf = phase−step+flankHalf）
        // 与第一齿齿根弧起点重合，直接 Z 收口。
        sb.Append(" Z");

        return sb.ToString();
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
