using System.Linq;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    void SettingsCenterPro(){
        BeginPage(SettingsSections.First(x=>x[0]==settingsSection)[1],"");
        var searchRow=new DockPanel{LastChildFill=true,Margin=new Thickness(0,2,0,14)};
        var label=HomeText(I18n.T("搜索设置"),12,Palette.Muted(),true,false);label.VerticalAlignment=VerticalAlignment.Center;label.Width=I18n.IsEnglish?112:80;DockPanel.SetDock(label,Dock.Left);searchRow.Children.Add(label);
        var search=objectQuery=ProField(settingsQuery,80);search.MinHeight=36;search.Tag="settings-search";searchRow.Children.Add(search);Body.Children.Add(searchRow);
        BeginSide(L("设置","Settings"));
        settingsHost=new StackPanel();Add(Body,settingsHost);
        Choices("normal.settings",SettingsSections.Select(x=>x[0]).ToArray(),SettingsSections.Select(x=>I18n.T(x[1])).ToArray(),
            String.IsNullOrEmpty(settingsQuery)?settingsSection:"",key=>{settingsSection=key;settingsQuery="";SettingsCenterPro();});
        bool init=true;search.TextChanged+=(s,e)=>{if(init)return;settingsQuery=search.Text.Trim();RenderSettingsProHost();};init=false;
        RenderSettingsProHost();I18n.Apply(view);
    }
}
}