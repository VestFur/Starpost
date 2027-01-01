using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Starpost {
internal sealed class StorageMoveResult {
    public string Target;
    public string Source;
    public long Files,Bytes;
    public List<string> LeftBehind=new List<string>();
    internal bool Committed;
    internal bool Finished;
    internal bool KeepLauncherState;
    internal Dictionary<string,string> Snapshot;
    internal List<KeyValuePair<string,bool>> Tops;
}
internal static class StorageMover {
    static readonly HashSet<string> LauncherOnly=new HashSet<string>(StringComparer.OrdinalIgnoreCase){
        "auth","authlib","station-feed","launcher-v22.json","launcher-v22.json.new","local-characters-v1.txt","installer.lock"
    };
    sealed class ScanState {
        internal readonly Dictionary<string,string> Snapshot=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        internal readonly List<string> Dirs=new List<string>();
        internal readonly List<KeyValuePair<string,long>> Files=new List<KeyValuePair<string,long>>();
        internal readonly List<KeyValuePair<string,bool>> Tops=new List<KeyValuePair<string,bool>>();
        internal long Total;
    }
    static void CheckPath(string path,string label){
        if(String.IsNullOrEmpty(path)||!Regex.IsMatch(path,@"\A[a-zA-Z]:\\")||path.IndexOfAny(new[]{';','"','*','?'})>=0||path.Length>120)
            throw new InvalidDataException(label+"需为不超过 120 个字符的本机固定磁盘路径。");
        string full=Path.GetFullPath(path).TrimEnd('\\');
        if(full.Length<=3||full.IndexOfAny(new[]{';','"','*','?'})>=0)throw new InvalidDataException(label+"不可使用磁盘根目录。");
        if(new DriveInfo(Path.GetPathRoot(full)).DriveType!=DriveType.Fixed)throw new InvalidDataException(label+"必须位于本机固定磁盘。");
        if(Encoding.Default.GetString(Encoding.Default.GetBytes(full))!=full)throw new InvalidDataException(label+"包含系统无法识别的字符，请选择更短的英文路径。");
    }
    static bool Inside(string child,string parent){
        string a=Path.GetFullPath(child).TrimEnd('\\')+"\\",b=Path.GetFullPath(parent).TrimEnd('\\')+"\\";
        return a.StartsWith(b,StringComparison.OrdinalIgnoreCase);
    }
    static void NoLinks(string path){
        for(string f=Path.GetFullPath(path);f!=null;f=Path.GetDirectoryName(f)){
            FileAttributes a;
            try{a=File.GetAttributes(f);}catch(FileNotFoundException){continue;}catch(DirectoryNotFoundException){continue;}
            if((a&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("迁移路径中不能包含符号链接或目录联接。");
        }
    }
    static bool References(string command,string path){
        if(String.IsNullOrEmpty(command))return false;
        string slash=path.Replace('\\','/');
        return command.IndexOf(path,StringComparison.OrdinalIgnoreCase)>=0||command.IndexOf(slash,StringComparison.OrdinalIgnoreCase)>=0;
    }
    static void EnsureNotInUse(string src){
        try{
            using(var searcher=new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE Name='java.exe' OR Name='javaw.exe'")){
                using(var items=searcher.Get()){
                    foreach(ManagementObject item in items){
                        try{
                            string cmd=item["CommandLine"] as string;
                            if(References(cmd,src))throw new InvalidDataException("检测到正在运行的游戏版本正在使用原数据目录，请先退出所有游戏再迁移。");
                        }finally{item.Dispose();}
                    }
                }
            }
        }catch(ManagementException){throw new InvalidDataException("未能核对运行中的游戏版本，请稍后重试。");}
        catch(UnauthorizedAccessException){throw new InvalidDataException("未能核对运行中的游戏版本，请稍后重试。");}
    }
    static void CheckLock(string file){
        try{using(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.None)){}}
        catch(IOException){throw new InvalidDataException("检测到世界正在被游戏使用，请先退出游戏再迁移。");}
        catch(UnauthorizedAccessException){throw new InvalidDataException("世界文件被占用，请先退出游戏再迁移。");}
    }
    static string Signature(FileSystemInfo item){
        if((item.Attributes&FileAttributes.Directory)!=0)return "D";
        var fi=(FileInfo)item;return "F|"+fi.Length+"|"+fi.LastWriteTimeUtc.Ticks;
    }
    static void AddItem(ScanState st,string itemPath,FileSystemInfo item,string rel,bool isDir){
        if((item.Attributes&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("原目录含有符号链接或目录联接，请先移出："+item.Name);
        string key=rel.Replace('\\','/');
        if(isDir){
            st.Dirs.Add(rel);st.Snapshot[key]="D";return;
        }
        if(String.Equals(item.Name,"session.lock",StringComparison.OrdinalIgnoreCase))CheckLock(itemPath);
        long len=((FileInfo)item).Length;
        st.Files.Add(new KeyValuePair<string,long>(rel,len));st.Snapshot[key]=Signature(item);st.Total+=len;
    }
    static void Walk(ScanState st,string dir,string prefix){
        foreach(var item in new DirectoryInfo(dir).EnumerateFileSystemInfos()){
            string rel=prefix+item.Name;
            bool isDir=(item.Attributes&FileAttributes.Directory)!=0;
            AddItem(st,item.FullName,item,rel,isDir);
            if(st.Files.Count>1000000)throw new InvalidDataException("文件数量超过 100 万，请先清理缓存后再迁移。");
            if(isDir)Walk(st,item.FullName,rel+"\\");
        }
    }
    static ScanState Scan(string src,bool keep){
        var st=new ScanState();
        foreach(var item in new DirectoryInfo(src).EnumerateFileSystemInfos()){
            if(keep&&LauncherOnly.Contains(item.Name))continue;
            bool isDir=(item.Attributes&FileAttributes.Directory)!=0;
            st.Tops.Add(new KeyValuePair<string,bool>(item.Name,isDir));
            AddItem(st,item.FullName,item,item.Name,isDir);
            if(st.Files.Count>1000000)throw new InvalidDataException("文件数量超过 100 万，请先清理缓存后再迁移。");
            if(isDir)Walk(st,item.FullName,item.Name+"\\");
        }
        return st;
    }
    static bool SameSnapshot(Dictionary<string,string> a,Dictionary<string,string> b){
        if(a.Count!=b.Count)return false;
        foreach(var pair in a){string v;if(!b.TryGetValue(pair.Key,out v)||v!=pair.Value)return false;}
        return true;
    }
    static string HashFile(string file,Action<long> tick,CancellationToken ct){
        using(var sha=SHA256.Create())using(var s=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read,1048576,FileOptions.SequentialScan)){
            var buf=new byte[1048576];int n;
            while((n=s.Read(buf,0,buf.Length))>0){
                ct.ThrowIfCancellationRequested();sha.TransformBlock(buf,0,n,null,0);if(tick!=null)tick(n);
            }
            sha.TransformFinalBlock(new byte[0],0,0);return BitConverter.ToString(sha.Hash).Replace("-","");
        }
    }
    public static StorageMoveResult Migrate(string source,string target,bool keepLauncherState,Action<long,long,string> progress,CancellationToken ct){
        CheckPath(source,"原数据目录");CheckPath(target,"新数据目录");
        string src=Path.GetFullPath(source).TrimEnd('\\'),dst=Path.GetFullPath(target).TrimEnd('\\');
        if(String.Equals(src,dst,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("新旧目录相同，无需迁移。");
        if(!Directory.Exists(src))throw new DirectoryNotFoundException("原游戏数据目录不存在。");
        if(Inside(dst,src)||Inside(src,dst))throw new InvalidDataException("新旧目录不能互相包含，请选择独立位置。");
        NoLinks(src);NoLinks(dst);
        EnsureNotInUse(src);
        bool targetExists=Directory.Exists(dst);
        if(targetExists&&Directory.EnumerateFileSystemEntries(dst).Any())throw new InvalidDataException("目标目录已有文件，请选择一个空目录。");
        if(File.Exists(dst))throw new InvalidDataException("目标位置已被文件占用。");
        var st=Scan(src,keepLauncherState);
        var files=st.Files;long total=st.Total;
        if(files.Count>1000000)throw new InvalidDataException("文件数量超过 100 万，请先清理缓存后再迁移。");
        if(files.Count==0)throw new InvalidDataException("原目录没有可迁移的游戏数据。");
        if(new DriveInfo(Path.GetPathRoot(dst)).AvailableFreeSpace<total)throw new InvalidDataException("目标磁盘可用空间不足，至少需要 "+((total+1048575)/1048576)+" MiB。");
        string stage=dst+".starpost-staging-"+Guid.NewGuid().ToString("N").Substring(0,8);
        long copied=0;
        try{
            Directory.CreateDirectory(stage);
            foreach(var dir in st.Dirs)Directory.CreateDirectory(Path.Combine(stage,dir));
            foreach(var pair in files){
                ct.ThrowIfCancellationRequested();
                string from=Path.Combine(src,pair.Key),to=Path.Combine(stage,pair.Key);
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                string sourceHash=null;long baseDone=copied;
                using(var hash=SHA256.Create())using(var input=new FileStream(from,FileMode.Open,FileAccess.Read,FileShare.Read,1048576,FileOptions.SequentialScan))using(var output=new FileStream(to,FileMode.CreateNew,FileAccess.Write,FileShare.None,1048576,FileOptions.SequentialScan)){
                    var buf=new byte[1048576];int n;
                    while((n=input.Read(buf,0,buf.Length))>0){
                        ct.ThrowIfCancellationRequested();hash.TransformBlock(buf,0,n,null,0);output.Write(buf,0,n);copied+=n;
                        if(progress!=null)progress(copied,total,pair.Key);
                    }
                    output.Flush(true);hash.TransformFinalBlock(new byte[0],0,0);sourceHash=BitConverter.ToString(hash.Hash).Replace("-","");
                }
                if(new FileInfo(to).Length!=pair.Value)throw new IOException("复制后文件长度不符："+pair.Key);
                long guard=0;string destHash=HashFile(to,n=>{guard+=n;if(progress!=null)progress(Math.Min(total,copied)+guard,Math.Max(total,copied+guard),pair.Key);},ct);
                if(destHash!=sourceHash)throw new IOException("复制后摘要校验不符："+pair.Key);
                File.SetLastWriteTimeUtc(to,new FileInfo(from).LastWriteTimeUtc);
                copied=baseDone+pair.Value;
            }
            ct.ThrowIfCancellationRequested();
            if(targetExists)Directory.Delete(dst);
            Directory.Move(stage,dst);
            return new StorageMoveResult{Source=src,Target=dst,Files=files.Count,Bytes=total,Committed=true,KeepLauncherState=keepLauncherState,Snapshot=st.Snapshot,Tops=st.Tops};
        }catch{
            try{if(Directory.Exists(stage))Directory.Delete(stage,true);}catch{}
            throw;
        }
    }
    public static void Rollback(StorageMoveResult result){
        if(result==null||String.IsNullOrEmpty(result.Target))return;
        CheckPath(result.Target,"新数据目录");
        if(result.Finished)throw new InvalidDataException("迁移已结束，不能回滚新目录。");
        if(!result.Committed)return;
        if(Directory.Exists(result.Target))Directory.Delete(result.Target,true);
        result.Committed=false;result.Finished=true;
    }
    public static void CleanupSource(StorageMoveResult result){
        if(result==null||String.IsNullOrEmpty(result.Source))throw new InvalidDataException("缺少迁移记录。");
        if(result.Finished)return;
        if(!result.Committed||String.IsNullOrEmpty(result.Target)||!Directory.Exists(result.Target))throw new InvalidDataException("迁移尚未提交或已回滚，原目录保持不动。");
        string src=Path.GetFullPath(result.Source).TrimEnd('\\');
        CheckPath(src,"原数据目录");
        result.Committed=false;result.Finished=true;
        result.LeftBehind.Clear();
        if(!Directory.Exists(src))return;
        EnsureNotInUse(src);
        ScanState now;
        try{now=Scan(src,result.KeepLauncherState);}catch(InvalidDataException){throw;}
        if(!SameSnapshot(result.Snapshot,now.Snapshot)){
            foreach(var pair in now.Tops)result.LeftBehind.Add(pair.Key);
            return;
        }
        foreach(var pair in now.Tops){
            string old=Path.Combine(src,pair.Key);
            try{if(pair.Value)Directory.Delete(old,true);else File.Delete(old);}
            catch(IOException){result.LeftBehind.Add(pair.Key);}catch(UnauthorizedAccessException){result.LeftBehind.Add(pair.Key);}
        }
        try{if(Directory.Exists(src)&&!Directory.EnumerateFileSystemEntries(src).Any())Directory.Delete(src);}catch{}
    }
}
}
