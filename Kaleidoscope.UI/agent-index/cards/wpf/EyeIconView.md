---
name: "EyeIconView"
kind: "class"
stack: "wpf"
base: "FrameworkElement"
category: "图标"
aliases: ["眼睛图标", "密码可见", "eye icon"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/EyeIconView.cs"
line: 23
---

# EyeIconView

密码框内嵌的眼睛矢量图标（显示/隐藏两态）。

## 为什么库里这么实现

原版实测 + 宿主目检： ①emoji 字形随系统字体 fallback 波动，小尺寸按钮里常被裁/显示不全； ②宿主铁律禁 emoji 当图标。矢量线条在任意 DPI/字体环境都有保障。

## 主要依赖属性

`Shown`, `GlyphBrush`

## 源码

`WPF/Views/EyeIconView.cs:23`
