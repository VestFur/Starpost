using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Threading;
namespace Starpost {
static class CheckFeatures {
    static int total; static int failed;
    static void That(bool ok,string name){total++;if(!ok)failed++;Console.WriteLine((ok?"PASS ":"FAIL ")+name);}
    static void Throws(Action action,string name){bool threw=false;try{action();}catch{threw=true;}That(threw,name);}
    static string Temp;
    static int Main(string[] args){
        Temp=args[0];
        try{Run();}catch(Exception ex){failed++;Console.WriteLine("FAIL exception "+ex.GetType().Name+": "+ex.Message);}
        Console.WriteLine("Total "+(total));return failed==0?0:1;
    }
    static void Run(){
        That(Engine.NormalizeMirror("https://mirror.example.net/foo")=="https://mirror.example.net/foo/","mirror normalizes trailing slash");
        Throws(()=>Engine.NormalizeMirror("http://mirror.example.net/"),"mirror rejects plain http");
        Throws(()=>Engine.NormalizeMirror("https://localhost/"),"mirror rejects localhost");
        Throws(()=>Engine.NormalizeMirror("https://mirror.example.net/?q=1"),"mirror rejects query");
        Engine.ApplyNetwork("custom","https://mirror.example.net/foo","none","",0,"","",3,1,20);
        That(Engine.Channel=="custom"&&Engine.DownloadThreads==3&&Engine.DownloadRetries==1&&Engine.DownloadTimeoutMs==20000&&WebRequest.DefaultWebProxy!=null,"network policy applies custom mirror and concurrency");
        Engine.ApplyNetwork("custom","https://mirror.example.net/foo","custom","127.0.0.1",8080,"u","p",6,2,45);
        That(WebRequest.DefaultWebProxy!=null&&WebRequest.DefaultWebProxy.GetProxy(new Uri("https://example.org/")).Port==8080,"custom proxy routes https requests");
        Engine.ApplyNetwork("auto","","system","",0,"","",6,2,45);
        var jvm=Engine.SplitArguments("\"-Dfoo=bar baz\" -XX:+UseG1GC",true);
        That(jvm.Count==2&&jvm[0]=="-Dfoo=bar baz"&&jvm[1]=="-XX:+UseG1GC","quoted JVM arguments parse");
        Engine.ValidateLaunchOptions("-XX:+UseG1GC -Dname=\"A B\"","",0,0);That(true,"valid JVM args accepted");
        Throws(()=>Engine.ValidateLaunchOptions("-Xmx8G","",0,0),"JVM args reject memory override");
        Throws(()=>Engine.ValidateLaunchOptions("-XX:ErrorFile=C:\\temp\\hs.log","",0,0),"JVM args reject ErrorFile redirect");
        Throws(()=>Engine.ValidateLaunchOptions("-XX:HeapDumpPath=C:\\temp","",0,0),"JVM args reject HeapDumpPath redirect");
        Throws(()=>ThirdParty.ReadLimited(new MemoryStream(new byte[2097153]),2097152),"third-party response reader caps bodies without Content-Length");
        That(ThirdParty.ReadLimited(new MemoryStream(Encoding.UTF8.GetBytes("{}")),2097152)=="{}","third-party response reader accepts bounded JSON");
        Throws(()=>Engine.ValidateLaunchOptions("","--username other",0,0),"game args reject identity override");
        Throws(()=>Engine.ValidateLaunchOptions("","",1280,0),"window width without height rejected");
        Engine.ValidateLaunchOptions("","",1280,720);That(true,"valid window size accepted");
        var p=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="FeatureTest",mc="1.19.4",loader=""};
        Library.Validate(p);That(true,"1.19.4 vanilla profile validates");
        p.mc="1.20.4";Library.Validate(p);That(true,"1.20.4 profile validates");
        p.mc="1.18.2";Throws(()=>Library.Validate(p),"1.18.2 unsupported profile rejected");
        p.mc="1.19.4";p.jvmArgs="-Xmx1G";Throws(()=>Library.Validate(p),"profile validation rejects unsafe JVM args");
        p.jvmArgs="-XX:+UseG1GC";p.gameArgs="";p.windowWidth=1280;p.windowHeight=720;p.fullscreen=true;Library.Validate(p);That(true,"profile stores JVM, game args and window settings");
        That(Engine.LocalVersion(new GameProfile{mc="1.19.4",loader="",external=""}),"offline version accepts 1.19.4 vanilla");
        That(Engine.LocalVersion(new GameProfile{mc="1.20.4",loader="0.16.0",external=""}),"offline version accepts 1.20.4 Fabric");
        That(Engine.LocalVersion(new GameProfile{mc="26.4.1",loader="0.20.1",external=""}),"offline version accepts 26.4.1 Fabric");
        That(!Engine.LocalVersion(new GameProfile{mc="1.18.2",loader="",external=""}),"offline version rejects 1.18.2");
        That(!Engine.LocalVersion(new GameProfile{mc="1.20.4",loader="",external="",handoff=true}),"offline version rejects handoff");
        That(Engine.OfflineUuid("Steve")=="5627dd98e6be3c21b8a8e92344183641","offline UUID matches stable offline name");
        That(Engine.LocalVersion(new GameProfile{mc="26.4.1-rc-4",loader="",external=""}),"offline version accepts 26-series snapshot");
        {var sp=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="SnapshotTest",mc="26.4.1-rc-4",loader=""};Library.Validate(sp);That(true,"26-series snapshot vanilla profile validates");sp.loader="0.20.1";Throws(()=>Library.Validate(sp),"26-series snapshot rejects loaders");sp.loader="";sp.mc="26.4.1-rc-4";}
        That(ThirdParty.NormalizeServer("https://auth.example.org/api/yggdrasil/")=="https://auth.example.org/api/yggdrasil","third-party server normalizes https URL");
        Throws(()=>ThirdParty.NormalizeServer("http://auth.example.org/"),"third-party server rejects http");
        Throws(()=>ThirdParty.NormalizeServer("https://auth.example.org/?x=1"),"third-party server rejects query");
        // world backup and restore
        p.mc="26.4.1";p.windowWidth=0;p.windowHeight=0;p.fullscreen=false;
        string root=Path.Combine(Temp,"instances");Directory.CreateDirectory(Path.Combine(root,"library",p.id));
        Library.Save(root,p);
        string saves=Path.Combine(root,"library",p.id,"game","saves","alpha");Directory.CreateDirectory(Path.Combine(saves,"region"));
        File.WriteAllText(Path.Combine(saves,"level.dat"),"level-alpha");File.WriteAllText(Path.Combine(saves,"region","r.0.0.mca"),"region-alpha");
        File.WriteAllText(Path.Combine(saves,"session.lock"),"lock");
        var backup=WorldVault.Backup(root,p,"alpha","check",null,CancellationToken.None);
        That(File.Exists(backup.File)&&WorldVault.ListBackups(root,p).Length==1,"world backup archives alpha");
        using(var z=ZipFile.OpenRead(backup.File))That(z.GetEntry("level.dat")!=null&&z.GetEntry("session.lock")==null,"world backup keeps level data and skips session lock");
        Directory.Delete(Path.Combine(root,"library",p.id,"game","saves","alpha"),true);
        string restored=WorldVault.Restore(root,p,backup.File,"restored",null,CancellationToken.None);
        That(File.ReadAllText(Path.Combine(restored,"level.dat"))=="level-alpha"&&File.ReadAllText(Path.Combine(restored,"region","r.0.0.mca"))=="region-alpha","world restore reproduces files");
        // storage migration
        string src=Path.Combine(Temp,"move-src"), dst=Path.Combine(Temp,"move-dst");Directory.CreateDirectory(Path.Combine(src,"mods"));
        File.WriteAllText(Path.Combine(src,"mods","a.txt"),"alpha-data");File.WriteAllText(Path.Combine(src,"root.bin"),"beta-data");
        var moved=StorageMover.Migrate(src,dst,false,null,CancellationToken.None);
        bool sourceKept=Directory.Exists(src);
        StorageMover.CleanupSource(moved);
        That(sourceKept&&moved.Target==dst&&File.Exists(Path.Combine(dst,"mods","a.txt"))&&File.ReadAllText(Path.Combine(dst,"root.bin"))=="beta-data"&&!Directory.Exists(src),"storage migration keeps source until commit, verifies files and then cleans old files");
        string src2=Path.Combine(Temp,"move-src2"),dst2=Path.Combine(Temp,"move-dst2");Directory.CreateDirectory(src2);File.WriteAllText(Path.Combine(src2,"keep.txt"),"keep");
        var rolled=StorageMover.Migrate(src2,dst2,false,null,CancellationToken.None);StorageMover.Rollback(rolled);StorageMover.CleanupSource(rolled);
        That(!Directory.Exists(dst2)&&Directory.Exists(src2)&&File.ReadAllText(Path.Combine(src2,"keep.txt"))=="keep","storage rollback keeps source and later cleanup is ignored");
        Throws(()=>StorageMover.Rollback(rolled),"storage rollback rejects already finished move");
        // cache cleanup: only Starpost download trees; protected user content is never scanned
        string cacheRoot=Path.Combine(Temp,"cache-game");Directory.CreateDirectory(Path.Combine(cacheRoot,"libraries","sub"));
        string oldPart=Path.Combine(cacheRoot,"libraries","sub","old.part"), newPart=Path.Combine(cacheRoot,"libraries","new.part");
        string savedDir=Path.Combine(cacheRoot,"instances","v1","saves","w");Directory.CreateDirectory(savedDir);
        string protectedPart=Path.Combine(savedDir,"old.part");
        string configDir=Path.Combine(cacheRoot,"library","p1","game","config");Directory.CreateDirectory(configDir);
        string configPart=Path.Combine(configDir,"old.part");
        DateTime stale=DateTime.UtcNow.AddHours(-2);
        File.WriteAllText(oldPart,"old");File.WriteAllText(newPart,"new");File.WriteAllText(protectedPart,"keep-save");File.WriteAllText(configPart,"keep-config");
        File.SetLastWriteTimeUtc(oldPart,stale);File.SetLastWriteTimeUtc(protectedPart,stale);File.SetLastWriteTimeUtc(configPart,stale);
        string updRoot=AppUpdates.UpdatesRoot();string updOld=Path.Combine(updRoot,"old-update");Directory.CreateDirectory(updOld);
        string updFile=Path.Combine(updOld,"setup.exe");File.WriteAllText(updFile,"setup");File.SetLastWriteTimeUtc(updFile,DateTime.UtcNow.AddDays(-3));
        var entries=CacheCleaner.Scan(cacheRoot);
        bool sawOld=false,sawNew=false,sawUpd=false,sawProtected=false;foreach(var e in entries){if(e.Path==oldPart)sawOld=true;if(e.Path==newPart)sawNew=true;if(e.Path==updOld)sawUpd=true;if(e.Path==protectedPart||e.Path==configPart)sawProtected=true;}
        That(sawOld&&!sawNew&&sawUpd&&!sawProtected,"cache scanner finds stale download parts and old update cache only");
        var cleaned=CacheCleaner.Remove(entries,cacheRoot);
        That(cleaned.Failed==0&&!File.Exists(oldPart)&&File.Exists(newPart)&&!Directory.Exists(updOld)&&Directory.Exists(cacheRoot)&&File.Exists(protectedPart)&&File.Exists(configPart),"cache cleanup removes selected entries and keeps recent or protected files");
        // deletion revalidates age, unchanged snapshot and the direct-child rule for update caches
        string changedPart=Path.Combine(cacheRoot,"libraries","changed.part");File.WriteAllText(changedPart,"old");File.SetLastWriteTimeUtc(changedPart,stale);
        CacheCleaner.Scan(cacheRoot);
        File.WriteAllText(changedPart,"new-content");
        string fakeNested=Path.Combine(updRoot,"nested","child");Directory.CreateDirectory(fakeNested);
        string fakeFile=Path.Combine(fakeNested,"x.bin");File.WriteAllText(fakeFile,"x");File.SetLastWriteTimeUtc(fakeFile,DateTime.UtcNow.AddDays(-3));
        var forged=new List<CacheEntry>{new CacheEntry{Path=changedPart,Kind="partial",Bytes=3,Modified=stale},new CacheEntry{Path=fakeNested,Kind="updates",Bytes=1,Modified=DateTime.UtcNow.AddDays(-3)}};
        var guarded=CacheCleaner.Remove(forged,cacheRoot);
        That(guarded.Removed==0&&guarded.Failed==2&&File.Exists(changedPart)&&Directory.Exists(fakeNested),"cache removal revalidates age, snapshot and direct update child");
        try{Directory.Delete(Path.Combine(updRoot,"nested"),true);}catch{}
        try{Directory.Delete(cacheRoot,true);}catch{}
    }
}
}
