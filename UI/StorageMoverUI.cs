using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace Starpost {
sealed partial class MainWindow {
    void MigrateDataDialog(){
        if(preview){Notice("预览模式","预览不会迁移本机数据。");return;}
        try{
            int skipped;var all=Library.List(GameRoot,out skipped);
            if(all.Any(p=>Running(p))){Notice("无法迁移","请先退出所有运行中的游戏版本，再重新打开此页面。");return;}
        }catch(Exception ex){Notice("无法检查版本",FriendlyConfigError(ex));return;}
        DialogStart("迁移游戏数据","把当前游戏数据复制到新位置，逐文件核对长度与 SHA-256 摘要后再切换目录。原启动器设置、登录信息与离线角色留在原位。迁移前请退出所有游戏版本，迁移过程中不要同时运行其他整理或备份操作。");
        TextLine(Dialog,"当前目录",13,"#9FC3E0",6);
        TextLine(Dialog,GameRoot,14,"#E8F1FF",2);
        var warning=TextLine(Dialog,"目标目录需为空，且路径简短、仅含英文或可识别字符。切换前会确认设置已保存；旧副本仅在设置保存成功且内容未变化时清理，否则完整保留。",13,"#FFD291",12);
        DialogActions(ActionButton("取消",Dismiss),ActionButton("选择新位置",()=>{
            using(var box=new System.Windows.Forms.FolderBrowserDialog()){
                box.Description=I18n.T("选择新的游戏数据位置，将创建 StarpostLocalFiles330 子目录。");box.ShowNewFolderButton=true;
                if(box.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                string dest=Path.Combine(box.SelectedPath,"StarpostLocalFiles330");
                if(!FolderOk(dest)){warning.Text="请选择本机固定磁盘上的独立目录。";return;}
                if(dest.Length>120){warning.Text="新路径过长，请选择更短的位置。";return;}
                string source=GameRoot;bool keep=String.Equals(source,Home,StringComparison.OrdinalIgnoreCase);
                StorageMoveResult result=null;Dismiss();
                RunTask("正在迁移游戏数据",async ct=>{
                    result=await Task.Run(()=>StorageMover.Migrate(source,dest,keep,(done,total,label)=>{
                        string shown=label.Length>48?label.Substring(0,48):label;
                        Dispatcher.BeginInvoke(new Action(()=>{if(work!=null)ProgressFiles("正在迁移 · "+shown,done,total);}));
                    },ct));
                },false,true,()=>{
                    if(result==null)return;
                    prefs.folder=result.Target;
                    try{ApplyPreferences();}catch(Exception ex){
                        prefs.folder=source;
                        bool removed=false;string rollbackError=null;
                        try{StorageMover.Rollback(result);removed=true;}catch(Exception rollback){rollbackError=FriendlyConfigError(rollback);}
                        string rollbackNote=removed?I18n.T("新位置副本已移除。"):I18n.T("新位置副本未能自动移除，请手动清理：")+result.Target+I18n.T("。");
                        Notice("迁移未完成",I18n.T("设置未能保存，原数据目录与数据保持不动。")+rollbackNote+I18n.T(FriendlyConfigError(ex))+(rollbackError!=null?" "+I18n.T(rollbackError):""));
                        RefreshUI();return;
                    }
                    string cleanupNote="";
                    try{StorageMover.CleanupSource(result);}catch(Exception ex){cleanupNote=I18n.T("旧副本清理暂未完成：")+I18n.T(FriendlyConfigError(ex));}
                    RefreshUI();Navigate(2);
                    string note=I18n.T("已迁移 ")+result.Files+I18n.T(" 个文件，共 ")+((result.Bytes+1048575)/1048576)+I18n.T(" MiB，位置已切换。");
                    if(cleanupNote.Length>0)note+=" "+cleanupNote+I18n.T(" 原目录仍保留：")+result.Source+I18n.T("。");
                    else if(result.LeftBehind.Count>0)note+=I18n.T(" 原目录内容已变化或未能删除，旧位置还有 ")+result.LeftBehind.Count+I18n.T(" 项已保留，确认无游戏运行后可手动删除：")+"\n"+String.Join(I18n.T("、"),result.LeftBehind.Take(6));
                    Notice("迁移完成",note);
                });
            }
        },true));
    }
}
}
