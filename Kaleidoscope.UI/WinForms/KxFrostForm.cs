// =========================================================================
// KxFrostForm：全屏毛玻璃遮罩弹窗基类（V1.8.0 新增，IrisVision V2.18.40 反哺）
//
// 【干什么】
//   继承本类即可得到一个"**整块屏幕被毛玻璃糊掉、内容浮在屏幕中央**"的模态弹窗，
//   不用再自己写截屏 / 模糊 / 背景绘制 / 淡入淡出：
//
//   ╔═══════════════════════════════════════════════════════════════╗
//   ║ 全屏窗口（无边框 + TopMost + 不可缩放）：背景 = 整屏毛玻璃    ║
//   ║ 底下界面（主窗/设置窗/任务栏）糊成磨砂玻璃：看得出结构、读不出字 ║
//   ║                                                               ║
//   ║                  ┌───────────────────────────┐                ║
//   ║                  │  子类自己的内容（居中布局） │                ║
//   ║                  │  坐标 = CenterContent(尺寸) │                ║
//   ║                  └───────────────────────────┘                ║
//   ║                                                               ║
//   ╚═══════════════════════════════════════════════════════════════╝
//
// 【与 KxFrostDialog 的分工（V1.8.0 两个入口，别写重）】
//   ① 本类（KxFrostForm）：**新弹窗从零写**时继承它，全屏遮罩 + 子类自绘内容；
//   ② KxFrostDialog（同目录另一个文件）：**已有普通 Form**（设计器窗体、FixedDialog）
//      不想改继承关系时，用 `KxFrostDialog.ShowDialog(form, owner)` 包一层——
//      它会在 form 下面垫一个全屏毛玻璃遮罩窗口，form 本身保持原样（边框/标题栏/
//      尺寸/拖拽全部不变）。本项目所有既有弹窗走的就是这条路。
//
// 【实现时序（改截图/淡入逻辑先读）】
//   ① 构造：FormBorderStyle=None、ShowInTaskbar=false、StartPosition=Manual、
//      Bounds = Screen.FromPoint(Cursor.Position).Bounds（覆盖鼠标所在屏幕，多屏各糊各屏）、
//      TopMost=true（连任务栏一起盖住）、AutoScaleMode=None、Opacity=0；
//   ② 截图：由 PrepareBackdrop() 完成（幂等）——KxFrost.TryCreateBackdrop 截整屏
//      → 缩小 + 盒式模糊 + 叠磨砂色 → 预放大。OnShown 会调用它；**KxFrostDialog
//      这类"遮罩 + 弹窗"场景必须由调用方在显示弹窗前先调一次**——原因见方法注释：
//      WinForms 的 Shown 在 Show() 返回后才触发，等它截图会把弹窗自己糊进背景；
//   ③ OnPaintBackground 直接 DrawImageUnscaled 贴缓存图（每帧零插值）；
//   ④ 淡入：Opacity 0 → 1（FrostFade=false 可关）；
//   ⑤ 子类调 CloseWithResult(result)：先播 130ms 确认窗口期（给确认动画留时间），
//      再淡出，最后设置 DialogResult 关闭。
//
// 【为什么不用系统毛玻璃 API】
//   见 KxFrost.cs 头注释：DwmEnableBlurBehindWindow 在 Win8+ 退化、未文档化的
//   SetWindowCompositionAttribute 在 Win11 掉帧且对全屏 TopMost 窗口不稳定；
//   截屏 + 自算模糊跨 Win7/10/11 稳定、零依赖。模态弹窗期间底层界面是静态的，
//   截屏快照不会过时——这是"假毛玻璃"成立的前提。
//
// 【子类接入清单】
//   ① `class MyDialog : KxFrostForm`；
//   ② 构造里用 `CenterContent(new Size(w, h))` 算内容区左上角（屏幕居中），
//      所有控件坐标 = 该偏移 + 内容区坐标；
//   ③ 需要开场动画就 override `OnFrostReady()`（截图完成、淡入前回调）；
//   ④ 关闭一律走 `CloseWithResult(DialogResult.OK/Cancel)`，别直接 `DialogResult =`；
//   ⑤ Esc/Enter 等键盘语义子类自己处理（基类不抢键盘）。
//
// 【红线】
//   ① 全屏无边框矩形窗口，**不设 Region**（圆角只属于内容卡片/控件）；
//   ② 背景图由基类独占：子类**不要**再截屏/再画背景（会互相覆盖）；
//   ③ 截图必须在弹窗可见之前做（PrepareBackdrop 的 _backdropPrepared 保证只截一次）：
//      等 OnShown 才截会截到"遮罩上方已经显示的弹窗"，白色边缘被模糊扩散成一圈光晕；
//   ④ 截图失败（远程桌面/锁屏）返回 null，OnPaintBackground 回退纯色底，功能不受影响；
//   ⑤ 定时器与背景图由基类释放，子类 Dispose 只管自己的资源。
//
// 【线程】UI 线程构造与 ShowDialog；不涉及任何 IO（截屏是 GDI 同步拷贝）。
// =========================================================================

using System;
using System.Drawing;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 全屏毛玻璃遮罩弹窗基类（V1.8.0）。
/// <para>子类只需负责"内容区怎么画/怎么排"，背景截图、模糊、淡入淡出、关闭动画
/// 全部由本类完成。详见文件头注释的接入清单。</para>
/// </summary>
public class KxFrostForm : Form
{
    // ── 背景缓存（预放大到 ClientSize 的全屏图；OnPaintBackground 原样贴）──
    private Bitmap? _backdrop;

    // 背景是否已经"尝试生成过"（成功/失败都算）：保证只截一次，
    // 也防止 KxFrostDialog 提前截图后 OnShown 又截一次（第二次会截到弹窗自己）。
    private bool _backdropPrepared;

    // ── 淡入/淡出与关闭幂等 ──
    private readonly System.Windows.Forms.Timer _fadeTimer;
    private readonly System.Windows.Forms.Timer _closeTimer;
    private int _fadeDirection;          // 1=淡入，-1=淡出，0=停
    private bool _closing;
    private DialogResult _pendingResult = DialogResult.Cancel;

    public KxFrostForm()
    {
        // 全屏无边框遮罩：窗体尺寸 = 鼠标所在屏幕，不进任务栏、不可缩放。
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;
        KeyPreview = true;
        DoubleBuffered = true;
        // 固定像素布局：子类自绘坐标与控件坐标都不缩放，避免 125% DPI 下
        // "自绘不缩放、子控件被缩放"的错位。
        AutoScaleMode = AutoScaleMode.None;
        // 兜底色（截图失败/回归探针未 Show 时用）；正常路径背景是毛玻璃缓存图。
        BackColor = KxThemeTokens.Get(KxToken.FormBg);
        StartPosition = FormStartPosition.Manual;

        // 覆盖"鼠标所在屏幕"的整个 Bounds：
        // ① 多显示器时用户正在哪块屏操作，遮罩就盖哪块；
        // ② TopMost 连任务栏一起盖住（模态遮罩的完整观感）；
        // ③ 无边框 → Bounds.Size == ClientSize，截屏/贴图没有边框差。
        Screen screen = Screen.FromPoint(Cursor.Position);
        Bounds = screen.Bounds;
        TopMost = true;

        // 构造即完全透明：ShowDialog 时先以"不可见"状态显示，OnShown 里截到
        // 的是弹出前的底层界面，截完再淡入——否则会截到弹窗自己的内容。
        Opacity = 0;

        // 淡入约 15ms×8 帧 ≈ 120ms；关闭先等 130ms（确认动画）再淡出。
        _fadeTimer = new System.Windows.Forms.Timer { Interval = 15 };
        _fadeTimer.Tick += OnFadeTick;
        _closeTimer = new System.Windows.Forms.Timer { Interval = 130 };
        _closeTimer.Tick += OnCloseTick;
    }

    // ────────────────────────────────────────────────────────────────────
    // 对外/对子类配置
    // ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 是否启用毛玻璃背景（默认 true）。
    /// <para>关掉时窗体仍是全屏无边框遮罩，只是背景退回纯色——
    /// 用于极少数不允许截屏的环境（远程桌面/锁屏）。</para>
    /// </summary>
    public bool FrostEnabled { get; set; } = true;

    /// <summary>是否启用淡入/淡出（默认 true；关掉则直接显示/关闭）。</summary>
    public bool FrostFade { get; set; } = true;

    /// <summary>是否已进入关闭流程（子类拦重复点击/重复关闭用）。</summary>
    public bool IsFrostClosing => _closing;

    /// <summary>
    /// 毛玻璃参数（默认 = 库内实拍定档：2× 缩图 + 半径 3 + 2 轮 +
    /// 浅色 α90 / 深色 α100）。
    /// <para>宿主有自己的主题系统时 override 本属性即可（如
    /// <c>KxFrostOptions.ForTheme(MyAppTheme.IsDark)</c>），库不依赖宿主主题类型。</para>
    /// </summary>
    protected virtual KxFrostOptions FrostOptions =>
        KxFrostOptions.ForTheme(KxThemeTokens.IsDark);

    /// <summary>
    /// 计算内容区在屏幕上的居中左上角：所有子控件坐标 = 本偏移 + 内容区坐标。
    /// <para>屏幕比内容区小时夹到 0，宁可溢出也不出现负坐标。</para>
    /// </summary>
    protected Point CenterContent(Size contentSize)
    {
        return new Point(
            Math.Max(0, (ClientSize.Width - contentSize.Width) / 2),
            Math.Max(0, (ClientSize.Height - contentSize.Height) / 2));
    }

    // ────────────────────────────────────────────────────────────────────
    // 生命周期：截图 → 通知子类 → 淡入
    // ────────────────────────────────────────────────────────────────────

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);

        // 截图只做一次：KxFrostDialog 可能在 Show() 返回后、弹窗显示前已经调过
        // PrepareBackdrop（那时屏幕干净）；这里再调是幂等空操作。
        PrepareBackdrop();

        // 截图完成、背景已就绪：子类在这里启动自己的开场动画/焦点。
        OnFrostReady();

        if (FrostFade)
        {
            _fadeDirection = 1;
            _fadeTimer.Start();
        }
        else
        {
            Opacity = 1;
        }
    }

    /// <summary>
    /// 立即生成毛玻璃背景（幂等：只截一次，失败也不重试）。
    /// <para>【为什么公开】WinForms 的 <see cref="Form.Shown"/> 事件在
    /// <see cref="Form.Show()"/> 返回之后才触发（本库实测：Show() 返回时 Opacity=0、
    /// Shown 尚未触发，下一次消息泵才触发）。KxFrostDialog 的流程是
    /// "遮罩 Show() → 立刻显示弹窗"，如果等 OnShown 再截图，弹窗已经在屏幕上，
    /// 白色边缘会被模糊半径向外扩散成一圈亮色光晕（看起来像给弹窗加了阴影）。
    /// 调用方在显示弹窗前主动调本方法，截到的就是"弹窗出现之前"的干净界面。</para>
    /// </summary>
    public void PrepareBackdrop()
    {
        if (_backdropPrepared)
        {
            return;
        }

        // 先置位再截图：远程桌面/锁屏下截图每次都会失败，重试只会让弹窗打开变慢；
        // 失败时 OnPaintBackground 回退纯色底，观感降级但功能不受影响。
        _backdropPrepared = true;

        if (FrostEnabled)
        {
            CaptureBackdrop();
        }
    }

    /// <summary>
    /// 截整屏 → 缩小 + 盒式模糊 + 叠磨砂色 → 预放大到 ClientSize，存入 _backdrop。
    /// <para>失败（远程桌面/锁屏/权限）返回 null，OnPaintBackground 回退纯色。</para>
    /// </summary>
    protected virtual void CaptureBackdrop()
    {
        Bitmap? old = _backdrop;
        _backdrop = KxFrost.TryCreateBackdrop(this, FrostOptions);
        if (old != null)
        {
            try { old.Dispose(); } catch { }
        }
        Invalidate(true);
    }

    /// <summary>
    /// 背景截图完成、淡入开始前的回调（子类启动开场动画/设置焦点用）。
    /// </summary>
    protected virtual void OnFrostReady()
    {
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // _backdrop 已由 KxFrost 预放大到 ClientSize：直接 Unscaled 贴，
        // 每帧零插值（子控件动画时父背景可能被频繁重绘）。
        if (_backdrop != null)
        {
            e.Graphics.DrawImageUnscaled(_backdrop, Point.Empty);
            return;
        }

        // 兜底（截图失败 / 回归探针未 Show）：纯色底，功能不受影响。
        e.Graphics.Clear(BackColor);
    }

    // ────────────────────────────────────────────────────────────────────
    // 关闭：确认窗口期 → 淡出 → DialogResult
    // ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// 请求关闭（带淡出）：第一次调用定调结果，动画期间重复调用被忽略。
    /// <para>子类关闭一律走本方法；不要直接赋 <see cref="Form.DialogResult"/>，
    /// 否则跳过淡出且可能重复关闭。</para>
    /// </summary>
    protected void CloseWithResult(DialogResult result)
    {
        if (_closing) return;

        _closing = true;
        _pendingResult = result;

        // 子类可在这里播"确定"确认动画（如转盘光环脉冲）。
        OnFrostCloseRequested(result);

        if (FrostFade)
        {
            _closeTimer.Start();
        }
        else
        {
            DialogResult = result;
        }
    }

    /// <summary>关闭请求已受理、淡出前的回调（子类播确认动画用）。</summary>
    protected virtual void OnFrostCloseRequested(DialogResult result)
    {
    }

    private void OnCloseTick(object? sender, EventArgs e)
    {
        _closeTimer.Stop();
        _fadeDirection = -1;
        _fadeTimer.Start();
    }

    private void OnFadeTick(object? sender, EventArgs e)
    {
        if (_fadeDirection > 0)
        {
            // 【红线】Form.Opacity 的合法区间是 0~1，赋超界值会抛 ArgumentException。
            // 必须先算再夹（旧写法先 += 再判断，0.98 + 0.14 = 1.12 直接抛异常）。
            double next = Opacity + 0.14;
            if (next >= 1.0)
            {
                Opacity = 1.0;
                _fadeTimer.Stop();
            }
            else
            {
                Opacity = next;
            }
        }
        else if (_fadeDirection < 0)
        {
            double next = Opacity - 0.16;
            if (next <= 0.0)
            {
                Opacity = 0.0;
                _fadeTimer.Stop();
                DialogResult = _pendingResult;
            }
            else
            {
                Opacity = next;
            }
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        // 只停不释放：Dispose(bool) 里统一释放（Close 之后 Form 必然被 Dispose，
        // 这里先 Stop 是为了让"关窗后消息循环里可能还排着的 Tick"立即失效）。
        try { _fadeTimer.Stop(); } catch { }
        try { _closeTimer.Stop(); } catch { }
        base.OnFormClosed(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            // 定时器释放必须放在这里（不能只靠 OnFormClosed）：探针/异常路径可能
            // 构造后从未 Show 就 Dispose，此时 OnFormClosed 不会触发，Timer 会
            // 留在消息循环里泄漏。Stop+Dispose 可重复调用，无需额外标志。
            try { _fadeTimer.Stop(); _fadeTimer.Dispose(); } catch { }
            try { _closeTimer.Stop(); _closeTimer.Dispose(); } catch { }

            try
            {
                if (_backdrop != null)
                {
                    _backdrop.Dispose();
                    _backdrop = null;
                }
            }
            catch { }
        }
        base.Dispose(disposing);
    }
}
