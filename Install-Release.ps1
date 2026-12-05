param([string]$Destination = (Join-Path $PSScriptRoot 'TrueBench'))
$ErrorActionPreference='Stop'
$dest=[IO.Path]::GetFullPath($Destination)
if(Test-Path -LiteralPath $dest){throw 'Choose a new installation directory.'}
$m=Get-Content (Join-Path $PSScriptRoot 'ReleaseManifest.json') -Raw | ConvertFrom-Json
$zip=Join-Path ([IO.Path]::GetTempPath()) ('TrueBench-'+[guid]::NewGuid()+'.zip')
try {
    $out=[IO.File]::Create($zip)
    try {
        foreach($p in $m.Parts){
            if($p.Name -notmatch '^TrueBench-[0-9.]+-win-x64\.zip\.part[0-9]+$'){throw 'Invalid part name.'}
            $path=Join-Path $PSScriptRoot $p.Name
            if((Get-Item -LiteralPath $path).Length -ne $p.Bytes -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $p.SHA256){throw "Part verification failed: $($p.Name)"}
            $in=[IO.File]::OpenRead($path)
            try{$in.CopyTo($out)}finally{$in.Dispose()}
        }
    }finally{$out.Dispose()}
    if((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $m.SHA256){throw 'Combined archive hash mismatch.'}
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::ExtractToDirectory($zip,$dest)
    Write-Host "Installed: $dest\TrueBench.exe"
    Write-Host 'Existing local benchmark history, if any, is not changed.'
}finally{if(Test-Path -LiteralPath $zip){Remove-Item -LiteralPath $zip -Force}}
