---
name: "KxThemeRevealTransition"
kind: "class"
stack: "wpf"
base: ""
category: "装饰"
aliases: ["主题切换过渡", "换肤动画", "换肤过渡", "圆形揭示", "从按钮扩散", "反向收缩", "扩散换色", "theme reveal", "reveal transition"]
namespace: "Kaleidoscope.UI.Views"
file: "WPF/Views/KxThemeRevealTransition.cs"
line: 109
---

# KxThemeRevealTransition

主题切换双向圆形揭示过渡（静态助手）：深→浅从顶栏主题按钮轮廓向外扩散、浅→深从窗口四周向按钮圆心反向收缩（整窗 560ms = 前 140ms 贴按钮蓄力 + 后 420ms 铺开柔收；收缩不挖按钮孔，旧图完整覆盖整窗；V2.11.18 起按钮投影为新旧两套 stage（旧快照底色+旧前景色 / 新快照底色+新前景色，均同步真实图标 Phase/Radius/RayProgress）按揭示遮罩权重混合，收尾只用新 stage，消除浅→深收尾旧浅色圆盘；V2.11.14 起按钮总形变 0.64s（光芒外扩/圆放大主段 0.46s + 月相段 0.18s），揭示先结束、按钮光芒/月相在其后继续；V2.11.16 起重写为双快照 LUT 环带位图合成 + 独立原生分层覆盖窗 UpdateLayeredWindowIndirect 脏区提交，动画期隐藏主窗内容根停掉 WPF 软件呈递、环带在窗外早退、收尾 120ms 驻留（仅形变 DP 变化才刷新按钮镜像），原生失败才降级 WPF 位图覆盖层；V2.11.19 起旧图优先 PrintWindow 直抓 + 四角圆角 alpha 重建（不满足回退 RTB）、新图走 RTB、旧/新快照复用静态像素缓冲，捕获拆到 KxThemeRevealTransition.Capture.cs；按钮图标镜像尺寸读真实图标 ActualWidth/Height、兜底取按钮 IconSize（14/20 自适应）），宿主只传换主题字典回调并按方向传 converge。

**不要用于**：普通页面/路由切换动画（只用于深浅主题揭幕）；WinForms 宿主无此控件

## 为什么库里这么实现

旧实现（V2.11.9~V2.11.14）是「旧图 Image 盖顶 + RadialGradientBrush 作 OpacityMask 动画 + 另一个 RadialGradientBrush 作柔光层动画」。在软件渲染 / 分层透明窗（WPF 的 AllowsTransparency=true 强制 CPU 合成）下实测 **175~220ms/帧（约 5fps）**； 去掉遮罩与柔光、只让整窗覆盖层做 Opacity 动画仍要 130~170ms/帧；即使只更新 64×64 脏区 的 WPF WriteableBitmap 覆盖层，每次呈递仍约 27~29ms/帧——根因是 WPF 在软件渲染下 整窗呈递有 ~28ms/帧的地板，**画面只要走 WPF 呈递管线就流畅不了**。 本实现从根上换掉整条渲染链路（三文件分工：本文件 = 公开 API/快照捕获/按钮 stage 几何； `KxThemeRevealTransition.Bitmap.cs` = 位图合成核心 `RevealSynthesis` + 降级会话 `WpfRevealSession`；`KxThemeRevealTransition.Native.cs` = 原生覆盖窗 `NativeRevealSession`）： ① 换肤瞬间拍「旧主题 / 新主题」两张冻结快照，转 32bpp 预乘 BGRA 字节；每帧在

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

`WPF/Views/KxThemeRevealTransition.cs:109`
