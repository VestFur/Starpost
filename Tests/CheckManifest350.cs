using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using IO=System.IO.Path;

namespace Starpost {
sealed partial class MainWindow {
    MainWindow(Grid shell,string sandbox){
        preview=true;view=shell;Content=shell;distribution=new Distribution();
        prefs=new Preferences{folder=sandbox,servers=new List<ServerEntry>(),bundled=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="群星驿站 · 本群",address="",version="",source=""},standalone=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="旧优化示例",address="",version="",source=""},theme="dark",language="zh",accent="gold",loginModes=new Dictionary<string,string>()};
        tab=7;Width=1240;Height=760;ApplyAppearance();ConnectLibrary();
        if(GameRoot!=sandbox)throw new IOException("sandbox not selected");
    }
    static void PumpM350(){var frame=new DispatcherFrame();Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));Dispatcher.PushFrame(frame);}
    static void GatherM350(DependencyObject node,StringBuilder sb){
        if(node==null)return;
        var text=node as TextBlock;if(text!=null){sb.AppendLine(text.Text??"");return;}
        var button=node as Button;if(button!=null){var label=button.Content as string;if(label!=null)sb.AppendLine(label);}
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)GatherM350(child,sb);return;}
        var border=node as Border;if(border!=null){if(border.Child!=null)GatherM350(border.Child,sb);return;}
        var headered=node as HeaderedContentControl;if(headered!=null&&headered.Header!=null){var hstr=headered.Header as string;if(hstr!=null)sb.AppendLine(hstr);else{var hchild=headered.Header as DependencyObject;if(hchild!=null)GatherM350(hchild,sb);}}
        var content=node as ContentControl;if(content!=null){var str=content.Content as string;if(str!=null)sb.Append(str).Append('\n');var child=content.Content as DependencyObject;if(child!=null)GatherM350(child,sb);return;}
        var decorator=node as Decorator;if(decorator!=null&&decorator.Child!=null)GatherM350(decorator.Child,sb);
    }
    static string TextsM350(DependencyObject root){var sb=new StringBuilder();GatherM350(root,sb);return sb.ToString();}
    static string PageM350(MainWindow w){return TextsM350(w.UI<StackPanel>("PageHeaderHost"))+"\n"+TextsM350(w.Body);}
    static void GatherAllM350<T>(DependencyObject node,List<T> found) where T:DependencyObject{
        if(node==null)return;var typed=node as T;if(typed!=null)found.Add(typed);
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)GatherAllM350(child,found);return;}
        var border=node as Border;if(border!=null){GatherAllM350(border.Child,found);return;}
        var content=node as ContentControl;if(content!=null){GatherAllM350(content.Content as DependencyObject,found);return;}
        var decorator=node as Decorator;if(decorator!=null)GatherAllM350(decorator.Child,found);
    }
    static List<T> AllM350<T>(DependencyObject node) where T:DependencyObject{var found=new List<T>();GatherAllM350(node,found);return found;}
    static Button ButtonM350(DependencyObject root,string label){foreach(var b in AllM350<Button>(root))if((b.Content as string)==label)return b;return null;}
    static void ClickM350(Button button){if(button==null)throw new Exception("missing button");button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));PumpM350();}
    static bool WaitUntilM350(Func<bool> done,int ms){var end=DateTime.Now.AddMilliseconds(ms);while(DateTime.Now<end){PumpM350();if(done())return true;Thread.Sleep(20);}PumpM350();return done();}
    static string DialogText350(MainWindow w){return TextsM350(w.Dialog)+"\n"+TextsM350(w.UI<StackPanel>("DialogFooter"));}
    static void TestDiscovery350(MainWindow w,string sandbox,string work,byte[] fixture){
        I18n.Configure("zh");w.preview=false;
        w.prefs.servers=new List<ServerEntry>();w.prefs.selected=null;w.prefs.standard=false;w.prefs.solo=false;w.SavePreferences();w.Navigate(3);PumpM350();
        using(var plain=new MockManifest350(null,false)){
            var edit=typeof(MainWindow).GetMethod("EditServer",BindingFlags.Instance|BindingFlags.NonPublic);
            edit.Invoke(w,new object[]{null,null});PumpM350();
            var boxes=AllM350<TextBox>(w.Dialog);var footer=w.UI<StackPanel>("DialogFooter");
            CheckManifest350.That(boxes.Count==4&&boxes[0].Text==""&&boxes[1].Text==""&&ButtonM350(footer,"保存并读取")!=null,"address-only dialog starts with optional name and an empty address");
            boxes[1].Text="127.0.0.1:"+plain.Port;
            ClickM350(ButtonM350(footer,"保存并读取"));
            bool notice=WaitUntilM350(delegate{return DialogText350(w).Contains("未提供随服清单");},9000);
            var saved=w.prefs.servers.FirstOrDefault();
            CheckManifest350.That(notice&&saved!=null&&saved.name=="Starpost R2 test"&&saved.autoName&&String.IsNullOrEmpty(saved.source)&&saved.remoteCheckedAt!=""&&saved.remoteDescription=="Starpost R2 test"&&saved.remoteVersion=="26.4.1"&&saved.remoteOnline==0&&saved.remoteMax==24&&saved.remoteLatency>=0&&saved.remoteManifestCount==0&&saved.status!=null&&saved.status.Contains("在线 0 / 24"),"saving an address alone probes the server and fills name, version, players, latency and status");
            CheckManifest350.That(TextsM350(w.Dialog).Contains("已读取服务器信息。该服务器没有提供可用的随服清单，可在服务器详情中手动同步原版。"),"plain server reports that no server-provided manifest is available");
            w.Dismiss();w.prefs.selected=saved.id;w.serverFocus=saved.id;w.Navigate(3);PumpM350();
            string page=PageM350(w);
            CheckManifest350.That(page.Contains("服务器信息")&&page.Contains("Starpost R2 test")&&page.Contains("在线人数：0 / 24")&&page.Contains("延迟：")&&page.Contains("未提供随服清单"),"server details show the populated remote summary without a manifest URL");
        }
        string pub;using(var key=CheckManifest350.NewKey(out pub)){
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string env=CheckManifest350.Envelope(key,2,42,now-5,now+86400,fixture);
            using(var marked=new MockManifest350(env,false)){
                var target=new ServerEntry{id="eeeeeeeeeeeeeeeeeeeeeeeeeeeeeeee",name="loopback-name",address="127.0.0.1:"+marked.Port,autoName=true,source="",version="",installed=null,selectedMods=new string[0],knownMods=new string[0],installedMods=new Dictionary<string,string>()};
                w.prefs.servers=new List<ServerEntry>{target};w.prefs.selected=target.id;w.prefs.standard=true;w.prefs.solo=false;w.SavePreferences();w.Navigate(3);
                w.DiscoverServer350(target,pub);
                bool plan=WaitUntilM350(delegate{return w.UI<Grid>("PlanOverlay").Visibility==Visibility.Visible;},9000);
                string header=plan?TextsM350(w.UI<StackPanel>("PlanHeader")):"",body=plan?TextsM350(w.UI<StackPanel>("PlanBody")):"";
                CheckManifest350.That(plan&&header.Contains("Starpost R2 test")&&header.Contains("26.4.1")&&header.Contains("在线人数：0 / 24")&&header.Contains("延迟：")&&header.Contains("随服清单 68 项"),"discovery verifies the signed manifest and opens the plan with server name, version, players, latency and 68 items");
                CheckManifest350.That(body.Contains("Fabric API")&&target.remoteManifestCount==68&&target.remoteVersion=="26.4.1"&&target.remoteManifestLoader=="0.20.1"&&File.Exists(target.source)&&File.ReadAllText(IO.Combine(IO.GetDirectoryName(target.source),"seq.last")).Trim()=="42","the discovered manifest is cached and its 68 items render in the selection plan");
                var cancel=ButtonM350(w.UI<StackPanel>("PlanHeader"),"取消");
                ClickM350(cancel);
                bool closed=WaitUntilM350(delegate{return w.work==null&&w.UI<Grid>("PlanOverlay").Visibility!=Visibility.Visible;},9000);
                CheckManifest350.That(closed&&target.remoteManifestCount==68&&String.IsNullOrEmpty(target.installed),"canceling the auto-opened plan leaves the version untouched");
            }
        }
        w.manifestTestKey=null;
    }
    static bool M350Rejects(Action run,string fragment){
        try{run();}catch(InvalidDataException e){return fragment==null||(e.Message??"").Contains(fragment);}
        return false;
    }
    static void TestBundledManifest350(MainWindow w,string work,byte[] fixture){
        I18n.Configure("zh");w.preview=false;
        string pub;
        using(var key=CheckManifest350.NewKey(out pub)){
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string env=CheckManifest350.Envelope(key,2,42,now-5,now+86400,fixture);
            string addr,source;
            using(var marked=new MockManifest350(env,false)){
                addr="127.0.0.1:"+marked.Port;
                var bundled=w.prefs.bundled;
                w.prefs.servers=new List<ServerEntry>();w.prefs.selected=null;w.prefs.standard=false;w.prefs.solo=false;
                bundled.name="群星驿站 · 本群";bundled.address=addr;bundled.source=BuiltIn.Station;bundled.version="";bundled.autoName=false;
                bundled.installed=null;bundled.loader="";bundled.count=0;bundled.digest=null;bundled.localRelease=null;
                bundled.knownMods=new string[0];bundled.selectedMods=new string[0];bundled.installedMods=new Dictionary<string,string>();bundled.personal=new PersonalChoice[0];
                bundled.offlineProof=null;bundled.syncReceipt=null;bundled.remoteCheckedAt=null;bundled.remoteDescription=null;bundled.remoteVersion=null;
                bundled.remoteOnline=0;bundled.remoteMax=0;bundled.remoteLatency=0;bundled.remoteManifestCount=0;bundled.remoteManifestVersion=null;bundled.remoteManifestLoader=null;
                bundled.feedNote=null;bundled.announcement=null;bundled.status=null;
                w.prefs.stationAddress=addr;w.SavePreferences();w.Navigate(3);PumpM350();
                string page=PageM350(w);
                CheckManifest350.That(page.Contains("随服清单：只填写地址即可读取。")&&page.Contains("读取随服清单并同步"),"bundled address with legacy source explains address-based manifest and offers read-and-sync");
                w.manifestTestKey=pub;
                w.SyncServer(false,false,false,true);
                bool plan=WaitUntilM350(delegate{return w.UI<Grid>("PlanOverlay").Visibility==Visibility.Visible;},12000);
                string header=plan?TextsM350(w.UI<StackPanel>("PlanHeader")):"",body=plan?TextsM350(w.UI<StackPanel>("PlanBody")):"";
                string cacheId=ServerManifestChannel.EndpointCacheId(addr);
                string expectedSource=IO.Combine(IO.Combine(IO.Combine(w.GameRoot,"server-manifests"),cacheId),"station-000000000042.json");
                source=bundled.source;
                CheckManifest350.That(plan&&header.Contains("68")&&header.Contains("26.4.1")&&body.Contains("Fabric API")&&String.Equals(source,expectedSource,StringComparison.OrdinalIgnoreCase)&&File.Exists(expectedSource)&&File.ReadAllText(IO.Combine(IO.GetDirectoryName(expectedSource),"seq.last")).Trim()=="42","legacy bundled source syncs the address-bound signed 68-item manifest and caches it by endpoint");
                ClickM350(ButtonM350(w.UI<StackPanel>("PlanHeader"),"取消"));
                bool closed=WaitUntilM350(delegate{return w.work==null&&w.UI<Grid>("PlanOverlay").Visibility!=Visibility.Visible;},9000);
                CheckManifest350.That(closed&&bundled.installed==null,"canceling the bundled manifest plan leaves installed content untouched");
                w.prefs.stationAddress=addr;w.NormalizeServers();
                CheckManifest350.That(String.Equals(bundled.source,source,StringComparison.OrdinalIgnoreCase)&&bundled.address==addr,"normalization preserves the address-bound cached manifest source");
                w.prefs.servers=new List<ServerEntry>();w.prefs.selected=null;w.prefs.standard=false;w.prefs.solo=false;
                bundled.source=BuiltIn.Station;bundled.remoteCheckedAt=null;bundled.remoteManifestCount=0;w.prefs.stationAddress=addr;w.SavePreferences();w.Navigate(3);PumpM350();
                w.DiscoverServer350(bundled,pub);
                bool discovered=WaitUntilM350(delegate{return w.UI<Grid>("PlanOverlay").Visibility==Visibility.Visible;},12000);
                string discHeader=discovered?TextsM350(w.UI<StackPanel>("PlanHeader")):"";
                CheckManifest350.That(discovered&&discHeader.Contains("68")&&bundled.remoteManifestCount==68&&String.Equals(bundled.source,source,StringComparison.OrdinalIgnoreCase),"bundled discovery reads the address manifest, stores it by endpoint and opens the 68-item plan");
                if(discovered){ClickM350(ButtonM350(w.UI<StackPanel>("PlanHeader"),"取消"));WaitUntilM350(delegate{return w.work==null&&w.UI<Grid>("PlanOverlay").Visibility!=Visibility.Visible;},9000);}
            }
            var b=w.prefs.bundled;
            b.source=BuiltIn.Station;b.remoteManifestCount=0;b.installed=null;w.prefs.stationAddress=addr;w.SavePreferences();
            w.SyncServer(false,false,false,true);
            bool offline=WaitUntilM350(delegate{return w.UI<Grid>("PlanOverlay").Visibility==Visibility.Visible;},12000);
            string offlineHeader=offline?TextsM350(w.UI<StackPanel>("PlanHeader")):"";
            CheckManifest350.That(offline&&offlineHeader.Contains("68")&&File.Exists(b.source)&&File.Exists(Path.Combine(Path.GetDirectoryName(b.source),"seq.last")),"unreachable bundled server falls back to its verified address cache instead of the legacy 27-item channel");
            if(offline){ClickM350(ButtonM350(w.UI<StackPanel>("PlanHeader"),"取消"));WaitUntilM350(delegate{return w.work==null&&w.UI<Grid>("PlanOverlay").Visibility!=Visibility.Visible;},9000);}
            using(var plain=new MockManifest350(null,false)){
                string emptyAddr="127.0.0.1:"+plain.Port;
                b.address=emptyAddr;w.prefs.stationAddress=emptyAddr;b.source=BuiltIn.Station;b.installed=null;b.remoteCheckedAt=null;b.syncReceipt=null;b.offlineProof=null;b.remoteManifestCount=0;
                w.SavePreferences();w.Navigate(3);PumpM350();
                w.SyncServer(false,false,false,true);
                bool failed=WaitUntilM350(delegate{return w.work==null&&DialogText350(w).Contains("服务器未提供随服清单，且本机没有可用缓存");},10000);
                CheckManifest350.That(failed&&!File.Exists(IO.Combine(w.GameRoot,"server-manifests",ServerManifestChannel.EndpointCacheId(emptyAddr),"seq.last")),"bundled plain server without cache reports an explicit error instead of silently using old bundled 27 items");
                w.Dismiss();
            }
            string id=ServerManifestChannel.EndpointCacheId(addr);
            CheckManifest350.That(id==ServerManifestChannel.EndpointCacheId("  "+addr.ToUpperInvariant()+" ")&&id!=ServerManifestChannel.EndpointCacheId(addr+"x"),"endpoint cache ids are stable and address-specific");
            string root=IO.Combine(w.GameRoot,"server-manifests");
            CheckManifest350.That(String.Equals(ServerManifestChannel.Cached(root,id,pub),source,StringComparison.OrdinalIgnoreCase),"Cached reloads the verified station for an endpoint id");
            CheckManifest350.That(M350Rejects(delegate{ServerManifestChannel.Cached(root,id,ServerManifestChannel.PublicKey);},"签名"),"Cached rejects a manifest whose signature does not match the requested key");
            string badRoot=IO.Combine(work,"bad-cached-root");
            string partial=IO.Combine(badRoot,id);Directory.CreateDirectory(partial);
            File.WriteAllText(IO.Combine(partial,"seq.last"),"42");File.Copy(IO.Combine(IO.GetDirectoryName(source),"envelope-000000000042.json"),IO.Combine(partial,"envelope-000000000042.json"));
            CheckManifest350.That(M350Rejects(delegate{ServerManifestChannel.Cached(badRoot,id,pub);},"不完整"),"Cached rejects an incomplete cache");
            string bad=IO.Combine(work,"bad-cached-tamper",id);Directory.CreateDirectory(bad);
            File.WriteAllText(IO.Combine(bad,"seq.last"),"42");
            File.Copy(source,IO.Combine(bad,IO.GetFileName(source)));
            File.WriteAllText(IO.Combine(bad,IO.GetFileName(source)),"{}");
            CheckManifest350.That(M350Rejects(delegate{ServerManifestChannel.Cached(IO.Combine(work,"bad-cached-tamper"),id,pub);},null),"Cached rejects a tampered station file");
            w.manifestTestKey=null;
        }
    }
    public static void TestManifest350(string work,string shellFile,byte[] fixture){
        string sandbox=IO.Combine(work,"ui");Directory.CreateDirectory(sandbox);
        Grid shell;using(var f=File.OpenRead(shellFile))shell=(Grid)XamlReader.Load(f);
        var w=new MainWindow(shell,sandbox);w.preview=false;I18n.Configure("zh");
        string dead="127.0.0.1:"+CheckManifest350.DeadPort();
        string autoId="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa",blankId="bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb",manualId="cccccccccccccccccccccccccccccccc",localId="dddddddddddddddddddddddddddddddd";
        var auto=new ServerEntry{id=autoId,name="自动清单服",address=dead,version="",source=IO.Combine(w.GameRoot,"server-manifests",autoId,"station-000000000001.json"),installed=null,selectedMods=new string[0],knownMods=new string[0],installedMods=new Dictionary<string,string>()};
        var blank=new ServerEntry{id=blankId,name="仅地址服",address=dead,version="",source="",installed=null,selectedMods=new string[0],knownMods=new string[0],installedMods=new Dictionary<string,string>()};
        var manual=new ServerEntry{id=manualId,name="手动清单服",address=dead,version="",source="https://example.com/releases/manual/station.json",installed=null,selectedMods=new string[0],knownMods=new string[0],installedMods=new Dictionary<string,string>()};
        var local=new ServerEntry{id=localId,name="本地清单服",address=dead,version="",source=IO.Combine(work,"manual-local.json"),installed=null,selectedMods=new string[0],knownMods=new string[0],installedMods=new Dictionary<string,string>()};
        w.prefs.servers=new List<ServerEntry>{auto,blank,manual,local};
        w.prefs.standard=true;w.prefs.solo=false;w.prefs.selected=autoId;w.serverFocus=autoId;
        w.Navigate(3);shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();PumpM350();
        string text=PageM350(w);
        CheckManifest350.That(text.Contains("随服清单")&&text.Contains("随服清单 · 同步时重新读取")&&text.Contains("选择内容并同步")&&!text.Contains("读取随服清单并同步"),"auto-cached server shows server-provided manifest kind/status and waits for confirmation");
        auto.installed="26.4.1";auto.loader="0.20.1";auto.count=68;w.prefs.selected=autoId;w.serverFocus=autoId;w.Navigate(3);text=PageM350(w);
        CheckManifest350.That(text.Contains("预览更新与调整")&&text.Contains("随服清单 · 同步时重新读取")&&text.Contains("68"),"auto-cached server with installed version offers preview updates");
        w.prefs.selected=blankId;w.serverFocus=blankId;w.Navigate(3);text=PageM350(w);
        CheckManifest350.That(text.Contains("读取随服清单并同步")&&text.Contains("随服清单：同步时读取。服务器未提供清单时按原版同步。")&&text.Contains("仅地址服"),"address-only server explains automatic manifest read and offers matching primary action");
        w.prefs.selected=manualId;w.serverFocus=manualId;w.Navigate(3);text=PageM350(w);
        CheckManifest350.That(text.Contains("服主清单")&&text.Contains("同步时检查服主清单")&&text.Contains("选择内容并同步")&&!text.Contains("读取随服清单并同步")&&!text.Contains("随服清单：同步时读取"),"manual HTTPS source keeps existing owner-manifest labels");
        w.prefs.selected=localId;w.serverFocus=localId;w.Navigate(3);text=PageM350(w);
        CheckManifest350.That(text.Contains("使用本地清单")&&text.Contains("选择内容并同步")&&!text.Contains("读取随服清单并同步")&&!text.Contains("随服清单：同步时读取"),"manual local source keeps local-manifest labels");
        w.prefs.language="en";w.ApplyPreferences();
        CheckManifest350.That(I18n.T("读取随服清单并同步")=="Read server manifest and sync"&&I18n.T("随服清单 · 同步时重新读取")=="Server-provided manifest · Read again on sync"&&I18n.T("随服清单：同步时读取。服务器未提供清单时按原版同步。")=="Server manifest: read on sync. If none is provided, sync vanilla.","new manifest labels have English translations");
        auto.installed=null;w.prefs.selected=autoId;w.serverFocus=autoId;w.Navigate(3);text=PageM350(w);
        CheckManifest350.That(text.Contains("Server-provided manifest · Read again on sync")&&text.Contains("Server-provided manifest"),"auto-cached server renders English status in English UI");
        w.prefs.selected=blankId;w.serverFocus=blankId;w.Navigate(3);text=PageM350(w);
        CheckManifest350.That(text.Contains("Read server manifest and sync")&&text.Contains("Server manifest: read on sync. If none is provided, sync vanilla."),"address-only server renders English automatic-manifest guidance");
        w.prefs.selected=w.prefs.bundled.id;w.serverFocus=null;w.Navigate(3);text=PageM350(w);
        CheckManifest350.That(text.Contains("This group  ·  26.4.1")&&!text.Contains("本群"),"bundled server label follows the selected language");
        w.prefs.language="zh";w.ApplyPreferences();
        TestDiscovery350(w,sandbox,work,fixture);
        TestBundledManifest350(w,work,fixture);
        w.pingStop.Cancel();
    }
}
internal sealed class MockManifest350 : IDisposable {
    readonly TcpListener listener;readonly string status;readonly bool silent;volatile bool stop;int connections;
    internal readonly int Port;
    internal int Connections{get{return Thread.VolatileRead(ref connections);}}
    internal MockManifest350(string envJson,bool silent){
        this.silent=silent;
        status="{\"version\":{\"name\":\"26.4.1\",\"protocol\":779},\"players\":{\"max\":24,\"online\":0},\"description\":{\"text\":\"Starpost R2 test\"}"+(envJson==null?"":",\"starpost:manifest\":"+envJson)+"}";
        listener=new TcpListener(IPAddress.Loopback,0);listener.Start();Port=((IPEndPoint)listener.LocalEndpoint).Port;
        var t=new Thread(Loop);t.IsBackground=true;t.Start();
    }
    void Loop(){
        while(!stop){
            TcpClient c=null;try{c=listener.AcceptTcpClient();}catch{break;}
            Interlocked.Increment(ref connections);
            var captured=c;ThreadPool.QueueUserWorkItem(delegate(object unused){Handle(captured);});
        }
    }
    static int One(Stream s){int b=s.ReadByte();if(b<0)throw new EndOfStreamException();return b;}
    static long VarRead(Stream s){long v=0;for(int shift=0;shift<=28;shift+=7){int b=One(s);v|=(long)(b&127)<<shift;if((b&128)==0)return v;}throw new InvalidDataException();}
    static void Var(Stream s,long n){uint v=unchecked((uint)n);while(v>=128){s.WriteByte((byte)(v|128));v>>=7;}s.WriteByte((byte)v);}
    static void Skip(Stream s,long n){for(long i=0;i<n;i++)One(s);}
    void Handle(TcpClient client){
        try{
            using(client){
                if(silent){Thread.Sleep(1600);return;}
                using(var s=client.GetStream()){
                    s.ReadTimeout=1500;s.WriteTimeout=1500;
                    long handshake=VarRead(s);Skip(s,handshake);
                    long request=VarRead(s);Skip(s,request);
                    byte[] json=new UTF8Encoding(false).GetBytes(status);
                    var packet=new MemoryStream();Var(packet,0);Var(packet,json.Length);packet.Write(json,0,json.Length);
                    byte[] p=packet.ToArray();Var(s,p.Length);s.Write(p,0,p.Length);s.Flush();
                    try{
                        long n=VarRead(s);if(n<0||n>32)return;byte[] body=new byte[n];for(long i=0;i<n;i++)body[i]=(byte)One(s);
                        Var(s,n);s.Write(body,0,body.Length);s.Flush();
                    }catch{}
                }
            }
        }catch{}
    }
    public void Dispose(){stop=true;try{listener.Stop();}catch{}}
}
static class CheckManifest350 {
    static int n;
    static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    internal static void That(bool condition,string what){if(!condition)throw new Exception("CHECK FAILED: "+what);n++;Console.WriteLine("PASS "+what);}
    internal static int DeadPort(){var l=new TcpListener(IPAddress.Loopback,0);l.Start();int p=((IPEndPoint)l.LocalEndpoint).Port;l.Stop();return p;}
    static string Hex(byte[] b){var sb=new StringBuilder(b.Length*2);for(int i=0;i<b.Length;i++)sb.Append(b[i].ToString("x2",Inv));return sb.ToString();}
    static string Digest(byte[] b){using(var h=SHA256.Create())return Hex(h.ComputeHash(b));}
    internal static RSACng NewKey(out string pub){var r=new RSACng(3072);pub=Convert.ToBase64String(r.Key.Export(CngKeyBlobFormat.GenericPublicBlob));return r;}
    internal static string Envelope(RSACng key,int version,long seq,long issued,long until,byte[] station,string release="r2-all"){
        string schema=version==2?ServerManifestChannel.Schema2:ServerManifestChannel.Schema;
        string payload;
        if(version==2){
            using(var raw=new MemoryStream()){
                using(var gz=new GZipStream(raw,CompressionLevel.Optimal,true))gz.Write(station,0,station.Length);
                payload=Convert.ToBase64String(raw.ToArray());
            }
        }else payload=Utf.GetString(station);
        string digest=Digest(station);
        byte[] sig=key.SignData(ServerManifestChannel.SigningText(schema,release,seq,issued,until,digest),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        var map=new Dictionary<string,object>{{"schema",schema},{"release",release},{"seq",seq},{"issued",issued},{"until",until},{"payloadSha256",digest},{"payload",payload},{"signature",Convert.ToBase64String(sig)}};
        return new JavaScriptSerializer().Serialize(map);
    }
    static Dictionary<string,object> Decode(string json){return (Dictionary<string,object>)new JavaScriptSerializer().DeserializeObject(json);}
    static string SetField(string json,string key,object value){var m=Decode(json);m[key]=value;return new JavaScriptSerializer().Serialize(m);}
    static string RemoveField(string json,string key){var m=Decode(json);m.Remove(key);return new JavaScriptSerializer().Serialize(m);}
    static string FlipSignature(string json){
        var m=Decode(json);byte[] sig=Convert.FromBase64String((string)m["signature"]);sig[sig.Length-1]^=1;m["signature"]=Convert.ToBase64String(sig);return new JavaScriptSerializer().Serialize(m);
    }
    static string TruncateSignature(string json){
        var m=Decode(json);byte[] sig=Convert.FromBase64String((string)m["signature"]);m["signature"]=Convert.ToBase64String(sig.Take(sig.Length-1).ToArray());return new JavaScriptSerializer().Serialize(m);
    }
    static bool Rejects(Action run,string fragment){
        try{run();}catch(InvalidDataException e){if(fragment==null||(e.Message??"").Contains(fragment))return true;Console.WriteLine("REJECT-DETAIL "+e.Message);return false;}catch(Exception e){Console.WriteLine("REJECT-TYPE "+e.GetType().FullName+": "+e.Message);return false;}
        return false;
    }
    static byte[] Synthetic(byte[] fixture,int count,int sizeEach){
        var root=(Dictionary<string,object>)new JavaScriptSerializer{MaxJsonLength=262144}.DeserializeObject(Utf.GetString(fixture));
        var original=(object[])root["mods"];var first=(Dictionary<string,object>)original[0];
        var list=new List<object>();
        for(int i=0;i<count;i++){
            var m=new Dictionary<string,object>();
            if(i<original.Length){
                var src=(Dictionary<string,object>)original[i];
                foreach(string key in new[]{"id","version","file","url","sha1","sha256","sha512","name","category"})m[key]=src[key];
            }else{
                string pid="E"+i.ToString("X7",Inv),vid="V"+i.ToString("X7",Inv),file="extra-"+i.ToString(Inv)+".jar";
                m["id"]="extra-"+i.ToString(Inv);m["version"]="1.0.0";m["file"]=file;
                m["url"]="https://cdn.modrinth.com/data/"+pid+"/versions/"+vid+"/"+file;
                m["sha1"]=first["sha1"];m["sha256"]=first["sha256"];m["sha512"]=first["sha512"];
                m["name"]="Extra "+i.ToString(Inv);m["category"]="other";
            }
            m["size"]=sizeEach;m["side"]="both";m["requires"]=new object[0];m["conflicts"]=new object[0];
            list.Add(m);
        }
        root["mods"]=list.ToArray();
        return Utf.GetBytes(new JavaScriptSerializer{MaxJsonLength=262144}.Serialize(root));
    }
    public static void Run(string work,byte[] fixture,string productionEnvelope){
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string pub,pub2;using(var key=NewKey(out pub))using(var other=NewKey(out pub2)){
            string env=Envelope(key,2,7,now-5,now+86400,fixture);
            var v=ServerManifestChannel.Verify(env,"127.0.0.1:1",0,true,pub);
            That(v.Seq==7&&v.Release=="r2-all"&&v.Pack.Items.Length==68&&v.Pack.Count>0&&v.Pack.Count<=128&&v.Pack.Minecraft=="26.4.1"&&v.Pack.Loader=="0.20.1","v2 envelope verifies with 3072-bit test key and parses 68-item station");
            That(ServerManifest.Trusted(v.Pack)&&v.Pack.Items.Count(x=>x.Project!=null)==68,"parsed 68-item station is trusted and keeps every item");
            var tinyMod=new Dictionary<string,object>();
            tinyMod["id"]="tiny";tinyMod["name"]="Tiny Mod";tinyMod["version"]="1.0.0";tinyMod["category"]="other";tinyMod["file"]="one.jar";
            tinyMod["url"]="https://cdn.modrinth.com/data/ABCDEFGH/versions/ABCDEFGH/one.jar";tinyMod["size"]=1024;
            tinyMod["sha1"]=new string('a',40);tinyMod["sha256"]=new string('c',64);tinyMod["sha512"]=new string('b',128);
            tinyMod["side"]="both";tinyMod["requires"]=new object[0];tinyMod["conflicts"]=new object[0];
            var tinyRoot=new Dictionary<string,object>();tinyRoot["schema"]=4;tinyRoot["name"]="Tiny";tinyRoot["release"]="tiny-1";
            tinyRoot["minecraft"]="26.4.1";tinyRoot["fabric"]="0.20.1";tinyRoot["mods"]=new object[]{tinyMod};
            byte[] tinyBytes=Utf.GetBytes(new JavaScriptSerializer().Serialize(tinyRoot));
            string env1=Envelope(key,1,8,now-5,now+86400,tinyBytes);
            var v1=ServerManifestChannel.Verify(env1,"station-test",0,true,pub);
            That(v1.Seq==8&&v1.Pack.Items.Length==1&&v1.Pack.Name=="Tiny"&&v1.Release=="r2-all"&&ServerManifest.Trusted(v1.Pack),"v1 envelope still verifies and parses");
            string expired=Envelope(key,2,9,now-1000,now-10,fixture);
            That(Rejects(delegate{ServerManifestChannel.Verify(expired,"x",0,true,pub);},"过期"),"expired envelope rejected when fresh verification is required");
            That(ServerManifestChannel.Verify(expired,"x",0,false,pub).Seq==9,"fresh=false allows a cached expired envelope after signature verification");
            string future=Envelope(key,2,10,now+400,now+400+3600,fixture);
            That(Rejects(delegate{ServerManifestChannel.Verify(future,"x",0,true,pub);},"时间窗口"),"issued time more than 300 seconds ahead rejected");
            string longLife=Envelope(key,2,11,now-5,now-5+ServerManifestChannel.MaxLicense+1,fixture);
            That(Rejects(delegate{ServerManifestChannel.Verify(longLife,"x",0,true,pub);},"时间窗口"),"validity longer than 90 days rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(env,"x",8,true,pub);},"回退"),"envelope below seq.last rejected");
            string huge=Envelope(key,2,1000000000000L,now-5,now+86400,fixture);
            That(Rejects(delegate{ServerManifestChannel.Verify(huge,"x",0,true,pub);},"回退"),"seq above 999999999999 rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(SetField(env,"seq",8),"x",0,true,pub);},"签名"),"tampered seq without a new signature rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(SetField(env,"payloadSha256",new string('0',64)),"x",0,true,pub);},"摘要"),"modified digest rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(FlipSignature(env),"x",0,true,pub);},"签名"),"flipped signature byte rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(TruncateSignature(env),"x",0,true,pub);},"签名长度"),"non-384-byte signature rejected");
            string wrongKey=Envelope(other,2,7,now-5,now+86400,fixture);
            That(Rejects(delegate{ServerManifestChannel.Verify(wrongKey,"x",0,true,pub);},"签名"),"envelope signed by another key rejected");
            string wrongRelease=Envelope(key,2,7,now-5,now+86400,fixture,"other-release");
            That(Rejects(delegate{ServerManifestChannel.Verify(wrongRelease,"x",0,true,pub);},"不属于当前群"),"release other than r2-all rejected");
            string badSchema=SetField(env,"schema","starpost.manifest/3");
            That(Rejects(delegate{ServerManifestChannel.Verify(badSchema,"x",0,true,pub);},"版本不受支持"),"unknown envelope schema rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(RemoveField(env,"release"),"x",0,true,pub);},"缺少字段"),"missing required field rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify("{broken","x",0,true,pub);},"格式无效"),"malformed JSON rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify("[]","x",0,true,pub);},"不是对象"),"non-object JSON rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(new string(' ',ServerManifestChannel.Limit+1),"x",0,true,pub);},"长度无效"),"envelope above 24000 bytes rejected");
            string badGzip=SetField(env,"payload",Convert.ToBase64String(Utf.GetBytes("not a gzip payload")));
            That(Rejects(delegate{ServerManifestChannel.Verify(badGzip,"x",0,true,pub);},"压缩载荷"),"invalid gzip payload rejected");
            byte[] big=new byte[300000];
            string tooBig=Envelope(key,2,7,now-5,now+86400,big);
            That(tooBig.Length<=ServerManifestChannel.Limit&&Rejects(delegate{ServerManifestChannel.Verify(tooBig,"x",0,true,pub);},"载荷过大"),"gzip payload expanding beyond 262144 bytes rejected");

            byte[] syn68=Synthetic(fixture,68,15000000);
            var p68=ServerManifest.ParseStation(syn68,"synthetic-68.json");
            That(p68.Items.Length==68&&p68.Count==68&&p68.Items.All(x=>x.Required&&x.Selected)&&ServerManifest.Trusted(p68),"68 required items accepted and selected above the old 64-item limit");
            long total68=68L*15000000L;
            That(total68>536870912L&&total68<=1073741824L,"selection total test lies between old 512 MiB and new 1 GiB limits");
            byte[] syn128=Synthetic(fixture,128,1000);
            var p128=ServerManifest.ParseStation(syn128,"synthetic-128.json");
            That(p128.Items.Length==128&&p128.Count==128&&ServerManifest.Trusted(p128),"128 required items accepted at the new item limit");
            That(Rejects(delegate{ServerManifest.ParseStation(Synthetic(fixture,129,1000),"synthetic-129.json");},"1 至 128"),"129 items rejected with the updated 128-item message");
            That(Rejects(delegate{ServerManifest.ParseStation(Synthetic(fixture,68,16000000),"synthetic-big.json");},"1 GiB"),"selection exceeding 1 GiB rejected with the updated limit message");

            using(var plain=new MockManifest350(null,false)){
                string m;string text=ServerPing.QueryWithManifest("127.0.0.1:"+plain.Port,new CancellationTokenSource(5000).Token,out m);
                That(text.StartsWith("在线 0 / 24 人")&&m==null,"plain Minecraft status returns normal text and no manifest");
            }
            using(var marked=new MockManifest350(env,false)){
                string m;string endpoint="127.0.0.1:"+marked.Port;string text=ServerPing.QueryWithManifest(endpoint,new CancellationTokenSource(5000).Token,out m);
                That(text.StartsWith("在线 0 / 24 人")&&!String.IsNullOrEmpty(m),"Minecraft status extracts starpost:manifest beside normal status fields");
                var q=ServerManifestChannel.Verify(m,endpoint,0,true,pub);
                That(q.Seq==7&&q.Pack.Items.Length==68,"extracted manifest verifies and yields the complete station");
            }
            using(var markedNull=new MockManifest350("null",false)){
                string m;string text=ServerPing.QueryWithManifest("127.0.0.1:"+markedNull.Port,new CancellationTokenSource(5000).Token,out m);
                That(text.StartsWith("在线 0 / 24 人")&&m==null,"null manifest field falls back without error");
            }

            string gameRoot=IO.Combine(work,"game");Directory.CreateDirectory(gameRoot);
            string cache=IO.Combine(gameRoot,"server-manifests");string id="0123456789abcdef0123456789abcdef";string dir=IO.Combine(cache,id);
            string source1=IO.Combine(dir,"station-000000000001.json"),source2=IO.Combine(dir,"station-000000000002.json"),source3=IO.Combine(dir,"station-000000000003.json");
            string env1s=Envelope(key,2,1,now-5,now+86400,fixture),env2s=Envelope(key,2,2,now-4,now+86400,fixture),env3s=Envelope(key,2,3,now-3,now+86400,fixture);
            using(var first=new MockManifest350(env1s,false)){
                string got=MainWindow.RefreshServerSource("127.0.0.1:"+first.Port,gameRoot,id,"",new CancellationTokenSource(5000).Token,pub);
                That(got==source1&&File.Exists(source1)&&File.Exists(IO.Combine(dir,"envelope-000000000001.json"))&&File.ReadAllText(IO.Combine(dir,"seq.last")).Trim()=="1","first sync with blank source fetches, verifies and caches seq1");
                var fromCache=ServerManifest.ParseStation(File.ReadAllBytes(got),got);
                That(fromCache.Items.Length==68&&ServerManifest.Trusted(fromCache),"cached station file reloads and is trusted");
            }
            using(var second=new MockManifest350(env2s,false)){
                string got=MainWindow.RefreshServerSource("127.0.0.1:"+second.Port,gameRoot,id,source1,new CancellationTokenSource(5000).Token,pub);
                That(got==source2&&File.Exists(source1)&&File.Exists(source2)&&File.ReadAllText(IO.Combine(dir,"seq.last")).Trim()=="2","auto-cached source refreshes to seq2 while keeping previous payload");
            }
            using(var third=new MockManifest350(env3s,false)){
                string got=MainWindow.RefreshServerSource("127.0.0.1:"+third.Port,gameRoot,id,source2,new CancellationTokenSource(5000).Token,pub);
                That(got==source3&&File.Exists(source2)&&File.Exists(source3)&&!File.Exists(source1)&&File.ReadAllText(IO.Combine(dir,"seq.last")).Trim()=="3","seq3 refreshes source, keeps newest and previous generation, prunes seq1");
            }
            string kept=MainWindow.RefreshServerSource("127.0.0.1:"+DeadPort(),gameRoot,id,source3,new CancellationTokenSource(5000).Token,pub);
            That(kept==source3&&File.Exists(source3)&&File.ReadAllText(IO.Combine(dir,"seq.last")).Trim()=="3","unreachable server keeps the last cached source and seq.last");
            using(var plain=new MockManifest350(null,false)){
                string got=MainWindow.RefreshServerSource("127.0.0.1:"+plain.Port,gameRoot,id,source3,new CancellationTokenSource(5000).Token,pub);
                That(got==source3&&File.Exists(source3),"server without manifest field keeps the previous cached source");
            }
            using(var blankPlain=new MockManifest350(null,false)){
                string got=MainWindow.RefreshServerSource("127.0.0.1:"+blankPlain.Port,"C:/unused-root-should-not-create",id,"",new CancellationTokenSource(5000).Token,pub);
                That(got=="","plain server with blank source stays blank and falls back to existing vanilla flow");
            }
            string badEnv=FlipSignature(Envelope(key,2,4,now-2,now+86400,fixture));
            string seqBefore=File.ReadAllText(IO.Combine(dir,"seq.last"));
            using(var bad=new MockManifest350(badEnv,false)){
                bool rejected=Rejects(delegate{MainWindow.RefreshServerSource("127.0.0.1:"+bad.Port,gameRoot,id,source3,new CancellationTokenSource(5000).Token,pub);},"签名");
                That(rejected&&File.Exists(source3)&&File.Exists(source2)&&File.ReadAllText(IO.Combine(dir,"seq.last"))==seqBefore&&!File.Exists(IO.Combine(dir,"station-000000000004.json")),"bad signature throws and leaves old source, seq.last and cache untouched");
            }
            using(var emptyBad=new MockManifest350(badEnv,false)){
                string blank="";bool rejected=Rejects(delegate{blank=MainWindow.RefreshServerSource("127.0.0.1:"+emptyBad.Port,IO.Combine(work,"bad-root"),id,"",new CancellationTokenSource(5000).Token,pub);},"签名");
                That(rejected&&blank==""&&!Directory.Exists(IO.Combine(work,"bad-root","server-manifests",id)),"bad manifest with blank source throws without accepting or caching it");
            }
            using(var rollback=new MockManifest350(env2s,false)){
                That(Rejects(delegate{MainWindow.RefreshServerSource("127.0.0.1:"+rollback.Port,gameRoot,id,source3,new CancellationTokenSource(5000).Token,pub);},"回退")&&File.ReadAllText(IO.Combine(dir,"seq.last"))=="3"&&File.Exists(source3),"server rolling back from seq3 to seq2 is rejected without overwriting cache");
            }
            using(var manualMock=new MockManifest350(Envelope(key,2,5,now-1,now+86400,fixture),false)){
                string manual="https://example.com/manual/station.json";string got=MainWindow.RefreshServerSource("127.0.0.1:"+manualMock.Port,gameRoot,id,manual,new CancellationTokenSource(5000).Token,pub);
                That(got==manual&&manualMock.Connections==0&&File.ReadAllText(IO.Combine(dir,"seq.last"))=="3","manual HTTPS source is never probed or overwritten");
            }
            using(var localMock=new MockManifest350(Envelope(key,2,5,now-1,now+86400,fixture),false)){
                string manual=IO.Combine(gameRoot,"manual-owner.json");string got=MainWindow.RefreshServerSource("127.0.0.1:"+localMock.Port,gameRoot,id,manual,new CancellationTokenSource(5000).Token,pub);
                That(got==manual&&localMock.Connections==0,"manual local source is never probed or overwritten");
            }
            using(var slow=new MockManifest350(null,true)){
                bool cancelled=false;using(var cts=new CancellationTokenSource(200)){
                    try{MainWindow.RefreshServerSource("127.0.0.1:"+slow.Port,gameRoot,id,source3,cts.Token,pub);}catch(OperationCanceledException){cancelled=true;}
                }
                That(cancelled&&File.Exists(source3)&&File.ReadAllText(IO.Combine(dir,"seq.last"))=="3","cancellation propagates OperationCanceledException and keeps the old cache");
            }
            That(ServerManifestChannel.IsAutoCachedSource(gameRoot,id,source3),"cache source inside server-manifests/id is recognized as automatic");
            That(!ServerManifestChannel.IsAutoCachedSource(gameRoot,id,IO.Combine(gameRoot,"server-manifests",id+"x","station-000000000003.json")),"sibling id prefix is not treated as automatic cache source");
            That(!ServerManifestChannel.IsAutoCachedSource(gameRoot,id,"https://example.com/station.json")&&!ServerManifestChannel.IsAutoCachedSource(gameRoot,id,IO.Combine(gameRoot,"manual.json")),"non-cache sources are not treated as automatic cache source");
            That(Rejects(delegate{ServerManifestChannel.Verify(env,"x",0,true,ServerManifestChannel.PublicKey);},"签名"),"production public key rejects an envelope signed by the temporary test key");
            string production=File.ReadAllText(productionEnvelope,Utf);
            string productionCache=IO.Combine(work,"production-cache","server-manifests");
            string productionStation=ServerManifestChannel.StoreManifest(production,"mc.thsown.cfd",productionCache,"prodserver",new CancellationTokenSource(5000).Token);
            var productionPack=ServerManifest.ParseStation(File.ReadAllBytes(productionStation),productionStation);
            That(productionStation.EndsWith("station-000000000002.json")&&File.ReadAllText(IO.Combine(IO.GetDirectoryName(productionStation),"seq.last")).Trim()=="2"&&productionPack.Items.Length==68&&ServerManifest.Trusted(productionPack),"production-signed r2-all seq2 envelope caches through the default embedded key and yields 68 items");
        }
    }
    [STAThread] public static int Main(string[] args){
        try{
            var app=new Application();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            string work=IO.Combine(args[0],"manifest-work");if(Directory.Exists(work))Directory.Delete(work,true);Directory.CreateDirectory(work);
            byte[] fixture=File.ReadAllBytes(args[1]);
            MainWindow.TestManifest350(work,args[2],fixture);
            Run(work,fixture,args[3]);
            Console.WriteLine("Total "+n);return 0;
        }catch(Exception ex){try{File.WriteAllText(IO.Combine(args[0],"test-error.txt"),ex.ToString(),new UTF8Encoding(false));}catch{}Console.Error.WriteLine(ex);return 1;}
    }
}
}
