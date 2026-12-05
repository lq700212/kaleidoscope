// =========================================================================
// KxFrostCore：毛玻璃算法内核（V1.7.0 新增，跨 WinForms / WPF 共用）
//
// 【为什么单独抽这一层（V1.7.0 双栈共用改造）】
//   第一版毛玻璃实现（IrisVision V2.18.40）只落在 WinForms 控件库
//   Kaleidoscope.UI.WinForms/KxFrost.cs 里：截屏、缩小、模糊、叠色、放大
//   全绑在 System.Drawing.Bitmap 上。WPF 宿主要用时要么复制一份算法、要么
//   被迫引用 WinForms（拖进整个 System.Windows.Forms）。两条路都不可接受。
//
//   本文件把"与 UI 框架无关的纯像素管线"抽出来：
//     · 输入/输出都是 byte[]（BGRA32 字节序，stride 可指定）；
//     · 不引用 System.Drawing、不引用 System.Windows、不引用 WinForms；
//     · 参数模型 KxFrostSettings 也只存 int/uint，两栈都能直接用。
//   平台适配层只剩"取像素 / 包成平台位图"两件薄事：
//     · WinForms：Kaleidoscope.UI.WinForms.KxFrost（Bitmap.LockBits 对接）；
//     · WPF：Kaleidoscope.UI.Views.KxWpfFrost（BitmapSource.CopyPixels 对接）。
//   两个 csproj 用 <Compile Include="..\Shared\KxFrostCore.cs" Link="..." />
//   链接**同一份源文件**（与主库 Core 层"源文件只有一份"的策略一致），
//   不会出现两套实现漂移。
//
// 【数据契约（改平台适配层先读）】
//   · 像素格式：BGRA32，每像素 4 字节，内存顺序 B,G,R,A（小端）。
//     WinForms 的 PixelFormat.Format32bppArgb 与 WPF 的 PixelFormats.Bgra32
//     都是这个顺序，所以两栈可以直接对接，不需要交换通道。
//   · stride：一行字节数（通常 = width × 4，但 GDI+ 允许带行尾 padding）。
//     内核按 stride 寻址，不假设紧凑排列；**要求 stride > 0**（自上而下）。
//   · TintArgb：磨砂色用 uint 0xAARRGGBB 表示（与 Color.ToArgb() 同布局），
//     避免依赖 System.Drawing.Color（WPF net8 目标不引 System.Drawing.Common）。
//
// 【算法（三段管线，改观感参数之前先读）】
//   ① 缩小（Downscale）：按 ScaleDown 做"块平均"（box filter）——
//      每个目标像素 = 对应 ScaleDown×ScaleDown 源块的四通道平均值。
//      纯整数运算、不依赖 GDI+/WIC；缩到 1/2 时既省算力又天然平滑。
//   ② 模糊（BoxBlur）：可分离盒式模糊，水平一轮 + 垂直一轮 = 一次方形模糊；
//      重复 Passes 轮后非常接近高斯（中心极限定理）。四通道合并扫描
//      （V1.7.0 性能优化）：原来按通道各扫一遍、垂直方向同一列跨行读 4 次，
//      1920×1080 全屏实测 ~190ms；合并后一次扫描累加 B/G/R/A，输出逐字节
//      不变，耗时约降一半。
//   ③ 叠磨砂色（ApplyTint）：在模糊图上按 SourceOver 混合半透明 Tint
//      （浅色主题偏白、深色主题深蓝黑），让底下内容"若隐若现"。
//      alpha 只负责提亮/压暗；**真正决定"透不透"的是模糊强度**
//      （V1.7.0 四档实拍：4×5·3 轮 = 纯色雾；2×3·2 轮 = 结构可见、文字不可读）。
//
//   管线由 Process() 一次跑完：缩小 → 模糊 → 叠色，返回紧凑小图。
//   放大**不在此层**：WinForms 用 GDI+ HighQualityBicubic（Upscale），
//   WPF 用 RenderTargetBitmap + BitmapScalingMode.HighQuality——各平台的原生
//   高质量插值都更好，没必要在托管层手写双三次。
//
// 【性能（1920×1080 → 960×540，ScaleDown=2 / Radius=3 / Passes=2）】
//   缩小 ~10ms + 模糊 ~85ms + 叠色 ~2ms，整体约 95~100ms；属于弹窗打开时的
//   一次性开销，不在每帧绘制路径上（宿主应缓存结果，OnPaint 直接贴）。
//
// 【线程与所有权】
//   纯托管、无静态可变状态，任意线程可并发调用；输入数组只读（除显式的
//   原地方法 BoxBlur/ApplyTint），返回的 byte[] 所有权归调用方。
// =========================================================================

using System;

namespace Kaleidoscope.UI.Frost;

/// <summary>
/// 毛玻璃参数（V1.7.0，跨 WinForms / WPF 共用）。
/// <para>默认值 = IrisVision V2.18.40 真实弹窗四档实拍后选定的"更透"档：
/// 缩小 2 倍 + 半径 3 的盒式模糊 2 轮 + 浅色主题 α90 磨砂色。
/// 宿主有自己的主题系统时用 <see cref="ForTheme"/> 一行取对应档，
/// 不需要依赖本库的 Token 层。</para>
/// <para>颜色用 uint 0xAARRGGBB（与 <c>System.Drawing.Color.ToArgb()</c> 同布局），
/// 以避免本层依赖 System.Drawing——WPF 的 net8.0-windows 目标不引
/// System.Drawing.Common，若这里用 Color 类型会逼 WPF 宿主加包。</para>
/// </summary>
public sealed class KxFrostSettings
{
    /// <summary>默认缩小倍数：缩到 1/2（V1.7.0 实拍定档）。</summary>
    public const int DefaultScaleDown = 2;

    /// <summary>默认模糊半径（像素，V1.7.0 实拍定档）。</summary>
    public const int DefaultRadius = 3;

    /// <summary>默认模糊轮数（V1.7.0 实拍定档；2 轮已非常接近高斯）。</summary>
    public const int DefaultPasses = 2;

    /// <summary>浅色主题默认磨砂色：A=90 / R=244 / G=248 / B=252（偏白，提亮雾化）。</summary>
    public const uint DefaultLightTintArgb = 0x5AF4F8FC;

    /// <summary>深色主题默认磨砂色：A=100 / R=20 / G=26 / B=36（深蓝黑，压暗保对比）。</summary>
    public const uint DefaultDarkTintArgb = 0x64141A24;

    /// <summary>缩小倍数（1~8；越大越省算力、也越模糊）。默认 2。</summary>
    public int ScaleDown { get; set; } = DefaultScaleDown;

    /// <summary>模糊半径（像素，1~50）。默认 3。</summary>
    public int Radius { get; set; } = DefaultRadius;

    /// <summary>模糊轮数（1~8；2~3 轮接近高斯）。默认 2。</summary>
    public int Passes { get; set; } = DefaultPasses;

    /// <summary>磨砂色（0xAARRGGBB；A=0 表示不叠色）。默认浅色档。</summary>
    public uint TintArgb { get; set; } = DefaultLightTintArgb;

    /// <summary>
    /// 按主题取一套默认参数：浅色偏白 α90 / 深色深蓝黑 α100（V1.7.0 实拍定档）。
    /// </summary>
    /// <param name="isDark">宿主当前是否深色主题（由宿主自己的主题系统判断）。</param>
    public static KxFrostSettings ForTheme(bool isDark)
    {
        return new KxFrostSettings
        {
            TintArgb = isDark ? DefaultDarkTintArgb : DefaultLightTintArgb,
        };
    }

    /// <summary>复制一份（宿主需要多档切换时避免互相影响）。</summary>
    public KxFrostSettings Clone()
    {
        return new KxFrostSettings
        {
            ScaleDown = ScaleDown,
            Radius = Radius,
            Passes = Passes,
            TintArgb = TintArgb,
        };
    }

    /// <summary>
    /// 把参数钳到安全范围并返回**新实例**（不改调用方对象）：
    /// ScaleDown 1~8、Radius 1~50、Passes 1~8。
    /// <para>为什么要钳：手滑填 0 会让模糊直接变成"原图"（等于没效果），
    /// 填 999 会在一张图上跑几十亿次加法把 UI 卡死——库层统一兜底，
    /// 宿主不必自己 Validate。</para>
    /// </summary>
    public KxFrostSettings Normalized()
    {
        KxFrostSettings copy = Clone();
        copy.ScaleDown = Clamp(copy.ScaleDown, 1, 8);
        copy.Radius = Clamp(copy.Radius, 1, 50);
        copy.Passes = Clamp(copy.Passes, 1, 8);
        return copy;
    }

    private static int Clamp(int value, int min, int max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }
}

/// <summary>
/// 毛玻璃算法内核（V1.7.0）：缩小 → 盒式模糊 → 叠磨砂色。
/// <para>所有方法只认 byte[]/int/uint，不依赖任何 UI 框架；WinForms 的
/// <c>KxFrost</c> 与 WPF 的 <c>KxWpfFrost</c> 都是本类的薄适配。</para>
/// </summary>
public static class KxFrostCore
{
    /// <summary>
    /// 一步跑完"缩小 → 模糊 → 叠磨砂色"，返回紧凑 BGRA32 小图。
    /// <para>输出尺寸 = (max(1, 源宽/ScaleDown), max(1, 源高/ScaleDown))，
    /// stride = 输出宽 × 4。宿主拿到后按平台方式包成位图，再自行放大到目标尺寸。</para>
    /// </summary>
    /// <param name="source">源像素（BGRA32，按 stride 排列）。</param>
    /// <param name="width">源宽（像素）。</param>
    /// <param name="height">源高（像素）。</param>
    /// <param name="stride">源一行字节数（须 ≥ width×4 且 &gt; 0）。</param>
    /// <param name="settings">参数；null = 默认档（2×3·2 + 浅色 α90）。</param>
    /// <param name="outputWidth">输出宽。</param>
    /// <param name="outputHeight">输出高。</param>
    /// <returns>新的 BGRA32 数组（紧凑 stride = outputWidth×4），调用方持有。</returns>
    public static byte[] Process(byte[] source, int width, int height, int stride,
        KxFrostSettings? settings, out int outputWidth, out int outputHeight)
    {
        ValidateSource(source, width, height, stride);

        KxFrostSettings options = (settings ?? new KxFrostSettings()).Normalized();
        byte[] small = Downscale(source, width, height, stride, options.ScaleDown,
            out outputWidth, out outputHeight);

        int smallStride = outputWidth * 4;
        BoxBlur(small, outputWidth, outputHeight, smallStride, options.Radius, options.Passes);
        ApplyTint(small, outputWidth, outputHeight, smallStride, options.TintArgb);
        return small;
    }

    /// <summary>
    /// 块平均缩小（box filter）：每个目标像素 = 对应 scaleDown×scaleDown
    /// 源块的四通道平均值。纯整数运算，无 GDI+/WIC 依赖。
    /// </summary>
    /// <param name="source">源像素（BGRA32）。</param>
    /// <param name="width">源宽。</param>
    /// <param name="height">源高。</param>
    /// <param name="stride">源一行字节数（&gt;0）。</param>
    /// <param name="scaleDown">缩小倍数（≤1 时只做紧凑复制）。</param>
    /// <param name="destWidth">输出宽（= max(1, width/scaleDown)）。</param>
    /// <param name="destHeight">输出高（= max(1, height/scaleDown)）。</param>
    /// <returns>新的紧凑 BGRA32 数组（stride = destWidth×4）。</returns>
    public static byte[] Downscale(byte[] source, int width, int height, int stride,
        int scaleDown, out int destWidth, out int destHeight)
    {
        ValidateSource(source, width, height, stride);

        if (scaleDown < 1) scaleDown = 1;
        destWidth = Math.Max(1, width / scaleDown);
        destHeight = Math.Max(1, height / scaleDown);

        int destStride = destWidth * 4;
        byte[] dest = new byte[destStride * destHeight];

        // 1:1 —— 只去掉行尾 padding，复制成紧凑格式
        if (scaleDown == 1)
        {
            for (int y = 0; y < destHeight; y++)
            {
                Buffer.BlockCopy(source, y * stride, dest, y * destStride, destStride);
            }
            return dest;
        }

        // 逐目标像素取源块平均；源宽/高不整除时最后一块按实际覆盖范围算
        for (int dy = 0; dy < destHeight; dy++)
        {
            int y0 = dy * scaleDown;
            int y1 = Math.Min(y0 + scaleDown, height);
            int blockHeight = y1 - y0;

            for (int dx = 0; dx < destWidth; dx++)
            {
                int x0 = dx * scaleDown;
                int x1 = Math.Min(x0 + scaleDown, width);
                int blockWidth = x1 - x0;
                int count = blockWidth * blockHeight;

                int sumB = 0, sumG = 0, sumR = 0, sumA = 0;
                for (int y = y0; y < y1; y++)
                {
                    int row = y * stride;
                    for (int x = x0; x < x1; x++)
                    {
                        int i = row + x * 4;
                        sumB += source[i];
                        sumG += source[i + 1];
                        sumR += source[i + 2];
                        sumA += source[i + 3];
                    }
                }

                int o = dy * destStride + dx * 4;
                dest[o] = (byte)(sumB / count);
                dest[o + 1] = (byte)(sumG / count);
                dest[o + 2] = (byte)(sumR / count);
                dest[o + 3] = (byte)(sumA / count);
            }
        }

        return dest;
    }

    /// <summary>
    /// 对 BGRA32 位图做可分离盒式模糊（原地修改）。
    /// <para>V1.7.0 性能优化：水平/垂直方向都把 B/G/R/A 四通道合并成一次
    /// 扫描（共享下标计算），输出与"按通道各扫一遍"逐字节一致。</para>
    /// </summary>
    /// <param name="buffer">目标像素（BGRA32；长度须 ≥ stride×height）。</param>
    /// <param name="width">宽。</param>
    /// <param name="height">高。</param>
    /// <param name="stride">一行字节数（&gt;0，通常 = width×4）。</param>
    /// <param name="radius">模糊半径（像素，≥1；窗口宽 = 2×radius+1）。</param>
    /// <param name="passes">重复轮数（≥1；2~3 轮即接近高斯）。</param>
    public static void BoxBlur(byte[] buffer, int width, int height, int stride,
        int radius, int passes)
    {
        ValidateBuffer(buffer, width, height, stride);
        if (radius < 1 || passes < 1) return;

        int bytes = stride * height;
        byte[] src = new byte[bytes];
        byte[] dst = new byte[bytes];
        Buffer.BlockCopy(buffer, 0, dst, 0, bytes);

        int window = radius * 2 + 1;
        for (int p = 0; p < passes; p++)
        {
            Buffer.BlockCopy(dst, 0, src, 0, bytes);
            BlurHorizontal(src, dst, stride, width, height, radius, window);

            Buffer.BlockCopy(dst, 0, src, 0, bytes);
            BlurVertical(src, dst, stride, width, height, radius, window);
        }

        Buffer.BlockCopy(dst, 0, buffer, 0, bytes);
    }

    /// <summary>
    /// 叠半透明磨砂色（原地修改，SourceOver 混合）。
    /// <para>公式与 GDI+ 的 SolidBrush 半透明填充一致：</para>
    /// <para><c>out = (tint × α + dst × (255−α) + 127) / 255</c></para>
    /// <para>结果 alpha 固定写 255（遮罩层是不透明的磨砂玻璃，不是半透明窗）。</para>
    /// </summary>
    /// <param name="buffer">目标像素（BGRA32）。</param>
    /// <param name="width">宽。</param>
    /// <param name="height">高。</param>
    /// <param name="stride">一行字节数（&gt;0）。</param>
    /// <param name="tintArgb">磨砂色 0xAARRGGBB；A=0 时直接返回。</param>
    public static void ApplyTint(byte[] buffer, int width, int height, int stride, uint tintArgb)
    {
        ValidateBuffer(buffer, width, height, stride);

        int alpha = (int)((tintArgb >> 24) & 0xFF);
        if (alpha <= 0) return;

        int tintR = (int)((tintArgb >> 16) & 0xFF);
        int tintG = (int)((tintArgb >> 8) & 0xFF);
        int tintB = (int)(tintArgb & 0xFF);

        if (alpha >= 255)
        {
            // 完全不透明：直接覆盖，省掉逐像素混合
            for (int y = 0; y < height; y++)
            {
                int row = y * stride;
                for (int x = 0; x < width; x++)
                {
                    int i = row + x * 4;
                    buffer[i] = (byte)tintB;
                    buffer[i + 1] = (byte)tintG;
                    buffer[i + 2] = (byte)tintR;
                    buffer[i + 3] = 255;
                }
            }
            return;
        }

        int inverse = 255 - alpha;
        for (int y = 0; y < height; y++)
        {
            int row = y * stride;
            for (int x = 0; x < width; x++)
            {
                int i = row + x * 4;
                buffer[i] = (byte)((tintB * alpha + buffer[i] * inverse + 127) / 255);
                buffer[i + 1] = (byte)((tintG * alpha + buffer[i + 1] * inverse + 127) / 255);
                buffer[i + 2] = (byte)((tintR * alpha + buffer[i + 2] * inverse + 127) / 255);
                buffer[i + 3] = 255;
            }
        }
    }

    // ────────────────────────────────────────────────────────────────────
    // 盒式模糊内核（src 读、dst 写，滑动窗口累加）
    // ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 水平方向：每行滑动窗口求平均（边缘按"复制边缘像素"处理）。
    /// <para>一次滑动同时累加 B/G/R/A 四个通道——原实现按通道各扫一遍整行，
    /// 同样数据反复读 4 次；合并后 4 个累加器共享一次下标计算，结果逐字节不变。</para>
    /// </summary>
    private static void BlurHorizontal(byte[] src, byte[] dst, int stride,
        int width, int height, int radius, int window)
    {
        int last = width - 1;
        for (int y = 0; y < height; y++)
        {
            int row = y * stride;

            // 初始窗口 [0-radius, 0+radius]：越界下标夹到边缘
            int sumB = 0, sumG = 0, sumR = 0, sumA = 0;
            for (int i = -radius; i <= radius; i++)
            {
                int index = row + Clamp(i, 0, last) * 4;
                sumB += src[index];
                sumG += src[index + 1];
                sumR += src[index + 2];
                sumA += src[index + 3];
            }

            for (int x = 0; x < width; x++)
            {
                int d = row + x * 4;
                dst[d] = (byte)(sumB / window);
                dst[d + 1] = (byte)(sumG / window);
                dst[d + 2] = (byte)(sumR / window);
                dst[d + 3] = (byte)(sumA / window);

                // 窗口右移一格：加右边新进、减左边移出（同样夹边缘）
                int addIndex = row + Clamp(x + radius + 1, 0, last) * 4;
                int subIndex = row + Clamp(x - radius, 0, last) * 4;
                sumB += src[addIndex] - src[subIndex];
                sumG += src[addIndex + 1] - src[subIndex + 1];
                sumR += src[addIndex + 2] - src[subIndex + 2];
                sumA += src[addIndex + 3] - src[subIndex + 3];
            }
        }
    }

    /// <summary>
    /// 垂直方向：每列滑动窗口求平均（逻辑同水平，步长换 stride）。
    /// <para>垂直访存缓存不友好，原实现每列跨行读 4 遍是 1920×1080 全屏下
    /// ~190ms 的主要耗时点；四通道合并后只跨行读 1 遍。</para>
    /// </summary>
    private static void BlurVertical(byte[] src, byte[] dst, int stride,
        int width, int height, int radius, int window)
    {
        int last = height - 1;
        for (int x = 0; x < width; x++)
        {
            int col = x * 4;

            int sumB = 0, sumG = 0, sumR = 0, sumA = 0;
            for (int i = -radius; i <= radius; i++)
            {
                int index = Clamp(i, 0, last) * stride + col;
                sumB += src[index];
                sumG += src[index + 1];
                sumR += src[index + 2];
                sumA += src[index + 3];
            }

            for (int y = 0; y < height; y++)
            {
                int d = y * stride + col;
                dst[d] = (byte)(sumB / window);
                dst[d + 1] = (byte)(sumG / window);
                dst[d + 2] = (byte)(sumR / window);
                dst[d + 3] = (byte)(sumA / window);

                int addIndex = Clamp(y + radius + 1, 0, last) * stride + col;
                int subIndex = Clamp(y - radius, 0, last) * stride + col;
                sumB += src[addIndex] - src[subIndex];
                sumG += src[addIndex + 1] - src[subIndex + 1];
                sumR += src[addIndex + 2] - src[subIndex + 2];
                sumA += src[addIndex + 3] - src[subIndex + 3];
            }
        }
    }

    /// <summary>把下标夹到 [min,max]（盒式模糊的边缘处理）。</summary>
    private static int Clamp(int value, int min, int max)
    {
        if (value < min) return min;
        if (value > max) return max;
        return value;
    }

    // ────────────────────────────────────────────────────────────────────
    // 参数校验（库层兜底，避免调用方传错时得到难排查的越界/花屏）
    // ────────────────────────────────────────────────────────────────────

    private static void ValidateSource(byte[] source, int width, int height, int stride)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));
        if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width), "宽度必须大于 0。");
        if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height), "高度必须大于 0。");
        if (stride < width * 4)
            throw new ArgumentOutOfRangeException(nameof(stride), "stride 必须 ≥ width×4（BGRA32）。");
        if (source.Length < stride * height)
            throw new ArgumentException("source 长度不足以容纳 stride×height 像素。", nameof(source));
    }

    private static void ValidateBuffer(byte[] buffer, int width, int height, int stride)
    {
        ValidateSource(buffer, width, height, stride);
    }
}
