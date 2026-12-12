// =========================================================================
// KxFrostForm：毛玻璃遮罩弹窗基类（V1.8.0 新增，IrisVision V2.18.40 反哺；
//               V1.10.3 起覆盖范围可收窄到"宿主应用区域"，不再恒为全屏）
//
// 【干什么】
//   继承本类即可得到一个"**背景被毛玻璃糊掉、内容浮在中央**"的模态弹窗，
//   不用再自己写截屏 / 模糊 / 背景绘制 / 淡入淡出：
//
//   ╔═══════════════════════════════════════════════════════════════╗
//   ║ 遮罩窗口（无边框 + 不可缩放）：默认整屏毛玻璃；也可只糊宿主区域 ║
//   ║ 底下界面（主窗/设置窗/任务栏）糊成磨砂玻璃：看得出结构、读不出字 ║
//   ║                                                               ║
//   ║                  ┌───────────────────────────┐                ║
//   ║                  │  子类自己的内容（居中布局） │                ║
//   ║                  │  坐标 = CenterContent(尺寸) │                ║
//   ║                  └───────────────────────────┘                ║
//   ║                                                               ║
//   ╚═══════════════════════════════════════════════════════════════╝
//
// 【【V1.10.3 重要】默认全屏 + TopMost，但宿主应尽量收窄覆盖范围】
//   全屏 TopMost 遮罩会压住任务栏和其它应用：用户点任务栏/Alt+Tab 切不出去，
//   微信截图等外部工具也拿不到焦点（IrisVision V2.18.69 用户实诉）。
//   两个入口：
//     ① `CoverOwner = 某个 Form/Control`：遮罩跟随该控件所在窗口矩形，TopMost 自动关；
//     ② `CoverBounds = 屏幕矩形`：调用方自己算（如"宿主窗口 ∪ 弹窗内容区"，防止内容
//        比宿主窗口大时被裁），同样自动关 TopMost。
//   两者都不设时保持历史全屏行为（回归探针/其它宿主零影响）。
//
// 【与 KxFrostDialog 的分工（V1.8.0 两个入口，别写重）】
//   ① 本类（KxFrostForm）：**新弹窗从零写**时继承它，遮罩 + 子类自绘内容；
//   ② KxFrostDialog（同目录另一个文件）：**已有普通 Form**（设计器窗体、FixedDialog）
//      不想改继承关系时，用 `KxFrostDialog.ShowDialog(form, owner)` 包一层——
//      它会在 form 下面垫一个毛玻璃遮罩窗口，form 本身保持原样（边框/标题栏/
//      尺寸/拖拽全部不变）。本项目所有既有弹窗走的就是这条路。
//
// 【实现时序（改截图/淡入逻辑先读）】
//   ① 构造：FormBorderStyle=None、ShowInTaskbar=false、StartPosition=Manual、
//      Bounds = Screen.FromPoint(Cursor.Position).Bounds（默认覆盖鼠标所在屏幕，
//      多屏各糊各屏；子类/调用方可改用 CoverOwner/CoverBounds 收窄）、
//      TopMost=true（默认连任务栏一起盖住；收窄覆盖范围时自动置 false）、
//      AutoScaleMode=None、Opacity=0；
//   ② 首帧截图：由 PrepareBackdrop() 完成（幂等）——KxFrost.TryCreateBackdrop 截整屏
//      → 缩小 + 盒式模糊 + 叠磨砂色 → 预放大。OnShown 会调用它；**KxFrostDialog
//      这类"遮罩 + 弹窗"场景必须由调用方在显示弹窗前先调一次**——原因见方法注释：
//      WinForms 的 Shown 在 Show() 返回后才触发，等它截图会把弹窗自己糊进背景；
//   ③ **背景刷新（V1.8.1 周期实时 → V1.8.2 默认按需）**：打开时截一张；
//      最小化恢复 / 宿主显式调用时再刷一帧。**默认不跑 300ms 定时器**——
//      周期刷新必须反复把窗口排除出屏幕捕获（WDA），代价是用户自己截图会丢窗口、
//      背景每 300ms 重绘一次看起来在闪；宿主确实需要"背景动起来"时才显式
//      `LiveRefresh = true`（详见"实时刷新"段）；
//   ④ OnPaintBackground 直接 DrawImageUnscaled 贴缓存图（每帧零插值）；
//   ⑤ 淡入：Opacity 0 → 1（FrostFade=false 可关）；
//   ⑥ 子类调 CloseWithResult(result)：先播 130ms 确认窗口期（给确认动画留时间），
//      再淡出，最后设置 DialogResult 关闭。
//
// 【实时刷新（V1.8.1 引入；V1.8.2 默认关闭周期轮询）】
//   V1.8.0 是"弹窗出现前截一次屏"的一次性快照：背景在弹窗打开期间变了（切窗口、
//   网页滚动、主界面状态灯跳）遮罩不会跟着变，看起来像贴了张旧照片。
//   V1.8.1 改为每 300ms 重截一帧（"真·实时"）；**但 V1.8.2 起默认不再周期轮询**，
//   原因（IrisVision V2.18.45 现场实诉，两条都是硬伤）：
//     ① **用户截图丢窗口**：WDA_EXCLUDEFROMCAPTURE 生效期间，Windows 截图工具
//        截不到被排除的窗口。V1.8.1 把"模糊（~95ms）"也包在排除作用域里，
//        300ms 周期下约 1/3 时间窗口对捕获不可见；两层弹窗叠加时几乎必丢——
//        用户截图只能截到上一级弹窗/主界面。
//     ② **背景闪**：多层毛玻璃遮罩各自轮询、只排除自己，A 的截图把 B 的动画
//        截进去、B 的截图又截到 A 的新背景，两层互相驱动永远不收敛（每 300ms
//        换一张背景图）；即使单层，周期性 WDA 切换 + 全屏重绘也有可见闪烁。
//   **V1.8.2 的折中**：默认只做"打开时首帧 + 恢复时补一帧"的按需刷新。
//   模态遮罩打开期间盖住整屏，背景本来就不会变；真正会变的是"最小化去操作背景、
//   再切回来"——这条路径由 KxFrostDialog 的 ResumeLiveRefresh() 处理，恢复瞬间
//   立即重截一帧，用户看到的就是最新背景（V1.8.1 当初要解决的场景仍然满足）。
//   宿主如果确实需要"打开期间也实时"（例如非全屏遮罩），显式 `LiveRefresh = true`
//   即可恢复 300ms 轮询，但要自行接受上面两条副作用。
//
//   保留的两条硬防线（开周期刷新时必须遵守）：
//   ① **不能把自己/其它毛玻璃层截进去**：截图那一瞬间用 SetWindowDisplayAffinity
//      (WDA_EXCLUDEFROMCAPTURE) 排除"本进程所有毛玻璃遮罩 + 当前弹窗"，截完立刻恢复。
//      V1.8.2 起所有 KxFrostForm / 其弹窗句柄都进**进程级共享排除表**，多层叠加
//      也互不污染；**排除作用域只包 CaptureScreen（~10ms），采样/模糊移到作用域外**，
//      把窗口对用户截图不可见的时间压到最短。
//   ② **不能卡 UI**：模糊一帧 1920×1080 实测 ~95ms，直接放 UI 线程会让转盘动画
//      顿成幻灯片。解法 = 截屏/采样/模糊/放大全在 Task.Run 后台线程，做完
//      BeginInvoke 回 UI 线程只做"换引用 + Invalidate"（微秒级）。
//
//   不支持 WDA_EXCLUDEFROMCAPTURE 的系统（Win7 / Win10 19041 之前）**自动退回
//   一次性快照**（LiveRefreshActive=false）——绝不能在不支持的系统上强刷，
//   否则就是递归糊自己。
//
//   帧去重：每帧截完先按 32px 步长采样（~3000 点）与上一帧比较，完全相同就跳过
//   模糊（静止场景 CPU 从 ~30% 降到 ~3%）；有变化才走完整模糊链路。
//
// 【为什么不用系统毛玻璃 API】
//   见 KxFrost.cs 头注释：DwmEnableBlurBehindWindow 在 Win8+ 退化、未文档化的
//   SetWindowCompositionAttribute 在 Win11 掉帧且对全屏 TopMost 窗口不稳定；
//   截屏 + 自算模糊跨 Win7/10/11 稳定、零依赖。实时刷新也走同一条管线，
//   "排除自身"只是截图瞬间的一个额外开关，不引入任何系统级毛玻璃依赖。

//
// 【子类接入清单】
//   ① `class MyDialog : KxFrostForm`；
//   ② 构造里用 `CenterContent(new Size(w, h))` 算内容区左上角（屏幕居中），
//      所有控件坐标 = 该偏移 + 内容区坐标；
//   ③ 需要开场动画就 override `OnFrostReady()`（截图完成、淡入前回调）；
//   ④ 关闭一律走 `CloseWithResult(DialogResult.OK/Cancel)`，别直接 `DialogResult =`；
//   ⑤ Esc/Enter 等键盘语义子类自己处理（基类不抢键盘）。
//
// 【红线】
//   ① 全屏无边框矩形窗口，**不设 Region**（圆角只属于内容卡片/控件）；
//   ② 背景图由基类独占：子类**不要**再截屏/再画背景（会互相覆盖）；
//   ③ **首帧截图必须在弹窗可见之前做**（PrepareBackdrop 的 _backdropPrepared 保证只截一次）：
//      等 OnShown 才截会截到"遮罩上方已经显示的弹窗"，白色边缘被模糊扩散成一圈光晕。
//      V1.8.1 的周期刷新帧另走一条路（捕获排除 + 后台重截；V1.8.2 起默认关闭周期模式，
//      只保留宿主显式补帧），不要把它和首帧混为一谈：
//      首帧求"干净"，补帧求"跟得上"，两者截图时机不同、都不能省；
//   ④ 截图失败（远程桌面/锁屏）返回 null，OnPaintBackground 回退纯色底，功能不受影响；
//   ⑤ 定时器与背景图由基类释放，子类 Dispose 只管自己的资源。
//
// 【背景刷新的三个死穴（改这块先读）】
//   ① **必须排除自身**：见"背景刷新"段的 KxCaptureGuard。少了这一步 = 递归糊自己；
//   ② **必须等 Opacity=1 才启动**：淡入期间是 WS_EX_LAYERED 分层窗口，捕获排除
//      对分层窗口不一定生效（见 StartLiveRefresh 注释）；
//   ③ **必须停时真的停**：最小化/关闭/屏幕外都要 Stop——关窗后还在跑的 Tick
//      会对着已销毁的句柄截屏（BeginInvokeSafe 兜住异常，但白烧 CPU）。
//   **V1.8.2 追加第 ④ 条**：默认不跑周期定时器；宿主显式打开 `LiveRefresh` 时
//   必须同时接受"用户截图可能撞上排除期""多层遮罩互相驱动"的代价（见属性注释）。
//
// 【线程】UI 线程构造与 ShowDialog；不涉及任何 IO（截屏是 GDI 同步拷贝）。
// =========================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 全屏毛玻璃遮罩弹窗基类（V1.8.0；V1.8.1 支持实时刷新；V1.8.2 默认按需刷新）。
/// <para>子类只需负责"内容区怎么画/怎么排"，背景截图、模糊、淡入淡出、关闭动画
/// 全部由本类完成。详见文件头注释的接入清单。</para>
/// </summary>
public class KxFrostForm : Form
{
    // ── 背景缓存（预放大到 ClientSize 的全屏图；OnPaintBackground 原样贴）──
    private Bitmap? _backdrop;

    // 背景是否已经"尝试生成过"（成功/失败都算）：保证只截一次，
    // 也防止 KxFrostDialog 提前截图后 OnShown 又截一次（第二次会截到弹窗自己）。
    private bool _backdropPrepared;

    // ── 背景刷新（V1.8.1 周期实时；V1.8.2 默认按需）──
    // 打开时截一张首帧；最小化恢复 / 宿主显式调用时再补一帧。
    // 只有宿主把 LiveRefresh 设为 true 才走"每 LiveRefreshIntervalMs 重截一帧"的周期模式：
    // 遮罩/弹窗排除出捕获 → 截屏 → 采样去重 → 模糊 → 回 UI 线程换图。
    // 不支持捕获排除的系统在周期模式下自动退回一次性快照。
    private readonly System.Windows.Forms.Timer _liveTimer;
    private bool _liveActive;              // 定时器是否在跑（UI 线程读写）
    private bool _livePausedByHost;        // 宿主（KxFrostDialog 最小化）主动暂停
    private bool _liveUnsupported;         // 本机不支持捕获排除 → 永久关闭实时
    private int _liveBusy;                 // Interlocked：后台帧是否在跑（防叠加）
    private int[]? _liveLastSamples;       // 上一帧采样（帧去重；null = 还没截过）
    private bool _wasMinimized;            // 上一拍是否最小化（只在"恢复"边沿补帧）
    private readonly List<IntPtr> _excludeHandles = new List<IntPtr>(); // 额外排除的窗口

    // ── 进程级共享排除表（V1.8.2）──
    // 所有 KxFrostForm 遮罩 + 它们当前的弹窗句柄都登记在这里：截图时统一排除，
    // 避免"两层毛玻璃互相截到对方"→ 每 300ms 互相驱动重绘（背景闪烁的根因）。
    // 访问一律在 lock 内（UI 线程注册/注销，后台线程 BuildExcludeHandles 读快照）。
    private static readonly List<IntPtr> SharedExcludeHandles = new List<IntPtr>();
    private static readonly object SharedExcludeLock = new object();

    // 本窗体在共享表里的句柄（句柄重建时用于替换旧值；Dispose 时注销）
    private IntPtr _sharedExcludeHandle;

    // ── 遮罩覆盖范围（V1.10.3）──
    // 默认 null = 覆盖整块屏幕（历史行为，兼容其它宿主）。
    // 设为某个控件后：遮罩矩形改为该控件所在窗口的屏幕矩形、并取消 TopMost——
    // 全屏 TopMost 遮罩会把任务栏/其它应用都压住，微信截图等外部工具拿不到焦点。
    private Control? _coverOwner;

    // 固定覆盖矩形（V1.10.3；与 _coverOwner 互斥，优先级更高）。
    private Rectangle? _coverBounds;

    // "暂时离场"时的屏幕坐标：引用共享层常量（V1.10.4 起唯一事实来源，
    // WinForms 遮罩与 WPF 侧同源），-32000 远在所有显示器布局之外。
    private const int OffscreenOffset = KxDialogWindowPolicy.OffscreenOffset;

    // ── 淡入/淡出与关闭幂等 ──
    private readonly System.Windows.Forms.Timer _fadeTimer;
    private readonly System.Windows.Forms.Timer _closeTimer;
    private int _fadeDirection;          // 1=淡入，-1=淡出，0=停
    private bool _closing;
    private DialogResult _pendingResult = DialogResult.Cancel;

    public KxFrostForm()
    {
        // 全屏无边框遮罩：窗体尺寸 = 鼠标所在屏幕，不进任务栏、不可缩放。
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;
        KeyPreview = true;
        DoubleBuffered = true;
        // 固定像素布局：子类自绘坐标与控件坐标都不缩放，避免 125% DPI 下
        // "自绘不缩放、子控件被缩放"的错位。
        AutoScaleMode = AutoScaleMode.None;
        // 兜底色（截图失败/回归探针未 Show 时用）；正常路径背景是毛玻璃缓存图。
        BackColor = KxThemeTokens.Get(KxToken.FormBg);
        StartPosition = FormStartPosition.Manual;

        // 覆盖"鼠标所在屏幕"的整个 Bounds：
        // ① 多显示器时用户正在哪块屏操作，遮罩就盖哪块；
        // ② TopMost 连任务栏一起盖住（模态遮罩的完整观感）；
        // ③ 无边框 → Bounds.Size == ClientSize，截屏/贴图没有边框差。
        Screen screen = Screen.FromPoint(Cursor.Position);
        Bounds = screen.Bounds;
        TopMost = true;

        // 构造即完全透明：ShowDialog 时先以"不可见"状态显示，OnShown 里截到
        // 的是弹出前的底层界面，截完再淡入——否则会截到弹窗自己的内容。
        Opacity = 0;

        // 淡入约 15ms×8 帧 ≈ 120ms；关闭先等 130ms（确认动画）再淡出。
        _fadeTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _fadeTimer.Tick += OnFadeTick;
        _closeTimer = new System.Windows.Forms.Timer { Interval = 130 };
        _closeTimer.Tick += OnCloseTick;

        // 周期刷新定时器：只有宿主把 LiveRefresh 设为 true 才会启动（默认按需模式不用它）。
        // 默认 300ms 一帧（背景变化半秒内可见，CPU 可接受）；间隔在
        // LiveRefreshIntervalMs 里夹紧到 120~5000ms。
        _liveTimer = new System.Windows.Forms.Timer { Interval = 300 };
        _liveTimer.Tick += OnLiveTick;
    }

    // ────────────────────────────────────────────────────────────────────
    // 对外/对子类配置
    // ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 是否启用毛玻璃背景（默认 true）。
    /// <para>关掉时窗体仍是全屏无边框遮罩，只是背景退回纯色——
    /// 用于极少数不允许截屏的环境（远程桌面/锁屏）。</para>
    /// </summary>
    public bool FrostEnabled { get; set; } = true;

    /// <summary>是否启用淡入/淡出（默认 true；关掉则直接显示/关闭）。</summary>
    public bool FrostFade { get; set; } = true;

    /// <summary>
    /// 是否启用**周期性**实时刷新（V1.8.1 引入；**V1.8.2 默认 false**）。
    /// <para>默认关闭的原因（IrisVision V2.18.45 现场实诉）：周期刷新必须反复用
    /// <c>WDA_EXCLUDEFROMCAPTURE</c> 把遮罩/弹窗排除出屏幕捕获，代价是——
    /// ① 用户自己用截图工具时窗口会从截图里消失（尤其两层弹窗叠加）；
    /// ② 背景每 300ms 换一张图，看起来一直在闪；两层遮罩还会互相截到对方、永不稳定。</para>
    /// <para>**默认的按需刷新已经覆盖真实需求**：打开时截一张首帧；通过
    /// <see cref="KxFrostDialog"/> 包装的弹窗最小化再恢复时，宿主会自动调
    /// <see cref="ResumeLiveRefresh"/> 补一帧——"去操作背景再切回来"看到的就是最新画面。</para>
    /// <para>只有宿主确实需要"弹窗打开期间背景也跟着动"时才设为 true；开启后请自行
    /// 接受上面两条副作用，并保证所有毛玻璃层都来自本类（共享排除表才能生效）。</para>
    /// </summary>
    public bool LiveRefresh { get; set; } = false;

    /// <summary>
    /// 实时刷新间隔（毫秒，默认 300，夹紧到 120~5000）。
    /// <para>太小（&lt;120）会把后台线程压满（一帧模糊 ~95ms）；太大（&gt;1000）
    /// 用户能明显看出背景"追不上"。</para>
    /// </summary>
    public int LiveRefreshIntervalMs
    {
        get => _liveTimer.Interval;
        set => _liveTimer.Interval = Math.Max(120, Math.Min(5000, value));
    }

    /// <summary>
    /// 周期刷新是否正在运行（回归探针断言用）。
    /// <para>V1.8.2 默认按需模式下恒为 false——不是故障，是刻意不跑定时器。</para>
    /// </summary>
    public bool LiveRefreshActive => _liveActive;

    /// <summary>
    /// 遮罩只覆盖的宿主控件（V1.10.3 新增；默认 null = 覆盖整块屏幕）。
    /// <para>【为什么需要】全屏遮罩 + <see cref="Form.TopMost"/> 会把任务栏和其它应用
    /// 一起压在下面：用户点任务栏/Alt+Tab 切不出去，微信截图等外部工具也拿不到焦点
    /// （IrisVision V2.18.69 用户实诉）。把遮罩收窄到"本应用窗口所在矩形"后，
    /// 背景模糊只作用于自己的界面，系统级操作完全不受影响。</para>
    /// <para>【语义】设置后：<see cref="Form.TopMost"/> 自动置 false；<see cref="Form.Bounds"/>
    /// 跟随该控件的屏幕矩形（Form 用 <see cref="Form.Bounds"/>，普通控件用
    /// <c>RectangleToScreen(ClientRectangle)</c>）；控件移动/缩放时自动同步；
    /// 控件最小化时遮罩移到屏幕外（不能 Hide——遮罩是模态弹窗的 owner，
    /// owner 隐藏会连带隐藏弹窗）。</para>
    /// <para>【调用时机】若子类的内容布局依赖 ClientSize（如 <c>CenterContent</c>），
    /// 必须在算布局之前设置，否则内容会按全屏坐标偏移。默认 null 的全屏行为不变，
    /// 现有宿主/回归探针零影响。</para>
    /// </summary>
    public Control? CoverOwner
    {
        get => _coverOwner;
        set => SetCoverOwner(value);
    }

    /// <summary>
    /// 遮罩的固定覆盖矩形（V1.10.3；屏幕坐标，优先级高于 <see cref="CoverOwner"/>）。
    /// <para>【为什么还要这个】有些弹窗的内容区比宿主窗口更大（如光环转盘 560×560
    /// 开在 470 高的配置页上）：只按宿主窗口裁剪会把底部按钮裁掉。调用方可以先算
    /// "宿主矩形 ∪ 内容矩形"再设进来，遮罩既不超过本应用太多、又能装下全部内容。</para>
    /// <para>设置后同样自动取消 <see cref="Form.TopMost"/>；为 null 时保持默认全屏行为。</para>
    /// </summary>
    public Rectangle? CoverBounds
    {
        get => _coverBounds;
        set
        {
            // 与 CoverOwner 互斥：固定矩形模式下不再跟随控件（避免两套同步互相覆盖）。
            if (_coverOwner != null)
            {
                SetCoverOwner(null);
            }

            _coverBounds = value;
            if (!value.HasValue)
            {
                return;
            }

            // 宿主模式一律取消置顶：否则即使只盖住一小块区域，窗口仍会压住
            // 任务栏/其它应用，微信截图等工具拿不到焦点。
            TopMost = false;
            if (Bounds != value.Value)
            {
                Bounds = value.Value;
            }
        }
    }

    /// <summary>
    /// 沿 <see cref="Form.Owner"/> 链把窗体上溯到最外层的应用主窗体（V1.10.5）。
    /// <para><b>为什么需要这个方法</b>：多级弹窗打开时，二级弹窗的 owner 是"一级弹窗"
    /// （更准确地说，是它下面那层毛玻璃遮罩）。如果直接拿这个宿主算覆盖矩形，
    /// 遮罩只会糊住一级弹窗那一小块，主窗体其余部分保持清晰——IrisVision V2.18.73
    /// 用户实拍"设置 → 图片存储结构窗"只有中间一块被模糊、四周整片留白，
    /// 就是这条链路造成的。</para>
    /// <para><b>实际的 Owner 链</b>：主窗 → (遮罩A) → 设置窗 → (遮罩B) → 二级弹窗。
    /// 沿 Owner 逐层上溯：二级弹窗.Owner = 遮罩B → 遮罩B.Owner = 设置窗 →
    /// 设置窗.Owner = 遮罩A → 遮罩A.Owner = 主窗 → 主窗.Owner = null（终点）。
    /// 于是覆盖矩形 = 整个应用窗口，而不是某一级弹窗的局部。</para>
    /// <para><b>返回 null 的含义</b>：链不可信——入参为空，或末端停在本库遮罩窗上
    /// （说明主窗句柄未建/已释放，遮罩没挂上 owner；此时遮罩可能正停在
    /// <see cref="OffscreenOffset"/> 离场哨兵坐标）。调用方遇到 null 必须退回
    /// "按传入宿主原样计算"的旧口径，<b>绝不能拿遮罩坐标当覆盖区域</b>。</para>
    /// </summary>
    /// <param name="form">起始窗体（可为 null）。</param>
    public static Form? ResolveRootForm(Form? form)
    {
        if (form == null)
        {
            return null;
        }

        Form current = form;
        // 防御 Owner 环：正常不会出现，上限 32 层足够覆盖任何现实调用深度。
        for (int guard = 0; guard < 32; guard++)
        {
            Form? next = current.Owner;
            if (next == null || next.IsDisposed)
            {
                break;
            }
            current = next;
        }

        // 末端是遮罩窗本身 = 主窗没挂上（KxFrostDialog 只在宿主句柄已建时设 Owner）。
        // 遮罩可能正停在屏幕外哨兵位，拿它算覆盖矩形会得到屏幕外的怪矩形。
        if (current is KxFrostForm)
        {
            return null;
        }

        return current;
    }

    private void SetCoverOwner(Control? control)
    {
        if (ReferenceEquals(_coverOwner, control))
        {
            return;
        }

        if (_coverOwner != null)
        {
            try { _coverOwner.LocationChanged -= OnCoverOwnerBoundsChanged; } catch { }
            try { _coverOwner.SizeChanged -= OnCoverOwnerBoundsChanged; } catch { }
        }

        _coverOwner = control;

        if (_coverOwner != null)
        {
            _coverOwner.LocationChanged += OnCoverOwnerBoundsChanged;
            _coverOwner.SizeChanged += OnCoverOwnerBoundsChanged;

            // 宿主模式一律取消置顶：只盖住宿主矩形还不够——TopMost 窗口即使很小，
            // 也会压住别的应用；取消后任务栏/截图工具都能正常响应。
            TopMost = false;
        }

        SyncCoverBounds();
    }

    private void OnCoverOwnerBoundsChanged(object? sender, EventArgs e)
    {
        SyncCoverBounds();
    }

    /// <summary>
    /// 把遮罩矩形同步到宿主窗口（V1.10.3）。
    /// <para>宿主最小化时移到屏幕外：遮罩是模态弹窗的 owner，直接 Hide 会连带隐藏
    /// 弹窗（Win32 owner 规则），移到屏幕外才能既让出桌面又保持 owner/模态关系。</para>
    /// </summary>
    private void SyncCoverBounds()
    {
        if (_coverOwner == null || IsDisposed)
        {
            return;
        }

        Rectangle target;
        if (_coverOwner is Form ownerForm && ownerForm.WindowState == FormWindowState.Minimized)
        {
            target = new Rectangle(
                OffscreenOffset,
                OffscreenOffset,
                Math.Max(1, Width),
                Math.Max(1, Height));
        }
        else if (_coverOwner is Form form)
        {
            // Form.Bounds 是屏幕坐标（含边框/自绘标题栏），正好等于用户看到的窗口轮廓。
            target = form.Bounds;
        }
        else
        {
            // 子控件：只覆盖它的可视矩形（不含父窗体其它区域）。
            target = _coverOwner.RectangleToScreen(_coverOwner.ClientRectangle);
        }

        if (target.Width <= 0 || target.Height <= 0)
        {
            return;
        }

        // 幂等：位置/尺寸没变就不赋值（重复赋同一 Bounds 会多一次重绘）。
        if (Bounds != target)
        {
            Bounds = target;
        }
    }


    /// <summary>
    /// 注册"要和遮罩一起排除出捕获"的窗口（V1.8.1，KxFrostDialog 专用）。
    /// <para>【为什么需要】遮罩下面还压着一个弹窗（独立 Form）时，只排除遮罩不够——
    /// 弹窗也会被截进背景，于是每帧"背景 = 模糊(背景 + 弹窗)"，几十帧后弹窗轮廓
    /// 会变成一团越来越重的白雾。必须把它的句柄一起排除。</para>
    /// <para>V1.8.2 起共享排除表已覆盖"所有 KxFrostForm 遮罩"，本方法继续负责
    /// "遮罩自己关联的那一个普通弹窗"（普通 Form 不继承本类、不会自动进共享表）。</para>
    /// </summary>
    public void RegisterExcludedWindow(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return;
        if (!_excludeHandles.Contains(handle))
        {
            _excludeHandles.Add(handle);
        }
    }

    /// <summary>取消注册（弹窗已关闭时调用；句柄失效也无害）。</summary>
    public void UnregisterExcludedWindow(IntPtr handle)
    {
        if (handle == IntPtr.Zero) return;
        _excludeHandles.Remove(handle);
    }

    /// <summary>
    /// 暂停背景刷新（宿主最小化弹窗时调，避免后台空转烧 CPU）。
    /// <para>与 <see cref="ResumeLiveRefresh"/> 成对使用；未启动时调用也安全。</para>
    /// <para>【为什么宿主最小化要暂停】KxFrostDialog 在弹窗最小化时会把遮罩移到
    /// 屏幕外（-32000,-32000，绝不能 Hide——owner 隐藏会连带隐藏弹窗）。遮罩已经
    /// 不可见，继续截屏纯属浪费；而且最小化期间用户正是在操作背景，
    /// 恢复时一次性刷新即可。</para>
    /// </summary>
    public void SuspendLiveRefresh()
    {
        _livePausedByHost = true;
        StopLiveTimer();
    }

    /// <summary>
    /// 恢复背景刷新（宿主恢复显示弹窗时调）：立即补一帧，不等下一个间隔。
    /// <para>最小化期间背景可能已经变了（用户关了网页/切了窗口），
    /// 恢复瞬间必须立刻重算，否则用户第一眼看到的还是旧背景。
    /// **这是默认按需模式下"背景跟随变化"的唯一补帧入口。**</para>
    /// </summary>
    public void ResumeLiveRefresh()
    {
        if (!_livePausedByHost) return;

        _livePausedByHost = false;
        // 强制下一帧重算：暂停期间背景可能已变，沿用旧采样会误判"没变化"。
        _liveLastSamples = null;

        // 周期刷新开着才重启定时器；默认按需模式（LiveRefresh=false）不回退到轮询。
        if (LiveRefresh)
        {
            StartLiveRefresh();
        }

        // 【V1.8.2 关键】不管周期开关如何，恢复瞬间都补一帧：
        // 这是默认模式下"最小化去操作背景、再切回来看到最新画面"的唯一入口，
        // 也是 V1.8.1 当初要解决的场景（只是不再每 300ms 轮询）。
        RefreshLiveFrameNow();
    }

    /// <summary>
    /// 立即刷新一帧背景（不等定时器；上一帧还在跑时自动跳过）。
    /// <para>V1.8.2 起不再要求周期刷新已启动：默认按需模式（<see cref="LiveRefresh"/>=false）
    /// 下，宿主在"恢复显示/需要强制重算"时也可以直接调本方法。</para>
    /// <para>窗口未显示、淡入中（<c>Opacity&lt;1</c>）时自动忽略：分层窗口的捕获排除
    /// 不可靠，而且此时首帧快照还没完成。</para>
    /// </summary>
    public void RefreshLiveFrameNow()
    {
        CaptureLiveFrame(force: true);
    }

    /// <summary>是否已进入关闭流程（子类拦重复点击/重复关闭用）。</summary>
    public bool IsFrostClosing => _closing;

    /// <summary>
    /// 毛玻璃参数（默认 = 库内实拍定档：2× 缩图 + 半径 3 + 2 轮 +
    /// 浅色 α90 / 深色 α100）。
    /// <para>宿主有自己的主题系统时 override 本属性即可（如
    /// <c>KxFrostOptions.ForTheme(MyAppTheme.IsDark)</c>），库不依赖宿主主题类型。</para>
    /// </summary>
    protected virtual KxFrostOptions FrostOptions =>
        KxFrostOptions.ForTheme(KxThemeTokens.IsDark);

    /// <summary>
    /// 计算内容区在屏幕上的居中左上角：所有子控件坐标 = 本偏移 + 内容区坐标。
    /// <para>屏幕比内容区小时夹到 0，宁可溢出也不出现负坐标。</para>
    /// </summary>
    protected Point CenterContent(Size contentSize)
    {
        return new Point(
            Math.Max(0, (ClientSize.Width - contentSize.Width) / 2),
            Math.Max(0, (ClientSize.Height - contentSize.Height) / 2));
    }

    // ────────────────────────────────────────────────────────────────────
    // 生命周期：截图 → 通知子类 → 淡入
    // ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 句柄创建后登记进进程级共享排除表（V1.8.2）。
    /// <para>句柄可能因 WinForms 内部重建（RecreateHandle）变化，这里统一走
    /// <see cref="RegisterSharedExcludeHandle"/> 做"旧值替换"，不会在表里留幽灵句柄。</para>
    /// </summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RegisterSharedExcludeHandle();
    }

    /// <summary>句柄销毁前从共享表注销（防止后台截图继续对一个已失效句柄调 Win32）。</summary>
    protected override void OnHandleDestroyed(EventArgs e)
    {
        UnregisterSharedExcludeHandle();
        base.OnHandleDestroyed(e);
    }

    protected override void OnShown(EventArgs e)
    {
        // V1.10.3：显示前再同步一次宿主矩形（构造到显示之间宿主可能被移动/还原）。
        // 必须在 PrepareBackdrop 之前——截图区域就是 Bounds，晚了会截错范围。
        SyncCoverBounds();

        base.OnShown(e);

        // 截图只做一次：KxFrostDialog 可能在 Show() 返回后、弹窗显示前已经调过
        // PrepareBackdrop（那时屏幕干净）；这里再调是幂等空操作。
        PrepareBackdrop();

        // 截图完成、背景已就绪：子类在这里启动自己的开场动画/焦点。
        OnFrostReady();

        if (FrostFade)
        {
            _fadeDirection = 1;
            _fadeTimer.Start();
        }
        else
        {
            Opacity = 1;
            // 不淡入 → 已完全不透明（非分层窗口），可以立刻开实时刷新。
            StartLiveRefresh();
        }
    }

    /// <summary>
    /// 立即生成毛玻璃背景（幂等：只截一次，失败也不重试）。
    /// <para>【为什么公开】WinForms 的 <see cref="Form.Shown"/> 事件在
    /// <see cref="Form.Show()"/> 返回之后才触发（本库实测：Show() 返回时 Opacity=0、
    /// Shown 尚未触发，下一次消息泵才触发）。KxFrostDialog 的流程是
    /// "遮罩 Show() → 立刻显示弹窗"，如果等 OnShown 再截图，弹窗已经在屏幕上，
    /// 白色边缘会被模糊半径向外扩散成一圈亮色光晕（看起来像给弹窗加了阴影）。
    /// 调用方在显示弹窗前主动调本方法，截到的就是"弹窗出现之前"的干净界面。</para>
    /// </summary>
    public void PrepareBackdrop()
    {
        if (_backdropPrepared)
        {
            return;
        }

        // 先置位再截图：远程桌面/锁屏下截图每次都会失败，重试只会让弹窗打开变慢；
        // 失败时 OnPaintBackground 回退纯色底，观感降级但功能不受影响。
        _backdropPrepared = true;

        if (FrostEnabled)
        {
            CaptureBackdrop();
        }
    }

    /// <summary>
    /// 截整屏 → 缩小 + 盒式模糊 + 叠磨砂色 → 预放大到 ClientSize，存入 _backdrop。
    /// <para>失败（远程桌面/锁屏/权限）返回 null，OnPaintBackground 回退纯色。</para>
    /// </summary>
    protected virtual void CaptureBackdrop()
    {
        Bitmap? old = _backdrop;
        _backdrop = KxFrost.TryCreateBackdrop(this, FrostOptions);
        if (old != null)
        {
            try { old.Dispose(); } catch { }
        }
        Invalidate(true);
    }

    /// <summary>
    /// 背景截图完成、淡入开始前的回调（子类启动开场动画/设置焦点用）。
    /// </summary>
    protected virtual void OnFrostReady()
    {
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // _backdrop 已由 KxFrost 预放大到 ClientSize：直接 Unscaled 贴，
        // 每帧零插值（子控件动画时父背景可能被频繁重绘）。
        if (_backdrop != null)
        {
            e.Graphics.DrawImageUnscaled(_backdrop, Point.Empty);
            return;
        }

        // 兜底（截图失败 / 回归探针未 Show）：纯色底，功能不受影响。
        e.Graphics.Clear(BackColor);
    }

    // ────────────────────────────────────────────────────────────────────
    // 背景刷新（V1.8.1 周期实时；V1.8.2 默认按需）
    // ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 启动周期刷新（幂等）。以下几种情况**故意不启动**：
    /// <para>① <see cref="LiveRefresh"/>=false / 毛玻璃关闭 / 本机不支持捕获排除；</para>
    /// <para>② 宿主已暂停（最小化）；</para>
    /// <para>③ **窗口还没完全显示**：<c>Opacity &lt; 1</c> 时 WinForms 给窗体加
    /// WS_EX_LAYERED（分层窗口），而 WDA_EXCLUDEFROMCAPTURE 对分层窗口不一定生效——
    /// 一旦不生效就会把半透明的遮罩自己截进背景、递归糊成一团白雾。所以必须等
    /// 淡入结束（Opacity=1、WinForms 摘掉分层样式）后再开。</para>
    /// </summary>
    private void StartLiveRefresh()
    {
        if (!LiveRefresh || !FrostEnabled) return;
        if (_liveUnsupported || _livePausedByHost) return;
        if (IsDisposed || Disposing) return;
        if (!Visible || Opacity < 0.999) return;
        if (WindowState == FormWindowState.Minimized) return;

        if (_liveActive) return;
        _liveActive = true;
        try { _liveTimer.Start(); } catch { _liveActive = false; }
    }

    /// <summary>停止周期刷新定时器（不清采样：恢复后还能靠采样判断"没变化"省一次模糊）。</summary>
    private void StopLiveTimer()
    {
        if (!_liveActive) return;
        _liveActive = false;
        try { _liveTimer.Stop(); } catch { }
    }

    /// <summary>
    /// 本机不支持"捕获排除"时的降级：永久关闭周期刷新，保留首帧快照。
    /// <para>【红线】绝不能在不支持的系统上继续强刷——每帧都会把上一帧的毛玻璃
    /// 结果再糊进新背景，几十帧后整屏变成纯白。</para>
    /// </summary>
    private void DisableLiveRefreshUnsupported()
    {
        if (_liveUnsupported) return;
        _liveUnsupported = true;
        StopLiveTimer();
    }

    /// <summary>
    /// 把自己的窗口句柄登记进进程级共享排除表（V1.8.2）。
    /// <para>【为什么是静态表】毛玻璃层可能叠两层甚至三层（主界面 → 窗口点位配置遮罩 →
    /// 光环转盘遮罩），每层各自截图时如果只排除"自己"，就会把另一层的毛玻璃/动画截进
    /// 背景；两层互相驱动、帧帧都不同，观感就是背景一直在闪。共享表让任意一层截图时
    /// 本进程所有毛玻璃遮罩都暂时对捕获不可见，各层截到底层是同一张干净画面。</para>
    /// <para>只在"确实要截图"（<see cref="LiveRefresh"/>=true 或宿主显式补帧）时才真正
    /// 用到这张表；默认按需模式下它只是登记，不产生任何周期副作用。</para>
    /// </summary>
    private void RegisterSharedExcludeHandle()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        IntPtr handle = Handle;
        if (handle == IntPtr.Zero)
        {
            return;
        }

        lock (SharedExcludeLock)
        {
            // 句柄重建：先把旧值摘掉，避免表里残留一个已销毁的窗口。
            if (_sharedExcludeHandle != IntPtr.Zero && _sharedExcludeHandle != handle)
            {
                SharedExcludeHandles.Remove(_sharedExcludeHandle);
            }

            if (!SharedExcludeHandles.Contains(handle))
            {
                SharedExcludeHandles.Add(handle);
            }

            _sharedExcludeHandle = handle;
        }
    }

    /// <summary>从进程级共享排除表注销自己的句柄（幂等；重复调用安全）。</summary>
    private void UnregisterSharedExcludeHandle()
    {
        lock (SharedExcludeLock)
        {
            if (_sharedExcludeHandle != IntPtr.Zero)
            {
                SharedExcludeHandles.Remove(_sharedExcludeHandle);
                _sharedExcludeHandle = IntPtr.Zero;
            }
        }
    }

    /// <summary>
    /// 组装本次截图要排除的句柄：本窗体 + **进程级共享表（所有毛玻璃遮罩/弹窗）**
    /// + 宿主注册的弹窗。
    /// <para>【V1.8.2 为什么要共享表】两层毛玻璃叠加（窗口点位配置 → 光环转盘）时，
    /// 外层截图如果不排除内层遮罩，就会把内层的动画/背景截进自己的背景；内层同理，
    /// 两层互相驱动、帧帧都不同，肉眼看到的就是背景一直闪。
    /// 共享表让"任意一层截图时，本进程所有毛玻璃窗口都对捕获不可见"，
    /// 每层截到的都是同一个干净底层 → 帧去重生效、画面稳定。</para>
    /// </summary>
    private IntPtr[] BuildExcludeHandles()
    {
        var list = new List<IntPtr>(_excludeHandles.Count + 4);

        void AddUnique(IntPtr h)
        {
            if (h != IntPtr.Zero && !list.Contains(h))
            {
                list.Add(h);
            }
        }

        if (IsHandleCreated)
        {
            AddUnique(Handle);
        }

        // 先拷贝共享表快照（后台线程只读这份快照，不长时间持有锁）。
        lock (SharedExcludeLock)
        {
            for (int i = 0; i < SharedExcludeHandles.Count; i++)
            {
                AddUnique(SharedExcludeHandles[i]);
            }
        }

        for (int i = 0; i < _excludeHandles.Count; i++)
        {
            AddUnique(_excludeHandles[i]);
        }

        return list.ToArray();
    }

    /// <summary>
    /// 截一帧背景（UI 线程取参数 → 后台截屏/采样/模糊 → 回 UI 换图）。
    /// <para>【为什么整个链路都在后台】1920×1080 一帧模糊实测 ~95ms，放 UI 线程会让
    /// 子类动画（如转盘惯性）顿成幻灯片。UI 线程只在最后"换引用 + Invalidate"。</para>
    /// <para>【V1.8.2 排除作用域只包截屏】见方法内注释：模糊移到作用域外，
    /// 窗口对用户截图不可见的时间从 ~100ms 压到 ~10ms。</para>
    /// </summary>
    /// <param name="force">true = 跳过去重强制重算（恢复/显式刷新）；false = 静止帧跳过模糊。</param>
    private void CaptureLiveFrame(bool force)
    {
        if (IsDisposed || Disposing || _closing) return;
        if (!FrostEnabled) return;

        // 未显示 / 淡入中（Opacity<1）不截：
        // ① 分层窗口（WS_EX_LAYERED）下 WDA 排除不一定生效，会把自己糊进背景；
        // ② 此时首帧快照还没完成（或即将完成），再截一帧纯属浪费。
        if (!Visible || Opacity < 0.999) return;

        // 重入保护：上一帧还没跑完（背景剧烈变化 + 机器慢）就跳过这一拍，
        // 绝不排队叠加（排队会让延迟越积越大、CPU 越跑越满）。
        if (Interlocked.CompareExchange(ref _liveBusy, 1, 0) != 0) return;

        Rectangle bounds = Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            Interlocked.Exchange(ref _liveBusy, 0);
            return;
        }

        // 下面这些都在 UI 线程取值，后台线程只用值副本（不碰控件属性）。
        KxFrostOptions options = FrostOptions;
        IntPtr[] handles = BuildExcludeHandles();
        int[]? lastSamples = force ? null : _liveLastSamples;
        Size targetSize = bounds.Size;

        Task.Run(() =>
        {
            Bitmap? backdrop = null;
            Bitmap? shot = null;
            int[]? samples = null;
            bool unsupported = false;

            try
            {
                // 【V1.8.2 红线：排除作用域只包"截屏"这一下】
                // V1.8.1 把采样 + 模糊（~95ms）也包在 using 里，窗口每次都有
                // ~100ms 对用户截图不可见（300ms 周期下约 1/3 时间截不到弹窗）。
                // 截完立即恢复 WDA，后续计算都在"窗口对捕获可见"的状态下做。
                using (KxCaptureGuard.Scope scope = KxCaptureGuard.Exclude(handles))
                {
                    if (!scope.Active)
                    {
                        // 本机不支持 WDA_EXCLUDEFROMCAPTURE（Win7/旧 Win10）→ 降级。
                        unsupported = true;
                        return;
                    }

                    shot = KxFrost.CaptureScreen(bounds);
                }

                if (shot == null)
                {
                    return;
                }

                // 帧去重：静止背景（绝大多数时间）只付出一次截屏 + 采样，
                // 跳过 ~95ms 的模糊，CPU 从 ~30% 降到 ~3%。
                samples = KxFrost.SamplePixels(shot, 32);
                if (!force && KxFrost.SamplesEqual(samples, lastSamples))
                {
                    samples = null;
                    return;
                }

                backdrop = KxFrost.CreateBackdropFromCapture(shot, targetSize, options);
            }
            catch
            {
                // 锁屏 / 远程桌面断开 / 会话切换：这一拍作废，下一拍自会再试。
            }
            finally
            {
                try { shot?.Dispose(); } catch { }
                Interlocked.Exchange(ref _liveBusy, 0);
            }

            if (unsupported)
            {
                BeginInvokeSafe(DisableLiveRefreshUnsupported);
                return;
            }

            if (backdrop != null)
            {
                Bitmap ready = backdrop;
                int[]? readySamples = samples;
                BeginInvokeSafe(() => ApplyLiveBackdrop(ready, readySamples));
            }
        });
    }

    /// <summary>周期刷新的一拍（仅在 <see cref="LiveRefresh"/>=true 时由定时器触发）。</summary>
    private void OnLiveTick(object? sender, EventArgs e)
    {
        if (!_liveActive) return;
        CaptureLiveFrame(force: false);
    }

    /// <summary>
    /// UI 线程换上新的背景图：旧图立即 Dispose（周期刷新/连续补帧每次换一张，
    /// 不 Dispose 会以 ~8MB/秒的速度堆积 GDI 句柄）。
    /// </summary>
    private void ApplyLiveBackdrop(Bitmap backdrop, int[]? samples)
    {
        if (IsDisposed || Disposing)
        {
            try { backdrop.Dispose(); } catch { }
            return;
        }

        _liveLastSamples = samples;

        Bitmap? old = _backdrop;
        _backdrop = backdrop;
        if (old != null)
        {
            try { old.Dispose(); } catch { }
        }
        Invalidate(true);
    }

    /// <summary>安全回 UI 线程（窗口已销毁/句柄未创建/正在关闭时静默丢弃）。</summary>
    private void BeginInvokeSafe(Action action)
    {
        try
        {
            if (IsDisposed || Disposing || !IsHandleCreated) return;
            BeginInvoke(action);
        }
        catch
        {
            // 关窗竞态（检查与投递之间句柄被销毁）：丢弃这一帧即可。
        }
    }

    // ────────────────────────────────────────────────────────────────────
    // 关闭：确认窗口期 → 淡出 → DialogResult
    // ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 请求关闭（带淡出）：第一次调用定调结果，动画期间重复调用被忽略。
    /// <para>子类关闭一律走本方法；不要直接赋 <see cref="Form.DialogResult"/>，
    /// 否则跳过淡出且可能重复关闭。</para>
    /// </summary>
    protected void CloseWithResult(DialogResult result)
    {
        if (_closing) return;

        _closing = true;
        _pendingResult = result;

        // 子类可在这里播"确定"确认动画（如转盘光环脉冲）。
        OnFrostCloseRequested(result);

        if (FrostFade)
        {
            _closeTimer.Start();
        }
        else
        {
            DialogResult = result;
        }
    }

    /// <summary>关闭请求已受理、淡出前的回调（子类播确认动画用）。</summary>
    protected virtual void OnFrostCloseRequested(DialogResult result)
    {
    }

    private void OnCloseTick(object? sender, EventArgs e)
    {
        _closeTimer.Stop();
        _fadeDirection = -1;
        _fadeTimer.Start();
    }

    private void OnFadeTick(object? sender, EventArgs e)
    {
        if (_fadeDirection > 0)
        {
            // 【红线】Form.Opacity 的合法区间是 0~1，赋超界值会抛 ArgumentException。
            // 必须先算再夹（旧写法先 += 再判断，0.98 + 0.14 = 1.12 直接抛异常）。
            double next = Opacity + 0.14;
            if (next >= 1.0)
            {
                Opacity = 1.0;
                _fadeTimer.Stop();
                // 淡入完成 = 窗口不再分层，这时才能安全地"排除自身截图"。
                StartLiveRefresh();
            }
            else
            {
                Opacity = next;
            }
        }
        else if (_fadeDirection < 0)
        {
            double next = Opacity - 0.16;
            if (next <= 0.0)
            {
                Opacity = 0.0;
                _fadeTimer.Stop();
                DialogResult = _pendingResult;
            }
            else
            {
                Opacity = next;
            }
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        // 只停不释放：Dispose(bool) 里统一释放（Close 之后 Form 必然被 Dispose，
        // 这里先 Stop 是为了让"关窗后消息循环里可能还排着的 Tick"立即失效）。
        try { _fadeTimer.Stop(); } catch { }
        try { _closeTimer.Stop(); } catch { }
        // 背景刷新必须先停：后台线程可能在下一拍才完成，回 UI 时句柄已销毁会抛异常
        // （BeginInvokeSafe 已兜住，但尽早停能省掉一次无意义的截屏+模糊）。
        StopLiveTimer();
        base.OnFormClosed(e);
    }

    /// <summary>
    /// 最小化 / 恢复的兜底（V1.8.1 引入；V1.8.2 改为只在"恢复"边沿补帧）。
    /// <para>KxFrostForm 本身不收最小化按钮，但 KxFrostDialog 的场景里"用户最小化弹窗"
    /// 时遮罩是被移到屏幕外（不是最小化状态）；本方法只兜"窗口真的被最小化"的路径，
    /// 避免在不可见状态下空转截屏。</para>
    /// <para>【为什么必须是边沿判定】默认按需模式（<see cref="LiveRefresh"/>=false）下
    /// <c>_liveActive</c> 恒为 false，若沿用"没在跑就补帧"的写法，窗体每次 Resize
    /// （构造、布局、DPI 变化）都会白截一帧全屏。改成只认"上一拍最小化、这一拍不是"
    /// 的真正恢复边沿，才符合"最小化去操作背景、切回来看最新画面"这一个真实需求。</para>
    /// </summary>
    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);

        bool minimized = WindowState == FormWindowState.Minimized;
        bool restored = _wasMinimized && !minimized;
        _wasMinimized = minimized;

        if (minimized)
        {
            StopLiveTimer();
            return;
        }

        if (!restored || _livePausedByHost)
        {
            // 非恢复边沿，或遮罩已被宿主（KxFrostDialog 最小化跟随）接管：
            // 后者的补帧由 ResumeLiveRefresh() 统一负责，这里不能重复截。
            return;
        }

        _liveLastSamples = null;
        if (LiveRefresh)
        {
            StartLiveRefresh();
        }
        RefreshLiveFrameNow();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // 句柄销毁前先摘掉共享表登记（OnHandleDestroyed 正常也会走到，
            // 但探针/异常路径可能直接 Dispose 不经过消息循环，这里双保险）。
            UnregisterSharedExcludeHandle();

            // 定时器释放必须放在这里（不能只靠 OnFormClosed）：探针/异常路径可能
            // 构造后从未 Show 就 Dispose，此时 OnFormClosed 不会触发，Timer 会
            // 留在消息循环里泄漏。Stop+Dispose 可重复调用，无需额外标志。
            try { _fadeTimer.Stop(); _fadeTimer.Dispose(); } catch { }
            try { _closeTimer.Stop(); _closeTimer.Dispose(); } catch { }
            try { _liveTimer.Stop(); _liveTimer.Dispose(); } catch { }

            // V1.10.3：退订宿主事件（宿主可能比遮罩活得久，不能留下回调引用）。
            if (_coverOwner != null)
            {
                try { _coverOwner.LocationChanged -= OnCoverOwnerBoundsChanged; } catch { }
                try { _coverOwner.SizeChanged -= OnCoverOwnerBoundsChanged; } catch { }
                _coverOwner = null;
            }

            try
            {
                if (_backdrop != null)
                {
                    _backdrop.Dispose();
                    _backdrop = null;
                }
            }
            catch { }
        }
        base.Dispose(disposing);
    }
}
