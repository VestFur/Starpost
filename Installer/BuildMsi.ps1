[CmdletBinding()]
param([Parameter(Mandatory=$true)][string]$Source,[Parameter(Mandatory=$true)][string]$Target)
# MSI database generation only. No msiexec, custom actions, shell links written by us,
# system-wide registry keys, services, background tasks or live installer sessions.
$ErrorActionPreference='Stop'
if (-not (Get-Command Get-FileHash -ErrorAction SilentlyContinue)) {
    Import-Module -Name (Join-Path $PSHOME 'Modules/Microsoft.PowerShell.Utility/Microsoft.PowerShell.Utility.psd1') -Force
}
if(Test-Path -LiteralPath $Target){throw 'Preserve existing installer first.'}
$stage=Join-Path (Split-Path -Parent $Source) ('MSI-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $stage
$parts=@('Starpost.exe','release.json','client/Starpost.mrpack','client/client-v2.json','玩家说明.txt')
$msi=Join-Path $stage 'output.msi'
function Invoke-InstallerMethod($obj,$name,[object[]]$arguments=@()){
    for($i=0;$i -lt $arguments.Length;$i++){$arguments[$i]=$arguments[$i].PSObject.BaseObject}
    return ,$obj.GetType().InvokeMember($name,[Reflection.BindingFlags]::InvokeMethod,$null,$obj,$arguments)
}
function Set-InstallerField($obj,$name,$field,$value){
    $null=$obj.GetType().InvokeMember($name,[Reflection.BindingFlags]::SetProperty,$null,$obj,@($field,$value))
}
function Add-InstallerTable([string]$Name,[string]$columns,[string]$types,[string]$keys,[string[]]$rows){
    $body=(@($columns,$types,("$Name^$keys"))+$rows) -join [Environment]::NewLine
    $file=Join-Path $stage "$Name.idt"
    [IO.File]::WriteAllText($file,($body.Replace('^',[string][char]9)+[Environment]::NewLine),[Text.Encoding]::GetEncoding(936))
    try{Invoke-InstallerMethod $db 'Import' @($stage,"$Name.idt")|Out-Null}
    catch{throw "Cannot create MSI $Name table. $_"}
}
Push-Location -LiteralPath $stage
try{
    $ddf=@('.OPTION EXPLICIT','.Set CabinetNameTemplate=files.cab','.Set DiskDirectoryTemplate=.','.Set Cabinet=ON','.Set Compress=ON','.Set CompressionType=MSZIP','.Set MaxDiskSize=0')
    $files=@()
    $entries=@('Starpost.exe','RELEASE.JSO|release.json','STARPO~1.MRP|Starpost.mrpack','CLIENT~1.JSO|client-v2.json','README.TXT|玩家说明.txt')
    for($i=0;$i -lt $parts.Count;$i++){
        $seq=$i+1
        $p=Get-Item -LiteralPath (Join-Path $Source $parts[$i])
        if(!$p.Length -or ($p.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected payload'}
        Copy-Item -LiteralPath $p.FullName -Destination ".\F$seq"
        $ddf+="F$seq"
        $group=if($i -eq 2 -or $i -eq 3){'Client'}else{'Launcher'}
        $version=if($i -eq 0){'2.2.1.0'}else{''}
        $files+="F$seq^$group^$($entries[$i])^$($p.Length)^$version^^16896^$seq"
    }
    [IO.File]::WriteAllLines("$stage\files.ddf",[string[]]$ddf,[Text.Encoding]::ASCII)
    & "$env:WINDIR\System32\makecab.exe" /F files.ddf | Out-Null
    if($LASTEXITCODE -ne 0 -or !(Test-Path '.\files.cab')){throw 'makecab failed'}
    $installer=New-Object -ComObject WindowsInstaller.Installer
    $db=Invoke-InstallerMethod $installer 'OpenDatabase' @($msi,3)
    [IO.File]::WriteAllText("$stage\cp.idt",([Environment]::NewLine*2+'936'+[char]9+'_ForceCodepage'+[Environment]::NewLine),[Text.Encoding]::ASCII)
    Invoke-InstallerMethod $db 'Import' @($stage,'cp.idt')|Out-Null
    Add-InstallerTable Property 'Property^Value' 's72^l0' Property @(
        'ProductName^Starpost 群星驿站 2.2.1','ProductVersion^2.2.1','ProductLanguage^2052','Manufacturer^Starpost',
        'ProductCode^{EB95BAE4-C5BE-448C-8786-0D80B782BB63}','UpgradeCode^{52048B89-F122-415F-B816-0E9DDAB13484}',
        'ARPNOMODIFY^1','ARPHELPLINK^https://github.com/VestFur/Starpost','ARPCOMMENTS^卸载仅移除程序，保留游戏、世界与手札。')
    Add-InstallerTable LaunchCondition 'Condition^Description' 's255^l255' Condition @(
        'Installed OR (VersionNT64 AND NOT ALLUSERS)^请使用 64 位 Windows，按当前用户安装。')
    Add-InstallerTable Directory 'Directory^Directory_Parent^DefaultDir' 's72^S72^l255' Directory @(
        'TARGETDIR^^SourceDir','LocalAppDataFolder^TARGETDIR^.','LocalPrograms^LocalAppDataFolder^Programs',
        'StarpostDir^LocalPrograms^STARPO~1|Starpost-2.2.1','ModsDir^StarpostDir^client','ProgramMenuFolder^TARGETDIR^.')
    Add-InstallerTable Component 'Component^ComponentId^Directory_^Attributes^Condition^KeyPath' 's72^S38^s72^i2^S255^S72' Component @(
        'Launcher^{801DA87F-B25B-44FF-B7B2-A92FDF8BF2FF}^StarpostDir^260^^UserMarker',
        'Client^{0D4E1B98-DDEB-43B6-BC5B-77995F2D6A45}^ModsDir^260^^ClientMarker')
    Add-InstallerTable Registry 'Registry^Root^Key^Name^Value^Component_' 's72^i2^l255^L255^L0^s72' Registry @(
        'UserMarker^1^Software\Starpost\Launcher221^Installed^2.2.1^Launcher',
        'ClientMarker^1^Software\Starpost\Launcher221^Bundle^2.2.1^Client')
    Add-InstallerTable Feature 'Feature^Feature_Parent^Title^Description^Display^Level^Directory_^Attributes' 's38^S38^L64^L255^I2^i2^S72^i2' Feature @(
        'Main^^Starpost^群星驿站^1^1^^0')
    Add-InstallerTable FeatureComponents 'Feature_^Component_' 's38^s72' 'Feature_^Component_' @('Main^Launcher','Main^Client')
    Add-InstallerTable File 'File^Component_^FileName^FileSize^Version^Language^Attributes^Sequence' 's72^s72^l255^i4^S72^S20^I2^i2' File $files
    Add-InstallerTable Media 'DiskId^LastSequence^DiskPrompt^Cabinet^VolumeLabel^Source' 'i2^i4^L64^S255^S32^S72' DiskId @('1^5^^#files.cab^^')
    Add-InstallerTable Shortcut 'Shortcut^Directory_^Name^Component_^Target^Arguments^Description^Hotkey^Icon_^IconIndex^ShowCmd^WkDir' 's72^s72^l128^s72^s72^S255^L255^I2^S72^I2^I2^S72' Shortcut @(
        'StartShortcut^ProgramMenuFolder^STARPO~1|Starpost 群星驿站 2.2.1^Launcher^[#F1]^^群星驿站^^^^1^StarpostDir')
    $ui=@('LaunchConditions^^100','CostInitialize^^800','FileCost^^900','CostFinalize^^1000')
    $execute=$ui+@('InstallValidate^^1400','InstallInitialize^^1500','ProcessComponents^^1600','UnpublishFeatures^^1800',
        'RemoveRegistryValues^^2600','RemoveShortcuts^^3200','RemoveFiles^^3500','InstallFiles^^4000','CreateShortcuts^^4500',
        'WriteRegistryValues^^5000','RegisterUser^^6000','RegisterProduct^^6100','PublishFeatures^^6300','PublishProduct^^6400','InstallFinalize^^6600')
    Add-InstallerTable InstallExecuteSequence 'Action^Condition^Sequence' 's72^S255^I2' Action $execute
    Add-InstallerTable InstallUISequence 'Action^Condition^Sequence' 's72^S255^I2' Action ($ui+@('ExecuteAction^^1300'))
    $view=Invoke-InstallerMethod $db OpenView @('INSERT INTO _Streams (Name, Data) VALUES (?, ?)')
    $row=Invoke-InstallerMethod $installer CreateRecord @(2)
    Set-InstallerField $row StringData 1 'files.cab'
    Invoke-InstallerMethod $row SetStream @(2,"$stage\files.cab")|Out-Null
    Invoke-InstallerMethod $view Execute @($row)|Out-Null
    Invoke-InstallerMethod $view Close|Out-Null
    $summary=$db.GetType().InvokeMember('SummaryInformation','GetProperty',$null,$db,@(12))
    $properties=@{1=936;2='Installation Database';3='Starpost 2.2.1';4='Starpost';7='x64;2052';9=[guid]::NewGuid().ToString('B').ToUpperInvariant();14=200;15=10;18='Starpost Build';19=2}
    foreach($k in $properties.Keys){Set-InstallerField $summary Property $k $properties[$k]}
    Invoke-InstallerMethod $summary Persist|Out-Null
    Invoke-InstallerMethod $db Commit|Out-Null
    foreach($obj in @($summary,$view,$row,$db,$installer)){[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($obj)}
    $null=New-Item -ItemType Directory -Path '.\verify'
    & "$env:WINDIR\System32\expand.exe" '-F:*' '.\files.cab' '.\verify' | Out-Null
    if($LASTEXITCODE -ne 0){throw 'CAB verification failed'}
    for($i=0;$i -lt $parts.Count;$i++){
        if((Get-FileHash -LiteralPath ".\verify\F$($i+1)").Hash -ne (Get-FileHash -LiteralPath (Join-Path $Source $parts[$i])).Hash){throw 'MSI payload mismatch'}
    }
    [IO.File]::Move($msi,$Target)
    Get-FileHash -LiteralPath $Target -Algorithm SHA256 | Select-Object -ExpandProperty Hash
}finally{Pop-Location}
