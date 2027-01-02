using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
namespace Starpost {
sealed partial class MainWindow {
    void Behavior360(){
        var host=settingsHost;
        Setting(host,L("主题","Theme"),null,Choice("theme",new[]{L("深色","Dark"),L("浅色","Light")},Appearance.Light?1:0,160,
            i=>ProSave(()=>prefs.theme=i==1?"light":"dark","已保存",true)));
        var colors=new[]{"gold","sky","mint","rose"};
        Setting(host,L("强调色","Accent"),null,Choice("accent",new[]{L("琥珀","Amber"),L("天空","Sky"),L("薄荷","Mint"),L("玫瑰","Rose")},
            Math.Max(0,Array.IndexOf(colors,prefs.accent)),160,i=>ProSave(()=>prefs.accent=colors[i],"已保存",true)));
        Setting(host,L("界面语言","Language"),null,Choice("language",new[]{"简体中文","English"},I18n.IsEnglish?1:0,160,
            i=>ProSave(()=>prefs.language=i==1?"en":"zh","已保存",true)));
        var levels=new[]{80,90,100,110,120,130,140};
        Setting(host,L("界面缩放","Scale"),null,Choice("scale",levels.Select(n=>n+"%").ToArray(),Math.Max(0,Array.IndexOf(levels,prefs.uiScale)),160,
            i=>ProSave(()=>prefs.uiScale=levels[i],"已保存",true)));
        Setting(host,L("减弱动画","Reduce motion"),null,Switch("motion","",prefs.reducedMotion,v=>ProSave(()=>prefs.reducedMotion=v,"已保存",true)));
        Setting(host,I18n.T("最小化到托盘"),null,Switch("tray","",prefs.trayOnMinimize,v=>ToggleTray()));
        Setting(host,I18n.T("登录 Windows 后打开主窗口"),null,Switch("startup","",StartupManager.IsEnabled(),v=>ToggleStartup()));
        if(!RuntimeMode.IsUnpackaged){
            var startupNote=HomeText(StartupManager.DetailText(I18n.IsEnglish),12,Palette.Muted());
            startupNote.TextWrapping=TextWrapping.Wrap;startupNote.Margin=new Thickness(0,0,0,10);host.Children.Add(startupNote);
            var updateNote=HomeText(RuntimeMode.ManagedUpdatesNotice(I18n.IsEnglish),12,Palette.Muted());
            updateNote.TextWrapping=TextWrapping.Wrap;host.Children.Add(updateNote);
        }
    }
}
}