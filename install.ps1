# Installs Focus Planner for this user, with Start menu and desktop shortcuts, starting with Windows, and the Claude plugin that plans with it.
# No administrator rights needed.
#   install.ps1             installs or updates, then starts the app
#   install.ps1 -Uninstall  removes the app; your plan in %APPDATA%\FocusPlanner stays
param([switch]$Uninstall)
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:LOCALAPPDATA 'Programs\FocusPlanner'
$exe = Join-Path $dir 'FocusPlanner.exe'
$market = Join-Path $dir 'claude'
$claude = (Get-Command claude -ErrorAction SilentlyContinue).Source
# The one in Startup opens Focus when Windows starts. Windows remembers it if the user turns that off.
$links = 'Programs', 'Desktop', 'Startup' | ForEach-Object { Join-Path ([Environment]::GetFolderPath($_)) 'Focus Planner.lnk' }

# Always from the current source, and before the running app stops.
if (-not $Uninstall) { & (Join-Path $PSScriptRoot 'build.ps1') }

Get-Process FocusPlanner -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe } | Stop-Process -Force
Start-Sleep -Milliseconds 500

if ($Uninstall) {
    if ($claude) { & $claude plugin uninstall focus@focus-planner; & $claude plugin marketplace remove focus-planner }
    if (Test-Path $market) { Remove-Item $market -Recurse -Force -ErrorAction SilentlyContinue }
    $links + $exe | Where-Object { Test-Path $_ } | Remove-Item -Force
    if ((Test-Path $dir) -and -not (Get-ChildItem $dir)) { Remove-Item $dir }
    'Focus Planner is removed. Your plan is still in ' + (Join-Path $env:APPDATA 'FocusPlanner')
    return
}

$built = Join-Path $PSScriptRoot 'bin\FocusPlanner.exe'
New-Item -ItemType Directory -Force $dir | Out-Null
Copy-Item $built $exe -Force
$shell = New-Object -ComObject WScript.Shell
foreach ($path in $links) {
    $s = $shell.CreateShortcut($path)
    $s.TargetPath = $exe
    $s.WorkingDirectory = $dir
    $s.Description = 'Time blocks with focus sessions'
    $s.Save()
}
Start-Process $exe -WorkingDirectory $dir
Start-Sleep -Seconds 2
"Installed: $exe"
'Running: ' + [bool](Get-Process FocusPlanner -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })

# The plugin, for every chat in Claude Code and the Code tab. Claude reads it from this folder, so open chats may be
# running the connector: it cannot be overwritten, but it can be moved out of the way.
$old = Join-Path $market 'plugins\focus\connector'
if (Test-Path $old) {
    Get-ChildItem $old -Filter '*.old' | Remove-Item -Force -ErrorAction SilentlyContinue
    Get-ChildItem $old -Filter '*.exe' | Rename-Item -NewName { $_.Name + '.' + (Get-Date -Format 'yyyyMMddHHmmss') + '.old' }
}
New-Item -ItemType Directory -Force $market | Out-Null
Get-ChildItem (Join-Path $PSScriptRoot 'plugin') -Force | Copy-Item -Destination $market -Recurse -Force
if ($claude) {
    $ErrorActionPreference = 'Continue'
    & $claude plugin marketplace add $market
    & $claude plugin install focus@focus-planner
    & $claude plugin update focus@focus-planner
}
else { 'Claude Code was not found, so the plugin is not installed.' }
