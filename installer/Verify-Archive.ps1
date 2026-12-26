param([ValidateSet('x64','arm64')][string]$Architecture='x64',[string]$Destination='release')
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$zip=Join-Path $root "$Destination\Portlight-$Architecture.zip"
$folder=Join-Path $root ('.work\archive-'+[guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
tar.exe -xf $zip -C $folder
if($LASTEXITCODE -ne 0){throw 'Archive extraction failed'}
$manifest=Get-Content -LiteralPath (Join-Path $folder manifest.json) -Raw | ConvertFrom-Json
foreach($entry in $manifest){
    $path=Join-Path $folder $entry.file
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.sha256){throw "Mismatch at $path"}
}
$app=Join-Path $folder Portlight.exe
$machine=if($Architecture -eq 'arm64'){0xaa64}else{0x8664}
$pe=[IO.File]::ReadAllBytes($app)
if([BitConverter]::ToUInt16($pe,[BitConverter]::ToInt32($pe,60)+4) -ne $machine){throw 'Wrong PE architecture'}
Write-Host "PASS $Architecture PE architecture and $($manifest.Count) archive hashes"
