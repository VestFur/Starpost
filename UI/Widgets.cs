using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    static readonly ControlTemplate SwitchTemplate=(ControlTemplate)XamlReader.Parse(
        @"<ControlTemplate TargetType='CheckBox' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>
        <Grid Background='Transparent' Height='30'>
          <StackPanel Orientation='Horizontal' VerticalAlignment='Center'>
            <ContentPresenter ContentSource='Content' VerticalAlignment='Center' Margin='2,0,9,0'/>
            <Border Name='Pill' Width='38' Height='21' CornerRadius='11' Background='{TemplateBinding Background}' BorderThickness='1' BorderBrush='{TemplateBinding BorderBrush}'>
             <Ellipse Name='Knob' Width='13' Height='13' Margin='3,0' HorizontalAlignment='Left' Fill='{TemplateBinding Foreground}'/>
            </Border>
          </StackPanel>
          <Border Name='Ring' BorderThickness='1' BorderBrush='{DynamicResource StationFocus}' Visibility='Collapsed' CornerRadius='5' IsHitTestVisible='False'/>
        </Grid>
        <ControlTemplate.Triggers>
          <Trigger Property='IsChecked' Value='True'>
           <Setter TargetName='Pill' Property='Background' Value='{DynamicResource SwitchOn}'/>
           <Setter TargetName='Pill' Property='BorderBrush' Value='{DynamicResource SwitchOn}'/>
           <Setter TargetName='Knob' Property='HorizontalAlignment' Value='Right'/>
           <Setter TargetName='Knob' Property='Fill' Value='{DynamicResource SwitchInk}'/>
          </Trigger>
          <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Pill' Property='BorderBrush' Value='{DynamicResource StationFocus}'/></Trigger>
          <Trigger Property='IsPressed' Value='True'><Setter TargetName='Pill' Property='Opacity' Value='.7'/></Trigger>
          <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.52'/></Trigger>
        </ControlTemplate.Triggers></ControlTemplate>");
    CheckBox Switch(string id,string text,bool on,Action<bool> changed=null){
        view.Resources["SwitchOn"]=Palette.Accent();
        view.Resources["SwitchInk"]=Palette.AccentInk();
        var c=TagAs(new CheckBox{IsChecked=on,Content=text,FontSize=13,VerticalAlignment=VerticalAlignment.Center,
            Background=Palette.CardAlt(),BorderBrush=Palette.BorderStrong(),Foreground=Palette.Text(),Cursor=Cursors.Hand,
            Template=SwitchTemplate},""+id);
        AutomationProperties.SetName(c,text==""?id:text);
        if(changed!=null){c.Checked+=(s,e)=>changed(true);c.Unchecked+=(s,e)=>changed(false);}
        return c;
    }
    ComboBox Choice(string key,string[] options,int index,double width,Action<int> change){
        var c=TagAs(ProCombo(options,index,change),key);c.MinWidth=width;c.Width=width;c.FontSize=13;
        c.MaxDropDownHeight=230;return c;
    }
    Grid SearchField(string key,string text,string placeholder,Action<string> change,out TextBox input){
        var field=new Grid{VerticalAlignment=VerticalAlignment.Center};
        var box=input=TagAs(ProField(text,90),key+".search");
        box.Padding=new Thickness(31,7,29,7);box.MinHeight=34;box.MinWidth=0;
        AutomationProperties.SetName(box,placeholder);Add(field,box);
        var tip=Line(placeholder,13,Palette.Subtle());tip.Margin=new Thickness(31,0,5,0);
        tip.IsHitTestVisible=false;tip.VerticalAlignment=VerticalAlignment.Center;Add(field,tip);
        var icon=IconMark("\uE721",13,Palette.Muted());icon.Margin=new Thickness(10,0,0,0);
        icon.IsHitTestVisible=false;icon.HorizontalAlignment=HorizontalAlignment.Left;Add(field,icon);
        var clear=Act(key+".clear","×",()=>{box.Clear();box.Focus();});clear.Padding=new Thickness(8,0,8,0);
        clear.HorizontalAlignment=HorizontalAlignment.Right;clear.MinHeight=28;clear.ToolTip=L("清空搜索","Clear");Add(field,clear);
        Action update=()=>{tip.Visibility=box.Text==""?Visibility.Visible:Visibility.Collapsed;clear.Visibility=box.Text==""?Visibility.Collapsed:Visibility.Visible;};
        update();box.TextChanged+=(s,e)=>{update();change(box.Text);};
        return field;
    }
    static Border ListPlate(UIElement content){
        return new Border{BorderBrush=Palette.Border(),Background=Palette.Surface(),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(9),Child=content,Padding=new Thickness(10,6,10,4)};
    }
    void Concurrency(Panel host){
        var count=TagAs(Line(prefs.downloadThreads.ToString(),14,Palette.Text(),true),"dl.value");count.Width=25;
        count.TextAlignment=TextAlignment.Right;count.VerticalAlignment=VerticalAlignment.Center;
        var slider=TagAs(new Slider{Minimum=1,Maximum=16,Value=prefs.downloadThreads,IsSnapToTickEnabled=true,TickFrequency=1,
            Width=136,VerticalAlignment=VerticalAlignment.Center,IsMoveToPointEnabled=true},"dl.threads");
        AutomationProperties.SetName(slider,L("并发任务数","Concurrency"));
        var strip=new StackPanel{Orientation=Orientation.Horizontal};Add(strip,slider);Add(strip,count);
        slider.ValueChanged+=(s,e)=>{count.Text=((int)Math.Round(slider.Value)).ToString();};
        Action save=()=>{int v=(int)Math.Round(slider.Value);if(v!=prefs.downloadThreads&&slider.IsVisible)ProSave(()=>prefs.downloadThreads=v,"已保存",false);};
        slider.PreviewKeyUp+=(s,e)=>save();
        slider.LostMouseCapture+=(s,e)=>save();
        slider.LostKeyboardFocus+=(s,e)=>{if(tab==2||tab==8)save();};
        Setting(host,L("并发任务数","Concurrency"),null,strip);
    }
}
}
