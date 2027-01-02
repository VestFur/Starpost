using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading;
using System.Threading.Tasks;

namespace Starpost {
sealed partial class MainWindow {
    Portal portal=new Portal();
    PublicProfile profile;
    PortalResult page,thread;
    CancellationTokenSource portalOp;
    bool localBook,closingPortal,closedPortal;
    string communityStatus="";
    bool Online {get{return portal.Active;}}
    string portalName {get{return profile==null?"社区已登录":profile.nickname;}}
    void ForgetPortal(){
        portal.Forget();profile=null;page=thread=null;roles=null;roleHint="";
    }
    async void ClosingPortal(object sender,System.ComponentModel.CancelEventArgs e){
        if(work!=null){e.Cancel=true;exitAfterWork=true;Cancel();return;}
        if(closedPortal)return;
        if(portalOp!=null){
            e.Cancel=true;closingPortal=true;portalOp.Cancel();return;
        }
        if(!Online)return;
        e.Cancel=true;
        if(closingPortal)return;
        closingPortal=true;
        IsEnabled=false;
        using(var stop=new CancellationTokenSource(3000)){
            try{await portal.Logout(stop.Token);}catch{ForgetPortal();}
        }
        closedPortal=true;
        await Dispatcher.BeginInvoke(new Action(Close));
    }
    void Social(){
        localBook=false;showGuide=false;thread=null;Navigate(1);
    }
    void OpenBook(){
        localBook=true;showGuide=false;Navigate(1);
    }
    void Manage(){
        try{portal.Manage();}catch{Notice("浏览器未打开","请在系统浏览器打开 https://node.thsown.cfd/me#community 管理网站账号。");}
    }
    internal static string PortalMessage(int status){
        switch(status){
            case -1:return "网站授权未完成，社区尚未登录。";
            case -2:return "Thsown 社区接口尚未就绪，或网站版本与启动器不匹配。请等待站点更新；本地手札与模组仍可使用。";
            case 400:return "网站没有接受这次请求。请检查内容或重新发起授权。";
            case 401:return "社区授权已失效，请重新登录。";
            case 403:return "此社区账号没有执行这项操作的权限。";
            case 404:return "内容不可见，或站点尚未提供此功能。请刷新后再试。";
            case 409:return "资料或内容已变化。请先确认公开昵称，再刷新内容。";
            case 429:return "操作频率过高，请稍后再试。";
            default:return "暂未收到有效的社区响应，请检查网络与站点状态后重试。";
        }
    }
    async void CommunityWork(string title,Func<CancellationToken,Task> action,Action done,
                             bool auth=false,bool write=false,bool revoke=false,bool roleAction=false){
        if(portalOp!=null||work!=null||closingPortal)return;
        var op=new CancellationTokenSource(auth?180000:25000);portalOp=op;
        DialogStart(title,auth?"正在核对网站。浏览器打开后，请在 Thsown 登录并明确同意。若页面未提供授权，请取消并等待网站更新。仅本次接收回调，最长 3 分钟。":
            revoke?"正在撤销本次启动器的社区授权。":"正在连接 Thsown 社区…");
        // Collapse keeps the same exclusive request and its explicit cancel control.
        modalBack=()=>{
            Dismiss();ShowUI("PlayView",true);ShowUI("ContentView",false);
            UI<Grid>("Header").IsEnabled=false;
            LabelOf("SyncTitle").Text=title;
            LabelOf("ProgressText").Text=L("社区操作仍在进行。","Community request in progress.");
            UI<ProgressBar>("Meter").IsIndeterminate=true;
            Btn("SyncCancel").IsEnabled=true;
            Btn("SyncCancel").Content=L("取消操作","Cancel request");
        };
        DialogActions(ActionButton("取消",()=>op.Cancel()),Act("portal.hide",L("收起","Hide"),modalBack));
        string error=null;
        try{
            await action(op.Token);
            op.Token.ThrowIfCancellationRequested();
        }catch(Exception ex){
            var ce=ex as CommunityError;
            error=op.IsCancellationRequested?"操作已取消或超时。":PortalMessage(ce==null?0:ce.Status);
            if(!op.IsCancellationRequested && ce!=null){
                switch(ce.Code){
                    case "invalid_grant":error="授权回执已失效。请重新在浏览器中确认，并在同意后尽快返回。";break;
                    case "roles_not_granted":error="本次授权未包含角色资料。请在账号页退出社区，再重新授权。";break;
                    case "profile_required":error="请先在社区填写公开昵称。";break;
                    case "revision_conflict":error="记录已在其他位置更新。请按最新列表重新选择。";break;
                    case "request_conflict":error="本次请求和网站已有记录不一致。请先刷新列表。";break;
                    case "identity_locked":error="网站不允许修改此微软角色的名称。";break;
                    case "verification_required":error="微软角色尚未核验，暂时不能公开。";break;
                }
            }
            if(!op.IsCancellationRequested && roleAction && ce!=null && ce.Code==null){
                if(ce.Status==404||ce.Status==-3)error="网站暂未开通角色绑定，或目标记录已移除。";
                if(ce.Status==403)error="本次授权不允许此操作，请在账号页核对权限。";
                if(ce.Status==409)error="资料版本冲突或网站暂不支持正版核验。请按最新列表重新选择。";
            }
            if(write)error+="\n请刷新确认是否已保存，避免重复提交。";
            if(revoke)error="已清除本次社区登录。网站撤销未确认，请在网站账号管理中检查授权。";
        }
        try{
            if(error!=null && auth && portal.Active){
                using(var stop=new CancellationTokenSource(3000)){
                    try{await portal.Logout(stop.Token);}catch{error+="\n请到网站检查并撤销未完成的授权。";}
                }
            }
        }finally{
            if(!Online||revoke)ForgetPortal();
            portalOp=null;op.Dispose();Dismiss();ShowUI("PlayView",false);ShowUI("ContentView",true);
        }
        if(closingPortal){closingPortal=false;Close();return;}
        if(error!=null){
            if(!Online){communityStatus=error;if(tab==5){Social();}}
            else if(roleAction){
                roleHint=error;
                if(write){LoadRoles(true);return;}
            }
            RefreshUI();Notice(revoke?"已在本机退出":auth?"未登录社区":"社区操作未完成",error);return;
        }
        communityStatus="";done();
    }
    void AskPortal(){
        if(!Online)ForgetPortal();
        DialogStart("登录 Thsown 社区","将先检查门户社区接口，再打开系统浏览器。请确认地址是 https://node.thsown.cfd，在网页完成登录和授权。");
        Add(Dialog,Copy("社区权限用于公开资料、帖子、回复和管理本人选择的角色资料。启动器不接收网站密码，登录凭据只留在本次运行的内存中。",15,"#E3EDFF"));
        Add(Dialog,Copy("游戏正版登录单独进行。本地手札不会同步。",14,"#FFDA94"));
        DialogActions(ActionButton("取消",Dismiss),ActionButton("在浏览器中继续",()=>{
            CommunityWork("等待网站授权",async ct=>{
                await portal.Login(ct);
                profile=(await portal.Me(ct)).profile;
            },()=>{Social();LoadFeed(null);},true);
        },true));
    }
    void AskLogout(){
        DialogStart("退出社区并撤销授权？","这会撤销当前启动器的社区授权。浏览器中的网站登录、游戏账号和本机手札保持不变。");
        DialogActions(ActionButton("取消",Dismiss),ActionButton("退出并撤销",()=>
            CommunityWork("退出社区",ct=>portal.Logout(ct),()=>{
                communityStatus="已退出社区，当前授权已撤销。";RefreshUI();
            },false,false,true),true));
    }
    void LoadFeed(string cursor){
        CommunityWork("读取在线帖子",async ct=>{
            var result=await portal.Feed(cursor,ct);
            if(result.posts==null||result.posts.Any(p=>p==null||p.author==null||String.IsNullOrEmpty(p.id)))throw new CommunityError();
            page=result;thread=null;
        },Social);
    }
    void OpenThread(string id){
        CommunityWork("读取帖子与回复",async ct=>{
            var r=await portal.Detail(id,ct);
            if(r.post==null||r.post.id!=id||r.post.author==null||r.replies==null||r.replies.Any(p=>p==null||p.author==null))
                throw new CommunityError();
            thread=r;
        },()=>Navigate(1));
    }
    void EditPublic(){
        DialogStart("社区公开资料","昵称与简介会显示在网站和启动器社区中，请填写可公开的内容。");
        var nick=Field("公开昵称  ·  1–24 字",profile==null?"":profile.nickname,24);
        var bio=Field("个人简介  ·  选填，最多 160 字",profile==null?"":profile.bio,160);
        bio.TextWrapping=TextWrapping.Wrap;bio.Height=75;bio.AcceptsReturn=true;
        var save=ActionButton("保存并公开",()=>{
            string n=nick.Text.Trim(),b=bio.Text.Trim();
            if(n=="")return;
            CommunityWork("保存公开资料",async ct=>{
                var updated=(await portal.Profile(n,b,ct)).profile;
                if(updated==null||String.IsNullOrWhiteSpace(updated.nickname))throw new CommunityError();
                profile=updated;
            },()=>{RefreshUI();if(tab==1)LoadFeed(null);},false,true);
        },true);
        nick.TextChanged+=(s,e)=>save.IsEnabled=!String.IsNullOrWhiteSpace(nick.Text);
        save.IsEnabled=!String.IsNullOrWhiteSpace(nick.Text);
        DialogActions(ActionButton("取消",Dismiss),save);nick.Focus();
    }
    void Entry(bool reply,Story previous=null,string initialTitle=null,string initialBody=null){
        if(!Online){AskPortal();return;}
        if(profile==null){EditPublic();return;}
        string target=reply?thread.post.id:null;
        DialogStart(previous!=null?"编辑公开内容":reply?"回复帖子":"写一篇新帖",reply?"回复「"+thread.post.title+"」":"仅发布此处填写的内容，请勿包含账号、地址或其他隐私信息。");
        var title=reply?null:Field("标题  ·  最多 80 字",initialTitle??(previous==null?"":previous.title),80);
        var body=Field(reply?"回复  ·  最多 1000 字":"正文  ·  最多 3000 字",initialBody??(previous==null?"":previous.body),reply?1000:3000);
        body.Height=130;body.AcceptsReturn=true;body.TextWrapping=TextWrapping.Wrap;body.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
        var next=ActionButton("预览",()=>{
            string t=reply?null:title.Text.Trim(),b=body.Text.Trim();
            if(b==""||(!reply&&t==""))return;
            DialogStart("确认公开发布",portalName+"   ·   Thsown 网站与启动器社区均可见");
            if(!reply)Add(Dialog,Copy(t,18,"#FFF1CC",true));
            Add(Dialog,Copy(b,15,"#DAE5F8"));
            var consent=new CheckBox{Content="我同意将以上内容公开到 Thsown 社区",Foreground=Brushes.White,Margin=new Thickness(0,16,0,0),FontSize=14};
            Add(Dialog,consent);
            var publish=ActionButton(previous==null?"确认发布":"保存修改",()=>{
                if(consent.IsChecked!=true)return;
                CommunityWork("提交社区内容",async ct=>{
                    if(previous!=null)await portal.Change(reply,previous.id,t,b,false,ct);
                    else if(reply)await portal.Reply(target,b,ct);
                    else await portal.Publish(t,b,ct);
                },()=>{if(reply)OpenThread(target);else LoadFeed(null);},false,true);
            },true);
            publish.IsEnabled=false;
            consent.Checked+=(s,e)=>publish.IsEnabled=true;consent.Unchecked+=(s,e)=>publish.IsEnabled=false;
            DialogActions(ActionButton("取消",Dismiss),ActionButton("返回编辑",()=>Entry(reply,previous,t,b)),publish);
        },true);
        Action validate=()=>next.IsEnabled=!String.IsNullOrWhiteSpace(body.Text)&&(reply||!String.IsNullOrWhiteSpace(title.Text));
        body.TextChanged+=(s,e)=>validate();if(title!=null)title.TextChanged+=(s,e)=>validate();validate();
        DialogActions(ActionButton("取消",Dismiss),next);(title??body).Focus();
    }
    void DeleteText(Story item,bool reply){
        string target=thread.post.id;
        DialogStart(reply?"删除这条回复？":"删除这篇帖子？","该内容会从网站和启动器社区中移除。");
        DialogActions(ActionButton("取消",Dismiss),ActionButton("确认删除",()=>{
            CommunityWork("删除社区内容",async ct=>{await portal.Change(reply,item.id,null,null,true,ct);},
                ()=>{if(reply)OpenThread(target);else LoadFeed(null);},false,true);
        }));
    }
    void CommunityBanner(string title,string subtitle,string label,Action action){
        var band=new Border{CornerRadius=new CornerRadius(16),Background=Palette.Card(),Margin=new Thickness(0,0,0,18)};
        var front=new Border{CornerRadius=band.CornerRadius,Padding=new Thickness(25,21,22,21),
            Background=new LinearGradientBrush(Ink("#FA0F213F").Color,Ink("#84132139").Color,0)};
        var row=new DockPanel();var text=new StackPanel();
        Right(row,ActionButton(label,action,true));
        Add(text,Copy("T H S O W N    /    群星驿站",12,"#F9D591",true));
        Add(text,Copy(title,27,"#FFFCF5",true));
        Add(text,Copy(subtitle,14,"#D7E6FD"));Add(row,text);front.Child=row;band.Child=front;Add(Body,band);
    }
    void Accounts(){
        Body.Children.Clear();
        CommunityBanner("社区账号","Thsown 社区账号独立于游戏账号。",Online?"退出并撤销":"登录社区",Online?(Action)AskLogout:AskPortal);
        if(!Online){
            Row("登录状态","尚未登录社区。授权仅用于社区资料、互动与角色资料，不包含游戏权益。",ActionButton("网站账号管理",Manage));
            return;
        }
        Row(profile==null?"尚未填写公开资料":portalName,profile==null?"填写公开昵称后即可发帖和回复。":String.IsNullOrEmpty(profile.bio)?"未填写简介":profile.bio,ActionButton("编辑资料",EditPublic));
        Row("网站账号","已在系统浏览器中授权，登录状态保留至启动器关闭。",ActionButton("网站账号管理",Manage));
        Row("角色资料","仅管理主动填写的显示资料，不授予游戏权益。",ActionButton("角色资料",()=>{Navigate(5);LoadRoles(false);}));
        Row("在线社区","查看 Thsown 门户中的公开帖子与回复。",ActionButton("进入社区",Social));
        Row("退出社区","撤销当前启动器的社区授权，不影响游戏账号。",ActionButton("退出并撤销",AskLogout));
    }
    void AboutPage(){
        string version=distribution.version??"3.6.1";
        BeginPage("关于","Starpost 群星驿站 · 启动器 "+version+" · 安装程序 3.6.1");
        var ver=new StackPanel();ver.Children.Add(HomeText("群星驿站 "+version,22,Palette.Text(),true));var vd=HomeText(I18n.T("启动器与安装程序版本统一为 3.6.1。配置、版本目录与游戏数据沿用原位置，已有内容不会因升级被清除。"),13,Palette.Muted(),false,true);vd.Margin=new Thickness(0,4,0,0);ver.Children.Add(vd);
        var check=DsButton("检查更新",()=>CheckForUpdates(),"secondary");check.Margin=new Thickness(0,10,0,0);check.HorizontalAlignment=HorizontalAlignment.Left;ver.Children.Add(check);Body.Children.Add(Card350(ver));
        var community=new StackPanel();community.Children.Add(HomeText(I18n.T("社区"),15,Palette.Text(),true));var cd=HomeText(I18n.T("驿站社区用于查看帖子、发布内容与管理角色资料；群星足迹是本机旅行手札，内容仅保存在本机。"),13,Palette.Muted(),false,true);cd.Margin=new Thickness(0,4,0,9);community.Children.Add(cd);var cb=new WrapPanel();var ca=DsButton("社区账号",()=>Navigate(4),"secondary");ca.Margin=new Thickness(0,0,8,0);cb.Children.Add(ca);cb.Children.Add(DsButton("打开群星足迹",OpenBook,"secondary"));community.Children.Add(cb);Body.Children.Add(Card350(community));
        var help=new StackPanel();help.Children.Add(HomeText(I18n.T("帮助"),15,Palette.Text(),true));var hd=HomeText(I18n.T("使用说明涵盖联机准备、版本管理与常见操作。"),13,Palette.Muted(),false,true);hd.Margin=new Thickness(0,4,0,0);help.Children.Add(hd);var view=DsButton("查看使用说明",()=>{guideFromAbout=true;showGuide=true;Navigate(1);},"secondary");view.Margin=new Thickness(0,9,0,0);view.HorizontalAlignment=HorizontalAlignment.Left;help.Children.Add(view);Body.Children.Add(Card350(help));
    }
    void CommunityPage(){
        Body.Children.Clear();
        if(!Online){
            CommunityBanner("驿站社区","用 Thsown 网站账号看帖、投稿和回复。MC 正版请单独登录。","登录社区",AskPortal);
            if(communityStatus!="")Add(Body,Copy(communityStatus,14,"#FFDB92"));
            Row("网站账号","在系统浏览器中注册、登录或管理授权。启动器不接收网站密码。",ActionButton("账号管理",()=>Navigate(4)));
            Row("群星足迹","本机旅行手札，内容仅存本机，不会上传。",ActionButton("打开手札",OpenBook));
            Row("使用说明","联机准备、版本管理与常见操作。",ActionButton("查看",()=>{showGuide=true;Navigate(1);}));
            return;
        }
        CommunityBanner(portalName,profile==null?"先设置公开昵称，就可以发布帖子和回复。":"Thsown 在线社区   ·   游戏正版账号独立登录",
            profile==null?"填写资料":"写新帖",()=>{if(profile==null)EditPublic();else Entry(false);});
        var tools=new DockPanel{Margin=new Thickness(0,0,0,12)};
        Right(tools,ActionButton("账号管理",()=>Navigate(4)));Right(tools,ActionButton("本地手札",OpenBook));
        Right(tools,ActionButton(thread!=null?"返回列表":"刷新帖子",()=>{if(thread!=null)Social();else LoadFeed(null);}));
        Add(tools,Copy(thread!=null?"帖子与回复":"最新帖子",21,"#FDF4DF",true));Add(Body,tools);
        if(thread!=null){
            StoryCard(thread.post,false,false);
            foreach(var item in thread.replies)StoryCard(item,true,false);
        }else if(page==null||page.posts.Length==0)Row(page==null?"准备好读帖了":"还没有公开帖子","点击刷新查看网站社区最新内容。");
        else{
            foreach(var item in page.posts)StoryCard(item,false,true);
            if(!String.IsNullOrEmpty(page.next))Add(Body,ActionButton("查看更多",()=>LoadFeed(page.next)));
        }
    }
    void StoryCard(Story item,bool reply,bool previewOnly){
        var panel=new StackPanel();
        var box=new Border{Child=panel,CornerRadius=new CornerRadius(13),Padding=new Thickness(20,14,20,16),Background=Ink("#A91A2C4A"),Margin=new Thickness(0,0,0,12)};
        string date=item.created_at>0&&item.created_at<253402300799?DateTimeOffset.FromUnixTimeSeconds(item.created_at).ToLocalTime().ToString("yyyy-MM-dd HH:mm"):"";
        Add(panel,Copy(item.author.nickname+"    ·    "+date,13,"#B2C6E7"));
        if(!reply)Add(panel,Copy(item.title,19,"#FFEDC2",true));
        var body=Copy(item.body??"",15,"#EBF2FF");body.Margin=new Thickness(0,6,0,4);
        if(previewOnly){body.MaxHeight=48;body.TextTrimming=TextTrimming.CharacterEllipsis;}
        Add(panel,body);
        var buttons=new DockPanel();
        if(previewOnly)Right(buttons,ActionButton("查看  ·  "+item.reply_count+" 条回复",()=>OpenThread(item.id)));
        else{
            if(!reply)Right(buttons,ActionButton("回复",()=>Entry(true)));
            if(profile!=null&&!String.IsNullOrEmpty(profile.id)&&profile.id==item.author.id){
                Right(buttons,ActionButton("编辑",()=>Entry(reply,item)));
                Right(buttons,ActionButton("删除",()=>DeleteText(item,reply)));
            }
        }
        Add(buttons,new Border());Add(panel,buttons);Add(Body,box);
    }
}
}
