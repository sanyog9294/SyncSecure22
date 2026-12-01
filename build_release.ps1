<#
.SYNOPSIS
    Builds SyncSecure 22 (Release x64 Portable + Inno Setup 6 Stable Installer)
    matching the RDP Shadow build and packaging pipeline, with optional Authenticode
    signing and SHA-256 checksum manifest generation.
#>
[CmdletBinding()]
param(
    [switch]$SkipPublish,
    [string]$SignThumbprint = "",
    [string]$TimestampUrl = "https://timestamp.digicert.com"
)

$ErrorActionPreference = "Stop"

$RootDir = $PSScriptRoot
$CsprojPath = Join-Path $RootDir "src\SyncSecure22.csproj"
$PublishDir = Join-Path $RootDir "src\bin\Release\publish"
$BinDir = Join-Path $RootDir "bin"
$PortableDir = Join-Path $RootDir "Portable"
$StableDir = Join-Path $RootDir "Stable"
$IssPath = Join-Path $RootDir "installer.iss"
$ChecksumsPath = Join-Path $RootDir "SHA256SUMS.txt"

$PublishedExe = Join-Path $PublishDir "SyncSecure22.exe"
$BinExe = Join-Path $BinDir "SyncSecure22.exe"
$PortableExe = Join-Path $PortableDir "SyncSecure22_v1.0.0_x64_AMD_Portable.exe"
$SetupExe = Join-Path $StableDir "SyncSecure22_v1.0.0_Setup_x64_AMD.exe"

function Invoke-CodeSign {
    param([string]$FilePath)
    if ([string]::IsNullOrWhiteSpace($SignThumbprint)) { return }
    $signtool = Get-Command signtool.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
    if (-not $signtool) {
        $signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Recurse -Filter "signtool.exe" -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\' } | Select-Object -ExpandProperty FullName -First 1
    }
    if (-not $signtool) {
        throw "signtool.exe not found while -SignThumbprint was specified."
    }
    & $signtool sign /sha1 $SignThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 $FilePath
    if ($LASTEXITCODE -ne 0) {
        throw "signtool.exe failed for $FilePath with exit code $LASTEXITCODE"
    }
}

Write-Host "=== SyncSecure 22 Release Packaging (RDP Shadow Style) ===" -ForegroundColor Cyan

if (-not $SkipPublish) {
    Write-Host "[1/4] Publishing Release x64 single-file binary (.NET 10 LTS)..." -ForegroundColor Yellow
    dotnet publish $CsprojPath -c Release -r win-x64 -o $PublishDir
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed with exit code $LASTEXITCODE"
    }
}

if (-not (Test-Path $PublishedExe)) {
    throw "Published binary not found at: $PublishedExe"
}

Write-Host "[2/4] Updating bin/ and Portable edition..." -ForegroundColor Yellow
New-Item -ItemType Directory -Force -Path $BinDir | Out-Null
New-Item -ItemType Directory -Force -Path $PortableDir | Out-Null
New-Item -ItemType Directory -Force -Path $StableDir | Out-Null

Copy-Item -Force $PublishedExe $BinExe
Invoke-CodeSign -FilePath $BinExe
Copy-Item -Force (Join-Path $RootDir "src\app.ico") (Join-Path $BinDir "app.ico")
Copy-Item -Force $BinExe $PortableExe

Write-Host "[3/4] Compiling Inno Setup 6 installer wizard..." -ForegroundColor Yellow
$IsccCandidates = @(
    (Join-Path $env:LOCALAPPDATA "Programs\Inno Setup 6\ISCC.exe"),
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
)
$IsccExe = $IsccCandidates | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $IsccExe) {
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { $IsccExe = $cmd.Source }
}
if (-not $IsccExe) {
    throw "Inno Setup 6 (ISCC.exe) was not found. Install Inno Setup 6 and retry."
}

$IsccArgs = @()
if (-not [string]::IsNullOrWhiteSpace($SignThumbprint)) {
    $signtool = Get-Command signtool.exe -ErrorAction SilentlyContinue | Select-Object -ExpandProperty Source -First 1
    if (-not $signtool) {
        $signtool = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin" -Recurse -Filter "signtool.exe" -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\' } | Select-Object -ExpandProperty FullName -First 1
    }
    if (-not $signtool) {
        throw "signtool.exe not found while -SignThumbprint was specified."
    }
    $IsccArgs += "/DMySignTool"
    $IsccArgs += "/Ssigntool=`"$signtool`" sign /sha1 $SignThumbprint /fd SHA256 /tr $TimestampUrl /td SHA256 `$f"
}

& $IsccExe @IsccArgs $IssPath
if ($LASTEXITCODE -ne 0) {
    throw "ISCC.exe failed with exit code $LASTEXITCODE"
}

if (-not (Test-Path $SetupExe)) {
    throw "Expected Setup installer missing at: $SetupExe"
}

Invoke-CodeSign -FilePath $SetupExe

Write-Host "[4/4] Generating SHA-256 release checksums..." -ForegroundColor Yellow
$hashes = @($BinExe, $PortableExe, $SetupExe) | ForEach-Object {
    $h = (Get-FileHash -Path $_ -Algorithm SHA256).Hash.ToLowerInvariant()
    $rel = $_.Substring($RootDir.Length).TrimStart('\', '/').Replace('\', '/')
    "$h  $rel"
}
Set-Content -Path $ChecksumsPath -Value $hashes -Encoding UTF8

Write-Host ""
Write-Host "Build & Packaging Completed Successfully:" -ForegroundColor Green
Write-Host "  - Binary:    $BinExe"
Write-Host "  - Portable:  $PortableExe"
Write-Host "  - Setup:     $SetupExe"
Write-Host "  - Checksums: $ChecksumsPath"
