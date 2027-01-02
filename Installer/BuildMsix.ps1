#requires -Version 5.1
<#
.SYNOPSIS
  Builds, validates and signs the Starpost MSIX isolation prototype (NOT a production package).

.DESCRIPTION
  Input: a Starpost portable payload directory (for example the extracted official
  Starpost-3.7.0-win-x64.zip). The directory is copied into a staging folder, the manifest is
  rendered from Installer/Msix/AppxManifest.template.xml, the generated logo PNGs are copied to
  Assets\, and the result is packed with the Windows SDK makeappx.exe. The package is then
  signed with signtool.exe using the supplied certificate (normally the throw-away test
  certificate). build.log, structural manifest checks, unpack round-trip hash comparison,
  package entry listing, signature verification output, payload file hashes and a machine
  readable build metadata JSON are written to -OutputDir.

  The default identity and publisher are placeholders and the default certificate is a test
  certificate. This script does not install the package, trust any certificate, upload anything
  or touch any existing Starpost installation or data.

.PARAMETER PayloadDir
  Directory containing the portable Starpost payload (Starpost.exe, release.json, client\...).
  It must not contain AppxManifest.xml, *.msi, *.pfx, *.cer, *.p7x or Setup.exe.

.PARAMETER OutputDir
  Directory receiving the .msix, logs, build metadata and optionally the .appinstaller.

.PARAMETER Version
  4-part package version. Defaults to '<release.json version>.0' (3.7.0 -> 3.7.0.0).

.PARAMETER CertificatePfx / CertificatePassword
  PFX with a code-signing certificate and its password. For the prototype this is the throw-away
  test certificate under team/msix/test-only/.

.PARAMETER CertificateThumbprint
  Alternative to the PFX: a certificate thumbprint in Cert:\CurrentUser\My.

.PARAMETER NoSign
  Build an unsigned package for inspection only. Unsigned packages cannot be installed.

.PARAMETER AllowUntrustedSigner
  Test-only: continue when signtool verify /pa fails because the certificate chain is not yet
  trusted. The install step must separately prove trust. Never use for production builds.

.PARAMETER AppInstallerUri / MsixUri
  Optional https URLs used to render the .appinstaller template. Both are required together.
  The URLs are NOT fetched, hosted or validated by this script.

.PARAMETER SdkBin
  Optional Windows Kits 10 x64 bin directory; auto-detected (highest version) when omitted.

.NOTES
  PowerShell 5.1 compatible; source is ASCII with a UTF-8 BOM.  makeappx validate is not present
  in SDK 10.0.19041.0; packing still runs semantic validation because /nv is never passed.
  Fallback verification: manifest structural checks + unpack round-trip SHA-256 comparison.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$PayloadDir,
    [Parameter(Mandatory = $true)][string]$OutputDir,
    [string]$PackageName = 'Starpost.Isolation.Prototype',
    [string]$Publisher = 'CN=Starpost MSIX Test',
    [string]$DisplayName = 'Starpost Isolation Prototype',
    [string]$PublisherDisplayName = 'Starpost MSIX Test',
    [string]$Version = '',
    [string]$CertificatePfx = '',
    [string]$CertificatePassword = '',
    [string]$CertificateThumbprint = '',
    [string]$TimestampUrl = '',
    [string]$AppInstallerUri = '',
    [string]$MsixUri = '',
    [string]$AssetsDir = '',
    [string]$SdkBin = '',
    [switch]$NoSign,
    [switch]$AllowUntrustedSigner,
    [switch]$Force,
    [switch]$KeepStaging
)

$ErrorActionPreference = 'Stop'
$script:Utf8NoBom = New-Object System.Text.UTF8Encoding($false)
$script:LogPath = $null

function Write-BuildLog {
    param([string]$Message, [ValidateSet('INFO','WARN','ERROR','PASS')][string]$Level = 'INFO')
    $line = '[{0}] {1,-5} {2}' -f (Get-Date).ToString('yyyy-MM-dd HH:mm:ss'), $Level, $Message
    if ($script:LogPath) {
        [IO.File]::AppendAllText($script:LogPath, $line + "`r`n", $script:Utf8NoBom)
    }
    Write-Host $line
}

function Invoke-NativeTool {
    param([string]$Exe, [string[]]$Arguments, [string]$Label)
    $previous = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        $captured = @(& $Exe @Arguments 2>&1 | ForEach-Object { [string]$_ })
        $exitCode = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $previous
    }
    Write-BuildLog ("{0} -> exit {1}" -f $Label, $exitCode)
    foreach ($item in $captured) { Write-BuildLog ('  | ' + $item) }
    return [pscustomobject]@{ ExitCode = $exitCode; Lines = $captured }
}

function Get-SdkToolPath {
    param([string]$ToolName, [string]$PreferredBin)
    if ($PreferredBin) {
        $explicit = Join-Path $PreferredBin $ToolName
        if (Test-Path -LiteralPath $explicit -PathType Leaf) { return $explicit }
        throw "SDK tool not found in -SdkBin: $explicit"
    }
    $roots = New-Object System.Collections.Generic.List[string]
    if (${env:ProgramFiles(x86)}) { $roots.Add((Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin')) }
    if ($env:ProgramFiles) { $roots.Add((Join-Path $env:ProgramFiles 'Windows Kits\10\bin')) }
    foreach ($root in $roots) {
        if (-not (Test-Path -LiteralPath $root -PathType Container)) { continue }
        $versionDirs = @()
        foreach ($d in (Get-ChildItem -LiteralPath $root -Directory -ErrorAction SilentlyContinue)) {
            $parsed = [version]'0.0.0.0'
            if ([version]::TryParse($d.Name, [ref]$parsed)) {
                $versionDirs += [pscustomobject]@{ Path = $d.FullName; Version = $parsed }
            }
        }
        foreach ($vd in ($versionDirs | Sort-Object -Property Version -Descending)) {
            $candidate = Join-Path $vd.Path ('x64\' + $ToolName)
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
        }
    }
    throw "Windows SDK tool not found: $ToolName (looked under Windows Kits\10\bin\*\x64). Pass -SdkBin."
}

function Get-TreeHashMap {
    param([string]$Root)
    $fullRoot = [IO.Path]::GetFullPath($Root).TrimEnd('\')
    $map = @{}
    foreach ($f in @(Get-ChildItem -LiteralPath $fullRoot -Recurse -File -Force)) {
        $rel = $f.FullName.Substring($fullRoot.Length).TrimStart('\')
        $hash = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash.ToUpperInvariant()
        $map[$rel] = [pscustomobject]@{ Bytes = $f.Length; Sha256 = $hash }
    }
    return $map
}

function Add-Check {
    param($Condition, [string]$Description, $PassList, $FailList)
    if ($Condition) { [void]$PassList.Add('PASS ' + $Description) }
    else { [void]$FailList.Add('FAIL ' + $Description) }
}

function Test-StageManifest {
    param(
        [string]$ManifestText,
        [string]$StageRoot,
        [string]$ExpectedName,
        [string]$ExpectedPublisher,
        [string]$ExpectedVersion,
        [string]$ExpectedDisplayName
    )
    $passes = New-Object System.Collections.Generic.List[string]
    $failures = New-Object System.Collections.Generic.List[string]
    $doc = New-Object System.Xml.XmlDocument
    $doc.PreserveWhitespace = $true
    try { $doc.LoadXml($ManifestText) } catch {
        Add-Check $false ('Manifest is well-formed XML: ' + $_.Exception.Message) $passes $failures
        return [pscustomobject]@{ Passes = $passes; Failures = $failures }
    }
    Add-Check $true 'Manifest is well-formed XML' $passes $failures
    $ns = New-Object System.Xml.XmlNamespaceManager($doc.NameTable)
    $ns.AddNamespace('p', 'http://schemas.microsoft.com/appx/manifest/foundation/windows10')
    $ns.AddNamespace('uap', 'http://schemas.microsoft.com/appx/manifest/uap/windows10')
    $ns.AddNamespace('uap10', 'http://schemas.microsoft.com/appx/manifest/uap/windows10/10')
    $ns.AddNamespace('desktop', 'http://schemas.microsoft.com/appx/manifest/desktop/windows10')
    $ns.AddNamespace('desktop6', 'http://schemas.microsoft.com/appx/manifest/desktop/windows10/6')
    $ns.AddNamespace('rescap', 'http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities')
    $uap10Ns = 'http://schemas.microsoft.com/appx/manifest/uap/windows10/10'
    $foundationNs = 'http://schemas.microsoft.com/appx/manifest/foundation/windows10'
    Add-Check ($doc.DocumentElement.LocalName -eq 'Package' -and $doc.DocumentElement.NamespaceURI -eq $foundationNs) 'Root element is foundation Package' $passes $failures
    Add-Check (-not ($ManifestText -match 'xmlns:virtualization=')) 'No virtualization: namespace mixed with desktop6 settings' $passes $failures
    $identity = $doc.SelectSingleNode('/p:Package/p:Identity', $ns)
    Add-Check ($null -ne $identity) 'Package/Identity exists' $passes $failures
    if ($identity) {
        Add-Check ($identity.GetAttribute('Name') -ceq $ExpectedName) ('Identity Name == ' + $ExpectedName) $passes $failures
        Add-Check ($identity.GetAttribute('Publisher') -ceq $ExpectedPublisher) ('Identity Publisher == certificate subject ' + $ExpectedPublisher) $passes $failures
        Add-Check ($identity.GetAttribute('Version') -ceq $ExpectedVersion) ('Identity Version == ' + $ExpectedVersion) $passes $failures
        Add-Check ($identity.GetAttribute('ProcessorArchitecture') -eq 'x64') 'Identity ProcessorArchitecture == x64' $passes $failures
    }
    $props = $doc.SelectSingleNode('/p:Package/p:Properties', $ns)
    Add-Check ($null -ne $props) 'Package/Properties exists' $passes $failures
    if ($props) {
        $dn = $props.SelectSingleNode('p:DisplayName', $ns)
        Add-Check ($dn -and ($dn.InnerText -ceq $ExpectedDisplayName)) ('Properties/DisplayName == ' + $ExpectedDisplayName) $passes $failures
        $logoNode = $props.SelectSingleNode('p:Logo', $ns)
        $logoSrc = if ($logoNode) { $logoNode.InnerText.Trim() } else { '' }
        Add-Check ([bool]$logoSrc -and (Test-Path -LiteralPath (Join-Path $StageRoot $logoSrc) -PathType Leaf)) ('Properties/Logo file exists: ' + $logoSrc) $passes $failures
        $fsv = $props.SelectSingleNode('desktop6:FileSystemWriteVirtualization', $ns)
        Add-Check ($fsv -and ($fsv.InnerText.Trim() -eq 'disabled')) 'desktop6:FileSystemWriteVirtualization == disabled' $passes $failures
        $regv = $props.SelectSingleNode('desktop6:RegistryWriteVirtualization', $ns)
        Add-Check ($regv -and ($regv.InnerText.Trim() -eq 'disabled')) 'desktop6:RegistryWriteVirtualization == disabled' $passes $failures
    }
    $tdf = $doc.SelectSingleNode('/p:Package/p:Dependencies/p:TargetDeviceFamily', $ns)
    Add-Check ($null -ne $tdf) 'Dependencies/TargetDeviceFamily exists' $passes $failures
    if ($tdf) {
        Add-Check ($tdf.GetAttribute('Name') -eq 'Windows.Desktop') 'TargetDeviceFamily Name == Windows.Desktop' $passes $failures
        Add-Check ($tdf.GetAttribute('MinVersion') -eq '10.0.19041.0') 'TargetDeviceFamily MinVersion == 10.0.19041.0' $passes $failures
    }
    $app = $doc.SelectSingleNode('/p:Package/p:Applications/p:Application', $ns)
    Add-Check ($null -ne $app) 'Applications/Application exists' $passes $failures
    if ($app) {
        Add-Check ($app.GetAttribute('Executable') -ceq 'Starpost.exe') 'Application Executable == Starpost.exe' $passes $failures
        Add-Check ($app.GetAttribute('EntryPoint') -ceq 'Windows.FullTrustApplication') 'Application EntryPoint == Windows.FullTrustApplication' $passes $failures
        Add-Check ($app.GetAttribute('RuntimeBehavior', $uap10Ns) -ceq 'packagedClassicApp') 'uap10:RuntimeBehavior == packagedClassicApp' $passes $failures
        Add-Check ($app.GetAttribute('TrustLevel', $uap10Ns) -ceq 'mediumIL') 'uap10:TrustLevel == mediumIL' $passes $failures
        Add-Check (Test-Path -LiteralPath (Join-Path $StageRoot 'Starpost.exe') -PathType Leaf) 'Starpost.exe present in staging root' $passes $failures
        $ve = $app.SelectSingleNode('uap:VisualElements', $ns)
        Add-Check ($null -ne $ve) 'uap:VisualElements exists' $passes $failures
        if ($ve) {
            Add-Check ($ve.GetAttribute('DisplayName') -ceq $ExpectedDisplayName) 'VisualElements DisplayName matches' $passes $failures
            Add-Check ($ve.GetAttribute('BackgroundColor') -eq '#0B1730') 'VisualElements BackgroundColor == #0B1730' $passes $failures
            foreach ($attr in @('Square150x150Logo','Square44x44Logo')) {
                $rel = $ve.GetAttribute($attr)
                Add-Check ([bool]$rel -and (Test-Path -LiteralPath (Join-Path $StageRoot $rel) -PathType Leaf)) ("VisualElements $attr exists: $rel") $passes $failures
            }
            $tile = $ve.SelectSingleNode('uap:DefaultTile', $ns)
            if ($tile) {
                foreach ($attr in @('Wide310x150Logo','Square310x310Logo')) {
                    $rel = $tile.GetAttribute($attr)
                    Add-Check ([bool]$rel -and (Test-Path -LiteralPath (Join-Path $StageRoot $rel) -PathType Leaf)) ("uap:DefaultTile $attr exists: $rel") $passes $failures
                }
            } else { Add-Check $false 'uap:DefaultTile exists' $passes $failures }
            $splash = $ve.SelectSingleNode('uap:SplashScreen', $ns)
            if ($splash) {
                $rel = $splash.GetAttribute('Image')
                Add-Check ([bool]$rel -and (Test-Path -LiteralPath (Join-Path $StageRoot $rel) -PathType Leaf)) ("uap:SplashScreen Image exists: $rel") $passes $failures
            } else { Add-Check $false 'uap:SplashScreen exists' $passes $failures }
        }
        $startupExt = $app.SelectSingleNode("p:Extensions/desktop:Extension[@Category='windows.startupTask']", $ns)
        Add-Check ($null -ne $startupExt) 'desktop:Extension windows.startupTask exists' $passes $failures
        if ($startupExt) {
            Add-Check ($startupExt.GetAttribute('Executable') -ceq 'Starpost.exe') 'startupTask Executable == Starpost.exe' $passes $failures
            $st = $startupExt.SelectSingleNode('desktop:StartupTask', $ns)
            if ($st) {
                Add-Check ($st.GetAttribute('TaskId') -eq 'StarpostStartup') 'StartupTask TaskId == StarpostStartup' $passes $failures
                Add-Check ($st.GetAttribute('Enabled') -eq 'false') 'StartupTask Enabled == false (opt-in)' $passes $failures
                Add-Check ([bool]$st.GetAttribute('DisplayName')) 'StartupTask DisplayName is present' $passes $failures
            } else { Add-Check $false 'desktop:StartupTask element exists' $passes $failures }
        }
        $ftaExt = $app.SelectSingleNode("p:Extensions/uap:Extension[@Category='windows.fileTypeAssociation']", $ns)
        Add-Check ($null -ne $ftaExt) 'uap:Extension windows.fileTypeAssociation exists' $passes $failures
        if ($ftaExt) {
            $fta = $ftaExt.SelectSingleNode('uap:FileTypeAssociation', $ns)
            if ($fta) {
                Add-Check ($fta.GetAttribute('Name') -eq 'starpostmrpack') 'FileTypeAssociation Name == starpostmrpack' $passes $failures
                $ftNode = $fta.SelectSingleNode('uap:SupportedFileTypes/uap:FileType', $ns)
                Add-Check ($ftNode -and ($ftNode.InnerText.Trim() -eq '.mrpack')) 'SupportedFileTypes contains .mrpack' $passes $failures
                $ftaLogo = $fta.SelectSingleNode('uap:Logo', $ns)
                $ftaLogoSrc = if ($ftaLogo) { $ftaLogo.InnerText.Trim() } else { '' }
                Add-Check ([bool]$ftaLogoSrc -and (Test-Path -LiteralPath (Join-Path $StageRoot $ftaLogoSrc) -PathType Leaf)) ("FileTypeAssociation Logo exists: $ftaLogoSrc") $passes $failures
            } else { Add-Check $false 'uap:FileTypeAssociation exists' $passes $failures }
        }
    }
    Add-Check ($null -ne $doc.SelectSingleNode("/p:Package/p:Capabilities/rescap:Capability[@Name='runFullTrust']", $ns)) 'Capability runFullTrust declared' $passes $failures
    Add-Check ($null -ne $doc.SelectSingleNode("/p:Package/p:Capabilities/rescap:Capability[@Name='unvirtualizedResources']", $ns)) 'Capability unvirtualizedResources declared' $passes $failures
    return [pscustomobject]@{ Passes = $passes; Failures = $failures }
}

$exitCode = 0
$workDir = $null
$finalMsixPath = $null
$signer = $null
try {
    $runStamp = (Get-Date).ToString('yyyyMMdd-HHmmss') + '-' + ([guid]::NewGuid().ToString('N').Substring(0, 8))
    $outputFull = [IO.Path]::GetFullPath($OutputDir)
    if (-not (Test-Path -LiteralPath $outputFull -PathType Container)) { [void](New-Item -ItemType Directory -Path $outputFull -Force) }
    $script:LogPath = Join-Path $outputFull 'build.log'
    Write-BuildLog ('=== BuildMsix start run=' + $runStamp + ' host=' + $env:COMPUTERNAME + ' ps=' + $PSVersionTable.PSVersion.ToString() + ' ===')
    Write-BuildLog ("PayloadDir={0} OutputDir={1} PackageName={2} Force={3} NoSign={4}" -f $PayloadDir, $outputFull, $PackageName, [bool]$Force, [bool]$NoSign)

    $payloadFull = [IO.Path]::GetFullPath($PayloadDir)
    if (-not (Test-Path -LiteralPath $payloadFull -PathType Container)) { throw "PayloadDir not found: $payloadFull" }
    if ($PackageName -notmatch '^[A-Za-z0-9][A-Za-z0-9.\-]{2,49}$') { throw "PackageName must match ^[A-Za-z0-9][A-Za-z0-9.\-]{2,49}$ (got '$PackageName')" }
    if (-not $Publisher) { throw 'Publisher must not be empty' }
    $requiredPayload = @('Starpost.exe', 'release.json', 'client\Starpost.mrpack', 'client\client-v2.json', 'client\station.json')
    foreach ($rel in $requiredPayload) {
        if (-not (Test-Path -LiteralPath (Join-Path $payloadFull $rel) -PathType Leaf)) { throw "Payload is missing required file: $rel" }
    }
    if (Test-Path -LiteralPath (Join-Path $payloadFull 'AppxManifest.xml')) { throw 'Payload must not already contain AppxManifest.xml' }
    if (Test-Path -LiteralPath (Join-Path $payloadFull 'AppxSignature.p7x')) { throw 'Payload must not contain AppxSignature.p7x' }
    $forbidden = @(Get-ChildItem -LiteralPath $payloadFull -Recurse -File -Force | Where-Object { $_.Extension -in @('.msi', '.pfx', '.cer', '.p7x') -or $_.Name -in @('Setup.exe', 'StarpostSetup.exe') })
    if ($forbidden.Count -gt 0) {
        $names = @($forbidden | ForEach-Object { $_.FullName.Substring($payloadFull.Length).TrimStart('\') }) -join ', '
        throw "Payload contains installer or certificate material that must not be packaged: $names"
    }

    $release = $null
    try { $release = [IO.File]::ReadAllText((Join-Path $payloadFull 'release.json'), [Text.Encoding]::UTF8) | ConvertFrom-Json }
    catch { throw "release.json is not valid JSON: $($_.Exception.Message)" }
    $releaseVersion = [string]$release.version
    if (-not $Version) {
        if ($releaseVersion -notmatch '^\d+\.\d+\.\d+$') { throw "release.json version '$releaseVersion' cannot be expanded to 4 parts; pass -Version explicitly" }
        $Version = $releaseVersion + '.0'
    }
    if ($Version -notmatch '^\d{1,5}\.\d{1,5}\.\d{1,5}\.\d{1,5}$') { throw "Version must be four dot-separated integers 0-65535 (got '$Version')" }
    foreach ($part in $Version.Split('.')) { if ([int]$part -gt 65535) { throw "Version component exceeds 65535: $Version" } }
    if ($releaseVersion -and -not $Version.StartsWith($releaseVersion + '.', [StringComparison]::Ordinal)) { throw "Package Version '$Version' must start with release.json version '$releaseVersion.'" }
    Write-BuildLog ("Release: version={0} clientVersion={1} manifestVersion={2}" -f $releaseVersion, $release.clientVersion, $Version)

    $pfxFull = $null
    $signingMode = 'none'
    if (-not $NoSign) {
        if ($CertificatePfx) {
            if (-not $CertificatePassword) { throw '-CertificatePassword is required with -CertificatePfx' }
            $pfxFull = [IO.Path]::GetFullPath($CertificatePfx)
            if (-not (Test-Path -LiteralPath $pfxFull -PathType Leaf)) { throw "CertificatePfx not found: $pfxFull" }
            try { $signer = [System.Security.Cryptography.X509Certificates.X509Certificate2]::new($pfxFull, $CertificatePassword) }
            catch { throw "Cannot load certificate PFX: $($_.Exception.Message)" }
            $signingMode = 'pfx'
        } elseif ($CertificateThumbprint) {
            $certPath = 'Cert:\CurrentUser\My\' + $CertificateThumbprint
            if (-not (Test-Path -LiteralPath $certPath)) { throw "Certificate thumbprint not found in CurrentUser\My: $CertificateThumbprint" }
            $signer = Get-Item -LiteralPath $certPath
            $signingMode = 'thumbprint'
        } else {
            throw 'A signing certificate is required: pass -CertificatePfx (+ -CertificatePassword) or -CertificateThumbprint, or -NoSign for an unsigned inspection build.'
        }
        if ($signer.Subject -cne $Publisher) { throw "Publisher '$Publisher' must exactly equal the certificate subject '$($signer.Subject)'." }
        if (-not $signer.HasPrivateKey) { throw 'Signing certificate has no private key' }
        $now = Get-Date
        if ($now -lt $signer.NotBefore -or $now -gt $signer.NotAfter) { throw "Signing certificate is outside its validity window ($($signer.NotBefore.ToString('o')) .. $($signer.NotAfter.ToString('o')))" }
        Write-BuildLog ("Signer: subject='{0}' thumbprint={1} notBefore={2} notAfter={3} mode={4}" -f $signer.Subject, $signer.Thumbprint, $signer.NotBefore.ToString('o'), $signer.NotAfter.ToString('o'), $signingMode)
    } else { Write-BuildLog 'NoSign specified: package will be unsigned and NOT installable' 'WARN' }

    if (-not $AssetsDir) { $AssetsDir = Join-Path $PSScriptRoot 'Msix\Assets' }
    $assetsFull = [IO.Path]::GetFullPath($AssetsDir)
    $assetNames = @('StoreLogo.png', 'Square44x44Logo.png', 'Square150x150Logo.png', 'Square310x310Logo.png', 'Wide310x150Logo.png', 'SplashScreen.png')
    foreach ($a in $assetNames) {
        if (-not (Test-Path -LiteralPath (Join-Path $assetsFull $a) -PathType Leaf)) { throw "Missing logo asset: $a (run Installer\Msix\make_assets.py)" }
    }
    $manifestTemplatePath = Join-Path $PSScriptRoot 'Msix\AppxManifest.template.xml'
    if (-not (Test-Path -LiteralPath $manifestTemplatePath -PathType Leaf)) { throw "Manifest template not found: $manifestTemplatePath" }
    $aiTemplatePath = Join-Path $PSScriptRoot 'Msix\Starpost.appinstaller.template.xml'

    $makeappx = Get-SdkToolPath -ToolName 'makeappx.exe' -PreferredBin $SdkBin
    $sdkBinDir = Split-Path -Parent $makeappx
    $signtool = $null
    if (-not $NoSign) { $signtool = Get-SdkToolPath -ToolName 'signtool.exe' -PreferredBin $SdkBin }
    $makeappxVersion = (Get-Item -LiteralPath $makeappx).VersionInfo.FileVersion
    Write-BuildLog ("makeappx: {0} ({1})" -f $makeappx, $makeappxVersion)
    if ($signtool) { Write-BuildLog ("signtool: {0}" -f $signtool) }

    $msixFileName = $PackageName + '_' + $Version + '_x64.msix'
    $msixPath = Join-Path $outputFull $msixFileName
    if ((Test-Path -LiteralPath $msixPath) -and -not $Force) { throw "Output already exists (use -Force to overwrite): $msixPath" }

    $workDir = Join-Path $outputFull ('_work\' + $runStamp)
    $stage = Join-Path $workDir 'stage'
    [void](New-Item -ItemType Directory -Path $stage -Force)
    foreach ($item in @(Get-ChildItem -LiteralPath $payloadFull -Force)) {
        Copy-Item -LiteralPath $item.FullName -Destination $stage -Recurse -Force
    }
    $stageAssets = Join-Path $stage 'Assets'
    if (-not (Test-Path -LiteralPath $stageAssets -PathType Container)) { [void](New-Item -ItemType Directory -Path $stageAssets -Force) }
    foreach ($a in $assetNames) { Copy-Item -LiteralPath (Join-Path $assetsFull $a) -Destination (Join-Path $stageAssets $a) -Force }

    $templateText = [IO.File]::ReadAllText($manifestTemplatePath, [Text.Encoding]::UTF8)
    $manifestText = $templateText.Replace('__IDENTITY_NAME__', [System.Security.SecurityElement]::Escape($PackageName)).Replace('__PUBLISHER__', [System.Security.SecurityElement]::Escape($Publisher)).Replace('__VERSION__', [System.Security.SecurityElement]::Escape($Version)).Replace('__DISPLAY_NAME__', [System.Security.SecurityElement]::Escape($DisplayName)).Replace('__PUBLISHER_DISPLAY_NAME__', [System.Security.SecurityElement]::Escape($PublisherDisplayName))
    $leftovers = @([regex]::Matches($manifestText, '__[A-Z0-9_]+__') | ForEach-Object { $_.Value } | Select-Object -Unique)
    if ($leftovers.Count -gt 0) { throw ('Unreplaced manifest tokens: ' + ($leftovers -join ', ')) }
    $manifestXmlPath = Join-Path $stage 'AppxManifest.xml'
    [IO.File]::WriteAllText($manifestXmlPath, $manifestText, $script:Utf8NoBom)

    $validationResult = Test-StageManifest -ManifestText $manifestText -StageRoot $stage -ExpectedName $PackageName -ExpectedPublisher $Publisher -ExpectedVersion $Version -ExpectedDisplayName $DisplayName
    $validationLines = New-Object System.Collections.Generic.List[string]
    foreach ($line in $validationResult.Passes) { $validationLines.Add($line) }
    foreach ($line in $validationResult.Failures) { $validationLines.Add($line) }
    if ($validationResult.Failures.Count -eq 0) { $validationSummary = "RESULT: PASS ({0} checks, 0 failures)" -f $validationResult.Passes.Count }
    else { $validationSummary = "RESULT: FAIL ({0} checks, {1} failures)" -f $validationResult.Passes.Count, $validationResult.Failures.Count }
    $validationLines.Add($validationSummary)
    [IO.File]::WriteAllLines((Join-Path $outputFull 'manifest-validation.txt'), $validationLines.ToArray(), $script:Utf8NoBom)
    Write-BuildLog ('Manifest structural validation: ' + $validationSummary)
    if ($validationResult.Failures.Count -gt 0) {
        foreach ($f in $validationResult.Failures) { Write-BuildLog $f 'ERROR' }
        throw 'Manifest structural validation failed (see manifest-validation.txt)'
    }

    $payloadMap = Get-TreeHashMap -Root $payloadFull
    $payloadLines = @()
    foreach ($key in ($payloadMap.Keys | Sort-Object)) {
        $entry = $payloadMap[$key]
        $payloadLines += ("{0}  {1,10}  {2}" -f $entry.Sha256, $entry.Bytes, $key)
    }
    [IO.File]::WriteAllLines((Join-Path $outputFull 'payload-files.txt'), [string[]]$payloadLines, $script:Utf8NoBom)
    Write-BuildLog ("Payload files: {0}" -f $payloadMap.Count)

    if (Test-Path -LiteralPath $msixPath) { Remove-Item -LiteralPath $msixPath -Force }
    $pack = Invoke-NativeTool -Exe $makeappx -Arguments @('pack', '/d', $stage, '/p', $msixPath, '/o', '/h', 'SHA256') -Label 'makeappx pack (semantic validation enabled)'
    if ($pack.ExitCode -ne 0 -or -not (Test-Path -LiteralPath $msixPath -PathType Leaf)) { throw "makeappx pack failed with exit code $($pack.ExitCode)" }
    Write-BuildLog ("Packed: {0} ({1} bytes)" -f $msixPath, (Get-Item -LiteralPath $msixPath).Length)

    $helpPrevious = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try { $helpRaw = @(& $makeappx /? 2>&1 | ForEach-Object { [string]$_ }) } finally { $ErrorActionPreference = $helpPrevious }
    $hasValidate = (($helpRaw -join "`n") -match '(?m)^\s*validate\b')
    $makeappxValidateStatus = 'unavailable'
    if ($hasValidate) {
        $validateRun = Invoke-NativeTool -Exe $makeappx -Arguments @('validate', '/p', $msixPath) -Label 'makeappx validate'
        if ($validateRun.ExitCode -ne 0) { throw "makeappx validate failed (exit $($validateRun.ExitCode))" }
        $makeappxValidateStatus = 'passed'
    } else {
        Write-BuildLog 'makeappx validate: NOT AVAILABLE in this SDK build. makeappx pack performs semantic validation (no /nv passed). Fallback: manifest structural checks + unpack round-trip SHA-256 comparison + install test.' 'WARN'
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($msixPath)
    try { $entryNames = @($zip.Entries | ForEach-Object { $_.FullName }) } finally { $zip.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $outputFull 'package-entries.txt'), [string[]]@($entryNames | Sort-Object), $script:Utf8NoBom)
    $entrySet = @{}
    foreach ($n in $entryNames) { $entrySet[($n -replace '/', '\')] = $true }
    foreach ($must in @('AppxManifest.xml', 'AppxBlockMap.xml', '[Content_Types].xml')) {
        if (-not $entrySet.ContainsKey($must)) { throw "Packed MSIX is missing required entry: $must" }
    }
    if ($entrySet.ContainsKey('AppxSignature.p7x')) { throw 'Freshly packed unsigned MSIX unexpectedly contains AppxSignature.p7x' }

    $unpackDir = Join-Path $workDir 'unpack'
    [void](New-Item -ItemType Directory -Path $unpackDir -Force)
    $unpack = Invoke-NativeTool -Exe $makeappx -Arguments @('unpack', '/p', $msixPath, '/d', $unpackDir) -Label 'makeappx unpack (verification round-trip)'
    if ($unpack.ExitCode -ne 0) { throw "makeappx unpack failed (exit $($unpack.ExitCode))" }
    $stageMap = Get-TreeHashMap -Root $stage
    $unpackMap = Get-TreeHashMap -Root $unpackDir
    $diffs = New-Object System.Collections.Generic.List[string]
    foreach ($k in $stageMap.Keys) {
        if (-not $unpackMap.ContainsKey($k)) { $diffs.Add("missing after unpack: $k"); continue }
        if ($stageMap[$k].Sha256 -ne $unpackMap[$k].Sha256) { $diffs.Add("hash differs after unpack: $k") }
    }
    $unpackMetadata = @('AppxBlockMap.xml', '[Content_Types].xml', 'AppxSignature.p7x')
    $ignoredUnpackEntries = @()
    foreach ($k in $unpackMap.Keys) {
        if ($stageMap.ContainsKey($k)) { continue }
        if (($unpackMetadata -contains $k) -or $k.StartsWith('AppxMetadata\')) { $ignoredUnpackEntries += $k; continue }
        $diffs.Add("unexpected file after unpack: $k")
    }
    $unpackPayloadCount = $unpackMap.Count - $ignoredUnpackEntries.Count
    $verifyLines = New-Object System.Collections.Generic.List[string]
    $verifyLines.Add(("stageFiles={0} unpackedFiles={1} unpackedPayloadFiles={2} ignoredPackageMetadata=[{3}]" -f $stageMap.Count, $unpackMap.Count, $unpackPayloadCount, ($ignoredUnpackEntries -join ', ')))
    if ($diffs.Count -eq 0) { $verifyLines.Add('UNPACK_ROUNDTRIP: PASS (file sets identical, all SHA-256 equal)') }
    else { foreach ($d in $diffs) { $verifyLines.Add('DIFF ' + $d) }; $verifyLines.Add('UNPACK_ROUNDTRIP: FAIL') }
    [IO.File]::WriteAllLines((Join-Path $outputFull 'package-verify.txt'), $verifyLines.ToArray(), $script:Utf8NoBom)
    Write-BuildLog ("Unpack round-trip: stageFiles={0} unpackedFiles={1} unpackedPayloadFiles={2} ignoredPackageMetadata=[{3}] diffs={4}" -f $stageMap.Count, $unpackMap.Count, $unpackPayloadCount, ($ignoredUnpackEntries -join ', '), $diffs.Count)
    if ($diffs.Count -gt 0) { throw 'Unpack round-trip hash comparison failed (see package-verify.txt)' }

    $signed = $false
    $chainTrusted = $null
    $verifyRun = $null
    $psSig = $null
    $signatureVerifyLines = New-Object System.Collections.Generic.List[string]
    $signatureVerifyLines.Add('signed=' + $NoSign.ToString())
    if (-not $NoSign) {
        $signArgs = @('sign', '/fd', 'SHA256')
        if ($signingMode -eq 'pfx') { $signArgs += @('/f', $pfxFull, '/p', $CertificatePassword) }
        else { $signArgs += @('/sha1', $signer.Thumbprint) }
        if ($TimestampUrl) { $signArgs += @('/tr', $TimestampUrl, '/td', 'SHA256') }
        $signArgs += $msixPath
        $signRun = Invoke-NativeTool -Exe $signtool -Arguments $signArgs -Label 'signtool sign'
        if ($signRun.ExitCode -ne 0) { throw "signtool sign failed (exit $($signRun.ExitCode))" }
        $signed = $true
        $zip = [System.IO.Compression.ZipFile]::OpenRead($msixPath)
        try { $sigEntries = @($zip.Entries | Where-Object { ($_.FullName -replace '/', '\') -eq 'AppxSignature.p7x' }) } finally { $zip.Dispose() }
        if ($sigEntries.Count -ne 1) { throw 'Signed MSIX is missing AppxSignature.p7x' }
        $verifyRun = Invoke-NativeTool -Exe $signtool -Arguments @('verify', '/pa', '/v', $msixPath) -Label 'signtool verify /pa /v'
        $chainTrusted = ($verifyRun.ExitCode -eq 0)
        if (-not $chainTrusted -and -not $AllowUntrustedSigner) { throw "signtool verify failed (exit $($verifyRun.ExitCode)); refusing because -AllowUntrustedSigner was not passed" }
        if (-not $chainTrusted) { Write-BuildLog 'signtool verify /pa failed; continuing only because -AllowUntrustedSigner was passed (test certificate is not yet trusted during the build step; the test harness imports it into CurrentUser\TrustedPeople before installing).' 'WARN' }
        try { $psSig = Get-AuthenticodeSignature -LiteralPath $msixPath } catch { $psSig = $null }
        $signatureVerifyLines = New-Object System.Collections.Generic.List[string]
        $signatureVerifyLines.Add('signed=true')
        $signatureVerifyLines.Add('signtool_verify_exit=' + $verifyRun.ExitCode)
        $signatureVerifyLines.Add('signtool_chain_trusted=' + $chainTrusted)
        $signatureVerifyLines.Add('allow_untrusted_signer=' + [bool]$AllowUntrustedSigner)
        $signatureVerifyLines.Add('signature_entry_present=true')
        $signatureVerifyLines.Add('cert_subject=' + $signer.Subject)
        $signatureVerifyLines.Add('cert_thumbprint=' + $signer.Thumbprint)
        $signatureVerifyLines.Add('cert_notbefore=' + $signer.NotBefore.ToString('o'))
        $signatureVerifyLines.Add('cert_notafter=' + $signer.NotAfter.ToString('o'))
        $signatureVerifyLines.Add('cert_hasprivatekey=' + $signer.HasPrivateKey)
        $signatureVerifyLines.Add('timestamp_url=' + $TimestampUrl)
        $signatureVerifyLines.Add('get_authenticodesignature_status=' + $(if ($psSig) { [string]$psSig.Status } else { 'unavailable' }))
        $signatureVerifyLines.Add('--- signtool verify /pa /v output ---')
        foreach ($l in $verifyRun.Lines) { $signatureVerifyLines.Add($l) }
        if ($psSig) {
            $signatureVerifyLines.Add('--- Get-AuthenticodeSignature ---')
            $signatureVerifyLines.Add('status=' + $psSig.Status)
            $signatureVerifyLines.Add('status_message=' + $psSig.StatusMessage)
            if ($psSig.SignerCertificate) { $signatureVerifyLines.Add('signer_certificate_subject=' + $psSig.SignerCertificate.Subject) }
        }
        Write-BuildLog ("Signature: signed=true signtoolVerifyExit={0} chainTrusted={1} cert={2}" -f $verifyRun.ExitCode, $chainTrusted, $signer.Subject)
    } else {
        $signatureVerifyLines.Add('signed=false')
        $signatureVerifyLines.Add('reason=NoSign switch')
    }
    $sigVerifyPath = Join-Path $outputFull 'signature-verify.txt'
    [IO.File]::WriteAllLines($sigVerifyPath, $signatureVerifyLines.ToArray(), $script:Utf8NoBom)

    $appInstallerInfo = $null
    if ($AppInstallerUri -or $MsixUri) {
        if (-not ($AppInstallerUri -and $MsixUri)) { throw 'Both -AppInstallerUri and -MsixUri must be provided together' }
        foreach ($u in @($AppInstallerUri, $MsixUri)) {
            $parsedUri = $null
            if (-not [Uri]::TryCreate($u, [UriKind]::Absolute, [ref]$parsedUri) -or $parsedUri.Scheme -ne 'https') { throw "URI must be absolute https: $u" }
        }
        if (-not (Test-Path -LiteralPath $aiTemplatePath -PathType Leaf)) { throw "appinstaller template not found: $aiTemplatePath" }
        $aiTemplateText = [IO.File]::ReadAllText($aiTemplatePath, [Text.Encoding]::UTF8)
        $aiText = $aiTemplateText.Replace('__IDENTITY_NAME__', [System.Security.SecurityElement]::Escape($PackageName)).Replace('__PUBLISHER__', [System.Security.SecurityElement]::Escape($Publisher)).Replace('__VERSION__', [System.Security.SecurityElement]::Escape($Version)).Replace('__APPINSTALLER_URI__', [System.Security.SecurityElement]::Escape($AppInstallerUri)).Replace('__MSIX_URI__', [System.Security.SecurityElement]::Escape($MsixUri))
        $aiLeft = @([regex]::Matches($aiText, '__[A-Z0-9_]+__') | ForEach-Object { $_.Value } | Select-Object -Unique)
        if ($aiLeft.Count -gt 0) { throw ('Unreplaced appinstaller tokens: ' + ($aiLeft -join ', ')) }
        $aiPath = Join-Path $outputFull ($PackageName + '.appinstaller')
        [IO.File]::WriteAllText($aiPath, $aiText, $script:Utf8NoBom)
        [xml]$aiDoc = $aiText
        $aiNs = New-Object System.Xml.XmlNamespaceManager($aiDoc.NameTable)
        $aiNs.AddNamespace('ai', 'http://schemas.microsoft.com/appx/appinstaller/2021')
        $aiErrors = New-Object System.Collections.Generic.List[string]
        $aiRoot = $aiDoc.SelectSingleNode('/ai:AppInstaller', $aiNs)
        if ($null -eq $aiRoot) { $aiErrors.Add('missing AppInstaller root in App Installer 2021 namespace') }
        else {
            if ($aiRoot.GetAttribute('Uri') -ne $AppInstallerUri) { $aiErrors.Add('root Uri mismatch') }
            $main = $aiRoot.SelectSingleNode('ai:MainPackage', $aiNs)
            if ($null -eq $main) { $aiErrors.Add('missing MainPackage') } else {
                if ($main.GetAttribute('Name') -ne $PackageName) { $aiErrors.Add('MainPackage Name mismatch') }
                if ($main.GetAttribute('Publisher') -ne $Publisher) { $aiErrors.Add('MainPackage Publisher mismatch') }
                if ($main.GetAttribute('Version') -ne $Version) { $aiErrors.Add('MainPackage Version mismatch') }
                if ($main.GetAttribute('ProcessorArchitecture') -ne 'x64') { $aiErrors.Add('MainPackage ProcessorArchitecture must be x64') }
                if ($main.GetAttribute('Uri') -ne $MsixUri) { $aiErrors.Add('MainPackage Uri mismatch') }
            }
            $update = $aiRoot.SelectSingleNode('ai:UpdateSettings', $aiNs)
            if ($null -eq $update) { $aiErrors.Add('missing UpdateSettings') } else {
                $onLaunch = $update.SelectSingleNode('ai:OnLaunch', $aiNs)
                if ($null -eq $onLaunch) { $aiErrors.Add('missing OnLaunch') } else {
                    if ($onLaunch.GetAttribute('HoursBetweenUpdateChecks') -ne '24') { $aiErrors.Add('OnLaunch HoursBetweenUpdateChecks must be 24') }
                    if ($onLaunch.GetAttribute('ShowPrompt') -ne 'true') { $aiErrors.Add('OnLaunch ShowPrompt must be true') }
                    if ($onLaunch.GetAttribute('UpdateBlocksActivation') -ne 'false') { $aiErrors.Add('OnLaunch UpdateBlocksActivation must be false') }
                }
                if ($null -eq $update.SelectSingleNode('ai:AutomaticBackgroundTask', $aiNs)) { $aiErrors.Add('missing AutomaticBackgroundTask') }
                $forceNode = $update.SelectSingleNode('ai:ForceUpdateFromAnyVersion', $aiNs)
                if ($null -eq $forceNode -or $forceNode.InnerText.Trim() -ne 'false') { $aiErrors.Add('ForceUpdateFromAnyVersion must be false') }
            }
        }
        if ($aiErrors.Count -gt 0) { throw ('appinstaller structural validation failed: ' + ($aiErrors -join '; ')) }
        Write-BuildLog ("appinstaller rendered: {0} (URI placeholders only; not fetched or hosted)" -f $aiPath)
        $appInstallerInfo = [ordered]@{
            fileName = [IO.Path]::GetFileName($aiPath)
            path = $aiPath
            appInstallerUri = $AppInstallerUri
            msixUri = $MsixUri
            updateSettings = [ordered]@{ OnLaunchHoursBetweenUpdateChecks = 24; OnLaunchShowPrompt = $true; OnLaunchUpdateBlocksActivation = $false; AutomaticBackgroundTask = $true; ForceUpdateFromAnyVersion = $false }
            renderedAndStructurallyValidated = $true
            hostedUpdateVerified = $false
            notes = 'Template rendering and XML structure checks only. HTTPS hosting, update detection, prompts, repair and background checks were not exercised.'
        }
    }

    $msixInfo = Get-Item -LiteralPath $msixPath
    $msixSha = (Get-FileHash -LiteralPath $msixPath -Algorithm SHA256).Hash.ToUpperInvariant()
    $payloadFileList = @()
    foreach ($key in ($payloadMap.Keys | Sort-Object)) {
        $payloadFileList += [ordered]@{ path = $key; bytes = $payloadMap[$key].Bytes; sha256 = $payloadMap[$key].Sha256 }
    }
    $signatureInfo = [ordered]@{ signed = $signed; algorithm = 'SHA256'; timestampUrl = $TimestampUrl }
    if ($signed) {
        $signatureInfo.certificateSubject = [string]$signer.Subject
        $signatureInfo.certificateThumbprint = [string]$signer.Thumbprint
        $signatureInfo.certificateNotBefore = $signer.NotBefore.ToString('o')
        $signatureInfo.certificateNotAfter = $signer.NotAfter.ToString('o')
        $signatureInfo.timestamped = [bool]$TimestampUrl
        $signatureInfo.signtoolVerifyExitCode = $verifyRun.ExitCode
        $signatureInfo.chainTrustedAtBuildTime = $chainTrusted
        $signatureInfo.chainTrustExpectedAtBuildTime = [bool]$AllowUntrustedSigner
    }
    $meta = [ordered]@{
        schema = 'starpost.msix.isolation.build/1'
        prototype = $true
        runStamp = $runStamp
        builtAt = (Get-Date).ToString('o')
        package = [ordered]@{
            identityName = $PackageName
            publisher = $Publisher
            version = $Version
            processorArchitecture = 'x64'
            displayName = $DisplayName
            publisherDisplayName = $PublisherDisplayName
            runtimeBehavior = 'packagedClassicApp'
            trustLevel = 'mediumIL'
            targetMinVersion = '10.0.19041.0'
            capabilities = @('runFullTrust', 'unvirtualizedResources')
            virtualization = [ordered]@{ FileSystemWrite = 'disabled'; RegistryWrite = 'disabled'; mechanism = 'desktop6 properties (no virtualization: namespace)' }
            startupTask = [ordered]@{ taskId = 'StarpostStartup'; enabled = $false; executable = 'Starpost.exe' }
            fileTypeAssociation = [ordered]@{ name = 'starpostmrpack'; fileType = '.mrpack' }
        }
        msix = [ordered]@{
            fileName = $msixFileName
            path = $msixPath
            bytes = $msixInfo.Length
            sha256 = $msixSha
            signature = $signatureInfo
        }
        payload = [ordered]@{
            sourceDir = $payloadFull
            releaseJsonVersion = $releaseVersion
            clientVersion = [string]$release.clientVersion
            fileCount = $payloadFileList.Count
            files = @($payloadFileList)
        }
        validation = [ordered]@{
            manifestStructural = [ordered]@{ passes = $validationResult.Passes.Count; failures = $validationResult.Failures.Count; report = 'manifest-validation.txt' }
            makeappxPackSemanticValidation = 'enabled (no /nv)'
            makeappxValidate = $makeappxValidateStatus
            makeappxValidateNote = $(if ($hasValidate) { '' } else { 'Subcommand not present in SDK makeappx 10.0.19041.0; semantic validation happens inside makeappx pack. Fallback: manifest checks + unpack round-trip.' })
            unpackRoundTrip = $(if ($diffs.Count -eq 0) { 'PASS' } else { 'FAIL' })
            unpackedFileCount = $unpackMap.Count
            unpackedPayloadFileCount = $unpackPayloadCount
            ignoredUnpackPackageMetadata = @($ignoredUnpackEntries)
            packageEntries = @($entryNames | Sort-Object)
            reports = @('manifest-validation.txt', 'package-entries.txt', 'package-verify.txt', 'signature-verify.txt', 'payload-files.txt')
        }
        appInstaller = $appInstallerInfo
        tools = [ordered]@{
            sdkBin = $sdkBinDir
            makeappx = $makeappx
            makeappxFileVersion = $makeappxVersion
            signtool = $signtool
        }
        installedByThisScript = $false
        certificateTrustedByThisScript = $false
    }
    $metaPath = Join-Path $outputFull ($PackageName + '.build.json')
    [IO.File]::WriteAllText($metaPath, ($meta | ConvertTo-Json -Depth 8), $script:Utf8NoBom)
    Write-BuildLog ("Wrote build metadata: {0}" -f $metaPath)
    Write-BuildLog ("MSIX: {0} bytes={1} sha256={2} signed={3}" -f $msixPath, $msixInfo.Length, $msixSha, $signed)
    Write-BuildLog ('=== BuildMsix success ===') 'PASS'
    $finalMsixPath = $msixPath
} catch {
    $message = $_.Exception.Message
    if ($script:LogPath) { Write-BuildLog ('BUILD_FAILED: ' + $message) 'ERROR' }
    else { Write-Host ('BUILD_FAILED: ' + $message) }
    $exitCode = 1
} finally {
    if ($signer -and ($signer -is [System.Security.Cryptography.X509Certificates.X509Certificate2])) { try { $signer.Dispose() } catch { } }
    if ($workDir -and (Test-Path -LiteralPath $workDir)) {
        if ($KeepStaging) {
            if ($script:LogPath) { Write-BuildLog ('Staging kept (-KeepStaging): ' + $workDir) } else { Write-Host ('Staging kept: ' + $workDir) }
        } else {
            try { Remove-Item -LiteralPath $workDir -Recurse -Force } catch { if ($script:LogPath) { Write-BuildLog ('Staging cleanup warning: ' + $_.Exception.Message) 'WARN' } }
        }
    }
    if ($workDir -and -not $KeepStaging) {
        $workParent = Split-Path -Parent $workDir
        if ((Test-Path -LiteralPath $workParent -PathType Container) -and -not (Get-ChildItem -LiteralPath $workParent -Force)) { try { Remove-Item -LiteralPath $workParent -Force -ErrorAction Stop } catch { if ($script:LogPath) { Write-BuildLog ('Work parent cleanup warning: ' + $_.Exception.Message) 'WARN' } } }
    }
}
if ($exitCode -eq 0 -and $finalMsixPath) { Write-Host ('BUILD_OK ' + $finalMsixPath) }
exit $exitCode
