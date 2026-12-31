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
    readonly PersonalPlan personal;
    readonly string catalog;
    HashSet<string> selected;
    public ServerPack Pack {get;private set;}
    public string Warning {get;private set;}
    public bool DeferMusic,AddAddress;
    public Engine.Review Repairs;
    PlanChoice(ServerEntry entry,ServerPack p,PersonalPlan own){
        personal=own;
        original=p;
        var state=new {entry.id,entry.address,entry.source,p.OwnerOrigin,p.Schema,p.Release,p.Minecraft,p.Loader,p.Name,Items=p.Items.Select(x=>new {
            x.Project,x.Version,x.File,x.Name,x.Category,x.Side,x.Size,x.MinMemoryGB,x.Url,x.Requires,x.Conflicts
        }).ToArray()};
        using(var hash=SHA256.Create())
            catalog=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(
                new JavaScriptSerializer().Serialize(state)))).Replace("-","");
    }
    public static PlanChoice Open(ServerEntry item,ServerPack p,PersonalPlan own){
        var result=new PlanChoice(item,p,own);
        var known=new HashSet<string>(item.knownMods??new string[0]);
        var saved=new HashSet<string>(item.selectedMods??new string[0]);
        var choices=p.Items.Where(x=>!x.Required&&x.Side!="dependency"&&(known.Contains(x.Project)?saved.Contains(x.Project):x.Selected));
        try{result.Apply(new HashSet<string>(choices.Select(x=>x.Project)));}
        catch(InvalidDataException){
            try{result.Recommend();}
            catch(InvalidDataException){result.Apply(new HashSet<string>());}
            result.Warning="原选择与当前依赖冲突，已仅保留可用组合。请在下页核对移出和新增，不会自动应用。";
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
        if(item.installedMods==null)return item.knownMods==null?"首次确认这份清单，所选文件见下方。":
            "已沿用该服务器同项目的勾选偏好。地址或来源有变化，请重新核对内容和来源。";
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
        Apply(new HashSet<string>(original.Items.Where(x=>!x.Required&&x.Side!="dependency"&&x.Selected).Select(x=>x.Project)));
    }
    public bool ByDependency(PackItem x){return !x.Required&&x.Selected&&!selected.Contains(x.Project);}
    public void Toggle(PackItem x){
        if(x.Required||x.Side=="dependency"||ByDependency(x)||!Pack.Items.Contains(x))throw new InvalidOperationException("该项已被锁定。");
        var other=new HashSet<string>(selected);
        if(!other.Remove(x.Project))other.Add(x.Project);
        Apply(other);
    }
    void Apply(HashSet<string> ids){
        var requested=new HashSet<string>(ids);
        if(personal!=null)foreach(var item in original.Items){
            if((item.ProjectKey!=null&&personal.Borrowed.ContainsKey(item.ProjectKey))||
                 item.ProvidedProjects.Keys.Any(personal.Borrowed.ContainsKey))requested.Add(item.Project);
        }
        var next=original.Schema>=2?ServerManifest.Select(original,requested):original;
        next=ServerManifest.WithPersonal(next,personal);selected=ids;Pack=next;Warning=null;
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
            default:return code=="other"?"其他":code;
        }
    }
    static string Side(PackItem x){
        return x.Side=="personal"?"我的自选":x.Side=="library"?"自选前置":x.Side=="dependency"?"自动前置":x.Side=="both"?"双端锁定":x.Required?"客户端必选":x.Side=="adaptive"?"自适配":"可选";
    }
    static string Depends(ServerPack pack,PackItem x){
        Func<string[],string> names=ids=>String.Join("、",(ids??new string[0]).Select(
            id=>pack.Items.Where(y=>y.Project==id).Select(y=>y.Name).FirstOrDefault()??id));
        string required=names(x.Requires),conflict=names(x.Conflicts);
        return (x.MinMemoryGB>0?"   ·   建议 "+x.MinMemoryGB+" GB 内存":"")+
            (required!=""?"   ·   需要 "+required:"")+(conflict!=""?"   ·   互斥 "+conflict:"");
    }
    static string Labels(ServerPack pack){
        return "Minecraft "+pack.Minecraft+"   ·   "+(pack.Loader==""?"原版":pack.LocalLibrary&&pack.LocalPlatform!="fabric"?pack.Loader:"Fabric "+pack.Loader)+
            (String.IsNullOrEmpty(pack.Release)?"":"   ·   "+pack.Release);
    }
    static TextBlock Trimmed(string s,double size,string color,bool bold=false){
        var t=Copy(s,size,color,bold);t.TextTrimming=TextTrimming.CharacterEllipsis;t.TextWrapping=TextWrapping.NoWrap;
        t.ToolTip=s;return t;
    }
    static string Publisher(PackItem x){
        if(x.Origin=="github"||x.Origin=="owner"||x.Project.StartsWith("owner-",StringComparison.Ordinal))return x.Credit;
        return "Modrinth  /  "+(x.Personal?x.ProjectKey:x.Project);
    }
    static string FileSize(int size){
        return size>=1048576?(size/1048576d).ToString("0.##")+" MiB":Math.Ceiling(size/1024d)+" KiB";
    }
    static string FileDetails(PackItem x){
        string text=x.File+"   ·   "+x.Size+" 字节\n"+x.Credit+"\n"+x.Url;
        if(!String.IsNullOrEmpty(x.Sha256))text+="\nSHA-256  "+x.Sha256;
        if(!String.IsNullOrEmpty(x.Sha512))text+="\nSHA-512  "+x.Sha512;
        if(!String.IsNullOrEmpty(x.Sha1))text+="\nSHA-1  "+x.Sha1;
        return text;
    }
    static string OriginLabel(string source){
        Uri uri;
        return Uri.TryCreate(source,UriKind.Absolute,out uri)&&uri.Scheme=="https"?uri.Authority:"本地清单";
    }
    static string BriefDiff(PlanChoice choice,ServerEntry item){
        var raw=choice.Differences(item);
        if(item.installedMods==null)return raw.Replace("所选文件见下方","完整文件列表可在明细中查看");
        var p=choice.Pack;
        var abbreviations=new Dictionary<string,string>();
        foreach(var x in p.Items)abbreviations[x.File+" ("+x.Version+")"]=x.Name+" "+x.Version;
        foreach(var old in item.installedMods){
            var name=p.Items.FirstOrDefault(m=>m.Project==old.Key);
            var prior=old.Value??"";
            int cut=prior.LastIndexOf(" (",StringComparison.Ordinal);
            if(prior.Length>0&&!abbreviations.ContainsKey(prior))
                abbreviations[prior]=(name==null?old.Key:name.Name)+(cut>0?prior.Substring(cut):"");
        }
        foreach(var pair in abbreviations.OrderByDescending(a=>a.Key.Length))raw=raw.Replace(pair.Key,pair.Value);
        return raw;
    }
    Button Reveal(string name,string close,StackPanel area,Action fill){
        area.Visibility=Visibility.Collapsed;
        var button=ActionButton(name,()=>{
            if(area.Children.Count==0)fill();
            area.Visibility=area.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
        });
        area.IsVisibleChanged+=(s,e)=>button.Content=area.Visibility==Visibility.Visible?close:name;
        button.Margin=new Thickness(0,5,8,4);button.Padding=new Thickness(9,5,9,5);
        button.FontSize=13;button.MinWidth=48;button.Foreground=Ink("#BDE3F6");button.Background=Ink("#263D59");
        return button;
    }
    void ReviewFiles(Panel body,ServerEntry item,PlanChoice choice,string changes){
        var p=choice.Pack;
        var rows=p.Items.Where(x=>x.Selected).ToArray();
        var lines=changes.Split('\n');
        int split=lines[0].IndexOf('|');
        string size=split<0?lines[0]:lines[0].Substring(split+1).Trim();
        Add(body,Copy(size,16,"#FFF0CC",true));
        string domains=String.Join("   ·   ",rows.Select(x=>OriginLabel(x.Url)).Distinct(StringComparer.OrdinalIgnoreCase));
        string origin=item==prefs.bundled?"本群清单":OriginLabel(item.source);
        var summary=Copy("清单来源   "+origin+(domains==""?"":"       模组来源   "+domains),14,"#BCD9F1");
        summary.Margin=new Thickness(0,5,0,1);Add(body,summary);
        var difference=Copy(BriefDiff(choice,item),14,"#9FE6D9");difference.Margin=new Thickness(0,4,0,2);Add(body,difference);
        foreach(var line in lines.Skip(1)){
            if(line.StartsWith("待补齐或修复 ",StringComparison.Ordinal)){
                string missing=line;
                foreach(var x in rows.OrderByDescending(x=>x.File.Length))missing=missing.Replace(x.File,x.Name??x.Project);
                Add(body,Copy(missing,13,"#FFD18D"));
                continue;
            }
            bool routine=line=="本体和运行环境另行校验。存档、配置和个人目录保留。";
            Add(body,Copy(line,routine?13:14,routine?"#A9C5DD":"#FFD18D",!routine));
        }
        if(!String.IsNullOrEmpty(choice.Warning))Add(body,Copy(choice.Warning,14,"#FFD18D"));
        var details=new StackPanel();
        var toggle=Reveal("文件与来源明细","收起文件与来源明细",details,()=>{
            Add(details,Copy("清单   "+p.Name+"\n"+(item==prefs.bundled?"本群签名渠道或内置基线":item.source)+"\n服务器   "+(item.address==""?"未填地址，可先准备":item.address),14,"#C5D9F5"));
            Add(details,Copy("所选内容 SHA-256   "+p.Digest,12,"#A1BDDE"));
            if(!String.IsNullOrEmpty(item.digest))Add(details,Copy("上次   Minecraft "+item.installed+"   ·   "+item.count+" 项   ·   "+item.digest,12,"#A1BDDE"));
            Add(details,Copy(choice.Differences(item)+"\n"+changes,13,"#C3D7F1"));
            foreach(var x in rows){
                Add(details,Copy("\n"+x.Name+"   ·   "+Side(x)+"   ·   "+x.Version+Depends(p,x),15,"#F7FAFF",true));
                Add(details,Copy(FileDetails(x),13,"#B5D0EB"));
            }
        });
        toggle.HorizontalAlignment=HorizontalAlignment.Left;Add(body,toggle);Add(body,details);
    }
    void ModRow(Panel parent,PlanChoice selection,PackItem item,Action<PackItem> toggle){
        var row=new DockPanel();
        var border=new Border{BorderThickness=new Thickness(0,0,0,1),BorderBrush=Ink("#30415D"),
            Padding=new Thickness(0,11,0,11),Child=row};Add(parent,border);
        bool locked=item.Required||item.Side=="dependency"||selection.ByDependency(item);
        string text=locked?(item.Required||item.Side=="dependency"?Side(item):"依赖锁定"):item.Selected?"已选择":"＋ 选用";
        var action=ActionButton(text,()=>toggle(item));
        action.IsEnabled=!locked;action.Padding=new Thickness(12,7,12,7);action.MinWidth=102;action.Tag=item.Project;
        action.FontSize=14;action.Foreground=Ink(locked?"#FFFFFF":item.Selected?"#AEEAD8":"#FFDC98");
        action.Background=Ink(locked?"#364D6B":item.Selected?"#174445":"#30384A");
        Right(row,action);
        var expanded=new StackPanel{Margin=new Thickness(88,3,12,4)};
        var details=Reveal("详情","收起",expanded,()=>Add(expanded,Copy(FileDetails(item),13,"#B5D0EB")));
        Right(row,details);
        var column=new StackPanel{Margin=new Thickness(0,0,8,0)};
        var top=new DockPanel();
        var chip=Trimmed(Category(item.Category),13,"#9DCBDF");
        chip.Width=88;chip.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(chip,Dock.Left);Add(top,chip);
        Add(top,Trimmed(item.Name??item.Project,17,"#F5F8FF",true));Add(column,top);
        var credit=Copy(Publisher(item)+"   ·   "+item.Version+"   ·   "+FileSize(item.Size),13,"#AED3F0");
        credit.Margin=new Thickness(88,2,0,0);Add(column,credit);
        string related=(item.Personal?item.Environment:item.Required?"":Side(item))+Depends(selection.Pack,item);
        if(!String.IsNullOrWhiteSpace(related)){
            var note=Copy(related.TrimStart(' ','·'),13,"#B8D7D7");note.Margin=new Thickness(88,1,0,0);Add(column,note);
        }
        Add(column,expanded);
        Add(row,column);
    }
    Task<bool> ChoosePlan(ServerEntry item,PlanChoice choice,string directory,CancellationToken ct,string update=null){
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
            if(update!=null)Add(head,Copy(update,13,"#C0E6DD"));
            var tip=Copy(choice.Warning??"",13,"#FFD295");
            var actions=new DockPanel();
            if(!confirm){
                bool canChoose=p.Items.Any(x=>!x.Required);
                if(canChoose){
                    var buttons=new DockPanel{Margin=new Thickness(0,4,0,5)};
                    var restore=ActionButton("恢复建议",()=>{if(!readingChanges){try{choice.Recommend();render(null,false);}catch(InvalidDataException ex){tip.Text=ex.Message;}}});
                    restore.Style=(Style)view.Resources["Ghost"];Right(buttons,restore);
                    var strip=new StackPanel{Orientation=Orientation.Horizontal};
                    string[] filters={"全部","服主必需","可选"};
                    for(int i=0;i<filters.Length;i++){
                        int index=i;
                        var b=ActionButton(filters[i],()=>{if(!readingChanges){filter=index;render(null,true);}});
                        b.Padding=new Thickness(14,7,14,7);b.MinWidth=70;b.FontSize=14;b.Margin=new Thickness(0,0,8,0);
                        b.Background=Ink(index==filter?"#3B5073":"#1E304C");
                        b.Foreground=Ink(index==filter?"#FFE0A4":"#C5D4ED");Add(strip,b);
                    }
                    Add(buttons,strip);Add(head,buttons);
                }
                Add(body,Copy(p.Loader==""?"本服使用原版。":"选择本服需要的内容。依赖自动补齐，个人文件保留。",13,"#A4BCDE"));
                if(item==prefs.standalone)Add(body,Copy("旧优化示例使用随附的三件优化种子。仅供参考。个人实例请从「下载」新建，本群组合请选 r2-all。",13,"#A2E8DE"));
                if(p.Schema==4)Add(body,Copy("服主清单可指定 GitHub 发行、社区移植或测试版，请逐项核实来源。",13,"#FFD295"));
                if(!String.IsNullOrEmpty(p.Notice))Add(body,Copy(p.Notice,13,"#9FE6D9"));
                foreach(var x in p.Items.Where(x=>filter==0||filter==1&&x.Required&&!x.Personal||filter==2&&!x.Required).OrderBy(x=>x.Required?1:0)){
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
                        string diff=await Task.Run(()=>{
                            if(p.Items.Any(x=>x.Selected&&x.Personal))Modrinth.Verify(p,ct);
                            choice.Repairs=Engine.InspectRepairs(directory,item.id,p);
                            return Engine.PreviewServer(directory,item.id,p);
                        },ct);
                        if(!done.Task.IsCompleted)render(diff??"已核对本机文件。",true);
                    }catch(OperationCanceledException){}
                    catch(Exception e){tip.Text=e is InvalidDataException?e.Message:"无法核对本机文件，未同步。请检查游戏目录。";}
                    finally{readingChanges=false;}
                },true);
                Right(actions,next);
            }else{
                ReviewFiles(body,item,choice,changes);
                if(item==prefs.bundled){
                    Add(body,Copy("Java 25 和游戏资源会一并核对，只下载缺件。",13,"#ABCAE2"));
                    var defer=new CheckBox{IsChecked=choice.DeferMusic,Content=Copy("稍后再下载缺少的音乐和唱片（可先接力，不视为完整）",14,"#FFDFAB"),Margin=new Thickness(0,7,0,8)};
                    defer.Checked+=(s,e)=>choice.DeferMusic=true;defer.Unchecked+=(s,e)=>choice.DeferMusic=false;Add(body,defer);
                }
                if(!String.IsNullOrEmpty(p.Notice))Add(body,Copy(p.Notice,14,"#FED696"));
                tip.Text="第三方模组会在本机运行代码。请确认服主、来源和变更可信。不会在服务端安装。";
                bool previous=item==prefs.bundled&&!choice.Changed(item)&&BuiltIn.Existing(item.syncReceipt,item,p);
                bool third=(p.Github||p.OwnerOrigin!=null)&&!previous,repair=choice.Repairs!=null&&choice.Repairs.Required;
                if(third||repair)Add(body,Copy("模组含可执行代码，请确认服主和来源可信。只更新本机文件。",13,"#FFD295"));
                var consent=new CheckBox{IsChecked=false,Margin=new Thickness(0,0,0,5)};
                var backup=new CheckBox{IsChecked=false,Margin=new Thickness(0,0,0,5)};
                if(third){
                    int direct=p.Items.Count(x=>x.Selected&&(x.Origin=="owner"||x.Project.StartsWith("owner-",StringComparison.Ordinal)));
                    consent.Content=Copy("已核对并信任"+(p.Github?" GitHub 发行源":"")+(p.OwnerOrigin!=null?" 和 "+p.OwnerOrigin+" 的直供文件 "+direct+" 项":"")+"。这些文件可执行代码。",14,"#FFF0CC");
                    Add(foot,consent);
                    tip.Text=item==prefs.bundled?"再次同步相同选择会复用此次信任，来源或内容变化时须重新核对。":"非 Modrinth 来源请核对发布者与每一条下载链接。";
                }
                if(repair){
                    Add(body,Copy("需备份的同名文件\n"+String.Join("\n",choice.Repairs.Modified.Keys),14,"#FFE0A3"));
                    backup.Content=Copy("同意先保留上述 "+choice.Repairs.Modified.Count+" 个受管文件的原件，再换回校验过的发行文件",14,"#FFE0A3");
                    Add(foot,backup);tip.Text="检测到本机改动。原件保留在本服 local-changes，可从设置打开备份。取消不会修复。";
                }
                choice.AddAddress=false;
                if(!String.IsNullOrEmpty(item.address)){
                    var join=new CheckBox{IsChecked=false,Margin=new Thickness(0,0,0,4),
                        Content=Copy("加入本实例「多人游戏」列表   ·   "+item.address,14,"#B4ECD7")};
                    join.Checked+=(s,e)=>choice.AddAddress=true;join.Unchecked+=(s,e)=>choice.AddAddress=false;
                    Add(foot,join);
                }
                var closedGame=new CheckBox{IsChecked=false,Margin=new Thickness(0,0,0,4),
                    Content=Copy("游戏已关闭，同步期间不启动本实例",14,"#E3EBFD")};
                Add(foot,closedGame);
                Func<bool> allowed=()=>closedGame.IsChecked==true&&(!third||consent.IsChecked==true)&&(!repair||backup.IsChecked==true);
                var install=ActionButton(repair?"备份并修复":item==prefs.bundled?"一键同步":"确认并同步",()=>{if(allowed())finish(true);},true);
                RoutedEventHandler updateButton=(sender,e)=>install.IsEnabled=allowed();
                closedGame.Checked+=updateButton;closedGame.Unchecked+=updateButton;
                consent.Checked+=updateButton;consent.Unchecked+=updateButton;
                backup.Checked+=updateButton;backup.Unchecked+=updateButton;
                install.IsEnabled=allowed();Right(actions,install);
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
