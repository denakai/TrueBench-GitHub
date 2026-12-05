param(
    [string]$ReleaseRoot = (Join-Path $PSScriptRoot 'release-out-0.9.0.11'),
    [string]$Destination = (Join-Path $PSScriptRoot 'windows-installer-0.9.0.11'),
    [string]$CompilerPath
)
$ErrorActionPreference = 'Stop'
$version = '0.9.0.11'
$stage = [IO.Path]::GetFullPath((Join-Path $ReleaseRoot 'TrueBench')).TrimEnd('\')
$out = [IO.Path]::GetFullPath($Destination).TrimEnd('\')
if (Test-Path -LiteralPath $out) { throw 'Use a new installer output directory.' }
if ($out.StartsWith($stage + '\', [StringComparison]::OrdinalIgnoreCase) -or $out -eq $stage) { throw 'Output must be outside staged runtime.' }
if (!$CompilerPath) {
    $candidates = @()
    foreach ($base in @(${env:ProgramFiles(x86)}, $env:ProgramFiles, (Join-Path $env:LOCALAPPDATA 'Programs'))) {
        if ($base) { foreach ($n in @('Inno Setup 6','Inno Setup 7')) { $candidates += Join-Path $base "$n\ISCC.exe" } }
    }
    $CompilerPath = $candidates | Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
}
if (!$CompilerPath -or !(Test-Path -LiteralPath $CompilerPath -PathType Leaf)) { throw 'Install Inno Setup 6.5 or later from https://jrsoftware.org/isdl.php, or pass -CompilerPath to ISCC.exe.' }
$approval = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Compliance\Release-Approval.json') -Raw | ConvertFrom-Json
if ($approval.Version -ne $version -or $approval.Approved -ne $true -or $approval.AcquisitionAndEligibilityConfirmed -ne $true -or $approval.AssetInventoryConfirmed -ne $true -or $approval.RuntimeNoticesConfirmed -ne $true -or $approval.EulaApproved -ne $true) { throw 'Distribution approval is missing or incomplete.' }
$release = Get-Content -LiteralPath (Join-Path $ReleaseRoot 'assets\ReleaseManifest.json') -Raw | ConvertFrom-Json
$manifestPath = Join-Path $stage 'PortableManifest.json'
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
if ($release.Version -ne $version -or $manifest.Version -ne $version) { throw 'Incorrect release version.' }
$currentEula = Join-Path $PSScriptRoot 'Legal\EULA.txt'
if ((Get-FileHash -LiteralPath $currentEula).Hash -ne $approval.EulaSHA256) { throw 'Current EULA requires fresh distribution review.' }
$eula = Join-Path $stage 'Legal\EULA.txt'
if ((Get-FileHash -LiteralPath $eula).Hash -ne $approval.EulaSHA256 -or $release.EulaSHA256 -ne $approval.EulaSHA256) { throw 'Staged EULA does not match approved release.' }
foreach ($name in @('GraphicsManifest','LegalManifest')) {
    $p = Join-Path $PSScriptRoot "Compliance\$name.json"
    if ((Get-FileHash -LiteralPath $p).Hash -ne $approval.($name+'SHA256')) { throw "Approved $name changed." }
}
$graphics = @{}; foreach ($f in (Get-Content (Join-Path $PSScriptRoot 'Compliance\GraphicsManifest.json') -Raw | ConvertFrom-Json)) { $graphics[$f.Path] = $f.SHA256 }
$legal = @{}; foreach ($f in (Get-Content (Join-Path $PSScriptRoot 'Compliance\LegalManifest.json') -Raw | ConvertFrom-Json)) { if ($f.Path -ne 'EULA-DRAFT.txt') { $legal[$f.Path] = $f.SHA256 } }
$seen = @{}
Write-Host 'Verifying every staged runtime file against the portable manifest...'
foreach ($f in $manifest.Files) {
    $relative = [string]$f.Path
    $p = [IO.Path]::GetFullPath((Join-Path $stage $relative))
    if (!$p.StartsWith($stage+'\',[StringComparison]::OrdinalIgnoreCase) -or $seen.ContainsKey($relative)) { throw "Invalid manifest entry: $relative" }
    if ((Get-Item -LiteralPath $p).Length -ne $f.Bytes -or (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash -ne $f.SHA256) { throw "Staged file mismatch: $relative" }
    if ($relative.StartsWith('Graphics\',[StringComparison]::OrdinalIgnoreCase) -and $graphics[$relative.Substring(9)] -ne $f.SHA256) { throw "Unapproved graphics file: $relative" }
    if ($relative.StartsWith('Legal\',[StringComparison]::OrdinalIgnoreCase) -and $legal[$relative.Substring(6)] -ne $f.SHA256) { throw "Unapproved legal file: $relative" }
    $seen[$relative] = $true
}
foreach ($key in $legal.Keys) { if (!$seen.ContainsKey('Legal\'+$key)) { throw "Missing approved notice: $key" } }
foreach ($f in (Get-ChildItem -LiteralPath $stage -Recurse -Force)) {
    if ($f.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected reparse point: $($f.FullName)" }
    $relative = $f.FullName.Substring($stage.Length+1)
    if (!$f.PSIsContainer -and $relative -ne 'PortableManifest.json' -and !$seen.ContainsKey($relative)) { throw "Unexpected staged file: $relative" }
}
foreach ($req in @('TrueBench.exe','Graphics\DX11\TrueBench-DX11.exe','Graphics\Vulkan\TrueBench-Vulkan.pck','Graphics\Vulkan\TrueBench-Vulkan.exe','Workstation\TrueBench-Probe.exe','Workstation\TrueBench-Workstation.exe','Legal\EULA.txt')) { if (!$seen.ContainsKey($req)) { throw "Missing runtime file: $req" } }
New-Item -ItemType Directory -Path $out | Out-Null
Write-Host 'Compiling graphical Windows installer...'
& $CompilerPath "/DRuntimeDir=$stage" "/DInstallerOutput=$out" (Join-Path $PSScriptRoot 'Installer\TrueBench.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed. Use a new output directory on retry.' }
$files = @(Get-ChildItem -LiteralPath $out -File)
if (!($files | Where-Object Name -eq "TrueBench-$version-Setup.exe") -or !($files | Where-Object Extension -eq '.bin')) { throw 'Expected setup executable and data slices were not produced.' }
foreach ($f in $files) { if ($f.Length -ge 2GB) { throw "GitHub asset too large: $($f.Name)" } }
$hashes = foreach ($f in ($files | Sort-Object Name)) { '{0} *{1}' -f (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash, $f.Name }
$hashes | Set-Content -LiteralPath (Join-Path $out 'SHA256SUMS.txt') -Encoding ASCII
[pscustomobject]@{
    Version = $version
    ReleaseManifestSHA256 = (Get-FileHash -LiteralPath (Join-Path $ReleaseRoot 'assets\ReleaseManifest.json')).Hash
    PayloadInventorySHA256 = (Get-FileHash -LiteralPath (Join-Path $out 'SHA256SUMS.txt')).Hash
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'OfflineBuild.json') -Encoding UTF8
Write-Host "Installer output: $out"
Write-Host 'Keep setup EXE and all BIN slices together. Test installation and uninstall before upload. No files uploaded.'
