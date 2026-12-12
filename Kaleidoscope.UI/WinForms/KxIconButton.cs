// =========================================================================
// KxIconButton：带语义动效的圆形图标按钮（WinForms 版，V1.9.0 新增）
//
// 【干什么】
//   一颗 26~28px 的"圆形图标按钮"完整壳：
//     · 透明圆底（不画实心方块，只按需铺父容器底色让四角干净）；
//     · 悬停主色柔光 + 描边点亮 + 图标不变形；
//     · 按下整壳缩 0.92 → 松手弹回；
//     · 点击涟漪（细环扩散淡出）；
//     · 语义动效：Spin（转一圈）/ Wobble（左右摇摆）/ Flip（反向转一圈）/
//       Nod（轻轻点头）/ None；
//     · Spin 可选再扫过一道 90° 光弧；
//     · IsNudging 提醒循环（气泡提示出现时让按钮"自己动"，点一次即停）；
//     · 可选右下角小圆点徽标（"已登录"这类状态标记）。
//
// 【为什么要有它（对标 WPF 侧 Views/KxIconButton.cs）】
//   IrisVision 主界面标题栏原来放的是两个 88×30 的文字胶囊按钮（登录 / 设置），
//   占宽 176px，把型号/序列号/计数全挤在一起；改成图标按钮后只占 ~60px，
//   且图标本身能承载"账号/齿轮"的语义。WPF 版早已沉淀了同一套动效，
//   WinForms 侧此前只有 KxPillButton（文字胶囊），没有图标按钮——
//   本类把 WPF 版的能力**一比一复刻**过来，两栈调用方看到的语义完全一致：
//     Spin   刷新/重新加载（转一圈，可配光弧）
//     Wobble 提醒/呼叫（左右摇摆：-14° → 12° → -7° → 0）
//     Flip   成对图标翻面（太阳/月亮、开/关：反向转一圈）
//     Nod    确认/打招呼（垂直轻点 2.2px 再回弹，不抢注意力）
//
// 【三条纪律（沿用 WPF 版）】
//   ① 动效由控件在 OnClick 里统一播放，调用方**不要**自己在 Click 里再挂动画；
//   ② 图标颜色/柔光/描边/涟漪全部可显式覆盖（宿主主题色），默认走 KxThemeTokens；
//   ③ 无文字控件必须由宿主给 ToolTip + AccessibleName（可发现性），本类不代管。
//
// 【绘制口径（改外观先读，库内多次血泪）】
//   · OnPaint 开头先铺"父容器可解析底色"再画（KxPillButton V1.8.7 边缘杂色根因：
//     AA 边界像素与未初始化的双缓冲位图混合 → 圆边一圈脏边）；
//   · 铺底必须 SmoothingMode.None，否则 FillRectangle 自身边界也被 AA 混色；
//   · 图标路径统一走 KxIconPaths（24 网格，描边 2.0 圆头），任何尺寸都等比缩放；
//   · 所有坐标按控件**实际尺寸**算（不依赖 DPI 缩放因子），宿主给多大就画多大；
//   · 每帧不 new 多余的 GDI+ 对象（画刷/画笔都在 using 内即时创建/释放）。
//
// 【线程】只能 UI 线程使用（WinForms 通用约束）。
// =========================================================================

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
// ImplicitUsings 会把 System.Threading 也引进来，Timer 与 System.Threading.Timer 撞名；
// 本控件只用 WinForms 的 UI 线程定时器，起个别名一劳永逸。
using WinFormsTimer = System.Windows.Forms.Timer;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 图标按钮的点击动效类型（与 WPF 版 <c>KxIconMotion</c> 同名同义）。
/// </summary>
public enum KxIconMotion
{
    /// <summary>只做涟漪与按压回弹，图标本身不额外运动。</summary>
    None = 0,

    /// <summary>图标顺时针转一圈（刷新/重新加载语义）。</summary>
    Spin = 1,

    /// <summary>图标左右摇摆后回正（提醒/呼叫语义）。</summary>
    Wobble = 2,

    /// <summary>图标逆时针转一圈（成对图标"翻面"语义：太阳/月亮、开/关）。</summary>
    Flip = 3,

    /// <summary>图标轻轻向下点一下再回弹（确认/打招呼语义，例如账号、登录）。</summary>
    Nod = 4,
}

/// <summary>
/// 自绘圆形图标按钮（WinForms 侧，对标 WPF <c>KxIconButton</c>）。
/// <para>用法：</para>
/// <code>
/// var btn = new KxIconButton
/// {
///     Glyph = KxIconGlyph.Gear,
///     ClickMotion = KxIconMotion.Spin,
///     Size = new Size(28, 28),
///     GlyphColor = AppTheme.TextPrimary,
///     HoverGlyphColor = AppTheme.PrimaryBlue,
/// };
/// btn.Click += (s, e) =&gt; ShowMenu();
/// </code>
/// </summary>
public class KxIconButton : Button
{
    // ================= 动画节拍 =================

    /// <summary>动画定时器间隔（毫秒）。15ms ≈ 66fps，肉眼连续且不占满 UI 线程。</summary>
    private const int AnimIntervalMs = 15;

    /// <summary>松手回弹时长（毫秒）。太短看不出弹性，太长像"按塌了"。</summary>
    private const int PressReleaseMs = 130;

    /// <summary>点击涟漪时长（毫秒）。</summary>
    private const int RippleMs = 500;

    /// <summary>进程级单调时钟（三个按钮共用，避免每个实例各持一个 Stopwatch）。</summary>
    private static readonly Stopwatch s_clock = Stopwatch.StartNew();

    // ================= 可配属性 =================

    private KxIconGlyph _glyph = KxIconGlyph.None;
    private KxIconMotion _clickMotion = KxIconMotion.None;
    private int _motionDurationMs = 600;
    private bool _showMotionArc;
    private float _glyphRatio = 0.5f;
    private float _pressScale = 0.92f;

    private Color? _glyphColor;
    private Color? _hoverGlyphColor;
    private Color? _glowColor;
    private Color? _ringColor;
    private Color? _rippleColor;
    private Color? _badgeColor;
    private bool _badgeVisible;

    private bool _isNudging;

    // ================= 运行时状态 =================

    private bool _hovered;
    private bool _pressed;
    private float _shellScale = 1f;          // 整壳缩放（按下/回弹）
    private float _iconAngle;               // 图标旋转（度）
    private float _iconOffsetY;             // 图标纵向位移（px，Nod 用）
    private float _rippleProgress = -1f;    // 0..1；<0 = 不画
    private float _arcProgress = -1f;       // 0..1；<0 = 不画
    private float _arcAngle;                // 光弧旋转（度）

    private long _motionStart = -1;         // 语义动效起点（毫秒，-1=未播放）
    private long _rippleStart = -1;
    private long _arcStart = -1;
    private long _releaseStart = -1;
    private float _releaseFrom = 1f;
    private KxIconMotion _runningMotion = KxIconMotion.None;

    private WinFormsTimer? _animTimer;
    private WinFormsTimer? _nudgeTimer;
    private bool _themeHooked;

    /// <summary>
    /// 构造：全自绘 + 双缓冲 + 尺寸变化重绘；不接收文字输入（图标按钮）。
    /// </summary>
    public KxIconButton()
    {
        SetStyle(ControlStyles.UserPaint
            | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.OptimizedDoubleBuffer
            | ControlStyles.ResizeRedraw
            | ControlStyles.Selectable
            | ControlStyles.SupportsTransparentBackColor, true);

        TabStop = true;                        // 键盘能 Tab 进来（工控现场也用键盘）
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.PushButton;
        // BackColor 只用于"铺父色"兜底；控件本体在 OnPaint 里全量绘制。
        BackColor = Color.Transparent;
    }

    /// <summary>默认尺寸 28×28（与 KxTitleBar 的 40px 系统钮并排时比例合适）。</summary>
    protected override Size DefaultSize
    {
        get { return new Size(28, 28); }
    }

    // =====================================================================
    // 外观属性
    // =====================================================================

    /// <summary>图标（见 <see cref="KxIconGlyph"/>）。None = 不画图标，只剩壳与动效。</summary>
    public KxIconGlyph Glyph
    {
        get { return _glyph; }
        set { if (_glyph == value) return; _glyph = value; Invalidate(); }
    }

    /// <summary>点击动效，默认 None。</summary>
    public KxIconMotion ClickMotion
    {
        get { return _clickMotion; }
        set { _clickMotion = value; }
    }

    /// <summary>动效时长（毫秒），默认 600；小于 80 按 80 处理。</summary>
    public int MotionDurationMs
    {
        get { return _motionDurationMs; }
        set { _motionDurationMs = Math.Max(80, value); }
    }

    /// <summary>Spin 时是否附带一道 90° 光弧（更像"刷新"）。</summary>
    public bool ShowMotionArc
    {
        get { return _showMotionArc; }
        set { _showMotionArc = value; }
    }

    /// <summary>图标边长占控件短边的比例（默认 0.5：28px 控件 → 14px 图标）。</summary>
    public float GlyphRatio
    {
        get { return _glyphRatio; }
        set
        {
            float v = Math.Max(0.2f, Math.Min(0.9f, value));
            if (Math.Abs(_glyphRatio - v) < 0.001f) return;
            _glyphRatio = v;
            Invalidate();
        }
    }

    /// <summary>按下时整壳缩放比例（默认 0.92；1.0 = 不做按压缩放）。</summary>
    public float PressScale
    {
        get { return _pressScale; }
        set { _pressScale = Math.Max(0.7f, Math.Min(1f, value)); }
    }

    /// <summary>图标常态色；null（默认）= <see cref="KxThemeTokens"/> 的 Fore。</summary>
    public Color GlyphColor
    {
        get { return _glyphColor ?? KxThemeTokens.Get(KxToken.Fore); }
        set { _glyphColor = value; Invalidate(); }
    }

    /// <summary>悬停时的图标/柔光/描边主色；null（默认）= Token 的 Accent。</summary>
    public Color HoverGlyphColor
    {
        get { return _hoverGlyphColor ?? KxThemeTokens.Get(KxToken.Accent); }
        set { _hoverGlyphColor = value; Invalidate(); }
    }

    /// <summary>悬停柔光填充；null（默认）= <see cref="HoverGlyphColor"/> 的 14% 透明度。</summary>
    public Color GlowColor
    {
        get { return _glowColor ?? WithAlpha(HoverGlyphColor, 36); }
        set { _glowColor = value; Invalidate(); }
    }

    /// <summary>悬停描边色；null（默认）= <see cref="HoverGlyphColor"/> 的 45% 透明度。</summary>
    public Color RingColor
    {
        get { return _ringColor ?? WithAlpha(HoverGlyphColor, 115); }
        set { _ringColor = value; Invalidate(); }
    }

    /// <summary>点击涟漪/光弧颜色；null（默认）= <see cref="HoverGlyphColor"/>。</summary>
    public Color RippleColor
    {
        get { return _rippleColor ?? HoverGlyphColor; }
        set { _rippleColor = value; Invalidate(); }
    }

    /// <summary>右下角状态圆点颜色；null（默认）= Token 的 StatusOkFore（绿色）。</summary>
    public Color BadgeColor
    {
        get { return _badgeColor ?? KxThemeTokens.Get(KxToken.StatusOkFore); }
        set { _badgeColor = value; Invalidate(); }
    }

    /// <summary>是否显示右下角小圆点徽标（默认 false）。</summary>
    public bool BadgeVisible
    {
        get { return _badgeVisible; }
        set { if (_badgeVisible == value) return; _badgeVisible = value; Invalidate(); }
    }

    /// <summary>
    /// 是否持续播放"点击动效"作提醒（默认 false）。
    /// <para>置 true 后按 <see cref="MotionDurationMs"/> + 150ms 的节奏反复播放；
    /// 用户点击按钮本身会自动停止（点击 = 已确认收到提示）。</para>
    /// </summary>
    public bool IsNudging
    {
        get { return _isNudging; }
        set
        {
            if (_isNudging == value) return;
            _isNudging = value;
            if (value)
            {
                EnsureNudgeTimer();
                PlayClickMotion();
                _nudgeTimer!.Start();
            }
            else
            {
                _nudgeTimer?.Stop();
                ResetIconMotion();
                StopRipple();
                Invalidate();
            }
        }
    }

    // =====================================================================
    // 生命周期
    // =====================================================================

    /// <summary>句柄创建：订阅主题变化（换肤时默认取色才跟得上）。</summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (!_themeHooked)
        {
            KxThemeTokens.Changed += OnThemeTokensChanged;
            _themeHooked = true;
        }
    }

    /// <summary>句柄销毁：退订主题 + 停两个定时器（绝不让 Timer 在句柄销毁后继续跑）。</summary>
    protected override void OnHandleDestroyed(EventArgs e)
    {
        if (_themeHooked)
        {
            KxThemeTokens.Changed -= OnThemeTokensChanged;
            _themeHooked = false;
        }
        StopAllTimers();
        base.OnHandleDestroyed(e);
    }

    /// <summary>释放：停定时器（幂等）。</summary>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
            StopAllTimers();
        base.Dispose(disposing);
    }

    private void OnThemeTokensChanged(object? sender, EventArgs e)
    {
        try
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke(new Action(Invalidate)); return; }
            Invalidate();
        }
        catch { /* 控件/窗体销毁竞态 */ }
    }

    // =====================================================================
    // 绘制
    // =====================================================================

    /// <summary>
    /// 全自绘：铺父色 → 悬停柔光/描边 → 涟漪 → 图标（旋转/位移）→ 光弧 → 徽标点。
    /// <para>自绘异常一律吞掉：按钮画坏也不能拖垮宿主窗体。</para>
    /// </summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            Graphics g = e.Graphics;

            // ---- 1. 先铺"父容器可解析底色"（防 AA 边界混入未初始化位图 → 圆边脏色）----
            Color parentBg = KxThemeTokens.ResolveOpaqueBackColor(Parent, BackColor);
            if (parentBg.A == 0) parentBg = BackColor;
            if (parentBg.A == 0) parentBg = KxThemeTokens.Get(KxToken.PanelBg);
            if (parentBg.A > 0)
            {
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.None;
                using (SolidBrush bg = new SolidBrush(parentBg))
                    g.FillRectangle(bg, ClientRectangle);
                g.SmoothingMode = old;
            }

            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            // 圆直径留 1px 抗锯齿余量，保证描边不被控件边界切掉一半。
            float d = Math.Min(ClientSize.Width, ClientSize.Height) - 2f;
            if (d <= 6f) return;

            float cx = ClientSize.Width / 2f;
            float cy = ClientSize.Height / 2f;
            float r = d / 2f;

            // ---- 2. 整壳按压缩放（以圆心为基准）----
            GraphicsState shellState = g.Save();
            if (Math.Abs(_shellScale - 1f) > 0.001f)
            {
                g.TranslateTransform(cx, cy);
                g.ScaleTransform(_shellScale, _shellScale);
                g.TranslateTransform(-cx, -cy);
            }

            // ---- 3. 悬停柔光圆 + 描边（焦点态用更明显的环，工控现场也常用键盘）----
            if (Enabled && (_hovered || Focused))
            {
                bool focusOnly = Focused && !_hovered;
                using (SolidBrush glow = new SolidBrush(focusOnly
                    ? WithAlpha(HoverGlyphColor, 20)
                    : GlowColor))
                {
                    g.FillEllipse(glow, cx - r, cy - r, d, d);
                }
                using (Pen ring = new Pen(focusOnly
                    ? WithAlpha(HoverGlyphColor, 150)
                    : RingColor, focusOnly ? 1.4f : 1f))
                {
                    g.DrawEllipse(ring, cx - r, cy - r, d, d);
                }
            }

            // ---- 4. 点击涟漪：细环从 0.55r 扩散到 r，同时淡出 ----
            if (_rippleProgress >= 0f)
            {
                float t = Math.Min(1f, _rippleProgress);
                float rr = r * (0.55f + 0.45f * EaseOutCubic(t));
                int alpha = (int)Math.Round(190 * (1f - t));
                if (alpha > 0 && rr > 1f)
                {
                    using (Pen ring = new Pen(WithAlpha(RippleColor, alpha), 1.6f))
                        g.DrawEllipse(ring, cx - rr, cy - rr, rr * 2f, rr * 2f);
                }
            }

            // ---- 5. 图标（旋转中心 = 圆心；Nod 的纵向位移只作用一次）----
            Color ink = Enabled ? GlyphColor : WithAlpha(GlyphColor, 70);
            DrawGlyph(g, cx, cy, ink);

            // ---- 6. Spin 光弧：一道 90° 弧绕圆心扫过并淡出 ----
            if (_arcProgress >= 0f)
            {
                float t = Math.Min(1f, _arcProgress);
                int alpha = (int)Math.Round(t < 0.14f ? 230 * (t / 0.14f) : 230 * (1f - (t - 0.14f) / 0.86f));
                if (alpha > 0)
                {
                    float arcR = r - 1.5f;
                    if (arcR > 1f)
                    {
                        GraphicsState arcState = g.Save();
                        g.TranslateTransform(cx, cy);
                        g.RotateTransform(_arcAngle);
                        g.TranslateTransform(-cx, -cy);
                        using (Pen arcPen = new Pen(WithAlpha(RippleColor, alpha), 1.8f))
                        {
                            arcPen.StartCap = LineCap.Round;
                            arcPen.EndCap = LineCap.Round;
                            g.DrawArc(arcPen, cx - arcR, cy - arcR, arcR * 2f, arcR * 2f, -90f, 90f);
                        }
                        g.Restore(arcState);
                    }
                }
            }

            // ---- 7. 右下角状态圆点（已登录等状态标记，8px 视觉重量）----
            if (_badgeVisible && d >= 20f)
            {
                float bd = Math.Max(6f, d * 0.26f);
                float bx = cx + r * 0.62f - bd / 2f;
                float by = cy + r * 0.62f - bd / 2f;
                using (SolidBrush ring = new SolidBrush(parentBg))
                    g.FillEllipse(ring, bx - 1f, by - 1f, bd + 2f, bd + 2f);
                using (SolidBrush badge = new SolidBrush(BadgeColor))
                    g.FillEllipse(badge, bx, by, bd, bd);
            }

            g.Restore(shellState);
        }
        catch
        {
            // 自绘异常不冒泡：按钮坏掉也不能让宿主窗体崩。
        }
    }

    /// <summary>
    /// 画图标本体：24 网格路径等比缩放到控件内方框，按 <see cref="_iconAngle"/> 旋转、
    /// 按 <see cref="_iconOffsetY"/> 位移。描边宽度随尺寸换算（小图标也不会糊成实心）。
    /// </summary>
    private void DrawGlyph(Graphics g, float cx, float cy, Color ink)
    {
        if (_glyph == KxIconGlyph.None) return;

        float side = Math.Max(8f, Math.Min(ClientSize.Width, ClientSize.Height) * _glyphRatio);
        RectangleF box = new RectangleF(cx - side / 2f, cy - side / 2f, side, side);

        GraphicsState state = g.Save();
        if (Math.Abs(_iconOffsetY) > 0.01f)
            g.TranslateTransform(0f, _iconOffsetY);
        if (Math.Abs(_iconAngle) > 0.01f)
        {
            g.TranslateTransform(cx, cy);
            g.RotateTransform(_iconAngle);
            g.TranslateTransform(-cx, -cy);
        }

        using (GraphicsPath path = KxIconPaths.CreateScaled(_glyph, box))
        using (Pen pen = new Pen(ink, KxIconPaths.StrokeWidthFor(side)))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            g.DrawPath(pen, path);
        }
        g.Restore(state);
    }

    /// <summary>OnPaintBackground 置空：背景统一在 OnPaint 开头铺（Button 的 WndProc 走不到这里）。</summary>
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        // 有意留空：铺底逻辑见 OnPaint 第 1 步（与 KxPillButton V1.8.7 同口径）。
    }

    // =====================================================================
    // 鼠标 / 键盘交互
    // =====================================================================

    /// <summary>鼠标进入：悬停柔光（图标颜色在 OnPaint 里按 _hovered 取）。</summary>
    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        if (_hovered) return;
        _hovered = true;
        Invalidate();
    }

    /// <summary>鼠标离开：清悬停；若正在按下（拖出按钮），同样走回弹复位。</summary>
    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hovered = false;
        if (_pressed) BeginRelease();
        Invalidate();
    }

    /// <summary>按下：整壳立即缩到 PressScale（不给过渡，按下去要"跟手"）。</summary>
    protected override void OnMouseDown(MouseEventArgs mevent)
    {
        base.OnMouseDown(mevent);
        if (!Enabled || mevent.Button != MouseButtons.Left) return;
        _pressed = true;
        _releaseStart = -1;
        _shellScale = PressScale;
        Invalidate();
    }

    /// <summary>松开：启动 130ms 回弹（缓出），与按下时的瞬时收缩形成"弹性"对比。</summary>
    protected override void OnMouseUp(MouseEventArgs mevent)
    {
        base.OnMouseUp(mevent);
        if (_pressed) BeginRelease();
    }

    private void BeginRelease()
    {
        _pressed = false;
        _releaseFrom = _shellScale;
        _releaseStart = s_clock.ElapsedMilliseconds;
        EnsureAnimTimer().Start();
        Invalidate();
    }

    /// <summary>
    /// 点击：先播语义动效与涟漪，再交给基类触发 Click 事件。
    /// <para>顺序不能反：先动画后命令，即使命令同步切页面，用户也已经看到这一下反馈
    /// （WPF 版同口径）。</para>
    /// </summary>
    protected override void OnClick(EventArgs e)
    {
        if (IsNudging) IsNudging = false;   // 用户点了 = 已确认收到提醒
        PlayClickMotion();
        base.OnClick(e);
    }

    /// <summary>禁用状态变化：停掉所有动画并复位（禁用按钮不应还在转）。</summary>
    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        if (!Enabled)
        {
            ResetIconMotion();
            StopRipple();
            _hovered = false;
            _pressed = false;
            _shellScale = 1f;
            _releaseStart = -1;
            StopAllTimers();
        }
        Cursor = Enabled ? Cursors.Hand : Cursors.Default;
        Invalidate();
    }

    // =====================================================================
    // 动效引擎
    // =====================================================================

    /// <summary>播放一次点击动效（涟漪 + 当前 ClickMotion + 可选光弧）。</summary>
    private void PlayClickMotion()
    {
        StopRipple();   // 连续点击时重新从 0 扩散，每一下都有反馈
        _rippleStart = s_clock.ElapsedMilliseconds;

        _runningMotion = _clickMotion;
        _motionStart = s_clock.ElapsedMilliseconds;
        if (_clickMotion == KxIconMotion.Spin && _showMotionArc)
        {
            _arcStart = s_clock.ElapsedMilliseconds;
            _arcAngle = 0f;
            _arcProgress = 0f;
        }

        EnsureAnimTimer().Start();
        Invalidate();
    }

    /// <summary>动画定时器滴答：按 elapsed/duration 推进三条通道（动效/涟漪/回弹）。</summary>
    private void OnAnimTick(object? sender, EventArgs e)
    {
        long now = s_clock.ElapsedMilliseconds;
        bool active = false;

        // ---- 语义动效 ----
        if (_runningMotion != KxIconMotion.None && _motionStart >= 0)
        {
            double t = (now - _motionStart) / (double)Math.Max(80, _motionDurationMs);
            if (t >= 1.0) ResetIconMotion();
            else { ApplyMotion(_runningMotion, (float)t); active = true; }
        }

        // ---- 涟漪 ----
        if (_rippleStart >= 0)
        {
            double t = (now - _rippleStart) / (double)RippleMs;
            if (t >= 1.0) StopRipple();
            else { _rippleProgress = (float)t; active = true; }
        }

        // ---- 光弧 ----
        if (_arcStart >= 0)
        {
            double t = (now - _arcStart) / (double)Math.Max(80, _motionDurationMs * 1.15);
            if (t >= 1.0) { _arcStart = -1; _arcProgress = -1f; }
            else
            {
                _arcProgress = (float)t;
                _arcAngle = -360f * EaseOutCubic((float)t);
                active = true;
            }
        }

        // ---- 松手回弹 ----
        if (_releaseStart >= 0)
        {
            double t = (now - _releaseStart) / (double)PressReleaseMs;
            if (t >= 1.0) { _shellScale = 1f; _releaseStart = -1; }
            else
            {
                _shellScale = _releaseFrom + (1f - _releaseFrom) * EaseOutCubic((float)t);
                active = true;
            }
        }

        if (!active) StopAnimTimer();
        Invalidate();
    }

    /// <summary>把归一化进度 t 映射成当前动效的几何量。</summary>
    private void ApplyMotion(KxIconMotion motion, float t)
    {
        switch (motion)
        {
            case KxIconMotion.Spin:
                _iconAngle = 360f * EaseInOutQuad(t);
                break;
            case KxIconMotion.Flip:
                _iconAngle = -360f * EaseInOutQuad(t);
                break;
            case KxIconMotion.Wobble:
                // 关键帧 -14° → 12° → -7° → 0（与 WPF 版百分比一致）。
                _iconAngle = Piecewise(t,
                    new[] { 0f, 0.18f, 0.42f, 0.64f, 0.90f, 1f },
                    new[] { 0f, -14f, 12f, -7f, 0f, 0f });
                break;
            case KxIconMotion.Nod:
                // 关键帧 0 → 2.2px → -0.4px → 0（垂直轻点，不左右摇摆）。
                _iconOffsetY = Piecewise(t,
                    new[] { 0f, 0.28f, 0.62f, 1f },
                    new[] { 0f, 2.2f, -0.4f, 0f });
                break;
        }
    }

    /// <summary>复位图标几何（旋转 0、位移 0）。</summary>
    private void ResetIconMotion()
    {
        _iconAngle = 0f;
        _iconOffsetY = 0f;
        _runningMotion = KxIconMotion.None;
        _motionStart = -1;
    }

    /// <summary>停止涟漪。</summary>
    private void StopRipple()
    {
        _rippleStart = -1;
        _rippleProgress = -1f;
    }

    /// <summary>
    /// 分段线性插值：给定时间轴节点与对应数值，返回 t 处的值。
    /// <para>Wobble/Nod 的"关键帧"用这个函数表达，比一串 if/else 易读、也好调。</para>
    /// </summary>
    private static float Piecewise(float t, float[] times, float[] values)
    {
        if (times.Length == 0 || times.Length != values.Length) return 0f;
        if (t <= times[0]) return values[0];
        for (int i = 1; i < times.Length; i++)
        {
            if (t <= times[i])
            {
                float span = times[i] - times[i - 1];
                if (span <= 0f) return values[i];
                float k = (t - times[i - 1]) / span;
                return values[i - 1] + (values[i] - values[i - 1]) * k;
            }
        }
        return values[values.Length - 1];
    }

    /// <summary>缓出三次：起手快、收尾慢（回弹/涟漪扩散的手感）。</summary>
    private static float EaseOutCubic(float t)
    {
        float inv = 1f - t;
        return 1f - inv * inv * inv;
    }

    /// <summary>缓入缓出二次：中段匀速通过，起手/收尾留加速减速（旋转类动效）。</summary>
    private static float EaseInOutQuad(float t)
    {
        return t < 0.5f ? 2f * t * t : 1f - 2f * (1f - t) * (1f - t);
    }

    // =====================================================================
    // 定时器管理
    // =====================================================================

    private WinFormsTimer EnsureAnimTimer()
    {
        if (_animTimer == null)
        {
            _animTimer = new WinFormsTimer { Interval = AnimIntervalMs };
            _animTimer.Tick += OnAnimTick;
        }
        return _animTimer;
    }

    private void StopAnimTimer()
    {
        try { _animTimer?.Stop(); } catch { }
    }

    private void EnsureNudgeTimer()
    {
        if (_nudgeTimer == null)
        {
            _nudgeTimer = new WinFormsTimer();
            _nudgeTimer.Tick += (s, e) => PlayClickMotion();
        }
        // 间隔 = 动效时长 + 150ms 留白：上一轮刚收尾、下一轮才起步，节奏清楚。
        _nudgeTimer.Interval = Math.Max(200, _motionDurationMs + 150);
    }

    private void StopAllTimers()
    {
        try { _animTimer?.Stop(); } catch { }
        try { _nudgeTimer?.Stop(); } catch { }
        if (_animTimer != null)
        {
            _animTimer.Tick -= OnAnimTick;
            _animTimer.Dispose();
            _animTimer = null;
        }
        if (_nudgeTimer != null)
        {
            _nudgeTimer.Dispose();
            _nudgeTimer = null;
        }
        _isNudging = false;
        ResetIconMotion();
        StopRipple();
        _arcStart = -1;
        _arcProgress = -1f;
        _releaseStart = -1;
    }

    // =====================================================================
    // 小工具
    // =====================================================================

    /// <summary>给颜色套一个透明度（0~255），保留 RGB。</summary>
    private static Color WithAlpha(Color c, int alpha)
    {
        if (alpha < 0) alpha = 0;
        if (alpha > 255) alpha = 255;
        return Color.FromArgb(alpha, c.R, c.G, c.B);
    }
}
