param(
    [string]$CopyToDir = ''
)

$ErrorActionPreference = 'Stop'

$RepoRoot = Split-Path -Parent $PSScriptRoot
$Dotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' }

$MakeNsis = $env:NSIS_PATH
if ([string]::IsNullOrWhiteSpace($MakeNsis) -or -not (Test-Path $MakeNsis)) {
    $cmd = Get-Command makensis.exe -ErrorAction SilentlyContinue
    if ($cmd) {
        $MakeNsis = $cmd.Source
    } elseif (Test-Path 'C:\Program Files (x86)\NSIS\makensis.exe') {
        $MakeNsis = 'C:\Program Files (x86)\NSIS\makensis.exe'
    } elseif (Test-Path 'C:\My Code\BattleLab-Extended\.tools\nsis\makensis.exe') {
        $MakeNsis = 'C:\My Code\BattleLab-Extended\.tools\nsis\makensis.exe'
    }
}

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

$DistDir = Join-Path $RepoRoot 'dist'
New-Item -ItemType Directory -Force -Path $DistDir | Out-Null
Copy-Item -Force (Join-Path $PublishDir 'RedAlertDoctor.exe') (Join-Path $DistDir 'RedAlertDoctor.exe')

if (-not [string]::IsNullOrWhiteSpace($MakeNsis) -and (Test-Path $MakeNsis)) {
    Write-Host '=== 3. Building compact LZMA NSIS 3 Installer (<2 MB) ==='
    & $MakeNsis /INPUTCHARSET UTF8 (Join-Path $PSScriptRoot 'RedAlertDoctor.nsi')
    if ($LASTEXITCODE -ne 0) { throw "NSIS build failed with exit code $LASTEXITCODE" }
} else {
    Write-Host 'Skipping NSIS installer build (makensis.exe not found; set NSIS_PATH or install NSIS 3).'
}

if (-not [string]::IsNullOrWhiteSpace($CopyToDir) -and (Test-Path $CopyToDir)) {
    $setupExe = Get-ChildItem $DistDir -Filter 'RedAlertDoctor-Setup-v*.exe' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
    if ($setupExe) { Copy-Item -Force $setupExe.FullName (Join-Path $CopyToDir $setupExe.Name) }
    try {
        Copy-Item -Force (Join-Path $DistDir 'RedAlertDoctor.exe') (Join-Path $CopyToDir 'RedAlertDoctor.exe')
    } catch {
        Write-Host "Could not overwrite running RedAlertDoctor.exe in $CopyToDir"
    }
}

Get-ChildItem $DistDir | Select-Object Name, @{N='SizeKB';E={[Math]::Round($_.Length/1KB,1)}}, @{N='SizeMB';E={[Math]::Round($_.Length/1MB,2)}} | Format-Table -AutoSize
