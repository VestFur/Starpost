using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using IO=System.IO.Path;

namespace Starpost {
sealed partial class MainWindow {
    internal MainWindow(Grid shell,string sandbox){
        preview=true;view=shell;Content=shell;distribution=new Distribution();
        prefs=new Preferences{folder=sandbox,servers=new List<ServerEntry>(),bundled=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="群星驿站 · 本群",address="",version="",source=""},standalone=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="旧优化示例",address="",version="",source=""},theme="dark",language="zh",accent="gold",loginModes=new Dictionary<string,string>()};
        tab=7;Width=1240;Height=760;ApplyAppearance();ConnectLibrary();
        if(GameRoot!=sandbox)throw new IOException("sandbox not selected");
    }
    internal T Node<T>(string key) where T:FrameworkElement{return UI<T>(key);}
    internal void DismissC(){Dismiss();}
    internal void SetManifestTestKeyC(string key){manifestTestKey=key;}
    internal StackPanel DialogC{get{return Dialog;}}
    internal void ShowContentFailuresC(ContentApplyReport report,GameProfile profile,string address,bool canLaunch){ShowContentFailures(report,profile,address,canLaunch);}
    internal static void PumpC(){var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);}
    internal static void GatherC(DependencyObject node,StringBuilder sb){
        if(node==null)return;
        var text=node as TextBlock;if(text!=null){sb.AppendLine(text.Text??"");return;}
        var button=node as Button;if(button!=null){var label=button.Content as string;if(label!=null)sb.AppendLine(label);}
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)GatherC(child,sb);return;}
        var border=node as Border;if(border!=null){if(border.Child!=null)GatherC(border.Child,sb);return;}
        var headered=node as HeaderedContentControl;if(headered!=null&&headered.Header!=null){var hstr=headered.Header as string;if(hstr!=null)sb.AppendLine(hstr);else{var hchild=headered.Header as DependencyObject;if(hchild!=null)GatherC(hchild,sb);}}
        var content=node as ContentControl;if(content!=null){var str=content.Content as string;if(str!=null)sb.Append(str).Append('\n');var child=content.Content as DependencyObject;if(child!=null)GatherC(child,sb);return;}
        var decorator=node as Decorator;if(decorator!=null&&decorator.Child!=null)GatherC(decorator.Child,sb);
    }
    internal static string TextsC(DependencyObject root){var sb=new StringBuilder();GatherC(root,sb);return sb.ToString();}
    internal static void GatherAllC<T>(DependencyObject node,List<T> found) where T:DependencyObject{
        if(node==null)return;var typed=node as T;if(typed!=null)found.Add(typed);
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)GatherAllC(child,found);return;}
        var border=node as Border;if(border!=null){GatherAllC(border.Child,found);return;}
        var content=node as ContentControl;if(content!=null){GatherAllC(content.Content as DependencyObject,found);return;}
        var decorator=node as Decorator;if(decorator!=null)GatherAllC(decorator.Child,found);
    }
    internal static List<T> AllC<T>(DependencyObject node) where T:DependencyObject{var found=new List<T>();GatherAllC(node,found);return found;}
    internal static Button ButtonC(DependencyObject root,string label){foreach(var b in AllC<Button>(root))if((b.Content as string)==label)return b;return null;}
    internal static void ClickC(Button button){if(button==null)throw new Exception("missing button");button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
    internal static bool WaitC(Func<bool> done,int ms){var end=DateTime.Now.AddMilliseconds(ms);while(DateTime.Now<end){PumpC();if(done())return true;Thread.Sleep(20);}PumpC();return done();}
    internal static T WaitTaskC<T>(Task<T> task,int ms){if(!WaitC(()=>task.IsCompleted,ms))throw new Exception("task timeout");return task.GetAwaiter().GetResult();}
    internal static void WaitTaskC(Task task,int ms){if(!WaitC(()=>task.IsCompleted,ms))throw new Exception("task timeout");task.GetAwaiter().GetResult();}
}

internal static class CheckContentSyncUI {
    static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    static readonly UTF8Encoding PlainUtf=new UTF8Encoding(false);
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static int n;
    internal static void That(bool condition,string what){if(!condition)throw new Exception("CHECK FAILED: "+what);n++;Console.WriteLine("PASS "+what);}
    static string Hex(byte[] b){var sb=new StringBuilder(b.Length*2);for(int i=0;i<b.Length;i++)sb.Append(b[i].ToString("x2",Inv));return sb.ToString();}
    static string Sha256Hex(byte[] b){using(var h=SHA256.Create())return Hex(h.ComputeHash(b));}
    static string Sha1Hex(byte[] b){using(var h=SHA1.Create())return Hex(h.ComputeHash(b));}
    static string Sha512Hex(byte[] b){using(var h=SHA512.Create())return Hex(h.ComputeHash(b));}
    static RSACng NewKey(out string pub){var r=new RSACng(3072);pub=Convert.ToBase64String(r.Key.Export(CngKeyBlobFormat.GenericPublicBlob));return r;}
    static string ReadIf(string file){return File.Exists(file)?File.ReadAllText(file,Encoding.UTF8):null;}

    internal sealed class ItemSpec {
        public string Kind,Id,Name,Target;
        public byte[] Data;
    }
    static byte[] IndexBytes(long seq,string release,params ItemSpec[] items){
        var arr=new List<object>();
        foreach(var s in items){
            var m=new Dictionary<string,object>();
            m["kind"]=s.Kind;m["id"]=s.Id;m["name"]=s.Name;m["target"]=s.Target;
            m["url"]="https://github.com/VestFur/starpost-r2-mods/releases/download/r2-all-20270101/"+s.Id+".bin";
            m["sha256"]=Sha256Hex(s.Data);m["size"]=(long)s.Data.Length;
            arr.Add(m);
        }
        var root=new Dictionary<string,object>();
        root["schema"]=ContentSync.Schema;root["release"]=release;root["seq"]=seq;root["generatedAt"]=1700000000L;
        root["items"]=arr.ToArray();
        return Utf.GetBytes(new JavaScriptSerializer{MaxJsonLength=ContentSync.MaxIndexBytes}.Serialize(root));
    }
    static byte[] TinyStation(){
        var mod=new Dictionary<string,object>();
        mod["id"]="tiny";mod["name"]="Tiny Mod";mod["version"]="1.0.0";mod["category"]="other";mod["file"]="one.jar";
        mod["url"]="https://cdn.modrinth.com/data/ABCDEFGH/versions/ABCDEFGH/one.jar";mod["size"]=1024;
        mod["sha1"]=new string('a',40);mod["sha256"]=new string('c',64);mod["sha512"]=new string('b',128);
        mod["side"]="both";mod["requires"]=new object[0];mod["conflicts"]=new object[0];
        var root=new Dictionary<string,object>();root["schema"]=4;root["name"]="Content Test";root["release"]="tiny-1";
        root["minecraft"]="26.4.1";root["fabric"]="0.20.1";root["mods"]=new object[]{mod};
        return Utf.GetBytes(new JavaScriptSerializer().Serialize(root));
    }
    static string EnvelopeV3(RSACng key,long seq,long issued,long until,byte[] station,string contentUrl,byte[] index,string release){
        string schema=ServerManifestChannel.Schema3;
        string payload;
        using(var raw=new MemoryStream()){
            using(var gz=new GZipStream(raw,CompressionLevel.Optimal,true))gz.Write(station,0,station.Length);
            payload=Convert.ToBase64String(raw.ToArray());
        }
        string digest=Sha256Hex(station);
        string contentSha256=Sha256Hex(index);
        long contentSize=index.LongLength;
        byte[] sig=key.SignData(ServerManifestChannel.SigningText(schema,release,seq,issued,until,digest,contentUrl,contentSha256,contentSize),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        var map=new Dictionary<string,object>{{"schema",schema},{"release",release},{"seq",seq},{"issued",issued},{"until",until},{"payloadSha256",digest},{"payload",payload},{"signature",Convert.ToBase64String(sig)},{"contentUrl",contentUrl},{"contentSha256",contentSha256},{"contentSize",contentSize}};
        return new JavaScriptSerializer().Serialize(map);
    }
    static string WriteCached(string root,string id,long seq,string envelopeJson,byte[] stationBytes){
        string dir=IO.Combine(root,"server-manifests",id);
        Directory.CreateDirectory(dir);
        string name=seq.ToString("D12",Inv);
        string station=IO.Combine(dir,"station-"+name+".json");
        File.WriteAllBytes(station,stationBytes);
        File.WriteAllText(IO.Combine(dir,"envelope-"+name+".json"),envelopeJson,PlainUtf);
        return station;
    }
    static ContentSync.ContentItem MakeItem(string kind,string id,string name,string target,byte[] data){
        return new ContentSync.ContentItem{Kind=kind,Id=id,Name=name,Target=target,
            Url="https://github.com/VestFur/starpost-r2-mods/releases/download/r2-all-20270101/"+id+".bin",
            Size=data.LongLength,Sha256=Sha256Hex(data),Sha1=Sha1Hex(data),Sha512=Sha512Hex(data)};
    }
    static void WriteFile(string path,string text){
        Directory.CreateDirectory(IO.GetDirectoryName(path));
        File.WriteAllBytes(path,Utf.GetBytes(text));
    }

    static void TestLabels(){
        var mod=new ContentSync.ContentItem{Kind="mod",Target="mods/a.jar"};
        var mod2=new ContentSync.ContentItem{Kind="files",Target="mods/b.jar"};
        var cfg=new ContentSync.ContentItem{Kind="config",Target="config/a.toml"};
        var rp=new ContentSync.ContentItem{Kind="resourcepack",Target="resourcepacks/a.zip"};
        var sh=new ContentSync.ContentItem{Kind="shaderpack",Target="shaderpacks/a.zip"};
        var other=new ContentSync.ContentItem{Kind="files",Target="config/readme.txt"};
        That(MainWindow.ContentGroupFor(mod)=="模组"&&MainWindow.ContentGroupFor(mod2)=="模组"&&MainWindow.ContentGroupFor(cfg)=="配置"&&MainWindow.ContentGroupFor(rp)=="资源包"&&MainWindow.ContentGroupFor(sh)=="光影包"&&MainWindow.ContentGroupFor(other)=="其他","content items are grouped into mods, config, resource pack, shader pack and other");
        That(MainWindow.ContentKindLabel("mod")=="模组"&&MainWindow.ContentKindLabel("config")=="配置"&&MainWindow.ContentKindLabel("resourcepack")=="资源包"&&MainWindow.ContentKindLabel("shaderpack")=="光影包"&&MainWindow.ContentKindLabel("files")=="其他","kind labels cover every content kind");
        That(MainWindow.ContentStateLabel(ContentSync.StateAdded)=="新增"&&MainWindow.ContentStateLabel(ContentSync.StateUpdate)=="更新"&&MainWindow.ContentStateLabel(ContentSync.StateMissing)=="缺失"&&MainWindow.ContentStateLabel(ContentSync.StateLocalModified)=="本地已修改","state labels cover added, update, missing and local-modified");
    }

    static ContentSync.ContentChange Change(string kind,string id,string name,string target,long size,string state,bool selected){
        return new ContentSync.ContentChange{Item=new ContentSync.ContentItem{Kind=kind,Id=id,Name=name,Target=target,Size=size,Url="https://github.com/x/y",Sha256=new string('a',64)},State=state,Selected=selected,LocalPath=null};
    }
    static CheckBox BoxFor(DependencyObject root,string label){
        foreach(var box in MainWindow.AllC<CheckBox>(root)){
            var tb=box.Content as TextBlock;
            if(tb!=null&&tb.Text==label)return box;
        }
        return null;
    }
    static bool SameColor(Brush a,Brush b){var sa=a as SolidColorBrush;var sb=b as SolidColorBrush;return sa!=null&&sb!=null&&sa.Color==sb.Color;}

    static void TestManualPlan(MainWindow w){
        I18n.Configure("zh");
        var c1=Change("mod","m1","Alpha Mod","mods/alpha.jar",2048,ContentSync.StateAdded,true);
        var c2=Change("files","m2","Beta Mod","mods/beta.jar",4096,ContentSync.StateAdded,true);
        var c3=Change("config","c1","Config A","config/alpha.toml",2097152,ContentSync.StateUpdate,true);
        var c4=Change("config","c2","Local Cfg","config/local.cfg",3072,ContentSync.StateLocalModified,false);
        var c5=Change("resourcepack","rp1","Pack One","resourcepacks/pack.zip",1536,ContentSync.StateMissing,true);
        var c6=Change("shaderpack","sh1","Soft Shaders","shaderpacks/soft.zip",512,ContentSync.StateAdded,true);
        var c7=Change("files","o1","Guide","config/guide.txt",100,ContentSync.StateUpdate,true);
        var changes=new[]{c1,c2,c3,c4,c5,c6,c7};
        var plan=new MainWindow.ContentSyncPlan{ServerId="manual",Release="r2-all",Changes=changes,Index=new ContentSync.ContentIndex{Release="r2-all",Seq=1,Sha256=new string('b',64),Items=changes.Select(c=>c.Item).ToArray()}};
        plan.Selected=changes.Where(c=>c.Selected).ToArray();

        var over=w.Node<Grid>("PlanOverlay");var header=w.Node<StackPanel>("PlanHeader");var body=w.Node<StackPanel>("PlanBody");var footer=w.Node<StackPanel>("PlanFooter");
        Task<bool> task=w.ConfirmContentSync(plan,"测试服",CancellationToken.None);
        MainWindow.PumpC();
        string headText=MainWindow.TextsC(header);string bodyText=MainWindow.TextsC(body);string footText=MainWindow.TextsC(footer);
        That(over.Visibility==Visibility.Visible&&headText.Contains("随服内容同步")&&headText.Contains("测试服")&&headText.Contains("服主的随服清单列出了以下内容变更。请核对后选择要应用的项目；取消不会下载所选内容，也不会写入任何文件。"),"confirmation overlay shows its title, server name and the download/no-write notice");
        That(MainWindow.AllC<Button>(header).Count==0&&MainWindow.ButtonC(footer,"取消")!=null&&MainWindow.ButtonC(footer,"确认继续")!=null,"confirm dialog offers only Cancel and Confirm in the footer");
        That(!w.Node<Grid>("Header").IsEnabled&&!w.Node<Grid>("PlayView").IsEnabled&&!w.Node<Border>("ContentView").IsEnabled,"background window regions are disabled while confirming");
        int iMod=bodyText.IndexOf("模组  ·  2 项"),iCfg=bodyText.IndexOf("配置  ·  2 项"),iRp=bodyText.IndexOf("资源包  ·  1 项"),iSh=bodyText.IndexOf("光影包  ·  1 项"),iOther=bodyText.IndexOf("其他  ·  1 项");
        That(iMod>=0&&iCfg>iMod&&iRp>iCfg&&iSh>iRp&&iOther>iSh,"groups render in the fixed order mods, config, resource packs, shader packs, other with item counts");
        That(bodyText.Contains("Alpha Mod")&&bodyText.Contains("Beta Mod")&&bodyText.Contains("Config A")&&bodyText.Contains("Local Cfg")&&bodyText.Contains("Pack One")&&bodyText.Contains("Soft Shaders")&&bodyText.Contains("Guide"),"every changed item is listed by name");
        That(bodyText.Contains("目标：mods/alpha.jar")&&bodyText.Contains("类别：模组")&&bodyText.Contains("大小：2 KiB")&&bodyText.Contains("状态：新增"),"item row shows target, category, size and added state");
        That(bodyText.Contains("目标：config/alpha.toml")&&bodyText.Contains("类别：配置")&&bodyText.Contains("大小：2 MiB")&&bodyText.Contains("状态：更新"),"config row shows MiB size and update state");
        That(bodyText.Contains("目标：config/local.cfg")&&bodyText.Contains("状态：本地已修改")&&bodyText.Contains("本地已修改：默认不选；勾选后会以服务端版本覆盖，覆盖前会先备份原文件。"),"local-modified row shows the warning and the restore hint");
        That(bodyText.Contains("目标：resourcepacks/pack.zip")&&bodyText.Contains("类别：资源包")&&bodyText.Contains("状态：缺失")&&bodyText.Contains("类别：光影包")&&bodyText.Contains("类别：其他"),"resource pack, shader pack and other rows carry their category and state");
        That(footText.Contains("已选 6 / 7 项"),"footer reports the selected count out of the total");
        That(footText.Contains("确认后只下载并写入所选项目；未选项目不下载、不删除。不会写入 options，也不会自动启用资源包或光影包。"),"footer explains the scope of the confirmed content sync");
        var boxes=MainWindow.AllC<CheckBox>(body);
        var localBox=BoxFor(body,"Local Cfg");
        That(boxes.Count==7&&localBox!=null&&localBox.IsChecked==false&&BoxFor(body,"Alpha Mod").IsChecked==true&&BoxFor(body,"Pack One").IsChecked==true,"local-modified items start unchecked and all other items start checked");
        var localName=localBox.Content as TextBlock;
        That(localName!=null&&localName.FontWeight==FontWeights.Bold&&SameColor(localName.Foreground,Palette.Warn()),"local-modified item name is highlighted in bold warning color");
        var localNote=MainWindow.AllC<TextBlock>(body).FirstOrDefault(t=>t.Text!=null&&t.Text.StartsWith("本地已修改：默认不选",StringComparison.Ordinal));
        That(localNote!=null&&localNote.FontWeight==FontWeights.Bold&&SameColor(localNote.Foreground,Palette.Warn()),"local-modified warning text is bold warning color");

        localBox.IsChecked=true;MainWindow.PumpC();
        That(MainWindow.TextsC(footer).Contains("已选 7 / 7 项")&&c4.Selected,"checking a locally modified item raises the selected count");
        BoxFor(body,"Pack One").IsChecked=false;MainWindow.PumpC();
        That(MainWindow.TextsC(footer).Contains("已选 6 / 7 项")&&!c5.Selected,"unchecking an item lowers the selected count");

        MainWindow.ClickC(MainWindow.ButtonC(footer,"取消"));MainWindow.PumpC();
        That(task.IsCompleted&&task.GetAwaiter().GetResult()==false,"cancel button resolves the confirmation as declined");
        That(over.Visibility!=Visibility.Visible&&header.Children.Count==0&&body.Children.Count==0&&footer.Children.Count==0,"cancel closes the overlay and clears its content");
        That(w.Node<Grid>("Header").IsEnabled&&w.Node<Grid>("PlayView").IsEnabled&&w.Node<Border>("ContentView").IsEnabled,"cancel re-enables the background regions");
        That(plan.Selected.Length==6&&!plan.Selected.Contains(c4)&&plan.Selected.Contains(c5),"cancel does not record the toggled selection");

        Task<bool> task2=w.ConfirmContentSync(plan,"测试服",CancellationToken.None);MainWindow.PumpC();
        var body2=w.Node<StackPanel>("PlanBody");
        That(MainWindow.TextsC(w.Node<StackPanel>("PlanFooter")).Contains("已选 6 / 7 项")&&BoxFor(body2,"Local Cfg").IsChecked==false,"reopening starts again from the default selection");
        BoxFor(body2,"Local Cfg").IsChecked=true;MainWindow.PumpC();
        BoxFor(body2,"Soft Shaders").IsChecked=false;MainWindow.PumpC();
        That(MainWindow.TextsC(w.Node<StackPanel>("PlanFooter")).Contains("已选 6 / 7 项"),"count follows the new combination before confirming");
        MainWindow.ClickC(MainWindow.ButtonC(w.Node<StackPanel>("PlanFooter"),"确认继续"));MainWindow.PumpC();
        That(task2.IsCompleted&&task2.GetAwaiter().GetResult()==true,"confirm button resolves the confirmation as accepted");
        string[] chosen=plan.Selected.Select(c=>c.Item.Id).ToArray();
        That(chosen.SequenceEqual(new[]{"m1","m2","c1","c2","rp1","o1"}),"confirm remembers exactly the checked items in list order");
        That(over.Visibility!=Visibility.Visible,"confirm also closes the overlay");

        var cts=new CancellationTokenSource();
        Task<bool> task3=w.ConfirmContentSync(plan,"测试服",cts.Token);MainWindow.PumpC();
        That(over.Visibility==Visibility.Visible,"dialog is visible before cancellation");
        cts.Cancel();
        That(MainWindow.WaitC(()=>task3.IsCompleted,3000)&&task3.IsCanceled,"cancellation token cancels the pending confirmation");
        w.DismissC();MainWindow.PumpC();
        That(over.Visibility!=Visibility.Visible,"dismiss after cancellation hides the confirmation overlay");
        var cts2=new CancellationTokenSource();cts2.Cancel();
        bool threw=false;try{w.ConfirmContentSync(plan,"测试服",cts2.Token);}catch(OperationCanceledException){threw=true;}
        That(threw,"an already cancelled token stops before opening the confirmation");
    }

    static void TestPrepare(MainWindow w,string sandbox,string pub,RSACng key){
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        byte[] station=TinyStation();
        w.SetManifestTestKeyC(pub);

        string idV2=Guid.NewGuid().ToString("N");
        string envV2=new JavaScriptSerializer().Serialize(new Dictionary<string,object>{{"schema",ServerManifestChannel.Schema2}});
        string stationV2=WriteCached(sandbox,idV2,1,envV2,Utf.GetBytes("{}"));
        int fetches=0;
        w.contentTestFetch=delegate(string url){fetches++;return null;};
        var itemV2=new ServerEntry{id=idV2,name="旧清单服",address="127.0.0.1:1",source=stationV2};
        var planV2=MainWindow.WaitTaskC(w.PrepareContentSync(itemV2,sandbox,null,CancellationToken.None),8000);
        That(planV2==null&&fetches==0,"v2 envelope keeps the existing flow and never requests a content index");

        string manual=IO.Combine(sandbox,"manual-station.json");File.WriteAllBytes(manual,station);
        var itemManual=new ServerEntry{id=idV2,name="手动清单服",address="127.0.0.1:1",source=manual};
        var planManual=MainWindow.WaitTaskC(w.PrepareContentSync(itemManual,sandbox,null,CancellationToken.None),8000);
        That(planManual==null&&fetches==0,"manual station file without a cached envelope never requests a content index");

        string contentUrl="https://github.com/VestFur/starpost-r2-mods/releases/download/r2-all-20270101/content-index.json";
        byte[] index=IndexBytes(5,"r2-all",
            new ItemSpec{Kind="config",Id="cfg-a",Name="Alpha Config",Target="config/alpha.toml",Data=Utf.GetBytes("alpha-1")},
            new ItemSpec{Kind="files",Id="f-b",Name="Guide",Target="config/guide.txt",Data=Utf.GetBytes("guide-1")});
        string env3=EnvelopeV3(key,5,now-5,now+86400,station,contentUrl,index,"r2-all");
        string idV3=Guid.NewGuid().ToString("N");
        string stationV3=WriteCached(sandbox,idV3,5,env3,station);
        var itemV3=new ServerEntry{id=idV3,name="新清单服",address="127.0.0.1:1",source=stationV3};
        int count3=0;string seen=null;
        w.contentTestFetch=delegate(string url){count3++;seen=url;return index;};
        var plan3=MainWindow.WaitTaskC(w.PrepareContentSync(itemV3,sandbox,null,CancellationToken.None),8000);
        That(plan3!=null&&plan3.ServerId==idV3&&plan3.Release=="r2-all"&&plan3.Index!=null&&plan3.Index.Seq==5&&count3==1&&seen==contentUrl,"v3 envelope is verified and its content index is downloaded once through the test hook");
        That(plan3.Changes.Length==2&&plan3.Changes.All(c=>c.State==ContentSync.StateAdded&&c.Selected)&&plan3.Changes[0].Item.Id=="cfg-a"&&plan3.Changes[1].Item.Id=="f-b"&&plan3.Selected.Length==2,"first sync without a library profile previews every index item as added and selected");

        string tampered=env3.Replace(contentUrl,contentUrl+"-tampered");
        string idBad=Guid.NewGuid().ToString("N");
        string stationBad=WriteCached(sandbox,idBad,5,tampered,station);
        var itemBad=new ServerEntry{id=idBad,name="篡改清单服",address="127.0.0.1:1",source=stationBad};
        int fetchBefore=fetches;
        bool rejected=false;string why="";
        try{MainWindow.WaitTaskC(w.PrepareContentSync(itemBad,sandbox,null,CancellationToken.None),8000);}
        catch(InvalidDataException ex){rejected=ex.Message.Contains("签名");why=ex.Message;}
        That(rejected&&fetches==fetchBefore,"a tampered v3 envelope is rejected by signature verification before any content download");

        w.contentTestFetch=null;w.SetManifestTestKeyC(null);
    }

    static void TestPreview(string sandbox){
        string id="preview-"+Guid.NewGuid().ToString("N");
        string dir=IO.Combine(sandbox,"server-manifests",id);Directory.CreateDirectory(dir);
        var baseline=new Dictionary<string,string>{{"known-1",new string('a',64)},{"known-2",new string('b',64)}};
        File.WriteAllText(IO.Combine(dir,"applied-r2-all.json"),new JavaScriptSerializer().Serialize(baseline),PlainUtf);
        var idx=new ContentSync.ContentIndex{Release="r2-all",Seq=3,Sha256=new string('c',64),Items=new[]{
            MakeItem("config","known-1","Known One","config/k1.cfg",Utf.GetBytes("x")),
            MakeItem("config","known-2","Known Two","config/k2.cfg",Utf.GetBytes("y")),
            MakeItem("files","new-1","New One","config/n1.txt",Utf.GetBytes("z"))}};
        var ch=MainWindow.PreviewContentChanges(sandbox,id,idx);
        That(ch.Length==3&&ch[0].State==ContentSync.StateMissing&&ch[1].State==ContentSync.StateMissing&&ch[2].State==ContentSync.StateAdded&&ch.All(c=>c.Selected)&&ch.All(c=>c.LocalPath==null),"first-sync preview marks baseline-known items missing and unknown items added, all selected");
        string id2="preview2-"+Guid.NewGuid().ToString("N");
        var idx2=new ContentSync.ContentIndex{Release="r2-all",Seq=4,Sha256=new string('d',64),Items=new[]{
            MakeItem("config","k1","K One","config/k1.cfg",Utf.GetBytes("x"))}};
        var ch2=MainWindow.PreviewContentChanges(sandbox,id2,idx2);
        That(ch2.Length==1&&ch2[0].State==ContentSync.StateAdded&&ch2[0].Selected,"first-sync preview without a baseline marks every item added");
    }

    static GameProfile MakeProfile(string root,string name){
        var p=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name=name,memo="",mc="1.21.1",loader="0.16.14",external="",category="测试",favorite=false};
        Library.Create(root,p,null,delegate(string a,int b){},CancellationToken.None);
        return p;
    }

    static void TestApply(MainWindow w,string sandbox,string pub,RSACng key){
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        byte[] station=TinyStation();
        w.SetManifestTestKeyC(pub);
        GameProfile p=MakeProfile(sandbox,"内容测试");
        string gameDir=Library.Game(sandbox,p);
        string id1=Guid.NewGuid().ToString("N");string serverId=id1;
        string applied=IO.Combine(sandbox,"server-manifests",serverId,"applied-r2-all.json");
        Directory.CreateDirectory(IO.GetDirectoryName(applied));

        byte[] oldGuide=Utf.GetBytes("old-guide"),guideNew=Utf.GetBytes("new-guide"),myEdit=Utf.GetBytes("my-own-edit"),localServer=Utf.GetBytes("server-local");
        byte[] sameBytes=Utf.GetBytes("same"),missingNew=Utf.GetBytes("server-missing"),rpBytes=Utf.GetBytes("pack-zip"),shBytes=Utf.GetBytes("shader-zip");
        string guide=IO.Combine(gameDir,"config","guide.txt"),local=IO.Combine(gameDir,"config","local.cfg"),same=IO.Combine(gameDir,"config","same.txt");
        WriteFile(guide,"old-guide");WriteFile(local,"my-own-edit");WriteFile(same,"same");
        var baseline=new Dictionary<string,string>{{"f-other",Sha256Hex(oldGuide)},{"cfg-local",Sha256Hex(oldGuide)},{"cfg-missing",Sha256Hex(oldGuide)},{"same-file",Sha256Hex(sameBytes)}};
        File.WriteAllText(applied,new JavaScriptSerializer().Serialize(baseline),PlainUtf);

        var specs=new[]{
            new ItemSpec{Kind="files",Id="f-other",Name="Guide File",Target="config/guide.txt",Data=guideNew},
            new ItemSpec{Kind="config",Id="cfg-local",Name="Local Config",Target="config/local.cfg",Data=localServer},
            new ItemSpec{Kind="config",Id="cfg-missing",Name="Missing Config",Target="config/sub/missing.cfg",Data=missingNew},
            new ItemSpec{Kind="resourcepack",Id="rp-new",Name="Fresh Pack",Target="resourcepacks/fresh.zip",Data=rpBytes},
            new ItemSpec{Kind="shaderpack",Id="sh-new",Name="Soft Shaders",Target="shaderpacks/soft.zip",Data=shBytes},
            new ItemSpec{Kind="files",Id="same-file",Name="Same File",Target="config/same.txt",Data=sameBytes}
        };
        byte[] index=IndexBytes(6,"r2-all",specs);
        string contentUrl="https://github.com/VestFur/starpost-r2-mods/releases/download/r2-all-20270101/content-apply.json";
        string env=EnvelopeV3(key,6,now-5,now+86400,station,contentUrl,index,"r2-all");
        string stationPath=WriteCached(sandbox,serverId,6,env,station);
        var item=new ServerEntry{id=serverId,name="内容测试服",address="127.0.0.1:1",source=stationPath};
        string baselineBefore=File.ReadAllText(applied,Encoding.UTF8);

        int indexFetches=0;
        w.contentTestFetch=delegate(string url){indexFetches++;return index;};
        var plan=MainWindow.WaitTaskC(w.PrepareContentSync(item,sandbox,p,CancellationToken.None),8000);
        That(indexFetches==1&&plan!=null&&plan.ServerId==serverId&&plan.Index!=null&&plan.Index.Seq==6,"apply fixture downloads and validates the signed content index");
        string[] ids=plan.Changes.Select(c=>c.Item.Id).ToArray();
        That(ids.SequenceEqual(new[]{"f-other","cfg-local","cfg-missing","rp-new","sh-new"}),"diff lists only changed items in index order and skips identical files");
        That(plan.Changes[0].State==ContentSync.StateUpdate&&plan.Changes[1].State==ContentSync.StateLocalModified&&plan.Changes[2].State==ContentSync.StateMissing&&plan.Changes[3].State==ContentSync.StateAdded&&plan.Changes[4].State==ContentSync.StateAdded,"diff distinguishes update, local-modified, missing and added states");
        That(plan.Changes[0].Selected&&!plan.Changes[1].Selected&&plan.Changes[2].Selected&&plan.Changes[3].Selected&&plan.Changes[4].Selected&&plan.Selected.Length==4,"local-modified defaults to unselected while all other changes are selected");
        That(plan.Changes.All(c=>!String.IsNullOrEmpty(c.LocalPath))&&plan.Changes[0].LocalPath.StartsWith(gameDir,StringComparison.OrdinalIgnoreCase),"diff reports local target paths inside the selected profile game directory");

        var over=w.Node<Grid>("PlanOverlay");var header=w.Node<StackPanel>("PlanHeader");var body=w.Node<StackPanel>("PlanBody");var footer=w.Node<StackPanel>("PlanFooter");
        int indexBefore=indexFetches;int itemFetches=0;var fetched=new List<string>();
        w.contentTestItemFetch=delegate(ContentSync.ContentItem it){itemFetches++;fetched.Add(it.Id);return null;};
        Task<bool> t1=w.ConfirmContentSync(plan,"内容测试服",CancellationToken.None);MainWindow.PumpC();
        string bodyText=MainWindow.TextsC(body);
        That(over.Visibility==Visibility.Visible&&bodyText.Contains("配置  ·  2 项")&&bodyText.Contains("资源包  ·  1 项")&&bodyText.Contains("光影包  ·  1 项")&&bodyText.Contains("其他  ·  1 项")&&!bodyText.Contains("模组  ·"),"real diff dialog groups the present categories and hides empty groups");
        That(MainWindow.TextsC(footer).Contains("已选 4 / 5 项")&&BoxFor(body,"Local Config").IsChecked==false&&BoxFor(body,"Guide File").IsChecked==true&&BoxFor(body,"Fresh Pack").IsChecked==true,"real diff dialog starts with the four safe items checked");
        MainWindow.ClickC(MainWindow.ButtonC(footer,"取消"));MainWindow.PumpC();
        That(t1.IsCompleted&&t1.GetAwaiter().GetResult()==false&&over.Visibility!=Visibility.Visible,"cancelling the content dialog closes it with a false result");
        That(itemFetches==0&&indexFetches==indexBefore,"cancelling downloads no content item beyond the index");
        That(ReadIf(guide)=="old-guide"&&ReadIf(local)=="my-own-edit"&&!File.Exists(IO.Combine(gameDir,"config","sub","missing.cfg"))&&!File.Exists(IO.Combine(gameDir,"resourcepacks","fresh.zip"))&&!File.Exists(IO.Combine(gameDir,"shaderpacks","soft.zip")),"cancelling writes no content file");
        That(File.ReadAllText(applied,Encoding.UTF8)==baselineBefore&&!Directory.Exists(IO.Combine(Library.Folder(sandbox,p.id),"history")),"cancelling leaves the baseline and backup history untouched");

        Task<bool> t2=w.ConfirmContentSync(plan,"内容测试服",CancellationToken.None);MainWindow.PumpC();
        var body2=w.Node<StackPanel>("PlanBody");var footer2=w.Node<StackPanel>("PlanFooter");
        That(MainWindow.TextsC(footer2).Contains("已选 4 / 5 项")&&BoxFor(body2,"Local Config").IsChecked==false,"retrying after cancel reopens the dialog with the safe defaults");
        BoxFor(body2,"Local Config").IsChecked=true;MainWindow.PumpC();
        That(MainWindow.TextsC(footer2).Contains("已选 5 / 5 项"),"checking the local-modified item counts it for restore");
        BoxFor(body2,"Soft Shaders").IsChecked=false;MainWindow.PumpC();
        That(MainWindow.TextsC(footer2).Contains("已选 4 / 5 项"),"unchecking a pack excludes it before applying");
        MainWindow.ClickC(MainWindow.ButtonC(footer2,"确认继续"));MainWindow.PumpC();
        That(t2.IsCompleted&&t2.GetAwaiter().GetResult()==true,"confirming the real diff dialog returns true");
        That(plan.Selected.Select(c=>c.Item.Id).SequenceEqual(new[]{"f-other","cfg-local","cfg-missing","rp-new"}),"the dialog records the locally modified item as a chosen restore and excludes the unchecked shader pack");

        var data=new Dictionary<string,byte[]>{{"f-other",guideNew},{"cfg-local",localServer},{"cfg-missing",missingNew},{"rp-new",rpBytes}};
        fetched.Clear();
        w.contentTestItemFetch=delegate(ContentSync.ContentItem it){itemFetches++;fetched.Add(it.Id);byte[] bytes;if(!data.TryGetValue(it.Id,out bytes))throw new InvalidDataException("unexpected item fetch "+it.Id);return bytes;};
        var progress=new List<string>();
        var report=w.ApplyContentSyncPlan(plan,p,sandbox,CancellationToken.None,delegate(string text,int pct){progress.Add(pct+":"+text);});
        That(report.Ok==4&&report.Failed==0&&report.Failures.Length==0&&!report.Cancelled,"apply reports four successful items and no failures");
        That(itemFetches==4&&fetched.SequenceEqual(new[]{"f-other","cfg-local","cfg-missing","rp-new"})&&indexFetches==indexBefore,"apply downloads only the four confirmed items and never fetches the excluded shader pack");
        That(ReadIf(guide)=="new-guide"&&ReadIf(local)=="server-local"&&ReadIf(IO.Combine(gameDir,"config","sub","missing.cfg"))=="server-missing"&&File.Exists(IO.Combine(gameDir,"resourcepacks","fresh.zip")),"apply writes the chosen updates, restore, missing file and added pack");
        That(!File.Exists(IO.Combine(gameDir,"shaderpacks","soft.zip"))&&ReadIf(same)=="same","apply leaves the excluded shader pack and unchanged files alone");
        That(!File.Exists(IO.Combine(gameDir,"options.txt"))&&!File.Exists(IO.Combine(gameDir,"optionsof.txt")),"apply writes no options file and enables nothing automatically");
        That(report.BackupDir!=null&&Directory.Exists(report.BackupDir)&&IO.GetFileName(report.BackupDir).EndsWith("-config",StringComparison.Ordinal),"apply reports the backup folder for overwritten originals");
        That(ReadIf(IO.Combine(report.BackupDir,"config","guide.txt"))=="old-guide"&&ReadIf(IO.Combine(report.BackupDir,"config","local.cfg"))=="my-own-edit","original files are preserved in the backup before being replaced");
        That(report.Summary.Contains("随服内容")&&report.Summary.Contains("成功 4 项")&&report.Summary.Contains("原文件已备份至")&&report.Summary.Contains(report.BackupDir),"summary states the applied count and backup location");
        That(progress.Count>0&&progress[progress.Count-1].EndsWith("随服内容同步完成"),"apply forwards progress messages to the caller");
        var afterMap=(Dictionary<string,object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(applied,Encoding.UTF8));
        That((string)afterMap["f-other"]==Sha256Hex(guideNew)&&(string)afterMap["cfg-local"]==Sha256Hex(localServer)&&(string)afterMap["cfg-missing"]==Sha256Hex(missingNew)&&(string)afterMap["rp-new"]==Sha256Hex(rpBytes)&&!afterMap.ContainsKey("sh-new")&&(string)afterMap["same-file"]==Sha256Hex(sameBytes),"baseline records hashes of the applied items, drops unselected new ids and keeps unchanged entries");

        string idN=Guid.NewGuid().ToString("N");
        string dirN=IO.Combine(sandbox,"server-manifests",idN);Directory.CreateDirectory(dirN);
        string fileN=IO.Combine(gameDir,"config","n.cfg");WriteFile(fileN,"n-content");
        File.WriteAllText(IO.Combine(dirN,"applied-r2-all.json"),new JavaScriptSerializer().Serialize(new Dictionary<string,string>{{"cfg-n",Sha256Hex(Utf.GetBytes("n-content"))}}),PlainUtf);
        byte[] idxN=IndexBytes(7,"r2-all",new ItemSpec{Kind="config",Id="cfg-n",Name="N Config",Target="config/n.cfg",Data=Utf.GetBytes("n-content")});
        string urlN="https://github.com/VestFur/starpost-r2-mods/releases/download/r2-all-20270101/content-nodiff.json";
        string envN=EnvelopeV3(key,7,now-5,now+86400,station,urlN,idxN,"r2-all");
        string stationN=WriteCached(sandbox,idN,7,envN,station);
        int fetchN=0;w.contentTestFetch=delegate(string u){fetchN++;return idxN;};
        var itemN=new ServerEntry{id=idN,name="无差异服",address="127.0.0.1:1",source=stationN};
        var planN=MainWindow.WaitTaskC(w.PrepareContentSync(itemN,sandbox,p,CancellationToken.None),8000);
        That(planN!=null&&planN.Changes.Length==0&&planN.Selected.Length==0&&fetchN==1,"identical content yields an empty diff so no confirmation dialog is needed");
        w.contentTestFetch=null;w.contentTestItemFetch=null;w.SetManifestTestKeyC(null);
    }

    static void TestFailure(MainWindow w,string sandbox){
        I18n.Configure("zh");
        GameProfile p2=MakeProfile(sandbox,"失败测试");
        string gameDir=Library.Game(sandbox,p2);
        byte[] g1=Utf.GetBytes("g1-new"),bad=Utf.GetBytes("b1-real"),g2=Utf.GetBytes("g2-new");
        var good1=MakeItem("files","good-1","Good One","config/good1.txt",g1);
        var badItem=MakeItem("config","bad-1","Bad Item","config/bad.txt",bad);
        var good2=MakeItem("config","good-2","Good Two","config/good2.txt",g2);
        string good1File=IO.Combine(gameDir,"config","good1.txt");WriteFile(good1File,"old-g1");
        var index=new ContentSync.ContentIndex{Release="r2-all",Seq=8,Sha256=new string('a',64),Items=new[]{good1,badItem,good2}};
        Func<ContentSync.ContentItem,ContentSync.ContentChange> ch=delegate(ContentSync.ContentItem it){return new ContentSync.ContentChange{Item=it,State=ContentSync.StateAdded,Selected=true};};
        var changes=new[]{ch(good1),ch(badItem),ch(good2)};
        var plan=new MainWindow.ContentSyncPlan{ServerId="srv-fail-0001",Release="r2-all",Index=index,Changes=changes,Selected=changes};
        int fetches=0;
        w.contentTestItemFetch=delegate(ContentSync.ContentItem it){fetches++;if(it.Id=="bad-1")return Utf.GetBytes("corrupt");if(it.Id=="good-1")return g1;if(it.Id=="good-2")return g2;throw new InvalidDataException("unexpected");};
        var report=w.ApplyContentSyncPlan(plan,p2,sandbox,CancellationToken.None,null);
        That(report.Ok==2&&report.Failed==1&&report.Failures.Length==1&&fetches==3,"a single bad item fails while the other items succeed");
        That(report.Failures[0].StartsWith("Bad Item：",StringComparison.Ordinal)&&!report.Failures[0].EndsWith("未知原因。",StringComparison.Ordinal),"the failure line names the item and carries the real reason");
        That(report.Summary.Contains("成功 2 项")&&report.Summary.Contains("失败 1 项")&&report.Summary.Contains("Bad Item"),"summary states both success and failure counts with the failed item");
        That(ReadIf(IO.Combine(gameDir,"config","good1.txt"))=="g1-new"&&ReadIf(IO.Combine(gameDir,"config","good2.txt"))=="g2-new"&&!File.Exists(IO.Combine(gameDir,"config","bad.txt")),"successful items are written and the failed item leaves no file");
        That(report.BackupDir!=null&&ReadIf(IO.Combine(report.BackupDir,"config","good1.txt"))=="old-g1","an overwritten item is backed up even when another item fails");
        var fd=w.Node<StackPanel>("DialogFooter");var over=w.Node<Grid>("Overlay");
        w.ShowContentFailuresC(report,p2,"127.0.0.1:25565",true);MainWindow.PumpC();
        string dialog=MainWindow.TextsC(w.DialogC);
        That(over.Visibility==Visibility.Visible&&dialog.Contains("随服内容未全部完成")&&dialog.Contains("Bad Item")&&dialog.Contains("覆盖前已备份原文件至：")&&dialog.Contains(report.BackupDir),"failure dialog lists the failed item and the backup location");
        That(dialog.Contains("模组同步结果仍以已完成的同步为准")&&dialog.Contains("随服内容不会自动删除本地文件"),"failure dialog explains that the completed mod sync still counts and nothing is deleted");
        That(MainWindow.ButtonC(fd,"关闭")!=null&&MainWindow.ButtonC(fd,"仍然启动")!=null,"failure dialog offers Close and Launch anyway when a launch can follow");
        MainWindow.ClickC(MainWindow.ButtonC(fd,"关闭"));MainWindow.PumpC();
        That(over.Visibility!=Visibility.Visible,"closing the failure dialog hides it");
        w.ShowContentFailuresC(report,p2,"127.0.0.1:25565",false);MainWindow.PumpC();
        var fd2=w.Node<StackPanel>("DialogFooter");
        That(over.Visibility==Visibility.Visible&&MainWindow.ButtonC(fd2,"关闭")!=null&&MainWindow.ButtonC(fd2,"仍然启动")==null,"failure dialog hides Launch anyway when no launch follows");
        w.DismissC();MainWindow.PumpC();

        byte[] never=Utf.GetBytes("never");var neverItem=MakeItem("config","never-1","Never Applied","config/never.txt",never);
        var neverChange=new ContentSync.ContentChange{Item=neverItem,State=ContentSync.StateAdded,Selected=true};
        var neverPlan=new MainWindow.ContentSyncPlan{ServerId="srv-never-0001",Release="r2-all",Index=new ContentSync.ContentIndex{Release="r2-all",Seq=9,Sha256=new string('a',64),Items=new[]{neverItem}},Changes=new[]{neverChange},Selected=new[]{neverChange}};
        int before=fetches;
        var none=w.ApplyContentSyncPlan(neverPlan,null,sandbox,CancellationToken.None,null);
        That(none.Ok==0&&none.Failed==1&&none.Summary.Contains("随服内容未应用")&&none.Failures[0].Contains("没有可写入随服内容的游戏版本。"),"apply without a launchable profile reports the failure clearly instead of faking success");
        That(fetches==before&&!File.Exists(IO.Combine(sandbox,"never.txt")),"apply without a profile writes nothing");

        GameProfile p4=MakeProfile(sandbox,"取消测试");
        string gameDir4=Library.Game(sandbox,p4);
        byte[] cancelData=Utf.GetBytes("cancel");
        var cancelItem=MakeItem("config","cancel-1","Cancel Item","config/cancel.txt",cancelData);
        var cancelChange=new ContentSync.ContentChange{Item=cancelItem,State=ContentSync.StateAdded,Selected=true};
        var cancelPlan=new MainWindow.ContentSyncPlan{ServerId="srv-cancel-0001",Release="r2-all",Index=new ContentSync.ContentIndex{Release="r2-all",Seq=10,Sha256=new string('a',64),Items=new[]{cancelItem}},Changes=new[]{cancelChange},Selected=new[]{cancelChange}};
        var cts=new CancellationTokenSource();cts.Cancel();
        w.contentTestItemFetch=delegate(ContentSync.ContentItem it){return cancelData;};
        bool cancelled=false;
        try{w.ApplyContentSyncPlan(cancelPlan,p4,sandbox,cts.Token,null);}catch(OperationCanceledException){cancelled=true;}
        That(cancelled&&!File.Exists(IO.Combine(gameDir4,"config","cancel.txt")),"a requested cancellation propagates and writes nothing");
        w.contentTestItemFetch=null;
    }

    static readonly string[] ExpectedKeys={
        "随服内容同步",
        "服主的随服清单列出了以下内容变更。请核对后选择要应用的项目；取消不会下载所选内容，也不会写入任何文件。",
        "目标","类别","大小","状态","新增","更新","缺失","本地已修改",
        "本地已修改：默认不选；勾选后会以服务端版本覆盖，覆盖前会先备份原文件。",
        "没有需要确认的内容变更。",
        "确认后只下载并写入所选项目；未选项目不下载、不删除。不会写入 options，也不会自动启用资源包或光影包。",
        "确认继续","仍然启动","成功","随服内容","随服内容未应用","随服内容：已取消","原文件已备份至",
        "没有可写入随服内容的游戏版本。","未知原因。","随服内容写入失败：","其余失败项请查看任务记录。",
        "覆盖前已备份原文件至：","随服内容不会自动删除本地文件，也不会写入 options 或自动启用资源包与光影包。",
        "随服内容未全部完成","随服内容中有项目未能写入。已成功的项目不受影响，模组同步结果仍以已完成的同步为准；可稍后重新同步补齐。",
        "核对随服内容","应用随服内容"};

    static void TestI18n(string stringsPath,string i18nCsPath){
        I18n.Configure("zh");
        string raw=File.ReadAllText(stringsPath,Encoding.UTF8);
        if(raw.Length>0&&raw[0]=='\uFEFF')raw=raw.Substring(1);
        string[] lines=raw.Replace("\r\n","\n").Replace('\r','\n').Split('\n');
        var keys=new List<string>();var eng=new List<string>();bool shape=true;
        foreach(string line in lines){
            if(line.Length==0)continue;
            string[] parts=line.Split('\t');
            if(parts.Length!=2||parts[0].Trim().Length==0||parts[1].Trim().Length==0){shape=false;continue;}
            keys.Add(parts[0]);eng.Add(parts[1]);
        }
        That(shape&&keys.Count==30&&keys.Distinct().Count()==30,"i18n-strings.txt holds 30 unique Chinese<TAB>English rows");
        bool noCjk=true;
        foreach(string e in eng)foreach(char c in e){int code=(int)c;if(code>=0x4e00&&code<=0x9fff)noCjk=false;}
        That(noCjk,"every suggested English string is non-empty and free of CJK characters");
        That(ExpectedKeys.All(k=>keys.Contains(k)),"all new UI strings are present in i18n-strings.txt");
        string i18n=File.ReadAllText(i18nCsPath,Encoding.UTF8);
        That(ExpectedKeys.All(k=>i18n.IndexOf("Add(\""+k+"\"",StringComparison.Ordinal)>=0),"all new keys are registered in I18n.cs");
        That(I18n.T("确认继续")=="确认继续"&&I18n.T("随服内容同步")=="随服内容同步"&&I18n.T("已选")=="已选"&&I18n.T("项")=="项","Chinese mode keeps new labels verbatim and existing shared keys resolve");
        I18n.Configure("en");
        That(I18n.T("确认继续")=="Confirm and continue"&&I18n.T("随服内容同步")=="Server content sync"&&I18n.T("本地已修改")=="Locally modified","new content labels switch to English");
        I18n.Configure("zh");
    }

    [STAThread] public static int Main(string[] args){
        try{
            var app=new Application();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            string outDir=args[0];
            string work=IO.Combine(outDir,"content-work");
            if(Directory.Exists(work))Directory.Delete(work,true);
            Directory.CreateDirectory(work);
            string sandbox=IO.Combine(work,"ui");Directory.CreateDirectory(sandbox);
            string stringsPath=args[1];string i18nCsPath=args[2];string shellFile=args[3];
            I18n.Configure("zh");
            Grid shell;
            using(var f=File.OpenRead(shellFile))shell=(Grid)XamlReader.Load(f);
            var w=new MainWindow(shell,sandbox);
            TestLabels();
            TestManualPlan(w);
            string pub;RSACng key=NewKey(out pub);
            try{
                TestPrepare(w,sandbox,pub,key);
                TestPreview(sandbox);
                TestApply(w,sandbox,pub,key);
                TestFailure(w,sandbox);
            }finally{key.Dispose();}
            TestI18n(stringsPath,i18nCsPath);
            Console.WriteLine("Total "+n);
            return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
}
