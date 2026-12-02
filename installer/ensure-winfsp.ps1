$ErrorActionPreference = "Stop"

$requiredMajor = 2
$requiredMinor = 2
$msiUrl = "https://github.com/winfsp/winfsp/releases/download/v2.2/winfsp-2.2.26323.msi"

function Get-WinFspNativeDll {
    $dirs = @(
        "${env:ProgramFiles(x86)}\WinFsp\bin",
        "${env:ProgramFiles}\WinFsp\bin"
    )
    foreach ($d in $dirs) {
        $p = Join-Path $d "winfsp-x64.dll"
        if (Test-Path $p) { return $p }
    }
    return $null
}

function Test-WinFspCompatible {
    $dll = Get-WinFspNativeDll
    if (-not $dll) { return $false }
    $vi = [System.Diagnostics.FileVersionInfo]::GetVersionInfo($dll)
    return ($vi.FileMajorPart -eq $requiredMajor) -and ($vi.FileMinorPart -ge $requiredMinor)
}

if (Test-WinFspCompatible) {
    Write-Output "WinFsp already compatible ($((Get-WinFspNativeDll)))"
    exit 0
}

$msiPath = Join-Path $env:TEMP "winfsp-2.2.26323.msi"
Write-Output "Downloading $msiUrl"
Invoke-WebRequest -Uri $msiUrl -OutFile $msiPath
Write-Output "Installing WinFsp 2.2..."
$p = Start-Process -FilePath "msiexec.exe" -ArgumentList "/i `"$msiPath`" /qn /norestart INSTALLLEVEL=1000" -Verb RunAs -Wait -PassThru
if (-not (Test-WinFspCompatible)) {
    Write-Error "WinFsp installation failed or still incompatible (exit $($p.ExitCode))"
    exit 1
}
Write-Output "WinFsp 2.2 installed"
exit 0
