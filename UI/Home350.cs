using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    void RenderHomeFocus(Panel focus,GameProfile p,bool running,bool prepared,bool incomplete,int audio){
        focus.Children.Clear();
        string mode=HomeMode(p);
        string status=!p.archived&&running?"正在运行":!p.archived&&p.handoff?"仅管理文件":!p.archived&&prepared?(audio>0?"游戏已安装，可选音频待补":"游戏已安装"):!p.archived&&incomplete?"游戏文件不完整":"尚未安装";
        Brush statusFg=p.archived?Palette.Muted():running?Palette.Good():incomplete?Palette.Warn():prepared?Palette.Good():Palette.Info();
        Brush statusBg=p.archived?Palette.CardAlt():running?Palette.GoodSoft():incomplete?Palette.WarnSoft():prepared?Palette.GoodSoft():Palette.InfoSoft();
        var hero=new StackPanel();
        var top=new DockPanel{LastChildFill=true,Margin=new Thickness(0,0,0,6)};
        var statusWrap=new StackPanel{Orientation=Orientation.Horizontal};
        statusWrap.Children.Add(StatusPill(status,statusFg,statusBg));
        var cur=HomeText(I18n.T("当前版本"),12,Palette.Subtle(),true,false);cur.Margin=new Thickness(10,0,0,0);cur.VerticalAlignment=VerticalAlignment.Center;statusWrap.Children.Add(cur);
        top.Children.Add(statusWrap);
        var manage=DsButton("版本设置",()=>{manageId=p.id;manageProTab="overview";RefreshShelf();},"link");manage.HorizontalAlignment=HorizontalAlignment.Right;DockPanel.SetDock(manage,Dock.Right);top.Children.Add(manage);hero.Children.Add(top);
        var head=new DockPanel{LastChildFill=true,Margin=new Thickness(0,0,0,8)};
        var icon=ProfileTile(p,68);icon.Margin=new Thickness(0,0,16,0);DockPanel.SetDock(icon,Dock.Left);head.Children.Add(icon);
        var titles=new StackPanel();var name=HomeText(p.name,28,Palette.Text(),true);I18n.Raw(name);titles.Children.Add(name);
        string plat=String.IsNullOrWhiteSpace(p.Platform)?"":p.Platform;string sub="Minecraft "+p.Label+(String.IsNullOrWhiteSpace(p.category)?"":"  ·  "+p.category)+(p.favorite?"  ·  ★":"");
        var meta=HomeText(sub,13,Palette.Muted(),false,true);meta.Margin=new Thickness(0,4,0,0);titles.Children.Add(meta);
        var statText=HomeText("",12,Palette.Subtle(),false,true);statText.Margin=new Thickness(0,4,0,0);titles.Children.Add(statText);
        head.Children.Add(titles);hero.Children.Add(head);
        if(!String.IsNullOrWhiteSpace(p.memo)){var memo=HomeText(p.memo,13,Palette.Muted(),false,true);I18n.Raw(memo);memo.Margin=new Thickness(0,0,0,5);hero.Children.Add(memo);}
        int modCount=0,zipCount=0;try{modCount=Library.Files(GameRoot,p,true).Count(f=>f.EndsWith(".jar",StringComparison.OrdinalIgnoreCase));zipCount=Library.Files(GameRoot,p,false).Count(f=>f.EndsWith(".zip",StringComparison.OrdinalIgnoreCase));}catch{}
        statText.Text=I18n.T("模组")+" "+modCount+"   ·   "+I18n.T("资源包")+" "+zipCount;
        var accountLine=new Border{Background=Palette.CardAlt(),BorderBrush=Palette.Border(),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Padding=new Thickness(11,7,9,7),Margin=new Thickness(0,6,0,10)};
        var accRow=new DockPanel{LastChildFill=true};
        string accName,accRole;
        if(mode=="microsoft"){accName=!Configured?I18n.T("微软登录尚未启用"):(String.IsNullOrEmpty(saved)?I18n.T("尚未登录"):saved);accRole=I18n.T("微软账户");}
        else if(mode=="thirdparty"){var tp=ThirdParty.List(Home);accName=CurrentThirdPartyName(tp);if(accName=="")accName=I18n.T("尚未添加第三方账户");accRole=I18n.T("第三方账户");}
        else {Engine.LocalRoster roster=null;try{roster=Engine.LocalRoster.Read(Home);}catch{}accName=roster==null?"":roster.Choice(p.id);if(String.IsNullOrWhiteSpace(accName))accName=I18n.T("尚未选择离线角色");accRole=I18n.T("离线角色");}
        var av=AccountAvatar(accName, mode=="microsoft"?"microsoft":mode=="thirdparty"?"thirdparty":"offline",30);av.Margin=new Thickness(0,0,10,0);DockPanel.SetDock(av,Dock.Left);accRow.Children.Add(av);
        var accLink=DsButton("管理账户",()=>{if(OverlayVisible||work!=null)return;Navigate(6);},"link");accLink.VerticalAlignment=VerticalAlignment.Center;DockPanel.SetDock(accLink,Dock.Right);accRow.Children.Add(accLink);
        var accText=new StackPanel();var an=HomeText(accName,13,Palette.Text(),true,true);I18n.Raw(an);accText.Children.Add(an);var ar=HomeText(accRole,11,Palette.Muted(),false,false);accText.Children.Add(ar);accRow.Children.Add(accText);accountLine.Child=accRow;hero.Children.Add(accountLine);
        var actions=new WrapPanel();hero.Children.Add(actions);
        Action manageAction=()=>{manageId=p.id;manageProTab="overview";RefreshShelf();};
        if(p.archived){actions.Children.Add(HomeButton("恢复版本",()=>ChangeProfile(p,p.name,false),true));actions.Children.Add(HomeButton("版本设置",manageAction));}
        else if(running){var busy=HomeButton("正在运行",()=>{},false);busy.IsEnabled=false;busy.MinWidth=160;busy.MinHeight=44;busy.FontSize=15;actions.Children.Add(busy);actions.Children.Add(HomeButton("打开版本目录",()=>OpenGame(p)));}
        else if(p.handoff){actions.Children.Add(HomeButton("打开版本目录",()=>OpenGame(p),true));actions.Children.Add(HomeButton("版本设置",manageAction));}
        else if(!prepared){actions.Children.Add(HomeButton(incomplete?"修复游戏文件":"安装游戏",()=>PrepareProfile(p,false),true));actions.Children.Add(HomeButton("选择版本",VersionPickerDialog));actions.Children.Add(HomeButton("版本设置",manageAction));}
        else {
            Button launch=null;
            if(mode=="microsoft"){if(!Configured){launch=HomeButton("微软登录尚未启用",()=>{},true);launch.IsEnabled=false;}else launch=HomeButton(String.IsNullOrEmpty(saved)?"登录并启动":"启动游戏",()=>{if(!Configured)return;PrepareNow(p,true,GameRoot,null,false,"","microsoft");},true);}
            else if(mode=="thirdparty"){var tp=ThirdParty.List(Home);string key="";for(int i=0;i<tp.Length;i++)if(tp[i].Current)key=tp[i].Key;if(tp.Length==0)launch=HomeButton("添加第三方账户",()=>AddThirdPartyDialog(p,null),true);else launch=HomeButton("启动游戏",()=>{if(key==""){Notice("选择第三方账户","请先选择或添加一个第三方认证账户。");return;}PrepareNow(p,true,GameRoot,null,false,"","thirdparty",key);},true);}
            else {if(!Engine.LocalVersion(p)){launch=HomeButton("此版本不支持离线角色",()=>{},true);launch.IsEnabled=false;}else{string who="";try{who=Engine.LocalRoster.Read(Home).Choice(p.id);}catch{}if(who=="")launch=HomeButton("选择离线角色",()=>LocalPicker(p,true),true);else launch=HomeButton("启动游戏",()=>PrepareNow(p,true,GameRoot,null,false,"","offline"),true);}}
            launch.MinWidth=168;launch.MinHeight=44;launch.FontSize=15;launch.FontWeight=FontWeights.SemiBold;actions.Children.Add(launch);
            var pick=HomeButton("选择版本",VersionPickerDialog);pick.MinHeight=44;actions.Children.Add(pick);
        }
        string tipText=mode=="microsoft"&&Configured?(String.IsNullOrEmpty(saved)?"尚未选择微软账户；点击登录会打开微软设备授权。":"启动前在线核验微软权益。"):mode=="microsoft"?"微软登录尚未启用；可切换离线角色或第三方账户，或使用正版启动器接力。":mode=="thirdparty"?"第三方令牌需要有效且未过期；当前账户不可用时请重新添加或认证。":"离线角色仅用于允许离线进入的服务器，不验证账号归属。";
        var tip=HomeText(tipText,12,mode=="microsoft"&&!Configured?Palette.Warn():Palette.Subtle(),false,true);tip.Margin=new Thickness(0,0,0,2);hero.Children.Add(tip);
        focus.Children.Add(HomeCard(hero,new Thickness(24,15,24,13)));
        var quick=new StackPanel();quick.Children.Add(HomeText(I18n.T("版本管理"),15,Palette.Text(),true));var qh=HomeText(I18n.T("按用途进入当前版本的管理入口。"),12,Palette.Subtle(),false,true);qh.Margin=new Thickness(0,2,0,9);quick.Children.Add(qh);
        var tools=new WrapPanel();quick.Children.Add(tools);
        if(!p.archived){tools.Children.Add(HomeButton("管理存档",()=>{if(p.archived)return;WorldDialog(p);}));tools.Children.Add(HomeButton("管理模组",()=>{manageId=p.id;manageProTab="mods";RefreshShelf();}));tools.Children.Add(HomeButton("查看截图",()=>OpenInstanceFolder(p,"screenshots")));tools.Children.Add(HomeButton("打开版本目录",()=>OpenGame(p)));}
        else {var note=HomeText(I18n.T("已归档的版本仅可恢复或查看管理设置。"),12,Palette.Muted());quick.Children.Add(note);}
        focus.Children.Add(HomeCard(quick,new Thickness(22,16,22,10)));
    }
}
}
