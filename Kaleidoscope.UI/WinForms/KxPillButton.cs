// =========================================================================
// KxPillButton：WinForms 自绘胶囊按钮（V1.1.0 新增；V1.5.0 能力下沉升级）
//
// 【干什么】自绘一个"两端半圆"的按钮：
//   ① 画圆角/胶囊底（抗锯齿，边缘无锯齿毛边）；
//   ② 画居中文字（ClearType 渲染，与系统按钮文字清晰度一致）；
//   ③ 可选描边、悬停态、按下态、禁用态。
//
// 【为什么必须自绘（三个实测结论，不是审美偏好）】
//   ① Region 裁剪对"纯色控件"有效（Button 蓝底白字裁完就是干净胶囊），
//      但**裁不出抗锯齿边缘**——Region 是像素级硬裁，弧线是台阶状锯齿。
//      自绘走 GDI+ GraphicsPath + AntiAlias，弧线平滑。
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
//     btn.Variant = KxPillVariant.Ok;        // 语义档（绿实底）
//   事件（Click/MouseEnter/...）与原生 Button 完全一致。
//
// 【V1.5.0 新增：语义档（Variant）——与宿主 HJVision ThemePillButton 同源】
//   Default     主色实底（默认；可配 GradientEndColor 走 45° 渐变）
//   Ghost       描边胶囊（父链底 + 边框描边 + 正文色字，悬停边/字转主色）
//   OkLine      语义描边（绿字/绿边，悬停 OkDim 弱底）
//   DangerLine  语义描边（红字/红边，悬停 NgDim 弱底）
//   Ok/Danger/Warn  语义实底 45° 渐变 + 白字（悬停提亮 12%）
//
//   【Tag 兼容】Variant 保持 Default 时，会识别宿主旧代码写在 Tag 上的语义档
//   字符串（"BtnGhost"/"BtnOkLine"/"BtnDangerLine"/"BtnOk"/"BtnDanger"/"BtnWarn"）——
//   存量窗体批量迁移时 Designer 的 Tag 行原样保留、只换类型名，视觉逐像素同源。
//
// 【V1.5.0 新增：标签双模（AutoLabel）】
//   AutoLabel=true 时反射检测"是否订阅过 Click"：没订阅 = 纯展示胶囊标签
//   （悬停不变色、不出手型、不响应按下）；订阅了 = 正常按钮。
//   默认 false（普通按钮），存量宿主行为零变化。
//
// 【V1.5.0 新增：BoldText】文字加粗副本（语义档默认加粗；Default 档默认不加粗，
//   与 IrisVision 存量观感一致）。
//
// 【主题接入】颜色不写死：默认档底色取 Accent（缺省跟 KxToken.ButtonPrimaryBg），
//   语义档取 KxToken 状态色板；换肤时句柄期订阅 Changed 自动重绘。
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
/// 胶囊按钮的语义档位（V1.5.0，与宿主 HJVision ThemePillButton 的 Tag 语义档一一对应）。
/// <para>色值全部走 <see cref="KxThemeTokens"/>，不要在窗体里写死。</para>
/// </summary>
public enum KxPillVariant
{
    /// <summary>默认档：主色实底（Accent；可配 <see cref="KxPillButton.GradientEndColor"/> 渐变）。</summary>
    Default = 0,
    /// <summary>描边胶囊：父链底 + 边框描边 + 正文色字，悬停时边/字转主色。</summary>
    Ghost = 1,
    /// <summary>语义描边（绿）：绿字绿边，悬停铺 OkDim 弱底。</summary>
    OkLine = 2,
    /// <summary>语义描边（红）：红字红边，悬停铺 NgDim 弱底。</summary>
    DangerLine = 3,
    /// <summary>语义实底（绿）：45° 渐变 + 白字，悬停提亮。</summary>
    Ok = 4,
    /// <summary>语义实底（红）：45° 渐变 + 白字。</summary>
    Danger = 5,
    /// <summary>语义实底（琥珀）：45° 渐变 + 白字。</summary>
    Warn = 6,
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
/// Button 就够了（最快、零风险）；本控件的价值在于需要<b>渐变底/描边/语义档/自定义
/// 悬停态</b>等原生 Button 给不了的场合。</para>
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

    // ---- 语义档 / 标签双模 / 渐变（V1.5.0）----
    private KxPillVariant _variant = KxPillVariant.Default;
    private Color? _gradientEnd;
    private bool _autoLabel;
    private bool _boldText;
    private bool _foreColorExplicit;
    private Font? _boldFont;
    /// <summary>
    /// <see cref="_boldFont"/> 是否为**本控件自己 new 出来的副本**（即拥有所有权、可以 Dispose）。
    /// <para><b>为什么需要这个标志（V1.6.2 血泪，IrisVision DeveloperModeForm 实拍崩溃）</b>：
    /// 当 <see cref="Control.Font"/> 本身已是粗体时，<see cref="RebuildBoldFont"/> 直接借用
    /// <c>Font</c> 的引用缓存到 <see cref="_boldFont"/>（不 new 副本）。而 WinForms 控件的
    /// Font 属性在"继承父容器字体"时返回的**就是父容器/窗体的同一个 Font 对象引用**（不是克隆）。
    /// 旧实现不区分"借用"与"自建"，字体一变就把 <see cref="_boldFont"/> Dispose 掉——
    /// 继承场景下这等于**把父容器的字体对象释放了**：随后任何 `parent.Font.Height` /
    /// `GroupBox.DisplayRectangle`（Label.AutoSize 内部会走）都会抛
    /// <c>ArgumentException: 参数无效</c>，整个窗体构造失败。
    /// 修复原则：**只 Dispose 自己 new 的副本（_boldFontOwned=true），借用引用一律不碰**。
    /// </para>
    /// </summary>
    private bool _boldFontOwned;
    /// <summary>Control 私有静态字段 EventClick 的键（反射一次缓存，检测 Click 是否有订阅）。</summary>
    private static object? s_eventClickKey;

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
        RebuildBoldFont();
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
        // 【V1.8.1 血泪】Region 一变，WinForms 只让"新旧 Region 差集"那一小块失效——
        // 若尺寸是由外部 Control.Scale 整体放大的（UiLayout.FitDialog），失效区可能
        // 只覆盖控件的一部分，OnPaint 的 ClipRectangle 就带着这个残区，文字只画了
        // 落在 clip 里的那半截（实测：报表窗放大 1.25 倍后"导出 Excel"只剩 "xel"、
        // "查询"整字消失，DrawToBitmap 却完全正常）。必须显式全控件重绘一次。
        Invalidate();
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
        // 语义档的颜色恒走 Token，必须重绘。
        if (_accentFromTheme || ResolveVariant() != KxPillVariant.Default) Invalidate();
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
    /// 语义档（V1.5.0）：Default/Ghost/OkLine/DangerLine/Ok/Danger/Warn。
    /// <para>保持 Default 时还会识别 Tag 上的旧宿主语义档字符串（见类头"Tag 兼容"）。</para>
    /// </summary>
    public KxPillVariant Variant
    {
        get { return _variant; }
        set
        {
            if (_variant == value) return;
            _variant = value;
            ApplySelfRegion();   // 形状不受影响，但语义档可能改字重 → 统一重绘
            Invalidate();
        }
    }

    /// <summary>
    /// 渐变尾色（V1.5.0）：非 null 时主色底走 45° 渐变（起色=Accent，尾色=本值）；
    /// null（默认）= 纯色实底，与存量宿主视觉一致。
    /// <para>语义实底档（Ok/Danger/Warn）自带渐变，不需要设本属性。</para>
    /// </summary>
    public Color? GradientEndColor
    {
        get { return _gradientEnd; }
        set { _gradientEnd = value; Invalidate(); }
    }

    /// <summary>
    /// 标签双模（V1.5.0）：true 时反射检测是否订阅过 Click——
    /// 没订阅 = 纯展示胶囊标签（悬停不变色、不出手型、不响应按下）；
    /// 订阅了 = 正常按钮。默认 false（普通按钮，存量行为零变化）。
    /// </summary>
    public bool AutoLabel
    {
        get { return _autoLabel; }
        set { _autoLabel = value; Invalidate(); }
    }

    /// <summary>文字是否加粗（V1.5.0；语义档建议开启，Default 档默认关闭以保存量观感）。</summary>
    public bool BoldText
    {
        get { return _boldText; }
        set { if (_boldText != value) { _boldText = value; RebuildBoldFont(); Invalidate(); } }
    }

    /// <summary>
    /// 当前是否处于"标签模式"（AutoLabel=true 且从未订阅 Click）。
    /// <para>探针/宿主可用它判断控件当前是按钮还是纯展示标签。</para>
    /// </summary>
    public bool IsLabelMode
    {
        get { return _autoLabel && !HasClickHandler; }
    }

    /// <summary>
    /// 是否订阅过 Click（反射查 Control 内部 EventHandlerList 的 EventClick 键）。
    /// 查失败按"是按钮"处理（保守：交互反馈宁可多给）。
    /// </summary>
    private bool HasClickHandler
    {
        get
        {
            try
            {
                if (s_eventClickKey == null)
                {
                    s_eventClickKey = typeof(Control).GetField("EventClick",
                        System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                        ?.GetValue(null);
                }
                return s_eventClickKey != null && Events[s_eventClickKey] != null;
            }
            catch { return true; }
        }
    }

    /// <summary>
    /// 解析当前语义档：显式 <see cref="Variant"/> 优先；Default 时读 Tag 旧宿主档
    /// （"BtnGhost"/"BtnOkLine"/"BtnDangerLine"/"BtnOk"/"BtnDanger"/"BtnWarn"）。
    /// </summary>
    private KxPillVariant ResolveVariant()
    {
        if (_variant != KxPillVariant.Default) return _variant;
        switch (Tag as string)
        {
            case "BtnGhost": return KxPillVariant.Ghost;
            case "BtnOkLine": return KxPillVariant.OkLine;
            case "BtnDangerLine": return KxPillVariant.DangerLine;
            case "BtnOk": return KxPillVariant.Ok;
            case "BtnDanger": return KxPillVariant.Danger;
            case "BtnWarn": return KxPillVariant.Warn;
            default: return KxPillVariant.Default;
        }
    }

    /// <summary>重建文字加粗副本（构造 / OnFontChanged / BoldText 变化时调）。</summary>
    private void RebuildBoldFont()
    {
        try
        {
            // 【V1.6.2 红线】只释放"自己 new 出来的副本"。
            // Font 本身是 Bold 时 _boldFont 只是借用 Font 的引用（可能就是父容器/窗体的
            // 同一个字体对象），Dispose 它会让父容器 Font.Height 抛"参数无效"
            // （DeveloperModeForm 构造时 GroupBox 字体被按钮误释放、Label.AutoSize 崩溃）。
            // 判定所有权必须靠 _boldFontOwned，不能靠 "_boldFont != Font"——
            // 前后两次 Font 不是同一对象时，旧对象可能仍是外部传入的借用引用。
            if (_boldFont != null && _boldFont != Font && _boldFontOwned)
            {
                try { _boldFont.Dispose(); } catch { }
            }

            if (Font.Bold)
            {
                _boldFont = Font;          // 借用，不拥有
                _boldFontOwned = false;
            }
            else
            {
                _boldFont = new Font(Font, FontStyle.Bold);   // 自建副本，拥有
                _boldFontOwned = true;
            }
        }
        catch
        {
            _boldFont = Font;
            _boldFontOwned = false;
        }
    }

    /// <inheritdoc/>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        RebuildBoldFont();   // Designer 设的字号生效后同步重建加粗副本
    }

    /// <summary>
    /// 显式字色开关（V1.5.0）：语义档缺省用语义字色（白/绿/红），
    /// 宿主显式设置 ForeColor 后以宿主的为准。
    /// </summary>
    public override Color ForeColor
    {
        get { return base.ForeColor; }
        set { _foreColorExplicit = true; base.ForeColor = value; }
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
        if (IsLabelMode) return;              // 标签模式：悬停完全静态（不变色不出手型）
        _hovered = true;
        try { Cursor = Cursors.Hand; } catch { }
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!_hovered && !_pressed) return;
        _hovered = false;
        _pressed = false;                     // 快速划过时按下态一并复位（防卡在按压色）
        try { Cursor = Cursors.Default; } catch { }
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        base.OnMouseDown(mevent);
        if (mevent.Button == MouseButtons.Left && Enabled && !IsLabelMode)
        {
            _pressed = true;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        base.OnMouseUp(mevent);
        if (_pressed) { _pressed = false; Invalidate(); }
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        Invalidate();
    }

    /// <summary>
    /// 绘制入口：Default 档走存量逻辑（Accent/BackColor 纯色或渐变），
    /// 语义档走 <see cref="PaintSemantic"/>（V1.5.0）。
    /// </summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;

        // 【V1.8.7 红线：必须先铺父容器底色——"按钮边缘杂色"的根因】
        // 抗锯齿绘制时，圆角路径边缘那一圈像素是"胶囊色 × 覆盖率 + 底层色 × (1-覆盖率)"
        // 的半透明混合。底层若从未被填充，混进去的就是**双缓冲位图的未初始化内容**
        // （DIB 初值不定，实测是暗灰蓝），于是圆角/端头出现一圈比底色更暗的"杂色描边"
        // ——用户实拍反馈"按钮的边缘有杂色"，4 倍放大能看到端头 4~5px 宽的暗色带
        // （主按钮 Accent=52,152,219，边缘实测 26,76,110 / 45,133,192）。
        //
        // 【为什么写在这里、不是 OnPaintBackground】
        // 本控件构造里设了 ControlStyles.AllPaintingInWmPaint，而 Button 的
        // WndProc 路径**根本不调用 OnPaintBackground**（实测调用次数 = 0，
        // 所以早先写在 OnPaintBackground 里的修复完全不生效）。OnPaint 才是
        // 唯一可靠的绘制入口（KxCloseButton 也是在同一位置铺底）。
        //
        // 【为什么铺"父容器色"而不是 BackColor】
        // 铺 BackColor 会把圆角四角也填上（Region 已裁掉那四块，但填色本身会
        // 在抗锯齿边缘混入不正确的色）。父容器色才是圆角外真正该透出的颜色，
        // 边缘像素混合到它 → 弧线干净、无杂色。
        // 【实测对照】铺父色前边缘 45% 像素比 Accent 更暗；铺后 0.4%（仅正常 AA 过渡）。
        Color parentBg = KxThemeTokens.ResolveOpaqueBackColor(Parent, BackColor);
        if (parentBg.A == 0) parentBg = BackColor;
        if (parentBg.A > 0)
        {
            // 矩形填充不需要抗锯齿；且必须先关 AA，否则 GDI+ 会把矩形边界
            // 也做半透明混合（KxCloseButton 实测：左边缘出现 1px 浅色竖线）。
            SmoothingMode oldSmoothing = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.None;
            using (var bgBrush = new SolidBrush(parentBg))
            {
                g.FillRectangle(bgBrush, ClientRectangle);
            }
            g.SmoothingMode = oldSmoothing;
        }

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        Rectangle rect = new Rectangle(0, 0, Width, Height);
        if (rect.Width <= 2 || rect.Height <= 2) return;

        KxPillVariant variant = ResolveVariant();
        if (variant == KxPillVariant.Default)
            PaintDefault(g, rect);
        else
            PaintSemantic(g, rect, variant);
    }

    /// <summary>
    /// 默认档绘制（存量行为 + V1.5.0 的渐变尾色/标签双模/可选加粗）。
    /// </summary>
    private void PaintDefault(Graphics g, Rectangle rect)
    {
        bool label = IsLabelMode;
        // 底色：按下 > 悬停 > 常态；禁用态走系统灰。
        Color back = ResolveBackColor();
        // 禁用态文字：普通按钮用系统灰；状态色块模式尊重宿主设的 ForeColor
        // （WindowPointForm 禁用格子是"灰底 + 浅灰字"宿主自己配好的）。
        Color fore = Enabled || _useBackColorAsAccent ? ForeColor : SystemColors.GrayText;

        // 渐变尾色（V1.5.0）：仅默认档 + 显式给了尾色 + 非状态色块模式。
        bool gradient = _gradientEnd.HasValue && !_useBackColorAsAccent && back.A > 0;
        Color back2 = back;
        if (gradient)
        {
            back2 = _gradientEnd!.Value;
            // 与底色同步做状态变换，避免 hover 时只有起色变、尾色不动造成色带断裂。
            if (!Enabled)
            {
                back2 = ControlPaint.Light(back2, 0.55f);
            }
            else if (!label)
            {
                if (_pressed) back2 = ControlPaint.Dark(back2, 0.10f);
                else if (_hovered) back2 = ControlPaint.Light(back2, 0.08f);
            }
        }

        // 画底：绘制路径内缩 1px、半径同步少 1（V1.3.0 口径），
        // 与 Region（外扩）配对 → 1px 描边完整落在裁剪区内侧，圆弧平滑无断口。
        using (GraphicsPath path = KxRoundPath.InnerPath(rect, ResolveCapsule(), _pillRadius))
        {
            if (back.A > 0)
            {
                if (gradient)
                {
                    // 画笔矩形外扩 1px：防线性渐变两端抗锯齿出淡边（GDI 经典坑）。
                    Rectangle ext = rect; ext.Inflate(1, 1);
                    using (LinearGradientBrush brush = new LinearGradientBrush(ext, back, back2, 45f))
                        g.FillPath(brush, path);
                }
                else
                {
                    using (SolidBrush brush = new SolidBrush(back))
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
        Font textFont = _boldText ? (_boldFont ?? Font) : Font;
        bool multiLine = !string.IsNullOrEmpty(Text) && Text.IndexOf('\n') >= 0;
        Rectangle textRect = multiLine ? Rectangle.Inflate(rect, -6, -4) : rect;
        TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
            | TextFormatFlags.NoPrefix
            | (multiLine ? TextFormatFlags.WordBreak : TextFormatFlags.SingleLine);
        TextRenderer.DrawText(g, Text, textFont, textRect, fore, flags);
    }

    /// <summary>
    /// 语义档绘制（V1.5.0）：按 <see cref="KxPillVariant"/> 解析底/字/边，
    /// 再叠加悬停/按下/置灰状态与宿主显式覆盖（HoverBackColor/BorderColor/ForeColor）。
    /// </summary>
    private void PaintSemantic(Graphics g, Rectangle rect, KxPillVariant variant)
    {
        bool label = IsLabelMode;
        bool interactive = Enabled && !label;
        bool hover = interactive && _hovered;
        bool press = interactive && _pressed;

        Color face, face2, fore, border;
        bool gradient;
        ResolveVariantBase(variant, out face, out face2, out gradient, out fore, out border);

        // —— 交互态覆盖（标签模式恒初始态；禁用恒置灰）——
        if (!Enabled)
        {
            // 置灰：底色往宿主底里褪（半透明观感）+ 文字灰，一眼"不可用但看得见"
            face = ControlPaint.Light(face, 0.55f);
            face2 = ControlPaint.Light(face2, 0.55f);
            fore = KxThemeTokens.Get(KxToken.Muted);
            border = ControlPaint.Light(border, 0.55f);
        }
        else if (press)
        {
            face = ControlPaint.Dark(face, 0.05f);
            face2 = ControlPaint.Dark(face2, 0.05f);
        }
        else if (hover)
        {
            if (variant == KxPillVariant.OkLine)
            {
                face = face2 = KxThemeTokens.Get(KxToken.StatusOkDim);
            }
            else if (variant == KxPillVariant.DangerLine)
            {
                face = face2 = KxThemeTokens.Get(KxToken.StatusNgDim);
            }
            else if (variant == KxPillVariant.Ghost)
            {
                // Ghost 描边档：底保持不变，边/字转主色
                fore = KxThemeTokens.Get(KxToken.Accent);
                border = fore;
            }
            else
            {
                // 实底档：底提亮 12%
                face = ControlPaint.Light(face, 0.12f);
                face2 = ControlPaint.Light(face2, 0.12f);
            }
        }

        // —— 宿主显式覆盖（与 Default 档的属性语义保持一致）——
        if (hover && _hoverBack.HasValue) { face = face2 = _hoverBack.Value; gradient = false; }
        if (press && _pressedBack.HasValue) { face = face2 = _pressedBack.Value; gradient = false; }
        if (_borderWidth > 0 && _borderColor.A > 0) border = _borderColor;
        if (_foreColorExplicit) fore = ForeColor;

        // —— 胶囊本体（InnerPath 与 Region 完全一致；描边走 StrokePath 内缩 1px）——
        using (GraphicsPath path = KxRoundPath.InnerPath(rect, ResolveCapsule(), _pillRadius))
        {
            if (gradient && face.A > 0)
            {
                Rectangle ext = rect; ext.Inflate(1, 1);
                using (LinearGradientBrush br = new LinearGradientBrush(ext, face, face2, 45f))
                    g.FillPath(br, path);
            }
            else if (face.A > 0)
            {
                using (SolidBrush fb = new SolidBrush(face))
                    g.FillPath(fb, path);
            }

            bool stroke = border.A > 0 && border != Color.Transparent;
            if (stroke)
            {
                int bw = _borderWidth > 0 ? _borderWidth : 1;
                using (var strokePath = KxRoundPath.StrokePath(rect.Width, rect.Height,
                    ResolveCapsule(), _pillRadius))
                using (var pen = new Pen(border, bw))
                    g.DrawPath(pen, strokePath);
            }
        }

        // —— 文字（语义档恒加粗：mockup .btn{font-weight:700}）——
        Font textFont = _boldFont ?? Font;
        TextRenderer.DrawText(g, Text, textFont, rect, fore,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPrefix);
    }

    /// <summary>
    /// 解析语义档"初始态"配色（V1.5.0，与宿主 HJVision ThemePillButton 的 ResolveBase 同源）：
    /// 底/尾色/是否渐变/字色/描边色。
    /// </summary>
    private void ResolveVariantBase(KxPillVariant variant, out Color face, out Color face2,
        out bool gradient, out Color fore, out Color border)
    {
        bool dark = KxThemeTokens.IsDark;
        // 缺省假设：主色渐变实底 + 白字（Default 档与宿主"无语义 Tag"档同语言）
        gradient = true;
        face = KxThemeTokens.Get(KxToken.Accent);
        face2 = KxThemeTokens.Get(KxToken.Accent2);
        fore = Color.White;
        border = face;

        switch (variant)
        {
            case KxPillVariant.Ghost:
                // 描边胶囊：底=父链不透明底（伪透明，比死填 FormBg 更准——卡上也完美）
                gradient = false;
                face = face2 = KxThemeTokens.ResolveOpaqueBackColor(Parent, KxThemeTokens.Get(KxToken.FormBg));
                fore = dark ? Color.White : KxThemeTokens.Get(KxToken.Fore);
                border = KxThemeTokens.Get(KxToken.Border);
                break;

            case KxPillVariant.OkLine:
            case KxPillVariant.DangerLine:
                // 语义描边档：透明底 + 语义描边 + 语义字
                gradient = false;
                face = face2 = KxThemeTokens.ResolveOpaqueBackColor(Parent, KxThemeTokens.Get(KxToken.FormBg));
                fore = KxThemeTokens.GetStatusStrong(variant == KxPillVariant.OkLine
                    ? KxStatusKind.Ok : KxStatusKind.Ng);
                border = fore;
                break;

            case KxPillVariant.Ok:
            case KxPillVariant.Danger:
            case KxPillVariant.Warn:
                // 语义实底渐变：尾端深 12% 压白字（与宿主 ApplySunny 色表同源）
                {
                    KxStatusKind kind = variant == KxPillVariant.Ok ? KxStatusKind.Ok
                        : variant == KxPillVariant.Danger ? KxStatusKind.Ng
                        : KxStatusKind.Warn;
                    Color c1 = KxThemeTokens.GetStatusStrong(kind);
                    gradient = true;
                    face = c1;
                    face2 = ControlPaint.Dark(c1, 0.12f);
                    border = c1;
                    fore = Color.White;
                }
                break;
        }
    }

    /// <summary>底色亮度（0~1，感知加权）：>0.55 配黑字，否则白字。</summary>
    private static double Luminance(Color c)
    {
        return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
    }

    /// <summary>
    /// 解析当前态底色（按下/悬停/常态/禁用）。标签模式下恒常态（无悬停/按下反馈）。
    /// </summary>
    private Color ResolveBackColor()
    {
        bool interactive = Enabled && !IsLabelMode;
        bool hover = interactive && _hovered;
        bool press = interactive && _pressed;

        // 状态色块模式：常态底色 = BackColor（宿主按业务状态设好的色）。
        // 禁用态**保留 BackColor**（格子禁用=灰底灰字，底色语义由宿主决定），
        // 只有普通模式才回落系统灰（按钮"变灰"语义）。
        if (_useBackColorAsAccent)
        {
            Color baseColor = BackColor;
            if (!Enabled) return baseColor;
            if (press && _pressedBack.HasValue) return _pressedBack.Value;
            if (hover && _hoverBack.HasValue) return _hoverBack.Value;
            if (press) return Darken(baseColor, 0.10f);
            if (hover) return Lighten(baseColor, 0.06f);
            return baseColor;
        }

        if (!Enabled) return SystemColors.Control;
        if (press && _pressedBack.HasValue) return _pressedBack.Value;
        if (hover && _hoverBack.HasValue) return _hoverBack.Value;

        // V1.3.1：走 Accent 属性而不是 _accent 字段——跟随档才能拿到 Token 的实时主题色。
        Color accent = Accent;
        if (press) return Darken(accent, 0.10f);
        if (hover) return Lighten(accent, 0.08f);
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

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // 同 RebuildBoldFont：借用父容器/窗体的字体引用绝不能释放（V1.6.2 红线），
            // 只 Dispose 自己 new 的加粗副本。
            try { if (_boldFont != null && _boldFont != Font && _boldFontOwned) _boldFont.Dispose(); } catch { }
            _boldFont = null;
            _boldFontOwned = false;
        }
        base.Dispose(disposing);
    }

    /// <summary>
    /// 背景留空（真正铺底在 <see cref="OnPaint"/> 开头完成）。
    /// <para><b>【V1.8.7 重要】不要在这里铺底——它根本不会被调用。</b>
    /// 本控件构造里设了 <see cref="ControlStyles.AllPaintingInWmPaint"/>，
    /// Button 的 WndProc 路径直接走 OnPaint、跳过 OnPaintBackground
    /// （实测调用次数恒为 0）。曾把"铺父色修边缘杂色"的代码写在这里，
    /// 结果完全不生效（按钮边缘杂色依旧）。铺底逻辑见 OnPaint 开头的注释。</para>
    /// </summary>
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // 故意留空：本方法在本控件上不会被调用（见上方注释），
        // 底色由 OnPaint 统一铺（先铺父色、再画胶囊本体）。
    }
}
