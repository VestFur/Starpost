using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    sealed class ModInfoPro {
        internal string File,BaseName,Id,Name,Version,Brief;
        internal string[] Requires=new string[0];
        internal bool Disabled,Locked,Fabric;
    }
    string manageProTab="overview",manageProProfile="",manageProModQuery="",manageProNotice="";
    readonly HashSet<string> manageProSelected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    static readonly string[] ModBuiltins={"fabricloader","minecraft","java","quilt_loader","quilted_fabric_api"};
    void RenderManagementProLegacy(GameProfile p,Panel panel){
        if(manageProProfile!=p.id){manageProProfile=p.id;manageProTab="overview";manageProModQuery="";manageProNotice="";manageProSelected.Clear();}
        var top=new DockPanel();Add(panel,top);
        var back=HomeButton(I18n.T("返回版本"),()=>{manageId=null;manageProNotice="";RefreshShelf();});Right(top,back);
        Add(top,HomeText(I18n.T("版本管理")+"  ·  "+p.name,23,Palette.Text(),true,false));
        var summary=new WrapPanel(){Margin=new Thickness(0,6,0,10)};
        Add(panel,summary);Add(summary,HomeText("Minecraft "+p.mc,12,Palette.Muted(),true));
        Add(summary,HomeText("   ·   "+p.Label+"   ·   ",12,Palette.Muted()));
        string javaModeNow=p.ResolvedJavaMode;string java=javaModeNow=="custom"?I18n.T("Java 已指定"):javaModeNow=="auto"?I18n.T("Java 自动选择"):I18n.T("Java 跟随全局");Add(summary,HomeText(java,12,Palette.Muted()));
        Add(summary,HomeText("   ·   "+MemorySummary(p),12,Palette.Muted()));
        var tabs=new WrapPanel(){Margin=new Thickness(0,2,0,12)};Add(panel,tabs);
        foreach(var pair in new[]{new[]{"overview","概览"},new[]{"launch","启动设置"},new[]{"mods","模组"},new[]{"export","导出"},new[]{"data","版本数据"}}){
            string key=pair[0];var b=HomeButton(pair[1],()=>{manageProTab=key;manageProNotice="";RefreshShelf();},manageProTab==key);Add(tabs,b);
        }
        if(manageProTab=="overview")ManagementOverviewPro(p,panel);
        else if(manageProTab=="launch")ManagementLaunchPro(p,panel);
        else if(manageProTab=="mods")ManagementModsPro(p,panel);
        else if(manageProTab=="export")ManagementExportPro(p,panel);
        else ManagementDataPro(p,panel);
    }
    string MemorySummary(GameProfile p){
        if(p.memoryAuto)return I18n.T("内存自动分配")+" ≈ "+Engine.AutoHeapMb()+" MiB";
        if(p.heapMiB>0)return I18n.T("自定义内存")+" "+p.heapMiB+" MiB";
        return I18n.T("内存跟随全局")+" "+(prefs.defaultHeapMiB>0?prefs.defaultHeapMiB:3072)+" MiB";
    }
    void ManagementOverviewPro(GameProfile p,Panel host){
        var info=new StackPanel();
        var head=new DockPanel();
        var tile=ProfileTile(p,64);Add(head,tile);
        var title=new StackPanel();Add(title,HomeText((p.favorite?"★ ":"")+p.name,21,Palette.Text(),true,false));
        Add(title,HomeText("Minecraft "+p.Label,13,Palette.Muted()));
        if(!String.IsNullOrWhiteSpace(p.memo))Add(title,(HomeText(p.memo,13,Palette.Muted())));
        Add(head,title);Add(info,head);
        var stats=new WrapPanel(){Margin=new Thickness(0,10,0,0)};
        string folder="";try{folder=Library.Folder(GameRoot,p.id);}catch{}
        Add(stats,HomeText(I18n.T("分类")+"："+(String.IsNullOrWhiteSpace(p.category)?I18n.T("未分类"):p.category),12,Palette.Muted()));
        Add(stats,HomeText("   ·   "+I18n.T("收藏")+"："+(p.favorite?I18n.T("是"):I18n.T("否")),12,Palette.Muted()));
        Add(info,stats);
        var actions=new WrapPanel(){Margin=new Thickness(0,10,0,0)};Add(info,actions);
        Add(actions,HomeButton("编辑名称、描述、图标与分类",()=>EditIdentity(p),true));
        Add(actions,HomeButton("打开版本目录",()=>OpenInstanceFolder(p,"")));
        Add(info,HomeText(I18n.T("版本目录")+"  ·  "+folder,12,Palette.Subtle()));
        Add(host,HomeCard(info,new Thickness(18,16,18,12)));
        var grid=new UniformGrid{Columns=2,Margin=new Thickness(0,0,0,12)};
        grid.Children.Add(MiniActionCard("存档","浏览、备份、导出与恢复此版本的单人世界",()=>OpenInstanceFolder(p,"saves")));
        grid.Children.Add(MiniActionCard("模组","搜索、批量启停、移除与添加模组",()=>SetManageProTab("mods")));
        grid.Children.Add(MiniActionCard("截图","打开此版本的 screenshots 文件夹",()=>OpenInstanceFolder(p,"screenshots")));
        grid.Children.Add(MiniActionCard("启动设置","Java、内存、窗口与游戏参数",()=>SetManageProTab("launch")));
        Add(host,grid);
    }
    Border MiniActionCard(string title,string note,Action run){
        var body=new StackPanel();Add(body,HomeText(I18n.T(title),15,Palette.Text(),true));
        var desc=HomeText(I18n.T(note),12,Palette.Muted());desc.Margin=new Thickness(0,4,0,10);Add(body,desc);
        Add(body,HomeButton(I18n.T("查看"),run));
        return HomeCard(body,new Thickness(16,13,16,8));
    }
    void SetManageProTab(string tab){manageProTab=tab;manageProNotice="";RefreshShelf();}
    void OpenInstanceFolder(GameProfile p,string child){
        try{
            string game=Library.Game(GameRoot,p);string path=String.IsNullOrEmpty(child)?game:Path.Combine(game,child);
            string full=Path.GetFullPath(path),root=Path.GetFullPath(game);
            if(full!=root&&!full.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))return;
            if(!Directory.Exists(full)){Notice("目录尚未生成","该版本还没有这个目录，启动游戏或完成一次相关操作后会出现在此。");return;}
            Process.Start(new ProcessStartInfo(full){UseShellExecute=true});
        }catch{Notice("目录未打开","请检查版本目录与访问权限。");}
    }
    void SaveInstanceChange(GameProfile p,GameProfile change,string message){
        try{Library.Configure(GameRoot,p,change);manageProNotice=message;RefreshShelf();}
        catch(Exception e){Notice("设置未保存",FriendlyConfigError(e));}
    }
    static string JavaReleaseVersion(string javaw){
        var info=Engine.ProbeJava(javaw);return info==null?null:info.Version;
    }
    static bool JavaMajorMatches(string version,int major){
        return Engine.JavaMajorMatches(version,major);
    }
    string JavaSummaryPro(GameProfile p){
        int major=Engine.MajorFor(p.mc);
        var r=Engine.ResolveJava(GameRoot,p,prefs.defaultJava??"");
        if(r.Ready)return (r.Mode=="inherit"?I18n.T("跟随全局")+" · ":r.Mode=="auto"?I18n.T("自动选择")+" · ":"")+"Java "+r.Version+"  ·  "+r.Executable;
        if(r.Pending&&r.Mode=="inherit")return I18n.T("跟随全局（自动选择）")+I18n.T("：尚未检测到已准备的 Java ")+major+I18n.T(" x64 运行时，首次安装或启动前会自动准备。");
        if(r.Pending)return I18n.T("自动选择 Java ")+major+" x64"+I18n.T("；尚未检测到本机已准备的运行时，首次安装或启动前会核对并准备。");
        return r.Problem;
    }
    void ManagementLaunchPro(GameProfile p,Panel host){
        Add(host,HomeCard(HomeText(I18n.T("以下设置只作用于本版本，不会改动其他版本或全局默认。"),13,Palette.Muted()),new Thickness(15,12,15,12)));
        int major=Engine.MajorFor(p.mc);
        string javaModeNow=p.ResolvedJavaMode;
        var javaRes=Engine.ResolveJava(GameRoot,p,prefs.defaultJava??"");
        var javaPanel=new StackPanel();
        Add(javaPanel,HomeText(I18n.T("Java 运行环境"),15,Palette.Text(),true));
        string javaSummary=JavaSummaryPro(p);
        Add(javaPanel,HomeText(I18n.T("需要 Java ")+major+I18n.T(" x64。当前实际环境：")+javaSummary,12,Palette.Muted()));
        string globalJava=prefs.defaultJava??"";
        Add(javaPanel,HomeText(I18n.T("全局默认：")+(globalJava.Length==0?I18n.T("自动选择（按版本）"):globalJava),12,Palette.Subtle()));
        if(!javaRes.Ready&&!javaRes.Pending)Add(javaPanel,HomeText(I18n.T("当前 Java 缺失或不兼容，启动前会被拒绝；请重新选择，或改为跟随全局/自动选择。"),12,Palette.Warn()));
        var javaButtons=new WrapPanel(){Margin=new Thickness(0,8,0,0)};Add(javaPanel,javaButtons);
        Add(javaButtons,HomeButton("跟随全局",()=>{var javaReset=p.Clone();Engine.SetJavaMode(javaReset,"inherit");SaveInstanceChange(p,javaReset,"已改为跟随全局默认 Java。");},javaModeNow=="inherit"));
        Add(javaButtons,HomeButton("自动选择适合此版本的 Java",()=>{var javaAuto=p.Clone();Engine.SetJavaMode(javaAuto,"auto");SaveInstanceChange(p,javaAuto,"已改为自动选择适合此版本的 Java。");},javaModeNow=="auto"));
        Add(javaButtons,HomeButton("选择本机 javaw.exe",()=>{
            var pick=new Microsoft.Win32.OpenFileDialog{CheckFileExists=true,Filter="Java · bin 下的 javaw.exe|javaw.exe"};
            if(pick.ShowDialog(this)!=true)return;
            try{var javaPick=p.Clone();Engine.SelectJava(javaPick,pick.FileName);SaveInstanceChange(p,javaPick,"已指定本机 Java；启动前会再次核验版本与文件。");}catch(Exception e){Notice("Java 不可用",FriendlyConfigError(e));}
        },javaModeNow=="custom"));
        Add(host,HomeCard(javaPanel,new Thickness(18,15,18,10)));
        int totalMb,availMb;Engine.MemoryInfo(out totalMb,out availMb);
        int usedMb=Math.Max(0,totalMb-availMb);
        var memPanel=new StackPanel();
        Add(memPanel,HomeText(I18n.T("游戏内存"),15,Palette.Text(),true));
        Add(memPanel,HomeText(I18n.T("当前")+"："+MemorySummary(p)+I18n.T("。全局默认")+"："+(prefs.defaultHeapMiB>0?prefs.defaultHeapMiB:3072)+" MiB"+I18n.T("。自动分配按本机物理内存计算并保留系统余量。"),12,Palette.Muted()));
        Add(memPanel,HomeText(I18n.T("系统物理内存")+"："+I18n.T("总计")+" "+totalMb+" MiB  ·  "+I18n.T("已用")+" "+usedMb+" MiB  ·  "+I18n.T("可用")+" "+availMb+" MiB",12,Palette.Muted()));
        var memButtons=new WrapPanel(){Margin=new Thickness(0,8,0,0)};Add(memPanel,memButtons);
        Add(memButtons,HomeButton("跟随全局",()=>{var memFollow=p.Clone();memFollow.memoryAuto=false;memFollow.heapMiB=0;SaveInstanceChange(p,memFollow,"内存已改为跟随全局。");},!p.memoryAuto&&p.heapMiB==0));
        Add(memButtons,HomeButton("自动分配",()=>{var memAuto=p.Clone();memAuto.memoryAuto=true;SaveInstanceChange(p,memAuto,"内存已改为自动分配。");},p.memoryAuto));
        int initial=p.memoryAuto?Engine.AutoHeapMb():p.heapMiB>0?p.heapMiB:(prefs.defaultHeapMiB>0?prefs.defaultHeapMiB:3072);
        if(initial<1024)initial=1024;if(initial>32768)initial=32768;
        var ram=ProField(initial.ToString(),6);ram.Width=100;ram.VerticalAlignment=VerticalAlignment.Center;
        var slider=new Slider{Minimum=1024,Maximum=32768,Value=initial,TickFrequency=512,IsSnapToTickEnabled=false,Width=330,VerticalAlignment=VerticalAlignment.Center};
        slider.Margin=new Thickness(14,0,14,0);slider.Foreground=Palette.Accent();slider.Background=Palette.CardAlt();
        var ramLine=new WrapPanel(){Margin=new Thickness(0,8,0,0)};
        var ramLabel=HomeText(I18n.T("自定义上限（MiB）"),12,Palette.Muted());ramLabel.VerticalAlignment=VerticalAlignment.Center;ramLabel.Margin=new Thickness(0,0,8,0);Add(ramLine,ramLabel);
        Add(ramLine,ram);Add(ramLine,slider);
        var ramHint=HomeText("",12,Palette.Muted());ramHint.Margin=new Thickness(0,6,0,4);Add(memPanel,ramLine);Add(memPanel,ramHint);
        bool syncing=false;
        Action checkMemory=null;
        checkMemory=()=>{
            int n;
            if(!int.TryParse(ram.Text.Trim(),out n)||n<1024||n>32768){ramHint.Text=I18n.T("请输入 1024 到 32768 MiB 之间的整数。");ramHint.Foreground=Palette.Bad();return;}
            if(n<2048){ramHint.Text=I18n.T("分配偏低，大型整合包可能内存不足或频繁卡顿。");ramHint.Foreground=Palette.Warn();}
            else if(totalMb>0&&n>totalMb){ramHint.Text=I18n.T("高于系统物理内存，可能启动失败或使系统严重变慢。");ramHint.Foreground=Palette.Bad();}
            else if(availMb>0&&n>availMb){ramHint.Text=I18n.T("高于当前可用内存，请关闭其他程序或使用虚拟内存。");ramHint.Foreground=Palette.Warn();}
            else if(totalMb>0&&n>totalMb*4/5){ramHint.Text=I18n.T("接近系统物理内存上限，请为系统保留足够空间。");ramHint.Foreground=Palette.Warn();}
            else{ramHint.Text=I18n.T("数值处于当前可用范围内。");ramHint.Foreground=Palette.Good();}
        };
        slider.ValueChanged+=(s,e)=>{if(syncing)return;syncing=true;ram.Text=((int)Math.Round(slider.Value)).ToString();syncing=false;checkMemory();};
        ram.TextChanged+=(s,e)=>{if(syncing)return;int n;if(int.TryParse(ram.Text.Trim(),out n)&&n>=1024&&n<=32768){syncing=true;slider.Value=n;syncing=false;}checkMemory();};
        checkMemory();
        var applyRam=HomeButton("保存自定义内存",()=>{int n;if(!int.TryParse(ram.Text.Trim(),out n)||n<1024||n>32768){Notice("内存数值无效","请输入 1024 到 32768 MiB 之间的整数。");return;}var memCustom=p.Clone();memCustom.memoryAuto=false;memCustom.heapMiB=n;SaveInstanceChange(p,memCustom,"已保存本版本的自定义内存。");});
        Add(ramLine,applyRam);
        Add(memPanel,HomeText(I18n.T("自定义内存范围为 1024–32768 MiB。给系统与其他程序保留足够内存；值过高可能导致启动失败。"),12,Palette.Warn()));
        Add(host,HomeCard(memPanel,new Thickness(18,15,18,10)));
        var serverPanel=new StackPanel();
        Add(serverPanel,HomeText(I18n.T("服务器登录方式与自动进入"),15,Palette.Text(),true));
        Add(serverPanel,HomeText(I18n.T("默认登录方式只决定此版本在开始游戏页优先采用哪种身份；可随时在首页切换。自动进入仅支持 Minecraft 1.20 及以上版本。"),12,Palette.Muted()));
        string[] loginKeys={"","microsoft","thirdparty","offline"};
        int loginSelected=Math.Max(0,Array.IndexOf(loginKeys,InstanceLoginOverride(p)));
        var loginCombo=ProCombo(new[]{"跟随全局","微软账户","第三方账户","离线角色"},loginSelected,i=>{
            if(!SaveInstanceLoginMode(p,loginKeys[i]))return;
            manageProNotice="已保存本版本的默认登录方式：";manageProNotice+=I18n.T(loginKeys[i]==""?"跟随全局":i==1?"微软账户":i==2?"第三方账户":"离线角色")+"。";
            Dispatcher.BeginInvoke(new Action(()=>RefreshShelf()));
        });
        Add(serverPanel,ProLine("此版本的登录方式",loginCombo));
        bool quickSupported=Engine.QuickPlaySupported(p.mc);
        var autoJoinOn=new CheckBox{Content=I18n.T("启动后自动进入服务器"),IsChecked=!String.IsNullOrEmpty(p.autoJoinServer),IsEnabled=quickSupported,Foreground=Palette.Text(),Margin=new Thickness(0,4,0,5)};
        var joinBox=ProField(p.autoJoinServer??"",260);joinBox.Width=330;joinBox.HorizontalAlignment=HorizontalAlignment.Left;
        Add(serverPanel,autoJoinOn);Add(serverPanel,ProLine("服务器地址（host 或 host:port）",joinBox));
        Add(serverPanel,HomeText(quickSupported?I18n.T("启动完成后直接连接填写的服务器；地址留空或取消勾选则不自动进入。"):I18n.T("当前版本低于 Minecraft 1.20，不支持自动进入服务器。"),12,quickSupported?Palette.Muted():Palette.Warn()));
        var saveServer=HomeButton("保存服务器设置",()=>{
            try{
                string address=(joinBox.Text??"").Trim();bool join=autoJoinOn.IsChecked==true;
                if(join&&!quickSupported)throw new InvalidDataException("当前版本不支持自动进入服务器，需要 Minecraft 1.20 或更新版本。");
                if(join&&address.Length==0)throw new InvalidDataException("勾选自动进入后，请填写服务器域名、IP 或带端口的地址。");
                if(address.Length>0)Engine.Server(address);
                var serverCopy=p.Clone();serverCopy.autoJoinServer=join?address:"";SaveInstanceChange(p,serverCopy,join?"已保存：启动后自动进入 "+address+"。":"已保存：启动后不自动进入服务器。");
            }catch(Exception e){Notice("服务器设置不可用",FriendlyConfigError(e));}
        },true);saveServer.Margin=new Thickness(0,10,0,4);Add(serverPanel,saveServer);
        Add(host,HomeCard(serverPanel,new Thickness(18,15,18,10)));
        var advPanel=new StackPanel();
        Add(advPanel,HomeText(I18n.T("版本隔离：始终启用。每个版本使用独立的 game 目录；共享资源与运行时不会改变其他版本。"),12,Palette.Muted()));
        var titleField=ProField(p.windowTitle??"",64);titleField.Width=420;titleField.HorizontalAlignment=HorizontalAlignment.Left;
        Add(advPanel,ProLine("游戏窗口标题（自定义信息）",titleField));
        Add(advPanel,HomeText(I18n.T("留空使用游戏默认标题；填写后，游戏窗口标题会被替换为这段文字。"),12,Palette.Subtle()));
        var ww=ProField(p.windowWidth>0?p.windowWidth.ToString():"",5);var wh=ProField(p.windowHeight>0?p.windowHeight.ToString():"",5);
        var sizeLine=new StackPanel(){Orientation=Orientation.Horizontal,Margin=new Thickness(0,8,0,6)};
        var w1=HomeText("宽度",12,Palette.Muted());w1.VerticalAlignment=VerticalAlignment.Center;w1.Margin=new Thickness(0,0,8,0);Add(sizeLine,w1);ww.Width=85;Add(sizeLine,ww);
        var w2=HomeText("高度",12,Palette.Muted());w2.VerticalAlignment=VerticalAlignment.Center;w2.Margin=new Thickness(12,0,8,0);Add(sizeLine,w2);wh.Width=85;Add(sizeLine,wh);Add(advPanel,sizeLine);
        var full=new CheckBox{Content=I18n.T("全屏启动"),IsChecked=p.fullscreen,Foreground=Palette.Text(),Margin=new Thickness(0,3,0,8)};Add(advPanel,full);
        var gameArgs=ProField(p.gameArgs??"",2000);gameArgs.AcceptsReturn=true;gameArgs.TextWrapping=TextWrapping.Wrap;gameArgs.Height=56;
        var jvmArgs=ProField(p.jvmArgs??"",2000);jvmArgs.AcceptsReturn=true;jvmArgs.TextWrapping=TextWrapping.Wrap;jvmArgs.Height=56;
        Add(advPanel,ProLine("额外游戏参数（留空沿用全局默认）",gameArgs));Add(advPanel,ProLine("额外 JVM 参数（留空沿用全局默认）",jvmArgs));
        var winButtons=new WrapPanel();Add(advPanel,winButtons);
        Add(winButtons,HomeButton("保存本版本高级选项",()=>{
            try{
                string ws=ww.Text.Trim(),hs=wh.Text.Trim();int width=0,height=0;
                if(!(ws.Length==0&&hs.Length==0)&&(!int.TryParse(ws,out width)||!int.TryParse(hs,out height)))throw new InvalidDataException("窗口宽高需同时留空，或填写 320–7680 × 240–4320 之间的整数。");
                Engine.ValidateLaunchOptions(jvmArgs.Text,gameArgs.Text,width,height);
                string title=(titleField.Text??"").Trim();
                if(title.Length>64||title.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))throw new InvalidDataException("窗口标题最多 64 个可见字符。");
                var advCopy=p.Clone();advCopy.windowTitle=title;advCopy.jvmArgs=jvmArgs.Text.Trim();advCopy.gameArgs=gameArgs.Text.Trim();advCopy.windowWidth=width;advCopy.windowHeight=height;advCopy.fullscreen=full.IsChecked==true;SaveInstanceChange(p,advCopy,"已保存本版本的窗口标题、显示与启动参数。");
            }catch(Exception e){Notice("启动参数不可用",FriendlyConfigError(e));}
        },true));
        Add(winButtons,HomeButton("JVM 模板与完整选项",()=>RuntimeOptions(p)));
        var advanced=new Expander{Header=HomeText(I18n.T("高级选项 · 窗口标题、显示与启动参数"),14,Palette.Text(),true,false),IsExpanded=false,Foreground=Palette.Text(),BorderBrush=Palette.Border(),BorderThickness=new Thickness(1),Padding=new Thickness(0)};
        advanced.Content=new Border{Background=Palette.Card(),Padding=new Thickness(16,12,16,4),Child=advPanel};
        advanced.Margin=new Thickness(0,0,0,12);Add(host,advanced);
        if(!String.IsNullOrEmpty(manageProNotice)){var n=HomeText(manageProNotice,13,Palette.Good());n.Margin=new Thickness(2,0,0,8);Add(host,n);}
    }
    static string ZipTextPro(ZipArchiveEntry entry,int max){
        using(var s=entry.Open())using(var r=new StreamReader(s,Encoding.UTF8,true)){var buf=new char[max];int n=r.ReadBlock(buf,0,max);return new string(buf,0,n);}
    }
    static string TomlValuePro(string text,string key){
        var m=Regex.Match(text,"(?m)^\\s*"+key+"\\s*=\\s*\"([^\"]*)\"");return m.Success?m.Groups[1].Value:null;
    }
    static string CleanCopyPro(string text,int max){if(String.IsNullOrWhiteSpace(text))return "";string s=Regex.Replace(text,@"[\p{C}\s]+"," ").Trim();return s.Length<=max?s:(Char.IsHighSurrogate(s[max-1])?s.Substring(0,max-1):s.Substring(0,max))+"…";}
    ModInfoPro InspectModPro(GameProfile p,string file){
        string baseName=Path.GetFileName(file);bool disabled=baseName.EndsWith(".disabled",StringComparison.OrdinalIgnoreCase);
        if(disabled)baseName=baseName.Substring(0,baseName.Length-9);
        var info=new ModInfoPro{File=file,BaseName=baseName,Disabled=disabled,Name=baseName,Version="",Id=null};
        try{
            using(var zip=new ZipArchive(new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite),ZipArchiveMode.Read,false)){
                var fabric=zip.GetEntry("fabric.mod.json");
                if(fabric!=null&&fabric.Length<=131072){
                    info.Fabric=true;var map=new JavaScriptSerializer().DeserializeObject(ZipTextPro(fabric,131072)) as Dictionary<string,object>;
                    if(map!=null){
                        object v;if(map.TryGetValue("name",out v)&&v is string)info.Name=CleanCopyPro((string)v,80);
                        if(map.TryGetValue("id",out v)&&v is string)info.Id=CleanCopyPro((string)v,80);
                        if(map.TryGetValue("version",out v)&&v is string)info.Version=CleanCopyPro((string)v,36);
                        if(map.TryGetValue("description",out v)&&v is string)info.Brief=CleanCopyPro((string)v,140);
                        if(map.TryGetValue("depends",out v)&&v is Dictionary<string,object>){
                            var list=new List<string>();foreach(string key in ((Dictionary<string,object>)v).Keys){if(!ModBuiltins.Contains(key,StringComparer.OrdinalIgnoreCase))list.Add(key);}info.Requires=list.ToArray();
                        }
                    }
                }else{
                    var forge=zip.GetEntry("META-INF/neoforge.mods.toml")??zip.GetEntry("META-INF/mods.toml");
                    if(forge!=null&&forge.Length<=131072){
                        string text=ZipTextPro(forge,131072);string name=TomlValuePro(text,"displayName");if(!String.IsNullOrEmpty(name))info.Name=CleanCopyPro(name,80);
                        string ver=TomlValuePro(text,"version");if(!String.IsNullOrEmpty(ver))info.Version=CleanCopyPro(ver,36);
                        string id=TomlValuePro(text,"modId");if(!String.IsNullOrEmpty(id))info.Id=CleanCopyPro(id,80);
                        string desc=TomlValuePro(text,"description");if(!String.IsNullOrEmpty(desc))info.Brief=CleanCopyPro(desc,140);
                    }
                }
            }
        }catch{foreach(char bad in Path.GetInvalidFileNameChars())baseName=baseName.Replace(bad,' ');info.Name=baseName;}
        if(String.IsNullOrWhiteSpace(info.Name))info.Name=baseName;
        if(String.IsNullOrWhiteSpace(info.Version))info.Version=I18n.T("版本未知");
        string managed=Path.GetFileNameWithoutExtension(baseName);
        info.Locked=p.serverId!=null&&p.Mods&&Library.ManagedMod(GameRoot,p,managed);
        return info;
    }
    List<ModInfoPro> ReadModsPro(GameProfile p){
        var list=new List<ModInfoPro>();foreach(var f in Library.Files(GameRoot,p,true))list.Add(InspectModPro(p,f));return list;
    }
    string EnableProblemPro(ModInfoPro target,List<ModInfoPro> all){
        if(target.Id!=null){var dup=all.FirstOrDefault(m=>!m.Disabled&&m!=target&&m.Id!=null&&m.Id.Equals(target.Id,StringComparison.OrdinalIgnoreCase));if(dup!=null)return I18n.T("同 ID 的模组已启用")+"："+dup.Name;}
        if(target.Fabric&&target.Requires.Length>0){
            var missing=new List<string>();
            foreach(string need in target.Requires){
                var match=all.FirstOrDefault(m=>m.Id!=null&&m.Id.Equals(need,StringComparison.OrdinalIgnoreCase));
                if(match==null)missing.Add(need);else if(match.Disabled)missing.Add(need+" "+I18n.T("（前置未启用）"));
            }
            if(missing.Count>0)return I18n.T("缺少前置或前置未启用")+"："+String.Join("、",missing.ToArray());
        }
        return null;
    }
    void ApplyModsPro(GameProfile p,List<ModInfoPro> chosen,string op){
        int ok=0;var errors=new List<string>();var all=ReadModsPro(p);
        foreach(var original in chosen){
            var target=all.FirstOrDefault(m=>m.BaseName==original.BaseName);if(target==null)continue;
            if(target.Locked){errors.Add(target.Name+"："+I18n.T("由服务器清单管理"));continue;}
            try{
                if(op=="enable"){if(!target.Disabled)continue;string problem=EnableProblemPro(target,all);if(problem!=null){errors.Add(target.Name+"："+problem);continue;}Library.Toggle(GameRoot,p,true,target.File,false);}
                else if(op=="disable"){if(target.Disabled){continue;}Library.Toggle(GameRoot,p,true,target.File,false);}
                else{Library.Toggle(GameRoot,p,true,target.File,true);}
                ok++;
            }catch(Exception e){errors.Add(target.Name+"："+FriendlyConfigError(e));}
        }
        manageProSelected.Clear();
        manageProNotice=I18n.T("已处理")+" "+ok+I18n.T(" 项")+(errors.Count==0?"。":"；"+I18n.T("未处理")+" "+errors.Count+I18n.T(" 项：")+String.Join("；",errors.Take(4).ToArray())+(errors.Count>4?"…":""));
        RefreshShelf();
    }
    void ManagementModsPro(GameProfile p,Panel host){
        if(!p.Mods){Add(host,HomeText(I18n.T("此版本没有可用的模组加载器。请先在版本资料中核对版本与加载器。"),14,Palette.Muted()));Add(host,HomeButton("选择加载器",()=>ConfigureNew(null,true,p,true),true));return;}
        var all=ReadModsPro(p);
        var known=new HashSet<string>(all.Select(m=>m.File),StringComparer.OrdinalIgnoreCase);manageProSelected.RemoveWhere(f=>!known.Contains(f));
        int enabled=all.Count(m=>!m.Disabled),disabled=all.Count-enabled;
        var head=new StackPanel();Add(head,HomeText(I18n.T("模组管理")+"   ·   "+I18n.T("共")+" "+all.Count+" 项",17,Palette.Text(),true));
        Add(head,HomeText(I18n.T("已启用")+" "+enabled+"   ·   "+I18n.T("已停用")+" "+disabled+"   ·   "+I18n.T("已选")+" ",12,Palette.Muted()));
        Add(host,HomeCard(head,new Thickness(16,13,16,10)));
        if(!String.IsNullOrEmpty(manageProNotice)){var n=HomeText(manageProNotice,13,manageProNotice.IndexOf(I18n.T("未处理"),StringComparison.Ordinal)>=0?Palette.Warn():Palette.Good());n.Margin=new Thickness(0,0,0,10);Add(host,n);}
        var queryBox=ProField(manageProModQuery,80);queryBox.Margin=new Thickness(0,0,8,8);queryBox.Width=300;
        var firstLine=new WrapPanel();Add(firstLine,queryBox);
        var addLocal=HomeButton("添加本地模组",()=>PickContent(p,true));Add(firstLine,addLocal);
        Add(firstLine,HomeButton("在线查找模组",()=>FindLocal(p)));Add(firstLine,HomeButton("打开模组目录",()=>OpenInstanceFolder(p,"mods")));
        Add(host,firstLine);
        var selBar=new WrapPanel();Add(host,selBar);
        var countText=HomeText("",12,Palette.Muted(),true);countText.Margin=new Thickness(0,0,12,8);
        var enableBtn=HomeButton("启用所选",null);var disableBtn=HomeButton("停用所选",null);var removeBtn=HomeButton("移除所选",null);
        var selectAll=HomeButton("全选当前",null);var invert=HomeButton("反选当前",null);var clear=HomeButton("清空选择",null);
        var listPanel=new StackPanel();var filtered=new List<ModInfoPro>();
        Action update=null;
        Action renderRows=null;
        renderRows=()=>{
            listPanel.Children.Clear();filtered.Clear();string q=manageProModQuery.Trim();
            foreach(var m in all){
                if(q!=""&&(m.Name+" "+m.Brief+" "+(m.Id??"")+" "+m.Version+" "+m.BaseName).IndexOf(q,StringComparison.OrdinalIgnoreCase)<0)continue;
                filtered.Add(m);
                var rowData=new StackPanel();
                var topLine=new DockPanel();
                var title=HomeText(m.Name,14,Palette.Text(),true,false);Add(topLine,title);
                var badge=HomeText("  "+(m.Locked?I18n.T("清单管理"):m.Disabled?I18n.T("已停用"):I18n.T("已启用")),11,m.Disabled?Palette.Muted():Palette.Good(),true,false);Add(topLine,badge);
                Add(rowData,topLine);
                var sub=HomeText(m.Version+"   ·   "+m.BaseName,11,Palette.Muted(),false,false);sub.ToolTip=m.BaseName;Add(rowData,sub);
                if(!String.IsNullOrEmpty(m.Brief)){var brief=HomeText(m.Brief,12,Palette.Muted());brief.MaxHeight=36;brief.TextTrimming=TextTrimming.CharacterEllipsis;Add(rowData,brief);}
                var detail=HomeText(I18n.T("文件")+"："+m.BaseName+"\n"+I18n.T("标识")+"："+(m.Id??I18n.T("未识别"))+"\n"+I18n.T("说明")+"："+(String.IsNullOrEmpty(m.Brief)?I18n.T("无"):m.Brief)+"\n"+(m.Fabric&&m.Requires.Length>0?I18n.T("声明前置")+"："+String.Join("、",m.Requires):I18n.T("前置声明")+"："+I18n.T("未识别或无需额外前置"))+"\n"+I18n.T("启用前核对标识重复、加载器与前置；移除的文件会保留在版本的 removed 备份目录。"),12,Palette.Muted());detail.Visibility=Visibility.Collapsed;detail.Margin=new Thickness(0,4,0,0);Add(rowData,detail);
                var row=new Grid(){Margin=new Thickness(0,0,0,7)};row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(30)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
                var check=new CheckBox{IsChecked=manageProSelected.Contains(m.File),IsEnabled=!m.Locked,VerticalAlignment=VerticalAlignment.Center,Foreground=Palette.Text()};
                var mm=m;check.Checked+=(s,e)=>{manageProSelected.Add(mm.File);update();};check.Unchecked+=(s,e)=>{manageProSelected.Remove(mm.File);update();};Grid.SetColumn(check,0);row.Children.Add(check);Grid.SetColumn(rowData,1);row.Children.Add(rowData);
                var rowButtons=new StackPanel(){Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                if(m.Locked){var manage=HomeButton("清单管理",()=>{Dismiss();OpenServerById(p.serverId);});rowButtons.Children.Add(manage);}
                else{
                    var state=HomeButton(m.Disabled?"启用":"停用",()=>ApplyModsPro(p,new List<ModInfoPro>{mm},m.Disabled?"enable":"disable"));rowButtons.Children.Add(state);
                    var del=HomeButton("移除",()=>ConfirmModsRemovePro(p,new List<ModInfoPro>{mm}));rowButtons.Children.Add(del);
                }
                var more=HomeButton("详情",()=>{detail.Visibility=detail.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;});rowButtons.Children.Add(more);
                foreach(UIElement child in rowButtons.Children){if(child is FrameworkElement)((FrameworkElement)child).Margin=new Thickness(0,0,6,0);}
                Grid.SetColumn(rowButtons,2);row.Children.Add(rowButtons);
                listPanel.Children.Add(HomeCard(row,new Thickness(12,9,12,9)));
            }
            if(filtered.Count==0)listPanel.Children.Add(HomeText(all.Count==0?I18n.T("还没有模组。可从上方添加本地文件，或在线查找。"):I18n.T("没有匹配的模组。清空搜索词即可查看全部。"),14,Palette.Muted()));
            update();
        };
        update=()=>{
            int selectedEligible=filtered.Count(m=>!m.Locked&&manageProSelected.Contains(m.File));
            int selectedVisible=filtered.Count(m=>manageProSelected.Contains(m.File));
            countText.Text=I18n.T("已选")+" "+selectedEligible+" / "+I18n.T("当前列表")+" "+filtered.Count;
            enableBtn.IsEnabled=selectedEligible>0;disableBtn.IsEnabled=selectedEligible>0;removeBtn.IsEnabled=selectedEligible>0;
            selectAll.IsEnabled=filtered.Any(m=>!m.Locked);invert.IsEnabled=filtered.Any(m=>!m.Locked);clear.IsEnabled=manageProSelected.Count>0;
        };
        queryBox.TextChanged+=(s,e)=>{manageProModQuery=queryBox.Text;renderRows();};
        selectAll.Click+=(s,e)=>{foreach(var m in filtered)if(!m.Locked)manageProSelected.Add(m.File);renderRows();};
        invert.Click+=(s,e)=>{foreach(var m in filtered)if(!m.Locked){if(manageProSelected.Contains(m.File))manageProSelected.Remove(m.File);else manageProSelected.Add(m.File);}renderRows();};
        clear.Click+=(s,e)=>{manageProSelected.Clear();renderRows();};
        enableBtn.Click+=(s,e)=>{var chosen=filtered.Where(m=>!m.Locked&&manageProSelected.Contains(m.File)).ToList();ApplyModsPro(p,chosen,"enable");};
        disableBtn.Click+=(s,e)=>{var chosen=filtered.Where(m=>!m.Locked&&manageProSelected.Contains(m.File)).ToList();ApplyModsPro(p,chosen,"disable");};
        removeBtn.Click+=(s,e)=>{var chosen=filtered.Where(m=>!m.Locked&&manageProSelected.Contains(m.File)).ToList();ConfirmModsRemovePro(p,chosen);};
        selBar.Children.Add(countText);selBar.Children.Add(selectAll);selBar.Children.Add(invert);selBar.Children.Add(clear);selBar.Children.Add(enableBtn);selBar.Children.Add(disableBtn);selBar.Children.Add(removeBtn);
        Add(host,listPanel);
        Add(host,HomeText(I18n.T("批量操作只作用于当前筛选结果中已选的项目。启用前检查文件加载器、Fabric 声明的必要前置、重复标识；Forge / NeoForge 的依赖范围需结合游戏日志核对。停用会为文件名追加 .disabled；移除会把文件移入 removed 备份目录，不直接永久删除。"),12,Palette.Muted()));
        renderRows();
    }
    void ConfirmModsRemovePro(GameProfile p,List<ModInfoPro> chosen){
        if(chosen.Count==0)return;
        DialogStart("移除 "+chosen.Count+" 个模组？","文件将移入此版本的 removed 备份目录，不直接永久删除。请先关闭游戏。依赖这些模组的其他内容可能无法启动。");
        var names=String.Join("、",chosen.Take(5).Select(m=>m.Name).ToArray())+(chosen.Count>5?" 等":"");TextLine(Dialog,names,14,"#C7D9EF",5);
        DialogActions(HomeButton(I18n.T("取消"),Dismiss),HomeButton(I18n.T("确认移除"),()=>{Dismiss();ApplyModsPro(p,chosen,"remove");},true));
    }
    void ManagementExportPro(GameProfile p,Panel host){
        var panel=new StackPanel();Add(panel,HomeText(I18n.T("导出此版本"),16,Palette.Text(),true));
        Add(panel,HomeText(I18n.T("只复制所选版本的导入文件、可选单人存档与常用游戏设置，不携带其他版本、账号令牌、服务器绑定或运行时。保存位置由下一步选择。"),13,Palette.Muted()));
        var buttons=new WrapPanel(){Margin=new Thickness(0,10,0,0)};Add(panel,buttons);Add(buttons,HomeButton("另存副本 / 导出",()=>CopyInstance(p),true));
        if(p.serverId!=null)Add(buttons,HomeButton("打开服务器清单",()=>OpenServerById(p.serverId)));
        Add(host,HomeCard(panel,new Thickness(18,16,18,12)));
    }
    void ManagementDataPro(GameProfile p,Panel host){
        var panel=new StackPanel();Add(panel,HomeText(I18n.T("此版本的数据与维护"),16,Palette.Text(),true));
        Add(panel,HomeText(I18n.T("以下操作只影响当前版本。进行文件操作前请关闭游戏。"),13,Palette.Muted()));
        var buttons=new WrapPanel(){Margin=new Thickness(0,10,0,0)};Add(panel,buttons);
        Add(buttons,HomeButton("打开版本目录",()=>OpenGame(p),true));
        Add(buttons,HomeButton("世界与备份",()=>WorldDialog(p)));
        Add(buttons,HomeButton("日志与诊断",()=>DiagnosticsDialog(p)));
        Add(buttons,HomeButton("配置与设置文件",()=>EditSettings(p)));
        Add(buttons,HomeButton("内容中心",()=>ContentCenter(p),true));
        if(p.packProof!=null)Add(buttons,HomeButton("核对原包",()=>ComparePack(p)));
        Add(buttons,HomeButton("核对与修复",()=>PrepareProfile(p,false)));
        Add(buttons,HomeButton("复用本机资源",LocalAssets));
        Add(buttons,HomeButton("编辑名称与图标",()=>EditIdentity(p)));
        Add(buttons,HomeButton("正版启动器接力",()=>Relay(p)));
        Add(buttons,HomeButton("离线角色",()=>LocalPicker(p,false)));
        Add(buttons,HomeButton(p.archived?"恢复版本":"归档版本",()=>ChangeProfile(p,p.name,!p.archived)));
        Add(host,HomeCard(panel,new Thickness(18,16,18,12)));
    }
}
}
