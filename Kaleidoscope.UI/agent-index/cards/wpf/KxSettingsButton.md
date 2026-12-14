---
name: "KxSettingsButton"
kind: "class"
stack: "wpf"
base: "KxIconButton"
category: "按钮"
aliases: ["设置按钮", "齿轮按钮", "配置入口", "settings"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxSettingsButton.cs"
line: 50
---

# KxSettingsButton

顶栏设置按钮：字体齿轮字形（MDL2 E713），点击续转+悬停预转一齿。

## 为什么库里这么实现

26~34px 的小图标里，手工矢量齿轮的齿形/环厚很难做得自然；用户给了一张 Windows 设置齿轮的样式图，明确要求"用这个样式"——即 MDL2 的 E713 字形 （宽方齿、粗环），此前用 U+2699（Segoe UI Symbol）的齿太细、环太薄， 小尺寸下像太阳。本控件按该字形沉淀：32px 壳、16px 字、Segoe MDL2 Assets （显式指定，私有区码位不能靠字体回退）。 早先"字体没法绕中心旋转"的结论只适用于与线性图标族混用；本控件走 Content 模式，TextBlock 就在模板的 PART_Glyph 层内，旋转由同一套动效引擎驱动。

## 最小用法（摘自源码注释）

```xml
<code>
&lt;views:KxSettingsButton Click="OnSettingsClick"/&gt;
</code>
配色由宿主主题决定（<see cref="KxIconButton.Foreground"/>
<see cref="KxIconButton.HoverForeground"/> 等），库只给中性默认值。
```

## 源码

`WPF/Views/KxSettingsButton.cs:50`
