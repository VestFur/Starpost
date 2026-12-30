#if REVIEW
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Starpost {
sealed partial class MainWindow {
    static void Require(bool ok,string desc){
        if(!ok)throw new Exception(desc);
        Console.WriteLine("PASS "+desc);
    }
    static IEnumerable<T> VisibleChildren<T>(DependencyObject e) where T:DependencyObject{
        if(e is T)yield return (T)e;
        foreach(var c in LogicalTreeHelper.GetChildren(e).OfType<DependencyObject>())
            foreach(var item in VisibleChildren<T>(c))yield return item;
    }
    static void Click(Button b){
        if(!b.IsEnabled)throw new Exception("disabled action");
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    void Press(string text){
        Click(VisibleChildren<Button>(OverlayVisible?Dialog:Body).First(b=>{
            var label=b.Content as TextBlock;return (label==null?(string)b.Content:label.Text)==text;
        }));
    }
    bool Shows(string s){return VisibleChildren<TextBlock>(Body).Any(x=>x.Text.Contains(s));}
    TextBox[] Fields(){return Dialog.Children.OfType<TextBox>().ToArray();}
    void Shot(string id,int w=1240,int h=760){
        Fit(w,h);
        var size=new Size(w,h);view.Measure(size);view.Arrange(new Rect(size));view.UpdateLayout();
        var bmp=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bmp.Render(view);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
        using(var file=File.Create(System.IO.Path.Combine(Base,id+".png")))enc.Save(file);
    }
    void TryEntry(string name,string date,string xyz,string text){
        Press("记一笔");
        var boxes=Fields();
        boxes[0].Text=name;boxes[1].Text=date;boxes[2].Text=xyz;boxes[3].Text=text;
        Press("保存");
    }
    static TravelBook Reload(){return new TravelBook(TravelHome);}
    void JournalReview(){
        Click(Btn("SocialTab"));Shot("Empty");
        Require(Shows("群星足迹")&&!Directory.Exists(TravelHome),"community before sign-in, no writes");
        Press("联机指南");Require(Shows("第一次开服"),"guide preserved");
        Press("返回群星足迹");Press("记一笔");Press("取消");
        Require(!Directory.Exists(TravelHome),"cancel writes nothing");
        TryEntry("","2026-12-29","","");Require(OverlayVisible,"reject blank place");
        Fields()[0].Text="港口";Fields()[1].Text="2026-02-29";Press("保存");
        Require(OverlayVisible,"reject invalid date");
        Fields()[1].Text="2026-12-29";Fields()[2].Text="4 3";Press("保存");
        Require(OverlayVisible,"reject partial coordinates");
        Fields()[2].Text="";Press("保存");
        Require(Shows("港口")&&Reload().Items.Length==1,"save optional fields empty");
        var a=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="夜航 · 示例",version="",source="",address="a.example.invalid"};
        var b=new ServerEntry{id=Guid.NewGuid().ToString("N"),name=a.name,version="",source="",address="b.example.invalid"};
        prefs.servers.Add(a);prefs.servers.Add(b);prefs.selected=a.id;NormalizeServers();
        Navigate(0);Navigate(1);Require(!Shows("港口"),"default book isolated");
        TryEntry("海边的风车","2026-12-27","-128, 72, 340","从码头往北，沿着白桦木栈道一直走。");
        TryEntry("山脚下的驿站","2026-12-29","","带了一袋小麦，换到一张标着海底遗迹的地图。");
        TryEntry("松林瞭望台","2026-12-30","215 108 -46","傍晚站在屋顶，能看见山谷里的灯一盏盏亮起来。");
        Require(Reload().Items.Length==4&&Shows("215  108  -46")&&!Shows("港口"),"per-server round trip");
        Shot("Journal");Shot("JournalSmall",824,510);Press("编辑");Shot("Edit");Shot("EditSmall",824,510);
        Require(UI<ScrollViewer>("DialogScroll").ScrollableHeight<1,"small-window actions fit without scrolling");
        Fields()[3].Text="云海";Press("保存");
        Require(Shows("云海")&&!Shows("山谷里的灯"),"edit persists");
        Press("编辑");Fields()[3].Text="草稿";Press("删除");Press("取消");
        Require(Fields()[3].Text=="草稿","cancel deletion keeps unsaved edits");Press("取消");
        Require(Shows("云海")&&Reload().Items.Length==4,"cancel deletion");
        Press("换一本");Press("2   ·   "+b.name);
        Require(!Shows("云海")&&SelectedServer==a&&trailKey==b.id,"same names separated, no game switch");
        TryEntry("小路","2026-12-30","","探路");
        Press("编辑");Press("删除");Press("确认删除");
        Require(Reload().Items.Length==4&&!Shows("小路"),"confirmed deletion");
        a.name="新名字";Navigate(0);Navigate(1);
        Require(Shows("新名字")&&Shows("云海"),"rename preserves book");
        prefs.servers.Remove(a);prefs.selected=null;Navigate(0);Navigate(1);
        Press("换一本");Press("2   ·   夜航 · 示例（已移除）");
        Require(Shows("云海")&&!Shows("港口"),"removed server still readable");
        var before=Reload();
        var w=new MainWindow(true);w.Navigate(1);
        Require(w.Shows("港口")&&!w.Shows("云海"),"fresh window from saved file");
        for(int i=0;i<8;i++)w.TryEntry("山谷"+i,"2026-12-30","","");
        w.Press("下一页");Require(w.Shows("港口"),"pagination");w.Press("上一页");
        bool held=false;
        try{before.Commit(before.Items[0],null);}catch(IOException){held=true;}
        Require(held&&Reload().Items.Length==12,"stale editor rejected");
        string filename=System.IO.Path.Combine(TravelHome,"footprints-v1.dat");
        byte[] bytes=File.ReadAllBytes(filename);
        Require(!Encoding.UTF8.GetString(bytes).Contains("云海")&&Directory.GetFiles(TravelHome).Length==1,
            "protected single file, no plaintext copies");
        bytes[bytes.Length/2]^=1;File.WriteAllBytes(filename,bytes);
        w.Navigate(1);
        Require(w.Shows("未能打开手札")&&bytes.SequenceEqual(File.ReadAllBytes(filename)),"corruption preserves original bytes");
        File.Delete(filename);Directory.Delete(TravelHome);
    }
    static int Screens(){
        try{
            Require(CheckDistribution(),"preview configuration");
#if !TRAIL_PREVIEW
            new MainWindow(true).ReviewPlayer();
#endif
            var w=new MainWindow(true);w.Shot("Home");w.JournalReview();return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex.ToString());return 1;}
    }
}
}
#endif
