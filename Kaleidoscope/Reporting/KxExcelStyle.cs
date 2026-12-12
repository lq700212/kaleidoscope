using System.Drawing;
using OfficeOpenXml;
using OfficeOpenXml.Style;

namespace Kaleidoscope.Reporting
{
    /// <summary>
    /// 单元格样式的底层落点（V1.11.0）：把语义色档真正写进 EPPlus 的 Style，
    /// 以及"加粗 / 字号 / 字色 / 底色 / 对齐"这类常用样式的统一入口。
    ///
    /// 【为什么样式失败不抛异常】
    ///   Excel 样式是"锦上添花"：数据本身已经写进单元格，样式失败（老 EPPlus 的
    ///   某些颜色/主题限制、被合并单元格拒绝等）绝不能把整次导出炸掉——历史
    ///   VisionReportExport 里每个样式点都套 try/catch，就是现场掉过数据的教训。
    ///   本文件所有方法都吞掉样式异常，调用方不需要再写 try。
    ///
    /// 【与历史导出的兼容】
    ///   <see cref="KxExcelTone.Danger"/> 的默认色严格等于 System.Drawing.Color.Red
    ///   （AARRGGBB=FFFF0000）+ 白字 + 加粗，与旧 MarkNgCell 的样式一致，
    ///   回归探针按"底色以 FF0000 结尾、字色以 FFFFFF 结尾"断言仍然成立。
    /// </summary>
    public static class KxExcelStyle
    {
        /// <summary>
        /// 按语义色档套用单元格样式（实心档=整格底色+字色+加粗；文字档=只改字色+加粗）。
        /// </summary>
        /// <param name="cell">目标单元格/区域；null 安全。</param>
        /// <param name="tone">色档；<see cref="KxExcelTone.None"/> 直接返回（可放心按条件传）。</param>
        /// <param name="palette">色板；null=用 <see cref="KxExcelPalette.Default"/>。</param>
        public static void ApplyTone(ExcelRangeBase cell, KxExcelTone tone, KxExcelPalette palette)
        {
            if (cell == null || tone == KxExcelTone.None) return;

            KxExcelPalette p = palette ?? KxExcelPalette.Default;
            Color fill;
            Color fore;
            bool textOnly;
            if (!p.TryResolve(tone, out fill, out fore, out textOnly)) return;

            try
            {
                // 文字档不动底色：保留宿主已经设好的底色/斑马纹，只把字染色。
                if (!textOnly)
                {
                    cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                    cell.Style.Fill.BackgroundColor.SetColor(fill);
                }

                cell.Style.Font.Color.SetColor(fore);
                cell.Style.Font.Bold = true;
            }
            catch
            {
                // 原因：样式失败不影响数据（见类头注释）。
            }
        }

        /// <summary>加粗（null 安全，异常吞掉）。</summary>
        public static void Bold(ExcelRangeBase range)
        {
            if (range == null) return;
            try { range.Style.Font.Bold = true; }
            catch { }
        }

        /// <summary>字号（null 安全，异常吞掉）。</summary>
        public static void FontSize(ExcelRangeBase range, float points)
        {
            if (range == null) return;
            try { range.Style.Font.Size = points; }
            catch { }
        }

        /// <summary>字色（null 安全，异常吞掉）。</summary>
        public static void TextColor(ExcelRangeBase range, Color color)
        {
            if (range == null) return;
            try { range.Style.Font.Color.SetColor(color); }
            catch { }
        }

        /// <summary>实心底色（null 安全，异常吞掉）。</summary>
        public static void Fill(ExcelRangeBase range, Color color)
        {
            if (range == null) return;
            try
            {
                range.Style.Fill.PatternType = ExcelFillStyle.Solid;
                range.Style.Fill.BackgroundColor.SetColor(color);
            }
            catch { }
        }

        /// <summary>水平对齐（null 安全，异常吞掉）。</summary>
        public static void HorizontalAlign(ExcelRangeBase range, ExcelHorizontalAlignment align)
        {
            if (range == null) return;
            try { range.Style.HorizontalAlignment = align; }
            catch { }
        }
    }
}
