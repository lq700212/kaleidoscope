using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using Kaleidoscope.Utils;

namespace Kaleidoscope.Security
{
    /// <summary>
    /// 软件激活门禁（薄封装）：所有判定、验签、指纹、状态机、水位都在
    /// KxSecurityNative.dll（纯 native C++），本类只做：
    ///   ① 配置同步（产品 ID / 状态文件 / 注册表根 / 构建下限覆盖点）；
    ///   ② 把 native 返回的状态码/字符串映射回原有公共 API；
    ///   ③ Debug 构建的开发自动授权兜底（#if DEBUG，发布 Release 编译期不存在）；
    ///   ④ 多点特性校验入口 <see cref="CheckFeature"/>（native 返回不透明令牌）。
    ///
    /// 【为什么改成薄封装】旧版验签/指纹/状态机/水位全在托管 IL 里，反编译源码级可读，
    /// 改一条 IL（IsProductionAllowed 返回 true）即可全开。下沉 native 后静态反编译看不到逻辑，
    /// 配合 Release 自校验（integrity.dat 清单 + 文件哈希）与反调试，把绕过成本抬到逆向级别。
    ///
    /// 【状态机】LicenseState 五态：NotActivated → Expired / Trial / Permanent → FingerprintError。
    /// Refresh() 是唯一重算口（启动 / 每小时巡检 / 激活成功后调）。
    /// 任何生产路径一律调 <see cref="IsProductionAllowed"/> 或 <see cref="CheckFeature"/>，
    /// 不要自己读 ini 判断。
    ///
    /// 【线程】Refresh/TryActivate 建议 UI 线程调用；IsProductionAllowed/CheckFeature 可跨线程
    /// （native 内部用递归锁保护状态）。1 秒定时拍调 CheckFeature 是轻量操作（不做 WMI/文件扫描）。
    /// </summary>
    public enum LicenseState
    {
        /// <summary>无激活记录 / 激活码无效（被篡改或非本机码）。</summary>
        NotActivated = 0,
        /// <summary>试用授权中（TrialExpiry 前有效）。</summary>
        Trial = 1,
        /// <summary>永久授权。</summary>
        Permanent = 2,
        /// <summary>试用到期 / 时钟回拨被判定 / 运行环境校验失败。</summary>
        Expired = 3,
        /// <summary>本机指纹与 ini 记录不符（目录克隆 / 硬件变化 / ini 被改）。</summary>
        FingerprintError = 4,
    }

    public static class LicenseGate
    {
        /// <summary>SQLite DbMeta 水位键（旧桥接口常量，保留给宿主自定义存储参考；native 核不消费）。</summary>
        public const string SqliteWaterMarkKey = "LicenseWaterMark";

        /// <summary>授权状态 ini 文件路径覆盖点（null/空 = 默认 exe\MainSetting\LicenseState.ini）。
        /// App 启动时设为 exe\data\LicenseState.ini；回归探针指向临时目录隔离真机记录。</summary>
        public static string StateIniPathOverride;

        /// <summary>注册表键根（水位存储 B；HKCU 用户权限即可写）。RFIDPostPro 设为 Software\RFIDPostPro\License。</summary>
        public static string RegRootOverride = @"Software\HuaJiVision\License";

        /// <summary>水位下限（构建日期，格式 yyyy-MM-dd HH:mm）。与 exe 修改时间取大做下限。</summary>
        public static string BuiltOnOverride = "2026-11-04 00:00";

        /// <summary>产品隔离目标产品 ID（验签通过后 payload 产品 ID 必须等于它）。</summary>
        public static ushort HostProductId = LicenseCodec.ProductHuaJiVision;

#if DEBUG
        /// <summary>开发构建自动授权天数（仅 #if DEBUG 段消费，Release 编译期剥除）。</summary>
        public static int DevTrialDays = 90;

        /// <summary>开发兜底旁路环境变量（仅 #if DEBUG 段读；值="0" 时关闭开发自动授权兜底）。</summary>
        public const string EnvKeyDebugLicenseOff = "KX_DEV_LICENSE";

        private static bool mDevTrialLogged;
        private static bool mDebugTrialApplied;
#endif

        // 配置同步缓存：只有覆盖点变化时才重新 KxLicInit
        private static readonly object ConfigSyncLock = new object();
        private static bool s_inited;
        private static string s_lastPath;
        private static string s_lastReg;
        private static ushort s_lastProduct;
        private static string s_lastBuiltOn;

        private static long s_nonce;

        /// <summary>当前授权状态（Refresh() 重算；初始 NotActivated）。</summary>
        public static LicenseState CurrentState { get; private set; }

        /// <summary>试用到期日（State=Trial 时有意义；到期日当天 24 点前可用）。</summary>
        public static DateTime TrialExpiry { get; private set; }

        /// <summary>最近一次 Refresh 判定的补充原因（日志/提示用；可为空）。</summary>
        public static string LastReason { get; private set; }

        /// <summary>把覆盖点同步给 native（字段变化才调 KxLicInit）。</summary>
        private static void SyncConfig()
        {
            string path = StateIniPathOverride ?? "";
            string reg = RegRootOverride ?? "";
            string builtOn = BuiltOnOverride ?? "";
            ushort product = HostProductId;
            lock (ConfigSyncLock)
            {
                if (s_inited && path == s_lastPath && reg == s_lastReg &&
                    product == s_lastProduct && builtOn == s_lastBuiltOn)
                    return;
                KxNative.Init(
                    path.Length == 0 ? null : path,
                    reg.Length == 0 ? null : reg,
                    product,
                    builtOn.Length == 0 ? null : builtOn);
                s_inited = true;
                s_lastPath = path;
                s_lastReg = reg;
                s_lastProduct = product;
                s_lastBuiltOn = builtOn;
            }
        }

        private static bool EnsureNative()
        {
            if (KxNative.IsLoaded) return true;
            CurrentState = LicenseState.NotActivated;
            LastReason = KxNative.LoadError ?? "无法加载授权组件";
            return false;
        }

        /// <summary>后台预热指纹（重复调用幂等；成功一次后 native 内缓存）。</summary>
        public static void Warmup()
        {
            try
            {
                if (!KxNative.IsLoaded) return;
                SyncConfig();
                string fp, err;
                KxNative.GetFingerprint(out fp, out err);
            }
            catch { /* 预热失败不致命，TryGetFingerprint 会同步重查并报错 */ }
        }

        /// <summary>取本机指纹（8 位大写 hex）。返回 false = 采集失败（error 带原因）。</summary>
        public static bool TryGetFingerprint(out string fp8Hex, out string error)
        {
            fp8Hex = null;
            error = null;
            if (!KxNative.IsLoaded)
            {
                error = KxNative.LoadError ?? "无法加载授权组件";
                return false;
            }
            SyncConfig();
            int rc = KxNative.GetFingerprint(out fp8Hex, out error);
            if (rc != KxNative.Ok)
            {
                if (string.IsNullOrEmpty(error)) error = "指纹采集失败";
                return false;
            }
            error = null;
            return true;
        }

        /// <summary>CPU 序列号（展示/诊断用）；失败返回 null。</summary>
        public static string GetCpuSerialNumber()
        {
            if (!KxNative.IsLoaded) return null;
            string cpu;
            if (KxNative.GetCpuSerial(out cpu) != KxNative.Ok) return null;
            return string.IsNullOrEmpty(cpu) ? null : cpu;
        }

        /// <summary>取当前 era 挑战值（同一 30 天档内恒定；跨档自动滚动）。</summary>
        public static string NewChallenge()
        {
            if (!KxNative.IsLoaded) return "";
            SyncConfig();
            string ch;
            return KxNative.NewChallenge(out ch) == KxNative.Ok ? ch : "";
        }

        /// <summary>当前挑战值（与 NewChallenge 同口径）。</summary>
        public static string CurrentChallenge()
        {
            return NewChallenge();
        }

        /// <summary>
        /// 重算授权状态（启动 / 每小时巡检 / 激活成功后调）。
        /// native 负责指纹→记录→验签→产品比对→指纹比对→到期→回拨水位全链；
        /// 返回值落定后本方法再跑一次自校验并同步公共属性。
        /// </summary>
        public static void Refresh()
        {
            string guardErr;
            if (!IntegrityGuard.VerifyFull(out guardErr))
            {
                CurrentState = LicenseState.NotActivated;
                LastReason = "授权校验未通过（程序完整性校验失败" +
                    (string.IsNullOrEmpty(guardErr) ? "" : "：" + guardErr) + "）";
                try { LogHelper.Info("[License] 托管完整性校验未通过：" + (guardErr ?? "未知原因")); } catch { }
                return;
            }
            if (!EnsureNative()) return;
            SyncConfig();
#if DEBUG
            mDebugTrialApplied = false;
#endif
            int rc = KxNative.Refresh();
            if (rc != KxNative.Ok)
            {
                CurrentState = LicenseState.NotActivated;
                LastReason = rc == KxNative.ErrIntegrity
                    ? "授权校验未通过（程序完整性校验失败或运行环境异常）"
                    : "授权判定异常";
                return;
            }

            int state;
            int trialDays;
            string reason;
            int gs = KxNative.GetState(out state, out trialDays, out reason);
            if (gs != KxNative.Ok)
            {
                CurrentState = LicenseState.NotActivated;
                LastReason = gs == KxNative.ErrIntegrity
                    ? "授权校验未通过（程序完整性校验失败或运行环境异常）"
                    : "授权判定异常";
                return;
            }
            CurrentState = (LicenseState)state;
            LastReason = reason ?? "";
            TrialExpiry = default(DateTime);
            string expiryText = KxNative.GetTrialExpiry();
            if (!string.IsNullOrEmpty(expiryText))
            {
                DateTime dt;
                if (DateTime.TryParseExact(expiryText, "yyyy-MM-dd",
                    System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out dt))
                    TrialExpiry = dt;
            }

            // 自校验（Release 发布态：清单签名 + 文件哈希 + 反调试；Debug 恒 0）
            int sc = KxNative.SelfCheck();
            if (sc != 0)
            {
                CurrentState = LicenseState.NotActivated;
                LastReason = "授权校验未通过（程序完整性校验失败或运行环境异常）";
                try { LogHelper.Info("[License] 自校验未通过，返回码=" + sc); } catch { }
            }

#if DEBUG
            ApplyDebugTrialLicense();
#endif
        }

        /// <summary>
        /// 生产放行判据（全工程唯一口）。每次问 native（轻量，无 IO/WMI）：
        /// 授权态可用 + 试用未过期 + Release 自校验/反调试通过才 true。
        ///
        /// 【V0.0.128 加固补强①：放行票据核销】
        /// 原来这里只问 native 一句"允许吗"（KxLicIsAllowed 返回裸 int）。托管侧拿到的
        /// bool 无法辨别它是 native 亲口说的，还是被内存 hook / IL patch 改成了 true——
        /// 那等于"主判定"这一路没有防动态补丁。
        /// 现在改成**双向核销**：
        ///   ① native 签发票据（KxLicIssueGrant）——内部判定授权态可用 + 完整性通过 +
        ///      无调试器，并把 nonce 记进 native 自己的票据账本；
        ///   ② 托管侧把票据**回传 native** 核销（KxLicVerifyGrant）——native 重算 HMAC
        ///      比对 + 查账本 + 一次性消费；
        ///   ③ 两步都成功才算放行成立。
        /// 伪造 bool 返回值没有意义：拿不到 native 签发的票据，托管侧过不了核销；
        /// 伪造票据也不可能：密钥只在 native 内存里（运行期还原、用完清零）。
        /// 【性能】票据是纯内存 HMAC，无文件 IO；与 IsAllowed 一样属于轻量路径。
        /// 【降级】旧版 native（无序号 31/32）→ 票据不可用 → 判不放行（从严，
        ///   宁可现场报错也不放过；新版发布包必带新 native）。
        /// </summary>
        public static bool IsProductionAllowed()
        {
#if DEBUG
            if (mDebugTrialApplied) return true;
#endif
            if (!KxNative.IsLoaded) return false;
            SyncConfig();
            string guardErr;
            if (!IntegrityGuard.VerifyFast(out guardErr)) return false;
            if (KxNative.IsAllowed() == 0) return false;
            if (CurrentState != LicenseState.Permanent && CurrentState != LicenseState.Trial)
                return false;
            return VerifyGrantRoundTrip();
        }

        /// <summary>
        /// 放行票据的"签发→回传核销"一轮（V0.0.128 加固补强①）。
        /// nonce 由托管侧生成（每次调用新值），native 侧按 nonce 记账并一次性消费——
        /// 同一票据不能核销两次，跨进程/跨 nonce 无效。
        /// </summary>
        private static bool VerifyGrantRoundTrip()
        {
            ulong nonce = NextGrantNonce();
            byte[] token = new byte[16];
            if (KxNative.IssueGrant(nonce, token) != KxNative.Ok) return false;
            return KxNative.VerifyGrant(nonce, token) == KxNative.Ok;
        }

        /// <summary>放行票据 nonce（单调递增 + 进程内随机盐，防跨进程重放）。</summary>
        private static ulong NextGrantNonce()
        {
            long n = Interlocked.Increment(ref s_nonce);
            return unchecked((ulong)n ^ ((ulong)Environment.TickCount << 32) ^ 0x9E3779B97F4A7C15UL);
        }

        /// <summary>
        /// 向 native 申领一张放行票据（V0.0.128 加固补强①，公开供宿主与回归探针使用）。
        /// 成功返回 true 并把票据写入 token（16 字节）+ nonce（回传核销时要用）。
        /// 【为什么公开】主判定要能被独立验证"签发→核销"闭环，宿主侧与子模块回归探针
        /// 都需要直接驱动这两步（测试伪造票据/重放票据必须能观察到失败）。
        /// </summary>
        public static bool TryIssueGrant(out ulong nonce, out byte[] token)
        {
            nonce = 0;
            token = null;
            if (!KxNative.IsLoaded) return false;
            SyncConfig();
            nonce = NextGrantNonce();
            byte[] buf = new byte[16];
            if (KxNative.IssueGrant(nonce, buf) != KxNative.Ok) { nonce = 0; return false; }
            token = buf;
            return true;
        }

        /// <summary>
        /// 把放行票据回传 native 核销（V0.0.128 加固补强①，公开供宿主与回归探针使用）。
        /// 返回 true = native 确认这张票据确实是自己签发、HMAC 一致、且未被用过。
        /// 【一次性】同一张票据第二次核销必失败（native 账本消费后即失效）。
        /// </summary>
        public static bool VerifyGrant(ulong nonce, byte[] token)
        {
            if (!KxNative.IsLoaded) return false;
            SyncConfig();
            return KxNative.VerifyGrant(nonce, token) == KxNative.Ok;
        }

        /// <summary>
        /// 多点特性校验（替代"只改一个静态 bool 就全开"）：按 feature 独立问 native，
        /// 成功时 native 写出不透明令牌（16 字节）。失败包含未激活/过期/完整性被改/调试器。
        /// <para>featureId：1=启动采集 2=周期巡检 3=上报发送 4=导出记录 5=保存配置 6=诊断探针。</para>
        /// </summary>
        public static bool CheckFeature(int featureId)
        {
            ulong nonce;
            byte[] token;
            return CheckFeatureCore(featureId, out nonce, out token);
        }

        /// <summary>
        /// 多点特性校验并取出不透明令牌（16 字节）与对应 nonce。
        /// <para>关键动作（MES 上报组帧）必须把令牌回传给 native 消费：native 校验 HMAC
        /// 且保证同一 nonce 只用一次；绕过托管判定拿不到合法令牌，也就拼不出上报报文。</para>
        /// </summary>
        public static bool TryCheckFeatureWithToken(int featureId, out ulong nonce, out byte[] token)
        {
            return CheckFeatureCore(featureId, out nonce, out token);
        }

        private static bool CheckFeatureCore(int featureId, out ulong nonce, out byte[] token)
        {
            nonce = 0;
            token = null;
#if DEBUG
            if (mDebugTrialApplied) return true;
#endif
            if (!KxNative.IsLoaded) return false;
            SyncConfig();
            string guardErr;
            if (!IntegrityGuard.VerifyFast(out guardErr)) return false;
            long n = Interlocked.Increment(ref s_nonce);
            ulong nv = unchecked((ulong)n ^ ((ulong)Environment.TickCount << 32));
            byte[] buf = new byte[16];
            int rc = KxNative.CheckFeature(featureId, nv, buf);
            if (rc != KxNative.Ok) return false;
            nonce = nv;
            token = buf;
            return true;
        }

        /// <summary>状态中文文案（激活窗状态行/日志/弹窗统一用）。</summary>
        public static string StateText()
        {
            switch (CurrentState)
            {
                case LicenseState.Permanent: return "激活状态: 永久使用";
                case LicenseState.Trial: return "激活状态: 剩余使用天数 / " + Math.Max(0, (TrialExpiry.Date - DateTime.Now.Date).Days);
                case LicenseState.Expired: return "激活状态: 软件已过期";
                case LicenseState.FingerprintError: return "激活状态: 设备指纹不符，请联系厂商";
                default: return "激活状态: 未激活";
            }
        }

        /// <summary>
        /// 尝试激活：native 完成验签→产品/指纹/挑战比对→写 ini→重算。
        /// 返回 null=成功；非 null=失败原因（中文，直接展示给用户）。
        /// </summary>
        public static string TryActivate(string codeText, string currentChallenge)
        {
            if (!KxNative.IsLoaded) return "授权组件不可用，请联系厂商";
            SyncConfig();
            string guardErr;
            if (!IntegrityGuard.VerifyFast(out guardErr))
                return "程序完整性校验未通过，无法激活" + (string.IsNullOrEmpty(guardErr) ? "" : "：" + guardErr);
            string error;
            int rc = KxNative.TryActivate(codeText ?? "", currentChallenge ?? "", out error);
            if (rc == KxNative.ErrIntegrity)
                return "授权校验未通过（程序完整性校验失败或运行环境异常）";
            if (rc != KxNative.Ok)
                return string.IsNullOrEmpty(error) ? "激活失败，请核对激活码" : error;
            Refresh(); // 同步包装层状态/自校验结果
            return null;
        }

        /// <summary>清空授权记录（设备指纹不符时的自愈入口——重新激活即可覆盖）。</summary>
        public static void ClearActivation()
        {
            if (!KxNative.IsLoaded) return;
            SyncConfig();
            try { KxNative.ClearActivation(); } catch { /* 清记录失败下次 Refresh 会按指纹不符锁死，不致命 */ }
        }

#if DEBUG
        /// <summary>
        /// 【开发构建自动授权——仅 Debug 编译存在（默认 90 天）】
        /// 真实状态不可用时按"exe 编译时间 + DevTrialDays"兜内存态 Trial；
        /// 环境变量 KX_DEV_LICENSE=0 只能收紧（关掉兜底）不能放宽。
        /// Release 编译期整段剥除，现场产物不存在该逻辑。
        /// </summary>
        private static void ApplyDebugTrialLicense()
        {
            try
            {
                if (CurrentState == LicenseState.Permanent || CurrentState == LicenseState.Trial) return;
                if (string.Equals(Environment.GetEnvironmentVariable(EnvKeyDebugLicenseOff), "0",
                    StringComparison.Ordinal)) return;

                DateTime anchor = DateTime.MinValue;
                try
                {
                    Assembly entry = Assembly.GetEntryAssembly();
                    string exePath = entry == null ? null : entry.Location;
                    if (!string.IsNullOrEmpty(exePath)) anchor = File.GetLastWriteTime(exePath);
                }
                catch (Exception) { }
                DateTime buildFloor;
                if (DateTime.TryParse(BuiltOnOverride, out buildFloor) && anchor < buildFloor) anchor = buildFloor;

                DateTime expiry = anchor.Date.AddDays(DevTrialDays);
                if (DateTime.Now.Date > expiry.Date)
                {
                    CurrentState = LicenseState.Expired;
                    LastReason = "开发构建自动授权已于 " + expiry.ToString("yyyy-MM-dd")
                        + " 到期（重新编译即自动续 90 天）";
                    return;
                }

                CurrentState = LicenseState.Trial;
                TrialExpiry = expiry;
                mDebugTrialApplied = true;
                LastReason = "开发构建自动授权（Debug 版 " + DevTrialDays + " 天，重编即续）";
                if (!mDevTrialLogged)
                {
                    mDevTrialLogged = true;
                    try
                    {
                        LogHelper.Info("[License] 开发构建自动授权生效（Debug）：到期 "
                            + expiry.ToString("yyyy-MM-dd") + "（仅 Debug 版存在；真实激活码优先）");
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception ex)
            {
                try { LogHelper.Info("[License] 开发兜底异常: " + ex.Message); } catch (Exception) { }
            }
        }
#endif
    }
}
