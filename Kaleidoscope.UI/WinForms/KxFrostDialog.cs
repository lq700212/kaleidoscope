// =========================================================================
// KxFrostDialog：给"已有普通 Form"套全屏毛玻璃遮罩的静态助手（V1.8.0 新增）
//
// 【干什么】
//   一个调用把任何既有弹窗（设计器画的 FixedDialog、带标题栏的普通 Form、
//   自己设了 Bounds 的全屏窗体……）变成"背景整屏毛玻璃、弹窗浮在上面"的效果，
//   **弹窗本身一行代码都不用改**（继承关系/边框/尺寸/控件/事件全部原样）：
//
//     // 改前
//     using (var dlg = new SettingsForm(cfg)) dlg.ShowDialog(this);
//
//     // 改后（只改这一行）
//     using (var dlg = new SettingsForm(cfg)) KxFrostDialog.ShowDialog(dlg, this);
//
//   ┌─────────────────────────────────────────────────────────────┐
//   │ 全屏遮罩窗（KxFrostForm 子类）：整屏毛玻璃 + 淡入           │
//   │   ┌───────────────────────────────────────────────────┐     │
//   │   │  原弹窗（作为遮罩窗的 owned window，Z 序恒在其上） │     │
//   │   │  StartPosition=CenterParent → 相对全屏遮罩 = 屏幕居中 │   │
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
//   ② new 遮罩窗（KxFrostForm 子类）→ Show() → **立即 PrepareBackdrop()**：
//      此时弹窗还没显示，截到的是弹出前的干净界面 → 模糊（等下一次消息泵
//      OnShown 再淡入）；
//   ③ dialog.TopMost = true（遮罩是 TopMost，显式置顶最稳）→
//      dialog.ShowDialog(overlay)：CenterParent 相对全屏遮罩 = 屏幕居中；
//   ④ 订阅 dialog.Resize：**弹窗最小化时把遮罩移到屏幕外，恢复时移回**——
//      遮罩是全屏 TopMost，弹窗收进任务栏后遮罩仍盖住整个桌面（连任务栏一起
//      糊住，用户点不到任何东西），必须跟随离场（详见 SyncOverlayBounds 注释）；
//      **V1.8.1 起同一处还要暂停/恢复背景刷新**（遮罩在屏幕外时不必截屏，
//      恢复时立即补一帧——这正是"最小化去关网页、切回来还是旧背景"的修复点；
//      V1.8.2 默认按需模式下，这一帧就是背景"跟上变化"的唯一来源）；
//   ⑤ 订阅 dialog.Shown：把弹窗句柄注册给遮罩，补帧截图时**连同弹窗一起
//      排除出捕获**（只排除遮罩不够，弹窗也会被截进背景、每帧糊自己一层）；
//   ⑥ 弹窗关闭 → finally 退订 Resize/Shown → 恢复 dialog.TopMost → 关遮罩。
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
        if (!FrostOverlayEnabled)
        {
            return dialog.ShowDialog(owner);
        }

        Screen screen = ResolveScreen(owner);
        bool oldTopMost = dialog.TopMost;
        Rectangle screenBounds = screen.Bounds;

        // 遮罩窗继承 KxFrostForm：截图/模糊/淡入/释放全部复用基类，
        // 本类只负责"把它垫在弹窗下面"。
        using (var overlay = new FrostOverlay(screen, options ?? DefaultOptions))
        {
            overlay.Show();

            // 【必须在弹窗显示前截图】WinForms 的 Shown 事件在 Show() 返回后才触发
            // （实测：Show() 返回时尚未触发，下一次消息泵才触发）。若等基类 OnShown
            // 再截图，此时弹窗已经显示在屏幕上，白色边缘会被模糊扩散成一圈亮色
            // 光晕（看起来像阴影）。这里主动先截，截到的是弹窗出现前的干净界面；
            // 基类 OnShown 里的同名调用是幂等空操作，不会二次截图。
            overlay.PrepareBackdrop();

            // 【最小化跟随】报表窗口这类自带最小化按钮的弹窗，点最小化后必须让
            // 遮罩一起离场，否则全屏 TopMost 遮罩会糊住桌面和任务栏、界面被锁死。
            // 订阅 Resize（最小化/恢复都会触发），具体逻辑见 SyncOverlayBounds。
            EventHandler onDialogResize = (s, e) => SyncOverlayBounds(overlay, dialog, screenBounds);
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
                // 遮罩是 TopMost，弹窗作为它的 owned window 本应自动在其上；
                // 但 ShowDialog 的激活顺序在部分系统上会让弹窗被压住，
                // 显式置顶最稳（结束后恢复原值，弹窗可能被复用）。
                dialog.TopMost = true;
                return dialog.ShowDialog(overlay);
            }
            finally
            {
                // 先退订：弹窗关闭过程还会触发 Resize，此时不能再动遮罩。
                dialog.Resize -= onDialogResize;
                dialog.Shown -= onDialogShown;

                // 恢复原状态：弹窗对象可能被调用方缓存后再次打开。
                // 用 try/catch 兜底——极少数调用方会在 ShowDialog 返回后
                // 立即 Dispose 弹窗，此时访问属性可能抛 ObjectDisposedException。
                try { dialog.TopMost = oldTopMost; } catch { }

                // 关闭遮罩（触发 OnFormClosed 停定时器；backdrop 由 using 的
                // Dispose 释放）。overlay 从未显示时 Close 也是安全的。
                try { overlay.Close(); } catch { }
            }
        }
    }

    /// <summary>
    /// 遮罩"暂时离场"时的屏幕坐标（远在所有显示器之外）。
    /// <para>Win32 窗口坐标范围很大，-32000 是 WinForms/WPF 生态常用的
    /// "屏幕外"哨兵值：任何多屏布局都不会覆盖到这里（主屏负坐标极限远小于它）。</para>
    /// </summary>
    private const int OffscreenOffset = -32000;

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
    /// <param name="overlay">全屏遮罩窗（<see cref="KxFrostForm"/> 子类）。</param>
    /// <param name="dialog">正在显示的弹窗。</param>
    /// <param name="screenBounds">遮罩正常状态下的屏幕矩形（恢复时用）。</param>
    internal static void SyncOverlayBounds(Form overlay, Form dialog, Rectangle screenBounds)
    {
        // 关闭/释放竞态：弹窗关闭过程中还会触发 Resize，此时遮罩可能已 Dispose。
        if (overlay == null || overlay.IsDisposed || dialog == null || dialog.IsDisposed)
        {
            return;
        }

        // 最小化 → 挪到屏幕外；其它状态（Normal/Maximized）→ 回原位。
        // 注意 ReportForm 的"最大化"是自绘 Bounds 模拟的（WindowState 仍是 Normal），
        // 这里只认 Minimized，不会误判。
        bool minimized = dialog.WindowState == FormWindowState.Minimized;
        Rectangle target = minimized
            ? new Rectangle(OffscreenOffset, OffscreenOffset, screenBounds.Width, screenBounds.Height)
            : screenBounds;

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
    /// 内部遮罩窗：只是一个"全屏 + 毛玻璃背景"的空窗体。
    /// <para>所有绘制/截图/淡入逻辑都在 <see cref="KxFrostForm"/>，这里只把
    /// Bounds 固定到指定屏幕、把调用方传入的参数转给基类。</para>
    /// </summary>
    private sealed class FrostOverlay : KxFrostForm
    {
        private readonly KxFrostOptions? _options;

        public FrostOverlay(Screen screen, KxFrostOptions? options)
        {
            _options = options;

            // 基类构造默认取"鼠标所在屏"，多屏且 owner 在别的屏时要覆盖。
            Bounds = screen.Bounds;
        }

        /// <summary>调用方显式传参优先，否则走基类默认（库主题）。</summary>
        protected override KxFrostOptions FrostOptions =>
            _options ?? base.FrostOptions;
    }
}
