# Installs or updates Open Computer Use Guard on Windows. Safe to run again. install.cmd runs this with a double-click.
#   powershell -ExecutionPolicy Bypass -File install.ps1 [-Link codex,claude,opencode | all | none]
# A release is copied to %LOCALAPPDATA%\Programs\OpenComputerUseGuard; a Git clone is used where it is.
param([string[]]$Link = 'all')
$ErrorActionPreference = 'Stop'
function Stop-Install($message) { Write-Host "Failed: $message" -ForegroundColor Red; exit 1 }

$clients = @($Link | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim().ToLower() } | Where-Object { $_ })
$unknown = @($clients | Where-Object { $_ -notin 'codex', 'claude', 'opencode', 'all', 'none' })
if ($unknown) { Stop-Install "unknown client: $($unknown -join ', '). Use codex, claude, opencode, all or none." }

# Node runs the TypeScript files directly, which needs one of these versions.
$getNode = 'Install it with "winget install OpenJS.NodeJS.LTS" or from https://nodejs.org, then run this again.'
if (-not (Get-Command node -ErrorAction SilentlyContinue)) { Stop-Install "Node.js was not found. $getNode" }
$version = [version]((node --version) -replace '^v' -replace '-.*')
if ($version -lt [version]'22.18' -or ($version.Major -eq 23 -and $version.Minor -lt 6)) { Stop-Install "Node.js $version is too old. $getNode" }

$tested = '1.1.7'
$package = Join-Path (npm.cmd root -g) 'open-computer-use\package.json'
if (-not (Test-Path $package)) {
    Write-Host "Installing open-computer-use $tested..."
    npm.cmd install --global "open-computer-use@$tested"
    if ($LASTEXITCODE) { Stop-Install 'npm could not install open-computer-use.' }
}
$installed = (Get-Content $package -Raw | ConvertFrom-Json).version
if ($installed -ne $tested) { Write-Host "Note: open-computer-use $installed is installed; the guard was tested with $tested." -ForegroundColor Yellow }

$folder = $PSScriptRoot
if (-not (Test-Path "$folder\.git")) {
    $folder = "$env:LOCALAPPDATA\Programs\OpenComputerUseGuard"
    if ($folder -ne $PSScriptRoot) {
        New-Item -ItemType Directory $folder -Force | Out-Null
        # An update keeps the person's own block list.
        Get-ChildItem $PSScriptRoot | Where-Object { $_.Name -ne 'config.json' -or -not (Test-Path "$folder\config.json") } | Copy-Item -Destination $folder -Recurse -Force
        Write-Host "Copied to $folder"
    }
}

& "$folder\build.ps1"
if ($LASTEXITCODE) { Stop-Install 'the overlay did not build.' }
Write-Host 'Overlay built.'

if (-not $clients -or $clients -contains 'none') { node "$folder\link.ts" --check }
elseif ($clients -contains 'all') { node "$folder\link.ts" }
else { node "$folder\link.ts" @clients }
if ($LASTEXITCODE) { Stop-Install 'see the message above.' }
Write-Host "Done. For T3 Code or another MCP client, add this command: node `"$folder\main.ts`"" -ForegroundColor Green
