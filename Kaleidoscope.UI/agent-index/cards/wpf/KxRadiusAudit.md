---
name: "KxRadiusAudit"
kind: "class"
stack: "wpf"
base: ""
category: "底层"
aliases: ["圆角自检", "圆角扫描", "radius audit", "检查圆角"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxRadiusAudit.cs"
line: 52
---

# KxRadiusAudit

遍历可视树检查圆角是否超出容器（开发期自检工具）。

## 为什么库里这么实现

靠注释和口头纪律拦不住：HJVision（2026-10-30）、AIris（V0.1.12）、 Sinan（2026-11-24）三家宿主先后在同一处栽倒，全部是"设计稿 CSS 写 99，XAML 照抄 99"。 人眼在 1440×900 的 1x 截图上分辨不出 1–2px 的弧线差异，问题往往上线后才被用户看出。 把判据做成可执行代码，才能在开发期（甚至 CI）稳定拦住。

## 最小用法（摘自源码注释）

```xml
① 开发期自检（推荐，Debug 构建）：
<code>
// 主窗 ContentRendered / Loaded 之后调用（此时布局已完成，ActualWidth/Height 有效）
#if DEBUG
KxRadiusAudit.Scan(Application.Current.MainWindow);
#endif
</code>
默认输出到 <see cref="Debug.WriteLine(string)"/>，用 DebugView / VS 输出窗口看。
② CI / 单元测试断言零命中：
<code>
Assert.Equal(0, KxRadiusAudit.Scan(window, _ => { }, failFast: false));
</code>
```

## 源码

`WPF/Views/KxRadiusAudit.cs:52`
