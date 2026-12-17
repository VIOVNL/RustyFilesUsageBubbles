# Installs RustyFiles Usage Bubbles for the current user. No administrator rights are needed and the rustyfiles installation
# itself is not modified: the plugin lives beside it, starts with Windows and attaches to the running Dock.
#
#   irm https://raw.githubusercontent.com/VIOVNL/RustyFilesUsageBubbles/main/install.ps1 | iex
#
# Optional parameters when run from a checkout:
#   .\install.ps1 -FromLocal .\dist\RustyFilesUsageBubbles.exe -InstallDir C:\temp\rfub -NoStartup -NoLaunch
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'RustyFilesUsageBubbles'),
    [string]$FromLocal = '',
    [switch]$NoStartup,
    [switch]$NoLaunch
)

$ErrorActionPreference = 'Stop'
$name = 'RustyFilesUsageBubbles'
$exe = Join-Path $InstallDir "$name.exe"
$releaseUrl = "https://github.com/VIOVNL/$name/releases/latest/download/$name.exe"

Write-Host "RustyFiles Usage Bubbles installer"
Write-Host "  install folder: $InstallDir"

try { [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12 } catch { }

New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null

# Stop an older copy so its .exe can be replaced.
Get-Process -Name $name -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 350

if ($FromLocal) {
    if (-not (Test-Path -LiteralPath $FromLocal)) { throw "File not found: $FromLocal" }
    Copy-Item -LiteralPath $FromLocal -Destination $exe -Force
}
else {
    $tmp = Join-Path $InstallDir "$name.download.exe"
    Write-Host "  downloading $releaseUrl"
    Invoke-WebRequest -Uri $releaseUrl -OutFile $tmp -UseBasicParsing
    Move-Item -LiteralPath $tmp -Destination $exe -Force
}

if (-not $NoStartup) {
    $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    if (-not (Test-Path $runKey)) { New-Item -Path $runKey -Force | Out-Null }
    Set-ItemProperty -Path $runKey -Name $name -Value ('"' + $exe + '"')
    Write-Host '  added to "Start with Windows" (HKCU Run)'
}
else {
    Write-Host '  skipped "Start with Windows" (-NoStartup)'
}

if (-not $NoLaunch) {
    Start-Process -FilePath $exe
    Write-Host '  started'
}
else {
    Write-Host '  not started (-NoLaunch)'
}

Write-Host ''
Write-Host 'Done. Open rustyfiles with its Dock enabled; the Usage Bubbles island appears immediately left of'
Write-Host "the right island on every monitor that has a Dock. Right-click the island, then Settings."
Write-Host "Uninstall later with uninstall.ps1 (or: irm https://raw.githubusercontent.com/VIOVNL/$name/main/uninstall.ps1 | iex)."
