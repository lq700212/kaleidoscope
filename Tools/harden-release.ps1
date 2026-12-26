# =============================================================================
# Release 加固统一入口（库侧，所有宿主共用）
#
# 干什么（按顺序）：
#   1. 编译 KX_RELEASE_GUARD 版 KxSecurityNative.dll（反调试 + integrity.dat 自校验）
#      并覆盖到目标发布目录；
#   2. 扫描 native 敏感明文（公钥/产品名/注册表路径/WMI 查询/integrity 头等）确认
#      编译期去明文生效（ASCII + UTF-16LE 双偏移）；
#   3. 若目标目录有 Kaleidoscope.dll，断言库 Release 混淆指纹（Security 内部名/
#      字符串已隐藏、public API 名保留、不含 KX_DEV_LICENSE）；
#   4. 调用 make-integrity.ps1 对最终定稿的受保护文件生成并签名 integrity.dat；
#   5. 再调 make-integrity.ps1 -Verify 复核（验签 + 全部条目哈希一致）。
#
# 【使用顺序红线】必须先完成宿主混淆 / 所有文件替换，把最终文件放进 TargetDir，
#   再运行本脚本；生成 integrity.dat 之后受保护文件一个字节都不能再改。
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File Tools\harden-release.ps1 `
#       -TargetDir <发布目录> -Files 'App.exe,Core.dll,Kaleidoscope.dll' `
#       -KeyFile <LicenseSignKey.dat 路径>
#
# 参数：
#   -TargetDir   目标目录（最终发布文件所在目录），必填
#   -Files       受保护文件名列表（逗号或分号分隔），必填；脚本会自动把
#                KxSecurityNative.dll 加进清单（guard 自身必须受保护，防被替换绕过）
#   -KeyFile     签发私钥文件路径，必填
#   -Header      清单首行 header（缺省 RFIDPOSTPRO-INTEGRITY-V1）
#   -ForceNative 强制重编 guard native（忽略源文件 stamp）
#   -SkipLibraryCheck 跳过 Kaleidoscope.dll 混淆指纹断言（无该 DLL 的宿主可不用传，
#                脚本默认仅在文件存在时检查）
#   -SkipNative  跳过 guard native 构建：宿主发布链需要「native -> 代码签名 -> 清单」
#                顺序时，先自行调 Tools/build-native.ps1 -ReleaseGuard，再带本开关调用；
#                此时仍会校验 native 存在并扫描明文，只是不再重编。
#   -AllowRenamedPublicApi 宿主把 Kaleidoscope.dll 与自家程序集放进同一批 Obfuscar
#                全量改名（KeepPublicApi=false）时用：跳过「LicenseGate /
#                IsProductionAllowed 必须保留」两条正向断言（这两个名字会被二次改名）；
#                负向断言（无 KxSecurityNative.dll 明文 / 无 KxNative / 无 KX_DEV_LICENSE）
#                照旧生效。
#   -PubKeyB64   完整性清单验签公钥（与宿主 -KeyFile 配对的独立完整性公钥；缺省=激活公钥）
#   -Version     写入清单的 VERSION 行（如 0.0.76；native 与 exe 文件版本比对防旧清单配新文件）
#   -IntegrityPubKeyB64  非 -SkipNative 时传给 build-native.ps1 的完整性验签公钥（嵌入 native 常量）
#   -RequireIntegrityVersion 非 -SkipNative 时传给 build-native.ps1：清单必须有 VERSION 行
# =============================================================================
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$TargetDir,
    [Parameter(Mandatory = $true)]
    [string]$Files,
    [Parameter(Mandatory = $true)]
    [string]$KeyFile,
    [string]$Header = 'RFIDPOSTPRO-INTEGRITY-V1',
    [switch]$ForceNative,
    [switch]$SkipLibraryCheck,
    [switch]$SkipNative,
    [switch]$AllowRenamedPublicApi,
    [string]$PubKeyB64 = '',
    [string]$Version = '',
    [string]$IntegrityPubKeyB64 = '',
    [switch]$RequireIntegrityVersion
)

$ErrorActionPreference = 'Stop'
$toolsDir = $PSScriptRoot
$buildNative = Join-Path $toolsDir 'build-native.ps1'
$makeIntegrity = Join-Path $toolsDir 'make-integrity.ps1'

function Write-Step([string]$Message) {
    Write-Host ("[harden] " + $Message)
}

function Fail([string]$Message) {
    Write-Host ("[harden][FAIL] " + $Message) -ForegroundColor Red
    exit 1
}

function Get-Sha256Hex([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant()
}

function Test-AsciiContains([byte[]]$Bytes, [string]$Text) {
    return ([System.Text.Encoding]::ASCII.GetString($Bytes)).Contains($Text)
}

function Test-Utf16Contains([byte[]]$Bytes, [string]$Text) {
    foreach ($offset in 0, 1) {
        $remain = $Bytes.Length - $offset
        if ($remain -lt 2) { continue }
        $len = [int]([Math]::Floor($remain / 2)) * 2
        $chunk = [System.Text.Encoding]::Unicode.GetString($Bytes, $offset, $len)
        if ($chunk.Contains($Text)) { return $true }
    }
    return $false
}

function Test-BytesContainText([byte[]]$Bytes, [string]$Text) {
    return ((Test-AsciiContains $Bytes $Text) -or (Test-Utf16Contains $Bytes $Text))
}

if (-not (Test-Path -LiteralPath $TargetDir -PathType Container)) {
    Fail ("目标目录不存在：" + $TargetDir)
}
$targetFull = (Resolve-Path -LiteralPath $TargetDir).Path

# ---------------------------------------------------------------- 1. guard native
$nativeDll = Join-Path $targetFull 'KxSecurityNative.dll'
if ($SkipNative) {
    # 宿主自行构建过 guard native（典型原因：必须在 signtool 签名之前产出，签名后哈希才进清单）
    Write-Step '跳过 guard native 构建（-SkipNative），复用目标目录现有产物'
    if (-not (Test-Path -LiteralPath $nativeDll -PathType Leaf)) {
        Fail ('-SkipNative 但目标目录没有 KxSecurityNative.dll：' + $nativeDll)
    }
} else {
    Write-Step ('构建 ReleaseGuard 版 KxSecurityNative.dll → ' + $targetFull)
    $nativeArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $buildNative,
        '-Configuration', 'Release', '-ReleaseGuard', '-OutDir', $targetFull)
    if ($ForceNative) { $nativeArgs += '-Force' }
    if ($IntegrityPubKeyB64) { $nativeArgs += @('-IntegrityPubKeyB64', $IntegrityPubKeyB64) }
    # 清单首行 header 同样传给 native（复用同一个 $Header 变量 → native 期望的 header
    # 与清单实际首行永远一致，不会出现清单写新 header、native 还认旧 header 的错配）。
    if ($Header) { $nativeArgs += @('-IntegrityHeader', $Header) }
    if ($RequireIntegrityVersion) { $nativeArgs += '-RequireIntegrityVersion' }
    & powershell @nativeArgs
    if ($LASTEXITCODE -ne 0) { Fail ('build-native.ps1 失败（退出码 ' + $LASTEXITCODE + '）') }
    if (-not (Test-Path -LiteralPath $nativeDll -PathType Leaf)) {
        Fail ('guard native 产物不存在：' + $nativeDll)
    }
}

# ---------------------------------------------------------------- 2. native 明文扫描
Write-Step '扫描 native 敏感明文（应全部为编译期去明文后的密文）'
$nativeBytes = [IO.File]::ReadAllBytes($nativeDll)
$secretNeedles = @(
    'RUNTMSAAAAC3yK15WAS0',
    'HuaJiVision',
    'MachineGuid',
    'NtQueryInformationProcess',
    'Win32_BaseBoard',
    'Win32_DiskDrive',
    'Win32_Processor',
    'ROOT\CIMV2',
    'SELECT SerialNumber',
    'RFIDPOSTPRO-INTEGRITY-V1',
    'LicenseState.ini',
    'integrity.dat',
    'Fingerprint',
    'LicenseCode',
    'RFIDPostPro.exe',
    'ntdll.dll'
)
if ($PubKeyB64) {
    $needleLen = [Math]::Min(18, $PubKeyB64.Length)
    if ($needleLen -gt 0) { $secretNeedles += $PubKeyB64.Substring(0, $needleLen) }
}
$leaks = New-Object System.Collections.Generic.List[string]
foreach ($needle in $secretNeedles) {
    if (Test-BytesContainText $nativeBytes $needle) { $leaks.Add($needle) }
}
if ($leaks.Count -gt 0) {
    Fail ('native 敏感明文未消除：' + ($leaks -join ', '))
}
Write-Step ('native 明文扫描 PASS（sha256=' + (Get-Sha256Hex $nativeDll).Substring(0, 12) + '）')

# ---------------------------------------------------------------- 3. 库混淆指纹
if (-not $SkipLibraryCheck) {
    $libDll = Join-Path $targetFull 'Kaleidoscope.dll'
    if (Test-Path -LiteralPath $libDll -PathType Leaf) {
        Write-Step '断言 Kaleidoscope.dll Release 混淆指纹'
        $libBytes = [IO.File]::ReadAllBytes($libDll)
        if (Test-BytesContainText $libBytes 'KxSecurityNative.dll') {
            Fail 'Kaleidoscope.dll 仍含 KxSecurityNative.dll 明文（Security 未混淆/HideStrings 未生效）'
        }
        if (Test-BytesContainText $libBytes 'KxNative') {
            Fail 'Kaleidoscope.dll 仍含 KxNative 内部类型名（Security 未重命名）'
        }
        if (Test-BytesContainText $libBytes 'KX_DEV_LICENSE') {
            Fail 'Kaleidoscope.dll 含 KX_DEV_LICENSE（混入了 Debug 开发授权兜底，发布红线）'
        }
        if (-not $AllowRenamedPublicApi) {
            # 仅对「库内混淆 + KeepPublicApi=true」的宿主成立；全量改名宿主这两个名字已被
            # 二次改名，传 -AllowRenamedPublicApi 跳过（否则发布链必然误报失败）。
            if (-not (Test-AsciiContains $libBytes 'LicenseGate')) {
                Fail 'Kaleidoscope.dll 丢失 LicenseGate 公开类型名（KeepPublicApi 被关会断宿主编译）'
            }
            if (-not (Test-AsciiContains $libBytes 'IsProductionAllowed')) {
                Fail 'Kaleidoscope.dll 丢失 IsProductionAllowed 公开成员名'
            }
        }
        Write-Step ('Kaleidoscope.dll 混淆指纹 PASS（sha256=' + (Get-Sha256Hex $libDll).Substring(0, 12) + '）')
    } else {
        Write-Step '目标目录无 Kaleidoscope.dll，跳过库混淆指纹断言'
    }
}

# ---------------------------------------------------------------- 4. 生成 integrity.dat
$fileList = @($Files -split '[,;]' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($fileList.Count -lt 1) { Fail '-Files 不能为空' }
if ($fileList -notcontains 'KxSecurityNative.dll') {
    $fileList += 'KxSecurityNative.dll'
    Write-Step '受保护清单自动补入 KxSecurityNative.dll（guard 自身必须受保护）'
}
Write-Step ('生成并签名 integrity.dat（受保护文件 ' + $fileList.Count + ' 个）')
$fileArg = ($fileList -join ',')
$miArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $makeIntegrity,
    '-TargetDir', $targetFull, '-Files', $fileArg, '-KeyFile', $KeyFile, '-Header', $Header)
if ($PubKeyB64) { $miArgs += @('-PubKeyB64', $PubKeyB64) }
if ($Version) { $miArgs += @('-Version', $Version) }
& powershell @miArgs
if ($LASTEXITCODE -ne 0) { Fail ('make-integrity.ps1 生成失败（退出码 ' + $LASTEXITCODE + '）') }

# ---------------------------------------------------------------- 5. 复核
Write-Step '复核 integrity.dat（验签 + 全部条目哈希）'
$verifyArgs = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $makeIntegrity,
    '-Verify', '-TargetDir', $targetFull, '-Header', $Header)
if ($PubKeyB64) { $verifyArgs += @('-PubKeyB64', $PubKeyB64) }
if ($Version) { $verifyArgs += @('-Version', $Version) }
& powershell @verifyArgs
if ($LASTEXITCODE -ne 0) { Fail ('make-integrity.ps1 -Verify 失败（退出码 ' + $LASTEXITCODE + '）') }

$integrityPath = Join-Path $targetFull 'integrity.dat'
Write-Step ('加固完成：' + $targetFull)
Write-Step ('  KxSecurityNative.dll sha256 = ' + (Get-Sha256Hex $nativeDll))
Write-Step ('  integrity.dat         sha256 = ' + (Get-Sha256Hex $integrityPath))
exit 0
