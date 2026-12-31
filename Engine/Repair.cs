using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using System.Threading;
namespace Starpost {
public static partial class Engine {
    internal sealed class Review {
        internal string Binding;
        internal Dictionary<string,string> Modified=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        internal bool Required {get{return Modified.Count>0;}}
    }
    // The proof is scoped to this Windows user, release selection and set directory.
    // A preexisting or copied JAR is never claimed just because it has a matching name.
    static string Bind(Plan p){return "Starpost.ManagedJars.1\n"+p.Marker+"\n"+p.PackId;}
    static Dictionary<string,string> Known(Plan p){
        var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        try{
            string path=p.Marker+".owner";Plan.Ordinary(path);
            if(!File.Exists(path)||new FileInfo(path).Length>65536)return result;
            var raw=ProtectedData.Unprotect(File.ReadAllBytes(path),Encoding.UTF8.GetBytes(Bind(p)),DataProtectionScope.CurrentUser);
            var files=new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(Encoding.UTF8.GetString(raw));
            foreach(var m in p.Mods){
                string key=Path.GetFileName(m.FileName),digest;
                if(files.TryGetValue(key,out digest)&&digest==m.Hash)result[key]=digest;
            }
        }catch(CryptographicException){}catch(IOException){}catch(UnauthorizedAccessException){}
        return result;
    }
    static void RememberJars(Plan p){
        if(!p.Hosted||!p.Fabric)return;
        var files=Known(p);
        foreach(var m in p.Mods)if(m.Obtained&&m.Valid())files[Path.GetFileName(m.FileName)]=m.Hash;
        if(files.Count==0)return;
        var data=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(files));
        var proof=ProtectedData.Protect(data,Encoding.UTF8.GetBytes(Bind(p)),DataProtectionScope.CurrentUser);
        string path=p.Marker+".owner",next=path+"."+Guid.NewGuid().ToString("N").Substring(0,8);
        Plan.Ordinary(path);Plan.Ordinary(next);
        using(var s=new FileStream(next,FileMode.CreateNew,FileAccess.Write,FileShare.None))s.Write(proof,0,proof.Length);
        WriteAtomic(next,path);
    }
    static Review Inspect(Plan p){
        var review=new Review{Binding=Bind(p)};
        if(!p.Hosted||!p.Fabric)return review;
        var ledger=Known(p);
        foreach(var item in p.Mods){
            Plan.Ordinary(item.FileName);
            if(!File.Exists(item.FileName)||item.Valid())continue;
            var name=Path.GetFileName(item.FileName);
            Need(ledger.ContainsKey(name),"同名文件没有本版安装凭据："+name+"。请先备份并移出，未覆盖。");
            Need(new FileInfo(item.FileName).Length<=536870912,"被修改文件过大，请手动备份移出。");
            using(var stream=File.OpenRead(item.FileName))review.Modified.Add(name,Digest(stream,64));
        }
        return review;
    }
    internal static Review InspectRepairs(string root,string id,ServerPack pack){
        var p=ServerPlan(root,id,pack,false,true);
        if(p.Fabric)p.FabricProfile();
        return Inspect(p);
    }
    static void ApplyReview(Plan p){
        if(p.Repair==null||!p.Repair.Required)return;
        var now=Inspect(p);
        Need(now.Binding==p.Repair.Binding&&now.Modified.Count==p.Repair.Modified.Count&&
             now.Modified.All(e=>p.Repair.Modified.ContainsKey(e.Key)&&p.Repair.Modified[e.Key]==e.Value),
             "选择或本地文件在确认后发生变化，请重新核对。");
        foreach(var m in p.Mods){
            string seen;
            if(now.Modified.TryGetValue(Path.GetFileName(m.FileName),out seen))m.Before=seen;
        }
    }
    static void SaveOriginal(Item m,string next){
        Need(m.Backup!=null&&m.Before!=null&&File.Exists(m.FileName),"本机原件有变化，请重新核对。");
        Plan.Ordinary(m.FileName);Plan.Ordinary(m.Backup);
        string label=DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6);
        string folder=Path.Combine(m.Backup,label);
        string output=Path.Combine(folder,Path.GetFileName(m.FileName));
        Need(!Directory.Exists(folder)&&output.Length<255,"备份目录过长或冲突，请先备份移出。");
        using(var stream=new FileStream(m.FileName,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
            Need(Digest(stream,64)==m.Before,"修复前原文件发生变化，请重新核对。");
            Directory.CreateDirectory(folder);Plan.Ordinary(output);
            File.Replace(next,m.FileName,output,false);
        }
        Need(Good(output,0,m.Before),"备份摘要有变化。请在本服 local-changes 目录检查保留的原件。");
    }
    internal static void OpenRepairFolder(string root,string id){
        Need(System.Text.RegularExpressions.Regex.IsMatch(id??"",@"\A[a-f0-9]{32}\z"),"服务器编号不符。");
        string folder=Child(root,"servers/"+id+"/local-changes");Plan.Ordinary(folder);
        Need(Directory.Exists(folder),"没有修复备份。");
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder){UseShellExecute=true});
    }
    static bool SideNote(string file){
        var suffix=Path.GetExtension(file).ToLowerInvariant();
        if(!File.Exists(file)||(suffix!=".txt"&&suffix!=".md"))return false;
        Plan.Ordinary(file);return true;
    }
}
}
