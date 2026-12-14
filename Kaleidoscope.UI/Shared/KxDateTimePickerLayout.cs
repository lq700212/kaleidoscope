// =========================================================================
// KxDateTimePickerLayout：日期时间选择控件的"卡片布局常量"（V1.11.0 / V2.8.0）
//
// 【为什么布局常量也要共享】用户要求"WinForms 和 WPF 统一样式"。外观一致不只是
//   配色一致——卡片的宽高、日历与表盘的比例、底部按钮行的高度如果两栈各写一套，
//   同一块屏幕上看就是"两个软件"。故把整张卡片的几何全部收进本文件：
//
//   卡片（440 × 309，圆角 12，四周留白 14 给投影）
//   ┌───────────────────────────────────────────────────────────┐
//   │  2026 年 12 月                   14 : 30                  │ ← HeadHeight 46
//   │  ‹  日 一 二 三 四 五 六  ›         时   分                │
//   │  ┌───────────────────────┐   ╭───────────────────╮        │
//   │  │  29 30  1  2  3  4  5 │   │       12          │        │
//   │  │   6  7  8  9 10 11 12 │   │   23 ·    · 13    │        │ ← 日历 210×224
//   │  │  13 14 15 16 17 18 19 │   │ 22 ·  ╭──╮  · 14  │        │   表盘 186×186
//   │  │  20 21 22 23 24 25 26 │   │ 21 ·  │14│  · 15  │        │
//   │  │  27 28 29 30 31  1  2 │   │ 20 ·  ╰──╯  · 16  │        │
//   │  │   3  4  5  6  7  8  9 │   │   19 ·    · 17    │        │
//   │  └───────────────────────┘   │       18          │        │
//   │  ────────────────────────────╰───────────────────╯────────│ ← 分隔线
//   │  2026-12-11  14:30              今天   现在   [完成]       │ ← BottomHeight 32
//   └───────────────────────────────────────────────────────────┘
//
//   【为什么日历区高 224 而不是 178】月份标题行（46）画在日历控件内部，
//   与右侧"14 : 30"大字同一水平线；这样左右两列顶对齐，视觉才稳。
//
//   【为什么右列比左列高 8px】表盘 186 + 头顶 46 = 232，日历 224，卡片主体
//   取更高者 232；表盘底缘比日历底缘低 8px，视觉上下沉一点，与 IrisVision
//   定稿图一致（IrisVision V2.18.62 实测尺寸）。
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

    /// <summary>顶行高度（月份标题 / 时分大字 / 时·分小标签）。</summary>
    public const int HeadHeight = 46;

    /// <summary>主体与底行之间的垂直间距（分隔线上下各一份）。</summary>
    public const int BodyGap = 8;

    /// <summary>底部按钮行高度。</summary>
    public const int BottomHeight = 32;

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

    /// <summary>表盘边长（正方形，186 与 IrisVision 定稿一致）。</summary>
    public const int DialSize = 186;

    // ---- 两列之间 ----

    /// <summary>日历与表盘之间的水平间距。</summary>
    public const int ColumnGap = 16;

    // ---- 整卡（由上面常量推导，禁止另写数字） ----

    /// <summary>卡片宽度 = 14 + 210 + 16 + 186 + 14 = 440。</summary>
    public const int CardWidth = CardPad * 2 + CalendarWidth + ColumnGap + DialSize;

    /// <summary>主体高度 = 顶行 46 + 表盘 186 = 232（比日历 224 高 8）。</summary>
    public const int BodyHeight = HeadHeight + DialSize;

    /// <summary>卡片高度 = 14 + 232 + 8 + 1 + 8 + 32 + 14 = 309。</summary>
    public const int CardHeight = CardPad + BodyHeight + BodyGap + 1 + BodyGap + BottomHeight + CardPad;

    /// <summary>底部按钮行上方的分隔线 Y（相对卡片顶）。</summary>
    public const int DividerY = CardPad + BodyHeight + BodyGap;

    /// <summary>底部按钮行的 Y（相对卡片顶）。</summary>
    public const int BottomY = DividerY + 1 + BodyGap;

    /// <summary>表盘左缘 X（相对卡片左）。</summary>
    public const int DialX = CardPad + CalendarWidth + ColumnGap;

    /// <summary>表盘顶 Y（相对卡片顶，与日历星期头同高）。</summary>
    public const int DialY = CardPad + HeadHeight;

    /// <summary>日历控件左缘 X。</summary>
    public const int CalendarX = CardPad;

    /// <summary>日历控件顶 Y。</summary>
    public const int CalendarY = CardPad;

    /// <summary>日格子区域左上角（相对卡片）：月份行 + 星期头之后。</summary>
    public const int DayGridY = CalendarY + HeadHeight + WeekHeaderHeight;

    /// <summary>底部按钮组宽 = 今天 56 + 8 + 现在 56 + 8 + 完成 74 = 202。</summary>
    public const int BottomButtonsWidth = 202;

    /// <summary>底部按钮组的左缘 X = 卡宽 - 留白 - 组宽 = 224。</summary>
    public const int BottomButtonsX = CardWidth - CardPad - BottomButtonsWidth;

    /// <summary>底部预览文字最大宽（由按钮组左缘反推，绝不与按钮重叠）。</summary>
    public const int FooterTextMaxWidth = BottomButtonsX - CardPad - 8;

    // ---- 输入框 ----

    /// <summary>输入框高度（与项目其它输入框统一 40）。</summary>
    public const int FieldHeight = 40;

    /// <summary>右侧日历图标按钮区宽度。</summary>
    public const int FieldIconWidth = 34;

    /// <summary>输入框圆角半径（8 = 项目输入框口径）。</summary>
    public const int FieldCornerRadius = 8;

    /// <summary>输入框内文字左内距。</summary>
    public const int FieldTextIndent = 11;
}
