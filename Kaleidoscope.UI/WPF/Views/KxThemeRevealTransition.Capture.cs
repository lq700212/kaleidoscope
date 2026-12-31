using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// KxThemeRevealTransition 的快照捕获（V2.11.19 新增）：
    ///   · 旧主题快照：优先 <c>PrintWindow(PW_RENDERFULLCONTENT=2)</c> 直接从窗口合成表面取像素
    ///     （本机 1800×1030@125% 实测 12.9~25.0ms，比 RenderTargetBitmap 约 40~54ms 快 20~30ms；
    ///     窗口失焦 / 被遮挡 / 移出屏幕时仍能抓到窗口自身画面）；PrintWindow 得到的像素 alpha 恒为 255
    ///     （预乘 RGB），四角按根圆角几何重建 alpha；条件不满足（无句柄 / 窗口矩形与 host 不一致 /
    ///     圆角信息未知 / PrintWindow 失败 / 异常）一律回退 RenderTargetBitmap，与旧版行为完全等价；
    ///   · 新主题快照：换肤后屏幕/窗口表面尚未重呈递，PrintWindow 只能拿到旧图（实测 B1/B2/B3：
    ///     强制 Render、RedrawWindow(UPDATENOW)、等一帧 Rendering 再抓 PrintWindow 要么仍是旧图、
    ///     要么总耗时与同步 RTB 持平），所以新图继续用 RenderTargetBitmap。
    /// </summary>
    public static partial class KxThemeRevealTransition
    {
        /// <summary>
        /// 冻结快照（V2.11.19 起旧图 PrintWindow / 新图 RTB 统一成同一种表示）。
        /// <see cref="Pixels"/> 为紧密排列的 32bpp 预乘 BGRA 字节（stride = PixelWidth × 4）。
        /// </summary>
        private sealed class SnapshotData
        {
            public readonly byte[] Pixels;
            public readonly int PixelWidth;
            public readonly int PixelHeight;
            public readonly double DpiX;
            public readonly double DpiY;

            public SnapshotData(byte[] pixels, int pixelWidth, int pixelHeight, double dpiX, double dpiY)
            {
                Pixels = pixels;
                PixelWidth = pixelWidth;
                PixelHeight = pixelHeight;
                DpiX = dpiX;
                DpiY = dpiY;
            }
        }

        private const uint PW_RENDERFULLCONTENT = 0x00000002;
        private const uint CaptureDibRgbColors = 0;

        // V2.11.19：旧/新快照各复用一块固定像素缓冲，避免每次换肤分配 2 × ~7.4MB 大对象堆数组
        // 触发 gen1/gen2 GC（实测同步链里发生 GC 会让收尾/动画偶发卡顿且 syncMs 抖动 15~35ms）。
        // 两块缓冲不共用（旧图在换肤后还要保留到动画结束）；单 UI 线程顺序调用，无并发访问。
        private static byte[]? s_oldSnapshotBuffer;
        private static byte[]? s_newSnapshotBuffer;

        /// <summary>取（或按新尺寸重建）某块快照像素缓冲；尺寸不变时零分配复用。</summary>
        private static byte[] RentSnapshotBuffer(ref byte[]? slot, int length)
        {
            byte[]? buffer = slot;
            if (buffer == null || buffer.Length != length)
            {
                buffer = new byte[length];
                slot = buffer;
            }
            return buffer;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CaptureRect
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct CaptureBitmapInfoHeader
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
        private struct CaptureBitmapInfo
        {
            public CaptureBitmapInfoHeader bmiHeader;
            public uint bmiColors;
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hwnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetWindowRect(IntPtr hwnd, out CaptureRect lpRect);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateCompatibleDC(IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateDIBSection(IntPtr hdc, ref CaptureBitmapInfo pbmi, uint usage, out IntPtr bits, IntPtr hSection, uint offset);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr SelectObject(IntPtr hdc, IntPtr hObject);

        [DllImport("gdi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteObject(IntPtr hObject);

        /// <summary>
        /// 在 host 当前 DIP 尺寸与 DPI 下算出物理像素宽高（与 RTB 捕获同一口径，保证新旧图尺寸一致）。
        /// </summary>
        private static void ResolveSnapshotMetrics(
            FrameworkElement source,
            FrameworkElement sizingTarget,
            out int pixelWidth,
            out int pixelHeight,
            out double dpiX,
            out double dpiY,
            out double scaleX,
            out double scaleY)
        {
            double width = sizingTarget.ActualWidth;
            double height = sizingTarget.ActualHeight;

            scaleX = 1.0;
            scaleY = 1.0;
            try
            {
                DpiScale dpi = VisualTreeHelper.GetDpi(source);
                if (dpi.DpiScaleX > 0) scaleX = dpi.DpiScaleX;
                if (dpi.DpiScaleY > 0) scaleY = dpi.DpiScaleY;
            }
            catch { }

            pixelWidth = Math.Max(1, (int)Math.Ceiling(width * scaleX));
            pixelHeight = Math.Max(1, (int)Math.Ceiling(height * scaleY));
            dpiX = 96.0 * scaleX;
            dpiY = 96.0 * scaleY;
        }

        /// <summary>
        /// 捕获旧主题快照（换肤前调用）：优先 PrintWindow(2)，不满足条件或失败则回退 RTB。
        /// 两条路径抛出的异常都由调用方按“旧图捕获失败 → 不换肤返回 false”处理。
        /// </summary>
        private static SnapshotData CaptureOldSnapshot(FrameworkElement source, FrameworkElement sizingTarget)
        {
            ResolveSnapshotMetrics(source, sizingTarget, out int pixelWidth, out int pixelHeight,
                out double dpiX, out double dpiY, out double scaleX, out double scaleY);
            byte[] buffer = RentSnapshotBuffer(ref s_oldSnapshotBuffer, pixelWidth * 4 * pixelHeight);

            try
            {
                SnapshotData? captured = TryCaptureWithPrintWindow(
                    source, sizingTarget, pixelWidth, pixelHeight, dpiX, dpiY, scaleX, scaleY, buffer);
                if (captured != null) return captured;
            }
            catch { }

            return CaptureWithRtb(source, pixelWidth, pixelHeight, dpiX, dpiY, buffer);
        }

        /// <summary>
        /// 捕获新主题快照（换肤 + UpdateLayout 之后调用）：必须走 RTB 才能拿到新主题画面
        /// （见类头注释：PrintWindow 此时仍返回旧主题）。
        /// </summary>
        private static SnapshotData CaptureNewSnapshot(FrameworkElement source, FrameworkElement sizingTarget)
        {
            ResolveSnapshotMetrics(source, sizingTarget, out int pixelWidth, out int pixelHeight,
                out double dpiX, out double dpiY, out _, out _);
            byte[] buffer = RentSnapshotBuffer(ref s_newSnapshotBuffer, pixelWidth * 4 * pixelHeight);
            return CaptureWithRtb(source, pixelWidth, pixelHeight, dpiX, dpiY, buffer);
        }

        /// <summary>
        /// RenderTargetBitmap 捕获（新图主路径 + 旧图的回退路径）。
        /// 按 DPI 放大物理像素并写入同一 DPI，位图按 host 的 DIP 宽高铺回时与物理像素 1:1 对齐。
        /// </summary>
        private static SnapshotData CaptureWithRtb(
            FrameworkElement source, int pixelWidth, int pixelHeight, double dpiX, double dpiY, byte[] buffer)
        {
            RenderTargetBitmap bitmap = new RenderTargetBitmap(
                pixelWidth, pixelHeight, dpiX, dpiY, PixelFormats.Pbgra32);
            bitmap.Render(source);
            bitmap.Freeze();
            int stride = pixelWidth * 4;
            bitmap.CopyPixels(buffer, stride, 0);
            return new SnapshotData(buffer, pixelWidth, pixelHeight, dpiX, dpiY);
        }

        /// <summary>
        /// 尝试用 <c>PrintWindow(PW_RENDERFULLCONTENT=2)</c> 捕获窗口内容。返回 null 表示当前条件
        /// 不适合（调用方回退 RTB）；不抛异常给调用方以外的错误处理。
        /// </summary>
        private static SnapshotData? TryCaptureWithPrintWindow(
            FrameworkElement source,
            FrameworkElement sizingTarget,
            int pixelWidth,
            int pixelHeight,
            double dpiX,
            double dpiY,
            double scaleX,
            double scaleY,
            byte[] pixels)
        {
            Window? window = Window.GetWindow(source);
            if (window == null) return null;
            IntPtr hwnd = IntPtr.Zero;
            try { hwnd = new WindowInteropHelper(window).Handle; } catch { }
            if (hwnd == IntPtr.Zero) return null;

            // PrintWindow 输出的是整窗口矩形（含非客户区）的物理像素。只有窗口矩形与 host 的
            // 物理尺寸、屏幕位置完全一致（无边框分层主窗的常态）才使用，否则可能截错区域/带进边框。
            if (!GetWindowRect(hwnd, out CaptureRect wr)) return null;
            if (wr.Right - wr.Left != pixelWidth || wr.Bottom - wr.Top != pixelHeight) return null;
            Point screen = sizingTarget.PointToScreen(new Point(0, 0));
            if (double.IsNaN(screen.X) || double.IsNaN(screen.Y)) return null;
            if (Math.Abs(wr.Left - screen.X) > 1.0 || Math.Abs(wr.Top - screen.Y) > 1.0) return null;

            // 四角圆角半径（缩放前的 DIP）必须能确定：有值按几何重建 alpha，全 0 视为直角，
            // 无法确定（既无根 Clip 又不是 Border）则放弃 PrintWindow、回退 RTB。
            if (!TryResolveCornerRadiiDip(source, sizingTarget, out double[] rxsDip, out double[] rysDip))
                return null;
            double[] rxs = new double[4];
            double[] rys = new double[4];
            for (int i = 0; i < 4; i++)
            {
                rxs[i] = Math.Max(0.0, rxsDip[i] * scaleX);
                rys[i] = Math.Max(0.0, rysDip[i] * scaleY);
            }

            IntPtr screenDc = GetDC(IntPtr.Zero);
            if (screenDc == IntPtr.Zero) return null;
            IntPtr memDc = IntPtr.Zero;
            IntPtr dib = IntPtr.Zero;
            IntPtr oldObject = IntPtr.Zero;
            try
            {
                memDc = CreateCompatibleDC(screenDc);
                if (memDc == IntPtr.Zero) return null;

                CaptureBitmapInfo bmi = new CaptureBitmapInfo();
                bmi.bmiHeader.biSize = (uint)Marshal.SizeOf(typeof(CaptureBitmapInfoHeader));
                bmi.bmiHeader.biWidth = pixelWidth;
                bmi.bmiHeader.biHeight = -pixelHeight; // 负高度 = top-down DIB，行序与合成缓冲一致
                bmi.bmiHeader.biPlanes = 1;
                bmi.bmiHeader.biBitCount = 32;
                bmi.bmiHeader.biCompression = 0; // BI_RGB
                dib = CreateDIBSection(screenDc, ref bmi, CaptureDibRgbColors, out IntPtr bits, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero || bits == IntPtr.Zero) return null;

                oldObject = SelectObject(memDc, dib);
                if (oldObject == IntPtr.Zero) return null;

                if (!PrintWindow(hwnd, memDc, PW_RENDERFULLCONTENT)) return null;

                Marshal.Copy(bits, pixels, 0, pixels.Length);

                // PrintWindow 的 alpha 恒为 255、RGB 已预乘（实测保留预乘值直接复用与 RTB 的
                // 平均绝对差仅 0.131）；只有四角抗锯齿区需要按根圆角几何重建 alpha，
                // alpha=0 的像素同时清零 RGB（预乘语义）。
                RebuildCornerAlpha(pixels, pixelWidth, pixelHeight, rxs, rys);
                return new SnapshotData(pixels, pixelWidth, pixelHeight, dpiX, dpiY);
            }
            finally
            {
                if (oldObject != IntPtr.Zero && memDc != IntPtr.Zero)
                {
                    try { SelectObject(memDc, oldObject); } catch { }
                }
                if (dib != IntPtr.Zero)
                {
                    try { DeleteObject(dib); } catch { }
                }
                if (memDc != IntPtr.Zero)
                {
                    try { DeleteDC(memDc); } catch { }
                }
                ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        /// <summary>
        /// 解析内容根的四角圆角半径（DIP，顺序：TopLeft / TopRight / BottomRight / BottomLeft）。
        /// 返回 false 表示无法确定圆角信息（调用方回退 RTB）；返回 true 时半径可以全 0（直角窗口）。
        /// <para>
        /// ① 优先取根元素的 <see cref="RectangleGeometry"/> Clip：<see cref="ChromeBorderlessWindow"/>
        /// 把 Clip 挂在内容根 Border 上并随最大化/还原同步（最大化时半径 0），与真实窗口透明区一致；
        /// ② 没有 Clip 时取 <see cref="Border.CornerRadius"/>；
        /// ③ 都不是则视为未知（不猜，回退 RTB 最稳）。
        /// </para>
        /// </summary>
        private static bool TryResolveCornerRadiiDip(
            FrameworkElement source, FrameworkElement sizingTarget, out double[] rxs, out double[] rys)
        {
            rxs = new double[4];
            rys = new double[4];

            RectangleGeometry? clip = source.Clip as RectangleGeometry ?? sizingTarget.Clip as RectangleGeometry;
            if (clip != null)
            {
                double rx = clip.RadiusX > 0 ? clip.RadiusX : 0.0;
                double ry = clip.RadiusY > 0 ? clip.RadiusY : 0.0;
                double maxR = Math.Min(clip.Rect.Width, clip.Rect.Height) * 0.5;
                if (maxR > 0)
                {
                    if (rx > maxR) rx = maxR;
                    if (ry > maxR) ry = maxR;
                }
                for (int i = 0; i < 4; i++)
                {
                    rxs[i] = rx;
                    rys[i] = ry;
                }
                return true;
            }

            Border? border = source as Border;
            if (border != null)
            {
                CornerRadius cr = border.CornerRadius;
                rxs[0] = Math.Max(0.0, cr.TopLeft);
                rys[0] = rxs[0];
                rxs[1] = Math.Max(0.0, cr.TopRight);
                rys[1] = rxs[1];
                rxs[2] = Math.Max(0.0, cr.BottomRight);
                rys[2] = rxs[2];
                rxs[3] = Math.Max(0.0, cr.BottomLeft);
                rys[3] = rxs[3];
                return true;
            }

            return false;
        }

        /// <summary>
        /// 按四角圆角椭圆几何重建 PrintWindow 输出的 alpha（每像素 4×4 超采样覆盖率，hits×255/16）。
        /// 只在四角「半径包围盒」内计算，其余像素保持 255；alpha=0 同时清零 RGB。
        /// 实测与 RTB alpha 在四角 60×60 区域的平均绝对差从 3.63 降到 0.20。
        /// </summary>
        private static void RebuildCornerAlpha(
            byte[] pixels, int width, int height, double[] rxs, double[] rys)
        {
            for (int corner = 0; corner < 4; corner++)
            {
                double rx = rxs[corner];
                double ry = rys[corner];
                if (rx <= 0.01 || ry <= 0.01) continue;

                bool right = corner == 1 || corner == 2;
                bool bottom = corner == 2 || corner == 3;
                int maxX = (int)Math.Ceiling(rx);
                int maxY = (int)Math.Ceiling(ry);
                if (maxX > width) maxX = width;
                if (maxY > height) maxY = height;
                if (maxX <= 0 || maxY <= 0) continue;

                double cx = rx;
                double cy = ry;
                for (int dy = 0; dy < maxY; dy++)
                {
                    int y = bottom ? height - 1 - dy : dy;
                    for (int dx = 0; dx < maxX; dx++)
                    {
                        int x = right ? width - 1 - dx : dx;
                        int hits = 0;
                        for (int sy = 0; sy < 4; sy++)
                        {
                            double py = y + (sy + 0.5) / 4.0;
                            double v = bottom ? height - py : py;
                            for (int sx = 0; sx < 4; sx++)
                            {
                                double px = x + (sx + 0.5) / 4.0;
                                double u = right ? width - px : px;
                                bool inside;
                                if (u < rx && v < ry)
                                {
                                    // 角内：落在以 (rx, ry) 为圆心的圆角椭圆内才算窗口内。
                                    double ex = (u - cx) / rx;
                                    double ey = (v - cy) / ry;
                                    inside = ex * ex + ey * ey <= 1.0;
                                }
                                else
                                {
                                    inside = true;
                                }
                                if (inside) hits++;
                            }
                        }
                        int offset = (y * width + x) * 4;
                        byte alpha = (byte)(hits * 255 / 16);
                        pixels[offset + 3] = alpha;
                        if (alpha == 0)
                        {
                            pixels[offset] = 0;
                            pixels[offset + 1] = 0;
                            pixels[offset + 2] = 0;
                        }
                    }
                }
            }
        }
    }
}
