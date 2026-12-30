using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Starpost {
// Commit explicit choices to this server only once installation has completed.
// Dependency closure belongs to ServerManifest and never becomes a user override.
sealed class PlanChoice {
    readonly ServerPack original;
    readonly string catalog;
    HashSet<string> selected;
    public ServerPack Pack {get;private set;}
    public string Warning {get;private set;}
    PlanChoice(ServerPack p){
        original=p;
        var state=new {p.Schema,p.Release,p.Minecraft,p.Loader,p.Name,Items=p.Items.Select(x=>new {
            x.Project,x.Version,x.File,x.Name,x.Category,x.Side,x.Size,x.MinMemoryGB,x.Url,x.Requires,x.Conflicts
        }).ToArray()};
        using(var hash=SHA256.Create())
            catalog=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(
                new JavaScriptSerializer().Serialize(state)))).Replace("-","");
    }
    public static PlanChoice Open(ServerEntry item,ServerPack p){
        var result=new PlanChoice(p);
        var known=new HashSet<string>(item.knownMods??new string[0]);
        var saved=new HashSet<string>(item.selectedMods??new string[0]);
        var choices=p.Items.Where(x=>!x.Required&&(known.Contains(x.Project)?saved.Contains(x.Project):x.Selected));
        try{result.Apply(new HashSet<string>(choices.Select(x=>x.Project)));}
        catch(InvalidDataException){
            result.Recommend();
            result.Warning="原选择与新清单冲突，已列出建议组合。请重新核对。";
        }
        return result;
    }
    public bool Changed(ServerEntry old){
        return Warning!=null||catalog!=old.releaseKey||Pack.Digest!=old.digest||
            Pack.Minecraft!=old.installed||Pack.Loader!=old.loader||Pack.Count!=old.count;
    }
    public void Save(ServerEntry item){
        item.knownMods=original.Items.Where(x=>!x.Required).Select(x=>x.Project).ToArray();
        item.selectedMods=selected.ToArray();item.releaseKey=catalog;
        item.installedMods=InstalledFiles();
    }
    Dictionary<string,string> InstalledFiles(){
        return Pack.Items.Where(x=>x.Selected).ToDictionary(x=>x.Project,x=>x.File+" ("+x.Version+")");
    }
    public string Differences(ServerEntry item){
        if(item.installedMods==null)return "首次确认这份清单，所选文件见下方。";
        var current=InstalledFiles();var old=item.installedMods;
        var lines=new List<string>();
        if(item.installed!=Pack.Minecraft||item.loader!=Pack.Loader)
            lines.Add("环境变更   "+item.installed+" "+item.loader+"  →  "+Pack.Minecraft+" "+Pack.Loader);
        foreach(var pair in current){
            string before;
            if(!old.TryGetValue(pair.Key,out before))lines.Add("新增   "+pair.Value);
            else if(before!=pair.Value)lines.Add("更换   "+before+"  →  "+pair.Value);
        }
        foreach(var pair in old)if(!current.ContainsKey(pair.Key))lines.Add("不再加载   "+pair.Value);
        if(lines.Count!=0)return String.Join("\n",lines);
        return Changed(item)?"文件版本未变，清单或摘要有变化。请重新核对。":"所选版本与上次同步一致。";
    }
    public void Recommend(){
        Apply(new HashSet<string>(original.Items.Where(x=>!x.Required&&x.Selected).Select(x=>x.Project)));
    }
    public bool ByDependency(PackItem x){return !x.Required&&x.Selected&&!selected.Contains(x.Project);}
    public void Toggle(PackItem x){
        if(x.Required||ByDependency(x)||!Pack.Items.Contains(x))throw new InvalidOperationException("该项已被锁定。");
        var other=new HashSet<string>(selected);
        if(!other.Remove(x.Project))other.Add(x.Project);
        Apply(other);
    }
    void Apply(HashSet<string> ids){
        var next=original.Schema==2?ServerManifest.Select(original,ids):original;
        selected=ids;Pack=next;Warning=null;
    }
}

sealed partial class MainWindow {
    static string Category(string code){
        switch(code){
            case "api":return "前置库";
            case "performance":return "性能";
            case "map":return "地图";
            case "info":return "信息";
            case "visual":return "画面";
            case "gameplay":return "玩法";
            default:return "其他";
        }
    }
    static string Side(PackItem x){
        return x.Side=="both"?"双端锁定":x.Required?"客户端必选":x.Side=="adaptive"?"自适配":"可选";
    }
    static string Depends(ServerPack pack,PackItem x){
        Func<string[],string> names=ids=>String.Join("、",(ids??new string[0]).Select(
            id=>pack.Items.Where(y=>y.Project==id).Select(y=>y.Name).FirstOrDefault()??id));
        string required=names(x.Requires),conflict=names(x.Conflicts);
        return (x.MinMemoryGB>0?"   ·   建议 "+x.MinMemoryGB+" GB 内存":"")+
            (required!=""?"   ·   需要 "+required:"")+(conflict!=""?"   ·   互斥 "+conflict:"");
    }
    static string Labels(ServerPack pack){
        return "Minecraft "+pack.Minecraft+"   ·   "+(pack.Loader==""?"原版":"Fabric "+pack.Loader)+
            (String.IsNullOrEmpty(pack.Release)?"":"   ·   "+pack.Release);
    }
    static TextBlock Trimmed(string s,double size,string color,bool bold=false){
        var t=Copy(s,size,color,bold);t.TextTrimming=TextTrimming.CharacterEllipsis;t.TextWrapping=TextWrapping.NoWrap;
        t.ToolTip=s;return t;
    }
    void ModRow(Panel parent,PlanChoice selection,PackItem item,Action<PackItem> toggle){
        var row=new DockPanel();
        var border=new Border{BorderThickness=new Thickness(0,0,0,1),BorderBrush=Ink("#30415D"),
            Padding=new Thickness(0,11,0,11),Child=row};Add(parent,border);
        bool locked=item.Required||selection.ByDependency(item);
        string text=locked?(item.Required?Side(item):"依赖锁定"):item.Selected?"已选择":"＋ 选用";
        var action=ActionButton(text,()=>toggle(item));
        action.IsEnabled=!locked;action.Padding=new Thickness(12,7,12,7);action.MinWidth=102;action.Tag=item.Project;
        action.FontSize=14;action.Foreground=Ink(locked?"#FFFFFF":item.Selected?"#AEEAD8":"#FFDC98");
        action.Background=Ink(locked?"#364D6B":item.Selected?"#174445":"#30384A");
        Right(row,action);
        var column=new StackPanel();
        var top=new DockPanel();
        var chip=Copy(Category(item.Category),13,"#BED7F6");
        chip.Width=64;chip.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(chip,Dock.Left);Add(top,chip);
        Add(top,Trimmed(item.Name??item.File,17,"#F5F8FF",true));Add(column,top);
        string detail=(item.Required?"":Side(item)+"   ·   ")+item.File+Depends(selection.Pack,item);
        var bottom=Copy(detail,13,"#B8CBE5");bottom.Margin=new Thickness(64,2,0,0);Add(column,bottom);
        var link=Copy(item.Credit+"   ·   "+item.Version+"   ·   "+
            (item.Size/1048576.0).ToString("0.##")+" MiB",12,"#91AED2");
        link.ToolTip=item.Url;link.Margin=new Thickness(64,1,0,0);Add(column,link);
        Add(row,column);
    }
    Task<bool> ChoosePlan(ServerEntry item,PlanChoice choice,string directory,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        var done=new TaskCompletionSource<bool>();
        ShowUI("PlanOverlay",true);
        UI<Grid>("Header").IsEnabled=false;UI<Grid>("PlayView").IsEnabled=false;UI<Border>("ContentView").IsEnabled=false;
        var head=UI<StackPanel>("PlanHeader");var body=UI<StackPanel>("PlanBody");var foot=UI<StackPanel>("PlanFooter");
        var scroll=UI<ScrollViewer>("PlanScroll");
        var closed=ct.Register(()=>done.TrySetCanceled());
        Action<bool> finish=yes=>{closed.Dispose();Dismiss();done.TrySetResult(yes);};
        int filter=0;
        bool readingChanges=false;
        Action<string,bool> render=null;
        render=(changes,reset)=>{
            if(done.Task.IsCompleted||ct.IsCancellationRequested)return;
            head.Children.Clear();body.Children.Clear();foot.Children.Clear();
            var p=choice.Pack;bool confirm=changes!=null;
            var upper=new DockPanel();
            var back=ActionButton("取消",()=>finish(false));
            back.Style=(Style)view.Resources["Ghost"];Right(upper,back);
            Add(upper,Trimmed(confirm?"核对变更   ·   "+item.name:p.Name??"服主整合包",24,"#FFF5DB",true));
            Add(head,upper);
            var info=Trimmed((confirm?"":item.name+"   /   ")+Labels(p),14,"#BED2EE");
            info.Margin=new Thickness(0,3,0,8);Add(head,info);
            var tip=Copy(choice.Warning??"",13,"#FFD295");
            var actions=new DockPanel();
            if(!confirm){
                bool canChoose=p.Items.Any(x=>!x.Required);
                if(canChoose){
                    var buttons=new DockPanel{Margin=new Thickness(0,4,0,5)};
                    var restore=ActionButton("恢复建议",()=>{if(!readingChanges){choice.Recommend();render(null,false);}});
                    restore.Style=(Style)view.Resources["Ghost"];Right(buttons,restore);
                    var strip=new StackPanel{Orientation=Orientation.Horizontal};
                    string[] filters={"全部","必选","可选","自适配"};
                    for(int i=0;i<filters.Length;i++){
                        int index=i;
                        var b=ActionButton(filters[i],()=>{if(!readingChanges){filter=index;render(null,true);}});
                        b.Padding=new Thickness(14,7,14,7);b.MinWidth=70;b.FontSize=14;b.Margin=new Thickness(0,0,8,0);
                        b.Background=Ink(index==filter?"#3B5073":"#1E304C");
                        b.Foreground=Ink(index==filter?"#FFE0A4":"#C5D4ED");Add(strip,b);
                    }
                    Add(buttons,strip);Add(head,buttons);
                }
                Add(body,Copy(p.Loader==""?"本服使用原版，不需要额外模组。":
                    canChoose?"双端版本按服主清单锁定。自适配仅看内存，不检测显卡。模组来自 cdn.modrinth.com。":
                    "这份清单的客户端项目均为必选。文件来自 cdn.modrinth.com。",13,"#A4BCDE"));
                foreach(var x in p.Items.Where(x=>filter==0||filter==1&&x.Required||filter==2&&x.Side=="optional"||
                        filter==3&&x.Side=="adaptive").OrderBy(x=>x.Required?1:0)){
                    ModRow(body,choice,x,y=>{
                        if(readingChanges)return;
                        try{choice.Toggle(y);render(null,false);}
                        catch(InvalidDataException error){tip.Text=error.Message;}
                    });
                }
                if(body.Children.Count==1&&p.Items.Length>0)Add(body,Copy("本类暂无项目",15,"#B8CBE5"));
                var next=ActionButton("核对变更",async ()=>{
                    if(readingChanges)return;
                    readingChanges=true;
                    try{
                        string diff=await Task.Run(()=>Engine.PreviewServer(directory,item.id,p),ct);
                        if(!done.Task.IsCompleted)render(diff??"已核对本机文件。",true);
                    }catch(OperationCanceledException){}
                    catch(Exception e){tip.Text=e is InvalidDataException?e.Message:"无法核对本机文件，未同步。请检查游戏目录。";}
                    finally{readingChanges=false;}
                },true);
                Right(actions,next);
            }else{
                Add(body,Copy("本次同步",17,"#FFF0CC",true));
                Add(body,Copy(choice.Differences(item),14,"#A2E5CD"));
                Add(body,Copy(changes,14,"#CCDFF8"));
                Add(body,Copy("\n服主清单",16,"#FFF0CC",true));
                Add(body,Copy("服务器   "+item.address+"\n来源   "+item.source+"\n本次   "+p.Name,14,"#C5D9F5"));
                Add(body,Copy("所选内容 SHA-256   "+p.Digest,12,"#A1BDDE"));
                if(!String.IsNullOrEmpty(item.digest)){
                    Add(body,Copy("上次   Minecraft "+item.installed+"   ·   "+item.count+" 项   ·   "+item.digest,12,"#A1BDDE"));
                }
                foreach(var x in p.Items.Where(x=>x.Selected)){
                    Add(body,Copy("\n"+x.Name+"   ·   "+Side(x),15,"#F7FAFF",true));
                    Add(body,Copy(x.Credit+"\n"+x.Url,13,"#A4C0E4"));
                }
                tip.Text="第三方模组会在本机运行代码。请确认服主、来源和变更可信。不会在服务端安装。";
                Right(actions,ActionButton("信任并同步",()=>finish(true),true));
                Right(actions,ActionButton("返回调整",()=>render(null,true)));
            }
            if(String.IsNullOrWhiteSpace(tip.Text)&&!confirm)
                tip.Text="只同步本服选择。已有个人模组保留，冲突时暂停。";
            tip.Margin=new Thickness(0,0,0,7);Add(foot,tip);
            var count=Copy("已选 "+p.Count+" / "+p.Items.Length+" 项    ·    双端锁定 "+p.Items.Count(x=>x.Side=="both")+" 项",
                15,"#D4E6FC",true);
            count.VerticalAlignment=VerticalAlignment.Center;Add(actions,count);Add(foot,actions);
            if(reset)scroll.ScrollToTop();
            back.Focus();
        };
        render(null,true);
        return done.Task;
    }
}
}
