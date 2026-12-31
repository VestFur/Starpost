using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Starpost {
internal sealed class ImportDescription {
    internal string Name,Minecraft,Loader,ExternalLoader,Summary;
    internal Importer.Plan Source;
}
internal static partial class Importer {
    const long MiB=1048576, MaxFile=1024*MiB, MaxTotal=32*1024*MiB;
    const string Index="modrinth.index.json";
    const string Unsupported="这是清单式整合包，当前无法获取其中的安装项。请先用兼容启动器准备完整实例，再选择包含 mods 的游戏目录。";
    internal sealed class Item {
        internal string Path,Local,Entry,Url,Sha512,Sha1;
        internal int Layer;
        internal long Size;
    }
    internal sealed class Plan {
        internal string Root,Kind,Label,Game,Loader,Summary,Name,MetadataPath,MetadataHash;
        internal bool Saves,WithOptions,VersionUnclear;
        internal int Skipped,Scanned;
        internal long Total;
        internal readonly Dictionary<string,Item> Files=new Dictionary<string,Item>(StringComparer.OrdinalIgnoreCase);
    }
    static void Need(bool ok,string reason="导入内容不完整或格式有误。"){if(!ok)throw new InvalidDataException(reason);}
    static readonly Regex Reserved=new Regex(@"\A(?:con|prn|aux|nul|clock\$|conin\$|conout\$|com[0-9¹²³]|lpt[0-9¹²³]) *(?:\.|\z)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex Private=new Regex(@"account|auth|cookie|token|session|secret|credential|password|private|login|launcher|profile|device.id|api.?key|usercache|discord|chat|history|whitelist|servers\.dat|\.git|\.fastback|whisper|address|persona|webhook|keystore|身份证|账户|账号|密码|令牌|私钥|聊天",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex SecretKey=new Regex(@"(?i)(?:access|refresh|session|id|api|user|app|bot|bearer|client)?[._-]?(?:auth(?:entication|orization)?|token|cookie|credentials?|secrets?|password|passwd|passphrase|keyStore|api[_-]?key|private[_-]?key|webhook|userName|email|server[_-]?(?:ip|address)|账号|密码|密钥|令牌)\s*[""']?\s*[:=]|-----BEGIN [^-]*PRIVATE KEY-----|https?://[^\s/]+:[^/\s]+@|/api/webhooks/|\x00",RegexOptions.CultureInvariant);
    static bool ConfigText(byte[] b){
        try{return !SecretKey.IsMatch(new UTF8Encoding(false,true).GetString(b));}
        catch(DecoderFallbackException){return false;}
    }
    static bool ConfigFile(string path){return path.StartsWith("config/",StringComparison.Ordinal);}
    static void CheckName(string rel){
        Need(rel!=null&&rel.Length>0&&rel.Length<=215&&rel.IsNormalized()&&!Regex.IsMatch(rel,@"[\\:\p{C}<>""|?*]"),"文件路径不安全或过长。");
        var pieces=rel.Split('/');
        Need(pieces.Length<=24&&pieces.All(v=>v.Length>0&&v.Length<=155&&v.Trim()==v&&!v.EndsWith(".")&&!Reserved.IsMatch(v)),"含不允许的文件名或空路径。");
    }
    static string Disk(string path){
        Need(!String.IsNullOrEmpty(path)&&Regex.IsMatch(path,@"\A[A-Za-z]:\\")&&path.IndexOf(':',2)<0&&!path.Contains('/'),"请选择本地文件或实例目录。");
        string p=Path.GetFullPath(path).TrimEnd('\\');
        Need(p.Length>3&&new DriveInfo(p.Substring(0,3)).DriveType==DriveType.Fixed,"请选择本机内部磁盘。");
        for(string current=p;current!=null;current=Path.GetDirectoryName(current))
            Need((File.GetAttributes(current)&FileAttributes.ReparsePoint)==0,"不能导入快捷方式或链接目录。");
        return p;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GetFileInformationByHandle(Microsoft.Win32.SafeHandles.SafeFileHandle handle,[Out]uint[] facts);
    static FileStream Open(string path){
        var f=new FileStream(Disk(path),FileMode.Open,FileAccess.Read,FileShare.Read);
        try{
            uint[] meta=new uint[13];
            Need(GetFileInformationByHandle(f.SafeFileHandle,meta)&&meta[10]==1,"不导入链接文件。");
            return f;
        }catch{f.Dispose();throw;}
    }
    static bool Keep(string rel,bool saves){
        var p=rel.Split('/');
        if(p.Length<2)return false;
        var ext=Path.GetExtension(rel).ToLowerInvariant();
        switch(p[0]){
            case "mods":return p.Length==2&&ext==".jar";
            case "resourcepacks":case "shaderpacks":return p.Length==2&&ext==".zip";
            case "config":
                return !Private.IsMatch(rel)&&!p.Skip(1).Any(k=>k.StartsWith("."))
                    &&new[]{".json",".json5",".toml",".properties",".yml",".yaml",".cfg",".ini",".conf",".jsonc",".hjson"}.Contains(ext);
            case "saves":
                if(!saves||p.Length<3||p.Skip(1).Any(v=>v.StartsWith(".")))return false;
                if(p.Length==3)return p[2]=="level.dat"||p[2]=="level.dat_old"||p[2]=="icon.png";
                return new[]{"data","dimensions","region","entities","poi","DIM-1","DIM1","playerdata","stats","advancements","datapacks","generated"}.Contains(p[2])
                    &&new[]{".dat",".dat_old",".mca",".mcc",".json",".nbt",".zip",".mcmeta",".mcfunction",".png",".bin",".snbt"}.Contains(ext);
        }
        return false;
    }
    static void Add(Plan p,Item x){
        CheckName(x.Path);
        Need(x.Size>=0&&x.Size<=MaxFile&&p.Files.Count<60000,"单文件超过 1 GiB 或文件过多。");
        Item previous;
        if(p.Files.TryGetValue(x.Path,out previous)){
            Need(x.Path==previous.Path&&previous.Layer<x.Layer,"有重名或大小写冲突的文件。");
            p.Total-=previous.Size;
        }
        p.Total+=x.Size;Need(p.Total<=MaxTotal,"导入总量超过 32 GiB。");
        p.Files[x.Path]=x;
    }
    static string Hex(byte[] b){return BitConverter.ToString(b).Replace("-","").ToLowerInvariant();}
    static string Transfer(Stream s,Stream output,long expected,string sha1,CancellationToken ct){
        var buf=new byte[131072];long used=0;
        using(var h=SHA512.Create())using(var a=sha1==null?null:SHA1.Create()){
            for(;;){
                ct.ThrowIfCancellationRequested();
                int n=s.Read(buf,0,buf.Length);if(n==0)break;
                used+=n;Need(used<=expected,"展开后的文件超出清单大小。");
                h.TransformBlock(buf,0,n,null,0);if(a!=null)a.TransformBlock(buf,0,n,null,0);
                if(output!=null)output.Write(buf,0,n);
            }
            Need(used==expected,"文件实际长度不符。");h.TransformFinalBlock(buf,0,0);
            if(a!=null){a.TransformFinalBlock(buf,0,0);Need(Hex(a.Hash)==sha1,"下载文件校验未通过。");}
            return Hex(h.Hash);
        }
    }
    static void Local(Plan p,string full,string rel,CancellationToken ct){
        if(!Keep(rel,p.Saves)&&!(p.WithOptions&&rel==Options)){p.Skipped++;return;}
        CheckName(rel);
        using(var f=Open(full)){
            var x=new Item{Path=rel,Local=full,Size=f.Length};
            if(!LocalHash(x,f,ct)){p.Skipped++;return;}
            Add(p,x);
        }
    }
    static bool LocalHash(Item x,Stream input,CancellationToken ct){
        bool config=ConfigFile(x.Path)||x.Path==Options;
        if(config&&x.Size>4*MiB)return false;
        using(var buf=config?new MemoryStream():null){
            x.Sha512=Transfer(input,buf,x.Size,null,ct);
            if(x.Path==Options)return CleanOptions(buf.ToArray()).Length>0;
            return !config||ConfigText(buf.ToArray());
        }
    }
    static void Walk(Plan p,string root,string rel,CancellationToken ct){
        if(!Directory.Exists(Path.Combine(root,rel.Replace('/','\\'))))return;
        string d=Disk(Path.Combine(root,rel.Replace('/','\\')));
        foreach(var path in Directory.EnumerateFileSystemEntries(d)){
            ct.ThrowIfCancellationRequested();
            Need(++p.Scanned<=100000);
            string r=rel+"/"+Path.GetFileName(path);
            if(ConfigFile(r)&&Private.IsMatch(r)){p.Skipped++;continue;}
            var attr=File.GetAttributes(path);
            if((attr&FileAttributes.ReparsePoint)!=0){p.Skipped++;continue;}
            if((attr&FileAttributes.Directory)!=0){
                if(ConfigFile(r)&&!Path.GetFileName(path).StartsWith(".")){
                    CheckName(r);Walk(p,root,r,ct);
                }else if(rel.StartsWith("saves",StringComparison.Ordinal)&&!Path.GetFileName(path).StartsWith(".")){
                    CheckName(r);
                    var parts=r.Split('/');
                    if(parts.Length==2||Keep(parts[0]+"/"+parts[1]+"/"+parts[2]+"/ok.dat",true))
                        Walk(p,root,r,ct);
                    else p.Skipped++;
                }else p.Skipped++;
            }else Local(p,path,r,ct);
        }
    }
    static Map Parse(ZipArchiveEntry entry,CancellationToken ct){
        Need(entry.Length>0&&entry.Length<=4*MiB);
        using(var b=new MemoryStream())using(var s=entry.Open()){
            Transfer(s,b,entry.Length,null,ct);
            return Metadata(b.ToArray());
        }
    }
    static Map Metadata(byte[] bytes){
            string text=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\ufeff');
            var json=new JavaScriptSerializer{MaxJsonLength=4194304,RecursionLimit=24};
            var levels=new Stack<HashSet<string>>();
            foreach(Match m in Regex.Matches(text,@"\{|\}|""(?:[^""\\]|\\.)*""\s*:?")){
                if(m.Value=="{"){Need(levels.Count<20);levels.Push(new HashSet<string>(StringComparer.OrdinalIgnoreCase));}
                else if(m.Value=="}"){Need(levels.Count>0);levels.Pop();}
                else if(m.Value.EndsWith(":")){
                    string k=json.Deserialize<string>(m.Value.Substring(0,m.Length-1).TrimEnd());
                    Need(k!="__type"&&levels.Count>0&&levels.Peek().Add(k),"整合包索引存在重复或非法字段。");
                }
            }
            Need(levels.Count==0);
            return (Map)json.DeserializeObject(text);
    }
    // Read only identities from the selected local instance. Never honor launch commands, library sources or patches.
    static void Prism(Plan p,Map doc){
        var parts=doc["components"] as object[];
        Need(parts!=null&&parts.Length>=1&&parts.Length<=128,"无法确认实例版本，请改选其中的游戏目录并手动指定版本。");
        var loaders=new Dictionary<string,string>{
            {"net.minecraftforge","Forge"},{"net.neoforged","NeoForge"},
            {"net.fabricmc.fabric-loader","Fabric"},{"org.quiltmc.quilt-loader","Quilt"}};
        foreach(Map part in parts){
            var id=(string)part["uid"];
            if(id!="net.minecraft"&&!loaders.ContainsKey(id))continue;
            object raw;
            Need(part.TryGetValue("version",out raw)&&raw is string&&Regex.IsMatch((string)raw,@"\A[A-Za-z0-9_+.-]{1,40}\z")&&!((string)raw).Contains(".."),"索引未给出准确版本，请改选游戏目录。");
            string ver=(string)raw;
            if(id=="net.minecraft"){Need(p.Game==null);p.Game=ver;}
            else{
                Need(p.Label==null,"检测到多个加载器，请先确认实例使用的加载器。");
                p.Label=loaders[id]+" "+ver;
                if(loaders[id]=="Fabric")p.Loader=ver;
            }
        }
        Need(p.Game!=null,"请改选实际游戏目录，手动核对版本。");
    }
    static Uri Source(string text){
        Uri u;
        if(text==null||text.Length>2048||!Uri.TryCreate(text,UriKind.Absolute,out u)||u.Scheme!="https"||u.UserInfo!=""||
           !u.IsDefaultPort||u.Fragment!=""||u.Query!=""||text.Contains("\\")||text.Any(Char.IsControl))return null;
        if(u.Host=="cdn.modrinth.com"&&u.AbsolutePath.StartsWith("/data/",StringComparison.Ordinal))return u;
        if(u.Host=="github.com"&&Regex.IsMatch(u.AbsolutePath,@"\A/[\w.-]+/[\w.-]+/releases/download/[^/]+/[^/]+\z"))return u;
        if((u.Host=="raw.githubusercontent.com"||u.Host=="mediafilez.forgecdn.net"||u.Host=="media.forgecdn.net"||
            u.Host=="edge.forgecdn.net")&&u.AbsolutePath.Length>1)return u;
        return null;
    }
    static void IndexFiles(Plan p,Map obj){
        Need((string)obj["game"]=="minecraft"&&obj["formatVersion"] is int&&(int)obj["formatVersion"]==1);
        var d=(Map)obj["dependencies"];
        p.Game=(string)d["minecraft"];
        Need(Regex.IsMatch(p.Game,@"\A[A-Za-z0-9._+-]{1,65}\z")&&!p.Game.Contains(".."));
        var loaders=d.Keys.Where(k=>k!="minecraft").ToArray();
        if(loaders.Length==0){p.Label="原版";p.Loader="";}
        else if(loaders.Length==1&&loaders[0]=="fabric-loader"){
            var v=(string)d["fabric-loader"];Need(Regex.IsMatch(v,@"\A[0-9]+\.[0-9]+\.[0-9]+\z"));
            p.Loader=v;p.Label="Fabric "+v;
        }else{
            Need(loaders.Length<=4&&loaders.All(k=>d[k] is string&&Regex.IsMatch((string)d[k],@"\A[A-Za-z0-9._+-]{1,65}\z")));
            p.Label=String.Join("、",loaders.Select(k=>(k=="forge"?"Forge":k=="neoforge"?"NeoForge":k=="quilt-loader"?"Quilt":"其他加载器")+" "+(string)d[k]));
        }
        var entries=(object[])obj["files"];Need(entries.Length<=4096);
        foreach(Map row in entries){
            string rel=(string)row["path"];CheckName(rel);
            if(row.ContainsKey("env")){
                var e=(Map)row["env"];
                if(e.ContainsKey("client")&&(string)e["client"]!="required"){
                    Need((string)e["client"]=="optional"||(string)e["client"]=="unsupported");
                    p.Skipped++;continue;
                }
            }
            if(!Keep(rel,p.Saves)){p.Skipped++;continue;}
            Need(row["fileSize"] is int);
            if(ConfigFile(rel)&&(int)row["fileSize"]>4*MiB){p.Skipped++;continue;}
            var digests=(Map)row["hashes"];
            var x=new Item{Path=rel,Size=(int)row["fileSize"],Sha512=((string)digests["sha512"]).ToLowerInvariant(),Sha1=((string)digests["sha1"]).ToLowerInvariant()};
            Need(Regex.IsMatch(x.Sha512,@"\A[0-9a-f]{128}\z")&&Regex.IsMatch(x.Sha1,@"\A[0-9a-f]{40}\z"));
            foreach(string url in (object[])row["downloads"]){var u=Source(url);if(u!=null){x.Url=u.AbsoluteUri;break;}}
            Need(x.Url!=null,"整合包含无法安全直取的来源。请用原工具解包后选实例目录。");
            Add(p,x);
        }
    }

    static void ReadZip(Plan p,CancellationToken ct){
        using(var f=Open(p.Root))using(var zip=new ZipArchive(f,ZipArchiveMode.Read)){
            Need(f.Length<=MaxTotal&&zip.Entries.Count<=65000);
            var list=new List<string>();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var e in zip.Entries){
                ct.ThrowIfCancellationRequested();
                if(e.FullName.EndsWith("/",StringComparison.Ordinal)){CheckName(e.FullName.Substring(0,e.FullName.Length-1));continue;}
                CheckName(e.FullName);Need(seen.Add(e.FullName),"压缩包有重名项目。");
                Need(((e.ExternalAttributes>>16)&0xf000)!=0xa000&&(e.ExternalAttributes&1024)==0,"不支持链接形式的压缩包。");
                list.Add(e.FullName);
            }
            var index=zip.GetEntry(Index);
            bool mr=index!=null;
            Need(mr||p.Kind=="ZIP","缺少 Modrinth 整合包索引。");
            string prefix="";
            if(mr){p.Kind="Modrinth";IndexFiles(p,Parse(index,ct));}
            else{
                string[] dirs={"mods","config","resourcepacks","shaderpacks","saves"};
                var manifests=list.Where(k=>k.Split('/').Length<=2).Select(k=>Path.GetFileName(k).ToLowerInvariant()).ToArray();
                Need(!manifests.Contains("manifest.json")&&!manifests.Contains(Index),Unsupported);
                if(manifests.Contains("mmc-pack.json"))
                    Need(list.Any(k=>Regex.IsMatch(k,@"\A(?:[^/]+/)?(?:(?:\.?minecraft|game)/)?mods/[^/]+\.jar\z",RegexOptions.IgnoreCase)),Unsupported);
                var roots=new HashSet<string>();
                foreach(string path in list){
                    string[] parts=path.Split('/');
                    if(p.WithOptions&&parts.Length<=5&&parts[parts.Length-1]==Options&&!parts.Any(dirs.Contains)){
                        roots.Add(path.Substring(0,path.Length-Options.Length));continue;
                    }
                    for(int i=0;i<Math.Min(parts.Length-1,5);i++){
                        if(dirs.Contains(parts[i])){roots.Add(i==0?"":String.Join("/",parts.Take(i))+"/");break;}
                    }
                }
                Need(roots.Count==1,"请选择一个完整实例的 ZIP，或解压后选择含 mods 目录的实例。");prefix=roots.Single();
                var folder=prefix.TrimEnd('/').Split('/').Last();
                if(prefix!=""&&!Private.IsMatch(folder)&&!manifests.Contains("mmc-pack.json")&&
                    Regex.IsMatch(prefix,@"(?:^|/)versions/[^/]+/$",RegexOptions.IgnoreCase)){
                    var meta=zip.GetEntry(prefix+folder+".json");
                    if(meta!=null)VersionInfo(p,Parse(meta,ct));
                }
                if(manifests.Contains("mmc-pack.json")){
                    var mmc=list.Where(k=>k.Split('/').Length<=2&&String.Equals(Path.GetFileName(k),"mmc-pack.json",StringComparison.OrdinalIgnoreCase)).ToArray();
                    Need(mmc.Length==1);
                    string parent=mmc[0].Substring(0,mmc[0].LastIndexOf('/')+1);
                    Need(prefix==parent||prefix==parent+".minecraft/"||prefix==parent+"minecraft/"||prefix==parent+"game/","实例索引与游戏目录不对应。");
                    Prism(p,Parse(zip.GetEntry(mmc[0]),ct));
                }
            }
            foreach(int layer in mr?new[]{1,2}:new[]{1}){
                string begin=mr?(layer==1?"overrides/":"client-overrides/"):prefix;
                foreach(string path in list){
                    if(!path.StartsWith(begin,StringComparison.Ordinal))continue;
                    string rel=path.Substring(begin.Length);
                    if(!Keep(rel,p.Saves)&&!(p.WithOptions&&rel==Options)){p.Skipped++;continue;}
                    var e=zip.GetEntry(path);
                    Need(e.Length<=Math.Max(64*MiB,e.CompressedLength*400));
                    Add(p,new Item{Path=rel,Entry=path,Size=e.Length,Layer=layer});
                }
            }
            foreach(Item x in p.Files.Values.Where(v=>v.Entry!=null).ToArray()){
                using(var file=zip.GetEntry(x.Entry).Open())if(!LocalHash(x,file,ct)){
                    p.Files.Remove(x.Path);p.Skipped++;p.Total-=x.Size;
                }
            }
        }
    }
    internal static ImportDescription Inspect(string path,CancellationToken ct){return Inspect(path,false,ct);}
    internal static ImportDescription Inspect(string path,bool includeSaves,CancellationToken ct){return Inspect(path,includeSaves,false,ct);}
    internal static ImportDescription Inspect(string path,bool includeSaves,bool options,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        var p=new Plan{Root=Disk(path),Saves=includeSaves,WithOptions=options};
        bool dir=Directory.Exists(p.Root);
        p.Name=dir?Path.GetFileName(p.Root):Path.GetFileNameWithoutExtension(p.Root);
        if(p.Name.Length==0||p.Name.Length>56||Regex.IsMatch(p.Name,@"[\p{C}]")||p.Name.StartsWith("."))p.Name="我的实例";
        if(dir){
            p.Kind="本地目录";
            string root=p.Root;
            Need(!File.Exists(Path.Combine(root,"manifest.json"))&&!File.Exists(Path.Combine(root,Index)),Unsupported);
            if(!Directory.Exists(Path.Combine(root,"mods"))&&Directory.Exists(Path.Combine(root,".minecraft")))root=Disk(Path.Combine(root,".minecraft"));
            else if(!Directory.Exists(Path.Combine(root,"mods"))&&Directory.Exists(Path.Combine(root,"minecraft")))root=Disk(Path.Combine(root,"minecraft"));
            else if(!Directory.Exists(Path.Combine(root,"mods"))&&Directory.Exists(Path.Combine(root,"game")))root=Disk(Path.Combine(root,"game"));
            Need(!File.Exists(Path.Combine(root,"manifest.json"))&&!File.Exists(Path.Combine(root,Index)),Unsupported);
            Need(!Directory.Exists(Path.Combine(root,"versions")),"请打开 versions，再选其中的单个实例。不会自动读取全局设置或其他版本的存档。");
            if(options&&File.Exists(Path.Combine(root,Options)))Local(p,Path.Combine(root,Options),Options,ct);
            foreach(string key in new[]{"mods","config","resourcepacks","shaderpacks","saves"})
                if(includeSaves||key!="saves")Walk(p,root,key,ct);
            ReadVersionFile(p,p.Root,ct);
            // The player picked a Starpost library entry explicitly. Never read the old launcher's account or preferences.
            string old=Path.Combine(p.Root,"profile.json");
            if(root==Path.Combine(p.Root,"game")&&Regex.IsMatch(Path.GetFileName(p.Root),@"\A[a-f0-9]{32}\z")&&File.Exists(old)){
                using(var s=Open(old))using(var b=new MemoryStream()){
                    Need(s.Length>0&&s.Length<=4096);
                    Transfer(s,b,s.Length,null,ct);var doc=Metadata(b.ToArray());
                    Need((int)doc["schema"]==1&&(string)doc["id"]==Path.GetFileName(p.Root),"旧实例身份不匹配。");
                    var record=new GameProfile{name=(string)doc["name"],mc=(string)doc["mc"],loader=(string)doc["loader"],
                        external=doc["external"] as string,handoff=true,schema=1};
                    Library.Validate(record);
                    p.Game=record.mc;p.Name=record.name;
                    p.Label=record.external??"";
                    if(p.Label==""){p.Loader=record.loader;p.Label=p.Loader==""?"原版":"Fabric "+p.Loader;}
                    p.Kind="群星驿站本机实例";
                }
            }
            string mmc=Path.Combine(p.Root,"mmc-pack.json");
            if(File.Exists(mmc)){
                Need(p.Game==null,"同一实例存在两种版本资料，请改选实际游戏目录。");
                Need(p.Files.Keys.Any(k=>k.StartsWith("mods/",StringComparison.Ordinal)),Unsupported);
                using(var s=Open(mmc))using(var b=new MemoryStream()){
                    Need(s.Length>0&&s.Length<=4*MiB);
                    Transfer(s,b,s.Length,null,ct);Prism(p,Metadata(b.ToArray()));
                }
            }
        }else{
            string ext=Path.GetExtension(path).ToLowerInvariant();
            if(ext==".jar"){p.Kind="本地模组";Local(p,p.Root,"mods/"+Path.GetFileName(path),ct);}
            else{Need(ext==".zip"||ext==".mrpack","请选实例目录、ZIP 或 .mrpack。");p.Kind=ext==".mrpack"?"Modrinth":"ZIP";ReadZip(p,ct);}
        }
        Need(p.Files.Count>0,"未找到可导入内容。请勾选已有设置或存档，或选择含模组的单个实例目录。仅有版本索引时请手动新建，不会复制游戏本体。");
        foreach(string k in p.Files.Keys){
            for(int n=k.IndexOf('/');n>=0;n=k.IndexOf('/',n+1))Need(!p.Files.ContainsKey(k.Substring(0,n)));
        }
        foreach(string name in p.Files.Keys.Where(k=>k.StartsWith("saves/",StringComparison.Ordinal)).Select(k=>k.Split('/')[1]).Distinct())
            Need(p.Files.ContainsKey("saves/"+name+"/level.dat"),"存档缺少 level.dat，请保留原件并先核查。");
        bool external=p.Loader==null&&p.Label!=null;
        var t=new StringBuilder();
        t.AppendLine(p.Kind+" · "+(p.Game??"游戏版本待选")+" · "+(p.Label??"加载器待选")+(external?"（按原版本核对）":""));
        t.AppendFormat("{0} 个文件，约 {1:N1} MiB。含 {2} 个外部下载。\n",p.Files.Count,(double)p.Total/MiB,p.Files.Values.Count(x=>x.Url!=null));
        if(p.VersionUnclear)t.AppendLine("版本资料不完整或有冲突，请手动核对游戏和加载器。");
        if(options)t.AppendLine(p.Files.ContainsKey(Options)?"options.txt 仅复制常用画面、声音和按键等设置，不保留地址或账号字段。":"未找到可复制的 options.txt 设置。");
        if(includeSaves)t.AppendLine("单人存档 "+p.Files.Keys.Count(k=>k.StartsWith("saves/")&&k.Split('/').Length==3&&k.EndsWith("/level.dat"))+" 个。");
        t.AppendLine("仅导入下列模组、压缩资源与光影、通用文本配置"+(p.Saves?"及选中来源的存档数据。":"。不含存档。"));
        t.AppendLine("跳过 "+p.Skipped+" 个已识别的文件或子目录。未列出的内容不导入，包括账号和敏感配置、隐藏项、非 UTF-8 或超过 4 MiB 的配置、程序脚本、服务端覆盖及可选项。");
        t.AppendLine("第三方 JAR 可执行代码，内嵌内容未经审计。自定义存档可能依赖其他组件，请保留原件，仅在信任来源时继续。");
        foreach(var v in p.Files.Values.OrderBy(x=>x.Path,StringComparer.Ordinal))
            t.AppendLine(v.Path+"  ·  "+(v.Url==null?"本地":new Uri(v.Url).Host));
        p.Summary=t.ToString();
        return new ImportDescription{Name=p.Name,Minecraft=p.Game,Loader=p.Loader,ExternalLoader=external?p.Label:null,Summary=p.Summary,Source=p};
    }
    static void Download(Item x,Stream output,CancellationToken ct){
        var u=Source(x.Url);Need(u!=null);
        for(int i=0;i<2;i++){
            ct.ThrowIfCancellationRequested();
            var req=(HttpWebRequest)WebRequest.Create(u);
            req.Method="GET";req.Timeout=30000;req.ReadWriteTimeout=30000;req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;
            req.UserAgent="Starpost-Desktop/3 (local pack import)";
            using(ct.Register(req.Abort))using(var res=(HttpWebResponse)req.GetResponse()){
                if((int)res.StatusCode==302&&i==0&&u.Host=="github.com"){
                    var dest=new Uri(res.Headers["Location"]);
                    Need(dest.Scheme=="https"&&dest.IsDefaultPort&&dest.UserInfo==""&&dest.Fragment==""&&dest.Host=="release-assets.githubusercontent.com"
                      &&dest.AbsolutePath.StartsWith("/github-production-release-asset/",StringComparison.Ordinal),"下载跳转非官方发布文件。");
                    u=dest;continue;
                }
                Need(res.StatusCode==HttpStatusCode.OK&&(res.ContentLength<0||res.ContentLength==x.Size),"下载内容与索引不符。");
                using(var input=res.GetResponseStream())Need(Transfer(input,output,x.Size,x.Sha1,ct)==x.Sha512,"下载文件校验未通过。");
                return;
            }
        }
        throw new InvalidDataException();
    }
    static void VerifyJar(string path){
        using(var s=Open(path))using(var z=new ZipArchive(s,ZipArchiveMode.Read)){
            Need(z.Entries.Count>0&&z.Entries.Count<=100000&&z.GetEntry("install_profile.json")==null&&z.Entries.Any(e=>e.FullName.EndsWith(".class",StringComparison.Ordinal)
                ||e.FullName=="fabric.mod.json"||e.FullName=="quilt.mod.json"||e.FullName=="META-INF/mods.toml"||e.FullName=="META-INF/neoforge.mods.toml"),"JAR 不是可识别的模组归档。");
        }
    }
    internal static void Copy(ImportDescription plan,string emptyGameDir,Action<string,int> progress,CancellationToken ct){
        Need(plan!=null&&plan.Source!=null);Plan p=plan.Source;
        Need(plan.Summary==p.Summary&&p.Files.Count>0);
        if(p.MetadataPath!=null)using(var input=Open(p.MetadataPath)){
            Need(input.Length<=4*MiB&&Transfer(input,null,input.Length,null,ct)==p.MetadataHash,"预览后原来的版本信息发生变化，请重新选择。");
        }
        string root=Disk(emptyGameDir);
        Need(!Directory.EnumerateFileSystemEntries(root).Any()&&!root.StartsWith(p.Root+"\\",StringComparison.OrdinalIgnoreCase),"请使用原件之外的空暂存目录。");
        Need(new DriveInfo(root.Substring(0,3)).AvailableFreeSpace>p.Total+512*MiB,"磁盘空间不足。");
        int n=0;
        using(var f=p.Kind=="ZIP"||p.Kind=="Modrinth"?Open(p.Root):null)
        using(var zip=f==null?null:new ZipArchive(f,ZipArchiveMode.Read)){
            foreach(var x in p.Files.Values){
                ct.ThrowIfCancellationRequested();
                if(progress!=null)progress("导入 "+(++n)+" / "+p.Files.Count,(n-1)*100/p.Files.Count);
                string[] parts=x.Path.Split('/');string target=root;
                foreach(string part in parts.Take(parts.Length-1)){
                    target=Path.Combine(target,part);Directory.CreateDirectory(target);Disk(target);
                }
                target=Path.Combine(target,parts.Last());
                using(var dest=new FileStream(target,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    if(x.Path==Options){
                        Need(p.WithOptions&&x.Url==null&&x.Size<=4*MiB);
                        using(var raw=x.Entry!=null?zip.GetEntry(x.Entry).Open():Open(x.Local))
                        using(var b=new MemoryStream()){
                            Need(Transfer(raw,b,x.Size,null,ct)==x.Sha512,"预览后设置有变化，请重新选择。");
                            var clean=CleanOptions(b.ToArray());Need(clean.Length>0);
                            dest.Write(clean,0,clean.Length);
                        }
                    }else if(ConfigFile(x.Path)){
                        using(var b=new MemoryStream()){
                            if(x.Url!=null)Download(x,b,ct);
                            else using(var raw=x.Entry!=null?zip.GetEntry(x.Entry).Open():Open(x.Local))
                                Need(Transfer(raw,b,x.Size,null,ct)==x.Sha512,"预览后配置有变化，请重新选择。");
                            Need(ConfigText(b.ToArray()),"疑似私密或二进制配置，已中止本次导入。");b.WriteTo(dest);
                        }
                    }else if(x.Url!=null)Download(x,dest,ct);
                    else using(var raw=x.Entry!=null?zip.GetEntry(x.Entry).Open():Open(x.Local))
                        Need(Transfer(raw,dest,x.Size,null,ct)==x.Sha512,"预览后原件有变化，请重新选择。");
                }
                if(x.Path.StartsWith("mods/",StringComparison.Ordinal))VerifyJar(target);
            }
        }
        ct.ThrowIfCancellationRequested();if(progress!=null)progress("已导入预览中的文件",100);
    }
}
}
