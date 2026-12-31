using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Starpost {
public static partial class Engine {
    const string QuiltApi="https://meta.quiltmc.org/v3/versions/loader/",QuiltMaven="https://maven.quiltmc.org/repository/release/";
    const string QuiltKnot="org.quiltmc.loader.impl.launch.knot.KnotClient";
    const string ForgeMain="cpw.mods.bootstraplauncher.BootstrapLauncher";
    static bool QuiltVersion(string v){return Regex.IsMatch(v??"",@"\A0\.(?:2[0-9]|[3-9][0-9])\.[0-9]{1,3}\z");}
    static string[] QuiltReleases(string mc,CancellationToken ct){
        CheckLibraryVersion(mc,"");Need(!mc.StartsWith("26."),"该版暂未开通 Quilt 准备。");
        return LibraryRows(QuiltApi+mc,ct).Select(m=>(Map)m["loader"]).Select(v=>(string)v["version"])
            .Where(QuiltVersion).Distinct().OrderByDescending(s=>new Version(s)).ToArray();
    }
    internal static string[] Available(string mc,string platform,CancellationToken ct){
        if(platform=="Quilt")return QuiltReleases(mc,ct);
        if(platform=="Fabric")return LibraryLoaders(mc,ct);
        return ForgePins.Where(x=>x.Game==mc&&x.Kind==platform).Select(x=>x.Rev).OrderByDescending(x=>new Version(x)).ToArray();
    }
    internal sealed class ForgePin {
        internal readonly string Kind,Game,Rev,Hash,Url,Id;
        internal readonly int Bytes;
        internal ForgePin(string kind,string game,string rev,string sha,int bytes){
            Kind=kind;Game=game;Rev=rev;Hash=sha;Bytes=bytes;
            bool neo=kind=="NeoForge";
            string key=neo?rev:game+"-"+rev;
            Url=(neo?"https://maven.neoforged.net/releases/net/neoforged/neoforge/":"https://maven.minecraftforge.net/net/minecraftforge/forge/")+
                key+"/"+(neo?"neoforge":"forge")+"-"+key+"-installer.jar";
            Id=neo?"neoforge-"+rev:game+"-forge-"+rev;
        }
    }
    internal static ForgePin ForgeTarget(string mc,string code){
        return ForgePins.FirstOrDefault(x=>x.Game==mc&&x.Kind.ToLowerInvariant()+"-"+x.Rev==code);
    }
    // Arguments, artifact paths and entrypoint come only from the pinned official
    // installer. The user's modpack and installed launcher profile cannot supply any.
    static Map Embedded(ZipArchive z,string path){
        var item=z.GetEntry(path);
        Need(item!=null&&item.Length>0&&item.Length<2097152&&z.Entries.Count(x=>x.FullName==path)==1,"官方安装器的版本信息不完整。");
        using(var sr=new StreamReader(item.Open(),new UTF8Encoding(false,true)))return Json(sr.ReadToEnd());
    }
    static Map ReadPinned(string file,ForgePin pin,out Map data){
        Plan.Ordinary(file);
        Need(Good(file,pin.Bytes,pin.Hash),"官方加载器校验不符，未执行。");
        using(var z=ZipFile.OpenRead(file)){
            var d=Embedded(z,"install_profile.json");var v=Embedded(z,"version.json");
            Need((string)d["minecraft"]==pin.Game&&(string)d["version"]==pin.Id&&(string)v["id"]==pin.Id&&
                (string)v["inheritsFrom"]==pin.Game&&(string)v["mainClass"]==ForgeMain,"官方安装器与指定版本不匹配。");
            data=(Map)d["data"];return v;
        }
    }
    static string ForgeHome(Plan p){
        string id=(string)p.MetaLock["forgePath"];
        Need(Regex.IsMatch(id,@"\A[0-9a-f]{16}\z")&&(string)p.MetaLock["forgeHash"]==p.Forge.Hash,"当前加载器与本机记录不符。");
        var dir=Child(p.Root,"loaders/"+id);Plan.Ordinary(dir);return dir;
    }
    static bool ForgeReady(Plan p){
        string home=ForgeHome(p);
        var built=(Map)p.MetaLock["builtJars"];
        if(built.Count<10||built.Count>1024)return false;
        string profile="versions/"+p.Forge.Id+"/"+p.Forge.Id+".json";
        foreach(string rel in new[]{"installer.jar",profile,p.Forge.Id+".jar"}.Concat(built.Keys.Select(k=>"libraries/"+k))){
            string file=Child(home,rel);
            var fi=new FileInfo(file);
            if(!fi.Exists||fi.Length<=0||(fi.Attributes&FileAttributes.ReparsePoint)!=0||
               rel=="installer.jar"&&fi.Length!=p.Forge.Bytes||
               rel==p.Forge.Id+".jar"&&fi.Length!=new FileInfo(p.Client).Length)return false;
        }
        return true;
    }
    static string State(string home,string dir){
        var p=Child(home,dir);Plan.Ordinary(p);Directory.CreateDirectory(p);return p;
    }
    static void InvokeOfficial(Plan p,string dir,string installer,CancellationToken ct){
        string java=Path.Combine(Path.GetDirectoryName(p.Java),"java.exe");Plan.Ordinary(java);Need(File.Exists(java),"便携 Java 不完整。");
        var home=State(dir,"home");var temp=State(dir,"tmp");
        string[] args={"-Djava.awt.headless=true","-Duser.home="+home,"-Djava.io.tmpdir="+temp,"-jar",installer,"--installClient",dir};
        var psi=new ProcessStartInfo(java,String.Join(" ",args.Select(Quote))){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=dir,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        // Use fresh paths. No implicit profile discovery or inherited Java launch flags.
        var env=psi.EnvironmentVariables;env.Clear();
        string win=Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        env["SystemRoot"]=env["WINDIR"]=win;env["TEMP"]=env["TMP"]=temp;
        env["APPDATA"]=env["LOCALAPPDATA"]=env["USERPROFILE"]=home;
        env["JAVA_HOME"]=Path.GetDirectoryName(Path.GetDirectoryName(java));
        env["PATH"]=Path.GetDirectoryName(java)+";"+Environment.SystemDirectory+";"+win;
        ct.ThrowIfCancellationRequested();
        using(var held=new FileStream(installer,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Need(Digest(held,64)==p.Forge.Hash,"安装器在确认后发生变化。");
            using(var process=new Process{StartInfo=psi}){
                process.OutputDataReceived+=(s,e)=>{};process.ErrorDataReceived+=(s,e)=>{};
                Need(process.Start(),"官方安装器未能启动。");process.StandardInput.Close();
                process.BeginOutputReadLine();process.BeginErrorReadLine();var clock=Stopwatch.StartNew();
                while(!process.WaitForExit(250)){
                    if(!ct.IsCancellationRequested&&clock.Elapsed.TotalMinutes<15)continue;
                    try{process.Kill();process.WaitForExit(5000);}catch{}
                    ct.ThrowIfCancellationRequested();throw new InvalidDataException("官方安装器超时，临时目录已隔离，未采用不完整环境。");
                }
                Need(process.ExitCode==0,"官方加载器没有完成准备。请检查网络和可用空间，也可以使用正版接力。");
            }
        }
    }
    static IEnumerable<string> LibraryJars(string dir,int level){
        Plan.Ordinary(dir);Need(level<25,"运行库目录嵌套过深。");
        foreach(string path in Directory.EnumerateFileSystemEntries(dir)){
            Plan.Ordinary(path);
            if(Directory.Exists(path)){foreach(var child in LibraryJars(path,level+1))yield return child;}
            else if(path.EndsWith(".jar",StringComparison.OrdinalIgnoreCase))yield return path;
        }
    }
    static Map LocalHashes(string libs,CancellationToken ct){
        var hashes=new Map(StringComparer.OrdinalIgnoreCase);long total=0;
        foreach(var file in LibraryJars(libs,0)){
            ct.ThrowIfCancellationRequested();
            var info=new FileInfo(file);total+=info.Length;
            Need(info.Length>0&&total<(2L<<30)&&hashes.Count<1024,"安装器产物超出范围。");
            string rel=file.Substring(libs.Length+1).Replace('\\','/');
            Need(Child(libs,rel)==file,"安装器产物路径不合法。");
            using(var stream=File.OpenRead(file))hashes.Add(rel,Digest(stream,64));
        }
        return hashes;
    }
    static string OutputPath(Map data,string key){
        string s=(string)((Map)data[key])["client"];
        Need(s.StartsWith("[")&&s.EndsWith("]"),"无法识别加载器输出。");
        var x=s.Substring(1,s.Length-2).Split(':');
        Need(x.Length==4,"加载器输出缺少分类。");
        return x[0].Replace('.','/')+"/"+x[1]+"/"+x[2]+"/"+x[1]+"-"+x[2]+"-"+x[3]+".jar";
    }
    // install_profile.json lists tools and patch inputs. The official version.json can require additional runtime JARs.
    static IEnumerable<Item> ProfileLibraries(Map profile,string libs){
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(Map lib in (object[])profile["libraries"]){
            Map a=(Map)((Map)lib["downloads"])["artifact"];
            string rel=(string)a["path"],file=Child(libs,rel),url=(string)a["url"];
            Need(rel.EndsWith(".jar",StringComparison.Ordinal)&&seen.Add(rel)&&seen.Count<=256,"官方库路径不合法或有重复。");
            Need(url=="https://maven.minecraftforge.net/"+rel||url=="https://maven.neoforged.net/releases/"+rel||
                url=="https://libraries.minecraft.net/"+rel,"加载器的运行库来源未经核准。");
            long size=Convert.ToInt64(a["size"]);Need(size>0,"官方版本库缺少长度。");
            Plan.Ordinary(file);Plan.Ordinary(file+".part");
            yield return new Item(file,url,(string)a["sha1"],size);
        }
    }
    static void PrepareForge(Plan p,Action<string,int> progress,CancellationToken ct){
        var pin=p.Forge;
        p.MetaLock["forgePath"]=Guid.NewGuid().ToString("N").Substring(0,16);
        p.MetaLock["forgeHash"]=pin.Hash;
        string dir=ForgeHome(p);
        Need(!Directory.Exists(dir)&&dir.Length<=143,"请改选较短的本机游戏目录。");
        Directory.CreateDirectory(dir);
        string jar=Child(dir,"installer.jar");
        progress("校验 "+pin.Kind+" "+pin.Rev+" 官方安装器",96);
        var artifact=new Item(jar,pin.Url,pin.Hash,pin.Bytes);artifact.Ensure(ct,true);
        Map data;var profile=ReadPinned(jar,pin,out data);
        string vanilla=State(dir,"versions/"+p.Version);
        File.Copy(p.Client,Child(vanilla,p.Version+".jar"));
        File.Copy(Child(p.Root,"versions/"+p.Version+"/official.json"),Child(vanilla,p.Version+".json"));
        File.WriteAllText(Child(dir,"launcher_profiles.json"),"{\"profiles\":{}}",new UTF8Encoding(false));
        progress("正在独立目录运行已确认的 "+pin.Kind+" 客户端安装器",97);
        InvokeOfficial(p,dir,jar,ct);ct.ThrowIfCancellationRequested();
        progress("核对生成的客户端补丁和运行库",99);
        var libs=Child(dir,"libraries");
        foreach(var lib in ProfileLibraries(profile,libs)){
            ct.ThrowIfCancellationRequested();
            if(File.Exists(lib.FileName))Need(lib.Valid(),"官方安装器生成的依赖与版本摘要不符。");
            else lib.Ensure(ct,true);
        }
        var snapshots=LocalHashes(libs,ct);p.MetaLock["builtJars"]=snapshots;
        // BootstrapLauncher must ignore the unpatched vanilla client JAR via the version_name rule.
        File.Copy(p.Client,Child(dir,pin.Id+".jar"));
        LoadForge(p);
    }
    static void LoadForge(Plan p){
        Map data;var dir=ForgeHome(p);var pin=p.Forge;
        var profile=ReadPinned(Child(dir,"installer.jar"),pin,out data);
        string output=Child(dir,"versions/"+pin.Id+"/"+pin.Id+".json");
        Plan.Ordinary(output);
        Need(File.Exists(output)&&new FileInfo(output).Length<2097152&&
            (string)Json(File.ReadAllText(output))["id"]==pin.Id,"未生成指定的客户端环境。");
        string libs=Child(dir,"libraries");
        var persisted=(Map)p.MetaLock["builtJars"];
        var current=LocalHashes(libs,CancellationToken.None);
        Need(current.Count==persisted.Count&&current.All(x=>persisted.ContainsKey(x.Key)&&(string)x.Value==(string)persisted[x.Key]),"加载器文件已变化，请重新准备。");
        foreach(var key in new[]{"MC_EXTRA","PATCHED"}){
            var rel=OutputPath(data,key);Need(current.ContainsKey(rel),"官方安装器未生成必要的客户端补丁。");
            if(data.ContainsKey(key+"_SHA")){
                var hash=((string)((Map)data[key+"_SHA"])["client"]).Trim('\'');
                Need(hash.Length==40&&Good(Child(libs,rel),0,hash),"生成的补丁与官方声明不一致。");
            }
        }
        var entries=ProfileLibraries(profile,libs).ToList();
        foreach(var dep in entries)Need(dep.Valid(),"官方版本库缺失或校验失败。");
        string universal=pin.Kind=="Forge"?"net/minecraftforge/forge/"+pin.Game+"-"+pin.Rev+"/forge-"+pin.Game+"-"+pin.Rev+"-universal.jar":
            "net/neoforged/neoforge/"+pin.Rev+"/neoforge-"+pin.Rev+"-universal.jar";
        Need(current.ContainsKey(universal),"缺少指定加载器的运行文件，已停止。");
        Need(entries.Count>=10,"官方依赖库不完整。");
        var args=(Map)profile["arguments"];
        foreach(string arg in (object[])args["jvm"]){
            var value=arg.Replace("$"+"{version_name}",pin.Id).Replace("$"+"{library_directory}",libs).Replace("$"+"{classpath_separator}",";");
            Need(value.IndexOf('$')<0,"不支持此启动占位符。");p.FabricArgs.Add(value);
        }
        p.LaunchVersion=pin.Id;
        foreach(string arg in (object[])args["game"])p.LoaderGame.Add(arg);
        var original=p.Jars.Single(j=>j.FileName==p.Client);
        string client=Child(dir,pin.Id+".jar");Plan.Ordinary(client);
        Need(Good(client,original.Size,original.Hash),"本体副本已变化，请重新准备。");
        var names=new HashSet<string>(entries.Select(j=>ArtifactId(j.FileName)),StringComparer.OrdinalIgnoreCase);
        foreach(var j in p.Jars)if(j!=original&&!names.Contains(ArtifactId(j.FileName)))entries.Add(j);
        entries.Add(new Item(client,"",original.Hash,original.Size));p.Jars=entries;
    }
    static string ArtifactId(string path){
        string group=Path.GetDirectoryName(Path.GetDirectoryName(path));
        return Path.GetFileName(group);
    }
}
}
