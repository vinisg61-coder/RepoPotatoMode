#requires -Version 5.1
<#
.SYNOPSIS
    Compila o plugin e gera todos os artefatos de release do Repo Potato Mode.
.DESCRIPTION
    - Compila src\ em Release (opcional com -SkipBuild) e copia a DLL para dist\.
    - Baixa/verifica o BepInEx 5.4.23.6 (Windows x64) e monta o payload.
    - Compila o instalador Windows com Inno Setup (installer\RepoPotatoMode.iss).
    - Gera o pacote Linux/Steam Deck (.tar.gz e .run) com scripts\make-linux-package.py.
    - Copia a DLL avulsa e gera docs\downloads\SHA256SUMS.txt.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package-release.ps1 -Version 1.0.0
#>
[CmdletBinding()]
param(
    [string]$Version = "1.0.0",
    [string]$RepoSlug = "vinisg61-coder/RepoPotatoMode",
    [string]$SiteUrl = "",
    [string]$Dotnet = "",
    [string]$Iscc = "",
    [string]$Python = "",
    [string]$GameDir = "",
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"

$Root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$BuildDir = Join-Path $Root "build"
$PayloadDir = Join-Path $BuildDir "payload"
$CacheDir = Join-Path $BuildDir "cache"
$DownloadsDir = Join-Path $Root "docs\downloads"
$BepInExVersion = "5.4.23.6"
$BepInExSha256 = "6c57a714a892efb4e9e1fef63d608a3391f30ec984031c465404e4ee381a0755"
$BepInExUrl = "https://github.com/BepInEx/BepInEx/releases/download/v$BepInExVersion/BepInEx_win_x64_$BepInExVersion.zip"

if ([string]::IsNullOrWhiteSpace($SiteUrl)) {
    if ($RepoSlug -eq "OWNER/RepoPotatoMode") {
        $SiteUrl = "https://github.com/OWNER/RepoPotatoMode"
    } else {
        $SiteUrl = "https://$($RepoSlug.Split('/')[0]).github.io/$($RepoSlug.Split('/')[1])/"
    }
}

function Find-Executable {
    param([string]$Name, [string[]]$Candidates, [string]$ParamValue)
    if (-not [string]::IsNullOrWhiteSpace($ParamValue)) {
        if (Test-Path -LiteralPath $ParamValue) { return (Resolve-Path -LiteralPath $ParamValue).Path }
        throw "Executável não encontrado: $ParamValue"
    }
    $cmd = Get-Command $Name -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($cmd) { return $cmd.Source }
    foreach ($c in $Candidates) {
        if ($c -and (Test-Path -LiteralPath $c)) { return $c }
    }
    throw "Não encontrei '$Name'. Informe o caminho completo pelo parâmetro correspondente ou instale a ferramenta."
}

function Get-Sha256 {
    param([string]$Path)
    (Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash.ToLowerInvariant()
}

New-Item -ItemType Directory -Force -Path $BuildDir, $CacheDir, $DownloadsDir | Out-Null

if (-not $SkipBuild) {
    if ($GameDir -and -not (Test-Path -LiteralPath (Join-Path $GameDir "REPO_Data\Managed\UnityEngine.dll"))) {
        throw "GameDir inválido (UnityEngine.dll não encontrado): $GameDir"
    }
    if ([string]::IsNullOrWhiteSpace($Dotnet)) {
        $Dotnet = Find-Executable -Name "dotnet" -Candidates @("$env:USERPROFILE\.dotnet\dotnet.exe", "C:\Program Files\dotnet\dotnet.exe") -ParamValue ""
    } elseif (-not (Test-Path -LiteralPath $Dotnet)) {
        throw "dotnet não encontrado: $Dotnet"
    }
    Write-Host "==> Compilando plugin (Release)..." -ForegroundColor Cyan
    $buildArgs = @("build", "-c", "Release")
    if ($GameDir) { $buildArgs += "-p:GameDir=$GameDir" }
    & $Dotnet @buildArgs
    if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar o plugin (dotnet build retornou $LASTEXITCODE)." }
}

$PluginDll = Join-Path $Root "dist\RepoPotatoMode.dll"
if (-not (Test-Path -LiteralPath $PluginDll)) { throw "DLL do plugin não encontrada em dist\RepoPotatoMode.dll." }
$PluginHash = Get-Sha256 $PluginDll
Write-Host "==> Plugin: dist\RepoPotatoMode.dll ($PluginHash)" -ForegroundColor Cyan

# BepInEx 5.4.23.6 (Windows x64) - usado tambem no pacote Linux/Proton.
$BepInExZip = Join-Path $CacheDir "BepInEx_win_x64_$BepInExVersion.zip"
if (-not (Test-Path -LiteralPath $BepInExZip)) {
    Write-Host "==> Baixando BepInEx $BepInExVersion..." -ForegroundColor Cyan
    Invoke-WebRequest -Uri $BepInExUrl -OutFile $BepInExZip -UseBasicParsing -TimeoutSec 120
}
$ZipHash = Get-Sha256 $BepInExZip
if ($ZipHash -ne $BepInExSha256) {
    Remove-Item -LiteralPath $BepInExZip -Force -ErrorAction SilentlyContinue
    throw "SHA-256 do BepInEx não confere. Esperado $BepInExSha256, obtido $ZipHash."
}

if (Test-Path -LiteralPath $PayloadDir) { Remove-Item -LiteralPath $PayloadDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $PayloadDir | Out-Null
Expand-Archive -LiteralPath $BepInExZip -DestinationPath $PayloadDir -Force
Copy-Item -LiteralPath $PluginDll -Destination (Join-Path $PayloadDir "RepoPotatoMode.dll") -Force

$DownloadsOld = @(
    "RepoPotatoMode-Setup-$Version.exe",
    "RepoPotatoMode-Linux-x64-$Version.tar.gz",
    "RepoPotatoMode-Linux-x64-$Version.run",
    "RepoPotatoMode-$Version.dll",
    "SHA256SUMS.txt"
)
foreach ($name in $DownloadsOld) {
    $path = Join-Path $DownloadsDir $name
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force }
}

# Instalador Windows (Inno Setup 6).
$isccCandidates = @(
    "C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
    "C:\Program Files\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "$env:LOCALAPPDATA\Programs\Inno Setup 7\ISCC.exe",
    "$env:TEMP\opencode\InnoSetup6\ISCC.exe"
)
$IsccExe = Find-Executable -Name "ISCC.exe" -Candidates $isccCandidates -ParamValue $Iscc
Write-Host "==> Compilando instalador Windows com ISCC ($IsccExe)..." -ForegroundColor Cyan
$Iss = Join-Path $Root "installer\RepoPotatoMode.iss"
& $IsccExe $Iss "/DPayloadDir=$PayloadDir" "/DOutputDir=$DownloadsDir" "/DAppVersion=$Version" "/DSiteUrl=$SiteUrl"
if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar o instalador (ISCC retornou $LASTEXITCODE)." }
$SetupExe = Join-Path $DownloadsDir "RepoPotatoMode-Setup-$Version.exe"
if (-not (Test-Path -LiteralPath $SetupExe)) { throw "Instalador não foi gerado: $SetupExe" }

# Pacote Linux / Steam Deck.
$pyCandidates = @(
    "$env:LOCALAPPDATA\Programs\Python\Python313\python.exe",
    "$env:LOCALAPPDATA\Programs\Python\Python312\python.exe",
    "C:\Python312\python.exe",
    "C:\Python313\python.exe"
)
$PythonExe = Find-Executable -Name "python" -Candidates $pyCandidates -ParamValue $Python
Write-Host "==> Gerando pacote Linux/Steam Deck..." -ForegroundColor Cyan
$pyScript = Join-Path $PSScriptRoot "make-linux-package.py"
& $PythonExe $pyScript --payload $PayloadDir --plugin $PluginDll --version $Version --output $DownloadsDir --repo-root $Root
if ($LASTEXITCODE -ne 0) { throw "Falha ao gerar o pacote Linux (python retornou $LASTEXITCODE)." }

# DLL avulsa.
$DllName = "RepoPotatoMode-$Version.dll"
Copy-Item -LiteralPath $PluginDll -Destination (Join-Path $DownloadsDir $DllName) -Force

# Checksums (formato sha256sum -c).
$artifactNames = @(
    "RepoPotatoMode-Setup-$Version.exe",
    "RepoPotatoMode-Linux-x64-$Version.tar.gz",
    "RepoPotatoMode-Linux-x64-$Version.run",
    $DllName
)
$sumLines = foreach ($name in $artifactNames) {
    $path = Join-Path $DownloadsDir $name
    if (-not (Test-Path -LiteralPath $path)) { throw "Artefato ausente: $path" }
    "{0}  {1}" -f (Get-Sha256 $path), $name
}
$utf8NoBom = New-Object System.Text.UTF8Encoding($false)
[System.IO.File]::WriteAllLines((Join-Path $DownloadsDir "SHA256SUMS.txt"), [string[]]$sumLines, $utf8NoBom)

Write-Host ""
Write-Host "==> Artefatos gerados em docs\downloads:" -ForegroundColor Green
Get-ChildItem -LiteralPath $DownloadsDir -File | Sort-Object Name | ForEach-Object {
    "{0,-44} {1,10:N0} bytes  {2}" -f $_.Name, $_.Length, (Get-Sha256 $_.FullName)
}
