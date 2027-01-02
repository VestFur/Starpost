using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
[assembly:AssemblyTitle("Starpost 群星驿站")]
[assembly:AssemblyProduct("Starpost")]
[assembly:AssemblyVersion("3.7.0.0")]

namespace Starpost {
    sealed class Distribution {
        public string minecraft {get;set;}
        public string version {get;set;}
        public string clientId {get;set;}
        public string address {get;set;}
        public string clientSha256 {get;set;}
    }
    sealed class Preferences {
        public string libraryId {get;set;}
        public string lastLaunchedId {get;set;}
        public string assetObjects {get;set;}
        public bool standard {get;set;}
        public string stationAddress {get;set;}
        public ServerEntry bundled {get;set;}
        public ServerEntry standalone {get;set;}
        public bool solo {get;set;}
        public List<ServerEntry> servers {get;set;}
        public string selected {get;set;}
        public string channel {get;set;}
        public string folder {get;set;}
        public bool optimized {get;set;}
        public bool follow {get;set;}
        public string address {get;set;}
        public string latest {get;set;}
        public string mirrorBase {get;set;}
        public string proxyMode {get;set;}
        public string proxyHost {get;set;}
        public int proxyPort {get;set;}
        public string proxyUser {get;set;}
        public string proxySecret {get;set;}
        public int downloadThreads {get;set;}
        public int downloadRetries {get;set;}
        public int downloadTimeoutSec {get;set;}
        public bool reducedMotion {get;set;}
        public bool autoHeap {get;set;}
        public int defaultWidth {get;set;}
        public int defaultHeight {get;set;}
        public bool defaultFull {get;set;}
        public string defaultTitle {get;set;}
        public int defaultHeapMiB {get;set;}
        public string defaultJvmArgs {get;set;}
        public string defaultGameArgs {get;set;}
        public string defaultJava {get;set;}
        public string language {get;set;}
        public string theme {get;set;}
        public string accent {get;set;}
        public int uiScale {get;set;}
        public bool checkUpdates {get;set;}
        public int updatePrefsVersion {get;set;}
        public bool trayOnMinimize {get;set;}
        public string authMode {get;set;}
        public Dictionary<string,string> loginModes {get;set;}
    }

    sealed partial class MainWindow:Window {
        const string Pin="26.4.1";

#if TRAIL_PREVIEW
        const string LocalFolder="Starpost-Footprints-Preview",GateName=@"Local\Starpost.Footprints.Preview";
#else
        const string LocalFolder="Starpost-Local-330",GateName=@"Local\Starpost.Local.330";
#endif
#if TRAIL_PREVIEW
        static readonly string Home=!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("STARPOST_TEST_HOME"))?Environment.GetEnvironmentVariable("STARPOST_TEST_HOME"):System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),LocalFolder);
#else
        // 配置根统一由 InstallerDefaults 定义，值为 %LOCALAPPDATA%\Starpost-Local-330；测试可用 STARPOST_TEST_HOME 重定向。
        static readonly string Home=!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("STARPOST_TEST_HOME"))?Environment.GetEnvironmentVariable("STARPOST_TEST_HOME"):InstallerDefaults.LauncherDataFolder();
#endif
        static readonly string SettingsFile=System.IO.Path.Combine(Home,"launcher-v22.json");

        static T Read<T>(string file) where T:class {
            try{
                if(!File.Exists(file)||new FileInfo(file).Length>(file==SettingsFile?2097152:16384))return null;
                return new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(file,Encoding.UTF8));
            }catch{return null;}
        }
        static bool VersionOk(string value) {return Regex.IsMatch(value??"",@"\A\d{1,3}(\.\d{1,3}){1,3}\z");}
        static bool AddressOk(string value) {
            if(String.IsNullOrEmpty(value))return true;
            var m=Regex.Match(value,@"\A(?<host>[a-zA-Z0-9][a-zA-Z0-9.\-]{0,252}|\[[0-9a-fA-F:]+\])(?::(?<port>[0-9]{1,5}))?\z");
            if(!m.Success||Uri.CheckHostName(m.Groups["host"].Value)==UriHostNameType.Unknown)return false;
            int port;
            return !m.Groups["port"].Success||(int.TryParse(m.Groups["port"].Value,out port)&&port>=1&&port<=65535);
        }
        static bool CheckDistribution(){
            BuiltIn.Prepare();
            return StationFeed.BaseHash==ServerManifest.RawStamp(File.ReadAllBytes(BuiltIn.Station))
                &&ServerManifest.Load(BuiltIn.Station,CancellationToken.None).Items.Length>0;
        }
        static Stream Resource(string key){return Assembly.GetExecutingAssembly().GetManifestResourceStream(key);}
        static ImageSource Bitmap(string key){
            using(var stream=Resource(key)){
                if(stream==null){
                    // Public sources are buildable without the separately supplied artwork.
                    bool icon=key.EndsWith(".ico",StringComparison.OrdinalIgnoreCase);
                    var art=new DrawingGroup();
                    using(var c=art.Open()){
                        c.DrawRectangle(new LinearGradientBrush(Ink("#071127").Color,Ink("#405F98").Color,63),null,
                            new Rect(0,0,icon?64:1440,icon?64:900));
                        if(!icon){
                            var random=new Random(22);
                            for(int i=0;i<290;i++){
                                var r=random.NextDouble()*1.3+.3;
                                c.DrawEllipse(Brushes.LightSteelBlue,null,new Point(random.Next(1440),random.Next(790)),r,r);
                            }
                        }
                        if(icon)c.DrawEllipse(Brushes.Moccasin,null,new Point(32,32),19,19);
                    }
                    var image=new DrawingImage(art);image.Freeze();return image;
                }
                var b=new BitmapImage(); b.BeginInit(); b.StreamSource=stream;b.CacheOption=BitmapCacheOption.OnLoad;b.EndInit();b.Freeze();return b;
            }
        }
        // 启动参数校验独立成方法：打包版 StartupTask 激活通常不带 --autostart，照样打开主窗口；仅拒绝未知开关或多参数。
        internal static bool ValidLaunchArguments(string[] args){
            if(args==null||args.Length==0)return true;
            if(args.Length>1)return false;
            return !args[0].StartsWith("--")||args[0]=="--autostart";
        }
        [STAThread] static int Main(string[] args){
            try{
                if(args.Length==1&&args[0]=="--check")return CheckDistribution()?0:2;
                if(!ValidLaunchArguments(args))return 4;
                System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
                var app=new Application();
                app.DispatcherUnhandledException+=(s,e)=>{
                    e.Handled=true;
                    MessageBox.Show("这一步没有完成，请稍后重试。","群星驿站",MessageBoxButton.OK,MessageBoxImage.Information);
                };
#if REVIEW
                return Screens();
#else
                // 打包版与旧 MSI / 非打包运行中的 Starpost 并行会同时写同一配置目录：只提示处理步骤并退出，不自动结束进程、删除文件或迁移数据。
                if(RuntimeMode.IsPackaged){
                    LegacyEnvironmentReport legacy=LegacyEnvironment.Detect();
                    if(legacy.MustBlock){MessageBox.Show(LegacyEnvironment.BlockingMessage(legacy),"群星驿站",MessageBoxButton.OK,MessageBoxImage.Warning);return 0;}
                }
                using(var gate=new Mutex(false,GateName)){
                    bool own;
                    try{own=gate.WaitOne(0);}catch(AbandonedMutexException){own=true;}
                    if(!own){MessageBox.Show("群星驿站已经打开。","Starpost");return 0;}
                    string startupFile=args.Length==1&&!args[0].StartsWith("--")&&File.Exists(args[0])?args[0]:null;
                    try{return app.Run(new MainWindow(false,startupFile));}finally{gate.ReleaseMutex();}
                }
#endif
            }catch(Exception error){
#if REVIEW
                throw;
#else
                if(args.Length==0)MessageBox.Show("启动器没有打开，请完整解压发行包并确认已安装 .NET Framework 4.8。","群星驿站");
                else Console.Error.WriteLine(error is InvalidDataException?error.Message:"未通过文件检查。");
                return 2;
#endif
            }
        }
        readonly Grid view;
        bool preview;
        readonly Distribution distribution;
        Preferences prefs;
#if TRAIL_PREVIEW
        string GameRoot {get{return Home;}}
#else
        string GameRoot {get{return FolderOk(prefs.folder)?prefs.folder:(FolderOk(InstallerDefaults.GameFolder())?InstallerDefaults.GameFolder():Home);}}
#endif
        static bool FolderOk(string path){
            try{return !string.IsNullOrEmpty(path)&&Regex.IsMatch(path,@"^[a-zA-Z]:\\")
                &&System.IO.Path.GetFullPath(path).TrimEnd('\\')==path.TrimEnd('\\')&&path.TrimEnd('\\').Length>3
                &&new DriveInfo(System.IO.Path.GetPathRoot(path)).DriveType==DriveType.Fixed;}
            catch{return false;}
        }
        static string UnprotectPreference(string value){
            if(String.IsNullOrEmpty(value))return "";
            try{return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(value),null,DataProtectionScope.CurrentUser));}
            catch{return "";}
        }
        void NormalizePreferences(){
            if(String.IsNullOrEmpty(prefs.channel))prefs.channel="auto";
            if(String.IsNullOrEmpty(prefs.proxyMode))prefs.proxyMode="system";
            if(String.IsNullOrEmpty(prefs.language)||prefs.language!="en")prefs.language="zh";
            if(String.IsNullOrEmpty(prefs.theme)||prefs.theme=="night")prefs.theme="dark";
            if(String.IsNullOrEmpty(prefs.accent))prefs.accent="gold";
            if(prefs.authMode!="microsoft"&&prefs.authMode!="thirdparty"&&prefs.authMode!="offline")prefs.authMode="";
            var modes=new Dictionary<string,string>();
            if(prefs.loginModes!=null)foreach(var pair in prefs.loginModes)if(Regex.IsMatch(pair.Key??"",@"\A[a-f0-9]{32}\z")&&(pair.Value=="microsoft"||pair.Value=="thirdparty"||pair.Value=="offline"))modes[pair.Key]=pair.Value;
            prefs.loginModes=modes;
            if(prefs.uiScale<80||prefs.uiScale>140)prefs.uiScale=100;
            if(prefs.updatePrefsVersion<1){prefs.checkUpdates=true;prefs.updatePrefsVersion=1;}
            if(String.IsNullOrEmpty(prefs.mirrorBase))prefs.mirrorBase="";
            if(String.IsNullOrEmpty(prefs.proxyHost))prefs.proxyHost="";
            if(String.IsNullOrEmpty(prefs.proxyUser))prefs.proxyUser="";
            if(String.IsNullOrEmpty(prefs.proxySecret))prefs.proxySecret="";
            if(String.IsNullOrEmpty(prefs.defaultJvmArgs))prefs.defaultJvmArgs="";
            if(String.IsNullOrEmpty(prefs.defaultGameArgs))prefs.defaultGameArgs="";
            if(String.IsNullOrEmpty(prefs.defaultJava))prefs.defaultJava="";
            prefs.downloadThreads=Math.Max(1,Math.Min(16,prefs.downloadThreads==0?6:prefs.downloadThreads));
            prefs.downloadRetries=Math.Max(0,Math.Min(5,prefs.downloadRetries));
            prefs.downloadTimeoutSec=Math.Max(10,Math.Min(180,prefs.downloadTimeoutSec==0?45:prefs.downloadTimeoutSec));
            prefs.defaultHeapMiB=prefs.defaultHeapMiB==0?3072:Math.Max(1024,Math.Min(32768,prefs.defaultHeapMiB));
            prefs.proxyPort=prefs.proxyPort==0?8080:Math.Max(1,Math.Min(65535,prefs.proxyPort));
            try{Engine.ApplyNetwork(prefs.channel,prefs.mirrorBase,prefs.proxyMode,prefs.proxyHost,prefs.proxyPort,prefs.proxyUser,UnprotectPreference(prefs.proxySecret),prefs.downloadThreads,prefs.downloadRetries,prefs.downloadTimeoutSec);}
            catch{
                prefs.channel="auto";prefs.mirrorBase="";prefs.proxyMode="system";
                Engine.ApplyNetwork(prefs.channel,"",prefs.proxyMode,prefs.proxyHost,prefs.proxyPort,prefs.proxyUser,"",prefs.downloadThreads,prefs.downloadRetries,prefs.downloadTimeoutSec);
            }
            reducedMotion=prefs.reducedMotion;
            Engine.AutoDefault=prefs.autoHeap;
            Engine.DefaultWidth=prefs.defaultWidth;Engine.DefaultHeight=prefs.defaultHeight;
            Engine.DefaultFull=prefs.defaultFull;Engine.DefaultTitle=prefs.defaultTitle??"";
            Engine.DefaultHeapMiB=prefs.defaultHeapMiB>0?prefs.defaultHeapMiB:3072;
            Engine.DefaultJvmArgs=prefs.defaultJvmArgs??"";
            Engine.DefaultGameArgs=prefs.defaultGameArgs??"";
            Engine.DefaultJava=prefs.defaultJava??"";
        }
        CancellationTokenSource work;
        string saved="", report="";
        bool ready, cancelling, exitAfterWork, launching;
        int tab;
        string CurrentVersion {get{return prefs.follow&&VersionOk(prefs.latest)?prefs.latest:Pin;}}
        bool Configured {get{Guid key;return Guid.TryParseExact(distribution.clientId??"","D",out key)&&key!=Guid.Empty&&distribution.clientId==AppRegistration.Id;}}
        T UI<T>(string key) where T:FrameworkElement{return (T)view.FindName(key);}
        Button Btn(string key){return UI<Button>(key);}
        TextBlock LabelOf(string key){return UI<TextBlock>(key);}
        void ShowUI(string key,bool show){UI<FrameworkElement>(key).Visibility=show?Visibility.Visible:Visibility.Collapsed;}
        void On(string key,Action action){Btn(key).Click+=(s,e)=>action();}
        MainWindow(bool forPreview):this(forPreview,null){}
        MainWindow(bool forPreview,string startupFile){
            preview=forPreview;
            var desk=SystemParameters.WorkArea;
            Width=Math.Min(1240,desk.Width*.96);Height=Math.Min(760,desk.Height*.95);
            MinWidth=Math.Min(824,desk.Width);MinHeight=Math.Min(510,desk.Height);
            WindowStartupLocation=WindowStartupLocation.CenterScreen;
            WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.CanResize;
            WindowChrome.SetWindowChrome(this,new WindowChrome{CaptionHeight=0,GlassFrameThickness=new Thickness(0),
                ResizeBorderThickness=new Thickness(6),CornerRadius=new CornerRadius(0),UseAeroCaptionButtons=false});
            Title="Starpost   ·   群星驿站";
#if TRAIL_PREVIEW
            Title+="   ·   群星足迹体验版";
#endif
            Icon=Bitmap("Starpost.ico");
            Background=Brushes.MidnightBlue;
            using(var src=Resource("Shell.xaml"))view=(Grid)XamlReader.Load(src);
            Content=view;
            BuiltIn.Prepare();
            distribution=new Distribution{minecraft=Pin,clientId=AppRegistration.Id,version="3.7.0",address=""};
            prefs=(preview?null:Read<Preferences>(SettingsFile))??new Preferences{follow=true,standard=true};
            if(!preview&&!File.Exists(SettingsFile)){string bc=InstallerDefaults.BootstrapChannel();if(bc!=null)prefs.channel=bc;int bt=InstallerDefaults.BootstrapThreads();if(bt>0)prefs.downloadThreads=bt;}
            NormalizePreferences();
            I18n.Configure(prefs.language);
            ApplyAppearance();
            if(!String.IsNullOrEmpty(prefs.assetObjects))try{Engine.UserAssetObjects=Engine.AssetObjects(prefs.assetObjects);}catch{prefs.assetObjects=null;}
            NormalizeServers();
            if(String.IsNullOrWhiteSpace(prefs.stationAddress)||!AddressOk(prefs.stationAddress))prefs.stationAddress="";
            On("SyncCancel",()=>{if(portalOp!=null)portalOp.Cancel();else Cancel();});
            if(prefs.address==null)prefs.address=distribution.address;
            if(!AddressOk(prefs.address)||prefs.address==null)prefs.address="";
            Fit(Width,Height); SizeChanged+=(s,e)=>Fit(e.NewSize.Width,e.NewSize.Height);
            Action zoom=()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
            On("Minimize",()=>WindowState=WindowState.Minimized);On("Maximize",zoom);On("Exit",Close);
            UI<Grid>("Header").MouseLeftButtonDown+=(s,e)=>{
                if(e.ClickCount==2)zoom();else if(e.LeftButton==MouseButtonState.Pressed)DragMove();
            };
            WireStation();
            Closing+=ClosingPortal;
            StateChanged+=OnWindowStateChanged;
            ConfigureTray();
            Closed+=(s,e)=>{DisposeTray();pingStop.Cancel();if(portalOp!=null)portalOp.Cancel();ForgetPortal();portal.Dispose();};
            Loaded+=async (s,e)=>{if(!preview){await ReadState();if(!String.IsNullOrEmpty(startupFile)){try{InspectInstance(startupFile,false,null,false);}catch(Exception ex){Notice("未能打开整合包",ex.Message.Length<200?ex.Message:"请核对整合包格式。");}}StartupUpdateCheck();}};
            Navigate(7);
        }
        async Task ReadState(){
            if(preview)return;
            int revision=++reading;
            bool mod=false;string v=CurrentVersion;var selected=SelectedServer;var root=GameRoot;
            Auth.Label[] labels=new Auth.Label[0];string error=null;
            if(Configured)try{labels=await Task.Run(()=>Auth.Accounts(Home,distribution.clientId));}
            catch(Auth.LoginError e){error=e.Message;}

            bool installed=selected!=null?await Task.Run(()=>ServerReady(root,selected)):
                (!prefs.follow||VersionOk(prefs.latest))&&await Task.Run(()=>Engine.Ready(root,v,mod));
            if(revision!=reading||work!=null)return;
            gameAccounts=labels;vaultProblem=error;

            var active=labels.FirstOrDefault(a=>a.Current);
            gameKey=active==null?null:active.Key;
            saved=active==null?"":active.Name;ready=installed;RefreshUI();
        }
        int reading;
        void SavePreferences(){
            if(preview)return;
            try{
                Directory.CreateDirectory(Home);
                string path=SettingsFile+".new";
                File.WriteAllText(path,new JavaScriptSerializer().Serialize(prefs),new UTF8Encoding(false));
                if(File.Exists(SettingsFile))File.Replace(path,SettingsFile,null);else File.Move(path,SettingsFile);
            }catch{throw new IOException("无法保存设置，请确认本地文件夹可写。");}
        }
        void ApplyPreferences(){
            NormalizePreferences();
            if(!preview)SavePreferences();
            I18n.Configure(prefs.language);
            ConfigureTray();
            ApplyAppearance();
        }
        void Navigate(int n){
            if(OverlayVisible)return;
            if(n!=tab){EndSelection();objectQuery=null;}
            int previous=tab;if(previous!=n)Slide(UI<Grid>("PageRight"),0);
            if(n!=1 || (tab!=1 && !showGuide && !localBook)){trailKey=null;trailPage=0;showGuide=false;localBook=false;}
            tab=n;
            ShowUI("Selected",n!=0&&n!=6);
            ShowUI("LibraryView",n==7);ShowUI("PlayView",n==0);ShowUI("ContentView",n!=0&&n!=7);
            RefreshUI();
            if(previous!=0&&previous!=n){
                Slide(UI<FrameworkElement>(n==7?"LibraryPane":n==0?"PlayView":"ContentView"),TabIndexFor(n)<TabIndexFor(previous)?-1:1);
            }
        }
        void RefreshUI(){
            bool busy=work!=null;
            Fit(ActualWidth>0?ActualWidth:Width,Height);
            // Running work is reported by the task center and its compact overlay;
            // navigation stays available and pages never turn into a busy screen.
            foreach(var key in new[]{"PlayTab","DownloadTab","ServerTab","SettingsTab","Profile"})Btn(key).IsEnabled=true;
            var accountLabel=I18n.Raw(LabelOf("AccountName"));accountLabel.Text=String.IsNullOrEmpty(saved)?L("账户","Account"):saved;
            LabelOf("AccountName").Foreground=tab==6?Palette.AccentText():Palette.Text();
            Btn("Profile").ToolTip=L("账户与角色","Accounts and players");
            if(tab!=0&&tab!=7){ShowUI("PlayView",false);ShowUI("ContentView",true);}
            if(tab==7){RenderLibrary(busy);I18n.Apply(view);RefreshTaskFloatVisibility();return;}
            if(tab==0){
                LabelOf("SyncTitle").Text=SelectedServer==null?"同步游戏":SelectedServer.name;
                Btn("SyncCancel").IsEnabled=busy&&!cancelling&&!launching;
                Btn("SyncCancel").Content=cancelling?"正在取消":"取消";I18n.Apply(view);RefreshTaskFloatVisibility();return;
            }
            if(tab!=0){ShowUI("PageSide",false);Details();I18n.Apply(view);UpdateTaskSideBadge();}
            RefreshTaskFloatVisibility();
        }
    }
}