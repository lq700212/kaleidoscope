// =========================================================================
// KxPillLabel：自绘圆角/胶囊色块标签（V1.3.0 新增）
//
// 【干什么】给"纯色块 + 居中文字"的标签（OK/NG 计数徽标、状态灯等）提供
//   **真正圆角**的外观：自绘圆角底 + 描边 + 文字。
//
// 【为什么不能只靠 Region 裁（实拍踩过，勿推翻）】
//   原生 Label/Button 的底色是**系统按矩形画的**，Region 只是把矩形四角"切掉"——
//   切出来的边缘是**直线 + 一小段圆弧**，视觉上不是圆角而是"鼓包"
//   （实拍：OK/NG 徽标两端像被挤过的胶囊，端部有明显的直边与错位）。
//   真正的圆角必须**自己用 GraphicsPath 画出来**（抗锯齿的弧线）。
//   ⇒ 纯色控件要么换成自绘控件（本类 / KxPillButton / KxPillPanel），
//     要么就接受"方块"——不要再用 Region 裁出假圆角。
//
// 【怎么接】
//     var lbl = new KxPillLabel { Text = "OK: 0", BackColor = Color.Green, ForeColor = Color.White };
//     // 事件/属性与原生 Label 一致（继承 Label）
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
/// 自绘圆角/胶囊色块标签（继承 Label，事件与属性与原生一致）。
/// </summary>
[ToolboxItem(true)]
public class KxPillLabel : Label
{
    private KxPillShape _pillShape = KxPillShape.Capsule;
    private int _pillRadius = 8;
    private Color? _borderColor;

    /// <summary>构造：自绘 + 双缓冲。</summary>
    public KxPillLabel()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint
                  | ControlStyles.UserPaint
                  | ControlStyles.OptimizedDoubleBuffer
                  | ControlStyles.ResizeRedraw, true);
        TextAlign = ContentAlignment.MiddleCenter;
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

    /// <summary>描边色；null = 不描边（默认）。</summary>
    public Color? BorderColor
    {
        get { return _borderColor; }
        set { _borderColor = value; Invalidate(); }
    }

    /// <summary>
    /// 自裁 Region（自绘控件必须裁，否则四角外是"空洞"会露底色）。
    /// <para>口径与绘制路径同源（见 <see cref="KxRoundPath.OuterRegion"/>）。</para>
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

    /// <summary>
    /// 画：圆角底 + 可选描边 + 文字（继承 Label 的文字绘制行为）。
    /// </summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        Rectangle rect = new Rectangle(0, 0, Width, Height);
        if (rect.Width <= 2 || rect.Height <= 2) return;

        // 圆角底（自绘 → 端头是真正的半圆，不是"切"出来的鼓包）。
        using (GraphicsPath path = KxRoundPath.InnerPath(rect,
            _pillShape == KxPillShape.Capsule, _pillRadius))
        {
            using (SolidBrush brush = new SolidBrush(BackColor))
            {
                g.FillPath(brush, path);
            }
            if (_borderColor.HasValue && _borderColor.Value.A > 0)
            {
                using (var strokePath = KxRoundPath.StrokePath(rect.Width, rect.Height,
                    _pillShape == KxPillShape.Capsule, _pillRadius))
                using (var pen = new Pen(_borderColor.Value, 1f))
                    g.DrawPath(pen, strokePath);

            }
        }

        // 文字（沿用 Label 的对齐与自动换行语义）。
        TextRenderer.DrawText(g, Text, Font, rect, ForeColor,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }
}
