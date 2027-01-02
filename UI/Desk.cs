using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
namespace Starpost {
sealed partial class MainWindow {
    sealed class DeskState {
        internal string Filter="";
        internal HashSet<string> Selected=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal Dictionary<string,double> Offsets=new Dictionary<string,double>();
    }
    readonly Dictionary<string,DeskState> desks=new Dictionary<string,DeskState>();
    DeskState DeskFor(string id){
        DeskState state;if(!desks.TryGetValue(id,out state))desks[id]=state=new DeskState();return state;
    }
    double shelfOffset,homeOffset;
    ScrollViewer homeScroll;
    string entryButton;
    int pageDirection;bool FocusManagement;
    void OpenManagement(GameProfile p,string page){
        if(work!=null||p.archived||Running(p)||OverlayVisible||!CommitTarget(p))return;
        shelfOffset=UI<ScrollViewer>("ShelfScroll").VerticalOffset;
        homeOffset=homeScroll==null?0:homeScroll.VerticalOffset;
        entryButton=page=="overview"?"manage":page;
        manageId=p.id;manageProProfile=p.id;manageProTab=page;manageProNotice="";
        FocusManagement=true;pageDirection=0;RefreshShelf();Slide(UI<Grid>("GameFocus"),1);
    }
    void LeaveManagement(){
        EndSelection();
        manageId=null;manageProNotice="";RefreshShelf();int serial=renderCount;
        Slide(UI<Grid>("LibraryPane"),-1);
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
            if(serial!=renderCount||tab!=7)return;
            UI<ScrollViewer>("ShelfScroll").ScrollToVerticalOffset(shelfOffset);
            if(homeScroll!=null)homeScroll.ScrollToVerticalOffset(homeOffset);
            var target=homeScroll==null?null:FindStationButton(homeScroll,entryButton);
            if(target!=null&&target.IsVisible)target.Focus();
        }));
    }
    static Button FindStationButton(DependencyObject root,string key){
        var b=root as Button;if(b!=null&&AutomationProperties.GetAutomationId(b)==key)return b;
        foreach(object child in LogicalTreeHelper.GetChildren(root)){
            var d=child as DependencyObject;if(d!=null){var found=FindStationButton(d,key);if(found!=null)return found;}
        }
        return null;
    }
    ScrollViewer ScrollArea(UIElement body,string id){
        return TagAs(new ScrollViewer{Content=body,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Focusable=false},id);
    }
    void TrackScroll(ScrollViewer scroll,DeskState state,string page){
        int epoch=renderCount;double offset;
        if(state.Offsets.TryGetValue(page,out offset))scroll.ScrollToVerticalOffset(offset);
        scroll.ScrollChanged+=(s,e)=>{if(epoch==renderCount&&e.OriginalSource==scroll&&scroll.IsVisible)state.Offsets[page]=scroll.VerticalOffset;};
    }
    void RenderManagementPro(GameProfile p,Panel host){
        manageProProfile=p.id;
        var state=DeskFor(p.id);manageProSelected=state.Selected;manageProModQuery=state.Filter;
        var layout=new Grid();
        var side=new ColumnDefinition{Width=new GridLength(238)};
        layout.ColumnDefinitions.Add(side);layout.ColumnDefinitions.Add(new ColumnDefinition());Add(host,layout);
        var nav=new StackPanel{Margin=new Thickness(14,15,14,14)};
        var back=Act("back",L("←  返回游戏库","←  Library"),LeaveManagement);
        back.HorizontalAlignment=HorizontalAlignment.Left;back.Foreground=Palette.Muted();Add(nav,back);
        var identity=new StackPanel{Margin=new Thickness(10,1,6,13)};
        
        var name=TagAs(Line(p.name,18,Palette.Text(),true),"desk.name");name.ToolTip=p.name;name.Margin=new Thickness(0,10,0,3);Add(identity,name);
        var version=Line(p.Label,12,Palette.Muted());version.ToolTip=p.Label;Add(identity,version);Add(nav,identity);
        var keys=new[]{"overview","launch","mods","packs","shaders","worlds","shots","folder","data","export"};
        var labels=new[]{L("版本信息","Overview"),L("启动设置","Launch"),L("模组","Mods"),L("资源包","Resource packs"),L("光影包","Shaders"),L("存档","Worlds"),L("截图","Screenshots"),L("版本目录","Files"),L("维护","Maintenance"),L("导出","Export")};
        int index=Math.Max(0,Array.IndexOf(keys,manageProTab));
        for(int i=0;i<keys.Length;i++){
            int at=i;
            var b=Nav350(labels[i],()=>{
                if(at==index)return;
                pageDirection=at>index?1:-1;manageProTab=keys[at];manageProNotice="";RefreshShelf();
            },i==index);
            I18n.Raw(b);b.ToolTip=labels[i];b.Padding=new Thickness(10,6,6,6);b.Content=I18n.Raw(HomeText(labels[i],14,b.Foreground,i==index,true));TagAs(b,"desk."+keys[i]);Add(nav,b);
        }
        nav.Children.Remove(back);nav.Children.Remove(identity);
        var fixedRail=new DockPanel{Margin=new Thickness(10,12,10,10)};Top(fixedRail,back);Top(fixedRail,identity);
        var sideList=ScrollArea(nav,"desk.nav");Add(fixedRail,sideList);
        Add(layout,new Border{Background=Palette.Surface(),BorderThickness=new Thickness(0,0,1,0),BorderBrush=Palette.Border(),Child=fixedRail});
        var selected=nav.Children[index] as Button;
        int current=renderCount;
        sideList.Loaded+=(s,e)=>{if(renderCount==current)selected.BringIntoView();};
        var right=TagAs(new DockPanel{Margin=new Thickness(32,22,28,12)},"desk.right");Grid.SetColumn(right,1);Add(layout,right);
        layout.SizeChanged+=(s,e)=>{
            bool small=e.NewSize.Width<930;side.Width=new GridLength(e.NewSize.Width<720?158:small?194:238);
            right.Margin=small?new Thickness(16,14,12,10):new Thickness(32,22,28,12);
            version.Text=e.NewSize.Width<720?p.mc+" · "+(p.Fabric?"Fabric":p.Platform):p.Label;
            nav.Margin=new Thickness(0);
        };
        if(activeList!=p.id+"."+manageProTab)EndSelection();
        if(index>=2&&index<=7&&(index!=2||p.Mods))ShowCollection(p,right,keys[index]);
        else
        if(manageProTab=="mods")ManagementModsPro(p,right);
        else{
            var inner=new StackPanel();
            var scroll=ScrollArea(inner,"desk.content");inner.Margin=new Thickness(0,0,12,0);TrackScroll(scroll,state,keys[index]);Add(right,scroll);
            if(index==0)M350Overview(p,inner);
            else if(index==1)LaunchEditor(p,inner);
            else if(index==9)M350Export(p,inner);
            else if(index==8)M350Data(p,inner);
            else InstalledFiles(p,inner,keys[index]);
        }
        if(pageDirection!=0||FocusManagement){
            FocusManagement=false;
            if(pageDirection!=0)Slide(right,pageDirection,true);pageDirection=0;
            var initial=modFilter;int serial=renderCount;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                if(serial!=renderCount||OverlayVisible||tab!=7)return;
                if(initial!=null){initial.Focus();initial.CaretIndex=initial.Text.Length;}else selected.Focus();
            }));
        }
    }
    static new void Top(DockPanel host,FrameworkElement item){
        DockPanel.SetDock(item,Dock.Top);Add(host,item);
    }
    void ManagementModsPro(GameProfile p,DockPanel host){
        var state=DeskFor(p.id);
        var heading=new DockPanel{Margin=new Thickness(0,0,0,12)};
        var title=Line(L("模组","Mods"),24,Palette.Text(),true);Top(host,heading);
        if(!p.Mods){
            Add(heading,title);
            var empty=new StackPanel();Add(host,empty);
            EmptyState(empty,L("需要模组加载器","Mod loader required"),"Minecraft "+p.mc+L(" · 原版无法加载模组。更换前请备份存档。"," · Back up your worlds before changing loaders."),L("选择加载器","Select loader"),()=>{
                M350LoaderIntro(p);
            });return;
        }
        var all=ReadModsPro(p);
        var known=new HashSet<string>(all.Where(m=>!m.Locked).Select(m=>m.File),StringComparer.OrdinalIgnoreCase);
        manageProSelected.RemoveWhere(f=>!known.Contains(f));
        var online=Act("mods.online",L("在线查找","Browse online"),()=>OpenTool(p,"onlineMod"),"primary");
        online.IsEnabled=p.Searchable&&!p.handoff;
        var local=Act("mods.local",L("本地添加","Add files"),()=>OpenTool(p,"localMod"),"secondary");
        var tools=new WrapPanel();Add(tools,local);online.Margin=new Thickness(8,0,0,0);Add(tools,online);
        AtRight(heading,tools);title.VerticalAlignment=VerticalAlignment.Center;Add(heading,title);
        var searchBar=new DockPanel{Margin=new Thickness(0,0,0,10)};Top(host,searchBar);
        var folder=Act("mods.dir",L("模组目录","Folder"),()=>OpenTool(p,"modDir"));folder.Margin=new Thickness(12,0,0,0);
        AtRight(searchBar,folder);
        var query=TagAs(ProField(manageProModQuery,80),"mods.search");modFilter=query;
        query.Width=Double.NaN;query.MinWidth=0;query.HorizontalAlignment=HorizontalAlignment.Stretch;query.Margin=new Thickness(0);query.Padding=new Thickness(32,7,33,7);
        var field=new Grid();Add(field,query);
        var hint=Line(L("搜索名称、文件或标识","Filter by name, file or ID"),13,Palette.Subtle());hint.Margin=new Thickness(36,0,28,0);hint.IsHitTestVisible=false;hint.VerticalAlignment=VerticalAlignment.Center;
        AutomationProperties.SetName(query,hint.Text);Add(field,hint);
        var glass=IconMark("\uE721",14,Palette.Muted());glass.IsHitTestVisible=false;glass.HorizontalAlignment=HorizontalAlignment.Left;glass.Margin=new Thickness(12,0,0,0);Add(field,glass);
        var clear=Act("mods.clear","×",()=>{query.Clear();query.Focus();});clear.HorizontalAlignment=HorizontalAlignment.Right;clear.MinHeight=30;Add(field,clear);Add(searchBar,field);
        if(!online.IsEnabled)Top(host,HomeText(L("无法为此加载器查询兼容文件。","No compatible downloads for this loader."),12,Palette.Warn()));
        if(!String.IsNullOrEmpty(manageProNotice))Top(host,HomeText(manageProNotice,13,Palette.Warn(),true));
        var statRow=new DockPanel();
        var select=Act("mods.all",L("全选结果","Select all"),null,"link");AtRight(statRow,select);
        var counts=TagAs(Line("",13,Palette.Muted()),"mods.counts");Add(statRow,counts);Top(host,Rule(statRow,7));
        var batch=TagAs(new WrapPanel{Margin=new Thickness(0,5,0,4)},"mods.batch");Top(host,batch);
        var list=new StackPanel();var scroll=ScrollArea(list,"mods.list");Add(host,scroll);
        var filtered=new List<ModInfoPro>();var checkedFiles=manageProSelected;
        var chosen=Line("",13,Palette.AccentText(),true);chosen.VerticalAlignment=VerticalAlignment.Center;chosen.Margin=new Thickness(0,0,12,0);Add(batch,chosen);
        Action render=null,update=null;
        var enable=Act("mods.enable",L("启用","Enable"),null);var disable=Act("mods.disable",L("停用","Disable"),null);
        var remove=Act("mods.remove",L("移除","Remove"),null);remove.Foreground=Palette.Bad();
        Add(batch,enable);Add(batch,disable);Add(batch,remove);
        Add(batch,Act("mods.invert",L("反选","Invert"),()=>{foreach(var f in filtered.Where(m=>!m.Locked))if(!checkedFiles.Remove(f.File))checkedFiles.Add(f.File);render();}));
        Add(batch,Act("mods.none",L("取消选择","Clear"),()=>{checkedFiles.Clear();render();}));
        Func<List<ModInfoPro>> selection=()=>filtered.Where(m=>!m.Locked&&checkedFiles.Contains(m.File)).ToList();
        Action<string> apply=op=>{
            var selected=selection();if(selected.Count==0)return;
            if(op=="remove")ConfirmModsRemovePro(p,selected);else ApplyModsPro(p,selected,op);
        };
        enable.Click+=(s,e)=>apply("enable");disable.Click+=(s,e)=>apply("disable");remove.Click+=(s,e)=>apply("remove");
        select.Click+=(s,e)=>{foreach(var m in filtered.Where(x=>!x.Locked))checkedFiles.Add(m.File);render();};
        update=()=>{
            var visible=selection();
            batch.Visibility=visible.Count==0?Visibility.Collapsed:Visibility.Visible;
            chosen.Text=L("已选 ","Selected ")+visible.Count;
            enable.IsEnabled=visible.Any(x=>x.Disabled);disable.IsEnabled=visible.Any(x=>!x.Disabled);
            select.Visibility=filtered.Any(x=>!x.Locked)?Visibility.Visible:Visibility.Collapsed;
            select.IsEnabled=filtered.Any(x=>!x.Locked&&!checkedFiles.Contains(x.File));
        };
        render=()=>{
            list.Children.Clear();filtered.Clear();var term=query.Text.Trim();
            hint.Visibility=query.Text==""?Visibility.Visible:Visibility.Collapsed;
            clear.Visibility=query.Text==""?Visibility.Collapsed:Visibility.Visible;
            foreach(var m in all){
                if(term!=""&&(m.Name+" "+m.Brief+" "+m.Id+" "+m.Version+" "+m.BaseName).IndexOf(term,StringComparison.OrdinalIgnoreCase)<0)continue;
                filtered.Add(m);var row=new DockPanel();
                var check=TagAs(new CheckBox{IsChecked=checkedFiles.Contains(m.File),IsEnabled=!m.Locked,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(2,0,14,0),Cursor=Cursors.Hand},"check."+m.File);
                AutomationProperties.SetName(check,m.Name);Add(row,check);
                check.Checked+=(s,e)=>{checkedFiles.Add(m.File);update();};
                check.Unchecked+=(s,e)=>{checkedFiles.Remove(m.File);update();};
                var expand=Act("info."+m.File,L("详情","Details"),()=>ModInfo(p,m));
                expand.Content=IconMark("\uE76C",11,Palette.Muted());expand.ToolTip=L("查看详情","View details");expand.Margin=new Thickness(12,0,3,0);
                AtRight(row,expand);
                var status=Line(m.Locked?L("清单管理","Managed"):m.Disabled?L("已停用","Disabled"):L("已启用","Enabled"),12,m.Disabled?Palette.Subtle():Palette.Good());
                AtRight(row,status);
                var name=Act("row."+m.File,m.Name,()=>ModInfo(p,m));
                name.Padding=new Thickness(0,0,10,0);name.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var text=new StackPanel();Add(text,Line(m.Name,15,Palette.Text(),true));Add(text,Line(m.Version+"   ·   "+m.BaseName,12,Palette.Muted()));
                name.Content=text;name.ToolTip=m.BaseName;Add(row,name);Add(list,Rule(row,10));
            }
            if(filtered.Count==0)EmptyState(list,all.Count==0?L("还没有模组","No mods installed"):L("没有匹配项","No matches"),
                all.Count==0?L("可从本机添加，或在线查找兼容版本。","Add files or browse compatible mods."):L("换个关键词试试。","Try another search."));
            counts.Text=(term==""?"":filtered.Count+" / ")+all.Count+L(" 个模组"," mods")+"    ·    "+all.Count(x=>!x.Disabled)+L(" 已启用"," enabled");
            update();
        };
        query.TextChanged+=(s,e)=>{state.Filter=manageProModQuery=query.Text;render();scroll.ScrollToTop();};
        render();TrackScroll(scroll,state,"mods");
    }
    void ModInfo(GameProfile p,ModInfoPro m){
        DialogStart(m.Name,p.name+"   ·   "+p.Label);
        Add(Dialog,Line(m.BaseName,14,Palette.Text(),true));
        Add(Dialog,HomeText((m.Id??"—")+"   ·   "+m.Version+"\n"+m.Brief+"\n"+L("声明前置  ","Dependencies  ")+(m.Requires.Length>0?String.Join(", ",m.Requires):L("无或未识别","None declared or unknown")),14,Palette.Muted()));
        if(m.Locked)Add(Dialog,HomeText(L("此项由服务器清单管理，请在对应服务器调整。","Managed by the server manifest."),14,Palette.Warn()));
        DialogActions(Act("close",L("返回","Back"),Dismiss,"primary"));
    }
}
}
