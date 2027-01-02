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
    void ServerDetails(ServerEntry item){
        bool bundled=item==prefs.bundled;string sub=item.address==""?I18n.T("未填写服务器地址"):item.address+(String.IsNullOrEmpty(item.status)?"":"  ·  "+item.status);
        string why,caption;var step=ServerNext(item,out why,out caption);
        bool bundledAddress=bundled&&!String.IsNullOrEmpty(item.address);
        string goLabel=bundledAddress?(item.installed==null?I18n.T("读取随服清单并同步"):I18n.T("预览更新与调整")):item.source==""?(bundled||String.IsNullOrEmpty(item.address)?I18n.T("同步原版"):I18n.T("读取随服清单并同步")):item.installed==null?I18n.T("选择内容并同步"):I18n.T("预览更新与调整");
        bool special=step==NextStep.Enter||step==NextStep.Address;
        var go=TagAs(DsButton(goLabel,()=>SyncServer(false,false,false,true),special?"secondary":"primary"),"server.sync");
        if(I18n.IsEnglish&&!special){
            I18n.Raw(go);go.ToolTip=goLabel;
            var pane=UI<Grid>("PageRight");
            Action compact=()=>go.Content=pane.ActualWidth>0&&pane.ActualWidth<540?(step==NextStep.Update?"Review update":"Review sync"):goLabel;
            go.Loaded+=(a,e)=>compact();go.SizeChanged+=(a,e)=>compact();
        }
        var primary=special?Act("server.primary",caption,()=>DoServerStep(item,step),"primary"):go;
        ObjectHeader(bundled?I18n.T(item.name):item.name,sub,ServerPicture(item,64),primary);
        var strip=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        if(special){go.Margin=new Thickness(0,0,7,0);Add(strip,go);}
        if(step!=NextStep.Address)Add(strip,TagAs(DsButton("编辑服务器",()=>EditServer(item),"secondary"),"server.edit"));
        var phaseLabel=HomeText(why,14,step==NextStep.Update?Palette.Warn():Palette.Muted(),true,true);
        phaseLabel.VerticalAlignment=VerticalAlignment.Center;
        var stripGrid=new Grid();
        stripGrid.ColumnDefinitions.Add(new ColumnDefinition());stripGrid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        stripGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});stripGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        Grid.SetColumn(strip,1);Add(stripGrid,phaseLabel);Add(stripGrid,strip);Add(Body,Rule(stripGrid,9));
        stripGrid.SizeChanged+=(s,e)=>{
            bool narrow=e.NewSize.Width<480;
            Grid.SetColumn(strip,narrow?0:1);Grid.SetRow(strip,narrow?1:0);
            strip.Margin=new Thickness(0,narrow?5:0,0,0);
        };
        string version=bundled?ChannelKind350(item)+"   ·   Fabric 0.20.1":I18n.T(ChannelKind350(item));
        string content=item.installed==null?I18n.T("尚未同步"):item.installed+"  /  "+(String.IsNullOrEmpty(item.loader)?I18n.T("原版"):"Fabric "+item.loader+"   ·   "+item.count+" "+I18n.T("项"));
        GameProfile linked=null;
        if(!String.IsNullOrEmpty(item.profileId))try{
            var match=Library.SettingsFor(GameRoot,item.profileId);
            if(match.serverId==item.id)linked=match;
        }catch{}
        var related=new DockPanel{Margin=new Thickness(0,16,0,12)};
        if(linked!=null){var tile=ProfileTile(linked,38);StationTile(tile,linked);Add(related,tile);}
        var description=new StackPanel();
        Add(description,HomeText(L("关联版本","Linked version")+(linked==null?"":"   ·   "+linked.name),16,Palette.Text(),true,true));
        Add(description,HomeText(linked!=null?content:item.installed!=null?content+L("  ·  请重新关联","  ·  Relink required"):item.profileId!=null?L("找不到关联版本，请重新同步","Version missing. Sync again."):L("首次同步后关联","Linked on first sync"),13,Palette.Muted(),false,true));
        Add(related,description);Add(Body,related);
        var links=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        if(linked!=null){
            var target=linked;
            Add(links,Act("server.version",I18n.T("查看本版本"),()=>SelectInLibrary(target),"secondary"));
        }
        if(item.profileId!=null&&!String.IsNullOrEmpty(item.loader))Add(links,Act("server.export",I18n.T("导出整合包"),()=>SyncServer(false,true),"quiet"));
        Add(Body,links);
        if(!String.IsNullOrEmpty(item.lastSync))Add(Body,HomeText(item.lastSync,12,Palette.Muted(),false,true));
        var context=new DockPanel();AtRight(context,Line(version,13,Palette.Muted()));
        Add(context,Line(L("同步内容","Content"),16,Palette.Text(),true));Add(Body,Rule(context,10));
        if(!bundled&&!String.IsNullOrEmpty(item.remoteCheckedAt)){
            var infoCard=new StackPanel();infoCard.Children.Add(HomeText(I18n.T("服务器信息"),15,Palette.Text(),true));
            var infoLine=HomeText(ServerInfoLine350(item),13,Palette.Muted(),false,true);infoLine.Margin=new Thickness(0,5,0,0);infoCard.Children.Add(infoLine);
            Body.Children.Add(Card350(infoCard,new Thickness(17,13,17,13),true));
        }
        string title=item.localRelease;string date="";string secondary="";string releaseNotes=null;string summary=item.announcement;
        if(bundled){
            if(bundledAddress){
                title=I18n.T("多人生存");secondary="";
                bool found=false;
                try{
                    string cached=ServerManifestChannel.Cached(Path.Combine(GameRoot,"server-manifests"),ServerManifestChannel.EndpointCacheId(item.address),manifestTestKey);
                    if(!String.IsNullOrEmpty(cached)){
                        var pack=ServerManifest.Load(cached,System.Threading.CancellationToken.None);
                        title=I18n.T("多人生存")+"  ·  "+pack.Minecraft;secondary=pack.Release;
                        string localSummary=I18n.T("随服清单")+"   ·   "+pack.Items.Length+" "+I18n.T("项");
                        summary=String.IsNullOrEmpty(item.announcement)?localSummary:item.announcement;
                        found=true;
                    }
                }catch{summary=I18n.T("本机清单待核对，请重新检查。");found=true;}
                if(!found){title=I18n.T("多人生存");secondary="";summary=I18n.T("随服清单：只填写地址即可读取。确认内容前不会下载或改动版本。");item.feedNote=null;}
            }else{try{var offer=StationFeed.Current(GameRoot,BuiltIn.Station,System.Threading.CancellationToken.None);var pack=offer.Pack;title=I18n.T("多人生存")+"  ·  "+pack.Minecraft;secondary=pack.Release;if(offer.Published==0)summary=StationFeed.Bulletin(GameRoot,BuiltIn.Station,offer);else{summary=I18n.T("必备内容")+"   ·   "+String.Join(I18n.IsEnglish?", ":"、",pack.Items.Where(m=>m.Required).Take(4).Select(m=>m.Name));var changes=StationFeed.Bulletin(GameRoot,BuiltIn.Station,offer);date=DateTimeOffset.FromUnixTimeSeconds(offer.Published).LocalDateTime.ToString("yyyy.MM.dd");if(!changes.EndsWith("本次签发未改变模组版本。",StringComparison.Ordinal))releaseNotes=changes;}}catch{summary=I18n.T("本机清单待核对，请重新检查。");}}
        }
        var info=new StackPanel();info.Children.Add(HomeText(bundled?I18n.T("服务器特色"):I18n.T("本机同步记录"),15,Palette.Text(),true));
        if(item.source!=""){string headNote=bundled?(title??"")+(String.IsNullOrEmpty(secondary)?"":"   ·   "+secondary):(item.localRelease??"");if(headNote.Trim().Length>0)info.Children.Add(HomeText(headNote,12,Palette.Subtle(),false,true));foreach(var line in (summary??I18n.T("同步时可预览版本变化。")).Split(new char[]{'\n'},StringSplitOptions.RemoveEmptyEntries)){var t=HomeText(line,13,Palette.Text(),false,true);t.Margin=new Thickness(0,5,0,0);info.Children.Add(t);}if(!String.IsNullOrWhiteSpace(releaseNotes)){var rn=HomeText(I18n.T("清单更新")+" · "+date+"\n"+releaseNotes,13,Palette.Muted(),false,true);rn.Margin=new Thickness(0,7,0,0);info.Children.Add(rn);}bool autoSource=!bundled&&ServerManifestChannel.IsAutoCachedSource(GameRoot,item.id,item.source);var state=HomeText(item.feedNote??(bundled?(String.IsNullOrEmpty(item.address)?I18n.T("同步时检查更新"):I18n.T("随服清单 · 同步时重新读取")):autoSource?I18n.T("随服清单 · 同步时重新读取"):item.source.StartsWith("https://",StringComparison.OrdinalIgnoreCase)?I18n.T("同步时检查服主清单"):I18n.T("使用本地清单")),12,Palette.Subtle(),false,true);state.Margin=new Thickness(0,6,0,0);info.Children.Add(state);Body.Children.Add(Card350(info,new Thickness(17,13,17,13)));}
        if(!bundled&&!String.IsNullOrEmpty(item.address)&&String.IsNullOrEmpty(item.source))Body.Children.Add(Card350(HomeText(I18n.T("随服清单：同步时读取。服务器未提供清单时按原版同步。"),12,Palette.Muted(),false,true),new Thickness(15,11,15,11),true));
        if(!String.IsNullOrEmpty(report)){var rep=Card350(HomeText(report,13,Palette.Warn(),false,true),new Thickness(15,11,15,11),true);Body.Children.Add(rep);}
    }
}
}
