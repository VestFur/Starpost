using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Starpost {
sealed partial class MainWindow {
    bool guideFromAbout;
    static SolidColorBrush Ink(string hex){
        var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);b.Freeze();return b;
    }
    static TextBlock Copy(string text,double size,string fg,bool bold=false){
        return new TextBlock{Text=text,FontSize=size,LineHeight=size*1.55,Foreground=Ink(fg),
            FontWeight=bold?FontWeights.Bold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap};
    }
    Button ActionButton(string label,Action action,bool gold=false){
        var b=new Button{Content=label,VerticalAlignment=VerticalAlignment.Center,MinWidth=95};
        if(gold)b.Style=(Style)view.Resources["Gold"];
        b.Click+=(s,e)=>action();
        return b;
    }
    static void Add(Panel panel,UIElement child){panel.Children.Add(child);}
    StackPanel Body {get{return UI<StackPanel>("PageContent");}}
    StackPanel Dialog {get{return UI<StackPanel>("Dialog");}}
    bool OverlayVisible {get{return UI<Grid>("Overlay").Visibility==Visibility.Visible||UI<Grid>("PlanOverlay").Visibility==Visibility.Visible;}}
    void Heading(string title,string caption){
        Body.Children.Clear();
        var text=Copy(title,32,"#FFFCF3",true);text.Margin=new Thickness(0,0,0,6);Add(Body,text);
        text=Copy(caption,15,"#B9CCE8");text.Margin=new Thickness(0,0,0,26);Add(Body,text);
    }
    void Section(string title){
        var text=Copy(title,14,"#8FC8E2",true);text.Margin=new Thickness(0,22,0,2);Add(Body,text);
    }
    void Row(string title,string detail,UIElement action=null){
        var line=new Border{BorderThickness=new Thickness(0,1,0,0),BorderBrush=Ink("#354462"),Padding=new Thickness(0,19,0,19)};
        var row=new DockPanel{LastChildFill=true};line.Child=row;
        if(action!=null){DockPanel.SetDock(action,Dock.Right);Add(row,action);}
        var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,16,0)};
        Add(text,Copy(title,17,"#F6F8FF",true));
        var note=Copy(detail,14,"#C3D0E8");note.Margin=new Thickness(0,4,0,0);
        Add(text,note);Add(row,text);Add(Body,line);
    }
    void Details(){
        if(tab==8){DownloadPage();return;}
        if(tab==9){AboutPage();return;}
        if(tab==6){GamePage();return;}
        if(tab==5){RolePage();return;}
        if(tab==4){Accounts();return;}
        if(tab==3){ListServers();return;}
        if(tab==1){
            if(!showGuide){if(localBook)TravelPage();else CommunityPage();return;}
            Heading("使用说明","联机准备与常见操作。");
            bool fromAbout=guideFromAbout;guideFromAbout=false;
            var back=ActionButton(fromAbout?"返回关于":"返回社区",()=>{if(fromAbout)Navigate(9);else Social();});
            back.HorizontalAlignment=HorizontalAlignment.Left;back.Margin=new Thickness(0,0,0,16);Add(Body,back);
            Row("确认游戏版本","按服主通知核对 Minecraft 版本、加载器与整合包。");
            Row("同步整合包","在多人联机选择服务器，核对内容与变更后同步。");
            Row("开始游戏","在开始游戏选择实例。正版验证服务器需登录微软账户；离线账户仅用于允许的服务器。");
            return;
        }
        Heading("设置","管理下载渠道、游戏目录与本机数据。");
        Section("下载");
        Row("下载渠道   ·   "+ChannelName,"用于可校验的游戏资源与依赖库。国内镜像由 BMCLAPI / bangbang93 提供；账户登录不使用镜像。",
            ActionButton("切换渠道",ChannelDialog));
        Section("账户");
        GameEntry();
        Section("游戏");
        if(SelectedServer!=null){
            var changed=System.IO.Path.Combine(GameRoot,"servers",SelectedServer.id,"local-changes");
            if(Directory.Exists(changed))Row("本服修复备份","原件按时间单独存放。恢复前请退出游戏，并另行保存当前文件。",ActionButton("打开备份",()=>{
                try{Engine.OpenRepairFolder(GameRoot,SelectedServer.id);}
                catch{Notice("未能打开备份","请检查本服备份目录与访问权限。");}
            }));
        }
#if TRAIL_PREVIEW
        Row("群星足迹体验版","游戏、设置和手札使用独立的本机目录，不读取正式版的数据。");
#else
        Row("游戏目录",GameRoot,ActionButton("选择目录",ChooseFolder));
#endif
        Section("本机数据");
        Row("游戏数据目录","切换游戏目录不会移动旧存档。启动器设置与登录信息保存在本机账户目录。",
            ActionButton("打开目录",()=>{try{Directory.CreateDirectory(GameRoot);Process.Start(new ProcessStartInfo(GameRoot){UseShellExecute=true});}catch{Notice("未能打开目录","请检查本机文件夹权限。");}}));
        Section("关于");
        Row("关于群星驿站","版本信息、群星社区与群星足迹。",ActionButton("查看",()=>Navigate(9)));
        var loginState=Copy(Configured?"微软登录已配置，启动前核验账户与正版权益。":"微软登录尚未启用，可使用离线账户或外部启动器。",13,"#9DB2D4");
        loginState.Margin=new Thickness(0,16,0,0);Add(Body,loginState);
    }
    void ChooseFolder(){
        DialogStart("选择游戏目录","新位置使用所选文件夹下的 StarpostLocalFiles330 子目录。请选择本机固定磁盘上的可写路径。切换后需要重新下载，旧世界与文件保留。");
        Action<string> update=folder=>{
            var old=prefs.folder;prefs.folder=folder;
            try{SavePreferences();}
            catch{prefs.folder=old;Notice("未保存","请检查本机数据目录的写入权限。");return;}
            Dismiss();ready=false;report="";RefreshUI();ReadStateLater();
        };
        DialogActions(ActionButton("取消",Dismiss),ActionButton("恢复默认",()=>update(null)),ActionButton("选择位置",()=>{
            using(var box=new System.Windows.Forms.FolderBrowserDialog()){
                box.Description="选择游戏安装位置，建议使用简短的英文路径。";
                if(box.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                var folder=System.IO.Path.Combine(box.SelectedPath,"StarpostLocalFiles330");
                if(!FolderOk(folder)){Notice("目录不可用","请选择本机固定磁盘上的文件夹。");return;}
                update(folder);
            }
        },true));
    }
    async void ReadStateLater(){if(!preview)await ReadState();}
    void ChangeMode(bool latest,bool mod){
        bool before=prefs.follow,old=prefs.optimized;
        prefs.follow=latest;prefs.optimized=mod;
        try{SavePreferences();}
        catch{prefs.follow=before;prefs.optimized=old;Notice("未保存","请检查本地文件夹是否可写。");return;}
        report="";ready=false;RefreshUI();ReadStateLater();
    }
    void DialogStart(string title,string text){
        ShowUI("Overlay",true);Dialog.Children.Clear();
        UI<ScrollViewer>("DialogScroll").ScrollToTop();
        UI<Grid>("Header").IsEnabled=false;UI<Grid>("PlayView").IsEnabled=false;UI<Grid>("LibraryView").IsEnabled=false;UI<Border>("ContentView").IsEnabled=false;
        Add(Dialog,Copy(title,23,"#FFFAF0",true));
        var b=Copy(text,15,"#CADAF0");b.Margin=new Thickness(0,12,0,8);Add(Dialog,b);
    }
    void DialogActions(params Button[] actions){
        var panel=new WrapPanel{Margin=new Thickness(0,18,0,0),HorizontalAlignment=HorizontalAlignment.Right};
        foreach(var b in actions){b.Margin=new Thickness(9,0,0,0);Add(panel,b);}Add(Dialog,panel);
        for(FrameworkElement control=Dialog;control!=null&&control!=view;control=VisualTreeHelper.GetParent(control) as FrameworkElement)
            control.InvalidateMeasure();
        view.InvalidateMeasure();
        view.UpdateLayout();
        if(actions.Length>0)actions[actions.Length-1].Focus();
    }
    void Dismiss(){
        ShowUI("PlanOverlay",false);
        foreach(var panel in new[]{"PlanHeader","PlanBody","PlanFooter"})UI<StackPanel>(panel).Children.Clear();
        Dialog.Children.Clear();ShowUI("Overlay",false);
        UI<Grid>("Header").IsEnabled=true;UI<Grid>("PlayView").IsEnabled=true;UI<Grid>("LibraryView").IsEnabled=true;UI<Border>("ContentView").IsEnabled=true;
    }
    void Notice(string title,string text){
        DialogStart(title,text);DialogActions(ActionButton("关闭",Dismiss,true));
    }
    void EditAddress(){EditAddress(false);}
    void EditAddress(bool station){
        DialogStart(station?"本服地址":"启动后连接","请填入服主提供的地址。端口可选，留空时进入游戏主菜单。");
        var box=new TextBox{Text=station?prefs.stationAddress:prefs.address,FontSize=16,MaxLength=260,Padding=new Thickness(12,10,12,10),
            Margin=new Thickness(0,10,0,4),Background=Ink("#0B1529"),Foreground=Brushes.White,CaretBrush=Brushes.White,BorderBrush=Ink("#576C8E")};
        Add(Dialog,box);
        var warning=Copy("示例：play.example.org:25565",13,"#ADBFDB");Add(Dialog,warning);
        DialogActions(ActionButton("取消",Dismiss),ActionButton("保存",()=>{
            string value=box.Text.Trim();
            if(!AddressOk(value)){warning.Text="请输入有效的域名或 IP 地址和端口。";return;}
            string previous=station?prefs.stationAddress:prefs.address;
            if(station){prefs.stationAddress=value;prefs.bundled.address=value;}else prefs.address=value;
            try{SavePreferences();Dismiss();RefreshUI();}
            catch{if(station){prefs.stationAddress=previous;prefs.bundled.address=previous;}else prefs.address=previous;warning.Text="未保存，请检查本机数据目录的写入权限。";}
        },true));
        box.Focus();box.SelectAll();
    }
    void DevicePage(string url,string code,int life){
        DialogStart("微软游戏登录","请仅在下方微软页面输入本次代码，核对应用与游戏账户。代码请勿转发；授权成功后由当前 Windows 账户加密保存。");
        Add(Dialog,Copy("请在 "+DateTime.Now.AddSeconds(life).ToString("HH:mm:ss")+" 前完成，过期后重新发起。取消将停止本次等待。",14,"#FFDF9E"));
        var display=Copy(code,28,"#FFDB8A",true);display.FontFamily=new FontFamily("Consolas");Add(Dialog,display);
        var hint=Copy(url,14,"#B6CAE5");Add(Dialog,hint);
        DialogActions(ActionButton("取消",Cancel), ActionButton("复制代码",()=>{
            try{Clipboard.SetText(code);hint.Text=url+"  ·  已复制，请及时清空剪贴板。";}catch{hint.Text=url+"  ·  请手动输入。";}
        }),ActionButton("打开微软页面",()=>{
            try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch{hint.Text="请在浏览器打开 "+url;}
        },true));
    }
}
}
