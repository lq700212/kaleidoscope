---
name: "KxDonutChart"
kind: "class"
stack: "wpf"
base: "FrameworkElement"
category: "数据可视化"
aliases: ["环形图", "饼图", "占比", "donut", "pie", "统计图", "分布图"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxDonutChart.cs"
line: 69
---

# KxDonutChart

交互式环形图：按值切段，悬停段浮起+提亮+环绕气泡，支持图例反向驱动。

**不要用于**：折线/柱状/趋势图（库内无）；需要缩放平移的大数据量

## 为什么库里这么实现

WPF 没有 CSS conic-gradient，也没有内置环形图；为一个 170px 的图引第三方图表库 要背一整套依赖。原实现写在 Sinan 项目里，颜色写死宿主主题键 （Brush.Primary / Brush.Panel / Brush.Fg…），换项目就得整段抄走再改键名。 沉淀到库后： · 段颜色由数据项直接给 Brush（或给 PaletteKey 让控件查宿主字典），库内零主题键； · 气泡底色/文字色/强调色全部是依赖属性，宿主传自己的主题 Brush； · 交互（浮起/压暗/气泡滑动/入场）原样保留，调用方只给数据与颜色。

## 主要依赖属性

`Segments`, `Thickness`, `GapDegrees`, `FallbackBrush`, `EmptyTrackBrush`, `TooltipBackground`, `TooltipBorderBrush`, `TooltipForeground`, `TooltipMutedForeground`, `TooltipAccentBrush`

## 最小用法（摘自源码注释）

```xml
xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
<ui:KxDonutChart Width="170" Height="170"
Segments="{Binding Distribution}"
Thickness="21"
FallbackBrush="{DynamicResource Brush.Primary}"
EmptyTrackBrush="{DynamicResource Brush.CardWell}"
TooltipBackground="{DynamicResource Brush.Panel}"
TooltipBorderBrush="{DynamicResource Brush.Border}"
TooltipForeground="{DynamicResource Brush.Fg}"
TooltipMutedForeground="{DynamicResource Brush.Muted}"
TooltipAccentBrush="{DynamicResource Brush.Primary}"
HoverChanged="OnDistributionHoverChanged"/>
<!-- 数据项（弱类型反射，ViewModel 不必引用 WPF 类型） -->
class Row {
double Value;          // 必需，段数值（0 不画、不参与命中）
Brush? Brush;          // 推荐，段颜色
string? PaletteKey;    // 可选，Brush 为空时用它查宿主资源字典（如 "Brush.Primary"）
string? Label;         // 气泡标题
string? Detail;        // 气泡明细
string? PercentText;   // 气泡右下角大字（如 "41.7%"）
}
```

## 源码

`WPF/Views/KxDonutChart.cs:69`
