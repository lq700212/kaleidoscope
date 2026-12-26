using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Kaleidoscope.Security
{
    /// <summary>
    /// 托管侧独立完整性校验（P0 加固）：授权判定不再只信 KxSecurityNative.dll 自己的 Guard，
    /// 由托管层用内置完整性公钥独立验证 integrity.dat 的 ECDSA P-256 签名 + SHA-256 文件清单。
    /// 因此替换/伪造 native、内存 patch Guard、删除或改写清单，都会在托管层被拦下。
    ///
    /// 【两级校验】
    ///   - VerifyFull：验签 + 全部清单文件哈希 + 入口 exe FileVersion 与 VERSION 比对。
    ///     用于 Refresh()（启动 / 激活后 / 每小时巡检）；成功后缓存 15~60 秒随机窗口。
    ///   - VerifyFast：验签 + VERSION + 仅校验 native 自身哈希。
    ///     用于 CheckFeature / IsProductionAllowed 高频路径；成功后缓存 1 秒。
    ///
    /// 【无清单语义】
    ///   Debug 构建（开发机 / 单元测试 / 截图工具）没有 integrity.dat 时跳过，保持开发便利；
    ///   Release 构建（发布链产物）必须存在且通过，缺清单一律判失败。
    ///   有清单时 Debug 也会校验（本地可验证清单逻辑）。
    ///
    /// 【性能】Full 约读 5MB 清单文件做 SHA-256（低频调用，几十毫秒）；
    ///   Fast 只读 1KB 清单 + 326KB native（1 秒至多一次，毫秒级）。
    /// </summary>
    internal static class IntegrityGuard
    {
        // 注意：用 static readonly（不要用 const）——const 字符串会进元数据 Constant 表，
        // Obfuscar HideStrings 只处理方法体 ldstr，不处理 Constant 表，会导致明文扫描命中。
        #if KX_INTEGRITY_CONFIG_GENERATED
        // 完整性清单首行 header（构建期注入：宿主 csproj 传 KxIntegrityHeader → 库 csproj 生成
        // KxIntegrityConfig.cs → 本程序集编译进去）。
        // 【为什么可覆盖】不同项目用不同 header，避免"一个项目的清单被另一个项目当成自己的"，
        // 也避免排障时看到别的项目的项目名而误判。未注入时走 #else 回落值，其它宿主零行为变化。
        // 【为什么用生成文件而不是 DefineConstants】csc 不接受带引号的 /define 值
        // （MSB3052：编译器参数无效会被忽略），Base64 公钥与 header 都是字符串常量，
        // 只能走"构建期生成 C# 源文件"这条路。
        private static readonly string Header = KxIntegrityConfig.Header;
#else
        private static readonly string Header = "RFIDPOSTPRO-INTEGRITY-V1";
#endif
        // 完整性验签公钥（与 native KX_INTEGRITY_PUBKEY_B64 / tools\IntegrityKey\integrity-pubkey.txt 同值）。
        // 公钥不是秘密，放托管侧用于独立验签。
        #if KX_INTEGRITY_CONFIG_GENERATED
        // 完整性验签公钥（构建期注入：宿主 csproj 传 KxIntegrityPubKeyB64 → 库 csproj 生成
        // KxIntegrityConfig.cs → 本程序集编译进去）。
        // 【为什么可覆盖】完整性签名私钥**按项目分离**——各项目用自己的私钥签自己的 integrity.dat，
        // 私钥泄露只影响本项目，不会连带击穿共用同一把私钥的其它项目。
        // 未注入时走 #else 回落值，其它宿主零行为变化。
        private static readonly string PubKeyB64 = KxIntegrityConfig.PubKeyB64;
#else
        private static readonly string PubKeyB64 =
            "RUNTMSAAAADkauFdAVMOf9fNHpIuYgZuVvcffBGRDw0Jd5GOniEABaJ/MLesN3Hp1lGenoahNHDIIS4EWtUoIWzZ9cnlld4V";
#endif

        private static readonly string NativeDllName = "KxSecurityNative" + ".dll";
        private static readonly string IntegrityFileName = "integrity" + ".dat";

        private static readonly object Sync = new object();
        private static DateTime s_fastOkUntil = DateTime.MinValue;
        private static DateTime s_fullOkUntil = DateTime.MinValue;
        private static long s_fullWindowSeconds = 30;

        /// <summary>全量校验（验签 + 全部清单文件 + 版本）。失败时 error 带原因（给日志/界面提示用）。</summary>
        internal static bool VerifyFull(out string error)
        {
            lock (Sync)
            {
                if (DateTime.UtcNow < s_fullOkUntil)
                {
                    error = null;
                    return true;
                }
                bool ok = VerifyCore(true, out error);
                if (ok)
                {
                    if (s_fullWindowSeconds < 15 || s_fullWindowSeconds > 60) s_fullWindowSeconds = 15;
                    s_fullOkUntil = DateTime.UtcNow.AddSeconds(s_fullWindowSeconds);
                    // 下次成功缓存窗口随机 15~60 秒（与 native 同款思路，避免固定节拍）
                    byte[] rnd = new byte[4];
                    try { using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(rnd); }
                    catch (Exception) { rnd[0] = (byte)DateTime.UtcNow.Millisecond; }
                    s_fullWindowSeconds = 15 + (long)(BitConverter.ToUInt32(rnd, 0) % 46U);
                    s_fastOkUntil = DateTime.UtcNow.AddSeconds(1);
                }
                else
                {
                    s_fullOkUntil = DateTime.MinValue;
                    s_fastOkUntil = DateTime.MinValue;
                }
                return ok;
            }
        }

        /// <summary>轻量校验（验签 + 版本 + native 哈希），供 CheckFeature / IsProductionAllowed 高频路径调用。</summary>
        internal static bool VerifyFast(out string error)
        {
            lock (Sync)
            {
                if (DateTime.UtcNow < s_fastOkUntil) { error = null; return true; }
                bool ok = VerifyCore(false, out error);
                if (ok) s_fastOkUntil = DateTime.UtcNow.AddSeconds(1);
                else
                {
                    s_fastOkUntil = DateTime.MinValue;
                    s_fullOkUntil = DateTime.MinValue;
                }
                return ok;
            }
        }

        private static bool VerifyCore(bool fullFiles, out string error)
        {
            error = null;
            string baseDir = AppDomain.CurrentDomain.BaseDirectory ?? "";
            string manifestPath = Path.Combine(baseDir, IntegrityFileName);
            if (!File.Exists(manifestPath))
            {
#if DEBUG
                return true;
#else
                error = "缺少完整性清单 integrity.dat";
                return false;
#endif
            }

            byte[] bytes;
            try { bytes = File.ReadAllBytes(manifestPath); }
            catch (Exception) { error = "完整性清单读取失败"; return false; }
            if (bytes.Length < 32) { error = "完整性清单格式异常"; return false; }

            // 清单全为 ASCII，UTF-8 解码后字符下标与字节下标一一对应（与 native 字节扫描口径一致）
            string content;
            try { content = Encoding.UTF8.GetString(bytes); }
            catch (Exception) { error = "完整性清单编码异常"; return false; }

            int sigPos = content.LastIndexOf("\nSIG ", StringComparison.Ordinal);
            int unsignedEnd;
            int b64Start;
            if (sigPos >= 0)
            {
                unsignedEnd = sigPos + 1;
                b64Start = sigPos + 5;
            }
            else if (content.StartsWith("SIG ", StringComparison.Ordinal))
            {
                unsignedEnd = 0;
                b64Start = 4;
            }
            else
            {
                error = "完整性清单缺少签名";
                return false;
            }

            string b64 = content.Substring(b64Start).Trim();
            byte[] sig;
            try { sig = Convert.FromBase64String(b64); }
            catch (Exception) { error = "完整性清单签名格式异常"; return false; }
            if (sig.Length != 64) { error = "完整性清单签名长度异常"; return false; }

            try
            {
                // 注意：unsignedEnd 是 content 的字符索引（LastIndexOf 在字符串上得到），
                // 不能当字节偏移直接 BlockCopy——清单含中文文件名（如中文 exe 名）时一个
                // 汉字占 3 个 UTF-8 字节，按字符数截字节会少截内容导致验签必失败；
                // 与签名端 / native 字节口径保持一致：按字符截 unsigned 文本再 UTF-8 编码。
                byte[] unsignedBytes = Encoding.UTF8.GetBytes(content.Substring(0, unsignedEnd));
                byte[] pubBlob = Convert.FromBase64String(PubKeyB64);
                using (CngKey key = CngKey.Import(pubBlob, CngKeyBlobFormat.EccPublicBlob))
                using (ECDsaCng verifier = new ECDsaCng(key))
                {
                    verifier.HashAlgorithm = CngAlgorithm.Sha256;
                    if (!verifier.VerifyData(unsignedBytes, sig))
                    {
                        error = "完整性清单签名校验失败";
                        return false;
                    }
                }
            }
            catch (Exception)
            {
                error = "完整性清单验签异常";
                return false;
            }

            string exeName = "";
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                if (!string.IsNullOrEmpty(exePath)) exeName = Path.GetFileName(exePath);
            }
            catch (Exception) { }

            bool first = true;
            bool exeProtected = false;
            bool hasVersion = false;
            string versionLine = null;
            bool nativeChecked = false;
            int entries = 0;
            int lineStart = 0;
            while (lineStart < unsignedEnd)
            {
                int lineEnd = content.IndexOf('\n', lineStart);
                if (lineEnd < 0 || lineEnd > unsignedEnd) lineEnd = unsignedEnd;
                string line = content.Substring(lineStart, lineEnd - lineStart).TrimEnd('\r', ' ');
                lineStart = lineEnd + 1;
                if (first)
                {
                    first = false;
                    if (line != Header)
                    {
                        error = "完整性清单头不匹配";
                        return false;
                    }
                    continue;
                }
                if (line.Length == 0) continue;
                if (line.StartsWith("VERSION ", StringComparison.Ordinal))
                {
                    hasVersion = true;
                    versionLine = line.Substring(8).Trim();
                    continue;
                }
                if (line.Length < 64 + 3)
                {
                    error = "完整性清单条目格式异常";
                    return false;
                }
                string hex = line.Substring(0, 64);
                if (line[64] != ' ' || line[65] != ' ')
                {
                    error = "完整性清单条目格式异常";
                    return false;
                }
                string name = line.Substring(66);
                if (name.Length == 0 || name[0] == '\\' || name[0] == '/' || name[0] == ':')
                {
                    error = "完整性清单条目路径非法";
                    return false;
                }
                // 拒绝路径穿越（允许子目录相对路径，如 x64\SQLite.Interop.dll）
                if (name.IndexOf("..", StringComparison.Ordinal) >= 0 || name.IndexOf(':') >= 0)
                {
                    error = "完整性清单条目路径非法";
                    return false;
                }
                if (!string.IsNullOrEmpty(exeName) &&
                    string.Equals(name, exeName, StringComparison.OrdinalIgnoreCase))
                    exeProtected = true;

                bool justNative = string.Equals(name, NativeDllName, StringComparison.OrdinalIgnoreCase);
                if (fullFiles || justNative)
                {
                    string filePath = Path.Combine(baseDir, name.Replace('\\', Path.DirectorySeparatorChar));
                    string actual;
                    if (!TrySha256File(filePath, out actual))
                    {
                        error = "完整性清单文件缺失或不可读：" + name;
                        return false;
                    }
                    if (!string.Equals(actual, hex, StringComparison.OrdinalIgnoreCase))
                    {
                        error = "完整性清单文件哈希不匹配：" + name;
                        return false;
                    }
                }
                if (justNative) nativeChecked = true;
                entries++;
            }
            if (entries <= 0) { error = "完整性清单为空"; return false; }
            if (!nativeChecked) { error = "完整性清单缺少授权组件条目"; return false; }
            if (!hasVersion) { error = "完整性清单缺少版本行"; return false; }

            // VERSION 与入口 exe FileVersion 比对：仅当当前入口 exe 在清单中时执行（与 native 口径一致）
            if (exeProtected)
            {
                string curVer;
                if (!TryGetEntryFileVersion(out curVer)) { error = "无法读取入口程序版本"; return false; }
                if (!string.Equals(versionLine, curVer, StringComparison.OrdinalIgnoreCase))
                {
                    error = "完整性清单版本与程序版本不一致";
                    return false;
                }
            }
            return true;
        }

        private static bool TryGetEntryFileVersion(out string version)
        {
            version = null;
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule.FileName;
                if (string.IsNullOrEmpty(exePath)) return false;
                FileVersionInfo info = FileVersionInfo.GetVersionInfo(exePath);
                if (info.FileMajorPart == 0 && info.FileMinorPart == 0 && info.FileBuildPart == 0) return false;
                version = info.FileMajorPart.ToString(CultureInfo.InvariantCulture) + "." +
                          info.FileMinorPart.ToString(CultureInfo.InvariantCulture) + "." +
                          info.FileBuildPart.ToString(CultureInfo.InvariantCulture);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool TrySha256File(string path, out string hex)
        {
            hex = null;
            try
            {
                using (SHA256 sha = SHA256.Create())
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    byte[] h = sha.ComputeHash(fs);
                    StringBuilder sb = new StringBuilder(h.Length * 2);
                    for (int i = 0; i < h.Length; i++)
                        sb.Append(h[i].ToString("X2", CultureInfo.InvariantCulture));
                    hex = sb.ToString();
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
