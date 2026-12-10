// =========================================================================
// KxWpfFrost：WPF 侧毛玻璃背景工具（V2.6.0 新增，与 WinForms 侧 KxFrost 同源）
//
// 【分层（改代码前先读）】
//   算法内核 = **Kaleidoscope.UI/Shared/KxFrostCore.cs**（缩小 + 盒式模糊 +
//   叠磨砂色，纯 byte[]/BGRA32 运算，零 System.Drawing / 零 WPF 依赖）；
//   本文件只做 WPF 适配：
//     · BitmapSource → CopyPixels 取像素 → KxFrostCore.Process → 包回 BitmapSource；
//     · FrameworkElement → RenderTargetBitmap 渲染 → 模糊 → RenderTargetBitmap
//       高质量放大回元素像素尺寸。
//   两个平台共用同一份内核源文件（各 csproj 用 Compile Include 链接），
//   不会出现"WinForms 与 WPF 毛玻璃观感两套"的漂移。
//
// 【干什么】
//   给模态遮罩 / 登录遮罩 / 看图器背景生成"磨砂玻璃"图：
//   底下界面被糊掉、盖一层半透明磨砂色，前景控件保持清晰。
//   纯托管实现，不依赖系统毛玻璃 API——Win7/Win10/Win11 观感一致。
//
// 【两种用法（按场景选）】
//   ① 应用内遮罩（最常见）：遮罩层盖住某个已渲染的元素（主窗根 Grid/Window）——
//        var backdrop = KxWpfFrost.TryCreateBackdrop(mainRoot,
//                            KxFrostSettings.ForTheme(isDark));
//        MaskImage.Source = backdrop;              // Image 铺满遮罩层
//      **注意传"底下的内容元素"，不是透明的遮罩窗自身**：RenderTargetBitmap
//      渲染的是元素自己的视觉树，透明窗渲染出来是空的。
//   ② 整个桌面 / 其他应用窗口：WPF 没有跨窗口截屏的托管 API——
//      宿主用 Win32 BitBlt / 截图组件拿到 BitmapSource 后交给
//        var backdrop = KxWpfFrost.Blur(screenShot, settings);
//      Blur 返回的是 1/ScaleDown 小图（已冻结），宿主用 Image +
//      RenderOptions.BitmapScalingMode="HighQuality" 放大铺满即可；
//      要一次性拿到目标尺寸就再调 CreateBackdropFromBitmap 带目标尺寸。
//
// 【DPI】
//   CreateBackdrop 按元素实际 DPI 计算像素尺寸（VisualTreeHelper.GetDpi），
//   RenderTargetBitmap 的 dpi 参数同步换算——125%/150% 缩放下不会糊成低清。
//
// 【为什么不用系统毛玻璃】
//   与 WinForms 侧同一结论：DwmEnableBlurBehindWindow 在 Win8 起退化，
//   SetWindowCompositionAttribute 未文档化且 Win11 掉帧；工业现场系统版本杂，
//   "截屏/渲染 + 自算模糊"是唯一跨版本稳定、无外部依赖的做法。模态期间
//   底层内容静态，快照不会过时。
//
// 【线程】
//   · CreateBackdrop / CreateBackdropFromBitmap 内部创建 RenderTargetBitmap，
//     **必须在 UI（Dispatcher）线程调用**；
//   · Blur 只读 BitmapSource + 纯数组计算，输入已冻结时可在后台线程调用；
//     返回的 BitmapSource 已 Freeze，可安全跨线程。
//   · 返回对象由 WPF 托管、无需 Dispose（冻结后可长期缓存复用）。
// =========================================================================

using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Kaleidoscope.UI.Frost;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// WPF 侧毛玻璃背景工具（V2.6.0）。
/// <para>算法在共享内核 <see cref="KxFrostCore"/>，本类只做 BitmapSource /
/// RenderTargetBitmap 适配。</para>
/// <para>典型用法：<c>MaskImage.Source = KxWpfFrost.TryCreateBackdrop(mainRoot,
/// KxFrostSettings.ForTheme(isDark));</c></para>
/// </summary>
public static class KxWpfFrost
{
    /// <summary>
    /// 对任意 <see cref="BitmapSource"/> 生成毛玻璃**小图**（缩放 + 模糊 + 叠色）。
    /// <para>输出尺寸 = 源图 1/ScaleDown；已 Freeze，可跨线程缓存。
    /// 宿主用 Image 显示时设 <c>RenderOptions.BitmapScalingMode="HighQuality"</c>
    /// 放大即可（放大插值会再平滑一次）。</para>
    /// </summary>
    /// <param name="source">背景源图（截屏 / RenderTargetBitmap / 任意 BitmapSource）。</param>
    /// <param name="settings">参数；null = 默认档（2×3·2 + 浅色 α90）。</param>
    /// <returns>已冻结的小图。</returns>
    public static BitmapSource Blur(BitmapSource source, KxFrostSettings? settings = null)
    {
        if (source == null) throw new ArgumentNullException(nameof(source));

        // 统一成 Bgra32：共享内核按 BGRA 字节序处理，与 WPF 的 Bgra32 完全一致。
        // 源为 Pbgra32（RenderTargetBitmap 默认输出）时，FormatConvertedBitmap
        // 会正确反预乘；不透明像素（alpha=255）下没有任何数值差异。
        BitmapSource bgra = source.Format == PixelFormats.Bgra32
            ? source
            : new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

        int width = bgra.PixelWidth;
        int height = bgra.PixelHeight;
        int stride = width * 4;
        byte[] pixels = new byte[stride * height];
        bgra.CopyPixels(pixels, stride, 0);

        byte[] small = KxFrostCore.Process(pixels, width, height, stride, settings,
            out int smallWidth, out int smallHeight);

        BitmapSource result = BitmapSource.Create(smallWidth, smallHeight,
            96, 96, PixelFormats.Bgra32, null, small, smallWidth * 4);
        result.Freeze();
        return result;
    }

    /// <summary>
    /// 对任意 <see cref="BitmapSource"/> 生成毛玻璃小图（失败返回 null，不抛）。
    /// </summary>
    public static BitmapSource? TryBlur(BitmapSource? source, KxFrostSettings? settings = null)
    {
        if (source == null) return null;
        try
        {
            return Blur(source, settings);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 一步生成"元素级"毛玻璃背景：渲染元素视觉树 → 模糊 → 高质量放大到
    /// 元素像素尺寸。返回值可直接赋给遮罩层 <c>Image.Source</c>。
    /// <para>**必须在 UI（Dispatcher）线程调用**；元素须已完成布局
    /// （ActualWidth/ActualHeight &gt; 0）。</para>
    /// <para>传"底下要被糊掉的内容元素"，不要传透明的遮罩窗本身——
    /// RenderTargetBitmap 只渲染元素自己的视觉树，透明窗会得到空图。</para>
    /// </summary>
    /// <param name="element">提供背景内容与目标尺寸的元素（如主窗根 Grid）。</param>
    /// <param name="settings">参数；null = 默认档。</param>
    /// <returns>元素像素尺寸的已冻结位图。</returns>
    public static BitmapSource CreateBackdrop(FrameworkElement element,
        KxFrostSettings? settings = null)
    {
        if (element == null) throw new ArgumentNullException(nameof(element));
        if (element.ActualWidth <= 0 || element.ActualHeight <= 0)
            throw new InvalidOperationException("元素尚未完成布局（ActualWidth/ActualHeight 为 0），请等 Loaded/LayoutUpdated 后再截取。");

        DpiScale dpi = VisualTreeHelper.GetDpi(element);
        int pixelWidth = Math.Max(1, (int)Math.Round(element.ActualWidth * dpi.DpiScaleX));
        int pixelHeight = Math.Max(1, (int)Math.Round(element.ActualHeight * dpi.DpiScaleY));

        // ① 渲染元素当前画面（含子元素/背景，不含窗口非客户区）
        var shot = new RenderTargetBitmap(pixelWidth, pixelHeight,
            dpi.DpiScaleX * 96.0, dpi.DpiScaleY * 96.0, PixelFormats.Pbgra32);
        shot.Render(element);

        // ② 缩小 + 模糊 + 叠色（共享内核）
        BitmapSource small = Blur(shot, settings);

        // ③ 高质量放大回元素像素尺寸：DrawingVisual + HighQuality 双三次
        return Upscale(small, pixelWidth, pixelHeight, dpi);
    }

    /// <summary>
    /// 一步生成元素级毛玻璃背景（失败返回 null，不抛）。
    /// </summary>
    public static BitmapSource? TryCreateBackdrop(FrameworkElement? element,
        KxFrostSettings? settings = null)
    {
        if (element == null) return null;
        try
        {
            return CreateBackdrop(element, settings);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 生成"元素内某个矩形区域"的毛玻璃背景（V2.7.1）。
    /// <para>【为什么需要区域版】常驻悬浮条（底部导航 Dock）只需要自己背后那一条
    /// 60px 高的磨砂底。用 <see cref="CreateBackdrop"/> 渲染整个主窗（1440×900）
    /// 再裁，等于每帧白算 90% 的像素；本方法用 <see cref="VisualBrush"/> 把源元素的
    /// 指定区域"搬"到一张只有区域大小的画布上，渲染量直接降到 1/10 以下。</para>
    /// <para>【Viewbox 语义】<paramref name="regionInElement"/> 是**元素自身坐标系**
    /// 的矩形（DIP）。取法：<c>dock.TranslatePoint(new Point(0,0), host)</c> 拿到
    /// dock 左上角在 host 里的位置，宽高用 dock 的 RenderSize。</para>
    /// <para>必须在 UI 线程调用；元素须已完成布局。返回已冻结位图；区域退化返回 null。</para>
    /// </summary>
    /// <param name="element">提供背景内容的元素（如页面容器 / 主窗根 Grid）。</param>
    /// <param name="regionInElement">要截取的区域（元素自身坐标，DIP）。</param>
    /// <param name="settings">参数；null = 默认档。</param>
    /// <param name="backdropFill">
    /// 取样前的打底色（V2.7.1）。**必须传不透明色**，通常是"玻璃条所在页面的底色"。
    /// <para>【为什么必须】RenderTargetBitmap 渲染透明区域得到的是透明黑（RGB=0, A=0）。
    /// 模糊内核在非预乘 BGRA 空间做平均，透明像素的 RGB=0 会把平均值拖暗；
    /// 叠磨砂色时 SourceOver 又按这个暗值混合，最终玻璃条变成深灰——
    /// 背后恰好没内容（页面底部空白）时尤其明显。先铺一层页面底色即可根治。</para>
    /// <para>传 null 时按白色兜底（不会变黑，但可能与深色主题不符）。</para>
    /// </param>
    /// <returns>区域像素尺寸的已冻结位图。</returns>
    public static BitmapSource? TryCreateRegionBackdrop(FrameworkElement? element,
        Rect regionInElement, KxFrostSettings? settings = null, Brush? backdropFill = null)
    {
        if (element == null) return null;
        if (element.ActualWidth <= 0 || element.ActualHeight <= 0) return null;

        // 区域先与元素实际范围求交：悬浮条可能有一部分探出容器（负 margin / 超出底部），
        // VisualBrush 的 Viewbox 越界会把内容缩扁，必须先夹住。
        var bounds = new Rect(0, 0, element.ActualWidth, element.ActualHeight);
        Rect region = Rect.Intersect(bounds, regionInElement);
        if (region.IsEmpty || region.Width < 1 || region.Height < 1) return null;

        try
        {
            DpiScale dpi = VisualTreeHelper.GetDpi(element);

            // ① 用 VisualBrush 以绝对坐标把源元素的这块区域画到"区域大小"的画布上。
            //    Stretch=Fill + Viewbox=region + Viewport=(0,0,w,h)：一比一搬像素，
            //    不做任何缩放（缩放留给后面的模糊内核）。
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
            using (DrawingContext dc = visual.RenderOpen())
            {
                // 先铺不透明打底色：透明区域模糊后会变黑（见 backdropFill 注释）。
                dc.DrawRectangle(backdropFill ?? Brushes.White, null,
                    new Rect(0, 0, region.Width, region.Height));

                var brush = new VisualBrush(element)
                {
                    ViewboxUnits = BrushMappingMode.Absolute,
                    Viewbox = region,
                    ViewportUnits = BrushMappingMode.Absolute,
                    Viewport = new Rect(0, 0, region.Width, region.Height),
                    Stretch = Stretch.Fill,
                    AlignmentX = AlignmentX.Left,
                    AlignmentY = AlignmentY.Top,
                };
                dc.DrawRectangle(brush, null, new Rect(0, 0, region.Width, region.Height));
            }

            int pixelWidth = Math.Max(1, (int)Math.Round(region.Width * dpi.DpiScaleX));
            int pixelHeight = Math.Max(1, (int)Math.Round(region.Height * dpi.DpiScaleY));

            var shot = new RenderTargetBitmap(pixelWidth, pixelHeight,
                dpi.DpiScaleX * 96.0, dpi.DpiScaleY * 96.0, PixelFormats.Pbgra32);
            shot.Render(visual);

            // ② 缩小 + 模糊 + 叠色（共享内核，与整元素版同一套参数）
            BitmapSource small = Blur(shot, settings);

            // ③ 放大回区域像素尺寸（双三次），宿主直接按 DIP 尺寸贴到玻璃条上
            return Upscale(small, pixelWidth, pixelHeight, dpi);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// 把毛玻璃小图放大到指定像素尺寸（DrawingVisual + HighQuality 插值）。
    /// <para>用于"宿主自己拿到屏幕截图 → Blur → 需要目标尺寸"的场景；
    /// 必须在 UI 线程调用。</para>
    /// </summary>
    /// <param name="small">Blur 返回的小图。</param>
    /// <param name="pixelWidth">目标宽（像素）。</param>
    /// <param name="pixelHeight">目标高（像素）。</param>
    /// <param name="dpi">目标 DPI（通常传 VisualTreeHelper.GetDpi(宿主元素)）。</param>
    /// <returns>已冻结位图。</returns>
    public static BitmapSource Upscale(BitmapSource small,
        int pixelWidth, int pixelHeight, DpiScale dpi)
    {
        if (small == null) throw new ArgumentNullException(nameof(small));

        int width = Math.Max(1, pixelWidth);
        int height = Math.Max(1, pixelHeight);

        var visual = new DrawingVisual();
        // 放大走 WPF 高质量双三次（与 WinForms 的 HighQualityBicubic 同档）
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
        using (DrawingContext context = visual.RenderOpen())
        {
            context.DrawImage(small, new Rect(0, 0, width, height));
        }

        var full = new RenderTargetBitmap(width, height,
            dpi.DpiScaleX * 96.0, dpi.DpiScaleY * 96.0, PixelFormats.Pbgra32);
        full.Render(visual);
        full.Freeze();
        return full;
    }
}
