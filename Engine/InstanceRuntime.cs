using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Runtime.InteropServices;
using Map=System.Collections.Generic.Dictionary<string,object>;
using System.Collections.Generic;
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
    internal static int MajorFor(string mc){return mc.StartsWith("26.")?25:((mc.StartsWith("1.19.")||mc.StartsWith("1.20."))&&mc!="1.20.5"&&mc!="1.20.6")?17:21;}
    // 全局默认 Java：空字符串表示“自动选择（按各版本所需主版本）”，非空为指定的 javaw.exe 全路径。
    internal static string DefaultJava="";
    internal sealed class JavaProbe { public string Executable,Version,Arch,Os; public int Major; public bool IsX64,IsWindows; }
    internal sealed class JavaResolution {
        public string Mode,Source,Executable,Version;
        public bool Ready,Pending;
        public string Problem;
    }
    internal static bool JavaMajorMatches(string version,int major){
        if(String.IsNullOrEmpty(version))return false;
        if(version.StartsWith("1.",StringComparison.Ordinal)){string legacy="1."+major;if(version==legacy)return true;if(!version.StartsWith(legacy,StringComparison.Ordinal))return false;char ld=version[legacy.Length];return ld=='.'||ld=='_'||ld=='+';}
        string head=major.ToString();
        if(version==head)return true;
        if(!version.StartsWith(head,StringComparison.Ordinal))return false;
        char c=version[head.Length];return c=='.'||c=='+'||c=='-'||c=='_';
    }
    internal static JavaProbe ProbeJava(string javaw){
        try{
            if(String.IsNullOrEmpty(javaw)||!File.Exists(javaw))return null;
            if(!javaw.EndsWith(@"\bin\javaw.exe",StringComparison.OrdinalIgnoreCase))return null;
            string bin=Path.GetDirectoryName(javaw);string dir=Path.GetDirectoryName(bin);
            if(String.IsNullOrEmpty(dir))return null;
            string release=Path.Combine(dir,"release");
            if(!File.Exists(release))return null;
            string info=File.ReadAllText(release);
            var mv=Regex.Match(info,"(?m)^JAVA_VERSION=\"([^\"]+)\"");
            if(!mv.Success)return null;
            var r=new JavaProbe{Executable=javaw,Version=mv.Groups[1].Value};
            string[] parts=r.Version.Split('.');int major;
            if(parts.Length>1&&parts[0]=="1")int.TryParse(parts[1],out major);else int.TryParse(parts[0],out major);
            if(major<=0)return null;
            r.Major=major;
            var ma=Regex.Match(info,"(?m)^OS_ARCH=\"([^\"]+)\"");r.Arch=ma.Success?ma.Groups[1].Value:"";
            var mo=Regex.Match(info,"(?m)^OS_NAME=\"([^\"]+)\"");r.Os=mo.Success?mo.Groups[1].Value:"";
            r.IsX64=r.Arch=="x86_64"||r.Arch=="amd64";
            r.IsWindows=r.Os.StartsWith("Windows",StringComparison.OrdinalIgnoreCase);
            return r;
        }catch{return null;}
    }
    internal static string FindPreparedJava(string root,int major){
        try{
            string runtime=Path.Combine(root,"runtime");
            if(!Directory.Exists(runtime))return null;
            string pref=null,other=null;string head=major.ToString();
            foreach(string dir in Directory.EnumerateDirectories(runtime).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){
                string exe=Path.Combine(dir,"bin","javaw.exe");
                if(!File.Exists(exe))continue;
                var info=ProbeJava(exe);
                if(info==null||info.Major!=major||!info.IsX64||!info.IsWindows||!JavaComplete(info))continue;
                string name=Path.GetFileName(dir);
                if(name==head||name.StartsWith(head+"-",StringComparison.Ordinal)||name.StartsWith(head+"_",StringComparison.Ordinal)){if(pref==null)pref=exe;}
                else if(other==null)other=exe;
            }
            return pref!=null?pref:other;
        }catch{return null;}
    }
    static bool JavaComplete(JavaProbe info){
        try{
            string bin=Path.GetDirectoryName(info.Executable);
            foreach(string rel in new[]{"java.exe",@"server\jvm.dll","java.dll"}){string f=Path.Combine(bin,rel);if(!File.Exists(f)||new FileInfo(f).Length<=0)return false;}
            return true;
        }catch{return false;}
    }
    internal static List<JavaProbe> PreparedJavas(string root){
        var list=new List<JavaProbe>();
        try{
            string runtime=Path.Combine(root,"runtime");
            if(!Directory.Exists(runtime))return list;
            foreach(string dir in Directory.EnumerateDirectories(runtime).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase)){
                var info=ProbeJava(Path.Combine(dir,"bin","javaw.exe"));
                if(info!=null&&info.IsX64&&info.IsWindows&&JavaComplete(info))list.Add(info);
            }
        }catch{}
        return list;
    }
    static void CheckResolvedJava(JavaResolution r,JavaProbe info,int major,string label){
        if(info==null){r.Problem=label+" 不存在或无法识别：需要 Java "+major+" x64。路径："+(r.Executable??"（未选择）")+"。请重新选择 javaw.exe，或改为自动选择。";return;}
        r.Version=info.Version;
        if(info.Major!=major){r.Problem=label+" 版本不匹配：需要 Java "+major+" x64，实际为 Java "+info.Version+"。路径："+r.Executable+"。";return;}
        if(!info.IsX64||!info.IsWindows){r.Problem=label+" 平台不匹配：需要 Windows x64 的 Java "+major+"，实际为 "+info.Os+" "+info.Arch+"。路径："+r.Executable+"。";return;}
        string bin=Path.GetDirectoryName(r.Executable);
        foreach(string rel in new[]{"java.exe",@"server\jvm.dll","java.dll"}){
            string f=Path.Combine(bin,rel);
            if(!File.Exists(f)||new FileInfo(f).Length<=0){r.Problem=label+" 目录不完整：缺少 "+rel+"。路径："+r.Executable+"。请重新选择或重新安装该 Java。";return;}
        }
        r.Ready=true;
    }
    internal static JavaResolution ResolveJava(string root,GameProfile g,string globalJava){
        int major=MajorFor(g.mc);
        string mode=g.ResolvedJavaMode;globalJava=globalJava??"";
        if(mode=="inherit"&&globalJava.Length>0){
            var r=new JavaResolution{Mode="inherit",Source="global-custom",Executable=globalJava};
            CheckResolvedJava(r,ProbeJava(globalJava),major,"全局默认 Java");return r;
        }
        if(mode=="custom"){
            var r=new JavaResolution{Mode="custom",Source="instance-custom",Executable=g.java};
            CheckResolvedJava(r,ProbeJava(g.java),major,"为此版本指定的 Java");return r;
        }
        var a=new JavaResolution{Mode=mode,Source=mode=="inherit"?"global-auto":"instance-auto"};
        string found=FindPreparedJava(root,major);
        if(found==null){a.Pending=true;return a;}
        a.Executable=found;var info=ProbeJava(found);a.Version=info!=null?info.Version:null;
        if(info!=null&&info.Major==major&&info.IsX64&&info.IsWindows)a.Ready=true;else a.Pending=true;
        return a;
    }
    // 校验用户为本机 Java 选择的 javaw.exe：存在、Windows x64、release 可识别、核心文件齐全；返回规范化全路径。
    internal static string ValidateJavaSelection(string file){
        if(String.IsNullOrEmpty(file))throw new InvalidDataException("请选择 Java 安装目录下的 bin\\javaw.exe。");
        string full;try{full=Path.GetFullPath(file);}catch{throw new InvalidDataException("请选择有效的 javaw.exe 路径。");}
        if(!Regex.IsMatch(full,@"\A[a-zA-Z]:\\")||!full.EndsWith(@"\bin\javaw.exe",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("请选择 Java 安装目录下的 bin\\javaw.exe。");
        var info=ProbeJava(full);
        if(info==null)throw new InvalidDataException("无法识别所选 Java（缺少 release 信息或文件不存在）："+full);
        if(!info.IsX64||!info.IsWindows)throw new InvalidDataException("所选 Java 不是 Windows x64 版本（"+info.Os+" "+info.Arch+"）。请选择 64 位 Windows 版 Java："+full);
        string bin=Path.GetDirectoryName(full);
        foreach(string rel in new[]{"java.exe",@"server\jvm.dll","java.dll"}){
            string f=Path.Combine(bin,rel);
            if(!File.Exists(f)||new FileInfo(f).Length<=0)throw new InvalidDataException("所选 Java 目录不完整，缺少 "+rel+"："+full);
        }
        return full;
    }
    internal static void SetJavaMode(GameProfile g,string mode){
        if(mode!="inherit"&&mode!="auto"&&mode!="custom")throw new InvalidDataException("未知的 Java 选择方式。");
        g.javaMode=mode;
        if(mode!="custom"){g.java=null;g.javaPin=null;}
    }
    static GameProfile LocalJavaProfile(GameProfile g,string exe){
        var local=g.Clone();local.java=exe;local.javaPin=null;local.javaMode="custom";return local;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Auto)]
    struct MemoryStatusEx { public uint Length,MemoryLoad; public ulong TotalPhys,AvailPhys,TotalPageFile,AvailPageFile,TotalVirtual,AvailVirtual,AvailExtendedVirtual; }
    [DllImport("kernel32.dll",CharSet=CharSet.Auto,SetLastError=true)]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
    internal static void MemoryInfo(out int totalMb,out int availMb){
        totalMb=0;availMb=0;
        try{var m=new MemoryStatusEx();m.Length=(uint)Marshal.SizeOf(typeof(MemoryStatusEx));if(GlobalMemoryStatusEx(ref m)){totalMb=(int)Math.Min(Int32.MaxValue,m.TotalPhys/1048576UL);availMb=(int)Math.Min(Int32.MaxValue,m.AvailPhys/1048576UL);}}catch{}
    }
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
            &&Regex.IsMatch(info,"(?mi)^OS_NAME=\"Windows"),"该版本需要 Windows x64 的 Java "+MajorFor(g.mc)+"。");
        var s=new StringBuilder(file+"|"+g.id+"|"+g.mc);
        foreach(string name in new[]{file,Path.Combine(bin,"java.exe"),Path.Combine(bin,"server","jvm.dll"),Path.Combine(bin,"java.dll"),release}){
            Plan.Ordinary(name);
            Need(File.Exists(name)&&new FileInfo(name).Length>0,"所选 Java 目录不完整。");
            using(var f=File.OpenRead(name))s.Append("|"+Digest(f,64));
        }
        using(var sha=SHA256.Create())return sha.ComputeHash(Encoding.UTF8.GetBytes(s.ToString()));
    }
    // file 为空表示“自动选择适合本版本的 Java”；非空表示“为此版本指定 javaw.exe”。
    internal static void SelectJava(GameProfile g,string file){
        if(String.IsNullOrEmpty(file)){g.javaMode="auto";g.java=null;g.javaPin=null;return;}
        g.java=file;g.javaPin=null;
        string pin=Convert.ToBase64String(ProtectedData.Protect(JavaIdentity(g),null,DataProtectionScope.CurrentUser));
        g.javaMode="custom";g.javaPin=pin;
    }
    static void VerifyLocal(GameProfile g,bool pinned){
        int major=MajorFor(g.mc);
        if(!pinned){
            if(String.IsNullOrEmpty(g.java)||!File.Exists(g.java))
                throw new InvalidDataException("需要 Windows x64 的 Java "+major+"，但 Java 运行时不存在"+(String.IsNullOrEmpty(g.java)?"":"："+g.java)+"。请检查该路径，或在启动设置中重新选择 javaw.exe，或改为自动选择并重新安装/修复此版本。");
            try{JavaIdentity(g);}
            catch(InvalidDataException ex){var info=ProbeJava(g.java);string actual=info==null?"":("实际检测到 Java "+info.Version+"（"+info.Os+" "+info.Arch+"）；");throw new InvalidDataException("需要 Windows x64 的 Java "+major+"。当前实际环境不可用："+actual+ex.Message+" 路径："+g.java);}
            return;
        }
        if(String.IsNullOrEmpty(g.java)||!File.Exists(g.java))
            throw new InvalidDataException("所选本机 Java 不存在："+(String.IsNullOrEmpty(g.java)?"（未选择）":g.java)+"。需要 Windows x64 的 Java "+major+"，请重新选择 javaw.exe 或改为自动选择。");
        try{JavaIdentity(g);}
        catch(InvalidDataException ex){var info=ProbeJava(g.java);string actual=info==null?"":("实际检测到 Java "+info.Version+"（"+info.Os+" "+info.Arch+"）；");throw new InvalidDataException("所选本机 Java 不兼容：需要 Windows x64 的 Java "+major+"。"+actual+ex.Message+" 路径："+g.java);}
        bool ok=false;
        try{ok=JavaIdentity(g).SequenceEqual(ProtectedData.Unprotect(Convert.FromBase64String(g.javaPin),null,DataProtectionScope.CurrentUser));}catch{}
        Need(ok,"本机 Java 与所选版本不符或文件有变化，请重新选择。");
    }
    internal static int DefaultWidth,DefaultHeight;
    internal static bool DefaultFull,AutoDefault;
    internal static string DefaultTitle="";
    internal static int HeapFor(string root,GameProfile g){
        return g.memoryAuto||(g.heapMiB==0&&AutoDefault)?ExecutableHeap(AutoFor(root,g)):g.heapMiB==0?(DefaultHeapMiB>0?DefaultHeapMiB:3072):g.heapMiB;
    }
    static void InstanceSettings(Plan p,GameProfile g,bool online){
        Need(g.Runtime==p.Loader&&g.mc==p.Version,"版本版本已变化，请刷新。");
        p.Heap=HeapFor(p.Root,g);
        p.ExtraJvm=SplitArguments(!g.argumentsOverride&&String.IsNullOrWhiteSpace(g.jvmArgs)?DefaultJvmArgs:g.jvmArgs,true);
        p.ExtraGame=SplitArguments(!g.argumentsOverride&&String.IsNullOrWhiteSpace(g.gameArgs)?DefaultGameArgs:g.gameArgs,false);
        p.WindowWidth=g.windowWidth;p.WindowHeight=g.windowHeight;p.Fullscreen=g.fullscreen;
        p.WindowTitle=(g.windowTitle??"").Trim();p.AutoJoin=(g.autoJoinServer??"").Trim();
        if(!g.OwnDisplay){
            ValidateLaunchOptions("","",DefaultWidth,DefaultHeight);
            p.WindowWidth=DefaultWidth;p.WindowHeight=DefaultHeight;p.Fullscreen=DefaultFull;p.WindowTitle=DefaultTitle;
        }
        if(p.AutoJoin.Length>0){Need(QuickPlaySupported(g.mc),"自动进入服务器需要 Minecraft 1.20 或更新版本。");Server(p.AutoJoin);}
        ApplyInstanceJava(p,g,online);
        p.DeferMusic=!online&&p.MetaLock.ContainsKey("audioLater")&&true.Equals(p.MetaLock["audioLater"]);
    }
    // 三层 Java 语义落引擎：跟随全局（全局=自动时等同自动；全局=指定时用该 Java）、自动选择、为此版本指定。
    static void ApplyInstanceJava(Plan p,GameProfile g,bool online){
        string mode=g.ResolvedJavaMode;string global=DefaultJava??"";
        if(mode=="inherit"&&global.Length>0){
            var local=LocalJavaProfile(g,global);
            p.Java=global;p.Local=local;p.JavaPinned=false;
            if(online)VerifyLocal(local,false);
            return;
        }
        if(mode=="custom"){
            p.Java=g.java;p.Local=g;p.JavaPinned=true;
            if(online)VerifyLocal(g,true);
            return;
        }
        // 自动：安装流程保留 Local=null，交给 LibraryJava 记录 jre 元数据并算出准备目录。
        if(online)return;
        string found=FindPreparedJava(p.Root,MajorFor(g.mc));
        if(found!=null){p.Java=found;p.Local=LocalJavaProfile(g,found);p.JavaPinned=false;}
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
        Need(profile.serverId==id&&profile.mc==pack.Minecraft&&profile.loader==pack.Loader,"服务器与版本版本不匹配。");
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
