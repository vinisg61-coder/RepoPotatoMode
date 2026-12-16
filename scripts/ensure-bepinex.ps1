param(
    [Parameter(Mandatory = $true)][string]$GameDir,
    [Parameter(Mandatory = $true)][string]$Version,
    [Parameter(Mandatory = $true)][string]$Sha256
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$coreDir = Join-Path $GameDir 'BepInEx\core'
$bepInExDll = Join-Path $coreDir 'BepInEx.dll'
$harmonyDll = Join-Path $coreDir '0Harmony.dll'

if ((Test-Path -LiteralPath $bepInExDll) -and (Test-Path -LiteralPath $harmonyDll)) {
    Write-Host "[RepoPotatoMode] BepInEx $Version ja instalado em $GameDir"
    exit 0
}

if (-not (Test-Path -LiteralPath $GameDir)) {
    throw "Pasta do jogo nao encontrada: $GameDir"
}

$zipName = "BepInEx_win_x64_$Version.zip"
$url = "https://github.com/BepInEx/BepInEx/releases/download/v$Version/$zipName"
$tempRoot = Join-Path $env:TEMP 'RepoPotatoMode_BepInEx'
$zipPath = Join-Path $tempRoot $zipName
New-Item -ItemType Directory -Force -Path $tempRoot | Out-Null

function Test-ZipHash {
    param([string]$Path, [string]$Expected)
    if (-not (Test-Path -LiteralPath $Path)) { return $false }
    $actual = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    return ($actual -ieq $Expected)
}

if (-not (Test-ZipHash -Path $zipPath -Expected $Sha256)) {
    if (Test-Path -LiteralPath $zipPath) {
        Remove-Item -LiteralPath $zipPath -Force
    }

    Write-Host "[RepoPotatoMode] Baixando BepInEx $Version de $url"
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

    $downloaded = $false
    for ($attempt = 1; $attempt -le 3 -and -not $downloaded; $attempt++) {
        try {
            Invoke-WebRequest -Uri $url -OutFile $zipPath -UseBasicParsing
            $downloaded = $true
        }
        catch {
            Write-Warning "[RepoPotatoMode] Tentativa $attempt falhou: $($_.Exception.Message)"
            Start-Sleep -Seconds 2
        }
    }

    if (-not $downloaded) {
        throw "Falha ao baixar BepInEx $Version de $url"
    }

    if (-not (Test-ZipHash -Path $zipPath -Expected $Sha256)) {
        Remove-Item -LiteralPath $zipPath -Force -ErrorAction SilentlyContinue
        throw "SHA-256 do BepInEx $Version nao confere. Download corrompido ou versao diferente."
    }
}

Write-Host "[RepoPotatoMode] Extraindo BepInEx $Version em $GameDir"
Expand-Archive -LiteralPath $zipPath -DestinationPath $GameDir -Force

if (-not ((Test-Path -LiteralPath $bepInExDll) -and (Test-Path -LiteralPath $harmonyDll))) {
    throw "BepInEx foi extraido, mas BepInEx.dll/0Harmony.dll nao foram encontrados em $coreDir."
}

Write-Host "[RepoPotatoMode] BepInEx $Version instalado com sucesso."
