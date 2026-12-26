# =============================================================================
# 构建 KxSecurityNative.dll（通用授权核，纯 native x64）
#
# 干什么：把 native\KxSecurityNative\src\kx_security.cpp 编成原生授权核 DLL，
#   供 kaleidoscope 的薄封装 LicenseGate（P/Invoke）加载。设备指纹 / ECDSA 验签 /
#   状态机 / 防回拨水位全部在 native 内完成，托管侧反编译看不到逻辑。
#
# 用法：
#   powershell -ExecutionPolicy Bypass -File Tools\build-native.ps1                # Debug（无 guard）
#   powershell -ExecutionPolicy Bypass -File Tools\build-native.ps1 -Configuration Release
#   powershell -ExecutionPolicy Bypass -File Tools\build-native.ps1 -Configuration Release -ReleaseGuard -OutDir <目录> -Force
#
# 说明：
#   - 缺省输出 native\KxSecurityNative\bin\<Configuration>[-guard]\KxSecurityNative.dll；
#     宿主工程 csproj 的 Content 项链接该文件并拷到输出目录（exe 同目录必须带它，
#     否则 LicenseGate 加载失败按未激活锁定）；
#   - -ReleaseGuard 定义 KX_RELEASE_GUARD（开启反调试 + integrity.dat 清单自校验）。
#     ⚠ 启用 guard 的产物运行时必须配同目录 integrity.dat（首行 header + 受保护文件
#     哈希清单 + SIG 签名行），缺 integrity.dat 时校验恒失败 → 授权锁死。
#     发布链请用 Tools\harden-release.ps1 一并构建 guard native、扫描明文并生成签名清单；
#   - 源文件指纹（源 + 头 + def + 变体）未变化时直接跳过（每次 dotnet build 的
#     BeforeTargets 调用秒过）；-Force 强制重编；
#   - plain 与 guard 产物/中间目录分开：plain 输出 bin\<Configuration>，guard 输出
#     bin\<Configuration>-guard（或显式 -OutDir），中间目录 obj-<Configuration>-plain /
#     obj-<Configuration>-guard，互不覆盖；
#   - /MT 静态 CRT、无 PDB、.def 序号导出（NONAME，不暴露语义名）；
#   - 需要 Visual Studio 安装「使用 C++ 的桌面开发」工作负载。
# =============================================================================
[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [switch]$ReleaseGuard,
    [string]$OutDir = '',
    [switch]$Force,
    [string]$IntegrityPubKeyB64 = '',
    # 完整性清单首行 header（构建期注入；缺省沿用历史值，保持其它宿主零行为变化）
    [string]$IntegrityHeader = 'RFIDPOSTPRO-INTEGRITY-V1',
    [switch]$RequireIntegrityVersion
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

# dotnet build 并行构建多个工程时都会触发本脚本——用命名互斥锁串行，
# 后到的等前一个编完，检 stamp 直接跳过，避免两个 cl 同时写同一份 .obj。
$mutex = New-Object System.Threading.Mutex($false, 'KaleidoscopeBuildNative')
$mutexHeld = $false
try {
    try { $mutexHeld = $mutex.WaitOne(180000) } catch [System.Threading.AbandonedMutexException] { $mutexHeld = $true }
    if (-not $mutexHeld) { throw '[build-native] 等待其它构建进程超时' }

    $nativeDir = Join-Path $root 'native\KxSecurityNative'
    $src = Join-Path $nativeDir 'src\kx_security.cpp'
    $hdr = Join-Path $nativeDir 'include\kx_license_api.h'
    $def = Join-Path $nativeDir 'KxSecurityNative.def'
    if (-not $OutDir) {
        $sub = $Configuration + $(if ($ReleaseGuard) { '-guard' } else { '' })
        $OutDir = Join-Path $nativeDir ("bin\" + $sub)
    }
    $outDll = Join-Path $OutDir 'KxSecurityNative.dll'
    $objRoot = Join-Path $nativeDir 'obj'
    $variant = $Configuration + $(if ($ReleaseGuard) { '-guard' } else { '-plain' })
    $stampFile = Join-Path $objRoot ("stamp-$variant.txt")

    if (-not (Test-Path $src) -or -not (Test-Path $hdr) -or -not (Test-Path $def)) {
        throw "[build-native] 缺少源码：$nativeDir"
    }

    # 源文件内容指纹（源 + 头 + def + 变体）
    $h1 = (Get-FileHash $src -Algorithm SHA256).Hash
    $h2 = (Get-FileHash $hdr -Algorithm SHA256).Hash
    $h3 = (Get-FileHash $def -Algorithm SHA256).Hash
    $digest = "$variant|$h1|$h2|$h3|$IntegrityPubKeyB64|$RequireIntegrityVersion|$IntegrityHeader"

    # 增量判定必须同时核对「产物内容」，不能只信 stamp：
    # 宿主常把 Debug/Release 两档输出到同一个 -OutDir（如 00_ExeBuild），后一档构建会把
    # 前一档的 DLL 覆盖成同名文件。只比源指纹会误判「已是最新」而跳过，留下与当前配置
    # 不符的旧档产物（Debug 跑 guard/Release 跑 Debug 版），且不易察觉。
    # stamp 因此记两行：第 1 行源指纹，第 2 行 out=<产物 SHA256>；任一不符即重编。
    if (-not $Force -and (Test-Path $outDll) -and (Test-Path $stampFile)) {
        $stampLines = @(Get-Content $stampFile -Encoding ASCII -ErrorAction SilentlyContinue)
        $oldDigest = if ($stampLines.Count -ge 1) { $stampLines[0].Trim() } else { '' }
        $oldOut = if ($stampLines.Count -ge 2 -and $stampLines[1].Trim().StartsWith('out=')) {
            $stampLines[1].Trim().Substring(4)
        } else { '' }
        if ($oldDigest -eq $digest -and $oldOut) {
            $nowHash = (Get-FileHash $outDll -Algorithm SHA256).Hash
            if ($nowHash -eq $oldOut) {
                Write-Host "[build-native] 产物已是最新，跳过：$outDll"
                exit 0
            }
        }
    }

    # 定位 VS C++ 工具链（vcvars64.bat）
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (-not (Test-Path $vswhere)) { throw '[build-native] 找不到 vswhere.exe（Visual Studio Installer）' }
    $vsPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vsPath) { throw '[build-native] 未安装 C++ 工具链（VS 需勾选"使用 C++ 的桌面开发"）' }
    $vcvars = Join-Path $vsPath 'VC\Auxiliary\Build\vcvars64.bat'
    if (-not (Test-Path $vcvars)) { throw "[build-native] 找不到 $vcvars" }

    New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
    $objDir = Join-Path $objRoot ("obj-$variant")
    New-Item -ItemType Directory -Force -Path $objDir | Out-Null
    if (Test-Path $outDll) { Remove-Item -Force $outDll -ErrorAction SilentlyContinue }

    # 构建期配置头（可选）：完整性与激活码验签公钥分离 / 强制清单 VERSION 行。
    # 写进中间目录并加入 /I，避免命令行引号转义问题，也不污染源码树。
    $buildHeaderLines = @('#pragma once')
    if ($IntegrityPubKeyB64) {
        $buildHeaderLines += ('#define KX_INTEGRITY_PUBKEY_B64 "' + $IntegrityPubKeyB64 + '"')
    }
    if ($IntegrityHeader) {
        $buildHeaderLines += ('#define KX_INTEGRITY_HEADER "' + $IntegrityHeader + '"')
    }
    if ($RequireIntegrityVersion) {
        $buildHeaderLines += '#define KX_INTEGRITY_REQUIRE_VERSION 1'
    }
    $buildHeader = Join-Path $objDir 'kx_integrity_build.h'
    [IO.File]::WriteAllLines($buildHeader, [string[]]$buildHeaderLines, (New-Object Text.ASCIIEncoding))

    $define = if ($ReleaseGuard) { '/DKX_RELEASE_GUARD' } else { '' }
    $clArgs = @(
        '/nologo', '/utf-8', '/std:c++17', '/O2', '/MT', '/GS', '/guard:cf', '/GL', '/Gy',
        '/LD', '/EHsc', '/GR-', '/DUNICODE', '/D_UNICODE', '/DNDEBUG', $define,
        "/I`"$nativeDir`"", "/I`"$objDir`"", "/Fo`"$objDir\\`"", "/Fe`"$outDll`"", "`"$src`"",
        '/link', '/LTCG', '/OPT:REF', '/OPT:ICF', '/DYNAMICBASE', '/HIGHENTROPYVA', '/NXCOMPAT', '/GUARD:CF',
        "/DEF:`"$def`"", "/OUT:`"$outDll`"", "/IMPLIB:`"$objDir\KxSecurityNative.lib`""
    ) | Where-Object { $_ -ne '' }
    $clLine = ($clArgs | ForEach-Object { $_ }) -join ' '
    $cmd = "call `"$vcvars`" >nul 2>&1 && cl $clLine"

    $logFile = Join-Path $objDir 'build.log'
    $output = & cmd.exe /c $cmd 2>&1
    $exit = $LASTEXITCODE
    $output | Out-File -FilePath $logFile -Encoding UTF8
    if ($exit -ne 0 -or -not (Test-Path $outDll)) {
        $output | Select-Object -Last 30 | ForEach-Object { Write-Host $_ }
        throw "[build-native] 编译失败（退出码 $exit），日志：$logFile"
    }

    # stamp 两行：第 1 行源指纹，第 2 行 out=<产物 SHA256>（与上面的增量判定配套，缺一不可）
    $outHash = (Get-FileHash $outDll -Algorithm SHA256).Hash
    @($digest, ('out=' + $outHash)) | Out-File -FilePath $stampFile -Encoding ASCII
    Write-Host ("[build-native] 已输出 {0}（{1}）" -f $outDll, $variant)
}
finally {
    if ($mutexHeld) { try { $mutex.ReleaseMutex() } catch { } }
    try { $mutex.Dispose() } catch { }
}
