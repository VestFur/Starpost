"""Windows x64, Python >=3.9; only local .NET Framework 4.8 tools."""
from pathlib import Path
import subprocess, hashlib, os, json, shutil, tempfile, zipfile, sys, argparse, uuid
ROOT=Path(__file__).resolve().parent
BASE=ROOT/'portable'
ARCHIVE=ROOT/'Starpost-3.7.0-win-x64.zip'
CSC=Path(os.environ['WINDIR'])/'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
DLL='System.Xaml PresentationCore WindowsBase PresentationFramework System.Web.Extensions System.Security System.Net.Http System.Management System.Windows.Forms System.IO.Compression System.IO.Compression.FileSystem System.Drawing Microsoft.CSharp'.split()
SOURCES=('Community/Portal.cs Community/Roles.cs UI/Community.cs UI/GameAccounts.cs UI/Actions.cs UI/ServerPing.cs UI/Servers.cs UI/Footprints.cs UI/TravelBook.cs UI/Window.cs UI/Pages.cs UI/Sync.cs UI/Selection.cs UI/ModList.cs '
         'UI/BuiltIn.cs Servers/StationFeed.cs Servers/ServerManifestChannel.cs Library/Import.cs Library/Profiles.cs UI/Library.cs UI/LibraryFiles.cs Auth/Auth.cs Auth/ThirdParty.cs Engine/LibraryRuntime.cs Engine/Repair.cs Engine/ModLoaders.cs Engine/ForgePins.cs Engine/Engine.cs Engine/DownloadPolicy.cs Engine/LaunchOptions.cs Engine/StartupManager.cs Servers/ServerManifest.cs Servers/Universal.cs Servers/FabricAudit.cs Mods/Modrinth.cs').split()
EXTRA=('UI/LocalPlayer.cs','Engine/LocalPlayer.cs','Library/Identity.cs','Library/VersionDirectory.cs','UI/Identity.cs','UI/ServerPage.cs','Servers/ServerListFile.cs','Library/ServerBridge.cs','UI/LibraryManage.cs','Library/Settings.cs','Engine/InstanceRuntime.cs','UI/SettingsCenter.cs','UI/Tasks.cs', 'UI/Tray.cs', 'UI/Appearance.cs', 'Engine/InstallerDefaults.cs','Engine/WorldVault.cs','UI/Worlds.cs','Engine/CacheCleaner.cs','UI/CacheUI.cs','UI/ThirdPartyUI.cs','Engine/StorageMove.cs','UI/StorageMoverUI.cs','UI/I18n.cs','Engine/ContentPacks.cs','Engine/AppUpdates.cs','UI/UpdatesUI.cs','UI/ContentCenter.cs','Engine/Diagnostics.cs','UI/DiagnosticsUI.cs','UI/Theme.cs','UI/Home.cs','UI/SettingsPro.cs','UI/ManagePro.cs','UI/VersionsPro.cs','UI/PackBrowser.cs','Engine/PackDiscovery.cs','UI/Design350.cs','UI/Home350.cs','UI/Accounts350.cs','UI/Settings350.cs','UI/Manage350.cs','UI/Download350.cs','UI/ServerPage350.cs','Servers/ContentSync.cs','UI/ContentSyncUI.cs')
SOURCES.extend(EXTRA)
SOURCES.extend('Engine/WorkProgress.cs Engine/HeapAdvice.cs UI/Station.cs UI/Columns.cs UI/Connections.cs UI/Desk.cs UI/ObjectShelf.cs UI/Widgets.cs UI/Collection.cs UI/CollectionActions.cs UI/PlayerFiles.cs UI/LaunchEditor.cs UI/Wardrobe.cs UI/Preferences360.cs UI/Catalog360.cs'.split())
SOURCES.extend('Engine/RuntimeMode.cs Engine/LegacyEnvironment.cs'.split())
CLIENT='client/Starpost.mrpack client/client-v2.json client/station.json'.split()
PAYLOAD=['Starpost.exe','release.json','先读.txt']+CLIENT
def need(ok,text):
    if not ok: raise RuntimeError(text)
def hash256(p):return hashlib.sha256(Path(p).read_bytes()).hexdigest()
def run(cmd,dir,code=0):
    result=subprocess.run(cmd,cwd=dir,creationflags=subprocess.CREATE_NO_WINDOW,timeout=100,
        env={**os.environ,'TEMP':str(dir),'TMP':str(dir)},capture_output=True)
    if result.returncode!=code:
        print((result.stdout+result.stderr).decode('utf8','replace')[:3000])
        raise RuntimeError(str(cmd[0])+' exit '+str(result.returncode))
    return result.stdout.decode('utf8','replace')
def compile_app(output,public_id):
    app=output.parent/'AppRegistration.cs'
    app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id="'+public_id+'"; } }',encoding='ascii')
    icon=str(ROOT/'assets'/'Starpost.ico')
    run([CSC,'/nologo','/optimize+','/langversion:5','/codepage:65001','/platform:x64','/utf8output',
         '/win32icon:'+icon,'/resource:'+icon+',Starpost.ico',
         '/lib:'+str(CSC.parent/'WPF'),'/resource:'+str(ROOT/'UI/Shell.xaml')+',Shell.xaml',
         '/resource:'+str(ROOT/'assets'/'StarpostTitleAgent.jar')+',Starpost.TitleAgent.jar',
         *['/resource:'+str(ROOT/file)+',BuiltIn.'+Path(file).name for file in CLIENT],
         *['/r:'+k+'.dll' for k in DLL],'/target:winexe','/main:Starpost.MainWindow','/out:'+str(output),
         app,*[ROOT/x for x in SOURCES]],output.parent)
def package_unsigned(public_id):
    if public_id:
        parsed=uuid.UUID(public_id)
        need(str(parsed)==public_id.lower() and parsed.int!=0,'Expected approved public application GUID')
        public_id=str(parsed)
    need(not ARCHIVE.exists() and not ARCHIVE.with_suffix('.msi').exists(),
         'Frozen release present. For a new build use a clean copy of the source tree only.')
    pins={'client/client-v2.json': '5f24cf42a03e2fcc81e942031f67b50e0cfdea8c2c7f34cb6478ed9a7b93fc6e', 'client/station.json': '016ebc1af863b6bdd33ef91846be0f587f85372d63225c25dddeb992d4215921', 'client/Starpost.mrpack': 'f4b18447c7e517e3bc7f30efa4f4c99539d8e88508c6fc1f673a4b8e855da7a6'}
    with tempfile.TemporaryDirectory(dir=ROOT,prefix='build-') as tmp:
        tmp=Path(tmp)
        (tmp/'client').mkdir()
        for name in CLIENT:
            need(hash256(ROOT/name)==pins[name],'Changed input '+name)
            shutil.copyfile(ROOT/name,tmp/name)
        for name in CLIENT:
            if name.endswith('.mrpack'):
                with zipfile.ZipFile(tmp/name) as z:
                    entries=['modrinth.index.json']
                    if name=='client/Starpost.mrpack':entries.append('overrides/Starpost/README.txt')
                    need(sorted(z.namelist())==sorted(entries),'Unexpected payload in '+name)
        config=dict(minecraft='26.4.1',version='3.7.0',instance='Starpost-Local-330',clientVersion='3.7.0',
                    clientSha256=pins[CLIENT[0]],address='',clientId=public_id)
        (tmp/'release.json').write_text(json.dumps(config,indent=2),'utf8')
        shutil.copyfile(ROOT/'先读.txt',tmp/'先读.txt')
        compile_app(tmp/'Starpost.exe',public_id)
        # Compile and package only.
        with zipfile.ZipFile(tmp/ARCHIVE.name,'w',compression=zipfile.ZIP_DEFLATED) as z:
            for name in PAYLOAD:z.write(tmp/name,name)
        (BASE/'client').mkdir(parents=True,exist_ok=True)
        for name in PAYLOAD:os.replace(tmp/name,BASE/name)
        os.replace(tmp/ARCHIVE.name,ARCHIVE)
    print(ARCHIVE.name,ARCHIVE.stat().st_size,hash256(ARCHIVE))
if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--approved-client-id',default='',help='Public application ID approved for this launcher only. No secret.')
    package_unsigned(parser.parse_args().approved_client_id)