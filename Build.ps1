[CmdletBinding()]
param([switch]$Preview,[switch]$PublicAssets)
$ErrorActionPreference='Stop'
if (-not (Get-Command Get-FileHash -ErrorAction SilentlyContinue)) {
    Import-Module -Name (Join-Path $PSHOME 'Modules/Microsoft.PowerShell.Utility/Microsoft.PowerShell.Utility.psd1') -Force
}
$base=$PSScriptRoot
$framework="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$compiler=Join-Path $framework 'csc.exe'
$flags=@('/nologo','/optimize+','/langversion:5','/platform:x64','/codepage:65001',"/lib:$framework\WPF",'/main:Starpost.MainWindow',
    '/r:System.Xaml.dll','/r:PresentationCore.dll','/r:WindowsBase.dll','/r:PresentationFramework.dll',
    '/r:System.Web.Extensions.dll','/r:System.Security.dll','/r:System.Net.Http.dll','/r:System.Management.dll',
    '/r:System.Windows.Forms.dll','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll',
    '/r:System.Drawing.dll','/r:Microsoft.CSharp.dll',
    "/resource:$base\UI\Shell.xaml,Shell.xaml")
$files=@("$base\UI\Window.cs","$base\UI\Pages.cs","$base\UI\Actions.cs","$base\Engine\Engine.cs","$base\Auth\Auth.cs","$base\Mods\ModUpdates.cs")
$files+="$base\UI\ServerPing.cs","$base\UI\Servers.cs","$base\UI\Sync.cs","$base\Servers\ServerManifest.cs"
$files+="$base\UI\Footprints.cs","$base\UI\TravelBook.cs","$base\UI\Selection.cs"
$out=Join-Path $base 'Preview\Player221'
if($Preview){$out=Join-Path $out 'Review'}else{$out=Join-Path $out 'Player'}
$null=New-Item -ItemType Directory -Path "$out\client" -Force
Copy-Item -LiteralPath "$base\client\Starpost.mrpack","$base\Servers\Examples\client-v2.json" -Destination "$out\client"
$hash=(Get-FileHash -LiteralPath "$out\client\Starpost.mrpack" -Algorithm SHA256).Hash.ToLowerInvariant()
if($hash -ne 'f4b18447c7e517e3bc7f30efa4f4c99539d8e88508c6fc1f673a4b8e855da7a6'){throw 'Unexpected base pack'}
$release=[ordered]@{minecraft='26.4.1';version='2.2.1';instance='Starpost-26.4.1';clientVersion='1.0.0';clientSha256=$hash;address='';clientId=''}
[IO.File]::WriteAllText("$out\release.json",($release | ConvertTo-Json),(New-Object Text.UTF8Encoding($false)))
if($Preview){
    $files+="$base\Tests\TravelReview.cs","$base\Tests\PlayerReview.cs"
    $exe=Join-Path $out 'PlayerReview.exe'
    $flags+='/define:REVIEW','/target:exe'
}else{
    $flags+='/target:winexe'
    $exe=Join-Path $out 'Starpost.exe'
}
foreach($file in $files){if(!(Test-Path -LiteralPath $file -PathType Leaf)){throw "Missing source $file"}}
& $compiler @flags "/out:$exe" @files
if($LASTEXITCODE -ne 0){throw 'Compilation failed'}
if($Preview){
    & $exe
    if($LASTEXITCODE -ne 0){throw 'WPF review failed'}
}else{
    $check=Start-Process -FilePath $exe -ArgumentList '--check' -WindowStyle Hidden -PassThru -Wait
    if($check.ExitCode -ne 0){throw 'Game release check failed'}
}
Write-Output $exe
