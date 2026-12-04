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

    // ---- 配色（默认跟随主题；宿主显式注入则覆盖）----
    private Color _accent = Color.FromArgb(52, 152, 219);
    /// <summary>
    /// Accent 是否跟随 <see cref="KxThemeTokens"/>（V1.3.1 起默认 true）。
    /// <para>调用方一旦显式设置 <see cref="Accent"/> 就置 false——显式值永远优先，
    /// 库不会用主题色偷偷覆盖宿主的定制。</para>
    /// </summary>
    private bool _accentFromTheme = true;
    private Color? _hoverBack;
    private Color? _pressedBack;
    private Color _borderColor = Color.Transparent;
    private int _borderWidth;

    // ---- 状态色块模式（V1.4.0）----
    // 【背景】部分宿主把 Button 当"会点击的彩色卡片"用：窗体上的点位格子按业务状态
    //   直接把 BackColor 设成浅黄（选中）/天蓝（交换起点）/绿（完成）/灰（禁用）。
    //   这类控件换成本控件后如果只认 Accent，宿主原来的 `b.BackColor = 状态色`
    //   全部失效（实拍：WindowPointForm 的格子高亮整片消失）。
    // 【做法】UseBackColorAsAccent=true 时，常态底色直接取 BackColor，
    //   悬停/按下仍自动派生；BackColor 变化触发重绘。
    private bool _useBackColorAsAccent;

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
            Region = KxRoundPath.OuterRegion(Width, Height, ResolveCapsule(), _pillRadius);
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
    /// 主题变化回调（**句柄存活期间**订阅，句柄销毁即退订）。
    /// <para>【为什么不常驻订阅】静态事件常驻订阅会把控件实例根住，窗体关闭后整窗泄漏
    /// ——本库文件头的血泪铁律。句柄期间订阅的语义 = 控件真正挂在某个窗口上；
    /// 摘订阅后不留任何静态引用。</para>
    /// </summary>
    private void OnThemeTokensChanged(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        // 只在跟随主题时重绘：显式注入 Accent 的按钮颜色不归主题管。
        if (_accentFromTheme) Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        KxThemeTokens.Changed += OnThemeTokensChanged;
    }

    /// <inheritdoc/>
    protected override void OnHandleDestroyed(EventArgs e)
    {
        // 先退订再走基类（基类可能触发最终绘制/销毁流程）。
        KxThemeTokens.Changed -= OnThemeTokensChanged;
        base.OnHandleDestroyed(e);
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

    /// <summary>
    /// 主色底（默认跟随 <see cref="KxThemeTokens"/> 的 <see cref="KxToken.ButtonPrimaryBg"/>；
    /// 显式设过之后固定为该值）。
    /// </summary>
    /// <remarks>
    /// 设成 <see cref="Color.Transparent"/> 时<b>不填充底色</b>（只描边），
    /// 此时文字色应自行设成可见色（如主色），否则白字白底看不见。
    /// </remarks>
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color Accent
    {
        // V1.3.1：未显式注入时实时读 Token——换肤后 getter 立刻返回新色，
        // 配合 Changed 事件重绘即完成跟随；显式注入后以 _accent 为准（宿主定制优先）。
        get { return _accentFromTheme ? KxThemeTokens.Get(KxToken.ButtonPrimaryBg) : _accent; }
        set
        {
            _accentFromTheme = false;
            if (_accent.ToArgb() != value.ToArgb()) { _accent = value; Invalidate(); }
        }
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

    /// <summary>
    /// 状态色块模式（V1.4.0）：为 true 时<b>常态底色直接取 <see cref="Control.BackColor"/></b>，
    /// 忽略 <see cref="Accent"/>；悬停/按下仍按该底色自动派生。
    /// <para><b>什么时候用</b>：把按钮当"会点击的彩色卡片"（如窗口点位格子按业务状态换色）。
    /// 这类控件宿主代码里都是 `b.BackColor = 状态色`，本模式让那些赋值原样生效。</para>
    /// <para>默认 false（走 Accent，普通按钮用）。</para>
    /// </summary>
    public bool UseBackColorAsAccent
    {
        get { return _useBackColorAsAccent; }
        set { _useBackColorAsAccent = value; Invalidate(); }
    }

    /// <summary>
    /// 解析形状档位为"是否胶囊"（<see cref="KxPillShape.Auto"/> 按宽高比现算）：
    /// 高 ≤44px 且长边/短边 ≤2.2 → 胶囊；否则圆角矩形。
    /// <para>口径与 <see cref="KxPillApplierOptions.AutoShapeRatio"/> 一致——
    /// 宽扁长条硬裁胶囊会成椭圆（WindowPointForm 实拍踩过）。</para>
    /// </summary>
    private bool ResolveCapsule()
    {
        if (_pillShape == KxPillShape.Capsule) return true;
        if (_pillShape == KxPillShape.Rounded) return false;
        // Auto：
        if (Width <= 1 || Height <= 1) return true;   // 尺寸未定时先按胶囊，Resize 后重算
        int longSide = Math.Max(Width, Height);
        int shortSide = Math.Min(Width, Height);
        return Height <= 44 && shortSide > 0 && (double)longSide / shortSide <= 2.2;
    }

    /// <summary>
    /// BackColor 变更时重绘（仅状态色块模式下需要——普通模式底色取 Accent，与 BackColor 无关）。
    /// <para>WindowPointForm 的格子高亮就是 `b.BackColor = 状态色`，
    /// 没有这个重绘钩子，颜色改了但界面不刷新（要等控件遮住再露出来才变色）。</para>
    /// </summary>
    protected override void OnBackColorChanged(EventArgs e)
    {
        base.OnBackColorChanged(e);
        if (_useBackColorAsAccent) Invalidate();
    }

    /// <summary>
    /// 重刷配色（宿主换肤后调用；V1.3.1 起真正跟随主题，不再是空壳）。
    /// <para>「跟随主题」档（默认）的 <see cref="Accent"/> getter 实时读
    /// <see cref="KxThemeTokens"/>，本方法触发重绘即可拿到新色；「显式注入」档颜色固定，
    /// 本方法只重画。两条路径都已由句柄期间订阅的 <see cref="KxThemeTokens.Changed"/>
    /// 自动兜住，宿主通常**不需要手动调**本方法。</para>
    /// </summary>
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
        // 禁用态文字：普通按钮用系统灰；状态色块模式尊重宿主设的 ForeColor
        // （WindowPointForm 禁用格子是"灰底 + 浅灰字"宿主自己配好的）。
        Color fore = Enabled || _useBackColorAsAccent ? ForeColor : SystemColors.GrayText;

        // 画底：绘制路径内缩 1px、半径同步少 1（V1.3.0 口径），
        // 与 Region（外扩）配对 → 1px 描边完整落在裁剪区内侧，圆弧平滑无断口。
        Rectangle rect = new Rectangle(0, 0, Width, Height);
        if (rect.Width <= 2 || rect.Height <= 2) return;

        using (GraphicsPath path = KxRoundPath.InnerPath(rect,
            ResolveCapsule(), _pillRadius))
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
                    ResolveCapsule(), _pillRadius))
                using (var pen = new Pen(_borderColor, _borderWidth))
                {
                    g.DrawPath(pen, strokePath);
                }
            }
        }

        // 文字：居中；禁用态同样居中但用灰字。
        // 【多行支持（V1.4.0）】WindowPointForm 的格子文字是 "窗口 N\r\n已禁用" 这种两行，
        // 旧实现固定 SingleLine 会把第二行吃掉（只显示"窗口 N"）。
        // 判定：文本含换行 → WordBreak 多行绘制并内缩留白；否则保持单行（原行为）。
        bool multiLine = !string.IsNullOrEmpty(Text) && Text.IndexOf('\n') >= 0;
        Rectangle textRect = multiLine ? Rectangle.Inflate(rect, -6, -4) : rect;
        TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
            | TextFormatFlags.NoPrefix
            | (multiLine ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
        TextRenderer.DrawText(g, Text, Font, textRect, fore, flags);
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
        // 状态色块模式：常态底色 = BackColor（宿主按业务状态设好的色）。
        // 禁用态**保留 BackColor**（格子禁用=灰底灰字，底色语义由宿主决定），
        // 只有普通模式才回落系统灰（按钮"变灰"语义）。
        if (_useBackColorAsAccent)
        {
            Color baseColor = BackColor;
            if (!Enabled) return baseColor;
            if (_pressed && _pressedBack.HasValue) return _pressedBack.Value;
            if (_hovered && _hoverBack.HasValue) return _hoverBack.Value;
            if (_pressed) return Darken(baseColor, 0.10f);
            if (_hovered) return Lighten(baseColor, 0.06f);
            return baseColor;
        }

        if (!Enabled) return SystemColors.Control;
        if (_pressed && _pressedBack.HasValue) return _pressedBack.Value;
        if (_hovered && _hoverBack.HasValue) return _hoverBack.Value;

        // V1.3.1：走 Accent 属性而不是 _accent 字段——跟随档才能拿到 Token 的实时主题色。
        Color accent = Accent;
        if (_pressed) return Darken(accent, 0.10f);
        if (_hovered) return Lighten(accent, 0.08f);
        return accent;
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
