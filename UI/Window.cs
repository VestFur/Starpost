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
[assembly:AssemblyVersion("2.2.1.0")]

namespace Starpost {
    sealed class Distribution {
        public string minecraft {get;set;}
        public string version {get;set;}
        public string clientId {get;set;}
        public string address {get;set;}
        public string clientSha256 {get;set;}
    }
    sealed class Preferences {
        public List<ServerEntry> servers {get;set;}
        public string selected {get;set;}
        public string channel {get;set;}
        public string folder {get;set;}
        public bool optimized {get;set;}
        public bool follow {get;set;}
        public string address {get;set;}
        public string latest {get;set;}
    }

    sealed partial class MainWindow:Window {
        const string Pin="26.4.1";
        static readonly string Base=AppDomain.CurrentDomain.BaseDirectory;
#if TRAIL_PREVIEW
        const string LocalFolder="Starpost-Footprints-Preview",GateName=@"Local\Starpost.Footprints.Preview";
#else
        const string LocalFolder="Starpost",GateName=@"Local\Starpost.Standalone.Player.2";
#endif
        static readonly string Home=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),LocalFolder);
        static readonly string SettingsFile=System.IO.Path.Combine(Home,"launcher-v22.json");
        static readonly string ReleaseFile=System.IO.Path.Combine(Base,"release.json");
        static readonly string Pack=System.IO.Path.Combine(Base,@"client\Starpost.mrpack");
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
            var r=Read<Distribution>(ReleaseFile);
            if(r==null||r.minecraft!=Pin||!AddressOk(r.address)||!File.Exists(Pack))return false;
            using(var hash=SHA256.Create())using(var file=File.OpenRead(Pack))
                return BitConverter.ToString(hash.ComputeHash(file)).Replace("-","").Equals(r.clientSha256,StringComparison.OrdinalIgnoreCase);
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
                        c.DrawEllipse(Brushes.Moccasin,null,icon?new Point(32,32):new Point(1040,307),icon?19:74,icon?19:74);
                    }
                    var image=new DrawingImage(art);image.Freeze();return image;
                }
                var b=new BitmapImage(); b.BeginInit(); b.StreamSource=stream;b.CacheOption=BitmapCacheOption.OnLoad;b.EndInit();b.Freeze();return b;
            }
        }
        [STAThread] static int Main(string[] args){
            try{
                if(args.Length==1&&args[0]=="--check")return CheckDistribution()?0:2;
                var app=new Application();
                app.DispatcherUnhandledException+=(s,e)=>{
                    e.Handled=true;
                    MessageBox.Show("这一步没有完成，请稍后重试。","群星驿站",MessageBoxButton.OK,MessageBoxImage.Information);
                };
#if REVIEW
                return Screens();
#else
                using(var gate=new Mutex(false,GateName)){
                    bool own;
                    try{own=gate.WaitOne(0);}catch(AbandonedMutexException){own=true;}
                    if(!own){MessageBox.Show("群星驿站已经打开。","Starpost");return 0;}
                    try{return app.Run(new MainWindow(false));}finally{gate.ReleaseMutex();}
                }
#endif
            }catch{
#if REVIEW
                throw;
#else
                if(args.Length==0)MessageBox.Show("启动器没有打开，请完整解压发行包并确认已安装 .NET Framework 4.8。","群星驿站");
                return 2;
#endif
            }
        }
        readonly Grid view;
        readonly bool preview;
        readonly Distribution distribution;
        Preferences prefs;
#if TRAIL_PREVIEW
        string GameRoot {get{return Home;}}
#else
        string GameRoot {get{return FolderOk(prefs.folder)?prefs.folder:Home;}}
#endif
        static bool FolderOk(string path){
            try{return !string.IsNullOrEmpty(path)&&Regex.IsMatch(path,@"^[a-zA-Z]:\\")
                &&System.IO.Path.GetFullPath(path)==path&&System.IO.Path.GetFileName(path)=="StarpostFiles"
                &&new DriveInfo(System.IO.Path.GetPathRoot(path)).DriveType==DriveType.Fixed;}
            catch{return false;}
        }
        CancellationTokenSource work;
        string saved="", report="";
        bool ready, cancelling, exitAfterWork, launching;
        int tab;
        string CurrentVersion {get{return prefs.follow&&VersionOk(prefs.latest)?prefs.latest:Pin;}}
        bool Configured {get{Guid key;return Guid.TryParseExact(distribution.clientId??"","D",out key)&&key!=Guid.Empty;}}
        T UI<T>(string key) where T:FrameworkElement{return (T)view.FindName(key);}
        Button Btn(string key){return UI<Button>(key);}
        TextBlock LabelOf(string key){return UI<TextBlock>(key);}
        void ShowUI(string key,bool show){UI<FrameworkElement>(key).Visibility=show?Visibility.Visible:Visibility.Collapsed;}
        void On(string key,Action action){Btn(key).Click+=(s,e)=>action();}
        void Fit(double w,double h){
            bool small=w<980;
            UI<FrameworkElement>("Header").Margin=new Thickness(small?17:36,0,small?10:22,0);
            UI<FrameworkElement>("Tabs").Margin=new Thickness(0,0,small?29:54,0);
            LabelOf("AccountName").MaxWidth=small?43:112;
            UI<FrameworkElement>("Hero").Margin=new Thickness(small?42:70,h<610?0:32,0,0);
            UI<FrameworkElement>("HeroTitle").LayoutTransform=new ScaleTransform(small?.82:1,small?.82:1);
            UI<FrameworkElement>("Dock").Margin=new Thickness(small?22:49,h<610?15:23,small?22:49,h<610?15:23);
            Btn("Primary").Width=small?184:226;
        }
        MainWindow(bool forPreview){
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
            UI<Image>("Backdrop").Source=Bitmap("Night.png");
            distribution=Read<Distribution>(ReleaseFile)??new Distribution();
            prefs=(preview?null:Read<Preferences>(SettingsFile))??new Preferences{follow=true};
            NormalizeServers();
            if(prefs.address==null)prefs.address=distribution.address;
            if(!AddressOk(prefs.address)||prefs.address==null)prefs.address="";
            Fit(Width,Height); SizeChanged+=(s,e)=>Fit(e.NewSize.Width,e.NewSize.Height);
            Action zoom=()=>WindowState=WindowState==WindowState.Maximized?WindowState.Normal:WindowState.Maximized;
            On("Minimize",()=>WindowState=WindowState.Minimized);On("Maximize",zoom);On("Exit",Close);
            UI<Grid>("Header").MouseLeftButtonDown+=(s,e)=>{
                if(e.ClickCount==2)zoom();else if(e.LeftButton==MouseButtonState.Pressed)DragMove();
            };
            On("PlayTab",()=>Navigate(0));On("SocialTab",()=>Navigate(1));On("SettingsTab",()=>Navigate(2));
            On("ServerTab",()=>Navigate(3));
            On("Guide",()=>{
                Navigate(1);showGuide=true;Navigate(1);
            });
            On("Edition",()=>Navigate(SelectedServer==null?2:3));On("Profile",()=>{if(saved=="")Login();else Navigate(2);});
            On("Primary",Primary);On("Check",CheckUpdates);
            KeyDown+=(s,e)=>{if(e.Key==Key.Escape){
                if(work!=null)Cancel();else if(OverlayVisible)Dismiss();else Navigate(0);
            }};
            Closing+=(s,e)=>{if(work!=null){e.Cancel=true;exitAfterWork=true;Cancel();}};
            Closed+=(s,e)=>pingStop.Cancel();
            Loaded+=async (s,e)=>{if(!preview)await ReadState();};
            Navigate(0);
        }
        async Task ReadState(){
            int revision=++reading;
            bool mod=prefs.optimized;string v=CurrentVersion;var selected=SelectedServer;var root=GameRoot;
            var name=await Task.Run(()=>Configured?Auth.SavedName(Home,distribution.clientId):"");
            bool installed=selected!=null?await Task.Run(()=>ServerReady(root,selected)):
                (!prefs.follow||VersionOk(prefs.latest))&&await Task.Run(()=>Engine.Ready(root,v,mod));
            if(revision!=reading||work!=null)return;
            saved=name;ready=installed;RefreshUI();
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
        void Navigate(int n){
            if(work!=null||OverlayVisible)return;
            if(n!=1 || tab!=1){trailKey=null;trailPage=0;showGuide=false;}
            tab=n;
            ShowUI("PlayView",n==0);ShowUI("ContentView",n!=0);
            UI<Border>("Selected").Margin=new Thickness(29+86*(n==3?1:n==0?0:n+1),0,0,0);
            RefreshUI();
            if(n!=0)((ScrollViewer)UI<Border>("ContentView").Child).ScrollToTop();
        }
        void RefreshUI(){
            bool busy=work!=null;
            foreach(var key in new[]{"PlayTab","ServerTab","SocialTab","SettingsTab","Profile","Guide","Edition","Check"}) Btn(key).IsEnabled=!busy;
            ShowUI("Work",busy);ShowUI("ReadyInfo",!busy);
            LabelOf("AccountName").Text=!Configured?"账号":saved==""?"登录":saved;
            Btn("Profile").ToolTip=!Configured?"登录尚未开放":"管理游戏账号";
            bool unknown=prefs.follow&&!VersionOk(prefs.latest);
            LabelOf("EditionTitle").Text=prefs.optimized&&(unknown||CurrentVersion==Pin)?(unknown?"兼容时优化":"流畅优化"):"原版生存";
            LabelOf("EditionVersion").Text=unknown?"Minecraft  ·  最新正式版":"Minecraft "+CurrentVersion+(prefs.follow?"  ·  跟随正式版":"  ·  群服版");
            LabelOf("State").Text=report!=""?report:ready?"游戏已安装":"";
            ShowUI("Check",!(ready&&!Configured));
            LabelOf("PrimaryText").Text=busy?(cancelling?"正在取消":launching?"正在启动":"取消"):
                !ready?"下载游戏":!Configured?"检查更新":saved==""?"登录并开始":"启动游戏";
            Btn("Primary").IsEnabled=!cancelling&&!launching;
            var icon=UI<System.Windows.Shapes.Path>("PrimaryGlyph");
            icon.Data=Geometry.Parse(busy?"M1,1 L17,17 M1,17 L17,1":!ready?
                "M10,0 V14 M4,8 L10,14 16,8 M0,14 V20 H20 V14":!Configured?
                "M18,6 A9,9 0 1 0 19,14 M18,0 V6 H12":"M3,0 L18,9 3,18 Z");
            icon.Fill=!busy&&ready&&Configured?Ink("#302018"):Brushes.Transparent;
            if(SelectedServer!=null)ServerHome(SelectedServer,busy);
            else Btn("Check").Content="检查更新";
            if(tab!=0)Details();
        }
    }
}
