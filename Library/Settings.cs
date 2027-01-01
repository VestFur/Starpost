using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
namespace Starpost {
static partial class Library {
    internal static GameProfile SettingsFor(string root,string id){return Read(Folder(root,id));}
    internal static void Configure(string root,GameProfile old,GameProfile change){
        RequireClosed(root,old);
        Need(!old.archived&&old.id==change.id&&old.serverId==change.serverId,"请重新选择活动的版本。");
        bool version=old.mc!=change.mc||old.Runtime!=change.Runtime||old.external!=change.external||old.handoff!=change.handoff;
        if(version){
            Need(old.serverId==null,"受管版本版本跟随服务器清单。");
            string saves=Path.Combine(Game(root,old),"saves");Check(saves);
            Need(!Directory.Exists(saves)||!Directory.EnumerateFileSystemEntries(saves).Any(),"版本已有存档。请另存副本并取消复制世界，再改版本。");
            Need(change.Mods||!Files(root,old,true).Any(IsJar),"切到原版前须停用所有模组。");
            if(old.mc!=change.mc){change.java=null;change.javaPin=null;}
        }
        Validate(change);CheckTitle(root,change,old);
        Write(Folder(root,old.id),change);
    }
    static readonly Regex ProtectedName=new Regex(@"account|token|session|secret|credential|profilekey|password|oauth|private|authlib|login|cookie|apikey|\.key\b",RegexOptions.IgnoreCase);
    static readonly Regex ProtectedText=new Regex(@"(?im)\b(?:access[_-]?token|refresh[_-]?token|session[_-]?id|bearer|authorization|password|passwd|secret|api[_-]?key|credential|cookie|private[_-]?key)\b|-----BEGIN [^-]*KEY-----");
    internal static string[] ConfigNames(string root,GameProfile p){
        var game=Game(root,p);
        var names=new List<string>{"options.txt"};
        var queue=new Queue<string>();queue.Enqueue("config");
        int budget=3000;
        while(queue.Count>0){
            var sub=queue.Dequeue();string dir=Path.Combine(game,sub);Check(dir);
            if(!Directory.Exists(dir))continue;
            foreach(var file in Directory.EnumerateFileSystemEntries(dir)){
                Need(--budget>=0,"设置目录内容过多，请直接打开版本目录。");
                string name=Path.GetFileName(file),relative=Path.Combine(sub,name);
                if(name.StartsWith(".")||ProtectedName.IsMatch(relative)||file.Length>=244)continue;
                var a=File.GetAttributes(file);
                if((a&(FileAttributes.ReparsePoint|FileAttributes.Hidden|FileAttributes.System))!=0)continue;
                if((a&FileAttributes.Directory)!=0){if(sub.Count(c=>c=='\\')<4)queue.Enqueue(relative);continue;}
                if(Regex.IsMatch(name,@"\.(?:cfg|toml|json5?|txt|properties|ya?ml|ini)$",RegexOptions.IgnoreCase)&&new FileInfo(file).Length<=262144)names.Add(relative);
            }
        }
        return names.OrderBy(x=>x=="options.txt"?"":x,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    internal sealed class Document {
        public string Name,Text,Stamp,Newline;
        public bool Bom;
    }
    static string FileAt(string root,GameProfile p,string name){
        Need(ConfigNames(root,p).Contains(name,StringComparer.Ordinal),"请重新选择已有设置文件。");
        var target=Path.Combine(Game(root,p),name);Check(target);return target;
    }
    static string BackupFolder(string root,GameProfile p,string name){
        var data=Encoding.UTF8.GetBytes(name);
        using(var sha=SHA256.Create()){
            string code=BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").Substring(0,24);
            var result=Path.Combine(Folder(root,p.id),"settings-backup",code);Check(result);return result;
        }
    }
    internal static string[] ConfigHistory(string root,GameProfile p,string name){
        FileAt(root,p,name);var d=BackupFolder(root,p,name);
        return Directory.Exists(d)?Directory.EnumerateFiles(d,"*.bak").Select(Path.GetFileName)
            .Where(s=>Regex.IsMatch(s,@"\A\d{8}-\d{6}-[a-f0-9]{8}\.bak\z")).OrderByDescending(x=>x).ToArray():new string[0];
    }
    internal static Document ReadConfig(string root,GameProfile p,string name,string backup=null){
        var file=FileAt(root,p,name);
        if(backup!=null){
            Need(ConfigHistory(root,p,name).Contains(backup),"备份记录已改变。");
            file=Path.Combine(BackupFolder(root,p,name),backup);Check(file);
        }
        if(!File.Exists(file)&&name=="options.txt"&&backup==null)return new Document{Name=name,Text="",Newline="\r\n"};
        Need(new FileInfo(file).Length<=262144,"仅编辑 256 KiB 以内的文本设置。");
        var raw=File.ReadAllBytes(file);
        bool bom=raw.Length>=3&&raw[0]==239&&raw[1]==187&&raw[2]==191;
        var text=new UTF8Encoding(false,true).GetString(raw,bom?3:0,raw.Length-(bom?3:0));
        Need(!text.Contains('\0')&&!ProtectedText.IsMatch(text),"可能含账号或敏感信息，未在启动器中打开。");
        using(var sha=SHA256.Create())return new Document{Name=name,Text=text,Stamp=Convert.ToBase64String(sha.ComputeHash(raw)),Bom=bom,Newline=text.Contains("\r\n")?"\r\n":"\n"};
    }
    internal static string SaveConfig(string root,GameProfile p,Document snapshot,string text,bool backupOnly){
        RequireClosed(root,p);Need(!p.archived,"归档前请先恢复。");
        string file=FileAt(root,p,snapshot.Name);
        var previous=ReadConfig(root,p,snapshot.Name);
        Need(previous.Stamp==snapshot.Stamp,"文件已被其他程序更改，请重新打开。");
        var folder=BackupFolder(root,p,snapshot.Name);
        string backup=Path.Combine(folder,DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".bak");Check(backup);
        Directory.CreateDirectory(folder);
        if(backupOnly){
            Need(previous.Stamp!=null,"请先保存，再备份。");
            File.Copy(file,backup,false);return folder;
        }
        Need(!text.Contains('\0')&&!ProtectedText.IsMatch(text)&&Encoding.UTF8.GetByteCount(text)<=262141,"内容过大或涉及敏感字段，未保存。");
        var temp=Path.Combine(Path.GetDirectoryName(file),".edit-"+Guid.NewGuid().ToString("N").Substring(0,12));Check(temp);
        try{
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))
            using(var writer=new StreamWriter(output,new UTF8Encoding(previous.Bom,true)))
                writer.Write(text.Replace("\r\n","\n").Replace("\r","\n").Replace("\n",previous.Newline));
            Need(ReadConfig(root,p,snapshot.Name).Stamp==snapshot.Stamp,"文件已被修改，请重新打开。");
            if(previous.Stamp==null)File.Move(temp,file);else File.Replace(temp,file,backup);
        }finally{if(File.Exists(temp))File.Delete(temp);}
        return folder;
    }
}
}
