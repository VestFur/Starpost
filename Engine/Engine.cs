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
public static partial class Engine {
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
    
    static readonly Regex VersionPattern=new Regex(@"\A[0-9]{1,3}(\.[0-9]{1,3}){1,3}\z");
    static readonly Regex SnapshotPattern=new Regex(@"\A26\.[1-9][0-9]?(?:\.[1-9][0-9]?)?-(?:snapshot-[0-9]{1,3}|pre-[0-9]{1,3}|rc-[0-9]{1,3})\z");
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
        Need(VersionPattern.IsMatch(version??"")||SnapshotPattern.IsMatch(version??""),"请选择有效版本号。");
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
    internal static void Read(string source,long offset,long limit,CancellationToken ct,Action<Stream,bool> consume,string mirrorHash=null,bool owner=false) {
        var uri=new Uri(source);
        for(int hop=0;hop<4;hop++) {
            ct.ThrowIfCancellationRequested();
            var req=(HttpWebRequest)WebRequest.Create(uri);
            req.UserAgent="Starpost/3.6.1";req.Timeout=source.StartsWith(Mirror)||(CustomMirror.Length>0&&source.StartsWith(CustomMirror))?Math.Min(DownloadTimeoutMs,20000):DownloadTimeoutMs;req.ReadWriteTimeout=req.Timeout;
            req.AllowAutoRedirect=false;req.ServicePoint.ConnectionLimit=Math.Max(14,DownloadThreads+4);
            if(owner){req.UseDefaultCredentials=false;req.CookieContainer=null;req.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);}
            if(offset>0)req.AddRange(offset);
            using(ct.Register(req.Abort))
            using(var res=(HttpWebResponse)req.GetResponse()) {
                int status=(int)res.StatusCode;
                if(owner)Need(status==200 && res.ContentLength==limit && res.ResponseUri.AbsoluteUri==source,
                    "服主直链须返回完整文件，禁止跳转或替代下载。");
                if(status>=300 && status<=399) {
                    var previous=uri;
                    uri=new Uri(uri,res.Headers["Location"]);
                    Need(uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo=="" &&
                        ((source.StartsWith("https://github.com/",StringComparison.Ordinal)&& (uri.Host=="release-assets.githubusercontent.com"||uri.Host=="objects.githubusercontent.com")) || (source==Temurin && (uri.Host=="release-assets.githubusercontent.com" || uri.Host=="objects.githubusercontent.com")) ||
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
    internal static void Copy(Stream input,Stream output,long max,CancellationToken ct) {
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
        bool snapshot=SnapshotPattern.IsMatch(version??"");
        Need(VersionPattern.IsMatch(version??"")||snapshot,"官方版本号格式异常。");
        var row=((object[])manifest["versions"]).Cast<Map>().SingleOrDefault(r=>(string)r["id"]==version && (string)r["type"]==(snapshot?"snapshot":"release"));
        Need(row!=null,snapshot?"未列入 Mojang 快照列表。":"未列入 Mojang 正式版。");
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
        public Map Entry;
        public string Third,FabricId;
        public string FileName,Url,Hash,Second,Alternate,Reuse,Backup;
        public bool PreferMirror,Owner,Both,LocalMusic,Music,Copied,Obtained;
        public string Before;
        public string LocalObject,GroupName;
        public Action<bool> Switched;
        public long Size;
        public Item(string file,string url,string hash,long size) {
            Need(Regex.IsMatch(hash,@"\A(?:[0-9a-f]{40}|[0-9a-f]{64}|[0-9a-f]{128})\z") &&
                 size>=0 && size<=1073741824,"下载项目缺少有效的校验信息。");
            FileName=file;Url=url;Hash=hash;Size=size;
        }
        public void Route(string channel,string path) {
            if(channel=="official" || Size<=0 || Hash.Length!=40)return;
            Alternate=(channel=="custom"&&CustomMirror.Length>0?CustomMirror:Mirror)+path;
            PreferMirror=channel=="bmclapi"||channel=="custom";
        }
        bool Matches(string file){
            if(!Good(file,Size,Hash)||(Second!=null&&!Good(file,Size,Second)))return false;
            if(Third!=null&&!Good(file,Size,Third))return false;
            if(Owner)ServerManifest.InspectOwner(file,Both);
            if(Backup!=null){
                var actual=ServerManifest.ReadFabricId(file,Both);
                Need(FabricId==null||FabricId==actual,"文件的 Fabric 编号与清单不一致，请核对 "+Path.GetFileName(FileName));
            }
            return true;
        }
        public bool Valid(){return Matches(FileName);}
        public bool Reusable(){return Reuse!=null&&Matches(Reuse);}
        void Commit(string temp) {
            if(Backup!=null){
                if(Before!=null)SaveOriginal(this,temp);
                else {
                    Need(!File.Exists(FileName)&&!Directory.Exists(FileName),"模组位置刚刚变化，请重新核对。");
                    File.Move(temp,FileName);
                }
                Obtained=true;
            }else WriteAtomic(temp,FileName);
        }
        public void Ensure(CancellationToken ct,bool online) {
            ct.ThrowIfCancellationRequested();
            if(Valid())return;
            Need(online,"文件缺失或已变化，请先修复安装。");
            if(LocalObject!=null){
                string selected=Environment.GetEnvironmentVariable("STARPOST_ASSET_OBJECTS");
                string normal=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),".minecraft","assets","objects");
                foreach(string source in new[]{UserAssetObjects,normal,selected}){
                    if(String.IsNullOrEmpty(source)||!Regex.IsMatch(source,@"\A[A-Za-z]:\\")||!source.TrimEnd('\\').EndsWith(@"\assets\objects",StringComparison.OrdinalIgnoreCase))continue;
                    try{
                        var original=Child(source,LocalObject);
                        if(original!=FileName&&File.Exists(original)&&new DriveInfo(Path.GetPathRoot(original)).DriveType==DriveType.Fixed){
                            Plan.Ordinary(original);
                            if(Good(original,Size,Hash)){Reuse=original;break;}
                        }
                    }catch(UnauthorizedAccessException){}catch(IOException){}catch(InvalidDataException){}
                }
                if(LocalMusic&&Reuse==null)throw new InvalidDataException("仅本机音乐 · "+Hash.Substring(0,12));
            }
            Directory.CreateDirectory(Path.GetDirectoryName(FileName));
            if(Backup!=null){
                // No alternate, resume, retries or replacement until both hashes and Fabric metadata pass.
                string next=Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(FileName)),Guid.NewGuid().ToString("N").Substring(0,16)+".part");
                var stream=new FileStream(next,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                try{
                    using(var output=stream){
                        if(Reusable()){
                            using(var src=File.OpenRead(Reuse))Copy(src,output,Size,ct);Copied=true;
                        }else Read(Url,0,Size,ct,(body,append)=>Copy(body,output,Size,ct),null,Owner);
                    }
                    Need(Matches(next),"服主模组大小或摘要不符，已停止同步。");
                    ct.ThrowIfCancellationRequested();Commit(next);
                }finally{if(File.Exists(next))File.Delete(next);}
                return;
            }
            string temp=FileName+".part";
            long max=Size==0?8388608:Size;
            if(Reusable()){
                File.Copy(Reuse,temp,true);Copied=true;
                Need(Matches(temp),"本机复用文件已变化，请重新核对。");
                ct.ThrowIfCancellationRequested();Commit(temp);return;
            }
            string failure="校验不符";
            int attempts=1+DownloadRetries;
            for(int i=0;i<attempts;i++) {
                ct.ThrowIfCancellationRequested();
                try {
                    long start=File.Exists(temp)?new FileInfo(temp).Length:0;
                    if(start>=max || i==attempts-1)start=0;
                    bool alternate=Alternate!=null && (PreferMirror ? i%2==0 : i%2==1);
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
                    var web=ex as WebException;
                    if(web!=null){
                        var response=web.Response as HttpWebResponse;
                        failure=response==null?"连接失败 "+web.Status.ToString():"HTTP "+(int)response.StatusCode;
                        if(response!=null)response.Dispose();
                    }else if(ex is InvalidDataException)failure="来源、长度或格式不符";
                    else if(ex is IOException)failure=ex.Message=="校验失败。"?"摘要不符":"读写失败";
                    else failure=ex.GetType().Name;
                    if(i>=attempts-1 || (!(ex is WebException) && !(ex is IOException) && !(ex is InvalidDataException)))break;
                    ct.WaitHandle.WaitOne(400*(i+1));
                }
            }
            string label=LocalObject!=null?"资源 "+Hash.Substring(0,10):Path.GetFileName(FileName);
            if(label.Length>65)label=label.Substring(0,61)+"…";
            throw new InvalidDataException(label+"（"+failure+"）");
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
    sealed class Plan {
        public string Root,Version,Assets,Index,Game,Native,Log,Java,Marker,Client;
        public bool Fabric;
        public string PackId,ModDir,Server,Group,Last,OwnerDirectory,Source=Channel;
        public bool Hosted,LegacyUnsafe,FlatNatives;
        public Review Repair;
        public bool Library,DeferMusic;
        public int Deferred,Heap=3072;
        public List<string> ExtraJvm=new List<string>(),ExtraGame=new List<string>();
        public int WindowWidth,WindowHeight;public bool Fullscreen;
        public string WindowTitle="",AutoJoin="";
        public GameProfile Local;
        public bool JavaPinned;
        public ForgePin Forge;
        public string LaunchVersion;
        public List<string> LoaderGame=new List<string>();
        public int Major=25;
        public string Loader,Seal,RuntimeBase="runtime/25",RuntimeUrl=Temurin,RuntimeHash=JreHash;
        public long RuntimeSize=58599439;
        public Map MetaLock;
        public List<string> FabricArgs=new List<string>();
        public int Required;
        public byte[] ActivePack;
        public List<Item> Jars=new List<Item>();
        public List<Item> Mods=new List<Item>();
        public List<Item> Objects=new List<Item>();
        public Item LogFile;
        public Plan(string root,string version,bool optimized) {
            Root=Base(root,version);Version=version;
            Need(!optimized,"请选择清单中的优化方案。");
            Select(null);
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
            if(Library)return;
            using(var z=new ZipArchive(new MemoryStream(ActivePack),ZipArchiveMode.Read))
            using(var sr=new StreamReader(z.GetEntry("modrinth.index.json").Open())) {
                Map index=Json(sr.ReadToEnd()),deps=(Map)index["dependencies"];
                Need((string)deps["minecraft"]==Version && (string)deps["fabric-loader"]=="0.20.1","模组包与版本不匹配。");
                foreach(Map mod in (object[])index["files"]) {
                    string path=(string)mod["path"],url=(string)((object[])mod["downloads"])[0];
                    string name=path.StartsWith("mods/",StringComparison.Ordinal)?path.Substring(5):"";
                    bool owner=Hosted&&OwnerDirectory!=null&&(url==OwnerDirectory+path||url==OwnerDirectory+"mods/"+Uri.EscapeDataString(name));
                    bool git=Hosted&&url.StartsWith("https://github.com/",StringComparison.Ordinal);
                    Need(ServerManifest.FileOk(name)&&(owner||git||url.StartsWith("https://cdn.modrinth.com/data/",StringComparison.Ordinal)),
                        "模组文件名或来源无效。");
                    var hashes=(Map)mod["hashes"];
                    string sha=(string)hashes["sha512"];
                    string target=Path.Combine(ModDir,name);
                    if(Hosted && target.Length>245)target=Child(ModDir,sha.Substring(0,24)+".jar");
                    Need(target.Length<=254,"路径过长，请从设置选择更短的本机游戏目录。");
                    var item=new Item(target,url,sha,Convert.ToInt64(mod["fileSize"])){Second=(string)hashes["sha1"]};
                    if(Hosted){
                        item.Entry=mod;
                        item.Owner=owner;
                        if(hashes.ContainsKey("sha256"))item.Third=(string)hashes["sha256"];
                        if(mod.ContainsKey("fabricId"))item.FabricId=mod["fabricId"] as string;
                        item.Both=(string)((Map)mod["env"])["server"]=="required";
                        item.Backup=Child(Server,"local-changes");
                        if(Last!=null){item.Reuse=Path.Combine(Last,Path.GetFileName(target));Ordinary(item.Reuse);}
                    }
                    Mods.Add(item);
                }
                Need(Hosted && Mods.Count==Required && Mods.Select(m=>m.FileName).Distinct(StringComparer.OrdinalIgnoreCase).Count()==Mods.Count,
                     "模组数量与清单不匹配。");
            }
        }
        public void Load(CancellationToken ct,bool online) {
            string h;
            if(Library)h=(string)MetaLock["game"];
            else if(!Releases.TryGetValue(Version,out h))h=Release(Manifest(ct),Version);
            string path=Child(Root,"versions/"+Version+"/official.json");
            new Item(path,Meta+"v1/packages/"+h+"/"+Version+".json",h,0).Ensure(ct,online);
            Map v=Json(File.ReadAllText(path));
            bool snapshot=SnapshotPattern.IsMatch(Version);
            Need((string)v["id"]==Version && (string)v["type"]==(snapshot?"snapshot":"release") && (string)v["mainClass"]==Main &&
                 (int)((Map)v["javaVersion"])["majorVersion"]==Major,"该版本需要不同的 Java 运行环境，未安装。");
            var jvm=((object[])((Map)v["arguments"])["jvm"]).OfType<string>().ToList();
            LegacyUnsafe=jvm.Contains("--sun-misc-unsafe-memory-access=allow");
            FlatNatives=jvm.Contains("-Djava.library.path=$"+"{natives_directory}");
            if(Library&&Fabric)LibraryFabric(this,ct,online);
            else if(Fabric)FabricProfile();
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
            Need(Regex.IsMatch(Index,@"\A[0-9]+(?:\.[0-9]+)*\z"),"不支持此资源索引。");
            string idx=Child(Assets,"indexes/"+Index+".json");
            Artifact(idx,Meta+"v1/packages/"+a["sha1"]+"/"+Index+".json",a).Ensure(ct,online);
            var seen=new HashSet<string>();
            var all=(Map)Json(File.ReadAllText(idx))["objects"];
            bool localOnly=DeferMusic||Environment.GetEnvironmentVariable("STARPOST_LOCAL_MUSIC_ONLY")=="1";
            var restricted=new HashSet<string>(all.Where(m=>Regex.IsMatch(m.Key,@"(?:^|/)(?:music|records?|music_discs?)(?:/|$)",RegexOptions.IgnoreCase))
                .Select(m=>(string)((Map)m.Value)["hash"]));
            foreach(var entry in all) {
                var obj=(Map)entry.Value;string id=(string)obj["hash"];
                if(!seen.Add(id))continue;
                string suffix=id.Substring(0,2)+"/"+id;
                var objFile=new Item(Child(Assets,"objects/"+suffix),"https://resources.download.minecraft.net/"+suffix,id,Convert.ToInt64(obj["size"]));
                objFile.LocalObject=suffix;objFile.Music=restricted.Contains(id);objFile.LocalMusic=localOnly&&objFile.Music;
                objFile.Route(Source,"assets/"+suffix);Objects.Add(objFile);
            }
            Need(Jars.Count>1 && Objects.Count>0,"游戏版本信息不完整。");
        }
        internal static void Ordinary(string file){
            for(string f=Path.GetFullPath(file);f!=null;f=Path.GetDirectoryName(f)){
                try{Need((File.GetAttributes(f)&FileAttributes.ReparsePoint)==0,"模组目录不能包含链接。");}
                catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
            }
        }
        public void Audit(){
            if(!Hosted||!Fabric)return;
            CheckMods();
            var graph=new ServerManifest.FabricAudit{Game=Version};
            foreach(var m in Mods){
                Need(m.Valid(),"模组缺失或被修改，未切换组合。");
                graph.Add(m.FileName,m.Entry);
            }
            graph.Finish();
        }
        public void CheckMods() {
            if(Library){Ordinary(Game);Ordinary(ModDir);return;}
            if(!Fabric)return;
            var expected=new HashSet<string>(Mods.Select(m=>m.FileName),StringComparer.OrdinalIgnoreCase);
            string dir=ModDir;
            if(Hosted){
                Ordinary(dir);Ordinary(Game);Ordinary(Marker);Ordinary(Marker+".mods");
                foreach(var m in Mods){
                    Ordinary(m.FileName);
                    Need(!Directory.Exists(m.FileName),"模组位置存在同名目录。");
                    if(File.Exists(m.FileName))Need(m.Valid()||m.Before!=null&&Good(m.FileName,0,m.Before),"本服模组有改动："+Path.GetFileName(m.FileName)+"。请点击「检查更新与修复」，核对备份或手动移出。");
                }
            }
            if(Directory.Exists(dir))foreach(string f in Directory.EnumerateFileSystemEntries(dir)) {
                if(!Hosted&&File.Exists(f)&&f.EndsWith(".part",StringComparison.OrdinalIgnoreCase))continue;
                if(Hosted&&SideNote(f))continue;
                Need(expected.Contains(f),Hosted?"本服整合包里有额外文件："+Path.GetFileName(f)+"。请先移出，未删除文件。":"优化版本发现额外文件。请先移出 mods 或选择原版。");
            }
        }
        public void Runtime(CancellationToken ct,bool online) {
            if(Local!=null){VerifyLocal(Local,JavaPinned);return;}
            string path=Child(Root,Major==25?"runtime/temurin25.zip":RuntimeBase+".zip");
            new Item(path,RuntimeUrl,RuntimeHash,RuntimeSize).Ensure(ct,online);
            using(var archive=ZipFile.OpenRead(path)) {
                foreach(var entry in archive.Entries) {
                    ct.ThrowIfCancellationRequested();
                    if(entry.Name.Length==0)continue;
                    int slash=entry.FullName.IndexOf('/');
                    Need(slash>0,"Java 压缩包格式异常。");
                    string file=Child(Root,RuntimeBase+"/"+entry.FullName.Substring(slash+1));
                    if(Library){Ordinary(file);Ordinary(file+".part");}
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
            Need(File.Exists(Java),"未找到便携 Java "+Major+"。");
        }
    }
    static FileStream Lock(string root) {
        Directory.CreateDirectory(root);
        try {return new FileStream(Child(root,"installer.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
        catch(IOException) {throw new InvalidDataException("另一个安装任务正在运行，请稍后再试。");}
    }
    static bool Installed(Plan p) {
        return (!p.Hosted||!File.Exists(p.Marker+".pending"))&&File.Exists(p.Marker)&&File.Exists(p.Java)&&File.Exists(p.Client)&&File.Exists(p.Log)
            && File.ReadAllText(p.Marker)==p.PackId+"-"+p.Version;
    }
    public static bool Ready(string root,string version,bool optimized) {
        try {
            return Installed(new Plan(root,version,optimized));
        }catch{return false;}
    }
    internal static string StandardHandoff(string root,string version,bool optimized,out bool fabric){
        var p=new Plan(root,version,optimized);
        Need(Installed(p)&&Directory.Exists(p.Game),"请先在首页下载或修复游戏。");
        fabric=p.Fabric;
        return p.Game;
    }
    static Plan ServerPlan(string root,string id,ServerPack input,bool displayOnly,bool preview=false) {
        Need(Regex.IsMatch(id??"",@"\A[0-9a-f]{32}\z") && id!=new string('0',32),"请核对服务器标识。");
        Need(input!=null && (input.Pack==null || input.Pack.Length<=262144),"服务器清单无效。");
        var data=new ServerPack{Name=input.Name,Minecraft=input.Minecraft,Loader=input.Loader,
            Digest=input.Digest,Count=input.Count,Pack=input.Pack==null?null:(byte[])input.Pack.Clone()};
        bool plain=data.Digest=="vanilla" && data.Loader=="" && data.Pack==null && data.Count==0;
        Need(plain || (Regex.IsMatch(data.Digest??"",@"\A[0-9a-f]{64}\z") &&
            (displayOnly || ServerManifest.Trusted(data))),"请重新核对服主清单，无法凭历史摘要安装或启动。");
        Need((data.Loader=="" && data.Count==0 && data.Pack==null) ||
            (data.Loader=="0.20.1" && data.Count>0 && data.Count<=128 && Releases.ContainsKey(data.Minecraft)),
            "不支持此游戏与 Fabric 组合，未跳过必需模组。");
        var p=new Plan(root,data.Minecraft,false);
        if(!displayOnly&&!plain){
            p.OwnerDirectory=ServerManifest.OwnerDirectory(data);
            Need(preview||!input.Github||input.GitApproval==id+"|"+data.Digest,"请先确认 GitHub 发行项目来源。");
            Need(preview||p.OwnerDirectory==null||input.OwnerApproval==id+"|"+data.Digest,
                 "请先核对并确认本服来源和所选内容。");
        }
        p.Hosted=true;p.Fabric=data.Loader!="";p.ActivePack=data.Pack;p.Required=data.Count;
        string server=Child(p.Root,"servers/"+id);p.Server=server;
        // Configs, screenshots and saves belong to the server. Each manifest has
        // a separate immutable mod selection; no replacement or migration of worlds.
        p.Game=Child(server,"games/"+p.Version+(p.Fabric?"-fabric":"-vanilla"));
        p.Native=Child(server,"natives/"+p.Version);
        p.Group=plain?"plain-"+p.Version:data.Digest;
        string set=Child(server,"sets/"+p.Group);
        p.ModDir=Child(set,"mods");p.Marker=Child(set,".installed");
        string prev=Child(server,"last-set.txt");
        if(!displayOnly&&File.Exists(prev)&&new FileInfo(prev).Length<128){
            string old=File.ReadAllText(prev);
            if(old!=p.Group&&Regex.IsMatch(old,@"\A[0-9a-f]{64}\z")){
                string dir=Child(server,"sets/"+old);
                if(File.Exists(Child(dir,".installed"))||File.Exists(Child(dir,".installed.mods")))p.Last=Child(dir,"mods");
            }
        }
        p.PackId=id+"-"+data.Digest+"-"+data.Loader+"-"+data.Count;
        return p;
    }
    public sealed class ServerPreview {
        public string Message;
        public int Required,Good,Reuse,Download,Prior;
        public long DownloadBytes,ReuseBytes,PriorBytes;
    }
    public static string PreviewServer(string root,string serverId,ServerPack pack){
        return InspectServerPreview(root,serverId,pack).Message;
    }
    public static ServerPreview InspectServerPreview(string root,string serverId,ServerPack pack){
        var p=ServerPlan(root,serverId,pack,false,true);
        if(p.Fabric)p.FabricProfile();
        int good=0,reuse=0,changed=0,download=0,prior=0;
        var needed=new List<string>();
        long bytes=0,reuseBytes=0,priorBytes=0;
        foreach(var item in p.Mods){
            if(item.Valid()){good++;continue;}
            needed.Add(Path.GetFileName(item.FileName));
            if(File.Exists(item.FileName))changed++;
            if(item.Reusable()){reuse++;reuseBytes+=item.Size;}
            else {download++;bytes+=item.Size;}
        }
        if(p.Last!=null&&Directory.Exists(p.Last)){
            var current=new HashSet<string>(p.Mods.Select(x=>Path.GetFileName(x.FileName)),StringComparer.OrdinalIgnoreCase);
            var previous=Directory.GetFiles(p.Last,"*.jar").Where(x=>!current.Contains(Path.GetFileName(x))).ToArray();
            prior=previous.Length;
            foreach(var file in previous)priorBytes+=new FileInfo(file).Length;
        }
        var msg=new StringBuilder();
        msg.Append(p.Version).Append(p.Fabric?" · Fabric 0.20.1":" · 原版");
        if(p.Fabric)msg.AppendFormat("  |  模组 {0} 项，已核 {1}，复用 {2}，需下载 {3}（{4:0.##} MiB）",p.Required,good,reuse,download,bytes/1048576d);
        if(needed.Count>0)msg.Append("\n待补齐或修复 ").Append(String.Join("、",needed.Take(3))).Append(needed.Count>3?" 等 "+needed.Count+" 项。":"。");
        if(changed>0)msg.AppendFormat("\n{0} 个同名文件有改动。仅本版已登记的受管文件可确认备份后修复。",changed);
        if(prior>0)msg.AppendFormat("\n前一组 {0} 个文件不随本组加载，留在原目录。",prior);
        var result=new ServerPreview{Required=p.Required,Good=good,Reuse=reuse,Download=download,Prior=prior,DownloadBytes=bytes,ReuseBytes=reuseBytes,PriorBytes=priorBytes};
        try{p.Repair=Inspect(p);ApplyReview(p);p.CheckMods();}catch(InvalidDataException ex){msg.Append("\n").Append(ex.Message);}
        msg.Append("\n本体和运行环境另行校验。存档、配置和个人目录保留。");
        result.Message=msg.ToString();
        return result;
    }
    public static bool ReadyServer(string root,string serverId,ServerPack pack) {
        try {
            var p=ServerPlan(root,serverId,pack,true);
            return (Installed(p)||ModsInstalled(p)) && (!p.Fabric || (Directory.Exists(p.ModDir) &&
                Directory.GetFiles(p.ModDir,"*.jar").Length==p.Required));
        }catch{return false;}
    }
    internal static bool FullServer(string root,string id,ServerPack pack){
        try{return Installed(ServerPlan(root,id,pack,true));}catch{return false;}
    }
    internal static bool NeedsMusic(string root,string id,ServerPack pack){
        try{return File.Exists(ServerPlan(root,id,pack,true).Marker+".pending");}catch{return false;}
    }
    static bool ModsInstalled(Plan p){
        string marker=p.Marker+".mods";
        return p.Hosted&&p.Fabric&&File.Exists(marker)&&new FileInfo(marker).Length<220&&
            File.ReadAllText(marker)==p.PackId;
    }
    public static string InstallServer(string root,string serverId,ServerPack pack,string channel,Action<string,int> progress,CancellationToken ct,bool modsOnly=false,bool deferMusic=false) {
        return ApplyServer(root,serverId,pack,channel,progress,ct,modsOnly,deferMusic,null);
    }
    internal static string ApplyServer(string root,string serverId,ServerPack pack,string channel,Action<string,int> progress,CancellationToken ct,bool modsOnly,bool deferMusic,Review review) {
        if(progress==null)progress=(s,i)=>{};
        ct.ThrowIfCancellationRequested();
        var p=ServerPlan(root,serverId,pack,false);
        Need(channel=="official" || channel=="bmclapi" || channel=="auto" || channel=="custom","请选择有效的下载渠道。");
        p.Source=channel;p.DeferMusic=deferMusic;p.Repair=review;
        try {
            using(Lock(p.Root)) {
                progress("核对服务器与官方游戏版本",0);
                ServerManifest.VerifyVersions(pack,ct);
                if(modsOnly&&p.Fabric){
                    p.FabricProfile();ApplyReview(p);p.CheckMods();
                    int index=0;
                    foreach(var m in p.Mods){
                        progress("校验模组 · "+Path.GetFileName(m.FileName),90*index++/p.Mods.Count);
                        m.Ensure(ct,true);
                    }
                    p.Audit();ct.ThrowIfCancellationRequested();
                    Directory.CreateDirectory(p.Game);
                    string next=p.Marker+"."+Guid.NewGuid().ToString("N").Substring(0,8);
                    File.WriteAllText(next,p.PackId);WriteAtomic(next,p.Marker+".mods");
                }else{p.Load(ct,true);Deploy(p,progress,ct);}
                RememberJars(p);
                string prev=Child(p.Server,"last-set.txt");
                File.WriteAllText(prev+".part",p.Group);WriteAtomic(prev+".part",prev);
                if(p.Deferred!=0){
                    string note="已核对 "+p.Required+" 个模组，可接力。还缺 "+p.Deferred+" 个音乐资源，请稍后点「补齐资源」。";
                    progress(note,99);return note;
                }
                string msg=p.Version+(p.Fabric?" · Fabric 0.20.1 · 已校验 "+p.Required+" 个指定模组":" · 原版")+"，本服已就绪。";
                if(modsOnly&&p.Fabric)msg="仅模组已同步，可接力。可再同步本体和资源。";
                progress(msg,modsOnly&&p.Fabric?99:100);return msg;
            }
        } catch(Exception e) {
            ct.ThrowIfCancellationRequested();
            var group=e as AggregateException;
            var why=group==null?e as InvalidDataException:group.Flatten().InnerExceptions.OfType<InvalidDataException>().FirstOrDefault();
            if(why!=null)throw new IOException(why.Message);
            if(e is WebException)throw new IOException("版本或下载来源暂不可用，已校验的文件会保留，请稍后重试。");
            throw new IOException("本服同步未完成，请检查网络、磁盘与文件权限。已下载的文件会保留，可点重试。");
        }
    }
    // This receipt can only reveal two paths. It never becomes an install or launch approval.
    static byte[] LocationStamp(Plan p,ServerEntry item,string sourceHash,CancellationToken ct){
        const string changed="本机记录、清单或目录有变化，请在线重新核对。";
        string last=Child(p.Server,"last-set.txt"),fallback=Child(p.Game,"mods");
        foreach(var f in new[]{last,p.Game,p.ModDir,p.Marker,p.Marker+".mods",fallback})Plan.Ordinary(f);
        Need(Directory.Exists(p.Game)&&Directory.Exists(p.ModDir)&&(Installed(p)||ModsInstalled(p))&&
            File.Exists(last)&&new FileInfo(last).Length<128&&File.ReadAllText(last)==p.Group&&
            !File.Exists(fallback)&&(!Directory.Exists(fallback)||!Directory.EnumerateFileSystemEntries(fallback).Any()),changed);
        if(Regex.IsMatch(item.source,@"\A[A-Za-z]:\\")){
            Plan.Ordinary(item.source);
            if(String.Equals(item.source,BuiltIn.Station,StringComparison.OrdinalIgnoreCase))Need(StationFeed.Matches(p.Root,item.source,sourceHash),changed);
            else Need(File.Exists(item.source)&&new FileInfo(item.source).Length<=262144&&
                ServerManifest.RawStamp(File.ReadAllBytes(item.source))==sourceHash,changed);
        }
        var names=Directory.GetFileSystemEntries(p.ModDir).Where(f=>!SideNote(f)).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        Need(names.Length==item.count&&names.Length>=1&&names.Length<=128,changed);
        var hashes=new List<string>();
        foreach(var file in names){
            ct.ThrowIfCancellationRequested();Plan.Ordinary(file);
            Need(ServerManifest.FileOk(Path.GetFileName(file))&&File.Exists(file)&&new FileInfo(file).Length<=134217728,changed);
            using(var fs=File.OpenRead(file))hashes.Add(Path.GetFileName(file)+"="+Digest(fs,128));
        }
        var state=new{p.Root,p.Game,p.ModDir,item.id,item.source,item.address,item.installed,item.loader,item.digest,
                      item.releaseKey,item.personal,item.selectedMods,sourceHash,hashes};
        using(var sha=SHA256.Create())return sha.ComputeHash(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(state)));
    }
    internal static string RememberLocation(string root,ServerEntry item,ServerPack pack,CancellationToken ct){
        try{
            var p=ServerPlan(root,item.id,pack,false);
            using(Lock(p.Root)){
                p.FabricProfile();p.Audit();
                var proof=LocationStamp(p,item,pack.SourceStamp,ct);
                return pack.SourceStamp+"."+Convert.ToBase64String(ProtectedData.Protect(proof,null,DataProtectionScope.CurrentUser));
            }
        }catch{ct.ThrowIfCancellationRequested();return null;}
    }
    internal static string[] LastLocation(string root,ServerEntry item,CancellationToken ct){
        const string error="上次组合无法核实。请在线核对清单和本机文件。";
        try{
            var data=item.offlineProof.Split('.');
            Need(data.Length==2&&data[0].Length==64,error);
            var p=ServerPlan(root,item.id,new ServerPack{Digest=item.digest,Minecraft=item.installed,Loader=item.loader,Count=item.count},true);
            byte[] saved=ProtectedData.Unprotect(Convert.FromBase64String(data[1]),null,DataProtectionScope.CurrentUser);
            Need(saved.SequenceEqual(LocationStamp(p,item,data[0],ct)),error);
            return new[]{p.Game,p.ModDir};
        }catch{ct.ThrowIfCancellationRequested();throw new InvalidDataException(error);}
    }
    internal static string[] ServerHandoff(string root,string serverId,ServerPack pack,CancellationToken ct) {
        var p=ServerPlan(root,serverId,pack,false);
        using(Lock(p.Root)){
            Need((Installed(p)||ModsInstalled(p))&&Directory.Exists(p.Game),"本服游戏目录未就绪，请先同步或修复。");
            if(p.Fabric){
                p.FabricProfile();p.CheckMods();
                foreach(var mod in p.Mods)mod.Ensure(ct,false);
                p.Audit();
                string fallback=Child(p.Game,"mods");
                Need(!Directory.Exists(fallback)||!Directory.EnumerateFileSystemEntries(fallback).Any(),
                    "本服游戏目录下另有 mods 内容，请先核对并移出，未改动文件。");
            }
            return new[]{p.Game,p.Fabric?p.ModDir:""};
        }
    }
    // Only the active, reviewed set. Keep the unmanaged external instance out of the synced folders.
    internal static string MakeRelay(string root,string id,ServerPack pack,CancellationToken ct){
        var p=ServerPlan(root,id,pack,false);
        using(Lock(p.Root)){
            Need(p.Fabric&&(Installed(p)||ModsInstalled(p)),"请先同步本服模组。");
            p.FabricProfile();p.Audit();ct.ThrowIfCancellationRequested();
            string basePath=Child(p.Server,"relay");
            string name=p.Group.Substring(0,10)+"-"+Guid.NewGuid().ToString("N").Substring(0,10);
            string final=Child(basePath,name),temp=final+".preparing",mods=Child(temp,"mods");
            Plan.Ordinary(mods);Plan.Ordinary(final);
            Need(!Directory.Exists(temp)&&!Directory.Exists(final),"接力目录已存在。");
            Directory.CreateDirectory(mods);
            foreach(var mod in p.Mods){
                ct.ThrowIfCancellationRequested();
                string target=Path.Combine(mods,Path.GetFileName(mod.FileName));
                Plan.Ordinary(target);Plan.Ordinary(mod.FileName);
                Need(target.Length<255,"接力路径过长，改用较短的游戏根目录。");
                using(var src=File.OpenRead(mod.FileName))
                using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    Copy(src,output,mod.Size,ct);
                Need(Good(target,mod.Size,mod.Hash)&&(mod.Second==null||Good(target,mod.Size,mod.Second))&&
                    (mod.Third==null||Good(target,mod.Size,mod.Third)),"接力副本与当前清单不符。");
            }
            ct.ThrowIfCancellationRequested();
            Need(Directory.EnumerateFileSystemEntries(mods).Count()==p.Required,"接力文件有变化。");
            Directory.Move(temp,final);
            return final;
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
                progress("读取 Mojang 官方版本信息",0);
                p.Load(ct,true);
                Deploy(p,progress,ct);
                string msg="已准备 "+version+" 原版。";
                progress(msg,100);return msg;
            }
        } catch(Exception ex) {
            ct.ThrowIfCancellationRequested();
            var error=ex.GetBaseException() as InvalidDataException;
            throw new IOException(error==null?"安装中断，请检查磁盘、网络与目录权限后重试。":error.Message);
        }
    }
    static void Deploy(Plan p,Action<string,int> progress,CancellationToken ct) {
        ApplyReview(p);p.CheckMods();
        if(!p.Hosted&&!p.Library && File.Exists(p.Marker))File.Delete(p.Marker);
        progress((p.Local==null?"准备便携 Java ":"核对本机 Java ")+p.Major,3);p.Runtime(ct,true);
        var all=p.Jars.Concat(new[]{p.LogFile}).Concat(p.Mods).Concat(p.Objects).ToArray();
        long total=all.Sum(i=>i.Size),done=0;
        int files=0,last=5;object gate=new object();
        bool switched=false;
        progress(p.Source=="official"?"从官方源校验游戏、库和资源":p.Source=="bmclapi"?"校验游戏、库和资源 · 官方 / BMCLAPI":p.Source=="custom"?"校验游戏、库和资源 · 官方 / 自定义镜像":"校验游戏、库和资源 · 官方 / 自动回退",5);
        var failed=new List<string>();int checkedOk=0,reused=0,missingMusic=0;
        var lastSignal=System.Diagnostics.Stopwatch.StartNew();
        foreach(var j in p.Jars)j.GroupName=j.FileName==p.Client?"游戏本体":"游戏库";
        foreach(var j in p.Mods)j.GroupName="模组";
        p.LogFile.GroupName="日志配置";
        Parallel.ForEach(all,new ParallelOptions{MaxDegreeOfParallelism=DownloadThreads,CancellationToken=ct},item=>{
            item.Switched=mirror=>{
                lock(gate)if(!switched) {
                    switched=true;progress(mirror?"部分文件改用 "+MirrorLabel(p.Source)+"，仍按官方摘要校验":"部分文件已回退官方源",last);
                }
            };
            string err=null;
            try{item.Ensure(ct,true);}
            catch(InvalidDataException issue){err=issue.Message;}
            catch(WebException net){
                var response=net.Response as HttpWebResponse;
                err=Path.GetFileName(item.FileName)+" · "+(response==null?net.Status.ToString():"HTTP "+(int)response.StatusCode);
                if(response!=null)response.Dispose();
            }
            catch(IOException){err="文件读写失败 "+Path.GetFileName(item.FileName);}
            catch(UnauthorizedAccessException){err="目标目录不可写";}
            ct.ThrowIfCancellationRequested();
            lock(gate) {
                if(err!=null){
                    var line=(item.GroupName??"资源")+" "+err;
                    if(item.Music&&!File.Exists(item.FileName))missingMusic++;
                    failed.Add(line);if(failed.Count<=12)progress("待修复 · "+line,last);
                }else{checkedOk++;if(item.Copied)reused++;}
                done+=item.Size; files++; int percent=5+(int)(done*94/total);
                if(percent>last || files%100==0||lastSignal.ElapsedMilliseconds>1500||files==all.Length) {
                    lastSignal.Restart();
                    last=percent;progress("已核 "+checkedOk+" / "+all.Length+" · 复用 "+reused+(failed.Count==0?"":" · 待补 "+failed.Count),percent);
                }
            }
        });
        ct.ThrowIfCancellationRequested();
        if(failed.Count>0){
            if((p.Library||p.Hosted)&&failed.Count==missingMusic)p.Deferred=missingMusic;
            else{
                string reason=failed.Count==missingMusic?"还缺 "+missingMusic+" 个音乐资源。":failed.Count+" 项未完成。"+failed.First();
                throw new InvalidDataException(reason+" 已校验 "+checkedOk+" / "+all.Length+" 项，保留已下载内容，重试仅补缺。");
            }
        }
        Directory.CreateDirectory(p.Game);
        foreach(string sub in new[]{"java","jna","netty","lwjgl"})Directory.CreateDirectory(Child(p.Native,sub));
        p.CheckMods();p.Audit();
        Directory.CreateDirectory(Path.GetDirectoryName(p.Marker));
        if(p.Deferred!=0&&p.Hosted){
            string pending=p.Marker+".pending",temp=p.Marker+"."+Guid.NewGuid().ToString("N");
            Plan.Ordinary(pending);Plan.Ordinary(pending+".part");
            File.WriteAllText(pending+".part",p.Deferred.ToString());WriteAtomic(pending+".part",pending);
            File.WriteAllText(temp,p.PackId);WriteAtomic(temp,p.Marker+".mods");
            return;
        }
        if(p.Forge!=null)PrepareForge(p,progress,ct);
        if(p.Library){LibraryMarker(p);return;}
        File.WriteAllText(p.Marker+".part",p.PackId+"-"+p.Version);
        WriteAtomic(p.Marker+".part",p.Marker);
        if(p.Hosted){Plan.Ordinary(p.Marker+".pending");if(File.Exists(p.Marker+".pending"))File.Delete(p.Marker+".pending");}
    }
    internal static string Server(string input) {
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
        var a=new List<string>{"-Xms512M","-Xmx"+p.Heap+"M","-XX:-CreateCoredumpOnCrash","-XX:ErrorFile=NUL",
            "-XX:HeapDumpPath=MojangTricksIntelDriversForPerformance_javaw.exe_minecraft.exe.heapdump",
            "--enable-native-access=ALL-UNNAMED",
            "-Djava.library.path="+(p.FlatNatives?p.Native:Child(p.Native,"java")),
            "-Djna.tmpdir="+(p.FlatNatives?p.Native:Child(p.Native,"jna")),
            "-Dorg.lwjgl.system.SharedLibraryExtractPath="+(p.FlatNatives?p.Native:Child(p.Native,"lwjgl")),
            "-Dio.netty.native.workdir="+(p.FlatNatives?p.Native:Child(p.Native,"netty")),
            "-Dminecraft.launcher.brand=Starpost","-Dminecraft.launcher.version=3.6.1",
            "-Dlog4j.configurationFile="+new Uri(p.Log).AbsoluteUri};
        if(p.LegacyUnsafe)a.Add("--sun-misc-unsafe-memory-access=allow");
        else if(p.Major==25)a.AddRange(new[]{"-XX:StackShadowPages=32","--add-exports","java.base/jdk.internal.misc=ALL-UNNAMED"});
        if(p.Library)a.AddRange(p.FabricArgs);
        else if(p.Fabric)a.AddRange(new[]{"-XX:+UnlockDiagnosticVMOptions","-XX:-UseBASE64Intrinsics","-DFabricMcEmu= net.minecraft.client.main.Main "});
        if(p.Hosted && p.Fabric)a.Add("-Dfabric.modsFolder="+p.ModDir);
        if(!String.IsNullOrEmpty(p.WindowTitle))a.Add(TitleAgentArgument(p.WindowTitle));
        a.AddRange(p.ExtraJvm);
        a.Add("-cp");a.Add(String.Join(";",p.Jars.Select(j=>j.FileName)));
        a.Add(p.Forge!=null?ForgeMain:p.Fabric?(p.Library&&p.Loader.StartsWith("quilt-",StringComparison.Ordinal)?QuiltKnot:Knot):Main);
        return a;
    }
    public static Process Launch(string root,string version,bool optimized,string address,GameAccount account) {
        return Start(new Plan(root,version,optimized),address,account);
    }
    static string EnsureTitleAgent(){
        using(var res=System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("Starpost.TitleAgent.jar")){
            Need(res!=null,"标题代理组件缺失，请修复安装。");
            byte[] data;
            using(var ms=new MemoryStream()){
                byte[] buf=new byte[8192];int n;while((n=res.Read(buf,0,buf.Length))>0){Need(ms.Length+n<=2097152,"标题代理组件过大。");ms.Write(buf,0,n);}data=ms.ToArray();
            }
            Need(data.Length>0,"标题代理组件为空。");
            string hash;using(var sha=SHA256.Create())hash=Hex(sha.ComputeHash(data));
            string dir=Environment.GetEnvironmentVariable("STARPOST_AGENT_HOME");
            if(String.IsNullOrEmpty(dir))dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Starpost","support");
            Directory.CreateDirectory(dir);Plan.Ordinary(dir);
            string path=Path.Combine(dir,"title-agent-"+hash.Substring(0,16)+".jar");
            if(Good(path,data.Length,hash))return path;
            string temp=path+"."+Guid.NewGuid().ToString("N")+".part";
            try{
                File.WriteAllBytes(temp,data);
                try{if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);}catch(IOException){if(!Good(path,data.Length,hash))throw;}
            }finally{if(File.Exists(temp))File.Delete(temp);}
            Need(Good(path,data.Length,hash),"标题代理文件未能写入。");return path;
        }
    }
    internal static string TitleAgentArgument(string title){
        Need(!String.IsNullOrEmpty(title)&&title.Length<=64&&!title.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format),"窗口标题最多 64 个可见字符。");
        return "-javaagent:"+EnsureTitleAgent()+"="+Convert.ToBase64String(Encoding.UTF8.GetBytes(title));
    }
    internal static string ResolveServer(string address,string autoJoin,string version){
        string server=Server(address);
        if(server.Length==0&&!String.IsNullOrEmpty(autoJoin)){Need(QuickPlaySupported(version),"自动进入服务器需要 Minecraft 1.20 或更新版本。");server=Server(autoJoin);}
        return server;
    }
    static Process Start(Plan p,string address,GameAccount account) {
        string server=ResolveServer(address,p.AutoJoin,p.Version);
        bool thirdParty=account!=null&&account.ThirdParty;
        Need(account!=null && account.Current && !String.IsNullOrEmpty(account.AccessToken) &&
             Regex.IsMatch(account.Name??"",@"\A\w{1,16}\z") && Regex.IsMatch(account.Uuid??"",@"\A[0-9a-fA-F]{32}\z")
             && (thirdParty || !String.IsNullOrWhiteSpace(account.ClientId)),"请先完成账号登录。");
        try {
            using(Lock(p.Root)) {
                Need(Installed(p),"请先安装或修复本版本。");
                p.Load(CancellationToken.None,false);p.CheckMods();p.Audit();p.Runtime(CancellationToken.None,false);
                foreach(var f in p.Jars.Concat(p.Mods).Concat(new[]{p.LogFile}).Concat(p.Objects))
                    if(!p.Library||!p.DeferMusic||!f.Music||File.Exists(f.FileName))f.Ensure(CancellationToken.None,false);
                if(p.Forge!=null)LoadForge(p);
                var args=VM(p);
                if(thirdParty)args.Insert(0,"-javaagent:"+account.AuthlibPath+"="+account.ThirdPartyUrl);
                args.AddRange(new[]{"--username",account.Name,"--version",p.LaunchVersion??p.Version,"--gameDir",p.Game,
                    "--assetsDir",p.Assets,"--assetIndex",p.Index,"--uuid",account.Uuid,
                    "--accessToken",account.AccessToken});
                if(!thirdParty)args.AddRange(new[]{"--clientId",account.ClientId,"--xuid",account.Xuid??""});
                args.Add("--versionType");args.Add("release");
                args.AddRange(p.LoaderGame);
                if(thirdParty)args.AddRange(new[]{"--userType","mojang"});
                else if(p.Library && p.Major<=21)args.AddRange(new[]{"--userType","msa"});
                if(p.WindowWidth>0)args.AddRange(new[]{"--width",p.WindowWidth.ToString(),"--height",p.WindowHeight.ToString()});
                if(p.Fullscreen)args.Add("--fullscreen");
                args.AddRange(p.ExtraGame);
                if(server.Length>0)args.AddRange(new[]{"--quickPlayMultiplayer",server});
                var info=new ProcessStartInfo(p.Java,String.Join(" ",args.Select(Quote))) {
                    UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=p.Game
                };
                foreach(string key in new[]{"_JAVA_OPTIONS","JAVA_TOOL_OPTIONS","JDK_JAVA_OPTIONS","CLASSPATH"})
                    info.EnvironmentVariables.Remove(key);
                info.EnvironmentVariables["JAVA_HOME"]=Path.GetDirectoryName(Path.GetDirectoryName(p.Java));
                Need(info.Arguments.Length<32000,"启动路径过长，请改用较短的本机安装目录。");
                Need(account.Current,"游戏授权已过期，请返回游戏账号页重新授权。");
                return Process.Start(info);
            }
        } catch(InvalidDataException){throw;}
          catch {throw new IOException("无法启动游戏，请先修复安装并核对运行环境。");}
    }
}
}
