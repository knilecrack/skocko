# Installs or updates skocko for the current user, registers it to start at logon and starts it.
#   irm https://raw.githubusercontent.com/knilecrack/skocko/main/install.ps1 | iex
$ErrorActionPreference = 'Stop'
$dir = "$env:LOCALAPPDATA\Skocko"
$url = 'https://github.com/knilecrack/skocko/releases/latest/download'

New-Item -ItemType Directory -Force $dir | Out-Null
if (Test-Path "$dir\skocko.exe") {
    # A running exe can't be replaced
    Start-Process "$dir\skocko.exe" '--exit' -Wait
    Start-Sleep -Seconds 1
}
Invoke-WebRequest "$url/skocko.exe" -OutFile "$dir\skocko.exe"
if (-not (Test-Path "$dir\skocko.ini")) {
    Invoke-WebRequest "$url/skocko.ini" -OutFile "$dir\skocko.ini"
}
Start-Process "$dir\skocko.exe" '--startup', 'on' -Wait
Start-Process "$dir\skocko.exe"
"skocko is running. Settings: $dir\skocko.ini"
