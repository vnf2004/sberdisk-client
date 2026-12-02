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

function Test-WinFspCompatible {
    $dllCandidates = @(
        "${env:ProgramFiles(x86)}\WinFsp\bin\winfsp-x64.dll",
        "${env:ProgramFiles}\WinFsp\bin\winfsp-x64.dll"
    )
    foreach ($p in $dllCandidates) {
        if (Test-Path $p) {
            $vi = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($p)
            if ($vi.FileMajorPart -eq 2 -and $vi.FileMinorPart -ge 2) { return $true }
        }
    }
    return $false
}

function Install-WinFsp {
    $msiUrl = "https://github.com/winfsp/winfsp/releases/download/v2.2/winfsp-2.2.26323.msi"
    $msiPath = Join-Path $env:TEMP "winfsp-2.2.26323.msi"
    Write-Host "Downloading WinFsp 2.2..."
    Invoke-WebRequest -Uri $msiUrl -OutFile $msiPath
    Write-Host "Installing WinFsp 2.2 (admin elevation may be required)..."
    $p = Start-Process -FilePath "msiexec.exe" -ArgumentList "/i `"$msiPath`" /qn /norestart INSTALLLEVEL=1000" -Verb RunAs -Wait -PassThru
    if ($null -eq $p -or ($p.ExitCode -ne 0 -and $p.ExitCode -ne 3010)) {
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
    if (Test-WinFspCompatible) {
        Write-Host "WinFsp: compatible version already installed"
    }
    else {
        Install-WinFsp
        if (-not (Test-WinFspCompatible)) {
            throw "WinFsp is still missing or incompatible after install (need 2.2+)."
        }
        Write-Host "WinFsp: installed/updated to 2.2"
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
