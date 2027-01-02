using System.Linq;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    string downloadMode350="online";
    void SetDownloadMode350(string mode){downloadMode350=mode;if(mode!="local"&&downloadSection=="local")downloadSection="game";DownloadPagePro();}
    void ImportServerJson350(){
        var pick=new Microsoft.Win32.OpenFileDialog{Title=I18n.IsEnglish?"Import local server manifest":"导入本地服务器清单 JSON",Filter=I18n.IsEnglish?"Server manifest JSON|*.json":"服务器清单 JSON|*.json",CheckFileExists=true};
        if(pick.ShowDialog(this)==true)ImportStation(pick.FileName);
    }
    void OpenLocalMods350(){
        var p=visibleProfile;
        Navigate(7);
        if(p==null||p.archived||Running(p))return;
        OpenManagement(p,"mods");
        if(p.Mods)OpenTool(p,"localMod");
    }
    void DownloadPagePro(){
        taskCenterHost=null;taskSideButton=null;
        string section=downloadMode350=="local"?"local":downloadSection;
        string[] keys={"game","pack","mod","packs","shaders","local","options","tasks"};
        string[] names={L("游戏版本","Game versions"),L("整合包","Modpacks"),L("模组","Mods"),KindName("packs"),KindName("shaders"),L("本地导入","Local import"),L("下载偏好","Options"),L("任务","Tasks")};
        string pageTitle=section=="tasks"?L("任务中心","Task center"):names[Math.Max(0,Array.IndexOf(keys,section))];
        BeginPage(pageTitle,"");
        BeginSide(L("下载","Downloads"));
        Choices("catalog",keys,names,section,k=>{downloadMode350=k=="local"?"local":"online";downloadSection=k;DownloadPagePro();});
        if(section=="tasks"){
            taskSideButton=FindSideButton("catalog.tasks");
            taskCenterHost=new StackPanel();Add(Body,taskCenterHost);
            FillTaskCenter(taskCenterHost);UpdateTaskSideBadge();
            return;
        }
        if(section=="game"){Catalog360();return;}
        if(section=="options"){
            settingsHost=Body;settingsNoticeBlock=HomeText("",13,Palette.Muted());Add(Body,settingsNoticeBlock);RenderDownloadSettings();return;
        }
        if(section=="packs"||section=="shaders"){
            int bad;
            foreach(var p in Library.List(GameRoot,out bad).Where(x=>!x.archived)){
                var target=p;
                var open=Act("download."+target.id,L("内容中心","Browse"),()=>{Navigate(7);OpenManagement(target,section);if(manageId==target.id)OpenTool(target,section);},"secondary");
                open.IsEnabled=!Running(p);
                Setting(Body,p.name,p.Label,open);
            }
            if(Body.Children.Count==0)Add(Body,Act("dl.new",L("新建版本","New version"),()=>NewGame(false),"primary"));
            return;
        }
        if(downloadMode350=="local"){
            var pack=new StackPanel();pack.Children.Add(HomeText(I18n.T("导入整合包、版本目录或模组文件"),16,Palette.Text(),true));var pd=HomeText(I18n.T("核对版本、加载器与文件清单后再确认；仅复制受支持内容，保留原文件。整合包与模组可能包含可执行代码，请确认来源可信。"),13,Palette.Muted(),false,true);pd.Margin=new Thickness(0,5,0,10);pack.Children.Add(pd);pack.Children.Add(DsButton("选择本机文件或目录",()=>ImportGame(),"primary"));Body.Children.Add(Card350(pack));
            var mods=new StackPanel();mods.Children.Add(HomeText(I18n.T("向已有版本添加本机模组"),16,Palette.Text(),true));var md=HomeText(I18n.T("先确定目标版本与加载器，再把 JAR 添加到该版本；不会写入其他版本，也不会覆盖手动文件。"),13,Palette.Muted(),false,true);md.Margin=new Thickness(0,5,0,10);mods.Children.Add(md);mods.Children.Add(DsButton(visibleProfile==null?L("前往游戏库","Library"):L("选择文件","Choose files")+" · "+visibleProfile.name,()=>OpenLocalMods350(),"secondary"));Body.Children.Add(Card350(mods));
            var json=new StackPanel();json.Children.Add(HomeText(I18n.T("导入本地服务器清单 JSON"),16,Palette.Text(),true));var jd=HomeText(I18n.T("只读取服务器地址与清单条目并加入「多人联机」的服务器列表；不会立即下载模组或改动任何版本。之后可在服务器详情中预览更新与调整。"),13,Palette.Muted(),false,true);jd.Margin=new Thickness(0,5,0,10);json.Children.Add(jd);json.Children.Add(DsButton("选择清单 JSON",()=>ImportServerJson350(),"primary"));Body.Children.Add(Card350(json));
            var note=HomeText(I18n.T("整合包导入与服务器清单导入用途不同：前者建立或更新版本内容，后者管理服务器条目与同步来源。"),12,Palette.Subtle(),false,true);Body.Children.Add(note);return;
        }
        if(downloadSection=="pack"){
            var target=new StackPanel();target.Children.Add(HomeText(I18n.T("目标：新建独立整合包版本"),12,Palette.AccentText(),true));var th=HomeText(I18n.T("先筛选版本与加载器，再选择要查看的整合包"),15,Palette.Text(),true);th.Margin=new Thickness(0,3,0,3);target.Children.Add(th);target.Children.Add(HomeText(I18n.T("筛选条件位于结果列表上方；下方只展示当前查询的结果。下载前会核对版本、加载器、来源与文件摘要。"),13,Palette.Muted(),false,true));Body.Children.Add(Card350(target,new Thickness(16,12,16,12),true));
            RenderPackBrowser(Body);return;
        }
        var mod=new StackPanel();mod.Children.Add(HomeText(I18n.T("目标：选择已安装的版本"),12,Palette.AccentText(),true));var mh=HomeText(I18n.T("为指定版本浏览并添加模组"),20,Palette.Text(),true);mh.Margin=new Thickness(0,3,0,4);mod.Children.Add(mh);mod.Children.Add(HomeText(I18n.T("结果按目标版本的 Minecraft 版本与加载器筛选。尚无合适版本时，可先新建带加载器的版本；下载前会列出前置、冲突与文件摘要。"),13,Palette.Muted(),false,true));var acts=new WrapPanel{Margin=new Thickness(0,12,0,0)};var current=visibleProfile;
        if(current!=null&&current.Searchable&&!current.archived&&!current.handoff&&!Running(current)){
            var direct=Act("download.target",L("在线查找","Browse")+" · "+current.name,()=>{
                Navigate(7);OpenManagement(current,"mods");if(manageId==current.id&&!OverlayVisible)FindLocal(current);
            },"primary");direct.MaxWidth=310;direct.ToolTip=current.name;acts.Children.Add(direct);
        }
        var choose=DsButton("选择目标版本并浏览",()=>ChooseModTarget(),"secondary");choose.Margin=new Thickness(8,0,0,0);acts.Children.Add(choose);var create=DsButton("新建带加载器的版本",()=>NewGame(true),"secondary");create.Margin=new Thickness(8,0,0,0);acts.Children.Add(create);mod.Children.Add(acts);Body.Children.Add(Card350(mod));return;
    }
}
}