---
name: "KxShadowCard"
kind: "class"
stack: "wpf"
base: "ContentControl"
category: "容器"
aliases: ["阴影卡片", "投影卡片", "浮动卡片", "Popup 卡片", "弹层卡片", "菜单卡片", "圆角阴影", "阴影留白", "shadow card"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxShadowCard.cs"
line: 50
---

# KxShadowCard

圆角+独立投影层+自动阴影留白的通用卡片容器，Popup/页面/弹窗共用，避免 DropShadowEffect 被窗口矩形裁切或正文被位图化；模板自动给 PART_Card 挂 KxRoundedClip.ContentClip 裁内缘圆角（V2.11.20），子元素方角背景不会盖圆角。

**不要用于**：只需要普通无投影内容块（用 KxCard 样式键）；弹窗整体骨架（用 ChromeDialogWindow）

## 为什么库里这么实现

· WPF 的 <c>DropShadowEffect</c> 会超出元素矩形，而 Popup 是独立 HWND，窗口矩形等于 Child 的期望尺寸——直接把 Effect 挂在不留白的 Border 上，模糊/偏移被矩形硬裁， 圆角外侧变成直角灰边，看起来像“圆角没裁好”； · Effect 挂载层会位图化整棵内容（文字发虚），所以投影必须与内容分层： 投影层只放一个同圆角的空 Border，内容卡片层不挂 Effect； · 留白不能写死：投影大小随主题/宿主变化（浅色 Blur 36 / 深色 44），写死迟早被裁。 本控件默认<b>按 Shadow 的 BlurRadius / ShadowDepth 自动算留白</b>，换投影不用再改数字； 需要像素级锁定位置（已有 Popup 的偏移不能变）时再显式设 <c>ShadowMargin</c>。

## 主要依赖属性

`CornerRadius`, `ShadowMargin`, `Shadow`, `CardWidth`, `CardHeight`, `EffectiveShadowMargin`

## 最小用法（摘自源码注释）

```xml
xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
&lt;ui:KxShadowCard CornerRadius="13" Padding="6"
Background="{DynamicResource PanelBrush}"
BorderBrush="{DynamicResource CardLineBrush}"
BorderThickness="1"
Shadow="{DynamicResource Fx.DialogShadow}"
CardWidth="372"&gt;
&lt;StackPanel&gt;…菜单内容…&lt;/StackPanel&gt;
&lt;/ui:KxShadowCard&gt;
· 页面/弹窗里直接用：给内容外面包一层即可，形状与 Popup 里完全一致；
· Popup 里：把本控件直接当 Popup.Child（不要在外面再手写 Margin 留白）；
· <c>Width</c> = 整体宽度（含阴影留白）；想固定“卡片本体宽度”请用 <c>CardWidth</c>
<c>CardHeight</c>，控件会自动把留白加在外面；不设则随内容自适应。
```

## 源码

`WPF/Views/KxShadowCard.cs:50`
