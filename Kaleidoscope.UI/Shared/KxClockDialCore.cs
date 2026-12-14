// =========================================================================
// KxClockDialCore：时钟表盘的"真实钟表"内核（V1.13.0 / V2.9.0 重写，跨栈共享）
//
// 【为什么推倒重写】首版是"内外双环 24 小时 + 单针 + 圆泡数字"，用户现场反馈：
//   ① 表盘要像真实时钟——只有一组 1~12，时针短、分针长，两根同时显示、直接拖；
//   ② 上午/下午不再单独选，靠"转圈"表达：上午转一圈变下午，再转一圈到次日上午。
//   本文件因此只提供一套几何：单环 12 个数字 + 60 根刻度 + 长短双针。
//
// 【数据模型】表盘的值就是 24 小时制的 (Hour, Minute)：
//   · Hour 语义是 0~23，但拖动时针跨 24 小时时允许**临时越界**（25、26…），
//     表示"明天 1 点、2 点"——宿主按 FloorDiv(Hour, 24) 换成日期增量，
//     拖动结束后再归一化。这样"转两圈 = 次日同一时刻"不需要任何额外状态。
//   · 指针角度：分针 = minute / 60 × 360；时针 = (hour + minute / 60) / 12 × 360
//     （时针 12 小时转一圈，与真实钟表一致）。
//
// 【交互口径（两栈必须一致）】
//   1. 按下先"选针"（PickHand）：与某根针的角度差明显更小就选它；两针重合或
//      都离得远时按半径——内圈（短针可达）选时针，外圈选分针。
//   2. 按下本身**不改值**，拖动才改值（与真实钟表一致，防误点）。
//   3. 一次拖动的累计角度用 NormalizeDelta 逐帧累加（可连续转多圈），
//      时针每 30° 走 1 小时、分针每 6° 走 1 分钟；分针转满一圈小时跟着 +1
//      （物理真实：分针转一圈就是过一小时）。
//   4. 拖动结束宿主归一化 Hour 并把跨出的天数加到日期上。
//
// 【三条红线】
//   ① 角度/命中/累计算法只能在本文件；平台层禁止另写一套（两栈漂移的根源）。
//   ② 拖动时不要做"指针缓动动画"：动画和鼠标抢角度会让指针追不上手。
//   ③ 数字只画一组 1~12，不要再按环分两套（用户明确否决）。
//
// 【线程】纯静态、只读常量 + 纯函数，任意线程可调用。
// =========================================================================

using System;

namespace Kaleidoscope.UI;

/// <summary>
/// 表盘上被按住的那根指针（两栈共用）。
/// </summary>
public enum KxHand
{
    /// <summary>时针（短针，一圈 12 小时）。</summary>
    Hour = 0,

    /// <summary>分针（长针，一圈 60 分钟）。</summary>
    Minute = 1,
}

/// <summary>
/// 表盘几何：某个控件尺寸下算好的一套半径（绘制与命中测试共用）。
/// <para>平台层每帧开头调一次 <see cref="KxClockDialCore.Metrics"/>，之后只读，
/// 避免每处都重新 `min(w,h)/2-2` 算错。</para>
/// </summary>
public readonly struct KxDialMetrics
{
    /// <summary>表盘外缘半径（含 1px 描边）。</summary>
    public readonly double Radius;

    /// <summary>构造（平台层请用 <see cref="KxClockDialCore.Metrics"/>）。</summary>
    public KxDialMetrics(double radius)
    {
        Radius = radius;
    }

    /// <summary>数字环半径（数字中心到圆心的距离）。</summary>
    public double NumberRadius
    {
        get { return Radius * KxClockDialCore.NumberRadiusRatio; }
    }

    /// <summary>时针长度（不含反向短尾）。</summary>
    public double HourHandLength
    {
        get { return Radius * KxClockDialCore.HourHandLengthRatio; }
    }

    /// <summary>分针长度（不含反向短尾）。</summary>
    public double MinuteHandLength
    {
        get { return Radius * KxClockDialCore.MinuteHandLengthRatio; }
    }

    /// <summary>圆心 X（相对控件左上角）。</summary>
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
/// 时钟表盘的跨栈共享内核（常量 + 纯几何/交互函数）。
/// <para>WinForms 与 WPF 的 <c>KxClockDial</c> 都从这里取参数与算法，
/// 平台代码只负责"按这些数字画出来 / 把鼠标坐标送进来算"。</para>
/// </summary>
public static class KxClockDialCore
{
    // =====================================================================
    // 1. 几何常量（全部相对表盘半径；210px 盘 = 半径 103）
    // =====================================================================

    /// <summary>表盘最外缘内缩：半径 = min(宽, 高) / 2 - 2（给 1px 描边留半个像素）。</summary>
    public const double RadiusPadding = 2.0;

    /// <summary>数字中心半径占表盘半径的比例（210px 盘 ≈ 78px）。</summary>
    public const double NumberRadiusRatio = 0.755;

    /// <summary>时针长度比例（短针，210px 盘 ≈ 47px；不压数字）。</summary>
    public const double HourHandLengthRatio = 0.46;

    /// <summary>
    /// 分针长度比例（长针，210px 盘 ≈ 68px）。
    /// <para>【为什么是 0.66 不是 0.70】数字中心在 0.755R（≈78px），字号 15.8px 时数字内缘约 70px；
    /// 0.70 的针尖会插进"12"的下半部，截图看像针把数字戳穿了。留 2px 余量取 0.66。</para>
    /// </summary>
    public const double MinuteHandLengthRatio = 0.66;

    /// <summary>时针线宽。</summary>
    public const double HourHandWidth = 6.0;

    /// <summary>分针线宽。</summary>
    public const double MinuteHandWidth = 3.5;

    /// <summary>指针反向短尾占半径比例（真实钟表的针不是从圆心开始画的）。</summary>
    public const double HandTailRatio = 0.10;

    /// <summary>中心轴圆点半径。</summary>
    public const double CenterDotRadius = 4.5;

    /// <summary>
    /// 中心轴内圈小点半径（用表盘底色画，做出"轴心"层次）。
    /// <para>1.2 是放大截图目检定稿：1.8 时白点在 4.5 半径的紫帽里像"针上开了个洞"。</para>
    /// </summary>
    public const double CenterPinRadius = 1.2;

    /// <summary>刻度内缘比例（刻度从这条半径往外画）。</summary>
    public const double TickInnerRatio = 0.855;

    /// <summary>长刻度（整点）外缘比例。</summary>
    public const double TickMajorOuterRatio = 0.955;

    /// <summary>短刻度外缘比例。</summary>
    public const double TickMinorOuterRatio = 0.912;

    /// <summary>
    /// 数字字号占表盘直径的比例（0.075）：210px 盘 ≈ 15.8px。
    /// <para>两栈都用这个比例，换表盘尺寸时字号跟着走，不会一栈大字一栈小字。</para>
    /// </summary>
    public const double NumberFontRatio = 0.075;

    /// <summary>表盘可绘制的最小半径：低于它直接不画（避免缩成噪点）。</summary>
    public const double MinDrawableRadius = 30.0;

    /// <summary>一圈的小时位置数（1~12 共 12 个数字）。</summary>
    public const int HourPositions = 12;

    /// <summary>一圈的分钟刻度数（60 根）。</summary>
    public const int MinuteTicks = 60;

    /// <summary>选针时"角度差明显更小"的阈值（度）：两针角距差小于它改按半径判定。</summary>
    public const double HandPickSlackDegrees = 15.0;

    /// <summary>两针难以区分时，半径小于它（内圈）选时针、否则选分针。</summary>
    public const double HourPickRadiusRatio = 0.55;

    /// <summary>拖动中针尖高亮圆点半径（告诉用户正在拖哪根）。</summary>
    public const double DragTipDotRadius = 4.5;

    // =====================================================================
    // 2. 半径 / 角度
    // =====================================================================

    /// <summary>按控件尺寸算出一套半径（表盘按短边取圆形，圆心居中）。</summary>
    public static KxDialMetrics Metrics(double width, double height)
    {
        double radius = Math.Min(width, height) / 2.0 - RadiusPadding;
        if (radius < 0) radius = 0;
        return new KxDialMetrics(radius);
    }

    /// <summary>
    /// 时针角度（度，0 = 12 点方向，顺时针）。
    /// <para>【为什么把分钟算进去】真实钟表 3:30 的时针在 3 和 4 中间；只按整点画
    /// 会让指针在半点时"跳着走"，失真。</para>
    /// </summary>
    public static double HourAngle(int hour, int minute)
    {
        int h12 = Mod(hour, 12);
        return (h12 + WrapMinute(minute) / 60.0) / HourPositions * 360.0;
    }

    /// <summary>分针角度（度，0 = 12 点方向，顺时针）。</summary>
    public static double MinuteAngle(int minute)
    {
        return WrapMinute(minute) / (double)MinuteTicks * 360.0;
    }

    /// <summary>
    /// 鼠标相对圆心的角度（度，0 = 12 点方向，顺时针，范围 [0, 360)）。
    /// </summary>
    public static double AngleOf(double dx, double dy)
    {
        // atan2(dx, -dy)：0 = 正上方，顺时针为正（与表盘方向一致）
        double ang = Math.Atan2(dx, -dy);
        if (ang < 0) ang += Math.PI * 2;
        return ang * 180.0 / Math.PI;
    }

    /// <summary>
    /// 把一个角度差归一到 [-180, 180]。
    /// <para>【为什么要归一】从 350° 到 10° 直接做差是 -340°，指针会反着绕一大圈；
    /// 归一后是 +20°，走最近的弧。拖动时逐帧用它做增量，才能连续累计多圈。</para>
    /// </summary>
    public static double NormalizeDelta(double delta)
    {
        while (delta > 180.0) delta -= 360.0;
        while (delta < -180.0) delta += 360.0;
        return delta;
    }

    /// <summary>角度转弧度（两栈绘制都要用，避免各自写 `(ang - 90) * PI / 180`）。</summary>
    public static double AngleToRadians(double angleDegrees)
    {
        // 表盘 0° 在 12 点方向，而三角函数 0° 在 3 点方向（X 轴向右），故减 90°
        return (angleDegrees - 90.0) * Math.PI / 180.0;
    }

    // =====================================================================
    // 3. 选针与拖动换算（回归探针可直接断言这些纯函数）
    // =====================================================================

    /// <summary>
    /// 按下时决定拖哪根针。
    /// <para>规则：某根针的角度明显更近（差值 ≥ <see cref="HandPickSlackDegrees"/>）就选它；
    /// 两针重合 / 都离得远时按半径——内圈是短针能够到的区域，选时针；外圈选分针。</para>
    /// </summary>
    /// <param name="pointerAngle">鼠标相对圆心的角度（度，0 = 12 点方向）</param>
    /// <param name="hourAngle">当前时针角度</param>
    /// <param name="minuteAngle">当前分针角度</param>
    /// <param name="radiusRatio">鼠标到圆心的距离 / 表盘半径</param>
    public static KxHand PickHand(double pointerAngle, double hourAngle, double minuteAngle, double radiusRatio)
    {
        double dHour = Math.Abs(NormalizeDelta(pointerAngle - hourAngle));
        double dMinute = Math.Abs(NormalizeDelta(pointerAngle - minuteAngle));

        if (Math.Abs(dHour - dMinute) >= HandPickSlackDegrees)
            return dHour < dMinute ? KxHand.Hour : KxHand.Minute;

        return radiusRatio <= HourPickRadiusRatio ? KxHand.Hour : KxHand.Minute;
    }

    /// <summary>
    /// 拖动时针后的新小时：每 30° 走 1 小时；跨 24 允许越界（返回值可能 &lt;0 或 &gt;23）。
    /// <para>分钟保持不变（拖时针不改分钟）。</para>
    /// </summary>
    public static int HourFromDrag(int startHour, double accumulatedDegrees)
    {
        int deltaHours = (int)Math.Round(accumulatedDegrees / 30.0, MidpointRounding.AwayFromZero);
        return startHour + deltaHours;
    }

    /// <summary>
    /// 拖动分针后的新（时, 分）：每 6° 走 1 分钟，跨 60 分钟小时跟着走
    /// （真实钟表：分针转一圈 = 过一小时）；小时可越界，由宿主换算日期。
    /// </summary>
    public static void TimeFromMinuteDrag(int startHour, int startMinute,
        double accumulatedDegrees, out int hour, out int minute)
    {
        int deltaMinutes = (int)Math.Round(accumulatedDegrees / 6.0, MidpointRounding.AwayFromZero);
        int total = startHour * 60 + WrapMinute(startMinute) + deltaMinutes;
        hour = FloorDiv(total, 60);
        minute = Mod(total, 60);
    }

    // =====================================================================
    // 4. 数值工具
    // =====================================================================

    /// <summary>小时夹到 0~23（外部赋值用；拖动中的越界值不要夹）。</summary>
    public static int ClampHour(int value)
    {
        return Math.Max(0, Math.Min(23, value));
    }

    /// <summary>分钟回绕到 0~59（负数按表盘语义回绕，-1 → 59）。</summary>
    public static int WrapMinute(int value)
    {
        return Mod(value, MinuteTicks);
    }

    /// <summary>取模（结果恒为非负，-1 → 59）。</summary>
    public static int Mod(int value, int modulus)
    {
        int m = value % modulus;
        return m < 0 ? m + modulus : m;
    }

    /// <summary>向下取整除法（负数也正确，-1/24 → -1）。</summary>
    public static int FloorDiv(int value, int divisor)
    {
        int q = value / divisor;
        if (value % divisor != 0 && (value < 0) != (divisor < 0)) q--;
        return q;
    }

    /// <summary>12 小时制的两位小时文本（0 点 → "12"，13 点 → "01"）。</summary>
    public static string FormatHour12(int hour)
    {
        int h12 = Mod(hour, 12);
        if (h12 == 0) h12 = 12;
        return h12.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>上午 / 下午标签文字（0~11 点 = 上午，12~23 点 = 下午）。</summary>
    public static string FormatAmPm(int hour)
    {
        return Mod(hour, 24) < 12 ? "上午" : "下午";
    }

    /// <summary>键盘步进：小时 0~23 循环、分钟 0~59 循环。</summary>
    public static int StepValue(int value, int delta, bool isMinute)
    {
        return Mod(value + delta, isMinute ? MinuteTicks : 24);
    }
}
