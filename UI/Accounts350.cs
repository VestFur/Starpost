using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    string accountTab350="",accountNotice350="";
    GameProfile CurrentAccountProfile(){try{int ignored;var list=Library.List(GameRoot,out ignored);for(int i=0;i<list.Count;i++)if(!list[i].archived&&list[i].id==prefs.libraryId)return list[i];for(int i=0;i<list.Count;i++)if(!list[i].archived)return list[i];}catch{}return null;}
    void SetAccountTab350(string tab){if(accountTab350==tab)return;accountTab350=tab;accountNotice350="";Navigate(6);}
    Border AccountRow350(string name,string mode,string state,string detail,Brush stateFg,Brush stateBg,params UIElement[] actions){
        var card=new StackPanel();var row=new DockPanel{LastChildFill=true};
        var av=AccountAvatar(name,mode,40);av.Margin=new Thickness(0,0,12,0);DockPanel.SetDock(av,Dock.Left);row.Children.Add(av);
        var right=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};var acts=new WrapPanel{VerticalAlignment=VerticalAlignment.Center};right.Children.Add(acts);DockPanel.SetDock(right,Dock.Right);row.Children.Add(right);
        foreach(var a in actions){if(a is FrameworkElement)((FrameworkElement)a).Margin=new Thickness(6,3,0,3);acts.Children.Add(a);}
        var txt=new StackPanel();var nm=HomeText(name,15,Palette.Text(),true,true);I18n.Raw(nm);txt.Children.Add(nm);var meta=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,4,0,0)};meta.Children.Add(StatusPill(state,stateFg,stateBg));if(!String.IsNullOrEmpty(detail)){var d=HomeText(detail,12,Palette.Muted(),false,true);d.Margin=new Thickness(8,0,0,0);d.VerticalAlignment=VerticalAlignment.Center;meta.Children.Add(d);}txt.Children.Add(meta);row.Children.Add(txt);card.Children.Add(row);
        return Card350(card,new Thickness(14,11,14,11));
    }
    void UseOfflineForVersion350(string name){
        var p=CurrentAccountProfile();if(p==null){Notice350("尚未选择版本","请先在开始页选择一个版本，再指定离线角色。");return;}
        try{Engine.LocalRoster.Choose(Home,p.id,name);if(!SaveInstanceLoginMode(p,"offline"))return;accountNotice350="已为当前版本选用离线角色 "+name+"。";Navigate(6);}catch(Exception e){Notice350("角色未保存",e is InvalidDataException?e.Message:"请检查本机数据目录的写入权限。");}
    }
    void Notice350(string title,string text){DialogStart(title,text);DialogActions(ActionButton("知道了",Dismiss,true));}
    void AddOfflineDialog350(){
        DialogStart("添加离线角色","离线名称只保存在本机，不验证账号归属。输入 1 至 16 位英文字母、数字或下划线。");
        var box=ProField("",16);box.Margin=new Thickness(0,8,0,4);Add(Dialog,box);var hint=HomeText("",12,Palette.Warn(),false,true);Add(Dialog,hint);
        DialogActions(ActionButton("取消",Dismiss),ActionButton("保存角色",()=>{string name=(box.Text??"").Trim();if(!Engine.LocalName(name)){hint.Text=I18n.T("请使用 1 至 16 位英文字母、数字或下划线。");return;}try{Engine.LocalRoster.Choose(Home,null,name);Dismiss();accountNotice350="已添加离线角色 "+name+"，可在当前版本中选用。";Navigate(6);}catch(Exception e){hint.Text=I18n.T(e is InvalidDataException?e.Message:"角色未保存，请检查本机数据目录的写入权限。");}},true));box.Focus();
    }
    void SwitchMicrosoft350(Auth.Label a){RunTask("核对微软游戏账号",async ct=>{var result=await Task.Run(()=>Auth.Refresh(Home,distribution.clientId,a.Key,true,ct),ct);report="已核验并选用 "+result.Name;},true);}
    void SwitchThirdParty350(ThirdParty.Label a){RunTask("切换第三方账户",async ct=>{await Task.Run(()=>ThirdParty.Select(Home,a.Key,ct),ct);report="已选用第三方账户 "+a.Name;},true);}
    void GamePage(){
        var cur=CurrentAccountProfile();if(accountTab350==""){string mode=cur==null?(prefs.authMode??""):HomeMode(cur);accountTab350=mode=="offline"?"offline":mode=="thirdparty"?"thirdparty":"microsoft";}
        BeginPage("账户","管理微软正版、离线角色与第三方认证账户；启动时按所选方式核验。");
        if(!String.IsNullOrEmpty(accountNotice350)){var n=HomeText(accountNotice350,13,Palette.Good(),true,true);n.Margin=new Thickness(0,0,0,10);Body.Children.Add(n);}
        var tabs=new WrapPanel{Margin=new Thickness(0,0,0,12)};Body.Children.Add(tabs);
        tabs.Children.Add(ChoiceChip("微软正版",accountTab350=="microsoft",()=>SetAccountTab350("microsoft")));tabs.Children.Add(ChoiceChip("离线角色",accountTab350=="offline",()=>SetAccountTab350("offline")));tabs.Children.Add(ChoiceChip("第三方账户",accountTab350=="thirdparty",()=>SetAccountTab350("thirdparty")));
        var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(286)});Body.Children.Add(grid);
        var main=new StackPanel();Grid.SetColumn(main,0);grid.Children.Add(main);
        var side=new StackPanel();Grid.SetColumn(side,1);side.Margin=new Thickness(18,0,0,0);grid.Children.Add(side);
        if(accountTab350=="microsoft")AccountMicrosoft350(main);else if(accountTab350=="offline")AccountOffline350(main,cur);else AccountThirdParty350(main);
        AccountSide350(side,cur);
    }
    void AccountMicrosoft350(Panel host){
        if(!Configured){
            bool blank=String.IsNullOrEmpty(distribution.clientId)&&String.IsNullOrEmpty(AppRegistration.Id);
            var sp=new StackPanel();sp.Children.Add(HomeText(blank?"微软登录尚未启用":"微软登录未能启用",16,Palette.Warn(),true,true));var d=HomeText(blank?"当前发行渠道未配置微软登录，无法在此添加或核验微软正版账户。可使用第三方认证账户、离线角色，或从版本管理使用正版启动器接力；此状态不会伪造登录成功。":"发行包中的应用配置不完整，请重新安装完整发行包。",13,Palette.Muted(),false,true);d.Margin=new Thickness(0,5,0,10);sp.Children.Add(d);sp.Children.Add(HomeText("独立发行版启用微软登录后，这里会显示添加、核验与切换操作。",12,Palette.Subtle(),false,true));host.Children.Add(Card350(sp,new Thickness(18,16,18,16)));return;
        }
        if(!String.IsNullOrEmpty(gameHint)){var h=HomeText(gameHint,13,Palette.Warn(),true,true);h.Margin=new Thickness(0,0,0,10);host.Children.Add(h);}
        if(vaultProblem!=null){var sp=new StackPanel();sp.Children.Add(HomeText("账号列表暂时不可用",16,Palette.Bad(),true,true));var d=HomeText(vaultProblem,13,Palette.Muted(),true);d.Margin=new Thickness(0,5,0,10);sp.Children.Add(d);var br=new WrapPanel();sp.Children.Add(br);br.Children.Add(DsButton("重新读取",ReadStateLater,"secondary"));if(vaultProblem.Contains("清除这份缓存")){var b=DsButton("清除缓存",()=>ForgetGame(null),"danger");b.Margin=new Thickness(8,0,0,0);br.Children.Add(b);}host.Children.Add(Card350(sp,new Thickness(16,14,16,14)));return;}
        var head=new DockPanel{Margin=new Thickness(0,0,0,10)};head.Children.Add(HomeText("微软正版账户",15,Palette.Text(),true,false));var add=DsButton("添加微软账户",()=>AuthorizeGame(null),"primary");add.IsEnabled=gameAccounts.Length<8;add.HorizontalAlignment=HorizontalAlignment.Right;DockPanel.SetDock(add,Dock.Right);head.Children.Add(add);host.Children.Add(head);
        if(gameAccounts.Length==0){var sp=new StackPanel();sp.Children.Add(HomeText("尚未添加微软账户",15,Palette.Text(),true,true));var d=HomeText("添加后，启动前会在线核验 Xbox、Java 版权益与档案。授权只保存在当前 Windows 账户下。",13,Palette.Muted(),false,true);d.Margin=new Thickness(0,4,0,0);sp.Children.Add(d);host.Children.Add(Card350(sp,new Thickness(16,14,16,14)));return;}
        var sorted=gameAccounts.OrderByDescending(a=>a.Current).ToArray();foreach(var a in sorted){var entry=a;var actions=new List<UIElement>();if(!entry.Current){var sw=DsButton("核验并切换",()=>SwitchMicrosoft350(entry),"secondary");actions.Add(sw);}else{var ok=DsButton("在线核验",()=>ManageGame(entry),"secondary");actions.Add(ok);}var mg=DsButton("管理",()=>ManageGame(entry),"quiet");actions.Add(mg);host.Children.Add(AccountRow350(entry.Name,"microsoft",entry.Current?"当前账户":"已保存",entry.Current?"启动前在线核验":"切换时重新核验",entry.Current?Palette.Good():Palette.Muted(),entry.Current?Palette.GoodSoft():Palette.CardAlt(),actions.ToArray()));}
        var foot=HomeText("已保存 "+gameAccounts.Length+" 个账户；最多 8 个。移除记录不会撤销网站授权或关闭已运行的游戏。共用 Windows 账户时请谨慎保存。",12,Palette.Subtle(),false,true);foot.Margin=new Thickness(2,4,0,0);host.Children.Add(foot);
    }
    void AccountOffline350(Panel host,GameProfile cur){
        Engine.LocalRoster roster;try{roster=Engine.LocalRoster.Read(Home);}catch(Exception e){var sp=new StackPanel();sp.Children.Add(HomeText("离线角色记录不可读",16,Palette.Warn(),true,true));var d=HomeText(e.Message,13,Palette.Muted(),true);d.Margin=new Thickness(0,5,0,0);sp.Children.Add(d);host.Children.Add(Card350(sp,new Thickness(16,14,16,14)));return;}
        var head=new DockPanel{Margin=new Thickness(0,0,0,10)};head.Children.Add(HomeText("离线角色",15,Palette.Text(),true,false));var add=DsButton("添加角色",AddOfflineDialog350,"primary");add.HorizontalAlignment=HorizontalAlignment.Right;DockPanel.SetDock(add,Dock.Right);head.Children.Add(add);host.Children.Add(head);
        if(roster.Names.Count==0){var sp=new StackPanel();sp.Children.Add(HomeText("尚未添加离线角色",15,Palette.Text(),true,true));var d=HomeText("离线名称仅在本机使用，不验证账号归属。添加后可指定给当前版本。",13,Palette.Muted(),false,true);d.Margin=new Thickness(0,4,0,0);sp.Children.Add(d);host.Children.Add(Card350(sp,new Thickness(16,14,16,14)));return;}
        string current=cur==null?"":roster.Choice(cur.id);
        foreach(var n in roster.Names){string name=n;int uses=0;foreach(var kv in roster.Selected)if(kv.Value==name)uses++;bool isCur=cur!=null&&current==name;var actions=new List<UIElement>();if(!isCur){var use=DsButton(cur==null?"先选择版本":"设为当前版本",()=>UseOfflineForVersion350(name),"secondary");use.IsEnabled=cur!=null;actions.Add(use);}var det=DsButton("详情",()=>{DialogStart("离线角色 · "+name,"仅保存在本机；不验证账号归属，也不代表正版账户。不同版本可以分别选用不同角色，启动时使用这里指定的名称。");DialogActions(ActionButton("关闭",Dismiss,true));},"quiet");actions.Add(det);host.Children.Add(AccountRow350(name,"offline",isCur?"当前版本":(uses>0?"已保存":"本机角色"),uses>0?"用于 "+uses+" 个版本":"尚未指定给版本",isCur?Palette.Good():Palette.Muted(),isCur?Palette.GoodSoft():Palette.CardAlt(),actions.ToArray()));}
        var foot=HomeText("离线角色按版本分别指定；切换角色只影响之后启动的版本，不会改写其他版本的选择。",12,Palette.Subtle(),false,true);foot.Margin=new Thickness(2,4,0,0);host.Children.Add(foot);
    }
    void AccountThirdParty350(Panel host){
        var list=ThirdParty.List(Home);list=list.OrderByDescending(a=>a.Current).ToArray();
        var head=new DockPanel{Margin=new Thickness(0,0,0,10)};head.Children.Add(HomeText("第三方认证账户",15,Palette.Text(),true,false));var add=DsButton("添加账户",()=>AddThirdPartyDialog(null,null),"primary");add.IsEnabled=list.Length<8;add.HorizontalAlignment=HorizontalAlignment.Right;DockPanel.SetDock(add,Dock.Right);head.Children.Add(add);host.Children.Add(head);
        if(list.Length==0){var sp=new StackPanel();sp.Children.Add(HomeText("尚未添加第三方账户",15,Palette.Text(),true,true));var d=HomeText("适用于提供 authlib-injector 兼容认证的服务器。密码只用于本次认证，不会保存；返回的令牌在本机加密保存。",13,Palette.Muted(),false,true);d.Margin=new Thickness(0,4,0,0);sp.Children.Add(d);host.Children.Add(Card350(sp,new Thickness(16,14,16,14)));return;}
        foreach(var a in list){var entry=a;var actions=new List<UIElement>();if(!entry.Current){var sw=DsButton("设为当前",()=>SwitchThirdParty350(entry),"secondary");actions.Add(sw);}var mg=DsButton("详情与管理",()=>ManageThirdParty(entry),"quiet");actions.Add(mg);host.Children.Add(AccountRow350(entry.Name,"thirdparty",entry.Current?"当前账户":"已保存",entry.Current?"令牌已在本机保存":"启动或切换时核验",entry.Current?Palette.Good():Palette.Muted(),entry.Current?Palette.GoodSoft():Palette.CardAlt(),actions.ToArray()));}
        var foot=HomeText("认证令牌在本机加密保存，是否仍有效以启动或切换时的认证结果为准；不可用时请重新授权。共已保存 "+list.Length+" 个，最多 8 个。",12,Palette.Subtle(),false,true);foot.Margin=new Thickness(2,4,0,0);host.Children.Add(foot);
    }
    void AccountSide350(Panel side,GameProfile cur){
        var sp=new StackPanel();sp.Children.Add(HomeText("当前选择",14,Palette.Text(),true,false));
        var ms=String.IsNullOrEmpty(saved)?"未选择":saved;if(!Configured)ms=I18n.T("未启用");ProviderLine350(sp,"微软正版",ms);
        var tp=ThirdParty.List(Home);var tpn=CurrentThirdPartyName(tp);ProviderLine350(sp,"第三方",String.IsNullOrEmpty(tpn)?"未选择":tpn);
        string off="";if(cur!=null){try{off=Engine.LocalRoster.Read(Home).Choice(cur.id);}catch{}}ProviderLine350(sp,"离线角色"+(cur==null?"":" · "+cur.name),String.IsNullOrEmpty(off)?"未选择":off,true);
        var go=DsButton("返回开始页",()=>Navigate(7),"link");go.HorizontalAlignment=HorizontalAlignment.Left;go.Margin=new Thickness(-6,8,0,0);sp.Children.Add(go);side.Children.Add(Card350(sp,new Thickness(14,13,14,10),true));
        var relay=new StackPanel();relay.Children.Add(HomeText("正版启动器接力",14,Palette.Text(),true,false));var rd=HomeText("已有的正版启动器可在版本管理中查看当前游戏目录并自行填入。此处不传递账号，也不代替微软登录。",12,Palette.Muted(),false,true);rd.Margin=new Thickness(0,4,0,8);relay.Children.Add(rd);var rb=DsButton("前往版本管理",()=>{if(cur!=null){manageId=cur.id;manageProTab="overview";}Navigate(7);},"secondary");rb.HorizontalAlignment=HorizontalAlignment.Left;relay.Children.Add(rb);side.Children.Add(Card350(relay,new Thickness(14,13,14,13),true));
    }
    void ProviderLine350(Panel host,string label,string value,bool wrapLabel=false){var row=new DockPanel{Margin=new Thickness(0,6,0,4),LastChildFill=true};var l=HomeText(I18n.T(label),12,Palette.Muted(),false,wrapLabel);l.Width=I18n.IsEnglish?166:126;DockPanel.SetDock(l,Dock.Left);row.Children.Add(l);var v=HomeText(value,12,Palette.Text(),true,true);v.Margin=new Thickness(8,0,0,0);row.Children.Add(v);host.Children.Add(row);}
}
}
