# Installs Open Computer Use Guard on Windows. Safe to run again, for example after an update.
#   .\install.ps1                               install only
#   .\install.ps1 -Link codex,claude,opencode   install and link these clients
#   .\install.ps1 -Link all                     install and link every client that is found
param([string[]]$Link)
$ErrorActionPreference = 'Stop'
function Stop-Install($message) { Write-Host "Failed: $message" -ForegroundColor Red; exit 1 }

$clients = @($Link | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim().ToLower() } | Where-Object { $_ })
$unknown = @($clients | Where-Object { $_ -notin 'codex', 'claude', 'opencode', 'all' })
if ($unknown) { Stop-Install "unknown client: $($unknown -join ', '). Use codex, claude, opencode or all." }

# Node runs the TypeScript files directly, which needs one of these versions.
if (-not (Get-Command node -ErrorAction SilentlyContinue)) { Stop-Install 'Node.js was not found. Install version 24 or newer from https://nodejs.org.' }
$version = [version]((node --version) -replace '^v' -replace '-.*')
if ($version -lt [version]'22.18' -or ($version.Major -eq 23 -and $version.Minor -lt 6)) { Stop-Install "Node.js $version is too old. Install the current version 24 or newer." }

$tested = '1.1.7'
$package = Join-Path (npm root -g) 'open-computer-use\package.json'
if (-not (Test-Path $package)) {
    Write-Host "Installing open-computer-use $tested..."
    npm install --global "open-computer-use@$tested"
    if ($LASTEXITCODE) { Stop-Install 'npm could not install open-computer-use.' }
}
$installed = (Get-Content $package -Raw | ConvertFrom-Json).version
if ($installed -ne $tested) { Write-Host "Note: open-computer-use $installed is installed; the guard was tested with $tested." -ForegroundColor Yellow }

& "$PSScriptRoot\build.ps1"
if ($LASTEXITCODE) { Stop-Install 'the overlay did not build.' }
Write-Host 'Overlay built.'

if (-not $clients) {
    node "$PSScriptRoot\link.ts" --check
    if (-not $LASTEXITCODE) { Write-Host 'Installed. To link clients: node link.ts codex claude opencode' }
} elseif ($clients -contains 'all') { node "$PSScriptRoot\link.ts" }
else { node "$PSScriptRoot\link.ts" @clients }
exit $LASTEXITCODE
