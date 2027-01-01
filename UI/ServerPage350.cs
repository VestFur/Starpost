using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    string ChannelKind350(ServerEntry item){
string kind=item==prefs.bundled?I18n.T("本群"):ServerManifestChannel.IsAutoCachedSource(GameRoot,item.id,item.source)?I18n.T("随服清单"):item.Mode;
        return item==prefs.bundled?kind+"  ·  26.4.1":kind;
    }
    string ServerInfoLine350(ServerEntry item){
        if(item==null||String.IsNullOrEmpty(item.remoteCheckedAt))return "";
        string colon=I18n.IsEnglish?": ":"：",sep="   ·   ";
        string title=String.IsNullOrEmpty(item.remoteDescription)?item.name:item.remoteDescription;
        string version=String.IsNullOrEmpty(item.remoteVersion)?I18n.T("未知"):item.remoteVersion;
        string players=item.remoteOnline<0?I18n.T("未公开"):item.remoteOnline.ToString()+(item.remoteMax>=0?" / "+item.remoteMax:"");
        string latency=item.remoteLatency>=0?item.remoteLatency+" ms":I18n.T("未知");
        string manifest=item.remoteManifestCount>0?I18n.T("随服清单")+" "+item.remoteManifestCount+" "+I18n.T("项"):I18n.T("未提供随服清单");
        return I18n.T("服务器名称")+colon+title+sep+I18n.T("游戏版本")+colon+version+sep+I18n.T("在线人数")+colon+players+sep+I18n.T("延迟")+colon+latency+sep+manifest;
    }
    void ListServers(){
        var detail=ServerRows().FirstOrDefault(x=>x.id==serverFocus);if(detail!=null&&detail==SelectedServer){ServerDetails(detail);return;}
        serverFocus=null;
        var add=DsButton("添加服务器",()=>EditServer(null),"primary");var imp=DsButton("导入本地 JSON 清单",()=>ImportServerJson350(),"secondary");
        BeginPage("多人联机","管理服务器地址与清单来源；同步前先预览，确认后才改动版本。",add,imp);
        var note=new StackPanel();note.Children.Add(HomeText(I18n.T("服务器列表与版本内容分开保存"),14,Palette.Text(),true));var nd=HomeText(I18n.T("导入本地 JSON 清单只添加或更新服务器条目，不会立即下载模组或改动版本。同步、更新与调整在服务器详情中单独核对。"),12,Palette.Muted(),false,true);nd.Margin=new Thickness(0,3,0,0);note.Children.Add(nd);Body.Children.Add(Card350(note,new Thickness(15,11,15,11),true));
        var bar=new DockPanel{Margin=new Thickness(0,4,0,10),LastChildFill=false};var left=HomeText(I18n.T("服务器"),14,Palette.Text(),true);left.VerticalAlignment=VerticalAlignment.Center;bar.Children.Add(left);var refresh=DsButton(refreshing?"查询中…":"刷新状态",()=>RefreshStatus(),"secondary");refresh.Margin=new Thickness(8,0,0,0);DockPanel.SetDock(refresh,Dock.Right);bar.Children.Add(refresh);refresh.IsEnabled=ServerRows().Any(x=>x.address!="")&&!refreshing;Body.Children.Add(bar);
        foreach(var item in ServerRows()){
            bool active=item==SelectedServer;var stack=new StackPanel();var row=new DockPanel{LastChildFill=true};
            var tile=ServerTile(item);DockPanel.SetDock(tile,Dock.Left);row.Children.Add(tile);
            var actions=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};var view=DsButton(active?"查看详情":"选择并查看",()=>OpenServerById(item.id),active?"primary":"secondary");view.Margin=new Thickness(0,0,6,0);actions.Children.Add(view);actions.Children.Add(DsButton("编辑",()=>EditServer(item),"quiet"));DockPanel.SetDock(actions,Dock.Right);row.Children.Add(actions);
            var info=new StackPanel{VerticalAlignment=VerticalAlignment.Center};row.Children.Add(info);
            var nameRow=new StackPanel{Orientation=Orientation.Horizontal};var nm=HomeText(item==prefs.bundled?I18n.T(item.name):item.name,15,active?Palette.AccentText():Palette.Text(),true,true);nm.VerticalAlignment=VerticalAlignment.Center;nameRow.Children.Add(nm);if(active){var pill=StatusPill("当前使用",Palette.AccentText(),Palette.AccentSoft());pill.Margin=new Thickness(8,0,0,0);nameRow.Children.Add(pill);}info.Children.Add(nameRow);
            string kind=ChannelKind350(item);string state=item.installed==null?I18n.T("尚未同步"):I18n.T("已同步")+" "+item.installed+" · "+item.count+" "+I18n.T("项");info.Children.Add(HomeText(kind+"   /   "+state,12,Palette.Muted(),false,true));
            if(active)info.Children.Add(HomeText("已同步到本机："+(item.lastSync??state),12,Palette.Info(),false,true));
            info.Children.Add(HomeText(item.address==""?I18n.T("未填写地址"):item.address+(String.IsNullOrEmpty(item.status)?"":"  ·  "+item.status),12,Palette.Muted(),false,true));
            string remote=ServerInfoLine350(item);if(remote!="")info.Children.Add(HomeText(remote,12,Palette.Muted(),false,true));
            stack.Children.Add(row);var card=Card350(stack,new Thickness(14,12,14,12));card.BorderBrush=active?Palette.B(Palette.AccentHex):Palette.Border();Body.Children.Add(card);
        }
    }
    void ServerDetails(ServerEntry item){
        bool bundled=item==prefs.bundled;string sub=item.address==""?I18n.T("未填写服务器地址"):item.address+(String.IsNullOrEmpty(item.status)?"":"  ·  "+item.status);
        var back=DsButton("返回服务器列表",()=>{serverFocus=null;Navigate(3);},"quiet");var edit=DsButton("编辑服务器",()=>EditServer(item),"secondary");
        BeginPage(bundled?I18n.T(item.name):item.name,sub,back,edit);
        string version=bundled?I18n.T("Fabric 0.20.1   ·   选择想玩的内容"):ChannelKind350(item);string content=item.installed==null?I18n.T("尚未同步"):item.installed+"    /    "+(item.loader==""?I18n.T("原版"):"Fabric "+item.loader+"   ·   "+item.count+" "+I18n.T("项"));
        var head=new DockPanel{LastChildFill=true};var tile=ServerTile(item);DockPanel.SetDock(tile,Dock.Left);head.Children.Add(tile);
        string goLabel=item.source==""?(bundled||String.IsNullOrEmpty(item.address)?I18n.T("同步原版"):I18n.T("读取随服清单并同步")):item.installed==null?I18n.T("选择内容并同步"):I18n.T("预览更新与调整");var go=DsButton(goLabel,()=>SyncServer(false,false,false,true),"primary");go.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(go,Dock.Right);head.Children.Add(go);
        var lines=new StackPanel{VerticalAlignment=VerticalAlignment.Center};lines.Children.Add(HomeText(I18n.T("客户端整合包"),17,Palette.Text(),true));lines.Children.Add(HomeText(item.installed==null?version:content,13,Palette.Muted(),false,true));head.Children.Add(lines);Body.Children.Add(Card350(head,new Thickness(18,14,18,14)));
        if(!bundled&&!String.IsNullOrEmpty(item.remoteCheckedAt)){
            var infoCard=new StackPanel();infoCard.Children.Add(HomeText(I18n.T("服务器信息"),15,Palette.Text(),true));
            var infoLine=HomeText(ServerInfoLine350(item),13,Palette.Muted(),false,true);infoLine.Margin=new Thickness(0,5,0,0);infoCard.Children.Add(infoLine);
            Body.Children.Add(Card350(infoCard,new Thickness(17,13,17,13),true));
        }
        string title=item.localRelease;string date="";string secondary="";string releaseNotes=null;string summary=item.announcement;
        if(bundled){try{var offer=StationFeed.Current(GameRoot,BuiltIn.Station,System.Threading.CancellationToken.None);var pack=offer.Pack;title=I18n.T("多人生存")+"  ·  "+pack.Minecraft;secondary=pack.Release;if(offer.Published==0)summary=StationFeed.Bulletin(GameRoot,BuiltIn.Station,offer);else{summary=I18n.T("必备内容")+"   ·   "+String.Join(I18n.IsEnglish?", ":"、",pack.Items.Where(m=>m.Required).Take(4).Select(m=>m.Name));var changes=StationFeed.Bulletin(GameRoot,BuiltIn.Station,offer);date=DateTimeOffset.FromUnixTimeSeconds(offer.Published).LocalDateTime.ToString("yyyy.MM.dd");if(!changes.EndsWith("本次签发未改变模组版本。",StringComparison.Ordinal))releaseNotes=changes;}}catch{summary=I18n.T("本机清单待核对，请重新检查。");}}
        var info=new StackPanel();info.Children.Add(HomeText(bundled?I18n.T("服务器特色"):I18n.T("本机同步记录"),15,Palette.Text(),true));
        if(item.source!=""){string headNote=bundled?(title??"")+"   ·   "+(secondary??""):(item.localRelease??"");if(headNote.Trim().Length>0)info.Children.Add(HomeText(headNote,12,Palette.Subtle(),false,true));foreach(var line in (summary??I18n.T("同步时可预览版本变化。")).Split(new char[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){var t=HomeText(line,13,Palette.Text(),false,true);t.Margin=new Thickness(0,5,0,0);info.Children.Add(t);}if(!String.IsNullOrWhiteSpace(releaseNotes)){var rn=HomeText(I18n.T("清单更新")+" · "+date+"\n"+releaseNotes,13,Palette.Muted(),false,true);rn.Margin=new Thickness(0,7,0,0);info.Children.Add(rn);}bool autoSource=!bundled&&ServerManifestChannel.IsAutoCachedSource(GameRoot,item.id,item.source);var state=HomeText(item.feedNote??(bundled?I18n.T("同步时检查更新"):autoSource?I18n.T("随服清单 · 同步时重新读取"):item.source.StartsWith("https://",StringComparison.OrdinalIgnoreCase)?I18n.T("同步时检查服主清单"):I18n.T("使用本地清单")),12,Palette.Subtle(),false,true);state.Margin=new Thickness(0,6,0,0);info.Children.Add(state);Body.Children.Add(Card350(info,new Thickness(17,13,17,13)));}
        var adjust=new StackPanel();adjust.Children.Add(HomeText(I18n.T("更新与调整"),15,Palette.Text(),true));adjust.Children.Add(HomeText(I18n.T("点击上方主操作进入核对流程：先查看选择、下载、复用与移除的变更，再确认同步。版本运行期间不会改动文件。"),12,Palette.Muted(),false,true));var link=new WrapPanel{Margin=new Thickness(0,8,0,0)};if(item.profileId!=null){if(!String.IsNullOrEmpty(item.loader)){var ex=DsButton("导出整合包",()=>SyncServer(false,true),"secondary");ex.Margin=new Thickness(0,0,8,0);link.Children.Add(ex);}var view=DsButton("查看本版本",()=>{try{var p=Library.ForServer(GameRoot,item.id,item.installed,item.loader);if(p==null||p.id!=item.profileId)throw new IOException();SelectInLibrary(p);}catch{Notice("未找到本版本","请检查游戏目录，或确认版本已被归档。");}},"secondary");link.Children.Add(view);}if(link.Children.Count>0)adjust.Children.Add(link);if(item.profileId!=null)adjust.Children.Add(HomeText((item.lastSync==null?content:item.lastSync)+"   ·   "+I18n.T("本机同步"),12,Palette.Muted(),false,true));Body.Children.Add(Card350(adjust,new Thickness(17,13,17,13),true));
        if(!bundled&&!String.IsNullOrEmpty(item.address)&&String.IsNullOrEmpty(item.source))Body.Children.Add(Card350(HomeText(I18n.T("随服清单：同步时读取。服务器未提供清单时按原版同步。"),12,Palette.Muted(),false,true),new Thickness(15,11,15,11),true));
        if(!String.IsNullOrEmpty(report)){var rep=Card350(HomeText(report,13,Palette.Warn(),false,true),new Thickness(15,11,15,11),true);Body.Children.Add(rep);}
    }
}
}
