---
name: "KxShellDefaults"
kind: "class"
stack: "wpf"
base: ""
category: "底层"
aliases: ["壳参数", "全局开关", "内容圆角裁剪开关", "shell defaults"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxShellDefaults.cs"
line: 33
---

# KxShellDefaults

随宿主走的壳参数缺省值（UseContentClip 弹窗四角全圆、ShadowMargin 投影留白）。

## 为什么库里这么实现

资源键放键板里要 Light/Dark 两套各抄一份，而这些参数 根本不随主题变；静态配置读一次落本地值，行为也更可测（单测直接断言配置）。 线程纪律：宿主 UI 线程启动期赋值一次，之后只读——不做并发防护（WPF App 常规）。 </summary>

## 源码

`WPF/Views/KxShellDefaults.cs:33`
