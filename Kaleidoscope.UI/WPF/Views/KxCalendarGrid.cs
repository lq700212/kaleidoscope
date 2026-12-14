// =========================================================================
// KxCalendarGrid：WPF 日历网格（月份标题 + 星期表头 + 42 日格）
//                  V2.8.0 新增，与 WinForms 版同源
//
// 【干什么】日期时间选择卡片左半边那块日历：
//   ┌───────────────────────┐
//   │ ‹    2026 年 12 月  › │  ← 月份行（高 46，左右箭头各 24 宽）
//   │  日 一 二 三 四 五 六  │  ← 星期表头（高 22，周六日弱化）
//   │  29 30  1  2  3  4  5 │
//   │   6  7  8  9 10 11 12 │  ← 42 格固定 6 行（跨月灰显）
//   │   ...                 │
//   └───────────────────────┘
//   尺寸取自 <see cref="KxDateTimePickerLayout"/>（210 × 224），不要再缩放。
//
// 【和 WinForms 版的关系】"哪 42 天、谁算本月、谁是今天/选中、标题怎么写"
//   全部来自 `Shared/KxCalendarGridCore.cs`；本类只做 DrawingContext 绘制与命中。
//
// 【零主题键】所有颜色是依赖属性（默认浅色安全值），宿主传本项目主题 Brush。
//
// 【怎么接】
//   <ui:KxCalendarGrid Width="210" Height="224"
//                      SelectedDate="{Binding ...}"
//                      AccentBrush="{DynamicResource PrimaryBrush}"
//                      ForeBrush="{DynamicResource FgBrush}"
//                      MutedBrush="{DynamicResource MutedBrush}"
//                      SurfaceBrush="{DynamicResource PanelBrush}"
//                      SelectedDateChanged="OnDateChanged"/>
//
// 【线程】UI 线程。
// =========================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// 日历网格（WPF 版）：月份标题 + 左右切月 + 星期表头 + 42 日格。
/// <para>42 格计算与文案模板走 <see cref="KxCalendarGridCore"/>（与 WinForms 同源）。</para>
/// </summary>
public sealed class KxCalendarGrid : FrameworkElement
{
    // =====================================================================
    // 依赖属性
    // =====================================================================

    /// <summary>当前显示的月份（只取年月）。</summary>
    public static readonly DependencyProperty ViewMonthProperty = DependencyProperty.Register(
        nameof(ViewMonth), typeof(DateTime), typeof(KxCalendarGrid),
        new FrameworkPropertyMetadata(
            KxCalendarGridCore.NormalizeMonth(DateTime.Today),
            FrameworkPropertyMetadataOptions.AffectsRender,
            OnViewMonthChanged, CoerceViewMonth));

    /// <summary>已选日期（只取日期部分）。</summary>
    public static readonly DependencyProperty SelectedDateProperty = DependencyProperty.Register(
        nameof(SelectedDate), typeof(DateTime), typeof(KxCalendarGrid),
        new FrameworkPropertyMetadata(
            DateTime.Today,
            FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnSelectedDateChanged, CoerceDate));

    /// <summary>主色（选中日格 / 今天描边 / 箭头悬停）。</summary>
    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(Brush), typeof(KxCalendarGrid),
        new FrameworkPropertyMetadata(Brushes.MediumPurple, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>正文色。</summary>
    public static readonly DependencyProperty ForeBrushProperty = DependencyProperty.Register(
        nameof(ForeBrush), typeof(Brush), typeof(KxCalendarGrid),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>弱化色（周末 / 跨月 / 星期表头 / 箭头）。</summary>
    public static readonly DependencyProperty MutedBrushProperty = DependencyProperty.Register(
        nameof(MutedBrush), typeof(Brush), typeof(KxCalendarGrid),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>卡片底色（悬停填充 = 底色 + 主色 14%）。</summary>
    public static readonly DependencyProperty SurfaceBrushProperty = DependencyProperty.Register(
        nameof(SurfaceBrush), typeof(Brush), typeof(KxCalendarGrid),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>日期格字体（不传则用控件尺寸推算，21 号字 ≈ 13px）。</summary>
    public static readonly DependencyProperty CellFontSizeProperty = DependencyProperty.Register(
        nameof(CellFontSize), typeof(double), typeof(KxCalendarGrid),
        new FrameworkPropertyMetadata(13.0, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>用户选了某一天（含点跨月日期自动跳月）。</summary>
    public event EventHandler? SelectedDateChanged;

    /// <summary>月份视图变了（点箭头或点跨月日期）。</summary>
    public event EventHandler? ViewMonthChanged;

    // =====================================================================
    // 状态
    // =====================================================================

    /// <summary>悬停的格下标（-1 = 无）。只在变化时重绘。</summary>
    private int _hoverCell = -1;

    /// <summary>是否悬停在"上一月"箭头。</summary>
    private bool _hoverPrev;

    /// <summary>是否悬停在"下一月"箭头。</summary>
    private bool _hoverNext;

    /// <summary>字体（按字号重建）。</summary>
    private Typeface _typeface = new(
        new FontFamily("Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    /// <summary>上次构建字体用的字号（判重）。</summary>
    private double _typefaceSize = -1;

    /// <summary>是否加粗字体（月份标题用）。</summary>
    private Typeface _typefaceBold = new(
        new FontFamily("Microsoft YaHei UI"),
        FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);

    /// <summary>构造：可聚焦 + 手型光标。</summary>
    public KxCalendarGrid()
    {
        Focusable = true;
        FocusVisualStyle = null;
        Cursor = Cursors.Hand;
    }

    // =====================================================================
    // 属性包装 / 校验
    // =====================================================================

    /// <summary>当前显示的月份。</summary>
    public DateTime ViewMonth
    {
        get => (DateTime)GetValue(ViewMonthProperty);
        set => SetValue(ViewMonthProperty, value);
    }

    /// <summary>已选日期。</summary>
    public DateTime SelectedDate
    {
        get => (DateTime)GetValue(SelectedDateProperty);
        set => SetValue(SelectedDateProperty, value);
    }

    /// <summary>主色。</summary>
    public Brush AccentBrush
    {
        get => (Brush)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    /// <summary>正文色。</summary>
    public Brush ForeBrush
    {
        get => (Brush)GetValue(ForeBrushProperty);
        set => SetValue(ForeBrushProperty, value);
    }

    /// <summary>弱化色。</summary>
    public Brush MutedBrush
    {
        get => (Brush)GetValue(MutedBrushProperty);
        set => SetValue(MutedBrushProperty, value);
    }

    /// <summary>卡片底色。</summary>
    public Brush SurfaceBrush
    {
        get => (Brush)GetValue(SurfaceBrushProperty);
        set => SetValue(SurfaceBrushProperty, value);
    }

    /// <summary>日期格字号。</summary>
    public double CellFontSize
    {
        get => (double)GetValue(CellFontSizeProperty);
        set => SetValue(CellFontSizeProperty, value);
    }

    private static object CoerceViewMonth(DependencyObject d, object baseValue)
    {
        return KxCalendarGridCore.NormalizeMonth((DateTime)baseValue);
    }

    private static object CoerceDate(DependencyObject d, object baseValue)
    {
        return ((DateTime)baseValue).Date;
    }

    private static void OnViewMonthChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((KxCalendarGrid)d).ViewMonthChanged?.Invoke(d, EventArgs.Empty);
    }

    private static void OnSelectedDateChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        // 由代码赋值也要通知（宿主可能双向绑定）
        // 但用户点选时控件自己回写本属性，避免重复触发：内部用 _suppress 抑制。
        var cal = (KxCalendarGrid)d;
        if (cal._suppressSelectedEvent) return;
        cal.SelectedDateChanged?.Invoke(d, EventArgs.Empty);
    }

    /// <summary>内部回写值时抑制一次事件（用户点选已经在点击处通知过了）。</summary>
    private bool _suppressSelectedEvent;

    // =====================================================================
    // 公开操作
    // =====================================================================

    /// <summary>切到上 / 下一个月（delta = -1 / +1）。</summary>
    public void ShiftMonth(int delta)
    {
        if (delta == 0) return;
        ViewMonth = ViewMonth.AddMonths(delta);
    }

    /// <summary>把视图切到某个日期所在月份并选中它（点【今天】/【现在】时用）。</summary>
    public void GoTo(DateTime date)
    {
        ViewMonth = KxCalendarGridCore.NormalizeMonth(date);
        SetSelectedSilently(date.Date);
        SelectedDateChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>静默写选中日期（不发事件）。</summary>
    private void SetSelectedSilently(DateTime date)
    {
        _suppressSelectedEvent = true;
        try { SelectedDate = date.Date; }
        finally { _suppressSelectedEvent = false; }
    }

    // =====================================================================
    // 布局 / 绘制
    // =====================================================================

    /// <summary>"上一月"箭头区域。</summary>
    private static Rect PrevArrowRect
    {
        get { return new Rect(0, 0, 24, KxDateTimePickerLayout.HeadHeight); }
    }

    /// <summary>"下一月"箭头区域。</summary>
    private static Rect NextArrowRect
    {
        get
        {
            return new Rect(
                KxDateTimePickerLayout.CalendarWidth - 24, 0, 24, KxDateTimePickerLayout.HeadHeight);
        }
    }

    /// <summary>某个日格的矩形（供绘制与命中测试共用）。</summary>
    public static Rect CellRect(int index)
    {
        int row = index / KxCalendarGridCore.Columns;
        int col = index % KxCalendarGridCore.Columns;
        return new Rect(
            col * KxDateTimePickerLayout.CellWidth,
            KxDateTimePickerLayout.HeadHeight + KxDateTimePickerLayout.WeekHeaderHeight
                + row * KxDateTimePickerLayout.CellHeight,
            KxDateTimePickerLayout.CellWidth,
            KxDateTimePickerLayout.CellHeight);
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));

        EnsureTypeface();

        // ── ① 月份标题 + 左右箭头 ──
        double titleLeft = 24;
        double titleWidth = KxDateTimePickerLayout.CalendarWidth - 48;
        DrawText(dc, KxCalendarGridCore.FormatMonthLabel(ViewMonth),
            new Rect(titleLeft, 0, titleWidth, KxDateTimePickerLayout.HeadHeight),
            CellFontSize + 1.5, ForeBrush, true, TextAlignment.Center);

        DrawArrow(dc, PrevArrowRect, true, _hoverPrev);
        DrawArrow(dc, NextArrowRect, false, _hoverNext);

        // ── ② 星期表头 ──
        for (int i = 0; i < KxCalendarGridCore.Columns; i++)
        {
            var r = new Rect(i * KxDateTimePickerLayout.CellWidth,
                KxDateTimePickerLayout.HeadHeight,
                KxDateTimePickerLayout.CellWidth,
                KxDateTimePickerLayout.WeekHeaderHeight);
            Brush fore = (i == 0 || i == 6) ? MutedBrush : ForeBrush;
            DrawText(dc, KxCalendarGridCore.WeekHeader(i), r, CellFontSize - 2, fore, false, TextAlignment.Center);
        }

        // ── ③ 42 个日格 ──
        KxCalendarCell[] cells = KxCalendarGridCore.Build(ViewMonth, SelectedDate, DateTime.Today);
        for (int i = 0; i < cells.Length; i++)
        {
            DrawCell(dc, CellRect(i), cells[i], i == _hoverCell);
        }
    }

    /// <summary>按字号重建字体（尺寸变化小于 0.25 不重建）。</summary>
    private void EnsureTypeface()
    {
        double size = CellFontSize;
        if (Math.Abs(size - _typefaceSize) < 0.25) return;
        _typefaceSize = size;

        // 字体族跟随 WPF 默认（系统 UI 字体），与项目正文一致
        FontFamily family = SystemFonts.MessageFontFamily;
        _typeface = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        _typefaceBold = new Typeface(family, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    }

    /// <summary>画一个日格（选中 / 悬停 / 今天 / 非本月四态）。</summary>
    private void DrawCell(DrawingContext dc, Rect bounds, KxCalendarCell cell, bool hover)
    {
        Rect r = new(bounds.X + 2, bounds.Y + 2, bounds.Width - 4, bounds.Height - 4);
        if (r.Width > 4 && r.Height > 4)
        {
            if (cell.IsSelected)
            {
                dc.DrawGeometry(AccentBrush, null, RoundedRect(r, 6));
            }
            else if (hover)
            {
                var fill = new SolidColorBrush(Mix(GetColor(SurfaceBrush), GetColor(AccentBrush), 0.14));
                TryFreeze(fill);
                dc.DrawGeometry(fill, null, RoundedRect(r, 6));
            }
            else if (cell.IsToday)
            {
                var pen = new Pen(AccentBrush, 1);
                TryFreeze(pen);
                dc.DrawGeometry(null, pen, RoundedRect(r, 6));
            }
        }

        Brush fore = cell.IsSelected ? Brushes.White : (cell.InMonth ? ForeBrush : MutedBrush);
        DrawText(dc, cell.Day.Day.ToString(CultureInfo.InvariantCulture), bounds,
            _typefaceSize, fore, false, TextAlignment.Center);
    }

    /// <summary>画月份切换箭头（自绘 V 形，不用 "‹"/"›" 字符）。</summary>
    private void DrawArrow(DrawingContext dc, Rect bounds, bool prev, bool hover)
    {
        if (hover)
        {
            Rect hr = new(bounds.X + 3, bounds.Y + 3, bounds.Width - 6, bounds.Height - 6);
            if (hr.Width > 4 && hr.Height > 4)
            {
                var fill = new SolidColorBrush(Mix(GetColor(SurfaceBrush), GetColor(AccentBrush), 0.14));
                TryFreeze(fill);
                dc.DrawGeometry(fill, null, RoundedRect(hr, 6));
            }
        }

        double cx = bounds.X + bounds.Width / 2;
        double cy = bounds.Y + bounds.Height / 2;
        const double half = 4;
        const double depth = 3;

        var geo = new StreamGeometry();
        using (StreamGeometryContext ctx = geo.Open())
        {
            ctx.BeginFigure(new Point(prev ? cx + depth : cx - depth, cy - half), false, false);
            ctx.LineTo(new Point(prev ? cx - depth : cx + depth, cy), true, false);
            ctx.LineTo(new Point(prev ? cx + depth : cx - depth, cy + half), true, false);
        }
        TryFreeze(geo);

        var pen = new Pen(hover ? AccentBrush : MutedBrush, 1.6)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        TryFreeze(pen);
        dc.DrawGeometry(null, pen, geo);
    }

    /// <summary>圆角矩形几何。</summary>
    private static Geometry RoundedRect(Rect rect, double radius)
    {
        var geo = new RectangleGeometry(rect, radius, radius);
        TryFreeze(geo);
        return geo;
    }

    /// <summary>画一段文字（矩形内居中对齐）。</summary>
    private void DrawText(DrawingContext dc, string text, Rect rect, double emSize,
        Brush brush, bool bold, TextAlignment align)
    {
        if (emSize < 5) emSize = 5;
        Typeface tf = bold ? _typefaceBold : _typeface;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            tf, emSize, brush, dpi);

        double x = rect.X + (rect.Width - ft.Width) / 2;
        double y = rect.Y + (rect.Height - ft.Height) / 2;
        dc.DrawText(ft, new Point(x, y));
    }

    /// <summary>两色线性混合。</summary>
    private static Color Mix(Color a, Color b, double k)
    {
        if (k < 0) k = 0;
        if (k > 1) k = 1;
        return Color.FromArgb(a.A,
            (byte)(a.R + (b.R - a.R) * k),
            (byte)(a.G + (b.G - a.G) * k),
            (byte)(a.B + (b.B - a.B) * k));
    }

    /// <summary>从 Brush 取纯色（渐变取首色）。</summary>
    private static Color GetColor(Brush brush)
    {
        if (brush is SolidColorBrush scb) return scb.Color;
        if (brush is GradientBrush gb && gb.GradientStops.Count > 0) return gb.GradientStops[0].Color;
        return Colors.Gray;
    }

    /// <summary>尝试冻结（不可冻结时静默跳过）。</summary>
    private static void TryFreeze(Freezable f)
    {
        try { f.Freeze(); } catch (InvalidOperationException) { }
    }

    // =====================================================================
    // 鼠标
    // =====================================================================

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        Point p = e.GetPosition(this);

        bool prev = PrevArrowRect.Contains(p);
        bool next = NextArrowRect.Contains(p);
        int cell = prev || next ? -1 : HitCell(p);

        if (cell == _hoverCell && prev == _hoverPrev && next == _hoverNext) return;
        _hoverCell = cell;
        _hoverPrev = prev;
        _hoverNext = next;
        Cursor = prev || next || cell >= 0 ? Cursors.Hand : Cursors.Arrow;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverCell < 0 && !_hoverPrev && !_hoverNext) return;
        _hoverCell = -1;
        _hoverPrev = false;
        _hoverNext = false;
        Cursor = Cursors.Arrow;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        Point p = e.GetPosition(this);

        if (PrevArrowRect.Contains(p))
        {
            ShiftMonth(-1);
            e.Handled = true;
            return;
        }
        if (NextArrowRect.Contains(p))
        {
            ShiftMonth(1);
            e.Handled = true;
            return;
        }

        int index = HitCell(p);
        if (index < 0) return;

        KxCalendarCell[] cells = KxCalendarGridCore.Build(ViewMonth, SelectedDate, DateTime.Today);
        KxCalendarCell cell = cells[index];

        if (!cell.InMonth)
        {
            // 点跨月补位日期：直接跳到那个月（与 Windows 系统日历一致）
            SetSelectedSilently(cell.Day.Date);
            ViewMonth = KxCalendarGridCore.MonthAfterClick(ViewMonth, cell.Day);
            SelectedDateChanged?.Invoke(this, EventArgs.Empty);
        }
        else
        {
            SetSelectedSilently(cell.Day.Date);
            SelectedDateChanged?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
        }
        e.Handled = true;
    }

    /// <summary>屏幕坐标 → 日格下标（不在日格区返回 -1）。</summary>
    private static int HitCell(Point p)
    {
        double top = KxDateTimePickerLayout.HeadHeight + KxDateTimePickerLayout.WeekHeaderHeight;
        if (p.Y < top) return -1;

        int col = (int)(p.X / KxDateTimePickerLayout.CellWidth);
        int row = (int)((p.Y - top) / KxDateTimePickerLayout.CellHeight);
        if (col < 0 || col >= KxCalendarGridCore.Columns) return -1;
        if (row < 0 || row >= KxCalendarGridCore.Rows) return -1;
        return row * KxCalendarGridCore.Columns + col;
    }
}
