using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Starpost {
sealed partial class MainWindow {
    class SettingEntry {public string Title,Detail,ActionLabel;public Action Action,Reset;public bool Gold;}
    string settingsSection="download",settingsQuery="";
    StackPanel settingsHost;
    static readonly string[][] SettingsSections={
        new[]{"download","下载与网络"},new[]{"launch","游戏与启动"},new[]{"behavior","外观与行为"},
        new[]{"update","安装与更新"},new[]{"data","本机数据"},new[]{"about","关于"}};
    void SettingsCenter(){
        Body.Children.Clear();
        var title=Copy("设置",32,"#FFFCF3",true);title.Margin=new Thickness(0,0,0,6);Add(Body,title);
        var cap=Copy("按类别调整下载、启动、外观与本机数据。修改即时保存；涉及系统的选项会明确提示。",15,"#B9CCE8");cap.Margin=new Thickness(0,0,0,16);Add(Body,cap);
        Add(Body,Copy("搜索设置",13,"#A9C0DF"));
        var search=new TextBox{Text=settingsQuery,MaxLength=80,FontSize=14,Padding=new Thickness(8,6,8,6),Margin=new Thickness(0,4,0,14),Background=Ink("#0B1529"),Foreground=Brushes.White,CaretBrush=Brushes.White,BorderBrush=Ink("#415572")};
        Add(Body,search);
        var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(I18n.IsEnglish?220:168)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        var nav=new StackPanel{Margin=new Thickness(0,0,8,0)};Grid.SetColumn(nav,0);Add(grid,nav);
        settingsHost=new StackPanel();Grid.SetColumn(settingsHost,1);Add(grid,settingsHost);
        foreach(var pair in SettingsSections){
            string key=pair[0];bool active=key==settingsSection&&String.IsNullOrEmpty(settingsQuery);
            var b=new Button{Content=pair[1],HorizontalContentAlignment=HorizontalAlignment.Left,Padding=new Thickness(12,9,12,9),Margin=new Thickness(0,0,0,5),FontSize=14,Background=Ink(active?"#2C4A70":"#16263F"),Foreground=Ink(active?"#FFE1A4":"#D3E0F2")};
            b.Click+=(s,e)=>{settingsSection=key;settingsQuery="";SettingsCenter();};Add(nav,b);
        }
        Add(Body,grid);
        var footer=new Border{BorderThickness=new Thickness(0,1,0,0),BorderBrush=Ink("#354462"),Margin=new Thickness(0,18,0,0),Padding=new Thickness(0,12,0,0)};
        var foot=new DockPanel();footer.Child=foot;
        var aboutButton=ActionButton("查看",()=>Navigate(9));DockPanel.SetDock(aboutButton,Dock.Right);Add(foot,aboutButton);
        var aboutText=new StackPanel();Add(aboutText,Copy("关于群星驿站",15,"#F6F8FF",true));Add(aboutText,Copy("版本信息、群星社区与群星足迹。",13,"#C3D0E8"));Add(foot,aboutText);Add(Body,footer);
        search.TextChanged+=(s,e)=>{settingsQuery=search.Text.Trim();RenderSettingsHost();};
        RenderSettingsHost();
        I18n.Apply(view);
    }
    void SRow(Panel host,SettingEntry item){
        var line=new Border{BorderThickness=new Thickness(0,1,0,0),BorderBrush=Ink("#354462"),Padding=new Thickness(0,13,0,13)};
        var row=new DockPanel{LastChildFill=true};line.Child=row;
        if(item.Action!=null){var b=ActionButton(item.ActionLabel??"更改",item.Action,item.Gold);DockPanel.SetDock(b,Dock.Right);Add(row,b);}
        if(item.Reset!=null){var reset=ActionButton("默认",item.Reset);reset.Margin=new Thickness(0,0,6,0);reset.MinWidth=58;DockPanel.SetDock(reset,Dock.Right);Add(row,reset);}
        var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
        Add(text,Copy(item.Title,15,"#F6F8FF",true));
        if(!String.IsNullOrEmpty(item.Detail)){var note=Copy(item.Detail,13,"#C3D0E8");note.Margin=new Thickness(0,3,0,0);Add(text,note);}
        Add(row,text);Add(host,line);
    }
    void RenderSettingsHost(){
        if(settingsHost==null)return;settingsHost.Children.Clear();
        if(!String.IsNullOrEmpty(settingsQuery)){
            int hits=0;
            foreach(var pair in SettingsSections){
                var matched=new System.Collections.Generic.List<SettingEntry>();
                foreach(var item in SettingEntries(pair[0]))if((item.Title+" "+item.Detail).IndexOf(settingsQuery,StringComparison.CurrentCultureIgnoreCase)>=0)matched.Add(item);
                if(matched.Count==0)continue;
                var head=Copy(pair[1],13,"#8FC8E2",true);head.Margin=new Thickness(0,hits==0?0:16,0,3);Add(settingsHost,head);
                foreach(var item in matched){SRow(settingsHost,item);hits++;}
            }
            if(hits==0)Add(settingsHost,Copy("没有找到相关设置。",14,"#C3D0E8"));
            I18n.Apply(view);return;
        }
        foreach(var item in SettingEntries(settingsSection))SRow(settingsHost,item);
        I18n.Apply(view);
    }
    void ApplyPreferenceChange(Action change){
        try{change();ApplyPreferences();RefreshUI();}
        catch{Notice("未保存","请检查启动器数据目录的写入权限，或稍后重试。");}
    }
    System.Collections.Generic.List<SettingEntry> SettingEntries(string section){
        var e=new System.Collections.Generic.List<SettingEntry>();
        int dThreads=prefs.downloadThreads==0?6:prefs.downloadThreads, dRetries=prefs.downloadRetries, dTimeout=prefs.downloadTimeoutSec==0?45:prefs.downloadTimeoutSec;
        if(section=="download"){
            string mirror=String.IsNullOrEmpty(prefs.mirrorBase)?"未设置":prefs.mirrorBase;
            e.Add(new SettingEntry{Title="下载渠道",Detail="当前："+Engine.ChannelLabel(prefs.channel??"auto")+"。用于可校验的游戏资源与依赖库；账户登录不经过镜像。",ActionLabel="更改",Action=DownloadDialog,Reset=()=>ApplyPreferenceChange(()=>{prefs.channel="auto";prefs.mirrorBase="";}),Gold=true});
            e.Add(new SettingEntry{Title="自定义镜像",Detail=mirror,ActionLabel="配置",Action=DownloadDialog,Reset=()=>ApplyPreferenceChange(()=>{prefs.mirrorBase="";})});
            e.Add(new SettingEntry{Title="网络代理",Detail=prefs.proxyMode=="custom"?"自定义代理  ·  "+prefs.proxyHost+":"+prefs.proxyPort:prefs.proxyMode=="none"?"不使用代理":"跟随系统代理",ActionLabel="配置",Action=DownloadDialog,Reset=()=>ApplyPreferenceChange(()=>{prefs.proxyMode="system";prefs.proxyHost="";prefs.proxyPort=8080;prefs.proxyUser="";prefs.proxySecret="";})});
            e.Add(new SettingEntry{Title="并发、重试与超时",Detail=dThreads+" 个并发线程  ·  重试 "+dRetries+" 次  ·  超时 "+dTimeout+" 秒",ActionLabel="调整",Action=DownloadDialog,Reset=()=>ApplyPreferenceChange(()=>{prefs.downloadThreads=6;prefs.downloadRetries=2;prefs.downloadTimeoutSec=45;})});
            e.Add(new SettingEntry{Title="下载源连通性测试",Detail="向所选来源请求小型官方元数据，不登录账户。",ActionLabel="测试",Action=ProbeDownloadSource});
        }else if(section=="launch"){
            e.Add(new SettingEntry{Title="默认游戏内存",Detail=(prefs.defaultHeapMiB==0?3072:prefs.defaultHeapMiB)+" MiB。新建版本未单独设置时使用。",ActionLabel="调整",Action=DefaultLaunchDialog,Reset=()=>ApplyPreferenceChange(()=>{prefs.defaultHeapMiB=3072;}),Gold=true});
            e.Add(new SettingEntry{Title="默认 JVM 参数",Detail=String.IsNullOrEmpty(prefs.defaultJvmArgs)?"未设置":prefs.defaultJvmArgs,ActionLabel="编辑",Action=DefaultLaunchDialog,Reset=()=>ApplyPreferenceChange(()=>{prefs.defaultJvmArgs="";})});
            e.Add(new SettingEntry{Title="默认游戏参数",Detail=String.IsNullOrEmpty(prefs.defaultGameArgs)?"未设置":prefs.defaultGameArgs,ActionLabel="编辑",Action=DefaultLaunchDialog,Reset=()=>ApplyPreferenceChange(()=>{prefs.defaultGameArgs="";})});
#if !TRAIL_PREVIEW
            e.Add(new SettingEntry{Title="游戏目录",Detail=GameRoot+"。切换目录不会移动旧存档。",ActionLabel="选择",Action=ChooseFolder});
#endif
            e.Add(new SettingEntry{Title="版本单独配置",Detail="在开始游戏选择版本后打开「管理」→「运行」，可设置 Java、内存、JVM 参数、游戏参数、窗口尺寸与全屏。",ActionLabel="前往",Action=()=>Navigate(7)});
            if(SelectedServer!=null){
                string changed=Path.Combine(GameRoot,"servers",SelectedServer.id,"local-changes");
                if(Directory.Exists(changed))e.Add(new SettingEntry{Title="本服修复备份",Detail="原件按时间单独存放。恢复前请退出游戏，并另行保存当前文件。",ActionLabel="打开备份",Action=()=>{try{Engine.OpenRepairFolder(GameRoot,SelectedServer.id);}catch{Notice("未能打开备份","请检查本服备份目录与访问权限。");}}});
            }
        }else if(section=="behavior"){
            e.Add(new SettingEntry{Title="界面语言",Detail=prefs.language=="en"?"English":"简体中文",ActionLabel=prefs.language=="en"?"Switch to Chinese":"Switch to English",Action=ToggleLanguage,Reset=()=>ApplyPreferenceChange(()=>{prefs.language="zh";})});
            e.Add(new SettingEntry{Title="外观",Detail="主题："+(prefs.theme=="light"?"浅色":"深色")+"  ·  强调色："+Appearance.NormalizeAccent(prefs.accent)+"  ·  界面缩放 "+(prefs.uiScale<80||prefs.uiScale>140?100:prefs.uiScale)+"%",ActionLabel="调整",Action=AppearanceDialog,Reset=()=>ApplyPreferenceChange(()=>{prefs.theme="dark";prefs.accent="gold";prefs.uiScale=100;}),Gold=true});
            bool startupOn=StartupManager.IsEnabled();
            e.Add(new SettingEntry{Title="开机自启动",Detail=StartupManager.DetailText(I18n.IsEnglish),ActionLabel=startupOn?"停用":"启用",Action=ToggleStartup});
            e.Add(new SettingEntry{Title="最小化到托盘",Detail=prefs.trayOnMinimize?"最小化时收起到通知区域，可从托盘图标恢复。":"关闭后最小化保留在任务栏。",ActionLabel=prefs.trayOnMinimize?"停用":"启用",Action=ToggleTray,Reset=()=>ApplyPreferenceChange(()=>{prefs.trayOnMinimize=false;})});
            if(!RuntimeMode.IsUnpackaged) e.Add(new SettingEntry{Title="更新由 Windows 管理",Detail=RuntimeMode.ManagedUpdatesNotice(I18n.IsEnglish)});
            else e.Add(new SettingEntry{Title="启动时自动检查并下载更新",Detail=prefs.checkUpdates?"启动时读取签名清单；发现新版本后在后台下载并校验，安装前由你确认。":"自动更新已关闭；仍可手动检查更新。",ActionLabel=prefs.checkUpdates?"停用":"启用",Action=ToggleCheckUpdates,Reset=()=>ApplyPreferenceChange(()=>{prefs.checkUpdates=true;})});
        }else if(section=="update"){
        e.Add(new SettingEntry{Title="当前版本",Detail="群星驿站 3.7.0  ·  安装器版本 3.7.0",ActionLabel="关于",Action=()=>Navigate(9)});
            if(!RuntimeMode.IsUnpackaged) e.Add(new SettingEntry{Title="更新由 Windows 管理",Detail=RuntimeMode.ManagedUpdatesNotice(I18n.IsEnglish)});
            else e.Add(new SettingEntry{Title="手动检查更新",Detail="读取签名更新清单；下载并通过签名校验后，由你选择是否打开安装向导。",ActionLabel="检查",Action=CheckForUpdates});
        }else if(section=="account"){
            e.Add(new SettingEntry{Title="游戏账户",Detail=(Configured?I18n.T("微软登录已配置。"):I18n.T("微软登录尚未启用。"))+I18n.T("可管理离线角色与正版启动器接力。"),ActionLabel="管理",Action=()=>Navigate(6),Gold=true});
        }else if(section=="data"){
            e.Add(new SettingEntry{Title="游戏数据目录",Detail=GameRoot,ActionLabel="打开",Action=()=>OpenFolder(GameRoot)});
            e.Add(new SettingEntry{Title="启动器数据目录",Detail=Home+"。保存设置与加密后的登录信息。",ActionLabel="打开",Action=()=>OpenFolder(Home)});
            e.Add(new SettingEntry{Title="版本数据",Detail="每个版本独立保存模组、资源包与存档。归档或移出列表不会删除原文件。"});
        e.Add(new SettingEntry{Title="清理临时文件与更新缓存",Detail="清理未完成的下载片段与过期更新缓存，不删除游戏资源、模组、存档或配置。",ActionLabel="清理",Action=CacheCleanupDialog});
            e.Add(new SettingEntry{Title="迁移游戏数据",Detail="复制并逐文件校验后切换到新位置；启动器设置与登录信息留在原位。",ActionLabel="迁移",Action=MigrateDataDialog});
            if(!RuntimeMode.IsUnpackaged) e.Add(new SettingEntry{Title="打包版数据位置",Detail=PackagedDataNote(I18n.IsEnglish)});
        }else{
            e.Add(new SettingEntry{Title="关于群星驿站",Detail="版本信息、群星社区与群星足迹。",ActionLabel="查看",Action=()=>Navigate(9),Gold=true});
            e.Add(new SettingEntry{Title="使用说明",Detail="联机准备与常见操作。",ActionLabel="打开",Action=()=>{guideFromAbout=true;showGuide=true;Navigate(1);}});
        }
        return e;
    }
    void OpenFolder(string path){
        try{Directory.CreateDirectory(path);Process.Start(new ProcessStartInfo(path){UseShellExecute=true});}
        catch{Notice("未能打开目录","请检查本机文件夹权限。");}
    }
    void ToggleStartup(){
        if(preview){Notice("预览模式","预览不会修改系统启动项。");return;}
        try{StartupManager.SetEnabled(!StartupManager.IsEnabled());RefreshUI();}
        catch(Exception ex){string fallback=RuntimeMode.IsUnpackaged?"请检查当前账户的启动项注册表权限。":"请在 Windows 设置 → 应用 → 启动 中管理 Starpost 的启动任务。";Notice("未能修改启动项",ex.Message.Length<200?ex.Message:fallback);}
    }
    void ToggleTray(){prefs.trayOnMinimize=!prefs.trayOnMinimize;try{ApplyPreferences();RefreshUI();}catch{prefs.trayOnMinimize=!prefs.trayOnMinimize;Notice("未保存","请检查启动器数据目录的写入权限。");}}
    void ToggleCheckUpdates(){
        if(!RuntimeMode.IsUnpackaged){Notice("更新由 Windows 管理",RuntimeMode.ManagedUpdatesNotice(I18n.IsEnglish));return;}
        prefs.checkUpdates=!prefs.checkUpdates;try{ApplyPreferences();if(!prefs.checkUpdates)CancelUpdateDownload();SetUpdateAutoStage(prefs.checkUpdates?"idle":"cancelled","","");RefreshUI();}catch{prefs.checkUpdates=!prefs.checkUpdates;Notice("未保存","请检查启动器数据目录的写入权限。");}
    }
    // 打包版数据位置说明：配置根与旧 MSI 默认游戏目录不同；启动时绝不静默迁移旧 MSI 数据。
    string PackagedDataNote(bool english){
        string legacy=InstallerDefaults.LegacyMsiDefaultGameFolder();
        return english
            ? "Packaged (MSIX) build: settings and sign-in state stay in "+Home+". A fresh install defaults game data to the same folder, not the old MSI default "+legacy+" or its registry DataDir; old MSI data is never migrated automatically. Back up first, then move data manually or choose the folder."
            : "打包版（MSIX）：配置与登录信息保留在 "+Home+"。全新安装的游戏数据默认也在该目录，不使用旧 MSI 默认目录 "+legacy+" 或旧 MSI 注册表路径，也不会自动迁移旧 MSI 数据。需要迁移时请先备份，再手动复制或选择游戏数据目录。";
    }
    void ToggleLanguage(){
        prefs.language=prefs.language=="en"?"zh":"en";
        ApplyPreferences();RefreshUI();
    }
    static string ProtectPreference(string text){return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(text),null,DataProtectionScope.CurrentUser));}
    void DownloadDialog(){
        DialogStart("下载与网络","选择下载来源、并发与代理。所有文件仍需通过摘要校验；账户登录与皮肤服务不经过下载镜像。");
        string chosen=String.IsNullOrEmpty(prefs.channel)?"auto":prefs.channel;string pmode=String.IsNullOrEmpty(prefs.proxyMode)?"system":prefs.proxyMode;var channelButtons=new System.Collections.Generic.List<Button>();var proxyButtons=new System.Collections.Generic.List<Button>();
        Action refresh=null;
        var crow=new WrapPanel{Margin=new Thickness(0,6,0,4)};Add(Dialog,Copy("下载渠道",14,"#D3E2F8"));Add(Dialog,crow);
        foreach(var pair in new[]{new[]{"auto","自动"},new[]{"official","官方源"},new[]{"bmclapi","国内镜像"},new[]{"custom","自定义镜像"}}){
            string value=pair[0];var b=Chip(crow,pair[1],()=>{chosen=value;refresh();});channelButtons.Add(b);
        }
        var mirror=Field("自定义镜像地址  ·  HTTPS，例如 https://mirror.example.net/starpost/",prefs.mirrorBase,240);
        var threads=Field("并发线程  ·  1 至 16",(prefs.downloadThreads==0?6:prefs.downloadThreads).ToString(),2);
        var retries=Field("失败重试  ·  0 至 5",prefs.downloadRetries.ToString(),1);
        var timeout=Field("连接超时（秒）  ·  10 至 180",(prefs.downloadTimeoutSec==0?45:prefs.downloadTimeoutSec).ToString(),3);
        Add(Dialog,Copy("网络代理",14,"#D3E2F8"));var prow=new WrapPanel{Margin=new Thickness(0,6,0,4)};Add(Dialog,prow);
        foreach(var pair in new[]{new[]{"system","跟随系统"},new[]{"none","不使用"},new[]{"custom","自定义代理"}}){
            string value=pair[0];var b=Chip(prow,pair[1],()=>{pmode=value;refresh();});proxyButtons.Add(b);
        }
        var host=Field("代理主机  ·  自定义代理使用 HTTP 连接",prefs.proxyHost,200);
        var port=Field("代理端口",prefs.proxyPort.ToString(),5);
        var user=Field("代理账户  ·  可留空",prefs.proxyUser,120);
        var pass=Field("代理密码  ·  留空保留已保存的值","",120);
        var clear=new CheckBox{Content="清除已保存的代理密码",Foreground=Brushes.White,FontSize=13,Margin=new Thickness(0,4,0,4)};Add(Dialog,clear);
        var warning=TextLine(Dialog,String.IsNullOrEmpty(prefs.proxySecret)?"代理密码用当前 Windows 账户加密保存。":"已保存代理密码。留空不会改动。",13,"#B8CBDF",2);
        refresh=()=>{
            for(int i=0;i<channelButtons.Count;i++)channelButtons[i].Background=Ink(i==(String.IsNullOrEmpty(chosen)||chosen=="auto"?0:chosen=="official"?1:chosen=="bmclapi"?2:3)?"#236761":"#304360");
            for(int i=0;i<proxyButtons.Count;i++)proxyButtons[i].Background=Ink(i==(pmode=="system"?0:pmode=="none"?1:2)?"#236761":"#304360");
            bool custom=pmode=="custom";host.IsEnabled=custom;port.IsEnabled=custom;user.IsEnabled=custom;pass.IsEnabled=custom;clear.IsEnabled=custom;mirror.IsEnabled=true;
        };refresh();
        DialogActions(ActionButton("取消",Dismiss),ActionButton("保存",()=>{
            try{
                string mb=mirror.Text.Trim();if(mb.Length>0)mb=Engine.NormalizeMirror(mb);if(chosen=="custom"&&mb.Length==0)throw new InvalidDataException("自定义镜像需要填写 HTTPS 地址。");
                int th,rt,to,pt;if(!int.TryParse(threads.Text.Trim(),out th)||th<1||th>16)throw new InvalidDataException("并发线程需为 1 到 16。");
                if(!int.TryParse(retries.Text.Trim(),out rt)||rt<0||rt>5)throw new InvalidDataException("重试次数需为 0 到 5。");
                if(!int.TryParse(timeout.Text.Trim(),out to)||to<10||to>180)throw new InvalidDataException("超时需为 10 到 180 秒。");
                string ph=host.Text.Trim();if(pmode=="custom"&&(Uri.CheckHostName(ph)==UriHostNameType.Unknown||ph.Contains("://")||ph.Contains("/")||ph.Contains(" ")))throw new InvalidDataException("代理主机填写域名或 IP，不要带协议和路径。");
                if(!int.TryParse(port.Text.Trim(),out pt)||pt<1||pt>65535)throw new InvalidDataException("代理端口需为 1 到 65535。");
                string secret=prefs.proxySecret??"";if(clear.IsChecked==true)secret="";else if(pass.Text.Length>0)secret=ProtectPreference(pass.Text);
                string oc=prefs.channel,om=prefs.mirrorBase,op=prefs.proxyMode,oh=prefs.proxyHost,ou=prefs.proxyUser,os=prefs.proxySecret;int ot=prefs.downloadThreads,or=prefs.downloadRetries,oto=prefs.downloadTimeoutSec,opt=prefs.proxyPort;
                prefs.channel=chosen;prefs.mirrorBase=mb;prefs.proxyMode=pmode;prefs.proxyHost=ph;prefs.proxyPort=pt;prefs.proxyUser=user.Text.Trim();prefs.proxySecret=secret;prefs.downloadThreads=th;prefs.downloadRetries=rt;prefs.downloadTimeoutSec=to;
                try{ApplyPreferences();Dismiss();RefreshUI();}
                catch{prefs.channel=oc;prefs.mirrorBase=om;prefs.proxyMode=op;prefs.proxyHost=oh;prefs.proxyUser=ou;prefs.proxySecret=os;prefs.downloadThreads=ot;prefs.downloadRetries=or;prefs.downloadTimeoutSec=oto;prefs.proxyPort=opt;ApplyPreferences();throw;}
            }catch(Exception ex){warning.Text=FriendlyConfigError(ex);}
        },true));
    }
    void DefaultLaunchDialog(){
        DialogStart("默认启动参数","用于未单独设置参数的版本。单版本参数优先；内存、类路径与账户参数由启动器管理。");
        var heap=Field("默认最大内存（MiB）  ·  1024 至 32768",(prefs.defaultHeapMiB==0?3072:prefs.defaultHeapMiB).ToString(),5);
        TextLine(Dialog,"JVM 参数模板",14,"#D0E3F9",6);
        var templates=new WrapPanel{Margin=new Thickness(0,4,0,0)};Add(Dialog,templates);
        var warning=TextLine(Dialog,"",13,"#FFCB91",3);
        TextBox jvm=null;
        foreach(var preset in Engine.LaunchPresets){var current=preset;Chip(templates,I18n.T(current.Title),()=>{if(jvm!=null)jvm.Text=current.Jvm;warning.Text=I18n.T(current.Detail)+" "+I18n.T("保存后生效。");});}
        jvm=Field("默认 JVM 参数  ·  每项以空格分隔",prefs.defaultJvmArgs,2000);jvm.AcceptsReturn=true;jvm.TextWrapping=TextWrapping.Wrap;jvm.Height=70;
        var game=Field("默认游戏参数  ·  每项以空格分隔",prefs.defaultGameArgs,2000);game.AcceptsReturn=true;game.TextWrapping=TextWrapping.Wrap;game.Height=70;
        DialogActions(ActionButton("取消",Dismiss),ActionButton("保存",()=>{
            try{int n;if(!int.TryParse(heap.Text.Trim(),out n)||n<1024||n>32768)throw new InvalidDataException("内存需为 1024 到 32768 MiB。");Engine.ValidateLaunchOptions(jvm.Text,game.Text,0,0);
                string oj=prefs.defaultJvmArgs,og=prefs.defaultGameArgs;int oh=prefs.defaultHeapMiB;prefs.defaultJvmArgs=jvm.Text.Trim();prefs.defaultGameArgs=game.Text.Trim();prefs.defaultHeapMiB=n;
                try{ApplyPreferences();Dismiss();RefreshUI();}catch{prefs.defaultJvmArgs=oj;prefs.defaultGameArgs=og;prefs.defaultHeapMiB=oh;ApplyPreferences();throw;}
            }catch(Exception ex){warning.Text=FriendlyConfigError(ex);}
        },true));
    }
    async void ProbeDownloadSource(){
        if(preview){Notice("下载源测试","预览模式不发起网络请求。");return;}
        string url=prefs.channel=="bmclapi"?"https://bmclapi2.bangbang93.com/mc/game/version_manifest_v2.json":prefs.channel=="custom"?(Engine.CustomMirror??"")+"mc/game/version_manifest_v2.json":"https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
        var started=Stopwatch.StartNew();string message;
        try{message=await Task.Run(()=>{var req=(HttpWebRequest)WebRequest.Create(url);req.Method="GET";req.UserAgent="Starpost-Station/1";req.Timeout=12000;req.ReadWriteTimeout=12000;req.AllowAutoRedirect=true;using(var resp=(HttpWebResponse)req.GetResponse()){if((int)resp.StatusCode!=200)return "返回状态 "+(int)resp.StatusCode;using(var s=resp.GetResponseStream()){var buf=new byte[128];int n=s.Read(buf,0,buf.Length);return n>0?"连接正常。":"响应为空。";}}});}
        catch(Exception ex){message="连接失败："+(ex.Message.Length<160?ex.Message:"请检查网络、代理与镜像地址。");}
        started.Stop();Notice("下载源测试",Engine.ChannelLabel(prefs.channel)+"  ·  "+message+"  用时 "+started.ElapsedMilliseconds+" ms");
    }
}
}