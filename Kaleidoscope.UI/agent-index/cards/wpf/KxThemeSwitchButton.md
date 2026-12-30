---
name: "KxThemeSwitchButton"
kind: "class"
stack: "wpf"
base: "KxIconButton"
category: "按钮"
aliases: ["主题切换", "深浅色切换", "暗黑模式", "换肤按钮", "月亮太阳", "theme toggle"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxThemeSwitchButton.cs"
line: 84
---

# KxThemeSwitchButton

顶栏主题开关：月亮↔太阳单链形变，只绑 IsDarkTheme，不要再绑切换命令；换肤过渡配合 KxThemeRevealTransition（切深色收缩时按钮被旧图完整盖住、保持旧外观，收完才露出深色太阳）。

**不要用于**：普通 ToggleButton（用 KxSwitch）

## 为什么库里这么实现

主题按钮最初是宿主手写的 KxIconButton + 两个 Path + 一套 async 动画编排： · 动画时序（先注墨还是先变圆、主题在哪一拍切换）散落在宿主 code-behind； · 实心/空心用两套图形交叉淡入淡出，填充与描边的视觉重量差一个数量级， 看起来就是"实心突然消失、只剩一根线"； · 每个新项目都要把这段 200 行动画抄一遍，抄错时序就变成"月亮突然变太阳"。 本控件把视觉、月相几何与动画时序收成一个类，宿主只做一件事： <c>IsDarkTheme</c> 双向绑定到自己的主题状态。

## 主要依赖属性

`IsDarkTheme`

## 最小用法（摘自源码注释）

```xml
<code>
&lt;views:KxThemeSwitchButton
IsDarkTheme="{Binding IsDarkTheme, Mode=TwoWay}"
Foreground="{DynamicResource MutedBrush}"
HoverForeground="{DynamicResource PrimaryBrush}"
GlowBrush="{DynamicResource PrimaryDimBrush}"
RingBrush="{DynamicResource PrimaryLineBrush}"
RippleBrush="{DynamicResource PrimaryBrush}"/&gt;
</code>
宿主 ViewModel：
<code>
public bool IsDarkTheme
{
get => ThemeService.IsDark;
set
{
if (value == ThemeService.IsDark) return;
ThemeService.Apply(value);   // 内部播揭示过渡并换主题字典
Raise(nameof(IsDarkTheme));
}
}
</code>
```

## 源码

`WPF/Views/KxThemeSwitchButton.cs:84`
