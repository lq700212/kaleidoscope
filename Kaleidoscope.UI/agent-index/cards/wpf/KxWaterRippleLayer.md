---
name: "KxWaterRippleLayer"
kind: "class"
stack: "wpf"
base: "FrameworkElement"
category: "装饰"
aliases: ["水波纹", "背景动画", "ripple", "装饰动效"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxWaterRippleLayer.cs"
line: 48
---

# KxWaterRippleLayer

自绘水波背景装饰层（常驻波+点击波）。

## 为什么库里这么实现

· 等距纯色完整圆环 = 雷达/无线电波。真实水波的关键是**光**：波峰是一条柔和亮脊， 沿圆周明暗断续，越往外波长越长、能量越弱。 · 每道波用环形 <see cref="RadialGradientBrush"/> 画横截面（透明→柔光→亮脊→余晖→透明）， 相对映射让环带宽度随半径等比放大。 · 亮脊不描边——描边出来的永远是"线"，实机上像指纹。改用"光区 + 光斑簇"打断完整圆环。

## 主要依赖属性

`RingBrush`, `SplashBrush`, `OriginXRatio`, `OriginYRatio`, `Perspective`, `Intensity`

## 最小用法（摘自源码注释）

```xml
放到背景 Grid 最底层，两个 Brush 由宿主用 DynamicResource 注入，
主题切换自动重绘；控件 IsHitTestVisible=false，点击由父级有背景的元素转发：
<code>
&lt;Border Background="{DynamicResource Brush.BrandPanel}"
MouseLeftButtonDown="OnBrandAreaMouseDown"&gt;
&lt;Grid ClipToBounds="True"&gt;
&lt;ui:KxWaterRippleLayer x:Name="BrandRipples"
RingBrush="{DynamicResource Brush.PrimaryLine}"
SplashBrush="{DynamicResource Brush.Primary}"/&gt;
&lt;/Grid&gt;
&lt;/Border&gt;
...
private void OnBrandAreaMouseDown(object sender, MouseButtonEventArgs e)
=&gt; BrandRipples.Splash(e.GetPosition(BrandRipples));
</code>
```

## 源码

`WPF/Views/KxWaterRippleLayer.cs:48`
