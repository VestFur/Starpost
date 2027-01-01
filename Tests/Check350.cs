using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IO=System.IO.Path;

namespace Starpost {
sealed partial class MainWindow {
    MainWindow(Grid shell,string sandbox){
        preview=true;view=shell;Content=shell;distribution=new Distribution();
        prefs=new Preferences{folder=sandbox,servers=new List<ServerEntry>(),bundled=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="群星驿站 · 本群",address="",version="",source=""},standalone=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="旧优化示例",address="",version="",source=""},theme="dark",language="zh",accent="gold",loginModes=new Dictionary<string,string>()};
        tab=7;Width=1240;Height=760;ApplyAppearance();ConnectLibrary();
        On("PlayTab",()=>{manageId=null;Navigate(7);});On("DownloadTab",()=>{manageId=null;Navigate(8);});
        On("SettingsTab",()=>Navigate(2));On("ServerTab",()=>Navigate(3));On("Profile",()=>Navigate(6));On("Tasks",ShowTasks);
        UI<Button>("TaskPanelClose").Click+=(s,e)=>HideTasks350();
        if(GameRoot!=sandbox)throw new IOException("sandbox not selected");
    }
    static void Pump350(){var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);}
    static void Capture350(Grid shell,string folder,string label){
        Directory.CreateDirectory(folder);
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();Pump350();
        var bmp=new RenderTargetBitmap(1240,760,96,96,PixelFormats.Pbgra32);bmp.Render(shell);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var dest=File.Create(IO.Combine(folder,label+".png")))png.Save(dest);
    }
    static void Gather350(DependencyObject node,StringBuilder sb){
        if(node==null)return;
        var text=node as TextBlock;if(text!=null)sb.AppendLine(text.Text??"");
        var input=node as TextBox;if(input!=null){sb.AppendLine(input.Text??"");return;}
        var button=node as Button;if(button!=null){var label=button.Content as string;if(label!=null)sb.AppendLine(label);}
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)Gather350(child,sb);return;}
        var border=node as Border;if(border!=null){if(border.Child!=null)Gather350(border.Child,sb);return;}
        var headered=node as HeaderedContentControl;if(headered!=null&&headered.Header!=null){var hstr=headered.Header as string;if(hstr!=null)sb.AppendLine(hstr);else{var hchild=headered.Header as DependencyObject;if(hchild!=null)Gather350(hchild,sb);}}
        var content=node as ContentControl;if(content!=null){var str=content.Content as string;if(str!=null)sb.Append(str).Append('\n');var child=content.Content as DependencyObject;if(child!=null)Gather350(child,sb);return;}
        var decorator=node as Decorator;if(decorator!=null&&decorator.Child!=null)Gather350(decorator.Child,sb);
    }
    static string Texts350(DependencyObject root){var sb=new StringBuilder();Gather350(root,sb);return sb.ToString();}
    static Button Button350(DependencyObject node,string label){
        if(node==null)return null;var button=node as Button;if(button!=null&&(button.Content as string)==label)return button;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=Button350(child,label);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return Button350(border.Child,label);
        var content=node as ContentControl;if(content!=null)return Button350(content.Content as DependencyObject,label);
        var decorator=node as Decorator;if(decorator!=null)return Button350(decorator.Child,label);return null;
    }
    static ComboBox Combo350(DependencyObject node,string item){
        if(node==null)return null;var cb=node as ComboBox;if(cb!=null&&cb.Items.Cast<object>().Any(x=>(x as string)==item))return cb;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=Combo350(child,item);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return Combo350(border.Child,item);
        var content=node as ContentControl;if(content!=null)return Combo350(content.Content as DependencyObject,item);
        var decorator=node as Decorator;if(decorator!=null)return Combo350(decorator.Child,item);return null;
    }
    static Slider Slider350(DependencyObject node){
        if(node==null)return null;var slider=node as Slider;if(slider!=null)return slider;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=Slider350(child);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return Slider350(border.Child);
        var content=node as ContentControl;if(content!=null)return Slider350(content.Content as DependencyObject);
        var decorator=node as Decorator;if(decorator!=null)return Slider350(decorator.Child);return null;
    }
    static TextBox TextBox350(DependencyObject node,string text){
        if(node==null)return null;var box=node as TextBox;if(box!=null&&box.Text==text)return box;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=TextBox350(child,text);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return TextBox350(border.Child,text);
        var content=node as ContentControl;if(content!=null)return TextBox350(content.Content as DependencyObject,text);
        var decorator=node as Decorator;if(decorator!=null)return TextBox350(decorator.Child,text);return null;
    }
    static void Click350(DependencyObject owner,string label){
        var button=Button350(owner,label);if(button==null)throw new Exception("missing button: "+label);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump350();
    }
    static string PageText350(MainWindow w){return Texts350(w.UI<StackPanel>("PageHeaderHost"))+"\n"+Texts350(w.Body);}
    static string Dialog350(MainWindow w){var dlg=w.Dialog;return Texts350(dlg)+"\n"+Texts350(w.UI<StackPanel>("DialogFooter"));}
    static void ClickDialog350(MainWindow w,string label){Click350(w.UI<StackPanel>("DialogFooter"),label);}
    static List<Button> Buttons350(DependencyObject node,string label){var found=new List<Button>();CollectButtons350(node,label,found);return found;}
    static void CollectButtons350(DependencyObject node,string label,List<Button> found){
        if(node==null)return;var button=node as Button;if(button!=null&&(button.Content as string)==label)found.Add(button);
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)CollectButtons350(child,label,found);return;}
        var border=node as Border;if(border!=null){CollectButtons350(border.Child,label,found);return;}
        var content=node as ContentControl;if(content!=null){CollectButtons350(content.Content as DependencyObject,label,found);return;}
        var decorator=node as Decorator;if(decorator!=null)CollectButtons350(decorator.Child,label,found);
    }
    static List<T> Collect350<T>(DependencyObject node) where T:DependencyObject{
        var all=new List<T>();CollectAll350(node,all);return all;
    }
    static void CollectAll350<T>(DependencyObject node,List<T> found) where T:DependencyObject{
        if(node==null)return;var typed=node as T;if(typed!=null)found.Add(typed);
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)CollectAll350(child,found);return;}
        var border=node as Border;if(border!=null){CollectAll350(border.Child,found);return;}
        var content=node as ContentControl;if(content!=null){CollectAll350(content.Content as DependencyObject,found);return;}
        var decorator=node as Decorator;if(decorator!=null)CollectAll350(decorator.Child,found);
    }
    static bool Visible350(DependencyObject node){
        while(node!=null){if(node is Window)break;var element=node as UIElement;if(element!=null&&element.Visibility!=Visibility.Visible)return false;var child=node as FrameworkElement;if(child==null)break;node=child.Parent as DependencyObject;}return true;
    }
    static bool WaitIdle350(MainWindow w,int ms){
        var end=DateTime.Now.AddMilliseconds(ms);while(w.work!=null&&DateTime.Now<end){Pump350();Thread.Sleep(15);}Pump350();return w.work==null;
    }
    static void WaitDialog350(MainWindow w,string fragment,int ms){
        var end=DateTime.Now.AddMilliseconds(ms);while(DateTime.Now<end){if(Dialog350(w).Contains(fragment)){Pump350();return;}Pump350();Thread.Sleep(15);}if(Dialog350(w).Contains(fragment)){Pump350();return;}throw new Exception("dialog not shown: "+fragment);
    }
    static void SetLook350(MainWindow w,string language,string theme){w.prefs.language=language;w.prefs.theme=theme;w.prefs.accent="gold";w.ApplyPreferences();}
    static void ShotIf(MainWindow w,Grid shell,string folder,string lang,string theme,string page,string label){
        if(w.prefs.language!=lang||w.prefs.theme!=theme)SetLook350(w,lang,theme);
        if(page=="home"){w.manageId=null;w.SetProfile(w.prefs.libraryId,false);w.Navigate(7);}
        else if(page=="accounts"){w.manageId=null;w.accountNotice350="";w.Navigate(6);}
        else if(page=="manage"){w.manageId=w.prefs.libraryId;w.manageProProfile=w.manageId;w.manageProTab="launch";w.Navigate(7);}
        else if(page=="settings"){w.manageId=null;w.settingsSection="behavior";w.Navigate(2);}
        else if(page=="download"){w.manageId=null;w.downloadMode350="online";w.downloadSection="game";w.Navigate(8);}
        else if(page=="downloadlocal"){w.manageId=null;w.downloadMode350="local";w.Navigate(8);}
        else if(page=="servers"){w.manageId=null;w.serverFocus=null;w.Navigate(3);}
        Capture350(shell,folder,label);
    }
    static Border TaskCard350(MainWindow w,string id){
        var list=w.UI<StackPanel>("TaskList");
        foreach(var border in Collect350<Border>(list)){if(Texts350(border).Contains("编号 "+id))return border;}
        throw new Exception("missing task card "+id);
    }
    public static void Test350(string file,string root,string pictures){
        Grid shell;using(var f=File.OpenRead(file))shell=(Grid)XamlReader.Load(f);
        string sandbox=Path.Combine(root,"rev350");Directory.CreateDirectory(sandbox);
        var w=new MainWindow(shell,sandbox);w.preview=false;I18n.Configure("zh");
        var p=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="星耀版本",memo="主要整合",mc="1.21.1",loader="0.16.14",external="",category="测试",favorite=true};
        var other=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="纯净版本",memo="原版对照",mc="1.21.1",loader="",external="",category="",favorite=false};
        Library.Create(sandbox,p,null,(a,b)=>{},CancellationToken.None);Library.Create(sandbox,other,null,(a,b)=>{},CancellationToken.None);
        w.prefs.libraryId=p.id;w.manageId=null;w.SetProfile(p.id,false);
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();Pump350();
        // ---- Home ----
        var focus=w.UI<StackPanel>("GameFocus");string home=Texts350(focus);
        Check350.That(home.Contains("当前版本")&&home.Contains("星耀版本")&&home.Contains("尚未选择离线角色")&&home.Contains("离线角色")&&home.Contains("管理账户")&&Button350(focus,"安装游戏")!=null,"home shows compact account strip, offline mode, current version and install action");
        Check350.That(!home.Contains("身份与启动")&&Button350(focus,"身份与启动")==null&&Button350(focus,"保存当前配置")==null&&Button350(focus,"第三方账户")==null&&Button350(focus,"微软账户")==null&&Button350(focus,"离线角色")==null&&Button350(focus,"选用此角色")==null,"home removed the legacy identity card and role buttons");
        Check350.That(Button350(focus,"安装游戏").Style==(Style)w.view.Resources["Gold"],"home primary action uses the primary button style");
        Click350(focus,"管理账户");
        Check350.That(w.tab==6,"compact account strip opens the dedicated accounts page");
        string page=PageText350(w);
        Check350.That(page.Contains("账户")&&page.Contains("管理微软正版、离线角色与第三方认证账户；启动时按所选方式核验。")&&Button350(w.Body,"微软正版")!=null&&Button350(w.Body,"离线角色")!=null&&Button350(w.Body,"第三方账户")!=null,"accounts page exposes three identity tabs");
        Check350.That(page.Contains("当前选择")&&page.Contains("正版启动器接力")&&page.Contains("尚未添加离线角色")&&Button350(w.Body,"添加角色")!=null,"accounts page shows current selection summary and truthful empty offline state");
        Click350(w.Body,"微软正版");page=PageText350(w);
        Check350.That(page.Contains("微软登录尚未启用")&&page.Contains("当前发行渠道未配置微软登录，无法在此添加或核验微软正版账户。")&&page.Contains("此状态不会伪造登录成功")&&page.Contains("未启用")&&Button350(w.Body,"添加微软账户")==null,"unconfigured Microsoft tab states the limitation honestly without login controls");
        Click350(w.Body,"第三方账户");page=PageText350(w);
        Check350.That(page.Contains("第三方认证账户")&&page.Contains("authlib-injector")&&page.Contains("尚未添加第三方账户")&&Button350(w.Body,"添加账户")!=null,"third-party tab explains authlib-injector and offers account creation");
        Click350(w.Body,"离线角色");page=PageText350(w);
        Check350.That(page.Contains("离线角色")&&page.Contains("离线名称仅在本机使用，不验证账号归属。添加后可指定给当前版本。"),"offline tab explains local-only naming before any role exists");
        Click350(w.Body,"添加角色");
        string addDlg=Dialog350(w);
        Check350.That(addDlg.Contains("添加离线角色")&&addDlg.Contains("离线名称只保存在本机，不验证账号归属")&&Button350(w.UI<StackPanel>("DialogFooter"),"保存角色")!=null,"add offline role dialog explains local-only naming");
        var roleBox=w.Dialog.Children.OfType<TextBox>().First();roleBox.Text="Bad Name";ClickDialog350(w,"保存角色");
        Check350.That(Dialog350(w).Contains("请使用 1 至 16 位英文字母、数字或下划线。")&&Engine.LocalRoster.Read(Home).Names.Count==0,"invalid offline role is rejected in place");
        string globalBefore=w.prefs.authMode??"<null>";
        roleBox.Text="SkyPlayer";ClickDialog350(w,"保存角色");page=PageText350(w);
        Check350.That(page.Contains("已添加离线角色 SkyPlayer，可在当前版本中选用。")&&page.Contains("SkyPlayer")&&page.Contains("本机角色")&&page.Contains("尚未指定给版本")&&Button350(w.Body,"设为当前版本")!=null,"saved offline role appears on the accounts page without touching any version yet");
        Check350.That(page.Contains("离线角色按版本分别指定；切换角色只影响之后启动的版本，不会改写其他版本的选择。"),"offline page explains per-version assignment rules");
        Click350(w.Body,"设为当前版本");page=PageText350(w);
        var roster=Engine.LocalRoster.Read(Home);
        Check350.That(page.Contains("已为当前版本选用离线角色 SkyPlayer。")&&page.Contains("当前版本")&&page.Contains("用于 1 个版本")&&page.Contains("离线角色 · 星耀版本")&&page.Contains("SkyPlayer"),"roles apply to the selected version and the side summary reflects it");
        Check350.That(roster.Choice(p.id)=="SkyPlayer"&&w.prefs.loginModes[p.id]=="offline"&&w.InstanceLoginOverride(Library.SettingsFor(sandbox,p.id))=="offline","offline role is assigned to the current version only");
        Check350.That((w.prefs.authMode??"<null>")==globalBefore,"choosing an offline role leaves the global auth mode untouched");
        Check350.That(String.IsNullOrEmpty(roster.Choice(other.id))&&!w.prefs.loginModes.ContainsKey(other.id),"other versions keep no offline override");
        string savedOffline=File.ReadAllText(SettingsFile);
        Check350.That(savedOffline.Contains("\"loginModes\"")&&savedOffline.Contains(p.id)&&savedOffline.Contains("offline")&&!savedOffline.Contains("\"authMode\":\"offline\""),"per-version offline choice persists without writing a global offline auth mode");
        w.prefs.libraryId=other.id;w.accountTab350="offline";w.accountNotice350="";w.Navigate(6);page=PageText350(w);
        Check350.That(page.Contains("SkyPlayer")&&page.Contains("已保存")&&page.Contains("用于 1 个版本")&&Button350(w.Body,"设为当前版本")!=null,"switching versions on the accounts page shows the role is saved but not selected for this version");
        Click350(w.Body,"设为当前版本");roster=Engine.LocalRoster.Read(Home);
        Check350.That(roster.Choice(other.id)=="SkyPlayer"&&w.prefs.loginModes[other.id]=="offline"&&roster.Choice(p.id)=="SkyPlayer"&&w.prefs.loginModes[p.id]=="offline","per-version selections are stored independently");
        Check350.That((w.prefs.authMode??"<null>")==globalBefore,"selecting a role for a second version still leaves global auth untouched");
        Click350(w.Body,"返回开始页");
        w.prefs.libraryId=p.id;w.manageId=null;w.Navigate(7);focus=w.UI<StackPanel>("GameFocus");home=Texts350(focus);
        Check350.That(home.Contains("SkyPlayer")&&home.Contains("离线角色")&&Button350(focus,"管理账户")!=null,"home account strip reflects the chosen offline role");
        var ready=new StackPanel();w.RenderHomeFocus(ready,p,false,true,false,0);string readyText=Texts350(ready);var launchButton=Button350(ready,"启动游戏");
        Check350.That(readyText.Contains("SkyPlayer")&&readyText.Contains("离线角色")&&launchButton!=null&&Button350(ready,"选择离线角色")==null,"ready offline home keeps the role and surfaces launch");
        Check350.That(launchButton.MinWidth>=160&&launchButton.MinHeight>=44&&launchButton.FontSize>=15&&launchButton.FontWeight==FontWeights.SemiBold&&launchButton.Style==(Style)w.view.Resources["Gold"],"primary launch action is visually prominent on the ready home");
        var probe=p.Clone();probe.id=Guid.NewGuid().ToString("N");w.prefs.loginModes.Remove(probe.id);
        w.prefs.authMode="microsoft";var msFocus=new StackPanel();w.RenderHomeFocus(msFocus,probe,false,true,false,0);var ms=Button350(msFocus,"微软登录尚未启用");
        Check350.That(ms!=null&&!ms.IsEnabled&&Texts350(msFocus).Contains("微软账户")&&Texts350(msFocus).Contains("可切换离线角色或第三方账户，或使用正版启动器接力"),"Microsoft mode keeps an honest disabled state and next steps");
        w.prefs.authMode="thirdparty";var tpFocus=new StackPanel();w.RenderHomeFocus(tpFocus,probe,false,true,false,0);var tp=Button350(tpFocus,"添加第三方账户");
        Check350.That(tp!=null&&tp.IsEnabled&&tp.Style==(Style)w.view.Resources["Gold"],"third-party mode without accounts offers an enabled add action");
        w.prefs.authMode="";w.prefs.loginModes.Remove(p.id);w.prefs.loginModes.Remove(other.id);w.prefs.libraryId=p.id;w.manageId=null;w.SetProfile(p.id,false);
        // ---- Manage 350: five categories, three-state settings, scoped writes ----
        w.manageId=p.id;w.manageProProfile=p.id;w.manageProTab="overview";w.Navigate(7);
        focus=w.UI<StackPanel>("GameFocus");string mgr=Texts350(focus);
        Check350.That(mgr.Contains("概览")&&mgr.Contains("当前版本的身份、状态与常用入口。")&&mgr.Contains("常用入口")&&mgr.Contains("版本信息")&&Button350(focus,"编辑名称、描述、图标与分类")!=null&&Button350(focus,"复制目录路径")!=null,"manage overview shows identity, state and common entries");
        Check350.That(Button350(focus,"管理存档")!=null&&Button350(focus,"管理模组")!=null&&Button350(focus,"查看截图")!=null&&Button350(focus,"打开版本目录")!=null,"overview keeps the four common actions");
        Check350.That(Buttons350(focus,"概览").Count==1&&Buttons350(focus,"启动设置").Count==1&&Buttons350(focus,"模组").Count==1&&Buttons350(focus,"导出").Count==1&&Buttons350(focus,"版本数据").Count==1,"manage exposes exactly five left navigation categories");
        Click350(focus,"启动设置");focus=w.UI<StackPanel>("GameFocus");string launch=Texts350(focus);
        Check350.That(launch.Contains("启动设置")&&launch.Contains("仅作用于当前版本；不修改全局默认与其他版本。")&&launch.Contains("需要 Java 21 x64。当前实际环境：")&&launch.Contains("全局默认：")&&launch.Contains("游戏内存")&&launch.Contains("默认登录方式与自动进入服务器")&&launch.Contains("此版本的登录方式"),"launch page states current-version scope, Java, memory and login sections");
        Check350.That(Buttons350(focus,"跟随全局").Count==2&&Buttons350(focus,"自动选择").Count==1&&Buttons350(focus,"自动分配").Count==1&&Buttons350(focus,"自定义").Count==2,"launch page offers three-state Java and memory controls");
        GameProfile beforeP=Library.SettingsFor(sandbox,p.id),beforeO=Library.SettingsFor(sandbox,other.id);
        string globalJavaBefore2=w.prefs.defaultJava??"";
        // custom Java only reveals its editor until a real javaw.exe is selected
        var customsJava=Buttons350(focus,"自定义");customsJava[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump350();focus=w.UI<StackPanel>("GameFocus");
        Check350.That(Visible350(Button350(focus,"浏览 javaw.exe"))&&Texts350(focus).Contains("尚未选择 javaw.exe")&&Library.SettingsFor(sandbox,p.id).ResolvedJavaMode==beforeP.ResolvedJavaMode,"custom Java chip reveals the editor without writing a setting");
        Click350(focus,"自动选择");focus=w.UI<StackPanel>("GameFocus");GameProfile st=Library.SettingsFor(sandbox,p.id),ot=Library.SettingsFor(sandbox,other.id);
        Check350.That(st.ResolvedJavaMode=="auto"&&ot.ResolvedJavaMode==beforeO.ResolvedJavaMode&&(w.prefs.defaultJava??"")==globalJavaBefore2&&Texts350(focus).Contains("已改为自动选择适合此版本的 Java。"),"Java auto mode changes only the current version and keeps the global default");
        Click350(focus,"跟随全局");focus=w.UI<StackPanel>("GameFocus");
        Check350.That(Library.SettingsFor(sandbox,p.id).ResolvedJavaMode=="inherit"&&Library.SettingsFor(sandbox,other.id).ResolvedJavaMode==beforeO.ResolvedJavaMode,"Java inherit mode is restored for the current version only");
        // memory: entering custom mode alone must not write the disk
        var customsMem=Buttons350(focus,"自定义");customsMem[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump350();focus=w.UI<StackPanel>("GameFocus");
        var ramSlider=Slider350(focus);
        Check350.That(ramSlider!=null&&Visible350(ramSlider)&&ramSlider.Minimum==1024&&ramSlider.Maximum==32768,"memory custom mode reveals the 1024-32768 slider");
        Check350.That(Library.SettingsFor(sandbox,p.id).heapMiB==beforeP.heapMiB&&Library.SettingsFor(sandbox,p.id).memoryAuto==beforeP.memoryAuto,"opening custom memory does not persist anything yet");
        ramSlider.Value=9216;Pump350();focus=w.UI<StackPanel>("GameFocus");
        Check350.That(TextBox350(focus,"9216")!=null&&Library.SettingsFor(sandbox,p.id).heapMiB==beforeP.heapMiB,"moving the memory slider edits the field but does not persist until save");
        Click350(focus,"保存自定义内存");Pump350();focus=w.UI<StackPanel>("GameFocus");GameProfile stm=Library.SettingsFor(sandbox,p.id),otm=Library.SettingsFor(sandbox,other.id);
        Check350.That(Texts350(focus).Contains("已保存当前版本的自定义内存。")&&stm.heapMiB==9216&&!stm.memoryAuto&&Texts350(focus).Contains("9216"),"saving custom memory applies 9216 MiB to the current version");
        Check350.That(otm.heapMiB==beforeO.heapMiB&&otm.memoryAuto==beforeO.memoryAuto,"custom memory leaves other versions untouched");
        Check350.That((w.prefs.defaultHeapMiB<=0?3072:w.prefs.defaultHeapMiB)==(beforeP.heapMiB<=0?3072:beforeP.heapMiB),"custom memory does not replace the global default heap");
        int globalHeapBeforeModes=w.prefs.defaultHeapMiB;
        Click350(focus,"自动分配");focus=w.UI<StackPanel>("GameFocus");GameProfile sma=Library.SettingsFor(sandbox,p.id),oma=Library.SettingsFor(sandbox,other.id);
        Check350.That(sma.memoryAuto&&!oma.memoryAuto&&oma.heapMiB==beforeO.heapMiB&&w.prefs.defaultHeapMiB==globalHeapBeforeModes&&Texts350(focus).Contains("内存已改为自动分配。"),"memory auto mode changes only the current version and keeps other versions/global default");
        var followMem=Buttons350(focus,"跟随全局");Check350.That(followMem.Count==2,"both Java and memory expose a follow-global choice");
        followMem[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump350();focus=w.UI<StackPanel>("GameFocus");GameProfile smf=Library.SettingsFor(sandbox,p.id),omf=Library.SettingsFor(sandbox,other.id);
        Check350.That(!smf.memoryAuto&&smf.heapMiB==0&&!omf.memoryAuto&&omf.heapMiB==beforeO.heapMiB&&w.prefs.defaultHeapMiB==globalHeapBeforeModes&&Texts350(focus).Contains("内存已改为跟随全局。"),"memory inherit mode applies to the current version only and preserves global defaults");
        // advanced options stay scoped to the current version
        var exp=Collect350<Expander>(focus).FirstOrDefault();
        Check350.That(exp!=null&&!exp.IsExpanded&&Texts350(exp.Header as DependencyObject).Contains("高级选项 · 窗口标题、显示与启动参数"),"advanced options collapse by default and name their scope");
        exp.IsExpanded=true;Pump350();
        string adv=Texts350(exp);
        Check350.That(adv.Contains("版本隔离始终启用：每个版本使用独立的 game 目录，共享资源与运行时不会改变其他版本。")&&adv.Contains("游戏窗口标题（自定义信息）")&&adv.Contains("留空使用游戏默认标题；填写后，游戏窗口标题会被替换为这段文字。")&&adv.Contains("全屏启动")&&adv.Contains("保存当前版本高级选项")&&Button350(exp,"JVM 模板与完整选项")!=null,"expanded advanced options show window title, display and scoped save");
        Click350(exp,"保存当前版本高级选项");Pump350();focus=w.UI<StackPanel>("GameFocus");
        Check350.That(Texts350(focus).Contains("已保存当前版本的窗口标题、显示与启动参数。")&&Library.SettingsFor(sandbox,p.id).windowTitle=="","saving advanced options uses saved values without altering other versions");
        // login mode on the launch page is per-version
        var loginCombo=Combo350(focus,"第三方账户");
        Check350.That(loginCombo!=null,"launch page exposes the per-version login combo");
        loginCombo.SelectedIndex=2;Pump350();Pump350();focus=w.UI<StackPanel>("GameFocus");
        Check350.That(w.prefs.loginModes.ContainsKey(p.id)&&w.prefs.loginModes[p.id]=="thirdparty"&&w.InstanceLoginOverride(Library.SettingsFor(sandbox,p.id))=="thirdparty","launch login choice is stored for the current version");
        Check350.That(String.IsNullOrEmpty(w.prefs.authMode)&&!w.prefs.loginModes.ContainsKey(other.id),"launch login choice neither changes the global account mode nor other versions");
        // mods tab on the vanilla version: clear no-loader explanation, no bogus mod controls
        w.prefs.libraryId=other.id;w.manageId=other.id;w.manageProProfile=other.id;w.manageProTab="mods";w.RefreshShelf();
        focus=w.UI<StackPanel>("GameFocus");string mods=Texts350(focus);
        Check350.That(mods.Contains("模组、加载器与前置条件均按当前版本核对。")&&mods.Contains("此版本没有可用的模组加载器")&&mods.Contains("当前仅按原版方式启动，无法加载或检查模组。")&&mods.Contains("切换加载器可能影响现有存档与内容，请先备份。"),"vanilla mods tab explains why mods cannot load");
        Check350.That(Button350(focus,"选择加载器")!=null&&Button350(focus,"选择加载器").Style==(Style)w.view.Resources["Gold"],"vanilla mods tab offers an explicit loader selection entry");
        Click350(focus,"选择加载器");string loaderDlg=Dialog350(w);
        Check350.That(loaderDlg.Contains("选择模组加载器")&&loaderDlg.Contains("切换加载器会改变游戏加载方式")&&Button350(w.UI<StackPanel>("DialogFooter"),"取消")!=null&&Button350(w.UI<StackPanel>("DialogFooter"),"继续选择加载器")!=null,"loader selection dialog warns before changing the mod loading mode");
        ClickDialog350(w,"取消");
        Check350.That(!w.OverlayVisible&&Library.SettingsFor(sandbox,other.id).loader=="","cancelling loader selection keeps the vanilla version unchanged");
        // export and version data are separate groups with truthful descriptions
        w.prefs.libraryId=p.id;w.manageId=p.id;w.manageProProfile=p.id;w.manageProTab="export";w.RefreshShelf();
        focus=w.UI<StackPanel>("GameFocus");string expText=Texts350(focus);
        Check350.That(expText.Contains("导出")&&expText.Contains("另存副本只生成独立的新版本；不会上传或同步到其他位置。")&&expText.Contains("另存版本副本")&&expText.Contains("服务器绑定、账号令牌与运行时不随副本复制。")&&Button350(focus,"另存版本副本…")!=null&&Button350(focus,"返回概览")!=null,"export tab is grouped around an independent copy and states what is not copied");
        Check350.That(expText.Contains("副本预览")&&expText.Contains("若版本没有可复制的文件，预览会明确提示为空"),"export tab explains an empty copy preview before choosing a destination");
        Click350(focus,"版本数据");focus=w.UI<StackPanel>("GameFocus");string data=Texts350(focus);
        Check350.That(data.Contains("版本数据")&&data.Contains("以下操作只影响当前版本；文件维护前请关闭游戏并保留备份。")&&data.Contains("查看与定位")&&data.Contains("核对与维护")&&data.Contains("归档"),"version data groups location, maintenance and archive actions");
        Check350.That(Button350(focus,"打开版本目录")!=null&&Button350(focus,"存档与备份")!=null&&Button350(focus,"日志与诊断")!=null&&Button350(focus,"配置与设置文件")!=null&&Button350(focus,"内容中心")!=null,"version data location group exposes the expected entries");
        Check350.That(Button350(focus,"核对与修复")!=null&&Button350(focus,"复用本机资源")!=null&&Button350(focus,"正版启动器接力")!=null&&Button350(focus,"离线角色")!=null&&Button350(focus,"归档版本")!=null,"version data maintenance and archive groups expose their entries");
        // ---- Download: online discovery vs local import; target chosen before action ----
        w.manageId=null;w.downloadMode350="online";w.downloadSection="game";w.Navigate(8);string dl=PageText350(w);
        Check350.That(dl.Contains("下载")&&dl.Contains("在线发现资源，或导入本机文件；先确定目标版本，再核对内容与来源。")&&Button350(w.Body,"在线发现")!=null&&Button350(w.Body,"本地导入")!=null&&Button350(w.Body,"游戏与加载器")!=null&&Button350(w.Body,"整合包")!=null&&Button350(w.Body,"模组")!=null,"download page separates online discovery from local import and splits online by resource type");
        Check350.That(dl.Contains("目标：新建一个独立版本")&&dl.Contains("原版游戏与加载器")&&dl.Contains("先选游戏版本，再决定 Fabric、Forge、NeoForge 或 Quilt；只显示当前版本可核对的加载器与版本。")&&dl.Contains("创建前不自动下载文件。")&&Button350(w.Body,"选择版本并新建")!=null,"online game tab states the target version before any download");
        Click350(w.Body,"模组");dl=PageText350(w);
        Check350.That(dl.Contains("目标：选择已安装的版本")&&dl.Contains("为指定版本浏览并添加模组")&&dl.Contains("尚无合适版本时，可先新建带加载器的版本；下载前会列出前置、冲突与文件摘要。")&&Button350(w.Body,"选择目标版本并浏览")!=null&&Button350(w.Body,"新建带加载器的版本")!=null,"online mods tab requires a target version and explains prerequisite and conflict checks");
        Click350(w.Body,"选择目标版本并浏览");string targetDlg=Dialog350(w);
        Check350.That(targetDlg.Contains("选择版本")&&targetDlg.Contains("选择要添加模组的版本。操作前请退出该版本的游戏。")&&targetDlg.Contains("星耀版本")&&Button350(w.UI<StackPanel>("DialogFooter"),"取消")!=null,"mod target picker asks for a version before browsing mods");
        ClickDialog350(w,"取消");
        w.downloadMode350="online";w.downloadSection="game";w.Navigate(8);Click350(w.Body,"本地导入");dl=PageText350(w);
        Check350.That(dl.Contains("导入整合包、版本目录或模组文件")&&dl.Contains("核对版本、加载器与文件清单后再确认；仅复制受支持内容，保留原文件。整合包与模组可能包含可执行代码，请确认来源可信。")&&Button350(w.Body,"选择本机文件或目录")!=null,"local import explains verification and executable-content trust before choosing files");
        Check350.That(dl.Contains("向已有版本添加本机模组")&&dl.Contains("先确定目标版本与加载器，再把 JAR 添加到该版本；不会写入其他版本，也不会覆盖手动文件。")&&Button350(w.Body,"说明与前往版本管理")!=null,"local mod import requires a chosen target version first");
        Check350.That(dl.Contains("导入本地服务器清单 JSON")&&dl.Contains("只读取服务器地址与清单条目并加入「多人联机」的服务器列表；不会立即下载模组或改动任何版本。")&&Button350(w.Body,"选择清单 JSON")!=null,"local server manifest import states it changes no version content");
        Check350.That(dl.Contains("整合包导入与服务器清单导入用途不同：前者建立或更新版本内容，后者管理服务器条目与同步来源。")&&Button350(w.Body,"游戏与加载器")==null,"local import is separated from online sections and contrasts modpack vs server manifest imports");
        Click350(w.Body,"说明与前往版本管理");string localModDlg=Dialog350(w);
        Check350.That(localModDlg.Contains("导入本机模组")&&localModDlg.Contains("请先在版本管理中选择版本")&&localModDlg.Contains("「模组 → 添加本机文件」")&&localModDlg.Contains("文件会复制到该版本的独立目录，原文件保留。")&&Button350(w.UI<StackPanel>("DialogFooter"),"前往版本管理")!=null,"local mod explanation sends the user to the version's own mod page");
        ClickDialog350(w,"取消");
        // ---- Multiplayer: JSON manifest explanation, list/detail controls and SyncServer ----
        var srv=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="测试服务器",address="127.0.0.1:25565",version="1.21.1",source="",installed=null};
        w.prefs.servers.Add(srv);w.prefs.selected=null;w.prefs.standard=false;w.prefs.solo=false;w.serverFocus=null;w.Navigate(3);string servers=PageText350(w);
        Check350.That(servers.Contains("多人联机")&&servers.Contains("管理服务器地址与清单来源；同步前先预览，确认后才改动版本。")&&servers.Contains("导入本地 JSON 清单只添加或更新服务器条目，不会立即下载模组或改动版本。同步、更新与调整在服务器详情中单独核对。")&&Button350(w.UI<StackPanel>("PageHeaderHost"),"添加服务器")!=null&&Button350(w.UI<StackPanel>("PageHeaderHost"),"导入本地 JSON 清单")!=null,"multiplayer list explains JSON manifest import and keeps explicit add/import actions");
        Check350.That(servers.Contains("测试服务器")&&servers.Contains("127.0.0.1:25565")&&servers.Contains("当前使用")&&Button350(w.Body,"选择并查看")!=null&&Button350(w.Body,"查看详情")!=null,"multiplayer list shows address, active marker and view actions");
        Click350(w.Body,"选择并查看");Pump350();WaitIdle350(w,3000);Check350.That(w.prefs.selected==srv.id&&w.prefs.standard&&w.serverFocus==srv.id,"choosing a server selects it and opens its detail page");
        string details=PageText350(w);
        Check350.That(details.Contains("测试服务器")&&details.Contains("客户端整合包")&&details.Contains("原版 1.21.1")&&details.Contains("随服清单：同步时读取。服务器未提供清单时按原版同步。")&&Button350(w.UI<StackPanel>("PageHeaderHost"),"返回服务器列表")!=null&&Button350(w.UI<StackPanel>("PageHeaderHost"),"编辑服务器")!=null&&Button350(w.Body,"读取随服清单并同步")!=null,"server detail keeps manifest-aware sync, edit and back controls");
        Check350.That(details.Contains("更新与调整")&&details.Contains("先查看选择、下载、复用与移除的变更，再确认同步"),"vanilla server detail keeps the adjustment preview card and guidance");
        Click350(w.Body,"读取随服清单并同步");WaitDialog350(w,"同步原版到本机",8000);
        string syncDlg=Dialog350(w);
        Check350.That(syncDlg.Contains("请关闭游戏，同步期间勿启动本版本。个人存档和设置保留。")&&syncDlg.Contains("加入本版本「多人游戏」列表   ·   127.0.0.1:25565")&&Button350(w.UI<StackPanel>("DialogFooter"),"取消")!=null&&Button350(w.UI<StackPanel>("DialogFooter"),"游戏已关闭，继续")!=null,"SyncServer confirmation preserves the backup note and multiplayer address option");
        Check350.That(Collect350<CheckBox>(w.Dialog).Any(c=>!c.IsChecked.GetValueOrDefault()&&Texts350(c).Contains("加入本版本「多人游戏」列表   ·   127.0.0.1:25565")),"server address join option is an explicit checkbox, unchecked by default");
        ClickDialog350(w,"取消");bool idle=WaitIdle350(w,8000);Pump350();
        Check350.That(idle,"cancelling the sync confirmation finishes the task without leaving it running");
        Check350.That(!w.OverlayVisible&&w.prefs.servers.First(x=>x.id==srv.id).installed==null&&Library.ForServer(sandbox,srv.id,srv.version,"")==null,"cancelled SyncServer writes no version or server install state");
        Check350.That(w.taskLog.Count>0,"cancelled SyncServer still records a task entry");
        Check350.That(w.taskLog[0].Status=="已取消"&&w.taskLog[0].Detail=="已取消，可以重试","cancelling the sync confirmation records a cancelled task, not a completed one");
        // ---- Settings: six categories, save-failure rollback, slider does not save while dragging ----
        w.manageId=null;w.settingsQuery="";w.settingsSection="download";w.Navigate(2);string settingsText=Texts350(w.settingsHost);
        Check350.That(settingsText.Contains("来源与镜像")&&settingsText.Contains("下载渠道")&&settingsText.Contains("性能")&&settingsText.Contains("失败重试次数")&&settingsText.Contains("连接超时（秒）")&&settingsText.Contains("代理")&&settingsText.Contains("连通测试"),"download settings keep source, performance, proxy and connectivity groups");
        string[] catLabels={"下载与网络","游戏与启动","外观与行为","安装与更新","本机数据","关于"};
        string[] catChecks={"下载渠道","默认 Java（全局）","界面语言","版本与更新","游戏数据目录","关于群星驿站"};
        for(int ci=0;ci<catLabels.Length;ci++){
            Check350.That(Button350(w.Body,catLabels[ci])!=null,"settings navigation exposes category "+catLabels[ci]);
            Click350(w.Body,catLabels[ci]);string hostText=Texts350(w.settingsHost);
            Check350.That(hostText.Contains(catChecks[ci]),"settings category "+catLabels[ci]+" renders its own content");
        }
        Check350.That(Button350(w.Body,"账户")==null&&!Texts350(w.Body).Contains("游戏账户"),"settings has no legacy account category");
        Click350(w.Body,"游戏与启动");string launchSettings=Texts350(w.settingsHost);
        Check350.That(launchSettings.Contains("默认 Java（全局）")&&launchSettings.Contains("默认内存")&&launchSettings.Contains("默认 JVM 与游戏参数")&&launchSettings.Contains("单版本覆盖"),"launch settings separate global defaults from per-version overrides");
        Click350(w.Body,"安装与更新");string updateSettings=Texts350(w.settingsHost);
        Check350.That(updateSettings.Contains("当前启动器 3.5.0；安装程序 3.5.0。")&&updateSettings.Contains("手动检查更新"),"update settings report launcher and installer 3.5.0");
        Click350(w.Body,"外观与行为");
        // save failure: block the temporary settings file with a directory
        string diskBefore=File.ReadAllText(SettingsFile);string dirty=SettingsFile+".new";
        if(File.Exists(dirty))File.Delete(dirty);
        Directory.CreateDirectory(dirty);
        try{
            var themeCombo=Combo350(w.settingsHost,"浅色");
            Check350.That(themeCombo!=null,"behavior settings expose a light/dark theme selector");
            themeCombo.SelectedIndex=1;Pump350();
            Check350.That(w.prefs.theme=="dark","failed theme save rolls the in-memory preference back to dark");
            Check350.That(Texts350(w.settingsHost).Contains("未保存，已保留原设置，请检查启动器数据目录的写入权限。"),"failed theme save is reported in the settings page");
            Check350.That(File.ReadAllText(SettingsFile)==diskBefore,"failed theme save leaves the previous settings file intact");
        }finally{if(Directory.Exists(dirty))Directory.Delete(dirty,true);}
        var themeAfter=Combo350(w.settingsHost,"浅色");themeAfter.SelectedIndex=1;Pump350();
        Check350.That(w.prefs.theme=="light"&&Texts350(w.settingsHost).Contains("外观已应用")&&File.ReadAllText(SettingsFile).Contains("\"theme\":\"light\""),"after the write path recovers, switching the theme persists light");
        Combo350(w.settingsHost,"深色").SelectedIndex=0;Pump350();
        Check350.That(w.prefs.theme=="dark"&&File.ReadAllText(SettingsFile).Contains("\"theme\":\"dark\""),"theme can be switched back to dark and persisted");
        Click350(w.Body,"下载与网络");Pump350();
        int threadsBefore=w.prefs.downloadThreads;string diskBeforeSlider=File.ReadAllText(SettingsFile);int threadTarget=threadsBefore==9?11:9;
        var threadSlider=Slider350(w.settingsHost);
        Check350.That(threadSlider!=null&&threadSlider.Minimum==1&&threadSlider.Maximum==16,"download settings expose a 1-16 concurrency slider");
        threadSlider.Value=threadTarget;Pump350();string sliderHost=Texts350(w.settingsHost);
        Check350.That(sliderHost.Contains(threadTarget+" 个并发线程"),"dragging the concurrency slider updates the preview label");
        Check350.That(w.prefs.downloadThreads==threadsBefore&&File.ReadAllText(SettingsFile)==diskBeforeSlider,"dragging the slider does not save to disk or change the preference");
        Click350(w.settingsHost,"应用并发数");Pump350();
        Check350.That(w.prefs.downloadThreads==threadTarget&&File.ReadAllText(SettingsFile).Contains("\"downloadThreads\":"+threadTarget),"clicking apply persists the chosen concurrency");
        // ---- Tasks: non-modal drawer, real fields, unknowns, clear-completed only ----
        w.Dismiss();w.taskLog.Clear();DateTime now=DateTime.Now;bool retried=false;
        w.taskLog.AddRange(new[]{
            new TaskRecord{Id="T901",Title="下载资源",Status="进行中",Stage="下载模组",Started=now.AddSeconds(-12),Running=true,HasPercent=true,Percent=42,HasBytes=true,DoneBytes=5L*1048576,TotalBytes=10L*1048576,HasFiles=true,DoneFiles=3,TotalFiles=10},
            new TaskRecord{Id="T905",Title="准备同步服务器",Status="进行中",Stage="",Detail="",Started=now.AddSeconds(-3),Running=true},
            new TaskRecord{Id="T902",Title="校验文件",Status="已完成",Started=now.AddSeconds(-50),Finished=now.AddSeconds(-40),HasPercent=true,Percent=100},
            new TaskRecord{Id="T903",Title="同步服务器",Status="未完成",Detail="网络连接失败：示例错误",Started=now.AddSeconds(-80),Finished=now.AddSeconds(-70),Retry=delegate{retried=true;}},
            new TaskRecord{Id="T904",Title="准备同步服务器",Status="已取消",Detail="",Started=now.AddSeconds(-90),Finished=now.AddSeconds(-85)}
        });
        w.ShowTasks();Pump350();var taskHost=w.UI<Grid>("TaskPanelHost");
        Check350.That(taskHost.Visibility==Visibility.Visible,"ShowTasks opens the task drawer");
        string taskText=Texts350(taskHost);
        Check350.That(taskText.Contains("任务中心")&&taskText.Contains("显示本次运行期间的任务；缺少真实数据的字段标为未知。"),"task drawer explains that missing real data is shown as unknown");
        Check350.That(taskText.Contains("进行中 · 2")&&taskText.Contains("已完成 · 1")&&taskText.Contains("失败与取消 · 2"),"task drawer groups running, completed and failed/cancelled tasks");
        Check350.That(taskText.Contains("编号 T901")&&taskText.Contains("阶段：下载模组")&&taskText.Contains("总进度：42%")&&taskText.Contains("文件：3 / 10")&&taskText.Contains("数据量：5.0 MiB / 10.0 MiB"),"task cards show real progress, file counts and transferred bytes");
        string missing=Texts350(TaskCard350(w,"T905"));
        Check350.That(missing.Contains("阶段：未知")&&missing.Contains("总进度：未知")&&missing.Contains("文件：未知")&&missing.Contains("数据量：未知")&&missing.Contains("速度：未知")&&missing.Contains("剩余：未知"),"missing task fields render as unknown instead of invented values");
        var taskBars=Collect350<ProgressBar>(w.UI<StackPanel>("TaskList"));
        Check350.That(taskBars.Count==5&&taskBars[0].Value==42&&!taskBars[0].IsIndeterminate&&taskBars[1].IsIndeterminate&&taskBars[2].Value==100,"task progress bars reflect real percentages and indeterminate states");
        string failed=Texts350(TaskCard350(w,"T903"));
        Check350.That(failed.Contains("错误详情")&&failed.Contains("网络连接失败：示例错误")&&failed.Contains("复制错误详情")&&Button350(taskHost,"重试")!=null,"failed task card keeps error detail, copy and retry");
        w.UI<Button>("DownloadTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump350();
        Check350.That(w.tab==8&&w.UI<Grid>("TaskPanelHost").Visibility==Visibility.Visible,"the non-modal task drawer does not block top-bar navigation");
        w.UI<Button>("TaskPanelClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump350();
        Check350.That(w.UI<Grid>("TaskPanelHost").Visibility!=Visibility.Visible,"the task drawer close button hides it");
        w.ShowTasks();Pump350();
        Check350.That(w.UI<Grid>("TaskPanelHost").Visibility==Visibility.Visible&&Button350(taskHost,"清除已完成")!=null&&Button350(taskHost,"清除已完成").IsEnabled,"reopening tasks keeps the clear-completed action enabled");
        Click350(taskHost,"清除已完成");Pump350();
        Check350.That(w.taskLog.Count==4&&!w.taskLog.Any(x=>x.Id=="T902")&&w.taskLog.Any(x=>x.Id=="T901")&&w.taskLog.Any(x=>x.Id=="T905")&&w.taskLog.Any(x=>x.Id=="T903")&&w.taskLog.Any(x=>x.Id=="T904"),"clear completed removes only the completed record and keeps running/failed/cancelled records");
        Check350.That(taskHost.Visibility==Visibility.Visible&&Button350(taskHost,"清除已完成")!=null&&!Button350(taskHost,"清除已完成").IsEnabled,"clearing completed records leaves the drawer open and disables the action when none remain");
        Click350(taskHost,"重试");Pump350();
        Check350.That(retried&&taskHost.Visibility!=Visibility.Visible,"retrying a failed task closes the drawer and invokes the stored retry action");
        w.ShowTasks();Pump350();Capture350(shell,pictures,"350-Tasks-zh-dark");w.UI<Button>("TaskPanelClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump350();
        // ---- Theme x language screenshots of the 3.5.0 surfaces ----
        w.Dismiss();w.prefs.libraryId=p.id;w.manageId=null;w.serverFocus=null;w.accountTab350="";w.accountNotice350="";w.downloadMode350="online";w.settingsQuery="";Pump350();
        string[] langs={"zh","en"};string[] themes={"dark","light"};string[] pages={"home","accounts","manage","settings","download","downloadlocal","servers"};
        foreach(string lang in langs)foreach(string theme in themes)foreach(string pageName in pages)ShotIf(w,shell,pictures,lang,theme,pageName,"350-"+pageName+"-"+lang+"-"+theme);
        SetLook350(w,"en","dark");w.ShowTasks();Pump350();
        string taskEnglish=Texts350(taskHost);
        Check350.That(taskEnglish.Contains("Task center")&&taskEnglish.Contains("In progress · 2")&&taskEnglish.Contains("Failed and canceled · 2")&&taskEnglish.Contains("Preparing to sync server")&&taskEnglish.Contains("Clear finished"),"English task drawer translates groups, summaries and actions on first open");
        Capture350(shell,pictures,"350-tasks-en-dark");w.UI<Button>("TaskPanelClose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump350();
        Console.WriteLine("SCREENSHOTS "+pictures);
    }
}
static class Check350 {
    static int n;
    internal static void That(bool condition,string what){if(!condition)throw new Exception("ASSERT "+what);n++;Console.WriteLine("PASS "+what);}
    [STAThread] public static int Main(string[] args){
        try{
            var app=new Application();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            app.DispatcherUnhandledException+=delegate(object s,DispatcherUnhandledExceptionEventArgs e){Console.Error.WriteLine("DISPATCHER-UNHANDLED "+e.Exception.GetType().FullName+" :: "+e.Exception.Message+"\n"+e.Exception.StackTrace);e.Handled=true;};
            AppDomain.CurrentDomain.UnhandledException+=delegate(object s,UnhandledExceptionEventArgs e){var ex=e.ExceptionObject as Exception;Console.Error.WriteLine("APP-UNHANDLED "+(ex!=null?ex.GetType().FullName:"?")+" :: "+(ex!=null?ex.Message:""));};
            TaskScheduler.UnobservedTaskException+=delegate(object s,UnobservedTaskExceptionEventArgs e){Console.Error.WriteLine("TASK-UNOBSERVED "+e.Exception.GetType().FullName+" :: "+e.Exception.Message);e.SetObserved();};
            var baseDir=args[0];var root=IO.Combine(baseDir,"StarpostLocalFiles330");Directory.CreateDirectory(root);
            MainWindow.Test350(args[1],root,args[2]);
            Console.WriteLine("Total "+n);return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
}