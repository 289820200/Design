param(
    [string]$ClientRoot = (Join-Path $PSScriptRoot "..\GameFramework-Unity"),
    [string]$LubanDll = (Join-Path $PSScriptRoot "Tools\LubanBin\Luban.dll")
)

$ErrorActionPreference = "Stop"
$DesignRoot = $PSScriptRoot
$ConfPath = Join-Path $DesignRoot "luban.conf"
$ClientRootFull = [System.IO.Path]::GetFullPath($ClientRoot)
$CodeOutDir = Join-Path $ClientRootFull "Assets\Scripts\Game\Config\Generated"
$DataOutDir = Join-Path $ClientRootFull "Assets\ConfigData"

if (-not (Test-Path $LubanDll)) {
    Write-Host "[Luban] 未找到 Luban.dll，尝试自动从源码编译..."
    & (Join-Path $DesignRoot "build_luban.ps1")
}

$env:DOTNET_ROLL_FORWARD_TO_PRERELEASE = "1"

$argsList = @(
    $LubanDll,
    "-t", "client",
    "-c", "cs-bin",
    "-d", "bin",
    "--conf", $ConfPath,
    "--strict",
    "--locale", "zh",
    "-x", "outputCodeDir=$CodeOutDir",
    "-x", "outputDataDir=$DataOutDir"
)

Write-Host "[Luban] Exporting client configs..."
Write-Host "  Conf: $ConfPath"
Write-Host "  Code: $CodeOutDir"
Write-Host "  Data: $DataOutDir"

& dotnet @argsList
if ($LASTEXITCODE -ne 0) {
    throw "Luban 导表失败，退出码: $LASTEXITCODE"
}

Write-Host "[Luban] Export succeeded."
