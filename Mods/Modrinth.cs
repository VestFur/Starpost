using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Starpost {
// Only project identifiers and the user's explicit query go to the public API.
sealed class PersonalChoice {
    public string id {get;set;}
    public string version {get;set;}
    public string name {get;set;}
    public string game {get;set;}
    public string loader {get;set;}
    public bool active {get;set;}
    public Dictionary<string,string> pins {get;set;}
    public PersonalChoice Copy(){return (PersonalChoice)MemberwiseClone();}
}
sealed class Discovery {
    internal string Id,Version,Name,Number,Mode,Author,Reason;
}
sealed class PersonalPlan {
    internal readonly Dictionary<string,PackItem> Files=new Dictionary<string,PackItem>();
    internal readonly Dictionary<string,string> Borrowed=new Dictionary<string,string>();
    internal readonly HashSet<string> Notes=new HashSet<string>();
    internal readonly List<Tuple<string,string,string>> Incompatible=new List<Tuple<string,string,string>>();
    internal PackItem[] Merge(ServerPack p){
        var active=p.Items.Where(x=>x.Selected&&x.ProjectKey!=null).ToDictionary(x=>x.ProjectKey);
        foreach(var x in p.Items.Where(x=>x.Selected))foreach(var proxy in x.ProvidedProjects)
            active.Add(proxy.Key,x);
        foreach(var pair in Borrowed){
            PackItem item;
            if(!active.TryGetValue(pair.Key,out item)||item.ReleaseKey!=pair.Value){
                var missing=p.Items.FirstOrDefault(x=>x.ProjectKey==pair.Key||x.ProvidedProjects.ContainsKey(pair.Key));
                throw new InvalidDataException("自选需要服主提供的「"+(missing==null?pair.Key:missing.Name)+"」。请先单独启用该项，或停用对应自选。");
            }
        }
        foreach(var pair in Files){
            if(active.ContainsKey(pair.Key))throw new InvalidDataException(pair.Value.Name+" 已在服主清单中，不重复安装。");
            active.Add(pair.Key,pair.Value);
        }
        foreach(var ban in Incompatible){
            PackItem other;
            if(active.TryGetValue(ban.Item2,out other)&&(ban.Item3==null||ban.Item3==other.ReleaseKey))
                throw new InvalidDataException(ban.Item1+" 与 "+other.Name+" 不兼容。请取消其中一个。");
        }
        return Files.Values.OrderBy(x=>x.Project).ToArray();
    }
    internal string Describe(){return String.Join("\n",Notes.Take(16));}
}
sealed class Modrinth {
    readonly CancellationToken ct;
    readonly ServerPack basis;
    readonly PersonalPlan plan=new PersonalPlan();
    readonly Dictionary<string,Map> versions=new Dictionary<string,Map>();
    readonly Dictionary<string,Map> projects=new Dictionary<string,Map>();
    readonly Dictionary<string,string> resolved=new Dictionary<string,string>();
    readonly HashSet<string> roots=new HashSet<string>();
    readonly Dictionary<string,HashSet<string>> links=new Dictionary<string,HashSet<string>>();
    readonly HashSet<string> chain=new HashSet<string>();
    internal Modrinth(ServerPack p,CancellationToken token){basis=p;ct=token;}
    static void Need(bool ok,string msg){if(!ok)throw new InvalidDataException(msg);}
    static bool Id(string value){return Regex.IsMatch(value??"",@"\A[a-zA-Z0-9]{8}\z");}
    static string S(Map obj,string key){object v;return obj.TryGetValue(key,out v)?v as string:null;}
    static string Text(string s,int n){
        s=Regex.Replace(s??"",@"[\p{C}]"," ").Trim();return s.Length>n?s.Substring(0,n):s;
    }
    static string Enc(string s){return Uri.EscapeDataString(s);}
    static string Encode(object obj){return Enc(new JavaScriptSerializer().Serialize(obj));}
    object Get(string endpoint){
        ct.ThrowIfCancellationRequested();
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var req=(HttpWebRequest)WebRequest.Create("https://api.modrinth.com/v2/"+endpoint);
        req.UserAgent="Starpost/3.5.1 (Windows; player mod manager)";
        req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;req.CookieContainer=null;
        req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        req.Timeout=req.ReadWriteTimeout=12000;
        try{
            const int max=8*1024*1024;
            using(ct.Register(req.Abort))using(var response=(HttpWebResponse)req.GetResponse())
            using(var s=response.GetResponseStream())using(var b=new MemoryStream()){
                Need(response.StatusCode==HttpStatusCode.OK&&response.ContentLength<=max,"Modrinth 返回不完整。");
                var buffer=new byte[8192];int n;
                while((n=s.Read(buffer,0,buffer.Length))>0){
                    ct.ThrowIfCancellationRequested();Need(b.Length+n<=max,"Modrinth 返回过大。");b.Write(buffer,0,n);
                }
                var t=new UTF8Encoding(false,true).GetString(b.ToArray());
                Need(!t.Contains("\"__type\""),"不支持的元数据。");
                return new JavaScriptSerializer{MaxJsonLength=max,RecursionLimit=36}.DeserializeObject(t);
            }
        }catch(InvalidDataException){throw;}
        catch{ct.ThrowIfCancellationRequested();throw new InvalidDataException("暂时无法核实 Modrinth 资料。请稍后再试，原组合保留。");}
    }
    internal static string Mode(string env){
        switch(env){
            case "client_only":return "仅客户端";
            case "client_only_server_optional":return "客户端 · 可配服务端";
            case "client_or_server":return "单侧可装";
            case "client_or_server_prefers_both":return "单侧可装 · 推荐双端";
            case "client_and_server":return "双端必需";
            case "server_only_client_optional":return "需服端 · 客户端可选";
            case "server_only":case "dedicated_server_only":return "仅服务端";
            case "singleplayer_only":return "仅单人";
            default:return "端别未知";
        }
    }
    bool Client(string env){return (basis.LocalLibrary&&(env=="singleplayer_only"||env=="client_and_server"))||env=="client_only"||env=="client_only_server_optional"||
        env=="client_or_server"||env=="client_or_server_prefers_both";}
    bool Fits(Map v,string pid,bool stable,bool sameFamily=false){
        return S(v,"project_id")==pid&&Id(S(v,"id"))&&S(v,"status")=="listed"&&
            (S(v,"version_type")=="release"||(!stable&&S(v,"version_type")=="beta"))&&
            GameFits((object[])v["game_versions"],sameFamily)&&((object[])v["loaders"]).Contains(basis.LocalPlatform);
    }
    bool GameFits(object[] versions,bool sameFamily){
        if(versions==null)return false;
        if(versions.Contains(basis.Minecraft))return true;
        if(!sameFamily)return false;
        return versions.Any(x=>x is string&&(basis.Minecraft.StartsWith((string)x+".",StringComparison.Ordinal)||((string)x).StartsWith(basis.Minecraft+".",StringComparison.Ordinal)));
    }
    static Map Primary(Map v,PackItem approved=null){
        var files=((object[])v["files"]).Cast<Map>().ToArray();
        var f=files.Where(x=>x.ContainsKey("primary")&&true.Equals(x["primary"])).ToArray();
        if(f.Length==0&&approved!=null&&!approved.Personal)
            f=files.Where(x=>S(x,"url")==approved.Url&&S(x,"filename")==approved.File).ToArray();
        Need(f.Length==1,"没有唯一主文件。");var item=f[0];var name=S(item,"filename");
        Need(ServerManifest.FileOk(name)&&!Regex.IsMatch(name,@"(?i)(?:^|[_.+ -])(sources?|src|javadoc|dev|deobf|installer)(?:[_.+ -]|$)"),
            "主文件不是可用的发行 JAR。");
        var prefix="https://cdn.modrinth.com/data/"+S(v,"project_id")+"/versions/"+S(v,"id")+"/";
        var h=(Map)item["hashes"];string url=S(item,"url");
        Need((url==prefix+Enc(name)||(!name.Contains(" ")&&url==prefix+name))&&
            item["size"] is int&&(int)item["size"]>0&&(int)item["size"]<=134217728&&
            Regex.IsMatch(S(h,"sha512")??"",@"\A[a-f0-9]{128}\z")&&Regex.IsMatch(S(h,"sha1")??"",@"\A[a-f0-9]{40}\z"),
            "主文件的来源、长度或摘要无效。");
        return item;
    }
    Map Latest(string id){
        Need(Id(id),"Modrinth 项目编号无效。");
        var data=(object[])Get("project/"+id+"/version?loaders="+Encode(new[]{basis.LocalPlatform})+"&game_versions="+Encode(new[]{basis.Minecraft}));
        var matches=data.Cast<Map>().Where(v=>Fits(v,id,true)).OrderByDescending(v=>S(v,"date_published"),StringComparer.Ordinal).ToArray();
        return matches.FirstOrDefault(v=>Client(S(v,"environment")))??matches.FirstOrDefault();
    }
    internal Discovery[] Search(string query,int offset){
        Need(!String.IsNullOrWhiteSpace(query)&&query.Length<=80,"请输入模组名称。");
        var filter=new[]{new[]{"project_type:mod"},new[]{"categories:"+basis.LocalPlatform},new[]{"versions:"+basis.Minecraft}};
        const int page=6;
        var data=(Map)Get("search?limit="+page+"&offset="+offset+"&query="+Enc(query.Trim())+"&facets="+Encode(filter));
        var hits=((object[])data["hits"]).Cast<Map>().Take(page).ToArray();
        var result=new List<Discovery>();
        foreach(var hit in hits){
            var d=new Discovery{Id=S(hit,"project_id"),Name=Text(S(hit,"title"),64),Author=Text(S(hit,"author"),42)};
            if(!Id(d.Id)||S(hit,"project_type")!="mod")continue;
            try{
                var v=Latest(d.Id);
                Need(v!=null,"没有匹配的正式版");
                d.Number=Text(S(v,"version_number"),55);d.Mode=Mode(S(v,"environment"));d.Version=S(v,"id");
                var duplicate=basis.Items.FirstOrDefault(x=>x.ProjectKey==d.Id||x.ProvidedProjects.ContainsKey(d.Id));
                Need(duplicate==null,duplicate!=null&&duplicate.Required?"已由服主锁定":"请在服主清单中勾选");
                Need(Client(S(v,"environment")),"不适用于当前客户端");Primary(v);
            }catch(InvalidDataException e){d.Reason=e.Message;}
            result.Add(d);
        }
        return result.ToArray();
    }
    void Batch(string kind,IEnumerable<string> ids,Dictionary<string,Map> cache){
        string[] keys=ids.Distinct().Where(x=>!cache.ContainsKey(x)).ToArray();
        if(keys.Length==0)return;
        Need(keys.Length<=64&&keys.All(Id),"项目或发行号无效。");
        foreach(Map row in (object[])Get(kind+"?ids="+Encode(keys))){
            var k=S(row,"id");Need(keys.Contains(k)&&!cache.ContainsKey(k),"发行记录与请求不符。");cache.Add(k,row);
        }
        Need(keys.All(cache.ContainsKey),"有项目已下架或缺失，未替换本地组合。");
    }
    void Load(PackItem[] mods){
        Batch("versions",mods.Select(x=>x.ReleaseKey),versions);
        Batch("projects",mods.Select(x=>x.ProjectKey),projects);
        foreach(var item in mods){
            var p=projects[item.ProjectKey];var v=versions[item.ReleaseKey];
            Need(S(p,"status")=="approved"&&S(p,"project_type")=="mod"&&Fits(v,item.ProjectKey,basis.Schema!=4||item.Personal,basis.Schema==4&&!item.Personal),
                item.Name+" 的发行来源或版本与本服不匹配。");
            string env=S(v,"environment");
            Need(Client(env)||(!item.Personal&&(env=="client_and_server"||env=="server_only_client_optional"||env=="server_only"||env=="dedicated_server_only")),
                item.Name+" 的端别为「"+Mode(env)+"」，请服主核实。");
            Need(item.Side!="both"||env!="client_only",item.Name+" 只能装在客户端。");
            var file=Primary(v,item);var hashes=(Map)file["hashes"];
            Need(S(file,"filename")==item.File&&S(file,"url")==item.Url&&(int)file["size"]==item.Size&&
                S(hashes,"sha512")==item.Sha512&&S(hashes,"sha1")==item.Sha1,item.Name+" 与发布端主文件不同。");
        }
    }
    void CheckEdges(PackItem[] mods){
        var byId=mods.ToDictionary(x=>x.ProjectKey);
        var supplied=basis.Items.Where(x=>x.Selected).SelectMany(x=>x.ProvidedProjects.Keys).ToArray();
        foreach(var item in mods){
            foreach(Map dep in (object[])versions[item.ReleaseKey]["dependencies"]){
                string relation=S(dep,"dependency_type"),id=S(dep,"project_id"),ver=S(dep,"version_id");
                if(relation=="optional"||relation=="embedded")continue;
                bool present=id!=null&&byId.ContainsKey(id)&&(ver==null||byId[id].ReleaseKey==ver);
                if(id!=null&&supplied.Contains(id)){
                    Need(ver==null,"嵌入库不能代替指定发行号的依赖。");
                    present=true;
                }
                if(id==null&&ver!=null)present=mods.Any(m=>m.ReleaseKey==ver);
                Need(relation=="required"||relation=="incompatible","存在未识别的依赖类型。");
                Need(relation=="required"?present:!present,item.Name+" 与前置或冲突项 "+(id??ver??"未知")+" 不相容。");
                Need(relation!="incompatible"||id!=null||ver!=null,"无法识别冲突项。");
            }
        }
    }
    internal static void Verify(ServerPack p,CancellationToken ct){
        var current=p.Items.Where(x=>x.Selected&&x.ProjectKey!=null).ToArray();
        if(current.Length==0)return;
        var provider=new Modrinth(p,ct);
        provider.Load(current);provider.CheckEdges(current);
    }
    string Visit(string id,string wanted,Dictionary<string,string> pins){
        ct.ThrowIfCancellationRequested();
        Need(wanted==null||Id(wanted),"前置版本无效。");
        Map v=null;
        if(id==null&&wanted!=null){
            Batch("versions",new[]{wanted},versions);v=versions[wanted];id=S(v,"project_id");
        }
        Need(Id(id),"有前置未提供可核对的项目号。");
        Need(chain.Count<14&&chain.Add(id),"依赖过深或存在循环，已停止加入。");
        var managed=basis.Items.FirstOrDefault(row=>row.ProjectKey==id||row.ProvidedProjects.ContainsKey(id));
        if(managed!=null){
            Need(!roots.Contains(id),managed.Name+" 已在服主清单中。请从自选停用该项，改用服主版本。");
            Need(wanted==null||(managed.ProjectKey==id&&wanted==managed.ReleaseKey),"前置与服主要求的 "+managed.Name+" 版本冲突。");
            plan.Borrowed[id]=managed.ReleaseKey;
            plan.Notes.Add("复用服主清单 · "+managed.Name);chain.Remove(id);return id;
        }
        string pin;
        if(pins.TryGetValue(id,out pin)){
            Need(Id(pin)&&(wanted==null||wanted==pin),"已有前置版本与新要求冲突。");wanted=pin;
        }
        if(resolved.TryGetValue(id,out pin)){
            Need(wanted==null||pin==wanted,"两个自选项目要求不同版本的同一前置。");
            chain.Remove(id);return id;
        }
        Need(resolved.Count<32,"自选含前置最多 32 件。");
        if(wanted==null)v=Latest(id);
        else if(v==null){Batch("versions",new[]{wanted},versions);v=versions[wanted];}
        Need(v!=null&&Fits(v,id,true),"没有匹配当前版本的正式版前置 "+id+"。");
        var mode=S(v,"environment");Need(Client(mode),"项目 "+id+" 的端别为「"+Mode(mode)+"」，不能独立选装。");
        Batch("projects",new[]{id},projects);
        var p=projects[id];
        Need(S(p,"project_type")=="mod"&&S(p,"status")=="approved","项目尚未公开通过审核。");
        var file=Primary(v);var hashes=(Map)file["hashes"];
        var x=new PackItem{Personal=true,Required=true,Recommended=false,Selected=true,Project="personal:"+id,Version=S(v,"id"),
            Name=Text(S(p,"title"),56),Url=S(file,"url"),File=S(file,"filename"),Size=(int)file["size"],
            Sha1=S(hashes,"sha1"),Sha512=S(hashes,"sha512"),Side=roots.Contains(id)?"personal":"library",
            Category="我的自选",Requires=new string[0],Conflicts=new string[0],Environment=Mode(mode)+" · "+Text(S(v,"version_number"),60)};
        versions[x.Version]=v;resolved[id]=x.Version;links[id]=new HashSet<string>();plan.Files.Add(id,x);
        foreach(Map edge in (object[])v["dependencies"]){
            var type=S(edge,"dependency_type");var dep=S(edge,"project_id");var rev=S(edge,"version_id");
            string label=x.Name+" → "+(dep??rev??"未指明项目");
            if(type=="required"){links[id].Add(Visit(dep,rev,pins));plan.Notes.Add("必需前置 · "+label);}
            else if(type=="optional")plan.Notes.Add("可选前置 · "+label+"（不自动安装）");
            else if(type=="embedded")plan.Notes.Add("已内嵌 · "+label);
            else if(type=="incompatible"){
                if(dep==null&&Id(rev)){Batch("versions",new[]{rev},versions);dep=S(versions[rev],"project_id");}
                Need(Id(dep),"发布端未提供可核对的冲突项目。");
                plan.Incompatible.Add(Tuple.Create(x.Name,dep,rev));plan.Notes.Add("互斥 · "+label);
            }else Need(false,"前置类型未知，未自动安装。");
        }
        chain.Remove(id);return id;
    }
    void Pins(string key,Dictionary<string,string> result){
        if(!resolved.ContainsKey(key)||result.ContainsKey(key))return;
        result[key]=resolved[key];
        foreach(string child in links[key])Pins(child,result);
    }
    internal PersonalPlan Resolve(PersonalChoice[] selected){
        var choices=selected.Where(x=>x.active).ToArray();
        if(choices.Length==0)return null;
        var pins=new Dictionary<string,string>();
        foreach(var c in choices){
            Need(c.game==basis.Minecraft&&c.loader==basis.Loader,"游戏版本已变，请在「我的自选」停用旧版项目，再重新查找。");
            Need(Id(c.id)&&Id(c.version)&&roots.Add(c.id),"自选项目重复或无效。");
            pins[c.id]=c.version;
        }
        foreach(var c in choices)if(c.pins!=null)foreach(var dep in c.pins){
            string prev;Need(!pins.TryGetValue(dep.Key,out prev)||dep.Value==prev,"自选项目依赖版本冲突。");pins[dep.Key]=dep.Value;
        }
        foreach(var c in choices)Visit(c.id,c.version,pins);
        foreach(var c in choices){c.pins=new Dictionary<string,string>();Pins(c.id,c.pins);}
        return plan;
    }
}
}
