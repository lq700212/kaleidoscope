using System;
using System.Collections.Generic;
using System.IO;
using OfficeOpenXml;

namespace Kaleidoscope.Reporting
{
    /// <summary>
    /// 通用 Excel 工作簿门面（V1.11.0，双栈宿主共用：WinForms / WPF 同一套导出底座）。
    ///
    /// 【干什么】
    ///   把 EPPlus 的"创建包 → 加工作表 → 保存"收成一个短生命周期对象：
    ///   <code>
    ///   using (KxExcelWorkbook wb = KxExcelWorkbook.Create())
    ///   {
    ///       KxExcelSheet ws = wb.AddSheet("概览");
    ///       ws.Set(1, 1, "标题").Cell(1, 1).Bold().FontSize(14);
    ///       ...
    ///       wb.Save(path);
    ///   }
    ///   </code>
    ///
    /// 【为什么需要它（而不是各处直接 new ExcelPackage）】
    ///   ① 高亮语义统一：单元格用 <see cref="KxExcelTone"/> 表达红/绿/橙/蓝，
    ///      同一工作簿可以多种颜色并存，不再各自写 MarkNgCell；
    ///  ② 样板代码收口：表头加粗、区域 AutoFit、列宽、冻结、筛选、截断提示
    ///      这些每个导出都写一遍的琐事，集中到 <see cref="KxExcelSheet"/>；
    ///  ③ 样式失败永不炸数据：所有样式点内部吞异常（历史 MarkNgCell 的现场教训）；
    ///  ④ 宿主可以随时 <see cref="Package"/> 逃生：库没覆盖到的 EPPlus 高级用法
    ///      直接拿原生对象写，不需要为了一个冷门 API 再扩库。
    ///
    /// 【依赖与版本】
    ///   EPPlus 4.5.3.1（无 License 要求）。本类不引用任何宿主业务类型，
    ///   WinForms / WPF / 控制台都能用；导出失败时异常原样抛给调用方（由调用方
    ///   决定弹窗/日志/状态栏），库不替宿主吞业务错误。
    /// </summary>
    public sealed class KxExcelWorkbook : IDisposable
    {
        /// <summary>EPPlus 原生包（逃生门：库没覆盖的高级用法直接用它）。</summary>
        private readonly ExcelPackage _package;

        /// <summary>是否已保存（保存后仍可继续加 sheet 再存，但宿主一般一次性用完就 Dispose）。</summary>
        private bool _saved;

        /// <summary>已释放标记（Dispose 幂等）。</summary>
        private bool _disposed;

        /// <summary>当前工作簿统一使用的色板（AddSheet 时传给 sheet）。</summary>
        private readonly KxExcelPalette _palette;

        /// <summary>
        /// 私有构造：统一从 <see cref="Create"/> 进入，保证"包 + 色板"一起就绪，
        /// 不会出现"new 了包却忘了色板"的半成品状态。
        /// </summary>
        private KxExcelWorkbook(KxExcelPalette palette)
        {
            _palette = palette ?? KxExcelPalette.Default;
            _package = new ExcelPackage();
        }

        /// <summary>
        /// 创建一个空工作簿。
        /// </summary>
        /// <param name="palette">
        /// 高亮色板；null=使用 <see cref="KxExcelPalette.Default"/>
        /// （默认色与历史导出逐像素一致：NG 纯红底白字加粗）。
        /// </param>
        public static KxExcelWorkbook Create(KxExcelPalette palette)
        {
            return new KxExcelWorkbook(palette);
        }

        /// <summary>创建空工作簿（默认色板）。</summary>
        public static KxExcelWorkbook Create()
        {
            return Create(null);
        }

        /// <summary>本工作簿使用的色板（只读用途；要改请在 Create 之前配置好）。</summary>
        public KxExcelPalette Palette
        {
            get { return _palette; }
        }

        /// <summary>EPPlus 原生包（逃生门，见类头注释）。</summary>
        public ExcelPackage Package
        {
            get { return _package; }
        }

        /// <summary>
        /// 追加一个工作表并返回写表门面。
        /// 重名时自动加 " (2)"、" (3)" 后缀——Excel 不允许同名 sheet，
        /// 而导出代码里 sheet 名大多是常量，与其让 EPPlus 抛异常，不如自动去重。
        /// </summary>
        public KxExcelSheet AddSheet(string name)
        {
            if (_disposed) throw new ObjectDisposedException("KxExcelWorkbook");

            string unique = MakeUniqueSheetName(string.IsNullOrEmpty(name) ? "Sheet" : name);
            ExcelWorksheet ws = _package.Workbook.Worksheets.Add(unique);
            return new KxExcelSheet(this, ws, _palette);
        }

        /// <summary>
        /// 保存到 xlsx 文件。路径为空抛 <see cref="ArgumentException"/>（与历史导出行为一致）。
        /// 同一工作簿可多次 Save（例如"先存草稿、补数据再存终稿"），每次都重写文件。
        /// </summary>
        public void Save(string path)
        {
            if (_disposed) throw new ObjectDisposedException("KxExcelWorkbook");
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("导出路径为空", "path");

            _package.SaveAs(new FileInfo(path));
            _saved = true;
        }

        /// <summary>是否已成功保存过（宿主可用于状态栏判断，不一定需要）。</summary>
        public bool Saved
        {
            get { return _saved; }
        }

        /// <summary>
        /// 生成不重名的工作表名。Excel 的 sheet 名还有 31 字符上限与
        /// : \ / ? * [ ] 等非法字符，这里一并替换，避免宿主传入动态名时炸包。
        /// </summary>
        private string MakeUniqueSheetName(string name)
        {
            string cleaned = name;
            char[] invalid = { ':', '\\', '/', '?', '*', '[', ']' };
            for (int i = 0; i < invalid.Length; i++)
                cleaned = cleaned.Replace(invalid[i], '_');

            if (cleaned.Length > 31) cleaned = cleaned.Substring(0, 31);

            HashSet<string> exists = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < _package.Workbook.Worksheets.Count; i++)
                exists.Add(_package.Workbook.Worksheets[i + 1].Name);

            if (!exists.Contains(cleaned)) return cleaned;

            for (int n = 2; ; n++)
            {
                string suffix = " (" + n.ToString() + ")";
                int keep = Math.Min(cleaned.Length, 31 - suffix.Length);
                string candidate = cleaned.Substring(0, keep) + suffix;
                if (!exists.Contains(candidate)) return candidate;
            }
        }

        /// <summary>释放 EPPlus 包（幂等；未保存也不抛）。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _package.Dispose(); }
            catch { }
        }
    }
}
