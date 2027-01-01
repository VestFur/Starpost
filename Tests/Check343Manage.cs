using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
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
        preview=false;view=shell;Content=shell;distribution=new Distribution();
        prefs=new Preferences{folder=sandbox,servers=new List<ServerEntry>(),bundled=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="Bundled Demo",address="",version="",source=""},standalone=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="Standalone Demo",address="",version="",source=""}};
        tab=7;Width=1240;Height=760;ConnectLibrary();
    }
    static void PumpMgt(){var f=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>f.Continue=false));Dispatcher.PushFrame(f);}
    static void GatherMgt(DependencyObject node,StringBuilder sb){
        if(node==null)return;var text=node as TextBlock;if(text!=null)sb.AppendLine(text.Text??"");var button=node as Button;if(button!=null&&button.Content is string)sb.AppendLine((string)button.Content);
        var panel=node as Panel;if(panel!=null){foreach(UIElement c in panel.Children)GatherMgt(c,sb);return;}var border=node as Border;if(border!=null){GatherMgt(border.Child,sb);return;}var content=node as ContentControl;if(content!=null){GatherMgt(content.Content as DependencyObject,sb);return;}var decorator=node as Decorator;if(decorator!=null)GatherMgt(decorator.Child,sb);
    }
    static string TextsMgt(DependencyObject n){var sb=new StringBuilder();GatherMgt(n,sb);return sb.ToString();}
    static Button ButtonMgt(DependencyObject n,string label){
        if(n==null)return null;var b=n as Button;if(b!=null&&(b.Content as string)==label)return b;var p=n as Panel;if(p!=null){foreach(UIElement c in p.Children){var h=ButtonMgt(c,label);if(h!=null)return h;}return null;}var bd=n as Border;if(bd!=null)return ButtonMgt(bd.Child,label);var cc=n as ContentControl;if(cc!=null)return ButtonMgt(cc.Content as DependencyObject,label);var d=n as Decorator;if(d!=null)return ButtonMgt(d.Child,label);return null;
    }
    static void ChildrenMgt(DependencyObject n,List<DependencyObject> all){
        if(n==null)return;all.Add(n);var p=n as Panel;if(p!=null){foreach(UIElement c in p.Children)ChildrenMgt(c,all);return;}var b=n as Border;if(b!=null){ChildrenMgt(b.Child,all);return;}var cc=n as ContentControl;if(cc!=null){ChildrenMgt(cc.Content as DependencyObject,all);return;}var d=n as Decorator;if(d!=null)ChildrenMgt(d.Child,all);
    }
    static List<T> CollectMgt<T>(DependencyObject n) where T:DependencyObject{var all=new List<DependencyObject>();ChildrenMgt(n,all);return all.OfType<T>().ToList();}
    static Button RowButtonMgt(UIElement root,string title,string label){
        Grid best=null;int bestLen=Int32.MaxValue;foreach(Grid g in CollectMgt<Grid>(root)){string text=TextsMgt(g);if(text.IndexOf(title,StringComparison.Ordinal)<0)continue;if(ButtonMgt(g,label)==null)continue;if(text.Length<bestLen){best=g;bestLen=text.Length;}}return best==null?null:ButtonMgt(best,label);
    }
    static void ClickRowMgt(UIElement root,string title,string label){var b=RowButtonMgt(root,title,label);if(b==null)throw new Exception("missing row button: "+title+" / "+label);b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));PumpMgt();}
    static void ClickMgt(DependencyObject owner,string label){var b=ButtonMgt(owner,label);if(b==null)throw new Exception("missing button: "+label);b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));PumpMgt();}
    static TextBox TextBoxMgt(DependencyObject n){return CollectMgt<TextBox>(n).FirstOrDefault();}
    static TextBlock DetailMgt(UIElement root,string filename){return CollectMgt<TextBlock>(root).FirstOrDefault(t=>t.Text!=null&&t.Text.StartsWith("文件：",StringComparison.Ordinal)&&t.Text.Contains(filename));}
    static void PutModMgt(string path,string entry,string content){
        using(var fs=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))using(var zip=new ZipArchive(fs,ZipArchiveMode.Create)){var e=zip.CreateEntry(entry);using(var s=new StreamWriter(e.Open(),new UTF8Encoding(false)))s.Write(content);}
    }
    static readonly string[] mgtPass=new string[64];
    static int mgtCount=0;
    static void AssertMgt(bool ok,string what){if(!ok)throw new Exception("ASSERT "+what);mgtCount++;Console.WriteLine("PASS "+what);}
    static void ShotMgt(Grid shell,string folder,string label){
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();PumpMgt();shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();
        var bmp=new RenderTargetBitmap(1240,760,96,96,PixelFormats.Pbgra32);bmp.Render(shell);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));using(var dest=File.Create(IO.Combine(folder,label+".png")))png.Save(dest);
    }
    static string MgtProps(string root){return "";}
    public static int RunManage(string shellFile,string root,string pictures){
        Grid shell;using(var stream=File.OpenRead(shellFile))shell=(Grid)XamlReader.Load(stream);
        var w=new MainWindow(shell,root);w.preview=false;I18n.Configure("zh");
        var p=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="Manage Demo",memo="Initial memo",category="",favorite=false,mc="1.21.1",loader="0.16.14",external=""};
        var locked=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="Locked Demo",memo="Server fixture",mc="1.21.1",loader="0.16.14",external="",serverId="0123456789abcdef0123456789abcdef"};
        var vanilla=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="Vanilla Demo",memo="Vanilla fixture",mc="1.21.1",loader="",external=""};
        Library.Create(root,p,null,(a,b)=>{},CancellationToken.None);Library.Create(root,locked,null,(a,b)=>{},CancellationToken.None);Library.Create(root,vanilla,null,(a,b)=>{},CancellationToken.None);
        string mods=Library.Content(root,p,true);
        PutModMgt(IO.Combine(mods,"alpha-core.jar.disabled"),"fabric.mod.json","{\"schemaVersion\":1,\"id\":\"alpha\",\"version\":\"1.2.3\",\"name\":\"Alpha Magic\",\"description\":\"Alchemy cauldron helper\",\"depends\":{\"libdep\":\"*\"}}");
        PutModMgt(IO.Combine(mods,"beta.jar"),"fabric.mod.json","{\"schemaVersion\":1,\"id\":\"beta\",\"version\":\"2.0.0\",\"name\":\"Beta Widget\",\"description\":\"Map helper\"}");
        PutModMgt(IO.Combine(mods,"gamma.jar.disabled"),"fabric.mod.json","{\"schemaVersion\":1,\"id\":\"gamma\",\"version\":\"3.1.4\",\"name\":\"Gamma Tool\",\"description\":\"Storage overlay\"}");
        PutModMgt(IO.Combine(mods,"copy-beta.jar.disabled"),"fabric.mod.json","{\"schemaVersion\":1,\"id\":\"beta\",\"version\":\"9.9.9\",\"name\":\"Beta Duplicate\",\"description\":\"Duplicate map\"}");
        PutModMgt(IO.Combine(mods,"forge-only.jar.disabled"),"META-INF/mods.toml","modLoader=\"javafml\"\nloaderVersion=\"[1,)\"\n[[mods]]\nmodId=\"forgeonly\"\nversion=\"1.0.0\"\ndisplayName=\"Forge Only\"\ndescription=\"Forge fixture\"\n");
        PutModMgt(IO.Combine(Library.Content(root,locked,true),"locked.jar"),"fabric.mod.json","{\"schemaVersion\":1,\"id\":\"locked\",\"version\":\"1.0.0\",\"name\":\"Locked Widget\",\"description\":\"Server fixture\"}");
        w.prefs.libraryId=p.id;w.manageId=p.id;w.manageProProfile="";w.manageProTab="overview";w.Navigate(7);
        var focus=w.UI<StackPanel>("GameFocus");
        AssertMgt(TextsMgt(focus).Contains("Manage Demo")&&TextsMgt(focus).Contains("概览")&&TextsMgt(focus).Contains("当前版本的身份、状态与常用入口。"),"overview shows version title and purpose");
        AssertMgt(TextsMgt(focus).Contains("分类：未分类")&&TextsMgt(focus).Contains("收藏：否"),"overview shows category and favorite state");
        AssertMgt(ButtonMgt(focus,"编辑名称、描述、图标与分类")!=null&&ButtonMgt(focus,"打开版本目录")!=null,"overview exposes edit and version folder actions");
        AssertMgt(TextsMgt(focus).Contains("常用入口")&&TextsMgt(focus).Contains("管理存档")&&TextsMgt(focus).Contains("管理模组")&&TextsMgt(focus).Contains("查看截图")&&TextsMgt(focus).Contains("打开版本目录"),"overview exposes four quick entries");
        ShotMgt(shell,pictures,"ManageOverview");
        var changed=p.Clone();changed.name="Renamed Demo";changed.memo="Renamed memo";changed.category="冒险";changed.favorite=true;
        w.SaveInstanceChange(p,changed,"已保存。");
        focus=w.UI<StackPanel>("GameFocus");string over=TextsMgt(focus);
        AssertMgt(over.Contains("Renamed Demo")&&over.Contains("Renamed memo")&&over.Contains("分类：冒险")&&over.Contains("收藏：是"),"saved identity persists and overview refreshes name memo category favorite");
        p=changed;w.manageId=p.id;w.manageProNotice="";w.manageProTab="mods";w.RefreshUI();focus=w.UI<StackPanel>("GameFocus");string modText=TextsMgt(focus);
        AssertMgt(modText.Contains("模组管理   ·   共 5 项")&&modText.Contains("已启用 1   ·   已停用 4"),"mods page shows total enabled and disabled counts");
        AssertMgt(modText.Contains("已选 0 / 当前列表 5"),"mods page shows selected count and current list count");
        AssertMgt(ButtonMgt(focus,"添加本地模组")!=null&&ButtonMgt(focus,"在线查找模组")!=null&&ButtonMgt(focus,"打开模组目录")!=null,"mods page exposes add online and folder entries");
        AssertMgt(modText.Contains("Alpha Magic")&&modText.Contains("Beta Widget")&&modText.Contains("Gamma Tool")&&modText.Contains("Beta Duplicate")&&modText.Contains("Forge Only"),"mods page lists metadata from Fabric and Forge fixture jars");
        ShotMgt(shell,pictures,"ManageMods");
        var query=TextBoxMgt(focus);query.Text="Alchemy";PumpMgt();
        var qFocus=w.UI<StackPanel>("GameFocus");string qText=TextsMgt(qFocus);
        AssertMgt(qText.Contains("Alpha Magic")&&!qText.Contains("Beta Widget")&&!qText.Contains("Gamma Tool"),"search filters visible modules by description");
        AssertMgt(qText.Contains("已选 0 / 当前列表 1"),"filtered list count updates");
        TextBoxMgt(qFocus).Text="";PumpMgt();focus=w.UI<StackPanel>("GameFocus");
        AssertMgt(TextsMgt(focus).Contains("已选 0 / 当前列表 5"),"clearing search restores all rows");
        ClickMgt(focus,"全选当前");focus=w.UI<StackPanel>("GameFocus");
        AssertMgt(TextsMgt(focus).Contains("已选 5 / 当前列表 5")&&ButtonMgt(focus,"启用所选").IsEnabled,"select all marks visible selectable rows and enables batch actions");
        ClickMgt(focus,"清空选择");focus=w.UI<StackPanel>("GameFocus");
        AssertMgt(TextsMgt(focus).Contains("已选 0 / 当前列表 5")&&!ButtonMgt(focus,"启用所选").IsEnabled,"clear selection resets count and disables batch actions");
        ClickRowMgt(focus,"Alpha Magic","启用");focus=w.UI<StackPanel>("GameFocus");
        AssertMgt(File.Exists(IO.Combine(mods,"alpha-core.jar.disabled"))&&TextsMgt(focus).Contains("缺少前置或前置未启用：libdep"),"enabling missing dependency reports exact prerequisite and keeps file unchanged");
        ClickRowMgt(focus,"Forge Only","启用");focus=w.UI<StackPanel>("GameFocus");
        AssertMgt(File.Exists(IO.Combine(mods,"forge-only.jar.disabled"))&&TextsMgt(focus).Contains("文件与当前版本加载器不匹配"),"enabling mismatched loader reports explicit error and keeps file unchanged");
        ClickRowMgt(focus,"Beta Duplicate","启用");focus=w.UI<StackPanel>("GameFocus");
        AssertMgt(File.Exists(IO.Combine(mods,"copy-beta.jar.disabled"))&&TextsMgt(focus).Contains("同 ID 的模组已启用：Beta Widget"),"duplicate active mod id is rejected clearly");
        ClickRowMgt(focus,"Gamma Tool","启用");focus=w.UI<StackPanel>("GameFocus");
        AssertMgt(File.Exists(IO.Combine(mods,"gamma.jar"))&&!File.Exists(IO.Combine(mods,"gamma.jar.disabled"))&&TextsMgt(focus).Contains("已处理 1 项。"),"valid module enables and removes disabled suffix");
        AssertMgt(TextsMgt(focus).Contains("已启用 2   ·   已停用 3"),"status counts update after enable");
        var betaDetail=DetailMgt(focus,"beta.jar");
        AssertMgt(betaDetail!=null&&betaDetail.Visibility==Visibility.Collapsed,"module detail starts collapsed");
        ClickRowMgt(focus,"Beta Widget","详情");focus=w.UI<StackPanel>("GameFocus");betaDetail=DetailMgt(focus,"beta.jar");
        AssertMgt(betaDetail!=null&&betaDetail.Visibility==Visibility.Visible&&betaDetail.Text.Contains("标识：beta")&&betaDetail.Text.Contains("说明：Map helper"),"detail toggle exposes file id description and prerequisites");
        ClickRowMgt(focus,"Beta Widget","停用");focus=w.UI<StackPanel>("GameFocus");
        AssertMgt(File.Exists(IO.Combine(mods,"beta.jar.disabled"))&&!File.Exists(IO.Combine(mods,"beta.jar"))&&TextsMgt(focus).Contains("已处理 1 项。"),"valid module disables by appending disabled suffix");
        ClickRowMgt(focus,"Gamma Tool","移除");
        AssertMgt(TextsMgt(w.Dialog).Contains("移除 1 个模组？")&&TextsMgt(w.Dialog).Contains("Gamma Tool")&&TextsMgt(w.Dialog).Contains("removed 备份目录"),"remove opens confirmation naming module and backup behavior");
        AssertMgt(ButtonMgt(w.UI<StackPanel>("DialogFooter"),"取消")!=null&&ButtonMgt(w.UI<StackPanel>("DialogFooter"),"确认移除")!=null,"remove confirmation offers cancel and confirm");
        ClickMgt(w.UI<StackPanel>("DialogFooter"),"取消");
        AssertMgt(File.Exists(IO.Combine(mods,"gamma.jar"))&&!TextsMgt(w.UI<StackPanel>("GameFocus")).Contains("已处理 2 项。"),"cancel remove leaves module untouched and reports no additional removal");
        focus=w.UI<StackPanel>("GameFocus");ClickRowMgt(focus,"Gamma Tool","移除");ClickMgt(w.UI<StackPanel>("DialogFooter"),"确认移除");focus=w.UI<StackPanel>("GameFocus");
        string removedRoot=IO.Combine(Library.Folder(root,p.id),"removed");
        AssertMgt(!File.Exists(IO.Combine(mods,"gamma.jar"))&&Directory.Exists(removedRoot)&&Directory.GetFiles(removedRoot,"gamma.jar",SearchOption.AllDirectories).Length==1,"confirmed remove moves module into removed backup");
        AssertMgt(TextsMgt(focus).Contains("已处理 1 项。")&&TextsMgt(focus).Contains("模组管理   ·   共 4 项"),"confirmed remove refreshes counts and success notice");
        var vhost=new StackPanel();w.M350Mods(vanilla,vhost);
        AssertMgt(TextsMgt(vhost).Contains("此版本没有可用的模组加载器")&&TextsMgt(vhost).Contains("当前仅按原版方式启动")&&ButtonMgt(vhost,"选择加载器")!=null,"unsupported loader shows explanation and loader setup action");
        w.prefs.libraryId=locked.id;w.manageId=locked.id;w.manageProProfile="";w.RefreshUI();w.manageProTab="mods";w.RefreshUI();focus=w.UI<StackPanel>("GameFocus");
        AssertMgt(TextsMgt(focus).Contains("Locked Widget")&&ButtonMgt(focus,"清单管理")!=null&&ButtonMgt(focus,"启用")==null&&ButtonMgt(focus,"停用")==null&&ButtonMgt(focus,"移除")==null,"server-managed module hides enable disable remove controls and offers manifest management");
        var lockBoxes=CollectMgt<CheckBox>(focus);
        AssertMgt(lockBoxes.Count==1&&!lockBoxes[0].IsEnabled,"server-managed module checkbox is disabled");
        var mi=w.InspectModPro(locked,Library.Files(root,locked,true)[0]);
        AssertMgt(mi.Locked&&TextsMgt(focus).Contains("清单管理"),"server-managed flag is derived from local receipt guard");
        w.ApplyModsPro(locked,new List<ModInfoPro>{mi},"remove");focus=w.UI<StackPanel>("GameFocus");
        AssertMgt(TextsMgt(focus).Contains("由服务器清单管理")&&File.Exists(IO.Combine(Library.Content(root,locked,true),"locked.jar")),"managed module resists direct remove action and stays intact");
        ShotMgt(shell,pictures,"ManageLocked");
        w.prefs.libraryId=p.id;w.manageId=p.id;w.manageProProfile="";w.RefreshUI();w.manageProTab="export";w.RefreshUI();focus=w.UI<StackPanel>("GameFocus");
        string ex=TextsMgt(focus);
        AssertMgt(ex.Contains("导出")&&ex.Contains("另存版本副本")&&ex.Contains("只复制所选版本的导入记录文件")&&ex.Contains("服务器绑定、账号令牌与运行时不随副本复制")&&ex.Contains("不会上传或同步到其他位置"),"export page explains scope exclusions");
        AssertMgt(ButtonMgt(focus,"另存版本副本…")!=null&&ButtonMgt(focus,"返回概览")!=null,"export page exposes save-copy and back actions");
        AssertMgt(ButtonMgt(focus,"打开服务器清单")==null,"unbound instance does not show server manifest action");
        ShotMgt(shell,pictures,"ManageExport");
        return mgtCount;
    }
}
public static class Check343Manage {
    [STAThread]
    static int Main(string[] args){
        try{
            var app=new Application();SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            string root=args[0],repo=args[1],pictures=args[2];Directory.CreateDirectory(root);Directory.CreateDirectory(pictures);
            int n=MainWindow.RunManage(IO.Combine(repo,"UI/Shell.xaml"),root,pictures);Console.WriteLine("Manage Total "+n);return 0;
        }catch(Exception ex){
            Console.Error.WriteLine("FAIL "+ex.GetType().FullName+": "+ex.Message);for(var inner=ex.InnerException;inner!=null;inner=inner.InnerException)Console.Error.WriteLine("INNER "+inner.GetType().FullName+": "+inner.Message);Console.Error.WriteLine("STACK "+ex.StackTrace);return 1;
        }
    }
}
}
