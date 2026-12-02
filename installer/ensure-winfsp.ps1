$ErrorActionPreference = "Stop"

function Test-WinFspInstalled {
    $paths = @(
        "${env:ProgramFiles}\WinFsp\bin\winfsp-x64.dll",
        "${env:ProgramFiles(x86)}\WinFsp\bin\winfsp-x64.dll"
    )
    foreach ($p in $paths) {
        if (Test-Path $p) { return $true }
    }
    return $false
}

if (Test-WinFspInstalled) {
    Write-Output "WinFsp already installed"
    exit 0
}

$msiUrl = "https://github.com/winfsp/winfsp/releases/download/v2.0/winfsp-2.0.23075.msi"
$msiPath = Join-Path $env:TEMP "winfsp-setup.msi"
Invoke-WebRequest -Uri $msiUrl -OutFile $msiPath
$p = Start-Process -FileName "msiexec.exe" -ArgumentList "/i `"$msiPath`" /qn /norestart" -Verb RunAs -Wait -PassThru
if (-not (Test-WinFspInstalled)) {
    Write-Error "WinFsp installation failed (exit $($p.ExitCode))"
    exit 1
}
Write-Output "WinFsp installed"
exit 0
