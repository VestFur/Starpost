using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Web.Script.Serialization;
namespace Starpost {
sealed partial class GameProfile { public string serverId {get;set;} }
static partial class Library {
    sealed class Receipt {
        public string address,name,digest;
        public Dictionary<string,Dictionary<string,object>> rules=new Dictionary<string,Dictionary<string,object>>();
        public Dictionary<string,string> mods=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
    }
    static byte[] Salt(GameProfile p){
        return Encoding.UTF8.GetBytes("Starpost.server.1/"+p.id+"/"+p.serverId+"/"+p.mc+"/"+p.loader);
    }
    static Receipt Proof(string root,GameProfile p){
        try{
            string file=Path.Combine(Folder(root,p.id),"server.bin");Check(file);
            if(new FileInfo(file).Length>262144)throw new IOException();
            var bytes=ProtectedData.Unprotect(File.ReadAllBytes(file),Salt(p),DataProtectionScope.CurrentUser);
            var r=new JavaScriptSerializer().Deserialize<Receipt>(Encoding.UTF8.GetString(bytes));
            r.mods=new Dictionary<string,string>(r.mods,StringComparer.OrdinalIgnoreCase);
            var serializer=new JavaScriptSerializer();
            foreach(var key in r.rules.Keys.ToArray())
                r.rules[key]=(Dictionary<string,object>)serializer.DeserializeObject(serializer.Serialize(r.rules[key]));
            if(r.mods.Count>128||r.mods.Keys.Any(f=>!ServerManifest.FileOk(f)))throw new IOException();
            return r;
        }catch{throw new InvalidDataException("未找到本机受管清单或校验不符，已暂停。请保留该版本并核对原目录。");}
    }
    internal static bool ManagedMod(string root,GameProfile p,string file){
        if(p.serverId==null)return false;
        try{return Proof(root,p).mods.ContainsKey(Path.GetFileName(file));}catch{return true;}
    }
    static void AuditPersonal(string mc,Receipt receipt,Dictionary<string,string> files,List<string> extras){
        if(extras.Count==0)return;
        Need(extras.Count<=128,"个人模组数量过多，请先拆分或归档。");
        var audit=new ServerManifest.FabricAudit{Game=mc};
        foreach(var x in files){
            Dictionary<string,object> declaration;
            if(!receipt.rules.TryGetValue(x.Key,out declaration))declaration=new Dictionary<string,object>();
            audit.Add(x.Value,declaration);
        }
        foreach(string f in extras)audit.Add(f,new Dictionary<string,object>{{"personal",true}});
        audit.Finish();
    }
    internal static void CheckManaged(string root,GameProfile p){
        if(p.serverId==null)return;
        var mods=Path.Combine(Game(root,p),"mods");
        var receipt=Proof(root,p);
        foreach(var entry in receipt.mods){
            string file=Path.Combine(mods,entry.Key);Check(file);
            Need(File.Exists(file)&&Digest(file,SHA512.Create())==entry.Value,"服务器受管文件缺失或改动，请先回该服核对。");
        }
        var extras=Directory.EnumerateFiles(mods).Where(f=>f.EndsWith(".jar",StringComparison.OrdinalIgnoreCase)&&!receipt.mods.ContainsKey(Path.GetFileName(f))).ToList();
        foreach(var file in extras)Check(file);
        AuditPersonal(p.mc,receipt,receipt.mods.Keys.ToDictionary(k=>k,k=>Path.Combine(mods,k)),extras);
    }
    internal static GameProfile ForServer(string root,string id,string mc,string loader){
        int unreadable;var found=List(root,out unreadable).Where(q=>q.serverId==id&&q.mc==mc&&q.loader==loader&&!q.archived).ToArray();
        Need(found.Length<=1,"本服有多个同版版本，请先归档不再使用的一份。");return found.FirstOrDefault();
    }
    // The caller commits after preferences and, if applicable, the signed feed commit.
    internal sealed class ServerChange:IDisposable {
        internal GameProfile Profile;
        internal string AddressNote="";
        internal bool Committed;
        internal Stack<Action> Undo=new Stack<Action>();
        internal FileStream Guard;
        public void Dispose(){
            bool ok=true;
            try{if(!Committed)while(Undo.Count>0){try{Undo.Pop()();}catch{ok=false;}}}
            finally{if(Guard!=null)Guard.Dispose();Guard=null;}
            Need(ok,"恢复遇到占用，先不要启动。旧文件保留在版本 history，请核对后恢复。");
        }
    }
    static byte[] ReadList(string file){
        Check(file);if(!File.Exists(file))return null;
        Need(new FileInfo(file).Length<=4194304,"多人游戏列表过大，未更改。");
        using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.None))
        using(var b=new BinaryReader(f)){Need(f.Length<=4194304,"多人游戏列表过大。");return b.ReadBytes((int)f.Length);}
    }
    static void Replace(ServerChange tx,string file,string next,string backup){
        Check(file);Check(next);Check(backup);
        if(File.Exists(file)){
            File.Replace(next,file,backup);
            tx.Undo.Push(()=>File.Replace(backup,file,next));
        }else{
            File.Move(next,file);tx.Undo.Push(()=>File.Move(file,next));
        }
    }
    internal static ServerChange StageServer(string root,ServerEntry server,ServerPack pack,string source,
        GameProfile before,bool register,CancellationToken ct){
        var tx=new ServerChange();
        try{
            var p=before??new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name=SuggestTitle(Titles(root),server.name),
                serverId=server.id,mc=pack.Minecraft,loader=pack.Loader};
            Need(!p.archived&&p.serverId==server.id&&p.mc==pack.Minecraft&&p.loader==pack.Loader,"游戏库版本与本服版本不匹配。");
            Validate(p);tx.Profile=p;
            var dir=Folder(root,p.id);Directory.CreateDirectory(Base(root));
            string mutex=Path.Combine(Base(root),"sync-"+server.id+".lock");Check(mutex);
            tx.Guard=new FileStream(mutex,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            var live=ForServer(root,p.serverId,p.mc,p.loader);
            Need(before==null?live==null:live!=null&&live.id==p.id,"游戏库已变化，请重新同步。");
            string epoch=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6);
            string stage=before==null?dir+".new":dir,game=Path.Combine(stage,"game"),mods=Path.Combine(game,"mods");
            string history=Path.Combine(stage,"history",epoch),temp=Path.Combine(history,"incoming");
            if(before==null){
                Need(!Directory.Exists(dir)&&!Directory.Exists(stage),"新版本路径被占用。");
                Check(mods);Directory.CreateDirectory(mods);Directory.CreateDirectory(Path.Combine(game,"resourcepacks"));
                Write(stage,p);
            }else RequireClosed(root,p);
            Check(mods);Check(temp);Need(!Directory.Exists(history),"备份路径被占用。");
            Directory.CreateDirectory(temp);Directory.CreateDirectory(mods);
            var old=before==null?new Receipt():Proof(root,p);
            var next=new Receipt{address=old.address,name=old.name,digest=pack.Digest};
            var incoming=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            var selected=(pack.Items??new PackItem[0]).Where(m=>m.Selected).ToArray();
            Need(selected.Length==pack.Count,"整合包文件数量与同步结果不符。");
            foreach(var m in selected){
                ct.ThrowIfCancellationRequested();
                Need(ServerManifest.FileOk(m.File)&&m.Sha512!=null&&m.Sha512.Length==128,"清单文件名或摘要缺失。");
                string src=Path.Combine(source,m.File);
                if(src.Length>245)src=Path.Combine(source,m.Sha512.Substring(0,24)+".jar");
                string file=Path.GetFileName(src),target=Path.Combine(mods,file);
                Check(src);Check(target);Check(target+".disabled");Need(!File.Exists(target+".disabled"),"与个人停用模组同名，请先在游戏库处理。");
                next.mods.Add(file,m.Sha512);incoming.Add(file,src);
                if(pack.Schema==4)next.rules.Add(file,new Dictionary<string,object>{{"fabricId",m.Project},{"provides",m.Provides??new string[0]},
                    {"conflicts",m.Conflicts??new string[0]},{"breaks",m.Breaks??new Dictionary<string,object>()}});
            }
            var extras=new List<string>();
            foreach(string f in Directory.EnumerateFileSystemEntries(mods)){
                Check(f);string file=Path.GetFileName(f);
                if(!file.EndsWith(".jar",StringComparison.OrdinalIgnoreCase)||old.mods.ContainsKey(file))continue;
                Need(!next.mods.ContainsKey(file),"与个人模组同名，未覆盖。请在游戏库先移出此文件。");
                extras.Add(f);
            }
            AuditPersonal(p.mc,next,incoming,extras);
            var unchanged=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var entry in old.mods){
                var f=Path.Combine(mods,entry.Key);Check(f);if(!File.Exists(f))continue;
                Need(Digest(f,SHA512.Create())==entry.Value,"游戏库受管文件已被修改，未覆盖。请备份并移出改动项后重新同步。");
                string hash;if(next.mods.TryGetValue(entry.Key,out hash)&&hash==entry.Value)unchanged.Add(entry.Key);
            }
            int index=0;
            foreach(var file in incoming.Keys.Where(x=>!unchanged.Contains(x)).ToArray()){
                ct.ThrowIfCancellationRequested();
                string copy=Path.Combine(temp,(index++).ToString()+".jar");Check(copy);
                File.Copy(incoming[file],copy,false);
                Need(Digest(copy,SHA512.Create())==next.mods[file],"入库前文件校验不符。");incoming[file]=copy;
            }
            string dat=Path.Combine(game,"servers.dat");byte[] was=null,after=null;
            if(register&&!String.IsNullOrEmpty(server.address)){
                was=ReadList(dat);bool own;
                after=ServerListFile.Merge(was,old.name,old.address,server.name,server.address,out own);
                next.address=own?server.address:null;next.name=own?server.name:null;
                tx.AddressNote=own?" · 多人列表已登记":" · 已有相同地址，保留原条目";
            }
            string receipt=Path.Combine(temp,"server.bin");
            File.WriteAllBytes(receipt,ProtectedData.Protect(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(next)),Salt(p),DataProtectionScope.CurrentUser));
            ct.ThrowIfCancellationRequested();
            if(before!=null)RequireClosed(root,p);
            foreach(var entry in old.mods){
                var f=Path.Combine(mods,entry.Key);
                if(!File.Exists(f)||unchanged.Contains(entry.Key))continue;
                Need(Digest(f,SHA512.Create())==entry.Value,"受管文件在同步时发生变化。");
                var b=Path.Combine(history,entry.Key);if(b.Length>=248)b=Path.Combine(history,entry.Value.Substring(0,24)+".jar");Check(b);File.Move(f,b);tx.Undo.Push(()=>File.Move(b,f));
            }
            foreach(var file in incoming.Keys.Where(x=>!unchanged.Contains(x))){
                var f=Path.Combine(mods,file);var tmp=incoming[file];File.Move(tmp,f);tx.Undo.Push(()=>File.Move(f,tmp));
            }
            if(after!=null&&(was==null||!was.SequenceEqual(after))){
                var tempList=Path.Combine(temp,"servers.dat");File.WriteAllBytes(tempList,after);
                var actual=ReadList(dat);Need(was==null?actual==null:actual!=null&&actual.SequenceEqual(was),"多人列表刚被修改，未覆盖，请退出游戏重试。");
                Replace(tx,dat,tempList,Path.Combine(history,"servers.dat"));
            }
            Replace(tx,Path.Combine(stage,"server.bin"),receipt,Path.Combine(history,"server.bin"));
            if(before==null){Directory.Move(stage,dir);tx.Undo.Push(()=>Directory.Move(dir,stage));}
            CheckManaged(root,p);return tx;
        }catch{tx.Dispose();throw;}
    }
}
}