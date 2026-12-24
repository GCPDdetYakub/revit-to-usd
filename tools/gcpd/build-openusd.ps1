# SPDX-FileCopyrightText: Copyright (c) 2026 GCPD
# SPDX-License-Identifier: Apache-2.0
#
# Revit to USD: build OpenUSD with names of its own, so that it can be loaded in one process together with
# the OpenUSD that Revit 2026+ ships (same file names, different version: the one loaded first wins).
#
#   pwsh tools\gcpd\build-openusd.ps1 [-Source DIR] [-Tag v26.08] [-Work DIR] [-Jobs N] [-Clean]
#
# Three names are changed, all derived from $Prefix below (the only place to change it):
#   PXR_LIB_PREFIX                 <prefix>_            file names: rtusd_tf.dll, rtusd_usd.dll ...
#   PXR_SET_INTERNAL_NAMESPACE     <prefix>Internal_v0_26_8   C++ names inside the libraries
#   PXR_OVERRIDE_PLUGINPATH_NAME   <PREFIX>_PXR_PLUGINPATH_NAME   PXR_PLUGINPATH_NAME of others is ignored
#
# Same toolchain and dependencies as the NVIDIA package used by default (openusd 0.26.08 no_imaging):
# MSVC v143, Python 3.12 and oneTBB 2021.13 from the packman packages in _build\target-deps. Without imaging, tests, examples and tutorials; with Python and the command line tools.
# Differences from the NVIDIA package: no MaterialX (usdMtlx), the core does not use it.
#
# The source is cloned from -Source at -Tag into <Work>\src (the source folder itself is not changed);
# the result goes to <Work>\install (include, lib, lib\usd, lib\python, bin). Use it in the plugin build with
#   pwsh tools\gcpd\build-all.ps1 -UsdRoot <Work>\install

[CmdletBinding()]
param(
    [string]$Source = 'C:\Tools\_refs\USD\OpenUSD',
    [string]$Tag = 'v26.08',
    [string]$Work = 'C:\Tools\_build\openusd-rtu',
    [int]$Jobs = [Environment]::ProcessorCount,
    # Remove <Work>\build and <Work>\install first (the clone is kept).
    [switch]$Clean
)

$ErrorActionPreference = 'Stop'

# --- The prefix: change it only here ---------------------------------------------------
$Prefix = 'rtusd'

$LibPrefix  = "${Prefix}_"
$Namespace  = "${Prefix}Internal_v0_26_8"
$PluginVar  = "$($Prefix.ToUpper())_PXR_PLUGINPATH_NAME"

$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$Deps     = Join-Path $RepoRoot '_build\target-deps'
$SrcDir   = Join-Path $Work 'src'
$BuildDir = Join-Path $Work 'build'
$Install  = Join-Path $Work 'install'
$Started  = Get-Date

# --- Dependencies (packman packages of the plugin build) -------------------------------
# They appear in _build\target-deps after one plugin build (tools\gcpd\build-all.ps1 -Variants Revit2027_net10).
$Python = Join-Path $Deps 'python'
$Tbb    = Join-Path $Deps 'onetbb\release'
foreach ($p in "$Python\python.exe", "$Python\libs\python312.lib", "$Tbb\include\tbb\tbb.h", "$Tbb\lib\tbb12.lib") {
    if (-not (Test-Path $p)) { throw "Dependency not found: $p. Run one plugin build first (build-all.ps1)." }
}

# --- CMake from Visual Studio Build Tools ----------------------------------------------
if (-not (Get-Command cmake.exe -ErrorAction SilentlyContinue)) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    $vsPath = & $vswhere -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vsPath) { throw 'Visual Studio 2022 with C++ tools (v143) not found.' }
    $env:Path = (Join-Path $vsPath 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin') + ";$env:Path"
}

# --- Source: a clone at the tag ---------------------------------------------------------
if (-not (Test-Path (Join-Path $SrcDir '.git'))) {
    New-Item -ItemType Directory -Force $Work | Out-Null
    $url = 'file:///' + ((Resolve-Path $Source).Path -replace '\\', '/')
    & git -c advice.detachedHead=false clone --quiet --branch $Tag --depth 1 $url $SrcDir
    if ($LASTEXITCODE) { throw "git clone failed ($LASTEXITCODE)" }
}
$head = (& git -C $SrcDir describe --tags --exact-match 2>$null)
if ($head -ne $Tag) { throw "$SrcDir is not at $Tag (found '$head')" }

if ($Clean) {
    foreach ($d in $BuildDir, $Install) { if (Test-Path $d) { Remove-Item -Recurse -Force $d } }
}

# --- Configure, build, install -----------------------------------------------------------
$env:PATH = "$Python;$Tbb\bin;$env:PATH"
$cmakeArgs = @(
    '-S', $SrcDir, '-B', $BuildDir, '-G', 'Visual Studio 17 2022', '-A', 'x64', '-T', 'v143',
    "-DCMAKE_INSTALL_PREFIX=$Install",
    "-DPXR_LIB_PREFIX=$LibPrefix",
    "-DPXR_SET_INTERNAL_NAMESPACE=$Namespace",
    "-DPXR_OVERRIDE_PLUGINPATH_NAME=$PluginVar",
    '-DPXR_BUILD_IMAGING=OFF', '-DPXR_BUILD_USD_IMAGING=OFF', '-DPXR_BUILD_USDVIEW=OFF',
    '-DPXR_BUILD_TESTS=OFF', '-DPXR_BUILD_EXAMPLES=OFF', '-DPXR_BUILD_TUTORIALS=OFF',
    '-DPXR_BUILD_USD_TOOLS=ON', '-DPXR_BUILD_EXEC=ON', '-DPXR_BUILD_USD_VALIDATION=ON',
    '-DPXR_ENABLE_PYTHON_SUPPORT=ON', '-DPXR_ENABLE_MATERIALX_SUPPORT=OFF', '-DPXR_PREFER_SAFETY_OVER_SPEED=ON',
    '-DPXR_PYTHON_INSTALL_DIR=lib/python',
    "-DPython3_ROOT_DIR=$Python", "-DPython3_EXECUTABLE=$Python\python.exe", '-DPython3_FIND_REGISTRY=NEVER',
    "-DTBB_ROOT_DIR=$Tbb", "-DTBB_INCLUDE_DIR=$Tbb\include", "-DTBB_LIBRARY=$Tbb\lib",
    '-DPXR_FIND_TBB_IN_CONFIG=OFF'
)
Write-Host "Configuring OpenUSD ${Tag}: prefix $LibPrefix, namespace $Namespace, plugin variable $PluginVar"
& cmake @cmakeArgs
if ($LASTEXITCODE) { throw "cmake configure failed ($LASTEXITCODE)" }
& cmake --build $BuildDir --config Release --target install --parallel $Jobs -- /m /nologo /v:minimal
if ($LASTEXITCODE) { throw "cmake build failed ($LASTEXITCODE)" }

# --- Check the result ---------------------------------------------------------------------
$lib = Join-Path $Install 'lib'
$ours  = @(Get-ChildItem $lib -Filter "$LibPrefix*.dll")
$plain = @(Get-ChildItem $lib -Filter 'usd_*.dll')
if (-not $ours) { throw "No $LibPrefix*.dll in $lib" }
if ($plain) { throw "Libraries with the default prefix in ${lib}: $($plain.Name -join ', ')" }
$pxrH = Get-Content (Join-Path $Install 'include\pxr\pxr.h') -Raw
if ($pxrH -notmatch [regex]::Escape("$Namespace" + '__pxrReserved__')) { throw "pxr.h does not use the namespace $Namespace" }

$minutes = [math]::Round(((Get-Date) - $Started).TotalMinutes, 1)
Write-Host "OpenUSD $Tag built in $minutes min: $($ours.Count) libraries $LibPrefix*.dll in $lib"
