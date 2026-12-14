---
name: "KxPairPhoneButton"
kind: "class"
stack: "wpf"
base: "KxIconButton"
category: "按钮"
aliases: ["手机配对", "扫码配对", "pair phone", "二维码"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxPairPhoneButton.cs"
line: 31
---

# KxPairPhoneButton

顶栏手机配对按钮：图标摇摆提醒。

## 为什么库里这么实现

这个按钮的几何是一段手写的手机轮廓路径（圆角机身 + Home 条）， 符号字体里没有完全一致的版本（📱 是彩色 emoji、MDL2 的手机线条比例不对）。 每个项目重画一次既费时又不一致，索性连路径一起下沉。 宿主只需要给 Command： <code> &lt;views:KxPairPhoneButton Command="{Binding ShowPairQrCommand}"/&gt; </code>

## 源码

`WPF/Views/KxPairPhoneButton.cs:31`
