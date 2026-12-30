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
    public bool Required, Recommended, Selected;
    public string[] Requires, Conflicts;
    public string Credit {
        get {
            switch(Project){
                case "1bokaNcj":return "Xaero · https://modrinth.com/mod/xaeros-minimap";
                case "NcUtCpym":return "Xaero · https://modrinth.com/mod/xaeros-world-map";
                default:return "Modrinth · https://modrinth.com/mod/"+Project;
            }
        }
    }
}
public sealed class ServerPack {
    public string Name, Minecraft, Loader, Digest, Summary;
    public int Count;
    public byte[] Pack;
    public string[] Details;
    public int Schema=1;
    public string Release="";
    public PackItem[] Items=new PackItem[0];
    internal byte[] Catalog;
}
public static class ServerManifest {
    // A server can be the first page opened. Match Engine's transport policy even
    // before its static constructor runs. Certificate checks stay with Windows.
    static ServerManifest(){ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;}
    const string Pin="26.4.1", Loader="0.20.1", Index="modrinth.index.json";
    const string PublicRelease="26.4.1-r1";
    const string PublicIndex=PublicRelease+"-1B0F2F66A40761053585DA9081F1D00AF42B9D7798CE91975DE04638A821BE80";
    const int Max=262144;
    static readonly HashSet<string> Verified=new HashSet<string>();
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
        req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;req.Timeout=12000;req.ReadWriteTimeout=12000;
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
        lock(Verified)return Verified.Contains(p.Digest)&&p.Digest==Fingerprint(p);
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
        foreach(var o in a)Need(Match(o as string,"[A-Za-z0-9]{8}")&&(string)o!=id&&seen.Add((string)o),"依赖或冲突项无效、重复或指向自身。");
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
            Need(x.Requires.Concat(x.Conflicts).All(all.ContainsKey),"客户端清单有未列出的依赖或冲突项。");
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
                Need(!chosen.Contains(other),x.Name+" 与 "+all[other].Name+" 冲突，请调整可选项。");
        }
    }
    public static ServerPack Select(ServerPack pack,IEnumerable<string> selectedProjectIds){
        Need(Trusted(pack),"原清单已变化，请重新加载。");
        if(pack.Catalog==null)return pack;
        string ignore;
        return Parse(null,CancellationToken.None,out ignore,pack.Catalog,selectedProjectIds);
    }
    static ServerPack Parse(string source,CancellationToken ct,out string printable,byte[] catalog=null,IEnumerable<string> selected=null){
        bool zip=false;var raw=catalog??Fetch(source,out zip,ct);
        int schema=1;string release="";
        string name,mc,loader;object[] mods;
        if(zip)mods=Import(raw,ct,out name,out mc,out loader);
        else{
            var obj=Decode(raw);schema=(int)obj["schema"];
            if(schema==2){
                Keys(obj,"schema","name","minecraft","fabric","release","mods");
                release=S(obj,"release");
                Need(Match(release,@"[A-Za-z0-9_.-]{1,40}")&&S(obj,"minecraft")==Pin&&S(obj,"fabric")==Loader,
                    "新版方案仅支持 26.4.1 与 Fabric 0.20.1，请核对发行号。");
            }else{
                Keys(obj,"schema","name","minecraft","fabric","mods");
                Need(schema==1,"不支持的服主清单版本。");
            }
            name=S(obj,"name");mc=S(obj,"minecraft");loader=S(obj,"fabric");mods=(object[])obj["mods"];
        }
        Need(Match(name,@"[\p{L}\p{M}\p{Nd} _·.+()（）-]{1,56}")&&!String.IsNullOrWhiteSpace(name)&&name.Trim()==name,"清单名称需为 1 至 56 个简短可见字符。");
        Need(Match(mc,@"26\.(?:4(?:\.1)?|3|2|1(?:\.[12])?)"),"游戏版本不在支持清单内，不自动换版。");
        Need((loader==""&&mods.Length==0)||(loader==Loader&&mods.Length>=1&&mods.Length<=64),
             "仅接受纯净版或 Fabric 0.20.1 的 1 至 64 个客户端模组。");
        var rows=new SortedDictionary<string,Map>(StringComparer.Ordinal);
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ids=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total=0;
        foreach(Map m in mods){
            if(schema==2) Keys(m,"project","version","file","url","size","sha1","sha512","name","side","category","requires","conflicts","minMemoryGB");
            else Keys(m,"project","version","file","url","size","sha1","sha512");
            string project=S(m,"project"),v=S(m,"version"),file=S(m,"file"),url=S(m,"url");
            Need(Match(project,"[A-Za-z0-9]{8}")&&Match(v,"[A-Za-z0-9]{8}")&&ids.Add(project),"模组项目或版本 ID 无效、重复。");
            Need(Match(file,@"[A-Za-z0-9_][A-Za-z0-9_.+-]{0,119}\.jar")&&!file.Contains("..")&&
                !Regex.IsMatch(file,@"^(?:con|aux|nul|prn|com[0-9]|lpt[0-9])\.",RegexOptions.IgnoreCase)&&names.Add(file),"模组文件名无效或重复。");
            string prefix="https://cdn.modrinth.com/data/"+project+"/versions/"+v+"/";
            Need(url==prefix+Uri.EscapeDataString(file)||url==prefix+file,"模组来源须为同项目、同版本的 Modrinth CDN 直链。");
            int size=(int)m["size"];total+=size;
            Need(size>0&&size<=134217728&&total<=536870912&&Match(S(m,"sha1"),"[a-f0-9]{40}")&&
                Match(S(m,"sha512"),"[a-f0-9]{128}")&&!Regex.IsMatch(S(m,"sha1"),"^0+$")&&!Regex.IsMatch(S(m,"sha512"),"^0+$"),"模组大小或摘要无效。");
            rows.Add(project,m);
        }
        int memory=schema==2?MemoryGB():0;
        var entries=new List<PackItem>();
        foreach(var pair in rows){
            var m=pair.Value;string id=pair.Key;
            var x=new PackItem{Project=id,Version=S(m,"version"),File=S(m,"file"),Name=S(m,"file"),Size=(int)m["size"],
                Url=S(m,"url"),Category="other",Side="client",Required=true,Recommended=true,Selected=true,
                Requires=new string[0],Conflicts=new string[0]};
            if(schema==2){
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
        if(schema==2)Choose(items,selected);
        var details=new List<string>();var files=new List<object>();
        total=0;
        foreach(var item in items.Where(x=>x.Selected)){
            var m=rows[item.Project];string file=item.File;total+=item.Size;
            details.Add(file+" | "+item.Project+"/"+item.Version+" | cdn.modrinth.com");
            files.Add(new{path="mods/"+file,downloads=new[]{S(m,"url")},fileSize=(int)m["size"],
                hashes=new{sha1=S(m,"sha1"),sha512=S(m,"sha512")},env=new{client="required",server=item.Side=="both"?"required":"unsupported"}});
        }
        var p=new ServerPack{Name=name,Minecraft=mc,Loader=loader,Count=files.Count,Details=details.ToArray(),
            Schema=schema,Release=release,Items=items,Catalog=schema==2?raw:null};
        if(loader!=""){
            string versionId="starpost-1";
            if(schema==2){
                var normalized=items.Select(x=>new{x.Project,x.Version,x.File,x.Url,x.Name,x.Side,x.Category,x.MinMemoryGB,
                    x.Size,x.Requires,x.Conflicts,sha1=S(rows[x.Project],"sha1"),sha512=S(rows[x.Project],"sha512")}).ToArray();
                using(var h=SHA256.Create())versionId=release+"-"+BitConverter.ToString(h.ComputeHash(Utf.GetBytes(Json().Serialize(normalized)))).Replace("-","");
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
        lock(Verified)Verified.Add(p.Digest);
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
    internal static void VerifyVersions(ServerPack pack,CancellationToken ct) {
        if(pack.Catalog==null)return;
        Need(Trusted(pack),"清单已变更，请重新核对。");
        using(var z=new ZipArchive(new MemoryStream(pack.Pack),ZipArchiveMode.Read))
        using(var sr=new StreamReader(z.GetEntry(Index).Open())){
            var index=Decode(Utf.GetBytes(sr.ReadToEnd()));
            if(S(index,"versionId")==PublicIndex)return;
            var files=((object[])index["files"]).Cast<Map>().ToArray();
            var urls=files.Select(f=>(string)((object[])f["downloads"])[0]).ToArray();
            var ids=urls.ToDictionary(s=>s.Split('/')[4],s=>s.Split('/')[6],StringComparer.Ordinal);
            var projects=Metadata("projects",ids.Keys,ct);
            var versions=Metadata("versions",ids.Values,ct);
            foreach(var f in files){
                string url=(string)((object[])f["downloads"])[0], id=url.Split('/')[4];
                Map project,v;string reason="Modrinth 无对应的 26.4.1 Fabric 客户端正式发行，已停止安装。";
                Need(projects.TryGetValue(id,out project)&&S(project,"project_type")=="mod"&&S(project,"status")=="approved"
                     &&Match(S(project,"client_side"),"required|optional"),reason);
                if(S((Map)f["env"],"server")=="required")Need(Match(S(project,"server_side"),"required|optional"),reason);
                Need(versions.TryGetValue(ids[id],out v)&&S(v,"project_id")==id&&S(v,"version_type")=="release"
                     &&S(v,"status")=="listed"&&((object[])v["loaders"]).Contains("fabric")&&((object[])v["game_versions"]).Contains(Pin),reason);
                var hashes=(Map)f["hashes"];
                Need(((object[])v["files"]).Cast<Map>().Any(x=>S(x,"url")==url&&
                    S(x,"filename")==((string)f["path"]).Substring(5)&&(int)x["size"]==(int)f["fileSize"]&&
                    S((Map)x["hashes"],"sha1")==S(hashes,"sha1")&&S((Map)x["hashes"],"sha512")==S(hashes,"sha512")),reason);
                foreach(Map d in (object[])v["dependencies"]){
                    string dep=S(d,"project_id"),ver=S(d,"version_id");
                    bool present=dep!=null&&ids.ContainsKey(dep)&&(ver==null||ids[dep]==ver);
                    if(S(d,"dependency_type")=="required")Need(present,"Modrinth 声明的依赖有缺项或版本冲突。");
                    if(S(d,"dependency_type")=="incompatible")Need(!present,"Modrinth 声明的模组版本不兼容。");
                }
            }
        }
    }
    public static ServerPack Load(string source,CancellationToken ct){
        try{string temp;return Parse(source,ct,out temp);}
        catch(InvalidDataException){throw;}
        catch(Exception){ct.ThrowIfCancellationRequested();throw new InvalidDataException("未能核实服主清单。请检查网络、来源及格式，原实例保持不变。");}
    }
    internal static string ConvertPack(string path){string text;Parse(path,CancellationToken.None,out text);return text;}
}
}

