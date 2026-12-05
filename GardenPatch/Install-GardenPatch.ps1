param([string]$ProjectPath='C:\TrueBench\Projects\Garden')
$ErrorActionPreference='Stop'
if (!(Test-Path "$ProjectPath\Assets\Scenes\Garden\GardenScene.unity") -or !(Test-Path "$ProjectPath\ProjectSettings\ProjectVersion.txt")) { throw 'Select the Garden Unity project root.' }
$settingsBackup=Join-Path $ProjectPath ('TrueBenchSettingsBackup-'+(Get-Date -Format yyyyMMdd-HHmmss))
New-Item -ItemType Directory -Force -Path $settingsBackup | Out-Null
Copy-Item "$ProjectPath\ProjectSettings\QualitySettings.asset","$ProjectPath\ProjectSettings\ProjectSettings.asset" $settingsBackup -Force
$target=Join-Path $ProjectPath 'Assets\TrueBench'
if(Test-Path $target){ $backup=Join-Path $ProjectPath ('TrueBenchPatchBackup-'+(Get-Date -Format yyyyMMdd-HHmmss)); Copy-Item $target $backup -Recurse }
New-Item -ItemType Directory -Force -Path $target | Out-Null
Copy-Item "$PSScriptRoot\Assets\TrueBench\*" $target -Recurse -Force
Write-Host 'Garden patch installed. Open Unity and select TrueBench > Build Garden DX11.'
