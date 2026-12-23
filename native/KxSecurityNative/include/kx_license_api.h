/*
 * KxSecurityNative —— 通用授权核（纯 native C++ x64 DLL，多产品共用）
 * ============================================================================
 * 职责（与托管薄封装 Kaleidoscope.Security.LicenseGate 一一对应）：
 *   1. 设备指纹（MachineGuid + 主板/磁盘/CPU 序列号 → SHA256 前 4 字节）
 *   2. ECDSA P-256 验签（CNG BCrypt）、Crockford Base32、payload 解析、设备码
 *   3. 授权状态机（五态）+ 防回拨水位（ini + HKCU 注册表 + 内嵌构建下限 + exe mtime）
 *   4. 激活（TryActivate）与清除激活记录
 *   5. 多点特性校验（KxLicCheckFeature：按 feature 返回 HMAC 令牌）
 *   6. Release 发布态自校验（integrity.dat 清单签名/文件哈希）+ 反调试（软失败）
 *
 * 设计红线：
 *   - 纯 native，无 .NET 元数据、无 PDB、/MT 静态 CRT；
 *   - 导出用 .def 序号（NONAME），不暴露语义名；
 *   - 托管侧只保留薄封装，不再保留验签/状态机/指纹的托管实现；
 *   - 自校验与反调试只在 KX_RELEASE_GUARD 编译宏下启用（开发构建不拦调试器）。
 *
 * 所有返回 int 的导出：0 = 成功（KXLIC_OK），负数 = KXLIC_ERR_*；
 * 带出字符串的缓冲均为调用方分配，不足时截断并保证 NUL 结尾。
 */
#pragma once
#include <stdint.h>

#ifdef __cplusplus
extern "C" {
#endif

#define KXLIC_OK                 0
#define KXLIC_ERR_INVALID_ARG   -1
#define KXLIC_ERR_NOT_ACTIVATED -2
#define KXLIC_ERR_INVALID_CODE  -3
#define KXLIC_ERR_FP_MISMATCH   -4
#define KXLIC_ERR_EXPIRED       -5
#define KXLIC_ERR_INTEGRITY     -6
#define KXLIC_ERR_INTERNAL      -7

/* 初始化/重配置：路径传 NULL/空串用默认（exe\MainSetting\LicenseState.ini / Software\HuaJiVision\License）。
 * builtOn 传 NULL/空串用默认 "2026-11-04 00:00"。可在运行期重复调用（切换状态文件/产品 ID）。*/
int __stdcall KxLicInit(const wchar_t* stateIniPath, const wchar_t* regRoot,
                        unsigned short productId, const wchar_t* builtOn);

/* 重算授权状态（启动 / 每小时 / 激活后由宿主调用） */
int __stdcall KxLicRefresh(void);

/* 读当前状态：state 0..4 同托管 LicenseState；trialDaysLeft = max(0, 到期日-今日) */
int __stdcall KxLicGetState(int* state, int* trialDaysLeft, wchar_t* reason, int reasonCap);

/* 当前试用到期日 "yyyy-MM-dd"（非 Trial 时输出空串）；返回 0 成功 */
int __stdcall KxLicGetTrialExpiry(wchar_t* yyyyMmDd, int cap);

/* 指纹（8 位大写 hex）；失败返回非 0 且 err 带原因 */
int __stdcall KxLicGetFingerprint(char* fp8Hex, int cap, wchar_t* err, int errCap);

/* CPU 序列号（展示用）；失败/空返回非 0 */
int __stdcall KxLicGetCpuSerial(wchar_t* out, int cap);

/* 当前 era 挑战值（8 位大写 hex） */
int __stdcall KxLicNewChallenge(char* ch8Hex, int cap);

/* 按产品拼设备码：PREFIX-FP8-CH8-CHECK4（大写） */
int __stdcall KxLicBuildDeviceCodeFor(unsigned short productId, const char* fp8Hex,
                                     const char* challenge8Hex, char* out, int cap);
int __stdcall KxLicGetDeviceCodePrefix(unsigned short productId, char* out, int cap);
int __stdcall KxLicGetProductName(unsigned short productId, wchar_t* out, int cap);

/* 尝试激活：成功返回 0；失败非 0 且 err 为面向用户的中文原因（与旧托管版逐字一致） */
int __stdcall KxLicTryActivate(const char* code, const char* challenge, wchar_t* err, int errCap);
int __stdcall KxLicClearActivation(void);

/* 轻量放行判定：1=可用，0=不可用（授权态/到期/完整性/调试器综合） */
int __stdcall KxLicIsAllowed(void);

/* 多点校验入口：0 = 放行并写出 16 字节令牌 token（tokenCap>=16）；否则负值错误码。
 * 与 KxLicIsAllowed 的区别：失败时按软失败策略随机延迟（限频）并返回 KXLIC_ERR_INTEGRITY。*/
int __stdcall KxLicCheckFeature(int featureId, uint64_t nonce, unsigned char* outToken, int tokenCap);

/* 综合自检：0 正常；KXLIC_ERR_INTEGRITY = 清单/签名/内存篡改或检测到调试器 */
int __stdcall KxLicSelfCheck(void);

#ifdef __cplusplus
}
#endif
