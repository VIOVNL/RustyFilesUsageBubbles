# Removes RustyFiles Usage Bubbles for the current user: stops it, removes its "Start with Windows" entry, its plugin-only
# preferences and its program folder. UsageBubbles' own settings in %USERPROFILE%\.usage-bubbles are left untouched.
#
#   irm https://raw.githubusercontent.com/VIOVNL/RustyFilesUsageBubbles/main/uninstall.ps1 | iex
#
# Optional: -KeepSettings leaves %APPDATA%\RustyFilesUsageBubbles (hidden accounts, forced material).
[CmdletBinding()]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'RustyFilesUsageBubbles'),
    [switch]$KeepSettings
)

$ErrorActionPreference = 'Stop'
$name = 'RustyFilesUsageBubbles'

Get-Process -Name $name -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 350

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Test-Path $runKey) { Remove-ItemProperty -Path $runKey -Name $name -ErrorAction SilentlyContinue }

if (-not $KeepSettings) {
    $settings = Join-Path $env:APPDATA $name
    if (Test-Path -LiteralPath $settings) { Remove-Item -LiteralPath $settings -Recurse -Force }
}

if (Test-Path -LiteralPath $InstallDir) {
    Remove-Item -LiteralPath $InstallDir -Recurse -Force
}

Write-Host 'RustyFiles Usage Bubbles was removed. rustyfiles and UsageBubbles settings are unchanged.'
