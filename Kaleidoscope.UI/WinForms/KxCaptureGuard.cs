// =========================================================================
// KxCaptureGuard：截图期间把"本进程窗口"排除出屏幕捕获（V1.8.1 新增）
//
// 【解决什么问题】
//   V1.8.0 的毛玻璃是"弹窗出现前截一次屏"的一次性快照（假毛玻璃）。V1.8.1 要把它
//   做成**可刷新**（背景变了跟着变），就必须在弹窗已经显示在屏幕上时再截屏——
//   而普通截屏会把"遮罩窗 + 弹窗"自己也截进去：
//     背景 = 模糊(背景 + 上一帧的自己)  → 下一帧 = 模糊(背景 + 这一帧的自己) …
//   每帧把自己再糊一层，几十帧后变成一片白雾（递归污染），且弹窗轮廓越来越重影。
//
// 【怎么解决】
//   用 Win10 2004（build 19041）起提供的
//     SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE)
//   让指定窗口"在屏幕上正常显示、但对屏幕捕获 API 不可见"——
//   截屏拿到的是"假如没有这个窗口时桌面长什么样"，正是毛玻璃需要的干净背景。
//
//   【只在截图那一瞬间排除、截完立刻恢复】——不是整个弹窗生命周期都排除：
//   否则用户自己用截图工具/录屏时永远截不到弹窗（那是更严重的体验问题）。
//   **V1.8.2 起默认按需刷新**（不跑 300ms 周期定时器），本守卫只在
//   "最小化恢复补帧 / 宿主显式 RefreshLiveFrameNow" 时短暂生效；
//   排除窗口只有"SetWDA + DwmFlush + CopyFromScreen + 恢复"这几毫秒。
//   V1.8.1 曾把模糊（~95ms）也包在排除作用域内，300ms 周期下约 1/3 时间窗口
//   对截图工具不可见——这既是用户"截图时弹窗消失"的直接原因，也是 V1.8.2
//   改默认按需 + 缩小作用域的原因（见 KxFrostForm 头注释）。
//
// 【为什么还要 DwmFlush】
//   WDA 属性是交给 DWM 合成器生效的：设置后如果立刻 CopyFromScreen，可能截到
//   "属性尚未生效"的那一帧（又把自己截进去一次）。DwmFlush 会阻塞到 DWM 完成
//   下一次合成，确保排除已生效。失败（DWM 关闭/远程桌面异常）时忽略——
//   最坏结果是偶发一帧糊到自己，下一帧会自然修正，不会持续累积。
//
// 【不支持的系统怎么办】
//   Win7 / Win10 19041 之前没有 WDA_EXCLUDEFROMCAPTURE，`SetWindowDisplayAffinity`
//   返回 false。此时**必须放弃刷新帧**（保持 V1.8.0 的一次性快照），否则就会
//   递归糊自己。探测结果在一个进程内缓存一次（静态字段），不反复试探。
//
// 【线程】
//   纯 Win32 调用，可在任意线程执行；句柄有效性在调用前用 IsWindow 校验，
//   窗口已销毁时静默跳过（返回 Active=false），绝不抛异常。
// =========================================================================

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 屏幕捕获排除守卫（V1.8.1）：截图期间让指定窗口"对捕获不可见"，
/// 截完立即恢复，供 <see cref="KxFrostForm"/> 的背景补帧使用。
/// <para>V1.8.2 起只在按需补帧时短暂生效（不跑 300ms 周期轮询），
/// 用户自己截图不会再撞上"弹窗消失"。</para>
/// </summary>
internal static class KxCaptureGuard
{
    /// <summary>不排除（默认状态）。</summary>
    private const uint WdaNone = 0x00000000;

    /// <summary>Win10 2004（19041）起：窗口在屏幕捕获中完全不可见。</summary>
    private const uint WdaExcludeFromCapture = 0x00000011;

    // 显式写 EntryPoint：混淆器会改托管方法名，按名找导出函数会 DllNotFound
    // （与项目 AGENTS.md 的 P/Invoke 红线一致，库内同样遵守）。
    [DllImport("user32.dll", SetLastError = true, EntryPoint = "SetWindowDisplayAffinity")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    [DllImport("user32.dll", SetLastError = true, EntryPoint = "GetWindowDisplayAffinity")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowDisplayAffinity(IntPtr hWnd, out uint pdwAffinity);

    [DllImport("user32.dll", EntryPoint = "IsWindow")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(IntPtr hWnd);

    [DllImport("dwmapi.dll", EntryPoint = "DwmFlush")]
    private static extern int DwmFlush();

    /// <summary>
    /// 支持状态：0 = 尚未探测；1 = 支持；-1 = 不支持。
    /// <para>进程级缓存：Win7/旧 Win10 上不支持是常态，没必要每次刷新都白试一次。</para>
    /// </summary>
    private static int _supportState;

    /// <summary>
    /// 本机是否支持"捕获排除"（Win10 2004+）。
    /// <para>用传入句柄做一次真实试探（设置 → 读回校验 → 恢复），结果缓存。
    /// 句柄无效时返回 false 且不缓存（下次拿有效句柄还能再探）。</para>
    /// </summary>
    internal static bool EnsureSupported(IntPtr probeHandle)
    {
        if (_supportState != 0)
        {
            return _supportState > 0;
        }

        if (probeHandle == IntPtr.Zero || !IsWindow(probeHandle))
        {
            return false;
        }

        try
        {
            bool setOk = SetWindowDisplayAffinity(probeHandle, WdaExcludeFromCapture);
            if (!setOk)
            {
                // Win10 19041 之前：该值非法 → 返回 false（ERROR_INVALID_PARAMETER）。
                _supportState = -1;
                return false;
            }

            // 读回确认系统真的接受了这个值（而不是"返回 true 但忽略"）。
            uint current;
            bool readOk = GetWindowDisplayAffinity(probeHandle, out current)
                          && current == WdaExcludeFromCapture;

            // 探测用的排除必须立刻恢复——不能因为探测把窗口长期排除掉。
            SetWindowDisplayAffinity(probeHandle, WdaNone);

            _supportState = readOk ? 1 : -1;
            return _supportState > 0;
        }
        catch
        {
            // 极端环境（API 缺失/权限异常）→ 视为不支持，实时刷新自动关闭。
            _supportState = -1;
            return false;
        }
    }

    /// <summary>支持状态是否已经确定（探针用：避免在探针里真的去做一次屏幕捕获试探）。</summary>
    internal static bool SupportKnown => _supportState != 0;

    /// <summary>
    /// 在"排除这些窗口"的作用域内截图：<c>using (KxCaptureGuard.Exclude(handles)) { ...截屏... }</c>
    /// <para>不支持的系统返回 <see cref="Scope.Active"/> = false，调用方应跳过本次截图
    /// （否则会把自己糊进背景）。</para>
    /// </summary>
    internal static Scope Exclude(IntPtr[]? handles)
    {
        if (handles == null || handles.Length == 0)
        {
            return new Scope(null);
        }

        // 过滤掉已销毁的句柄（弹窗关闭竞态时句柄可能已经没了）。
        var valid = new List<IntPtr>(handles.Length);
        foreach (IntPtr h in handles)
        {
            if (h != IntPtr.Zero && IsWindow(h))
            {
                valid.Add(h);
            }
        }

        if (valid.Count == 0 || !EnsureSupported(valid[0]))
        {
            return new Scope(null);
        }

        var applied = new List<IntPtr>(valid.Count);
        foreach (IntPtr h in valid)
        {
            if (SetWindowDisplayAffinity(h, WdaExcludeFromCapture))
            {
                applied.Add(h);
            }
        }

        if (applied.Count == 0)
        {
            return new Scope(null);
        }

        // 等 DWM 完成下一次合成，确保"排除"已经反映到屏幕捕获上。
        try { DwmFlush(); } catch { }

        return new Scope(applied);
    }

    /// <summary>
    /// 排除作用域：Dispose 时把本次排除的窗口全部恢复为 WDA_NONE。
    /// <para>必须用 using 包住截图，异常路径也要恢复——否则窗口会一直对捕获
    /// 不可见（用户截图工具再也截不到它）。</para>
    /// </summary>
    internal readonly struct Scope : IDisposable
    {
        private readonly List<IntPtr>? _handles;

        internal Scope(List<IntPtr>? handles)
        {
            _handles = handles;
        }

        /// <summary>true = 排除已生效，可以截图；false = 不支持，调用方跳过截图。</summary>
        internal bool Active => _handles != null && _handles.Count > 0;

        public void Dispose()
        {
            if (_handles == null)
            {
                return;
            }

            foreach (IntPtr h in _handles)
            {
                try { SetWindowDisplayAffinity(h, WdaNone); } catch { }
            }
        }
    }
}
