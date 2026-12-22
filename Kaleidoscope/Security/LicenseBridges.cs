using System;

namespace Kaleidoscope.Security
{
    /// <summary>
    /// 宿主桥接保留层（授权核已 native 化，本类不再参与门禁判定，也不再有 mock 放行开关）。
    ///
    /// 旧版这里有一个公开静态委托 IsMockLicensedProvider —— 任何进程内代码注入返回 true 即可
    /// 让旧门禁短路放行，属于公开可利用面。新架构中门禁全部在 KxSecurityNative.dll 内判定，
    /// mock 开关已彻底移除。
    ///
    /// 保留 SQLite 水位回调签名仅用于源码级兼容（其他宿主可继续读取自己的 SQLite 水位作为
    /// 附加审计数据）；RFIDPostPro 未接入该存储，native 核水位 = ini + 注册表 + exe 时间下限。
    /// </summary>
    public static class LicenseBridges
    {
        /// <summary>SQLite 水位读委托（未注入/抛异常 = null = 该存储缺位）。</summary>
        public static Func<string, string> SqliteWaterMarkGet;

        /// <summary>SQLite 水位写委托（未注入 = 静默跳过）。</summary>
        public static Action<string, string> SqliteWaterMarkSet;

        public static string GetWaterMark(string key)
        {
            try
            {
                Func<string, string> p = SqliteWaterMarkGet;
                return p != null ? p(key) : null;
            }
            catch (Exception) { return null; }
        }

        public static void SetWaterMark(string key, string value)
        {
            try
            {
                Action<string, string> p = SqliteWaterMarkSet;
                if (p != null) p(key, value);
            }
            catch (Exception) { }
        }
    }
}
