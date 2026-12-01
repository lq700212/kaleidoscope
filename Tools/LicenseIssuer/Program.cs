using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Kaleidoscope.Security;

namespace LicenseIssuer
{
    /// <summary>
    /// 授权签发工具入口（厂商内部专用；不随主程序 / 现场部署包分发）。
    ///
    /// 【两种用法】
    ///   双击运行（无参数）            → 图形界面：粘贴客户端设备码 → 选永久/试用 → 生成激活码。
    ///   LicenseIssuer.exe --issue 设备码 P|T [天数]
    ///                                 → 命令行签发：stdout 打印 PRODUCT= / CODE=。
    ///   LicenseIssuer.exe --generate  → 生成 P-256 密钥对：私钥 DPAPI 保护落盘、
    ///                                 stdout 打印 PUBKEY=公钥 Base64（回填 LicenseCodec.PubKeyB64）。
    ///   LicenseIssuer.exe --status    → 打印私钥路径 / 是否存在 / 是否 DPAPI 保护。
    ///   LicenseIssuer.exe --protect   → 把旧明文私钥原地升级为 DPAPI 保护（失败不动原文件）。
    ///   LicenseIssuer.exe --export-key 路径
    ///                                 → 导出明文私钥（离线备份/迁移；导出文件务必离线保管）。
    ///   LicenseIssuer.exe --import-key 路径 [protect]
    ///                                 → 导入明文私钥（已有私钥时拒绝覆盖）。
    ///
    /// 【退出码】0=成功；2=私钥缺失 / 已存在拒绝覆盖；1=参数或其它异常。
    ///
    /// 【为什么 WinExe 还要 AttachConsole】命令行模式从 PowerShell/CMD 调用时，WinExe 默认
    /// 不连接父进程控制台，Console.WriteLine 会“看不见”。带参数启动时显式附加父控制台，
    /// 图形界面模式（双击）不附加，避免闪黑窗。
    /// </summary>
    static class Program
    {
        private const int AttachParentProcess = -1;

        // 混淆红线：P/Invoke 必须显式 EntryPoint（方法名被混淆后不致 DllNotFound/EntryPointNotFound）
        [DllImport("kernel32.dll", EntryPoint = "AttachConsole", SetLastError = true)]
        private static extern bool AttachConsole(int dwProcessId);

        [STAThread]
        static int Main(string[] args)
        {
            bool cli = args != null && args.Length > 0;
            if (cli)
            {
                try { AttachConsole(AttachParentProcess); } catch { /* 无父控制台（双击）忽略 */ }
            }
            try
            {
                if (!cli)
                {
                    // —— 图形界面模式（厂商日常签发）
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    Application.Run(new IssuerForm());
                    return 0;
                }

                string cmd = (args[0] ?? "").Trim().ToLowerInvariant();
                switch (cmd)
                {
                    // ── 生成密钥对（换钥是重决策：会让已发激活码全部失效，先确认再执行）
                    case "--generate":
                    {
                        string pub = LicenseIssuerCore.GenerateKeyPair();
                        Console.WriteLine("PUBKEY=" + pub);
                        Console.WriteLine("KEYFILE=" + LicenseIssuerCore.KeyFilePath + "（DPAPI 保护）");
                        Console.WriteLine("下一步：把 PUBKEY 回填 LicenseCodec.PubKeyB64 并重编所有使用方。");
                        return 0;
                    }

                    // ── 命令行签发（脚本化 / 回归探针端到端链路）
                    case "--issue":
                    {
                        // 参数：--issue <设备码> <P|T> [天数]
                        if (args.Length < 3 || args.Length > 4)
                        {
                            Console.Error.WriteLine("用法：--issue <设备码> <P|T> [试用天数]");
                            return 1;
                        }
                        if (!LicenseIssuerCore.HasPrivateKey())
                        {
                            Console.Error.WriteLine("私钥缺失：" + LicenseIssuerCore.KeyFilePath);
                            return 2;
                        }
                        bool permanent = string.Equals(args[2], "P", StringComparison.OrdinalIgnoreCase);
                        int days = 0;
                        if (!permanent)
                        {
                            if (args.Length < 4 || !int.TryParse(args[3], out days) || days < 1 || days > 255)
                            {
                                Console.Error.WriteLine("试用模式必须给天数（1~255）");
                                return 1;
                            }
                        }
                        ushort pid; string fp, ch;
                        string code = LicenseIssuerCore.IssueActivationCode(args[1], permanent, days, null, out pid, out fp, out ch);
                        Console.WriteLine("PRODUCT=" + LicenseCodec.GetProductName(pid) + " (0x" + pid.ToString("X4") + ")");
                        Console.WriteLine("FINGERPRINT=" + fp);
                        Console.WriteLine("CHALLENGE=" + ch);
                        Console.WriteLine("CODE=" + code);
                        return 0;
                    }

                    // ── 私钥状态（排障：是路径不对、文件缺失，还是还没保护）
                    case "--status":
                    {
                        Console.WriteLine("KEYFILE=" + LicenseIssuerCore.KeyFilePath);
                        Console.WriteLine("EXISTS=" + LicenseIssuerCore.HasPrivateKey());
                        Console.WriteLine("PROTECTED=" + LicenseIssuerCore.IsProtectedKeyFile());
                        return 0;
                    }

                    // ── 明文 → DPAPI 保护（幂等；失败保留原文件）
                    case "--protect":
                    {
                        if (!LicenseIssuerCore.HasPrivateKey())
                        {
                            Console.Error.WriteLine("私钥缺失：" + LicenseIssuerCore.KeyFilePath);
                            return 2;
                        }
                        bool ok = LicenseIssuerCore.ProtectKeyFile();
                        Console.WriteLine(ok
                            ? "OK：私钥已升级为 DPAPI(CurrentUser) 保护"
                            : "失败：文件不是明文格式或写入失败（原文件未改动）");
                        return ok ? 0 : 1;
                    }

                    // ── 导出明文（备份/迁移；显式操作）
                    case "--export-key":
                    {
                        if (args.Length != 2)
                        {
                            Console.Error.WriteLine("用法：--export-key <输出路径>");
                            return 1;
                        }
                        bool ok = LicenseIssuerCore.ExportPlainKey(args[1]);
                        Console.WriteLine(ok ? "OK：已导出明文私钥到 " + args[1] : "失败：私钥缺失/解密失败/写盘失败");
                        return ok ? 0 : 1;
                    }

                    // ── 导入明文（已有私钥拒绝覆盖）
                    case "--import-key":
                    {
                        if (args.Length < 2 || args.Length > 3)
                        {
                            Console.Error.WriteLine("用法：--import-key <明文路径> [protect]");
                            return 1;
                        }
                        bool protect = args.Length == 3
                            && string.Equals(args[2], "protect", StringComparison.OrdinalIgnoreCase);
                        if (LicenseIssuerCore.HasPrivateKey())
                        {
                            Console.Error.WriteLine("私钥已存在，拒绝覆盖：" + LicenseIssuerCore.KeyFilePath);
                            return 2;
                        }
                        LicenseIssuerCore.ImportPlainKey(args[1], protect);
                        Console.WriteLine("OK：已导入到 " + LicenseIssuerCore.KeyFilePath + (protect ? "（DPAPI 保护）" : "（明文）"));
                        return 0;
                    }

                    default:
                        Console.WriteLine("未知参数。支持：");
                        Console.WriteLine("  --issue <设备码> <P|T> [天数]   签发激活码");
                        Console.WriteLine("  --generate                        生成密钥对（输出公钥）");
                        Console.WriteLine("  --status                          查看私钥状态");
                        Console.WriteLine("  --protect                         明文私钥升级为 DPAPI 保护");
                        Console.WriteLine("  --export-key <路径>               导出明文私钥（离线备份）");
                        Console.WriteLine("  --import-key <路径> [protect]     导入明文私钥");
                        Console.WriteLine("  无参数                            图形界面");
                        return 1;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("LicenseIssuer 异常：" + ex.Message);
                return 1;
            }
        }
    }
}
