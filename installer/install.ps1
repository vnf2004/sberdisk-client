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

function Test-WinFspInstalled {
    $paths = @(
        "${env:ProgramFiles}\WinFsp\bin\winfsp-x64.dll",
        "${env:ProgramFiles(x86)}\WinFsp\bin\winfsp-x64.dll"
    )
    foreach ($p in $paths) {
        if (Test-Path $p) { return $true }
    }
    $key = Get-ItemProperty -Path "HKLM:\SOFTWARE\WinFsp" -ErrorAction SilentlyContinue
    if ($key) { return $true }
    $key32 = Get-ItemProperty -Path "HKLM:\SOFTWARE\WOW6432Node\WinFsp" -ErrorAction SilentlyContinue
    return [bool]$key32
}

function Install-WinFsp {
    $msiUrl = "https://github.com/winfsp/winfsp/releases/download/v2.0/winfsp-2.0.23075.msi"
    $msiPath = Join-Path $env:TEMP "winfsp-setup.msi"
    Write-Host "Downloading WinFsp..."
    Invoke-WebRequest -Uri $msiUrl -OutFile $msiPath
    Write-Host "Installing WinFsp (admin elevation may be required)..."
    $p = Start-Process -FileName "msiexec.exe" -ArgumentList "/i `"$msiPath`" /qn /norestart" -Verb RunAs -Wait -PassThru
    if ($p.ExitCode -ne 0 -and $p.ExitCode -ne 3010) {
        throw "WinFsp install failed with exit code $($p.ExitCode)"
    }
}

if (-not $AppSource) {
    $repoRoot = Split-Path -Parent $PSScriptRoot
    $AppSource = Join-Path $repoRoot "SberDisk.App\bin\Release\net8.0-windows"
}

if (-not (Test-Path (Join-Path $AppSource "SberDisk.Drive.exe"))) {
    throw "SberDisk.Drive.exe not found in $AppSource. Build Release first: dotnet build -c Release"
}

if (-not $SkipWinFsp) {
    if (Test-WinFspInstalled) {
        Write-Host "WinFsp: already installed"
    }
    else {
        Install-WinFsp
        if (-not (Test-WinFspInstalled)) {
            throw "WinFsp is still missing after install."
        }
        Write-Host "WinFsp: installed"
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
