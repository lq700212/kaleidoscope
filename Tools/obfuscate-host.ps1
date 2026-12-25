<#
=============================================================================
 宿主 Release 混淆统一入口（库侧通用，V2.11.1 起，所有宿主共用；V2.11.3 加 -ProjectDir 约定模式）

 干什么：
   宿主发布链把「未混淆输出目录」交给 Obfuscar 之前，都要重复做四件事：
   定位工具、替换配置模板里的路径占位符、执行混淆、断言混淆真的生效
   （敏感名字/字符串消失、必须保留的契约名仍在）。此前每个宿主各写一套
   （RFIDPostPro 内联在 build-release.ps1，CureLine 用 ConfuserEx 且漏配
   Kaleidoscope.dll），断言经常漏写。这里收口成一份，宿主只维护自己的
   obfuscar.xml（模块清单 + Skip 规则）。

 用法（宿主发布链，二选一）：
   ① 约定模式（V2.11.3 起，推荐）——宿主工程根目录放一份改好的 obfuscar.xml：
      powershell -NoProfile -ExecutionPolicy Bypass -File Tools\obfuscate-host.ps1 `
          -ProjectDir <宿主工程根目录> `
          -VerifyPlaintextGone 'TagPipeline,LicenseGate' -ForbidAscii 'KX_DEV_LICENSE'
      默认取 <ProjectDir> 下的：
          Config  = <ProjectDir>\obfuscar.xml
          InPath  = <ProjectDir>\bin\Release
          OutPath = <ProjectDir>\bin\Obfuscated
      显式传 -Config / -InPath / -OutPath 时以显式值为准（可只覆盖其中一项）。
   ② 显式模式（V2.11.1 起旧调用方式，完全兼容）：
      powershell -NoProfile -ExecutionPolicy Bypass -File Tools\obfuscate-host.ps1 `
          -Config <宿主 obfuscar.xml> -InPath <未混淆目录> -OutPath <混淆输出目录> `
          -VerifyPlaintextGone 'TagPipeline,LicenseGate' -ForbidAscii 'KX_DEV_LICENSE'

   接入三步：
     1) 复制 Tools\obfuscate-host.template.xml 到宿主工程根目录改名为 obfuscar.xml，
        按注释改模块清单 / Skip 规则（4 个占位符保留，不要写死路径）；
     2) 宿主发布链构建 Release 后调用本脚本（约定模式或显式模式）；
     3) 本脚本只混淆 Module 列出的程序集到「干净的 OutPath」并断言通过后，宿主
        发布脚本再补拷不在 Module 里的未混淆依赖（Kaleidoscope.UI.WinForms.dll /
        第三方 dll / KxSecurityNative.dll）与原生 interop、配置等。

   配置模板占位符（本脚本按本次实际路径替换后交给 Obfuscar）：
     %IN_PATH%        未混淆输入目录（V2.11.3 起模板必须包含）
     %OUT_PATH%       混淆输出目录（不存在自动创建；V2.11.3 起模板必须包含）
     %LOG_FILE%       Obfuscar 日志文件（缺省临时目录）
     %FRAMEWORK_PATH% .NET Framework 引用程序集目录（自动定位 v4.7.2）

 参数：
   -Config               宿主 Obfuscar 配置模板（未传 -ProjectDir 时必填；
                         传了 -ProjectDir 默认 <ProjectDir>\obfuscar.xml，显式值优先）
   -InPath               未混淆输入目录（未传 -ProjectDir 时必填；
                         传了 -ProjectDir 默认 <ProjectDir>\bin\Release，显式值优先）
   -OutPath              混淆输出目录（未传 -ProjectDir 时必填；
                         传了 -ProjectDir 默认 <ProjectDir>\bin\Obfuscated，显式值优先）
   -ProjectDir           宿主工程根目录（V2.11.3 约定模式；只补未显式传的 Config/InPath/OutPath）
   -ObfuscarExe          指定现成 Obfuscar.Console.exe（离线环境用）；缺省用
                         Tools\obfuscar\2.2.50（缺失自动从 nuget.org 下载）
   -LogFile              日志文件覆盖（缺省放临时目录，不落仓库）
   -VerifyPlaintextGone  敏感明文列表（逗号/分号分隔）：混淆后所有产物都必须
                         不再出现（ASCII + UTF-16LE 双偏移扫描）
   -RequireAscii         必须保留的名字列表：SkipNamespace 的 JSON/XAML 契约
                         命名空间、KeepPublicApi 的公开类型；任一缺失即失败
   -ForbidAscii          必须不存在的名字列表（如 KX_DEV_LICENSE 开发兜底）
   -KeepIntermediate     保留临时目录（排查配置用）

 退出码：0 成功；非 0 失败（打印 FAIL 原因）。
=============================================================================
#>
[CmdletBinding()]
param(
    [string]$Config = '',
    [string]$InPath = '',
    [string]$OutPath = '',
    [string]$ProjectDir = '',
    [string]$ObfuscarExe = '',
    [string]$LogFile = '',
    [string[]]$VerifyPlaintextGone = @(),
    [string[]]$RequireAscii = @(),
    [string[]]$ForbidAscii = @(),
    [switch]$KeepIntermediate
)

$ErrorActionPreference = 'Stop'

function Write-Info([string]$Message) {
    Write-Host ("  [obfuscate-host] " + $Message)
}

function Fail([string]$Message) {
    Write-Host ("  [obfuscate-host][FAIL] " + $Message) -ForegroundColor Red
    exit 1
}

function Get-Sha256Hex([string]$Path) {
    return (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToUpperInvariant()
}

function ConvertTo-XmlAttribute([string]$Value) {
    # 模板占位符都写在 XML 属性里，路径可能含特殊字符，做最小替换转义
    return $Value.Replace('&', '&amp;').Replace('"', '&quot;').Replace('<', '&lt;').Replace('>', '&gt;')
}

function Split-List([string[]]$Items) {
    # [string[]] 参数从命令行只会拿到一个整串（'a,b'），这里统一按逗号/分号拆开
    $result = New-Object System.Collections.Generic.List[string]
    foreach ($item in $Items) {
        if (-not $item) { continue }
        foreach ($part in ($item -split '[,;]')) {
            $t = $part.Trim()
            if ($t) { $result.Add($t) }
        }
    }
    return $result
}

# ---------------------------------------------------------------- 工具定位
$obfuscatorVersion = '2.2.50'
$toolsDir = $PSScriptRoot
$toolDir = Join-Path $toolsDir ('obfuscar\' + $obfuscatorVersion)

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

# ---------------------------------------------------------------- ProjectDir 约定模式（V2.11.3）
# 传了 -ProjectDir 时只补齐「没显式传」的三项，显式传了的以显式值为准；
# 这样宿主发布链最常见的「工程根目录 + 默认约定路径」一行就能跑，
# 而旧调用方式（显式传 -Config / -InPath / -OutPath）行为完全不变。
if ($ProjectDir) {
    if (-not (Test-Path -LiteralPath $ProjectDir -PathType Container)) {
        Fail ("-ProjectDir 指定的宿主工程目录不存在：" + $ProjectDir)
    }
    $projectFull = (Resolve-Path -LiteralPath $ProjectDir).Path
    if (-not $Config) { $Config = Join-Path $projectFull 'obfuscar.xml' }
    if (-not $InPath) { $InPath = Join-Path $projectFull 'bin\Release' }
    if (-not $OutPath) { $OutPath = Join-Path $projectFull 'bin\Obfuscated' }
    Write-Info ("约定模式 -ProjectDir：" + $projectFull)
} else {
    $missing = @()
    if (-not $Config) { $missing += '-Config' }
    if (-not $InPath) { $missing += '-InPath' }
    if (-not $OutPath) { $missing += '-OutPath' }
    if ($missing.Count -gt 0) {
        Fail ("缺少必填参数 " + ($missing -join ' / ') + "：请传 -ProjectDir <宿主工程目录>（约定模式自动取 <目录>\obfuscar.xml、<目录>\bin\Release、<目录>\bin\Obfuscated），或显式传 -Config / -InPath / -OutPath 三项")
    }
}

# ---------------------------------------------------------------- 输入校验
if (-not (Test-Path -LiteralPath $Config -PathType Leaf)) { Fail ("找不到混淆配置模板：" + $Config) }
if (-not (Test-Path -LiteralPath $InPath -PathType Container)) { Fail ("未混淆输入目录不存在：" + $InPath) }
$inFull = (Resolve-Path -LiteralPath $InPath).Path
if (-not (Test-Path -LiteralPath $OutPath)) { New-Item -ItemType Directory -Force -Path $OutPath | Out-Null }
if (-not (Test-Path -LiteralPath $OutPath -PathType Container)) { Fail ("混淆输出目录不可用：" + $OutPath) }
$outFull = (Resolve-Path -LiteralPath $OutPath).Path
$configFull = (Resolve-Path -LiteralPath $Config).Path

$frameworkPath = Resolve-FrameworkPath
if (-not $frameworkPath) {
    Fail "未找到 .NET Framework 4.7.2 引用程序集目录（Reference Assemblies\Microsoft\Framework\.NETFramework\v4.7.2），请安装 .NET Framework 4.7.2 Targeting Pack"
}
$obfExe = Resolve-ObfuscarTool -PreferredPath $ObfuscarExe

# ---------------------------------------------------------------- 替换占位符 + 执行
$workRoot = Join-Path ([IO.Path]::GetTempPath()) ("kx-obfuscate-host-" + [Guid]::NewGuid().ToString('N'))
$workXml = Join-Path $workRoot 'obfuscar.xml'
$consoleLog = Join-Path $workRoot 'console.log'
$resolveLog = if ($LogFile) { $LogFile } else { Join-Path $workRoot 'obfuscar.log' }

try {
    New-Item -ItemType Directory -Force -Path $workRoot | Out-Null

    $text = [IO.File]::ReadAllText($configFull, [Text.Encoding]::UTF8)
    # V2.11.3：模板必须用占位符引用输入/输出目录（写死路径会让约定模式与复用失效，
    # 也容易漏改别的宿主路径）。缺占位符提前 Fail，并指向库内模板。
    if ((-not $text.Contains('%IN_PATH%')) -or (-not $text.Contains('%OUT_PATH%'))) {
        Fail ("混淆配置模板缺少必需占位符 %IN_PATH% 或 %OUT_PATH%：" + $configFull + "（请从 Tools\obfuscate-host.template.xml 复制后修改，路径一律用占位符）")
    }
    $text = $text.Replace('%IN_PATH%', (ConvertTo-XmlAttribute $inFull))
    $text = $text.Replace('%OUT_PATH%', (ConvertTo-XmlAttribute $outFull))
    $text = $text.Replace('%LOG_FILE%', (ConvertTo-XmlAttribute $resolveLog))
    $text = $text.Replace('%FRAMEWORK_PATH%', (ConvertTo-XmlAttribute $frameworkPath))
    [IO.File]::WriteAllText($workXml, $text, (New-Object Text.UTF8Encoding($false)))

    $moduleCount = ([regex]::Matches($text, '<Module\s')).Count
    if ($moduleCount -lt 1) { Fail '配置里没有任何 <Module>：没有可混淆模块' }

    Write-Info ("Obfuscar " + $obfuscatorVersion + " 处理 " + $moduleCount + " 个模块 ...")
    & $obfExe $workXml *> $consoleLog
    $exit = $LASTEXITCODE
    if ($exit -ne 0) {
        if (Test-Path -LiteralPath $consoleLog) {
            Get-Content -LiteralPath $consoleLog -Encoding UTF8 -ErrorAction SilentlyContinue |
                Select-Object -Last 30 | ForEach-Object { Write-Host ("    " + $_) }
        }
        Fail ("Obfuscar 执行失败（exit=" + $exit + "）")
    }

    $outputs = @(Get-ChildItem -LiteralPath $outFull -File |
        Where-Object { $_.Extension -eq '.dll' -or $_.Extension -eq '.exe' })
    if ($outputs.Count -lt 1) { Fail 'Obfuscar 输出目录没有任何 dll/exe' }

    # ------------------------------------------------------------ 断言
    # 1) -VerifyPlaintextGone：敏感明文（内部类型名/字符串常量）必须消失；
    # 2) -ForbidAscii：禁止分发的名字（KX_DEV_LICENSE 等）必须不存在；
    # 3) -RequireAscii：必须保留的契约名（SkipNamespace 命名空间 / KeepPublicApi 类型）必须仍在。
    $plainGone = Split-List $VerifyPlaintextGone
    $mustKeep = Split-List $RequireAscii
    $mustForbid = Split-List $ForbidAscii

    if ($plainGone.Count -gt 0 -or $mustKeep.Count -gt 0 -or $mustForbid.Count -gt 0) {
        $blobs = @()
        foreach ($f in $outputs) {
            $bytes = [IO.File]::ReadAllBytes($f.FullName)
            $ascii = [Text.Encoding]::ASCII.GetString($bytes)
            $u0 = ''
            if ($bytes.Length -ge 2) {
                $u0 = [Text.Encoding]::Unicode.GetString($bytes, 0, [int]([Math]::Floor($bytes.Length / 2)) * 2)
            }
            $u1 = ''
            if ($bytes.Length -ge 3) {
                $u1 = [Text.Encoding]::Unicode.GetString($bytes, 1, [int]([Math]::Floor(($bytes.Length - 1) / 2)) * 2)
            }
            $blobs += [pscustomobject]@{ Name = $f.Name; Ascii = $ascii; U0 = $u0; U1 = $u1 }
        }

        foreach ($needle in $plainGone) {
            foreach ($blob in $blobs) {
                if ($blob.Ascii.Contains($needle) -or $blob.U0.Contains($needle) -or $blob.U1.Contains($needle)) {
                    Fail ("混淆产物 " + $blob.Name + " 仍含敏感明文：" + $needle)
                }
            }
        }
        foreach ($needle in $mustForbid) {
            foreach ($blob in $blobs) {
                if ($blob.Ascii.Contains($needle) -or $blob.U0.Contains($needle) -or $blob.U1.Contains($needle)) {
                    Fail ("混淆产物 " + $blob.Name + " 出现禁止分发的名字：" + $needle)
                }
            }
        }
        foreach ($needle in $mustKeep) {
            $found = $false
            foreach ($blob in $blobs) {
                if ($blob.Ascii.Contains($needle)) { $found = $true; break }
            }
            if (-not $found) {
                Fail ("混淆产物丢失必须保留的契约名：" + $needle + "（SkipNamespace / KeepPublicApi 配置写错？）")
            }
        }
        Write-Info '断言 PASS：敏感明文已消失 / 契约名保留 / 禁止名不存在'
    }

    Write-Info ("混淆完成：" + $outputs.Count + " 个产物 → " + $outFull)
    foreach ($f in $outputs) {
        Write-Info ("  " + $f.Name + "  " + $f.Length + " 字节  sha256=" + (Get-Sha256Hex $f.FullName).Substring(0, 12))
    }
} finally {
    if ($KeepIntermediate) {
        Write-Info ("临时目录保留：" + $workRoot)
    } else {
        Remove-Item -LiteralPath $workRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
exit 0
