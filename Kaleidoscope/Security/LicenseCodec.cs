using System;

namespace Kaleidoscope.Security
{
    /// <summary>
    /// 授权码公开常量与设备码拼装（薄封装）。
    ///
    /// 【安全边界】本类不再包含 Base32 / payload / ECDSA 验签的托管实现——这些已全部下沉到
    /// KxSecurityNative.dll（纯 native）；发布包反编译只能看到常量与 P/Invoke 转发。
    /// 完整托管编解码只保留在厂商签发工具（Security\LicenseCodec.Full.cs，不参与主库编译）。
    ///
    /// 宿主侧常用：BuildDeviceCode(HostProductId, fp8, challenge)（产品 ID 见下方常量）。
    /// </summary>
    public static class LicenseCodec
    {
        /// <summary>payload 长度（字节）。</summary>
        public const int PayloadLength = 16;
        /// <summary>ECDSA P-256 签名长度（r|s 各 32 字节）。</summary>
        public const int SignatureLength = 64;

        /// <summary>产品 ID：HuaJiVision（0xFFFF，历史保留位原值）。</summary>
        public const ushort ProductHuaJiVision = 0xFFFF;
        /// <summary>产品 ID：CureLine（0x434C = ASCII 'C''L'）。</summary>
        public const ushort ProductCureLine = 0x434C;
        /// <summary>产品 ID：IrisVision（0x4952 = ASCII 'I''R'）。</summary>
        public const ushort ProductIrisVision = 0x4952;
        /// <summary>产品 ID：RFIDPostPro（0x5246 = ASCII 'R''F'）。</summary>
        public const ushort ProductRfid = 0x5246;
        /// <summary>产品 ID：AgingTestSystem（0x4154 = ASCII 'A''T'）。</summary>
        public const ushort ProductAgingTestSystem = 0x4154;

        /// <summary>设备码前缀（历史口径，勿改——改前缀会让现场旧设备码无法识别）。</summary>
        public const string DeviceCodePrefix = "HUAJI";
        public const string DeviceCodePrefixCureLine = "CURE";
        public const string DeviceCodePrefixIrisVision = "IRIS";
        public const string DeviceCodePrefixRfid = "RFID";
        public const string DeviceCodePrefixAging = "AGING";

        /// <summary>产品 ID → 设备码前缀；未知产品返回 null。</summary>
        public static string GetDeviceCodePrefix(ushort productId)
        {
            return KxNative.GetDeviceCodePrefix(productId);
        }

        /// <summary>产品 ID → 展示名；未知产品返回"未知产品"。</summary>
        public static string GetProductName(ushort productId)
        {
            string name = KxNative.GetProductName(productId);
            return name ?? "未知产品";
        }

        /// <summary>拼装设备码：PREFIX-&lt;指纹8hex&gt;-&lt;挑战8hex&gt;-&lt;校验4hex&gt;（大写）。</summary>
        public static string BuildDeviceCode(string fp8Hex, string challenge8Hex)
        {
            return BuildDeviceCode(ProductHuaJiVision, fp8Hex, challenge8Hex);
        }

        /// <summary>按产品拼装设备码；未知产品抛参数异常（与旧托管版口径一致）。</summary>
        public static string BuildDeviceCode(ushort productId, string fp8Hex, string challenge8Hex)
        {
            string code;
            int rc = KxNative.BuildDeviceCode(productId, fp8Hex ?? "", challenge8Hex ?? "", out code);
            if (rc != KxNative.Ok || string.IsNullOrEmpty(code))
                throw new ArgumentException("未知产品 ID：0x" + productId.ToString("X4"), "productId");
            return code;
        }
    }
}
