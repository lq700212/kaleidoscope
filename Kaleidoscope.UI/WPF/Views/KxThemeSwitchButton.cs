using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// KxThemeSwitchButton —— 深色 / 浅色主题切换按钮（精致版）【V2.6.1】。
    ///
    /// 【干什么】
    ///   一个开箱即用的主题开关：26px 圆形图标钮（外壳动效全部继承 <see cref="KxIconButton"/>），
    ///   图标位做"月亮 ↔ 太阳"的单向链形变过渡：
    ///     · 浅 → 深：线描月牙 →(注墨) 实心月牙 →(变圆) 满月 →(绽放) 太阳；
    ///     · 深 → 浅：太阳 →(收光) 满月 →(变缺) 实心月牙 →(抽墨) 线描月牙。
    ///   两个方向都只走一条单向链，每一段的起点形状等于上一段终点，中途没有折返。
    ///
    /// 【为什么需要它（Sinan 2026-11-30 三次实机反馈）】
    ///   主题按钮最初是宿主手写的 KxIconButton + 两个 Path + 一套 async 动画编排：
    ///     · 动画时序（先注墨还是先变圆、主题在哪一拍切换）散落在宿主 code-behind；
    ///     · 实心/空心用两套图形交叉淡入淡出，填充与描边的视觉重量差一个数量级，
    ///       看起来就是"实心突然消失、只剩一根线"；
    ///     · 每个新项目都要把这段 200 行动画抄一遍，抄错时序就变成"月亮突然变太阳"。
    ///   本控件把视觉、月相几何与动画时序收成一个类，宿主只做一件事：
    ///   <c>IsDarkTheme</c> 双向绑定到自己的主题状态。
    ///
    /// 【怎么用】
    ///   <code>
    ///   &lt;views:KxThemeSwitchButton
    ///       IsDarkTheme="{Binding IsDarkTheme, Mode=TwoWay}"
    ///       Foreground="{DynamicResource MutedBrush}"
    ///       HoverForeground="{DynamicResource PrimaryBrush}"
    ///       GlowBrush="{DynamicResource PrimaryDimBrush}"
    ///       RingBrush="{DynamicResource PrimaryLineBrush}"
    ///       RippleBrush="{DynamicResource PrimaryBrush}"/&gt;
    ///   </code>
    ///
    ///   宿主 ViewModel：
    ///   <code>
    ///   public bool IsDarkTheme
    ///   {
    ///       get => ThemeService.IsDark;
    ///       set
    ///       {
    ///           if (value == ThemeService.IsDark) return;
    ///           ThemeService.Apply(value);   // 内部播揭示过渡并换主题字典
    ///           Raise(nameof(IsDarkTheme));
    ///       }
    ///   }
    ///   </code>
    ///
    ///   【换肤过渡】主题字典替换是宿主自己的事（库不碰宿主资源键），
    ///   但"按钮圆心扩散 / 四周向按钮收缩"的双向圆形揭示过渡由库内 <see cref="KxThemeRevealTransition"/> 提供：
    ///   它在应用窗口里自动找到本控件做圆心与默认光晕色，宿主只需传换字典回调与方向（`converge: dark`——切深色
    ///   反向收缩、切浅色正向扩散）：
    ///   <code>
    ///   if (KxThemeRevealTransition.TryPlayForApplication(() =&gt; ApplyCore(dark), null, converge: dark))
    ///       return;        // 已播揭示过渡（回调已被调用）
    ///   ApplyCore(dark);   // 启动阶段主窗未可见时直接换
    ///   </code>
    ///   收缩方向（切深色）覆盖层完整盖住按钮（不挖按钮孔），旧图连同旧按钮一起缩向圆心，
    ///   本控件的月相形变仍在覆盖层下方按原时序进行，收缩结束移除覆盖层后才露出深色太阳。
    ///
    /// 【三条纪律】
    ///   ① <b>不要再给按钮绑 Click/Command 去切主题</b>：控件会在动画的对应拍子自己翻转
    ///      <see cref="IsDarkTheme"/>（浅→深在第三段开头、深→浅在第一段开头），
    ///      宿主 Command 若也切一次，会和它互相覆盖，表现为"闪一下又变回去"。
    ///   ② <see cref="IsDarkTheme"/> 默认双向绑定；外部主动改（如 Ctrl+D 快捷键）时
    ///      控件不播动画，直接切到目标图标——快捷键要的是"立刻"，不是过渡。
    ///   ③ 颜色（Foreground / HoverForeground / GlowBrush / RingBrush / RippleBrush）
    ///      全部由宿主给，库内不写死品牌色；不设时退回 Foreground，不会缺色。
    ///
    /// 【动画时序（改之前先读）】
    ///   浅→深：[切主题 + 注墨 0.12s] → 变圆 0.16s → 太阳绽放 0.16s
    ///   深→浅：[切主题 + 太阳收光] 0.16s → 变缺 0.16s → 抽墨 0.12s
    ///   两个方向的换肤点都在<b>点击瞬间</b>（实机反馈：等 0.28s 到"满月"再换，
    ///   用户感知是"点了没反应、过一会儿才卡一下"）。背景先变，图标动画在
    ///   新主题色上继续，响应与动效都不丢。
    /// </summary>
    public class KxThemeSwitchButton : KxIconButton
    {
        /// <summary>
        /// 当前是否深色主题（勾选语义）。
        /// <para>默认双向绑定：控件在动画中途翻转它，宿主在 setter 里换主题字典即可。</para>
        /// </summary>
        public static readonly DependencyProperty IsDarkThemeProperty = DependencyProperty.Register(
            nameof(IsDarkTheme), typeof(bool), typeof(KxThemeSwitchButton),
            new FrameworkPropertyMetadata(
                false,
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                OnIsDarkThemeChanged));

        /// <summary>图标显示边长（与 KxIconButton.IconSize 默认值一致）。</summary>
        private const double GlyphSize = 14.0;

        /// <summary>太阳/月亮的 24 单位设计坐标系。</summary>
        private const double DesignSize = 24.0;

        /// <summary>月相/交叉淡化的单段时长（秒）。</summary>
        private const double SegmentSeconds = 0.16;

        /// <summary>"注墨 / 抽墨"单段时长（秒）。</summary>
        private const double InkSeconds = 0.12;

        /// <summary>太阳图标宿主（含缩放变换，动画直接操作它）。</summary>
        private readonly Viewbox _sunGlyph;

        /// <summary>太阳的缩放变换（与月相缩放分层，交叉过渡互不覆盖）。</summary>
        private readonly ScaleTransform _sunScale;

        /// <summary>月相图形（同一几何同时画填充与描边，见 <see cref="MoonPhaseGlyph"/>）。</summary>
        private readonly MoonPhaseGlyph _moonGlyph;

        /// <summary>月相的缩放变换。</summary>
        private readonly ScaleTransform _moonScale;

        /// <summary>动画进行中标志：挡住连点与外部属性回写造成的状态错乱。</summary>
        private bool _switching;

        /// <summary>
        /// 静态构造：把默认样式键指向自己的类型。
        /// <para>
        /// WPF 的 DefaultStyleKey 是"按类型查隐式样式"。父类 KxIconButton 已把它固定成
        /// typeof(KxIconButton)，子类不重设的话，Generic.xaml 里给本控件写的默认配色
        /// （FgDim / Primary / DimPriBg / PrimaryRing）永远不会被应用——宿主会看到一个
        /// 黑图标、无悬停效果的按钮。每个下沉子类都必须重新 OverrideMetadata。
        /// </para>
        /// </summary>
        static KxThemeSwitchButton()
        {
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(KxThemeSwitchButton),
                new FrameworkPropertyMetadata(typeof(KxThemeSwitchButton)));
        }

        /// <summary>
        /// 构造：建立"太阳 + 月相"两个图层的视觉树，并设好默认尺寸与无障碍名。
        /// <para>
        /// 【为什么在构造函数里建视觉树，而不是写进 Generic.xaml 的 Style Setter】
        /// Style Setter 里的 UIElement 会被多个实例共享，第二个实例就会报
        /// "元素已经是另一个元素的逻辑子级"。代码构建保证每个按钮各有一份。
        /// </para>
        /// </summary>
        public KxThemeSwitchButton()
        {
            Width = 26;
            Height = 26;
            ClickMotion = KxIconMotion.None;
            ToolTip = "切换深色 / 浅色主题";
            AutomationProperties.SetName(this, "切换主题");

            // ---------- 太阳层：深色主题显示（点它回浅色） ----------
            _sunScale = new ScaleTransform(1, 1);
            _sunGlyph = new Viewbox
            {
                Width = GlyphSize,
                Height = GlyphSize,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _sunScale,
                Opacity = 0,
                IsHitTestVisible = false
            };

            var sunCanvas = new Canvas { Width = DesignSize, Height = DesignSize };
            var sunPath = new Path
            {
                Data = Geometry.Parse(
                    "M12,8 A4,4 0 1 0 12,16 A4,4 0 1 0 12,8 Z " +
                    "M12,1 V3 M12,21 V23 M1,12 H3 M21,12 H23 " +
                    "M4.22,4.22 L5.64,5.64 M18.36,18.36 L19.78,19.78 " +
                    "M19.78,4.22 L18.36,5.64 M5.64,18.36 L4.22,19.78"),
                StrokeThickness = 2.2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round
            };
            // 颜色跟随按钮 Foreground：悬停变色、主题换色都自动跟手，不用代码重设。
            sunPath.SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = this });
            sunCanvas.Children.Add(sunPath);
            _sunGlyph.Child = sunCanvas;

            // ---------- 月亮层：浅色主题显示（点它进深色） ----------
            _moonScale = new ScaleTransform(1, 1);
            _moonGlyph = new MoonPhaseGlyph
            {
                Width = GlyphSize,
                Height = GlyphSize,
                StrokeThickness = 2.2,
                Phase = 1,
                FillOpacity = 0,
                StrokeOpacity = 1,
                IsHitTestVisible = false,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = _moonScale
            };
            _moonGlyph.SetBinding(MoonPhaseGlyph.FillProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = this });
            _moonGlyph.SetBinding(MoonPhaseGlyph.StrokeProperty, new System.Windows.Data.Binding(nameof(Foreground)) { Source = this });

            var host = new Grid
            {
                Width = GlyphSize,
                Height = GlyphSize,
                RenderTransformOrigin = new Point(0.5, 0.5)
            };
            host.Children.Add(_sunGlyph);
            host.Children.Add(_moonGlyph);
            Content = host;

            // 初次挂载时按 IsDarkTheme 摆好静态图标（绑定值通常在 Loaded 前已就位）。
            Loaded += (_, __) => UpdateStaticState();
        }

        /// <summary>
        /// 当前是否深色主题。true = 深色（显示太阳），false = 浅色（显示月亮）。
        /// <para>默认双向绑定，控件在动画中途翻转它；外部改它则直接切图标、不播动画。</para>
        /// </summary>
        public bool IsDarkTheme
        {
            get => (bool)GetValue(IsDarkThemeProperty);
            set => SetValue(IsDarkThemeProperty, value);
        }

        /// <summary>
        /// 点击：先走基类（涟漪 + Click 事件），再启动主题形变动画。
        /// <para>
        /// 动画期间连点直接忽略——上一轮还没走到"切主题"那一拍，再点会让
        /// IsDarkTheme 与图标状态错位（表现为月亮和太阳同时半透明卡住）。
        /// </para>
        /// </summary>
        protected override void OnClick()
        {
            if (_switching)
                return;

            base.OnClick();
            _ = PlaySwitchAsync();
        }

        /// <summary>
        /// 播放一次完整的主题切换（0.44s）：按当前 IsDarkTheme 选方向，
        /// 结束时清动画并把静态图标摆正（异常/快速连点也能收敛到正确状态）。
        /// </summary>
        private async Task PlaySwitchAsync()
        {
            _switching = true;
            try
            {
                if (!IsDarkTheme)
                    await PlayMoonToSunAsync();
                else
                    await PlaySunToMoonAsync();
            }
            catch
            {
                // 动效是锦上添花，绝不能因为它把主题切换卡死；
                // 真正的状态收敛在 finally 的 UpdateStaticState 里。
            }
            finally
            {
                _switching = false;
                UpdateStaticState();
            }
        }

        /// <summary>
        /// 浅 → 深：点击瞬间先换肤，再播"注墨 → 变圆 → 绽成太阳"。三段共 0.44s。
        /// </summary>
        private async Task PlayMoonToSunAsync()
        {
            // ⓪ 换肤放在第 0 拍：页面立刻变深，动画在深色底上继续。
            //    早前版本等到"满月"（0.28s 后）才切，实机被反馈为"点击后响应慢/卡顿"。
            SetCurrentValue(IsDarkThemeProperty, true);

            // ① 注墨：同一月牙轮廓，描边淡出、填充淡入，形状全程不动。
            await _moonGlyph.PlayInkAsync(InkSeconds, 0, 1);

            // ② 月牙 → 满月：Phase 1→0，月亮慢慢变圆满，没有倒退。
            await _moonGlyph.PlayPhaseAsync(SegmentSeconds, 1, 0);

            // ③ 满月 → 太阳：满月缩小淡出，太阳从同样小的尺寸放大淡入。
            FadeTo(_moonGlyph, 0, SegmentSeconds);
            ScaleTo(_moonScale, 0.72, SegmentSeconds);
            FadeTo(_sunGlyph, 1, SegmentSeconds);
            ScaleTo(_sunScale, 0.72, 1, SegmentSeconds);
            await Task.Delay(TimeSpan.FromSeconds(SegmentSeconds));
        }

        /// <summary>
        /// 深 → 浅：太阳"收光"成满月，再一路变缺、抽墨成线描月牙。三段共 0.44s，与反方向对称。
        /// </summary>
        private async Task PlaySunToMoonAsync()
        {
            // ① 太阳 → 满月：月相先摆成"实心满月"再淡入，避免先冒出一圈空心线再被填充的闪变。
            _moonGlyph.Phase = 0;
            _moonGlyph.FillOpacity = 1;
            _moonGlyph.StrokeOpacity = 0;
            SetCurrentValue(IsDarkThemeProperty, false);
            FadeTo(_sunGlyph, 0, SegmentSeconds);
            ScaleTo(_sunScale, 0.72, SegmentSeconds);
            FadeTo(_moonGlyph, 1, SegmentSeconds);
            ScaleTo(_moonScale, 0.72, 1, SegmentSeconds);
            await Task.Delay(TimeSpan.FromSeconds(SegmentSeconds));

            // ② 满月 → 月牙：Phase 0→1。
            await _moonGlyph.PlayPhaseAsync(SegmentSeconds, 0, 1);

            // ③ 抽墨：同一月牙轮廓，填充淡出、描边淡入 → 与静态线描图标严格重合。
            await _moonGlyph.PlayInkAsync(InkSeconds, 1, 0);
        }

        /// <summary>
        /// 外部改 <see cref="IsDarkTheme"/>（快捷键/配置重载）时的处理：
        /// 动画中跳过（动画自己会收敛），否则直接切静态图标、不播过渡。
        /// </summary>
        private static void OnIsDarkThemeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            KxThemeSwitchButton button = (KxThemeSwitchButton)d;
            if (!button._switching)
                button.UpdateStaticState();
        }

        /// <summary>
        /// 把两个图层摆到与 <see cref="IsDarkTheme"/> 一致的静态状态：
        /// 清掉所有动画残留，太阳/月亮二选一显示，缩放复位为 1。
        /// <para>动画结束、外部改值、初次加载三条路径都收敛到这里，保证没有"半透明卡住"的中间态。</para>
        /// </summary>
        private void UpdateStaticState()
        {
            if (_switching)
                return;

            _sunGlyph.BeginAnimation(OpacityProperty, null);
            _sunScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _sunScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            _moonGlyph.BeginAnimation(OpacityProperty, null);
            _moonScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            _moonScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);

            _sunGlyph.Opacity = IsDarkTheme ? 1 : 0;
            _sunScale.ScaleX = 1;
            _sunScale.ScaleY = 1;

            _moonGlyph.Reset();                       // 回线描月牙并清掉墨量动画
            _moonGlyph.Opacity = IsDarkTheme ? 0 : 1; // Reset 会 ClearValue(Opacity)，这里补回显示状态
            _moonScale.ScaleX = 1;
            _moonScale.ScaleY = 1;
        }

        /// <summary>
        /// 透明度缓动过渡（从元素当前 Opacity 到 <paramref name="to"/>）。
        /// 用 <see cref="FillBehavior.HoldEnd"/> 保持终态，最后统一由 UpdateStaticState 清掉。
        /// </summary>
        private static void FadeTo(UIElement target, double to, double seconds)
        {
            target.BeginAnimation(
                OpacityProperty,
                new DoubleAnimation(target.Opacity, to, TimeSpan.FromSeconds(seconds))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
                    FillBehavior = FillBehavior.HoldEnd
                });
        }

        /// <summary>缩放过渡（X/Y 同值）：从 <paramref name="from"/> 到 <paramref name="to"/>。</summary>
        private static void ScaleTo(ScaleTransform scale, double from, double to, double seconds)
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseInOut };
            var duration = TimeSpan.FromSeconds(seconds);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,
                new DoubleAnimation(from, to, duration) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty,
                new DoubleAnimation(from, to, duration) { EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
        }

        /// <summary>缩放过渡（X/Y 同值）：从当前 ScaleX 到 <paramref name="to"/>。</summary>
        private static void ScaleTo(ScaleTransform scale, double to, double seconds) =>
            ScaleTo(scale, scale.ScaleX, to, seconds);
    }
}
