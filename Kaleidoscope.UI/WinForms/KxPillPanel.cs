// =========================================================================
// KxPillPanel：WinForms 自绘圆角/胶囊面板（V1.1.0 新增）
//
// 【干什么】一个"纯色圆角块"控件：画圆角/胶囊底 + 可选描边 + 可选文字。
//   典型用途：
//   · 标题栏 OK/NG 计数徽标（绿块/红块 + 白字，现场要求 OK=绿、NG=红）；
//   · 状态胶囊（"● 已连接" / "● 监听就绪" 这类圆点灯）；
//   · 任何"纯色矩形看起来太锐利"的场合。
//
// 【为什么不用 Panel + Region 就行】
//   Region 裁剪对纯色控件确实有效（蓝底白字按钮裁完就是干净胶囊），
//   **但裁不出抗锯齿边缘**——Region 是像素级硬裁，弧线呈台阶状锯齿，
//   正是用户说的"太锐利"。自绘走 GDI+ GraphicsPath + AntiAlias，弧线平滑。
//   本控件还额外提供描边能力（Region 做不到）。
//
// 【怎么接】
//     var badge = new KxPillPanel { Text = "OK: 0", Accent = Color.FromArgb(46,158,107) };
//     badge.Font = new Font("微软雅黑", 11F, FontStyle.Bold);
//     badge.ForeColor = Color.White;
//   形状：PillShape=Capsule（默认，两端半圆）/ Rounded（8px 圆角矩形）。
//
// 【文字绘制】文字垂直水平居中；AutoSize 不支持（宽度由宿主给），
//   但可用 TextAlign 调整。文字用 TextRenderer（ClearType），
//   与系统控件文字清晰度一致。
//
// 【线程】UI 线程构造与使用（WinForms 常规纪律）。
// =========================================================================

using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 自绘圆角/胶囊面板（纯色块 + 可选文字 + 可选描边）。
/// <para>替代"Label 设 BackColor + Region 裁剪"的写法：支持描边、换肤时一键重刷。</para>
///
/// <para><b>与原生 Label + Region 的取舍</b>（PoC 实测，2026-12-03）：
/// 原生 Label 套 Region 裁出来是<b>完美胶囊</b>（系统把整个矩形铺满，裁完四角
/// 是父底色、无残影），且零自绘开销。本控件多出来的价值是<b>描边</b>与
/// <b>换肤重刷</b>；若只要纯色块，宿主用原生 Label + <see cref="KxPillApplier"/>
/// 更省事。<b>用本控件时建议同时套 Region 裁剪</b>，否则四角外是空洞。</para>
/// </summary>
[ToolboxItem(true)]
public class KxPillPanel : Control
{
    // ---- 外观参数 ----
    private Color _accent = Color.FromArgb(52, 152, 219);
    private Color _borderColor = Color.Transparent;
    private int _borderWidth;
    private KxPillShape _pillShape = KxPillShape.Capsule;
    private int _pillRadius = 8;

    /// <summary>构造：自绘 + 双缓冲 + 文字居中。</summary>
    public KxPillPanel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint
                  | ControlStyles.UserPaint
                  | ControlStyles.OptimizedDoubleBuffer
                  | ControlStyles.ResizeRedraw, true);
        ForeColor = Color.White;
        // 【关键：自绘控件必须自己套 Region 裁剪】
        // 自绘只画了圆角路径，四角外是"空洞"，不裁会露出底层色块（黑角残影）。
        ApplySelfRegion();
    }

    /// <summary>自裁 Region（按当前尺寸建圆角/胶囊裁剪区）。</summary>
    private void ApplySelfRegion()
    {
        try
        {
            if (Width <= 1 || Height <= 1) return;
            Region? old = null;
            try { old = Region; } catch { }
            Region = KxRoundPath.OuterRegion(Width, Height, _pillShape == KxPillShape.Capsule, _pillRadius);
            try { if (old != null) old.Dispose(); } catch { }
        }
        catch { /* 裁剪失败只影响四角弧 */ }
    }

    /// <summary>尺寸变化后重裁 Region。</summary>
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ApplySelfRegion();
        // 同上：Region 差集失效区不够，外部 Scale 后内容会被裁（V1.8.1）。
        Invalidate();
    }

    /// <summary>
    /// 文字对齐（<see cref="ContentAlignment"/>；默认 MiddleCenter）。
    /// <para>注意：Control 基类没有 TextAlign 属性（那是 Label 专有），
    /// 所以本控件自建一个同名属性，口径与 Label 对齐方便宿主迁移。</para>
    /// </summary>
    [DefaultValue(ContentAlignment.MiddleCenter)]
    public ContentAlignment TextAlign { get; set; } = ContentAlignment.MiddleCenter;

    /// <summary>块底色（默认品牌蓝 52,152,219；宿主按语义改成绿/红/黄等）。</summary>
    public Color Accent
    {
        get { return _accent; }
        set { if (_accent.ToArgb() != value.ToArgb()) { _accent = value; Invalidate(); } }
    }

    /// <summary>描边色；默认 Transparent（不描边）。</summary>
    public Color BorderColor
    {
        get { return _borderColor; }
        set { if (_borderColor.ToArgb() != value.ToArgb()) { _borderColor = value; Invalidate(); } }
    }

    /// <summary>描边宽度（px，0 = 不描边）。</summary>
    public int BorderWidth
    {
        get { return _borderWidth; }
        set { if (_borderWidth != value) { _borderWidth = value; Invalidate(); } }
    }

    /// <summary>形状档位：胶囊（默认）/ 圆角矩形。</summary>
    public KxPillShape PillShape
    {
        get { return _pillShape; }
        set { if (_pillShape != value) { _pillShape = value; ApplySelfRegion(); Invalidate(); } }
    }

    /// <summary>圆角矩形的半径（px，Rounded 档生效；默认 8）。</summary>
    public int PillRadius
    {
        get { return _pillRadius; }
        set { if (_pillRadius != value) { _pillRadius = value; ApplySelfRegion(); Invalidate(); } }
    }

    /// <summary>
    /// 文字（继承自 Control）。
    /// <para>不重写 setter：改用 <see cref="OnTextChanged"/> 触发重绘——
    /// 重写会与 net8 目标的可空注解（string? vs string）打架，徒增警告。</para>
    /// </summary>
    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    /// <summary>重刷外观（宿主换肤后调用）。</summary>
    public void RefreshPillColors()
    {
        Invalidate();
    }

    /// <summary>画圆角块 + 描边 + 居中文字。</summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        Rectangle rect = new Rectangle(0, 0, Width, Height);
        if (rect.Width <= 2 || rect.Height <= 2) return;

        // 【V1.3.0 口径】绘制路径内缩 1px、半径同步少 1（与 Region 外扩配对），
        // 描边完整落在裁剪区内侧，圆弧平滑无断口。
        using (GraphicsPath path = KxRoundPath.InnerPath(rect,
            _pillShape == KxPillShape.Capsule, _pillRadius))
        {
            using (SolidBrush brush = new SolidBrush(Enabled ? _accent : SystemColors.Control))
            {
                g.FillPath(brush, path);
            }
            if (_borderWidth > 0 && _borderColor.A > 0)
            {
                // 【V1.3.0】描边画在**内缩路径**上（描边完整落在 Region 内侧、
                // 不会被 1-bit 硬裁出断口）。
                using (var strokePath = KxRoundPath.StrokePath(rect.Width, rect.Height,
                    _pillShape == KxPillShape.Capsule, _pillRadius))
                using (var pen = new Pen(_borderColor, _borderWidth))
                {
                    g.DrawPath(pen, strokePath);
                }
            }
        }

        // 文字：按 TextAlign 摆放（默认 MiddleCenter）。
        if (!string.IsNullOrEmpty(Text))
        {
            // ContentAlignment → TextFormatFlags 的换算（Label 内部同款口径）。
            // 注意 ContentAlignment 的枚举是 TopLeft/TopCenter/MiddleLeft/...，
            // 没有裸的 Top/Bottom，要按"含 Top*" / "含 Middle*" 判断。
            TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            flags |= (TextAlign & ContentAlignment.MiddleRight) != 0 ? TextFormatFlags.Right
                   : (TextAlign & ContentAlignment.MiddleLeft) != 0 ? TextFormatFlags.Left
                   : TextFormatFlags.HorizontalCenter;
            flags |= (TextAlign & ContentAlignment.MiddleCenter) != 0 ? TextFormatFlags.VerticalCenter
                   : (TextAlign & ContentAlignment.BottomRight) != 0 || (TextAlign & ContentAlignment.BottomLeft) != 0
                     ? TextFormatFlags.Bottom
                   : TextFormatFlags.Top;

            TextRenderer.DrawText(g, Text, Font, rect, Enabled ? ForeColor : SystemColors.GrayText, flags);
        }
    }
}
