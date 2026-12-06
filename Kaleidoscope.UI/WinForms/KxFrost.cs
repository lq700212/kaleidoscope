// =========================================================================
// KxFrost：WinForms 侧毛玻璃背景工具（V1.7.0 新增，IrisVision 反哺）
//
// 【分层（V1.7.0 双栈重构，改代码前先读）】
//   算法内核已抽到 **Kaleidoscope.UI/Shared/KxFrostCore.cs**，与 WPF 侧
//   KxWpfFrost 共用同一份源文件：
//     · KxFrostCore  = 缩小（块平均）+ 盒式模糊 + 叠磨砂色，纯 byte[] 运算，
//                      不引用 System.Drawing / System.Windows；
//     · 本文件       = 只做 System.Drawing 适配：
//                      截屏（Graphics.CopyFromScreen）→ Bitmap.LockBits 取像素
//                      → KxFrostCore.Process → 包回 Bitmap；
//                      放大用 GDI+ HighQualityBicubic（Upscale）。
//   宿主 API 保持不变：Blur / BoxBlur / CaptureScreen / Upscale / CreateBackdrop。
//
// 【干什么】
//   一步生成"全屏毛玻璃背景"：截屏 → 缩小 → 多轮盒式模糊（近似高斯）→
//   叠一层半透明磨砂色 → 双三次预放大回目标尺寸。宿主在 OnPaintBackground
//   里直接 DrawImageUnscaled 贴这张缓存图，观感就是"底下的界面被糊掉、
//   盖了一层磨砂玻璃"，但**不需要任何系统级毛玻璃 API**。
//   典型场景：全屏模态遮罩弹窗、登录遮罩、看图器背景、设置页弹出层。
//
// 【为什么不用 Windows 自带毛玻璃】
//   ① DwmEnableBlurBehindWindow：Win7 Aero 有效，Win8 起退化成纯色 tint
//      （没有模糊），Win10/11 观感不可控；
//   ② SetWindowCompositionAttribute + ACCENT_ENABLE_ACRYLICBLURBEHIND：
//      未文档化 API，Win10 1803+ 才有效，Win11 上有已知掉帧问题，且对
//      圆形 Region 窗口 / 全屏 TopMost 窗口行为不稳定；
//   ③ 工业上位机现场系统版本杂（Win7/Win10 都有），"截屏 + 自算模糊"是
//      唯一跨版本稳定、无外部依赖的做法。模态弹窗期间父窗体不可交互、
//      背景是静态的，截屏快照不会过时——这正是假毛玻璃成立的前提。
//
// 【观感定档（V1.7.0，IrisVision V2.18.40 真实弹窗四档实拍）】
//   KxFrostOptions 默认 = 2 倍缩小 + 半径 3 的盒式模糊 2 轮 + 浅色 α90 /
//   深色 α100。底层行列、按钮、标题栏轮廓可见，文字读不出，中央表盘清晰可读。
//   再清（1×1~2 轮 / α<80）就会读到底下文字、干扰读数，别再往下调。
//
// 【性能】
//   1920×1080 全屏实测约 95~100ms（缩小 ~10ms + 模糊 ~85ms + 叠色 ~2ms），
//   属于弹窗打开时的一次性开销；输出与旧实现观感一致（模糊内核逐字节一致，
//   缩小由 GDI+ 双三次改为块平均——毛玻璃场景肉眼看不出差别）。
//
// 【线程】
//   CreateBackdrop / Blur 为纯托管计算，可在任意线程调用（截屏 API
//   CopyFromScreen 建议在 UI 线程或已就绪的桌面会话中调用）；
//   返回的 Bitmap **所有权归调用方**（必须 Dispose）。
//
// 【怎么接（三步）】
//   ① OnShown（窗体 Opacity 仍为 0 时）截屏生成缓存：
//        _backdrop = KxFrost.TryCreateBackdrop(this, KxFrostOptions.ForTheme(AppTheme.IsDark));
//      （Try 版失败返回 null，宿主回退纯色底即可；要异常细节用 CreateBackdrop）
//   ② OnPaintBackground 原样贴（每帧零插值）：
//        if (_backdrop != null) { e.Graphics.DrawImageUnscaled(_backdrop, Point.Empty); return; }
//        e.Graphics.Clear(Color.White);
//   ③ Dispose 里释放：_backdrop?.Dispose();
// =========================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Kaleidoscope.UI.Frost;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// WinForms 侧毛玻璃参数（V1.7.0）：在共享内核 <see cref="KxFrostSettings"/>
/// 之上保留 <see cref="Color"/> 友好入口，方便 WinForms 宿主沿用原有写法。
/// <para>默认值 = IrisVision V2.18.40 实拍定档的"更透"档（2×3·2 轮 +
/// 浅色 α90）；要更强/更弱的模糊自己改属性（库会自动钳到安全范围）。</para>
/// </summary>
public sealed class KxFrostOptions
{
    /// <summary>默认缩小倍数：缩到 1/2（V1.7.0 定档）。</summary>
    public const int DefaultScaleDown = KxFrostSettings.DefaultScaleDown;

    /// <summary>默认模糊半径（像素，V1.7.0 定档）。</summary>
    public const int DefaultRadius = KxFrostSettings.DefaultRadius;

    /// <summary>默认模糊轮数（V1.7.0 定档，2 轮接近高斯）。</summary>
    public const int DefaultPasses = KxFrostSettings.DefaultPasses;

    /// <summary>浅色主题默认磨砂色（偏白，α90：提亮、雾化，但保留底层轮廓）。</summary>
    public static readonly Color DefaultLightTint =
        FromArgb(KxFrostSettings.DefaultLightTintArgb);

    /// <summary>深色主题默认磨砂色（深蓝黑，α100：压暗，保证浅色刻度可读）。</summary>
    public static readonly Color DefaultDarkTint =
        FromArgb(KxFrostSettings.DefaultDarkTintArgb);

    /// <summary>缩小倍数（≥1；越大越省算力、也越模糊）。默认 2。</summary>
    public int ScaleDown { get; set; } = DefaultScaleDown;

    /// <summary>模糊半径（像素，≥1）。默认 3。</summary>
    public int Radius { get; set; } = DefaultRadius;

    /// <summary>模糊轮数（≥1；2~3 轮接近高斯）。默认 2。</summary>
    public int Passes { get; set; } = DefaultPasses;

    /// <summary>磨砂色（半透明；A=0 表示不叠色）。默认浅色档。</summary>
    public Color Tint { get; set; } = DefaultLightTint;

    /// <summary>
    /// 按主题取一套默认参数：浅色偏白 α90 / 深色深蓝黑 α100（V1.7.0 定档）。
    /// 宿主有自己的主题系统时传 <c>isDark</c> 即可，不需要依赖本库的 Token 层。
    /// </summary>
    public static KxFrostOptions ForTheme(bool isDark)
    {
        return new KxFrostOptions
        {
            Tint = isDark ? DefaultDarkTint : DefaultLightTint,
        };
    }

    /// <summary>复制一份（宿主要多档切换时避免互相影响）。</summary>
    public KxFrostOptions Clone()
    {
        return new KxFrostOptions
        {
            ScaleDown = ScaleDown,
            Radius = Radius,
            Passes = Passes,
            Tint = Tint,
        };
    }

    /// <summary>
    /// 把参数钳到安全范围并返回**新实例**（不改调用方对象）：
    /// ScaleDown 1~8、Radius 1~50、Passes 1~8。
    /// <para>钳位规则与共享内核 <see cref="KxFrostSettings.Normalized"/> 同一套，
    /// 这里只是把结果转回 WinForms 的 Color 表示。</para>
    /// </summary>
    public KxFrostOptions Normalized()
    {
        KxFrostSettings normalized = ToSettings().Normalized();
        return new KxFrostOptions
        {
            ScaleDown = normalized.ScaleDown,
            Radius = normalized.Radius,
            Passes = normalized.Passes,
            Tint = FromArgb(normalized.TintArgb),
        };
    }

    /// <summary>
    /// 转成跨框架共享参数（算法层只认 uint ARGB，不依赖 System.Drawing）。
    /// </summary>
    public KxFrostSettings ToSettings()
    {
        return new KxFrostSettings
        {
            ScaleDown = ScaleDown,
            Radius = Radius,
            Passes = Passes,
            TintArgb = unchecked((uint)Tint.ToArgb()),
        };
    }

    /// <summary>uint 0xAARRGGBB → Color（unchecked：Alpha=255 时 int 为负数属正常）。</summary>
    private static Color FromArgb(uint argb)
    {
        return Color.FromArgb(unchecked((int)argb));
    }
}

/// <summary>
/// WinForms 侧毛玻璃背景工具（V1.7.0）。
/// <para>算法在共享内核 <see cref="KxFrostCore"/>；本类只负责 System.Drawing
/// 侧的三件事：截屏、Bitmap ↔ byte[] 转换、GDI+ 高质量放大。</para>
/// <para>所有返回的 <see cref="Bitmap"/> 都由调用方 Dispose，库不持有任何资源。</para>
/// </summary>
public static class KxFrost
{
    /// <summary>
    /// 对 32bppArgb 位图做可分离盒式模糊（原地修改）。
    /// <para>内部走共享内核 <see cref="KxFrostCore.BoxBlur"/>（四通道合并扫描）。</para>
    /// </summary>
    /// <param name="bitmap">目标位图（必须可写；内部会 LockBits 读写）。</param>
    /// <param name="radius">模糊半径（像素，≥1；窗口宽 = 2×radius+1）。</param>
    /// <param name="passes">重复轮数（≥1；2~3 轮即接近高斯）。</param>
    public static void BoxBlur(Bitmap bitmap, int radius, int passes)
    {
        if (bitmap == null) throw new ArgumentNullException(nameof(bitmap));

        byte[] buffer = ReadArgb(bitmap, out int width, out int height, out int stride);
        KxFrostCore.BoxBlur(buffer, width, height, stride, radius, passes);
        WriteArgb(bitmap, buffer);
    }

    /// <summary>
    /// 生成"毛玻璃"小图：缩小 → 盒式模糊 → 叠磨砂色（不放大）。
    /// <para>返回的图只有源图的 1/ScaleDown 大小；宿主绘制时用
    /// <see cref="Upscale"/> 放大铺满（放大插值会再平滑一次）。</para>
    /// </summary>
    /// <param name="source">背景源图（通常是一次截屏）。</param>
    /// <param name="options">参数；null = 默认档（2×3·2 轮 + 浅色 α90）。</param>
    /// <returns>新的位图，调用方负责 Dispose。</returns>
    public static Bitmap Blur(Bitmap source, KxFrostOptions? options)
    {
        KxFrostOptions opt = (options ?? new KxFrostOptions()).Normalized();
        return Blur(source, opt.ScaleDown, opt.Radius, opt.Passes, opt.Tint);
    }

    /// <summary>
    /// 生成"毛玻璃"小图（参数直给版，便于旧代码/探针直测）。
    /// </summary>
    /// <param name="source">背景源图（通常是一次截屏）。</param>
    /// <param name="scaleDown">缩小倍数（≥1；2 = 缩到 1/2）。</param>
    /// <param name="radius">模糊半径（建议 2~4）。</param>
    /// <param name="passes">模糊轮数（建议 2~3）。</param>
    /// <param name="tint">磨砂色（半透明；A=0 表示不叠色）。</param>
    /// <returns>新的位图，调用方负责 Dispose。</returns>
    public static Bitmap Blur(Bitmap source, int scaleDown, int radius, int passes, Color tint)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));

        var settings = new KxFrostSettings
        {
            ScaleDown = scaleDown,
            Radius = radius,
            Passes = passes,
            TintArgb = unchecked((uint)tint.ToArgb()),
        }.Normalized();

        byte[] src = ReadArgb(source, out int width, out int height, out int stride);
        byte[] small = KxFrostCore.Process(src, width, height, stride, settings,
            out int smallWidth, out int smallHeight);

        var result = new Bitmap(smallWidth, smallHeight, PixelFormat.Format32bppArgb);
        try
        {
            WriteArgb(result, small);
            return result;
        }
        catch
        {
            result.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 截屏（屏幕坐标区域）。
    /// <para>锁屏/远程会话断开/权限不足时 <see cref="Graphics.CopyFromScreen"/>
    /// 会抛异常——要"失败不崩"请用 <see cref="TryCreateBackdrop(Rectangle, KxFrostOptions?)"/>。</para>
    /// </summary>
    /// <returns>新的位图，调用方负责 Dispose。</returns>
    public static Bitmap CaptureScreen(Rectangle screenBounds)
    {
        if (screenBounds.Width <= 0 || screenBounds.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(screenBounds), "截屏区域必须为正尺寸。");

        var shot = new Bitmap(screenBounds.Width, screenBounds.Height,
            PixelFormat.Format32bppArgb);
        try
        {
            using (var graphics = Graphics.FromImage(shot))
            {
                graphics.CopyFromScreen(screenBounds.Location, Point.Empty, screenBounds.Size,
                    CopyPixelOperation.SourceCopy);
            }
            return shot;
        }
        catch
        {
            shot.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 把毛玻璃小图双三次放大到目标尺寸（预放大，供宿主每帧原样贴）。
    /// <para>关键细节：<see cref="ImageAttributes"/> 设 WrapMode.TileFlipXY，
    /// 让双三次采样在图像边缘"翻转"而不是取到图外的透明像素——否则全屏四边
    /// 1~2px 会发暗/半透明（宿主 2×2 纯色图放大实测边缘 A=69，探针坐实）。</para>
    /// </summary>
    /// <param name="small">Blur 返回的小图（不会被修改/释放）。</param>
    /// <param name="targetSize">目标尺寸（通常 = 窗体 ClientSize）。</param>
    /// <returns>新的位图，调用方负责 Dispose。</returns>
    public static Bitmap Upscale(Bitmap small, Size targetSize)
    {
        if (small == null) throw new ArgumentNullException(nameof(small));

        int width = Math.Max(1, targetSize.Width);
        int height = Math.Max(1, targetSize.Height);

        var full = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        try
        {
            using (var graphics = Graphics.FromImage(full))
            using (var attributes = new ImageAttributes())
            {
                attributes.SetWrapMode(WrapMode.TileFlipXY);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.DrawImage(small,
                    new Rectangle(0, 0, width, height),
                    0, 0, small.Width, small.Height,
                    GraphicsUnit.Pixel, attributes);
            }
            return full;
        }
        catch
        {
            full.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 一步生成**全屏毛玻璃背景**：截屏 → 缩小+模糊+叠磨砂色 → 双三次预放大。
    /// <para>按控件客户区截屏（<c>PointToScreen(Point.Empty)</c> + <c>ClientSize</c>）：
    /// 无边框全屏窗体的客户区就是整块屏幕；普通窗体取的是它自己的矩形。</para>
    /// </summary>
    /// <param name="control">提供截屏区域与目标尺寸的控件（通常是弹窗自身）。</param>
    /// <param name="options">参数；null = 默认档。</param>
    /// <returns>与控件客户区同尺寸的位图（调用方 Dispose）。</returns>
    public static Bitmap CreateBackdrop(Control control, KxFrostOptions? options = null)
    {
        if (control == null) throw new ArgumentNullException(nameof(control));

        Rectangle bounds = control.ClientRectangle;
        bounds.Location = control.PointToScreen(Point.Empty);
        return CreateBackdrop(bounds, options);
    }

    /// <summary>
    /// 一步生成全屏毛玻璃背景（失败返回 null，不抛）。
    /// <para>远程桌面/锁屏/权限异常都返回 null，宿主回退纯色底即可——
    /// 毛玻璃只是观感，绝不能让一个背景截图失败拖垮整个弹窗。</para>
    /// </summary>
    public static Bitmap? TryCreateBackdrop(Control control, KxFrostOptions? options = null)
    {
        try
        {
            return CreateBackdrop(control, options);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 一步生成全屏毛玻璃背景（指定屏幕坐标区域）。
    /// </summary>
    /// <param name="screenBounds">截屏区域（屏幕坐标）兼目标尺寸。</param>
    /// <param name="options">参数；null = 默认档。</param>
    /// <returns>与 screenBounds 同尺寸的位图（调用方 Dispose）。</returns>
    public static Bitmap CreateBackdrop(Rectangle screenBounds, KxFrostOptions? options = null)
    {
        if (screenBounds.Width <= 0 || screenBounds.Height <= 0)
            throw new ArgumentOutOfRangeException(nameof(screenBounds), "截屏区域必须为正尺寸。");

        KxFrostOptions opt = (options ?? new KxFrostOptions()).Normalized();
        using (Bitmap shot = CaptureScreen(screenBounds))
        using (Bitmap small = Blur(shot, opt))
        {
            return Upscale(small, screenBounds.Size);
        }
    }

    /// <summary>
    /// 一步生成全屏毛玻璃背景（指定屏幕坐标区域，失败返回 null，不抛）。
    /// </summary>
    public static Bitmap? TryCreateBackdrop(Rectangle screenBounds, KxFrostOptions? options = null)
    {
        try
        {
            return CreateBackdrop(screenBounds, options);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 用"已经截好的屏幕图"生成毛玻璃背景（V1.8.1 实时刷新专用入口）。
    /// <para>【为什么需要单独一个入口】<see cref="CreateBackdrop(Rectangle, KxFrostOptions?)"/>
    /// 内部自己截屏，而实时刷新必须在"调用方已把遮罩/弹窗排除出捕获"的作用域里截屏
    /// （见 KxCaptureGuard）——两次截屏的时机不同，排除就失效、会把毛玻璃自己糊进去。
    /// 所以拆成"调用方截屏（带排除）→ 本方法只做缩图+模糊+叠色+放大"。</para>
    /// </summary>
    /// <param name="capture">已截好的整屏图（不会被修改/释放）。</param>
    /// <param name="targetSize">目标尺寸（通常 = 窗体 ClientSize）。</param>
    /// <param name="options">参数；null = 默认档。</param>
    /// <returns>与 targetSize 同尺寸的新位图（调用方 Dispose）。</returns>
    public static Bitmap CreateBackdropFromCapture(Bitmap capture, Size targetSize,
        KxFrostOptions? options = null)
    {
        if (capture == null) throw new ArgumentNullException(nameof(capture));

        KxFrostOptions opt = (options ?? new KxFrostOptions()).Normalized();
        using (Bitmap small = Blur(capture, opt))
        {
            return Upscale(small, targetSize);
        }
    }

    // ────────────────────────────────────────────────────────────────────
    // 实时刷新辅助：帧采样 / 帧比较（V1.8.1）
    // ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 按固定步长抽样位图中心点像素（V1.8.1，实时毛玻璃帧去重用）。
    /// <para>【为什么需要】实时刷新默认 300ms 一帧，而模糊运算是整个链路最贵的一步
    /// （1920×1080 实测 ~95ms）。用户背景大部分时间是静止的（没滚动/没动画），
    /// 用几百个采样点比较就能判断"这一帧和上一帧完全一样"→ 直接跳过模糊，
    /// 静止场景 CPU 从 ~30% 降到 ~3%。</para>
    /// <para>采样点取每个步长格子的中心（不是左上角）：避免恰好踩在窗口边框/
    /// 纯色分隔线上，导致"内容变了但采样没变"的漏检。</para>
    /// </summary>
    /// <param name="bitmap">要采样的位图（通常是一次截屏）。</param>
    /// <param name="step">采样步长（像素，≥4；32 = 每 32×32 取一点）。</param>
    /// <returns>按行优先排列的 ARGB 采样值数组。</returns>
    public static int[] SamplePixels(Bitmap bitmap, int step)
    {
        if (bitmap == null) throw new ArgumentNullException(nameof(bitmap));

        step = Math.Max(4, step);
        int cols = Math.Max(1, bitmap.Width / step);
        int rows = Math.Max(1, bitmap.Height / step);
        var samples = new int[cols * rows];

        Rectangle rect = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            if (data.Stride < 0)
                throw new InvalidOperationException("暂不支持负 stride 的位图。");

            int index = 0;
            for (int row = 0; row < rows; row++)
            {
                int y = Math.Min(bitmap.Height - 1, row * step + step / 2);
                IntPtr rowPtr = IntPtr.Add(data.Scan0, y * data.Stride);
                for (int col = 0; col < cols; col++)
                {
                    int x = Math.Min(bitmap.Width - 1, col * step + step / 2);
                    samples[index++] = Marshal.ReadInt32(rowPtr, x * 4);
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        return samples;
    }

    /// <summary>
    /// 比较两帧采样是否完全相同（V1.8.1，帧去重用）。
    /// <para>null 只与 null 相等；长度不同视为不同（窗口尺寸变了）。</para>
    /// </summary>
    public static bool SamplesEqual(int[]? a, int[]? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a == null || b == null || a.Length != b.Length) return false;

        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] != b[i]) return false;
        }
        return true;
    }

    // ────────────────────────────────────────────────────────────────────
    // System.Drawing 适配：Bitmap ↔ BGRA32 byte[]
    // ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 把位图读成紧凑/带 padding 的 BGRA32 字节数组。
    /// <para>LockBits 指定 Format32bppArgb：源不是 32bpp 时 GDI+ 会自动转换一次。
    /// stride 取绝对值（GDI+ 对 Bitmap 通常返回正 stride；负 stride 属未支持路径）。</para>
    /// </summary>
    private static byte[] ReadArgb(Bitmap bitmap, out int width, out int height, out int stride)
    {
        width = bitmap.Width;
        height = bitmap.Height;

        var rect = new Rectangle(0, 0, width, height);
        BitmapData data = bitmap.LockBits(rect, ImageLockMode.ReadOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            if (data.Stride < 0)
                throw new InvalidOperationException("暂不支持负 stride 的位图（bitmap 请使用 top-down 格式）。");

            stride = data.Stride;
            byte[] buffer = new byte[stride * height];
            Marshal.Copy(data.Scan0, buffer, 0, buffer.Length);
            return buffer;
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }

    /// <summary>
    /// 把 BGRA32 字节数组写回位图（按目标位图实际 stride 逐行拷贝，兼容行尾 padding）。
    /// </summary>
    private static void WriteArgb(Bitmap bitmap, byte[] buffer)
    {
        int width = bitmap.Width;
        int height = bitmap.Height;
        int rowBytes = width * 4;

        var rect = new Rectangle(0, 0, width, height);
        BitmapData data = bitmap.LockBits(rect, ImageLockMode.WriteOnly,
            PixelFormat.Format32bppArgb);
        try
        {
            if (data.Stride < 0)
                throw new InvalidOperationException("暂不支持负 stride 的位图（bitmap 请使用 top-down 格式）。");

            int stride = data.Stride;
            if (stride == rowBytes)
            {
                Marshal.Copy(buffer, 0, data.Scan0, buffer.Length);
            }
            else
            {
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(buffer, y * rowBytes,
                        IntPtr.Add(data.Scan0, y * stride), rowBytes);
                }
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
