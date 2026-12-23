using System;
using System.IO;
using System.Text;

namespace IntegritySigner
{
    /// <summary>
    /// 构建期工具：对完整性清单的 unsigned 文本签名。
    /// 用法：IntegritySigner &lt;unsignedFile&gt; &lt;keyFile&gt; &lt;signatureOutFile&gt;
    /// 输出：signatureOutFile = Base64(ECDSA P-256 SHA256 签名 64 字节 r||s)
    /// 退出码：0 成功；2 参数错误；3 私钥文件不存在；4 签名/读写失败。
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length != 3)
            {
                Console.Error.WriteLine("usage: IntegritySigner <unsignedFile> <keyFile> <signatureOutFile>");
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
