using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IO=System.IO.Path;

namespace Starpost {
sealed partial class MainWindow {
    MainWindow(Grid shell,string sandbox){
        preview=false;view=shell;Content=shell;distribution=new Distribution();
        prefs=new Preferences{folder=sandbox,servers=new List<ServerEntry>(),language="zh",theme="dark",accent="blue",follow=false,checkUpdates=false,standard=true,solo=false,loginModes=new Dictionary<string,string>(),bundled=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="Bundled Demo",address="",version="",source=""},standalone=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="Standalone Demo",address="",version="",source=""}};
        I18n.Configure("zh");tab=7;Width=1240;Height=760;
        On("Tasks",ShowTasks);On("TaskPanelClose",CollapseTaskFloat);
        On("PlayTab",()=>Navigate(7));On("SettingsTab",()=>Navigate(2));On("DownloadTab",()=>Navigate(8));On("ServerTab",()=>Navigate(3));
        ConnectLibrary();Navigate(7);
        if(GameRoot!=sandbox)throw new IOException("sandbox not selected: "+GameRoot);
    }
    static Grid LoadShellT(string file){using(var f=File.OpenRead(file))return (Grid)XamlReader.Load(f);}
    static MainWindow NewWindowT(string file,string dir){Directory.CreateDirectory(dir);return new MainWindow(LoadShellT(file),dir);}
    static void PumpT(){var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);}
    static void WaitT(Func<bool> check,int timeoutMs,string what){var watch=Stopwatch.StartNew();while(true){PumpT();if(check())return;if(watch.ElapsedMilliseconds>timeoutMs)throw new TimeoutException(what);Thread.Sleep(10);}}
    static void WaitTaskIdleT(MainWindow w){WaitT(()=>w.activeJob==null&&w.work==null&&w.currentTask==null&&w.taskQueue.Count==0,15000,"task queue idle");PumpT();Thread.Sleep(25);PumpT();}
    static void WalkT(DependencyObject node,Action<DependencyObject> visit){
        if(node==null)return;visit(node);
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)WalkT(child,visit);return;}
        var border=node as Border;if(border!=null){WalkT(border.Child,visit);return;}
        var content=node as ContentControl;if(content!=null){WalkT(content.Content as DependencyObject,visit);return;}
        var decorator=node as Decorator;if(decorator!=null)WalkT(decorator.Child,visit);
    }
    static void GatherT(DependencyObject node,StringBuilder sb){
        WalkT(node,delegate(DependencyObject d){var tb=d as TextBlock;if(tb!=null&&tb.Text!=null)sb.AppendLine(tb.Text);var b=d as Button;if(b!=null){var label=b.Content as string;if(label!=null)sb.AppendLine(label);}});
    }
    static string TextsT(DependencyObject root){var sb=new StringBuilder();GatherT(root,sb);return sb.ToString();}
    static Button FindButtonT(DependencyObject root,string label){Button hit=null;WalkT(root,delegate(DependencyObject d){if(hit!=null)return;var b=d as Button;if(b!=null&&(b.Content as string)==label)hit=b;});return hit;}
    static Button ClickButtonT(Button b,string what){if(b==null)throw new Exception("missing button: "+what);if(!b.IsEnabled)throw new Exception("disabled button: "+what);b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));PumpT();return b;}
    static void ClickT(DependencyObject root,string label){ClickButtonT(FindButtonT(root,label),label);}
    static Button NamedButtonT(DependencyObject root,string name){Button hit=null;WalkT(root,delegate(DependencyObject d){var b=d as Button;if(b!=null&&b.Name==name)hit=b;});return hit;}
    static Button TagButtonT(DependencyObject root,string tag){Button hit=null;WalkT(root,delegate(DependencyObject d){var b=d as Button;if(hit==null&&b!=null&&(b.Tag as string)==tag)hit=b;});return hit;}
    static DependencyObject CardT(DependencyObject root,string id){DependencyObject hit=null;WalkT(root,delegate(DependencyObject d){var fe=d as FrameworkElement;if(hit==null&&fe!=null&&(fe.Tag as string)==id)hit=d;});return hit;}
    static void ClickCardT(DependencyObject host,string id,string label){var card=CardT(host,id);if(card==null)throw new Exception("missing task card "+id);ClickT(card,label);}
    static TaskCompletionSource<bool> GateT(){return new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);}
    static string SnapT(Grid shell,string folder,string label){
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();PumpT();
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();
        var bmp=new RenderTargetBitmap(1240,760,96,96,PixelFormats.Pbgra32);bmp.Render(shell);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        string path=IO.Combine(folder,label+".png");using(var dest=File.Create(path))png.Save(dest);return path;
    }
    static void StopTimerT(MainWindow w){if(w.taskFloatTimer!=null)w.taskFloatTimer.Stop();}

    static void TestTaskCoreT(string shellFile,string root,string pictures){
        var w=NewWindowT(shellFile,IO.Combine(root,"core"));
        var g1=GateT();var s1=GateT();var g2=GateT();var s2=GateT();var g3=GateT();var s3=GateT();
        w.RunTask("任务一",async ct=>{s1.TrySetResult(true);await g1.Task;ct.ThrowIfCancellationRequested();},false,false,null,false,"test","t1","k1");
        WaitT(()=>s1.Task.IsCompleted,4000,"first task started");PumpT();
        var r1=w.taskLog.First(x=>x.Title=="任务一");
        CheckTask370.That(w.activeJob!=null&&w.work!=null&&w.currentTask==r1&&r1.Running&&r1.Status=="进行中","first task is the single active task");
        CheckTask370.That(w.taskLog.Count==1&&w.taskQueue.Count==0&&w.taskFloatTimer==null,"no timer runs for an active task");
        w.RunTask("任务二",async ct=>{s2.TrySetResult(true);await g2.Task;ct.ThrowIfCancellationRequested();},false,false,null,false,"test","t2","k2");PumpT();
        var r2=w.taskLog.First(x=>x.Title=="任务二");
        CheckTask370.That(w.taskLog.Count==2&&w.taskQueue.Count==1&&r2.Status=="排队中"&&!r2.Running&&s2.Task.IsCompleted==false&&w.currentTask==r1,"second task queues and does not start concurrently");
        var host=w.UI<Grid>("TaskPanelHost");
        w.view.Measure(new Size(1240,760));w.view.Arrange(new Rect(0,0,1240,760));w.view.UpdateLayout();PumpT();
        CheckTask370.That(host.Visibility==Visibility.Visible&&host.HorizontalAlignment==HorizontalAlignment.Right&&host.VerticalAlignment==VerticalAlignment.Stretch,"active task float is visible at the right edge");
        CheckTask370.That(Math.Abs(host.Width-392)<0.01&&host.Margin.Left==0&&host.Margin.Top==88&&host.Margin.Right==16&&host.Margin.Bottom==16&&Panel.GetZIndex(host)==40,"task float keeps width 392, margin 0/88/16/16 and ZIndex 40");
        CheckTask370.That(TextsT(host).Contains("任务一")&&TextsT(host).Contains("另有 1 项"),"task float shows active title and remaining count");
        SnapT(w.view,pictures,"370-task-float");
        ClickButtonT(NamedButtonT(w.view,"TaskPanelClose"),"TaskPanelClose");PumpT();
        CheckTask370.That(host.Visibility==Visibility.Collapsed&&w.taskFloatCollapsed,"collapse hides the task float and records collapsed state");
        w.RunTask("任务三",async ct=>{s3.TrySetResult(true);await g3.Task;ct.ThrowIfCancellationRequested();},false,false,null,false,"test","t3","k3");PumpT();
        var r3=w.taskLog.First(x=>x.Title=="任务三");
        CheckTask370.That(w.taskLog.Count==3&&w.taskQueue.Count==2&&host.Visibility==Visibility.Visible&&!w.taskFloatCollapsed,"new task restores a collapsed float");
        w.RunTask("重复任务一",async ct=>{await Task.Yield();},false,false,null,false,"test","t1","k1");PumpT();
        CheckTask370.That(w.taskLog.Count(x=>x.Title=="重复任务一")==0&&w.taskLog.Count(x=>x.Title=="任务一")==1&&w.taskFocusId==r1.Id,"dedupe focuses the running task and adds none");
        CheckTask370.That(w.tab==8&&w.taskCenterHost!=null&&w.downloadSection=="tasks","dedupe opens the full task center");
        w.RunTask("重复任务二",async ct=>{await Task.Yield();},false,false,null,false,"test","t2","k2");PumpT();
        CheckTask370.That(w.taskLog.Count==3&&w.taskFocusId==r2.Id,"dedupe also finds a queued task without adding one");
        string center=TextsT(w.taskCenterHost);
        CheckTask370.That(center.Contains("任务一")&&center.Contains("任务二")&&center.Contains("任务三")&&center.Contains("进行中 · 1")&&center.Contains("排队中 · 2"),"task center lists active and queued groups with counts");
        SnapT(w.view,pictures,"370-task-center");
        CheckTask370.That(host.Visibility==Visibility.Collapsed,"task center is a full page and hides the floating card");
        string[] tabs={"PlayTab","DownloadTab","ServerTab","SettingsTab","Profile"};
        foreach(string key in tabs)CheckTask370.That(w.Btn(key).IsEnabled,"navigation tab stays enabled during a task: "+key);
        ClickButtonT(w.Btn("SettingsTab"),"SettingsTab");
        CheckTask370.That(w.tab==2&&w.work!=null,"settings opens while a task is still active");
        ClickButtonT(w.Btn("PlayTab"),"PlayTab");PumpT();
        CheckTask370.That(w.tab==7&&w.work!=null&&w.UI<FrameworkElement>("LibraryView").IsEnabled&&w.UI<FrameworkElement>("ShelfFrame").IsEnabled&&w.UI<FrameworkElement>("GameFocus").IsEnabled,"version library stays enabled and browsable during a task");
        ClickButtonT(w.Btn("Tasks"),"Tasks");PumpT();
        CheckTask370.That(w.tab==8&&w.taskCenterHost!=null,"top Tasks button opens the task center");
        ClickCardT(w.taskCenterHost,r2.Id,"取消任务");PumpT();
        CheckTask370.That(r2.Status=="已取消"&&r2.Detail=="已取消，可以重试"&&!r2.Running,"queued task cancels with retryable detail");
        ClickCardT(w.taskCenterHost,r3.Id,"取消任务");PumpT();
        CheckTask370.That(r3.Status=="已取消"&&w.taskQueue.Count==2&&w.currentTask==r1,"other queued task cancels while active task stays current");
        g1.TrySetResult(true);WaitTaskIdleT(w);
        CheckTask370.That(r1.Status=="已完成"&&r2.Status=="已取消"&&r3.Status=="已取消"&&!s2.Task.IsCompleted&&!s3.Task.IsCompleted,"canceling queued tasks means they never execute");
        CheckTask370.That(w.activeJob==null&&w.work==null&&w.currentTask==null&&w.taskQueue.Count==0,"queue drains to idle without starting cancelled jobs");

        var never=GateT();var s4=GateT();
        w.RunTask("可取消任务",async ct=>{s4.TrySetResult(true);var hold=GateT();using(ct.Register(()=>hold.TrySetCanceled())){await hold.Task;}},false,false,null,true,"test","t4","k4");
        WaitT(()=>s4.Task.IsCompleted,4000,"cancellable task started");var r4=w.taskLog.First(x=>x.Title=="可取消任务");
        w.ShowTasks();PumpT();ClickCardT(w.taskCenterHost,r4.Id,"取消任务");
        WaitTaskIdleT(w);
        CheckTask370.That(r4.Status=="已取消"&&r4.Detail=="已取消，可以重试"&&!w.cancelling&&!w.OverlayVisible,"canceling the running task ends it as canceled with retryable detail");

        int tries=0;
        w.RunTask("重试任务",async ct=>{tries++;await Task.Yield();if(tries==1)throw new InvalidOperationException("fixture retry failure");},false,false,null,true,"test","t5","k5");
        WaitT(()=>w.OverlayVisible,5000,"failure dialog");PumpT();
        var failed=w.taskLog.First(x=>x.Title=="重试任务");
        string failDlg=TextsT(w.Dialog)+"\n"+TextsT(w.UI<StackPanel>("DialogFooter"));
        CheckTask370.That(failed.Status=="未完成"&&failed.Detail=="fixture retry failure"&&failDlg.Contains("这一步没有完成")&&failDlg.Contains("fixture retry failure")&&failDlg.Contains("重试"),"failure records safe detail and opens a retry dialog");
        ClickT(w.UI<StackPanel>("DialogFooter"),"重试");
        WaitT(()=>tries==2&&w.activeJob==null&&!w.OverlayVisible,8000,"retry completes");WaitTaskIdleT(w);
        var retried=w.taskLog.First(x=>x.Title=="重试任务"&&x.Status=="已完成");
        CheckTask370.That(tries==2&&retried!=null&&failed.Status=="未完成"&&w.taskLog.Count(x=>x.Title=="重试任务")==2,"retry adds a new completed record and keeps failure history");

        bool accepted=false;
        w.RunTask("确认接受",async ct=>{accepted=await w.TaskConfirm("确认测试","请确认继续。",delegate(StackPanel panel){panel.Children.Add(Copy("确认内容",14,Palette.Text()));},"确认","取消","等待确认测试",ct);if(!accepted)throw new OperationCanceledException(ct);},false,false,null,true,"test","t6","k6");
        WaitT(()=>w.OverlayVisible&&w.taskLog.Any(x=>x.Title=="确认接受"&&x.Status=="等待确认"),4000,"confirm waiting state");PumpT();
        var confirmed=w.taskLog.First(x=>x.Title=="确认接受");
        CheckTask370.That(confirmed.Running&&confirmed.Status=="等待确认"&&confirmed.Stage=="等待确认测试"&&w.work!=null,"TaskConfirm marks the task as waiting for confirmation");
        string confirmDlg=TextsT(w.Dialog)+"\n"+TextsT(w.UI<StackPanel>("DialogFooter"));
        CheckTask370.That(confirmDlg.Contains("确认测试")&&confirmDlg.Contains("请确认继续。")&&confirmDlg.Contains("确认内容")&&FindButtonT(w.UI<StackPanel>("DialogFooter"),"确认")!=null&&FindButtonT(w.UI<StackPanel>("DialogFooter"),"取消")!=null,"TaskConfirm renders the body and action labels");
        SnapT(w.view,pictures,"370-task-confirm");
        ClickT(w.UI<StackPanel>("DialogFooter"),"确认");WaitTaskIdleT(w);
        CheckTask370.That(accepted&&confirmed.Status=="已完成"&&!w.OverlayVisible,"confirm resumes and completes the task");

        bool accepted2=true;
        w.RunTask("确认拒绝",async ct=>{accepted2=await w.TaskConfirm("拒绝测试","请取消此操作。",null,"确认","取消","等待确认拒绝",ct);if(!accepted2)throw new OperationCanceledException(ct);},false,false,null,true,"test","t7","k7");
        WaitT(()=>w.OverlayVisible&&w.taskLog.Any(x=>x.Title=="确认拒绝"&&x.Status=="等待确认"),4000,"refuse waiting state");PumpT();
        var refused=w.taskLog.First(x=>x.Title=="确认拒绝");
        ClickT(w.UI<StackPanel>("DialogFooter"),"取消");WaitTaskIdleT(w);
        CheckTask370.That(!accepted2&&refused.Status=="已取消"&&refused.Detail=="已取消，可以重试"&&!w.OverlayVisible,"refusing confirmation cancels the task without finishing its action");

        w.ShowTasks();PumpT();
        int completed=w.taskLog.Count(x=>x.Status=="已完成");int total=w.taskLog.Count;
        string before=TextsT(w.taskCenterHost);
        CheckTask370.That(completed>=3&&before.Contains("已完成 · "+completed)&&before.Contains("失败与取消 · ")&&!before.Contains("等待确认 ·"),"task center groups completed and failed/canceled records");
        var clear=FindButtonT(w.taskCenterHost,"清除已完成");
        CheckTask370.That(clear!=null&&clear.IsEnabled,"clear completed is enabled when completed records exist");
        ClickButtonT(clear,"清除已完成");PumpT();
        CheckTask370.That(w.taskLog.Count==total-completed&&w.taskLog.All(x=>x.Status!="已完成")&&w.taskLog.Any(x=>x.Status=="未完成")&&w.taskLog.Any(x=>x.Status=="已取消"),"clear completed removes only completed records");
        var clearAfter=FindButtonT(w.taskCenterHost,"清除已完成");
        CheckTask370.That(clearAfter!=null&&!clearAfter.IsEnabled,"clear completed disables when none remain");
        StopTimerT(w);
    }

    static void TestTaskTimerT(string shellFile,string root){
        var w=NewWindowT(shellFile,IO.Combine(root,"timer"));
        w.RunTask("瞬时完成任务",async ct=>{await Task.Yield();},false,false,null,false,"test","timer","timer");
        WaitT(()=>w.taskLog.Count==1&&w.taskLog[0].Status=="已完成",4000,"quick task completed");
        WaitT(()=>w.taskFloatTimer!=null,2000,"completion float timer armed");
        var rec=w.taskLog[0];
        CheckTask370.That(w.taskFloatTimer.Interval.TotalSeconds<=6.01&&w.taskFloatTimer.Interval.TotalSeconds>0,"completion float timer is a single deadline up to six seconds");
        CheckTask370.That(w.UI<Grid>("TaskPanelHost").Visibility==Visibility.Visible,"completed task float is shown until its deadline");
        WaitT(()=>!w.taskFloatTimer.IsEnabled,9000,"one-shot timer ticks");
        WaitT(()=>w.UI<Grid>("TaskPanelHost").Visibility==Visibility.Collapsed,1500,"completed float hides at deadline");
        Thread.Sleep(350);PumpT();
        CheckTask370.That(!w.taskFloatTimer.IsEnabled&&w.work==null&&w.UI<Grid>("TaskPanelHost").Visibility==Visibility.Collapsed,"completed float does not restart a polling timer");
        StopTimerT(w);
    }

    static void TestNewVersionQueueT(string shellFile,string root,string pictures){
        var w=NewWindowT(shellFile,IO.Combine(root,"versions"));
        w.catalog360=new Engine.LibraryVersionInfo[]{new Engine.LibraryVersionInfo{Id="1.21.1",Type="release",Category="release",ReleaseTime="2024-08-08T12:00:00Z",Supported=true}};
        var gate=GateT();var started=GateT();
        w.RunTask("阻塞任务",async ct=>{started.TrySetResult(true);await gate.Task;ct.ThrowIfCancellationRequested();},false,false,null,false,"test","blocker","blocker");
        WaitT(()=>started.Task.IsCompleted,4000,"blocker started");
        string name="任务新建版本";
        w.StartWizard(false,"1.21.1");PumpT();
        var loader=TagButtonT(w.UI<StackPanel>("PlanBody"),"loader:Vanilla");
        CheckTask370.That(loader!=null&&loader.IsEnabled,"vanilla loader is available for the selected offline version");
        ClickButtonT(loader,"loader:Vanilla");PumpT();
        var next=FindButtonT(w.UI<StackPanel>("PlanFooter"),"下一步");
        CheckTask370.That(next!=null&&next.IsEnabled,"wizard advances after choosing vanilla");
        ClickButtonT(next,"下一步");PumpT();
        TextBox nameBox=null;WalkT(w.UI<StackPanel>("PlanBody"),delegate(DependencyObject d){var box=d as TextBox;if(box!=null&&box.Name=="WizardNameBox")nameBox=box;});
        CheckTask370.That(nameBox!=null,"wizard exposes the editable name box");
        nameBox.Text=name;PumpT();
        SnapT(w.view,pictures,"370-new-version-wizard");
        Button create=FindButtonT(w.UI<StackPanel>("PlanFooter"),"创建版本");
        CheckTask370.That(create!=null&&create.IsEnabled,"wizard offers create version on the confirmation step");
        ClickButtonT(create,"创建版本");PumpT();
        var queued=w.taskLog.FirstOrDefault(x=>x.Title=="正在建立独立目录");
        int unreadable;var before=Library.List(w.GameRoot,out unreadable);
        CheckTask370.That(queued!=null&&queued.Status=="排队中"&&queued.Running==false&&w.currentTask.Title=="阻塞任务","create version enters the queue behind the active task");
        CheckTask370.That(before.All(x=>x.name!=name)&&w.prefs.libraryId==null,"queued create does not write a version or select it");
        gate.TrySetResult(true);
        WaitT(()=>w.taskLog.Any(x=>x.Title=="正在建立独立目录"&&x.Status=="已完成")&&w.activeJob==null&&w.taskQueue.Count==0,15000,"create version finishes");WaitTaskIdleT(w);
        var made=Library.List(w.GameRoot,out unreadable).FirstOrDefault(x=>x.name==name);
        CheckTask370.That(made!=null&&made.mc=="1.21.1"&&made.loader==""&&Directory.Exists(IO.Combine(w.GameRoot,"library",made.id))&&Directory.Exists(IO.Combine(w.GameRoot,"library",made.id,"game")),"completed queued task creates an independent vanilla version directory");
        CheckTask370.That(w.prefs.libraryId==made.id&&w.taskLog.First(x=>x.Title=="正在建立独立目录").Status=="已完成","new version becomes selected and its task completes");
        CheckTask370.That(TextsT(w.UI<FrameworkElement>("Shelf")).Contains(name),"version library refreshes after the queued create completes");
        CheckTask370.That(File.ReadAllText(SettingsFile,Encoding.UTF8).Contains(made.id),"selected new version is saved to preferences");
        StopTimerT(w);
    }

    static void TestPackConfirmT(string shellFile,string root){
        var w=NewWindowT(shellFile,IO.Combine(root,"pack"));
        var hit=new PackSearchHit{ProjectId="abcd1234",Title="TaskPack",Description="offline fixture",Author="Fixture",IconUrl="",Updated="",Categories=new string[0],Downloads=1,Follows=1};
        var version=new PackVersion{Id="efgh5678",ProjectId="abcd1234",Name="TaskPack 1.0",VersionNumber="1.0",Type="release",Date="",FileName="TaskPack-1.0.mrpack",Url="https://cdn.modrinth.com/data/abcd1234/versions/efgh5678/TaskPack-1.0.mrpack",Sha512=new string('A',128),GameVersions=new[]{"1.21.1"},Loaders=new[]{"fabric"},Size=100};
        string cache=IO.Combine(w.GameRoot,"cache","packs");
        w.PackDownloadInstall(hit,version);
        WaitT(()=>w.OverlayVisible&&w.taskLog.Any(x=>x.Title.StartsWith("下载整合包")&&x.Status=="等待确认"),4000,"pack confirmation task");PumpT();
        var rec=w.taskLog.First(x=>x.Title.StartsWith("下载整合包"));
        string dlg=TextsT(w.Dialog)+"\n"+TextsT(w.UI<StackPanel>("DialogFooter"));
        CheckTask370.That(rec.Running&&rec.Status=="等待确认"&&rec.Stage=="等待确认下载整合包"&&w.work!=null,"modpack download waits for confirmation inside a unified task");
        CheckTask370.That(dlg.Contains("确认下载此整合包？")&&dlg.Contains("TaskPack")&&dlg.Contains("TaskPack-1.0.mrpack")&&FindButtonT(w.UI<StackPanel>("DialogFooter"),"下载并查看导入预览")!=null&&FindButtonT(w.UI<StackPanel>("DialogFooter"),"取消")!=null,"modpack confirmation shows version and explicit download action");
        CheckTask370.That(!Directory.Exists(cache)||Directory.GetFiles(cache,"*",SearchOption.AllDirectories).Length==0,"no modpack bytes are written before confirmation");
        ClickT(w.UI<StackPanel>("DialogFooter"),"取消");WaitTaskIdleT(w);
        CheckTask370.That(rec.Status=="已取消"&&rec.Detail=="已取消，可以重试"&&!w.OverlayVisible&&w.prefs.libraryId==null,"cancelled modpack download records cancellation and changes no version");
        CheckTask370.That(!Directory.Exists(cache)||Directory.GetFiles(cache,"*",SearchOption.AllDirectories).Length==0,"cancelled modpack download leaves no cached file");
        StopTimerT(w);
    }

    static void TestStandaloneSyncCancelT(string shellFile,string root){
        var w=NewWindowT(shellFile,IO.Combine(root,"sync-cancel"));
        w.prefs.standard=false;w.prefs.solo=true;w.prefs.selected=null;
        w.prefs.standalone=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="独立同步测试",address="",version="1.21.1",source="",installed=null,digest=null};
        w.SyncServer(false);
        WaitT(()=>w.OverlayVisible&&w.taskLog.Any(x=>x.Title=="准备同步服务器"&&x.Status=="等待确认"),4000,"sync confirmation task");PumpT();
        var rec=w.taskLog.First(x=>x.Title=="准备同步服务器");
        string dlg=TextsT(w.Dialog)+"\n"+TextsT(w.UI<StackPanel>("DialogFooter"));
        CheckTask370.That(rec.Status=="等待确认"&&rec.Stage=="等待确认同步原版"&&dlg.Contains("同步原版到本机")&&FindButtonT(w.UI<StackPanel>("DialogFooter"),"游戏已关闭，继续")!=null&&FindButtonT(w.UI<StackPanel>("DialogFooter"),"取消")!=null,"vanilla server sync waits for confirmation in the same task");
        ClickT(w.UI<StackPanel>("DialogFooter"),"取消");WaitTaskIdleT(w);
        CheckTask370.That(rec.Status=="已取消"&&rec.Detail=="已取消，可以重试"&&!w.OverlayVisible,"cancelled server sync ends as a retryable cancellation");
        CheckTask370.That(w.prefs.standalone.installed==null&&w.prefs.standalone.digest==null&&Library.ForServer(w.GameRoot,w.prefs.standalone.id,"1.21.1","")==null,"cancelled server sync writes no installed state or version");
        StopTimerT(w);
    }

    static void TestStandaloneSyncRunningT(string shellFile,string root){
        var w=NewWindowT(shellFile,IO.Combine(root,"sync-running"));
        w.prefs.standard=false;w.prefs.solo=true;w.prefs.selected=null;
        var item=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="运行冲突测试",address="",version="1.21.1",source="",installed=null,digest=null};
        w.prefs.standalone=item;
        var p=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="受管运行中",mc="1.21.1",loader="",external="",serverId=item.id};
        Library.Create(w.GameRoot,p,null,null,CancellationToken.None,null);
        var before=Library.ForServer(w.GameRoot,item.id,"1.21.1","");
        CheckTask370.That(before!=null&&before.id==p.id,"server bridge binds a version to the standalone server id");
        var psi=new ProcessStartInfo("ping.exe","-n 30 127.0.0.1"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true};
        var proc=Process.Start(psi);
        try{
            w.games[p.id]=proc;
            w.SyncServer(false);
            WaitT(()=>w.OverlayVisible,6000,"running conflict dialog");PumpT();
            var rec=w.taskLog.First(x=>x.Title=="准备同步服务器");
            CheckTask370.That(rec.Status=="未完成"&&rec.Detail=="本版本正在运行，请先退出游戏。","sync refuses a running managed version before applying changes");
            CheckTask370.That(TextsT(w.Dialog).Contains("本版本正在运行，请先退出游戏。"),"running conflict is shown in the failure dialog");
            ClickT(w.UI<StackPanel>("DialogFooter"),"返回");PumpT();WaitTaskIdleT(w);
            CheckTask370.That(!w.OverlayVisible&&item.installed==null&&item.digest==null&&Library.ForServer(w.GameRoot,item.id,"1.21.1","").id==p.id,"running conflict changes no server or version state");
        }finally{try{if(proc!=null&&!proc.HasExited)proc.Kill();}catch{}try{if(proc!=null)proc.Dispose();}catch{}}
        StopTimerT(w);
    }

    public static void TestTask370(string shellFile,string root,string pictures){
        Directory.CreateDirectory(root);Directory.CreateDirectory(pictures);
        TestTaskCoreT(shellFile,root,pictures);
        TestTaskTimerT(shellFile,root);
        TestNewVersionQueueT(shellFile,root,pictures);
        TestPackConfirmT(shellFile,root);
        TestStandaloneSyncCancelT(shellFile,root);
        TestStandaloneSyncRunningT(shellFile,root);
    }
}
static class CheckTask370 {
    static int n;
    internal static void That(bool condition,string what){if(!condition)throw new Exception("ASSERT "+what);n++;Console.WriteLine("PASS "+what);}
    [STAThread] public static int Main(string[] args){
        try{
            var app=new Application();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            app.DispatcherUnhandledException+=(sender,ev)=>{
                Console.Error.WriteLine("DISPATCHER "+ev.Exception.GetType().FullName+": "+ev.Exception.Message);
                Console.Error.WriteLine("STACK "+ev.Exception.StackTrace);ev.Handled=true;
            };
            AppDomain.CurrentDomain.UnhandledException+=(sender,ev)=>{var ex=ev.ExceptionObject as Exception;Console.Error.WriteLine("UNHANDLED "+(ex==null?"unknown":ex.GetType().FullName+": "+ex.Message));if(ex!=null)Console.Error.WriteLine("STACK "+ex.StackTrace);};
            MainWindow.TestTask370(args[1],IO.Combine(args[0],"TaskSandbox"),args[2]);
            Console.WriteLine("Total "+n);return 0;
        }catch(Exception ex){
            Console.Error.WriteLine("FAIL "+ex.GetType().FullName+": "+ex.Message);
            Console.Error.WriteLine("STACK "+ex.StackTrace);Console.WriteLine("Total "+n);return 1;
        }
    }
}
}
