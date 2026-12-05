$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$vswhere="${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs=& $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath | Select-Object -First 1
if(!$vs){throw 'Visual Studio C++ tools not detected.'}
$vc=Join-Path $vs 'VC\Auxiliary\Build\vcvars64.bat'
if(!(Test-Path $vc)){throw "Missing $vc"}
$out=Join-Path $root 'publish\Workstation'
New-Item -ItemType Directory -Force $out | Out-Null
$cmd=Join-Path $env:TEMP ('truebench-'+[guid]::NewGuid()+'.cmd')
@"
@echo off
call "$vc" || exit /b 1
cl /nologo /std:c++17 /O2 /EHsc /MT /Fo"$out\Workstation.obj" /Fe"$out\TrueBench-Workstation.exe" "$PSScriptRoot\Workstation.cpp" /link d3d11.lib dxgi.lib d3dcompiler.lib
if errorlevel 1 exit /b %errorlevel%
cl /nologo /std:c++17 /O2 /EHsc /MT /Fo"$out\Probe.obj" /Fe"$out\TrueBench-Probe.exe" "$PSScriptRoot\Probe.cpp" /link d3d11.lib dxgi.lib
exit /b %errorlevel%
"@ | Set-Content -LiteralPath $cmd -Encoding ASCII
try { & cmd.exe /d /c $cmd; if($LASTEXITCODE -ne 0){throw 'Native workstation build failed.'} } finally {Remove-Item $cmd -Force}
Remove-Item "$out\Workstation.obj" -ErrorAction SilentlyContinue

Remove-Item "$out\Probe.obj" -ErrorAction SilentlyContinue
