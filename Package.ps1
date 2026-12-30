[CmdletBinding()]
param([switch]$PublicAssets,[switch]$PortableOnly)
$ErrorActionPreference='Stop'
if (-not (Get-Command Get-FileHash -ErrorAction SilentlyContinue)) {
    Import-Module -Name (Join-Path $PSHOME 'Modules/Microsoft.PowerShell.Utility/Microsoft.PowerShell.Utility.psd1') -Force
}
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$dist=Join-Path $PSScriptRoot 'dist'
$null=New-Item -ItemType Directory -Path $dist -Force
$base=Join-Path $PSScriptRoot 'Preview\Player221\Player'
$path=Join-Path $dist 'Starpost-2.2.1-win-x64.zip'
$setup=[IO.Path]::ChangeExtension($path,'.msi')
if((Test-Path -LiteralPath $path) -or (!$PortableOnly -and (Test-Path -LiteralPath $setup))){throw 'Preserve existing 2.2 artifacts first.'}
& "$PSScriptRoot\Build.ps1" -Preview -PublicAssets:$PublicAssets
& "$PSScriptRoot\Build.ps1" -PublicAssets:$PublicAssets
$tmp=Join-Path $base ('release-'+[guid]::NewGuid().ToString('N')+'.tmp')
$names=@('Starpost.exe','release.json','client/Starpost.mrpack','client/client-v2.json','玩家说明.txt')
Copy-Item -LiteralPath "$PSScriptRoot\玩家说明.txt" -Destination $base
$zip=[IO.Compression.ZipFile]::Open($tmp,[IO.Compression.ZipArchiveMode]::Create,[Text.Encoding]::UTF8)
try{
    foreach($name in $names){
        $source=Join-Path $base $name
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$source,$name,[IO.Compression.CompressionLevel]::Optimal) | Out-Null
    }
}finally{$zip.Dispose()}
$archive=[IO.Compression.ZipFile]::OpenRead($tmp)
try{
    if($archive.Entries.Count -ne $names.Count){throw 'File count mismatch'}
    foreach($name in $names){
        $entry=$archive.GetEntry($name)
        $stream=$entry.Open()
        try{$actual=(Get-FileHash -InputStream $stream -Algorithm SHA256).Hash}finally{$stream.Dispose()}
        $expected=(Get-FileHash -LiteralPath (Join-Path $base $name) -Algorithm SHA256).Hash
        if($actual -ne $expected){throw 'Archived file mismatch'}
    }
}finally{$archive.Dispose()}
if(!$PortableOnly){& "$PSScriptRoot\Installer\BuildMsi.ps1" -Source $base -Target $setup}
[IO.File]::Move($tmp,$path)
Get-FileHash -LiteralPath $path,(Join-Path $base 'Starpost.exe') -Algorithm SHA256 | Select-Object -ExpandProperty Hash
