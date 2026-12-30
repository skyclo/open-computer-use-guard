# Builds and runs the outline test. Its windows stay outside the visible screen.
$exe = Join-Path $env:TEMP 'OpenComputerUseGuardFrameTest.exe'; $root = Split-Path $PSScriptRoot
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /main:FrameTest "/out:$exe" /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "$root\overlay\Overlay.cs" "$PSScriptRoot\FrameTest.cs"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
& $exe; exit $LASTEXITCODE
