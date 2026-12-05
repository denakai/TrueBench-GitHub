param([string]$Destination = (Join-Path $PSScriptRoot 'Compliance'))
$ErrorActionPreference='Stop'
New-Item -ItemType Directory -Force -Path $Destination | Out-Null
function Write-Inventory($root,$target) {
    $items=@(Get-ChildItem -LiteralPath $root -File -Recurse -Force | Where-Object { $_.FullName.Substring($root.Length+1) -notin @('REVIEW-STATUS.txt','EULA-DRAFT.txt') } | Sort-Object FullName | ForEach-Object {
        [pscustomobject]@{Path=$_.FullName.Substring($root.Length+1);Bytes=$_.Length;SHA256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
    })
    ConvertTo-Json -InputObject $items -Depth 4 | Set-Content -LiteralPath $target -Encoding UTF8
}
$graphics=Join-Path $PSScriptRoot 'publish\Graphics'
$items=@(foreach($engine in @('DX11','DX12','Vulkan')) {
    $folder=Join-Path $graphics $engine
    Get-ChildItem -LiteralPath $folder -Recurse -Force -File | Where-Object { $_.FullName.Substring($root.Length+1) -notin @('REVIEW-STATUS.txt','EULA-DRAFT.txt') } | Sort-Object FullName | ForEach-Object {
        [pscustomobject]@{Path=$_.FullName.Substring($graphics.Length+1);Bytes=$_.Length;SHA256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
    }
})
ConvertTo-Json -InputObject $items -Depth 4 | Set-Content (Join-Path $Destination 'GraphicsManifest.json') -Encoding UTF8
Write-Inventory (Join-Path $PSScriptRoot 'Legal') (Join-Path $Destination 'LegalManifest.json')
Get-FileHash (Join-Path $Destination 'GraphicsManifest.json'),(Join-Path $Destination 'LegalManifest.json') -Algorithm SHA256
