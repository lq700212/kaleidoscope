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

/* ============================================================================
 * 放行票据（V0.0.128 加固补强①：主判定令牌化，双向核销）
 * ---------------------------------------------------------------------------
 * 背景：KxLicIsAllowed 返回的是**裸 int**。托管侧拿到 bool 后无法判断它是
 *   native 亲口说的，还是攻击者用内存 hook / IL patch 伪造的返回值=true。
 *   现状虽有 feature 令牌（CheckFeature 产出、MES 组帧回传核销），但**主判定
 *   这条路径没有票据**——只要把 IsAllowed 的返回值改成 0，托管侧就全开。
 *
 * 方案：native 内部当且仅当"授权态可用 + 完整性通过 + 无调试器"时**签发**一张
 *   一次性票据（HMAC over nonce||state||fp8||epoch||guardFlags，密钥只在 native
 *   内存里，运行期还原、用完清零），并把 nonce 记进 native 的票据账本。
 *   托管侧必须把票据**回传 native 核销**（native 重算 HMAC 比对 + 查账本
 *   + 一次性消费）才拿得到"确实被放行"的结论。
 *
 * 为什么不用非对称签名：离线软件要自证就必须把私钥随包分发，提取成本不为零；
 *   而"托管侧持公钥验签"防不住"托管侧被整体改写"。双向核销（托管必须拿
 *   native 签发的票据回来让 native 自己验）把信任锚点留在 native 内部——
 *   攻击者要伪造放行，必须同时骗过 native 的签发与核销两处。
 *
 * 语义：
 *   KxLicIssueGrant(nonce, outToken[16])  → 0=签发成功（token 已写 outToken）
 *                                            负值=不放行（未激活/过期/完整性失败/有调试器）
 *   KxLicVerifyGrant(nonce, inToken[16])  → 0=票据有效（本次放行成立）
 *                                            负值=票据无效/已用过/不匹配
 *   同一 nonce 只能核销一次（防重放）；票据与 nonce 一一绑定，跨进程/跨 nonce 无效。
 * ============================================================================ */
int __stdcall KxLicIssueGrant(unsigned long long nonce, unsigned char* outToken, int tokenCap);
int __stdcall KxLicVerifyGrant(unsigned long long nonce, const unsigned char* inToken, int tokenLen);

/* 多点校验入口：0 = 放行并写出 16 字节令牌 token（tokenCap>=16）；否则负值错误码。
 * 与 KxLicIsAllowed 的区别：失败时按软失败策略随机延迟（限频）并返回 KXLIC_ERR_INTEGRITY。*/
int __stdcall KxLicCheckFeature(int featureId, uint64_t nonce, unsigned char* outToken, int tokenCap);

/* 综合自检：0 正常；KXLIC_ERR_INTEGRITY = 清单/签名/内存篡改或检测到调试器 */
int __stdcall KxLicSelfCheck(void);

/* ============================================================================
 * v0.0.76 协议核心下沉（P0：授权令牌真消费 + 协议算法 native 化）
 * 设计口径：
 *   - 所有函数入口先做 GuardOk（ReleaseGuard 下 = integrity.dat 自校验 + 自身代码页
 *     完整性 + 反调试）；不通过返回 KXLIC_ERR_INTEGRITY(-6)。
 *   - featureId > 0 的函数额外要求「已授权 + 消耗一次 CheckFeature 令牌」：
 *     令牌 = HMAC(kTokenKey, featureId||nonce||state||fp8||guardEpoch||guardFlags)[0..15]，
 *     同一 (featureId, nonce) 只能用一次；令牌密钥只在 native 内（编译期去明文）。
 *   - 输出缓冲均为调用方分配，UTF-8 文本（不含/含 NUL 按参数约定）。
 * ============================================================================ */

/* MES 上行模板渲染（featureId=0 只做 GuardOk；featureId=3 需上报令牌）。
 * varsBlob 布局：LE32 count + 每项 LE32 nameLen + name(UTF-8) + LE32 valLen + val(UTF-8)。
 * templateUtf8 为 NULL/空/全空白时使用默认模板 @X{carrier}&{station}:OK。*/
int __stdcall KxLicMesRender(int featureId, uint64_t nonce,
    const unsigned char* token, int tokenLen,
    const char* templateUtf8, const unsigned char* varsBlob, int varsLen,
    char* outUtf8, int outCap, int* outLen);

/* 追加行结束符：按 MesSettings.LineEnding 口径解析（真实控制字符 / HEX:xx / \r\n 转义），
 * 留空不追加、已带不重复。outUtf8 输出 UTF-8 正文。*/
int __stdcall KxLicMesAppendLineEnding(const char* lineUtf8, const char* lineEndingRaw,
    char* outUtf8, int outCap, int* outLen);

/* MES 下行应答判定：result 0=无法判定/无关,1=Rec,2=Err；hasIds=1 时 carrier/station 有效。
 * echoMode: 0=CarrierStation, 1=Sequence, 2=None（与 Domain.Configuration.EchoMode 一致）。*/
int __stdcall KxLicMesClassifyReply(const char* lineUtf8,
    const char* successKeywords, const char* failureKeywords, int echoMode,
    int hasInFlight, long long inFlightSeq,
    const char* inFlightCarrier, const char* inFlightStation,
    int* outResult, int* outHasIds,
    char* outCarrier, int carrierCap, char* outStation, int stationCap,
    char* outRaw, int rawCap, int* outRawLen);

/* 旧格式回显解析：REC@X<carrier>&<station>:OK / ERR@...；result 0=不是回显格式。*/
int __stdcall KxLicMesParseEcho(const char* lineUtf8, int* outResult, int* outHasIds,
    char* outCarrier, int carrierCap, char* outStation, int stationCap,
    char* outRaw, int rawCap, int* outRawLen);

/* 帧校验算法：algo 与 ChecksumAlgorithm 枚举一致（0=NegSum8,1=Sum8,2=Xor8,
 * 3=None,4=Crc16Modbus,5=Crc16Mcrf4xx）。返回校验字节数 1/2，负值=错误。*/
int __stdcall KxLicChecksum(int algo, const unsigned char* data, int offset, int count,
    unsigned char* outTwo);

/* 读写器帧拆解（对应 ReaderFrame.Parse）：返回 0=成功（out* 已填），1=不合法/帧头不符，
 * 负值=Guard 失败或参数错误。headerSet 为允许的帧头字节数组。*/
int __stdcall KxLicFrameParse(const unsigned char* frame, int frameLen,
    const unsigned char* headerSet, int headerSetLen, int hasHeader,
    int lengthIndex, int lengthOffset, int commandIndex, int addressIndex,
    int prefixLength, int checksumSize, int minFrameLength,
    int* outLength, int* outAddress, int* outCommand,
    unsigned char* outData, int dataCap, int* outDataLen,
    unsigned char* outChecksum, int checksumCap);

/* 读写器帧组装（对应 ReaderFrame.Build）：自动写帧头/LEN/地址/命令/数据与校验位。*/
int __stdcall KxLicFrameBuild(int address, int command,
    const unsigned char* data, int dataLen,
    int hasHeader, int header, int lengthIndex, int lengthOffset,
    int commandIndex, int addressIndex, int prefixLength, int checksumStart,
    int checksumSize, int algo, unsigned char* out, int outCap, int* outLen);

/* 盘存应答分类（对应 TagReplyParser.Classify）：outKind 0=NotInventory,1=Tag,2=End,3=Error,4=Unknown。*/
int __stdcall KxLicTagClassify(const unsigned char* data, int dataLen,
    int command, int replyXor, int leadBytes, int tailBytes, int epcFromPc, int pcByte,
    int minTagLen, int tagLenEven,
    const int* endLens, int endCnt, const int* errLens, int errCnt,
    int inventoryCmd, int fastCmd, int* outKind);

/* 盘存标签解析（对应 TagReplyParser.TryParseTag）：返回 0=成功，-1=算不出合法 EPC 长度，
 * 其他负值=Guard 失败/参数错误。outEpcHex 为紧凑大写十六进制；outRssi 为 INT_MIN 表示无 RSSI。*/
int __stdcall KxLicTagParse(const unsigned char* data, int dataLen,
    int leadBytes, int tailBytes, int epcFromPc, int pcByte,
    int antennaByte, int antennaMask, int antennaOffset,
    int rssiByte, int rssiHighBit, int rssiBase,
    int currentAntenna,
    char* outEpcHex, int epcCap,
    int* outAntenna, int* outRssi);

/* PLC 协议语义层（IrisVision 上位机：汇川 PLC / Modbus TCP 从站握手协议）。
   规则与常量只在 native 内，托管侧只保留调用点（脱壳也拿不到协议语义）。
   所有入口先过守卫（完整性 + 自身代码段 + 反调试），失败返回 KXLIC_ERR_INTEGRITY。*/

/* DataStore 索引 → PLC 协议号（索引 0..65535）。 */
int __stdcall KxLicPlcProtocolNo(int index, int* outNo);

/* 型号字符串 → 寄存器数组（每寄存器 2 个 ASCII 字符，高字节在前、尾部补 0、
   超长截断、非 ASCII 替 '?'）；outCount 回填占用寄存器数。 */
int __stdcall KxLicPlcPackModel(const char* modelUtf8, unsigned short* outRegs, int regCap, int* outCount);

/* 结果码语义：kind 0..3 → 0=复位/1=OK/2=NG/3=点位跳过；非法 kind 返回 KXLIC_ERR_INVALID_ARG。 */
int __stdcall KxLicPlcResultCode(int kind, int* outCode);

/* 握手不变量判定（只读）：channel 0=扫码/1=相机；
   verdict 0=非法、1=结果已写待复位、2=已复位可释放、3=点位跳过。 */
int __stdcall KxLicPlcHandshakeVerdict(int channel, int reqValue, int resultValue, int* outVerdict);

/* 审计封印（16 字节，同机跨进程稳定，可事后核验日志真伪）。 */
int __stdcall KxLicPlcSeal(int kind, int value, unsigned char* outSeal, int sealCap);

/* 校验审计封印：1=一致，0=不一致，负值=错误。 */
int __stdcall KxLicPlcSealVerify(int kind, int value, const unsigned char* seal, int sealLen);

#ifdef __cplusplus
}
#endif
