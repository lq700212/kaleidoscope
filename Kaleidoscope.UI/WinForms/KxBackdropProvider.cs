// =========================================================================
// IKxBackdropProvider / KxBackdrop：自绘子控件的"父级背景"来源（V1.14.5）
//
// 解决什么问题
//   KxIconButton 这类**全自绘**控件在 OnPaint 第 1 步必须先把整块矩形铺掉：
//   否则圆壳/图标的抗锯齿边缘会与双缓冲位图的未初始化像素混合，端头出现一圈
//   脏色（V1.8.7 KxPillButton "按钮边缘杂色"同源，实测脏像素占 45%）。
//   但"铺底"用什么颜色？旧实现是 KxThemeTokens.ResolveOpaqueBackColor()——
//   沿父链取第一个**不透明纯色**。纯色背景的窗体没问题，可一旦父容器是
//   **渐变 / 图片**，这块纯色就成了肉眼可见的色板：
//     · IrisVision 主界面顶栏改成垂直渐变后，右上角登录/设置两个圆钮背后
//       各露出一块宽 95px、色差 5 级的方块（V3.0.6 实拍坐实）；
//     · 换成 Color.Transparent 也不行——WinForms 的"透明"是靠父控件背景**色**
//       模拟的，不读父控件的自绘内容，结果只会取到渐变尾色，仍是方块。
//
// 本机制怎么工作
//   1) 容器（如 KxTitleBar）实现 IKxBackdropProvider，声明"我能把自己某个
//      区域的背景重新画一遍"；
//   2) 子控件（KxIconButton）绘制前调 KxBackdrop.FindProvider(this) 沿父链
//      找最近的一个实现者，找到就让它画，找不到才退回旧的纯色逻辑；
//   3) 容器内部用"子控件左上角在容器里的位置"做坐标换算，调**自己绘制背景
//      用的同一个方法**（KxTitleBar 就是 PaintGradientSlice），于是子控件矩形
//      里和左右两侧是同一段渐变、逐像素连续，改主题/改渐变参数也不会漂移。
//
// 为什么做成接口而不是"KxIconButton 里直接认 KxTitleBar"
//   将来别的宿主会把图标按钮放在**普通渐变 Panel / 图片顶栏 / 卡片**上；
//   做成接口后，那些容器各自实现一次即可，按钮侧永不改动。库内不写
//   "if (parent is KxTitleBar)" 这类硬编码。
//
// 实现者必须遵守的坐标系契约（V3.0.6 血泪，写反一次就整块纯黑）
//   传进来的 Graphics 是**子控件局部坐标系**（裁剪区 (0,0,w,h)），
//   而"画背景"的方法通常要父容器坐标系的矩形。正确做法：
//       Point origin = PointToClient(target.PointToScreen(Point.Empty));
//       g.TranslateTransform(-origin.X, -origin.Y);          // 世界坐标挪到父左上角
//       DrawBackground(g, new Rectangle(origin, target.Size)); // 父坐标系下的子控件矩形
//   反着写（+origin 平移、画 (0,0,w,h)）会把内容画到裁剪区外 —— 一个像素都不画，
//   双缓冲未初始化区呈现**严格纯黑**（KxIconButton 开 OptimizedDoubleBuffer 且
//   OnPaintBackground 空实现，未绘制区域就是 DIB 初值）。
//   父容器是自绘控件时优先用 PointToScreen→PointToClient 跨层换算（嵌套容器、
//   滚动偏移都天然正确），不要自己累加 Left/Top。
//
// 线程：只能在 UI 线程绘制期调用（WinForms 通用约束）。
// =========================================================================

using System;
using System.Drawing;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// "背景提供者"（V1.14.5）：让自绘子控件拿到**父容器真正画出来的背景**，
/// 而不是"父链第一个不透明纯色"。
/// <para>【何时实现】容器背景不是单一纯色时——渐变标题栏、图片顶栏、渐变卡片。
/// 纯色容器不需要实现：子控件退回 <see cref="KxThemeTokens.ResolveOpaqueBackColor"/>
/// 已经足够（那是零开销路径）。</para>
/// <para>【典型实现者】<see cref="KxTitleBar"/>（把标题栏渐变切片重画到子控件矩形里）。</para>
/// <para>【坐标系】必须遵守文件头"坐标系契约"一节：入参 Graphics 是子控件局部坐标，
/// 实现里自己平移到容器坐标再画。</para>
/// </summary>
public interface IKxBackdropProvider
{
    /// <summary>
    /// 在 <paramref name="target"/> 的局部坐标系里，画出它所在位置的本容器背景。
    /// <para>调用时机：<see cref="KxIconButton"/> 画圆壳/图标之前；画坏/抛异常由调用方吞掉
    /// （垫底不对最多是底色偏色，绝不能让按钮或宿主窗体绘制崩掉）。</para>
    /// </summary>
    /// <param name="g">目标绘图表面，坐标系 = <paramref name="target"/> 的局部坐标。</param>
    /// <param name="target">要垫底的自绘子控件（通常是 <see cref="KxIconButton"/>）。</param>
    void PaintBackdropBehind(Graphics? g, Control? target);
}

/// <summary>
/// 背景提供者的查找助手（V1.14.5）。
/// <para>自绘控件在 OnPaint 里调 <see cref="FindProvider"/> 沿父链找最近的
/// <see cref="IKxBackdropProvider"/>；找不到返回 null（调用方退回纯色垫底）。</para>
/// </summary>
public static class KxBackdrop
{
    /// <summary>沿父链查找最近的背景提供者（最多上溯 32 层，防设计器里的畸形父子环）。</summary>
    /// <param name="source">起点控件（用它的 <see cref="Control.Parent"/> 开始找，不看自己）。</param>
    /// <returns>最近的提供者；没有则 null。</returns>
    public static IKxBackdropProvider? FindProvider(Control? source)
    {
        Control? c = source == null ? null : source.Parent;
        for (int guard = 0; c != null && guard < 32; guard++)
        {
            IKxBackdropProvider? provider = c as IKxBackdropProvider;
            if (provider != null) return provider;
            c = c.Parent;
        }
        return null;
    }
}
