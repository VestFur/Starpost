using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Starpost {
sealed partial class MainWindow {
    bool showGuide;
    string trailKey;
    int trailPage;
    const int PageSize=8;
#if REVIEW
    static readonly string TravelHome=System.IO.Path.Combine(Base,"Sample-"+Guid.NewGuid().ToString("N"));
#else
    static string TravelHome{get{return Home;}}
#endif
    static void Right(DockPanel panel,Button button){
        button.Margin=new Thickness(10,0,0,0);
        DockPanel.SetDock(button,Dock.Right);Add(panel,button);
    }
    void TravelPage(){
        Body.Children.Clear();
        var band=new Border{CornerRadius=new CornerRadius(15),Margin=new Thickness(0,0,0,22),
            Background=new ImageBrush(UI<Image>("Backdrop").Source){Stretch=Stretch.UniformToFill}};
        var shade=new Border{CornerRadius=band.CornerRadius,Padding=new Thickness(26,23,23,23),
            Background=new LinearGradientBrush(Ink("#F209162F").Color,Ink("#30112644").Color,0)};
        band.Child=shade;Add(Body,band);
        var head=new DockPanel();shade.Child=head;
        var help=ActionButton("使用说明",()=>{showGuide=true;Navigate(1);});
        help.Background=Ink("#DC122542");Right(head,help);Right(head,ActionButton("在线社区",Social));
        var title=new StackPanel();
        Add(title,Copy("群星足迹",31,"#FFFAED",true));
        Add(title,Copy("旅行手札   ·   只存本机，不会上传",14,"#DAE7FF"));
        Add(head,title);

        TravelBook book;
        try{book=new TravelBook(TravelHome);}
        catch{
            Row("未能打开手札","原文件已保留。请确认使用原来的 Windows 账户，并检查文件是否完好。",
                ActionButton("重试",()=>Navigate(1)));
            return;
        }
        if(trailKey==null)trailKey=SelectedServer==null?"default":SelectedServer.id;
        var server=prefs.servers.FirstOrDefault(x=>x.id==trailKey);
        var notes=book.Items.Where(e=>e.Book==trailKey).OrderByDescending(e=>e.Day,StringComparer.Ordinal).ToArray();
        if(server==null&&trailKey!="default"&&notes.Length==0){
            trailKey="default";trailPage=0;TravelPage();return;
        }
        bool archived=server==null&&trailKey!="default";
        string label=server!=null?server.name:archived?notes[0].Label:"默认游戏";
        var menu=new DockPanel{Margin=new Thickness(0,0,0,17)};
        if(!archived)Right(menu,ActionButton("记一笔",()=>EditFootprint(book,null,label),true));
        if(prefs.servers.Count!=0||book.Items.Any(e=>e.Book!="default"))
            Right(menu,ActionButton("换一本",()=>PickBook(book)));
        var line=Copy(label+(archived?"（已移除）":"")+"   ·   "+notes.Length+" 条足迹",17,"#FFF1C8",true);
        line.VerticalAlignment=VerticalAlignment.Center;Add(menu,line);Add(Body,menu);
        if(notes.Length==0){
            var empty=new StackPanel{Margin=new Thickness(0,38,0,38),HorizontalAlignment=HorizontalAlignment.Center};
            var star=Copy("✦",32,"#FFCE79");star.HorizontalAlignment=HorizontalAlignment.Center;Add(empty,star);
        var ask=Copy("从第一处地点开始记录。",20,"#FAF7F0",true);
            ask.HorizontalAlignment=HorizontalAlignment.Center;Add(empty,ask);
        var hint=Copy("使用「记一笔」记录地名、备注或坐标。",14,"#B4C9E5");
            hint.Margin=new Thickness(0,8,0,0);Add(empty,hint);Add(Body,empty);return;
        }
        int pages=(notes.Length+PageSize-1)/PageSize;
        trailPage=Math.Min(trailPage,pages-1);
        foreach(var entry in notes.Skip(trailPage*PageSize).Take(PageSize)){
            var box=new Border{BorderBrush=Ink("#364563"),BorderThickness=new Thickness(0,1,0,0),
                Padding=new Thickness(3,17,0,17)};
            var row=new DockPanel();box.Child=row;
            var date=Copy(entry.Day,14,"#AFC6E7");date.Width=108;date.Margin=new Thickness(0,4,0,0);
            DockPanel.SetDock(date,Dock.Left);Add(row,date);
            var edit=ActionButton("编辑",()=>EditFootprint(book,entry,label));
            edit.MinWidth=64;edit.VerticalAlignment=VerticalAlignment.Top;
            edit.Style=(Style)view.Resources["Ghost"];Right(row,edit);
            var body=new StackPanel();
            Add(body,Copy(entry.Place,19,"#FFFAED",true));
            if(entry.Point!="")Add(body,Copy("X Y Z    "+entry.Point,14,"#EBC27A"));
            if(entry.Note!=""){
                var words=Copy(entry.Note,15,"#CFDEF0");words.Margin=new Thickness(0,5,0,0);Add(body,words);
            }
            Add(row,body);Add(Body,box);
        }
        if(pages>1){
            var nav=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Center};
            var back=ActionButton("上一页",()=>{trailPage--;Navigate(1);});back.IsEnabled=trailPage>0;Add(nav,back);
            var page=Copy((trailPage+1)+"  /  "+pages,14,"#CCDDEE");page.Margin=new Thickness(20,10,20,10);Add(nav,page);
            var next=ActionButton("下一页",()=>{trailPage++;Navigate(1);});next.IsEnabled=trailPage+1<pages;Add(nav,next);
            Add(Body,nav);
        }
    }
    void PickBook(TravelBook book){
        DialogStart("换一本手札","只切换这里的手札，不改变游戏选用的服务器。");
        Action<string,string> choice=(id,label)=>{
            var b=ActionButton("",()=>{trailKey=id;trailPage=0;Dismiss();Navigate(1);});
            b.Content=Copy(label,15,id==trailKey?"#FFD47B":"#DFE9FF",id==trailKey);
            b.Margin=new Thickness(0,4,0,4);Add(Dialog,b);
        };
        choice("default","默认游戏");
        int order=0;
        foreach(var s in prefs.servers)choice(s.id,(++order)+"   ·   "+s.name);
        foreach(var old in book.Items.Where(e=>e.Book!="default"&&!prefs.servers.Any(s=>s.id==e.Book)).GroupBy(e=>e.Book))
            choice(old.Key,(++order)+"   ·   "+old.First().Label+"（已移除）");
        DialogActions(ActionButton("取消",Dismiss));
    }
    void EditFootprint(TravelBook book,Footprint old,string label,string[] draft=null){
        bool create=old==null;
        string key=trailKey;
        DialogStart(create?"记一笔":"编辑足迹",label+"   ·   只存本机，不会发给其他玩家。");
        var place=Field("地名",create?"":old.Place,48);
        var date=Field("日期   ·   年-月-日",create?Footprint.Format(DateTime.Today):old.Day,10);
        var point=Field("坐标 X Y Z（选填）   ·   例如 128 64 -32",create?"":old.Point,48);
        var note=Field("留言（选填）",create?"":old.Note,600);
        note.AcceptsReturn=true;note.TextWrapping=TextWrapping.Wrap;
        note.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;note.Height=74;
        if(draft!=null){place.Text=draft[0];date.Text=draft[1];point.Text=draft[2];note.Text=draft[3];}
        var hint=Copy("",13,"#FFD08A");hint.Visibility=Visibility.Collapsed;Add(Dialog,hint);
        Action<string> warn=s=>{hint.Text=s;hint.Visibility=Visibility.Visible;hint.BringIntoView();};
        var cancel=ActionButton("取消",Dismiss);
        var save=ActionButton("保存",()=>{
            var entry=new Footprint{Book=key,Label=label,Day=date.Text.Trim(),Place=place.Text.Trim(),
                Point=point.Text.Trim(),Note=note.Text.Trim(),Id=create?Guid.NewGuid().ToString("N"):old.Id};
            string warning=entry.Validate();
            if(warning!=null){warn(warning);return;}
            if(create&&book.Items.Length>=1200){warn("本机已存满 1200 条足迹，请先整理。");return;}
            try{book.Commit(old,entry);}
            catch{warn("未保存。请检查本机目录或重新打开手札，原记录已保留。");return;}
            trailPage=book.Items.Count(e=>e!=old&&e.Book==key&&String.CompareOrdinal(e.Day,entry.Day)>0)/PageSize;
            Dismiss();Navigate(1);
        },true);
        if(create)DialogActions(cancel,save);
        else{
            var remove=ActionButton("删除",()=>{
                string[] edits={place.Text,date.Text,point.Text,note.Text};
                DialogStart("删除「"+old.Place+"」？","将永久删除这条本机足迹。");
                DialogActions(ActionButton("确认删除",()=>{
                    try{book.Commit(old,null);}
                    catch{Notice("未删除","请重新打开手札后再试。");return;}
                    Dismiss();Navigate(1);
                }),ActionButton("取消",()=>EditFootprint(book,old,label,edits),true));
            });
            DialogActions(remove,cancel,save);
        }
        place.Focus();
    }
}
}
