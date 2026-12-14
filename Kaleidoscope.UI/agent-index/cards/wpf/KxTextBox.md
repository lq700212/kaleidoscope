---
name: "KxTextBox"
kind: "style"
stack: "wpf"
base: "TextBox"
category: "输入"
aliases: ["输入框", "文本框", "textbox", "单行输入", "编辑框"]
namespace: ""
file: "WPF/Themes/ShellStyles.xaml"
line: 0
---

# KxTextBox

圆角输入框样式（聚焦只靠模板边框，不要再挂焦点视觉）。

这是**样式键**（不是控件类）：用在 `Style="{StaticResource KxTextBox}"`，目标类型 `TextBox`。

**不要用于**：多行大段文本（库内无多行样式）；只读展示（用 KxPillDisplay 或 TextBlock）

## 源码

`WPF/Themes/ShellStyles.xaml`
