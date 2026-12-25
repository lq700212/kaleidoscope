# =============================================================================
# 生成 / 校验 Release 完整性清单 integrity.dat（库侧通用工具）
#
# 干什么：
#   对发布目录里的「受保护文件」计算 SHA256，生成 unsigned 文本：
#     首行 = header（缺省 RFIDPOSTPRO-INTEGRITY-V1，与 native 校验核约定一致）
#     可选第二行 = "VERSION <版本号>"（传 -Version 时生成；native 与 exe 文件版本比对，防旧清单配新文件）
#     每行 = "<64位小写hex>  <文件名>"（两个空格；允许 x64\SQLite.Interop.dll 这类子目录相对路径）
#   再用宿主提供的签发私钥（ECDSA P-256 / SHA256）签 unsigned 全部字节，
#   输出 integrity.dat = unsigned + "SIG <base64 签名>\n"（UTF-8 无 BOM）。
#   native 授权核在 KX_RELEASE_GUARD 构建下读 exe 同目录 integrity.dat 验签 + 逐文件核哈希。
#
# 【密钥分离】完整性验签公钥由 -PubKeyB64 传入（缺省沿用旧激活公钥保持兼容）。
#   宿主应使用独立的完整性签发私钥（如 tools/IntegrityKey/）与对应 -PubKeyB64，与激活码私钥分开；
#   native 侧用 build-native.ps1 -IntegrityPubKeyB64 注入同一把公钥。
#
# 【红线】integrity.dat 必须基于最终定稿（已混淆）的受保护文件生成；
#   生成之后受保护文件一个字节都不能再改（复制到别处不影响）。
#
# 用法：
#   # 生成并自检
#   powershell -ExecutionPolicy Bypass -File Tools\make-integrity.ps1 `
#       -TargetDir <发布目录> -Files 'App.exe,Core.dll,Kaleidoscope.dll,KxSecurityNative.dll' `
#       -KeyFile <私钥路径> [-PubKeyB64 <公钥>] [-Version 0.0.76]
#   # 只校验已有 integrity.dat（验签 + 全部条目哈希复核）
#   powershell -ExecutionPolicy Bypass -File Tools\make-integrity.ps1 -Verify -TargetDir <发布目录> [-PubKeyB64 <公钥>] [-Version 0.0.76]
#
# 参数：
#   -TargetDir  目标目录（exe / dll / integrity.dat 所在目录），必填
#   -Files      受保护文件名列表（逗号或分号分隔；只允许目录内相对路径，可带子目录，不能含 .. 或盘符）
#   -KeyFile    签发私钥文件路径（仅生成模式需要；支持 KXLSK2: DPAPI 保护格式）
#   -Header     清单首行 header（缺省 RFIDPOSTPRO-INTEGRITY-V1，勿随意改）
#   -PubKeyB64  验签公钥 Base64（缺省 = 激活公钥，兼容旧宿主；分离密钥时传完整性专用公钥）
#   -Version    写入清单的 VERSION 行（生产版本号，如 0.0.76）；校验模式传相同值会核对
#   -Verify     只做校验，不生成
#   -SkipSignerBuild 跳过自动构建 IntegritySigner（已构建过时用）
#
# 退出码：0 成功；非 0 失败（打印 FAIL 原因）。
# =============================================================================
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$TargetDir,
    [string]$Files = '',
    [string]$KeyFile = '',
    [string]$Header = 'RFIDPOSTPRO-INTEGRITY-V1',
    [string]$PubKeyB64 = 'RUNTMSAAAAC3yK15WAS0/x4zoT3NM94LQKUXUxO5vURNnZqQGf04ADsYST7M/vzG/5bm9mf4IqCyGREKBPZAis1I5uEp93k4',
    [string]$Version = '',
    [switch]$Verify,
    [switch]$SkipSignerBuild
)

$ErrorActionPreference = 'Stop'
$toolsDir = $PSScriptRoot
$signerProj = Join-Path $toolsDir 'IntegritySigner\IntegritySigner.csproj'
$signerExe = Join-Path $toolsDir 'IntegritySigner\bin\Release\IntegritySigner.exe'

# 公开验签公钥默认值（旧宿主兼容，与激活公钥同值）；分离密钥时由 -PubKeyB64 覆盖
$defaultPubKeyB64 = $PubKeyB64

function Write-Info([string]$Message) {
    Write-Host ("  [integrity] " + $Message)
}

function Fail([string]$Message) {
    Write-Host ("  [integrity][FAIL] " + $Message) -ForegroundColor Red
    exit 1
}

function Get-Sha256Hex([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Test-Hex64([string]$Text) {
    return ($Text -match '^[0-9a-fA-F]{64}$')
}

# 按 native CheckIntegrityFresh 的同一规则校验一个 integrity.dat：
#   1) 切分 unsigned / SIG base64（最后一行 "\nSIG <b64>"）
#   2) 用公开公钥对 unsigned 全部字节做 ECDSA P-256 SHA256 验签
#   3) 逐条核对文件名合法、文件存在、SHA256 一致、至少 1 条有效条目
function Test-Integrity([string]$Dir, [string]$IntegrityPath, [string]$ExpectedHeader, [string]$ExpectedVersion) {
    if (-not (Test-Path -LiteralPath $IntegrityPath -PathType Leaf)) {
        Fail ("找不到完整性清单：" + $IntegrityPath)
    }
    $bytes = [IO.File]::ReadAllBytes($IntegrityPath)
    if ($bytes.Length -lt 32) { Fail ("integrity.dat 过短：" + $bytes.Length + " 字节") }
    $utf8 = New-Object System.Text.UTF8Encoding($false, $true)
    try { $content = $utf8.GetString($bytes) } catch { Fail 'integrity.dat 不是合法 UTF-8' }

    $sigPos = $content.LastIndexOf("`nSIG ")
    if ($sigPos -lt 0) {
        if ($content.StartsWith('SIG ')) {
            $unsignedEnd = 0
            $b64Start = 4
        } else {
            Fail 'integrity.dat 找不到 SIG 签名行'
        }
    } else {
        $unsignedEnd = $sigPos + 1   # 含前一行换行（与 native unsignedEnd 同口径）
        $b64Start = $sigPos + 5      # 跳过 "\nSIG "
    }
    $b64 = $content.Substring($b64Start).Trim()
    if (-not $b64) { Fail 'integrity.dat 的 SIG 行没有签名内容' }
    try { $sigBytes = [Convert]::FromBase64String($b64) } catch { Fail 'SIG 不是合法 Base64' }
    if ($sigBytes.Length -ne 64) { Fail ("SIG 长度应为 64 字节，实际 " + $sigBytes.Length) }

    # 验签：SHA256(unsigned 全字节) + CNG ECC 公钥 + ECDSA P-256（IEEE P1363 r||s 64 字节）
    # 注意：签名覆盖的是 UTF-8 字节，不能拿字符索引 $unsignedEnd 直接当字节数。
    # 清单文件名含中文（如 烧屏测试控制中心.exe）时一个汉字占 3 字节，字符索引会短于
    # 实际 unsigned 字节数 → 验签必失败（库侧实测踩坑）。按字符串重编码回 UTF-8 字节最稳。
    $unsignedText = $content.Substring(0, $unsignedEnd)
    $unsignedBytes = $utf8.GetBytes($unsignedText)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try
    {
        $hash = $sha.ComputeHash($unsignedBytes)
    } finally {
        $sha.Dispose()
    }
    $cngKey = $null
    $ecdsa = $null
    try {
        $pubBlob = [Convert]::FromBase64String($defaultPubKeyB64)
        $cngKey = [System.Security.Cryptography.CngKey]::Import($pubBlob, [System.Security.Cryptography.CngKeyBlobFormat]::EccPublicBlob)
        $ecdsa = New-Object System.Security.Cryptography.ECDsaCng($cngKey)
        $sigOk = $ecdsa.VerifyHash($hash, $sigBytes)
    } catch {
        Fail ("验签执行异常：" + $_.Exception.Message)
    } finally {
        if ($ecdsa) { $ecdsa.Dispose() }
        if ($cngKey) { $cngKey.Dispose() }
    }
    if (-not $sigOk) { Fail 'integrity.dat 签名验证不通过（unsigned 被改动或签名与公钥不匹配）' }

    # 解析条目（只解析 unsigned 部分；行尾 \r/空格容错与 native 相同）
    # 注：$unsignedText 已在验签前按字符索引切好（$content.Substring(0, $unsignedEnd)）。
    $lines = $unsignedText.Split("`n")
    $first = $true
    $count = 0
    $seenVersion = $false
    foreach ($rawLine in $lines) {
        $line = $rawLine.TrimEnd("`r", ' ')
        if ($first) {
            $first = $false
            if ($line -ne $ExpectedHeader) {
                Fail ("清单首行 header 不匹配：期望 '" + $ExpectedHeader + "'，实际 '" + $line + "'")
            }
            continue
        }
        if ($line -eq '') { continue }
        if ($line.StartsWith('VERSION ')) {
            $ver = $line.Substring(8).Trim()
            if (-not $ver) { Fail '清单 VERSION 行为空' }
            if ($seenVersion) { Fail '清单出现重复 VERSION 行' }
            if ($ExpectedVersion -and ($ver -ne $ExpectedVersion)) {
                Fail ("清单 VERSION 不匹配：期望 " + $ExpectedVersion + "，实际 " + $ver)
            }
            $seenVersion = $true
            continue
        }
        if ($line.Length -lt 67) { Fail ("清单条目格式非法：" + $line) }
        $hex = $line.Substring(0, 64)
        if (-not (Test-Hex64 $hex)) { Fail ("清单条目哈希非法：" + $line) }
        if ($line[64] -ne ' ' -or $line[65] -ne ' ') {
            Fail ("清单条目分隔符非法（须为两个空格）：" + $line)
        }
        $name = $line.Substring(66)
        if (-not $name) { Fail '清单条目缺少文件名' }
        if ($name.Contains('..') -or $name.Contains(':') -or $name.StartsWith('\') -or $name.StartsWith('/')) {
            Fail ("清单条目拒绝路径穿越/绝对路径：" + $name)
        }
        $filePath = Join-Path $Dir ($name.Replace('/', '\'))
        if (-not (Test-Path -LiteralPath $filePath -PathType Leaf)) {
            Fail ("清单文件不存在：" + $name)
        }
        $actual = Get-Sha256Hex $filePath
        if ($actual -ine $hex) {
            Fail ("文件哈希与清单不一致：" + $name + "（清单 " + $hex.Substring(0, 12) + "，实际 " + $actual.Substring(0, 12) + "）")
        }
        $count++
    }
    if ($first) { Fail 'integrity.dat 缺少首行 header' }
    if ($count -lt 1) { Fail 'integrity.dat 至少需要 1 条有效条目' }
    return $count
}

# ---------------------------------------------------------------- 目标目录
if (-not (Test-Path -LiteralPath $TargetDir -PathType Container)) {
    Fail ("目标目录不存在：" + $TargetDir)
}
$targetFull = (Resolve-Path -LiteralPath $TargetDir).Path
$integrityPath = Join-Path $targetFull 'integrity.dat'

# ---------------------------------------------------------------- 校验模式
if ($Verify) {
    $count = Test-Integrity $targetFull $integrityPath $Header $Version
    Write-Info ("校验 PASS：integrity.dat 签名有效，共 " + $count + " 个受保护文件哈希一致（" + $targetFull + "）")
    exit 0
}

# ---------------------------------------------------------------- 生成模式
$fileList = @($Files -split '[,;]' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
if ($fileList.Count -lt 1) { Fail '生成模式必须用 -Files 指定受保护文件名列表（逗号或分号分隔）' }
if (-not $KeyFile) { Fail '生成模式必须用 -KeyFile 指定签发私钥文件路径' }
if (-not (Test-Path -LiteralPath $KeyFile -PathType Leaf)) {
    Fail ("签发私钥文件不存在：" + $KeyFile)
}
$keyFull = (Resolve-Path -LiteralPath $KeyFile).Path

if (-not $SkipSignerBuild) {
    if (-not (Test-Path -LiteralPath $signerProj -PathType Leaf)) {
        Fail ("找不到 IntegritySigner 工程：" + $signerProj)
    }
    $buildOut = @(& dotnet build $signerProj -c Release --nologo -v q 2>&1)
    if ($LASTEXITCODE -ne 0) {
        $buildOut | Select-Object -Last 20 | ForEach-Object { Write-Host ("    " + $_) }
        Fail ("IntegritySigner 构建失败（退出码 " + $LASTEXITCODE + "）")
    }
}
if (-not (Test-Path -LiteralPath $signerExe -PathType Leaf)) {
    Fail ("找不到 IntegritySigner.exe：" + $signerExe)
}

# 组装 unsigned（去重保序；允许目录内相对子路径，如 x64\SQLite.Interop.dll）
$entries = New-Object System.Collections.Generic.List[string]
$entries.Add($Header)
if ($Version) { $entries.Add('VERSION ' + $Version.Trim()) }
$seen = @{}
foreach ($f in $fileList) {
    $norm = $f.Replace('/', '\')
    if ($seen.ContainsKey($norm)) { continue }
    $seen[$norm] = $true
    if ($norm.Contains('..') -or $norm.Contains(':') -or $norm.StartsWith('\') -or $norm.EndsWith('\')) {
        Fail ("受保护文件名非法（只允许目录内相对路径，不能含 .. 或盘符）：" + $f)
    }
    $p = Join-Path $targetFull $norm
    if (-not (Test-Path -LiteralPath $p -PathType Leaf)) {
        Fail ("受保护文件不存在：" + $f + "（" + $targetFull + "）")
    }
    $h = Get-Sha256Hex $p
    $entries.Add(($h + '  ' + $norm))
}
if ($entries.Count -lt 2) { Fail '受保护文件列表为空' }
$unsignedText = ($entries -join "`n") + "`n"

$workDir = Join-Path ([IO.Path]::GetTempPath()) ('kx-integrity-' + [Guid]::NewGuid().ToString('N'))
$unsignedFile = Join-Path $workDir 'integrity.unsigned.txt'
$sigFile = Join-Path $workDir 'integrity.sig.b64'
try {
    New-Item -ItemType Directory -Force -Path $workDir | Out-Null
    [IO.File]::WriteAllText($unsignedFile, $unsignedText, (New-Object System.Text.UTF8Encoding($false)))

    & $signerExe $unsignedFile $keyFull $sigFile
    if ($LASTEXITCODE -ne 0) {
        Fail ("IntegritySigner 签名失败（退出码 " + $LASTEXITCODE + "）")
    }
    $sigB64 = ([IO.File]::ReadAllText($sigFile, [System.Text.Encoding]::UTF8)).Trim()
    try { $sigLen = [Convert]::FromBase64String($sigB64).Length } catch { $sigLen = 0 }
    if ($sigLen -ne 64) { Fail ("签名输出不是 64 字节（实际 " + $sigLen + "）") }

    $integrityText = $unsignedText + 'SIG ' + $sigB64 + "`n"
    [IO.File]::WriteAllText($integrityPath, $integrityText, (New-Object System.Text.UTF8Encoding($false)))
} finally {
    Remove-Item -LiteralPath $workDir -Recurse -Force -ErrorAction SilentlyContinue
}

# 生成后立刻按 native 同口径自检一遍，避免写坏清单流入发布目录
$count = Test-Integrity $targetFull $integrityPath $Header $Version
Write-Info ("已生成并校验 PASS：" + $integrityPath + "（" + $count + " 个受保护文件）")
exit 0
