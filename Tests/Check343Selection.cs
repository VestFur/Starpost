using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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
    static void PumpSel(){
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
    }
    static void GatherSel(DependencyObject node,StringBuilder sb){
        if(node==null)return;
        var text=node as TextBlock;if(text!=null)sb.AppendLine(text.Text??"");
        var button=node as Button;if(button!=null){var label=button.Content as string;if(label!=null)sb.AppendLine(label);}
        var check=node as CheckBox;if(check!=null){var label=check.Content as string;if(label!=null)sb.AppendLine(label);else{var inner=check.Content as TextBlock;if(inner!=null)sb.AppendLine(inner.Text??"");}}
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)GatherSel(child,sb);return;}
        var border=node as Border;if(border!=null){if(border.Child!=null)GatherSel(border.Child,sb);return;}
        var content=node as ContentControl;if(content!=null){var child=content.Content as DependencyObject;if(child!=null)GatherSel(child,sb);return;}
        var decorator=node as Decorator;if(decorator!=null&&decorator.Child!=null)GatherSel(decorator.Child,sb);
    }
    static string TextsSel(UIElement root){var sb=new StringBuilder();GatherSel(root,sb);return sb.ToString();}
    static Button ButtonSel(DependencyObject node,string label){
        if(node==null)return null;
        var button=node as Button;if(button!=null&&(button.Content as string)==label)return button;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=ButtonSel(child,label);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return ButtonSel(border.Child,label);
        var content=node as ContentControl;if(content!=null)return ButtonSel(content.Content as DependencyObject,label);
        var decorator=node as Decorator;if(decorator!=null)return ButtonSel(decorator.Child,label);
        return null;
    }
    static Button ButtonByTagSel(DependencyObject node,string tag){
        if(node==null)return null;
        var button=node as Button;if(button!=null&&button.Tag as string==tag)return button;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=ButtonByTagSel(child,tag);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return ButtonByTagSel(border.Child,tag);
        var content=node as ContentControl;if(content!=null)return ButtonByTagSel(content.Content as DependencyObject,tag);
        var decorator=node as Decorator;if(decorator!=null)return ButtonByTagSel(decorator.Child,tag);
        return null;
    }
    static TextBox TextBoxSel(DependencyObject node){
        if(node==null)return null;
        var box=node as TextBox;if(box!=null)return box;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=TextBoxSel(child);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return TextBoxSel(border.Child);
        var content=node as ContentControl;if(content!=null)return TextBoxSel(content.Content as DependencyObject);
        var decorator=node as Decorator;if(decorator!=null)return TextBoxSel(decorator.Child);
        return null;
    }
    static CheckBox CheckBoxSel(DependencyObject node,string text){
        if(node==null)return null;
        var check=node as CheckBox;
        if(check!=null){var label=check.Content as string;if(label==null){var inner=check.Content as TextBlock;if(inner!=null)label=inner.Text;}if(label!=null&&label.Contains(text))return check;}
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=CheckBoxSel(child,text);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return CheckBoxSel(border.Child,text);
        var content=node as ContentControl;if(content!=null)return CheckBoxSel(content.Content as DependencyObject,text);
        var decorator=node as Decorator;if(decorator!=null)return CheckBoxSel(decorator.Child,text);
        return null;
    }
    static void ClickSel(DependencyObject owner,string label){
        var button=ButtonSel(owner,label);if(button==null)throw new Exception("missing button: "+label);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));PumpSel();
    }
    static void ShotSel(Grid shell,string folder,string label){
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();PumpSel();
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();
        var bmp=new RenderTargetBitmap(1240,760,96,96,PixelFormats.Pbgra32);bmp.Render(shell);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var dest=File.Create(IO.Combine(folder,label+".png")))png.Save(dest);
    }
    internal static int selPasses=0;
    static void AssertSel(bool ok,string what){if(!ok)throw new Exception("ASSERT "+what);selPasses++;Console.WriteLine("PASS "+what);}
    static bool Throws<T>(Action action) where T:Exception{
        try{action();return false;}catch(T){return true;}
    }
    static int SelectedCount(ServerPack p){return p.Items.Count(x=>x.Selected);}
    static void TestSelection(string repo,string sandbox,string pictures){
        string station=IO.Combine(IO.Combine(repo,"client"),"station.json");
        var pack=ServerManifest.Load(station,CancellationToken.None);
        AssertSel(pack.Items.Length>=20&&pack.Items.Any(x=>x.Origin=="github"),"real station manifest loads with GitHub items");
        Grid shell;using(var f=File.OpenRead(IO.Combine(repo,"UI/Shell.xaml")))shell=(Grid)XamlReader.Load(f);
        var w=new MainWindow(shell,sandbox);
        var entry=new ServerEntry{id="0123456789abcdef0123456789abcdef",name="测试服",address="mc.example.org:25565",source=station,version="26.4.1",installed="26.4.1",loader="0.20.1",count=0};
        var choice=PlanChoice.Open(entry,pack,null);
        string directory=IO.Combine(sandbox,"server-fixture");Directory.CreateDirectory(directory);
        int baseSelected=SelectedCount(choice.Pack);
        var opt=choice.Pack.Items.Where(x=>!x.Required&&x.Side!="dependency").ToArray();
        AssertSel(opt.Length>0&&baseSelected>0,"plan starts with selectable and selected items");
        AssertSel(Throws<InvalidOperationException>(()=>choice.Toggle(choice.Pack.Items.First(x=>x.Required))),"required items reject toggle");
        var dep=choice.Pack.Items.FirstOrDefault(x=>x.Side=="dependency");
        if(dep!=null)AssertSel(Throws<InvalidOperationException>(()=>choice.Toggle(dep)),"dependency items reject toggle");
        var task=w.ChoosePlan(entry,choice,directory,CancellationToken.None);
        PumpSel();
        AssertSel(w.UI<Grid>("PlanOverlay").Visibility==Visibility.Visible,"plan overlay opens");
        ShotSel(shell,pictures,"SelectionPlan");
        var search=TextBoxSel(w.UI<StackPanel>("PlanHeader"));
        AssertSel(search!=null&&(string)search.Tag=="plan-search","plan exposes search field");
        string chosenName=opt[0].Name;
        search.Text=chosenName;PumpSel();PumpSel();
        AssertSel(SelectedCount(choice.Pack)==baseSelected,"typing search preserves selected count");
        AssertSel(TextsSel(w.UI<StackPanel>("PlanBody")).Contains(chosenName),"matching item stays visible after search");
        var fileTarget=opt.FirstOrDefault(x=>!String.IsNullOrEmpty(x.File));
        AssertSel(fileTarget!=null,"real manifest exposes an optional file name for search");
        search.Text=fileTarget.File;PumpSel();PumpSel();
        AssertSel(SelectedCount(choice.Pack)==baseSelected&&ButtonByTagSel(w.UI<StackPanel>("PlanBody"),fileTarget.Project)!=null,"search matches a mod file name and keeps selections");
        search=TextBoxSel(w.UI<StackPanel>("PlanHeader"));
        var withDep=choice.Pack.Items.FirstOrDefault(x=>x.Requires!=null&&x.Requires.Length>0&&x.Side!="dependency");
        AssertSel(withDep!=null,"real manifest exposes an optional item with a dependency");
        var depItem=choice.Pack.Items.FirstOrDefault(x=>withDep.Requires.Contains(x.Project));
        AssertSel(depItem!=null&&!String.IsNullOrEmpty(depItem.Name),"dependency resolves to named manifest item");
        search.Text=depItem.Name;PumpSel();PumpSel();
        var depBody=TextsSel(w.UI<StackPanel>("PlanBody"));
        AssertSel(SelectedCount(choice.Pack)==baseSelected&&depBody.Contains(withDep.Name)&&depBody.Contains(depItem.Name),"search matches dependency name on both dependent and provider rows");
        var header=w.UI<StackPanel>("PlanHeader");
        ClickSel(header,"可选");
        AssertSel(SelectedCount(choice.Pack)==baseSelected,"switching filter preserves selected count");
        search=TextBoxSel(w.UI<StackPanel>("PlanHeader"));search.Text="NO-SUCH-MOD-343";PumpSel();PumpSel();
        AssertSel(SelectedCount(choice.Pack)==baseSelected&&TextsSel(w.UI<StackPanel>("PlanBody")).Contains("当前搜索或筛选下没有项目"),"empty search keeps choices and explains empty state");
        ClickSel(w.UI<StackPanel>("PlanHeader"),"取消可选");
        AssertSel(SelectedCount(choice.Pack)==baseSelected,"deselect-all with empty filter changes nothing");
        search=TextBoxSel(w.UI<StackPanel>("PlanHeader"));search.Text="";PumpSel();PumpSel();
        var body=w.UI<StackPanel>("PlanBody");
        ShotSel(shell,pictures,"SelectionFilterOptional");
        var first=opt[0];var toggle=ButtonByTagSel(body,first.Project);
        AssertSel(toggle!=null,"optional row has project-tagged control");
        bool before=first.Selected;toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));PumpSel();
        AssertSel(choice.Pack.Items.First(x=>x.Project==first.Project).Selected!=before,"clicking an optional row toggles its choice");
        ClickSel(w.UI<StackPanel>("PlanBody").Children.Count>0?w.UI<StackPanel>("PlanHeader"):w.UI<StackPanel>("PlanHeader"),"恢复建议");
        AssertSel(SelectedCount(choice.Pack)==baseSelected,"restore recommendations returns to baseline count");
        var header2=w.UI<StackPanel>("PlanHeader");
        int selectedBeforeBulk=SelectedCount(choice.Pack);
        ClickSel(header2,"取消可选");
        for(int i=0;i<choice.Pack.Items.Length;i++){
            var x=choice.Pack.Items[i];
            if(x.Required)AssertSel(x.Selected,"bulk deselect keeps required item "+x.Project);
            else if(x.Side!="dependency")AssertSel(!x.Selected,"bulk deselect only clears optional "+x.Project);
        }
        ShotSel(shell,pictures,"SelectionBulkCleared");
        ClickSel(w.UI<StackPanel>("PlanHeader"),"恢复建议");
        AssertSel(SelectedCount(choice.Pack)==baseSelected,"recommendation restore returns all defaults");
        var beforeInvert=new Dictionary<string,bool>();foreach(var x in choice.Pack.Items)beforeInvert[x.Project]=x.Selected;
        ClickSel(w.UI<StackPanel>("PlanHeader"),"反选可选");
        var changedInvert=choice.Pack.Items.Where(x=>x.Selected!=beforeInvert[x.Project]).ToArray();
        AssertSel(changedInvert.Any(x=>!x.Required&&x.Side!="dependency")&&choice.Pack.Items.Where(x=>x.Required).All(x=>x.Selected),"invert optional flips optional choices and keeps required items");
        ClickSel(w.UI<StackPanel>("PlanHeader"),"恢复建议");
        ClickSel(w.UI<StackPanel>("PlanFooter"),"核对变更");
        var watch=Stopwatch.StartNew();
        while(CheckBoxSel(w.UI<StackPanel>("PlanFooter"),"游戏已关闭")==null&&watch.ElapsedMilliseconds<25000){PumpSel();Thread.Sleep(15);}
        var foot=w.UI<StackPanel>("PlanFooter");
        var closed=CheckBoxSel(foot,"游戏已关闭");
        AssertSel(closed!=null,"review screen reaches confirmation with real PreviewServer result; footer: "+TextsSel(foot));
        var confirm=ButtonSel(foot,"确认并同步")??ButtonSel(foot,"一键同步")??ButtonSel(foot,"备份并修复");
        AssertSel(confirm!=null&&!confirm.IsEnabled,"confirmation starts disabled before acknowledgement");
        var thirdBox=CheckBoxSel(foot,"已核对并信任");
        AssertSel(thirdBox!=null,"GitHub source asks for explicit trust acknowledgement");
        closed.IsChecked=true;PumpSel();
        AssertSel(!confirm.IsEnabled,"closing game alone is insufficient for third-party source");
        thirdBox.IsChecked=true;PumpSel();
        AssertSel(confirm.IsEnabled,"confirm unlocks only after trust and closed-game checks");
        ShotSel(shell,pictures,"SelectionReview");
        AssertSel(TextsSel(w.UI<StackPanel>("PlanBody")).Contains("变更概览")&&TextsSel(w.UI<StackPanel>("PlanBody")).Contains("同步目标")&&TextsSel(w.UI<StackPanel>("PlanBody")).Contains("需下载"),"review shows summary metrics and target context");
        string reviewText=TextsSel(w.UI<StackPanel>("PlanBody"));
        int zeroSizes=reviewText.Split(new string[]{"0 KiB"},StringSplitOptions.None).Length-1;
        AssertSel(reviewText.Contains("复用本机文件")&&reviewText.Contains("不再加载")&&zeroSizes>=2,"review shows reuse and removal file sizes beside counts");
        ClickSel(foot,"返回调整");
        var backBox=CheckBoxSel(w.UI<StackPanel>("PlanFooter"),"游戏已关闭");
        AssertSel(backBox==null&&SelectedCount(choice.Pack)==baseSelected,"returning to adjust keeps choices and leaves review state");
        ClickSel(w.UI<StackPanel>("PlanHeader"),"取消");
        while(!task.IsCompleted){PumpSel();Thread.Sleep(15);}
        AssertSel(task.Status==System.Threading.Tasks.TaskStatus.RanToCompletion&&!task.Result,"cancel resolves dialog without approval");
        AssertSel(Directory.GetFiles(directory,"*",SearchOption.AllDirectories).Length==0,"cancelled review writes no files into instance directory");
        AssertSel(w.UI<Grid>("PlanOverlay").Visibility!=Visibility.Visible,"cancel hides plan overlay");
    }
    public static int RunSelection(string shell,string repo,string sandbox,string pictures){
        TestSelection(repo,sandbox,pictures);return 0;
    }
}
public static class Check343Selection {
    public static void That(bool ok,string what){if(!ok)throw new Exception("ASSERT "+what);}
    [STAThread]
    static int Main(string[] args){
        try{
            var app=new Application();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            app.DispatcherUnhandledException+=(sender,ev)=>{Console.Error.WriteLine("DISPATCHER "+ev.Exception.GetType().FullName+": "+ev.Exception.Message);ev.Handled=true;};
            AppDomain.CurrentDomain.UnhandledException+=(sender,ev)=>{var ex=ev.ExceptionObject as Exception;Console.Error.WriteLine("UNHANDLED "+(ex==null?"unknown":ex.GetType().FullName+": "+ex.Message));};
            string sandbox=args[0];string repo=args[1];string pictures=args[2];
            Directory.CreateDirectory(sandbox);Directory.CreateDirectory(pictures);
            DocumentPathPass(args[3]);
            int code=MainWindow.RunSelection(IO.Combine(repo,"UI/Shell.xaml"),repo,sandbox,pictures);
            Console.WriteLine("Selection Total "+MainWindow.selPasses);
            return code;
        }catch(Exception ex){
            Console.Error.WriteLine("FAIL "+ex.GetType().FullName+": "+ex.Message);for(var inner=ex.InnerException;inner!=null;inner=inner.InnerException)Console.Error.WriteLine("INNER "+inner.GetType().FullName+": "+inner.Message);Console.Error.WriteLine("STACK "+ex.StackTrace);return 1;
        }
    }
    static void DocumentPathPass(string file){if(!File.Exists(file))throw new FileNotFoundException(file);}
}
}
