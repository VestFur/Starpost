using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    string downloadMode350="online";
    void SetDownloadMode350(string mode){downloadMode350=mode;DownloadPagePro();}
    void ImportServerJson350(){
        var pick=new Microsoft.Win32.OpenFileDialog{Title=I18n.IsEnglish?"Import local server manifest":"导入本地服务器清单 JSON",Filter=I18n.IsEnglish?"Server manifest JSON|*.json":"服务器清单 JSON|*.json",CheckFileExists=true};
        if(pick.ShowDialog(this)==true)ImportStation(pick.FileName);
    }
    void OpenLocalMods350(){
        DialogStart("导入本机模组","本机模组需要添加到已选版本。请先在版本管理中选择版本，再在「模组 → 添加本机文件」里选择 JAR；文件会复制到该版本的独立目录，原文件保留。");
        DialogActions(ActionButton("取消",Dismiss),ActionButton("前往版本管理",()=>{Dismiss();Navigate(7);},true));
    }
    void DownloadPagePro(){
        BeginPage("下载","在线发现资源，或导入本机文件；先确定目标版本，再核对内容与来源。");
        var modes=new WrapPanel{Margin=new Thickness(0,0,0,8)};Body.Children.Add(modes);
        modes.Children.Add(ChoiceChip("在线发现",downloadMode350=="online",()=>SetDownloadMode350("online")));
        modes.Children.Add(ChoiceChip("本地导入",downloadMode350=="local",()=>SetDownloadMode350("local")));
        if(downloadMode350=="local"){
            var pack=new StackPanel();pack.Children.Add(HomeText(I18n.T("导入整合包、版本目录或模组文件"),16,Palette.Text(),true));var pd=HomeText(I18n.T("核对版本、加载器与文件清单后再确认；仅复制受支持内容，保留原文件。整合包与模组可能包含可执行代码，请确认来源可信。"),13,Palette.Muted(),false,true);pd.Margin=new Thickness(0,5,0,10);pack.Children.Add(pd);pack.Children.Add(DsButton("选择本机文件或目录",()=>ImportGame(),"primary"));Body.Children.Add(Card350(pack));
            var mods=new StackPanel();mods.Children.Add(HomeText(I18n.T("向已有版本添加本机模组"),16,Palette.Text(),true));var md=HomeText(I18n.T("先确定目标版本与加载器，再把 JAR 添加到该版本；不会写入其他版本，也不会覆盖手动文件。"),13,Palette.Muted(),false,true);md.Margin=new Thickness(0,5,0,10);mods.Children.Add(md);mods.Children.Add(DsButton("说明与前往版本管理",()=>OpenLocalMods350(),"secondary"));Body.Children.Add(Card350(mods));
            var json=new StackPanel();json.Children.Add(HomeText(I18n.T("导入本地服务器清单 JSON"),16,Palette.Text(),true));var jd=HomeText(I18n.T("只读取服务器地址与清单条目并加入「多人联机」的服务器列表；不会立即下载模组或改动任何版本。之后可在服务器详情中预览更新与调整。"),13,Palette.Muted(),false,true);jd.Margin=new Thickness(0,5,0,10);json.Children.Add(jd);json.Children.Add(DsButton("选择清单 JSON",()=>ImportServerJson350(),"primary"));Body.Children.Add(Card350(json));
            var note=HomeText(I18n.T("整合包导入与服务器清单导入用途不同：前者建立或更新版本内容，后者管理服务器条目与同步来源。"),12,Palette.Subtle(),false,true);Body.Children.Add(note);return;
        }
        if(downloadSection!="game"&&downloadSection!="pack"&&downloadSection!="mod")downloadSection="game";
        var secs=new WrapPanel{Margin=new Thickness(0,0,0,10)};Body.Children.Add(secs);
        secs.Children.Add(ChoiceChip("游戏与加载器",downloadSection=="game",()=>{downloadSection="game";DownloadPagePro();}));
        secs.Children.Add(ChoiceChip("整合包",downloadSection=="pack",()=>{downloadSection="pack";DownloadPagePro();}));
        secs.Children.Add(ChoiceChip("模组",downloadSection=="mod",()=>{downloadSection="mod";DownloadPagePro();}));
        if(downloadSection=="game"){
            var card=new StackPanel();card.Children.Add(HomeText(I18n.T("目标：新建一个独立版本"),12,Palette.AccentText(),true));var h=HomeText(I18n.T("原版游戏与加载器"),20,Palette.Text(),true);h.Margin=new Thickness(0,3,0,4);card.Children.Add(h);card.Children.Add(HomeText(I18n.T("先选游戏版本，再决定 Fabric、Forge、NeoForge 或 Quilt；只显示当前版本可核对的加载器与版本。创建前不自动下载文件。"),13,Palette.Muted(),false,true));var act=new WrapPanel{Margin=new Thickness(0,12,0,0)};act.Children.Add(DsButton("选择版本并新建",()=>NewGame(false),"primary"));card.Children.Add(act);Body.Children.Add(Card350(card));
            var info=new StackPanel();info.Children.Add(HomeText(I18n.T("版本目录与创建"),14,Palette.Text(),true));var i=HomeText(I18n.T("列表来自 Mojang 与加载器元数据，包含正式版、预览版、远古版本和愚人节版本；不可用项会说明原因。本地导入已有文件请切换到「本地导入」。"),13,Palette.Muted(),false,true);i.Margin=new Thickness(0,4,0,0);info.Children.Add(i);Body.Children.Add(Card350(info,new Thickness(16,13,16,13),true));return;
        }
        if(downloadSection=="pack"){
            var target=new StackPanel();target.Children.Add(HomeText(I18n.T("目标：新建独立整合包版本"),12,Palette.AccentText(),true));var th=HomeText(I18n.T("先筛选版本与加载器，再选择要查看的整合包"),15,Palette.Text(),true);th.Margin=new Thickness(0,3,0,3);target.Children.Add(th);target.Children.Add(HomeText(I18n.T("筛选条件位于结果列表上方；下方只展示当前查询的结果。下载前会核对版本、加载器、来源与文件摘要。"),13,Palette.Muted(),false,true));Body.Children.Add(Card350(target,new Thickness(16,12,16,12),true));
            RenderPackBrowser(Body);return;
        }
        var mod=new StackPanel();mod.Children.Add(HomeText(I18n.T("目标：选择已安装的版本"),12,Palette.AccentText(),true));var mh=HomeText(I18n.T("为指定版本浏览并添加模组"),20,Palette.Text(),true);mh.Margin=new Thickness(0,3,0,4);mod.Children.Add(mh);mod.Children.Add(HomeText(I18n.T("结果按目标版本的 Minecraft 版本与加载器筛选。尚无合适版本时，可先新建带加载器的版本；下载前会列出前置、冲突与文件摘要。"),13,Palette.Muted(),false,true));var acts=new WrapPanel{Margin=new Thickness(0,12,0,0)};var choose=DsButton("选择目标版本并浏览",()=>ChooseModTarget(),"primary");acts.Children.Add(choose);var create=DsButton("新建带加载器的版本",()=>NewGame(true),"secondary");create.Margin=new Thickness(8,0,0,0);acts.Children.Add(create);mod.Children.Add(acts);Body.Children.Add(Card350(mod));return;
    }
}
}