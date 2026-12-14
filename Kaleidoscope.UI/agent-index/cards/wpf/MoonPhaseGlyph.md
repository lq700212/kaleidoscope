---
name: "MoonPhaseGlyph"
kind: "class"
stack: "wpf"
base: "FrameworkElement"
category: "图标"
aliases: ["月牙", "月亮图形", "月相", "moon"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/MoonPhaseGlyph.cs"
line: 46
---

# MoonPhaseGlyph

设计稿 24 单位坐标系的月牙图形（主题按钮内部件，一般不当独立控件用）。

## 为什么库里这么实现

原先静态线描月亮是 XAML 里的 Path、动画月相是另一个控件：两套月牙形状有细微差异， "实心 ↔ 空心"靠两个图形交叉淡入淡出，填充面积与描边面积差一个数量级，看起来就是 "实心突然消失、只剩一根线"。现在两者同源——同一几何同时绘制填充与描边， 空心化/注墨只是同一轮廓的墨量渐变（FillOpacity 与 StrokeOpacity 此消彼长）， 形状全程不动，不可能再跳。

## 主要依赖属性

`Phase`, `Fill`, `Stroke`, `StrokeThickness`, `FillOpacity`, `StrokeOpacity`

## 最小用法（摘自源码注释）

```xml
<code>
&lt;views:MoonPhaseGlyph x:Name="MoonPhase" Width="14" Height="14"
Fill="..." Stroke="..." StrokeThickness="2.2"
Phase="1" FillOpacity="0" StrokeOpacity="1"/&gt;
</code>
静态 = Phase=1 + FillOpacity=0 + StrokeOpacity=1（线描月牙）；
动画 = <see cref="PlayPhaseAsync"/> 驱动"圆 ↔ 缺"，<see cref="PlayInkAsync"/> 驱动"实心 ↔ 空心"。
通常由 <see cref="KxThemeSwitchButton"/> 内部使用，宿主不需要直接创建它。
```

## 源码

`WPF/Views/MoonPhaseGlyph.cs:46`
