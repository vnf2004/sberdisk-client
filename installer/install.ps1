#Requires -Version 5.1
<#
.SYNOPSIS
  Installs SberDisk Drive and ensures WinFsp is present.
#>
[CmdletBinding()]
param(
    [string]$AppSource = "",
    [string]$InstallDir = "$env:LOCALAPPDATA\Programs\SberDiskDrive",
    [switch]$SkipWinFsp,
    [switch]$EnableAutostart
)

$ErrorActionPreference = "Stop"

if (-not $AppSource) {
    $repoRoot = Split-Path -Parent $PSScriptRoot
    $AppSource = Join-Path $repoRoot "SberDisk.App\bin\Release\net11.0-windows"
}

if (-not (Test-Path (Join-Path $AppSource "SberDisk.Drive.exe"))) {
    throw "SberDisk.Drive.exe not found in $AppSource. Build Release first: dotnet build -c Release"
}

if (-not $SkipWinFsp) {
    $ensure = Join-Path $PSScriptRoot "ensure-winfsp.ps1"
    & $ensure
    if ($LASTEXITCODE -ne 0) {
        throw "WinFsp ensure failed with exit code $LASTEXITCODE"
    }
}

Write-Host "Installing app to $InstallDir"
New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
Copy-Item -Path (Join-Path $AppSource "*") -Destination $InstallDir -Recurse -Force

$exe = Join-Path $InstallDir "SberDisk.Drive.exe"
$shortcutDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
New-Item -ItemType Directory -Force -Path $shortcutDir | Out-Null
$wsh = New-Object -ComObject WScript.Shell
$lnk = $wsh.CreateShortcut((Join-Path $shortcutDir "SberDisk Drive.lnk"))
$lnk.TargetPath = $exe
$lnk.WorkingDirectory = $InstallDir
$lnk.Save()

if ($EnableAutostart) {
    $runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
    New-ItemProperty -Path $runKey -Name "SberDiskDrive" -Value "`"$exe`"" -PropertyType String -Force | Out-Null
    Write-Host "Autostart: enabled"
}

Write-Host "Done. Launch: $exe"
Start-Process $exe
