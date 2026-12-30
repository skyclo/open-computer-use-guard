# Installs like a new user, from an extracted zip of the last commit, into a temporary folder. Then updates it. Links no clients.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot; $temp = Join-Path $env:TEMP "ocu-guard-test-$([guid]::NewGuid())"; $before = $env:LOCALAPPDATA
New-Item -ItemType Directory $temp | Out-Null
try {
    git -C $root archive --format=zip "--output=$temp\guard.zip" HEAD
    if ($LASTEXITCODE) { throw 'git archive failed' }
    Expand-Archive "$temp\guard.zip" "$temp\extracted"
    $env:LOCALAPPDATA = $temp; $target = "$temp\Programs\OpenComputerUseGuard"
    powershell -NoProfile -ExecutionPolicy Bypass -File "$temp\extracted\install.ps1" -Link none
    if ($LASTEXITCODE) { throw 'install failed' }
    if (-not (Test-Path "$target\overlay\OpenComputerUseOverlay.exe")) { throw 'the overlay is missing' }
    Set-Content "$target\config.json" '{ "blocked": ["mine.exe"], "approvalTimeoutSeconds": 50 }'
    Set-Content "$target\guard.ts" 'old version'
    powershell -NoProfile -ExecutionPolicy Bypass -File "$temp\extracted\install.ps1" -Link none
    if ($LASTEXITCODE) { throw 'update failed' }
    if ((Get-Content "$target\config.json" -Raw) -notmatch 'mine\.exe') { throw 'the update replaced config.json' }
    if (Test-Path "$target\guard.ts\guard.ts") { throw 'the update copied files to the wrong place' }
    Write-Host 'PASS install, update, block list kept'
} finally {
    $env:LOCALAPPDATA = $before; Start-Sleep 3 # the checked guard is still closing
    Remove-Item $temp -Recurse -Force -ErrorAction SilentlyContinue
}
