using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    sealed class EntryRow {
        internal string Key,Name,Kind,Meta;
        internal string Asset;internal DateTime Time;internal ModInfoPro Mod;
        internal bool Enabled,Removed,Locked;
        internal long Size;
    }
    sealed class ListOptions {
        public string Query="";
        public int Filter,Order;
        public bool Desc=true;
    }
    readonly Dictionary<string,ListOptions> listViews=new Dictionary<string,ListOptions>();
    readonly HashSet<string> marked=new HashSet<string>();
    bool marking;string activeList;
    void EndSelection(){marking=false;marked.Clear();}
    ListOptions OptionsFor(GameProfile p,string key){
        string id=p.id+"."+key;
        if(activeList!=id){EndSelection();activeList=id;}
        ListOptions options;
        if(!listViews.TryGetValue(id,out options))listViews[id]=options=new ListOptions();
        return options;
    }
    void ApplySelection(GameProfile p,string kind,List<EntryRow> rows,string op){
        if(rows.Count==0||OverlayVisible||p.id!=manageId||kind!=manageProTab)return;
        var chosen=rows.Where(x=>!x.Locked).ToList();
        if(op=="enable"&&kind=="shaders"&&chosen.Count!=1)return;
        if(chosen.Any(x=>x.Removed!=(op=="restore")))return;
        if(op=="backup"&&chosen.Any(x=>x.Kind!="worlds")||op=="recover"&&chosen.Any(x=>x.Kind!="backup"))return;
        var ids=new HashSet<string>(chosen.Select(x=>x.Key));
        Action commit=()=>{
            if(p.id!=manageId||kind!=manageProTab||activeList!=p.id+"."+kind)return;
            try{
                var current=Collect(p,kind).Where(x=>ids.Contains(x.Key)&&!x.Locked&&x.Removed==(op=="restore")).ToList();
                if(current.Count==0||current.Count!=ids.Count||current.Any(x=>!chosen.Any(y=>x.Key==y.Key&&x.Time==y.Time&&x.Size==y.Size)))throw new InvalidDataException(L("列表已变化，请重选。","List changed. Select again."));
                if(op=="backup"||op=="recover"){CopyWorlds(p,current,op=="recover");return;}
                ChangeFiles(p,current,op);
                if(!marking&&current.Count==1&&(op=="enable"||op=="disable"))
                    returnSwitch="toggle."+(op=="disable"?current[0].Key+".disabled":current[0].Key.Substring(0,current[0].Key.Length-9));
            }catch(Exception e){
                EndSelection();RefreshShelf();Notice(L("操作未完成","Could not apply changes"),FriendlyConfigError(e));return;
            }
            EndSelection();RefreshShelf();
        };
        if(op!="remove"){commit();return;}
        DialogStart(L("移到回收区？","Move to bin?"),p.name+"    ·    "+chosen.Count+L(" 项，可恢复"," items, restorable"));
        var lines=new StackPanel();
        foreach(var x in chosen){var label=Line(x.Name,14,Palette.Text());label.ToolTip=x.Name;Add(lines,Rule(label,6));}
        var scroll=ScrollArea(lines,"remove.list");scroll.MaxHeight=180;Add(Dialog,scroll);
        DialogActions(ActionButton("取消",Dismiss),Act("remove.ok",L("移除 ","Remove ")+chosen.Count,()=>{Dismiss();commit();},"danger"));
    }
    FrameworkElement RowIcon(EntryRow row){
        if(row.Kind=="shots"){
            try{
                var photo=Pixel(Thumb(row.Asset));photo.Width=68;photo.Height=39;photo.Stretch=Stretch.UniformToFill;
                photo.Margin=new Thickness(0,0,12,0);return photo;
            }catch{}
        }
        var symbol=IconMark(row.Kind=="worlds"?"\uE909":row.Kind=="backup"?"\uE777":row.Kind=="packs"?"\uE7B8":
            row.Kind=="shaders"?"\uE706":row.Kind=="shots"?"\uE91B":"\uE74C",17,row.Removed?Palette.Subtle():Palette.AccentText());
        symbol.Margin=new Thickness(1,0,12,0);return symbol;
    }
    Button RowCommand(EntryRow row,GameProfile p,string kind,string op,string label,string style="quiet"){
        string id=op=="backup"||op=="recover"?"copy":op=="enable"||op=="disable"?"toggle":op;
        return Act(id+"."+row.Key,label,()=>ApplySelection(p,kind,new List<EntryRow>{row},op),style);
    }
    void FillRow(Panel parent,GameProfile p,string kind,EntryRow r,Action update){
        var dock=new DockPanel();
        var border=new Border{CornerRadius=new CornerRadius(5),Child=dock,Padding=new Thickness(7,5,3,5)};
        Action highlight=()=>border.Background=marked.Contains(r.Key)?Palette.AccentSoft():Brushes.Transparent;
        CheckBox check=null;
        if(marking){
            check=TagAs(new CheckBox{IsChecked=marked.Contains(r.Key),IsEnabled=!r.Locked,VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)},"check."+r.Key);
            System.Windows.Automation.AutomationProperties.SetName(check,r.Name);Add(dock,check);
            check.Checked+=(s,e)=>{marked.Add(r.Key);highlight();update();};
            check.Unchecked+=(s,e)=>{marked.Remove(r.Key);highlight();update();};
        }
        if(!marking){
            var ops=new List<Button>();
            if(r.Removed&&!r.Locked)ops.Add(RowCommand(r,p,kind,"restore",L("恢复","Restore"),"secondary"));
            else if(kind=="mods"&&r.Mod!=null){
                var info=Act("info."+r.Key,L("详情","Details"),()=>ModInfo(p,r.Mod));
                info.Content=IconMark("\uE76C",11,Palette.Muted());ops.Add(info);
            }else{
                if(kind=="worlds")ops.Add(RowCommand(r,p,kind,r.Kind=="backup"?"recover":"backup",r.Kind=="backup"?L("恢复副本","Restore"):L("备份","Backup"),"secondary"));
                if(kind=="folder"||kind=="shots")ops.Add(Act("view."+r.Key,r.Kind=="shots"?L("预览","View"):L("路径","Path"),()=>ViewLocal(r)));
                if(!r.Locked)ops.Add(RowCommand(r,p,kind,"remove",L("移除","Remove")));
            }
            AtRight(dock,Tools(ops.ToArray()));
            if(!r.Removed&&!r.Locked&&Switchable(kind)){
                var toggle=Switch("toggle."+r.Key,"",r.Enabled,value=>ApplySelection(p,kind,new List<EntryRow>{r},value?"enable":"disable"));
                string label=(r.Enabled?L("停用 ","Disable "):L("启用 ","Enable "))+r.Name;
                System.Windows.Automation.AutomationProperties.SetName(toggle,label);toggle.ToolTip=label;
                toggle.Margin=new Thickness(6,0,6,0);AtRight(dock,toggle);
            }
        }
        var name=Act("row."+r.Key,r.Name,()=>{
            if(marking){if(check!=null&&check.IsEnabled)check.IsChecked=check.IsChecked!=true;}
            else if(r.Mod!=null)ModInfo(p,r.Mod);else ViewLocal(r);
        });
        name.HorizontalContentAlignment=HorizontalAlignment.Stretch;name.Padding=new Thickness(1,4,2,4);
        var line=new DockPanel();Add(line,RowIcon(r));
        string state=r.Removed?L("已移除","Removed"):r.Kind=="mods"||r.Kind=="packs"||r.Kind=="shaders"?
            r.Locked?L("托管","Managed"):r.Enabled?L("已启用","Enabled"):L("已停用","Disabled"):"";
        var txt=new StackPanel();
        var heading=new DockPanel();var status=TagAs(Line(state,12,r.Enabled?Palette.Good():Palette.Muted()),"state."+r.Key);
        status.VerticalAlignment=VerticalAlignment.Center;status.Margin=new Thickness(6,0,5,0);
        if(state!=""&&(marking||r.Removed||r.Locked||!Switchable(kind)))AtRight(heading,status);
        var title=TagAs(Line(r.Name,14,Palette.Text(),true),"name."+r.Key);Add(heading,title);Add(txt,heading);
        string meta=r.Meta;
        var sub=Line(meta,12,Palette.Subtle());sub.Margin=new Thickness(0,2,0,0);Add(txt,sub);
        name.ToolTip=r.Name+"\n"+meta;Add(line,txt);name.Content=line;Add(dock,name);highlight();Add(parent,Rule(border,2));
    }
}
}
