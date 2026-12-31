// Windows / .NET Framework 4.8. No server address, credentials, installation or persistent state here.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Net;
using System.Net.Cache;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace Starpost {
public sealed class PackItem {
    public string Project, Version, File, Name, Category, Side, Url;
    public int Size, MinMemoryGB;
    internal string Sha1,Sha256,Sha512,Origin,Environment;
    internal bool Personal;
    internal string[] Provides=new string[0];
    internal Map ProvidedProjects=new Map();
    internal Map Breaks=new Map();
    internal string ProjectKey { get { return Url.StartsWith("https://cdn.modrinth.com/data/",StringComparison.Ordinal)?Url.Split('/')[4]:null; } }
    internal string ReleaseKey { get { return ProjectKey==null?null:Url.Split('/')[6]; } }
    public bool Required, Recommended, Selected;
    public string[] Requires, Conflicts;
    public string Credit {
        get {
            if(Origin=="owner"||Project.StartsWith("owner-",StringComparison.Ordinal))return "服主直供 · "+new Uri(Url).GetLeftPart(UriPartial.Authority);
            if(Origin=="github")return "GitHub · "+String.Join("/",Url.Split('/').Skip(3).Take(2));
            return "Modrinth · https://modrinth.com/mod/"+ProjectKey;
        }
    }
}
public sealed class ServerPack {
    public string Name, Minecraft, Loader, Digest, Summary;
    public int Count;
    public byte[] Pack;
    public string[] Details;
    internal bool LocalLibrary;
    internal string LocalPlatform="fabric";
    public int Schema=1;
    public string Release="";
    public string OwnerOrigin {get;internal set;}
    internal string Location, OwnerApproval;
    internal bool Github {get{return Items.Any(x=>x.Selected&&x.Origin=="github");}}
    internal string GitApproval,SourceStamp;
    internal string Notice;
    public PackItem[] Items=new PackItem[0];
    internal byte[] Catalog;
}
public static partial class ServerManifest {
    // A server can be the first page opened. Match Engine's transport policy even
    // before its static constructor runs. Certificate checks stay with Windows.
    static ServerManifest(){ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;}
    const string Pin="26.4.1", Loader="0.20.1", Index="modrinth.index.json";
    const string PublicRelease="26.4.1-r1";
    const string PublicIndex=PublicRelease+"-1B0F2F66A40761053585DA9081F1D00AF42B9D7798CE91975DE04638A821BE80";
    const int Max=262144;
    // The release directory is bound to the actual pack bytes, not the editable UI rows.
    static readonly Dictionary<string,string> Verified=new Dictionary<string,string>();
    static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=Max,RecursionLimit=12};}
    static void Need(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
    static bool Match(string s,string pattern){return s!=null&&Regex.IsMatch(s,@"\A(?:"+pattern+@")\z",RegexOptions.CultureInvariant);}
    static string S(Map m,string key){object v;return m.TryGetValue(key,out v)?v as string:null;}
    static void Keys(Map m,params string[] allowed){
        Need(m!=null,"清单格式错误。");
        foreach(string k in m.Keys)Need(Array.IndexOf(allowed,k)>=0,"清单含不支持的字段。");
    }
    static byte[] Read(Stream input,int limit,CancellationToken ct){
        using(var b=new MemoryStream()){
            byte[] a=new byte[8192];int n;
            while((n=input.Read(a,0,a.Length))>0){
                ct.ThrowIfCancellationRequested();Need(b.Length+n<=limit,"清单过大。");b.Write(a,0,n);
            }
            return b.ToArray();
        }
    }
    static byte[] Fetch(string source,out bool zip,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        Need(!String.IsNullOrWhiteSpace(source)&&source.Length<=2048,"请选择服主清单。");
        zip=source.EndsWith(".mrpack",StringComparison.OrdinalIgnoreCase);
        Need(zip||source.EndsWith(".json",StringComparison.OrdinalIgnoreCase),"仅支持 .json 或 .mrpack。");
        if(Regex.IsMatch(source,@"^[A-Za-z]:[\\/]")){
            Need(source.IndexOf(':',2)<0&&!Regex.IsMatch(source,@"(^|[\\/])\.\.?([\\/]|$)"),"请使用本机绝对路径。");
            var file=new FileInfo(source);
            Need(file.Exists && file.Length<=Max && (file.Attributes&FileAttributes.ReparsePoint)==0,"清单缺失、过大或为文件链接。");
            using(var f=file.OpenRead())return Read(f,Max,ct);
        }
        Uri u;
        Need(Uri.TryCreate(source,UriKind.Absolute,out u) && u.Scheme==Uri.UriSchemeHttps &&
             u.IsDefaultPort && u.HostNameType==UriHostNameType.Dns && u.Host.Contains(".")&&!u.IsLoopback&&
             u.Fragment==""&&u.Query==""&&u.UserInfo==""&&source.IndexOf('\\')<0&&
             !Regex.IsMatch(u.DnsSafeHost,@"\.(localhost|local|internal|lan|home)\.?$",RegexOptions.IgnoreCase)&&
             !Regex.IsMatch(source,@"[\s@#?]|(?:/|%2f|%5c)(?:\.|%2e){1,2}(?:/|%2f|%5c)",RegexOptions.IgnoreCase),
             "仅支持本机绝对路径或公开 HTTPS 清单直链，不带登录信息、查询参数或跳转。");
        var req=(HttpWebRequest)WebRequest.Create(u);
        req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;req.CookieContainer=null;req.Timeout=12000;req.ReadWriteTimeout=12000;
        req.UserAgent="Starpost/1.0 ServerManifest";req.CachePolicy=new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
        using(ct.Register(req.Abort))using(var res=(HttpWebResponse)req.GetResponse()){
            Need(res.StatusCode==HttpStatusCode.OK&&res.ContentLength<=Max,"清单下载被拒绝。");
            using(var s=res.GetResponseStream())return Read(s,Max,ct);
        }
    }
    static Map Decode(byte[] raw){
        string text=Utf.GetString(raw).TrimStart('\ufeff');
        var json=Json();
        // Each object has a separate key set. Reject duplicates before the serializer can merge them.
        var levels=new Stack<HashSet<string>>();
        foreach(Match t in Regex.Matches(text,@"\{|\}|""(?:[^""\\]|\\.)*""\s*:?")){
            if(t.Value=="{"){Need(levels.Count<12,"清单层次过多。");levels.Push(new HashSet<string>());}
            else if(t.Value=="}")levels.Pop();
            else if(t.Value.EndsWith(":")){
                string key=json.Deserialize<string>(t.Value.Substring(0,t.Length-1).TrimEnd());
                Need(key!="__type"&&levels.Peek().Add(key),"清单含重复或不允许的键。");
            }
        }
        Need(levels.Count==0,"清单结构不完整。");
        return (Map)json.DeserializeObject(text);
    }
    static object[] Import(byte[] raw,CancellationToken ct,out string name,out string mc,out string loader){
        byte[] index=null;
        using(var z=new ZipArchive(new MemoryStream(raw),ZipArchiveMode.Read)){
            Need(z.Entries.Count<=8,"该整合包含额外内容，请提供纯客户端清单。");
            foreach(var entry in z.Entries){
                if(entry.FullName==Index){
                    Need(index==null&&entry.Length<=Max,"索引重复或过大。");
                    using(var s=entry.Open())index=Read(s,Max,ct);
                } else Need(entry.FullName=="overrides/Starpost/README.txt" || entry.FullName=="overrides/" ||
                    entry.FullName=="overrides/Starpost/","不导入覆盖文件、嵌入模组、脚本或额外目录。");
            }
        }
        Need(index!=null,"缺少 Modrinth 根索引。");
        var src=Decode(index);
        Keys(src,"formatVersion","game","versionId","name","summary","dependencies","files");
        Need((int)src["formatVersion"]==1 && S(src,"game")=="minecraft","仅支持 Modrinth v1。");
        name=S(src,"name");
        Map deps=(Map)src["dependencies"];Keys(deps,"minecraft","fabric-loader");
        mc=S(deps,"minecraft");loader=S(deps,"fabric-loader");
        Need(loader==Loader,"导入整合包仅支持指定 Fabric 版本。");
        var mods=new List<object>();
        foreach(Map f in (object[])src["files"]){
            Keys(f,"path","hashes","env","downloads","fileSize");
            if(f.ContainsKey("env")){
                var env=(Map)f["env"];Keys(env,"client","server");
                Need(S(env,"client")=="required","请选择仅含明确必需客户端模组的清单。");
            }
            var h=(Map)f["hashes"];Keys(h,"sha1","sha512");
            var urls=(object[])f["downloads"];string path=S(f,"path");
            Need(urls.Length==1&&path.StartsWith("mods/",StringComparison.Ordinal),"仅可使用单一来源的客户端模组。");
            string url=(string)urls[0];var bits=url.Split('/');
            Need(bits.Length==8,"需要 Modrinth CDN 版本直链。");
            mods.Add(new Map{{"project",bits[4]},{"version",bits[6]},{"file",path.Substring(5)},
                {"size",f["fileSize"]},{"url",url},{"sha1",h["sha1"]},{"sha512",h["sha512"]}});
        }
        return mods.ToArray();
    }

    internal static string RawStamp(byte[] raw){
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(raw)).Replace("-","");
    }
    static string Fingerprint(ServerPack p){
        using(var h=SHA256.Create())using(var b=new MemoryStream()){
            byte[] head=Utf.GetBytes("Starpost-servers/1\n"+p.Name+"\n"+p.Minecraft+"\n"+p.Loader+"\n"+p.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)+"\n");
            b.Write(head,0,head.Length);if(p.Pack!=null)b.Write(p.Pack,0,p.Pack.Length);
            return BitConverter.ToString(h.ComputeHash(b.ToArray())).Replace("-","").ToLowerInvariant();
        }
    }
    public static bool Trusted(ServerPack p){
        if(p==null||p.Name==null||p.Minecraft==null||p.Loader==null||p.Count<0||p.Count>64||
            (p.Count==0)!=(p.Pack==null)||(p.Pack!=null&&p.Pack.Length>Max))return false;
        lock(Verified)return p.Digest!=null&&Verified.ContainsKey(p.Digest)&&p.Digest==Fingerprint(p);
    }
    internal static string OwnerDirectory(ServerPack p){
        lock(Verified)return Verified[p.Digest];
    }
    internal static void ConfirmOwner(ServerPack p,string id,string location){
        Need(Trusted(p)&&OwnerDirectory(p)!=null&&OwnerDirectory(p)+(p.Schema==4?"station.json":"client-v3.json")==location,
             "服主来源已变更，请重新核对。");
        p.OwnerApproval=id+"|"+p.Digest;
    }
    static string ValidateOwner(string origin,string release,string source,string leaf="client-v3.json"){
        Need(Match(origin,@"https://(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}")&&origin.Length<=261&&
             !Regex.IsMatch(origin,@"(?:/|\.)modrinth\.com$|\.local$|\.localhost$|\.home$|\.lan$|\.internal$")&&
             Match(release,@"[a-zA-Z0-9][a-zA-Z0-9_.-]{0,39}")&&!release.Contains("..")&&release!=PublicRelease,
             "服主须指定独立的公开 HTTPS 来源及新的发布号。");
        string root=origin+"/releases/"+release+"/";
        Need(source==root+leaf,"服主直供仅允许同源发布目录里的 HTTPS 清单。");
        return root;
    }
    // Small standalone Fabric mods only. This is package hygiene, not a sandbox.
    static void CheckOwnerPath(string path){
        Need(!Regex.IsMatch(path,@"(?i)ysm|yes[_. -]*steve[_. -]*model|模型|(?:^|[/_. +-])(?:ops|whitelist|banned-players|banned-ips|server-lock|serverconfig|usercache|credentials|private|secrets?|tokens?|backups?|playerdata|world|saves|logs|config|defaultconfigs)(?:$|[/_. +-])"),
             "服主文件包含模型或非客户端内容。");
    }
    internal static void InspectOwner(string file,bool both){
        using(var z=ZipFile.OpenRead(file)){
            const string mod="fabric.mod.json";
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            long total=0;
            Need(z.Entries.Count>0&&z.Entries.Count<=20000,"服主模组的条目数异常。");
            foreach(var e in z.Entries){
                var path=e.FullName;
                Need(path.Length>0&&path.Length<=512&&Match(path,@"(?:[A-Za-z0-9_$+-]+/)*(?:[A-Za-z0-9_$+-][A-Za-z0-9_.$+-]*)?")&&
                    names.Add(path)&&(path.EndsWith("/",StringComparison.Ordinal)?e.Length==0:
                    path==mod||path=="META-INF/MANIFEST.MF"||path=="LICENSE"||path=="LICENSE.txt"||
                    Regex.IsMatch(path,@"\.(?:class|mixins\.json|accesswidener)\z"))&&
                    e.Length<=134217728&&(total+=e.Length)<=536870912,
                    "服主模组含嵌套包、私有目录或不支持的条目。");
                CheckOwnerPath(path);
            }
            var entry=z.GetEntry(mod);
            Need(entry!=null&&entry.Length<=Max,"服主文件缺少 Fabric 模组信息。");
            Map info;
            using(var s=entry.Open())info=Decode(Read(s,Max,CancellationToken.None));
            string id=S(info,"id");
            object schema,nested;
            Need(info.TryGetValue("schemaVersion",out schema)&&object.Equals(schema,1)&&
                Match(id,@"[a-z][a-z0-9_-]{1,63}")&&Match(S(info,"version"),@"[A-Za-z0-9][A-Za-z0-9_+.-]{0,119}")&&
                (!info.TryGetValue("jars",out nested)||(nested is object[]&&((object[])nested).Length==0))&&
                (!info.ContainsKey("environment")||S(info,"environment")=="*"||(!both&&S(info,"environment")=="client")),
                "服主模组的 Fabric 侧别或身份不匹配。");
            CheckOwnerPath(id);
            if(info.ContainsKey("name"))CheckOwnerPath(S(info,"name")??"");
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryInfo { public uint Size, Load; public ulong Physical, Free, TotalPage, FreePage, Virtual, FreeVirtual, Extra; }
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryInfo data);
    public static int MemoryGB(){
        var m=new MemoryInfo{Size=(uint)Marshal.SizeOf(typeof(MemoryInfo))};
        return GlobalMemoryStatusEx(ref m)?(int)((m.Physical+536870912UL)/1073741824UL):0;
    }
    static string[] Links(Map m,string key,string id){
        var a=m[key] as object[];
        Need(a!=null&&a.Length<64,"依赖与冲突须为项目编号数组。");
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var o in a)Need(Match(o as string,"(?:owner-)?[A-Za-z0-9]{8}")&&(string)o!=id&&seen.Add((string)o),"依赖或冲突项无效、重复或指向自身。");
        return seen.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
    }
    static void Visit(PackItem item,Dictionary<string,PackItem> all,HashSet<string> chain,HashSet<string> done){
        if(done.Contains(item.Project))return;
        Need(chain.Add(item.Project),"客户端清单含循环依赖。");
        foreach(string id in item.Requires)Visit(all[id],all,chain,done);
        chain.Remove(item.Project);done.Add(item.Project);
    }
    static HashSet<string> Closure(IEnumerable<string> ids,Dictionary<string,PackItem> all){
        var result=new HashSet<string>(StringComparer.Ordinal);
        foreach(var id in ids) {
            Need(id!=null&&all.ContainsKey(id),"选项已不在清单中，请重新选择。");
            Visit(all[id],all,new HashSet<string>(),result);
        }
        return result;
    }
    static void Choose(PackItem[] items,IEnumerable<string> selected){
        var all=items.ToDictionary(x=>x.Project,StringComparer.Ordinal);
        foreach(var x in items) {
            Need(x.Requires.All(all.ContainsKey)&&(x.Origin!=null||x.Conflicts.All(all.ContainsKey)),"客户端清单有未列出的依赖或冲突项。");
            Need(!x.Requires.Intersect(x.Conflicts).Any(),"同一项不能既依赖又冲突。");
        }
        Closure(all.Keys,all);
        var required=Closure(items.Where(x=>x.Required).Select(x=>x.Project),all);
        Need(required.Count>0,"清单至少需要一个必选项。");
        var defaults=new HashSet<string>(required);
        foreach(var x in items.Where(x=>x.Recommended&&!x.Required)){
            var add=Closure(new[]{x.Project},all);add.UnionWith(defaults);
            if(!add.Any(k=>all[k].Conflicts.Any(add.Contains)))defaults=add;
        }
        var chosen=selected==null?defaults:Closure(selected,all);
        chosen.UnionWith(required);
        foreach(var x in items){
            x.Required=required.Contains(x.Project);x.Selected=chosen.Contains(x.Project);x.Recommended=defaults.Contains(x.Project);
            if(x.Selected)foreach(string other in x.Conflicts)
                Need(!chosen.Contains(other)||x.Breaks.ContainsKey(other),x.Name+" 与 "+(all.ContainsKey(other)?all[other].Name:other)+" 冲突，请调整可选项。");
        }
    }
    public static ServerPack Select(ServerPack pack,IEnumerable<string> selectedProjectIds){
        Need(Trusted(pack),"原清单已变化，请重新加载。");
        if(pack.Catalog==null)return pack;
        string ignore;
        return Parse(pack.Location,CancellationToken.None,out ignore,pack.Catalog,selectedProjectIds);
    }
    static ServerPack Parse(string source,CancellationToken ct,out string printable,byte[] catalog=null,IEnumerable<string> selected=null){
        bool zip=false;var raw=catalog??Fetch(source,out zip,ct);
        int schema=1;string release="",origin=null,ownerRoot=null;
        string name,mc,loader;object[] mods;
        if(zip)mods=Import(raw,ct,out name,out mc,out loader);
        else{
            var obj=Decode(raw);schema=(int)obj["schema"];
            if(schema==4){printable=null;var station=Universal(obj,raw,source,selected);station.SourceStamp=RawStamp(raw);return station;}
            if(schema==2||schema==3){
                release=S(obj,"release");
                if(schema==3){
                    Keys(obj,"schema","name","minecraft","fabric","release","mods","ownerOrigin");
                    origin=S(obj,"ownerOrigin");ownerRoot=ValidateOwner(origin,release,source);
                }else Keys(obj,"schema","name","minecraft","fabric","release","mods");
                Need(Match(release,@"[A-Za-z0-9_.-]{1,40}")&&S(obj,"minecraft")==Pin&&S(obj,"fabric")==Loader,
                    "新版方案仅支持 26.4.1 与 Fabric 0.20.1，请核对发行号。");
            }else{
                Keys(obj,"schema","name","minecraft","fabric","mods");
                Need(schema==1,"不支持的服主清单版本。");
            }
            name=S(obj,"name");mc=S(obj,"minecraft");loader=S(obj,"fabric");mods=(object[])obj["mods"];
        }
        Need(Match(name,@"[\p{L}\p{M}\p{Nd} _·.+()（）-]{1,56}")&&!String.IsNullOrWhiteSpace(name)&&name.Trim()==name,"清单名称需为 1 至 56 个简短可见字符。");
        Need(Match(mc,@"26\.(?:4(?:\.1)?|3|2|1(?:\.[12])?)"),"仅支持 26.1、26.1.1、26.1.2、26.2、26.3、26.4 和 26.4.1。请向服主核对版本。");
        Need((loader==""&&mods.Length==0)||(loader==Loader&&mods.Length>=1&&mods.Length<=64),
             "仅接受纯净版或 Fabric 0.20.1 的 1 至 64 个客户端模组。");
        var rows=new SortedDictionary<string,Map>(StringComparer.Ordinal);
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total=0;
        foreach(Map m in mods){
            bool owner=schema==3&&S(m,"source")=="owner";
            if(owner) Keys(m,"project","version","file","url","size","sha1","sha512","name","side","category","requires","conflicts","minMemoryGB","source","redistributable");
            else if(schema>=2) Keys(m,"project","version","file","url","size","sha1","sha512","name","side","category","requires","conflicts","minMemoryGB");
            else Keys(m,"project","version","file","url","size","sha1","sha512");
            string project=S(m,"project"),v=S(m,"version"),file=S(m,"file"),url=S(m,"url");
            Need(Match(project,owner?"owner-[A-Za-z0-9]{8}":"[A-Za-z0-9]{8}")&&Match(v,"[A-Za-z0-9]{8}")&&ids.Add(project),"模组项目或版本 ID 无效、重复。");
            Need(Match(file,@"[A-Za-z0-9_][A-Za-z0-9_.+-]{0,119}\.jar")&&!file.Contains("..")&&
                !Regex.IsMatch(file,@"^(?:con|aux|nul|prn|com[0-9]|lpt[0-9])\.",RegexOptions.IgnoreCase)&&names.Add(file),"模组文件名无效或重复。");
            string prefix="https://cdn.modrinth.com/data/"+project+"/versions/"+v+"/";
            if(owner){
                object declared;
                Need(m.TryGetValue("redistributable",out declared)&&true.Equals(declared)&&url==ownerRoot+"mods/"+file,
                     "服主模组需要分发权声明和本次同源文件直链。");
                CheckOwnerPath(file);
                CheckOwnerPath(S(m,"name")??"");
            }else Need(url==prefix+Uri.EscapeDataString(file)||url==prefix+file,"模组来源须为同项目、同版本的 Modrinth CDN 直链。");
            int size=(int)m["size"];total+=size;
            Need(size>0&&size<=134217728&&total<=536870912&&Match(S(m,"sha1"),"[a-f0-9]{40}")&&
                Match(S(m,"sha512"),"[a-f0-9]{128}")&&!Regex.IsMatch(S(m,"sha1"),"^0+$")&&!Regex.IsMatch(S(m,"sha512"),"^0+$"),"模组大小或摘要无效。");
            rows.Add(project,m);
        }
        Need(schema!=3||rows.Values.Any(row=>S(row,"source")=="owner"),"服主直供清单缺少服主项目。");
        int memory=schema>=2?MemoryGB():0;
        var entries=new List<PackItem>();
        foreach(var pair in rows){
            var m=pair.Value;string id=pair.Key;
            var x=new PackItem{Project=id,Version=S(m,"version"),File=S(m,"file"),Name=S(m,"file"),Size=(int)m["size"],
                Url=S(m,"url"),Category="other",Side="client",Required=true,Recommended=true,Selected=true,
                Requires=new string[0],Conflicts=new string[0]};
            if(schema>=2){
                x.Name=S(m,"name");x.Side=S(m,"side");x.Category=S(m,"category");x.MinMemoryGB=(int)m["minMemoryGB"];
                Need(Match(x.Name,@"[\p{L}\p{M}\p{Nd} _·.+()（）-]{1,56}")&&x.Name.Trim()==x.Name&&
                    Match(x.Side,"both|client|optional|adaptive")&&Match(x.Category,"api|performance|map|info|visual|gameplay|other")
                    &&x.MinMemoryGB>=0&&x.MinMemoryGB<=128,"条目的名称、范围、分类或内存建议无效。");
                x.Requires=Links(m,"requires",id);x.Conflicts=Links(m,"conflicts",id);
                x.Required=x.Side=="both"||x.Side=="client";
                x.Recommended=x.Required||(x.Side=="adaptive"&&(x.MinMemoryGB==0||memory>=x.MinMemoryGB));
            }
            entries.Add(x);
        }
        var items=entries.ToArray();
        foreach(var row in items){row.Sha1=S(rows[row.Project],"sha1");row.Sha512=S(rows[row.Project],"sha512");}
        if(schema>=2)Choose(items,selected);
        var details=new List<string>();var files=new List<object>();
        total=0;
        foreach(var item in items.Where(x=>x.Selected)){
            var m=rows[item.Project];string file=item.File;total+=item.Size;
            details.Add(file+" | "+item.Project+"/"+item.Version+" | "+new Uri(item.Url).Host);
            files.Add(new{path="mods/"+file,downloads=new[]{S(m,"url")},fileSize=(int)m["size"],
                hashes=new{sha1=S(m,"sha1"),sha512=S(m,"sha512")},env=new{client="required",server=item.Side=="both"?"required":"unsupported"}});
        }
        var p=new ServerPack{SourceStamp=RawStamp(raw),Name=name,Minecraft=mc,Loader=loader,Count=files.Count,Details=details.ToArray(),
            Schema=schema,Release=release,Items=items,Catalog=schema>=2?raw:null,
            OwnerOrigin=origin,Location=ownerRoot==null?null:source};
        if(loader!=""){
            string versionId="starpost-1";
            if(schema>=2){
                var normalized=items.Select(x=>new{x.Project,x.Version,x.File,x.Url,x.Name,x.Side,x.Category,x.MinMemoryGB,
                    x.Size,x.Requires,x.Conflicts,sha1=S(rows[x.Project],"sha1"),sha512=S(rows[x.Project],"sha512")}).ToArray();
                string bound=(ownerRoot==null?"":"owner/3\n"+ownerRoot+"\n")+Json().Serialize(normalized);
                using(var h=SHA256.Create())versionId=release+"-"+BitConverter.ToString(h.ComputeHash(Utf.GetBytes(bound))).Replace("-","");
                if(release==PublicRelease)Need(versionId==PublicIndex&&name=="群星驿站 · 轻装远行",
                    "首发清单与已核对的客户端及双端锁定版本不一致，请重新取得原清单。");
            }
            var index=new{formatVersion=1,game="minecraft",name=name,versionId=versionId,files=files,
                dependencies=new Map{{"minecraft",mc},{"fabric-loader",loader}}};
            byte[] data=Utf.GetBytes(Json().Serialize(index));
            using(var b=new MemoryStream()){
                using(var z=new ZipArchive(b,ZipArchiveMode.Create,true)){
                    var e=z.CreateEntry(Index,CompressionLevel.NoCompression);
                    e.LastWriteTime=new DateTimeOffset(2026,1,1,0,0,0,TimeSpan.Zero);
                    using(var w=e.Open())w.Write(data,0,data.Length);
                }
                p.Pack=b.ToArray();Need(p.Pack.Length<=Max,"清单过大。");
            }
        }
        ct.ThrowIfCancellationRequested();
        p.Digest=Fingerprint(p);
        p.Summary=mc+" · "+(loader==""?"原版，无模组":"Fabric "+loader+" · "+p.Count+" 项 · "+total+" B\n"+String.Join("\n",p.Details));
        printable=Json().Serialize(new{schema=1,name=name,minecraft=mc,fabric=loader,mods=new List<Map>(rows.Values)});
        lock(Verified)Verified[p.Digest]=ownerRoot;
        return p;
    }
    // Only after explicit install consent. An alternative release must also match the
    // public host metadata; a pack author's own description cannot assert compatibility.
    static Dictionary<string,Map> Metadata(string type,IEnumerable<string> ids,CancellationToken ct) {
        const int max=8*1024*1024;
        var request=(HttpWebRequest)WebRequest.Create("https://api.modrinth.com/v2/"+type+
            "?ids="+Uri.EscapeDataString(Json().Serialize(ids.ToArray())));
        request.UserAgent="Starpost/2.2 Client manifest check";
        request.AllowAutoRedirect=false;request.UseDefaultCredentials=false;
        request.Timeout=18000;request.ReadWriteTimeout=18000;request.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        using(ct.Register(request.Abort))using(var response=(HttpWebResponse)request.GetResponse()){
            Need(response.StatusCode==HttpStatusCode.OK&&response.ContentLength<=max,"无法核对 Modrinth 来源。");
            using(var body=response.GetResponseStream()){
                var data=new JavaScriptSerializer{MaxJsonLength=max,RecursionLimit=32}.DeserializeObject(Utf.GetString(Read(body,max,ct)));
                return ((object[])data).Cast<Map>().ToDictionary(m=>S(m,"id"),StringComparer.Ordinal);
            }
        }
    }
    internal static void VerifyVersions(ServerPack pack,CancellationToken ct){
        if(pack.Loader=="")return;
        Need(Trusted(pack),"清单已变更，请重新核对。");
        Modrinth.Verify(pack,ct);
    }
    public static ServerPack Load(string source,CancellationToken ct){
        try{string temp;return Parse(source,ct,out temp);}
        catch(InvalidDataException){throw;}
        catch(Exception){ct.ThrowIfCancellationRequested();throw new InvalidDataException("未能核实服主清单。请检查网络、来源及格式，原实例保持不变。");}
    }
    internal static string ConvertPack(string path){string text;Parse(path,CancellationToken.None,out text);return text;}
}
}

