$ErrorActionPreference = "Stop"
$ws = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (!(Test-Path $csc)) { throw "C# compiler not found at $csc" }

$wvCore = "$ws\deps\webview2\lib\net462\Microsoft.Web.WebView2.Core.dll"
$wvWinForms = "$ws\deps\webview2\lib\net462\Microsoft.Web.WebView2.WinForms.dll"
$wvLoader = "$ws\deps\webview2\runtimes\win-x64\native\WebView2Loader.dll"
$lhmDir = "$ws\deps\lhm"

if (!(Test-Path "$lhmDir\LibreHardwareMonitor.exe") -or !(Test-Path $wvCore)) {
    Write-Host "Dependencies missing. Running scripts\fetch-deps.ps1..."
    & powershell -NoProfile -ExecutionPolicy Bypass -File "$ws\scripts\fetch-deps.ps1"
    if ($LASTEXITCODE -ne 0) { throw "Failed to fetch dependencies" }
}

Write-Host "[1/5] Generating application icon..."
& $csc /nologo /out:"$ws\tools\GenIcon.exe" "$ws\tools\GenIcon.cs"
if ($LASTEXITCODE -ne 0) { throw "GenIcon compilation failed" }
& "$ws\tools\GenIcon.exe" "$ws\assets\app.ico" "$ws\docs\screenshots\rigpulse-logo.png"

Write-Host "[2/5] Compiling RigPulse.exe..."
$stageDir = "$ws\build\stage"
if (Test-Path $stageDir) { Remove-Item $stageDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path "$stageDir\Dashboard", "$stageDir\LibreHardwareMonitor", "$ws\dist" | Out-Null

& $csc /nologo /target:winexe /platform:x64 /optimize+ `
    /win32icon:"$ws\assets\app.ico" `
    /win32manifest:"$ws\src\DashboardApp\app.manifest" `
    /out:"$stageDir\RigPulse.exe" `
    /reference:"$wvCore" `
    /reference:"$wvWinForms" `
    /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll `
    /reference:System.Xml.dll `
    "$ws\src\Common\AssemblyInfo.cs" `
    "$ws\src\Common\LhmConfigHelper.cs" `
    "$ws\src\DashboardApp\LocalStaticServer.cs" `
    "$ws\src\DashboardApp\AppSettings.cs" `
    "$ws\src\DashboardApp\ServerConfigForm.cs" `
    "$ws\src\DashboardApp\MainForm.cs" `
    "$ws\src\DashboardApp\Program.cs"
if ($LASTEXITCODE -ne 0) { throw "RigPulse compilation failed" }

Copy-Item "$wvCore", "$wvWinForms", "$wvLoader" "$stageDir\" -Force
Copy-Item "$ws\assets\dashboard.html" "$stageDir\Dashboard\dashboard.html" -Force
Copy-Item "$lhmDir\*" "$stageDir\LibreHardwareMonitor\" -Recurse -Force

Write-Host "[3/5] Compiling Uninstall.exe..."
& $csc /nologo /target:winexe /platform:x64 /optimize+ `
    /win32icon:"$ws\assets\app.ico" `
    /win32manifest:"$ws\src\Installer\admin.manifest" `
    /out:"$stageDir\Uninstall.exe" `
    /reference:System.Windows.Forms.dll `
    "$ws\src\Common\AssemblyInfo.cs" `
    "$ws\src\Installer\Uninstall.cs"
if ($LASTEXITCODE -ne 0) { throw "Uninstall compilation failed" }

Write-Host "[4/5] Packaging payload.zip..."
$payloadZip = "$ws\build\payload.zip"
if (Test-Path $payloadZip) { Remove-Item $payloadZip -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory($stageDir, $payloadZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)

Write-Host "[5/5] Compiling self-extracting RigPulseSetup.exe..."
$setupExe = "$ws\dist\RigPulseSetup.exe"
& $csc /nologo /target:winexe /platform:x64 /optimize+ `
    /win32icon:"$ws\assets\app.ico" `
    /win32manifest:"$ws\src\Installer\admin.manifest" `
    /resource:"$payloadZip",payload.zip `
    /out:"$setupExe" `
    /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll `
    /reference:System.Xml.dll `
    /reference:System.IO.Compression.dll `
    /reference:System.IO.Compression.FileSystem.dll `
    "$ws\src\Common\AssemblyInfo.cs" `
    "$ws\src\Common\LhmConfigHelper.cs" `
    "$ws\src\Installer\InstallerEngine.cs" `
    "$ws\src\Installer\ModernControls.cs" `
    "$ws\src\Installer\InstallerForm.cs" `
    "$ws\src\Installer\Program.cs"
if ($LASTEXITCODE -ne 0) { throw "RigPulseSetup compilation failed" }

$hash = (Get-FileHash $setupExe -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  RigPulseSetup.exe" | Set-Content -Path "$setupExe.sha256" -Encoding ascii

Write-Host "`nBuild succeeded:"
Get-Item $setupExe, "$setupExe.sha256", "$stageDir\RigPulse.exe", "$stageDir\Uninstall.exe" |
    Select-Object Name, Length, FullName
