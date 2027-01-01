using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows;
using System.Windows.Forms;

namespace Starpost {
sealed partial class MainWindow {
    NotifyIcon trayIcon;
    bool restoringFromTray;
    void ConfigureTray() {
        if(preview)return;
        if(trayIcon==null) {
            trayIcon=new NotifyIcon{Text="Starpost 群星驿站"};
            try {
                var exe=Process.GetCurrentProcess().MainModule.FileName;
                trayIcon.Icon=System.Drawing.Icon.ExtractAssociatedIcon(exe)??SystemIcons.Application;
            } catch { trayIcon.Icon=SystemIcons.Application; }
            trayIcon.DoubleClick+=(s,e)=>RestoreFromTray();
            var menu=new ContextMenuStrip();
            menu.Items.Add("打开 Starpost",null,(s,e)=>RestoreFromTray());
            menu.Items.Add("退出",null,(s,e)=>{trayIcon.Visible=false;Close();});
            trayIcon.ContextMenuStrip=menu;
        }
        trayIcon.Visible=prefs!=null&&prefs.trayOnMinimize;
    }
    void RestoreFromTray() {
        if(trayIcon!=null)trayIcon.Visible=false;
        Show();
        if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;
        Activate();
        Topmost=true;Topmost=false;
    }
    void OnWindowStateChanged(object sender,EventArgs e) {
        if(preview)return;
        if(WindowState==WindowState.Minimized&&prefs!=null&&prefs.trayOnMinimize) {
            ConfigureTray();
            Hide();
        }
    }
    void DisposeTray() { if(trayIcon!=null){trayIcon.Visible=false;trayIcon.Dispose();trayIcon=null;} }
}
}