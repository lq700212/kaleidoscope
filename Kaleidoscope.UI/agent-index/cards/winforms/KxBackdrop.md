---
name: "KxBackdrop"
kind: "class"
stack: "winforms"
base: ""
category: "WinForms 服务"
aliases: ["父级背景", "背景提供器", "自绘铺底", "backdrop", "渐变背景绘制"]
namespace: "Kaleidoscope.UI.WinForms"
file: "WinForms/KxBackdropProvider.cs"
line: 78
---

# KxBackdrop

WinForms 自绘控件沿父链找 IKxBackdropProvider 重画真实父级背景，避免纯色铺底在渐变/图片上露出色块。

**不要用于**：WPF 控件（WPF 用 KxShadowCard / 渐变画刷）

## 源码

`WinForms/KxBackdropProvider.cs:78`
