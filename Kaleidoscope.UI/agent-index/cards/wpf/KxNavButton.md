---
name: "KxNavButton"
kind: "class"
stack: "wpf"
base: "Button"
category: "导航"
aliases: ["导航按钮", "侧栏项", "菜单项", "nav", "选中态导航"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxNavButton.cs"
line: 54
---

# KxNavButton

命令式导航按钮，IsActive 表达选中态（胶囊底自动半圆）。

## 为什么库里这么实现

底部悬浮 Dock 的导航项原来是宿主里一份手写 ControlTemplate： · 选中态用 <c>Tag="True"</c> 传，语义靠约定，换个项目就忘； · 悬停/选中的颜色全写死宿主主题键（Brush.PrimaryDim / Brush.PrimaryGrad）， 别的项目想复用只能整段抄走再改键名； · 模板里塞了 Tag 触发器，选中态与悬停态同时命中时谁覆盖谁取决于触发器顺序， 想加"当前页禁用悬停"之类的规则无处下手。 本控件把状态收敛成 3 个依赖属性（IsActive / Hover* / Active*）， 颜色全部由调用方注入，库内零主题键依赖。

## 主要依赖属性

`IsActive`, `HoverBackground`, `HoverForeground`, `ActiveBackground`, `ActiveForeground`, `ActiveFontWeight`

## 最小用法（摘自源码注释）

```xml
xmlns:ui="clr-namespace:Kaleidoscope.UI.Views;assembly=Kaleidoscope.UI"
<!-- 最省事：只给 IsActive，颜色用 Foreground 自动派生（悬停 10% / 选中 16%） -->
<ui:KxNavButton IsActive="{Binding IsActive}" Command="{Binding NavigateCommand}"
CommandParameter="{Binding Key}">
<StackPanel Orientation="Horizontal">
<TextBlock Text="{Binding Icon}" Margin="0,0,7,0"/>
<TextBlock Text="{Binding Label}"/>
</StackPanel>
</ui:KxNavButton>
<!-- 要品牌色：显式给四个 Brush（通常来自宿主主题键） -->
<ui:KxNavButton IsActive="{Binding IsActive}"
HoverBackground="{DynamicResource Brush.PrimaryDim}"
HoverForeground="{DynamicResource Brush.Fg}"
ActiveBackground="{DynamicResource Brush.PrimaryGrad}"
ActiveForeground="{DynamicResource Brush.OnPrimary}"/>
```

## 源码

`WPF/Views/KxNavButton.cs:54`
