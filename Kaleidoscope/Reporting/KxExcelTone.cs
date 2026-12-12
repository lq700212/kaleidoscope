using System.Drawing;

namespace Kaleidoscope.Reporting
{
    /// <summary>
    /// Excel 单元格高亮的语义色档（V1.11.0 首建，双栈宿主共用）。
    ///
    /// 【干什么】
    ///   把"这个格子该是什么颜色"从"红/绿/橙的裸 Color"提升为业务语义：
    ///   NG 用 <see cref="Danger"/>、OK 用 <see cref="Success"/>、越限警告用
    ///   <see cref="Warning"/>……同一个工作簿里可以同时出现任意多种色档
    ///   （例如一列判红、一列判绿），互不覆盖——每格独立套自己的 Tone。
    ///
    /// 【为什么分"实心档"和"文字档"】
    ///   实心档 = 整格底色 + 白字加粗（对标 Excel"突出显示单元格规则"，
    ///   宽表格里一眼能扫到红块）；文字档 = 只改字色、不动底色
    ///   （用于表格末尾的截断提示、说明行这类"提醒但不该抢整行"的文字）。
    ///
    /// 【怎么加新色档】
    ///   ① 在本枚举追加一个值（不要改已有值，探针/宿主按数值落盘的情况极少，
    ///      但保持稳定总没错）；② 在 <see cref="KxExcelPalette"/> 的 Resolve
    ///   里补上它的 底色/字色/是否文字档。宿主不需要改——没设过的档位直接用
    ///   <see cref="KxExcelPalette.Default"/>。
    /// </summary>
    public enum KxExcelTone
    {
        /// <summary>不高亮（普通黑字白底）。传 None 等于什么都不做，可放心按条件传。</summary>
        None = 0,

        /// <summary>危险/NG/失败：红底白字加粗（默认 = Excel 标准红 FF0000，探针按此断言）。</summary>
        Danger = 1,

        /// <summary>成功/OK/合格：绿底白字加粗。</summary>
        Success = 2,

        /// <summary>警告/临界：橙底白字加粗。</summary>
        Warning = 3,

        /// <summary>信息/提示：蓝底白字加粗。</summary>
        Info = 4,

        /// <summary>强调/特殊标记：紫底白字加粗。</summary>
        Accent = 5,

        /// <summary>中性/退役/不参与统计：灰底白字加粗。</summary>
        Neutral = 6,

        /// <summary>仅红字加粗（不动底色）：表格末尾的截断/说明提示行。</summary>
        DangerText = 10,

        /// <summary>仅绿字加粗（不动底色）。</summary>
        SuccessText = 11,

        /// <summary>仅橙字加粗（不动底色）。</summary>
        WarningText = 12,
    }

    /// <summary>
    /// 高亮色板：把 <see cref="KxExcelTone"/> 翻成具体的 底色/字色。
    ///
    /// 【什么时候需要自定义】
    ///   宿主有品牌色（例如客户要求"NG 用洋红不用纯红"）时，new 一份改几个属性，
    ///   传给 <see cref="KxExcelWorkbook.Create"/> 即可；不改则全局用
    ///   <see cref="Default"/>，与历史导出（红底白字）逐像素一致。
    ///
    /// 【线程安全】
    ///   色板对象只读使用（导出时逐格取色，不写回），一个实例可被多个工作簿共用；
    ///   但不要在导出过程中改属性（会即时影响后续格子）。要改就在 Create 之前改。
    /// </summary>
    public sealed class KxExcelPalette
    {
        /// <summary>进程级默认色板（只读约定：拿到后不要改它的属性）。</summary>
        private static readonly KxExcelPalette s_default = new KxExcelPalette();

        /// <summary>默认色板：与旧导出（MarkNgCell 红底白字）完全一致 + 新增多色档。</summary>
        public static KxExcelPalette Default
        {
            get { return s_default; }
        }

        /// <summary>危险档底色（默认纯红，Excel 标准"突出显示"颜色）。</summary>
        public Color DangerFill { get; set; }

        /// <summary>危险档字色（默认白）。</summary>
        public Color DangerFore { get; set; }

        /// <summary>成功档底色（默认 #1E8E3E 深绿，白字对比度足够）。</summary>
        public Color SuccessFill { get; set; }

        /// <summary>成功档字色（默认白）。</summary>
        public Color SuccessFore { get; set; }

        /// <summary>警告档底色（默认 #D97706 琥珀橙）。</summary>
        public Color WarningFill { get; set; }

        /// <summary>警告档字色（默认白）。</summary>
        public Color WarningFore { get; set; }

        /// <summary>信息档底色（默认 #1E6FD9 蓝）。</summary>
        public Color InfoFill { get; set; }

        /// <summary>信息档字色（默认白）。</summary>
        public Color InfoFore { get; set; }

        /// <summary>强调档底色（默认 #6D28D9 紫）。</summary>
        public Color AccentFill { get; set; }

        /// <summary>强调档字色（默认白）。</summary>
        public Color AccentFore { get; set; }

        /// <summary>中性档底色（默认 #6B7280 灰）。</summary>
        public Color NeutralFill { get; set; }

        /// <summary>中性档字色（默认白）。</summary>
        public Color NeutralFore { get; set; }

        /// <summary>仅红字档字色（默认纯红 #FF0000，与历史截断提示一致）。</summary>
        public Color DangerTextFore { get; set; }

        /// <summary>仅绿字档字色（默认 #1E8E3E）。</summary>
        public Color SuccessTextFore { get; set; }

        /// <summary>仅橙字档字色（默认 #B45309）。</summary>
        public Color WarningTextFore { get; set; }

        /// <summary>
        /// 构造默认色板。为什么在构造里逐个赋值而不是属性初始化器：
        /// 旧式 csproj 工程的 LangVersion=7.3 支持属性初始化器，但这里保持
        /// "一个地方能看到全部默认值"的可读性，顺便方便宿主对照改值。
        /// </summary>
        public KxExcelPalette()
        {
            DangerFill = Color.FromArgb(0xFF, 0xFF, 0x00, 0x00);   // Color.Red（探针按 FF0000 断言）
            DangerFore = Color.White;

            SuccessFill = Color.FromArgb(0xFF, 0x1E, 0x8E, 0x3E);
            SuccessFore = Color.White;

            WarningFill = Color.FromArgb(0xFF, 0xD9, 0x77, 0x06);
            WarningFore = Color.White;

            InfoFill = Color.FromArgb(0xFF, 0x1E, 0x6F, 0xD9);
            InfoFore = Color.White;

            AccentFill = Color.FromArgb(0xFF, 0x6D, 0x28, 0xD9);
            AccentFore = Color.White;

            NeutralFill = Color.FromArgb(0xFF, 0x6B, 0x72, 0x80);
            NeutralFore = Color.White;

            // 仅文字档：与历史截断提示"纯红字"逐像素一致（#FF0000）；想要深红可宿主自定义色板。
            DangerTextFore = Color.Red;
            SuccessTextFore = Color.FromArgb(0xFF, 0x1E, 0x8E, 0x3E);
            WarningTextFore = Color.FromArgb(0xFF, 0xB4, 0x53, 0x09);
        }

        /// <summary>
        /// 把语义色档翻译成具体颜色。
        /// </summary>
        /// <param name="tone">色档。</param>
        /// <param name="fill">输出：底色（文字档时无意义，调用方不应使用）。</param>
        /// <param name="fore">输出：字色。</param>
        /// <param name="textOnly">输出：true=只改字色不动底色。</param>
        /// <returns>false=未知色档（调用方应跳过，不要抛异常）。</returns>
        public bool TryResolve(KxExcelTone tone, out Color fill, out Color fore, out bool textOnly)
        {
            fill = Color.Empty;
            fore = Color.Empty;
            textOnly = false;

            switch (tone)
            {
                case KxExcelTone.Danger:
                    fill = DangerFill; fore = DangerFore; return true;
                case KxExcelTone.Success:
                    fill = SuccessFill; fore = SuccessFore; return true;
                case KxExcelTone.Warning:
                    fill = WarningFill; fore = WarningFore; return true;
                case KxExcelTone.Info:
                    fill = InfoFill; fore = InfoFore; return true;
                case KxExcelTone.Accent:
                    fill = AccentFill; fore = AccentFore; return true;
                case KxExcelTone.Neutral:
                    fill = NeutralFill; fore = NeutralFore; return true;
                case KxExcelTone.DangerText:
                    fore = DangerTextFore; textOnly = true; return true;
                case KxExcelTone.SuccessText:
                    fore = SuccessTextFore; textOnly = true; return true;
                case KxExcelTone.WarningText:
                    fore = WarningTextFore; textOnly = true; return true;
                default:
                    return false;
            }
        }
    }
}
