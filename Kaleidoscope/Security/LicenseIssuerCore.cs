using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Kaleidoscope.Security
{
    /// <summary>
    /// 软件授权【签发核心】（厂商内部工具用；主程序侧只做公钥验签，永不引用本类的私钥路径）。
    ///
    /// 【为什么放进库】
    ///   签发 = 设备码解析 → payload 组装（布局在 LicenseCodec）→ ECDsa 签名 → Base32 编码。
    ///   其中 payload 布局与验签端必须逐字节一致，过去每个产品各抄一份 SignCore，改布局就会漂移
    ///   （HJVision 的 Tools\LicenseIssuer\SignCore.cs 就是独立副本）。下沉到库后：
    ///   ① 布局/编码/签名只有一份实现，多产品共用；② 新项目接入只需在 LicenseCodec 加产品 ID；
    ///   ③ 签发工具退化成薄壳（GUI/CLI），不再重复写密码学代码。
    ///
    /// 【信任根与保护（务必读完再用）】
    ///   · 私钥文件（默认 exe 同目录 LicenseSignKey.dat）= 全部激活码的信任根；
    ///     丢失 = 以后无法再续签（已发出的激活码仍然有效），务必多处离线备份。
    ///   · 文件【禁止入库 / 禁止随主程序或现场部署包分发】——库 .gitignore 已忽略该文件名。
    ///   · 默认落盘格式 = KXLSK2: + Base64(DPAPI(CurrentUser, CNG EccPrivateBlob))：
    ///     文件被拷到别的 Windows 用户 / 别的机器【解不开】（DPAPI 绑当前用户），
    ///     解决"私钥文件被现场顺手拷走就能无限签码"的最大现实风险。
    ///   · 兼容旧明文格式（裸 Base64，HJVision 时代签发工具产物）：可读；ProtectKeyFile()
    ///     可一键升级为 DPAPI 保护。升级采用"临时文件→回读验证→原子替换"，失败绝不动原文件。
    ///   · 备份/迁移用 ExportPlainKey / ImportPlainKey（显式操作，导出文件由使用者离线保管）。
    ///
    /// 【防破解边界（诚实声明，别过度承诺）】
    ///   · 主程序只有公钥：没有私钥在数学上无法伪造激活码——这是本体系的核心保证。
    ///   · 签发工具不随主程序分发；工具内不内置私钥；私钥文件 DPAPI 绑定当前 Windows 用户。
    ///   · 本类不做反调试 / 反注入（易绕过、误伤售后、无可证收益）；私钥所在机器一旦沦陷，
    ///     任何本地保护都只能提高成本、不能绝对阻止——真正的防线是"私钥只存在厂商受控机器"。
    ///   · 主程序侧防"重打包绕过验签"依赖宿主工程发布链（代码混淆 + 字符串加密），不在本类职责内。
    ///
    /// 【线程】静态类、无共享可变状态（仅 KeyFilePath 配置串）；签发是纯 CPU 操作，可在任意线程调。
    /// </summary>
    public static class LicenseIssuerCore
    {
        /// <summary>DPAPI 保护格式前缀（见到它按"受保护文件"解密；否则按旧明文 Base64 兼容读）。</summary>
        public const string ProtectedKeyPrefix = "KXLSK2:";

        private static string _keyFilePath;

        /// <summary>
        /// 私钥文件路径（默认 = 入口程序集目录 \ LicenseSignKey.dat）。
        /// 【为什么默认取入口程序集】签发工具是 WinExe，exe 同目录即"工具自己的目录"，
        /// 不依赖当前工作目录（双击 / 命令行 / 计划任务启动时工作目录可能不同）。
        /// 【覆盖点】自动化测试必须显式指到临时目录，严禁指向真实私钥（防误删/误改信任根）；
        /// 多产品共机部署时也可各自指到隔离目录。
        /// </summary>
        public static string KeyFilePath
        {
            get
            {
                if (!string.IsNullOrEmpty(_keyFilePath)) return _keyFilePath;
                try
                {
                    System.Reflection.Assembly entry = System.Reflection.Assembly.GetEntryAssembly();
                    string dir = entry == null ? null : Path.GetDirectoryName(entry.Location);
                    if (string.IsNullOrEmpty(dir)) dir = AppDomain.CurrentDomain.BaseDirectory;
                    return Path.Combine(dir ?? "", "LicenseSignKey.dat");
                }
                catch (Exception)
                {
                    return Path.Combine(AppDomain.CurrentDomain.BaseDirectory ?? "", "LicenseSignKey.dat");
                }
            }
            set { _keyFilePath = value; }
        }

        /// <summary>私钥文件是否存在（存在=可签发）。只判文件存在，不验证是否可解密。</summary>
        public static bool HasPrivateKey()
        {
            try { return File.Exists(KeyFilePath); }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 当前私钥文件是否为 DPAPI 保护格式。
        /// 返回 false = 旧明文格式或文件缺失；UI 可据此提示"建议执行保护"（见 ProtectKeyFile）。
        /// </summary>
        public static bool IsProtectedKeyFile()
        {
            try
            {
                if (!File.Exists(KeyFilePath)) return false;
                string text = File.ReadAllText(KeyFilePath, Encoding.UTF8).Trim();
                return text.StartsWith(ProtectedKeyPrefix, StringComparison.Ordinal);
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 生成 P-256 密钥对：私钥【DPAPI 保护】落盘 KeyFilePath，返回公钥 Base64
        /// （把该串回填 LicenseCodec.PubKeyB64 后重编所有使用方，换钥才需要重编）。
        /// 【拒绝覆盖】已有私钥时抛异常——换钥是重决策（会让已发激活码全部失效），
        /// 必须先手工删除旧文件并确认影响。
        /// </summary>
        public static string GenerateKeyPair()
        {
            if (HasPrivateKey())
                throw new InvalidOperationException(
                    "私钥文件已存在（" + KeyFilePath + "），换密钥对须先手工删除旧文件并确认已发激活码作废影响。");

            // CNG 临时密钥：默认 Software KSP + null 名 + 显式 AllowPlaintextExport。
            // 不设导出策略时 Export 会报"不支持请求的操作"（HJVision 探针实锤）。
            var cp = new CngKeyCreationParameters
            {
                ExportPolicy = CngExportPolicies.AllowExport | CngExportPolicies.AllowPlaintextExport,
            };
            using (CngKey k = CngKey.Create(CngAlgorithm.ECDsaP256, null, cp))
            {
                byte[] privBlob = k.Export(CngKeyBlobFormat.EccPrivateBlob);
                byte[] pubBlob = k.Export(CngKeyBlobFormat.EccPublicBlob);
                WriteProtectedKey(privBlob);
                return Convert.ToBase64String(pubBlob);
            }
        }

        /// <summary>
        /// 用私钥对 payload 签名（返回 64 字节 ECDsa P-256 r|s）。
        /// 私钥缺失 / 解密失败 / 文件损坏一律抛异常（签发失败必须让调用方看见，不能静默出空码）。
        /// </summary>
        public static byte[] Sign(byte[] payload)
        {
            if (payload == null || payload.Length == 0)
                throw new ArgumentException("payload 不能为空", "payload");
            byte[] privBlob = ReadPrivateKeyBlob();
            using (CngKey k = CngKey.Import(privBlob, CngKeyBlobFormat.EccPrivateBlob))
            using (ECDsaCng signer = new ECDsaCng(k))
            {
                signer.HashAlgorithm = CngAlgorithm.Sha256;
                return signer.SignData(payload);
            }
        }

        /// <summary>
        /// 高层签发：设备码 + 授权类型 → 激活码字符串（失败抛异常，调用方展示原因）。
        /// <para>permanent=true：永久码（payload 天数固定 0，忽略 trialDays）。</para>
        /// <para>permanent=false：试用码，trialDays 必须在 1~255（到期=签发日+天数，当天 24 点前可用）。</para>
        /// <para>startDate 为空 = 今天；显式传入仅用于回归测试/补签历史日期。</para>
        /// <para>out 参数带回设备码里的产品/指纹/挑战，供 UI 展示与二次核对。</para>
        /// </summary>
        public static string IssueActivationCode(string deviceCode, bool permanent, int trialDays,
            DateTime? startDate, out ushort productId, out string fp8Hex, out string challenge8Hex)
        {
            if (!LicenseCodec.TryParseDeviceCode(deviceCode, out productId, out fp8Hex, out challenge8Hex))
                throw new ArgumentException(
                    "设备码格式不正确（应为 HUAJI- / CURE- / IRIS- / RFID- / AGING- 前缀的完整设备码，含 8-8-4 三段 hex）", "deviceCode");
            if (LicenseCodec.GetDeviceCodePrefix(productId) == null)
                throw new ArgumentException("未知产品 ID：0x" + productId.ToString("X4"), "deviceCode");

            byte type = permanent ? LicenseCodec.TypePermanent : LicenseCodec.TypeTrial;
            byte days = 0;
            if (!permanent)
            {
                if (trialDays < 1 || trialDays > 255)
                    throw new ArgumentOutOfRangeException("trialDays", "试用天数必须在 1~255 之间");
                days = (byte)trialDays;
            }
            DateTime start = startDate.HasValue ? startDate.Value : DateTime.Now;
            byte[] payload = LicenseCodec.BuildPayload(
                productId, LicenseCodec.HexToBytes(fp8Hex), LicenseCodec.HexToBytes(challenge8Hex),
                type, days, LicenseCodec.DateToDays(start));
            byte[] sig = Sign(payload);
            return LicenseCodec.EncodeActivationCode(payload, sig);
        }

        /// <summary>简化重载：多数调用点只关心激活码串（产品/指纹/挑战可由设备码再解析）。</summary>
        public static string IssueActivationCode(string deviceCode, bool permanent, int trialDays)
        {
            ushort pid; string fp, ch;
            return IssueActivationCode(deviceCode, permanent, trialDays, null, out pid, out fp, out ch);
        }

        /// <summary>
        /// 把旧明文私钥升级为 DPAPI 保护格式（幂等：已是保护格式直接返回 true）。
        /// 【安全写法】先写临时文件 → 回读验证可解密且字节一致 → 再覆盖原文件；
        /// 任一步失败保留原文件（信任根操作必须可回退）。
        /// 返回 false = 不是明文格式 / 升级失败（原文件未动）。
        /// </summary>
        public static bool ProtectKeyFile()
        {
            try
            {
                if (!HasPrivateKey()) return false;
                if (IsProtectedKeyFile()) return true;   // 已保护，幂等
                byte[] plain = ReadPlainKeyBlob();
                if (plain == null) return false;

                string tmp = KeyFilePath + ".tmp";
                File.WriteAllText(tmp, ProtectedKeyPrefix + Convert.ToBase64String(Protect(plain)),
                    new UTF8Encoding(false));
                // 回读验证：解不开 / 字节不一致 = DPAPI 或写盘有问题，绝不能覆盖原信任根
                string back = File.ReadAllText(tmp, Encoding.UTF8).Trim();
                byte[] verify = UnprotectFromText(back);
                if (verify == null || !BytesEqual(plain, verify))
                {
                    try { File.Delete(tmp); } catch { }
                    return false;
                }
                File.Copy(tmp, KeyFilePath, true);
                try { File.Delete(tmp); } catch { }
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 导出明文私钥到指定路径（迁移 / 离线备份用）。
        /// 【红线】导出文件是信任根明文，使用者必须离线妥善保管、用完删除；不要放进任何仓库。
        /// 返回 false = 私钥缺失 / 解密失败 / 写盘失败。
        /// </summary>
        public static bool ExportPlainKey(string path)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(path)) return false;
                byte[] blob = ReadPrivateKeyBlob();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, Convert.ToBase64String(blob), new UTF8Encoding(false));
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>
        /// 从明文私钥文件导入到 KeyFilePath（是否同时 DPAPI 保护由 protect 决定）。
        /// 【拒绝覆盖】已有私钥时抛异常（与 GenerateKeyPair 同一信任根红线）；
        /// 写入前先验证 blob 真能变成可用 ECDsa 私钥，避免把损坏文件写成信任根。
        /// </summary>
        public static void ImportPlainKey(string plainPath, bool protect)
        {
            if (HasPrivateKey())
                throw new InvalidOperationException(
                    "私钥文件已存在（" + KeyFilePath + "），导入会覆盖信任根，已拒绝。");
            if (!File.Exists(plainPath))
                throw new FileNotFoundException("明文私钥文件不存在", plainPath);
            byte[] blob = Convert.FromBase64String(File.ReadAllText(plainPath, Encoding.UTF8).Trim());
            // 可用性预检：CngKey.Import 成功 + 能建签名器，才允许落盘
            using (CngKey k = CngKey.Import(blob, CngKeyBlobFormat.EccPrivateBlob))
            using (ECDsaCng signer = new ECDsaCng(k))
            {
                signer.HashAlgorithm = CngAlgorithm.Sha256;
            }
            if (protect) WriteProtectedKey(blob);
            else File.WriteAllText(KeyFilePath, Convert.ToBase64String(blob), new UTF8Encoding(false));
        }

        // ════════════════ 私钥文件读写（唯一口） ════════════════

        /// <summary>读私钥 blob：识别保护前缀走 DPAPI，否则按旧明文 Base64 兼容。</summary>
        private static byte[] ReadPrivateKeyBlob()
        {
            if (!File.Exists(KeyFilePath))
                throw new FileNotFoundException("签发私钥不存在（" + KeyFilePath + "）", KeyFilePath);
            string text = File.ReadAllText(KeyFilePath, Encoding.UTF8).Trim();
            byte[] blob;
            if (text.StartsWith(ProtectedKeyPrefix, StringComparison.Ordinal))
            {
                blob = UnprotectFromText(text);
                if (blob == null)
                    throw new CryptographicException(
                        "私钥解密失败（DPAPI：文件不属于当前 Windows 用户/机器，或文件损坏）");
            }
            else
            {
                blob = Convert.FromBase64String(text);
            }
            // 立即做一次导入校验：blob 不合法时给出明确异常，而不是留到签名时神秘失败
            using (CngKey k = CngKey.Import(blob, CngKeyBlobFormat.EccPrivateBlob)) { }
            return blob;
        }

        /// <summary>读旧明文私钥（仅 ProtectKeyFile 用；已是保护格式/读失败返回 null）。</summary>
        private static byte[] ReadPlainKeyBlob()
        {
            try
            {
                string text = File.ReadAllText(KeyFilePath, Encoding.UTF8).Trim();
                if (text.StartsWith(ProtectedKeyPrefix, StringComparison.Ordinal)) return null;
                return Convert.FromBase64String(text);
            }
            catch (Exception) { return null; }
        }

        /// <summary>写 DPAPI 保护格式（目录不存在自动建）。</summary>
        private static void WriteProtectedKey(byte[] privBlob)
        {
            string dir = Path.GetDirectoryName(KeyFilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(KeyFilePath,
                ProtectedKeyPrefix + Convert.ToBase64String(Protect(privBlob)), new UTF8Encoding(false));
        }

        /// <summary>DPAPI 保护（CurrentUser：文件拷到别的 Windows 用户/机器解不开）。</summary>
        private static byte[] Protect(byte[] data)
        {
            return ProtectedData.Protect(data, null, DataProtectionScope.CurrentUser);
        }

        /// <summary>从 "KXLSK2:xxx" 文本解出私钥 blob（失败返回 null，不抛）。</summary>
        private static byte[] UnprotectFromText(string text)
        {
            try
            {
                string b64 = text.Substring(ProtectedKeyPrefix.Length).Trim();
                return ProtectedData.Unprotect(Convert.FromBase64String(b64), null, DataProtectionScope.CurrentUser);
            }
            catch (Exception) { return null; }
        }

        private static bool BytesEqual(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
