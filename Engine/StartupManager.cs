using System;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace Starpost {
    static class StartupManager {
        const string RunKey="Software\\Microsoft\\Windows\\CurrentVersion\\Run";
        const string Name="Starpost";
        public static string Command(){
            string exe=Process.GetCurrentProcess().MainModule.FileName;
            return "\""+exe+"\" --autostart";
        }
        public static bool IsEnabled(){
            try{using(var k=Registry.CurrentUser.OpenSubKey(RunKey,false)){return k!=null&&String.Equals(k.GetValue(Name) as string,Command(),StringComparison.OrdinalIgnoreCase);}}
            catch{return false;}
        }
        public static void SetEnabled(bool on){
            using(var k=Registry.CurrentUser.OpenSubKey(RunKey,true)){
                if(k==null)throw new InvalidOperationException("未找到当前账户的启动项。");
                if(on)k.SetValue(Name,Command(),RegistryValueKind.String);else k.DeleteValue(Name,false);
            }
        }
    }
}