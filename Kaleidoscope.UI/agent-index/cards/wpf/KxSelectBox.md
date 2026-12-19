---
name: "KxSelectBox"
kind: "class"
stack: "wpf"
base: "ComboBox"
category: "输入"
aliases: ["圆角下拉", "圆角下拉框", "下拉选择", "下拉框", "组合框", "select", "combobox", "零主题键下拉", "展开卡片"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxSelectBox.cs"
line: 70
---

# KxSelectBox

零主题键圆角下拉选择框（控件）：输入框 + KxShadowCard 下拉卡片（独立投影 + 自动留白）+ 圆角条目容器 KxSelectItem；配色全走依赖属性，保留原生 ComboBox API。

**不要用于**：可编辑输入下拉（本控件非可编辑）；选日期/时分用 KxDateTimePicker

## 主要依赖属性

`AccentBrush`, `ArrowBrush`, `PanelBrush`, `PopupShadow`, `RowHoverBrush`, `SelectedBrush`, `SelectedForegroundBrush`, `CornerRadius`

## 源码

`WPF/Views/KxSelectBox.cs:70`
