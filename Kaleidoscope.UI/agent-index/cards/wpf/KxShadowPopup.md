---
name: "KxShadowPopup"
kind: "class"
stack: "wpf"
base: "Popup"
category: "容器"
aliases: ["阴影弹层", "Popup 留白补偿", "下拉弹层", "弹出卡片容器", "阴影卡片弹窗", "shadow popup"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxShadowPopup.cs"
line: 47
---

# KxShadowPopup

自动补偿 KxShadowCard 阴影留白的 Popup（V2.11.20）：Child 为 KxShadowCard 时按 EffectiveShadowMargin 自动设 HorizontalOffset/VerticalOffset，可见卡片左对齐目标左缘、顶边距目标底边 Gap（默认 4），随主题留白（浅 36/深 44）自动跟随；偏移归控件管，不要在宿主手算 -margin。

**不要用于**：普通 ComboBox 下拉（用 KxSelectBox）；不需要阴影留白补偿的普通 Popup

## 为什么库里这么实现

· KxShadowCard 为了容纳投影，会在卡片本体外自动留一圈「阴影留白」 （按投影 Blur/Depth 算：浅色 Fx.DialogShadow=36、深色=44）； · Popup 的定位原点是 Child 外框（含留白）的左上角，HorizontalOffset/VerticalOffset 也以它为基准——直接放 KxShadowCard 不补偿时，可见卡片会比目标控件向右下各偏出一圈留白； · 留白还会随主题切换在 36 ↔ 44 之间变化，宿主写死 -36 之类的常量迟早漂移。 本控件监听卡片留白变化并随 Opened / Gap 变化重算，宿主只写 Gap。 （V2.10.9 的 KxSelectBox 在控件内部手抄过同一段补偿逻辑；V2.11.20 起下沉到这里， KxSelectBox 模板与宿主 Popup 共用一份。）

## 主要依赖属性

`Gap`

## 最小用法（摘自源码注释）

```xml
&lt;ui:KxShadowPopup PlacementTarget="{Binding ElementName=TargetBox}"
StaysOpen="False" AllowsTransparency="True" PopupAnimation="Fade"
Gap="4"&gt;
&lt;ui:KxShadowCard CornerRadius="13" Padding="6"
Background="{DynamicResource PanelBrush}"
BorderBrush="{DynamicResource CardLineBrush}"
BorderThickness="1"
Shadow="{DynamicResource Fx.DialogShadow}"&gt;
…内容…
&lt;/ui:KxShadowCard&gt;
&lt;/ui:KxShadowPopup&gt;
```

## 源码

`WPF/Views/KxShadowPopup.cs:47`
