---
name: "KxCapsuleBorder"
kind: "class"
stack: "wpf"
base: "Border"
category: "容器/装饰"
aliases: ["胶囊", "半圆", "药丸", "圆角条", "capsule", "pill", "标签底"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxCapsuleBorder.cs"
line: 58
---

# KxCapsuleBorder

两端半圆的胶囊容器，任何宽度都保持真半圆，禁止手写 CornerRadius=99。

**不要用于**：普通圆角矩形（用 Border + CornerRadius 资源键）

## 为什么库里这么实现

· WPF 的 <c>Border.CornerRadius</c> 在超出元素尺寸时，**横向/纵向半径各自独立钳制 到 宽/2、高/2；而 CSS 的 <c>border-radius:99px</c> 是统一缩到 min(宽,高)/2。 于是照抄设计稿的 99 在宽按钮上会变成"横 99 / 纵 半高"的橄榄球，端头收弧过急， 肉眼就是"太尖/发扁"。HJVision 2026-10-30、AIris V0.1.12、Sinan 2026-11-24 三次实机返工，全部是同一个写法。 · 库内 <see cref="CapsuleRadiusConverter"/> 早已提供正确换算，但用法是一长串 <c>CornerRadius="{Binding ActualHeight, RelativeSource={RelativeSource Self}, ...}"</c>； 新项目/新模板作者查不到、想不到，就退回手写 99。本控件把这条 Binding 封进构造器，XAML 层面只剩标签名，属于"默认正确"而不是"记得写对"。

## 主要依赖属性

`Axis`

## 最小用法（摘自源码注释）

```xml
xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
&lt;ui:KxCapsuleBorder Background="..." BorderBrush="..." BorderThickness="1"&gt;
&lt;ContentPresenter/&gt;
&lt;/ui:KxCapsuleBorder&gt;
竖向胶囊：&lt;ui:KxCapsuleBorder Axis="Width" ... /&gt;
```

## 源码

`WPF/Views/KxCapsuleBorder.cs:58`
