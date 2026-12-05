$ErrorActionPreference='Stop'
$dest=Join-Path $PSScriptRoot 'Legal\OriginalNotices\GodotEngine-4.4'
New-Item -ItemType Directory -Force -Path $dest | Out-Null
foreach($name in @('LICENSE.txt','COPYRIGHT.txt')) {
    $url='https://raw.githubusercontent.com/godotengine/godot/4.4-stable/'+$name
    $target=Join-Path $dest $name
    Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile ($target+'.tmp')
    if((Get-Item ($target+'.tmp')).Length -lt 100 -or (Get-Content ($target+'.tmp') -Raw) -match '^\s*<(!DOCTYPE|html)'){throw "Invalid response: $url"}
    Move-Item -LiteralPath ($target+'.tmp') -Destination $target -Force
}
Write-Host 'Godot official versioned notices collected. Review before approval.'
Write-Host 'See RELEASE-PREPARATION.md for remaining exact license checks.'
