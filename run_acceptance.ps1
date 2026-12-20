$ErrorActionPreference = "Stop"
$DesignRoot = $PSScriptRoot
$OutRoot = Join-Path $DesignRoot ".out\acceptance"
New-Item -ItemType Directory -Force -Path $OutRoot | Out-Null

function Invoke-Gen {
    param($Stage, $Conf, $Code, $Data)
    & "$DesignRoot\gen_client.ps1" -Stage $Stage -ConfPath $Conf -CodeOutDir $Code -DataOutDir $Data
}

function Get-DirFingerprint {
    param([string]$Dir)
    if (-not (Test-Path $Dir)) {
        return ""
    }

    $lines = Get-ChildItem $Dir -Recurse -File | Sort-Object FullName | ForEach-Object {
        $hash = (Get-FileHash $_.FullName -Algorithm SHA256).Hash
        "$($_.FullName.Substring($Dir.Length))|$hash|$($_.Length)"
    }
    return ($lines -join "`n")
}

Write-Host "[accept] build plugin"
& "$DesignRoot\build_plugin.ps1"

$plugin = Join-Path $DesignRoot "Tools\LubanBin\Luban.GameFramework.dll"
$legacy = Join-Path $DesignRoot "Tools\Legacy\Luban.GameFramework.dll.old"
if (-not (Test-Path $plugin)) { throw "插件未生成" }
if ((Test-Path $legacy) -and ((Get-FileHash $plugin).Hash -eq (Get-FileHash $legacy).Hash)) {
    throw "当前插件与旧 DLL 相同"
}
$deps = Get-Content (Join-Path $DesignRoot "Tools\LubanBin\Luban.deps.json") -Raw
if ($deps -notmatch "Luban.GameFramework") { throw "Luban.deps.json 未登记插件" }
$lock = Get-Content (Join-Path $DesignRoot "luban.lock.json") -Raw | ConvertFrom-Json
$version = & dotnet (Join-Path $DesignRoot "Tools\LubanBin\Luban.dll") --version
if ($version -notmatch [regex]::Escape($lock.lubanVersion) -or $version -notmatch [regex]::Escape($lock.lubanCommit)) {
    throw "Luban 版本不匹配: $version"
}

Write-Host "[accept] official control"
$officialCode = Join-Path $OutRoot "official\code"
$officialData = Join-Path $OutRoot "official\data"
Invoke-Gen official (Join-Path $DesignRoot "luban.conf") $officialCode $officialData
if (-not (Test-Path (Join-Path $officialData "tbitem.bytes"))) {
    throw "官方对照未生成 tbitem.bytes"
}

Write-Host "[accept] project sample"
$projectCode = Join-Path $OutRoot "project\code"
$projectData = Join-Path $OutRoot "project\data"
Invoke-Gen project (Join-Path $DesignRoot "luban.conf") $projectCode $projectData
if (-not (Select-String -Path (Join-Path $projectCode "Tables.cs") -Pattern "GfTableLoadSpec" -Quiet)) {
    throw "项目协议生成代码缺少 GfTableLoadSpec"
}

Write-Host "[accept] compile and read generated regular tables"
$readbackProj = Join-Path $DesignRoot "Tests\Readback\Readback.csproj"
& dotnet build $readbackProj -c Release -p:GeneratedDir=$projectCode
if ($LASTEXITCODE -ne 0) { throw "生成代码编译失败" }
& dotnet (Join-Path $DesignRoot "Tests\Readback\bin\Release\net10.0\Readback.dll") $projectData
if ($LASTEXITCODE -ne 0) { throw "常规表读回失败" }

$cases = @(
    @{ Name = "pos_game_to_core"; Expect = 0 },
    @{ Name = "pos_validate_only"; Expect = 0 },
    @{ Name = "pos_lazy_offset"; Expect = 0 },
    @{ Name = "neg_core_to_game"; Expect = 1 },
    @{ Name = "neg_missing_lru"; Expect = 1 },
    @{ Name = "neg_missing_key"; Expect = 1 },
    @{ Name = "neg_regular_to_lazy_offset"; Expect = 1 },
    @{ Name = "neg_lazy_a_to_b"; Expect = 1 },
    @{ Name = "neg_bad_key"; Expect = 1 }
)

foreach ($case in $cases) {
    $fixture = Join-Path $DesignRoot "Tests\Fixtures\$($case.Name)"
    $code = Join-Path $OutRoot "$($case.Name)\code"
    $data = Join-Path $OutRoot "$($case.Name)\data"
    Write-Host "[accept] case $($case.Name) expect=$($case.Expect)"
    $failed = $false
    try {
        Invoke-Gen project (Join-Path $fixture "luban.conf") $code $data
    } catch {
        $failed = $true
        Write-Host $_
    }

    if ($case.Expect -eq 0 -and $failed) {
        throw "正例失败: $($case.Name)"
    }
    if ($case.Expect -ne 0 -and -not $failed) {
        throw "反例未失败: $($case.Name)"
    }
}

Write-Host "[accept] compile generated lazy table and read first/middle/last"
$lazyCode = Join-Path $OutRoot "pos_lazy_offset\code"
$lazyData = Join-Path $OutRoot "pos_lazy_offset\data"
$lazyProj = Join-Path $DesignRoot "Tests\Readback\LazyReadback.csproj"
& dotnet build $lazyProj -c Release -p:GeneratedDir=$lazyCode
if ($LASTEXITCODE -ne 0) { throw "懒表生成代码编译失败" }
& dotnet (Join-Path $DesignRoot "Tests\Readback\bin\Release\net10.0\LazyReadback.dll") (Join-Path $lazyData "tbstory.bytes")
if ($LASTEXITCODE -ne 0) { throw "懒表读回失败" }

Write-Host "[accept] failure and empty output must keep previous outputs"
$protectCode = Join-Path $OutRoot "protect\code"
$protectData = Join-Path $OutRoot "protect\data"
Invoke-Gen project (Join-Path $DesignRoot "luban.conf") $protectCode $protectData
$codeBefore = Get-DirFingerprint $protectCode
$dataBefore = Get-DirFingerprint $protectData

$failedKeep = $false
try {
    Invoke-Gen project (Join-Path $DesignRoot "Tests\Fixtures\neg_core_to_game\luban.conf") $protectCode $protectData
} catch {
    $failedKeep = $true
    Write-Host $_
}
if (-not $failedKeep) { throw "失败保护用例未失败" }
if ((Get-DirFingerprint $protectCode) -ne $codeBefore -or (Get-DirFingerprint $protectData) -ne $dataBefore) {
    throw "导表失败后覆盖了上一版产物"
}

$emptyKeep = $false
$env:DESIGN_ACCEPT_OMIT_EXPORTER = "1"
try {
    Invoke-Gen project (Join-Path $DesignRoot "luban.conf") $protectCode $protectData
} catch {
    $emptyKeep = $true
    Write-Host $_
} finally {
    Remove-Item Env:DESIGN_ACCEPT_OMIT_EXPORTER -ErrorAction SilentlyContinue
}
if (-not $emptyKeep) { throw "空输出保护用例未失败" }
if ((Get-DirFingerprint $protectCode) -ne $codeBefore -or (Get-DirFingerprint $protectData) -ne $dataBefore) {
    throw "空输出后覆盖了上一版产物"
}

Write-Host "[accept] all cases finished"
