using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// KxThemeRevealTransition 的位图合成实现（V2.11.16 性能根因重写，见主文件类头注释）。
    ///
    /// 【文件职责】
    ///   · <see cref="RevealSynthesis"/>：与渲染介质无关的像素合成核心（快照字节、几何、LUT、
    ///     半径/柔光轨道、环带重写、矩形重算）；
    ///   · <see cref="WpfRevealSession"/>：WPF 位图覆盖层降级路径（原生覆盖窗不可用时使用，
    ///     仍需软件渲染下的 WPF 呈递，帧率有限但比旧径向渐变实现快 6 倍）；
    ///   · <see cref="StartReveal"/>：工厂——所有快照准备就绪后优先生成原生分层覆盖窗
    ///     （<see cref="NativeRevealSession"/>，定义在 KxThemeRevealTransition.Native.cs），
    ///     失败才降级到 WPF 位图覆盖层；
    ///   · <see cref="StopReveal"/> / <see cref="CompleteSession"/>：统一清理入口（只有一个活动会话）。
    /// </summary>
    public static partial class KxThemeRevealTransition
    {
        /// <summary>揭示会话统一接口：<see cref="Start"/> 提交到界面（隐藏原树/挂覆盖层），<see cref="Dispose"/> 还原。</summary>
        private interface IRevealSession : IDisposable
        {
            void Start();
        }

        /// <summary>当前正在播放的揭示会话（同一时刻只允许一场；CancelCurrent 会清空）。</summary>
        private static IRevealSession? _active;

        /// <summary>
        /// 创建并启一场揭示过渡。调用前 <c>applyTheme</c> 必须已成功（新图已是新主题）。
        /// <para>
        /// 失败语义：本方法抛异常表示会话未提交到界面（宿主树未被隐藏），由 <see cref="TryPlayCore"/>
        /// 统一降级为直接显示新主题；成功返回表示覆盖层已挂上、原界面树已隐藏。
        /// </para>
        /// </summary>
        private static void StartReveal(
            Panel host,
            Window? window,
            RenderTargetBitmap oldSnapshot,
            RenderTargetBitmap newSnapshot,
            Point origin,
            double start,
            double leadInEnd,
            double endRadius,
            bool converge,
            KxThemeSwitchButton? button,
            Brush? oldForeground,
            Func<Color>? accentColorProvider)
        {
            if (newSnapshot.PixelWidth != oldSnapshot.PixelWidth
                || newSnapshot.PixelHeight != oldSnapshot.PixelHeight)
            {
                throw new InvalidOperationException("主题揭示：新旧快照尺寸不一致");
            }

            int pixelWidth = oldSnapshot.PixelWidth;
            int pixelHeight = oldSnapshot.PixelHeight;
            int stride = pixelWidth * 4;

            byte[] oldPixels = ReadPixels(oldSnapshot, stride);
            byte[] newPixels = ReadPixels(newSnapshot, stride);

            double widthDip = host.ActualWidth;
            double heightDip = host.ActualHeight;
            double scaleX = pixelWidth / Math.Max(1.0, widthDip);
            double scaleY = pixelHeight / Math.Max(1.0, heightDip);

            // 光晕主色在换肤之后解析（能取到新主题色）。
            Color accent = ResolveAccentColor(button, accentColorProvider);

            RevealSynthesis synthesis = new RevealSynthesis(
                oldPixels, newPixels, pixelWidth, pixelHeight,
                origin, scaleX, scaleY,
                start, leadInEnd, endRadius, converge, accent);

            // 按钮实时投影层：收缩方向 = 旧快照底色 + 旧前景色；扩散方向 = 新快照底色 + 新前景色。
            RenderTargetBitmap? sampleSnapshot = null;
            Brush? glyphBrush = null;
            if (button != null)
            {
                sampleSnapshot = converge ? oldSnapshot : newSnapshot;
                glyphBrush = converge ? oldForeground : button.Foreground;
            }

            // ① 首选：原生分层覆盖窗（独立 HWND + UpdateLayeredWindowIndirect 局部脏区提交）。
            //    主窗 WPF 视觉树在动画期间完全不再参与渲染，软件渲染 / 分层透明窗下也能 60fps+。
            if (window != null)
            {
                NativeRevealSession? native = null;
                try
                {
                    ButtonStageInfo? localStage = null;
                    if (button != null && sampleSnapshot != null)
                    {
                        localStage = BuildButtonStage(button, origin, host, sampleSnapshot, glyphBrush, true);
                    }
                    native = new NativeRevealSession(window, host, synthesis, localStage);
                    native.Start();
                    _active = native;
                    return;
                }
                catch
                {
                    // 原生覆盖窗不可用（窗口句柄未就绪 / Win32 API 失败）：清理半成品后降级 WPF 位图路径。
                    try { native?.Dispose(); } catch { }
                }
            }

            // ② 降级：WPF 位图覆盖层（挂在 host 上，每帧 WriteableBitmap + Image 呈递）。
            ButtonStageInfo? wpfStage = null;
            if (button != null && sampleSnapshot != null)
            {
                wpfStage = BuildButtonStage(button, origin, host, sampleSnapshot, glyphBrush, false);
            }
            WpfRevealSession session = new WpfRevealSession(host, synthesis, oldSnapshot.DpiX, oldSnapshot.DpiY, wpfStage);
            session.Start();
            _active = session;
        }

        /// <summary>停止并清理当前揭示会话（恢复宿主原界面元素 / 关闭原生覆盖窗 / 移除 WPF 覆盖层）。</summary>
        private static void StopReveal()
        {
            IRevealSession? active = _active;
            _active = null;
            if (active == null) return;
            try { active.Dispose(); } catch { }
        }

        /// <summary>会话自然播放完毕（t ≥ 1）时的收尾：确认自己仍是当前会话后清理。</summary>
        private static void CompleteSession(IRevealSession session)
        {
            if (!ReferenceEquals(_active, session)) return;
            _active = null;
            try { session.Dispose(); } catch { }
        }

        /// <summary>按停靠点表线性插值 alpha（l 超出范围则夹到首/尾）。</summary>
        private static double EvalStops(Stop[] stops, double l)
        {
            if (l <= stops[0].Offset) return stops[0].Alpha;
            for (int i = 1; i < stops.Length; i++)
            {
                if (l <= stops[i].Offset)
                {
                    double span = stops[i].Offset - stops[i - 1].Offset;
                    if (span <= 0) return stops[i].Alpha;
                    double f = (l - stops[i - 1].Offset) / span;
                    return stops[i - 1].Alpha + (stops[i].Alpha - stops[i - 1].Alpha) * f;
                }
            }
            return stops[stops.Length - 1].Alpha;
        }

        /// <summary>
        /// 与渲染介质无关的像素合成核心（旧图/新图字节 + 几何与 LUT）。原生覆盖层与 WPF 降级路径共用，
        /// 保证两条路径的是同一套视觉公式与同一条 560ms 时间轴。
        ///
        /// 【数据流】
        ///   两张冻结位图拷成 Pbgra32 字节数组（oldPixels/newPixels）→ 按方向生成 1024 档静态 LUT
        ///   （旧图权重 / 柔光基础 alpha）→ 每帧按当前柔光不透明度合成三路权重 LUT
        ///   （wOld + wNew + wAcc = 255）→ 只重写「上一帧半径 → 本帧半径」之间的环形带与按钮矩形。
        /// </summary>
        private sealed class RevealSynthesis
        {
            /// <summary>LUT 档数：按 r²/R² 线性取值，1024 档足以覆盖 0.86~1.0 柔边带（约 270 档）。</summary>
            public const int LutSize = 1024;

            /// <summary>
            /// 每帧更新环带的内边界比例：取柔光带最内非零停靠点 0.78（略小于柔边起点 0.86，
            /// 保证上一帧柔光/柔边残留在本帧被完整覆盖重写；内圈像素保持上一帧的纯新/旧图结果即正确）。
            /// </summary>
            public const double GlowInnerRatio = 0.78;

            /// <summary>
            /// 环带行数达到此值才启用 Parallel.For 多核并行：中段大环带（数百~1400 行）摊到多核
            /// 收益显著；尾段小环带（数十行）串行可避免 0.2~0.5ms 级别的线程池调度开销得不偿失。
            /// </summary>
            private const int ParallelRowThreshold = 96;

            public readonly int Width;
            public readonly int Height;
            public readonly int Stride;
            /// <summary>揭示圆心（物理像素坐标，带 0.5 偏移由像素循环统一处理）。</summary>
            public readonly double OriginX;
            public readonly double OriginY;
            /// <summary>DIP → 物理像素的缩放（高 DPI 下 sx/sy 可能不同，几何按椭圆归一化）。</summary>
            public readonly double ScaleX;
            public readonly double ScaleY;
            public readonly double StartRadius;
            public readonly double LeadInRadius;
            public readonly double EndRadius;
            public readonly bool Converge;

            private readonly byte[] _oldPixels;
            private readonly byte[] _newPixels;
            private readonly byte _accB;
            private readonly byte _accG;
            private readonly byte _accR;

            // 静态曲线 LUT（构造时按方向生成一次）：mask 的旧图权重、柔光基础 alpha。
            private readonly byte[] _maskLut = new byte[LutSize];
            private readonly byte[] _glowLutBase = new byte[LutSize];

            // 每帧权重 LUT（按当前 glowOpacity 合成三路权重，供像素循环直接查表）。
            private readonly byte[] _lutOld = new byte[LutSize];
            private readonly byte[] _lutNew = new byte[LutSize];
            private readonly byte[] _lutAcc = new byte[LutSize];

            public RevealSynthesis(
                byte[] oldPixels,
                byte[] newPixels,
                int width,
                int height,
                Point origin,
                double scaleX,
                double scaleY,
                double start,
                double leadInEnd,
                double endRadius,
                bool converge,
                Color accent)
            {
                _oldPixels = oldPixels;
                _newPixels = newPixels;
                Width = width;
                Height = height;
                Stride = width * 4;
                ScaleX = Math.Max(0.01, scaleX);
                ScaleY = Math.Max(0.01, scaleY);
                OriginX = origin.X * ScaleX;
                OriginY = origin.Y * ScaleY;
                StartRadius = start;
                LeadInRadius = leadInEnd;
                EndRadius = endRadius;
                Converge = converge;
                _accB = accent.B;
                _accG = accent.G;
                _accR = accent.R;
                BuildStaticLuts();
            }

            /// <summary>
            /// 按停靠点表生成静态 LUT：索引 i 对应 l = sqrt(i/(N-1))（即 r²/R² 线性映射），
            /// 与像素合成时的 idx = r²/R² × (N-1) 严格对应。
            /// </summary>
            private void BuildStaticLuts()
            {
                Stop[] maskStops = Converge ? ConvergeMaskStops : ExpandMaskStops;
                for (int i = 0; i < LutSize; i++)
                {
                    double l = Math.Sqrt((double)i / (LutSize - 1));
                    _maskLut[i] = (byte)Math.Round(EvalStops(maskStops, l));
                    _glowLutBase[i] = (byte)Math.Round(EvalStops(GlowStops, l));
                }
            }

            /// <summary>把旧主题快照整窗拷贝到目标缓冲（每行按 4 字节对齐；dstStride 允许大于紧密行宽）。</summary>
            public unsafe void CopyOldTo(byte* dst, int dstStride)
            {
                fixed (byte* src = _oldPixels)
                {
                    for (int y = 0; y < Height; y++)
                    {
                        Buffer.MemoryCopy(src + y * Stride, dst + y * dstStride, Stride, Stride);
                    }
                }
            }

            /// <summary>把新主题快照整窗拷贝到目标缓冲（终态帧用：揭示结束时整窗即新主题）。</summary>
            public unsafe void CopyNewTo(byte* dst, int dstStride)
            {
                fixed (byte* src = _newPixels)
                {
                    for (int y = 0; y < Height; y++)
                    {
                        Buffer.MemoryCopy(src + y * Stride, dst + y * dstStride, Stride, Stride);
                    }
                }
            }

            /// <summary>
            /// 半径轨道（与旧 WPF 关键帧动画逐段一致，总时长 <see cref="DurationMs"/>，蓄力段 <see cref="LeadInMs"/>）：
            /// · 扩散：0→lead 蓄力 `QuadraticEase EaseOut`，lead→end `SineEase EaseInOut`；
            /// · 收缩：0→(end−lead) `SineEase EaseInOut`，末段 `QuadraticEase EaseIn` 收到 <see cref="ConvergeEndRadius"/>。
            /// </summary>
            public double EvaluateRadius(double t)
            {
                double leadRatio = LeadInMs / DurationMs;
                if (Converge)
                {
                    double firstEnd = 1.0 - leadRatio;
                    if (t <= firstEnd)
                    {
                        double u = firstEnd <= 0 ? 1.0 : t / firstEnd;
                        double p = 0.5 * (1.0 - Math.Cos(Math.PI * u));
                        return EndRadius + (LeadInRadius - EndRadius) * p;
                    }
                    else
                    {
                        double u = leadRatio <= 0 ? 1.0 : (t - firstEnd) / leadRatio;
                        double p = u * u;
                        return LeadInRadius + (ConvergeEndRadius - LeadInRadius) * p;
                    }
                }

                if (t <= leadRatio)
                {
                    double u = leadRatio <= 0 ? 1.0 : t / leadRatio;
                    double p = 1.0 - (1.0 - u) * (1.0 - u);
                    return StartRadius + (LeadInRadius - StartRadius) * p;
                }
                else
                {
                    double u = (t - leadRatio) / Math.Max(1e-9, 1.0 - leadRatio);
                    double p = 0.5 * (1.0 - Math.Cos(Math.PI * u));
                    return LeadInRadius + (EndRadius - LeadInRadius) * p;
                }
            }

            /// <summary>
            /// 柔光带透明度轨道（与旧 WPF 关键帧一致）：
            /// · 扩散：0 ~ 0.6×lead 恒为 1，之后 QuadraticEase EaseIn 淡到 0；
            /// · 收缩：0 → 0.8×lead 由 QuadraticEase EaseOut 渐入到 1，之后 QuadraticEase EaseIn 淡到 0。
            /// </summary>
            public double EvaluateGlowOpacity(double t)
            {
                double leadRatio = LeadInMs / DurationMs;
                if (Converge)
                {
                    double riseEnd = leadRatio * 0.8;
                    if (t <= riseEnd)
                    {
                        double riseU = riseEnd <= 0 ? 1.0 : t / riseEnd;
                        return 1.0 - (1.0 - riseU) * (1.0 - riseU);
                    }
                    double fallU = (t - riseEnd) / Math.Max(1e-9, 1.0 - riseEnd);
                    return 1.0 - fallU * fallU;
                }

                double holdEnd = leadRatio * 0.6;
                if (t <= holdEnd) return 1.0;
                double expandFallU = (t - holdEnd) / Math.Max(1e-9, 1.0 - holdEnd);
                return 1.0 - expandFallU * expandFallU;
            }

            /// <summary>
            /// 按当前柔光不透明度把静态 LUT 合成成三路权重 LUT（每帧 1024 次整数运算，可忽略）：
            ///   wOld + wNew + wAcc = 255；
            ///   最终像素 = 旧图×(wOld/255) + 新图×(wNew/255) + 主色×(wAcc/255)。
            /// </summary>
            public void PrepareFrameLuts(double glowOpacity)
            {
                double clamped = glowOpacity < 0 ? 0 : (glowOpacity > 1 ? 1 : glowOpacity);
                int gf = (int)Math.Round(clamped * 255.0);
                for (int i = 0; i < LutSize; i++)
                {
                    int g = (_glowLutBase[i] * gf + 127) / 255;
                    int rem = 255 - g;
                    int wo = (_maskLut[i] * rem + 127) / 255;
                    _lutOld[i] = (byte)wo;
                    _lutNew[i] = (byte)(rem - wo);
                    _lutAcc[i] = (byte)g;
                }
            }

            /// <summary>
            /// 只重写环带 [0.78×min(prev,r), max(prev,r)] 的像素（返回脏矩形）：
            /// 逐行求外圆内 x 区间、跳过内圆，区间内逐像素用 r² 查 LUT 做三路混合写入目标位图。
            /// 同时会先按 <paramref name="glowOpacity"/> 刷新本帧权重 LUT（矩形重算也复用它）。
            /// <para>
            /// 【V2.11.16 性能补强（每帧合成 30ms → 6ms 级）】
            ///   · 行与行完全独立（写各自的 dst 行、只读旧/新缓冲与 LUT），行数 ≥ <see cref="ParallelRowThreshold"/>
            ///     时用 Parallel.For 按行分给多核（16 线程机最早把中段超 20ms 的合成压到 6ms 以内，
            ///     少核机也线性受益；小环带走串行避免调度开销）；
            ///   · DrawSpan 用一阶差分递推 idx（每像素只做 1 次乘法 + 2 次加法，不再逐像素算 dx²）；
            ///   · BlendPixel 增加「无柔光两路混合」「纯新/旧 + 柔光两路」特判，减少一半乘法。
            ///   · 脏区直接取外圆外接矩形 ∩ 窗口（覆盖全部被重写像素的安全上界，不再跨行聚合 min/max，
            ///     以便行循环可以完全无锁并行）。
            /// </para>
            /// </summary>
            public unsafe Int32Rect UpdateRingCore(byte* dst, int dstStride, double radius, double glowOpacity, double prevRadius)
            {
                PrepareFrameLuts(glowOpacity);

                double r = Math.Max(0.0001, radius);
                double prev = Math.Max(0.0001, prevRadius);
                double minR = Math.Min(r, prev);
                double maxR = Math.Max(r, prev);
                double inner = GlowInnerRatio * minR;
                double outer = maxR;
                double inner2 = inner * inner;
                double outer2 = outer * outer;

                float invSx = (float)(1.0 / ScaleX);
                float r2Scale = (float)((LutSize - 1) / (r * r));

                int yTop = (int)Math.Floor(OriginY - outer * ScaleY);
                int yBottom = (int)Math.Ceiling(OriginY + outer * ScaleY);
                if (yTop < 0) yTop = 0;
                if (yBottom > Height - 1) yBottom = Height - 1;
                if (yTop > yBottom) return new Int32Rect(0, 0, 0, 0);

                int dirtyX0 = (int)Math.Floor(OriginX - outer * ScaleX);
                int dirtyX1 = (int)Math.Ceiling(OriginX + outer * ScaleX);
                if (dirtyX0 < 0) dirtyX0 = 0;
                if (dirtyX1 > Width - 1) dirtyX1 = Width - 1;
                if (dirtyX0 > dirtyX1) return new Int32Rect(0, 0, 0, 0);

                fixed (byte* pOld = _oldPixels)
                fixed (byte* pNew = _newPixels)
                fixed (byte* pLutOld = _lutOld)
                fixed (byte* pLutNew = _lutNew)
                fixed (byte* pLutAcc = _lutAcc)
                {
                    int rowCount = yBottom - yTop + 1;
                    if (rowCount >= ParallelRowThreshold)
                    {
                        // 并行 lambda 只捕获 IntPtr（fixed 指针变量本身不允许被匿名方法捕获），
                        // fixed 块会一直持续到 Parallel.For 同步返回，期间地址有效。
                        IntPtr oldPtr = new IntPtr(pOld);
                        IntPtr newPtr = new IntPtr(pNew);
                        IntPtr dstPtr = new IntPtr(dst);
                        IntPtr lutOldPtr = new IntPtr(pLutOld);
                        IntPtr lutNewPtr = new IntPtr(pLutNew);
                        IntPtr lutAccPtr = new IntPtr(pLutAcc);
                        int stride = Stride;
                        int width = Width;
                        double originY = OriginY;
                        double originX = OriginX;
                        double scaleX = ScaleX;
                        double scaleY = ScaleY;
                        double innerSq = inner2;
                        double outerSq = outer2;

                        Parallel.For(yTop, yBottom + 1, y =>
                        {
                            double dyDip = ((y + 0.5) - originY) / scaleY;
                            double dy2 = dyDip * dyDip;
                            if (dy2 > outerSq) return;
                            ProcessRingRow(
                                (byte*)oldPtr + y * stride,
                                (byte*)newPtr + y * stride,
                                (byte*)dstPtr + y * dstStride,
                                dy2, innerSq, outerSq, width,
                                originX, scaleX, invSx, r2Scale,
                                (byte*)lutOldPtr, (byte*)lutNewPtr, (byte*)lutAccPtr);
                        });
                    }
                    else
                    {
                        for (int y = yTop; y <= yBottom; y++)
                        {
                            double dyDip = ((y + 0.5) - OriginY) / ScaleY;
                            double dy2 = dyDip * dyDip;
                            if (dy2 > outer2) continue;
                            ProcessRingRow(
                                pOld + y * Stride,
                                pNew + y * Stride,
                                dst + y * dstStride,
                                dy2, inner2, outer2, Width,
                                OriginX, ScaleX, invSx, r2Scale,
                                pLutOld, pLutNew, pLutAcc);
                        }
                    }
                }

                return new Int32Rect(dirtyX0, yTop, dirtyX1 - dirtyX0 + 1, yBottom - yTop + 1);
            }

            /// <summary>
            /// 处理环带内的一行：求外圆内 [xL, xR]，行穿过内圆时分左右两段（跳过内圆内已正确的纯色），
            /// 否则整段交给 DrawSpan。方法只读共享数据、只写本行 dst，可在多线程并行调用。
            /// </summary>
            private unsafe void ProcessRingRow(
                byte* oldRow,
                byte* newRow,
                byte* dstRow,
                double dy2,
                double inner2,
                double outer2,
                int width,
                double originX,
                double scaleX,
                float invSx,
                float r2Scale,
                byte* lutOld,
                byte* lutNew,
                byte* lutAcc)
            {
                double xo = Math.Sqrt(outer2 - dy2) * scaleX;
                int xL = (int)Math.Floor(originX - xo);
                int xR = (int)Math.Ceiling(originX + xo);
                if (xL < 0) xL = 0;
                if (xR > width - 1) xR = width - 1;
                if (xL > xR) return;

                float dy2f = (float)dy2;
                if (dy2 < inner2)
                {
                    double xh = Math.Sqrt(inner2 - dy2) * scaleX;
                    int innerLeftLimit = (int)Math.Floor(originX - xh);
                    int innerRightStart = (int)Math.Ceiling(originX + xh);

                    int leftEnd = Math.Min(xR, innerLeftLimit);
                    if (xL <= leftEnd)
                    {
                        DrawSpan(oldRow, newRow, dstRow, xL, leftEnd, dy2f, invSx, r2Scale, lutOld, lutNew, lutAcc);
                    }
                    int rightStart = Math.Max(xL, innerRightStart);
                    if (rightStart <= xR)
                    {
                        DrawSpan(oldRow, newRow, dstRow, rightStart, xR, dy2f, invSx, r2Scale, lutOld, lutNew, lutAcc);
                    }
                }
                else
                {
                    DrawSpan(oldRow, newRow, dstRow, xL, xR, dy2f, invSx, r2Scale, lutOld, lutNew, lutAcc);
                }
            }

            /// <summary>
            /// 按当前权重 LUT 重算一块矩形区域的像素（[x0,x1)×[y0,y1)，调用方需保证本帧已调用过
            /// <see cref="PrepareFrameLuts"/> 或 <see cref="UpdateRingCore"/>）。供原生覆盖窗每帧刷新按钮小区域：
            /// 按钮镜像叠上去之前先把该处底色按当前半径/柔光重新合成，避免旧镜像像素残留。
            /// </summary>
            public unsafe void RecomputeRect(byte* dst, int dstStride, int x0, int y0, int x1, int y1, double radius)
            {
                if (x0 < 0) x0 = 0;
                if (y0 < 0) y0 = 0;
                if (x1 > Width) x1 = Width;
                if (y1 > Height) y1 = Height;
                if (x0 >= x1 || y0 >= y1) return;

                double r = Math.Max(0.0001, radius);
                float invSx = (float)(1.0 / ScaleX);
                float invSy = (float)(1.0 / ScaleY);
                float r2Scale = (float)((LutSize - 1) / (r * r));

                fixed (byte* pOld = _oldPixels)
                fixed (byte* pNew = _newPixels)
                fixed (byte* pLutOld = _lutOld)
                fixed (byte* pLutNew = _lutNew)
                fixed (byte* pLutAcc = _lutAcc)
                {
                    for (int y = y0; y < y1; y++)
                    {
                        double dyDip = ((y + 0.5) - OriginY) / ScaleY;
                        double dy2 = dyDip * dyDip;
                        byte* oldRow = pOld + y * Stride;
                        byte* newRow = pNew + y * Stride;
                        byte* dstRow = dst + y * dstStride;
                        for (int x = x0; x < x1; x++)
                        {
                            double dxDip = ((x + 0.5) - OriginX) * invSx;
                            int idx = (int)((dxDip * dxDip + dy2) * r2Scale);
                            if (idx < 0) idx = 0;
                            else if (idx >= LutSize) idx = LutSize - 1;
                            BlendPixel(
                                oldRow + (x << 2), newRow + (x << 2), dstRow + (x << 2),
                                pLutOld[idx], pLutNew[idx], pLutAcc[idx],
                                _accB, _accG, _accR);
                        }
                    }
                }
            }

            /// <summary>
            /// 写一行内连续的一段像素（同一行、同一个环带）：r² 查 1024 档权重 LUT，
            /// 4 通道做 (旧×wOld + 新×wNew + 主色×wAcc + 127)/255 的整数混合（预乘 BGRA）。
            /// 纯旧图 / 纯新图权重特判直接 4 字节拷贝（环带内大部分像素落在纯色段）。
            /// </summary>
            private unsafe void DrawSpan(
                byte* oldRow,
                byte* newRow,
                byte* dstRow,
                int x0,
                int x1,
                float dy2f,
                float invSx,
                float r2Scale,
                byte* lutOld,
                byte* lutNew,
                byte* lutAcc)
            {
                // 一阶差分递推 dx²：dx 每像素 +step，dx² 每像素 += 2·dx·step + step²。
                // 每像素只剩 1 次乘法（乘 r2Scale 前先算标量索引），不再逐像素做浮点乘方；
                // 行内最多约 2800 像素，float 累积误差远小于 1 个 LUT 档（1024 档覆盖全半径²）。
                float oxF = (float)OriginX;
                float dx = ((float)(x0 + 0.5) - oxF) * invSx;
                float dx2 = dx * dx;
                float twoStep = invSx * 2f;
                float step2 = invSx * invSx;
                for (int x = x0; x <= x1; x++)
                {
                    int idx = (int)((dx2 + dy2f) * r2Scale);
                    if (idx < 0) idx = 0;
                    else if (idx >= LutSize) idx = LutSize - 1;

                    BlendPixel(
                        oldRow + (x << 2), newRow + (x << 2), dstRow + (x << 2),
                        lutOld[idx], lutNew[idx], lutAcc[idx],
                        _accB, _accG, _accR);

                    dx2 += dx * twoStep + step2;
                    dx += invSx;
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static unsafe void BlendPixel(
                byte* po, byte* pn, byte* pd,
                int wo, int wn, int ga,
                int accB, int accG, int accR)
            {
                if (wo == 255)
                {
                    *(uint*)pd = *(uint*)po;
                    return;
                }
                if (wn == 255)
                {
                    *(uint*)pd = *(uint*)pn;
                    return;
                }

                // 形状掩码：窗口圆角外 / 透明边缘（旧图与新图 alpha 均为 0 或不足 255）绝对不能
                // 被柔光层填上颜色或 alpha——原生分层覆盖窗没有主窗口的 Region 裁剪，不按形状 alpha
                // 收口会在圆角外露出一圈主色光晕，窗口化状态四角尤其明显。
                //   · 窗口内部 shape == 255：gaShape == ga，与原公式完全一致；
                //   · 圆角抗锯齿边缘 shape = 快照 alpha：柔光按 shape/255 比例渐隐，alpha 分量
                //     po[3]×wo + pn[3]×wn + shape×ga 除法后恰好还原形状 alpha；
                //   · 窗口外 shape == 0：柔光权重归零，输出全透明。
                int shape = po[3] > pn[3] ? po[3] : pn[3];
                int gaShape = shape == 255 ? ga : (shape * ga + 127) / 255;

                // 1016 位移位实现 floor(v/255)（v ≤ 255×255+127），比整数除法/C# 常量除法更稳更快。
                int v0 = po[0] * wo + pn[0] * wn + accB * gaShape + 127;
                int v1 = po[1] * wo + pn[1] * wn + accG * gaShape + 127;
                int v2 = po[2] * wo + pn[2] * wn + accR * gaShape + 127;
                int v3 = po[3] * wo + pn[3] * wn + shape * ga + 127;
                pd[0] = (byte)((v0 + 1 + (v0 >> 8)) >> 8);
                pd[1] = (byte)((v1 + 1 + (v1 >> 8)) >> 8);
                pd[2] = (byte)((v2 + 1 + (v2 >> 8)) >> 8);
                pd[3] = (byte)((v3 + 1 + (v3 >> 8)) >> 8);
            }
        }

        /// <summary>
        /// WPF 位图覆盖层降级会话（原生覆盖窗不可用时使用）。
        /// 流程与 V2.11.16 初版一致：隐藏宿主原界面 → 挂一张 WriteableBitmap 覆盖层 + 按钮镜像层 →
        /// 每帧只更新环带并 AddDirtyRect。软件渲染下 WPF 仍会整窗呈递（实测约 28ms/帧），
        /// 但相对旧版径向渐变（175~220ms/帧）已流畅得多，作为原生路径失败时的兜底。
        /// </summary>
        private sealed class WpfRevealSession : IRevealSession
        {
            private readonly Panel _host;
            private readonly RevealSynthesis _syn;
            private readonly WriteableBitmap _bitmap;
            private readonly Image _overlay;
            private readonly Canvas? _buttonStage;
            private readonly int _dstStride;
            private readonly List<UIElement> _hiddenElements = new List<UIElement>();
            private readonly List<Visibility> _hiddenStates = new List<Visibility>();
            private readonly Stopwatch _clock = new Stopwatch();

            private double _lastRadius;
            private double _lastGlow;
            private bool _disposed;

            public unsafe WpfRevealSession(
                Panel host,
                RevealSynthesis syn,
                double dpiX,
                double dpiY,
                ButtonStageInfo? stage)
            {
                _host = host;
                _syn = syn;
                _buttonStage = stage?.Stage;

                _bitmap = new WriteableBitmap(syn.Width, syn.Height, dpiX, dpiY, PixelFormats.Pbgra32, null);
                _dstStride = _bitmap.BackBufferStride;
                _overlay = new Image
                {
                    Source = _bitmap,
                    Stretch = Stretch.Fill,
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    VerticalAlignment = VerticalAlignment.Stretch,
                    IsHitTestVisible = false,
                    Focusable = false,
                    SnapsToDevicePixels = true
                };
                // 位图与 host 同 DPI / 物理像素：Fill 铺回是 1:1 映射，NearestNeighbor 免去无意义的重采样。
                RenderOptions.SetBitmapScalingMode(_overlay, BitmapScalingMode.NearestNeighbor);

                // 初始帧（t = 0）：整窗先铺旧图（保证第一帧不会闪新主题），再画扩散起始小圆盘；
                // 收缩方向 t=0 全窗 l < 0.86 均为旧图且柔光为 0，整窗旧图就是正确结果，无需重写。
                double radius0 = syn.EvaluateRadius(0.0);
                double glow0 = syn.EvaluateGlowOpacity(0.0);
                _lastRadius = radius0;
                _lastGlow = glow0;

                _bitmap.Lock();
                try
                {
                    byte* dst = (byte*)_bitmap.BackBuffer;
                    syn.CopyOldTo(dst, _dstStride);
                    if (!syn.Converge)
                    {
                        // prevRadius = 0 让环带退化成整个 [0, R0] 小圆盘，把孔内纯新图内圈一并写正确。
                        syn.UpdateRingCore(dst, _dstStride, radius0, glow0, 0.0);
                    }
                    _bitmap.AddDirtyRect(new Int32Rect(0, 0, syn.Width, syn.Height));
                }
                finally
                {
                    _bitmap.Unlock();
                }
            }

            public void Start()
            {
                _hiddenElements.Clear();
                _hiddenStates.Clear();
                foreach (UIElement child in _host.Children)
                {
                    _hiddenElements.Add(child);
                    _hiddenStates.Add(child.Visibility);
                    child.Visibility = Visibility.Hidden;
                }

                SpanAcross(_host, _overlay, OverlayZIndex);
                if (_buttonStage != null) SpanAcross(_host, _buttonStage, OverlayZIndex + 2);

                _clock.Start();
                CompositionTarget.Rendering += OnRendering;
            }

            private unsafe void OnRendering(object? sender, EventArgs e)
            {
                if (_disposed) return;

                double t = _clock.Elapsed.TotalMilliseconds / DurationMs;
                if (t < 0.0) t = 0.0;
                if (t >= 1.0)
                {
                    CompleteSession(this);
                    return;
                }

                double radius = _syn.EvaluateRadius(t);
                double glow = _syn.EvaluateGlowOpacity(t);
                if (radius == _lastRadius && glow == _lastGlow) return;

                try
                {
                    _bitmap.Lock();
                    try
                    {
                        byte* dst = (byte*)_bitmap.BackBuffer;
                        Int32Rect dirty = _syn.UpdateRingCore(dst, _dstStride, radius, glow, _lastRadius);
                        if (dirty.Width > 0 && dirty.Height > 0)
                            _bitmap.AddDirtyRect(dirty);
                    }
                    finally
                    {
                        _bitmap.Unlock();
                    }
                    _lastRadius = radius;
                    _lastGlow = glow;
                }
                catch
                {
                    CompleteSession(this);
                }
            }

            public void Dispose()
            {
                if (_disposed) return;
                _disposed = true;

                try { _clock.Stop(); } catch { }
                try { CompositionTarget.Rendering -= OnRendering; } catch { }

                try
                {
                    if (_buttonStage != null) _host.Children.Remove(_buttonStage);
                    _host.Children.Remove(_overlay);
                }
                catch { }

                for (int i = _hiddenElements.Count - 1; i >= 0; i--)
                {
                    try { _hiddenElements[i].Visibility = _hiddenStates[i]; } catch { }
                }
                _hiddenElements.Clear();
                _hiddenStates.Clear();

                try { _overlay.Source = null; } catch { }
            }
        }
    }
}
