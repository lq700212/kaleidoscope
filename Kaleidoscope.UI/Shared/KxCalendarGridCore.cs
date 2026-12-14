// =========================================================================
// KxCalendarGridCore：日期时间选择控件的"日历 + 格式化"平台无关内核
//                   （V1.11.0 / V2.8.0 新增，跨栈共享）
//
// 【为什么要有这一层】WinForms 与 WPF 各画一份 42 格日历，但"哪 42 天、谁算本月、
//   谁是今天、谁被选中、月份标题怎么写、底部预览怎么拼"必须完全一致——
//   这类日期逻辑只要有第二份实现，必然出现"WinForms 能选到下月 1 日、WPF 不能"
//   这种查不出来的差异。故全部收进本文件：
//     · Build：从"当月 1 日所在周的周日"起连续 42 天（跨月首尾也画，灰显）；
//     · FormatMonthLabel / FormatFooter / FormatDisplay：三处文案的唯一模板；
//     · Combine / Clamp / NormalizeMonth：日期与时分拼装、越界夹取。
//   平台层只负责把 KxCalendarCell 画成格子、把点击换算成"选了哪一天"。
//
// 【42 格固定、6 行恒定】卡片高度是常量；如果按"当月周数"动态 4~6 行，
//   切换月份时卡片会忽高忽低，下拉弹层会跳。跨月的首尾日期也显示（灰色），
//   这既保证行数恒定，也符合 Windows 系统日历/Excel 的通行做法。
//
// 【星期从"日"开始】与 Windows 系统日历一致（周日在前）。若现场要求周一起始，
//   改 WeekHeader 返回顺序 + FirstCellDate 的取整算法要同步改，两栈自动跟随。
//
// 【线程】纯静态、纯函数（只依赖 DateTime），任意线程可调用。
// =========================================================================

using System;

namespace Kaleidoscope.UI;

/// <summary>
/// 一个日格的显示状态（两栈共用的最小数据单元）。
/// <para>【为什么是只读结构体】42 格每帧重建，结构体数组零分配压力；
/// 只读避免平台层"顺手改一格"导致另一栈看到的不是同一份数据。</para>
/// </summary>
public readonly struct KxCalendarCell
{
    /// <summary>本格代表的日期（含跨月首尾）。</summary>
    public readonly DateTime Day;

    /// <summary>是否属于当前显示月份（false = 跨月灰日期）。</summary>
    public readonly bool InMonth;

    /// <summary>是否选中（品牌色实心）。</summary>
    public readonly bool IsSelected;

    /// <summary>是否今天（品牌色描边，不填充）。</summary>
    public readonly bool IsToday;

    /// <summary>构造。</summary>
    public KxCalendarCell(DateTime day, bool inMonth, bool isSelected, bool isToday)
    {
        Day = day;
        InMonth = inMonth;
        IsSelected = isSelected;
        IsToday = isToday;
    }
}

/// <summary>
/// 日期选择卡片的跨栈共享内核（日历网格 + 文案 + 日期拼装）。
/// </summary>
public static class KxCalendarGridCore
{
    // =====================================================================
    // 1. 网格常量
    // =====================================================================

    /// <summary>每行 7 天（周日在前）。</summary>
    public const int Columns = 7;

    /// <summary>固定 6 行（跨月首尾也占位，卡片高度恒定）。</summary>
    public const int Rows = 6;

    /// <summary>格子总数 = 42。</summary>
    public const int CellCount = Columns * Rows;

    /// <summary>星期表头文字（索引 0 = 周日）。</summary>
    private static readonly string[] WeekHeaderTexts = { "日", "一", "二", "三", "四", "五", "六" };

    /// <summary>星期表头文字（0=周日 … 6=周六）。返回值不可修改。</summary>
    public static string WeekHeader(int index)
    {
        if (index < 0) index = 0;
        if (index > 6) index = 6;
        return WeekHeaderTexts[index];
    }

    // =====================================================================
    // 2. 网格计算
    // =====================================================================

    /// <summary>把任意日期归一到"该月 1 日"（月份视图的基准）。</summary>
    public static DateTime NormalizeMonth(DateTime value)
    {
        return new DateTime(value.Year, value.Month, 1);
    }

    /// <summary>
    /// 当月 1 日所在周的周日（42 格的第一格）。
    /// <para>例：2026-12-01 是周二 → 第一格 = 2026-11-29（周日）。</para>
    /// </summary>
    public static DateTime FirstCellDate(DateTime viewMonth)
    {
        DateTime first = NormalizeMonth(viewMonth);
        int lead = (int)first.DayOfWeek;   // DayOfWeek：周日=0 … 周六=6
        return first.AddDays(-lead);
    }

    /// <summary>
    /// 重算 42 个日格。
    /// </summary>
    /// <param name="viewMonth">当前显示的月份（只取年月）</param>
    /// <param name="selectedDate">已选日期（只取日期部分）</param>
    /// <param name="today">"今天"的日期（只取日期部分；由宿主传入，方便测试）</param>
    /// <returns>长度恒为 42 的数组，顺序为从左到右、从上到下。</returns>
    public static KxCalendarCell[] Build(DateTime viewMonth, DateTime selectedDate, DateTime today)
    {
        DateTime month = NormalizeMonth(viewMonth);
        DateTime first = FirstCellDate(month);
        DateTime selected = selectedDate.Date;
        DateTime todayDate = today.Date;

        var cells = new KxCalendarCell[CellCount];
        for (int i = 0; i < CellCount; i++)
        {
            DateTime day = first.AddDays(i);
            bool inMonth = day.Month == month.Month && day.Year == month.Year;
            cells[i] = new KxCalendarCell(
                day,
                inMonth,
                day.Date == selected,
                day.Date == todayDate);
        }
        return cells;
    }

    /// <summary>
    /// 点击某个跨月日期后，视图应切换到哪个月。
    /// <para>点本月日期返回原视图；点首尾补位的日期则切到那个月——
    /// 与 Windows 日历"点灰日期直接跳月"的交互一致。</para>
    /// </summary>
    public static DateTime MonthAfterClick(DateTime viewMonth, DateTime clicked)
    {
        return NormalizeMonth(clicked);
    }

    // =====================================================================
    // 3. 文案模板（两栈共用，禁止平台层各写一套）
    // =====================================================================

    /// <summary>月份标题：<c>2026 年 12 月</c>。</summary>
    public static string FormatMonthLabel(DateTime viewMonth)
    {
        return viewMonth.Year + " 年 " + viewMonth.Month + " 月";
    }

    /// <summary>
    /// 底部当前值预览：<c>2026-12-11  14:30</c>。
    /// <para>【为什么用短横线而不是"年月日"】底部左侧宽度约 178px（440 宽卡片 -
    /// 按钮组 226 - 左右留白），"2026年12月10日 00:00" 会超宽被裁；短横线版本
    /// 在 8pt 下刚好放下（IrisVision 实测定稿）。</para>
    /// </summary>
    public static string FormatFooter(DateTime date, int hour, int minute)
    {
        return date.ToString("yyyy-MM-dd") + "  "
               + ClampHour(hour).ToString("00") + ":" + ClampMinute(minute).ToString("00");
    }

    /// <summary>
    /// 输入框显示文本：<c>2026/12/11 14:30</c>；空值返回 null（由控件显示占位文案）。
    /// <para>【为什么是斜杠】输入框宽度紧（190px），`yyyy/MM/dd HH:mm` 比中文
    /// "2026年12月11日 14:30" 短一截，且与项目里报表明细的时间列同一写法。</para>
    /// </summary>
    public static string? FormatDisplay(DateTime? value, string format = "yyyy/MM/dd HH:mm")
    {
        if (!value.HasValue) return null;
        if (string.IsNullOrEmpty(format)) format = "yyyy/MM/dd HH:mm";
        return value.Value.ToString(format);
    }

    // =====================================================================
    // 4. 日期 / 时分拼装与夹紧
    // =====================================================================

    /// <summary>把"日期 + 时 + 分"拼成 DateTime（秒恒 0，与选择器口径一致）。</summary>
    public static DateTime Combine(DateTime date, int hour, int minute)
    {
        return new DateTime(date.Year, date.Month, date.Day, ClampHour(hour), ClampMinute(minute), 0);
    }

    /// <summary>
    /// 把值夹到 [min, max]（闭区间）。
    /// <para>【为什么必须在写回前夹】宿主可能设了 MinValue/MaxValue，
    /// 越界直接赋值会抛 ArgumentOutOfRangeException（WinForms 尤其严）。</para>
    /// </summary>
    public static DateTime Clamp(DateTime value, DateTime? min, DateTime? max)
    {
        if (min.HasValue && value < min.Value) return min.Value;
        if (max.HasValue && value > max.Value) return max.Value;
        return value;
    }

    /// <summary>夹紧用的小时（把 min/max 的时分也算进去时按需调用）。</summary>
    public static int ClampHour(int value)
    {
        return Math.Max(0, Math.Min(23, value));
    }

    /// <summary>夹紧用的分钟。</summary>
    public static int ClampMinute(int value)
    {
        return Math.Max(0, Math.Min(59, value));
    }
}
