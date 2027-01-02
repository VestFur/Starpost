using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Starpost {
sealed partial class MainWindow {
    TextBox objectQuery;
    string actorSearch="",serverSearch="";
    FrameworkElement Avatar(string actor,double size){
        var skin=SkinFor(actor);
        int n=skin.PixelWidth/8;
        var head=new Grid();
        foreach(var x in new[]{n,5*n})Add(head,Pixel(new CroppedBitmap(skin,new Int32Rect(x,n,n,n))));
        return new Border{Background=Palette.CardAlt(),CornerRadius=new CornerRadius(5),Padding=new Thickness(size*.12),Width=size,Height=size,Child=head};
    }
    Border StationIcon(int index,double size){
        var icon=new Border{Width=size,Height=size};
        StationTile(icon,new GameProfile{id=((index+1)%9).ToString()});return icon;
    }
    void ObjectSide(bool actors,string title,string[] names,string active,Func<int,string> key,Func<int,FrameworkElement> icon,Func<int,string> sub,Action<int> open){
        string prefix=actors?"actors":"servers";
        BeginSide(title);var top=UI<StackPanel>("PageSideTitle");var list=UI<StackPanel>("PageSideList");
        var field=SearchField(prefix,actors?actorSearch:serverSearch,actors?L("搜索角色","Find player"):L("搜索服务器","Find server"),text=>{
            if(actors)actorSearch=text;else serverSearch=text;
            int count=0;
            foreach(var c in list.Children.OfType<Button>()){
                bool show=((string)c.Tag).IndexOf(text.Trim(),StringComparison.OrdinalIgnoreCase)>=0;
                c.Visibility=show?Visibility.Visible:Visibility.Collapsed;if(show)count++;
            }
            var empty=list.Children.OfType<TextBlock>().FirstOrDefault();
            if(empty!=null)empty.Visibility=count==0?Visibility.Visible:Visibility.Collapsed;
        },out objectQuery);
        field.Margin=new Thickness(0,0,0,12);Add(top,field);
        int current=Array.FindIndex(Enumerable.Range(0,names.Length).ToArray(),x=>key(x)==active);
        int shown=0;
        for(int i=0;i<names.Length;i++){
            int idx=i;bool selected=key(i)==active;
            var row=SideChoice(key(i),names[i],selected,idx,current,()=>open(idx));
            row.Padding=new Thickness(8,9,6,9);
            var line=new DockPanel();var tile=icon(i);tile.VerticalAlignment=VerticalAlignment.Center;tile.Margin=new Thickness(0,0,10,0);Add(line,tile);
            var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
            Add(text,Line(names[i],14,selected?Palette.AccentText():Palette.Text(),true));
            var state=Line(sub(i),12,Palette.Muted());state.Margin=new Thickness(0,2,0,0);Add(text,state);Add(line,text);row.Content=line;
            row.Tag=names[i]+" "+state.Text;row.ToolTip=row.Tag;
            row.Visibility=((string)row.Tag).IndexOf(objectQuery.Text.Trim(),StringComparison.OrdinalIgnoreCase)<0?Visibility.Collapsed:Visibility.Visible;
            if(row.Visibility==Visibility.Visible)shown++;
        }
        var none=TagAs(Line(L("没有匹配项","No matches"),13,Palette.Muted()),prefix+".empty");none.Margin=new Thickness(10,10,0,0);
        none.Visibility=shown==0?Visibility.Visible:Visibility.Collapsed;Add(list,none);
        var input=objectQuery;
        KeyEventHandler navigate=(s,e)=>{
            if(e.Key!=Key.Up&&e.Key!=Key.Down&&e.Key!=Key.Enter)return;
            var choices=list.Children.OfType<Button>().Where(x=>x.IsVisible).ToList();if(choices.Count==0)return;
            int index=choices.FindIndex(b=>b.IsKeyboardFocused);
            if(e.Key==Key.Enter){
                if(index<0){choices[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));e.Handled=true;}return;
            }
            index=Math.Min(choices.Count-1,Math.Max(0,index+(e.Key==Key.Down?1:-1)));
            choices[index].Focus();choices[index].BringIntoView();e.Handled=true;
        };
        list.PreviewKeyDown+=navigate;input.PreviewKeyDown+=navigate;
    }
    void ObjectHeader(string name,string identity,FrameworkElement picture,Button main){
        BeginPage("","");HeaderHost.Children.Clear();
        var row=new DockPanel{Margin=new Thickness(0,8,0,10)};
        main.VerticalAlignment=VerticalAlignment.Center;main.MinHeight=41;
        AtRight(row,main);picture.VerticalAlignment=VerticalAlignment.Center;picture.Margin=new Thickness(0,0,16,0);Add(row,picture);
        var title=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,10,0)};
        var t=TagAs(Line(name,28,Palette.Text(),true),"object.name");t.ToolTip=name;Add(title,t);
        var sub=Line(identity,13,Palette.Muted());sub.ToolTip=identity;sub.Margin=new Thickness(0,4,0,0);Add(title,sub);
        Add(row,title);Add(HeaderHost,row);
        row.SizeChanged+=(s,e)=>{
            bool small=e.NewSize.Width<550;picture.Width=picture.Height=small?42:64;t.FontSize=small?20:28;t.LineHeight=t.FontSize*1.35;
            picture.Margin=new Thickness(0,0,small?8:16,0);main.Padding=small?new Thickness(10,6,10,6):new Thickness(19,9,19,9);
        };
    }
    Border ServerPicture(ServerEntry item,double size){
        if(String.IsNullOrEmpty(item.iconPng))return StationIcon(ServerRows().ToList().IndexOf(item),size);
        var tile=ServerTile(item);tile.Margin=new Thickness(0);tile.Width=tile.Height=size;return tile;
    }
    void ServerShelf(List<ServerEntry> all,ServerEntry current){
        ObjectSide(false,L("多人联机","Multiplayer"),all.Select(x=>x==prefs.bundled?I18n.T(x.name):x.name).ToArray(),current==null?"":"server."+current.id,
            i=>"server."+all[i].id,i=>ServerPicture(all[i],36),i=>{
                string why,action;var step=ServerNext(all[i],out why,out action);
                return step==NextStep.Address?L("缺少地址","No address"):step==NextStep.Update?L("有更新","Update"):step==NextStep.Sync?L("待同步","Not synced"):all[i].installed+L("  ·  已关联","  ·  Linked");
            },i=>OpenServerById(all[i].id));
        var foot=UI<StackPanel>("PageSideFoot");
        var add=Act("server.add",L("＋ 添加","+ Add"),()=>EditStation(null),"secondary");
        var import=Act("server.import",L("导入","Import"),ImportServerJson350,"secondary");
        var actions=new Grid();actions.ColumnDefinitions.Add(new ColumnDefinition());actions.ColumnDefinitions.Add(new ColumnDefinition());
        add.Margin=new Thickness(0,8,3,0);import.Margin=new Thickness(3,8,0,0);add.Padding=import.Padding=new Thickness(4,6,4,6);
        Grid.SetColumn(import,1);Add(actions,add);Add(actions,import);Add(foot,actions);
    }
}
}
