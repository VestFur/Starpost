using System.IO;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Text.RegularExpressions;
namespace Starpost {
sealed class RunConfig {
    public bool OwnRam,OwnJava,OwnDisplay,OwnArgs,OwnRole,Auto=false,Full;
    public int Memory=3072,W,H;
    public string Java="",Title="",Jvm="",Game="",Server="";
}
sealed partial class MainWindow {
    Action reloadSuggestion;
    RunConfig Config(GameProfile p){
        var d=new RunConfig{Auto=prefs.autoHeap,Memory=prefs.defaultHeapMiB,Java=prefs.defaultJava??"",Jvm=prefs.defaultJvmArgs??"",
            Game=prefs.defaultGameArgs??"",W=prefs.defaultWidth,H=prefs.defaultHeight,Title=prefs.defaultTitle??"",Full=prefs.defaultFull};
        if(p==null)return d;
        d.OwnRam=p.heapMiB!=0||p.memoryAuto;
        if(d.OwnRam){d.Auto=p.memoryAuto;if(p.heapMiB>0)d.Memory=p.heapMiB;}
        d.OwnJava=p.ResolvedJavaMode!="inherit";
        if(d.OwnJava)d.Java=p.java??"";
        d.OwnDisplay=p.OwnDisplay;
        if(d.OwnDisplay){d.W=p.windowWidth;d.H=p.windowHeight;d.Title=p.windowTitle??"";d.Full=p.fullscreen;}
        d.OwnArgs=p.argumentsOverride||!String.IsNullOrEmpty(p.jvmArgs)||!String.IsNullOrEmpty(p.gameArgs);
        if(p.argumentsOverride||!String.IsNullOrEmpty(p.jvmArgs))d.Jvm=p.jvmArgs??"";
        if(p.argumentsOverride||!String.IsNullOrEmpty(p.gameArgs))d.Game=p.gameArgs??"";
        d.Server=p.autoJoinServer??"";d.OwnRole=d.Server!="";
        return d;
    }
    void CommitLaunch(GameProfile p,RunConfig c){
        if(p==null){
            if(c.Java!=""&&prefs.defaultJava!=c.Java)c.Java=Engine.ValidateJavaSelection(c.Java);
            var json=new System.Web.Script.Serialization.JavaScriptSerializer();
            string before=json.Serialize(prefs);
            try{
                prefs.defaultJava=c.Java;prefs.defaultHeapMiB=c.Memory;prefs.autoHeap=c.Auto;
                prefs.defaultJvmArgs=c.Jvm;prefs.defaultGameArgs=c.Game;prefs.defaultWidth=c.W;prefs.defaultHeight=c.H;
                prefs.defaultTitle=c.Title;prefs.defaultFull=c.Full;
                ApplyPreferences();
            }catch{prefs=json.Deserialize<Preferences>(before);NormalizePreferences();throw;}
            return;
        }
        var next=p.Clone();
        if(!c.OwnJava)Engine.SetJavaMode(next,"inherit");
        else if(c.Java!=(p.java??"")||p.ResolvedJavaMode=="inherit")Engine.SelectJava(next,c.Java);
        next.heapMiB=c.OwnRam?c.Memory:0;next.memoryAuto=c.OwnRam&&c.Auto;
        next.displayOverride=c.OwnDisplay;next.windowWidth=c.OwnDisplay?c.W:0;next.windowHeight=c.OwnDisplay?c.H:0;
        next.fullscreen=c.OwnDisplay&&c.Full;next.windowTitle=c.OwnDisplay?c.Title:"";
        next.argumentsOverride=c.OwnArgs;next.jvmArgs=c.OwnArgs?c.Jvm:"";next.gameArgs=c.OwnArgs?c.Game:"";
        next.autoJoinServer=c.OwnRole?c.Server:"";
        if(next.autoJoinServer!=""&&!Engine.QuickPlaySupported(p.mc))throw new InvalidDataException(L("自动进入需要 1.20 或更新版本。","Auto join requires 1.20 or newer."));
        Library.Configure(GameRoot,p,next);
    }
    void LaunchEditor(GameProfile p,StackPanel host){
        bool global=p==null;
        var defaults=Config(null);var current=Config(p);var refp=p??CurrentAccountProfile();
        Action rebuild=()=>{if(global)RefreshUI();else RefreshShelf();};
        var restore=Act("run.reset",global?L("还原默认","Reset"):L("恢复继承","Inherit defaults"),()=>{
            DialogStart(global?L("重置全局启动设置？","Reset global launch settings?"):L("恢复跟随全局？","Inherit global defaults?"),
                global?L("保留各版本已单独指定的设置。","Version overrides stay in place."):L("清除此版本的启动覆盖项，不影响其他版本。","Only this version's overrides will be cleared."));
            DialogActions(ActionButton("取消",Dismiss),Act("run.confirm",L("确认","Confirm"),()=>{
                Dismiss();try{CommitLaunch(p,new RunConfig());rebuild();}catch(Exception e){Notice(L("未保存","Not saved"),FriendlyConfigError(e));}
            },"primary"));
        });
        if(!global)SectionHead(host,L("启动设置","Launch"),"",restore);
        else Setting(host,L("参考版本","Reference version"),refp==null?"—":refp.name,Tools(restore));
        Func<string,string,bool,CheckBox> group=(id,heading,own)=>{
            var row=new DockPanel{Margin=new Thickness(0,20,0,0)};
            var box=Switch("own."+id,L("单独设置","Override"),global||own);
            if(global)box.Visibility=Visibility.Collapsed;
            AtRight(row,box);Add(row,Line(heading,16,Palette.AccentText(),true));Add(host,row);return box;
        };
        Func<string,string,int,TextBox> field=(id,val,n)=>{
            var t=TagAs(ProField(val,n),"run."+id);t.Width=325;t.ToolTip=val;
            t.TextChanged+=(s,e)=>t.ToolTip=t.Text;return t;
        };
        Action<CheckBox,Action> watch=(b,act)=>{b.Checked+=(s,e)=>act();b.Unchecked+=(s,e)=>act();act();};
        var ownRam=group("ram",L("内存","Memory"),current.OwnRam);
        var auto=Switch("run.auto",L("自动","Auto"),(global||current.OwnRam?current:defaults).Auto);
        auto.Margin=new Thickness(0,0,10,0);
        var ram=field("ram",(global||current.OwnRam?current:defaults).Memory.ToString(),8);ram.Width=83;
        var memory=new StackPanel{Orientation=Orientation.Horizontal};Add(memory,auto);Add(memory,ram);
        var line=new DockPanel{Margin=new Thickness(0,7,0,0)};AtRight(line,memory);
        var unit=Line(L("上限（MiB）","Heap (MiB)"),14,Palette.Text(),true);unit.VerticalAlignment=VerticalAlignment.Center;Add(line,unit);Add(host,line);
        var advice=TagAs(HomeText("",13,Palette.Muted()),"run.advice");advice.VerticalAlignment=VerticalAlignment.Center;
        int suggested=0;string manual=ram.Text;
        ram.TextChanged+=(s,e)=>{if(auto.IsChecked!=true)manual=ram.Text;};
        Action recalc=()=>{
            int total,ignored;Engine.MemoryInfo(out total,out ignored);
            try{suggested=Engine.AutoFor(GameRoot,refp);}catch{advice.Text=L("请重新打开启动设置","Reopen launch settings");return;}
            if(auto.IsChecked==true)ram.Text=Engine.ExecutableHeap(suggested).ToString();
            advice.Text=HeapSummary(suggested,total);advice.ToolTip=L("F5 重算","F5 to recalculate");
        };
        reloadSuggestion=recalc;Add(host,Rule(advice,7));recalc();
        watch(auto,()=>{ram.Text=auto.IsChecked==true?Engine.ExecutableHeap(suggested).ToString():manual;ram.IsEnabled=ownRam.IsChecked==true&&auto.IsChecked!=true;});
        watch(ownRam,()=>{
            auto.IsEnabled=ownRam.IsChecked==true;
            if(!auto.IsEnabled){manual=defaults.Memory.ToString();auto.IsChecked=defaults.Auto;ram.Text=defaults.Auto?Engine.ExecutableHeap(suggested).ToString():manual;}
            ram.IsEnabled=auto.IsEnabled&&auto.IsChecked!=true;
        });
        var ownJava=group("java","Java",current.OwnJava);
        var java=field("java",current.Java,260);java.TextWrapping=TextWrapping.Wrap;
        Setting(host,L("路径","Path"),L("留空自动选择","Blank for auto")+(refp==null?"":" · Java "+Engine.MajorFor(refp.mc)),java);
        watch(ownJava,()=>{java.IsEnabled=ownJava.IsChecked==true;if(!java.IsEnabled)java.Text=defaults.Java;});
        var browse=Act("run.browse",L("浏览 Java","Browse Java"),()=>{
            var pick=new Microsoft.Win32.OpenFileDialog{Filter="Java|javaw.exe",CheckFileExists=true};
            if(pick.ShowDialog(this)==true)java.Text=pick.FileName;
        });
        browse.HorizontalAlignment=HorizontalAlignment.Right;Add(host,browse);
        watch(ownJava,()=>browse.IsEnabled=ownJava.IsChecked==true);
        var ownDisplay=group("display",L("窗口","Window"),current.OwnDisplay);
        var title=field("title",current.Title,64);
        Setting(host,L("标题","Title"),null,title);
        var width=field("width",current.W==0?"":current.W.ToString(),5);
        var height=field("height",current.H==0?"":current.H.ToString(),5);
        var sizes=new StackPanel{Orientation=Orientation.Horizontal};
        width.Width=height.Width=73;Add(sizes,width);
        var times=Line("   ×   ",14,Palette.Muted());times.VerticalAlignment=VerticalAlignment.Center;Add(sizes,times);Add(sizes,height);
        Setting(host,L("宽度与高度","Size"),null,sizes);
        var full=Switch("run.full","",current.Full);
        Setting(host,L("启动时全屏","Start full screen"),null,full);
        watch(ownDisplay,()=>{
            title.IsEnabled=width.IsEnabled=height.IsEnabled=full.IsEnabled=ownDisplay.IsChecked==true;
            if(!title.IsEnabled){title.Text=defaults.Title;width.Text=defaults.W==0?"":defaults.W.ToString();height.Text=defaults.H==0?"":defaults.H.ToString();full.IsChecked=defaults.Full;}
        });
        var ownArgs=group("args",L("启动参数","Arguments"),current.OwnArgs);
        var jvm=field("jvm",current.Jvm,2000);var game=field("game",current.Game,2000);
        foreach(var arg in new[]{jvm,game}){arg.TextWrapping=TextWrapping.Wrap;arg.Height=62;arg.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;}
        Setting(host,L("JVM 参数","JVM"),null,jvm);
        Setting(host,L("游戏参数","Game"),null,game);
        watch(ownArgs,()=>{jvm.IsEnabled=game.IsEnabled=ownArgs.IsChecked==true;if(!jvm.IsEnabled){jvm.Text=defaults.Jvm;game.Text=defaults.Game;}});
        string[] modes={"","microsoft","thirdparty","offline"};
        string[] modeLabels={global?L("自动","Auto"):L("跟随全局","Inherit"),L("微软账户","Microsoft"),L("第三方账户","Third party"),L("离线角色","Offline")};
        int initialMode=Math.Max(0,Array.IndexOf(modes,global?prefs.authMode:InstanceLoginOverride(p)));
        var login=Choice("run.login",modeLabels,initialMode,165,i=>{
            if(global)SaveHomeMode(modes[i]);else SaveInstanceLoginMode(p,modes[i]);
        });
        Setting(host,L("登录方式","Sign-in"),L("更改后立即保存","Saved immediately"),login);
        var server=field("server",current.Server,255);
        if(!global){
            if(Engine.LocalVersion(p))Setting(host,L("离线角色","Offline player"),Engine.LocalRoster.Read(Home).Choice(p.id),Act("run.role",L("选择角色","Choose player"),()=>LocalPicker(p,false),"secondary"));
            Setting(host,L("自动进入","Auto join"),L("留空关闭","Blank to disable"),server);
        }
        var result=TagAs(HomeText("",13,Palette.Good()),"run.status");
        var save=Act("run.save",L("保存设置","Save"),()=>{
            result.Foreground=Palette.Bad();
            var c=new RunConfig{OwnRam=ownRam.IsChecked==true,OwnJava=ownJava.IsChecked==true,OwnDisplay=ownDisplay.IsChecked==true,OwnArgs=ownArgs.IsChecked==true,
                OwnRole=!global,Auto=auto.IsChecked==true,Java=java.Text.Trim(),Title=title.Text.Trim(),Full=full.IsChecked==true,
                Jvm=jvm.Text.Trim(),Game=game.Text.Trim(),Server=server.Text.Trim()};
            if(!int.TryParse(manual.Trim(),out c.Memory)||c.Memory<1024||c.Memory>32768){
                if(!c.Auto){result.Text=L("内存请填 1024 到 32768 之间的整数。","Enter 1024 to 32768 MiB.");return;}
                c.Memory=current.Memory;
            }
            if(c.Java!=""&&!Regex.IsMatch(c.Java,@"\A[A-Za-z]:\\(?:[^\\/:*?""<>|;\x00-\x1f]+\\)*bin\\javaw\.exe\z",RegexOptions.IgnoreCase)){
                result.Text=L("请填以 \\bin\\javaw.exe 结尾的本机路径，或留空。","Enter a local path ending in \\bin\\javaw.exe or leave blank.");return;
            }
            if(c.Title.Any(x=>Char.IsControl(x)||Char.GetUnicodeCategory(x)==System.Globalization.UnicodeCategory.Format)){
                result.Text=L("请使用可见字符。","Use visible characters in the title.");return;
            }
            if((width.Text.Trim()!=""||height.Text.Trim()!="")&&(!int.TryParse(width.Text,out c.W)||!int.TryParse(height.Text,out c.H)||c.W==0||c.H==0)){
                result.Text=L("宽高需同时填写或同时留空。","Enter both dimensions or neither.");return;
            }
            if(c.W!=0&&(c.W<320||c.W>7680||c.H<240||c.H>4320)){result.Text=L("窗口大小","Window size")+"    320–7680 × 240–4320";return;}
            if(c.Server!=""&&!AddressOk(c.Server)){result.Text=L("请检查服务器地址。","Check server address.");return;}
            try{Engine.ValidateLaunchOptions(c.Jvm,c.Game,c.W,c.H);}
            catch(Exception e){result.Text=L(e.Message,"Check dimensions or reserved arguments.");return;}
            try{
                CommitLaunch(p,c);
                if(!global){p=refp=Library.SettingsFor(GameRoot,p.id);current=Config(p);}else current=c;
            }catch(Exception e){result.Text=FriendlyConfigError(e);return;}
            current=c;result.Foreground=Palette.Good();
            result.Text=L("已保存","Saved");
        },"primary");
        var end=new DockPanel{Margin=new Thickness(0,15,0,15)};AtRight(end,save);Add(end,result);Add(host,end);
    }
}
}

