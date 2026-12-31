using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace Starpost {
public static partial class Engine {
    internal static string UserAssetObjects;
    internal static string AssetObjects(string path){
        Need(!String.IsNullOrEmpty(path)&&Regex.IsMatch(path,@"\A[a-zA-Z]:\\")&&new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Fixed,
            "请选本机磁盘上的游戏资源目录。");
        string folder=Path.GetFullPath(path).TrimEnd('\\');
        if(!folder.EndsWith(@"\assets\objects",StringComparison.OrdinalIgnoreCase))
            folder=Path.Combine(folder,folder.EndsWith(@"\assets",StringComparison.OrdinalIgnoreCase)?"objects":@"assets\objects");
        Plan.Ordinary(folder);
        Need(Directory.Exists(folder),"请选择含 assets\\objects 的游戏目录或 objects 本身。");
        return folder;
    }
    internal static int MajorFor(string mc){return mc.StartsWith("26.")?25:mc=="1.20.1"?17:21;}
    static byte[] JavaIdentity(GameProfile g){
        var file=g.java;
        Need(Regex.IsMatch(file??"", @"\A[a-zA-Z]:\\")&&Path.GetFullPath(file)==file&&file.Length<238&&file.IndexOfAny(new[]{';','"'})<0&&
            new DriveInfo(Path.GetPathRoot(file)).DriveType==DriveType.Fixed&&file.EndsWith(@"\bin\javaw.exe",StringComparison.OrdinalIgnoreCase),
            "请选择本机 64 位 Java 安装目录下的 bin\\javaw.exe。");
        var bin=Path.GetDirectoryName(file);string dir=Path.GetDirectoryName(bin), release=Path.Combine(dir,"release");
        Plan.Ordinary(release);
        Need(File.Exists(release)&&new FileInfo(release).Length<262144,"无法识别 Java 的 release 信息。");
        string info=File.ReadAllText(release);
        Need(Regex.IsMatch(info,"(?m)^JAVA_VERSION=\""+MajorFor(g.mc)+"(?:[.\"]|\\+)")&&Regex.IsMatch(info,"(?m)^OS_ARCH=\"(x86_64|amd64)\"")
            &&Regex.IsMatch(info,"(?mi)^OS_NAME=\"Windows"),"该实例需要 Windows x64 的 Java "+MajorFor(g.mc)+"。");
        var s=new StringBuilder(file+"|"+g.id+"|"+g.mc);
        foreach(string name in new[]{file,Path.Combine(bin,"java.exe"),Path.Combine(bin,"server","jvm.dll"),Path.Combine(bin,"java.dll"),release}){
            Plan.Ordinary(name);
            Need(File.Exists(name)&&new FileInfo(name).Length>0,"所选 Java 目录不完整。");
            using(var f=File.OpenRead(name))s.Append("|"+Digest(f,64));
        }
        using(var sha=SHA256.Create())return sha.ComputeHash(Encoding.UTF8.GetBytes(s.ToString()));
    }
    internal static void SelectJava(GameProfile g,string file){
        g.java=file;g.javaPin=null;
        if(!String.IsNullOrEmpty(file))g.javaPin=Convert.ToBase64String(ProtectedData.Protect(JavaIdentity(g),null,DataProtectionScope.CurrentUser));
    }
    static void VerifyLocal(GameProfile g){
        bool ok=false;
        try{ok=JavaIdentity(g).SequenceEqual(ProtectedData.Unprotect(Convert.FromBase64String(g.javaPin),null,DataProtectionScope.CurrentUser));}catch{}
        Need(ok,"本机 Java 与所选版本不符或文件有变化，请重新选择。");
    }
    static void InstanceSettings(Plan p,GameProfile g,bool online){
        Need(g.Runtime==p.Loader&&g.mc==p.Version,"实例版本已变化，请刷新。");
        p.Heap=g.heapMiB==0?3072:g.heapMiB;
        if(!String.IsNullOrEmpty(g.java)){
            p.Java=g.java;p.Local=g;
            if(online)VerifyLocal(g);
        }
        p.DeferMusic=!online&&p.MetaLock.ContainsKey("audioLater")&&true.Equals(p.MetaLock["audioLater"]);
    }
    internal static int AudioPending(string root,GameProfile g){
        try{
            var f=Child(Starpost.Library.Folder(root,g.id),".runtime-ready.pending");Plan.Ordinary(f);
            int count;return File.Exists(f)&&new FileInfo(f).Length<=10&&Int32.TryParse(File.ReadAllText(f),out count)?Math.Max(0,count):0;
        }catch{return 0;}
    }
    static void LibraryMarker(Plan p){
        p.MetaLock["audioLater"]=p.DeferMusic&&p.Deferred!=0;
        string pending=p.Marker+".pending";Plan.Ordinary(pending);Plan.Ordinary(pending+".part");
        if(p.Deferred>0){
            File.WriteAllText(pending+".part",p.Deferred.ToString());WriteAtomic(pending+".part",pending);
        }else if(File.Exists(pending))File.Delete(pending);
        SaveLibraryLock(p);
        File.WriteAllText(p.Marker+".part",p.PackId+"-"+p.Version);
        WriteAtomic(p.Marker+".part",p.Marker);
    }
    // Build a fresh per-library runtime receipt using the already verified shared base.
    // Never download, run an installer, or rely on a server mod receipt alone.
    internal static void BindLibraryRuntime(string root,string id,ServerPack pack,GameProfile profile,bool defer){
        Need(profile.serverId==id&&profile.mc==pack.Minecraft&&profile.loader==pack.Loader,"服务器与实例版本不匹配。");
        if(profile.handoff||!Releases.ContainsKey(profile.mc))return;
        using(Lock(Base(root,profile.mc))){
            if(!FullServer(root,id,pack)&&!NeedsMusic(root,id,pack))return;
            var p=LibraryPlan(root,profile.id,profile.mc,profile.Runtime,true,CancellationToken.None);
            p.DeferMusic=defer;p.Load(CancellationToken.None,false);
            p.Runtime(CancellationToken.None,false);
            foreach(var item in p.Jars.Concat(new[]{p.LogFile}).Concat(p.Objects)){
                if(item.Music&&!File.Exists(item.FileName)){p.Deferred++;continue;}
                item.Ensure(CancellationToken.None,false);
            }
            foreach(string name in new[]{"java","jna","netty","lwjgl"})Directory.CreateDirectory(Child(p.Native,name));
            LibraryMarker(p);
        }
    }
}
}
