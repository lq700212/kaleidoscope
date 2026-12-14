// =========================================================================
// KxCalendarGrid：WinForms 日历网格（月份标题 + 星期表头 + 42 日格）
//                  V1.11.0 新增，与 WPF 版同源
//
// 【干什么】日期时间选择卡片左半边那块日历：
//   ┌───────────────────────┐
//   │ ‹    2026 年 12 月  › │  ← 月份行（高 46，左右箭头各 24 宽）
//   │  日 一 二 三 四 五 六  │  ← 星期表头（高 22，周六日弱化）
//   │  29 30  1  2  3  4  5 │
//   │   6  7  8  9 10 11 12 │  ← 42 格固定 6 行（跨月灰显）
//   │   ...                 │
//   └───────────────────────┘
//   总体 210 × 224（7×30 / 6×26 / 表头 22 / 月份行 46，常量见
//   Shared/KxDateTimePickerLayout.cs）。
//
// 【为什么 42 格固定】卡片高度是常量；按当月周数动态 4~6 行会让下拉卡片忽高忽低。
//   跨月首尾也显示（灰色），点灰日期直接跳月——与 Windows 系统日历同手感。
//
// 【和 WPF 版的关系】"哪 42 天、谁算本月、谁是今天/选中"全部来自
//   `Shared/KxCalendarGridCore.cs`；本类只负责把 KxCalendarCell 画成格子并处理鼠标。
//
// 【怎么接】
//     var cal = new KxCalendarGrid();
//     cal.SelectedDateChanged += (s, e) => { DateTime d = cal.SelectedDate; };
//     cal.ViewMonthChanged    += (s, e) => { /* 需要时刷新外部月份标题 */ };
//
// 【线程】UI 线程构造与使用。
// =========================================================================

using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 日历网格（WinForms 版）：月份标题 + 左右切月 + 星期表头 + 42 日格。
/// <para>尺寸由 <see cref="KxDateTimePickerLayout"/> 决定（210 × 224），
/// 放进日期时间选择卡片时不要再缩放。</para>
/// </summary>
[ToolboxItem(false)]
public sealed class KxCalendarGrid : Control
{
    // ── 状态 ──
    private DateTime _viewMonth = KxCalendarGridCore.NormalizeMonth(DateTime.Today);
    private DateTime _selectedDate = DateTime.Today;
    private int _hoverCell = -1;
    private bool _hoverPrev;
    private bool _hoverNext;

    // ── 字体（自建副本，Dispose 释放；绝不 Dispose 宿主字体） ──
    private Font? _fontMonth;
    private Font? _fontWeek;
    private bool _fontsBuilt;

    // ── 主题 ──
    private bool _themeHooked;

    // ── 悬停重绘节流：鼠标在同格内移动不重绘 ──
    private int _paintedHoverCell = -1;
    private bool _paintedHoverPrev;
    private bool _paintedHoverNext;

    /// <summary>主色（选中日格 / 今天描边 / 箭头悬停）。为 null 时取主题 Accent。</summary>
    public Color? AccentColor { get; set; }

    /// <summary>正文色。为 null 时取主题 Fore。</summary>
    public Color? ForeColorOverride { get; set; }

    /// <summary>弱化色（周末 / 跨月 / 星期表头）。为 null 时取主题 Muted。</summary>
    public Color? MutedColor { get; set; }

    /// <summary>当前显示的月份（只取年月，赋值时归一到 1 日）。</summary>
    [Category("Kx"), Description("当前显示的月份（只取年月）。")]
    public DateTime ViewMonth
    {
        get { return _viewMonth; }
        set
        {
            DateTime v = KxCalendarGridCore.NormalizeMonth(value);
            if (v == _viewMonth) return;
            _viewMonth = v;
            Invalidate();
            RaiseViewMonthChanged();
        }
    }

    /// <summary>已选日期（只取日期部分）。</summary>
    [Category("Kx"), Description("已选日期（只取日期部分）。")]
    public DateTime SelectedDate
    {
        get { return _selectedDate; }
        set
        {
            DateTime v = value.Date;
            if (v == _selectedDate) return;
            _selectedDate = v;
            Invalidate();
            RaiseSelectedDateChanged();
        }
    }

    /// <summary>用户点了某个日格（参数为新选中日期）。</summary>
    public event EventHandler? SelectedDateChanged;

    /// <summary>月份视图变了（点箭头切月，或点跨月日期自动跳月）。</summary>
    public event EventHandler? ViewMonthChanged;

    /// <summary>构造：自绘 + 双缓冲 + 字体 + 主题订阅。</summary>
    public KxCalendarGrid()
    {
        SetStyle(ControlStyles.UserPaint
                 | ControlStyles.AllPaintingInWmPaint
                 | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw, true);
        BackColor = KxThemeTokens.Get(KxToken.PanelBg);
        Cursor = Cursors.Default;
        EnsureFonts();
    }

    // =====================================================================
    // 公开操作
    // =====================================================================

    /// <summary>切到上 / 下一个月（delta = -1 / +1）。</summary>
    public void ShiftMonth(int delta)
    {
        if (delta == 0) return;
        ViewMonth = _viewMonth.AddMonths(delta);
    }

    /// <summary>把视图切到某个日期所在的月份，并选中它（宿主点【今天】/【现在】时用）。</summary>
    public void GoTo(DateTime date)
    {
        DateTime month = KxCalendarGridCore.NormalizeMonth(date);
        bool monthChanged = month != _viewMonth;
        _viewMonth = month;
        _selectedDate = date.Date;
        Invalidate();
        if (monthChanged) RaiseViewMonthChanged();
        RaiseSelectedDateChanged();
    }

    /// <summary>日期格索引对应的矩形（供宿主做自动化/测试命中，也用于内部绘制）。</summary>
    public Rectangle CellBounds(int index)
    {
        int row = index / KxCalendarGridCore.Columns;
        int col = index % KxCalendarGridCore.Columns;
        return new Rectangle(
            col * KxDateTimePickerLayout.CellWidth,
            KxDateTimePickerLayout.HeadHeight + KxDateTimePickerLayout.WeekHeaderHeight
                + row * KxDateTimePickerLayout.CellHeight,
            KxDateTimePickerLayout.CellWidth,
            KxDateTimePickerLayout.CellHeight);
    }

    // =====================================================================
    // 主题 / 字体
    // =====================================================================

    /// <summary>从 KxThemeTokens 重新取色。</summary>
    public void RefreshTheme()
    {
        BackColor = KxThemeTokens.Get(KxToken.PanelBg);
        Invalidate();
    }

    private Color Accent
    {
        get { return AccentColor ?? KxThemeTokens.Get(KxToken.Accent); }
    }

    private Color Fore
    {
        get { return ForeColorOverride ?? KxThemeTokens.Get(KxToken.Fore); }
    }

    private Color Muted
    {
        get { return MutedColor ?? KxThemeTokens.Get(KxToken.Muted); }
    }

    private Color Surface
    {
        get { return KxThemeTokens.Get(KxToken.PanelBg); }
    }

    /// <summary>按比例混色（k=0 返回 base，k=1 返回 tint）。</summary>
    private static Color Blend(Color baseColor, Color tint, float k)
    {
        if (k < 0f) k = 0f;
        if (k > 1f) k = 1f;
        return Color.FromArgb(
            baseColor.A,
            (int)(baseColor.R + (tint.R - baseColor.R) * k),
            (int)(baseColor.G + (tint.G - baseColor.G) * k),
            (int)(baseColor.B + (tint.B - baseColor.B) * k));
    }

    /// <summary>按宿主字体重建"月份标题 / 星期表头"两个自建字体副本。</summary>
    private void EnsureFonts()
    {
        if (_fontsBuilt) return;
        _fontsBuilt = true;

        Font? oldMonth = _fontMonth;
        Font? oldWeek = _fontWeek;
        try
        {
            float basePt = Font.SizeInPoints;
            _fontMonth = new Font(Font.FontFamily, Math.Max(9f, basePt + 0.5f), FontStyle.Bold);
            _fontWeek = new Font(Font.FontFamily, Math.Max(7.5f, basePt - 1f), FontStyle.Regular);
        }
        finally
        {
            try { oldMonth?.Dispose(); } catch { }
            try { oldWeek?.Dispose(); } catch { }
        }
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _fontsBuilt = false;
        EnsureFonts();
        Invalidate();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_themeHooked) return;
        _themeHooked = true;
        KxThemeTokens.Changed += OnThemeTokensChanged;
    }

    private void OnThemeTokensChanged(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(RefreshTheme)); } catch { /* 句柄销毁竞态，忽略 */ }
            return;
        }
        RefreshTheme();
    }

    private void RaiseSelectedDateChanged()
    {
        EventHandler? h = SelectedDateChanged;
        if (h == null) return;
        try { h(this, EventArgs.Empty); } catch { }
    }

    private void RaiseViewMonthChanged()
    {
        EventHandler? h = ViewMonthChanged;
        if (h == null) return;
        try { h(this, EventArgs.Empty); } catch { }
    }

    // =====================================================================
    // 绘制
    // =====================================================================

    private Rectangle PrevArrowRect
    {
        get { return new Rectangle(0, 0, 24, KxDateTimePickerLayout.HeadHeight); }
    }

    private Rectangle NextArrowRect
    {
        get
        {
            return new Rectangle(
                KxDateTimePickerLayout.CalendarWidth - 24, 0, 24, KxDateTimePickerLayout.HeadHeight);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        EnsureFonts();
        if (_fontMonth == null || _fontWeek == null) return;

        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // 自绘控件红线：先铺底色
        using (var back = new SolidBrush(BackColor))
        {
            g.FillRectangle(back, ClientRectangle);
        }

        // ── ① 月份标题 + 左右箭头 ──
        Rectangle titleRect = new Rectangle(
            24, 0, KxDateTimePickerLayout.CalendarWidth - 48, KxDateTimePickerLayout.HeadHeight);
        TextRenderer.DrawText(g, KxCalendarGridCore.FormatMonthLabel(_viewMonth), _fontMonth,
            titleRect, Fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

        DrawArrow(g, PrevArrowRect, true, _hoverPrev);
        DrawArrow(g, NextArrowRect, false, _hoverNext);

        // ── ② 星期表头 ──
        int weekTop = KxDateTimePickerLayout.HeadHeight;
        for (int i = 0; i < KxCalendarGridCore.Columns; i++)
        {
            var headRect = new Rectangle(
                i * KxDateTimePickerLayout.CellWidth, weekTop,
                KxDateTimePickerLayout.CellWidth, KxDateTimePickerLayout.WeekHeaderHeight);
            Color fore = (i == 0 || i == 6) ? Muted : Fore;
            TextRenderer.DrawText(g, KxCalendarGridCore.WeekHeader(i), _fontWeek, headRect, fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        // ── ③ 42 个日格 ──
        KxCalendarCell[] cells = KxCalendarGridCore.Build(_viewMonth, _selectedDate, DateTime.Today);
        for (int i = 0; i < cells.Length; i++)
        {
            DrawCell(g, CellBounds(i), cells[i], i == _hoverCell);
        }
    }

    /// <summary>画一个日格（选中 / 悬停 / 今天 / 非本月四态）。</summary>
    private void DrawCell(Graphics g, Rectangle bounds, KxCalendarCell cell, bool hover)
    {
        Rectangle r = Rectangle.Inflate(bounds, -2, -2);
        if (r.Width > 4 && r.Height > 4)
        {
            if (cell.IsSelected)
            {
                using (GraphicsPath p = KxRoundPath.InnerPath(r, false, 6))
                using (var b = new SolidBrush(Accent))
                {
                    g.FillPath(b, p);
                }
            }
            else if (hover)
            {
                using (GraphicsPath p = KxRoundPath.InnerPath(r, false, 6))
                using (var b = new SolidBrush(Blend(Surface, Accent, 0.14f)))
                {
                    g.FillPath(b, p);
                }
            }
            else if (cell.IsToday)
            {
                using (GraphicsPath p = KxRoundPath.InnerPath(Rectangle.Inflate(r, -1, -1), false, 6))
                using (var pen = new Pen(Accent, 1f))
                {
                    g.DrawPath(pen, p);
                }
            }
        }

        Color fore = cell.IsSelected
            ? Color.White
            : (cell.InMonth ? Fore : Muted);

        TextRenderer.DrawText(g, cell.Day.Day.ToString(), Font, bounds, fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    /// <summary>画月份切换箭头（自绘线段，不用 "‹"/"›" 字符——部分雅黑版本字形偏小/缺失）。</summary>
    private void DrawArrow(Graphics g, Rectangle bounds, bool prev, bool hover)
    {
        if (hover)
        {
            Rectangle hr = Rectangle.Inflate(bounds, -3, -3);
            if (hr.Width > 4 && hr.Height > 4)
            {
                using (GraphicsPath p = KxRoundPath.InnerPath(hr, false, 6))
                using (var b = new SolidBrush(Blend(Surface, Accent, 0.14f)))
                {
                    g.FillPath(b, p);
                }
            }
        }

        int cx = bounds.X + bounds.Width / 2;
        int cy = bounds.Y + bounds.Height / 2;
        const int half = 4;
        const int depth = 3;
        Point[] pts = prev
            ? new[]
              {
                  new Point(cx + depth, cy - half),
                  new Point(cx - depth, cy),
                  new Point(cx + depth, cy + half),
              }
            : new[]
              {
                  new Point(cx - depth, cy - half),
                  new Point(cx + depth, cy),
                  new Point(cx - depth, cy + half),
              };

        using (var pen = new Pen(hover ? Accent : Muted, 1.6f))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            g.DrawLines(pen, pts);
        }
    }

    // =====================================================================
    // 鼠标
    // =====================================================================

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        bool prev = PrevArrowRect.Contains(e.Location);
        bool next = NextArrowRect.Contains(e.Location);
        int cell = prev || next ? -1 : HitCell(e.Location);

        // 只在"悬停目标真的变了"时重绘，避免鼠标一动就整块刷新
        if (cell == _paintedHoverCell && prev == _paintedHoverPrev && next == _paintedHoverNext) return;
        _paintedHoverCell = cell;
        _paintedHoverPrev = prev;
        _paintedHoverNext = next;
        _hoverCell = cell;
        _hoverPrev = prev;
        _hoverNext = next;
        Cursor = prev || next || cell >= 0 ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_paintedHoverCell < 0 && !_paintedHoverPrev && !_paintedHoverNext) return;
        _paintedHoverCell = -1;
        _paintedHoverPrev = false;
        _paintedHoverNext = false;
        _hoverCell = -1;
        _hoverPrev = false;
        _hoverNext = false;
        Cursor = Cursors.Default;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;

        if (PrevArrowRect.Contains(e.Location))
        {
            ShiftMonth(-1);
            return;
        }
        if (NextArrowRect.Contains(e.Location))
        {
            ShiftMonth(1);
            return;
        }

        int index = HitCell(e.Location);
        if (index < 0) return;

        KxCalendarCell[] cells = KxCalendarGridCore.Build(_viewMonth, _selectedDate, DateTime.Today);
        KxCalendarCell cell = cells[index];

        _selectedDate = cell.Day.Date;
        if (!cell.InMonth)
        {
            // 点跨月补位日期：直接跳到那个月（与 Windows 系统日历一致）
            _viewMonth = KxCalendarGridCore.MonthAfterClick(_viewMonth, cell.Day);
            Invalidate();
            RaiseViewMonthChanged();
            RaiseSelectedDateChanged();
            return;
        }

        Invalidate();
        RaiseSelectedDateChanged();
    }

    /// <summary>屏幕坐标 → 日格索引（不在日格区返回 -1）。</summary>
    private int HitCell(Point p)
    {
        int top = KxDateTimePickerLayout.HeadHeight + KxDateTimePickerLayout.WeekHeaderHeight;
        if (p.Y < top) return -1;

        int col = p.X / KxDateTimePickerLayout.CellWidth;
        int row = (p.Y - top) / KxDateTimePickerLayout.CellHeight;
        if (col < 0 || col >= KxCalendarGridCore.Columns) return -1;
        if (row < 0 || row >= KxCalendarGridCore.Rows) return -1;
        return row * KxCalendarGridCore.Columns + col;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_themeHooked)
            {
                _themeHooked = false;
                try { KxThemeTokens.Changed -= OnThemeTokensChanged; } catch { }
            }
            try { _fontMonth?.Dispose(); } catch { }
            try { _fontWeek?.Dispose(); } catch { }
            _fontMonth = null;
            _fontWeek = null;
        }
        base.Dispose(disposing);
    }
}
