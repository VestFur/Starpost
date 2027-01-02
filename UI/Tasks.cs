using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace Starpost {
sealed partial class MainWindow {
    class TaskRecord {
        public string Id,Title,Status,Detail,Source,TargetId,DedupeKey;
        public DateTime Started,Finished;
        public bool Running;
        public readonly WorkProgress Progress=new WorkProgress();
        public Action Retry;
        internal TaskJob Job;
        public string Stage {get{return Progress.Stage;}set{Progress.Stage=value??"";}}
        public bool HasPercent {get{return Progress.HasPercent;}set{Progress.HasPercent=value;}}
        public int Percent {get{return Progress.Percent;}set{Progress.Percent=value;}}
        public bool HasBytes {get{return Progress.HasBytes;}set{Progress.HasBytes=value;}}
        public long DoneBytes {get{return Progress.DoneBytes;}set{Progress.DoneBytes=value;}}
        public long TotalBytes {get{return Progress.TotalBytes;}set{Progress.TotalBytes=value;}}
        public bool HasFiles {get{return Progress.HasFiles;}set{Progress.HasFiles=value;}}
        public long DoneFiles {get{return Progress.DoneFiles;}set{Progress.DoneFiles=value;}}
        public long TotalFiles {get{return Progress.TotalFiles;}set{Progress.TotalFiles=value;}}
    }
    class TaskJob {
        public string Title,Source,TargetId,DedupeKey;
        public Func<CancellationToken,Task> Action;
        public bool ManageGame,LibraryJob,Retryable;
        public Action Complete;
        public TaskRecord Record;
        public CancellationTokenSource Cts;
        public bool Canceled;
    }
    readonly List<TaskRecord> taskLog=new List<TaskRecord>();
    TaskRecord currentTask; int taskSerial;
    readonly Queue<TaskJob> taskQueue=new Queue<TaskJob>();
    TaskJob activeJob;
    string taskFocusId="";
    bool taskFloatCollapsed;
    DateTime taskFloatShowUntil=DateTime.MinValue;
    DispatcherTimer taskFloatTimer;
    StackPanel taskCenterHost;
    Button taskSideButton;
    const double TaskDoneFloatSeconds=6.0;
    static string TaskTime(DateTime t){return t.ToString("HH:mm:ss");}
    static string TaskBytes(long n){
        if(n<1024)return n+" B";
        if(n<1024L*1024)return (n/1024.0).ToString("0.0")+" KiB";
        if(n<1024L*1024*1024)return (n/1048576.0).ToString("0.0")+" MiB";
        return (n/1073741824.0).ToString("0.00")+" GiB";
    }
    static string TaskDuration(double seconds){
        if(seconds<0)return "";
        if(seconds<60)return Math.Max(0,Math.Ceiling(seconds)).ToString("0")+(I18n.IsEnglish?" s":" 秒");
        long whole=(long)Math.Ceiling(seconds);
        long m=whole/60,s=whole%60;
        return I18n.IsEnglish?(m+" min "+s+" s"):(m+" 分 "+s+" 秒");
    }
    // Legacy helper retained for dialogs that only need to hide the floating card.
    void HideTasks350(){CollapseTaskFloat();}
    void CollapseTaskFloat(){
        taskFloatCollapsed=true;taskFloatShowUntil=DateTime.MinValue;
        if(taskFloatTimer!=null)taskFloatTimer.Stop();
        var host=UI<Grid>("TaskPanelHost");if(host!=null)host.Visibility=Visibility.Collapsed;
    }
    void ShowTasks(){
        if(OverlayVisible)return;
        taskFloatCollapsed=false;
        var main=PrimaryTaskRecord();
        OpenTaskCenter(main==null?null:main.Id);
    }
    void OpenTaskCenter(string focusId){
        if(OverlayVisible)return;
        taskFocusId=focusId??"";
        downloadSection="tasks";downloadMode350="online";
        taskCenterHost=null;taskSideButton=null;
        var host=UI<Grid>("TaskPanelHost");if(host!=null)host.Visibility=Visibility.Collapsed;
        if(tab==8)DownloadPagePro();else Navigate(8);
    }
    TaskRecord SubmitTask(TaskJob job,bool fromRetry=false){
        if(job==null)return null;
        if(!String.IsNullOrEmpty(job.DedupeKey)){
            var existing=taskLog.FirstOrDefault(x=>x.DedupeKey==job.DedupeKey&&(x.Running||x.Status=="排队中"));
            if(existing!=null){taskFocusId=existing.Id;OpenTaskCenter(existing.Id);return existing;}
        }
        var rec=new TaskRecord{Id=(++taskSerial).ToString("D3"),Title=job.Title,Status="排队中",Stage=job.Title,Started=DateTime.Now,Running=false,Source=job.Source??"",TargetId=job.TargetId??"",DedupeKey=job.DedupeKey??""};
        rec.Job=job;job.Record=rec;
        if(job.Retryable)rec.Retry=new Action(()=>{
            if(rec.Running||rec.Status=="排队中")return;
            SubmitTask(new TaskJob{Title=job.Title,Source=job.Source,TargetId=job.TargetId,DedupeKey=job.DedupeKey,Action=job.Action,ManageGame=job.ManageGame,LibraryJob=job.LibraryJob,Retryable=job.Retryable,Complete=job.Complete},true);
        });
        taskLog.Insert(0,rec);
        while(taskLog.Count>60){int victim=-1;for(int i=taskLog.Count-1;i>=0;i--){var r=taskLog[i];if(!r.Running&&r.Status!="排队中"){victim=i;break;}}if(victim<0)break;taskLog.RemoveAt(victim);}
        taskQueue.Enqueue(job);
        taskFloatCollapsed=false;taskFloatShowUntil=DateTime.MinValue;
        RenderTaskViews();
        if(activeJob==null)StartNextTask();
        return rec;
    }
    void CancelQueuedTask(TaskRecord rec){
        if(rec==null)return;
        if(rec.Running){CancelTask(rec);return;}
        if(rec.Job!=null)rec.Job.Canceled=true;
        if(rec.Status=="排队中"){rec.Status="已取消";rec.Detail="已取消，可以重试";rec.Finished=DateTime.Now;}
        RenderTaskViews();
    }
    void CancelTask(TaskRecord rec){
        if(rec==null)return;
        if(rec.Running&&activeJob!=null&&activeJob.Record==rec){Cancel();return;}
        CancelQueuedTask(rec);
    }
    void StartNextTask(){
        if(activeJob!=null)return;
        while(taskQueue.Count>0){
            var job=taskQueue.Dequeue();
            if(job.Canceled||job.Record==null)continue;
            var rec=job.Record;
            job.Cts=new CancellationTokenSource();
            activeJob=job;work=job.Cts;currentTask=rec;
            cancelling=launching=false;report="";
            rec.Running=true;rec.Status="进行中";rec.Started=DateTime.Now;rec.Finished=default(DateTime);rec.Detail="";
            rec.Progress.Reset();rec.Stage=rec.Title;
            taskFocusId=rec.Id;taskFloatCollapsed=false;taskFloatShowUntil=DateTime.MinValue;
            if(taskFloatTimer!=null)taskFloatTimer.Stop();
            RenderTaskViews();RefreshUI();
            ExecuteJob(job);
            return;
        }
        work=null;activeJob=null;currentTask=null;
    }
    async void ExecuteJob(TaskJob job){
        var rec=job.Record;
        string problem="";bool loginError=false,success=false,canceled=false;
        try{
            await job.Action(job.Cts.Token);
            success=!job.Cts.IsCancellationRequested;
            if(!success)canceled=true;
        }catch(OperationCanceledException){canceled=true;}
        catch(Exception e){
            if(job.Cts.IsCancellationRequested)canceled=true;
            else{
                loginError=e is Auth.LoginError;
                bool expected=e is System.IO.IOException||e is System.IO.InvalidDataException||e is InvalidOperationException;
                problem=expected&&e.Message.Length<=200&&!e.Message.Contains("://")?e.Message:"请检查网络、本机目录和可用空间，然后再试。";
            }
        }
        string detail=problem!=""?problem:(canceled?"已取消，可以重试":"");
        FinishTaskRecord(rec,success?"已完成":(canceled?"已取消":"未完成"),detail);
        try{job.Cts.Dispose();}catch{}
        if(activeJob==job){activeJob=null;work=null;currentTask=null;}
        cancelling=launching=false;
        if(!success)report=canceled?"已取消，可以重试":"未完成";
        if(success&&rec.Status=="已完成"){taskFloatShowUntil=rec.Finished.AddSeconds(TaskDoneFloatSeconds);}
        if(exitAfterWork){if(activeJob==null&&taskQueue.Count==0){try{Close();}catch{}}return;}
        try{
            if(job.LibraryJob){
                shelfReport=success?report:detail;report="";
                RefreshUI();
                if(success&&job.Complete!=null&&!OverlayVisible)job.Complete();
            }else{
                await ReadState();
                if(success&&job.Complete!=null&&!OverlayVisible)job.Complete();
            }
            if(job.ManageGame&&success&&activeJob==null&&!exitAfterWork){gameHint=report;Navigate(6);}
            if(problem!=""&&!exitAfterWork&&OverlayVisible==false){
                DialogStart(loginError?"游戏账号未能核验":"这一步没有完成",problem);
                if(job.LibraryJob&&!loginError)DialogActions(ActionButton("返回开始游戏",Dismiss,true));
                else if(loginError||job.ManageGame)DialogActions(ActionButton("管理游戏账号",()=>{Dismiss();Navigate(6);},true));
                else DialogActions(ActionButton("返回",Dismiss),ActionButton("重试",()=>{Dismiss();if(rec.Retry!=null)RetryTask(rec);else SubmitTask(CloneJob(job));},true));
            }
        }catch(Exception e){
            problem=e.Message;
            DialogStart("这一步没有完成",e.Message.Length<=200?e.Message:"请稍后重试。");DialogActions(ActionButton("返回",Dismiss));
        }
        RenderTaskViews();
        StartNextTask();
        // When the queue is empty, arm the one-shot float dismissal for a completed task.
        if(activeJob==null&&taskLog.Any(x=>x.Status=="已完成")&&PrimaryTaskRecord()!=null&&PrimaryTaskRecord().Status=="已完成"){
            var main=PrimaryTaskRecord();
            if(!taskFloatCollapsed&&main.Finished>DateTime.MinValue)ArmTaskFloatTimer(main.Finished.AddSeconds(TaskDoneFloatSeconds));
        }
    }
    TaskJob CloneJob(TaskJob job){
        return new TaskJob{Title=job.Title,Source=job.Source,TargetId=job.TargetId,DedupeKey=job.DedupeKey,Action=job.Action,ManageGame=job.ManageGame,LibraryJob=job.LibraryJob,Retryable=job.Retryable,Complete=job.Complete};
    }
    void RetryTask(TaskRecord rec){
        if(rec==null||rec.Retry==null)return;
        var action=rec.Retry;action();
    }
    void FinishTaskRecord(TaskRecord rec,string status,string detail){
        if(rec==null)return;rec.Running=false;rec.Status=status;rec.Detail=detail;rec.Finished=DateTime.Now;
        RenderTaskViews();
    }
    void TaskWaiting(string stage){
        if(activeJob==null)return;var rec=activeJob.Record;
        rec.Status="等待确认";if(!String.IsNullOrEmpty(stage))rec.Stage=stage;
        taskFloatCollapsed=false;
        RenderTaskViews();
    }
    void TaskResume(string stage=null){
        if(activeJob==null)return;var rec=activeJob.Record;
        if(rec.Status!="等待确认")return;
        rec.Status="进行中";if(!String.IsNullOrEmpty(stage))rec.Stage=stage;
        RenderTaskViews();
    }
    async Task<bool> TaskConfirm(string title,string text,Action<StackPanel> body,string confirm,string cancel,string stage,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        TaskWaiting(String.IsNullOrEmpty(stage)?"等待确认":stage);
        var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        DialogStart(title,text);
        if(body!=null)body(Dialog);
        Action refuse=delegate{Dismiss();done.TrySetResult(false);};
        modalBack=refuse;
        DialogActions(ActionButton(String.IsNullOrEmpty(cancel)?"取消":cancel,refuse),ActionButton(confirm,delegate{Dismiss();done.TrySetResult(true);},true));
        using(ct.Register(()=>done.TrySetCanceled())){
            try{
                bool accepted=await done.Task;
                ct.ThrowIfCancellationRequested();
                return accepted;
            }finally{TaskResume();}
        }
    }
    void PaintLegacyProgress(string text,int value){
        var pt=LabelOf("ProgressText");if(pt==null)return;
        pt.Text=(text??"")+((value>0&&value<100)?"     "+value+"%":"");
        var lm=LabelOf("LibraryMessage");if(lm!=null)lm.Text=pt.Text;
        var meter=UI<ProgressBar>("LibraryMeter");if(meter!=null){meter.IsIndeterminate=value<0;meter.Value=Math.Max(0,Math.Min(100,value));}
        var bar=UI<ProgressBar>("Meter");if(bar!=null){bar.IsIndeterminate=value<0;bar.Value=Math.Max(0,Math.Min(100,value));}
    }
    void Progress(string text,int value){
        var rec=currentTask;
        if(rec!=null&&rec.Running){
            if(rec.Status=="等待确认")rec.Status="进行中";
            rec.Progress.ApplyPercent(text??rec.Title,value);
        }
        PaintLegacyProgress(text??"",value);
        RenderTaskViews();
    }
    void ProgressBytes(string text,long done,long total){
        var rec=currentTask;if(rec==null)return;
        rec.Progress.ApplyBytes(text??rec.Title,done,total);
        PaintLegacyProgress(text+(rec.HasPercent?"     "+rec.Percent+"%":""),rec.HasPercent?rec.Percent:-1);
        RenderTaskViews();
    }
    void ProgressFiles(string text,long done,long total){
        var rec=currentTask;if(rec==null)return;
        rec.Progress.ApplyFiles(text??rec.Title,done,total);
        PaintLegacyProgress(text+(rec.HasPercent?"     "+rec.Percent+"%":""),rec.HasPercent?rec.Percent:-1);
        RenderTaskViews();
    }
    // Kept for the launcher update download row and legacy callers.
    void RenderTaskPanel(){RenderTaskViews();}
    Button FindSideButton(string key){
        var list=UI<StackPanel>("PageSideList");if(list==null)return null;
        foreach(var b in list.Children.OfType<Button>()){if(AutomationProperties.GetAutomationId(b)==key)return b;}
        return null;
    }
    void UpdateTaskSideBadge(){
        if(taskSideButton==null)return;
        int active=taskLog.Count(x=>x.Running||x.Status=="排队中");
        string label=L("任务","Tasks")+(active>0?"  "+active:"");
        taskSideButton.Content=HomeText(label,14,taskSideButton.Foreground,true,false);
    }
    void RenderTaskViews(){
        UpdateTaskSideBadge();
        RefreshTaskFloatVisibility();
        if(taskCenterHost!=null&&tab==8&&downloadSection=="tasks"&&downloadMode350!="local")FillTaskCenter(taskCenterHost);
    }
    int TaskRank(TaskRecord rec){
        if(rec.Running&&rec.Status=="等待确认")return 0;
        if(rec.Running)return 1;
        if(rec.Status=="排队中")return 4;
        if(rec.Status=="已完成")return 3;
        return 2;
    }
    TaskRecord PrimaryTaskRecord(){
        TaskRecord best=null;int rank=99;
        foreach(var rec in taskLog){int r=TaskRank(rec);if(r<rank){rank=r;best=rec;}}
        return best;
    }
    void ArmTaskFloatTimer(DateTime until){
        taskFloatShowUntil=until;
        if(taskFloatTimer==null){
            taskFloatTimer=new DispatcherTimer(DispatcherPriority.Background,Dispatcher);
            taskFloatTimer.Tick+=(s,e)=>{taskFloatTimer.Stop();TaskFloatTimeout();};
        }
        taskFloatTimer.Stop();
        TimeSpan left=until-DateTime.Now;
        if(left<=TimeSpan.Zero){TaskFloatTimeout();return;}
        taskFloatTimer.Interval=left;taskFloatTimer.Start();
    }
    void TaskFloatTimeout(){
        taskFloatShowUntil=DateTime.MinValue;
        RefreshTaskFloatVisibility();
    }
    void RefreshTaskFloatVisibility(){
        var host=UI<Grid>("TaskPanelHost");if(host==null)return;
        if(tab==8||OverlayVisible||taskFloatCollapsed){host.Visibility=Visibility.Collapsed;return;}
        var main=PrimaryTaskRecord();
        bool update=updateDownload!=null;
        if(main==null&&!update){host.Visibility=Visibility.Collapsed;return;}
        if(main!=null&&main.Status=="已完成"){
            DateTime due=main.Finished>DateTime.MinValue?main.Finished.AddSeconds(TaskDoneFloatSeconds):DateTime.MinValue;
            if(DateTime.Now>=due){host.Visibility=Visibility.Collapsed;return;}
            ArmTaskFloatTimer(due);
        }
        host.Visibility=Visibility.Visible;
        FillTaskFloat(host);
    }
    string MoreTasksLabel(int count){return L("另有 "+count+" 项",count+" more");}
    void FillTaskFloat(Grid host){
        var main=PrimaryTaskRecord();
        int total=taskLog.Count;
        int others=main==null?0:Math.Max(0,total-1);
        UI<TextBlock>("TaskPanelTitle").Text=I18n.T("任务中心");
        string hint=L("点击查看全部任务","Open task center");
        if(others>0)hint+=" · "+MoreTasksLabel(others);
        if(main==null&&updateDownload!=null)hint=L("启动器更新下载","Launcher update download");
        UI<TextBlock>("TaskPanelHint").Text=hint;
        var close=Btn("TaskPanelClose");close.Content=L("收起","Collapse");
        var list=UI<StackPanel>("TaskList");list.Children.Clear();
        var footer=UI<StackPanel>("TaskPanelFooter");footer.Children.Clear();
        if(updateDownload!=null)list.Children.Add(Rule(UpdateDownloadRow(),7));
        if(main!=null){
            var card=new Border{Padding=new Thickness(12,9,12,9),BorderBrush=Palette.Border(),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Background=Palette.CardAlt(),Cursor=Cursors.Hand};
            card.MouseLeftButtonUp+=(s,e)=>{if(!OverlayVisible){OpenTaskCenter(main.Id);e.Handled=true;}};
            var sp=new StackPanel();
            var top=new DockPanel{LastChildFill=true};Add(top,HomeText(I18n.T(main.Title),14,Palette.Text(),true,true));
            var pill=StatusPill(main.Status,StateColor(main),StateSoftColor(main));pill.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(pill,Dock.Right);top.Children.Add(pill);sp.Children.Add(top);
            string stage=String.IsNullOrEmpty(main.Stage)?I18n.T("未知"):I18n.T(main.Stage);
            var sl=HomeText((I18n.IsEnglish?"Stage: ":"阶段：")+stage,12,Palette.Muted(),false,true);sl.Margin=new Thickness(0,5,0,2);sp.Children.Add(sl);
            sp.Children.Add(TaskBar(main));
            string line=(I18n.IsEnglish?"Progress: ":"总进度：")+(main.HasPercent?main.Percent+"%":I18n.T("未知"));
            if(main.HasFiles)line+=" · "+I18n.T("文件")+(I18n.IsEnglish?": ":"：")+main.DoneFiles+" / "+main.TotalFiles;
            sp.Children.Add(HomeText(line,12,Palette.Muted(),false,true));
            card.Child=sp;list.Children.Add(card);
        }
        var open=DsButton(L("查看全部","Open task center"),()=>{OpenTaskCenter(main==null?null:main.Id);},"secondary");TagAs(open,"task.openAll");
        open.HorizontalAlignment=HorizontalAlignment.Right;footer.Children.Add(open);
        I18n.Apply(host);
    }
    StackPanel UpdateDownloadRow(){
        var sp=new StackPanel();sp.Children.Add(HomeText(I18n.T("启动器更新下载"),13,Palette.Text(),true,false));
        var b=Act("update.cancel",L("取消启动器更新下载","Cancel launcher download"),CancelUpdateDownload,"secondary");b.Margin=new Thickness(0,5,0,0);b.HorizontalAlignment=HorizontalAlignment.Left;sp.Children.Add(b);return sp;
    }
    void FillTaskCenter(Panel host){
        host.Children.Clear();
        var intro=HomeText(I18n.T("显示本次运行期间的任务；缺少真实数据的字段标为未知。"),13,Palette.Muted(),false,true);intro.Margin=new Thickness(0,2,0,8);host.Children.Add(intro);
        if(updateDownload!=null){var w=Card350(UpdateDownloadRow(),new Thickness(14,11,14,11),true);w.Margin=new Thickness(0,0,0,10);host.Children.Add(w);}
        if(taskLog.Count==0){
            if(updateDownload==null)EmptyState(host,"暂无任务","准备游戏、下载资源或同步服务器时会在这里记录。");
        }
        AddTaskGroup(host,"等待确认",taskLog.Where(x=>x.Running&&x.Status=="等待确认").ToList());
        AddTaskGroup(host,"进行中",taskLog.Where(x=>x.Running&&x.Status!="等待确认").ToList());
        AddTaskGroup(host,"排队中",taskLog.Where(x=>!x.Running&&x.Status=="排队中").ToList());
        AddTaskGroup(host,"已完成",taskLog.Where(x=>!x.Running&&x.Status=="已完成").ToList());
        AddTaskGroup(host,"失败与取消",taskLog.Where(x=>!x.Running&&x.Status!="已完成"&&x.Status!="排队中").ToList());
        var clear=DsButton("清除已完成",()=>{taskLog.RemoveAll(x=>!x.Running&&x.Status=="已完成");taskFocusId="";RenderTaskViews();},"secondary");
        clear.IsEnabled=taskLog.Any(x=>!x.Running&&x.Status=="已完成");clear.Margin=new Thickness(0,12,0,0);
        host.Children.Add(clear);
        if(!String.IsNullOrEmpty(taskFocusId)){
            var target=host.Children.OfType<FrameworkElement>().FirstOrDefault(x=>String.Equals(x.Tag as string,taskFocusId));
            if(target!=null&&host.IsLoaded)Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{try{target.BringIntoView();}catch{}}));
        }
    }
    void AddTaskGroup(Panel host,string title,List<TaskRecord> items){
        if(items.Count==0)return;
        var head=HomeText(I18n.T(title)+" · "+items.Count,12,Palette.Subtle(),true,false);head.Margin=new Thickness(0,12,0,6);host.Children.Add(head);
        foreach(var rec in items)host.Children.Add(BuildTaskCard(rec));
    }
    Brush StateColor(TaskRecord rec){
        if(rec.Running&&rec.Status=="等待确认")return Palette.Warn();
        if(rec.Running)return Palette.Info();
        if(rec.Status=="已完成")return Palette.Good();
        if(rec.Status=="排队中")return Palette.Muted();
        return Palette.Bad();
    }
    Brush StateSoftColor(TaskRecord rec){
        if(rec.Running&&rec.Status=="等待确认")return Palette.WarnSoft();
        if(rec.Running)return Palette.InfoSoft();
        if(rec.Status=="已完成")return Palette.GoodSoft();
        if(rec.Status=="排队中")return Palette.CardAlt();
        return Palette.BadSoft();
    }
    ProgressBar TaskBar(TaskRecord rec){
        return new ProgressBar{Height=6,Minimum=0,Maximum=100,Value=rec.HasPercent?rec.Percent:0,IsIndeterminate=rec.Running&&rec.Status!="等待确认"&&!rec.HasPercent,Foreground=StateColor(rec),Background=Palette.CardAlt(),Margin=new Thickness(0,7,0,5)};
    }
    Border BuildTaskCard(TaskRecord rec){
        var sp=new StackPanel();
        var top=new DockPanel{LastChildFill=true};var title=HomeText(I18n.T(rec.Title),15,Palette.Text(),true,true);Add(top,title);
        var pill=StatusPill(rec.Status,StateColor(rec),StateSoftColor(rec));pill.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(pill,Dock.Right);top.Children.Add(pill);sp.Children.Add(top);
        var sep=I18n.IsEnglish?"  ·  ":"  ·  ";
        var id=HomeText(I18n.T("编号")+" "+rec.Id+sep+I18n.T("开始")+" "+TaskTime(rec.Started)+(rec.Finished>rec.Started?sep+I18n.T("结束")+" "+TaskTime(rec.Finished):""),11,Palette.Subtle(),false,true);id.Margin=new Thickness(0,2,0,6);sp.Children.Add(id);
        string stage=String.IsNullOrEmpty(rec.Stage)?(String.IsNullOrEmpty(rec.Detail)?I18n.T("未知"):rec.Detail):rec.Stage;
        string colon=I18n.IsEnglish?": ":"：";
        sp.Children.Add(HomeText(I18n.T("阶段")+colon+I18n.T(stage),12,Palette.Muted(),false,true));
        sp.Children.Add(TaskBar(rec));
        string percent=rec.HasPercent?(rec.Percent+"%"):I18n.T("未知");
        string files=rec.HasFiles?(rec.DoneFiles+" / "+rec.TotalFiles):I18n.T("未知");
        string bytes=rec.HasBytes?(TaskBytes(rec.DoneBytes)+" / "+(rec.TotalBytes>0?TaskBytes(rec.TotalBytes):I18n.T("未知"))):I18n.T("未知");
        string speed=I18n.T("未知"),eta=I18n.T("未知");
        if(rec.Running&&rec.Progress.SpeedFresh(DateTime.UtcNow)){
            double bps=rec.Progress.BytesPerSecond;
            speed=TaskBytes((long)bps)+"/s";
            if(rec.HasBytes&&rec.TotalBytes>0&&bps>0){double left=rec.TotalBytes>rec.DoneBytes?(rec.TotalBytes-rec.DoneBytes)/bps:0;eta=TaskDuration(left);}
        }
        sp.Children.Add(HomeText(I18n.T("总进度")+colon+percent+"   ·   "+I18n.T("文件")+colon+files,12,Palette.Muted(),false,true));
        sp.Children.Add(HomeText(I18n.T("数据量")+colon+bytes+"   ·   "+I18n.T("速度")+colon+speed+"   ·   "+I18n.T("剩余")+colon+eta,12,Palette.Muted(),false,true));
        if(!rec.Running&&!String.IsNullOrEmpty(rec.Detail)&&rec.Status!="已完成"&&rec.Status!="排队中"){
            var ex=new Expander{Header=HomeText(I18n.T("错误详情"),12,Palette.Bad(),true,false),IsExpanded=true,Foreground=Palette.Bad(),Margin=new Thickness(0,5,0,0),BorderThickness=new Thickness(0)};
            var body=new StackPanel();var msg=HomeText(I18n.T(rec.Detail),12,Palette.Muted(),false,true);msg.Margin=new Thickness(0,2,0,4);body.Children.Add(msg);
            var cp=DsButton("复制错误详情",()=>{try{Clipboard.SetText(rec.Detail);}catch{}} ,"link");cp.HorizontalAlignment=HorizontalAlignment.Left;body.Children.Add(cp);ex.Content=body;sp.Children.Add(ex);
        }
        var br=new WrapPanel{Margin=new Thickness(0,5,0,0)};
        if(rec.Running){
            var cancel=DsButton("取消任务",()=>CancelTask(rec),"secondary");cancel.IsEnabled=activeJob!=null&&activeJob.Record==rec&&!launching&&!cancelling;br.Children.Add(cancel);
        }else if(rec.Status=="排队中"){
            br.Children.Add(DsButton("取消任务",()=>CancelQueuedTask(rec),"secondary"));
        }
        if(!rec.Running&&rec.Retry!=null&&rec.Status!="排队中"){
            var retry=DsButton("重试",()=>RetryTask(rec),"secondary");br.Children.Add(retry);
        }
        if(br.Children.Count>0)sp.Children.Add(br);
        Border border;
        if(String.Equals(rec.Id,taskFocusId,StringComparison.Ordinal)){
            border=new Border{Child=sp,Padding=new Thickness(12,10,12,10),BorderBrush=Palette.Accent(),BorderThickness=new Thickness(2),CornerRadius=new CornerRadius(12),Margin=new Thickness(0,0,0,10)};
        }else border=Rule(sp,9);
        border.Tag=rec.Id;return border;
    }
}
}
