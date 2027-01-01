using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    StackPanel HeaderHost { get { return UI<StackPanel>("PageHeaderHost"); } }
    StackPanel FooterHost { get { return UI<StackPanel>("PageFooter"); } }
    Border FooterBorder { get { return UI<Border>("PageFooterHost"); } }
    void BeginPage(string title,string caption,params UIElement[] actions){
        Body.Children.Clear(); HeaderHost.Children.Clear(); FooterHost.Children.Clear(); FooterBorder.Visibility=Visibility.Collapsed;
        var row=new DockPanel{Margin=new Thickness(0,2,0,4)};
        var right=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center};
        foreach(var a in actions){ if(a is FrameworkElement) ((FrameworkElement)a).Margin=new Thickness(8,0,0,0); right.Children.Add(a); }
        if(actions.Length>0){DockPanel.SetDock(right,Dock.Right);row.Children.Add(right);}
        var texts=new StackPanel();
        var t=HomeText(I18n.T(title),26,Palette.Text(),true,false); texts.Children.Add(t);
        if(!String.IsNullOrEmpty(caption)){ var c=HomeText(I18n.T(caption),13,Palette.Muted()); c.Margin=new Thickness(0,4,0,0); texts.Children.Add(c); }
        row.Children.Add(texts); HeaderHost.Children.Add(row);
        PageScrollTop();
    }
    void PageScrollTop(){ var s=UI<ScrollViewer>("PageScroll"); if(s!=null)s.ScrollToTop(); }
    void SetFooter(params UIElement[] items){
        FooterHost.Children.Clear(); if(items.Length==0){FooterBorder.Visibility=Visibility.Collapsed;return;}
        FooterBorder.Visibility=Visibility.Visible; var row=new DockPanel(); var right=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        foreach(var it in items){ if(it is FrameworkElement)((FrameworkElement)it).Margin=new Thickness(8,0,0,0); right.Children.Add(it); }
        DockPanel.SetDock(right,Dock.Right); row.Children.Add(right); FooterHost.Children.Add(row);
    }
    Button DsButton(string label,Action action,string kind="secondary"){
        var b=new Button{Content=I18n.T(label),VerticalAlignment=VerticalAlignment.Center,HorizontalContentAlignment=HorizontalAlignment.Center};
        if(kind=="primary")b.Style=(Style)view.Resources["Gold"];
        else if(kind=="quiet")b.Style=(Style)view.Resources["Ghost"];
        else if(kind=="link")b.Style=(Style)view.Resources["Link"];
        else if(kind=="danger")b.Style=(Style)view.Resources["Danger"];
        if(action!=null)b.Click+=(s,e)=>action();
        return b;
    }
    Border Card350(UIElement child,Thickness? padding=null,bool subtle=false){
        return new Border{Background=subtle?Palette.CardAlt():Palette.Card(),BorderBrush=Palette.Border(),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(12),Padding=padding??new Thickness(16,14,16,14),Margin=new Thickness(0,0,0,12),Child=child};
    }
    Border StatusPill(string text,Brush fg,Brush bg){
        return new Border{Background=bg,BorderBrush=fg,BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(10),Padding=new Thickness(8,3,8,3),Child=HomeText(I18n.T(text),11,fg,true,false),HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center};
    }
    Button Nav350(string label,Action run,bool selected){
        var b=DsButton(label,run,"quiet");
        b.HorizontalContentAlignment=HorizontalAlignment.Left; b.HorizontalAlignment=HorizontalAlignment.Stretch;
        b.Padding=new Thickness(13,9,12,9); b.Margin=new Thickness(0,0,0,4); b.MinHeight=38; b.FontSize=14;
        b.Background=selected?Palette.AccentSoft():Brushes.Transparent; b.Foreground=selected?Palette.AccentText():Palette.Muted();
        b.BorderBrush=selected?Palette.B(Palette.AccentBorderHex):Brushes.Transparent; b.BorderThickness=selected?new Thickness(3,0,0,0):new Thickness(0);
        b.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
        return b;
    }
    Button ChoiceChip(string label,bool selected,Action run){
        var b=DsButton(label,run,selected?"primary":"secondary");
        b.Margin=new Thickness(0,0,7,7); b.Padding=new Thickness(13,6,13,6); b.MinHeight=34; b.FontSize=13; b.FontWeight=selected?FontWeights.SemiBold:FontWeights.Normal;
        return b;
    }
    void SectionLabel(Panel host,string text,double top=14){
        var t=HomeText(I18n.T(text),13,Palette.Subtle(),true); t.Margin=new Thickness(0,top,0,7); host.Children.Add(t);
    }
    void FieldRow(Panel host,string label,UIElement control,string hint=null){
        var block=new StackPanel{Margin=new Thickness(0,0,0,11)};
        var l=HomeText(I18n.T(label),12,Palette.Muted(),true); l.Margin=new Thickness(0,0,0,4); block.Children.Add(l); block.Children.Add(control);
        if(!String.IsNullOrEmpty(hint)){var h=HomeText(I18n.T(hint),12,Palette.Subtle());h.Margin=new Thickness(0,4,0,0);block.Children.Add(h);}
        host.Children.Add(block);
    }
    void EmptyState(Panel host,string title,string note,string actionLabel=null,Action action=null){
        var s=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(0,28,0,28)};
        var t=HomeText(I18n.T(title),17,Palette.Text(),true);t.HorizontalAlignment=HorizontalAlignment.Center;s.Children.Add(t);
        var n=HomeText(I18n.T(note),13,Palette.Muted());n.HorizontalAlignment=HorizontalAlignment.Center;n.TextAlignment=TextAlignment.Center;n.Margin=new Thickness(0,5,0,10);n.MaxWidth=460;s.Children.Add(n);
        if(action!=null){var b=DsButton(actionLabel,action,"primary");b.HorizontalAlignment=HorizontalAlignment.Center;s.Children.Add(b);}
        host.Children.Add(s);
    }
}
}