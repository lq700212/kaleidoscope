// =========================================================================
// KxPillInputConverter：运行时把原生输入框"套壳"成自绘圆角件（V1.1.0 新增）
//
// 【干什么】遍历控件树，把原生 TextBox / ComboBox **在运行时套上一个自绘的
//   圆角外壳**，让它们看起来是圆角/胶囊。
//
// 【方案选型：为什么是"套壳"而不是"换控件"】
//   换控件（把 TextBox 换成 KxPillInput）看起来更干净，但**风险极高**：
//   ① 窗体代码里挂的是 <c>txtUser.TextChanged += ...</c>，
//      换控件后宿主代码引用的是**旧对象**，事件/绑定全部脱钩；
//      C# 不允许"读取事件再转发"（CS0079），要转发就得让宿主改代码逐个改引用；
//   ② TextBox 的 DataBindings（配置项双向绑定）换控件后失效，
//      不迁移 = 用户输入不落配置（静默丢数据，最难查的 bug）；
//   ③ 39 个 TextBox + 10 个 ComboBox 分散在 11 个窗体，逐个改引用必漏。
//
//   【套壳方案怎么绕开上面三个问题】
//   原控件**原地保留、继续在控件树上**，只是：
//     · 把它的 BorderStyle 改成 None（去掉那条裁不圆的系统边框）；
//     · 把它的 BackColor 设成透明（让外壳的底色透出来）；
//     · 在它**下面**插一个自绘外壳控件（同一位置同尺寸），外壳画圆角底+描边；
//     · 原控件叠在外壳之上，仍然正常接收鼠标/焦点/输入法。
//   于是：外观圆角了，**行为一点没变**（事件、绑定、Tab 顺序、宿主代码全部原样）。
//
// 【为什么 ComboBox 的箭头仍是直角】
//   ComboBox 的下拉箭头是**系统绘制**的，且 ComboBox 是"整体绘制"控件
//   （不能像 TextBox 那样把 BorderStyle 去掉只留内容），拆不出来。
//   所以 ComboBox 走**整体替换**（换成 KxPillComboBox 自绘箭头）——
//   ComboBox 的 SelectedIndexChanged 事件可以安全转接，因为宿主对
//   ComboBox 的引用绝大多数是**通过控件名在 Designer 里存的字段**，
//   而 Designer 字段在替换后仍指向旧对象……（故 ComboBox 默认**不替换**，
//   由宿主显式调用 ReplaceComboBox 逐个处理）。
//
// 【怎么接】
//     KxPillInputConverter.ApplyAll(this);   // 窗体构造末尾调一次（TextBox 套壳）
//
// 【线程】UI 线程调用（要动控件树）。
// =========================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 运行时输入框圆角化（给原生 TextBox 套自绘圆角外壳）。
/// </summary>
public static class KxPillInputConverter
{
    /// <summary>
    /// 遍历控件树，给原生 TextBox 套上自绘圆角外壳（ComboBox 不在此处理，
    /// 见类注释"方案选型"）。
    /// </summary>
    /// <param name="root">根控件（窗体或面板）。</param>
    /// <param name="shape">外壳形状档位（默认胶囊）。</param>
    /// <returns>实际处理的控件数量。</returns>
    public static int ApplyAll(Control root, KxPillShape shape = KxPillShape.Capsule)
    {
        if (root == null || root.IsDisposed) return 0;
        int count = 0;
        var list = new List<Control>();
        Collect(root, list);
        foreach (var c in list)
        {
            if (ApplyShell(c, shape)) count++;
        }
        return count;
    }
    /// <summary>递归收集控件树（快照）。</summary>
    private static void Collect(Control c, List<Control> into)
    {
        into.Add(c);
        Control[] children;
        try
            {
                children = new Control[c.Controls.Count];
                c.Controls.CopyTo(children, 0);
            }
        catch { return; }
        foreach (var child in children)
        {
            if (child != null) Collect(child, into);
        }
    }

    /// <summary>给单个 TextBox 套壳；返回 true=已处理。</summary>
    private static bool ApplyShell(Control c, KxPillShape shape)
    {
        if (c == null || c.IsDisposed) return false;

        var tb = c as TextBox;
        if (tb == null) return false;

        // 自绘件 → 跳过（KxPillInput 不是 TextBox 子类，此处仅为可读性保留说明）。
        // 多行 → 不套（多行框要保留原生边框与滚动行为）。
        if (tb.Multiline) return false;
        // 已经套过 → 跳过（Tag 打标记，防重复）。
        if (tb.Tag is string tag && tag.Contains("KxPillShell")) return false;

        var parent = tb.Parent;
        if (parent == null) return false;

        // 太小 → 不套（裁不出胶囊，且会挤掉内容）。
        if (tb.Width < 20 || tb.Height < 16) return false;

        try
        {
            int index = parent.Controls.GetChildIndex(tb);
            var bounds = tb.Bounds;

            // ① 外壳控件：自绘圆角底 + 描边，位置与原 TextBox 完全一致。
            var shell = new KxPillShell
            {
                Location = bounds.Location,
                Size = bounds.Size,
                PillShape = shape,
                BackColor = tb.BackColor,          // 底色跟随原控件（主题切换后由宿主重刷）
                ForeColor = tb.ForeColor,
                BorderColor = Color.FromArgb(200, 210, 225),
            };

            // ② 原 TextBox 去掉系统边框 + 底色与壳同色，叠在壳上。
            //    【关键：不能设 BackColor=Transparent】——WinForms 的透明背景需要
            //    父容器 SupportsTransparentBackColor 才生效，而 TextBox 不支持，
            //    设了会抛异常或渲染成父色。
            //
            //    【V1.3.0 关键修正：TextBox 必须**避开壳的圆角区**】
            //    TextBox 是**不透明矩形**，它盖在壳上时会把壳的**左右端圆角**盖掉
            //    → 视觉上"输入框左侧缺一段弧"（实拍：用户名框左端被切）。
            //    正解：TextBox 左右各内缩 **半个胶囊直径**（= 圆角半径），
            //    只在壳的**中部矩形区**上绘制；两端圆角完全由壳自绘、不会被盖。
            //    宽度同步收窄，保证右端也不越界。
            tb.BorderStyle = BorderStyle.None;
            tb.BackColor = shell.BackColor;
            int radius = Math.Max(1, shell.Height / 2);      // 胶囊半径 = 高/2
            int sideInset = radius + 2;                        // 端头留出圆角空间
            tb.Location = new Point(bounds.X + sideInset, bounds.Y + 2);
            tb.Size = new Size(Math.Max(1, bounds.Width - sideInset * 2),
                               Math.Max(1, bounds.Height - 4));
            tb.TextAlign = HorizontalAlignment.Left;
            // 去掉系统内边距（BorderStyle=None 时仍有一点内缩，这里归零）。
            tb.Margin = new Padding(0);

            // ③ 插入外壳到 TextBox **下面**（索引 = TextBox 索引 + 1，
            //    后加的控件在下层 → 先加的 TextBox 在上层）。
            parent.Controls.Add(shell);
            parent.Controls.SetChildIndex(shell, index + 1);
            parent.Controls.SetChildIndex(tb, index);

            // ④ 打标记，防重复处理。
            tb.Tag = (tb.Tag as string ?? string.Empty) + "|KxPillShell";
            shell.Tag = "KxPillShell";

            // ⑤ 尺寸变化时外壳跟着变（窗体缩放/布局变化）。
            tb.Resize += (s, e) =>
            {
                try
                {
                    var t = s as TextBox;
                    if (t == null || t.IsDisposed) return;
                    var sh = FindShell(t);
                    if (sh == null) return;
                    // 偏移口径与上面一致（sideInset = 半径+2）。
                    int r2 = Math.Max(1, sh.Height / 2);
                    int inset2 = r2 + 2;
                    sh.Location = new Point(t.Left - inset2, t.Top - 2);
                    sh.Size = new Size(t.Width + inset2 * 2, t.Height + 4);
                }
                catch { }
            };
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 把一个原生 ComboBox **整体替换**成 <see cref="KxPillComboBox"/>（自绘箭头 + 圆角外壳）。
    /// <para><b>什么时候用</b>：ComboBox 的下拉箭头是系统绘制的，套壳方案对它无效
    /// （ComboBox 是"整体绘制"控件，拆不出内容层），只有整体替换才能圆角。</para>
    /// <para><b>⚠️ 已知限制：事件无法转接</b>。C# 禁止读取事件（CS0079：
    /// "事件只能出现在 += / -= 的左值"），所以本方法<b>不能</b>把旧 ComboBox 的
    /// SelectedIndexChanged 等事件搬到新控件上——宿主代码若挂了这些事件，
    /// 替换后会失效。</para>
    /// <para><b>正确用法</b>：宿主把 Designer 里的 ComboBox <b>直接改成</b>
    /// <c>KxPillComboBox</c> 类型（字段名保持不变），业务代码零改动即可
    /// （KxPillComboBox 的 Items/SelectedIndex/SelectedIndexChanged 都是
    /// 转发到内层原生 ComboBox 的原生行为）。本方法仅供"运行时临时换皮"的
    /// 轻量场景，<b>调用方必须自行确认原 ComboBox 上没有挂事件</b>。</para>
    /// </summary>
    /// <param name="cb">原生 ComboBox。</param>
    /// <param name="shape">形状档位（默认胶囊）。</param>
    /// <returns>替换后的新控件；失败返回 null（cb 保持原样）。</returns>
    public static KxPillComboBox? ReplaceComboBox(ComboBox cb, KxPillShape shape = KxPillShape.Capsule)
    {
        if (cb == null || cb.IsDisposed) return null;
        var parent = cb.Parent;
        if (parent == null) return null;
        // 【V1.3.0】KxPillComboBox 已改为"外壳 Panel + 内嵌 ComboBox"（不再继承 ComboBox），
        // 所以这里不存在"已经是 KxPillComboBox"的情况（原生 ComboBox 永远不是它）。

        try
        {
            int index = parent.Controls.GetChildIndex(cb);
            var bounds = cb.Bounds;
            var font = cb.Font;
            var fore = cb.ForeColor;
            var back = cb.BackColor;
            var items = new List<object>();
            foreach (object o in cb.Items) items.Add(o);
            int selected = cb.SelectedIndex;
            var dropStyle = cb.DropDownStyle;
            int itemHeight = cb.ItemHeight;
            bool enabled = cb.Enabled;
            var tag = cb.Tag;
            string name = cb.Name;
            int tabIndex = cb.TabIndex;

            var box = new KxPillComboBox
            {
                Location = bounds.Location,
                Size = bounds.Size,
                Font = font,
                ForeColor = fore,
                BackColor = back,
                DropDownStyle = dropStyle,
                Enabled = enabled,
                Tag = tag,
                Name = name,
                TabIndex = tabIndex,
                PillShape = shape,
            };
            if (itemHeight > 0) box.ItemHeight = itemHeight;

            foreach (object o in items) box.Items.Add(o);
            if (selected >= 0 && selected < box.Items.Count) box.SelectedIndex = selected;

            parent.Controls.Remove(cb);
            parent.Controls.Add(box);
            parent.Controls.SetChildIndex(box, index);
            return box;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>按标记找到某 TextBox 对应的外壳控件。</summary>
    private static KxPillShell? FindShell(Control tb)
    {
        try
        {
            if (tb.Parent == null) return null;
            foreach (Control c in tb.Parent.Controls)
            {
                var sh = c as KxPillShell;
                if (sh != null) return sh;
            }
        }
        catch { }
        return null;
    }
}

/// <summary>
/// 自绘圆角外壳（内部用；套在原生 TextBox 下面当"底 + 描边"）。
/// </summary>
internal class KxPillShell : Control
{
    private KxPillShape _pillShape = KxPillShape.Capsule;
    private int _pillRadius = 8;
    private Color _borderColor = Color.FromArgb(200, 210, 225);

    public KxPillShell()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint
                  | ControlStyles.UserPaint
                  | ControlStyles.OptimizedDoubleBuffer
                  | ControlStyles.ResizeRedraw, true);
        // 外壳不接收鼠标（否则会挡住上面的 TextBox 收不到焦点）。
        SetStyle(ControlStyles.Selectable, false);
    }

    public KxPillShape PillShape
    {
        get { return _pillShape; }
        set { _pillShape = value; ApplySelfRegion(); Invalidate(); }
    }

    public int PillRadius
    {
        get { return _pillRadius; }
        set { _pillRadius = value; ApplySelfRegion(); Invalidate(); }
    }

    public Color BorderColor
    {
        get { return _borderColor; }
        set { _borderColor = value; Invalidate(); }
    }

    /// <summary>
    /// 自裁 Region（**关键**：不裁的话四角外是"空洞"，会露出方的父底色
    /// —— 实拍表现就是"输入框右侧圆弧断开 / 左侧残缺"，用户反馈的正是这个）。
    /// <para>口径与绘制路径同源（见 <see cref="KxRoundPath.OuterRegion"/>）。</para>
    /// </summary>
    private void ApplySelfRegion()
    {
        try
        {
            if (Width <= 1 || Height <= 1) return;
            Region? old = null;
            try { old = Region; } catch { }
            Region = KxRoundPath.OuterRegion(Width, Height,
                _pillShape == KxPillShape.Capsule, _pillRadius);
            try { if (old != null) old.Dispose(); } catch { }
        }
        catch { /* 裁剪失败只影响四角弧 */ }
    }

    /// <summary>尺寸变化后重裁 Region。</summary>
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ApplySelfRegion();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        Rectangle rect = new Rectangle(0, 0, Width, Height);
        if (rect.Width <= 2 || rect.Height <= 2) return;

        // 【V1.3.0 口径】绘制路径内缩 3px、半径同步少 3（与 Region 同源），
        // 描边完整落在裁剪区内侧，圆弧平滑无断口。
        using (var path = KxRoundPath.InnerPath(rect,
                   _pillShape == KxPillShape.Capsule, _pillRadius))
        {
            using (var brush = new SolidBrush(BackColor))
                g.FillPath(brush, path);
            using (var strokePath = KxRoundPath.StrokePath(rect.Width, rect.Height,
                _pillShape == KxPillShape.Capsule, _pillRadius))
            using (var pen = new Pen(_borderColor, 1f))
                g.DrawPath(pen, strokePath);

        }
    }
}
