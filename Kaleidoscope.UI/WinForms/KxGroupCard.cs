// =========================================================================
// KxGroupCard：带悬浮胶囊标题的分组卡片（V1.5.0 新增，自宿主 HJVision
//   AppTheme.ThemeGroupCard 下沉）
//
// 【干什么】一张"圆角面板 + 左上角悬浮胶囊标题"的卡片容器（mockup 的 .groupbox）：
//   ① 卡片本体 = 圆角矩形（默认 10px）+ 1px 弱边框，底色取 PanelBg；
//   ② 标题胶囊跨在卡片上边框上（y = 卡片 Top - 9），胶囊底与卡片同色，
//      因而视觉上"咬掉"了边框一小段——这是 mockup .gb-t 的原样效果；
//   ③ 胶囊内文字默认主色加粗，可用 TitleForeColor 覆盖（品牌页等特殊场景）。
//
// 【为什么标题胶囊必须挂在 Parent 上，而不是卡片自己的 Controls 里】
//   WinForms 的子控件会被父控件的客户区裁剪：胶囊顶部在卡片 Top-9，
//   若挂在卡片内，超出卡片上边界的那半截会被直接裁掉（不是画不到，是窗口
//   子控件区域被裁剪）。唯一解 = 把胶囊挂到卡片的父容器上，用绝对坐标
//   （Parent 坐标系）摆位——宿主 V4.4.335 实拍验证过，勿改回。
//
// 【怎么接】（顺序很重要）
//     var card = new KxGroupCard("设备通讯");
//     card.Size = new Size(420, 260);
//     card.Location = new Point(16, 40);
//     parent.Controls.Add(card);
//     card.EnsureTitlePill();      // ← 必须在 Add 之后调（此时 Parent 才非空）
//   运行中改标题：card.SetTitle("设备通讯 · 3 台");
//   容器滚动/卡片换位：库内已挂 ParentChanged/LocationChanged 自动跟随，
//   若宿主自己搬动了父容器坐标，再调一次 EnsureTitlePill() 即可。
//
// 【换肤】句柄存活期间订阅 KxThemeTokens.Changed：卡片底色/边框/文字/胶囊
//   全部实时跟随，调用方零接线。句柄销毁即退订，不留静态引用。
//
// 【线程】UI 线程构造与使用（WinForms 常规纪律）。
// =========================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 带悬浮胶囊标题的分组卡片。颜色只走 <see cref="KxThemeTokens"/> 语义键。
/// <para>标题胶囊挂在卡片的父容器上（跨边界显示），因此必须等卡片加入父容器后
/// 调 <see cref="EnsureTitlePill"/>。用法见类文件头。</para>
/// </summary>
public class KxGroupCard : Panel
{
    /// <summary>卡片标题原文。</summary>
    private string _title = "";

    /// <summary>悬浮胶囊标题（挂在 Parent 上，不是本控件的子控件）。</summary>
    private Panel? _titlePill;

    /// <summary>标题字体（卡片持有并负责释放；胶囊绘制/测量共用）。</summary>
    private Font? _titleFont;

    /// <summary>构造时实测的 DPI 缩放（圆角/胶囊几何按它放大，运行中不变）。</summary>
    private readonly float _scale = 1f;

    /// <summary>圆角半径（逻辑像素，默认 10；绘制时乘 DPI 缩放）。</summary>
    private int _cornerRadius = 10;

    /// <summary>
    /// 标题文字色；<see cref="Color.Empty"/>（默认）= 跟随 <see cref="KxToken.Accent"/>。
    /// <para>只影响标题胶囊里的文字，不影响卡片正文。</para>
    /// </summary>
    public Color TitleForeColor { get; set; } = Color.Empty;

    /// <summary>无参构造（Designer 需要）；标题为空，之后用 <see cref="SetTitle"/> 设。</summary>
    public KxGroupCard() : this("")
    {
    }

    /// <summary>
    /// 构造并设标题。构造只准备卡片本体；标题胶囊要等
    /// <see cref="EnsureTitlePill"/>（卡片加入父容器后）才真正建出来。
    /// </summary>
    /// <param name="title">卡片标题（null 按空串处理）。</param>
    public KxGroupCard(string? title)
    {
        _title = title ?? "";
        // 卡片背景由 OnPaint 自己画圆角（含边框），交给主题接管刷色会盖掉圆角。
        Tag = "NoThemeSelf";
        BackColor = KxThemeTokens.Get(KxToken.PanelBg);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.ResizeRedraw, true);
        try
        {
            typeof(Control).GetProperty("DoubleBuffered",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.SetValue(this, true, null);
        }
        catch { /* 反射失败退化：单缓冲，仅闪烁风险 */ }
        try
        {
            using (Graphics g = CreateGraphics()) { _scale = g.DpiX / 96f; }
        }
        catch { _scale = 1f; }
        _titleFont = CreateTitleFont();

        // 卡片位置/父容器变化 → 挂件跟随（挂件在 Parent 坐标系里）。
        LocationChanged += delegate { SyncTitlePillPlacement(); };
        ParentChanged += delegate { EnsureTitlePill(); };
        // 卡片隐藏/显示时挂件同步（挂件不在本控件树里，不会自动继承 Visible）。
        VisibleChanged += delegate
        {
            try { if (_titlePill != null && !_titlePill.IsDisposed) _titlePill.Visible = Visible; }
            catch { /* 销毁竞态忽略 */ }
        };
    }

    /// <summary>当前标题（读：宿主/探针用；写请走 <see cref="SetTitle"/> 以触发重排）。</summary>
    public string Title
    {
        get { return _title; }
        set { SetTitle(value); }
    }

    /// <summary>卡片圆角半径（逻辑像素，默认 10；&lt;2 时钳到 2）。</summary>
    public int CornerRadius
    {
        get { return _cornerRadius; }
        set { _cornerRadius = Math.Max(2, value); Invalidate(); }
    }

    /// <summary>
    /// 改标题（幂等）：已建胶囊时立即按新文字重排宽度并重画。
    /// <para>胶囊尚未建出（还没进父容器）时只记文本，等 EnsureTitlePill 再建。</para>
    /// </summary>
    /// <param name="title">新标题。</param>
    public void SetTitle(string? title)
    {
        _title = title ?? "";
        if (_titlePill != null && !_titlePill.IsDisposed) RebuildTitlePill();
    }

    /// <summary>
    /// 建/刷新悬浮标题胶囊（**必须在卡片加入父容器之后调**，构造期 Parent 为空调了无效）。
    /// <para>内部幂等：重复调用只是重排位置与尺寸，可安全用于滚动/换位后的跟随。</para>
    /// </summary>
    public void EnsureTitlePill()
    {
        if (Parent == null) return;
        RebuildTitlePill();
    }

    /// <summary>标题胶囊是否已挂到父容器（探针用；正常显示前应为 true）。</summary>
    public bool TitlePillReady
    {
        get { return _titlePill != null && !_titlePill.IsDisposed && _titlePill.Parent != null; }
    }

    /// <summary>标题字体（微软雅黑 8.5pt 加粗，与宿主 mockup .gb-t 同口径）。</summary>
    private static Font CreateTitleFont()
    {
        try { return new Font("微软雅黑", 8.5F, FontStyle.Bold); }
        catch { return new Font(FontFamily.GenericSansSerif, 8.5F, FontStyle.Bold); }
    }

    /// <summary>
    /// 建/刷新标题胶囊：量文字宽 → 建 Panel 挂 Parent → 设胶囊 Region → 摆位。
    /// <para>胶囊宽度 = 文字宽 + 20（左右各 10 内边距），高度 = 18 逻辑像素 × DPI。</para>
    /// </summary>
    private void RebuildTitlePill()
    {
        try
        {
            if (Parent == null) return;
            if (_titleFont == null) _titleFont = CreateTitleFont();

            if (_titlePill == null || _titlePill.IsDisposed)
            {
                _titlePill = new Panel();
                _titlePill.Tag = "NoThemeSelf";
                // 胶囊底色 = 卡片色（压住卡片上边框，形成"咬边"效果）；
                // Region 之外露出的部分也会是这个色，所以必须与卡片同色。
                _titlePill.BackColor = KxThemeTokens.Get(KxToken.PanelBg);
                try
                {
                    typeof(Control).GetProperty("DoubleBuffered",
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                        ?.SetValue(_titlePill, true, null);
                }
                catch { /* 反射失败：单缓冲 */ }
                _titlePill.Paint += TitlePillPaint;
            }

            Size ts = TextRenderer.MeasureText(_title, _titleFont, Size.Empty, TextFormatFlags.SingleLine);
            int pillW = ts.Width + 26;                              // 左右各 10 内边距 + 6px 抗字形 overhang 余量
            int pillH = (int)Math.Round(18 * _scale);
            if (pillH < 12) pillH = 12;                             // 极端 DPI 兜底

            // 父容器变化时迁移（例如卡片被移到另一个面板）。
            if (_titlePill.Parent != Parent)
            {
                try { if (_titlePill.Parent != null) _titlePill.Parent.Controls.Remove(_titlePill); }
                catch { /* 旧父已销毁 */ }
                Parent.Controls.Add(_titlePill);
            }

            _titlePill.Size = new Size((int)Math.Round(pillW * _scale), pillH);
            // 胶囊 Region：全胶囊硬裁（Panel 是矩形控件，不裁四角会露底色直角）。
            // FillPath 只画路径内部、不铺满矩形，Region 与路径同源才不会出现直角块。
            try
            {
                Region? oldRgn = _titlePill.Region;
                _titlePill.Region = new Region(KxRoundPath.Capsule(
                    Math.Max(1, _titlePill.Width - 1), Math.Max(1, _titlePill.Height - 1)));
                try { if (oldRgn != null) oldRgn.Dispose(); } catch { }
            }
            catch { /* Region 失败退化为直角胶囊，仅四角色差 */ }

            SyncTitlePillPlacement();
            _titlePill.BringToFront();      // 压在卡片上（后加的子控件可能盖住它）
            _titlePill.Invalidate();
            Invalidate();                   // 卡片边缘被压住的一段也要重画
        }
        catch { /* 挂件失败只影响标题外观，不反噬宿主 */ }
    }

    /// <summary>
    /// 摆正胶囊位置：Parent 坐标系 = 卡片 Left/Top + 偏移（x=12、y=-9，均乘 DPI）。
    /// <para>胶囊比卡片高半截，y 为负是设计意图（跨在上边框上）。</para>
    /// </summary>
    private void SyncTitlePillPlacement()
    {
        try
        {
            if (_titlePill == null || _titlePill.IsDisposed) return;
            if (_titlePill.Parent == null) return;
            if (_titlePill.Parent != Parent) return;
            _titlePill.Location = new Point(
                Left + (int)Math.Round(12f * _scale),
                Top - (int)Math.Round(9f * _scale));
        }
        catch { /* 销毁竞态忽略 */ }
    }

    /// <summary>
    /// 胶囊绘制：与 Region 同源的胶囊路径 + 1px 弱边框 + 主色加粗文字。
    /// <para>只 FillPath 路径内部，不铺整个矩形——铺矩形会让四角出现底色直角块
    /// （宿主 V4.4.338 目检结论）。</para>
    /// </summary>
    private void TitlePillPaint(object? sender, PaintEventArgs e)
    {
        try
        {
            Panel p = (Panel)sender!;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Color bg = KxThemeTokens.Get(KxToken.PanelBg);
            // Region 是硬裁剪，控件 BackColor 必须与胶囊色一致，
            // 否则路径与 Region 之间的亚像素缝隙会漏出旧色。
            if (p.BackColor != bg) p.BackColor = bg;

            using (GraphicsPath path = KxRoundPath.CapsulePath(
                new Rectangle(0, 0, Math.Max(1, p.Width - 1), Math.Max(1, p.Height - 1)), p.Height))
            {
                using (SolidBrush fb = new SolidBrush(bg))
                    e.Graphics.FillPath(fb, path);
                using (Pen pen = new Pen(KxThemeTokens.Get(KxToken.Border), 1f))
                    e.Graphics.DrawPath(pen, path);
            }

            Color titleInk = TitleForeColor.IsEmpty
                ? KxThemeTokens.Get(KxToken.Accent)
                : TitleForeColor;
            Font f = _titleFont ?? CreateTitleFont();
            TextRenderer.DrawText(e.Graphics, _title, f,
                new Rectangle(10, 0, Math.Max(1, p.Width - 20), p.Height), titleInk,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis);
        }
        catch { /* 胶囊绘制异常不反噬宿主 */ }
    }

    /// <summary>句柄创建：订阅主题变更（句柄期订阅 = 不留静态引用）。</summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        KxThemeTokens.Changed += OnThemeTokensChanged;
    }

    /// <summary>句柄销毁：退订。</summary>
    protected override void OnHandleDestroyed(EventArgs e)
    {
        KxThemeTokens.Changed -= OnThemeTokensChanged;
        base.OnHandleDestroyed(e);
    }

    /// <summary>主题变更：刷卡片底、重画，并重建胶囊（胶囊色/字色都要跟）。</summary>
    private void OnThemeTokensChanged(object? sender, EventArgs e)
    {
        try
        {
            if (IsDisposed) return;
            BackColor = KxThemeTokens.Get(KxToken.PanelBg);
            if (_titlePill != null && !_titlePill.IsDisposed) _titlePill.Invalidate();
            Invalidate();
        }
        catch { /* 销毁竞态忽略 */ }
    }

    /// <summary>
    /// 卡片四角背景：铺父链第一个不透明色（伪透明），圆角外与父容器融合。
    /// <para>为什么不能只依赖 BackColor：圆角路径外的像素属于本控件客户区，
    /// WinForms 会用 BackColor 铺满整矩形，圆角外就是直角色块。</para>
    /// </summary>
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        try
        {
            Color parentBg = KxThemeTokens.ResolveOpaqueBackColor(Parent,
                KxThemeTokens.Get(KxToken.FormBg));
            using (SolidBrush pb = new SolidBrush(parentBg))
                e.Graphics.FillRectangle(pb, ClientRectangle);
        }
        catch { /* 铺底失败：OnPaint 的圆角仍会盖住大部分区域 */ }
    }

    /// <summary>绘制卡片本体：圆角矩形底 + 1px 弱边框。</summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            Color want = KxThemeTokens.Get(KxToken.PanelBg);
            if (BackColor != want) BackColor = want;    // 供卡片内伪透明子控件取 Parent.BackColor
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;

            int rad = (int)Math.Round(_cornerRadius * _scale);
            if (rad < 2) rad = 2;
            Rectangle r = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
            using (GraphicsPath path = KxRoundPath.RoundRectPath(r, rad))
            {
                using (SolidBrush fb = new SolidBrush(KxThemeTokens.Get(KxToken.PanelBg)))
                    e.Graphics.FillPath(fb, path);
                using (Pen pen = new Pen(KxThemeTokens.Get(KxToken.Border), 1f))
                    e.Graphics.DrawPath(pen, path);
            }
        }
        catch { /* 卡片绘制异常不反噬宿主 */ }
    }

    /// <summary>释放：退订由句柄销毁兜底；这里释放挂件与标题字体（挂件挂在 Parent 上，必须手工清）。</summary>
    /// <param name="disposing">true = 托管资源释放路径。</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            try
            {
                if (_titlePill != null)
                {
                    _titlePill.Paint -= TitlePillPaint;
                    if (!_titlePill.IsDisposed) _titlePill.Dispose();
                }
            }
            catch { /* 父容器已销毁 */ }
            _titlePill = null;
            try { if (_titleFont != null) _titleFont.Dispose(); } catch { }
            _titleFont = null;
        }
        base.Dispose(disposing);
    }
}
