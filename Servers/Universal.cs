using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Starpost {
public static partial class ServerManifest {
    internal static bool FileOk(string name){
        return Match(name,@"[A-Za-z0-9_][A-Za-z0-9_.+ -]{0,119}\.jar")&&!name.Contains("..")&&
            !Regex.IsMatch(name,@"^(?:con|prn|aux|nul|com[0-9]|lpt[0-9]) *(?:\.|$)",RegexOptions.IgnoreCase);
    }
    static string Label(Map row,string key,int length){
        string s=S(row,key);
        Need(!String.IsNullOrWhiteSpace(s)&&s.Length<=length&&s==s.Trim()&&
            !Regex.IsMatch(s,@"[\p{C}]"),"清单名称、版本或分类无效。");
        return s;
    }
    static string[] Depends(Map row,string key,string id){
        var a=(object[])row[key];
        Need(a.Length<64&&a.All(x=>Match(x as string,"[a-z][a-z0-9_-]{1,63}")&&(string)x!=id)&&
            a.Distinct().Count()==a.Length,"存在无效、重复或自引用的依赖关系。");
        return a.Cast<string>().OrderBy(s=>s,StringComparer.Ordinal).ToArray();
    }
    static ServerPack Universal(Map obj,byte[] raw,string source,IEnumerable<string> selected){
        Keys(obj,"schema","name","release","minecraft","fabric","mods","ownerOrigin");
        string name=Label(obj,"name",56),mc=S(obj,"minecraft"),release=S(obj,"release"),origin=S(obj,"ownerOrigin");
        Need(Match(mc,@"26\.(?:4(?:\.1)?|3|2|1(?:\.[12])?)")&&S(obj,"fabric")==Loader&&
            Match(release,"[A-Za-z0-9_.-]{1,40}"),"不支持该游戏版本、加载器或发布号。请向服主核对。");
        string owner=obj.ContainsKey("ownerOrigin")?ValidateOwner(origin,release,source,"station.json"):null;
        var rows=(object[])obj["mods"];
        Need(rows.Length>0&&rows.Length<=128,"每份服主清单只能包含 1 至 128 项。");
        var projects=new HashSet<string>();var files=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list=new List<PackItem>();
        foreach(Map m in rows){
            Keys(m,"id","name","version","category","file","url","size","sha1","sha256","sha512","side","requires","conflicts","redistributable","provides","breaks","providedProjects");
            var x=new PackItem{Project=S(m,"id"),Name=Label(m,"name",56),Category=Label(m,"category",32),Version=Label(m,"version",100),
                Side=S(m,"side"),File=S(m,"file"),Url=S(m,"url"),Size=(int)m["size"],Sha1=S(m,"sha1"),Sha256=S(m,"sha256"),Sha512=S(m,"sha512")};
            Need(Match(x.Project,"[a-z][a-z0-9_-]{1,63}")&&FileOk(x.File)&&files.Add(x.File)&&
                Match(x.Side,"both|required|optional|recommended|dependency"),"模组编号、位置、端别或文件名无效。");
            Need(x.Size>0&&x.Size<=134217728&&Match(x.Sha1,"[a-f0-9]{40}")&&Match(x.Sha256,"[a-f0-9]{64}")&&
                Match(x.Sha512,"[a-f0-9]{128}")&&new[]{x.Sha1,x.Sha256,x.Sha512}.All(s=>s.Trim('0').Length>0),"模组长度或三项摘要无效。");
            string leaf=Uri.EscapeDataString(x.File);
            if(m.ContainsKey("redistributable")){
                Need(true.Equals(m["redistributable"])&&owner!=null&&x.Url==owner+"mods/"+leaf,"服主直供需要同源公开地址和分发许可。");
                CheckOwnerPath(x.File);CheckOwnerPath(x.Name);x.Origin="owner";
            }else{
                Need(x.Url!=null&&x.Url.Length<=768&&(x.Url.EndsWith("/"+leaf,StringComparison.Ordinal)||
                    (!x.File.Contains(" ")&&x.Url.EndsWith("/"+x.File,StringComparison.Ordinal))),"下载文件名与来源不符。");
                string head=x.Url.Substring(0,x.Url.LastIndexOf('/')+1);
                if(Match(head,@"https://cdn\.modrinth\.com/data/[A-Za-z0-9]{8}/versions/[A-Za-z0-9]{8}/")){
                    x.Origin="modrinth";Need(projects.Add(x.ProjectKey),"同一项目被多次列入清单。");
                }else{
                    Need(Match(head,@"https://github\.com/[a-zA-Z0-9][a-zA-Z0-9-]{0,38}/[a-zA-Z0-9_][a-zA-Z0-9_.-]{0,99}/releases/download/[a-zA-Z0-9][a-zA-Z0-9_.+-]{0,119}/")&&!head.Contains(".."),"只接受 Modrinth、GitHub 公开发行或已声明的服主直供。");
                    x.Origin="github";
                }
            }
            x.Requires=Depends(m,"requires",x.Project);x.Conflicts=Depends(m,"conflicts",x.Project);
            if(m.ContainsKey("provides"))x.Provides=Depends(m,"provides",x.Project);
            if(m.ContainsKey("providedProjects")){
                x.ProvidedProjects=(Map)m["providedProjects"];
                foreach(var alias in x.ProvidedProjects){
                    Need(Match(alias.Key,"[A-Za-z0-9]{8}")&&projects.Add(alias.Key)&&x.Provides.Contains(alias.Value as string),
                         "项目提供者重复或缺少对应 Fabric 别名。");
                }
            }
            if(m.ContainsKey("breaks")){
                x.Breaks=(Map)m["breaks"];
                foreach(var rule in x.Breaks){
                    var ranges=rule.Value as object[];
                    Need(x.Conflicts.Contains(rule.Key)&&ranges!=null&&ranges.Length>0&&ranges.Length<=8&&
                        ranges.All(q=>Match(q as string,@"[a-zA-Z0-9_.*~^<>=+ -]{1,100}")),"版本冲突声明不完整。");
                }
            }
            x.Required=x.Side=="both"||x.Side=="required";x.Recommended=x.Required||x.Side=="recommended";
            list.Add(x);
        }
        Need((owner!=null)==list.Any(x=>x.Origin=="owner")&&list.Select(x=>x.Project).Distinct().Count()==list.Count,
            "来源声明不符或 Fabric ID 重复。");
        var items=list.ToArray();
        var aliases=new Dictionary<string,string>();
        foreach(var x in items)foreach(string key in x.Provides.Concat(new[]{x.Project})){
            Need(!aliases.ContainsKey(key),"重复提供 "+key+"，请服主保留一个来源。");aliases.Add(key,x.Project);
        }
        foreach(var x in items)x.Requires=x.Requires.Select(k=>aliases.ContainsKey(k)?aliases[k]:k).Distinct().ToArray();
        Choose(items,selected);
        var pack=new ServerPack{Name=name,Schema=4,Release=release,Location=source,OwnerOrigin=origin,
            Catalog=raw,Items=items,Minecraft=mc,Loader=Loader};
        return Seal(pack,owner,raw);
    }
    static ServerPack Seal(ServerPack pack,string owner,byte[] previous){
        var chosen=pack.Items.Where(x=>x.Selected).OrderBy(x=>x.Project,StringComparer.Ordinal).ToArray();
        Need(chosen.Length>0&&chosen.Length<=128&&chosen.Sum(x=>(long)x.Size)<=1073741824&&
            chosen.Select(x=>x.File).Distinct(StringComparer.OrdinalIgnoreCase).Count()==chosen.Length,
            "同名模组或超出 128 项、1 GiB 的限制。请减少自选项目。");
        string binding;
        using(var h=SHA256.Create())binding=BitConverter.ToString(h.ComputeHash(previous)).Replace("-","");
        var files=chosen.Select(x=>new{provides=x.Provides,conflicts=x.Conflicts,breaks=x.Breaks,path="mods/"+x.File,downloads=new[]{x.Url},fileSize=x.Size,
            hashes=new{sha1=x.Sha1,sha512=x.Sha512,sha256=x.Sha256},
            fabricId=pack.Schema==4&&!x.Personal?x.Project:null,personal=x.Personal,
            env=new{client="required",server=x.Side=="both"?"required":"unsupported"}}).ToArray();
        var index=new{formatVersion=1,game="minecraft",name=pack.Name,versionId=binding,files=files,
                      dependencies=new Map{{"minecraft",pack.Minecraft},{"fabric-loader",pack.Loader}}};
        byte[] content=Utf.GetBytes(Json().Serialize(index));
        using(var mem=new MemoryStream()){
            using(var z=new ZipArchive(mem,ZipArchiveMode.Create,true)){
                var e=z.CreateEntry(Index,CompressionLevel.NoCompression);
                e.LastWriteTime=new DateTimeOffset(2026,1,1,0,0,0,TimeSpan.Zero);
                using(var w=e.Open())w.Write(content,0,content.Length);
            }
            pack.Pack=mem.ToArray();Need(pack.Pack.Length<=Max,"清单过大。");
        }
        pack.Count=chosen.Length;pack.Digest=Fingerprint(pack);
        pack.Summary=pack.Minecraft+" · Fabric "+pack.Loader+" · "+pack.Count+" 项";
        pack.Details=chosen.Select(x=>x.File+" · "+x.Credit).ToArray();
        lock(Verified)Verified[pack.Digest]=owner;
        return pack;
    }
    internal static ServerPack WithPersonal(ServerPack original,PersonalPlan personal){
        if(personal==null||personal.Files.Count==0)return original;
        Need(Trusted(original)&&original.Loader==Loader,"只有已核对的 Fabric 清单可添加自选。");
        var add=personal.Merge(original);
        var next=new ServerPack{SourceStamp=original.SourceStamp,Name=original.Name,Schema=original.Schema,Release=original.Release,Location=original.Location,
            OwnerOrigin=original.OwnerOrigin,Catalog=original.Catalog,Items=original.Items.Concat(add).ToArray(),
            Minecraft=original.Minecraft,Loader=original.Loader,Notice=personal.Describe()};
        return Seal(next,OwnerDirectory(original),original.Pack);
    }
    internal static void Export(ServerPack pack,string path){
        Need(Trusted(pack)&&pack.Loader==Loader&&path.EndsWith(".mrpack",StringComparison.OrdinalIgnoreCase)&&
            Regex.IsMatch(path,@"\A[A-Za-z]:\\")&&path.IndexOf(':',2)<0,"请用本机的新文件名。");
        var files=pack.Items.Where(x=>x.Selected).Select(x=>new{
            path="mods/"+x.File,downloads=new[]{x.Url},fileSize=x.Size,hashes=new{sha1=x.Sha1,sha512=x.Sha512},
            env=new{client="required",server=x.Side=="both"?"required":"unsupported"}}).ToArray();
        Need(files.Length==pack.Count,"清单有变。");
        var data=Utf.GetBytes(Json().Serialize(new{formatVersion=1,game="minecraft",name="Starpost "+pack.Minecraft,
            versionId=pack.Digest.Substring(0,16),dependencies=new Map{{"minecraft",pack.Minecraft},{"fabric-loader",pack.Loader}},files=files}));
        using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
        using(var z=new ZipArchive(output,ZipArchiveMode.Create))
        using(var w=z.CreateEntry(Index).Open())w.Write(data,0,data.Length);
    }
    internal static string ReadFabricId(string file,bool both){
        using(var z=ZipFile.OpenRead(file)){
            var entry=z.GetEntry("fabric.mod.json");
            Need(entry!=null&&entry.Length<=Max&&z.Entries.Count(e=>e.FullName=="fabric.mod.json")==1,
                "下载的文件没有唯一 Fabric 入口，请核对发布版本。");
            Map m;
            using(var body=entry.Open())m=Decode(Read(body,Max,CancellationToken.None));
            var env=S(m,"environment")??"*";var id=S(m,"id");
            Need(Match(id,"[a-z][a-z0-9_-]{1,63}")&&(env=="*"||(!both&&env=="client")),
                "Fabric 文件身份或运行端别不符。");
            return id;
        }
    }
}
}
