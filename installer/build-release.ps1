$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent $PSScriptRoot
$Dotnet = 'C:\Users\darth\AppData\Local\Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' }

$MakeNsis = 'C:\My Code\BattleLab-Extended\.tools\nsis\makensis.exe'
if (-not (Test-Path $MakeNsis)) { $MakeNsis = 'makensis.exe' }

Set-Location $RepoRoot

Write-Host '=== 1. Running full unit test suite ==='
& $Dotnet test tests\RedAlertDoctor.Tests\RedAlertDoctor.Tests.csproj -c Release
if ($LASTEXITCODE -ne 0) { throw "Tests failed with exit code $LASTEXITCODE" }

Write-Host '=== 2. Publishing lightweight single-file win-x64 RedAlertDoctor.exe (framework-dependent) ==='
$PublishDir = Join-Path $RepoRoot 'publish\win-x64'
if (Test-Path $PublishDir) { Remove-Item $PublishDir -Recurse -Force }
& $Dotnet publish src\RedAlertDoctor.App\RedAlertDoctor.App.csproj `
    -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false `
    -o $PublishDir
if ($LASTEXITCODE -ne 0) { throw "Publish failed with exit code $LASTEXITCODE" }

Write-Host '=== 3. Building compact LZMA NSIS 3 Installer (<2 MB, Discord-friendly!) ==='
$DistDir = Join-Path $RepoRoot 'dist'
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null
Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $DistDir 'RedAlertDoctor-Setup-v1.2.0.exe')
& $MakeNsis /INPUTCHARSET UTF8 (Join-Path $PSScriptRoot 'RedAlertDoctor.nsi')
if ($LASTEXITCODE -ne 0) { throw "NSIS build failed with exit code $LASTEXITCODE" }

Copy-Item -Force (Join-Path $PublishDir 'RedAlertDoctor.exe') (Join-Path $DistDir 'RedAlertDoctor.exe')

$AppsDir = 'C:\My Code\RA3-Decomp\Apps'
if (Test-Path $AppsDir) {
    Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $AppsDir 'RedAlertDoctor-Setup-v1.0.0.exe')
    Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $AppsDir 'RedAlertDoctor-Setup-v1.0.1.exe')
    Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $AppsDir 'RedAlertDoctor-Setup-v1.0.2.exe')
    Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $AppsDir 'RedAlertDoctor-Setup-v1.1.0.exe')
    Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $AppsDir 'RedAlertDoctor-Setup-v1.2.0.exe')
    Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $AppsDir 'RedAlertDoctor-v1.2.0.exe')
    Copy-Item -Force (Join-Path $DistDir 'RedAlertDoctor-Setup-v1.2.1.exe') (Join-Path $AppsDir 'RedAlertDoctor-Setup-v1.2.1.exe')
    try {
        Copy-Item -Force (Join-Path $DistDir 'RedAlertDoctor.exe') (Join-Path $AppsDir 'RedAlertDoctor.exe')
        Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $AppsDir 'RedAlertDoctor-v1.2.1.exe')
        Write-Host "Copied release outputs to $AppsDir"
    } catch {
        Copy-Item -Force (Join-Path $DistDir 'RedAlertDoctor.exe') (Join-Path $AppsDir 'RedAlertDoctor-v1.2.1.exe')
        Write-Host "RedAlertDoctor.exe is currently open; copied new portable build to $AppsDir\RedAlertDoctor-v1.2.1.exe"
    }
}

Get-ChildItem $DistDir | Select-Object Name, @{N='SizeKB';E={[Math]::Round($_.Length/1KB,1)}}, @{N='SizeMB';E={[Math]::Round($_.Length/1MB,2)}} | Format-Table -AutoSize
