using System;
using System.Windows;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// Kx 弹窗壳的宿主级常量配置（V2.1.0 融合 HJVision SunnyDialog/ChromeDialog 时新增）。
///
/// 【宿主 UI 开工必读（AI Agent 通用路标）】宿主写任何界面控件/样式/窗之前，先读
///   Kaleidoscope.UI/README.md 的「控件复用索引（按场景查）」——弹窗壳/标题条/三窗钮/
///   表单件全有现成封装，禁重复造轮子（库内有直接用 / 近似 BasedOn / 确无才自绘）。
///   本类是宿主启动链必调点，在此设路标让任何工具的 Agent 都绕不开。
///
/// 【干什么】承载"随宿主走、不随主题变"的壳参数缺省值——两个宿主的口径差异里，
///   有一类是"视觉常量"（投影留白宽度、要不要内容 Clip、隐式样式注入键表、默认字体），
///   这类参数既不该写死在基类里（会绑死某一宿主口径），也不适合逐窗声明（51 窗重复），
///   更不能放进主题键板（它们不随主题换值）——所以收进这个静态配置类：
///   宿主启动时（App.OnStartup 最前）设一次，之后所有弹窗自动生效。
///
/// 【两宿主口径对照】
///   CureLine（缺省值，零配置）：ShadowMargin=14（浮层投影留白）、UseContentClip=false
///     （内容不铺满四角，无 Clip 诉求）、ImplicitStyleKeys=null（无隐式注入）、
///     Font=null（用 WPF 缺省字体）——V2.0.0 迁移的 3 窗逐像素口径。
///   HJVision-WPF：ShadowMargin=0（根卡片贴边、无投影留白）、UseContentClip=true
///     （根 Border 圆角要裁内容四角透空月牙）、ImplicitStyleKeys="KxDialogButtonImplicit,
///     KxDialogComboImplicit,…"（7 类窗级隐式样式）、Font=微软雅黑 12——SunnyDialog
///     36 窗 + ChromeDialog 9 窗的既有口径。
///
/// 【为什么不做成资源键】资源键放键板里要 Light/Dark 两套各抄一份，而这些参数
///   根本不随主题变；静态配置读一次落本地值，行为也更可测（单测直接断言配置）。
///   线程纪律：宿主 UI 线程启动期赋值一次，之后只读——不做并发防护（WPF App 常规）。
/// </summary>
public static class KxShellDefaults
{
    /// <summary>
    /// 骨架根 Grid 的投影留白（缺省 14=CureLine 口径，Fx.WinShadow 浮层投影要
    /// Margin 留白才不会被窗矩形裁掉）。HJVision=0：根卡片贴边、无投影留白
    /// （其弹窗观感是"圆角卡片直接撑满窗"，投影交给无）。
    /// </summary>
    public static Thickness ShadowMargin { get; set; } = new(14);

    /// <summary>
    /// 是否给骨架卡片 Border 的内容区挂圆角 Clip（缺省 false=CureLine 口径）。
    /// HJVision=true：WPF Border.CornerRadius 不裁子元素——根卡片内的实底内容
    /// 容器（渐变白底铺满）会把下两角的透空月牙填白，弹窗视觉上变成"上圆下方"
    /// （2026-10-31 四角全圆轮实测根治：给内容挂 RectangleGeometry 圆角 Clip，
    /// 半径=外弧-1px 边框内缘弧；最大化归零、还原恢复）。
    /// </summary>
    public static bool UseContentClip { get; set; } = false;

    /// <summary>
    /// 窗级隐式样式注入的键名表（逗号分隔的资源键名，null=不注入，缺省 null=CureLine）。
    /// 【机制与血泪】注入发生在 OnInitialized——不能放构造函数（构造早于
    /// InitializeComponent，窗口 Resources 字典先于 XAML 存在，XAML 赋值 Resources 时
    /// 新旧字典合并 Add 同键直接抛 XamlParseException"已添加项"，V0.9.52 六窗同案）。
    /// 【V2.6.0 实测纠正】net472 上 OnInitialized 仍**早于**窗口 Resources 的 BAML 延迟
    /// 加载：弹窗 XAML 的 Window.Resources 里声明与本键表重名的隐式样式（TargetType=
    /// TextBox 等）照样抛"已添加项"、开窗被静默吞（HJVision 四窗同案，V0.9.85 修复）。
    /// **红线：弹窗 XAML 禁止声明与注入键重名的隐式样式**，隐式样式一律交基类注入。
    /// 取不到键时静默跳过（独立 harness 未并键板不影响开窗）。
    /// HJVision 键表（与 ShellStyles.xaml 的 KxDialog*Implicit 键对应）：
    /// "KxDialogButtonImplicit,KxDialogComboImplicit,KxDialogTextBoxImplicit,
    ///  KxDialogPasswordImplicit,KxDialogGridImplicit,KxDialogListImplicit,KxGroupBoxImplicit"
    /// </summary>
    public static string? ImplicitStyleKeys { get; set; } = null;

    /// <summary>
    /// 弹窗默认字体族（缺省 null=不动字体，CureLine 用 WPF 缺省）。HJVision=
    /// "Microsoft YaHei UI, 微软雅黑"（与老 Designer 全表一致，FontSize 12）。
    /// </summary>
    public static string? FontFamily { get; set; } = null;

    /// <summary>弹窗默认字号（缺省 null=不动）。HJVision=12（9pt≈12px 与老 Designer 一致）。</summary>
    public static double? FontSize { get; set; } = null;

    /// <summary>
    /// 标题条系统钮（—/▢/×）统一宽度（缺省 44=CureLine ✕ 口径）。HJVision=40
    /// （SunnyTitleBar 三钮 40 宽口径，44 会把标题文字区右移 12px，像素目检必现）。
    /// 高度始终=标题条高（CaptionHeight），只参数化宽度。
    /// </summary>
    public static double SysButtonWidth { get; set; } = 44;

    /// <summary>
    /// 标题条 ✕ 关闭钮字重（缺省 Normal=CureLine 口径）。HJVision=Bold
    /// （原 SunnyCloseButton FontSize 14 Bold 口径）。
    /// </summary>
    public static FontWeight CloseFontWeight { get; set; } = FontWeights.Normal;

    /// <summary>
    /// 弹窗是否进任务栏（V1.10.4 / V2.7.4 起缺省 <b>false</b>：任务栏只留主窗一个图标）。
    /// <para>【为什么缺省变了】弹窗进任务栏会抢焦点位，用户从其它应用切回本软件时
    /// 看到一串同名图标、点哪个都可能只露出半个界面。关掉之后"切回应用弹窗回前台"
    /// 由 owned window 语义实现（见 <see cref="AttachDialogOwner"/>），不靠 TopMost
    /// （TopMost 会压住任务栏/其它应用，截图工具拿不到焦点）。
    /// 口径常量在 <see cref="KxDialogWindowPolicy.DialogShowsInTaskbar"/>，两栈同源。</para>
    /// <para>HJVision 原本就显式设 false（老版子窗口径），行为零变化；
    /// CureLine 从"进任务栏"变为"只留主窗"，这正是 2026-12 用户明确要求的口径。</para>
    /// </summary>
    public static bool ShowInTaskbar { get; set; } = KxDialogWindowPolicy.DialogShowsInTaskbar;

    /// <summary>
    /// 弹窗创建时是否自动挂到 <c>Application.Current.MainWindow</c> 名下
    /// （V1.10.4 / V2.7.4 新增，缺省 <b>true</b>）。
    /// <para>【干什么】WPF 模态弹窗若没有 Owner，从其它应用切回本软件时它不会跟着
    /// 主窗回到前台（实测：主窗到前面、弹窗被盖住，得 Alt+Tab 找）。挂上 Owner 之后
    /// owned window 自动在 owner 之上，切回即见弹窗。</para>
    /// <para>【实现】<see cref="ChromeDialogWindow"/> 构造里仅在 <c>Owner == null</c>
    /// 时补挂：宿主在 XAML / <c>ShowDialog(owner)</c> 显式指定的 owner 优先，绝不覆盖。
    /// MainWindow 就是自己、尚未 Loaded、或独立 harness 无 Application 时静默跳过。</para>
    /// <para>独立工具窗/无主窗宿主不受影响；确有不希望被挂的宿主设 false。</para>
    /// </summary>
    public static bool AttachDialogOwner { get; set; } = true;

    /// <summary>
    /// 弹窗启动定位（缺省 Manual=不动=CureLine 现状）。HJVision=CenterScreen：
    /// 所有新窗体屏幕居中（与老版一致——老各子窗 Show 时落屏幕中央，不跟主窗
    /// 相对；CenterOwner 在主窗偏角时会把小窗带偏，统一 CenterScreen）。
    /// </summary>
    public static WindowStartupLocation StartupLocation { get; set; } = WindowStartupLocation.Manual;

    /// <summary>
    /// 取像舞台（KxImageStage）扫描光带动效总闸（缺省 true=开）。宿主可一键关全局动效
    /// （工控低配机/分层窗软件渲染性能受限场景兜底）；实例级另有 ScanEnabled DP，
    /// 有效开关 = 本总闸 && ScanEnabled && IsVisible。宿主启动期赋值一次（静态只读口径）。
    /// </summary>
    public static bool EnableStageScanMotion { get; set; } = true;

    /// <summary>
    /// 弹窗屏幕适配总闸（V2.6.0 新增，缺省 **false=现有宿主现状一字不变**）。
    /// 开启后 ChromeDialogWindow 派生窗在首次显示前自动走 KxScreenFit.FitDialog：
    /// 窗口比所在屏工作区大时等比缩小（下限 KxScreenFit.MinScale=0.80）+ 内容槽跟随
    /// 缩放（标题条/窗钮不缩）+ 呈现后夹紧；窗口放得下时零变换、像素级排版不变。
    /// HJVision=true：现场 1366×768 / 1024×768 工控机上数据中心/存图浏览/流程编辑等
    /// 弹窗超出屏幕——底部"保存/确定"被裁、右侧列看不见（WinForms 原版 V4.4.456 同诉求，
    /// 口径见 KxScreenFit 类头）。单个窗口要退出适配：派生类 override
    /// UseAutoFitDialog => false（已有自己的自适应体系的窗，防双重缩放）。
    /// 宿主启动期赋值一次（App.OnStartup，与其它常量同段）。
    /// </summary>
    public static bool AutoFitToScreen { get; set; } = false;
}
