using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    void SettingsCenterPro(){
        BeginPage("设置","按类别调整下载、启动、外观与本机数据。当前值直接显示；修改后在本页反馈。");
        var searchRow=new DockPanel{LastChildFill=true,Margin=new Thickness(0,2,0,14)};
        var label=HomeText(I18n.T("搜索设置"),12,Palette.Muted(),true,false);label.VerticalAlignment=VerticalAlignment.Center;label.Width=I18n.IsEnglish?112:80;DockPanel.SetDock(label,Dock.Left);searchRow.Children.Add(label);
        var search=ProField(settingsQuery,80);search.MinHeight=36;search.Tag="settings-search";searchRow.Children.Add(search);Body.Children.Add(searchRow);
        var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(I18n.IsEnglish?220:160)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});Body.Children.Add(grid);
        var nav=new StackPanel();var navCard=Card350(nav,new Thickness(10,12,10,10),true);navCard.Margin=new Thickness(0,0,0,0);Grid.SetColumn(navCard,0);grid.Children.Add(navCard);
        settingsHost=new StackPanel();Grid.SetColumn(settingsHost,1);settingsHost.Margin=new Thickness(18,0,0,0);grid.Children.Add(settingsHost);
        foreach(var pair in SettingsSections){string key=pair[0];bool active=key==settingsSection&&String.IsNullOrEmpty(settingsQuery);nav.Children.Add(Nav350(pair[1],()=>{settingsSection=key;settingsQuery="";SettingsCenterPro();},active));}
        bool init=true;search.TextChanged+=(s,e)=>{if(init)return;settingsQuery=search.Text.Trim();RenderSettingsProHost();};init=false;
        RenderSettingsProHost();I18n.Apply(view);
    }
}
}