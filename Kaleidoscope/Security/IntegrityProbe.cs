using System;

namespace Kaleidoscope.Security
{
    /// <summary>
    /// 完整性自检探针（V2.11.6 新增）：给宿主在**生产关键路径**上做采样式完整性校验用。
    ///
    /// 【为什么需要它】
    ///   授权判定链上的完整性校验是"按需触发"的（启动 + 每小时刷新 + 激活时）。
    ///   攻击者若在软件运行期间替换程序集或 native dll，可能要等到下一次授权刷新才被发现。
    ///   本探针让宿主能在后台线程里按固定节流（建议 5 分钟一次）主动调一次
    ///   native 的强制全量自检（integrity.dat 验签 + 全部受保护文件哈希 +
    ///   native 自身 .text 段比对 + 反调试检测）。
    ///
    /// 【开销】native 侧实测全量自检中位约 9 毫秒（读盘 + 验签 + 代码段比对），
    ///   命中内部随机窗口时更快；5 分钟一次对任何现场机器都是可忽略的。
    ///
    /// 【失败语义】返回 false + 原因，**不抛异常**。宿主按自己的策略处置
    ///   （本工程口径：只记日志 + 置灰【系统配置】入口，**不阻断生产**，见项目门禁红线）。
    /// </summary>
    public static class IntegrityProbe
    {
        /// <summary>
        /// 强制全量完整性自检（native 序号 15）。
        /// 返回 true = 清单验签通过、全部受保护文件哈希一致、native 代码段未被改写、未检测到调试器。
        /// </summary>
        /// <param name="reason">失败原因（成功时为空串）</param>
        public static bool SelfCheck(out string reason)
        {
            reason = "";
            try
            {
                if (!KxNative.IsLoaded)
                {
                    reason = "授权组件未加载：" + (KxNative.LoadError ?? "未知原因");
                    return false;
                }
                int rc = KxNative.SelfCheck();
                if (rc == KxNative.Ok) return true;
                if (rc == KxNative.ErrIntegrity)
                {
                    reason = "完整性校验未通过（清单/签名/代码段不一致，或检测到调试器）";
                    return false;
                }
                reason = "完整性自检返回错误码 " + rc;
                return false;
            }
            catch (Exception ex)
            {
                reason = "完整性自检异常：" + ex.Message;
                return false;
            }
        }
    }
}
