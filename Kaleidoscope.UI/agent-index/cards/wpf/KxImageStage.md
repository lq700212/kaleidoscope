---
name: "KxImageStage"
kind: "class"
stack: "wpf"
base: "Grid"
category: "图像"
aliases: ["取像区", "相机画面", "图像显示", "扫描线", "image stage"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxImageStage.cs"
line: 73
---

# KxImageStage

相机画面舞台：网格背景+扫描线+占位态。

## 主要依赖属性

`StageBackground`, `GridLineBrush`, `ScanBrush`, `ScanEnabled`, `GridStep`, `ScanDuration`, `FrameSource`, `IdleText`, `FrameStretch`, `FrameScalingMode`, `GridVisibleWhenFrame`

## 最小用法（摘自源码注释）

```xml
xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
&lt;ui:KxImageStage FrameSource="{Binding FrameImage}" IdleText="等待画面…"/&gt;
叠加：Stage.Overlay.Children.Add(...)（code-behind）。
```

## 源码

`WPF/Views/KxImageStage.cs:73`
