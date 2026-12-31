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
        LabelOf("LibraryMessage").Text=LabelOf("ProgressText").Text;
        var meter=UI<ProgressBar>("LibraryMeter");
        meter.IsIndeterminate=value<0;meter.Value=Math.Max(0,Math.Min(100,value));
        var bar=UI<ProgressBar>("Meter");
        bar.IsIndeterminate=value<0;bar.Value=Math.Max(0,Math.Min(100,value));
    }
    async void RunTask(string title,Func<CancellationToken,Task> action,bool manageGame=false,bool libraryJob=false,Action complete=null){
        if(work!=null||OverlayVisible||preview)return;
        Navigate(libraryJob||manageGame?7:0);reading++;
        var task=new CancellationTokenSource();work=task;
        cancelling=launching=false;report="";
        Progress(title,-1);RefreshUI();
        string problem=null;bool loginError=false,success=false;
        try{
            await action(task.Token);success=!task.IsCancellationRequested;
        }catch(OperationCanceledException){report="已取消，可以重试";}
        catch(Exception e){
            if(task.IsCancellationRequested)report="已取消，可以重试";
            else{
                loginError=e is Auth.LoginError;
                bool expected=e is IOException||e is InvalidDataException||e is InvalidOperationException;
                problem=expected&&e.Message.Length<=200&&!e.Message.Contains("://")?e.Message:"请检查网络、本机目录和可用空间，然后再试。";
                report="未完成";
            }
        }
        {
            Dismiss();task.Dispose();work=null;launching=cancelling=false;
            if(exitAfterWork)Close();
            else{
                if(libraryJob){shelfReport=report;report="";RefreshUI();if(success&&complete!=null&&!OverlayVisible)complete();}
                else {
                    if(!manageGame)Navigate(3);
                    await ReadState();
                    if(success&&complete!=null&&!OverlayVisible&&!exitAfterWork&&work==null&&tab==3)complete();
                }
                if(manageGame&&work==null&&!exitAfterWork){gameHint=report;Navigate(6);}
                if(problem!=null&&work==null&&!exitAfterWork){
                    DialogStart(loginError?"游戏账号未能核验":"这一步没有完成",problem);
                    if(libraryJob&&!loginError)DialogActions(ActionButton("返回开始游戏",Dismiss,true));
                    else if(loginError||manageGame)DialogActions(ActionButton("管理游戏账号",()=>{Dismiss();Navigate(6);},true));
                    else DialogActions(ActionButton("返回",Dismiss),ActionButton("重试",()=>{Dismiss();RunTask(title,action,manageGame,libraryJob,complete);},true));
                }
            }
        }
    }
    async Task<GameAccount> SignIn(CancellationToken ct,string expected=null){
        Progress("等待微软登录",-1);
        var result=await Task.Run(()=>Auth.SignIn(Home,distribution.clientId,expected,(url,code,life)=>{
            Dispatcher.Invoke(new Action(()=>{
                if(ct.IsCancellationRequested||work==null)return;
                if(url!=null)DevicePage(url,code,life);
                else {Dismiss();Progress("正在核对 Xbox 与 Minecraft Java 版权益",-1);}
            }));
        },ct),ct);
        Dismiss();ct.ThrowIfCancellationRequested();
        return result;
    }
    async Task<GameAccount> GameLogin(CancellationToken ct){
        if(!Configured)throw new Auth.LoginError("本版本尚未配置微软登录。可通过「目录与接力」使用已有正版启动器。");
        if(vaultProblem!=null)throw new Auth.LoginError(vaultProblem);
        var key=gameKey;
        if(key==null)return await SignIn(ct);
        Progress("在线核对 "+saved+" 的游戏权益",-1);
        return await Task.Run(()=>Auth.Refresh(Home,distribution.clientId,key,false,ct),ct);
    }
}
}
