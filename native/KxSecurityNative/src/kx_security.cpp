// =============================================================================
// KxSecurityNative —— 通用授权核（纯 native C++ x64，多产品共用）
// 实现 kx_license_api.h 的全部导出；与旧托管 LicenseGate/LicenseCodec 逐字节同口径。
// 编译：Tools/build-native.ps1（/utf-8 /MT /O2 /GL，发布链用 -ReleaseGuard 定义 KX_RELEASE_GUARD）
// =============================================================================
#define NOMINMAX
#include <windows.h>
#include <wbemidl.h>
#include <objbase.h>
#include <oleauto.h>
#include <wincrypt.h>
#include <bcrypt.h>
#include <intrin.h>

#include <string>
#include <vector>
#include <mutex>
#include <algorithm>
#include <cstdio>
#include <cwchar>
#include <cstring>
#include <cstdint>
#include <climits>
#include <utility>

#include "include/kx_license_api.h"

// 可选构建期配置头（由 Tools/build-native.ps1 生成）：独立完整性验签公钥 / 清单版本行要求。
#if defined(__has_include)
#  if __has_include("kx_integrity_build.h")
#    include "kx_integrity_build.h"
#  endif
#endif

#pragma comment(lib, "bcrypt.lib")
#pragma comment(lib, "crypt32.lib")
#pragma comment(lib, "advapi32.lib")
#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "oleaut32.lib")
#pragma comment(lib, "wbemuuid.lib")
#pragma comment(lib, "version.lib")

namespace {

// ---- 编译期常量去明文 ----
// 干什么：把授权公钥、产品前缀/名称、注册表路径、状态文件名/键名、WMI 查询串、
//   integrity 清单头与错误提示等敏感字符串，在编译期按滚动密钥异或成字节数组，
//   运行期在 noinline 函数里才还原成 std::string / std::wstring。
// 为什么：裸露常量会被静态反编译/strings 一眼读出（公钥、注册表根、WMI 查询都直接
//   暴露授权路径与指纹采集方式）；去明文后静态分析看不到原文，需动态调试还原。
// 怎么改：字符串直接写成 KX_STR("...") / KX_WSTR(L"...")，里面照常写原文；
//   改完要重新编译并对产物做敏感明文扫描确认原文消失。
// 注意：宏里 static constexpr 保证 Make* 在编译期求值（实测 MSVC 若直接内联传参
//   会保留原字面量在二进制中）；Reveal* 用 volatile 读取种子防止 /GL /LTCG 常量折叠。
//   XOR 仅抬高静态分析成本，不是密码学保护；真正防线仍是私钥隔离 + 库混淆 + 签名链。
namespace kx_obf {

template <size_t N>
struct NarrowSecret { unsigned char b[N]; };

template <size_t N>
constexpr NarrowSecret<N> MakeNarrow(const char (&s)[N], unsigned char seed)
{
    NarrowSecret<N> r{};
    for (size_t i = 0; i < N; ++i)
        r.b[i] = (unsigned char)((unsigned char)s[i] ^ (unsigned char)(seed + (unsigned char)(i * 31)));
    return r;
}

template <size_t N>
__declspec(noinline) std::string RevealNarrow(const NarrowSecret<N>& s, unsigned char seed)
{
    std::string out(N - 1, '\0');
    volatile unsigned char vs = seed;
    for (size_t i = 0; i + 1 < N; ++i)
        out[i] = (char)(s.b[i] ^ (unsigned char)((unsigned char)vs + (unsigned char)(i * 31)));
    return out;
}

template <size_t N>
struct WideSecret { unsigned short b[N]; };

template <size_t N>
constexpr WideSecret<N> MakeWide(const wchar_t (&s)[N], unsigned char seed)
{
    WideSecret<N> r{};
    for (size_t i = 0; i < N; ++i)
        r.b[i] = (unsigned short)((unsigned short)s[i] ^ (unsigned short)((unsigned char)seed + (unsigned char)(i * 29)));
    return r;
}

template <size_t N>
__declspec(noinline) std::wstring RevealWide(const WideSecret<N>& s, unsigned char seed)
{
    std::wstring out(N - 1, L'\0');
    volatile unsigned char vs = seed;
    for (size_t i = 0; i + 1 < N; ++i)
        out[i] = (wchar_t)(s.b[i] ^ (unsigned short)((unsigned char)vs + (unsigned char)(i * 29)));
    return out;
}

template <size_t N>
struct ByteSecret { unsigned char b[N]; };

template <size_t N>
constexpr ByteSecret<N> MakeBytes(const unsigned char (&s)[N], unsigned char seed)
{
    ByteSecret<N> r{};
    for (size_t i = 0; i < N; ++i)
        r.b[i] = (unsigned char)(s[i] ^ (unsigned char)(seed + (unsigned char)(i * 31)));
    return r;
}

template <size_t N>
__declspec(noinline) void RevealBytes(const ByteSecret<N>& s, unsigned char seed, unsigned char* out)
{
    volatile unsigned char vs = seed;
    for (size_t i = 0; i < N; ++i)
        out[i] = (unsigned char)(s.b[i] ^ (unsigned char)((unsigned char)vs + (unsigned char)(i * 31)));
}

} // namespace kx_obf

#define KX_STR(lit) ([]{ static constexpr auto _kxEnc = kx_obf::MakeNarrow(lit, (unsigned char)0x5A); return kx_obf::RevealNarrow(_kxEnc, (unsigned char)0x5A); }())
#define KX_WSTR(lit) ([]{ static constexpr auto _kxEnc = kx_obf::MakeWide(lit, (unsigned char)0x6B); return kx_obf::RevealWide(_kxEnc, (unsigned char)0x6B); }())
// 完整性清单首行 header（构建期可覆盖：Tools\build-native.ps1 -IntegrityHeader；
// 未注入时回落历史值，保持其它宿主零行为变化）。
#ifndef KX_INTEGRITY_HEADER
#define KX_INTEGRITY_HEADER "RFIDPOSTPRO-INTEGRITY-V1"
#endif

// ---- 常量（对齐旧托管实现；改了会让已发激活码/已有指纹失效） ----
const unsigned short kProdHuaJi  = 0xFFFF; // HJVision 历史值
const unsigned short kProdCure   = 0x434C;
const unsigned short kProdIris   = 0x4952;
const unsigned short kProdRfid   = 0x5246;
const unsigned short kProdAging  = 0x4154; // AgingTestSystem（ASCII 'A''T'）

const unsigned char kTypePermanent = 0x50;
const unsigned char kTypeTrial     = 0x54;

const int  kChallengeEraDays = 30;
const long long kRollbackToleranceMinutes = 60;

// 多点特性令牌 HMAC 密钥（只用于给独立 feature 判定产出不透明令牌）。
// 不在二进制中留明文：编译期 XOR 成密文表，运行期在栈上临时还原、用完清零。
// ⚠ 改了初始明文会让所有 CheckFeature 令牌口径变化（令牌不持久化，无需兼容）。
constexpr kx_obf::ByteSecret<32> kTokenKeySecret = kx_obf::MakeBytes({
    0x7A, 0x3C, 0xD1, 0x59, 0xE2, 0x8B, 0x44, 0x16, 0x9F, 0x0D, 0xC7, 0x63, 0x21, 0xA8, 0x5E, 0xB4,
    0x0E, 0x72, 0x9A, 0xF1, 0x35, 0xC0, 0x6D, 0x88, 0x19, 0xB7, 0x4F, 0xD3, 0x62, 0x27, 0xAC, 0xE0
}, (unsigned char)0x9D);

__declspec(noinline) void RevealTokenKey(unsigned char key[32])
{
    kx_obf::RevealBytes(kTokenKeySecret, (unsigned char)0x9D, key);
}

// ---- 全局状态 ----
std::recursive_mutex g_mu;
std::wstring g_exePath;
std::wstring g_exeDir;
std::wstring g_iniPath;
std::wstring g_regRoot;
std::wstring g_builtOn;
unsigned short g_productId = kProdHuaJi;

int          g_state = 0;                 // 0 NotActivated / 1 Trial / 2 Permanent / 3 Expired / 4 FingerprintError
std::wstring g_reason;
long long    g_trialExpiryDay = 0;        // 自 1970-01-01 的天数
bool         g_hasTrialExpiry = false;

std::wstring g_fp8;
std::wstring g_fpError;

bool          g_integrityChecked = false;
bool          g_integrityOk = false;
unsigned long long g_integrityTick = 0;
unsigned long long g_integrityInterval = 30000;   // 自校验间隔（每次校验后随机化为 15~60s）
unsigned long long g_lastTamperTick = 0;
unsigned long long g_guardEpoch = 0;              // 进程级随机纪元，混入特性令牌防跨进程重放

// 已消费的一次性令牌 nonce（环形表；防同一令牌重复使用）
struct UsedNonceEntry { int valid; int featureId; unsigned long long nonce; };
UsedNonceEntry g_usedNonces[64] = {};
int g_usedNoncePos = 0;

// ============================================================================
// 放行票据（V0.0.128 加固补强①：主判定令牌化，双向核销）
// ============================================================================
// 【为什么要有票据】KxLicIsAllowed 返回裸 int，托管侧拿到 bool 无法辨别它是 native
//   亲口说的还是被内存 hook 伪造的。feature 令牌（CheckFeature→MES 组帧回传核销）
//   已经解决"数据出口"这一侧，但**主判定**这条路径当时没有票据。
// 【票据账本】native 签发票据时把 nonce 记进 g_grantNonces；核销时要求
//   ① nonce 在账本里 ② 票据 HMAC 重算一致 ③ 账本条目被消费（一次性）。
//   缺任一条 → 放行不成立。攻击者要伪造主判定，必须同时骗过 native 的签发与核销。
// 【与 feature 令牌的关系】两者**用不同的密钥域 + 不同的账本**——否则攻击者可以拿
//   一个 feature 令牌冒充放行票据（或反之），等于没加。kGrantKeySecret 与
//   kTokenKeySecret 取值不同，混入的域标签也不同。
constexpr kx_obf::ByteSecret<32> kGrantKeySecret = kx_obf::MakeBytes({
    0x5B, 0xE7, 0x1C, 0xA4, 0x3D, 0x96, 0x72, 0x0B, 0xC8, 0x51, 0x2F, 0xEA, 0x64, 0xB3, 0x1D, 0x87,
    0x40, 0x9A, 0x55, 0xF2, 0x68, 0x0D, 0xBE, 0x33, 0x71, 0xC6, 0x14, 0xA9, 0x7D, 0x50, 0xE2, 0x8B
}, (unsigned char)0x3B);

__declspec(noinline) void RevealGrantKey(unsigned char key[32])
{
    kx_obf::RevealBytes(kGrantKeySecret, (unsigned char)0x3B, key);
}

// 已签发的放行票据账本（环形表；核销时消费）
struct GrantEntry { int valid; unsigned long long nonce; };
GrantEntry g_grantNonces[64] = {};
int g_grantNoncePos = 0;


// ============================================================================
// 基础工具
// ============================================================================

std::wstring Utf16(const std::string& s)
{
    if (s.empty()) return std::wstring();
    int n = MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0);
    if (n <= 0) return std::wstring();
    std::wstring w((size_t)n, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s.data(), (int)s.size(), &w[0], n);
    return w;
}

std::string Utf8(const std::wstring& s)
{
    if (s.empty()) return std::string();
    int n = WideCharToMultiByte(CP_UTF8, 0, s.data(), (int)s.size(), nullptr, 0, nullptr, nullptr);
    if (n <= 0) return std::string();
    std::string a((size_t)n, '\0');
    WideCharToMultiByte(CP_UTF8, 0, s.data(), (int)s.size(), &a[0], n, nullptr, nullptr);
    return a;
}

bool Utf8ToUtf16Strict(const unsigned char* data, size_t len, std::wstring& out)
{
    out.clear();
    if (len == 0) return true;
    int n = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, (const char*)data, (int)len, nullptr, 0);
    if (n <= 0) return false;
    out.resize((size_t)n);
    return MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, (const char*)data, (int)len, &out[0], n) > 0;
}

bool IsSpaceW(wchar_t c)
{
    return c == L' ' || c == L'\t' || c == L'\r' || c == L'\n' || c == 0x0B || c == 0x0C ||
           c == 0x00A0 || c == 0x3000;
}

std::wstring TrimW(const std::wstring& s)
{
    size_t a = 0, b = s.size();
    while (a < b && IsSpaceW(s[a])) ++a;
    while (b > a && IsSpaceW(s[b - 1])) --b;
    return s.substr(a, b - a);
}

bool EqualsNoCaseW(const std::wstring& a, const std::wstring& b)
{
    if (a.size() != b.size()) return false;
    for (size_t i = 0; i < a.size(); ++i)
    {
        wchar_t x = a[i], y = b[i];
        if (x >= L'A' && x <= L'Z') x = (wchar_t)(x - L'A' + L'a');
        if (y >= L'A' && y <= L'Z') y = (wchar_t)(y - L'A' + L'a');
        if (x != y) return false;
    }
    return true;
}

bool EqualsNoCaseA(const std::string& a, const std::string& b)
{
    if (a.size() != b.size()) return false;
    for (size_t i = 0; i < a.size(); ++i)
    {
        char x = a[i], y = b[i];
        if (x >= 'A' && x <= 'Z') x = (char)(x - 'A' + 'a');
        if (y >= 'A' && y <= 'Z') y = (char)(y - 'A' + 'a');
        if (x != y) return false;
    }
    return true;
}

void CopyW(const std::wstring& s, wchar_t* out, int cap)
{
    if (!out || cap <= 0) return;
    size_t n = s.size() < (size_t)(cap - 1) ? s.size() : (size_t)(cap - 1);
    if (n > 0) wmemcpy(out, s.c_str(), n);
    out[n] = L'\0';
}

void CopyA(const std::string& s, char* out, int cap)
{
    if (!out || cap <= 0) return;
    size_t n = s.size() < (size_t)(cap - 1) ? s.size() : (size_t)(cap - 1);
    if (n > 0) memcpy(out, s.c_str(), n);
    out[n] = '\0';
}

void EnsureExePaths()
{
    if (!g_exePath.empty()) return;
    wchar_t buf[32768];
    DWORD n = GetModuleFileNameW(nullptr, buf, (DWORD)(sizeof(buf) / sizeof(buf[0])));
    if (n == 0 || n >= (DWORD)(sizeof(buf) / sizeof(buf[0]))) { g_exePath = KX_WSTR(L"RFIDPostPro.exe"); }
    else g_exePath.assign(buf, n);
    size_t pos = g_exePath.find_last_of(L"\\/");
    g_exeDir = (pos == std::wstring::npos) ? std::wstring(L".") : g_exePath.substr(0, pos);
}

std::wstring DefaultIniPath()
{
    EnsureExePaths();
    return g_exeDir + KX_WSTR(L"\\MainSetting\\LicenseState.ini");
}

bool ReadFileBytes(const std::wstring& path, std::vector<unsigned char>& out)
{
    out.clear();
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ,
        FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, nullptr, OPEN_EXISTING,
        FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    LARGE_INTEGER size;
    if (!GetFileSizeEx(h, &size) || size.QuadPart < 0 || size.QuadPart > 32 * 1024 * 1024)
    {
        CloseHandle(h);
        return false;
    }
    out.resize((size_t)size.QuadPart);
    DWORD read = 0;
    if (!out.empty())
    {
        if (!ReadFile(h, out.data(), (DWORD)out.size(), &read, nullptr))
        {
            CloseHandle(h);
            return false;
        }
        out.resize(read);
    }
    CloseHandle(h);
    return true;
}

bool WriteFileBytes(const std::wstring& path, const std::vector<unsigned char>& data)
{
    HANDLE h = CreateFileW(path.c_str(), GENERIC_WRITE, 0, nullptr, CREATE_ALWAYS,
        FILE_ATTRIBUTE_NORMAL, nullptr);
    if (h == INVALID_HANDLE_VALUE) return false;
    DWORD written = 0;
    bool ok = data.empty() || (WriteFile(h, data.data(), (DWORD)data.size(), &written, nullptr) && written == data.size());
    CloseHandle(h);
    return ok;
}

void EnsureDirectory(const std::wstring& dir)
{
    if (dir.empty()) return;
    std::wstring cur;
    for (size_t i = 0; i < dir.size(); ++i)
    {
        wchar_t c = dir[i];
        cur.push_back(c);
        if (c == L'\\' || c == L'/')
        {
            if (cur.size() > 3) CreateDirectoryW(cur.c_str(), nullptr);
        }
    }
    if (!cur.empty()) CreateDirectoryW(cur.c_str(), nullptr);
}

// ============================================================================
// 哈希 / 验签 / 编码
// ============================================================================

bool Sha256(const void* data, size_t len, unsigned char out[32])
{
    BCRYPT_ALG_HANDLE alg = nullptr;
    BCRYPT_HASH_HANDLE hash = nullptr;
    bool ok = false;
    if (BCryptOpenAlgorithmProvider(&alg, BCRYPT_SHA256_ALGORITHM, nullptr, 0) >= 0)
    {
        if (BCryptCreateHash(alg, &hash, nullptr, 0, nullptr, 0, 0) >= 0)
        {
            const unsigned char dummy = 0;
            const unsigned char* p = data ? (const unsigned char*)data : &dummy;
            if (len == 0 || BCryptHashData(hash, (PUCHAR)p, (ULONG)len, 0) >= 0)
            {
                ok = BCryptFinishHash(hash, out, 32, 0) >= 0;
            }
            BCryptDestroyHash(hash);
        }
        BCryptCloseAlgorithmProvider(alg, 0);
    }
    return ok;
}

bool EcdsaVerifyP256WithKey(const unsigned char* data, size_t len,
                            const unsigned char* sig, size_t sigLen, const std::string& pubKey)
{
    if (!data || sigLen != 64 || pubKey.empty()) return false;
    unsigned char pubBlob[128];
    DWORD pubBlobLen = (DWORD)sizeof(pubBlob);
    if (!CryptStringToBinaryA(pubKey.c_str(), (DWORD)pubKey.size(), CRYPT_STRING_BASE64, pubBlob, &pubBlobLen, nullptr, nullptr))
        return false;

    unsigned char hash[32];
    if (!Sha256(data, len, hash)) return false;

    BCRYPT_ALG_HANDLE alg = nullptr;
    BCRYPT_KEY_HANDLE key = nullptr;
    bool ok = false;
    if (BCryptOpenAlgorithmProvider(&alg, BCRYPT_ECDSA_P256_ALGORITHM, nullptr, 0) >= 0)
    {
        if (BCryptImportKeyPair(alg, nullptr, BCRYPT_ECCPUBLIC_BLOB, &key, pubBlob, pubBlobLen, 0) >= 0)
        {
            ok = BCryptVerifySignature(key, nullptr, hash, 32, (PUCHAR)sig, (ULONG)sigLen, 0) >= 0;
            BCryptDestroyKey(key);
        }
        BCryptCloseAlgorithmProvider(alg, 0);
    }
    return ok;
}

// 激活码验签公钥（与 LicenseCodec.PubKeyB64 同值；所有产品共用激活信任根）
bool EcdsaVerifyP256(const unsigned char* data, size_t len, const unsigned char* sig, size_t sigLen)
{
    std::string pubKey = KX_STR("RUNTMSAAAAC3yK15WAS0/x4zoT3NM94LQKUXUxO5vURNnZqQGf04ADsYST7M/vzG/5bm9mf4IqCyGREKBPZAis1I5uEp93k4");
    return EcdsaVerifyP256WithKey(data, len, sig, sigLen, pubKey);
}

// 完整性清单验签公钥（与激活码签发私钥分离：构建期可用 KX_INTEGRITY_PUBKEY_B64 注入独立公钥；
// 未注入时回落激活公钥，保持其他宿主兼容）
bool EcdsaVerifyIntegrityP256(const unsigned char* data, size_t len, const unsigned char* sig, size_t sigLen)
{
#ifdef KX_INTEGRITY_PUBKEY_B64
    std::string pubKey = KX_STR(KX_INTEGRITY_PUBKEY_B64);
#else
    std::string pubKey = KX_STR("RUNTMSAAAAC3yK15WAS0/x4zoT3NM94LQKUXUxO5vURNnZqQGf04ADsYST7M/vzG/5bm9mf4IqCyGREKBPZAis1I5uEp93k4");
#endif
    return EcdsaVerifyP256WithKey(data, len, sig, sigLen, pubKey);
}

std::string HexUpper(const unsigned char* b, size_t len)
{
    // 十六进制字符用算术生成，不在二进制中留 "0123456789ABCDEF" 明文
    std::string s;
    s.resize(len * 2);
    for (size_t i = 0; i < len; ++i)
    {
        unsigned int hi = (b[i] >> 4) & 0xF;
        unsigned int lo = b[i] & 0xF;
        s[i * 2] = (char)(hi < 10 ? ('0' + hi) : ('A' + hi - 10));
        s[i * 2 + 1] = (char)(lo < 10 ? ('0' + lo) : ('A' + lo - 10));
    }
    return s;
}

bool HexNibble(char c, int& v)
{
    if (c >= '0' && c <= '9') { v = c - '0'; return true; }
    if (c >= 'A' && c <= 'F') { v = c - 'A' + 10; return true; }
    if (c >= 'a' && c <= 'f') { v = c - 'a' + 10; return true; }
    return false;
}

int Base32Value(char c)
{
    std::string alphabet = KX_STR("0123456789ABCDEFGHJKMNPQRSTVWXYZ");
    for (int i = 0; i < 32; ++i) if (alphabet[(size_t)i] == c) return i;
    return -1;
}

// 宽容解码：忽略空白/连字符、小写转大写、O→0、I/L→1；返回 false=非法字符或其他错误（out 可能被截断判定）
bool Base32Decode(const std::string& text, std::vector<unsigned char>& out)
{
    out.clear();
    if (text.empty()) return false;
    std::string norm;
    norm.reserve(text.size());
    for (size_t i = 0; i < text.size(); ++i)
    {
        char c = text[i];
        if (c == '-' || c == ' ' || c == '\t' || c == '\r' || c == '\n') continue;
        if (c >= 'a' && c <= 'z') c = (char)(c - 'a' + 'A');
        if (c == 'O') c = '0';
        else if (c == 'I' || c == 'L') c = '1';
        if (Base32Value(c) < 0) return false;
        norm.push_back(c);
    }
    if (norm.empty()) return false;
    int bitLen = (int)norm.size() * 5;
    int byteLen = bitLen / 8;
    if (byteLen == 0) return false;
    out.assign((size_t)byteLen, 0);
    int bitPos = 0;
    for (size_t i = 0; i < norm.size(); ++i)
    {
        int v = Base32Value(norm[i]);
        for (int b = 0; b < 5; ++b)
        {
            int bit = (v >> (4 - b)) & 1;
            int byteIdx = bitPos >> 3;
            if (byteIdx >= byteLen) break;
            int bitInByte = 7 - (bitPos & 7);
            if (bit) out[(size_t)byteIdx] |= (unsigned char)(1 << bitInByte);
            ++bitPos;
        }
    }
    return true;
}

bool DecodeActivationCode(const std::string& text, unsigned char payload[16], unsigned char sig[64])
{
    std::vector<unsigned char> all;
    if (!Base32Decode(text, all)) return false;
    if (all.size() != 16 + 64) return false;
    memcpy(payload, all.data(), 16);
    memcpy(sig, all.data() + 16, 64);
    return true;
}

std::string DevicePrefix(unsigned short productId)
{
    switch (productId)
    {
    case kProdHuaJi: return KX_STR("HUAJI");
    case kProdCure:  return KX_STR("CURE");
    case kProdIris:  return KX_STR("IRIS");
    case kProdRfid:  return KX_STR("RFID");
    case kProdAging: return KX_STR("AGING");
    default:         return std::string();
    }
}

std::wstring ProductName(unsigned short productId)
{
    switch (productId)
    {
    case kProdHuaJi: return KX_WSTR(L"HJVision");
    case kProdCure:  return KX_WSTR(L"CureLine");
    case kProdIris:  return KX_WSTR(L"IrisVision");
    case kProdRfid:  return KX_WSTR(L"RFIDPostPro");
    case kProdAging: return KX_WSTR(L"AgingTestSystem");
    default:         return KX_WSTR(L"未知产品");
    }
}

std::string ToUpperAscii(std::string s)
{
    for (size_t i = 0; i < s.size(); ++i)
        if (s[i] >= 'a' && s[i] <= 'z') s[i] = (char)(s[i] - 'a' + 'A');
    return s;
}

std::string DeviceChecksum(unsigned short productId, const std::string& fp8, const std::string& ch8)
{
    std::string prefix = DevicePrefix(productId);
    if (prefix.empty()) return std::string();
    std::string raw = prefix + "1" + ToUpperAscii(fp8) + ToUpperAscii(ch8);
    unsigned char h[32];
    if (!Sha256(raw.data(), raw.size(), h)) return std::string();
    return HexUpper(h, 2);
}

bool BuildDeviceCode(unsigned short productId, const std::string& fp8, const std::string& ch8, std::string& out)
{
    std::string prefix = DevicePrefix(productId);
    if (prefix.empty()) return false;
    std::string check = DeviceChecksum(productId, fp8, ch8);
    if (check.empty()) return false;
    out = prefix + "-" + ToUpperAscii(fp8) + "-" + ToUpperAscii(ch8) + "-" + check;
    return true;
}

void HmacSha256(const unsigned char* key, size_t keyLen, const unsigned char* msg, size_t msgLen, unsigned char out[32])
{
    unsigned char k[64];
    memset(k, 0, sizeof(k));
    if (keyLen > 64) Sha256(key, keyLen, k);
    else if (keyLen > 0) memcpy(k, key, keyLen);
    std::vector<unsigned char> inner(64 + msgLen);
    for (int i = 0; i < 64; ++i) inner[(size_t)i] = (unsigned char)(k[i] ^ 0x36);
    if (msgLen > 0) memcpy(inner.data() + 64, msg, msgLen);
    unsigned char innerHash[32];
    Sha256(inner.data(), inner.size(), innerHash);
    unsigned char outer[64 + 32];
    for (int i = 0; i < 64; ++i) outer[i] = (unsigned char)(k[i] ^ 0x5C);
    memcpy(outer + 64, innerHash, 32);
    Sha256(outer, sizeof(outer), out);
}

unsigned long long EnsureGuardEpoch()
{
    if (g_guardEpoch == 0)
    {
        LARGE_INTEGER qpc;
        QueryPerformanceCounter(&qpc);
        unsigned long long v = (unsigned long long)qpc.QuadPart
            ^ ((unsigned long long)GetCurrentProcessId() << 32)
            ^ (unsigned long long)GetTickCount64();
        if (v == 0) v = 0x9E3779B97F4A7C15ULL;
        g_guardEpoch = v;
    }
    return g_guardEpoch;
}

// 特性令牌 = HMAC-SHA256(key, featureId(LE32)||nonce(LE64)||state(LE32)||fp8(32,零填充)||epoch(LE64)||guardFlags(LE32))[0..15]
// guardFlags 把「完整性/反调试是否通过」混进令牌：令牌只在完整、安全的环境下产出且验证口径一致。
__declspec(noinline) void ComputeFeatureTokenLocked(int featureId, unsigned long long nonce, unsigned char out16[16])
{
    unsigned char msg[64];
    memset(msg, 0, sizeof(msg));
    msg[0] = (unsigned char)(featureId & 0xFF);
    msg[1] = (unsigned char)((featureId >> 8) & 0xFF);
    msg[2] = (unsigned char)((featureId >> 16) & 0xFF);
    msg[3] = (unsigned char)((featureId >> 24) & 0xFF);
    for (int i = 0; i < 8; ++i) msg[4 + i] = (unsigned char)((nonce >> (i * 8)) & 0xFF);
    msg[12] = (unsigned char)(g_state & 0xFF);
    msg[13] = (unsigned char)((g_state >> 8) & 0xFF);
    msg[14] = (unsigned char)((g_state >> 16) & 0xFF);
    msg[15] = (unsigned char)((g_state >> 24) & 0xFF);
    std::string fp = Utf8(g_fp8);
    size_t fpLen = fp.size() < 32 ? fp.size() : 32;
    if (fpLen > 0) memcpy(msg + 16, fp.data(), fpLen);
    unsigned long long epoch = EnsureGuardEpoch();
    for (int i = 0; i < 8; ++i) msg[48 + i] = (unsigned char)((epoch >> (i * 8)) & 0xFF);
    unsigned int flags = g_integrityOk ? 0x600D5AFEU : 0u;
    msg[56] = (unsigned char)(flags & 0xFF);
    msg[57] = (unsigned char)((flags >> 8) & 0xFF);
    msg[58] = (unsigned char)((flags >> 16) & 0xFF);
    msg[59] = (unsigned char)((flags >> 24) & 0xFF);

    unsigned char key[32];
    RevealTokenKey(key);
    unsigned char mac[32];
    HmacSha256(key, sizeof(key), msg, sizeof(msg), mac);
    SecureZeroMemory(key, sizeof(key));
    memcpy(out16, mac, 16);
}

// 放行票据计算（V0.0.128 加固补强①）：HMAC over 域标签'G'||nonce||state||fp8||epoch||guardFlags。
// 与 feature 令牌同结构但**密钥域不同 + 域标签不同**——两个令牌不可互相冒充。
__declspec(noinline) void ComputeGrantTokenLocked(unsigned long long nonce, unsigned char out16[16])
{
    unsigned char msg[64];
    memset(msg, 0, sizeof(msg));
    msg[0] = (unsigned char)'G';   // 域标签：与 feature 令牌（标签 0x00 起）区分
    for (int i = 0; i < 8; ++i) msg[1 + i] = (unsigned char)((nonce >> (i * 8)) & 0xFF);
    msg[9] = (unsigned char)(g_state & 0xFF);
    msg[10] = (unsigned char)((g_state >> 8) & 0xFF);
    msg[11] = (unsigned char)((g_state >> 16) & 0xFF);
    msg[12] = (unsigned char)((g_state >> 24) & 0xFF);
    std::string fp = Utf8(g_fp8);
    size_t fpLen = fp.size() < 32 ? fp.size() : 32;
    if (fpLen > 0) memcpy(msg + 13, fp.data(), fpLen);
    unsigned long long epoch = EnsureGuardEpoch();
    for (int i = 0; i < 8; ++i) msg[45 + i] = (unsigned char)((epoch >> (i * 8)) & 0xFF);
    unsigned int flags = g_integrityOk ? 0x600D5AFEU : 0u;
    msg[53] = (unsigned char)(flags & 0xFF);
    msg[54] = (unsigned char)((flags >> 8) & 0xFF);
    msg[55] = (unsigned char)((flags >> 16) & 0xFF);
    msg[56] = (unsigned char)((flags >> 24) & 0xFF);
    // 剩余字节保持 0（msg[57..63]）——固定长度消息，防歧义拼接攻击。

    unsigned char key[32];
    RevealGrantKey(key);
    unsigned char mac[32];
    HmacSha256(key, sizeof(key), msg, sizeof(msg), mac);
    SecureZeroMemory(key, sizeof(key));
    memcpy(out16, mac, 16);
}

// 票据账本：签发时登记、核销时查找并消费（一次性）。返回 false = 该 nonce 非本 native 签发。
__declspec(noinline) bool GrantNonceConsumeLocked(unsigned long long nonce)
{
    for (int i = 0; i < 64; ++i)
    {
        if (g_grantNonces[i].valid && g_grantNonces[i].nonce == nonce)
        {
            g_grantNonces[i].valid = 0;   // 一次性消费：同一票据不能核销两次
            return true;
        }
    }
    return false;
}

__declspec(noinline) void GrantNonceIssueLocked(unsigned long long nonce)
{
    g_grantNonces[g_grantNoncePos].valid = 1;
    g_grantNonces[g_grantNoncePos].nonce = nonce;
    g_grantNoncePos = (g_grantNoncePos + 1) % 64;
}

// 不透明谓词：连续整数乘积恒为偶数，运行期永远返回 true；volatile 读取防止 /O2 常量折叠。
// 配合下面的手工控制流平坦化（工具链无 LLVM/OLLVM，见 Docs/01），抬高静态阅读难度；
// 不改变任何功能语义，命中失败分支也只会返回安全结果（拒绝）。
__declspec(noinline) bool OpaqueAlwaysTrue()
{
    volatile unsigned int x = (unsigned int)GetTickCount();
    return ((x * (x + 1u)) & 1u) == 0u;
}

bool NonceConsumeLocked(int featureId, unsigned long long nonce)
{
    for (int i = 0; i < 64; ++i)
    {
        if (g_usedNonces[i].valid && g_usedNonces[i].featureId == featureId && g_usedNonces[i].nonce == nonce)
            return false;
    }
    g_usedNonces[g_usedNoncePos].valid = 1;
    g_usedNonces[g_usedNoncePos].featureId = featureId;
    g_usedNonces[g_usedNoncePos].nonce = nonce;
    g_usedNoncePos = (g_usedNoncePos + 1) % 64;
    return true;
}

// 验证并消费一次性令牌（调用方需持有 g_mu，且已确认 GuardOk / 授权态可用）。
// 手工控制流平坦化（switch 状态机 + 不透明谓词）：关键判定不在入口线性的 if 链里，
// 反汇编时需还原状态流转才能看出校验顺序。
__declspec(noinline) bool VerifyAndConsumeFeatureTokenLocked(int featureId, unsigned long long nonce,
                                        const unsigned char* token, int tokenLen)
{
    volatile int st = 0;
    unsigned char expect[16] = { 0 };
    unsigned char diff = 0;
    int result = 0;
    int loops = 0;
    while (st != 9 && loops++ < 32)
    {
        switch (st)
        {
        case 0:
            if (!OpaqueAlwaysTrue()) return false;
            st = (nonce == 0 || !token || tokenLen != 16) ? 9 : 1;
            break;
        case 1:
            ComputeFeatureTokenLocked(featureId, nonce, expect);
            st = 2;
            break;
        case 2:
            diff = 0;
            for (int i = 0; i < 16; ++i) diff |= (unsigned char)(token[i] ^ expect[i]);
            st = 3;
            break;
        case 3:
            st = (diff != 0) ? 9 : 4;
            break;
        case 4:
            result = NonceConsumeLocked(featureId, nonce) ? 1 : 0;
            st = 9;
            break;
        default:
            st = 9;
            break;
        }
    }
    return result != 0;
}

// ============================================================================
// 日期/时间工具（全部按本地墙钟，与旧 DateTime.Now 口径一致）
// ============================================================================

struct Dt { int y; int mo; int d; int h; int mi; int s; };

long long DaysFromCivil(int y, unsigned m, unsigned d)
{
    y -= m <= 2;
    const int era = (y >= 0 ? y : y - 399) / 400;
    const unsigned yoe = (unsigned)(y - era * 400);
    const unsigned doy = (153 * (m + (m > 2 ? -3 : 9)) + 2) / 5 + d - 1;
    const unsigned doe = yoe * 365 + yoe / 4 - yoe / 100 + doy;
    return (long long)era * 146097 + (long long)doe - 719468;
}

void CivilFromDays(long long z, int& y, unsigned& m, unsigned& d)
{
    z += 719468;
    const long long era = (z >= 0 ? z : z - 146096) / 146097;
    const unsigned doe = (unsigned)(z - era * 146097);
    const unsigned yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365;
    y = (int)yoe + (int)era * 400;
    const unsigned doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    const unsigned mp = (5 * doy + 2) / 153;
    d = doy - (153 * mp + 2) / 5 + 1;
    m = mp + (mp < 10 ? 3 : -9);
    y += (m <= 2) ? 1 : 0;
}

Dt NowLocal()
{
    SYSTEMTIME st;
    GetLocalTime(&st);
    return Dt{ st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute, st.wSecond };
}

long long DtMinutes(const Dt& t)
{
    return DaysFromCivil(t.y, (unsigned)t.mo, (unsigned)t.d) * 1440LL + t.h * 60 + t.mi;
}

long long TodayDaysLocal()
{
    Dt t = NowLocal();
    return DaysFromCivil(t.y, (unsigned)t.mo, (unsigned)t.d);
}

bool ParseWaterMark(const std::wstring& s, long long& minutes)
{
    minutes = LLONG_MIN;
    std::wstring t = TrimW(s);
    if (t.empty()) return false;
    int y = 0, mo = 0, d = 0, h = 0, mi = 0;
    if (swscanf_s(t.c_str(), L"%d-%d-%d %d:%d", &y, &mo, &d, &h, &mi) != 5) return false;
    if (mo < 1 || mo > 12 || d < 1 || d > 31 || h < 0 || h > 23 || mi < 0 || mi > 59) return false;
    minutes = DaysFromCivil(y, (unsigned)mo, (unsigned)d) * 1440LL + h * 60 + mi;
    return true;
}

std::wstring FormatMinutes(long long minutes)
{
    long long days = minutes / 1440;
    long long rem = minutes % 1440;
    if (rem < 0) { rem += 1440; days -= 1; }
    int y; unsigned m, d;
    CivilFromDays(days, y, m, d);
    wchar_t buf[32];
    swprintf_s(buf, L"%04d-%02d-%02d %02d:%02d", y, (int)m, (int)d, (int)(rem / 60), (int)(rem % 60));
    return buf;
}

std::wstring FormatDateDay(long long day)
{
    int y; unsigned m, d;
    CivilFromDays(day, y, m, d);
    wchar_t buf[32];
    swprintf_s(buf, L"%04d-%02d-%02d", y, (int)m, (int)d);
    return buf;
}

bool ParseDateOnlyYmd(const std::wstring& s, long long& day)
{
    int y = 0, mo = 0, d = 0;
    if (swscanf_s(s.c_str(), L"%d-%d-%d", &y, &mo, &d) != 3) return false;
    if (mo < 1 || mo > 12 || d < 1 || d > 31) return false;
    day = DaysFromCivil(y, (unsigned)mo, (unsigned)d);
    return true;
}

long long ExeMtimeMinutes()
{
    EnsureExePaths();
    WIN32_FILE_ATTRIBUTE_DATA fad;
    if (!GetFileAttributesExW(g_exePath.c_str(), GetFileExInfoStandard, &fad)) return LLONG_MIN;
    FILETIME local;
    if (!FileTimeToLocalFileTime(&fad.ftLastWriteTime, &local)) return LLONG_MIN;
    SYSTEMTIME st;
    if (!FileTimeToSystemTime(&local, &st)) return LLONG_MIN;
    Dt t{ st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute, st.wSecond };
    return DtMinutes(t);
}

// ============================================================================
// 授权状态 ini（与旧 LicenseStateIni 六条语义逐条对齐）
// ============================================================================

enum IniReadStatus { INI_MISSING = 0, INI_FOUND = 1, INI_NO_KEY = 2, INI_ERROR = 3 };

bool ReadIniLines(const std::wstring& path, std::vector<std::wstring>& lines, bool& missing)
{
    missing = false;
    lines.clear();
    if (GetFileAttributesW(path.c_str()) == INVALID_FILE_ATTRIBUTES)
    {
        missing = true;
        return false;
    }
    std::vector<unsigned char> bytes;
    if (!ReadFileBytes(path, bytes)) return false;
    size_t start = 0;
    if (bytes.size() >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) start = 3;
    std::wstring text;
    if (!Utf8ToUtf16Strict(bytes.data() + start, bytes.size() - start, text)) return false;
    size_t i = 0, lineStart = 0;
    while (i < text.size())
    {
        wchar_t c = text[i];
        if (c == L'\r' || c == L'\n')
        {
            lines.push_back(text.substr(lineStart, i - lineStart));
            if (c == L'\r' && i + 1 < text.size() && text[i + 1] == L'\n') ++i;
            ++i;
            lineStart = i;
        }
        else ++i;
    }
    if (lineStart < text.size()) lines.push_back(text.substr(lineStart));
    return true;
}

IniReadStatus IniReadValue(const std::wstring& path, const std::wstring& section, const std::wstring& key, std::wstring& out)
{
    out.clear();
    std::vector<std::wstring> lines;
    bool missing = false;
    if (!ReadIniLines(path, lines, missing)) return missing ? INI_MISSING : INI_ERROR;
    std::wstring secWant = L"[" + TrimW(section) + L"]";
    std::wstring keyWant = TrimW(key);
    bool inSection = false;
    for (size_t i = 0; i < lines.size(); ++i)
    {
        std::wstring line = TrimW(lines[i]);
        if (line.empty() || line[0] == L';') continue;
        if (line[0] == L'[')
        {
            if (EqualsNoCaseW(line, secWant)) inSection = true;
            else if (inSection) break;
            continue;
        }
        if (!inSection) continue;
        size_t eq = line.find(L'=');
        if (eq == std::wstring::npos || eq == 0) continue;
        std::wstring k = TrimW(line.substr(0, eq));
        if (EqualsNoCaseW(k, keyWant))
        {
            out = TrimW(line.substr(eq + 1));
            return INI_FOUND;
        }
    }
    return INI_NO_KEY;
}

void IniWriteValue(const std::wstring& path, const std::wstring& section, const std::wstring& key, const std::wstring& value)
{
    if (path.empty()) return;
    size_t pos = path.find_last_of(L"\\/");
    if (pos != std::wstring::npos) EnsureDirectory(path.substr(0, pos));

    std::vector<std::wstring> lines;
    bool missing = false;
    bool exists = GetFileAttributesW(path.c_str()) != INVALID_FILE_ATTRIBUTES;
    if (exists)
    {
        if (!ReadIniLines(path, lines, missing)) return; // 读失败/编码非法：与旧实现一样不覆盖
    }
    std::wstring secWant = L"[" + TrimW(section) + L"]";
    std::wstring keyWant = TrimW(key);
    std::wstring newLine = keyWant + L"=" + value;

    int sectionStart = -1;
    int sectionEnd = (int)lines.size();
    int keyLine = -1;
    for (int i = 0; i < (int)lines.size(); ++i)
    {
        std::wstring t = TrimW(lines[(size_t)i]);
        if (!t.empty() && t[0] == L'[')
        {
            if (sectionStart < 0 && EqualsNoCaseW(t, secWant))
            {
                sectionStart = i;
                continue;
            }
            if (sectionStart >= 0)
            {
                sectionEnd = i;
                break;
            }
        }
        else if (sectionStart >= 0)
        {
            size_t eq = t.find(L'=');
            if (eq == std::wstring::npos || eq == 0) continue;
            if (EqualsNoCaseW(TrimW(t.substr(0, eq)), keyWant))
            {
                keyLine = i;
                break;
            }
        }
    }

    std::vector<std::wstring> output;
    output.reserve(lines.size() + 2);
    if (keyLine >= 0)
    {
        for (int i = 0; i < (int)lines.size(); ++i)
            output.push_back(i == keyLine ? newLine : lines[(size_t)i]);
    }
    else if (sectionStart >= 0)
    {
        for (int i = 0; i < (int)lines.size(); ++i)
        {
            if (i == sectionEnd) output.push_back(newLine);
            output.push_back(lines[(size_t)i]);
        }
        if (sectionEnd >= (int)lines.size()) output.push_back(newLine);
    }
    else
    {
        output = lines;
        output.push_back(secWant);
        output.push_back(newLine);
    }

    std::vector<unsigned char> bytes;
    bytes.push_back(0xEF); bytes.push_back(0xBB); bytes.push_back(0xBF);
    for (size_t i = 0; i < output.size(); ++i)
    {
        std::string u = Utf8(output[i]);
        bytes.insert(bytes.end(), u.begin(), u.end());
        bytes.push_back('\r'); bytes.push_back('\n');
    }
    WriteFileBytes(path, bytes);
}

std::wstring RegReadWaterMark()
{
    HKEY h = nullptr;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, g_regRoot.c_str(), 0, KEY_READ, &h) != ERROR_SUCCESS) return std::wstring();
    wchar_t buf[256];
    DWORD size = sizeof(buf);
    DWORD type = 0;
    std::wstring valueName = KX_WSTR(L"WaterMark");
    LONG r = RegQueryValueExW(h, valueName.c_str(), nullptr, &type, (LPBYTE)buf, &size);
    RegCloseKey(h);
    if (r != ERROR_SUCCESS || (type != REG_SZ && type != REG_EXPAND_SZ)) return std::wstring();
    size_t chars = size / sizeof(wchar_t);
    if (chars > 0 && buf[chars - 1] == L'\0') --chars;
    return std::wstring(buf, chars);
}

void RegWriteWaterMark(const std::wstring& value)
{
    HKEY h = nullptr;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, g_regRoot.c_str(), 0, nullptr, 0, KEY_SET_VALUE, nullptr, &h, nullptr) != ERROR_SUCCESS)
        return;
    std::wstring valueName = KX_WSTR(L"WaterMark");
    RegSetValueExW(h, valueName.c_str(), 0, REG_SZ, (const BYTE*)value.c_str(),
        (DWORD)((value.size() + 1) * sizeof(wchar_t)));
    RegCloseKey(h);
}

// ============================================================================
// 设备指纹（MachineGuid + WMI 三序列号 → SHA256 前 4 字节）
// ============================================================================

std::wstring WmiFirstValue(const std::wstring& wql, const std::wstring& prop)
{
    std::wstring result;
    HRESULT hrInit = CoInitializeEx(nullptr, COINIT_MULTITHREADED);
    bool needUninit = SUCCEEDED(hrInit);
    // 已初始化过安全级别时返回 RPC_E_TOO_LATE，忽略即可
    CoInitializeSecurity(nullptr, -1, nullptr, nullptr, RPC_C_AUTHN_LEVEL_DEFAULT,
        RPC_C_IMP_LEVEL_IMPERSONATE, nullptr, EOAC_NONE, nullptr);

    IWbemLocator* locator = nullptr;
    HRESULT hr = CoCreateInstance(CLSID_WbemLocator, nullptr, CLSCTX_INPROC_SERVER,
        IID_IWbemLocator, (LPVOID*)&locator);
    if (SUCCEEDED(hr) && locator)
    {
        std::wstring nsText = KX_WSTR(L"ROOT\\CIMV2");
        BSTR ns = SysAllocString(nsText.c_str());
        IWbemServices* services = nullptr;
        hr = locator->ConnectServer(ns, nullptr, nullptr, nullptr, 0, nullptr, nullptr, &services);
        SysFreeString(ns);
        if (SUCCEEDED(hr) && services)
        {
            CoSetProxyBlanket(services, RPC_C_AUTHN_WINNT, RPC_C_AUTHZ_NONE, nullptr,
                RPC_C_AUTHN_LEVEL_CALL, RPC_C_IMP_LEVEL_IMPERSONATE, nullptr, EOAC_NONE);
            BSTR lang = SysAllocString(KX_WSTR(L"WQL").c_str());
            BSTR query = SysAllocString(wql.c_str());
            IEnumWbemClassObject* en = nullptr;
            hr = services->ExecQuery(lang, query,
                WBEM_FLAG_FORWARD_ONLY | WBEM_FLAG_RETURN_IMMEDIATELY, nullptr, &en);
            SysFreeString(lang);
            SysFreeString(query);
            if (SUCCEEDED(hr) && en)
            {
                IWbemClassObject* obj = nullptr;
                ULONG ret = 0;
                hr = en->Next(5000, 1, &obj, &ret);
                if (SUCCEEDED(hr) && ret > 0 && obj)
                {
                    VARIANT vt;
                    VariantInit(&vt);
                    if (SUCCEEDED(obj->Get(prop.c_str(), 0, &vt, nullptr, nullptr)))
                    {
                        if (vt.vt == VT_BSTR && vt.bstrVal)
                        {
                            result = vt.bstrVal;
                        }
                        else if (vt.vt != VT_NULL && vt.vt != VT_EMPTY)
                        {
                            VARIANT v2;
                            VariantInit(&v2);
                            if (SUCCEEDED(VariantChangeType(&v2, &vt, 0, VT_BSTR)) && v2.vt == VT_BSTR && v2.bstrVal)
                                result = v2.bstrVal;
                            VariantClear(&v2);
                        }
                        VariantClear(&vt);
                    }
                    obj->Release();
                }
                en->Release();
            }
            services->Release();
        }
        locator->Release();
    }
    if (needUninit) CoUninitialize();
    return result;
}

bool CollectFingerprint(std::wstring& outFp, std::wstring& outErr)
{
    outFp.clear();
    outErr.clear();
    std::wstring machineGuid;
    std::wstring guidErr;
    HKEY h = nullptr;
    std::wstring cryptoKey = KX_WSTR(L"SOFTWARE\\Microsoft\\Cryptography");
    LONG r = RegOpenKeyExW(HKEY_LOCAL_MACHINE, cryptoKey.c_str(), 0,
        KEY_READ | KEY_WOW64_64KEY, &h);
    if (r != ERROR_SUCCESS)
    {
        guidErr = KX_WSTR(L"读 MachineGuid 失败: ") + std::to_wstring(r);
    }
    else
    {
        wchar_t buf[512];
        DWORD size = (DWORD)sizeof(buf);
        DWORD type = 0;
        std::wstring guidValue = KX_WSTR(L"MachineGuid");
        r = RegQueryValueExW(h, guidValue.c_str(), nullptr, &type, (LPBYTE)buf, &size);
        RegCloseKey(h);
        if (r == ERROR_SUCCESS && (type == REG_SZ || type == REG_EXPAND_SZ))
        {
            size_t chars = size / sizeof(wchar_t);
            if (chars > 0 && buf[chars - 1] == L'\0') --chars;
            machineGuid.assign(buf, chars);
        }
        else
        {
            guidErr = KX_WSTR(L"读 MachineGuid 失败: ") + std::to_wstring(r);
        }
    }
    if (TrimW(machineGuid).empty())
    {
        outErr = guidErr.empty() ? KX_WSTR(L"MachineGuid 为空") : guidErr;
        return false;
    }

    std::wstring board = WmiFirstValue(KX_WSTR(L"SELECT SerialNumber FROM Win32_BaseBoard"), KX_WSTR(L"SerialNumber"));
    std::wstring disk = WmiFirstValue(KX_WSTR(L"SELECT SerialNumber FROM Win32_DiskDrive"), KX_WSTR(L"SerialNumber"));
    std::wstring cpu = WmiFirstValue(KX_WSTR(L"SELECT ProcessorId FROM Win32_Processor"), KX_WSTR(L"ProcessorId"));

    auto normPart = [](const std::wstring& v) -> std::wstring {
        std::wstring t = TrimW(v);
        return t.empty() ? KX_WSTR(L"N/A") : t;
    };
    std::wstring raw = KX_WSTR(L"MG=") + machineGuid + KX_WSTR(L"|MB=") + normPart(board) + KX_WSTR(L"|DS=") + normPart(disk) + KX_WSTR(L"|CP=") + normPart(cpu);
    std::string rawUtf8 = Utf8(raw);
    unsigned char hash[32];
    if (!Sha256(rawUtf8.data(), rawUtf8.size(), hash))
    {
        outErr = KX_WSTR(L"指纹采集异常: SHA256 失败");
        return false;
    }
    outFp = Utf16(HexUpper(hash, 4));
    return true;
}

bool GetFingerprintCached(std::wstring& fp, std::wstring& err)
{
    if (!g_fp8.empty())
    {
        fp = g_fp8;
        err = g_fpError;
        return true;
    }
    std::wstring outFp, outErr;
    bool ok = CollectFingerprint(outFp, outErr);
    if (ok)
    {
        g_fp8 = outFp;
        g_fpError.clear();
        fp = g_fp8;
        err.clear();
        return true;
    }
    g_fpError = outErr;
    err = outErr;
    return false;
}

// ============================================================================
// 状态机
// ============================================================================

std::wstring RuntimeReason(const wchar_t* s)
{
    return std::wstring(s ? s : L"");
}

// 手工控制流平坦化（switch 状态机 + 不透明谓词）：判定顺序不再是一条可见的 if 链。
__declspec(noinline) bool StateAllowedLocked()
{
    volatile int st = 0;
    int result = 0;
    int loops = 0;
    while (st != 4 && loops++ < 16)
    {
        switch (st)
        {
        case 0:
            if (!OpaqueAlwaysTrue()) return false;
            st = (g_state == 2) ? 3 : 1;
            if (st == 3) result = 1;
            break;
        case 1:
            st = (g_state == 1 && g_hasTrialExpiry) ? 2 : 4;
            break;
        case 2:
            result = TodayDaysLocal() <= g_trialExpiryDay ? 1 : 0;
            st = 4;
            break;
        case 3:
            st = 4;
            break;
        default:
            st = 4;
            break;
        }
    }
    return result != 0;
}

bool UpdateWaterMarkLocked(bool& rolledBack)
{
    rolledBack = false;
    long long nowMin = DtMinutes(NowLocal());
    long long hwm = LLONG_MIN;

    long long v = 0;
    if (ParseWaterMark(g_builtOn, v)) hwm = (std::max)(hwm, v);
    long long exeM = ExeMtimeMinutes();
    if (exeM != LLONG_MIN) hwm = (std::max)(hwm, exeM);

    long long iniMark = 0;
    std::wstring watermark;
    IniReadStatus st = IniReadValue(g_iniPath, KX_WSTR(L"License"), KX_WSTR(L"WaterMark"), watermark);
    if (st == INI_FOUND && ParseWaterMark(watermark, iniMark)) hwm = (std::max)(hwm, iniMark);

    long long regMark = 0;
    if (ParseWaterMark(RegReadWaterMark(), regMark)) hwm = (std::max)(hwm, regMark);

    if (hwm == LLONG_MIN)
    {
        // 三处都缺位时下限退化为当前时间（旧实现对 MinValue 的比较永不回拨）
        hwm = nowMin;
    }
    if (nowMin < hwm - kRollbackToleranceMinutes)
    {
        rolledBack = true;
        return true;
    }

    long long mark = (std::max)(nowMin, hwm);
    std::wstring markStr = FormatMinutes(mark);
    IniWriteValue(g_iniPath, KX_WSTR(L"License"), KX_WSTR(L"WaterMark"), markStr);
    RegWriteWaterMark(markStr);
    return false;
}

void RefreshCoreLocked()
{
    g_reason.clear();
    g_state = 0;
    g_hasTrialExpiry = false;
    g_trialExpiryDay = 0;

    std::wstring fp, fpErr;
    if (!GetFingerprintCached(fp, fpErr))
    {
        g_state = 4; // FingerprintError
        g_reason = fpErr;
        return;
    }

    std::wstring storedFp, storedCode;
    IniReadStatus fpSt = IniReadValue(g_iniPath, KX_WSTR(L"License"), KX_WSTR(L"Fingerprint"), storedFp);
    IniReadStatus codeSt = IniReadValue(g_iniPath, KX_WSTR(L"License"), KX_WSTR(L"LicenseCode"), storedCode);
    if (codeSt != INI_FOUND || storedCode.empty())
    {
        g_state = 0;
        g_reason = (fpSt == INI_MISSING)
            ? (KX_WSTR(L"授权记录文件缺失（") + g_iniPath + KX_WSTR(L"）"))
            : KX_WSTR(L"无激活记录");
        return;
    }
    if (fpSt != INI_FOUND || storedFp != fp)
    {
        g_state = 4;
        g_reason = KX_WSTR(L"激活记录与本机指纹不符（目录克隆或硬件变化）");
        return;
    }

    unsigned char payload[16];
    unsigned char sig[64];
    if (!DecodeActivationCode(Utf8(storedCode), payload, sig) || !EcdsaVerifyP256(payload, 16, sig, 64))
    {
        g_state = 0;
        g_reason = KX_WSTR(L"激活码无效（验签不通过）");
        return;
    }

    unsigned short productId = (unsigned short)((payload[14] << 8) | payload[15]);
    unsigned char type = payload[8];
    unsigned char days = payload[9];
    if (type != kTypePermanent && type != kTypeTrial)
    {
        g_state = 0;
        g_reason = KX_WSTR(L"激活码 payload 非法");
        return;
    }
    unsigned int startDays = (unsigned int)(payload[10] | (payload[11] << 8) | (payload[12] << 16) | (payload[13] << 24));

    if (productId != g_productId)
    {
        g_state = 0;
        g_reason = KX_WSTR(L"该激活码属于 ") + ProductName(productId) + KX_WSTR(L"，不能用于 ") + ProductName(g_productId);
        return;
    }

    std::string myFp4 = HexUpper(payload, 4);
    std::wstring fpFirst8 = fp.substr(0, fp.size() < 8 ? fp.size() : 8);
    if (!EqualsNoCaseA(myFp4, Utf8(fpFirst8)))
    {
        g_state = 4; // FingerprintError
        g_reason = KX_WSTR(L"激活码签发指纹与本机不符");
        return;
    }

    if (type == kTypePermanent)
    {
        g_state = 2; // Permanent
    }
    else
    {
        if (days < 1 || days > 255)
        {
            g_state = 0;
            g_reason = KX_WSTR(L"试用天数非法");
            return;
        }
        long long epochDay = DaysFromCivil(2020, 1, 1);
        long long expiryDay = epochDay + (long long)startDays + (long long)days;
        long long today = TodayDaysLocal();
        if (today > expiryDay)
        {
            g_state = 3; // Expired
            g_reason = KX_WSTR(L"试用已于 ") + FormatDateDay(expiryDay) + KX_WSTR(L" 到期");
            g_trialExpiryDay = expiryDay;
            g_hasTrialExpiry = true;
        }
        else
        {
            g_state = 1; // Trial
            g_trialExpiryDay = expiryDay;
            g_hasTrialExpiry = true;
        }
    }

    bool rolledBack = false;
    UpdateWaterMarkLocked(rolledBack);
    if (rolledBack && g_state == 1)
    {
        g_state = 3; // Expired
        g_reason = KX_WSTR(L"检测到系统时钟回拨，试用授权已按过期处理");
    }
}

// ============================================================================
// 版本水位（防降级：记录历史运行过的最高版本，低于它直接判过期）
// ============================================================================

bool ReadExeVersionString(std::wstring& out)
{
    EnsureExePaths();
    out.clear();
    DWORD dummy = 0;
    DWORD size = GetFileVersionInfoSizeW(g_exePath.c_str(), &dummy);
    if (size == 0) return false;
    std::vector<unsigned char> buf(size);
    if (!GetFileVersionInfoW(g_exePath.c_str(), 0, size, buf.data())) return false;
    VS_FIXEDFILEINFO* fi = nullptr;
    UINT len = 0;
    if (!VerQueryValueW(buf.data(), KX_WSTR(L"\\").c_str(), (void**)&fi, &len) ||
        !fi || len < sizeof(VS_FIXEDFILEINFO))
        return false;
    unsigned major = HIWORD(fi->dwFileVersionMS);
    unsigned minor = LOWORD(fi->dwFileVersionMS);
    unsigned build = HIWORD(fi->dwFileVersionLS);
    if (major == 0 && minor == 0 && build == 0) return false;
    wchar_t s[64];
    swprintf_s(s, L"%u.%u.%u", major, minor, build);
    out = s;
    return true;
}

bool ParseVersionTriple(const std::wstring& s, int v[3])
{
    v[0] = v[1] = v[2] = 0;
    std::wstring t = TrimW(s);
    return swscanf_s(t.c_str(), L"%d.%d.%d", &v[0], &v[1], &v[2]) == 3;
}

int CompareVersionTriple(const int a[3], const int b[3])
{
    for (int i = 0; i < 3; ++i)
        if (a[i] != b[i]) return a[i] < b[i] ? -1 : 1;
    return 0;
}

std::wstring RegReadNamedValue(const std::wstring& valueName)
{
    HKEY h = nullptr;
    if (RegOpenKeyExW(HKEY_CURRENT_USER, g_regRoot.c_str(), 0, KEY_READ, &h) != ERROR_SUCCESS) return std::wstring();
    wchar_t buf[256];
    DWORD size = sizeof(buf);
    DWORD type = 0;
    LONG r = RegQueryValueExW(h, valueName.c_str(), nullptr, &type, (LPBYTE)buf, &size);
    RegCloseKey(h);
    if (r != ERROR_SUCCESS || (type != REG_SZ && type != REG_EXPAND_SZ)) return std::wstring();
    size_t chars = size / sizeof(wchar_t);
    if (chars > 0 && buf[chars - 1] == L'\0') --chars;
    return std::wstring(buf, chars);
}

void RegWriteNamedValue(const std::wstring& valueName, const std::wstring& value)
{
    HKEY h = nullptr;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, g_regRoot.c_str(), 0, nullptr, 0, KEY_SET_VALUE, nullptr, &h, nullptr) != ERROR_SUCCESS)
        return;
    RegSetValueExW(h, valueName.c_str(), 0, REG_SZ, (const BYTE*)value.c_str(),
        (DWORD)((value.size() + 1) * sizeof(wchar_t)));
    RegCloseKey(h);
}

// 版本水位：ini [License] MaxVersion + 注册表 MaxVersion 取高值；当前版本低于高值 → 视为降级（Expired）。
// 只增不减；ClearActivation 不清水位（清激活不能把版本水位一起清零，否则可借降级回旧版）。
void EnforceVersionWatermarkLocked()
{
    std::wstring cur;
    if (!ReadExeVersionString(cur)) return;
    int curV[3];
    if (!ParseVersionTriple(cur, curV)) return;

    std::wstring iniMark;
    if (IniReadValue(g_iniPath, KX_WSTR(L"License"), KX_WSTR(L"MaxVersion"), iniMark) != INI_FOUND)
        iniMark.clear();
    std::wstring regMark = RegReadNamedValue(KX_WSTR(L"MaxVersion"));

    int maxV[3] = { 0, 0, 0 };
    bool hasMax = false;
    int t[3];
    if (ParseVersionTriple(iniMark, t) && (!hasMax || CompareVersionTriple(t, maxV) > 0))
    {
        memcpy(maxV, t, sizeof(maxV));
        hasMax = true;
    }
    if (ParseVersionTriple(regMark, t) && (!hasMax || CompareVersionTriple(t, maxV) > 0))
    {
        memcpy(maxV, t, sizeof(maxV));
        hasMax = true;
    }

    if (hasMax && CompareVersionTriple(curV, maxV) < 0)
    {
        wchar_t maxStr[64];
        swprintf_s(maxStr, L"%d.%d.%d", maxV[0], maxV[1], maxV[2]);
        g_state = 3; // Expired
        g_reason = KX_WSTR(L"检测到程序版本回退（当前 ") + cur + KX_WSTR(L"，历史最高 ") + maxStr
            + KX_WSTR(L"），已按过期处理");
        return;
    }
    if (!hasMax || CompareVersionTriple(curV, maxV) > 0)
    {
        IniWriteValue(g_iniPath, KX_WSTR(L"License"), KX_WSTR(L"MaxVersion"), cur);
        RegWriteNamedValue(KX_WSTR(L"MaxVersion"), cur);
    }
}

// ============================================================================
// 自校验（integrity.dat 清单签名 + 文件哈希 + 自身代码页比对）与反调试（仅 KX_RELEASE_GUARD）
// ============================================================================

#ifdef KX_RELEASE_GUARD

typedef LONG (NTAPI *NtQueryInformationProcessFn)(HANDLE, ULONG, PVOID, ULONG, PULONG);
typedef LONG (NTAPI *NtQuerySystemInformationFn)(ULONG, PVOID, ULONG, PULONG);

__declspec(noinline) bool DebuggerDetected()
{
    if (IsDebuggerPresent()) return true;
    BOOL remote = FALSE;
    if (CheckRemoteDebuggerPresent(GetCurrentProcess(), &remote) && remote) return true;

    std::wstring ntdllName = KX_WSTR(L"ntdll.dll");
    HMODULE ntdll = GetModuleHandleW(ntdllName.c_str());
    if (ntdll)
    {
        std::string ntQueryName = KX_STR("NtQueryInformationProcess");
        NtQueryInformationProcessFn fn =
            (NtQueryInformationProcessFn)GetProcAddress(ntdll, ntQueryName.c_str());
        if (fn)
        {
            DWORD_PTR debugPort = 0;
            ULONG retLen = 0;
            if (fn(GetCurrentProcess(), 7 /*ProcessDebugPort*/, &debugPort, (ULONG)sizeof(debugPort), &retLen) == 0 &&
                debugPort != 0)
                return true;
            HANDLE debugObj = nullptr;
            if (fn(GetCurrentProcess(), 30 /*ProcessDebugObjectHandle*/, &debugObj, (ULONG)sizeof(debugObj), &retLen) == 0 &&
                debugObj != nullptr)
                return true;
            DWORD debugFlags = 1;
            if (fn(GetCurrentProcess(), 31 /*ProcessDebugFlags*/, &debugFlags, (ULONG)sizeof(debugFlags), &retLen) == 0 &&
                debugFlags == 0)
                return true;
        }

        // 内核调试器（SystemKernelDebuggerInformation = 35）
        std::string qsiName = KX_STR("NtQuerySystemInformation");
        NtQuerySystemInformationFn qsi =
            (NtQuerySystemInformationFn)GetProcAddress(ntdll, qsiName.c_str());
        if (qsi)
        {
            struct KxKernelDebugInfo { unsigned char enabled; unsigned char notPresent; } kdbg = { 0, 0 };
            ULONG ret = 0;
            if (qsi(35, &kdbg, (ULONG)sizeof(kdbg), &ret) == 0 && kdbg.enabled && !kdbg.notPresent)
                return true;
        }
    }

    // PEB.BeingDebugged / PEB.NtGlobalFlag（x64：PEB 在 gs:[0x60]，NtGlobalFlag 偏移 0xBC）
    const unsigned char* peb = (const unsigned char*)(uintptr_t)__readgsqword(0x60);
    if (peb)
    {
        if (peb[2] != 0) return true;
        // 只认调试堆标志位（FLG_HEAP_ENABLE_TAIL_CHECK/FREE_CHECK/VALIDATE_PARAMETERS = 0x70）；
        // 机器上其它 gflags（如 0x4000，现场/开发机常见）不应误报成调试器。
        DWORD ntGlobalFlag = *(const DWORD*)(peb + 0xBC);
        if ((ntGlobalFlag & 0x70u) != 0) return true;
    }

    // 硬件断点：Dr0~Dr3 有值 = 已下断点。
    // 【V0.0.128 补强】再查 Dr7 的使能位——调试器可以"下了断点但当前不在断点上"
    //   （Dr0~Dr3 清零、Dr7 的 L0~L3/G0~G3 使能位仍置位），只查寄存器值会漏判。
    alignas(16) CONTEXT ctx;
    memset(&ctx, 0, sizeof(ctx));
    ctx.ContextFlags = CONTEXT_DEBUG_REGISTERS;
    if (GetThreadContext(GetCurrentThread(), &ctx))
    {
        if (ctx.Dr0 || ctx.Dr1 || ctx.Dr2 || ctx.Dr3) return true;
        // Dr7 使能位：bit0-3 = 本地 Dr0-Dr3，bit8-11 = 全局 Dr0-Dr3，bit16-17 = LE/GE
        unsigned long long dr7 = (unsigned long long)ctx.Dr7;
        if ((dr7 & 0x0FULL) != 0) return true;              // 本地断点使能
        if ((dr7 & 0xF00ULL) != 0) return true;              // 全局断点使能
        if ((dr7 & 0x30000ULL) != 0) return true;            // LE/GE 精确/全局单步
    }

    // 明确的调试/注入工具模块（保守清单，避免杀软/系统组件误报）
    if (GetModuleHandleW(KX_WSTR(L"frida-agent.dll").c_str()) != nullptr) return true;
    if (GetModuleHandleW(KX_WSTR(L"frida-agent-64.dll").c_str()) != nullptr) return true;
    if (GetModuleHandleW(KX_WSTR(L"frida-gadget.dll").c_str()) != nullptr) return true;
    if (GetModuleHandleW(KX_WSTR(L"SbieDll.dll").c_str()) != nullptr) return true;
    return false;
}

// 线程隐身（V0.0.128 补强②：NtSetInformationThread(ThreadHideFromDebugger)）
// -----------------------------------------------------------------------
// 作用：把**当前线程**从调试器的线程枚举里隐藏。调试器附加后看不到本线程，
//   就无法"挂上线程下断点/改寄存器"做动态补丁——把动态补丁的成本从
//   "能附加就行"抬到"必须换别的注入手段"。
// 失败无所谓（老系统无此 API）：它是加固，不是唯一防线。
// 只在 ReleaseGuard（发布态）下启用——Debug 构建要留给开发调试用。
__declspec(noinline) void HideCurrentThreadFromDebugger()
{
    typedef LONG (NTAPI *NtSetInformationThreadFn)(HANDLE, ULONG, PVOID, ULONG);
    std::wstring ntdllName = KX_WSTR(L"ntdll.dll");
    HMODULE ntdll = GetModuleHandleW(ntdllName.c_str());
    if (!ntdll) return;
    std::string ntSetName = KX_STR("NtSetInformationThread");
    NtSetInformationThreadFn fn =
        (NtSetInformationThreadFn)GetProcAddress(ntdll, ntSetName.c_str());
    if (!fn) return;
    ULONG hide = 1;   // ThreadHideFromDebugger = 0x11
    fn(GetCurrentThread(), 0x11 /*ThreadHideFromDebugger*/, &hide, sizeof(hide));
}

__declspec(noinline) bool CheckIntegrityFresh();

__declspec(noinline) bool CheckIntegrityFresh()
{
    EnsureExePaths();
    std::vector<unsigned char> bytes;
    if (!ReadFileBytes(g_exeDir + KX_WSTR(L"\\integrity.dat"), bytes) || bytes.size() < 32) return false;

    // 找 "\nSIG " 行：签名覆盖其前全部字节（含前一行换行）
    std::string content((const char*)bytes.data(), bytes.size());
    size_t sigPos = content.rfind(KX_STR("\nSIG "));
    if (sigPos == std::string::npos)
    {
        if (content.compare(0, 4, KX_STR("SIG ")) == 0) sigPos = (size_t)-1;
        else return false;
    }
    size_t unsignedEnd = (sigPos == std::string::npos) ? 0 : sigPos + 1;
    size_t b64Start = (sigPos == std::string::npos) ? 4 : sigPos + 5; // 跳过 "\nSIG "
    std::string b64 = content.substr(b64Start);
    while (!b64.empty() && (b64.back() == '\r' || b64.back() == '\n' || b64.back() == ' ' || b64.back() == '\t'))
        b64.pop_back();
    unsigned char sig[128];
    DWORD sigLen = (DWORD)sizeof(sig);
    if (!CryptStringToBinaryA(b64.c_str(), (DWORD)b64.size(), CRYPT_STRING_BASE64, sig, &sigLen, nullptr, nullptr))
        return false;
    if (sigLen != 64) return false;
    if (!EcdsaVerifyIntegrityP256(bytes.data(), unsignedEnd, sig, 64)) return false;

    // 当前进程 exe 的文件名（用于判断清单里的 VERSION 行该不该与它比对：
    // 生产入口 RFIDPostPro.exe 在清单里 → 必须一致；测试/诊断入口（Tests.exe）不在清单里 → 跳过版本比对）
    std::wstring exePathW;
    {
        wchar_t exeBuf[1024];
        DWORD exeN = GetModuleFileNameW(nullptr, exeBuf, (DWORD)(sizeof(exeBuf) / sizeof(exeBuf[0])));
        if (exeN > 0 && exeN < (DWORD)(sizeof(exeBuf) / sizeof(exeBuf[0]))) exePathW.assign(exeBuf, exeN);
    }
    std::wstring exeBaseW = exePathW;
    size_t lastSep = exeBaseW.find_last_of(L"\\/");
    if (lastSep != std::wstring::npos) exeBaseW = exeBaseW.substr(lastSep + 1);
    std::string exeBaseA = Utf8(exeBaseW);

    // 校验条目（可选 VERSION 行：防「旧清单配新文件」；KX_INTEGRITY_REQUIRE_VERSION 下必须存在）
    std::string unsignedPart((const char*)bytes.data(), unsignedEnd);
    size_t lineStart = 0;
    int entries = 0;
    bool first = true;
    bool hasVersionLine = false;
    bool exeProtected = false;
    std::string versionLine;
    while (lineStart < unsignedPart.size())
    {
        size_t lineEnd = unsignedPart.find('\n', lineStart);
        if (lineEnd == std::string::npos) lineEnd = unsignedPart.size();
        std::string line = unsignedPart.substr(lineStart, lineEnd - lineStart);
        while (!line.empty() && (line.back() == '\r' || line.back() == ' ')) line.pop_back();
        lineStart = lineEnd + 1;
        if (first)
        {
            first = false;
            if (line != KX_STR(KX_INTEGRITY_HEADER)) return false;
            continue;
        }
        if (line.empty()) continue;
        if (line.compare(0, 8, KX_STR("VERSION ")) == 0)
        {
            hasVersionLine = true;
            versionLine = line.substr(8);
            continue;
        }
        if (line.size() < 64 + 3) return false;
        std::string hex = line.substr(0, 64);
        if (line[64] != ' ' || line[65] != ' ') return false;
        std::string name = line.substr(66);
        if (name.empty()) return false;
        if (name[0] == '\\' || name[0] == '/' || name[0] == ':') return false;
        // 拒绝路径穿越：允许子目录相对路径（如 x64\SQLite.Interop.dll），拒绝 .. / :
        if (name.find("..") != std::string::npos || name.find(':') != std::string::npos) return false;
        if (!exeBaseA.empty() && EqualsNoCaseA(name, exeBaseA)) exeProtected = true;
        std::vector<unsigned char> fb;
        std::wstring wname = Utf16(name);
        if (!ReadFileBytes(g_exeDir + L"\\" + wname, fb)) return false;
        unsigned char fh[32];
        if (!Sha256(fb.data(), fb.size(), fh)) return false;
        if (!EqualsNoCaseA(HexUpper(fh, 32), hex)) return false;
        ++entries;
    }
    if (entries <= 0) return false;

    std::wstring curVer;
    bool hasCurVer = ReadExeVersionString(curVer);
    if (hasVersionLine && exeProtected)
    {
        if (!hasCurVer) return false;
        if (!EqualsNoCaseA(versionLine, Utf8(curVer))) return false;
    }
#ifdef KX_INTEGRITY_REQUIRE_VERSION
    if (!hasVersionLine) return false;
#endif
    return true;
}

void SoftFailDelay()
{
    ULONGLONG now = GetTickCount64();
    if (g_lastTamperTick == 0 || now - g_lastTamperTick > 30000ULL)
    {
        g_lastTamperTick = now;
        Sleep(200 + (GetTickCount() % 601)); // 200..800ms
    }
}

bool EnsureIntegrity(bool force);

// 模块代码段 + 函数入口完整性（P0）：
//   一次读入磁盘上的 KxSecurityNative.dll，既比对整段 .text（防运行期内存 patch /
//   inline hook），又比对全部导出入口 + 关键内部函数入口前 32 字节（防只改某个函数
//   返回 true 的单点绕过）。磁盘文件本身的哈希/签名由 CheckIntegrityFresh 负责。
__declspec(noinline) bool CheckModuleCodeIntact()
{
    HMODULE mod = nullptr;
    if (!GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
            (LPCWSTR)(uintptr_t)&KxLicCheckFeature, &mod) || !mod)
        return false;
    wchar_t path[1024];
    DWORD n = GetModuleFileNameW(mod, path, (DWORD)(sizeof(path) / sizeof(path[0])));
    if (n == 0 || n >= (DWORD)(sizeof(path) / sizeof(path[0]))) return false;

    std::vector<unsigned char> file;
    if (!ReadFileBytes(path, file) || file.size() < 0x100) return false;
    if (file[0] != 'M' || file[1] != 'Z') return false;
    DWORD e_lfanew = *(const DWORD*)(file.data() + 0x3C);
    if ((size_t)e_lfanew + 24 + 2 > file.size()) return false;
    if (memcmp(file.data() + e_lfanew, "PE\0\0", 4) != 0) return false;
    unsigned short numSections = *(const unsigned short*)(file.data() + e_lfanew + 6);
    unsigned short optSize = *(const unsigned short*)(file.data() + e_lfanew + 20);
    size_t secStart = (size_t)e_lfanew + 24 + optSize;

    // 1) 整段 .text 磁盘 vs 内存逐字节比对（加载器只修重定位/IAT 节，.text 应一致）
    bool textFound = false;
    for (unsigned short i = 0; i < numSections; ++i)
    {
        size_t s = secStart + (size_t)i * 40;
        if (s + 40 > file.size()) return false;
        if (memcmp(file.data() + s, ".text", 5) != 0) continue;
        textFound = true;
        DWORD virtualSize = *(const DWORD*)(file.data() + s + 8);
        DWORD virtualAddr = *(const DWORD*)(file.data() + s + 12);
        DWORD rawSize = *(const DWORD*)(file.data() + s + 16);
        DWORD rawPtr = *(const DWORD*)(file.data() + s + 20);
        DWORD span = virtualSize < rawSize ? virtualSize : rawSize;
        if (span == 0 || (size_t)rawPtr + span > file.size()) return false;
        const unsigned char* mem = (const unsigned char*)mod + virtualAddr;
        const unsigned char* disk = file.data() + rawPtr;
        unsigned char diff = 0;
        for (DWORD k = 0; k < span; ++k) diff |= (unsigned char)(disk[k] ^ mem[k]);
        if (diff != 0) return false;
    }
    if (!textFound) return false;

    // 2) 全部导出入口 + 关键内部函数入口前 32 字节与磁盘同位置比对
    const void* guardedFns[] = {
        (const void*)&KxLicInit, (const void*)&KxLicRefresh, (const void*)&KxLicGetState,
        (const void*)&KxLicGetTrialExpiry, (const void*)&KxLicGetFingerprint,
        (const void*)&KxLicGetCpuSerial, (const void*)&KxLicNewChallenge,
        (const void*)&KxLicBuildDeviceCodeFor, (const void*)&KxLicGetDeviceCodePrefix,
        (const void*)&KxLicGetProductName, (const void*)&KxLicTryActivate,
        (const void*)&KxLicClearActivation, (const void*)&KxLicIsAllowed,
        (const void*)&::KxLicIssueGrant, (const void*)&::KxLicVerifyGrant,
        (const void*)&KxLicCheckFeature, (const void*)&KxLicSelfCheck,
        (const void*)&KxLicMesRender, (const void*)&KxLicMesAppendLineEnding,
        (const void*)&KxLicMesClassifyReply, (const void*)&KxLicMesParseEcho,
        (const void*)&KxLicChecksum, (const void*)&KxLicFrameParse,
        (const void*)&KxLicFrameBuild, (const void*)&KxLicTagClassify,
        (const void*)&KxLicTagParse,
        (const void*)&DebuggerDetected, (const void*)&SoftFailDelay,
        (const void*)&CheckIntegrityFresh, (const void*)&EnsureIntegrity,
        (const void*)&CheckModuleCodeIntact, (const void*)&EcdsaVerifyIntegrityP256
    };
    const int checkLen = 32;
    for (size_t f = 0; f < sizeof(guardedFns) / sizeof(guardedFns[0]); ++f)
    {
        const void* fn = guardedFns[f];
        if (!fn) return false;
        size_t rva = (size_t)((const unsigned char*)fn - (const unsigned char*)mod);
        bool hit = false;
        for (unsigned short i = 0; i < numSections; ++i)
        {
            size_t s = secStart + (size_t)i * 40;
            if (s + 40 > file.size()) return false;
            DWORD virtualSize = *(const DWORD*)(file.data() + s + 8);
            DWORD virtualAddr = *(const DWORD*)(file.data() + s + 12);
            DWORD rawSize = *(const DWORD*)(file.data() + s + 16);
            DWORD rawPtr = *(const DWORD*)(file.data() + s + 20);
            DWORD span = virtualSize > rawSize ? virtualSize : rawSize;
            if (rva < (size_t)virtualAddr || rva >= (size_t)virtualAddr + span) continue;
            DWORD inSec = (DWORD)(rva - virtualAddr);
            if (inSec + (DWORD)checkLen > rawSize) return false;
            size_t off = (size_t)rawPtr + inSec;
            if (off + checkLen > file.size()) return false;
            const unsigned char* disk = file.data() + off;
            const unsigned char* mem = (const unsigned char*)fn;
            unsigned char diff = 0;
            for (int k = 0; k < checkLen; ++k) diff |= (unsigned char)(disk[k] ^ mem[k]);
            if (diff != 0) return false;
            hit = true;
            break;
        }
        if (!hit) return false;
    }
    return true;
}

#endif // KX_RELEASE_GUARD

__declspec(noinline) bool EnsureIntegrity(bool force)
{
#ifdef KX_RELEASE_GUARD
    ULONGLONG now = GetTickCount64();
    if (!force && g_integrityChecked && now - g_integrityTick < g_integrityInterval)
        return g_integrityOk;
    // 不设粘滞失败：杀软短暂占用/读盘抖动造成的失败允许下次 Refresh/随机窗口重试恢复
    //（篡改态的签名/哈希校验本身不会因重试通过；安全不降级，只避免工业现场误锁死）。
    bool ok = CheckIntegrityFresh() && CheckModuleCodeIntact();
    g_integrityOk = ok;
    g_integrityChecked = true;
    g_integrityTick = now;
    // 自校验窗口随机化（15~60 秒）：不让攻击者摸清固定检查节拍后替换文件
    unsigned long long seed = now ^ ((unsigned long long)GetCurrentProcessId() << 16)
        ^ EnsureGuardEpoch() ^ (unsigned long long)(uintptr_t)&now;
    g_integrityInterval = 15000ULL + (seed % 45000ULL);
    return ok;
#else
    (void)force;
    return true;
#endif
}

// 守卫宏（P0）：原 GuardOk 是单一 noinline 函数，patch 它一个入口即可让全部导出失效。
// 改为每个导出入口直接展开校验（OpaqueAlwaysTrue + 反调试 + 完整性），没有统一可 patch
// 的集中入口；反调试与完整性函数入口本身也在 CheckModuleCodeIntact 名单内。
#ifdef KX_RELEASE_GUARD
#define KX_GUARD_CHECK(forceIntegrity) \
    (OpaqueAlwaysTrue() && !DebuggerDetected() && EnsureIntegrity(forceIntegrity))
#else
#define KX_GUARD_CHECK(forceIntegrity) (true)
#endif

// 放行票据两个导出的**外部链接**声明（V0.0.128 加固补强①）：
// 实现位于下方导出区（必须在 namespace 外——导出函数需外部链接），
// 而匿名 namespace 内的 CheckModuleCodeIntact 守卫名单要取它们的入口地址，
// 故在此先声明；名单里用 :: 限定名引用，避免被解析成 namespace 内部符号。
int __stdcall KxLicIssueGrant(unsigned long long nonce, unsigned char* outToken, int tokenCap);
int __stdcall KxLicVerifyGrant(unsigned long long nonce, const unsigned char* inToken, int tokenLen);

} // namespace

// ============================================================================
// 导出
// ============================================================================

int __stdcall KxLicInit(const wchar_t* stateIniPath, const wchar_t* regRoot,
                        unsigned short productId, const wchar_t* builtOn)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    EnsureExePaths();
    std::wstring p = (stateIniPath && stateIniPath[0]) ? std::wstring(stateIniPath) : DefaultIniPath();
    std::wstring r = (regRoot && regRoot[0]) ? std::wstring(regRoot) : KX_WSTR(L"Software\\HuaJiVision\\License");
    std::wstring b = (builtOn && builtOn[0]) ? std::wstring(builtOn) : KX_WSTR(L"2026-11-04 00:00");

    bool changed = (p != g_iniPath) || (r != g_regRoot) || (productId != g_productId) || (b != g_builtOn);
    g_iniPath = p;
    g_regRoot = r;
    g_productId = productId;
    g_builtOn = b;
    EnsureGuardEpoch();
#ifdef KX_RELEASE_GUARD
    // 线程隐身（V0.0.128 补强②）：只在发布态启用，Debug 构建留给开发调试。
    HideCurrentThreadFromDebugger();
#endif
    if (changed)
    {
        g_state = 0;
        g_reason.clear();
        g_hasTrialExpiry = false;
        g_trialExpiryDay = 0;
        g_integrityChecked = false;
        g_integrityOk = false;
        g_integrityTick = 0;
    }
    return KXLIC_OK;
}

int __stdcall KxLicRefresh(void)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (g_iniPath.empty()) KxLicInit(nullptr, nullptr, kProdHuaJi, nullptr);
    RefreshCoreLocked();
    EnforceVersionWatermarkLocked();
    return KXLIC_OK;
}

int __stdcall KxLicGetState(int* state, int* trialDaysLeft, wchar_t* reason, int reasonCap)
{
    if (state) *state = 0;
    if (trialDaysLeft) *trialDaysLeft = 0;
    if (reason && reasonCap > 0) reason[0] = L'\0';
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (state) *state = g_state;
    if (trialDaysLeft)
    {
        int left = 0;
        if (g_state == 1 && g_hasTrialExpiry)
        {
            long long diff = g_trialExpiryDay - TodayDaysLocal();
            left = diff > 0 ? (int)diff : 0;
        }
        *trialDaysLeft = left;
    }
    CopyW(g_reason, reason, reasonCap);
    return KXLIC_OK;
}

int __stdcall KxLicGetTrialExpiry(wchar_t* yyyyMmDd, int cap)
{
    if (yyyyMmDd && cap > 0) yyyyMmDd[0] = L'\0';
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!yyyyMmDd || cap <= 0) return KXLIC_ERR_INVALID_ARG;
    if (!g_hasTrialExpiry) { yyyyMmDd[0] = L'\0'; return KXLIC_OK; }
    CopyW(FormatDateDay(g_trialExpiryDay), yyyyMmDd, cap);
    return KXLIC_OK;
}

int __stdcall KxLicGetFingerprint(char* fp8Hex, int cap, wchar_t* err, int errCap)
{
    if (!KX_GUARD_CHECK(false))
    {
        if (fp8Hex && cap > 0) fp8Hex[0] = '\0';
        if (err && errCap > 0) err[0] = L'\0';
        return KXLIC_ERR_INTEGRITY;
    }
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!fp8Hex || cap <= 0) return KXLIC_ERR_INVALID_ARG;
    std::wstring fp, werr;
    if (!GetFingerprintCached(fp, werr))
    {
        fp8Hex[0] = '\0';
        CopyW(werr, err, errCap);
        return KXLIC_ERR_INTERNAL;
    }
    CopyA(Utf8(fp), fp8Hex, cap);
    if (err && errCap > 0) err[0] = L'\0';
    return KXLIC_OK;
}

int __stdcall KxLicGetCpuSerial(wchar_t* out, int cap)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!out || cap <= 0) return KXLIC_ERR_INVALID_ARG;
    std::wstring cpu = WmiFirstValue(KX_WSTR(L"SELECT ProcessorId FROM Win32_Processor"), KX_WSTR(L"ProcessorId"));
    if (cpu.empty()) { out[0] = L'\0'; return KXLIC_ERR_INTERNAL; }
    CopyW(cpu, out, cap);
    return KXLIC_OK;
}

int __stdcall KxLicNewChallenge(char* ch8Hex, int cap)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!ch8Hex || cap <= 0) return KXLIC_ERR_INVALID_ARG;
    std::wstring fp, werr;
    GetFingerprintCached(fp, werr); // 失败时按空指纹派生（与旧版一致）
    std::string fp8 = Utf8(fp);
    SYSTEMTIME st;
    GetSystemTime(&st);
    long long utcToday = DaysFromCivil(st.wYear, (unsigned)st.wMonth, (unsigned)st.wDay);
    long long epoch = DaysFromCivil(2026, 1, 1);
    long long era = (utcToday - epoch) / kChallengeEraDays;
    if (era < 0) era = 0;
    std::string raw = KX_STR("FPR=") + fp8 + KX_STR("|ERA|") + std::to_string(era);
    unsigned char h[32];
    if (!Sha256(raw.data(), raw.size(), h)) return KXLIC_ERR_INTERNAL;
    CopyA(HexUpper(h, 4), ch8Hex, cap);
    return KXLIC_OK;
}

int __stdcall KxLicBuildDeviceCodeFor(unsigned short productId, const char* fp8Hex,
                                     const char* challenge8Hex, char* out, int cap)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!out || cap <= 0) return KXLIC_ERR_INVALID_ARG;
    std::string fp = fp8Hex ? fp8Hex : "";
    std::string ch = challenge8Hex ? challenge8Hex : "";
    std::string code;
    if (!BuildDeviceCode(productId, fp, ch, code)) return KXLIC_ERR_INVALID_ARG;
    CopyA(code, out, cap);
    return KXLIC_OK;
}

int __stdcall KxLicGetDeviceCodePrefix(unsigned short productId, char* out, int cap)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!out || cap <= 0) return KXLIC_ERR_INVALID_ARG;
    std::string p = DevicePrefix(productId);
    if (p.empty()) { out[0] = '\0'; return KXLIC_ERR_INVALID_ARG; }
    CopyA(p, out, cap);
    return KXLIC_OK;
}

int __stdcall KxLicGetProductName(unsigned short productId, wchar_t* out, int cap)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!out || cap <= 0) return KXLIC_ERR_INVALID_ARG;
    CopyW(ProductName(productId), out, cap);
    return KXLIC_OK;
}

int __stdcall KxLicTryActivate(const char* code, const char* challenge, wchar_t* err, int errCap)
{
    if (err && errCap > 0) err[0] = L'\0';
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (err && errCap > 0) err[0] = L'\0';
    if (g_iniPath.empty()) KxLicInit(nullptr, nullptr, kProdHuaJi, nullptr);

    std::wstring fp, fpErr;
    if (!GetFingerprintCached(fp, fpErr))
    {
        CopyW(KX_WSTR(L"无法获取本机设备指纹：") + fpErr, err, errCap);
        return KXLIC_ERR_FP_MISMATCH;
    }

    std::string codeText = code ? code : "";
    unsigned char payload[16];
    unsigned char sig[64];
    if (!DecodeActivationCode(codeText, payload, sig))
    {
        CopyW(KX_WSTR(L"激活码格式不正确，请完整复制厂商返回的激活码"), err, errCap);
        return KXLIC_ERR_INVALID_CODE;
    }
    if (!EcdsaVerifyP256(payload, 16, sig, 64))
    {
        CopyW(KX_WSTR(L"激活码无效（签名验证不通过），请核对后重新输入"), err, errCap);
        return KXLIC_ERR_INVALID_CODE;
    }
    unsigned char type = payload[8];
    if (type != kTypePermanent && type != kTypeTrial)
    {
        CopyW(KX_WSTR(L"激活码内容非法"), err, errCap);
        return KXLIC_ERR_INVALID_CODE;
    }
    unsigned short productId = (unsigned short)((payload[14] << 8) | payload[15]);
    unsigned char days = payload[9];
    unsigned int startDays = (unsigned int)(payload[10] | (payload[11] << 8) | (payload[12] << 16) | (payload[13] << 24));
    (void)startDays;

    if (productId != g_productId)
    {
        std::wstring msg = KX_WSTR(L"该激活码属于 ") + ProductName(productId) + KX_WSTR(L"，不能用于 ") +
            ProductName(g_productId) + KX_WSTR(L"，请向厂商索取本软件的激活码");
        CopyW(msg, err, errCap);
        return KXLIC_ERR_INVALID_CODE;
    }

    std::string myFp4 = HexUpper(payload, 4);
    std::wstring fpFirst8 = fp.substr(0, fp.size() < 8 ? fp.size() : 8);
    if (!EqualsNoCaseA(myFp4, Utf8(fpFirst8)))
    {
        CopyW(KX_WSTR(L"该激活码不是签给本机的（设备指纹不符），请重新提供设备码"), err, errCap);
        return KXLIC_ERR_FP_MISMATCH;
    }

    std::string chHex = HexUpper(payload + 4, 4);
    std::string curCh = challenge ? challenge : "";
    if (curCh.empty() || !EqualsNoCaseA(chHex, curCh))
    {
        CopyW(KX_WSTR(L"激活码已失效（设备码已刷新），请重新生成设备码发送厂商"), err, errCap);
        return KXLIC_ERR_INVALID_CODE;
    }

    if (type == kTypeTrial && (days < 1 || days > 255))
    {
        CopyW(KX_WSTR(L"激活码试用天数非法"), err, errCap);
        return KXLIC_ERR_INVALID_CODE;
    }

    if (g_iniPath.empty())
    {
        CopyW(KX_WSTR(L"授权状态存储不可用（初始化失败），请联系厂商"), err, errCap);
        return KXLIC_ERR_INTERNAL;
    }
    std::wstring codeW = TrimW(Utf16(codeText));
    IniWriteValue(g_iniPath, KX_WSTR(L"License"), KX_WSTR(L"Fingerprint"), fp);
    IniWriteValue(g_iniPath, KX_WSTR(L"License"), KX_WSTR(L"LicenseCode"), codeW);

    RefreshCoreLocked();
    if (g_state != 2 && g_state != 1)
    {
        CopyW(KX_WSTR(L"激活码写入失败（存储异常），请联系厂商"), err, errCap);
        return KXLIC_ERR_INTERNAL;
    }
    return KXLIC_OK;
}

int __stdcall KxLicClearActivation(void)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    IniWriteValue(g_iniPath, KX_WSTR(L"License"), KX_WSTR(L"Fingerprint"), L"");
    IniWriteValue(g_iniPath, KX_WSTR(L"License"), KX_WSTR(L"LicenseCode"), L"");
    return KXLIC_OK;
}

int __stdcall KxLicIsAllowed(void)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!StateAllowedLocked()) return 0;
    if (!KX_GUARD_CHECK(false)) return 0;
    return 1;
}

int __stdcall KxLicCheckFeature(int featureId, uint64_t nonce, unsigned char* outToken, int tokenCap)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!KX_GUARD_CHECK(false))
    {
#ifdef KX_RELEASE_GUARD
        SoftFailDelay();
#endif
        return KXLIC_ERR_INTEGRITY;
    }
    if (!StateAllowedLocked())
        return g_state == 3 ? KXLIC_ERR_EXPIRED : KXLIC_ERR_NOT_ACTIVATED;
    if (!outToken || tokenCap < 16) return KXLIC_ERR_INVALID_ARG;

    unsigned char mac[32];
    ComputeFeatureTokenLocked(featureId, nonce, mac);
    memcpy(outToken, mac, 16);
    return KXLIC_OK;
}

// 放行票据签发（V0.0.128 加固补强①）
// 只有"授权态可用 + 守卫全过（完整性/反调试/模块代码自校验）"才签发；
// 签发即把 nonce 记进 native 账本——托管侧必须拿票据回来核销（KxLicVerifyGrant）。
int __stdcall KxLicIssueGrant(unsigned long long nonce, unsigned char* outToken, int tokenCap)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!KX_GUARD_CHECK(false))
    {
#ifdef KX_RELEASE_GUARD
        SoftFailDelay();
#endif
        return KXLIC_ERR_INTEGRITY;
    }
    if (!StateAllowedLocked())
        return g_state == 3 ? KXLIC_ERR_EXPIRED : KXLIC_ERR_NOT_ACTIVATED;
    if (nonce == 0 || !outToken || tokenCap < 16) return KXLIC_ERR_INVALID_ARG;

    unsigned char token[16] = { 0 };
    ComputeGrantTokenLocked(nonce, token);
    GrantNonceIssueLocked(nonce);
    memcpy(outToken, token, 16);
    return KXLIC_OK;
}

// 放行票据核销（V0.0.128 加固补强①）
// 三道全过才算放行成立：① 守卫仍全过 ② 票据 HMAC 重算一致 ③ nonce 在 native 账本里且被一次性消费。
// 托管侧只把 bool 交出来是不够的——必须完成本核销，攻击者伪造的返回值才无效。
int __stdcall KxLicVerifyGrant(unsigned long long nonce, const unsigned char* inToken, int tokenLen)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!KX_GUARD_CHECK(false))
    {
#ifdef KX_RELEASE_GUARD
        SoftFailDelay();
#endif
        return KXLIC_ERR_INTEGRITY;
    }
    if (!StateAllowedLocked())
        return g_state == 3 ? KXLIC_ERR_EXPIRED : KXLIC_ERR_NOT_ACTIVATED;
    if (nonce == 0 || !inToken || tokenLen != 16) return KXLIC_ERR_INVALID_ARG;

    // 手工控制流平坦化（同 VerifyAndConsumeFeatureTokenLocked 的思路）：
    // 关键判定不在入口线性 if 链里，反汇编时需还原状态流转才能看出校验顺序。
    volatile int st = 0;
    unsigned char expect[16] = { 0 };
    unsigned char diff = 0;
    int result = 0;
    int loops = 0;
    while (st != 9 && loops++ < 32)
    {
        switch (st)
        {
        case 0:
            if (!OpaqueAlwaysTrue()) return KXLIC_ERR_INTERNAL;
            st = 1;
            break;
        case 1:
            ComputeGrantTokenLocked(nonce, expect);
            st = 2;
            break;
        case 2:
            diff = 0;
            for (int i = 0; i < 16; ++i) diff |= (unsigned char)(inToken[i] ^ expect[i]);
            st = (diff != 0) ? 4 : 3;
            break;
        case 3:
            st = GrantNonceConsumeLocked(nonce) ? 5 : 4;
            break;
        case 4:
            result = KXLIC_ERR_INTERNAL;   // 票据不匹配或非本 native 签发
            st = 9;
            break;
        case 5:
            result = KXLIC_OK;
            st = 9;
            break;
        default:
            st = 9;
            break;
        }
    }
    return result;
}

int __stdcall KxLicSelfCheck(void)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    return KX_GUARD_CHECK(true) ? KXLIC_OK : KXLIC_ERR_INTEGRITY;
}

// ============================================================================
// 协议核心（MES 文本协议 / 帧校验 / 帧拆装 / 标签解析）
// 说明：这些算法原先在托管 Domain.Protocols（反编译逻辑完整可读）。下沉 native 后：
//   ① 协议实现只剩 native 一份（托管只留薄包装与本地化文案），抬高「重写协议绕授权」成本；
//   ② 所有入口先过 GuardOk（完整性 + 自身代码页 + 反调试），改托管 DLL 会让协议功能直接失效；
//   ③ 上报组帧 KxLicMesRender(featureId=3) 额外要求消耗一次 CheckFeature 令牌（授权绑定）。
// ============================================================================
namespace {

bool IsWhiteCharW(wchar_t c)
{
    return c == L' ' || c == L'\t' || c == L'\r' || c == L'\n' || c == 0x0B || c == 0x0C ||
           c == 0x85 || c == 0xA0 || c == 0x1680 || (c >= 0x2000 && c <= 0x200A) ||
           c == 0x2028 || c == 0x2029 || c == 0x202F || c == 0x205F || c == 0x3000;
}

bool IsWhiteSpaceOrEmptyW(const std::wstring& s)
{
    for (size_t i = 0; i < s.size(); ++i) if (!IsWhiteCharW(s[i])) return false;
    return true;
}

std::wstring TrimStartW(const std::wstring& s)
{
    size_t i = 0;
    while (i < s.size() && IsWhiteCharW(s[i])) ++i;
    return s.substr(i);
}

std::wstring TrimEndW(const std::wstring& s)
{
    size_t n = s.size();
    while (n > 0 && IsWhiteCharW(s[n - 1])) --n;
    return s.substr(0, n);
}

std::wstring TrimBothW(const std::wstring& s) { return TrimStartW(TrimEndW(s)); }

wchar_t FoldAsciiW(wchar_t c)
{
    if (c >= L'A' && c <= L'Z') return (wchar_t)(c - L'A' + L'a');
    return c;
}

bool StartsWithNoCaseW(const std::wstring& s, const wchar_t* prefix)
{
    size_t n = wcslen(prefix);
    if (s.size() < n) return false;
    for (size_t i = 0; i < n; ++i)
        if (FoldAsciiW(s[i]) != FoldAsciiW(prefix[i])) return false;
    return true;
}

bool EqualsNoCaseWStr(const std::wstring& a, const std::wstring& b)
{
    if (a.size() != b.size()) return false;
    for (size_t i = 0; i < a.size(); ++i)
        if (FoldAsciiW(a[i]) != FoldAsciiW(b[i])) return false;
    return true;
}

int IndexOfNoCaseW(const std::wstring& hay, const std::wstring& needle)
{
    if (needle.empty()) return 0;
    if (hay.size() < needle.size()) return -1;
    for (size_t i = 0; i + needle.size() <= hay.size(); ++i)
    {
        bool m = true;
        for (size_t j = 0; j < needle.size(); ++j)
        {
            if (FoldAsciiW(hay[i + j]) != FoldAsciiW(needle[j])) { m = false; break; }
        }
        if (m) return (int)i;
    }
    return -1;
}

bool EndsWithExactW(const std::wstring& s, const std::wstring& suffix)
{
    if (suffix.empty()) return true;
    if (s.size() < suffix.size()) return false;
    return wmemcmp(s.data() + s.size() - suffix.size(), suffix.data(), suffix.size()) == 0;
}

bool IsHexDigitW(wchar_t c)
{
    return (c >= L'0' && c <= L'9') || (c >= L'a' && c <= L'f') || (c >= L'A' && c <= L'F');
}

int HexValW(wchar_t c)
{
    if (c <= L'9') return (int)(c - L'0');
    return (c <= L'F' ? (int)(c - L'A') : (int)(c - L'a')) + 10;
}

std::vector<std::wstring> ParseListW(const std::wstring& text)
{
    std::vector<std::wstring> parts;
    if (IsWhiteSpaceOrEmptyW(text)) return parts;
    std::wstring cur;
    for (size_t i = 0; i < text.size(); ++i)
    {
        wchar_t c = text[i];
        if (c == L';' || c == L',' || c == 0xFF1B || c == 0xFF0C || c == L'\r' || c == L'\n' || c == L'\t' || c == L' ')
        {
            if (!cur.empty()) { parts.push_back(cur); cur.clear(); }
        }
        else cur.push_back(c);
    }
    if (!cur.empty()) parts.push_back(cur);
    return parts;
}

std::wstring StripBannerW(const std::wstring& text)
{
    if (text.empty()) return text;
    std::wstring s = TrimBothW(text);
    std::wstring banner = KX_WSTR(L"Connect Success!");
    while (s.size() >= banner.size() && StartsWithNoCaseW(s, banner.c_str()))
        s = TrimStartW(s.substr(banner.size()));
    return s;
}

bool ContainsAnyW(const std::wstring& text, const std::wstring& keywords)
{
    if (keywords.empty()) return false;
    std::vector<std::wstring> parts = ParseListW(keywords);
    for (size_t i = 0; i < parts.size(); ++i)
        if (IndexOfNoCaseW(text, parts[i]) >= 0) return true;
    return false;
}

std::wstring RenderTemplateW(const std::wstring& tmpl,
                             const std::vector<std::pair<std::wstring, std::wstring>>& vars)
{
    if (tmpl.empty()) return std::wstring();
    std::wstring sb;
    sb.reserve(tmpl.size() + 32);
    for (size_t i = 0; i < tmpl.size(); ++i)
    {
        wchar_t c = tmpl[i];
        if (c == L'\\' && i + 1 < tmpl.size())
        {
            wchar_t next = tmpl[i + 1];
            if (next == L'r') { sb.push_back(L'\r'); ++i; continue; }
            if (next == L'n') { sb.push_back(L'\n'); ++i; continue; }
            if (next == L't') { sb.push_back(L'\t'); ++i; continue; }
            if (next == L'\\') { sb.push_back(L'\\'); ++i; continue; }
            if (next == L'x' && i + 3 < tmpl.size() && IsHexDigitW(tmpl[i + 2]) && IsHexDigitW(tmpl[i + 3]))
            {
                sb.push_back((wchar_t)(HexValW(tmpl[i + 2]) * 16 + HexValW(tmpl[i + 3])));
                i += 3;
                continue;
            }
        }
        if (c != L'{')
        {
            sb.push_back(c);
            continue;
        }
        size_t close = tmpl.find(L'}', i + 1);
        if (close == std::wstring::npos)
        {
            sb.append(tmpl.substr(i));
            break;
        }
        std::wstring name = tmpl.substr(i + 1, close - i - 1);
        bool replaced = false;
        if (!name.empty())
        {
            for (size_t k = 0; k < vars.size(); ++k)
            {
                if (vars[k].first == name) { sb.append(vars[k].second); replaced = true; break; }
            }
        }
        if (!replaced) sb.append(tmpl.substr(i, close - i + 1));
        i = close;
    }
    return sb;
}

std::wstring ResolveLineEndingW(const std::wstring& raw)
{
    if (raw.empty()) return std::wstring();
    if (raw.find(L'\r') != std::wstring::npos || raw.find(L'\n') != std::wstring::npos) return raw;
    std::wstring t = TrimBothW(raw);
    if (t.size() >= 4 && StartsWithNoCaseW(t, L"HEX:"))
    {
        // 与 HexTemplate.TryParseBytes 同口径：去掉 0x/0X 前缀，只保留十六进制字符，必须偶数个
        std::wstring body = t.substr(4);
        std::wstring noPrefix;
        for (size_t i = 0; i < body.size();)
        {
            if (i + 1 < body.size() && body[i] == L'0' && (body[i + 1] == L'x' || body[i + 1] == L'X'))
            {
                i += 2;
                continue;
            }
            noPrefix.push_back(body[i++]);
        }
        std::wstring hex;
        for (size_t i = 0; i < noPrefix.size(); ++i)
            if (IsHexDigitW(noPrefix[i])) hex.push_back(noPrefix[i]);
        if (hex.empty() || (hex.size() & 1) != 0) return std::wstring();
        std::wstring out;
        for (size_t i = 0; i < hex.size(); i += 2)
        {
            int v = (HexValW(hex[i]) << 4) | HexValW(hex[i + 1]);
            // Encoding.ASCII.GetChars(bytes)：0~127 原样，128~255 变成 '?'
            out.push_back((wchar_t)(v <= 0x7F ? v : (int)L'?'));
        }
        return out;
    }
    std::vector<std::pair<std::wstring, std::wstring>> noVars;
    return RenderTemplateW(t, noVars);
}

std::wstring FormatSeqD6(long long seq)
{
    wchar_t buf[32];
    swprintf_s(buf, L"%06lld", seq);
    return std::wstring(buf);
}

// 旧格式回显解析（对应 MesMessageCodec.ParseEcho 的私有解析部分）
bool ParseEchoCoreW(const std::wstring& line, int& result, bool& hasIds,
                    std::wstring& carrier, std::wstring& station, std::wstring& raw)
{
    result = 0;
    hasIds = false;
    carrier.clear();
    station.clear();
    raw.clear();
    if (IsWhiteSpaceOrEmptyW(line)) return false;
    std::wstring s = TrimEndW(StripBannerW(line));
    if (s.empty()) return false;
    int bodyStart;
    if (StartsWithNoCaseW(s, L"REC")) { result = 1; bodyStart = 3; }
    else if (StartsWithNoCaseW(s, L"ERR")) { result = 2; bodyStart = 3; }
    else return false;
    if (bodyStart < (int)s.size() && s[bodyStart] == L'@') ++bodyStart;
    if (bodyStart < (int)s.size() && (s[bodyStart] == L'X' || s[bodyStart] == L'x')) ++bodyStart;
    std::wstring body = s.substr((size_t)bodyStart);
    raw = s;
    size_t amp = body.find(L'&');
    if (amp == std::wstring::npos || amp == 0) return true;
    std::wstring rest = body.substr(amp + 1);
    size_t colon = rest.find(L':');
    std::wstring stationPart = colon == std::wstring::npos ? rest : rest.substr(0, colon);
    carrier = TrimBothW(body.substr(0, amp));
    station = TrimBothW(stationPart);
    hasIds = true;
    return true;
}

bool WriteUtf8ToBuffer(const std::wstring& s, char* buf, int cap, int* outLen)
{
    std::string u = Utf8(s);
    if (outLen) *outLen = (int)u.size();
    if (!buf || cap <= 0)
    {
        if (buf && cap > 0) buf[0] = 0;
        if (cap <= 0) return u.empty();
        return false;
    }
    if ((int)u.size() >= cap)
    {
        buf[0] = 0;
        return false;
    }
    if (!u.empty()) memcpy(buf, u.data(), u.size());
    buf[u.size()] = 0;
    return true;
}

bool ParseVarsBlob(const unsigned char* blob, int len,
                   std::vector<std::pair<std::wstring, std::wstring>>& out)
{
    out.clear();
    if (!blob || len <= 0) return true;
    if (len < 4) return false;
    int pos = 0;
    auto readLE32 = [&](unsigned int& v) -> bool
    {
        if (pos + 4 > len) return false;
        v = (unsigned int)blob[pos] | ((unsigned int)blob[pos + 1] << 8)
            | ((unsigned int)blob[pos + 2] << 16) | ((unsigned int)blob[pos + 3] << 24);
        pos += 4;
        return true;
    };
    unsigned int count = 0;
    if (!readLE32(count) || count > 64) return false;
    for (unsigned int i = 0; i < count; ++i)
    {
        unsigned int nl = 0;
        if (!readLE32(nl) || nl > 4096 || pos + (int)nl > len) return false;
        std::string name((const char*)blob + pos, nl);
        pos += (int)nl;
        unsigned int vl = 0;
        if (!readLE32(vl) || vl > 65536 || pos + (int)vl > len) return false;
        std::string val((const char*)blob + pos, vl);
        pos += (int)vl;
        out.push_back(std::make_pair(Utf16(name), Utf16(val)));
    }
    return true;
}

int ComputeChecksumRaw(int algo, const unsigned char* data, int offset, int count, unsigned char outTwo[2])
{
    if (!data && count > 0) return 0;
    switch (algo)
    {
    case 0:
    {
        unsigned int sum = 0;
        for (int i = 0; i < count; ++i) sum += data[offset + i];
        outTwo[0] = (unsigned char)((~sum + 1) & 0xFF);
        return 1;
    }
    case 1:
    {
        unsigned int sum = 0;
        for (int i = 0; i < count; ++i) sum += data[offset + i];
        outTwo[0] = (unsigned char)(sum & 0xFF);
        return 1;
    }
    case 2:
    {
        unsigned char x = 0;
        for (int i = 0; i < count; ++i) x ^= data[offset + i];
        outTwo[0] = x;
        return 1;
    }
    case 3:
        outTwo[0] = 0;
        return 1;
    case 4:
    {
        unsigned short crc = 0xFFFF;
        for (int i = 0; i < count; ++i)
        {
            crc ^= data[offset + i];
            for (int bit = 0; bit < 8; ++bit)
            {
                if ((crc & 0x0001) != 0) crc = (unsigned short)((crc >> 1) ^ 0xA001);
                else crc >>= 1;
            }
        }
        outTwo[0] = (unsigned char)(crc & 0xFF);
        outTwo[1] = (unsigned char)(crc >> 8);
        return 2;
    }
    case 5:
    {
        unsigned short crc = 0xFFFF;
        for (int i = 0; i < count; ++i)
        {
            crc ^= data[offset + i];
            for (int bit = 0; bit < 8; ++bit)
            {
                if ((crc & 0x0001) != 0) crc = (unsigned short)((crc >> 1) ^ 0x8408);
                else crc >>= 1;
            }
        }
        outTwo[0] = (unsigned char)(crc & 0xFF);
        outTwo[1] = (unsigned char)(crc >> 8);
        return 2;
    }
    default:
        return 0;
    }
}

int ComputeTagEpcLength(const unsigned char* data, int dataLen, int lead, int tail,
                        int epcFromPc, int pcByte, int& offset)
{
    offset = lead;
    int length;
    if (epcFromPc)
    {
        if (pcByte < 0 || pcByte + 1 >= dataLen || !data) return -1;
        int pc = (data[pcByte] << 8) | data[pcByte + 1];
        length = ((pc >> 11) & 0x1F) * 2;
    }
    else
    {
        length = dataLen - lead - tail;
    }
    if (length < 2 || offset < 0 || offset + length > dataLen) return -1;
    return length;
}

bool ContainsInt(const int* arr, int count, int value)
{
    for (int i = 0; i < count; ++i) if (arr[i] == value) return true;
    return false;
}

bool GuardFeatureTokenAllowedLocked(int featureId, unsigned long long nonce,
                                    const unsigned char* token, int tokenLen)
{
    if (!StateAllowedLocked())
    {
        // 调用方按返回值区分错误码时再看 g_state；这里只返回 false
        return false;
    }
    return VerifyAndConsumeFeatureTokenLocked(featureId, nonce, token, tokenLen);
}

} // namespace

int __stdcall KxLicMesRender(int featureId, unsigned long long nonce,
    const unsigned char* token, int tokenLen,
    const char* templateUtf8, const unsigned char* varsBlob, int varsLen,
    char* outUtf8, int outCap, int* outLen)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!outUtf8 || outCap <= 0 || !outLen) return KXLIC_ERR_INVALID_ARG;
    if (featureId > 0)
    {
        if (!StateAllowedLocked())
            return g_state == 3 ? KXLIC_ERR_EXPIRED : KXLIC_ERR_NOT_ACTIVATED;
        if (!VerifyAndConsumeFeatureTokenLocked(featureId, nonce, token, tokenLen))
            return KXLIC_ERR_NOT_ACTIVATED;
    }

    std::wstring tmpl = templateUtf8 ? Utf16(std::string(templateUtf8)) : std::wstring();
    if (IsWhiteSpaceOrEmptyW(tmpl)) tmpl = KX_WSTR(L"@X{carrier}&{station}:OK");

    std::vector<std::pair<std::wstring, std::wstring>> vars;
    if (!ParseVarsBlob(varsBlob, varsLen, vars)) return KXLIC_ERR_INVALID_ARG;

    std::wstring rendered = RenderTemplateW(tmpl, vars);
    if (!WriteUtf8ToBuffer(rendered, outUtf8, outCap, outLen)) return KXLIC_ERR_INVALID_ARG;
    return KXLIC_OK;
}

int __stdcall KxLicMesAppendLineEnding(const char* lineUtf8, const char* lineEndingRaw,
    char* outUtf8, int outCap, int* outLen)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!outUtf8 || outCap <= 0 || !outLen) return KXLIC_ERR_INVALID_ARG;
    std::wstring line = lineUtf8 ? Utf16(std::string(lineUtf8)) : std::wstring();
    if (line.empty())
    {
        WriteUtf8ToBuffer(line, outUtf8, outCap, outLen);
        return KXLIC_OK;
    }
    std::wstring ending = ResolveLineEndingW(lineEndingRaw ? Utf16(std::string(lineEndingRaw)) : std::wstring());
    std::wstring out;
    if (ending.empty() || EndsWithExactW(line, ending)) out = line;
    else out = line + ending;
    if (!WriteUtf8ToBuffer(out, outUtf8, outCap, outLen)) return KXLIC_ERR_INVALID_ARG;
    return KXLIC_OK;
}

int __stdcall KxLicMesClassifyReply(const char* lineUtf8,
    const char* successKeywords, const char* failureKeywords, int echoMode,
    int hasInFlight, long long inFlightSeq,
    const char* inFlightCarrier, const char* inFlightStation,
    int* outResult, int* outHasIds,
    char* outCarrier, int carrierCap, char* outStation, int stationCap,
    char* outRaw, int rawCap, int* outRawLen)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!outResult) return KXLIC_ERR_INVALID_ARG;
    *outResult = 0;
    if (outHasIds) *outHasIds = 0;
    if (outCarrier && carrierCap > 0) outCarrier[0] = 0;
    if (outStation && stationCap > 0) outStation[0] = 0;
    if (outRaw && rawCap > 0) outRaw[0] = 0;
    if (outRawLen) *outRawLen = 0;

    std::wstring line = lineUtf8 ? Utf16(std::string(lineUtf8)) : std::wstring();
    line = StripBannerW(line);
    if (line.empty()) return KXLIC_OK;

    std::wstring s = TrimBothW(line);
    if (s.empty()) return KXLIC_OK;

    std::wstring failKW = failureKeywords ? Utf16(std::string(failureKeywords)) : std::wstring();
    std::wstring successKW = successKeywords ? Utf16(std::string(successKeywords)) : std::wstring();

    int result;
    if (ContainsAnyW(s, failKW)) result = 2;
    else if (IsWhiteSpaceOrEmptyW(successKW) || ContainsAnyW(s, successKW)) result = 1;
    else return KXLIC_OK;

    std::wstring inCar = inFlightCarrier ? Utf16(std::string(inFlightCarrier)) : std::wstring();
    std::wstring inSta = inFlightStation ? Utf16(std::string(inFlightStation)) : std::wstring();

    if (echoMode == 1) // Sequence
    {
        if (!hasInFlight) return KXLIC_OK;
        if (IndexOfNoCaseW(s, FormatSeqD6(inFlightSeq)) < 0) return KXLIC_OK;
    }
    else if (echoMode == 0) // CarrierStation
    {
        if (!hasInFlight) return KXLIC_OK;
        int eResult = 0;
        bool eHasIds = false;
        std::wstring eCar, eSta, eRaw;
        bool echoFound = ParseEchoCoreW(s, eResult, eHasIds, eCar, eSta, eRaw);
        if (echoFound && !eCar.empty() && !eSta.empty())
        {
            if (!EqualsNoCaseWStr(eCar, inCar)) return KXLIC_OK;
            if (!EqualsNoCaseWStr(eSta, inSta)) return KXLIC_OK;
        }
        else
        {
            if (IndexOfNoCaseW(s, inCar) < 0) return KXLIC_OK;
            if (IndexOfNoCaseW(s, inSta) < 0) return KXLIC_OK;
        }
    }

    *outResult = result;
    if (!WriteUtf8ToBuffer(s, outRaw, rawCap, outRawLen)) return KXLIC_ERR_INVALID_ARG;

    if (hasInFlight)
    {
        if (!WriteUtf8ToBuffer(inCar, outCarrier, carrierCap, nullptr)) return KXLIC_ERR_INVALID_ARG;
        if (!WriteUtf8ToBuffer(inSta, outStation, stationCap, nullptr)) return KXLIC_ERR_INVALID_ARG;
        if (outHasIds) *outHasIds = 1;
    }
    else
    {
        int eResult = 0;
        bool eHasIds = false;
        std::wstring eCar, eSta, eRaw;
        bool echoFound = ParseEchoCoreW(s, eResult, eHasIds, eCar, eSta, eRaw);
        if (echoFound)
        {
            if (eHasIds)
            {
                if (!WriteUtf8ToBuffer(eCar, outCarrier, carrierCap, nullptr)) return KXLIC_ERR_INVALID_ARG;
                if (!WriteUtf8ToBuffer(eSta, outStation, stationCap, nullptr)) return KXLIC_ERR_INVALID_ARG;
                if (outHasIds) *outHasIds = 1;
            }
            else
            {
                if (outCarrier && carrierCap > 0) outCarrier[0] = 0;
                if (outStation && stationCap > 0) outStation[0] = 0;
            }
        }
    }
    return KXLIC_OK;
}

int __stdcall KxLicMesParseEcho(const char* lineUtf8, int* outResult, int* outHasIds,
    char* outCarrier, int carrierCap, char* outStation, int stationCap,
    char* outRaw, int rawCap, int* outRawLen)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!outResult) return KXLIC_ERR_INVALID_ARG;
    *outResult = 0;
    if (outHasIds) *outHasIds = 0;
    if (outCarrier && carrierCap > 0) outCarrier[0] = 0;
    if (outStation && stationCap > 0) outStation[0] = 0;
    if (outRaw && rawCap > 0) outRaw[0] = 0;
    if (outRawLen) *outRawLen = 0;
    std::wstring line = lineUtf8 ? Utf16(std::string(lineUtf8)) : std::wstring();
    int result = 0;
    bool hasIds = false;
    std::wstring carrier, station, raw;
    if (!ParseEchoCoreW(line, result, hasIds, carrier, station, raw)) return KXLIC_OK;
    *outResult = result;
    if (!WriteUtf8ToBuffer(raw, outRaw, rawCap, outRawLen)) return KXLIC_ERR_INVALID_ARG;
    if (hasIds)
    {
        if (!WriteUtf8ToBuffer(carrier, outCarrier, carrierCap, nullptr)) return KXLIC_ERR_INVALID_ARG;
        if (!WriteUtf8ToBuffer(station, outStation, stationCap, nullptr)) return KXLIC_ERR_INVALID_ARG;
        if (outHasIds) *outHasIds = 1;
    }
    return KXLIC_OK;
}

int __stdcall KxLicChecksum(int algo, const unsigned char* data, int offset, int count,
    unsigned char* outTwo)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!outTwo || offset < 0 || count < 0) return KXLIC_ERR_INVALID_ARG;
    if (count > 0 && !data) return KXLIC_ERR_INVALID_ARG;
    unsigned char buf[2] = { 0, 0 };
    int sz = ComputeChecksumRaw(algo, data, offset, count, buf);
    if (sz <= 0) return KXLIC_ERR_INVALID_ARG;
    outTwo[0] = buf[0];
    if (sz > 1) outTwo[1] = buf[1];
    return sz;
}

int __stdcall KxLicFrameParse(const unsigned char* frame, int frameLen,
    const unsigned char* headerSet, int headerSetLen, int hasHeader,
    int lengthIndex, int lengthOffset, int commandIndex, int addressIndex,
    int prefixLength, int checksumSize, int minFrameLength,
    int* outLength, int* outAddress, int* outCommand,
    unsigned char* outData, int dataCap, int* outDataLen,
    unsigned char* outChecksum, int checksumCap)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!frame || frameLen <= 0 || !outLength || !outAddress || !outCommand ||
        !outData || !outDataLen || !outChecksum)
        return KXLIC_ERR_INVALID_ARG;
    if (frameLen < minFrameLength) return 1;
    if (hasHeader)
    {
        bool found = false;
        for (int i = 0; i < headerSetLen; ++i)
            if (headerSet && headerSet[i] == frame[0]) { found = true; break; }
        if (!found) return 1;
    }
    if (lengthIndex < 0 || lengthIndex >= frameLen) return 1;
    int total = (int)frame[lengthIndex] + lengthOffset;
    if (total != frameLen) return 1;
    int dataLen = total - prefixLength - checksumSize;
    if (dataLen < 0 || dataLen > dataCap) return 1;
    if (checksumSize < 0 || checksumSize > checksumCap) return 1;
    if (commandIndex < 0 || commandIndex >= frameLen) return 1;
    if (addressIndex >= frameLen) return 1;

    *outLength = frame[lengthIndex];
    *outAddress = addressIndex >= 0 ? frame[addressIndex] : 0;
    *outCommand = frame[commandIndex];
    if (dataLen > 0) memcpy(outData, frame + prefixLength, (size_t)dataLen);
    *outDataLen = dataLen;
    if (checksumSize > 0) memcpy(outChecksum, frame + total - checksumSize, (size_t)checksumSize);
    return 0;
}

int __stdcall KxLicFrameBuild(int address, int command,
    const unsigned char* data, int dataLen,
    int hasHeader, int header, int lengthIndex, int lengthOffset,
    int commandIndex, int addressIndex, int prefixLength, int checksumStart,
    int checksumSize, int algo, unsigned char* out, int outCap, int* outLen)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!out || !outLen || dataLen < 0 || prefixLength < 0 || checksumSize < 1 || checksumSize > 2)
        return KXLIC_ERR_INVALID_ARG;
    int algoSize = (algo == 4 || algo == 5) ? 2 : 1;
    if (algoSize != checksumSize) return KXLIC_ERR_INVALID_ARG;
    int total = prefixLength + dataLen + checksumSize;
    if (total <= 0 || total > outCap) return KXLIC_ERR_INVALID_ARG;
    if (lengthIndex < 0 || lengthIndex >= total) return KXLIC_ERR_INVALID_ARG;
    if (commandIndex < 0 || commandIndex >= total) return KXLIC_ERR_INVALID_ARG;
    if (hasHeader && total < 1) return KXLIC_ERR_INVALID_ARG;
    if (addressIndex >= total) return KXLIC_ERR_INVALID_ARG;
    if (dataLen > 0 && !data) return KXLIC_ERR_INVALID_ARG;
    if (checksumStart < 0) return KXLIC_ERR_INVALID_ARG;
    int bodyLen = total - checksumSize - checksumStart;
    if (bodyLen < 0) return KXLIC_ERR_INVALID_ARG;

    memset(out, 0, (size_t)total);
    if (hasHeader) out[0] = (unsigned char)header;
    out[lengthIndex] = (unsigned char)(total - lengthOffset);
    if (addressIndex >= 0) out[addressIndex] = (unsigned char)address;
    out[commandIndex] = (unsigned char)command;
    if (dataLen > 0) memcpy(out + prefixLength, data, (size_t)dataLen);

    unsigned char chk[2] = { 0, 0 };
    int sz = ComputeChecksumRaw(algo, out, checksumStart, bodyLen, chk);
    if (sz != checksumSize) return KXLIC_ERR_INVALID_ARG;
    memcpy(out + total - checksumSize, chk, (size_t)checksumSize);
    *outLen = total;
    return KXLIC_OK;
}

int __stdcall KxLicTagClassify(const unsigned char* data, int dataLen,
    int command, int replyXor, int leadBytes, int tailBytes, int epcFromPc, int pcByte,
    int minTagLen, int tagLenEven,
    const int* endLens, int endCnt, const int* errLens, int errCnt,
    int inventoryCmd, int fastCmd, int* outKind)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!outKind) return KXLIC_ERR_INVALID_ARG;
    *outKind = 0;
    int rxor = replyXor & 0xFF;
    int cmd = command & 0xFF;
    bool isInv =
        (inventoryCmd >= 0 && cmd == (((unsigned char)inventoryCmd) ^ rxor))
        || (fastCmd >= 0 && cmd == (((unsigned char)fastCmd) ^ rxor));
    if (!isInv) { *outKind = 0; return KXLIC_OK; }
    int len = dataLen < 0 ? 0 : dataLen;
    bool tagLenOk = len >= minTagLen && (!tagLenEven || (len & 1) == 0);
    int off = 0;
    if (tagLenOk && ComputeTagEpcLength(data, len, leadBytes, tailBytes, epcFromPc, pcByte, off) >= 2)
    {
        *outKind = 1;
        return KXLIC_OK;
    }
    if (ContainsInt(endLens, endCnt, len)) { *outKind = 2; return KXLIC_OK; }
    if (ContainsInt(errLens, errCnt, len)) { *outKind = 3; return KXLIC_OK; }
    *outKind = 4;
    return KXLIC_OK;
}

int __stdcall KxLicTagParse(const unsigned char* data, int dataLen,
    int leadBytes, int tailBytes, int epcFromPc, int pcByte,
    int antennaByte, int antennaMask, int antennaOffset,
    int rssiByte, int rssiHighBit, int rssiBase,
    int currentAntenna,
    char* outEpcHex, int epcCap,
    int* outAntenna, int* outRssi)
{
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!outEpcHex || epcCap <= 0 || !outAntenna || !outRssi) return KXLIC_ERR_INVALID_ARG;
    outEpcHex[0] = 0;
    int off = 0;
    int epcLen = ComputeTagEpcLength(data, dataLen, leadBytes, tailBytes, epcFromPc, pcByte, off);
    if (epcLen < 2) return -1;

    int rssiRaw = -1;
    int rssiIndex = (rssiByte == -1) ? (dataLen - 1) : rssiByte; // -2 => no rssi (index -2 won't hit)
    if (rssiByte != -2 && rssiIndex >= 0 && rssiIndex < dataLen) rssiRaw = data[rssiIndex];

    int antenna = currentAntenna;
    if (antennaByte >= 0 && antennaByte < dataLen)
    {
        antenna = (data[antennaByte] & antennaMask) + antennaOffset;
        if (rssiHighBit && (rssiRaw & 0x80) != 0) antenna += 4;
    }
    if (antenna < 0 || antenna > 7) antenna = currentAntenna;

    int rssi = INT_MIN;
    if (rssiRaw != -1) rssi = (rssiRaw & 0x7F) - rssiBase;

    std::string hex = HexUpper(data + off, (size_t)epcLen);
    if ((int)hex.size() + 1 > epcCap) return KXLIC_ERR_INVALID_ARG;
    memcpy(outEpcHex, hex.c_str(), hex.size() + 1);
    *outAntenna = antenna;
    *outRssi = rssi;
    return KXLIC_OK;
}

// ============================================================================
// PLC 协议语义层（IrisVision 上位机：汇川 PLC / Modbus TCP 从站握手协议）
// ----------------------------------------------------------------------------
// 【为什么要下沉】这段协议语义是整个软件最值钱、也最容易被逆向看懂的部分：
//   ① 协议号换算（DataStore 索引 ↔ PLC 协议号）的基准常量；
//   ② 型号字符串的寄存器打包规则（每寄存器 2 字符、高字节在前、尾部补 0）；
//   ③ 结果码语义（0=复位 / 1=OK / 2=NG / 3=点位禁用跳过）；
//   ④ 三通道握手的合法性不变量（请求/结果/复位的组合哪些合法）；
//   ⑤ 审计封印（HMAC，由 native 内密钥生成，托管无法伪造）。
//   下沉后：托管程序集里只剩调用点（哪怕被脱壳，也拿不到上面的规则与常量）；
//   每个入口先过 KX_GUARD_CHECK（完整性 + 自身代码段 + 反调试），
//   改托管 DLL 改不动协议语义；审计封印可事后核验 PLC 写结果日志有没有被改写。
// 【边界口径】这里只下沉「协议语义与判定规则」，**不下沉节拍调度**：
//   轮询/受理/释放通道的时序仍留在托管（现场稳定性优先，native 不承担节拍责任）。
// ============================================================================
namespace {

// PLC 协议号基准：协议号 = 基准 + DataStore 索引
// （现场 PLC 用 D 段习惯编号：协议 40002 上相机请求 = 索引 2）。
const int kPlcProtocolBase = 40000;

// 结果码语义：0=复位/无、1=OK、2=NG、3=点位禁用跳过；其它输入非法。
int PlcResultCodeCore(int kind)
{
    switch (kind)
    {
    case 0: return 0;
    case 1: return 1;
    case 2: return 2;
    case 3: return 3;
    default: return -1;
    }
}

// 握手不变量判定（纯判定，不改任何状态）：
//   channel 0=扫码通道、1=相机通道
//   verdict 0=非法组合、1=结果已写待 PLC 复位、2=已复位可释放通道、3=点位跳过
// 规则（与托管侧现有握手语义一一对应，托管只把它当旁路审计用）：
//   · 结果=3（点位禁用跳过）：PLC 侧不判 OK/NG，单独一档；
//   · 请求=0 且结果≠0：没有请求却收到结果 = 非法组合（状态机被绕过）；
//   · 请求=0 且结果=0：PLC 已复位且结果已清 → 通道可释放；
//   · 请求≠0 且结果≠0：正常，等 PLC 读走结果后复位。
int PlcHandshakeVerdictCore(int channel, int reqValue, int resultValue)
{
    if (channel < 0 || channel > 1) return 0;
    if (resultValue < 0 || resultValue > 3) return 0;
    if (resultValue == 3) return 3;
    if (reqValue == 0) return (resultValue == 0) ? 2 : 0;
    return 1;
}

// 审计封印 = HMAC(kTokenKey, "PLCSEAL1" || kind(LE32) || value(LE32) || fp8)[0..15]
// 【为什么不含进程纪元】要能在「程序退出后」用同一台机器复核日志真伪，
//   所以只绑定「机器指纹 + 动作类型 + 动作值」——同机跨进程稳定。
// 密钥只在 native 内（编译期去明文 + 运行期栈上还原用完清零），托管无法伪造。
void PlcAuditSealCore(int kind, int value, unsigned char out16[16])
{
    unsigned char msg[64];
    memset(msg, 0, sizeof(msg));
    memcpy(msg, "PLCSEAL1", 8);
    msg[8] = (unsigned char)(kind & 0xFF);
    msg[9] = (unsigned char)((kind >> 8) & 0xFF);
    msg[10] = (unsigned char)((kind >> 16) & 0xFF);
    msg[11] = (unsigned char)((kind >> 24) & 0xFF);
    msg[12] = (unsigned char)(value & 0xFF);
    msg[13] = (unsigned char)((value >> 8) & 0xFF);
    msg[14] = (unsigned char)((value >> 16) & 0xFF);
    msg[15] = (unsigned char)((value >> 24) & 0xFF);
    std::string fp = Utf8(g_fp8);
    size_t fpLen = fp.size() < 32 ? fp.size() : 32;
    if (fpLen > 0) memcpy(msg + 16, fp.data(), fpLen);
    unsigned char key[32];
    RevealTokenKey(key);
    unsigned char mac[32];
    HmacSha256(key, sizeof(key), msg, sizeof(msg), mac);
    SecureZeroMemory(key, sizeof(key));
    memcpy(out16, mac, 16);
}

} // namespace

// ---- PLC 协议语义导出（序号 25~30；托管侧只做调用，不含规则）----

// DataStore 索引 → PLC 协议号（索引 0..65535）。
int __stdcall KxLicPlcProtocolNo(int index, int* outNo)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!outNo) return KXLIC_ERR_INVALID_ARG;
    if (index < 0 || index > 65535) return KXLIC_ERR_INVALID_ARG;
    *outNo = kPlcProtocolBase + index;
    return KXLIC_OK;
}

// 型号字符串 → 寄存器数组（每寄存器 2 个 ASCII 字符，高字节=前一字符、低字节=后一字符；
// 尾部补 0x00；超长按 regCap 截断；非 ASCII 码元一律替成 '?'，与托管 Encoding.ASCII 同口径）。
// outCount 回填实际占用的寄存器个数。
int __stdcall KxLicPlcPackModel(const char* modelUtf8, unsigned short* outRegs, int regCap, int* outCount)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!outRegs || regCap <= 0 || !outCount) return KXLIC_ERR_INVALID_ARG;
    *outCount = 0;
    for (int i = 0; i < regCap; ++i) outRegs[i] = 0;
    std::string s = (modelUtf8 && *modelUtf8) ? std::string(modelUtf8) : std::string();
    std::wstring w;
    bool decoded = !s.empty() && Utf8ToUtf16Strict((const unsigned char*)s.data(), s.size(), w);
    size_t maxChars = (size_t)regCap * 2;
    size_t used = 0;
    if (decoded)
    {
        for (; used < w.size() && used < maxChars; ++used)
        {
            unsigned int cp = (unsigned int)(wchar_t)w[used];
            unsigned char c = (cp <= 0x7F) ? (unsigned char)cp : (unsigned char)'?';
            if (used % 2 == 0) outRegs[used / 2] = (unsigned short)((unsigned short)c << 8);
            else outRegs[used / 2] |= (unsigned short)c;
        }
    }
    else
    {
        // 非 UTF-8 输入（理论上不该发生——托管侧已按 UTF-8 封送）：逐字节按 '?' 兜底，
        // 不丢内容、不返回全 0（宁可内容脏一点，也不能让 PLC 侧读到空型号）。
        for (; used < s.size() && used < maxChars; ++used)
        {
            unsigned char c = (unsigned char)s[used];
            if (c > 0x7F) c = (unsigned char)'?';
            if (used % 2 == 0) outRegs[used / 2] = (unsigned short)((unsigned short)c << 8);
            else outRegs[used / 2] |= (unsigned short)c;
        }
    }
    *outCount = (int)((used + 1) / 2);
    return KXLIC_OK;
}

// 结果码语义（kind 0..3 → 0/1/2/3）；非法 kind 返回 KXLIC_ERR_INVALID_ARG。
int __stdcall KxLicPlcResultCode(int kind, int* outCode)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!outCode) return KXLIC_ERR_INVALID_ARG;
    int c = PlcResultCodeCore(kind);
    if (c < 0) return KXLIC_ERR_INVALID_ARG;
    *outCode = c;
    return KXLIC_OK;
}

// 握手不变量判定（旁路审计用；不改状态、不改节拍）。
int __stdcall KxLicPlcHandshakeVerdict(int channel, int reqValue, int resultValue, int* outVerdict)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!outVerdict) return KXLIC_ERR_INVALID_ARG;
    *outVerdict = PlcHandshakeVerdictCore(channel, reqValue, resultValue);
    return KXLIC_OK;
}

// 生成审计封印（16 字节）：同机跨进程稳定，可事后核验日志是否被改写。
int __stdcall KxLicPlcSeal(int kind, int value, unsigned char* outSeal, int sealCap)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!outSeal || sealCap < 16) return KXLIC_ERR_INVALID_ARG;
    PlcAuditSealCore(kind, value, outSeal);
    return KXLIC_OK;
}

// 校验审计封印：1=一致，0=不一致（-6=完整性/环境异常）。
int __stdcall KxLicPlcSealVerify(int kind, int value, const unsigned char* seal, int sealLen)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!KX_GUARD_CHECK(false)) return KXLIC_ERR_INTEGRITY;
    if (!seal || sealLen != 16) return KXLIC_ERR_INVALID_ARG;
    unsigned char expect[16];
    PlcAuditSealCore(kind, value, expect);
    unsigned char diff = 0;
    for (int i = 0; i < 16; ++i) diff |= (unsigned char)(expect[i] ^ seal[i]);
    return diff == 0 ? 1 : 0;
}
