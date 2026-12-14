---
name: "KxRefreshButton"
kind: "class"
stack: "wpf"
base: "KxIconButton"
category: "按钮"
aliases: ["刷新按钮", "重新加载", "refresh"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxRefreshButton.cs"
line: 35
---

# KxRefreshButton

顶栏刷新按钮：图标转一圈，只绑 Command。

## 为什么库里这么实现

刷新是每个宿主都有的按钮，但每个项目都要手抄一遍： 24 网格路径 + ClickMotion="Spin" + ToolTip + 无障碍名。 抄错一个就出现"点下去什么也没发生"（图标没动效，用户以为没响应）。 本控件把这些固定成一个类，宿主只需要给 Command： <code> &lt;views:KxRefreshButton Command="{Binding RefreshCommand}"/&gt; </code>

## 源码

`WPF/Views/KxRefreshButton.cs:35`
