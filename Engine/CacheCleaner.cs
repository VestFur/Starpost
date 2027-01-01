using System;
using System.Collections.Generic;
using System.IO;

namespace Starpost {
internal sealed class CacheEntry {
    public string Path,Kind,Detail;
    public long Bytes;
    public DateTime Modified;
}
internal sealed class CacheCleanResult {
    public int Removed,Failed;
    public long Bytes;
}
// Only incomplete files in Starpost download/runtime directories and our own update cache are eligible.
internal static class CacheCleaner {
    const int MaxEntries=2000;
    const int MaxDirectories=20000;
    const int MaxUpdateFiles=4096;
    static readonly StringComparison IC=StringComparison.OrdinalIgnoreCase;
    static readonly string[] ScanFolders={"instances","library","libraries","assets","versions","runtime","station-feed"};
    static readonly string[] ProtectedFolders={"game","saves","mods","resourcepacks","shaderpacks","config","logs","screenshots","debug","removed","crash-reports","server-resource-packs"};

    static bool Protected(string name){
        foreach(string s in ProtectedFolders)if(String.Equals(name,s,IC))return true;
        return false;
    }
    static bool IsReparse(string path){
        try{return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;}catch{return true;}
    }
    static bool Under(string root,string path){
        string prefix=root.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
        return path.StartsWith(prefix,IC);
    }

    public static List<CacheEntry> Scan(string gameRoot) {
        var list=new List<CacheEntry>();
        DateTime now=DateTime.UtcNow;
        string root=SafeFull(gameRoot);
        if(root!=null) {
            int budget=MaxDirectories;
            foreach(string name in ScanFolders) {
                if(list.Count>=MaxEntries||budget<=0)break;
                string baseDir=Path.Combine(root,name);
                if(!Directory.Exists(baseDir)||IsReparse(baseDir))continue;
                bool protect=name=="instances"||name=="library";
                ScanPartials(baseDir,protect,list,now,ref budget);
            }
        }
        string updates=SafeFull(AppUpdates.UpdatesRoot());
        if(updates!=null&&Directory.Exists(updates)) {
            try {
                foreach(string dir in Directory.GetDirectories(updates)) {
                    if(list.Count>=MaxEntries)break;
                    long bytes;DateTime newest;
                    if(!InspectUpdateDir(dir,out bytes,out newest))continue;
                    if(newest>now.AddHours(-24))continue;
                    list.Add(new CacheEntry{Path=Path.GetFullPath(dir),Kind="updates",Detail=Path.GetFileName(dir),Bytes=bytes,Modified=newest});
                }
            } catch { }
        }
        return list;
    }

    static void ScanPartials(string baseDir,bool protect,List<CacheEntry> list,DateTime now,ref int budget) {
        var stack=new Stack<string>();stack.Push(baseDir);
        while(stack.Count>0&&budget>0&&list.Count<MaxEntries) {
            string dir=stack.Pop();budget--;
            string[] files;
            try { files=Directory.GetFiles(dir); } catch { continue; }
            foreach(string file in files) {
                if(list.Count>=MaxEntries)break;
                if(!file.EndsWith(".part",IC))continue;
                try {
                    FileInfo fi=new FileInfo(file);
                    if((fi.Attributes&FileAttributes.ReparsePoint)!=0)continue;
                    if(fi.LastWriteTimeUtc>now.AddMinutes(-30))continue;
                    list.Add(new CacheEntry{Path=fi.FullName,Kind="partial",Detail=fi.Name,Bytes=fi.Length,Modified=fi.LastWriteTimeUtc});
                } catch { }
            }
            string[] dirs;
            try { dirs=Directory.GetDirectories(dir); } catch { continue; }
            foreach(string sub in dirs) {
                if(protect&&Protected(Path.GetFileName(sub)))continue;
                if(IsReparse(sub))continue;
                stack.Push(sub);
            }
        }
    }

    static bool InspectUpdateDir(string dir,out long bytes,out DateTime newest) {
        bytes=0;newest=DateTime.MinValue;int files=0,dirs=0;
        var stack=new Stack<string>();stack.Push(dir);
        try {
            if(!Directory.Exists(dir))return false;
            while(stack.Count>0) {
                string current=stack.Pop();dirs++;
                if(dirs>MaxUpdateFiles||IsReparse(current))return false;
                foreach(string file in Directory.GetFiles(current)) {
                    files++;if(files>MaxUpdateFiles)return false;
                    FileInfo fi=new FileInfo(file);
                    if((fi.Attributes&FileAttributes.ReparsePoint)!=0)return false;
                    bytes=checked(bytes+fi.Length);
                    if(fi.LastWriteTimeUtc>newest)newest=fi.LastWriteTimeUtc;
                }
                foreach(string sub in Directory.GetDirectories(current)) {
                    if(IsReparse(sub))return false;
                    stack.Push(sub);
                }
            }
            if(newest==DateTime.MinValue)newest=Directory.GetLastWriteTimeUtc(dir);
            return true;
        } catch { return false; }
    }

    static bool HasReparseParent(string baseDir,string file) {
        if(IsReparse(baseDir))return true;
        string current=Path.GetDirectoryName(file);
        while(!String.IsNullOrEmpty(current)&&current.Length>baseDir.Length&&Under(baseDir,current)) {
            if(IsReparse(current))return true;
            current=Path.GetDirectoryName(current);
        }
        return current!=null&&current.Length==baseDir.Length&&IsReparse(baseDir);
    }

    static bool AllowedPartial(string root,string file) {
        foreach(string name in ScanFolders) {
            string baseDir=Path.Combine(root,name);
            if(!Under(baseDir,file))continue;
            if(name=="instances"||name=="library") {
                string current=Path.GetDirectoryName(file);
                while(!String.IsNullOrEmpty(current)&&current.Length>baseDir.Length) {
                    if(Protected(Path.GetFileName(current)))return false;
                    current=Path.GetDirectoryName(current);
                }
            }
            return !HasReparseParent(baseDir,file);
        }
        return false;
    }

    static bool IsDirectChild(string parent,string path) {
        string p=Path.GetDirectoryName(path);
        if(String.IsNullOrEmpty(p))return false;
        return String.Equals(p.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar),parent,IC);
    }

    static void DeleteTree(string dir) {
        if(IsReparse(dir))throw new IOException("reparse point");
        foreach(string file in Directory.GetFiles(dir)) {
            if(IsReparse(file))throw new IOException("reparse point");
            File.SetAttributes(file,FileAttributes.Normal);File.Delete(file);
        }
        foreach(string sub in Directory.GetDirectories(dir)) {
            if(IsReparse(sub))throw new IOException("reparse point");
            DeleteTree(sub);
        }
        File.SetAttributes(dir,FileAttributes.Normal);Directory.Delete(dir,false);
    }

    public static CacheCleanResult Remove(List<CacheEntry> entries,string gameRoot) {
        var result=new CacheCleanResult();
        if(entries==null)return result;
        string root=SafeFull(gameRoot);
        string updates=SafeFull(AppUpdates.UpdatesRoot());
        DateTime now=DateTime.UtcNow;
        foreach(CacheEntry e in entries) {
            try {
                if(e==null||String.IsNullOrEmpty(e.Path))throw new IOException("invalid entry");
                string p=SafeFull(e.Path);
                if(p==null)throw new IOException("invalid path");
                if(e.Kind=="partial") {
                    if(root==null||!AllowedPartial(root,p))throw new IOException("path rejected");
                    if(!p.EndsWith(".part",IC))throw new IOException("path rejected");
                    FileInfo fi=new FileInfo(p);
                    if(!fi.Exists)throw new IOException("missing");
                    if((fi.Attributes&FileAttributes.ReparsePoint)!=0)throw new IOException("reparse point");
                    if(fi.LastWriteTimeUtc>now.AddMinutes(-30)||fi.Length!=e.Bytes||fi.LastWriteTimeUtc!=e.Modified)throw new IOException("changed");
                    File.SetAttributes(p,FileAttributes.Normal);File.Delete(p);
                } else if(e.Kind=="updates") {
                    if(updates==null||!IsDirectChild(updates,p))throw new IOException("path rejected");
                    if(!Directory.Exists(p))throw new IOException("missing");
                    long bytes;DateTime newest;
                    if(!InspectUpdateDir(p,out bytes,out newest))throw new IOException("unsafe directory");
                    if(newest>now.AddHours(-24)||bytes!=e.Bytes||newest!=e.Modified)throw new IOException("changed");
                    DeleteTree(p);
                } else throw new IOException("invalid kind");
                result.Removed++;result.Bytes+=Math.Max(0,e.Bytes);
            } catch { result.Failed++; }
        }
        return result;
    }

    static string SafeFull(string path) {
        try { if(String.IsNullOrWhiteSpace(path))return null;
            string full=Path.GetFullPath(path);
            return full.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
        } catch { return null; }
    }
}
}
