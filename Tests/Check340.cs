using System;
using System.Linq;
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
        Width=1240;Height=760;ConnectLibrary();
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
        var button=node as Button;if(button!=null){var label=button.Content as string;if(label!=null)sb.AppendLine(label);}
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)Gather340(child,sb);return;}
        var border=node as Border;if(border!=null){if(border.Child!=null)Gather340(border.Child,sb);return;}
        var content=node as ContentControl;if(content!=null){var child=content.Content as DependencyObject;if(child!=null)Gather340(child,sb);return;}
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
    static void Click340(DependencyObject owner,string label){
        var button=Button340(owner,label);if(button==null)throw new Exception("missing button: "+label);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump340();
    }
    static string Page340(MainWindow w,string label,string folder,params string[] expected){
        Capture340(w.view,folder,label);string all=Texts340(w.Body);
        Check340.That(!all.Contains("用户")&&!all.Contains("游戏库"),label+" copy uses current wording");
        foreach(var text in expected)Check340.That(all.Contains(text),label+" shows "+text);
        return all;
    }
    public static void Test340(string file,string root,string pictures){
        Grid shell;using(var f=File.OpenRead(file))shell=(Grid)XamlReader.Load(f);
        var w=new MainWindow(shell,root);
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();
        w.ConfigureNew(null,false,null);
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();Pump340();
        var fields=w.Dialog.Children.OfType<ComboBox>().ToArray();
        var name=w.Dialog.Children.OfType<TextBox>().First();
        string text=name.Text;string suffix=text.Substring(text.Length-4);
        Check340.That(text.StartsWith("26.4.1 · 原版 · ")&&suffix.Length==4,"proposed title");
        fields[1].SelectedIndex=1;Pump340();
        Check340.That(name.Text=="26.4.1 · Fabric 0.20.1 · "+suffix,"loader selection");
        fields[0].SelectedItem="1.21.1";Pump340();
        Check340.That(name.Text.StartsWith("1.21.1 · Fabric 0.20.1 · "),"version selection");
        fields[2].ApplyTemplate();
        var editor=fields[2].Template.FindName("PART_EditableTextBox",fields[2]) as TextBox;
        editor.Text="0.16.14";Pump340();
        Check340.That(name.Text=="1.21.1 · Fabric 0.16.14 · "+suffix,"manual loader version");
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
        Page340(w,"Download",pictures,"下载","获取游戏、整合包与模组。","Minecraft Java 版","整合包","添加模组");
        Click340(w.Body,"添加模组");
        string picker=Texts340(w.Dialog);
        Check340.That(picker.Contains("选择实例")||picker.Contains("新建模组实例"),"download mod target starts from existing or new instance");
        Capture340(shell,pictures,"DownloadMods");
        Click340(w.Dialog,"取消");
        w.Navigate(2);
        string settings=Page340(w,"Settings",pictures,"设置","下载","账户","游戏","本机数据","关于","关于群星驿站");
        Check340.That(!settings.Contains("社区账号"),"settings no longer hosts community account entry");
        ((ScrollViewer)w.UI<Border>("ContentView").Child).ScrollToEnd();Pump340();Capture340(shell,pictures,"SettingsBottom");
        Check340.That(Texts340(w.Body).Contains("关于群星驿站"),"settings bottom reaches about group");
        Click340(w.Body,"查看");
        Page340(w,"About",pictures,"关于","群星驿站","驿站社区","群星足迹","使用说明");
        Click340(w.Body,"查看");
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
        Page340(w,"GameAccount",pictures,"游戏账户","管理微软账号、离线角色与正版启动器接力。","已有正版启动器");
        w.Navigate(3);
        Page340(w,"Servers",pictures,"多人联机","选择服务器，查看整合包与更新。");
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