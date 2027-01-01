using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Starpost {
static class Appearance {
    public static bool Light;
    public static string Accent="#FFCF77";
    public static string NormalizeAccent(string value) {
        if(value=="gold")return "#FFCF77";if(value=="sky")return "#6EC8FF";if(value=="mint")return "#72E0B5";if(value=="rose")return "#FF91AF";
        return "#FFCF77";
    }
    public static string Map(string text) {
        if(!Light)return text;
        try {
            var c=(Color)ColorConverter.ConvertFromString(text);
            if(c.A==0)return "#00000000";
            double r=c.R/255.0,g=c.G/255.0,b=c.B/255.0;
            double lum=0.2126*r+0.7152*g+0.0722*b;
            double rr,gg,bb;
            if(c.A<255) {
                if(lum<0.36) { rr=0.86+(r-lum)*0.45; gg=0.87+(g-lum)*0.45; bb=0.90+(b-lum)*0.45; }
                else { rr=0.17+(r-lum)*0.25; gg=0.22+(g-lum)*0.25; bb=0.32+(b-lum)*0.25; }
            } else if(lum<0.36) {
                rr=0.86+(r-lum)*0.45; gg=0.87+(g-lum)*0.45; bb=0.90+(b-lum)*0.45;
            } else {
                rr=0.28+(r-lum)*0.55; gg=0.28+(g-lum)*0.55; bb=0.28+(b-lum)*0.55;
            }
            int R8=Math.Max(0,Math.Min(255,(int)Math.Round(rr*255)));
            int G8=Math.Max(0,Math.Min(255,(int)Math.Round(gg*255)));
            int B8=Math.Max(0,Math.Min(255,(int)Math.Round(bb*255)));
            return String.Format("#{0:X2}{1:X2}{2:X2}{3:X2}",c.A,R8,G8,B8);
        } catch { return "#1B2436"; }
    }
}
sealed partial class MainWindow {
    Brush focusDark, focusDarkBorder;
    void ApplyAppearance() {
        string theme=String.IsNullOrEmpty(prefs.theme)?"dark":prefs.theme;
        Appearance.Light=theme=="light";
        Appearance.Accent=Appearance.NormalizeAccent(prefs.accent);
        var root=view;if(root==null)return;
        var backdrop=view.FindName("Backdrop") as Image;if(backdrop!=null)backdrop.Visibility=Appearance.Light?Visibility.Collapsed:Visibility.Visible;
        foreach(var overlayName in new[]{"BackdropLeft","BackdropRight"}){var overlay=view.FindName(overlayName) as System.Windows.Shapes.Rectangle;if(overlay!=null)overlay.Visibility=Appearance.Light?Visibility.Collapsed:Visibility.Visible;}
        var focus=view.FindName("GameFocusFrame") as Border;if(focus!=null){if(focusDark==null){focusDark=focus.Background;focusDarkBorder=focus.BorderBrush;}focus.Background=Appearance.Light?Palette.B(Palette.CardHex):focusDark;focus.BorderBrush=Appearance.Light?Palette.Border():focusDarkBorder;}
        var focusArt=view.FindName("GameFocusArt") as FrameworkElement;if(focusArt!=null)focusArt.Visibility=Appearance.Light?Visibility.Collapsed:Visibility.Visible;
        var content=view.FindName("ContentView") as Border;
        var pageFooter=view.FindName("PageFooterHost") as Border;if(pageFooter!=null){pageFooter.Background=Appearance.Light?Palette.Card():Palette.B("#F20B1426");pageFooter.BorderBrush=Palette.Border();}
        var taskCard=view.FindName("TaskPanelCard") as Border;if(taskCard!=null){taskCard.Background=Appearance.Light?Palette.Card():Palette.B("#F7142037");taskCard.BorderBrush=Palette.BorderStrong();}
        var dialogCard=view.FindName("DialogCard") as Border;if(dialogCard!=null){dialogCard.Background=Palette.Surface();dialogCard.BorderBrush=Palette.BorderStrong();}
        var taskTitle=view.FindName("TaskPanelTitle") as TextBlock;if(taskTitle!=null)taskTitle.Foreground=Palette.Text();
        var taskHint=view.FindName("TaskPanelHint") as TextBlock;if(taskHint!=null)taskHint.Foreground=Palette.Muted();
        ApplyButtonStyles();
        ApplyComboStyles();
        ApplyInputStyles();
        RepaintShell();
        root.Background=Palette.Bg();
        if(content!=null){content.Background=Palette.Surface();content.BorderBrush=Palette.Border();}
        var selected=view.FindName("Selected") as Border;if(selected!=null)selected.Background=Palette.Accent();
        int scale=prefs.uiScale;if(scale<80||scale>140)scale=100;
        root.LayoutTransform=scale==100?(Transform)Transform.Identity:new ScaleTransform(scale/100.0,scale/100.0);
    }
    static SolidColorBrush Brushed(string hex) {var b=(SolidColorBrush)new BrushConverter().ConvertFromString(Appearance.Map(hex));b.Freeze();return b;}
    static Brush BrushFrom(string hex) {return Brushed(hex);}
    void AppearanceDialog() {
        DialogStart("外观","选择深浅主题、强调色与界面缩放。修改后立即应用，阅读与对比度以实际界面为准。");
        string chosenTheme=String.IsNullOrEmpty(prefs.theme)?"dark":prefs.theme;
        int chosenScale=prefs.uiScale<80||prefs.uiScale>140?100:prefs.uiScale;
        string chosenAccent=Appearance.NormalizeAccent(prefs.accent);
        var groups=new System.Collections.Generic.List<Button[]>();
        var themeRow=new WrapPanel{Margin=new Thickness(0,6,0,8)};Add(Dialog,Copy("主题",14,"#D3E2F8"));Add(Dialog,themeRow);
        Button dark=null,light=null;Action paintTheme=()=>{dark.Background=Ink(chosenTheme=="dark"?"#236761":"#304360");light.Background=Ink(chosenTheme=="light"?"#236761":"#304360");};
        dark=Chip(themeRow,"深色",()=>{chosenTheme="dark";paintTheme();});light=Chip(themeRow,"浅色",()=>{chosenTheme="light";paintTheme();});paintTheme();
        Add(Dialog,Copy("强调色",14,"#D3E2F8"));var accentRow=new WrapPanel{Margin=new Thickness(0,6,0,8)};Add(Dialog,accentRow);
        var accents=new[]{"gold","sky","mint","rose"};var accentButtons=new Button[4];
        Action paintAccent=()=>{for(int i=0;i<4;i++)accentButtons[i].Background=Ink(accents[i]==chosenAccent?"#236761":"#304360");};
        for(int i=0;i<4;i++){string v=accents[i];accentButtons[i]=Chip(accentRow,new[]{"琥珀","天空","薄荷","玫瑰"}[i],()=>{chosenAccent=v;paintAccent();});}paintAccent();
        Add(Dialog,Copy("界面缩放（百分比，80 至 140）",14,"#D3E2F8"));
        var scaleField=Field("缩放百分比",chosenScale.ToString(),3);
        var warning=TextLine(Dialog,"",13,"#FFCB91",2);
        DialogActions(ActionButton("取消",Dismiss),ActionButton("保存",()=>{
            try{int n;if(!int.TryParse(scaleField.Text.Trim(),out n)||n<80||n>140)throw new InvalidDataException("界面缩放需为 80 到 140。");
                string ot=prefs.theme,oa=prefs.accent;int os=prefs.uiScale;prefs.theme=chosenTheme;prefs.accent=chosenAccent;prefs.uiScale=n;
                try{ApplyPreferences();ApplyAppearance();Dismiss();RefreshUI();}catch{prefs.theme=ot;prefs.accent=oa;prefs.uiScale=os;ApplyPreferences();ApplyAppearance();throw;}
            }catch(Exception ex){warning.Text=FriendlyConfigError(ex);}
        },true));
    }
}
}
