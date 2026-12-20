param(
    [ValidateSet("official", "project")]
    [string]$Stage = "project",
    [string]$ConfPath = "",
    [string]$CodeOutDir = "",
    [string]$DataOutDir = "",
    [string]$LubanDll = ""
)

$ErrorActionPreference = "Stop"
$DesignRoot = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($ConfPath)) {
    $ConfPath = Join-Path $DesignRoot "luban.conf"
}
if ([string]::IsNullOrWhiteSpace($LubanDll)) {
    $LubanDll = Join-Path $DesignRoot "Tools\LubanBin\Luban.dll"
}
if ([string]::IsNullOrWhiteSpace($CodeOutDir)) {
    $CodeOutDir = Join-Path $DesignRoot ".out\client\code"
}
if ([string]::IsNullOrWhiteSpace($DataOutDir)) {
    $DataOutDir = Join-Path $DesignRoot ".out\client\data"
}

function Assert-LubanLock {
    $lock = Get-Content (Join-Path $DesignRoot "luban.lock.json") -Raw | ConvertFrom-Json
    $version = & dotnet $LubanDll --version
    if ($version -notmatch [regex]::Escape($lock.lubanVersion) -or $version -notmatch [regex]::Escape($lock.lubanCommit)) {
        throw "Luban 版本未锁定到 $($lock.lubanVersion)+$($lock.lubanCommit)，实际: $version"
    }
}

function Assert-NoLegacyPluginLoaded {
    $live = Join-Path $DesignRoot "Tools\LubanBin\Luban.GameFramework.dll"
    $legacy = Join-Path $DesignRoot "Tools\Legacy\Luban.GameFramework.dll.old"
    if ((Test-Path $live) -and (Test-Path $legacy)) {
        $liveHash = (Get-FileHash $live -Algorithm SHA256).Hash
        $legacyHash = (Get-FileHash $legacy -Algorithm SHA256).Hash
        if ($liveHash -eq $legacyHash) {
            throw "LubanBin 仍在使用旧插件 DLL，拒绝导出。"
        }
    }
}

function Assert-PluginReady {
    $plugin = Join-Path $DesignRoot "Tools\LubanBin\Luban.GameFramework.dll"
    if (-not (Test-Path $plugin)) {
        throw "未找到项目插件，请先运行 build_plugin.ps1"
    }

    $deps = Get-Content (Join-Path $DesignRoot "Tools\LubanBin\Luban.deps.json") -Raw
    if ($deps -notmatch "Luban.GameFramework") {
        throw "Luban.deps.json 未登记 Luban.GameFramework，拒绝导出。"
    }

    $templates = Join-Path $DesignRoot "Templates\gf-cs-bin"
    foreach ($name in @("bean.sbn", "table.sbn", "tables.sbn")) {
        if (-not (Test-Path (Join-Path $templates $name))) {
            throw "缺少模板: $templates\$name"
        }
    }
}

function Assert-ProjectOutputs {
    param([string]$DataDir, [string]$CodeDir)
    $bytes = @(Get-ChildItem $DataDir -Filter *.bytes -File -ErrorAction SilentlyContinue)
    $codes = @(Get-ChildItem $CodeDir -Filter *.cs -File -Recurse -ErrorAction SilentlyContinue)
    if ($bytes.Count -eq 0 -or $codes.Count -eq 0) {
        throw "导出退出码为 0，但代码或 bytes 产物为空。"
    }

    $tables = Join-Path $CodeDir "Tables.cs"
    if (-not (Test-Path $tables)) {
        throw "缺少生成的 Tables.cs"
    }

    $tablesText = Get-Content $tables -Raw
    if ($tablesText -notmatch "GfTableLoadSpec") {
        throw "生成代码未包含项目协议 GfTableLoadSpec"
    }
    if ($tablesText -match "SchemaFingerprint|config_manifest|OffsetDataFile") {
        throw "生成代码仍含旧协议标记"
    }

    foreach ($file in $bytes) {
        if ($file.Name -like "*config_manifest*" -or $file.Name -like "*_offset.bytes") {
            throw "发现旧协议产物: $($file.FullName)"
        }

        $content = [System.IO.File]::ReadAllBytes($file.FullName)
        $ascii = [System.Text.Encoding]::ASCII.GetString($content)
        if ($ascii.Contains("GFCM") -or $ascii.Contains("config_manifest")) {
            throw "产物含旧协议标记: $($file.FullName)"
        }
    }
}

function Publish-StagedOutputs {
    param([string]$StageDir, [string]$DestDir)
    $parent = Split-Path $DestDir -Parent
    if (-not [string]::IsNullOrWhiteSpace($parent)) {
        New-Item -ItemType Directory -Force -Path $parent | Out-Null
    }

    $backup = "$DestDir.__prev"
    if (Test-Path $backup) {
        Remove-Item $backup -Recurse -Force
    }

    if (Test-Path $DestDir) {
        Move-Item $DestDir $backup
    }

    try {
        Move-Item $StageDir $DestDir
        if (Test-Path $backup) {
            Remove-Item $backup -Recurse -Force
        }
    } catch {
        if ((-not (Test-Path $DestDir)) -and (Test-Path $backup)) {
            Move-Item $backup $DestDir
        }
        throw
    }
}

if (-not (Test-Path $LubanDll)) {
    throw "未找到锁定的 Luban.dll: $LubanDll"
}

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    throw "未找到 dotnet"
}

$env:DOTNET_ROLL_FORWARD_TO_PRERELEASE = "1"
Assert-LubanLock
Assert-NoLegacyPluginLoaded

$stageRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("gf-gen-" + [guid]::NewGuid().ToString("N"))
$stageCode = Join-Path $stageRoot "code"
$stageData = Join-Path $stageRoot "data"
New-Item -ItemType Directory -Force -Path $stageCode | Out-Null
New-Item -ItemType Directory -Force -Path $stageData | Out-Null

try {
    if ($Stage -eq "official") {
        $argsList = @(
            $LubanDll, "-t", "client", "-c", "cs-bin", "-d", "bin",
            "--conf", $ConfPath, "--strict", "--locale", "zh",
            "-x", "outputCodeDir=$stageCode",
            "-x", "outputDataDir=$stageData"
        )
    } else {
        Assert-PluginReady
        $templateDir = Join-Path $DesignRoot "Templates"
        $exporter = "gf-bin"
        if ($env:DESIGN_ACCEPT_OMIT_EXPORTER -eq "1") {
            $exporter = ""
        }

        $argsList = @(
            $LubanDll, "-t", "client", "-c", "gf-cs-bin", "-d", "gf-bin",
            "--conf", $ConfPath, "--strict", "--locale", "zh",
            "--customTemplateDir", $templateDir,
            "-x", "outputCodeDir=$stageCode",
            "-x", "outputDataDir=$stageData"
        )
        if (-not [string]::IsNullOrWhiteSpace($exporter)) {
            $argsList += @("-x", "dataExporter=$exporter")
        }
    }

    Write-Host "[Luban] Stage=$Stage"
    Write-Host "  Conf: $ConfPath"
    Write-Host "  Code: $CodeOutDir"
    Write-Host "  Data: $DataOutDir"
    & dotnet @argsList
    if ($LASTEXITCODE -ne 0) {
        throw "Luban 导表失败，退出码: $LASTEXITCODE"
    }

    if ($Stage -eq "project") {
        Assert-ProjectOutputs -DataDir $stageData -CodeDir $stageCode
    } else {
        $officialBytes = @(Get-ChildItem $stageData -Filter *.bytes -File -ErrorAction SilentlyContinue)
        $officialCodes = @(Get-ChildItem $stageCode -Filter *.cs -File -Recurse -ErrorAction SilentlyContinue)
        if ($officialBytes.Count -eq 0 -or $officialCodes.Count -eq 0) {
            throw "官方对照退出码为 0，但代码或 bytes 产物为空。"
        }
    }

    Publish-StagedOutputs -StageDir $stageCode -DestDir $CodeOutDir
    Publish-StagedOutputs -StageDir $stageData -DestDir $DataOutDir
    Write-Host "[Luban] Export succeeded."
} finally {
    if (Test-Path $stageRoot) {
        Remove-Item $stageRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
