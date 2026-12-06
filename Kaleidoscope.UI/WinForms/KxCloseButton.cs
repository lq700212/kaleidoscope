// =========================================================================
// KxCloseButton：自绘关闭按钮（✕，悬停变红）（V1.1.0 新增）
//
// 【干什么】圆角弹窗右上角的关闭按钮：
//   默认透明底 + 白色 ✕ 字符；**鼠标悬停时整块变红**（Windows 惯例，
//   用户一眼就知道"这扇窗要关掉"）；按下时红得更深一点。
//
// 【为什么不用原生 Button】
//   ① 原生 Button 的**边框与焦点虚线框是系统绘制**的，套 Region 裁不掉，
//      在自绘的蓝色标题栏上会露出一圈系统灰边（很脏）；
//   ② 原生 Button 做不出"悬停整块变红"的干净效果（Flat 模式的 MouseOverBackColor
//      会带系统边框与文字残留）；
//   ③ 自绘能保证与圆角标题栏**完全贴合**（同一个抗锯齿边缘，无系统边框）。
//
// 【怎么接】
//     var btnClose = new KxCloseButton();
//     btnClose.Click += (s, e) => form.Close();
//     bar.Controls.Add(btnClose);      // 挂到标题栏 Panel 上（Dock=Right）
//
// 【尺寸】默认 40×40（与库内 KxRoundForm 的系统钮口径一致）；
//   字符 ✕ 用 U+2715，字体微软雅黑 10F。
//
// 【线程】UI 线程构造与使用（WinForms 常规纪律）。
// =========================================================================

using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 自绘关闭按钮（✕，悬停变红）。
/// <para><b>为什么继承 Label 而不是 Button/Control</b>（三次实拍踩坑后的结论）：
/// Button 有系统焦点框/边框（自绘横幅上露灰边，且焦点框画成白方块）；
/// Control 的自绘 OnPaint 在部分 Dock 场景下不被稳定调用（关闭钮位置正确却不显示）。
/// Label 行为最简单——只画文字与背景，自绘路径最可靠，且本控件只需要"点一下 + 画个 ✕"。</para>
/// </summary>
[ToolboxItem(true)]
public class KxCloseButton : Label
{
    // ---- 配色 ----
    private Color _glyphColor = Color.White;
    private Color _hoverBack = Color.FromArgb(232, 17, 35);   // Windows 惯例红
    private Color _pressedBack = Color.FromArgb(196, 12, 28);

    // ---- 交互态 ----
    private bool _hovered;
    private bool _pressed;

    /// <summary>构造：自绘 + 无边框 + 无焦点框 + 光标手型。</summary>
    public KxCloseButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint
                  | ControlStyles.UserPaint
                  | ControlStyles.OptimizedDoubleBuffer
                  | ControlStyles.ResizeRedraw, true);
        // Label 默认无边框；显式关掉文本对齐的自动处理（文字自绘，不用它）。
        Text = string.Empty;
        // 不参与 Tab 序列（关闭钮不该抢焦点）、光标手型。
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Cursor = Cursors.Hand;
        // 【不要设 BackColor = Transparent】
        // Label 在 SupportsTransparentBackColor=false 时设 Transparent 会抛
        // InvalidOperationException("控件不支持透明背景色")（实拍踩过）。
        // 本控件是自绘的：OnPaint 只在悬停/按下时画红底，平时**什么都不画**
        // （OnPaintBackground 留空），底下横幅的蓝自然透出来——不需要透明背景。
        BackColor = Color.FromArgb(52, 152, 219);   // 与横幅同色（兜底，防闪色）
    }

    /// <summary>不画系统背景（底色由 OnPaint 按状态决定；平时留空透出父容器）。</summary>
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // 留空：自绘控件不铺背景，避免盖住标题栏的蓝、也避免盖掉悬停时的红底。
    }

    /// <summary>✕ 字符颜色（默认白）。</summary>
    public Color GlyphColor
    {
        get { return _glyphColor; }
        set { if (_glyphColor.ToArgb() != value.ToArgb()) { _glyphColor = value; Invalidate(); } }
    }

    /// <summary>悬停底色（默认 Windows 惯例红 232,17,35）。</summary>
    public Color HoverBackColor
    {
        get { return _hoverBack; }
        set { if (_hoverBack.ToArgb() != value.ToArgb()) { _hoverBack = value; Invalidate(); } }
    }

    /// <summary>按下底色（默认 196,12,28，比悬停深一点）。</summary>
    public Color PressedBackColor
    {
        get { return _pressedBack; }
        set { if (_pressedBack.ToArgb() != value.ToArgb()) { _pressedBack = value; Invalidate(); } }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        _pressed = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _pressed = false;
        Invalidate();
    }

    /// <summary>画：铺底色（常态=标题栏同色，悬停/按下=红）+ 自绘 ✕ 两条对角线。</summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        SmoothingMode oldSmooth = g.SmoothingMode;
        TextRenderingHint oldText = g.TextRenderingHint;
        // 【底色无条件自绘，不依赖 BackColor】
        // 自绘控件若不在 OnPaint 里铺底，WinForms 会用 BackColor（或系统默认黑）
        // 兜底 —— 而 BackColor 可能被宿主换肤刷成白色（AppTheme 的 Label 分支），
        // 表现为"关闭钮是一块白方块浮在蓝色横幅上"（实拍踩过）。
        // 所以底色由本控件自己画：常态=标题栏蓝，悬停/按下=红。
        Color back = _hovered || _pressed
            ? (_pressed ? _pressedBack : _hoverBack)
            : _normalBack;

        // 【抗锯齿必须先关掉再铺底 —— 实拍踩过的"左侧 1px 白竖线"根因】
        // GDI+ 在 SmoothingMode=AntiAlias 下光栅化 FillRectangle 时，会把矩形
        // **边界像素做半透明混合**（当成多边形抗锯齿处理）→ 控件最左那一列
        // 变成"底色与父底色的 50% 混合"，在蓝横幅上就是一条**浅色竖线**
        // （实拍坐实：关闭钮左侧 1px 浅蓝白竖线，x=904 处像素 RGB(143,197,235)；
        //  改用 SmoothingMode.None 后该像素变回纯品牌蓝 RGB(52,152,219) ✓）。
        //
        // 【注意】不能用 FillPath 代替：FillPath 的抗锯齿边缘同样会做半透明混合，
        // 左边缘那一列照样出浅色竖线（实测 x=920 处 RGB(143,197,235)）。
        // 正解：矩形填充用 **SmoothingMode.None**（矩形本就不需要抗锯齿），
        // 画完再切回 AntiAlias 画 ✕（✕ 是斜线，必须 AA 才平滑）。
        g.SmoothingMode = SmoothingMode.None;
        using (SolidBrush brush = new SolidBrush(back))
        {
            g.FillRectangle(brush, new Rectangle(0, 0, Width, Height));
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        // ✕ 用**两条对角线自绘**，不用字符。
        // 【为什么不用 "✕" 字符】U+2715 在部分 Windows 字体（尤其微软雅黑的
        // 部分版本）里**没有字形**，会画成空白豆腐块（实拍踩过：右上角只剩
        // 一个白方块）。自绘两条线 100% 可控，且任何缩放/DPI 下都清晰。
        // 尺寸：取虚拟方框（40px，与标题栏系统钮同口径）的 1/6（约 6~7px），
        // 固定按 40×40 居中——Dock=Right 时控件高度会撑满标题栏（48px），
        // 若按实际高度算中心，✕ 会偏下（实拍踩过：叉偏到中下方）。
        const int kGlyphBox = 40;                 // 虚拟方框边长（与标题栏系统钮同口径）
        int half = kGlyphBox / 6;                 // 半长 ≈ 6~7px
        if (half < 4) half = 4;
        int cx = Width / 2;
        int cy = Height / 2;

        using (Pen pen = new Pen(_glyphColor, 1.6f))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            g.DrawLine(pen, cx - half, cy - half, cx + half, cy + half);
            g.DrawLine(pen, cx + half, cy - half, cx - half, cy + half);
        }

        g.SmoothingMode = oldSmooth;
        g.TextRenderingHint = oldText;
    }

    /// <summary>常态底色（默认品牌蓝 52,152,219，与弹窗标题栏同色）。</summary>
    private Color _normalBack = Color.FromArgb(52, 152, 219);

    /// <summary>
    /// 常态底色（宿主应传"标题栏的实际底色"，让按钮与横幅完全无缝）。
    /// <para>【为什么要可配】常态若画一个写死的蓝，而横幅底色因主题/DPI 略有差异，
    /// 视觉上就是"右上角一块颜色略深的方块"（实拍坐过）。
    /// 传横幅实际色即可完全无缝（实拍：深浅色主题下都能对齐）。</para>
    /// </summary>
    public Color NormalBackColor
    {
        get { return _normalBack; }
        set { if (_normalBack.ToArgb() != value.ToArgb()) { _normalBack = value; Invalidate(); } }
    }

    // ────────────── 顶部右角自绘圆角（贴最右时的关键）──────────────

    /// <summary>
    /// 顶部右角圆角半径（px，0 = 直角）。
    /// <para><b>为什么需要它</b>：无边框圆角弹窗的标题栏，其**右上角**正是窗体
    /// 圆角裁掉的位置。关闭按钮若要"整个贴到最右边"（用户要求），
    /// 它就会伸进那个被裁掉的角里 → 露出窗体底色，
    /// 视觉上是一块颜色不对的方块（实拍踩过：白方块 + 白 ✕）。</para>
    /// <para><b>⚠️ 实测结论（重要，勿推翻）</b>：本控件**自己**套 Region 切圆角
    /// 是**错的做法**——Region 是 1-bit 硬裁，GDI+ 的抗锯齿弧线被硬切后会留下
    /// 锯齿杂点（实测：标题栏右上角出现一列灰色 X 噪点）。
    /// 正解：**由标题栏 Panel 的 Region 统一裁**（KxTopCornerRegion），
    /// 关闭按钮保持矩形、贴最右即可——Panel 的 Region 会连带把按钮超出圆角
    /// 的那部分裁掉（实测 V2 方案：圆弧平滑、无任何杂点）。
    /// 所以本属性仅作"兜底"：宿主**不要**设它。</para>
    /// </summary>
    public int TopRightCornerRadius
    {
        get { return _topRightRadius; }
        set
        {
            int v = Math.Max(0, value);
            if (_topRightRadius == v) return;
            _topRightRadius = v;
            ApplySelfRegion();
            Invalidate();
        }
    }
    private int _topRightRadius;

    /// <summary>
    /// 自裁 Region（自绘控件必须裁，否则圆角外是"空洞"会露出底层色块）。
    /// <para>形状 = 直角矩形，但**顶部右角**按 <see cref="TopRightCornerRadius"/> 切圆。</para>
    /// </summary>
    private void ApplySelfRegion()
    {
        try
        {
            if (Width <= 1 || Height <= 1) return;
            Region? old = null;
            try { old = Region; } catch { }
            if (_topRightRadius > 0)
            {
                using (GraphicsPath p = BuildRegionPath())
                {
                    Region = new Region(p);
                }
            }
            else
            {
                // 半径 = 0 → 不需要任何裁剪（清掉旧 Region）。
                // 【为什么】关闭钮默认就是矩形，套一个矩形 Region 没有意义，
                // 反而让"是否被圆角裁剪"这个判据失真（测试断言用）。
                Region = null;
            }
            try { if (old != null) old.Dispose(); } catch { }
        }
        catch { /* 裁剪失败只影响四角弧 */ }
    }

    /// <summary>构建"顶部右角圆、其余直角"的裁剪路径。</summary>
    private GraphicsPath BuildRegionPath()
    {
        GraphicsPath p = new GraphicsPath();
        int w = Width, h = Height;
        int rad = Math.Max(0, Math.Min(_topRightRadius, Math.Min(w, h) / 2));
        if (rad <= 0)
        {
            p.AddRectangle(new Rectangle(0, 0, w, h));
            return p;
        }
        int d = rad * 2;
        // 从左下角起，顺时针：左边 → 上边 → 右上圆弧 → 右边 → 底边
        p.AddLine(0, h, 0, 0);                 // 左边
        p.AddLine(0, 0, w - d, 0);             // 上边
        p.AddArc(w - d, 0, d, d, 270, 90);     // 右上圆角
        p.AddLine(w, d, w, h);                 // 右边
        p.AddLine(w, h, 0, h);                 // 底边
        p.CloseFigure();
        return p;
    }

    /// <summary>尺寸变化后重裁 Region。</summary>
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ApplySelfRegion();
        // Region 一变，WinForms 只让"新旧 Region 差集"失效；外部 Control.Scale
        // 整体放大时失效区可能只覆盖一部分，OnPaint 的 ClipRectangle 只含残区，
        // 文字会被裁掉半截。必须显式全控件重绘（V1.8.1 实测于报表窗按钮）。
        Invalidate();
    }
}
