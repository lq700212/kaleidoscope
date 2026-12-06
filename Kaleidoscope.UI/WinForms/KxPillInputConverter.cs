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

        var parent = tb.Parent;
        if (parent == null) return false;

        // 【V1.8.3 关键修正：绝不处理"系统复合控件内部的编辑框"】
        // NumericUpDown / DomainUpDown 内部有一个系统管理的编辑框（UpDownEdit，
        // 是 TextBox 子类，会被上面的递归收集捞到）；ComboBox 的 DropDown 风格同样
        // 带一个内部 Edit 子控件。它们**不是宿主摆放的独立输入框**，而是父控件自己
        // 布局、自己画边框的零件——给它套壳会出两类肉眼难归因的事故：
        //   ① 壳（白底圆角）被插进 NumericUpDown.Controls，位置 = tb.Left - inset，
        //      会**伸到 NumericUpDown 左边界以外 10 多像素**，把父控件自己绘制的
        //      **左边框整条盖成白色**（实拍：系统配置页"显示窗口行/列"两个数字框
        //      左边框消失，用户反馈"左侧边框被遮挡"）；
        //   ② 数字被内缩（Left += inset）、宽度被砍掉 2×inset，内容显示发挤。
        // 为什么"平时看不出来、一放大就中招"：UpDownEdit 未缩放时高度只有 13px，
        // 被下面"太小不套（Height < 16）"挡掉；一旦 UiLayout.FitDialog / 高 DPI 把
        // 窗体放大到 1.25 倍，内部编辑框高度涨到 21px ≥ 16，套壳立刻生效——
        // 表现成"只有某档分辨率/某台机器上边框没了"，极难归因。
        if (parent is UpDownBase || parent is ComboBox) return false;

        // 已经套过 → 跳过。
        // 【V1.3.1 关键修正：不再用 Tag 打标记】旧实现把标记拼进 tb.Tag
        // （`(tb.Tag as string ?? "") + "|KxPillShell"`），有两个真实事故：
        //   ① 宿主 Tag 是**对象**时（行对象/权限键/料号实体），`as string` 得到 null
        //      → Tag 被整个覆盖成 "|KxPillShell"，业务侧读 Tag 直接拿到 null；
        //   ② 宿主 Tag 是字符串时被追加脏后缀，按 Tag 相等判断的分支全部失配。
        // 新做法：外壳自己记录 TargetTextBox，按对象身份精确判重，宿主 Tag 一个字节都不碰。
        if (FindShell(tb) != null) return false;

        // 太小 → 不套（裁不出胶囊，且会挤掉内容）。
        if (tb.Width < 20 || tb.Height < 16) return false;

        try
        {
            int index = parent.Controls.GetChildIndex(tb);
            var bounds = tb.Bounds;

            // 【V1.3.1】判断"底色是否由宿主定制过"：
            //   TextBox 从未被显式设过底色时，BackColor == SystemColors.Window；
            //   宿主定制过（只读灰底/警示黄底等）就不该被主题色冲掉。
            //   跟随档在换肤时由外壳统一同步 tb.BackColor（见 KxPillShell.OnThemeTokensChanged）。
            bool followThemeBack = tb.BackColor.ToArgb() == SystemColors.Window.ToArgb();

            // ① 外壳控件：自绘圆角底 + 描边，位置与原 TextBox 完全一致。
            //    V1.3.1 起底色/描边默认实时取主题 Token（不再写死浅色 200,210,225），
            //    宿主显式设 BorderColor 时以宿主为准。
            var shell = new KxPillShell
            {
                Location = bounds.Location,
                Size = bounds.Size,
                PillShape = shape,
                TargetTextBox = tb,
                FollowThemeBackColor = followThemeBack,
                BackColor = followThemeBack ? ResolveInputBg() : tb.BackColor,
                ForeColor = tb.ForeColor,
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
            // 底色与壳同色；跟随档的初次赋值也在这里（之后换肤由壳的 Changed 回调同步）。
            tb.BackColor = followThemeBack ? ResolveInputBg() : shell.BackColor;
            // 【V1.8.1 关键修正：内缩量必须由**输入框自身高度**推导，不能读壳的高度】
            // 旧实现用 shell.Height / 2，而 shell.Height 在"外部 Control.Scale 期间"
            // 正处于中间态（可能已被放大、也可能还没），读它算出的内缩量一次一个样；
            // 更糟的是 tb.Resize 回调也在那一刻被触发，于是"壳被 Scale 放大一次"
            // + "回调又按放大后的坐标重写一次" = 双重放大。
            // 实测：报表窗 UiLayout.FitDialog 缩放 1.25 后，SN 输入框的壳从应在
            // (558,14,248,24) 跑成 (701,18,305,25)，把右边【查询】【导出 Excel】
            // 两个按钮整个盖住（浅色壳底 + 按钮蓝底，肉眼只见极淡轮廓）。
            // 新公式只用 tb 的当前尺寸，**幂等**：同一 tb 尺寸永远算出同一个壳矩形，
            // 因此不论 Scale/Resize 以什么顺序触发多少次，最终都收敛到正确值。
            int sideInset = ShellInsetFor(tb.Height);
            tb.Location = new Point(bounds.X + sideInset, bounds.Y + 2);
            tb.Size = new Size(Math.Max(1, bounds.Width - sideInset * 2),
                               Math.Max(1, bounds.Height - 4));
            // 【V1.3.1】不强制 tb.TextAlign —— 宿主可能设了 Center/Right（金额、数量列），
            // 套壳只该改"外观"不该改"内容对齐"，改对齐属于行为倒退。
            // 去掉系统内边距（BorderStyle=None 时仍有一点内缩，这里归零）。
            tb.Margin = new Padding(0);

            // ③ 插入外壳到 TextBox **下面**（索引 = TextBox 索引 + 1，
            //    后加的控件在下层 → 先加的 TextBox 在上层）。
            parent.Controls.Add(shell);
            parent.Controls.SetChildIndex(shell, index + 1);
            parent.Controls.SetChildIndex(tb, index);

            // ④ 【V1.3.1】不再写 Tag。判重与配对全靠 shell.TargetTextBox
            //    （见 FindShell），宿主 Tag 原样保留。

            // ⑤ 尺寸变化时外壳跟着变（窗体缩放/布局变化）。
            //    【V1.8.1】统一走 SyncShellBounds 这个幂等函数——它只用 tb 的当前尺寸
            //    推导壳矩形，重复调用无副作用（旧实现在回调里读 sh.Height，与外部
            //    Control.Scale 叠加时会双重放大，见上面 sideInset 处的血泪注释）。
            tb.Resize += (s, e) =>
            {
                try
                {
                    var t = s as TextBox;
                    if (t == null || t.IsDisposed) return;
                    var sh = FindShell(t);
                    if (sh == null) return;
                    SyncShellBounds(sh, t);
                }
                catch { }
            };
            // 首次创建时也走同一函数校准一遍（创建用的是 bounds，可能与内缩后不一致）。
            SyncShellBounds(shell, tb);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 壳的左右内缩量（= 半个胶囊直径 + 端头留白），**只由输入框高度推导**。
    /// <para>为什么不用壳自身高度：外部 <see cref="Control.Scale(SizeF)"/> 期间壳的
    /// 尺寸处于中间态，读它会算出漂移的内缩量（V1.8.1 报表窗按钮被壳盖住的事故）。</para>
    /// </summary>
    private static int ShellInsetFor(int textBoxHeight)
    {
        // 壳高 = 输入框高 + 4（上下各 2px），胶囊半径 = 壳高 / 2。
        return Math.Max(3, (Math.Max(1, textBoxHeight) + 4) / 2 + 2);
    }

    /// <summary>
    /// 把壳矩形同步到"正好包住目标输入框"。**幂等**：同一 tb 尺寸反复调用结果相同。
    /// <para>【V1.8.1 为什么要幂等】<see cref="Control.Scale(SizeF)"/> 会缩放整棵控件树，
    /// 期间 tb 的 Resize 会被多次触发（父容器先缩放、子控件后缩放），若回调不是幂等的，
    /// 每次触发都会把壳往错误方向再推一次（实测放大 1.25 倍时壳跑到 ×1.56 的位置）。</para>
    /// </summary>
    private static void SyncShellBounds(KxPillShell shell, TextBox tb)
    {
        if (shell == null || shell.IsDisposed || tb == null || tb.IsDisposed) return;
        int inset = ShellInsetFor(tb.Height);
        int left = tb.Left - inset;
        int top = tb.Top - 2;
        int width = tb.Width + inset * 2;
        int height = tb.Height + 4;
        if (width < 1) width = 1;
        if (height < 1) height = 1;
        if (shell.Left != left) shell.Left = left;
        if (shell.Top != top) shell.Top = top;
        if (shell.Width != width) shell.Width = width;
        if (shell.Height != height) shell.Height = height;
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

    /// <summary>
    /// 按"外壳记录的目标对象"精确查找对应外壳（V1.3.1）。
    /// <para>【为什么改】旧实现遍历父容器取<b>第一个</b> KxPillShell：同一个 Panel 里
    /// 有两个 TextBox 时，第二个输入框会拿到第一个的外壳——尺寸事件把别人的框撑歪，
    /// 换肤也只刷到一个框。现在按 <see cref="KxPillShell.TargetTextBox"/> 对象身份匹配，
    /// 同容器任意多个输入框都各对各。</para>
    /// </summary>
    private static KxPillShell? FindShell(Control tb)
    {
        try
        {
            if (tb.Parent == null) return null;
            foreach (Control c in tb.Parent.Controls)
            {
                var sh = c as KxPillShell;
                if (sh != null && ReferenceEquals(sh.TargetTextBox, tb)) return sh;
            }
        }
        catch { }
        return null;
    }

    /// <summary>
    /// 取当前主题输入框底色，并修掉「透明」这个非法值（V1.3.1）。
    /// <para>【为什么】TextBox.BackColor 不接受 Color.Transparent（没有
    /// SupportsTransparentBackColor），宿主主题若把 InputBg 注入成透明，
    /// 直接赋值会抛 ArgumentException，整个套壳流程被 catch 吞掉、控件静默不变。
    /// 缺省色板已改为实底，这里是对宿主覆盖值的防御。</para>
    /// </summary>
    internal static Color ResolveInputBg()
    {
        Color c = KxThemeTokens.Get(KxToken.InputBg);
        return c.A == 0 ? SystemColors.Window : c;
    }
}

/// <summary>
/// 自绘圆角外壳（内部用；套在原生 TextBox 下面当"底 + 描边"）。
/// <para>【V1.3.1 主题化】底色与描边默认实时取 <see cref="KxThemeTokens"/>
/// （InputBg / InputBorder），并在句柄存活期间订阅主题变化：换肤时同时更新
/// 自己的绘制色和上层 TextBox 的 BackColor。宿主显式设过 <see cref="BorderColor"/>
/// 或输入框底色时，对应通道以宿主定制为准（见 <see cref="FollowThemeBackColor"/>）。</para>
/// </summary>
internal class KxPillShell : Control
{
    private KxPillShape _pillShape = KxPillShape.Capsule;
    private int _pillRadius = 8;

    /// <summary>宿主显式指定过的描边色（仅当 <see cref="_borderFromTheme"/> 为 false 时使用）。</summary>
    private Color _borderColor;

    /// <summary>描边是否跟随主题（默认 true；宿主显式设 BorderColor 后置 false）。</summary>
    private bool _borderFromTheme = true;

    /// <summary>
    /// 外壳对应的原生输入框（V1.3.1）。
    /// <para>【为什么需要】判重、找壳、换肤同步底色都要精确知道"我是给谁套的壳"。
    /// 旧实现靠 Tag 标记 + 父容器取第一个壳，同容器多输入框必然配错对。</para>
    /// </summary>
    internal TextBox? TargetTextBox { get; set; }

    /// <summary>
    /// 输入框底色是否跟随主题（V1.3.1）。
    /// <para>套壳时 TextBox.BackColor == SystemColors.Window（宿主没定制）→ true，
    /// 换肤时把 TextBox 底色同步成 InputBg；宿主定制过底色（只读灰/警示黄）→ false，
    /// 保持宿主颜色不动。</para>
    /// </summary>
    internal bool FollowThemeBackColor { get; set; } = true;

    public KxPillShell()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint
                  | ControlStyles.UserPaint
                  | ControlStyles.OptimizedDoubleBuffer
                  | ControlStyles.ResizeRedraw, true);
        // 外壳不接收鼠标（否则会挡住上面的 TextBox 收不到焦点）。
        SetStyle(ControlStyles.Selectable, false);
        // 初始底色取主题值：Region 四角外是父色，Region 内这一层要先有正确底色，
        // 否则首帧会闪一下父容器色再被 OnPaint 覆盖。
        BackColor = KxPillInputConverter.ResolveInputBg();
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

    /// <summary>
    /// 描边色：默认跟随 <see cref="KxToken.InputBorder"/>；
    /// 宿主显式设置后固定为该值（显式定制优先于主题）。
    /// </summary>
    public Color BorderColor
    {
        get { return _borderFromTheme ? KxThemeTokens.Get(KxToken.InputBorder) : _borderColor; }
        set { _borderFromTheme = false; _borderColor = value; Invalidate(); }
    }

    /// <summary>
    /// 上次绘制时的主题版本（V1.3.1）。
    /// <para>零订阅兜底：句柄还没创建（控件尚未上屏）就换肤时，Changed 订阅还不存在，
    /// 靠 OnPaint 比对版本号补同步，保证首次显示就是新主题色。</para>
    /// </summary>
    private int _paintedThemeVersion = -1;

    /// <summary>
    /// 主题变化回调（句柄存活期间订阅，销毁即退订 —— 静态事件常驻订阅会根住控件，
    /// 窗体关闭后整窗泄漏，这是本库文件头的血泪铁律）。
    /// </summary>
    private void OnThemeTokensChanged(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        // 跟随档：把外壳自身与上层输入框的底色同步成新主题色
        // （TextBox 不会自己跟着 Token 变；外壳的 BackColor 属性也要跟上，
        //  避免非 OnPaint 路径用到旧值）。
        if (FollowThemeBackColor)
        {
            Color back = KxPillInputConverter.ResolveInputBg();
            try { BackColor = back; } catch { }
            if (TargetTextBox != null && !TargetTextBox.IsDisposed)
            {
                try { TargetTextBox.BackColor = back; } catch { }
            }
        }
        // 描边跟随档由 BorderColor getter 实时取 Token，重绘即可；
        // 宿主定制档颜色不变，重绘也无害（统一走 Invalidate，逻辑最简）。
        Invalidate();
    }

    /// <inheritdoc/>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        KxThemeTokens.Changed += OnThemeTokensChanged;
    }

    /// <inheritdoc/>
    protected override void OnHandleDestroyed(EventArgs e)
    {
        // 先退订再走基类，确保任何销毁路径都不留静态引用。
        KxThemeTokens.Changed -= OnThemeTokensChanged;
        base.OnHandleDestroyed(e);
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
        // 同上：Region 差集失效区不够，外部 Scale 后文字会被裁（V1.8.1）。
        Invalidate();
    }

    /// <summary>
    /// 外壳**不参与**外部 <see cref="Control.Scale(SizeF)"/>（V1.8.1 关键）。
    /// <para>【为什么】壳的几何完全由目标 TextBox 驱动：<c>KxPillInputConverter.SyncShellBounds</c>
    /// 会在 tb 每次 Resize 时按"tb 当前矩形 + 固定内缩量"重算，**已经是按缩放后比例算出的结果**。
    /// 若再让 WinForms 把壳本身乘一次缩放系数，就是双重放大——实测 1.25 倍时壳从
    /// (558,14,248,24) 跑成 (701,18,305,25)，盖住右侧两个按钮。</para>
    /// <para>【为什么重写这个方法最稳】<see cref="Control.Scale(SizeF)"/> 的唯一入口就是
    /// <c>GetScaledBounds → SetBounds</c>；返回当前 Bounds 等于"原地不动"，不会触发
    /// 任何 Resize/重绘，也不需要猜 Scale 的内部时序（父容器/子控件的缩放顺序不保证）。</para>
    /// </summary>
    protected override Rectangle GetScaledBounds(Rectangle bounds, SizeF factor, BoundsSpecified specified)
    {
        // 返回**当前**Bounds（不是入参 bounds）：外部 Scale 想写什么值都保持现状，
        // 真正的尺寸由 SyncShellBounds 在 tb.Resize 时写入。
        return Bounds;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        Rectangle rect = new Rectangle(0, 0, Width, Height);
        if (rect.Width <= 2 || rect.Height <= 2) return;

        // 【V1.3.1】版本兜底：句柄未建时（未上屏就换肤）订阅还没挂，
        // 这里发现版本变了就补一次同步，保证首帧颜色正确。
        int ver = KxThemeTokens.Version;
        if (ver != _paintedThemeVersion)
        {
            _paintedThemeVersion = ver;
            if (FollowThemeBackColor)
            {
                Color token = KxPillInputConverter.ResolveInputBg();
                // token 被宿主意外覆盖成透明时退回白色：TextBox 不接受透明底色，
                // 直接赋值会抛 ArgumentException 并让整块输入区停在旧色。
                if (token.A == 0) token = SystemColors.Window;
                try
                {
                    BackColor = token;
                    if (TargetTextBox != null && !TargetTextBox.IsDisposed) TargetTextBox.BackColor = token;
                }
                catch { }
            }
        }

        // 【V1.3.1 口径】绘制路径内缩 3px、半径同步少 3（与 Region 同源），
        // 描边完整落在裁剪区内侧，圆弧平滑无断口。
        // 底色/描边都走属性 getter：跟随档实时吃 Token，宿主定制档吃注入值。
        Color back = FollowThemeBackColor ? KxPillInputConverter.ResolveInputBg() : BackColor;
        using (var path = KxRoundPath.InnerPath(rect,
                   _pillShape == KxPillShape.Capsule, _pillRadius))
        {
            using (var brush = new SolidBrush(back))
                g.FillPath(brush, path);
            using (var strokePath = KxRoundPath.StrokePath(rect.Width, rect.Height,
                _pillShape == KxPillShape.Capsule, _pillRadius))
            using (var pen = new Pen(BorderColor, 1f))
                g.DrawPath(pen, strokePath);

        }
    }
}
