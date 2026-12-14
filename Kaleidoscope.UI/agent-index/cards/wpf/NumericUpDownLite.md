---
name: "NumericUpDownLite"
kind: "class"
stack: "wpf"
base: "TextBox"
category: "输入"
aliases: ["数字微调", "数字框", "上下箭头", "numeric", "spinner", "步进"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/NumericUpDownLite.cs"
line: 28
---

# NumericUpDownLite

轻量数字微调框（WinForms NumericUpDown 的 WPF 替身）。

## 为什么库里这么实现

WPF 内置没有 NumericUpDown；WindowsFormsHost 塞 WinForms 控件会引入空域限制（弹出层/主题跟随都会踩坑），一个 TextBox+两钮的小组合更轻。 范围钳制与 WinForms 同语义：键入越界=钳回边界，箭头/滚轮步进 1。

## 主要依赖属性

`Value`, `Min`, `Max`

## 源码

`WPF/Views/NumericUpDownLite.cs:28`
