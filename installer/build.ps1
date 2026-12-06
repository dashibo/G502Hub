# Builds dist\G502Hub-Setup.exe from dist\G502Hub.exe with Inno Setup 6 (installed if missing).
#   ./installer/build.ps1 -Version 0.5.0
param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = "Stop"

$iscc = @("${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe", "$env:ProgramFiles\Inno Setup 6\ISCC.exe", "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe") |
    Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) {
    choco install innosetup -y --no-progress | Out-Host
    $iscc = "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
}

$root = Split-Path $PSScriptRoot -Parent
if (-not (Test-Path "$root\dist\G502Hub.exe")) { throw "dist\G502Hub.exe is missing: build it first" }
& $iscc "/DAppVersion=$Version" "$PSScriptRoot\G502Hub.iss"
if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)" }
Get-Item "$root\dist\G502Hub-Setup.exe" | ForEach-Object { "{0}  {1:N1} MB" -f $_.Name, ($_.Length / 1MB) }
