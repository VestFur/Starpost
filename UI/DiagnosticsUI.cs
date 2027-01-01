using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Starpost {
sealed partial class MainWindow {
    static string DiagText(string zh,string en){return I18n.IsEnglish?en:zh;}
    static string DiagSize(long bytes){
        if(bytes<1024)return bytes+" B";
        if(bytes<1048576)return (bytes/1024.0).ToString("0.0")+" KiB";
        return (bytes/1048576.0).ToString("0.0")+" MiB";
    }
    void DiagnosticsDialog(GameProfile p){
        DiagnosticReport report=null;string failure=null;
        try{report=Diagnostics.Read(GameRoot,p);}
        catch(Exception ex){
            failure=ex is InvalidDataException||ex is IOException?ex.Message:DiagText("未能读取版本日志，请检查版本目录。","Could not read instance logs. Check the instance folder.");
        }
        DialogStart(DiagText("日志与诊断","Logs & diagnostics"),DiagText("只读查看并导出脱敏诊断。原始日志保持不变。","View and export redacted diagnostics read-only. Original logs stay unchanged."));
        if(report==null){
            TextLine(Dialog,failure??DiagText("未能读取版本日志。","Could not read instance logs."),14,"#FFCB91",6);
            DialogActions(ActionButton(DiagText("关闭","Close"),Dismiss,true));
            return;
        }
        GameProfile profile=p;
        TextLine(Dialog,DiagText("版本","Instance")+"  ·  "+(profile.name??"")+"  ·  "+(profile.Label??""),14,"#CBDDF6",2);
        int logCount=0;foreach(var item in report.Logs)if(!item.Crash)logCount++;
        string stats=DiagText("日志文件","Log files")+" "+logCount+"   ·   "+DiagText("错误片段","Error entries")+" "+report.ErrorBlocks+"   ·   "+DiagText("崩溃报告","Crash reports")+" "+report.Crashes.Count;
        TextLine(Dialog,stats,14,"#9FE6D9",6,true);
        if(report.Truncated)TextLine(Dialog,DiagText("摘要已达到 2 MiB 上限，超出部分已截断。","The summary reached the 2 MiB limit; further content was truncated."),13,"#FFCB91",4);
        var feedback=TextLine(Dialog,"",13,"#FFE09A",4);
        TextLine(Dialog,DiagText("错误与崩溃摘要","Errors & crash summary"),16,"#F3F7FF",10,true);
        string shown=report.ErrorSummary??"";
        bool cut=false;
        if(shown.Length>2400){shown=shown.Substring(0,2400)+"\n…";cut=true;}
        var errBox=new ScrollViewer{MaxHeight=104,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,4,0,0)};
        errBox.Content=Copy(shown,12,"#FFE4BD");Add(Dialog,errBox);
        if(cut)TextLine(Dialog,DiagText("界面仅显示前 2400 个字符，完整内容可复制或导出。","The view shows the first 2,400 characters; copy or export for the full text."),12,"#A9BFD9",2);
        TextLine(Dialog,DiagText("崩溃报告","Crash reports"),14,"#8FC8E2",7,true);
        if(report.Crashes.Count==0)TextLine(Dialog,DiagText("未发现崩溃报告。","No crash reports found."),13,"#B8CBDF",3);
        else foreach(var crash in report.Crashes)
            TextLine(Dialog,crash.Name+"   ·   "+DiagSize(crash.Size)+"   ·   "+crash.Modified.ToString("yyyy-MM-dd HH:mm"),12.5,"#CEE2F6",3);
        TextLine(Dialog,DiagText("日志文件","Log files"),14,"#8FC8E2",7,true);
        if(logCount==0)TextLine(Dialog,DiagText("暂无日志文件。启动游戏后会在版本目录生成日志。","No log files yet. Logs are created in the instance folder after the game starts."),13,"#B8CBDF",3);
        else{
            var logPanel=new StackPanel();
            foreach(var log in report.Logs){
                if(log.Crash)continue;
                string row=log.Name+"   ·   "+DiagSize(log.Size)+"   ·   "+log.Modified.ToString("yyyy-MM-dd HH:mm")+(log.Truncated?"   ·   "+DiagText("已截断","truncated"):"");
                Add(logPanel,Copy(row,12,"#CEE2F6"));
            }
            var logBox=new ScrollViewer{Content=logPanel,MaxHeight=66,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,3,0,0)};Add(Dialog,logBox);
        }
        TextLine(Dialog,DiagText("最新日志片段","Latest log excerpt"),14,"#8FC8E2",7,true);
        if(String.IsNullOrEmpty(report.LatestTail))TextLine(Dialog,DiagText("暂无日志片段。","No log excerpt yet."),13,"#B8CBDF",3);
        else{
            var tailBox=new ScrollViewer{MaxHeight=72,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,3,0,0)};
            tailBox.Content=Copy(report.LatestTail,11.5,"#C3D0E8");Add(Dialog,tailBox);
        }
        Button close=ActionButton(DiagText("关闭","Close"),Dismiss);
        Button open=ActionButton(DiagText("打开日志目录","Open folder"),()=>OpenDiagnosticFolder(profile));
        Button copy=ActionButton(DiagText("复制脱敏摘要","Copy summary"),()=>{
                try{Clipboard.SetDataObject(report.SummaryText,true);feedback.Text=DiagText("已复制脱敏摘要。","Copied the redacted summary.");}
                catch{feedback.Text=DiagText("未能复制，请检查剪贴板。","Copy failed. Check clipboard access.");}
            });
        Button fresh=ActionButton(DiagText("刷新","Refresh"),()=>DiagnosticsDialog(profile));
        Button save=ActionButton(DiagText("导出诊断包","Export package"),()=>ExportDiagnostics(profile),true);
        foreach(Button compact in new[]{close,open,copy,fresh,save}){compact.MinWidth=0;compact.FontSize=13;compact.Padding=new Thickness(11,7,11,7);}
        DialogActions(close,open,copy,fresh,save);
    }
    void OpenDiagnosticFolder(GameProfile p){
        if(preview){Notice(DiagText("预览模式","Preview mode"),DiagText("预览不打开外部窗口。","Preview does not open external windows."));return;}
        string dir=Diagnostics.LogFolder(GameRoot,p);
        if(String.IsNullOrEmpty(dir)){Notice(DiagText("日志目录不存在","Log folder not found"),DiagText("启动一次游戏后会在版本目录生成日志。","A game launch creates logs in the instance folder."));return;}
        try{Process.Start(new ProcessStartInfo(dir){UseShellExecute=true});}
        catch{Notice(DiagText("目录未能打开","Could not open folder"),DiagText("请检查本机文件夹权限。","Check folder access."));}
    }
    void ExportDiagnostics(GameProfile p){
        if(preview){Notice(DiagText("预览模式","Preview mode"),DiagText("预览模式不写入诊断包。","Preview mode does not write a package."));return;}
        string root=GameRoot;var clone=p.Clone();string savedPath=null;
        Dismiss();
        RunTask(DiagText("导出诊断包","Export package"),async ct=>{
            var update=UpdateLibrary(ct);
            Action<string,int> progress=delegate(string text,int value){update(I18n.T(text),value);};
            savedPath=await Task.Run(()=>Diagnostics.Export(root,clone,null,progress,ct),ct);
            report=DiagText("已导出诊断包 ","Exported diagnostic package ")+Path.GetFileName(savedPath);
        },false,true,delegate{
            string note=DiagText("仅包含脱敏日志、错误摘要、环境信息与无凭据版本配置，不含存档、资源或令牌文件。","Contains only redacted logs, an error summary, environment details, and credential-free instance settings; no saves, assets, or token files.");
            Notice(DiagText("诊断包已导出","Diagnostic package exported"),(savedPath??"")+"\n"+note);
        });
    }
}
}
