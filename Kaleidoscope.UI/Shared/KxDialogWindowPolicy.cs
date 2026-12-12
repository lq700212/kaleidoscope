// =========================================================================
// KxDialogWindowPolicy：弹窗窗口策略的跨栈共享内核（V1.10.4 新增）
//
// 【为什么要有这一层（V1.10.4 双栈共用改造）】
//   两个问题在两栈（WinForms / WPF）里是**同一套语义**，过去只能各写一份：
//     ① 弹窗进不进任务栏——任务栏只该有主窗一个图标（弹窗进任务栏会抢焦点位、
//        用户切换应用时看到一串同名图标）；用户点主窗图标回应用时，弹窗还应回到
//        前台（Win32/WPF 的 owned window 语义：owned 窗口自动在 owner 之上）；
//     ② 毛玻璃遮罩盖哪块区域——"宿主窗口矩形 ∪ 弹窗矩形、夹进屏幕"这套几何，
//        WinForms 的 KxFrostDialog 已有一份，WPF 将来做遮罩必须一模一样；
//        再抄一遍必然漂移（改一处忘另一处）。
//   WinForms 侧入口：Kaleidoscope.UI.WinForms.KxFrostDialog（弹窗 ShowInTaskbar、
//   遮罩 Owner 挂载、覆盖矩形、最小化离场）；
//   WPF 侧入口：Kaleidoscope.UI.Views.ChromeDialogWindow（弹窗 ShowInTaskbar、
//   自动挂主窗 Owner）。两栈都只是"把本文件的数字/几何接到平台 API 上"。
//
// 【两条纪律（改本文件先读）】
//   ① 本文件**不许引用任何 UI 框架**：不 using System.Drawing、System.Windows、
//      System.Windows.Forms。一旦引了，另一栈就编译不过（WPF net8.0-windows 不引
//      System.Drawing.Common；WinForms 侧也不该被拖进 WPF 程序集）。
//      所以几何用本文件自带的 KxRect（int 四元组），平台侧一行转换即可：
//        WinForms：new KxRect(r.X, r.Y, r.Width, r.Height) / .ToRectangle()
//        WPF     ：new KxRect((int)r.X, ...)（System.Windows.Rect 是 double）
//   ② 改口径只改这里，**不要**在平台代码里再写一份同名常量/公式——那正是本文件
//      要消灭的问题（与 Shared/KxFrostCore.cs、Shared/KxIconButtonCore.cs 同策略）。
//
// 【关键口径（两栈必须一致，改前先想现场）】
//   · 弹窗一律 ShowInTaskbar=false（DialogShowsInTaskbar）：任务栏只留主窗；
//     弹窗"回到前台"靠 owned window 语义（主窗被激活 → owned 弹窗自动在其上），
//     不靠 TopMost（TopMost 会压住其它应用/截图工具，用户明确反馈过）。
//   · 遮罩/覆盖区域 = owner 矩形 ∪ 弹窗最终矩形，再夹进 owner 所在屏幕；
//     算不出 owner 矩形时返回 Empty，由调用方决定退回全屏（保持旧行为）。
//   · 最小化离场用 OffscreenOffset 哨兵而不是 Hide()：遮罩往往是弹窗的 owner，
//     Win32 规则"owner 隐藏会连带隐藏 owned windows"——Hide 会把弹窗一起藏掉、
//     用户再也恢复不出来（IrisVision V2.18.41 实测坐实）。
//
// 【线程】纯静态/只读结构 + 纯函数，任意线程可调用。
// =========================================================================

using System;

namespace Kaleidoscope.UI;

/// <summary>
/// 跨栈弹窗定位语义（V1.10.4）。
/// <para>WinForms <c>FormStartPosition</c> 与 WPF <c>WindowStartupLocation</c> 的并集：
/// 平台适配层把自家枚举映射成它，再交给 <see cref="KxDialogWindowPolicy.ResolveDialogBounds"/>
/// 算最终矩形——两栈的定位口径从此只在这里定义一次。</para>
/// </summary>
public enum KxDialogStartPosition
{
    /// <summary>
    /// 未显式指定（WinForms <c>WindowsDefaultLocation/WindowsDefaultBounds</c>、
    /// WPF <c>Manual</c> 且未给位置）。
    /// <para>口径 = 按 owner 居中（遮罩/宿主就是弹窗的 owner，等价于"在宿主里居中"）；
    /// 没有 owner 时退回屏幕居中。</para>
    /// </summary>
    Default = 0,

    /// <summary>调用方给了明确坐标（WinForms <c>Manual</c> / WPF <c>Manual</c> 且给了 Left/Top）。</summary>
    Manual = 1,

    /// <summary>屏幕居中（WinForms <c>CenterScreen</c> / WPF <c>CenterScreen</c>）。</summary>
    CenterScreen = 2,

    /// <summary>相对 owner 居中（WinForms <c>CenterParent</c> / WPF <c>CenterOwner</c>）。</summary>
    CenterOwner = 3,
}

/// <summary>
/// 跨栈整数矩形（V1.10.4）。
/// <para>为什么不用 <c>System.Drawing.Rectangle</c>：WPF 的 net8.0-windows 目标不引
/// System.Drawing.Common，共享层引了会让 WPF 宿主被迫加包；WPF 自己的
/// <c>System.Windows.Rect</c> 又是 double、WinForms 侧用不上。所以共享层自带一个
/// 最小结构（只有 X/Y/Width/Height + 并集/交集/居中），平台侧一行转换。</para>
/// </summary>
public readonly struct KxRect : IEquatable<KxRect>
{
    /// <summary>构造矩形（宽高为负/零时 <see cref="IsEmpty"/> 为 true）。</summary>
    public KxRect(int x, int y, int width, int height)
    {
        X = x;
        Y = y;
        Width = width;
        Height = height;
    }

    /// <summary>左缘（屏幕坐标）。</summary>
    public int X { get; }

    /// <summary>上缘（屏幕坐标）。</summary>
    public int Y { get; }

    /// <summary>宽（像素）。</summary>
    public int Width { get; }

    /// <summary>高（像素）。</summary>
    public int Height { get; }

    /// <summary>右缘（不含，= X + Width）。</summary>
    public int Right => X + Width;

    /// <summary>下缘（不含，= Y + Height）。</summary>
    public int Bottom => Y + Height;

    /// <summary>空矩形（宽或高 ≤ 0）。</summary>
    public bool IsEmpty => Width <= 0 || Height <= 0;

    /// <summary>空矩形哨兵（0,0,0,0）。</summary>
    public static KxRect Empty => default;

    /// <summary>
    /// 并集：包住两个矩形的最小矩形。
    /// <para>与 <c>System.Drawing.Rectangle.Union</c> 的差别：任一为空时**直接返回另一个**
    /// （空矩形视为"没有"），而不是把 (0,0) 当成一个点参与计算——后者会把覆盖区域
    /// 无谓地拉到屏幕原点，遮罩多糊一大块。</para>
    /// </summary>
    public static KxRect Union(KxRect a, KxRect b)
    {
        if (a.IsEmpty) return b;
        if (b.IsEmpty) return a;

        int left = Math.Min(a.X, b.X);
        int top = Math.Min(a.Y, b.Y);
        int right = Math.Max(a.Right, b.Right);
        int bottom = Math.Max(a.Bottom, b.Bottom);
        return new KxRect(left, top, right - left, bottom - top);
    }

    /// <summary>交集：两个矩形的重叠部分；不重叠返回 <see cref="Empty"/>。</summary>
    public static KxRect Intersect(KxRect a, KxRect b)
    {
        int left = Math.Max(a.X, b.X);
        int top = Math.Max(a.Y, b.Y);
        int right = Math.Min(a.Right, b.Right);
        int bottom = Math.Min(a.Bottom, b.Bottom);
        if (right <= left || bottom <= top)
        {
            return Empty;
        }
        return new KxRect(left, top, right - left, bottom - top);
    }

    /// <summary>把指定宽高的矩形居中放进 <paramref name="outer"/>（不夹紧，调用方自己夹）。</summary>
    public static KxRect CenteredIn(KxRect outer, int width, int height)
    {
        return new KxRect(
            outer.X + (outer.Width - width) / 2,
            outer.Y + (outer.Height - height) / 2,
            width,
            height);
    }

    /// <inheritdoc />
    public bool Equals(KxRect other)
        => X == other.X && Y == other.Y && Width == other.Width && Height == other.Height;

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is KxRect other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        unchecked
        {
            int hash = X;
            hash = (hash * 397) ^ Y;
            hash = (hash * 397) ^ Width;
            hash = (hash * 397) ^ Height;
            return hash;
        }
    }

    /// <summary>相等运算符。</summary>
    public static bool operator ==(KxRect left, KxRect right) => left.Equals(right);

    /// <summary>不等运算符。</summary>
    public static bool operator !=(KxRect left, KxRect right) => !left.Equals(right);

    /// <inheritdoc />
    public override string ToString() => $"({X},{Y},{Width}x{Height})";
}

/// <summary>
/// 弹窗窗口策略（V1.10.4）：WinForms 与 WPF 共用同一份口径。
/// <para>入口见 <c>Kaleidoscope.UI.WinForms.KxFrostDialog</c>（WinForms）与
/// <c>Kaleidoscope.UI.Views.ChromeDialogWindow</c>（WPF）。</para>
/// </summary>
public static class KxDialogWindowPolicy
{
    /// <summary>
    /// 弹窗是否进任务栏（V1.10.4 定稿：**恒 false**）。
    /// <para>【为什么】任务栏只该有主窗一个图标：弹窗进任务栏会抢焦点位，用户从其它
    /// 应用切回本软件时看到一串同名图标、点哪个都可能只露出半个界面。关掉之后
    /// "切回应用弹窗回前台"靠 owned window 语义实现（owned 窗口自动在 owner 之上），
    /// 不靠 TopMost——TopMost 会压住任务栏/其它应用，截图工具拿不到焦点（用户实测
    /// 反馈过）。</para>
    /// <para>宿主若确有"弹窗要独立进任务栏"的场景（极罕见），在平台侧显式覆盖，
    /// 但**不要改这个常量**——它是两栈统一的缺省口径。</para>
    /// </summary>
    public const bool DialogShowsInTaskbar = false;

    /// <summary>
    /// "离场"哨兵坐标（远在所有显示器之外；V1.10.4 从 WinForms 侧下沉）。
    /// <para>-32000 是 WinForms/WPF 生态常用的屏幕外值：任何多屏布局都不会覆盖到这里
    /// （主屏负坐标极限远小于它）。</para>
    /// </summary>
    public const int OffscreenOffset = -32000;

    /// <summary>
    /// 推算弹窗最终会占的屏幕矩形（纯函数，两栈共用）。
    /// <para>规则：Manual 用调用方给的坐标；CenterScreen 屏幕居中；CenterOwner/Default
    /// 按 owner 居中（没有有效 owner 时退回屏幕居中）。</para>
    /// </summary>
    /// <param name="width">弹窗宽（≤0 按 1 处理，绝不返回负尺寸）。</param>
    /// <param name="height">弹窗高（≤0 按 1 处理）。</param>
    /// <param name="manualX">Manual 时的屏幕 X（其它档忽略）。</param>
    /// <param name="manualY">Manual 时的屏幕 Y（其它档忽略）。</param>
    /// <param name="startPosition">定位语义（各栈枚举先映射成它）。</param>
    /// <param name="ownerBounds">owner 矩形；空 = 没有可用 owner。</param>
    /// <param name="screenBounds">目标屏幕矩形（多屏时传 owner 所在屏）。</param>
    public static KxRect ResolveDialogBounds(
        int width,
        int height,
        int manualX,
        int manualY,
        KxDialogStartPosition startPosition,
        KxRect ownerBounds,
        KxRect screenBounds)
    {
        int w = Math.Max(1, width);
        int h = Math.Max(1, height);

        switch (startPosition)
        {
            case KxDialogStartPosition.Manual:
                return new KxRect(manualX, manualY, w, h);

            case KxDialogStartPosition.CenterScreen:
                return KxRect.CenteredIn(screenBounds, w, h);

            case KxDialogStartPosition.CenterOwner:
            case KxDialogStartPosition.Default:
            default:
                // Default 也按 owner 居中的原因：遮罩/宿主就是弹窗的 owner，
                // "在遮罩里居中"视觉上等于"在宿主里居中"（WinForms 旧行为）。
                return ownerBounds.IsEmpty
                    ? KxRect.CenteredIn(screenBounds, w, h)
                    : KxRect.CenteredIn(ownerBounds, w, h);
        }
    }

    /// <summary>
    /// 计算毛玻璃遮罩需要覆盖的屏幕矩形（纯函数，两栈共用；V1.10.4 从
    /// <c>KxFrostDialog.ResolveCoverBounds</c> 下沉）。
    /// <para>规则：owner 矩形 ∪ 弹窗矩形，再夹进屏幕；并集恒以 owner 中心为中心
    /// （居中弹窗与 owner 同心，取并集后中心不变，弹窗在遮罩里自然居中）。</para>
    /// <para>返回 <see cref="KxRect.Empty"/> 表示"无法确定 owner 矩形"，调用方应退回
    /// 全屏遮罩（老行为），绝不抛异常。</para>
    /// </summary>
    public static KxRect ResolveCoverBounds(KxRect ownerBounds, KxRect dialogBounds, KxRect screenBounds)
    {
        if (ownerBounds.IsEmpty || screenBounds.IsEmpty)
        {
            return KxRect.Empty;
        }

        KxRect cover = KxRect.Union(ownerBounds, dialogBounds);
        KxRect clipped = KxRect.Intersect(cover, screenBounds);
        return clipped.IsEmpty ? KxRect.Empty : clipped;
    }

    /// <summary>
    /// 计算遮罩当前应处的矩形：最小化时移到屏幕外，其它状态回覆盖区域
    /// （V1.10.4 从 <c>KxFrostDialog.SyncOverlayBounds</c> 下沉）。
    /// <para>【为什么是"移出屏幕"而不是 Hide】遮罩往往是弹窗的 owner，Win32 规则
    /// "owner 隐藏会连带隐藏 owned windows"——Hide 会把弹窗一起藏掉、用户再也
    /// 恢复不出来（实测坐实）。移到屏幕外既立即让出桌面，又不改变 owner/z-order/
    /// 模态关系；弹窗恢复时移回原位即可。</para>
    /// </summary>
    /// <param name="coverBounds">遮罩正常状态下的覆盖矩形。</param>
    /// <param name="minimized">宿主/弹窗是否处于最小化。</param>
    public static KxRect ResolveOverlayBounds(KxRect coverBounds, bool minimized)
    {
        if (!minimized)
        {
            return coverBounds;
        }
        return new KxRect(OffscreenOffset, OffscreenOffset, coverBounds.Width, coverBounds.Height);
    }
}
