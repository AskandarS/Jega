param([switch]$NoInstaller, [switch]$Require2027, [string]$Dist = (Join-Path (Split-Path $PSScriptRoot -Parent) 'dist'))
# Jega's release packaging: a Release build staged as the Autodesk bundle, checked, and packed two ways: the installer
# (tools\Jega.iss, Inno Setup 6) and a zip of the bundle for whoever installs by hand (unzip into
# %APPDATA%\Autodesk\ApplicationPlugins\). Output in $Dist (the repository's dist\, git-ignored):
#
#   powershell -ExecutionPolicy Bypass -File tools\Pack.ps1                 build, stage, zip, installer
#   powershell -ExecutionPolicy Bypass -File tools\Pack.ps1 -NoInstaller    build, stage, zip only
#   powershell -ExecutionPolicy Bypass -File tools\Pack.ps1 -Require2027    stop unless Revit 2027's build is in it
#
# Needs the .NET 8 SDK and Revit 2025's API (or the environment variable RevitDir, see Jega.Revit.csproj); the
# installer needs Inno Setup 6 (winget install JRSoftware.InnoSetup). The version comes from Directory.Build.props,
# the one place it is set.
# Revit 2027's part (Contents\2027\, .NET 10) is built and packed only where the .NET 10 SDK and Revit 2027 are
# (winget install Microsoft.DotNet.SDK.10); without them the bundle is for Revit 2025 and 2026, and Pack says so.
# The staging uses the build's own deploy target with the bundle folder pointed here, so the bundle is laid out exactly
# as -p:DeployToRevit=true lays it out in Revit; that target also removes an old-style deploy from this PC's
# %APPDATA%\Autodesk\Revit\Addins\2025, which is fine on a developer's PC.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent

# The version, e.g. 1.0.0 or 1.0.1-beta.1, and its four-number form for the installer's file version, e.g. 1.0.0.0.
$props = [xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)
$version = ($props.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version.Trim()
if (-not $version) { throw 'No <Version> in Directory.Build.props.' }
$numVersion = (($version -replace '-.*$', '').Split('.') + @('0', '0', '0', '0'))[0..3] -join '.'

$stage = Join-Path $Dist 'stage'
$bundle = Join-Path $stage 'Jega.bundle'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null

Write-Host "Jega ${version}: building Release and staging the bundle in $bundle"
dotnet build (Join-Path $root 'src\Jega.Revit') -c Release -nologo -v q -p:DeployToRevit=true "-p:BundleDir=$bundle"
if ($LASTEXITCODE -ne 0) { throw "The build failed ($LASTEXITCODE)." }

# What the bundle must hold, and must not.
$must = @('PackageContents.xml', 'LICENSE', 'NOTICE', 'DATA.md', 'Contents\Jega.dll', 'Contents\Jega.Core.dll', 'Contents\Jega.deps.json',
  'Contents\Jega.runtimeconfig.json', 'Contents\da\Jega.resources.dll', 'Contents\da\Jega.Core.resources.dll',
  'Contents\2025\Jega.addin', 'Contents\2026\Jega.addin')
# The build names R2027 in PackageContents.xml only when it made Revit 2027's part; then that part must be whole.
$packageXml = Join-Path $bundle 'PackageContents.xml'
$with2027 = (Test-Path $packageXml) -and (Get-Content $packageXml -Raw).Contains('SeriesMin="R2027"')
if ($with2027) {
  $must += @('Contents\2027\Jega.addin', 'Contents\2027\Jega.dll', 'Contents\2027\Jega.Core.dll', 'Contents\2027\Jega.deps.json',
    'Contents\2027\Jega.runtimeconfig.json', 'Contents\2027\da\Jega.resources.dll', 'Contents\2027\da\Jega.Core.resources.dll')
} elseif ($Require2027) {
  throw 'No Revit 2027 build: it needs the .NET 10 SDK and Revit 2027 (or the environment variable RevitDir2027) on this PC.'
} elseif (Test-Path (Join-Path $bundle 'Contents\2027')) {
  throw 'Contents\2027 is in the bundle, but PackageContents.xml does not name Revit 2027.'
}
foreach ($m in $must) {
  if (-not (Test-Path (Join-Path $bundle $m))) { throw "Missing from the bundle: $m" }
}
# Each build targets its own .NET: 8 for Revit 2025/2026 (2025.5 and 2026.5 run it on 10), 10 for 2027.
$runtimes = @{ 'Contents\Jega.runtimeconfig.json' = 'net8.0' }
if ($with2027) { $runtimes['Contents\2027\Jega.runtimeconfig.json'] = 'net10.0' }
foreach ($r in $runtimes.Keys) {
  $tfm = (Get-Content (Join-Path $bundle $r) -Raw | ConvertFrom-Json).runtimeOptions.tfm
  if ($tfm -ne $runtimes[$r]) { throw "$r targets $tfm, not $($runtimes[$r])." }
}
$pdbs = Get-ChildItem $bundle -Recurse -Filter *.pdb
if ($pdbs) { throw "PDBs in the bundle: $($pdbs.Name -join ', ')" }
# A file Revit held while a deploy ran is renamed with the PC's name (Jega-<PC>.dll, Jega.Core-<PC>.dll,
# Jega.deps-<PC>.json …); none of those may ship. No file of the bundle's own has a hyphen in its name.
$stray = Get-ChildItem $bundle -Recurse -File | Where-Object { $_.Name -match '-' }
if ($stray) { throw "Stray files in the bundle (an old deploy's?): $($stray.Name -join ', ')" }

# No builder's folder in anything shipped (Release builds map the source to /_/; this checks it held). The profile
# folder, not the bare user name: a short name like "sa" is in ordinary words ("necessary" in the GPL).
$profileDir = $env:USERPROFILE
$needles = @($profileDir, $profileDir.Replace('\', '/'), "\$env:USERNAME\", "/$env:USERNAME/", 'OneDrive')
foreach ($f in Get-ChildItem $bundle -Recurse -File) {
  $bytes = [IO.File]::ReadAllBytes($f.FullName)
  $ascii = [Text.Encoding]::ASCII.GetString($bytes)
  $utf16 = [Text.Encoding]::Unicode.GetString($bytes)
  $hit = $needles | Where-Object { $ascii.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -ge 0 -or
    $utf16.IndexOf($_, [StringComparison]::OrdinalIgnoreCase) -ge 0 }
  if ($hit) {
    throw "The user's name or folder is in $($f.FullName). Build as Release, and check PathMap in Directory.Build.props."
  }
}
$revits = if ($with2027) { 'Revit 2025, 2026 and 2027' } else { 'Revit 2025 and 2026 (no .NET 10 SDK or Revit 2027 here)' }
Write-Host "Bundle checked: $((Get-ChildItem $bundle -Recurse -File).Count) files, no PDBs, no user folder; for $revits."

# The installer's "All users": Revit 2027 reads all users' bundles only from Program Files, 2025 and 2026 from
# %ProgramData%, so two bundles, each naming only its own versions, or a Revit that reads both places loads Jega twice.
function Write-PackageFor([string]$path, [string[]]$series, [string]$productCode, [string]$upgradeCode) {
  $xml = New-Object Xml.XmlDocument
  $xml.PreserveWhitespace = $true
  $xml.Load($packageXml)
  # Its own codes: Autodesk's loader keeps one package per UpgradeCode, so a Revit that sees both bundles could pick
  # the one without its version.
  if ($productCode) { $xml.ApplicationPackage.ProductCode = $productCode; $xml.ApplicationPackage.UpgradeCodes = $upgradeCode }
  foreach ($c in @($xml.SelectNodes('/ApplicationPackage/Components'))) {
    if ($series -notcontains $c.RuntimeRequirements.SeriesMin) { [void]$xml.ApplicationPackage.RemoveChild($c) }
  }
  $left = $xml.SelectNodes('/ApplicationPackage/Components/RuntimeRequirements') | ForEach-Object { $_.SeriesMin }
  if ((@($left) -join ',') -ne ($series -join ',')) { throw "PackageContents.xml for $series names $left." }
  $xml.Save($path)
}
$allUsers = Join-Path $stage 'All users'
$common = Join-Path $allUsers 'Jega.bundle'
New-Item -ItemType Directory -Force $allUsers | Out-Null
Copy-Item $bundle $common -Recurse
if ($with2027) { Remove-Item (Join-Path $common 'Contents\2027') -Recurse -Force }
Write-PackageFor (Join-Path $common 'PackageContents.xml') @('R2025', 'R2026')
if ($with2027) {
  $own2027 = Join-Path $allUsers 'Jega 2027.bundle'
  New-Item -ItemType Directory -Force (Join-Path $own2027 'Contents') | Out-Null
  Copy-Item (Join-Path $bundle 'Contents\2027') (Join-Path $own2027 'Contents\2027') -Recurse
  foreach ($f in @('LICENSE', 'NOTICE', 'DATA.md')) { Copy-Item (Join-Path $bundle $f) $own2027 }
  Write-PackageFor (Join-Path $own2027 'PackageContents.xml') @('R2027') '{1236A593-6BB7-433E-B418-519A4A134902}' '{B1B80A69-AF6B-412A-ADE8-5978334F0330}'
}

# The zip: Jega.bundle\ as its root, so it unzips straight into ApplicationPlugins.
New-Item -ItemType Directory -Force $Dist | Out-Null
$zip = Join-Path $Dist "Jega-$version-bundle.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path $bundle -DestinationPath $zip
Write-Host "Zip: $zip ($([math]::Round((Get-Item $zip).Length / 1KB)) KB)"

if ($NoInstaller) { exit 0 }

# The installer. Inno Setup 6 installs per machine or per user; look in both places, then on the path.
$iscc = @(
  (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
  (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe')
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { $iscc = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source }
if (-not $iscc) {
  Write-Host 'Inno Setup 6 not found: no installer made. Install it with  winget install JRSoftware.InnoSetup  and run again, or use -NoInstaller.'
  exit 2
}
& $iscc /Q "/DVersion=$version" "/DNumVersion=$numVersion" "/DStage=$stage" "/O$Dist" (Join-Path $PSScriptRoot 'Jega.iss')
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed ($LASTEXITCODE)." }
$setup = Join-Path $Dist 'Jega-setup.exe'
Write-Host "Installer: $setup ($([math]::Round((Get-Item $setup).Length / 1KB)) KB)"
