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

#include "include/kx_license_api.h"

#pragma comment(lib, "bcrypt.lib")
#pragma comment(lib, "crypt32.lib")
#pragma comment(lib, "advapi32.lib")
#pragma comment(lib, "ole32.lib")
#pragma comment(lib, "oleaut32.lib")
#pragma comment(lib, "wbemuuid.lib")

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

} // namespace kx_obf

#define KX_STR(lit) ([]{ static constexpr auto _kxEnc = kx_obf::MakeNarrow(lit, (unsigned char)0x5A); return kx_obf::RevealNarrow(_kxEnc, (unsigned char)0x5A); }())
#define KX_WSTR(lit) ([]{ static constexpr auto _kxEnc = kx_obf::MakeWide(lit, (unsigned char)0x6B); return kx_obf::RevealWide(_kxEnc, (unsigned char)0x6B); }())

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

// 多点特性令牌 HMAC 密钥（只用于给独立 feature 判定产出不透明令牌）
const unsigned char kTokenKey[32] = {
    0x7A, 0x3C, 0xD1, 0x59, 0xE2, 0x8B, 0x44, 0x16, 0x9F, 0x0D, 0xC7, 0x63, 0x21, 0xA8, 0x5E, 0xB4,
    0x0E, 0x72, 0x9A, 0xF1, 0x35, 0xC0, 0x6D, 0x88, 0x19, 0xB7, 0x4F, 0xD3, 0x62, 0x27, 0xAC, 0xE0
};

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
unsigned long long g_lastTamperTick = 0;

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

bool EcdsaVerifyP256(const unsigned char* data, size_t len, const unsigned char* sig, size_t sigLen)
{
    if (!data || sigLen != 64) return false;
    std::string pubKey = KX_STR("RUNTMSAAAAC3yK15WAS0/x4zoT3NM94LQKUXUxO5vURNnZqQGf04ADsYST7M/vzG/5bm9mf4IqCyGREKBPZAis1I5uEp93k4");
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

bool StateAllowedLocked()
{
    if (g_state == 2) return true; // Permanent
    if (g_state == 1)              // Trial
    {
        if (!g_hasTrialExpiry) return false;
        return TodayDaysLocal() <= g_trialExpiryDay;
    }
    return false;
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
// 自校验（integrity.dat 清单签名 + 文件哈希）与反调试（仅 KX_RELEASE_GUARD）
// ============================================================================

#ifdef KX_RELEASE_GUARD

typedef LONG (NTAPI *NtQueryInformationProcessFn)(HANDLE, ULONG, PVOID, ULONG, PULONG);

bool DebuggerDetected()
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
    }

    alignas(16) CONTEXT ctx;
    memset(&ctx, 0, sizeof(ctx));
    ctx.ContextFlags = CONTEXT_DEBUG_REGISTERS;
    if (GetThreadContext(GetCurrentThread(), &ctx))
    {
        if (ctx.Dr0 || ctx.Dr1 || ctx.Dr2 || ctx.Dr3) return true;
    }
    return false;
}

bool CheckIntegrityFresh()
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
    if (!EcdsaVerifyP256(bytes.data(), unsignedEnd, sig, 64)) return false;

    // 校验条目
    std::string unsignedPart((const char*)bytes.data(), unsignedEnd);
    size_t lineStart = 0;
    int entries = 0;
    bool first = true;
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
            if (line != KX_STR("RFIDPOSTPRO-INTEGRITY-V1")) return false;
            continue;
        }
        if (line.empty()) continue;
        if (line.size() < 64 + 3) return false;
        std::string hex = line.substr(0, 64);
        if (line[64] != ' ' || line[65] != ' ') return false;
        std::string name = line.substr(66);
        if (name.empty()) return false;
        // 拒绝路径穿越：只允许纯文件名（或子目录路径也拒绝 ..）
        if (name.find("..") != std::string::npos || name.find(':') != std::string::npos) return false;
        std::vector<unsigned char> fb;
        std::wstring wname = Utf16(name);
        if (!ReadFileBytes(g_exeDir + L"\\" + wname, fb)) return false;
        unsigned char fh[32];
        if (!Sha256(fb.data(), fb.size(), fh)) return false;
        if (!EqualsNoCaseA(HexUpper(fh, 32), hex)) return false;
        ++entries;
    }
    return entries > 0;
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

#endif // KX_RELEASE_GUARD

bool EnsureIntegrity(bool force)
{
#ifdef KX_RELEASE_GUARD
    ULONGLONG now = GetTickCount64();
    if (!force && g_integrityChecked && now - g_integrityTick < 300000ULL)
        return g_integrityOk;
    // 不设粘滞失败：杀软短暂占用/读盘抖动造成的失败允许下次 Refresh/5 分钟重试恢复
    //（篡改态的签名/哈希校验本身不会因重试通过；安全不降级，只避免工业现场误锁死）。
    bool ok = CheckIntegrityFresh();
    g_integrityOk = ok;
    g_integrityChecked = true;
    g_integrityTick = now;
    return ok;
#else
    (void)force;
    return true;
#endif
}

bool GuardOk(bool forceIntegrity)
{
#ifdef KX_RELEASE_GUARD
    if (DebuggerDetected()) return false;
    if (!EnsureIntegrity(forceIntegrity)) return false;
    return true;
#else
    (void)forceIntegrity;
    return true;
#endif
}

} // namespace

// ============================================================================
// 导出
// ============================================================================

int __stdcall KxLicInit(const wchar_t* stateIniPath, const wchar_t* regRoot,
                        unsigned short productId, const wchar_t* builtOn)
{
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
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (g_iniPath.empty()) KxLicInit(nullptr, nullptr, kProdHuaJi, nullptr);
    RefreshCoreLocked();
    return KXLIC_OK;
}

int __stdcall KxLicGetState(int* state, int* trialDaysLeft, wchar_t* reason, int reasonCap)
{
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
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!yyyyMmDd || cap <= 0) return KXLIC_ERR_INVALID_ARG;
    if (!g_hasTrialExpiry) { yyyyMmDd[0] = L'\0'; return KXLIC_OK; }
    CopyW(FormatDateDay(g_trialExpiryDay), yyyyMmDd, cap);
    return KXLIC_OK;
}

int __stdcall KxLicGetFingerprint(char* fp8Hex, int cap, wchar_t* err, int errCap)
{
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
    if (!out || cap <= 0) return KXLIC_ERR_INVALID_ARG;
    std::wstring cpu = WmiFirstValue(KX_WSTR(L"SELECT ProcessorId FROM Win32_Processor"), KX_WSTR(L"ProcessorId"));
    if (cpu.empty()) { out[0] = L'\0'; return KXLIC_ERR_INTERNAL; }
    CopyW(cpu, out, cap);
    return KXLIC_OK;
}

int __stdcall KxLicNewChallenge(char* ch8Hex, int cap)
{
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
    if (!out || cap <= 0) return KXLIC_ERR_INVALID_ARG;
    std::string p = DevicePrefix(productId);
    if (p.empty()) { out[0] = '\0'; return KXLIC_ERR_INVALID_ARG; }
    CopyA(p, out, cap);
    return KXLIC_OK;
}

int __stdcall KxLicGetProductName(unsigned short productId, wchar_t* out, int cap)
{
    if (!out || cap <= 0) return KXLIC_ERR_INVALID_ARG;
    CopyW(ProductName(productId), out, cap);
    return KXLIC_OK;
}

int __stdcall KxLicTryActivate(const char* code, const char* challenge, wchar_t* err, int errCap)
{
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
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    IniWriteValue(g_iniPath, KX_WSTR(L"License"), KX_WSTR(L"Fingerprint"), L"");
    IniWriteValue(g_iniPath, KX_WSTR(L"License"), KX_WSTR(L"LicenseCode"), L"");
    return KXLIC_OK;
}

int __stdcall KxLicIsAllowed(void)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!StateAllowedLocked()) return 0;
    if (!GuardOk(false)) return 0;
    return 1;
}

int __stdcall KxLicCheckFeature(int featureId, uint64_t nonce, unsigned char* outToken, int tokenCap)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    if (!GuardOk(false))
    {
#ifdef KX_RELEASE_GUARD
        SoftFailDelay();
#endif
        return KXLIC_ERR_INTEGRITY;
    }
    if (!StateAllowedLocked())
        return g_state == 3 ? KXLIC_ERR_EXPIRED : KXLIC_ERR_NOT_ACTIVATED;
    if (!outToken || tokenCap < 16) return KXLIC_ERR_INVALID_ARG;

    // token = HMAC-SHA256(key, featureId(LE32)||nonce(LE64)||state(LE32)||fp8)[0..15]
    unsigned char msg[4 + 8 + 4 + 32];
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
    unsigned char mac[32];
    HmacSha256(kTokenKey, sizeof(kTokenKey), msg, 16 + fpLen, mac);
    memcpy(outToken, mac, 16);
    return KXLIC_OK;
}

int __stdcall KxLicSelfCheck(void)
{
    std::lock_guard<std::recursive_mutex> lk(g_mu);
    return GuardOk(true) ? KXLIC_OK : KXLIC_ERR_INTEGRITY;
}
