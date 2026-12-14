---
name: "FormField"
kind: "class"
stack: "wpf"
base: "ContentControl"
category: "输入"
aliases: ["表单项", "字段行", "标签输入", "必填", "form field"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/FormField.cs"
line: 22
---

# FormField

表单字段行：标签+必填标记+右侧输入控件容器+错误提示。

## 为什么库里这么实现

49 个窗体里有两百多处「86px 右对齐标签 + 输入控件」的栅格块， 写法完全同构，每处都把同一套样板抄一遍：栅格两列 + FormLabel86 标签 + 输入控件 Height=30 + 同一个 ToolTip 抄两份。样板重复 = 外观不统一 + 维护 成本线性增长，所以收进控件：一行一个字段。

## 主要依赖属性

`Label`, `LabelWidth`, `EditorHeight`, `Required`, `LabelMuted`

## 最小用法（摘自源码注释）

```xml
&lt;ui:FormField Label="工作模式：" ToolTip="IO经PLC=…"&gt;
&lt;ComboBox ItemsSource="{Binding ModeOptions}" Style="{StaticResource KxComboBox}"/&gt;
&lt;/ui:FormField&gt;
标签宽默认 86（与 FormLabel86 同口径）；需要 118 的窗体设 LabelWidth="118"；
必填项加 Required="True"，星标由控件自己画（不用再手摆 RequiredMark TextBlock）。
</summary>
```

## 源码

`WPF/Views/FormField.cs:22`
