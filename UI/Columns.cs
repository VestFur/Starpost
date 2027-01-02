using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
namespace Starpost {
sealed partial class MainWindow {
    static string HeapSummary(int suggestion,int total){
        return L("建议 ","Suggested ")+suggestion+" MiB   ·   "+L("系统 ","System ")+(total>0?(total/1024.0).ToString("0.#")+" GiB":"—");
    }
    bool usingKeys;
    Border focusOutline;
    void UpdateOutline(){
        if(focusOutline!=null){focusOutline.Visibility=Visibility.Collapsed;focusOutline=null;}
        if(!usingKeys)return;
        var c=Keyboard.FocusedElement as Control;
        if(c==null||c.Template==null||!c.IsVisible)return;
        c.ApplyTemplate();focusOutline=c.Template.FindName("Ring",c) as Border;
        if(focusOutline!=null)focusOutline.Visibility=Visibility.Visible;
    }
    void WireFocus(){
        PreviewMouseDown+=(s,e)=>{usingKeys=false;UpdateOutline();};
        PreviewKeyDown+=(s,e)=>{usingKeys=true;UpdateOutline();};
        GotKeyboardFocus+=(s,e)=>UpdateOutline();
        LostKeyboardFocus+=(s,e)=>{if(focusOutline!=null)focusOutline.Visibility=Visibility.Collapsed;};
    }
    static StackPanel Tools(params Button[] buttons){
        var box=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
        foreach(var button in buttons){
            button.Margin=new Thickness(5,0,0,0);button.Padding=new Thickness(10,6,10,6);
            button.FontSize=13;button.MinHeight=32;Add(box,button);
        }
        return box;
    }
    static void Setting(Panel host,string title,string note,FrameworkElement command){
        var grid=new Grid();var pos=new ColumnDefinition();grid.ColumnDefinitions.Add(pos);
        grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});
        var labels=new StackPanel{Margin=new Thickness(1,0,15,0),VerticalAlignment=VerticalAlignment.Center};
        var name=Line(title,14,Palette.Text(),true);name.ToolTip=title;Add(labels,name);
        if(!String.IsNullOrEmpty(note)){
            var hint=I18n.Raw(HomeText(note,12,Palette.Muted()));hint.Margin=new Thickness(0,3,0,0);Add(labels,hint);
        }
        Grid.SetColumn(command,1);command.HorizontalAlignment=HorizontalAlignment.Right;command.VerticalAlignment=VerticalAlignment.Center;
        Add(grid,labels);Add(grid,command);
        grid.SizeChanged+=(s,e)=>{
            var input=command as TextBox;
            if(input!=null)input.MaxWidth=Math.Max(120,Math.Min(340,e.NewSize.Width*.52));
            name.TextWrapping=title.Length<38?TextWrapping.Wrap:TextWrapping.NoWrap;
        };
        if(command is TextBox)command.MaxWidth=210;
        Add(host,Rule(grid,13));
    }
    void SectionHead(Panel host,string title,string sub,FrameworkElement action=null){
        var top=new DockPanel{Margin=new Thickness(0,0,0,8)};
        if(action!=null)AtRight(top,action);
        var head=Line(title,23,Palette.Text(),true);head.VerticalAlignment=VerticalAlignment.Center;head.ToolTip=title;Add(top,head);
        Add(host,top);
        if(!String.IsNullOrEmpty(sub)){
            var detail=I18n.Raw(HomeText(sub,13,Palette.Muted()));detail.Margin=new Thickness(0,0,0,12);Add(host,detail);
        }
    }
    void BeginSide(string title,string caption=null){
        ShowUI("PageSide",true);
        foreach(var key in new[]{"PageSideTitle","PageSideFoot","PageSideList"})UI<StackPanel>(key).Children.Clear();
        var top=UI<StackPanel>("PageSideTitle");
        var label=Line(title,18,Palette.Text(),true);label.Margin=new Thickness(10,3,0,caption==null?20:4);Add(top,label);
        if(caption!=null){var sub=Line(caption,12,Palette.Muted());sub.ToolTip=caption;sub.Margin=new Thickness(10,0,0,17);Add(top,sub);}
    }
    readonly Dictionary<int,double> railOffsets=new Dictionary<int,double>();
    Button SideChoice(string key,string title,bool active,int index,int selected,Action go){
        var b=Nav350(title,()=>{
            if(index==selected)return;
            railOffsets[tab]=UI<ScrollViewer>("PageSideScroll").VerticalOffset;
            go();
            Slide(UI<Grid>("PageRight"),index>selected?1:-1,true);
        },active);
        b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
        b.Padding=new Thickness(10,6,6,6);b.Content=I18n.Raw(HomeText(title,14,b.Foreground,active,true));b.ToolTip=title;TagAs(b,key);
        Add(UI<StackPanel>("PageSideList"),b);
        if(active){
            double offset;if(railOffsets.TryGetValue(tab,out offset))UI<ScrollViewer>("PageSideScroll").ScrollToVerticalOffset(offset);
            b.Loaded+=(s,e)=>{if(b.IsVisible){b.BringIntoView();if(usingKeys)b.Focus();}};
        }
        return b;
    }
    void Choices(string section,string[] keys,string[] names,string current,Action<string> choose){
        int active=Array.IndexOf(keys,current);
        for(int j=0;j<keys.Length;j++){string key=keys[j];SideChoice(section+"."+key,names[j],key==current,j,active,()=>choose(key));}
    }
    void InstalledFiles(GameProfile p,StackPanel host,string key){
        if(key=="worlds"){
            SectionHead(host,L("存档","Worlds"),p.name,Act("world.manage",L("备份与导入","Backup & import"),()=>WorldDialog(p),"primary"));
            foreach(string world in WorldVault.Worlds(GameRoot,p))Add(host,Rule(Line(world,15,Palette.Text())));
        }else if(key=="packs"||key=="shaders"){
            var type=key=="packs"?ContentPackType.ResourcePack:ContentPackType.ShaderPack;
            SectionHead(host,key=="packs"?L("资源包","Resource packs"):L("光影包","Shaders"),p.name,
                Act("content.manage",L("添加与管理","Add & manage"),()=>OpenTool(p,key),"primary"));
            foreach(var entry in ContentPacks.List(GameRoot,p,type,null)){
                var m=entry;
                var cmd=Tools(Act("content.toggle",m.Enabled?L("停用","Disable"):L("启用","Enable"),()=>{
                    ccType=type;ccProfileId=p.id;ContentToggle(p,m,null);
                }),Act("content.remove",L("移除","Remove"),()=>{ccType=type;ccProfileId=p.id;ContentRemoveConfirm(p,m,null);}));
                Setting(host,entry.Name,ContentSize(entry.Bytes),cmd);
            }
        }else{
            string folder=Library.Game(GameRoot,p);
            if(key=="shots")folder=System.IO.Path.Combine(folder,"screenshots");
            SectionHead(host,key=="shots"?L("截图","Screenshots"):L("版本目录","Files"),folder,
                Act("file.open",L("打开目录","Open folder"),()=>OpenTool(p,key),"primary"));
            if(Directory.Exists(folder)){
                foreach(var item in Directory.EnumerateFileSystemEntries(folder).Take(250))
                    Add(host,Rule(Line(System.IO.Path.GetFileName(item),14,Palette.Text())));
            }
        }
    }
}
}
