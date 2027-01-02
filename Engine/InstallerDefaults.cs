using System;
using System.IO;
using Microsoft.Win32;

namespace Starpost {
static class InstallerDefaults {
    // 配置根：MSI 与 MSIX 共用 %LOCALAPPDATA%\Starpost-Local-330 保存启动器设置/登录状态；打包版不自动迁移或改写旧数据。
    public const string LauncherFolderName = "Starpost-Local-330";
    // 旧 MSI 新装向导的默认游戏数据目录（Installer/Wizard/StarpostSetup.cs），仅用于说明与迁移指引。
    public const string LegacyMsiGameFolderName = "StarpostLocalFiles330";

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
    // 启动器配置/登录状态根目录（即 Window.Home 的非测试默认值）。
    public static string LauncherDataFolder() {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LauncherFolderName);
    }
    // 旧 MSI 向导写入的默认游戏数据目录；MSIX 全新安装不会复用该目录，也不会修改它。
    public static string LegacyMsiDefaultGameFolder() {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LegacyMsiGameFolderName);
    }
    // MSIX 全新安装的默认游戏数据根：与配置根一致（Starpost-Local-330），与旧 MSI 默认路径不同。
    public static string PackagedDefaultGameFolder() {
        return LauncherDataFolder();
    }
    // 旧 MSI 可能通过 HKCU/HKLM Software\Starpost\Local340 的 DataDir 覆盖游戏目录。MSIX 打包版不读该值，避免静默继承/迁移旧 MSI 数据。
    public static string GameFolder() {
        if (!RuntimeMode.IsUnpackaged) return null;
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
