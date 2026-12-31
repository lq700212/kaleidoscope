---
name: "KxThemeSwitchButton"
kind: "class"
stack: "wpf"
base: "KxIconButton"
category: "按钮"
aliases: ["主题切换", "深浅色切换", "暗黑模式", "换肤按钮", "月亮太阳", "theme toggle"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxThemeSwitchButton.cs"
line: 90
---

# KxThemeSwitchButton

顶栏主题开关：太阳↔月亮单链连续形变（深→浅：光芒向外扩散并越来越短 + 太阳圆同步放大成满月，圆到满月 R9 时在 r13 缩尽消失→满月变月牙；浅→深：月牙→满月→圆缩小 + 光芒从外围聚拢恢复成 r9~r11；全程线描无填充，光芒/圆主段 0.46s、月相段 0.18s，共 0.64s），只绑 IsDarkTheme，不要再绑切换命令；V2.11.17 起图标位默认 14px（覆盖 IconSize 默认值，KxIconButton 其它按钮仍默认 20；需要与同组 20px 图标按钮视觉等大的宿主在实例上显式设 IconSize="20"，司南顶栏做法；V2.11.15 曾把库默认改 20，已回退）；换肤过渡配合 KxThemeRevealTransition（V2.11.16 起揭示由原生分层覆盖窗位图合成驱动；V2.11.18 起新旧两套按钮 stage 按揭示权重混合、收尾驻留只用新主题 stage，浅→深收尾不再残留旧浅色圆盘；V2.11.19 起旧图 PrintWindow 捕获 + 四角 alpha 重建 + 快照缓冲复用；V2.11.14 起按钮形变在揭示结束后继续完成，收尾驻留期间镜像继续同步）。

**不要用于**：普通 ToggleButton（用 KxSwitch）

## 为什么库里这么实现

主题按钮最初是宿主手写的 KxIconButton + 两个 Path + 一套 async 动画编排： · 动画时序（先变圆还是先换肤、主题在哪一拍切换）散落在宿主 code-behind； · 实心/空心用两套图形交叉淡入淡出，填充与描边的视觉重量差一个数量级， 看起来就是"实心突然消失、只剩一根线"； · 每个新项目都要把这段 200 行动画抄一遍，抄错时序就变成"月亮突然变太阳"。 本控件把视觉、太阳/月亮几何与动画时序收成一个类，宿主只做一件事： <c>IsDarkTheme</c> 双向绑定到自己的主题状态。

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
需要与同组 20px 图标按钮视觉等大时，在实例上补 <c>IconSize="20"</c>；
不设则用本类默认 14px（V2.11.17 起；V2.11.15 曾把默认临时改为 20px，现回退）。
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

`WPF/Views/KxThemeSwitchButton.cs:90`
