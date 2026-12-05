param([string]$Destination = (Join-Path $PSScriptRoot 'release-out'))
$ErrorActionPreference = 'Stop'
$version = '0.9.0.8'
$root = $PSScriptRoot
$dest = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $dest) { throw 'Use a new output directory. Existing files will not be overwritten.' }
$stage = Join-Path $dest 'TrueBench'
$assets = Join-Path $dest 'assets'
New-Item -ItemType Directory -Path $stage,$assets | Out-Null
# Fresh application build, never copy the old publish root.
& dotnet publish (Join-Path $root 'src\TrueBench\TrueBench.csproj') -c Release -r win-x64 --self-contained true -o $stage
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
    & robocopy $from $to /E /XJ /R:1 /W:1 /XF '*.pdb' '*.obj' '*.ilk' '*.log' '*.dmp' '*.db' '*.db-wal' '*.db-shm' '*.sqlite' '*.sqlite3' 'appearance.txt' 'TrueBench-????????.json' /XD '.git' '.vs' 'Saved' 'Previews' 'Logs' 'Crashes' /NFL /NDL /NJH /NJS /NP
    if ($LASTEXITCODE -ge 8) { throw "Copy failed: $from" }
}
$required = @('TrueBench.exe','TrueBench.dll','coreclr.dll','Workstation\TrueBench-Workstation.exe','Workstation\TrueBench-Probe.exe','Graphics\Vulkan\TrueBench-Vulkan.exe','Graphics\Vulkan\TrueBench-Vulkan.pck','Graphics\DX11\TrueBench-DX11.exe','Graphics\DX11\UnityPlayer.dll','Graphics\DX11\TrueBench-DX11_Data\globalgamemanagers')
foreach ($file in $required) { if (!(Test-Path -LiteralPath (Join-Path $stage $file) -PathType Leaf)) { throw "Missing $file" } }
if (!(Get-ChildItem (Join-Path $stage 'Graphics\DX12') -File -Filter 'ElectricDreams*.exe')) { throw 'Missing Unreal entry executable.' }
# Remove debug symbols from our fresh application publish, retaining runtime dependencies and notices.
Get-ChildItem $stage -Recurse -File -Filter '*.pdb' | Remove-Item -Force
$bad = @(Get-ChildItem $stage -Recurse -File | Where-Object { $_.Name -match '(?i)^(results\.db($|-)|appearance\.txt$|TrueBench-[0-9a-f]{8}\.json$)' -or $_.Extension -in '.sqlite','.sqlite3','.log','.dmp','.obj','.ilk' })
if ($bad.Count) { throw ('Unexpected user/build artifacts: '+($bad.FullName -join '; ')) }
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
[pscustomobject]@{Version=$version;Archive=[IO.Path]::GetFileName($archive);SHA256=(Get-FileHash $archive -Algorithm SHA256).Hash;Parts=$parts} | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $assets 'ReleaseManifest.json') -Encoding UTF8
Copy-Item (Join-Path $root 'Install-Release.ps1') $assets
Write-Host "Clean runtime: $stage"
Write-Host "GitHub release assets: $assets"
Write-Host 'Review licensing and inspect the staged runtime before uploading. No files were uploaded.'
