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
        cancelling=true;Dismiss();Progress(L("正在取消…","Cancelling…"),-1);RefreshUI();
        try{work.Cancel();}catch{}
    }
    void RunTask(string title,Func<CancellationToken,Task> action,bool manageGame=false,bool libraryJob=false,Action complete=null,bool retryable=false,string source=null,string targetId=null,string dedupeKey=null){
        if(OverlayVisible||preview)return;
        var job=new TaskJob{Title=title,Action=action,ManageGame=manageGame,LibraryJob=libraryJob,Complete=complete,Retryable=retryable,Source=source,TargetId=targetId,DedupeKey=dedupeKey};
        SubmitTask(job,false);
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