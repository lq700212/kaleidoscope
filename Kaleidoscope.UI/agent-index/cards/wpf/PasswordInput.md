---
name: "PasswordInput"
kind: "class"
stack: "wpf"
base: "UserControl"
category: "输入"
aliases: ["密码输入", "密码框带眼睛", "password", "切换明文"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/PasswordInput.cs"
line: 28
---

# PasswordInput

密码输入控件，内嵌眼睛图标可切换明文。

## 为什么库里这么实现

设计稿里眼睛恒为 👁；且 🚫 是"禁止"符号、 语义并不等于"隐藏密码"，各平台字形还不一样。三保险： ①tooltip 说清动作（点击显示密码明文 / 点击隐藏密码明文）； ②眼睛图标形态随状态（隐藏=空心瞳孔+斜线，明文=实心瞳孔——对位原版 EyeIcon）； ③眼睛钮颜色随状态（隐藏=弱色 Brush.Shell.FgDim，明文=主色 Brush.Shell.Primary）； ④框内内容本身（圆点 vs 明文）就是最直观的状态反馈。

## 主要依赖属性

`Password`, `Placeholder`, `IsShown`

## 源码

`WPF/Views/PasswordInput.cs:28`
