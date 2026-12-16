// =========================================================================
// KxShellInterop：窗口外壳共享构造与 Win32 互操作（V2.2.1 自两窗基类去重收拢）
//
// 【干什么】ChromeDialogWindow / ChromeBorderlessWindow 两个窗基类的公共外壳
//   能力收口到这一个静态类，杜绝"同一份逻辑两个基类各抄一份"漂移：
//   ① BuildChrome——WindowChrome 构造（CaptionHeight/缩放边参数化；
//     GlassFrameThickness=0 / CornerRadius=0 / UseAeroCaptionButtons=false
//     固定为库口径：去 DWM 玻璃帧残留、不产生视觉圆角、不叠加系统三钮）；
//   ② EnableMaximizedWorkAreaFix——WM_GETMINMAXINFO 最大化工作区修正
//     （V2.2.0 自宿主 YoloDetector v2.10.2 实测口径沉库）。
//   ③ TryGetWorkingArea / TryGetWindowRect——工作区与窗口矩形取数（V2.6.0 屏幕适配
//     给 KxScreenFit 用；选屏策略=Owner 屏→自身屏→鼠标屏，物理像素出参、DIP 换算
//     由调用方做）。Win32 结构体/P-Invoke 全库只在本文件定义一份。
//
// 【最大化红线（YoloDetector v2.10.2 实测沉淀）】
//   现象：WindowChrome 对 WM_GETMINMAXINFO 的默认处理把最大化尺寸扩到整个
//   显示器（desktop 实测最大化 bounds = 1934×1094 @(-7,-7)，屏幕 1920×1080）
//   ——底部盖住任务栏，四周探出的 7px 藏缩放热区。
//   修复：窗口过程钩子把最大化目标改写为最近显示器的**工作区**（不含任务栏），
//   handled=true 阻止 DefWindowProc 用显示器全尺寸覆盖。
//
// 【怎么用】
//   · 窗基类在构造/DP 回调里调 BuildChrome 并 SetWindowChrome；
//   · 需要修正的窗在 OnSourceInitialized 里调 EnableMaximizedWorkAreaFix
//     （钩子随 HwndSource 销毁自动失效，窗口关闭即断，无需显式移除）；
//   · 两个窗基类的开关 DP（ChromeBorderlessWindow.FixMaximizedToWorkArea
//     缺省 true=YoloDetector 红线修复；ChromeDialogWindow.FixMaximizedToWorkArea
//     缺省 false=两宿主现状不变，HJVision 诉求到了一行配置即开）。
//
// 【线程】UI 线程调用（WPF 常规纪律）。
// =========================================================================

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;

namespace Kaleidoscope.UI.Views;

public static class KxShellInterop
{
    /// <summary>
    /// 构造库口径的 WindowChrome 外壳：CaptionHeight=标题区命中高度（顶栏空白
    /// 即"标题区"——拖动/双击最大化/贴边分屏），ResizeBorderThickness=边缘缩放
    /// 热区宽（0=不可缩放），GlassFrameThickness=0（否则顶部残留透明系统框），
    /// CornerRadius=0（WindowChrome 的该属性只影响非客户区计算不产生视觉圆角，
    /// 视觉圆角由窗基类的分层透明/Region 方案各自负责），UseAeroCaptionButtons=
    /// false（不叠加系统三钮，宿主自绘）。调用方拿到后 WindowChrome.
    /// SetWindowChrome(window, chrome) 挂上。
    /// </summary>
    public static WindowChrome BuildChrome(double captionHeight, double resizeBorderThickness)
    {
        return new WindowChrome
        {
            CaptionHeight = captionHeight,
            ResizeBorderThickness = new Thickness(resizeBorderThickness),
            GlassFrameThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0),
            UseAeroCaptionButtons = false,
        };
    }

    /// <summary>
    /// 给窗挂 WM_GETMINMAXINFO 最大化工作区修正钩子（红线背景见类头）。
    /// 须在 OnSourceInitialized（句柄已建、窗口未显示）时机调用；重复调用安全
    /// （幂等闸：同一窗只挂一次）；钩子随 HwndSource 销毁自动失效，窗口关闭即断。
    /// </summary>
    public static void EnableMaximizedWorkAreaFix(Window window)
    {
        if (window == null || _workAreaFixApplied.Contains(window)) return;
        var source = PresentationSource.FromVisual(window) as HwndSource;
        if (source == null) return;   // 句柄未就绪（应在 OnSourceInitialized 调用）
        _workAreaFixApplied.Add(window);
        source.AddHook(WndProc);

        // 窗口关闭时移除闸记录（一个进程的窗数量级很小，闸表可忽略不计）
        window.Closed += delegate { _workAreaFixApplied.Remove(window); };
    }

    // ---- 幂等闸（防同一窗重复 AddHook：HwndSource.AddHook 无去重，重复挂会让
    //      WndProc 被调多次——本 WndProc 幂等无害，但闸更干净）----
    private static readonly HashSet<Window> _workAreaFixApplied = new HashSet<Window>();

    private static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_GETMINMAXINFO)
        {
            AdjustMaximizedBounds(hwnd, lParam);
            handled = true; // 阻止 DefWindowProc 用显示器全尺寸覆盖我们写入的工作区值
        }
        return IntPtr.Zero;
    }

    /// <summary>把最大化尺寸/位置改写为最近显示器的"工作区"（任务栏以外的区域）</summary>
    private static void AdjustMaximizedBounds(IntPtr hwnd, IntPtr lParam)
    {
        // 泛型重载（4.5.1+ 双目标可用）：结构体值类型无 null 语义，免去非泛型版
        // 的 object 拆箱可空警告
        var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);

        IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
        {
            return;
        }

        var info = new MONITORINFO();
        info.cbSize = Marshal.SizeOf(info);
        if (!GetMonitorInfo(monitor, ref info))
        {
            return;
        }

        // 最大化目标 = 工作区；ptMaxPosition 相对显示器原点
        // （任务栏在底部时 work.top == monitor.top → 0；在顶部/侧边也正确）
        mmi.ptMaxSize.x = info.rcWork.right - info.rcWork.left;
        mmi.ptMaxSize.y = info.rcWork.bottom - info.rcWork.top;
        mmi.ptMaxPosition.x = info.rcWork.left - info.rcMonitor.left;
        mmi.ptMaxPosition.y = info.rcWork.top - info.rcMonitor.top;

        Marshal.StructureToPtr(mmi, lParam, true);
    }

    /// <summary>
    /// 取"窗口该落在哪块屏"的工作区（V2.6.0 屏幕适配用，物理像素；DIP 换算由调用方
    /// KxScreenFit 按窗口 DPI 做——本类只管 Win32 取数）。
    ///
    /// 【选屏策略】与宿主 HJVision WinForms 原版 UiLayout.WorkingArea 同口径：
    ///   ① Owner 所在屏优先（弹窗通常跟随主窗，双屏下主窗在副屏弹窗也该在副屏）；
    ///   ② 其次窗口自身所在屏（句柄已建时）；
    ///   ③ 都取不到按鼠标所在屏（构造期句柄未建时=用户当前操作的那块屏）；
    ///   ④ 全部失败返回 false，调用方回落 SystemParameters.WorkArea（主屏）。
    /// 绝不写死主屏——否则双屏下弹窗会按另一块屏的尺寸去缩放。
    ///
    /// 【为什么用 MONITOR_DEFAULTTONULL 而不是 TONEAREST】 Owner/窗口最小化时其矩形
    /// 落在 -32000 处不属于任何显示器，TONEAREST 会硬拔回主屏；用 NULL 让它落到
    /// 下一级策略（鼠标所在屏），更贴近"用户正在用的那块屏"。
    /// </summary>
    /// <param name="hwnd">窗口句柄（未建传 IntPtr.Zero）。</param>
    /// <param name="ownerHwnd">Owner 窗口句柄（无 Owner 传 IntPtr.Zero）。</param>
    /// <param name="rcWork">成功时回工作区矩形（物理像素，屏幕坐标）。</param>
    internal static bool TryGetWorkingArea(IntPtr hwnd, IntPtr ownerHwnd, out RECT rcWork)
    {
        const uint MONITOR_DEFAULTTONULL = 0;
        rcWork = default(RECT);

        IntPtr monitor = IntPtr.Zero;
        if (ownerHwnd != IntPtr.Zero)
        {
            monitor = MonitorFromWindow(ownerHwnd, MONITOR_DEFAULTTONULL);
        }
        if (monitor == IntPtr.Zero && hwnd != IntPtr.Zero)
        {
            monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONULL);
        }
        if (monitor == IntPtr.Zero)
        {
            POINT cursor;
            if (GetCursorPos(out cursor))
            {
                monitor = MonitorFromPoint(cursor, MONITOR_DEFAULTTONULL);
            }
        }
        if (monitor == IntPtr.Zero)
        {
            return false;
        }

        var info = new MONITORINFO();
        info.cbSize = Marshal.SizeOf(info);
        if (!GetMonitorInfo(monitor, ref info))
        {
            return false;
        }
        rcWork = info.rcWork;
        return true;
    }

    /// <summary>取窗口矩形（物理像素，屏幕坐标）。KxScreenFit 居中/夹紧用。</summary>
    internal static bool TryGetWindowRect(IntPtr hwnd, out RECT rc)
    {
        rc = default(RECT);
        if (hwnd == IntPtr.Zero) return false;
        return GetWindowRect(hwnd, out rc);
    }

    /// <summary>
    /// 当前系统是否支持 DWM 原生窗口圆角（Windows 11 build 22000+）。
    /// <para>【为什么需要这条判断】Windows 10 没有窗口圆角概念，非分层窗口只能用
    /// <c>CreateRoundRectRgn + SetWindowRgn</c> 做 1bit 硬裁剪——16px 圆角在 100% DPI
    /// 下会露出明显的像素阶梯（AIris 主窗实测：深色桌面上一眼可见毛刺）。Windows 11
    /// 的 DWM 会给顶层窗口绘制**抗锯齿圆角 + 系统阴影**，且不要求分层窗口、不影响
    /// GPU 渲染——非分层窗口在 Win11 上应优先走这条路，别再拿 Region 去裁。</para>
    /// <para>【怎么判】只认 build 号：Win10 19044/19045 与 Win11 22631 都是 NT 10.0，
    /// 不能看 MajorVersion。环境变量/注册表判断都有"伪版本"坑，build 号最稳。</para>
    /// </summary>
    internal static bool SupportsDwmRoundedCorners =>
        Environment.OSVersion.Version.Build >= 22000;

    /// <summary>
    /// 设置/取消 DWM 原生圆角（仅 Windows 11 生效）。
    /// <para>【行为】round=true → <c>DWMWCP_ROUND</c>（系统圆角，半径由系统统一，约 8px
    /// 逻辑像素，带抗锯齿与窗口阴影）；round=false → <c>DWMWCP_DONOTROUND</c>
    /// （直角，最大化贴边时必须用，否则四角会被系统再裁一刀露出桌面）。</para>
    /// <para>【失败语义】Win10、句柄未建、DWM 关闭（Basic 主题/远程桌面降级）时返回
    /// false，调用方静默回退既有方案（Region 1bit 圆角），绝不抛异常。</para>
    /// </summary>
    /// <returns>true=DWM 已接受该属性；false=当前系统不支持（调用方走回退）。</returns>
    internal static bool TrySetDwmRoundedCorners(Window window, bool round)
    {
        if (window == null || !SupportsDwmRoundedCorners) return false;
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return false;
        int preference = round ? DWMWCP_ROUND : DWMWCP_DONOTROUND;
        try
        {
            return DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE,
                                         ref preference, sizeof(int)) == 0;
        }
        catch
        {
            return false;   // dwmapi.dll 缺失等极端环境：静默回退
        }
    }

    private const int WM_GETMINMAXINFO = 0x0024;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    // ---- Windows 11 DWM 圆角（DWMWA_WINDOW_CORNER_PREFERENCE，build 22000+）----
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_DONOTROUND = 1;
    private const int DWMWCP_ROUND = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int x;
        public int y;
    }

    // internal 而非 private：V2.6.0 起工作区/窗口矩形经 TryGetWorkingArea /
    // TryGetWindowRect 出参交给 KxScreenFit 换算 DIP（结构体定义仍只此一份）。
    [StructLayout(LayoutKind.Sequential)]
    internal struct RECT
    {
        public int left;
        public int top;
        public int right;
        public int bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public int dwFlags;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out POINT pt);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT rc);

    // DwmSetWindowAttribute：Win11 圆角属性入口（Win10 上返回 E_INVALIDARG，静默失败）
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute,
                                                    ref int attributeValue, int attributeSize);
}
