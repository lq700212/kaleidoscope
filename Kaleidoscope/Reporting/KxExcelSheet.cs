using System;
using OfficeOpenXml;
using OfficeOpenXml.Style;

namespace Kaleidoscope.Reporting
{
    /// <summary>
    /// 单个工作表写表门面（V1.11.0）：写值、套高亮、表头加粗、区域 AutoFit、
    /// 列宽、冻结、筛选，全部收在这里，宿主代码只关心"第几行第几列写什么"。
    ///
    /// 【坐标约定】
    ///   行列都从 1 开始（与 EPPlus / Excel 的 Cells[r,c] 一致），不支持 0 基。
    ///   越界由 EPPlus 处理（EXCEL 最大行列 1048576 × 16384）。
    ///
    /// 【异常约定】
    ///   写值失败原样抛（这是业务错误，宿主必须知道）；
    ///   样式失败全部吞（见 <see cref="KxExcelStyle"/> 类头：样式是锦上添花，
    ///   不能因为 EPPlus 的某个颜色限制把已经写好的数据丢掉）。
    /// </summary>
    public sealed class KxExcelSheet
    {
        /// <summary>所属工作簿（为将来"跨 sheet 引用/改名去重"保留的回链）。</summary>
        private readonly KxExcelWorkbook _book;

        /// <summary>EPPlus 原生工作表（逃生门：库没覆盖的用法直接写它）。</summary>
        private readonly ExcelWorksheet _ws;

        /// <summary>高亮色板（来自工作簿 Create 时指定的那一份）。</summary>
        private readonly KxExcelPalette _palette;

        /// <summary>
        /// 构造函数：仅供 <see cref="KxExcelWorkbook.AddSheet"/> 调用。
        /// 不对外公开——宿主拿到的一定是"已经挂在某个包上"的合法 sheet。
        /// </summary>
        internal KxExcelSheet(KxExcelWorkbook book, ExcelWorksheet ws, KxExcelPalette palette)
        {
            _book = book;
            _ws = ws;
            _palette = palette ?? KxExcelPalette.Default;
        }

        /// <summary>工作表名（构造时的名字；重名自动去重后的最终名）。</summary>
        public string Name
        {
            get { return _ws.Name; }
        }

        /// <summary>EPPlus 原生工作表（逃生门）。</summary>
        public ExcelWorksheet Worksheet
        {
            get { return _ws; }
        }

        /// <summary>所属工作簿。</summary>
        public KxExcelWorkbook Workbook
        {
            get { return _book; }
        }

        /// <summary>本表使用的色板。</summary>
        public KxExcelPalette Palette
        {
            get { return _palette; }
        }

        /// <summary>
        /// 写一个单元格的值。返回本 sheet 以便链式继续写：
        /// <code>ws.Set(1,1,"标题").Set(2,1,"筛选条件");</code>
        /// </summary>
        public KxExcelSheet Set(int row, int col, object value)
        {
            _ws.Cells[row, col].Value = value;
            return this;
        }

        /// <summary>
        /// 从指定列开始写一整行（values 依次占 col, col+1, ...）。
        /// 导出时"一行十几列"的模板代码用它比十几次 Set 更短。
        /// </summary>
        public KxExcelSheet SetRow(int row, int startCol, params object[] values)
        {
            if (values == null) return this;
            for (int i = 0; i < values.Length; i++)
                _ws.Cells[row, startCol + i].Value = values[i];
            return this;
        }

        /// <summary>
        /// 定位一个单元格，返回可链式编辑的 <see cref="KxExcelCell"/>：
        /// <code>ws.Cell(3,5).Value(p.Ng).Tone(KxExcelTone.Danger);</code>
        /// </summary>
        public KxExcelCell Cell(int row, int col)
        {
            return new KxExcelCell(this, row, col);
        }

        /// <summary>
        /// 给单个单元格套语义高亮（等于 <c>Cell(row,col).Tone(tone)</c>，
        /// 但少建一个中间对象；导出循环里高频使用）。
        /// </summary>
        public KxExcelSheet Tone(int row, int col, KxExcelTone tone)
        {
            KxExcelStyle.ApplyTone(_ws.Cells[row, col], tone, _palette);
            return this;
        }

        /// <summary>
        /// 写一行表头并加粗。
        /// </summary>
        public KxExcelSheet WriteHeader(int row, int startCol, params string[] headers)
        {
            if (headers == null || headers.Length == 0) return this;
            for (int i = 0; i < headers.Length; i++)
                _ws.Cells[row, startCol + i].Value = headers[i];

            try
            {
                _ws.Cells[row, startCol, row, startCol + headers.Length - 1].Style.Font.Bold = true;
            }
            catch { }
            return this;
        }

        /// <summary>整块/区域加粗（坐标含端点）。</summary>
        public KxExcelSheet Bold(int r1, int c1, int r2, int c2)
        {
            KxExcelStyle.Bold(_ws.Cells[r1, c1, r2, c2]);
            return this;
        }

        /// <summary>整块/区域设字号（坐标含端点）。</summary>
        public KxExcelSheet FontSize(int r1, int c1, int r2, int c2, float points)
        {
            KxExcelStyle.FontSize(_ws.Cells[r1, c1, r2, c2], points);
            return this;
        }

        /// <summary>
        /// 区域按内容自动列宽（含端点）。历史代码里的
        /// <c>ws.Cells[1,1,r,n].AutoFitColumns()</c> 对应本方法。
        /// </summary>
        public KxExcelSheet AutoFit(int r1, int c1, int r2, int c2)
        {
            try { _ws.Cells[r1, c1, r2, c2].AutoFitColumns(); }
            catch { }
            return this;
        }

        /// <summary>
        /// 固定列宽（1 基列号）。点位列这类"可能上百列、逐列 AutoFit 太慢"的场景用它。
        /// </summary>
        public KxExcelSheet Width(int col, double width)
        {
            try { _ws.Column(col).Width = width; }
            catch { }
            return this;
        }

        /// <summary>
        /// 冻结窗格：rows=冻结的行数，cols=冻结的列数（0=不冻）。
        /// 数据量大的报表冻结表头后，现场滚动查看更省事。
        /// </summary>
        public KxExcelSheet Freeze(int rows, int cols)
        {
            try { _ws.View.FreezePanes(rows + 1, cols + 1); }
            catch { }
            return this;
        }

        /// <summary>
        /// 给表头区域加自动筛选下拉（坐标含端点，通常是表头行到数据末行）。
        /// </summary>
        public KxExcelSheet AutoFilter(int r1, int c1, int r2, int c2)
        {
            try { _ws.Cells[r1, c1, r2, c2].AutoFilter = true; }
            catch { }
            return this;
        }

        /// <summary>
        /// 按条件批量高亮一个区域：遍历区域内每个格子，取当前值交给
        /// <paramref name="when"/>，为 true 的套 <paramref name="tone"/>。
        ///
        /// 【典型用法】"点位统计"整列 NG 数大于 0 就标红：
        /// <code>ws.Highlight(2, 5, lastRow, 5, v =&gt; ToInt(v) &gt; 0, KxExcelTone.Danger);</code>
        ///
        /// 【性能】逐格回调，大区域（十万格级）有明显开销；导出场景通常只在
        /// 小区域用，或者写值时直接 <see cref="Tone"/> 更省。
        /// </summary>
        public KxExcelSheet Highlight(int r1, int c1, int r2, int c2,
            Func<object, bool> when, KxExcelTone tone)
        {
            if (when == null || tone == KxExcelTone.None) return this;

            for (int r = r1; r <= r2; r++)
            {
                for (int c = c1; c <= c2; c++)
                {
                    object v;
                    try { v = _ws.Cells[r, c].Value; }
                    catch { continue; }

                    bool hit;
                    try { hit = when(v); }
                    catch { continue; }   // 判定回调异常只跳过该格，不炸整表

                    if (hit) KxExcelStyle.ApplyTone(_ws.Cells[r, c], tone, _palette);
                }
            }
            return this;
        }

        /// <summary>
        /// 表格末尾追加一条"警示提示行"（默认红字加粗，占 A 列）：
        /// 数据被截断、筛选范围过大等场景用。返回实际写入的行号。
        /// </summary>
        public int AppendNotice(int row, string text, KxExcelTone tone)
        {
            _ws.Cells[row, 1].Value = text;
            KxExcelStyle.ApplyTone(_ws.Cells[row, 1], tone, _palette);
            return row;
        }
    }
}
