// =========================================================================
// KxDateTimePickerLayout：日期时间选择控件的"卡片布局常量"（V1.11.0 / V2.8.0 新增，V1.12.0 / V2.9.0 放大卡片）
//
// 【为什么布局常量也要共享】用户要求"WinForms 和 WPF 统一样式"。外观一致不只是
//   配色一致——卡片的宽高、日历与表盘的比例、底部按钮行的高度如果两栈各写一套，
//   同一块屏幕上看就是"两个软件"。故把整张卡片的几何全部收进本文件：
//
//   卡片（464 × 333，圆角 12，四周留白 14 给投影）
//   ┌───────────────────────────────────────────────────────────────┐
//   │  2026 年 12 月                  10 : 30                       │ ← HeadHeight 46
//   │  ‹  日 一 二 三 四 五 六  ›          下午                      │
//   │  ┌───────────────────────┐       ╭───────────────────╮        │
//   │  │  29 30  1  2  3  4  5 │       │        12         │        │
//   │  │   6  7  8  9 10 11 12 │       │  11            1  │        │ ← 日历 210×224
//   │  │  13 14 15 16 17 18 19 │       │ 10       │      2  │        │   表盘 210×210
//   │  │  20 21 22 23 24 25 26 │       │   9      ╵     3  │        │
//   │  │  27 28 29 30 31  1  2 │       │     8   7   6     │        │
//   │  │   3  4  5  6  7  8  9 │       │   5      4        │        │
//   │  └───────────────────────┘       ╰───────────────────╯        │
//   │  ──────────────────────────────────────────────────────────── │ ← 分隔线
//   │  2026-12-14  10:30                    今天   现在               │ ← BottomHeight 32
//   └───────────────────────────────────────────────────────────────┘
//
//   【底部为什么没有「完成」按钮】选择即生效（点日期 / 拖表盘都立刻写回宿主），
//   「完成」只是收起弹层、与点外部或 Esc 完全等价，留着会让人误以为"要点它才算数"。
//   故底部只保留「今天」「现在」两个辅助键；收起 = 点卡片外部 / Esc。
//
//   【为什么日历区高 224 而不是 178】月份标题行（46）画在日历控件内部，
//   与右侧"10 : 30"大字同一水平线；这样左右两列顶对齐，视觉才稳。
//
//   【为什么右列比左列高 32px】表盘 210 + 头顶 46 = 256，日历 224，卡片主体
//   取更高者 256；表盘底缘比日历底缘低 32px，视觉上下沉一点，与 IrisVision
//   定稿图一致（IrisVision V2.18.62 实测尺寸；表盘放大后差值同步变大）。
//
//   【表盘口径（2026-12-14 用户反馈后重做）】只有一组 1~12 数字 + 60 根刻度，
//   时针（短粗）与分针（长细）同时显示、直接拖着走；顶部大字是 12 小时制，
//   下方「上午 / 下午」标签可点击翻转。上午/下午的主要操作是"把时针拖转一圈"
//   （跨 12 点自动翻转、转两圈到次日），与真实钟表一致。
//
// 【怎么改】调尺寸只改本文件，两栈同步生效；改完必须两栈各截一张图并排目检。
// =========================================================================

namespace Kaleidoscope.UI;

/// <summary>
/// 日期时间选择卡片 + 输入框的布局常量（两栈唯一事实来源）。
/// </summary>
public static class KxDateTimePickerLayout
{
    // ---- 卡片 ----

    /// <summary>卡片四周留白（给投影；Popup 本身还要再留 14 的外层 Padding）。</summary>
    public const int CardPad = 14;

    /// <summary>顶行高度（月份标题 / 12 小时制大字 / 上午下午标签）。</summary>
    public const int HeadHeight = 46;

    /// <summary>主体与底行之间的垂直间距（分隔线上下各一份）。</summary>
    public const int BodyGap = 8;

    /// <summary>底部按钮行高度。</summary>
    public const int BottomHeight = 32;

    /// <summary>
    /// 底部按钮圆角半径（与输入框同口径 8）。
    /// <para>两栈必须同值：WPF 用它作 <c>Border.CornerRadius</c>，WinForms 用它作
    /// <c>KxPillButton.PillRadius</c>；不一致会出现"两个软件"的观感差。</para>
    /// </summary>
    public const int BottomButtonCornerRadius = 8;

    /// <summary>卡片圆角半径。</summary>
    public const int CardCornerRadius = 12;

    // ---- 日历 ----

    /// <summary>日历区宽度（7 列 × 30）。</summary>
    public const int CalendarWidth = 210;

    /// <summary>日格宽（7 列正好 210）。</summary>
    public const int CellWidth = 30;

    /// <summary>日格高（6 行 = 156）。</summary>
    public const int CellHeight = 26;

    /// <summary>星期表头行高。</summary>
    public const int WeekHeaderHeight = 22;

    /// <summary>日历控件总高 = 月份行 46 + 星期头 22 + 6×26 = 224。</summary>
    public const int CalendarHeight = HeadHeight + WeekHeaderHeight + KxCalendarGridCore.Rows * CellHeight;

    // ---- 时钟 ----

    /// <summary>表盘边长（正方形；2026-12-14 由 186 放大到 210——双针 + 刻度需要更大盘面）。</summary>
    public const int DialSize = 210;

    /// <summary>
    /// 顶部 12 小时制大字的字号（px）。与 46 高顶行、186 宽表盘列对齐。
    /// </summary>
    public const int BigFontSize = 22;

    /// <summary>「上午 / 下午」标签字号（px）。</summary>
    public const int TagFontSize = 10;

    // ---- 两列之间 ----

    /// <summary>日历与表盘之间的水平间距。</summary>
    public const int ColumnGap = 16;

    // ---- 整卡（由上面常量推导，禁止另写数字） ----

    /// <summary>卡片宽度 = 14 + 210 + 16 + 210 + 14 = 464。</summary>
    public const int CardWidth = CardPad * 2 + CalendarWidth + ColumnGap + DialSize;

    /// <summary>主体高度 = 顶行 46 + 表盘 210 = 256（比日历 224 高 32）。</summary>
    public const int BodyHeight = HeadHeight + DialSize;

    /// <summary>卡片高度 = 14 + 256 + 8 + 1 + 8 + 32 + 14 = 333。</summary>
    public const int CardHeight = CardPad + BodyHeight + BodyGap + 1 + BodyGap + BottomHeight + CardPad;

    /// <summary>底部按钮行上方的分隔线 Y（相对卡片顶）。</summary>
    public const int DividerY = CardPad + BodyHeight + BodyGap;

    /// <summary>底部按钮行的 Y（相对卡片顶）。</summary>
    public const int BottomY = DividerY + 1 + BodyGap;

    /// <summary>表盘左缘 X（相对卡片左）。</summary>
    public const int DialX = CardPad + CalendarWidth + ColumnGap;

    /// <summary>表盘顶 Y（相对卡片顶，顶行之后）。</summary>
    public const int DialY = CardPad + HeadHeight;

    /// <summary>日历控件左缘 X。</summary>
    public const int CalendarX = CardPad;

    /// <summary>日历控件顶 Y。</summary>
    public const int CalendarY = CardPad;

    /// <summary>日格子区域左上角（相对卡片）：月份行 + 星期头之后。</summary>
    public const int DayGridY = CalendarY + HeadHeight + WeekHeaderHeight;

    /// <summary>底部按钮组宽 = 今天 56 + 8 + 现在 56 = 120（无「完成」键，选择即生效）。</summary>
    public const int BottomButtonsWidth = 120;

    /// <summary>底部按钮组的左缘 X = 卡宽 - 留白 - 组宽 = 330。</summary>
    public const int BottomButtonsX = CardWidth - CardPad - BottomButtonsWidth;

    /// <summary>底部预览文字最大宽（由按钮组左缘反推，绝不与按钮重叠）。</summary>
    public const int FooterTextMaxWidth = BottomButtonsX - CardPad - 8;

    // ---- 输入框 ----

    /// <summary>
    /// 输入框预置宽度（两栈默认值）：`yyyy/MM/dd HH:mm` 在 13~15px 字号下完整显示。
    /// <para>【用户口径 2026-12-14】"直接预置一个调好的值，有需要可以动态改"——
    /// 两栈控件的构造函数都把它设为默认 Width；宿主想让输入框更宽/更窄时，
    /// 在 XAML/C# 里显式赋 Width 即可覆盖（本地值优先级高于构造默认值）。</para>
    /// </summary>
    public const int FieldDefaultWidth = 190;

    /// <summary>输入框高度（与项目其它输入框统一 40）。</summary>
    public const int FieldHeight = 40;

    /// <summary>右侧日历图标按钮区宽度。</summary>
    public const int FieldIconWidth = 34;

    /// <summary>输入框圆角半径（8 = 项目输入框口径）。</summary>
    public const int FieldCornerRadius = 8;

    /// <summary>输入框内文字左内距。</summary>
    public const int FieldTextIndent = 11;
}
