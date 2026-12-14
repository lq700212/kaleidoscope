---
name: "KxToolGroup"
kind: "class"
stack: "wpf"
base: "ItemsControl"
category: "容器"
aliases: ["工具组", "图标组", "玻璃胶囊", "toolbar"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxToolGroup.cs"
line: 38
---

# KxToolGroup

把 2~5 个小控件装进一个玻璃胶囊（统一底/边框/圆角）。

## 为什么库里这么实现

顶栏"配对 / 刷新 / 主题"三个按钮原本各自散放，右侧紧挨着窗口控制按钮（— ▢ ✕）， 用户会把它们误认成窗口按钮；三个按钮还要各自写 Margin 调间距。 本控件把"边框 + 胶囊 + 间距"收进一个 ItemsControl： · 只用其中一个按钮 → 直接 new <see cref="KxIconButton"/>，不套组； · 三个一起用 → 把它们作为子项放进 KxToolGroup，外观由宿主给 Background/BorderBrush。

## 主要依赖属性

`Spacing`

## 最小用法（摘自源码注释）

```xml
xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
<ui:KxToolGroup Background="{DynamicResource Brush.PanelSoft}"
BorderBrush="{DynamicResource Brush.Border}"
BorderThickness="1" Padding="2" Spacing="1">
<ui:KxIconButton Icon="..." ClickMotion="Wobble"/>
<ui:KxIconButton Icon="..." ClickMotion="Spin" ShowMotionArc="True"/>
<ui:KxIconButton ClickMotion="Flip"> ... </ui:KxIconButton>
</ui:KxToolGroup>
```

## 源码

`WPF/Views/KxToolGroup.cs:38`
