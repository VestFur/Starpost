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
    static ServerPack ReceiptPack(ServerEntry e){
        return new ServerPack{Digest=e.digest,Minecraft=e.installed,Loader=e.loader??"",Count=e.count};
    }
    bool HasComplete(ServerEntry item){return item.installed!=null&&Engine.FullServer(GameRoot,item.id,ReceiptPack(item));}
    async Task ShowServerHandoff(ServerEntry item,ServerPack pack,string[] paths,CancellationToken ct){
        var done=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var profile=Library.ForServer(GameRoot,item.id,pack.Minecraft,pack.Loader);
        if(profile==null||profile.id!=item.profileId)throw new InvalidDataException("请先同步本服版本。");
        Library.CheckManaged(GameRoot,profile);
        DialogStart("本服整合包","只导出本次确认的清单项目，不带自加模组、存档、设置或账号。");
        if(pack.Loader!=""){
            Add(Dialog,ActionButton("导出给外部启动器 · .mrpack",()=>{
                var picker=new Microsoft.Win32.SaveFileDialog{Title="只导出原作者链接与摘要，不含程序、账号或 JAR",FileName="Starpost-"+pack.Minecraft+"-"+pack.Digest.Substring(0,8)+".mrpack",
                    Filter="Modrinth 整合包|*.mrpack",AddExtension=true,DefaultExt=".mrpack"};
                if(picker.ShowDialog(this)!=true||ct.IsCancellationRequested)return;
                try{ServerManifest.Export(pack,picker.FileName);Add(Dialog,Copy("已导出。仅给支持全部来源和文件名的外部启动器导入。含 GitHub、直供或空格文件名时，请勿在本程序重导。",13,"#96E6D1"));}
                catch{Add(Dialog,Copy("未导出。请指定新的本机文件名。",13,"#FFD79B"));}
            }));
        }
        modalBack=()=>done.TrySetResult(true);
        DialogActions(ActionButton("完成",modalBack,true));
        using(ct.Register(()=>done.TrySetCanceled()))await done.Task;
    }
    void SyncServer(bool play,bool handoff=false,bool browse=false,bool full=false,bool oneClick=false){
        var item=SelectedServer;if(item==null)return;
        GameProfile activeProfile=null;
        bool returnDetail=tab==3, launchAfter=false;
        ContentSyncPlan contentPlan=null;
        ContentApplyReport contentResult=null;
        RunTask("准备同步服务器",async ct=>{
            activeProfile=null;launchAfter=false;contentPlan=null;contentResult=null;
            if(item!=SelectedServer||(item!=prefs.bundled&&item!=prefs.standalone&&!ValidServer(item)))throw new InvalidOperationException("服务器条目已变更，请重新选用。");
            var current=work;
            string directory=GameRoot,channel=prefs.channel;
            ServerPack pack;
            bool station=item==prefs.bundled;
            if(station)full=true;
            StationOffer offer=null;
            string manifestSource=item.source;
            bool bundledChannel=station&&String.IsNullOrEmpty(item.address);
            bool defer=false;
            PlanChoice selected=null;
            bool reuse=false;
            var choices=(item.personal??new PersonalChoice[0]).Select(x=>x.Copy()).ToArray();
            // Bundled entries follow their saved address. A legacy source or an old channel
            // must never decide the installed content once an address is present.
            if(station&&!String.IsNullOrEmpty(item.address)){
                Progress("读取服务器随服清单",-1);
                string cacheRoot=Path.Combine(GameRoot,"server-manifests");
                string cacheId=ServerManifestChannel.EndpointCacheId(item.address);
                string previous=item.source;
                string fetched=await Task.Run(()=>ServerManifestChannel.FetchToCache(item.address,cacheRoot,cacheId,ct,previous,manifestTestKey),ct);
                ct.ThrowIfCancellationRequested();
                if(String.IsNullOrEmpty(fetched))fetched=await Task.Run(()=>ServerManifestChannel.Cached(cacheRoot,cacheId,manifestTestKey),ct);
                if(String.IsNullOrEmpty(fetched))throw new InvalidDataException("服务器未提供随服清单，且本机没有可用缓存。请确认服务器正在运行后重试。");
                item.source=fetched;manifestSource=fetched;bundledChannel=false;item.feedNote=null;
            }else if(!station&&!String.IsNullOrEmpty(item.address)&&(item.source==""||ServerManifestChannel.IsAutoCachedSource(GameRoot,item.id,item.source)||IsLegacyAutomaticSource(item.source))){
                Progress("读取服务器随服清单",-1);
                string previous=item.source;
                string cacheRoot=Path.Combine(GameRoot,"server-manifests");
                string refreshed=await Task.Run(()=>RefreshServerSource(item.address,GameRoot,item.id,previous,ct,manifestTestKey),ct);
                ct.ThrowIfCancellationRequested();
                bool legacy=IsLegacyAutomaticSource(previous);
                if(legacy&&(String.IsNullOrEmpty(refreshed)||String.Equals(refreshed,previous,StringComparison.OrdinalIgnoreCase)))
                    refreshed=await Task.Run(()=>ServerManifestChannel.Cached(cacheRoot,item.id,manifestTestKey),ct);
                if(legacy&&String.IsNullOrEmpty(refreshed))
                    throw new InvalidDataException("服务器未提供随服清单，且本机没有可用缓存。请确认服务器正在运行后重试。");
                if(!legacy&&!String.IsNullOrEmpty(refreshed)&&ServerManifestChannel.IsAutoCachedSource(GameRoot,item.id,refreshed)&&String.Equals(refreshed,previous,StringComparison.OrdinalIgnoreCase)){
                    refreshed=await Task.Run(()=>ServerManifestChannel.Cached(cacheRoot,item.id,manifestTestKey),ct);
                    if(String.IsNullOrEmpty(refreshed))throw new InvalidDataException("随服清单缓存不完整或已损坏，请连接服务器后重试。");
                }
                item.source=refreshed;manifestSource=item.source;
            }
            if(manifestSource!=""){
                Progress("读取并核对服主清单",-1);
                if(bundledChannel){
                    bool check=!handoff&&!play&&!browse;
                    Progress(check?"检查本群更新与签名":"核对本群版本",-1);
                    offer=await Task.Run(()=>check?StationFeed.Fetch(directory,item.source,ct):StationFeed.Current(directory,item.source,ct),ct);
                    if(check)item.feedNote=offer.Note.Split('\n')[0]+"   ·   "+DateTime.Now.ToString("HH:mm");
                }
                var published=bundledChannel?offer.Pack:await Task.Run(()=>ServerManifest.Load(manifestSource,ct),ct);
                ct.ThrowIfCancellationRequested();
                var own=await Task.Run(()=>new Modrinth(published,ct).Resolve(choices),ct);
                ct.ThrowIfCancellationRequested();
                selected=PlanChoice.Open(item,published,own);
                bool same=!selected.Changed(item)&&(!bundledChannel||!offer.Changed&&BuiltIn.Existing(item.syncReceipt,item,selected.Pack));
                reuse=(play||handoff)&&same&&(!play||!station||HasComplete(item))&&await Task.Run(()=>ServerReady(directory,item),ct);
                if(handoff&&!reuse)throw new InvalidDataException("本服清单、来源或文件有变化。请在服务器页面点「调整或修复整合包」，核对后再接力。");
                if(!reuse){
                    Progress("选择整合包内容",-1);
                    if(!await ChoosePlan(item,selected,directory,ct,bundledChannel?offer.Note:null))throw new OperationCanceledException(ct);
                    defer=station&&selected.DeferMusic;
                }else if(station&&oneClick)Progress("当前组合已确认，核对缺件",0);
                pack=selected.Pack;
                // Reuse only an installed, unchanged selection of this server. Otherwise
                // ChoosePlan above required the separate, initially unchecked source box.
                if(pack.OwnerOrigin!=null)ServerManifest.ConfirmOwner(pack,item.id,manifestSource);
                if(pack.Github)pack.GitApproval=item.id+"|"+pack.Digest;
            }else{
                string version=item.version;
                if(version==""){
                    Progress("查询最新正式版",-1);
                    version=await Task.Run(()=>Engine.Latest(ct),ct);
                }
                if(!VersionOk(version))throw new InvalidDataException("请检查正式版本号。");
                pack=new ServerPack{Minecraft=version,Loader="",Digest="vanilla",Count=0};
                reuse=(play||handoff)&&item.installed==version&&item.digest=="vanilla"&&await Task.Run(()=>ServerReady(directory,item),ct);
            }
            ct.ThrowIfCancellationRequested();
            if(handoff){
                if(!reuse)throw new InvalidDataException("原版版本或本机文件有变化，请先点「同步或修复」。");
                Progress("核对本服目录与模组摘要",-1);
                var paths=await Task.Run(()=>Engine.ServerHandoff(directory,item.id,pack,ct),ct);
                ct.ThrowIfCancellationRequested();
                await ShowServerHandoff(item,pack,paths,ct);return;
            }
            var before=Library.ForServer(directory,item.id,pack.Minecraft,pack.Loader);
            if(!reuse&&before!=null&&Running(before))throw new InvalidOperationException("本版本正在运行，请先退出游戏。");
            bool register=selected!=null&&selected.AddAddress;
            if(selected!=null&&!String.IsNullOrEmpty(manifestSource)){
                Progress("核对随服内容",-1);
                var contentItem=item.Copy();contentItem.source=manifestSource;
                contentPlan=await PrepareContentSync(contentItem,directory,before,ct);
                ct.ThrowIfCancellationRequested();
                if(contentPlan!=null&&contentPlan.Changes.Length>0){
                    if(!await ConfirmContentSync(contentPlan,item.name,ct))throw new OperationCanceledException(ct);
                    ct.ThrowIfCancellationRequested();
                }
            }
            Func<Task> ApplyPendingContent=async ()=>{
                if(contentPlan==null||contentPlan.Selected==null||contentPlan.Selected.Length==0)return;
                var contentProfile=activeProfile??before;
                var plan=contentPlan;
                Progress("应用随服内容",-1);
                var applied=await Task.Run(()=>ApplyContentSyncPlan(plan,contentProfile,directory,ct,(text,percent)=>{
                    Dispatcher.BeginInvoke(new Action(()=>{
                        if(current==work&&!ct.IsCancellationRequested&&!launching&&percent>=0)Progress(text,percent);
                    }));
                }),ct);
                contentResult=applied;
                if(applied!=null&&!String.IsNullOrEmpty(applied.Summary))
                    report=String.IsNullOrEmpty(report)?applied.Summary:report+" · "+applied.Summary;
            };
            if(!reuse&&selected==null){
                var ok=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                DialogStart("同步原版到本机","请关闭游戏，同步期间勿启动本版本。个人存档和设置保留。");
                var join=new CheckBox{IsChecked=false,Content=Copy("加入本版本「多人游戏」列表   ·   "+item.address,14,"#B4ECD7")};
                if(!String.IsNullOrEmpty(item.address))Add(Dialog,join);
                modalBack=()=>ok.TrySetResult(false);
            DialogActions(ActionButton("取消",modalBack),ActionButton("游戏已关闭，继续",()=>ok.TrySetResult(true),true));
                using(ct.Register(()=>ok.TrySetCanceled())){bool proceed=await ok.Task;Dismiss();if(!proceed)throw new OperationCanceledException(ct);}
                register=join.IsChecked==true;
            }
            // LaunchServer checks the same plan and every local game file before starting.
            // Do not repeat the online installer for an unchanged approved installation.
            if(!reuse){
                Progress("核对服务器游戏文件",0);
                string done=await Task.Run(()=>Engine.ApplyServer(directory,item.id,pack,channel,(text,percent)=>{
                    Dispatcher.BeginInvoke(new Action(()=>{
                        if(current==work&&!ct.IsCancellationRequested&&!launching)Progress(text,percent);
                    }));
                },ct,!Configured&&!full&&pack.Loader!="",defer,selected==null?null:selected.Repairs),ct);
                ct.ThrowIfCancellationRequested();
                var installed=item.Copy();
                installed.installed=pack.Minecraft;installed.loader=pack.Loader;
                installed.count=pack.Count;installed.digest=pack.Digest;installed.summary=pack.Summary;
                if(selected!=null){selected.Save(installed);installed.personal=choices;}
                bool partial=station&&!Engine.FullServer(directory,item.id,pack);
                if(station){
                    installed.syncReceipt=BuiltIn.ReceiptFor(installed,pack);
                }
                installed.offlineProof=null;
                bool switching=bundledChannel&&offer.Changed;
                if(pack.Loader!=""&&!switching){
                    Progress("保存本次已核组合",-1);
                    installed.offlineProof=await Task.Run(()=>Engine.RememberLocation(directory,installed,pack,ct),ct);
                }
                ct.ThrowIfCancellationRequested();
                installed.localRelease=String.IsNullOrWhiteSpace(pack.Release)?pack.Minecraft:pack.Release;
                installed.lastSync=DateTime.Now.ToString("yyyy.MM.dd HH:mm");
                installed.announcement=ReleaseSummary(item,installed,pack);
                Progress("正在同步到本机",-1);
                var local=await Task.Run(()=>Engine.ServerHandoff(directory,item.id,pack,ct),ct);
                using(var update=await Task.Run(()=>Library.StageServer(directory,installed,pack,local[1],before,register,ct),ct)){
                activeProfile=update.Profile;installed.profileId=activeProfile.id;
                await Task.Run(()=>Engine.BindLibraryRuntime(directory,item.id,pack,activeProfile,defer),ct);
                ct.ThrowIfCancellationRequested();
                int i=prefs.servers.IndexOf(item);
                if(item==prefs.standalone)prefs.standalone=installed;else if(i<0)prefs.bundled=installed;else prefs.servers[i]=installed;
                bool savedPlan=false;
                string previousLibrary=prefs.libraryId;
                try{
                    prefs.libraryId=activeProfile.id;
                    SavePreferences();savedPlan=true;
                    if(switching)offer.Commit();update.Committed=true;
                }catch{
                    prefs.libraryId=previousLibrary;
                    if(prefs.standalone==installed)prefs.standalone=item;else if(i<0)prefs.bundled=item;else prefs.servers[i]=item;
                    if(savedPlan)SavePreferences();
                    throw;
                }
                if(switching){
                    // Offline receipt generation is optional. Never change the approved release to recover a missing receipt.
                    installed.offlineProof=await Task.Run(()=>Engine.RememberLocation(directory,installed,pack,CancellationToken.None));
                    try{SavePreferences();}catch(IOException){installed.offlineProof=null;}
                }
                item=installed;ready=true;
                string route=Engine.LocalVersion(activeProfile)?"可选离线角色或正版接力":"使用正版接力";
                report=partial?"音乐待补 · "+route:Configured?done:!full&&pack.Loader!=""?"模组已同步 · 本体另行准备":route;
                report="已同步到本机"+update.AddressNote+" · "+report;
                }
                if(selected!=null&&selected.Repairs!=null&&selected.Repairs.Required)report="已备份修复 · "+report;
                if(partial){
                    await ApplyPendingContent();
                    Progress(report,99);return;
                }
            }
            await ApplyPendingContent();
            if(!play||!Configured)return;
            activeProfile=activeProfile??before;
            if(activeProfile==null)throw new InvalidOperationException("本服尚未入库，请先重新同步。");
            Library.CheckManaged(directory,activeProfile);launchAfter=true;
        },false,false,()=>{
            if(contentResult!=null&&contentResult.Failed>0){
                ShowContentFailures(contentResult,activeProfile,item.address,launchAfter&&activeProfile!=null);
                return;
            }
            if(launchAfter&&activeProfile!=null)LaunchProfile(activeProfile,item.address);
            else if(returnDetail){serverFocus=item.id;Navigate(3);}
        });
    }
    // Legacy automatic feeds may be replaced by the server's signed status manifest.
    // Manually entered HTTPS or local sources must never be overwritten.
    static bool IsLegacyAutomaticSource(string source){
        if(String.IsNullOrEmpty(source))return false;
        try{if(String.Equals(Path.GetFullPath(source),Path.GetFullPath(BuiltIn.Station),StringComparison.OrdinalIgnoreCase))return true;}catch{}
        return String.Equals(source,StationFeed.Address,StringComparison.OrdinalIgnoreCase);
    }
    // No manifest, a plain status reply or an unreachable server keeps the previous source.
    // Once received, an invalid or rolled-back manifest throws before anything is replaced.
    internal static string RefreshServerSource(string endpoint,string gameRoot,string id,string source,CancellationToken ct){
        return RefreshServerSource(endpoint,gameRoot,id,source,ct,null);
    }
    internal static string RefreshServerSource(string endpoint,string gameRoot,string id,string source,CancellationToken ct,string publicKey){
        bool auto=String.IsNullOrEmpty(source)||ServerManifestChannel.IsAutoCachedSource(gameRoot,id,source)||IsLegacyAutomaticSource(source);
        if(!auto||String.IsNullOrEmpty(endpoint))return source;
        string cached=String.IsNullOrEmpty(publicKey)?ServerManifestChannel.FetchToCache(endpoint,Path.Combine(gameRoot,"server-manifests"),id,ct,source):ServerManifestChannel.FetchToCache(endpoint,Path.Combine(gameRoot,"server-manifests"),id,ct,source,publicKey);
        return cached??source;
    }
    static string ReleaseSummary(ServerEntry old,ServerEntry current,ServerPack pack){
        var now=current.installedMods;
        if(now==null)return "原版 Minecraft "+pack.Minecraft;
        int need=pack.Items.Count(x=>x.Required);
        if(old.installedMods==null)return "必装 "+need+" 项    /    选配与依赖 "+(now.Count-need)+" 项";
        var prev=old.installedMods;
        int add=now.Keys.Except(prev.Keys).Count(),remove=prev.Keys.Except(now.Keys).Count();
        int swap=now.Keys.Intersect(prev.Keys).Count(k=>now[k]!=prev[k]);
        return add+remove+swap==0?"本次模组版本未变。":"新增 "+add+" 项    /    更新 "+swap+" 项    /    移出 "+remove+" 项";
    }
}
}
