$ErrorActionPreference = "Stop"
$forceAssets = $args -contains "--force-assets"
$ws = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$pat = [Environment]::GetEnvironmentVariable("GITHUB_PAT", "User")
if ([string]::IsNullOrWhiteSpace($pat)) { $pat = [Environment]::GetEnvironmentVariable("GITHUB_PAT", "Machine") }
if ([string]::IsNullOrWhiteSpace($pat)) { $pat = $env:GITHUB_PAT }
if ([string]::IsNullOrWhiteSpace($pat)) { throw "GITHUB_PAT environment variable not found." }

$headers = @{
    Authorization = "Bearer $pat"
    Accept = "application/vnd.github+json"
    "User-Agent" = "RigPulse-Publisher"
    "X-GitHub-Api-Version" = "2022-11-28"
}

$user = Invoke-RestMethod -Uri "https://api.github.com/user" -Headers $headers
$owner = $user.login
$repo = "RigPulse"
Write-Host "Authenticated as $owner"

$repoObj = $null
try { $repoObj = Invoke-RestMethod -Uri "https://api.github.com/repos/$owner/$repo" -Headers $headers } catch {}

if ($null -eq $repoObj) {
    Write-Host "Creating repository $owner/$repo..."
    $repoBody = @{
        name = $repo
        description = "Real-time Windows hardware telemetry dashboard bundled with LibreHardwareMonitor, automatic Remote Web Server setup, customizable sensors, and fullscreen mode."
        homepage = "https://github.com/$owner/$repo"
        private = $false
        auto_init = $true
    } | ConvertTo-Json
    $repoObj = Invoke-RestMethod -Method Post -Uri "https://api.github.com/user/repos" -Headers $headers -Body $repoBody -ContentType "application/json"
    Start-Sleep -Seconds 1
} else {
    Write-Host "Using existing repository: $($repoObj.html_url)"
}

$branch = if ($repoObj.default_branch) { $repoObj.default_branch } else { "main" }

# Set repo topics (best effort)
try {
    $topicsBody = @{ names = @("windows", "hardware-monitor", "librehardwaremonitor", "dashboard", "telemetry", "webview2", "csharp", "system-monitor") } | ConvertTo-Json
    $null = Invoke-RestMethod -Method Put -Uri "https://api.github.com/repos/$owner/$repo/topics" -Headers $headers -Body $topicsBody -ContentType "application/json"
} catch {}

# Ensure repo has at least one commit so Git Data API works
$parentSha = $null
try {
    $ref = Invoke-RestMethod -Uri "https://api.github.com/repos/$owner/$repo/git/ref/heads/$branch" -Headers $headers
    $parentSha = $ref.object.sha
} catch {
    Write-Host "Repository is empty; seeding initial commit via Contents API..."
    $initBytes = [System.IO.File]::ReadAllBytes("$ws\README.md")
    $initBody = @{
        message = "Initialize repository"
        content = [System.Convert]::ToBase64String($initBytes)
        branch = $branch
    } | ConvertTo-Json
    $null = Invoke-RestMethod -Method Put -Uri "https://api.github.com/repos/$owner/$repo/contents/README.md" -Headers $headers -Body $initBody -ContentType "application/json"
    Start-Sleep -Seconds 1
    $ref = Invoke-RestMethod -Uri "https://api.github.com/repos/$owner/$repo/git/ref/heads/$branch" -Headers $headers
    $parentSha = $ref.object.sha
}

$relFiles = @(
    ".github/workflows/release.yml",
    ".gitignore",
    "LICENSE",
    "README.md",
    "THIRD-PARTY-NOTICES.md",
    "assets/app.ico",
    "assets/dashboard.html",
    "build.ps1",
    "docs/screenshots/custom-sensors.png",
    "docs/screenshots/dashboard-dark.png",
    "docs/screenshots/dashboard-light.png",
    "docs/screenshots/installer.png",
    "docs/screenshots/rigpulse-logo.png",
    "docs/screenshots/sensors-drawer.png",
    "scripts/fetch-deps.ps1",
    "scripts/publish-github.ps1",
    "src/Common/AssemblyInfo.cs",
    "src/Common/LhmConfigHelper.cs",
    "src/DashboardApp/AppSettings.cs",
    "src/DashboardApp/LocalStaticServer.cs",
    "src/DashboardApp/MainForm.cs",
    "src/DashboardApp/Program.cs",
    "src/DashboardApp/ServerConfigForm.cs",
    "src/DashboardApp/app.manifest",
    "src/Installer/InstallerEngine.cs",
    "src/Installer/InstallerForm.cs",
    "src/Installer/ModernControls.cs",
    "src/Installer/Program.cs",
    "src/Installer/Uninstall.cs",
    "src/Installer/admin.manifest",
    "tools/GenIcon.cs"
)

$treeItems = @()
foreach ($rf in $relFiles) {
    $full = Join-Path $ws ($rf.Replace('/', '\'))
    if (!(Test-Path $full)) { throw "Missing file: $full" }
    $bytes = [System.IO.File]::ReadAllBytes($full)
    $blobBody = @{ content = [System.Convert]::ToBase64String($bytes); encoding = "base64" } | ConvertTo-Json -Compress
    $blob = Invoke-RestMethod -Method Post -Uri "https://api.github.com/repos/$owner/$repo/git/blobs" -Headers $headers -Body $blobBody -ContentType "application/json"
    $treeItems += @{ path = $rf; mode = "100644"; type = "blob"; sha = $blob.sha }
}
Write-Host "Uploaded $($treeItems.Count) file blobs."

$treeBody = @{ tree = $treeItems } | ConvertTo-Json -Depth 5
$tree = Invoke-RestMethod -Method Post -Uri "https://api.github.com/repos/$owner/$repo/git/trees" -Headers $headers -Body $treeBody -ContentType "application/json; charset=utf-8"

$noreplyEmail = "$($user.id)+$owner@users.noreply.github.com"
$authorName = if (-not [string]::IsNullOrWhiteSpace($user.name)) { $user.name } else { $owner }
$commitIdentity = @{ name = $authorName; email = $noreplyEmail }

$commitBody = @{
    message = "Add Start on Windows Sign-in tray menu toggle"
    tree = $tree.sha
    parents = @($parentSha)
    author = $commitIdentity
    committer = $commitIdentity
} | ConvertTo-Json -Depth 4
$commit = Invoke-RestMethod -Method Post -Uri "https://api.github.com/repos/$owner/$repo/git/commits" -Headers $headers -Body $commitBody -ContentType "application/json; charset=utf-8"

$refBody = @{ sha = $commit.sha; force = $true } | ConvertTo-Json
$null = Invoke-RestMethod -Method Patch -Uri "https://api.github.com/repos/$owner/$repo/git/refs/heads/$branch" -Headers $headers -Body $refBody -ContentType "application/json"
Write-Host "Pushed commit $($commit.sha) to $owner/$repo ($branch)."

$shaText = (Get-Content "$ws\dist\RigPulseSetup.exe.sha256" -Raw).Trim()
$relBody = @{
    tag_name = "v1.0.0"
    target_commitish = $branch
    name = "RigPulse v1.0.0"
    body = @"
### RigPulse v1.0.0

Initial public release of **RigPulse**, bundling **LibreHardwareMonitor v0.9.6** with a native Windows WebView2 hardware telemetry dashboard.

#### Highlights
- Modern self-extracting installer (``RigPulseSetup.exe``) that auto-detects your active LAN IPv4 address & free TCP port, configures & starts LibreHardwareMonitor's Remote Web Server, adds Windows Firewall + URL ACL rules, and closes automatically when done.
- Native desktop UI with dark/light themes, single-click tray show/hide, coordinated shutdown of LibreHardwareMonitor on close, and persistent customizable sensors drawer.
- Fullscreen mode (``Full`` / ``F11``) tailored for dedicated secondary or small sensor displays.

#### Verification (SHA-256)
``````
$shaText
``````
"@
    draft = $false
    prerelease = $false
} | ConvertTo-Json -Depth 4

$release = $null
try { $release = Invoke-RestMethod -Uri "https://api.github.com/repos/$owner/$repo/releases/tags/v1.0.0" -Headers $headers } catch {}
if ($null -eq $release) {
    $release = Invoke-RestMethod -Method Post -Uri "https://api.github.com/repos/$owner/$repo/releases" -Headers $headers -Body $relBody -ContentType "application/json; charset=utf-8"
    Write-Host "Created release: $($release.html_url)"
} else {
    Write-Host "Using existing release: $($release.html_url)"
}

$uploadBase = ($release.upload_url -split '\{')[0]
foreach ($assetPath in @("$ws\dist\RigPulseSetup.exe", "$ws\dist\RigPulseSetup.exe.sha256")) {
    $name = [System.IO.Path]::GetFileName($assetPath)
    $exists = $false
    foreach ($existingAsset in $release.assets) {
        if ($existingAsset.name -eq $name) {
            if ($forceAssets) {
                $null = Invoke-RestMethod -Method Delete -Uri "https://api.github.com/repos/$owner/$repo/releases/assets/$($existingAsset.id)" -Headers $headers
            } else {
                $exists = $true
                Write-Host "Release asset already present: $name (pass --force-assets to replace)"
            }
        }
    }
    if ($exists) { continue }
    $uploadUri = "${uploadBase}?name=$([Uri]::EscapeDataString($name))"
    $assetHeaders = @{
        Authorization = "Bearer $pat"
        Accept = "application/vnd.github+json"
        "User-Agent" = "RigPulse-Publisher"
        "Content-Type" = "application/octet-stream"
    }
    $up = Invoke-RestMethod -Method Post -Uri $uploadUri -Headers $assetHeaders -InFile $assetPath
    Write-Host "Uploaded asset: $($up.name) ($($up.size) bytes) -> $($up.browser_download_url)"
}
