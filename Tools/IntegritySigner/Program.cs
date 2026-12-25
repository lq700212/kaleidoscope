using System;
using System.IO;
using System.Text;

namespace IntegritySigner
{
    /// <summary>
    /// 构建期工具：对完整性清单的 unsigned 文本签名。
    /// 用法：
    ///   IntegritySigner &lt;unsignedFile&gt; &lt;keyFile&gt; &lt;signatureOutFile&gt;
    ///     输出：signatureOutFile = Base64(ECDSA P-256 SHA256 签名 64 字节 r||s)
    ///   IntegritySigner keygen &lt;keyFile&gt;
    ///     生成新的独立 ECDSA P-256 密钥对（DPAPI 保护，KXLSK2 格式）并打印公钥 Base64
    ///     （公钥喂给 build-native.ps1 -IntegrityPubKeyB64 与 make-integrity.ps1 -PubKeyB64；
    ///     完整性验签密钥与激活码签发密钥分离，互不牵连）
    /// 退出码：0 成功；2 参数错误；3 私钥文件不存在；4 签名/读写失败；5 密钥生成失败。
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length == 2 && string.Equals(args[0], "keygen", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    Kaleidoscope.Security.LicenseIssuerCore.KeyFilePath = args[1];
                    string pub = Kaleidoscope.Security.LicenseIssuerCore.GenerateKeyPair();
                    Console.WriteLine(pub);
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("keygen failed: " + ex.Message);
                    return 5;
                }
            }
            if (args.Length != 3)
            {
                Console.Error.WriteLine("usage: IntegritySigner <unsignedFile> <keyFile> <signatureOutFile> | IntegritySigner keygen <keyFile>");
                return 2;
            }
            try
            {
                Kaleidoscope.Security.LicenseIssuerCore.KeyFilePath = args[1];
                if (!Kaleidoscope.Security.LicenseIssuerCore.HasPrivateKey())
                {
                    Console.Error.WriteLine("key file not found: " + args[1]);
                    return 3;
                }
                byte[] data = File.ReadAllBytes(args[0]);
                if (data.Length == 0)
                {
                    Console.Error.WriteLine("unsigned file is empty: " + args[0]);
                    return 4;
                }
                byte[] sig = Kaleidoscope.Security.LicenseIssuerCore.Sign(data);
                if (sig == null || sig.Length != 64)
                {
                    Console.Error.WriteLine("sign returned unexpected length");
                    return 4;
                }
                File.WriteAllText(args[2], Convert.ToBase64String(sig), new UTF8Encoding(false));
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("sign failed: " + ex.Message);
                return 4;
            }
        }
    }
}
