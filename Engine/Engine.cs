// Starpost / Windows x64. No profile discovery, shell invocation or account persistence.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Starpost {
public static class Engine {
    static Engine() {
        // csc's legacy target can otherwise negotiate TLS 1.0 on .NET Framework.
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
    }
    const string Pin="26.4.1", PinHash="9e644161ef390571bf01f72f722d6a428aedbbfd";
    const string PackHash="f4b18447c7e517e3bc7f30efa4f4c99539d8e88508c6fc1f673a4b8e855da7a6";
    const string Meta="https://piston-meta.mojang.com/", Data="https://piston-data.mojang.com/v1/objects/";
    const string Temurin="https://github.com/adoptium/temurin25-binaries/releases/download/jdk-25.0.5.1%2B2/OpenJDK25U-jre_x64_windows_hotspot_25.0.5.1_2.zip";
    const string JreHash="3260a1b9899f30ac80d737daafc053042c525249f52d066101fbf81d78d73f25";
    const string Main="net.minecraft.client.main.Main", Knot="net.fabricmc.loader.impl.launch.knot.KnotClient";
    public static string Channel="auto";
    const string Mirror="https://bmclapi2.bangbang93.com/";
    static readonly Dictionary<string,string> Releases=new Dictionary<string,string>{
        {"26.1","3dd6e2a5e2bda4005153690ae8007ba65ea59f5e"},
        {"26.1.1","f03c4cf3db4b169c16118ee15b87447265d5a374"},
        {"26.1.2","895e3cb889ec35a202e0ff6aa20e909154895a35"},
        {"26.2","0bbb47da5ac1ca531f54c4c0152f80571068fab2"},
        {"26.3","bf32ea63c2916b974ab4eaa7af9b7b5a333b6448"},
        {"26.4","f0190f5f04fb8e549dbb7daff8a58763d07aba77"},
        {Pin,PinHash}
    };
    static readonly string Pack=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"client\Starpost.mrpack");
    static readonly Regex VersionPattern=new Regex(@"\A[0-9]{1,3}(\.[0-9]{1,3}){1,3}\z");
    static void Need(bool yes,string why) { if(!yes)throw new InvalidDataException(why); }
    static Map Json(string text) {
        return (Map)new JavaScriptSerializer{MaxJsonLength=8*1024*1024,RecursionLimit=64}.DeserializeObject(text);
    }
    static string Hex(byte[] hash) {return BitConverter.ToString(hash).Replace("-","").ToLowerInvariant();}
    static string Digest(Stream input,int n) {
        using(HashAlgorithm hash=n==40?(HashAlgorithm)SHA1.Create():n==64?(HashAlgorithm)SHA256.Create():SHA512.Create())
            return Hex(hash.ComputeHash(input));
    }
    static bool Good(string file,long bytes,string hash) {
        if(!File.Exists(file) || (bytes>0 && new FileInfo(file).Length!=bytes))return false;
        using(var stream=File.OpenRead(file))return Digest(stream,hash.Length)==hash;
    }
    static string Child(string dir,string path) {
        Need(Regex.IsMatch(path,@"\A[a-zA-Z0-9_.+\-/]+\z") && !path.StartsWith("/") && !path.Contains("..")
            && !path.Contains("/./") && !path.Contains("//"),"下载清单包含无效路径。");
        return Path.Combine(dir,path.Replace('/','\\'));
    }
    static string Base(string root,string version) {
        Need(VersionPattern.IsMatch(version??""),"请选择正式版本号。");
        Need(Environment.Is64BitOperatingSystem && !String.Equals(Environment.GetEnvironmentVariable("PROCESSOR_ARCHITECTURE"),"ARM64",StringComparison.OrdinalIgnoreCase),
             "此版需要 Windows x64。");
        Need(!String.IsNullOrWhiteSpace(root) && Path.IsPathRooted(root) && root.IndexOfAny(new[]{';','"','*','?'})<0,
             "请选择不含分号的本机安装目录。");
        string path=Path.GetFullPath(root);
        Need(path.Length<=120 && Regex.IsMatch(path,@"\A[A-Za-z]:\\") &&
             Encoding.Default.GetString(Encoding.Default.GetBytes(path))==path,
             "当前 Java 游戏数据目录过长或含系统无法识别的字符。请在设置中改选较短的本机英文目录。");
        return path;
    }
    static void WriteAtomic(string next,string dest) {
        if(File.Exists(dest))File.Replace(next,dest,null);else File.Move(next,dest);
    }
    // BMCLAPI aliases never authorize arbitrary redirects or receive user credentials.
    static bool MirrorHop(Uri from,Uri to,string hash,int code) {
        if(code!=302 || from.Host!="bmclapi2.bangbang93.com" || hash==null || hash.Length!=40 ||
           to.Scheme!="https" || !to.IsDefaultPort || to.UserInfo!="" || to.Fragment!="")return false;
        if(to.Host=="bmclapi2.bangbang93.com")return from.AbsolutePath.StartsWith("/version/") &&
            to.AbsolutePath=="/v1/objects/"+hash+"/client.jar";
        return (to.Host=="bmclapi3.mcsw.io" || to.Host=="bmclapi21.sakura.sld.tw" ||
                to.Host=="bmclapi22.sakura.sld.tw") && to.AbsolutePath=="/download/"+hash;
    }
    static void Read(string source,long offset,long limit,CancellationToken ct,Action<Stream,bool> consume,string mirrorHash=null) {
        var uri=new Uri(source);
        for(int hop=0;hop<4;hop++) {
            ct.ThrowIfCancellationRequested();
            var req=(HttpWebRequest)WebRequest.Create(uri);
            req.UserAgent="Starpost/3.0";req.Timeout=source.StartsWith(Mirror)?12000:45000;req.ReadWriteTimeout=req.Timeout;
            req.AllowAutoRedirect=false;req.ServicePoint.ConnectionLimit=14;
            if(offset>0)req.AddRange(offset);
            using(ct.Register(req.Abort))
            using(var res=(HttpWebResponse)req.GetResponse()) {
                int status=(int)res.StatusCode;
                if(status>=300 && status<=399) {
                    var previous=uri;
                    uri=new Uri(uri,res.Headers["Location"]);
                    Need(uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo=="" &&
                        ((source==Temurin && (uri.Host=="release-assets.githubusercontent.com" || uri.Host=="objects.githubusercontent.com")) ||
                         (source.StartsWith(Mirror,StringComparison.Ordinal) && MirrorHop(previous,uri,mirrorHash,status))),
                        "下载来源发生变化，请更新启动器。");
                    continue;
                }
                bool append=offset>0 && status==206 && (res.Headers["Content-Range"]??"").StartsWith("bytes "+offset+"-");
                Need((status==200 || append) && res.ContentLength<=limit,"下载响应不符合原始清单。");
                using(var body=res.GetResponseStream())consume(body,append);
                return;
            }
        }
        throw new IOException("下载跳转过多。");
    }
    static void Copy(Stream input,Stream output,long max,CancellationToken ct) {
        byte[] buffer=new byte[65536];
        for(;;) {
            ct.ThrowIfCancellationRequested();
            int n=input.Read(buffer,0,buffer.Length);
            if(n==0)return;
            Need(output.Position+n<=max,"文件超出官方清单规定的大小。");
            output.Write(buffer,0,n);
        }
    }
    static Map Manifest(CancellationToken ct) {
        using(var data=new MemoryStream()) {
            Read(Meta+"mc/game/version_manifest_v2.json",0,8388608,ct,(body,append)=>Copy(body,data,8388608,ct));
            return Json(Encoding.UTF8.GetString(data.ToArray()));
        }
    }
    static string Release(Map manifest,string version) {
        Need(VersionPattern.IsMatch(version??""),"官方版本号格式异常。");
        var row=((object[])manifest["versions"]).Cast<Map>().SingleOrDefault(r=>(string)r["id"]==version && (string)r["type"]=="release");
        Need(row!=null,"未列入 Mojang 正式版。");
        string hash=(string)row["sha1"];
        Need(Regex.IsMatch(hash,@"\A[0-9a-f]{40}\z") && (string)row["url"]==Meta+"v1/packages/"+hash+"/"+version+".json","版本信息来源异常。");
        return hash;
    }
    public static string Latest(CancellationToken ct) {
        try {
            var m=Manifest(ct); string v=(string)((Map)m["latest"])["release"]; Release(m,v); return v;
        } catch {ct.ThrowIfCancellationRequested();throw new IOException("无法核实 Mojang 最新正式版，请检查网络或使用发行版。");}
    }

    sealed class Item {
        public string FileName,Url,Hash,Second,Alternate,Reuse,Backup;
        public bool PreferMirror;
        public Action<bool> Switched;
        public long Size;
        public Item(string file,string url,string hash,long size) {
            Need(Regex.IsMatch(hash,@"\A(?:[0-9a-f]{40}|[0-9a-f]{64}|[0-9a-f]{128})\z") &&
                 size>=0 && size<=1073741824,"下载项目缺少有效的校验信息。");
            FileName=file;Url=url;Hash=hash;Size=size;
        }
        public void Route(string channel,string path) {
            if(channel=="official" || Size<=0 || Hash.Length!=40)return;
            Alternate=Mirror+path;
            PreferMirror=channel=="bmclapi";
        }
        bool Matches(string file){return Good(file,Size,Hash) && (Second==null || Good(file,Size,Second));}
        public bool Valid(){return Matches(FileName);}
        public bool Reusable(){return Reuse!=null&&Matches(Reuse);}
        void Commit(string temp) {
            if(Backup!=null&&File.Exists(FileName)){
                Directory.CreateDirectory(Backup);
                File.Replace(temp,FileName,Child(Backup,Guid.NewGuid().ToString("N")+".jar.bak"));
            }else WriteAtomic(temp,FileName);
        }
        public void Ensure(CancellationToken ct,bool online) {
            ct.ThrowIfCancellationRequested();
            if(Valid())return;
            Need(online,"文件缺失或已变化，请先修复安装。");
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            string temp=FileName+".part";
            long max=Size==0?8388608:Size;
            if(Reusable()){
                File.Copy(Reuse,temp,true);
                Need(Matches(temp),"本机复用文件已变化，请重新核对。");
                ct.ThrowIfCancellationRequested();Commit(temp);return;
            }
            for(int i=0;i<3;i++) {
                ct.ThrowIfCancellationRequested();
                try {
                    long start=File.Exists(temp)?new FileInfo(temp).Length:0;
                    if(start>=max || i==2)start=0;
                    bool alternate=Alternate!=null && i==(PreferMirror?0:1);
                    if(i>0 && Alternate!=null && Switched!=null)Switched(alternate);
                    Read(alternate?Alternate:Url,start,max,ct,(body,append)=>{
                        using(var file=new FileStream(temp,append?FileMode.Append:FileMode.Create,FileAccess.Write,FileShare.None))
                            Copy(body,file,max,ct);
                    },alternate?Hash:null);
                    if(!Matches(temp)) {
                        File.Delete(temp);throw new IOException("校验失败。");
                    }
                    Commit(temp);return;
                } catch(Exception ex) {
                    ct.ThrowIfCancellationRequested();
                    if(i>=2 || (!(ex is WebException) && !(ex is IOException) && !(ex is InvalidDataException)))break;
                    ct.WaitHandle.WaitOne(400*(i+1));
                }
            }
            throw new InvalidDataException("下载或校验失败："+Path.GetFileName(FileName)+"。请检查网络和磁盘，重试会保留已校验的内容。");
        }
    }
    static Item Artifact(string path,string expected,Map m) {
        Need((string)m["url"]==expected,"下载地址与官方路径不一致。");
        return new Item(path,expected,(string)m["sha1"],Convert.ToInt64(m["size"]));
    }
    static bool Windows(Map lib) {
        if(!lib.ContainsKey("rules"))return true;
        bool ok=false;
        foreach(Map rule in (object[])lib["rules"]) {
            if(rule.ContainsKey("os")) {
                var os=(Map)rule["os"];
                if(os.ContainsKey("name") && (string)os["name"]!="windows")continue;
                if(os.ContainsKey("arch") && (string)os["arch"]!="amd64" && (string)os["arch"]!="x86_64")continue;
                Need(!os.ContainsKey("version")&&!os.ContainsKey("versionRange"),"新版本系统规则尚未适配。");
            }
            Need(!rule.ContainsKey("features"),"新版本库规则尚未适配。");
            ok=(string)rule["action"]=="allow";
        }
        return ok;
    }
    static string Fingerprint(byte[] raw) {
        using(var ms=new MemoryStream(raw))return Digest(ms,64);
    }
    static readonly byte[] Entropy=Encoding.UTF8.GetBytes("Starpost|"+Pin+"|0.20.1|"+PackHash);
    static byte[] CachedPack(string cache) {
        try {
            if(!File.Exists(cache) || new FileInfo(cache).Length>2097152)return null;
            var data=ProtectedData.Unprotect(File.ReadAllBytes(cache),Entropy,DataProtectionScope.CurrentUser);
            byte[] raw=data.Skip(64).ToArray();
            if(Encoding.ASCII.GetString(data,0,64)==Fingerprint(raw))return raw;
        }catch(Exception) { /* A copied or damaged update cannot authorize a download. */ }
        return null;
    }
    static void SavePack(string cache,byte[] raw) {
        byte[] content=Encoding.ASCII.GetBytes(Fingerprint(raw)).Concat(raw).ToArray();
        byte[] sealedPack=ProtectedData.Protect(content,Entropy,DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(cache));
        File.WriteAllBytes(cache+".part",sealedPack);
        WriteAtomic(cache+".part",cache);
    }

    sealed class Plan {
        public string Root,Version,Assets,Index,Game,Native,Log,Java,Marker,Client;
        public bool Fabric;
        public string Cache,PackId,ModDir,Server,Group,Last,Source=Channel;
        public bool Hosted,LegacyUnsafe,FlatNatives;
        public int Required;
        public byte[] ActivePack;
        public List<Item> Jars=new List<Item>();
        public List<Item> Mods=new List<Item>();
        public List<Item> Objects=new List<Item>();
        public Item LogFile;
        public Plan(string root,string version,bool optimized) {
            Root=Base(root,version);Version=version;
            Cache=Child(Root,"versions/"+Version+"/mods.dat");
            byte[] raw=null;
            if(optimized && version==Pin) {
                raw=CachedPack(Cache);
                if(raw==null && File.Exists(Pack) && new FileInfo(Pack).Length<=1048576) {
                    var seed=File.ReadAllBytes(Pack);
                    if(Fingerprint(seed)==PackHash)raw=seed;
                }
            }
            Select(raw);
            Assets=Child(Root,"assets");
            Client=Child(Root,"versions/"+Version+"/client.jar");
            Log=Child(Root,"versions/"+Version+"/log.xml");
            Java=Child(Root,"runtime/25/bin/javaw.exe");
        }
        public void Select(byte[] raw) {
            Fabric=raw!=null;ActivePack=raw;
            PackId=Fabric?Fingerprint(raw):"vanilla";
            string suffix=Fabric?"-fabric"+(PackId==PackHash?"":"-"+PackId.Substring(0,16)):"-vanilla";
            Game=Child(Root,"instances/"+Version+suffix);
            Native=Child(Game,"natives");Marker=Child(Game,".installed");
            ModDir=Child(Game,"mods");
        }
        void AddFabric(string name,long size,string hash) {
            Jars.Add(new Item(Child(Root,"libraries/"+name),"https://maven.fabricmc.net/"+name,hash,size));
        }
        public void FabricProfile() {
            // The seven pinned 26.x releases share this exact official 0.20.1 profile.
            AddFabric("org/ow2/asm/asm/9.10.1/asm-9.10.1.jar",126151,"ed825d10ab1399c8c0cb669e688cf0c8c82629b4c8399b58352b68e92ca10fcb");
            AddFabric("org/ow2/asm/asm-analysis/9.10.1/asm-analysis-9.10.1.jar",35140,"dede75a21306b65974ecd8f87114ff6970f09fb794157a4ca09ab25c888c2bfc");
            AddFabric("org/ow2/asm/asm-commons/9.10.1/asm-commons-9.10.1.jar",74840,"6d0abefb7cbf972ea16edb37ec14835372505063a45f976ab7ea889ed9497895");
            AddFabric("org/ow2/asm/asm-tree/9.10.1/asm-tree-9.10.1.jar",51958,"3dfb0d5b6a106cd40b5b250e39935fbf2f927f4477546a5369a3ac609cf0506b");
            AddFabric("org/ow2/asm/asm-util/9.10.1/asm-util-9.10.1.jar",95628,"1bb99d091fba2597dc6d51193e9bbcf0d8447e7ed96bd8f0198b18152f09655c");
            AddFabric("net/fabricmc/sponge-mixin/0.17.5+mixin.0.8.7/sponge-mixin-0.17.5+mixin.0.8.7.jar",1551593,"03f0065023bfc3045d71bfb99872451d9ad5a0800a5a0dac34ab8c7d5c134f5d");
            AddFabric("net/fabricmc/fabric-loader/0.20.1/fabric-loader-0.20.1.jar",1988880,"d0c5a082e07410aaff9de7ab196aa6b4236002870f9ba3ad5c1260fcce5110ad");
            using(var z=new ZipArchive(new MemoryStream(ActivePack),ZipArchiveMode.Read))
            using(var sr=new StreamReader(z.GetEntry("modrinth.index.json").Open())) {
                Map index=Json(sr.ReadToEnd()),deps=(Map)index["dependencies"];
                Need((string)deps["minecraft"]==Version && (string)deps["fabric-loader"]=="0.20.1","模组包与版本不匹配。");
                foreach(Map mod in (object[])index["files"]) {
                    string path=(string)mod["path"],url=(string)((object[])mod["downloads"])[0];
                    Need(Regex.IsMatch(path,@"\Amods/[\w.+-]+\.jar\z") && url.StartsWith("https://cdn.modrinth.com/data/",StringComparison.Ordinal),
                        "不接受自定义优化包。");
                    var hashes=(Map)mod["hashes"];
                    string sha=(string)hashes["sha512"];
                    string target=Child(ModDir,path.Substring(5));
                    if(Hosted && target.Length>245)target=Child(ModDir,sha.Substring(0,24)+".jar");
                    var item=new Item(target,url,sha,Convert.ToInt64(mod["fileSize"])){Second=(string)hashes["sha1"]};
                    if(Hosted){
                        item.Backup=Child(Server,"local-changes");
                        if(Last!=null)item.Reuse=Path.Combine(Last,Path.GetFileName(target));
                    }
                    Mods.Add(item);
                }
                Need(Mods.Count==(Hosted?Required:3) && Mods.Select(m=>m.FileName).Distinct(StringComparer.OrdinalIgnoreCase).Count()==Mods.Count,
                     "模组数量与清单不匹配。");
            }
        }
        public void Load(CancellationToken ct,bool online) {
            string h;
            if(!Releases.TryGetValue(Version,out h))h=Release(Manifest(ct),Version);
            string path=Child(Root,"versions/"+Version+"/official.json");
            new Item(path,Meta+"v1/packages/"+h+"/"+Version+".json",h,0).Ensure(ct,online);
            Map v=Json(File.ReadAllText(path));
            Need((string)v["id"]==Version && (string)v["type"]=="release" && (string)v["mainClass"]==Main &&
                 (int)((Map)v["javaVersion"])["majorVersion"]==25,"此正式版运行环境未适配，请使用 26.4.1。");
            var jvm=((object[])((Map)v["arguments"])["jvm"]).OfType<string>().ToList();
            LegacyUnsafe=jvm.Contains("--sun-misc-unsafe-memory-access=allow");
            FlatNatives=jvm.Contains("-Djava.library.path=$"+"{natives_directory}");
            if(Fabric)FabricProfile();
            foreach(Map lib in (object[])v["libraries"]) {
                if(!Windows(lib))continue;
                string name=(string)lib["name"];
                if(name.EndsWith("-arm64") || name.EndsWith("-x86"))continue;
                Need(!lib.ContainsKey("natives"),"不支持此旧版原生库布局。");
                var x=(Map)((Map)lib["downloads"])["artifact"];string p=(string)x["path"];
                Need(p.EndsWith(".jar"),"无效的游戏依赖。");
                var dep=Artifact(Child(Root,"libraries/"+p),"https://libraries.minecraft.net/"+p,x);
                dep.Route(Source,"maven/"+p);Jars.Add(dep);
            }
            var client=(Map)((Map)v["downloads"])["client"];
            var jar=Artifact(Client,Data+client["sha1"]+"/client.jar",client);
            jar.Route(Source,"version/"+Version+"/client");Jars.Add(jar);
            var log=(Map)((Map)((Map)v["logging"])["client"])["file"];
            LogFile=Artifact(Log,Data+log["sha1"]+"/"+log["id"],log);
            var a=(Map)v["assetIndex"];Index=(string)a["id"];
            Need(Regex.IsMatch(Index,@"\A[0-9]+\z"),"不支持此资源索引。");
            string idx=Child(Assets,"indexes/"+Index+".json");
            Artifact(idx,Meta+"v1/packages/"+a["sha1"]+"/"+Index+".json",a).Ensure(ct,online);
            var seen=new HashSet<string>();
            var all=(Map)Json(File.ReadAllText(idx))["objects"];
            foreach(var entry in all) {
                var obj=(Map)entry.Value;string id=(string)obj["hash"];
                if(!seen.Add(id))continue;
                string suffix=id.Substring(0,2)+"/"+id;
                var objFile=new Item(Child(Assets,"objects/"+suffix),"https://resources.download.minecraft.net/"+suffix,id,Convert.ToInt64(obj["size"]));
                objFile.Route(Source,"assets/"+suffix);Objects.Add(objFile);
            }
            Need(Jars.Count>1 && Objects.Count>0,"游戏版本信息不完整。");
        }
        public void CheckMods() {
            if(!Fabric)return;
            var expected=new HashSet<string>(Mods.Select(m=>m.FileName),StringComparer.OrdinalIgnoreCase);
            string dir=ModDir;
            if(Directory.Exists(dir))foreach(string f in Directory.EnumerateFileSystemEntries(dir)) {
                if(File.Exists(f) && f.EndsWith(".part",StringComparison.OrdinalIgnoreCase))continue;
                Need(expected.Contains(f),"优化实例发现额外文件。请先移出 mods 或选择原版。");
            }
        }
        public void Runtime(CancellationToken ct,bool online) {
            string path=Child(Root,"runtime/temurin25.zip");
            new Item(path,Temurin,JreHash,58599439).Ensure(ct,online);
            using(var archive=ZipFile.OpenRead(path)) {
                foreach(var entry in archive.Entries) {
                    ct.ThrowIfCancellationRequested();
                    if(entry.Name.Length==0)continue;
                    int slash=entry.FullName.IndexOf('/');
                    Need(slash>0,"Java 压缩包格式异常。");
                    string file=Child(Root,"runtime/25/"+entry.FullName.Substring(slash+1));
                    if(File.Exists(file) && new FileInfo(file).Length==entry.Length) {
                        using(var input=entry.Open())if(Good(file,entry.Length,Digest(input,64)))continue;
                    }
                    Need(online,"Java 运行环境已变化，请修复。");
                    Directory.CreateDirectory(Path.GetDirectoryName(file));
                    using(var input=entry.Open())
                    using(var output=new FileStream(file+".part",FileMode.Create,FileAccess.Write))
                        Copy(input,output,entry.Length,ct);
                    WriteAtomic(file+".part",file);
                }
            }
            Need(File.Exists(Java),"未找到便携 Java 25。");
        }
    }
    static FileStream Lock(string root) {
        Directory.CreateDirectory(root);
        try {return new FileStream(Child(root,"installer.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
        catch(IOException) {throw new InvalidDataException("另一个安装任务正在运行，请稍后再试。");}
    }
    static bool Installed(Plan p) {
        return File.Exists(p.Marker)&&File.Exists(p.Java)&&File.Exists(p.Client)&&File.Exists(p.Log)
            && File.ReadAllText(p.Marker)==p.PackId+"-"+p.Version;
    }
    public static bool Ready(string root,string version,bool optimized) {
        try {
            return Installed(new Plan(root,version,optimized));
        }catch{return false;}
    }
    static Plan ServerPlan(string root,string id,ServerPack input,bool displayOnly) {
        Need(Regex.IsMatch(id??"",@"\A[0-9a-f]{32}\z") && id!=new string('0',32),"请核对服务器标识。");
        Need(input!=null && (input.Pack==null || input.Pack.Length<=262144),"服务器清单无效。");
        var data=new ServerPack{Name=input.Name,Minecraft=input.Minecraft,Loader=input.Loader,
            Digest=input.Digest,Count=input.Count,Pack=input.Pack==null?null:(byte[])input.Pack.Clone()};
        bool plain=data.Digest=="vanilla" && data.Loader=="" && data.Pack==null && data.Count==0;
        Need(plain || (Regex.IsMatch(data.Digest??"",@"\A[0-9a-f]{64}\z") &&
            (displayOnly || ServerManifest.Trusted(data))),"请重新核对服主清单，无法凭历史摘要安装或启动。");
        Need((data.Loader=="" && data.Count==0 && data.Pack==null) ||
            (data.Loader=="0.20.1" && data.Count>0 && data.Count<=64 && Releases.ContainsKey(data.Minecraft)),
            "不支持此游戏与 Fabric 组合，未跳过必需模组。");
        var p=new Plan(root,data.Minecraft,false);
        p.Hosted=true;p.Fabric=data.Loader!="";p.ActivePack=data.Pack;p.Required=data.Count;
        string server=Child(p.Root,"servers/"+id);p.Server=server;
        // Configs, screenshots and saves belong to the server. Each manifest has
        // a separate immutable mod selection; no replacement or migration of worlds.
        p.Game=Child(server,"game");
        p.Native=Child(server,"natives/"+p.Version);
        p.Group=plain?"plain-"+p.Version:data.Digest;
        string set=Child(server,"sets/"+p.Group);
        p.ModDir=Child(set,"mods");p.Marker=Child(set,".installed");
        string prev=Child(server,"last-set.txt");
        if(!displayOnly&&File.Exists(prev)&&new FileInfo(prev).Length<128){
            string old=File.ReadAllText(prev);
            if(old!=p.Group&&Regex.IsMatch(old,@"\A[0-9a-f]{64}\z")){
                string dir=Child(server,"sets/"+old);
                if(File.Exists(Child(dir,".installed")))p.Last=Child(dir,"mods");
            }
        }
        p.PackId=id+"-"+data.Digest+"-"+data.Loader+"-"+data.Count;
        return p;
    }
    public static string PreviewServer(string root,string serverId,ServerPack pack){
        var p=ServerPlan(root,serverId,pack,false);
        if(p.Fabric)p.FabricProfile();
        int good=0,reuse=0,changed=0,download=0,prior=0;
        long bytes=0;
        foreach(var item in p.Mods){
            if(item.Valid()){good++;continue;}
            if(File.Exists(item.FileName))changed++;
            if(item.Reusable())reuse++;
            else {download++;bytes+=item.Size;}
        }
        if(p.Last!=null&&Directory.Exists(p.Last)){
            var current=new HashSet<string>(p.Mods.Select(x=>Path.GetFileName(x.FileName)),StringComparer.OrdinalIgnoreCase);
            prior=Directory.GetFiles(p.Last,"*.jar").Count(x=>!current.Contains(Path.GetFileName(x)));
        }
        var msg=new StringBuilder();
        msg.Append(p.Version).Append(p.Fabric?" · Fabric 0.20.1":" · 原版");
        if(p.Fabric)msg.AppendFormat("  |  模组 {0} 项，已核 {1}，复用 {2}，需下载 {3}（{4:0.##} MiB）",p.Required,good,reuse,download,bytes/1048576d);
        if(changed>0)msg.AppendFormat("\n{0} 个同名本地差异将在修复时另存到 local-changes。",changed);
        if(prior>0)msg.AppendFormat("\n前一组 {0} 个文件不随本组加载，留在原目录。",prior);
        try{p.CheckMods();}catch(InvalidDataException){msg.Append("\n此组存在额外文件，请在同步前自行移出；不会自动删除。");}
        msg.Append("\n本体和运行环境另行校验。存档、配置和个人目录保留。");
        return msg.ToString();
    }
    public static bool ReadyServer(string root,string serverId,ServerPack pack) {
        try {
            var p=ServerPlan(root,serverId,pack,true);
            return Installed(p) && (!p.Fabric || (Directory.Exists(p.ModDir) &&
                Directory.GetFiles(p.ModDir,"*.jar").Length==p.Required));
        }catch{return false;}
    }
    public static string InstallServer(string root,string serverId,ServerPack pack,string channel,Action<string,int> progress,CancellationToken ct) {
        if(progress==null)progress=(s,i)=>{};
        ct.ThrowIfCancellationRequested();
        var p=ServerPlan(root,serverId,pack,false);
        Need(channel=="official" || channel=="bmclapi" || channel=="auto","请选择有效的下载渠道。");
        p.Source=channel;
        try {
            using(Lock(p.Root)) {
                progress("核对服务器与官方游戏版本",0);
                ServerManifest.VerifyVersions(pack,ct);
                p.Load(ct,true);
                Deploy(p,progress,ct);
                string prev=Child(p.Server,"last-set.txt");
                File.WriteAllText(prev+".part",p.Group);WriteAtomic(prev+".part",prev);
                string msg=p.Version+(p.Fabric?" · Fabric 0.20.1 · 已校验 "+p.Required+" 个指定模组":" · 原版")+"，本服已就绪。";
                progress(msg,100);return msg;
            }
        } catch(Exception e) {
            ct.ThrowIfCancellationRequested();
            var why=e.GetBaseException() as InvalidDataException;
            throw new IOException(why==null?"本服同步失败，保留原有版本。请检查网络或磁盘后重试。":why.Message);
        }
    }
    public static Process LaunchServer(string root,string serverId,ServerPack pack,string address,GameAccount account) {
        return Start(ServerPlan(root,serverId,pack,false),address,account);
    }
    public static string Install(string root,string version,bool optimized,Action<string,int> progress,CancellationToken ct) {
        if(progress==null)progress=(s,i)=>{};
        try {
            ct.ThrowIfCancellationRequested();
            var p=new Plan(root,version,optimized);
            using(Lock(p.Root)) {
                string note="";
                if(p.Fabric) {
                    progress("检查三个已选模组的正式版本",0);
                    byte[] updated=null;
                    try { updated=ModUpdates.Resolve(version,"0.20.1",p.ActivePack,ct); }
                    catch { ct.ThrowIfCancellationRequested(); note="未能查新，保留已核验的模组。"; }
                    if(updated!=null && updated.Length<=1048576 && ModUpdates.Trusted(updated)
                       && Fingerprint(updated)!=p.PackId) {
                        var candidate=new Plan(root,version,optimized);
                        candidate.Select(updated);
                        try {
                            candidate.Load(ct,true);
                            Deploy(candidate,progress,ct);
                            ct.ThrowIfCancellationRequested();
                            SavePack(candidate.Cache,updated);
                            string done="已准备 "+version+" 优化版，模组更新已校验。原实例单独保留。";
                            progress(done,100);
                            return done;
                        } catch {
                            ct.ThrowIfCancellationRequested();
                            note="更新未完成，保留原有模组。";
                        }
                    }
                }
                progress("读取 Mojang 官方版本信息",0);
                p.Load(ct,true);
                Deploy(p,progress,ct);
                string msg=p.Fabric?"已准备 "+version+" 优化版（Fabric + 3 项优化）。"+note:
                   optimized?"优化包缺失或不匹配，已准备 "+version+" 原版。":"已准备 "+version+" 原版。";
                progress(msg,100);return msg;
            }
        } catch(Exception ex) {
            ct.ThrowIfCancellationRequested();
            var error=ex.GetBaseException() as InvalidDataException;
            throw new IOException(error==null?"安装中断，请检查磁盘、网络与目录权限后重试。":error.Message);
        }
    }
    static void Deploy(Plan p,Action<string,int> progress,CancellationToken ct) {
        p.CheckMods();
        if(!p.Hosted && File.Exists(p.Marker))File.Delete(p.Marker);
        progress("准备便携 Java 25",3);p.Runtime(ct,true);
        var all=p.Jars.Concat(new[]{p.LogFile}).Concat(p.Mods).Concat(p.Objects).ToArray();
        long total=all.Sum(i=>i.Size),done=0;
        int files=0,last=5;object gate=new object();
        bool switched=false;
        progress(p.Source=="official"?"从官方源校验游戏、库和资源":"校验游戏、库和资源 · 官方 / BMCLAPI",5);
        Parallel.ForEach(all,new ParallelOptions{MaxDegreeOfParallelism=12,CancellationToken=ct},item=>{
            item.Switched=mirror=>{
                lock(gate)if(!switched) {
                    switched=true;progress(mirror?"部分文件改用 BMCLAPI，仍按官方摘要校验":"部分文件已回退官方源",last);
                }
            };
            item.Ensure(ct,true);
            lock(gate) {
                done+=item.Size; files++; int percent=5+(int)(done*94/total);
                if(percent>last || files%100==0) {
                    last=percent;progress("安装与校验  "+files+" / "+all.Length,percent);
                }
            }
        });
        ct.ThrowIfCancellationRequested();
        Directory.CreateDirectory(p.Game);
        foreach(string sub in new[]{"java","jna","netty","lwjgl"})Directory.CreateDirectory(Child(p.Native,sub));
        p.CheckMods();
        Directory.CreateDirectory(Path.GetDirectoryName(p.Marker));
        File.WriteAllText(p.Marker+".part",p.PackId+"-"+p.Version);
        WriteAtomic(p.Marker+".part",p.Marker);
    }
    static string Server(string input) {
        if(String.IsNullOrWhiteSpace(input))return "";
        var match=Regex.Match(input,@"\A(?<host>[a-zA-Z0-9][a-zA-Z0-9.\-]{0,252}|\[[0-9a-fA-F:]+\])(?::(?<port>[0-9]{1,5}))?\z");
        string host=match.Groups["host"].Value;
        Need(match.Success && Uri.CheckHostName(host)!=UriHostNameType.Unknown,"请填写服务器域名或 IP，可带端口。");
        if(match.Groups["port"].Success) {
            int port=Int32.Parse(match.Groups["port"].Value);
            Need(port>0&&port<65536,"服务器端口无效。");
        }
        return input;
    }
    static string Quote(string s) {
        Need(s!=null && !Regex.IsMatch(s,"[\"\\x00-\\x1f]") && !s.EndsWith("\\"),"启动参数不符合要求。");
        return "\""+s+"\"";
    }
    static List<string> VM(Plan p) {
        var a=new List<string>{"-Xms512M","-Xmx3G","-XX:-CreateCoredumpOnCrash","-XX:ErrorFile=NUL",
            "-XX:HeapDumpPath=MojangTricksIntelDriversForPerformance_javaw.exe_minecraft.exe.heapdump",
            "--enable-native-access=ALL-UNNAMED",
            "-Djava.library.path="+(p.FlatNatives?p.Native:Child(p.Native,"java")),
            "-Djna.tmpdir="+(p.FlatNatives?p.Native:Child(p.Native,"jna")),
            "-Dorg.lwjgl.system.SharedLibraryExtractPath="+(p.FlatNatives?p.Native:Child(p.Native,"lwjgl")),
            "-Dio.netty.native.workdir="+(p.FlatNatives?p.Native:Child(p.Native,"netty")),
            "-Dminecraft.launcher.brand=Starpost","-Dminecraft.launcher.version=1.0",
            "-Dlog4j.configurationFile="+new Uri(p.Log).AbsoluteUri};
        if(p.LegacyUnsafe)a.Add("--sun-misc-unsafe-memory-access=allow");
        else a.AddRange(new[]{"-XX:StackShadowPages=32","--add-exports","java.base/jdk.internal.misc=ALL-UNNAMED"});
        if(p.Fabric)a.AddRange(new[]{"-XX:+UnlockDiagnosticVMOptions","-XX:-UseBASE64Intrinsics","-DFabricMcEmu= net.minecraft.client.main.Main "});
        if(p.Hosted && p.Fabric)a.Add("-Dfabric.modsFolder="+p.ModDir);
        a.Add("-cp");a.Add(String.Join(";",p.Jars.Select(j=>j.FileName)));
        a.Add(p.Fabric?Knot:Main);
        return a;
    }
    public static Process Launch(string root,string version,bool optimized,string address,GameAccount account) {
        return Start(new Plan(root,version,optimized),address,account);
    }
    static Process Start(Plan p,string address,GameAccount account) {
        string server=Server(address);
        Need(account!=null && !String.IsNullOrEmpty(account.AccessToken) &&
             Regex.IsMatch(account.Name??"",@"\A\w{1,16}\z") && Regex.IsMatch(account.Uuid??"",@"\A[0-9a-fA-F]{32}\z")
             && !String.IsNullOrWhiteSpace(account.ClientId),"请先完成正版账号登录。");
        try {
            using(Lock(p.Root)) {
                Need(Installed(p),"请先安装或修复本版本。");
                p.Load(CancellationToken.None,false);p.CheckMods();p.Runtime(CancellationToken.None,false);
                foreach(var f in p.Jars.Concat(p.Mods).Concat(new[]{p.LogFile}).Concat(p.Objects))
                    f.Ensure(CancellationToken.None,false);
                var args=VM(p);
                args.AddRange(new[]{"--username",account.Name,"--version",p.Version,"--gameDir",p.Game,
                    "--assetsDir",p.Assets,"--assetIndex",p.Index,"--uuid",account.Uuid,
                    "--accessToken",account.AccessToken,"--clientId",account.ClientId,
                    "--xuid",account.Xuid??"","--versionType","release"});
                if(server.Length>0)args.AddRange(new[]{"--quickPlayMultiplayer",server});
                var info=new ProcessStartInfo(p.Java,String.Join(" ",args.Select(Quote))) {
                    UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=p.Game
                };
                foreach(string key in new[]{"_JAVA_OPTIONS","JAVA_TOOL_OPTIONS","JDK_JAVA_OPTIONS","CLASSPATH"})
                    info.EnvironmentVariables.Remove(key);
                info.EnvironmentVariables["JAVA_HOME"]=Child(p.Root,"runtime/25");
                Need(info.Arguments.Length<32000,"启动路径过长，请改用较短的本机安装目录。");
                return Process.Start(info);
            }
        } catch(InvalidDataException){throw;}
          catch {throw new IOException("无法启动游戏，请先修复安装并核对运行环境。");}
    }
}
}
