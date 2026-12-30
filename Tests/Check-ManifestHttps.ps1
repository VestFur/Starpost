[CmdletBinding()]
param([string]$Player)
# Uses only an already built local executable and index. No game launch or user state.
$ErrorActionPreference='Stop'
if (-not $Player) { $Player = Join-Path $PSScriptRoot '..\Preview\Player221\Player' }
$work=Join-Path ([IO.Path]::GetTempPath()) ('StarpostHttps-'+[guid]::NewGuid().ToString('N'))
$client=Join-Path $work 'client'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$null=New-Item -Path $client -ItemType Directory
try {
    Copy-Item -LiteralPath (Join-Path $Player 'Starpost.exe') -Destination $work
    Copy-Item -LiteralPath (Join-Path $Player 'client\client-v2.json') -Destination $client
    & $compiler /nologo /langversion:5 /platform:x64 /codepage:65001 "/r:$work\Starpost.exe" "/out:$work\Verify.exe" "$PSScriptRoot\ManifestHttps.cs"
    if ($LASTEXITCODE -ne 0) { throw 'HTTPS regression failed to compile' }
    & "$work\Verify.exe"
    if ($LASTEXITCODE -ne 0) { throw 'Cold HTTPS load failed' }
} finally {
    foreach ($leaf in 'Verify.exe','Starpost.exe','client\client-v2.json') {
        $p=Join-Path $work $leaf
        if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p }
    }
    [IO.Directory]::Delete($client)
    [IO.Directory]::Delete($work)
}
