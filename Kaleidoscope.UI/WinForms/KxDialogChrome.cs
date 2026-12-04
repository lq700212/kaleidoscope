// =========================================================================
// KxDialogChrome：挂件式弹窗外壳（V1.5.0 新增，自宿主 HJVision
//   SubForm/ThemeDialogForm + AppTheme.EnsureTitleGradient 的能力下沉）
//
// 【干什么】给**任意 Form** 挂一套统一的弹窗外观，不改基类、不改 Designer：
//   ① 圆角窗口：FormBorderStyle 切 None + GDI Region 物理圆角
//      （深色 10px / 浅色 14px，随主题自动换档）；
//   ② 45° 品牌渐变标题条：图标徽标 + 标题 + 可选副标题（半透明白）；
//   ③ 右侧系统钮：— / ▢ / ✕ 自绘（悬停高亮、关闭钮悬停红）；
//   ④ 标题条空白区拖动窗体、双击最大化/还原；
//   ⑤ 换肤实时跟随（KxThemeTokens.Changed）；
//   ⑥ 圆角自愈：WndProc 级 GetWindowRgn 校验，被系统重置成直角时自动补回。
//
// 【为什么是"挂件"而不是"基类"】
//   宿主存量弹窗有 40+ 个，全部 : Sunny.UI.UIForm 或 Form 派生，改基类要动每个
//   窗体的继承链 + Designer 首行，回归面过大。挂件只要在窗体构造末尾加一行
//   `KxDialogChrome.Attach(this);`，其余零改动——这也是把"能力"而不是"形状"
//   沉进库的正确粒度（KxRoundForm 基类仍保留给新窗用）。
//
// 【为什么必须 FormBorderStyle=None（血泪，勿推翻）】
//   带系统边框的窗体给 Form.Region 套圆角，**系统标题栏会一起被裁掉**
//   （Region 裁的是整个窗口矩形，包含非客户区），窗体只剩客户区。
//   要圆角就必须无边框 + 自绘标题栏，WPF 侧 ChromeDialogWindow 同结论。
//
// 【怎么接】
//     public partial class MyDialog : Form {
//         public MyDialog() {
//             InitializeComponent();
//             KxDialogChrome.Attach(this);
//             // 可选：设置图标/副标题/按钮显隐
//             // KxDialogChrome.Find(this).Glyph = KxTitleGlyphKind.Gear;
//             // KxDialogChrome.Find(this).Subtitle = "只读本机 SQLite · 与 MES 解耦";
//         }
//     }
//   Attach 是幂等的：重复调返回同一实例，不会挂两层标题条。
//   内容区建议 Dock=Fill（自动排在标题条下方）；绝对定位的控件需宿主自行下移
//   TitleBarHeight（Attach 不会替你搬控件——搬错比不搬更难查）。
//
// 【和 KxRoundForm 的分工】
//   · 新窗体、愿意继承 → 用 KxRoundForm（模板方法/子类钩子更顺手）；
//   · 存量窗体、不能动继承链 → 用本挂件。
//   两者视觉同源（同 Token / 同 45° 渐变 / 同圆角口径），可混用。
//
// 【零依赖】不引用 SunnyUI；标题条/按钮/图标全部 GDI+ 自绘。
//
// 【线程】Attach/Detach 与所有属性只允许 UI 线程（WinForms 常规纪律）。
// =========================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 挂件式弹窗外壳：给任意 <see cref="Form"/> 加圆角 + 渐变标题条 + 系统钮，
/// 不改继承链。用法见类文件头。
/// </summary>
public sealed class KxDialogChrome : IDisposable
{
    // ================= 静态挂载表（弱引用，窗体释放即自动回收）=================
    private static readonly ConditionalWeakTable<Form, KxDialogChrome> s_attached =
        new ConditionalWeakTable<Form, KxDialogChrome>();

    /// <summary>
    /// 给窗体挂外壳（幂等）。已挂过则直接返回原实例，不会重复加标题条。
    /// </summary>
    /// <param name="form">目标窗体（不能为 null；必须已构造出句柄前也可调，内部按需延后）。</param>
    /// <returns>该窗体的外壳实例（后续改 Glyph/Subtitle/按钮显隐都通过它）。</returns>
    public static KxDialogChrome Attach(Form form)
    {
        if (form == null) throw new ArgumentNullException(nameof(form));
        return s_attached.GetValue(form, f => new KxDialogChrome(f));
    }

    /// <summary>
    /// 查窗体是否已挂外壳；未挂返回 null（宿主可据此决定要不要 Attach）。
    /// </summary>
    /// <param name="form">目标窗体。</param>
    /// <returns>外壳实例或 null。</returns>
    public static KxDialogChrome? Find(Form form)
    {
        if (form == null) return null;
        return s_attached.TryGetValue(form, out KxDialogChrome? chrome) ? chrome : null;
    }

    // ================= Win32 =================
    [DllImport("user32.dll", EntryPoint = "ReleaseCapture")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", EntryPoint = "SendMessage")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "GetWindowRgn")]
    private static extern int GetWindowRgn(IntPtr hWnd, IntPtr hRgn);

    [DllImport("gdi32.dll", EntryPoint = "CreateRectRgn")]
    private static extern IntPtr CreateRectRgn(int x1, int y1, int x2, int y2);

    [DllImport("gdi32.dll", EntryPoint = "DeleteObject")]
    private static extern bool DeleteObject(IntPtr hObject);

    private const int WM_NCLBUTTONDOWN = 0xA1;
    private const int HTCAPTION = 0x02;

    /// <summary>GetWindowRgn 返回值：复杂区域（有圆角的窗口应为此值）。</summary>
    private const int COMPLEXREGION = 3;

    // ================= 窗体状态 =================
    private readonly Form _form;

    /// <summary>标题条（Dock=Top 的自绘 Panel）。</summary>
    private readonly ChromeBar _bar;

    /// <summary>WndProc 钩子（区域自愈）。</summary>
    private readonly RegionWatcher _watcher;

    /// <summary>原始外观快照（Detach 时还原；避免挂件卸下后窗体变残废）。</summary>
    private readonly FormBorderStyle _origBorderStyle;
    private readonly bool _origShowInTaskbar;
    private readonly Color _origBackColor;

    private bool _disposed;

    // ================= 可配外观 =================
    private int _titleBarHeight = 44;
    private int _cornerRadius = -1;             // -1 = 随主题自动（深 10 / 浅 14）
    private KxTitleGlyphKind _glyph = KxTitleGlyphKind.None;
    private string? _title;                     // null = 实时取 form.Text
    private string _subtitle = "";
    private bool _showMinimizeButton;
    private bool _showMaximizeButton;
    private bool _closeOnEsc;
    private Color? _titleGradientFrom;
    private Color? _titleGradientTo;
    private float _scale = 1f;

    /// <summary>
    /// 构造并立即完成挂载（外部请用 <see cref="Attach"/> 获取幂等实例）。
    /// </summary>
    /// <param name="form">目标窗体。</param>
    private KxDialogChrome(Form form)
    {
        _form = form;
        _origBorderStyle = form.FormBorderStyle;
        _origShowInTaskbar = form.ShowInTaskbar;
        _origBackColor = form.BackColor;

        try { _scale = form.DeviceDpi / 96f; }
        catch { _scale = 1f; }
        if (_scale <= 0) _scale = 1f;

        // —— 无边框 + 双缓冲 + 主题底色 ——
        form.FormBorderStyle = FormBorderStyle.None;
        // DoubleBuffered 是 protected，只能反射设（对 Form 本体也是常规做法）。
        try
        {
            typeof(Control).GetProperty("DoubleBuffered",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.SetValue(form, true, null);
        }
        catch { /* 反射失败：单缓冲，仅标题条闪烁风险 */ }
        form.BackColor = KxThemeTokens.Get(KxToken.FormBg);
        form.ForeColor = KxThemeTokens.Get(KxToken.Fore);

        // —— 标题条（最后 Add：Dock 布局按 index 从大到小处理，后加的先扣边，
        //     宿主已有的 Dock=Fill 内容区自动让位）——
        _bar = new ChromeBar(this);
        _bar.Dock = DockStyle.Top;
        _bar.Height = ScaledTitleBarHeight;
        form.Controls.Add(_bar);
        // SendToBack：把标题条放到 z-order 底部 = Dock 布局处理顺序的最前（先扣边）。
        // 这样无论 Attach 在内容控件之前还是之后调，Dock=Fill 的内容区都会正确让位
        // （WinForms 按 Controls 集合 index 从大到小处理 Dock；AGENTS 的
        //  "Fill 必须最先 Add" 规则就是这条，挂件用 SendToBack 自动满足）。
        _bar.SendToBack();

        // —— 事件接线 ——
        form.TextChanged += OnFormTextChanged;
        form.Resize += OnFormResize;
        form.Shown += OnFormShown;
        form.FormClosed += OnFormClosed;
        form.KeyPreview = form.KeyPreview || _closeOnEsc;   // Esc 关闭是可选能力
        form.KeyDown += OnFormKeyDown;
        KxThemeTokens.Changed += OnThemeTokensChanged;

        // —— WndProc 自愈钩子（句柄未建时先记着，句柄建立后挂）——
        _watcher = new RegionWatcher(this);
        if (form.IsHandleCreated)
        {
            _watcher.AssignHandle(form.Handle);
            ApplyRoundRegion(true);
        }
        else
        {
            form.HandleCreated += OnFormHandleCreated;
        }
    }

    // ================= 公开属性 =================

    /// <summary>被挂外壳的窗体。</summary>
    public Form Form { get { return _form; } }

    /// <summary>
    /// 标题条高度（逻辑像素，默认 44，与宿主 mockup .dlg-title 一致）。
    /// <para>设值会立即重排标题条与内容区。</para>
    /// </summary>
    public int TitleBarHeight
    {
        get { return _titleBarHeight; }
        set
        {
            _titleBarHeight = Math.Max(24, value);
            if (!_disposed) { _bar.Height = ScaledTitleBarHeight; _bar.Invalidate(); }
            ApplyRoundRegion(true);
        }
    }

    /// <summary>
    /// 窗体圆角半径（逻辑像素）。-1（默认）= 随主题自动：深色 10 / 浅色 14。
    /// <para>设 0 = 不要圆角（恢复直角窗体，Region 清空）。</para>
    /// </summary>
    public int CornerRadius
    {
        get { return _cornerRadius; }
        set { _cornerRadius = value; ApplyRoundRegion(true); }
    }

    /// <summary>标题栏图标（默认 None = 不画图标，标题左移到 x=14）。</summary>
    public KxTitleGlyphKind Glyph
    {
        get { return _glyph; }
        set { _glyph = value; if (!_disposed) _bar.Invalidate(); }
    }

    /// <summary>
    /// 标题文字；null（默认）= 实时跟随 <see cref="Form.Text"/>。
    /// <para>设了固定值后窗体标题变化不再影响标题条（宿主自管标题的场合用）。</para>
    /// </summary>
    public string? Title
    {
        get { return _title; }
        set { _title = value; if (!_disposed) _bar.Invalidate(); }
    }

    /// <summary>
    /// 副标题（标题右侧 72% 白小字，如"只读本机 SQLite · 与 MES 解耦"）。
    /// <para>空串（默认）= 不画副标题。</para>
    /// </summary>
    public string Subtitle
    {
        get { return _subtitle; }
        set { _subtitle = value ?? ""; if (!_disposed) _bar.Invalidate(); }
    }

    /// <summary>是否显示最小化钮（默认 false：弹窗通常不给最小化）。</summary>
    public bool ShowMinimizeButton
    {
        get { return _showMinimizeButton; }
        set { _showMinimizeButton = value; if (!_disposed) _bar.Invalidate(); }
    }

    /// <summary>是否显示最大化钮（默认 false）。</summary>
    public bool ShowMaximizeButton
    {
        get { return _showMaximizeButton; }
        set { _showMaximizeButton = value; if (!_disposed) _bar.Invalidate(); }
    }

    /// <summary>是否允许 Esc 关闭窗体（默认 false；开启会临时打开窗体的 KeyPreview）。</summary>
    public bool CloseOnEsc
    {
        get { return _closeOnEsc; }
        set
        {
            _closeOnEsc = value;
            if (!_disposed) { try { _form.KeyPreview = true; } catch { } }
        }
    }

    /// <summary>标题条渐变起点；null（默认）= 走 <see cref="KxToken.TitleGradFrom"/>。</summary>
    public Color? TitleGradientFrom
    {
        get { return _titleGradientFrom; }
        set { _titleGradientFrom = value; if (!_disposed) _bar.Invalidate(); }
    }

    /// <summary>标题条渐变终点；null（默认）= 走 <see cref="KxToken.TitleGradTo"/>。</summary>
    public Color? TitleGradientTo
    {
        get { return _titleGradientTo; }
        set { _titleGradientTo = value; if (!_disposed) _bar.Invalidate(); }
    }

    /// <summary>标题条当前实际高度（逻辑像素 = 设计值 × DPI 缩放；探针/布局用）。</summary>
    public int ScaledTitleBarHeight
    {
        get { return Math.Max(24, (int)Math.Round(_titleBarHeight * _scale)); }
    }

    /// <summary>手动重刷外观（换肤/改 Token 后一般不需要——Changed 已自动兜住）。</summary>
    public void RefreshChrome()
    {
        if (_disposed) return;
        ApplyThemeColors();
        ApplyRoundRegion(true);
        _bar.Invalidate();
        _form.Invalidate(true);
    }

    // ================= 主题 =================

    /// <summary>主题切换：刷窗体底/字色 + 圆角档位 + 标题条（图标/渐变都走 Token）。</summary>
    private void OnThemeTokensChanged(object? sender, EventArgs e)
    {
        try
        {
            if (_disposed || _form.IsDisposed) return;
            if (_form.InvokeRequired) { _form.BeginInvoke(new Action(RefreshChrome)); return; }
            RefreshChrome();
        }
        catch { /* 窗体销毁竞态忽略 */ }
    }

    /// <summary>刷窗体级色（标题条颜色在 OnPaint 实时读 Token，只需 Invalidate）。</summary>
    private void ApplyThemeColors()
    {
        try
        {
            _form.BackColor = KxThemeTokens.Get(KxToken.FormBg);
            _form.ForeColor = KxThemeTokens.Get(KxToken.Fore);
        }
        catch { }
    }

    // ================= 圆角 Region =================

    /// <summary>
    /// 重设窗口圆角 Region（窗口级物理裁剪，子控件一起被裁）。
    /// <para>【为什么按 DPI 换算】Region 用设备像素；低 DPI 下不换算圆角会偏小，
    /// 高 DPI 下会偏大。口径与 <see cref="KxRoundForm"/> 一致。</para>
    /// <para>最大化时清空 Region（否则四角把最大化后的内容裁掉两块）。</para>
    /// </summary>
    /// <param name="force">true = 无条件重设；false = 仅在圆角档位/尺寸变化时重设。</param>
    private void ApplyRoundRegion(bool force)
    {
        try
        {
            if (_disposed || _form.IsDisposed || !_form.IsHandleCreated) return;
            if (_form.WindowState == FormWindowState.Maximized) { _form.Region = null; return; }

            int radius = _cornerRadius >= 0
                ? _cornerRadius
                : (KxThemeTokens.IsDark ? 10 : 14);   // 宿主 TryRoundWindow 定稿口径
            if (radius <= 0) { _form.Region = null; return; }

            float dpi = _scale <= 0 ? 1f : _scale;
            int wd = (int)Math.Ceiling(_form.Width * dpi);
            int ht = (int)Math.Ceiling(_form.Height * dpi);
            int rad = Math.Max(2, (int)Math.Round(radius * dpi));

            using (GraphicsPath p = KxRoundPath.RoundRect(wd, ht, rad))
            {
                using (Matrix m = new Matrix())
                {
                    m.Scale(1f / dpi, 1f / dpi);
                    p.Transform(m);
                }
                Region? old = null;
                try { old = _form.Region; } catch { }
                _form.Region = new Region(p);
                try { if (old != null) old.Dispose(); } catch { }
            }
        }
        catch { /* Region 失败只影响四角弧，不拦使用 */ }
    }

    /// <summary>
    /// 圆角自愈校验：Win32 里窗口 Region 被系统重置成矩形时补回（V4.4.383 宿主血泪：
    /// "显示/恢复/换肤后偶发变直角，时好时坏"）。只在 GetWindowRgn 明确不是
    /// 复杂区域时才重设，避免每帧无用 SetWindowRgn 造成闪烁。
    /// </summary>
    private void EnsureRoundRegionAlive()
    {
        try
        {
            if (_disposed || _form.IsDisposed || !_form.IsHandleCreated) return;
            if (_form.WindowState == FormWindowState.Maximized) return;

            IntPtr h = CreateRectRgn(0, 0, 0, 0);
            if (h == IntPtr.Zero) return;
            try
            {
                int type = GetWindowRgn(_form.Handle, h);
                if (type != COMPLEXREGION) ApplyRoundRegion(true);
            }
            finally { DeleteObject(h); }
        }
        catch { /* 校验失败不反噬 UI 线程 */ }
    }

    // ================= 窗体事件 =================

    private void OnFormHandleCreated(object? sender, EventArgs e)
    {
        try
        {
            _form.HandleCreated -= OnFormHandleCreated;
            _watcher.AssignHandle(_form.Handle);
            ApplyRoundRegion(true);
        }
        catch { }
    }

    private void OnFormTextChanged(object? sender, EventArgs e)
    {
        if (_title == null && !_disposed) _bar.Invalidate();   // 标题跟随窗体 Text
    }

    private void OnFormResize(object? sender, EventArgs e)
    {
        if (_disposed) return;
        try { using (Graphics g = _form.CreateGraphics()) { _scale = g.DpiX / 96f; } }
        catch { }
        ApplyRoundRegion(false);
        _bar.Height = ScaledTitleBarHeight;
        _bar.Invalidate();
    }

    private void OnFormShown(object? sender, EventArgs e)
    {
        ApplyRoundRegion(true);      // 显示后补一次（部分系统在显示时会重置 Region）
        _bar.Invalidate();
    }

    private void OnFormKeyDown(object? sender, KeyEventArgs e)
    {
        if (_closeOnEsc && e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            try { _form.Close(); } catch { }
        }
    }

    private void OnFormClosed(object? sender, FormClosedEventArgs e)
    {
        Dispose();
    }

    // ================= 卸载/释放 =================

    /// <summary>
    /// 卸下外壳：移除标题条、还原窗体边框/底色、退订所有静态事件。
    /// <para>窗体关闭时自动调用（不需要宿主手工调）；想"临时去掉外壳"才手动调。</para>
    /// </summary>
    public void Detach()
    {
        Dispose();
    }

    /// <summary>释放：还原窗体原始外观 + 退订 + 摘 WndProc 钩子（幂等）。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        try
        {
            KxThemeTokens.Changed -= OnThemeTokensChanged;
            _form.TextChanged -= OnFormTextChanged;
            _form.Resize -= OnFormResize;
            _form.Shown -= OnFormShown;
            _form.FormClosed -= OnFormClosed;
            _form.KeyDown -= OnFormKeyDown;
            _form.HandleCreated -= OnFormHandleCreated;
        }
        catch { }

        try { _watcher.ReleaseHandle(); } catch { }
        try { _watcher.DestroyHandle(); } catch { }

        try
        {
            if (!_form.IsDisposed)
            {
                _form.Controls.Remove(_bar);
                _form.FormBorderStyle = _origBorderStyle;
                _form.ShowInTaskbar = _origShowInTaskbar;
                _form.BackColor = _origBackColor;
                _form.Region = null;
            }
            _bar.Dispose();
        }
        catch { }

        try { s_attached.Remove(_form); } catch { }

        // 字体是挂件自己 new 的，必须自己释放（Control.Font 不会接管外部字体对象）。
        try { if (_titleFontCache != null) _titleFontCache.Dispose(); } catch { }
        try { if (_subtitleFontCache != null) _subtitleFontCache.Dispose(); } catch { }
        _titleFontCache = null;
        _subtitleFontCache = null;
    }

    // =====================================================================
    // ChromeBar：标题条自绘 + 交互（内部类，仅本挂件使用）
    // =====================================================================
    private sealed class ChromeBar : Panel
    {
        private readonly KxDialogChrome _owner;
        private int _hotButton = -1;       // -1=无；0=最小化；1=最大化；2=关闭

        /// <summary>系统钮宽度（逻辑像素，随 DPI 缩放）。</summary>
        private const int ButtonWidth = 40;

        public ChromeBar(KxDialogChrome owner)
        {
            _owner = owner;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            // 标题条是窗口顶部一段，四角由窗口 Region 统一裁；自己不用再铺底色。
            BackColor = KxThemeTokens.Get(KxToken.FormBg);
        }

        /// <summary>三个系统钮从右往左排（关闭最右），返回热区。</summary>
        private Rectangle ButtonRect(int index)
        {
            // index：0=最小化，1=最大化，2=关闭（关闭恒有）
            int order = index == 2 ? 0 : index == 1 ? 1 : 2;
            int w = (int)Math.Round(ButtonWidth * _owner._scale);
            int x = Width - w * (order + 1);
            return new Rectangle(x, 0, w, Height);
        }

        /// <summary>命中的系统钮序号（-1=不在按钮上）。</summary>
        private int HitButton(int x, int y)
        {
            if (y < 0 || y >= Height) return -1;
            if (ButtonRect(2).Contains(x, y)) return 2;
            if (_owner._showMaximizeButton && ButtonRect(1).Contains(x, y)) return 1;
            if (_owner._showMinimizeButton && ButtonRect(0).Contains(x, y)) return 0;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int hot = HitButton(e.X, e.Y);
            if (hot != _hotButton)
            {
                _hotButton = hot;
                try { Cursor = hot >= 0 ? Cursors.Hand : Cursors.Default; } catch { }
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hotButton != -1)
            {
                _hotButton = -1;
                try { Cursor = Cursors.Default; } catch { }
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            int hit = HitButton(e.X, e.Y);
            if (hit == 2) { try { _owner._form.Close(); } catch { } return; }
            if (hit == 1)
            {
                _owner._form.WindowState = _owner._form.WindowState == FormWindowState.Maximized
                    ? FormWindowState.Normal : FormWindowState.Maximized;
                return;
            }
            if (hit == 0) { _owner._form.WindowState = FormWindowState.Minimized; return; }

            // 空白区：拖动窗体（与系统标题栏同手感）。
            ReleaseCapture();
            SendMessage(_owner._form.Handle, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
        }

        protected override void OnDoubleClick(EventArgs e)
        {
            base.OnDoubleClick(e);
            if (!_owner._showMaximizeButton) return;
            _owner._form.WindowState = _owner._form.WindowState == FormWindowState.Maximized
                ? FormWindowState.Normal : FormWindowState.Maximized;
        }

        /// <summary>
        /// 绘制：45° 渐变底 + 图标徽标 + 标题 + 副标题 + 系统钮。
        /// <para>渐变画笔矩形外扩 1px：防线性渐变两端抗锯齿出淡边（GDI 经典坑）。</para>
        /// </summary>
        protected override void OnPaint(PaintEventArgs e)
        {
            try
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                Rectangle area = ClientRectangle;
                if (area.Width <= 0 || area.Height <= 0) return;

                Color from = _owner._titleGradientFrom ?? KxThemeTokens.Get(KxToken.TitleGradFrom);
                Color to = _owner._titleGradientTo ?? KxThemeTokens.Get(KxToken.TitleGradTo);
                Rectangle ext = area; ext.Inflate(1, 1);
                using (LinearGradientBrush br = new LinearGradientBrush(ext, from, to, 45f))
                    g.FillRectangle(br, area);

                // —— 图标徽标（18×18，x=14，垂直居中）——
                int textX = 14;
                if (_owner._glyph != KxTitleGlyphKind.None)
                {
                    int badge = (int)Math.Round(KxTitleGlyph.BadgeSize * _owner._scale);
                    int pillY = Math.Max(0, (area.Height - badge) / 2);
                    Rectangle pill = new Rectangle(
                        (int)Math.Round(14 * _owner._scale), pillY, badge, badge);
                    KxTitleGlyph.DrawBadge(g, pill, _owner._glyph);
                    textX = pill.Right + (int)Math.Round(8 * _owner._scale);
                }

                // —— 标题 + 副标题（右侧给系统钮让位）——
                int sysWidth = 0;
                if (_owner._showMinimizeButton) sysWidth += (int)Math.Round(ButtonWidth * _owner._scale);
                if (_owner._showMaximizeButton) sysWidth += (int)Math.Round(ButtonWidth * _owner._scale);
                sysWidth += (int)Math.Round(ButtonWidth * _owner._scale);   // 关闭恒有

                string title = _owner._title ?? _owner._form.Text ?? "";
                Font titleFont = _owner._titleFont;
                Color titleInk = KxThemeTokens.Get(KxToken.TitleFg);
                int titleRight = Math.Max(textX + 10, area.Width - sysWidth - (int)Math.Round(14 * _owner._scale));
                Size titleSize = TextRenderer.MeasureText(g, title, titleFont, Size.Empty,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                TextRenderer.DrawText(g, title, titleFont,
                    new Rectangle(textX, 0, Math.Max(10, titleRight - textX), area.Height), titleInk,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
                    | TextFormatFlags.EndEllipsis);

                if (!string.IsNullOrEmpty(_owner._subtitle))
                {
                    int subX = textX + titleSize.Width + (int)Math.Round(12 * _owner._scale);
                    if (subX < titleRight - 20)
                    {
                        Font subFont = _owner._subtitleFont;
                        TextRenderer.DrawText(g, _owner._subtitle, subFont,
                            new Rectangle(subX, 0, Math.Max(10, titleRight - subX), area.Height),
                            Color.FromArgb(184, Color.White),
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter
                            | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                    }
                }

                // —— 系统钮（自绘线条，不依赖字体字形）——
                DrawSystemButton(g, ButtonRect(2), _hotButton == 2, SysButtonKind.Close);
                if (_owner._showMaximizeButton)
                    DrawSystemButton(g, ButtonRect(1), _hotButton == 1, SysButtonKind.Maximize);
                if (_owner._showMinimizeButton)
                    DrawSystemButton(g, ButtonRect(0), _hotButton == 0, SysButtonKind.Minimize);
            }
            catch { /* 标题条绘制异常不反噬窗体 */ }
        }

        /// <summary>系统钮种类（决定画 —/▢/✕ 哪种线条）。</summary>
        private enum SysButtonKind
        {
            Minimize,
            Maximize,
            Close,
        }

        /// <summary>
        /// 画一个系统钮：悬停铺底（普通钮白 12%，关闭钮 <see cref="KxToken.CloseHover"/> 红），
        /// 再用白线画 —/▢/✕（纯线条无字体依赖，任何机器都不会缺字形）。
        /// </summary>
        /// <param name="g">绘制表面。</param>
        /// <param name="r">按钮矩形。</param>
        /// <param name="hot">是否悬停。</param>
        /// <param name="kind">按钮种类。</param>
        private static void DrawSystemButton(Graphics g, Rectangle r, bool hot, SysButtonKind kind)
        {
            if (hot)
            {
                Color hover = kind == SysButtonKind.Close
                    ? KxThemeTokens.Get(KxToken.CloseHover)
                    : Color.FromArgb(30, 255, 255, 255);
                using (SolidBrush b = new SolidBrush(hover))
                    g.FillRectangle(b, r);
            }

            Color ink = Color.FromArgb(235, 255, 255, 255);
            float cx = r.Left + r.Width / 2f, cy = r.Top + r.Height / 2f;
            float s = Math.Max(4f, Math.Min(6f, r.Height / 7f));   // 图标半边长（随条高微调）
            using (Pen pen = new Pen(ink, 1.6f))
            {
                switch (kind)
                {
                    case SysButtonKind.Close:
                        g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
                        g.DrawLine(pen, cx - s, cy + s, cx + s, cy - s);
                        break;
                    case SysButtonKind.Minimize:
                        // 最小化 = 一条横线（Windows 惯例位置：垂直居中、与方框同宽）
                        g.DrawLine(pen, cx - s, cy, cx + s, cy);
                        break;
                    default:
                        // 最大化 = 空心方框（不区分"还原"双框态：弹窗默认不给最大化，
                        // 开了也是辅助能力，单框语义已足够清楚）
                        g.DrawRectangle(pen, cx - s, cy - s, s * 2, s * 2);
                        break;
                }
            }
        }
    }

    // =====================================================================
    // 字体（挂件持有，随挂件释放）
    // =====================================================================
    private Font? _titleFontCache;
    private Font? _subtitleFontCache;

    /// <summary>标题字体（微软雅黑 12pt Regular，与宿主 UIForm.TitleFont 同口径）。</summary>
    private Font _titleFont
    {
        get
        {
            if (_titleFontCache == null)
            {
                try { _titleFontCache = new Font("微软雅黑", 12F, FontStyle.Regular); }
                catch { _titleFontCache = new Font(FontFamily.GenericSansSerif, 12F); }
            }
            return _titleFontCache;
        }
    }

    /// <summary>副标题字体（微软雅黑 9pt）。</summary>
    private Font _subtitleFont
    {
        get
        {
            if (_subtitleFontCache == null)
            {
                try { _subtitleFontCache = new Font("微软雅黑", 9F, FontStyle.Regular); }
                catch { _subtitleFontCache = new Font(FontFamily.GenericSansSerif, 9F); }
            }
            return _subtitleFontCache;
        }
    }

    // =====================================================================
    // RegionWatcher：窗口消息钩子（圆角自愈）
    // =====================================================================
    private sealed class RegionWatcher : NativeWindow
    {
        private readonly KxDialogChrome _owner;

        public RegionWatcher(KxDialogChrome owner) { _owner = owner; }

        private const int WM_SIZE = 0x0005;
        private const int WM_SHOWWINDOW = 0x0018;
        private const int WM_DPICHANGED = 0x02E0;

        /// <summary>
        /// 消息钩子：尺寸/显示/DPI 变化后校验圆角还在不在。
        /// <para>只监听这三类消息，不监听 WM_WINDOWPOSCHANGED——SetWindowRgn 会再触发
        /// 位置消息，监听它会形成自激循环。</para>
        /// </summary>
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            try
            {
                if (m.Msg == WM_SIZE || m.Msg == WM_SHOWWINDOW || m.Msg == WM_DPICHANGED)
                {
                    if (m.Msg == WM_SIZE && (int)m.WParam == 2) return;   // SIZE_MAXIMIZED 不裁圆角
                    _owner.EnsureRoundRegionAlive();
                }
            }
            catch { /* 钩子异常不反噬窗体消息链 */ }
        }
    }
}
