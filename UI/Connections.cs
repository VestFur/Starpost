using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    enum NextStep { Address,Sync,Update,Enter,Library }
    NextStep ServerNext(ServerEntry s,out string why,out string caption){
        if(String.IsNullOrWhiteSpace(s.address)){
            why=L("缺少地址，无法直接进入","An address is needed to join");caption=L("填写地址","Add address");return NextStep.Address;
        }
        if(String.IsNullOrEmpty(s.installed)||String.IsNullOrEmpty(s.profileId)){
            why=L("尚未同步","Not synced");caption=L("预览同步","Review sync");return NextStep.Sync;
        }
        string newer=String.IsNullOrEmpty(s.remoteManifestVersion)?s.version:s.remoteManifestVersion;
        if((!String.IsNullOrEmpty(newer)&&s.installed!=newer)||(!String.IsNullOrEmpty(s.remoteManifestLoader)&&s.remoteManifestLoader!=s.loader)){
            why=L("清单有变更","Manifest changed")+"  ·  "+s.installed+" → "+newer;
            caption=L("预览更新","Review update");return NextStep.Update;
        }
        if(!Configured){
            why=s.installed+L(" 已同步 · 微软直连未启用"," synced · Microsoft join unavailable");
            caption=L("查看版本","View version");return NextStep.Library;
        }
        why=s.installed+L(" 已同步 · 进入前核对文件"," synced · files checked on join");
        caption=L("进入服务器","Join server");return NextStep.Enter;
    }
    void EditStation(ServerEntry item){
        EditServer(item);
    }
    void DoServerStep(ServerEntry item,NextStep step){
        if(work!=null||OverlayVisible)return;
        if(step==NextStep.Address){EditStation(item);return;}
        if(item!=SelectedServer||serverFocus!=item.id)OpenServerById(item.id);
        if(item!=SelectedServer||OverlayVisible)return;
        if(step==NextStep.Library){
            try{
                var p=Library.ForServer(GameRoot,item.id,item.installed,item.loader);
                if(p==null||p.id!=item.profileId)throw new InvalidOperationException();
                SelectInLibrary(p);
            }catch{Notice(L("未找到版本","Version missing"),L("请在服务器详情中重新同步。","Sync again from server details."));}
        }else SyncServer(step==NextStep.Enter,false,false,true);
    }
    void ListServers(){
        var all=ServerRows().ToList();var detail=all.FirstOrDefault(x=>x.id==serverFocus)??SelectedServer;
        if(detail!=null&&detail==SelectedServer)ServerDetails(detail);
        else{
            detail=null;
            ObjectHeader(I18n.T(prefs.bundled.name),ChannelKind350(prefs.bundled),StationIcon(0,64),
                Act("server.group",L("查看本群","View group"),()=>OpenServerById(prefs.bundled.id),"primary"));
            Add(Body,Rule(HomeText(L("从左侧选择服务器，或添加服务器地址。","Select a server or add its address."),14,Palette.Muted()),12));
        }
        ServerShelf(all,detail);
        var refresh=Act("server.refresh",refreshing?L("查询中…","Checking…"):L("刷新状态","Refresh"),RefreshStatus,"link");
        refresh.IsEnabled=!refreshing;Add(UI<StackPanel>("PageSideFoot"),refresh);
    }
    void BackToServers(){serverFocus=null;Navigate(3);}
}
}
