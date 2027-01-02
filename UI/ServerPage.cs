using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IO=System.IO.Path;
namespace Starpost {
sealed partial class MainWindow {
    string serverFocus;
    IEnumerable<ServerEntry> ServerRows(){return new[]{prefs.bundled}.Concat(prefs.servers);}
    void ImportStation(string path){
        if(!ValidSource(path)||String.IsNullOrEmpty(path)){Notice("清单不可用","请选择本机的 .json 或 .mrpack 文件。");return;}
        serverFocus=null;Navigate(3);EditServer(null,path);
    }
    void OpenServerById(string serverId){
        if(work!=null||OverlayVisible)return;
        var focus=ServerRows().FirstOrDefault(s=>s.id==serverId);
        if(focus==null){Notice("原服务器已移除","仍可从「开始游戏」单独使用这个版本。");return;}
        var prev=prefs.selected;bool std=prefs.standard,solo=prefs.solo;
        prefs.selected=focus==prefs.bundled?null:focus.id;prefs.standard=focus!=prefs.bundled;prefs.solo=false;
        try{SavePreferences();}catch{prefs.selected=prev;prefs.standard=std;prefs.solo=solo;Notice("未选用","请检查本机账户目录。");return;}
        serverFocus=focus.id;report="";ready=false;Navigate(3);ReadStateLater();
    }
    static BitmapSource LocalThumb(byte[] bytes){
        if(bytes.Length>2097152)throw new InvalidDataException();
        using(var s=new MemoryStream(bytes)){
            var bmp=new BitmapImage();bmp.BeginInit();bmp.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;
            bmp.CacheOption=BitmapCacheOption.OnLoad;bmp.StreamSource=s;
            bmp.DecodePixelWidth=72;bmp.DecodePixelHeight=72;bmp.EndInit();bmp.Freeze();return bmp;
        }
    }
    void AddIconPicker(string png,Action<string> save,Panel parent=null){
        var p=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,4,0,6)};
        var icon=new Border{Width=36,Height=36,CornerRadius=new CornerRadius(8),Margin=new Thickness(0,0,10,0),Visibility=Visibility.Collapsed};
        if(!String.IsNullOrEmpty(png)&&png.Length<=45000)try{
            icon.Background=new ImageBrush(LocalThumb(Convert.FromBase64String(png)));icon.Visibility=Visibility.Visible;
        }catch{}
        Add(p,icon);
        var state=Copy(png==null?"默认图标":"自选图标",13,Palette.Muted());state.Margin=new Thickness(12,5,0,0);
        Add(p,ActionButton("选择图标",()=>{
            var f=new Microsoft.Win32.OpenFileDialog{Filter="本机图片|*.png;*.jpg;*.jpeg",CheckFileExists=true,DereferenceLinks=false};
            if(f.ShowDialog(this)!=true)return;
            try{
                if(!System.Text.RegularExpressions.Regex.IsMatch(f.FileName,@"^[A-Za-z]:\\")||new FileInfo(f.FileName).Length>2097152)throw new IOException();
                var thumb=LocalThumb(File.ReadAllBytes(f.FileName));
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(new WriteableBitmap(thumb)));
                using(var stream=new MemoryStream()){
                    encoder.Save(stream);if(stream.Length>32768)throw new IOException();
                    save(Convert.ToBase64String(stream.ToArray()));icon.Background=new ImageBrush(thumb);icon.Visibility=Visibility.Visible;state.Text="已选图标 · 仅本机";
                }
            }catch{state.Text="请选择 2 MB 内的 PNG 或 JPG";}
        }));
        var reset=ActionButton("恢复默认",()=>{save(null);icon.Visibility=Visibility.Collapsed;state.Text="默认图标";});reset.Margin=new Thickness(8,0,0,0);
        Add(p,reset);Add(p,state);Add(parent??Dialog,p);
    }
    Border ServerTile(ServerEntry x){
        var tile=new Border{Width=56,Height=56,CornerRadius=new CornerRadius(13),Background=Palette.AccentSoft(),BorderBrush=Palette.AccentBorder(),BorderThickness=new Thickness(1),Margin=new Thickness(0,0,18,0),VerticalAlignment=VerticalAlignment.Center};
        if(!String.IsNullOrWhiteSpace(x.iconPng)&&x.iconPng.Length<45000){
            try{tile.Background=new ImageBrush(LocalThumb(Convert.FromBase64String(x.iconPng)));return tile;}catch{}
        }
        var first=x==prefs.bundled?"✦":System.Globalization.StringInfo.GetNextTextElement(x.name);
        var text=Copy(first,24,x==prefs.bundled?Palette.AccentDeep():Palette.Text(),true);
        text.HorizontalAlignment=HorizontalAlignment.Center;text.VerticalAlignment=VerticalAlignment.Center;tile.Child=text;return tile;
    }
    void ListServersLegacy(){
        var detail=ServerRows().FirstOrDefault(x=>x.id==serverFocus);
        if(detail!=null&&detail==SelectedServer){ServerDetails(detail);return;}
        serverFocus=null;
        Heading("多人联机","选择服务器，查看整合包与更新。");
        var bar=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,15)};
        Add(bar,ActionButton("＋ 添加服务器",()=>EditServer(null),true));
        var check=ActionButton(refreshing?"查询中…":"刷新状态",RefreshStatus);
        check.IsEnabled=ServerRows().Any(x=>x.address!="")&&!refreshing;check.Margin=new Thickness(10,0,0,0);
        Add(bar,check);Add(Body,bar);
        foreach(var item in ServerRows()){
            bool active=item==SelectedServer;
            var box=new Border{CornerRadius=new CornerRadius(14),Background=active?Palette.AccentSoft():Palette.Card(),BorderBrush=active?Palette.Accent():Palette.Border(),BorderThickness=new Thickness(1),Padding=new Thickness(17,14,17,14),Margin=new Thickness(0,0,0,9)};
            var row=new DockPanel();box.Child=row;Add(row,ServerTile(item));
            var group=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            var edit=ActionButton("编辑",()=>EditServer(item));edit.MinWidth=64;edit.Margin=new Thickness(0,0,10,0);Add(group,edit);
            Add(group,ActionButton("查看整合包",()=>OpenServerById(item.id),active));DockPanel.SetDock(group,Dock.Right);Add(row,group);
            var info=new StackPanel{Margin=new Thickness(0,0,10,0),VerticalAlignment=VerticalAlignment.Center};
            Add(info,I18n.Raw(Trimmed(item.name,18,active?Palette.AccentText():Palette.Text(),true)));
            string serverKind=item==prefs.bundled?I18n.T("本群")+"  ·  26.4.1":item.Mode;string serverState=item.installed==null?I18n.T("尚未同步"):I18n.T("已同步")+" "+item.installed+" · "+item.count+" "+I18n.T("项");Add(info,Trimmed(serverKind+"   /   "+serverState,13,Palette.Muted()));
            Add(info,Trimmed(item.address==""?I18n.T("未填写地址"):item.status??item.address,13,Palette.Info()));
            info.Cursor=System.Windows.Input.Cursors.Hand;info.MouseLeftButtonUp+=(s,e)=>OpenServerById(item.id);
            Add(row,info);Add(Body,box);
        }
    }
    void ServerDetailsLegacy(ServerEntry item){
        bool bundled=item==prefs.bundled;
        Heading(item.name,item.address==""?I18n.T("未填写服务器地址"):item.address+(String.IsNullOrEmpty(item.status)?"":"  ·  "+item.status));
        var top=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,0,0,14)};
        var back=ActionButton("‹  服务器列表",()=>{serverFocus=null;Navigate(3);});Add(top,back);
        var edit=ActionButton("编辑服务器",()=>EditServer(item));edit.Margin=new Thickness(9,0,0,0);Add(top,edit);Add(Body,top);
        string version=bundled?I18n.T("Fabric 0.20.1   ·   选择想玩的内容"):item.Mode;
        string content=item.installed==null?I18n.T("尚未同步"):item.installed+"    /    "+(item.loader==""?I18n.T("原版"):"Fabric "+item.loader+"   ·   "+item.count+" "+I18n.T("项"));
        var panel=new Border{Background=Palette.Card(),BorderBrush=Palette.Border(),BorderThickness=new Thickness(1),Padding=new Thickness(18,16,18,16),CornerRadius=new CornerRadius(15),Margin=new Thickness(0,0,0,12)};
        var head=new DockPanel();panel.Child=head;Add(head,ServerTile(item));
        bool bundledAddress=bundled&&!String.IsNullOrEmpty(item.address);
        var go=ActionButton(bundledAddress?(item.installed==null?I18n.T("读取随服清单并同步"):I18n.T("预览更新与调整")):item.source==""?"同步原版":item.installed==null?"选择内容并同步":"检查更新与调整",()=>SyncServer(false,false,false,true),true);
        DockPanel.SetDock(go,Dock.Right);Add(head,go);
        var lines=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
        Add(lines,Copy("客户端整合包",19,Palette.Text(),true));Add(lines,Copy(item.installed==null?version:content,14,Palette.Muted()));Add(head,lines);Add(Body,panel);
        string title=item.localRelease;
        string date="";string secondary="";string releaseNotes=null;
        string summary=item.announcement;
        if(bundled){
            if(bundledAddress){
                title=I18n.T("多人生存");secondary="";
                bool found=false;
                try{
                    string cached=ServerManifestChannel.Cached(Path.Combine(GameRoot,"server-manifests"),ServerManifestChannel.EndpointCacheId(item.address),manifestTestKey);
                    if(!String.IsNullOrEmpty(cached)){
                        var pack=ServerManifest.Load(cached,CancellationToken.None);
                        title=I18n.T("多人生存")+"  ·  "+pack.Minecraft;secondary=pack.Release;
                        string localSummary=I18n.T("随服清单")+"   ·   "+pack.Items.Length+" "+I18n.T("项");
                        summary=String.IsNullOrEmpty(item.announcement)?localSummary:item.announcement;
                        found=true;
                    }
                }catch{summary=I18n.T("本机清单待核对，请重新检查。");found=true;}
                if(!found){title=I18n.T("多人生存");secondary="";summary=I18n.T("随服清单：只填写地址即可读取。确认内容前不会下载或改动版本。");item.feedNote=null;}
            }else{
                try{
                    var offer=StationFeed.Current(GameRoot,BuiltIn.Station,CancellationToken.None);
                    var pack=offer.Pack;title=I18n.T("多人生存")+"  ·  "+pack.Minecraft;secondary=pack.Release;
                    if(offer.Published==0)summary=StationFeed.Bulletin(GameRoot,BuiltIn.Station,offer);
                    else{
                        summary=I18n.T("必备内容")+"   ·   "+String.Join(I18n.IsEnglish?", ": "、",pack.Items.Where(m=>m.Required).Take(4).Select(m=>m.Name));
                        var changes=StationFeed.Bulletin(GameRoot,BuiltIn.Station,offer);
                        date=DateTimeOffset.FromUnixTimeSeconds(offer.Published).LocalDateTime.ToString("yyyy.MM.dd");
                        if(!changes.EndsWith("本次签发未改变模组版本。",StringComparison.Ordinal))releaseNotes=changes;
                    }
                }catch{summary=I18n.T("本机清单待核对，请重新检查。");}
            }
        }
        if(item.profileId!=null){
            var links=new StackPanel{Orientation=Orientation.Horizontal};
            if(!String.IsNullOrEmpty(item.loader)){
                var export=ActionButton("导出整合包",()=>SyncServer(false,true));export.Margin=new Thickness(0,0,8,0);Add(links,export);
            }
            Add(links,ActionButton("查看本版本",()=>{
            try{var p=Library.ForServer(GameRoot,item.id,item.installed,item.loader);
                if(p==null||p.id!=item.profileId)throw new IOException();SelectInLibrary(p);}
            catch{Notice("未找到本版本","请检查游戏目录或版本是否已经归档。");}
            }));
            Row("已同步到本机",item.lastSync==null?content:item.lastSync+"   ·   本机同步",links);
        }
        if(item.source!=""){
            var bulletin=new Border{CornerRadius=new CornerRadius(14),Background=Palette.CardAlt(),BorderBrush=Palette.Border(),BorderThickness=new Thickness(1),
                Padding=new Thickness(20,14,20,14),Margin=new Thickness(0,5,0,6)};
            var note=new StackPanel();bulletin.Child=note;Add(Body,bulletin);
            var bar=new DockPanel();Add(note,bar);
            var small=Copy(bundled?title??"本服内容":item.localRelease??"",13,Palette.Muted());
            small.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(small,Dock.Right);Add(bar,small);
            var heading=Trimmed(bundled?"服务器特色":"本机同步记录",18,Palette.Text(),true);
            if(secondary!="")heading.ToolTip="清单版本  "+secondary;
            Add(bar,heading);
            foreach(var line in (summary??"同步时可预览版本变化。").Split('\n')){
                var row=new DockPanel{Margin=new Thickness(0,6,0,0)};
                int split=line.IndexOf("   ·   ",StringComparison.Ordinal);
                if(split>0&&split<=6){
                    var label=Copy(line.Substring(0,split),14,Palette.AccentText(),true);label.Width=86;Add(row,label);
                }
                Add(row,Copy(split>0&&split<=6?line.Substring(split+7):line,14,Palette.Text()));Add(note,row);
            }
            if(!String.IsNullOrWhiteSpace(releaseNotes)){
                var update=new StackPanel{Margin=new Thickness(18,10,18,6)};
                Add(update,Copy(I18n.T("清单更新")+"   ·   "+date,16,Palette.Text(),true));
                Add(update,Copy(releaseNotes,14,Palette.Muted()));Add(Body,update);
            }
            var state=Copy(item.feedNote??(bundled?(bundledAddress?I18n.T("随服清单 · 同步时重新读取"):"同步时检查更新"):item.source.StartsWith("https://",StringComparison.OrdinalIgnoreCase)?"同步时检查服主清单":"使用本地清单"),13,Palette.Muted());
            state.Margin=new Thickness(1,3,0,0);Add(Body,state);
        }
        if(!String.IsNullOrEmpty(report))Add(Body,Copy(report,14,Palette.Warn()));
    }
}
}