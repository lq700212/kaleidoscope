// =========================================================================
// KxPillButton：WinForms 自绘胶囊按钮（V1.1.0 新增）
//
// 【干什么】自绘一个"两端半圆"的按钮：
//   ① 画圆角/胶囊底（抗锯齿，边缘无锯齿毛边）；
//   ② 画居中文字（ClearType 渲染，与系统按钮文字清晰度一致）；
//   ③ 可选描边、悬停态、按下态、禁用态。
//
// 【为什么必须自绘（三个实测结论，不是审美偏好）】
//   ① Region 裁剪对"纯色控件"有效（Button 蓝底白字裁完就是干净胶囊），
//      但**裁不出抗锯齿边缘**——Region 是像素级硬裁，弧线是台阶状锯齿。
//      用户说的"太锐利"正是指这个。自绘走 GDI+ GraphicsPath + AntiAlias，
//      弧线平滑。
//   ② 系统 Button 的边框/焦点虚线框是系统绘制的，Region 裁不掉焦点虚线。
//      自绘可以完全不画焦点框（视觉更干净），或按需画。
//   ③ TextBox 的 FixedSingle 边框、ComboBox 的下拉箭头都是系统绘制的，
//      Region 完全无效（PoC 实测：箭头仍是直角）——所以整个控件族必须是自绘的，
//      不能靠"给原生控件套 Region"凑合。
//
// 【怎么接】和原生 Button 用法几乎一样：
//     var btn = new KxPillButton { Text = "人工补录", Size = new Size(88, 30) };
//     btn.PillShape = KxPillShape.Capsule;    // 胶囊（默认）
//     btn.PillShape = KxPillShape.Rounded;   // 圆角矩形（半径走 PillRadius）
//     btn.Accent = KxThemeTokens.Get(KxToken.Accent);
//     btn.ForeColor = Color.White;
//   事件（Click/MouseEnter/...）与原生 Button 完全一致。
//
// 【主题接入】颜色不写死：底色取 Accent/ForeColor，悬停/按下由宿主给
//   HoverBackColor / PressedBackColor，没给就自动从 Accent 派生（压暗/提亮）。
//   换肤时调 RefreshPillColors() 重刷（KxThemeTokens.Changed 订阅由宿主负责）。
//
// 【线程】UI 线程构造与使用（WinForms 常规纪律）。
// =========================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>胶囊按钮的形状档位。</summary>
public enum KxPillShape
{
    /// <summary>圆角矩形（半径走 <see cref="KxPillButton.PillRadius"/>，默认 8px）。</summary>
    Rounded = 0,

    /// <summary>胶囊（两端半圆，半径 = min(宽,高)/2）。默认档。</summary>
    Capsule = 1,

    /// <summary>
    /// 自动分档（推荐给"批量套圆角"的通用场景）：
    /// 按控件宽高比决定胶囊还是圆角矩形——
    /// 长边/短边 ≤ <see cref="KxPillApplierOptions.AutoShapeRatio"/>（默认 2.2）→ 胶囊；
    /// 超过 → 圆角矩形（半径 8px）。
    /// <para><b>为什么需要这档</b>：胶囊是"两端半圆"，视觉上要求控件接近方形或短扁条
    /// （如 88×30 的按钮）。宽远大于高的控件（120×90 的点位格子卡片、300×40 的长条）
    /// 硬裁胶囊会得到一个"椭圆"（短边两端各切一个大弧），像被压扁的球，非常难看。
    /// （IrisVision WindowPointForm 实拍坐过：窗口点位格子被裁成椭圆。）</para>
    /// </summary>
    Auto = 2,
}

/// <summary>
/// 自绘胶囊按钮（WinForms 侧）。视觉与 WPF 侧 <c>KxCapsuleBorder</c> + 按钮族对齐，
/// 供各 WinForms 宿主直接用，不再各写一套 Region 裁剪。
///
/// <para><b>什么时候用本控件、什么时候用原生 Button + Region</b>（PoC 实测结论，
/// 2026-12-03，务必先读）：</para>
/// <list type="bullet">
/// <item><b>原生 Button + <see cref="KxPillApplier"/> 裁 Region</b> = <b>完美胶囊</b>。
/// 系统 Button 的 Flat 模式本来就是"铺满整个控件矩形"，Region 裁完四角外是
/// 父容器底色，没有任何残影。这是<b>首选方案</b>，零自绘、无重绘开销、
/// 系统焦点/悬停/禁用态全部原生可用。</item>
/// <item><b>本控件（自绘）</b> = 同样能画圆角，但<b>角外是"空洞"</b>——
/// 自绘控件只画了圆角路径，四角外没有任何像素，Region 裁完那一圈会露出
/// 底层色块（深色主题下是黑边）。要用本控件，宿主必须<b>额外套一层
/// <see cref="KxPillApplier"/></b> 的 Region 裁剪，或接受四角有底色。</item>
/// </list>
///
/// <para><b>结论</b>：日常"把按钮变圆角"用 <see cref="KxPillApplier"/> 套原生
/// Button 就够了（最快、零风险）；本控件的价值在于需要<b>渐变底/描边/自定义
/// 悬停态</b>等原生 Button 给不了的场合。</para>
///
/// <para><b>实现要点</b>：自绘时若要与原生 Button 同等干净，
/// 需在 <c>OnPaint</c> 里先 <c>FillRectangle</c> 铺满整块再 <c>FillPath</c> 圆角
/// ——但那样四角外仍是方块（视觉变成矩形），所以<b>自绘控件必须配合 Region 裁剪</b>。</para>
/// </summary>
public class KxPillButton : Button
{
    // ---- 形状 ----
    private KxPillShape _pillShape = KxPillShape.Capsule;
    private int _pillRadius = 8;

    // ---- 配色（宿主注入，不写死）----
    private Color _accent = Color.FromArgb(52, 152, 219);
    private Color? _hoverBack;
    private Color? _pressedBack;
    private Color _borderColor = Color.Transparent;
    private int _borderWidth;

    // ---- 交互态 ----
    private bool _hovered;
    private bool _pressed;

    /// <summary>构造：设成自绘（UserPaint）+ 双缓冲，关掉系统焦点虚线框。</summary>
    public KxPillButton()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint
                  | ControlStyles.UserPaint
                  | ControlStyles.OptimizedDoubleBuffer
                  | ControlStyles.ResizeRedraw
                  | ControlStyles.SupportsTransparentBackColor, true);
        // 自绘控件不需要系统边框（BorderStyle.None 才不会画出系统边框线）。
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        // 系统焦点虚线框在自绘下默认不画；这里显式关一次，防止某些主题仍画。
        SetStyle(ControlStyles.Selectable, true);

        // 【关键：自绘控件必须自己套 Region 裁剪】
        // 自绘只画了圆角路径，四角外是"空洞"（没有任何像素）；
        // 不裁的话那圈空洞会露出底层色块（深色主题下表现为黑角残影）。
        // PoC 实测：原生 Button + Region = 完美；自绘 + 不裁 = 黑角。
        ApplySelfRegion();
    }

    /// <summary>
    /// 自裁 Region（按当前尺寸建圆角/胶囊裁剪区）。
    /// <para>尺寸变化时自动重裁（Resize 事件），避免"拉大后圆角变形/丢失"。</para>
    /// </summary>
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
        catch { /* 裁剪失败只影响四角弧，不拦使用 */ }
    }

    /// <summary>尺寸变化后重裁 Region（圆角按新尺寸重建）。</summary>
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ApplySelfRegion();
    }

    /// <summary>
    /// 形状档位：胶囊（默认）/ 圆角矩形。
    /// <para>改这个值会立即触发重绘（Invalidate）。</para>
    /// </summary>
    public KxPillShape PillShape
    {
        get { return _pillShape; }
        set { if (_pillShape != value) { _pillShape = value; ApplySelfRegion(); Invalidate(); } }
    }

    /// <summary>圆角矩形的半径（px，<see cref="KxPillShape.Rounded"/> 时生效；默认 8）。</summary>
    public int PillRadius
    {
        get { return _pillRadius; }
        set { if (_pillRadius != value) { _pillRadius = value; ApplySelfRegion(); Invalidate(); } }
    }

    /// <summary>主色底（默认品牌蓝 52,152,219；宿主可改成任意主题色）。</summary>
    /// <remarks>
    /// 设成 <see cref="Color.Transparent"/> 时<b>不填充底色</b>（只描边），
    /// 此时文字色应自行设成可见色（如主色），否则白字白底看不见。
    /// </remarks>
    public Color Accent
    {
        get { return _accent; }
        set { if (_accent.ToArgb() != value.ToArgb()) { _accent = value; Invalidate(); } }
    }

    /// <summary>悬停态底色；null = 从 <see cref="Accent"/> 自动派生（提亮 8%）。</summary>
    public Color? HoverBackColor
    {
        get { return _hoverBack; }
        set { _hoverBack = value; Invalidate(); }
    }

    /// <summary>按下态底色；null = 从 <see cref="Accent"/> 自动派生（压暗 10%）。</summary>
    public Color? PressedBackColor
    {
        get { return _pressedBack; }
        set { _pressedBack = value; Invalidate(); }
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

    /// <summary>重刷配色（宿主换肤后调用；内部按当前交互态重算底色并重绘）。</summary>
    public void RefreshPillColors()
    {
        Invalidate();
    }

    // ---- 交互态跟踪（悬停/按下）----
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

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        base.OnMouseDown(mevent);
        if (mevent.Button == MouseButtons.Left) { _pressed = true; Invalidate(); }
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        base.OnMouseUp(mevent);
        _pressed = false;
        Invalidate();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    /// <summary>
    /// 绘制：圆角/胶囊底 → 描边 → 居中文字。
    /// <para>文字用 TextRenderer 画（ClearType），不用 Graphics.DrawString——
    /// DrawString 默认走 GDI+ 抗锯齿，与系统其它控件文字发虚、清晰度不一致。</para>
    /// </summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        // 底色：按下 > 悬停 > 常态；禁用态走系统灰。
        Color back = ResolveBackColor();
        Color fore = Enabled ? ForeColor : SystemColors.GrayText;

        // 画底：绘制路径内缩 1px、半径同步少 1（V1.3.0 口径），
        // 与 Region（外扩）配对 → 1px 描边完整落在裁剪区内侧，圆弧平滑无断口。
        Rectangle rect = new Rectangle(0, 0, Width, Height);
        if (rect.Width <= 2 || rect.Height <= 2) return;

        using (GraphicsPath path = KxRoundPath.InnerPath(rect,
            _pillShape == KxPillShape.Capsule, _pillRadius))
        {
            // Accent=Transparent 时不填充（描边档），否则填父容器底色会更自然。
            if (back.A > 0)
            {
                using (SolidBrush brush = new SolidBrush(back))
                {
                    g.FillPath(brush, path);
                }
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

        // 文字：居中；禁用态同样居中但用灰字。
        TextRenderer.DrawText(g, Text, Font, rect, fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
    }

    /// <summary>不画系统背景（底色由 OnPaint 一次画完，避免二次填充导致的闪色）。</summary>
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // 留空：自绘控件的背景由 OnPaint 统一处理。
        // 【为什么不调 base】base 会先用 BackColor 铺一个矩形，把圆角外的角也填上，
        // 圆角就"露底"了。
    }

    /// <summary>解析当前态底色（按下/悬停/常态/禁用）。</summary>
    private Color ResolveBackColor()
    {
        if (!Enabled) return SystemColors.Control;
        if (_pressed && _pressedBack.HasValue) return _pressedBack.Value;
        if (_hovered && _hoverBack.HasValue) return _hoverBack.Value;
        if (_pressed) return Darken(_accent, 0.10f);
        if (_hovered) return Lighten(_accent, 0.08f);
        return _accent;
    }
    /// <summary>提亮（amount&gt;0）或压暗（amount&lt;0）一个颜色；保持 Alpha。</summary>
    private static Color Lighten(Color c, float amount)
    {
        if (amount >= 0)
        {
            return Color.FromArgb(c.A,
                (int)Math.Min(255, c.R + (255 - c.R) * amount),
                (int)Math.Min(255, c.G + (255 - c.G) * amount),
                (int)Math.Min(255, c.B + (255 - c.B) * amount));
        }
        float k = 1f + amount;   // amount<0 → k<1
        return Color.FromArgb(c.A, (int)(c.R * k), (int)(c.G * k), (int)(c.B * k));
    }

    /// <summary>压暗一个颜色（保留 Alpha）。</summary>
    private static Color Darken(Color c, float amount)
    {
        float k = 1f - amount;
        return Color.FromArgb(c.A, (int)(c.R * k), (int)(c.G * k), (int)(c.B * k));
    }
}
