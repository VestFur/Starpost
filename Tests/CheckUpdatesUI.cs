using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Web.Script.Serialization;

namespace Starpost {
// Offline WPF interaction check for the update center: loopback HTTP, temporary RSA key, stub signer fingerprint.
sealed partial class MainWindow {
    MainWindow(Grid shell, string sandbox) {
        preview = false; view = shell; Content = shell; distribution = new Distribution();
        prefs = new Preferences { folder = sandbox, servers = new List<ServerEntry>(),
            bundled = new ServerEntry { id = Guid.NewGuid().ToString("N"), name = "群星驿站 · 本群", address = "", version = "", source = "" },
            standalone = new ServerEntry { id = Guid.NewGuid().ToString("N"), name = "旧优化示例", address = "", version = "", source = "" } };
        tab = 7; Width = 1240; Height = 760; ConnectLibrary();
    }

    static void PumpUpd() {
        DispatcherFrame frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate { frame.Continue = false; }));
        Dispatcher.PushFrame(frame);
    }

    static bool PumpUpdUntil(Func<bool> condition, int timeoutMs) {
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < timeoutMs) {
            if (condition()) return true;
            PumpUpd();
            Thread.Sleep(10);
        }
        return condition();
    }

    static void GatherUpd(DependencyObject node, StringBuilder sb) {
        if (node == null) return;
        TextBlock text = node as TextBlock;
        if (text != null) sb.AppendLine(text.Text ?? "");
        Button button = node as Button;
        if (button != null) { string label = button.Content as string; if (label != null) sb.AppendLine(label); }
        Panel panel = node as Panel;
        if (panel != null) { foreach (UIElement child in panel.Children) GatherUpd(child, sb); return; }
        Border border = node as Border;
        if (border != null) { if (border.Child != null) GatherUpd(border.Child, sb); return; }
        ContentControl content = node as ContentControl;
        if (content != null) { DependencyObject child = content.Content as DependencyObject; if (child != null) GatherUpd(child, sb); return; }
        Decorator decorator = node as Decorator;
        if (decorator != null && decorator.Child != null) GatherUpd(decorator.Child, sb);
    }

    static string TextUpd(DependencyObject node) {
        StringBuilder sb = new StringBuilder(); GatherUpd(node, sb); return sb.ToString();
    }

    static Button ButtonUpd(DependencyObject node, string label) {
        if (node == null) return null;
        Button button = node as Button;
        if (button != null && (button.Content as string) == label) return button;
        Panel panel = node as Panel;
        if (panel != null) { foreach (UIElement child in panel.Children) { Button hit = ButtonUpd(child, label); if (hit != null) return hit; } return null; }
        Border border = node as Border;
        if (border != null) return ButtonUpd(border.Child, label);
        ContentControl content = node as ContentControl;
        if (content != null) return ButtonUpd(content.Content as DependencyObject, label);
        Decorator decorator = node as Decorator;
        if (decorator != null) return ButtonUpd(decorator.Child, label);
        return null;
    }

    static void ClickUpd(DependencyObject owner, string label) {
        Button button = ButtonUpd(owner, label);
        CheckUpdatesUI.That(button != null, "button present: " + label);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        PumpUpd();
    }

    static void CaptureUpd(Grid shell, string file) {
        shell.Measure(new Size(1240, 760)); shell.Arrange(new Rect(0, 0, 1240, 760)); shell.UpdateLayout(); PumpUpd();
        RenderTargetBitmap bmp = new RenderTargetBitmap(1240, 760, 96, 96, PixelFormats.Pbgra32); bmp.Render(shell);
        PngBitmapEncoder png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
        Directory.CreateDirectory(Path.GetDirectoryName(file));
        using (FileStream dest = File.Create(file)) png.Save(dest);
    }

    static string DialogUpd(MainWindow w) { var dlg = w.Dialog; return TextUpd(dlg) + "\n" + TextUpd(w.UI<StackPanel>("DialogFooter")); }
    static void ClickDialogUpd(MainWindow w, string label) { ClickUpd(w.UI<StackPanel>("DialogFooter"), label); }

    static int CountUpdateDirs() {
        string root = AppUpdates.UpdatesRoot();
        return Directory.Exists(root) ? Directory.GetDirectories(root).Length : 0;
    }

    internal static void TestUpdatesUI(string shellFile, string sandbox, string pictures) {
        Grid shell;
        using (FileStream f = File.OpenRead(shellFile)) shell = (Grid)XamlReader.Load(f);
        MainWindow w = new MainWindow(shell, sandbox);
        shell.Measure(new Size(1240, 760)); shell.Arrange(new Rect(0, 0, 1240, 760)); shell.UpdateLayout(); PumpUpd();
        string rootUpdates = AppUpdates.UpdatesRoot();
        if (Directory.Exists(rootUpdates)) foreach (string stale in Directory.GetDirectories(rootUpdates)) {
            string label = Path.GetFileName(stale);
            foreach (string fixture in new[] { "3.6.2", "3.6.3", "3.6.4", "3.6.5", "3.6.6" })
                if (label.StartsWith("update-" + fixture + "-", StringComparison.OrdinalIgnoreCase)) { try { Directory.Delete(stale, true); } catch { } }
        }
        int baseDirs = CountUpdateDirs();
        HashSet<string> baselineDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(rootUpdates)) foreach (string dir in Directory.GetDirectories(rootUpdates)) baselineDirs.Add(dir);
        try {
            // 1) Production update configuration is ready; only a temporary missing override shows the notice.
            CheckUpdatesUI.That(AppUpdates.IsConfigured && AppUpdates.ConfigurationProblem() == null, "production update configuration is ready");
            w.prefs.checkUpdates = true;
            CheckUpdatesUI.That(w.UpdateAutoStatusText().Contains("启动时自动检查并下载更新") && w.UpdateAutoStatusText().Contains("安装前由你确认"), "configured update panel explains startup check and confirmation");
            string savedManifestUrl = AppUpdates.SettingManifestUrl, savedPublicKey = AppUpdates.SettingPublicKeyXml;
            string savedAllowedHosts = AppUpdates.SettingAllowedHosts, savedChannel = AppUpdates.SettingChannel;
            AppUpdates.SettingManifestUrl = ""; AppUpdates.SettingPublicKeyXml = ""; AppUpdates.SettingAllowedHosts = ""; AppUpdates.SettingChannel = "";
            w.CheckForUpdates();
            PumpUpd();
            CheckUpdatesUI.That(w.OverlayVisible && DialogUpd(w).Contains("更新服务尚未配置"), "unconfigured manual check shows clear notice");
            ClickDialogUpd(w, "关闭");
            CheckUpdatesUI.That(!w.OverlayVisible, "unconfigured notice dismissed");
            CheckUpdatesUI.That(w.UpdateAutoStatusText().Contains("更新服务尚未配置"), "update panel explains missing configuration");
            AppUpdates.SettingManifestUrl = savedManifestUrl; AppUpdates.SettingPublicKeyXml = savedPublicKey;
            AppUpdates.SettingAllowedHosts = savedAllowedHosts; AppUpdates.SettingChannel = savedChannel;
            CheckUpdatesUI.That(AppUpdates.IsConfigured, "production update configuration restored after notice check");

            Preferences oldPrefs = new Preferences { checkUpdates = false, updatePrefsVersion = 0 };
            w.prefs = oldPrefs; w.NormalizePreferences();
            CheckUpdatesUI.That(oldPrefs.checkUpdates && oldPrefs.updatePrefsVersion == 1, "one-time preference migration enables automatic updates");
            oldPrefs.checkUpdates = false;
            CheckUpdatesUI.That(w.UpdateAutoStatusText().Contains("自动更新已关闭"), "disabled automatic updates are stated truthfully");
            w.prefs = new Preferences { folder = sandbox, checkUpdates = true, updatePrefsVersion = 1, servers = new List<ServerEntry>(),
                bundled = new ServerEntry { id = Guid.NewGuid().ToString("N"), name = "群星驿站 · 本群", address = "", version = "", source = "" },
                standalone = new ServerEntry { id = Guid.NewGuid().ToString("N"), name = "旧优化示例", address = "", version = "", source = "" } };
            w.NormalizePreferences();

            using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider(2048))
            using (UpdateTestServer server = new UpdateTestServer()) {
                string publicXml = rsa.ToXmlString(false);
                string baseUrl = "http://127.0.0.1:" + server.Port;
                byte[] package = new byte[600 * 1024];
                for (int i = 0; i < package.Length; i++) package[i] = (byte)((i * 31 + 7) % 251);
                string packageSha = CheckUpdatesUI.Sha256Hex(package);
                string signerSha = CheckUpdatesUI.Sha256Hex(Encoding.UTF8.GetBytes("starpost-ui-test-signer-not-production"));
                UpdateTestRoutes routes = new UpdateTestRoutes();
                routes.Package = package;
                server.Handler = routes.Handle;
                AppUpdates.SettingManifestUrl = baseUrl + "/manifest.json";
                AppUpdates.SettingPublicKeyXml = publicXml;
                AppUpdates.SettingChannel = "stable";
                AppUpdates.SettingAllowedHosts = "127.0.0.1";
                AppUpdates.SettingAllowLoopbackHttpForTests = true;
                AppUpdates.InstallerSignerReader = delegate(string path) { return signerSha; };
                routes.Manifest = Encoding.UTF8.GetBytes(CheckUpdatesUI.MakeManifest(rsa, CheckUpdatesUI.BuildPayload("3.6.2", "stable", baseUrl + "/package.exe", packageSha, signerSha, package.Length, "界面测试更新说明。", "2027-01-01T00:00:00Z")));

                // 2) Manual check finds a signed newer version and shows manifest facts without downloading.
                w.CheckForUpdates();
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return w.OverlayVisible && DialogUpd(w).Contains("发现新版本"); }, 5000), "manual check opens update dialog");
                string found = DialogUpd(w);
                CheckUpdatesUI.That(found.Contains("群星驿站 3.6.2") && found.Contains("stable") && found.Contains("界面测试更新说明") && found.Contains("下载并校验") && found.Contains("稍后") && found.Contains("不会自动安装"), "update dialog shows signed manifest facts and choices");
                CheckUpdatesUI.That(!AppUpdates.IsDownloading && CountUpdateDirs() == baseDirs, "checking for updates does not download");
                CaptureUpd(shell, Path.Combine(pictures, "UpdateFound.png"));
                ClickDialogUpd(w, "稍后");
                CheckUpdatesUI.That(!w.OverlayVisible, "later closes update dialog");

                // 3) Download and verify, then show the verified dialog without launching anything.
                w.CheckForUpdates();
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return w.OverlayVisible && DialogUpd(w).Contains("发现新版本"); }, 5000), "second manual check opens update dialog");
                ClickDialogUpd(w, "下载并校验");
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return DialogUpd(w).Contains("更新已校验"); }, 10000), "download finishes and shows verified dialog");
                string verified = DialogUpd(w);
                CheckUpdatesUI.That(verified.Contains("SHA-256 与签名清单一致") && verified.Contains("Windows 数字签名有效") && verified.Contains("打开安装向导") && verified.Contains("打开所在文件夹"), "verified dialog reports hash and Windows signature and lets user choose");
                CheckUpdatesUI.That(w.verifiedInstallerPath != null && File.Exists(w.verifiedInstallerPath), "verified file exists in updater cache");
                CheckUpdatesUI.That(!AppUpdates.IsDownloading && w.updateDownload == null, "download state cleared after completion");
                CheckUpdatesUI.That(CountUpdateDirs() == baseDirs + 1, "verified download leaves exactly one cache directory");
                CaptureUpd(shell, Path.Combine(pictures, "UpdateVerified.png"));
                ClickDialogUpd(w, "关闭");
                CheckUpdatesUI.That(!w.OverlayVisible, "verified dialog closes");

                // 4) Same version and sha reuses the verified package.
                w.CheckForUpdates();
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return w.OverlayVisible && DialogUpd(w).Contains("更新已校验"); }, 5000), "repeat check reuses verified package");
                CheckUpdatesUI.That(CountUpdateDirs() == baseDirs + 1, "cached verification does not download again");
                ClickDialogUpd(w, "关闭");

                // 4b) Disk cache is reused after in-memory state is cleared (as on a new launch).
                w.verifiedUpdate = null; w.verifiedInstallerPath = null;
                routes.Manifest = Encoding.UTF8.GetBytes(CheckUpdatesUI.MakeManifest(rsa, CheckUpdatesUI.BuildPayload("3.6.2", "stable", baseUrl + "/package.exe", packageSha, signerSha, package.Length, "界面测试更新说明。", "2027-01-01T00:00:00Z")));
                w.CheckForUpdates();
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return w.OverlayVisible && DialogUpd(w).Contains("更新已校验") && DialogUpd(w).Contains("3.6.2"); }, 5000), "manual check reuses verified package from disk cache");
                CheckUpdatesUI.That(CountUpdateDirs() == baseDirs + 1, "disk cache reuse downloads nothing");
                ClickDialogUpd(w, "关闭");

                // 5) Startup: manual preference off skips; latest version and manual no-update both report clearly.
                int beforeOff = CountUpdateDirs();
                w.prefs.checkUpdates = false;
                w.StartupUpdateCheck();
                Thread.Sleep(120); PumpUpd();
                CheckUpdatesUI.That(!w.updateChecking && !w.OverlayVisible && CountUpdateDirs() == beforeOff, "startup check skipped when preference is off");
                w.prefs.checkUpdates = true;
                routes.Manifest = Encoding.UTF8.GetBytes(CheckUpdatesUI.MakeManifest(rsa, CheckUpdatesUI.BuildPayload("3.6.1", "stable", baseUrl + "/package.exe", packageSha, signerSha, package.Length, "已是当前版本。", "2027-01-01T00:00:00Z")));
                w.StartupUpdateCheck();
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return !w.updateChecking && w.updateAutoStage == "latest"; }, 5000), "startup check with no newer version completes silently");
                CheckUpdatesUI.That(!w.OverlayVisible && CountUpdateDirs() == beforeOff && !AppUpdates.IsDownloading, "startup no-update neither downloads nor opens a dialog");
                CheckUpdatesUI.That(w.UpdateAutoStatusText().Contains("当前已是最新版本 3.6.1"), "startup status confirms current version");
                w.CheckForUpdates();
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return w.OverlayVisible && DialogUpd(w).Contains("当前已是最新版本 3.6.1"); }, 5000), "manual check with no newer version gives explicit feedback");
                ClickDialogUpd(w, "关闭");

                // 6) Startup automatically downloads and verifies a newer release, then asks before installation.
                routes.Manifest = Encoding.UTF8.GetBytes(CheckUpdatesUI.MakeManifest(rsa, CheckUpdatesUI.BuildPayload("3.6.3", "stable", baseUrl + "/package.exe", packageSha, signerSha, package.Length, "启动自动更新说明。", "2027-01-02T00:00:00Z")));
                w.StartupUpdateCheck();
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return w.OverlayVisible && DialogUpd(w).Contains("更新已校验") && DialogUpd(w).Contains("3.6.3"); }, 10000), "startup check downloads and verifies new version in background");
                CheckUpdatesUI.That(!DialogUpd(w).Contains("发现新版本") && DialogUpd(w).Contains("打开安装向导") && DialogUpd(w).Contains("不会自动运行"), "automatic update only offers the installer and never runs it");
                CheckUpdatesUI.That(CountUpdateDirs() == baseDirs + 2 && w.updateDownload == null && !AppUpdates.IsDownloading, "automatic update leaves one verified cache directory");
                CheckUpdatesUI.That(w.UpdateAutoStatusText().Contains("更新 3.6.3 已准备就绪"), "update panel reports ready version");
                ClickDialogUpd(w, "关闭");

                // 6b) Startup timeout gives truthful non-blocking status and keeps the current version.
                int beforeHang = CountUpdateDirs();
                int savedTimeout = AppUpdates.SettingManifestTimeoutMs;
                AppUpdates.SettingManifestTimeoutMs = 600;
                AppUpdates.SettingManifestUrl = baseUrl + "/hang.json";
                server.Handler = delegate(NetworkStream s, string path) { if (path == "/hang.json") { Thread.Sleep(2000); return; } routes.Handle(s, path); };
                w.StartupUpdateCheck();
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return !w.updateChecking && w.updateAutoStage == "failed"; }, 6000), "startup timeout records failure");
                CheckUpdatesUI.That(!w.OverlayVisible && CountUpdateDirs() == beforeHang && w.UpdateAutoStatusText().Contains("检查更新超时") && w.UpdateAutoStatusText().Contains("当前版本 3.6.1 可继续使用"), "startup timeout keeps current version and explains the failure in settings");
                w.SetUpdateAutoStage("idle", "", "");
                AppUpdates.SettingManifestTimeoutMs = savedTimeout;
                AppUpdates.SettingManifestUrl = baseUrl + "/manifest.json";
                server.Handler = routes.Handle;

                // Settings card shows live status and localizes to English.
                w.Navigate(2); w.settingsSection = "update"; w.RenderSettingsProHost();
                CheckUpdatesUI.That(TextUpd(w.settingsHost).Contains("启动时自动检查并下载更新"), "settings exposes automatic update status");
                I18n.Configure("en");
                w.SetUpdateAutoStage("failed", "", "network timeout");
                CheckUpdatesUI.That(w.UpdateAutoStatusText().Contains("The automatic update did not complete") && w.UpdateAutoStatusText().Contains("network timeout"), "automatic update status has an English translation");
                I18n.Configure("zh");
                w.SetUpdateAutoStage("idle", "", "");
                w.Navigate(7);

                // 7) Failed download is cleaned up, reports failure, and "Retry download" succeeds without another check.
                int beforeFail = CountUpdateDirs();
                routes.FailNextDownload = true;
                routes.Manifest = Encoding.UTF8.GetBytes(CheckUpdatesUI.MakeManifest(rsa, CheckUpdatesUI.BuildPayload("3.6.5", "stable", baseUrl + "/fail.exe", packageSha, signerSha, package.Length, "失败重试夹具。", "2027-01-03T00:00:00Z")));
                w.CheckForUpdates();
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return w.OverlayVisible && DialogUpd(w).Contains("发现新版本"); }, 5000), "failed-download fixture opens update dialog");
                ClickDialogUpd(w, "下载并校验");
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return w.OverlayVisible && DialogUpd(w).Contains("更新未完成") && DialogUpd(w).Contains("重试下载"); }, 10000), "download failure shows retry action");
                CheckUpdatesUI.That(CountUpdateDirs() == beforeFail && w.updateDownload == null && !AppUpdates.IsDownloading, "failed download removes partial cache and clears state");
                CheckUpdatesUI.That(w.UpdateAutoStatusText().Contains("自动更新未完成"), "background status records download failure for the update panel");
                routes.FailNextDownload = false;
                ClickDialogUpd(w, "重试下载");
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return DialogUpd(w).Contains("更新已校验") && DialogUpd(w).Contains("3.6.5"); }, 10000), "retry download verifies the package");
                CheckUpdatesUI.That(CountUpdateDirs() == beforeFail + 1, "retry leaves one verified cache directory");
                ClickDialogUpd(w, "关闭");

                // 8) Cancel while downloading cleans partial cache and never offers the installer.
                int beforeSlow = CountUpdateDirs();
                routes.Manifest = Encoding.UTF8.GetBytes(CheckUpdatesUI.MakeManifest(rsa, CheckUpdatesUI.BuildPayload("3.6.4", "stable", baseUrl + "/slow.exe", packageSha, signerSha, package.Length, "慢速下载夹具。", "2027-01-03T00:00:00Z")));
                w.CheckForUpdates();
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return w.OverlayVisible && DialogUpd(w).Contains("发现新版本"); }, 5000), "slow manifest opens update dialog");
                ClickDialogUpd(w, "下载并校验");
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return DialogUpd(w).Contains("正在下载更新"); }, 3000), "download dialog opens");
                CheckUpdatesUI.That(routes.HalfSent.Wait(5000), "slow download reaches half of body");
                PumpUpd();
                CheckUpdatesUI.That(AppUpdates.IsDownloading && w.updateDownload != null, "download is active before cancel");
                CheckUpdatesUI.That(DialogUpd(w).Contains("取消下载"), "download dialog offers cancel");
                CheckUpdatesUI.That(CountUpdateDirs() == beforeSlow + 1, "in-progress download has its own temp directory");
                ClickDialogUpd(w, "取消下载");
                routes.ReleaseSlow.Set();
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return DialogUpd(w).Contains("下载已取消"); }, 6000), "cancel button reports cancelled download");
                CheckUpdatesUI.That(w.updateDownload == null && !AppUpdates.IsDownloading, "cancel clears download state");
                CheckUpdatesUI.That(CountUpdateDirs() == beforeSlow, "cancel removes partial temp directory");
                CheckUpdatesUI.That(!DialogUpd(w).Contains("打开安装向导"), "cancelled download never offers installer");
                ClickDialogUpd(w, "关闭");

                // 9) Background download is non-modal; ready prompt waits for a blocking notice to close.
                routes.HalfSent.Reset(); routes.ReleaseSlow.Reset();
                routes.Manifest = Encoding.UTF8.GetBytes(CheckUpdatesUI.MakeManifest(rsa, CheckUpdatesUI.BuildPayload("3.6.6", "stable", baseUrl + "/slow.exe", packageSha, signerSha, package.Length, "后台更新夹具。", "2027-01-04T00:00:00Z")));
                int beforeBg = CountUpdateDirs();
                w.StartupUpdateCheck();
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return w.updateDownload != null && routes.HalfSent.IsSet; }, 5000), "startup background download begins without a dialog");
                CheckUpdatesUI.That(!w.OverlayVisible && w.updateAutoStage == "downloading" && w.UpdateAutoStatusText().Contains("正在后台下载更新 3.6.6"), "background download reports status without blocking");
                CheckUpdatesUI.That(CountUpdateDirs() == beforeBg + 1, "background download uses one temp directory");
                w.CheckForUpdates(); PumpUpd();
                CheckUpdatesUI.That(w.OverlayVisible && DialogUpd(w).Contains("已有更新正在下载"), "manual check during background download explains wait");
                routes.ReleaseSlow.Set();
                CheckUpdatesUI.That(PumpUpdUntil(delegate { return w.updateDownload == null && w.verifiedUpdate != null && w.verifiedUpdate.Version == "3.6.6"; }, 10000), "background download verifies while overlay is open");
                CheckUpdatesUI.That(w.OverlayVisible && DialogUpd(w).Contains("已有更新正在下载") && !DialogUpd(w).Contains("更新已校验"), "ready prompt waits until blocking dialog closes");
                CheckUpdatesUI.That(w.UpdateAutoStatusText().Contains("更新 3.6.6 已准备就绪"), "settings status records ready background update");
                ClickDialogUpd(w, "关闭");
                CheckUpdatesUI.That(w.OverlayVisible && DialogUpd(w).Contains("更新已校验") && DialogUpd(w).Contains("3.6.6"), "closing blocking dialog presents the verified update prompt");
                CheckUpdatesUI.That(CountUpdateDirs() == beforeBg + 1, "background update leaves exactly one verified cache directory");
                ClickDialogUpd(w, "关闭");
                w.Close();
            }
        } finally {
            try { if (!w.updateClosed) w.Close(); } catch { }
            try { if (Directory.Exists(rootUpdates)) foreach (string dir in Directory.GetDirectories(rootUpdates)) if (!baselineDirs.Contains(dir)) Directory.Delete(dir, true); } catch { }
        }
    }
}

static class CheckUpdatesUI {
    static int n;
    internal static void That(bool condition, string what) {
        if (!condition) throw new Exception("FAIL: " + what);
        n++; Console.WriteLine("PASS: " + what);
    }
    internal static string Sha256Hex(byte[] data) {
        using (SHA256 sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
    }
    internal static string BuildPayload(string version, string channel, string url, string sha256, string signerSha256, object size, string notes, string publishedAt) {
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["version"] = version; m["channel"] = channel; m["url"] = url; m["sha256"] = sha256;
        m["signerSha256"] = signerSha256; m["size"] = size; m["notes"] = notes; m["publishedAt"] = publishedAt;
        return new JavaScriptSerializer().Serialize(m);
    }
    internal static string MakeManifest(RSACryptoServiceProvider rsa, string payloadJson) {
        byte[] payload = Encoding.UTF8.GetBytes(payloadJson);
        byte[] signature = rsa.SignData(payload, "SHA256");
        Dictionary<string, object> m = new Dictionary<string, object>();
        m["format"] = "starpost-update-v1"; m["payload"] = Convert.ToBase64String(payload); m["signature"] = Convert.ToBase64String(signature);
        return new JavaScriptSerializer().Serialize(m);
    }
    [STAThread] public static int Main(string[] args) {
        try {
            Console.OutputEncoding = new UTF8Encoding(false);
            new Application();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            string sandbox = Path.Combine(args[0], "StarpostLocalFiles330"); Directory.CreateDirectory(sandbox);
            MainWindow.TestUpdatesUI(args[1], sandbox, args[2]);
            Console.WriteLine("Total " + n);
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex.ToString()); return 1; }
    }
}

sealed class UpdateTestRoutes {
    public byte[] Manifest;
    public byte[] Package;
    public readonly ManualResetEventSlim HalfSent = new ManualResetEventSlim(false);
    public readonly ManualResetEventSlim ReleaseSlow = new ManualResetEventSlim(false);
    public bool FailNextDownload;

    public void Handle(NetworkStream stream, string path) {
        if (path == "/manifest.json") { Respond(stream, 200, "application/json", Manifest); return; }
        if (path == "/package.exe") { Respond(stream, 200, "application/octet-stream", Package); return; }
        if (path == "/fail.exe") {
            if (FailNextDownload) { Respond(stream, 404, "application/json", new byte[0]); return; }
            Respond(stream, 200, "application/octet-stream", Package); return;
        }
        if (path == "/slow.exe") { RespondSlow(stream, Package, HalfSent, ReleaseSlow); return; }
        Respond(stream, 404, "application/json", new byte[0]);
    }

    static void WriteHead(NetworkStream stream, int status, string contentType, long contentLength) {
        StringBuilder head = new StringBuilder();
        head.Append("HTTP/1.1 ").Append(status).Append(status == 200 ? " OK" : " Not Found").Append("\r\n");
        head.Append("Content-Type: ").Append(contentType).Append("\r\n");
        head.Append("Content-Length: ").Append(contentLength).Append("\r\n");
        head.Append("Connection: close\r\n\r\n");
        byte[] bytes = Encoding.ASCII.GetBytes(head.ToString());
        stream.Write(bytes, 0, bytes.Length);
    }
    static void Respond(NetworkStream stream, int status, string contentType, byte[] body) {
        byte[] data = body ?? new byte[0];
        WriteHead(stream, status, contentType, data.Length);
        if (data.Length > 0) stream.Write(data, 0, data.Length);
        stream.Flush();
    }
    static void RespondSlow(NetworkStream stream, byte[] body, ManualResetEventSlim halfSent, ManualResetEventSlim release) {
        WriteHead(stream, 200, "application/octet-stream", body.Length);
        int half = body.Length / 2;
        stream.Write(body, 0, half); stream.Flush();
        halfSent.Set();
        release.Wait(5000);
        stream.Write(body, half, body.Length - half); stream.Flush();
    }
}

sealed class UpdateTestServer : IDisposable {
    readonly TcpListener listener;
    readonly Thread thread;
    volatile bool stopped;
    public Action<NetworkStream, string> Handler;
    public int Port { get; private set; }
    public UpdateTestServer() {
        listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        thread = new Thread(AcceptLoop); thread.IsBackground = true; thread.Start();
    }
    void AcceptLoop() {
        while (!stopped) {
            TcpClient client;
            try { client = listener.AcceptTcpClient(); } catch (Exception) { break; }
            ThreadPool.QueueUserWorkItem(delegate(object state) { Serve((TcpClient)state); }, client);
        }
    }
    void Serve(TcpClient client) {
        try {
            using (client) {
                client.ReceiveTimeout = 5000; client.SendTimeout = 5000;
                NetworkStream stream = client.GetStream();
                string path = ReadPath(stream);
                if (path == null) return;
                Action<NetworkStream, string> handler = Handler;
                if (handler != null) handler(stream, path);
            }
        } catch (Exception) { }
    }
    static string ReadPath(NetworkStream stream) {
        byte[] buffer = new byte[8192]; int total = 0;
        while (total < buffer.Length) {
            int n = stream.Read(buffer, total, buffer.Length - total);
            if (n <= 0) break;
            total += n;
            string text = Encoding.ASCII.GetString(buffer, 0, total);
            int end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
            if (end < 0) continue;
            int lineEnd = text.IndexOf("\r\n", StringComparison.Ordinal);
            if (lineEnd < 0) return null;
            string[] parts = text.Substring(0, lineEnd).Split(' ');
            if (parts.Length < 2) return null;
            string target = parts[1];
            int q = target.IndexOf('?');
            return q >= 0 ? target.Substring(0, q) : target;
        }
        return null;
    }
    public void Dispose() { stopped = true; try { listener.Stop(); } catch { } }
}
}
