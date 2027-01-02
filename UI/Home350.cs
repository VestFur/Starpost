using System.IO;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
namespace Starpost {
sealed partial class MainWindow {

    int renderCount;
    List<GameProfile> ShelfData(out int skipped){
        return Library.List(GameRoot,out skipped);
    }
    void RenderLibrary(bool busy){
        foreach(var key in new[]{"ShelfFrame","GameFocus"})UI<FrameworkElement>(key).IsEnabled=!busy;
        ShowUI("LibraryStatus",busy||shelfReport!="");ShowUI("LibraryCancel",busy);ShowUI("LibraryMeter",busy);
        Btn("LibraryCancel").IsEnabled=!launching&&!cancelling;
        Btn("LibraryCancel").Content=cancelling?L("正在取消","Cancelling"):L("取消","Cancel");
        if(busy)return;
        int epoch=++renderCount;
        var shelf=UI<StackPanel>("Shelf");var focus=UI<Grid>("GameFocus");
        bool rowFocus=shelf.IsKeyboardFocusWithin;
        var old=visibleProfile;visibleProfile=null;mainAction=null;modFilter=null;
        LabelOf("LibraryMessage").Text=shelfReport;LabelOf("LibraryMessage").ToolTip=shelfReport;
        I18n.Raw(Btn("ArchiveTab")).Content=inArchive?L("返回","Back"):L("归档","Archive");
        I18n.Raw(LabelOf("ShelfLabel")).Text=inArchive?L("已归档","Archived"):L("我的版本","Versions");
        focus.Children.Clear();shelf.Children.Clear();
        try{
            int skipped;var all=ShelfData(out skipped);
            string query=UI<TextBox>("ShelfQuery").Text.Trim();
            var items=all.Where(g=>g.archived==inArchive&&MatchesInstance(g,query)).ToList();
            var p=items.FirstOrDefault(g=>g.id==(inArchive?archiveId:prefs.libraryId))
                ??items.FirstOrDefault(g=>g.id==prefs.lastLaunchedId)??items.FirstOrDefault();
            if(manageId!=null && (p==null||p.id!=manageId||Running(p)||p.archived))manageId=null;
            ShowUI("ShelfFrame",manageId==null);Fit(ActualWidth>0?ActualWidth:Width,Height);
            visibleProfile=p;
            if(manageId!=null){RenderManagementPro(p,focus);return;}
            I18n.Raw(LabelOf("CountLabel")).Text=items.Count+L(" 个版本"," versions");
            if(skipped>0)Add(shelf,HomeText(skipped+L(" 个版本无法读取，文件已保留"," unreadable profiles kept"),12,Palette.Warn()));

            foreach(var item in items){
                var g=item;bool current=p==g;
                var b=Act("profile."+g.id,g.name,()=>SetProfile(g.id,g.archived));
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Margin=new Thickness(0,0,2,4);
                b.BorderBrush=current?Palette.AccentBorder():Brushes.Transparent;b.BorderThickness=new Thickness(3,0,0,0);
                b.Background=current?Palette.AccentSoft():Brushes.Transparent;b.Padding=new Thickness(10,10,8,10);
                var row=new DockPanel();var tile=ProfileTile(g,36);
                if(g.thumbnail==null)StationTile(tile,g);
                Add(row,tile);
                if(g.favorite)AtRight(row,IconMark("\uE735",14,Palette.AccentText()));
                var labels=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                Add(labels,Line(g.name,14,current?Palette.AccentText():Palette.Text(),true));
                var sub=Line(g.Label,12,Palette.Muted());Add(labels,sub);Add(row,labels);
                if(!current&&!g.archived&&g.id==prefs.lastLaunchedId)Add(labels,Line(L("上次启动","Last launched"),11,Palette.AccentText()));
                labels.SizeChanged+=(s,e)=>sub.Text=e.NewSize.Width<78?g.mc:e.NewSize.Width<135?g.mc+" · "+(g.Fabric?"Fabric":g.Platform=="vanilla"?L("原版","Vanilla"):g.Platform):g.Label;b.Content=row;
                b.ToolTip=g.name+"  ·  "+g.Label+(String.IsNullOrWhiteSpace(g.memo)?"":"\n"+g.memo);Add(shelf,b);
                if(current&&rowFocus)Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{if(epoch==renderCount&&b.IsVisible){b.Focus();b.BringIntoView();}}));

            }
            if(p==null){
                EmptyState(focus,query!=""?L("没有匹配的版本","No results"):inArchive?L("归档为空","No archives"):L("从第一个世界开始","Your first world"),
                    query!=""?L("尝试名称、版本号或加载器。","Try a name, version or loader."):inArchive?L("归档后可在这里恢复。","Restore archived versions here."):L("从左侧新建或导入版本。","Create or import a version on the left."),
                    query!=""?L("清除筛选","Clear search"):null,query!=""?(Action)ClearShelfQuery:null);return;
            }
            bool prepared=!p.handoff&&!p.archived&&Engine.LibraryReady(GameRoot,p.id,p.mc,p.Runtime);
            bool incomplete=!p.handoff&&!p.archived&&!prepared&&Engine.HasReadyRecord(GameRoot,p.id);
            int audio=Engine.AudioPending(GameRoot,p);
            RenderHomeFocus(focus,p,Running(p),prepared,incomplete,audio);
            if(old==null&&query==""){
                var selected=FindStationButton(shelf,"profile."+p.id);
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                    if(selected!=null&&selected.IsVisible&&epoch==renderCount)selected.BringIntoView();
                }));
            }
            if(old!=null&&old.id!=p.id)Slide(heroWords,all.FindIndex(g=>g.id==p.id)<all.FindIndex(g=>g.id==old.id)?-1:1,true);
        }catch(Exception){
            manageId=null;ShowUI("ShelfFrame",true);Fit(ActualWidth,Height);focus.Children.Clear();
            EmptyState(focus,L("无法读取版本","Cannot read version"),L("请检查游戏目录和权限。","Check the game directory and permissions."),L("重试","Retry"),RefreshShelf);
        }
    }
    // Distinct 16×16 landscape thumbnails, used only where no player icon was supplied.
    readonly Dictionary<int,ImageSource> stampCache=new Dictionary<int,ImageSource>();
    void StationTile(Border tile,GameProfile g){
        tile.Child=null;tile.CornerRadius=new CornerRadius(6);
        RenderOptions.SetBitmapScalingMode(tile,BitmapScalingMode.NearestNeighbor);
        int n=g.id.Aggregate(0,(a,c)=>(a*31+c)&32767)%5;
        if(stampCache.ContainsKey(n)){tile.Background=new ImageBrush(stampCache[n]);return;}
        string[] sky={"#345780","#533C74","#8E4A54","#32757B","#394871"};
        string[] edge={"#7ACAC0","#D198DE","#FFB566","#8CC87A","#84B3FB"};
        var group=new DrawingGroup();
        using(var dc=group.Open()){
            Action<int,int,int,int,string> rect=(x,y,w,h,c)=>dc.DrawRectangle(Palette.B(c),null,new Rect(x,y,w,h));
            rect(0,0,16,16,sky[n]);rect(9,3,4,3,"#FFE89F");rect(10,2,2,5,"#FFE89F");rect(4,3,1,1,"#FFF2C9");
            for(int i=0;i<16;i++){int y=6+Math.Abs(i-(n+3))%7;rect(i,y,1,16-y,edge[n]);if(y<8)rect(i,y,1,1,"#FDF6DE");}
            for(int i=0;i<16;i++){int y=10+(int)(2*Math.Sin(i*.36+n));rect(i,y,1,16-y,"#17293E");}
            if(n==3||n==0){
                for(int j=0;j<3;j++){int x=3+j*5,y=5+j%2*3;rect(x,y,1,7,"#153744");rect(x-1,y+2,3,4,"#18534F");rect(x-2,y+4,5,2,"#18534F");}
                rect(0,14,16,2,"#3E8480");
            }else if(n==4){
                rect(2,8,4,5,"#F5DBAF");rect(2,10,4,1,"#B74743");rect(1,6,6,2,"#A34543");rect(3,7,2,1,"#FFF7C0");
                rect(0,13,16,3,"#446BAF");rect(2,14,6,1,"#72AACA");
            }else if(n==1){
                rect(0,13,16,3,"#826195");rect(0,14,7,1,"#DDA4DA");rect(3,10,2,4,"#D6A2E2");
            }else{
            rect(9,11,4,3,"#835449");rect(10,10,2,1,"#835449");rect(10,12,1,1,"#FFDE7E");rect(12,12,1,1,"#FFDE7E");}
        }
        group.Freeze();
        var visual=new DrawingVisual();using(var c=visual.RenderOpen())c.DrawDrawing(group);
        var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(16,16,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);bitmap.Freeze();
        stampCache[n]=bitmap;tile.Background=new ImageBrush(bitmap);
    }
    string Actor(GameProfile p,string mode,out string key){
        key="";
        if(mode=="microsoft")return Configured?saved:"";
        if(mode=="thirdparty"){
            var list=ThirdParty.List(Home);var a=list.FirstOrDefault(x=>x.Current);
            if(a!=null){key=a.Key;return a.Name;}return "";
        }
        try{return Engine.LocalRoster.Read(Home).Choice(p.id)??"";}catch{return "";}
    }
    StackPanel heroWords;
    void RenderHomeFocus(Panel focus,GameProfile p,bool running,bool prepared,bool incomplete,int audio){
        string mode=HomeMode(p),key;string who=Actor(p,mode,out key)??"";
        bool blocked=mode=="offline"&&!Engine.LocalVersion(p)||mode=="microsoft"&&!Configured;
        string role=mode=="offline"?L("离线角色","Offline"):mode=="thirdparty"?L("第三方账户","Third party"):L("微软账户","Microsoft");
        string status=p.archived?L("已归档","Archived"):running?L("游戏运行中","Running"):p.handoff?L("仅管理文件","Files only"):
            !prepared?(incomplete?L("游戏文件不完整","Files missing"):L("尚未安装","Not installed")):
            blocked?(mode=="offline"?L("此版本不支持离线角色","Offline play unavailable"):L("微软登录尚未启用","Microsoft sign-in unavailable")):
            who==""?L("需要角色","Player required"):audio>0?L("可启动 · 部分音频待补","Ready · optional audio missing"):L("准备就绪","Ready to play");
        string action=p.archived?L("恢复版本","Restore"):running?L("正在运行","Running"):p.handoff?L("打开目录","Open folder"):
            !prepared?(incomplete?L("修复游戏文件","Repair files"):L("安装游戏","Install game")):
            blocked?L("切换账户","Switch account"):who==""?(mode=="microsoft"?L("登录并启动","Sign in & play"):L("选择角色","Choose player")):L("启动游戏","Play");
        var stack=new StackPanel();var scroll=new ScrollViewer{Content=stack,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false};
        homeScroll=scroll;Add(focus,scroll);
        var hero=new Grid{ClipToBounds=true,Background=Palette.Bg()};Add(stack,hero);
        heroWords=new StackPanel{HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
        var words=heroWords;Add(hero,words);
        var actions=new StackPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
        Add(hero,actions);
        var signal=new DockPanel();
        var gold=Palette.AccentText();
        Add(signal,IconMark(prepared&&!blocked&&who!=""?"\uE73E":"\uE946",14,gold));
        if(p.id==prefs.lastLaunchedId&&prepared&&!p.archived&&!running&&!blocked&&who!="")
            status+=L("   ·   上次启动","   ·   Last launched");
        var state=Line(status,13,gold,true);state.ToolTip=status;state.Margin=new Thickness(8,0,0,0);Add(signal,state);Add(words,signal);
        var title=TagAs(Line(p.name,38,Palette.Text(),true),"world.name");title.ToolTip=p.name;title.FontWeight=FontWeights.Bold;title.Margin=new Thickness(-2,4,0,0);Add(words,title);
        var meta=Line("Minecraft  "+p.Label,14,Palette.Muted());meta.ToolTip=meta.Text;Add(words,meta);
        if(!p.archived&&!p.handoff){
            try{
                int mods=p.Mods?Library.Files(GameRoot,p,true).Count(x=>x.EndsWith(".jar",StringComparison.OrdinalIgnoreCase)):0;
                int packs=ContentPacks.List(GameRoot,p,ContentPackType.ResourcePack).Count(x=>x.Enabled);
                int shaders=ContentPacks.List(GameRoot,p,ContentPackType.ShaderPack).Count(x=>x.Enabled);
                string text=mods+L(" 个模组"," mods")+"    ·    "+packs+L(" 个资源包"," packs")+"    ·    "+shaders+L(" 套光影"," shaders");
                var info=Line(text,13,Palette.Muted());info.ToolTip=text;info.Margin=new Thickness(0,12,0,0);Add(words,info);
            }catch(IOException){}catch(InvalidDataException){}catch(UnauthorizedAccessException){}
            var player=Act("player",who!=""?who:role,()=>{if(CommitTarget(p))ChooseActor(p);});player.Margin=new Thickness(0,0,0,8);
            player.HorizontalAlignment=HorizontalAlignment.Left;player.Padding=new Thickness(6,5,7,5);
            var row=new DockPanel();Add(row,IconMark("\uE77B",16,Palette.Text()));AtRight(row,IconMark("\uE76C",11,Palette.Text()));
            var label=Line((who==""?L("未选择","Choose"):who)+"  ·  "+role,13,Palette.Text());
            label.Margin=new Thickness(9,0,9,0);Add(row,label);player.Content=row;player.ToolTip=label.Text;Add(actions,player);player.IsEnabled=!running;
        }
        mainAction=Act("primary",action,()=>{
            if(work!=null||OverlayVisible||running||visibleProfile!=p||!CommitTarget(p))return;
            if(p.archived)ChangeProfile(p,p.name,false);
            else if(p.handoff)OpenGame(p);
            else if(!prepared)PrepareProfile(p,false);
            else if(blocked)Navigate(6);
            else if(who==""&&mode!="microsoft")ChooseActor(p);
            else PrepareNow(p,true,GameRoot,null,false,"",mode,key);
        },"primary");
        mainAction.IsEnabled=!running;mainAction.MinHeight=50;mainAction.MinWidth=184;mainAction.HorizontalAlignment=HorizontalAlignment.Left;
        mainAction.Margin=new Thickness(0,p.archived||p.handoff?24:0,0,0);
        var content=new StackPanel{Orientation=Orientation.Horizontal};
        Add(content,IconMark(p.archived?"\uE777":p.handoff?"\uE8B7":!prepared?"\uE896":blocked||who==""?"\uE77B":"\uE768",18,Palette.AccentInk()));
        var call=Line(action,17,Palette.AccentInk(),true);call.Margin=new Thickness(11,0,0,0);Add(content,call);mainAction.Content=content;Add(actions,mainAction);
        var tools=new StackPanel();Add(stack,tools);
        var header=new DockPanel();Add(tools,header);
        var settings=Act("manage",L("版本设置","Version settings"),()=>OpenManagement(p,"overview"));
        settings.Foreground=Palette.AccentText();AtRight(header,settings);
        var heading=Line(L("版本管理","Manage version"),17,Palette.Text(),true);heading.VerticalAlignment=VerticalAlignment.Center;Add(header,heading);
        var links=new UniformGrid{Columns=3};Add(tools,links);
        if(!p.archived&&!running){
            Shortcut(links,"mods",L("模组","Mods"),"\uE74C",()=>OpenManagement(p,"mods"));
            Shortcut(links,"packs",L("资源包","Resource packs"),"\uE7B8",()=>OpenManagement(p,"packs"));
            Shortcut(links,"shaders",L("光影","Shaders"),"\uE706",()=>OpenManagement(p,"shaders"));
            Shortcut(links,"worlds",L("存档","Worlds"),"\uE909",()=>OpenManagement(p,"worlds"));
            Shortcut(links,"shots",L("截图","Screenshots"),"\uE91B",()=>OpenManagement(p,"shots"));
            Shortcut(links,"folder",L("版本目录","Game folder"),"\uE8B7",()=>OpenManagement(p,"folder"));
        }else{
            settings.Visibility=Visibility.Collapsed;heading.Text=p.archived?L("恢复后可管理内容","Restore to manage content"):L("退出游戏后可管理内容","Close the game to manage content");
            if(running)Shortcut(links,"folder",L("版本目录","Game folder"),"\uE8B7",()=>OpenTool(p,"folder"));
        }
        Action resize=()=>{
            double w=scroll.ActualWidth,h=scroll.ActualHeight;bool compact=w<630;
            bool narrow=w<555;
            double inset=compact?21:40;
            hero.Height=narrow?210:Math.Max(180,Math.Min(263,h*.38));
            words.Margin=new Thickness(inset,narrow?14:0,0,0);words.Width=Math.Max(175,w-2*inset-(narrow?18:220));meta.Text=w<600?p.Label:"Minecraft  "+p.Label;
            words.VerticalAlignment=narrow?VerticalAlignment.Top:VerticalAlignment.Center;
            actions.VerticalAlignment=narrow?VerticalAlignment.Bottom:VerticalAlignment.Center;
            actions.Orientation=narrow?Orientation.Horizontal:Orientation.Vertical;
            actions.Margin=new Thickness(inset,0,inset+(compact?10:0),narrow?15:0);
            actions.Width=narrow?Math.Max(250,w-2*inset-18):198;
            actions.HorizontalAlignment=HorizontalAlignment.Right;
            mainAction.Width=mainAction.MinWidth=narrow?145:198;
            mainAction.MinHeight=narrow?42:50;
            call.FontSize=narrow?14:17;
            if(actions.Children.Count>1){
                var picker=(Button)actions.Children[0];picker.Width=narrow?Math.Max(95,actions.Width-150):198;
                picker.Margin=new Thickness(0,0,0,narrow?0:8);
            }
            title.FontSize=compact?26:w<820?32:38;title.LineHeight=title.FontSize*1.4;
            tools.Margin=new Thickness(compact?14:30,compact?9:19,compact?14:30,6);
            header.Margin=new Thickness(8,0,0,compact?1:8);
            links.Columns=w<480&&I18n.IsEnglish?1:w<650||h>530?2:3;
            foreach(Border item in links.Children)((Button)item.Child).Height=compact?45:62;
        };
        scroll.SizeChanged+=(s,e)=>resize();resize();
    }
    void Shortcut(Panel host,string id,string label,string glyph,Action run){
        var b=Act(id,label,run);b.HorizontalContentAlignment=HorizontalAlignment.Stretch;b.Padding=new Thickness(10,4,10,4);
        var row=new DockPanel();var icon=IconMark(glyph,19,Palette.AccentText());icon.Margin=new Thickness(0,0,13,0);Add(row,icon);
        var tip=IconMark("\uE76C",10,Palette.Subtle());AtRight(row,tip);
        var name=Line(label,14,Palette.Text());name.ToolTip=label;Add(row,name);b.Content=row;Add(host,Rule(b,0));
    }
    // Typing filters the shelf but doesn't change the stored target. Commit on use.
    bool CommitTarget(GameProfile p){
        if(p.archived||prefs.libraryId==p.id)return true;
        string previous=prefs.libraryId;prefs.libraryId=p.id;
        try{SavePreferences();return true;}
        catch{prefs.libraryId=previous;Notice(L("无法保存选择","Cannot select version"),L("请检查本机目录权限。","Check directory permissions."));return false;}
    }
    void ChooseActor(GameProfile p){
        if(HomeMode(p)=="offline"&&Engine.LocalVersion(p))LocalPicker(p,false);
        else if(HomeMode(p)=="thirdparty"&&ThirdParty.List(Home).Length==0)AddThirdPartyDialog(p,null);
        else Navigate(6);
    }
    void OpenTool(GameProfile p,string key){
        if(key=="folder")OpenGame(p);
        else if(key=="shots"||key=="modDir")OpenInstanceFolder(p,key=="shots"?"screenshots":"mods");
        else if(key=="worlds")WorldDialog(p);
        else if(key=="localMod")PickContent(p,true);
        else if(key=="onlineMod")FindLocal(p);
        else{
            ccProfileId=p.id;ccWorld=null;ccQuery="";ccOffset=0;ccPage=null;
            ccType=key=="shaders"?ContentPackType.ShaderPack:ContentPackType.ResourcePack;ContentCenter(p);
        }
    }
}
}
