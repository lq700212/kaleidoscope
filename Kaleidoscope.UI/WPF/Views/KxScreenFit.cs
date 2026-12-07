// =========================================================================
// KxScreenFit：弹窗屏幕适配（L1 窗体尺寸）统一入口（V2.6.0，宿主 HJVision-WPF 反哺）
//
// 【宿主 UI 开工必读（AI Agent 通用路标）】宿主写任何弹窗/控件前，先读
//   Kaleidoscope.UI/README.md 的「控件复用索引（按场景查）」——本类是"弹窗在小屏
//   工控机上超出屏幕"这一场景的库内标准解，禁止各窗自己写缩放/夹屏逻辑。
//
// 【口径来源】宿主 HJVision WinForms 原版 V4.4.456 的 SubClass/UiLayout.cs
//   （现场 1366×768 / 1024×768 工控机上多个配置弹窗超出屏幕——底部"保存/确定"
//   按钮被裁、右侧列看不见；根因是控件按 96DPI 绝对像素设计，屏幕一放不下就没救）。
//   常量一字未动照搬：
//     MinScale=0.80（字体 9pt→7.2pt 仍可读，再小现场投诉看不清）
//     MaxScale=1.25（allowUpscale 档的放大上限）
//     ScreenMargin=0.02（屏幕四周留白，给任务栏/DWM 阴影/标题栏留余量）
//
// 【三层模型（与原版同构，缺一不可；WPF 侧各层的载体不同）】
//   L1 窗体尺寸：本类 FitDialog——窗口整体不超出屏幕工作区（小屏等比缩小、大屏保持
//      1:1、显示后夹紧）。本文件只管这一层。
//   L2 内容布局：ChromeDialogWindow 骨架——窗口缩小时内容槽挂 LayoutTransform 等比
//      缩放（标题条/窗钮固定像素不缩，对应原版"Sunny 35px 标题栏不随 form.Scale"）；
//      窗口拉大时内容按 Grid 行列自然跟随（WPF 原生能力，不需要原版的 TableLayoutPanel）。
//   L3 滚动兜底：内容区自身的 ScrollViewer/DataGrid 滚动（缩到 MinScale 仍放不下时
//      内容不被硬裁）——由各窗内容自己负责，库不管。
//
// 【调用时机（对应原版 ThemeDialogForm.OnLoad 统一调用）】
//   ChromeDialogWindow 派生窗：KxShellDefaults.AutoFitToScreen=true 时基类在
//   OnSourceInitialized（句柄已建、ShowWindow 之前）自动调 FitDialog，**子类零改动**；
//   已有自己的屏幕自适应体系的窗 override UseAutoFitDialog => false 关掉（否则双重缩放）。
//   不继承基类的窗：自己调一次 KxScreenFit.FitDialog(this)（只缩窗口尺寸，内容自理）。
//
// 【四条红线（与原版一致，违反必出回归）】
//   1. FitDialog 每个窗口实例只生效一次（ConditionalWeakTable 记状态，重复调用幂等）；
//      已显示后再调不会"在用户手工调过的尺寸上再缩一次"。
//   2. 禁止订阅 SizeChanged/LocationChanged 反复调 FitDialog——有幂等闸也不会指数放大，
//      但白费一次布局；跨屏/DPI 运行中变化不做重适配（原版同样不做）。
//   3. 设计基准取第一次调用时的尺寸（Width/Height 本地值；SizeToContent 管理的方向
//      现场量一遍内容拿 DesiredSize），绝不拿"已缩小的尺寸"当基准。
//   4. 原有 Min/Max 约束按比例还原；原来没设的保持不设——硬塞一个设计尺寸地板会把
//      "按内容收缩窗口"的窗顶死。
//
// 【可测性】WorkingAreaOverride 可注入（回归探针/目检 harness 注入 1366×728 假工作区，
//   不需要真把显示器切到 1366×768）；生产代码不设，走真实屏幕。
//
// 【线程】UI 线程调用（WPF 常规纪律）。
// =========================================================================

using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Kaleidoscope.UI.Views;

public static class KxScreenFit
{
    /// <summary>最小缩放比例（0.80 = 字体 9pt→7.2pt，仍可读；再小现场会投诉看不清）。</summary>
    public const double MinScale = 0.80;

    /// <summary>最大缩放比例（默认只缩不放；allowUpscale 档用来限制最多放 25%）。</summary>
    public const double MaxScale = 1.25;

    /// <summary>屏幕四周留白比例（2%：给任务栏、DWM 阴影、标题栏留余量）。</summary>
    public const double ScreenMargin = 0.02;

    /// <summary>
    /// 工作区注入口（探针/目检 harness 用）：非 null 时 WorkingArea 直接返回它的结果
    /// （DIP 矩形，屏幕坐标）。生产代码保持 null=真实屏幕。
    /// 例：KxScreenFit.WorkingAreaOverride = _ => new Rect(0, 0, 1366, 728);
    /// </summary>
    public static Func<Window, Rect>? WorkingAreaOverride { get; set; }

    /// <summary>按窗口实例保存适配状态；ConditionalWeakTable 不阻止窗口被 GC 回收。</summary>
    private sealed class FitState
    {
        /// <summary>第一次 FitDialog 时的设计尺寸（DIP）。</summary>
        public Size Design;
        /// <summary>已应用的比例（1=未缩放/原尺寸）。</summary>
        public double AppliedScale = 1.0;
        /// <summary>FitDialog 已生效过（幂等闸：只认第一次）。</summary>
        public bool FitDone;
        /// <summary>是否已挂 ContentRendered 夹紧钩子（防重复订阅）。</summary>
        public bool ClampHooked;
    }

    private static readonly ConditionalWeakTable<Window, FitState> _states = new ConditionalWeakTable<Window, FitState>();

    /// <summary>
    /// 取窗口所在屏的工作区（DIP，屏幕坐标）：Owner 所在屏 → 自身所在屏 → 鼠标所在屏
    /// → 主屏兜底（选屏策略见 KxShellInterop.TryGetWorkingArea）。
    /// 绝不写死主屏——双屏下弹窗跟随主窗所在屏。
    /// </summary>
    public static Rect WorkingArea(Window window)
    {
        if (WorkingAreaOverride != null)
        {
            try
            {
                Rect injected = WorkingAreaOverride(window);
                if (injected.Width > 0 && injected.Height > 0) return injected;
            }
            catch { /* 注入口异常按未注入处理，走真实屏幕 */ }
        }
        try
        {
            IntPtr hwnd = window != null ? new WindowInteropHelper(window).Handle : IntPtr.Zero;
            IntPtr owner = (window != null && window.Owner != null)
                ? new WindowInteropHelper(window.Owner).Handle
                : IntPtr.Zero;
            if (KxShellInterop.TryGetWorkingArea(hwnd, owner, out KxShellInterop.RECT rc))
            {
                double dpi = DpiScale(window);
                return new Rect(rc.left / dpi, rc.top / dpi,
                    (rc.right - rc.left) / dpi, (rc.bottom - rc.top) / dpi);
            }
        }
        catch { /* 枚举屏幕失败不阻断窗口打开，走主屏兜底 */ }
        return SystemParameters.WorkArea;
    }

    /// <summary>
    /// 纯函数：给定工作区与设计尺寸，算出"两个方向都放得下"的等比缩放系数。
    /// 取宽、高两个方向比例的较小者；结果钳制在 [MinScale, MaxScale]。
    /// 无副作用，回归探针可直接调用断言（1024/1366/1920/2560 四档）。
    /// </summary>
    public static double ScaleFor(Rect workingArea, Size design)
    {
        if (design.Width <= 0 || design.Height <= 0) return 1.0;
        double usableW = Math.Max(1.0, workingArea.Width * (1.0 - ScreenMargin * 2.0));
        double usableH = Math.Max(1.0, workingArea.Height * (1.0 - ScreenMargin * 2.0));
        double fit = Math.Min(usableW / design.Width, usableH / design.Height);
        if (double.IsNaN(fit) || double.IsInfinity(fit)) fit = 1.0;
        return Math.Max(MinScale, Math.Min(MaxScale, fit));
    }

    /// <summary>
    /// 查询某窗口已应用的自适应比例（1=未缩放/原尺寸；尚未调用过 FitDialog 也返回 1）。
    /// 供"自己按设计像素排布动态控件"的窗换算尺寸常量，避免窗口缩了、按旧像素排的
    /// 控件溢出（原版 mFormScanImageViewer 的缩略图 tile 常量即此用法）。
    /// </summary>
    public static double GetAppliedScale(Window window)
    {
        if (window == null) return 1.0;
        return _states.TryGetValue(window, out FitState st) ? st.AppliedScale : 1.0;
    }

    /// <summary>
    /// 弹窗尺寸适配（L1）——在窗口设计尺寸定型之后、首次显示之前调用一次
    /// （ChromeDialogWindow 派生窗由基类 OnSourceInitialized 统一调，无需重复写）。
    ///
    /// 行为：
    ///   ① 记录当前尺寸为设计基准（后续调用直接返回，杜绝重复缩放）；
    ///   ② 按窗口所在屏的工作区算缩放比；默认**只缩不放**（大屏上保持 1:1 像素级排版，
    ///      小屏上等比缩小到 MinScale 为止）；
    ///   ③ 缩窗口尺寸 + 让内容等比缩放，原有 Min/Max 约束按比例还原；
    ///   ④ 缩完按原矩形中心重新定位并夹进工作区（CenterScreen/CenterOwner 的居中是在
    ///      创建窗口那一刻按旧尺寸算的，缩放后不重定位会偏左上）；
    ///   ⑤ 挂一次性 ContentRendered 钩子再做一次真实夹紧（对应原版 Shown 钩子：兜底
    ///      运行时把窗口撑高/多屏切换后落在屏外）。
    /// </summary>
    /// <param name="window">目标窗口（不能为 null）。</param>
    /// <param name="allowUpscale">大屏时是否允许放大（最多 MaxScale 倍）。</param>
    public static void FitDialog(Window window, bool allowUpscale = false)
    {
        if (window == null) return;

        FitState st = _states.GetOrCreateValue(window);
        if (st.FitDone) return;                    // 幂等：只认第一次

        st.Design = GetDesignSize(window);
        st.FitDone = true;
        if (st.Design.Width <= 0 || st.Design.Height <= 0) return;

        Rect wa = WorkingArea(window);
        double fit = ScaleFor(wa, st.Design);
        double scale = allowUpscale ? fit : Math.Min(1.0, fit);

        // MinScale 是"字体可读性下限"：即使 fit 更小，也只缩到 0.8，
        // 剩下的溢出由夹紧到工作区 + 内容区自身滚动兜底（L3）。
        if (scale < MinScale) scale = MinScale;
        if (scale > MaxScale) scale = MaxScale;

        if (scale < 0.999 || scale > 1.001)
        {
            ApplyScale(window, st, scale, wa);
        }
        else
        {
            st.AppliedScale = 1.0;                 // 1:1 显示也记录已应用，防后续误调重复缩放
        }

        HookClampOnContentRendered(window, st);
    }

    /// <summary>
    /// 设计尺寸取数（原版=ClientSize，这里分三种情况）：
    ///   · Width/Height 都有本地值（绝大多数弹窗 XAML 写死）→ 直接用；
    ///   · 某方向由 SizeToContent 管理（Height=NaN）→ 现场把内容根量一遍拿 DesiredSize
    ///     （与 WPF 自己给 SizeToContent 窗算初始尺寸同一套度量，只 Measure 不 Arrange，
    ///     不会触发 HwndHost 建句柄）；
    ///   · 都拿不到 → 退回已布局的 ActualWidth/ActualHeight。
    /// </summary>
    internal static Size GetDesignSize(Window window)
    {
        double w = window.Width, h = window.Height;
        bool autoW = double.IsNaN(w) || w <= 0;
        bool autoH = double.IsNaN(h) || h <= 0;
        if ((autoW || autoH) && window.Content is FrameworkElement root)
        {
            root.Measure(new Size(
                autoW ? double.PositiveInfinity : w,
                autoH ? double.PositiveInfinity : h));
            if (autoW) w = root.DesiredSize.Width;
            if (autoH) h = root.DesiredSize.Height;
        }
        if (w <= 0) w = window.ActualWidth;
        if (h <= 0) h = window.ActualHeight;
        return new Size(w, h);
    }

    /// <summary>执行一次等比缩放：窗口尺寸 + 内容变换 + 约束还原 + 重新定位夹紧。</summary>
    private static void ApplyScale(Window window, FitState st, double scale, Rect wa)
    {
        Size design = st.Design;
        // 不随缩放走的固定像素：ChromeDialogWindow 骨架=卡片边框+投影留白+标题条
        // （标题条高度/窗钮宽度是设计常量，缩了标题字与三钮会挤在一起）；
        // 非基类窗没有骨架，固定部分=0（整体等比缩）。
        Size fixedPart = (window as ChromeDialogWindow)?.GetFixedPartSize() ?? new Size(0, 0);
        bool autoW = double.IsNaN(window.Width);
        bool autoH = double.IsNaN(window.Height);

        // 居中意图：记缩放前的窗口矩形中心（句柄未建时 WPF 创建窗口那一刻自己会按
        // 新尺寸居中，不需要这里插手）。
        bool hasRect = TryGetWindowRect(window, out Rect before);
        bool keepCenter = hasRect && window.WindowStartupLocation != WindowStartupLocation.Manual;

        // 约束按比例还原（原版口径）：原来设了的 ×scale，原来没设的保持没设。
        if (window.MinWidth > 0) window.MinWidth = Math.Max(1, Math.Round(window.MinWidth * scale));
        if (window.MinHeight > 0) window.MinHeight = Math.Max(1, Math.Round(window.MinHeight * scale));
        if (window.MaxWidth < double.PositiveInfinity && !double.IsNaN(window.MaxWidth))
            window.MaxWidth = Math.Max(1, Math.Round(window.MaxWidth * scale));
        if (window.MaxHeight < double.PositiveInfinity && !double.IsNaN(window.MaxHeight))
            window.MaxHeight = Math.Max(1, Math.Round(window.MaxHeight * scale));

        double newW = fixedPart.Width + (design.Width - fixedPart.Width) * scale;
        double newH = fixedPart.Height + (design.Height - fixedPart.Height) * scale;

        if (!autoW && window.Width > 0) window.Width = Math.Max(1, Math.Round(newW));
        if (!autoH && window.Height > 0) window.Height = Math.Max(1, Math.Round(newH));
        (window as ChromeDialogWindow)?.ApplyContentScale(scale);
        st.AppliedScale = scale;

        // 重新定位：保持原矩形中心（居中语义不变），再夹进工作区。用公式值而不是读回
        // 的窗口矩形——SizeToContent 管高的窗口此刻 HWND 还是旧高度，要等下一次布局
        // 才跟上，读回值会误判。
        if (keepCenter)
        {
            double cx = before.Left + before.Width / 2.0;
            double cy = before.Top + before.Height / 2.0;
            double x = cx - newW / 2.0;
            double y = cy - newH / 2.0;
            if (x < wa.Left) x = wa.Left;
            if (y < wa.Top) y = wa.Top;
            if (x + newW > wa.Right) x = wa.Right - newW;
            if (y + newH > wa.Bottom) y = wa.Bottom - newH;
            window.Left = Math.Round(x);
            window.Top = Math.Round(y);
        }
    }

    /// <summary>
    /// 首次呈现后夹紧到工作区（只做一次）。三个场景：
    ///   ① 缩到 MinScale 仍比工作区大（极端小屏）；
    ///   ② 多屏切换后窗口落在屏幕外；
    ///   ③ 运行时代码在显示前把窗口撑高（如按内容行数重排）。
    /// 最大化/最小化态不处理（由系统管）。对应原版 Shown 一次性钩子。
    /// </summary>
    private static void HookClampOnContentRendered(Window window, FitState st)
    {
        if (st.ClampHooked) return;
        st.ClampHooked = true;
        // 局部函数（而非匿名委托）：方法体里要引用自己来退订，匿名方法的自引用局部变量
        // 过不了 C# 的明确赋值检查（CS0165）。
        void ClampOnce(object sender, EventArgs args)
        {
            window.ContentRendered -= ClampOnce;
            try
            {
                if (window.WindowState == WindowState.Normal)
                    ClampToScreen(window, WorkingArea(window));
            }
            catch { /* 夹紧失败不影响窗口显示，保持系统默认位置 */ }
        }
        window.ContentRendered += ClampOnce;
    }

    /// <summary>
    /// 把窗口压进指定工作区：尺寸超过工作区时先缩到工作区大小（不做等比，L1 已做等比），
    /// 再保证左上角不越界、右下角不出屏。纯几何，无递归、无事件订阅。
    /// </summary>
    public static void ClampToScreen(Window window, Rect workingArea)
    {
        if (window == null || workingArea.Width <= 0 || workingArea.Height <= 0) return;
        if (window.WindowState != WindowState.Normal) return;
        if (!TryGetWindowRect(window, out Rect r)) return;

        double width = Math.Min(r.Width, workingArea.Width);
        double height = Math.Min(r.Height, workingArea.Height);
        if (width < r.Width - 0.5 || height < r.Height - 0.5)
        {
            // SizeToContent 管理的方向高度随内容走，直接设 Height 会被它盖掉——
            // 先改 Manual 再定尺寸（极端小屏才会走到：内容缩到 MinScale 仍比工作区高）。
            if (height < r.Height - 0.5 && window.SizeToContent != SizeToContent.Manual)
                window.SizeToContent = SizeToContent.Manual;
            if (width < r.Width - 0.5) window.Width = Math.Max(1, Math.Round(width));
            if (height < r.Height - 0.5) window.Height = Math.Max(1, Math.Round(height));
            if (!TryGetWindowRect(window, out r)) return;
            width = Math.Min(r.Width, workingArea.Width);
            height = Math.Min(r.Height, workingArea.Height);
        }

        double x = r.Left, y = r.Top;
        if (x < workingArea.Left) x = workingArea.Left;
        if (y < workingArea.Top) y = workingArea.Top;
        if (x + width > workingArea.Right) x = workingArea.Right - width;
        if (y + height > workingArea.Bottom) y = workingArea.Bottom - height;
        if (Math.Abs(x - r.Left) > 0.5 || Math.Abs(y - r.Top) > 0.5)
        {
            window.Left = Math.Round(x);
            window.Top = Math.Round(y);
        }
    }

    /// <summary>窗口矩形（DIP，屏幕坐标）；句柄未建返回 false（不触发句柄创建）。</summary>
    private static bool TryGetWindowRect(Window window, out Rect rect)
    {
        rect = Rect.Empty;
        if (window == null) return false;
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return false;
        if (!KxShellInterop.TryGetWindowRect(hwnd, out KxShellInterop.RECT rc)) return false;
        double dpi = DpiScale(window);
        rect = new Rect(rc.left / dpi, rc.top / dpi, (rc.right - rc.left) / dpi, (rc.bottom - rc.top) / dpi);
        return rect.Width > 0 && rect.Height > 0;
    }

    /// <summary>
    /// 物理像素→DIP 的换算系数（=窗口当前 DPI scale）。窗口已连到呈现源时取其所在屏
    /// DPI（PerMonitorV2 宿主跨屏正确）；未连上时 WPF 回落系统 DPI，SystemAware 宿主
    /// Win32 返回的本来就是系统 DPI 虚拟化后的坐标，除以系统 scale 同样得到 DIP。
    /// </summary>
    private static double DpiScale(Window window)
    {
        try
        {
            if (window == null) return 1.0;
            double dip = VisualTreeHelper.GetDpi(window).PixelsPerDip;
            return (double.IsNaN(dip) || dip <= 0) ? 1.0 : dip;
        }
        catch { return 1.0; }
    }
}
