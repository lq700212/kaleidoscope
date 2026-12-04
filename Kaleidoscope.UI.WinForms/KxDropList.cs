// =========================================================================
// KxDropList：自绘圆角下拉列表（V1.3.0 新增）
//
// 【干什么】给 KxPillComboBox 提供一个**圆角**的下拉列表：
//   ToolStripDropDown（独立窗口）+ ToolStripControlHost + 自绘 Panel。
//   列表项**完全自绘**（选中高亮 / 悬停高亮 / 圆角底 + AA 描边）。
//
// 【为什么不用系统 ComboBox 的弹出列表（V1.3.0 实测踩坑，勿推翻）】
//   系统弹出列表（ComboBoxLBox）是**系统窗口**，有三条硬伤：
//     ① 它自带直角边框 + 阴影，控件自身的 Region 管不到它
//        → 视觉上"外壳圆角、弹出来是直角"，两套语言打架（用户实拍反馈）；
//     ② 它在绘制时会**重设自己的 Region**，我们套的圆角被立刻抹掉
//        （实测：DropDown 事件里立刻套 → 被抹；延迟 60/140/260ms 各套一次 → 仍被抹；
//         把列表窗口的 WS_BORDER/WS_EX_CLIENTEDGE 摘掉 + FRAMECHANGED → 仍被抹）；
//     ③ 子类化列表窗口（GWLP_WNDPROC）+ WM_PAINT 前套 → **WM_PAINT 从不触发**
//        （系统列表是直接绘制的，不走标准 WM_PAINT 路径），方案无效。
//   ⇒ 只有**自绘列表**能拿到干净的圆角。
//
// 【与 HJVision 的关系】同款做法：HJVision 的 SubClass/DropDownRound.cs 正是
//   "ToolStripDropDown + 圆角 Region + 面板内缩 1px 描边"的配方，
//   本类是它的通用化版本（圆角路径统一走 KxRoundPath，半径可配）。
//
// 【为什么不用 ListBox 承载】.NET 的 ListBox **没有 ItemHeight 属性**
//   （那是 ListView/ComboBox 才有的），行高不可控 → 故列表项完全自绘
//   （命中测试/键盘导航自行实现，行数不多，逻辑简单可靠）。
//
// 【怎么接】一般由 KxPillComboBox 内部使用，宿主无需直接调用：
//     var list = new KxDropList();
//     list.SetItems(new object[] { "A", "B" });
//     list.ItemPicked += idx => { … };
//     list.ShowNear(anchorControl);      // 在锚点控件下方弹出
//
// 【线程】UI 线程构造与使用（WinForms 常规纪律）。
// =========================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 自绘圆角下拉列表（圆角底 + 圆角描边 + 全自绘行）。
/// </summary>
public class KxDropList : IDisposable
{
    /// <summary>选中某一项时触发（参数=项索引）。</summary>
    public event Action<int>? ItemPicked;

    private readonly List<object> _items = new List<object>();
    private readonly ToolStripDropDown _drop;
    private readonly ToolStripControlHost _host;
    private readonly KxDropListPanel _panel;

    private bool _disposed;

    private Color _accent = Color.FromArgb(52, 152, 219);
    private Color _backColor = Color.White;
    private Color _foreColor = Color.FromArgb(52, 73, 94);
    private Color _borderColor = Color.FromArgb(200, 210, 225);
    private int _cornerRadius = 8;
    private int _itemHeight = 24;
    private int _selectedIndex = -1;
    private int _hoverIndex = -1;

    /// <summary>构造（不显示）。</summary>
    public KxDropList()
    {
        _panel = new KxDropListPanel();
        _panel.Picked += OnPanelPicked;
        _panel.HoverChanged += idx => { _hoverIndex = idx; };

        _host = new ToolStripControlHost(_panel);
        _host.AutoSize = false;
        _host.Margin = Padding.Empty;
        _host.Padding = Padding.Empty;
        _host.Size = new Size(160, 100);

        _drop = new ToolStripDropDown();
        _drop.AutoSize = false;
        _drop.Padding = Padding.Empty;
        _drop.Margin = Padding.Empty;
        _drop.GripStyle = ToolStripGripStyle.Hidden;
        _drop.DropShadowEnabled = true;
        _drop.Size = new Size(160, 100);
        _drop.Items.Add(_host);
    }

    /// <summary>主色（选中行底色）。</summary>
    public Color Accent
    {
        get { return _accent; }
        set { _accent = value; try { _panel.Accent = value; } catch { } }
    }

    /// <summary>列表底色。</summary>
    public Color BackColor
    {
        get { return _backColor; }
        set { _backColor = value; try { _panel.BackColor = value; } catch { } }
    }

    /// <summary>文字色。</summary>
    public Color ForeColor
    {
        get { return _foreColor; }
        set { _foreColor = value; try { _panel.ForeColor = value; } catch { } }
    }

    /// <summary>描边色。</summary>
    public Color BorderColor
    {
        get { return _borderColor; }
        set { _borderColor = value; try { _panel.BorderColor = value; } catch { } }
    }

    /// <summary>圆角半径（px，默认 8）。</summary>
    public int CornerRadius
    {
        get { return _cornerRadius; }
        set { _cornerRadius = Math.Max(0, value); try { _panel.CornerRadius = value; } catch { } }
    }

    /// <summary>行高（px，默认 24）。</summary>
    public int ItemHeight
    {
        get { return _itemHeight; }
        set
        {
            _itemHeight = Math.Max(12, value);
            try { _panel.ItemHeight = _itemHeight; } catch { }
            LayoutPanel();
        }
    }

    /// <summary>当前选中索引（-1 = 无）。</summary>
    public int SelectedIndex
    {
        get { return _selectedIndex; }
        set
        {
            _selectedIndex = value;
            try { _panel.SelectedIndex = value; } catch { }
        }
    }

    /// <summary>弹出的下拉窗口（ToolStripDropDown）。</summary>
    public ToolStripDropDown DropDown { get { return _drop; } }

    /// <summary>列表宽（px）。</summary>
    public int DropDownWidth
    {
        get { return _host.Size.Width; }
        set { LayoutPanel(Math.Max(1, value)); }
    }

    /// <summary>清空并重新加项。</summary>
    public void SetItems(IEnumerable<object> items)
    {
        _items.Clear();
        if (items != null) foreach (object o in items) _items.Add(o);
        _panel.SetItems(_items);
        LayoutPanel();
    }

    /// <summary>按当前项数与宽度重排面板与下拉窗口尺寸。</summary>
    private void LayoutPanel(int? width = null)
    {
        try
        {
            int w = width ?? _host.Size.Width;
            int rows = Math.Max(1, _items.Count);
            int h = rows * _itemHeight + 2;   // +2 = 上下各 1px 描边余量
            _panel.Bounds = new Rectangle(0, 0, Math.Max(4, w), Math.Max(4, h));
            _host.Size = _panel.Size;
            _drop.Size = _panel.Size;
        }
        catch { }
    }

    /// <summary>
    /// 在锚点控件下方弹出（宽度默认跟随锚点）。
    /// </summary>
    /// <param name="anchor">锚点控件（列表弹在它下方左对齐）。</param>
    /// <param name="width">列表宽度；null = 跟随锚点宽度。</param>
    public void ShowNear(Control anchor, int? width = null)
    {
        if (anchor == null) return;
        try
        {
            LayoutPanel(width ?? anchor.Width);
            _drop.Show(anchor, new Point(0, anchor.Height));
        }
        catch { /* 弹出失败只影响下拉交互 */ }
    }

    /// <summary>关闭列表。</summary>
    public void Hide()
    {
        try { if (_drop.Visible) _drop.Close(); } catch { }
    }

    private void OnPanelPicked(int idx)
    {
        try
        {
            _selectedIndex = idx;
            Hide();
            Action<int>? h = ItemPicked;
            if (h != null) h(idx);
        }
        catch { }
    }

    /// <summary>释放（下拉窗口与面板）。</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _drop.Close(); } catch { }
        try { _drop.Dispose(); } catch { }
        try { _panel.Dispose(); } catch { }
    }

    /// <summary>自绘列表面板（内部用）：圆角底 + 描边 + 全自绘行。</summary>
    internal class KxDropListPanel : Panel
    {
        /// <summary>某行被点中（参数=行索引）。</summary>
        public event Action<int>? Picked;

        /// <summary>悬停行变化（参数=行索引，-1=无）。</summary>
        public event Action<int>? HoverChanged;

        private readonly List<object> _items = new List<object>();
        private int _itemHeight = 24;
        private int _selectedIndex = -1;
        private int _hoverIndex = -1;
        private int _cornerRadius = 8;
        private Color _accent = Color.FromArgb(52, 152, 219);
        private Color _backColor = Color.White;
        private Color _foreColor = Color.FromArgb(52, 73, 94);
        private Color _borderColor = Color.FromArgb(200, 210, 225);

        public KxDropListPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                      | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, true);
            BackColor = Color.White;
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        public void SetItems(List<object> items)
        {
            _items.Clear();
            if (items != null) _items.AddRange(items);
            Invalidate();
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set { _selectedIndex = value; Invalidate(); }
        }

        public int ItemHeight
        {
            get { return _itemHeight; }
            set { _itemHeight = Math.Max(12, value); Invalidate(); }
        }

        public int CornerRadius
        {
            get { return _cornerRadius; }
            set { _cornerRadius = Math.Max(0, value); Invalidate(); }
        }

        public Color Accent { get { return _accent; } set { _accent = value; Invalidate(); } }
        // 【V1.3.1】override 而不是隐藏：Control.BackColor/ForeColor 是 virtual，
        // 旧写法（同名新属性）会触发 CS0114，且通过 Control 引用访问时拿到的是基类值。
        public override Color BackColor { get { return _backColor; } set { _backColor = value; Invalidate(); } }
        public override Color ForeColor { get { return _foreColor; } set { _foreColor = value; Invalidate(); } }
        public Color BorderColor { get { return _borderColor; } set { _borderColor = value; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // 【文字用灰度渲染】ClearType 子像素渲染在透明/自定义底色上会出现彩色边
            // （实拍：列表项文字带彩色描边，很脏）。列表底色是自己画的，
            // 用灰度渲染更干净（实测对比：ClearTypeGridFit 彩色 / GrayText 干净）。
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;

            Rectangle rect = new Rectangle(0, 0, Width, Height);
            if (rect.Width <= 4 || rect.Height <= 4) return;

            // 圆角底 + 描边（描边画在内缩路径上，不被 Region 硬裁出断口）。
            using (GraphicsPath path = KxRoundPath.RoundRect(rect.Width, rect.Height, _cornerRadius))
            {
                using (SolidBrush b = new SolidBrush(_backColor)) g.FillPath(b, path);
            }
            using (var strokePath = KxRoundPath.StrokePath(rect.Width, rect.Height, false, _cornerRadius))
            using (var pen = new Pen(_borderColor, 1f))
            {
                g.DrawPath(pen, strokePath);
            }

            // 行（自绘；行区整体内缩 1px，不被圆角裁掉）。
            int rowH = _itemHeight;
            for (int i = 0; i < _items.Count; i++)
            {
                Rectangle r = new Rectangle(1, 1 + i * rowH, Width - 2, rowH);
                if (r.Bottom > Height - 1) break;
                bool selected = i == _selectedIndex;
                bool hovered = i == _hoverIndex && !selected;
                if (selected || hovered)
                {
                    using (SolidBrush b = new SolidBrush(selected ? _accent : Blend(_backColor, _accent, 0.12f)))
                        g.FillRectangle(b, r);
                }
                TextRenderer.DrawText(g, _items[i]?.ToString() ?? "", Font, r,
                    selected ? Color.White : _foreColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
            }
        }

        private static Color Blend(Color baseColor, Color accent, float k)
        {
            try
            {
                return Color.FromArgb(baseColor.A,
                    (int)(baseColor.R + (accent.R - baseColor.R) * k),
                    (int)(baseColor.G + (accent.G - baseColor.G) * k),
                    (int)(baseColor.B + (accent.B - baseColor.B) * k));
            }
            catch { return baseColor; }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int idx = IndexAt(e.Y);
            if (idx == _hoverIndex) return;
            _hoverIndex = idx;
            Action<int>? h = HoverChanged;
            if (h != null) h(idx);
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex == -1) return;
            _hoverIndex = -1;
            Action<int>? h = HoverChanged;
            if (h != null) h(-1);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            int idx = IndexAt(e.Y);
            if (idx < 0) return;
            Action<int>? h = Picked;
            if (h != null) h(idx);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            try
            {
                switch (e.KeyCode)
                {
                    case Keys.Enter:
                    case Keys.Space:
                        e.SuppressKeyPress = true;
                        Action<int>? h = Picked;
                        if (h != null && _selectedIndex >= 0) h(_selectedIndex);
                        break;
                    case Keys.Up:
                        e.SuppressKeyPress = true;
                        MoveSelection(-1);
                        break;
                    case Keys.Down:
                        e.SuppressKeyPress = true;
                        MoveSelection(1);
                        break;
                }
            }
            catch { }
        }

        // 【V1.3.1】原名 Move 会隐藏 Control.Move **事件**（CS0108），
        // 外部 `panel.Move += ...` 与内部方法同名，语义混淆。改名 MoveSelection。
        private void MoveSelection(int delta)
        {
            if (_items.Count == 0) return;
            int idx = _selectedIndex + delta;
            if (idx < 0) idx = 0;
            if (idx >= _items.Count) idx = _items.Count - 1;
            _selectedIndex = idx;
            Invalidate();
        }

        private int IndexAt(int y)
        {
            int idx = (y - 1) / _itemHeight;
            if (idx < 0 || idx >= _items.Count) return -1;
            return idx;
        }
    }
}
