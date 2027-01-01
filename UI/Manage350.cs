using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    void M350Title(Panel host,string title,string note){
        var t=HomeText(I18n.T(title),22,Palette.Text(),true,false);host.Children.Add(t);
        if(!String.IsNullOrEmpty(note)){var n=HomeText(I18n.T(note),13,Palette.Muted(),false,true);n.Margin=new Thickness(0,4,0,12);host.Children.Add(n);}
    }
    void M350Notice(Panel host){if(String.IsNullOrEmpty(manageProNotice))return;var n=HomeText(manageProNotice,13,manageProNotice.IndexOf(I18n.T("未处理"),StringComparison.Ordinal)>=0||manageProNotice.IndexOf(I18n.T("不可用"),StringComparison.Ordinal)>=0||manageProNotice.IndexOf(I18n.T("未保存"),StringComparison.Ordinal)>=0?Palette.Warn():Palette.Good(),true,true);n.Margin=new Thickness(2,0,2,10);host.Children.Add(n);}
    Border M350Info(string title,string note,string action,Action run,bool primary=false){
        var sp=new StackPanel();sp.Children.Add(HomeText(I18n.T(title),15,Palette.Text(),true,true));var n=HomeText(I18n.T(note),12,Palette.Muted(),false,true);n.Margin=new Thickness(0,4,0,9);sp.Children.Add(n);sp.Children.Add(DsButton(action,run,primary?"primary":"secondary"));return Card350(sp,new Thickness(16,13,16,13));
    }
    Border M350Action(string title,string note,string action,Action run){
        var sp=new StackPanel();sp.Children.Add(HomeText(I18n.T(title),14,Palette.Text(),true,false));var n=HomeText(I18n.T(note),12,Palette.Muted(),false,true);n.Margin=new Thickness(0,4,0,10);n.MinHeight=34;sp.Children.Add(n);var b=DsButton(action,run,"secondary");b.HorizontalAlignment=HorizontalAlignment.Left;sp.Children.Add(b);
        return Card350(sp,new Thickness(14,12,14,12));
    }
    void M350LoaderIntro(GameProfile p){
        DialogStart("选择模组加载器","此版本当前没有可用的模组加载器。切换加载器会改变游戏加载方式，现有模组、存档与设置可能需要一并适配；请先关闭游戏并备份重要存档。继续后，选择界面会优先提供兼容当前 Minecraft "+p.mc+" 的加载器。");
        DialogActions(ActionButton("取消",Dismiss),ActionButton("继续选择加载器",()=>{Dismiss();ConfigureNew(null,true,p,true);},true));
    }
    void M350ConfirmArchive(GameProfile p){
        if(p.archived){ChangeProfile(p,p.name,false);return;}
        DialogStart("归档当前版本？","归档只把版本移出开始页列表，不删除游戏目录、存档或模组。可随时从已归档列表恢复。");
        DialogActions(ActionButton("取消",Dismiss),ActionButton("归档版本",()=>{manageId=null;ChangeProfile(p,p.name,true);},true));
    }
    void RenderManagementPro(GameProfile p,Panel panel){
        if(manageProProfile!=p.id){manageProProfile=p.id;manageProTab="overview";manageProModQuery="";manageProNotice="";manageProSelected.Clear();}
        panel.Children.Clear();
        var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(184)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});panel.Children.Add(grid);
        var left=new StackPanel();
        var back=DsButton("返回开始页",()=>{manageId=null;manageProNotice="";RefreshShelf();},"link");back.HorizontalAlignment=HorizontalAlignment.Left;back.Margin=new Thickness(0,0,0,8);left.Children.Add(back);
        var name=HomeText(p.name,17,Palette.Text(),true,true);name.Margin=new Thickness(0,0,0,3);I18n.Raw(name);left.Children.Add(name);
        left.Children.Add(HomeText("Minecraft "+p.mc,12,Palette.Muted(),false,true));
        string load=p.Platform;if(String.IsNullOrWhiteSpace(load)||load=="other")load=I18n.T("无加载器");else if(load=="vanilla")load=I18n.T("原版");
        var lm=HomeText(load,12,Palette.Subtle(),false,true);lm.Margin=new Thickness(0,0,0,14);left.Children.Add(lm);
        Add(left,HomeText(I18n.T("版本管理"),11,Palette.Subtle(),true,false));
        var catSpacer=new Border{Height=4};left.Children.Add(catSpacer);
        foreach(var pair in new[]{new[]{"overview","概览"},new[]{"launch","启动设置"},new[]{"mods","模组"},new[]{"export","导出"},new[]{"data","版本数据"}}){
            string key=pair[0];left.Children.Add(Nav350(pair[1],()=>{manageProTab=key;manageProNotice="";RefreshShelf();},manageProTab==key));
        }
        var leftCard=Card350(left,new Thickness(12,14,12,12),true);leftCard.Margin=new Thickness(0,0,0,0);Grid.SetColumn(leftCard,0);grid.Children.Add(leftCard);
        var right=new StackPanel();Grid.SetColumn(right,1);right.Margin=new Thickness(18,0,0,0);grid.Children.Add(right);
        if(manageProTab=="overview")M350Overview(p,right);
        else if(manageProTab=="launch")M350Launch(p,right);
        else if(manageProTab=="mods")M350Mods(p,right);
        else if(manageProTab=="export")M350Export(p,right);
        else M350Data(p,right);
    }
    void M350Overview(GameProfile p,Panel host){
        M350Title(host,"概览","当前版本的身份、状态与常用入口。");
        var head=new StackPanel();
        var row=new DockPanel{LastChildFill=true};
        var tile=ProfileTile(p,62);tile.Margin=new Thickness(0,0,14,0);DockPanel.SetDock(tile,Dock.Left);row.Children.Add(tile);
        var statusText=p.archived?"已归档":p.serverId!=null?"由服务器清单管理":p.Mods?"已启用模组加载器":"原版版本";
        Brush sf=p.archived?Palette.Muted():p.serverId!=null?Palette.Info():p.Mods?Palette.Good():Palette.Info();Brush sb=p.archived?Palette.CardAlt():p.serverId!=null?Palette.InfoSoft():p.Mods?Palette.GoodSoft():Palette.InfoSoft();
        var texts=new StackPanel();var nm=HomeText(p.name,20,Palette.Text(),true,true);I18n.Raw(nm);texts.Children.Add(nm);
        var line=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,5,0,0)};line.Children.Add(StatusPill(statusText,sf,sb));var meta=HomeText(p.Label,12,Palette.Muted(),false,true);meta.Margin=new Thickness(9,0,0,0);meta.VerticalAlignment=VerticalAlignment.Center;line.Children.Add(meta);texts.Children.Add(line);
        row.Children.Add(texts);head.Children.Add(row);
        string folder="";try{folder=Library.Folder(GameRoot,p.id);}catch{}
        if(!String.IsNullOrWhiteSpace(p.memo)){var memo=HomeText(p.memo,13,Palette.Muted(),false,true);I18n.Raw(memo);memo.Margin=new Thickness(0,10,0,0);head.Children.Add(memo);}
        var info=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,11,0,0)};info.Children.Add(HomeText(I18n.T("分类")+"："+(String.IsNullOrWhiteSpace(p.category)?I18n.T("未分类"):p.category),12,Palette.Muted(),false,true));var fav=HomeText("   ·   "+I18n.T("收藏")+"："+(p.favorite?I18n.T("是"):I18n.T("否")),12,Palette.Muted(),false,true);info.Children.Add(fav);head.Children.Add(info);
        host.Children.Add(Card350(head,new Thickness(18,16,18,16)));
        var common=new StackPanel();SectionLabel(common,"常用入口",2);var g=new UniformGrid{Columns=2};
        g.Children.Add(M350Action("管理存档","备份、导出、恢复或导入此版本的单人世界。","管理存档",()=>WorldDialog(p)));
        g.Children.Add(M350Action("管理模组","查看并整理当前加载器下的模组与前置条件。","管理模组",()=>{manageProTab="mods";manageProNotice="";RefreshShelf();}));
        g.Children.Add(M350Action("查看截图","打开此版本的 screenshots 文件夹。","查看截图",()=>OpenInstanceFolder(p,"screenshots")));
        g.Children.Add(M350Action("打开版本目录","打开此版本独立的游戏目录，数据与存档位于其中。","打开版本目录",()=>OpenInstanceFolder(p,"")));
        common.Children.Add(g);host.Children.Add(Card350(common,new Thickness(16,12,16,4)));
        var sec=new StackPanel();SectionLabel(sec,"版本信息",2);
        var btns=new WrapPanel();sec.Children.Add(btns);btns.Children.Add(HomeButton("编辑名称、描述、图标与分类",()=>EditIdentity(p)));btns.Children.Add(HomeButton("复制目录路径",()=>{try{if(folder!=""){Clipboard.SetText(folder);shelfReport=I18n.T("已复制版本目录路径");RefreshShelf();}}catch{}}));
        var path=HomeText("版本目录  ·  "+folder,12,Palette.Subtle(),false,true);path.Margin=new Thickness(0,4,0,6);sec.Children.Add(path);host.Children.Add(Card350(sec,new Thickness(16,12,16,8)));
    }
    void M350Launch(GameProfile p,Panel host){
        M350Title(host,"启动设置","仅作用于当前版本；不修改全局默认与其他版本。");
        M350Notice(host);
        int major=Engine.MajorFor(p.mc);var res=Engine.ResolveJava(GameRoot,p,prefs.defaultJava??"");
        var summary=new StackPanel();summary.Children.Add(HomeText(I18n.T("当前生效"),12,Palette.Subtle(),true,false));
        var je=HomeText(I18n.T("Java")+"："+JavaSummaryPro(p),13,res.Ready?Palette.Good():res.Pending?Palette.Muted():Palette.Bad(),res.Ready,true);je.Margin=new Thickness(0,5,0,4);summary.Children.Add(je);
        summary.Children.Add(HomeText(I18n.T("内存")+"："+MemorySummary(p),13,Palette.Text(),false,true));summary.Children.Add(HomeText(I18n.T("仅当前版本")+"：此页保存的设置不会回写全局默认。",12,Palette.Muted(),false,true));host.Children.Add(Card350(summary,new Thickness(16,12,16,12),true));
        var jp=new StackPanel();jp.Children.Add(HomeText(I18n.T("Java 运行环境"),15,Palette.Text(),true,false));var jd=HomeText(I18n.T("需要 Java ")+major+(" x64。当前实际环境：")+JavaSummaryPro(p),12,Palette.Muted(),false,true);jd.Margin=new Thickness(0,4,0,2);jp.Children.Add(jd);
        string globalJava=prefs.defaultJava??"";var gd=HomeText(I18n.T("全局默认：")+(globalJava.Length==0?I18n.T("自动选择（按版本）"):globalJava),12,Palette.Subtle(),false,true);gd.Margin=new Thickness(0,0,0,8);jp.Children.Add(gd);
        if(!res.Ready&&!res.Pending)jp.Children.Add(HomeText(I18n.T("当前 Java 缺失或不兼容，启动前会被拒绝；请重新选择，或改为跟随全局/自动选择。"),12,Palette.Warn(),false,true));
        string jm=p.ResolvedJavaMode;var jrow=new WrapPanel();jp.Children.Add(jrow);
        jrow.Children.Add(ChoiceChip("跟随全局",jm=="inherit",()=>{if(p.ResolvedJavaMode=="inherit")return;var c=p.Clone();Engine.SetJavaMode(c,"inherit");SaveInstanceChange(p,c,"已改为跟随全局默认 Java。");}));
        jrow.Children.Add(ChoiceChip("自动选择",jm=="auto",()=>{if(p.ResolvedJavaMode=="auto")return;var c=p.Clone();Engine.SetJavaMode(c,"auto");SaveInstanceChange(p,c,"已改为自动选择适合此版本的 Java。");}));
        var jc=new Border{Background=Palette.CardAlt(),BorderBrush=Palette.Border(),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Padding=new Thickness(12,10,12,8),Margin=new Thickness(0,4,0,0),Visibility=jm=="custom"?Visibility.Visible:Visibility.Collapsed};
        var jcs=new StackPanel();jc.Child=jcs;jcs.Children.Add(HomeText(I18n.T("自定义 Java"),12,Palette.Text(),true,false));var jpath=HomeText(String.IsNullOrEmpty(p.java)?I18n.T("尚未选择 javaw.exe"):p.java,12,Palette.Muted(),false,true);jpath.Margin=new Thickness(0,3,0,7);jcs.Children.Add(jpath);var jpick=DsButton("浏览 javaw.exe",()=>{var pick=new Microsoft.Win32.OpenFileDialog{CheckFileExists=true,Filter="Java · bin 下的 javaw.exe|javaw.exe"};if(pick.ShowDialog(this)!=true)return;try{var c=p.Clone();Engine.SelectJava(c,pick.FileName);SaveInstanceChange(p,c,"已指定当前版本的 Java；启动前会再次核验版本与文件。");}catch(Exception e){Notice("Java 不可用",FriendlyConfigError(e));}},"secondary");jpick.HorizontalAlignment=HorizontalAlignment.Left;jcs.Children.Add(jpick);jp.Children.Add(jc);
        jrow.Children.Add(ChoiceChip("自定义",jm=="custom",()=>{jc.Visibility=Visibility.Visible;}));
        host.Children.Add(Card350(jp,new Thickness(18,15,18,12)));
        int totalMb,availMb;Engine.MemoryInfo(out totalMb,out availMb);int usedMb=Math.Max(0,totalMb-availMb);
        var mp=new StackPanel();mp.Children.Add(HomeText(I18n.T("游戏内存"),15,Palette.Text(),true,false));var md=HomeText(I18n.T("当前")+"："+MemorySummary(p)+I18n.T("。系统物理内存")+"："+I18n.T("总计")+" "+totalMb+" MiB  ·  "+I18n.T("已用")+" "+usedMb+" MiB  ·  "+I18n.T("可用")+" "+availMb+" MiB。",12,Palette.Muted(),false,true);md.Margin=new Thickness(0,4,0,7);mp.Children.Add(md);
        bool memAuto=p.memoryAuto;bool memFollow=!p.memoryAuto&&p.heapMiB==0;bool memCustom=!p.memoryAuto&&p.heapMiB>0;
        var mrow=new WrapPanel();mp.Children.Add(mrow);
        mrow.Children.Add(ChoiceChip("跟随全局",memFollow,()=>{if(!memAuto&&p.heapMiB==0)return;var c=p.Clone();c.memoryAuto=false;c.heapMiB=0;SaveInstanceChange(p,c,"内存已改为跟随全局。");}));
        mrow.Children.Add(ChoiceChip("自动分配",memAuto,()=>{if(p.memoryAuto)return;var c=p.Clone();c.memoryAuto=true;SaveInstanceChange(p,c,"内存已改为自动分配。");}));
        int initial=p.memoryAuto?Engine.AutoHeapMb():p.heapMiB>0?p.heapMiB:(prefs.defaultHeapMiB>0?prefs.defaultHeapMiB:3072);if(initial<1024)initial=1024;if(initial>32768)initial=32768;
        var mc=new Border{Background=Palette.CardAlt(),BorderBrush=Palette.Border(),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Padding=new Thickness(12,10,12,8),Margin=new Thickness(0,4,0,0),Visibility=memCustom?Visibility.Visible:Visibility.Collapsed};
        var ms=new StackPanel();mc.Child=ms;ms.Children.Add(HomeText(I18n.T("自定义内存上限")+" · MiB   ("+I18n.T("范围")+" 1024–32768)",12,Palette.Text(),true,false));
        var ram=ProField(initial.ToString(),6);ram.Width=100;ram.VerticalAlignment=VerticalAlignment.Center;var slider=new Slider{Minimum=1024,Maximum=32768,Value=initial,TickFrequency=512,IsSnapToTickEnabled=false,Width=290,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,12,0),Foreground=Palette.Accent(),Background=Palette.CardAlt()};
        var ramLine=new WrapPanel{Margin=new Thickness(0,6,0,0)};var rl=HomeText(I18n.T("上限（MiB）"),12,Palette.Muted(),false,false);rl.VerticalAlignment=VerticalAlignment.Center;rl.Margin=new Thickness(0,0,8,0);ramLine.Children.Add(rl);ramLine.Children.Add(ram);ramLine.Children.Add(slider);ms.Children.Add(ramLine);
        var ramHint=HomeText("",12,Palette.Muted(),false,true);ramHint.Margin=new Thickness(0,6,0,4);ms.Children.Add(ramHint);
        bool syncing=false;Action checkMemory=null;
        checkMemory=()=>{int n;if(!int.TryParse(ram.Text.Trim(),out n)||n<1024||n>32768){ramHint.Text=I18n.T("请输入 1024 到 32768 MiB 之间的整数。");ramHint.Foreground=Palette.Bad();return;}if(n<2048){ramHint.Text=I18n.T("分配偏低，大型整合包可能内存不足或频繁卡顿。");ramHint.Foreground=Palette.Warn();}else if(totalMb>0&&n>totalMb){ramHint.Text=I18n.T("高于系统物理内存，可能启动失败或使系统严重变慢。");ramHint.Foreground=Palette.Bad();}else if(availMb>0&&n>availMb){ramHint.Text=I18n.T("高于当前可用内存，请关闭其他程序或使用虚拟内存。");ramHint.Foreground=Palette.Warn();}else if(totalMb>0&&n>totalMb*4/5){ramHint.Text=I18n.T("接近系统物理内存上限，请为系统保留足够空间。");ramHint.Foreground=Palette.Warn();}else{ramHint.Text=I18n.T("数值处于当前可用范围内。");ramHint.Foreground=Palette.Good();}};
        slider.ValueChanged+=(s,e)=>{if(syncing)return;syncing=true;ram.Text=((int)Math.Round(slider.Value)).ToString();syncing=false;checkMemory();};ram.TextChanged+=(s,e)=>{if(syncing)return;int n;if(int.TryParse(ram.Text.Trim(),out n)&&n>=1024&&n<=32768){syncing=true;slider.Value=n;syncing=false;}checkMemory();};checkMemory();
        var applyRam=HomeButton("保存自定义内存",()=>{int n;if(!int.TryParse(ram.Text.Trim(),out n)||n<1024||n>32768){Notice("内存数值无效","请输入 1024 到 32768 MiB 之间的整数。");return;}var c=p.Clone();c.memoryAuto=false;c.heapMiB=n;SaveInstanceChange(p,c,"已保存当前版本的自定义内存。");},true);applyRam.Margin=new Thickness(0,4,0,4);ms.Children.Add(applyRam);
        ms.Children.Add(HomeText(I18n.T("给系统与其他程序保留足够内存；值过高可能导致启动失败。"),12,Palette.Warn(),false,true));mp.Children.Add(mc);
        mrow.Children.Add(ChoiceChip("自定义",memCustom,()=>{mc.Visibility=Visibility.Visible;}));
        host.Children.Add(Card350(mp,new Thickness(18,15,18,12)));
        var serverPanel=new StackPanel();serverPanel.Children.Add(HomeText(I18n.T("默认登录方式与自动进入服务器"),15,Palette.Text(),true,false));var sd=HomeText(I18n.T("默认登录方式决定此版本启动时优先采用的账户类型，可随时在个人空间切换。自动进入仅支持 Minecraft 1.20 及以上版本。"),12,Palette.Muted(),false,true);sd.Margin=new Thickness(0,4,0,8);serverPanel.Children.Add(sd);
        string[] loginKeys={"","microsoft","thirdparty","offline"};int loginSelected=Math.Max(0,Array.IndexOf(loginKeys,InstanceLoginOverride(p)));
        var loginCombo=ProCombo(new[]{"跟随全局","微软账户","第三方账户","离线角色"},loginSelected,i=>{if(!SaveInstanceLoginMode(p,loginKeys[i]))return;manageProNotice="已保存此版本的默认登录方式："+I18n.T(loginKeys[i]==""?"跟随全局":i==1?"微软账户":i==2?"第三方账户":"离线角色")+"。";Dispatcher.BeginInvoke(new Action(()=>RefreshShelf()));});
        serverPanel.Children.Add(ProLine("此版本的登录方式",loginCombo));bool quickSupported=Engine.QuickPlaySupported(p.mc);
        var autoJoinOn=new CheckBox{Content=I18n.T("启动后自动进入服务器"),IsChecked=!String.IsNullOrEmpty(p.autoJoinServer),IsEnabled=quickSupported,Foreground=Palette.Text(),Margin=new Thickness(0,5,0,5)};serverPanel.Children.Add(autoJoinOn);
        var joinBox=ProField(p.autoJoinServer??"",260);joinBox.Width=330;joinBox.HorizontalAlignment=HorizontalAlignment.Left;serverPanel.Children.Add(ProLine("服务器地址（host 或 host:port）",joinBox));
        var qh=HomeText(quickSupported?I18n.T("启动完成后直接连接填写的服务器；地址留空或取消勾选则不自动进入。"):I18n.T("当前版本低于 Minecraft 1.20，不支持自动进入服务器。"),12,quickSupported?Palette.Muted():Palette.Warn(),false,true);serverPanel.Children.Add(qh);
        var saveServer=HomeButton("保存服务器设置",()=>{try{string address=(joinBox.Text??"").Trim();bool join=autoJoinOn.IsChecked==true;if(join&&!quickSupported)throw new InvalidDataException("当前版本不支持自动进入服务器，需要 Minecraft 1.20 或更新版本。");if(join&&address.Length==0)throw new InvalidDataException("勾选自动进入后，请填写服务器域名、IP 或带端口的地址。");if(address.Length>0)Engine.Server(address);var c=p.Clone();c.autoJoinServer=join?address:"";SaveInstanceChange(p,c,join?"已保存：启动后自动进入 "+address+"。":"已保存：启动后不自动进入服务器。");}catch(Exception e){Notice("服务器设置不可用",FriendlyConfigError(e));}},true);saveServer.Margin=new Thickness(0,8,0,2);serverPanel.Children.Add(saveServer);host.Children.Add(Card350(serverPanel,new Thickness(18,15,18,12)));
        var adv=new StackPanel();adv.Children.Add(HomeText(I18n.T("版本隔离始终启用：每个版本使用独立的 game 目录，共享资源与运行时不会改变其他版本。"),12,Palette.Muted(),false,true));
        var titleField=ProField(p.windowTitle??"",64);titleField.Width=420;titleField.HorizontalAlignment=HorizontalAlignment.Left;adv.Children.Add(ProLine("游戏窗口标题（自定义信息）",titleField));adv.Children.Add(HomeText(I18n.T("留空使用游戏默认标题；填写后，游戏窗口标题会被替换为这段文字。"),12,Palette.Subtle(),false,true));
        var ww=ProField(p.windowWidth>0?p.windowWidth.ToString():"",5);var wh=ProField(p.windowHeight>0?p.windowHeight.ToString():"",5);var sizeLine=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,8,0,6)};var w1=HomeText("宽度",12,Palette.Muted(),false,false);w1.VerticalAlignment=VerticalAlignment.Center;w1.Margin=new Thickness(0,0,8,0);sizeLine.Children.Add(w1);ww.Width=85;sizeLine.Children.Add(ww);var w2=HomeText("高度",12,Palette.Muted(),false,false);w2.VerticalAlignment=VerticalAlignment.Center;w2.Margin=new Thickness(12,0,8,0);sizeLine.Children.Add(w2);wh.Width=85;sizeLine.Children.Add(wh);adv.Children.Add(sizeLine);
        var full=new CheckBox{Content=I18n.T("全屏启动"),IsChecked=p.fullscreen,Foreground=Palette.Text(),Margin=new Thickness(0,3,0,8)};adv.Children.Add(full);var gameArgs=ProField(p.gameArgs??"",2000);gameArgs.AcceptsReturn=true;gameArgs.TextWrapping=TextWrapping.Wrap;gameArgs.Height=56;var jvmArgs=ProField(p.jvmArgs??"",2000);jvmArgs.AcceptsReturn=true;jvmArgs.TextWrapping=TextWrapping.Wrap;jvmArgs.Height=56;adv.Children.Add(ProLine("额外游戏参数（留空沿用全局默认）",gameArgs));adv.Children.Add(ProLine("额外 JVM 参数（留空沿用全局默认）",jvmArgs));
        var wb=new WrapPanel();adv.Children.Add(wb);wb.Children.Add(HomeButton("保存当前版本高级选项",()=>{try{string ws=ww.Text.Trim(),hs=wh.Text.Trim();int width=0,height=0;if(!(ws.Length==0&&hs.Length==0)&&(!int.TryParse(ws,out width)||!int.TryParse(hs,out height)))throw new InvalidDataException("窗口宽高需同时留空，或填写 320–7680 × 240–4320 之间的整数。");Engine.ValidateLaunchOptions(jvmArgs.Text,gameArgs.Text,width,height);string title=(titleField.Text??"").Trim();if(title.Length>64||title.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))throw new InvalidDataException("窗口标题最多 64 个可见字符。");var nc=p.Clone();nc.windowTitle=title;nc.jvmArgs=jvmArgs.Text.Trim();nc.gameArgs=gameArgs.Text.Trim();nc.windowWidth=width;nc.windowHeight=height;nc.fullscreen=full.IsChecked==true;SaveInstanceChange(p,nc,"已保存当前版本的窗口标题、显示与启动参数。");}catch(Exception e){Notice("启动参数不可用",FriendlyConfigError(e));}},true));wb.Children.Add(HomeButton("JVM 模板与完整选项",()=>RuntimeOptions(p)));
        var advanced=new Expander{Header=HomeText(I18n.T("高级选项 · 窗口标题、显示与启动参数"),14,Palette.Text(),true,false),IsExpanded=false,Foreground=Palette.Text(),BorderBrush=Palette.Border(),BorderThickness=new Thickness(1),Padding=new Thickness(0)};advanced.Content=new Border{Background=Palette.Card(),Padding=new Thickness(16,12,16,4),Child=adv};advanced.Margin=new Thickness(0,0,0,12);host.Children.Add(advanced);
    }
    void M350Mods(GameProfile p,Panel host){
        M350Title(host,"模组","模组、加载器与前置条件均按当前版本核对。");
        if(!p.Mods){var sp=new StackPanel();sp.Children.Add(HomeText(I18n.T("此版本没有可用的模组加载器"),16,Palette.Text(),true,true));var n=HomeText(I18n.T("当前仅按原版方式启动，无法加载或检查模组。模组需要先选择与 Minecraft ")+p.mc+I18n.T(" 兼容的加载器；切换加载器可能影响现有存档与内容，请先备份。"),13,Palette.Muted(),false,true);n.Margin=new Thickness(0,5,0,12);sp.Children.Add(n);sp.Children.Add(DsButton("选择加载器",()=>M350LoaderIntro(p),"primary"));host.Children.Add(Card350(sp,new Thickness(18,16,18,16)));return;}
        var ctx=new StackPanel();ctx.Children.Add(HomeText(I18n.T("目标版本")+"  ·  "+p.name,13,Palette.Text(),true,true));ctx.Children.Add(HomeText("Minecraft "+p.mc+"  ·  "+p.Platform,12,Palette.Muted(),false,true));ctx.Margin=new Thickness(0,0,0,2);
        if(p.serverId!=null)ctx.Children.Add(HomeText(I18n.T("此版本由服务器清单管理：带锁定标记的项目需在对应服务器中调整。"),12,Palette.Info(),false,true));host.Children.Add(Card350(ctx,new Thickness(16,12,16,12),true));
        ManagementModsPro(p,host);
    }
    void M350Export(GameProfile p,Panel host){
        M350Title(host,"导出","另存副本只生成独立的新版本；不会上传或同步到其他位置。");
        var sp=new StackPanel();sp.Children.Add(HomeText(I18n.T("另存版本副本"),16,Palette.Text(),true,false));var d=HomeText(I18n.T("只复制所选版本的导入记录文件、可选单人存档与常用游戏设置。保存位置由下一步选择；服务器绑定、账号令牌与运行时不随副本复制。空白版本可另存为空白副本。"),13,Palette.Muted(),false,true);d.Margin=new Thickness(0,5,0,10);sp.Children.Add(d);
        var missed=new WrapPanel();sp.Children.Add(missed);var exportBtn=DsButton("另存版本副本…",()=>CopyInstance(p),"primary");missed.Children.Add(exportBtn);var back=DsButton("返回概览",()=>{manageProTab="overview";RefreshShelf();},"secondary");back.Margin=new Thickness(8,0,0,0);missed.Children.Add(back);host.Children.Add(Card350(sp,new Thickness(18,16,18,16)));
        var note=new StackPanel();note.Children.Add(HomeText(I18n.T("副本预览"),13,Palette.Text(),true,false));var nt=HomeText(I18n.T("点击“另存版本副本…”后会先列出实际可复制的文件。若版本没有可复制的文件，预览会明确提示为空，可选择新建空白版本副本或返回。"),12,Palette.Muted(),false,true);nt.Margin=new Thickness(0,4,0,0);note.Children.Add(nt);host.Children.Add(Card350(note,new Thickness(16,12,16,12),true));
    }
    void M350Data(GameProfile p,Panel host){
        M350Title(host,"版本数据","以下操作只影响当前版本；文件维护前请关闭游戏并保留备份。");M350Notice(host);
        var viewSp=new StackPanel();SectionLabel(viewSp,"查看与定位",2);var viewBar=new WrapPanel();viewSp.Children.Add(viewBar);
        viewBar.Children.Add(HomeButton("打开版本目录",()=>OpenInstanceFolder(p,"")));viewBar.Children.Add(HomeButton("存档与备份",()=>WorldDialog(p)));viewBar.Children.Add(HomeButton("日志与诊断",()=>DiagnosticsDialog(p)));viewBar.Children.Add(HomeButton("配置与设置文件",()=>EditSettings(p)));viewBar.Children.Add(HomeButton("查看截图",()=>OpenInstanceFolder(p,"screenshots")));viewBar.Children.Add(HomeButton("内容中心",()=>ContentCenter(p)));host.Children.Add(Card350(viewSp,new Thickness(16,12,16,6)));
        var mainSp=new StackPanel();SectionLabel(mainSp,"核对与维护",2);var mainBar=new WrapPanel();mainSp.Children.Add(mainBar);
        mainBar.Children.Add(HomeButton("核对与修复",()=>PrepareProfile(p,false),true));mainBar.Children.Add(HomeButton("复用本机资源",LocalAssets));if(p.packProof!=null)mainBar.Children.Add(HomeButton("核对原包",()=>ComparePack(p)));mainBar.Children.Add(HomeButton("正版启动器接力",()=>Relay(p)));mainBar.Children.Add(HomeButton("离线角色",()=>LocalPicker(p,false)));host.Children.Add(Card350(mainSp,new Thickness(16,12,16,6)));
        var dangerSp=new StackPanel();SectionLabel(dangerSp,"归档",2);var dg=HomeText(p.archived?I18n.T("恢复后版本会重新出现在开始页，原文件保持不变。"):I18n.T("归档会把版本移出开始页列表，不删除游戏目录、存档或模组。"),12,Palette.Muted(),false,true);dg.Margin=new Thickness(0,0,0,8);dangerSp.Children.Add(dg);var archiveBtn=DsButton(p.archived?"恢复版本":"归档版本",()=>M350ConfirmArchive(p),p.archived?"primary":"danger");archiveBtn.HorizontalAlignment=HorizontalAlignment.Left;dangerSp.Children.Add(archiveBtn);host.Children.Add(Card350(dangerSp,new Thickness(16,12,16,12),true));
    }
}
}
