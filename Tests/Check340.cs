using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.IO.Compression;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IO=System.IO.Path;

namespace Starpost {
sealed partial class MainWindow {
    MainWindow(Grid shell,string sandbox){
        preview=true;view=shell;Content=shell;distribution=new Distribution();
        prefs=new Preferences{folder=sandbox,servers=new System.Collections.Generic.List<ServerEntry>(),bundled=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="群星驿站 · 本群",address="",version="",source=""},standalone=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="旧优化示例",address="",version="",source=""}};tab=7;
        if(GameRoot!=sandbox)throw new IOException("sandbox not selected");
        Width=1240;Height=760;ApplyAppearance();ConnectLibrary();
    }
    public static void Test343(string file,string root,string pictures){
        Grid shell;using(var f=File.OpenRead(file))shell=(Grid)XamlReader.Load(f);
        string sandbox=Path.Combine(root,"rev343");Directory.CreateDirectory(sandbox);
        var w=new MainWindow(shell,sandbox);w.preview=false;
        I18n.Configure("zh");
        var p=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="设置",memo="当前",mc="1.19.4",loader="",external=""};
        Library.Create(sandbox,p,null,(a,b)=>{},CancellationToken.None);
        string[] accents=new[]{"gold","sky","mint","rose"};string[] hexes=new[]{"#FFCF77","#6EC8FF","#72E0B5","#FF91AF"};
        foreach(var theme in new[]{"dark","light"})for(int i=0;i<accents.Length;i++){
            w.prefs.theme=theme;w.prefs.accent=accents[i];w.ApplyPreferences();
            var gold=(Style)w.view.Resources["Gold"];
            var bg=gold.Setters.OfType<Setter>().FirstOrDefault(x=>x.Property==Control.BackgroundProperty);
            var fg=gold.Setters.OfType<Setter>().FirstOrDefault(x=>x.Property==Control.ForegroundProperty);
            var sel=(SolidColorBrush)w.UI<Border>("Selected").Background;var rb=(SolidColorBrush)w.view.Background;
            Check340.That(Palette.AccentHex==hexes[i]&&bg!=null&&((SolidColorBrush)bg.Value).Color==Palette.Parse(hexes[i]),"accent drives primary buttons: "+theme+"/"+accents[i]);
            Check340.That(fg!=null&&((SolidColorBrush)fg.Value).Color==Palette.Parse(Palette.AccentInkHex),"accent drives primary button ink: "+theme+"/"+accents[i]);
            Check340.That(sel.Color==Palette.Parse(hexes[i]),"accent drives selected tab: "+theme+"/"+accents[i]);
            Check340.That(rb.Color==Palette.Parse(Palette.BgHex),"theme drives window background: "+theme+"/"+accents[i]);
        }
        w.prefs.language="zh";w.prefs.theme="light";w.prefs.accent="sky";w.ApplyPreferences();
        w.prefs.authMode=null;w.prefs.loginModes=new Dictionary<string,string>();w.manageId=null;w.SetProfile(p.id,false);
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();Pump340();
        var fx=w.UI<StackPanel>("GameFocus");string home=Texts340(fx);
        Check340.That(home.Contains("当前版本")&&home.Contains("设置")&&home.Contains("尚未选择离线角色")&&home.Contains("离线角色")&&home.Contains("管理账户")&&home.Contains("安装游戏"),"home shows compact account strip, offline mode, current version and install action");
        Check340.That(!home.Contains("身份与启动")&&Button340(fx,"身份与启动")==null&&Button340(fx,"保存当前配置")==null&&Button340(fx,"第三方账户")==null&&Button340(fx,"微软账户")==null&&Button340(fx,"离线角色")==null&&Button340(fx,"选用此角色")==null,"home no longer renders the legacy identity card or its role buttons");
        Capture340(shell,pictures,"HomeLightSky");
        Click340(fx,"管理账户");
        Check340.That(w.tab==6,"compact account summary opens the dedicated accounts page");
        string accounts=PageText340(w);
        Check340.That(accounts.Contains("账户")&&accounts.Contains("管理微软正版、离线角色与第三方认证账户；启动时按所选方式核验。")&&Button340(w.Body,"微软正版")!=null&&Button340(w.Body,"离线角色")!=null&&Button340(w.Body,"第三方账户")!=null,"accounts page exposes three identity tabs");
        Check340.That(accounts.Contains("当前选择")&&accounts.Contains("正版启动器接力")&&accounts.Contains("尚未添加离线角色")&&Button340(w.Body,"添加角色")!=null,"accounts page shows current selection summary, handoff note and truthful empty offline state");
        Capture340(shell,pictures,"AccountsOfflineEmpty");
        Click340(w.Body,"微软正版");accounts=PageText340(w);
        Check340.That(accounts.Contains("微软登录尚未启用")&&accounts.Contains("此状态不会伪造登录成功")&&accounts.Contains("独立发行版启用微软登录后")&&Button340(w.Body,"添加微软账户")==null,"unconfigured Microsoft tab states the limitation honestly without login controls");
        Capture340(shell,pictures,"AccountsMicrosoft");
        Click340(w.Body,"第三方账户");accounts=PageText340(w);
        Check340.That(accounts.Contains("第三方认证账户")&&accounts.Contains("authlib-injector")&&accounts.Contains("尚未添加第三方账户")&&Button340(w.Body,"添加账户")!=null,"third-party tab explains authlib-injector and offers account creation");
        Click340(w.Body,"离线角色");accounts=PageText340(w);
        Check340.That(accounts.Contains("离线角色")&&accounts.Contains("离线名称仅在本机使用，不验证账号归属。添加后可指定给当前版本。"),"offline tab explains local-only naming before any role exists");
        Click340(w.Body,"添加角色");
        string addDlg=Dialog340(w);
        Check340.That(addDlg.Contains("添加离线角色")&&addDlg.Contains("离线名称只保存在本机，不验证账号归属"),"add offline role dialog explains local-only naming");
        var roleBox=w.Dialog.Children.OfType<TextBox>().First();roleBox.Text="Bad Name";ClickDialog340(w,"保存角色");
        Check340.That(Dialog340(w).Contains("请使用 1 至 16 位英文字母、数字或下划线。")&&Engine.LocalRoster.Read(Home).Names.Count==0,"invalid offline role is rejected in place");
        roleBox.Text="SkyPlayer";ClickDialog340(w,"保存角色");
        accounts=PageText340(w);
        Check340.That(accounts.Contains("已添加离线角色 SkyPlayer，可在当前版本中选用。")&&accounts.Contains("SkyPlayer")&&accounts.Contains("本机角色")&&accounts.Contains("尚未指定给版本")&&Button340(w.Body,"设为当前版本")!=null&&accounts.Contains("离线角色按版本分别指定；切换角色只影响之后启动的版本，不会改写其他版本的选择。"),"saved offline role appears on the accounts page without touching any version yet, and per-version rules are explained");
        Click340(w.Body,"设为当前版本");accounts=PageText340(w);
        var roster=Engine.LocalRoster.Read(Home);
        Check340.That(accounts.Contains("已为当前版本选用离线角色 SkyPlayer。")&&accounts.Contains("当前版本")&&accounts.Contains("用于 1 个版本")&&roster.Choice(p.id)=="SkyPlayer"&&w.prefs.loginModes[p.id]=="offline"&&w.InstanceLoginOverride(Library.SettingsFor(sandbox,p.id))=="offline"&&w.prefs.authMode==null,"offline role is assigned to the current version only, never the global auth mode");
        string savedOffline=File.ReadAllText(SettingsFile);
        Check340.That(savedOffline.Contains("\"loginModes\"")&&savedOffline.Contains(p.id)&&savedOffline.Contains("offline")&&!savedOffline.Contains("\"authMode\":\"offline\""),"per-version offline choice persists in isolated settings");
        Capture340(shell,pictures,"AccountsOffline");
        Click340(w.Body,"返回开始页");
        fx=w.UI<StackPanel>("GameFocus");home=Texts340(fx);
        Check340.That(home.Contains("SkyPlayer")&&home.Contains("离线角色")&&Button340(fx,"管理账户")!=null,"home account strip reflects the chosen offline role");
        var readyOffline=new StackPanel();w.RenderHomeFocus(readyOffline,p,false,true,false,0);var offHome=Texts340(readyOffline);
        Check340.That(offHome.Contains("SkyPlayer")&&offHome.Contains("离线角色")&&Button340(readyOffline,"启动游戏")!=null&&Button340(readyOffline,"选择离线角色")==null,"offline role selection updates avatar identity and launch action");
        var launchButton=Button340(readyOffline,"启动游戏");
        Check340.That(launchButton.MinWidth>=160&&launchButton.MinHeight>=44&&launchButton.FontSize>=15&&launchButton.FontWeight==FontWeights.SemiBold&&launchButton.Style==(Style)w.view.Resources["Gold"],"primary launch action is visually prominent on the ready home");
        var probe=p.Clone();probe.id=Guid.NewGuid().ToString("N");
        w.prefs.authMode="microsoft";
        var msFocus=new StackPanel();w.RenderHomeFocus(msFocus,probe,false,true,false,0);var msText=Texts340(msFocus);
        var ms=Button340(msFocus,"微软登录尚未启用");
        Check340.That(ms!=null&&!ms.IsEnabled,"installed version disables Microsoft launch while login is unconfigured");
        Check340.That(msText.Contains("微软登录尚未启用")&&msText.Contains("微软账户")&&msText.Contains("可切换离线角色或第三方账户，或使用正版启动器接力"),"Microsoft mode keeps an honest disabled state and next steps");
        w.prefs.authMode="thirdparty";
        var tpFocus=new StackPanel();w.RenderHomeFocus(tpFocus,probe,false,true,false,0);var tpText=Texts340(tpFocus);var tpButton=Button340(tpFocus,"添加第三方账户");
        Check340.That(tpText.Contains("尚未添加第三方账户")&&tpText.Contains("第三方账户")&&tpButton!=null&&tpButton.IsEnabled&&tpButton.Style==(Style)w.view.Resources["Gold"],"third-party mode without accounts offers an enabled add action");
        w.prefs.authMode=null;
        w.prefs.theme="dark";w.prefs.accent="rose";w.ApplyPreferences();w.RefreshShelf();Pump340();Capture340(shell,pictures,"HomeDarkRose");
        Check340.That(Texts340(w.UI<StackPanel>("GameFocus")).Contains("SkyPlayer"),"home identity survives theme and accent change");
        w.prefs.theme="dark";w.prefs.accent="gold";w.prefs.language="zh";w.ApplyPreferences();
        var req=new PackItem{Project="req",Url="https://example.org/req.jar",Name="Required Map",Category="map",Side="both",Required=true,Selected=true};
        var opt1=new PackItem{Project="opt1",Url="https://example.org/opt1.jar",Name="Optional Map",Category="map",Side="optional",Selected=true};
        var opt2=new PackItem{Project="opt2",Url="https://example.org/opt2.jar",Name="Optional Tech",Category="gameplay",Side="optional",Selected=true};
        var dep=new PackItem{Project="dep",Url="https://example.org/dep.jar",Name="Auto Library",Category="api",Side="dependency",Selected=true};
        var own=new PackItem{Project="own",Url="https://example.org/own.jar",Name="Own Mod",Category="gameplay",Side="personal",Selected=true,Personal=true,Environment="client"};
        var pack=new ServerPack{Name="Plan Fixture",Minecraft="26.4.1",Loader="0.20.1",Schema=2,Items=new[]{req,opt1,opt2,dep,own}};
        Check340.That(VisiblePlanItems(pack,0,"").Length==5,"plan filter all");
        Check340.That(VisiblePlanItems(pack,1,"").SequenceEqual(new[]{req}),"plan filter required only");
        Check340.That(VisiblePlanItems(pack,2,"").Length==3&&!VisiblePlanItems(pack,2,"").Contains(req)&&!VisiblePlanItems(pack,2,"").Contains(dep),"plan filter optional excludes required and dependency");
        Check340.That(VisiblePlanItems(pack,0,"tech").SequenceEqual(new[]{opt2}),"plan search matches translated category and name");
        Check340.That(VisiblePlanItems(pack,0,"optional map").SequenceEqual(new[]{opt1}),"plan search matches name and side tokens");
        Check340.That(VisiblePlanItems(pack,0,"NO-SUCH-MOD").Length==0,"plan search empty state has no rows");
        w.Navigate(8);Click340(w.Body,"游戏与加载器");Click340(w.Body,"选择版本并新建");
        Pump340();Capture340(shell,pictures,"WizardLoading");
        string plan=Texts340(w.UI<StackPanel>("PlanBody"));
        Check340.That(w.UI<ScrollViewer>("PlanScroll").Visibility==Visibility.Visible&&plan.Length>0,"new version wizard opens in layered plan surface");
        Click340(w.UI<StackPanel>("PlanFooter"),"取消");
        Check340.That(w.UI<Grid>("PlanOverlay").Visibility!=Visibility.Visible&&Library.List(sandbox,out w.ignoredDummy).Count==1,"wizard cancel closes overlay without creating an instance");
        w.preview=true;
        string packJson="{\"hits\":[{\"project_id\":\"A1b2C3d4\",\"project_type\":\"modpack\",\"title\":\"Test Pack\",\"description\":\"A pack description\",\"author\":\"maker\",\"downloads\":1234,\"follows\":12,\"date_modified\":\"2026-01-01T00:00:00Z\",\"icon_url\":\"\",\"categories\":[\"fabric\",\"adventure\"]}],\"total_hits\":1}";
        w.packState.Page=PackDiscovery.ParseSearchJson(packJson,0);w.packState.Detail=null;w.packState.Error=null;w.packState.LoadingVersions=false;w.packState.Query="";w.packState.Game="";w.packState.Loader="";
        w.downloadSection="pack";w.Navigate(8);Pump340();
        string packs=Texts340(w.Body);
        Check340.That(packs.Contains("Test Pack")&&packs.Contains("A pack description")&&packs.Contains("查看详情与版本")&&packs.Contains("下载量")&&packs.Contains("1,234"),"modpack browser shows result metadata and detail action\n"+packs);
        Check340.That(Button340(w.Body,"搜索")!=null&&Button340(w.Body,"重置筛选")!=null&&Button340(w.Body,"上一页")==null,"modpack browser has search filters controls");
        Capture340(shell,pictures,"DownloadPacksResults");
        var hit=w.packState.Page.Hits[0];w.packState.Detail=hit;w.packState.Versions=new[]{new PackVersion{Id="V1a2B3c4",ProjectId="A1b2C3d4",Name="Release One",VersionNumber="1.0.0",Type="release",Date="2026-01-01T00:00:00Z",GameVersions=new[]{"26.4.1"},Loaders=new[]{"fabric"},FileName="pack.mrpack",Url="https://cdn.modrinth.com/data/A1b2C3d4/versions/V1a2B3c4/pack.mrpack",Size=1048576,Sha512=new string('a',128)}};w.packState.DetailError=null;
        w.DownloadPagePro();Pump340();
        string detail=Texts340(w.Body);
        Check340.That(detail.Contains("Test Pack")&&detail.Contains("1.0.0")&&detail.Contains("26.4.1")&&detail.Contains("选择此版本")&&Button340(w.Body,"返回整合包列表")!=null,"modpack detail shows version compatibility and selection\n"+detail);
        Capture340(shell,pictures,"PackDetail");
        Click340(w.Body,"选择此版本");string confirm=Dialog340(w);
        Check340.That(confirm.Contains("确认下载此整合包")&&confirm.Contains("Test Pack")&&confirm.Contains("pack.mrpack")&&confirm.Contains("SHA-512"),"modpack selection opens explicit download confirmation");
        ClickDialog340(w,"取消");
        // Single-instance launch settings: Java, memory slider, per-instance login, advanced title.
        w.packState.Detail=null;w.packState.Page=null;w.packState.Versions=null;w.downloadSection="game";w.prefs.authMode=null;w.Navigate(7);Pump340();
        var beforeLaunch=Library.SettingsFor(sandbox,p.id);
        var launchChange=beforeLaunch.Clone();launchChange.windowTitle="测试标题";launchChange.windowWidth=1280;launchChange.windowHeight=720;Library.Configure(sandbox,beforeLaunch,launchChange);
        w.prefs.defaultHeapMiB=6144;w.prefs.loginModes=new Dictionary<string,string>();
        w.manageId=p.id;w.manageProProfile=p.id;w.manageProTab="launch";w.RefreshShelf();Pump340();fx=w.UI<StackPanel>("GameFocus");
        string launch=Texts340(fx);
        Check340.That(launch.Contains("启动设置")&&launch.Contains("仅作用于当前版本；不修改全局默认与其他版本。")&&launch.Contains("Java 运行环境")&&launch.Contains("需要 Java 17 x64。当前实际环境")&&launch.Contains("游戏内存")&&launch.Contains("系统物理内存")&&launch.Contains("默认登录方式与自动进入服务器")&&launch.Contains("此版本的登录方式")&&launch.Contains("跟随全局")&&launch.Contains("自动分配")&&launch.Contains("JVM 模板与完整选项"),"launch settings is grouped with Java, memory, per-version server login and advanced options\n"+launch);
        var slider=Slider340(fx);
        Check340.That(slider!=null&&(int)slider.Value==6144,"memory slider starts at the global default for an instance without custom memory");
        Check340.That(!Visible340(slider),"custom memory controls stay hidden until the custom mode is revealed");
        var memoryBefore=Library.SettingsFor(sandbox,p.id);
        var customChips=Buttons340(fx,"自定义");
        Check340.That(customChips.Count==2,"Java and memory each expose their own custom mode chip");
        customChips[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump340();
        slider=Slider340(fx);
        Check340.That(slider!=null&&Visible340(slider)&&(int)slider.Value==6144,"revealing custom memory keeps the slider visible at the inherited default without saving");
        var memoryRevealed=Library.SettingsFor(sandbox,p.id);
        Check340.That(memoryRevealed.memoryAuto==memoryBefore.memoryAuto&&memoryRevealed.heapMiB==memoryBefore.heapMiB&&!w.prefs.loginModes.ContainsKey(p.id),"revealing per-version modes does not write settings");
        slider.Value=8192;Pump340();
        Check340.That(TextBox340(fx,"8192")!=null,"memory slider updates the numeric field");
        Click340(fx,"保存自定义内存");Pump340();
        var afterMemory=Library.SettingsFor(sandbox,p.id);
        Check340.That(!afterMemory.memoryAuto&&afterMemory.heapMiB==8192,"custom memory saves to this version only");
        fx=w.UI<StackPanel>("GameFocus");
        Check340.That(Texts340(fx).Contains("已保存当前版本的自定义内存。")&&Texts340(fx).Contains("8192"),"saved custom memory is confirmed in place");
        var otherVersion=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="其他版本",mc="1.19.4",loader="",external=""};
        Library.Create(sandbox,otherVersion,null,(a,b)=>{},CancellationToken.None);
        var otherSettings=Library.SettingsFor(sandbox,otherVersion.id);
        Check340.That(!otherSettings.memoryAuto&&otherSettings.heapMiB==0,"custom memory leaves other versions untouched");
        Capture340(shell,pictures,"InstanceLaunchSettings");
        var loginCombo=Combo340(fx,"第三方账户");
        Check340.That(loginCombo!=null,"per-version login selector is present");
        loginCombo.SelectedIndex=2;Pump340();Pump340();
        Check340.That(w.prefs.loginModes[p.id]=="thirdparty"&&w.InstanceLoginOverride(Library.SettingsFor(sandbox,p.id))=="thirdparty"&&w.prefs.authMode==null,"per-version login override is stored separately from global authMode");
        w.manageId=null;w.SetProfile(p.id,false);Pump340();fx=w.UI<StackPanel>("GameFocus");
        Check340.That(Texts340(fx).Contains("尚未添加第三方账户")&&w.prefs.authMode==null,"home follows the version login override without changing global default");
        w.manageId=p.id;w.manageProProfile=p.id;w.manageProTab="launch";w.RefreshShelf();Pump340();fx=w.UI<StackPanel>("GameFocus");
        var exp=Expander340(fx);
        Check340.That(exp!=null&&!exp.IsExpanded,"advanced options are collapsed by default");
        exp.IsExpanded=true;Pump340();
        string advText=Texts340(exp);
        Check340.That(advText.Contains("游戏窗口标题（自定义信息）")&&advText.Contains("测试标题")&&advText.Contains("1280")&&advText.Contains("720")&&advText.Contains("版本隔离始终启用")&&advText.Contains("每个版本使用独立的 game 目录，共享资源与运行时不会改变其他版本。")&&Button340(exp,"保存当前版本高级选项")!=null&&Button340(exp,"JVM 模板与完整选项")!=null,"advanced options expose window title, size, isolation info and JVM entry");
        Capture340(shell,pictures,"InstanceLaunchAdvanced");
        var outerScroll=Scroll340(shell);if(outerScroll!=null){outerScroll.ScrollToEnd();Pump340();Capture340(shell,pictures,"InstanceLaunchAdvancedBottom");}
        Click340(exp,"保存当前版本高级选项");Pump340();
        Check340.That(Texts340(w.UI<StackPanel>("GameFocus")).Contains("已保存当前版本的窗口标题、显示与启动参数。")&&Library.SettingsFor(sandbox,p.id).windowTitle=="测试标题","advanced options save feedback appears and persists");
        int totalMem,availMem;Engine.MemoryInfo(out totalMem,out availMem);
        Check340.That(totalMem>0&&availMem>=0&&availMem<=totalMem,"system memory totals are available for the memory hint");
        string previousAgentHome=Environment.GetEnvironmentVariable("STARPOST_AGENT_HOME");Environment.SetEnvironmentVariable("STARPOST_AGENT_HOME",Path.Combine(sandbox,"agent"));
        var titleAgentArg=Engine.TitleAgentArgument("Starpost 测试窗口");
        string titleB64=Convert.ToBase64String(Encoding.UTF8.GetBytes("Starpost 测试窗口"));
        Check340.That(titleAgentArg.StartsWith("-javaagent:")&&titleAgentArg.EndsWith("="+titleB64),"window title agent argument carries UTF-8 base64 title");
        string titleJar=titleAgentArg.Substring(11,titleAgentArg.Length-11-titleB64.Length-1);
        Check340.That(File.Exists(titleJar)&&new FileInfo(titleJar).Length>100000,"embedded title agent jar is extracted for launch");
        Type planType=typeof(Engine).GetNestedType("Plan",System.Reflection.BindingFlags.NonPublic);
        Check340.That(planType!=null,"engine launch plan type is present");
        var planFlags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic;
        object plainPlan=Activator.CreateInstance(planType,planFlags,null,new object[]{sandbox,"1.19.2",false},null);
        ((List<string>)planType.GetField("ExtraJvm",planFlags).GetValue(plainPlan)).Add("-Dfoo=bar");
        var vmMethod=typeof(Engine).GetMethod("VM",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic);
        var plainVm=(List<string>)vmMethod.Invoke(null,new object[]{plainPlan});
        Check340.That(!plainVm.Any(x=>x.StartsWith("-javaagent:")),"no title agent is attached when no custom title is set");
        object titlePlan=Activator.CreateInstance(planType,planFlags,null,new object[]{sandbox,"1.19.2",false},null);
        planType.GetField("WindowTitle",planFlags).SetValue(titlePlan,"测试窗口");
        ((List<string>)planType.GetField("ExtraJvm",planFlags).GetValue(titlePlan)).Add("-Dfoo=bar");
        var titledVm=(List<string>)vmMethod.Invoke(null,new object[]{titlePlan});
        int agentIndex=titledVm.FindIndex(x=>x.StartsWith("-javaagent:"));int extraIndex=titledVm.IndexOf("-Dfoo=bar");
        Check340.That(agentIndex>=0&&extraIndex>agentIndex,"title agent is placed before user JVM arguments");
        Check340.That(Engine.ResolveServer("","play.example.com:25565","26.4.1")=="play.example.com:25565"&&Engine.ResolveServer("direct.example.com","auto.example.com","1.19.4")=="direct.example.com","auto-join resolves the configured server while an explicit address wins");
        bool oldAutoRejected=false;try{Engine.ResolveServer("","play.example.com","1.19.4");}catch(InvalidDataException){oldAutoRejected=true;}
        Check340.That(oldAutoRejected,"auto-join is rejected for versions below 1.20");
        var profileTitle=afterMemory.Clone();profileTitle.windowTitle=new string('W',64);Library.Validate(profileTitle);
        bool longTitleRejected=false;profileTitle.windowTitle=new string('W',65);try{Library.Validate(profileTitle);}catch(InvalidDataException){longTitleRejected=true;}
        Check340.That(longTitleRejected,"window titles longer than 64 characters are rejected");
        var newer=afterMemory.Clone();newer.mc="26.4.1";newer.loader="";newer.external="";newer.autoJoinServer="play.example.com:25565";Library.Validate(newer);
        bool badJoinRejected=false;newer.autoJoinServer="bad host";try{Library.Validate(newer);}catch(InvalidDataException){badJoinRejected=true;}
        Check340.That(badJoinRejected,"invalid auto-join server is rejected");
        bool oldJoinRejected=false;var oldJoin=afterMemory.Clone();oldJoin.autoJoinServer="play.example.com";try{Library.Validate(oldJoin);}catch(InvalidDataException){oldJoinRejected=true;}
        Check340.That(oldJoinRejected,"auto-join profile field is rejected below 1.20");
        Environment.SetEnvironmentVariable("STARPOST_AGENT_HOME",previousAgentHome);
        w.prefs.loginModes.Clear();w.prefs.authMode=null;w.SavePreferences();
        w.packState.Detail=null;w.packState.Page=null;w.packState.Versions=null;w.downloadSection="game";
        w.prefs.authMode=null;w.Navigate(7);
    }

    static void Pump340(){
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
    }
    static void Capture340(Grid shell,string folder,string label){
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();Pump340();
        var bmp=new RenderTargetBitmap(1240,760,96,96,PixelFormats.Pbgra32);bmp.Render(shell);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var dest=File.Create(IO.Combine(folder,label+".png")))png.Save(dest);
    }
    static void Gather340(DependencyObject node,StringBuilder sb){
        if(node==null)return;
        var text=node as TextBlock;if(text!=null)sb.AppendLine(text.Text??"");
        var input=node as TextBox;if(input!=null){sb.AppendLine(input.Text??"");return;}
        var button=node as Button;if(button!=null){var label=button.Content as string;if(label!=null)sb.AppendLine(label);}
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)Gather340(child,sb);return;}
        var border=node as Border;if(border!=null){if(border.Child!=null)Gather340(border.Child,sb);return;}
        var content=node as ContentControl;if(content!=null){var str=content.Content as string;if(str!=null)sb.Append(str).Append('\n');var child=content.Content as DependencyObject;if(child!=null)Gather340(child,sb);return;}
        var decorator=node as Decorator;if(decorator!=null&&decorator.Child!=null)Gather340(decorator.Child,sb);
    }
    static string Texts340(UIElement root){
        var sb=new StringBuilder();Gather340(root,sb);return sb.ToString();
    }
    static Button Button340(DependencyObject node,string label){
        if(node==null)return null;
        var button=node as Button;if(button!=null&&(button.Content as string)==label)return button;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=Button340(child,label);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return Button340(border.Child,label);
        var content=node as ContentControl;if(content!=null)return Button340(content.Content as DependencyObject,label);
        var decorator=node as Decorator;if(decorator!=null)return Button340(decorator.Child,label);
        return null;
    }
    static ComboBox Combo340(DependencyObject node,string item){
        if(node==null)return null;
        var cb=node as ComboBox;if(cb!=null&&cb.Items.Cast<object>().Any(x=>x as string==item))return cb;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=Combo340(child,item);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return Combo340(border.Child,item);
        var content=node as ContentControl;if(content!=null)return Combo340(content.Content as DependencyObject,item);
        var decorator=node as Decorator;if(decorator!=null)return Combo340(decorator.Child,item);
        return null;
    }
    static ScrollViewer Scroll340(DependencyObject node){
        var sv=node as ScrollViewer;if(sv!=null&&sv.ScrollableHeight>0)return sv;
        foreach(var raw in LogicalTreeHelper.GetChildren(node)){var child=raw as DependencyObject;if(child==null)continue;var hit=Scroll340(child);if(hit!=null)return hit;}
        return null;
    }
    static Slider Slider340(DependencyObject node){
        if(node==null)return null;var slider=node as Slider;if(slider!=null)return slider;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=Slider340(child);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return Slider340(border.Child);
        var content=node as ContentControl;if(content!=null)return Slider340(content.Content as DependencyObject);
        var decorator=node as Decorator;if(decorator!=null)return Slider340(decorator.Child);return null;
    }
    static Expander Expander340(DependencyObject node){
        if(node==null)return null;var exp=node as Expander;if(exp!=null)return exp;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=Expander340(child);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return Expander340(border.Child);
        var content=node as ContentControl;if(content!=null)return Expander340(content.Content as DependencyObject);
        var decorator=node as Decorator;if(decorator!=null)return Expander340(decorator.Child);return null;
    }
    static TextBox TextBox340(DependencyObject node,string text){
        if(node==null)return null;var box=node as TextBox;if(box!=null&&box.Text==text)return box;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=TextBox340(child,text);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return TextBox340(border.Child,text);
        var content=node as ContentControl;if(content!=null)return TextBox340(content.Content as DependencyObject,text);
        var decorator=node as Decorator;if(decorator!=null)return TextBox340(decorator.Child,text);return null;
    }
    static void Click340(DependencyObject owner,string label){
        var button=Button340(owner,label);if(button==null)throw new Exception("missing button: "+label);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump340();
    }
    static string PageText340(MainWindow w){
        return Texts340(w.UI<StackPanel>("PageHeaderHost"))+"\n"+Texts340(w.Body);
    }
    static string Dialog340(MainWindow w){
        var dlg=w.Dialog;return Texts340(dlg)+"\n"+Texts340(w.UI<StackPanel>("DialogFooter"));
    }
    static void ClickDialog340(MainWindow w,string label){
        Click340(w.UI<StackPanel>("DialogFooter"),label);
    }
    static List<Button> Buttons340(DependencyObject node,string label){
        var found=new List<Button>();CollectButtons340(node,label,found);return found;
    }
    static void CollectButtons340(DependencyObject node,string label,List<Button> found){
        if(node==null)return;
        var button=node as Button;if(button!=null&&(button.Content as string)==label)found.Add(button);
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)CollectButtons340(child,label,found);return;}
        var border=node as Border;if(border!=null){CollectButtons340(border.Child,label,found);return;}
        var content=node as ContentControl;if(content!=null){CollectButtons340(content.Content as DependencyObject,label,found);return;}
        var decorator=node as Decorator;if(decorator!=null)CollectButtons340(decorator.Child,label,found);
    }
    static string Chain340(DependencyObject node){var b=new StringBuilder();while(node!=null){var el=node as UIElement;b.Append(node.GetType().Name).Append(":").Append(el!=null?el.Visibility.ToString():"?").Append(" < ");var fe=node as FrameworkElement;node=fe!=null?fe.Parent as DependencyObject:null;}return b.ToString();}
    static bool Visible340(DependencyObject node){
        while(node!=null){
            if(node is Window)break;
            var element=node as UIElement;if(element!=null&&element.Visibility!=Visibility.Visible)return false;
            var child=node as FrameworkElement;if(child==null)break;node=child.Parent as DependencyObject;
        }
        return true;
    }
    static string Page340(MainWindow w,string label,string folder,params string[] expected){
        Capture340(w.view,folder,label);string all=PageText340(w);
        Check340.That(!all.Contains("游戏库")&&!all.Contains("实例"),label+" copy uses current wording");
        foreach(var text in expected)Check340.That(all.Contains(text),label+" shows "+text);
        return all;
    }
    public static void Test340(string file,string root,string pictures){
        Test343(file,root,pictures);
        Grid shell;using(var f=File.OpenRead(file))shell=(Grid)XamlReader.Load(f);
        var w=new MainWindow(shell,root);
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();
        w.ConfigureNew(null,false,null);
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();Pump340();
        var fields=w.Dialog.Children.OfType<ComboBox>().ToArray();
        var name=w.Dialog.Children.OfType<TextBox>().First();
        string text=name.Text;string suffix=text.Length>=4?text.Substring(text.Length-4):"";
        Check340.That(text=="26.4.1-"+suffix&&suffix.Length==4&&text.Length==11,"proposed title");
        fields[1].SelectedIndex=1;Pump340();
        Check340.That(name.Text=="26.4.1-Fabric-0.20.1-"+suffix,"loader selection");
        fields[0].SelectedItem="1.21.1";Pump340();
        Check340.That(name.Text=="1.21.1-Fabric-0.20.1-"+suffix,"version selection");
        fields[2].ApplyTemplate();
        var editor=fields[2].Template.FindName("PART_EditableTextBox",fields[2]) as TextBox;
        editor.Text="0.16.14";Pump340();
        Check340.That(name.Text=="1.21.1-Fabric-0.16.14-"+suffix,"manual loader version");
        Capture340(shell,pictures,"Create");
        name.Text="自己的游戏";fields[1].SelectedIndex=3;fields[0].SelectedItem="26.4.1";Pump340();
        Check340.That(name.Text=="自己的游戏","manual name preserved");
        var record=new GameProfile{id=Guid.NewGuid().ToString("N"),schema=1,mc="1.21.1",loader="0.16.14",name="自定义",memo="森林"};
        Check340.That(MatchesInstance(record,"1.21 fabric")&&MatchesInstance(record,"森林")&&!MatchesInstance(record,"1.20.1"),"instance filter");
        w.Dismiss();Library.Create(root,record,null,(s,i)=>{},CancellationToken.None);
        w.SetProfile(record.id,false);Capture340(shell,pictures,"Shelf");
        w.EditIdentity(record);Capture340(shell,pictures,"Details");w.Dismiss();
        w.UI<TextBox>("ShelfQuery").Text="1.20.6";Pump340();
        Check340.That(!w.UI<StackPanel>("Shelf").Children.OfType<Button>().Any(),"empty filtered list");
        w.ClearShelfQuery();Pump340();
        Check340.That(w.UI<StackPanel>("Shelf").Children.OfType<Button>().Count()==1,"cleared filter");
        w.Navigate(8);
        Page340(w,"Download",pictures,"下载","在线发现","本地导入","游戏与加载器","整合包","模组","游戏与加载器","原版游戏与加载器","选择版本并新建");
        Click340(w.Body,"整合包");
        Page340(w,"DownloadPacks",pictures,"整合包","目标：新建独立整合包版本","先筛选版本与加载器，再选择要查看的整合包","搜索","重置筛选","正在获取 Modrinth 整合包列表");
        Click340(w.Body,"模组");
        Page340(w,"DownloadModsPage",pictures,"目标：选择已安装的版本","为指定版本浏览并添加模组","选择目标版本并浏览","新建带加载器的版本");
        Click340(w.Body,"选择目标版本并浏览");
        string picker=Dialog340(w);
        Check340.That(picker.Contains("选择版本")&&picker.Contains("选择要添加模组的版本"),"download mod target starts from an existing version or a new one");
        Capture340(shell,pictures,"DownloadMods");
        ClickDialog340(w,"取消");
        w.Navigate(2);
        string settings=Page340(w,"Settings",pictures,"设置","按类别调整下载、启动、外观与本机数据。当前值直接显示；修改后在本页反馈。","下载与网络","游戏与启动","外观与行为","安装与更新","本机数据","关于");
        Check340.That(!settings.Contains("社区账号"),"settings no longer hosts community account entry");
        Check340.That(Button340(w.Body,"账户")==null,"settings sidebar has no account group");
        Click340(w.Body,"关于");
        Check340.That(Texts340(w.Body).Contains("关于群星驿站")&&Texts340(w.Body).Contains("打开关于"),"settings about group reaches the About page");
        Capture340(shell,pictures,"SettingsBottom");
        Click340(w.Body,"打开关于");
        Page340(w,"About",pictures,"关于","群星驿站","驿站社区","群星足迹","使用说明");
        Click340(w.Body,"查看使用说明");
        Page340(w,"GuideFromAbout",pictures,"使用说明","返回关于","确认游戏版本","同步整合包","开始游戏");
        Click340(w.Body,"返回关于");
        Check340.That(Texts340(w.Body).Contains("驿站社区"),"guide returns to about");
        Click340(w.Body,"社区账号");
        Page340(w,"CommunityAccount",pictures,"社区账号","Thsown 社区账号独立于游戏账号。","登录状态");
        Check340.That(!Texts340(w.Body).Contains("微软登录"),"community account excludes game sign-in");
        w.Social();Pump340();
        Page340(w,"Community",pictures,"驿站社区","Thsown 网站账号","群星足迹","使用说明");
        Click340(w.Body,"打开手札");
        Page340(w,"Footprints",pictures,"群星足迹","旅行手札","使用说明","记一笔");
        Check340.That(!Texts340(w.Body).Contains("未能打开手札"),"handbook opens from about and community");
        Click340(w.Body,"使用说明");
        Page340(w,"Guide",pictures,"使用说明","返回社区");
        Click340(w.Body,"返回社区");
        Check340.That(Texts340(w.Body).Contains("驿站社区"),"guide returns to community");
        w.Navigate(6);
        Page340(w,"GameAccount",pictures,"账户","管理微软正版、离线角色与第三方认证账户；启动时按所选方式核验。","微软正版","离线角色","第三方账户","当前选择","正版启动器接力");
        w.Navigate(3);
        Page340(w,"Servers",pictures,"多人联机","管理服务器地址与清单来源；同步前先预览，确认后才改动版本。","添加服务器","导入本地 JSON 清单","服务器列表与版本内容分开保存");
        w.Navigate(2);Click340(w.Body,"外观与行为");
        Check340.That(Texts340(w.Body).Contains("登录 Windows 后打开主窗口")&&Texts340(w.Body).Contains("界面语言"),"language entry is in behavior settings");
        var lang=Combo340(w.Body,"English");
        Check340.That(lang!=null,"language selector is a dropdown listing supported languages");
        lang.SelectedIndex=1;Pump340();
        string shellEn=Texts340(w.UI<Grid>("Header"));
        Check340.That(shellEn.Contains("Play")&&shellEn.Contains("Download")&&shellEn.Contains("Multiplayer")&&shellEn.Contains("Settings")&&shellEn.Contains("Tasks"),"English shell labels");
        Check340.That(!shellEn.Contains("开始游戏")&&!shellEn.Contains("多人联机")&&!shellEn.Contains("设置"),"English shell replaces Chinese labels");
        string settingsEn=Texts340(w.Body);
        Check340.That(settingsEn.Contains("Interface language")&&settingsEn.Contains("Theme")&&settingsEn.Contains("Accent")&&!settingsEn.Contains("界面语言")&&!settingsEn.Contains("语言与外观"),"English settings labels");
        Capture340(shell,pictures,"SettingsEnglish");
        var rawName=new GameProfile{id=Guid.NewGuid().ToString("N"),schema=1,mc="26.4.1",loader="",name="设置",memo="当前"};
        Library.Create(root,rawName,null,(s,i)=>{},CancellationToken.None);
        w.Navigate(7);w.SetProfile(rawName.id,false);Pump340();
        string rawFocus=Texts340(w.UI<StackPanel>("GameFocus"));
        string rawNorm=rawFocus.Replace("\r\n","\n");
        Check340.That(rawNorm.Contains("\n设置\n")&&rawNorm.Contains("\n当前\n")&&!rawNorm.Contains("\nSettings\n")&&!rawNorm.Contains("\nCurrent\n"),"English keeps version name and memo untouched");
        w.prefs.defaultHeapMiB=6144;w.RuntimeOptions(record);
        var heapBoxes=w.Dialog.Children.OfType<TextBox>().ToArray();
        Check340.That(heapBoxes.Length>=2&&heapBoxes[1].Text=="6144","runtime dialog starts from global default memory");
        heapBoxes[1].Text="bad";Pump340();ClickDialog340(w,"Save");
        Check340.That(Dialog340(w).Contains("Enter an integer from 1024 to 32768."),"English runtime validation message is localized");
        w.prefs.defaultHeapMiB=0;w.Dismiss();
        w.Navigate(8);Click340(w.Body,"Game and loader");string downloadEn=PageText340(w);
        Check340.That(downloadEn.Contains("Download")&&downloadEn.Contains("Discover resources online or import local files.")&&downloadEn.Contains("Game and loader")&&downloadEn.Contains("Goal: create a separate version")&&downloadEn.Contains("Game version and loader")&&downloadEn.Contains("Select version and create"),"English download page\n"+downloadEn);
        Check340.That(!downloadEn.Contains("原版游戏")&&!downloadEn.Contains("下载"),"English download page replaces Chinese copy");
        Capture340(shell,pictures,"DownloadEnglish");
        w.Navigate(3);string serversEn=PageText340(w);
        Check340.That(serversEn.Contains("Multiplayer")&&serversEn.Contains("Manage server addresses and manifest sources. Preview before syncing; the version changes only after confirmation.")&&serversEn.Contains("Add server")&&serversEn.Contains("Import local JSON manifest"),"English multiplayer page\n"+serversEn);
        Check340.That(!serversEn.Contains("多人联机")&&!serversEn.Contains("添加服务器"),"English multiplayer page replaces Chinese copy");
        w.Navigate(6);string accountsEn=PageText340(w);
        Check340.That(accountsEn.Contains("Account")&&accountsEn.Contains("Manage Microsoft, offline, and third-party accounts; each is verified according to the selected sign-in method at launch.")&&accountsEn.Contains("Microsoft account")&&accountsEn.Contains("Offline profiles")&&accountsEn.Contains("Third-party account")&&accountsEn.Contains("Current selection")&&accountsEn.Contains("Official launcher handoff")&&accountsEn.Contains("Used by 1 version"),"English accounts page");
        w.Navigate(2);Click340(w.Body,"Appearance & behavior");Pump340();
        var langZh=Combo340(w.Body,"简体中文");if(langZh==null)langZh=Combo340(w.Body,"Simplified Chinese");
        Check340.That(langZh!=null,"language dropdown remains reachable in English");langZh.SelectedIndex=0;Pump340();
        string shellZh=Texts340(w.UI<Grid>("Header"));
        Check340.That(shellZh.Contains("开始游戏")&&shellZh.Contains("多人联机")&&shellZh.Contains("设置"),"Chinese shell restored");
        Check340.That(Texts340(w.Body).Contains("语言与外观")&&Texts340(w.Body).Contains("Interface language")==false,"Chinese settings restored");
        string[,] categories=new string[,]{{"下载与网络","SettingsDownload"},{"游戏与启动","SettingsLaunch"},{"外观与行为","SettingsBehavior"},{"安装与更新","SettingsUpdate"},{"本机数据","SettingsData"},{"关于","SettingsAbout"}};
        for(int i=0;i<categories.GetLength(0);i++){
            Click340(w.Body,categories[i,0]);string panel=Texts340(w.Body);
            Check340.That(panel.Length>60,"settings category renders: "+categories[i,0]);
            Capture340(shell,pictures,categories[i,1]);
        }
        w.Navigate(2);w.ShowTasks();Pump340();
        var taskPanel=w.UI<Grid>("TaskPanelHost");
        Check340.That(taskPanel.Visibility==Visibility.Visible&&Texts340(taskPanel).Contains("任务中心")&&Texts340(taskPanel).Contains("清除已完成"),"task center opens as a non-modal drawer");
        Capture340(shell,pictures,"Tasks");
        Check340.That(Buttons340(taskPanel,"关闭").Count>=1,"task drawer exposes its own close button");
        w.ShowTasks();Pump340();
        Check340.That(taskPanel.Visibility!=Visibility.Visible,"task drawer toggles closed");
        w.RuntimeOptions(record);
        Check340.That(Texts340(w.Dialog).Contains("JVM 参数模板")&&w.Dialog.Children.OfType<CheckBox>().Any(b=>(b.Content as string)=="全屏启动"),"runtime options expose JVM and window controls");
        Capture340(shell,pictures,"RuntimeOptions");
        w.Dismiss();
        w.WorldDialog(record);
        Check340.That(Texts340(w.Dialog).Contains("世界")&&Texts340(w.Dialog).Contains("备份"),"world backup dialog opens");
        Capture340(shell,pictures,"WorldBackup");
        w.Dismiss();
        w.AddThirdPartyDialog(record,"");
        Check340.That(Texts340(w.Dialog).Contains("第三方")&&Texts340(w.Dialog).Contains("认证服务器"),"third-party account dialog opens");
        Capture340(shell,pictures,"ThirdParty");
        w.Dismiss();
        w.Close();
    }
}
static class Check340 {
    static int n;
    static CancellationToken ct=CancellationToken.None;
    internal static void That(bool condition,string what){
        if(!condition)throw new Exception(what);n++;Console.WriteLine("PASS "+what);
    }
    static void Reject(Action run,string what){
        try{run();}catch(InvalidDataException){That(true,what);return;}
        throw new Exception(what+" unexpectedly accepted");
    }
    static void Put(string dir,string file,string value){
        string p=Path.Combine(dir,file);Directory.CreateDirectory(Path.GetDirectoryName(p));File.WriteAllText(p,value);
    }
    static string NewId(){return Guid.NewGuid().ToString("N");}
    static string Icon(){
        var em=new PngBitmapEncoder();
        em.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2,2,96,96,PixelFormats.Bgra32,null,new byte[16],8)));
        using(var f=new MemoryStream()){em.Save(f);return Convert.ToBase64String(f.ToArray());}
    }
    [STAThread]public static int Main(string[] args){
        try{
            new Application();var baseDir=args[0];
            var root=Path.Combine(baseDir,"StarpostLocalFiles330");Directory.CreateDirectory(root);
            MainWindow.Test340(args[1],root,args[2]);
            string source=Path.Combine(baseDir,"fixture",".minecraft","versions","星际冒险");
            var opts="renderDistance:9\nsoundCategory_music:0.7\nkey_key.forward:key.keyboard.w\nlastServer:do-not-copy.invalid\nunknownText:fixture\n";
            var meta=@"{""id"":""星际冒险"",""inheritsFrom"":""1.21.1"",""libraries"":[{""name"":""net.fabricmc:fabric-loader:0.16.14""}],""arguments"":{""game"":[""--fixture""]}}";
            Put(source,"星际冒险.json",meta);Put(source,"options.txt",opts);
            Put(source,"saves/本地演示/level.dat","empty fixture");Put(source,"saves/本地演示/region/r.0.0.mca","region");
            Put(source,"config/simple.toml","value=1");Put(source,"config/account.json","ignored");
            var no=Importer.Inspect(source,false,false,ct);
            That(no.Minecraft=="1.21.1"&&no.Loader=="0.16.14"&&no.Name=="星际冒险","named versions directory");
            That(no.Source.Files.Count==1&&no.Source.Files.ContainsKey("config/simple.toml"),"default no options, saves or launcher material");
            var yes=Importer.Inspect(source,true,true,ct);
            var g=new GameProfile{schema=1,id=NewId(),mc=yes.Minecraft,name=yes.Name,loader=yes.Loader};
            Library.Create(root,g,yes,(s,v)=>{},ct);
            string game=Library.Game(root,g);
            string imported=File.ReadAllText(Path.Combine(game,"options.txt"));
            That(imported=="renderDistance:9\nsoundCategory_music:0.7\nkey_key.forward:key.keyboard.w\n","only selected display, sound and keys");
            That(File.Exists(Path.Combine(game,"saves/本地演示/level.dat"))&&File.Exists(Path.Combine(game,"saves/本地演示/region/r.0.0.mca")),"opt-in save copied");
            That(File.ReadAllText(Path.Combine(source,"options.txt"))==opts&&File.ReadAllText(Path.Combine(source,"星际冒险.json"))==meta,"source files unchanged");
            var copy=g.Clone();copy.id=NewId();
            Reject(()=>Library.Create(root,copy,null,(s,v)=>{},ct),"duplicate title");
            var icon=Icon();
            Library.EditDetails(root,g,"夜色","森林",true,icon);
            var edited=Library.SettingsFor(root,g.id);
            That(edited.name=="夜色"&&edited.memo=="森林"&&Library.Game(root,edited)==game&&Convert.ToBase64String(Library.ReadIcon(root,edited))==icon,"custom text and PNG, stable folder");
            Library.Change(root,edited,edited.name,true);
            That(Library.SuggestTitle(Library.Titles(root),"夜色")!="夜色","archive names included");
            var zip=Path.Combine(baseDir,"sample.zip");
            using(var zf=ZipFile.Open(zip,ZipArchiveMode.Create)){
                var parent=Path.Combine(baseDir,"fixture");
                foreach(var file in Directory.GetFiles(parent,"*",SearchOption.AllDirectories))
                    zf.CreateEntryFromFile(file,file.Substring(parent.Length+1).Replace('\\','/'));
            }
            var z=Importer.Inspect(zip,true,true,ct);
            That(z.Minecraft==yes.Minecraft&&z.Loader==yes.Loader&&z.Source.Files.Count==yes.Source.Files.Count,"ZIP with versions layout");
            var zdir=Path.Combine(baseDir,"z");Directory.CreateDirectory(zdir);Importer.Copy(z,zdir,null,ct);
            That(imported==File.ReadAllText(Path.Combine(zdir,"options.txt")),"ZIP settings filtered");
            Put(source,"options.txt","gamma:0.23\n");
            var outdir=Path.Combine(baseDir,"change");Directory.CreateDirectory(outdir);
            Reject(()=>Importer.Copy(yes,outdir,null,ct),"changed original blocked");
            var version=Path.Combine(baseDir,"versions","Forge");
            Put(version,"Forge.json",@"{""id"":""custom"",""libraries"":[{""name"":""net.minecraftforge:forge:1.20.1-47.4.0""}]}");
            Reject(()=>Importer.Inspect(version,false,false,ct),"metadata alone rejected");
            Put(version,"options.txt","gamma:0.36\n");
            var forge=Importer.Inspect(version,false,true,ct);
            That(forge.Minecraft=="1.20.1"&&forge.ExternalLoader=="Forge 47.4.0","Forge version");
            Put(version,"Forge.json",@"{""inheritsFrom"":""1.21.1"",""libraries"":[{""name"":""net.neoforged:neoforge:21.1.113""}]}");
            var neo=Importer.Inspect(version,false,true,ct);
            That(neo.Minecraft=="1.21.1"&&neo.ExternalLoader=="NeoForge 21.1.113","NeoForge version");
            Put(version,"Forge.json",@"{""id"":""1.20.1"",""type"":""release"",""mainClass"":""net.minecraft.client.main.Main""}");
            var vanilla=Importer.Inspect(version,false,true,ct);
            That(vanilla.Minecraft=="1.20.1"&&vanilla.Loader=="","explicit vanilla release");
            Put(version,"Forge.json",@"{""id"":""1.20.1-guess""}");
            var unclear=Importer.Inspect(version,false,true,ct);
            That(unclear.Minecraft==null&&unclear.Loader==null,"no guessing from directory name");
            var unchanged=Importer.Inspect(version,false,true,ct);
            Put(version,"Forge.json",meta);
            var metadataDir=Path.Combine(baseDir,"changed-version");Directory.CreateDirectory(metadataDir);
            Reject(()=>Importer.Copy(unchanged,metadataDir,null,ct),"version changed since preview");
            var entry=new ServerEntry{id=NewId(),name="联机",address=""};
            var pack=new ServerPack{Minecraft="26.4.1",Loader="",Digest="vanilla",Count=0,Items=new PackItem[0]};
            using(var tx=Library.StageServer(root,entry,pack,baseDir,null,false,ct)){tx.Committed=true;}
            var first=Library.ForServer(root,entry.id,pack.Minecraft,pack.Loader);
            string original=Library.Game(root,first);
            Library.EditDetails(root,first,"玩家的名字","备注",true,icon);
            first=Library.ForServer(root,entry.id,pack.Minecraft,pack.Loader);
            entry.name="新服名";
            using(var tx=Library.StageServer(root,entry,pack,baseDir,first,false,ct)){tx.Committed=true;}
            var last=Library.ForServer(root,entry.id,pack.Minecraft,pack.Loader);
            That(first.id==last.id&&last.name=="玩家的名字"&&last.memo=="备注"&&first.thumbnail==last.thumbnail&&original==Library.Game(root,last),"server resync keeps player identity");
            Console.WriteLine("Total "+n);return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
}