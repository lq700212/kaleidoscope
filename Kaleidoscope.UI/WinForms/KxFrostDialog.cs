// =========================================================================
// KxFrostDialog：给"已有普通 Form"套毛玻璃遮罩的静态助手（V1.8.0 新增；
//                 V1.10.3 起遮罩默认只覆盖本应用区域，不再全屏置顶；
//                 V1.10.4 起弹窗不进任务栏 + 遮罩挂宿主 Owner，切回应用弹窗回前台）
//
// 【干什么】
//   一个调用把任何既有弹窗（设计器画的 FixedDialog、带标题栏的普通 Form、
//   自己设了 Bounds 的全屏窗体……）变成"背景毛玻璃、弹窗浮在上面"的效果，
//   **弹窗本身一行代码都不用改**（继承关系/边框/尺寸/控件/事件全部原样）：
//
//     // 改前
//     using (var dlg = new SettingsForm(cfg)) dlg.ShowDialog(this);
//
//     // 改后（只改这一行）
//     using (var dlg = new SettingsForm(cfg)) KxFrostDialog.ShowDialog(dlg, this);
//
//   ┌─────────────────────────────────────────────────────────────┐
//   │ 遮罩窗（KxFrostForm 子类）：覆盖 owner 窗口∪弹窗 的毛玻璃   │
//   │   ┌───────────────────────────────────────────────────┐     │
//   │   │  原弹窗（作为遮罩窗的 owned window，Z 序恒在其上） │     │
//   │   │  StartPosition=CenterParent → 相对遮罩 = owner 居中 │     │
//   │   └───────────────────────────────────────────────────┘     │
//   └─────────────────────────────────────────────────────────────┘
//
// 【与 KxFrostForm 的分工（别写重）】
//   ① 新弹窗从零写 → 继承 KxFrostForm，内容自绘（如 PointWheelForm）；
//   ② 存量弹窗不想动继承 → 用本类包一层（本项目所有既有弹窗走这条）。
//
// 【为什么不用"给弹窗自己设 TransparencyKey / 分层窗口"】
//   弹窗有自己的控件树和边框，改成全屏会把布局全打乱；垫一个独立的
//   owner 窗口是侵入最小的做法——Win32 owned window 的 Z 序永远在 owner
//   之上，所以遮罩不会盖住弹窗。
//
// 【实现时序（改这块先读）】
//   ① 解析目标屏幕：优先 owner 所在屏，否则鼠标所在屏（多屏各糊各屏）；
//   ② 算覆盖区域（V1.10.3）：owner 窗口矩形 ∪ 弹窗最终矩形，夹进屏幕；
//      **算不出 owner 矩形时才退回全屏 + TopMost 的老行为**——
//      全屏 TopMost 会挡住任务栏/其它应用，微信截图等外部工具拿不到焦点；
//   ③ new 遮罩窗（KxFrostForm 子类）→ **先挂 Owner=宿主 Form、再 Show()** →
//      **立即 PrepareBackdrop()**：
//      此时弹窗还没显示，截到的是弹出前的干净界面 → 模糊（等下一次消息泵
//      OnShown 再淡入）；
//      **V1.10.4：弹窗与遮罩都 ShowInTaskbar=false，遮罩 Owner=宿主 Form**——
//      任务栏只留主窗一个图标；Win32 owned window 语义保证"主窗被激活时，
//      owned 的遮罩与遮罩上的模态弹窗自动回到其上方"，即用户从其它应用切回
//      本软件时弹窗仍在最前面（不靠 TopMost，TopMost 会压住任务栏/截图工具）；
//   ④ dialog.ShowDialog(overlay)：CenterParent 相对遮罩 = owner 居中；
//      **不再给 dialog 设 TopMost**（owned window 天然在遮罩上，置顶会挡住别人）；
//   ⑤ 订阅 dialog.Resize：**弹窗最小化时把遮罩移到屏幕外，恢复时移回**——
//      遮罩虽然只盖本应用，但弹窗收进任务栏后遮罩仍留在原地；移场才能让用户
//      操作桌面（详见 SyncOverlayBounds 注释）；
//      **V1.8.1 起同一处还要暂停/恢复背景刷新**（遮罩在屏幕外时不必截屏，
//      恢复时立即补一帧——这正是"最小化去关网页、切回来还是旧背景"的修复点；
//      V1.8.2 默认按需模式下，这一帧就是背景"跟上变化"的唯一来源）；
//   ⑥ 订阅 dialog.Shown：把弹窗句柄注册给遮罩，补帧截图时**连同弹窗一起
//      排除出捕获**（只排除遮罩不够，弹窗也会被截进背景、每帧糊自己一层）；
//   ⑦ 弹窗关闭 → finally 退订 Resize/Shown → 关遮罩。

//
// 【红线】
//   ① 不要给已经是全屏毛玻璃的弹窗（继承 KxFrostForm 的，如 PointWheelForm）
//      再套本类——会叠两层遮罩、两层截图；
//   ② 不要用本类包系统对话框（OpenFileDialog/FolderBrowserDialog 等）——
//      它们不是 Form，且有自己的模态循环；
//   ③ 首帧截图必须在显示弹窗之前完成（本类在 Show() 后主动调 PrepareBackdrop）：
//      WinForms 的 Shown 在 Show() 返回后才触发，等 OnShown 再截会把弹窗自己
//      糊进背景（白色边缘扩散成一圈光晕，看起来像阴影）。
//      **注意这与 V1.8.1/V1.8.2 的补帧机制不矛盾**：首帧仍要"干净地截一次"（此时
//      弹窗还没显示），后续补帧靠"捕获排除"保证不糊自己——两套机制并存，缺一不可；
//   ④ **不要用 overlay.Hide() 响应最小化**：遮罩是弹窗的 owner，Win32 规则
//      "owner 隐藏会连带隐藏 owned windows"——弹窗会从任务栏一起消失，用户
//      无法恢复；必须用本类的"移出屏幕"方案（见 SyncOverlayBounds）；
//   ⑤ 遮罩窗与背景图由本类释放，调用方只管 dialog（原 using 写法不变）。
//
// 【线程】UI 线程调用；内部截屏是 GDI 同步拷贝，不涉及 IO。
// =========================================================================

using System;
using System.Drawing;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 给既有 <see cref="Form"/> 弹窗套"全屏毛玻璃背景遮罩"的静态助手（V1.8.0）。
/// <para>用法：把 <c>dlg.ShowDialog(owner)</c> 换成
/// <c>KxFrostDialog.ShowDialog(dlg, owner)</c>，其余代码不变。</para>
/// </summary>
public static class KxFrostDialog
{
    /// <summary>
    /// 全局默认毛玻璃参数（null = 按库主题 <see cref="KxThemeTokens.IsDark"/> 自动选）。
    /// <para>宿主有自己的主题系统时，在主题初始化/切换处设置本属性，例如
    /// <c>KxFrostDialog.DefaultOptions = KxFrostOptions.ForTheme(AppTheme.IsDark);</c>——
    /// 这样所有调用点都不用逐个传参。</para>
    /// </summary>
    public static KxFrostOptions? DefaultOptions { get; set; }

    /// <summary>
    /// 是否启用"全屏毛玻璃遮罩"（默认 <b>true</b>；V1.8.7 新增）。
    /// <para><b>关掉后的行为</b>：<see cref="ShowDialog(Form, IWin32Window?)"/> 不再创建
    /// 全屏遮罩窗，直接退回普通的 <c>dialog.ShowDialog(owner)</c>——弹窗照常模态显示、
    /// 尺寸/位置/事件全部不变，只是**没有整屏模糊背景与淡入动画**。</para>
    /// <para><b>为什么需要这个开关</b>（IrisVision V2.18.55 用户要求"去掉所有弹窗的全屏
    /// 模糊背景遮挡"）：全屏遮罩会盖住整个桌面（连任务栏一起），在工控现场有三个副作用——
    /// ① 操作员看不见背后的产线界面，想对照时得先关弹窗；
    /// ② 每开一次弹窗要截整屏 + 模糊（~100ms），老机器上有可感知延迟；
    /// ③ 远程桌面/截图工具下容易出现"背景不刷新、糊成一片"的观感问题。</para>
    /// <para><b>用法</b>：在程序启动处（如 <c>Program.Main</c> 或主窗体构造）设
    /// <c>KxFrostDialog.FrostOverlayEnabled = false;</c> 即可全站关闭，
    /// 各调用点仍然写 <c>KxFrostDialog.ShowDialog(...)</c>，无需逐处改代码。</para>
    /// <para>⚠️ 与 <see cref="KxFrostForm.FrostEnabled"/> 的区别：那个是"遮罩窗自己
    /// 还要不要画模糊图"（关了仍是全屏纯色遮罩）；本属性是"**要不要遮罩这层窗**"
    /// （关了连遮罩都不创建）。</para>
    /// </summary>
    public static bool FrostOverlayEnabled { get; set; } = true;

    /// <summary>
    /// 以全屏毛玻璃为背景显示模态弹窗。
    /// </summary>
    /// <param name="dialog">要显示的弹窗（保持原样，不改继承/边框/尺寸）。</param>
    /// <param name="owner">
    /// 可选 owner：只用于确定"糊哪块屏幕"（多显示器时跟随 owner 所在屏）；
    /// 传 null 则用鼠标所在屏。弹窗的模态 owner 始终是内部遮罩窗。
    /// </param>
    /// <returns>弹窗的 <see cref="Form.DialogResult"/>。</returns>
    public static DialogResult ShowDialog(Form dialog, IWin32Window? owner = null)
    {
        return ShowDialog(dialog, DefaultOptions, owner);
    }

    /// <summary>
    /// 以全屏毛玻璃为背景显示模态弹窗（可显式指定毛玻璃参数）。
    /// </summary>
    /// <param name="dialog">要显示的弹窗。</param>
    /// <param name="options">毛玻璃参数；null = <see cref="DefaultOptions"/>。</param>
    /// <param name="owner">可选 owner，仅用于定位屏幕。</param>
    public static DialogResult ShowDialog(Form dialog, KxFrostOptions? options, IWin32Window? owner = null)
    {
        if (dialog == null)
        {
            throw new ArgumentNullException(nameof(dialog));
        }

        // 已经显示的窗体不能再 ShowDialog（会抛 InvalidOperationException），
        // 这里提前给出可读的提示，方便调用方定位误用。
        if (dialog.Visible)
        {
            throw new InvalidOperationException(
                "KxFrostDialog.ShowDialog 要求弹窗尚未显示：请先构造，再直接调用本方法。");
        }

        // 【V1.8.7 开关】宿主明确关掉全屏遮罩时，直接走原生 ShowDialog：
        // 不创建遮罩窗、不截屏、不淡入，弹窗照常模态显示（尺寸/事件零变化）。
        // 为什么要在这里早退：遮罩的一切副作用（截屏/盖住桌面/延迟）都源于
        // "创建了那层全屏窗"，不创建就没有任何副作用。
        // V1.10.4：没有遮罩也要守住"弹窗不进任务栏"口径（任务栏只留主窗）。
        if (!FrostOverlayEnabled)
        {
            dialog.ShowInTaskbar = KxDialogWindowPolicy.DialogShowsInTaskbar;
            return dialog.ShowDialog(owner);
        }

        // 【V1.10.5：覆盖范围按"整个应用"算，不按"上一级弹窗"算】
        // 多级弹窗（主窗 → 设置窗 → 图片存储结构窗）里，二级弹窗的 owner 是一级弹窗，
        // 只按它算覆盖矩形会得到"中间一块模糊、四周清晰"（IrisVision V2.18.73 用户实拍）。
        // 这里沿 Owner 链上溯到最外层主窗体，遮罩覆盖整个应用窗口；
        // 链异常时 ResolveHostForm 会退回直接宿主，保持 V1.10.4 及以前的行为。
        Form? hostForm = ResolveHostForm(owner);
        IWin32Window? coverSource = (IWin32Window?)hostForm ?? owner;

        Screen screen = ResolveScreen(coverSource);
        Rectangle screenBounds = screen.Bounds;

        // 【V1.10.3：只覆盖本应用区域，不再全屏】全屏 TopMost 遮罩会压住任务栏和
        // 其它应用（用户点不出去、微信截图拿不到焦点）。这里按宿主窗口矩形 +
        // 弹窗居中后的并集算出"真正需要模糊的区域"；算不出来（owner 不是 Form/Control）
        // 才退回全屏 + 置顶的旧行为。
        Rectangle coverBounds = ResolveCoverBounds(coverSource, dialog, screenBounds);
        bool fullScreenFallback = coverBounds.IsEmpty;
        if (fullScreenFallback)
        {
            coverBounds = screenBounds;
        }

        // 【V1.10.4：任务栏与 Owner 口径（与 WPF 侧共用 Shared/KxDialogWindowPolicy）】
        // ① 弹窗不占任务栏：任务栏只留主窗一个图标。弹窗进任务栏会抢焦点位，
        //    用户从其它应用切回来看到一串同名图标，点哪个都可能只露出半个界面。
        //    （遮罩 KxFrostForm 构造里本来就 ShowInTaskbar=false，这里补弹窗自身。）
        // ② 遮罩挂到宿主 Form 名下：Win32 owned window 语义——主窗被激活（点任务栏
        //    图标/Alt+Tab）时，owned 的遮罩自动回到主窗上方，遮罩上的模态弹窗又恒在
        //    遮罩上方，于是"切回本软件，弹窗仍在最前面"。**不靠 TopMost**：TopMost
        //    会压住任务栏和其它应用，微信截图等工具拿不到焦点（用户实测反馈过）。
        //    owner 传 Control 时向上找它所属的 Form；找不到就保持无 owner（旧行为）。
        dialog.ShowInTaskbar = KxDialogWindowPolicy.DialogShowsInTaskbar;

        // 遮罩窗继承 KxFrostForm：截图/模糊/淡入/释放全部复用基类，
        // 本类只负责"把它垫在弹窗下面"。
        using (var overlay = new FrostOverlay(coverBounds, fullScreenFallback, options ?? DefaultOptions))
        {
            // Owner 必须在 Show() 之前设（显示后再改 owner 会走重设路径、闪一下）。
            // 句柄未建/已释放的宿主一律跳过，绝不把遮罩挂到半死的窗口上。
            // V1.10.5 起 hostForm 是"上溯后的最外层主窗"（见方法开头），
            // 这样多级弹窗的遮罩也统一归主窗名下。
            if (hostForm != null && !hostForm.IsDisposed && hostForm.IsHandleCreated)
            {
                overlay.Owner = hostForm;
            }

            overlay.Show();

            // 【必须在弹窗显示前截图】WinForms 的 Shown 事件在 Show() 返回后才触发
            // （实测：Show() 返回时尚未触发，下一次消息泵才触发）。若等基类 OnShown
            // 再截图，此时弹窗已经显示在屏幕上，白色边缘会被模糊扩散成一圈亮色
            // 光晕（看起来像阴影）。这里主动先截，截到的是弹窗出现前的干净界面；
            // 基类 OnShown 里的同名调用是幂等空操作，不会二次截图。
            overlay.PrepareBackdrop();

            // 【最小化跟随】报表窗口这类自带最小化按钮的弹窗，点最小化后必须让
            // 遮罩一起离场，否则全屏遮罩会糊住桌面和任务栏、界面被锁死。
            // 订阅 Resize（最小化/恢复都会触发），具体逻辑见 SyncOverlayBounds。
            EventHandler onDialogResize = (s, e) => SyncOverlayBounds(overlay, dialog, coverBounds);
            dialog.Resize += onDialogResize;

            // 【补帧时排除弹窗自己（V1.8.1 引入，V1.8.2 按需模式下同样必守）】
            // 遮罩补帧会重截背景；只排除遮罩不够——弹窗（独立 Form）也会被截进去，
            // 每次把它自己再糊一层，几帧后弹窗轮廓会变成越来越重的白雾。
            // 用 Shown 注册：此时句柄必然已建；补帧最早也要等 Opacity=1（~120ms 后），
            // 时间上绰绰有余。
            EventHandler onDialogShown = (s, e) =>
            {
                try { overlay.RegisterExcludedWindow(dialog.Handle); } catch { }
            };
            dialog.Shown += onDialogShown;

            try
            {
                // 【V1.10.3 不再给弹窗置顶】遮罩已经是非 TopMost，owned window 天然
                // 在其上；再设 TopMost 会让弹窗本身压住其它应用/截图工具（本次要修的
                // 问题）。ShowDialog 自己会激活弹窗，无需额外 BringToFront。
                return dialog.ShowDialog(overlay);
            }
            finally
            {
                // 先退订：弹窗关闭过程还会触发 Resize，此时不能再动遮罩。
                dialog.Resize -= onDialogResize;
                dialog.Shown -= onDialogShown;

                // 关闭遮罩（触发 OnFormClosed 停定时器；backdrop 由 using 的
                // Dispose 释放）。overlay 从未显示时 Close 也是安全的。
                try { overlay.Close(); } catch { }
            }
        }
    }

    /// <summary>
    /// 解析"遮罩该覆盖哪个窗口"的宿主窗体（V1.10.5）。
    /// <para>第一步与 V1.10.4 相同：Form 直接用、普通控件向上找所属窗体；
    /// 第二步新增——沿 Owner 链上溯到最外层主窗体（<see cref="KxFrostForm.ResolveRootForm"/>），
    /// 让多级弹窗的遮罩覆盖整个应用窗口，而不是只糊住上一级弹窗那一块。</para>
    /// <para>返回 null 表示拿不到任何窗体（调用方退回全屏旧行为）；链末端的遮罩窗
    /// 会被识别为"不可信"，此时退回直接宿主，保持旧版本行为，绝不拿遮罩坐标算覆盖区域。</para>
    /// </summary>
    private static Form? ResolveHostForm(IWin32Window? owner)
    {
        Form? direct = owner as Form ?? (owner as Control)?.FindForm();
        if (direct == null)
        {
            return null;
        }

        return KxFrostForm.ResolveRootForm(direct) ?? direct;
    }

    /// <summary>
    /// 计算遮罩需要覆盖的屏幕矩形（V1.10.3 引入；V1.10.4 起几何公式下沉到
    /// <see cref="KxDialogWindowPolicy.ResolveCoverBounds"/>，本方法保留为 WinForms
    /// 适配层 + 回归探针的反射锚点）。
    /// <para>规则：先按弹窗的 <see cref="Form.StartPosition"/> 求它最终会占的矩形
    /// （Manual 用设定值 / CenterScreen 屏幕居中 / 其它按 owner 居中），再与 owner
    /// 窗口矩形取并集，最后夹进 owner 所在屏幕。</para>
    /// <para>返回 <see cref="Rectangle.Empty"/> 表示"无法确定 owner 矩形"，
    /// 调用方应退回全屏遮罩（老行为），绝不抛异常。</para>
    /// </summary>
    internal static Rectangle ResolveCoverBounds(IWin32Window? owner, Form dialog, Rectangle screenBounds)
    {
        if (owner == null || dialog == null)
        {
            return Rectangle.Empty;
        }

        Rectangle ownerRect;
        if (owner is Form ownerForm)
        {
            ownerRect = ownerForm.Bounds;
        }
        else if (owner is Control control)
        {
            // 普通控件：覆盖它的可视矩形（不是整个父窗体）。
            ownerRect = control.RectangleToScreen(control.ClientRectangle);
        }
        else
        {
            return Rectangle.Empty;
        }

        if (ownerRect.Width <= 0 || ownerRect.Height <= 0)
        {
            return Rectangle.Empty;
        }

        // 定位语义 → 共享层枚举（Manual/CenterScreen/CenterParent；WinForms 的
        // WindowsDefaultLocation/WindowsDefaultBounds 归 Default=按 owner 居中）。
        KxDialogStartPosition startPosition;
        switch (dialog.StartPosition)
        {
            case FormStartPosition.Manual:
                startPosition = KxDialogStartPosition.Manual;
                break;
            case FormStartPosition.CenterScreen:
                startPosition = KxDialogStartPosition.CenterScreen;
                break;
            case FormStartPosition.CenterParent:
                startPosition = KxDialogStartPosition.CenterOwner;
                break;
            default:
                startPosition = KxDialogStartPosition.Default;
                break;
        }

        KxRect ownerKx = ToKxRect(ownerRect);
        KxRect screenKx = ToKxRect(screenBounds);
        KxRect dialogKx = KxDialogWindowPolicy.ResolveDialogBounds(
            dialog.Width, dialog.Height,
            dialog.Location.X, dialog.Location.Y,
            startPosition,
            ownerKx,
            screenKx);

        KxRect cover = KxDialogWindowPolicy.ResolveCoverBounds(ownerKx, dialogKx, screenKx);
        return ToRectangle(cover);
    }

    /// <summary>
    /// WinForms 矩形 → 共享层矩形（V1.10.4）。
    /// <para>共享层不引 System.Drawing（WPF net8 目标不引 System.Drawing.Common），
    /// 两栈各写一行转换是刻意的边界，不是重复逻辑。</para>
    /// </summary>
    private static KxRect ToKxRect(Rectangle rect)
        => new KxRect(rect.X, rect.Y, rect.Width, rect.Height);

    /// <summary>共享层矩形 → WinForms 矩形（V1.10.4）。</summary>
    private static Rectangle ToRectangle(KxRect rect)
        => new Rectangle(rect.X, rect.Y, rect.Width, rect.Height);

    /// <summary>
    /// 让遮罩跟随弹窗的"最小化 / 恢复"状态（本类内部订阅 dialog.Resize，
    /// 也供回归探针直测）。
    /// <para>【为什么最小化时必须让遮罩离场】遮罩是覆盖整屏的 TopMost 窗口，
    /// 弹窗收进任务栏后它仍盖住桌面和任务栏——用户看不到界面、点不到任务栏图标，
    /// 只能 Alt+Tab 盲切，等于把整个系统锁死（IrisVision V2.18.41 现场目检发现）。</para>
    /// <para>【为什么是"移出屏幕"而不是 <see cref="Control.Hide"/>】遮罩是弹窗的
    /// owner，Win32 规则"owner 隐藏会连带隐藏 owned windows"——直接 Hide 遮罩会把
    /// 弹窗一起隐藏，弹窗从任务栏消失、用户再也恢复不出来（实测坐实）。移到屏幕外
    /// 既立即让出桌面，又不改变 owner / z-order / 模态关系；弹窗恢复时移回原位即可。</para>
    /// </summary>
    /// <param name="overlay">毛玻璃遮罩窗（<see cref="KxFrostForm"/> 子类）。</param>
    /// <param name="dialog">正在显示的弹窗。</param>
    /// <param name="coverBounds">遮罩正常状态下的覆盖矩形（V1.10.3 起不再是整块屏幕）。</param>
    internal static void SyncOverlayBounds(Form overlay, Form dialog, Rectangle coverBounds)
    {
        // 关闭/释放竞态：弹窗关闭过程中还会触发 Resize，此时遮罩可能已 Dispose。
        if (overlay == null || overlay.IsDisposed || dialog == null || dialog.IsDisposed)
        {
            return;
        }

        // 最小化 → 挪到屏幕外；其它状态（Normal/Maximized）→ 回覆盖区域。
        // 注意 ReportForm 的"最大化"是自绘 Bounds 模拟的（WindowState 仍是 Normal），
        // 这里只认 Minimized，不会误判。V1.10.4 起公式在共享层
        // KxDialogWindowPolicy.ResolveOverlayBounds（WPF 侧同源）。
        bool minimized = dialog.WindowState == FormWindowState.Minimized;
        Rectangle target = ToRectangle(
            KxDialogWindowPolicy.ResolveOverlayBounds(ToKxRect(coverBounds), minimized));

        // 幂等：位置没变就不赋值（重复赋同一 Bounds 会让窗口无谓重绘/闪烁）。
        if (overlay.Bounds != target)
        {
            overlay.Bounds = target;
        }

        // 【背景刷新跟随最小化（V1.8.1 引入；V1.8.2 默认按需模式下更重要）】
        // 遮罩移屏幕外后没人看得见，继续截屏纯属浪费 CPU；而最小化期间用户正是在
        // 操作背景（关网页/切窗口），恢复时必须立刻重算一帧，否则用户第一眼看到的
        // 还是旧背景（本次实诉的场景）。**这是默认按需模式下背景跟变的唯一入口。**
        if (overlay is KxFrostForm frost)
        {
            if (minimized)
            {
                frost.SuspendLiveRefresh();
            }
            else
            {
                frost.ResumeLiveRefresh();
            }
        }
    }

    /// <summary>
    /// 解析要覆盖的屏幕：owner 有句柄时跟随 owner，否则跟随鼠标。
    /// <para>owner 句柄创建失败/已释放时退回鼠标屏幕，绝不抛异常。</para>
    /// </summary>
    private static Screen ResolveScreen(IWin32Window? owner)
    {
        try
        {
            if (owner != null && owner.Handle != IntPtr.Zero)
            {
                return Screen.FromHandle(owner.Handle);
            }
        }
        catch
        {
            // owner 句柄不可用（已 Dispose/跨进程）→ 退回鼠标屏幕。
        }
        return Screen.FromPoint(Cursor.Position);
    }

    /// <summary>
    /// 内部遮罩窗：只是一个"毛玻璃背景"的空窗体。
    /// <para>所有绘制/截图/淡入逻辑都在 <see cref="KxFrostForm"/>，这里只把
    /// Bounds 固定到调用方算好的覆盖区域、把调用方传入的参数转给基类。</para>
    /// </summary>
    private sealed class FrostOverlay : KxFrostForm
    {
        private readonly KxFrostOptions? _options;

        /// <param name="coverBounds">要覆盖的屏幕矩形（V1.10.3 起 = owner 区域∪弹窗）。</param>
        /// <param name="topMost">
        /// 是否置顶：只有"算不出 owner 矩形、退回全屏"时才为 true（老行为），
        /// 正常覆盖本应用区域时必须 false，否则仍会挡住任务栏/截图工具。
        /// </param>
        /// <param name="options">毛玻璃参数（null = 基类默认）。</param>
        public FrostOverlay(Rectangle coverBounds, bool topMost, KxFrostOptions? options)
        {
            _options = options;

            // 基类构造默认取"鼠标所在屏 + TopMost=true"，这里覆盖成调用方算好的区域。
            Bounds = coverBounds;
            TopMost = topMost;
        }

        /// <summary>调用方显式传参优先，否则走基类默认（库主题）。</summary>
        protected override KxFrostOptions FrostOptions =>
            _options ?? base.FrostOptions;
    }
}
