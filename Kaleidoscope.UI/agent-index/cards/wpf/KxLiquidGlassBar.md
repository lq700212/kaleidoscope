---
name: "KxLiquidGlassBar"
kind: "class"
stack: "wpf"
base: "Panel"
category: "导航"
aliases: ["玻璃导航条", "底部导航", "侧边导航", "glass bar", "dock"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxLiquidGlassBar.cs"
line: 86
---

# KxLiquidGlassBar

整块玻璃质感的导航条容器，选中项下方弹簧胶囊（所有子项 IsActive=false 时自动收起胶囊）。

## 为什么库里这么实现

原实现是 KxCapsuleBorder 里放 StackPanel + KxNavButton，选中胶囊是按钮自己的 背景色，切页时"整块瞬间跳过去"，没有 Apple Liquid Glass 的连续感。 glisse（Web 版 Apple Liquid Glass）的核心不是模糊，而是： ① 一块固定的玻璃底；② 一颗弹簧驱动的选中胶囊，移动时像液滴一样拖拽； ③ 按下时胶囊放大"抬升成透镜"，松开回弹。本控件把这三件事做成 WPF 版。

## 主要依赖属性

`IsActive`, `GlassFill`, `GlassStroke`, `ActiveFill`, `ActiveRim`, `ContentInset`, `ItemSpacing`, `LiftScale`, `AnimationsEnabled`, `PillCornerRadius`, `FrostSource`, `FrostSettings`, `FrostOpacity`, `RingBrush`, `ShadowBrush`, `FrostBackdrop`

## 最小用法（摘自源码注释）

```xml
xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
&lt;ItemsControl ItemsSource="{Binding NavItems}"&gt;
&lt;ItemsControl.ItemsPanel&gt;
&lt;ItemsPanelTemplate&gt;
&lt;ui:KxLiquidGlassBar ContentInset="9,7" ItemSpacing="4"
GlassFill="{DynamicResource Brush.GlassBgStrong}"
GlassStroke="{DynamicResource Brush.GlassLine}"
ActiveFill="{DynamicResource Brush.NavActive}"
ActiveRim="{DynamicResource Brush.GlassHi}"/&gt;
&lt;/ItemsPanelTemplate&gt;
&lt;/ItemsControl.ItemsPanel&gt;
&lt;ItemsControl.ItemTemplate&gt;
&lt;DataTemplate&gt;
&lt;ui:KxNavButton IsActive="{Binding IsActive}"
ui:KxLiquidGlassBar.IsActive="{Binding IsActive}"
ActiveBackground="Transparent"&gt;...&lt;/ui:KxNavButton&gt;
&lt;/DataTemplate&gt;
&lt;/ItemsControl.ItemTemplate&gt;
&lt;/ItemsControl&gt;
```

## 源码

`WPF/Views/KxLiquidGlassBar.cs:86`
