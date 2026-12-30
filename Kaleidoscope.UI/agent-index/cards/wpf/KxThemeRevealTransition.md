---
name: "KxThemeRevealTransition"
kind: "class"
stack: "wpf"
base: ""
category: "装饰"
aliases: ["主题切换过渡", "换肤动画", "换肤过渡", "圆形揭示", "从按钮扩散", "反向收缩", "扩散换色", "theme reveal", "reveal transition"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxThemeRevealTransition.cs"
line: 92
---

# KxThemeRevealTransition

主题切换双向圆形揭示过渡（静态助手）：深→浅从顶栏主题按钮轮廓向外扩散、浅→深从窗口四周向按钮圆心反向收缩（整窗 560ms = 前 140ms 贴按钮蓄力 + 后 420ms 铺开柔收；收缩不挖按钮孔，在旧图上方叠旧底色圆片 + 独立 SunMoonGlyph 图标镜像（旧前景色）让按钮形变在旧背景上逐帧可见，收完才露出新主题；V2.11.14 起按钮总形变 0.64s（光芒外扩/圆放大主段 0.46s + 月相段 0.18s），揭示先结束、按钮光芒/月相在其后继续），宿主只传换主题字典回调并按方向传 converge。

**不要用于**：普通页面/路由切换动画（只用于深浅主题揭幕）；WinForms 宿主无此控件

## 为什么库里这么实现

换肤后真实视觉树已经是新主题了，只要旧图盖在上面、用遮罩从中心把它擦除即可； 少一次全窗栅格化，也不需要等新主题渲染完再截第二张（避免中间闪一帧新主题）。

## 最小用法（摘自源码注释）

```xml
宿主只写自己的换肤逻辑（替换资源字典 / 保存配置等），把"真正换字典"这一步作为回调传进来：
<code>
if (dark != IsDark
&amp;&amp; KxThemeRevealTransition.TryPlayForApplication(
() =&gt; ApplyCore(dark),
accentColorProvider: null,
converge: dark))   // 切深色（月亮→太阳）反向收缩，切浅色向外扩散
{
return;   // 已播揭示过渡（回调已被调用）
}
ApplyCore(dark);   // 启动阶段主窗未可见 / 无法播放过渡时直接换
</code>
· 可选第二个参数 <c>Func&lt;Color&gt;</c> 指定光晕主色（在换肤之后调用，可读新主题配色）；
不传时自动取 <see cref="KxThemeSwitchButton"/> 的 RippleBrush / GlowBrush
HoverForeground，再回落库键板 <c>Brush.Shell.Primary</c> 与默认紫 #7C3AED。
· 可选第三个参数 <c>converge</c>：false = 从按钮向外扩散；true = 从四周向按钮圆心收缩。
· 高级用法：自己指定捕获源与覆盖层宿主，用 <see cref="TryPlay"/>。
· 窗口关闭 / 切换页面 / 离屏截图前调用 <see cref="CancelCurrent"/> 清掉正在播的覆盖层。
```

## 源码

`WPF/Views/KxThemeRevealTransition.cs:92`
