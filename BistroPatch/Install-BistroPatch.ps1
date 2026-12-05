param([Parameter(Mandatory=$true)][string]$ProjectPath)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $ProjectPath).Path
$project = Join-Path $root 'project.godot'
if (!(Test-Path -LiteralPath $project) -or !(Test-Path -LiteralPath (Join-Path $root 'MainScene.tscn'))) { throw 'Select the Bistro folder containing project.godot and MainScene.tscn.' }
$text = [IO.File]::ReadAllText($project)
if ($text -notmatch 'Bistro-Demo-Tweaked') { throw 'Unexpected project; no changes made.' }
$backup = "$project.truebench-backup"
if (!(Test-Path -LiteralPath $backup)) { Copy-Item -LiteralPath $project -Destination $backup }
$dir = Join-Path $root 'TrueBench'
New-Item -ItemType Directory -Path $dir -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'truebench_controller.gd') -Destination $dir -Force
$line = 'TrueBenchController="*res://TrueBench/truebench_controller.gd"'
if ($text -notmatch '(?m)^TrueBenchController=') {
    if ($text -match '(?m)^\[autoload\]\r?$') { $text = [regex]::Replace($text, '(?m)^\[autoload\]\r?$', "[autoload]`r`n`r`n$line") }
    else { $text += "`r`n[autoload]`r`n`r`n$line`r`n" }
    [IO.File]::WriteAllText($project, $text, [Text.UTF8Encoding]::new($false))
}
Write-Host 'Patch installed. Reopen project in Godot. Normal runs remain interactive.'
Write-Host "Backup: $backup"
