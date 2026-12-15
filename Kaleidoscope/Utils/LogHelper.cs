using System;
using System.IO;
using System.Text;

namespace Kaleidoscope.Utils
{
    /// <summary>
    /// 极简日志（从 CommandCenter/Utils/LogHelper.cs 抽取）。
    ///
    /// 【用途】通讯库各服务（PLC/相机/扫码枪/图片存储）的统一日志出口。
    /// 默认写程序目录 Logs\运行日志_yyyyMMdd.txt，按天一个文件；
    /// 多线程（PLC 轮询/图像监听线程）写文件不打架（静态方法 + lock）。
    ///
    /// 【可替换出口（库通用性增强）】宿主应用可把日志接到自己的日志系统：
    ///   LogHelper.LogAction = (level, message) => MyLogger.Write(level, message);
    /// 设置后文件落盘自动跳过（避免重复），不设置时维持默认文件日志。
    ///
    /// 【写入策略 = 每次"打开-追写-关闭"，写完立刻释放文件句柄（V3.0.4 定稿，推翻 V2.18.2 的常驻流）】
    /// 旧实现用常驻 StreamWriter（AutoFlush），好处是省掉每条日志的 Open/Close。
    /// 但它会**一直持有写句柄**，而 Windows 的文件共享是双向判定的：
    /// 读方（记事本 / `File.ReadAllLines` / PowerShell `Get-Content`）通常只声明
    /// `FileShare.Read`，不允许"别人正在写"——于是只要本进程开着，日志就**根本打不开**
    /// （实测：软件运行期间 `[IO.File]::ReadAllBytes(日志)` 直接 IOException，
    /// 哪怕是刚从 0 字节新建的空文件）。放开写方共享（`FileShare.ReadWrite|Delete`）也救不了，
    /// 冲突在"读方不允许写方"那一侧，与写方共享无关。
    /// 现场排障的第一诉求是"软件开着也能直接打开日志看"，而本工程日志量只有每分钟几行到几十行，
    /// 每条多一次 Open/Close 的开销（微秒级）完全可以忽略，故定案：**每条写完就关**。
    ///
    /// 【文件编码 = UTF-8 with BOM（V3.0.4 定稿）】新建文件时写入 BOM，记事本 / Windows
    /// PowerShell 5.1（`Get-Content` 默认按 ANSI 解） / VS Code 都会据此**自动识别为 UTF-8**；
    /// 此前写的是"UTF-8 无 BOM"，文件本身没错，但用记事本或 PowerShell 直接打开会被当成
    /// GBK/ANSI 解释 → 中文全乱码（现场反馈"日志读起来乱码"的真正原因，不在写入端）。
    /// 追加到当天已存在的旧文件时不写 BOM（StreamWriter 只在流位置为 0 时写 preamble，
    /// FileMode.Append 打开非空文件位置在末尾），不会在文件中间插 BOM。
    /// </summary>
    public static class LogHelper
    {
        private static readonly object _lock = new object();

        /// <summary>日志文件编码：UTF-8 with BOM（实例共享，避免每条日志都 new 一个）</summary>
        private static readonly UTF8Encoding LogEncoding = new UTF8Encoding(true);

        /// <summary>默认日志目录：程序运行目录下的 Logs 子目录</summary>
        private static string Dir => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Logs");

        /// <summary>
        /// 可选的自定义日志出口（null = 用默认文件日志）。
        /// 宿主设置后，Info/Warn/Error 不再写文件，全数交给该委托。
        /// 注意：委托内不要抛异常，这里不拦截（与文件日志"失败静默"行为一致由调用方保证）。
        /// </summary>
        public static Action<string, string> LogAction { get; set; }

        /// <summary>写入一条信息日志</summary>
        public static void Info(string message) => Write("INFO", message);

        /// <summary>写入一条警告日志</summary>
        public static void Warn(string message) => Write("WARN", message);

        /// <summary>写入一条错误日志</summary>
        public static void Error(string message) => Write("ERROR", message);

        /// <summary>写入一条错误日志并附带异常堆栈</summary>
        public static void Error(string message, Exception ex) =>
            Write("ERROR", message + "\r\n" + (ex?.ToString() ?? ""));

        private static void Write(string level, string message)
        {
            // 宿主已接管日志：直接把 level+message 交给自定义出口，不再落盘
            var custom = LogAction;
            if (custom != null)
            {
                try { custom(level, message); }
                catch { /* 自定义出口异常不让它影响业务 */ }
                return;
            }

            // 默认：写文件。每次"打开-追写-关闭"，写完立即释放句柄（原因见类头"写入策略"）
            try
            {
                lock (_lock)
                {
                    Directory.CreateDirectory(Dir);
                    string path = Path.Combine(Dir, $"运行日志_{DateTime.Now:yyyyMMdd}.log");
                    // FileMode.Append + StreamWriter + 带 BOM 编码：
                    //   · 新文件位置 0 → 自动写入 BOM，任何工具打开都认 UTF-8；
                    //   · 已存在文件位置在末尾 → 不重复插 BOM，只追加一行。
                    // FileShare.ReadWrite | Delete：允许他人进程在本流短暂打开期间读/删，
                    //   不给外部看日志添堵（真正的"随时可读"靠写完即关）。
                    using (var fs = new FileStream(path, FileMode.Append, FileAccess.Write,
                                                   FileShare.ReadWrite | FileShare.Delete))
                    using (var writer = new StreamWriter(fs, LogEncoding))
                    {
                        writer.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{level}] {message}");
                    }   // writer 先 Flush 再释放，随后关闭 fs：异常/断电最多丢本条，绝不残留锁住的句柄
                }
            }
            catch
            {
                // 日志本身失败不允许影响业务，静默丢弃
            }
        }
    }
}
