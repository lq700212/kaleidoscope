using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Kaleidoscope.UI.Views
{
    /// <summary>
    /// KxRoundedClip —— 圆角矩形裁剪附加属性【V2.3.1；V2.10.8 增 ContentClip 自动内缘裁剪】。
    ///
    /// 为什么需要它：WPF 的 Border.CornerRadius 只裁自身背景/边框，**不裁子元素**——
    /// 卡片里放卡头/表头/图片等自带方角背景的子元素时，子元素四角会盖过卡片的圆角弧线，
    /// 看起来"外壳圆、内容直角"（ProductionStatistics 主表格 DataGrid 是实际案例；
    /// RFIDPostPro 卡片被 BandHeader 方底盖掉四角即"圆角残缺"）。
    /// 标准解法是给元素挂 Clip=RectangleGeometry(圆角矩形)，本类把套路收拢成两个附加属性：
    ///
    /// ① <b><see cref="RadiusProperty"/>（Radius，裁元素自己）</b>——给单个方角元素（DataGrid/图片）
    ///   手算并指定裁剪半径：
    ///   &lt;DataGrid ui:KxRoundedClip.Radius="12" ... /&gt;
    ///
    /// ② <b><see cref="ContentClipProperty"/>（ContentClip，裁 Border 的内容）</b>——推荐卡片用：
    ///   只挂在带 CornerRadius 的 Border 上，自动给 Border.Child 挂内缘圆角裁剪，半径 =
    ///   外圆角 − 边框厚度 − 内边距（四角取最小，≤0 不裁）：
    ///   &lt;Border CornerRadius="13" BorderThickness="1" ui:KxRoundedClip.ContentClip="True"&gt;
    ///     &lt;Grid&gt;…卡头/表头/内容…&lt;/Grid&gt;
    ///   &lt;/Border&gt;
    ///   贴边卡片（CornerRadius=13、边框=1、Padding=0）自动得到 12；带内边距的卡片内容
    ///   不贴边，自动不裁；切主题改圆角/边框/内边距、换 Child 后自动重新同步，不用手算数字。
    ///
    /// 做什么：Radius 在 Loaded/SizeChanged 时按元素**实际尺寸**同步裁剪几何
    ///   （几何实例按元素复用，拖拽缩放高频触发零分配）；Radius=0 时摘除裁剪恢复方角。
    ///   语义与 ChromeBorderlessWindow.UpdateRootClip（根框架整体裁剪：Clip 挂元素自身、
    ///   坐标取元素自己的 (0,0,ActualWidth,ActualHeight)、半径=属性全值）同源，但作为
    ///   公共附加属性开放给任意元素；与 ChromeDialogWindow 的"卡片内容内缘裁剪"
    ///   （半径=外弧−1px、Clip 挂 Child）是两种口径，按需选用，勿混为一谈。
    ///
    /// 怎么改：宿主零代码；两种用法不要叠在同一个 Border 上——
    ///   · Radius 挂在 Border 自身会连 1px 边框的圆弧一起裁掉，所以卡片用 ContentClip 裁 Child；
    ///   · ContentClip 会接管 Child 的 Clip（等价于在 Child 上挂 Radius）；Child 若还需要别的裁剪，套一层容器。
    /// </summary>
    public static class KxRoundedClip
    {
        /// <summary>圆角半径（逻辑像素）。0=不裁（默认）；>0=按元素实际尺寸裁圆角矩形。</summary>
        public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached(
            "Radius", typeof(double), typeof(KxRoundedClip),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender, OnRadiusChanged));

        /// <summary>
        /// 是否自动给 Border 的内容（Child）挂内缘圆角裁剪（V2.10.8）。false=不裁（默认）。
        /// 挂在带 CornerRadius 的 Border 上；半径自动按 外圆角 − 边框 − 内边距 计算，
        /// 并随 CornerRadius / BorderThickness / Padding / Child 变化同步（无需手算 12 这类数字）。
        /// 只对 Border 生效，挂到其它类型静默忽略；会接管 Child 的 Clip。
        /// </summary>
        public static readonly DependencyProperty ContentClipProperty = DependencyProperty.RegisterAttached(
            "ContentClip", typeof(bool), typeof(KxRoundedClip),
            new PropertyMetadata(false, OnContentClipChanged));

        /// <summary>私有：按元素挂"已就绪的裁剪几何"，尺寸/半径变化只改参数不重建</summary>
        private static readonly DependencyProperty GeometryProperty = DependencyProperty.RegisterAttached(
            "Geometry", typeof(RectangleGeometry), typeof(KxRoundedClip), new PropertyMetadata(null));

        /// <summary>私有：是否已挂钩 Loaded/SizeChanged（保证只挂一次）</summary>
        private static readonly DependencyProperty HookedProperty = DependencyProperty.RegisterAttached(
            "Hooked", typeof(bool), typeof(KxRoundedClip), new PropertyMetadata(false));

        /// <summary>私有：ContentClip 是否已挂钩 Border 的事件（保证只挂一次）</summary>
        private static readonly DependencyProperty ContentHookedProperty = DependencyProperty.RegisterAttached(
            "ContentHooked", typeof(bool), typeof(KxRoundedClip), new PropertyMetadata(false));

        /// <summary>私有：ContentClip 当前给哪个 Child 挂了裁剪（Child 被换掉时先给旧 Child 摘掉）</summary>
        private static readonly DependencyProperty ContentChildProperty = DependencyProperty.RegisterAttached(
            "ContentChild", typeof(FrameworkElement), typeof(KxRoundedClip), new PropertyMetadata(null));

        private static readonly DependencyPropertyDescriptor CornerRadiusDescriptor =
            DependencyPropertyDescriptor.FromProperty(Border.CornerRadiusProperty, typeof(Border));

        private static readonly DependencyPropertyDescriptor BorderThicknessDescriptor =
            DependencyPropertyDescriptor.FromProperty(Border.BorderThicknessProperty, typeof(Border));

        private static readonly DependencyPropertyDescriptor PaddingDescriptor =
            DependencyPropertyDescriptor.FromProperty(Border.PaddingProperty, typeof(Border));

        public static double GetRadius(DependencyObject obj) { return (double)obj.GetValue(RadiusProperty); }
        public static void SetRadius(DependencyObject obj, double value) { obj.SetValue(RadiusProperty, value); }

        public static bool GetContentClip(DependencyObject obj) { return (bool)obj.GetValue(ContentClipProperty); }
        public static void SetContentClip(DependencyObject obj, bool value) { obj.SetValue(ContentClipProperty, value); }

        private static RectangleGeometry GetGeometry(DependencyObject obj) { return (RectangleGeometry)obj.GetValue(GeometryProperty); }
        private static void SetGeometry(DependencyObject obj, RectangleGeometry value) { obj.SetValue(GeometryProperty, value); }
        private static bool GetHooked(DependencyObject obj) { return (bool)obj.GetValue(HookedProperty); }
        private static void SetHooked(DependencyObject obj, bool value) { obj.SetValue(HookedProperty, value); }
        private static bool GetContentHooked(DependencyObject obj) { return (bool)obj.GetValue(ContentHookedProperty); }
        private static void SetContentHooked(DependencyObject obj, bool value) { obj.SetValue(ContentHookedProperty, value); }
        private static FrameworkElement? GetContentChild(DependencyObject obj) { return (FrameworkElement?)obj.GetValue(ContentChildProperty); }
        private static void SetContentChild(DependencyObject obj, FrameworkElement? value) { obj.SetValue(ContentChildProperty, value); }

        /// <summary>
        /// 半径变化入口：首次使用时挂钩（Loaded/SizeChanged）+ 建几何；之后只同步参数。
        /// 只支持 FrameworkElement（裁剪坐标取实际尺寸）；挂到别的类型静默忽略不抛异常。
        /// </summary>
        private static void OnRadiusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var el = d as FrameworkElement;
            if (el == null) return;

            if (!GetHooked(el))
            {
                el.SizeChanged += OnSizeChanged;
                el.Loaded += OnLoaded;
                SetHooked(el, true);
            }

            var geo = GetGeometry(el);
            if (geo == null)
            {
                geo = new RectangleGeometry();
                SetGeometry(el, geo);
            }
            double r = (double)e.NewValue;
            geo.RadiusX = r;
            geo.RadiusY = r;
            // 半径=0：摘掉裁剪（恢复默认方角）；>0：立即按当前尺寸挂上（未布局时矩形会跳过，等 SizeChanged 再来）
            el.Clip = r > 0 ? geo : null;
            更新矩形(el, geo);
        }

        private static void OnSizeChanged(object sender, SizeChangedEventArgs e) { 刷新((FrameworkElement)sender); }
        private static void OnLoaded(object sender, RoutedEventArgs e) { 刷新((FrameworkElement)sender); }

        /// <summary>按元素当前实际尺寸重算裁剪矩形（Loaded/SizeChanged 统一入口）</summary>
        private static void 刷新(FrameworkElement el)
        {
            var geo = GetGeometry(el);
            if (geo == null) return;
            更新矩形(el, geo);
        }

        /// <summary>更新几何矩形；元素未布局（0 尺寸）时跳过，等下次 SizeChanged 再来</summary>
        private static void 更新矩形(FrameworkElement el, RectangleGeometry geo)
        {
            if (el.ActualWidth <= 0 || el.ActualHeight <= 0) return;
            geo.Rect = new Rect(0, 0, el.ActualWidth, el.ActualHeight);
        }

        // ==================== ContentClip：Border 内容的内缘圆角裁剪 ====================

        /// <summary>ContentClip 开关变化：挂钩/解钩 Border 的 Loaded / SizeChanged / LayoutUpdated 与三个圆角相关 DP，并立刻同步一次。</summary>
        private static void OnContentClipChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var border = d as Border;
            if (border == null) return; // 只支持 Border；挂到其它类型静默忽略

            if ((bool)e.NewValue)
            {
                if (!GetContentHooked(border))
                {
                    border.Loaded += OnContentBorderLoaded;
                    border.SizeChanged += OnContentBorderSizeChanged;
                    border.LayoutUpdated += OnContentBorderLayoutUpdated;
                    CornerRadiusDescriptor.AddValueChanged(border, OnContentBorderStyleChanged);
                    BorderThicknessDescriptor.AddValueChanged(border, OnContentBorderStyleChanged);
                    PaddingDescriptor.AddValueChanged(border, OnContentBorderStyleChanged);
                    SetContentHooked(border, true);
                }
            }
            else if (GetContentHooked(border))
            {
                border.Loaded -= OnContentBorderLoaded;
                border.SizeChanged -= OnContentBorderSizeChanged;
                border.LayoutUpdated -= OnContentBorderLayoutUpdated;
                CornerRadiusDescriptor.RemoveValueChanged(border, OnContentBorderStyleChanged);
                BorderThicknessDescriptor.RemoveValueChanged(border, OnContentBorderStyleChanged);
                PaddingDescriptor.RemoveValueChanged(border, OnContentBorderStyleChanged);
                SetContentHooked(border, false);
            }

            SyncContentClip(border);
        }

        private static void OnContentBorderLoaded(object sender, RoutedEventArgs e) { SyncContentClip((Border)sender); }
        private static void OnContentBorderSizeChanged(object sender, SizeChangedEventArgs e) { SyncContentClip((Border)sender); }
        private static void OnContentBorderStyleChanged(object sender, EventArgs e) { SyncContentClip((Border)sender); }

        /// <summary>LayoutUpdated 只做轻量引用比较：Child 被换掉时才重新同步（XAML 里 Child 赋值晚于属性设置时靠它兜底）</summary>
        private static void OnContentBorderLayoutUpdated(object sender, EventArgs e)
        {
            var border = sender as Border;
            if (border == null) return;
            if (!ReferenceEquals(border.Child as FrameworkElement, GetContentChild(border)))
            {
                SyncContentClip(border);
            }
        }

        /// <summary>
        /// 把 Border.Child 同步成当前应有的裁剪状态：
        /// 关闭或 Child 被换掉时先给旧 Child 摘裁（Radius=0），再给当前 Child 设自动内缘半径。
        /// </summary>
        private static void SyncContentClip(Border border)
        {
            bool on = GetContentClip(border);
            var child = on ? border.Child as FrameworkElement : null;
            var prev = GetContentChild(border);

            if (prev != null && !ReferenceEquals(prev, child))
            {
                SetRadius(prev, 0);
                SetContentChild(border, null);
            }

            if (child == null) return;

            SetRadius(child, ComputeContentRadius(border));
            SetContentChild(border, child);
        }

        /// <summary>
        /// 计算内容的内缘圆角半径：外圆角 − 边框厚度 − 内边距（四角取最小，≤0 归零=不裁）。
        /// 贴边卡片（CornerRadius=13 / 边框=1 / Padding=0）→ 12；
        /// 带内边距的卡片内容不贴边，半径相应变小或为 0，不会误裁卡片内部内容。
        /// 四角不一致时取最小统一裁（KxRoundedClip 的 RectangleGeometry 只支持统一半径）。
        /// </summary>
        private static double ComputeContentRadius(Border border)
        {
            CornerRadius c = border.CornerRadius;
            Thickness t = border.BorderThickness;
            Thickness p = border.Padding;
            double tl = c.TopLeft - Math.Max(t.Left + p.Left, t.Top + p.Top);
            double tr = c.TopRight - Math.Max(t.Right + p.Right, t.Top + p.Top);
            double br = c.BottomRight - Math.Max(t.Right + p.Right, t.Bottom + p.Bottom);
            double bl = c.BottomLeft - Math.Max(t.Left + p.Left, t.Bottom + p.Bottom);
            double min = Math.Min(Math.Min(tl, tr), Math.Min(br, bl));
            return min > 0 ? min : 0;
        }
    }
}
