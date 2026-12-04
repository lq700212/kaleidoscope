// =========================================================================
// KxPillApplier：圆角/胶囊批量应用器（V1.1.0 新增）
//
// 【干什么】给一棵 WinForms 控件树批量套上圆角/胶囊外观：
//   · Button / Label / Panel 等纯色控件 → 用 Region 裁剪（快、零重绘开销）；
//   · TextBox / ComboBox 等系统绘制控件 → **不处理**（系统边框/箭头裁不圆，
//     裁了反而留下半截直角的残线，比不裁更难看）——必须换成 KxPillInput
//     或宿主自绘控件。
//   · 自绘控件（KxPillButton / KxPillPanel / KxPillInput）→ 跳过（它们自己管）。
//
// 【为什么需要这个统一入口】
//   IrisVision 有 11 个窗体、上百个控件，若每个窗体各自写一遍 Region 裁剪，
//   就会出现"有的窗圆了、有的没圆""半径不一致""换肤后忘了重裁"三类问题。
//   统一入口保证：①同一控件在任何窗体都是同一个形状；②换肤时一键重裁；
//   ③新增窗体只需调一次 Apply(控件)。
//
// 【怎么接】
//     KxPillApplier.Apply(this, KxPillApplierOptions.CapsuleDefault);
//     // 或只处理指定容器：
//     KxPillApplier.Apply(pnlTitleBar, new KxPillApplierOptions { ... });
//
// 【重裁时机】控件尺寸变化后 Region 会失配（Region 是按尺寸建的）。
//   本类提供 AttachResizeWatcher(Control root)：给被裁的控件挂 Resize 事件，
//   尺寸变了自动重裁（自愈，避免"窗体拉大后圆角不见了"）。
//
// 【线程】UI 线程调用（Region 是 GDI 句柄，必须在 UI 线程操作）。
// =========================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>圆角应用参数。</summary>
public class KxPillApplierOptions
{
    /// <summary>形状档位：胶囊（默认，两端半圆）。</summary>
    public KxPillShape Shape { get; set; } = KxPillShape.Capsule;

    /// <summary>
    /// Auto 档的"胶囊/圆角"分界阈值（长边/短边比，默认 2.2）。
    /// <para>≤ 阈值 → 胶囊；> 阈值 → 圆角矩形（避免宽扁控件被裁成椭圆）。</para>
    /// </summary>
    public double AutoShapeRatio { get; set; } = 2.2;

    /// <summary>
    /// Auto 档的"胶囊高度上限"（px，默认 44）。
    /// <para><b>为什么还需要这个判据</b>：光看宽高比不够——92×72 的点位格子卡片
    /// 长宽比只有 1.28（按比例判会判成胶囊），但它是**大块**不是"矮胖条"，
    /// 裁成胶囊同样是椭圆（实拍坐过）。胶囊的视觉本质是"细长按钮"，
    /// 所以还得加一条**高度上限**：控件越高越不可能是胶囊。</para>
    /// </summary>
    public int AutoMaxPillHeight { get; set; } = 44;

    /// <summary>圆角矩形的半径（px，Shape=Rounded 时生效；默认 8）。</summary>
    public int Radius { get; set; } = 8;

    /// <summary>是否跳过 TextBox/ComboBox（默认 true——系统边框裁不圆，裁了更难看）。</summary>
    public bool SkipSystemBorderedInputs { get; set; } = true;

    /// <summary>是否给控件挂 Resize 自动重裁（默认 true）。</summary>
    public bool WatchResize { get; set; } = true;

    /// <summary>只处理这些类型的控件；null = 全部（除排除项外）。</summary>
    public Type[]? OnlyTypes { get; set; }

    /// <summary>排除这些类型的控件（宿主自绘件等）。</summary>
    public Type[]? ExcludeTypes { get; set; }

    /// <summary>胶囊档的预设参数。</summary>
    public static KxPillApplierOptions CapsuleDefault
    {
        get { return new KxPillApplierOptions { Shape = KxPillShape.Capsule }; }
    }

    /// <summary>圆角矩形档的预设参数（8px）。</summary>
    public static KxPillApplierOptions RoundedDefault
    {
        get { return new KxPillApplierOptions { Shape = KxPillShape.Rounded, Radius = 8 }; }
    }
}

/// <summary>
/// 圆角/胶囊批量应用器（静态工具类）。
/// </summary>
public static class KxPillApplier
{
    /// <summary>
    /// 给一棵控件树批量套圆角/胶囊。
    /// </summary>
    /// <param name="root">根控件（通常是窗体或某个面板）。</param>
    /// <param name="options">应用参数；null = 胶囊默认档。</param>
    /// <returns>实际套上圆角的控件数量（便于调用方自检/测试断言）。</returns>
    public static int Apply(Control root, KxPillApplierOptions options)
    {
        if (root == null) return 0;
        options = options ?? KxPillApplierOptions.CapsuleDefault;
        int count = 0;
        foreach (Control c in Enumerate(root))
        {
            if (c == root) continue;   // 根本身一般不裁（窗体圆角由 KxRoundForm 负责）
            if (!ShouldProcess(c, options)) continue;
            ApplyToControl(c, options);
            count++;
        }
        return count;
    }

    /// <summary>
    /// 给单个控件套圆角/胶囊（幂等：重复调用只是重裁一次，不叠加）。
    /// </summary>
    /// <param name="c">目标控件。</param>
    /// <param name="options">应用参数；null = 胶囊默认档。</param>
    public static void ApplyToControl(Control c, KxPillApplierOptions options)
    {
        if (c == null || c.IsDisposed) return;
        options = options ?? KxPillApplierOptions.CapsuleDefault;

        // Region 只能裁"控件自身的绘制区域"，裁不掉系统绘制的边框。
        // TextBox 的 FixedSingle 边框、ComboBox 的下拉箭头都是系统画的，
        // 裁完会留下半截直角的残线（比不裁更难看）——所以直接跳过。
        if (options.SkipSystemBorderedInputs && IsSystemBorderedInput(c)) return;

        // 高度太小裁不出胶囊（半径按短边一半，短边 < 2px 时无意义）。
        if (c.Width <= 1 || c.Height <= 1) return;

        // 【形状自动分档】Auto 档：按控件的宽高比决定"胶囊"还是"圆角矩形"。
        // 为什么需要：胶囊 = 两端半圆，视觉上要求控件**接近方形或短扁条**
        // （如 88×30 的按钮）。若控件**宽远大于高**（如 120×90 的点位格子卡片、
        // 或 300×40 的长条），硬裁胶囊会得到一个"椭圆"（短边两端各切一个大弧），
        // 看起来像被压扁的球，非常难看。
        // 判据：长边/短边 > 阈值(默认 2.2) → 用圆角矩形（半径 8px），否则用胶囊。
        bool usePill = ResolvePill(c, options);

        try
        {
            Region? old = null;
            try { old = c.Region; } catch { }
            c.Region = KxRoundPath.ToRegion(c.Width, c.Height, usePill, options.Radius);
            try { if (old != null) old.Dispose(); } catch { }
        }
        catch { /* 单控件裁剪失败不阻断其它控件 */ }

        if (options.WatchResize) AttachResizeWatcher(c, options);
    }

    /// <summary>
    /// 形状分档判定：这次该控件用胶囊还是圆角矩形。
    /// <para>Auto 档按宽高比自动决定（宽远大于高的控件用圆角矩形，避免裁成椭圆）；
    /// 其余档位直接用 options.Shape。</para>
    /// </summary>
    /// <param name="c">目标控件。</param>
    /// <param name="options">应用参数。</param>
    /// <returns>true = 用胶囊；false = 用圆角矩形。</returns>
    private static bool ResolvePill(Control c, KxPillApplierOptions options)
    {
        if (options.Shape != KxPillShape.Auto)
            return options.Shape == KxPillShape.Capsule;

        // 判据①：高度上限——胶囊是"细长按钮"形态，控件太高（卡片/格子）一律圆角矩形。
        if (c.Height > options.AutoMaxPillHeight) return false;

        // 判据②：长宽比——太宽扁的（如 300×40 长条）裁胶囊会变形，用圆角矩形。
        int longSide = Math.Max(c.Width, c.Height);
        int shortSide = Math.Min(c.Width, c.Height);
        return shortSide > 0 && ((double)longSide / shortSide) <= options.AutoShapeRatio;
    }

    /// <summary>
    /// 给控件挂 Resize 自动重裁（自愈：窗体拉大/控件改尺寸后圆角不丢）。
    /// <para>重复挂接会被标记拦掉，不会叠加事件（避免多次触发）。</para>
    /// </summary>
    /// <param name="c">目标控件。</param>
    /// <param name="options">应用参数（重裁时复用）。</param>
    public static void AttachResizeWatcher(Control c, KxPillApplierOptions options)
    {
        if (c == null || c.IsDisposed) return;
        options = options ?? KxPillApplierOptions.CapsuleDefault;
        if (c.Tag is string tag && tag.Contains("KxPillWatched")) return;   // 已挂过

        try
        {
            c.Resize += (s, e) =>
            {
                try
                {
                    var ctrl = s as Control;
                    if (ctrl == null || ctrl.IsDisposed) return;
                    if (ctrl.Width <= 1 || ctrl.Height <= 1) return;
                    Region? old = null;
                    try { old = ctrl.Region; } catch { }
                    // 形状分档与首次应用保持一致（否则尺寸一变就可能从圆角矩形变回椭圆）。
                    ctrl.Region = KxRoundPath.ToRegion(ctrl.Width, ctrl.Height,
                        ResolvePill(ctrl, options), options.Radius);
                    try { if (old != null) old.Dispose(); } catch { }
                }
                catch { }
            };
            // 用 Tag 打标记（Tag 可能被宿主用于其它语义，故用复合标记串）。
            c.Tag = (c.Tag as string ?? string.Empty) + "|KxPillWatched";
        }
        catch { }
    }

    /// <summary>枚举控件树（深度优先，含根）。</summary>
    private static IEnumerable<Control> Enumerate(Control root)
    {
        var stack = new Stack<Control>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            Control c = stack.Pop();
            yield return c;
            Control[] children;
            try
            {
                children = new Control[c.Controls.Count];
                c.Controls.CopyTo(children, 0);
            }
            catch { continue; }
            for (int i = children.Length - 1; i >= 0; i--)
            {
                if (children[i] != null) stack.Push(children[i]);
            }
        }
    }

    /// <summary>该控件是否应被处理（按类型白/黑名单）。</summary>
    private static bool ShouldProcess(Control c, KxPillApplierOptions options)
    {
        Type t = c.GetType();

        // 库内自绘件自己管外观，别裁（裁了会把抗锯齿边缘切掉，也会把
        // 关闭钮裁成胶囊——实拍踩过：右上角出现一个白色圆角方块）。
        if (t == typeof(KxPillButton) || t == typeof(KxPillPanel) || t == typeof(KxPillInput)
            || t == typeof(KxPillDisplay) || t == typeof(KxPillComboBox) || t == typeof(KxCloseButton))
            return false;

        // 排除名单。
        if (options.ExcludeTypes != null)
        {
            foreach (var ex in options.ExcludeTypes)
            {
                if (ex != null && ex.IsAssignableFrom(t)) return false;
            }
        }

        // 白名单（只处理这些）。
        if (options.OnlyTypes != null && options.OnlyTypes.Length > 0)
        {
            foreach (var ot in options.OnlyTypes)
            {
                if (ot != null && ot.IsAssignableFrom(t)) return true;
            }
            return false;
        }

        // 默认：只处理"自带绘制底色"的**矩形**小控件。
        // 【为什么不含 Panel】Panel 是**布局容器**（常常铺满整个弹窗），
        // 裁它会让子控件之间露出底色；大容器裁成胶囊还会出现
        // "整个窗体被一个巨大圆弧切开"的诡异观感
        // （IrisVision SettingsForm 实拍踩过：pnlScroll 被裁成大圆，内容被切）。
        // Panel 要圆角请显式用 KxPillPanel（自绘件，自带描边能力）。
        // 同理不处理 TableLayoutPanel / FlowLayoutPanel / GroupBox / TabControl。
        //
        // 【为什么不含 CheckBox / RadioButton】它们是**方形**控件（勾选框是方块、
        // 单选钮是圆点），裁成胶囊会把方框的四角切掉 → 勾选框"缺角/变形"
        // （IrisVision SettingsForm 实拍坐过：chkAutoFit/chkWindowIndex 的
        // 勾选方框被裁成胶囊，左上右下各缺一块，非常难看）。
        // 勾选框要圆角请用宿主自绘控件（库侧后续可补 KxPillCheckBox）。
        //
        // 【为什么也不含 Label / Button —— V1.3.0 实拍坐实的"假圆角"】
        //   原生 Label/Button 的底色是**系统按矩形画的**，Region 只是把矩形四角
        //   "切掉"——切出来的边缘是**直线 + 一小段圆弧**，视觉上不是圆角而是
        //   "鼓包"（实拍：OK/NG 计数徽标两端像被挤过的胶囊，端部有明显直边）。
        //   真正的圆角必须**自己用 GraphicsPath 画出来**（抗锯齿弧线）。
        //   ⇒ 请改用库内自绘控件（KxPillLabel / KxPillButton / KxPillPanel），
        //     不要指望 Region 能把系统绘制的方块变成圆角。
        return false;   // V1.3.0：不再对原生控件做 Region 裁剪（假圆角）
    }

    /// <summary>是否是"系统绘制的边框"类输入控件（裁不圆，必须跳过）。</summary>
    private static bool IsSystemBorderedInput(Control c)
    {
        return c is TextBox
            || c is ComboBox
            || c is NumericUpDown
            || c is RichTextBox
            || c is MaskedTextBox
            || c is DateTimePicker
            || c is ListBox
            || c is CheckedListBox;
    }
}
