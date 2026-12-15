// =========================================================================
// KxIconButton：带语义动效的圆形图标按钮（WinForms 版，V1.9.0 新增）
//
// 【干什么】
//   一颗 26~28px 的"圆形图标按钮"完整壳：
//     · 透明圆底（不画实心方块，只按需铺父容器底色让四角干净）；
//     · 悬停主色柔光 + 描边点亮 + 图标不变形；
//     · 按下整壳缩 0.92 → 松手弹回；
//     · 点击涟漪（细环扩散淡出）；
//     · 语义动效：Spin（转一圈）/ Wobble（左右摇摆）/ Flip（反向转一圈）/
//       Nod（轻轻点头）/ None；
//     · Spin 可选再扫过一道 90° 光弧；
//     · IsNudging 提醒循环（气泡提示出现时让按钮"自己动"，点一次即停）；
//     · 可选右下角小圆点徽标（"已登录"这类状态标记）；
//     · 可选"图标 + 角色/等级文字"（V1.10.0：ShowRoleText 打开且 RoleText 非空时，
//       圆标靠左、右侧按角色语义色（灰/蓝/橙）显示等级文字，用于账号身份区）。
//
// 【V1.10.0 角色文字口径（改这段先读）】
//   · 默认 ShowRoleText=false：所有绘制坐标与 V1.9.0 完全一致（圆标居中、零像素变化），
//     老宿主（HuaJiVision 等）不受影响；
//   · 打开后按钮布局改成"左侧圆形图标 + 右侧文字"，**宽度由宿主用 MeasureRoleLayout(side)
//     算好后赋给 Size**——控件不会自己改尺寸（宿主在标题栏/工具栏里布局，自动改尺寸会打架）；
//   · 角色色默认走 KxThemeTokens（Warn=StatusWarnStrong 橙 / Info=Accent 蓝 / Muted 灰），
//     宿主可用 RoleTextColor 显式覆盖（深浅主题各自的品牌色）；
//   · **图标本体默认跟随角色色**（RoleGlyphColor，null=同 RoleTextColor）：登录后"橙色图标 +
//     橙色开发者"一眼可辨身份档位（V1.10.0 用户实拍要求"图标颜色也要同步变化"）；
//     关闭角色模式时仍用 GlyphColor，老宿主零影响；想保留图标品牌色可显式赋 RoleGlyphColor；
//   · 文字不参与按压/动效缩放（画在 shell 变换之外）：按钮按下时图标动、文字保持稳定可读。
//
// 【为什么要有它（对标 WPF 侧 Views/KxIconButton.cs）】
//   IrisVision 主界面标题栏原来放的是两个 88×30 的文字胶囊按钮（登录 / 设置），
//   占宽 176px，把型号/序列号/计数全挤在一起；改成图标按钮后只占 ~60px，
//   且图标本身能承载"账号/齿轮"的语义。WPF 版早已沉淀了同一套动效，
//   WinForms 侧此前只有 KxPillButton（文字胶囊），没有图标按钮——
//   本类把 WPF 版的能力**一比一复刻**过来，两栈调用方看到的语义完全一致：
//     Spin   刷新/重新加载（转一圈，可配光弧）
//     Wobble 提醒/呼叫（左右摇摆：-14° → 12° → -7° → 0）
//     Flip   成对图标翻面（太阳/月亮、开/关：反向转一圈）
//     Nod    确认/打招呼（垂直轻点 2.2px 再回弹，不抢注意力）
//
// 【三条纪律（沿用 WPF 版）】
//   ① 动效由控件在 OnClick 里统一播放，调用方**不要**自己在 Click 里再挂动画；
//   ② 图标颜色/柔光/描边/涟漪全部可显式覆盖（宿主主题色），默认走 KxThemeTokens；
//   ③ 无文字控件必须由宿主给 ToolTip + AccessibleName（可发现性），本类不代管。
//
// 【绘制口径（改外观先读，库内多次血泪）】
//   · OnPaint 开头先铺"父容器可解析底色"再画（KxPillButton V1.8.7 边缘杂色根因：
//     AA 边界像素与未初始化的双缓冲位图混合 → 圆边一圈脏边）；
//   · 铺底必须 SmoothingMode.None，否则 FillRectangle 自身边界也被 AA 混色；
//   · 图标路径统一走 KxIconPaths（24 网格，描边 2.0 圆头），任何尺寸都等比缩放；
//   · 所有坐标按控件**实际尺寸**算（不依赖 DPI 缩放因子），宿主给多大就画多大；
//   · 每帧不 new 多余的 GDI+ 对象（画刷/画笔都在 using 内即时创建/释放）。
//
// 【线程】只能 UI 线程使用（WinForms 通用约束）。
// =========================================================================

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
// ImplicitUsings 会把 System.Threading 也引进来，Timer 与 System.Threading.Timer 撞名；
// 本控件只用 WinForms 的 UI 线程定时器，起个别名一劳永逸。
using WinFormsTimer = System.Windows.Forms.Timer;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 图标按钮的点击动效类型（与 WPF 版 <c>KxIconMotion</c> 同名同义）。
/// </summary>
public enum KxIconMotion
{
    /// <summary>只做涟漪与按压回弹，图标本身不额外运动。</summary>
    None = 0,

    /// <summary>图标顺时针转一圈（刷新/重新加载语义）。</summary>
    Spin = 1,

    /// <summary>图标左右摇摆后回正（提醒/呼叫语义）。</summary>
    Wobble = 2,

    /// <summary>图标逆时针转一圈（成对图标"翻面"语义：太阳/月亮、开/关）。</summary>
    Flip = 3,

    /// <summary>图标轻轻向下点一下再回弹（确认/打招呼语义，例如账号、登录）。</summary>
    Nod = 4,
}

/// <summary>
/// 角色/等级文字的语义色档（V1.10.0，与 WPF 版 RFIDPostPro 的 <c>AccountRoleTone</c> 同口径）。
/// <para>决定"图标 + 图标右侧那段等级文字"的颜色：角色模式下二者同色，一眼可辨身份档位
/// （图标本体想要固定品牌色时，宿主可显式赋 <see cref="KxIconButton.RoleGlyphColor"/>）。</para>
/// <para>默认色走 <see cref="KxThemeTokens"/>，宿主可用
/// <see cref="KxIconButton.RoleTextColor"/> / <see cref="KxIconButton.RoleGlyphColor"/> 显式覆盖。</para>
/// </summary>
public enum KxRoleTone
{
    /// <summary>弱化档（普通账号 / 操作员）：主题 Muted 灰。</summary>
    Muted = 0,

    /// <summary>信息档（管理员）：主题 Accent 蓝。</summary>
    Info = 1,

    /// <summary>警示档（开发者 / 最高权限）：主题 StatusWarnStrong 橙。</summary>
    Warn = 2,
}

/// <summary>
/// 自绘圆形图标按钮（WinForms 侧，对标 WPF <c>KxIconButton</c>）。
/// <para>用法：</para>
/// <code>
/// var btn = new KxIconButton
/// {
///     Glyph = KxIconGlyph.Gear,
///     ClickMotion = KxIconMotion.Spin,
///     Size = new Size(28, 28),
///     GlyphColor = AppTheme.TextPrimary,
///     HoverGlyphColor = AppTheme.PrimaryBlue,
/// };
/// btn.Click += (s, e) =&gt; ShowMenu();
/// </code>
/// </summary>
public class KxIconButton : Button
{
    // ================= 动画节拍 =================
    // 【V1.10.2】这些数字的唯一事实来源是 Shared/KxIconButtonCore.cs（与 WPF 版共用），
    // 本类只做同名转发——改参数请改内核，不要在两侧控件里各写一份。
    // 转发用 const 而不是字段：仍是编译期常量，运行时零成本。

    /// <summary>动画定时器间隔（毫秒）。15ms ≈ 66fps，肉眼连续且不占满 UI 线程。</summary>
    private const int AnimIntervalMs = KxIconButtonCore.AnimIntervalMs;

    /// <summary>松手回弹时长（毫秒）。太短看不出弹性，太长像"按塌了"。</summary>
    private const int PressReleaseMs = KxIconButtonCore.PressReleaseMs;

    /// <summary>点击涟漪时长（毫秒）。</summary>
    private const int RippleMs = KxIconButtonCore.RippleMs;

    /// <summary>进程级单调时钟（三个按钮共用，避免每个实例各持一个 Stopwatch）。</summary>
    private static readonly Stopwatch s_clock = Stopwatch.StartNew();

    // ================= 可配属性 =================

    private KxIconGlyph _glyph = KxIconGlyph.None;
    private string? _glyphText;
    private string _glyphFontFamily = "Segoe UI Symbol";
    private float _glyphFontSize;
    private KxIconMotion _clickMotion = KxIconMotion.None;
    private int _motionDurationMs = KxIconButtonCore.DefaultMotionDurationMs;
    private bool _showMotionArc;
    private float _glyphRatio = KxIconButtonCore.DefaultGlyphRatio;
    private float _pressScale = KxIconButtonCore.DefaultPressScale;

    private Color? _glyphColor;
    private Color? _hoverGlyphColor;
    private Color? _glowColor;
    private Color? _ringColor;
    private Color? _rippleColor;
    private Color? _badgeColor;
    private bool _badgeVisible;
    // 键盘焦点是否画环（V1.11.1）：true=键盘聚焦也点亮（无障碍默认），false=只在鼠标悬停时点亮。
    private bool _showFocusRing = true;

    // ---- V1.10.0 角色/等级文字（默认关闭 = 与 V1.9.0 逐像素一致）----
    private bool _showRoleText;
    private string? _roleText;
    private KxRoleTone _roleTone = KxRoleTone.Muted;
    private Color? _roleTextColor;
    private Color? _roleGlyphColor;

    /// <summary>
    /// 圆标与右侧等级文字之间的水平间距（px，未缩放；绘制与
    /// <see cref="MeasureRoleLayout(int)"/> 共用同一常量，保证"量的宽度"就是"画得出"）。
    /// <para>V1.10.2 起唯一事实来源在内核（<see cref="KxIconButtonCore.RoleTextGap"/>）。</para>
    /// </summary>
    private const int RoleTextGap = KxIconButtonCore.RoleTextGap;

    /// <summary>文字右侧预留（px）：给抗锯齿/省略号留 2px，避免最后半像素被裁。</summary>
    private const int RoleTextRightPad = KxIconButtonCore.RoleTextRightPad;

    private bool _isNudging;

    // ================= 运行时状态 =================

    private bool _hovered;

    /// <summary>
    /// 悬停预转角度（度，默认 0 = 关闭）。大于 0 时鼠标进入按钮会把图标从 0°
    /// 平滑转到该角度、离开时转回——设置按钮用它做"齿轮预转一个齿距"的机械咬合手感。
    /// 与点击动效（OnClick 一次性播放）分层：悬停期间点击 Spin 仍正常播放。
    /// </summary>
    public float HoverSpinDegrees { get; set; }

    /// <summary>悬停预转当前目标（true=已转到 HoverSpinDegrees，false=回到 0）；-1 表示通道空闲。</summary>
    private long _hoverSpinStart = -1;

    /// <summary>悬停预转的起始角度（进入时通常为 0，点击动效复位后也能从当前角度续走）。</summary>
    private float _hoverSpinFrom;
    private bool _pressed;
    private float _shellScale = 1f;          // 整壳缩放（按下/回弹）
    private float _iconAngle;               // 图标旋转（度）
    private float _motionFrom;              // 点击转圈起点角（实时角，可能是悬停过渡的中间值）
    private float _motionTo;                // 点击转圈终点角（= 落点齿位 + 360，保证走满一圈）
    private float _iconOffsetY;             // 图标纵向位移（px，Nod 用）
    private float _rippleProgress = -1f;    // 0..1；<0 = 不画
    private float _arcProgress = -1f;       // 0..1；<0 = 不画
    private float _arcAngle;                // 光弧旋转（度）

    private long _motionStart = -1;         // 语义动效起点（毫秒，-1=未播放）
    private long _rippleStart = -1;
    private long _arcStart = -1;
    private long _releaseStart = -1;
    private float _releaseFrom = 1f;
    private KxIconMotion _runningMotion = KxIconMotion.None;

    private WinFormsTimer? _animTimer;
    private WinFormsTimer? _nudgeTimer;
    private bool _themeHooked;

    /// <summary>
    /// 构造：全自绘 + 双缓冲 + 尺寸变化重绘；不接收文字输入（图标按钮）。
    /// </summary>
    public KxIconButton()
    {
        SetStyle(ControlStyles.UserPaint
            | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable
            | ControlStyles.SupportsTransparentBackColor, true);

        TabStop = true;                        // 键盘能 Tab 进来（工控现场也用键盘）
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.PushButton;
        // BackColor 只用于"铺父色"兜底；控件本体在 OnPaint 里全量绘制。
        BackColor = Color.Transparent;
    }

    /// <summary>默认尺寸 28×28（与 KxTitleBar 的 40px 系统钮并排时比例合适）。</summary>
    protected override Size DefaultSize
    {
        get { return new Size(28, 28); }
    }

    // =====================================================================
    // 外观属性
    // =====================================================================

    /// <summary>图标（见 <see cref="KxIconGlyph"/>）。None = 不画图标，只剩壳与动效。</summary>
    public KxIconGlyph Glyph
    {
        get { return _glyph; }
        set { if (_glyph == value) return; _glyph = value; Invalidate(); }
    }

    /// <summary>点击动效，默认 None。</summary>
    public KxIconMotion ClickMotion
    {
        get { return _clickMotion; }
        set { _clickMotion = value; }
    }

    /// <summary>动效时长（毫秒），默认 600；小于 80 按 80 处理。</summary>
    public int MotionDurationMs
    {
        get { return _motionDurationMs; }
        set { _motionDurationMs = Math.Max(KxIconButtonCore.MinMotionDurationMs, value); }
    }

    /// <summary>Spin 时是否附带一道 90° 光弧（更像"刷新"）。</summary>
    public bool ShowMotionArc
    {
        get { return _showMotionArc; }
        set { _showMotionArc = value; }
    }

    /// <summary>图标边长占控件短边的比例（默认 0.75：28px 控件 → 21px 图标；24px 徽标 → 18px 图标）。</summary>
    public float GlyphRatio
    {
        get { return _glyphRatio; }
        set
        {
            float v = Math.Max(KxIconButtonCore.MinGlyphRatio, Math.Min(KxIconButtonCore.MaxGlyphRatio, value));
            if (Math.Abs(_glyphRatio - v) < 0.001f) return;
            _glyphRatio = v;
            Invalidate();
        }
    }

    /// <summary>
    /// 字体字形图标（默认 null = 用 <see cref="Glyph"/> 的矢量路径）。
    /// <para>非空时改为在图标中心绘制这个字符（例如设置按钮的 <c>"⚙"</c>），
    /// 字号/字体见 <see cref="GlyphFontSize"/> / <see cref="GlyphFontFamily"/>。
    /// 字体字形由系统 hinting 渲染，小尺寸下的齿形/笔画比手工矢量更自然——
    /// 这是宿主旧版顶栏"字体 ⚙"的观感，设置按钮按它沉淀。</para>
    /// <para>设置本属性后 <see cref="Glyph"/> 不参与绘制（两者互斥，字体优先）。</para>
    /// </summary>
    public string? GlyphText
    {
        get { return _glyphText; }
        set { if (_glyphText == value) return; _glyphText = value; Invalidate(); }
    }

    /// <summary>字体字形用的字体族（默认 <c>Segoe UI Symbol</c>：Win10+ 自带，含 ⚙ U+2699 字形）。</summary>
    public string GlyphFontFamily
    {
        get { return _glyphFontFamily; }
        set
        {
            string v = string.IsNullOrWhiteSpace(value) ? "Segoe UI Symbol" : value;
            if (_glyphFontFamily == v) return;
            _glyphFontFamily = v;
            Invalidate();
        }
    }

    /// <summary>
    /// 字体字形的字号（像素，默认 0 = 按图标边长自动换算）。
    /// <para>自动换算口径：em ≈ 边长 × 1.15，让字形墨迹高度接近边长（字体 em 含上下留白，
    /// 墨迹通常只占 0.7~0.8 em）。设置按钮用显式 15px，与宿主旧版 32px 壳 + FontSize 15 一致。</para>
    /// </summary>
    public float GlyphFontSize
    {
        get { return _glyphFontSize; }
        set
        {
            float v = Math.Max(0f, value);
            if (Math.Abs(_glyphFontSize - v) < 0.01f) return;
            _glyphFontSize = v;
            Invalidate();
        }
    }

    /// <summary>按下时整壳缩放比例（默认 0.92；1.0 = 不做按压缩放）。</summary>
    public float PressScale
    {
        get { return _pressScale; }
        set { _pressScale = Math.Max(KxIconButtonCore.MinPressScale, Math.Min(KxIconButtonCore.MaxPressScale, value)); }
    }

    /// <summary>
    /// 垫底绘制器（V1.14.5）：替代"父容器第一个不透明纯色"来铺满控件矩形。
    /// <para><b>大多数宿主不需要设它</b>：父容器若是 <see cref="KxTitleBar"/>（或任何实现了
    /// <see cref="IKxBackdropProvider"/> 的容器），<see cref="OnPaint"/> 会<b>自动</b>沿父链找到
    /// 背景提供者并画同一段背景——"放到渐变顶栏上零配置"就是这么实现的。</para>
    /// <para>【什么时候才需要显式设】父容器既不是 <see cref="IKxBackdropProvider"/>、
    /// 背景又不是纯色（例如宿主自己用 GDI 画了一张图片顶栏，且不想为此实现接口）。</para>
    /// <para>【为什么需要垫底】<see cref="OnPaint"/> 第 1 步必须先把整块矩形铺掉，否则圆边/图标
    /// 边缘的抗锯齿会混进双缓冲位图的未初始化像素（端头一圈脏色）。但"铺父容器纯色"
    /// 只对纯色背景成立：宿主把按钮放在<b>渐变/图片</b>顶栏上时，按钮矩形会变成一块
    /// 与周围不一样的色板（IrisVision V3.0.6 现场实拍"两个圆钮背后一块色差方板"）。</para>
    /// <para>【怎么用】宿主传一个绘制器，在<b>控件局部坐标系</b>里画出"本控件所在位置的
    /// 背景"；典型实现 = 把画布平移到父控件的渐变坐标系，再调父控件的渐变绘制方法
    /// （如 <c>KxTitleBar.PaintGradientSlice</c>），于是按钮矩形里是父级同一次绘制的
    /// 同一段渐变，逐像素连续。传 null（默认）= 先自动找 <see cref="IKxBackdropProvider"/>，
    /// 找不到再退回 <see cref="KxThemeTokens.ResolveOpaqueBackColor"/> 的旧行为。</para>
    /// <para>【时序】在圆壳/悬停光效/涟漪/图标<b>之前</b>调用；绘制器抛异常会被吞掉
    /// （画坏垫底不能拖垮整个按钮），并继续走自动提供者/纯色两级兜底。</para>
    /// </summary>
    public Action<Graphics, Rectangle>? PadPainter
    {
        get;
        set;
    }

    /// <summary>图标常态色；null（默认）= <see cref="KxThemeTokens"/> 的 Fore。</summary>
    public Color GlyphColor
    {
        get { return _glyphColor ?? KxThemeTokens.Get(KxToken.Fore); }
        set { _glyphColor = value; Invalidate(); }
    }

    /// <summary>悬停时的图标/柔光/描边主色；null（默认）= Token 的 Accent。</summary>
    public Color HoverGlyphColor
    {
        get { return _hoverGlyphColor ?? KxThemeTokens.Get(KxToken.Accent); }
        set { _hoverGlyphColor = value; Invalidate(); }
    }

    /// <summary>悬停柔光填充；null（默认）= <see cref="HoverGlyphColor"/> 的 14% 透明度。</summary>
    public Color GlowColor
    {
        get { return _glowColor ?? WithAlpha(HoverGlyphColor, 36); }
        set { _glowColor = value; Invalidate(); }
    }

    /// <summary>悬停描边色；null（默认）= <see cref="HoverGlyphColor"/> 的 45% 透明度。</summary>
    public Color RingColor
    {
        get { return _ringColor ?? WithAlpha(HoverGlyphColor, 115); }
        set { _ringColor = value; Invalidate(); }
    }

    /// <summary>点击涟漪/光弧颜色；null（默认）= <see cref="HoverGlyphColor"/>。</summary>
    public Color RippleColor
    {
        get { return _rippleColor ?? HoverGlyphColor; }
        set { _rippleColor = value; Invalidate(); }
    }

    /// <summary>右下角状态圆点颜色；null（默认）= Token 的 StatusOkFore（绿色）。</summary>
    public Color BadgeColor
    {
        get { return _badgeColor ?? KxThemeTokens.Get(KxToken.StatusOkFore); }
        set { _badgeColor = value; Invalidate(); }
    }

    /// <summary>是否显示右下角小圆点徽标（默认 false）。</summary>
    public bool BadgeVisible
    {
        get { return _badgeVisible; }
        set { if (_badgeVisible == value) return; _badgeVisible = value; Invalidate(); }
    }

    /// <summary>
    /// 键盘焦点是否画环（默认 <b>true</b>，键盘无障碍的标准做法）。
    /// <para><b>为什么需要关它</b>：WinForms 窗体激活时会把焦点交给第一个可选控件；若它恰好是
    /// 本按钮，用户看到的"圆圈边框"其实是焦点环，会被误认为"没点也亮着"（V1.11.1 用户实拍口径：
    /// 没点击时不要圆环，悬停/点击才显示）。宿主可对纯鼠标入口设 false，只保留悬停柔光。</para>
    /// <para>关闭后 <see cref="Focused"/> 不再参与点亮判定；<see cref="OnPaint"/> 的悬停柔光/描边
    /// 分支与鼠标交互完全不变，不影响涟漪/按压/动效。</para>
    /// </summary>
    public bool ShowFocusRing
    {
        get { return _showFocusRing; }
        set { if (_showFocusRing == value) return; _showFocusRing = value; Invalidate(); }
    }

    // ---------------------------------------------------------------------
    // 角色/等级文字（V1.10.0，默认关闭；开启后=左侧圆标 + 右侧等级文字）
    // ---------------------------------------------------------------------

    /// <summary>
    /// 是否在圆形图标右侧显示角色/等级文字（默认 <b>false</b>）。
    /// <para><b>关闭时</b>：绘制路径与 V1.9.0 完全一致（圆标居中、零像素变化），
    /// 老宿主不受影响。<b>打开时</b>：圆标按控件高度靠左摆，右侧按
    /// <see cref="RoleTone"/> 的语义色画 <see cref="RoleText"/>。</para>
    /// <para>⚠️ 打开后<b>控件宽度不会自动变</b>：请用 <see cref="MeasureRoleLayout(int)"/>
    /// 算好尺寸再赋给 <c>Size</c>——宿主通常在标题栏/工具栏里布局，控件自己改尺寸会和
    /// 容器排布打架（KxTitleBar 的 HostArea 只按子控件 Width + Margin 累计，不读 PreferredSize）。
    /// </para>
    /// </summary>
    public bool ShowRoleText
    {
        get { return _showRoleText; }
        set
        {
            if (_showRoleText == value) return;
            _showRoleText = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 角色/等级文字（如"开发者"/"管理员"/"操作员"）。null/空 = 不画文字
    /// （即使 <see cref="ShowRoleText"/> 为 true 也按关闭处理，避免画出半截布局）。
    /// </summary>
    public string? RoleText
    {
        get { return _roleText; }
        set
        {
            string? v = string.IsNullOrEmpty(value) ? null : value;
            if (string.Equals(_roleText, v, StringComparison.Ordinal)) return;
            _roleText = v;
            Invalidate();
        }
    }

    /// <summary>角色语义色档（默认 Muted 灰）；角色模式下同时作用于图标本体与等级文字。</summary>
    public KxRoleTone RoleTone
    {
        get { return _roleTone; }
        set
        {
            if (_roleTone == value) return;
            _roleTone = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 角色文字的显式颜色（null = 按 <see cref="RoleTone"/> 走 <see cref="KxThemeTokens"/>）。
    /// <para>宿主主题色与库 Token 不一致时用它对齐（例如 IrisVision 的 AppTheme.PrimaryBlue）。</para>
    /// <para>图标本体默认也跟随本属性（<see cref="RoleGlyphColor"/> 未显式赋值时）。</para>
    /// </summary>
    public Color RoleTextColor
    {
        get { return _roleTextColor ?? ResolveRoleTextColor(_roleTone); }
        set { _roleTextColor = value; Invalidate(); }
    }

    /// <summary>
    /// 角色模式下<b>圆形图标本体</b>的颜色（V1.10.0）。
    /// <para>null/未显式赋值（默认）= <b>跟随 <see cref="RoleTextColor"/></b>：图标与等级文字同色，
    /// 登录后一眼看出身份档位（开发者=橙 / 管理员=蓝 / 操作员=灰）。
    /// 用户实拍要求"这个 Icon 的颜色也要同步变化"，故默认同色。</para>
    /// <para>只在 <see cref="ShowRoleText"/> 打开且 <see cref="RoleText"/> 非空时生效——
    /// 关闭角色模式仍用 <see cref="GlyphColor"/>，老宿主零像素影响；
    /// 若宿主希望图标始终保持品牌色，显式赋本属性即可（如 <c>RoleGlyphColor = 品牌蓝</c>）。</para>
    /// </summary>
    public Color RoleGlyphColor
    {
        get { return _roleGlyphColor ?? RoleTextColor; }
        set { _roleGlyphColor = value; Invalidate(); }
    }

    /// <summary>当前是否真的处于"图标 + 角色文字"模式（开关打开且文字非空）。</summary>
    public bool HasRoleText
    {
        get { return _showRoleText && !string.IsNullOrEmpty(_roleText); }
    }

    /// <summary>
    /// 按"圆标 + 间距 + 等级文字"算出控件应有的尺寸（宿主布局用）。
    /// <para>参数 <paramref name="side"/> = 圆形图标按钮的正方形边长（= 控件高度，
    /// 例如 IrisVision 标题栏的 34px）；未开启角色文字时原样返回 <c>side×side</c>。</para>
    /// <para>返回值已含文字右侧 2px 抗锯齿余量，宿主直接赋给 <c>Size</c> 即可，
    /// 不需要再自己加间距。字体取控件当前 <see cref="Control.Font"/>，与绘制同源。</para>
    /// </summary>
    public Size MeasureRoleLayout(int side)
    {
        int h = Math.Max(KxIconButtonCore.MinRoleSide, side);
        // 宽度公式与绘制口径共用内核（V1.10.2）：没有文字时返回 h×h（正方形）。
        int width = KxIconButtonCore.MeasureRoleLayoutWidth(h, HasRoleText ? MeasureRoleTextWidth() : 0);
        return new Size(width, h);
    }

    /// <summary>
    /// 测"当前角色文字"在控件字体下的像素宽（NoPadding + 单行，与实际绘制同参数）。
    /// <para>公开出来便于宿主做"最大宽度/省略"这类排版决策；没有文字返回 0。</para>
    /// </summary>
    public int MeasureRoleTextWidth()
    {
        if (!HasRoleText) return 0;
        Size sz = TextRenderer.MeasureText(
            _roleText!,
            Font,
            new Size(10000, 0),
            TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
        return sz.Width;
    }

    /// <summary>按语义档取默认文字色（Warn=橙 / Info=蓝 / Muted=灰，全部走主题 Token）。</summary>
    private static Color ResolveRoleTextColor(KxRoleTone tone)
    {
        switch (tone)
        {
            case KxRoleTone.Warn: return KxThemeTokens.Get(KxToken.StatusWarnStrong);
            case KxRoleTone.Info: return KxThemeTokens.Get(KxToken.Accent);
            default: return KxThemeTokens.Get(KxToken.Muted);
        }
    }

    /// <summary>
    /// 是否持续播放"点击动效"作提醒（默认 false）。
    /// <para>置 true 后按 <see cref="MotionDurationMs"/> + 150ms 的节奏反复播放；
    /// 用户点击按钮本身会自动停止（点击 = 已确认收到提示）。</para>
    /// </summary>
    public bool IsNudging
    {
        get { return _isNudging; }
        set
        {
            if (_isNudging == value) return;
            _isNudging = value;
            if (value)
            {
                EnsureNudgeTimer();
                PlayClickMotion();
                _nudgeTimer!.Start();
            }
            else
            {
                _nudgeTimer?.Stop();
                ResetIconMotion();
                StopRipple();
                Invalidate();
            }
        }
    }

    // =====================================================================
    // 生命周期
    // =====================================================================

    /// <summary>句柄创建：订阅主题变化（换肤时默认取色才跟得上）。</summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!_themeHooked)
        {
            KxThemeTokens.Changed += OnThemeTokensChanged;
            _themeHooked = true;
        }
    }

    /// <summary>句柄销毁：退订主题 + 停两个定时器（绝不让 Timer 在句柄销毁后继续跑）。</summary>
    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (_themeHooked)
        {
            KxThemeTokens.Changed -= OnThemeTokensChanged;
            _themeHooked = false;
        }
        StopAllTimers();
        base.OnHandleDestroyed(e);
    }

    /// <summary>释放：停定时器（幂等）。</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            StopAllTimers();
        base.Dispose(disposing);
    }

    private void OnThemeTokensChanged(object? sender, EventArgs e)
    {
        try
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke(new Action(Invalidate)); return; }
            Invalidate();
        }
        catch { /* 控件/窗体销毁竞态 */ }
    }

    // =====================================================================
    // 绘制
    // =====================================================================

    /// <summary>
    /// 全自绘：铺父色 → 悬停柔光/描边 → 涟漪 → 图标（旋转/位移）→ 光弧 → 徽标点。
    /// <para>自绘异常一律吞掉：按钮画坏也不能拖垮宿主窗体。</para>
    /// </summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            Graphics g = e.Graphics;

            // ---- 1. 垫底（防 AA 边界混入未初始化位图 → 圆边脏色）----
            // 【V1.14.5 三级优先级，从最具体到最兜底】
            //   ① PadPainter：宿主显式指定的绘制器（最灵活，能画图片/任意背景）；
            //   ② IKxBackdropProvider：沿父链自动找到的容器（如 KxTitleBar）——
            //      这就是"放在渐变标题栏上零配置"的实现：宿主不再需要接 ①；
            //   ③ 父链第一个不透明纯色：纯色窗体/面板的老行为，零改动兼容。
            // 三级都失败才什么都不画（OnPaintBackground 是空实现，那块就是 DIB 初值）。
            // 【注意】parentBg 无论走哪条分支都要算出来：第 7 步状态圆点的"外环"用它做
            // 与底色的隔离（否则绿点/红点在渐变上边缘发脏），那条路径不属于"垫底"。
            Color parentBg = KxThemeTokens.ResolveOpaqueBackColor(Parent, BackColor);
            if (parentBg.A == 0) parentBg = BackColor;
            if (parentBg.A == 0) parentBg = KxThemeTokens.Get(KxToken.PanelBg);

            bool padHandled = false;
            if (PadPainter != null)
            {
                try { PadPainter(g, ClientRectangle); padHandled = true; }
                catch { /* 宿主绘制器异常不能拖垮按钮绘制：继续走下面两级兜底 */ }
            }
            if (!padHandled)
            {
                // 自动垫底：容器背景是渐变/图片时，由容器用**它自己那份绘制算法**
                // 重画本控件矩形，保证与左右两侧逐像素连续（坐标系契约见接口文件头）。
                IKxBackdropProvider? provider = KxBackdrop.FindProvider(this);
                if (provider != null)
                {
                    try { provider.PaintBackdropBehind(g, this); padHandled = true; }
                    catch { /* 背景提供者画坏 → 退回纯色，不能让按钮整块变黑 */ }
                }
            }
            if (!padHandled && parentBg.A > 0)
            {
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.None;
                using (SolidBrush bg = new SolidBrush(parentBg))
                    g.FillRectangle(bg, ClientRectangle);
                g.SmoothingMode = old;
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            // 圆直径留 1px 抗锯齿余量，保证描边不被控件边界切掉一半。
            // 【V1.10.0】角色模式：圆壳改成"按控件高度算、靠左摆"，右侧留给等级文字；
            // 普通模式与 V1.9.0 逐像素一致（圆取短边、居中）。
            bool roleMode = HasRoleText;
            float d = Math.Min(ClientSize.Width, ClientSize.Height) - 2f;
            if (d <= 6f) return;

            float r = d / 2f;
            // 角色模式圆壳靠左摆（1px 余量 + 半径），普通模式仍在控件正中——口径见内核。
            float cx = roleMode ? KxIconButtonCore.RoleShellCenterX(r) : ClientSize.Width / 2f;
            float cy = ClientSize.Height / 2f;

            // ---- 2. 整壳按压缩放（以圆心为基准）----
            GraphicsState shellState = g.Save();
            if (Math.Abs(_shellScale - 1f) > 0.001f)
            {
                g.TranslateTransform(cx, cy);
                g.ScaleTransform(_shellScale, _shellScale);
                g.TranslateTransform(-cx, -cy);
            }

            // ---- 3. 悬停柔光圆 + 描边（焦点态用更明显的环，工控现场也常用键盘）----
            //     V1.11.1：焦点环可由 ShowFocusRing 关闭（纯鼠标入口，默认态不亮环）；
            //     悬停路径不受影响——关掉后只要鼠标移上来，柔光环照常出现。
            if (Enabled && (_hovered || (Focused && _showFocusRing)))
            {
                bool focusOnly = Focused && !_hovered && _showFocusRing;
                using (SolidBrush glow = new SolidBrush(focusOnly
                    ? WithAlpha(HoverGlyphColor, 20)
                    : GlowColor))
                {
                    g.FillEllipse(glow, cx - r, cy - r, d, d);
                }
                using (Pen ring = new Pen(focusOnly
                    ? WithAlpha(HoverGlyphColor, 150)
                    : RingColor, focusOnly ? 1.4f : 1f))
                {
                    g.DrawEllipse(ring, cx - r, cy - r, d, d);
                }
            }

            // ---- 4. 点击涟漪：细环从 0.55r 扩散到 r，同时淡出 ----
            if (_rippleProgress >= 0f)
            {
                float t = Math.Min(1f, _rippleProgress);
                float rr = r * KxIconButtonCore.RippleRadiusFactor(t);
                int alpha = KxIconButtonCore.RippleAlpha(t);
                if (alpha > 0 && rr > 1f)
                {
                    using (Pen ring = new Pen(WithAlpha(RippleColor, alpha), KxIconButtonCore.RipplePenWidth))
                        g.DrawEllipse(ring, cx - rr, cy - rr, rr * 2f, rr * 2f);
                }
            }

            // ---- 5. 图标（旋转中心 = 圆心；Nod 的纵向位移只作用一次）----
            // 角色模式：图标本体跟随角色色（RoleGlyphColor 默认 = RoleTextColor），
            // 与右侧等级文字同色（V1.10.0 用户实拍要求"Icon 颜色也要同步变化"）；
            // 关闭角色模式仍用 GlyphColor，与 V1.9.0 零像素差异。
            Color baseInk = roleMode ? RoleGlyphColor : GlyphColor;
            Color ink = Enabled ? baseInk : WithAlpha(baseInk, 70);
            DrawGlyph(g, cx, cy, ink);

            // ---- 6. Spin 光弧：一道 90° 弧绕圆心扫过并淡出 ----
            if (_arcProgress >= 0f)
            {
                float t = Math.Min(1f, _arcProgress);
                int alpha = KxIconButtonCore.ArcAlphaAt(t);
                if (alpha > 0)
                {
                    float arcR = r - KxIconButtonCore.ArcInset;
                    if (arcR > 1f)
                    {
                        GraphicsState arcState = g.Save();
                        g.TranslateTransform(cx, cy);
                        g.RotateTransform(_arcAngle);
                        g.TranslateTransform(-cx, -cy);
                        using (Pen arcPen = new Pen(WithAlpha(RippleColor, alpha), KxIconButtonCore.ArcPenWidth))
                        {
                            arcPen.StartCap = LineCap.Round;
                            arcPen.EndCap = LineCap.Round;
                            g.DrawArc(arcPen, cx - arcR, cy - arcR, arcR * 2f, arcR * 2f,
                                KxIconButtonCore.ArcStartAngleDegrees, KxIconButtonCore.ArcSweepDegrees);
                        }
                        g.Restore(arcState);
                    }
                }
            }

            // ---- 7. 右下角状态圆点（已登录等状态标记，8px 视觉重量）----
            if (_badgeVisible && d >= 20f)
            {
                float bd = Math.Max(6f, d * 0.26f);
                float bx = cx + r * 0.62f - bd / 2f;
                float by = cy + r * 0.62f - bd / 2f;
                using (SolidBrush ring = new SolidBrush(parentBg))
                    g.FillEllipse(ring, bx - 1f, by - 1f, bd + 2f, bd + 2f);
                using (SolidBrush badge = new SolidBrush(BadgeColor))
                    g.FillEllipse(badge, bx, by, bd, bd);
            }

            g.Restore(shellState);

            // ---- 8. 角色/等级文字（V1.10.0）----
            // 故意画在 shellState 之外：按下时圆标/图标会缩，文字保持稳定可读
            // （用户视线落在"开发者"这几个字上，跟着一起缩反而像抖动）。
            // 用 TextRenderer（GDI）而非 Graphics.DrawString：小字号下更清晰，
            // 且与 MeasureRoleTextWidth 的测量参数完全同源（NoPadding + SingleLine）。
            if (roleMode)
            {
                float textLeft = KxIconButtonCore.RoleTextLeft(cx, r);
                int textWidth = ClientSize.Width - (int)Math.Round(textLeft) - KxIconButtonCore.RoleTextRightPad;
                if (textWidth > 2)
                {
                    Rectangle textRect = new Rectangle(
                        (int)Math.Round(textLeft), 0, textWidth, ClientSize.Height);
                    Color textColor = Enabled ? RoleTextColor : WithAlpha(RoleTextColor, 80);
                    TextRenderer.DrawText(
                        g,
                        _roleText!,
                        Font,
                        textRect,
                        textColor,
                        TextFormatFlags.NoPadding
                        | TextFormatFlags.SingleLine
                        | TextFormatFlags.VerticalCenter
                        | TextFormatFlags.Left
                        | TextFormatFlags.EndEllipsis
                        | TextFormatFlags.NoPrefix);
                }
            }
        }
        catch
        {
            // 自绘异常不冒泡：按钮坏掉也不能让宿主窗体崩。
        }
    }

    /// <summary>
    /// 画图标本体：字体字形优先（<see cref="GlyphText"/>），否则把 24 网格路径等比缩放到
    /// 控件内方框；两者都按 <see cref="_iconAngle"/> 旋转、按 <see cref="_iconOffsetY"/> 位移。
    /// 描边宽度随尺寸换算（小图标也不会糊成实心）。
    /// </summary>
    private void DrawGlyph(Graphics g, float cx, float cy, Color ink)
    {
        if (_glyph == KxIconGlyph.None && string.IsNullOrEmpty(_glyphText)) return;

        float side = Math.Max(KxIconButtonCore.MinGlyphSidePx, Math.Min(ClientSize.Width, ClientSize.Height) * _glyphRatio);
        RectangleF box = new RectangleF(cx - side / 2f, cy - side / 2f, side, side);

        GraphicsState state = g.Save();
        if (Math.Abs(_iconOffsetY) > 0.01f)
            g.TranslateTransform(0f, _iconOffsetY);
        if (Math.Abs(_iconAngle) > 0.01f)
        {
            g.TranslateTransform(cx, cy);
            g.RotateTransform(_iconAngle);
            g.TranslateTransform(-cx, -cy);
        }

        if (!string.IsNullOrEmpty(_glyphText))
        {
            DrawTextGlyph(g, box, ink);
        }
        else
        {
            using (GraphicsPath path = KxIconPaths.CreateScaled(_glyph, box))
            using (Pen pen = new Pen(ink, KxIconPaths.StrokeWidthFor(side)))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                pen.LineJoin = LineJoin.Round;
                g.DrawPath(pen, path);
            }
        }
        g.Restore(state);
    }

    /// <summary>
    /// 在图标方框内居中绘制字体字形（如设置按钮的 ⚙）。
    /// <para><b>为什么用 <see cref="GraphicsPath.AddString(string, FontFamily, int, float, PointF, StringFormat)"/>
    /// 而不是 <see cref="Graphics.DrawString(string, Font, Brush, RectangleF, StringFormat)"/></b>：
    /// GDI+ 的 DrawString 在 <b>非恒等世界变换下不绘制</b>（GDI 文本输出不支持变换；实测
    /// 旋转 30°/45°/90°/180° 时字形整枚消失，0°/360° 正常）。图标动效正是绕中心旋转，
    /// 必须先把字形转成矢量轮廓（AddString），再 FillPath——轮廓填充天然支持变换，
    /// 旋转平滑且没有 ClearType 子像素彩边。</para>
    /// <para>居中：AddString 只接受原点，先生成轮廓再量 <see cref="GraphicsPath.GetBounds"/>
    /// 墨迹包围盒，平移到方框中心（字体 em 含上下留白，不能直接按 em 对齐）。</para>
    /// <para>字号：<see cref="GlyphFontSize"/> &gt; 0 时用它（像素），否则按边长自动换算
    /// （em ≈ 边长 × 1.15，墨迹通常只占 0.7~0.8 em）。</para>
    /// </summary>
    private void DrawTextGlyph(Graphics g, RectangleF box, Color ink)
    {
        string? text = _glyphText;
        if (string.IsNullOrEmpty(text)) return;

        float em = _glyphFontSize > 0f ? _glyphFontSize : box.Height * 1.15f;

        FontFamily family;
        try
        {
            family = new FontFamily(_glyphFontFamily);
        }
        catch (ArgumentException)
        {
            // 宿主写了本机不存在的字体：退回系统无衬线，至少字形还在（不会整枚消失）。
            family = FontFamily.GenericSansSerif;
        }

        using (family)
        using (GraphicsPath path = new GraphicsPath())
        using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
        using (SolidBrush brush = new SolidBrush(ink))
        {
            path.AddString(text, family, (int)FontStyle.Regular, em, PointF.Empty, format);

            // 按墨迹包围盒居中（不是按 em 行高）：字体上下留白不对称，
            // 按行高居中会让字形看起来偏上/偏下。
            RectangleF bounds = path.GetBounds();
            using (Matrix matrix = new Matrix())
            {
                matrix.Translate(
                    box.X + (box.Width - bounds.Width) / 2f - bounds.Left,
                    box.Y + (box.Height - bounds.Height) / 2f - bounds.Top);
                path.Transform(matrix);
            }

            g.FillPath(brush, path);
        }
    }

    /// <summary>OnPaintBackground 置空：背景统一在 OnPaint 开头铺（Button 的 WndProc 走不到这里）。</summary>
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // 有意留空：铺底逻辑见 OnPaint 第 1 步（与 KxPillButton V1.8.7 同口径）。
    }

    // =====================================================================
    // 鼠标 / 键盘交互
    // =====================================================================

    /// <summary>鼠标进入：悬停柔光 + 悬停预转（图标颜色在 OnPaint 里按 _hovered 取）。</summary>
    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (_hovered) return;
        _hovered = true;
        BeginHoverSpin(HoverSpinDegrees);
        Invalidate();
    }

    /// <summary>鼠标离开：清悬停并转回 0°；若正在按下（拖出按钮），同样走回弹复位。</summary>
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        BeginHoverSpin(0f);
        if (_pressed) BeginRelease();
        Invalidate();
    }

    /// <summary>
    /// 启动一段悬停预转：把图标从当前角度在 HoverSpinDurationMs 内缓动到 target。
    /// 用与点击动效同一套动画时钟（EnsureAnimTimer + OnAnimTick），不另起线程/定时器。
    /// </summary>
    private void BeginHoverSpin(float target)
    {
        if (HoverSpinDegrees <= 0f && target > 0f) return;   // 未启用该功能的实例不受影响
        // 点击转圈期间不插队：让 360° 完整走完（中途被打断会显得"卡一下"），
        // 结束时 ResetIconMotion 会按 _hovered 把角度落到正确齿位。
        if (_motionStart >= 0) return;
        if (Math.Abs(_iconAngle - target) < 0.01f) { _hoverSpinStart = -1; return; }
        _hoverSpinFrom = _iconAngle;
        _hoverSpinTarget = target;
        _hoverSpinStart = s_clock.ElapsedMilliseconds;
        EnsureAnimTimer().Start();
    }

    /// <summary>悬停预转的目标角度（BeginHoverSpin 的落点）。</summary>
    private float _hoverSpinTarget;

    /// <summary>按下：整壳立即缩到 PressScale（不给过渡，按下去要"跟手"）。</summary>
    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        base.OnMouseDown(mevent);
        if (!Enabled || mevent.Button != MouseButtons.Left) return;
        _pressed = true;
        _releaseStart = -1;
        _shellScale = PressScale;
        Invalidate();
    }

    /// <summary>松开：启动 130ms 回弹（缓出），与按下时的瞬时收缩形成"弹性"对比。</summary>
    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        base.OnMouseUp(mevent);
        if (_pressed) BeginRelease();
    }

    private void BeginRelease()
    {
        _pressed = false;
        _releaseFrom = _shellScale;
        _releaseStart = s_clock.ElapsedMilliseconds;
        EnsureAnimTimer().Start();
        Invalidate();
    }

    /// <summary>
    /// 点击：先播语义动效与涟漪，再交给基类触发 Click 事件。
    /// <para>顺序不能反：先动画后命令，即使命令同步切页面，用户也已经看到这一下反馈
    /// （WPF 版同口径）。</para>
    /// </summary>
    protected override void OnClick(EventArgs e)
    {
        if (IsNudging) IsNudging = false;   // 用户点了 = 已确认收到提醒
        PlayClickMotion();
        base.OnClick(e);
    }

    /// <summary>禁用状态变化：停掉所有动画并复位（禁用按钮不应还在转）。</summary>
    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled)
        {
            // 先清悬停态再复位：ResetIconMotion 会按 _hovered 决定落点（禁用时应归 0）。
            _hovered = false;
            ResetIconMotion();
            StopRipple();
            _pressed = false;
            _shellScale = 1f;
            _releaseStart = -1;
            StopAllTimers();
        }
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    // =====================================================================
    // 动效引擎
    // =====================================================================

    /// <summary>播放一次点击动效（涟漪 + 当前 ClickMotion + 可选光弧）。</summary>
    private void PlayClickMotion()
    {
        StopRipple();   // 连续点击时重新从 0 扩散，每一下都有反馈
        _rippleStart = s_clock.ElapsedMilliseconds;

        // 点击转圈的起点/终点：从当前实时角出发，走满一圈后落到"齿位"
        // （鼠标悬停=HoverSpinDegrees 45°，否则 0°）。
        // 为什么终点是 base+360 而不是固定 360：悬停过渡可能只走到一半就点击，
        // 从实时角续转到 base+360 既保证至少一整圈，落点又正好是齿位
        // （8 齿 45° 对称，视觉与 0° 等价），ResetIconMotion 归位时不会跳。
        float baseAngle = _hovered ? HoverSpinDegrees : 0f;
        _motionFrom = _iconAngle;
        _motionTo = baseAngle + 360f;
        _hoverSpinStart = -1;   // 悬停通道让位，避免和点击转圈抢同一个角度

        _runningMotion = _clickMotion;
        _motionStart = s_clock.ElapsedMilliseconds;
        if (_clickMotion == KxIconMotion.Spin && _showMotionArc)
        {
            _arcStart = s_clock.ElapsedMilliseconds;
            _arcAngle = 0f;
            _arcProgress = 0f;
        }

        EnsureAnimTimer().Start();
        Invalidate();
    }

    /// <summary>动画定时器滴答：按 elapsed/duration 推进三条通道（动效/涟漪/回弹）。</summary>
    private void OnAnimTick(object? sender, EventArgs e)
    {
        long now = s_clock.ElapsedMilliseconds;
        bool active = false;

        // ---- 语义动效 ----
        if (_runningMotion != KxIconMotion.None && _motionStart >= 0)
        {
            double t = (now - _motionStart) / (double)Math.Max(KxIconButtonCore.MinMotionDurationMs, _motionDurationMs);
            if (t >= 1.0) ResetIconMotion();
            else { ApplyMotion(_runningMotion, (float)t); active = true; }
        }

        // ---- 悬停预转 ----
        // 与点击动效共用 _iconAngle：点击动效播放期间（_motionStart >= 0）让位，
        // 点击结束后从复位角 0 重新向悬停目标走（OnAnimTick 下一拍自然续上）。
        if (_hoverSpinStart >= 0 && _motionStart < 0)
        {
            double t = (now - _hoverSpinStart) / (double)KxIconButtonCore.HoverSpinDurationMs;
            if (t >= 1.0)
            {
                _iconAngle = _hoverSpinTarget;
                _hoverSpinStart = -1;
            }
            else
            {
                _iconAngle = _hoverSpinFrom +
                    (_hoverSpinTarget - _hoverSpinFrom) * KxIconButtonCore.EaseInOutQuad((float)t);
                active = true;
            }
        }

        // ---- 涟漪 ----
        if (_rippleStart >= 0)
        {
            double t = (now - _rippleStart) / (double)RippleMs;
            if (t >= 1.0) StopRipple();
            else { _rippleProgress = (float)t; active = true; }
        }

        // ---- 光弧 ----
        if (_arcStart >= 0)
        {
            double t = (now - _arcStart) / (double)Math.Max(80, _motionDurationMs * KxIconButtonCore.ArcDurationFactor);
            if (t >= 1.0) { _arcStart = -1; _arcProgress = -1f; }
            else
            {
                _arcProgress = (float)t;
                _arcAngle = KxIconButtonCore.ArcAngleAt((float)t);
                active = true;
            }
        }

        // ---- 松手回弹 ----
        if (_releaseStart >= 0)
        {
            double t = (now - _releaseStart) / (double)PressReleaseMs;
            if (t >= 1.0) { _shellScale = 1f; _releaseStart = -1; }
            else
            {
                _shellScale = _releaseFrom + (1f - _releaseFrom) * KxIconButtonCore.EaseOutCubic((float)t);
                active = true;
            }
        }

        if (!active) StopAnimTimer();
        Invalidate();
    }

    /// <summary>
    /// 把归一化进度 t 映射成当前动效的几何量。
    /// <para>V1.10.2：Wobble/Nod 的关键帧表在 <see cref="KxIconButtonCore"/>（与 WPF 版共用），
    /// 本方法只负责"把内核算出的角度/位移塞进字段"。</para>
    /// </summary>
    private void ApplyMotion(KxIconMotion motion, float t)
    {
        switch (motion)
        {
            case KxIconMotion.Spin:
                // 从点击瞬间的实时角转到"落点齿位 + 360"：起点连续、终点在齿位。
                _iconAngle = _motionFrom + (_motionTo - _motionFrom) * KxIconButtonCore.EaseInOutQuad(t);
                break;
            case KxIconMotion.Flip:
                _iconAngle = KxIconButtonCore.FlipDegrees * KxIconButtonCore.EaseInOutQuad(t);
                break;
            case KxIconMotion.Wobble:
                // 关键帧 -14° → 12° → -7° → 0（表在内核）。
                _iconAngle = KxIconButtonCore.WobbleAngleAt(t);
                break;
            case KxIconMotion.Nod:
                // 关键帧 0 → 2.2px → -0.4px → 0（垂直轻点，不左右摇摆；表在内核）。
                _iconOffsetY = KxIconButtonCore.NodOffsetAt(t);
                break;
        }
    }

    /// <summary>
    /// 复位图标几何：旋转角落到"齿位"（悬停=HoverSpinDegrees，否则 0°），位移归零。
    /// <para><b>为什么落点不是写死 0°</b>：齿轮 8 齿、45° 对称，0°/45°/90°… 视觉完全等价。
    /// 点击转圈结束时若一律归 0，而鼠标还停在按钮上（悬停预转本应是 45°），
    /// 下一次移开鼠标又会从 0 补一个齿距（多一次可见转动）；按 _hovered 归位后，
    /// 悬停/点击两条通道共用同一角度基准，动作永远连续。
    /// 普通按钮 HoverSpinDegrees=0，行为与旧版完全一致。</para>
    /// </summary>
    private void ResetIconMotion()
    {
        _iconAngle = _hovered ? HoverSpinDegrees : 0f;
        _iconOffsetY = 0f;
        _runningMotion = KxIconMotion.None;
        _motionStart = -1;
        _hoverSpinStart = -1;   // 点击接管期间挂起的悬停过渡作废（落点已按 _hovered 归位）
    }

    /// <summary>停止涟漪。</summary>
    private void StopRipple()
    {
        _rippleStart = -1;
        _rippleProgress = -1f;
    }

    // V1.10.2：原地的 Piecewise / EaseOutCubic / EaseInOutQuad 三个私有实现已删除，
    // 统一改调 Shared/KxIconButtonCore.cs 里的同名纯函数（与 WPF 版共用同一套曲线）。
    // 不要在控件里再写一份——那正是"两栈手感慢慢走偏"的成因。

    // =====================================================================
    // 定时器管理
    // =====================================================================

    private WinFormsTimer EnsureAnimTimer()
    {
        if (_animTimer == null)
        {
            _animTimer = new WinFormsTimer { Interval = AnimIntervalMs };
            _animTimer.Tick += OnAnimTick;
        }
        return _animTimer;
    }

    private void StopAnimTimer()
    {
        try { _animTimer?.Stop(); } catch { }
    }

    private void EnsureNudgeTimer()
    {
        if (_nudgeTimer == null)
        {
            _nudgeTimer = new WinFormsTimer();
            _nudgeTimer.Tick += (s, e) => PlayClickMotion();
        }
        // 间隔 = 动效时长 + 150ms 留白：上一轮刚收尾、下一轮才起步，节奏清楚。
        _nudgeTimer.Interval = Math.Max(200, _motionDurationMs + 150);
    }

    private void StopAllTimers()
    {
        try { _animTimer?.Stop(); } catch { }
        try { _nudgeTimer?.Stop(); } catch { }
        if (_animTimer != null)
        {
            _animTimer.Tick -= OnAnimTick;
            _animTimer.Dispose();
            _animTimer = null;
        }
        if (_nudgeTimer != null)
        {
            _nudgeTimer.Dispose();
            _nudgeTimer = null;
        }
        _isNudging = false;
        ResetIconMotion();
        StopRipple();
        _arcStart = -1;
        _arcProgress = -1f;
        _releaseStart = -1;
    }

    // =====================================================================
    // 小工具
    // =====================================================================

    /// <summary>给颜色套一个透明度（0~255），保留 RGB。</summary>
    private static Color WithAlpha(Color c, int alpha)
    {
        if (alpha < 0) alpha = 0;
        if (alpha > 255) alpha = 255;
        return Color.FromArgb(alpha, c.R, c.G, c.B);
    }
}
