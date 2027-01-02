using System;
using System.IO;
using Microsoft.Win32;

namespace Starpost {
static class InstallerDefaults {
    static RegistryKey Open(string path) {
        if(!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("STARPOST_TEST_HOME")))return null;
        try { var k=Registry.CurrentUser.OpenSubKey(path); if(k!=null)return k; } catch {}
        try { return Registry.LocalMachine.OpenSubKey(path); } catch { return null; }
    }
    public static string BootstrapChannel() {
        using(var k=Open(@"Software\Starpost\Bootstrap")) {
            string v=k==null?null:k.GetValue("Channel") as string;
            return v=="official"||v=="bmclapi"||v=="auto"?v:null;
        }
    }
    public static int BootstrapThreads() {
        using(var k=Open(@"Software\Starpost\Bootstrap")) {
            object v=k==null?null:k.GetValue("Threads");
            return v is int?Math.Max(1,Math.Min(16,(int)v)):0;
        }
    }
    public static string GameFolder() {
        try {
            using(var key=Open(@"Software\Starpost\Local340")) {
                if(key==null)return null;
                string p=key.GetValue("DataDir") as string;
                if(String.IsNullOrWhiteSpace(p))return null;
                return Path.GetFullPath(p).TrimEnd('\\');
            }
        } catch { return null; }
    }
}
}