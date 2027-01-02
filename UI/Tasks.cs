using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    class TaskRecord {
        public string Id,Title,Status,Detail,Stage;
        public DateTime Started,Finished;
        public bool Running;
        public bool HasPercent; public int Percent;
        public bool HasBytes; public long DoneBytes,TotalBytes;
        public bool HasFiles; public long DoneFiles,TotalFiles;
        public Action Retry;
    }
    readonly List<TaskRecord> taskLog=new List<TaskRecord>();
    TaskRecord currentTask; int taskSerial;
    static string TaskTime(DateTime t){return t.ToString("HH:mm:ss");}
    static string TaskBytes(long n){
        if(n<1024)return n+" B";
        if(n<1024L*1024)return (n/1024.0).ToString("0.0")+" KiB";
        if(n<1024L*1024*1024)return (n/1048576.0).ToString("0.0")+" MiB";
        return (n/1073741824.0).ToString("0.00")+" GiB";
    }
    void HideTasks350(){
        var drawer=UI<Grid>("TaskPanelHost");bool focused=drawer.IsKeyboardFocusWithin;
        drawer.Visibility=Visibility.Collapsed;if(focused)Btn("Tasks").Focus();
    }
    void ShowTasks(){
        if(OverlayVisible)return;var host=UI<Grid>("TaskPanelHost");
        if(host.Visibility==Visibility.Visible){host.Visibility=Visibility.Collapsed;return;}
        host.Visibility=Visibility.Visible;RenderTaskPanel();Slide(host,1);Btn("TaskPanelClose").Focus();
    }
    TaskRecord StartTaskRecord(string title){
        var rec=new TaskRecord{Id=(++taskSerial).ToString("D3"),Title=title,Status="进行中",Stage=title,Started=DateTime.Now,Running=true};
        taskLog.Insert(0,rec);if(taskLog.Count>60)taskLog.RemoveAt(taskLog.Count-1);currentTask=rec;RenderTaskPanel();return rec;
    }
    void FinishTaskRecord(TaskRecord rec,string status,string detail){
        if(rec==null)return;rec.Running=false;rec.Status=status;rec.Detail=detail;rec.Finished=DateTime.Now;RenderTaskPanel();
    }
    void Progress(string text,int value){
        var rec=currentTask;if(rec!=null&&rec.Running){rec.Stage=text??rec.Title;rec.HasPercent=value>=0;if(value>=0)rec.Percent=Math.Max(0,Math.Min(100,value));}
        LabelOf("ProgressText").Text=text+(value>0&&value<100?"     "+value+"%":"");LabelOf("LibraryMessage").Text=LabelOf("ProgressText").Text;
        var meter=UI<ProgressBar>("LibraryMeter");meter.IsIndeterminate=value<0;meter.Value=Math.Max(0,Math.Min(100,value));var bar=UI<ProgressBar>("Meter");bar.IsIndeterminate=value<0;bar.Value=Math.Max(0,Math.Min(100,value));RenderTaskPanel();
    }
    void ProgressBytes(string text,long done,long total){
        var rec=currentTask;if(rec==null)return;rec.Stage=text??rec.Title;rec.HasBytes=true;rec.DoneBytes=done;rec.TotalBytes=total;if(total>0){rec.HasPercent=true;rec.Percent=(int)Math.Min(100,done*100/total);}Progress(text,rec.HasPercent?rec.Percent:-1);
    }
    void ProgressFiles(string text,long done,long total){
        var rec=currentTask;if(rec==null)return;rec.Stage=text??rec.Title;rec.HasFiles=true;rec.DoneFiles=done;rec.TotalFiles=total;if(total>0){rec.HasPercent=true;rec.Percent=(int)Math.Min(100,done*100L/total);}Progress(text,rec.HasPercent?rec.Percent:-1);
    }
    void RenderTaskPanel(){
        var host=UI<Grid>("TaskPanelHost");if(host==null||host.Visibility!=Visibility.Visible)return;
        UI<TextBlock>("TaskPanelTitle").Text=I18n.T("任务中心");UI<TextBlock>("TaskPanelHint").Text=preview?L("本次试用的演示记录","Simulated tasks in this session"):L("本次运行记录","This session");
        var list=UI<StackPanel>("TaskList");list.Children.Clear();var footer=UI<StackPanel>("TaskPanelFooter");footer.Children.Clear();
        if(updateDownload!=null)Add(list,Act("update.cancel",L("取消启动器更新下载","Cancel launcher download"),CancelUpdateDownload,"secondary"));
        if(taskLog.Count==0&&updateDownload==null){var empty=HomeText(I18n.T("暂无任务。准备游戏、下载资源或同步服务器时会在这里记录。"),13,Palette.Muted(),false,true);empty.Margin=new Thickness(0,12,0,0);list.Children.Add(empty);}
        AddTaskGroup(list,"进行中",taskLog.Where(x=>x.Running).ToList());
        AddTaskGroup(list,"已完成",taskLog.Where(x=>!x.Running&&x.Status=="已完成").ToList());
        AddTaskGroup(list,"失败与取消",taskLog.Where(x=>!x.Running&&x.Status!="已完成").ToList());
        var clear=DsButton("清除已完成",()=>{taskLog.RemoveAll(x=>!x.Running&&x.Status=="已完成");RenderTaskPanel();},"secondary");clear.IsEnabled=taskLog.Any(x=>!x.Running&&x.Status=="已完成");clear.Margin=new Thickness(0,0,0,0);footer.Children.Add(clear);
        I18n.Apply(host);
    }
    void AddTaskGroup(Panel host,string title,List<TaskRecord> items){
        if(items.Count==0)return;var head=HomeText(I18n.T(title)+" · "+items.Count,12,Palette.Subtle(),true,false);head.Margin=new Thickness(0,10,0,6);host.Children.Add(head);
        foreach(var rec in items)AddTaskCard(host,rec);
    }
    void AddTaskCard(Panel host,TaskRecord rec){
        var sp=new StackPanel();
        var top=new DockPanel{LastChildFill=true};var title=HomeText(I18n.T(rec.Title),14,Palette.Text(),true,true);top.Children.Add(title);
        Brush fg=rec.Running?Palette.Info():rec.Status=="已完成"?Palette.Good():Palette.Bad();Brush bg=rec.Running?Palette.InfoSoft():rec.Status=="已完成"?Palette.GoodSoft():Palette.BadSoft();var pill=StatusPill(rec.Status,fg,bg);pill.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(pill,Dock.Right);top.Children.Add(pill);sp.Children.Add(top);
        var sep=I18n.IsEnglish?"  ·  ":"  ·  ";var id=HomeText(I18n.T("编号")+" "+rec.Id+sep+I18n.T("开始")+" "+TaskTime(rec.Started)+(rec.Finished>rec.Started?sep+I18n.T("结束")+" "+TaskTime(rec.Finished):""),11,Palette.Subtle(),false,true);id.Margin=new Thickness(0,2,0,5);sp.Children.Add(id);
        string stage=String.IsNullOrEmpty(rec.Stage)?(String.IsNullOrEmpty(rec.Detail)?I18n.T("未知"):rec.Detail):rec.Stage;string colon=I18n.IsEnglish?": ":"：";sp.Children.Add(HomeText(I18n.T("阶段")+colon+I18n.T(stage),12,Palette.Muted(),false,true));
        var pbar=new ProgressBar{Height=6,Minimum=0,Maximum=100,Value=rec.HasPercent?rec.Percent:0,IsIndeterminate=rec.Running&&!rec.HasPercent,Foreground=Palette.Accent(),Background=Palette.CardAlt(),Margin=new Thickness(0,7,0,5)};sp.Children.Add(pbar);
        string percent=rec.HasPercent?(rec.Percent+"%"):I18n.T("未知");string files=rec.HasFiles?(rec.DoneFiles+" / "+rec.TotalFiles):I18n.T("未知");string bytes=rec.HasBytes?(TaskBytes(rec.DoneBytes)+" / "+(rec.TotalBytes>0?TaskBytes(rec.TotalBytes):I18n.T("未知"))):I18n.T("未知");
        double secs=((rec.Finished>rec.Started?rec.Finished:DateTime.Now)-rec.Started).TotalSeconds;string speed=I18n.T("未知");string eta=I18n.T("未知");
        if(rec.HasBytes&&rec.DoneBytes>0&&secs>0.5){speed=TaskBytes((long)(rec.DoneBytes/secs))+"/s";if(rec.TotalBytes>rec.DoneBytes)eta=((rec.TotalBytes-rec.DoneBytes)/Math.Max(1.0,rec.DoneBytes/secs)).ToString("0")+(I18n.IsEnglish?" s":" 秒");else if(rec.TotalBytes>0)eta=("0"+(I18n.IsEnglish?" s":" 秒"));}
        sp.Children.Add(HomeText(I18n.T("总进度")+colon+percent+"   ·   "+I18n.T("文件")+colon+files,12,Palette.Muted(),false,true));
        sp.Children.Add(HomeText(I18n.T("数据量")+colon+bytes+"   ·   "+I18n.T("速度")+colon+speed+"   ·   "+I18n.T("剩余")+colon+eta,12,Palette.Muted(),false,true));
        if(!rec.Running&&!String.IsNullOrEmpty(rec.Detail)&&rec.Status!="已完成"){var ex=new Expander{Header=HomeText(I18n.T("错误详情"),12,Palette.Bad(),true,false),IsExpanded=true,Foreground=Palette.Bad(),Margin=new Thickness(0,5,0,0),BorderThickness=new Thickness(0)};var body=new StackPanel();var msg=HomeText(I18n.T(rec.Detail),12,Palette.Muted(),false,true);msg.Margin=new Thickness(0,2,0,4);body.Children.Add(msg);var cp=DsButton("复制错误详情",()=>{try{Clipboard.SetText(rec.Detail);}catch{}},"link");cp.HorizontalAlignment=HorizontalAlignment.Left;body.Children.Add(cp);ex.Content=body;sp.Children.Add(ex);}
        var br=new WrapPanel{Margin=new Thickness(0,5,0,0)};
        if(rec.Running&&rec==currentTask&&work!=null){var cancel=DsButton("取消任务",()=>Cancel(),"secondary");cancel.IsEnabled=!launching&&!cancelling;br.Children.Add(cancel);}
        if(!rec.Running&&rec.Retry!=null&&work==null){var retry=DsButton("重试",()=>{var a=rec.Retry;HideTasks350();a();},"secondary");br.Children.Add(retry);}
        if(br.Children.Count>0)sp.Children.Add(br);
        host.Children.Add(Rule(sp,9));
    }
}
}