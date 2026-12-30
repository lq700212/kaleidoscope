---
name: "SunMoonGlyph"
kind: "class"
stack: "wpf"
base: "FrameworkElement"
category: "图标"
aliases: ["月牙", "月亮图形", "月相", "太阳图形", "太阳光芒", "满月", "moon", "sun", "sun moon glyph"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/SunMoonGlyph.cs"
line: 57
---

# SunMoonGlyph

设计稿 24 单位坐标系的太阳/月亮合一纯线描图形（无填充）：Radius 控制太阳圆 R4↔满月圆 R9，Phase 控制满月↔月牙，RayProgress 控制 8 条光芒外扩缩短（r9~r11→r13 缩短到消失，不再往回收；静态太阳/月亮外观不变），内置 PlayToSunAsync/PlayToMoonAsync 两段链式动画（光芒外扩/圆放大与反向并行的主段 0.46s + 月相段 0.18s，总 0.64s）；主题按钮内部件，一般不当独立控件用。

## 为什么库里这么实现

早前版本用"注墨/抽墨"（FillOpacity 与 StrokeOpacity 此消彼长）做空心↔实心过渡， 月亮在动画中途会变成实心色块。2026-12-30 确认：月亮全程保持线描月牙外观， 过渡只靠边缘线（月相轮廓）变化——所以本控件只画描边，不提供填充。

## 主要依赖属性

`Phase`, `Radius`, `RayProgress`, `Stroke`, `StrokeThickness`

## 最小用法（摘自源码注释）

```xml
通常由 <see cref="KxThemeSwitchButton"/> 内部使用，宿主不需要直接创建它：
<code>
&lt;views:SunMoonGlyph Width="20" Height="20" Stroke="..." StrokeThickness="2.2" /&gt;
</code>
静态太阳 = <see cref="ShowStaticSun"/>（Radius=4, Phase=0, RayProgress=1）；
静态月亮 = <see cref="ShowStaticMoon"/>（Radius=9, Phase=1, RayProgress=0）。
```

## 源码

`WPF/Views/SunMoonGlyph.cs:57`
