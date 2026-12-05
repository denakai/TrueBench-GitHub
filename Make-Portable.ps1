param([string]$Destination = (Join-Path $PSScriptRoot 'release-out-0.9.0.11'))
$ErrorActionPreference='Stop'
& (Join-Path $PSScriptRoot 'Prepare-GitHubRelease.ps1') -Destination $Destination
