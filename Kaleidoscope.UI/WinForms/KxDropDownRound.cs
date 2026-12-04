// =========================================================================
// KxDropDownRound：给任意 ToolStripDropDown 套圆角外壳（V1.6.0 新增，下沉自
//   HJVision 的 SubClass/DropDownRound.cs，做了三处通用化改造）
//
// 【干什么】把"ToolStripDropDown + ToolStripControlHost + 自绘 Panel"形态的下拉，
//   从**窗口级**裁成圆角（Region），并可选在内容面板上补一圈 AA 描边。
//   典型场景：业务流程里自己拼的复杂下拉（多列、勾选、富项）——面板内容画得再圆，
//   外面那层 ToolStrip 窗口仍是直角矩形 + 1px 边框，四角像贴了张方纸。
//
// 【怎么做（两道，缺一不可）】
//   ① 窗口级：给 ToolStripDropDown 设 Region = 圆角矩形 → Win32 按 Region 裁掉四角。
//      这是唯一能真正把四角"透出下层"的手段（Panel 自己裁不了窗口外）。
//   ② 视觉级（可选）：Panel 在 Paint 里按同一半径画一圈 AA 描边（内缩 1px，落在
//      Region 内部）。Region 是 1-bit 硬裁剪（GDI+ 路径无 AA），弧线会有 1px 阶梯；
//      内侧这圈 AA 线把视觉重心拉回平滑弧。
//
// 【三种用法】
//   · 简单列表（KxDropList 这种内容已自绘的）：
//       KxDropDownRound.ApplyWindowRegion(drop, panel, 8);
//     → 只裁窗口四角，不重复画底/描边。
//   · 宿主自绘面板（复杂下拉）：
//       KxDropDownRound.Apply(drop, panel, 8);
//     → 裁窗口四角 + 面板圆角底 + AA 描边（描边色由底色自动推导）。
//   · 显式指定配色（宿主有自己的主题事实源）：
//       KxDropDownRound.Apply(drop, panel, 8, 0f, fill: myBg, border: myBorder);
//
// 【尺寸口径】Region 用 drop 当前真实尺寸（Show 后可能被 ToolStrip 重新算过），
//   所以 Opened/SizeChanged 都重设一次；半径按 96DPI 设计值 × DPI 缩放
//   （动态控件不参与 Designer AutoScale）。scale 传 0 = 自动读 content.DeviceDpi。
//
// 【为什么不用自定义 ToolStripRenderer 去边框】宿主项目常有 ToolStripManager 级
//   全局换肤接管（逐个设 Renderer 粘不住）；我们这层面板从 (0,0) 铺满 client
//   已经盖住了 Renderer 画的边框，再抢 Renderer 只会跟全局换肤互相覆盖。
//   保持现状：Renderer 随便画，Panel 盖住即可。
//
// 【幂等】同一个 drop/panel 重复 Apply 只更新参数，不重复挂事件、不漏 GDI Region
//   （旧 Region 每次替换前 Dispose）。
//
// 【线程】UI 线程构造与使用（WinForms 常规纪律）。
// =========================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// ToolStripDropDown 圆角外壳工具（窗口 Region 裁剪 + 内容面板 AA 描边）。
/// <para>适用于宿主自绘的复杂下拉（多列/勾选/富项）；简单列表直接用
/// <see cref="KxDropList"/> 即可，它内部已调用本类裁窗口四角。</para>
/// </summary>
public static class KxDropDownRound
{
    /// <summary>圆角参数（存在弱键表上，不挂闭包：一个 Panel 只有一份，重入/换肤可重算）。</summary>
    private sealed class RoundInfo
    {
        /// <summary>已乘 DPI 的像素半径。</summary>
        public int Radius;
        /// <summary>自动解析出的填充色（底色的快照）。</summary>
        public Color Fill;
        /// <summary>自动解析出的描边色。</summary>
        public Color Border;
        /// <summary>宿主显式指定的填充色（null = 跟 Panel.BackColor）。</summary>
        public Color? FillOverride;
        /// <summary>宿主显式指定的描边色（null = 由底色自动推导）。</summary>
        public Color? BorderOverride;
        /// <summary>是否已挂面板 Paint（只有 <see cref="Apply"/> 全量模式才挂）。</summary>
        public bool PaintHooked;
        /// <summary>是否已挂 drop 的 Opened/SizeChanged（Region 尺寸跟随）。</summary>
        public bool SyncHooked;
        /// <summary>主题订阅句柄（Disposed 时精确退订，防静态事件根住控件）。</summary>
        public EventHandler? ThemeHandler;
    }

    /// <summary>
    /// 圆角参数表（弱键：Panel 释放即自动回收）。
    /// <para>【为什么不用 Panel.Tag】Tag 是业务公共槽——宿主以后若想往 Tag 放东西，
    /// 会被圆角参数占坑踩掉；ConditionalWeakTable 不污染控件属性、也不延长控件寿命。</para>
    /// </summary>
    private static readonly ConditionalWeakTable<Panel, RoundInfo> s_infos
        = new ConditionalWeakTable<Panel, RoundInfo>();

    /// <summary>
    /// 给下拉外壳上圆角（幂等：同一个 drop 重复调用只更新参数，不重复挂事件）。
    /// <para>调用时机：构造完 drop/panel、Show 之前；Panel 必须是铺满 drop client
    /// 的那个内容面板。</para>
    /// <para>本入口会同时接管面板的圆角底 + AA 描边绘制；内容已自绘的下拉
    /// （如 <see cref="KxDropList"/>）请改用 <see cref="ApplyWindowRegion"/>，
    /// 避免同一形状画两遍。</para>
    /// </summary>
    /// <param name="drop">ToolStripDropDown 外壳。</param>
    /// <param name="content">铺满 client 的内容面板（ToolStripControlHost 承载的那个）。</param>
    /// <param name="radius96">96DPI 设计半径（建议 8；太小看不出、太大像对话框）。</param>
    /// <param name="scale">DPI 系数（owner.CreateGraphics().DpiX / 96f）；传 0 = 自动取 content.DeviceDpi。</param>
    public static void Apply(ToolStripDropDown drop, Panel content, int radius96 = 8, float scale = 0f)
    {
        ApplyCore(drop, content, radius96, scale, hookPaint: true, fill: null, border: null);
    }

    /// <summary>
    /// 给下拉外壳上圆角 + 显式配色（幂等；适合宿主有自己主题事实源的场景）。
    /// </summary>
    /// <param name="drop">ToolStripDropDown 外壳。</param>
    /// <param name="content">铺满 client 的内容面板。</param>
    /// <param name="radius96">96DPI 设计半径。</param>
    /// <param name="scale">DPI 系数；传 0 = 自动取 content.DeviceDpi。</param>
    /// <param name="fill">面板填充色；null = 跟 Panel.BackColor。</param>
    /// <param name="border">描边色；null = 由底色自动推导（深底提亮 / 浅底压深）。</param>
    public static void Apply(ToolStripDropDown drop, Panel content, int radius96, float scale,
        Color? fill, Color? border)
    {
        ApplyCore(drop, content, radius96, scale, hookPaint: true, fill: fill, border: border);
    }

    /// <summary>
    /// 只裁窗口四角（不接管面板绘制）——给内容已自绘的下拉用
    /// （如 <see cref="KxDropList"/>：面板自己画圆角底 + 描边，这里只补窗口 Region）。
    /// <para>幂等：重复调用只更新半径参数。</para>
    /// </summary>
    /// <param name="drop">ToolStripDropDown 外壳。</param>
    /// <param name="content">铺满 client 的内容面板（用于弱键表登记与 DPI 解析）。</param>
    /// <param name="radius96">96DPI 设计半径（建议 8）。</param>
    /// <param name="scale">DPI 系数；传 0 = 自动取 content.DeviceDpi。</param>
    public static void ApplyWindowRegion(ToolStripDropDown drop, Panel content,
        int radius96 = 8, float scale = 0f)
    {
        ApplyCore(drop, content, radius96, scale, hookPaint: false, fill: null, border: null);
    }

    /// <summary>
    /// 刷新配色（深/浅主题切换后、每次 Show 前调）：Fill 跟 Panel 当前 BackColor 走，
    /// Border 由底色推导（深底提亮、浅底压深），不用调用方再传一套色板。
    /// <para>挂了主题订阅的控件（<see cref="Apply"/> 自动挂）无需手动调用。</para>
    /// </summary>
    public static void RefreshTheme(Panel content)
    {
        if (content == null || content.IsDisposed) return;
        RoundInfo? info;
        if (!s_infos.TryGetValue(content, out info)) return;
        RefreshColors(info, content);
        try { content.Invalidate(); } catch { }
    }

    /// <summary>公共装配（幂等）。</summary>
    private static void ApplyCore(ToolStripDropDown? drop, Panel? content, int radius96,
        float scale, bool hookPaint, Color? fill, Color? border)
    {
        if (drop == null || content == null) return;
        float s = (scale <= 0f) ? ResolveScale(content) : scale;
        if (s <= 0f) s = 1f;

        RoundInfo? info;
        if (!s_infos.TryGetValue(content, out info))
        {
            info = new RoundInfo();
            s_infos.Add(content, info);
        }
        info.Radius = Math.Max(4, (int)Math.Round(Math.Max(1, radius96) * s));
        if (fill.HasValue) info.FillOverride = fill;
        if (border.HasValue) info.BorderOverride = border;
        RefreshColors(info, content);

        if (hookPaint && !info.PaintHooked)
        {
            info.PaintHooked = true;
            // 内容面板自己画圆角底 + AA 描边（Region 只负责裁窗口四角）。
            content.Paint += OnContentPaint;
        }

        if (info.ThemeHandler == null)
        {
            Panel captured = content;
            EventHandler handler = (sender, e) =>
            {
                if (captured.IsDisposed) return;
                RefreshTheme(captured);
            };
            info.ThemeHandler = handler;
            KxThemeTokens.Changed += handler;
            // 控件释放即退订：静态事件不根住已释放的控件。
            content.Disposed += (sender, e) =>
            {
                try { KxThemeTokens.Changed -= handler; } catch { }
            };
        }

        // Show 后 ToolStrip 会重算尺寸/位置：Opened 与 SizeChanged 都重设 Region。
        // 只在首次挂接（用 PaintHooked/ThemeHandler 之外的独立标记避免重复订阅）。
        if (!info.SyncHooked)
        {
            info.SyncHooked = true;
            RoundInfo bound = info;
            drop.Opened += delegate { SyncRegion(drop, content, bound); };
            drop.SizeChanged += delegate { SyncRegion(drop, content, bound); };
        }
        SyncRegion(drop, content, info);
    }

    /// <summary>DPI 系数：优先读控件实测 DPI（需句柄），失败退 1.0。</summary>
    private static float ResolveScale(Control content)
    {
        try
        {
            int dpi = content.DeviceDpi;
            if (dpi >= 72 && dpi <= 768) return dpi / 96f;
        }
        catch { }
        return 1f;
    }

    /// <summary>按 override 与面板当前底色重算 Fill/Border。</summary>
    private static void RefreshColors(RoundInfo info, Panel content)
    {
        Color fill = info.FillOverride ?? content.BackColor;
        if (fill.A == 0) fill = SystemColors.Window;   // 透明底退化为窗口底（Region/描边需要实色）
        info.Fill = fill;
        info.Border = info.BorderOverride ?? ResolveBorderColor(fill);
    }

    /// <summary>
    /// 重设窗口 Region（幂等）：旧 Region 必须 Dispose，否则每开一次下拉漏一个 GDI 区域。
    /// <para>尺寸取 drop.Size 而不是 ClientSize：Region 是窗口坐标（含非客户区），
    /// ToolStripDropDown 无标题栏/边框，两者相等，用 Size 更保险。</para>
    /// </summary>
    private static void SyncRegion(ToolStripDropDown? drop, Panel content, RoundInfo info)
    {
        try
        {
            if (drop == null || drop.IsDisposed) return;
            int w = drop.Width, h = drop.Height;
            if (w <= 2 || h <= 2) return;
            Rectangle r = new Rectangle(0, 0, w, h);
            Region? old = drop.Region;
            using (GraphicsPath p = KxRoundPath.RoundRectPath(r, info.Radius))
                drop.Region = new Region(p);
            if (old != null) old.Dispose();
        }
        catch
        {
            // 原因：Region 设置失败只影响外观（退化成直角），绝不能把下拉搞崩。
        }
    }

    /// <summary>面板自绘：圆角底 + 内缩 1px 的 AA 描边（画在 Region 内部，不会被裁成锯齿）。</summary>
    private static void OnContentPaint(object? sender, PaintEventArgs e)
    {
        Panel? p = sender as Panel;
        if (p == null) return;
        RoundInfo? info;
        if (!s_infos.TryGetValue(p, out info)) return;
        Graphics g = e.Graphics;
        SmoothingMode old = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        try
        {
            // 先铺圆角底：Panel.BackColor 的矩形填充会盖到四角，Region 虽裁窗口但
            // "Region 内、圆角外"的小三角仍是 BackColor——与底色同色，视觉无差；
            // 这里再 Fill 一次是给描边外侧留干净的底色（描边压在上面）。
            Rectangle full = new Rectangle(0, 0, p.Width, p.Height);
            using (GraphicsPath path = KxRoundPath.RoundRectPath(full, info.Radius))
            using (SolidBrush b = new SolidBrush(info.Fill))
                g.FillPath(b, path);
            // 描边内缩 1px：让 AA 弧线完全落在 Region 内（Region 硬边在它外侧 1px）。
            Rectangle inner = new Rectangle(1, 1, p.Width - 2, p.Height - 2);
            if (inner.Width > 4 && inner.Height > 4)
            {
                using (GraphicsPath path = KxRoundPath.RoundRectPath(inner, Math.Max(2, info.Radius - 1)))
                using (Pen pen = new Pen(info.Border, 1f))
                    g.DrawPath(pen, path);
            }
        }
        catch
        {
            // 原因：自绘失败保持 Panel 默认底，不反噬下拉交互。
        }
        finally { g.SmoothingMode = old; }
    }

    /// <summary>
    /// 由底色推导描边色：深底提亮 18%、浅底压深 12%。不查全局主题是因为
    /// 下拉可能出现在任意宿主上（主窗/子窗/独立工具窗），底色即事实，比查全局主题稳。
    /// </summary>
    private static Color ResolveBorderColor(Color fill)
    {
        try
        {
            int lum = (fill.R * 299 + fill.G * 587 + fill.B * 114) / 1000;
            return (lum < 128)
                ? Lighten(fill, 0.18f)
                : Darken(fill, 0.12f);
        }
        catch { return Color.FromArgb(0x88, 0x88, 0x88); }
    }

    private static Color Lighten(Color c, float k)
    {
        return Color.FromArgb(c.A,
            (int)Math.Min(255, c.R + (255 - c.R) * k),
            (int)Math.Min(255, c.G + (255 - c.G) * k),
            (int)Math.Min(255, c.B + (255 - c.B) * k));
    }

    private static Color Darken(Color c, float k)
    {
        return Color.FromArgb(c.A,
            (int)Math.Max(0, c.R * (1f - k)),
            (int)Math.Max(0, c.G * (1f - k)),
            (int)Math.Max(0, c.B * (1f - k)));
    }
}
