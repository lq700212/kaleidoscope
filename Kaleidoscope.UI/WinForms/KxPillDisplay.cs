// =========================================================================
// KxPillDisplay：WinForms 自绘圆角/胶囊"只读展示框"（V1.1.0 新增）
//
// 【干什么】一个"看起来是圆角输入框、实际只用来显示内容"的控件：
//   自绘圆角外壳 + 描边 + 单行文字（垂直居中），不可编辑、不可聚焦。
//   典型用途：扫码枪 SN 显示框、只读参数展示位、状态文本框。
//
// 【为什么单独做这个控件（不直接用 Label / KxPillInput）】
//   ① **Label 方案不够**：Label 的 FixedSingle 边框是**系统绘制**的，
//      Region 裁不动——PoC 实测：裁完边框线仍是直角（IrisVision 改造实拍坐实）。
//      所以显示框必须自绘外壳，不能靠"Label + Region"。
//   ② **KxPillInput 不合适**：它是输入控件（内嵌可编辑 TextBox），
//      而 SN 显示框是**只读**的——要不可编辑、不可聚焦、不参与 Tab 序列，
//      用输入控件反而多一层无用的 TextBox 与焦点处理。
//
// 【与 WPF 侧的关系】WPF 侧用 Label + Border 模板即可；WinForms 侧 Label
//   没有模板机制，只能自绘外壳（本控件）。
//
// 【怎么接】
//     var box = new KxPillDisplay { Text = "SN12345678", DisplayWidth = 220 };
//     box.Text = "SN999";        // 直接改（同 Label）
//     box.BorderColor = ...;     // 描边色
//     box.DisplayTextAlign = ContentAlignment.MiddleLeft;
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
/// 自绘圆角/胶囊只读展示框（显示文本，不可编辑）。
/// </summary>
[ToolboxItem(true)]
public class KxPillDisplay : Control
{
    // ---- 外观参数 ----
    private Color _accent = Color.FromArgb(52, 152, 219);
    private Color _borderColor = Color.FromArgb(200, 210, 225);
    private Color? _borderColorFocused = Color.FromArgb(52, 152, 219);
    private KxPillShape _pillShape = KxPillShape.Capsule;
    private int _pillRadius = 8;
    // 只读展示框默认不聚焦（TabStop=false），聚焦描边色留给宿主显式启用。

    /// <summary>构造：自绘 + 双缓冲 + 不可聚焦（TabStop=false）。</summary>
    public KxPillDisplay()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint
                  | ControlStyles.UserPaint
                  | ControlStyles.OptimizedDoubleBuffer
                  | ControlStyles.ResizeRedraw, true);
        // 只读展示：不可聚焦、不进 Tab 序列、默认透明底（外壳自己画底）。
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        ForeColor = Color.FromArgb(52, 73, 94);
        BackColor = Color.White;
    }

    /// <summary>主色（聚焦描边色来源）。</summary>
    public Color Accent
    {
        get { return _accent; }
        set { if (_accent.ToArgb() != value.ToArgb()) { _accent = value; Invalidate(); } }
    }

    /// <summary>描边色（默认 200,210,225）。</summary>
    public Color BorderColor
    {
        get { return _borderColor; }
        set { if (_borderColor.ToArgb() != value.ToArgb()) { _borderColor = value; Invalidate(); } }
    }

    /// <summary>聚焦描边色；null = 用 <see cref="Accent"/>。默认不聚焦（只读框）。</summary>
    public Color? BorderColorFocused
    {
        get { return _borderColorFocused; }
        set { _borderColorFocused = value; Invalidate(); }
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
    /// 文字对齐（<see cref="ContentAlignment"/>；默认 MiddleLeft）。
    /// <para>Control 基类没有 TextAlign（Label 专有），本控件自建同名属性便于迁移。</para>
    /// </summary>
    [DefaultValue(ContentAlignment.MiddleLeft)]
    public ContentAlignment DisplayTextAlign { get; set; } = ContentAlignment.MiddleLeft;

    /// <summary>文本变化时重绘（Control 默认不重绘自定义外观）。</summary>
    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    /// <summary>
    /// 自裁 Region（自绘控件必须裁，否则四角外是"空洞"会露底色）。
    /// <para>【V1.3.0 口径】Region 外扩（完整尺寸+完整半径），
    /// 绘制路径内缩 1px（见 <see cref="KxRoundPath.InnerPath"/>）——
    /// 两者配对，描边不会被 1-bit 硬裁出断口。</para>
    /// </summary>
    private void ApplySelfRegion()
    {
        try
        {
            if (Width <= 1 || Height <= 1) return;
            Region? old = null;
            try { old = Region; } catch { }
            Region = KxRoundPath.OuterRegion(Width, Height,
                _pillShape == KxPillShape.Capsule, _pillRadius);
            try { if (old != null) old.Dispose(); } catch { }
        }
        catch { /* 裁剪失败只影响四角弧 */ }
    }

    /// <summary>尺寸变化后重裁 Region。</summary>
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ApplySelfRegion();
        // 同上：Region 差集失效区不够，外部 Scale 后文字会被裁（V1.8.1）。
        Invalidate();
    }

    /// <summary>画外壳：圆角/胶囊底 + 描边 + 文字。</summary>
    /// <para>【V1.3.0 口径】绘制路径内缩 1px、半径同步少 1（与 Region 外扩配对）。</para>
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        Rectangle rect = new Rectangle(0, 0, Width, Height);
        if (rect.Width <= 2 || rect.Height <= 2) return;

        Color border = _borderColor;

        using (GraphicsPath path = KxRoundPath.InnerPath(rect,
            _pillShape == KxPillShape.Capsule, _pillRadius))
        {
            using (SolidBrush brush = new SolidBrush(Enabled ? BackColor : SystemColors.Control))
            {
                g.FillPath(brush, path);
            }
            using (var strokePath = KxRoundPath.StrokePath(rect.Width, rect.Height,
                _pillShape == KxPillShape.Capsule, _pillRadius))
            using (var pen = new Pen(border, 1f))
                g.DrawPath(pen, strokePath);

        }

        if (!string.IsNullOrEmpty(Text))
        {
            TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            flags |= (DisplayTextAlign & ContentAlignment.MiddleRight) != 0 ? TextFormatFlags.Right
                   : (DisplayTextAlign & ContentAlignment.MiddleLeft) != 0 ? TextFormatFlags.Left
                   : TextFormatFlags.HorizontalCenter;
            flags |= (DisplayTextAlign & ContentAlignment.MiddleCenter) != 0 ? TextFormatFlags.VerticalCenter
                   : (DisplayTextAlign & ContentAlignment.BottomRight) != 0 || (DisplayTextAlign & ContentAlignment.BottomLeft) != 0
                     ? TextFormatFlags.Bottom
                   : TextFormatFlags.Top;

            // 文字内缩 8px（左右），避免贴住弧线。
            Rectangle textRect = new Rectangle(8, 0, Math.Max(0, rect.Width - 16), rect.Height);
            TextRenderer.DrawText(g, Text, Font, textRect, Enabled ? ForeColor : SystemColors.GrayText, flags);
        }
    }
}
