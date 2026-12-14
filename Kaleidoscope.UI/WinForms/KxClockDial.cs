// =========================================================================
// KxClockDial：WinForms 时钟表盘（V1.12.0 按"真实钟表"重做，与 WPF 版同源）
//
// 【干什么】圆形盘面 + 一组 1~12 数字 + 60 根刻度 + 长短两根指针：
//   · 时针（短粗）与分针（长细）**同时显示**，用户直接拖任意一根；
//   · 按下时先选针（角度更近者优先，两针重合时内圈选时针、外圈选分针）；
//   · 拖动时针跨 12 点自动翻转上午/下午，转两圈到次日（Hour 临时越界，
//     由宿主换算日期，见 Shared/KxClockDialCore.cs 的数据模型说明）；
//   · 分针转一圈小时跟着 +1（真实钟表行为）。
//
// 【和 WPF 版的关系】两个类名相同（各自命名空间下），几何/角度/选针/拖动
//   换算全部来自 `Shared/KxClockDialCore.cs`（两栈链接同一份源文件）。
//   本类只负责 GDI+ 绘制与鼠标键盘事件；**不要在平台层另写一套算法**。
//
// 【怎么接】
//     var dial = new KxClockDial { Hour = 14, Minute = 30 };
//     dial.ValueChanged += (s, e) => { /* 读 dial.Hour / dial.Minute */ };
//     dial.HandDragCompleted += (s, e) => { /* dial.Hour %= 24，日期已由宿主加过 */ };
//   通常不需要直接用：日期时间选择器 `KxDateTimePicker` 已经把它包在卡片里。
//   颜色默认取 `KxThemeTokens`（跟宿主换肤），也可逐个显式覆盖。
//
// 【线程】UI 线程构造与使用；Dispose 时退订主题并释放字体。
// =========================================================================

using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 时钟表盘（WinForms 版）：单环 1~12 + 60 刻度 + 长短双针，直接拖动选时间。
/// <para>几何/选针/拖动换算全部走 <see cref="KxClockDialCore"/>（与 WPF 同源）。</para>
/// </summary>
[ToolboxItem(false)]
public sealed class KxClockDial : Control
{
    // ── 值 ──
    private int _hour;
    private int _minute;

    // ── 拖动状态 ──
    private KxHand _dragHand = KxHand.Hour;
    private bool _dragging;
    private double _lastAngle;
    private double _accumDegrees;
    private int _dragStartHour;
    private int _dragStartMinute;
    private bool _suppressValueChanged;

    // ── 字体（按表盘尺寸重建；Dispose 释放） ──
    private Font? _fontNum;
    private Font? _fontNumActive;
    private float _fontSide = -1f;
    private readonly StringFormat _sfCenter;

    // ── 主题缓存 ──
    private bool _themeHooked;
    private Color _accent;
    private Color _faceCenter;
    private Color _faceEdge;
    private Color _track;
    private Color _numActive;

    /// <summary>主色（两根指针 / 中心轴 / 当前小时数字）。为 null 时取主题 Accent。</summary>
    public Color? AccentColor { get; set; }

    /// <summary>表盘中心色。为 null 时按深浅主题取默认值。</summary>
    public Color? FaceCenterColor { get; set; }

    /// <summary>表盘边缘色。为 null 时按深浅主题取默认值。</summary>
    public Color? FaceEdgeColor { get; set; }

    /// <summary>外圈描边 / 刻度颜色。为 null 时按深浅主题取默认值。</summary>
    public Color? TrackColor { get; set; }

    /// <summary>数字颜色（非当前小时）。为 null 时按深浅主题取默认值。</summary>
    public Color? NumberColor { get; set; }

    /// <summary>
    /// 当前小时（24 小时制）。
    /// <para>【允许越界】拖动时针跨过 24 圈时会出现 25、26…，表示"明天 1 点、2 点"；
    /// 宿主按 <see cref="KxClockDialCore.FloorDiv"/> 换算日期增量，拖动结束后归一化。</para>
    /// </summary>
    [Category("Kx"), Description("当前小时（24 小时制；拖动跨日时临时越界，由宿主归一化）。")]
    public int Hour
    {
        get { return _hour; }
        set
        {
            if (value == _hour) return;
            _hour = value;
            Invalidate();
            RaiseValueChanged();
        }
    }

    /// <summary>当前分钟（0~59，赋值会回绕）。</summary>
    [Category("Kx"), Description("当前分钟（0~59）。")]
    public int Minute
    {
        get { return _minute; }
        set
        {
            int v = KxClockDialCore.WrapMinute(value);
            if (v == _minute) return;
            _minute = v;
            Invalidate();
            RaiseValueChanged();
        }
    }

    /// <summary>值变化（拖动 / 键盘 / 属性赋值都会触发；一次拖动内可能触发多次）。</summary>
    public event EventHandler? ValueChanged;

    /// <summary>
    /// 一次拖动结束（松手）。
    /// <para>宿主收到后应把越界的 <see cref="Hour"/> 归一化（% 24），
    /// 因为跨出的天数已经通过 FloorDiv 加到日期上了。</para>
    /// </summary>
    public event EventHandler? HandDragCompleted;

    /// <summary>构造：自绘 + 双缓冲 + 主题订阅。</summary>
    public KxClockDial()
    {
        SetStyle(ControlStyles.UserPaint
                 | ControlStyles.AllPaintingInWmPaint
                 | ControlStyles.OptimizedDoubleBuffer
                 | ControlStyles.ResizeRedraw
                 | ControlStyles.Selectable, true);
        TabStop = true;
        Cursor = Cursors.Hand;

        _sfCenter = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
        };

        RefreshTheme();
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
        }
        else
        {
            _faceCenter = FaceCenterColor ?? Color.White;
            _faceEdge = FaceEdgeColor ?? Color.FromArgb(238, 245, 252);
            _track = TrackColor ?? Color.FromArgb(226, 236, 246);
            _numActive = NumberColor ?? Color.FromArgb(38, 56, 76);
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
    // 字体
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
        Font? oldActive = _fontNumActive;
        try
        {
            _fontNum = new Font(Font.FontFamily, numPt, FontStyle.Regular);
            _fontNumActive = new Font(Font.FontFamily, numPt, FontStyle.Bold);
        }
        finally
        {
            // 先建新再释放旧：绘制中途切换字体不会拿到已释放对象
            try { oldNum?.Dispose(); } catch { }
            try { oldActive?.Dispose(); } catch { }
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
        if (!CanDraw || _fontNum == null || _fontNumActive == null) return;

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
        DrawTicks(g, cx, cy, m);
        DrawNumbers(g, cx, cy, m);
        DrawHands(g, cx, cy, m);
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

    /// <summary>60 根刻度：每 5 分（整点）一根长刻度，其余短刻度。</summary>
    private void DrawTicks(Graphics g, float cx, float cy, KxDialMetrics m)
    {
        float inner = (float)(m.Radius * KxClockDialCore.TickInnerRatio);

        for (int i = 0; i < KxClockDialCore.MinuteTicks; i++)
        {
            bool major = i % 5 == 0;
            float outer = (float)(m.Radius * (major
                ? KxClockDialCore.TickMajorOuterRatio
                : KxClockDialCore.TickMinorOuterRatio));

            float ang = i / (float)KxClockDialCore.MinuteTicks * 360f;
            float rad = (float)KxClockDialCore.AngleToRadians(ang);
            float cos = (float)Math.Cos(rad);
            float sin = (float)Math.Sin(rad);

            int alpha = major ? 242 : 140;
            using (var pen = new Pen(Color.FromArgb(alpha, _track), major ? 1.6f : 1f))
            {
                g.DrawLine(pen, cx + inner * cos, cy + inner * sin,
                    cx + outer * cos, cy + outer * sin);
            }
        }
    }

    /// <summary>
    /// 画数字：只有一组 1~12（12 在正上方），当前小时用主色加粗，
    /// 其余用正文色常规字重——一眼能对上"现在选的是几点"。
    /// </summary>
    private void DrawNumbers(Graphics g, float cx, float cy, KxDialMetrics m)
    {
        float radius = (float)m.NumberRadius;

        int currentHour12 = KxClockDialCore.Mod(_hour, 12);
        if (currentHour12 == 0) currentHour12 = 12;

        for (int n = 1; n <= KxClockDialCore.HourPositions; n++)
        {
            float ang = n / (float)KxClockDialCore.HourPositions * 360f;
            float rad = (float)KxClockDialCore.AngleToRadians(ang);
            float tx = cx + radius * (float)Math.Cos(rad);
            float ty = cy + radius * (float)Math.Sin(rad);

            bool active = n == currentHour12;
            using (var brush = new SolidBrush(active ? _accent : _numActive))
            {
                g.DrawString(n.ToString(), active ? _fontNumActive! : _fontNum!,
                    brush, tx, ty, _sfCenter);
            }
        }
    }

    /// <summary>长短双针 + 中心轴；正在拖的那根在针尖加一个实心小圆点。</summary>
    private void DrawHands(Graphics g, float cx, float cy, KxDialMetrics m)
    {
        float tail = (float)(m.Radius * KxClockDialCore.HandTailRatio);

        // 先画时针（短粗）再画分针（长细）：分针压在时针上方，与真实钟表层次一致
        DrawHand(g, cx, cy, KxClockDialCore.HourAngle(_hour, _minute),
            (float)m.HourHandLength, (float)KxClockDialCore.HourHandWidth, true, tail);
        DrawHand(g, cx, cy, KxClockDialCore.MinuteAngle(_minute),
            (float)m.MinuteHandLength, (float)KxClockDialCore.MinuteHandWidth, false, tail);

        // 中心轴：主色圆点 + 表盘底色小点，做出"轴心"层次
        float dot = (float)KxClockDialCore.CenterDotRadius;
        using (var brush = new SolidBrush(_accent))
        {
            g.FillEllipse(brush, cx - dot, cy - dot, dot * 2f, dot * 2f);
        }
        float pin = (float)KxClockDialCore.CenterPinRadius;
        using (var brush = new SolidBrush(_faceCenter))
        {
            g.FillEllipse(brush, cx - pin, cy - pin, pin * 2f, pin * 2f);
        }
    }

    /// <summary>画一根指针（含反向短尾）；拖动中的那根在针尖加高亮圆点。</summary>
    private void DrawHand(Graphics g, float cx, float cy, double angle,
        float length, float width, bool isHour, float tail)
    {
        float rad = (float)KxClockDialCore.AngleToRadians(angle);
        float cos = (float)Math.Cos(rad);
        float sin = (float)Math.Sin(rad);

        using (var pen = new Pen(_accent, width))
        {
            pen.StartCap = LineCap.Round;
            pen.EndCap = LineCap.Round;
            g.DrawLine(pen, cx - tail * cos, cy - tail * sin,
                cx + length * cos, cy + length * sin);
        }

        if (_dragging && ((_dragHand == KxHand.Hour) == isHour))
        {
            float tipX = cx + length * cos;
            float tipY = cy + length * sin;
            float d = (float)KxClockDialCore.DragTipDotRadius;
            using (var brush = new SolidBrush(_accent))
            {
                g.FillEllipse(brush, tipX - d, tipY - d, d * 2f, d * 2f);
            }
        }
    }

    private void RaiseValueChanged()
    {
        if (_suppressValueChanged) return;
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
        if (e.Button != MouseButtons.Left || _dragging) return;

        KxDialMetrics m = KxClockDialCore.Metrics(Width, Height);
        float cx = (float)KxDialMetrics.CenterX(Width);
        float cy = (float)KxDialMetrics.CenterY(Height);
        float dx = e.X - cx;
        float dy = e.Y - cy;
        float dist = (float)Math.Sqrt(dx * dx + dy * dy);
        float ratio = m.Radius <= 0 ? 0f : (float)(dist / m.Radius);

        // 先选针，再开始累计（按下本身不改值 → 防止误点改时间）
        double angle = KxClockDialCore.AngleOf(dx, dy);
        _dragHand = KxClockDialCore.PickHand(angle,
            KxClockDialCore.HourAngle(_hour, _minute),
            KxClockDialCore.MinuteAngle(_minute),
            ratio);
        _dragStartHour = _hour;
        _dragStartMinute = _minute;
        _lastAngle = angle;
        _accumDegrees = 0;
        _dragging = true;
        Capture = true;
        Invalidate();   // 让"正在拖的那根针"立刻出现针尖高亮
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;

        float cx = (float)KxDialMetrics.CenterX(Width);
        float cy = (float)KxDialMetrics.CenterY(Height);
        double angle = KxClockDialCore.AngleOf(e.X - cx, e.Y - cy);

        // 逐帧累计（归一化后的增量），这样才能连续转多圈
        _accumDegrees += KxClockDialCore.NormalizeDelta(angle - _lastAngle);
        _lastAngle = angle;
        ApplyDrag();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging) return;
        _dragging = false;
        Capture = false;
        Invalidate();
        HandDragCompleted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>按累计角度把值写回（时针只改时，分针转圈会带着小时走）。</summary>
    private void ApplyDrag()
    {
        _suppressValueChanged = true;
        try
        {
            if (_dragHand == KxHand.Hour)
            {
                _hour = KxClockDialCore.HourFromDrag(_dragStartHour, _accumDegrees);
            }
            else
            {
                KxClockDialCore.TimeFromMinuteDrag(_dragStartHour, _dragStartMinute,
                    _accumDegrees, out int h, out int mn);
                _hour = h;
                _minute = mn;
            }
        }
        finally
        {
            _suppressValueChanged = false;
        }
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
        switch (e.KeyCode)
        {
            case Keys.Up:
                Hour = KxClockDialCore.Mod(_hour + 1, 24);
                break;
            case Keys.Down:
                Hour = KxClockDialCore.Mod(_hour - 1, 24);
                break;
            case Keys.Right:
                Minute = KxClockDialCore.WrapMinute(_minute + 1);
                break;
            case Keys.Left:
                Minute = KxClockDialCore.WrapMinute(_minute - 1);
                break;
            default:
                return;
        }
        e.Handled = true;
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
            try { _fontNum?.Dispose(); } catch { }
            try { _fontNumActive?.Dispose(); } catch { }
            try { _sfCenter.Dispose(); } catch { }
            _fontNum = null;
            _fontNumActive = null;
        }
        base.Dispose(disposing);
    }
}
