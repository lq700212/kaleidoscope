using System;

namespace Kaleidoscope.Security
{
    /// <summary>
    /// PLC 协议语义层（V2.11.6 新增）的托管侧薄封装。
    ///
    /// 【这里放什么 / 不放什么】
    ///   放：调用转发 + 参数封送 + 失败兜底（不含任何协议规则）。
    ///   不放：协议号基准常量、型号打包规则、结果码语义表、握手不变量判定——
    ///         这些全部在 native（KxSecurityNative.dll 序号 25~30）里，
    ///         托管程序集被脱壳也读不到，改托管代码也改不动语义。
    ///
    /// 【为什么下沉】协议语义是整个软件最值钱、最容易被逆向看懂的部分。
    ///   下沉后：① 逆向者必须读 C++ 才能理解协议；② 每个入口先过 native 守卫
    ///   （integrity.dat 自校验 + 自身 .text 段比对 + 反调试），改托管 DLL 无效；
    ///   ③ 审计封印由 native 内密钥生成，托管无法伪造，可事后核验日志真伪。
    ///
    /// 【失败语义】一律返回 false / 0 + 不抛异常：native 缺失（未发布版、版本过旧）
    ///   或守卫失败时，调用方按"拿不到结果"处理，**不得**因此崩溃生产链路。
    /// </summary>
    public static class PlcProtocolNative
    {
        /// <summary>PLC 协议语义层是否可用（native 已加载且含序号 25~30 导出）。</summary>
        public static bool IsAvailable
        {
            get { return KxNative.IsLoaded && KxNative.PlcAvailable; }
        }

        /// <summary>DataStore 索引 → PLC 协议号；失败返回 0（协议 40000 本身不会用到）。</summary>
        public static int ProtocolNo(int index)
        {
            int no = 0;
            if (KxNative.PlcProtocolNo(index, out no) != KxNative.Ok) return 0;
            return no;
        }

        /// <summary>
        /// 型号字符串 → 寄存器数组（每寄存器 2 个 ASCII 字符，高字节在前、尾部补 0、
        /// 超长截断、非 ASCII 替 '?'）。失败返回 false（调用方保留自己的降级路径）。
        /// </summary>
        public static bool TryPackModel(string model, int registerCount, out ushort[] registers)
        {
            registers = null;
            if (registerCount <= 0) return false;
            ushort[] regs = new ushort[registerCount];
            int count = 0;
            if (KxNative.PlcPackModel(model ?? "", regs, out count) != KxNative.Ok) return false;
            registers = regs;
            return true;
        }

        /// <summary>结果码语义（kind 0..3 → 0=复位/1=OK/2=NG/3=点位跳过）；失败返回 false。</summary>
        public static bool TryResultCode(int kind, out int code)
        {
            code = 0;
            return KxNative.PlcResultCode(kind, out code) == KxNative.Ok;
        }

        /// <summary>
        /// 握手不变量判定（只读、旁路审计用）：
        ///   verdict 0=非法组合、1=结果已写待 PLC 复位、2=已复位可释放通道、3=点位跳过。
        /// </summary>
        public static bool TryHandshakeVerdict(int channel, int requestValue, int resultValue, out int verdict)
        {
            verdict = 0;
            return KxNative.PlcHandshakeVerdict(channel, requestValue, resultValue, out verdict) == KxNative.Ok;
        }

        /// <summary>生成审计封印（16 字节，同机跨进程稳定，可事后核验日志是否被改写）。</summary>
        public static bool TrySeal(int kind, int value, out byte[] seal)
        {
            seal = null;
            byte[] buf = new byte[16];
            if (KxNative.PlcSeal(kind, value, buf) != KxNative.Ok) return false;
            seal = buf;
            return true;
        }

        /// <summary>校验审计封印：true=一致。</summary>
        public static bool VerifySeal(int kind, int value, byte[] seal)
        {
            if (seal == null || seal.Length != 16) return false;
            return KxNative.PlcSealVerify(kind, value, seal) == 1;
        }

        /// <summary>把封印转成可写日志的十六进制串（便于人工比对；失败返回空串）。</summary>
        public static string SealToHex(byte[] seal)
        {
            if (seal == null || seal.Length == 0) return "";
            const string hex = "0123456789ABCDEF";
            char[] buf = new char[seal.Length * 2];
            for (int i = 0; i < seal.Length; i++)
            {
                buf[i * 2] = hex[(seal[i] >> 4) & 0x0F];
                buf[i * 2 + 1] = hex[seal[i] & 0x0F];
            }
            return new string(buf);
        }
    }
}
