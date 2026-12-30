# Builds the overlay with the C# compiler included in Windows. Running overlays are replaced only if the build
# succeeds; each open session starts the new one on its next action.
$out = "$PSScriptRoot\overlay\OpenComputerUseOverlay.exe"; $new = "$PSScriptRoot\overlay\new.exe"
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /optimize+ /warn:4 "/out:$new" `
    /r:System.Web.Extensions.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll "$PSScriptRoot\overlay\Overlay.cs"
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Get-Process OpenComputerUseOverlay -ErrorAction SilentlyContinue | Where-Object Path -eq $out | ForEach-Object { $_.Kill(); [void]$_.WaitForExit(3000) }
Move-Item $new $out -Force -ErrorAction Stop
