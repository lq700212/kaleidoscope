// =========================================================================
// KxTitleBar：通用标题栏控件（V1.9.0 新增）
//
// 做什么
//   把"弹窗标题栏"从各工程各窗体的手写 Paint / 手摆 Button 中抽出来，做成
//   一枚**可独立放进任何 Form 的标题栏控件**。它负责画：
//     · 0° 水平品牌渐变（Accent → Accent2，深浅主题自动取 Token）
//     · 左侧图标（15 种 GDI+ 矢量字形 / 自定义图片 / 白色圆角小方块）
//     · 主标题 + 可选副标题（72% 白小字，语义同 mockup .dlg-title .sub）
//     · 右侧系统按钮（最小化 / 最大化-还原 / 关闭，自绘 + 悬停高亮）
//     · 可选底部 1px 半透明白分隔线
//   并接管标题区拖窗、双击最大化、DPI 缩放、换肤实时刷新。
//
// 布局（96DPI 基准：坐标/尺寸类数字乘 DpiScale；字体用「点」单位不乘）
//   ┌──────────────────────────────────────────────────────────────────┐
//   │ [▣] 标题文字   副标题文字                         ─    □    ×   │
//   └──────────────────────────────────────────────────────────────────┘
//   14        18×18 胶囊      标题右侧留 12px 放副标题      系统钮各 40 宽
//
// 字体与 DPI 的关系（易踩）
//   Font 的默认单位是 Point（1/72 英寸，物理单位），GDI 渲染时自动按系统
//   DPI 折算像素。所以 12pt 字体在 150% 屏上已经是 12pt×150% 的像素高；
//   代码里**只能**对坐标/矩形乘 DpiScale，绝不能再乘字体大小（否则双重放大）。
//
// 为什么渐变必须是 0°（水平）
//   LinearGradientBrush 的"角度"是渐变轴方向，45° 时渐变轴长度 = (宽+高)/√2，
//   而水平方向能看到的颜色变化长度只有 (宽+高)/2 ≈ 半宽。窗宽 1920 时，
//   x≈950 就到底色，右半截变成一整块纯色，用户看到的就是"渐变到中间突然
//   断层"。CSS 的 linear-gradient(90deg) 对应 GDI+ 的 0°，横向铺满才是正确
//   映射。竖直渐变（90°）留给极少数竖排场景，默认 0°。
//
// 两种典型用法
//   ① 完整标题栏（自带系统钮、拖窗）：
//        var bar = new KxTitleBar {
//            Dock = DockStyle.Top,
//            AutoHeight = true,
//            ShowSystemButtons = true,
//            ShowCloseButton = true,
//            Title = "通讯配置",
//            Glyph = KxTitleGlyphKind.Swap,
//            Subtitle = "PLC / TCP / 相机",
//        };
//        form.Controls.Add(bar);
//        bar.SendToBack();          // Dock=Top 要让 Fill 的主内容自动让位
//
//   ② 只画背景与文字（右侧系统钮由宿主窗体自己画，例如 SunnyUI 的标题栏）：
//        var bar = new KxTitleBar {
//            ShowSystemButtons = false,
//            Enabled = false,       // 不拦鼠标，点击穿透给宿主标题栏
//            AutoTitleFromForm = true,
//            AutoParseFormTag = true,  // 解析 Form.Tag 的 "TitleXxxIcon|副标题"
//        };
//        form.Controls.Add(bar);
//        bar.SetBounds(0, 0, width, titleHeight);
//
// 换肤与生命周期
//   · 颜色全部实时读 KxThemeTokens，控件在 Handle 创建时订阅 Changed、
//     销毁时退订（不在构造函数里订阅静态事件，避免实例被事件表钉住泄漏）。
//   · 默认字体由控件自己创建并释放；外部赋 TitleFont/SubtitleFont 时控件
//     只借用引用，不负责 Dispose（调用方自己管生命周期）。
//
// 线程：只能在 UI 线程创建与操作（WinForms 通用约束）。
// =========================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 标题栏渐变的每帧解析委托：宿主可在这里接"跟随窗体状态变化"的颜色
/// （例如 HJVision 的 MessageBox 成功/失败/警告/询问四色覆盖）。
/// <para>控件优先调用它；为 null 时退回 <see cref="KxTitleBar.GradientFrom"/> /
/// <see cref="KxTitleBar.GradientTo"/>，再退回 <see cref="KxThemeTokens"/>。</para>
/// </summary>
/// <param name="from">渐变起点色（左）。</param>
/// <param name="to">渐变终点色（右）。</param>
public delegate void KxTitleGradientResolver(out Color from, out Color to);

/// <summary>
/// 通用标题栏控件（V1.9.0）：0° 品牌渐变 + 图标 + 主/副标题 + 可选系统钮。
/// <para>文件头有完整布局图、设计取舍与两种典型用法，先读那里再看成员。</para>
/// <para>默认不显示系统按钮（<see cref="ShowSystemButtons"/>=false），
/// 因为最常见的接入场景是"盖在宿主标题栏上只画背景文字"。完整标题栏
/// 场景显式打开 <see cref="ShowSystemButtons"/>。</para>
/// </summary>
public sealed class KxTitleBar : Control, IKxBackdropProvider
{
    // ================= Win32（拖窗） =================

    [DllImport("user32.dll", EntryPoint = "ReleaseCapture")]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", EntryPoint = "SendMessage")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    private const int WM_NCLBUTTONDOWN = 0xA1;
    private const int HTCAPTION = 0x02;

    // ================= 布局常量（逻辑像素，96DPI 基准） =================

    /// <summary>图标胶囊标准边长（与 <see cref="KxTitleGlyph.BadgeSize"/> 一致）。</summary>
    public const int GlyphBadgeSize = KxTitleGlyph.BadgeSize;

    /// <summary>系统按钮标准宽度（逻辑像素）。</summary>
    public const int DefaultSystemButtonWidth = 40;

    /// <summary>标题栏标准高度（逻辑像素，供 <see cref="AutoHeight"/> 使用）。</summary>
    public const int DefaultBarHeight = 44;

    // ================= 文字内容 =================

    private string? _title;                    // null = 跟随宿主 Form.Text
    private string _subtitle = "";
    private KxTitleGlyphKind _glyph = KxTitleGlyphKind.None;
    private Image? _glyphImage;
    private bool _showGlyphBadge = true;
    private bool _showLeadingMarker;
    private bool _autoTitleFromForm = true;
    private bool _autoParseFormTag;

    // ================= 渐变 =================

    private Color? _gradientFrom;
    private Color? _gradientTo;
    private float _gradientAngle;
    private KxTitleGradientResolver? _gradientResolver;

    // ================= 系统按钮 =================

    private bool _showSystemButtons;
    private bool _showMinimizeButton;
    private bool _showMaximizeButton = true;
    private bool _showCloseButton = true;
    private int _systemButtonWidth = DefaultSystemButtonWidth;
    private int _hotButton = -1;               // -1=无，0=最小化，1=最大化，2=关闭

    // ================= V1.9.0：宿主控件区 / 钮墨色 / 最大化策略 =================
    // 【为什么是这三块】IrisVision V2.18.64 把主窗体改成无边框自绘标题栏后提出：
    //   ① 标题栏右侧要能塞宿主自己的图标按钮（登录/设置），且排在系统三钮左侧；
    //   ② 浅色标题栏上白色系统钮墨"看不见"，必须允许宿主给深色墨；
    //   ③ 无边框主窗体的"最大化"不能用 WindowState（会盖任务栏），
    //      必须由宿主用 Bounds=工作区接管，控件只负责转发点击。
    // 三者都做成"可选"：不配 = 与 V1.8.8 行为逐像素一致（弹窗标题栏零影响）。

    /// <summary>宿主自定义控件容器（右对齐，紧贴系统钮左侧）。懒创建。</summary>
    private FlowLayoutPanel? _hostArea;

    /// <summary>系统钮墨色；null = 原口径（235,255,255,255 近白，适配深色渐变标题栏）。</summary>
    private Color? _sysForeColor;

    /// <summary>最小化/最大化钮悬停底色；null = 原口径（白色 30% 透明）。</summary>
    private Color? _sysHoverColor;

    /// <summary>关闭钮悬停底色；null = <see cref="KxToken.CloseHover"/>。</summary>
    private Color? _sysCloseHoverColor;

    /// <summary>最大化/还原的宿主策略；返回 true 表示宿主已处理（不再走 WindowState）。</summary>
    private Func<Form, bool>? _maximizeToggle;

    /// <summary>宿主当前的"已最大化"状态（无边框窗口不在 WindowState 里体现）；null = 读 WindowState。</summary>
    private Func<bool>? _isMaximizedProvider;

    /// <summary>宿主控件区布局防重入（改子控件 Bounds 会再触发 OnLayout）。</summary>
    private bool _layingOutHost;

    // ================= 交互 =================

    private bool _allowDragMove = true;
    private bool _allowDoubleClickMaximize = true;

    /// <summary>
    /// 拖窗待定（V1.10.0，修"双击标题栏不能最大化/还原"）。
    /// <para><b>为什么需要它</b>：旧实现一按下就 <c>SendMessage(WM_NCLBUTTONDOWN, HTCAPTION)</c>
    /// 把鼠标交给系统拖拽循环，系统立刻接管第一下点击 —— WinForms 拿不到完整的
    /// "按下→松开"对，第二下自然也就凑不成 <see cref="Control.DoubleClick"/>，
    /// 双击标题栏完全没有反应。现在改成：按下只记起点，鼠标移动超过系统拖拽阈值
    /// 才真正进入拖窗循环；没移动就松开 = 一次正常单击，双击判定不受影响。</para>
    /// </summary>
    private bool _dragPending;

    /// <summary>拖窗起点（<b>屏幕坐标</b>：窗口自身移动时客户区坐标会变，屏幕坐标才稳定）。</summary>
    private Point _dragStartScreen;

    // ================= 绘制外观 =================

    private int _leftInset = 14;
    private int _rightInset = 14;
    private bool _showBottomDivider;
    private Color? _titleColor;
    private Color? _subtitleColor;
    private Color? _dividerColor;
    private Color? _markerColor;
    private Font? _titleFont;
    private Font? _subtitleFont;

    // ================= 尺寸与 DPI =================

    private int _barHeight = DefaultBarHeight;
    private bool _autoHeight;
    private float _scaleOverride;              // 0 = 自动取 DeviceDpi
    private float _autoScale = 1f;

    // ================= 生命周期缓存 =================

    private Font? _defaultTitleFont;
    private Font? _defaultSubtitleFont;
    private Form? _hostForm;
    private bool _themeHooked;

    /// <summary>
    /// 构造：开启全自绘 + 双缓冲 + 尺寸变化重绘。
    /// <para>不订阅任何静态事件（见文件头"换肤与生命周期"）。</para>
    /// </summary>
    public KxTitleBar()
    {
        SetStyle(ControlStyles.UserPaint
            | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw, true);
        // 标题栏不是输入控件：不接收焦点，Tab 键跳过。
        SetStyle(ControlStyles.Selectable, false);
        TabStop = false;
        Cursor = Cursors.Default;
        AccessibleRole = AccessibleRole.TitleBar;
        // BackColor 只服务于"子控件 Transparent 模拟父背景"这一用途；
        // 控件本体在 OnPaint 里全量覆盖，不依赖它。
        BackColor = KxThemeTokens.Get(KxToken.TitleGradTo);
    }

    /// <summary>
    /// 设计期默认尺寸（拖进设计器时的初始大小）。<see cref="Control.DefaultSize"/>
    /// 是只读虚属性，只能 override 不能赋值。
    /// </summary>
    protected override Size DefaultSize
    {
        get { return new Size(400, DefaultBarHeight); }
    }

    // =====================================================================
    // 文字内容
    // =====================================================================

    /// <summary>
    /// 主标题。null（默认）= 实时跟随宿主窗体的 <see cref="Form.Text"/>，
    /// 窗体改名时自动重绘；设为固定字符串后不再跟随。
    /// </summary>
    public string? Title
    {
        get { return _title; }
        set
        {
            if (_title == value) return;
            _title = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 副标题（主标题右侧 12px，72% 白小字）。空串 = 不显示。
    /// <para>开启 <see cref="AutoParseFormTag"/> 时会被窗体 Tag 中的
    /// "|副标题"覆盖（Tag 优先，用于 HJVision 的既有语义）。</para>
    /// </summary>
    public string Subtitle
    {
        get { return _subtitle; }
        set
        {
            value ??= "";
            if (_subtitle == value) return;
            _subtitle = value;
            Invalidate();
        }
    }

    /// <summary>左侧矢量图标（15 种字形之一）。None = 不画图标。</summary>
    public KxTitleGlyphKind Glyph
    {
        get { return _glyph; }
        set
        {
            if (_glyph == value) return;
            _glyph = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 自定义图片图标（优先级高于 <see cref="Glyph"/>）。图片会按 18×18 逻辑
    /// 尺寸等比缩放绘制；不负责 Dispose（引用由调用方管理）。
    /// </summary>
    public Image? GlyphImage
    {
        get { return _glyphImage; }
        set
        {
            if (ReferenceEquals(_glyphImage, value)) return;
            _glyphImage = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 是否给矢量图标画 18×18 半透明白圆角胶囊底（默认 true，与 mockup
    /// .dlg-title .ic 一致）。图片图标不受此开关影响（图片自带完整外观）。
    /// </summary>
    public bool ShowGlyphBadge
    {
        get { return _showGlyphBadge; }
        set
        {
            if (_showGlyphBadge == value) return;
            _showGlyphBadge = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 是否在标题最左侧画一枚白色圆角小方块（12×12）。
    /// <para>用于"没有语义图标、只想保留品牌装饰"的窗体（如存图浏览页）。
    /// 与 <see cref="Glyph"/>/<see cref="GlyphImage"/> 互斥：有图标时忽略方块。</para>
    /// </summary>
    public bool ShowLeadingMarker
    {
        get { return _showLeadingMarker; }
        set
        {
            if (_showLeadingMarker == value) return;
            _showLeadingMarker = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 主标题是否跟随宿主 <see cref="Form.Text"/>（默认 true）。
    /// <para>仅当 <see cref="Title"/> 为 null 时生效；固定标题场景可关掉省订阅。</para>
    /// </summary>
    public bool AutoTitleFromForm
    {
        get { return _autoTitleFromForm; }
        set
        {
            if (_autoTitleFromForm == value) return;
            _autoTitleFromForm = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 是否解析宿主 <see cref="Form.Tag"/> 的既有语义
    /// "TitleXxxIcon|副标题"（默认 false，开启后 Tag 优先于属性）。
    /// <para>映射表与 HJVision AppTheme.TitleGradPaint 完全一致：
    /// TitleKeyIcon→Key、TitleSwapIcon→Swap、TitleGearIcon→Gear、
    /// TitleSignalIcon→Signal、TitleCamIcon→Camera、TitleCloudIcon→Cloud、
    /// TitleRegionIcon→Region、TitleLaserIcon→Laser、TitleVibIcon→Vibration、
    /// TitleBoltIcon→Bolt、TitleChartIcon→Chart、TitleNetIcon→Globe、
    /// TitleToolIcon→Tool、TitleLogoIcon→Logo、TitleChipIcon→Chip。</para>
    /// </summary>
    public bool AutoParseFormTag
    {
        get { return _autoParseFormTag; }
        set
        {
            if (_autoParseFormTag == value) return;
            _autoParseFormTag = value;
            Invalidate();
        }
    }

    // =====================================================================
    // 渐变
    // =====================================================================

    /// <summary>渐变起点色；null = 取 <see cref="KxToken.TitleGradFrom"/>。</summary>
    public Color? GradientFrom
    {
        get { return _gradientFrom; }
        set
        {
            if (_gradientFrom == value) return;
            _gradientFrom = value;
            SyncBackColorToGradientTail();
            Invalidate();
        }
    }

    /// <summary>渐变终点色；null = 取 <see cref="KxToken.TitleGradTo"/>。</summary>
    public Color? GradientTo
    {
        get { return _gradientTo; }
        set
        {
            if (_gradientTo == value) return;
            _gradientTo = value;
            SyncBackColorToGradientTail();
            Invalidate();
        }
    }

    /// <summary>
    /// 渐变角度（度）。0 = 水平从左到右（默认，正确口径）；90 = 从上到下。
    /// <para>不要用 45：斜向渐变在宽条上水平可见跨度只有半宽，右半截会变
    /// 纯色断层（详见文件头）。</para>
    /// </summary>
    public float GradientAngle
    {
        get { return _gradientAngle; }
        set
        {
            if (Math.Abs(_gradientAngle - value) < 0.01f) return;
            _gradientAngle = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 每帧渐变解析器（优先级最高）。为 null 时使用 GradientFrom/To 或 Token。
    /// <para>用于"渐变色随窗体状态动态变化"的场景，避免宿主反复改属性。</para>
    /// </summary>
    public KxTitleGradientResolver? GradientResolver
    {
        get { return _gradientResolver; }
        set
        {
            _gradientResolver = value;
            SyncBackColorToGradientTail();
            Invalidate();
        }
    }

    // =====================================================================
    // 系统按钮
    // =====================================================================

    /// <summary>
    /// 是否显示系统按钮区（默认 false）。为 false 时三个按钮属性即使为 true
    /// 也不绘制、不占宽度——适合"盖在宿主标题栏上"的接入方式。
    /// </summary>
    public bool ShowSystemButtons
    {
        get { return _showSystemButtons; }
        set
        {
            if (_showSystemButtons == value) return;
            _showSystemButtons = value;
            Invalidate();
        }
    }

    /// <summary>是否显示最小化按钮（需 <see cref="ShowSystemButtons"/>=true）。</summary>
    public bool ShowMinimizeButton
    {
        get { return _showMinimizeButton; }
        set
        {
            if (_showMinimizeButton == value) return;
            _showMinimizeButton = value;
            Invalidate();
        }
    }

    /// <summary>是否显示最大化/还原按钮（需 <see cref="ShowSystemButtons"/>=true）。</summary>
    public bool ShowMaximizeButton
    {
        get { return _showMaximizeButton; }
        set
        {
            if (_showMaximizeButton == value) return;
            _showMaximizeButton = value;
            Invalidate();
        }
    }

    /// <summary>是否显示关闭按钮（需 <see cref="ShowSystemButtons"/>=true）。</summary>
    public bool ShowCloseButton
    {
        get { return _showCloseButton; }
        set
        {
            if (_showCloseButton == value) return;
            _showCloseButton = value;
            Invalidate();
        }
    }

    /// <summary>系统按钮宽度（逻辑像素，默认 40）。</summary>
    public int SystemButtonWidth
    {
        get { return _systemButtonWidth; }
        set
        {
            int v = Math.Max(20, value);
            if (_systemButtonWidth == v) return;
            _systemButtonWidth = v;
            LayoutHostArea();
            Invalidate();
        }
    }

    /// <summary>
    /// 系统钮墨色（线条颜色）。null（默认）= 近白 235,255,255,255（深色渐变标题栏口径）。
    /// <para>V1.9.0：浅色标题栏（如主界面白/淡蓝标题栏）必须显式给深色，否则三钮看不见。</para>
    /// </summary>
    public Color? SystemButtonForeColor
    {
        get { return _sysForeColor; }
        set
        {
            if (_sysForeColor == value) return;
            _sysForeColor = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 最小化/最大化钮的悬停底色。null（默认）= 白色 30% 透明。
    /// <para>浅色标题栏建议传品牌蓝的极淡底（如 24,52,152,219）。</para>
    /// </summary>
    public Color? SystemButtonHoverColor
    {
        get { return _sysHoverColor; }
        set
        {
            if (_sysHoverColor == value) return;
            _sysHoverColor = value;
            Invalidate();
        }
    }

    /// <summary>关闭钮悬停底色。null（默认）= <see cref="KxToken.CloseHover"/>（系统红）。</summary>
    public Color? SystemButtonCloseHoverColor
    {
        get { return _sysCloseHoverColor; }
        set
        {
            if (_sysCloseHoverColor == value) return;
            _sysCloseHoverColor = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 最大化/还原策略：点最大化钮、双击标题空白区都会先问它。
    /// <para>返回 true = 宿主已处理（不透明窗口的宿主用 <c>Bounds = 工作区</c> 接管）；
    /// 返回 false 或未设置 = 走控件默认的 <see cref="Form.WindowState"/> 切换。</para>
    /// <para>【无边框主窗体必设】裸 <c>WindowState.Maximized</c> 会盖住任务栏、
    /// 自绘标题栏出屏（AGENTS 屏幕适配红线）。</para>
    /// </summary>
    public Func<Form, bool>? MaximizeToggle
    {
        get { return _maximizeToggle; }
        set { _maximizeToggle = value; }
    }

    /// <summary>
    /// 当前是否处于最大化状态（决定最大化钮画"单矩形"还是"还原双矩形"）。
    /// <para>null（默认）= 读 <see cref="Form.WindowState"/>；无边框主窗体必须传自己的状态字段。</para>
    /// </summary>
    public Func<bool>? IsMaximizedProvider
    {
        get { return _isMaximizedProvider; }
        set { _isMaximizedProvider = value; Invalidate(); }
    }

    /// <summary>
    /// 宿主自定义控件区（懒创建的横向容器，右对齐排在系统钮左侧）。
    /// <para>用法：往 <c>titleBar.HostArea.Controls</c> 里 Add 自己的按钮，或调
    /// <see cref="AddHostItem"/> 由控件统一设外边距。宿主负责每个子控件的 Size。</para>
    /// </summary>
    public FlowLayoutPanel HostArea
    {
        get
        {
            EnsureHostArea();
            return _hostArea!;
        }
    }

    /// <summary>
    /// 把一个控件加入标题栏右侧（系统钮左边），并统一设 4px 左外边距。
    /// <para>高度取控件自身 Size，垂直居中由容器负责；横向按加入顺序从左往右排。</para>
    /// </summary>
    public void AddHostItem(Control item)
    {
        if (item == null) throw new ArgumentNullException(nameof(item));
        EnsureHostArea();
        // 每次加入都按当前 DPI 重算外边距（宿主可能先建 bar、后跨屏）。
        int gap = (int)Math.Round(4 * DpiScale);
        item.Margin = new Padding(gap, 0, 0, 0);
        _hostArea!.Controls.Add(item);
        LayoutHostArea();
    }

    /// <summary>
    /// 懒创建宿主控件区（V1.14.5 起<b>恒为 Transparent</b>）。
    /// <para>【旧实现为什么不行】V1.9.0 用"与渐变尾色同色"模拟透明——纯色标题栏上没问题，
    /// 一改成渐变，整块 HostArea 就成了一块与周围不同的纯色板（IrisVision V3.0.6 实拍：
    /// 两个圆钮背后各一块色差方板）。</para>
    /// <para>【现在怎么透出渐变】<c>Color.Transparent</c> 让 FlowLayoutPanel 在
    /// OnPaintBackground 里向父控件（本标题栏）发 WM_PRINTCLIENT，由本控件 OnPaint
    /// 现场画出那一段渐变——与左右两侧是同一次绘制，天然逐像素连续。</para>
    /// <para>【为什么还留一个 Paint 兜底】极少数系统/主题下"透明背景"可能不生效（不画背景），
    /// 兜底处理器用 <see cref="PaintBackdropBehind"/> 把同一段渐变补上，至少不会露出
    /// 双缓冲未初始化的脏像素。</para>
    /// </summary>
    private void EnsureHostArea()
    {
        if (_hostArea != null) return;
        _hostArea = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = false,
            AutoScroll = false,
            Margin = Padding.Empty,
            Padding = Padding.Empty,
            TabStop = false,
            // 【红线】永远是 Transparent：不要改回 BackColor / 渐变尾色。
            // 宿主区下面就是本控件的渐变，透明才能逐像素连续（见方法注释）。
            BackColor = Color.Transparent,
        };
        // 空白区仍要能拖窗：容器自己不吃鼠标事件，转交标题栏的统一拖拽入口。
        _hostArea.MouseDown += OnHostAreaMouseDown;
        _hostArea.MouseMove += OnHostAreaMouseMove;
        _hostArea.MouseUp += OnHostAreaMouseUp;
        _hostArea.MouseDoubleClick += OnHostAreaMouseDoubleClick;
        _hostArea.Paint += OnHostAreaPaintBackdrop;
        Controls.Add(_hostArea);
    }

    /// <summary>
    /// 宿主控件区的渐变兜底：透明背景万一没生效时，把本控件坐标系的同一段渐变补上去。
    /// <para>正常路径不会看到它（透明背景已经画过同一内容），重复绘制同一像素无害。</para>
    /// </summary>
    private void OnHostAreaPaintBackdrop(object? sender, PaintEventArgs e)
    {
        if (e == null || e.Graphics == null || _hostArea == null) return;
        PaintBackdropBehind(e.Graphics, _hostArea);
    }

    /// <summary>宿主控件区空白处按下：登记拖窗起点（不立刻拖，见 <see cref="_dragPending"/>）。</summary>
    private void OnHostAreaMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        _dragPending = _allowDragMove;
        _dragStartScreen = Cursor.Position;
    }

    /// <summary>宿主控件区空白处移动：超过拖拽阈值才真正开始拖窗。</summary>
    private void OnHostAreaMouseMove(object? sender, MouseEventArgs e)
    {
        TryBeginPendingDrag();
    }

    /// <summary>宿主控件区空白处松开：清掉拖窗待定（未移动 = 普通单击）。</summary>
    private void OnHostAreaMouseUp(object? sender, MouseEventArgs e)
    {
        _dragPending = false;
    }

    /// <summary>宿主控件区空白处双击：与标题栏一致地最大化/还原。</summary>
    private void OnHostAreaMouseDoubleClick(object? sender, MouseEventArgs e)
    {
        if (!_allowDoubleClickMaximize) return;
        Form? form = FindForm();
        if (form == null) return;
        ToggleMaximize(form);
    }

    /// <summary>
    /// 摆放宿主控件区：宽度 = 子控件宽 + 外边距之和，高度 = 栏高 - 上下各 6px，
    /// 位置 = 系统钮左缘再往左留 8px。防重入（改 Bounds 会再触发 OnLayout）。
    /// </summary>
    private void LayoutHostArea()
    {
        if (_hostArea == null || _layingOutHost) return;
        _layingOutHost = true;
        try
        {
            int padV = (int)Math.Round(6 * DpiScale);
            int gap = (int)Math.Round(8 * DpiScale);
            int h = Math.Max(1, Height - padV * 2);

            int w = 0;
            int maxChildH = 0;
            foreach (Control c in _hostArea.Controls)
            {
                if (!c.Visible) continue;
                w += c.Width + c.Margin.Horizontal;
                maxChildH = Math.Max(maxChildH, c.Height);
            }

            // 子控件比栏高还高时，容器按子控件高撑开并整体居中（不裁按钮）。
            if (maxChildH > h) h = maxChildH;
            int top = Math.Max(0, (Height - h) / 2);
            int left = Width - ScaledSystemButtonAreaWidth - gap - w;
            _hostArea.SetBounds(Math.Max(0, left), top, Math.Max(0, w), h);
        }
        catch
        {
            // 布局失败不影响按钮存在：下一次 OnLayout 会再算。
        }
        finally
        {
            _layingOutHost = false;
        }
    }

    /// <summary>
    /// 布局回调：标题栏尺寸变化（DPI/窗口缩放）时重摆宿主控件区。
    /// </summary>
    protected override void OnLayout(LayoutEventArgs levent)
    {
        base.OnLayout(levent);
        LayoutHostArea();
    }

    // =====================================================================
    // 交互
    // =====================================================================

    /// <summary>按住标题空白区是否拖动窗体（默认 true）。</summary>
    public bool AllowDragMove
    {
        get { return _allowDragMove; }
        set { _allowDragMove = value; }
    }

    /// <summary>双击标题空白区是否最大化/还原（默认 true）。</summary>
    public bool AllowDoubleClickMaximize
    {
        get { return _allowDoubleClickMaximize; }
        set { _allowDoubleClickMaximize = value; }
    }

    // =====================================================================
    // 绘制外观
    // =====================================================================

    /// <summary>左侧内容起点（逻辑像素，默认 14）。</summary>
    public int LeftInset
    {
        get { return _leftInset; }
        set
        {
            int v = Math.Max(0, value);
            if (_leftInset == v) return;
            _leftInset = v;
            Invalidate();
        }
    }

    /// <summary>右侧内容留白（逻辑像素，默认 14；系统按钮区从右边界算起）。</summary>
    public int RightInset
    {
        get { return _rightInset; }
        set
        {
            int v = Math.Max(0, value);
            if (_rightInset == v) return;
            _rightInset = v;
            Invalidate();
        }
    }

    /// <summary>是否在底部画 1px 半透明白分隔线（默认 false）。</summary>
    public bool ShowBottomDivider
    {
        get { return _showBottomDivider; }
        set
        {
            if (_showBottomDivider == value) return;
            _showBottomDivider = value;
            Invalidate();
        }
    }

    /// <summary>主标题颜色；null = 取 <see cref="KxToken.TitleFg"/>。</summary>
    public Color? TitleColor
    {
        get { return _titleColor; }
        set
        {
            if (_titleColor == value) return;
            _titleColor = value;
            Invalidate();
        }
    }

    /// <summary>副标题颜色；null = 72% 白（Color.FromArgb(184, 255, 255, 255)）。</summary>
    public Color? SubtitleColor
    {
        get { return _subtitleColor; }
        set
        {
            if (_subtitleColor == value) return;
            _subtitleColor = value;
            Invalidate();
        }
    }

    /// <summary>底部分隔线颜色；null = 25% 白。</summary>
    public Color? DividerColor
    {
        get { return _dividerColor; }
        set
        {
            if (_dividerColor == value) return;
            _dividerColor = value;
            Invalidate();
        }
    }

    /// <summary>前导小方块颜色；null = 纯白。</summary>
    public Color? MarkerColor
    {
        get { return _markerColor; }
        set
        {
            if (_markerColor == value) return;
            _markerColor = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 主标题字体；null = 控件自建"微软雅黑 12pt"。
    /// <para>外部赋值时控件只借用引用、不 Dispose；赋值后请自行管理生命周期
    /// （例如借用宿主 TitleFont 时不要释放它）。</para>
    /// </summary>
    public Font? TitleFont
    {
        get { return _titleFont; }
        set
        {
            if (ReferenceEquals(_titleFont, value)) return;
            _titleFont = value;
            Invalidate();
        }
    }

    /// <summary>
    /// 副标题字体；null = 控件自建"微软雅黑 9pt"，外部赋值规则同
    /// <see cref="TitleFont"/>。
    /// </summary>
    public Font? SubtitleFont
    {
        get { return _subtitleFont; }
        set
        {
            if (ReferenceEquals(_subtitleFont, value)) return;
            _subtitleFont = value;
            Invalidate();
        }
    }

    // =====================================================================
    // 尺寸与 DPI
    // =====================================================================

    /// <summary>标题栏逻辑高度（默认 44），仅在 <see cref="AutoHeight"/>=true 时生效。</summary>
    public int BarHeight
    {
        get { return _barHeight; }
        set
        {
            int v = Math.Max(24, value);
            if (_barHeight == v) return;
            _barHeight = v;
            ApplyAutoHeight();
            Invalidate();
        }
    }

    /// <summary>
    /// 是否由控件自己维护 <see cref="Control.Height"/>（默认 false）。
    /// <para>Dock=Top 独立使用时设为 true，控件会按 BarHeight × DPI 自动定高；
    /// 被宿主 SetBounds 精确定位的覆盖层场景保持 false。</para>
    /// </summary>
    public bool AutoHeight
    {
        get { return _autoHeight; }
        set
        {
            if (_autoHeight == value) return;
            _autoHeight = value;
            ApplyAutoHeight();
        }
    }

    /// <summary>
    /// 实际 DPI 缩放系数。>0 时作为显式覆盖；设为 0 恢复自动（DeviceDpi/96）。
    /// <para>宿主若已在 Resize 里算好实时 DPI，可显式赋值保持全窗同一口径。</para>
    /// <para>命名刻意避开 <c>DpiScale</c> 而非 <c>Scale</c>：<see cref="Control"/> 上已有
    /// <c>Scale(float)</c> 方法，同名属性会触发 CS0108 并让调用方误以为是链式缩放方法。</para>
    /// </summary>
    public float DpiScale
    {
        get { return _scaleOverride > 0f ? _scaleOverride : _autoScale; }
        set
        {
            float v = value > 0f ? value : 0f;
            if (Math.Abs(_scaleOverride - v) < 0.0001f) return;
            _scaleOverride = v;
            ApplyAutoHeight();
            LayoutHostArea();     // V1.9.0：宿主控件区的 6/8/4px 间距都按 DPI 算，换 DPI 要重摆
            Invalidate();
        }
    }

    /// <summary>标题栏当前实际高度（逻辑 BarHeight × DpiScale，最小 24）。</summary>
    public int ScaledBarHeight
    {
        get { return Math.Max(24, (int)Math.Round(_barHeight * DpiScale)); }
    }

    // =====================================================================
    // 生命周期
    // =====================================================================

    /// <summary>
    /// Handle 创建：初始化 DPI、挂钩宿主窗体事件、订阅主题变化。
    /// <para>注意事件在 Handle 销毁时全部退订，绝不在构造函数订阅静态事件。</para>
    /// </summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        UpdateAutoScale();
        HookHostForm();
        if (!_themeHooked)
        {
            KxThemeTokens.Changed += OnThemeTokensChanged;
            _themeHooked = true;
        }
        SyncBackColorToGradientTail();
    }

    /// <summary>Handle 销毁：退订全部事件，避免静态事件钉住控件实例。</summary>
    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (_themeHooked)
        {
            KxThemeTokens.Changed -= OnThemeTokensChanged;
            _themeHooked = false;
        }
        UnhookHostForm();
        base.OnHandleDestroyed(e);
    }

    /// <summary>父容器变化时重新识别宿主窗体（控件可能先 Add 到 Panel 再进 Form）。</summary>
    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        if (IsHandleCreated) HookHostForm();
    }

    /// <summary>
    /// 释放：退订事件、释放控件自建的默认字体。
    /// <para>外部赋值的字体只清引用不释放（所有权在调用方）。</para>
    /// </summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_themeHooked)
            {
                KxThemeTokens.Changed -= OnThemeTokensChanged;
                _themeHooked = false;
            }
            UnhookHostForm();
            DropDefaultFonts();
        }
        base.Dispose(disposing);
    }

    // =====================================================================
    // 绘制
    // =====================================================================

    /// <summary>
    /// 按当前渐变参数把标题栏背景画到指定矩形（本控件坐标系，即标题栏左上角为原点）。
    /// <para>【V1.14.5 为什么有这个方法】宿主把子控件（典型：<see cref="KxIconButton"/>，
    /// 通过它的 <c>PadPainter</c>）放在渐变顶上时，子控件若用"父容器纯色"垫底，
    /// 就会在渐变里出现一块色板。本方法把 OnPaint 第 1 步的渐变算法**开放给宿主复用**，
    /// 保证子控件矩形内与左右两侧是同一段渐变（含 <c>Inflate(1,1)</c> 防 GDI+ 边缘色带），
    /// 逐像素连续、不会随渐变参数/主题调整而漂移。</para>
    /// <para>【怎么用】先把 <see cref="Graphics"/> 平移到子控件所在的标题栏坐标
    /// （子控件左上角在标题栏里的位置），再以 (0,0,子控件宽,子控件高) 调本方法。
    /// 异常吞掉：画背景失败不能影响宿主绘制。</para>
    /// </summary>
    /// <param name="g">目标绘图表面（可为 null，null 直接返回）。</param>
    /// <param name="targetInBar">要填充的矩形，坐标系 = 本控件左上角。</param>
    public void PaintGradientSlice(Graphics? g, Rectangle targetInBar)
    {
        if (g == null || IsDisposed) return;
        try
        {
            Rectangle area = ClientRectangle;
            if (area.Width <= 0 || area.Height <= 0) return;
            Color from, to;
            ResolveGradient(out from, out to);
            Rectangle ext = area;
            ext.Inflate(1, 1);
            using (LinearGradientBrush brush = new LinearGradientBrush(ext, from, to, _gradientAngle))
            {
                g.FillRectangle(brush, targetInBar);
            }
        }
        catch { }
    }

    /// <summary>
    /// <see cref="IKxBackdropProvider"/> 实现（V1.14.5）：把标题栏渐变重画到某个子控件的矩形里。
    /// <para>【为什么由标题栏来画】放在渐变上的自绘控件（<see cref="KxIconButton"/> 等）必须先把
    /// 整块矩形铺掉，否则抗锯齿边缘会混进双缓冲的未初始化像素。若它铺"父链第一个不透明纯色"，
    /// 在渐变上就是一块肉眼可见的色板（IrisVision V3.0.6 实拍"两个圆钮背后一块方板"）。
    /// 本方法让控件矩形内与左右两侧来自**同一次渐变绘制**，逐像素连续。</para>
    /// <para>【宿主不用管】<see cref="KxIconButton"/> 会沿父链自动找到本控件，无需设
    /// <c>PadPainter</c>——"图标按钮放到渐变标题栏上零配置"就是这条链路。</para>
    /// <para>【坐标系】入参 Graphics 是子控件局部坐标；这里用屏幕坐标求子控件在本控件里的
    /// 位置（跨 HostArea 等嵌套容器/滚动偏移都正确），把世界坐标挪到本控件左上角，
    /// 再以本控件坐标系下的子控件矩形调 <see cref="PaintGradientSlice"/>。
    /// ⚠️ 平移方向写反会把内容画到裁剪区外 → 双缓冲未初始化 = <b>严格纯黑</b>（V3.0.6 踩过）。</para>
    /// </summary>
    /// <param name="g">目标绘图表面，坐标系 = <paramref name="target"/> 的局部坐标。</param>
    /// <param name="target">要垫底的自绘子控件。</param>
    public void PaintBackdropBehind(Graphics? g, Control? target)
    {
        if (g == null || target == null || target.IsDisposed || IsDisposed) return;
        try
        {
            // 子控件左上角在本控件坐标系里的位置：沿父链累加 Left/Top。
            // 【为什么不用 PointToScreen】它依赖窗口句柄——控件未显示/句柄未创建时
            // 返回的是伪值（实测：HostArea 里的按钮在无句柄时 PointToScreen 给出 (8,31)，
            // 换算到标题栏恒为 (0,0)），离屏绘制与回归探针会拿到错误位置。
            // WinForms 的滚动（AutoScroll）本身就是靠移动子控件实现的，所以累加
            // Left/Top 在含滚动容器的场景同样正确，且与句柄无关、可离线验证。
            Point origin = Point.Empty;
            bool inTree = false;
            for (Control? c = target; c != null; c = c.Parent)
            {
                if (ReferenceEquals(c, this)) { inTree = true; break; }
                origin.Offset(c.Left, c.Top);
            }
            if (!inTree)
            {
                // 调用方传了不在本控件子树里的控件：退回屏幕坐标换算（失败按 (0,0)）。
                try { origin = PointToClient(target.PointToScreen(Point.Empty)); }
                catch { origin = Point.Empty; }
            }
            GraphicsState state = g.Save();
            try
            {
                // 世界坐标原点挪到本控件左上角（世界 = 设备 + origin），
                // 再传"本控件坐标下的子控件矩形"——两者经变换后正好重合在设备 (0,0,w,h)。
                g.TranslateTransform(-origin.X, -origin.Y);
                PaintGradientSlice(g, new Rectangle(origin.X, origin.Y, target.Width, target.Height));
            }
            finally
            {
                g.Restore(state);   // 恢复调用方的 Graphics 变换，别污染按钮后续绘制
            }
        }
        catch
        {
            // 垫底失败 = 按钮底色不对；异常绝不能冒泡到宿主绘制链。
        }
    }

    /// <summary>
    /// 全自绘：渐变底 → 底部分隔线 → 前导方块/图标胶囊 → 主标题 → 副标题
    /// → 系统按钮。所有坐标按 <see cref="DpiScale"/> 缩放，字体按 Scale 重建。
    /// </summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            Rectangle area = ClientRectangle;
            if (area.Width <= 0 || area.Height <= 0) return;

            float scale = DpiScale;
            int left = (int)Math.Round(_leftInset * scale);

            // ---- 1. 渐变底（外扩 1px，避免 GDI 边缘抗锯齿断线）----
            // 算法单源：PaintGradientSlice 同时供宿主给"渐变上的子控件"垫底用（V1.14.5），
            // 改渐变口径只改那一处，子控件与标题栏才不会漂移。
            PaintGradientSlice(g, area);

            // ---- 2. 底部 1px 分隔线（可选）----
            if (_showBottomDivider && area.Height >= 2)
            {
                Color line = _dividerColor ?? Color.FromArgb(64, 255, 255, 255);
                using (Pen pen = new Pen(line, 1f))
                {
                    g.DrawLine(pen, 0, area.Height - 1, area.Width, area.Height - 1);
                }
            }

            // ---- 3. 左侧装饰：图标优先，其次前导方块 ----
            string tagIcon = "";
            string tagSubtitle = "";
            if (_autoParseFormTag) ParseFormTag(out tagIcon, out tagSubtitle);

            KxTitleGlyphKind glyph = _glyph;
            if (_autoParseFormTag)
            {
                KxTitleGlyphKind mapped;
                if (TryMapTagGlyph(tagIcon, out mapped)) glyph = mapped;
                else if (string.IsNullOrEmpty(tagIcon)) glyph = _glyph;
                else glyph = KxTitleGlyphKind.None;
            }

            string subtitle = _autoParseFormTag && tagSubtitle.Length > 0 ? tagSubtitle : _subtitle;
            int textX = left;

            if (_glyphImage != null)
            {
                // 图片图标：18×18 逻辑框内等比缩放，不画胶囊底
                int side = (int)Math.Round(GlyphBadgeSize * scale);
                int y = Math.Max(0, (area.Height - side) / 2);
                Rectangle imgRect = new Rectangle(left, y, side, side);
                g.DrawImage(_glyphImage, imgRect);
                textX = imgRect.Right + (int)Math.Round(8 * scale);
            }
            else if (glyph != KxTitleGlyphKind.None)
            {
                int badge = (int)Math.Round(GlyphBadgeSize * scale);
                int y = Math.Max(0, (area.Height - badge) / 2);
                Rectangle pill = new Rectangle(left, y, badge, badge);
                if (_showGlyphBadge) KxTitleGlyph.DrawBadge(g, pill, glyph);
                else KxTitleGlyph.Draw(g, pill, glyph);
                textX = pill.Right + (int)Math.Round(8 * scale);
            }
            else if (_showLeadingMarker)
            {
                int s = (int)Math.Round(12 * scale);
                int y = Math.Max(0, (area.Height - s) / 2);
                Rectangle marker = new Rectangle(left, y, s, s);
                using (GraphicsPath path = KxRoundPath.RoundRect(s, s, (int)Math.Round(3 * scale)))
                {
                    using (Matrix m = new Matrix())
                    {
                        m.Translate(marker.Left, marker.Top);
                        path.Transform(m);
                    }
                    using (SolidBrush b = new SolidBrush(_markerColor ?? Color.White))
                    {
                        g.FillPath(b, path);
                    }
                }
                textX = marker.Right + (int)Math.Round(9 * scale);
            }

            // ---- 4. 主标题 + 副标题 ----
            int sysWidth = ScaledSystemButtonAreaWidth;
            // V1.9.0：文字可用右界还要扣掉"宿主控件区"（否则标题/副标题会被图标按钮压住）。
            int hostWidth = _hostArea != null && _hostArea.Visible
                ? _hostArea.Width + (int)Math.Round(8 * scale)
                : 0;
            int titleRight = Math.Max(textX + 10,
                area.Width - sysWidth - hostWidth - (int)Math.Round(_rightInset * scale));

            string title = ResolveTitle();
            Font titleFont = GetTitleFont();
            Color titleInk = _titleColor ?? KxThemeTokens.Get(KxToken.TitleFg);
            const TextFormatFlags titleFlags =
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter
                | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;

            if (title.Length > 0)
            {
                Rectangle titleRect = new Rectangle(textX, 0, Math.Max(10, titleRight - textX), area.Height);
                TextRenderer.DrawText(g, title, titleFont, titleRect, titleInk, titleFlags);
            }

            if (subtitle.Length > 0)
            {
                Size titleSize = title.Length > 0
                    ? TextRenderer.MeasureText(g, title, titleFont, Size.Empty,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine)
                    : Size.Empty;
                int subX = textX + (title.Length > 0 ? titleSize.Width : 0)
                    + (int)Math.Round(12 * scale);
                if (subX < titleRight - (int)Math.Round(20 * scale))
                {
                    Font subFont = GetSubtitleFont();
                    Color subInk = _subtitleColor ?? Color.FromArgb(184, 255, 255, 255);
                    TextRenderer.DrawText(g, subtitle, subFont,
                        new Rectangle(subX, 0, Math.Max(10, titleRight - subX), area.Height), subInk,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter
                        | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                }
            }

            // ---- 5. 系统按钮（关闭在最右，其次最大化、最小化）----
            if (_showSystemButtons)
            {
                if (_showCloseButton)
                    DrawSystemButton(g, SystemButtonRect(2), _hotButton == 2, SysButtonKind.Close);
                if (_showMaximizeButton)
                    DrawSystemButton(g, SystemButtonRect(1), _hotButton == 1, SysButtonKind.Maximize);
                if (_showMinimizeButton)
                    DrawSystemButton(g, SystemButtonRect(0), _hotButton == 0, SysButtonKind.Minimize);
            }
        }
        catch
        {
            // 自绘异常不允许冒泡到 UI 线程：标题栏坏掉也不能拖垮宿主窗体。
        }
    }

    /// <summary>解析标题：固定 Title 优先，否则跟随宿主 Form.Text。</summary>
    private string ResolveTitle()
    {
        if (_title != null) return _title;
        if (!_autoTitleFromForm) return "";
        try
        {
            Form? form = FindForm();
            return form?.Text ?? "";
        }
        catch { return ""; }
    }

    /// <summary>解析宿主窗体 Tag："TitleXxxIcon|副标题"。</summary>
    private void ParseFormTag(out string iconToken, out string subtitle)
    {
        iconToken = "";
        subtitle = "";
        try
        {
            Form? form = FindForm();
            // net472 引用程序集没有 string.IsNullOrEmpty 的 [NotNullWhen(false)] 标注，
            // 这里直接赋非空串，省掉 raw! 与后续流分析告警。
            string raw = (form?.Tag as string) ?? "";
            if (raw.Length == 0) return;
            int pipe = raw.IndexOf('|');
            iconToken = pipe >= 0 ? raw.Substring(0, pipe) : raw;
            if (pipe >= 0 && pipe < raw.Length - 1) subtitle = raw.Substring(pipe + 1);
        }
        catch { /* Tag 不是字符串或窗体已释放：按无图标处理 */ }
    }

    /// <summary>HJVision 既有 Tag 图标语义 → KxTitleGlyphKind（映射表与 AppTheme 一致）。</summary>
    private static bool TryMapTagGlyph(string token, out KxTitleGlyphKind kind)
    {
        switch (token)
        {
            case "TitleKeyIcon": kind = KxTitleGlyphKind.Key; return true;
            case "TitleSwapIcon": kind = KxTitleGlyphKind.Swap; return true;
            case "TitleGearIcon": kind = KxTitleGlyphKind.Gear; return true;
            case "TitleSignalIcon": kind = KxTitleGlyphKind.Signal; return true;
            case "TitleCamIcon": kind = KxTitleGlyphKind.Camera; return true;
            case "TitleCloudIcon": kind = KxTitleGlyphKind.Cloud; return true;
            case "TitleRegionIcon": kind = KxTitleGlyphKind.Region; return true;
            case "TitleLaserIcon": kind = KxTitleGlyphKind.Laser; return true;
            case "TitleVibIcon": kind = KxTitleGlyphKind.Vibration; return true;
            case "TitleBoltIcon": kind = KxTitleGlyphKind.Bolt; return true;
            case "TitleChartIcon": kind = KxTitleGlyphKind.Chart; return true;
            case "TitleNetIcon": kind = KxTitleGlyphKind.Globe; return true;
            case "TitleToolIcon": kind = KxTitleGlyphKind.Tool; return true;
            case "TitleLogoIcon": kind = KxTitleGlyphKind.Logo; return true;
            case "TitleChipIcon": kind = KxTitleGlyphKind.Chip; return true;
            default: kind = KxTitleGlyphKind.None; return false;
        }
    }

    /// <summary>解析当前渐变起止色（委托 > 显式属性 > Token）。</summary>
    private void ResolveGradient(out Color from, out Color to)
    {
        if (_gradientResolver != null)
        {
            _gradientResolver(out from, out to);
            return;
        }
        from = _gradientFrom ?? KxThemeTokens.Get(KxToken.TitleGradFrom);
        to = _gradientTo ?? KxThemeTokens.Get(KxToken.TitleGradTo);
    }

    // =====================================================================
    // 字体
    // =====================================================================

    /// <summary>
    /// 取主标题字体：外部优先，否则 12pt 微软雅黑并缓存。
    /// <para>**字体大小不要乘 DpiScale**：<see cref="Font"/> 的默认单位是「点」（物理单位），
    /// GDI 渲染时会自动按系统 DPI 换算成像素；再乘一次 = 150% 屏上双重放大（12pt 变 18pt）。
    /// 需要随 DPI 变化的只有坐标/尺寸类数字。</para>
    /// </summary>
    private Font GetTitleFont()
    {
        if (_titleFont != null) return _titleFont;
        if (_defaultTitleFont == null)
            _defaultTitleFont = CreateDefaultFont(12f);
        return _defaultTitleFont;
    }

    /// <summary>取副标题字体：外部优先，否则 9pt 微软雅黑并缓存（DPI 说明同主标题字体）。</summary>
    private Font GetSubtitleFont()
    {
        if (_subtitleFont != null) return _subtitleFont;
        if (_defaultSubtitleFont == null)
            _defaultSubtitleFont = CreateDefaultFont(9f);
        return _defaultSubtitleFont;
    }

    /// <summary>微软雅黑优先，字体缺失时退回系统无衬线字体。</summary>
    private static Font CreateDefaultFont(float size)
    {
        try { return new Font("微软雅黑", size, FontStyle.Regular); }
        catch { return new Font(FontFamily.GenericSansSerif, size, FontStyle.Regular); }
    }

    /// <summary>释放自建默认字体（外部字体不碰）。</summary>
    private void DropDefaultFonts()
    {
        try { _defaultTitleFont?.Dispose(); } catch { }
        try { _defaultSubtitleFont?.Dispose(); } catch { }
        _defaultTitleFont = null;
        _defaultSubtitleFont = null;
    }

    // =====================================================================
    // 系统按钮
    // =====================================================================

    private enum SysButtonKind
    {
        Minimize,
        Maximize,
        Close,
    }

    /// <summary>系统按钮区总宽度（逻辑→实际），仅在显示按钮时计入。</summary>
    private int ScaledSystemButtonAreaWidth
    {
        get
        {
            if (!_showSystemButtons) return 0;
            int count = (_showMinimizeButton ? 1 : 0)
                + (_showMaximizeButton ? 1 : 0)
                + (_showCloseButton ? 1 : 0);
            return count * (int)Math.Round(_systemButtonWidth * DpiScale);
        }
    }

    /// <summary>
    /// 系统按钮矩形：index 0=最小化 / 1=最大化 / 2=关闭。
    /// <para>关闭按钮贴最右，其余向左排（顺序与 Windows 标准一致）。</para>
    /// </summary>
    private Rectangle SystemButtonRect(int index)
    {
        int order = index == 2 ? 0 : index == 1 ? 1 : 2;
        int w = (int)Math.Round(_systemButtonWidth * DpiScale);
        int x = Width - w * (order + 1);
        return new Rectangle(x, 0, w, Height);
    }

    /// <summary>命中测试：-1=空白，0=最小化，1=最大化，2=关闭。</summary>
    private int HitSystemButton(Point p)
    {
        if (!_showSystemButtons) return -1;
        if (_showCloseButton && SystemButtonRect(2).Contains(p)) return 2;
        if (_showMaximizeButton && SystemButtonRect(1).Contains(p)) return 1;
        if (_showMinimizeButton && SystemButtonRect(0).Contains(p)) return 0;
        return -1;
    }

    /// <summary>
    /// 画一枚系统按钮：悬停底色 + GDI 线条（关闭×、最小化−、
    /// 最大化单矩形 / 最大化状态下的还原双矩形）。
    /// <para>不使用字符 −/□/×：字体不同、DPI 不同时字位会漂，线条最稳。</para>
    /// </summary>
    private void DrawSystemButton(Graphics g, Rectangle r, bool hot, SysButtonKind kind)
    {
        if (hot)
        {
            // V1.9.0：三个颜色全部可被宿主覆盖（浅色标题栏上原来的白色悬停底几乎看不见）。
            Color hover = kind == SysButtonKind.Close
                ? (_sysCloseHoverColor ?? KxThemeTokens.Get(KxToken.CloseHover))
                : (_sysHoverColor ?? Color.FromArgb(30, 255, 255, 255));
            using (SolidBrush b = new SolidBrush(hover))
                g.FillRectangle(b, r);
        }

        Color ink = _sysForeColor ?? Color.FromArgb(235, 255, 255, 255);
        float cx = r.Left + r.Width / 2f;
        float cy = r.Top + r.Height / 2f;
        float s = Math.Max(4f, Math.Min(6f, r.Height / 7f));
        using (Pen pen = new Pen(ink, 1.6f))
        {
            switch (kind)
            {
                case SysButtonKind.Close:
                    g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
                    g.DrawLine(pen, cx - s, cy + s, cx + s, cy - s);
                    break;
                case SysButtonKind.Minimize:
                    g.DrawLine(pen, cx - s, cy, cx + s, cy);
                    break;
                default:
                    // 宿主已最大化 → 画"还原"双矩形；否则画单矩形。
                    // V1.9.0：无边框主窗体的最大化不体现在 WindowState 上，故优先问宿主。
                    bool maximized = IsFormMaximized();
                    if (maximized)
                    {
                        g.DrawRectangle(pen, cx - s + 1.5f, cy - s + 1.5f, s * 2 - 1f, s * 2 - 1f);
                        g.DrawRectangle(pen, cx - s - 1.5f, cy - s - 1.5f, s * 2 - 1f, s * 2 - 1f);
                    }
                    else
                    {
                        g.DrawRectangle(pen, cx - s, cy - s, s * 2, s * 2);
                    }
                    break;
            }
        }
    }

    // =====================================================================
    // 鼠标与键盘交互
    // =====================================================================

    /// <summary>鼠标移动：先推进"待定拖窗"，再刷新系统按钮悬停。</summary>
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        // V1.10.0：按下后移动超过阈值才进入系统拖窗循环（见 _dragPending 注释）。
        TryBeginPendingDrag();

        int hot = HitSystemButton(e.Location);
        if (hot == _hotButton) return;
        _hotButton = hot;
        try { Cursor = hot >= 0 ? Cursors.Hand : Cursors.Default; } catch { }
        Invalidate();
    }

    /// <summary>离开控件时清除悬停与拖窗待定（移出后松手收不到 MouseUp，必须在这里兜底）。</summary>
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _dragPending = false;
        if (_hotButton == -1) return;
        _hotButton = -1;
        try { Cursor = Cursors.Default; } catch { }
        Invalidate();
    }

    /// <summary>
    /// 鼠标按下：系统按钮执行动作；空白区只<b>登记</b>拖窗起点。
    /// <para>V1.10.0 起不在这里直接 <c>SendMessage(WM_NCLBUTTONDOWN, HTCAPTION)</c>：
    /// 立刻进入系统拖拽循环会把第一下点击吞掉，双击永远不触发。
    /// 真正的拖拽由 <see cref="TryBeginPendingDrag"/> 在移动超过阈值时发起。</para>
    /// </summary>
    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;

        Form? form = FindForm();
        if (form == null) return;

        int hit = HitSystemButton(e.Location);
        if (hit == 2) { try { form.Close(); } catch { } return; }
        if (hit == 1) { ToggleMaximize(form); return; }
        if (hit == 0)
        {
            try { form.WindowState = FormWindowState.Minimized; } catch { }
            return;
        }

        _dragPending = _allowDragMove;
        _dragStartScreen = Cursor.Position;
    }

    /// <summary>鼠标松开：清掉拖窗待定（未超过阈值 = 普通单击，不影响双击判定）。</summary>
    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragPending = false;
    }

    /// <summary>
    /// 拖窗待定推进（V1.10.0）：左键仍按着且位移超过系统拖拽阈值时，才把窗口交给
    /// 系统拖拽循环（<see cref="DragHostWindow"/>）。
    /// <para>阈值用 <see cref="SystemInformation.DragSize"/>（随系统"拖动前需移动的距离"设置，
    /// 默认 4×4），与资源管理器拖文件的手感一致。两个方向都没超阈值 = 不动，
    /// 这样单击/双击都能正常落到 WinForms 事件上。</para>
    /// </summary>
    private void TryBeginPendingDrag()
    {
        if (!_dragPending) return;

        // 松开状态（移出控件后松手收不到 MouseUp）直接清标志，避免"没按键也拖窗"。
        if ((Control.MouseButtons & MouseButtons.Left) == 0)
        {
            _dragPending = false;
            return;
        }

        Point now = Cursor.Position;
        Size threshold = SystemInformation.DragSize;
        int limitX = Math.Max(2, threshold.Width);
        int limitY = Math.Max(2, threshold.Height);
        if (Math.Abs(now.X - _dragStartScreen.X) <= limitX &&
            Math.Abs(now.Y - _dragStartScreen.Y) <= limitY)
            return;

        _dragPending = false;
        DragHostWindow(MouseButtons.Left);
    }

    /// <summary>
    /// 以系统标题栏的手感拖动窗口（ReleaseCapture + WM_NCLBUTTONDOWN/HTCAPTION）。
    /// <para>V1.9.0 抽成公共入口：标题栏本体与"宿主控件区空白处"共用一套，避免两处各写一遍。</para>
    /// </summary>
    private void DragHostWindow(MouseButtons button)
    {
        if (button != MouseButtons.Left || !_allowDragMove) return;
        Form? form = FindForm();
        if (form == null) return;
        try
        {
            ReleaseCapture();
            SendMessage(form.Handle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
        }
        catch { /* 拖窗失败不影响按钮功能 */ }
    }

    /// <summary>双击空白标题区切换最大化/还原。</summary>
    protected override void OnDoubleClick(EventArgs e)
    {
        base.OnDoubleClick(e);
        if (!_allowDoubleClickMaximize) return;
        Point p = PointToClient(Cursor.Position);
        if (HitSystemButton(p) >= 0) return;
        Form? form = FindForm();
        if (form == null) return;
        ToggleMaximize(form);
    }

    /// <summary>最大化 ↔ 还原切换（宿主策略优先，其次 WindowState；最大化作受 Form.MaximizeBox 约束）。</summary>
    private void ToggleMaximize(Form form)
    {
        try
        {
            // V1.9.0：宿主接管优先。无边框主窗体必须走 Bounds=工作区——
            // 裸 WindowState.Maximized 会盖住任务栏、把自绘标题栏顶出屏幕（AGENTS 屏幕适配红线）。
            if (_maximizeToggle != null && _maximizeToggle(form))
            {
                Invalidate();   // 最大化钮线条（单矩形 ↔ 还原双矩形）立刻切换
                return;
            }

            if (IsFormMaximized())
            {
                form.WindowState = FormWindowState.Normal;
            }
            else
            {
                if (!form.MaximizeBox) return;
                form.WindowState = FormWindowState.Maximized;
            }
            Invalidate();
        }
        catch { }
    }

    /// <summary>
    /// 当前窗口是否处于最大化（宿主状态优先，其次 WindowState）。
    /// <para>无边框主窗体恒为 Normal，必须靠 <see cref="IsMaximizedProvider"/> 告诉控件真实状态，
    /// 否则最大化钮永远画"单矩形"、用户以为没生效。</para>
    /// </summary>
    private bool IsFormMaximized()
    {
        try
        {
            if (_isMaximizedProvider != null) return _isMaximizedProvider();
            Form? form = FindForm();
            return form != null && form.WindowState == FormWindowState.Maximized;
        }
        catch { return false; }
    }

    // =====================================================================
    // 宿主挂钩 / 主题刷新
    // =====================================================================

    /// <summary>挂宿主窗体的 TextChanged / Resize（Handle 创建与 Parent 变化时调用）。</summary>
    private void HookHostForm()
    {
        UnhookHostForm();
        try
        {
            _hostForm = FindForm();
            if (_hostForm != null)
            {
                _hostForm.TextChanged += OnHostTextChanged;
                _hostForm.Resize += OnHostResize;
            }
        }
        catch { _hostForm = null; }
    }

    /// <summary>退订宿主窗体事件。</summary>
    private void UnhookHostForm()
    {
        try
        {
            if (_hostForm != null)
            {
                _hostForm.TextChanged -= OnHostTextChanged;
                _hostForm.Resize -= OnHostResize;
            }
        }
        catch { }
        _hostForm = null;
    }

    /// <summary>窗体标题变化：仅在"跟随 Form.Text"模式下需要重绘。</summary>
    private void OnHostTextChanged(object? sender, EventArgs e)
    {
        if (_title != null || !_autoTitleFromForm) return;
        Invalidate();
    }

    /// <summary>窗体尺寸/状态变化：刷新 DPI 缓存、自动高度与绘制。</summary>
    private void OnHostResize(object? sender, EventArgs e)
    {
        UpdateAutoScale();
        if (_autoHeight) ApplyAutoHeight();
        Invalidate();
    }

    /// <summary>主题切换：同步子控件模拟色并重绘（切回 UI 线程执行）。</summary>
    private void OnThemeTokensChanged(object? sender, EventArgs e)
    {
        try
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke(new Action(OnThemeRefresh)); return; }
            OnThemeRefresh();
        }
        catch { /* 控件/窗体正在销毁 */ }
    }

    private void OnThemeRefresh()
    {
        if (IsDisposed) return;
        SyncBackColorToGradientTail();
        Invalidate();
    }

    /// <summary>
    /// 把渐变尾色同步到 BackColor：宿主（以及宿主用它当底色的子面板）需要一个
    /// 与渐变末端一致的纯色兜底。
    /// <para>【V1.14.5 起宿主控件区例外】它恒为 <c>Transparent</c>，不再跟着同步成纯色——
    /// 渐变上任何纯色都是一块色板（IrisVision V3.0.6 实拍坐实）。这里只在它被外部改脏
    /// （设计器/旧宿主代码设成纯色）时拨回透明。</para>
    /// </summary>
    private void SyncBackColorToGradientTail()
    {
        try
        {
            Color from, to;
            ResolveGradient(out from, out to);
            if (BackColor != to) BackColor = to;
            // 【红线】宿主控件区永远是 Transparent：靠父自绘渐变透出，不要"同步成同色"。
            if (_hostArea != null && _hostArea.BackColor.A != 0)
                _hostArea.BackColor = Color.Transparent;
        }
        catch { }
    }

    /// <summary>从当前屏幕 DPI 刷新自动缩放（显式 DpiScale 时仍保留计算，但显示用覆盖值）。</summary>
    private void UpdateAutoScale()
    {
        try
        {
            using (Graphics g = CreateGraphics())
            {
                float dpi = g.DpiX / 96f;
                if (dpi > 0f) _autoScale = dpi;
            }
        }
        catch { _autoScale = 1f; }
        if (_autoScale <= 0f) _autoScale = 1f;
    }

    /// <summary>按 BarHeight × DpiScale 设置 Height（AutoHeight=true 时）。</summary>
    private void ApplyAutoHeight()
    {
        if (!_autoHeight || IsDisposed) return;
        try
        {
            int h = ScaledBarHeight;
            if (Height != h) Height = h;
        }
        catch { }
    }
}
