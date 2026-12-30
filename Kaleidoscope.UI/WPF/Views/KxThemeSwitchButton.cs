using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// KxThemeSwitchButton —— 深色 / 浅色主题切换按钮（精致版）【V2.6.1；V2.11.11 连续形变；V2.11.13 光芒段加长；V2.11.14 光芒外扩缩短；V2.11.17 图标位默认 14px、可设 IconSize】。
    ///
    /// 【干什么】
    ///   一个开箱即用的主题开关：26px 圆形图标钮（外壳动效全部继承 <see cref="KxIconButton"/>），
    ///   图标位用同一个 <see cref="SunMoonGlyph"/> 做"太阳 ↔ 月亮"的连续单链形变（全程线描、没有填充）：
    ///     · 深 → 浅（太阳 → 月亮）：光芒向外扩散并越来越短、太阳圆同时放大成满月（圆到满月时
    ///       光芒刚好短到消失）→ 满月边缘收出缺口变月牙；
    ///     · 浅 → 深（月亮 → 太阳）：月牙铺满成满月 → 满月缩小成太阳圆的同一段里光芒从外围聚拢恢复成太阳。
    ///   每一段的起点形状就是上一段的终点，中途没有图层交叉淡入淡出，也没有折返；
    ///   月亮只用描边画（<see cref="SunMoonGlyph"/> 没有填充层），过渡靠边缘线与轮廓变化完成。
    ///
    /// 【为什么需要它（Sinan 2026-11-30 三次实机反馈）】
    ///   主题按钮最初是宿主手写的 KxIconButton + 两个 Path + 一套 async 动画编排：
    ///     · 动画时序（先变圆还是先换肤、主题在哪一拍切换）散落在宿主 code-behind；
    ///     · 实心/空心用两套图形交叉淡入淡出，填充与描边的视觉重量差一个数量级，
    ///       看起来就是"实心突然消失、只剩一根线"；
    ///     · 每个新项目都要把这段 200 行动画抄一遍，抄错时序就变成"月亮突然变太阳"。
    ///   本控件把视觉、太阳/月亮几何与动画时序收成一个类，宿主只做一件事：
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
    ///   需要与同组 20px 图标按钮视觉等大时，在实例上补 <c>IconSize="20"</c>；
    ///   不设则用本类默认 14px（V2.11.17 起；V2.11.15 曾把默认临时改为 20px，现回退）。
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
    ///   收缩方向（切深色）覆盖层不挖按钮孔，但在旧图上方叠「旧按钮区底色圆片 + 独立 SunMoonGlyph 图标镜像（旧前景色）」，
    ///   旧背景不变、本控件的连续形变全程可见（V2.11.12 修复 V2.11.9 整块遮住按钮导致"像没生效"）。
    ///
    /// 【三条纪律】
    ///   ① <b>不要再给按钮绑 Click/Command 去切主题</b>：控件会在动画第一拍自己翻转
    ///      <see cref="IsDarkTheme"/>（浅→深、深→浅都在点击瞬间），
    ///      宿主 Command 若也切一次，会和它互相覆盖，表现为"闪一下又变回去"。
    ///   ② <see cref="IsDarkTheme"/> 默认双向绑定；外部主动改（如 Ctrl+D 快捷键）时
    ///      控件不播动画，直接切到目标图标——快捷键要的是"立刻"，不是过渡。
    ///   ③ 颜色（Foreground / HoverForeground / GlowBrush / RingBrush / RippleBrush）
    ///      全部由宿主给，库内不写死品牌色；不设时退回 Foreground，不会缺色。
    ///
    /// 【动画时序（改之前先读）】
    ///   深→浅（太阳→月亮）：光芒外扩缩短 + 太阳圆放大成满月 同段并行 0.46s（两者同一 SineEase InOut
    ///     进度同步推进；圆到满月 R9 时 RayProgress 同步归零、光芒刚好在 r13 短到消失）
    ///     → 满月变月牙 0.18s；总 0.64s。
    ///   浅→深（月亮→太阳）：月牙变满月 0.18s → 满月缩成太阳圆 + 光芒从外围聚拢恢复 同段并行 0.46s
    ///     （严格时间倒放，圆与光芒同步）；总 0.64s。
    ///   <see cref="KxThemeRevealTransition"/> 的 560ms 揭示过渡只负责整窗换色：结束后按钮继续把
    ///   余下的光芒 / 月相做完（收缩方向镜像层移除时真实图标已由同一 DP 驱动到同一形态，无缝衔接）。
    ///   两个方向的换肤点都在<b>点击瞬间</b>（实机反馈：旧版等到动画中段 0.28s 才换，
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

        /// <summary>
        /// 图标显示边长默认值（14px，V2.11.17 恢复）。
        /// <para>
        /// 本类把继承自 <see cref="KxIconButton"/> 的 <see cref="KxIconButton.IconSize"/>
        /// 默认值覆盖为 14（基类其它图标按钮仍默认 20），图标 <see cref="SunMoonGlyph"/> 的
        /// Width / Height 跟随 IconSize。宿主如希望主题按钮与同组 20px 图标按钮（如司南
        /// 顶栏的手机 / 刷新按钮）视觉等大，在实例上显式设 <c>IconSize="20"</c> 即可。
        /// </para>
        /// </summary>
        private const double DefaultGlyphSize = 14.0;

        /// <summary>太阳 / 月亮合一图形（纯描边线描，无填充，见 <see cref="SunMoonGlyph"/>）。</summary>
        private readonly SunMoonGlyph _glyph;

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
            // V2.11.17：只覆盖主题按钮的 IconSize 默认值（14px），基类其它图标按钮保持 20。
            // 需要与同组 20px 图标按钮等大的宿主在实例上设 IconSize="20"。
            IconSizeProperty.OverrideMetadata(
                typeof(KxThemeSwitchButton),
                new PropertyMetadata(DefaultGlyphSize));
            DefaultStyleKeyProperty.OverrideMetadata(
                typeof(KxThemeSwitchButton),
                new FrameworkPropertyMetadata(typeof(KxThemeSwitchButton)));
        }

        /// <summary>
        /// 构造：建立一个 <see cref="SunMoonGlyph"/> 作为图标内容（太阳与月亮共用同一个图形，
        /// 形变阶段之间直接连续衔接），并设好默认尺寸与无障碍名。
        /// </summary>
        public KxThemeSwitchButton()
        {
            Width = 26;
            Height = 26;
            ClickMotion = KxIconMotion.None;
            ToolTip = "切换深色 / 浅色主题";
            AutomationProperties.SetName(this, "切换主题");

            _glyph = new SunMoonGlyph
            {
                StrokeThickness = 2.2,
                IsHitTestVisible = false
            };
            // 图标以按钮的 IconSize（本类默认 14，宿主可设 20）为显示边长，
            // 与模板 PART_Glyph 的 TemplateBinding IconSize 同源。
            _glyph.SetBinding(
                FrameworkElement.WidthProperty,
                new System.Windows.Data.Binding(nameof(IconSize)) { Source = this });
            _glyph.SetBinding(
                FrameworkElement.HeightProperty,
                new System.Windows.Data.Binding(nameof(IconSize)) { Source = this });
            _glyph.ShowStaticMoon();
            // 颜色跟随按钮 Foreground：悬停变色、主题换色都自动跟手，不用代码重设。
            _glyph.SetBinding(
                SunMoonGlyph.StrokeProperty,
                new System.Windows.Data.Binding(nameof(Foreground)) { Source = this });
            Content = _glyph;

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
        /// 动画期间连点直接忽略——上一轮还没走完就再点会让 IsDarkTheme 与图标状态错位。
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
        /// 播放一次完整的主题切换（0.64s = 光芒/圆主段 0.46s + 月相段 0.18s）：点击瞬间先换肤（两个方向的换肤点都在第 0 拍），
        /// 再让 <see cref="SunMoonGlyph"/> 按"同一条时间线"做连续形变；结束时收敛到静态图标。
        /// <para>
        /// 浅 → 深（月亮 → 太阳）：月牙变满月 → 满月缩回太阳圆且光芒从外围聚拢恢复；
        /// 深 → 浅（太阳 → 月亮）：光芒外扩缩短与太阳圆放大成满月并行（光芒刚好短到消失）→ 满月变月牙。
        /// 月亮全程线描无填充。
        /// </para>
        /// </summary>
        private async Task PlaySwitchAsync()
        {
            _switching = true;
            try
            {
                // ⓪ 换肤放在第 0 拍：页面立刻换主题，动画在新主题色上继续。
                //    早前版本等到动画中段才切，实机被反馈为"点了没反应、过一会儿才卡一下"。
                if (!IsDarkTheme)
                {
                    SetCurrentValue(IsDarkThemeProperty, true);
                    await _glyph.PlayToSunAsync();
                }
                else
                {
                    SetCurrentValue(IsDarkThemeProperty, false);
                    await _glyph.PlayToMoonAsync();
                }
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
        /// 把图标摆到与 <see cref="IsDarkTheme"/> 一致的静态状态：
        /// 清掉所有动画残留，太阳/月亮二选一显示。
        /// <para>动画结束、外部改值、初次加载三条路径都收敛到这里，保证没有"半透明卡住"的中间态。</para>
        /// </summary>
        private void UpdateStaticState()
        {
            if (_switching)
                return;

            if (IsDarkTheme)
                _glyph.ShowStaticSun();
            else
                _glyph.ShowStaticMoon();
        }
    }
}
