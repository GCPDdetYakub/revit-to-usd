# SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
# SPDX-License-Identifier: Apache-2.0
#
# Revit to USD: build the native core and the C# plugin for every supported
# "Revit year + .NET runtime" pair and lay out ready-to-install folders:
#
#   _build\gcpd-plugins\<variant>\RevitToUsd.addin
#   _build\gcpd-plugins\<variant>\RevitToUsd\   (plugin, core, OpenUSD, Python, licenses)
#
# Copy the contents of one variant folder into %AppData%\Autodesk\Revit\Addins\<year>\.
# Only one variant per Revit year may be installed.
#
# NVIDIA build scripts (repo.bat, tools/repoman) are used as is and are not modified.
#
# Usage:
#   powershell -ExecutionPolicy Bypass -File tools\gcpd\build-all.ps1
#   powershell -ExecutionPolicy Bypass -File tools\gcpd\build-all.ps1 -Variants Revit2024_net48,Revit2027_net10
#   powershell -ExecutionPolicy Bypass -File tools\gcpd\build-all.ps1 -RevitApiRoot "D:\Revit API"
#   powershell -ExecutionPolicy Bypass -File tools\gcpd\build-all.ps1 -Version 1.0.0-beta.3
#   powershell -ExecutionPolicy Bypass -File tools\gcpd\build-all.ps1 -UsdRoot C:\Tools\_build\openusd-rtu\install

[CmdletBinding()]
param(
    # Variant names to build (default: all). See $AllVariants below.
    [string[]]$Variants,
    # Root folder with Revit API references (<root>\<build>\RevitAPI.dll). Default comes from the projects.
    [string]$RevitApiRoot,
    # Revit to USD release version, shown in the About dialog (SemVer, e.g. 1.0.0-beta.2).
    [string]$Version = '1.0.0-beta.2',
    # OpenUSD built by tools\gcpd\build-openusd.ps1 (names of its own) instead of the NVIDIA packman package.
    [string]$UsdRoot
)

$ErrorActionPreference = 'Stop'

if ($Version -notmatch '^(\d+)\.(\d+)\.(\d+)(-[0-9A-Za-z.-]+)?$') { throw "Version must look like 1.2.3 or 1.2.3-beta.4: $Version" }
$NumericVersion = "$($Matches[1]).$($Matches[2]).$($Matches[3])"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$LibDir   = Join-Path $RepoRoot '_build\windows-x86_64\release\lib'
$OutRoot  = Join-Path $RepoRoot '_build\gcpd-plugins'
$LogRoot  = Join-Path $RepoRoot '_build\gcpd-logs'

$AddInId = '7d3c2a91-5f4e-4b8a-9c61-2e8f0a4b6d13'
$VendorDescription = 'Revit to USD ' + [char]0x2014 + ' based on NVIDIA usd-exporter-revit (Apache-2.0)'

# Variant name -> Revit year -> C# solution (source\solutions\<Solution>.sln)
$AllVariants = @(
    @{ Name = 'Revit2021_net48';         Year = 2021; Solution = 'UsdExporterRevit2021' },
    @{ Name = 'Revit2022_net48';         Year = 2022; Solution = 'UsdExporterRevit2022' },
    @{ Name = 'Revit2023_net48';         Year = 2023; Solution = 'UsdExporterRevit2023' },
    @{ Name = 'Revit2024_net48';         Year = 2024; Solution = 'UsdExporterRevit2024' },
    @{ Name = 'Revit2025.0-2025.4_net8'; Year = 2025; Solution = 'UsdExporterRevit2025' },
    @{ Name = 'Revit2025.5+_net10';      Year = 2025; Solution = 'UsdExporterRevit2025.Net10' },
    @{ Name = 'Revit2026.0-2026.4_net8'; Year = 2026; Solution = 'UsdExporterRevit2026' },
    @{ Name = 'Revit2026.5+_net10';      Year = 2026; Solution = 'UsdExporterRevit2026.Net10' },
    @{ Name = 'Revit2027_net10';         Year = 2027; Solution = 'UsdExporterRevit2027' }
)

if ($Variants) {
    # With powershell -File, "a,b" arrives as one string; split it.
    $Variants = @($Variants | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    $unknown = $Variants | Where-Object { $n = $_; -not ($AllVariants | Where-Object { $_.Name -eq $n }) }
    if ($unknown) { throw "Unknown variant(s): $($unknown -join ', '). Known: $(($AllVariants | ForEach-Object { $_.Name }) -join ', ')" }
    $Selected = @($AllVariants | Where-Object { $Variants -contains $_.Name })
} else {
    $Selected = $AllVariants
}

# --- Environment -----------------------------------------------------------------------

# English dotnet output: the NVIDIA build script fails to decode localized output (UnicodeDecodeError).
$env:DOTNET_CLI_UI_LANGUAGE = 'en'

# CMake from Visual Studio Build Tools, added to PATH for this process only.
if (-not (Get-Command cmake.exe -ErrorAction SilentlyContinue)) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path $vswhere)) { throw "vswhere.exe not found: $vswhere. Install Visual Studio 2022 Build Tools with C++ (v143)." }
    $vsPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vsPath) { throw 'Visual Studio 2022 with C++ tools (v143) not found by vswhere.' }
    $cmakeBin = Join-Path $vsPath 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin'
    if (-not (Test-Path (Join-Path $cmakeBin 'cmake.exe'))) { throw "cmake.exe not found in $cmakeBin. Add the 'C++ CMake tools for Windows' component." }
    $env:Path = "$cmakeBin;$env:Path"
    Write-Host "CMake: $cmakeBin"
}
if (-not (Get-Command dotnet.exe -ErrorAction SilentlyContinue)) { throw '.NET SDK (dotnet) not found. Install .NET SDK 10.' }

New-Item -ItemType Directory -Force $OutRoot, $LogRoot | Out-Null

# OpenUSD of our own: passed to cmake/UsdExporterRevitUSD.cmake through the environment.
if ($UsdRoot) {
    $UsdRoot = (Resolve-Path $UsdRoot).Path
    if (-not (Test-Path (Join-Path $UsdRoot 'include\pxr\pxr.h'))) { throw "OpenUSD not found: $UsdRoot\include\pxr\pxr.h" }
    $env:GCPD_USD_ROOT = $UsdRoot
    Write-Host "OpenUSD: $UsdRoot"
} else {
    Remove-Item Env:GCPD_USD_ROOT -ErrorAction SilentlyContinue
}

# repo.bat (update_version) rewrites these files on every build; keep our versions.
$Preserved = @(
    'VERSION.md',
    'source\UsdExporterRevit\Properties\AssemblyInfo.cs',
    'source\UsdExporterRevitCore\Properties\AssemblyInfo.cs'
) | ForEach-Object { Join-Path $RepoRoot $_ }

function Save-Preserved { $h = @{}; foreach ($f in $Preserved) { $h[$f] = [IO.File]::ReadAllBytes($f) }; return $h }
function Restore-Preserved($h) { foreach ($f in $h.Keys) { [IO.File]::WriteAllBytes($f, $h[$f]) } }

# NVIDIA update_version sets the plugin version from their CHANGELOG.md (2.0). For the C# build
# only, write our release version into AssemblyInfo.cs; the files are restored afterwards.
$AssemblyInfoFiles = $Preserved | Where-Object { $_ -like '*AssemblyInfo.cs' }
function Set-ReleaseVersion {
    foreach ($f in $AssemblyInfoFiles) {
        $text = [IO.File]::ReadAllText($f)
        $nl = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
        $text = [regex]::Replace($text, '(?m)^\[assembly:\s*AssemblyVersion\("[^"]*"\)\]', "[assembly:AssemblyVersion(""$NumericVersion.*"")]")
        $text = [regex]::Replace($text, '(?m)^\[assembly:\s*AssemblyFileVersion\("[^"]*"\)\]', "[assembly:AssemblyFileVersion(""$NumericVersion"")]")
        $text = [regex]::Replace($text, '(?m)^\[assembly:\s*AssemblyInformationalVersion\("[^"]*"\)\]\r?\n?', '')
        $text = $text.TrimEnd() + $nl + "[assembly:AssemblyInformationalVersion(""$Version"")]" + $nl
        [IO.File]::WriteAllText($f, $text, (New-Object Text.UTF8Encoding $false))
    }
}

# --- Helpers ---------------------------------------------------------------------------

function Build-Core([int]$year) {
    $log = Join-Path $LogRoot "core-$year.log"
    $coreDll = Join-Path $LibDir 'usd_exporter_revit.dll'
    $saved = Save-Preserved
    # The install folder keeps OpenUSD libraries of an earlier build (e.g. another prefix); start it empty.
    if (Test-Path $LibDir) { Remove-Item -Recurse -Force $LibDir }
    Write-Host "[$year] native core (repo.bat build) ..."
    $prevDir = [Environment]::CurrentDirectory
    try {
        # Child processes start in the process working directory, not in the PowerShell location.
        [Environment]::CurrentDirectory = $RepoRoot
        # Exit code 2 is expected: NVIDIA build_solutions looks for MSBuild of a full Visual Studio
        # edition and fails on the installer/test harness; the native core is built before that.
        # /d: skip cmd AutoRun, which may change the directory; repo.bat is called by full path.
        & cmd.exe /d /c "`"`"$RepoRoot\repo.bat`" --set-token revit_ver:$year build > `"$log`" 2>&1`""
    } finally {
        [Environment]::CurrentDirectory = $prevDir
        Restore-Preserved $saved
    }
    $text = Get-Content $log -Raw
    if ($text -match 'error C\d{4}|CMake Error|LINK : fatal error|error LNK\d{4}') { return "core: compile error, see $log" }
    # cmake --install reports the core DLL as "Installing:" (rebuilt) or "Up-to-date:" (unchanged).
    if (-not (Test-Path $coreDll) -or $text -notmatch '(Installing|Up-to-date): [^\r\n]*/lib/usd_exporter_revit\.dll') { return "core: usd_exporter_revit.dll was not built, see $log" }
    return $null
}

function Build-Plugin($v) {
    $log = Join-Path $LogRoot "$($v.Name).log"
    $sln = Join-Path $RepoRoot "source\solutions\$($v.Solution).sln"
    $start = Get-Date
    $dnArgs = @('build', $sln, '-c', 'Release', '-nologo')
    if ($RevitApiRoot) { $dnArgs += "/p:RevitApiRoot=$RevitApiRoot" }
    # net8 and net10 variants of a year write the same file names to lib\; remove the previous
    # variant's plugin files so an incremental build cannot leave them (e.g. a stale deps.json).
    Get-ChildItem -LiteralPath $LibDir -File | Where-Object {
        $_.Name -match '^UsdExporterRevit(Core)?(\d{4})\.' -and [int]$Matches[2] -eq $v.Year
    } | Remove-Item -Force
    Write-Host "[$($v.Name)] plugin $Version (dotnet build $($v.Solution).sln) ..."
    $saved = Save-Preserved
    try {
        Set-ReleaseVersion
        & dotnet @dnArgs *> $log
        $code = $LASTEXITCODE
    } finally {
        Restore-Preserved $saved
    }
    $dll = Join-Path $LibDir "UsdExporterRevit$($v.Year).dll"
    if ($code -ne 0) { return "plugin: dotnet build failed ($code), see $log" }
    if (-not (Test-Path $dll) -or (Get-Item $dll).LastWriteTime -lt $start) { return "plugin: UsdExporterRevit$($v.Year).dll was not built, see $log" }
    return $null
}

function Write-AddIn([string]$path, [int]$year) {
    $xml = @"
<?xml version="1.0" encoding="utf-8"?>
<RevitAddIns>
  <AddIn Type="Application">
    <Name>Revit to USD</Name>
    <Assembly>RevitToUsd\UsdExporterRevit$year.dll</Assembly>
    <AddInId>$AddInId</AddInId>
    <FullClassName>UsdExporterRevit.App</FullClassName>
    <VendorId>GCPD</VendorId>
    <VendorDescription>$VendorDescription</VendorDescription>
  </AddIn>
</RevitAddIns>
"@
    [IO.File]::WriteAllText($path, $xml, (New-Object Text.UTF8Encoding $false))
}

function Stage-Variant($v) {
    $out = Join-Path $OutRoot $v.Name
    $pluginDir = Join-Path $out 'RevitToUsd'
    if (Test-Path $out) { Remove-Item -LiteralPath $out -Recurse -Force }
    New-Item -ItemType Directory -Force $pluginDir | Out-Null
    Copy-Item -Path (Join-Path $LibDir '*') -Destination $pluginDir -Recurse -Force
    # lib\ is shared by all years; keep only this year's plugin assemblies.
    Get-ChildItem -LiteralPath $pluginDir -File | Where-Object {
        $_.Name -match '^UsdExporterRevit(Core)?(\d{4})\.' -and [int]$Matches[2] -ne $v.Year
    } | Remove-Item -Force
    Copy-Item (Join-Path $RepoRoot 'LICENSE.md') $pluginDir
    Copy-Item (Join-Path $RepoRoot 'Third_Party_Notices.md') $pluginDir
    Write-AddIn (Join-Path $out 'RevitToUsd.addin') $v.Year
}

# --- Build -----------------------------------------------------------------------------

$results = [ordered]@{}
$years = $Selected | ForEach-Object { $_.Year } | Select-Object -Unique
foreach ($year in $years) {
    $yearVariants = @($Selected | Where-Object { $_.Year -eq $year })
    $coreError = Build-Core $year
    foreach ($v in $yearVariants) {
        if ($coreError) { $results[$v.Name] = $coreError; continue }
        try {
            $err = Build-Plugin $v
            if (-not $err) { Stage-Variant $v }
            if ($err) { $results[$v.Name] = $err } else { $results[$v.Name] = 'OK' }
        } catch {
            $results[$v.Name] = "error: $($_.Exception.Message)"
        }
    }
}

# --- Summary ---------------------------------------------------------------------------

Write-Host ''
Write-Host 'Variant                     Result'
Write-Host '--------------------------  ------------------------------------------------'
foreach ($k in $results.Keys) {
    Write-Host ('{0,-26}  {1}' -f $k, $results[$k])
}
Write-Host ''
Write-Host "Version: $Version"
Write-Host "Output: $OutRoot"
Write-Host "Logs:   $LogRoot"

if ($results.Values | Where-Object { $_ -ne 'OK' }) { exit 1 }
exit 0
