// =========================================================================
// KxDateTimePicker：WPF 日期 + 时钟 一体选择框（V2.8.0 新增 / V2.9.0 表盘改真实钟表）
//
// 【用户需求（2026-12-14，原话）】
//   "把这两个日期选择框加宽；点击整个输入框弹出一个下拉选择框，里面既有日历
//    也有时钟，可以选具体时间。"
//   后续反馈：表盘要像真钟表——只有一组 1~12、长短两根针，上午/下午靠转圈区分。
//
// 【长什么样】输入框（默认宽 190、高 40、圆角 8、右侧日历图标；宿主可显式改 Width）：
//   ┌──────────────────────────────────┐
//   │ 2026/12/11 14:30             [▦] │  ← 点框内任意位置都打开
//   └──────────────────────────────────┘
//   下拉卡片（464 × 333，左侧日历、右侧时钟表盘；顶部"02 : 30"12 小时制大字 +
//   「上午 / 下午」可点标签；底部「今天」「现在」两个辅助键）——
//   几何常量见 `Shared/KxDateTimePickerLayout.cs`，与 WinForms 版完全同尺寸。
//
// 【交互口径（两栈一致）】
//   · **即时生效**：点日期 / 拖表盘 / 点今天现在，值立刻写回 Value 并触发 ValueChanged，
//     不搞"确定才提交"；
//   · 表盘上按住时针或分针直接拖：时针跨 12 点自动翻转上午/下午，转两圈到次日
//     （日期跟着变）；分针转一圈小时 +1，与真实钟表一致；
//   · 「今天」只改日期，「现在」日期与时分一起取当前时间；
//   · Esc / 点外部收起——**没有「完成」按钮**：选择即生效，不需要再点一次提交。
//
// 【零主题键】全部颜色为依赖属性（浅色安全默认值），宿主传本项目主题 Brush；
//   卡片内部控件通过 Binding Source=this 跟随宿主颜色，不需要手推。
//
// 【怎么接】宽度有默认值，通常只传 Value + 配色即可（想更宽再显式写 Width）：
//   xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
//   <ui:KxDateTimePicker
//                        Value="{Binding FilterStart, Mode=TwoWay}"
//                        AccentBrush="{DynamicResource PrimaryBrush}"
//                        ForeBrush="{DynamicResource FgBrush}"
//                        MutedBrush="{DynamicResource MutedBrush}"
//                        InputBackgroundBrush="{DynamicResource InputBgBrush}"
//                        InputBorderBrush="{DynamicResource InputBorderBrush}"
//                        PanelBrush="{DynamicResource PanelBrush}"
//                        CardBorderBrush="{DynamicResource BorderBrush}"
//                        ButtonSecondaryBackgroundBrush="{DynamicResource BtnBgBrush}"/>
//
// 【线程】UI 线程。
// =========================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Kaleidoscope.UI.Views;

/// <summary>
/// 日期 + 时钟 一体选择框（WPF 版）。
/// <para>点击整个输入框打开下拉卡片：左侧日历、右侧圆形时钟表盘。</para>
/// <para>值即时生效（<see cref="ValueChanged"/>），不区分"确定/取消"。</para>
/// </summary>
public sealed class KxDateTimePicker : FrameworkElement
{
    // =====================================================================
    // 依赖属性
    // =====================================================================

    /// <summary>当前值；null 时显示占位文案。</summary>
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(DateTime?), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(null,
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender,
            OnValueChanged, CoerceValue));

    /// <summary>显示格式（默认 <c>yyyy/MM/dd HH:mm</c>）。</summary>
    public static readonly DependencyProperty DisplayFormatProperty = DependencyProperty.Register(
        nameof(DisplayFormat), typeof(string), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata("yyyy/MM/dd HH:mm", FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>空值占位文案。</summary>
    public static readonly DependencyProperty PlaceholderTextProperty = DependencyProperty.Register(
        nameof(PlaceholderText), typeof(string), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata("选择日期时间", FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>允许的最小值（null = 不限制）。</summary>
    public static readonly DependencyProperty MinValueProperty = DependencyProperty.Register(
        nameof(MinValue), typeof(DateTime?), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(null));

    /// <summary>允许的最大值（null = 不限制）。</summary>
    public static readonly DependencyProperty MaxValueProperty = DependencyProperty.Register(
        nameof(MaxValue), typeof(DateTime?), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(null));

    /// <summary>主色（描边 / 图标 / 选中日期 / 表盘指针 / 主按钮底）。</summary>
    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(Brush), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(Brushes.MediumPurple, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>正文色。</summary>
    public static readonly DependencyProperty ForeBrushProperty = DependencyProperty.Register(
        nameof(ForeBrush), typeof(Brush), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>弱化色（占位 / 图标 / 次要文字）。</summary>
    public static readonly DependencyProperty MutedBrushProperty = DependencyProperty.Register(
        nameof(MutedBrush), typeof(Brush), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>输入框底色。</summary>
    public static readonly DependencyProperty InputBackgroundBrushProperty = DependencyProperty.Register(
        nameof(InputBackgroundBrush), typeof(Brush), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(Brushes.White, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>输入框描边色。</summary>
    public static readonly DependencyProperty InputBorderBrushProperty = DependencyProperty.Register(
        nameof(InputBorderBrush), typeof(Brush), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0xDC, 0xE6, 0xF0)),
            FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>卡片底色（同时用于分隔线着色）。</summary>
    public static readonly DependencyProperty PanelBrushProperty = DependencyProperty.Register(
        nameof(PanelBrush), typeof(Brush), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(Brushes.White));

    /// <summary>卡片描边 / 分隔线颜色。</summary>
    public static readonly DependencyProperty CardBorderBrushProperty = DependencyProperty.Register(
        nameof(CardBorderBrush), typeof(Brush), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0xDC, 0xE6, 0xF0))));

    /// <summary>次要按钮底色（今天 / 现在）。</summary>
    public static readonly DependencyProperty ButtonSecondaryBackgroundBrushProperty = DependencyProperty.Register(
        nameof(ButtonSecondaryBackgroundBrush), typeof(Brush), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0xF3, 0xF6, 0xFA))));

    /// <summary>表盘"面"的内心色（径向渐变的内圈；应与卡片底色有细微差别，否则表盘看不出边界）。</summary>
    public static readonly DependencyProperty DialFaceBrushProperty = DependencyProperty.Register(
        nameof(DialFaceBrush), typeof(Brush), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(Brushes.White));

    /// <summary>表盘"面"的外缘色（径向渐变的外圈，通常比内心略暗/略灰）。</summary>
    public static readonly DependencyProperty DialFaceEdgeBrushProperty = DependencyProperty.Register(
        nameof(DialFaceEdgeBrush), typeof(Brush), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0xF7, 0xF9, 0xFD))));

    /// <summary>表盘轨道环颜色（必须比数字暗一档，否则环会把数字压得看不见）。</summary>
    public static readonly DependencyProperty DialTrackBrushProperty = DependencyProperty.Register(
        nameof(DialTrackBrush), typeof(Brush), typeof(KxDateTimePicker),
        new FrameworkPropertyMetadata(new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xF0))));

    /// <summary>值变化（用户点选 / 宿主赋值）。</summary>
    public event EventHandler? ValueChanged;

    /// <summary>下拉打开 / 收起。</summary>
    public event EventHandler? PopupOpened;
    /// <summary>下拉收起。</summary>
    public event EventHandler? PopupClosed;

    // =====================================================================
    // 状态
    // =====================================================================

    /// <summary>下拉弹层（构造期建好，IsOpen 控制）。</summary>
    private readonly Popup _popup;

    /// <summary>卡片内部日历。</summary>
    private readonly KxCalendarGrid _cal;

    /// <summary>卡片内部表盘。</summary>
    private readonly KxClockDial _dial;

    /// <summary>顶部"时"大字。</summary>
    private readonly TextBlock _hourBig;

    /// <summary>顶部"分"大字。</summary>
    private readonly TextBlock _minuteBig;

    /// <summary>顶部冒号。</summary>
    private readonly TextBlock _colon;

    /// <summary>「上午 / 下午」标签（可点击翻转 12 小时）。</summary>
    private readonly TextBlock _amPm;

    /// <summary>底部当前值预览。</summary>
    private readonly TextBlock _footer;

    /// <summary>
    /// 本次拖动已经加到日历上的天数偏移。
    /// <para>表盘 Hour 拖动跨日时会临时越界（25 = 明天 1 点），本类按下式换算：
    /// 总偏移 = Hour / 24（向下取整），增量 = 总偏移 − 已加偏移；这样一次拖动里
    /// 连续转两圈只会加 1 天，不会每帧重复加。</para>
    /// </summary>
    private int _appliedDayOffset;

    /// <summary>是否正在把卡片状态同步到内部控件（抑制回写事件）。</summary>
    private bool _syncing;

    /// <summary>是否正在由卡片写回宿主 Value（抑制反向刷新）。</summary>
    private bool _fromCard;

    /// <summary>输入框文字用的字体（随系统 UI 字体，与项目正文一致）。</summary>
    private readonly Typeface _typeface = new(
        SystemFonts.MessageFontFamily,
        FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

    /// <summary>输入框是否获得键盘焦点（聚焦时描边换主色）。</summary>
    private bool _focused;

    // =====================================================================
    // 构造
    // =====================================================================

    /// <summary>构造：建弹层与卡片，绑定颜色。</summary>
    public KxDateTimePicker()
    {
        Focusable = true;
        FocusVisualStyle = null;      // 输入类控件不挂项目焦点框（项目铁律）
        Cursor = Cursors.Hand;
        // 预置调好的默认尺寸（2026-12-14 用户口径：直接能用，需要时宿主显式改）
        Width = KxDateTimePickerLayout.FieldDefaultWidth;
        MinHeight = KxDateTimePickerLayout.FieldHeight;
        MinWidth = KxDateTimePickerLayout.FieldIconWidth + 80;

        _cal = new KxCalendarGrid
        {
            Width = KxDateTimePickerLayout.CalendarWidth,
            Height = KxDateTimePickerLayout.CalendarHeight,
            CellFontSize = 13,
        };
        _cal.SelectedDateChanged += (s, e) => OnCalendarChanged();

        _dial = new KxClockDial
        {
            Width = KxDateTimePickerLayout.DialSize,
            Height = KxDateTimePickerLayout.DialSize,
        };
        _dial.DialValueChanged += (s, e) => OnDialChanged();
        // 松手：把拖动中积累的"越界小时"归一化，并把偏移量归零（见 OnDragFinished）
        _dial.HandDragCompleted += (s, e) => OnDragFinished();

        _hourBig = MakeBigText("00");
        _minuteBig = MakeBigText("00");
        _colon = new TextBlock
        {
            Text = ":",
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _amPm = MakeAmPmText();
        _footer = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Left,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        _popup = BuildPopup();

        // 颜色全部绑定到宿主 DP：换肤时宿主换 Brush，卡片自动跟随（不要手推颜色）
        BindBrush(_cal, KxCalendarGrid.AccentBrushProperty, nameof(AccentBrush));
        BindBrush(_cal, KxCalendarGrid.ForeBrushProperty, nameof(ForeBrush));
        BindBrush(_cal, KxCalendarGrid.MutedBrushProperty, nameof(MutedBrush));
        BindBrush(_cal, KxCalendarGrid.SurfaceBrushProperty, nameof(PanelBrush));
        BindBrush(_dial, KxClockDial.AccentBrushProperty, nameof(AccentBrush));
        BindBrush(_dial, KxClockDial.ForeBrushProperty, nameof(ForeBrush));
        BindBrush(_dial, KxClockDial.MutedBrushProperty, nameof(MutedBrush));
        BindBrush(_dial, KxClockDial.TrackBrushProperty, nameof(DialTrackBrush));
        BindBrush(_dial, KxClockDial.FaceBrushProperty, nameof(DialFaceBrush));
        BindBrush(_dial, KxClockDial.FaceEdgeBrushProperty, nameof(DialFaceEdgeBrush));
        BindBrush(_colon, TextBlock.ForegroundProperty, nameof(MutedBrush));
        BindBrush(_amPm, TextBlock.ForegroundProperty, nameof(MutedBrush));
        BindBrush(_footer, TextBlock.ForegroundProperty, nameof(MutedBrush));

        RefreshBigText();
    }

    // =====================================================================
    // 属性包装
    // =====================================================================

    /// <summary>当前值。</summary>
    public DateTime? Value
    {
        get => (DateTime?)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>显示格式。</summary>
    public string DisplayFormat
    {
        get => (string)GetValue(DisplayFormatProperty);
        set => SetValue(DisplayFormatProperty, value);
    }

    /// <summary>占位文案。</summary>
    public string PlaceholderText
    {
        get => (string)GetValue(PlaceholderTextProperty);
        set => SetValue(PlaceholderTextProperty, value);
    }

    /// <summary>允许最小值。</summary>
    public DateTime? MinValue
    {
        get => (DateTime?)GetValue(MinValueProperty);
        set => SetValue(MinValueProperty, value);
    }

    /// <summary>允许最大值。</summary>
    public DateTime? MaxValue
    {
        get => (DateTime?)GetValue(MaxValueProperty);
        set => SetValue(MaxValueProperty, value);
    }

    /// <summary>主色。</summary>
    public Brush AccentBrush
    {
        get => (Brush)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    /// <summary>正文色。</summary>
    public Brush ForeBrush
    {
        get => (Brush)GetValue(ForeBrushProperty);
        set => SetValue(ForeBrushProperty, value);
    }

    /// <summary>弱化色。</summary>
    public Brush MutedBrush
    {
        get => (Brush)GetValue(MutedBrushProperty);
        set => SetValue(MutedBrushProperty, value);
    }

    /// <summary>输入框底色。</summary>
    public Brush InputBackgroundBrush
    {
        get => (Brush)GetValue(InputBackgroundBrushProperty);
        set => SetValue(InputBackgroundBrushProperty, value);
    }

    /// <summary>输入框描边。</summary>
    public Brush InputBorderBrush
    {
        get => (Brush)GetValue(InputBorderBrushProperty);
        set => SetValue(InputBorderBrushProperty, value);
    }

    /// <summary>卡片底色。</summary>
    public Brush PanelBrush
    {
        get => (Brush)GetValue(PanelBrushProperty);
        set => SetValue(PanelBrushProperty, value);
    }

    /// <summary>卡片描边。</summary>
    public Brush CardBorderBrush
    {
        get => (Brush)GetValue(CardBorderBrushProperty);
        set => SetValue(CardBorderBrushProperty, value);
    }

    /// <summary>次要按钮底色。</summary>
    public Brush ButtonSecondaryBackgroundBrush
    {
        get => (Brush)GetValue(ButtonSecondaryBackgroundBrushProperty);
        set => SetValue(ButtonSecondaryBackgroundBrushProperty, value);
    }

    /// <summary>表盘内心色。</summary>
    public Brush DialFaceBrush
    {
        get => (Brush)GetValue(DialFaceBrushProperty);
        set => SetValue(DialFaceBrushProperty, value);
    }

    /// <summary>表盘外缘色。</summary>
    public Brush DialFaceEdgeBrush
    {
        get => (Brush)GetValue(DialFaceEdgeBrushProperty);
        set => SetValue(DialFaceEdgeBrushProperty, value);
    }

    /// <summary>表盘轨道色。</summary>
    public Brush DialTrackBrush
    {
        get => (Brush)GetValue(DialTrackBrushProperty);
        set => SetValue(DialTrackBrushProperty, value);
    }

    // =====================================================================
    // 值校验 / 同步
    // =====================================================================

    /// <summary>值夹到 [Min, Max]，秒恒 0。</summary>
    private static object? CoerceValue(DependencyObject d, object? baseValue)
    {
        if (baseValue is not DateTime v) return null;
        var self = (KxDateTimePicker)d;
        v = KxCalendarGridCore.Clamp(v, self.MinValue, self.MaxValue);
        return new DateTime(v.Year, v.Month, v.Day, v.Hour, v.Minute, 0);
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var self = (KxDateTimePicker)d;
        if (!self._fromCard) self.SyncCardFromValue();
        self.ValueChanged?.Invoke(d, EventArgs.Empty);
    }

    /// <summary>把宿主 Value 同步进卡片（含日历、表盘、大字、预览）。</summary>
    private void SyncCardFromValue()
    {
        DateTime v = Value ?? DateTime.Now;
        v = new DateTime(v.Year, v.Month, v.Day, v.Hour, v.Minute, 0);

        _syncing = true;
        try
        {
            _appliedDayOffset = 0;
            _cal.ViewMonth = KxCalendarGridCore.NormalizeMonth(v);
            _cal.SelectedDate = v.Date;
            _dial.Hour = v.Hour;
            _dial.Minute = v.Minute;
        }
        finally { _syncing = false; }

        RefreshBigText();
        RefreshFooter();
    }

    /// <summary>用户点了日期。</summary>
    private void OnCalendarChanged()
    {
        if (_syncing) return;
        RefreshFooter();
        PushToHost();
    }

    /// <summary>用户拖 / 点了表盘：先把跨日换算成日期，再刷新大字与预览。</summary>
    private void OnDialChanged()
    {
        if (_syncing) return;
        ApplyDialHourWrap();
        RefreshBigText();
        RefreshFooter();
        PushToHost();
    }

    /// <summary>把卡片状态写回宿主（即时生效）。</summary>
    private void PushToHost()
    {
        if (_syncing) return;

        // 拖动中 Hour 可能是越界值（24 = 明天 0 点，日期已由 ApplyDialHourWrap 加过），
        // 合成 DateTime 与随后的一致性比较都必须用归一化后的小时；
        // 否则 DateTime 自动进位到次日，会被误判成"宿主夹紧了值"而重置拖动状态。
        int hour = KxClockDialCore.Mod(_dial.Hour, 24);
        DateTime v = KxCalendarGridCore.Combine(_cal.SelectedDate, hour, _dial.Minute);
        v = KxCalendarGridCore.Clamp(v, MinValue, MaxValue);

        _fromCard = true;
        try { Value = v; }
        finally { _fromCard = false; }

        // 宿主可能夹紧了值（例如 MinValue 就在明天）：界面同步回真实值
        if (v.Date != _cal.SelectedDate.Date || v.Hour != hour || v.Minute != _dial.Minute)
        {
            _syncing = true;
            try
            {
                _appliedDayOffset = 0;
                _cal.ViewMonth = KxCalendarGridCore.NormalizeMonth(v);
                _cal.SelectedDate = v.Date;
                _dial.Hour = v.Hour;
                _dial.Minute = v.Minute;
            }
            finally { _syncing = false; }
            RefreshBigText();
            RefreshFooter();
        }
    }

    // =====================================================================
    // 卡片 UI 构建
    // =====================================================================

    /// <summary>造下拉弹层（Border 卡片 + Canvas 精确定位，尺寸全取共享布局常量）。</summary>
    private Popup BuildPopup()
    {
        var canvas = new Canvas
        {
            Width = KxDateTimePickerLayout.CardWidth - KxDateTimePickerLayout.CardPad * 2,
            Height = KxDateTimePickerLayout.CardHeight - KxDateTimePickerLayout.CardPad * 2,
        };

        // ---- 左：日历 ----
        Canvas.SetLeft(_cal, 0);
        Canvas.SetTop(_cal, 0);
        canvas.Children.Add(_cal);

        // ---- 右：顶部 12 小时制大字 + 上午/下午标签（同一行，整体居中） ----
        const double bigW = 46;
        const double colonW = 14;
        const double amPmW = 44;
        const double amPmGap = 6;
        const double bigH = 26;
        double dialX = KxDateTimePickerLayout.DialX - KxDateTimePickerLayout.CardPad;
        double headY = (KxDateTimePickerLayout.HeadHeight - bigH) / 2;
        double bigLeft = dialX + (KxDateTimePickerLayout.DialSize
            - (bigW * 2 + colonW + amPmGap + amPmW)) / 2;

        PlaceCenteredText(canvas, _hourBig, bigLeft, headY, bigW, bigH);
        PlaceCenteredText(canvas, _colon, bigLeft + bigW, headY, colonW, bigH);
        PlaceCenteredText(canvas, _minuteBig, bigLeft + bigW + colonW, headY, bigW, bigH);
        // 「上午 / 下午」整格可点：TextBlock 自己只有文字轮廓命中，宿主 Grid 才是完整热区
        Grid amPmHost = PlaceCenteredText(canvas, _amPm,
            bigLeft + bigW * 2 + colonW + amPmGap, headY, amPmW, bigH);
        amPmHost.Cursor = Cursors.Hand;
        amPmHost.ToolTip = "点击切换上午 / 下午";
        amPmHost.MouseLeftButtonUp += (s, e) => { ToggleAmPm(); e.Handled = true; };

        // ---- 右：表盘 ----
        Canvas.SetLeft(_dial, dialX);
        Canvas.SetTop(_dial, KxDateTimePickerLayout.DialY - KxDateTimePickerLayout.CardPad);
        canvas.Children.Add(_dial);

        // ---- 分隔线 ----
        double dividerY = KxDateTimePickerLayout.DividerY - KxDateTimePickerLayout.CardPad;
        var divider = new Border { Height = 1, Width = canvas.Width };
        divider.SetBinding(Border.BackgroundProperty,
            new System.Windows.Data.Binding(nameof(CardBorderBrush)) { Source = this });
        Place(divider, 0, dividerY, canvas.Width, 1);
        canvas.Children.Add(divider);

        // ---- 底部预览 + 两个辅助键 ----
        // 【为什么没有「完成」键】选择即生效，再放一个"完成"只是收起弹层，
        // 与点外部/Esc 等价，反而让人误以为"要点它才算数"（2026-12-14 用户反馈）。
        double bottomY = KxDateTimePickerLayout.BottomY - KxDateTimePickerLayout.CardPad;
        PlaceCenteredText(canvas, _footer, 0, bottomY,
            KxDateTimePickerLayout.FooterTextMaxWidth, KxDateTimePickerLayout.BottomHeight);

        double btnX = KxDateTimePickerLayout.BottomButtonsX - KxDateTimePickerLayout.CardPad;
        AddButton(canvas, "今天", btnX, bottomY, 56, OnTodayClicked);
        AddButton(canvas, "现在", btnX + 56 + 8, bottomY, 56, OnNowClicked);

        // 卡片本体必须正好 CardWidth × CardHeight（464 × 333）——与 WinForms 版同尺寸。
        //   · Width/Height 显式给定，避免内容把卡片撑大或压小；
        //   · Padding = CardPad 才是"内容距卡片边 14"，此前误用 Margin 导致内容贴边、
        //     卡片视觉尺寸被吃掉 28px（历史上 WinForms 440 宽、WPF 只有 412，两栈不一致）；
        //   · Margin 只负责给 DropShadowEffect 留画布（Popup 内容尺寸 = 卡片 + 28）。
        var card = new Border
        {
            Width = KxDateTimePickerLayout.CardWidth,
            Height = KxDateTimePickerLayout.CardHeight,
            Padding = new Thickness(KxDateTimePickerLayout.CardPad),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(KxDateTimePickerLayout.CardCornerRadius),
            Child = canvas,
            Margin = new Thickness(KxDateTimePickerLayout.CardPad),
            Effect = new DropShadowEffect
            {
                BlurRadius = 16,
                ShadowDepth = 2,
                Direction = 270,
                Opacity = 0.22,
                Color = Colors.Black,
            },
        };
        card.SetBinding(Border.BackgroundProperty,
            new System.Windows.Data.Binding(nameof(PanelBrush)) { Source = this });
        card.SetBinding(Border.BorderBrushProperty,
            new System.Windows.Data.Binding(nameof(CardBorderBrush)) { Source = this });

        var popup = new Popup
        {
            Placement = PlacementMode.Custom,
            PlacementTarget = this,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            Child = card,
        };

        // 为什么用 CustomPopupPlacement 而不是 PlacementMode.Bottom：
        //   Bottom 模式的水平对齐语义是"内容比目标宽时居中/靠边"，实测卡片左缘会随
        //   输入框宽度漂移（差 8~17px），写成常量偏移永远对不准。
        //   这里直接把卡片（含阴影留白）的左上角钉在"输入框左下角 + 4px 间隙"：
        //     point.X = -CardPad          → 抵消 Child 的 Margin，卡片左缘与输入框左缘齐平
        //     point.Y = Height + 4 - CardPad → 卡片顶缘距输入框底缘 4px
        popup.CustomPopupPlacementCallback = (popupSize, targetSize, offset) =>
            new[]
            {
                new CustomPopupPlacement(
                    new Point(-KxDateTimePickerLayout.CardPad,
                              targetSize.Height + 4 - KxDateTimePickerLayout.CardPad),
                    PopupPrimaryAxis.Horizontal),
            };
        popup.Opened += (s, e) => { InvalidateVisual(); PopupOpened?.Invoke(this, EventArgs.Empty); };
        popup.Closed += (s, e) => { InvalidateVisual(); PopupClosed?.Invoke(this, EventArgs.Empty); };
        return popup;
    }

    /// <summary>造顶部大字（12 小时制，当前时间，不再区分"编辑时/编辑分"）。</summary>
    private TextBlock MakeBigText(string text)
    {
        var tb = new TextBlock
        {
            Text = text,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FontWeight = FontWeights.Bold,
            FontSize = 22,
        };
        tb.SetBinding(TextBlock.ForegroundProperty,
            new System.Windows.Data.Binding(nameof(AccentBrush)) { Source = this });
        return tb;
    }

    /// <summary>
    /// 造「上午 / 下午」标签。
    /// <para>【为什么保留点击】主要交互是把时针拖转一圈（跨 12 点自动翻转），
    /// 但总有用户只想"上午换下午、时间不变"，给一个显式入口，成本极低。</para>
    /// </summary>
    private TextBlock MakeAmPmText()
    {
        var tb = new TextBlock
        {
            Text = "上午",
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 10.5,
        };
        System.Windows.Automation.AutomationProperties.SetName(tb, "切换上午下午");
        tb.SetBinding(TextBlock.ForegroundProperty,
            new System.Windows.Data.Binding(nameof(MutedBrush)) { Source = this });
        return tb;
    }

    /// <summary>
    /// 造一个自绘次要按钮（圆角 Border + TextBlock）。
    /// <para>圆角/描边与 WinForms 侧 <c>KxPillButton</c>（Rounded 档）同口径：
    /// 半径取 <see cref="KxDateTimePickerLayout.BottomButtonCornerRadius"/>，
    /// 描边 1px 取输入框边框色——两栈并排看是同一个按钮，不是"一个系统按钮一个自绘按钮"。</para>
    /// </summary>
    private void AddButton(Canvas canvas, string text, double x, double y, double w, Action onClick)
    {
        var label = new TextBlock
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = 12,
            TextAlignment = TextAlignment.Center,
        };
        label.SetBinding(TextBlock.ForegroundProperty,
            new System.Windows.Data.Binding(nameof(ForeBrush)) { Source = this });

        var border = new Border
        {
            CornerRadius = new CornerRadius(KxDateTimePickerLayout.BottomButtonCornerRadius),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            Child = label,
        };
        border.SetBinding(Border.BackgroundProperty,
            new System.Windows.Data.Binding(nameof(ButtonSecondaryBackgroundBrush)) { Source = this });
        border.SetBinding(Border.BorderBrushProperty,
            new System.Windows.Data.Binding(nameof(InputBorderBrush)) { Source = this });

        // 悬停：描边换主色（浅灰底上比"整块变淡"更清晰，且不影响文字）；
        // 离开时恢复输入框边框色的绑定，换了主题也仍跟着走。
        border.MouseEnter += (s, e) => border.BorderBrush = AccentBrush;
        border.MouseLeave += (s, e) =>
        {
            border.Opacity = 1.0;
            border.SetBinding(Border.BorderBrushProperty,
                new System.Windows.Data.Binding(nameof(InputBorderBrush)) { Source = this });
        };
        border.MouseLeftButtonDown += (s, e) => border.Opacity = 0.72;
        border.MouseLeftButtonUp += (s, e) =>
        {
            border.Opacity = 1.0;
            onClick();
            e.Handled = true;
        };

        Place(border, x, y, w, KxDateTimePickerLayout.BottomHeight);
        canvas.Children.Add(border);
    }

    /// <summary>把元素按像素放到 Canvas 上（尺寸 + 左上角坐标）。</summary>
    private static void Place(FrameworkElement element, double x, double y, double w, double h)
    {
        element.Width = w;
        element.Height = h;
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
    }

    /// <summary>
    /// 把一段文字放进"占满槽位的居中宿主"，把宿主按像素放到 Canvas 上。
    /// <para>【为什么不能直接给 TextBlock 设 Width/Height】TextBlock 的文字是从内容区
    /// **顶部**开始排的；<c>VerticalAlignment=Center</c> 只决定 TextBlock 这个元素在父容器
    /// 里怎么摆，管不到"文字在 TextBlock 自身高度里的位置"。所以一旦给 TextBlock 显式
    /// 设了 Height（如「上午 / 下午」26、底部预览 32），文字就顶着上沿，比同行的按钮
    /// 与大字高出几个像素（2026-12-14 用户截图指出的问题）。</para>
    /// <para>做法：套一层同样尺寸的 Grid，让 TextBlock 保持自适应高度、靠
    /// <c>VerticalAlignment=Center</c> 在 Grid 里真正垂直居中；Grid 同时充当完整点击
    /// 热区（TextBlock 只有文字轮廓命中）。</para>
    /// </summary>
    private static Grid PlaceCenteredText(Canvas canvas, TextBlock text, double x, double y, double w, double h)
    {
        var host = new Grid
        {
            Width = w,
            Height = h,
            // 【为什么必须给透明背景】WPF 里 Background=null 的元素不参与命中测试：
            //   不设它，宿主 Grid 只是布局容器，点在文字以外的空白处（甚至文字笔画缝隙）
            //   都不会触发事件——「上午 / 下午」的整格热区会失效。Transparent 既不吃视觉，
            //   又能让整格接收鼠标。
            Background = Brushes.Transparent,
        };
        Canvas.SetLeft(host, x);
        Canvas.SetTop(host, y);
        host.Children.Add(text);
        canvas.Children.Add(host);
        return host;
    }

    /// <summary>按名称把宿主 Brush DP 绑到子控件。</summary>
    private void BindBrush(DependencyObject target, DependencyProperty property, string sourceName)
    {
        BindingOperations_SetBinding(target, property,
            new System.Windows.Data.Binding(sourceName) { Source = this });
    }

    /// <summary>SetBinding 的封装（避免每个调用都写 BindingOperations）。</summary>
    private static void BindingOperations_SetBinding(DependencyObject target, DependencyProperty property,
        System.Windows.Data.Binding binding)
    {
        System.Windows.Data.BindingOperations.SetBinding(target, property, binding);
    }

    /// <summary>从 Brush 取纯色（渐变取首色）。</summary>
    private static Color GetColor(Brush brush)
    {
        if (brush is SolidColorBrush scb) return scb.Color;
        if (brush is GradientBrush gb && gb.GradientStops.Count > 0) return gb.GradientStops[0].Color;
        return Colors.Gray;
    }

    // =====================================================================
    // 卡片状态刷新
    // =====================================================================

    /// <summary>
    /// 把表盘拖动产生的"越界小时"换算成日期：25 点 = 明天 1 点、-1 点 = 昨天 23 点。
    /// <para>【为什么要按增量算】表盘每次鼠标移动都会用"起点 + 累计角度"重算 Hour，
    /// 越界值会在 25、26… 上持续出现；如果每帧都按 FloorDiv 加一次日期，转一圈反而加了 12 天。
    /// 本方法用"总偏移 − 已加偏移"求增量，一次拖动只加一次。</para>
    /// <para>【为什么这里不归一化 Hour】拖动中 Hour 必须保持"连续越界值"（24、25…），
    /// 它和累计角度是一一对应的；一旦归一化成 0、1…，下一帧用同一个累计角度重算又回到 24、25，
    /// 日期就会被反复加。归一化只在松手时做（<see cref="OnDragFinished"/>）。</para>
    /// </summary>
    private void ApplyDialHourWrap()
    {
        int totalOffset = KxClockDialCore.FloorDiv(_dial.Hour, 24);
        int delta = totalOffset - _appliedDayOffset;
        if (delta == 0) return;

        _appliedDayOffset = totalOffset;
        DateTime newDate = _cal.SelectedDate.AddDays(delta);

        _syncing = true;
        try
        {
            _cal.ViewMonth = KxCalendarGridCore.NormalizeMonth(newDate);
            _cal.SelectedDate = newDate;
        }
        finally { _syncing = false; }
    }

    /// <summary>
    /// 松手：先把偏移归零，再把 Hour 归一化到 0~23。
    /// <para>【顺序不能反】若先归一化 Hour，会带着旧偏移触发 <see cref="ApplyDialHourWrap"/>：
    /// Hour 26 → 2 时 FloorDiv(2,24) − 1 = −1，日期反而退回一天。</para>
    /// </summary>
    private void OnDragFinished()
    {
        _appliedDayOffset = 0;

        int h = KxClockDialCore.Mod(_dial.Hour, 24);
        if (h != _dial.Hour)
        {
            _syncing = true;
            try { _dial.Hour = h; }
            finally { _syncing = false; }
        }

        RefreshBigText();
        RefreshFooter();
        PushToHost();
    }

    /// <summary>点「上午 / 下午」：12 小时制下平移 12 小时（10:30 ↔ 22:30）。</summary>
    private void ToggleAmPm()
    {
        // 先归零偏移再归一化，避免"越界小时 +12"被重复计日（拖动中正常点不到，防御）
        _appliedDayOffset = 0;
        _dial.Hour = KxClockDialCore.Mod(_dial.Hour + 12, 24);
        RefreshBigText();
        RefreshFooter();
        PushToHost();
    }

    /// <summary>刷新顶部大字（12 小时制）与上午/下午标签。</summary>
    private void RefreshBigText()
    {
        _hourBig.Text = KxClockDialCore.FormatHour12(_dial.Hour);
        _minuteBig.Text = _dial.Minute.ToString("00", CultureInfo.InvariantCulture);
        _amPm.Text = KxClockDialCore.FormatAmPm(_dial.Hour);
    }

    /// <summary>刷新底部预览。</summary>
    private void RefreshFooter()
    {
        _footer.Text = KxCalendarGridCore.FormatFooter(
            _cal.SelectedDate, KxClockDialCore.Mod(_dial.Hour, 24), _dial.Minute);
    }

    /// <summary>点【今天】：只改日期，时分不动。</summary>
    private void OnTodayClicked()
    {
        DateTime today = DateTime.Today;
        _syncing = true;
        try
        {
            _appliedDayOffset = 0;
            _cal.ViewMonth = KxCalendarGridCore.NormalizeMonth(today);
            _cal.SelectedDate = today;
        }
        finally { _syncing = false; }
        RefreshFooter();
        PushToHost();
    }

    /// <summary>点【现在】：日期 + 时分一起取当前时间。</summary>
    private void OnNowClicked()
    {
        DateTime now = DateTime.Now;
        _syncing = true;
        try
        {
            _appliedDayOffset = 0;
            _cal.ViewMonth = KxCalendarGridCore.NormalizeMonth(now);
            _cal.SelectedDate = now.Date;
            _dial.Hour = now.Hour;
            _dial.Minute = now.Minute;
        }
        finally { _syncing = false; }
        RefreshBigText();
        RefreshFooter();
        PushToHost();
    }

    // =====================================================================
    // 输入框绘制
    // =====================================================================

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var rect = new Rect(0.5, 0.5, Math.Max(0, w - 1), Math.Max(0, h - 1));
        var geo = new RectangleGeometry(rect, KxDateTimePickerLayout.FieldCornerRadius,
            KxDateTimePickerLayout.FieldCornerRadius);
        dc.DrawGeometry(InputBackgroundBrush, null, geo);

        bool active = _popup.IsOpen || _focused;
        Pen border = new(active ? AccentBrush : InputBorderBrush, 1);
        TryFreeze(border);
        dc.DrawGeometry(null, border, geo);

        // 文本（空值显示占位）
        double emSize = 13;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        string text = KxCalendarGridCore.FormatDisplay(Value, DisplayFormat) ?? string.Empty;
        bool empty = text.Length == 0;

        var ft = new FormattedText(empty ? PlaceholderText : text,
            CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, _typeface, emSize,
            empty ? MutedBrush : ForeBrush, dpi);
        double textLeft = KxDateTimePickerLayout.FieldTextIndent;
        double textMax = Math.Max(0, w - textLeft - KxDateTimePickerLayout.FieldIconWidth);
        ft.MaxTextWidth = textMax;
        ft.Trimming = TextTrimming.CharacterEllipsis;
        dc.DrawText(ft, new Point(textLeft, (h - ft.Height) / 2));

        // 右侧日历图标（与 WinForms 同一组线条）
        double iconCx = w - KxDateTimePickerLayout.FieldIconWidth / 2.0;
        double iconCy = h / 2.0;
        var pen = new Pen(MutedBrush, 1.3)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round,
        };
        TryFreeze(pen);

        double iw = 13;      // 日历框宽
        double ih = 12;      // 日历框高
        double left = iconCx - iw / 2;
        double top = iconCy - ih / 2;
        dc.DrawRoundedRectangle(null, pen, new Rect(left, top + 1.5, iw, ih), 2, 2);
        dc.DrawLine(pen, new Point(left, top + 4.5), new Point(left + iw, top + 4.5));
        dc.DrawLine(pen, new Point(left + 3.4, top), new Point(left + 3.4, top + 3));
        dc.DrawLine(pen, new Point(left + iw - 3.4, top), new Point(left + iw - 3.4, top + 3));
    }

    /// <summary>尝试冻结（不可冻结静默跳过）。</summary>
    private static void TryFreeze(Freezable f)
    {
        try { f.Freeze(); } catch (InvalidOperationException) { }
    }

    // =====================================================================
    // 交互
    // =====================================================================

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        Keyboard.Focus(this);
        TogglePopup();
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        _focused = true;
        InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        _focused = false;
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Enter || e.Key == Key.Space || e.Key == Key.Down)
        {
            TogglePopup();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _popup.IsOpen)
        {
            ClosePopup();
            e.Handled = true;
        }
    }

    /// <summary>打开 / 收起下拉（点整框或键盘打开都走这里）。</summary>
    public void TogglePopup()
    {
        if (_popup.IsOpen)
        {
            ClosePopup();
            return;
        }
        OpenPopup();
    }

    /// <summary>打开下拉：把 Value 同步进卡片后弹出。</summary>
    public void OpenPopup()
    {
        if (Value == null) SyncCardFromValue();   // 空值时以"现在"为起点（不写回 Value）
        _popup.IsOpen = true;
        InvalidateVisual();
    }

    /// <summary>收起下拉。</summary>
    public void ClosePopup()
    {
        _popup.IsOpen = false;
        InvalidateVisual();
    }

    /// <summary>是否已打开（供宿主 / 自动化探针查询）。</summary>
    public bool IsPopupOpen => _popup.IsOpen;

    /// <summary>控件卸载时关掉弹层（Popup 是独立 HWND，不关会残留在屏幕上）。</summary>
    protected override void OnVisualParentChanged(DependencyObject oldParent)
    {
        base.OnVisualParentChanged(oldParent);
        if (VisualParent == null) ClosePopup();
    }

    // =====================================================================
    // 无障碍（自绘控件必须自己造 AutomationPeer）
    // =====================================================================

    /// <summary>
    /// 自绘 FrameworkElement 默认没有 AutomationPeer，UIA 树里查不到它——
    /// 自动化工具报"找不到 起始时间"，读屏软件也读不到当前值。
    /// 这里按"可点击按钮"暴露，命名优先取宿主的 AutomationProperties.Name，
    /// 没设时退成当前值文本，保证永远有可读名称。
    /// </summary>
    protected override AutomationPeer OnCreateAutomationPeer()
        => new KxDateTimePickerAutomationPeer(this);

    /// <summary>KxDateTimePicker 的自动化节点（暴露 Invoke 模式，等价于点一下输入框）。</summary>
    private sealed class KxDateTimePickerAutomationPeer : FrameworkElementAutomationPeer, IInvokeProvider
    {
        public KxDateTimePickerAutomationPeer(KxDateTimePicker owner) : base(owner) { }

        protected override AutomationControlType GetAutomationControlTypeCore()
            => AutomationControlType.Button;

        protected override string GetClassNameCore() => nameof(KxDateTimePicker);

        protected override string GetNameCore()
        {
            string name = base.GetNameCore();
            if (!string.IsNullOrWhiteSpace(name)) return name;

            var owner = (KxDateTimePicker)Owner;
            return owner.Value.HasValue
                ? owner.Value.Value.ToString(owner.DisplayFormat, CultureInfo.CurrentUICulture)
                : owner.PlaceholderText;
        }

        /// <summary>FrameworkElementAutomationPeer 本身没有 InvokeCore，必须实现 IInvokeProvider。</summary>
        public void Invoke() => ((KxDateTimePicker)Owner).TogglePopup();

        public override object? GetPattern(PatternInterface patternInterface)
            => patternInterface == PatternInterface.Invoke
                ? this
                : base.GetPattern(patternInterface);
    }
}
