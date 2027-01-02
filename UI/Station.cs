using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Starpost {
sealed partial class MainWindow {
    static string L(string zh,string en){return I18n.IsEnglish?en:zh;}
    static TextBlock Line(string text,double size,Brush color,bool bold=false){
        return I18n.Raw(HomeText(text,size,color,bold,false));
    }
    static T TagAs<T>(T x,string id) where T:FrameworkElement {
        AutomationProperties.SetAutomationId(x,id);return x;
    }
    static T AtRight<T>(Panel host,T x) where T:FrameworkElement{
        DockPanel.SetDock(x,Dock.Right);x.VerticalAlignment=VerticalAlignment.Center;Add(host,x);return x;
    }
    Button Act(string id,string label,Action run,string style="quiet"){
        var b=I18n.Raw(DsButton("",run,style)); b.Content=label;TagAs(b,id);
        AutomationProperties.SetName(b,label);return b;
    }
    static TextBlock IconMark(string symbol,double size,Brush fg){
        var el=Line(symbol,size,fg);el.FontFamily=new FontFamily("Segoe MDL2 Assets");
        el.LineHeight=Double.NaN;el.VerticalAlignment=VerticalAlignment.Center;return el;
    }
    static Border Rule(UIElement item,int v=10){
        return new Border{Child=item,Padding=new Thickness(1,v,1,v),BorderBrush=Palette.Border(),BorderThickness=new Thickness(0,0,0,1)};
    }
    static int TabIndexFor(int n){return n==7?0:n==8?1:n==3?2:n==6?4:3;}
    // A one-way override lets the offline review exercise the reduced-motion path
    // without ever enabling movement against a system preference.
    static bool reducedMotion=false;
    static bool Motion {get{return !reducedMotion&&SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;}}
    static void HoverStation(object sender,MouseEventArgs e){
        var button=(Button)sender;
        if(!button.IsEnabled||button.Template==null||button.IsPressed||!Motion)return;
        var wash=button.Template.FindName("Tint",button) as Border;
        if(wash==null)return;
        bool enter=e.RoutedEvent==MouseEnterEvent;
        wash.BeginAnimation(OpacityProperty,new DoubleAnimation(enter?0:.19,enter ? .19 : 0,TimeSpan.FromMilliseconds(95)){
            FillBehavior=FillBehavior.Stop,EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut}
        });
    }
    static MainWindow(){
        EventManager.RegisterClassHandler(typeof(Button),PreviewMouseLeftButtonDownEvent,new MouseButtonEventHandler(TouchResponse),true);
        EventManager.RegisterClassHandler(typeof(Button),MouseEnterEvent,new MouseEventHandler(HoverStation));
        EventManager.RegisterClassHandler(typeof(Button),MouseLeaveEvent,new MouseEventHandler(HoverStation));
    }
    static void Slide(FrameworkElement target,int direction,bool vertical=false){
        target.BeginAnimation(OpacityProperty,null);
        var t=new TranslateTransform();target.RenderTransform=t;
        if(!Motion||direction==0)return;
        var ease=new CubicEase{EasingMode=EasingMode.EaseOut};
        t.BeginAnimation(vertical?TranslateTransform.YProperty:TranslateTransform.XProperty,new DoubleAnimation(19*direction,0,TimeSpan.FromMilliseconds(184)){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
        target.BeginAnimation(OpacityProperty,new DoubleAnimation(.66,1,TimeSpan.FromMilliseconds(162)){EasingFunction=ease,FillBehavior=FillBehavior.Stop});
    }
    static void TouchResponse(object sender,InputEventArgs e){
        if(!Motion)return;
        var node=(sender as Button)??e.OriginalSource as DependencyObject;
        while(node is Visual && !(node is Button))node=VisualTreeHelper.GetParent(node);
        var b=node as Button;if(b==null||!b.IsEnabled||VisualTreeHelper.GetChildrenCount(b)==0)return;
        var face=VisualTreeHelper.GetChild(b,0) as Grid;if(face==null)return;
        var wash=b.Template.FindName("Tint",b) as Border;
        if(wash!=null)wash.BeginAnimation(OpacityProperty,null);
        var effect=face.RenderTransform as TranslateTransform;
        if(effect==null||effect.IsFrozen)face.RenderTransform=effect=new TranslateTransform();
        effect.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(1.6,0,TimeSpan.FromMilliseconds(105)){EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }
    void PaintStation(){
        view.Resources["StationFocus"]=Palette.AccentText();
        UI<Border>("PageSide").Background=Palette.Surface();UI<Border>("PageSide").BorderBrush=Palette.Border();
        UI<Border>("HeaderRule").Background=Palette.Border();
        UI<Border>("PlanFrame").Background=Palette.Surface();
        UI<Border>("PlanFrame").BorderBrush=Palette.BorderStrong();
        UI<Border>("ShelfFrame").Background=Palette.Surface();
        UI<Border>("ShelfFrame").BorderBrush=Palette.Border();
        UI<Border>("GameFocusFrame").Background=Palette.Bg();
        UI<Border>("QueryFrame").Background=Palette.Field();
        UI<Border>("QueryFrame").BorderBrush=Palette.Border();
        UI<TextBox>("ShelfQuery").Foreground=UI<TextBox>("ShelfQuery").CaretBrush=Palette.Text();
        LabelOf("QueryHint").Foreground=LabelOf("CountLabel").Foreground=Palette.Subtle();
        LabelOf("ShelfLabel").Foreground=LabelOf("BrandWord").Foreground=Palette.Text();
        LabelOf("LibraryMessage").Foreground=Palette.Muted();
        foreach(var key in new[]{"NewGame","ImportGame"}){Btn(key).Background=Palette.CardAlt();Btn(key).BorderBrush=Palette.Border();Btn(key).Foreground=Palette.Text();}
        Btn("ArchiveTab").Foreground=Btn("RefreshShelf").Foreground=Palette.Muted();
        UI<Border>("Selected").Background=Palette.AccentBorder();
    }
    void Fit(double w,double h){
        w=w*100/Math.Max(80,prefs.uiScale);
        bool small=w<975,tiny=w<735;
        UI<Border>("PageSide").Width=w<720?156:w<930?192:238;
        if(tab==6||tab==3)UI<Border>("PageSide").Width=Math.Max(190,Math.Min(316,w*.244));
        UI<Grid>("Header").Margin=new Thickness(small?10:24,0,small?6:14,0);
        ShowUI("BrandWord",!small);ShowUI("AccountName",!small);
        LabelOf("AccountName").MaxWidth=92;
        foreach(var key in new[]{"Minimize","Maximize","Exit"}){
            Btn(key).Width=tiny?27:37;Btn(key).Padding=new Thickness(tiny?4:8,5,tiny?4:8,5);
        }
        var taskButton=Btn("Tasks");
        if(tiny){
            taskButton.Content=IconMark("\uE9F9",15,Palette.Text());
            taskButton.Padding=new Thickness(5);Btn("Profile").Padding=new Thickness(4);
        }else{
            taskButton.Padding=new Thickness(7,6,7,6);Btn("Profile").Padding=new Thickness(5,5,8,5);
            taskButton.Content=L("任务","Tasks");
        }
        taskButton.ToolTip=L("查看任务","View tasks");
        AutomationProperties.SetName(taskButton,L("任务","Tasks"));
        LabelOf("QueryHint").Text=L("搜索版本","Search versions");
        AutomationProperties.SetName(UI<TextBox>("ShelfQuery"),LabelOf("QueryHint").Text);
        Btn("NewGame").Content=L("＋ 新建版本","+ New");Btn("ImportGame").Content=L("导入","Import");
        I18n.Raw(Btn("NewGame"));I18n.Raw(Btn("ImportGame"));
        var titles=new[]{L("游戏库","Library"),L("下载","Downloads"),L("多人联机","Multiplayer"),L("设置","Settings")};
        double width=tiny?(I18n.IsEnglish?76:64):I18n.IsEnglish?102:92;
        int selected=TabIndexFor(tab),i=0;
        foreach(var key in new[]{"PlayTab","DownloadTab","ServerTab","SettingsTab"}){
            var b=I18n.Raw(Btn(key));b.Content=titles[i];b.Width=width;b.FontSize=tiny?12:15;
            b.Foreground=selected==i?Palette.AccentText():Palette.Muted();b.Padding=new Thickness(0);i++;
        }
        UI<Border>("Selected").Margin=new Thickness((width-28)/2+width*selected,0,0,0);
        ((ColumnDefinition)view.FindName("ShelfColumn")).Width=new GridLength(manageId!=null?0:Math.Max(191,Math.Min(316,w*.244)));
        UI<Border>("ShelfFrame").Padding=new Thickness(small?8:16,12,small?8:16,12);
        UI<StackPanel>("PageHeaderHost").Margin=new Thickness(small?18:38,16,small?18:38,8);
        Body.Margin=new Thickness(small?18:38,2,small?10:30,18);
    }
    TextBox modFilter;
    Button mainAction;
    GameProfile visibleProfile;
    void WireStation(){
        ConnectLibrary();WireFocus();
        view.PreviewMouseDown+=(s,e)=>{
            var drawer=UI<Grid>("TaskPanelHost");if(drawer.IsVisible&&!drawer.IsMouseOver&&!Btn("Tasks").IsMouseOver)HideTasks350();
        };

        On("PlayTab",()=>{if(manageId!=null&&tab==7)LeaveManagement();else{manageId=null;Navigate(7);}});
        On("DownloadTab",()=>Navigate(8));On("ServerTab",()=>Navigate(3));
        On("SettingsTab",()=>Navigate(2));On("Profile",()=>{
            if(tab==7&&visibleProfile!=null&&!CommitTarget(visibleProfile))return;
            Navigate(6);
        });On("Tasks",ShowTasks);
        On("TaskPanelClose",HideTasks350);
        var field=UI<TextBox>("ShelfQuery");
        

        PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Space||e.Key==Key.Enter)TouchResponse(s,e);
            if(e.Key==Key.Escape){
                var combo=e.OriginalSource as ComboBox;
                if(combo!=null&&combo.IsDropDownOpen)return;
                e.Handled=true;if(!e.IsRepeat)StationBack();return;
            }
            if(e.Key==Key.F5&&!OverlayVisible&&work==null&&reloadSuggestion!=null&&
               (tab==7&&manageId!=null&&manageProTab=="launch"||tab==2&&settingsSection=="launch")){
                reloadSuggestion();e.Handled=true;return;
            }
            if(!OverlayVisible&&work==null&&tab!=7&&e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control&&objectQuery!=null&&objectQuery.IsVisible){
                objectQuery.Focus();objectQuery.SelectAll();e.Handled=true;return;
            }
            if(OverlayVisible||work!=null||tab!=7)return;
            if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){
                var box=manageId==null?field:modFilter;
                if(box!=null&&box.IsVisible){box.Focus();box.SelectAll();e.Handled=true;}
            }
            if(manageId!=null)return;
            if(e.Key==Key.Enter&&field.IsKeyboardFocused&&visibleProfile!=null){
                SetProfile(visibleProfile.id,inArchive);
                var primary=mainAction;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded,new Action(()=>{
                    if(primary!=null&&primary==mainAction&&primary.IsVisible&&!OverlayVisible){primary.Focus();primary.BringIntoView();}
                }));
                e.Handled=true;
            }
            if((e.Key==Key.Down||e.Key==Key.Up)&&(field.IsKeyboardFocused||UI<StackPanel>("Shelf").IsKeyboardFocusWithin)){
                var list=UI<StackPanel>("Shelf").Children.OfType<Button>().ToList();if(list.Count==0)return;
                int index=list.FindIndex(b=>b.IsKeyboardFocused);
                int next=Math.Max(0,Math.Min(list.Count-1,index+(e.Key==Key.Down?1:-1)));
                list[next].Focus();list[next].BringIntoView();e.Handled=true;
            }
        };
    }
    // Back resolves only the visible modal. Stop buttons own cancellation.
    Action modalBack;
    void StationBack(){
        if(OverlayVisible){
            var back=modalBack;if(back!=null)back();else Dismiss();
        }else if(UI<Grid>("TaskPanelHost").IsVisible)HideTasks350();
        else if(work!=null||portalOp!=null)return;

        else if(tab==7&&manageId!=null&&marking){EndSelection();RefreshShelf();}
        else if(tab!=7)Navigate(7);
        else if(manageId!=null)LeaveManagement();
        else if(UI<TextBox>("ShelfQuery").Text!="")ClearShelfQuery();
        else if(inArchive){inArchive=false;RefreshShelf();}
    }
}
}
