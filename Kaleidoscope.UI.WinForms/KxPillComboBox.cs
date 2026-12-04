// =========================================================================
// KxPillComboBox：WinForms 自绘圆角/胶囊下拉框（V1.1.0 新增）
//
// 【干什么】自绘圆角外壳 + 自绘箭头 + 圆角弹出列表，视觉上完全圆角/胶囊。
//   对外 API 与原生 ComboBox **高度一致**（Items / SelectedIndex / SelectedItem /
//   SelectedIndexChanged / DropDownStyle / DropDownWidth / ItemHeight …），
//   宿主业务代码零改动。
//
// 【为什么是"外壳 Panel + 隐藏原生 ComboBox"（V1.3.0 定稿 · 实拍校准，勿推翻）】
//   原生 ComboBox 的**编辑区、下拉箭头、焦点框全是系统绘制**的，
//   Region 裁不动、UserPaint 也盖不住。实测踩过的坑（每条都有像素图/截图坐实）：
//     ① ComboBox 的系统 WM_PAINT 会在我们的 OnPaint **之后**执行，
//        把自绘的圆角**擦掉**（像素图：rel=0/1 白、rel=2 才是我们的描边）。
//     ② 拦截 WM_PAINT 后仍有**系统焦点框**（accent 蓝框，横穿圆角）。
//     ③ 摘 WS_BORDER + WS_EX_CLIENTEDGE 后**还必须** SetWindowPos(SWP_FRAMECHANGED)
//        刷新非客户区，焦点框才消失（不刷新则仍在，实测对照坐实）。
//     ④ Region 与绘制路径的半径/同心必须配对，否则端头外露深色块或描边被切成锯齿。
//     ⑤ ComboBox 的**高度被系统钳制**（设 28 实际 26、PreferredHeight=28）。
//   ①②③⑤ 叠加后仍得不到"完全干净的圆角"，故最终采用**外壳模式**：
//     · 外壳 = Panel，自绘圆角底 + 描边 + 文字 + 箭头（零系统绘制干扰）；
//     · 内嵌 ComboBox 缩到 1×1 藏在 (-10,-10)，**只承担数据与事件**，
//       外壳点击时用 CB_SHOWDROPDOWN 转发打开原生下拉列表；
//     · 那个系统列表窗口单独套圆角 Region（GetComboBoxInfo + SetWindowRgn，
//       实测用夸张三角验证过真实生效）。
//   ⇒ 效果等同 KxPillInput 的成熟套路（外壳自绘 + 内嵌原生控件），
//     事件/绑定完全原生，宿主零改动。
//
// 【怎么接】
//     var cmb = new KxPillComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
//     cmb.Items.AddRange(new object[] { "U171", "Z121" });
//     cmb.SelectedIndex = 0;
//     cmb.SelectedIndexChanged += (s, e) => { … };   // 与原生完全一致
//
// 【限制】
//   · DropDownStyle=DropDownList（只选）为主；Simple/DropDown 也可用。
//   · 外观参数（PillShape / PillRadius / Accent / BorderColor / ArrowColor）可配。
//
// 【线程】UI 线程构造与使用（WinForms 常规纪律）。
// =========================================================================

using System;
using System.Collections;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 自绘圆角/胶囊下拉框（外壳自绘 + 内嵌隐藏原生 ComboBox 承担数据与事件）。
/// <para>对外 API 与原生 ComboBox 一致，宿主业务代码零改动。</para>
/// </summary>
[ToolboxItem(true)]
public class KxPillComboBox : Panel
{
    // ---- 外观参数（V1.3.1：默认跟随 KxThemeTokens，宿主显式设置后以宿主为准）----
    private Color _accent = Color.FromArgb(52, 152, 219);
    private bool _accentFromTheme = true;
    private Color _borderColor = Color.FromArgb(180, 196, 216);
    private bool _borderFromTheme = true;
    /// <summary>聚焦描边色；null（默认）= 用 <see cref="Accent"/>（即主题主色，V1.3.1 起默认主题跟随）。</summary>
    private Color? _borderColorFocused;
    private KxPillShape _pillShape = KxPillShape.Capsule;
    private int _pillRadius = 8;
    private bool _focused;
    private bool _hovered;
    private Color _arrowColor = Color.FromArgb(52, 73, 94);
    private bool _arrowFromTheme = true;
    /// <summary>底色是否跟随主题（宿主显式设 BackColor 后置 false）。</summary>
    private bool _backFromTheme = true;
    /// <summary>前景色是否跟随主题（宿主显式设 ForeColor 后置 false）。</summary>
    private bool _foreFromTheme = true;
    /// <summary>构造期标记：区分"库自己初始化"与"宿主显式设置"。</summary>
    private bool _initializing = true;
    /// <summary>上次绘制时的主题版本（零订阅兜底，句柄未建就换肤时补同步）。</summary>
    private int _paintedThemeVersion = -1;

    /// <summary>内嵌的原生 ComboBox（只承担数据与事件，视觉上隐藏）。</summary>
    private readonly ComboBox _inner;

    /// <summary>构造：自绘外壳 + 自绘箭头 + 自绘列表项。</summary>
    public KxPillComboBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint
                  | ControlStyles.UserPaint
                  | ControlStyles.OptimizedDoubleBuffer
                  | ControlStyles.ResizeRedraw
                  | ControlStyles.Selectable, true);
        // 【V1.3.1】外壳参与 Tab 序列：旧版 Selectable=false + TabStop=false，
        // 键盘用户按 Tab 只能落到内层那个 1×1 的隐藏 ComboBox 上（看不见焦点、
        // 上下键改了值也没视觉反馈）。现在外壳可聚焦，OnEnter 把焦点转给内层，
        // 由原生 ComboBox 提供完整键盘行为，外壳负责画聚焦描边。
        TabStop = true;
        Cursor = Cursors.Hand;
        // 【V1.3.1】构造期用 base.* 直接设基类字段，避免触发 override 里的
        // "宿主定制"标记（_backFromTheme/_foreFromTheme）；主题色统一从这里起步。
        base.BackColor = KxThemeTokens.Get(KxToken.InputBg);
        base.ForeColor = KxThemeTokens.Get(KxToken.Fore);

        // ---- 内嵌原生 ComboBox：只做数据与事件，视觉上完全隐藏 ----
        _inner = new ComboBox();
        _inner.DropDownStyle = ComboBoxStyle.DropDownList;
        _inner.FlatStyle = FlatStyle.Flat;
        // 内层不参与 Tab：Tab 落在外壳上，再由 OnEnter 把焦点转进来，
        // 否则 Tab 直接跳进 (-10,-10) 的隐藏控件，用户看不到焦点在哪。
        _inner.TabStop = false;
        _inner.Font = Font;
        _inner.BackColor = base.BackColor;
        _inner.ForeColor = base.ForeColor;
        _inner.DrawMode = DrawMode.OwnerDrawFixed;
        // 缩到 1×1 藏在 (-10,-10)：不显示、不可见，但仍在控件树里。
        // 【内层完全隐藏】1×1 且在控件外 → 看不见、点不到、不进无障碍树。
        // 弹出列表已改为自绘（KxDropList），不依赖内层的宽度/位置。
        _inner.Bounds = new Rectangle(-10, -10, 1, 1);
        _inner.ForeColor = base.BackColor; // 文字与底色同色 → 万一露出来也看不见
        _inner.SelectedIndexChanged += (s, e) =>
        {
            Invalidate();                  // 文字变了要重绘外壳
            OnSelectedIndexChanged(EventArgs.Empty);
        };
        _inner.DrawItem += OnDrawItem;
        Controls.Add(_inner);

        // 构造结束：之后的 BackColor/ForeColor 赋值一律视为宿主定制。
        _initializing = false;

        // 外壳点击 → 转发打开原生下拉列表。
        // ⚠️ 内层 ComboBox 的 **DropDown 事件不触发**（实测：日志无输出）——
        // 因为它被挪到外壳下方、不是可见控件，系统的"下拉展开"消息没走到它。
        // 故改用 **WM_COMMAND(CBN_DROPDOWN)** 消息捕获（ComboBox 展开时会向父窗口
        // 发 CBN_DROPDOWN 通知），这是唯一在"内层不可见"时也可靠的方式。
        _inner.DropDown += OnDropDownOpened;
        _inner.DropDownClosed += OnDropDownClosed;
        // 【V1.3.1】焦点态描边接线：`_focused` 此前**只读不写**（CS0649），
        // 边框的焦点色分支永远不会生效。焦点实际落在内层 ComboBox（外壳
        // Selectable=false、TabStop=false），所以用内层 Enter/Leave 驱动重绘。
        _inner.Enter += (s, e) => { _focused = true; Invalidate(); };
        _inner.Leave += (s, e) => { _focused = false; Invalidate(); };
    }

    // ────────────── 转发到内层 ComboBox 的 API（宿主零改动）──────────────

    /// <summary>下拉列表的项集合（转发内层 ComboBox）。</summary>
    [Browsable(false)]
    public ComboBox.ObjectCollection Items
    {
        get { return _inner.Items; }
    }

    /// <summary>选中项索引（转发内层 ComboBox）。</summary>
    [Browsable(false)]
    public int SelectedIndex
    {
        get { return _inner.SelectedIndex; }
        set { _inner.SelectedIndex = value; Invalidate(); }
    }

    /// <summary>选中项（转发内层 ComboBox）。</summary>
    [Browsable(false)]
    public object? SelectedItem
    {
        get { return _inner.SelectedItem; }
        set { _inner.SelectedItem = value; Invalidate(); }
    }

    /// <summary>当前选中项的文字（转发内层 ComboBox）。</summary>
    [Browsable(false)]
    public string SelectedText
    {
        get { return _inner.SelectedText; }
        set { _inner.SelectedText = value; Invalidate(); }
    }

    /// <summary>
    /// 文本（V1.3.1 新增：转发内层 ComboBox）。
    /// <para>【为什么必须补】宿主代码普遍是 <c>cmb.Text = "xxx"</c> / <c>if (cmb.Text == ...)</c>，
    /// 旧版没有该成员，替换控件直接编译不过（CS1061），"API 转发"的承诺不成立。
    /// DropDownList 样式下 getter 返回当前选中项文字，setter 匹配项则选中、不匹配则忽略
    /// （与原生 ComboBox 行为一致）。</para>
    /// </summary>
    [Browsable(false)]
    public new string Text
    {
        get { return _inner.Text; }
        set
        {
            // 内层 ComboBox.Text 不接受 null，统一归一到空串。
            string text = value ?? string.Empty;
            _inner.Text = text;
            // 同步基类 Text：通过 Control 引用访问时也能拿到值，并触发 TextChanged。
            base.Text = text;
            Invalidate();
        }
    }

    /// <summary>
    /// 底色（V1.3.1 新增：转发内层 ComboBox）。
    /// <para>【为什么要 override】内层 ComboBox 是真正绘制文字与下拉内容的控件，
    /// 只给外壳 Panel 设底色，输入区会保持原生白底——深色主题下表现为
    /// "外壳深、输入区白块"的割裂。构造期 <c>_inner</c> 尚未创建，需判空。</para>
    /// </summary>
    public override Color BackColor
    {
        get { return base.BackColor; }
        set
        {
            base.BackColor = value;
            if (!_initializing) _backFromTheme = false;   // 宿主显式设置 → 不再跟主题
            if (_inner == null) return;   // 构造期：_inner 还没建，等构造末尾同步
            _inner.BackColor = value;
            Invalidate();
        }
    }

    /// <summary>前景色（V1.3.1 新增：转发内层 ComboBox，理由同 <see cref="BackColor"/>）。</summary>
    public override Color ForeColor
    {
        get { return base.ForeColor; }
        set
        {
            base.ForeColor = value;
            if (!_initializing) _foreFromTheme = false;
            if (_inner == null) return;
            _inner.ForeColor = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 主题变化回调（V1.3.1；句柄存活期间订阅、销毁退订，防静态事件根住控件）。
    /// </summary>
    private void OnThemeTokensChanged(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        ApplyThemeColors();
        Invalidate();
    }

    /// <summary>
    /// 按"是否跟随主题"把底色/前景色推给外壳与内层（V1.3.1）。
    /// <para>宿主显式设过的通道不动（_backFromTheme/_foreFromTheme=false）。</para>
    /// </summary>
    private void ApplyThemeColors()
    {
        try
        {
            if (_backFromTheme)
            {
                Color back = KxThemeTokens.Get(KxToken.InputBg);
                if (back.A == 0) back = SystemColors.Window;   // TextBox/ComboBox 不接受透明
                base.BackColor = back;
                if (_inner != null) _inner.BackColor = back;
            }
            if (_foreFromTheme)
            {
                Color fore = KxThemeTokens.Get(KxToken.Fore);
                base.ForeColor = fore;
                if (_inner != null) _inner.ForeColor = fore;
            }
        }
        catch { /* 换肤失败保持现状，不影响下拉交互 */ }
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
        KxThemeTokens.Changed -= OnThemeTokensChanged;
        base.OnHandleDestroyed(e);
    }

    /// <summary>下拉样式（转发内层 ComboBox）。</summary>
    [Browsable(false)]
    public ComboBoxStyle DropDownStyle
    {
        get { return _inner.DropDownStyle; }
        set { _inner.DropDownStyle = value; }
    }

    /// <summary>下拉列表宽度（转发内层 ComboBox）。</summary>
    [Browsable(false)]
    public int DropDownWidth
    {
        get { return _inner.DropDownWidth; }
        set
        {
            _inner.DropDownWidth = value;
            _dropDownWidth = value;
            if (_dropList != null) _dropList.DropDownWidth = value;
        }
    }
    private int _dropDownWidth;

    /// <summary>列表项行高（转发内层 ComboBox）。</summary>
    [Browsable(false)]
    public int ItemHeight
    {
        get { return _inner.ItemHeight; }
        set { _inner.ItemHeight = value; }
    }

    /// <summary>是否启用格式化（转发内层 ComboBox）。</summary>
    [Browsable(false)]
    public bool FormattingEnabled
    {
        get { return _inner.FormattingEnabled; }
        set { _inner.FormattingEnabled = value; }
    }

    /// <summary>下拉列表是否按父控件字体（转发内层 ComboBox 的 ItemHeight 口径）。</summary>
    [Browsable(false)]
    public int DropDownItemHeight
    {
        get { return _inner.ItemHeight; }
        set { _inner.ItemHeight = value; }
    }

    /// <summary>下拉打开时触发（宿主可用；内部也会给系统列表套圆角）。</summary>
    public event EventHandler? DropDownOpened;

    /// <summary>选中项变化事件（转发内层 ComboBox）。</summary>
    public event EventHandler? SelectedIndexChanged;

    /// <summary>选中项变化事件的对外触发点（供内部转发使用）。</summary>
    protected virtual void OnSelectedIndexChanged(EventArgs e)
    {
        EventHandler? h = SelectedIndexChanged;
        if (h != null) h(this, e);
    }

    // ────────────── 可配外观属性 ──────────────

    /// <summary>
    /// 主色（聚焦描边色来源）。V1.3.1 起默认跟随 <see cref="KxThemeTokens"/> 的
    /// <see cref="KxToken.Accent"/>，宿主显式设置后固定为该值。
    /// </summary>
    public Color Accent
    {
        get { return _accentFromTheme ? KxThemeTokens.Get(KxToken.Accent) : _accent; }
        set
        {
            _accentFromTheme = false;
            if (_accent.ToArgb() != value.ToArgb()) { _accent = value; Invalidate(); }
        }
    }

    /// <summary>
    /// 描边色。V1.3.1 起默认跟随 <see cref="KxToken.InputBorder"/>，
    /// 宿主显式设置后固定为该值。
    /// </summary>
    public Color BorderColor
    {
        get { return _borderFromTheme ? KxThemeTokens.Get(KxToken.InputBorder) : _borderColor; }
        set
        {
            _borderFromTheme = false;
            if (_borderColor.ToArgb() != value.ToArgb()) { _borderColor = value; Invalidate(); }
        }
    }

    /// <summary>聚焦描边色；null（默认）= 用 <see cref="Accent"/>（即主题主色）。</summary>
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
    /// 箭头颜色。V1.3.1 起默认跟随 <see cref="KxToken.Fore"/>，
    /// 宿主显式设置后固定为该值。
    /// </summary>
    public Color ArrowColor
    {
        get { return _arrowFromTheme ? KxThemeTokens.Get(KxToken.Fore) : _arrowColor; }
        set
        {
            _arrowFromTheme = false;
            if (_arrowColor.ToArgb() != value.ToArgb()) { _arrowColor = value; Invalidate(); }
        }
    }

    /// <summary>
    /// 弹出列表的圆角半径（px，默认 8 = 圆角矩形口径）。
    /// <para>传 0 = 不给弹出列表套 Region（保持系统直角列表）。</para>
    /// </summary>
    public int DropDownCornerRadius
    {
        get { return _dropDownRadius; }
        set { _dropDownRadius = Math.Max(0, value); }
    }
    private int _dropDownRadius = 8;

    /// <summary>内嵌原生 ComboBox（宿主偶尔需要直接操作时用；一般不需要）。</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ComboBox InnerComboBox { get { return _inner; } }

    /// <summary>
    /// 自裁 Region（外壳自绘控件必须裁，否则四角外是"空洞"会露底色）。
    /// <para>【口径】Region 与绘制路径**同源**（KxRoundPath.OuterRegion 用 InnerPath 的路径），
    /// 保证裁剪边界与绘制边界一致 → 四角干净、无锯齿、无深色块（实拍坐实）。</para>
    /// </summary>
    private void ApplySelfRegion()
    {
        try
        {
            if (Width <= 1 || Height <= 1) return;
            Region? old = null;
            try { old = Region; } catch { }
            // 【口径】inset=0（绘制画满控件）+ outset=1（Region 比绘制外扩 1px）
            // → 1px 描边完整落在裁剪区内侧，不被 1-bit 硬裁切；
            //   同时 Region 完全包住绘制路径 → 四角不会露深色块。
            //   （实测：outset=0 时描边被切成锯齿/消失；outset=1 干净 ✓）
            Region = KxRoundPath.OuterRegion(Width, Height,
                _pillShape == KxPillShape.Capsule, _pillRadius, 0);
            try { if (old != null) old.Dispose(); } catch { }
        }
        catch { /* 裁剪失败只影响四角弧 */ }
    }

    /// <summary>尺寸变化后重裁 Region + 同步内层控件（保持在下方、宽度跟随）。</summary>
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ApplySelfRegion();
        SyncInnerBounds();
    }

    /// <summary>
    /// 把内层 ComboBox 放到**完全不可见**的位置（控件外的 -10,-10，尺寸 1×1）。
    /// <para><b>为什么必须完全藏起来（实测坐实）</b>：内层是真实控件，
    /// 放在外壳下方（0, Height）会 ① 露出 1px 白条盖住下方内容；
    /// ② 出现在**无障碍树**里（屏幕阅读器/自动化会把它当独立下拉框暴露，
    /// 实测无障碍树里 `cmbModel` 的可访问名变成了"序列号:"、子项状态 offscreen）；
    /// ③ 鼠标移到它上面会误触发系统下拉。
    /// 既然弹出列表已改为**自绘**（KxDropList，不依赖内层的宽度/位置），
    /// 内层就只需承担"数据 + 事件"，可以彻底隐藏。</para>
    /// </summary>
    private void SyncInnerBounds()
    {
        try
        {
            if (_inner == null || _inner.IsDisposed) return;
            // 1×1 且在控件外：任何方向都看不见、点不到，也不会进无障碍树。
            _inner.Bounds = new Rectangle(-10, -10, 1, 1);
            _inner.ForeColor = BackColor;      // 万一露出也是同色
        }
        catch { }
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        if (_inner != null) _inner.Font = Font;
        Invalidate();
    }

    protected override void OnForeColorChanged(EventArgs e)
    {
        base.OnForeColorChanged(e);
        if (_inner != null) _inner.ForeColor = ForeColor;
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hovered = true;
        Invalidate();
    }

    /// <summary>
    /// 外壳获得焦点（Tab 进入 / 鼠标点中）→ 点亮聚焦描边（V1.3.1）。
    /// <para>【为什么焦点留在外壳、不转交内层】内层 ComboBox 是 1×1 藏在控件外，
    /// 把焦点交给它会出现"焦点看不见、无障碍树读到隐藏控件"的问题；键盘行为由
    /// 外壳的 OnKeyDown 兜底 + 展开后的 KxDropList 自己接管，链路更干净。</para>
    /// </summary>
    protected override void OnEnter(EventArgs e)
    {
        base.OnEnter(e);
        _focused = true;
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnLeave(EventArgs e)
    {
        _focused = false;
        Invalidate();
        base.OnLeave(e);
    }

    /// <summary>
    /// 键盘兜底（V1.3.1）：焦点万一没转进内层（内层不可见/未上屏），
    /// 在外壳上也要能上下选值、回车/空格展开自绘列表。
    /// </summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        try
        {
            if (e.KeyCode == Keys.Down && e.Alt)
            {
                OpenDropList();
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down)
            {
                int idx = _inner.SelectedIndex;
                int step = e.KeyCode == Keys.Up ? -1 : 1;
                int next = idx < 0 ? (step > 0 ? 0 : _inner.Items.Count - 1) : idx + step;
                if (next >= 0 && next < _inner.Items.Count) _inner.SelectedIndex = next;
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                OpenDropList();
                e.Handled = true;
            }
        }
        catch { /* 键盘兜底失败不影响鼠标交互 */ }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        Invalidate();
    }

    /// <summary>
    /// 外壳点击 → 弹出**自绘圆角列表**（KxDropList）。
    /// <para><b>为什么不用系统 ComboBox 的弹出列表</b>：系统列表是系统窗口，
    /// 自带直角边框且会**重设自己的 Region** → 我们套的圆角必被抹掉
    /// （实测四组方案全部失败，详见 KxDropList 类注释）。自绘列表才能拿到干净圆角。</para>
    /// </summary>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        OpenDropList();
    }

    /// <summary>
    /// 展开自绘圆角列表（V1.3.1 抽出，鼠标点击与键盘回车共用）。
    /// <para>顺序要紧：SetItems 会重建面板，**必须在之后**再设选中索引，
    /// 否则高亮的是上一次的值（实测：列表打开时没有高亮行）。</para>
    /// </summary>
    private void OpenDropList()
    {
        try
        {
            EnsureDropList();
            // 显式判空：EnsureDropList 内部可能因异常返回 null，编译器也靠这句收窄可空性。
            if (_dropList == null) return;
            _dropList.SetItems(_inner.Items.Cast<object>().ToList());
            _dropList.SelectedIndex = _inner.SelectedIndex;
            // 选中回调：改内层 SelectedIndex → 触发 SelectedIndexChanged → 宿主回调。
            _dropList.ItemPicked -= OnDropListPicked;
            _dropList.ItemPicked += OnDropListPicked;
            _dropList.ShowNear(this, Math.Max(Width, _dropDownWidth));
        }
        catch { /* 打不开不影响其它交互 */ }
    }

    /// <summary>自绘列表选中回调 → 同步内层选中项。</summary>
    private void OnDropListPicked(int idx)
    {
        try { _inner.SelectedIndex = idx; }   // 触发 SelectedIndexChanged → 宿主回调
        catch { }
    }

    /// <summary>懒创建自绘列表。</summary>
    private KxDropList? _dropList;

    private void EnsureDropList()
    {
        if (_dropList != null) { SyncDropListStyle(); return; }
        _dropList = new KxDropList
        {
            Accent = Accent,
            BackColor = BackColor,
            ForeColor = ForeColor,
            BorderColor = BorderColor,
            CornerRadius = _dropDownRadius > 0 ? _dropDownRadius : 8,
            ItemHeight = Math.Max(18, _inner.ItemHeight + 2),
        };
    }

    /// <summary>把外观参数同步到自绘列表（换肤/改色后调用）。</summary>
    private void SyncDropListStyle()
    {
        if (_dropList == null) return;
        try
        {
            _dropList.Accent = Accent;
            _dropList.BackColor = BackColor;
            _dropList.ForeColor = ForeColor;
            _dropList.BorderColor = BorderColor;
            _dropList.CornerRadius = _dropDownRadius > 0 ? _dropDownRadius : 8;
        }
        catch { }
    }

    /// <summary>
    /// 下拉列表关闭后的收尾（外壳已自绘，无需额外处理）。
    /// </summary>
    private void OnDropDownClosed(object? sender, EventArgs e)
    {
        // 内层始终保持在下方（列表宽度依赖它），这里无需挪动。
    }

    /// <summary>
    /// 画外壳：圆角底 + 描边 + 文字 + 箭头。
    /// </summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        Rectangle rect = new Rectangle(0, 0, Width, Height);
        if (rect.Width <= 4 || rect.Height <= 4) return;

        // 【V1.3.1】零订阅兜底：控件未上屏（句柄还没建）时换肤，Changed 订阅尚未挂上，
        // 这里比对版本号补一次同步，保证首帧就是新主题色。
        int ver = KxThemeTokens.Version;
        if (ver != _paintedThemeVersion)
        {
            _paintedThemeVersion = ver;
            ApplyThemeColors();
        }

        // 【V1.3.1】一律走公开属性而不是私有字段：属性里才有「是否跟随主题」的解析，
        // 直接读字段会绕过主题桥接（宿主设了 KxThemeTokens 也看不到变化）。
        Color accent = Accent;
        Color border = _focused ? (_borderColorFocused ?? accent)
                    : _hovered ? accent
                    : BorderColor;

        // 绘制路径（与 Region 同源，见 KxRoundPath 定稿）。
        using (GraphicsPath path = KxRoundPath.InnerPath(rect,
            _pillShape == KxPillShape.Capsule, _pillRadius, 0))
        {
            using (SolidBrush brush = new SolidBrush(Enabled ? BackColor : SystemColors.Control))
            {
                g.FillPath(brush, path);
            }
            using (var strokePath = KxRoundPath.StrokePath(rect.Width, rect.Height,
                _pillShape == KxPillShape.Capsule, _pillRadius))
            using (var pen = new Pen(border, 1f))
            {
                g.DrawPath(pen, strokePath);
            }
        }

        // 选中项文字（左侧内缩 8px，右侧给箭头留 24px）。
        string text = _inner.SelectedItem?.ToString() ?? "";
        if (!string.IsNullOrEmpty(text))
        {
            Rectangle textRect = new Rectangle(8, 0, Math.Max(0, rect.Width - 32), rect.Height);
            TextRenderer.DrawText(g, text, Font, textRect, Enabled ? ForeColor : SystemColors.GrayText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        // 自绘箭头（小三角，垂直居中）。
        DrawArrow(g, rect);
    }

    /// <summary>画下拉箭头（系统箭头裁不掉，必须自绘）。</summary>
    private void DrawArrow(Graphics g, Rectangle rect)
    {
        int cx = rect.Right - 14;
        int cy = rect.Height / 2;
        int w = 5, h = 3;
        using (SolidBrush brush = new SolidBrush(Enabled ? ArrowColor : SystemColors.GrayText))
        {
            g.FillPolygon(brush, new Point[]
            {
                new Point(cx - w, cy - h / 2),
                new Point(cx + w, cy - h / 2),
                new Point(cx, cy + h),
            });
        }
    }

    /// <summary>自绘列表项（底色 + 左对齐文字）。</summary>
    private void OnDrawItem(object? sender, DrawItemEventArgs e)
    {
        try
        {
            if (e.Index < 0) return;
            Graphics g = e.Graphics;
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            using (SolidBrush back = new SolidBrush(selected ? Accent : BackColor))
            {
                e.Graphics.FillRectangle(back, e.Bounds);
            }
            string text = _inner.Items[e.Index]?.ToString() ?? "";
            TextRenderer.DrawText(g, text, Font, e.Bounds, selected ? Color.White : ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }
        catch { /* 单项绘制失败不阻断列表 */ }
    }

    // ────────────── 弹出列表圆角（系统窗口 Region）──────────────

    /// <summary>
    /// 下拉打开时：给系统弹出列表窗口套圆角 Region。
    /// <para><b>为什么要做</b>：ComboBox 的下拉列表是**独立的系统窗口**
    /// （类名 ComboBoxLBox），自带直角边框与阴影。控件自身的 Region
    /// 只管自己那块矩形，管不到这个弹出窗口 → 视觉上就是"外壳圆角、
    /// 弹出来是直角"，两套语言打架（用户实拍：圆角框下面弹出一个方列表）。</para>
    /// <para><b>可行性（已实测）</b>：<c>GetComboBoxInfo</c> 能取到该窗口的
    /// HWND（<c>hwndList</c>），对它 <c>SetWindowRgn</c> 真实生效
    /// （实测用夸张三角验证过：三角被完美裁出，说明 Region 确实被应用）。</para>
    /// <para><b>注意</b>：系统每次打开列表会重设自己的区域，所以必须在
    /// 下拉打开时**每次**重套（不能只套一次）。</para>
    /// </summary>
    private void OnDropDownOpened(object? sender, EventArgs e)
    {
        try
        {
            // 宿主订阅的事件（内部也会用同一个入口给系统列表套圆角）。
            EventHandler? h = DropDownOpened;
            if (h != null) h(this, e);

            if (_dropDownRadius <= 0) return;

            // 【关键：套 Region 后必须强制重绘】系统列表窗口是**直接绘制**的
            // （实测：子类化后 WM_PAINT 从不触发；普通 WM_PAINT 也不走），
            // 它重绘时会**重设自己的 Region** → 我们刚套的圆角立刻被抹掉。
            // 正解：套完 Region 立刻 InvalidateRect + UpdateWindow + RedrawWindow，
            // 强制它用**当前的 Region** 重绘一次（实测：左上/右上角已圆 ✓）。
            // 之后再用定时器补几刀，防止系统后续重绘又抹掉。
            try
            {
                // 【诊断】打印列表窗口尺寸，确认 DropDown 事件触发时列表是否已显示。
                var dbg = new COMBOBOXINFO();
                dbg.cbSize = Marshal.SizeOf(typeof(COMBOBOXINFO));
                if (GetComboBoxInfo(_inner.Handle, ref dbg) && dbg.hwndList != IntPtr.Zero)
                {
                    RECT dr;
                    GetWindowRect(dbg.hwndList, out dr);
                    System.Diagnostics.Debug.WriteLine("[KxPillComboBox] DropDown 时 list=" +
                        (dr.Right - dr.Left) + "x" + (dr.Bottom - dr.Top));
                    Console.WriteLine("[KxPillComboBox] DropDown 时 list=" +
                        (dr.Right - dr.Left) + "x" + (dr.Bottom - dr.Top));
                }

                // 【关键：必须等列表"真正显示"后再套 Region】
                // DropDown 事件触发时列表窗口**还没显示**（尺寸还是 0 或 1px，
                // 实测 list rect 宽度只有 1）→ 套上去的 Region 宽度=1 → 视觉无圆角。
                // 所以：① 立刻套一次（万一已显示）；② 用定时器在 60/160/320ms 各补一次
                //    （此时列表已完成布局，尺寸正确），每次套完强制重绘。
                ApplyDropDownRegion();
                int[] delays = { 60, 160, 320 };
                foreach (int delay in delays)
                {
                    var timer = new System.Windows.Forms.Timer { Interval = delay };
                    timer.Tick += (ts, te) =>
                    {
                        try
                        {
                            // 【V1.3.1】用 as 收窄：Timer.Tick 的 sender 在 net8 目标下
                            // 是可空 object，硬转换触发 CS8600/CS8602。
                            var tt = ts as System.Windows.Forms.Timer;
                            if (tt == null) return;
                            tt.Stop();
                            tt.Dispose();
                        }
                        catch { }
                        try { ApplyDropDownRegion(); }
                        catch { }
                    };
                    timer.Start();
                }
            }
            catch { }
        }
        catch { /* 圆角失败只影响弹出列表四角，不影响下拉交互 */ }
    }

    // ---- 系统弹出列表窗口套圆角（Region + 强制重绘）----

    /// <summary>给指定列表窗口句柄套圆角 Region。</summary>
    private void ApplyRegionToListWindow(IntPtr hwndList)
    {
        try
        {
            if (_dropDownRadius <= 0) return;
            RECT lr;
            if (!GetWindowRect(hwndList, out lr)) return;
            int w = lr.Right - lr.Left;
            int hgt = lr.Bottom - lr.Top;
            if (w <= 2 || hgt <= 2) return;

            // 【关键：先去掉列表窗口的系统边框】
            // 系统列表自带 WS_BORDER / WS_EX_CLIENTEDGE（直角边框），
            // 它在绘制时会**重设自己的 Region**（把我们的圆角抹掉）。
            // 去掉边框后系统不再需要管圆角 → 我们的 Region 得以保留（实测坐实）。
            try
            {
                long style = GetWindowLongPtr(hwndList, GWL_STYLE).ToInt64();
                if ((style & WS_BORDER) != 0)
                    SetWindowLongPtr(hwndList, GWL_STYLE, new IntPtr(style & ~WS_BORDER));
                long ex = GetWindowLongPtr(hwndList, GWL_EXSTYLE).ToInt64();
                if ((ex & WS_EX_CLIENTEDGE) != 0)
                    SetWindowLongPtr(hwndList, GWL_EXSTYLE, new IntPtr(ex & ~WS_EX_CLIENTEDGE));
                // 刷新非客户区（让去掉边框生效）。
                SetWindowPos(hwndList, IntPtr.Zero, 0, 0, 0, 0,
                    SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
            }
            catch { }

            // 【只套 Region（bRedraw=true），不要额外强制重绘】
            // 实测（对照实验坐实）：
            //   · 探针版（只 SetWindowRgn + bRedraw=true）→ **左上/右上角已圆** ✓
            //   · 库版（额外 InvalidateRect + UpdateWindow + RedrawWindow）→ 反而被抹掉 ✗
            // 原因：额外强制重绘会触发系统**重设自己的 Region**
            // （它在自己的绘制里调 SetWindowRgn 复位），把我们的圆角抹掉；
            // 而 bRedraw=true 那一次重绘发生在系统复位**之前**，圆角保住了。
            using (GraphicsPath p = KxRoundPath.RoundRect(w, hgt, _dropDownRadius))
            using (Region reg = new Region(p))
            {
                IntPtr hrgn = reg.GetHrgn(_gfx);
                SetWindowRgn(hwndList, hrgn, true);   // bRedraw=true → 系统用新 Region 重绘
                DeleteObject(hrgn);
            }
            System.Diagnostics.Debug.WriteLine("[KxPillComboBox] 列表圆角已套: " + w + "x" + hgt);
        }
        catch { }
    }

    /// <summary>
    /// 捕获 <c>WM_COMMAND</c> 里的 <c>CBN_DROPDOWN</c> 通知 —— 内层 ComboBox 被挪到
    /// 外壳下方后，它的 <c>DropDown</c> 事件**不会触发**（实测：无输出），
    /// 但系统展开列表时仍会向父窗口发 <c>CBN_DROPDOWN</c> 通知，
    /// 这是唯一在"内层不可见"时也可靠的挂钩点。
    /// </summary>
    protected override void WndProc(ref Message m)
    {
        try
        {
            if (m.Msg == WM_COMMAND)
            {
                // HIWORD(m.WParam) == CBN_DROPDOWN 且 lParam 是内层 ComboBox 的句柄
                int code = (int)(((long)m.WParam >> 16) & 0xFFFF);
                if (code == CBN_DROPDOWN && m.LParam == _inner.Handle)
                {
                    OnDropDownOpened(this, EventArgs.Empty);
                }
            }
        }
        catch { }
        base.WndProc(ref m);
    }

    /// <summary>给系统弹出列表窗口套圆角 Region（一次性，延迟调用）。</summary>
    private void ApplyDropDownRegion()
    {
        try
        {
            // 【关键：必须每次重新取 hwndList】系统列表窗口是**按需创建/复用**的，
            // 句柄可能变；缓存的旧句柄套 Region 套不到当前显示的窗口（实测：无效）。
            var info = new COMBOBOXINFO();
            info.cbSize = Marshal.SizeOf(typeof(COMBOBOXINFO));
            if (!GetComboBoxInfo(_inner.Handle, ref info)) return;
            if (info.hwndList == IntPtr.Zero) return;

            // 【关键：列表窗口此时可能还没量好尺寸】先取窗口矩形，尺寸为 0 说明
            // 还没显示 → 下一轮定时器再试。
            ApplyRegionToListWindow(info.hwndList);
        }
        catch { }
    }

    /// <summary>供 Region 换算用的临时 Graphics（只需一个 DC，全生命周期复用）。</summary>
    private static readonly Graphics _gfx = Graphics.FromHwnd(IntPtr.Zero);

    // ---- Win32（弹出列表圆角用）----
    // 【混淆兼容】显式写 EntryPoint：混淆器会重命名本类的方法名，
    // P/Invoke 默认按方法名找导出函数会抛 DllNotFoundException。
    private const int CB_SHOWDROPDOWN = 0x014F;

    [StructLayout(LayoutKind.Sequential)]
    private struct COMBOBOXINFO
    {
        public int cbSize;
        public RECT rcItem;
        public RECT rcButton;
        public int stateButton;
        public IntPtr hwndCombo;
        public IntPtr hwndItem;
        public IntPtr hwndList;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", EntryPoint = "SendMessage")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", EntryPoint = "GetComboBoxInfo")]
    private static extern bool GetComboBoxInfo(IntPtr hwndCombo, ref COMBOBOXINFO pcbi);

    [DllImport("user32.dll", EntryPoint = "GetWindowRect")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll", EntryPoint = "SetWindowRgn")]
    private static extern int SetWindowRgn(IntPtr hWnd, IntPtr hRgn, bool bRedraw);

    [DllImport("user32.dll", EntryPoint = "DeleteObject")]
    private static extern bool DeleteObject(IntPtr hObject);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll", EntryPoint = "SetWindowPos", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int X, int Y, int cx, int cy, uint uFlags);

    // ---- 窗口样式常量（去掉系统列表的边框）----
    private const int GWL_STYLE = -16;
    private const int GWL_EXSTYLE = -20;
    private const int WS_BORDER = 0x00800000;
    private const int WS_EX_CLIENTEDGE = 0x00000200;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;

    // ---- WM_COMMAND 捕获下拉展开通知 ----
    private const int WM_COMMAND = 0x0111;
    private const int CBN_DROPDOWN = 1;
}
