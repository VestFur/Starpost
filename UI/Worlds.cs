using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using IO=System.IO.Path;
namespace Starpost {
sealed partial class MainWindow {
    void WorldDialog(GameProfile p){
        DialogStart("世界与备份",p.name+"  ·  备份保存在版本自己的目录。恢复会替换同名世界，执行前请退出游戏。");
        var worlds=WorldVault.Worlds(GameRoot,p);
        TextLine(Dialog,"单人世界",16,"#F3F7FF",4,true);
        if(worlds.Length==0)TextLine(Dialog,"还没有可备份的世界。进入游戏创建世界后，可在这里归档。",14,"#B8CBDF",4);
        foreach(var world in worlds){
            var row=new DockPanel{Margin=new Thickness(0,5,0,5)};Add(Dialog,row);
            var actions=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(actions,Dock.Right);Add(row,actions);
            var export=ActionButton("导出",()=>ExportWorld(p,world));export.Padding=new Thickness(9,5,9,5);export.Margin=new Thickness(5,0,0,0);Add(actions,export);
            var backup=ActionButton("立即备份",()=>BackupWorld(p,world),true);backup.Padding=new Thickness(9,5,9,5);backup.Margin=new Thickness(5,0,0,0);Add(actions,backup);
            Add(row,I18n.Raw(Trimmed(world,14,"#E3F1FF")));
        }
        var import=new Button{Content="导入世界 ZIP",FontSize=14,Padding=new Thickness(12,7,12,7),Margin=new Thickness(0,10,0,4),HorizontalAlignment=HorizontalAlignment.Left,Background=Ink("#223B58"),Foreground=Ink("#E3F1FF")};
        import.Click+=(s,e)=>{
            var pick=new Microsoft.Win32.OpenFileDialog{Filter="世界归档 ZIP|*.zip",CheckFileExists=true};
            if(pick.ShowDialog(this)!=true)return;ImportWorld(p,pick.FileName);
        };Add(Dialog,import);
        var backups=WorldVault.ListBackups(GameRoot,p);
        TextLine(Dialog,"归档记录",16,"#F3F7FF",14,true);
        if(backups.Length==0)TextLine(Dialog,"还没有归档。备份会跳过 session.lock。",14,"#B8CBDF",4);
        var rows=new StackPanel();var scroll=new ScrollViewer{Content=rows,MaxHeight=220,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};Add(Dialog,scroll);
        foreach(var b in backups){
            var row=new DockPanel{Margin=new Thickness(0,4,0,4)};Add(rows,row);
            var actions=new StackPanel{Orientation=Orientation.Horizontal};DockPanel.SetDock(actions,Dock.Right);Add(row,actions);
            var save=ActionButton("另存",()=>SaveBackupFile(b));save.Padding=new Thickness(8,4,8,4);save.Margin=new Thickness(4,0,0,0);Add(actions,save);
            var restore=ActionButton("恢复",()=>ConfirmRestore(p,b,backups),true);restore.Padding=new Thickness(8,4,8,4);restore.Margin=new Thickness(4,0,0,0);Add(actions,restore);
            Add(row,I18n.Raw(Trimmed(b.Display,13,"#CEE2F6")));
        }
        DialogActions(ActionButton("关闭",Dismiss,true));
    }
    void BackupWorld(GameProfile p,string world){
        Dismiss();var root=GameRoot;
        RunTask("备份世界 "+world,async ct=>{var progress=UpdateLibrary(ct);var saved=await Task.Run(()=>WorldVault.Backup(root,p,world,null,progress,ct),ct);report="已备份 "+world+" · "+(saved.Bytes/1048576.0).ToString("0.0")+" MiB";},false,true,()=>WorldDialog(p));
    }
    void ExportWorld(GameProfile p,string world){
        var pick=new Microsoft.Win32.SaveFileDialog{Filter="世界归档 ZIP|*.zip",FileName=world+".zip",OverwritePrompt=true};
        if(pick.ShowDialog(this)!=true)return;string target=pick.FileName;var root=GameRoot;Dismiss();
        RunTask("导出世界 "+world,async ct=>{var progress=UpdateLibrary(ct);await Task.Run(()=>WorldVault.Export(root,p,world,target,progress,ct),ct);report="已导出到 "+IO.GetFileName(target);},false,true,()=>WorldDialog(p));
    }
    void SaveBackupFile(WorldBackup b){
        var pick=new Microsoft.Win32.SaveFileDialog{Filter="世界归档 ZIP|*.zip",FileName=b.Name+".zip",OverwritePrompt=true};
        if(pick.ShowDialog(this)!=true)return;
        try{File.Copy(b.File,pick.FileName,true);report="已另存 "+IO.GetFileName(pick.FileName);RefreshUI();}catch(Exception ex){Notice("未能另存",FriendlyConfigError(ex));}
    }
    void ConfirmRestore(GameProfile p,WorldBackup b,WorldBackup[] all){
        string target=b.World;
        DialogStart("恢复世界？","将用归档「"+b.Created+"」替换本版本的「"+target+"」。同名世界会先完整验证归档，再替换；请退出游戏。");
        var name=Field("恢复为世界目录",target,80);
        var feedback=TextLine(Dialog,"",13,"#FFCB91",3);
        DialogActions(ActionButton("取消",()=>{Dismiss();WorldDialog(p);}),ActionButton("恢复",()=>{
            string chosen=name.Text.Trim();if(!WorldVault.ValidName(chosen)){feedback.Text="名称不可含路径符号或以点开头。";return;}
            Dismiss();var root=GameRoot;var backup=b.File;
            RunTask("恢复世界 "+chosen,async ct=>{var progress=UpdateLibrary(ct);await Task.Run(()=>WorldVault.Restore(root,p,backup,chosen,progress,ct),ct);report="已恢复世界 "+chosen;},false,true,()=>WorldDialog(p));
        },true));
    }
    void ImportWorld(GameProfile p,string zip){
        string suggestion=IO.GetFileNameWithoutExtension(zip);if(!WorldVault.ValidName(suggestion))suggestion="ImportedWorld";if(suggestion.Length>64)suggestion=suggestion.Substring(0,64);
        DialogStart("导入世界","读取 ZIP 中的单人世界，核对 level.dat 与路径后恢复为新世界。原归档保留。");
        var name=Field("导入为世界目录",suggestion,80);
        var feedback=TextLine(Dialog,"",13,"#FFCB91",3);
        DialogActions(ActionButton("取消",()=>{Dismiss();WorldDialog(p);}),ActionButton("导入",()=>{
            string chosen=name.Text.Trim();if(!WorldVault.ValidName(chosen)){feedback.Text="名称不可含路径符号或以点开头。";return;}
            if(WorldVault.Worlds(GameRoot,p).Contains(chosen,StringComparer.OrdinalIgnoreCase)){feedback.Text="已有同名世界，请换一个目录名。";return;}
            Dismiss();var root=GameRoot;
            RunTask("导入世界 "+chosen,async ct=>{var progress=UpdateLibrary(ct);await Task.Run(()=>WorldVault.Restore(root,p,zip,chosen,progress,ct),ct);report="已导入世界 "+chosen;},false,true,()=>WorldDialog(p));
        },true));
    }
}
}
