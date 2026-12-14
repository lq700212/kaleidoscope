// =========================================================================
// KxClockDialCore：时钟表盘的"平台无关内核"（V1.11.0 / V2.8.0 新增，跨栈共享）
//
// 【为什么要有这一层（用户 2026-12-14 明确要求）】
//   日期时间选择控件要在 WinForms 与 WPF 各做一份外观（都是"日历 + 圆形时钟表盘"），
//   但**表盘的几何**——角度换算、内外环半径、命中测试（点的是 0~11 还是 12~23）、
//   指针缓动——两栈必须完全一致，否则同一个盘在 WinForms 里点 14 点、WPF 里点到 13 点，
//   现场根本查不出来。故把这些"和绘图/控件框架都无关"的算法收进本文件：
//     · 半径与环位置（Metrics / RingForValue）
//     · 值 <-> 角度换算（ValueToAngle / HitTestValue）
//     · 指针动画的一帧步进（StepAngle / NormalizeDelta）
//     · 键盘步进（StepValue）
//   平台层只保留"怎么画"：WinForms 用 GDI+（KxClockDial），WPF 用 DrawingContext
//   （KxClockDial），两边的数字位置、刻度长度、指针圆泡尺寸全部从本文件取。
//
// 【长什么样（与 IrisVision V2.18.62 定稿口径一致）】
//   ┌──────────────────────────┐
//   │          12              │  ← 小时模式（当前在下午，外环高亮）：
//   │     23        13         │     外环 12~23 显示数字，内环 0~11 只画小圆点；
//   │   22    ╭────╮    14     │     视野里永远只有 12 个数字（见下"为什么"）
//   │   21    │ 14 │    15     │
//   │   20    ╰────╯    16     │  ← 分钟模式：单环 + 60 根刻度，每 5 分一个数字
//   │     19        17         │
//   │          18              │
//   └──────────────────────────┘
//
//   【为什么两环只给一环画数字（IrisVision 两轮返工的血泪）】
//   24 个数字同屏（外环 12~23 + 内环 0~11）在 186px 的盘上相邻只差 15°，
//   实测"一眼看过去挤成一团"；改成 24 个数字单环排开仍然挤。
//   根治 = Material 时钟盘的思路：只给"当前那一环"画数字，另一环退化成小圆点占位。
//   视野里永远 12 个数字，密度减半，才真的清爽。——这是两栈共同的视觉口径。
//
// 【三条实现红线（改之前先读）】
//   ① **半径/角度换算必须唯一**：绘制、命中测试、指针位置都走本文件，禁止平台层
//      各写一套同名算法（两栈漂移就是从"我这里量一下"开始的）。
//   ② **小时模式的内外环靠"到圆心距离"判定**（不是角度）：同一角度上内环是 0~11、
//      外环是 12~23，只按角度分不出用户点的是哪个。
//   ③ **拖动时必须停掉指针动画**（平台层负责）：动画和鼠标抢角度会让指针"追不上手"，
//      松手后再用 StepAngle 平滑吸到整刻度。
//
// 【线程】纯静态、只读常量 + 纯函数，任意线程可调用。
// =========================================================================

using System;

namespace Kaleidoscope.UI;

/// <summary>
/// 表盘模式：选时 / 选分（两栈共用）。
/// </summary>
public enum KxDialMode
{
    /// <summary>选小时（0~23，内外双环：内环 0~11、外环 12~23）。</summary>
    Hour = 0,

    /// <summary>选分钟（0~59，单环 + 60 根刻度）。</summary>
    Minute = 1,
}

/// <summary>
/// 表盘几何：某个控件尺寸下的一套半径（绘制与命中测试共用同一个实例）。
/// <para>【为什么做成结构体一次算好】中心点、半径、内外环在绘制一帧里要用几十次，
/// 每处都重新算 `Math.Min(Width, Height) / 2 - 2` 既慢又容易算错；</para>
/// <para>平台层每帧开头调一次 <see cref="KxClockDialCore.Metrics"/>，之后只读。</para>
/// </summary>
public readonly struct KxDialMetrics
{
    /// <summary>表盘外缘半径（含 1px 描边）。</summary>
    public readonly double Radius;

    /// <summary>外环半径（指针/数字所在处；小时 12~23 与分钟 0~59 用这一圈）。</summary>
    public readonly double RingOuter;

    /// <summary>内环半径（小时 0~11 用这一圈）。</summary>
    public readonly double RingInner;

    /// <summary>构造（平台层请用 <see cref="KxClockDialCore.Metrics"/>，不要直接 new）。</summary>
    public KxDialMetrics(double radius, double ringOuter, double ringInner)
    {
        Radius = radius;
        RingOuter = ringOuter;
        RingInner = ringInner;
    }

    /// <summary>内外环分界半径：命中测试用它判断用户点的是内环还是外环。</summary>
    public double RingMid
    {
        get { return (RingOuter + RingInner) / 2.0; }
    }

    /// <summary>圆心 X（相对控件左上角），平台层按宽高各取一半。</summary>
    public static double CenterX(double width)
    {
        return width / 2.0;
    }

    /// <summary>圆心 Y（相对控件左上角）。</summary>
    public static double CenterY(double height)
    {
        return height / 2.0;
    }
}

/// <summary>
/// 时钟表盘的跨栈共享内核（常量 + 纯几何函数）。
/// <para>WinForms 的 <c>KxClockDial</c> 与 WPF 的 <c>KxClockDial</c> 都从这里取参数，
/// 平台代码只负责"按这些数字画出来 / 把鼠标坐标送进来算"。</para>
/// </summary>
public static class KxClockDialCore
{
    // =====================================================================
    // 1. 尺寸常量（全部相对"表盘半径"，186px 盘 = 半径 93 时与 IrisVision 定稿一致）
    // =====================================================================

    /// <summary>表盘最外缘内缩：半径 = min(宽, 高) / 2 - 2（给 1px 描边留半个像素）。</summary>
    public const double RadiusPadding = 2.0;

    /// <summary>外环半径 = 半径 - 13（IrisVision 186px 盘实测定稿：数字不贴边且留出刻度）。</summary>
    public const double OuterRingInset = 13.0;

    /// <summary>内环半径 = 半径 - 31（内外环间距 18，鼠标距离可明确区分）。</summary>
    public const double InnerRingInset = 31.0;

    /// <summary>指针尖端圆泡半径（直径 30，能放下两位数粗体）。</summary>
    public const double BubbleRadius = 15.0;

    /// <summary>中心转轴小圆点半径。</summary>
    public const double CenterDotRadius = 3.5;

    /// <summary>已选弧线宽（品牌色粗弧，从 12 点顺时针到当前值）。</summary>
    public const double ArcThickness = 5.0;

    /// <summary>指针线宽（中心 → 当前值）。</summary>
    public const double HandThickness = 2.0;

    /// <summary>刻度起点距离环半径的外扩距离（刻度画在数字外侧）。</summary>
    public const double TickGap = 10.0;

    /// <summary>长刻度长度（3 的倍数 / 每 5 分）。</summary>
    public const double TickMajorLength = 6.0;

    /// <summary>短刻度长度。</summary>
    public const double TickMinorLength = 3.0;

    /// <summary>表盘可绘制的最小半径：低于它直接不画（避免缩成噪点）。</summary>
    public const double MinDrawableRadius = 30.0;

    /// <summary>小时一圈的位置数（12 个数字）。</summary>
    public const int HourPositions = 12;

    /// <summary>分钟一圈的刻度数（60 根）。</summary>
    public const int MinuteTicks = 60;

    /// <summary>
    /// 数字字号占表盘直径的比例（0.07）：186px 盘 ≈ 13px ≈ 9.5pt，168px ≈ 11.8px。
    /// <para>两栈都用这个比例，换表盘尺寸时字号跟着走，不会一栈大字一栈小字。</para>
    /// </summary>
    public const double NumberFontRatio = 0.07;

    /// <summary>弱化环（非当前编辑环）的小圆点半径。</summary>
    public const double DimDotRadius = 2.5;

    /// <summary>弱化环小圆点的透明度（0~255）。</summary>
    public const int DimDotAlpha = 140;

    /// <summary>轨道的弱化透明度（非当前编辑环）。</summary>
    public const double TrackDimAlpha = 0.5;

    // =====================================================================
    // 2. 半径 / 环位置（绘制与命中测试共用，绝不各写一份）
    // =====================================================================

    /// <summary>
    /// 按控件尺寸算出一套半径。
    /// <para>表盘按"短边"取圆形，宽高不等时四周留白、圆心居中。</para>
    /// </summary>
    public static KxDialMetrics Metrics(double width, double height)
    {
        double radius = Math.Min(width, height) / 2.0 - RadiusPadding;
        if (radius < 0) radius = 0;
        return new KxDialMetrics(
            radius,
            Math.Max(0, radius - OuterRingInset),
            Math.Max(0, radius - InnerRingInset));
    }

    /// <summary>
    /// 某个值所在环的半径（分钟恒为外环；小时按 0~11 / 12~23 分内外）。
    /// </summary>
    public static double RingForValue(int value, KxDialMode mode, KxDialMetrics m)
    {
        if (mode == KxDialMode.Minute) return m.RingOuter;
        int h = ((value % 24) + 24) % 24;
        return h < 12 ? m.RingInner : m.RingOuter;
    }

    /// <summary>值是否落在外环（小时 12~23 / 分钟恒 true）；绘制"当前环数字"用。</summary>
    public static bool IsOuterRingValue(int value, KxDialMode mode)
    {
        if (mode == KxDialMode.Minute) return true;
        return ((value % 24) + 24) % 24 >= 12;
    }

    // =====================================================================
    // 3. 角度换算与命中测试（回归探针可直接断言这两个纯函数）
    // =====================================================================

    /// <summary>
    /// 某个值在表盘上的角度（度，0 = 12 点方向，顺时针）。
    /// <para>小时模式：0~11 与 12~23 共用同一组角度（内外两环），故对 12 取模。</para>
    /// </summary>
    public static float ValueToAngle(int value, KxDialMode mode)
    {
        if (mode == KxDialMode.Minute)
            return (Math.Max(0, Math.Min(59, value)) % 60) / 60f * 360f;
        int h = ((value % 24) + 24) % 24;
        return (h % 12) / 12f * 360f;
    }

    /// <summary>
    /// 由"鼠标相对圆心的角度 + 距离"反推选中的值。
    /// <para>【为什么需要距离】同一角度上内外环是两个不同值（顶部 = 0 和 12），
    /// 只看角度分不出用户点的是内环还是外环。</para>
    /// </summary>
    /// <param name="dx">鼠标 X - 圆心 X</param>
    /// <param name="dy">鼠标 Y - 圆心 Y（屏幕坐标向下为正）</param>
    /// <param name="distance">鼠标到圆心的距离</param>
    /// <param name="ringMid">内外环的分界半径（大于它算外环）</param>
    /// <param name="mode">当前模式</param>
    /// <returns>小时返回 0~23；分钟返回 0~59。</returns>
    public static int HitTestValue(double dx, double dy, double distance, double ringMid, KxDialMode mode)
    {
        // atan2(dx, -dy)：0 = 正上方，顺时针为正（与表盘方向一致）
        double ang = Math.Atan2(dx, -dy);
        if (ang < 0) ang += Math.PI * 2;
        double turn = ang / (Math.PI * 2);     // 0~1 圈

        if (mode == KxDialMode.Minute)
        {
            int m = (int)Math.Round(turn * 60);
            return m % 60;
        }

        // 小时：一圈 12 个位置；靠外的算 12~23，靠内的算 0~11
        int pos = (int)Math.Round(turn * 12) % 12;
        bool outer = distance > ringMid;
        return outer ? pos + 12 : pos;
    }

    /// <summary>
    /// 把一个角度差归一到 [-180, 180]。
    /// <para>【为什么必须归一】从 350° 到 10° 直接做差是 -340°，指针会反着绕一大圈；
    /// 归一后是 +20°，走最近的弧。</para>
    /// </summary>
    public static float NormalizeDelta(float delta)
    {
        while (delta > 180f) delta -= 360f;
        while (delta < -180f) delta += 360f;
        return delta;
    }

    /// <summary>
    /// 指针动画的一帧步进（指数缓动，dt 为秒）。
    /// <para>【公式出处在 IrisVision 实测】每帧把显示角向目标角靠拢
    /// `diff * min(1, dt * 16)`：16ms 一帧时一次走 25.6%，约 20 帧收敛到 0.3° 内，
    /// 观感是"快速起手、柔和收尾"，不会像线性动画那样机械。</para>
    /// </summary>
    public static float StepAngle(float displayAngle, float targetAngle, double dtSeconds)
    {
        if (dtSeconds <= 0) return displayAngle;
        float diff = NormalizeDelta(targetAngle - displayAngle);
        if (Math.Abs(diff) < 0.3f) return targetAngle;
        double factor = Math.Min(1.0, dtSeconds * 16.0);
        return displayAngle + (float)(diff * factor);
    }

    /// <summary>指针是否已经到达目标角（平台层据此停掉动画定时器，空闲不占 CPU）。</summary>
    public static bool IsAngleSettled(float displayAngle, float targetAngle)
    {
        return Math.Abs(NormalizeDelta(targetAngle - displayAngle)) < 0.3f;
    }

    // =====================================================================
    // 4. 数值工具（夹紧 / 键盘步进）
    // =====================================================================

    /// <summary>小时夹到 0~23。</summary>
    public static int ClampHour(int value)
    {
        return Math.Max(0, Math.Min(23, value));
    }

    /// <summary>分钟夹到 0~59。</summary>
    public static int ClampMinute(int value)
    {
        return Math.Max(0, Math.Min(59, value));
    }

    /// <summary>
    /// 键盘方向键 / 滚轮步进：小时 0↔23 循环、分钟 0↔59 循环。
    /// </summary>
    public static int StepValue(int value, int delta, KxDialMode mode)
    {
        if (mode == KxDialMode.Minute)
        {
            int m = (value + delta) % 60;
            return m < 0 ? m + 60 : m;
        }
        int h = (value + delta) % 24;
        return h < 0 ? h + 24 : h;
    }

    /// <summary>角度转弧度（两栈绘制都要用，避免各自写 `(ang - 90) * PI / 180`）。</summary>
    public static double AngleToRadians(double angleDegrees)
    {
        // 表盘 0° 在 12 点方向，而三角函数 0° 在 3 点方向（X 轴向右），故减 90°
        return (angleDegrees - 90.0) * Math.PI / 180.0;
    }
}
