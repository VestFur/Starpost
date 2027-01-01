using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Starpost {
sealed partial class MainWindow {
    MainWindow(Grid shell,string sandbox){
        preview=true;view=shell;Content=shell;distribution=new Distribution();
        prefs=new Preferences{folder=sandbox,servers=new List<ServerEntry>(),bundled=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="群星驿站 · 本群",address="",version="",source=""},standalone=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="旧优化示例",address="",version="",source=""}};tab=7;
        if(GameRoot!=sandbox)throw new IOException("sandbox not selected");
        Width=1240;Height=760;ConnectLibrary();
    }
    internal static string TextsAllDiag(MainWindow w){var dlg=w.Dialog;return CheckDiag.TextsDiag(dlg)+"\n"+CheckDiag.TextsDiag(w.UI<StackPanel>("DialogFooter"));}
    internal static void ClickFooterDiag(MainWindow w,string label){CheckDiag.ClickDiag(w.UI<StackPanel>("DialogFooter"),label);}
    internal static void TestUiDiag(string root,string shellFile,string pictures,GameProfile p,string crashName){
        // UI: entry chip, dialog, screenshots, preview states and English labels.
        I18n.Configure("zh");
        Grid shell;using(var f=File.OpenRead(shellFile))shell=(Grid)XamlReader.Load(f);
        var w=new MainWindow(shell,root);
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();
        w.prefs.libraryId=p.id;w.manageId=p.id;w.manageProProfile=p.id;w.manageProTab="data";w.RefreshUI();CheckDiag.PumpDiag();
        string manage=CheckDiag.TextsDiag(w.view);
        CheckDiag.That(manage.Contains("版本数据")&&manage.Contains("核对与维护"),"management shows the 3.5.0 version data tab");
        var dataFocus=w.UI<StackPanel>("GameFocus");
        string instanceTab=CheckDiag.TextsDiag(dataFocus);
        CheckDiag.That(instanceTab.Contains("版本数据")&&instanceTab.Contains("日志与诊断"),"version data tab exposes the logs and diagnostics action");
        CheckDiag.ClickDiag(dataFocus,"日志与诊断");
        string dialog=TextsAllDiag(w);
        CheckDiag.That(dialog.Contains("日志与诊断")&&dialog.Contains("只读查看并导出脱敏诊断。原始日志保持不变。"),"diagnostics dialog opens from the instance tab");
        CheckDiag.That(dialog.Contains("错误与崩溃摘要")&&dialog.Contains("崩溃报告")&&dialog.Contains("日志文件")&&dialog.Contains("最新日志片段"),"dialog lists summary, crash reports, log files and latest excerpt");
        CheckDiag.That(dialog.Contains("ALPHA-ERROR-MARKER")&&dialog.Contains(crashName)&&dialog.Contains("latest.log")&&dialog.Contains("rotated.log.gz")&&dialog.Contains("instance.log"),"dialog shows live log content and crash reports");
        CheckDiag.That(dialog.Contains("刷新")&&dialog.Contains("打开日志目录")&&dialog.Contains("复制脱敏摘要")&&dialog.Contains("导出诊断包")&&dialog.Contains("关闭"),"dialog offers refresh, folder, copy, export and close");
        CheckDiag.That(!dialog.Contains("日志文件 4")&&dialog.Contains("日志文件 3")&&dialog.Contains("崩溃报告 1"),"dialog counts real logs and crash reports separately");
        CheckDiag.That(!CheckDiag.TextsDiag(w.view).Contains("用户"),"diagnostics copy avoids the forbidden wording");
        CheckDiag.NoSecrets(dialog,"dialog never shows secrets");
        CheckDiag.CaptureDiag(shell,pictures,"Diagnostics");
        CheckDiag.That(File.Exists(Path.Combine(pictures,"Diagnostics.png"))&&new FileInfo(Path.Combine(pictures,"Diagnostics.png")).Length>10000,"diagnostics screenshot captured");
        ClickFooterDiag(w,"复制脱敏摘要");
        string afterCopy=TextsAllDiag(w);
        bool copied=afterCopy.Contains("已复制脱敏摘要。"),copyFailed=afterCopy.Contains("未能复制，请检查剪贴板。");
        CheckDiag.That(copied||copyFailed,"copy action reports its result");
        if(copied){
            string clip="";try{clip=Clipboard.GetText()??"";}catch{}
            CheckDiag.That(clip.Contains("群星驿站 3.5.0 诊断摘要"),"clipboard receives the redacted summary");
            CheckDiag.NoSecrets(clip,"clipboard summary is redacted");
        }
        ClickFooterDiag(w,"刷新");
        CheckDiag.That(TextsAllDiag(w).Contains("日志与诊断")&&TextsAllDiag(w).Contains("导出诊断包"),"refresh rebuilds the diagnostics dialog");
        ClickFooterDiag(w,"打开日志目录");
        string folderNotice=TextsAllDiag(w);
        CheckDiag.That(folderNotice.Contains("预览模式")&&folderNotice.Contains("预览不打开外部窗口。"),"preview folder action explains the preview state");
        ClickFooterDiag(w,"关闭");
        CheckDiag.That(!w.OverlayVisible&&w.Dialog.Children.Count==0,"closing dismisses the diagnostics dialog");
        string defaultDir=Diagnostics.DefaultExportDir();
        CheckDiag.That(defaultDir.EndsWith(Path.Combine("Starpost-Local-330","diagnostics"),StringComparison.OrdinalIgnoreCase),"default export directory is fixed under local app data");
        string[] beforeDefault=CheckDiag.ListFiles(defaultDir);
        w.DiagnosticsDialog(p);CheckDiag.PumpDiag();
        ClickFooterDiag(w,"导出诊断包");
        string exportNotice=TextsAllDiag(w);
        CheckDiag.That(exportNotice.Contains("预览模式")&&exportNotice.Contains("预览模式不写入诊断包。"),"preview export explains that nothing is written");
        CheckDiag.That(CheckDiag.SameFiles(defaultDir,Directory.Exists(defaultDir)?defaultDir:root)||beforeDefault.Length==CheckDiag.ListFiles(defaultDir).Length,"preview export writes no package to the default folder");
        CheckDiag.That(!Directory.Exists(defaultDir)||beforeDefault.SequenceEqual(CheckDiag.ListFiles(defaultDir)),"preview export leaves the default folder unchanged");
        ClickFooterDiag(w,"关闭");

        I18n.Configure("en");
        w.DiagnosticsDialog(p);CheckDiag.PumpDiag();
        string en=TextsAllDiag(w);
        CheckDiag.That(en.Contains("Logs & diagnostics")&&en.Contains("Errors & crash summary")&&en.Contains("Crash reports")&&en.Contains("Log files")&&en.Contains("Latest log excerpt"),"English diagnostic section labels");
        CheckDiag.That(en.Contains("Refresh")&&en.Contains("Open folder")&&en.Contains("Copy summary")&&en.Contains("Export package")&&en.Contains("Close"),"English diagnostic buttons");
        CheckDiag.That(!en.Contains("日志与诊断")&&!en.Contains("导出诊断包")&&!en.Contains("复制脱敏摘要")&&!en.Contains("打开日志目录"),"English dialog replaces Chinese controls");
        CheckDiag.CaptureDiag(shell,pictures,"DiagnosticsEnglish");
        CheckDiag.That(File.Exists(Path.Combine(pictures,"DiagnosticsEnglish.png"))&&new FileInfo(Path.Combine(pictures,"DiagnosticsEnglish.png")).Length>10000,"English diagnostics screenshot captured");
        var enReport=Diagnostics.Read(root,p);
        CheckDiag.That(enReport.SummaryText.StartsWith("Starpost 3.5.0 diagnostic summary")&&enReport.SummaryText.Contains("========== Environment ==========")&&enReport.SummaryText.Contains("========== Instance settings ==========")&&enReport.SummaryText.Contains("========== Errors and crash summary ==========")&&enReport.SummaryText.Contains("========== Redacted logs =========="),"English diagnostic summary sections are localized");
        CheckDiag.That(enReport.EnvironmentText.Contains("Application: Starpost 3.5.0")&&enReport.EnvironmentText.Contains("Physical memory:")&&enReport.ErrorSummary.StartsWith("Errors and crash summary (newest first)")&&!enReport.SummaryText.Contains("========== 环境信息 ==========")&&!enReport.ErrorSummary.Contains("错误与崩溃摘要"),"English diagnostic environment and errors are localized");
        ClickFooterDiag(w,"Export package");
        string enNotice=TextsAllDiag(w);
        CheckDiag.That(enNotice.Contains("Preview mode")&&enNotice.Contains("Preview mode does not write a package.")&&enNotice.Contains("Close"),"English preview export notice");
        ClickFooterDiag(w,"Close");
        I18n.Configure("zh");
        w.Close();
    }
}
static class CheckDiag {
    static int n;
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false);
    static readonly string[] Secrets=new string[]{
        "ACCESS-SECRET-111111","CLIENT-SECRET-222222","BEARER-SECRET-333333","HUNTER-SECRET-444444",
        "REFRESH-SECRET-555555","JSON-SECRET-666666","JSON-CLIENT-777777","ESC-SECRET-888888",
        "AQAAANCMnd8BFdERjHoAwE/Cl+s","PIN-SECRET-987654","中文口令秘密","JVMARG-SECRET-777","LAUNCH-SECRET-888",
        "INSTANCE-SESSION-SECRET","GZIP-SECRET-121212","CRASH-SECRET-999999","SAVE-SECRET-CONTENT","OPTIONS-SECRET-TOKEN",
        "RESOURCE-SECRET-CONTENT","TOKENFILE-SECRET-123456","MOD-SECRET-CONTENT","DAT-SECRET-IGNORED","QkFTSUMtU0VDUkVULTAwMDAwMA=="
    };
    internal static void That(bool condition,string what){
        if(!condition)throw new Exception(what);n++;Console.WriteLine("PASS "+what);
    }
    static void Put(string path,string text){Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,text,Utf8);}
    static void WriteGz(string path,string text){
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        using(var fs=File.Create(path))using(var gz=new GZipStream(fs,CompressionLevel.Optimal)){
            byte[] data=Utf8.GetBytes(text);gz.Write(data,0,data.Length);
        }
    }
    internal static void NoSecrets(string text,string what){
        foreach(string secret in Secrets)if(text.Contains(secret))throw new Exception(what+" leaked "+secret);
        n++;Console.WriteLine("PASS "+what);
    }
    static void NoPartFiles(string dir){
        foreach(string f in Directory.GetFiles(dir,"*.part"))throw new Exception("leftover part "+f);
        n++;Console.WriteLine("PASS no partial package remains");
    }
    static Dictionary<string,byte[]> ReadZip(string path){
        var map=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        using(var z=ZipFile.OpenRead(path))foreach(var e in z.Entries){
            using(var s=e.Open())using(var ms=new MemoryStream()){
                byte[] buf=new byte[16384];int got;while((got=s.Read(buf,0,buf.Length))>0)ms.Write(buf,0,got);
                map[e.FullName]=ms.ToArray();
            }
        }
        return map;
    }
    static string Text(Dictionary<string,byte[]> zip,string name){
        byte[] b;if(!zip.TryGetValue(name,out b))throw new Exception("missing zip entry "+name);
        return Utf8.GetString(b);
    }
    static string AllZipText(Dictionary<string,byte[]> zip){
        var sb=new StringBuilder();foreach(var pair in zip){sb.Append(pair.Key).Append('\n');sb.Append(Utf8.GetString(pair.Value)).Append('\n');}
        return sb.ToString();
    }
    static string[] ZipNames(Dictionary<string,byte[]> zip){return zip.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray();}
    internal static string[] ListFiles(string dir){return Directory.Exists(dir)?Directory.GetFiles(dir).OrderBy(x=>x,StringComparer.Ordinal).ToArray():new string[0];}
    internal static bool SameFiles(string a,string b){
        string[] x=ListFiles(a),y=ListFiles(b);if(x.Length!=y.Length)return false;
        for(int i=0;i<x.Length;i++)if(Path.GetFileName(x[i])!=Path.GetFileName(y[i]))return false;
        return true;
    }
    internal static void PumpDiag(){
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
    }
    internal static void CaptureDiag(Grid shell,string folder,string label){
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();PumpDiag();
        var bmp=new RenderTargetBitmap(1240,760,96,96,PixelFormats.Pbgra32);bmp.Render(shell);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var dest=File.Create(Path.Combine(folder,label+".png")))png.Save(dest);
    }
    static void GatherDiag(DependencyObject node,StringBuilder sb){
        if(node==null)return;
        var text=node as TextBlock;if(text!=null)sb.AppendLine(text.Text??"");
        var button=node as Button;if(button!=null){var label=button.Content as string;if(label!=null)sb.AppendLine(label);}
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)GatherDiag(child,sb);return;}
        var border=node as Border;if(border!=null){if(border.Child!=null)GatherDiag(border.Child,sb);return;}
        var content=node as ContentControl;if(content!=null){var child=content.Content as DependencyObject;if(child!=null)GatherDiag(child,sb);return;}
        var decorator=node as Decorator;if(decorator!=null&&decorator.Child!=null)GatherDiag(decorator.Child,sb);
    }
    internal static string TextsDiag(DependencyObject root){var sb=new StringBuilder();GatherDiag(root,sb);return sb.ToString();}
    static Button ButtonDiag(DependencyObject node,string label){
        if(node==null)return null;
        var button=node as Button;if(button!=null&&(button.Content as string)==label)return button;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=ButtonDiag(child,label);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return ButtonDiag(border.Child,label);
        var content=node as ContentControl;if(content!=null)return ButtonDiag(content.Content as DependencyObject,label);
        var decorator=node as Decorator;if(decorator!=null)return ButtonDiag(decorator.Child,label);
        return null;
    }
    internal static void ClickDiag(DependencyObject owner,string label){
        var button=ButtonDiag(owner,label);if(button==null)throw new Exception("missing button: "+label);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));PumpDiag();
    }
    static string BigLine(int i){
        return "2027-01-01 00:00:00 [main/INFO]: filler padding padding padding 0123456789 ABCDEFGHIJKLMNOPQRSTUVWXYZ #"+i+"\n";
    }
    static void WriteBigLog(string path,int index){
        var sb=new StringBuilder();string line=BigLine(index);
        for(int i=0;i<3000;i++)sb.Append(line);
        sb.Append("[2027-01-01 00:00:01] [main/ERROR]: BIG-ERROR-"+index+"-MARKER\n");
        sb.Append("password=BIG-SECRET-"+index+"-000\n");
        Put(path,sb.ToString());
    }
    [STAThread] public static int Main(string[] args){
        try{
            new Application();
            string baseDir=args[0];
            string root=Path.Combine(baseDir,"StarpostLocalFiles330");Directory.CreateDirectory(root);
            string pictures=args[2];Directory.CreateDirectory(pictures);
            string id=Guid.NewGuid().ToString("N");
            var p=new GameProfile{id=id,schema=1,name="诊断实例",mc="1.21.1",loader="0.16.14",java=Path.Combine(root,"runtime","fixture-jdk","bin","javaw.exe"),javaMode="custom",javaPin="PIN-SECRET-987654",jvmArgs="--password JVMARG-SECRET-777",gameArgs="",heapMiB=2048};
            Library.Create(root,p,null,(s,i)=>{},CancellationToken.None);
            string lib=Library.Folder(root,p.id);
            string game=Path.Combine(lib,"game");
            string latest=Path.Combine(game,"logs","latest.log");
            string instLog=Path.Combine(lib,"logs","instance.log");
            string gzLog=Path.Combine(lib,"logs","rotated.log.gz");
            string crashDir=Path.Combine(game,"crash-reports");
            string crashName="crash-2027-01-01_00.00.00-client.txt";
            string crash=Path.Combine(crashDir,crashName);
            string latestBody=
                "[12:00:00] [main/INFO]: Booting Starpost fixture\n"+
                "[12:00:01] [main/INFO]: --accessToken ACCESS-SECRET-111111 --clientToken CLIENT-SECRET-222222\n"+
                "[12:00:02] [main/INFO]: Authorization: Bearer BEARER-SECRET-333333\n"+
                "[12:00:03] [main/INFO]: password=HUNTER-SECRET-444444 refresh_token: REFRESH-SECRET-555555\n"+
                "[12:00:04] [main/INFO]: {\"accessToken\":\"JSON-SECRET-666666\",\"clientToken\":\"JSON-CLIENT-777777\"}\n"+
                "[12:00:05] [main/INFO]: escaped {\\\"accessToken\\\":\\\"ESC-SECRET-888888\\\"}\n"+
                "[12:00:06] [main/INFO]: dpapi AQAAANCMnd8BFdERjHoAwE/Cl+sABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789+/== end\n"+
                "[12:00:07] [main/INFO]: pin PIN-SECRET-987654 done\n"+
                "[12:00:08] [main/INFO]: 密码：中文口令秘密 结束\n"+
                "[12:00:07] [main/INFO]: scheme Basic QkFTSUMtU0VDUkVULTAwMDAwMA==\n"+
                "[12:00:09] [main/ERROR]: java.lang.IllegalStateException: Fixture failure marker ALPHA-ERROR-MARKER\n"+
                "[12:00:09] [main/ERROR]:     at example.mod.BadThing.tick(BadThing.java:42)\n"+
                "[12:00:10] [main/INFO]: continuing after error\n";
            Put(latest,latestBody);
            Put(instLog,"[instance] ERROR: Instance layer failure BETA-ERROR-MARKER\nsession=INSTANCE-SESSION-SECRET\n");
            WriteGz(gzLog,"[old] ERROR GZIP-ERROR-MARKER\naccessToken=GZIP-SECRET-121212\n");
            Put(crash,"---- Minecraft Crash Report ----\n// Who set us up the TNT?\nTime: 2027-01-01 00:00:00\nDescription: Rendering overlay\n\njava.lang.NullPointerException: CRASH-MARKER-OMEGA\n\tat example.mod.Renderer.draw(Renderer.java:7)\n\tat example.mod.Game.tick(Game.java:19)\npassword=CRASH-SECRET-999999\n");
            Put(Path.Combine(game,"logs","notes.dat"),"DAT-SECRET-IGNORED\n");
            Put(Path.Combine(game,"saves","我的世界","level.dat"),"SAVE-SECRET-CONTENT");
            Put(Path.Combine(game,"options.txt"),"OPTIONS-SECRET-TOKEN\n");
            Put(Path.Combine(game,"resourcepacks","pack.zip"),"RESOURCE-SECRET-CONTENT");
            Put(Path.Combine(lib,"tokens.json"),"{\"accessToken\":\"TOKENFILE-SECRET-123456\"}");
            Put(Path.Combine(lib,"mods","fixture.jar"),"MOD-SECRET-CONTENT");
            string jdk=Path.Combine(root,"runtime","fixture-jdk");
            Put(Path.Combine(jdk,"bin","javaw.exe"),"stub");
            Put(Path.Combine(jdk,"release"),"JAVA_VERSION=\"21.0.5\"\n");
            var t0=new DateTime(2027,1,1,0,0,0,DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(latest,t0.AddHours(4));
            File.SetLastWriteTimeUtc(crash,t0.AddHours(3));
            File.SetLastWriteTimeUtc(instLog,t0.AddHours(2));
            File.SetLastWriteTimeUtc(gzLog,t0.AddHours(1));
            string[] originals=new string[]{latest,instLog,gzLog,crash};
            var beforeBytes=originals.ToDictionary(x=>x,x=>File.ReadAllBytes(x));
            var beforeTimes=originals.ToDictionary(x=>x,x=>File.GetLastWriteTimeUtc(x));

            // Redaction rules.
            string raw="- --accessToken RAWACC-111111 --clientToken RAWCLI-222222 Authorization: Bearer RAWBEAR-333333 password: RAWPASS-444444 \"refreshToken\":\"RAWREF-555555\" {\"client_secret\":\"RAWSECRET-666666\"} 密码：中文口令秘密 AQAAANCMnd8BFdERjHoAwE/Cl+sABCDEFGHIJKL Basic QUJDREVGR0hJSktMTU5PUA==";
            string red=Diagnostics.Redact(raw);
            That(!red.Contains("RAWACC-111111")&&!red.Contains("RAWCLI-222222")&&!red.Contains("RAWBEAR-333333")&&!red.Contains("RAWPASS-444444")&&!red.Contains("RAWREF-555555")&&!red.Contains("RAWSECRET-666666")&&!red.Contains("中文口令秘密")&&!red.Contains("AQAAANCMnd8BFdERjHoAwE/Cl+s")&&!red.Contains("QUJDREVGR0hJSktMTU5PUA"),"redaction masks tokens, headers, password, DPAPI and basic credentials");
            That(red.Contains(Diagnostics.Marker)&&Diagnostics.Redact("normal info line 42")=="normal info line 42","redaction keeps ordinary text intact");
            That(Diagnostics.Redact("hello KNOWN-SECRET-777 world",new string[]{"KNOWN-SECRET-777"})=="hello "+Diagnostics.Marker+" world","known secret values are masked");
            That(Diagnostics.Redact("Cookie: sessionid=COOKIEVALUE123; other=1").IndexOf("COOKIEVALUE123",StringComparison.Ordinal)<0,"cookie header masked");
            That(Diagnostics.RedactPath(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)+"\\x\\y").StartsWith("%USERPROFILE%"),"user profile path masked");

            var report=Diagnostics.Read(root,p);
            That(report.Logs.Count==4&&report.Crashes.Count==1,"read finds instance and game logs plus crash report");
            That(report.Logs.All(l=>l.Name!="game/logs/notes.dat"),"non-log extensions ignored");
            That(report.Crashes[0].Name=="game/crash-reports/"+crashName&&report.Crashes[0].Excerpt.Contains("Minecraft Crash Report")&&report.Crashes[0].Excerpt.Contains("CRASH-MARKER-OMEGA"),"crash report excerpt captured");
            That(report.Logs[0].Name=="game/logs/latest.log"&&!report.Logs[0].Crash,"newest log sorted first");
            That(report.Logs[0].Text.Contains("Booting Starpost fixture")&&report.Logs[0].Text.Contains("continuing after error"),"ordinary log lines preserved");
            That(report.Logs.Any(l=>l.Name=="logs/rotated.log.gz"&&l.Text.Contains("GZIP-ERROR-MARKER")),"gzip log decompressed");
            That(report.ErrorBlocks>=4&&report.ErrorSummary.Contains("ALPHA-ERROR-MARKER")&&report.ErrorSummary.Contains("BETA-ERROR-MARKER")&&report.ErrorSummary.Contains("GZIP-ERROR-MARKER")&&report.ErrorSummary.Contains("CRASH-MARKER-OMEGA"),"error summary covers every source");
            That(report.LatestTail.StartsWith("[game/logs/latest.log]")&&report.LatestTail.Contains("continuing after error"),"latest log tail shown");
            NoSecrets(report.SummaryText,"summary text is redacted");
            NoSecrets(report.ErrorSummary,"error summary is redacted");
            NoSecrets(report.LatestTail,"latest tail is redacted");
            foreach(var log in report.Logs)NoSecrets(log.Text,"log "+log.Name+" is redacted");
            foreach(var c in report.Crashes)NoSecrets(c.Excerpt,"crash excerpt is redacted");
            That(report.SummaryText.StartsWith("群星驿站 3.5.0 诊断摘要")&&report.SummaryText.Contains("原始日志未修改")&&report.SummaryText.Contains("========== 环境信息 ==========")&&report.SummaryText.Contains("========== 版本配置 ==========")&&report.SummaryText.Contains("========== 错误与崩溃摘要 ==========")&&report.SummaryText.Contains("========== 脱敏日志 =========="),"summary has header, environment, settings, errors and logs sections");
            That(report.EnvironmentText.Contains("应用: 群星驿站 3.5.0")&&report.EnvironmentText.Contains("Java 版本: 21.0.5")&&report.EnvironmentText.Contains("fixture-jdk")&&report.EnvironmentText.Contains("物理内存:")&&report.EnvironmentText.Contains(".NET Framework")&&report.EnvironmentText.Contains("系统:"),"environment includes version, OS, memory and Java info");
            string userProfile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            That(String.IsNullOrEmpty(userProfile)||!report.EnvironmentText.Contains(userProfile),"environment path hides the profile directory");
            var map=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(report.InstanceText);
            That(map.ContainsKey("name")&&Convert.ToString(map["name"])=="诊断实例"&&map.ContainsKey("minecraft")&&Convert.ToString(map["minecraft"])=="1.21.1","instance settings carry basic profile fields");
            That(!map.ContainsKey("javaPin")&&!map.ContainsKey("thumbnail")&&!report.InstanceText.Contains("PIN-SECRET-987654"),"instance settings exclude credentials and thumbnails");
            That(Convert.ToString(map["jvmArgs"]).Contains(Diagnostics.Marker)&&!report.InstanceText.Contains("JVMARG-SECRET-777"),"instance arguments are redacted");
            var pArgs=new GameProfile{id=p.id,schema=1,name="诊断实例",mc="1.21.1",loader="0.16.14",jvmArgs="--password JVMARG-SECRET-777",gameArgs="--accessToken LAUNCH-SECRET-888 --clientToken CLIENT-ARG-SECRET-222",javaPin="PIN-SECRET-987654"};
            var argsReport=Diagnostics.Read(root,pArgs);
            That(argsReport.InstanceText.Contains(Diagnostics.Marker)&&!argsReport.InstanceText.Contains("LAUNCH-SECRET-888")&&!argsReport.InstanceText.Contains("CLIENT-ARG-SECRET-222")&&!argsReport.InstanceText.Contains("JVMARG-SECRET-777")&&!argsReport.InstanceText.Contains("PIN-SECRET-987654"),"profile arguments and java pin stay out of exported settings");
            NoSecrets(report.InstanceText,"instance settings are redacted");
            for(int i=0;i<originals.Length;i++){
                string f=originals[i];
                That(beforeBytes[f].SequenceEqual(File.ReadAllBytes(f))&&beforeTimes[f]==File.GetLastWriteTimeUtc(f),"source log and timestamp untouched: "+Path.GetFileName(f));
            }
            That(Diagnostics.LogFolder(root,p)==Path.Combine(game,"logs"),"log folder resolves to game logs");

            // Export package.
            string outDir=Path.Combine(baseDir,"exports");
            var progress=new List<string>();
            string zip=Diagnostics.Export(root,p,outDir,delegate(string text,int value){progress.Add(text+"|"+value);},CancellationToken.None);
            That(File.Exists(zip)&&Path.GetFileName(zip).StartsWith("diagnostic-")&&zip.EndsWith(".zip")&&Path.GetDirectoryName(zip)==outDir,"package written to chosen directory");
            That(progress.Count>=5&&progress[0]=="读取日志与错误摘要|5"&&progress[progress.Count-1]=="诊断包已导出|100"&&progress.Contains("校验诊断包|96"),"export reports progress through completion");
            bool wrote=false,verify=false;foreach(string step in progress){if(step.StartsWith("写入脱敏诊断包|"))wrote=true;if(step.StartsWith("校验诊断包|"))verify=true;}
            That(wrote&&verify,"export reports writing and verification");
            NoPartFiles(outDir);
            var pkg=ReadZip(zip);
            That(pkg.ContainsKey("summary.txt")&&pkg.ContainsKey("errors.txt")&&pkg.ContainsKey("environment.txt")&&pkg.ContainsKey("instance.json"),"package includes summary, errors, environment and instance settings");
            That(pkg.Keys.Count(k=>k.StartsWith("logs/"))==4,"package includes each redacted log");
            string names=String.Join("|",ZipNames(pkg)).ToLowerInvariant();
            That(!names.Contains("save")&&!names.Contains("resourcepack")&&!names.Contains("options.txt")&&!names.Contains("tokens.json")&&!names.Contains("mods/")&&!names.Contains("version.json")&&!names.Contains("assets/"),"package excludes saves, assets, options, token files and mods");
            NoSecrets(AllZipText(pkg),"package content is redacted");
            That(AllZipText(pkg).IndexOf("DAT-SECRET-IGNORED",StringComparison.Ordinal)<0,"suspicious extension not packaged");
            That(Text(pkg,"instance.json")==report.InstanceText,"package instance settings match the report");
            string envPkg=System.Text.RegularExpressions.Regex.Replace(Text(pkg,"environment.txt"),"(进程工作集|物理内存):[^\\r\\n]*","");
            string envRep=System.Text.RegularExpressions.Regex.Replace(report.EnvironmentText,"(进程工作集|物理内存):[^\\r\\n]*","");
            That(envPkg==envRep&&Text(pkg,"environment.txt").Contains("应用: 群星驿站 3.5.0")&&Text(pkg,"environment.txt").Contains("Java 版本: 21.0.5")&&Text(pkg,"environment.txt").Contains("物理内存:"),"package environment matches the report apart from live memory figures");
            That(Text(pkg,"errors.txt")==report.ErrorSummary,"package error summary matches the report");
            That(Text(pkg,"summary.txt").StartsWith("群星驿站 3.5.0 诊断摘要")&&Text(pkg,"summary.txt").Contains("========== 脱敏日志 =========="),"package summary carries the report sections");
            for(int i=0;i<originals.Length;i++){
                string f=originals[i];
                That(beforeBytes[f].SequenceEqual(File.ReadAllBytes(f)),"export does not modify source log: "+Path.GetFileName(f));
            }
            string zip2=Diagnostics.Export(root,p,outDir,null,CancellationToken.None);
            That(zip2!=zip&&File.Exists(zip2)&&Path.GetFileName(zip2).StartsWith("diagnostic-"),"repeated export picks a unique package name");
            That(Directory.GetFiles(outDir,"*.part").Length==0,"repeated export leaves no partial files");

            // Missing logs are tolerated.
            var empty=new GameProfile{id=Guid.NewGuid().ToString("N"),schema=1,name="空实例",mc="1.21.1",loader="0.16.14"};
            var emptyReport=Diagnostics.Read(root,empty);
            That(emptyReport.Logs.Count==0&&emptyReport.Crashes.Count==0&&emptyReport.ErrorSummary.Contains("未发现明确的错误或崩溃记录")&&emptyReport.SummaryText.Contains("未发现日志文件"),"instance without logs reads cleanly");
            That(Diagnostics.LogFolder(root,empty)==null,"missing log folder reported as absent");
            string emptyZip=Diagnostics.Export(root,empty,Path.Combine(baseDir,"empty-export"),null,CancellationToken.None);
            var emptyPkg=ReadZip(emptyZip);
            That(emptyPkg.ContainsKey("summary.txt")&&emptyPkg.Count==4&&!emptyPkg.Keys.Any(k=>k.StartsWith("logs/")),"package without logs still contains reports only");
            That(Text(emptyPkg,"summary.txt").Contains("未发现日志文件")&&Text(emptyPkg,"summary.txt").Contains("群星驿站 3.5.0 诊断摘要"),"package without logs records the absence");

            // Large logs: per-file tail limit and 2 MiB summary cap.
            var big=new GameProfile{id=Guid.NewGuid().ToString("N"),schema=1,name="大日志实例",mc="1.21.1",loader="0.16.14"};
            Library.Create(root,big,null,(s,i)=>{},CancellationToken.None);
            string bigLogs=Path.Combine(Library.Folder(root,big.id),"game","logs");
            for(int i=0;i<8;i++){
                string f=Path.Combine(bigLogs,"big-"+i+".log");
                WriteBigLog(f,i);
                File.SetLastWriteTimeUtc(f,t0.AddMinutes(-10-i));
            }
            long bigSize=new FileInfo(Path.Combine(bigLogs,"big-0.log")).Length;
            That(bigSize>300000,"large fixture log written");
            var bigReport=Diagnostics.Read(root,big);
            That(bigReport.Logs.Count==8&&bigReport.Logs.All(l=>l.Truncated),"large logs flagged as truncated");
            That(bigReport.Logs.All(l=>Utf8.GetByteCount(l.Text)<=Diagnostics.PerLogBytes),"each stored log stays within the per-file byte limit");
            That(Utf8.GetByteCount(bigReport.SummaryText)<=Diagnostics.MaxTextBytes,"summary stays within 2 MiB");
            That(bigReport.Truncated&&bigReport.SummaryText.Contains("[输出已截断]"),"summary marks the 2 MiB cut");
            That(bigReport.SummaryText.Contains("[文件较大，仅读取末尾部分]"),"large log excerpt notes tail-only reading");
            That(bigReport.ErrorBlocks==8&&bigReport.ErrorSummary.Contains("BIG-ERROR-7-MARKER")&&bigReport.ErrorSummary.Contains("BIG-ERROR-0-MARKER"),"error summary still sees the ends of large logs");
            That(bigReport.LatestTail.Contains("BIG-ERROR-0-MARKER"),"latest tail reaches the newest large log");
            NoSecrets(bigReport.SummaryText,"large summary is redacted");
            string bigOut=Path.Combine(baseDir,"big-export");
            string bigZip=Diagnostics.Export(root,big,bigOut,null,CancellationToken.None);
            var bigPkg=ReadZip(bigZip);
            That(bigPkg["summary.txt"].Length<=Diagnostics.MaxTextBytes,"large package summary stays within 2 MiB");
            That(Utf8.GetString(bigPkg["summary.txt"]).Contains("[输出已截断]"),"large package summary notes truncation");
            NoSecrets(AllZipText(bigPkg),"large package is redacted");
            NoPartFiles(bigOut);
            That(File.ReadAllText(Path.Combine(bigLogs,"big-0.log")).Length>300000,"large source logs are untouched");

            // Cancellation leaves no partial output.
            string cancelDir=Path.Combine(baseDir,"cancel-export");
            var cts=new CancellationTokenSource();cts.Cancel();
            bool canceled=false;try{Diagnostics.Export(root,p,cancelDir,null,cts.Token);}catch(OperationCanceledException){canceled=true;}
            That(canceled&&ListFiles(cancelDir).Length==0,"cancelled export leaves no files");

            MainWindow.TestUiDiag(root,args[1],pictures,p,crashName);
            Console.WriteLine("Total "+n);
            return 0;
        }catch(Exception ex){
            Console.WriteLine("FAIL "+ex.Message);
            Console.WriteLine(ex.ToString());
            return 1;
        }
    }
}
}