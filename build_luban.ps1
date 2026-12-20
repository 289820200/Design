param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$DesignRoot = $PSScriptRoot
$LubanCsproj = Join-Path $DesignRoot "Tools\Luban\src\Luban\Luban.csproj"
$OutputDir = Join-Path $DesignRoot "Tools\LubanBin"
$Lock = Get-Content (Join-Path $DesignRoot "luban.lock.json") -Raw | ConvertFrom-Json

if (-not (Test-Path $LubanCsproj)) {
    $dll = Join-Path $OutputDir "Luban.dll"
    if (-not (Test-Path $dll)) {
        throw "未找到 Luban 源码工程，且锁定二进制也不存在: $dll"
    }

    $version = & dotnet $dll --version
    if ($version -notmatch [regex]::Escape($Lock.lubanVersion) -or $version -notmatch [regex]::Escape($Lock.lubanCommit)) {
        throw "现有 LubanBin 不是锁定版本 $($Lock.lubanVersion)+$($Lock.lubanCommit)，实际: $version"
    }

    Write-Host "[Luban] 源码 gitlink 未检出。继续使用已锁定的 Tools/LubanBin ($version)。"
    return
}

$env:DOTNET_ROLL_FORWARD_TO_PRERELEASE = "1"
Write-Host "[Luban] Building $LubanCsproj -> $OutputDir ($Configuration)..."
& dotnet build $LubanCsproj -c $Configuration -o $OutputDir
if ($LASTEXITCODE -ne 0) {
    throw "Luban 编译失败，退出码: $LASTEXITCODE"
}

Write-Host "[Luban] Build succeeded: $(Join-Path $OutputDir 'Luban.dll')"
