param([switch]$Smoke,[string]$Destination="release",[ValidateSet("x64","arm64")][string[]]$Architectures=@("x64","arm64"))
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$work=Join-Path $root '.work'
function Invoke-MsiChecked([string]$arguments,[int[]]$expected=@(0)){
    $process=Start-Process -FilePath (Join-Path $env:SystemRoot 'System32\msiexec.exe') -ArgumentList $arguments -PassThru -Wait -WindowStyle Hidden
    if($process.ExitCode -notin $expected){throw "Windows Installer returned $($process.ExitCode) for $arguments"}
}
function Test-Payload([string]$folder){
    $manifest=Get-Content -LiteralPath (Join-Path $folder 'manifest.json') -Raw | ConvertFrom-Json
    foreach($entry in $manifest) {
        if ($entry.sha256 -ne (Get-FileHash -LiteralPath (Join-Path $folder $entry.file) -Algorithm SHA256).Hash) {
            throw "Payload mismatch $($entry.file)"
        }
    }
    Write-Host "PASS $($manifest.Count) files match in $folder"
}
if($Smoke) {
    $test=Join-Path $work 'smoke\Portlight-x64.msi'
    $destination=Join-Path $env:LOCALAPPDATA 'Portlight-Verify-5B648B2F'
    if(!(Test-Path $test) -or (Test-Path $destination)){throw "Build the smoke package first and check the isolated test destination is empty."}
    $options="/qn /norestart /l*v ""$work\smoke-msi.log"""
    try {
        Invoke-MsiChecked "/i ""$test"" $options"
        Test-Payload $destination
        Invoke-MsiChecked "/fa ""$test"" $options"
        Test-Payload $destination
    } finally {
        Invoke-MsiChecked "/x ""$test"" $options" @(0,1605)
    }
    if (Test-Path $destination) {throw "Smoke removal left content"}
    Invoke-MsiChecked "/x ""$test"" $options" @(1605,1614,0)
    Write-Host 'PASS isolated user install, repair, removal and repeat removal'
} else {
    foreach($arch in $Architectures){
        $msi=Join-Path $root "$Destination\Portlight-$arch.msi"
        $output=Join-Path $work ("layout-"+$arch+'-'+[guid]::NewGuid().ToString('N'))
        Invoke-MsiChecked "/a ""$msi"" TARGETDIR=""$output"" /qn /norestart /l*v ""$work\layout-$arch.log"""
        $app=Get-ChildItem -LiteralPath $output -Recurse -File -Filter Portlight.exe
        Test-Payload $app.DirectoryName
    }
}
