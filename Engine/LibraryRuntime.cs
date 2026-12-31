using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace Starpost {
public static partial class Engine {
    const string LoaderApi="https://meta.fabricmc.net/v2/versions/loader/",MavenBase="https://maven.fabricmc.net/";
    const string Temurin21Api="https://api.adoptium.net/v3/assets/latest/21/hotspot?architecture=x64&image_type=jre&os=windows&vendor=eclipse";
    static bool LibraryMC(string mc){
        return Regex.IsMatch(mc??"",@"\A(?:1\.20\.[156]|1\.21(?:\.[1-9][0-9]{0,2})?|26\.[1-9][0-9]?(?:\.[1-9][0-9]?)?)\z");
    }
    static bool LibraryLoader(string mc,string l){
        return Regex.IsMatch(l??"",@"\A0\.(?:1[6-9]|[2-9][0-9])\.(?:0|[1-9][0-9]{0,2})\z") &&
            (!mc.StartsWith("26.")||new Version(l)>=new Version("0.18.0"));
    }
    internal static void CheckLibraryVersion(string mc,string loader){
        Need(LibraryMC(mc),"支持 1.20.1、1.20.5、1.20.6、1.21 系列和 26 系列正式版。");
        if(loader.StartsWith("quilt-",StringComparison.Ordinal)){
            Need(!mc.StartsWith("26.")&&QuiltVersion(loader.Substring(6)),"Quilt 仅限可核对的 1.20 或 1.21 系列稳定版。");return;
        }
        Need(loader==""||LibraryLoader(mc,loader)||ForgeTarget(mc,loader)!=null,"当前加载器版本未核准。请选择列表中的正式配对，或只管理本地文件。");
    }
    static string LibraryText(string url,CancellationToken ct,int max=4194304){
        using(var ms=new MemoryStream()){
            Read(url,0,max,ct,(s,resume)=>Copy(s,ms,max,ct));
            return new UTF8Encoding(false,true).GetString(ms.ToArray());
        }
    }
    static IEnumerable<Map> LibraryRows(string url,CancellationToken ct){
        var s=new JavaScriptSerializer{MaxJsonLength=4194304,RecursionLimit=48};
        return ((object[])s.DeserializeObject(LibraryText(url,ct))).Cast<Map>();
    }
    internal static string[] LibraryVersions(CancellationToken ct){
        try{
            return ((object[])Manifest(ct)["versions"]).Cast<Map>().Where(x=>(string)x["type"]=="release"&&LibraryMC((string)x["id"]))
                .Select(x=>(string)x["id"]).Distinct().ToArray();
        }catch{ct.ThrowIfCancellationRequested();throw new IOException("无法读取 Mojang 正式版列表，稍后可重试。");}
    }
    internal static string[] LibraryLoaders(string mc,CancellationToken ct){
        CheckLibraryVersion(mc,"");
        try{
            return LibraryRows(LoaderApi+mc,ct).Select(x=>(Map)x["loader"])
                .Where(x=>x.ContainsKey("stable")&&true.Equals(x["stable"])&&LibraryLoader(mc,x["version"] as string))
                .Select(x=>(string)x["version"]).Distinct().ToArray();
        }catch{ct.ThrowIfCancellationRequested();throw new IOException("无法确认该版本的 Fabric 加载器，未切换为原版。");}
    }
    static void LibraryJava(Plan p,CancellationToken ct,bool online){
        if(p.Major==25)return;
        if(online){
            var entry=LibraryRows(Temurin21Api.Replace("/21/","/"+p.Major+"/"),ct).Single(x=>(string)x["vendor"]=="eclipse"&&Convert.ToInt32(((Map)x["version"])["major"])==p.Major);
            var b=(Map)entry["binary"];
            Need((string)b["architecture"]=="x64"&&(string)b["os"]=="windows"&&(string)b["image_type"]=="jre"&&
                 (string)b["jvm_impl"]=="hotspot","未找到适配的 Windows x64 Java "+p.Major+"。");
            var package=(Map)b["package"];
            p.MetaLock["jre"]=new Map{{"link",package["link"]},{"size",package["size"]},{"checksum",package["checksum"]}};
        }
        var j=(Map)p.MetaLock["jre"];
        p.RuntimeUrl=(string)j["link"];p.RuntimeHash=(string)j["checksum"];p.RuntimeSize=Convert.ToInt64(j["size"]);
        Need(Regex.IsMatch(p.RuntimeUrl,@"\Ahttps://github\.com/adoptium/temurin21-binaries/releases/download/jdk-21(?:\.[0-9]+)*(?:%2[Bb]|\+)[0-9]+/OpenJDK21U-jre_x64_windows_hotspot_21[0-9._]+\.zip\z".Replace("21",p.Major.ToString())) &&
             Regex.IsMatch(p.RuntimeHash,@"\A[0-9a-f]{64}\z")&&p.RuntimeSize>10000000 && p.RuntimeSize<=180000000,
             "Java "+p.Major+" 官方软件包来源或摘要不符合要求。");
        p.RuntimeBase="runtime/"+p.Major+"-"+p.RuntimeHash.Substring(0,16);
        p.Java=Child(p.Root,p.RuntimeBase+"/bin/javaw.exe");
    }
    static void LibraryFabric(Plan p,CancellationToken ct,bool online){
        if(p.Loader=="0.20.1"&&Releases.ContainsKey(p.Version)){
            p.FabricProfile();
            p.FabricArgs.AddRange(new[]{"-XX:+UnlockDiagnosticVMOptions","-XX:-UseBASE64Intrinsics","-DFabricMcEmu= net.minecraft.client.main.Main "});
            return;
        }
        bool quilt=p.Loader.StartsWith("quilt-",StringComparison.Ordinal);
        var release=quilt?p.Loader.Substring(6):p.Loader;
        if(online)p.MetaLock["profile"]=Json(LibraryText((quilt?QuiltApi:LoaderApi)+p.Version+"/"+release+"/profile/json",ct));
        var profile=(Map)p.MetaLock["profile"];
        Need((string)profile["inheritsFrom"]==p.Version && (string)profile["mainClass"]==(quilt?QuiltKnot:Knot),"加载器启动类或游戏版本不支持。");
        if(profile.ContainsKey("arguments")){
            foreach(var arg in (Map)profile["arguments"]){
                Need(arg.Key=="game"||arg.Key=="jvm","该 Fabric 配置使用未知启动要求。");
                foreach(var a in (object[])arg.Value){
                    var s=a as string;
                    Need(arg.Key=="jvm" && (s=="-XX:+UnlockDiagnosticVMOptions"||s=="-XX:-UseBASE64Intrinsics"||
                         s=="-DFabricMcEmu= net.minecraft.client.main.Main "||s=="-DFabricMcEmu= net.minecraft.client.main.Main"),"该 Fabric 需额外启动参数，暂不支持。");
                    p.FabricArgs.Add(s);
                }
            }
        }
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(Map lib in (object[])profile["libraries"]){
            string[] g=((string)lib["name"]).Split(':');
            string repo=(string)lib["url"];
            Need(g.Length==3 && (g[0]=="org.quiltmc"?quilt&&repo==QuiltMaven:repo==MavenBase) && seen.Count<32 &&
                ((quilt&&g[0]=="org.quiltmc"&&new[]{"quilt-json5","quilt-config","quilt-loader","hashed","quilt-base"}.Contains(g[1])) ||
                (g[0]=="org.ow2.asm"&&Regex.IsMatch(g[1],@"\Aasm(?:-analysis|-tree|-util|-commons)?\z")) ||
                 (g[0]=="net.fabricmc"&&new[]{"intermediary","sponge-mixin","fabric-loader","tiny-mappings-parser","mapping-io","tiny-remapper","access-widener","class-tweaker"}.Contains(g[1]))) &&
                Regex.IsMatch(g[2],@"\A[0-9A-Za-z][A-Za-z0-9_+.-]{0,59}\z") &&
                seen.Add(g[1]) && (g[1]!="fabric-loader"||!quilt&&g[2]==release) && (g[1]!="quilt-loader"||g[2]==release) && (g[1]!="intermediary"&&g[1]!="hashed"||g[2]==p.Version),"无法识别 加载器的库或配对。");
            string rel=g[0].Replace('.','/')+"/"+g[1]+"/"+g[2]+"/"+g[1]+"-"+g[2]+".jar";
            string file=Child(p.Root,"libraries/"+rel),url=repo+rel;
            var key=lib.ContainsKey("sha256")?"sha256":"sha1";
            if(online&&!lib.ContainsKey(key))lib[key]=LibraryText(url+".sha1",ct,512).Trim().ToLowerInvariant();
            var digest=lib[key] as string;
            Need(digest!=null&&digest.Length==(key=="sha256"?64:40),"Fabric 库缺少发行摘要。");
            long bytes=lib.ContainsKey("size")?Convert.ToInt64(lib["size"]):0;
            Need(bytes>=0&&bytes<=33554432,"Fabric 库大小不受支持。");
            p.Jars.Add(new Item(file,url,digest,bytes));
        }
        Need(seen.Contains(quilt?"quilt-loader":"fabric-loader")&&(!quilt||seen.Contains("hashed"))&&seen.Contains("asm")&&seen.Contains("sponge-mixin")&&
            (p.Major==25||seen.Contains("intermediary")),"加载器运行库不完整，未降级。");
    }
    static byte[] LibraryEntropy(Plan p){
        return Encoding.UTF8.GetBytes("Starpost.Library.1|"+p.Game+"|"+p.Version+"|"+p.Loader);
    }
    static void SaveLibraryLock(Plan p){
        var json=new JavaScriptSerializer().Serialize(p.MetaLock);
        byte[] data=ProtectedData.Protect(Encoding.UTF8.GetBytes(json),LibraryEntropy(p),DataProtectionScope.CurrentUser);
        File.WriteAllBytes(p.Seal+".part",data);
        WriteAtomic(p.Seal+".part",p.Seal);
    }
    static Plan LibraryPlan(string root,string id,string mc,string loader,bool online,CancellationToken ct){
        CheckLibraryVersion(mc,loader);
        Need(Regex.IsMatch(id??"",@"\A[0-9A-Fa-f]{32}\z"),"请选择有效的游戏实例。");
        var target=ForgeTarget(mc,loader);
        var p=new Plan(root,mc,false){Library=true,Loader=loader,Forge=target,Fabric=loader!=""&&target==null,Major=MajorFor(mc)};
        var dir=Child(p.Root,"library/"+id.ToLowerInvariant());
        p.Game=Child(dir,"game");p.ModDir=Child(p.Game,"mods");p.Native=Child(p.Game,"natives");
        p.Marker=Child(dir,".runtime-ready");p.Seal=Child(dir,"runtime.seal");p.PackId="library-"+(p.Loader!=""?p.Loader:"vanilla");
        foreach(string f in new[]{p.Game,p.ModDir,p.Native,p.Seal,p.Marker,p.Seal+".part",p.Marker+".part"})Plan.Ordinary(f);
        if(online){
            string hash;
            if(!Releases.TryGetValue(mc,out hash))hash=Release(Manifest(ct),mc);
            if(p.Fabric && !(Releases.ContainsKey(mc)&&loader=="0.20.1"))
                Need(loader.StartsWith("quilt-",StringComparison.Ordinal)?QuiltReleases(mc,ct).Contains(loader.Substring(6)):LibraryLoaders(mc,ct).Contains(loader),"官方未列出所选加载器配对，未安装。");
            p.MetaLock=new Map{{"game",hash}};
        }else{
            Need(File.Exists(p.Seal)&&new FileInfo(p.Seal).Length<=2097152,"请先安装此实例。");
            p.MetaLock=Json(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(p.Seal),LibraryEntropy(p),DataProtectionScope.CurrentUser)));
        }
        InstanceSettings(p,Starpost.Library.SettingsFor(root,id),online);
        if(p.Local==null)LibraryJava(p,ct,online);
        return p;
    }
    internal static bool HasReadyRecord(string root,string id){
        if(!Regex.IsMatch(id??"",@"\A[0-9a-f]{32}\z"))return false;
        return File.Exists(Child(root,"library/"+id+"/.runtime-ready"));
    }
    internal static bool LibraryReady(string root,string id,string mc,string loader){
        try{
            var p=LibraryPlan(root,id,mc,loader,false,CancellationToken.None);
            return Directory.Exists(p.Game)&&Installed(p)&&(AudioPending(root,Starpost.Library.SettingsFor(root,id))==0||p.DeferMusic)&&(p.Forge==null||ForgeReady(p));
        }catch{return false;}
    }
    internal static int InstallLibrary(string root,string id,string mc,string loader,string channel,Action<string,int> progress,CancellationToken ct,string approvedInstaller=null,bool later=false){
        try{
            progress("核对正式版、加载器和运行时来源",1);
            using(Lock(Base(root,mc))){
                var p=LibraryPlan(root,id,mc,loader,true,ct);
                Need(p.Forge==null||approvedInstaller==p.Forge.Hash,"须先确认本次官方安装器。");
                p.Source=channel=="official"||channel=="bmclapi"?channel:"auto";
                p.DeferMusic=later;p.Load(ct,true);
                Deploy(p,progress,ct);
                if(p.Deferred>0){progress("可选音频待补 "+p.Deferred+" 项",99);return p.Deferred;}
            }
            progress("实例已安装，启动前将再次校验",100);return 0;
        }catch(Exception ex){
            ct.ThrowIfCancellationRequested();
            var reason=ex.GetBaseException() as InvalidDataException;
            throw new IOException(reason==null?"无法核验或安装游戏、Java 或加载器，请检查网络、版本配对和目录。":reason.Message);
        }
    }
    internal static Process LaunchLibrary(string root,string id,string mc,string loader,GameAccount account,string address=""){
        Plan p;
        try{p=LibraryPlan(root,id,mc,loader,false,CancellationToken.None);}
        catch{throw new IOException("实例运行时索引缺失或不匹配，请修复该实例。");}
        var g=Starpost.Library.SettingsFor(root,id);
        Need(!g.handoff&&!g.archived&&(AudioPending(root,g)==0||p.DeferMusic),"请先补齐资源或明确选择稍后补齐。");
        Starpost.Library.RequireClosed(root,g);
        if(g.serverId!=null)Starpost.Library.CheckManaged(root,g);
        return Start(p,address,account);
    }
}
}
