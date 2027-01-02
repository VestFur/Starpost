using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Controls;
namespace Starpost {
sealed partial class MainWindow {
    string returnSwitch;
    void ShowCollection(GameProfile p,DockPanel host,string kind){
        bool mods=kind=="mods",overview=kind=="folder",pack=kind=="packs"||kind=="shaders",canToggle=pack||mods;
        string key=mods?"mods":"files";
        var state=OptionsFor(p,kind);
        var entries=Collect(p,kind);
        var head=new DockPanel{Margin=new Thickness(0,0,0,12)};Top(host,head);
        if(mods){
            var online=Act("mods.online",L("在线查找","Browse"),()=>OpenTool(p,"onlineMod"),"primary");
            online.IsEnabled=p.Searchable&&!p.handoff;
            var folder=Act("mods.dir",L("目录","Folder"),()=>OpenTool(p,"modDir"));
            AtRight(head,Tools(folder,Act("mods.local",L("本地添加","Add files"),()=>OpenTool(p,"localMod"),"secondary"),online));
        }else if(overview){
            AtRight(head,Tools(Act("folder.location",L("打开目录","Open folder"),()=>OpenGame(p)),Act("folder.refresh",L("刷新","Refresh"),RefreshShelf,"secondary")));
        }else{
            var add=Act("file.import",kind=="worlds"?L("导入与导出","Import / export"):kind=="shots"?L("导入 PNG","Import PNG"):L("导入 ZIP","Import ZIP"),()=>AddPlayerFiles(p,kind),"primary");
            var more=Act("file.browse",pack?L("内容中心","Browse"):L("打开目录","Folder"),()=>{if(pack)OpenTool(p,kind);else OpenInstanceFolder(p,kind=="shots"?"screenshots":"saves");});
            AtRight(head,Tools(more,add));
        }
        var title=Line(mods?L("模组","Mods"):KindName(kind),23,Palette.Text(),true);
        title.VerticalAlignment=VerticalAlignment.Center;Add(head,title);
        TextBox folderPath=null;
        if(overview){
            var folder=folderPath=TagAs(ProField(Library.Game(GameRoot,p),1024,true),"folder.path");folder.ToolTip=folder.Text;
            folder.Margin=new Thickness(0,0,0,8);Top(host,folder);
        }
        if(pack)Top(host,Line(L("开关控制文件可用性。进入游戏后选择启用。","Choose available packs in game."),12,Palette.Muted()));
        var table=new DockPanel();Add(host,ListPlate(table));
        var bar=new Grid{Margin=new Thickness(0,4,0,6)};Top(table,bar);
        bar.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});bar.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
        bar.ColumnDefinitions.Add(new ColumnDefinition());bar.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var options=new StackPanel{Orientation=Orientation.Horizontal};Add(bar,options);
        var summary=new DockPanel{Margin=new Thickness(3,0,0,4)};Top(table,summary);
        var stats=TagAs(Line("",12,Palette.Muted()),key+".counts");stats.VerticalAlignment=VerticalAlignment.Center;
        var tools=TagAs(new WrapPanel{Margin=new Thickness(0,0,0,3)},key+".batch");Top(table,tools);
        var rows=new StackPanel();
        var scroll=ScrollArea(rows,key+".list");Add(table,scroll);rows.Margin=new Thickness(0,0,5,0);
        var filtered=new List<EntryRow>();
        var filters=new List<string>{L("全部","All")};var tokens=new List<string>{"all"};
        if(canToggle){filters.AddRange(new[]{L("已启用","Enabled"),L("已停用","Disabled")});tokens.AddRange(new[]{"on","off"});}
        if(overview||kind=="worlds"){
            foreach(var t in overview?new[]{"packs","shaders","shots","worlds","backup"}:new[]{"worlds","backup"}){filters.Add(KindName(t));tokens.Add(t);}
        }
        filters.Add(L("回收区","Bin"));tokens.Add("bin");
        int removed=entries.Count(r=>r.Removed);
        bool trash=state.Filter==tokens.Count-1;
        Func<List<EntryRow>> selected=()=>filtered.Where(r=>!r.Locked&&marked.Contains(r.Key)).ToList();
        Action render=null,update=null;
        Action filterChanged=()=>{marked.Clear();scroll.ScrollToTop();render();};
        TextBox search;
        var query=SearchField(key,state.Query,mods?L("搜索模组","Search mods"):L("搜索文件","Search files"),text=>{state.Query=text;filterChanged();},out search);
        modFilter=search;Add(bar,query);
        var filter=Choice(key+".filter",filters.ToArray(),state.Filter,I18n.IsEnglish?118:96,i=>{state.Filter=i;trash=i==tokens.Count-1;filterChanged();});Add(options,filter);
        var orderNames=mods?new[]{L("修改时间","Modified"),L("名称","Name"),L("状态","Status")}:new[]{L("修改时间","Modified"),L("名称","Name"),L("大小","Size")};
        var order=Choice(key+".order",orderNames,state.Order,100,i=>{state.Order=i;state.Desc=i==0;render();});order.Margin=new Thickness(6,0,0,0);Add(options,order);
        var direction=Act(key+".direction","↓",()=>{state.Desc=!state.Desc;render();});
        direction.MinWidth=33;direction.FontSize=17;direction.Padding=new Thickness(5,2,5,2);Add(options,direction);
        var select=Act(key+".select",L("选择","Select"),()=>{marking=!marking;marked.Clear();render();},"secondary");
        select.Padding=new Thickness(10,4,10,4);select.Margin=new Thickness(5,0,0,0);Add(options,select);
        bar.SizeChanged+=(s,e)=>{
            bool narrow=e.NewSize.Width<(I18n.IsEnglish?530:492);
            Grid.SetRow(options,narrow?1:0);Grid.SetColumn(options,narrow?0:1);
            Grid.SetColumnSpan(options,narrow?2:1);Grid.SetColumnSpan(query,narrow?2:1);
            query.Margin=narrow?new Thickness(0,0,0,4):new Thickness(0,0,8,0);
            options.HorizontalAlignment=narrow?HorizontalAlignment.Left:HorizontalAlignment.Right;
            filter.MinWidth=filter.Width=narrow?(I18n.IsEnglish?107:88):I18n.IsEnglish?118:96;
            order.MinWidth=order.Width=narrow?88:100;
        };
        Func<string,string,Action,Button> mini=(id,label,go)=>{
            var b=Act(key+"."+id,label,go);b.MinHeight=28;b.Padding=new Thickness(7,4,7,4);b.FontSize=12;return b;
        };
        var bin=mini("bin","",()=>filter.SelectedIndex=trash?0:tokens.Count-1);AtRight(summary,bin);
        var all=mini("all",L("全选结果","All results"),()=>{foreach(var r in filtered.Where(x=>!x.Locked))marked.Add(r.Key);render();});
        var invert=mini("invert",L("反选","Invert"),()=>{foreach(var r in filtered.Where(x=>!x.Locked))if(!marked.Remove(r.Key))marked.Add(r.Key);render();});
        var none=mini("none",L("清空","Clear"),()=>{marked.Clear();render();});
        AtRight(summary,none);AtRight(summary,invert);AtRight(summary,all);Add(summary,stats);
        var chosen=Line("",13,Palette.AccentText(),true);chosen.VerticalAlignment=VerticalAlignment.Center;chosen.Margin=new Thickness(3,0,7,0);Add(tools,chosen);
        Func<string,string,Button> operation=(op,label)=>{
            var b=mini(op,label,()=>ApplySelection(p,kind,selected(),op));
            b.Foreground=op=="remove"?Palette.Bad():Palette.Text();Add(tools,b);return b;
        };
        var enable=operation("enable",L("启用","Enable"));var disable=operation("disable",L("停用","Disable"));
        var backup=operation("backup",L("备份","Back up"));var recover=operation("recover",L("恢复副本","Restore copy"));
        var remove=operation("remove",L("移除","Remove"));var restore=operation("restore",L("恢复","Restore"));
        Action<FrameworkElement,bool> show=(el,on)=>el.Visibility=on?Visibility.Visible:Visibility.Collapsed;
        update=()=>{
            var set=selected();int count=set.Count;
            stats.Text=filtered.Count+" / "+(trash?removed:entries.Count-removed)+L(" 项"," items");
            if(!marking&&!trash&&canToggle)stats.Text+="   ·   "+entries.Count(r=>r.Enabled)+L(" 已启用"," enabled");
            if(!marking&&!canToggle&&filtered.Count>0)stats.Text+="   ·   "+ContentSize(filtered.Sum(x=>x.Size));
            bin.Content=trash?L("返回列表","Back"):L("回收区 ","Bin ")+removed;
            show(bin,!marking&&(removed>0||trash));
            select.Content=marking?L("完成","Done"):L("选择","Select");select.IsEnabled=marking||filtered.Any(x=>!x.Locked);
            show(all,marking);show(invert,marking);show(none,marking);
            all.IsEnabled=filtered.Any(r=>!r.Locked&&!marked.Contains(r.Key));none.IsEnabled=count>0;
            chosen.Text=L("已选 ","Selected ")+count;show(tools,marking&&count>0);
            show(enable,!trash&&canToggle);show(disable,!trash&&canToggle);show(remove,!trash);show(restore,trash);
            enable.IsEnabled=set.Any(x=>!x.Enabled)&&(kind!="shaders"||count==1);
            if(kind=="shaders"&&count>1)enable.ToolTip=L("每次只能启用一套光影","Select just one shader");
            disable.IsEnabled=set.Any(x=>x.Enabled);
            show(backup,!trash&&kind=="worlds"&&set.All(x=>x.Kind=="worlds"));
            show(recover,!trash&&kind=="worlds"&&set.All(x=>x.Kind=="backup"));
        };
        render=()=>{
            direction.Content=state.Desc?"↓":"↑";direction.ToolTip=state.Desc?L("降序","Descending"):L("升序","Ascending");
            rows.Children.Clear();filtered.Clear();
            string flag=tokens[state.Filter],q=state.Query.Trim();
            IEnumerable<EntryRow> source=entries.Where(r=>r.Removed==trash);
            if(flag=="on"||flag=="off")source=source.Where(r=>r.Enabled==(flag=="on"));
            else if(flag!="all"&&flag!="bin")source=source.Where(r=>r.Kind==flag);
            if(q!="")source=source.Where(r=>(r.Name+" "+r.Meta+" "+(r.Mod==null?"":r.Mod.Id)).IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0);
            if(state.Order==1)source=source.OrderBy(r=>r.Name,StringComparer.OrdinalIgnoreCase);
            if(state.Order==2)source=source.OrderBy(r=>mods?(r.Enabled?1:0):r.Size).ThenBy(r=>r.Name);
            if(state.Desc)source=source.Reverse();
            filtered.AddRange(source);marked.IntersectWith(filtered.Select(r=>r.Key));
            foreach(var r in filtered)FillRow(rows,p,kind,r,update);
            if(filtered.Count==0){
                var empty=TagAs(Line(trash?L("回收区为空","Bin is empty"):q!=""||flag!="all"?L("没有匹配项","No matches"):L("暂无文件","No files yet"),15,Palette.Muted()),key+".empty");
                empty.Margin=new Thickness(8,22,0,12);Add(rows,empty);
                if(q!=""||flag!="all"){
                    var reset=mini("reset",L("清除筛选","Reset filters"),()=>{search.Clear();filter.SelectedIndex=0;});
                    reset.HorizontalAlignment=HorizontalAlignment.Left;Add(rows,reset);
                }
            }
            update();
        };
        host.SizeChanged+=(s,e)=>{
            bool shortView=e.NewSize.Height<380;
            if(folderPath!=null)folderPath.Visibility=shortView?Visibility.Collapsed:Visibility.Visible;
            head.Margin=new Thickness(0,0,0,shortView?4:12);
            bar.Margin=new Thickness(0,shortView?0:4,0,shortView?0:6);
            summary.Margin=new Thickness(3,0,0,shortView?0:4);
            tools.Margin=new Thickness(0,0,0,shortView?0:3);
            if(shortView){title.FontSize=19;title.LineHeight=26;}else{title.FontSize=23;title.LineHeight=32;}
        };
        render();TrackScroll(scroll,DeskFor(p.id),kind);
        if(usingKeys&&returnSwitch!=null){
            var focus=rows.Children.OfType<Border>().Select(b=>b.Child as Border).Where(b=>b!=null)
                .Select(b=>b.Child as DockPanel).Where(d=>d!=null).SelectMany(d=>d.Children.OfType<CheckBox>())
                .FirstOrDefault(c=>System.Windows.Automation.AutomationProperties.GetAutomationId(c)==returnSwitch);
            if(focus!=null)focus.Loaded+=(s,e)=>{if(focus.IsVisible&&!OverlayVisible)focus.Focus();};
        }
        returnSwitch=null;
    }
}
}
