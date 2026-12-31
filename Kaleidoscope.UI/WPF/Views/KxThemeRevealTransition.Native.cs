using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// KxThemeRevealTransition 的原生分层覆盖窗实现（V2.11.16 性能根因修复的主路径）。
    ///
    /// 【为什么不用 WPF 覆盖层，而要独立 HWND（V2.11.16 根因结论）】
    ///   旧实现与中间版 WPF 位图覆盖层的瓶颈都不在“算像素”——真正吃时间的是 WPF 在
    ///   软件渲染 / 分层透明窗下每帧都要把整棵视觉树重新光栅化并整窗呈递：
    ///   · 旧径向渐变实现：175~220ms/帧（约 5fps）；
    ///   · WPF 位图覆盖层（哪怕每帧只改 64×64 脏区）：实测整窗呈递每次仍要 27~29ms（约 35fps）；
    ///   · 关闭位图更新、只剩 CompositionTarget.Rendering 节拍：回调间隔只有 7.5~8ms。
    ///   结论：只要画面走 WPF 的渲染/呈递管线，软件渲染下就卡在 28ms/帧的呈递地板上。
    ///
    /// 【本实现怎么做】
    ///   ① 把揭示画面画到一个**独立顶层分层窗口**（WS_EX_LAYERED + WS_EX_TRANSPARENT 点击穿透
    ///      + WS_EX_NOACTIVATE 不抢焦点 + WS_EX_TOOLWINDOW 不进任务栏，owner 为主窗口，始终盖在主窗上方）；
    ///   ② 像素直接合成进 `CreateDIBSection` 的 32bpp 预乘 BGRA 内存（top-down，stride = width×4），
    ///      连 WPF WriteableBitmap 的 Lock/Unlock/DirtyRect 管线都绕开；
    ///   ③ 每帧只对「环带 + 按钮矩形」调用 `UpdateLayeredWindowIndirect`（ULW_ALPHA + prcDirty 脏区提交），
    ///      DWM 直接拿分层表面合成；同时把主窗口内容根 `_host` 设为 `Visibility.Hidden`，
    ///      停掉主窗背后 WPF 软件呈递（否则按钮形变每帧触发的整窗呈递会把节拍拖回 28ms/帧）。
    ///      实测动画阶段帧间隔中位数 6.9~8.5ms、平均每帧合成+提交约 1.4~1.7ms（见 CHANGELOG 实测数据）；
    ///   ④ 按钮太阳/月亮形变镜像：每帧把 26×26 DIP 的局部 Canvas（V2.11.18 起为新旧两套 stage：
    ///      底板 + 独立 SunMoonGlyph 镜像，形态 DP 手动同步自真实按钮图标）用 RenderTargetBitmap
    ///      离屏渲染成小位图，再按预乘 alpha 以当前 LUT 权重混合后合成到 DIB 的按钮位置（原位底色
    ///      先用当前帧 LUT 重算，避免上一帧镜像残留）。host 隐藏只停呈递、不停 WPF 动画时钟，
    ///      真实按钮的形变 DP 照常按 0.64s 推进，镜像逐帧同源。
    ///
    /// 【与主窗口的时序关系（不能乱）】
    ///   换肤 `applyTheme` 已同步执行、主窗口已是新主题（WPF 还没让出线程，屏幕上仍是旧主题），
    ///   本会话创建覆盖窗并**首次整窗提交旧图 + ShowWindow(SW_SHOWNOACTIVATE)** 后立刻盖住主窗；
    ///   Start 把 `_host` 设为 Hidden 停止主窗呈递，覆盖窗按 560ms 时间轴揭示；
    ///   t ≥ 1 时 BeginFinish 把覆盖窗整窗换成新主题终态（按钮区直接叠新主题 stage，不再按旧半径
    ///   重涂旧浅色 stage）并恢复 `_host` 可见，随后进入收尾驻留：等主窗口完成新主题呈递（至少两帧
    ///   Rendering）且按钮 0.64s 形变走完（FinishTailMs 120ms 兜底，仅形变 DP 变化时才重渲/局部提交），
    ///   最后才 CompleteSession 销毁覆盖窗——直接露出新主题主窗口，避免主窗口尚未呈递时露出空白一帧。
    ///
    /// 【失败语义】
    ///   构造/Start 抛异常表示覆盖窗未能提交（占位资源已尽力清理），由 StartReveal 统一降级到
    ///   WpfRevealSession（仍能播，只是受 WPF 呈递地板限制约 35fps）；Dispose 幂等，可重复调用。
    /// </summary>
    public static partial class KxThemeRevealTransition
    {
        /// <summary>
        /// 原生分层覆盖窗会话：一个实例对应一场揭示过渡，DIB/HWND/DC 生命周期全在本类内闭环。
        /// </summary>
        private sealed unsafe class NativeRevealSession : IRevealSession
        {
            // —— Win32 常量 ——
            private const uint WS_POPUP = 0x80000000;
            private const uint WS_EX_LAYERED = 0x00080000;
            private const uint WS_EX_TRANSPARENT = 0x00000020;
            private const uint WS_EX_TOOLWINDOW = 0x00000080;
            private const uint WS_EX_NOACTIVATE = 0x08000000;
            private const uint SW_SHOWNOACTIVATE = 4;
            private const uint ULW_ALPHA = 0x00000002;
            private const byte AC_SRC_OVER = 0x00;
            private const byte AC_SRC_ALPHA = 0x01;
            private const uint DIB_RGB_COLORS = 0;
            private const int WM_NCHITTEST = 0x0084;
            private const int WM_MOUSEACTIVATE = 0x0021;
            private const int WM_ERASEBKGND = 0x0014;
            private const int HTTRANSPARENT = -1;
            private const int MA_NOACTIVATE = 3;

            /// <summary>窗口类名（每个进程注册一次，不注销——注销后其他会话在同线程重新注册会遇到竞态）。</summary>
            private const string WindowClassName = "KxThemeRevealOverlayWindow";

            /// <summary>窗口类注册状态（UI 线程单线程访问，不需要锁）。</summary>
            private static bool s_classRegistered;

            /// <summary>窗口过程委托：必须静态常驻，防止 RegisterClassEx 后委托被 GC 回收导致窗口消息崩溃。</summary>
            private static readonly WndProcDelegate s_wndProc = StaticWndProc;

            private readonly Window _window;
            private readonly FrameworkElement _host;
            private readonly RevealSynthesis _syn;
            /// <summary>旧主题按钮 stage（旧快照底色 + 换肤前旧前景色；V2.11.18 起与新 stage 按遮罩权重混合）。</summary>
            private readonly ButtonStageInfo? _oldStage;
            /// <summary>新主题按钮 stage（新快照底色 + 换肤后新前景色；收尾驻留期只用这一套）。</summary>
            private readonly ButtonStageInfo? _newStage;
            private readonly int _width;
            private readonly int _height;
            private readonly int _stride;
            private readonly int _screenX;
            private readonly int _screenY;
            private readonly Stopwatch _clock = new Stopwatch();

            private IntPtr _hwnd;
            private IntPtr _memDc;
            private IntPtr _hBitmap;
            private IntPtr _oldBitmap;
            private IntPtr _bits;

            private double _lastRadius;
            private double _lastGlow;
            private bool _started;
            private bool _disposed;

            // 结束收尾：先恢复主窗口内容可见，等它完成新主题呈递后再销毁覆盖窗，避免露出空窗一帧。
            // 收尾驻留期间覆盖窗保持“新主题终态整窗 + 继续形变的按钮镜像”，与主窗口恢复后的画面逐像素一致。
            private Visibility _savedHostVisibility = Visibility.Visible;
            private bool _hostHidden;
            private bool _finishing;
            private int _finishFramesLeft;
            private long _finishStartTicks;

            /// <summary>
            /// 收尾驻留时长（毫秒）：覆盖窗已整窗换成新主题终态并恢复主窗口可见后，再停留这么久才销毁覆盖窗。
            /// 目的有两个：① 主窗口从隐藏恢复可见需要重新光栅化/呈递（软件渲染整窗约 28ms 一帧，需数帧），
            /// 提前销毁会露出只有窗口底色的空白一帧（抓帧 a10 实测）；② 按钮形变总长 0.64s 比揭示 0.56s 长 80ms，
            /// 期间镜像继续同步形变，等形变走完再销毁，真实按钮与镜像终态无缝衔接。
            /// V2.11.18：300 → 120ms。形变尾段只剩 80ms，且驻留期只在真实按钮形变 DP 真的变化时才
            /// 重渲/局部提交（形变走完即零工作），不再长时间与主窗恢复后的整窗呈递争抢 UI 线程。
            /// </summary>
            private static readonly double FinishTailMs = 120.0;

            // 按钮镜像离屏渲染（局部 stage 固定尺寸，新旧两套 RTB 与像素缓冲各一套，避免每帧分配）
            private RenderTargetBitmap? _oldStageRtb;
            private RenderTargetBitmap? _newStageRtb;
            private byte[]? _oldStagePixels;
            private byte[]? _newStagePixels;
            private int _stageW;
            private int _stageH;
            private int _stageStride;
            private int _stageX;
            private int _stageY;

            // 收尾驻留期用于判断真实按钮形变 DP 是否还在变化（形变走完即跳过重渲与提交）
            private double _lastGlyphPhase = double.NaN;
            private double _lastGlyphRadius = double.NaN;
            private double _lastGlyphRay = double.NaN;

            public NativeRevealSession(
                Window window,
                FrameworkElement host,
                RevealSynthesis syn,
                ButtonStageInfo? oldStage,
                ButtonStageInfo? newStage)
            {
                _window = window;
                _host = host;
                _syn = syn;
                // 任一侧缺失时复用另一侧（正常路径两侧同源同尺寸；仅旧前景色取不到等异常情况退化）。
                _oldStage = oldStage ?? newStage;
                _newStage = newStage ?? oldStage;
                _width = syn.Width;
                _height = syn.Height;
                _stride = _width * 4;
                if (_width <= 0 || _height <= 0) throw new InvalidOperationException("主题揭示：快照尺寸无效");

                IntPtr owner = IntPtr.Zero;
                try { owner = new WindowInteropHelper(window).Handle; } catch { }
                if (owner == IntPtr.Zero) throw new InvalidOperationException("主题揭示：主窗口句柄未就绪");

                // 覆盖窗按 host（内容根 Panel）在屏幕上的物理像素矩形 1:1 对齐：
                // 快照就是 host 区域的 RenderTargetBitmap（PixelWidth/PixelHeight 为物理像素）。
                Point screen = host.PointToScreen(new Point(0, 0));
                if (double.IsNaN(screen.X) || double.IsNaN(screen.Y)) throw new InvalidOperationException("主题揭示：无法定位窗口");
                _screenX = (int)Math.Round(screen.X);
                _screenY = (int)Math.Round(screen.Y);

                double radius0 = syn.EvaluateRadius(0.0);
                double glow0 = syn.EvaluateGlowOpacity(0.0);
                _lastRadius = radius0;
                _lastGlow = glow0;

                try
                {
                    CreateSurface(owner);

                    byte* dst = (byte*)_bits;
                    // 初始帧：整窗先铺旧主题快照（保证第一帧不闪新主题），再按方向画初始状态。
                    syn.CopyOldTo(dst, _stride);
                    syn.PrepareFrameLuts(glow0);
                    if (!syn.Converge)
                    {
                        // 扩散：prevRadius = 0 让环带退化为 [0, R0] 小圆盘（孔内纯新图 + 柔边），
                        // 圆心外侧仍保持整窗旧图。
                        syn.UpdateRingCore(dst, _stride, radius0, glow0, 0.0);
                    }
                    // 收缩：t=0 时旧图权重在整窗均为 255、柔光为 0，整窗旧图即正确结果，无需重画。

                    PrepareButtonStage(dst, radius0);
                }
                catch
                {
                    ReleaseSurface();
                    throw;
                }
            }

            /// <summary>提交首帧（整窗）并显示覆盖窗，启动时间轴与渲染帧订阅。</summary>
            public void Start()
            {
                if (_disposed || _started) return;
                _started = true;

                // 首次必须整窗提交（窗口区域刚创建，没有历史内容）；随后以不激活方式显示。
                Present(new Int32Rect(0, 0, _width, _height), fullWindow: true);
                // 隐藏主窗口内容根：覆盖窗已完整遮住主窗区域，而主窗口背后仍会因换肤重绘与按钮形变
                // 动画每帧触发 WPF 软件呈递（实测 28ms/帧地拖慢渲染节拍），隐藏后 WPF 呈递停止，
                // 帧间隔从 13~20ms 降到 8ms 级（约 110~120fps）。按钮形变仍由 WPF 动画时钟照常推进
                // DP（与可见性无关），镜像层每帧同步读取；结束时先恢复可见、等呈递完成再关覆盖窗。
                _savedHostVisibility = _host.Visibility;
                _host.Visibility = Visibility.Hidden;
                _hostHidden = true;
                ShowWindow(_hwnd, SW_SHOWNOACTIVATE);

                _clock.Start();
                CompositionTarget.Rendering += OnRendering;
            }

            /// <summary>
            /// 每帧回调（WPF 渲染节拍）：算时间轴 → 环带合成（UpdateRingCore）→ 按钮区域重算 + 镜像叠层
            /// → 脏区并集提交到分层窗 → 到达终点关闭覆盖窗露出新主题。
            /// </summary>
            private void OnRendering(object? sender, EventArgs e)
            {
                if (_disposed) return;

                // 收尾驻留：主窗口内容已恢复可见，覆盖窗此时整窗是新主题终态；
                // 每帧继续刷新按钮镜像（同步真实按钮 0.64s 形变的最后 80ms），等主窗口完成呈递再销毁覆盖窗。
                if (_finishing)
                {
                    // 收尾驻留：按钮已是新主题终态，只在真实按钮形变 DP 仍在变化时才重渲按钮并局部提交；
                    // 形变（0.64s）走完后本分支零像素工作、零 Win32 提交，不再与主窗恢复呈递争抢。
                    if (_newStage != null && GlyphStateChanged(_newStage))
                    {
                        try
                        {
                            byte* fdst = (byte*)_bits;
                            RenderButtonNewOnly(fdst, _stride);
                            Int32Rect buttonRect = GetButtonRect();
                            if (buttonRect.Width > 0 && buttonRect.Height > 0)
                                Present(buttonRect, fullWindow: false);
                        }
                        catch
                        {
                            CompleteSession(this);
                            return;
                        }
                    }

                    _finishFramesLeft--;
                    double finishElapsed = (Stopwatch.GetTimestamp() - _finishStartTicks) * 1000.0 / Stopwatch.Frequency;
                    if (_finishFramesLeft <= 0 && finishElapsed >= FinishTailMs) CompleteSession(this);
                    return;
                }

                double t = _clock.Elapsed.TotalMilliseconds / DurationMs;
                if (t < 0.0) t = 0.0;
                if (t >= 1.0)
                {
                    BeginFinish();
                    return;
                }

                try
                {
                    double radius = _syn.EvaluateRadius(t);
                    double glow = _syn.EvaluateGlowOpacity(t);
                    bool ringChanged = radius != _lastRadius || glow != _lastGlow;

                    byte* dst = (byte*)_bits;
                    Int32Rect dirty = default;
                    bool hasDirty = false;

                    if (ringChanged)
                    {
                        Int32Rect ringDirty = _syn.UpdateRingCore(dst, _stride, radius, glow, _lastRadius);
                        _lastRadius = radius;
                        _lastGlow = glow;
                        if (ringDirty.Width > 0 && ringDirty.Height > 0)
                        {
                            dirty = ringDirty;
                            hasDirty = true;
                        }
                    }

                    if (_oldStage != null)
                    {
                        // 按钮镜像的形变（0.64s）比揭示（0.56s）长，但揭示期间每帧都在变：
                        // 先把按钮矩形底色按当前帧 LUT 重算成无镜像的正确底色，再叠新旧 stage 混合层
                        // （按遮罩权重：收缩时圆内保留旧按钮、圆外切到新按钮，与揭示圆同步收束）。
                        RenderButtonOverlay(dst, _stride, radius);
                        Int32Rect buttonRect = GetButtonRect();
                        if (buttonRect.Width > 0 && buttonRect.Height > 0)
                        {
                            dirty = hasDirty ? UnionRect(dirty, buttonRect) : buttonRect;
                            hasDirty = true;
                        }
                    }

                    if (!hasDirty) return;
                    Present(dirty, fullWindow: false);
                }
                catch
                {
                    // 任何 Win32/渲染异常都按“立即结束揭示”处理：关闭覆盖窗、露出主窗口新主题，不留半截覆盖层。
                    CompleteSession(this);
                }
            }

            /// <summary>
            /// 到达时间轴终点后的收尾：
            ///   ① 把覆盖窗整窗替换为新主题终态快照（+ 当前按钮镜像终态），保证收尾等待期间画面就是新主题；
            ///   ② 恢复主窗口内容可见，让 WPF 在覆盖窗背后渲染新主题；
            ///   ③ 不立刻销毁覆盖窗——再等两帧 Rendering 回调（主窗口呈递完成）才销毁，
            ///      否则会在主窗口新内容尚未画出的瞬间露出空白窗口一帧（实测抓帧可见整窗空底色）。
            /// 收尾失败则直接 CompleteSession 兜底关闭。
            /// </summary>
            private unsafe void BeginFinish()
            {
                try
                {
                    byte* dst = (byte*)_bits;
                    _syn.CopyNewTo(dst, _stride);
                    if (_newStage != null)
                    {
                        // 终态：整窗已是新主题快照，按钮区叠新主题 stage（新快照底色 + 换肤后新前景色）。
                        // V2.11.18：不再按收缩终态 LUT 重涂旧 stage（那是收尾浅色圆盘的根源）。
                        GlyphStateChanged(_newStage);
                        RenderButtonNewOnly(dst, _stride);
                    }
                    Present(new Int32Rect(0, 0, _width, _height), fullWindow: true);
                }
                catch
                {
                    CompleteSession(this);
                    return;
                }

                RestoreHostVisibility();
                _finishing = true;
                _finishFramesLeft = 2;
                _finishStartTicks = Stopwatch.GetTimestamp();
            }

            /// <summary>恢复主窗口内容根的可见性（幂等；Dispose 也调用）。</summary>
            private void RestoreHostVisibility()
            {
                if (!_hostHidden) return;
                _hostHidden = false;
                try { _host.Visibility = _savedHostVisibility; } catch { }
            }

            /// <summary>
            /// 创建覆盖窗 HWND + 内存 DIB section + 兼容 DC。失败抛异常（由 StartReveal 降级 WPF 路径）。
            /// 分层窗样式：点击穿透（鼠标操作直达主窗）+ 不抢焦点 + 不进任务栏/Alt-Tab。
            /// </summary>
            private void CreateSurface(IntPtr owner)
            {
                EnsureWindowClass();

                uint exStyle = WS_EX_LAYERED | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
                IntPtr hwnd = CreateWindowExW(
                    exStyle, WindowClassName, string.Empty, WS_POPUP,
                    _screenX, _screenY, _width, _height,
                    owner, IntPtr.Zero, GetModuleHandleW(null), IntPtr.Zero);
                if (hwnd == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                _hwnd = hwnd;

                IntPtr screenDc = GetDC(IntPtr.Zero);
                if (screenDc == IntPtr.Zero)
                {
                    ReleaseSurface();
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }
                try
                {
                    _memDc = CreateCompatibleDC(screenDc);
                    if (_memDc == IntPtr.Zero)
                    {
                        ReleaseSurface();
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    }

                    BITMAPINFO bmi = new BITMAPINFO();
                    bmi.bmiHeader.biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>();
                    bmi.bmiHeader.biWidth = _width;
                    bmi.bmiHeader.biHeight = -_height; // 负高度 = top-down DIB，行序与合成缓冲一致
                    bmi.bmiHeader.biPlanes = 1;
                    bmi.bmiHeader.biBitCount = 32;
                    bmi.bmiHeader.biCompression = 0; // BI_RGB
                    IntPtr bits;
                    _hBitmap = CreateDIBSection(screenDc, ref bmi, DIB_RGB_COLORS, out bits, IntPtr.Zero, 0);
                    if (_hBitmap == IntPtr.Zero || bits == IntPtr.Zero)
                    {
                        ReleaseSurface();
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    }
                    _bits = bits;
                    _oldBitmap = SelectObject(_memDc, _hBitmap);
                }
                finally
                {
                    ReleaseDC(IntPtr.Zero, screenDc);
                }
            }

            /// <summary>初始化两套按钮镜像离屏渲染器并叠上 t=0 的初始形态。</summary>
            private void PrepareButtonStage(byte* dst, double radius)
            {
                if (_oldStage == null || _newStage == null) return;

                // 局部 stage 尺寸是 DIP（约 26~30px），按与快照相同的 DPI 比例换算成物理像素。
                _stageW = Math.Max(1, (int)Math.Ceiling(_newStage.Size * _syn.ScaleX));
                _stageH = Math.Max(1, (int)Math.Ceiling(_newStage.Size * _syn.ScaleY));
                _stageStride = _stageW * 4;
                _oldStagePixels = new byte[_stageStride * _stageH];
                _newStagePixels = new byte[_stageStride * _stageH];
                _oldStageRtb = new RenderTargetBitmap(
                    _stageW, _stageH,
                    96.0 * _syn.ScaleX, 96.0 * _syn.ScaleY,
                    PixelFormats.Pbgra32);
                _newStageRtb = new RenderTargetBitmap(
                    _stageW, _stageH,
                    96.0 * _syn.ScaleX, 96.0 * _syn.ScaleY,
                    PixelFormats.Pbgra32);

                // stage 中心对齐按钮圆心（物理像素）：左上 = 圆心 − 半边长。
                _stageX = (int)Math.Round(_syn.OriginX - _stageW * 0.5);
                _stageY = (int)Math.Round(_syn.OriginY - _stageH * 0.5);

                RenderButtonOverlay(dst, _stride, radius);
            }

            /// <summary>
            /// 渲染一帧按钮镜像叠到 DIB（V2.11.18 双 stage）：
            ///   ① 同步两套 stage 镜像 glyph 的三个形变 DP（Phase/Radius/RayProgress）自真实按钮图标，各自离屏渲染；
            ///   ② 用当前帧 LUT 重算按钮矩形底色（RecomputeRect），抹掉上一帧叠过的镜像；
            ///   ③ 按当前揭示遮罩权重在「旧主题 stage / 新主题 stage」间逐像素混合，按预乘 alpha source-over
            ///      叠到按钮矩形（收缩方向揭示圆内保留旧按钮、圆外切到新按钮，随揭示圆一起收束）。
            /// 调用方需保证本帧 `PrepareFrameLuts` 已执行（UpdateRingCore 或构造初始帧已做）。
            /// </summary>
            private void RenderButtonOverlay(byte* dst, int dstStride, double radius)
            {
                ButtonStageInfo? oldStage = _oldStage;
                ButtonStageInfo? newStage = _newStage;
                RenderTargetBitmap? oldRtb = _oldStageRtb;
                RenderTargetBitmap? newRtb = _newStageRtb;
                byte[]? oldPixels = _oldStagePixels;
                byte[]? newPixels = _newStagePixels;
                if (oldStage == null || newStage == null
                    || oldRtb == null || newRtb == null
                    || oldPixels == null || newPixels == null) return;

                RenderStage(oldStage, oldRtb, oldPixels);
                RenderStage(newStage, newRtb, newPixels);

                _syn.RecomputeRect(dst, dstStride, _stageX, _stageY, _stageX + _stageW, _stageY + _stageH, radius);

                fixed (byte* pOld = oldPixels)
                fixed (byte* pNew = newPixels)
                {
                    _syn.OverlayButtonStages(
                        dst, dstStride,
                        pOld, pNew, _stageStride,
                        _stageW, _stageH, _stageX, _stageY,
                        radius);
                }
            }

            /// <summary>
            /// 渲染并叠上「新主题按钮 stage」（收尾驻留期用，V2.11.18）：先把按钮矩形底色恢复为新快照
            /// （CopyNewRect，抹掉上一帧镜像），再按预乘 alpha source-over 叠新 stage 当前形变形态。
            /// 不再按半径做旧/新混合，也不再使用旧浅色 stage，彻底消除收尾浅色圆盘。
            /// </summary>
            private void RenderButtonNewOnly(byte* dst, int dstStride)
            {
                ButtonStageInfo? newStage = _newStage;
                RenderTargetBitmap? rtb = _newStageRtb;
                byte[]? pixels = _newStagePixels;
                if (newStage == null || rtb == null || pixels == null) return;

                RenderStage(newStage, rtb, pixels);

                _syn.CopyNewRect(dst, dstStride, _stageX, _stageY, _stageX + _stageW, _stageY + _stageH);

                fixed (byte* src = pixels)
                {
                    OverlayBlend(
                        dst, dstStride, _width, _height,
                        src, _stageStride, _stageW, _stageH, _stageX, _stageY);
                }
            }

            /// <summary>
            /// 同步镜像 glyph 的三形态 DP 自真实按钮图标，把单个 stage 离屏渲染到 RTB 并拷回像素缓冲。
            /// 脱离视觉树的 stage 每次手动 Measure/Arrange（DP 变化可能触发 InvalidateMeasure/Visual），
            /// 再清空 RTB 重绘，保证拿到的是本帧形变状态而不是上一帧残留。
            /// </summary>
            private static void RenderStage(ButtonStageInfo stage, RenderTargetBitmap rtb, byte[] pixels)
            {
                SunMoonGlyph? mirror = stage.MirrorGlyph;
                SunMoonGlyph? source = stage.SourceGlyph;
                if (mirror != null && source != null)
                {
                    mirror.Phase = source.Phase;
                    mirror.Radius = source.Radius;
                    mirror.RayProgress = source.RayProgress;
                }

                Size layoutSize = new Size(stage.Size, stage.Size);
                stage.Stage.Measure(layoutSize);
                stage.Stage.Arrange(new Rect(0, 0, stage.Size, stage.Size));
                rtb.Clear();
                rtb.Render(stage.Stage);
                rtb.CopyPixels(pixels, rtb.PixelWidth * 4, 0);
            }

            /// <summary>
            /// 读取真实按钮图标当前形变 DP（Phase / Radius / RayProgress），与上次收尾渲染记录的值不同
            /// 则更新记录并返回 true（调用方需要重渲新主题镜像并局部提交）；相同返回 false（形变已停）。
            /// </summary>
            private bool GlyphStateChanged(ButtonStageInfo stage)
            {
                SunMoonGlyph? source = stage.SourceGlyph;
                if (source == null) return false;
                double phase = source.Phase;
                double radius = source.Radius;
                double ray = source.RayProgress;
                if (phase.Equals(_lastGlyphPhase)
                    && radius.Equals(_lastGlyphRadius)
                    && ray.Equals(_lastGlyphRay))
                {
                    return false;
                }
                _lastGlyphPhase = phase;
                _lastGlyphRadius = radius;
                _lastGlyphRay = ray;
                return true;
            }

            /// <summary>按钮矩形在本帧位图内的裁剪脏区（供 Office 脏区并集提交与测试）。</summary>
            private Int32Rect GetButtonRect()
            {
                if (_newStage == null) return new Int32Rect(0, 0, 0, 0);
                int x0 = Math.Max(0, _stageX);
                int y0 = Math.Max(0, _stageY);
                int x1 = Math.Min(_width, _stageX + _stageW);
                int y1 = Math.Min(_height, _stageY + _stageH);
                if (x1 <= x0 || y1 <= y0) return new Int32Rect(0, 0, 0, 0);
                return new Int32Rect(x0, y0, x1 - x0, y1 - y0);
            }

            /// <summary>
            /// 提交一帧位图内容到分层窗口。
            /// 首帧/显式整窗（fullWindow=true）传 prcDirty=null；之后只提交 `dirty` 脏矩形。
            /// 每次调用都传当前窗口位置/大小/hdcSrc（窗口定位的首帧与后续保持一致）。
            /// </summary>
            private void Present(Int32Rect dirty, bool fullWindow)
            {
                if (_hwnd == IntPtr.Zero) return;

                int x0 = 0, y0 = 0, x1 = _width, y1 = _height;
                if (!fullWindow)
                {
                    x0 = Math.Max(0, dirty.X);
                    y0 = Math.Max(0, dirty.Y);
                    x1 = Math.Min(_width, dirty.X + dirty.Width);
                    y1 = Math.Min(_height, dirty.Y + dirty.Height);
                    if (x1 <= x0 || y1 <= y0) return;
                }

                IntPtr screenDc = GetDC(IntPtr.Zero);
                if (screenDc == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
                try
                {
                    POINT ptDst;
                    ptDst.X = _screenX;
                    ptDst.Y = _screenY;
                    SIZE size;
                    size.CX = _width;
                    size.CY = _height;
                    POINT ptSrc;
                    ptSrc.X = 0;
                    ptSrc.Y = 0;
                    BLENDFUNCTION blend;
                    blend.BlendOp = AC_SRC_OVER;
                    blend.BlendFlags = 0;
                    blend.SourceConstantAlpha = 255;
                    blend.AlphaFormat = AC_SRC_ALPHA;
                    RECT rc;
                    rc.Left = x0;
                    rc.Top = y0;
                    rc.Right = x1;
                    rc.Bottom = y1;

                    UPDATELAYEREDWINDOWINFO info = new UPDATELAYEREDWINDOWINFO();
                    info.cbSize = (uint)Marshal.SizeOf<UPDATELAYEREDWINDOWINFO>();
                    info.hdcDst = screenDc;
                    info.pptDst = new IntPtr(&ptDst);
                    info.psize = new IntPtr(&size);
                    info.hdcSrc = _memDc;
                    info.pptSrc = new IntPtr(&ptSrc);
                    info.crKey = 0;
                    info.pblend = new IntPtr(&blend);
                    info.dwFlags = ULW_ALPHA;
                    info.prcDirty = fullWindow ? IntPtr.Zero : new IntPtr(&rc);

                    if (!UpdateLayeredWindowIndirect(_hwnd, ref info))
                    {
                        throw new Win32Exception(Marshal.GetLastWin32Error());
                    }
                }
                finally
                {
                    ReleaseDC(IntPtr.Zero, screenDc);
                }
            }

            /// <summary>释放 HWND / DIB / DC（幂等）。不注销窗口类。</summary>
            private void ReleaseSurface()
            {
                if (_hwnd != IntPtr.Zero)
                {
                    try { DestroyWindow(_hwnd); } catch { }
                    _hwnd = IntPtr.Zero;
                }
                if (_memDc != IntPtr.Zero)
                {
                    try
                    {
                        if (_oldBitmap != IntPtr.Zero)
                        {
                            SelectObject(_memDc, _oldBitmap);
                            _oldBitmap = IntPtr.Zero;
                        }
                    }
                    catch { }
                    try { DeleteDC(_memDc); } catch { }
                    _memDc = IntPtr.Zero;
                }
                if (_hBitmap != IntPtr.Zero)
                {
                    try { DeleteObject(_hBitmap); } catch { }
                    _hBitmap = IntPtr.Zero;
                }
                _bits = IntPtr.Zero;
            }

            /// <summary>停止时钟、解绑渲染帧回调、销毁覆盖窗并释放全部原生与离屏渲染资源。</summary>
            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;

                try { _clock.Stop(); } catch { }
                if (_started)
                {
                    try { CompositionTarget.Rendering -= OnRendering; } catch { }
                }
                ReleaseSurface();
                RestoreHostVisibility();

                _oldStageRtb = null;
                _newStageRtb = null;
                _oldStagePixels = null;
                _newStagePixels = null;
            }

            /// <summary>把源小位图（预乘 BGRA）按 source-over 叠到目标位图 (x,y) 处（两端自动裁剪）。</summary>
            private static void OverlayBlend(
                byte* dst, int dstStride, int dstWidth, int dstHeight,
                byte* src, int srcStride, int w, int h, int x, int y)
            {
                int sx0 = 0, sy0 = 0;
                int sx1 = w, sy1 = h;
                if (x < 0) sx0 = -x;
                if (y < 0) sy0 = -y;
                if (x + sx1 > dstWidth) sx1 = dstWidth - x;
                if (y + sy1 > dstHeight) sy1 = dstHeight - y;
                if (sx1 <= sx0 || sy1 <= sy0) return;

                for (int row = sy0; row < sy1; row++)
                {
                    byte* sp = src + row * srcStride + sx0 * 4;
                    byte* dp = dst + (y + row) * dstStride + (x + sx0) * 4;
                    for (int col = sx0; col < sx1; col++)
                    {
                        int a = sp[3];
                        if (a == 255)
                        {
                            *(uint*)dp = *(uint*)sp;
                        }
                        else if (a != 0)
                        {
                            int inv = 255 - a;
                            int v0 = dp[0] * inv + 127;
                            int v1 = dp[1] * inv + 127;
                            int v2 = dp[2] * inv + 127;
                            int v3 = dp[3] * inv + 127;
                            dp[0] = (byte)(sp[0] + ((v0 + 1 + (v0 >> 8)) >> 8));
                            dp[1] = (byte)(sp[1] + ((v1 + 1 + (v1 >> 8)) >> 8));
                            dp[2] = (byte)(sp[2] + ((v2 + 1 + (v2 >> 8)) >> 8));
                            dp[3] = (byte)(sp[3] + ((v3 + 1 + (v3 >> 8)) >> 8));
                        }
                        sp += 4;
                        dp += 4;
                    }
                }
            }

            /// <summary>两个矩形并集（忽略空矩形）。</summary>
            private static Int32Rect UnionRect(Int32Rect a, Int32Rect b)
            {
                if (a.Width <= 0 || a.Height <= 0) return b;
                if (b.Width <= 0 || b.Height <= 0) return a;
                int x0 = Math.Min(a.X, b.X);
                int y0 = Math.Min(a.Y, b.Y);
                int x1 = Math.Max(a.X + a.Width, b.X + b.Width);
                int y1 = Math.Max(a.Y + a.Height, b.Y + b.Height);
                return new Int32Rect(x0, y0, x1 - x0, y1 - y0);
            }

            /// <summary>注册覆盖窗窗口类（进程内只注册一次）。</summary>
            private static void EnsureWindowClass()
            {
                if (s_classRegistered) return;

                WNDCLASSEX wc = new WNDCLASSEX();
                wc.cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>();
                wc.style = 0;
                wc.lpfnWndProc = Marshal.GetFunctionPointerForDelegate(s_wndProc);
                wc.cbClsExtra = 0;
                wc.cbWndExtra = 0;
                wc.hInstance = GetModuleHandleW(null);
                wc.hIcon = IntPtr.Zero;
                wc.hCursor = IntPtr.Zero;
                wc.hbrBackground = IntPtr.Zero;
                wc.lpszMenuName = null;
                wc.lpszClassName = WindowClassName;
                wc.hIconSm = IntPtr.Zero;

                ushort atom = RegisterClassExW(ref wc);
                if (atom == 0)
                {
                    int err = Marshal.GetLastWin32Error();
                    // ERROR_CLASS_ALREADY_EXISTS (1410)：已注册，视作成功。
                    if (err != 1410) throw new Win32Exception(err);
                }
                s_classRegistered = true;
            }

            /// <summary>
            /// 覆盖窗窗口过程：鼠标穿透（HTTRANSPARENT + WS_EX_TRANSPARENT）、不激活、不擦背景；
            /// 不处理 WM_DESTROY 的退出消息（PostQuitMessage 会误杀宿主消息循环，绝不能加）。
            /// </summary>
            private static IntPtr StaticWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
            {
                switch ((int)msg)
                {
                    case WM_NCHITTEST:
                        return new IntPtr(HTTRANSPARENT);
                    case WM_MOUSEACTIVATE:
                        return new IntPtr(MA_NOACTIVATE);
                    case WM_ERASEBKGND:
                        return new IntPtr(1);
                }
                return DefWindowProcW(hWnd, msg, wParam, lParam);
            }

            // —— Win32 互操作声明 ——

            private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
            private struct WNDCLASSEX
            {
                public uint cbSize;
                public uint style;
                public IntPtr lpfnWndProc;
                public int cbClsExtra;
                public int cbWndExtra;
                public IntPtr hInstance;
                public IntPtr hIcon;
                public IntPtr hCursor;
                public IntPtr hbrBackground;
                [MarshalAs(UnmanagedType.LPWStr)] public string? lpszMenuName;
                [MarshalAs(UnmanagedType.LPWStr)] public string lpszClassName;
                public IntPtr hIconSm;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct POINT
            {
                public int X;
                public int Y;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct SIZE
            {
                public int CX;
                public int CY;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct RECT
            {
                public int Left;
                public int Top;
                public int Right;
                public int Bottom;
            }

            [StructLayout(LayoutKind.Sequential, Pack = 1)]
            private struct BLENDFUNCTION
            {
                public byte BlendOp;
                public byte BlendFlags;
                public byte SourceConstantAlpha;
                public byte AlphaFormat;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct UPDATELAYEREDWINDOWINFO
            {
                public uint cbSize;
                public IntPtr hdcDst;
                public IntPtr pptDst;
                public IntPtr psize;
                public IntPtr hdcSrc;
                public IntPtr pptSrc;
                public uint crKey;
                public IntPtr pblend;
                public uint dwFlags;
                public IntPtr prcDirty;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct BITMAPINFOHEADER
            {
                public uint biSize;
                public int biWidth;
                public int biHeight;
                public ushort biPlanes;
                public ushort biBitCount;
                public uint biCompression;
                public uint biSizeImage;
                public int biXPelsPerMeter;
                public int biYPelsPerMeter;
                public uint biClrUsed;
                public uint biClrImportant;
            }

            [StructLayout(LayoutKind.Sequential)]
            private struct BITMAPINFO
            {
                public BITMAPINFOHEADER bmiHeader;
                public uint bmiColors;
            }

            [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern ushort RegisterClassExW(ref WNDCLASSEX lpwcx);

            [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
            private static extern IntPtr CreateWindowExW(
                uint dwExStyle, string lpClassName, string lpWindowName, uint dwStyle,
                int x, int y, int nWidth, int nHeight,
                IntPtr hWndParent, IntPtr hMenu, IntPtr hInstance, IntPtr lpParam);

            [DllImport("user32.dll", SetLastError = true)]
            private static extern bool DestroyWindow(IntPtr hWnd);

            [DllImport("user32.dll")]
            private static extern bool ShowWindow(IntPtr hWnd, uint nCmdShow);

            [DllImport("user32.dll", CharSet = CharSet.Unicode)]
            private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

            [DllImport("user32.dll", SetLastError = true)]
            private static extern bool UpdateLayeredWindowIndirect(IntPtr hwnd, ref UPDATELAYEREDWINDOWINFO pULWInfo);

            [DllImport("user32.dll", SetLastError = true)]
            private static extern IntPtr GetDC(IntPtr hWnd);

            [DllImport("user32.dll")]
            private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

            [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
            private static extern IntPtr GetModuleHandleW(string? lpModuleName);

            [DllImport("gdi32.dll", SetLastError = true)]
            private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

            [DllImport("gdi32.dll", SetLastError = true)]
            private static extern IntPtr CreateDIBSection(
                IntPtr hdc, ref BITMAPINFO pbmi, uint usage, out IntPtr ppvBits, IntPtr hSection, uint offset);

            [DllImport("gdi32.dll", SetLastError = true)]
            private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hgdiobj);

            [DllImport("gdi32.dll", SetLastError = true)]
            private static extern bool DeleteObject(IntPtr hObject);

            [DllImport("gdi32.dll", SetLastError = true)]
            private static extern bool DeleteDC(IntPtr hdc);
        }
    }
}
