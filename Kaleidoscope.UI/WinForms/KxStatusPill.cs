// =========================================================================
// KxStatusPill：语义状态胶囊（V1.5.0 新增，自宿主 HJVision ThemeStatusPill 下沉）
//
// 【干什么】画一枚"圆点 + 文字"的胶囊形状态徽标（如"● 运行中"/"● 通讯异常"）：
//   ① 胶囊底 = 语义弱底色（深色档带 Alpha 的实底，浅色档软底）；
//   ② 1px 同语义描边（比底色再亮半档的 hairline，视觉上"抠"出边界）；
//   ③ 左侧语义圆点 + 同语义文字，文字超宽自动省略号；
//   ④ 宽度随文本自动量算（可设上限，配合宿主 Tooltip 悬停看全文）。
//
// 【为什么必须自绘，而不是 Label + Region】
//   ① Region 是 1-bit 硬裁：圆角弧会变成阶梯锯齿（实测），自绘走 GDI+ AntiAlias 才平滑；
//   ② 状态胶囊的四角必须与宿主背景完全同色——Label 不支持透明背景时四角是直角色块；
//   ③ 呼吸点/文字要跟底色"同语义成对"换色，自绘才能一次画完。
//
// 【两种四角处理配方（重要，选错会很难看）】
//   · 配方 A（默认，PillOverImage=false）：OnPaintBackground 沿父链找第一个不透明底色
//     （KxThemeTokens.ResolveOpaqueBackColor）平铺四角 → 与纯色面板/卡片完美融合。
//   · 配方 B（PillOverImage=true）：把窗口 Region 裁成胶囊轮廓，圆角外像素由 Windows
//     直接透出 Z 序下方兄弟控件的实时画面（CogRecordDisplay 等）——用于"胶囊叠在动态
//     相机图像上"的场合。默认配方 A 铺父色会在深色画面上绕出一圈浅色 halo，非常扎眼。
//
// 【怎么接】
//     var pill = new KxStatusPill { Location = new Point(12, 8) };
//     pill.SetState(KxStatusKind.Ok, "运行中");
//     pill.SetState(KxStatusKind.Ng, "通讯异常", 240);   // 第三参 = 宽度上限
//     pill.PillOverImage = true;                        // 叠在实时图像上时
//   SetState 会按文本自动量宽/改高（PillHeight），并在同一帧强制重画。
//
// 【换肤】句柄存活期间订阅 KxThemeTokens.Changed（句柄销毁即退订，不留静态引用）——
//   换肤后自动重绘，调用方零操心。
//
// 【线程】UI 线程构造与使用（WinForms 常规纪律）。
// =========================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 语义状态胶囊（圆点 + 文字，自动量宽）。颜色只走 <see cref="KxThemeTokens"/> 语义键。
/// </summary>
public sealed class KxStatusPill : Control
{
    // ---- 状态 ----
    private KxStatusKind _kind = KxStatusKind.Muted;
    private string _text = "";

    /// <summary>宽度上限（长文本截断 + 省略号，全文走 Tooltip；防试灯长句把状态行拉爆）。</summary>
    private int _maxWidth = 420;

    /// <summary>叠图模式开关（见 <see cref="PillOverImage"/>）。</summary>
    private bool _pillOverImage;

    /// <summary>胶囊高度（默认 22，与常规状态行一致；大胶囊页可设 24~36，绘制按 Height 相对布局）。</summary>
    private int _pillHeight = 22;

    /// <summary>
    /// 胶囊高度（默认 22，与常规状态行一致；大胶囊页可设 24~36，绘制按 Height 相对布局）。
    /// <para>设值会按当前文本重排尺寸（不用再调一次 SetState）。</para>
    /// </summary>
    public int PillHeight
    {
        get { return _pillHeight; }
        set
        {
            int v = Math.Max(12, value);
            if (_pillHeight == v) return;
            _pillHeight = v;
            Size = Measure();
            Invalidate();
        }
    }

    /// <summary>
    /// 叠在动态图像父背景（相机实时画面 / CogRecordDisplay 等）上时设 true。
    /// <para>true = 配方 B：Region 硬裁胶囊轮廓，四角透出下层实时画面；
    /// false（默认）= 配方 A：四角铺父链第一个不透明底色，适合纯色面板/卡片。</para>
    /// </summary>
    public bool PillOverImage
    {
        get { return _pillOverImage; }
        set
        {
            if (_pillOverImage == value) return;
            _pillOverImage = value;
            ApplyPillRegion();
            Invalidate();
        }
    }

    /// <summary>构造：自绘 + 双缓冲 + 默认尺寸。</summary>
    public KxStatusPill()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
            | ControlStyles.ResizeRedraw, true);
        Font = new Font("微软雅黑", 9F);
        // 底色不设 Transparent（未开 SupportsTransparentBackColor 的控件设透明即抛
        // ArgumentException）——四角由 OnPaintBackground 自铺父底等效伪透明。
        try
        {
            typeof(Control).GetProperty("DoubleBuffered",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                ?.SetValue(this, true, null);
        }
        catch { /* 反射失败退化为不双缓冲，仅闪烁风险 */ }
        Size = new Size(96, 22);
    }

    /// <summary>
    /// 改语义档 + 文本（幂等；自动按文本重算宽度，超 <see cref="_maxWidth"/> 截断；
    /// Update 强制同步重画——打开窗体瞬间状态行即终态，不等消息队列排队）。
    /// </summary>
    /// <param name="kind">状态语义档（灰/绿/黄/红）。</param>
    /// <param name="text">显示文本（null 按空串处理）。</param>
    public void SetState(KxStatusKind kind, string? text)
    {
        _kind = kind;
        _text = text ?? "";
        Size = Measure();
        try { Invalidate(); Update(); } catch { /* 窗口销毁瞬间可能抛，忽略 */ }
    }

    /// <summary>改语义档 + 文本 + 宽度上限（窄格用；全文配合 Tooltip 悬停看）。</summary>
    /// <param name="kind">状态语义档。</param>
    /// <param name="text">显示文本。</param>
    /// <param name="maxWidth">宽度上限（px，内部钳到 ≥80）。</param>
    public void SetState(KxStatusKind kind, string? text, int maxWidth)
    {
        _maxWidth = Math.Max(80, maxWidth);
        SetState(kind, text);
    }

    /// <summary>当前显示文本（调用方读状态原文复述进弹窗/日志用）。</summary>
    public string GetStateText() { return _text; }

    /// <summary>当前语义档（供探针/宿主判态用）。</summary>
    public KxStatusKind StateKind { get { return _kind; } }

    /// <summary>按文本量宽（padL8 + 点 7 + 间距 6 + 文本 + padR10；超上限取上限）。</summary>
    private Size Measure()
    {
        try
        {
            int h = _pillHeight <= 0 ? 22 : _pillHeight;
            // 用默认 flags 测量（含 TextRenderer 的 padding），与 DrawText 口径一致；
            // 之前用 NoPadding 测量会比实际绘制窄 6~10px，长文本在右侧被莫名省略。
            Size ts = TextRenderer.MeasureText(_text, Font, Size.Empty, TextFormatFlags.SingleLine);
            return new Size(Math.Min(8 + 7 + 6 + ts.Width + 10, _maxWidth), h);
        }
        catch { return new Size(96, Math.Max(22, PillHeight)); }
    }

    /// <summary>
    /// 按 <see cref="PillOverImage"/> 重建窗口 Region（设值/尺寸变化都要走）。
    /// 用与 OnPaint 同源的 KxRoundPath 全胶囊路径（半圆分支，免疫四段 90° 弧自重叠退化）；
    /// 超出控件边界的部分被窗口矩形自然裁掉，无需手工钳制。
    /// </summary>
    private void ApplyPillRegion()
    {
        Region? old = null;
        try
        {
            old = Region;
            if (!_pillOverImage || Width <= 0 || Height <= 0)
            {
                Region = null;   // 回默认矩形 Region（配方 A 不裁）
            }
            else
            {
                using (GraphicsPath p = KxRoundPath.RoundRect(Width - 1, Height - 1, (Height - 1) / 2))
                {
                    Region = new Region(p);
                }
            }
        }
        catch { /* Region 失败退回配方 A 形态，不反噬 UI 线程 */ }
        if (old != null) old.Dispose();
    }

    /// <summary>尺寸变化后重建 Region（SetState 改宽也会经这里）。</summary>
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        ApplyPillRegion();
        // 同上：Region 差集失效区不够，外部 Scale 后文字会被裁（V1.8.1）。
        Invalidate();
    }

    /// <summary>句柄创建：订阅主题变更（句柄期订阅 = 不留静态引用）。</summary>
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        KxThemeTokens.Changed += OnThemeTokensChanged;
    }

    /// <summary>句柄销毁：退订（先退订再走基类）。</summary>
    protected override void OnHandleDestroyed(EventArgs e)
    {
        KxThemeTokens.Changed -= OnThemeTokensChanged;
        base.OnHandleDestroyed(e);
    }

    /// <summary>主题变更 → 重绘（颜色在 OnPaint 实时读，无需缓存）。</summary>
    private void OnThemeTokensChanged(object? sender, EventArgs e)
    {
        if (IsDisposed) return;
        Invalidate();
    }

    /// <summary>
    /// 铺胶囊四角底（配方 A/B 的分界，详见类头）：
    /// 【配方 A（默认）】铺父链第一个不透明底色，四角与宿主同色。
    /// 【配方 B（PillOverImage=true）】Region 已把圆角外像素让给 Z 序下方的实时画面，
    /// 只有 Region 内、OnPaint 圆角路径外的 1px 环带（AA 缓冲月牙）会露这里铺的底——
    /// 铺胶囊自身弱底色（同色系无感），铺父底色会在图像上绕一圈父色 halo。
    /// </summary>
    protected override void OnPaintBackground(PaintEventArgs e)
    {
        try
        {
            Color bg = _pillOverImage
                ? KxThemeTokens.GetStatusDim(_kind)
                : KxThemeTokens.ResolveOpaqueBackColor(Parent, KxThemeTokens.Get(KxToken.FormBg));
            using (SolidBrush bb = new SolidBrush(bg))
                e.Graphics.FillRectangle(bb, ClientRectangle);
        }
        catch { /* 铺底失败不反噬 UI 线程 */ }
    }

    /// <summary>绘制：胶囊底 + 1px 弱描边 + 语义圆点 + 省略号文字。</summary>
    protected override void OnPaint(PaintEventArgs e)
    {
        try
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            // 四角底已由 OnPaintBackground 铺好，这里只画圆角胶囊。
            // 全胶囊走 KxRoundPath 的半圆分支（四段 90° 弧在 d==高 时 FillPath 会退化成实心矩形）。
            // 【配方 B】绘制路径内缩 1px：Region 边缘是 1-bit 硬裁剪，贴边画的 AA 半像素会被
            // 裁成阶梯锯齿；内缩后 AA 完整落在 Region 内，外圈 1px 月牙由背景弱底垫色。
            Rectangle r;
            int rad;
            if (_pillOverImage)
            {
                r = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
                rad = (r.Height - 1) / 2;
            }
            else
            {
                r = new Rectangle(0, 0, Math.Max(1, Width - 1), Math.Max(1, Height - 1));
                rad = (Height - 1) / 2;
            }

            Color dim = KxThemeTokens.GetStatusDim(_kind);
            using (GraphicsPath path = KxRoundPath.RoundRectPath(r, rad))
            {
                using (SolidBrush fb = new SolidBrush(dim))
                    e.Graphics.FillPath(fb, path);
                // 1px 同语义弱描边（主色再淡一档的 hairline）
                using (Pen pen = new Pen(ControlPaint.Light(dim, 0.25f), 1f))
                    e.Graphics.DrawPath(pen, path);
            }

            // 呼吸点（实心圆，直径随胶囊高微调：22 高 = r6，36 高 = r9 封顶）+ 文字
            Color fore = KxThemeTokens.GetStatusFore(_kind);
            float dotD = Math.Max(6f, Math.Min(9f, Height / 4f));
            using (SolidBrush dot = new SolidBrush(fore))
                e.Graphics.FillEllipse(dot, 11f, Height / 2f - dotD / 2f, dotD, dotD);
            TextRenderer.DrawText(e.Graphics, _text, Font,
                new Rectangle(22, 0, Math.Max(1, Width - 26), Height), fore,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine
                | TextFormatFlags.EndEllipsis);
        }
        catch { /* 胶囊绘制异常不反噬 UI 线程 */ }
    }
}
