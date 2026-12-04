// =========================================================================
// KxTopCornerRegion：给面板套"顶部两角圆"的 Region（V1.1.0 新增）
//
// 【干什么】给一个**顶部停靠**的面板（弹窗标题栏）套一个"上圆下直"的裁剪区：
//   顶部两角圆、底部两角直角。
//
// 【为什么需要（WinForms 的一个隐蔽坑）】
//   ① 窗体圆角用 Form.Region 实现——它裁的是**整个窗体**的绘制区域；
//      而标题栏是**子控件**（独立 HWND），画到窗体被裁掉的角上时会
//      露出窗体底色 → 右上角出现一块颜色不对的方块。
//      实拍：LoginForm 圆角后，右上角是"淡蓝白方块 + 白 ✕"，关闭钮看着像浮在
//      一块补丁上（IrisVision 实拍坐实）。
//   ② 给标题栏自己套"顶部两角圆"的 Region 后：它的上两角与窗体圆角对齐，
//      角内区域由标题栏自己画（蓝底），角外由窗体 Region 裁掉——
//      两层配合，右上角干净无补丁。
//
// 【怎么用】
//     KxTopCornerRegion.Apply(pnlHeader, radius: 14);
//   之后若面板尺寸变化，需重套（本类提供 AttachResizeWatcher）。
//
// 【线程】UI 线程调用（Region 是 GDI 句柄）。
// =========================================================================

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Kaleidoscope.UI.WinForms;

/// <summary>
/// "顶部两角圆"Region 构建器（弹窗标题栏专用）。
/// </summary>
public static class KxTopCornerRegion
{
    /// <summary>
    /// 给面板套"顶部两角圆"的裁剪区（底边保持直角）。
    /// </summary>
    /// <param name="panel">目标面板（通常是 Dock=Top 的标题栏）。</param>
    /// <param name="radius">圆角半径（px）。</param>
    /// <param name="watchResize">尺寸变化后自动重套（默认 true）。</param>
    public static void Apply(Panel panel, int radius = 14, bool watchResize = true)
    {
        if (panel == null || panel.IsDisposed) return;
        try
        {
            Build(panel, radius);
            if (watchResize) AttachResizeWatcher(panel, radius);
        }
        catch { /* 裁剪失败只影响两角弧，不拦使用 */ }
    }

    /// <summary>按当前尺寸构建"上圆下直"的路径并套到面板上。</summary>
    private static void Build(Panel panel, int radius)
    {
        int w = panel.Width;
        int h = panel.Height;
        if (w <= 1 || h <= 1) return;

        int rad = Math.Max(0, Math.Min(radius, Math.Min(w, h) / 2));
        using (GraphicsPath p = new GraphicsPath())
        {
            if (rad <= 0)
            {
                p.AddRectangle(new Rectangle(0, 0, w, h));
            }
            else
            {
                int d = Math.Min(rad * 2, Math.Min(w, h));
                // 上两角圆（0°=右，90°=下，180°=左，270°=上）
                // 【路径必须完整闭合】只画两弧+底边会让 Region 形状怪异
                // （CloseFigure 从底边左端连回左上弧起点，绕了左侧却不是直线，
                //  裁出来的区域与预期不符——实拍踩过：关闭钮被"切"掉看不见）。
                // 显式补左边线，保证是"上圆下直"的矩形。
                p.AddArc(0, 0, d, d, 180, 90);            // 左上
                p.AddLine(d, 0, w - d, 0);                 // 上边
                p.AddArc(w - d, 0, d, d, 270, 90);        // 右上
                p.AddLine(w, d, w, h);                     // 右边
                p.AddLine(w, h, 0, h);                     // 底边
                p.AddLine(0, h, 0, d);                     // 左边
                p.CloseFigure();
            }
            Region? old = null;
            try { old = panel.Region; } catch { }
            panel.Region = new Region(p);
            try { if (old != null) old.Dispose(); } catch { }
        }
    }

    /// <summary>尺寸变化后自动重套（标题栏高度一般不变，但宽度会随窗体变）。</summary>
    private static void AttachResizeWatcher(Panel panel, int radius)
    {
        if (panel.Tag is string tag && tag.Contains("KxTopCorner")) return;
        try
        {
            panel.Resize += (s, e) =>
            {
                try
                {
                    var p = s as Panel;
                    if (p == null || p.IsDisposed) return;
                    Build(p, radius);
                }
                catch { }
            };
            panel.Tag = (panel.Tag as string ?? string.Empty) + "|KxTopCorner";
        }
        catch { }
    }
}
