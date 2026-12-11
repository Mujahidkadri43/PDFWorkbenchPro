<#
.SYNOPSIS
    Builds, tests, publishes (self-contained win-x64), and packages PDF Workbench Pro into PDFWorkbenchPro-Setup-x64.exe.
.DESCRIPTION
    Run on Windows 10/11 x64 with .NET 10 SDK and Inno Setup 6 installed.
    Optionally pass -CertThumbprint to Authenticode-sign the executable and installer.
#>
[CmdletBinding()]
param(
    [string]$Configuration = "Release",
    [string]$Runtime = "win-x64",
    [string]$CertThumbprint = "",
    [string]$TimestampServer = "http://timestamp.digicert.com",
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$RepoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$PublishDir = Join-Path $RepoRoot "artifacts\publish\$Runtime"
$DistDir = Join-Path $RepoRoot "dist"
$IssPath = Join-Path $RepoRoot "installer\PDFWorkbench.Installer\PDFWorkbenchPro-Setup-x64.iss"

Write-Host "=== PDF Workbench Pro Windows x64 Release Pipeline ===" -ForegroundColor Cyan

# 1. Verify .NET SDK
$dotnetVersion = & dotnet --version
Write-Host "Using .NET SDK: $dotnetVersion"

# 2. Restore & Build
Write-Host "`n[1/4] Restoring and building solution..." -ForegroundColor Yellow
& dotnet restore (Join-Path $RepoRoot "PDFWorkbenchPro.sln")
& dotnet build (Join-Path $RepoRoot "PDFWorkbenchPro.sln") -c $Configuration --no-restore

# 3. Run Automated Tests
if (-not $SkipTests) {
    Write-Host "`n[2/4] Running xUnit test suite..." -ForegroundColor Yellow
    & dotnet test (Join-Path $RepoRoot "tests\PDFWorkbench.Tests\PDFWorkbench.Tests.csproj") -c $Configuration --no-build --logger "trx;LogFileName=TestResults.trx"
}

# 4. Publish Self-Contained Windows x64 Binary
Write-Host "`n[3/4] Publishing self-contained $Runtime application..." -ForegroundColor Yellow
if (Test-Path $PublishDir) { Remove-Item $PublishDir -Recurse -Force }
& dotnet publish (Join-Path $RepoRoot "src\PDFWorkbench.Presentation\PDFWorkbench.Presentation.csproj") `
    -c $Configuration `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=false `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -o $PublishDir

# Optional Authenticode signing of application binary
$ExePath = Join-Path $PublishDir "PDFWorkbench.Presentation.exe"
if ($CertThumbprint -and (Test-Path $ExePath)) {
    Write-Host "Signing application binary with certificate $CertThumbprint..." -ForegroundColor Green
    & signtool sign /sha1 $CertThumbprint /fd SHA256 /tr $TimestampServer /td SHA256 $ExePath
} else {
    Write-Host "NOTE: No code-signing certificate supplied. Binaries are UNSIGNED and may trigger Windows SmartScreen." -ForegroundColor DarkYellow
}

# 5. Build Installer via Inno Setup 6
Write-Host "`n[4/4] Compiling PDFWorkbenchPro-Setup-x64.exe via Inno Setup..." -ForegroundColor Yellow
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null
$IsccCandidates = @(
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
    "iscc.exe"
)
$Iscc = $IsccCandidates | Where-Object { Get-Command $_ -ErrorAction SilentlyContinue } | Select-Object -First 1
if (-not $Iscc) {
    throw "Inno Setup 6 (ISCC.exe) not found. Install Inno Setup 6 from https://jrsoftware.org/isinfo.php and re-run."
}

& $Iscc "/DPublishDir=$PublishDir" "/DOutputDir=$DistDir" $IssPath

$InstallerPath = Join-Path $DistDir "PDFWorkbenchPro-Setup-x64.exe"
if ($CertThumbprint -and (Test-Path $InstallerPath)) {
    Write-Host "Signing installer with certificate $CertThumbprint..." -ForegroundColor Green
    & signtool sign /sha1 $CertThumbprint /fd SHA256 /tr $TimestampServer /td SHA256 $InstallerPath
}

Write-Host "`nBuild complete: $InstallerPath" -ForegroundColor Green
