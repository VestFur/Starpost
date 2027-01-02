using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Shapes;

namespace Starpost {
static class Palette {
    public static bool Light { get { return Appearance.Light; } }
    public static Color Parse(string hex) {
        if (String.IsNullOrEmpty(hex)) return Colors.Transparent;
        return (Color)ColorConverter.ConvertFromString(hex);
    }
    public static string Hex(Color c) { return String.Format("#{0:X2}{1:X2}{2:X2}{3:X2}", c.A, c.R, c.G, c.B); }
    public static Color Mix(string a, string b, double amountOfA) {
        var ca = Parse(a); var cb = Parse(b);
        amountOfA = Math.Max(0, Math.Min(1, amountOfA));
        return Color.FromArgb(255, (byte)(ca.R * amountOfA + cb.R * (1 - amountOfA)),
            (byte)(ca.G * amountOfA + cb.G * (1 - amountOfA)), (byte)(ca.B * amountOfA + cb.B * (1 - amountOfA)));
    }
    public static SolidColorBrush B(string hex) {
        var b = new SolidColorBrush(Parse(hex)); b.Freeze(); return b;
    }
    public static SolidColorBrush Freeze(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    public static string BgHex { get { return Light ? "#E8ECF2" : "#090F21"; } }
    public static string SurfaceHex { get { return Light ? "#F1F4F8" : "#0C1426"; } }
    public static string CardHex { get { return Light ? "#F9FAFC" : "#132139"; } }
    public static string CardAltHex { get { return Light ? "#EBEFF5" : "#182944"; } }
    public static string FieldHex { get { return Light ? "#FFFFFF" : "#0C182C"; } }
    public static string BorderHex { get { return Light ? "#CBD4E0" : "#2D3F5B"; } }
    public static string BorderStrongHex { get { return Light ? "#AAB7C8" : "#40587A"; } }
    public static string TextHex { get { return Light ? "#1C2A3E" : "#F3F6FC"; } }
    public static string MutedHex { get { return Light ? "#4B5C74" : "#B4C4DA"; } }
    public static string SubtleHex { get { return Light ? "#5F7088" : "#8EA3C0"; } }
    public static string AccentHex { get { return Appearance.Accent; } }
    // Accent colour used for text on light surfaces: darker than the fill accent to keep contrast.
    public static string AccentTextHex {
        get {
            if (!Light) return Appearance.Accent;
            var a = AccentColor; var t = Parse("#142033"); double k = 0.42;
            var c = Color.FromRgb((byte)(a.R * k + t.R * (1 - k)), (byte)(a.G * k + t.G * (1 - k)), (byte)(a.B * k + t.B * (1 - k))); return String.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }
    }
    public static Color AccentColor { get { return Parse(Appearance.Accent); } }
    public static bool AccentIsLight { get { var c = AccentColor; return (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) > 145; } }
    public static string AccentInkHex { get { return AccentIsLight ? "#142033" : "#FFFFFF"; } }
    public static string AccentDeepHex {
        get {
            if (!Light) return AccentHex;
            var a = AccentColor; var t = Parse("#18263A"); double k = 0.52;
            return Hex(Color.FromRgb((byte)(a.R * k + t.R * (1 - k)), (byte)(a.G * k + t.G * (1 - k)), (byte)(a.B * k + t.B * (1 - k))));
        }
    }
    public static string AccentSoftHex { get { return Hex(Mix(Appearance.Accent, CardHex, Light ? 0.16 : 0.20)); } }
    public static string AccentBorderHex { get { return Hex(Mix(Appearance.Accent, CardHex, Light ? 0.62 : 0.70)); } }
    public static string GoodHex { get { return Light ? "#226F5B" : "#77DDBF"; } }
    public static string GoodSoftHex { get { return Light ? "#E1F1EA" : "#163B37"; } }
    public static string WarnHex { get { return Light ? "#875815" : "#F2C77D"; } }
    public static string WarnSoftHex { get { return Light ? "#F6ECD8" : "#3C3020"; } }
    public static string BadHex { get { return Light ? "#A63B3B" : "#F4A0A0"; } }
    public static string BadSoftHex { get { return Light ? "#F7E4E4" : "#3E2228"; } }
    public static string InfoHex { get { return Light ? "#315F95" : "#8AB9EF"; } }
    public static string InfoSoftHex { get { return Light ? "#E5EDF7" : "#182B48"; } }
    public static SolidColorBrush Bg() { return B(BgHex); }
    public static SolidColorBrush Surface() { return B(SurfaceHex); }
    public static SolidColorBrush Card() { return B(CardHex); }
    public static SolidColorBrush CardAlt() { return B(CardAltHex); }
    public static SolidColorBrush Field() { return B(FieldHex); }
    public static SolidColorBrush Border() { return B(BorderHex); }
    public static SolidColorBrush BorderStrong() { return B(BorderStrongHex); }
    public static SolidColorBrush Text() { return B(TextHex); }
    public static SolidColorBrush Muted() { return B(MutedHex); }
    public static SolidColorBrush Subtle() { return B(SubtleHex); }
    public static SolidColorBrush Accent() { return B(Appearance.Accent); }
    public static SolidColorBrush AccentText() { return B(AccentTextHex); }
    public static SolidColorBrush AccentInk() { return B(AccentInkHex); }
    public static SolidColorBrush AccentDeep() { return B(AccentDeepHex); }
    public static SolidColorBrush AccentSoft() { return B(AccentSoftHex); }
    public static SolidColorBrush AccentBorder() { return B(AccentBorderHex); }
    public static SolidColorBrush Good() { return B(GoodHex); }
    public static SolidColorBrush GoodSoft() { return B(GoodSoftHex); }
    public static SolidColorBrush Warn() { return B(WarnHex); }
    public static SolidColorBrush WarnSoft() { return B(WarnSoftHex); }
    public static SolidColorBrush Bad() { return B(BadHex); }
    public static SolidColorBrush BadSoft() { return B(BadSoftHex); }
    public static SolidColorBrush Info() { return B(InfoHex); }
    public static SolidColorBrush InfoSoft() { return B(InfoSoftHex); }
    public static SolidColorBrush Tint(string colorHex, double amount) { return Freeze(Mix(colorHex, CardHex, amount)); }
}

sealed class ShellPaint {
    public string Bg, Fg, Border, Fill, Stroke;
}

sealed partial class MainWindow {
    static readonly ConditionalWeakTable<FrameworkElement, ShellPaint> ShellOriginal = new ConditionalWeakTable<FrameworkElement, ShellPaint>();
    static readonly HashSet<string> ShellDynamic = new HashSet<string> { "Backdrop", "Shelf", "GameFocus", "GameFocusFrame", "GameFocusArt", "PageContent", "Dialog", "PlanHeader", "PlanBody", "PlanFooter", "Selected", "RootView", "ContentView", "Header" };
    static string BrushHex(Brush b) {
        var s = b as SolidColorBrush; if (s == null) return null;
        return Palette.Hex(s.Color);
    }
    Style seedBase, seedGhost, seedGold, appliedBase, appliedGhost, appliedGold, appliedDanger, appliedLink;
    void ApplyButtonStyles() {
        var oldBase=(Style)view.Resources[typeof(Button)];var oldGhost=(Style)view.Resources["Ghost"];var oldGold=(Style)view.Resources["Gold"];var oldDanger=(Style)view.Resources["Danger"];var oldLink=(Style)view.Resources["Link"];
        if(seedBase==null){seedBase=oldBase;seedGhost=oldGhost;seedGold=oldGold;}
        var baseNew=new Style(typeof(Button),seedBase);
        baseNew.Setters.Add(new Setter(Control.ForegroundProperty,Palette.Text()));
        baseNew.Setters.Add(new Setter(Control.BackgroundProperty,Appearance.Light?Palette.CardAlt():Palette.B("#1FDDE9FF")));
        baseNew.Setters.Add(new Setter(Control.BorderBrushProperty,Palette.BorderStrong()));
        var ghostNew=new Style(typeof(Button),seedGhost);ghostNew.Setters.Add(new Setter(Control.ForegroundProperty,Palette.Text()));
        var goldNew=new Style(typeof(Button),seedGold);
        goldNew.Setters.Add(new Setter(Control.BackgroundProperty,Palette.Accent()));
        goldNew.Setters.Add(new Setter(Control.ForegroundProperty,Palette.AccentInk()));
        goldNew.Setters.Add(new Setter(Control.BorderBrushProperty,Palette.Accent()));
        var dangerNew=new Style(typeof(Button),seedBase);
        dangerNew.Setters.Add(new Setter(Control.BackgroundProperty,Palette.BadSoft()));
        dangerNew.Setters.Add(new Setter(Control.ForegroundProperty,Palette.Bad()));
        dangerNew.Setters.Add(new Setter(Control.BorderBrushProperty,Palette.Bad()));
        var linkNew=new Style(typeof(Button),seedGhost);
        linkNew.Setters.Add(new Setter(Control.ForegroundProperty,Palette.AccentText()));
        linkNew.Setters.Add(new Setter(Control.BackgroundProperty,Brushes.Transparent));
        linkNew.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(0)));
        linkNew.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(6,4,6,4)));
        linkNew.Setters.Add(new Setter(Control.MinHeightProperty,0.0));
        baseNew.Setters.Add(new Setter(Control.BackgroundProperty,Palette.CardAlt()));
        baseNew.Setters.Add(new Setter(Control.ForegroundProperty,Palette.Text()));
        baseNew.Setters.Add(new Setter(Control.BorderBrushProperty,Palette.BorderStrong()));
        baseNew.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(1)));
        view.Resources[typeof(Button)]=baseNew;view.Resources["Ghost"]=ghostNew;view.Resources["Gold"]=goldNew;view.Resources["Danger"]=dangerNew;view.Resources["Link"]=linkNew;
        RepaintStyles(view,oldGold,oldGhost,oldBase,oldDanger,oldLink,goldNew,ghostNew,baseNew,dangerNew,linkNew);
        appliedBase=baseNew;appliedGhost=ghostNew;appliedGold=goldNew;appliedDanger=dangerNew;appliedLink=linkNew;
    }
    void ApplyInputStyles() {
        string ns="xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\"";
        string text=Palette.TextHex,field=Palette.FieldHex,border=Palette.BorderHex,accent=Appearance.Accent,ink=Palette.AccentInkHex;
        string checkXaml="<ControlTemplate TargetType=\"CheckBox\" "+ns+"><Grid Background=\"Transparent\"><Grid.ColumnDefinitions><ColumnDefinition Width=\"Auto\"/><ColumnDefinition Width=\"*\"/></Grid.ColumnDefinitions><Border Name=\"Box\" Width=\"16\" Height=\"16\" CornerRadius=\"4\" BorderThickness=\"1.5\" BorderBrush=\""+border+"\" Background=\""+field+"\"/><Path Name=\"Check\" Data=\"M 3,8 L 6.5,11.5 L 13,4\" Stroke=\""+ink+"\" StrokeThickness=\"2\" StrokeStartLineCap=\"Round\" StrokeEndLineCap=\"Round\" StrokeLineJoin=\"Round\" Visibility=\"Collapsed\" HorizontalAlignment=\"Left\" VerticalAlignment=\"Center\"/><ContentPresenter Grid.Column=\"1\" Margin=\"8,0,0,0\" VerticalAlignment=\"Center\" RecognizesAccessKey=\"False\" ContentSource=\"Content\"/><Border Grid.ColumnSpan=\"2\" Name=\"Ring\" IsHitTestVisible=\"False\" BorderBrush=\"{DynamicResource StationFocus}\" CornerRadius=\"5\" BorderThickness=\"1\" Visibility=\"Collapsed\"/></Grid><ControlTemplate.Triggers><Trigger Property=\"IsChecked\" Value=\"True\"><Setter TargetName=\"Box\" Property=\"Background\" Value=\""+accent+"\"/><Setter TargetName=\"Box\" Property=\"BorderBrush\" Value=\""+accent+"\"/><Setter TargetName=\"Check\" Property=\"Visibility\" Value=\"Visible\"/></Trigger><Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"Box\" Property=\"BorderBrush\" Value=\""+accent+"\"/></Trigger><Trigger Property=\"IsEnabled\" Value=\"False\"><Setter Property=\"Opacity\" Value=\"0.42\"/></Trigger></ControlTemplate.Triggers></ControlTemplate>";
        var check=new Style(typeof(CheckBox));check.Setters.Add(new Setter(Control.FocusVisualStyleProperty,null));check.Setters.Add(new Setter(Control.ForegroundProperty,Palette.Text()));check.Setters.Add(new Setter(Control.FontSizeProperty,13.0));check.Setters.Add(new Setter(Control.MinHeightProperty,24.0));check.Setters.Add(new Setter(Control.TemplateProperty,XamlReader.Parse(checkXaml)));view.Resources[typeof(CheckBox)]=check;
        string radioXaml="<ControlTemplate TargetType=\"RadioButton\" "+ns+"><Grid Background=\"Transparent\"><Grid.ColumnDefinitions><ColumnDefinition Width=\"Auto\"/><ColumnDefinition Width=\"*\"/></Grid.ColumnDefinitions><Grid Width=\"16\" Height=\"16\" VerticalAlignment=\"Center\"><Ellipse Name=\"Ring\" Stroke=\""+border+"\" StrokeThickness=\"1.5\" Fill=\""+field+"\"/><Ellipse Name=\"Dot\" Width=\"8\" Height=\"8\" Fill=\""+accent+"\" Visibility=\"Collapsed\"/></Grid><ContentPresenter Grid.Column=\"1\" Margin=\"8,0,0,0\" VerticalAlignment=\"Center\" RecognizesAccessKey=\"False\" ContentSource=\"Content\"/></Grid><ControlTemplate.Triggers><Trigger Property=\"IsChecked\" Value=\"True\"><Setter TargetName=\"Ring\" Property=\"Stroke\" Value=\""+accent+"\"/><Setter TargetName=\"Ring\" Property=\"StrokeThickness\" Value=\"2\"/><Setter TargetName=\"Dot\" Property=\"Visibility\" Value=\"Visible\"/></Trigger><Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"Ring\" Property=\"Stroke\" Value=\""+accent+"\"/></Trigger><Trigger Property=\"IsEnabled\" Value=\"False\"><Setter Property=\"Opacity\" Value=\"0.42\"/></Trigger></ControlTemplate.Triggers></ControlTemplate>";
        var radio=new Style(typeof(RadioButton));radio.Setters.Add(new Setter(Control.ForegroundProperty,Palette.Text()));radio.Setters.Add(new Setter(Control.FontSizeProperty,13.0));radio.Setters.Add(new Setter(Control.MinHeightProperty,24.0));radio.Setters.Add(new Setter(Control.TemplateProperty,XamlReader.Parse(radioXaml)));view.Resources[typeof(RadioButton)]=radio;
        string sliderXaml="<ControlTemplate TargetType=\"Slider\" "+ns+"><Grid Height=\"26\" Background=\"Transparent\"><Border Name=\"FocusEdge\" BorderBrush=\""+accent+"\" BorderThickness=\"1\" CornerRadius=\"6\" Opacity=\"0\"/><Border Height=\"4\" CornerRadius=\"2\" Background=\""+border+"\" VerticalAlignment=\"Center\" Margin=\"8,0\"/><Track Name=\"PART_Track\" VerticalAlignment=\"Center\"><Track.DecreaseRepeatButton><RepeatButton Command=\"{x:Static Slider.DecreaseLarge}\" Focusable=\"False\"><RepeatButton.Template><ControlTemplate TargetType=\"RepeatButton\"><Border Height=\"4\" CornerRadius=\"2\" Background=\""+accent+"\"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton><Track.Thumb><Thumb Width=\"16\" Height=\"20\" Focusable=\"False\"><Thumb.Template><ControlTemplate TargetType=\"Thumb\"><Border Name=\"Knob\" CornerRadius=\"6\" Background=\""+accent+"\" BorderBrush=\""+field+"\" BorderThickness=\"2\"/><ControlTemplate.Triggers><Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"Knob\" Property=\"Opacity\" Value=\"0.88\"/></Trigger><Trigger Property=\"IsDragging\" Value=\"True\"><Setter TargetName=\"Knob\" Property=\"Opacity\" Value=\"0.74\"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Thumb.Template></Thumb></Track.Thumb><Track.IncreaseRepeatButton><RepeatButton Command=\"{x:Static Slider.IncreaseLarge}\" Focusable=\"False\"><RepeatButton.Template><ControlTemplate TargetType=\"RepeatButton\"><Border Height=\"4\" Background=\"Transparent\"/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton></Track></Grid><ControlTemplate.Triggers><Trigger Property=\"IsKeyboardFocused\" Value=\"True\"><Setter TargetName=\"FocusEdge\" Property=\"Opacity\" Value=\"1\"/></Trigger><Trigger Property=\"IsEnabled\" Value=\"False\"><Setter Property=\"Opacity\" Value=\"0.42\"/></Trigger></ControlTemplate.Triggers></ControlTemplate>";
        var slider=new Style(typeof(Slider));slider.Setters.Add(new Setter(Control.TemplateProperty,XamlReader.Parse(sliderXaml)));slider.Setters.Add(new Setter(FrameworkElement.HeightProperty,26.0));slider.Setters.Add(new Setter(Control.FocusVisualStyleProperty,null));slider.Setters.Add(new Setter(FrameworkElement.VerticalAlignmentProperty,VerticalAlignment.Center));view.Resources[typeof(Slider)]=slider;
    }
    void ApplyComboStyles() {
        string field=Palette.FieldHex,text=Palette.TextHex,accent=Appearance.Accent,border=Palette.BorderHex,soft=Palette.AccentSoftHex;
        string xaml="<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" TargetType=\"ComboBox\"><Grid Name=\"RootCombo\"><ToggleButton Name=\"ToggleButton\" Focusable=\"False\" ClickMode=\"Press\" IsChecked=\"{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}\"><ToggleButton.Template><ControlTemplate TargetType=\"ToggleButton\"><Border Name=\"Chrome\" CornerRadius=\"6\" Background=\"{Binding Background, RelativeSource={RelativeSource AncestorType=ComboBox}}\" BorderBrush=\"{Binding BorderBrush, RelativeSource={RelativeSource AncestorType=ComboBox}}\" BorderThickness=\"1\"><TextBlock Text=\"&#9662;\" FontSize=\"12\" Foreground=\"{Binding Foreground, RelativeSource={RelativeSource AncestorType=ComboBox}}\" HorizontalAlignment=\"Right\" VerticalAlignment=\"Center\" Margin=\"0,0,10,0\"/></Border><ControlTemplate.Triggers><Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"Chrome\" Property=\"BorderBrush\" Value=\""+accent+"\"/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template></ToggleButton><ContentPresenter Name=\"ContentSite\" IsHitTestVisible=\"False\" Margin=\"11,0,30,0\" VerticalAlignment=\"Center\" Content=\"{TemplateBinding SelectionBoxItem}\" ContentTemplate=\"{TemplateBinding SelectionBoxItemTemplate}\" ContentStringFormat=\"{TemplateBinding SelectionBoxItemStringFormat}\"/><TextBox Name=\"PART_EditableTextBox\" Visibility=\"Collapsed\" Background=\"Transparent\" BorderThickness=\"0\" Foreground=\"{TemplateBinding Foreground}\" CaretBrush=\""+accent+"\" SelectionBrush=\""+accent+"\" Margin=\"8,0,30,0\" VerticalAlignment=\"Center\" IsReadOnly=\"{TemplateBinding IsReadOnly}\"/><Popup Name=\"PART_Popup\" Placement=\"Bottom\" AllowsTransparency=\"True\" Focusable=\"False\" IsOpen=\"{TemplateBinding IsDropDownOpen}\" PopupAnimation=\"Fade\"><Border Background=\""+field+"\" BorderBrush=\""+border+"\" BorderThickness=\"1\" CornerRadius=\"7\" MinWidth=\"{Binding ActualWidth, ElementName=RootCombo}\" MaxHeight=\"{TemplateBinding MaxDropDownHeight}\" Margin=\"0,3,0,0\"><ScrollViewer SnapsToDevicePixels=\"True\"><ItemsPresenter/></ScrollViewer></Border></Popup><Border Name=\"Ring\" IsHitTestVisible=\"False\" BorderBrush=\"{DynamicResource StationFocus}\" CornerRadius=\"5\" BorderThickness=\"1\" Visibility=\"Collapsed\"/></Grid><ControlTemplate.Triggers><Trigger Property=\"IsEditable\" Value=\"True\"><Setter TargetName=\"ContentSite\" Property=\"Visibility\" Value=\"Hidden\"/><Setter TargetName=\"PART_EditableTextBox\" Property=\"Visibility\" Value=\"Visible\"/></Trigger><Trigger Property=\"IsEnabled\" Value=\"False\"><Setter Property=\"Opacity\" Value=\".55\"/></Trigger></ControlTemplate.Triggers></ControlTemplate>";
        var template=(ControlTemplate)XamlReader.Parse(xaml);
        string itemXaml="<Style xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" TargetType=\"ComboBoxItem\"><Setter Property=\"Foreground\" Value=\""+text+"\"/><Setter Property=\"Background\" Value=\""+field+"\"/><Setter Property=\"Padding\" Value=\"11,7\"/><Setter Property=\"Template\"><Setter.Value><ControlTemplate TargetType=\"ComboBoxItem\"><Border Name=\"ItemFace\" Background=\"{TemplateBinding Background}\" Padding=\"{TemplateBinding Padding}\" CornerRadius=\"4\"><ContentPresenter/></Border><ControlTemplate.Triggers><Trigger Property=\"IsHighlighted\" Value=\"True\"><Setter TargetName=\"ItemFace\" Property=\"Background\" Value=\""+soft+"\"/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>";
        var itemStyle=(Style)XamlReader.Parse(itemXaml);
        var style=new Style(typeof(ComboBox));style.Setters.Add(new Setter(Control.FocusVisualStyleProperty,null));
        style.Setters.Add(new Setter(ComboBox.BackgroundProperty,Palette.Field()));
        style.Setters.Add(new Setter(ComboBox.ForegroundProperty,Palette.Text()));
        style.Setters.Add(new Setter(ComboBox.BorderBrushProperty,Palette.Border()));
        style.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(0)));
        style.Setters.Add(new Setter(Control.TemplateProperty,template));
        style.Setters.Add(new Setter(ComboBox.ItemContainerStyleProperty,itemStyle));
        view.Resources[typeof(ComboBox)]=style;
        ApplyComboStyleRecursive(view,style);
    }
    internal T ThemedCombo<T>(T cb) where T:ComboBox { var style=view.Resources[typeof(ComboBox)] as Style; if(style!=null)cb.Style=style; return cb; }
    void ApplyComboStyleRecursive(DependencyObject node,Style style){
        if(node==null)return;var cb=node as ComboBox;if(cb!=null)cb.Style=style;
        foreach(var child in LogicalTreeHelper.GetChildren(node)){var d=child as DependencyObject;if(d!=null&&!(child is ResourceDictionary))ApplyComboStyleRecursive(d,style);}
    }
    void RepaintStyles(DependencyObject node,Style oldGold,Style oldGhost,Style oldBase,Style oldDanger,Style oldLink,Style goldNew,Style ghostNew,Style baseNew,Style dangerNew,Style linkNew){
        if(node==null)return;var b=node as Button;
        if(b!=null&&b.Style!=null){
            if(b.Style==oldGold||b.Style==appliedGold)b.Style=goldNew;
            else if(b.Style==oldGhost||b.Style==appliedGhost)b.Style=ghostNew;
            else if(b.Style==oldBase||b.Style==appliedBase)b.Style=baseNew;
            else if(b.Style==oldDanger||b.Style==appliedDanger)b.Style=dangerNew;
            else if(b.Style==oldLink||b.Style==appliedLink)b.Style=linkNew;
        }
        foreach(var child in LogicalTreeHelper.GetChildren(node)){var d=child as DependencyObject;if(d!=null&&!(child is ResourceDictionary))RepaintStyles(d,oldGold,oldGhost,oldBase,oldDanger,oldLink,goldNew,ghostNew,baseNew,dangerNew,linkNew);}
    }
    void RepaintShell() {
        WalkShell(view);
    }
    void WalkShell(DependencyObject node) {
        if (node == null) return;
        var fe = node as FrameworkElement;
        if (fe != null && ShellDynamic.Contains(fe.Name)) {
            if (fe.Name == "RootView" || fe.Name == "ContentView" || fe.Name == "Header") { } else return;
        }
        if (fe != null) {
            var rec = ShellOriginal.GetOrCreateValue(fe);
            if (rec.Bg == null && fe is Control) { rec.Bg = BrushHex(((Control)fe).Background); }
            if (rec.Fg == null && fe is Control) { rec.Fg = BrushHex(((Control)fe).Foreground); }
            if (rec.Border == null && fe is Control) { rec.Border = BrushHex(((Control)fe).BorderBrush); }
            if (fe is Border) {
                var b = (Border)fe;
                if (rec.Bg == null) rec.Bg = BrushHex(b.Background);
                if (rec.Border == null) rec.Border = BrushHex(b.BorderBrush);
            }
            if (fe is Panel) {
                if (rec.Bg == null) rec.Bg = BrushHex(((Panel)fe).Background);
            }
            if (fe is TextBlock) {
                if (rec.Fg == null) rec.Fg = BrushHex(((TextBlock)fe).Foreground);
            }
            if (fe is Shape) {
                var s = (Shape)fe;
                if (rec.Fill == null) rec.Fill = BrushHex(s.Fill);
                if (rec.Stroke == null) rec.Stroke = BrushHex(s.Stroke);
            }
            if (rec.Bg != null) {
                if (fe is Control) ((Control)fe).Background = BrushFrom(rec.Bg);
                else if (fe is Border) ((Border)fe).Background = BrushFrom(rec.Bg);
                else if (fe is Panel) ((Panel)fe).Background = BrushFrom(rec.Bg);
            }
            if (rec.Fg != null) {
                if (fe is Control) ((Control)fe).Foreground = BrushFrom(rec.Fg);
                else if (fe is TextBlock) ((TextBlock)fe).Foreground = BrushFrom(rec.Fg);
            }
            if (rec.Border != null) {
                if (fe is Control) ((Control)fe).BorderBrush = BrushFrom(rec.Border);
                else if (fe is Border) ((Border)fe).BorderBrush = BrushFrom(rec.Border);
            }
            if (rec.Fill != null && fe is Shape) ((Shape)fe).Fill = BrushFrom(rec.Fill);
            if (rec.Stroke != null && fe is Shape) ((Shape)fe).Stroke = BrushFrom(rec.Stroke);
        }
        foreach (var child in LogicalTreeHelper.GetChildren(node)) {
            var d = child as DependencyObject; if (d != null && !(child is ResourceDictionary)) WalkShell(d);
        }
    }
}
}
