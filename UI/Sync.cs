using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Starpost {
sealed partial class MainWindow {
    bool ServerReady(string root,ServerEntry server){
        if(String.IsNullOrEmpty(server.digest)||!VersionOk(server.installed))return false;
        try{
            return Engine.ReadyServer(root,server.id,new ServerPack{
                Digest=server.digest, Minecraft=server.installed,Loader=server.loader??"",Count=server.count});
        }catch{return false;}
    }
    void ServerHome(ServerEntry item,bool busy){
        LabelOf("EditionTitle").Text=item.name;
        LabelOf("EditionVersion").Text=item.source==""?item.Mode:
            (item.installed==null?"服主清单":item.installed+"  ·  "+item.count+" 项模组");
        Btn("Check").Content=item.source==""?"同步更新":"调整整合包";
        ShowUI("Check",ready&&Configured);
        if(!busy)LabelOf("PrimaryText").Text=!ready||!Configured?
            (item.source==""?"同步游戏":ready?"调整整合包":"查看整合包"):saved==""?"登录并进入":"进入服务器";
        LabelOf("State").Text=report!=""?report:ready?(!Configured?"已同步 · 登录未开放":"已同步  ·  "+item.address):item.address;
    }
    void SyncServer(bool play){
        var item=SelectedServer;if(item==null)return;
        RunTask("准备同步服务器",async ct=>{
            if(item!=SelectedServer||!ValidServer(item))throw new InvalidOperationException("服务器条目已变更，请重新选用。");
            var current=work;
            string directory=GameRoot,channel=prefs.channel;
            ServerPack pack;
            PlanChoice selected=null;
            if(item.source!=""){
                Progress("读取并核对服主清单",-1);
                var published=await Task.Run(()=>ServerManifest.Load(item.source,ct),ct);
                ct.ThrowIfCancellationRequested();
                selected=PlanChoice.Open(item,published);
                if(!play||selected.Changed(item)||!await Task.Run(()=>ServerReady(directory,item),ct)){
                    Progress("选择整合包内容",-1);
                    if(!await ChoosePlan(item,selected,directory,ct)){report="已取消，未同步";return;}
                }
                pack=selected.Pack;
            }else{
                string version=item.version;
                if(version==""){
                    Progress("查询最新正式版",-1);
                    version=await Task.Run(()=>Engine.Latest(ct),ct);
                }
                if(!VersionOk(version))throw new InvalidDataException("请检查正式版本号。");
                pack=new ServerPack{Minecraft=version,Loader="",Digest="vanilla",Count=0};
            }
            ct.ThrowIfCancellationRequested();
            Progress("核对服务器游戏文件",0);
            string done=await Task.Run(()=>Engine.InstallServer(directory,item.id,pack,channel,(text,percent)=>{
                Dispatcher.BeginInvoke(new Action(()=>{
                    if(current==work&&!ct.IsCancellationRequested&&!launching)Progress(text,percent);
                }));
            },ct),ct);
            ct.ThrowIfCancellationRequested();
            var installed=item.Copy();
            installed.installed=pack.Minecraft;installed.loader=pack.Loader;
            installed.count=pack.Count;installed.digest=pack.Digest;installed.summary=pack.Summary;
            if(selected!=null)selected.Save(installed);
            int i=prefs.servers.IndexOf(item);
            prefs.servers[i]=installed;
            try{SavePreferences();}catch{prefs.servers[i]=item;throw;}
            item=installed;ready=true;report=Configured?done:"已同步 · 登录未开放";
            if(!play||!Configured)return;
            GameAccount account=null;
            try{
                Progress("确认游戏账号",-1);
                if(saved!="")account=await Task.Run(()=>Auth.Refresh(Home,distribution.clientId,ct),ct);
                if(account==null)account=await SignIn(ct);
                ct.ThrowIfCancellationRequested();
                saved=account.Name;
                launching=true;RefreshUI();Progress("正在启动服务器游戏",-1);
                var game=await Task.Run(()=>Engine.LaunchServer(directory,item.id,pack,item.address,account));
                if(game==null)throw new IOException("没有收到游戏进程，请检查游戏安装。");
                game.Dispose();report="已启动游戏进程";
            }finally{account=null;}
        });
    }
}
}
