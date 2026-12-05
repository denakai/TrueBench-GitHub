param(
    [string]$AssetBaseUrl,
    [string]$OfflineRoot = (Join-Path $PSScriptRoot 'windows-installer-0.9.0.11'),
    [string]$ReleaseRoot = (Join-Path $PSScriptRoot 'release-out-0.9.0.11'),
    [string]$Destination = (Join-Path $PSScriptRoot 'online-installer-0.9.0.11'),
    [string]$CompilerPath
)
$ErrorActionPreference='Stop'
if (!$AssetBaseUrl) {
    $repo = 'denakai/TrueBench-GitHub'

    $AssetBaseUrl = "https://github.com/$repo/releases/download/TrueBench-v0.9.0.11-TestingPreview"
}
$AssetBaseUrl=$AssetBaseUrl.TrimEnd('/')
# Restrict to simple public HTTPS URLs: no credentials, query strings, quotes or preprocessor expressions.
if ($AssetBaseUrl -notmatch '^https://[A-Za-z0-9.-]+(?::[0-9]+)?(?:/[A-Za-z0-9._~/-]+)?$') { throw 'Use a public HTTPS base URL without credentials or query parameters.' }
$approval=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Compliance\Release-Approval.json') -Raw | ConvertFrom-Json
if ($approval.Version -ne '0.9.0.11' -or $approval.Approved -ne $true -or $approval.AcquisitionAndEligibilityConfirmed -ne $true -or $approval.AssetInventoryConfirmed -ne $true -or $approval.RuntimeNoticesConfirmed -ne $true -or $approval.EulaApproved -ne $true) { throw 'Distribution approval is missing or incomplete.' }
foreach ($name in @('GraphicsManifest','LegalManifest')) {
    if ((Get-FileHash -LiteralPath (Join-Path $PSScriptRoot "Compliance\$name.json")).Hash -ne $approval.($name+'SHA256')) { throw "Approved $name changed." }
}
$currentEula=Join-Path $PSScriptRoot 'Legal\EULA.txt'
if ((Get-FileHash -LiteralPath $currentEula).Hash -ne $approval.EulaSHA256) { throw 'Current EULA requires fresh distribution review.' }
$eula=Join-Path $ReleaseRoot 'TrueBench\Legal\EULA.txt'
if ((Get-FileHash -LiteralPath $eula).Hash -ne $approval.EulaSHA256) { throw 'Staged EULA is not the approved EULA.' }
$release=Get-Content -LiteralPath (Join-Path $ReleaseRoot 'assets\ReleaseManifest.json') -Raw | ConvertFrom-Json
if ($release.Version -ne '0.9.0.11' -or $release.EulaSHA256 -ne $approval.EulaSHA256) { throw 'Release approval mismatch.' }
if (!$CompilerPath) {
    $candidates = foreach ($base in @(${env:ProgramFiles(x86)},$env:ProgramFiles,(Join-Path $env:LOCALAPPDATA 'Programs'))) {
        if ($base) { foreach ($n in @('Inno Setup 6','Inno Setup 7')) { Join-Path $base "$n\ISCC.exe" } }
    }
    $CompilerPath=$candidates | Where-Object {Test-Path -LiteralPath $_ -PathType Leaf} | Select-Object -First 1
}
if (!$CompilerPath -or !(Test-Path -LiteralPath $CompilerPath -PathType Leaf)) { throw 'Install Inno Setup 6.5 or later or supply -CompilerPath.' }
$offline=[IO.Path]::GetFullPath($OfflineRoot)
$out=[IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $out) { throw 'Choose a new output directory.' }
$exe='TrueBench-0.9.0.11-Setup.exe'
$hashList=Join-Path $offline 'SHA256SUMS.txt'
if (!(Test-Path -LiteralPath $hashList)) { throw 'Build the existing offline installer first (Build-WindowsInstaller.ps1).' }
$buildRecord = Join-Path $offline 'OfflineBuild.json'
if (!(Test-Path -LiteralPath $buildRecord -PathType Leaf)) { throw 'Build a fresh offline installer to record its release manifest and payload inventory.' }
$build = Get-Content -LiteralPath $buildRecord -Raw | ConvertFrom-Json
if ($build.Version -ne $release.Version -or
    $build.ReleaseManifestSHA256 -ne (Get-FileHash -LiteralPath (Join-Path $ReleaseRoot 'assets\ReleaseManifest.json')).Hash -or
    $build.PayloadInventorySHA256 -ne (Get-FileHash -LiteralPath $hashList).Hash) {
    throw 'Offline setup and its hash inventory must come from the selected release build.'
}
$files=@{}; $bytes=[long]0
foreach ($line in Get-Content -LiteralPath $hashList) {
    if (!$line.Trim()) { continue }
    if ($line -notmatch '^([0-9A-Fa-f]{64}) \*(TrueBench-0\.9\.0\.11-Setup(?:\.exe|-[0-9]+[a-z]?\.bin))$') { throw "Unexpected offline manifest entry: $line" }
    $hash=$Matches[1].ToLowerInvariant(); $name=$Matches[2]
    if ($files.ContainsKey($name)) { throw "Duplicate manifest entry: $name" }
    $path=Join-Path $offline $name
    $item=Get-Item -LiteralPath $path
    if ($item.Length -ge 2GB) { throw "File exceeds GitHub asset limit: $name" }
    Write-Host "Verifying $name"
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $hash) { throw "Payload changed: $name" }
    $files[$name]=$hash; $bytes += $item.Length
}
if (!$files.ContainsKey($exe) -or !($files.Keys | Where-Object {$_ -like '*.bin'})) { throw 'Offline setup executable or BIN slices missing.' }
$actual=@(Get-ChildItem -LiteralPath $offline -File | Where-Object {$_.Extension -in '.exe','.bin'})
if ($actual.Count -ne $files.Count -or @($actual | Where-Object {!$files.ContainsKey($_.Name)}).Count) { throw 'Offline payload inventory differs from SHA256SUMS.' }
New-Item -ItemType Directory -Path $out | Out-Null
$temp=Join-Path ([IO.Path]::GetTempPath()) ('TrueBenchOnline-'+[guid]::NewGuid())
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    $include=Join-Path $temp 'Downloads.iss'
    $lines=foreach ($name in ($files.Keys | Sort-Object)) { "  DownloadPage.Add('$AssetBaseUrl/$name', '$name', '$($files[$name])');" }
    $lines | Set-Content -LiteralPath $include -Encoding ASCII
    & $CompilerPath "/DOnlineOutput=$out" "/DApprovedEula=$eula" "/DDownloadInclude=$include" (Join-Path $PSScriptRoot 'OnlineInstaller\TrueBench-Online.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed. Choose a new destination on retry.' }
    $setup=Join-Path $out 'TrueBench-Setup.exe'
    if (!(Test-Path -LiteralPath $setup -PathType Leaf)) { throw 'Online setup was not produced.' }
    $upload=@(Get-Item -LiteralPath $setup)+$actual
    $upload | ForEach-Object { [pscustomobject]@{Name=$_.Name; Path=$_.FullName; Bytes=$_.Length; SHA256=(Get-FileHash -LiteralPath $_.FullName).Hash} } | Export-Csv -LiteralPath (Join-Path $out 'UploadInventory.csv') -NoTypeInformation
    Write-Host "Online installer: $setup"
    Write-Host ('Payload download size: {0:N2} GiB' -f ($bytes/1GB))
    Write-Host "Asset base URL: $AssetBaseUrl"
    Write-Host 'Upload the setup EXE and all original offline EXE/BIN payload files listed in UploadInventory.csv to that release after licensing review. Do not upload the inventory itself (it contains local paths).'
    Write-Host 'No files were uploaded. Test from a clean Windows account after the assets are available.'
} finally { Remove-Item -LiteralPath $temp -Recurse -Force }
