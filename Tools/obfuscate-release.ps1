<#
=============================================================================
Kaleidoscope 主库 Release 自动混淆脚本（V2.10.12 起）

【干什么】
  把刚编译出来的未混淆 Kaleidoscope.dll（obj\<Configuration>\Kaleidoscope.dll）
  交给 Obfuscar 2.2.50 按 Tools\obfuscate.xml 模板混淆，再写到
  bin\<Configuration>\Kaleidoscope.dll（宿主引用 bin\$(Configuration) 编译产物，
  因此 Release 宿主自动拿到混淆版；Debug 不混淆，便于开发排障）。

【谁调用】
  Kaleidoscope\Kaleidoscope.csproj 末尾的 ObfuscateRelease 目标：
    AfterTargets="Build" + Condition="'$(Configuration)' == 'Release'"
  Release 下 csproj 把 CopyBuildOutputToOutputDirectory 设为 false（不让标准
  构建把 obj 的 plain DLL 复制覆盖 bin 的混淆版），bin 产物统一由本脚本产出；
  另由 RegisterReleaseObfuscatedOutput 目标把 bin\Release\Kaleidoscope.dll 登记
  进 FileWrites，保证 Clean/Rebuild 能删掉它。
  也可以手工运行：
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools\obfuscate-release.ps1
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools\obfuscate-release.ps1 -Force

【幂等 / 增量】
  Obfuscar 一次约 1~2 秒，但每次重复覆盖 bin\Kaleidoscope.dll 会刷新时间戳，
  导致引用它的宿主工程无谓重编译。脚本在 obj\<Configuration>\obfuscate-release.stamp
  里记录"输入 plain 哈希 + 模板哈希 + 输出哈希"，三项都对得上且输出文件仍是
  混淆版时直接跳过（[SKIP]）。新增 -Force 可无视 stamp 强制重混淆。

【工具获取】
  优先用仓库内缓存 Tools\obfuscar\2.2.50\Obfuscar.Console.exe（已 gitignore）；
  缺失时从 nuget.org 自动下载 obfuscar.2.2.50.nupkg 并解压到该目录。
  离线环境可用 -ObfuscarExe 指定现成 Obfuscar.Console.exe 路径。

【校验红线（失败直接 exit 1，不覆盖 bin 产物）】
  1. 输出必须存在且 Obfuscar 退出码为 0；
  2. 混淆产物中不得再有 "KxSecurityNative.dll" / "KxNative" 明文字符串
     （ASCII 与 UTF-16LE 双偏移全查）——证明 Security 确实被混淆/加密，
     防止配置写错把 Security 跳过却静默产出"假混淆"；
  3. public API 名 "LicenseGate" / "IsProductionAllowed" 必须保留
     （KeepPublicApi=true，宿主按名引用；若丢失宿主编译必炸）；
  4. Release 产物不得出现 "KX_DEV_LICENSE"（开发授权兜底红线）。

【占位符】
  Tools\obfuscate.xml 是模板，本脚本替换下列占位符后写入临时目录再交给 Obfuscar：
    %IN_PATH% %OUT_PATH% %LOG_FILE% %FRAMEWORK_PATH% %LIBS_PATH% %BIN_PATH% %MODULE_FILE%
=============================================================================
#>
[CmdletBinding()]
param(
    # 构建配置。只有 Release 会混淆；Debug 直接跳过（开发排障保留可读 IL 与 pdb）。
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    # 强制重新混淆（忽略 stamp 幂等判定）。
    [switch]$Force,

    # 可选：指定现成 Obfuscar.Console.exe（离线环境用）；缺省用 Tools\obfuscar\2.2.50。
    [string]$ObfuscarExe = '',

    # 可选：覆盖默认的未混淆输入 DLL 路径（缺省 obj\<Configuration>\Kaleidoscope.dll）。
    [string]$PlainDll = '',

    # 可选：覆盖默认的混淆输出 DLL 路径（缺省 bin\<Configuration>\Kaleidoscope.dll）。
    [string]$OutputDll = ''
)

$ErrorActionPreference = 'Stop'

function Write-Info([string]$Message) {
    Write-Host ("  [obfuscate] " + $Message)
}

function Fail([string]$Message) {
    Write-Host ("  [obfuscate][FAIL] " + $Message) -ForegroundColor Red
    exit 1
}

function Get-Sha256Hex([string]$Path) {
    return (Get-FileHash -Path $Path -Algorithm SHA256).Hash.ToUpperInvariant()
}

function Test-AsciiContains([byte[]]$Bytes, [string]$Text) {
    # 元数据名/ASCII 字面量（含 \0 分隔的 #US heap 不适用，但类型名/字符串字面量 ASCII 可查）
    $ascii = [Text.Encoding]::ASCII.GetString($Bytes)
    return $ascii.Contains($Text)
}

function Test-Utf16Contains([byte[]]$Bytes, [string]$Text) {
    # .NET #US 字符串堆里字面量是 UTF-16LE（不保证 2 字节对齐，偶/奇偏移都扫）
    foreach ($offset in 0, 1) {
        $remain = $Bytes.Length - $offset
        if ($remain -lt 2) { continue }
        $len = [int]([Math]::Floor($remain / 2)) * 2
        $chunk = [Text.Encoding]::Unicode.GetString($Bytes, $offset, $len)
        if ($chunk.Contains($Text)) { return $true }
    }
    return $false
}

function Test-BytesContainText([byte[]]$Bytes, [string]$Text) {
    return ((Test-AsciiContains $Bytes $Text) -or (Test-Utf16Contains $Bytes $Text))
}

function ConvertTo-XmlAttribute([string]$Value) {
    # 模板里占位符都写在 XML 属性里，路径可能含特殊字符，做最小替换转义
    return $Value.Replace('&', '&amp;').Replace('"', '&quot;').Replace('<', '&lt;').Replace('>', '&gt;')
}

# ---------------------------------------------------------------- 路径定位
if ($Configuration -ne 'Release') {
    Write-Info ("Configuration=" + $Configuration + " 不混淆（Release 才自动混淆）")
    exit 0
}

$toolsDir = $PSScriptRoot
$repoRoot = Split-Path -Parent $toolsDir
$libDir = Join-Path $repoRoot 'Kaleidoscope'
$templatePath = Join-Path $toolsDir 'obfuscate.xml'
$obfuscatorVersion = '2.2.50'
$toolDir = Join-Path $toolsDir 'obfuscar\2.2.50'

if (-not $PlainDll) {
    $PlainDll = Join-Path $libDir ("obj\$Configuration\Kaleidoscope.dll")
}
if (-not $OutputDll) {
    $OutputDll = Join-Path $libDir ("bin\$Configuration\Kaleidoscope.dll")
}
$logPath = Join-Path $libDir ("obj\$Configuration\obfuscate-release.log")
$stampPath = Join-Path $libDir ("obj\$Configuration\obfuscate-release.stamp")

if (-not (Test-Path -LiteralPath $templatePath)) { Fail ("找不到混淆配置模板：" + $templatePath) }
if (-not (Test-Path -LiteralPath $PlainDll)) {
    Fail ("找不到未混淆输入 DLL：" + $PlainDll + "（请先用 Release 构建 Kaleidoscope.csproj）")
}

# ---------------------------------------------------------------- 工具解析/自动下载
function Resolve-ObfuscarTool {
    param([string]$PreferredPath)
    if ($PreferredPath) {
        if (-not (Test-Path -LiteralPath $PreferredPath)) {
            Fail ("-ObfuscarExe 指定的文件不存在：" + $PreferredPath)
        }
        return (Resolve-Path -LiteralPath $PreferredPath).Path
    }
    $cached = Join-Path $toolDir 'Obfuscar.Console.exe'
    if (Test-Path -LiteralPath $cached) { return $cached }

    Write-Info ("未找到 Obfuscar " + $obfuscatorVersion + "，自动从 nuget.org 下载（缓存到 Tools\obfuscar）...")
    New-Item -ItemType Directory -Force -Path $toolDir | Out-Null
    $nupkg = Join-Path $toolDir ("obfuscar." + $obfuscatorVersion + ".nupkg")
    $zip = Join-Path $toolDir ("obfuscar." + $obfuscatorVersion + ".zip")
    $extractDir = Join-Path $toolDir ("_extract_" + [Guid]::NewGuid().ToString('N'))
    $urls = @(
        ("https://api.nuget.org/v3-flatcontainer/obfuscar/" + $obfuscatorVersion + "/obfuscar." + $obfuscatorVersion + ".nupkg"),
        ("https://www.nuget.org/api/v2/package/Obfuscar/" + $obfuscatorVersion)
    )
    $downloaded = $false
    foreach ($url in $urls) {
        try {
            Invoke-WebRequest -Uri $url -OutFile $nupkg -UseBasicParsing -TimeoutSec 120
            if ((Test-Path -LiteralPath $nupkg) -and ((Get-Item -LiteralPath $nupkg).Length -gt 100000)) {
                $downloaded = $true
                break
            }
        } catch {
            Write-Info ("下载失败（" + $url + "）：" + $_.Exception.Message)
        }
    }
    if (-not $downloaded) {
        Fail ("Obfuscar 工具下载失败。可联网后重试，或用 -ObfuscarExe 指定本机 Obfuscar.Console.exe 路径")
    }
    try {
        Copy-Item -LiteralPath $nupkg -Destination $zip -Force
        New-Item -ItemType Directory -Force -Path $extractDir | Out-Null
        Expand-Archive -LiteralPath $zip -DestinationPath $extractDir -Force
        $found = Get-ChildItem -LiteralPath $extractDir -Recurse -Filter 'Obfuscar.Console.exe' |
            Select-Object -First 1
        if (-not $found) { throw 'nupkg 解压后未找到 Obfuscar.Console.exe' }
        # nupkg 结构是 tools\*，把它平铺到 toolDir（含依赖 DLL）
        Get-ChildItem -LiteralPath $found.DirectoryName -File | ForEach-Object {
            Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $toolDir $_.Name) -Force
        }
    } catch {
        Fail ("Obfuscar 工具解压失败：" + $_.Exception.Message)
    } finally {
        Remove-Item -LiteralPath $extractDir -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $zip -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $nupkg -Force -ErrorAction SilentlyContinue
    }
    if (-not (Test-Path -LiteralPath $cached)) { Fail ("Obfuscar 工具安装后仍找不到：" + $cached) }
    return $cached
}

function Resolve-FrameworkPath {
    $x86 = ${env:ProgramFiles(x86)}
    $candidates = @()
    if ($x86) { $candidates += (Join-Path $x86 'Reference Assemblies\Microsoft\Framework\.NETFramework') }
    if ($env:ProgramFiles) { $candidates += (Join-Path $env:ProgramFiles 'Reference Assemblies\Microsoft\Framework\.NETFramework') }
    foreach ($root in $candidates) {
        if (-not (Test-Path -LiteralPath $root)) { continue }
        foreach ($ver in @('v4.7.2', 'v4.8.1', 'v4.8')) {
            $p = Join-Path $root $ver
            if (Test-Path -LiteralPath (Join-Path $p 'mscorlib.dll')) { return $p }
        }
        $dirs = Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue | Sort-Object Name -Descending
        foreach ($d in $dirs) {
            if (Test-Path -LiteralPath (Join-Path $d.FullName 'mscorlib.dll')) { return $d.FullName }
        }
    }
    if ($env:FrameworkPathOverride -and (Test-Path -LiteralPath (Join-Path $env:FrameworkPathOverride 'mscorlib.dll'))) {
        return $env:FrameworkPathOverride
    }
    return $null
}

# ---------------------------------------------------------------- 幂等检查
$plainHash = Get-Sha256Hex $PlainDll
$templateHash = Get-Sha256Hex $templatePath

if (-not $Force -and (Test-Path -LiteralPath $stampPath) -and (Test-Path -LiteralPath $OutputDll)) {
    $stamp = @{}
    foreach ($line in (Get-Content -LiteralPath $stampPath -Encoding UTF8 -ErrorAction SilentlyContinue)) {
        $idx = $line.IndexOf('=')
        if ($idx -gt 0) {
            $stamp[$line.Substring(0, $idx).Trim()] = $line.Substring($idx + 1).Trim()
        }
    }
    $outputHash = Get-Sha256Hex $OutputDll
    $stampOk = ($stamp['plain'] -eq $plainHash) -and
               ($stamp['template'] -eq $templateHash) -and
               ($stamp['output'] -eq $outputHash) -and
               ($outputHash -ne $plainHash)
    if ($stampOk) {
        Write-Info ("已是最新混淆产物，跳过（" + (Split-Path -Leaf $OutputDll) + " sha256=" + $outputHash.Substring(0, 12) + "）")
        exit 0
    }
}

$obfExe = Resolve-ObfuscarTool -PreferredPath $ObfuscarExe
$frameworkPath = Resolve-FrameworkPath
if (-not $frameworkPath) {
    Fail "未找到 .NET Framework 4.7.2 引用程序集目录（Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.2），请安装 .NET Framework 4.7.2 Targeting Pack"
}
$libsPath = Join-Path $libDir 'libs'
$binPath = Join-Path $libDir ("bin\$Configuration")
if (-not (Test-Path -LiteralPath $libsPath)) { Fail ("找不到依赖库目录：" + $libsPath) }
if (-not (Test-Path -LiteralPath $binPath)) {
    # Release 关闭了 CopyFilesToOutputDirectory 主产物复制，干净构建时依赖 DLL 复制会建目录；
    # 若目录仍未建（无 CopyLocal 依赖），这里兜底建出来供 AssemblySearchPath 使用。
    New-Item -ItemType Directory -Force -Path $binPath | Out-Null
}

# ---------------------------------------------------------------- 临时目录 + 混淆
$workRoot = Join-Path ([IO.Path]::GetTempPath()) ("kaleidoscope-obf-" + [Guid]::NewGuid().ToString('N'))
$stageDir = Join-Path $workRoot 'stage'
$outDir = Join-Path $workRoot 'out'
$workLog = Join-Path $workRoot 'obfuscar.log'
$workXml = Join-Path $workRoot 'obfuscar.xml'
$consoleLog = Join-Path $workRoot 'console.log'
$outDll = Join-Path $outDir 'Kaleidoscope.dll'

try {
    New-Item -ItemType Directory -Force -Path $stageDir, $outDir | Out-Null
    # 只放未混淆的 plain DLL（从 obj 取，避免第二次构建误把已混淆的 bin 当输入 ×）
    Copy-Item -LiteralPath $PlainDll -Destination (Join-Path $stageDir 'Kaleidoscope.dll') -Force

    $xmlText = [IO.File]::ReadAllText($templatePath, [Text.Encoding]::UTF8)
    $xmlText = $xmlText.Replace('%IN_PATH%', (ConvertTo-XmlAttribute $stageDir))
    $xmlText = $xmlText.Replace('%OUT_PATH%', (ConvertTo-XmlAttribute $outDir))
    $xmlText = $xmlText.Replace('%LOG_FILE%', (ConvertTo-XmlAttribute $workLog))
    $xmlText = $xmlText.Replace('%FRAMEWORK_PATH%', (ConvertTo-XmlAttribute $frameworkPath))
    $xmlText = $xmlText.Replace('%LIBS_PATH%', (ConvertTo-XmlAttribute $libsPath))
    $xmlText = $xmlText.Replace('%BIN_PATH%', (ConvertTo-XmlAttribute $binPath))
    $xmlText = $xmlText.Replace('%MODULE_FILE%', (ConvertTo-XmlAttribute (Join-Path $stageDir 'Kaleidoscope.dll')))
    [IO.File]::WriteAllText($workXml, $xmlText, (New-Object Text.UTF8Encoding($false)))

    Write-Info ("Obfuscar " + $obfuscatorVersion + " 混淆 Kaleidoscope.dll（Security 命名空间）...")
    & $obfExe $workXml *> $consoleLog
    $exitCode = $LASTEXITCODE
    if ($exitCode -ne 0) {
        if (Test-Path -LiteralPath $consoleLog) { Get-Content -LiteralPath $consoleLog -Encoding UTF8 -ErrorAction SilentlyContinue | Select-Object -Last 30 | ForEach-Object { Write-Host ("    " + $_) } }
        Fail ("Obfuscar 执行失败（exit=" + $exitCode + "），未覆盖 bin 产物")
    }
    if (-not (Test-Path -LiteralPath $outDll)) {
        Fail ("Obfuscar 未产出输出 DLL（" + $outDll + "），未覆盖 bin 产物")
    }

    # ---------- 校验（先全部通过才允许覆盖 bin，失败不污染发布产物）----------
    $outBytes = [IO.File]::ReadAllBytes($outDll)
    if (Test-BytesContainText $outBytes 'KxSecurityNative.dll') {
        Fail "混淆校验失败：产物仍含 KxSecurityNative.dll 明文字符串（HideStrings 未生效或 Security 被 Skip）"
    }
    if (Test-BytesContainText $outBytes 'KxNative') {
        Fail "混淆校验失败：产物仍含 KxNative 内部类型名（Security 未参与重命名）"
    }
    if (-not (Test-AsciiContains $outBytes 'LicenseGate')) {
        Fail "混淆校验失败：产物丢失 LicenseGate 公开类型名（KeepPublicApi 被关会断宿主编译）"
    }
    if (-not (Test-AsciiContains $outBytes 'IsProductionAllowed')) {
        Fail "混淆校验失败：产物丢失 IsProductionAllowed 公开成员名（KeepPublicApi 被关会断宿主编译）"
    }
    if (Test-BytesContainText $outBytes 'KX_DEV_LICENSE') {
        Fail "混淆校验失败：Release 产物出现 KX_DEV_LICENSE（开发授权兜底红线）"
    }

    # ---------- 覆盖 bin\Release + 记 stamp ----------
    $outDirPath = Split-Path -Parent $OutputDll
    if (-not (Test-Path -LiteralPath $outDirPath)) { New-Item -ItemType Directory -Force -Path $outDirPath | Out-Null }
    try {
        Copy-Item -LiteralPath $outDll -Destination $OutputDll -Force
    } catch {
        Fail ("覆盖输出 DLL 失败（文件可能被宿主/IDE 占用，请关闭后重试）：" + $OutputDll + " / " + $_.Exception.Message)
    }
    $newHash = Get-Sha256Hex $OutputDll
    $stampLines = @(
        ("plain=" + $plainHash),
        ("template=" + $templateHash),
        ("output=" + $newHash),
        ("obfuscar=" + $obfuscatorVersion),
        ("tool=" + $obfExe)
    )
    [IO.File]::WriteAllLines($stampPath, $stampLines, (New-Object Text.UTF8Encoding($false)))
    if (Test-Path -LiteralPath $logPath) { Remove-Item -LiteralPath $logPath -Force -ErrorAction SilentlyContinue }
    if (Test-Path -LiteralPath $workLog) { Copy-Item -LiteralPath $workLog -Destination $logPath -Force }

    $plainLen = (Get-Item -LiteralPath $PlainDll).Length
    $outLen = (Get-Item -LiteralPath $OutputDll).Length
    Write-Info ("混淆完成：" + $plainLen + " -> " + $outLen + " 字节，sha256=" + $newHash.Substring(0, 12) + "（" + $OutputDll + "）")
} finally {
    Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction SilentlyContinue
}
exit 0
