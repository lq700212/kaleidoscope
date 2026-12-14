---
name: "KxIconButton"
kind: "class"
stack: "wpf"
base: "Button"
category: "按钮"
aliases: ["图标按钮", "圆形按钮", "小按钮", "icon button", "动效按钮", "圆形入口"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxIconButton.cs"
line: 84
---

# KxIconButton

圆形图标按钮（26px），自带悬停柔光/按压回弹/点击涟漪，ClickMotion 选动效。

**不要用于**：带文字的主/次按钮（用 KxPrimaryButton 等样式键）

## 为什么库里这么实现

顶栏的配对/刷新/主题三个按钮最初是三个手写 ControlTemplate： · 每个按钮复制一遍 26px 圆钮的模板（悬停/按压/涟漪/动效各写一次，改一处漏两处）； · 图标用字体字符（⟳ / ☾ / Segoe MDL2），不同机器渲染粗细不一致，也没法做旋转； · 刷新按钮点下去"什么也没发生"——动效和命令没有绑定关系，纯靠 EventTrigger 碰运气。 本控件把"壳 + 动效"收成一个类：调用方只给图标和语义，动效由控件在 OnClick 里统一播放， 不会出现"加了命令忘了加动效"。

## 主要依赖属性

`Icon`, `IconSize`, `ClickMotion`, `MotionDuration`, `ShowMotionArc`, `HoverForeground`, `GlowBrush`, `RingBrush`, `RippleBrush`, `HoverSpinDegrees`, `IsNudging`

## 最小用法（摘自源码注释）

```xml
xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
<!-- 方式一：24 网格矢量路径（推荐，任意 DPI 线条一致） -->
<ui:KxIconButton Icon="M7,2 H17 A2,2 0 0 1 19,4 V20 ..."
ClickMotion="Wobble" ToolTip="手机扫码配对"
Foreground="{DynamicResource Brush.Muted}"
HoverForeground="{DynamicResource Brush.Primary}"
GlowBrush="{DynamicResource Brush.PrimaryDim}"
RingBrush="{DynamicResource Brush.PrimaryLine}"
RippleBrush="{DynamicResource Brush.Primary}"/>
<!-- 方式二：Content 放任意内容（例如太阳/月亮两个 Path 叠放） -->
<ui:KxIconButton ClickMotion="Flip">
<Grid Width="14" Height="14"> ... </Grid>
</ui:KxIconButton>
```

## 源码

`WPF/Views/KxIconButton.cs:84`
