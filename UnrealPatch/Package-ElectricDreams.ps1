param([Parameter(Mandatory=$true)][string]$ProjectPath,[Parameter(Mandatory=$true)][string]$EnginePath)
$ErrorActionPreference='Stop'
$project=Join-Path $ProjectPath 'ElectricDreamsEnv.uproject'
$uat=Join-Path $EnginePath 'Engine\Build\BatchFiles\RunUAT.bat'
if(!(Test-Path -LiteralPath $project)){throw "Missing $project"}
if(!(Test-Path -LiteralPath $uat)){throw "Missing $uat"}
$stage=Join-Path (Split-Path $PSScriptRoot -Parent) 'UnrealExport'
New-Item -ItemType Directory -Path $stage -Force | Out-Null
& $uat BuildCookRun "-project=$project" -noP4 -platform=Win64 -clientconfig=Development -build -cook '-map=/Game/Levels/PCG/ElectricDreams_PCGCloseRange' -stage -pak -archive "-archivedirectory=$stage" -utf8output
if($LASTEXITCODE -ne 0){throw 'Unreal build/cook failed. Send the error output.'}
Write-Host "Export: $stage. Copy the entire Windows export directory into publish\Graphics\DX12 (not only the exe)." -ForegroundColor Green
