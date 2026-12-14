// =========================================================================
// KxIconGlyph：WinForms 侧的 24 网格线性图标路径库（V1.9.0 新增）
//
// 【干什么】
//   把"图标"从各窗体的手写 Graphics.DrawLine/DrawEllipse 中抽出来，做成
//   **一枚枚举 + 一份 GraphicsPath**：调用方只写 `KxIconGlyph.User`，
//   形状、比例、描边基准全部由本类统一给出。
//
// 【为什么不用字体字符（∂ / ⚙ / ⟳）】
//   字体图标有三条硬伤（WPF 侧 KxIconButton 已在 2026-11-30 实机踩过）：
//   ① 不同机器上的字形库不全（U+2715、U+2699 在部分雅黑版本缺字形，显示成方框）；
//   ② 字符的字面高度/基线不统一，同一字号下粗细不一、上下不齐；
//   ③ 字符没法做"转 360°"这类几何动效（只能整块旋转字符，连字宽一起转）。
//   矢量路径三条全部避开，且任意尺寸/DPI 下线条粗细一致。
//
// 【网格约定（改图标先读）】
//   · 所有路径都画在 **24×24** 逻辑网格里（与 WPF 版 KxIconButton 的 Icon 约定一致）；
//   · 只描边、不填充（FillMode 无意义），基准描边宽度 2.0；
//   · 端点圆头、拐角圆角（由绘制方按 BaseStrokeWidth 设置 LineCap/LineJoin）。
//   调用方**不要**自己改路径坐标，要新图标就往枚举里加一项、在本文件里补一段路径。
//
// 【线程】纯静态、无状态（缓存只读），可在任意线程取路径；但 GraphicsPath
//   本身不可跨线程共用，故对外只返回**新建/克隆**的实例（调用方负责 Dispose）。
// =========================================================================

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// 内置线性图标（24×24 网格，描边风格）。
/// <para>新增图标：加枚举项 + 在 <see cref="KxIconPaths.Build"/> 里补路径，
/// 并同步库 CHANGELOG。</para>
/// </summary>
public enum KxIconGlyph
{
    /// <summary>不画图标。</summary>
    None = 0,

    /// <summary>账号：头像圆 + 肩弧（登录 / 用户管理）。</summary>
    User = 1,

    /// <summary>设置（描边）：闭式齿轮轮廓 + 中心轴孔（线性图标族）。</summary>
    Gear = 2,

    /// <summary>结算/确认：圆 + 对勾。</summary>
    Settle = 3,

    /// <summary>刷新：一段圆弧 + 箭头（配合 Spin 动效）。</summary>
    Refresh = 4,

    /// <summary>对勾。</summary>
    Check = 5,

    /// <summary>关闭：两条对角线。</summary>
    Close = 6,

    /// <summary>最小化：一条横线。</summary>
    Minimize = 7,

    /// <summary>最大化：方框。</summary>
    Maximize = 8,

    /// <summary>月亮（深色主题）。</summary>
    Moon = 9,

    /// <summary>太阳（浅色主题）。</summary>
    Sun = 10,

    /// <summary>搜索：圆 + 斜柄。</summary>
    Search = 11,

    /// <summary>菜单：三条横线。</summary>
    Menu = 12,
}

/// <summary>
/// 图标路径工厂：把 <see cref="KxIconGlyph"/> 转成可绘制的 <see cref="GraphicsPath"/>。
/// <para>内部缓存"24 网格原始路径"，对外返回克隆/缩放副本，调用方用 using 释放。</para>
/// </summary>
public static class KxIconPaths
{
    /// <summary>图标网格边长（逻辑像素）。所有路径坐标都以它为基准。</summary>
    public const float CanvasSize = 24f;

    /// <summary>基准描边宽度（24 网格坐标下的线宽）。</summary>
    public const float BaseStrokeWidth = 2.0f;

    private static readonly object _lock = new object();
    private static readonly Dictionary<KxIconGlyph, GraphicsPath> _cache =
        new Dictionary<KxIconGlyph, GraphicsPath>();

    /// <summary>
    /// 取一张图标的副本（24 网格坐标）。调用方负责 Dispose。
    /// </summary>
    public static GraphicsPath Create(KxIconGlyph glyph)
    {
        lock (_lock)
        {
            if (!_cache.TryGetValue(glyph, out GraphicsPath? master))
            {
                master = Build(glyph);
                _cache[glyph] = master;
            }
            return (GraphicsPath)master.Clone();
        }
    }

    /// <summary>
    /// 取一张"缩放到指定方框"的图标路径：等比缩放并居中到 <paramref name="box"/>。
    /// <para>调用方负责 Dispose。</para>
    /// </summary>
    public static GraphicsPath CreateScaled(KxIconGlyph glyph, RectangleF box)
    {
        GraphicsPath path = Create(glyph);
        if (box.Width <= 0f || box.Height <= 0f)
            return path;

        float scale = Math.Min(box.Width, box.Height) / CanvasSize;
        float offsetX = box.X + (box.Width - CanvasSize * scale) / 2f;
        float offsetY = box.Y + (box.Height - CanvasSize * scale) / 2f;

        using (Matrix m = new Matrix())
        {
            m.Scale(scale, scale);
            m.Translate(offsetX, offsetY, MatrixOrder.Append);
            path.Transform(m);
        }
        return path;
    }

    /// <summary>
    /// 按图标实际绘制边长换算描边宽度（保证任意尺寸下视觉粗细一致，
    /// 且缩到很小时仍至少 1px 可见）。<paramref name="boxSize"/> 取缩放后的边长。
    /// </summary>
    public static float StrokeWidthFor(float boxSize)
    {
        float w = BaseStrokeWidth * (boxSize / CanvasSize);
        return Math.Max(1f, w);
    }

    /// <summary>
    /// 构建 24 网格原始路径（内部使用；调用方请走 <see cref="Create"/>）。
    /// </summary>
    private static GraphicsPath Build(KxIconGlyph glyph)
    {
        GraphicsPath p = new GraphicsPath(FillMode.Winding);
        switch (glyph)
        {
            case KxIconGlyph.User:
                // 头：圆心 (12,7)、半径 4；肩：一段对称的三次贝塞尔弧。
                p.AddEllipse(8f, 3f, 8f, 8f);
                p.StartFigure();
                p.AddBezier(4.5f, 21f, 4.5f, 16.6f, 7.9f, 14f, 12f, 14f);
                p.AddBezier(12f, 14f, 16.1f, 14f, 19.5f, 16.6f, 19.5f, 21f);
                break;

            case KxIconGlyph.Gear:
                // 经典闭式齿轮轮廓 + 中心轴孔（V1.14.1 重制：旧"外圈圆 + 8 枚放射短齿"
                // 与太阳图标同构，深色主题下分不清）。齿从盘面连体长出：
                // 每枚齿 = 齿根弧（盘面外沿）→ 齿侧线（升至齿尖）→ 齿顶弧 → 齿侧线（落回），
                // 绕一圈闭合。数值全部读跨栈共享的 KxIconGeometry（改形状只改 Shared 一处），
                // 角度口径与 WPF 版 BuildGearPath() 完全一致（GDI+ AddArc 的角度同为
                // "y 向下、顺时针为正"，两栈逐点同形）。
                {
                    float rootR = KxIconGeometry.GearRootRadius;
                    float tipR = KxIconGeometry.GearTipRadius;
                    float hubR = KxIconGeometry.GearHubRadius;
                    double step = 2.0 * Math.PI / KxIconGeometry.GearToothCount;
                    double phase = KxIconGeometry.GearPhaseDegrees * Math.PI / 180.0;
                    double tipHalf = KxIconGeometry.GearTipHalfAngle * Math.PI / 180.0;
                    double flankHalf = KxIconGeometry.GearFlankHalfAngle * Math.PI / 180.0;
                    const float RadToDeg = 180f / (float)Math.PI;

                    // 中心轴孔：独立子路径（整圆）。
                    p.StartFigure();
                    p.AddEllipse(
                        KxIconGeometry.Center - hubR,
                        KxIconGeometry.Center - hubR,
                        hubR * 2f,
                        hubR * 2f);

                    // 齿轮本体：闭式轮廓。
                    p.StartFigure();
                    for (int i = 0; i < KxIconGeometry.GearToothCount; i++)
                    {
                        double mid = phase + i * step;
                        // 齿根弧从"上一枚齿的齿侧落点"（mid-step+flankHalf）扫到本齿侧根部
                        // （mid-tipHalf），整圈首尾自然闭合，不需要收尾段。
                        double rootStart = mid - step + flankHalf;  // 齿根弧起点 = 上一齿落点
                        double flankL = mid - tipHalf;              // 齿侧线在齿根处的角度
                        double tipEnd = mid + tipHalf;              // 齿顶弧终点角度
                        double rootEnd = mid + flankHalf;           // 齿侧落点角度

                        // ① 齿根弧：上一齿落点 → 本齿侧根部（25°）。
                        p.AddArc(
                            KxIconGeometry.Center - rootR, KxIconGeometry.Center - rootR,
                            rootR * 2f, rootR * 2f,
                            (float)(rootStart * RadToDeg), (float)((flankL - rootStart) * RadToDeg));
                        // ② 齿侧线（升）：齿根 → 齿尖。
                        p.AddLine(
                            KxIconGeometry.Center + rootR * (float)Math.Cos(flankL),
                            KxIconGeometry.Center + rootR * (float)Math.Sin(flankL),
                            KxIconGeometry.Center + tipR * (float)Math.Cos(flankL),
                            KxIconGeometry.Center + tipR * (float)Math.Sin(flankL));
                        // ③ 齿顶弧：齿尖之间（14°）。
                        p.AddArc(
                            KxIconGeometry.Center - tipR, KxIconGeometry.Center - tipR,
                            tipR * 2f, tipR * 2f,
                            (float)(flankL * RadToDeg), (float)((tipEnd - flankL) * RadToDeg));
                        // ④ 齿侧线（落）：齿尖 → 齿根。
                        p.AddLine(
                            KxIconGeometry.Center + tipR * (float)Math.Cos(tipEnd),
                            KxIconGeometry.Center + tipR * (float)Math.Sin(tipEnd),
                            KxIconGeometry.Center + rootR * (float)Math.Cos(rootEnd),
                            KxIconGeometry.Center + rootR * (float)Math.Sin(rootEnd));
                    }

                    // 闭合：最后一齿落点角度与第一齿齿根弧起点重合，直接收口。
                    p.CloseFigure();
                }
                break;

            case KxIconGlyph.Settle:
                // 圆框 + 内部对勾（"结算本件"语义：本件已定稿）。
                p.AddEllipse(3f, 3f, 18f, 18f);
                p.StartFigure();
                p.AddLine(7.6f, 12.4f, 10.6f, 15.4f);
                p.AddLine(10.6f, 15.4f, 16.6f, 9f);
                break;

            case KxIconGlyph.Refresh:
                // 一段 270° 圆弧 + 弧端的切向箭头。
                p.AddArc(4f, 4f, 16f, 16f, 40f, 275f);
                p.StartFigure();
                p.AddLine(16.9f, 6.2f, 17.6f, 11.3f);
                p.AddLine(17.6f, 11.3f, 12.6f, 10.3f);
                break;

            case KxIconGlyph.Check:
                p.StartFigure();
                p.AddLine(5f, 12.6f, 10f, 17.6f);
                p.AddLine(10f, 17.6f, 19f, 6.6f);
                break;

            case KxIconGlyph.Close:
                p.StartFigure();
                p.AddLine(6f, 6f, 18f, 18f);
                p.AddLine(18f, 6f, 6f, 18f);
                break;

            case KxIconGlyph.Minimize:
                p.StartFigure();
                p.AddLine(6f, 12f, 18f, 12f);
                break;

            case KxIconGlyph.Maximize:
                p.AddRectangle(new RectangleF(5f, 5f, 14f, 14f));
                break;

            case KxIconGlyph.Moon:
                // 月牙：外弧右凸、内弧左凹，闭合成一片"缺口圆"。
                p.StartFigure();
                p.AddBezier(16f, 3f, 9.6f, 5.6f, 9.6f, 18.4f, 16f, 21f);
                p.AddBezier(16f, 21f, 12.3f, 19.5f, 12.3f, 4.5f, 16f, 3f);
                p.CloseFigure();
                break;

            case KxIconGlyph.Sun:
                p.AddEllipse(8f, 8f, 8f, 8f);
                for (int i = 0; i < 8; i++)
                {
                    double a = i * Math.PI / 4.0;
                    float c = (float)Math.Cos(a);
                    float s = (float)Math.Sin(a);
                    p.StartFigure();
                    p.AddLine(12f + 6.4f * c, 12f + 6.4f * s, 12f + 9.6f * c, 12f + 9.6f * s);
                }
                break;

            case KxIconGlyph.Search:
                p.AddEllipse(4f, 4f, 13f, 13f);
                p.StartFigure();
                p.AddLine(15.6f, 15.6f, 20f, 20f);
                break;

            case KxIconGlyph.Menu:
                p.StartFigure();
                p.AddLine(5f, 7f, 19f, 7f);
                p.StartFigure();
                p.AddLine(5f, 12f, 19f, 12f);
                p.StartFigure();
                p.AddLine(5f, 17f, 19f, 17f);
                break;

            default:
                // None / 未定义：返回空路径（绘制方按"无图标"处理，不画任何东西）。
                break;
        }
        return p;
    }
}
