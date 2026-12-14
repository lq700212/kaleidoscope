// =========================================================================
// KxDateTimePicker：WinForms 日期 + 时钟 一体选择框（V1.11.0 新增）
//
// 【用户需求（2026-12-14，原话）】
//   "把这两个日期选择框加宽；点击整个输入框弹出一个下拉选择框，里面既有日历
//    也有时钟，可以选具体时间。" —— 这就是本控件。
//
// 【长什么样】
//   输入框（高 40，圆角 8，右侧日历图标）：
//   ┌──────────────────────────────────┐
//   │ 2026/12/11 14:30             [▦] │  ← 点框内任意位置都打开
//   └──────────────────────────────────┘
//   下拉卡片（440×309，日历 + 时钟表盘，见 Shared/KxDateTimePickerLayout.cs）：
//   左日历、右表盘；顶部"14 : 30"两个大字可点（切换正在编辑时还是分）；
//   底部「今天」「现在」「完成」。
//
// 【交互口径（与 WPF 版完全一致）】
//   · **即时生效**：点日期/拖表盘/点今天现在，值立刻写回并触发 ValueChanged，
//     不搞"确定才提交"——筛选条件改一半点外部收起，用户会以为改了其实没改；
//   · 「今天」只改日期，「现在」日期与时分一起取当前时间；
//   · Esc / 点外部收起；「完成」只是收起。
//
// 【为什么弹层是独立 Form 而不是 Panel】
//   下拉要盖住宿主的其它控件（尤其 Grid/DataGrid 边缘），WinForms 里只有独立
//   顶层窗口能稳定盖住；与项目里下拉菜单同一套范式（无边框 + Region 圆角 +
//   CS_DROPSHADOW 系统投影 + Deactivate 关闭）。
//
// 【怎么接】
//     var picker = new KxDateTimePicker { Width = 190, Value = DateTime.Today };
//     picker.ValueChanged += (s, e) => { DateTime? v = picker.Value; };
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
/// 日期 + 时钟 一体选择框（WinForms 版）。
/// <para>点击整个输入框打开下拉卡片：左边日历、右边圆形时钟表盘。</para>
/// <para>值即时生效（<see cref="ValueChanged"/>），不区分"确定/取消"。</para>
/// </summary>
[ToolboxItem(true)]
public class KxDateTimePicker : Control
{
    // ── 状态 ──
    private DateTime? _value;
    private bool _popupOpen;
    private bool _focused;

    // ── 主题 ──
    private bool _themeHooked;

    // ── 字体（自建副本，Dispose 释放） ──
    private Font? _fontText;
    private bool _fontBuilt;

    /// <summary>当前值；为 null 时显示 <see cref="PlaceholderText"/>。</summary>
    [Category("Kx"), Description("当前日期时间；null 显示占位文案。")]
    public DateTime? Value
    {
        get { return _value; }
        set
        {
            DateTime? v = value;
            if (v.HasValue)
            {
                v = KxCalendarGridCore.Clamp(v.Value, MinValue, MaxValue);
                // 与选择器交互口径一致：秒恒为 0
                v = new DateTime(v.Value.Year, v.Value.Month, v.Value.Day,
                    v.Value.Hour, v.Value.Minute, 0);
            }
            if (Nullable.Equals(v, _value)) return;
            _value = v;
            Invalidate();
            RaiseValueChanged();
        }
    }

    /// <summary>显示格式（默认 <c>yyyy/MM/dd HH:mm</c>）。</summary>
    [Category("Kx"), Description("输入框显示格式。")]
    public string DisplayFormat { get; set; } = "yyyy/MM/dd HH:mm";

    /// <summary>空值时的占位文案。</summary>
    [Category("Kx"), Description("空值时的占位文案。")]
    public string PlaceholderText { get; set; } = "选择日期时间";

    /// <summary>允许的最小值（null = 不限制）。</summary>
    [Category("Kx"), Description("允许的最小值；null 不限制。")]
    public DateTime? MinValue { get; set; }

    /// <summary>允许的最大值（null = 不限制）。</summary>
    [Category("Kx"), Description("允许的最大值；null 不限制。")]
    public DateTime? MaxValue { get; set; }

    /// <summary>主色（描边 / 图标悬停）。为 null 时取主题 Accent。</summary>
    public Color? AccentColor { get; set; }

    /// <summary>下拉卡片当前是否打开。</summary>
    [Browsable(false)]
    public bool IsPopupOpen
    {
        get { return _popupOpen; }
    }

    /// <summary>值变化（用户点选 / 宿主赋值）。</summary>
    public event EventHandler? ValueChanged;

    /// <summary>下拉打开 / 收起（宿主可在打开时收起同排的其它下拉）。</summary>
    public event EventHandler? PopupOpened;
    /// <summary>下拉收起。</summary>
    public event EventHandler? PopupClosed;

    /// <summary>构造：自绘 + 可聚焦 + 主题订阅。</summary>
    public KxDateTimePicker()
    {
        SetStyle(ControlStyles.UserPaint
                 | ControlStyles.AllPaintingInWmPaint
                 | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw
                 | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        Height = KxDateTimePickerLayout.FieldHeight;
        Width = 190;
        BackColor = KxThemeTokens.Get(KxToken.InputBg);
        AccessibleRole = AccessibleRole.Text;
    }

    // =====================================================================
    // 主题 / 字体
    // =====================================================================

    private Color Accent
    {
        get { return AccentColor ?? KxThemeTokens.Get(KxToken.Accent); }
    }

    /// <summary>从 KxThemeTokens 重新取色（主题切换后自动调用）。</summary>
    public void RefreshTheme()
    {
        BackColor = KxThemeTokens.Get(KxToken.InputBg);
        Invalidate();
    }

    private void EnsureFonts()
    {
        if (_fontBuilt) return;
        _fontBuilt = true;
        Font? old = _fontText;
        try
        {
            _fontText = new Font(Font.FontFamily, Math.Max(9f, Font.SizeInPoints + 0.5f), FontStyle.Regular);
        }
        finally
        {
            try { old?.Dispose(); } catch { }
        }
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _fontBuilt = false;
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

    private void RaiseValueChanged()
    {
        EventHandler? h = ValueChanged;
        if (h == null) return;
        try { h(this, EventArgs.Empty); } catch { }
    }

    // =====================================================================
    // 绘制输入框
    // =====================================================================

    protected override void OnPaint(PaintEventArgs e)
    {
        EnsureFonts();
        if (_fontText == null) return;

        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Rectangle bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        int radius = KxDateTimePickerLayout.FieldCornerRadius;

        // 底色 + 描边（打开 / 聚焦时描边换主色）
        using (GraphicsPath path = KxRoundPath.InnerPath(bounds, false, radius))
        {
            using (var back = new SolidBrush(KxThemeTokens.Get(KxToken.InputBg)))
            {
                g.FillPath(back, path);
            }
            Color border = (_popupOpen || _focused)
                ? Accent
                : KxThemeTokens.Get(KxToken.InputBorder);
            using (var pen = new Pen(border, 1f))
            {
                g.DrawPath(pen, path);
            }
        }

        // 文本（空值显示占位）
        string? text = KxCalendarGridCore.FormatDisplay(_value, DisplayFormat);
        bool empty = string.IsNullOrEmpty(text);
        Rectangle textRect = new Rectangle(
            KxDateTimePickerLayout.FieldTextIndent, 0,
            Width - KxDateTimePickerLayout.FieldTextIndent - KxDateTimePickerLayout.FieldIconWidth,
            Height);
        TextRenderer.DrawText(g, empty ? PlaceholderText : text, _fontText, textRect,
            empty ? KxThemeTokens.Get(KxToken.Muted) : KxThemeTokens.Get(KxToken.Fore),
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPrefix);

        // 右侧日历图标（与 WPF 版同一组线条）
        int iconLeft = Width - KxDateTimePickerLayout.FieldIconWidth;
        float ix = iconLeft + 9f;
        float iy = Height / 2f - 7.5f;
        using (var pen = new Pen(KxThemeTokens.Get(KxToken.Muted), 1.4f))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            g.DrawRectangle(pen, ix + 0.5f, iy + 2.5f, 14f, 12f);      // 日历框
            g.DrawLine(pen, ix + 0.5f, iy + 6.5f, ix + 14.5f, iy + 6.5f); // 表头横线
            g.DrawLine(pen, ix + 4f, iy + 0.5f, ix + 4f, iy + 4f);     // 左挂钩
            g.DrawLine(pen, ix + 11f, iy + 0.5f, ix + 11f, iy + 4f);   // 右挂钩
        }
    }

    // =====================================================================
    // 交互
    // =====================================================================

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        // 在 MouseUp 打开：StaysOpen=False 类下拉若在 MouseDown 打开，容易被同一次点击收掉
        TogglePopup();
    }

    protected override void OnEnter(EventArgs e)
    {
        base.OnEnter(e);
        _focused = true;
        Invalidate();
    }

    protected override void OnLeave(EventArgs e)
    {
        base.OnLeave(e);
        _focused = false;
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Enter:
            case Keys.Space:
            case Keys.Down:
                return true;
        }
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.Down)
        {
            e.Handled = true;
            TogglePopup();
        }
    }

    /// <summary>打开 / 收起下拉卡片（用户点整框或键盘回车都走这里）。</summary>
    public void TogglePopup()
    {
        if (_popupOpen)
        {
            ClosePopup();
            return;
        }
        if (!IsHandleCreated) return;

        var popup = new KxDateTimePickerPopup(this);
        _popupOpen = true;
        Invalidate();
        RaisePopupOpened();

        popup.FormClosed += (s, e) =>
        {
            _popupOpen = false;
            Invalidate();
            RaisePopupClosed();
        };
        popup.ShowAnchored();
    }

    /// <summary>收起下拉（若开着）。</summary>
    public void ClosePopup()
    {
        KxDateTimePickerPopup.CloseFor(this);
    }

    private void RaisePopupOpened()
    {
        EventHandler? h = PopupOpened;
        if (h == null) return;
        try { h(this, EventArgs.Empty); } catch { }
    }

    private void RaisePopupClosed()
    {
        EventHandler? h = PopupClosed;
        if (h == null) return;
        try { h(this, EventArgs.Empty); } catch { }
    }

    /// <summary>弹层写回值（弹层内部每次变化都调，宿主立即拿到新值）。</summary>
    private void ApplyPopupValue(DateTime value)
    {
        Value = value;
    }

    // =====================================================================
    // 弹层（独立无边框 Form）
    // =====================================================================

    /// <summary>
    /// 日期 + 时钟 下拉卡片。用法：<c>new KxDateTimePickerPopup(host).ShowAnchored()</c>。
    /// <para>内部状态与宿主值双向同步：用户每次点日期/拖表盘都立即写回宿主。</para>
    /// </summary>
    private sealed class KxDateTimePickerPopup : Form
    {
        /// <summary>每个日期框当前打开的卡片（弱键表，控件释放后自动消失）。</summary>
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<KxDateTimePicker, KxDateTimePickerPopup> OpenCards
            = new System.Runtime.CompilerServices.ConditionalWeakTable<KxDateTimePicker, KxDateTimePickerPopup>();

        private readonly KxDateTimePicker _host;
        private readonly KxCalendarGrid _cal;
        private readonly KxClockDial _dial;
        private readonly Label _lblHourBig;
        private readonly Label _lblMinuteBig;
        private readonly Label _lblHourTag;
        private readonly Label _lblMinuteTag;
        private readonly Label _lblColon;
        private readonly Label _lblFooter;

        private bool _editingHour = true;
        private bool _syncing;
        private bool _closing;

        private Font? _fontBig;
        private Font? _fontHint;

        /// <summary>该日期框的卡片是否打开（供宿主/探针查询）。</summary>
        public static bool IsOpenFor(KxDateTimePicker host)
        {
            if (host == null) return false;
            if (!OpenCards.TryGetValue(host, out KxDateTimePickerPopup? f)) return false;
            return f != null && !f.IsDisposed && f.Visible;
        }

        /// <summary>关闭指定日期框的卡片（若开着）。</summary>
        public static void CloseFor(KxDateTimePicker host)
        {
            if (host == null) return;
            if (!OpenCards.TryGetValue(host, out KxDateTimePickerPopup? f)) return;
            try { if (f != null && !f.IsDisposed) f.CloseSafely(); } catch { }
        }

        public KxDateTimePickerPopup(KxDateTimePicker host)
        {
            _host = host;

            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            ShowIcon = false;
            MinimizeBox = false;
            MaximizeBox = false;
            ControlBox = false;
            KeyPreview = true;
            AutoScaleMode = AutoScaleMode.None;
            MinimumSize = new Size(1, 1);   // 破系统 136px 最小跟踪宽度（无边框窗坑）
            Font = host.Font;               // 借用引用：绝不 Dispose 宿主字体
            ClientSize = new Size(KxDateTimePickerLayout.CardWidth, KxDateTimePickerLayout.CardHeight);
            BackColor = KxThemeTokens.Get(KxToken.PanelBg);
            DoubleBuffered = true;

            // Region 与绘制路径必须完全一致（库口径见 KxRoundPath.OuterRegion 头注释），
            // 直接用 OuterRegion 生成，不要自己 AddEllipse 拼圆角。
            Region = KxRoundPath.OuterRegion(
                ClientSize.Width, ClientSize.Height, false, KxDateTimePickerLayout.CardCornerRadius);

            DateTime v = host.Value ?? DateTime.Now;
            v = new DateTime(v.Year, v.Month, v.Day, v.Hour, v.Minute, 0);

            // ── 左：日历（自带月份标题 + 箭头） ──
            _cal = new KxCalendarGrid
            {
                Bounds = new Rectangle(
                    KxDateTimePickerLayout.CalendarX,
                    KxDateTimePickerLayout.CalendarY,
                    KxDateTimePickerLayout.CalendarWidth,
                    KxDateTimePickerLayout.CalendarHeight),
                ViewMonth = KxCalendarGridCore.NormalizeMonth(v),
                SelectedDate = v.Date,
            };
            _cal.SelectedDateChanged += (s, e) => OnCalendarChanged();
            Controls.Add(_cal);

            // ── 右：时分大字（点哪个编辑哪个） ──
            int dialX = KxDateTimePickerLayout.DialX;
            int colW = KxDateTimePickerLayout.DialSize;
            const int bigW = 46;
            const int colonW = 14;
            const int bigNumH = 30;
            const int bigTagH = 16;
            int bigTotal = bigW * 2 + colonW;
            int bigLeft = dialX + (colW - bigTotal) / 2;
            int headY = KxDateTimePickerLayout.CardPad;

            _fontBig = new Font(Font.FontFamily, Math.Max(16f, Font.SizeInPoints + 8f), FontStyle.Bold);
            _fontHint = new Font(Font.FontFamily, Math.Max(7.5f, Font.SizeInPoints - 1f), FontStyle.Regular);

            _lblHourBig = MakeBigLabel("00", bigLeft, headY, bigW, bigNumH);
            _lblHourBig.Click += (s, e) => SetEditing(true);
            Controls.Add(_lblHourBig);

            _lblColon = new Label
            {
                AutoSize = false,
                Text = ":",
                TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new Rectangle(bigLeft + bigW, headY, colonW, bigNumH),
                BackColor = KxThemeTokens.Get(KxToken.PanelBg),
                ForeColor = KxThemeTokens.Get(KxToken.Muted),
                Font = _fontBig,
            };
            Controls.Add(_lblColon);

            _lblMinuteBig = MakeBigLabel("00", bigLeft + bigW + colonW, headY, bigW, bigNumH);
            _lblMinuteBig.Click += (s, e) => SetEditing(false);
            Controls.Add(_lblMinuteBig);

            _lblHourTag = MakeTagLabel("时", bigLeft, headY + bigNumH, bigW, bigTagH);
            _lblHourTag.Click += (s, e) => SetEditing(true);
            Controls.Add(_lblHourTag);

            _lblMinuteTag = MakeTagLabel("分", bigLeft + bigW + colonW, headY + bigNumH, bigW, bigTagH);
            _lblMinuteTag.Click += (s, e) => SetEditing(false);
            Controls.Add(_lblMinuteTag);

            // ── 右：时钟表盘 ──
            _dial = new KxClockDial
            {
                Bounds = new Rectangle(
                    KxDateTimePickerLayout.DialX,
                    KxDateTimePickerLayout.DialY,
                    KxDateTimePickerLayout.DialSize,
                    KxDateTimePickerLayout.DialSize),
                Hour = v.Hour,
                Minute = v.Minute,
                Mode = KxDialMode.Hour,
            };
            _dial.ValueChanged += (s, e) => OnDialChanged();
            Controls.Add(_dial);

            // ── 底部：当前值预览 + 今天 / 现在 / 完成 ──
            int bottomY = KxDateTimePickerLayout.BottomY;
            _lblFooter = new Label
            {
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft,
                Bounds = new Rectangle(
                    KxDateTimePickerLayout.CardPad, bottomY,
                    KxDateTimePickerLayout.FooterTextMaxWidth,
                    KxDateTimePickerLayout.BottomHeight),
                BackColor = KxThemeTokens.Get(KxToken.PanelBg),
                ForeColor = KxThemeTokens.Get(KxToken.Muted),
                Font = _fontHint,
            };
            Controls.Add(_lblFooter);

            int btnX = KxDateTimePickerLayout.BottomButtonsX;
            const int gap = 8;
            const int btnTodayW = 56;
            const int btnNowW = 56;
            const int btnDoneW = 74;
            const int btnY = 0;   // 相对 bottomY
            Button btnToday = MakeButton("今天", false,
                new Rectangle(btnX, bottomY + btnY, btnTodayW, KxDateTimePickerLayout.BottomHeight));
            btnToday.Click += (s, e) => OnTodayClicked();
            Controls.Add(btnToday);

            Button btnNow = MakeButton("现在", false,
                new Rectangle(btnX + btnTodayW + gap, bottomY + btnY, btnNowW, KxDateTimePickerLayout.BottomHeight));
            btnNow.Click += (s, e) => OnNowClicked();
            Controls.Add(btnNow);

            Button btnDone = MakeButton("完成", true,
                new Rectangle(btnX + btnTodayW + gap + btnNowW + gap, bottomY + btnY,
                    btnDoneW, KxDateTimePickerLayout.BottomHeight));
            btnDone.Click += (s, e) => CloseSafely();
            Controls.Add(btnDone);

            SetEditing(true);
            RefreshBigText();
            RefreshFooter();

            Deactivate += (s, e) => { if (!_closing) CloseSafely(); };
            FormClosed += (s, e) =>
            {
                try { _fontBig?.Dispose(); } catch { }
                try { _fontHint?.Dispose(); } catch { }
                _fontBig = null;
                _fontHint = null;
                try { OpenCards.Remove(_host); } catch { }
            };
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) { e.Handled = true; CloseSafely(); }
                else if (e.KeyCode == Keys.Enter) { e.Handled = true; CloseSafely(); }
            };

            try { OpenCards.Remove(host); } catch { }
            try { OpenCards.Add(host, this); } catch { }
        }

        /// <summary>无边框窗的系统投影（CS_DROPSHADOW）；Region 圆角之外不会再画方角。</summary>
        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x00020000;   // CS_DROPSHADOW
                return cp;
            }
        }

        // ---- 控件工厂 ----

        private Label MakeBigLabel(string text, int x, int y, int w, int h)
        {
            return new Label
            {
                AutoSize = false,
                Text = text,
                TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new Rectangle(x, y, w, h),
                BackColor = KxThemeTokens.Get(KxToken.PanelBg),
                ForeColor = KxThemeTokens.Get(KxToken.Accent),
                Font = _fontBig,
                Cursor = Cursors.Hand,
            };
        }

        private Label MakeTagLabel(string text, int x, int y, int w, int h)
        {
            return new Label
            {
                AutoSize = false,
                Text = text,
                TextAlign = ContentAlignment.MiddleCenter,
                Bounds = new Rectangle(x, y, w, h),
                BackColor = KxThemeTokens.Get(KxToken.PanelBg),
                ForeColor = KxThemeTokens.Get(KxToken.Muted),
                Font = _fontHint,
                Cursor = Cursors.Hand,
            };
        }

        private Button MakeButton(string text, bool primary, Rectangle bounds)
        {
            var btn = new Button
            {
                Text = text,
                Bounds = bounds,
                FlatStyle = FlatStyle.Flat,
                BackColor = primary
                    ? KxThemeTokens.Get(KxToken.ButtonPrimaryBg)
                    : KxThemeTokens.Get(KxToken.ButtonSecondaryBg),
                ForeColor = primary ? Color.White : KxThemeTokens.Get(KxToken.Fore),
                Cursor = Cursors.Hand,
                TabStop = false,
            };
            btn.FlatAppearance.BorderSize = primary ? 0 : 1;
            btn.FlatAppearance.BorderColor = KxThemeTokens.Get(KxToken.InputBorder);
            return btn;
        }

        // ---- 状态刷新 ----

        /// <summary>切换"正在编辑时还是分"：大字与小标签高亮当前维度，表盘跟着换模式。</summary>
        private void SetEditing(bool hour)
        {
            _editingHour = hour;
            _lblHourBig.ForeColor = hour ? KxThemeTokens.Get(KxToken.Accent) : KxThemeTokens.Get(KxToken.Muted);
            _lblMinuteBig.ForeColor = hour ? KxThemeTokens.Get(KxToken.Muted) : KxThemeTokens.Get(KxToken.Accent);
            _lblHourTag.ForeColor = hour ? KxThemeTokens.Get(KxToken.Accent) : KxThemeTokens.Get(KxToken.Muted);
            _lblMinuteTag.ForeColor = hour ? KxThemeTokens.Get(KxToken.Muted) : KxThemeTokens.Get(KxToken.Accent);
            _dial.Mode = hour ? KxDialMode.Hour : KxDialMode.Minute;
        }

        private void RefreshBigText()
        {
            _lblHourBig.Text = _dial.Hour.ToString("00");
            _lblMinuteBig.Text = _dial.Minute.ToString("00");
        }

        private void RefreshFooter()
        {
            _lblFooter.Text = KxCalendarGridCore.FormatFooter(
                _cal.SelectedDate, _dial.Hour, _dial.Minute);
        }

        /// <summary>用户点了日期（含跨月跳月）。</summary>
        private void OnCalendarChanged()
        {
            RefreshFooter();
            PushToHost();
        }

        /// <summary>用户拖/点了表盘。</summary>
        private void OnDialChanged()
        {
            RefreshBigText();
            RefreshFooter();
            PushToHost();
        }

        /// <summary>【今天】：只改日期，时分保持不动。</summary>
        private void OnTodayClicked()
        {
            _syncing = true;
            try { _cal.GoTo(DateTime.Today); }
            finally { _syncing = false; }
            RefreshFooter();
            PushToHost();
        }

        /// <summary>【现在】：日期 + 时分一起取当前时间。</summary>
        private void OnNowClicked()
        {
            DateTime now = DateTime.Now;
            _syncing = true;
            try
            {
                _cal.GoTo(now);
                _dial.Hour = now.Hour;
                _dial.Minute = now.Minute;
            }
            finally { _syncing = false; }
            RefreshBigText();
            RefreshFooter();
            PushToHost();
        }

        /// <summary>把内部状态写回宿主（即时生效）。</summary>
        private void PushToHost()
        {
            if (_syncing) return;
            DateTime v = KxCalendarGridCore.Combine(_cal.SelectedDate, _dial.Hour, _dial.Minute);
            v = KxCalendarGridCore.Clamp(v, _host.MinValue, _host.MaxValue);
            _host.ApplyPopupValue(v);
            // 宿主可能夹紧了值（例如 MinValue 就是明天），把界面同步回夹紧后的真实值
            if (v.Date != _cal.SelectedDate.Date || v.Hour != _dial.Hour || v.Minute != _dial.Minute)
            {
                _syncing = true;
                try
                {
                    _cal.GoTo(v.Date);
                    _dial.Hour = v.Hour;
                    _dial.Minute = v.Minute;
                }
                finally { _syncing = false; }
                RefreshBigText();
                RefreshFooter();
            }
        }

        private void CloseSafely()
        {
            if (_closing) return;
            _closing = true;
            try { Close(); } catch { }
        }

        // ---- 绘制：1px 描边 + 底部按钮行上方的分隔线 ----

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // 卡片描边：用库的 StrokePath（内缩 1px 的路径，描边整条落在 Region 内侧，
            // 四角不会被 1-bit 硬裁出断口——口径见 KxRoundPath.StrokePath 头注释）。
            using (GraphicsPath path = KxRoundPath.StrokePath(
                ClientSize.Width, ClientSize.Height, false,
                KxDateTimePickerLayout.CardCornerRadius))
            using (var pen = new Pen(KxThemeTokens.Get(KxToken.Border), 1f))
            {
                g.DrawPath(pen, path);
            }

            g.SmoothingMode = SmoothingMode.None;   // 水平线不抗锯齿（否则发虚）
            using (var pen = new Pen(KxThemeTokens.Get(KxToken.Border), 1f))
            {
                int y = KxDateTimePickerLayout.DividerY;
                g.DrawLine(pen, KxDateTimePickerLayout.CardPad, y,
                    ClientSize.Width - KxDateTimePickerLayout.CardPad - 1, y);
            }
            g.SmoothingMode = SmoothingMode.AntiAlias;
        }

        // ---- 弹出定位 ----

        /// <summary>
        /// 在宿主日期框下方 4px 弹出、左对齐；右边超工作区向左收、下边超出翻到上方
        /// （与项目里下拉菜单同一套越界策略）。
        /// </summary>
        public void ShowAnchored()
        {
            Point topLeft = _host.PointToScreen(new Point(0, _host.Height + 4));
            Rectangle wa = Screen.FromControl(_host).WorkingArea;

            if (topLeft.X + Width > wa.Right)
                topLeft.X = Math.Max(wa.Left, wa.Right - Width);

            if (topLeft.Y + Height > wa.Bottom)
            {
                Point hostTop = _host.PointToScreen(Point.Empty);
                topLeft.Y = Math.Max(wa.Top, hostTop.Y - Height - 4);
            }

            Location = topLeft;

            Form? owner = _host.FindForm();
            if (owner != null && !owner.IsDisposed) Show(owner);
            else Show();

            try { Activate(); } catch { }
        }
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
            try { KxDateTimePickerPopup.CloseFor(this); } catch { }
            try { _fontText?.Dispose(); } catch { }
            _fontText = null;
        }
        base.Dispose(disposing);
    }
}
