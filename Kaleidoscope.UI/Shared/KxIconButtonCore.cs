// =========================================================================
// KxIconButtonCore：圆形图标按钮的"平台无关内核"（V1.10.2 / V2.7.3 新增，跨 WinForms / WPF 共用）
//
// 【为什么要有这一层（V1.10.2 / V2.7.3 双栈共用改造）】
//   KxIconButton 有两份实现：WinForms 自绘版（Kaleidoscope.UI.WinForms）与
//   WPF 模板版（Kaleidoscope.UI.Views）。两边"长得一样"靠的是**手抄参数**：
//     · Wobble 关键帧 -14° → 12° → -7° → 0（时间点 0/0.18/0.42/0.64/0.90/1）
//     · Nod 关键帧 0 → 2.2px → -0.4px → 0（0/0.28/0.62/1）
//     · Spin/Flip ±360°、涟漪 500ms、松手回弹 130ms、光弧时长系数 1.15…
//   过去改一处忘另一处，两栈动效就慢慢走偏（同一个库、同一种按钮，点下去手感不同）。
//
//   本文件把这些**与 UI 框架无关的东西**收成唯一事实来源：
//     · 常量：尺寸比例 / 动画节拍 / 时长 / 涟漪与光弧的几何与透明度；
//     · 纯函数：缓动（EaseOutCubic / EaseInOutQuad）、分段线性插值（Piecewise）、
//       关键帧采样（WobbleAngleAt / NodOffsetAt）、涟漪半径与透明度曲线、光弧强度曲线；
//     · 关键帧表：时间轴 / 数值 / 每帧缓动语义（KxIconKeyEase），两栈按同一张表生成动画；
//     · 角色/等级文字布局口径（圆标靠左偏移、圆标与文字间距、右侧留白）。
//
//   平台适配层只保留"怎么画/怎么播"：
//     · WinForms：Graphics（GDI+）逐帧绘制，Piecewise 采样 + Pen/Brush；
//     · WPF：Storyboard/DoubleAnimation 声明式播放，按关键帧表生成 EaseingDoubleKeyFrame。
//   两个 csproj 用 <Compile Include="..\Shared\KxIconButtonCore.cs" Link="..." />
//   链接**同一份源文件**（与 Shared/KxFrostCore.cs 同一策略），不会出现两套实现漂移。
//
// 【两条纪律（改本文件先读）】
//   ① 本文件**不许引用任何 UI 框架**：不 using System.Drawing、System.Windows、
//      System.Windows.Forms。一旦引了，另一栈就编译不过（或被迫拖进不需要的依赖）。
//      颜色用不了就传 alpha/透明度比例，让平台层自己换算。
//   ② 改参数只改这里，**不要**在两栈控件里再写一份同名常量——那正是本文件要消灭的问题。
//      平台层如果确实需要不同数值（例如 WPF 涟漪按模板基准缩放），在本文件里显式命名
//      （WpfRippleStartScale 等），不要偷偷写死在平台代码里。
//
// 【线程】纯静态、只读表 + 纯函数，任意线程可调用（WPF 的 Freezable 冻结问题与本文件无关）。
// =========================================================================

using System;
using System.Collections.Generic;

namespace Kaleidoscope.UI;

/// <summary>
/// 关键帧之间的缓动语义（平台无关）。
/// <para><b>为什么需要它</b>：WPF 的 KeyFrame 动画每一帧可以挂一个缓动函数
/// （CubicEase EaseOut / EaseInOut），而 WinForms 版是"逐段线性插值"。
/// 两栈共用同一张关键帧表时，必须把"这一帧应该缓出还是缓入缓出"也一起声明，
/// 否则 WPF 侧只能在自己的代码里另写一遍时间/数值/easing 三元组——又回到手抄。</para>
/// <para>WinForms 侧当前不使用本枚举（它的观感是分段线性），保留给 WPF 侧生成
/// <c>EasingDoubleKeyFrame</c>；将来 WinForms 若要加缓动，也按这张表来。</para>
/// </summary>
public enum KxIconKeyEase
{
    /// <summary>线性（默认）。</summary>
    Linear = 0,

    /// <summary>缓出：起手快、收尾慢（三次方缓出，对应 WPF <c>CubicEase EaseOut</c>）。</summary>
    EaseOut = 1,

    /// <summary>缓入缓出（三次方，对应 WPF <c>CubicEase EaseInOut</c>）。</summary>
    EaseInOut = 2,
}

/// <summary>
/// 图标按钮的跨栈共享内核（常量 + 纯函数）。
/// <para>WinForms 版 <c>KxIconButton</c> 与 WPF 版 <c>KxIconButton</c> 都从这里取参数，
/// 平台代码只负责"按这些数字绘制/播动画"。</para>
/// </summary>
public static class KxIconButtonCore
{
    // =====================================================================
    // 1. 尺寸与比例
    // =====================================================================

    /// <summary>
    /// 图标边长占控件短边的默认比例（0.75：28px 控件 → 21px 图标）。
    /// <para>【V1.11.2 由 0.5 调大】账号徽标这类 24×24 小控件里，0.5 → 12px 图标框搭配
    /// 24 网格图标（User 图形实际只占 15×18 网格）后，人形只剩 ~9px，顶栏上肉眼几乎只剩
    /// 一个点（用户截图反馈"图标太小"）。调到 0.75 后 24px 控件 → 18px 图标框，仍比 22px
    /// 圆壳小 4px（Nod 2.2px 位移 + 2.0 基准描边都放得下），不会压到圆壳边缘。</para>
    /// <para>这是**所有 KxIconButton 的默认值**：宿主想要更小/更大仍可显式设
    /// <c>KxIconButton.GlyphRatio</c>（夹在 MinGlyphRatio~MaxGlyphRatio 之间）。</para>
    /// </summary>
    public const float DefaultGlyphRatio = 0.75f;

    /// <summary>图标比例下限：再小就只剩一个点，看不清是什么图标。</summary>
    public const float MinGlyphRatio = 0.2f;

    /// <summary>图标比例上限：再大描边会压到圆壳边缘，像"图标溢出了"。</summary>
    public const float MaxGlyphRatio = 0.9f;

    /// <summary>图标绘制的最小边长（px）：低于这个值直接按这个值画，避免缩成噪点。</summary>
    public const float MinGlyphSidePx = 8f;

    /// <summary>按下时整壳的默认缩放比例（1.0 = 不做按压缩放）。</summary>
    public const float DefaultPressScale = 0.92f;

    /// <summary>按压缩放下限（0.7 = 缩 30%，再小就像按钮"陷进去了"）。</summary>
    public const float MinPressScale = 0.7f;

    /// <summary>按压缩放上限（1.0 = 不缩放；不允许放大，放大与"按下去"的语义相反）。</summary>
    public const float MaxPressScale = 1f;

    // =====================================================================
    // 2. 节拍与时长
    // =====================================================================

    /// <summary>逐帧动画定时器间隔（毫秒）。15ms ≈ 66fps，肉眼连续且不占满 UI 线程。</summary>
    public const int AnimIntervalMs = 15;

    /// <summary>松手回弹时长（毫秒）。太短看不出弹性，太长像"按塌了"。</summary>
    public const int PressReleaseMs = 130;

    /// <summary>点击涟漪时长（毫秒）。</summary>
    public const int RippleMs = 500;

    /// <summary>点击动效默认时长（毫秒），WinForms 属性口径。</summary>
    public const int DefaultMotionDurationMs = 600;

    /// <summary>点击动效最短时长（毫秒）：再短的话逐帧定时器（15ms）只能采到两三帧，看着像闪一下。</summary>
    public const int MinMotionDurationMs = 80;

    /// <summary>
    /// 悬停预转（HoverSpin）时长（毫秒，220）：齿轮转到 45° 的节奏。
    /// 比点击动效（600ms）短得多——悬停反馈要"跟手"，慢了就像卡顿。
    /// </summary>
    public const int HoverSpinDurationMs = 220;

    /// <summary>点击动效默认时长（秒），WPF 依赖属性口径（与 <see cref="DefaultMotionDurationMs"/> 同值）。</summary>
    public const double DefaultMotionDurationSeconds = 0.6;

    /// <summary>点击动效最短时长（秒），WPF 口径（WPF 的 0 时长动画会异常，必须夹住）。</summary>
    public const double MinMotionDurationSeconds = 0.05;

    /// <summary>提醒循环的"留白"（毫秒）：上一轮刚收尾、下一轮才起步，节奏才清楚。</summary>
    public const int NudgeGapMs = 150;

    /// <summary>提醒循环的最小间隔（毫秒）：动效再短也不能连成"抽搐"。</summary>
    public const int NudgeMinIntervalMs = 200;

    /// <summary>提醒循环的"留白"（秒），WPF 口径（与 <see cref="NudgeGapMs"/> 同值）。</summary>
    public const double NudgeGapSeconds = 0.15;

    /// <summary>提醒循环的最小间隔（秒），WPF 口径（与 <see cref="NudgeMinIntervalMs"/> 同值）。</summary>
    public const double NudgeMinIntervalSeconds = 0.2;

    /// <summary>光弧时长 = 点击动效时长 × 本系数（略长一点，让"扫过"比"转完"晚一点收尾）。</summary>
    public const float ArcDurationFactor = 1.15f;

    // =====================================================================
    // 3. 缓动与插值（纯函数）
    // =====================================================================

    /// <summary>把任意输入夹到 [0,1]（调用方传越界值时不让曲线算出负数/超调）。</summary>
    public static float Clamp01(float t)
    {
        if (t <= 0f) return 0f;
        if (t >= 1f) return 1f;
        return t;
    }

    /// <summary>缓出三次：起手快、收尾慢（回弹/涟漪扩散/光弧旋转的手感）。</summary>
    public static float EaseOutCubic(float t)
    {
        t = Clamp01(t);
        float inv = 1f - t;
        return 1f - inv * inv * inv;
    }

    /// <summary>缓入缓出二次：起手/收尾各留一点加减速，中段匀速通过（旋转类动效）。</summary>
    public static float EaseInOutQuad(float t)
    {
        t = Clamp01(t);
        return t < 0.5f
            ? 2f * t * t
            : 1f - 2f * (1f - t) * (1f - t);
    }

    /// <summary>
    /// 分段线性插值：给定时间轴节点与对应数值，返回 t 处的值。
    /// <para>Wobble/Nod 的"关键帧"用这个函数表达，比一串 if/else 易读、也好调。</para>
    /// <para>越界行为：t ≤ 第一个节点取首值、t ≥ 最后一个节点取末值；节点长度不一致返回 0。</para>
    /// </summary>
    public static float Piecewise(float t, IReadOnlyList<float> times, IReadOnlyList<float> values)
    {
        if (times == null || values == null) return 0f;
        if (times.Count == 0 || times.Count != values.Count) return 0f;
        if (t <= times[0]) return values[0];

        for (int i = 1; i < times.Count; i++)
        {
            if (t <= times[i])
            {
                float span = times[i] - times[i - 1];
                if (span <= 0f) return values[i];
                float k = (t - times[i - 1]) / span;
                return values[i - 1] + (values[i] - values[i - 1]) * k;
            }
        }
        return values[values.Count - 1];
    }

    // =====================================================================
    // 4. 语义动效关键帧（两栈共用同一张表）
    // =====================================================================

    /// <summary>Spin 的旋转角度：顺时针一整圈（度）。</summary>
    public const float SpinDegrees = 360f;

    /// <summary>Flip 的旋转角度：逆时针一整圈（度）。</summary>
    public const float FlipDegrees = -360f;

    // Wobble：左右摇摆（提醒/呼叫）。时间轴与角度值一一对应。
    // 关键帧 -14° → 12° → -7° → 0，尾段 0.90→1 保持 0（收尾留白，不让图标"抖到最后一帧"）。
    private static readonly float[] s_wobbleTimes = { 0f, 0.18f, 0.42f, 0.64f, 0.90f, 1f };
    private static readonly float[] s_wobbleAngles = { 0f, -14f, 12f, -7f, 0f, 0f };
    private static readonly KxIconKeyEase[] s_wobbleEases =
    {
        KxIconKeyEase.Linear,   // 0   → 起手
        KxIconKeyEase.EaseOut,  // 0.18→ -14°（甩出去）
        KxIconKeyEase.Linear,   // 0.42→ +12°
        KxIconKeyEase.Linear,   // 0.64→ -7°
        KxIconKeyEase.EaseOut,  // 0.90→ 0（收回）
        KxIconKeyEase.Linear,   // 1   → 保持 0
    };

    // Nod：垂直轻点（确认/打招呼）。0 → 2.2px → -0.4px → 0。
    // 为什么不用 Wobble：左右摇摆适合"提醒/呼叫"，用在账号、登录这类常规入口上像在抖动，
    // 反而抢注意力（WPF 宿主 2026-12-03 实机反馈）。
    private static readonly float[] s_nodTimes = { 0f, 0.28f, 0.62f, 1f };
    private static readonly float[] s_nodOffsets = { 0f, 2.2f, -0.4f, 0f };
    private static readonly KxIconKeyEase[] s_nodEases =
    {
        KxIconKeyEase.Linear,    // 0    → 起手
        KxIconKeyEase.EaseOut,   // 0.28 → +2.2px（点下去）
        KxIconKeyEase.EaseInOut, // 0.62 → -0.4px（回弹过头一点）
        KxIconKeyEase.EaseOut,   // 1    → 0（停稳）
    };

    /// <summary>Wobble 关键帧时间轴（0..1，按总时长百分比分布）。只读，宿主不要修改。</summary>
    public static IReadOnlyList<float> WobbleTimes => s_wobbleTimes;

    /// <summary>Wobble 关键帧角度（度，正值顺时针）。只读。</summary>
    public static IReadOnlyList<float> WobbleAngles => s_wobbleAngles;

    /// <summary>Wobble 每帧缓动语义（与 <see cref="WobbleTimes"/> 等长）。只读。</summary>
    public static IReadOnlyList<KxIconKeyEase> WobbleEases => s_wobbleEases;

    /// <summary>Nod 关键帧时间轴（0..1）。只读。</summary>
    public static IReadOnlyList<float> NodTimes => s_nodTimes;

    /// <summary>Nod 关键帧纵向位移（px，正值向下）。只读。</summary>
    public static IReadOnlyList<float> NodOffsets => s_nodOffsets;

    /// <summary>Nod 每帧缓动语义（与 <see cref="NodTimes"/> 等长）。只读。</summary>
    public static IReadOnlyList<KxIconKeyEase> NodEases => s_nodEases;

    /// <summary>Wobble 在进度 t（0..1）处的旋转角度（度）。</summary>
    public static float WobbleAngleAt(float t)
    {
        return Piecewise(t, s_wobbleTimes, s_wobbleAngles);
    }

    /// <summary>Nod 在进度 t（0..1）处的纵向位移（px，正值向下）。</summary>
    public static float NodOffsetAt(float t)
    {
        return Piecewise(t, s_nodTimes, s_nodOffsets);
    }

    // =====================================================================
    // 5. 点击涟漪（细环从内向外扩散并淡出）
    // =====================================================================

    /// <summary>涟漪起始半径（相对圆半径 r 的比例）：从 0.55r 开始，不从圆心冒出来。</summary>
    public const float RippleStartRatio = 0.55f;

    /// <summary>涟漪结束半径（相对 r 的比例）：到达圆边即消失（不溢出控件）。</summary>
    public const float RippleEndRatio = 1f;

    /// <summary>涟漪峰值不透明度（0~255）。太实会像"圆环烙印"，190 是描边刚可见的程度。</summary>
    public const int RipplePeakAlpha = 190;

    /// <summary>涟漪环线宽（px）。</summary>
    public const float RipplePenWidth = 1.6f;

    /// <summary>涟漪在进度 t 处的半径系数（乘圆半径 r）。</summary>
    public static float RippleRadiusFactor(float t)
    {
        return RippleStartRatio + (RippleEndRatio - RippleStartRatio) * EaseOutCubic(t);
    }

    /// <summary>涟漪在进度 t 处的不透明度（0~255，线性淡出）。</summary>
    public static int RippleAlpha(float t)
    {
        return (int)Math.Round(RipplePeakAlpha * (1f - Clamp01(t)));
    }

    // ---- WPF 涟漪口径：模板里的圆环基准尺寸不同，用"缩放倍数"而不是"半径比例" ----
    // 这两族参数形状一致、数值按各自基准定；仍放在这里统一维护，平台代码不许写死。

    /// <summary>WPF 涟漪起始缩放倍数（模板圆环 1.0 = 设计尺寸）。</summary>
    public const double WpfRippleStartScale = 0.6;

    /// <summary>WPF 涟漪结束缩放倍数。</summary>
    public const double WpfRippleEndScale = 1.45;

    /// <summary>WPF 涟漪峰值不透明度（0..1，WPF 的 Opacity 口径）。</summary>
    public const double WpfRipplePeakOpacity = 0.7;

    // =====================================================================
    // 6. Spin 光弧（一道 90° 弧绕圆心扫过并淡出）
    // =====================================================================

    /// <summary>光弧线宽（px）。比涟漪略粗，扫过时才有"一道光"的感觉。</summary>
    public const float ArcPenWidth = 1.8f;

    /// <summary>光弧峰值不透明度（0~255）。</summary>
    public const int ArcPeakAlpha = 230;

    /// <summary>光弧峰值的不透明度比例（0..1），WPF 的 Opacity 口径。</summary>
    public const double WpfArcPeakOpacity = 0.9;

    /// <summary>光弧"亮起"占整段时长的比例：前 14% 快速点亮，之后一路淡出。</summary>
    public const float ArcRiseRatio = 0.14f;

    /// <summary>
    /// 光弧半径相对圆半径的内缩量（px）：贴着圆边画，但不压在描边上。
    /// </summary>
    public const float ArcInset = 1.5f;

    /// <summary>光弧扫过的总角度（度）：-360 = 逆时针一整圈。</summary>
    public const float ArcTotalDegrees = -360f;

    /// <summary>光弧弧长（度）：90° 一段。</summary>
    public const float ArcSweepDegrees = 90f;

    /// <summary>光弧起始方位（GDI+ DrawArc 口径，度）：-90 = 12 点方向。</summary>
    public const float ArcStartAngleDegrees = -90f;

    /// <summary>光弧在 t 处的旋转角度（度，已含 EaseOutCubic 缓出）。</summary>
    public static float ArcAngleAt(float t)
    {
        return ArcTotalDegrees * EaseOutCubic(t);
    }

    /// <summary>
    /// 光弧在 t 处的"强度"（0..1）：前 <see cref="ArcRiseRatio"/> 线性亮起，之后线性淡出。
    /// 平台层乘各自的峰值（alpha 或 opacity）即可。
    /// <para>用 <see cref="Math.Max(float,float)"/> 夹住除数而不是 <c>if (常量 &lt;= 0)</c> 分支：
    /// 后者在常量恒不成立时会被编译器判成"无法访问的代码"（CS0162）。</para>
    /// </summary>
    public static float ArcIntensity(float t)
    {
        t = Clamp01(t);
        float rise = Math.Max(0.0001f, ArcRiseRatio);
        if (t < rise) return t / rise;
        return 1f - (t - rise) / Math.Max(0.0001f, 1f - rise);
    }

    /// <summary>光弧在 t 处的不透明度（0~255）。</summary>
    public static int ArcAlphaAt(float t)
    {
        return (int)Math.Round(ArcPeakAlpha * ArcIntensity(t));
    }

    /// <summary>光弧在 t 处的不透明度（0..1，WPF 的 Opacity 口径）。</summary>
    public static double ArcOpacityAt(float t)
    {
        return WpfArcPeakOpacity * ArcIntensity(t);
    }

    // =====================================================================
    // 7. 角色/等级文字的布局口径（V1.10.0 能力，V1.10.2 移入内核）
    // =====================================================================

    /// <summary>
    /// 圆标与右侧等级文字之间的水平间距（px）。
    /// <para>绘制与 <c>MeasureRoleLayout</c> **共用这一个常量**，保证"量出来的宽度"就是
    /// "画得下的宽度"（两处各写一个数字，早晚会差 1~2px，文字被裁半截）。</para>
    /// </summary>
    public const int RoleTextGap = 6;

    /// <summary>文字右侧预留（px）：给抗锯齿/省略号留 2px，避免最后半像素被裁。</summary>
    public const int RoleTextRightPad = 2;

    /// <summary>角色模式的最小圆标边长（px）：控件被压得再小也保证圆标能画出来。</summary>
    public const int MinRoleSide = 12;

    /// <summary>
    /// 按"圆标 + 间距 + 等级文字"算控件应有的宽度（宿主布局用）。
    /// <para><paramref name="side"/> = 圆形图标按钮的正方形边长（= 控件高度）；
    /// <paramref name="textWidth"/> = 平台层量出的文字像素宽（WinForms 用 TextRenderer，
    /// WPF 用 FormattedText）。<paramref name="textWidth"/> ≤ 0 = 没有文字，返回 side（正方形）。</para>
    /// <para>返回值已含右侧 2px 抗锯齿余量，宿主直接赋给 Width 即可，不需要再加间距。</para>
    /// </summary>
    public static int MeasureRoleLayoutWidth(int side, int textWidth)
    {
        int h = Math.Max(MinRoleSide, side);
        if (textWidth <= 0) return h;

        int width = h + RoleTextGap + textWidth + RoleTextRightPad;
        return Math.Max(h, width);
    }

    /// <summary>
    /// 角色模式下圆壳的圆心 X：留 1px 抗锯齿余量后靠左摆（<c>cx = 1 + r</c>），
    /// 右侧整块空间留给等级文字。关闭角色模式时圆心仍在控件正中，不走本函数。
    /// </summary>
    public static float RoleShellCenterX(float radius)
    {
        return 1f + radius;
    }

    /// <summary>角色模式下等级文字的左边 X（圆心 + 半径 + 间距）。</summary>
    public static float RoleTextLeft(float shellCenterX, float radius)
    {
        return shellCenterX + radius + RoleTextGap;
    }

    // =====================================================================
    // 8. 语义预设：设置按钮（齿轮 + Spin，V1.14.0 / V2.10.0）
    //
    //    为什么把预设参数也收进内核：两栈各有一个 KxSettingsButton 薄控件
    //    （继承各自平台的 KxIconButton），"壳多大、图标占多少、什么动效"
    //    必须两栈一模一样，否则宿主换栈后观感漂移。平台控件只负责把这里
    //    的数字赋给自己的属性，不再各写一份。
    // =====================================================================

    /// <summary>
    /// 设置按钮的壳边长（px，标题栏档）：32px，与宿主旧版顶栏图标按钮同尺寸。
    /// 宿主放进普通工具栏可自行改小，布局逻辑不受影响。
    /// </summary>
    public const float SettingsButtonSide = 32f;

    /// <summary>
    /// 设置按钮的图标绘制占比（0.6）：32px 壳 → 19.2px 绘制框。
    /// <para>字体字形按 <see cref="SettingsGlyphFontSize"/> 显式绘制，绘制框只负责
    /// 居中与旋转中心；0.6 让字体墨迹在圆壳里留出与旧版相同的呼吸空间。
    /// WPF 侧用 Content 模式直接放 TextBlock，不经过这个比例。</para>
    /// </summary>
    public const float SettingsButtonGlyphRatio = 0.6f;

    /// <summary>
    /// 设置按钮的字形码位：U+E713（<c>Segoe MDL2 Assets</c> 的 "Setting"，
    /// Windows 系统设置同款齿轮——粗环 + 8 枚宽方齿 + 中心点）。
    /// <para>2026-12-14 宿主定稿：早期用的 U+2699（⚙，Segoe UI Symbol）齿细、环薄，
    /// 32px 下像太阳、与主题切换按钮撞形态；用户指定要 Windows 设置那种宽方齿齿轮，
    /// 改用 E713。</para>
    /// </summary>
    public const string SettingsGlyphChar = "\uE713";

    /// <summary>
    /// 设置按钮的字形字体：<c>Segoe MDL2 Assets</c>（Win10+ 自带图标字）。
    /// 显式指定，不依赖宿主全局字体回退（私有区码位不能靠回退，回退不到就显示方框）。
    /// </summary>
    public const string SettingsGlyphFontFamily = "Segoe MDL2 Assets";

    /// <summary>
    /// 设置按钮的字号（px，16）：MDL2 图标字形的墨迹约为字号的 0.87，
    /// 16px → 约 14px 齿轮，在 32px 圆壳里与旧版顶栏观感一致
    /// （比 U+2699 的 15px 字形更大、齿更宽，正是用户指定样式）。
    /// </summary>
    public const float SettingsGlyphFontSize = 16f;
}
