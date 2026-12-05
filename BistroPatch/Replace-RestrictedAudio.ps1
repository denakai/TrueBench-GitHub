param([Parameter(Mandatory=$true)][string]$ProjectPath)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $ProjectPath).Path
if(!(Test-Path (Join-Path $root 'project.godot')) -or !(Test-Path (Join-Path $root 'ATTRIBUTION'))){throw 'Select original Bistro project.'}
$files=@(@{Path='Audio\day_bg.ogg';Name='day_bg.ogg'},@{Path='Audio\Prop Sounds\Metal_Light\Scrape_Metal_Light.wav';Name='Scrape_Metal_Light.wav'})
foreach($f in $files){if(!(Test-Path (Join-Path $root $f.Path))){throw "Missing $($f.Path)"};if(!(Test-Path (Join-Path $PSScriptRoot ('SilentAudio\'+$f.Name)))){throw 'Missing replacement'}}
$backup=Join-Path (Split-Path $root -Parent) ('Bistro-private-audio-backup-'+[guid]::NewGuid())
# Backup outside project and compiled export directories. Do not distribute backups.
New-Item -ItemType Directory -Path $backup | Out-Null
foreach($f in $files){$target=Join-Path $root $f.Path;Copy-Item -LiteralPath $target -Destination (Join-Path $backup $f.Name);Copy-Item -LiteralPath (Join-Path $PSScriptRoot ('SilentAudio\'+$f.Name)) -Destination $target -Force
 if(Test-Path (Join-Path $root '.godot\imported')){Get-ChildItem (Join-Path $root '.godot\imported') -File | Where-Object {$_.Name -like ($f.Name+'-*')} | Remove-Item -Force}
}
Write-Host "Originals backed up privately: $backup"
Write-Host 'Open Godot, allow reimport, export to a NEW empty folder, and test. Old PCK remains unchanged.'
