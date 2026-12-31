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
    public string iconPng {get;set;}
    public string lastSync {get;set;}
    public string announcement {get;set;}
    public string localRelease {get;set;}
    public string profileId {get;set;}
    [ScriptIgnore] public string feedNote {get;set;}
    public string offlineProof {get;set;}
    public string syncReceipt {get;set;}
    public PersonalChoice[] personal {get;set;}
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
    ServerEntry SelectedServer {get{return (prefs.servers??new List<ServerEntry>()).FirstOrDefault(x=>x.id==prefs.selected)??(prefs.standard?null:prefs.solo?prefs.standalone:prefs.bundled);}}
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
            !Regex.IsMatch(x.name,@"[\x00-\x1F\u202A-\u202E\u2066-\u2069]")&&x.address!=null&&(x.address!=""||!String.IsNullOrEmpty(x.source))&&AddressOk(x.address)&&
            x.version!=null&&(x.version==""||VersionOk(x.version))&&x.source!=null&&ValidSource(x.source)&&
            (x.version==""||x.source=="");
    }
    void NormalizeServers(){
        var seen=new HashSet<string>();
        prefs.servers=(prefs.servers??new List<ServerEntry>()).Where(x=>ValidServer(x)&&seen.Add(x.id)).Take(ServerLimit).ToList();
        if(prefs.selected!=null&&!prefs.servers.Any(x=>x.id==prefs.selected)){prefs.selected=null;prefs.standard=true;prefs.solo=false;}
        if(prefs.bundled==null||!Regex.IsMatch(prefs.bundled.id??"",@"\A[a-f0-9]{32}\z")||seen.Contains(prefs.bundled.id))
            prefs.bundled=new ServerEntry{id=Guid.NewGuid().ToString("N")};
        prefs.optimized=false;
        if(String.IsNullOrWhiteSpace(prefs.bundled.name)||prefs.bundled.name.Length>36)prefs.bundled.name="群星驿站 · 本群";
        prefs.bundled.source=BuiltIn.Station;
        if(prefs.standalone==null||!Regex.IsMatch(prefs.standalone.id??"",@"\A[a-f0-9]{32}\z")||seen.Contains(prefs.standalone.id)||prefs.standalone.id==prefs.bundled.id)
            prefs.standalone=new ServerEntry{id=Guid.NewGuid().ToString("N")};
        prefs.standalone.name="旧优化示例";prefs.standalone.address="";prefs.standalone.version="";
        prefs.standalone.source=BuiltIn.Legacy;
        prefs.bundled.version="";prefs.bundled.address=AddressOk(prefs.stationAddress)?prefs.stationAddress??"":"";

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
    async void RefreshStatus(){
        if(refreshing||preview)return;
        refreshing=true;var items=ServerRows().Where(x=>x.address!="").ToArray();
        foreach(var row in items)row.status="查询中…";
        ListServers();
        try{
            using(var lanes=new SemaphoreSlim(4)){
                await Task.WhenAll(items.Select(async row=>{
                    await lanes.WaitAsync(pingStop.Token);
                    try{
                        if(row!=prefs.bundled&&!prefs.servers.Contains(row))return;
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
        var previous=prefs.servers;string old=prefs.selected;bool oldStandard=prefs.standard,oldSolo=prefs.solo;
        prefs.servers=next;prefs.selected=selected;
        if(old!=null||selected!=null){prefs.standard=true;prefs.solo=false;}
        try{SavePreferences();}
        catch{prefs.servers=previous;prefs.selected=old;prefs.standard=oldStandard;prefs.solo=oldSolo;Notice("未保存","请检查本机账户目录的写入权限。");return;}
        Dismiss();report="";ready=false;
        serverFocus=home?selected:null;Navigate(3);ReadStateLater();
    }
    void SelectServer(string id){SaveList(prefs.servers,id,true);}
    TextBox Field(string caption,string value,int limit,Panel parent=null){
        parent=parent??Dialog;
        Add(parent,Copy(caption,14,"#D3E2F8"));
        var box=new TextBox{Text=value??"",MaxLength=limit,FontSize=15,Padding=new Thickness(9,5,9,5),Margin=new Thickness(0,3,0,4),
            Background=Ink("#0B1529"),Foreground=Ink("#FFFFFF"),CaretBrush=Ink("#FFFFFF"),BorderBrush=Ink("#556583")};
        Add(parent,box);return box;
    }
    void RemoveServer(ServerEntry item){
        DialogStart("移除「"+item.name+"」？","只移除列表项，游戏文件和存档会保留。已有手札仍可在「社区」的「换一本」里查看。");
        DialogActions(ActionButton("返回",()=>EditServer(item)),ActionButton("移除",()=>{
            var next=prefs.servers.ToList();next.Remove(item);
            SaveList(next,prefs.selected==item.id?null:prefs.selected,false);
        },true));
    }
    void EditServer(ServerEntry old,string import=null){
        if(old==null&&prefs.servers.Count>=ServerLimit){Notice("服务器列表已满","目前最多保留 32 个服务器。");return;}
        DialogStart(old==null?"添加服务器":"编辑服务器","无端口的域名将原样交给 Java 版解析。选用后可查看整合包，再决定是否同步。");
        bool bundled=old!=null&&old==prefs.bundled;
        var name=Field("服务器名称",old==null?import==null?"":"导入的整合包":old.name,36);
        string icon=old==null?null:old.iconPng;
        AddIconPicker(icon,(value)=>icon=value);
        var address=Field("服址   ·   有整合包清单时可留空，稍后再填",old==null?"":old.address,260);
        var version=bundled?new TextBox():Field("原版游戏版本   ·   留空跟随最新正式版",old==null?"":old.version,15);
        var source=bundled?new TextBox{Text=BuiltIn.Station}:Field("服主清单（可选）  ·  HTTPS 直链或本机 .json / .mrpack",old==null?import??"":old.source,1024);
        Action sync=()=>version.IsEnabled=String.IsNullOrWhiteSpace(source.Text);
        source.TextChanged+=(s,e)=>sync();sync();
        var files=new DockPanel();
        var browse=ActionButton("选择文件",()=>{
            var pick=new Microsoft.Win32.OpenFileDialog{Filter="服主清单|*.json;*.mrpack",CheckFileExists=true,DereferenceLinks=false,Multiselect=false};
            if(pick.ShowDialog(this)==true)source.Text=pick.FileName;
        });
        DockPanel.SetDock(browse,Dock.Right);Add(files,browse);
        browse.Visibility=bundled?Visibility.Collapsed:Visibility.Visible;
        var hint=Copy(bundled?"本群更新使用固定签名渠道。":old==null?"先保存，再预览整合包。":"更换清单来源会重新核对，个人文件保留。",13,"#C1D0E9");
        hint.VerticalAlignment=VerticalAlignment.Center;Add(files,hint);Add(Dialog,files);
        var buttons=new List<Button>();
        if(old!=null&&!bundled)buttons.Add(ActionButton("移除",()=>RemoveServer(old)));
        buttons.Add(ActionButton("取消",Dismiss));
        buttons.Add(ActionButton(old==null?"保存并选用":"保存",()=>{
            string src=source.Text.Trim(),host=address.Text.Trim(),ver=src==""?version.Text.Trim():"";
            var item=new ServerEntry{id=old==null?Guid.NewGuid().ToString("N"):old.id,name=name.Text.Trim(),address=host,source=src,version=ver};
            if(!ValidServer(item)){
                hint.Foreground=Ink("#FFCA91");
                hint.Text=item.name==""?"请填写服务器名称。":host==""&&src==""?"请至少填写服址或选择一份清单。":!AddressOk(host)?"请核对域名、IP 地址和端口。":
                    !ValidSource(src)?"请选择本机清单或不带参数的 HTTPS 清单链接。":"请检查名称及正式版本号，如 26.4.1。";return;
            }
            item.iconPng=icon;
            if(bundled){
                var change=old.Copy();change.name=item.name;change.iconPng=icon;change.address=host;
                if(old.address!=host){change.offlineProof=null;change.status=null;change.syncReceipt=null;}
                string before=prefs.stationAddress;prefs.stationAddress=host;prefs.bundled=change;
                try{SavePreferences();}catch{prefs.stationAddress=before;prefs.bundled=old;Notice("未保存","请检查本机账户目录。");return;}
                Dismiss();Navigate(3);return;
            }
            var next=prefs.servers.ToList();
            if(old==null)next.Add(item);
            else{
                if(old.address==host&&old.source==src&&old.version==ver){item=old.Copy();item.name=name.Text.Trim();if(refreshing)item.status=null;}
                else {
                    // Keep only selection intent for this local server ID. Do not carry trust
                    // or installed-state markers across edits, even for a port-only change.
                    item.knownMods=old.knownMods;item.selectedMods=old.selectedMods;
                    item.personal=(old.personal??new PersonalChoice[0]).Select(x=>{var y=x.Copy();y.active=false;return y;}).ToArray();
                }
                item.iconPng=icon;next[next.IndexOf(old)]=item;
            }
            SaveList(next,item.id,true);
        },true));
        DialogActions(buttons.ToArray());name.Focus();
    }
}
}
