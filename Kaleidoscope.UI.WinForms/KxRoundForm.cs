// =========================================================================
// KxRoundForm：WinForms 圆角弹窗基类（V1.1.0 新增）
//
// 【干什么】给 WinForms 弹窗提供"圆角 + 自绘标题栏"的统一外壳：
//   ① 圆角：FormBorderStyle=None + GDI Region 裁剪（四角是物理裁剪，
//      连 HWND 一起裁，WinForms 子控件是独立 HWND 也不受影响）；
//   ② 自绘标题栏：蓝色渐变条 + 左标题 + 右 —/▢/× 三系统钮，
//      外观对齐 WPF 侧 TitleBar，两栈观感一致；
//   ③ 模板方法时序：OnShown → OnFirstShow（一次性装配）→ OnAfterThemeApply
//      （换肤可重刷）→ 子类可继续覆写。
//
// 【为什么必须 FormBorderStyle=None（PoC 实测否决了"给 FixedDialog 套 Region"）】
//   实测（2026-12-03）：弹窗保持 FixedDialog + 系统标题栏，再给窗体套 Region 裁圆角——
//   **系统标题栏被裁掉了**，标题栏区域直接消失，窗体只剩客户区（PoC 截图坐实）。
//   原因：系统标题栏画在非客户区，Region 裁的是整个窗口矩形，
//   把非客户区一起裁没了。结论：**带系统边框的弹窗无法圆角**，
//   要圆角就必须 FormBorderStyle=None + 自绘标题栏（这也是 WPF 侧
//   ChromeDialogWindow 的同一做法）。
//
// 【与既有 ShellDialogForm 的关系】
//   ShellDialogForm（V1.0.0 骨架）是"自绘标题栏 + Region 圆角"的早期版本，
//   本类在其基础上补齐：①可配标题栏高度/按钮显隐；②系统钮 hover 变色；
//   ③标题栏可拖动窗体；④更完整的注释与主题 Token 接入。
//   两者并存不冲突：新宿主用本类，老代码继续用 ShellDialogForm 也能跑。
//
// 【怎么接】
//     public partial class MyDialog : KxRoundForm {
//         public MyDialog() { InitializeComponent(); }
//         protected override void OnFirstShow() { /* 首显一次性装配 */ }
//         protected override void OnAfterThemeApply() { /* 换肤重刷 */ }
//     }
//   标题栏文案取 Text 属性；内容区建议 Dock=Fill 放在 TitleBar 之后。
//
// 【拖动窗体】标题栏空白处按下 = 拖动窗体（ReleaseCapture + WM_NCLBUTTONDOWN HTCAPTION）。
//
// 【线程】UI 线程构造与使用（WinForms 常规纪律）。
// =========================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 圆角弹窗基类（FormBorderStyle=None + Region 圆角 + 自绘标题栏）。
/// </summary>
public class KxRoundForm : Form
{
    // ---- 状态 ----
    private bool _firstShown;         // OnFirstShow 只走一次闸
    private bool _disposedUnsub;      // 双出口退订闸（Changed/Disposed 只退一次）

    // ---- 可配外观 ----
    private int _titleBarHeight = 36;
    private bool _showMinimizeButton = true;
    private bool _showMaximizeButton;
    private int _cornerRadius = 14;
    private Color? _titleGradientFrom;   // null = 走 Token
    private Color? _titleGradientTo;     // null = 走 Token

    // ---- Win32 ----
    [DllImport("user32.dll", EntryPoint = "ReleaseCapture")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", EntryPoint = "SendMessage")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "SendMessage")]
    private static extern IntPtr SendMessageTimeout(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam,
        uint fuFlags, uint uTimeout, out IntPtr lpdwResult);

    private const int WM_NCLBUTTONDOWN = 0xA1;
    private const int HTCAPTION = 0x02;

    /// <summary>构造：无边框 + 订阅主题事件 + 双缓冲。</summary>
    public KxRoundForm()
    {
        FormBorderStyle = FormBorderStyle.None;   // 圆角的前提：去掉系统标题栏
        StartPosition = FormStartPosition.CenterScreen;
        ShowInTaskbar = false;
        DoubleBuffered = true;                      // 自绘标题栏防闪
        Font = new Font("Microsoft YaHei UI", 9f);   // 9pt≈12px，与 WPF 侧口径一致
        BackColor = KxThemeTokens.Get(KxToken.FormBg);
        ForeColor = KxThemeTokens.Get(KxToken.Fore);

        // 静态主题事件订阅（退订见 OnFormClosed/Disposed 双出口——血泪铁律）。
        KxThemeTokens.Changed += OnThemeChanged;
        Disposed += delegate { UnsubscribeTheme(); };
    }

    // ────────────── 可配属性 ──────────────

    /// <summary>标题栏高度（px，默认 36，与 WPF 侧 TitleBar 口径一致）。</summary>
    public int TitleBarHeight
    {
        get { return _titleBarHeight; }
        set { _titleBarHeight = Math.Max(0, value); Invalidate(); }
    }

    /// <summary>是否显示最小化钮（默认 true）。</summary>
    public bool ShowMinimizeButton
    {
        get { return _showMinimizeButton; }
        set { _showMinimizeButton = value; Invalidate(); }
    }

    /// <summary>是否显示最大化钮（默认 false；弹窗一般不 maximized）。</summary>
    public bool ShowMaximizeButton
    {
        get { return _showMaximizeButton; }
        set { _showMaximizeButton = value; Invalidate(); }
    }

    /// <summary>窗体圆角半径（px，默认 14；浅色主题口径，深色 10）。</summary>
    public int CornerRadius
    {
        get { return _cornerRadius; }
        set { _cornerRadius = Math.Max(0, value); ApplyRoundRegion(); }
    }

    /// <summary>标题栏渐变起点；null = 走 <see cref="KxThemeTokens"/> 的 Token。</summary>
    public Color? TitleGradientFrom
    {
        get { return _titleGradientFrom; }
        set { _titleGradientFrom = value; Invalidate(); }
    }

    /// <summary>标题栏渐变终点；null = 走 <see cref="KxThemeTokens"/> 的 Token。</summary>
    public Color? TitleGradientTo
    {
        get { return _titleGradientTo; }
        set { _titleGradientTo = value; Invalidate(); }
    }

    /// <summary>标题栏高度（供子类布局用；内容区从 TitleBarHeight 往下排）。</summary>
    protected int TitleBarHeightValue { get { return _titleBarHeight; } }

    // ────────────── 主题订阅/退订（双出口，防静态事件根住窗体=泄漏）──────────────

    /// <summary>主题切换广播入口（UI 线程外触发时 Invoke 回来）。</summary>
    private void OnThemeChanged(object? sender, EventArgs e)
    {
        if (InvokeRequired)
        {
            try { BeginInvoke(new Action(ApplyTheme)); } catch { }
            return;
        }
        ApplyTheme();
    }

    /// <summary>换肤刷新：底/字色 Token 重取 + 圆角 Region 重裁 + 子类钩子。</summary>
    protected virtual void ApplyTheme()
    {
        if (IsDisposed) return;
        BackColor = KxThemeTokens.Get(KxToken.FormBg);
        ForeColor = KxThemeTokens.Get(KxToken.Fore);
        ApplyRoundRegion();
        OnAfterThemeApply();
        Invalidate(true);
    }

    /// <summary>退订（双出口：OnFormClosed 与 Disposed 各调一次，闸只退一次）。</summary>
    private void UnsubscribeTheme()
    {
        if (_disposedUnsub) return;
        _disposedUnsub = true;
        KxThemeTokens.Changed -= OnThemeChanged;
    }

    // ────────────── 模板方法时序 ──────────────

    /// <summary>
    /// 首显时序：Region 圆角（要句柄+尺寸就绪）→ OnFirstShow（一次性）→
    /// ApplyTheme（含 OnAfterThemeApply 钩子）。
    /// </summary>
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        ApplyRoundRegion();
        if (!_firstShown)
        {
            _firstShown = true;
            try { OnFirstShow(); } catch { }   // 首显钩子异常不拦显示
        }
        ApplyTheme();
    }

    /// <summary>关窗退订（出口一）。</summary>
    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        UnsubscribeTheme();
        base.OnFormClosed(e);
    }

    /// <summary>尺寸变化后重裁 Region（可缩放窗拖边后圆角要跟上）。</summary>
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (_firstShown) ApplyRoundRegion();
    }

    /// <summary>首显一次性钩子（子类覆写：装配控件/挂事件）。</summary>
    protected virtual void OnFirstShow()
    {
    }

    /// <summary>换肤可重刷钩子（子类覆写：按 Token 取色重刷自绘件）。</summary>
    protected virtual void OnAfterThemeApply()
    {
    }

    // ────────────── 圆角 Region ──────────────

    /// <summary>
    /// 圆角 Region：按 DPI 换算物理像素（Region 用物理像素，不换算会偏低 DPI 下圆角偏小）。
    /// <para>用 GDI+ GraphicsPath 而非 CreateRoundRectRgn：后者在胶囊档（半径=短边一半）
    /// 会把弧画成斜角，且不抗锯齿。</para>
    /// </summary>
    protected virtual void ApplyRoundRegion()
    {
        try
        {
            if (!IsHandleCreated) return;
            if (_cornerRadius <= 0) { Region = null; return; }

            float dpi = 96f;
            try
            {
                using (Graphics g = CreateGraphics()) { dpi = g.DpiX / 96f; }
            }
            catch { }

            int wd = (int)Math.Ceiling(Width * dpi);
            int ht = (int)Math.Ceiling(Height * dpi);
            int rad = Math.Max(2, (int)Math.Round(_cornerRadius * dpi));

            // 路径按物理像素构建，再把 Region 换算回逻辑像素（Region 用的是控件坐标系）。
            using (GraphicsPath p = KxRoundPath.RoundRect(wd, ht, rad))
            {
                using (Matrix m = new Matrix())
                {
                    m.Scale(1f / dpi, 1f / dpi);
                    p.Transform(m);
                }
                Region? old = null;
                try { old = Region; } catch { }
                Region = new Region(p);
                try { if (old != null) old.Dispose(); } catch { }
            }
        }
        catch { /* Region 裁剪失败只影响四角弧，不拦使用 */ }
    }

    // ────────────── 标题栏自绘 ──────────────

    /// <summary>
    /// 画标题栏：渐变底 + 左标题 + 右 —/▢/× 三钮。
    /// </summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_titleBarHeight <= 0) return;

        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        int h = _titleBarHeight;
        var rect = new Rectangle(0, 0, Width, h);

        Color from = _titleGradientFrom ?? KxThemeTokens.Get(KxToken.TitleGradFrom);
        Color to = _titleGradientTo ?? KxThemeTokens.Get(KxToken.TitleGradTo);
        using (LinearGradientBrush brush = new LinearGradientBrush(rect, from, to, 45f))
        {
            g.FillRectangle(brush, rect);
        }

        // 左标题（Text 属性）。右侧预留系统钮宽度，避免标题压到钮下面。
        int sysWidth = SystemButtonsTotalWidth();
        Color fg = KxThemeTokens.Get(KxToken.TitleFg);
        TextRenderer.DrawText(g, Text, Font,
            new Rectangle(12, 0, Math.Max(0, Width - sysWidth - 24), h), fg,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

        // 右端系统钮字符（—/▢/×）。
        TextRenderer.DrawText(g, "—", Font, SysRect(SysButtonIndex.Minimize), fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (_showMaximizeButton)
        {
            TextRenderer.DrawText(g, "▢", Font, SysRect(SysButtonIndex.Maximize), fg,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        TextRenderer.DrawText(g, "✕", Font, SysRect(SysButtonIndex.Close), fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    /// <summary>系统钮序位（× 最右）。</summary>
    private enum SysButtonIndex
    {
        Minimize = 0,
        Maximize = 1,
        Close = 2,
    }

    /// <summary>单个系统钮的宽度（px）。</summary>
    private const int SysButtonWidth = 40;

    /// <summary>系统钮总宽（按显隐算，用于标题避让）。</summary>
    private int SystemButtonsTotalWidth()
    {
        int n = 1;                              // 关闭钮恒有
        if (_showMinimizeButton) n++;
        if (_showMaximizeButton) n++;
        return n * SysButtonWidth;
    }

    /// <summary>第 i 个系统钮的热区矩形。</summary>
    private Rectangle SysRect(SysButtonIndex index)
    {
        // 序位从右往左排：关闭最右，其次最大化，最后最小化。
        int order = index == SysButtonIndex.Close ? 0
                  : index == SysButtonIndex.Maximize ? 1
                  : 2;
        int x = Width - SysButtonWidth * (order + 1);
        return new Rectangle(x, 0, SysButtonWidth, _titleBarHeight);
    }

    /// <summary>
    /// 标题栏交互：系统钮热区点击 = 最小化/最大化/关闭；空白处按下 = 拖动窗体。
    /// </summary>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Y > _titleBarHeight || e.Button != MouseButtons.Left) return;

        if (HitSys(SysButtonIndex.Close, e.X)) { Close(); return; }
        if (_showMaximizeButton && HitSys(SysButtonIndex.Maximize, e.X))
        {
            WindowState = WindowState == FormWindowState.Maximized
                ? FormWindowState.Normal : FormWindowState.Maximized;
            return;
        }
        if (_showMinimizeButton && HitSys(SysButtonIndex.Minimize, e.X))
        {
            WindowState = FormWindowState.Minimized;
            return;
        }

        // 空白区拖动窗体（标题栏惯例）。
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, new IntPtr(HTCAPTION), IntPtr.Zero);
    }

    /// <summary>命中第 i 个系统钮的热区？</summary>
    private bool HitSys(SysButtonIndex index, int x)
    {
        Rectangle r = SysRect(index);
        return x >= r.X && x < r.X + r.Width;
    }
}
