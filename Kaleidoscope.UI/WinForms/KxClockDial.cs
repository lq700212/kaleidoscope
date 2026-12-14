// =========================================================================
// KxClockDial：WinForms 时钟表盘选择控件（V1.11.0 新增，与 WPF 版同源）
//
// 【干什么】圆形盘面 + 指针 + 品牌色已选弧，用来选"时"或"分"：
//   · 小时模式：内环 0~11、外环 12~23（靠鼠标到圆心的距离判定点的是哪一环）；
//   · 分钟模式：单环 + 60 根刻度，每 5 分一个数字；
//   · 视野里永远只有 12 个数字——非当前环只画小圆点（原因见 Shared/KxClockDialCore.cs）。
//
// 【和 WPF 版的关系】几何 / 角度 / 命中 / 指针缓动全部来自
//   `Shared/KxClockDialCore.cs`（两栈链接同一份源文件）；本类只负责 GDI+ 绘制与
//   鼠标键盘事件。要改表盘比例/角度口径，去改 core，**不要**在这里另写一套。
//
// 【怎么接】
//     var dial = new KxClockDial { Hour = 14, Minute = 30, Mode = KxDialMode.Hour };
//     dial.ValueChanged += (s, e) => { int h = dial.Hour; int m = dial.Minute; };
//   · 宿主切换"编辑时 / 编辑分"时改 `Mode`，指针会平滑转到该维度的值；
//   · 颜色默认取 `KxThemeTokens`（跟宿主换肤），也可逐个显式覆盖。
//
// 【线程】UI 线程构造与使用；动画 Timer 内部自管，Dispose 时停止并释放字体。
// =========================================================================

using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 时钟表盘选择控件（WinForms 版）：圆形盘面 + 指针 + 品牌色已选弧。
/// <para>两种模式：<see cref="KxDialMode.Hour"/> 选 0~23 时、
/// <see cref="KxDialMode.Minute"/> 选 0~59 分。</para>
/// <para>用法：设 <see cref="Mode"/>/<see cref="Hour"/>/<see cref="Minute"/>，订阅
/// <see cref="ValueChanged"/> 同步界面；宿主点【完成】时读回这两个值。</para>
/// </summary>
[ToolboxItem(false)]
public sealed class KxClockDial : Control
{
    // ── 状态 ──
    private KxDialMode _mode = KxDialMode.Hour;
    private int _hour;
    private int _minute;
    private bool _dragging;

    // ── 指针动画（值变化时平滑转到目标角；拖动时直接跟手） ──
    private readonly System.Windows.Forms.Timer _animTimer;
    private float _displayAngle;      // 当前显示角度（度，0=12 点，顺时针）
    private float _targetAngle;       // 目标角度
    private int _lastTick;

    // ── 字体（按表盘尺寸重建；构造时也建一份，Dispose 释放） ──
    private Font? _fontNum;
    private Font? _fontNumDim;
    private Font? _fontTip;
    private float _fontSide = -1f;
    private readonly StringFormat _sfCenter;

    // ── 主题缓存 ──
    private bool _themeHooked;
    private Color _accent;
    private Color _faceCenter;
    private Color _faceEdge;
    private Color _track;
    private Color _numActive;
    private Color _numDim;

    /// <summary>主色（已选弧 / 指针 / 圆泡）。为 null 时取主题 Accent。</summary>
    public Color? AccentColor { get; set; }

    /// <summary>表盘中心色。为 null 时按深浅主题取默认值。</summary>
    public Color? FaceCenterColor { get; set; }

    /// <summary>表盘边缘色。为 null 时按深浅主题取默认值。</summary>
    public Color? FaceEdgeColor { get; set; }

    /// <summary>轨道环颜色。为 null 时按深浅主题取默认值。</summary>
    public Color? TrackColor { get; set; }

    /// <summary>当前环数字颜色。为 null 时按深浅主题取默认值。</summary>
    public Color? NumberColor { get; set; }

    /// <summary>非当前环（小圆点）颜色。为 null 时按深浅主题取默认值。</summary>
    public Color? DimNumberColor { get; set; }

    /// <summary>当前小时（0~23）。赋值会触发重绘与 <see cref="ValueChanged"/>。</summary>
    [Category("Kx"), Description("当前小时（0~23）。")]
    public int Hour
    {
        get { return _hour; }
        set
        {
            int v = KxClockDialCore.ClampHour(value);
            if (v == _hour) return;
            _hour = v;
            if (_mode == KxDialMode.Hour) SyncTargetAngle(true);
            Invalidate();
            RaiseValueChanged();
        }
    }

    /// <summary>当前分钟（0~59）。</summary>
    [Category("Kx"), Description("当前分钟（0~59）。")]
    public int Minute
    {
        get { return _minute; }
        set
        {
            int v = KxClockDialCore.ClampMinute(value);
            if (v == _minute) return;
            _minute = v;
            if (_mode == KxDialMode.Minute) SyncTargetAngle(true);
            Invalidate();
            RaiseValueChanged();
        }
    }

    /// <summary>
    /// 当前模式（选时 / 选分）。切换时指针平滑转到该模式对应的值。
    /// </summary>
    [Category("Kx"), Description("当前编辑维度：小时或分钟。")]
    public KxDialMode Mode
    {
        get { return _mode; }
        set
        {
            if (_mode == value) return;
            _mode = value;
            // 换模式 = 指针指到另一个维度的值，用动画转过去（不闪跳）
            SyncTargetAngle(true);
            Invalidate();
        }
    }

    /// <summary>值变化（拖动 / 点击 / 键盘 / 属性赋值都会触发）。</summary>
    public event EventHandler? ValueChanged;

    /// <summary>构造：自绘 + 双缓冲 + 主题订阅 + 16ms 动画定时器。</summary>
    public KxClockDial()
    {
        SetStyle(ControlStyles.UserPaint
                 | ControlStyles.AllPaintingInWmPaint
                 | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw
                 | ControlStyles.Selectable, true);
        TabStop = true;

        _sfCenter = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
        };

        _animTimer = new System.Windows.Forms.Timer { Interval = 16 };
        _animTimer.Tick += OnAnimTick;
        _lastTick = Environment.TickCount;

        RefreshTheme();

        // 字体初始化（真正的字号在首次 OnPaint / OnSizeChanged 时按尺寸重建）
        EnsureFonts();
    }

    // =====================================================================
    // 主题
    // =====================================================================

    /// <summary>从 KxThemeTokens 重新取色（主题切换后调用；也由 Changed 事件自动触发）。</summary>
    public void RefreshTheme()
    {
        bool dark = KxThemeTokens.IsDark;

        _accent = AccentColor ?? KxThemeTokens.Get(KxToken.Accent);
        if (dark)
        {
            _faceCenter = FaceCenterColor ?? Color.FromArgb(48, 58, 72);
            _faceEdge = FaceEdgeColor ?? Color.FromArgb(32, 39, 50);
            _track = TrackColor ?? Color.FromArgb(58, 70, 86);
            _numActive = NumberColor ?? Color.FromArgb(236, 242, 248);
            _numDim = DimNumberColor ?? Color.FromArgb(120, 136, 154);
        }
        else
        {
            _faceCenter = FaceCenterColor ?? Color.White;
            _faceEdge = FaceEdgeColor ?? Color.FromArgb(238, 245, 252);
            _track = TrackColor ?? Color.FromArgb(226, 236, 246);
            _numActive = NumberColor ?? Color.FromArgb(38, 56, 76);
            _numDim = DimNumberColor ?? Color.FromArgb(166, 182, 198);
        }

        // 自绘控件的底色必须自己铺实（不依赖父容器透明透传）
        BackColor = KxThemeTokens.Get(KxToken.PanelBg);
        Invalidate();
    }

    /// <summary>首次拿到句柄时订阅换肤事件（Dispose 里退订）。</summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_themeHooked) return;
        _themeHooked = true;
        KxThemeTokens.Changed += OnThemeTokensChanged;
    }

    private void OnThemeTokensChanged(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            // 换肤可能从后台线程发起；控件未创建时静默跳过（避免句柄重建异常）
            try { BeginInvoke(new Action(RefreshTheme)); } catch { /* 句柄销毁竞态，忽略 */ }
            return;
        }
        RefreshTheme();
    }

    // =====================================================================
    // 半径 / 字体
    // =====================================================================

    /// <summary>表盘是否够大、能画。</summary>
    private bool CanDraw
    {
        get
        {
            return Width >= 60 && Height >= 60
                   && KxClockDialCore.Metrics(Width, Height).Radius >= KxClockDialCore.MinDrawableRadius;
        }
    }

    /// <summary>按表盘尺寸重建字体（尺寸变化小于 0.5px 不重建，避免抖动）。</summary>
    private void EnsureFonts()
    {
        float side = Math.Min(Width, Height);
        if (Math.Abs(side - _fontSide) < 0.5f && _fontNum != null) return;
        _fontSide = side;

        float numPt = (float)(side * KxClockDialCore.NumberFontRatio * 0.75);   // px → pt（96dpi）
        if (numPt < 6f) numPt = 6f;

        Font? oldNum = _fontNum;
        Font? oldDim = _fontNumDim;
        Font? oldTip = _fontTip;
        try
        {
            _fontNum = new Font(Font.FontFamily, numPt, FontStyle.Regular);
            _fontNumDim = new Font(Font.FontFamily, Math.Max(5.5f, numPt - 1f), FontStyle.Regular);
            _fontTip = new Font(Font.FontFamily, Math.Max(7f, numPt + 1f), FontStyle.Bold);
        }
        finally
        {
            // 先建新再释放旧：绘制中途切换字体不会拿到已释放对象
            try { oldNum?.Dispose(); } catch { }
            try { oldDim?.Dispose(); } catch { }
            try { oldTip?.Dispose(); } catch { }
        }
    }

    /// <summary>尺寸变化：重建字体 + 重绘。</summary>
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        EnsureFonts();
        Invalidate();
    }

    /// <summary>宿主字体变化：按新字族重建数字字体。</summary>
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        _fontSide = -1f;
        EnsureFonts();
        Invalidate();
    }

    // =====================================================================
    // 绘制
    // =====================================================================

    protected override void OnPaint(PaintEventArgs e)
    {
        if (!CanDraw || _fontNum == null || _fontNumDim == null || _fontTip == null) return;

        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        // 自绘控件红线：先铺宿主底色，不依赖父容器透明透传
        using (var back = new SolidBrush(BackColor))
        {
            g.FillRectangle(back, ClientRectangle);
        }

        KxDialMetrics m = KxClockDialCore.Metrics(Width, Height);
        float cx = (float)KxDialMetrics.CenterX(Width);
        float cy = (float)KxDialMetrics.CenterY(Height);

        DrawFace(g, cx, cy, (float)m.Radius);
        DrawTracks(g, cx, cy, m);
        DrawSelectedArc(g, cx, cy, m);
        DrawNumbers(g, cx, cy, m);
        DrawHand(g, cx, cy, m);
    }

    /// <summary>表盘底：径向渐变圆（浅色白→淡蓝，深色深蓝灰），带一圈细边。</summary>
    private void DrawFace(Graphics g, float cx, float cy, float r)
    {
        using (var path = new GraphicsPath())
        {
            path.AddEllipse(cx - r, cy - r, r * 2f, r * 2f);
            using (var brush = new PathGradientBrush(path))
            {
                brush.CenterColor = _faceCenter;
                brush.SurroundColors = new[] { _faceEdge };
                g.FillPath(brush, path);
            }
        }
        using (var pen = new Pen(_track, 1f))
        {
            g.DrawEllipse(pen, cx - r, cy - r, r * 2f, r * 2f);
        }
    }

    /// <summary>轨道环：小时模式画内外两条（当前值那条更实），分钟模式只画外环。</summary>
    private void DrawTracks(Graphics g, float cx, float cy, KxDialMetrics m)
    {
        if (_mode == KxDialMode.Minute)
        {
            DrawTrackRing(g, cx, cy, (float)m.RingOuter, 1f);
            return;
        }

        bool hourOuter = KxClockDialCore.IsOuterRingValue(_hour, _mode);
        DrawTrackRing(g, cx, cy, (float)m.RingOuter, hourOuter ? 1f : (float)KxClockDialCore.TrackDimAlpha);
        DrawTrackRing(g, cx, cy, (float)m.RingInner, hourOuter ? (float)KxClockDialCore.TrackDimAlpha : 1f);
    }

    /// <summary>画一条轨道环（alpha 用于弱化非当前环）。</summary>
    private void DrawTrackRing(Graphics g, float cx, float cy, float rr, float alpha)
    {
        if (rr <= 8f) return;
        int a = (int)(255 * Math.Max(0f, Math.Min(1f, alpha)));
        using (var pen = new Pen(Color.FromArgb(a, _track), 4f))
        {
            g.DrawEllipse(pen, cx - rr, cy - rr, rr * 2f, rr * 2f);
        }
    }

    /// <summary>已选弧：从 12 点顺时针画到当前值（品牌色粗线 + 圆头）。</summary>
    private void DrawSelectedArc(Graphics g, float cx, float cy, KxDialMetrics m)
    {
        float sweep = _displayAngle;
        if (sweep <= 0.4f) return;    // 值为 0 时不画（否则会画成一个点）

        float rr = (float)KxClockDialCore.RingForValue(CurrentValue, _mode, m);
        if (rr <= 8f) return;

        using (var pen = new Pen(_accent, (float)KxClockDialCore.ArcThickness))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            // GDI 角度：0 = 3 点方向、顺时针；表盘 12 点 = -90°
            g.DrawArc(pen, cx - rr, cy - rr, rr * 2f, rr * 2f, -90f, sweep);
        }
    }

    /// <summary>
    /// 画数字（视野里永远只有 12 个）：
    /// <para>小时模式 = 当前那一环显示数字，另一环只画小圆点占位；</para>
    /// <para>分钟模式 = 单环 + 60 根刻度，每 5 分一个数字。</para>
    /// <para>当前值位置由指针尖端的圆泡负责显示，这里跳过，避免数字和圆泡叠在一起。</para>
    /// </summary>
    private void DrawNumbers(Graphics g, float cx, float cy, KxDialMetrics m)
    {
        int current = CurrentValue;

        if (_mode == KxDialMode.Minute)
        {
            // 60 根刻度：每 5 分一根长刻度（与数字对齐），其余短刻度
            for (int i = 0; i < KxClockDialCore.MinuteTicks; i++)
            {
                float ang = i / (float)KxClockDialCore.MinuteTicks * 360f;
                bool major = i % 5 == 0;
                float rad = (float)KxClockDialCore.AngleToRadians(ang);
                float cos = (float)Math.Cos(rad);
                float sin = (float)Math.Sin(rad);
                float len = (float)(major ? KxClockDialCore.TickMajorLength : KxClockDialCore.TickMinorLength);
                float r1 = (float)m.RingOuter + (float)KxClockDialCore.TickGap;
                using (var pen = new Pen(Color.FromArgb(major ? 130 : 65, _numDim), major ? 1.5f : 1f))
                {
                    g.DrawLine(pen,
                        cx + r1 * cos, cy + r1 * sin,
                        cx + (r1 - len) * cos, cy + (r1 - len) * sin);
                }
            }

            // 每 5 分的数字（12 个）
            for (int i = 0; i < KxClockDialCore.MinuteTicks; i += 5)
            {
                if (i == current) continue;      // 圆泡已显示
                float rad = (float)KxClockDialCore.AngleToRadians(i / (float)KxClockDialCore.MinuteTicks * 360f);
                float tx = cx + (float)m.RingOuter * (float)Math.Cos(rad);
                float ty = cy + (float)m.RingOuter * (float)Math.Sin(rad);
                using (var brush = new SolidBrush(_numActive))
                {
                    g.DrawString(i.ToString(), _fontNum, brush, tx, ty, _sfCenter);
                }
            }
            return;
        }

        // ── 小时模式：只给"当前那一环"画数字，另一环画小圆点 ──
        bool outerActive = KxClockDialCore.IsOuterRingValue(current, _mode);
        for (int ring = 0; ring < 2; ring++)
        {
            bool isOuterRing = ring == 0;
            float rr = (float)(isOuterRing ? m.RingOuter : m.RingInner);
            bool active = isOuterRing == outerActive;

            for (int i = 0; i < KxClockDialCore.HourPositions; i++)
            {
                float rad = (float)KxClockDialCore.AngleToRadians(i / (float)KxClockDialCore.HourPositions * 360f);
                float cos = (float)Math.Cos(rad);
                float sin = (float)Math.Sin(rad);

                if (!active)
                {
                    // 非当前环：只画一个小圆点占位（不画数字 → 视野里只有 12 个数字）
                    float dx = cx + rr * cos;
                    float dy = cy + rr * sin;
                    float dot = (float)KxClockDialCore.DimDotRadius;
                    using (var brush = new SolidBrush(Color.FromArgb(KxClockDialCore.DimDotAlpha, _numDim)))
                    {
                        g.FillEllipse(brush, dx - dot, dy - dot, dot * 2f, dot * 2f);
                    }
                    continue;
                }

                // 当前环：刻度 + 数字
                bool major = i % 3 == 0;
                float len = (float)(major ? KxClockDialCore.TickMajorLength : KxClockDialCore.TickMinorLength);
                float r1 = rr + (float)KxClockDialCore.TickGap;
                using (var pen = new Pen(Color.FromArgb(major ? 130 : 65, _numDim), major ? 1.5f : 1f))
                {
                    g.DrawLine(pen,
                        cx + r1 * cos, cy + r1 * sin,
                        cx + (r1 - len) * cos, cy + (r1 - len) * sin);
                }

                int value = isOuterRing ? i + 12 : i;
                if (value == current) continue;      // 圆泡已显示

                float tx = cx + rr * cos;
                float ty = cy + rr * sin;
                using (var brush = new SolidBrush(_numActive))
                {
                    g.DrawString(value.ToString(), _fontNum, brush, tx, ty, _sfCenter);
                }
            }
        }
    }

    /// <summary>指针：中心 → 当前值的一条细线 + 尖端圆泡（白色数字）+ 中心小圆点。</summary>
    private void DrawHand(Graphics g, float cx, float cy, KxDialMetrics m)
    {
        float rr = (float)KxClockDialCore.RingForValue(CurrentValue, _mode, m);
        float ang = _displayAngle;
        float rad = (float)KxClockDialCore.AngleToRadians(ang);
        float tx = cx + rr * (float)Math.Cos(rad);
        float ty = cy + rr * (float)Math.Sin(rad);

        using (var pen = new Pen(_accent, (float)KxClockDialCore.HandThickness))
        {
            g.DrawLine(pen, cx, cy, tx, ty);
        }

        // 尖端圆泡：直径 30（能放下两位数粗体）
        float bubble = (float)KxClockDialCore.BubbleRadius;
        using (var brush = new SolidBrush(_accent))
        {
            g.FillEllipse(brush, tx - bubble, ty - bubble, bubble * 2f, bubble * 2f);
        }
        using (var brush = new SolidBrush(Color.White))
        {
            g.DrawString(CurrentValue.ToString(), _fontTip, brush, tx, ty, _sfCenter);
        }

        // 中心小圆点（指针的转轴）
        float dot = (float)KxClockDialCore.CenterDotRadius;
        using (var brush = new SolidBrush(_accent))
        {
            g.FillEllipse(brush, cx - dot, cy - dot, dot * 2f, dot * 2f);
        }
    }

    // =====================================================================
    // 状态同步 / 动画
    // =====================================================================

    /// <summary>当前模式对应的值（时 or 分）。</summary>
    private int CurrentValue
    {
        get { return _mode == KxDialMode.Hour ? _hour : _minute; }
    }

    /// <summary>把目标角同步到当前值；<paramref name="animate"/> 决定是否平滑过渡。</summary>
    private void SyncTargetAngle(bool animate)
    {
        _targetAngle = KxClockDialCore.ValueToAngle(CurrentValue, _mode);
        if (!animate)
        {
            _displayAngle = _targetAngle;
            return;
        }
        EnsureAnimating();
    }

    /// <summary>确保动画定时器在跑（只在需要过渡时启动，空闲时不占 CPU）。</summary>
    private void EnsureAnimating()
    {
        if (_animTimer.Enabled) return;
        _lastTick = Environment.TickCount;
        _animTimer.Start();
    }

    /// <summary>每帧把显示角向目标角靠拢（指数缓动，算法在共享内核）。</summary>
    private void OnAnimTick(object? sender, EventArgs e)
    {
        if (IsDisposed || !Visible)
        {
            _animTimer.Stop();
            return;
        }

        int now = Environment.TickCount;
        double dt = Math.Min(0.1, (now - _lastTick) / 1000.0);
        _lastTick = now;
        if (dt <= 0) return;

        if (KxClockDialCore.IsAngleSettled(_displayAngle, _targetAngle))
        {
            _displayAngle = _targetAngle;
            _animTimer.Stop();
            Invalidate();
            return;
        }

        _displayAngle = KxClockDialCore.StepAngle(_displayAngle, _targetAngle, dt);
        Invalidate();
    }

    private void RaiseValueChanged()
    {
        EventHandler? h = ValueChanged;
        if (h == null) return;
        try { h(this, EventArgs.Empty); }
        catch { /* 宿主回调异常不阻断转盘绘制 */ }
    }

    // =====================================================================
    // 鼠标 / 键盘
    // =====================================================================

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Focus();
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;

        _dragging = true;
        Capture = true;
        _animTimer.Stop();      // 拖动时直接跟手，不要动画抢角度
        ApplyPoint(e.Location);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;
        ApplyPoint(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging) return;
        _dragging = false;
        Capture = false;
        // 松手后把指针平滑吸到"吸附后的值"上（值本身在 ApplyPoint 里已就近取整）
        SyncTargetAngle(true);
    }

    /// <summary>把鼠标位置换算成值并写回（拖动/单击共用）。</summary>
    private void ApplyPoint(Point p)
    {
        KxDialMetrics m = KxClockDialCore.Metrics(Width, Height);
        float cx = (float)KxDialMetrics.CenterX(Width);
        float cy = (float)KxDialMetrics.CenterY(Height);
        float dx = p.X - cx;
        float dy = p.Y - cy;
        float dist = (float)Math.Sqrt(dx * dx + dy * dy);

        int v = KxClockDialCore.HitTestValue(dx, dy, dist, m.RingMid, _mode);

        if (_mode == KxDialMode.Hour)
        {
            if (v == _hour)
            {
                _displayAngle = KxClockDialCore.ValueToAngle(v, _mode);
                Invalidate();
                return;
            }
            _hour = v;
        }
        else
        {
            if (v == _minute)
            {
                _displayAngle = KxClockDialCore.ValueToAngle(v, _mode);
                Invalidate();
                return;
            }
            _minute = v;
        }

        _displayAngle = KxClockDialCore.ValueToAngle(v, _mode);   // 拖动时指针精确跟手
        Invalidate();
        RaiseValueChanged();
    }

    protected override bool IsInputKey(Keys keyData)
    {
        // 方向键默认被 WinForms 当"焦点导航"吃掉，必须声明为输入键才能收到
        switch (keyData & Keys.KeyCode)
        {
            case Keys.Left:
            case Keys.Right:
            case Keys.Up:
            case Keys.Down:
                return true;
        }
        return base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int dir = 0;
        switch (e.KeyCode)
        {
            case Keys.Left:
            case Keys.Down:
                dir = -1;
                break;
            case Keys.Right:
            case Keys.Up:
                dir = 1;
                break;
        }
        if (dir == 0) return;

        e.Handled = true;
        if (_mode == KxDialMode.Hour) Hour = KxClockDialCore.StepValue(_hour, dir, _mode);
        else Minute = KxClockDialCore.StepValue(_minute, dir, _mode);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_themeHooked)
            {
                _themeHooked = false;
                try { KxThemeTokens.Changed -= OnThemeTokensChanged; } catch { }
            }
            try { _animTimer.Stop(); _animTimer.Dispose(); } catch { }
            try { _fontNum?.Dispose(); } catch { }
            try { _fontNumDim?.Dispose(); } catch { }
            try { _fontTip?.Dispose(); } catch { }
            try { _sfCenter.Dispose(); } catch { }
            _fontNum = null;
            _fontNumDim = null;
            _fontTip = null;
        }
        base.Dispose(disposing);
    }
}
