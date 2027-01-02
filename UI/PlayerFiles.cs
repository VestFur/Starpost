using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IO=System.IO.Path;
namespace Starpost {
sealed partial class MainWindow {
    string KindName(string k){
        switch(k){
            case "mods":return L("模组","Mods");
            case "packs":return L("资源包","Resource packs");
            case "shaders":return L("光影包","Shaders");
            case "worlds":return L("存档","Worlds");
            case "backup":return L("备份","Backups");
            case "shots":return L("截图","Screenshots");
            default:return L("版本目录","Files");
        }
    }
    static ContentPackType PackKind(string k){return k=="packs"?ContentPackType.ResourcePack:ContentPackType.ShaderPack;}
    string FileRoot(GameProfile p,string k){
        string folder;
        switch(k){
            case "mods":return Library.Content(GameRoot,p,true);
            case "packs":case "shaders":return ContentPacks.FolderPath(GameRoot,p,PackKind(k));
            case "worlds":folder=IO.Combine(Library.Game(GameRoot,p),"saves");break;
            case "backup":folder=IO.Combine(Library.Folder(GameRoot,p.id),"world-backups");break;
            case "shots":folder=IO.Combine(Library.Game(GameRoot,p),"screenshots");break;
            default:throw new InvalidDataException();
        }
        Library.Check(folder);return folder;
    }
    string BinRoot(GameProfile p,string k){
        var dir=IO.Combine(Library.Folder(GameRoot,p.id),"bin360",k);Library.Check(dir);return dir;
    }
    static bool Switchable(string k){return k=="mods"||k=="packs"||k=="shaders";}
    static string RawLeaf(string file){
        string leaf=IO.GetFileName(file);return leaf.EndsWith(".disabled",StringComparison.OrdinalIgnoreCase)?leaf.Substring(0,leaf.Length-9):leaf;
    }
    static bool AllowedFile(string k,string path){
        var leaf=RawLeaf(path);bool folder=Directory.Exists(path);
        if(k=="worlds")return folder&&WorldVault.ValidName(IO.GetFileName(path));
        if(k=="shots")return !folder&&path.EndsWith(".png",StringComparison.OrdinalIgnoreCase);
        if(k=="mods")return !folder&&leaf.EndsWith(".jar",StringComparison.OrdinalIgnoreCase);
        if(k=="backup")return !folder&&path.EndsWith(".zip",StringComparison.OrdinalIgnoreCase);
        return folder||leaf.EndsWith(".zip",StringComparison.OrdinalIgnoreCase);
    }
    List<EntryRow> Collect(GameProfile p,string kind){
        var items=new List<EntryRow>();
        var kinds=kind=="folder"?new[]{"packs","shaders","shots","worlds","backup"}:kind=="worlds"?new[]{"worlds","backup"}:new[]{kind};
        foreach(string k in kinds){
            string dir=FileRoot(p,k);
            Action<string,string,bool,bool,ModInfoPro> add=(file,name,enabled,removed,mod)=>{
                Library.Check(file);
                var f=new FileInfo(file);
                bool locked=mod!=null&&mod.Locked||k=="mods"&&p.serverId!=null&&Library.ManagedMod(GameRoot,p,RawLeaf(file));
                long bytes=f.Exists?f.Length:0;
                string info=mod!=null?mod.Version+"  ·  "+mod.BaseName:KindName(k)+"   ·   "+(f.Exists?ContentSize(bytes):L("文件夹","Folder"));
                items.Add(new EntryRow{Key=k+"."+IO.GetFileName(IO.GetDirectoryName(file))+"."+IO.GetFileName(file),Asset=file,
                    Name=name,Kind=k,Meta=info,Removed=removed,Enabled=enabled&&!removed,Locked=locked,Mod=mod,Size=bytes,Time=File.GetLastWriteTimeUtc(file)});
            };
            if(k=="mods"){
                foreach(var m in ReadModsPro(p))add(m.File,m.Name,!m.Disabled,false,m);
            }else if(k=="packs"||k=="shaders"){
                foreach(var e in ContentPacks.List(GameRoot,p,PackKind(k)))add(IO.Combine(dir,e.File),e.Name,e.Enabled,false,null);
            }else if(k=="worlds"){
                foreach(var name in WorldVault.Worlds(GameRoot,p))add(IO.Combine(dir,name),name,false,false,null);
            }else if(k=="backup"){
                foreach(var x in WorldVault.ListBackups(GameRoot,p))add(x.File,x.World+"  ·  "+x.Created,false,false,null);
            }else if(Directory.Exists(dir)){
                foreach(var file in Directory.EnumerateFiles(dir,"*.png"))
                    if((File.GetAttributes(file)&FileAttributes.ReparsePoint)==0&&AllowedFile(k,file))add(file,IO.GetFileName(file),false,false,null);
            }
            var bin=BinRoot(p,k);
            if(Directory.Exists(bin))foreach(string sub in Directory.EnumerateDirectories(bin)){
                Guid id;if(!Guid.TryParseExact(IO.GetFileName(sub),"N",out id))continue;Library.Check(sub);
                foreach(string file in Directory.EnumerateFileSystemEntries(sub)){
                    Library.Check(file);
                    if(AllowedFile(k,file))add(file,IO.GetFileName(file),false,true,null);
                }
            }
        }
        return items.OrderBy(x=>x.Time).ToList();
    }
    static void Relocate(string file,string dest){
        Library.Check(file);Library.Check(dest);
        if(File.Exists(dest)||Directory.Exists(dest))throw new InvalidDataException(L("同名文件已存在。","Name already exists."));
        Directory.CreateDirectory(IO.GetDirectoryName(dest));
        if(Directory.Exists(file))Directory.Move(file,dest);else File.Move(file,dest);
    }
    void ChangeFiles(GameProfile p,List<EntryRow> selected,string op){
        if(work!=null||Running(p)||p.archived||selected.Count==0||selected.Any(x=>x.Locked))throw new InvalidDataException();
        Library.RequireClosed(GameRoot,p);Library.Game(GameRoot,p);
        var undo=new Stack<Action>();
        try{
            if(op=="enable"&&selected[0].Kind=="shaders"){
                if(selected.Count!=1)throw new InvalidDataException();
                foreach(var other in Collect(p,"shaders").Where(x=>x.Enabled&&x.Key!=selected[0].Key))ToggleRow(p,other,false,undo);
            }
            if(op=="enable"&&selected[0].Kind=="mods"){
                var all=ReadModsPro(p);
                foreach(var m in all.Where(m=>selected.Any(x=>x.Asset==m.File)))m.Disabled=false;
                foreach(var m in all.Where(m=>selected.Any(x=>x.Asset==m.File&&!x.Enabled))){
                    var issue=EnableProblemPro(m,all);if(issue!=null)throw new InvalidDataException(issue);
                }
            }
            foreach(var row in selected){
                if(op=="enable"||op=="disable"){ToggleRow(p,row,op=="enable",undo);continue;}
                if(op!="remove"&&op!="restore"||row.Removed!=(op=="restore"))throw new InvalidDataException();
                string source=row.Asset,leaf=IO.GetFileName(source);
                if(!AllowedFile(row.Kind,source))throw new InvalidDataException();
                if(row.Kind=="mods"&&p.serverId!=null&&Library.ManagedMod(GameRoot,p,RawLeaf(source)))throw new InvalidDataException();
                if(row.Removed&&Switchable(row.Kind))leaf=RawLeaf(source)+".disabled";
                string folder=row.Removed?FileRoot(p,row.Kind):IO.Combine(BinRoot(p,row.Kind),Guid.NewGuid().ToString("N"));
                string dest=IO.Combine(folder,leaf);Relocate(source,dest);undo.Push(()=>Relocate(dest,source));
            }
        }catch{
            bool problem=false;while(undo.Count!=0){try{undo.Pop()();}catch{problem=true;}}
            if(problem)throw new InvalidDataException(L("未能完全还原，请核对目录和回收区。","Rollback incomplete. Check files and bin."));
            throw;
        }
    }
    void ToggleRow(GameProfile p,EntryRow row,bool on,Stack<Action> undo){
        if(row.Removed||!Switchable(row.Kind))throw new InvalidDataException();
        if(row.Enabled==on)return;
        string source=row.Asset,dest=on?source.Substring(0,source.Length-9):source+".disabled";
        if(row.Kind=="mods")Library.Toggle(GameRoot,p,true,source,false);
        else ContentPacks.SetEnabled(GameRoot,p,PackKind(row.Kind),IO.GetFileName(source),on);
        undo.Push(()=>Relocate(dest,source));
    }
    void CopyWorlds(GameProfile p,List<EntryRow> set,bool restore){
        string root=GameRoot;EndSelection();
        RunTask(restore?L("恢复为新副本","Restore copies"):L("备份存档","Back up worlds"),async ct=>{
            var progress=UpdateLibrary(ct);
            await Task.Run(()=>{
                foreach(var row in set){
                    ct.ThrowIfCancellationRequested();
                    if(!restore)WorldVault.Backup(root,p,row.Name,null,progress,ct);
                    else{
                        var entry=WorldVault.ListBackups(root,p).Single(x=>x.File==row.Asset);
                        string name=entry.World.Substring(0,Math.Min(48,entry.World.Length))+"-copy-"+Guid.NewGuid().ToString("N").Substring(0,8);
                        WorldVault.Restore(root,p,entry.File,name,progress,ct,true);
                    }
                }
            },ct);report=L("已完成 ","Completed ")+set.Count;
        },false,true,RefreshShelf);
    }
    static BitmapSource Thumb(string path){
        Library.Check(path);
        using(var s=File.OpenRead(path)){
            if(s.Length>33554432)throw new InvalidDataException();
            var bmp=new BitmapImage();bmp.BeginInit();bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.DecodePixelWidth=136;
            bmp.StreamSource=s;bmp.EndInit();bmp.Freeze();return bmp;
        }
    }
    void ViewLocal(EntryRow row){
        try{
            Library.Check(row.Asset);
            DialogStart(row.Name,row.Meta);
            if(row.Kind=="shots"){
                using(var file=File.OpenRead(row.Asset)){
                    var image=Pixel(Picture(file,false));image.MaxHeight=300;image.Stretch=Stretch.Uniform;Add(Dialog,image);
                }
            }
            var text=ProField(row.Asset,512,true);text.TextWrapping=TextWrapping.Wrap;Add(Dialog,text);
            DialogActions(ActionButton("关闭",Dismiss,true));
        }catch{Notice(L("无法预览","Preview unavailable"),L("文件已移动或格式无效。","File missing or invalid."));}
    }
    void AddPlayerFiles(GameProfile p,string k){
        if(k=="worlds"){WorldDialog(p);return;}
        if(k=="shots"){
            var pick=new Microsoft.Win32.OpenFileDialog{Filter="PNG|*.png",CheckFileExists=true};
            if(pick.ShowDialog(this)!=true)return;
            try{
                string dir=FileRoot(p,k),target=IO.Combine(dir,IO.GetFileName(pick.FileName));Library.Check(target);
                Library.RequireClosed(GameRoot,p);Directory.CreateDirectory(dir);
                if(!target.EndsWith(".png",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
                string staged=IO.Combine(dir,Guid.NewGuid().ToString("N")+".part");Library.Check(staged);
                try{
                    using(var src=File.OpenRead(pick.FileName)){
                        Picture(src,false);src.Position=0;
                        using(var dest=new FileStream(staged,FileMode.CreateNew,FileAccess.Write))src.CopyTo(dest);
                    }
                    File.Move(staged,target);
                }finally{if(File.Exists(staged))File.Delete(staged);}
                RefreshShelf();
            }catch{Notice(L("导入失败","Import failed"),L("检查 PNG、同名文件和目录权限。","Check the PNG, name and folder permissions."));}
            return;
        }
        ccType=PackKind(k);ccWorld=null;ccProfileId=p.id;ccPage=null;ccQuery="";ccOffset=0;ContentPickAddFiles(p);
    }
}
}
