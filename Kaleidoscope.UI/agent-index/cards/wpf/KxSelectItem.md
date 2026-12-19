---
name: "KxSelectItem"
kind: "class"
stack: "wpf"
base: "ComboBoxItem"
category: "输入"
aliases: ["下拉条目", "下拉选项", "选项容器", "圆角条目", "select item", "选中项"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxSelectItem.cs"
line: 28
---

# KxSelectItem

KxSelectBox 的默认条目容器：透明底圆角 7，悬停按 RowHoverBrush、选中按 SelectedBrush + SelectedForegroundBrush，三个配色由宿主下拉控件自动绑定。

**不要用于**：一般不需要在 XAML 手写（给 KxSelectBox 设 ItemsSource 后自动生成）

## 主要依赖属性

`RowHoverBrush`, `SelectedBrush`, `SelectedForegroundBrush`

## 源码

`WPF/Views/KxSelectItem.cs:28`
