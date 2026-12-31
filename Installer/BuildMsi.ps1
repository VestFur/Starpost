[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Source,
    [Parameter(Mandatory=$true)][string]$Target,
    [string]$ProductVersion='3.4.2',
    [string]$UpgradeMax='3.4.1',
    [string]$ProductCode='{F4FF3185-9D1C-4BAC-AB12-F487050113AC}'
)
# MSI database generation only. No msiexec, custom actions, shell links written by us,
# system-wide registry keys, services, background tasks or live installer sessions.
$ErrorActionPreference='Stop'
$Source=(Resolve-Path -LiteralPath $Source).Path
$Target=[IO.Path]::GetFullPath($Target)
if(Test-Path -LiteralPath $Target){throw 'Preserve existing installer first.'}
$null=New-Item -ItemType Directory -Path (Split-Path -Parent $Target) -Force
$stage=Join-Path (Split-Path -Parent $Source) ('MSI-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $stage
$parts=@('Starpost.exe','release.json','client/Starpost.mrpack','client/client-v2.json','client/station.json','先读.txt')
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
function Get-PayloadHash([string]$Path) {
    $algorithm=[Security.Cryptography.SHA256]::Create()
    try {
        return [BitConverter]::ToString($algorithm.ComputeHash([IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Path).Path))).Replace('-','')
    } finally {$algorithm.Dispose()}
}
Push-Location -LiteralPath $stage
try{
    $ddf=@('.OPTION EXPLICIT','.Set CabinetNameTemplate=files.cab','.Set DiskDirectoryTemplate=.','.Set Cabinet=ON','.Set Compress=ON','.Set CompressionType=MSZIP','.Set MaxDiskSize=0')
    $files=@()
    $entries=@('Starpost.exe','RELEASE.JSO|release.json','STARPO~1.MRP|Starpost.mrpack','CLIENT~1.JSO|client-v2.json','STATION.JSO|station.json','README.TXT|先读.txt')
    for($i=0;$i -lt $parts.Count;$i++){
        $seq=$i+1
        $p=Get-Item -LiteralPath (Join-Path $Source $parts[$i])
        if(!$p.Length -or ($p.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Unexpected payload'}
        Copy-Item -LiteralPath $p.FullName -Destination ".\F$seq"
        $ddf+="F$seq"
        $group=if($i -ge 2 -and $i -le 4){'Client'}else{'Launcher'}
        $version=if($i -eq 0){'3.4.0.0'}else{''}
        $files+="F$seq^$group^$($entries[$i])^$($p.Length)^$version^^16896^$seq"
    }
    [IO.File]::WriteAllLines("$stage\files.ddf",[string[]]$ddf,[Text.Encoding]::ASCII)
    & "$env:WINDIR\System32\makecab.exe" /F files.ddf
    if($LASTEXITCODE -ne 0 -or !(Test-Path '.\files.cab')){throw 'makecab failed'}
    $installer=New-Object -ComObject WindowsInstaller.Installer
    $db=Invoke-InstallerMethod $installer 'OpenDatabase' @($msi,3)
    [IO.File]::WriteAllText("$stage\cp.idt",([Environment]::NewLine*2+'936'+[char]9+'_ForceCodepage'+[Environment]::NewLine),[Text.Encoding]::ASCII)
    Invoke-InstallerMethod $db 'Import' @($stage,'cp.idt')|Out-Null
    Add-InstallerTable Property 'Property^Value' 's72^l0' Property @(
        "ProductName^Starpost 群星驿站 3.4.0","ProductVersion^$ProductVersion",'ProductLanguage^2052','Manufacturer^Starpost',
        "ProductCode^$ProductCode",'UpgradeCode^{C5CB481D-4FC6-4B4E-ACF5-7029302D87FF}',
        'SecureCustomProperties^INSTALLDIR;OLDPREV','DefaultUIFont^Normal',
        'ARPNOMODIFY^1','ARPHELPLINK^https://github.com/VestFur/Starpost','ARPCOMMENTS^卸载仅移除程序，保留游戏、世界与手札。')
    Add-InstallerTable LaunchCondition 'Condition^Description' 's255^l255' Condition @(
        'Installed OR (VersionNT64 AND NOT ALLUSERS)^请使用 64 位 Windows，按当前账户安装。')
    # Only migrate the matching per-user 3.4.0 package, within the MSI transaction.
    Add-InstallerTable Upgrade 'UpgradeCode^VersionMin^VersionMax^Language^Attributes^Remove^ActionProperty' 's38^S20^S20^S255^i4^S255^s72' 'UpgradeCode^VersionMin^VersionMax^Language^Attributes' @(
        "{C5CB481D-4FC6-4B4E-ACF5-7029302D87FF}^3.4.0^$UpgradeMax^2052^768^^OLDPREV")
    Add-InstallerTable Directory 'Directory^Directory_Parent^DefaultDir' 's72^S72^l255' Directory @(
        'TARGETDIR^^SourceDir','LocalAppDataFolder^TARGETDIR^.','LocalPrograms^LocalAppDataFolder^Programs',
        'INSTALLDIR^LocalPrograms^SPST34~1|Starpost-Local-3.4.0','ModsDir^INSTALLDIR^client','ProgramMenuFolder^TARGETDIR^.')
    Add-InstallerTable Component 'Component^ComponentId^Directory_^Attributes^Condition^KeyPath' 's72^S38^s72^i2^S255^S72' Component @(
        'Launcher^{27730EA0-EEAC-427C-BACE-EDF73EF23DAA}^INSTALLDIR^260^^UserMarker',
        'Client^{918FF731-68C5-4537-BDE7-82C689CA456F}^ModsDir^260^^ClientMarker')
    Add-InstallerTable Registry 'Registry^Root^Key^Name^Value^Component_' 's72^i2^l255^L255^L0^s72' Registry @(
        "UserMarker^1^Software\Starpost\Local340^Installed^$ProductVersion^Launcher",
        "ClientMarker^1^Software\Starpost\Local340^Bundle^$ProductVersion^Client",
        'InstallPath^1^Software\Starpost\Local340^InstallDir^[INSTALLDIR]^Launcher')
    # AppSearch expects the Signature schema even for a raw registry value.
    Add-InstallerTable Signature 'Signature^FileName^MinVersion^MaxVersion^MinSize^MaxSize^MinDate^MaxDate^Languages' 's72^s255^S20^S20^I4^I4^I4^I4^S255' Signature @()
    Add-InstallerTable AppSearch 'Property^Signature_' 's72^s72' 'Property^Signature_' @('INSTALLDIR^OldPath')
    Add-InstallerTable RegLocator 'Signature_^Root^Key^Name^Type' 's72^i2^s255^S255^I2' 'Signature_' @(
        'OldPath^1^Software\Starpost\Local340^InstallDir^18')
    Add-InstallerTable Feature 'Feature^Feature_Parent^Title^Description^Display^Level^Directory_^Attributes' 's38^S38^L64^L255^I2^i2^S72^i2' Feature @(
        'Main^^Starpost^群星驿站^1^1^^0')
    Add-InstallerTable FeatureComponents 'Feature_^Component_' 's38^s72' 'Feature_^Component_' @('Main^Launcher','Main^Client')
    Add-InstallerTable File 'File^Component_^FileName^FileSize^Version^Language^Attributes^Sequence' 's72^s72^l255^i4^S72^S20^I2^i2' File $files
    Add-InstallerTable Media 'DiskId^LastSequence^DiskPrompt^Cabinet^VolumeLabel^Source' 'i2^i4^L64^S255^S32^S72' DiskId @('1^6^^#files.cab^^')
    Add-InstallerTable Shortcut 'Shortcut^Directory_^Name^Component_^Target^Arguments^Description^Hotkey^Icon_^IconIndex^ShowCmd^WkDir' 's72^s72^l128^s72^s72^S255^L255^I2^S72^I2^I2^S72' Shortcut @(
        'StartShortcut^ProgramMenuFolder^SPST34~1|Starpost 群星驿站 3.4.0^Launcher^[#F1]^^群星驿站^^^^1^INSTALLDIR')
    Add-InstallerTable TextStyle 'TextStyle^FaceName^Size^Color^StyleBits' 's72^l32^i2^I4^I2' TextStyle @(
        'Normal^Microsoft YaHei UI^9^^0','Heading^Microsoft YaHei UI^12^^1')
    Add-InstallerTable Dialog 'Dialog^HCentering^VCentering^Width^Height^Attributes^Title^Control_First^Control_Default^Control_Cancel' 's72^i2^i2^i2^i2^I4^L128^s50^S50^S50' Dialog @(
        'Location^50^50^366^250^3^群星驿站 3.4.0 安装程序^Path^Install^Cancel')
    Add-InstallerTable Control 'Dialog_^Control^Type^X^Y^Width^Height^Attributes^Property^Text^Control_Next^Help' 's72^s50^s20^i2^i2^i2^i2^I4^S50^L0^S50^L50' 'Dialog_^Control' @(
        'Location^Heading^Text^14^10^335^19^3^^{\Heading}选择安装位置^^',
        'Location^Hint^Text^15^33^338^17^3^^选择或输入一个专用文件夹。游戏与存档会留在原处。^^',
        'Location^Drive^DirectoryCombo^15^53^216^80^196611^INSTALLDIR^^Up^',
        'Location^Up^PushButton^236^52^51^18^3^^上一级^New^',
        'Location^New^PushButton^292^52^59^18^3^^新建文件夹^Folders^',
        'Location^Folders^DirectoryList^15^75^336^83^3^INSTALLDIR^^Path^',
        'Location^Path^PathEdit^15^163^336^18^3^INSTALLDIR^^Install^',
        'Location^Note^Text^15^188^336^20^3^^仅安装到当前账户。已有的 3.4.0 程序会在确认安装后替换。^^',
        'Location^Line^Line^0^211^366^1^1^^^^',
        'Location^Install^PushButton^225^220^60^20^3^^安装(&I)^Cancel^',
        'Location^Cancel^PushButton^291^220^60^20^3^^取消^Drive^')
    Add-InstallerTable ControlEvent 'Dialog_^Control_^Event^Argument^Condition^Ordering' 's72^s50^s50^l255^S255^I2' 'Dialog_^Control_^Event^Argument^Condition' @(
        'Location^New^DirectoryListNew^{}^1^1',
        'Location^Up^DirectoryListUp^{}^1^1',
        'Location^Install^SetTargetPath^INSTALLDIR^1^1',
        'Location^Install^EndDialog^Return^1^2',
        'Location^Cancel^EndDialog^Exit^1^1')
    $ui=@('FindRelatedProducts^NOT Installed^25','AppSearch^Installed^50','LaunchConditions^^100','CostInitialize^^800','FileCost^^900','CostFinalize^^1000')
    $execute=$ui+@('InstallValidate^^1400','InstallInitialize^^1500','RemoveExistingProducts^OLDPREV^1510','ProcessComponents^^1600','UnpublishFeatures^^1800',
        'RemoveRegistryValues^^2600','RemoveShortcuts^^3200','RemoveFiles^^3500','InstallFiles^^4000','CreateShortcuts^^4500',
        'WriteRegistryValues^^5000','RegisterUser^^6000','RegisterProduct^^6100','PublishFeatures^^6300','PublishProduct^^6400','InstallFinalize^^6600')
    Add-InstallerTable InstallExecuteSequence 'Action^Condition^Sequence' 's72^S255^I2' Action $execute
    Add-InstallerTable AdminExecuteSequence 'Action^Condition^Sequence' 's72^S255^I2' Action @('CostInitialize^^800','FileCost^^900','CostFinalize^^1000','InstallValidate^^1400','InstallInitialize^^1500','InstallAdminPackage^^4000','InstallFinalize^^6600')
    Add-InstallerTable InstallUISequence 'Action^Condition^Sequence' 's72^S255^I2' Action ($ui+@('Location^NOT Installed AND UILevel = 5^1100','ExecuteAction^^1300'))
    $view=Invoke-InstallerMethod $db OpenView @('INSERT INTO _Streams (Name, Data) VALUES (?, ?)')
    $row=Invoke-InstallerMethod $installer CreateRecord @(2)
    Set-InstallerField $row StringData 1 'files.cab'
    Invoke-InstallerMethod $row SetStream @(2,"$stage\files.cab")|Out-Null
    Invoke-InstallerMethod $view Execute @($row)|Out-Null
    Invoke-InstallerMethod $view Close|Out-Null
    $summary=$db.GetType().InvokeMember('SummaryInformation','GetProperty',$null,$db,@(12))
    $properties=@{1=936;2='Installation Database';3='Starpost 3.4.0';4='Starpost';7='x64;2052';9=[guid]::NewGuid().ToString('B').ToUpperInvariant();14=200;15=10;18='Starpost Build';19=2}
    foreach($k in $properties.Keys){Set-InstallerField $summary Property $k $properties[$k]}
    Invoke-InstallerMethod $summary Persist|Out-Null
    Invoke-InstallerMethod $db Commit|Out-Null
    foreach($obj in @($summary,$view,$row,$db,$installer)){[void][Runtime.InteropServices.Marshal]::FinalReleaseComObject($obj)}
    $null=New-Item -ItemType Directory -Path '.\verify'
    & "$env:WINDIR\System32\expand.exe" '-F:*' '.\files.cab' '.\verify' | Out-Null
    if($LASTEXITCODE -ne 0){throw 'CAB verification failed'}
    for($i=0;$i -lt $parts.Count;$i++){
        if((Get-PayloadHash ".\verify\F$($i+1)") -ne (Get-PayloadHash (Join-Path $Source $parts[$i]))){throw 'MSI payload mismatch'}
    }
    [IO.File]::Move($msi,$Target)
    Get-PayloadHash $Target
}finally{Pop-Location}
