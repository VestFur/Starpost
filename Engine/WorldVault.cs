using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using IO=System.IO.Path;
namespace Starpost {
internal sealed class WorldBackup { internal string Name,World,File,Created; internal long Bytes; internal string Display{get{return World+"   ·   "+Created+"   ·   "+(Bytes/1048576.0).ToString("0.0")+" MiB";}} }
internal static class WorldVault {
    static readonly Regex Reserved=new Regex(@"\A(?:con|prn|aux|nul|clock\$|conin\$|conout\$|com[0-9¹²³]|lpt[0-9¹²³])\s*(?:\.|\z)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly string[] LocalData={"level.dat","level.dat_old","session.lock","region","DIM-1","DIM1","data","datapacks","dimensions","entities","poi","playerdata","stats","advancements","generated"};
    internal static string[] Worlds(string root,GameProfile p){
        var saves=IO.Combine(Library.Game(root,p),"saves");
        if(!Directory.Exists(saves))return new string[0];
        return Directory.EnumerateDirectories(saves).Select(IO.GetFileName).Where(ValidName).OrderBy(x=>x,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    internal static bool ValidName(string name){
        return !String.IsNullOrEmpty(name)&&name.Length<=80&&SafeSegment(name)&&name[0]!='.';
    }
    static bool SafeSegment(string segment){
        if(String.IsNullOrEmpty(segment)||segment.Length>155||segment=="."||segment=="..")return false;
        if(segment.Trim()!=segment||segment.EndsWith(".")||Reserved.IsMatch(segment))return false;
        foreach(char c in segment)if(c<32||c==127||c=='/'||c=='\\'||c==':'||c=='*'||c=='?'||c=='"'||c=='<'||c=='>'||c=='|')return false;
        return true;
    }
    static string BackupDir(string root,GameProfile p){
        var dir=IO.Combine(Library.Folder(root,p.id),"world-backups");Library.Check(dir);Directory.CreateDirectory(dir);return dir;
    }
    internal static WorldBackup[] ListBackups(string root,GameProfile p){
        var list=new List<WorldBackup>();var dir=BackupDir(root,p);
        foreach(var file in Directory.EnumerateFiles(dir,"*.zip").OrderByDescending(File.GetLastWriteTimeUtc)){
            try{
                Library.Check(file);var name=IO.GetFileNameWithoutExtension(file);var meta=ReadManifest(file);
                string world=meta==null?"":meta["world"] as string;if(!ValidName(world)){int cut=name.LastIndexOf('-');world=cut>0?name.Substring(0,cut):name;}
                if(!ValidName(world))continue;
                list.Add(new WorldBackup{World=world,Name=meta==null?name:meta["name"] as string,File=file,Created=meta==null?File.GetLastWriteTimeUtc(file).ToString("yyyy-MM-dd HH:mm"):meta["created"] as string,Bytes=meta==null?new FileInfo(file).Length:Convert.ToInt64(meta["sourceBytes"])});
            }catch{}
        }
        return list.ToArray();
    }
    static Dictionary<string,object> ReadManifest(string zip){
        try{using(var z=ZipFile.OpenRead(zip)){var e=z.GetEntry("starpost-backup.json");if(e==null||e.Length>65536)return null;using(var sr=new StreamReader(e.Open()))return new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(sr.ReadToEnd());}}catch{return null;}
    }
    static void CopyStream(Stream input,Stream output,long limit,Action<long> step,CancellationToken ct){
        var buffer=new byte[131072];int n;long total=0;
        while((n=input.Read(buffer,0,buffer.Length))>0){
            ct.ThrowIfCancellationRequested();total+=n;if(total>limit)throw new InvalidDataException("世界数据超过本次备份上限。");output.Write(buffer,0,n);if(step!=null)step(total);
        }
    }
    static List<KeyValuePair<string,string>> SafeFiles(string source,CancellationToken ct){
        string root=IO.GetFullPath(source).TrimEnd('\\');
        Library.Check(root);
        var files=new List<KeyValuePair<string,string>>();
        long bytes=0;var pending=new Stack<string>();pending.Push(root);
        while(pending.Count>0){
            string dir=pending.Pop();
            foreach(var entry in new DirectoryInfo(dir).EnumerateFileSystemInfos()){
                ct.ThrowIfCancellationRequested();
                Library.Check(entry.FullName);
                if((entry.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("世界目录含有重解析点，已停止。");
                if((entry.Attributes&FileAttributes.Directory)!=0){pending.Push(entry.FullName);continue;}
                string rel=entry.FullName.Substring(root.Length+1).Replace('\\','/');
                if(rel=="session.lock")continue;
                bytes+=((FileInfo)entry).Length;
                if(bytes>32212254720L||files.Count>=500000)throw new InvalidDataException("世界超过 30 GiB 或文件数过多，请使用外部归档工具。");
                files.Add(new KeyValuePair<string,string>(entry.FullName,rel));
            }
        }
        return files;
    }
    internal static WorldBackup Backup(string root,GameProfile p,string world,string label,Action<string,int> progress,CancellationToken ct){
        if(!ValidName(world))throw new InvalidDataException("请选择有效的世界名称。");
        Library.RequireClosed(root,p);
        var saves=IO.Combine(Library.Game(root,p),"saves");Library.Check(saves);var source=IO.Combine(saves,world);Library.Check(source);
        if(!Directory.Exists(source)||!File.Exists(IO.Combine(source,"level.dat")))throw new InvalidDataException("未找到含 level.dat 的单人世界。");
        var files=SafeFiles(source,ct);
        long sourceBytes=files.Sum(pair=>new FileInfo(pair.Key).Length);
        var dir=BackupDir(root,p);var stamp=DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff");
        string clean=String.IsNullOrWhiteSpace(label)?"":label.Trim();if(clean.Length>24)clean=clean.Substring(0,24);
        string baseName=world+"-"+stamp+(clean.Length>0?"-"+CleanLabel(clean):"");
        var file=IO.Combine(dir,baseName+".zip");Library.Check(file);if(File.Exists(file))throw new InvalidDataException("同名备份已存在，请稍后重试。");
        var temp=file+".part";
        try{
            using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))using(var zip=new ZipArchive(fs,ZipArchiveMode.Create)){
                var manifest=zip.CreateEntry("starpost-backup.json",CompressionLevel.Optimal);
                var meta=new Dictionary<string,object>{{ "schema",1 },{ "world",world },{ "name",baseName },{ "created",DateTime.Now.ToString("yyyy-MM-dd HH:mm") },{ "sourceBytes",sourceBytes },{ "files",files.Count }};
                using(var w=new StreamWriter(manifest.Open(),new UTF8Encoding(false)))w.Write(new JavaScriptSerializer().Serialize(meta));
                long done=0;int index=0;
                foreach(var pair in files){
                    ct.ThrowIfCancellationRequested();index++;
                    if(progress!=null)progress("正在归档 "+pair.Value,sourceBytes==0?0:(int)Math.Min(99,done*100/sourceBytes));
                    var entry=zip.CreateEntry(pair.Value,CompressionLevel.Optimal);
                    long before=done;
                    using(var input=File.Open(pair.Key,FileMode.Open,FileAccess.Read,FileShare.Read))using(var output=entry.Open())
                        CopyStream(input,output,1073741824L,n=>{done=before+n;if(progress!=null)progress("正在归档 "+pair.Value,sourceBytes==0?0:(int)Math.Min(99,done*100/sourceBytes));},ct);
                }
            }
            Library.Check(file);File.Move(temp,file);
            return new WorldBackup{World=world,Name=baseName,File=file,Created=DateTime.Now.ToString("yyyy-MM-dd HH:mm"),Bytes=sourceBytes};
        }catch{try{File.Delete(temp);}catch{}throw;}
    }
    static string CleanLabel(string label){
        var sb=new StringBuilder();foreach(char c in label)if(Char.IsLetterOrDigit(c)||c=='-'||c=='_')sb.Append(c);return sb.Length==0?"backup":sb.ToString();
    }
    internal static string Restore(string root,GameProfile p,string zip,string world,Action<string,int> progress,CancellationToken ct,bool copyOnly=false){
        if(!ValidName(world))throw new InvalidDataException("请填写有效的世界目录名。");
        Library.RequireClosed(root,p);Library.Check(zip);
        if(!File.Exists(zip))throw new InvalidDataException("备份文件不存在。");
        var game=Library.Game(root,p);var saves=IO.Combine(game,"saves");Library.Check(saves);Directory.CreateDirectory(saves);
        string savesFull=IO.GetFullPath(saves).TrimEnd(IO.DirectorySeparatorChar)+IO.DirectorySeparatorChar;
        var dest=IO.GetFullPath(IO.Combine(saves,world));Library.Check(dest);
        if(!dest.StartsWith(savesFull,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("世界目录超出存档目录。");
        var stage=IO.Combine(Library.Folder(root,p.id),"restore-"+Guid.NewGuid().ToString("N").Substring(0,12));Library.Check(stage);Directory.CreateDirectory(stage);
        string stageRoot=IO.GetFullPath(stage).TrimEnd(IO.DirectorySeparatorChar)+IO.DirectorySeparatorChar;
        string aside=null;
        try{
            using(var archive=ZipFile.OpenRead(zip)){
                if(archive.Entries.Count>200000)throw new InvalidDataException("归档条目过多，未恢复。");
                long declared=0;
                foreach(var e in archive.Entries){
                    if(e.FullName.Replace('\\','/')=="starpost-backup.json")continue;
                    long len=e.Length<0?0:e.Length;
                    if(len>32212254720L-declared)throw new InvalidDataException("解压后超过 30 GiB，已停止。");
                    declared+=len;
                }
                long total=0;bool hasLevel=false;
                foreach(var e in archive.Entries){
                    ct.ThrowIfCancellationRequested();var rel=e.FullName.Replace('\\','/');
                    if(rel=="starpost-backup.json")continue;
                    if(rel.Length==0||rel.EndsWith("/")){string dir=rel.EndsWith("/")?rel.Substring(0,rel.Length-1):rel;if(dir.Length>0)CheckRelative(dir);continue;}
                    CheckRelative(rel);if(rel=="level.dat")hasLevel=true;
                    total+=e.Length;if(total>32212254720L)throw new InvalidDataException("解压后超过 30 GiB，已停止。");
                    var target=IO.GetFullPath(IO.Combine(stage,rel.Replace('/',IO.DirectorySeparatorChar)));
                    if(!target.StartsWith(stageRoot,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("归档路径超出恢复目录。");
                    Library.Check(target);Directory.CreateDirectory(IO.GetDirectoryName(target));
                    long before=total-e.Length;
                    if(progress!=null)progress("正在恢复 "+rel,declared==0?50:(int)Math.Min(99,1+before*98/declared));
                    using(var input=e.Open())using(var output=new FileStream(target,FileMode.CreateNew,FileAccess.Write))CopyStream(input,output,e.Length,null,ct);
                    if(progress!=null)progress("正在恢复 "+rel,declared==0?99:(int)Math.Min(99,1+total*98/declared));
                }
                if(!hasLevel)throw new InvalidDataException("备份不含 level.dat，未恢复。");
            }
            ct.ThrowIfCancellationRequested();
            if(copyOnly&&(File.Exists(dest)||Directory.Exists(dest)))throw new IOException("恢复目标已存在。");
            if(!copyOnly&&Directory.Exists(dest)){aside=dest+".before-restore-"+DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");Library.Check(aside);Directory.Move(dest,aside);}
            Directory.Move(stage,dest);stage=null;
            if(aside!=null)try{Directory.Delete(aside,true);}catch{aside=null;}
            if(progress!=null)progress("世界已恢复",100);return dest;
        }catch{
            if(!Directory.Exists(dest)&&aside!=null&&Directory.Exists(aside))try{Directory.Move(aside,dest);}catch{}
            throw;
        }finally{if(stage!=null&&Directory.Exists(stage))try{Directory.Delete(stage,true);}catch{}}
    }
    static void CheckRelative(string rel){
        if(String.IsNullOrEmpty(rel)||rel.StartsWith("/")||rel.IndexOf(':')>=0||rel.IndexOf('\\')>=0||rel.IndexOf('\0')>=0)throw new InvalidDataException("归档路径不安全。");
        foreach(var seg in rel.Split('/'))if(!SafeSegment(seg))throw new InvalidDataException("归档含不安全路径，未恢复。");
    }
    internal static string Export(string root,GameProfile p,string world,string target,Action<string,int> progress,CancellationToken ct){
        if(!ValidName(world))throw new InvalidDataException("请选择有效的单人世界。");
        Library.RequireClosed(root,p);Library.Check(target);if(File.Exists(target))throw new InvalidDataException("导出位置已有同名文件。");
        var saves=IO.Combine(Library.Game(root,p),"saves");var source=IO.Combine(saves,world);
        if(!Directory.Exists(source)||!File.Exists(IO.Combine(source,"level.dat")))throw new InvalidDataException("请选择有效的单人世界。");
        string fullSource=IO.GetFullPath(source).TrimEnd('\\'),fullTarget=IO.GetFullPath(target);
        if(fullTarget.StartsWith(fullSource+"\\",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("导出位置不能位于世界目录内。");
        var files=SafeFiles(source,ct);
        long total=files.Sum(pair=>new FileInfo(pair.Key).Length);long done=0;
        string temp=target+".part-"+Guid.NewGuid().ToString("N");Library.Check(temp);
        try{
            using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write))using(var zip=new ZipArchive(fs,ZipArchiveMode.Create)){
                foreach(var pair in files){ct.ThrowIfCancellationRequested();Library.Check(pair.Key);
                    var e=zip.CreateEntry(pair.Value,CompressionLevel.Optimal);using(var i=File.OpenRead(pair.Key))using(var o=e.Open())CopyStream(i,o,1073741824L,null,ct);done++;if(progress!=null)progress("正在导出 "+pair.Value,total==0?100:(int)(done*100/files.Count));}
            }
            Library.Check(target);File.Move(temp,target);
            return target;
        }catch{try{File.Delete(temp);}catch{}throw;}
    }
}
}
