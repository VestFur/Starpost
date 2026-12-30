using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Starpost {
sealed partial class MainWindow {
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
        if(tab==3){ListServers();return;}
        if(tab==1){
            if(!showGuide){TravelPage();return;}
            Heading("驿站社区","联机指南   /   群星驿站 "+(distribution.version??"2.2.0"));
            var back=ActionButton("返回群星足迹",()=>{showGuide=false;Navigate(1);});
            back.HorizontalAlignment=HorizontalAlignment.Left;back.Margin=new Thickness(0,0,0,16);Add(Body,back);
            Row("一起进入世界","向服主获取地址和客户端清单，添加服务器后查看整合包，按需选择，再核对更新。未开放登录时只能同步文件。",
                ActionButton("我的服务器",()=>Navigate(3)));
            Row("选择和朋友相同的版本","默认游戏支持原版和流畅优化。服主指定的游戏版本和双端模组需要严格匹配。自适配按内存给建议，不代表联机兼容性已验证。",
                ActionButton("版本设置",()=>Navigate(2)));
            Row("第一次开服","服主需另备服务端包，按随附说明运行 Prepare，阅读并同意游戏许可后运行 Start。玩家端无需开服。");
            Row("让朋友加入","先把正版游戏名加入服务器白名单。默认服务端只允许本机连接，开放前请确认访问范围并备份世界。");
            Row("结束这一局","服主在服务端控制台输入 stop，等世界保存和程序退出以后，再备份服务器目录。");
            return;
        }
        Heading("设置","下载渠道适用于所有游戏。每个服务器的版本和模组请在服务器页编辑。");
        Row("下载渠道   ·   "+ChannelName,"仅适用于可校验的游戏资源和依赖库。国内镜像由 BMCLAPI / bangbang93 提供，账号登录不走镜像。",
            ActionButton("切换渠道",ChannelDialog));
        if(SelectedServer!=null){
            Row("当前服务器   ·   "+SelectedServer.name,SelectedServer.address,ActionButton("管理服务器",()=>Navigate(3)));
        }else{
        Row("游戏版本",prefs.follow?"下载、检查更新和启动前自动安装官方最新正式版。群服版本可能不同。":"固定在 "+Pin+"，与驿站发行版保持一致。",
            ActionButton(prefs.follow?"固定群服版 "+Pin:"跟随最新正式版",()=>ChangeMode(!prefs.follow,prefs.optimized)));
        Row("流畅优化","目前适配 "+Pin+"，会自动检查模组更新。游戏版本不匹配时使用原版，不降级。",
            ActionButton(prefs.optimized?"关闭优化":"启用优化",()=>ChangeMode(prefs.follow,!prefs.optimized)));
        Row("启动后连接",prefs.address==""?"先进入游戏主菜单。":prefs.address,ActionButton("编辑地址",EditAddress));
        Row("游戏文件",ready?"已安装。遇到缺失文件时可以重新核对，修复不删除存档。":"可以先下载游戏，登录后再开始玩。",
            ActionButton(ready?"检查并修复":"下载游戏",()=>RunTask("准备下载",InstallOnly)));
        }
        Row("微软账号",!Configured?"登录应用尚待发行方配置。玩家无需申请应用 ID。":saved==""?"使用拥有 Minecraft Java 版的账号登录。":"已保存 "+saved+" 的登录信息。",
            ActionButton(!Configured?"登录说明":saved==""?"登录":"退出登录",()=>{if(saved=="")Login();else ConfirmSignOut();}));
#if TRAIL_PREVIEW
        Row("群星足迹体验版","游戏、设置和手札使用独立的本机目录，不读取正式版的数据。");
#else
        Row("游戏目录",GameRoot,ActionButton("选择目录",ChooseFolder));
#endif
        Row("本机数据","切换游戏目录不会移动旧存档。设置和登录信息始终保留在本机用户目录。",
            ActionButton("打开游戏目录",()=>{try{Directory.CreateDirectory(GameRoot);Process.Start(new ProcessStartInfo(GameRoot){UseShellExecute=true});}catch{Notice("无法打开目录","请检查本地文件夹权限。");}}));
        Add(Body,Copy(Configured?"登录应用 ID 已由发行方配置。":"发行者可在 release.json 的 clientId 中配置已获批的登录应用。",13,"#9DB2D4"));
    }
    void ChooseFolder(){
        DialogStart("选择游戏目录","新位置将在你选择的文件夹下使用 StarpostFiles 子目录。请选本机可写的英文路径。切换后需要重新下载，旧世界和文件会保留。");
        Action<string> update=folder=>{
            var old=prefs.folder;prefs.folder=folder;
            try{SavePreferences();}
            catch{prefs.folder=old;Notice("未保存","请核对本机用户目录写入权限。");return;}
            Dismiss();ready=false;report="";RefreshUI();ReadStateLater();
        };
        DialogActions(ActionButton("取消",Dismiss),ActionButton("恢复默认",()=>update(null)),ActionButton("选择位置",()=>{
            using(var box=new System.Windows.Forms.FolderBrowserDialog()){
                box.Description="选择游戏安装位置，优先使用英文路径。";
                if(box.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                var folder=System.IO.Path.Combine(box.SelectedPath,"StarpostFiles");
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
        UI<Grid>("Header").IsEnabled=false;UI<Grid>("PlayView").IsEnabled=false;UI<Border>("ContentView").IsEnabled=false;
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
        UI<Grid>("Header").IsEnabled=true;UI<Grid>("PlayView").IsEnabled=true;UI<Border>("ContentView").IsEnabled=true;
    }
    void Notice(string title,string text){
        DialogStart(title,text);DialogActions(ActionButton("知道了",Dismiss,true));
    }
    void EditAddress(){
        DialogStart("启动后连接","填入服主提供的地址。端口可选，留空时进入游戏主菜单。");
        var box=new TextBox{Text=prefs.address,FontSize=16,MaxLength=260,Padding=new Thickness(12,10,12,10),
            Margin=new Thickness(0,10,0,4),Background=Ink("#0B1529"),Foreground=Brushes.White,CaretBrush=Brushes.White,BorderBrush=Ink("#576C8E")};
        Add(Dialog,box);
        var warning=Copy("例如 play.example.org:25565",13,"#ADBFDB");Add(Dialog,warning);
        DialogActions(ActionButton("取消",Dismiss),ActionButton("保存",()=>{
            string value=box.Text.Trim();
            if(!AddressOk(value)){warning.Text="请输入有效的域名或 IP 地址和端口。";return;}
            string previous=prefs.address;prefs.address=value;
            try{SavePreferences();Dismiss();RefreshUI();}
            catch{prefs.address=previous;warning.Text="未保存，请检查本机文件夹权限。";}
        },true));
        box.Focus();box.SelectAll();
    }
    void DevicePage(string url,string code){
        DialogStart("在微软页面登录","复制下面的一次性代码，打开微软登录页面并输入。请勿把代码发给其他人。完成后回到这里。");
        var display=Copy(code,28,"#FFDB8A",true);display.FontFamily=new FontFamily("Consolas");Add(Dialog,display);
        var hint=Copy(url,14,"#B6CAE5");Add(Dialog,hint);
        DialogActions(ActionButton("取消",Cancel), ActionButton("复制代码",()=>{
            try{Clipboard.SetText(code);hint.Text="代码已复制。";}catch{hint.Text="剪贴板不可用，请手动输入代码。";}
        }),ActionButton("打开微软页面",()=>{
            try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}catch{hint.Text="请在浏览器打开 "+url;}
        },true));
    }
    void ConfirmSignOut(){
        DialogStart("退出登录？","清除本机的登录缓存。游戏文件和世界会保留。");
        DialogActions(ActionButton("取消",Dismiss),ActionButton("退出登录",()=>{
            Dismiss(); RunTask("正在退出",async ct=>{
                await System.Threading.Tasks.Task.Run(()=>Auth.SignOut(Home));
                saved="";report="已退出登录";
            });
        },true));
    }
}
}
