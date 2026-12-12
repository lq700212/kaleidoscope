using System.Drawing;
using OfficeOpenXml;
using OfficeOpenXml.Style;

namespace Kaleidoscope.Reporting
{
    /// <summary>
    /// 单个单元格的链式编辑器（V1.11.0）：定位一次，连续写值 / 套高亮 / 设样式。
    ///
    /// <code>
    /// ws.Cell(3, 5).Value(12).Tone(KxExcelTone.Danger);            // 写值 + 红底白字
    /// ws.Cell(1, 1).Value("标题").Bold().FontSize(14);             // 标题加粗放大
    /// ws.Cell(4, 2).Tone(KxExcelTone.Success);                     // 只上色
    /// </code>
    ///
    /// 【为什么是"轻对象"】
    ///   只持有"sheet + 行列"三个字段，真正操作时才向 EPPlus 要 Range；
    ///   写完就丢，不做缓存（导出循环里每格 new 一个，GC 压力等于一次小分配）。
    ///
    /// 【坐标】行列都从 1 开始（与 EPPlus 一致）。
    /// </summary>
    public sealed class KxExcelCell
    {
        /// <summary>所属工作表。</summary>
        private readonly KxExcelSheet _sheet;

        /// <summary>1 基行号。</summary>
        private readonly int _row;

        /// <summary>1 基列号。</summary>
        private readonly int _col;

        /// <summary>构造函数：仅供 <see cref="KxExcelSheet.Cell"/> 调用。</summary>
        internal KxExcelCell(KxExcelSheet sheet, int row, int col)
        {
            _sheet = sheet;
            _row = row;
            _col = col;
        }

        /// <summary>1 基行号。</summary>
        public int Row
        {
            get { return _row; }
        }

        /// <summary>1 基列号。</summary>
        public int Col
        {
            get { return _col; }
        }

        /// <summary>EPPlus 原生单元格（逃生门：库没覆盖的样式直接写）。</summary>
        public ExcelRange Range
        {
            get { return _sheet.Worksheet.Cells[_row, _col]; }
        }

        /// <summary>写值。</summary>
        public KxExcelCell Value(object value)
        {
            _sheet.Worksheet.Cells[_row, _col].Value = value;
            return this;
        }

        /// <summary>
        /// 套语义高亮（多色并存的核心入口）：
        /// 危险红、成功绿、警告橙、信息蓝、强调紫、中性灰，
        /// 以及只改字色的 *_Text 档。<see cref="KxExcelTone.None"/> 等于不操作，
        /// 因此可以放心写 <c>Tone(ok ? KxExcelTone.None : KxExcelTone.Danger)</c>。
        /// </summary>
        public KxExcelCell Tone(KxExcelTone tone)
        {
            KxExcelStyle.ApplyTone(Range, tone, _sheet.Palette);
            return this;
        }

        /// <summary>加粗（默认 true；传 false 取消加粗）。</summary>
        public KxExcelCell Bold()
        {
            return Bold(true);
        }

        /// <summary>加粗（默认 true；传 false 取消加粗）。</summary>
        public KxExcelCell Bold(bool bold)
        {
            try { Range.Style.Font.Bold = bold; }
            catch { }
            return this;
        }

        /// <summary>设字号（磅）。</summary>
        public KxExcelCell FontSize(float points)
        {
            KxExcelStyle.FontSize(Range, points);
            return this;
        }

        /// <summary>设字色（会覆盖 Tone 的字色，两者不要混用；Tone 一般够用）。</summary>
        public KxExcelCell TextColor(Color color)
        {
            KxExcelStyle.TextColor(Range, color);
            return this;
        }

        /// <summary>设实心底色（会覆盖 Tone 的底色，两者不要混用）。</summary>
        public KxExcelCell Fill(Color color)
        {
            KxExcelStyle.Fill(Range, color);
            return this;
        }

        /// <summary>水平对齐。</summary>
        public KxExcelCell HorizontalAlign(ExcelHorizontalAlignment align)
        {
            KxExcelStyle.HorizontalAlign(Range, align);
            return this;
        }
    }
}
