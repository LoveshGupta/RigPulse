$ErrorActionPreference = "Stop"
$ws = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$depsDir = "$ws\deps"
New-Item -ItemType Directory -Force -Path "$depsDir\lhm", "$depsDir\webview2" | Out-Null

$lhmUrl = "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor/releases/download/v0.9.6/LibreHardwareMonitor.zip"
$lhmHash = "086D9F1B5A99E643EDC2CFAAAC16051685B551E4C5AC0B32A57C58C0E529C001"
$lhmZip = "$depsDir\LibreHardwareMonitor.zip"

$wvUrl = "https://www.nuget.org/api/v2/package/Microsoft.Web.WebView2/1.0.4370.26"
$wvHash = "1C0DACAC84B70109B3FD42F90C53A0BA942ABC3A87590D7A4E0CCD86E4A06CF4"
$wvZip = "$depsDir\webview2.nupkg.zip"

function Ensure-VerifiedDownload($url, $dest, $expectedSha256, $label) {
    if (!(Test-Path $dest) -or ((Get-FileHash $dest -Algorithm SHA256).Hash -ne $expectedSha256)) {
        Write-Host "Downloading $label..."
        Invoke-WebRequest -Uri $url -OutFile $dest -UseBasicParsing
        $actual = (Get-FileHash $dest -Algorithm SHA256).Hash
        if ($actual -ne $expectedSha256) {
            Remove-Item $dest -Force -ErrorAction SilentlyContinue
            throw "SHA-256 mismatch for $label. Expected $expectedSha256, got $actual"
        }
    } else {
        Write-Host "$label already verified."
    }
}

Ensure-VerifiedDownload $lhmUrl $lhmZip $lhmHash "LibreHardwareMonitor v0.9.6"
Ensure-VerifiedDownload $wvUrl $wvZip $wvHash "Microsoft.Web.WebView2 1.0.4370.26"

Write-Host "Extracting dependencies..."
Expand-Archive -Path $lhmZip -DestinationPath "$depsDir\lhm" -Force
Expand-Archive -Path $wvZip -DestinationPath "$depsDir\webview2" -Force
Write-Host "Dependencies ready."
