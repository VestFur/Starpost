using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Starpost {
sealed partial class GameProfile {
    public bool displayOverride {get;set;}
    public bool argumentsOverride {get;set;}
    internal bool OwnDisplay {get{return displayOverride||windowWidth!=0||windowHeight!=0||fullscreen||!String.IsNullOrWhiteSpace(windowTitle);}}
    public int heapMiB {get;set;}
    public bool memoryAuto {get;set;}
    public string java {get;set;}
    public string javaPin {get;set;}
    public string javaMode {get;set;}
    public string jvmArgs {get;set;}
    public string gameArgs {get;set;}
    public int windowWidth {get;set;}
    public int windowHeight {get;set;}
    public bool fullscreen {get;set;}
    public string windowTitle {get;set;}
    public string autoJoinServer {get;set;}
    internal GameProfile Clone(){return (GameProfile)MemberwiseClone();}
    // 本机 Java 选择方式：inherit=跟随全局默认，auto=自动选择适合本版本的 Java，custom=为此版本指定 javaw.exe。
    // 旧版 profile 没有 javaMode：java 为空时按 inherit 处理（全局默认“自动”时与旧行为等价），java 非空时按 custom 处理。
    internal string ResolvedJavaMode {get{
        if(javaMode=="inherit"||javaMode=="auto"||javaMode=="custom")return javaMode;
        return String.IsNullOrEmpty(java)?"inherit":"custom";
    }}
    internal void NormalizeJavaMode(){
        javaMode=ResolvedJavaMode;
        if(javaMode=="custom"&&String.IsNullOrEmpty(java))javaMode="inherit";
        if(javaMode!="custom"){java=null;javaPin=null;}
    }

    public int schema {get;set;}
    public string id {get;set;}
    public string name {get;set;}
    public string mc {get;set;}
    public string loader {get;set;}
    public string external {get;set;}
    public bool handoff {get;set;}
    public int imported {get;set;}
    public int importedMods {get;set;}
    public string packProof {get;set;}
    internal string Platform {get{
        if(String.IsNullOrEmpty(external))return String.IsNullOrEmpty(loader)?"vanilla":"fabric";
        if(external.IndexOf('、')>=0)return "other";
        string kind=external.Split(' ')[0].ToLowerInvariant();
        return new[]{"forge","neoforge","quilt"}.Contains(kind)?kind:"other";
    }}
    internal bool Searchable {get{return Platform!="other"&&Platform!="vanilla";}}
    internal string Runtime {get{
        if(String.IsNullOrEmpty(external))return loader;
        var parts=external.Split(' ');
        return Searchable&&parts.Length==2?Platform+"-"+parts[1]:"unsupported";
    }}
    internal bool Fabric {get{return String.IsNullOrEmpty(external)&&!String.IsNullOrEmpty(loader);}}
    internal bool Mods {get{return Fabric||!String.IsNullOrEmpty(external);}}
    public bool archived {get;set;}
    internal string Label {get{return mc+"   ·   "+(!String.IsNullOrEmpty(external)?external:Fabric?"Fabric "+loader:I18n.T("原版"));}}
}
static partial class Library {
    static void Need(bool ok,string error){if(!ok)throw new InvalidDataException(error);}
    internal static void Check(string path){
        Need(path.Length<248,"文件路径过长。请在设置中选用较短的目录。");
        for(string p=Path.GetFullPath(path);p!=null;p=Path.GetDirectoryName(p)){
            try{Need((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0,"请使用普通目录和文件，不能是链接。");}
            catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
    }
    static string Base(string root){var d=Path.Combine(root,"library");Check(d);return d;}
    internal static string Folder(string root,string id){
        Guid g;Need(Guid.TryParseExact(id,"N",out g)&&g.ToString("N")==id,"版本编号错误。");
        var d=Path.Combine(Base(root),id);Check(d);return d;
    }
    internal static void Validate(GameProfile p){
        Need(p!=null&&p.schema==1&&p.loader!=null&&!String.IsNullOrWhiteSpace(p.name)&&p.name.Length<=48&&
            !p.name.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format),"请输入 1 至 48 个可见字符作为版本名。");
        p.NormalizeJavaMode();
        Need(Regex.IsMatch(p.mc??"",@"\A[a-zA-Z0-9_.+-]{1,40}\z")&&Regex.IsMatch(p.loader,@"\A[a-zA-Z0-9_.+-]{0,40}\z")&&
             (String.IsNullOrEmpty(p.external)||p.loader==""&&p.external.Length<=100&&!p.external.Any(Char.IsControl)),"请填写有效版本与加载器。");
        Need(p.heapMiB==0||p.heapMiB>=1024&&p.heapMiB<=32768,"游戏内存需为 1024 至 32768 MiB。");
        Engine.ValidateLaunchOptions(p.jvmArgs,p.gameArgs,p.windowWidth,p.windowHeight);
        string title=(p.windowTitle??"").Trim();
        Need(title.Length<=64&&!title.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format),"窗口标题最多 64 个可见字符。");
        string auto=(p.autoJoinServer??"").Trim();
        Need(auto.Length<=260,"服务器地址过长。");
        if(auto.Length>0){Need(Engine.QuickPlaySupported(p.mc),"自动进入服务器需要 Minecraft 1.20 或更新版本。");Engine.Server(auto);}
        Need(p.serverId==null||Regex.IsMatch(p.serverId,@"\A[a-f0-9]{32}\z"),"服务器版本标识有误。");
        CheckDetails(p);
        if(!p.handoff)Engine.CheckLibraryVersion(p.mc,p.Runtime);
    }
    static GameProfile Read(string dir){
        string file=Path.Combine(dir,"profile.json");Check(file);
        Need(new FileInfo(file).Length<16384,"版本描述过大。");
        var p=new JavaScriptSerializer().Deserialize<GameProfile>(File.ReadAllText(file,Encoding.UTF8));Validate(p);
        Need(p.id==Path.GetFileName(dir)&&Directory.Exists(Path.Combine(dir,"game")),"版本目录不完整。");
        Check(Path.Combine(dir,"game"));return p;
    }
    internal static List<GameProfile> List(string root,out int unreadable){
        unreadable=0;var list=new List<GameProfile>();var d=Base(root);
        if(Directory.Exists(d))foreach(var dir in Directory.EnumerateDirectories(d)){
            if(!Regex.IsMatch(Path.GetFileName(dir),@"\A[a-f0-9]{32}\z"))continue;
            try{list.Add(Read(dir));}catch{unreadable++;}
        }
        return list.OrderBy(p=>p.name,StringComparer.CurrentCultureIgnoreCase).ThenBy(p=>p.id).ToList();
    }
    internal static string Game(string root,GameProfile p){
        string dir=Folder(root,p.id);var q=Read(dir);
        Need(q.displayOverride==p.displayOverride&&q.argumentsOverride==p.argumentsOverride&&q.memo==p.memo&&q.thumbnail==p.thumbnail&&q.serverId==p.serverId&&q.category==p.category&&q.favorite==p.favorite&&q.memoryAuto==p.memoryAuto&&q.heapMiB==p.heapMiB&&q.java==p.java&&q.javaPin==p.javaPin&&q.javaMode==p.ResolvedJavaMode&&q.jvmArgs==p.jvmArgs&&q.gameArgs==p.gameArgs&&q.windowWidth==p.windowWidth&&q.windowHeight==p.windowHeight&&q.fullscreen==p.fullscreen&&q.windowTitle==p.windowTitle&&q.autoJoinServer==p.autoJoinServer&&q.mc==p.mc&&q.loader==p.loader&&q.external==p.external&&q.packProof==p.packProof&&q.handoff==p.handoff&&q.archived==p.archived&&q.name==p.name,"版本发生变更，请刷新游戏库。");
        return Path.Combine(dir,"game");
    }
    static void Write(string dir,GameProfile p){
        Validate(p);string file=Path.Combine(dir,"profile.json"), tmp=file+"."+Guid.NewGuid().ToString("N");
        Check(file);Check(tmp);
        var json=new JavaScriptSerializer().Serialize(p);Need(Encoding.UTF8.GetByteCount(json)<16384,"版本信息过长，请缩短名称或参数。");
        File.WriteAllText(tmp,json,new UTF8Encoding(false));
        if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
    }
    internal static void Save(string root,GameProfile p){
        Validate(p);var dir=Folder(root,p.id);
        foreach(string piece in new[]{"mods","resourcepacks"}){
            var d=Path.Combine(dir,"game",piece);Check(d);Directory.CreateDirectory(d);
        }
        Write(dir,p);
    }
    internal static void RequireClosed(string root,GameProfile p){
        var dir=Game(root,p);string saves=Path.Combine(dir,"saves");Check(saves);
        if(Directory.Exists(saves))foreach(var world in Directory.EnumerateDirectories(saves)){
            var f=Path.Combine(world,"session.lock");Check(f);
            if(File.Exists(f))try{using(File.Open(f,FileMode.Open,FileAccess.Read,FileShare.None)){}}
                catch(IOException){throw new IOException("单人世界正在使用。请先关闭游戏再继续。");}
        }
    }
    internal static void Change(string root,GameProfile p,string name,bool archive){
        RequireClosed(root,p);var q=p.Clone();q.name=name;q.archived=archive;CheckTitle(root,q,p);Write(Folder(root,p.id),q);
    }
    internal static void Create(string root,GameProfile p,ImportDescription source,Action<string,int> progress,CancellationToken ct,string png=null){
        Validate(p);CheckTitle(root,p);
        string dest=Folder(root,p.id), temp=dest+".creating", game=Path.Combine(temp,"game");
        Check(game);Need(!Directory.Exists(dest)&&!Directory.Exists(temp),"该版本目录已存在，请重新创建。");
        Directory.CreateDirectory(game);
        try{
            if(source!=null)Importer.Copy(source,game,progress,ct);
            ct.ThrowIfCancellationRequested();
            foreach(string name in new[]{"mods","resourcepacks"}){
                var d=Path.Combine(game,name);Check(d);Directory.CreateDirectory(d);
            }
            Need(p.Mods||!Directory.EnumerateFiles(Path.Combine(game,"mods")).Any(IsJar),"内含模组，请确认整合包加载器，不能当作原版使用。");
            if(source!=null){
                var list=source.Source.Files.Values.ToArray();p.imported=list.Length;
                var digests=list.Where(item=>item.Path.StartsWith("mods/",StringComparison.Ordinal)).ToDictionary(
                    item=>item.Path.Substring(5),item=>item.Sha512,StringComparer.OrdinalIgnoreCase);
                p.importedMods=digests.Count;
                var index=Path.Combine(temp,"import.json");
                File.WriteAllText(index,new JavaScriptSerializer().Serialize(digests),new UTF8Encoding(false));
                p.packProof=Digest(index,SHA256.Create());
            }
            if(png!=null)p.thumbnail=StoreIcon(temp,png);
            Write(temp,p);ct.ThrowIfCancellationRequested();CheckTitle(root,p);Directory.Move(temp,dest);
        }catch{try{Directory.Delete(temp,true);}catch{}throw;}
    }
    internal static string CheckImport(string root,GameProfile p,CancellationToken ct){
        string dir=Content(root,p,true);var file=Path.Combine(Folder(root,p.id),"import.json");Check(file);
        Need(p.packProof!=null&&new FileInfo(file).Length<=2097152&&Digest(file,SHA256.Create())==p.packProof,"导入凭单有变化，无法核对。");
        var known=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(File.ReadAllText(file));
        var current=Files(root,p,true).Where(IsJar).ToDictionary(Path.GetFileName,StringComparer.OrdinalIgnoreCase);
        var issues=new List<string>();int ok=0;
        foreach(var item in known){
            ct.ThrowIfCancellationRequested();
            Need(Path.GetFileName(item.Key)==item.Key&&!item.Key.Contains(":")&&IsJar(item.Key),"导入记录无效。");
            string full;
            if(!current.TryGetValue(item.Key,out full))issues.Add((File.Exists(Path.Combine(dir,item.Key+".disabled"))?"已停用   ":"缺少   ")+item.Key);
            else{
                Check(full);
                if(Digest(full,SHA512.Create())==item.Value)ok++;else issues.Add("内容有变化   "+item.Key);
                current.Remove(item.Key);
            }
        }
        foreach(var name in current.Keys)issues.Add("另行添加   "+name);
        return "与导入时摘要相同 "+ok+" / "+known.Count+" 件。仅核对模组，不要求强制还原。\n"+String.Join("\n",issues.Take(80))+(issues.Count>80?"\n仅列出前 80 项。":"");
    }
    static bool IsJar(string file){return file.EndsWith(".jar",StringComparison.OrdinalIgnoreCase);}
    internal static string Content(string root,GameProfile p,bool mods){
        var dir=Path.Combine(Game(root,p),mods?"mods":"resourcepacks");Check(dir);return dir;
    }
    internal static string[] Files(string root,GameProfile p,bool mods){
        string dir=Content(root,p,mods);
        return Directory.Exists(dir)?Directory.EnumerateFiles(dir).Where(f=>f.EndsWith(mods?".jar":".zip",StringComparison.OrdinalIgnoreCase)||
            f.EndsWith(mods?".jar.disabled":".zip.disabled",StringComparison.OrdinalIgnoreCase)).OrderBy(Path.GetFileName).ToArray():new string[0];
    }
    static void Regular(string file,bool mods,GameProfile p,bool downloaded=false){
        Check(file);var f=new FileInfo(file);
        Need(f.Exists&&f.Length>0&&f.Length<=1073741824L,"文件不存在、为空或超过 1 GiB。");
        using(var zip=ZipFile.OpenRead(file)){
            Need(zip.Entries.Count<=100000,"归档过大。");
            if(!mods){Need(zip.GetEntry("pack.mcmeta")!=null,"ZIP 根目录缺少 pack.mcmeta。");return;}
            bool fabric=zip.GetEntry("fabric.mod.json")!=null;
            bool quilt=zip.GetEntry("quilt.mod.json")!=null;
            bool forge=zip.GetEntry("META-INF/mods.toml")!=null;
            bool neo=zip.GetEntry("META-INF/neoforge.mods.toml")!=null;
            Need(zip.GetEntry("install_profile.json")==null,"不能把安装器作为模组加入。");
            if(downloaded||fabric||quilt||forge||neo){
                Need(p.Platform=="fabric"?fabric:p.Platform=="quilt"?quilt||fabric:p.Platform=="forge"?forge:
                    p.Platform=="neoforge"?neo||p.mc.StartsWith("1.20.")&&forge:!downloaded,"文件与当前版本加载器不匹配。");
            }else Need(zip.Entries.Any(a=>a.FullName.EndsWith(".class")),"未找到模组代码。");
        }
    }
    internal static void Toggle(string root,GameProfile p,bool mods,string file,bool remove){
        string dir=Content(root,p,mods);
        Need(!p.archived&&Path.GetDirectoryName(file)==dir&&File.Exists(file),"请重新选择文件。");Check(file);
        RequireClosed(root,p);
        Need(!mods||p.serverId==null||!ManagedMod(root,p,Path.GetFileName(file.EndsWith(".disabled",StringComparison.OrdinalIgnoreCase)?file.Substring(0,file.Length-9):file)),"该模组由服务器清单管理。请在服务器中调整方案。");
        bool disabled=file.EndsWith(".disabled",StringComparison.OrdinalIgnoreCase);
        string next=disabled?file.Substring(0,file.Length-9):file+".disabled";
        if(remove){
            var trash=Path.Combine(Folder(root,p.id),"removed",Guid.NewGuid().ToString("N").Substring(0,8));
            next=Path.Combine(trash,Path.GetFileName(file));Check(next);Directory.CreateDirectory(trash);
        }else if(disabled)Regular(file,mods,p);
        Check(next);Need(!File.Exists(next),"已有同名文件，未覆盖。");File.Move(file,next);
    }
    static string Digest(string file,HashAlgorithm hash){
        using(hash)using(var stream=File.OpenRead(file))return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
    }
    static bool Same(string file,PackItem item){
        Check(file);
        return File.Exists(file)&&new FileInfo(file).Length==item.Size&&Digest(file,SHA512.Create())==item.Sha512&&Digest(file,SHA1.Create())==item.Sha1;
    }
    static void Fetch(PackItem row,string dest,CancellationToken ct){
        var url=new Uri(row.Url);
        Need(url.Scheme=="https"&&url.Host=="cdn.modrinth.com"&&url.IsDefaultPort&&url.UserInfo==""&&url.Query==""&&
            url.Fragment==""&&row.Size>0&&row.Size<=536870912&&ServerManifest.FileOk(row.File),"模组下载地址或大小无效。");
        var req=(HttpWebRequest)WebRequest.Create(url);req.AllowAutoRedirect=false;req.Timeout=30000;req.ReadWriteTimeout=30000;
        req.UserAgent="Starpost/3.7.0";
        using(ct.Register(req.Abort))using(var response=(HttpWebResponse)req.GetResponse()){
            Need(response.StatusCode==HttpStatusCode.OK&&(response.ContentLength<0||response.ContentLength==row.Size),"模组大小与本次预览不一致。");
            using(var input=response.GetResponseStream())using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write)){
                byte[] buffer=new byte[65536];int n,total=0;
                while((n=input.Read(buffer,0,buffer.Length))>0){ct.ThrowIfCancellationRequested();total+=n;Need(total<=row.Size,"模组超过声明大小。");output.Write(buffer,0,n);}
            }
        }
        Need(Same(dest,row),"下载摘要不符，已停止。");
    }
    internal static void Add(string root,GameProfile p,bool mods,string[] locals,PackItem[] online,Action<string,int> progress,CancellationToken ct){
        Need(!p.archived&&(!mods||p.Mods),"请先选择活动的模组版本。");
        RequireClosed(root,p);
        string dir=Content(root,p,mods), stage=Path.Combine(Folder(root,p.id),"add-"+Guid.NewGuid().ToString("N"));
        Check(stage);Directory.CreateDirectory(dir);Directory.CreateDirectory(stage);
        var staged=new List<string>();var moves=new List<string>();bool preserve=false;
        try{
            int count=online.Length+locals.Length;Need(count>0&&count<=128,"每次最多添加 128 件。");
            for(int i=0;i<count;i++){
                ct.ThrowIfCancellationRequested();var item=i<online.Length?online[i]:null;
                var src=item==null?locals[i-online.Length]:null;
                string name=item==null?Path.GetFileName(src):item.File;
                Need(!String.IsNullOrWhiteSpace(name)&&!name.Contains(":")&&Path.GetFileName(name)==name&&
                    name.EndsWith(mods?".jar":".zip",StringComparison.OrdinalIgnoreCase),"文件名或后缀无效。");
                string dest=Path.Combine(dir,name), file=Path.Combine(stage,name);Check(dest);Check(file);
                progress("正在核对 "+name,100*i/count);
                if(item!=null&&Same(dest,item))continue;
                Need(!mods||p.serverId==null||!ManagedMod(root,p,name),"该模组由服务器管理。请回到服务器同步或修复。");
                Need(!File.Exists(dest)&&!File.Exists(dest+".disabled")&&!File.Exists(file),"已有同名文件，请先处理 "+name);
                if(item==null){Regular(src,mods,p);File.Copy(src,file,false);}else Fetch(item,file,ct);
                Regular(file,mods,p,item!=null);staged.Add(file);
            }
            if(mods&&p.Fabric&&p.serverId!=null&&staged.Count>0){
                var known=Proof(root,p);
                var extra=Files(root,p,true).Where(f=>IsJar(f)&&!known.mods.ContainsKey(Path.GetFileName(f))).Concat(staged).ToList();
                foreach(var f in extra)Check(f);
                AuditPersonal(p.mc,known,known.mods.Keys.ToDictionary(k=>k,k=>Path.Combine(dir,k)),extra);
            }else if(online.Length>0&&p.Fabric){
                var audit=new ServerManifest.FabricAudit{Game=p.mc};
                foreach(var f in Files(root,p,true).Where(IsJar).Concat(staged)){
                    ct.ThrowIfCancellationRequested();Check(f);audit.Add(f,new Dictionary<string,object>());
                }
                audit.Finish();
            }
            ct.ThrowIfCancellationRequested();Game(root,p);
            foreach(var file in staged){
                string next=Path.Combine(dir,Path.GetFileName(file));File.Move(file,next);moves.Add(next);
            }
        }catch{
            foreach(var f in moves)try{File.Move(f,Path.Combine(stage,Path.GetFileName(f)));}catch{preserve=true;}
            if(preserve)throw new IOException("文件被占用，请检查版本目录中的 mods、resourcepacks 与 add- 暂存文件。");
            throw;
        }finally{if(!preserve)try{Directory.Delete(stage,true);}catch{}}
    }
}
}
