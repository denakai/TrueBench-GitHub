param([string]$Destination = (Join-Path $PSScriptRoot 'TrueBench-Portable-0.9.0.8'),[switch]$AllowPartial)
$ErrorActionPreference='Stop'
$source=Join-Path $PSScriptRoot 'publish'
$dest=[IO.Path]::GetFullPath($Destination)
$src=[IO.Path]::GetFullPath($source)
if(Test-Path -LiteralPath $dest){throw 'Choose a new destination directory; no existing files will be overwritten.'}
if($dest.StartsWith($src+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Destination must be outside publish.'}
$required=@('TrueBench.exe','TrueBench.dll','coreclr.dll','Workstation\TrueBench-Workstation.exe','Workstation\TrueBench-Probe.exe','Graphics\Vulkan\TrueBench-Vulkan.exe','Graphics\Vulkan\TrueBench-Vulkan.pck','Graphics\DX11\TrueBench-DX11.exe','Graphics\DX11\UnityPlayer.dll','Graphics\DX11\TrueBench-DX11_Data\globalgamemanagers')
$missing=@($required|Where-Object {!(Test-Path -LiteralPath (Join-Path $src $_) -PathType Leaf)})
$unreal=Join-Path $src 'Graphics\DX12'
if(!(Test-Path $unreal) -or (@(Get-ChildItem $unreal -Filter 'ElectricDreams*.exe' -File -ErrorAction SilentlyContinue).Count -eq 0)){$missing+='Graphics\DX12\ElectricDreams*.exe'}
if($missing.Count){Write-Warning ('Missing files: '+($missing -join ', '));if(!$AllowPartial){throw 'Build or export the missing modules before packaging. Use -AllowPartial only for deliberate partial testing.'}}
if(!(Test-Path (Join-Path $src 'TrueBench.exe'))){throw 'Build TrueBench first.'}
New-Item -ItemType Directory -Path $dest | Out-Null
function Copy-Tree($from,$to){if(!(Test-Path $from)){return}; & robocopy $from $to /E /XJ /R:1 /W:1 /NFL /NDL /NJH /NJS /NP; if($LASTEXITCODE -ge 8){throw "Copy failed: $from"}}
# Copy self-contained runtime files and subdirectories, excluding engine projects and runtime modules (copied explicitly below).
& robocopy $src $dest /E /XJ /XD (Join-Path $src 'Graphics') (Join-Path $src 'Workstation') /R:1 /W:1 /NFL /NDL /NJH /NJS /NP
if($LASTEXITCODE -ge 8){throw 'Main runtime copy failed.'}
Copy-Tree (Join-Path $src 'Workstation') (Join-Path $dest 'Workstation')
foreach($engine in @('Vulkan','DX11','DX12')){Copy-Tree (Join-Path $src "Graphics\$engine") (Join-Path $dest "Graphics\$engine")}
$manifest=@(Get-ChildItem $dest -Recurse -File | ForEach-Object { [pscustomobject]@{Path=$_.FullName.Substring($dest.Length+1);Bytes=$_.Length} })
[pscustomobject]@{Version='0.9.0.8';CreatedUtc=[DateTime]::UtcNow.ToString('o');Missing=$missing;Files=$manifest} | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $dest 'PortableManifest.json') -Encoding UTF8
Write-Host "Portable folder: $dest"
Write-Host ('Size: {0:N2} GiB' -f (($manifest|Measure-Object Bytes -Sum).Sum/1GB))
Write-Host 'Copy the entire folder to the test PC and launch TrueBench.exe. Windows GPU drivers and engine prerequisites may still be required.'
