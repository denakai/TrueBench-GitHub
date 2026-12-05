param([string]$Publisher='TrueBench',[string]$Contact='GitHub Issues (official TrueBench repository)')
$ErrorActionPreference='Stop'
if([string]::IsNullOrWhiteSpace($Publisher) -or [string]::IsNullOrWhiteSpace($Contact)){throw 'Project publisher and support contact required; personal details are not necessary.'}
$root=$PSScriptRoot
$approval=Join-Path $root 'Compliance\Release-Approval.json'

$eula=Join-Path $root 'Legal\EULA.txt'
if(!(Test-Path $eula)){throw 'Review the supplied Legal\EULA.txt or prepare your own final agreement before approval.'}
$text=Get-Content -LiteralPath $eula -Raw
if($text -match 'DRAFT|\[INSERT|\[LEGAL NAME\]|\[EMAIL ADDRESS\]|YOUR ACTUAL NAME|YOUR ACTUAL EMAIL' -or !$text.Contains($Publisher) -or !$text.Contains($Contact)){throw 'Final EULA must contain publisher/contact and no draft placeholders.'}
foreach($q in @('I confirmed the actual Fab/Epic acquisition license and Unity/Unreal eligibility.','I confirmed compiled asset exclusion and reviewed the exact release inventory.','I reviewed and included all applicable runtime notices, including statically linked libraries.','I approved the final EULA and applicable engine terms.')){
    Write-Host $q
    if((Read-Host 'Type CONFIRM only if completed') -cne 'CONFIRM'){throw 'Distribution remains on hold.'}
}
& (Join-Path $root 'Get-ComplianceManifest.ps1')
$a=[ordered]@{Version='0.9.0.11';Approved=$true;Publisher=$Publisher;ReviewedUtc=[DateTime]::UtcNow.ToString('o');AcquisitionAndEligibilityConfirmed=$true;AssetInventoryConfirmed=$true;RuntimeNoticesConfirmed=$true;EulaApproved=$true;EulaSHA256=(Get-FileHash $eula).Hash;GraphicsManifestSHA256=(Get-FileHash (Join-Path $root 'Compliance\GraphicsManifest.json')).Hash;LegalManifestSHA256=(Get-FileHash (Join-Path $root 'Compliance\LegalManifest.json')).Hash}
$a | ConvertTo-Json | Set-Content -LiteralPath $approval -Encoding UTF8
Write-Host 'Approval saved for exact inventories. Package and test before upload.'
