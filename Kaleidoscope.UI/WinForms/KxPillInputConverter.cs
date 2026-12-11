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
// 【V1.8.6 文本垂直居中（两轮现场血泪）】
//   WinForms 单行 TextBox 的文字是**顶部对齐**的（实测：H=34 的 BorderStyle=None
//   文本框，文字中心固定在框顶往下 ~13px，不会随高度居中）。宿主为"看着不局促"
//   把输入框加高到 34px 后，文字就会贴在顶部（IrisVision 登录框实拍坐实）。
//   修复口径：**文本框只保留文字自然高度、在壳内垂直居中；壳保持宿主设计的高度**。
//   ⚠️ 首版取的是 FixedSingle 的 PreferredHeight（25px），比文字真实高度
//   （BorderStyle=None 的 18px）多 7px；多出的空白全落在文字下方 → 文字仍然偏上。
//   **最终改为先去掉边框再取 PreferredHeight（= Font.Height = 18px）**，
//   文本框高度才真正等于文字高度。
//   ⚠️ 外部 Control.Scale（UiLayout.FitDialog）仍会把文本框按比例缩放，
//   壳的尺寸由 `BaseTextBoxHeight/BaseHeight/BaseInset` 三个基准 + 当前缩放比
//   反推（见 SyncShellBounds），依然是幂等的，不会双重放大。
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
    /// 输入框外壳的**视觉高度下限**（px，96DPI 基准；V1.8.7 新增）。
    /// <para><b>为什么需要下限</b>：设计器里大量输入框只写了 25px（96DPI 下系统
    /// TextBox 的自然高度），而本工程按钮普遍 34~48px——两者并排时输入框像"一条细线"
    /// （用户实拍："输入框 height 太小了，软件里很多这种输入框都有这个问题"）。</para>
    /// <para>口径：壳高 = max(宿主设计高 × 缩放比, 本值, 字体自然高 + 16)。
    /// 32px 与工程里最小号按钮（35px）协调，且在设计器 25px 的框上只长高 7px，
    /// 四周净距足够（V2.18.55 已逐窗体普查确认不压邻居）。</para>
    /// <para><b>只加高壳、不动文本框</b>：文本框仍在壳内垂直居中，事件/数据绑定/
    /// 焦点/Tab 顺序/输入法全部原样——这是"套壳方案"不能破的红线。</para>
    /// </summary>
    public const int MinShellHeight = 32;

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

        // 【V1.8.7 关键修正：绝不处理"表格/列表内部编辑控件"】
        // DataGridView 的单元格编辑框、ListView/TreeView 的重命名框都是系统在
        // 单元格内临时生成的 TextBox（坐标 (2,2)、宽高由单元格决定）。它们不是宿主
        // 摆放的独立输入框——套壳会：
        //   ① 壳按"最小视觉壳高"加高到 34px，直接撑破单元格、盖住相邻行；
        //   ② 编辑结束后控件被系统回收，壳却留在父容器里变成一块幽灵色块。
        // 判据走父链（比"看坐标是不是 (2,2)"可靠，也不依赖具体控件类型名）。
        for (Control p = parent; p != null; p = p.Parent)
        {
            if (p is DataGridView || p is ListView || p is TreeView) return false;
        }

        // 太小 → 不套（裁不出胶囊，且会挤掉内容）。
        if (tb.Width < 20 || tb.Height < 16) return false;

        try
        {
            int index = parent.Controls.GetChildIndex(tb);
            var bounds = tb.Bounds;

            // 【V1.8.6 关键修正：自然高度必须取"BorderStyle=None 之后"的值】
            // V1.8.6 首版取的是 FixedSingle 的 PreferredHeight（10pt 雅黑 96DPI = 25px），
            // 但单行 TextBox 的文字**恒定顶部对齐**（实验坐实）：文本框比文字高多少，
            // 多出来的空白就全堆在文字下方。拿 25 当"文字高"时文本框仍比文字高 7px，
            // 放大到 1.25 倍后文字在胶囊里明显偏上（用户第二次实拍："dev 还是贴着上边"）。
            // 正解 = 先把边框去掉再读 PreferredHeight（None 时 = 字体自然高，实测 18px），
            // 让文本框高度 == 文字自然高度，文字在框内自然就满了、没有多余空白。
            // ⚠️ 本方法末尾原本还有一次 `tb.BorderStyle = BorderStyle.None`，
            //    V1.8.6 起已上提到这里（改两次不会出错，但容易让人误以为顺序无关）。
            tb.BorderStyle = BorderStyle.None;
            int naturalTextHeight = tb.PreferredHeight;
            if (naturalTextHeight < 1) naturalTextHeight = tb.Font.Height;

            // 【V1.8.7 关键修正：壳高下限——"输入框太矮"的根治】
            // 【现场实诉】用户截图：新建型号弹窗里输入框只有 23px 高，而旁边按钮 48px，
            //   比例 0.48，看起来像"一条细线"，与按钮完全不搭（"输入框 height 太小了，
            //   软件里很多这种输入框都有这个问题"）。
            // 【为什么旧版会这么矮】旧口径只做"垂直居中"，壳高**完全沿用宿主设计高**
            //   （`BaseHeight = bounds.Height`）。而设计器里这批框都是 25px（缩放 1.25 后
            //   31px），减去 1.25 倍下取整的误差后只剩 21~23px；只有登录框（34px）才好看。
            //   也就是说"矮"不是缩放算错，而是**设计器原始高度就偏矮**（25px 是 96DPI
            //   下系统 TextBox 的自然高，但和本工程的 34~48px 按钮放一起明显不协调）。
            // 【正解】给壳高一个**视觉下限**：至少 = 字体自然高 + 上下各 8px 呼吸空间，
            //   且不低于 32px（96DPI 基准）。低于下限时**只加高壳、不动文本框**，
            //   文本框仍在壳内垂直居中——事件/绑定/焦点/输入法全部不变（套壳方案的红线）。
            // 【为什么是 32】与工程里最小号按钮（35px 的【浏览】）和常见 34px 输入框对齐；
            //   32 在设计器 25px 的框上只"长高 7px"，四周留白够（实测各窗体净距 ≥8px，
            //   见 V2.18.55 的布局普查），不会压到邻居。
            // 【缩放怎么处理】下限按字体自然高推导（字体不随 Control.Scale 变），
            //   所以 1.25 倍缩放时下限仍是 32，壳高取 max(设计高×缩放, 32)——
            //   小屏 0.8 倍时壳也不会缩到 26 那种"细线"。
            int minShellHeight = Math.Max(MinShellHeight, naturalTextHeight + 12);

            // 只有"宿主把单行框明显加高"才启用垂直居中；否则完全走旧逻辑。
            // 阈值 +8（V1.8.6 起；首修版是 +4）：None 自然高 18，普通单行框 25px
            // 若用 +4 会被误判成"加高框"、被迫压成 18px 文字区（不求有功但求零回归）；
            // 25 < 18+8=26 → 保持旧几何，34 >= 26 → 登录框触发居中。
            // ⚠️ 多行框（Multiline=true，如开发者模式的日志区）必须排除——
            //    PreferredHeight 对多行框只返回"单行高度"，按它居中会把整块日志区
            //    压成一行高。多行框的文字本来就该从顶部开始排。
            // ⚠️ Dock=Fill 的框也必须排除——尺寸由容器布局决定，这里改高会被布局
            //    立刻改回去，壳再按"被拉高的文本框"反推缩放比 → 壳撑出面板。
            // 【V1.8.7】壳高被抬到下限时，文本框同样必须居中（否则文字贴顶、
            //    壳下方一大片空白——正是登录框当年踩过的坑）。
            int shellHeight = Math.Max(bounds.Height, minShellHeight);
            bool centerText = !tb.Multiline && tb.Dock != DockStyle.Fill
                              && shellHeight >= naturalTextHeight + 8;
            int textHeight = centerText ? naturalTextHeight : Math.Max(1, bounds.Height - 4);
            // 居中基准用**壳高**（不是文本框原高）：壳被抬高时文字要落在壳的中间。
            int textTop = centerText ? (shellHeight - textHeight) / 2 : 2;
            // 左右内缩按"壳高"（=最终壳高）取，保证文字避开胶囊两端圆弧。
            // 旧公式 `(tbH+4)/2+2` 里的 tbH 是缩放前的框高，等效于壳高/2+2；
            // 现在 tbH 可能已被缩成自然高，必须直接传壳高。
            int sideInset = ShellInsetFor(shellHeight);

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
                // 【V1.8.7】壳按"下限抬高的最终高度"垂直居中到文本框原矩形：
                // 壳比文本框高时上下各探出 (shellHeight-textHeight)/2，
                // 文本框仍落在壳的正中（与 SyncShellBounds 的 top 公式完全一致，
                // 避免首帧显示后又跳一下）。
                Location = new Point(bounds.X, bounds.Y + textTop - (shellHeight - textHeight) / 2),
                Size = new Size(bounds.Width, shellHeight),
                PillShape = shape,
                TargetTextBox = tb,
                FollowThemeBackColor = followThemeBack,
                BackColor = followThemeBack ? ResolveInputBg() : tb.BackColor,
                ForeColor = tb.ForeColor,
                // 【V1.8.6】壳几何基准：外部 Control.Scale 时用它们反推缩放比，
                // 保证"高胶囊不缩水、文本框居中"两条同时成立（详见 SyncShellBounds）。
                // 【V1.8.7】宽度才是可靠的缩放基准（单行框字高不应被放大）。
                BaseTextBoxWidth = Math.Max(1, bounds.Width - sideInset * 2),
                BaseTextBoxHeight = textHeight,
                BaseHeight = shellHeight,
                BaseInset = sideInset,
                // 居中模式：文本框高度恒 = 字高，不随 Control.Scale 放大
                // （否则框比字高、文字顶部对齐 → 看起来偏上）。
                CenterText = centerText,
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
            //    （V1.8.6：BorderStyle 已在本方法前半段改掉，见"自然高度"注释。）
            // 底色与壳同色；跟随档的初次赋值也在这里（之后换肤由壳的 Changed 回调同步）。
            tb.BackColor = followThemeBack ? ResolveInputBg() : shell.BackColor;
            // 【V1.8.1 关键修正：内缩量必须由**壳高**推导，不能读壳的高度】
            // 旧实现用 shell.Height / 2，而 shell.Height 在"外部 Control.Scale 期间"
            // 正处于中间态（可能已被放大、也可能还没），读它算出的内缩量一次一个样；
            // 更糟的是 tb.Resize 回调也在那一刻被触发，于是"壳被 Scale 放大一次"
            // + "回调又按放大后的坐标重写一次" = 双重放大。
            // 实测：报表窗 UiLayout.FitDialog 缩放 1.25 后，SN 输入框的壳从应在
            // (558,14,248,24) 跑成 (701,18,305,25)，把右边【查询】【导出 Excel】
            // 两个按钮整个盖住（浅色壳底 + 按钮蓝底，肉眼只见极淡轮廓）。
            // 新公式只用宿主设计矩形（bounds）+ 固定内缩量，**幂等**：同一 tb 尺寸
            // 永远算出同一个壳矩形，因此不论 Scale/Resize 以什么顺序触发多少次，
            // 最终都收敛到正确值。V1.8.6 起内缩量直接按壳高（bounds.Height）计算。
            // 【V1.8.6】文本框只占"字体自然高度"，在壳内垂直居中（见类头注释）；
            // 未加高的普通输入框仍是"上下各留 2px"的旧几何。
            tb.Location = new Point(bounds.X + sideInset, bounds.Y + textTop);
            tb.Size = new Size(Math.Max(1, bounds.Width - sideInset * 2), textHeight);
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
    /// 壳的左右内缩量（= 半个胶囊直径 + 端头留白），**只由壳高推导**。
    /// <para>【V1.8.6】V1.8.1 时调用方传的是"输入框高度"，因为那时壳高 = 输入框高 + 4；
    /// V1.8.6 起输入框可能已被缩成字体自然高度（垂直居中），壳高才是设计高度，
    /// 所以参数语义改为壳高（调用方传 <see cref="KxPillShell.BaseHeight"/> 或设计矩形高）。</para>
    /// <para>为什么不用壳自身实时高度：外部 <see cref="Control.Scale(SizeF)"/> 期间壳的
    /// 尺寸处于中间态，读它会算出漂移的内缩量（V1.8.1 报表窗按钮被壳盖住的事故）。</para>
    /// </summary>
    private static int ShellInsetFor(int shellHeight)
    {
        // 胶囊半径 = 壳高 / 2；再加 2px 端头留白（与 V1.8.1 的 (tbH+4)/2+2 结果一致）。
        return Math.Max(3, Math.Max(1, shellHeight) / 2 + 2);
    }

    /// <summary>
    /// 把壳矩形同步到"正好包住目标输入框、且保持宿主的胶囊设计高度"。**幂等**。
    /// <para>【V1.8.1 为什么要幂等】<see cref="Control.Scale(SizeF)"/> 会缩放整棵控件树，
    /// 期间 tb 的 Resize 会被多次触发（父容器先缩放、子控件后缩放），若回调不是幂等的，
    /// 每次触发都会把壳往错误方向再推一次（实测放大 1.25 倍时壳跑到 ×1.56 的位置）。</para>
    /// <para>【V1.8.7 缩放比改用宽度】单行 TextBox 是 AutoSize 的，高度恒等于字体自然高、
    /// **完全不随 <see cref="Control.Scale"/> 变化**（实测 1.25 倍下宽度 280→350、高度始终 20）。
    /// 旧实现用 <c>tb.Height / BaseTextBoxHeight</c> 当缩放比恒等于 1，壳永远停在设计高
    /// 23px —— 这就是"输入框比按钮矮一半"的根因。改用宽度比：
    /// <c>s = tb.Width / BaseTextBoxWidth</c>，宽度随缩放等比变化，结果准确。</para>
    /// <para>【V1.8.6 垂直居中怎么保持】壳几何不再直接由"tb 高 + 4"推（tb 已被缩成
    /// 文字自然高，那样会把设计师要的 34px 胶囊压成 29px）。改为用套壳时的三个基准
    /// 反推缩放比 <c>s</c>：壳高 = BaseHeight × s、内缩 = BaseInset × s；再把壳相对于
    /// 文本框上下居中。未缩放时 s=1，结果与套壳时的设计矩形完全一致。</para>
    /// <para>⚠️ V1.8.6 起 <c>BaseTextBoxHeight</c> = 文字真实自然高（18px，BorderStyle=None
    /// 的 PreferredHeight），不再是 FixedSingle 的 25px——两者混用会让文字在框内偏上。</para>
    /// </summary>
    private static void SyncShellBounds(KxPillShell shell, TextBox tb)
    {
        if (shell == null || shell.IsDisposed || tb == null || tb.IsDisposed) return;

        // 外部缩放比：**优先用宽度**（单行框高度不随 Scale 变，见上方注释），
        // 宽度基准缺失时退回高度。钳在 0.2~5 之间，防宿主把尺寸改成 0/极小值时算出荒谬结果。
        float scale = 1f;
        if (shell.BaseTextBoxWidth > 0 && tb.Width > 0)
            scale = (float)tb.Width / shell.BaseTextBoxWidth;
        else if (shell.BaseTextBoxHeight > 0 && tb.Height > 0)
            scale = (float)tb.Height / shell.BaseTextBoxHeight;
        scale = Math.Max(0.2f, Math.Min(5f, scale));

        int inset = (int)Math.Round(shell.BaseInset * scale);
        int height = (int)Math.Round(shell.BaseHeight * scale);
        // 兜底：壳必须完整包住文本框（否则上下描边会切字），且不低于视觉下限
        // （V1.8.7：小屏 0.8 倍时也不允许缩成"细线"）。
        int minHeight = Math.Max(MinShellHeight, tb.Font.Height + 12);
        if (height < minHeight) height = minHeight;

        // 【V1.8.7 关键：文本框高度钉死在"字体自然高"，且保持中心不动】
        // 【为什么】单行 TextBox 的文字恒定**顶部对齐**（实验坐实）：框比字高多少，
        //   多出来的空白就全堆在文字下方 → 看起来"文字偏上"（登录框用户两次实拍）。
        //   而 Control.Scale(1.25) 会把框高从 18 放大到 22（凭空多 4px 空白），
        //   叠加壳被放大到 42，文字在胶囊里就明显贴上边。
        // 【做法】居中模式下把框高改回字高；改高度会让框的**中心**上移
        //   （Top 不变、Bottom 收缩），所以同时把 Top 补回 (旧高-新高)/2，
        //   保证文字视觉中心纹丝不动。幂等：第二次调用时旧高==新高、增量 0。
        if (shell.CenterText && shell.BaseTextBoxHeight > 0)
        {
            int textH = shell.BaseTextBoxHeight;
            if (tb.Height > textH)
            {
                tb.Top += (tb.Height - textH) / 2;   // 先保持中心，再收高度
                tb.Height = textH;
            }
            else if (tb.Height < textH)
            {
                tb.Top -= (textH - tb.Height) / 2;
                tb.Height = textH;
            }
        }

        if (height < tb.Height + 2) height = tb.Height + 2;
        int width = tb.Width + inset * 2;
        int left = tb.Left - inset;
        int top = tb.Top - (height - tb.Height) / 2;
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
    /// 宿主挪动过目标输入框后，**手动**把它的胶囊外壳同步到新位置（V1.8.8 新增）。
    /// <para>【为什么需要】壳的几何平时只在 <see cref="TextBox.Resize"/> 时自动同步
    /// （见 ApplyShell 里挂的回调）——那只覆盖"尺寸变了"，**不覆盖"位置变了"**。
    /// 宿主若在布局阶段重新摆放输入框（例如报表窗 V2.18.58 把筛选条整行改成
    /// 按实际高度垂直居中 + 按右缘串联），TextBox 动了、壳却留在原处，
    /// 视觉上就是"胶囊和文字错位"。</para>
    /// <para>【语义】等价于内部 <c>SyncShellBounds</c>：以文本框当前矩形为基准，
    /// 把壳重算成"包住文本框、且与文本框同心"。**幂等**，重复调用无副作用。</para>
    /// <para>【为什么让库出这个口子而不是宿主自己算】壳的宽高涉及缩放比反推、
    /// 内缩量、视觉下限等一整套规则（见 <c>SyncShellBounds</c> 注释），
    /// 宿主自己算必然与库漂移；这里只暴露"重新同步一次"这一个动作。</para>
    /// </summary>
    /// <param name="tb">已被套壳的 TextBox；未套壳或已释放时安全返回 false。</param>
    /// <returns>true=找到壳并已同步；false=该 TextBox 没有壳。</returns>
    public static bool SyncShellFor(TextBox tb)
    {
        if (tb == null || tb.IsDisposed) return false;
        try
        {
            var shell = FindShell(tb);
            if (shell == null) return false;
            SyncShellBounds(shell, tb);
            return true;
        }
        catch
        {
            return false;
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
    /// 壳是否处于"文本框只占字高、在壳内垂直居中"模式（V1.8.7）。
    /// <para>该模式下文本框高度必须**恒等于字体自然高**（<see cref="BaseTextBoxHeight"/>），
    /// 不能随 <see cref="Control.Scale"/> 放大——否则框比字高，而单行 TextBox 文字
    /// 恒定顶部对齐，多出来的空白全堆在文字下方，表现为"文字偏上"。</para>
    /// </summary>
    internal bool CenterText { get; set; }

    /// <summary>
    /// 套壳后文本框的宽度（V1.8.7）。
    /// <para><b>为什么缩放比必须用宽度、不能用高度</b>：单行 <see cref="TextBox"/> 的文字
    /// 高度恒定，正常应保持字高不变；而 <see cref="Control.Scale(SizeF)"/> 会**把框高
    /// 也乘上缩放比**（实测 18 → 22），所以"高度"既不是稳定基准、也不该被放大。
    /// 宽度则会随缩放等比变化，用它反推缩放比才准确。</para>
    /// </summary>
    internal int BaseTextBoxWidth { get; set; }

    /// <summary>
    /// 套壳后文本框的高度（= 字体自然高度；V1.8.6）。
    /// <para>仅作兜底：宽度基准缺失（老对象/异常）时退回用它推算缩放比。
    /// 注意单行框高度**不随缩放变化**（见 <see cref="BaseTextBoxWidth"/>）。</para>
    /// </summary>
    internal int BaseTextBoxHeight { get; set; }

    /// <summary>套壳时宿主设计矩形的壳高（V1.8.6）：壳高 = BaseHeight × 缩放比。</summary>
    internal int BaseHeight { get; set; }

    /// <summary>套壳时按壳高算出的左右内缩量（V1.8.6）：内缩 = BaseInset × 缩放比。</summary>
    internal int BaseInset { get; set; }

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
