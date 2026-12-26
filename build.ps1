param([ValidateSet("x64","arm64")][string[]]$Architectures=@("x64","arm64"),[switch]$Smoke,[string]$Destination="release")
$ErrorActionPreference="Stop"
$env:DOTNET_CLI_TELEMETRY_OPTOUT=1
$env:DOTNET_NOLOGO=1
Set-Location -LiteralPath $PSScriptRoot
function Invoke-DotnetBuild {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed with code $LASTEXITCODE" }
}
Invoke-DotnetBuild build Portlight.slnx -c Release
Invoke-DotnetBuild run --project tests/Portlight.Tests -c Release --no-build
$release=Join-Path $PSScriptRoot $Destination
New-Item -ItemType Directory -Path $release -Force | Out-Null
foreach ($arch in $Architectures) {
    $payload=Join-Path $PSScriptRoot ".work\publish\$arch-$([guid]::NewGuid().ToString('N'))"
    Invoke-DotnetBuild publish src/Portlight.Desktop -r "win-$arch" -c Release --self-contained true -o $payload "-p:DebugType=None" "-p:DebugSymbols=false"
    Copy-Item -LiteralPath LICENSE -Destination "$payload\Portlight.LICENSE.txt"
    $sdkFolder=Split-Path -Parent (Get-Command dotnet.exe).Source
    foreach($notice in 'LICENSE.txt','ThirdPartyNotices.txt'){
        if (Test-Path (Join-Path $sdkFolder $notice)) {Copy-Item -LiteralPath (Join-Path $sdkFolder $notice) -Destination "$payload/Dotnet.$notice"}
    }
    if (Test-Path THIRD_PARTY_NOTICES.md) { Copy-Item THIRD_PARTY_NOTICES.md $payload }
    if (Test-Path USER_GUIDE.md) { Copy-Item USER_GUIDE.md $payload }
    Get-ChildItem -Path $payload -File -Recurse | Where-Object Name -ne 'manifest.json' | ForEach-Object {
        [ordered]@{ file=$_.FullName.Substring($payload.Length+1); sha256=(Get-FileHash $_.FullName -Algorithm SHA256).Hash }
    } | ConvertTo-Json | Set-Content "$payload\manifest.json" -Encoding utf8
    $output=if ($Smoke) { Join-Path $PSScriptRoot '.work\smoke' } else { $release }
    $test=if($Smoke){"yes"}else{"no"}
    Invoke-DotnetBuild build installer/Portlight.wixproj -c Release "-p:InstallerPlatform=$arch" "-p:Payload=$payload" "-p:Smoke=$test" "-p:OutputPath=$output" "-p:DefineDebug=false" "-p:IntermediateOutputPath=obj\$arch-$test\"
    if(-not $Smoke) {
        $pdb=Join-Path $release "Portlight-$arch.wixpdb"
        if(Test-Path $pdb){ Move-Item -LiteralPath $pdb -Destination (Join-Path $PSScriptRoot ".work\Portlight-$arch.wixpdb") -Force }
        $zip=Join-Path $release "Portlight-$arch.zip"
        tar.exe -a -c -f $zip -C $payload .
        if ($LASTEXITCODE -ne 0) {throw "Archive failed"}
    }
}
Get-ChildItem -Path $release -File | Where-Object Extension -in '.zip','.msi' | ForEach-Object {
    "$((Get-FileHash $_.FullName -Algorithm SHA256).Hash)  $($_.Name)"
} | Set-Content "$release\SHA256SUMS.txt" -Encoding ascii
