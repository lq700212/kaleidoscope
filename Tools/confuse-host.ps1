<#
=============================================================================
 Host ConfuserEx hardening entry (library tool, ASCII-only for PS5.1 safety)
 Runs ConfuserEx 1.6.0 on already-Obfuscar-processed modules:
   anti tamper + constants + ctrl flow + anti ildasm (no renamer: Obfuscar did it).

 Why: Obfuscar only renames symbols + XOR HideStrings (recoverable). ConfuserEx adds
   method-body encryption (anti tamper), stronger constant encryption and control-flow
   obfuscation. Name renaming is intentionally OFF (already done, and WPF/BAML names
   must not change again).
 Order in the release chain MUST be:
   Obfuscar -> ConfuserEx -> copy deps -> guard native -> signtool -> integrity.dat
 (ConfuserEx rewrites IL, so signing/integrity hashes must come after it).

 Usage:
   powershell -NoProfile -ExecutionPolicy Bypass -File Tools\confuse-host.ps1 `
       -InDir artifacts\release-obf -OutDir artifacts\release-conf `
       -Modules 'RFIDPostPro.exe,RFIDPostPro.Domain.dll,...' [-LogFile artifacts\confuser.log]

 Optional:
   -RemoveProtections 'watermark'  appends a second rule with action="remove" for the
   listed protection ids. ConfuserEx's engine force-inserts the built-in watermark rule
   into every project; an explicit remove rule stops it from applying the watermark
   (no ConfusedByAttribute in the output), which callers can assert on the saved module.

 Tool location: Tools\ConfuserEx\Confuser.CLI.exe (gitignored; copy ConfuserEx 1.6.0 there,
   or pass -ConfuserExe). Missing tool => FAIL with hint.
 Exit code: 0 ok; non-zero fail.
=============================================================================
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$InDir,
    [Parameter(Mandatory = $true)]
    [string]$OutDir,
    [Parameter(Mandatory = $true)]
    [string[]]$Modules,
    [string]$Protections = 'anti tamper,constants,ctrl flow,anti ildasm',
    [string]$RemoveProtections = '',
    [string]$ConfuserExe = '',
    [string]$LogFile = '',
    [switch]$NoCopy
)

$ErrorActionPreference = 'Stop'

function Fail([string]$Message) {
    Write-Host ("[confuse-host][FAIL] " + $Message) -ForegroundColor Red
    exit 1
}

function XmlEsc([string]$Value) {
    return $Value.Replace('&', '&amp;').Replace('"', '&quot;').Replace('<', '&lt;').Replace('>', '&gt;')
}

if (-not (Test-Path -LiteralPath $InDir -PathType Container)) { Fail ("InDir not found: " + $InDir) }
$inFull = (Resolve-Path -LiteralPath $InDir).Path
if (-not (Test-Path -LiteralPath $OutDir)) { New-Item -ItemType Directory -Force -Path $OutDir | Out-Null }
$outFull = (Resolve-Path -LiteralPath $OutDir).Path

$cli = $ConfuserExe
if (-not $cli) { $cli = Join-Path $PSScriptRoot 'ConfuserEx\Confuser.CLI.exe' }
if (-not (Test-Path -LiteralPath $cli -PathType Leaf)) {
    Fail ("ConfuserEx CLI not found: " + $cli + " (copy ConfuserEx 1.6.0 into Tools\\ConfuserEx or pass -ConfuserExe; download: https://github.com/mkaring/ConfuserEx/releases v1.6.0)")
}

$moduleList = @()
foreach ($m in $Modules) {
    if (-not $m) { continue }
    foreach ($part in ($m -split '[,;]')) {
        $t = $part.Trim()
        if ($t) { $moduleList += $t }
    }
}
if ($moduleList.Count -lt 1) { Fail 'no modules specified' }

# NOTE: keep OutDir clean before running ConfuserEx. It resolves dependencies from InDir
# (which has all third-party dlls) and writes only processed modules to OutDir; copying
# files into OutDir first made its SaveModules stage fail on Windows. Non-module files
# are copied from InDir to OutDir AFTER a successful run.

$xmlLines = New-Object System.Collections.Generic.List[string]
$xmlLines.Add('<?xml version="1.0" encoding="utf-8"?>')
$xmlLines.Add('<project outputDir="' + (XmlEsc $outFull) + '" baseDir="' + (XmlEsc $inFull) + '" xmlns="http://confuser.codeplex.com">')
$xmlLines.Add('  <rule pattern="true" preset="none" inherit="false">')
foreach ($prot in ($Protections -split '[,;]')) {
    $p = $prot.Trim()
    if ($p) { $xmlLines.Add('    <protection id="' + (XmlEsc $p) + '" />') }
}
$xmlLines.Add('  </rule>')
$removeList = @()
foreach ($rp in ($RemoveProtections -split '[,;]')) {
    $r = $rp.Trim()
    if ($r) { $removeList += $r }
}
if ($removeList.Count -gt 0) {
    $xmlLines.Add('  <rule pattern="true" preset="none" inherit="false">')
    foreach ($r in $removeList) { $xmlLines.Add('    <protection id="' + (XmlEsc $r) + '" action="remove" />') }
    $xmlLines.Add('  </rule>')
}
foreach ($m in $moduleList) {
    if (-not (Test-Path -LiteralPath (Join-Path $inFull $m) -PathType Leaf)) { Fail ("module not found in InDir: " + $m) }
    $xmlLines.Add('  <module path="' + (XmlEsc $m) + '" />')
}
$xmlLines.Add('</project>')

$workDir = Join-Path ([IO.Path]::GetTempPath()) ('kx-confuse-host-' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $workDir | Out-Null
$projFile = Join-Path $workDir 'confuse.crproj'
[IO.File]::WriteAllLines($projFile, [string[]]$xmlLines, (New-Object Text.UTF8Encoding($false)))

try {
    Write-Host ("[confuse-host] ConfuserEx on " + $moduleList.Count + " modules -> " + $outFull)
    $out = & $cli -n $projFile 2>&1
    $exit = $LASTEXITCODE
    $outText = ($out | Out-String)
    if ($LogFile) { [IO.File]::WriteAllText($LogFile, $outText, (New-Object Text.UTF8Encoding($false))) }
    if ($exit -ne 0) {
        Write-Host ($outText.Substring(0, [Math]::Min(3000, $outText.Length)))
        Fail ("ConfuserEx failed (exit=" + $exit + ")")
    }
    foreach ($m in $moduleList) {
        $p = Join-Path $outFull $m
        if (-not (Test-Path -LiteralPath $p -PathType Leaf)) { Fail ("ConfuserEx did not output module: " + $m) }
        $inHash = (Get-FileHash -LiteralPath (Join-Path $inFull $m) -Algorithm SHA256).Hash
        $outHash = (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash
        if ($inHash -eq $outHash) { Fail ("module unchanged after ConfuserEx (protection did not apply): " + $m) }
        Write-Host ("  [confuse-host] " + $m + "  " + (Get-Item -LiteralPath $p).Length + " bytes  sha256=" + $outHash.Substring(0, 12))
    }
    # bring non-module files (Tests.exe, SQLite interop, third-party dlls, configs) along
    if (-not $NoCopy) {
        Get-ChildItem -LiteralPath $inFull -File | ForEach-Object {
            $dst = Join-Path $outFull $_.Name
            if (-not (Test-Path -LiteralPath $dst)) { Copy-Item -LiteralPath $_.FullName -Destination $dst -Force }
        }
        Get-ChildItem -LiteralPath $inFull -Directory | ForEach-Object {
            $dstSub = Join-Path $outFull $_.Name
            if (-not (Test-Path -LiteralPath $dstSub)) { Copy-Item -LiteralPath $_.FullName -Destination $dstSub -Recurse -Force }
        }
    }
} finally {
    Remove-Item -LiteralPath $workDir -Recurse -Force -ErrorAction SilentlyContinue
}
Write-Host '[confuse-host] PASS'
exit 0
