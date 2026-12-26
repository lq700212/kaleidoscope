using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Kaleidoscope.Security
{
    /// <summary>
    /// KxSecurityNative.dll 的唯一托管入口（薄封装：只做加载、参数封送、缓冲区回收）。
    ///
    /// 【为什么自己 LoadLibraryEx + 序号 GetProcAddress，而不是 [DllImport]】
    ///   1. 防 DLL 劫持：只从 exe 同目录按绝对路径加载（LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR|DEFAULT_DIRS），
    ///      不给当前目录/环境变量 PATH 抢先命中的机会；
    ///   2. 导出表用 .def 序号 + NONAME（不暴露语义名），这里也按序号取指针；
    ///   3. 不把原生函数签名写成 DllImport 特性，减少托管元数据里可直接读到的线索。
    ///
    /// 【失败语义】DLL 缺失/导出不全/加载抛异常 → IsLoaded=false，LoadError 带原因；
    /// 所有业务方法返回错误码或空结果，LicenseGate 按"从严拒绝"处理，绝不异常放行。
    /// </summary>
    internal static class KxNative
    {
        internal const int Ok = 0;
        internal const int ErrInvalidArg = -1;
        internal const int ErrNotActivated = -2;
        internal const int ErrInvalidCode = -3;
        internal const int ErrFpMismatch = -4;
        internal const int ErrExpired = -5;
        internal const int ErrIntegrity = -6;
        internal const int ErrInternal = -7;

        internal static bool IsLoaded { get; private set; }
        internal static string LoadError { get; private set; }

        /// <summary>PLC 协议语义层（native 序号 25~30）是否可用（V2.11.6 新增）。
        /// 旧版 native 缺这组导出时为 false——协议下沉能力不可用，但授权判定照常。</summary>
        internal static bool PlcAvailable { get; private set; }

        // ---- kernel32 ----
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr LoadLibraryExW(string lpLibFileName, IntPtr hFile, uint dwFlags);

        [DllImport("kernel32.dll", EntryPoint = "GetProcAddress", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
        private static extern IntPtr GetProcAddressOrdinal(IntPtr hModule, IntPtr ordinal);

        // ---- 原生导出委托（全部手动封送指针：输出缓冲由调用方分配/释放） ----
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int InitFn(IntPtr iniPath, IntPtr regRoot, ushort productId, IntPtr builtOn);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int VoidFn();

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetStateFn(out int state, out int trialDays, IntPtr reason, int reasonCap);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetTrialExpiryFn(IntPtr buf, int cap);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetFingerprintFn(IntPtr fp8, int cap, IntPtr err, int errCap);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetCpuSerialFn(IntPtr buf, int cap);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int NewChallengeFn(IntPtr buf, int cap);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int BuildDeviceCodeFn(ushort productId, IntPtr fp8, IntPtr ch8, IntPtr outBuf, int cap);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetPrefixFn(ushort productId, IntPtr outBuf, int cap);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetProductNameFn(ushort productId, IntPtr outBuf, int cap);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int TryActivateFn(IntPtr code, IntPtr challenge, IntPtr err, int errCap);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int CheckFeatureFn(int featureId, ulong nonce, byte[] outToken, int tokenCap);

        // 放行票据（V0.0.128 加固补强①，native 序号 31/32）：签发 + 回传核销。
        // 托管侧只封送——票据的密钥域与账本全在 native 内存里。
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int IssueGrantFn(ulong nonce, byte[] outToken, int tokenCap);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int VerifyGrantFn(ulong nonce, byte[] inToken, int tokenLen);

        // ---- PLC 协议语义层（序号 25~30；V2.11.6 新增）----
        // 规则与常量只在 native 内，托管侧只做调用与封送。
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PlcProtocolNoFn(int index, out int outNo);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PlcPackModelFn(IntPtr modelUtf8, ushort[] outRegs, int regCap, out int outCount);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PlcResultCodeFn(int kind, out int outCode);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PlcHandshakeVerdictFn(int channel, int reqValue, int resultValue, out int outVerdict);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PlcSealFn(int kind, int value, byte[] outSeal, int sealCap);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int PlcSealVerifyFn(int kind, int value, byte[] seal, int sealLen);

        private static InitFn         _init;
        private static VoidFn         _refresh;
        private static GetStateFn     _getState;
        private static GetTrialExpiryFn _getTrialExpiry;
        private static GetFingerprintFn _getFingerprint;
        private static GetCpuSerialFn _getCpuSerial;
        private static NewChallengeFn _newChallenge;
        private static BuildDeviceCodeFn _buildDeviceCode;
        private static GetPrefixFn    _getPrefix;
        private static GetProductNameFn _getProductName;
        private static TryActivateFn  _tryActivate;
        private static VoidFn         _clearActivation;
        private static VoidFn         _isAllowed;
        private static CheckFeatureFn _checkFeature;
        private static VoidFn         _selfCheck;

        // 放行票据（V0.0.128 加固补强①，native 序号 31/32）
        private static IssueGrantFn   _issueGrant;
        private static VerifyGrantFn  _verifyGrant;

        // PLC 协议语义层（V2.11.6）
        private static PlcProtocolNoFn        _plcProtocolNo;
        private static PlcPackModelFn        _plcPackModel;
        private static PlcResultCodeFn       _plcResultCode;
        private static PlcHandshakeVerdictFn _plcHandshakeVerdict;
        private static PlcSealFn             _plcSeal;
        private static PlcSealVerifyFn       _plcSealVerify;

        static KxNative()
        {
            IsLoaded = false;
            try
            {
                string dir = AppDomain.CurrentDomain.BaseDirectory ?? "";
                string path = Path.Combine(dir, "KxSecurityNative.dll");
                // LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR(0x100) | LOAD_LIBRARY_SEARCH_DEFAULT_DIRS(0x1000)
                IntPtr module = LoadLibraryExW(path, IntPtr.Zero, 0x1100);
                if (module == IntPtr.Zero)
                {
                    LoadError = "无法加载授权组件 KxSecurityNative.dll（" + path + "）";
                    return;
                }
                _init = Resolve<InitFn>(module, 1);
                _refresh = Resolve<VoidFn>(module, 2);
                _getState = Resolve<GetStateFn>(module, 3);
                _getTrialExpiry = Resolve<GetTrialExpiryFn>(module, 4);
                _getFingerprint = Resolve<GetFingerprintFn>(module, 5);
                _getCpuSerial = Resolve<GetCpuSerialFn>(module, 6);
                _newChallenge = Resolve<NewChallengeFn>(module, 7);
                _buildDeviceCode = Resolve<BuildDeviceCodeFn>(module, 8);
                _getPrefix = Resolve<GetPrefixFn>(module, 9);
                _getProductName = Resolve<GetProductNameFn>(module, 10);
                _tryActivate = Resolve<TryActivateFn>(module, 11);
                _clearActivation = Resolve<VoidFn>(module, 12);
                _isAllowed = Resolve<VoidFn>(module, 13);
                _checkFeature = Resolve<CheckFeatureFn>(module, 14);
                _selfCheck = Resolve<VoidFn>(module, 15);
                // 放行票据（V0.0.128 加固补强①）：序号 31/32。
                // 【为什么要票据】IsAllowed 返回裸 int，托管侧无法辨别它被没被内存 hook 改过；
                //   票据方案要求托管侧把 native 签发的票据**回传 native 核销**才算放行成立，
                //   伪造返回值就失去意义（native 内部记账 + 一次性消费）。
                _issueGrant = Resolve<IssueGrantFn>(module, 31);
                _verifyGrant = Resolve<VerifyGrantFn>(module, 32);
                // PLC 协议语义层（V2.11.6，序号 25~30）
                _plcProtocolNo = Resolve<PlcProtocolNoFn>(module, 25);
                _plcPackModel = Resolve<PlcPackModelFn>(module, 26);
                _plcResultCode = Resolve<PlcResultCodeFn>(module, 27);
                _plcHandshakeVerdict = Resolve<PlcHandshakeVerdictFn>(module, 28);
                _plcSeal = Resolve<PlcSealFn>(module, 29);
                _plcSealVerify = Resolve<PlcSealVerifyFn>(module, 30);
                if (_init == null || _refresh == null || _getState == null || _getTrialExpiry == null ||
                    _getFingerprint == null || _getCpuSerial == null || _newChallenge == null ||
                    _buildDeviceCode == null || _getPrefix == null || _getProductName == null ||
                    _tryActivate == null || _clearActivation == null || _isAllowed == null ||
                    _checkFeature == null || _selfCheck == null)
                {
                    LoadError = "授权组件导出表不完整";
                    return;
                }
                // PLC 协议语义层是可选能力（旧版 native 没有这 6 个导出时不阻断授权判定）：
                // 缺失只让协议下沉能力不可用，授权/完整性判定照常。
                PlcAvailable = _plcProtocolNo != null && _plcPackModel != null && _plcResultCode != null &&
                               _plcHandshakeVerdict != null && _plcSeal != null && _plcSealVerify != null;
                IsLoaded = true;
                LoadError = null;
            }
            catch (Exception ex)
            {
                LoadError = "无法加载授权组件：" + ex.Message;
            }
        }

        private static T Resolve<T>(IntPtr module, int ordinal) where T : class
        {
            try
            {
                IntPtr p = GetProcAddressOrdinal(module, new IntPtr(ordinal));
                if (p == IntPtr.Zero) return null;
                return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
            }
            catch (Exception)
            {
                return null;
            }
        }

        // ---- 封送辅助 ----
        private static IntPtr StrW(string s)
        {
            return s == null ? IntPtr.Zero : Marshal.StringToHGlobalUni(s);
        }

        private static IntPtr StrA(string s)
        {
            return s == null ? IntPtr.Zero : Marshal.StringToHGlobalAnsi(s);
        }

        private static IntPtr Buf(int chars)
        {
            return Marshal.AllocHGlobal(chars * 2);
        }

        private static string ReadW(IntPtr p)
        {
            if (p == IntPtr.Zero) return "";
            try { return Marshal.PtrToStringUni(p) ?? ""; } catch { return ""; }
        }

        private static string ReadA(IntPtr p)
        {
            if (p == IntPtr.Zero) return "";
            try { return Marshal.PtrToStringAnsi(p) ?? ""; } catch { return ""; }
        }

        // ---- 高层调用（字符串封送 + 缓冲释放由这里统一负责） ----

        internal static int Init(string iniPath, string regRoot, ushort productId, string builtOn)
        {
            if (!IsLoaded) return ErrInternal;
            IntPtr p1 = StrW(iniPath), p2 = StrW(regRoot), p4 = StrW(builtOn);
            try { return _init(p1, p2, productId, p4); }
            catch (Exception) { return ErrInternal; }
            finally { if (p1 != IntPtr.Zero) Marshal.FreeHGlobal(p1); if (p2 != IntPtr.Zero) Marshal.FreeHGlobal(p2); if (p4 != IntPtr.Zero) Marshal.FreeHGlobal(p4); }
        }

        internal static int Refresh()
        {
            if (!IsLoaded) return ErrInternal;
            try { return _refresh(); } catch (Exception) { return ErrInternal; }
        }

        internal static int GetState(out int state, out int trialDays, out string reason)
        {
            state = 0; trialDays = 0; reason = "";
            if (!IsLoaded) return ErrInternal;
            IntPtr buf = Buf(1024);
            try
            {
                int rc = _getState(out state, out trialDays, buf, 1024);
                reason = ReadW(buf);
                return rc;
            }
            catch (Exception) { return ErrInternal; }
            finally { Marshal.FreeHGlobal(buf); }
        }

        internal static string GetTrialExpiry()
        {
            if (!IsLoaded) return "";
            IntPtr buf = Buf(32);
            try
            {
                int rc = _getTrialExpiry(buf, 32);
                return rc == Ok ? ReadW(buf) : "";
            }
            catch (Exception) { return ""; }
            finally { Marshal.FreeHGlobal(buf); }
        }

        internal static int GetFingerprint(out string fp8, out string error)
        {
            fp8 = ""; error = "";
            if (!IsLoaded) return ErrInternal;
            IntPtr pFp = Marshal.AllocHGlobal(128);
            IntPtr pErr = Buf(1024);
            try
            {
                int rc = _getFingerprint(pFp, 128, pErr, 1024);
                fp8 = ReadA(pFp);
                error = ReadW(pErr);
                return rc;
            }
            catch (Exception) { return ErrInternal; }
            finally { Marshal.FreeHGlobal(pFp); Marshal.FreeHGlobal(pErr); }
        }

        internal static int GetCpuSerial(out string cpu)
        {
            cpu = "";
            if (!IsLoaded) return ErrInternal;
            IntPtr buf = Buf(256);
            try
            {
                int rc = _getCpuSerial(buf, 256);
                cpu = ReadW(buf);
                return rc;
            }
            catch (Exception) { return ErrInternal; }
            finally { Marshal.FreeHGlobal(buf); }
        }

        internal static int NewChallenge(out string challenge)
        {
            challenge = "";
            if (!IsLoaded) return ErrInternal;
            IntPtr buf = Marshal.AllocHGlobal(64);
            try
            {
                int rc = _newChallenge(buf, 64);
                challenge = ReadA(buf);
                return rc;
            }
            catch (Exception) { return ErrInternal; }
            finally { Marshal.FreeHGlobal(buf); }
        }

        internal static int BuildDeviceCode(ushort productId, string fp8, string ch8, out string code)
        {
            code = "";
            if (!IsLoaded) return ErrInternal;
            IntPtr a = StrA(fp8 ?? ""), b = StrA(ch8 ?? ""), outBuf = Marshal.AllocHGlobal(128);
            try
            {
                int rc = _buildDeviceCode(productId, a, b, outBuf, 128);
                code = ReadA(outBuf);
                return rc;
            }
            catch (Exception) { return ErrInternal; }
            finally
            {
                if (a != IntPtr.Zero) Marshal.FreeHGlobal(a);
                if (b != IntPtr.Zero) Marshal.FreeHGlobal(b);
                Marshal.FreeHGlobal(outBuf);
            }
        }

        internal static string GetDeviceCodePrefix(ushort productId)
        {
            if (!IsLoaded) return null;
            IntPtr buf = Marshal.AllocHGlobal(32);
            try
            {
                int rc = _getPrefix(productId, buf, 32);
                return rc == Ok ? ReadA(buf) : null;
            }
            catch (Exception) { return null; }
            finally { Marshal.FreeHGlobal(buf); }
        }

        internal static string GetProductName(ushort productId)
        {
            if (!IsLoaded) return null;
            IntPtr buf = Buf(128);
            try
            {
                int rc = _getProductName(productId, buf, 128);
                return rc == Ok ? ReadW(buf) : null;
            }
            catch (Exception) { return null; }
            finally { Marshal.FreeHGlobal(buf); }
        }

        internal static int TryActivate(string code, string challenge, out string error)
        {
            error = "";
            if (!IsLoaded) return ErrInternal;
            IntPtr a = StrA(code ?? ""), b = StrA(challenge ?? ""), pErr = Buf(1024);
            try
            {
                int rc = _tryActivate(a, b, pErr, 1024);
                error = ReadW(pErr);
                return rc;
            }
            catch (Exception) { return ErrInternal; }
            finally
            {
                if (a != IntPtr.Zero) Marshal.FreeHGlobal(a);
                if (b != IntPtr.Zero) Marshal.FreeHGlobal(b);
                Marshal.FreeHGlobal(pErr);
            }
        }

        internal static int ClearActivation()
        {
            if (!IsLoaded) return ErrInternal;
            try { return _clearActivation(); } catch (Exception) { return ErrInternal; }
        }

        internal static int IsAllowed()
        {
            if (!IsLoaded) return 0;
            try { return _isAllowed(); } catch (Exception) { return 0; }
        }

        internal static int CheckFeature(int featureId, ulong nonce, byte[] token)
        {
            if (!IsLoaded) return ErrInternal;
            try { return _checkFeature(featureId, nonce, token, token == null ? 0 : token.Length); }
            catch (Exception) { return ErrInternal; }
        }

        // ---- 放行票据（V0.0.128 加固补强①）----
        // IssueGrant：native 在"授权态可用 + 完整性通过 + 无调试器"时签发票据并记账。
        // VerifyGrant：把票据回传 native 核销（HMAC 重算 + 查账本 + 一次性消费）。
        internal static int IssueGrant(ulong nonce, byte[] token)
        {
            if (!IsLoaded || _issueGrant == null) return ErrInternal;
            try { return _issueGrant(nonce, token, token == null ? 0 : token.Length); }
            catch (Exception) { return ErrInternal; }
        }

        internal static int VerifyGrant(ulong nonce, byte[] token)
        {
            if (!IsLoaded || _verifyGrant == null) return ErrInternal;
            try { return _verifyGrant(nonce, token, token == null ? 0 : token.Length); }
            catch (Exception) { return ErrInternal; }
        }

        internal static int SelfCheck()
        {
            if (!IsLoaded) return ErrInternal;
            try { return _selfCheck(); } catch (Exception) { return ErrInternal; }
        }

        // ---- PLC 协议语义层（V2.11.6；规则在 native 内，托管只封送）----

        internal static int PlcProtocolNo(int index, out int protocolNo)
        {
            protocolNo = 0;
            if (!IsLoaded || !PlcAvailable) return ErrInternal;
            try { return _plcProtocolNo(index, out protocolNo); }
            catch (Exception) { return ErrInternal; }
        }

        internal static int PlcPackModel(string modelUtf8, ushort[] regs, out int count)
        {
            count = 0;
            if (!IsLoaded || !PlcAvailable) return ErrInternal;
            if (regs == null || regs.Length == 0) return ErrInvalidArg;
            // ⚠️ 必须按 UTF-8 封送：native 侧按 UTF-8 严格解码成码元后再判断 ASCII。
            //   若用 ANSI 封送（中文系统上是 GBK），native 解码失败 → 内容全丢。
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(modelUtf8 ?? "");
            IntPtr pModel = Marshal.AllocHGlobal(bytes.Length + 1);
            try
            {
                if (bytes.Length > 0) Marshal.Copy(bytes, 0, pModel, bytes.Length);
                Marshal.WriteByte(pModel, bytes.Length, 0);   // NUL 结尾
                return _plcPackModel(pModel, regs, regs.Length, out count);
            }
            catch (Exception) { return ErrInternal; }
            finally { Marshal.FreeHGlobal(pModel); }
        }

        internal static int PlcResultCode(int kind, out int code)
        {
            code = 0;
            if (!IsLoaded || !PlcAvailable) return ErrInternal;
            try { return _plcResultCode(kind, out code); }
            catch (Exception) { return ErrInternal; }
        }

        internal static int PlcHandshakeVerdict(int channel, int requestValue, int resultValue, out int verdict)
        {
            verdict = 0;
            if (!IsLoaded || !PlcAvailable) return ErrInternal;
            try { return _plcHandshakeVerdict(channel, requestValue, resultValue, out verdict); }
            catch (Exception) { return ErrInternal; }
        }

        internal static int PlcSeal(int kind, int value, byte[] seal)
        {
            if (!IsLoaded || !PlcAvailable) return ErrInternal;
            if (seal == null || seal.Length < 16) return ErrInvalidArg;
            try { return _plcSeal(kind, value, seal, seal.Length); }
            catch (Exception) { return ErrInternal; }
        }

        internal static int PlcSealVerify(int kind, int value, byte[] seal)
        {
            if (!IsLoaded || !PlcAvailable) return ErrInternal;
            if (seal == null || seal.Length != 16) return ErrInvalidArg;
            try { return _plcSealVerify(kind, value, seal, seal.Length); }
            catch (Exception) { return ErrInternal; }
        }
    }
}
