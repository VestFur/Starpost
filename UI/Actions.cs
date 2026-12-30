using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Starpost {
sealed partial class MainWindow {
    void Cancel(){
        if(work==null||launching||cancelling)return;
        cancelling=true;Dismiss();RefreshUI();
        work.Cancel();
    }
    void Progress(string text,int value){
        LabelOf("ProgressText").Text=text+(value>0&&value<100?"     "+value+"%":"");
        var bar=UI<ProgressBar>("Meter");
        bar.IsIndeterminate=value<0;bar.Value=Math.Max(0,Math.Min(100,value));
    }
    async void RunTask(string title,Func<CancellationToken,Task> action){
        if(work!=null||OverlayVisible||preview)return;
        Navigate(0);reading++;
        var task=new CancellationTokenSource();work=task;
        cancelling=launching=false;report="";
        Progress(title,-1);RefreshUI();
        string problem=null;
        try{
            await action(task.Token);
        }catch(OperationCanceledException){report="已取消，可以重试";}
        catch(Exception e){
            if(task.IsCancellationRequested)report="已取消，可以重试";
            else{
                bool expected=e is IOException||e is InvalidDataException||e is InvalidOperationException;
                problem=expected&&e.Message.Length<=200&&!e.Message.Contains("://")?e.Message:"请检查网络、本机目录和可用空间，然后再试。";
                report="未完成";
            }
        }
        {
            Dismiss();task.Dispose();work=null;launching=cancelling=false;
            if(exitAfterWork)Close();
            else{
                await ReadState();
                if(problem!=null&&work==null&&!exitAfterWork){
                    DialogStart("这一步没有完成",problem);
                    DialogActions(ActionButton("返回",Dismiss),ActionButton("重试",()=>{Dismiss();RunTask(title,action);},true));
                }
            }
        }
    }
    void Login(){
        if(!Configured){
            Notice("暂时还不能登录","登录需要发行方获得应用授权。你可以先下载游戏、安装优化包和检查更新。登录开放后，请使用拥有 Java 版的微软账号。");
            return;
        }
        RunTask("连接微软登录",async ct=>{
            var account=await SignIn(ct);
            if(account!=null){saved=account.Name;report="已登录";account=null;}
        });
    }
    async Task<GameAccount> SignIn(CancellationToken ct){
        Progress("等待微软登录",-1);
        var result=await Task.Run(()=>Auth.SignIn(Home,distribution.clientId,(url,code)=>{
            Dispatcher.Invoke(new Action(()=>{if(!ct.IsCancellationRequested&&work!=null)DevicePage(url,code);}));
        },ct),ct);
        Dismiss();ct.ThrowIfCancellationRequested();
        return result;
    }
    void Primary(){
        if(work!=null){Cancel();return;}
        if(SelectedServer!=null){SyncServer(ready&&Configured);return;}
        if(!ready){RunTask("准备下载",InstallOnly);return;}
        if(!Configured){CheckUpdates();return;}
        RunTask("准备进入游戏",Play);
    }
    void CheckUpdates(){
        if(SelectedServer!=null){SyncServer(false);return;}
        if(prefs.optimized&&ready){
            RunTask("检查游戏与优化更新",InstallOnly);
            return;
        }
        RunTask("查询游戏正式版",async ct=>{
            string latest=await Task.Run(()=>Engine.Latest(ct),ct);
            ct.ThrowIfCancellationRequested();
            if(!VersionOk(latest))throw new InvalidDataException("无法核对游戏版本。");
            if(prefs.follow){
                prefs.latest=latest;SavePreferences();
                if(!await Task.Run(()=>Engine.Ready(GameRoot,latest,false),ct)){
                    await InstallVersion(latest,ct);
                    return;
                }
            }
            report=latest==CurrentVersion?"当前已是最新正式版":"最新正式版 "+latest+"，已保留群服版";
        });
    }
    async Task InstallVersion(string version,CancellationToken ct){
        var current=work;
        Progress("核对游戏文件",0);
        string directory=GameRoot;
        bool mod=prefs.optimized;
        Engine.Channel=prefs.channel;
        string result=await Task.Run(()=>Engine.Install(directory,version,mod,(text,percent)=>{
            Dispatcher.BeginInvoke(new Action(()=>{
                if(current==work&&!ct.IsCancellationRequested&&!launching)Progress(text,percent);
            }));
        },ct),ct);
        ct.ThrowIfCancellationRequested();
        report=result;ready=true;
    }
    async Task InstallOnly(CancellationToken ct){
        if(prefs.follow){
            Progress("查询最新正式版",-1);
            string latest=await Task.Run(()=>Engine.Latest(ct),ct);
            ct.ThrowIfCancellationRequested();
            if(!VersionOk(latest))throw new InvalidDataException("无法核对游戏版本。");
            prefs.latest=latest;SavePreferences();
        }
        await InstallVersion(CurrentVersion,ct);
    }
    async Task Play(CancellationToken ct){
        if(!Configured)throw new InvalidOperationException("登录暂未开放。");
        GameAccount account=null;
        try{
            if(saved!=""){
                Progress("确认游戏账号",-1);
                account=await Task.Run(()=>Auth.Refresh(Home,distribution.clientId,ct),ct);
            }
            if(account==null)account=await SignIn(ct);
            ct.ThrowIfCancellationRequested();
            saved=account.Name;
            await InstallOnly(ct);
            ct.ThrowIfCancellationRequested();
            launching=true;RefreshUI();Progress("正在启动游戏",-1);
            var game=await Task.Run(()=>Engine.Launch(GameRoot,CurrentVersion,prefs.optimized,prefs.address,account));
            if(game==null)throw new IOException("没有收到游戏进程，请检查游戏安装。");
            game.Dispose();report="已启动游戏进程";
        }finally{account=null;}
    }
}
}
