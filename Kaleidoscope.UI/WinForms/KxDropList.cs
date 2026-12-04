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
using System.Reflection;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 自绘圆角下拉列表（圆角底 + 圆角描边 + 全自绘行）。
/// </summary>
public class KxDropList : IDisposable
{
    /// <summary>选中某一项时触发（参数=项索引）。</summary>
    public event Action<int>? ItemPicked;

    /// <summary>下拉列表关闭时触发（V1.6.0：供外壳转发 DropDownClosed）。</summary>
    public event EventHandler? Closed;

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

    // ---- V1.6.0 长列表复用能力 ----
    /// <summary>最多同时显示多少行（超出滚动）。默认 10 行，约 240px 高。</summary>
    private int _maxVisibleItems = 10;
    /// <summary>显示字段名（对象项）。空 = 走 Formatter 或 ToString。</summary>
    private string? _displayMember;
    /// <summary>自定义文本格式化（优先级最高）。</summary>
    private Func<object, string>? _formatter;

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
        // V1.6.0：关闭事件透传给外壳（KxPillComboBox.DropDownClosed）。
        _drop.Closed += (s, e) =>
        {
            EventHandler? h = Closed;
            if (h != null) h(this, e);
        };
        // V1.6.0：窗口级圆角（ToolStripDropDown 自身是直角窗口，面板自绘管不到窗口四角）。
        KxDropDownRound.ApplyWindowRegion(_drop, _panel, _cornerRadius);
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
        set
        {
            _cornerRadius = Math.Max(0, value);
            try { _panel.CornerRadius = value; } catch { }
            // V1.6.0：窗口 Region 跟随半径重算（0 时 RoundRect 退化为直角，四角不裁）。
            try { KxDropDownRound.ApplyWindowRegion(_drop, _panel, _cornerRadius); } catch { }
        }
    }

    /// <summary>
    /// 列表文字字体（V1.6.1 新增）。
    /// <para><b>为什么必须由宿主显式传入</b>：本列表是独立的 ToolStripDropDown 窗口，
    /// 不在宿主窗体的控件树里，Panel 取不到窗体的 Font 继承链，默认会退化成系统字体
    /// （中文 Windows 上是 Microsoft YaHei UI 9pt）——与宿主 10pt 雅黑的下拉框放在一起
    /// 明显"小一号"，这就是现场反馈"下拉列表很丑"的直接原因之一。</para>
    /// <para>KxPillComboBox 会在创建/换字体时自动透传，宿主一般无需手动设置。</para>
    /// </summary>
    public Font? Font
    {
        get { return _panel.Font; }
        set
        {
            if (value == null) return;
            try { _panel.Font = value; } catch { }
            // 字体变化会影响文字垂直居中的视觉效果，重排一次窗口尺寸（行高不变也不亏）。
            LayoutPanel();
        }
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

    /// <summary>
    /// 最多同时显示多少行（V1.6.0；超出部分滚动，默认 10）。
    /// <para>窗口高度 = min(项数, MaxVisibleItems) × ItemHeight + 2px 描边，
    /// 防止 50 项列表直接撑出屏幕。</para>
    /// </summary>
    public int MaxVisibleItems
    {
        get { return _maxVisibleItems; }
        set
        {
            _maxVisibleItems = Math.Max(1, value);
            try { _panel.MaxVisibleItems = _maxVisibleItems; } catch { }
            LayoutPanel();
        }
    }

    /// <summary>
    /// 显示字段名（V1.6.0；对象项按公共属性/字段取值，空 = ToString）。
    /// <para>等价于原生 ComboBox 的 DisplayMember，自绘列表不走数据绑定，
    /// 由 KxPillComboBox 把内层 DisplayMember 透传到这里。</para>
    /// </summary>
    public string? DisplayMember
    {
        get { return _displayMember; }
        set
        {
            _displayMember = value;
            try { _panel.DisplayMember = value; } catch { }
        }
    }

    /// <summary>自定义文本格式化（V1.6.0；优先级高于 DisplayMember）。</summary>
    public Func<object, string>? Formatter
    {
        get { return _formatter; }
        set
        {
            _formatter = value;
            try { _panel.Formatter = value; } catch { }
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
            // V1.6.0：可见行数封顶，超出滚动（否则 50 项列表会撑出屏幕）。
            int rows = Math.Max(1, Math.Min(_items.Count, _maxVisibleItems));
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
            // V1.6.0：先让外壳同步选中值，再关列表——保证宿主收到的事件顺序是
            // SelectedIndexChanged → SelectionChangeCommitted → DropDownClosed
            // （与原生 ComboBox 的"值先变、列表后关"一致；旧顺序先 Hide 会让
            // DropDownClosed 里读到旧值）。
            Action<int>? h = ItemPicked;
            if (h != null) h(idx);
            Hide();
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
        // ---- V1.6.0 滚动与显示字段 ----
        /// <summary>当前首行索引（滚动位置）。</summary>
        private int _scrollIndex;
        /// <summary>最多可见行数（与 KxDropList.MaxVisibleItems 同步）。</summary>
        private int _maxVisibleItems = 10;
        /// <summary>显示字段名（对象项）。</summary>
        private string? _displayMember;
        /// <summary>自定义文本格式化（优先级最高）。</summary>
        private Func<object, string>? _formatter;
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
            _scrollIndex = 0;   // V1.6.0：换数据集回到顶部
            Invalidate();
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set
            {
                _selectedIndex = value;
                EnsureSelectionVisible();   // V1.6.0：键盘/代码选中自动滚到可见
                Invalidate();
            }
        }

        public int ItemHeight
        {
            get { return _itemHeight; }
            set { _itemHeight = Math.Max(12, value); Invalidate(); }
        }

        /// <summary>最多可见行数（V1.6.0）。</summary>
        public int MaxVisibleItems
        {
            get { return _maxVisibleItems; }
            set { _maxVisibleItems = Math.Max(1, value); Invalidate(); }
        }

        /// <summary>显示字段名（V1.6.0）。</summary>
        public string? DisplayMember
        {
            get { return _displayMember; }
            set { _displayMember = value; Invalidate(); }
        }

        /// <summary>自定义文本格式化（V1.6.0）。</summary>
        public Func<object, string>? Formatter
        {
            get { return _formatter; }
            set { _formatter = value; Invalidate(); }
        }

        /// <summary>当前可见行数（项数不足时=项数）。</summary>
        private int VisibleRows
        {
            get { return Math.Max(1, Math.Min(_items.Count, _maxVisibleItems)); }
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
            // V1.6.0：只画可见窗口内的行，滚动位置由 _scrollIndex 决定。
            int rowH = _itemHeight;
            int visibleRows = Math.Min(_items.Count, _maxVisibleItems);
            for (int row = 0; row < visibleRows; row++)
            {
                int i = _scrollIndex + row;
                if (i >= _items.Count) break;
                Rectangle r = new Rectangle(1, 1 + row * rowH, Width - 2, rowH);
                if (r.Bottom > Height - 1) break;
                bool selected = i == _selectedIndex;
                bool hovered = i == _hoverIndex && !selected;
                if (selected || hovered)
                {
                    using (SolidBrush b = new SolidBrush(selected ? _accent : Blend(_backColor, _accent, 0.12f)))
                        g.FillRectangle(b, r);
                }
                TextRenderer.DrawText(g, GetItemText(i), Font, r,
                    selected ? Color.White : _foreColor,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter
                    | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            }

            // V1.6.0：长列表滚动条（右侧 3px 细条，仅超出时画）。
            if (_items.Count > visibleRows)
            {
                int trackTop = 2;
                int trackHeight = Math.Max(1, Height - 4);
                int thumbH = Math.Max(16, trackHeight * visibleRows / _items.Count);
                int maxScroll = Math.Max(1, _items.Count - visibleRows);
                int thumbY = trackTop + (trackHeight - thumbH) * _scrollIndex / maxScroll;
                using (SolidBrush b = new SolidBrush(Color.FromArgb(96, _foreColor)))
                    g.FillRectangle(b, Width - 5, thumbY, 3, thumbH);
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
            EnsureSelectionVisible();   // V1.6.0：键盘移动时跟着滚动
            Invalidate();
        }

        /// <summary>V1.6.0：保证选中行在可见窗口内（键盘上下/代码选中）。</summary>
        private void EnsureSelectionVisible()
        {
            if (_items.Count == 0 || _selectedIndex < 0) return;
            int visible = VisibleRows;
            if (_selectedIndex < _scrollIndex) _scrollIndex = _selectedIndex;
            else if (_selectedIndex >= _scrollIndex + visible) _scrollIndex = _selectedIndex - visible + 1;
            int maxScroll = Math.Max(0, _items.Count - visible);
            if (_scrollIndex < 0) _scrollIndex = 0;
            if (_scrollIndex > maxScroll) _scrollIndex = maxScroll;
        }

        /// <summary>V1.6.0：按行滚动（鼠标滚轮）。</summary>
        private void ScrollBy(int delta)
        {
            if (_items.Count <= VisibleRows) return;
            int maxScroll = Math.Max(0, _items.Count - VisibleRows);
            int next = Math.Max(0, Math.Min(maxScroll, _scrollIndex + delta));
            if (next == _scrollIndex) return;
            _scrollIndex = next;
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            int lines = Math.Max(1, SystemInformation.MouseWheelScrollLines);
            ScrollBy(e.Delta > 0 ? -lines : lines);
        }

        private int IndexAt(int y)
        {
            int row = (y - 1) / _itemHeight;
            if (row < 0 || row >= VisibleRows) return -1;
            int idx = _scrollIndex + row;
            if (idx < 0 || idx >= _items.Count) return -1;
            return idx;
        }

        /// <summary>V1.6.0：取项显示文本（Formatter &gt; DisplayMember &gt; ToString）。</summary>
        private string GetItemText(int index)
        {
            try
            {
                object? o = _items[index];
                if (o == null) return string.Empty;
                if (_formatter != null) return _formatter(o) ?? string.Empty;
                if (!string.IsNullOrEmpty(_displayMember))
                {
                    Type t = o.GetType();
                    PropertyInfo? p = t.GetProperty(_displayMember);
                    if (p != null) return p.GetValue(o, null)?.ToString() ?? string.Empty;
                    FieldInfo? f = t.GetField(_displayMember);
                    if (f != null) return f.GetValue(o)?.ToString() ?? string.Empty;
                }
                return o.ToString() ?? string.Empty;
            }
            catch { return string.Empty; }
        }
    }
}
