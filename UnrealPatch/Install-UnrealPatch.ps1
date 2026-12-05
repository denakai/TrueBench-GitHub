param([Parameter(Mandatory=$true)][string]$ProjectPath)
$ErrorActionPreference='Stop'
$project=Join-Path $ProjectPath 'ElectricDreamsEnv.uproject'
if (!(Test-Path -LiteralPath $project)) { throw "Project not found: $project" }
$module=Join-Path $ProjectPath 'Source\ElectricDreamsSample'
$rules=Join-Path $module 'ElectricDreamsSample.Build.cs'
if (!(Test-Path -LiteralPath $rules)) { throw 'Native module missing.' }
$backup=Join-Path $ProjectPath ('TrueBenchBackup-'+(Get-Date -Format yyyyMMdd-HHmmss))
New-Item -ItemType Directory -Path $backup | Out-Null
Copy-Item -LiteralPath $rules -Destination $backup
foreach ($name in @('TrueBenchUnrealSubsystem.h','TrueBenchUnrealSubsystem.cpp')) {
 $dest=Join-Path $module $name
 if(Test-Path -LiteralPath $dest){Copy-Item -LiteralPath $dest -Destination $backup}
 Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $dest -Force
}
$text=Get-Content -LiteralPath $rules -Raw
if($text -notmatch '"Json"') {
 if($text -notmatch '"RHI"\s*,'){throw 'Unexpected module rules; restore backup and report.'}
 $text=$text -replace '"RHI"\s*,','"RHI", "Json",'
 [IO.File]::WriteAllText($rules,$text)
}
if($text -notmatch '"UMG"') {
 if($text -notmatch '"RHI"\s*,'){throw 'Unexpected module rules; restore backup and report.'}
 $text=$text -replace '"RHI"\s*,','"RHI", "UMG",'
 [IO.File]::WriteAllText($rules,$text)
}
if($text -notmatch '"RenderCore"') {
 if($text -notmatch '"RHI"\s*,'){throw 'Unexpected module rules; restore backup and report.'}
 $text=$text -replace '"RHI"\s*,','"RHI", "RenderCore",'
 [IO.File]::WriteAllText($rules,$text)
}
Write-Host "Patch installed. Backup: $backup" -ForegroundColor Green
