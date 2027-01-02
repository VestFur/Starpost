[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Source,
    [Parameter(Mandatory=$true)][string]$Target,
    [string]$ProductVersion='3.6.1',
    [string]$UpgradeMax='3.6.0',
    [string]$UpgradeMin='3.4.0',
    [string]$DisplayName='Starpost 群星驿站',
    [string]$ProductCode='{3DFA0C39-3D65-4C31-B9B8-318702A2FC57}',
    [string]$UpgradeCode='{7B2E4F1A-3C6D-4E8B-9A1F-2D5C8B0E6F33}',
    [string]$RegistryKey='Software\Starpost\Local340',
    [switch]$TestIsolation
)
# MSI database generation only. This script does not run msiexec or custom actions,
# and does not create services or background tasks; the installer database owns its registry rows.
$ErrorActionPreference='Stop'
$RegistryKey=$RegistryKey.Trim().TrimStart('\').TrimEnd('\')
if($RegistryKey -notmatch '^Software\\[A-Za-z0-9_. -]+(\\[A-Za-z0-9_. -]+)*$'){throw 'RegistryKey must be a Software subkey using ASCII letters, digits, spaces, dots, underscores or hyphens.'}
$Source=(Resolve-Path -LiteralPath $Source).Path
if($ProductVersion -notmatch '^\d+(\.\d+){1,3}$'){throw 'ProductVersion must be numeric (e.g. 3.4.2)'}
$fileVersion='3.6.1.0'  # launcher executable version written to the MSI File table
$productLabel="$DisplayName $ProductVersion"
$gLauncher='{27730EA0-EEAC-427C-BACE-EDF73EF23DAA}'; $gClient='{918FF731-68C5-4537-BDE7-82C689CA456F}'; $gDataDir='{D3B7F0B2-8A14-4C9E-9D2E-5F1A6B7C8D90}'
$gDesktop='{6A3F098F-15E2-4F23-8C9A-9A10D730A101}'; $gStartup='{7A0F8EAC-0C54-4A5E-9B8A-27CFC25BB202}'; $gAssoc='{A2AB178E-BD92-4D89-9E48-4A0D6C6E3303}'
if($TestIsolation){ $gLauncher='{11111111-2222-4333-8444-AAAAAAAAAAA1}'; $gClient='{11111111-2222-4333-8444-AAAAAAAAAAA2}'; $gDataDir='{11111111-2222-4333-8444-AAAAAAAAAAA3}'; $gDesktop='{11111111-2222-4333-8444-AAAAAAAAAAA4}'; $gStartup='{11111111-2222-4333-8444-AAAAAAAAAAA5}'; $gAssoc='{11111111-2222-4333-8444-AAAAAAAAAAA6}' }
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
        $version=if($i -eq 0){$fileVersion}else{''}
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
        "ProductName^$productLabel","ProductVersion^$ProductVersion",'ProductLanguage^2052','Manufacturer^Starpost',
        "ProductCode^$ProductCode","UpgradeCode^$UpgradeCode",
        'SecureCustomProperties^INSTALLDIR;OLDPREV;OPT_DESKTOP;OPT_STARTUP;OPT_MRPACK;DATADIR','DefaultUIFont^Normal',
        'OPT_DESKTOP^0','OPT_STARTUP^0','OPT_MRPACK^0',
        'ARPNOMODIFY^1','ARPHELPLINK^https://github.com/VestFur/Starpost','ARPCOMMENTS^卸载仅移除程序，保留游戏、世界与手札。')
    Add-InstallerTable LaunchCondition 'Condition^Description' 's255^l255' Condition @(
        'Installed OR VersionNT64^请使用 64 位 Windows。')
    # Migrate earlier packages sharing this UpgradeCode, within the MSI transaction.
    Add-InstallerTable Upgrade 'UpgradeCode^VersionMin^VersionMax^Language^Attributes^Remove^ActionProperty' 's38^S20^S20^S255^i4^S255^s72' 'UpgradeCode^VersionMin^VersionMax^Language^Attributes' @(
        "$UpgradeCode^$UpgradeMin^$UpgradeMax^2052^768^^OLDPREV")
    Add-InstallerTable Directory 'Directory^Directory_Parent^DefaultDir' 's72^S72^l255' Directory @(
        'TARGETDIR^^SourceDir','LocalAppDataFolder^TARGETDIR^.','LocalPrograms^LocalAppDataFolder^Programs',
        'INSTALLDIR^LocalPrograms^SPST34~1|Starpost-Local-3.4.0','ModsDir^INSTALLDIR^client','ProgramMenuFolder^TARGETDIR^.',
        'DATADIR^LocalAppDataFolder^StarpostLocalFiles330')
    Add-InstallerTable Component 'Component^ComponentId^Directory_^Attributes^Condition^KeyPath' 's72^S38^s72^i2^S255^S72' Component @(
        ('Launcher^'+$gLauncher+'^INSTALLDIR^260^^UserMarker'),
        ('Client^'+$gClient+'^ModsDir^260^^ClientMarker'),
        ('DataDirComp^'+$gDataDir+'^TARGETDIR^260^NOT ALLUSERS^DataDir'),
        ('DesktopComp^'+$gDesktop+'^INSTALLDIR^260^OPT_DESKTOP="1"^DesktopMarker'),
        ('StartupComp^'+$gStartup+'^INSTALLDIR^260^OPT_STARTUP="1" AND NOT ALLUSERS^StartupMarker'),
        ('AssocComp^'+$gAssoc+'^INSTALLDIR^260^OPT_MRPACK="1"^AssocMarker'))
    Add-InstallerTable Registry 'Registry^Root^Key^Name^Value^Component_' 's72^i2^l255^L255^L0^s72' Registry @(
        "UserMarker^-1^$RegistryKey^Installed^$ProductVersion^Launcher",
        "ProductCode^-1^$RegistryKey^ProductCode^$ProductCode^Launcher",
        "ClientMarker^-1^$RegistryKey^Bundle^$ProductVersion^Client",
        "InstallPath^-1^$RegistryKey^InstallDir^[INSTALLDIR]^Launcher",
        "DataDir^-1^$RegistryKey^DataDir^[DATADIR]^DataDirComp",
        "DesktopMarker^-1^$RegistryKey^DesktopShortcut^1^DesktopComp",
        "StartupMarker^-1^$RegistryKey^StartupEntry^1^StartupComp",
        'StartupRun^-1^Software\Microsoft\Windows\CurrentVersion\Run^Starpost^"[INSTALLDIR]Starpost.exe" --autostart^StartupComp',
        "AssocMarker^-1^$RegistryKey^MrpackAssociation^1^AssocComp",
        'AssocExt^0^.mrpack^^Starpost.Modpack^AssocComp',
        'AssocName^0^Starpost.Modpack^^Starpost 整合包^AssocComp',
        'AssocOpen^0^Starpost.Modpack\shell\open\command^^"[INSTALLDIR]Starpost.exe" "%1"^AssocComp')
    Add-InstallerTable CreateFolder 'Directory_^Component_' 's72^s72' 'Directory_^Component_' @('DATADIR^DataDirComp')
    # AppSearch expects the Signature schema even for a raw registry value.
    Add-InstallerTable Signature 'Signature^FileName^MinVersion^MaxVersion^MinSize^MaxSize^MinDate^MaxDate^Languages' 's72^s255^S20^S20^I4^I4^I4^I4^S255' Signature @()
    Add-InstallerTable AppSearch 'Property^Signature_' 's72^s72' 'Property^Signature_' @('INSTALLDIR^OldPath','INSTALLDIR^OldPathMachine')
    Add-InstallerTable RegLocator 'Signature_^Root^Key^Name^Type' 's72^i2^s255^S255^I2' 'Signature_' @(
        "OldPath^1^$RegistryKey^InstallDir^18",
        "OldPathMachine^2^$RegistryKey^InstallDir^18")
    Add-InstallerTable Feature 'Feature^Feature_Parent^Title^Description^Display^Level^Directory_^Attributes' 's38^S38^L64^L255^I2^i2^S72^i2' Feature @(
        'Main^^Starpost^群星驿站^1^1^^0')
    Add-InstallerTable FeatureComponents 'Feature_^Component_' 's38^s72' 'Feature_^Component_' @('Main^Launcher','Main^Client','Main^DataDirComp','Main^DesktopComp','Main^StartupComp','Main^AssocComp')
    Add-InstallerTable File 'File^Component_^FileName^FileSize^Version^Language^Attributes^Sequence' 's72^s72^l255^i4^S72^S20^I2^i2' File $files
    Add-InstallerTable Media 'DiskId^LastSequence^DiskPrompt^Cabinet^VolumeLabel^Source' 'i2^i4^L64^S255^S32^S72' DiskId @('1^6^^#files.cab^^')
    Add-InstallerTable Shortcut 'Shortcut^Directory_^Name^Component_^Target^Arguments^Description^Hotkey^Icon_^IconIndex^ShowCmd^WkDir' 's72^s72^l128^s72^s72^S255^L255^I2^S72^I2^I2^S72' Shortcut @(
        "StartShortcut^ProgramMenuFolder^SPST34~1|$productLabel^Launcher^[#F1]^^群星驿站^^^^1^INSTALLDIR",
        'DesktopShortcut^DesktopFolder^Starpost 群星驿站^DesktopComp^[#F1]^^群星驿站^^^^1^INSTALLDIR')
    # Earlier 3.4 packages versioned the Start Menu shortcut label and could leave it behind.
    # Remove only that legacy 3.4 menu entry when this component is installed; keep 3.5+ labels.
    $legacyMenuPattern=if($TestIsolation){'Starpost QA350 3.4.*.lnk'}else{'Starpost 群星驿站 3.4.*.lnk'}
    Add-InstallerTable RemoveFile 'FileKey^Component_^FileName^DirProperty^InstallMode' 's72^s72^L255^s72^i2' FileKey @(
        "RemoveLegacyMenu^Launcher^$legacyMenuPattern^ProgramMenuFolder^1")
    Add-InstallerTable TextStyle 'TextStyle^FaceName^Size^Color^StyleBits' 's72^l32^i2^I4^I2' TextStyle @(
        'Normal^Microsoft YaHei UI^9^^0','Heading^Microsoft YaHei UI^12^^1')
    Add-InstallerTable Dialog 'Dialog^HCentering^VCentering^Width^Height^Attributes^Title^Control_First^Control_Default^Control_Cancel' 's72^i2^i2^i2^i2^I4^L128^s50^S50^S50' Dialog @(
        "Location^50^50^366^250^3^群星驿站 $ProductVersion 安装程序^Path^Install^Cancel")
    Add-InstallerTable Control 'Dialog_^Control^Type^X^Y^Width^Height^Attributes^Property^Text^Control_Next^Help' 's72^s50^s20^i2^i2^i2^i2^I4^S50^L0^S50^L50' 'Dialog_^Control' @(
        'Location^Heading^Text^14^10^335^19^3^^{\Heading}选择安装位置^^',
        'Location^Hint^Text^15^33^338^17^3^^选择或输入一个专用文件夹。游戏与存档会留在原处。^^',
        'Location^Drive^DirectoryCombo^15^53^216^80^196611^INSTALLDIR^^Up^',
        'Location^Up^PushButton^236^52^51^18^3^^上一级^New^',
        'Location^New^PushButton^292^52^59^18^3^^新建文件夹^Folders^',
        'Location^Folders^DirectoryList^15^75^336^83^3^INSTALLDIR^^Path^',
        'Location^Path^PathEdit^15^163^336^18^3^INSTALLDIR^^Install^',
        'Location^Note^Text^15^188^336^20^3^^默认安装到当前账户；也可在向导中选择为所有账户安装。已有的旧版程序会在确认安装后替换。^^',
        'Location^Line^Line^0^211^366^1^1^^^^',
        'Location^Install^PushButton^225^220^60^20^3^^安装(&I)^Cancel^',
        'Location^Cancel^PushButton^291^220^60^20^3^^取消^Drive^')
    Add-InstallerTable ControlEvent 'Dialog_^Control_^Event^Argument^Condition^Ordering' 's72^s50^s50^l255^S255^I2' 'Dialog_^Control_^Event^Argument^Condition' @(
        'Location^New^DirectoryListNew^{}^1^1',
        'Location^Up^DirectoryListUp^{}^1^1',
        'Location^Install^SetTargetPath^INSTALLDIR^1^1',
        'Location^Install^EndDialog^Return^1^2',
        'Location^Cancel^EndDialog^Exit^1^1')
    $ui=@('FindRelatedProducts^NOT Installed^25','AppSearch^^50','LaunchConditions^^100','CostInitialize^^800','FileCost^^900','CostFinalize^^1000')
    $execute=$ui+@('InstallValidate^^1400','InstallInitialize^^1500','RemoveExistingProducts^OLDPREV^1510','ProcessComponents^^1600','UnpublishFeatures^^1800',
        'RemoveRegistryValues^^2600','RemoveShortcuts^^3200','RemoveFiles^^3500','RemoveFolders^^3600','InstallFiles^^4000','CreateFolders^^3700','CreateShortcuts^^4500',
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
    $properties=@{1=936;2='Installation Database';3="Starpost $ProductVersion";4='Starpost';7='x64;2052';9=[guid]::NewGuid().ToString('B').ToUpperInvariant();14=200;15=10;18='Starpost Build';19=2}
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
