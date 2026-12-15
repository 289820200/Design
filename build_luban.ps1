param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$DesignRoot = $PSScriptRoot
$LubanCsproj = Join-Path $DesignRoot "Tools\Luban\src\Luban\Luban.csproj"
$OutputDir = Join-Path $DesignRoot "Tools\LubanBin"

if (-not (Test-Path $LubanCsproj)) {
    throw "未找到 Luban 源码工程: $LubanCsproj"
}

$env:DOTNET_ROLL_FORWARD_TO_PRERELEASE = "1"
Write-Host "[Luban] Building $LubanCsproj -> $OutputDir ($Configuration)..."
& dotnet build $LubanCsproj -c $Configuration -o $OutputDir
if ($LASTEXITCODE -ne 0) {
    throw "Luban 编译失败，退出码: $LASTEXITCODE"
}

Write-Host "[Luban] Build succeeded: $(Join-Path $OutputDir 'Luban.dll')"
