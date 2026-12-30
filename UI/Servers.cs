using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace Starpost {
sealed class ServerEntry {
    public string id {get;set;}
    public string name {get;set;}
    public string address {get;set;}
    public string version {get;set;}
    public string source {get;set;}
    public string installed {get;set;}
    public string loader {get;set;}
    public string digest {get;set;}
    public int count {get;set;}
    public string summary {get;set;}
    public string releaseKey {get;set;}
    public string[] selectedMods {get;set;}
    public string[] knownMods {get;set;}
    public Dictionary<string,string> installedMods {get;set;}
    [ScriptIgnore] public string status {get;set;}
    [ScriptIgnore] public string Mode {
        get{return source!=""?"服主清单":version==""?"最新正式版":"原版 "+version;}
    }
    public ServerEntry Copy(){return (ServerEntry)MemberwiseClone();}
}
sealed partial class MainWindow {
    const int ServerLimit=32;
    readonly CancellationTokenSource pingStop=new CancellationTokenSource();
    bool refreshing;
    ServerEntry SelectedServer {get{return prefs.servers.FirstOrDefault(x=>x.id==prefs.selected);}}
    string ChannelName {get{return prefs.channel=="official"?"仅官方":prefs.channel=="bmclapi"?"国内镜像优先":"自动";}}
    static bool ValidSource(string value){
        if(String.IsNullOrEmpty(value))return true;
        if(value.Length>1024||Regex.IsMatch(value,@"[\x00-\x1f\u202a-\u202e\u2066-\u2069]")||
           !Regex.IsMatch(value,@"\.(json|mrpack)\z",RegexOptions.IgnoreCase))return false;
        if(Regex.IsMatch(value,@"\A[A-Za-z]:\\"))return true;
        Uri url;
        return Uri.TryCreate(value,UriKind.Absolute,out url)&&url.Scheme=="https"&&url.HostNameType==UriHostNameType.Dns&&
            url.Port==443&&url.Query==""&&url.Fragment==""&&url.UserInfo==""&&url.Host.Contains(".")&&!url.IsLoopback;
    }
    static bool ValidServer(ServerEntry x){
        return x!=null&&Regex.IsMatch(x.id??"",@"\A[a-f0-9]{32}\z")&&!String.IsNullOrWhiteSpace(x.name)&&x.name.Length<=36&&
            !Regex.IsMatch(x.name,@"[\x00-\x1F\u202A-\u202E\u2066-\u2069]")&&!String.IsNullOrEmpty(x.address)&&AddressOk(x.address)&&
            x.version!=null&&(x.version==""||VersionOk(x.version))&&x.source!=null&&ValidSource(x.source)&&
            (x.version==""||x.source=="");
    }
    void NormalizeServers(){
        var seen=new HashSet<string>();
        prefs.servers=(prefs.servers??new List<ServerEntry>()).Where(x=>ValidServer(x)&&seen.Add(x.id)).Take(ServerLimit).ToList();
        if(SelectedServer==null)prefs.selected=null;
        if(prefs.channel!="official"&&prefs.channel!="bmclapi")prefs.channel="auto";
    }
    void ChannelDialog(){
        DialogStart("下载渠道","自动会先试官方，获取失败后尝试国内镜像。镜像优先会先试 BMCLAPI / bangbang93，失败再试官方。仅官方会禁用镜像。游戏清单、模组和账号按各自原始来源请求。");
        Action<string> choose=value=>{
            string old=prefs.channel;prefs.channel=value;
            try{SavePreferences();}catch{prefs.channel=old;Notice("未保存","请检查本地目录权限。");return;}
            Dismiss();RefreshUI();
        };
        DialogActions(ActionButton("取消",Dismiss),ActionButton("自动",()=>choose("auto"),prefs.channel=="auto"),
            ActionButton("仅官方",()=>choose("official"),prefs.channel=="official"),
            ActionButton("国内镜像优先",()=>choose("bmclapi"),prefs.channel=="bmclapi"));
    }
    void ListServers(){
        Heading("我的服务器","选服后在首页查看整合包。点「刷新状态」时，无端口域名优先查 SRV 记录。每个地址只查一个目标。");
        var actions=new DockPanel{Margin=new Thickness(0,0,0,20)};
        var add=ActionButton("＋ 添加服务器",()=>EditServer(null),true);
        DockPanel.SetDock(add,Dock.Right);Add(actions,add);
        var check=ActionButton(refreshing?"查询中…":"刷新状态",RefreshStatus);
        check.IsEnabled=prefs.servers.Count>0&&!refreshing;
        check.Margin=new Thickness(0,0,10,0);DockPanel.SetDock(check,Dock.Right);Add(actions,check);
        var back=ActionButton(SelectedServer==null?"默认游戏":"切回默认游戏",()=>SelectServer(null));
        back.HorizontalAlignment=HorizontalAlignment.Left;
        Add(actions,back);Add(Body,actions);
        if(prefs.servers.Count==0){
            Row("添加第一个服务器","填入服主给你的地址。原版可以直接选游戏版本。使用模组时，再选择服主发布的清单。");
            return;
        }
        foreach(var item in prefs.servers){
            bool active=item==SelectedServer;
            var panel=new StackPanel{Orientation=Orientation.Horizontal};
            var edit=ActionButton("编辑",()=>EditServer(item));edit.MinWidth=70;edit.Margin=new Thickness(0,0,9,0);Add(panel,edit);
            Add(panel,ActionButton(active?"已选用":"选用",()=>SelectServer(item.id),active));
            var border=new Border{BorderThickness=new Thickness(0,1,0,0),BorderBrush=Ink("#354462"),Padding=new Thickness(0,16,0,16)};
            var row=new DockPanel();border.Child=row;DockPanel.SetDock(panel,Dock.Right);Add(row,panel);
            var text=new StackPanel{Margin=new Thickness(0,0,16,0)};
            Add(text,Copy(item.name,18,active?"#FFDA95":"#F6F8FF",true));
            Add(text,Copy(item.address+"   ·   "+item.Mode+(item.installed==null?"":"   ·   上次同步 "+item.installed),14,"#B7CCE8"));
            string s=item.status??"未查询";
            Add(text,Copy(s,14,s.StartsWith("在线")?"#99E5C5":"#9DAFCC"));
            Add(row,text);Add(Body,border);
        }
    }
    async void RefreshStatus(){
        if(refreshing||preview||prefs.servers.Count==0)return;
        refreshing=true;var items=prefs.servers.ToArray();
        foreach(var row in items)row.status="查询中…";
        ListServers();
        try{
            using(var lanes=new SemaphoreSlim(4)){
                await Task.WhenAll(items.Select(async row=>{
                    await lanes.WaitAsync(pingStop.Token);
                    try{
                        if(!prefs.servers.Contains(row))return;
                        string status=await Task.Run(()=>ServerPing.Query(row.address,pingStop.Token),pingStop.Token);
                        row.status=status+"    "+DateTime.Now.ToString("HH:mm:ss");
                        if(tab==3&&!OverlayVisible)ListServers();
                    }finally{lanes.Release();}
                }));
            }
        }catch(OperationCanceledException){}
        finally{
            refreshing=false;
            if(!pingStop.IsCancellationRequested&&tab==3)ListServers();
        }
    }
    void SaveList(List<ServerEntry> next,string selected,bool home){
        var previous=prefs.servers;string old=prefs.selected;
        prefs.servers=next;prefs.selected=selected;
        try{SavePreferences();}
        catch{prefs.servers=previous;prefs.selected=old;Notice("无法保存","请检查本地用户文件夹的写入权限。");return;}
        Dismiss();report="";ready=false;
        Navigate(home?0:3);ReadStateLater();
    }
    void SelectServer(string id){SaveList(prefs.servers,id,true);}
    TextBox Field(string caption,string value,int limit){
        Add(Dialog,Copy(caption,14,"#D3E2F8"));
        var box=new TextBox{Text=value??"",MaxLength=limit,FontSize=15,Padding=new Thickness(9,5,9,5),Margin=new Thickness(0,3,0,4),
            Background=Ink("#0B1529"),Foreground=Ink("#FFFFFF"),CaretBrush=Ink("#FFFFFF"),BorderBrush=Ink("#556583")};
        Add(Dialog,box);return box;
    }
    void RemoveServer(ServerEntry item){
        DialogStart("移除「"+item.name+"」？","只移除列表项，游戏文件和存档会保留。已有手札仍可在「社区」的「换一本」里查看。");
        DialogActions(ActionButton("返回",()=>EditServer(item)),ActionButton("移除",()=>{
            var next=prefs.servers.ToList();next.Remove(item);
            SaveList(next,prefs.selected==item.id?null:prefs.selected,false);
        },true));
    }
    void EditServer(ServerEntry old){
        if(old==null&&prefs.servers.Count>=ServerLimit){Notice("服务器列表已满","目前最多保留 32 个服务器。");return;}
        DialogStart(old==null?"添加服务器":"编辑服务器","无端口的域名将原样交给 Java 版解析。选用后可在首页查看整合包，再决定是否同步。");
        var name=Field("服务器名称",old==null?"":old.name,36);
        var address=Field("地址   ·   例如 play.example.org:25565",old==null?"":old.address,260);
        var version=Field("原版游戏版本   ·   留空跟随最新正式版",old==null?"":old.version,15);
        var source=Field("服主清单（可选）  ·  HTTPS 直链或本机 .json / .mrpack",old==null?"":old.source,1024);
        Action sync=()=>version.IsEnabled=String.IsNullOrWhiteSpace(source.Text);
        source.TextChanged+=(s,e)=>sync();sync();
        var files=new DockPanel();
        var browse=ActionButton("选择文件",()=>{
            var pick=new Microsoft.Win32.OpenFileDialog{Filter="服主清单|*.json;*.mrpack",CheckFileExists=true,DereferenceLinks=false,Multiselect=false};
            if(pick.ShowDialog(this)==true)source.Text=pick.FileName;
        });
        DockPanel.SetDock(browse,Dock.Right);Add(files,browse);
        var sample=System.IO.Path.Combine(Base,@"client\client-v2.json");
        if(File.Exists(sample)){
            var example=ActionButton("随包示例",()=>{source.Text=sample;});
            example.Margin=new Thickness(0,0,8,0);DockPanel.SetDock(example,Dock.Right);Add(files,example);
        }
        var hint=Copy("选用不会自动安装。示例仅供查看，实际以服主发布为准。",13,"#C1D0E9");
        hint.VerticalAlignment=VerticalAlignment.Center;Add(files,hint);Add(Dialog,files);
        var buttons=new List<Button>();
        if(old!=null)buttons.Add(ActionButton("移除",()=>RemoveServer(old)));
        buttons.Add(ActionButton("取消",Dismiss));
        buttons.Add(ActionButton(old==null?"保存并选用":"保存",()=>{
            string src=source.Text.Trim(),host=address.Text.Trim(),ver=src==""?version.Text.Trim():"";
            var item=new ServerEntry{id=old==null?Guid.NewGuid().ToString("N"):old.id,name=name.Text.Trim(),address=host,source=src,version=ver};
            if(!ValidServer(item)){
                hint.Foreground=Ink("#FFCA91");
                hint.Text=item.name==""?"请填写服务器名称。":host==""||!AddressOk(host)?"请核对域名、IP 地址和端口。":
                    !ValidSource(src)?"请选择本机清单或不带参数的 HTTPS 清单链接。":"请检查名称及正式版本号，如 26.4.1。";return;
            }
            var next=prefs.servers.ToList();
            if(old==null)next.Add(item);
            else{
                if(old.address==host&&old.source==src&&old.version==ver){item=old.Copy();item.name=name.Text.Trim();if(refreshing)item.status=null;}
                next[next.IndexOf(old)]=item;
            }
            SaveList(next,old==null?item.id:prefs.selected,old==null);
        },true));
        DialogActions(buttons.ToArray());name.Focus();
    }
}
}
