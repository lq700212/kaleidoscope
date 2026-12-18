---
name: "KxRoundedClip"
kind: "class"
stack: "wpf"
base: ""
category: "容器/装饰"
aliases: ["圆角裁剪", "裁剪", "子元素圆角", "clip", "卡片内容圆角", "卡片圆角残缺", "自动裁剪子内容", "内缘圆角", "border 圆角裁剪"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxRoundedClip.cs"
line: 42
---

# KxRoundedClip

附加属性：ContentClip=True 挂在带 CornerRadius 的 Border 上，自动给 Child 挂内缘圆角裁剪（半径=圆角−边框−内边距，随主题/Child 变化自动同步）；Radius 用于给单个方角元素手算裁剪。

**不要用于**：整窗四角（弹窗用 KxShellDefaults.UseContentClip）；Border 自身（挂 Radius 会裁掉 1px 边框圆弧，卡片请用 ContentClip 裁子内容）

## 主要依赖属性

`Radius`, `ContentClip`

## 源码

`WPF/Views/KxRoundedClip.cs:42`
