param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$DesignRoot = $PSScriptRoot
$Project = Join-Path $DesignRoot "Tools\Luban.GameFramework\Luban.GameFramework.csproj"
$OutputDir = Join-Path $DesignRoot "Tools\LubanBin"

if (Test-Path (Join-Path $DesignRoot "Tools\Legacy\Luban.GameFramework.dll.old")) {
    Write-Host "[plugin] 旧插件已隔离在 Tools/Legacy，不会参与加载。"
}

if (-not (Test-Path $Project)) {
    throw "未找到插件工程: $Project"
}

$env:DOTNET_ROLL_FORWARD_TO_PRERELEASE = "1"
Write-Host "[plugin] Building $Project -> $OutputDir"
& dotnet build $Project -c $Configuration -o $OutputDir
if ($LASTEXITCODE -ne 0) {
    throw "插件编译失败，退出码: $LASTEXITCODE"
}

$built = Join-Path $OutputDir "Luban.GameFramework.dll"
if (-not (Test-Path $built)) {
    throw "插件编译成功但未找到 $built"
}

$depsPath = Join-Path $OutputDir "Luban.deps.json"
$deps = Get-Content $depsPath -Raw | ConvertFrom-Json
$targetName = ".NETCoreApp,Version=v10.0"
$target = $deps.targets.$targetName
$luban = $target.'Luban/5.2.0'
if (-not $luban.dependencies) {
    $luban | Add-Member -NotePropertyName "dependencies" -NotePropertyValue ([pscustomobject]@{}) -Force
}
$luban.dependencies | Add-Member -NotePropertyName "Luban.GameFramework" -NotePropertyValue "1.0.0" -Force
$pluginTarget = [pscustomobject]@{
    runtime = [pscustomobject]@{
        "Luban.GameFramework.dll" = [pscustomobject]@{
            assemblyVersion = "1.0.0.0"
            fileVersion = "1.0.0.0"
        }
    }
}
$target | Add-Member -NotePropertyName "Luban.GameFramework/1.0.0" -NotePropertyValue $pluginTarget -Force
$deps.libraries | Add-Member -NotePropertyName "Luban.GameFramework/1.0.0" -NotePropertyValue ([pscustomobject]@{
    type = "project"
    serviceable = $false
    sha512 = ""
}) -Force
$deps | ConvertTo-Json -Depth 30 | Set-Content $depsPath -Encoding utf8
Write-Host "[plugin] Build succeeded: $built"
