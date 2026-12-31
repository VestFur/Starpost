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
        if(!Configured||p.handoff){Relay(p);return;}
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
    void RefreshShelf(){shelfReport="";RenderLibrary(work!=null);}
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

        if(busy)return;
        LabelOf("LibraryMessage").Text=shelfReport!=""?shelfReport:Configured?"每个实例独立保存世界与设置。":"微软登录尚未启用  ·  可用离线角色，或用正版启动器接力";
        var shelf=UI<StackPanel>("Shelf");var focus=UI<StackPanel>("GameFocus");shelf.Children.Clear();focus.Children.Clear();
        Btn("ArchiveTab").Content=inArchive?"返回列表":"查看归档";
        LabelOf("ShelfLabel").Text=inArchive?"归档区":"实例列表";
        try{
            int skipped;var all=Library.List(GameRoot,out skipped);
            string query=UI<TextBox>("ShelfQuery").Text.Trim();
            var active=all.Where(g=>g.archived==inArchive&&MatchesInstance(g,query)).ToList();
            if(query!="")LabelOf("ShelfLabel").Text="匹配 "+active.Count+" 项";
            LabelOf("CountLabel").Text=all.Count(g=>!g.archived)+" 个实例    /    "+all.Count(g=>g.archived)+" 个归档";
            if(skipped>0)TextLine(shelf,"有 "+skipped+" 个实例描述无法读取，文件已保留。",13,"#FFD696");
            var p=active.FirstOrDefault(g=>g.id==(inArchive?archiveId:prefs.libraryId))??active.FirstOrDefault();
            foreach(var g in active){
                var col=new StackPanel();
                Add(col,Trimmed(g.name,16,p==g?"#FFE8BC":"#EDF4FF",true));
                Add(col,Trimmed(g.Label,13,"#B9D2EB"));
                var card=ActionButton("",()=>SetProfile(g.id,g.archived));
                var face=new DockPanel();Add(face,ProfileTile(g,36));Add(face,col);
                card.Content=face;card.ToolTip=g.name+" · "+g.Label+(String.IsNullOrWhiteSpace(g.memo)?"":"\n"+g.memo);
                card.Padding=new Thickness(8,9,8,9);
                System.Windows.Automation.AutomationProperties.SetName(card,g.name+" · "+g.Label);
                card.HorizontalContentAlignment=HorizontalAlignment.Left;card.Margin=new Thickness(0,0,3,7);
                card.Background=Ink(p==g?"#2C5168":"#16253E");
                if(p==g){card.BorderBrush=Ink("#8DDCCE");card.BorderThickness=new Thickness(3,0,0,0);}
                face.SetBinding(FrameworkElement.WidthProperty,new System.Windows.Data.Binding("ActualWidth"){Source=card,Converter=new RowWidth()});
                Add(shelf,card);
            }
            if(p==null&&query!=""){
                TextLine(focus,"没有匹配的实例",23,"#FFF3D4",12,true);
                TextLine(focus,"可尝试版本号、名称或加载器。",15,"#C6DAEE",7);
                var options=new WrapPanel{Margin=new Thickness(0,16,0,0)};Add(focus,options);Chip(options,"清除筛选",ClearShelfQuery);
                return;
            }
            if(p==null){
                TextLine(shelf,inArchive?"已归档的实例会留在这里。":"第一个实例会出现在这里。",14,"#A7BCD8",6);
                TextLine(focus,inArchive?"已归档":"JAVA EDITION",13,"#99E6DE",4,true);
                TextLine(focus,inArchive?"暂时没有归档":"从第一个世界开始",32,"#FFF3D4",14,true);
                TextLine(focus,inArchive?"归档只收起列表项，随时可以恢复。":"选择右上角「新建实例」下载游戏与加载器。\n已有整合包、游戏目录或清单文件时，可选择「导入」。",16,"#D7E5F7",12);
                if(inArchive)Chip(focus,"返回列表",()=>{inArchive=false;RefreshShelf();});
                return;
            }
            bool running=Running(p);
            if(manageId==p.id&&!running&&!p.archived){RenderManagement(p,focus);return;}
            bool prepared=!p.handoff&&!p.archived&&Engine.LibraryReady(GameRoot,p.id,p.mc,p.Runtime);
            bool incomplete=!p.handoff&&!p.archived&&!prepared&&Engine.HasReadyRecord(GameRoot,p.id);
            int audio=Engine.AudioPending(GameRoot,p);
            TextLine(focus,p.archived?"已归档":running?"●  正在运行":p.handoff?"仅管理文件":prepared?audio>0?"游戏已安装  ·  音频待补 "+audio+" 项":"游戏已安装  ·  启动前复核":incomplete?"游戏文件不完整":"尚未安装游戏",14,incomplete?"#F5CE94":"#99E6DE",6,true);
            InstanceHeading(focus,p);
            int mods=Library.Files(GameRoot,p,true).Count(f=>f.EndsWith(".jar",StringComparison.OrdinalIgnoreCase));
            TextLine(focus,(p.serverId!=null?"服务器同步":p.packProof!=null?"本地导入":"个人实例")+"   ·   "+mods+" 个模组   ·   "+Library.Files(GameRoot,p,false).Count(f=>f.EndsWith(".zip",StringComparison.OrdinalIgnoreCase))+" 个资源包",14,"#ABC5DD",14);
            var row=new WrapPanel{Margin=new Thickness(0,23,0,0)};Add(focus,row);
            if(p.archived)Chip(row,"恢复实例",()=>ChangeProfile(p,p.name,false),true);
            else if(!running){
                if(!p.handoff&&!prepared)Chip(row,Engine.ForgeTarget(p.mc,p.Runtime)==null?"安装游戏":"安装加载器",()=>PrepareProfile(p,false),true);
                else if(p.handoff)Chip(row,"打开目录",()=>OpenGame(p),true);
                else if(Configured)Chip(row,saved==""?"登录并开始":"启动游戏",()=>PrepareProfile(p,true),true);
                else if(Engine.LocalVersion(p))Chip(row,"启动游戏",()=>StartSelectedInstance(p),true);
                else Chip(row,"打开目录",()=>OpenGame(p),true);
                Chip(row,"管理",()=>{manageId=p.id;RefreshShelf();});
            }
            if(p.archived||running)Chip(row,"打开目录",()=>OpenGame(p));

        }catch{TextLine(focus,"实例读取失败，请检查游戏目录与文件权限后刷新列表。",15,"#FFD7A7");}
    }
    sealed class RowWidth:System.Windows.Data.IValueConverter {
        public object Convert(object value,Type type,object parameter,System.Globalization.CultureInfo culture){return Math.Max(0,(double)value-23);}
        public object ConvertBack(object value,Type type,object parameter,System.Globalization.CultureInfo culture){throw new NotSupportedException();}
    }
    void ChangeProfile(GameProfile p,string name,bool archive){
        try{Library.Change(GameRoot,p,name,archive);Dismiss();SetProfile(p.id,p.archived&&archive);}
        catch{Notice("没有保存","请填写可见名称，并检查实例目录是否可写。");}
    }
    void OpenGame(GameProfile p){
        try{Process.Start(new ProcessStartInfo(Library.Game(GameRoot,p)){UseShellExecute=true});}
        catch{Notice("目录未能打开","请刷新实例列表。");}
    }
    void Relay(GameProfile p){
        string path;
        try{path=Library.Game(GameRoot,p);}catch{Notice("实例已变化","请刷新实例列表。");return;}
        if(p.serverId!=null)try{Library.CheckManaged(GameRoot,p);}catch{Notice("请先同步或修复","服务器管理的模组有变化。请从「管理」打开服务器。");return;}
        DialogStart("用正版启动器接力","在已有正版启动器中新建 "+p.Label+" 实例，将游戏目录指向下方 game 文件夹。保持版本一致，避免同时打开两份游戏。此处只提供目录，不传递账号。");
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
            DialogStart("启动「"+p.name+"」",p.Label+"。模组是在本机运行的第三方代码，请仅使用可信来源的文件。");
            DialogActions(ActionButton("返回",Dismiss),ActionButton("确认启动",()=>{Dismiss();PrepareNow(p,true,root,null,false,address);},true));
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
    void PrepareNow(GameProfile p,bool play,string root,string approvedInstaller=null,bool later=false,string address=""){
        RunTask(play?"正在核验游戏账号":"安装 "+p.Label,async ct=>{
            if(p.handoff||p.archived||Running(p)||root!=GameRoot)throw new InvalidDataException("该实例当前不可启动。");
            Library.RequireClosed(root,p);
            if(play&&p.serverId!=null)await Task.Run(()=>Library.CheckManaged(root,p),ct);
            var update=UpdateLibrary(ct);
            if(!play){
                var pending=await Task.Run(()=>Engine.InstallLibrary(root,p.id,p.mc,p.Runtime,prefs.channel,update,ct,approvedInstaller,later),ct);
                if(pending>0){report=(later?"核心可用":"可选择稍后补齐")+" · 还缺 "+pending+" 项可选音频";return;}
                report=p.name+" · 游戏环境已安装。导入的模组请另行核对。";return;
            }
            var account=await GameLogin(ct);ct.ThrowIfCancellationRequested();Library.Game(root,p);
            launching=true;RefreshUI();Progress("正在启动 "+p.name,-1);
            var game=await Task.Run(()=>Engine.LaunchLibrary(root,p.id,p.mc,p.Runtime,account,address));
            if(game==null)throw new IOException("未收到游戏进程，请检查运行环境。");
            games[p.id]=game;game.Exited+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{if(tab==7&&work==null&&!OverlayVisible)RefreshShelf();}));
            game.EnableRaisingEvents=true;report="已启动 "+p.name;
        },false,true);
    }
}
}
