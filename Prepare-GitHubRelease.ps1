param([string]$Destination = (Join-Path $PSScriptRoot 'release-out'))
$ErrorActionPreference = 'Stop'
$approvalPath=Join-Path $PSScriptRoot 'Compliance\Release-Approval.json'
if (!(Test-Path -LiteralPath $approvalPath)) { throw 'Distribution hold: reviewed Release-Approval.json is missing. See RELEASE-PREPARATION.md.' }
$a=Get-Content -LiteralPath $approvalPath -Raw | ConvertFrom-Json
if ($a.Version -ne '0.9.0.11' -or $a.Approved -ne $true -or !$a.Publisher -or !$a.ReviewedUtc -or $a.AcquisitionAndEligibilityConfirmed -ne $true -or $a.AssetInventoryConfirmed -ne $true -or $a.RuntimeNoticesConfirmed -ne $true -or $a.EulaApproved -ne $true) { throw 'Distribution hold: review is incomplete.' }
$eula=Join-Path $PSScriptRoot 'Legal\EULA.txt'
if (!(Test-Path -LiteralPath $eula) -or (Get-Content -LiteralPath $eula -Raw) -match 'DRAFT|\[INSERT') { throw 'Approved final EULA is missing.' }
if ((Get-FileHash -LiteralPath $eula).Hash -ne $a.EulaSHA256) { throw 'EULA changed since approval.' }
& (Join-Path $PSScriptRoot 'Get-ComplianceManifest.ps1')
foreach($pair in @(@('GraphicsManifest.json',$a.GraphicsManifestSHA256),@('LegalManifest.json',$a.LegalManifestSHA256))) {
    if ((Get-FileHash -LiteralPath (Join-Path $PSScriptRoot ('Compliance\'+$pair[0]))).Hash -ne $pair[1]) { throw "Inventory changed since approval: $($pair[0])" }
}
$version = '0.9.0.11'
$root = $PSScriptRoot
$dest = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $dest) { throw 'Use a new output directory. Existing files will not be overwritten.' }
$stage = Join-Path $dest 'TrueBench'
$assets = Join-Path $dest 'assets'
New-Item -ItemType Directory -Path $stage,$assets | Out-Null
# Fresh application build, never copy the old publish root.
& dotnet publish (Join-Path $root 'src\TrueBench\TrueBench.csproj') -c Release -r win-x64 --self-contained true -p:TrueBenchStageApprovedLegal=true -o $stage
if ($LASTEXITCODE -ne 0) { throw 'Application publish failed.' }
& (Join-Path $root 'WorkstationNative\Build-Native.ps1')
$old = Join-Path $root 'publish'
$native = Join-Path $stage 'Workstation'
New-Item -ItemType Directory -Path $native | Out-Null
foreach ($name in @('TrueBench-Workstation.exe','TrueBench-Probe.exe')) { Copy-Item -LiteralPath (Join-Path $old "Workstation\$name") -Destination $native }
# Only the compiled engine export trees, not the editable projects.
foreach ($engine in @('Vulkan','DX11','DX12')) {
    $from = Join-Path $old "Graphics\$engine"
    $to = Join-Path $stage "Graphics\$engine"
    if (!(Test-Path -LiteralPath $from -PathType Container)) { throw "Missing engine export: $from" }
    & robocopy $from $to /E /XJ /R:1 /W:1 /XF '*.pdb' '*.obj' '*.ilk' '*.log' '*.dmp' '*.db' '*.db-wal' '*.db-shm' '*.sqlite' '*.sqlite3' 'appearance.txt' 'TrueBench-????????.json' 'Manifest_DebugFiles_Win64.txt' 'Manifest_NonUFSFiles_Win64.txt' 'Manifest_UFSFiles_Win64.txt' /XD '.git' '.vs' 'Saved' 'Previews' 'Logs' 'Crashes' 'Library' 'Source' 'Intermediate' '.godot' 'ProjectSettings' 'MarketplacePlugins' '*private*backup*' '*BackUpThisFolder_ButDontShipItWithYourGame*' 'GPUDumpViewer' /NFL /NDL /NJH /NJS /NP
    if ($LASTEXITCODE -ge 8) { throw "Copy failed: $from" }
}
$required = @('TrueBench.exe','TrueBench.dll','coreclr.dll','Workstation\TrueBench-Workstation.exe','Workstation\TrueBench-Probe.exe','Graphics\Vulkan\TrueBench-Vulkan.exe','Graphics\Vulkan\TrueBench-Vulkan.pck','Graphics\DX11\TrueBench-DX11.exe','Graphics\DX11\UnityPlayer.dll','Graphics\DX11\TrueBench-DX11_Data\globalgamemanagers')
foreach ($file in $required) { if (!(Test-Path -LiteralPath (Join-Path $stage $file) -PathType Leaf)) { throw "Missing $file" } }
if (!(Get-ChildItem (Join-Path $stage 'Graphics\DX12') -File -Filter 'ElectricDreams*.exe')) { throw 'Missing Unreal entry executable.' }
# Remove debug symbols from our fresh application publish, retaining runtime dependencies and notices.
Get-ChildItem $stage -Recurse -File -Filter '*.pdb' | Remove-Item -Force
$bad = @(Get-ChildItem $stage -Recurse -File | Where-Object { $_.Name -match '(?i)^(results\.db($|-)|appearance\.txt$|TrueBench-[0-9a-f]{8}\.json$)' -or $_.Extension -in '.sqlite','.sqlite3','.log','.dmp','.obj','.ilk' })
if ($bad.Count) { throw ('Unexpected user/build artifacts: '+($bad.FullName -join '; ')) }
$unexpected=@(Get-ChildItem $stage -Recurse -Force | Where-Object { $_.Name -match '(?i)(private.*backup|BackUpThisFolder_ButDontShipItWithYourGame|GPUDumpViewer|^Manifest_(DebugFiles|NonUFSFiles|UFSFiles)_Win64\.txt$|UnityEmojiBackup|LicenseEvidence|LicenseReview|^Godot.*\.exe$|^UnrealEditor.*\.exe$|^Unity\.exe$|^project\.godot$|\.uproject$|\.uasset$|\.unity$|\.tscn$)' })
if($unexpected.Count){throw ('Unexpected source/editor artifacts: '+($unexpected.FullName -join '; '))}
# verify copied graphics files against approved inventory (excluded files are allowed only by copy policy).
$approvedGraphics=Get-Content (Join-Path $root 'Compliance\GraphicsManifest.json') -Raw | ConvertFrom-Json
$lookup=@{}; foreach($f in $approvedGraphics){$lookup[$f.Path]=$f.SHA256}
foreach($f in Get-ChildItem (Join-Path $stage 'Graphics') -Recurse -File){
    $rel=$f.FullName.Substring((Join-Path $stage 'Graphics').Length+1)
    if(!$lookup.ContainsKey($rel) -or (Get-FileHash -LiteralPath $f.FullName).Hash -ne $lookup[$rel]){throw "Staged graphics mismatch: $rel"}
}
# Copy the exact approved legal inventory.
$approvedLegal=Get-Content (Join-Path $root 'Compliance\LegalManifest.json') -Raw | ConvertFrom-Json
$stagedLegal=Join-Path $stage 'Legal'
foreach ($f in $approvedLegal) {
    $path = [IO.Path]::GetFullPath((Join-Path $stagedLegal $f.Path))
    if (!$path.StartsWith($stagedLegal+'\',[StringComparison]::OrdinalIgnoreCase)) { throw "Invalid legal entry: $($f.Path)" }
    $source = Join-Path $root ('Legal\'+$f.Path)
    New-Item -ItemType Directory -Path (Split-Path $path -Parent) -Force | Out-Null
    Copy-Item -LiteralPath $source -Destination $path
    if ((Get-FileHash -LiteralPath $path).Hash -ne $f.SHA256) { throw "Staged legal mismatch: $($f.Path)" }
}
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $stage
if(@(Get-ChildItem $stagedLegal -Recurse -File).Count -ne @($approvedLegal).Count){throw 'Unexpected staged legal files.'}

$manifest = @(Get-ChildItem $stage -Recurse -File | ForEach-Object { [pscustomobject]@{Path=$_.FullName.Substring($stage.Length+1);Bytes=$_.Length;SHA256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash} })
[pscustomobject]@{Version=$version;Files=$manifest} | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $stage 'PortableManifest.json') -Encoding UTF8
$archive = Join-Path $dest "TrueBench-$version-win-x64.zip"
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$archive,[IO.Compression.CompressionLevel]::Optimal,$false)
# Split archive into 1.5 GiB binary segments, safely below GitHub's 2 GiB limit.
$limit = 1536MB
$buffer = New-Object byte[] (4MB)
$inputStream = [IO.File]::OpenRead($archive)
$parts = @()
try {
    $i=1
    while ($inputStream.Position -lt $inputStream.Length) {
        $name = ('TrueBench-{0}-win-x64.zip.part{1:D3}' -f $version,$i)
        $path = Join-Path $assets $name
        $output = [IO.File]::Create($path)
        try {
            $remaining = [Math]::Min([long]$limit,$inputStream.Length-$inputStream.Position)
            while ($remaining -gt 0) {
                $read = $inputStream.Read($buffer,0,[int][Math]::Min([long]$buffer.Length,$remaining))
                if ($read -le 0) { throw 'Unexpected end of archive.' }
                $output.Write($buffer,0,$read); $remaining -= $read
            }
        } finally { $output.Dispose() }
        $parts += [pscustomobject]@{Name=$name;Bytes=(Get-Item $path).Length;SHA256=(Get-FileHash $path -Algorithm SHA256).Hash}
        $i++
    }
} finally { $inputStream.Dispose() }
[pscustomobject]@{Version=$version;Archive=[IO.Path]::GetFileName($archive);SHA256=(Get-FileHash $archive -Algorithm SHA256).Hash;EulaSHA256=$a.EulaSHA256;Parts=$parts} | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $assets 'ReleaseManifest.json') -Encoding UTF8
Copy-Item (Join-Path $root 'Install-Release.ps1') $assets
Copy-Item -LiteralPath $eula -Destination (Join-Path $assets 'EULA.txt')
Write-Host "Clean runtime: $stage"
Write-Host "GitHub release assets: $assets"
Write-Host 'Review licensing and inspect the staged runtime before uploading. No files were uploaded.'
