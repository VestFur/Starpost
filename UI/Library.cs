using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IO=System.IO.Path;

namespace Starpost {
sealed partial class MainWindow {
    bool inArchive;
    string manageId;
    void SelectInLibrary(GameProfile p){
        Dismiss();manageId=null;ClearShelfQuery();Navigate(7);SetProfile(p.id,p.archived);
    }
    void LaunchProfile(GameProfile p,string address){
        SelectInLibrary(p);
        if(Running(p)||p.archived)return;
        if(p.handoff){Relay(p);return;}
        PrepareProfile(p,true,address);
    }
    string archiveId;
    string shelfReport="";
    readonly Dictionary<string,Process> games=new Dictionary<string,Process>();
    void ConnectLibrary(){
        On("NewGame",()=>NewGame(false));On("ImportGame",ImportGame);
        On("ArchiveTab",()=>{manageId=null;inArchive=!inArchive;ClearShelfQuery();RefreshShelf();});
        On("ClearQuery",ClearShelfQuery);
        UI<TextBox>("ShelfQuery").TextChanged+=(s,e)=>{
            bool empty=UI<TextBox>("ShelfQuery").Text=="";
            ShowUI("QueryHint",empty);ShowUI("ClearQuery",!empty);
            manageId=null;if(work==null&&tab==7)RefreshShelf();
        };
        On("RefreshShelf",RefreshShelf);On("LibraryCancel",Cancel);
    }
    void RefreshShelf(){shelfReport="";RenderLibrary(work!=null);I18n.Apply(view);}
    void SetProfile(string id,bool archived){
        if(manageId!=id)manageId=null;
        if(archived)archiveId=id;
        else{
            string previous=prefs.libraryId;prefs.libraryId=id;
            try{SavePreferences();}catch{prefs.libraryId=previous;Notice("未保存选择","请检查本机数据目录的写入权限。");}
        }
        inArchive=archived;RefreshShelf();
    }
    bool Running(GameProfile p){
        Process game;if(!games.TryGetValue(p.id,out game))return false;
        try{if(!game.HasExited)return true;}catch{}
        game.Dispose();games.Remove(p.id);return false;
    }
    static TextBlock TextLine(Panel panel,string text,double size,string color,int top=0,bool bold=false){
        var t=Copy(text,size,color,bold);t.Margin=new Thickness(0,top,0,0);Add(panel,t);return t;
    }
    Button Chip(Panel panel,string label,Action run,bool primary=false){
        var b=ActionButton(label,run,primary);b.Margin=new Thickness(0,0,9,9);b.Padding=new Thickness(15,10,15,10);
        if(!primary)b.FontSize=14;
        Add(panel,b);return b;
    }
    void RenderLibrary(bool busy){
        foreach(var key in new[]{"NewGame","ImportGame","ArchiveTab","RefreshShelf","ShelfQuery","ClearQuery","Shelf","GameFocus"})UI<FrameworkElement>(key).IsEnabled=!busy;
        ShowUI("LibraryCancel",busy);ShowUI("LibraryMeter",busy);
        Btn("LibraryCancel").IsEnabled=!launching&&!cancelling;

        bool managing=manageId!=null;
        UI<Border>("ShelfFrame").Visibility=managing?Visibility.Collapsed:Visibility.Visible;
        ((ColumnDefinition)view.FindName("ShelfColumn")).Width=managing?new GridLength(0):new GridLength(27,GridUnitType.Star);
        ((ColumnDefinition)view.FindName("ShelfGap")).Width=managing?new GridLength(0):new GridLength(14);
        if(busy)return;
        LabelOf("LibraryMessage").Text=shelfReport!=""?shelfReport:Configured?"每个版本独立保存世界与设置。":"微软登录尚未启用  ·  可用离线角色，或用正版启动器接力";
        var shelf=UI<StackPanel>("Shelf");var focus=UI<StackPanel>("GameFocus");shelf.Children.Clear();focus.Children.Clear();
        Btn("ArchiveTab").Content=inArchive?"返回列表":"查看归档";
        LabelOf("ShelfLabel").Text=inArchive?"归档区":"版本列表";
        try{
            int skipped;var all=Library.List(GameRoot,out skipped);
            string query=UI<TextBox>("ShelfQuery").Text.Trim();
            var active=all.Where(g=>g.archived==inArchive&&MatchesInstance(g,query)).ToList();
            if(query!="")LabelOf("ShelfLabel").Text="匹配 "+active.Count+" 项";
            LabelOf("CountLabel").Text=all.Count(g=>!g.archived)+" 个版本    /    "+all.Count(g=>g.archived)+" 个归档";
            if(skipped>0)TextLine(shelf,"有 "+skipped+" 个版本描述无法读取，文件已保留。",13,"#FFD696");
            var p=active.FirstOrDefault(g=>g.id==(inArchive?archiveId:prefs.libraryId))??active.FirstOrDefault();
            foreach(var g in active){
                var col=new StackPanel();
                var nm=I18n.Raw(HomeText((g.favorite?"★ ":"")+g.name,15,Palette.Text(),true,false));Add(col,nm);
                var lb=HomeText(g.Label+(String.IsNullOrWhiteSpace(g.category)?"":"   ·   "+g.category),12,Palette.Muted(),false,false);Add(col,lb);
                if(p==g){var dot=HomeText("▸ "+I18n.T("当前"),11,Palette.AccentDeep(),true,false);Add(col,dot);}
                var card=ActionButton("",()=>SetProfile(g.id,g.archived));
                var face=new DockPanel();Add(face,ProfileTile(g,36));Add(face,col);
                card.Content=face;card.ToolTip=g.name+" · "+g.Label+(String.IsNullOrWhiteSpace(g.memo)?"":"\n"+g.memo);I18n.Raw(card);
                card.Padding=new Thickness(8,9,8,9);
                System.Windows.Automation.AutomationProperties.SetName(card,g.name+" · "+g.Label);
                card.HorizontalContentAlignment=HorizontalAlignment.Left;card.Margin=new Thickness(0,0,3,7);
                card.Background=p==g?Palette.AccentSoft():Palette.Card();card.BorderBrush=p==g?Palette.Accent():Palette.Border();card.BorderThickness=p==g?new Thickness(2,0,0,0):new Thickness(1,0,0,0);
                face.SetBinding(FrameworkElement.WidthProperty,new System.Windows.Data.Binding("ActualWidth"){Source=card,Converter=new RowWidth()});
                Add(shelf,card);
            }
            if(p==null&&query!=""){
                TextLine(focus,"没有匹配的版本",23,"#FFF3D4",12,true);
                TextLine(focus,"可尝试版本号、名称或加载器。",15,"#C6DAEE",7);
                var options=new WrapPanel{Margin=new Thickness(0,16,0,0)};Add(focus,options);Chip(options,"清除筛选",ClearShelfQuery);
                return;
            }
            if(p==null){
                TextLine(shelf,inArchive?"已归档的版本会留在这里。":"第一个版本会出现在这里。",14,"#A7BCD8",6);
                TextLine(focus,inArchive?"已归档":"JAVA EDITION",13,"#99E6DE",4,true);
                TextLine(focus,inArchive?"暂时没有归档":"从第一个世界开始",32,"#FFF3D4",14,true);
                TextLine(focus,inArchive?"归档只收起列表项，随时可以恢复。":"选择右上角「新建版本」下载游戏与加载器。\n已有整合包、游戏目录或清单文件时，可选择「导入」。",16,"#D7E5F7",12);
                if(inArchive)Chip(focus,"返回列表",()=>{inArchive=false;RefreshShelf();});
                return;
            }
            bool running=Running(p);
            if(manageId==p.id&&!running&&!p.archived){RenderManagementPro(p,focus);return;}
            bool prepared=!p.handoff&&!p.archived&&Engine.LibraryReady(GameRoot,p.id,p.mc,p.Runtime);
            bool incomplete=!p.handoff&&!p.archived&&!prepared&&Engine.HasReadyRecord(GameRoot,p.id);
            int audio=Engine.AudioPending(GameRoot,p);
            RenderHomeFocus(focus,p,running,prepared,incomplete,audio);
        }catch{TextLine(focus,"版本读取失败，请检查游戏目录与文件权限后刷新列表。",15,"#FFD7A7");}
    }
    sealed class RowWidth:System.Windows.Data.IValueConverter {
        public object Convert(object value,Type type,object parameter,System.Globalization.CultureInfo culture){return Math.Max(0,(double)value-23);}
        public object ConvertBack(object value,Type type,object parameter,System.Globalization.CultureInfo culture){throw new NotSupportedException();}
    }
    void ChangeProfile(GameProfile p,string name,bool archive){
        try{Library.Change(GameRoot,p,name,archive);Dismiss();SetProfile(p.id,p.archived&&archive);}
        catch{Notice("没有保存","请填写可见名称，并检查版本目录是否可写。");}
    }
    void OpenGame(GameProfile p){
        try{Process.Start(new ProcessStartInfo(Library.Game(GameRoot,p)){UseShellExecute=true});}
        catch{Notice("目录未能打开","请刷新版本列表。");}
    }
    void Relay(GameProfile p){
        string path;
        try{path=Library.Game(GameRoot,p);}catch{Notice("版本已变化","请刷新版本列表。");return;}
        if(p.serverId!=null)try{Library.CheckManaged(GameRoot,p);}catch{Notice("请先同步或修复","服务器管理的模组有变化。请从「管理」打开服务器。");return;}
        DialogStart("用正版启动器接力","在已有正版启动器中新建 "+p.Label+" 版本，将游戏目录指向下方 game 文件夹。保持版本一致，避免同时打开两份游戏。此处只提供目录，不传递账号。");
        var field=Field("游戏目录",path,300);field.IsReadOnly=true;
        DialogActions(ActionButton("返回",Dismiss),ActionButton("打开目录",()=>OpenGame(p)),ActionButton("复制目录",()=>{
            try{Clipboard.SetText(path);}catch{field.Focus();field.SelectAll();}
        },true));
    }
    Action<string,int> UpdateLibrary(CancellationToken ct){
        return (text,value)=>Dispatcher.BeginInvoke(new Action(()=>{if(work!=null&&!ct.IsCancellationRequested&&work.Token==ct)Progress(text,value);}));
    }
    void ComparePack(GameProfile p){
        string reportText=null,root=GameRoot;
        RunTask("按导入记录核对模组",async ct=>{
            reportText=await Task.Run(()=>Library.CheckImport(root,p,ct),ct);
        },false,true,()=>Notice("导入模组核对",reportText));
    }
    void StartSelectedInstance(GameProfile p){
        string name="";
        try{name=Engine.LocalRoster.Read(Home).Choice(p.id);}catch{}
        if(name!=""&&!p.Mods&&p.serverId==null)StartLocalGame(p,name);
        else LocalPicker(p,true);
    }
    void PrepareProfile(GameProfile p,bool play,string address=""){
        string root=GameRoot;
        if(play){
            DialogStart("启动「"+p.name+"」",p.Label+"。选择本次使用的账户方式；模组是在本机运行的第三方代码，请仅使用可信来源的文件。");
            var actions=new System.Collections.Generic.List<Button>();
            actions.Add(ActionButton("返回",Dismiss));
            bool canOffline=Engine.LocalVersion(p);
            if(Configured)actions.Add(ActionButton("微软账户启动",()=>{Dismiss();PrepareNow(p,true,root,null,false,address,"microsoft");}));
            actions.Add(ActionButton("第三方账户启动",()=>{Dismiss();ThirdPartyLaunch(p,address);}));
            if(canOffline)actions.Add(ActionButton("离线角色启动",()=>{Dismiss();string who="";try{who=Engine.LocalRoster.Read(Home).Choice(p.id);}catch{}if(who=="")LocalPicker(p,true);else PrepareNow(p,true,root,null,false,address,"offline");},!Configured));
            DialogActions(actions.ToArray());
        }else{
            var pin=Engine.ForgeTarget(p.mc,p.Runtime);
            if(pin==null){
                DialogStart("安装 "+p.name,p.Label+"。只核对游戏环境，不覆盖已有模组与存档。");
                var later=AudioChoice();
                DialogActions(ActionButton("取消",Dismiss),ActionButton("开始安装",()=>{Dismiss();PrepareNow(p,false,root,null,later.IsChecked==true);},true));
                return;
            }
            DialogStart("核对 "+pin.Kind+" 客户端安装器",p.Label+"。仅安装运行环境，不会补全或替换个人模组。");
            TextLine(Dialog,pin.Url+"\nSHA-256  "+pin.Hash+"\n"+pin.Bytes+" 字节",13,"#B3D4E7",6);
            TextLine(Dialog,"确认后联网下载本体、Java 和上述文件。摘要匹配后，用便携 Java 在新建独立目录运行该官方安装器，生成补丁并下载依赖库。安装器会执行第三方代码，目录隔离不等于沙盒。",14,"#FFD89C",10);
            TextLine(Dialog,"不读取其他启动器的账号。此加载器未开放离线角色，需要时可使用正版启动器接力。",14,"#DFEAF7",6);
            var delayed=AudioChoice();
            DialogActions(ActionButton("同意并运行此安装器",()=>{Dismiss();PrepareNow(p,false,root,pin.Hash,delayed.IsChecked==true);}),ActionButton("暂不安装",Dismiss,true));
        }
    }
    void PrepareNow(GameProfile p,bool play,string root,string approvedInstaller=null,bool later=false,string address="",string mode="microsoft",string thirdKey=null){
        RunTask(play?(mode=="offline"?"正在核对本机游戏文件":"正在核验游戏账号"):"安装 "+p.Label,async ct=>{
            if(p.handoff||p.archived||Running(p)||root!=GameRoot)throw new InvalidDataException("该版本当前不可启动。");
            Library.RequireClosed(root,p);
            if(play&&p.serverId!=null)await Task.Run(()=>Library.CheckManaged(root,p),ct);
            var update=UpdateLibrary(ct);
            if(!play){
                var pending=await Task.Run(()=>Engine.InstallLibrary(root,p.id,p.mc,p.Runtime,prefs.channel,update,ct,approvedInstaller,later),ct);
                if(pending>0){report=(later?"核心可用":"可选择稍后补齐")+" · 还缺 "+pending+" 项可选音频";return;}
                report=p.name+" · 游戏环境已安装。导入的模组请另行核对。";return;
            }
            GameAccount account=null;string offlineName=null;
            if(mode=="offline"){
                offlineName=Engine.LocalRoster.Read(Home).Choice(p.id);
                if(offlineName=="")throw new InvalidDataException("请先为该版本选择离线角色。");
                if(!Engine.LocalVersion(p))throw new InvalidDataException("该版本当前不可使用离线角色启动。");
            }else if(mode=="thirdparty"){
                await Task.Run(()=>ThirdParty.Select(Home,thirdKey,ct),ct);
                account=await Task.Run(()=>ThirdParty.Active(Home,thirdKey,ct),ct);
            }else account=await GameLogin(ct);
            ct.ThrowIfCancellationRequested();Library.Game(root,p);
            launching=true;RefreshUI();Progress(mode=="offline"?"正在核对本机游戏文件 · "+offlineName:"正在启动 "+p.name,-1);
            var game=mode=="offline"?await Task.Run(()=>Engine.LaunchLocal(root,p,offlineName,ct)):await Task.Run(()=>Engine.LaunchLibrary(root,p.id,p.mc,p.Runtime,account,address));
            if(game==null)throw new IOException("未收到游戏进程，请检查运行环境。");
            games[p.id]=game;game.Exited+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{if(tab==7&&work==null&&!OverlayVisible)RefreshShelf();}));
            game.EnableRaisingEvents=true;report=mode=="offline"?"已启动 "+p.name+" · 离线角色 "+offlineName:mode=="thirdparty"?"已启动 "+p.name+" · 第三方账户 "+account.Name:"已启动 "+p.name;
        },false,true);
    }
}
}