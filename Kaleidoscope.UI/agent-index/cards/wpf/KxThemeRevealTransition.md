---
name: "KxThemeRevealTransition"
kind: "class"
stack: "wpf"
base: ""
category: "装饰"
aliases: ["主题切换过渡", "换肤动画", "换肤过渡", "圆形揭示", "从按钮扩散", "扩散换色", "theme reveal", "reveal transition"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxThemeRevealTransition.cs"
line: 69
---

# KxThemeRevealTransition

主题切换圆形揭示过渡（静态助手）：透明孔从顶栏主题按钮轮廓起跳、贴按钮蓄力后由主色光波把旧主题快照推开露出新主题（560ms，与按钮月相形变/涟漪同拍），宿主只传换主题字典回调。

**不要用于**：普通页面/路由切换动画（只用于深浅主题揭幕）；WinForms 宿主无此控件

## 为什么库里这么实现

换肤后真实视觉树已经是新主题了，只要旧图盖在上面、用遮罩从中心把它擦除即可； 少一次全窗栅格化，也不需要等新主题渲染完再截第二张（避免中间闪一帧新主题）。

## 最小用法（摘自源码注释）

```xml
宿主只写自己的换肤逻辑（替换资源字典 / 保存配置等），把"真正换字典"这一步作为回调传进来：
<code>
if (dark != IsDark
&amp;&amp; KxThemeRevealTransition.TryPlayForApplication(() =&gt; ApplyCore(dark)))
{
return;   // 已播揭示过渡（回调已被调用）
}
ApplyCore(dark);   // 启动阶段主窗未可见 / 无法播放过渡时直接换
</code>
· 可选第二个参数 <c>Func&lt;Color&gt;</c> 指定光晕主色（在换肤之后调用，可读新主题配色）；
不传时自动取 <see cref="KxThemeSwitchButton"/> 的 RippleBrush / GlowBrush
HoverForeground，再回落库键板 <c>Brush.Shell.Primary</c> 与默认紫 #7C3AED。
· 高级用法：自己指定捕获源与覆盖层宿主，用 <see cref="TryPlay"/>。
· 窗口关闭 / 切换页面 / 离屏截图前调用 <see cref="CancelCurrent"/> 清掉正在播的覆盖层。
```

## 源码

`WPF/Views/KxThemeRevealTransition.cs:69`
