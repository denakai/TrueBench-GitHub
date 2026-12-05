$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET 10 SDK first: https://dotnet.microsoft.com/download/dotnet/10.0' }
 dotnet publish .\src\TrueBench\TrueBench.csproj -c Release -r win-x64 --self-contained true -o .\publish
if ($LASTEXITCODE -ne 0) { throw 'Build failed. Send the console output for troubleshooting.' }
& .\WorkstationNative\Build-Native.ps1
Write-Host 'Launch .\publish\TrueBench.exe'
