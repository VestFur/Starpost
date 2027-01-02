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
    // Batch actions cover only optional entries under the caller filter; required and dependency-locked entries stay fixed.
    public void Bulk(IEnumerable<PackItem> entries,int action){
        if(action<0||action>2)throw new ArgumentOutOfRangeException("action");
        var ids=new HashSet<string>(selected);
        foreach(var x in entries){
            if(x.Required||x.Side=="dependency"||ByDependency(x)||!Pack.Items.Contains(x))continue;
            if(action==0)ids.Add(x.Project);
            else if(action==1)ids.Remove(x.Project);
            else if(!ids.Remove(x.Project))ids.Add(x.Project);
        }
        Apply(ids);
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
        return Trimmed(s,size,Ink(color),bold);
    }
    static TextBlock Trimmed(string s,double size,Brush color,bool bold=false){
        var t=Copy(s,size,color,bold);t.TextTrimming=TextTrimming.CharacterEllipsis;t.TextWrapping=TextWrapping.NoWrap;
        t.ToolTip=s;return t;
    }
    static string Publisher(PackItem x){
        if(x.Origin=="github"||x.Origin=="owner"||x.Project.StartsWith("owner-",StringComparison.Ordinal))return x.Credit;
        return "Modrinth  /  "+(x.Personal?x.ProjectKey:x.Project);
    }
    static string FileSize(long size){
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
        var button=HomeButton(name,()=>{
            if(area.Children.Count==0)fill();
            area.Visibility=area.Visibility==Visibility.Visible?Visibility.Collapsed:Visibility.Visible;
            if(area.Visibility==Visibility.Visible)I18n.Apply(area);
        });
        button.FontSize=13;button.Padding=new Thickness(10,5,10,5);button.MinWidth=48;
        area.IsVisibleChanged+=(s,e)=>button.Content=I18n.T(area.Visibility==Visibility.Visible?close:name);
        return button;
    }
    void ReviewFiles(Panel body,ServerEntry item,PlanChoice choice,string changes,string directory,Engine.ServerPreview info){
        var p=choice.Pack;
        var rows=p.Items.Where(x=>x.Selected).ToArray();
        var lines=changes.Split(new[]{'\n'},StringSplitOptions.None);
        string first=lines.Length==0?"":lines[0];
        var selectedIds=new HashSet<string>(rows.Select(x=>x.Project));
        var absent=item.installedMods==null?new string[0]:item.installedMods.Keys.Where(k=>!selectedIds.Contains(k)).ToArray();
        int removals=absent.Length;
        var match=Regex.Match(first,"模组 (\\d+) 项，已核 (\\d+)，复用 (\\d+)，需下载 (\\d+)（([0-9.]+) MiB）");
        if(match.Success){
            int downloads=info!=null?info.Download:int.Parse(match.Groups[4].Value);
            int reuses=info!=null?info.Reuse:int.Parse(match.Groups[3].Value);
            if(info!=null&&info.Prior>removals)removals=info.Prior;
            long downloadBytes=info!=null?info.DownloadBytes:(long)Math.Round(double.Parse(match.Groups[5].Value,System.Globalization.CultureInfo.InvariantCulture)*1048576d);
            long reuseBytes=info!=null?info.ReuseBytes:0;
            long removalBytes=0;bool removalKnown=removals==0;
            if(removals>0){
                if(info!=null&&info.Prior>0){removalBytes=info.PriorBytes;removalKnown=true;}
                else{
                    removalKnown=true;
                    foreach(var old in absent){
                        var priorItem=p.Items.FirstOrDefault(y=>y.Project==old&&item.installedMods[old]==y.File+" ("+y.Version+")");
                        if(priorItem==null)removalKnown=false;else removalBytes+=priorItem.Size;
                    }
                }
            }
            long selectedBytes=rows.Sum(x=>(long)x.Size);
            Add(body,HomeText(I18n.T("变更概览"),18,Palette.Text(),true));
            var metrics=new WrapPanel();
            var dl=new StackPanel();Add(dl,HomeText(downloads+" "+I18n.T("项"),22,Palette.AccentText(),true));Add(dl,HomeText(I18n.T("需下载")+"   "+FileSize(downloadBytes),12,Palette.Muted()));Add(metrics,HomeCard(dl,new Thickness(16,10,16,10)));
            var reuse=new StackPanel();Add(reuse,HomeText(reuses+" "+I18n.T("项"),22,Palette.Good(),true));Add(reuse,HomeText(I18n.T("复用本机文件"),12,Palette.Muted()));Add(reuse,HomeText(FileSize(reuseBytes),12,Palette.Muted()));Add(metrics,HomeCard(reuse,new Thickness(16,10,16,10)));
            var gone=new StackPanel();Add(gone,HomeText(removals+" "+I18n.T("项"),22,removals>0?Palette.Warn():Palette.Muted(),true));Add(gone,HomeText(I18n.T("不再加载"),12,Palette.Muted()));Add(gone,HomeText(removalKnown?FileSize(removalBytes):I18n.T("大小未知"),12,Palette.Muted()));Add(metrics,HomeCard(gone,new Thickness(16,10,16,10)));
            var picked=new StackPanel();Add(picked,HomeText(rows.Length+" "+I18n.T("项"),22,Palette.Text(),true));Add(picked,HomeText(I18n.T("同步选中文件"),12,Palette.Muted()));Add(picked,HomeText(FileSize(selectedBytes),12,Palette.Muted()));Add(metrics,HomeCard(picked,new Thickness(16,10,16,10)));
            metrics.Margin=new Thickness(0,6,0,8);Add(body,metrics);
        } else {
            Add(body,HomeText(I18n.T("变更概览"),18,Palette.Text(),true));
            Add(body,HomeText(first,14,Palette.Text()));
        }
        Add(body,HomeText(I18n.T("同步目标"),16,Palette.Text(),true));
        var targetPanel=new StackPanel();
        Add(targetPanel,HomeText(I18n.T("同步到")+"  "+item.name,14,Palette.Text(),true));
        Add(targetPanel,HomeText(directory,12,Palette.Muted()));
        Add(targetPanel,HomeText(I18n.T("仅修改此版本的本机文件；不会上传文件或修改服务端。存档、配置与个人目录保留。"),13,Palette.Muted()));
        Add(body,HomeCard(targetPanel,new Thickness(16,12,16,12)));
        string domains=String.Join("   ·   ",rows.Select(x=>OriginLabel(x.Url)).Distinct(StringComparer.OrdinalIgnoreCase));
        string origin=item==prefs.bundled?"本群清单":OriginLabel(item.source);
        var sourcePanel=new StackPanel();
        Add(sourcePanel,HomeText(I18n.T("清单来源")+"  "+origin,14,Palette.Text(),true));
        if(item!=prefs.bundled)Add(sourcePanel,HomeText(item.source,12,Palette.Muted()));
        if(domains!="")Add(sourcePanel,HomeText(I18n.T("文件来源")+"  "+domains,12,Palette.Muted()));
        Add(body,HomeCard(sourcePanel,new Thickness(16,10,16,10)));
        var warnings=new List<string>();
        foreach(var line in lines.Skip(1)){
            if(line.StartsWith("待补齐或修复 ",StringComparison.Ordinal)){
                string missing=line; foreach(var x in rows.OrderByDescending(x=>x.File.Length))missing=missing.Replace(x.File,x.Name??x.Project);
                warnings.Add(missing); continue;
            }
            bool routine=line=="本体和运行环境另行校验。存档、配置和个人目录保留。";
            if(line.StartsWith("前一组 ",StringComparison.Ordinal)||line.StartsWith("同名文件")||routine)continue;
            warnings.Add(line);
        }
        if(removals>0)Add(body,HomeText(I18n.T("旧文件保留在原目录，不会随本组加载。")+" "+removals+" "+I18n.T("项不再加载。"),13,Palette.Warn()));
        if(!String.IsNullOrEmpty(choice.Warning))warnings.Insert(0,choice.Warning);
        if(warnings.Count>0){
            Add(body,HomeText(I18n.T("需留意"),16,Palette.Text(),true));
            var warnPanel=new StackPanel();
            foreach(var line in warnings)Add(warnPanel,HomeText(line,13,Palette.Warn()));
            Add(body,HomeCard(warnPanel,new Thickness(16,10,16,10)));
        }
        var summary=new StackPanel();
        Add(summary,HomeText(I18n.T("变更明细"),14,Palette.Text(),true));
        var difference=HomeText(BriefDiff(choice,item),13,Palette.Muted());difference.Margin=new Thickness(0,4,0,0);Add(summary,difference);
        Add(body,HomeCard(summary,new Thickness(16,10,16,10)));
        var details=new StackPanel();
        var toggle=Reveal("文件与来源明细","收起文件与来源明细",details,()=>{
            Add(details,HomeText(I18n.T("清单")+"  "+p.Name+"\n"+(item==prefs.bundled?"本群签名渠道或内置基线":item.source)+"\n"+I18n.T("服务器")+"  "+(item.address==""?"未填地址，可先准备":item.address),14,Palette.Text()));
            Add(details,HomeText(I18n.T("所选内容 SHA-256")+"  "+p.Digest,12,Palette.Muted()));
            if(!String.IsNullOrEmpty(item.digest))Add(details,HomeText(I18n.T("上次")+"   Minecraft "+item.installed+"   ·   "+item.count+" "+I18n.T("项")+"   ·   "+item.digest,12,Palette.Muted()));
            Add(details,HomeText(choice.Differences(item)+"\n"+changes,13,Palette.Text()));
            foreach(var x in rows){
                Add(details,HomeText((x.Name??x.Project)+"   ·   "+I18n.T(Side(x))+"   ·   "+x.Version+Depends(p,x),15,Palette.Text(),true));
                Add(details,HomeText(FileDetails(x),13,Palette.Muted()));
            }
        });
        toggle.HorizontalAlignment=HorizontalAlignment.Left;toggle.Margin=new Thickness(0,8,0,4);Add(body,toggle);Add(body,details);
    }
    void ModRow(Panel parent,PlanChoice selection,PackItem item,Action<PackItem> toggle){
        var row=new DockPanel();
        var border=new Border{BorderThickness=new Thickness(0,0,0,1),BorderBrush=Palette.Border(),Padding=new Thickness(0,11,0,11),Child=row};Add(parent,border);
        bool locked=item.Required||item.Side=="dependency"||selection.ByDependency(item);
        string text=locked?(item.Required||item.Side=="dependency"?Side(item):"依赖锁定"):item.Selected?"已选择":"＋ 选用";
        var action=HomeButton(text,()=>toggle(item),!locked&&item.Selected);
        action.IsEnabled=!locked;action.Padding=new Thickness(12,7,12,7);action.MinWidth=102;action.Tag=item.Project;action.FontSize=14;
        Right(row,action);
        var expanded=new StackPanel{Margin=new Thickness(88,5,8,4)};
        var details=Reveal("详情","收起",expanded,()=>Add(expanded,HomeText(FileDetails(item),13,Palette.Muted())));
        Right(row,details);
        var column=new StackPanel{Margin=new Thickness(0,0,8,0)};
        var top=new DockPanel();
        var chip=HomeText(I18n.T(Category(item.Category)),12,Palette.AccentDeep(),true,false);chip.Width=88;chip.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(chip,Dock.Left);Add(top,chip);
        var name=HomeText(item.Name??item.Project,16,Palette.Text(),true);I18n.Raw(name);Add(top,name);Add(column,top);
        var credit=HomeText(Publisher(item)+"   ·   "+item.Version+"   ·   "+FileSize(item.Size),12,Palette.Muted());credit.Margin=new Thickness(88,2,0,0);Add(column,credit);
        string related=(item.Personal?item.Environment:item.Required?"":Side(item))+Depends(selection.Pack,item);
        if(!String.IsNullOrWhiteSpace(related)){var note=HomeText(related.TrimStart(' ','·'),12,Palette.Muted());note.Margin=new Thickness(88,1,0,0);Add(column,note);}
        Add(column,expanded);Add(row,column);
    }

    static string PlanSearchText(ServerPack p,PackItem x){
        Func<string[],string> related=ids=>String.Join(" ",(ids??new string[0]).SelectMany(id=>new[]{id,p.Items.Where(y=>y.Project==id).Select(y=>y.Name).FirstOrDefault()??""}));
        string category=Category(x.Category);
        return (x.Name??"")+" "+x.Project+" "+(x.File??"")+" "+x.Version+" "+(x.Credit??"")+" "+category+" "+I18n.T(category)+" "+Side(x)+" "+I18n.T(Side(x))+" "+(x.Personal?x.Environment??"":"")+" "+related(x.Requires)+" "+related(x.Conflicts);
    }
    static PackItem[] VisiblePlanItems(ServerPack p,int filter,string query){
        string q=(query??"").Trim();
        return p.Items.Where(x=>(filter==0||filter==1&&x.Required&&!x.Personal||filter==2&&!x.Required&&x.Side!="dependency")&&(q.Length==0||PlanSearchText(p,x).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)).OrderBy(x=>x.Required?1:0).ToArray();
    }
    async Task<bool> ChoosePlan(ServerEntry item,PlanChoice choice,string directory,CancellationToken ct,string update=null){
        ct.ThrowIfCancellationRequested();
        TaskWaiting("等待确认整合包选择");
        var done=new TaskCompletionSource<bool>();
        ShowUI("PlanOverlay",true);
        UI<Grid>("Header").IsEnabled=false;UI<Grid>("PlayView").IsEnabled=false;UI<Border>("ContentView").IsEnabled=false;
        var head=UI<StackPanel>("PlanHeader");var body=UI<StackPanel>("PlanBody");var foot=UI<StackPanel>("PlanFooter");
        var scroll=UI<ScrollViewer>("PlanScroll");
        var closed=ct.Register(()=>done.TrySetCanceled());
        Action<bool> finish=yes=>{closed.Dispose();Dismiss();done.TrySetResult(yes);};
        int filter=0;
        string query="";
        bool readingChanges=false;
        TextBox searchBox=null;
        Engine.ServerPreview reviewInfo=null;
        Action<string,bool> render=null;
        render=(changes,reset)=>{
            if(done.Task.IsCompleted||ct.IsCancellationRequested)return;
            head.Children.Clear();body.Children.Clear();foot.Children.Clear();
            var p=choice.Pack;bool confirm=changes!=null;
            var upper=new DockPanel();
            modalBack=()=>finish(false);
            if(confirm)modalBack=()=>render(null,true);
            var back=ActionButton("取消",()=>finish(false));
            back.Style=(Style)view.Resources["Ghost"];Right(upper,back);
            Add(upper,Trimmed(confirm?"核对变更   ·   "+item.name:p.Name??"服主整合包",24,Palette.Text(),true));
            Add(head,upper);
            var info=Trimmed((confirm?"":item.name+"   /   ")+Labels(p),14,Palette.Muted());
            info.Margin=new Thickness(0,3,0,8);Add(head,info);
            if(!confirm&&item!=null&&item!=prefs.bundled){string serverInfo=ServerInfoLine350(item);if(serverInfo!=""){var remote=HomeText(serverInfo,13,Palette.Info(),false,true);remote.Margin=new Thickness(0,0,0,8);Add(head,remote);}}
            if(update!=null)Add(head,Copy(update,13,Palette.Good()));
            var tip=Copy(choice.Warning??"",13,Palette.Warn());
            var actions=new DockPanel();
            if(!confirm){

                bool canChoose=p.Items.Any(x=>!x.Required);
                if(canChoose){
                    var tools=new StackPanel{Margin=new Thickness(0,3,0,7)};
                    var topLine=new WrapPanel();
                    searchBox=ProField(query,60);searchBox.Width=240;searchBox.Tag="plan-search";searchBox.Margin=new Thickness(0,0,8,8);
                    searchBox.TextChanged+=(s,e)=>{if(readingChanges||searchBox==null)return;query=searchBox.Text??"";int caret=searchBox.CaretIndex;render(null,false);Dispatcher.BeginInvoke(new Action(()=>{if(searchBox!=null){searchBox.Focus();searchBox.CaretIndex=Math.Min(caret,searchBox.Text.Length);}}));};
                    Add(topLine,searchBox);
                    string[] filters={"全部","服主必需","可选"};
                    for(int i=0;i<filters.Length;i++){
                        int index=i;
                        var b=HomeButton(filters[i],()=>{if(!readingChanges){filter=index;render(null,false);}},index==filter);
                        b.Margin=new Thickness(0,0,8,8);b.FontSize=13;b.Padding=new Thickness(13,7,13,7);Add(topLine,b);
                    }
                    var restore=HomeButton("恢复建议",()=>{if(!readingChanges){try{choice.Recommend();render(null,false);}catch(InvalidDataException ex){tip.Text=ex.Message;}}});
                    restore.Margin=new Thickness(0,0,8,8);restore.FontSize=13;restore.Padding=new Thickness(13,7,13,7);Add(topLine,restore);
                    Add(tools,topLine);
                    var batch=new WrapPanel();
                    var allBtn=HomeButton("全选可选",()=>{if(!readingChanges){try{choice.Bulk(VisiblePlanItems(p,filter,query),0);render(null,false);}catch(InvalidDataException ex){tip.Text=ex.Message;}}});
                    var noneBtn=HomeButton("取消可选",()=>{if(!readingChanges){try{choice.Bulk(VisiblePlanItems(p,filter,query),1);render(null,false);}catch(InvalidDataException ex){tip.Text=ex.Message;}}});
                    var invertBtn=HomeButton("反选可选",()=>{if(!readingChanges){try{choice.Bulk(VisiblePlanItems(p,filter,query),2);render(null,false);}catch(InvalidDataException ex){tip.Text=ex.Message;}}});
                    Add(batch,allBtn);batch.Children.Add(noneBtn);batch.Children.Add(invertBtn);Add(tools,batch);
                    int visibleCount=VisiblePlanItems(p,filter,query).Length;
                    int optionalTotal=p.Items.Count(x=>!x.Required&&x.Side!="dependency");
                    int optionalChosen=p.Items.Count(x=>!x.Required&&x.Side!="dependency"&&x.Selected);
                    Add(tools,HomeText(I18n.T("当前筛选")+" "+visibleCount+" "+I18n.T("项")+"；"+I18n.T("可选已选")+" "+optionalChosen+" / "+optionalTotal+"。"+I18n.T("批量操作仅作用于当前搜索与筛选结果中的可选项目；服主必需项和依赖锁定项保持不动。"),12,Palette.Muted()));
                    Add(head,tools);
                }
                Add(body,Copy(p.Loader==""?"本服使用原版。":"选择本服需要的内容。依赖自动补齐，个人文件保留。",13,Palette.Muted()));
                if(item==prefs.standalone)Add(body,Copy("旧优化示例使用随附的三件优化种子。仅供参考。个人版本请从「下载」新建，本群组合请选 r2-all。",13,Palette.Good()));
                if(p.Schema==4)Add(body,Copy("服主清单可指定 GitHub 发行、社区移植或测试版，请逐项核实来源。",13,Palette.Warn()));
                if(!String.IsNullOrEmpty(p.Notice))Add(body,Copy(p.Notice,13,Palette.Good()));
                var visibleItems=VisiblePlanItems(p,filter,query);
                foreach(var x in visibleItems){
                    ModRow(body,choice,x,y=>{
                        if(readingChanges)return;
                        try{choice.Toggle(y);render(null,false);}
                        catch(InvalidDataException error){tip.Text=error.Message;}
                    });
                }
                if(visibleItems.Length==0)Add(body,HomeText(p.Items.Length==0?I18n.T("清单没有可显示的项目。"):I18n.T("当前搜索或筛选下没有项目。调整关键词或筛选后可继续；已选内容不会因筛选丢失。"),14,Palette.Muted()));
                var next=ActionButton("核对变更",async ()=>{
                    if(readingChanges)return;
                    readingChanges=true;
                    try{
                        var preview=await Task.Run(()=>{
                            if(p.Items.Any(x=>x.Selected&&x.Personal))Modrinth.Verify(p,ct);
                            choice.Repairs=Engine.InspectRepairs(directory,item.id,p);
                            return Engine.InspectServerPreview(directory,item.id,p);
                        },ct);
                        if(!done.Task.IsCompleted){reviewInfo=preview;render(preview.Message??"已核对本机文件。",true);}
                    }catch(OperationCanceledException){}
                    catch(Exception e){tip.Text=e is InvalidDataException?e.Message:"无法核对本机文件，未同步。请检查游戏目录。";}
                    finally{readingChanges=false;}
                },true);
                Right(actions,next);
            }else{
                ReviewFiles(body,item,choice,changes,directory,reviewInfo);
                if(item==prefs.bundled){
                    Add(body,Copy("Java 25 和游戏资源会一并核对，只下载缺件。",13,Palette.Muted()));
                    var defer=new CheckBox{IsChecked=choice.DeferMusic,Content=Copy("稍后再下载缺少的音乐和唱片（可先接力，不视为完整）",14,Palette.Warn()),Margin=new Thickness(0,7,0,8)};
                    defer.Checked+=(s,e)=>choice.DeferMusic=true;defer.Unchecked+=(s,e)=>choice.DeferMusic=false;Add(body,defer);
                }
                if(!String.IsNullOrEmpty(p.Notice))Add(body,Copy(p.Notice,14,Palette.Warn()));
                tip.Text="第三方模组会在本机运行代码。请确认服主、来源和变更可信。不会在服务端安装。";
                bool previous=item==prefs.bundled&&!choice.Changed(item)&&BuiltIn.Existing(item.syncReceipt,item,p);
                bool third=(p.Github||p.OwnerOrigin!=null)&&!previous,repair=choice.Repairs!=null&&choice.Repairs.Required;
                if(third||repair)Add(body,Copy("模组含可执行代码，请确认服主和来源可信。只更新本机文件。",13,Palette.Warn()));
                var consent=new CheckBox{IsChecked=false,Margin=new Thickness(0,0,0,5)};
                var backup=new CheckBox{IsChecked=false,Margin=new Thickness(0,0,0,5)};
                if(third){
                    int direct=p.Items.Count(x=>x.Selected&&(x.Origin=="owner"||x.Project.StartsWith("owner-",StringComparison.Ordinal)));
                    consent.Content=Copy("已核对并信任"+(p.Github?" GitHub 发行源":"")+(p.OwnerOrigin!=null?" 和 "+p.OwnerOrigin+" 的直供文件 "+direct+" 项":"")+"。这些文件可执行代码。",14,Palette.Warn());
                    Add(foot,consent);
                    tip.Text=item==prefs.bundled?"再次同步相同选择会复用此次信任，来源或内容变化时须重新核对。":"非 Modrinth 来源请核对发布者与每一条下载链接。";
                }
                if(repair){
                    Add(body,Copy("需备份的同名文件\n"+String.Join("\n",choice.Repairs.Modified.Keys),14,Palette.Warn()));
                    backup.Content=Copy("同意先保留上述 "+choice.Repairs.Modified.Count+" 个受管文件的原件，再换回校验过的发行文件",14,Palette.Warn());
                    Add(foot,backup);tip.Text="检测到本机改动。原件保留在本服 local-changes，可从设置打开备份。取消不会修复。";
                }
                choice.AddAddress=false;
                if(!String.IsNullOrEmpty(item.address)){
                    var join=new CheckBox{IsChecked=false,Margin=new Thickness(0,0,0,4),
                        Content=Copy("加入本版本「多人游戏」列表   ·   "+item.address,14,Palette.Good())};
                    join.Checked+=(s,e)=>choice.AddAddress=true;join.Unchecked+=(s,e)=>choice.AddAddress=false;
                    Add(foot,join);
                }
                var closedGame=new CheckBox{IsChecked=false,Margin=new Thickness(0,0,0,4),
                    Content=Copy("游戏已关闭，同步期间不启动本版本",14,Palette.Text())};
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
            var count=Copy("已选 "+p.Count+" / "+p.Items.Length+" "+I18n.T("项")+"    ·    "+I18n.T("双端锁定")+" "+p.Items.Count(x=>x.Side=="both")+" "+I18n.T("项"),
                15,Palette.Text(),true);
            count.VerticalAlignment=VerticalAlignment.Center;Add(actions,count);Add(foot,actions);
            I18n.Apply(head);I18n.Apply(body);I18n.Apply(foot);
            if(reset)scroll.ScrollToTop();
            back.Focus();
        };
        render(null,true);
        try{return await done.Task;}
        finally{TaskResume();}
    }
}
}
