// =========================================================================
// KxPillInput：WinForms 自绘胶囊输入框（V1.1.0 新增）
//
// 【干什么】一个"看起来是圆角/胶囊、实际仍是真 TextBox"的输入框：
//   外层是自绘圆角外壳（Panel + GDI+ GraphicsPath 抗锯齿），内部放一个
//   BorderStyle.None 的原生 TextBox 承载真实的输入行为（光标、选区、IME、
//   粘贴、右键菜单、Tab 顺序全部原生，不用自己实现）。
//
// 【为什么必须自绘（这是本控件存在的唯一理由）】
//   PoC 实测（2026-12-03，IrisVision 圆角改造）：给原生 TextBox 套 Region 裁剪，
//   **FixedSingle 的那条系统边框线不会被裁圆**——Region 只裁控件自身的绘制区域，
//   而 TextBox 的边框是系统单独画的，裁不动。同样的坑还有 ComboBox：下拉箭头
//   是系统画的，Region 之后箭头仍是直角（PoC 截图坐实）。
//   所以"圆角输入框"在 WinForms 里没有 Region 捷径，只能自绘外壳 +
//   把原生输入控件的边框关掉（BorderStyle.None）藏进壳里。
//
// 【为什么是 Panel 外壳而不是 TextBox+UserPaint（PoC 实测否决）】
//   试过"TextBox 继承 + UserPaint + OnPaintBackground 画圆角底"——
//   **文字消失了**：TextBox 的文字由系统在其内部窗口/绘制阶段完成，
//   OnPaintBackground 铺的圆角底把文字盖住了，基类 OnPaint 不会再重画一遍。
//   改 Panel 外壳 + 内嵌 TextBox 后：圆角底在下层、文字在上层，互不干扰，
//   光标/选区/输入法全部原生（截图验证通过）。
//
// 【与 WPF 侧的关系】WPF 的 KxCapsuleBorder 是"Border 换标签"，一行搞定；
//   WinForms 没有等价的 Border 控件，只能"外壳自绘 + 内嵌原生输入"。
//   两栈视觉口径一致（半径 = min(宽,高)/2 的胶囊，或 8px 圆角矩形），
//   宿主换栈不用重新调视觉。
//
// 【怎么接】
//     var input = new KxPillInput { PlaceholderText = "请输入序列号" };
//     input.Text;                       // 透传内层 TextBox 的文本
//     input.TextChanged += ...;         // 透传事件
//     input.ReadOnly = true;            // 透传
//     input.MaxLength = 20;             // 透传
//     input.PasswordChar = '*';         // 透传
//   常用属性做了 new 隐藏并转发到底层 TextBox，宿主当普通输入框用即可。
//
// 【实现要点】
//   ① 内层 TextBox 用 Dock=Fill 撑在外壳的 Padding 内（Padding 即"文字距弧线"的内缩）；
//   ② 焦点状态：得焦时描边换成主色（视觉提示），失焦回默认描边色；
//   ③ Placeholder：空值时在内层位置画灰色提示文字；
//   ④ ReadOnly 用弱一档底色，禁用用系统灰底；
//   ⑤ 高度建议 ≥ 24px（胶囊按短边一半取半径，太矮会显得挤）。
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
/// 自绘胶囊输入框（外壳自绘 + 内嵌原生 TextBox）。
/// <para>对外表现得像一个输入框：Text / ReadOnly / MaxLength / PasswordChar
/// 等常用属性都转发给内层原生 TextBox。</para>
/// </summary>
[ToolboxItem(true)]
public class KxPillInput : Panel
{
    // ---- 外观参数 ----
    private Color _accent = Color.FromArgb(52, 152, 219);
    private Color _borderColor = Color.FromArgb(200, 210, 225);
    private Color? _borderColorFocused = Color.FromArgb(52, 152, 219);
    private Color _readOnlyBack = Color.FromArgb(240, 242, 245);
    private string _placeholderText = string.Empty;
    private KxPillShape _pillShape = KxPillShape.Capsule;
    private int _pillRadius = 8;
    private bool _focused;

    /// <summary>内层原生 TextBox（承载真实输入行为；宿主一般不直接碰）。</summary>
    private readonly TextBox _inner;

    /// <summary>构造：建内层 TextBox、设外壳圆角底、订阅焦点与文本变化。</summary>
    public KxPillInput()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint
                  | ControlStyles.UserPaint
                  | ControlStyles.OptimizedDoubleBuffer
                  | ControlStyles.ResizeRedraw, true);

        BackColor = Color.White;          // 输入框底（外壳与内层同色，视觉连续）
        ForeColor = Color.FromArgb(52, 73, 94);

        // 外壳内缩 = 文字距弧线的距离（左右各 10px，视觉与系统输入框一致）。
        // 上下内缩按控件高度自适应：单行 TextBox 的文字行高约 Font.Height，
        // 留 (高-字高)/2 的余量即可垂直居中，不必写死 6px（高度会变）。
        Padding = new Padding(10, 4, 10, 4);

        _inner = new TextBox
        {
            BorderStyle = BorderStyle.None,   // 关键：关掉系统边框，否则会出现"框中框"
            BackColor = BackColor,
            ForeColor = ForeColor,
            Dock = DockStyle.Fill,
        };
        _inner.GotFocus += (s, e) => { _focused = true; Invalidate(); _inner.Invalidate(); };
        _inner.LostFocus += (s, e) => { _focused = false; Invalidate(); _inner.Invalidate(); };
        _inner.TextChanged += (s, e) =>
        {
            // 内容变化时 Placeholder 要消失/出现。
            if (!string.IsNullOrEmpty(_placeholderText)) _inner.Invalidate();
            OnTextChanged(EventArgs.Empty);   // 把事件转发给外壳的订阅方
        };
        _inner.EnabledChanged += (s, e) => Invalidate();
        _inner.ReadOnlyChanged += (s, e) => Invalidate();
        // Placeholder 画在内层 TextBox 上（外壳画会被内层的白底盖住——
        // 子控件层级在外壳之上，外壳画的东西被内层矩形覆盖）。
        // 注意：TextBox 的 Paint 事件在它自己画完文字之后触发，此时
        // 用 e.Graphics 画提示会盖住真文字——所以只在"内容为空"时画（无真文字可盖）。
        _inner.Paint += (s, e) =>
        {
            if (string.IsNullOrEmpty(_placeholderText)) return;
            if (!string.IsNullOrEmpty(_inner.Text)) return;
            if (_inner.ReadOnly) return;
            TextRenderer.DrawText(e.Graphics, _placeholderText, _inner.Font,
                new Rectangle(0, 0, _inner.Width, _inner.Height), SystemColors.GrayText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        };

        Controls.Add(_inner);

        // 【关键：自绘外壳必须自己套 Region 裁剪】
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
        // 同上：Region 差集失效区不够，外部 Scale 后文字会被裁（V1.8.1）。
        Invalidate();
    }

    // ────────────── 转发到内层 TextBox 的常用属性 ──────────────

    /// <summary>输入框内容（透传内层 TextBox）。</summary>
    [Browsable(false)]
    [DefaultValue("")]
    public new string Text
    {
        get { return _inner.Text; }
        set { _inner.Text = value ?? string.Empty; }
    }

    /// <summary>是否只读（透传）。</summary>
    [DefaultValue(false)]
    public bool ReadOnly
    {
        get { return _inner.ReadOnly; }
        set { _inner.ReadOnly = value; Invalidate(); }
    }

    /// <summary>最大长度（透传）。</summary>
    [DefaultValue(32767)]
    public int MaxLength
    {
        get { return _inner.MaxLength; }
        set { _inner.MaxLength = value; }
    }

    /// <summary>密码字符（透传；设成 '*' 即密码框）。</summary>
    [DefaultValue('\0')]
    public char PasswordChar
    {
        get { return _inner.PasswordChar; }
        set { _inner.PasswordChar = value; }
    }

    /// <summary>文本对齐（透传）。</summary>
    [DefaultValue(HorizontalAlignment.Left)]
    public HorizontalAlignment TextAlign
    {
        get { return _inner.TextAlign; }
        set { _inner.TextAlign = value; }
    }

    /// <summary>内层原生 TextBox（宿主偶尔需要直接操作光标/选区时用）。</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public TextBox InnerTextBox { get { return _inner; } }

    // ────────────── 外观参数 ──────────────

    /// <summary>主色（得焦描边色来源；默认品牌蓝 52,152,219）。</summary>
    public Color Accent
    {
        get { return _accent; }
        set { if (_accent.ToArgb() != value.ToArgb()) { _accent = value; Invalidate(); } }
    }

    /// <summary>未得焦时的描边色（默认 200,210,225）。</summary>
    public Color BorderColor
    {
        get { return _borderColor; }
        set { if (_borderColor.ToArgb() != value.ToArgb()) { _borderColor = value; Invalidate(); } }
    }

    /// <summary>得焦时的描边色；null = 用 <see cref="Accent"/>。</summary>
    public Color? BorderColorFocused
    {
        get { return _borderColorFocused; }
        set { _borderColorFocused = value; Invalidate(); }
    }

    /// <summary>只读态底色（默认 240,242,245）。</summary>
    public Color ReadOnlyBackground
    {
        get { return _readOnlyBack; }
        set { if (_readOnlyBack.ToArgb() != value.ToArgb()) { _readOnlyBack = value; Invalidate(); } }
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
    /// 空值时显示的灰色提示文字（登录框"请输入账号"那种）。
    /// <para>只在"内容为空"时显示；用户一打字立刻消失。</para>
    /// </summary>
    public string PlaceholderText
    {
        get { return _placeholderText; }
        set
        {
            if (_placeholderText == value) return;
            _placeholderText = value ?? string.Empty;
            _inner.Invalidate();
        }
    }

    /// <summary>重刷外观（宿主换肤后调用）。</summary>
    public void RefreshPillColors()
    {
        _inner.BackColor = BackColor;
        _inner.ForeColor = ForeColor;
        Invalidate();
    }

    // ────────────── 焦点转发 ──────────────

    /// <summary>把焦点给内层输入框（外壳本身不可编辑，得显式转发）。</summary>
    public new bool Focus()
    {
        return _inner.Focus();
    }

    /// <summary>
    /// 画外壳：圆角/胶囊底 + 描边。
    /// <para>文字由内层 TextBox 画在外壳之上（子控件层级），互不遮挡。</para>
    /// </summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        Rectangle rect = new Rectangle(0, 0, Width, Height);
        if (rect.Width <= 2 || rect.Height <= 2) return;

        // 底色：禁用 → 系统灰；只读 → 只读底；正常 → 主题输入底。
        Color back = !Enabled ? SystemColors.Control
                   : _inner.ReadOnly ? _readOnlyBack
                   : BackColor;

        // 描边色：得焦 → 主色（或宿主指定的聚焦色）；否则普通描边色。
        Color border = _focused ? (_borderColorFocused ?? _accent) : _borderColor;

        // 【V1.3.0 口径】绘制路径内缩 1px、半径同步少 1（与 Region 外扩配对），
        // 1px 描边完整落在裁剪区内侧，圆弧平滑无断口。
        using (GraphicsPath path = KxRoundPath.InnerPath(rect,
            _pillShape == KxPillShape.Capsule, _pillRadius))
        {
            using (SolidBrush brush = new SolidBrush(back))
            {
                g.FillPath(brush, path);
            }
            using (var strokePath = KxRoundPath.StrokePath(rect.Width, rect.Height,
                _pillShape == KxPillShape.Capsule, _pillRadius))
            using (var pen = new Pen(border, 1f))
                g.DrawPath(pen, strokePath);

        }
    }
}
