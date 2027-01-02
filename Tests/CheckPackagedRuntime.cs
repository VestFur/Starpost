using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Starpost {
sealed partial class MainWindow {
    // 测试专用窗口夹具：沿用 CheckUpdatesUI 的自建窗口方式，不进入真实启动流程（不触发旧环境弹窗/单实例/更新网络）。
    internal MainWindow(Grid shell, string sandbox) {
        preview = false; view = shell; Content = shell; distribution = new Distribution();
        prefs = new Preferences { folder = sandbox, servers = new List<ServerEntry>(),
            bundled = new ServerEntry { id = Guid.NewGuid().ToString("N"), name = "群星驿站 · 本群", address = "", version = "", source = "" },
            standalone = new ServerEntry { id = Guid.NewGuid().ToString("N"), name = "旧优化示例", address = "", version = "", source = "" } };
        tab = 7; Width = 1240; Height = 760; ConnectLibrary();
    }

    internal string PackTestSettingsProText(string section) {
        settingsHost = new StackPanel();
        settingsSection = section; settingsQuery = "";
        RenderSettingsProHost();
        return CheckPackagedRuntime.TextOf(settingsHost);
    }

    internal string PackTestEntriesText(string section) {
        StringBuilder sb = new StringBuilder();
        foreach (SettingEntry item in SettingEntries(section)) {
            sb.AppendLine((item.Title ?? "") + "|" + (item.Detail ?? "") + "|" + (item.ActionLabel ?? "") + "|" + (item.Action == null ? "none" : "action"));
        }
        return sb.ToString();
    }

    internal string PackTestEntryDetail(string section, string title) {
        foreach (SettingEntry item in SettingEntries(section)) if (item.Title == title) return item.Detail;
        return null;
    }

    internal bool PackTestEntryHasAction(string section, string title) {
        foreach (SettingEntry item in SettingEntries(section)) if (item.Title == title) return item.Action != null;
        return false;
    }

    internal bool PackTestInvokeSetting(string section, string title) {
        foreach (SettingEntry item in SettingEntries(section)) {
            if (item.Title == title && item.Action != null) { item.Action(); return true; }
        }
        return false;
    }

    internal string PackTestUpdateAutoStatus() { return UpdateAutoStatusText(); }
    internal void PackTestSetUpdateAutoStage(string stage, string version, string error) { SetUpdateAutoStage(stage, version, error); }
    internal string PackTestUpdateStatusBlockText() { return updateStatusBlock == null ? null : updateStatusBlock.Text; }
    internal string PackTestUpdateAutoStage() { return updateAutoStage; }
    internal bool PackTestUpdateChecking() { return updateChecking; }
    internal bool PackTestDownloadActive() { return updateDownload != null || AppUpdates.IsDownloading; }
    internal void PackTestCheckForUpdates() { CheckForUpdates(); }
    internal void PackTestStartupUpdateCheck() { StartupUpdateCheck(); }
    internal void PackTestStartUpdateDownload(UpdateInfo info) { StartUpdateDownload(info); }
    internal void PackTestShowVerifiedDialog(UpdateInfo info, string path) { ShowVerifiedDialog(info, path); }
    internal void PackTestLaunchVerifiedInstaller(UpdateInfo info, string path) { LaunchVerifiedInstaller(info, path); }
    internal void PackTestToggleCheckUpdates() { ToggleCheckUpdates(); }
    internal void PackTestToggleStartup() { ToggleStartup(); }
    internal bool PackTestCheckUpdatesPreference() { return prefs.checkUpdates; }
    internal void PackTestDismiss() { Dismiss(); }
    internal bool PackTestOverlayVisible() { return OverlayVisible; }
    internal string PackTestDialogText() { return CheckPackagedRuntime.TextOf(Dialog) + "\n" + CheckPackagedRuntime.TextOf(UI<StackPanel>("DialogFooter")); }
}

sealed class FakeStartupBackend : IStartupBackend {
    public StartupStatus QueryStatus = StartupStatus.Disabled;
    public StartupStatus RequestResult = StartupStatus.Disabled;
    public Exception QueryError;
    public Exception RequestError;
    public Exception DisableError;
    public int QueryCalls;
    public int RequestCalls;
    public int DisableCalls;

    public StartupStatus Query() {
        QueryCalls++;
        if (QueryError != null) throw QueryError;
        return QueryStatus;
    }

    public StartupStatus RequestEnable() {
        RequestCalls++;
        if (RequestError != null) throw RequestError;
        return RequestResult;
    }

    public void Disable() {
        DisableCalls++;
        if (DisableError != null) throw DisableError;
    }
}

public static class CheckPackagedRuntime {
    static int passed = 0;
    static int failed = 0;
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    internal static void Check(string name, bool ok, string detail = null) {
        if (ok) { passed++; Console.WriteLine("PASS: " + name); }
        else { failed++; Console.WriteLine("FAIL: " + name + (String.IsNullOrEmpty(detail) ? "" : " [" + detail + "]")); }
    }

    static void Section(string name, Action test) {
        try { test(); }
        catch (Exception ex) {
            failed++;
            Console.WriteLine("FAIL: " + name + " threw " + ex.GetType().Name + ": " + ex.Message);
            Console.WriteLine(ex.StackTrace);
            try { RuntimeMode.ResetForTests(); } catch { }
            try { StartupManager.ClearBackendForTests(); } catch { }
        }
    }

    static Exception Catch(Action action) {
        try { action(); return null; }
        catch (Exception ex) { return ex; }
    }

    static void ExpectUpdateException(string label, Action action, string expectedPart) {
        Exception ex = Catch(action);
        bool ok = ex is UpdateException && ex.Message != null && ex.Message.Contains(expectedPart);
        Check(label, ok, ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message);
    }

    internal static string TextOf(DependencyObject node) {
        StringBuilder sb = new StringBuilder();
        Gather(node, sb);
        return sb.ToString();
    }

    static void Gather(DependencyObject node, StringBuilder sb) {
        if (node == null) return;
        TextBlock text = node as TextBlock;
        if (text != null) { sb.AppendLine(text.Text ?? ""); }
        Button button = node as Button;
        if (button != null) { string label = button.Content as string; if (label != null) sb.AppendLine(label); }
        Panel panel = node as Panel;
        if (panel != null) { foreach (UIElement child in panel.Children) Gather(child, sb); return; }
        Border border = node as Border;
        if (border != null) { if (border.Child != null) Gather(border.Child, sb); return; }
        ContentControl content = node as ContentControl;
        if (content != null) { DependencyObject child = content.Content as DependencyObject; if (child != null) Gather(child, sb); return; }
        Decorator decorator = node as Decorator;
        if (decorator != null && decorator.Child != null) Gather(decorator.Child, sb);
    }

    static string ReadSource(string root, string rel) {
        return File.ReadAllText(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)), Encoding.UTF8);
    }

    static int CountOccurrences(string text, string part) {
        int count = 0, at = 0;
        while ((at = text.IndexOf(part, at, StringComparison.Ordinal)) >= 0) { count++; at += part.Length; }
        return count;
    }

    static string ReadStartupRunValue() {
        try {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey, false)) {
                if (key == null) return "<no-key>";
                object value = key.GetValue("Starpost", null);
                return value == null ? "<missing>" : Convert.ToString(value);
            }
        } catch (Exception ex) { return "<error:" + ex.GetType().Name + ">"; }
    }

    static int CountUpdateDirs() {
        string root = AppUpdates.UpdatesRoot();
        return Directory.Exists(root) ? Directory.GetDirectories(root).Length : 0;
    }

    static UpdateInfo DummyUpdate() {
        return new UpdateInfo("9.9.9", AppUpdates.ProductionChannel,
            "https://raw.githubusercontent.com/VestFur/Starpost/main/updates/packages/Starpost-9.9.9.exe",
            new string('a', 64), new string('b', 64), 123456, "fixture update notes", DateTimeOffset.UtcNow);
    }

    // ---------- 1. RuntimeMode ----------
    static void TestRuntimeMode() {
        RuntimeMode.ResetForTests();
        Check("host process is detected unpackaged", RuntimeMode.PackageState == RuntimePackageState.Unpackaged, "state=" + RuntimeMode.PackageState);
        Check("host: IsUnpackaged true, IsPackaged false", RuntimeMode.IsUnpackaged && !RuntimeMode.IsPackaged);
        Check("host: IsUpdateManagedByWindows false", !RuntimeMode.IsUpdateManagedByWindows);
        Check("direct API query on host returns Unpackaged", RuntimeMode.QueryPackageIdentity() == RuntimePackageState.Unpackaged);

        Check("interpret ERROR_SUCCESS(0) as Packaged", RuntimeMode.InterpretPackageResult(0) == RuntimePackageState.Packaged);
        Check("interpret ERROR_INSUFFICIENT_BUFFER(122) as Packaged", RuntimeMode.InterpretPackageResult(RuntimeMode.ErrorInsufficientBuffer) == RuntimePackageState.Packaged);
        Check("interpret APPMODEL_ERROR_NO_PACKAGE(15700) as Unpackaged", RuntimeMode.InterpretPackageResult(RuntimeMode.AppModelErrorNoPackage) == RuntimePackageState.Unpackaged);
        Check("interpret legacy 157 as Unpackaged", RuntimeMode.InterpretPackageResult(157) == RuntimePackageState.Unpackaged);
        Check("interpret ERROR_ACCESS_DENIED(5) as Unknown", RuntimeMode.InterpretPackageResult(5) == RuntimePackageState.Unknown);
        Check("interpret -1 as Unknown", RuntimeMode.InterpretPackageResult(-1) == RuntimePackageState.Unknown);
        Check("only RuntimeMode.cs maps raw package API results", RuntimeMode.InterpretPackageResult(122) != RuntimeMode.InterpretPackageResult(5));

        RuntimeMode.SetOverrideForTests(true);
        Check("override packaged: state Packaged", RuntimeMode.PackageState == RuntimePackageState.Packaged && RuntimeMode.IsPackaged && !RuntimeMode.IsUnpackaged);
        Check("override packaged: IsUpdateManagedByWindows true", RuntimeMode.IsUpdateManagedByWindows);
        RuntimeMode.SetOverrideForTests(false);
        Check("override unpackaged: state Unpackaged", RuntimeMode.PackageState == RuntimePackageState.Unpackaged && RuntimeMode.IsUnpackaged && !RuntimeMode.IsPackaged);
        RuntimeMode.SetOverrideForTests(null);
        Check("override null restores real detection", RuntimeMode.IsUnpackaged);

        int hookCalls = 0;
        RuntimeMode.SetDetectionHookForTests(delegate { hookCalls++; return RuntimePackageState.Packaged; });
        bool first = RuntimeMode.IsPackaged, second = RuntimeMode.IsPackaged, third = RuntimeMode.IsPackaged;
        Check("detection result is cached across property reads", first && second && third && hookCalls == 1, "calls=" + hookCalls);
        RuntimeMode.ResetForTests();
        Check("ResetForTests clears test state and cache", RuntimeMode.IsUnpackaged && RuntimeMode.PackageState == RuntimePackageState.Unpackaged);

        int throwingCalls = 0;
        RuntimeMode.SetDetectionHookForTests(delegate { throwingCalls++; throw new InvalidOperationException("simulated detection failure"); });
        Check("hook exception degrades to Unknown without throwing", RuntimeMode.PackageState == RuntimePackageState.Unknown);
        Check("Unknown is neither packaged nor unpackaged", !RuntimeMode.IsPackaged && !RuntimeMode.IsUnpackaged);
        Check("Unknown is treated conservatively as Windows-managed updates", RuntimeMode.IsUpdateManagedByWindows);
        RuntimeMode.PackageState.ToString();
        Check("detection failure result is cached too", throwingCalls == 1 && RuntimeMode.PackageState == RuntimePackageState.Unknown, "calls=" + throwingCalls);

        int switchCalls = 0;
        RuntimeMode.SetDetectionHookForTests(delegate { switchCalls++; if (switchCalls == 1) return RuntimePackageState.Packaged; throw new InvalidOperationException("must not be called twice"); });
        Check("cached hook value survives subsequent hook failures", RuntimeMode.IsPackaged && RuntimeMode.IsPackaged && switchCalls == 1);

        RuntimeMode.SetOverrideForTests(true);
        RuntimeMode.SetOverrideForTests(true);
        Check("repeated override packaged unchanged", RuntimeMode.IsPackaged);
        RuntimeMode.ResetForTests();
        Check("final reset returns to real unpackaged host", RuntimeMode.IsUnpackaged);
    }

    // ---------- 2. AppUpdates ----------
    static void TestAppUpdates() {
        string sUrl = AppUpdates.SettingManifestUrl;
        string sKey = AppUpdates.SettingPublicKeyXml;
        string sChannel = AppUpdates.SettingChannel;
        string sHosts = AppUpdates.SettingAllowedHosts;
        bool sLoop = AppUpdates.SettingAllowLoopbackHttpForTests;
        int sConnect = AppUpdates.SettingConnectTimeoutMs, sRw = AppUpdates.SettingReadWriteTimeoutMs;
        int sManifest = AppUpdates.SettingManifestTimeoutMs, sDownload = AppUpdates.SettingDownloadTimeoutMs;
        int sRedirects = AppUpdates.SettingMaxRedirects, sMaxManifest = AppUpdates.SettingMaxManifestBytes;
        int sPayload = AppUpdates.SettingMaxPayloadBytes, sNotes = AppUpdates.SettingMaxNotesLength;
        long sMaxPackage = AppUpdates.SettingMaxPackageBytes;
        Func<string, string> sSigner = AppUpdates.InstallerSignerReader;
        try {
            RuntimeMode.ResetForTests();
            Check("production manifest URL constant unchanged", AppUpdates.ProductionManifestUrl == "https://raw.githubusercontent.com/VestFur/Starpost/main/updates/stable.json");
            Check("production channel remains stable", AppUpdates.ProductionChannel == "stable" && AppUpdates.Channel == "stable");
            Check("production public key constant unchanged", AppUpdates.ProductionPublicKeyXml.StartsWith("<RSAKeyValue>", StringComparison.Ordinal) && AppUpdates.ProductionPublicKeyXml.EndsWith("</RSAKeyValue>", StringComparison.Ordinal));
            Check("unpackaged: update chain is configured and supported", AppUpdates.IsConfigured && AppUpdates.IsSelfUpdateSupported);
            Check("unpackaged: not downloading at rest", !AppUpdates.IsDownloading);

            UpdateInfo dummy = DummyUpdate();
            string fakePath = Path.Combine(Path.GetTempPath(), "StarpostPackagedRuntimeTest", "not-downloaded.exe");
            Exception ex;

            // 非打包保持原链：这些调用在旧校验处失败（不触网、不启动进程）。
            ExpectUpdateException("unpackaged CheckForUpdate still validates version after guard", delegate { AppUpdates.CheckForUpdate("not-a-version", CancellationToken.None); }, "当前版本格式无效");
            ExpectUpdateException("unpackaged DownloadAndVerify(null) keeps original error", delegate { AppUpdates.DownloadAndVerify(null, CancellationToken.None, null); }, "没有可下载的更新");
            ExpectUpdateException("unpackaged PrepareInstallerLaunch(dummy, empty) keeps original error", delegate { AppUpdates.PrepareInstallerLaunch(dummy, ""); }, "没有已校验的更新包");
            ExpectUpdateException("unpackaged PrepareInstallerLaunch(null, null) keeps original error", delegate { AppUpdates.PrepareInstallerLaunch(null, null); }, "没有已校验的更新包");
            ExpectUpdateException("unpackaged OpenInstaller(null, null) keeps original error", delegate { AppUpdates.OpenInstaller(null, null); }, "没有已校验的更新包");
            Check("unpackaged FindVerifiedDownload(null) returns null", AppUpdates.FindVerifiedDownload(null) == null);

            int beforeDirs = CountUpdateDirs();
            RuntimeMode.SetOverrideForTests(true);
            Check("packaged: IsSelfUpdateSupported false", !AppUpdates.IsSelfUpdateSupported);
            Check("packaged: configuration fields untouched (IsConfigured true)", AppUpdates.IsConfigured);

            ex = Catch(delegate { AppUpdates.CheckForUpdate("3.6.1", CancellationToken.None); });
            Check("packaged CheckForUpdate throws UpdateException with App Installer message", ex is UpdateException && ex.Message == AppUpdates.PackagedUpdateMessage && ex.Message.Contains("App Installer"), ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message);
            ex = Catch(delegate { AppUpdates.DownloadAndVerify(dummy, CancellationToken.None, null); });
            Check("packaged DownloadAndVerify(dummy) blocked before download", ex is UpdateException && ex.Message == AppUpdates.PackagedUpdateMessage && !AppUpdates.IsDownloading, ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message);
            ex = Catch(delegate { AppUpdates.DownloadAndVerify(null, CancellationToken.None, null); });
            Check("packaged DownloadAndVerify(null) blocked before argument check", ex is UpdateException && ex.Message == AppUpdates.PackagedUpdateMessage, ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message);
            Check("packaged FindVerifiedDownload(dummy) returns null", AppUpdates.FindVerifiedDownload(dummy) == null);
            ex = Catch(delegate { AppUpdates.PrepareInstallerLaunch(dummy, fakePath); });
            Check("packaged PrepareInstallerLaunch blocked", ex is UpdateException && ex.Message == AppUpdates.PackagedUpdateMessage, ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message);
            ex = Catch(delegate { AppUpdates.PrepareInstallerLaunch(null, null); });
            Check("packaged PrepareInstallerLaunch(null) blocked before argument check", ex is UpdateException && ex.Message == AppUpdates.PackagedUpdateMessage, ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message);
            ex = Catch(delegate { AppUpdates.OpenInstaller(dummy, fakePath); });
            Check("packaged OpenInstaller blocked without launching", ex is UpdateException && ex.Message == AppUpdates.PackagedUpdateMessage, ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message);
            ex = Catch(delegate { AppUpdates.OpenInstaller(null, null); });
            Check("packaged OpenInstaller(null) blocked before argument check", ex is UpdateException && ex.Message == AppUpdates.PackagedUpdateMessage, ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message);
            Check("packaged update attempts left cache directories unchanged", CountUpdateDirs() == beforeDirs, "before=" + beforeDirs + " after=" + CountUpdateDirs());
            Check("packaged update attempts left no active download", !AppUpdates.IsDownloading && !File.Exists(fakePath));

            // Unknown 状态（探测异常）保守拦截。
            RuntimeMode.SetDetectionHookForTests(delegate { throw new InvalidOperationException("simulated detection failure"); });
            Check("unknown runtime state: IsSelfUpdateSupported false", RuntimeMode.PackageState == RuntimePackageState.Unknown && !AppUpdates.IsSelfUpdateSupported);
            ex = Catch(delegate { AppUpdates.CheckForUpdate("3.6.1", CancellationToken.None); });
            Check("unknown runtime state: CheckForUpdate blocked conservatively", ex is UpdateException && ex.Message == AppUpdates.PackagedUpdateMessage, ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message);

            RuntimeMode.ResetForTests();
            Check("reset restores unpackaged update support", AppUpdates.IsSelfUpdateSupported);
        } finally {
            RuntimeMode.ResetForTests();
            AppUpdates.SettingManifestUrl = sUrl; AppUpdates.SettingPublicKeyXml = sKey; AppUpdates.SettingChannel = sChannel;
            AppUpdates.SettingAllowedHosts = sHosts; AppUpdates.SettingAllowLoopbackHttpForTests = sLoop;
            AppUpdates.SettingConnectTimeoutMs = sConnect; AppUpdates.SettingReadWriteTimeoutMs = sRw;
            AppUpdates.SettingManifestTimeoutMs = sManifest; AppUpdates.SettingDownloadTimeoutMs = sDownload;
            AppUpdates.SettingMaxRedirects = sRedirects; AppUpdates.SettingMaxManifestBytes = sMaxManifest;
            AppUpdates.SettingMaxPayloadBytes = sPayload; AppUpdates.SettingMaxNotesLength = sNotes;
            AppUpdates.SettingMaxPackageBytes = sMaxPackage; AppUpdates.InstallerSignerReader = sSigner;
        }
    }

    // ---------- 3. StartupManager ----------
    static void TestStartupManager() {
        RuntimeMode.ResetForTests();
        StartupManager.ClearBackendForTests();
        string cmd = StartupManager.Command();
        Check("StartupManager command keeps --autostart", cmd.EndsWith("\" --autostart", StringComparison.Ordinal) && cmd.StartsWith("\"", StringComparison.Ordinal), cmd);
        Check("StartupManager TaskId is StarpostStartup", StartupManager.TaskId == "StarpostStartup");
        Check("DescribeStatus disabled text", StartupManager.DescribeStatus(StartupStatus.Disabled, false).Contains("已关闭"));
        Check("DescribeStatus enabled text", StartupManager.DescribeStatus(StartupStatus.Enabled, false).Contains("已开启"));
        string dUser = StartupManager.DescribeStatus(StartupStatus.DisabledByUser, false);
        Check("DescribeStatus DisabledByUser truthfully shows off and user setting", dUser.Contains("禁用") && dUser.Contains("当前显示为关闭") && dUser.Contains("Windows 设置"));
        string dPolicy = StartupManager.DescribeStatus(StartupStatus.DisabledByPolicy, false);
        Check("DescribeStatus DisabledByPolicy truthfully shows off", dPolicy.Contains("策略") && dPolicy.Contains("当前显示为关闭"));
        Check("DescribeStatus EnabledByPolicy shows enabled", StartupManager.DescribeStatus(StartupStatus.EnabledByPolicy, false).Contains("已由系统策略开启"));
        Check("DescribeStatus Unavailable explains unavailable", StartupManager.DescribeStatus(StartupStatus.Unavailable, false).Contains("暂时无法读取"));
        string eUser = StartupManager.DescribeStatus(StartupStatus.DisabledByUser, true);
        Check("DescribeStatus English DisabledByUser", eUser.Contains("Disabled by you") && eUser.Contains("shown as off"));
        Check("DescribeStatus English enabled/disabled/unavailable", StartupManager.DescribeStatus(StartupStatus.Enabled, true).Contains("enabled") && StartupManager.DescribeStatus(StartupStatus.Disabled, true).Contains("off") && StartupManager.DescribeStatus(StartupStatus.Unavailable, true).Contains("unavailable"));

        // 非打包：只读原 HKCU Run，不调用 SetEnabled。
        StartupStatus hostStatus = StartupManager.Status();
        Check("unpackaged status reads legacy HKCU Run (Enabled or Disabled)", hostStatus == StartupStatus.Enabled || hostStatus == StartupStatus.Disabled, "status=" + hostStatus);
        Check("unpackaged IsEnabled matches registry status", StartupManager.IsEnabled() == (hostStatus == StartupStatus.Enabled));
        string legacyZh = StartupManager.DetailText(false);
        string legacyEn = StartupManager.DetailText(true);
        Check("unpackaged DetailText keeps original Chinese text", legacyZh.StartsWith("当前：", StringComparison.Ordinal) && legacyZh.Contains("登录 Windows 后打开主窗口，默认关闭。"), legacyZh);
        Check("unpackaged DetailText keeps original English text", legacyEn.StartsWith("Currently: ", StringComparison.Ordinal) && legacyEn.Contains("Opens the main window after Windows sign-in; off by default."), legacyEn);
        Check("unpackaged DetailText does not mention StartupTask management", !legacyZh.Contains("由 Windows 启动任务") && !legacyEn.Contains("Managed by Windows startup task"));

        RuntimeMode.SetOverrideForTests(true);
        FakeStartupBackend fake = new FakeStartupBackend();
        StartupManager.SetBackendForTests(fake);
        try {
            fake.QueryStatus = StartupStatus.Disabled;
            Check("fake packaged: Disabled -> false", !StartupManager.IsEnabled() && StartupManager.Status() == StartupStatus.Disabled && fake.QueryCalls >= 1);
            fake.QueryStatus = StartupStatus.DisabledByUser;
            Check("fake packaged: DisabledByUser is shown as off/not enabled", !StartupManager.IsEnabled() && StartupManager.Status() == StartupStatus.DisabledByUser && fake.QueryCalls >= 2);
            fake.QueryStatus = StartupStatus.Enabled;
            Check("fake packaged: Enabled -> true", StartupManager.IsEnabled() && StartupManager.Status() == StartupStatus.Enabled);
            fake.QueryStatus = StartupStatus.EnabledByPolicy;
            Check("fake packaged: EnabledByPolicy -> true", StartupManager.IsEnabled() && StartupManager.Status() == StartupStatus.EnabledByPolicy);
            fake.QueryStatus = StartupStatus.DisabledByPolicy;
            Check("fake packaged: DisabledByPolicy -> false", !StartupManager.IsEnabled() && StartupManager.Status() == StartupStatus.DisabledByPolicy);
            fake.QueryStatus = StartupStatus.Unavailable;
            Check("fake packaged: Unavailable -> false", !StartupManager.IsEnabled() && StartupManager.Status() == StartupStatus.Unavailable);
            fake.QueryStatus = (StartupStatus)99;
            Check("fake packaged: out-of-range status degrades to Unavailable", StartupManager.Status() == StartupStatus.Unavailable && !StartupManager.IsEnabled());

            fake.QueryError = new InvalidOperationException("query failed");
            Check("fake packaged: Query exception tolerated as Unavailable", StartupManager.Status() == StartupStatus.Unavailable && !StartupManager.IsEnabled());
            fake.QueryError = null;

            fake.QueryStatus = StartupStatus.DisabledByUser;
            string d = StartupManager.DetailText(false);
            Check("packaged detail uses Windows startup task prefix and DisabledByUser text", d.Contains("由 Windows 启动任务（StarpostStartup）管理") && d.Contains("当前显示为关闭") && d.Contains("禁用"), d);
            string de = StartupManager.DetailText(true);
            Check("packaged English detail uses managed prefix and user-disabled text", de.Contains("Managed by Windows startup task (StarpostStartup)") && de.Contains("Disabled by you"), de);

            // 开启成功路径
            fake.RequestResult = StartupStatus.Enabled;
            Exception ex = Catch(delegate { StartupManager.SetEnabled(true); });
            Check("fake packaged: RequestEnable success (Enabled) does not throw", ex == null && fake.RequestCalls == 1, ex == null ? "calls=" + fake.RequestCalls : ex.Message);
            fake.RequestResult = StartupStatus.EnabledByPolicy;
            ex = Catch(delegate { StartupManager.SetEnabled(true); });
            Check("fake packaged: RequestEnable success (EnabledByPolicy) does not throw", ex == null && fake.RequestCalls == 2 && fake.DisableCalls == 0);

            // 开启被用户/策略/不可用/其他状态拒绝
            fake.RequestResult = StartupStatus.DisabledByUser;
            ex = Catch(delegate { StartupManager.SetEnabled(true); });
            Check("fake packaged: user-disabled refuses with clear message", ex is InvalidOperationException && ex.Message.Contains("禁用") && ex.Message.Contains("Windows 设置") && fake.RequestCalls == 3, ex == null ? "no exception" : ex.Message);
            fake.RequestResult = StartupStatus.DisabledByPolicy;
            ex = Catch(delegate { StartupManager.SetEnabled(true); });
            Check("fake packaged: policy-disabled refuses with clear message", ex is InvalidOperationException && ex.Message.Contains("策略") && fake.RequestCalls == 4, ex == null ? "no exception" : ex.Message);
            fake.RequestResult = StartupStatus.Unavailable;
            ex = Catch(delegate { StartupManager.SetEnabled(true); });
            Check("fake packaged: unavailable refuses with clear message", ex is InvalidOperationException && ex.Message.Contains("不可用") && fake.RequestCalls == 5, ex == null ? "no exception" : ex.Message);
            fake.RequestResult = StartupStatus.Disabled;
            ex = Catch(delegate { StartupManager.SetEnabled(true); });
            Check("fake packaged: Disabled result refuses with current status", ex is InvalidOperationException && ex.Message.Contains("没有开启") && ex.Message.Contains("Disabled") && fake.RequestCalls == 6, ex == null ? "no exception" : ex.Message);
            fake.RequestResult = (StartupStatus)99;
            ex = Catch(delegate { StartupManager.SetEnabled(true); });
            Check("fake packaged: invalid RequestEnable result refuses", ex is InvalidOperationException && ex.Message.Contains("没有开启") && fake.RequestCalls == 7, ex == null ? "no exception" : ex.Message);

            fake.RequestResult = StartupStatus.Enabled;
            fake.RequestError = new COMException("simulated enable failure");
            ex = Catch(delegate { StartupManager.SetEnabled(true); });
            Check("fake packaged: RequestEnable exception wrapped with task id and cause", ex is InvalidOperationException && ex.Message.Contains("未能开启 Windows 启动任务") && ex.Message.Contains("StarpostStartup") && ex.Message.Contains("simulated enable failure"), ex == null ? "no exception" : ex.Message);
            fake.RequestError = new InvalidOperationException("backend says user disabled");
            ex = Catch(delegate { StartupManager.SetEnabled(true); });
            Check("fake packaged: InvalidOperationException from backend propagates unchanged", ex is InvalidOperationException && ex.Message == "backend says user disabled", ex == null ? "no exception" : ex.Message);
            fake.RequestError = null;

            // 关闭
            fake.DisableError = new COMException("simulated disable failure");
            ex = Catch(delegate { StartupManager.SetEnabled(false); });
            Check("fake packaged: Disable exception wrapped with task id and cause", ex is InvalidOperationException && ex.Message.Contains("未能关闭 Windows 启动任务") && ex.Message.Contains("StarpostStartup") && ex.Message.Contains("simulated disable failure"), ex == null ? "no exception" : ex.Message);
            fake.DisableError = new InvalidOperationException("backend disable refused");
            ex = Catch(delegate { StartupManager.SetEnabled(false); });
            Check("fake packaged: InvalidOperationException from Disable propagates unchanged", ex is InvalidOperationException && ex.Message == "backend disable refused", ex == null ? "no exception" : ex.Message);
            fake.DisableError = null;
            int beforeDisable = fake.DisableCalls;
            ex = Catch(delegate { StartupManager.SetEnabled(false); });
            Check("fake packaged: Disable success does not throw", ex == null && fake.DisableCalls == beforeDisable + 1, ex == null ? "disableCalls=" + fake.DisableCalls : ex.Message);

            StartupManager.ClearBackendForTests();
            // 真实 WinRT 反射后端：在非打包测试宿主上必然拿不到包身份，只走失败分支，不写 HKCU。
            StartupStatus realStatus = StartupManager.Status();
            Check("real packaged backend on unpackaged host degrades to Unavailable", realStatus == StartupStatus.Unavailable, "status=" + realStatus);
            Check("real packaged backend on unpackaged host reports not enabled", !StartupManager.IsEnabled());
            string realDetail = StartupManager.DetailText(false);
            Check("real packaged backend detail says temporarily unavailable", realDetail.Contains("由 Windows 启动任务（StarpostStartup）管理") && realDetail.Contains("暂时无法读取"), realDetail);
            ex = Catch(delegate { StartupManager.SetEnabled(true); });
            Check("real packaged backend enable fails clearly on unpackaged host", ex is InvalidOperationException && ex.Message.Contains("Windows 启动任务") && ex.Message.Contains("StarpostStartup"), ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message);
            ex = Catch(delegate { StartupManager.SetEnabled(false); });
            Check("real packaged backend disable fails clearly on unpackaged host", ex is InvalidOperationException && ex.Message.Contains("Windows 启动任务") && ex.Message.Contains("StarpostStartup"), ex == null ? "no exception" : ex.GetType().Name + ": " + ex.Message);
        } finally {
            StartupManager.ClearBackendForTests();
            RuntimeMode.ResetForTests();
        }
    }

    // ---------- 4. 数据根与旧环境 ----------
    static UninstallRecord Rec(string key, string scope, string name, bool windowsInstaller, string uninstall) {
        UninstallRecord r = new UninstallRecord();
        r.KeyName = key; r.Scope = scope; r.DisplayName = name; r.DisplayVersion = "3.6.1";
        r.WindowsInstaller = windowsInstaller; r.UninstallString = uninstall;
        return r;
    }

    static void TestInstallerDefaultsAndLegacy() {
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string expectedHome = Path.Combine(local, "Starpost-Local-330");
        string expectedLegacy = Path.Combine(local, "StarpostLocalFiles330");
        Check("STARPOST_TEST_HOME is set by runner", !String.IsNullOrEmpty(Environment.GetEnvironmentVariable("STARPOST_TEST_HOME")));
        Check("LauncherDataFolder = %LOCALAPPDATA%\\Starpost-Local-330", InstallerDefaults.LauncherDataFolder() == expectedHome, InstallerDefaults.LauncherDataFolder());
        Check("Legacy MSI default game folder = %LOCALAPPDATA%\\StarpostLocalFiles330", InstallerDefaults.LegacyMsiDefaultGameFolder() == expectedLegacy, InstallerDefaults.LegacyMsiDefaultGameFolder());
        Check("Packaged default game folder reuses launcher root", InstallerDefaults.PackagedDefaultGameFolder() == expectedHome);
        Check("packaged and legacy MSI default folders are distinct", InstallerDefaults.PackagedDefaultGameFolder() != InstallerDefaults.LegacyMsiDefaultGameFolder());
        RuntimeMode.SetOverrideForTests(true);
        Check("packaged GameFolder ignores legacy DataDir registry", InstallerDefaults.GameFolder() == null);
        RuntimeMode.SetOverrideForTests(false);
        Check("unpackaged GameFolder with STARPOST_TEST_HOME does not read real DataDir", InstallerDefaults.GameFolder() == null);
        RuntimeMode.ResetForTests();

        // UninstallRecord 纯逻辑
        Check("Starpost product name matches Starpost/群星驿站", LegacyEnvironment.IsStarpostProductName("Starpost") && LegacyEnvironment.IsStarpostProductName("群星驿站 3.6") && LegacyEnvironment.IsStarpostProductName("starpost-launcher"));
        Check("non-Starpost product names rejected", !LegacyEnvironment.IsStarpostProductName("Notepad") && !LegacyEnvironment.IsStarpostProductName("Minecraft Launcher") && !LegacyEnvironment.IsStarpostProductName("") && !LegacyEnvironment.IsStarpostProductName(null));
        Check("MSI record with WindowsInstaller flag recognized", LegacyEnvironment.LooksLikeLegacyMsi(Rec("{GUID}", "HKLM", "群星驿站", true, "MsiExec.exe /I{GUID}")));
        Check("MSI record with msiexec uninstall string recognized", LegacyEnvironment.LooksLikeLegacyMsi(Rec("{GUID}", "HKCU", "Starpost", false, "msiexec.exe /x {GUID}")));
        Check("non-MSI Starpost record and non-Starpost MSI record rejected", !LegacyEnvironment.LooksLikeLegacyMsi(Rec("Starpost", "HKCU", "Starpost", false, "C:\\Starpost\\uninstall.exe")) && !LegacyEnvironment.LooksLikeLegacyMsi(Rec("{X}", "HKLM", "Other App", true, "MsiExec.exe /X{X}")));
        List<UninstallRecord> records = new List<UninstallRecord>();
        records.Add(Rec("{11111111-1111-1111-1111-111111111111}", "HKLM", "群星驿站", true, "MsiExec.exe /I{111}"));
        records.Add(Rec("{22222222-2222-2222-2222-222222222222}", "HKCU", "Starpost (Current User)", false, "msiexec /x {222}"));
        records.Add(Rec("Starpost", "HKCU", "Starpost portable", false, "C:\\Starpost\\uninstall.exe"));
        records.Add(Rec("{33333333-3333-3333-3333-333333333333}", "HKLM", "Other App", true, "MsiExec.exe /I{333}"));
        records.Add(null);
        List<LegacyMsiEntry> selected = LegacyEnvironment.SelectLegacyMsi(records);
        Check("SelectLegacyMsi keeps only Starpost MSI records from HKCU/HKLM", selected.Count == 2 && selected[0].Scope == "HKLM" && selected[1].Scope == "HKCU" && selected[0].ProductCode == "{11111111-1111-1111-1111-111111111111}" && selected[1].ProductCode == "{22222222-2222-2222-2222-222222222222}", "count=" + selected.Count);
        Check("SelectLegacyMsi(null) returns empty", LegacyEnvironment.SelectLegacyMsi(null).Count == 0);

        Check("WindowsApps path detection", LegacyEnvironment.IsWindowsAppsPath(@"C:\Program Files\WindowsApps\Publisher.Starpost_1.0.0.0_x64__abc\Starpost.exe") && LegacyEnvironment.IsWindowsAppsPath(@"c:\program files\windowsapps\Publisher.Starpost_1.0.0.0_x64__abc\Starpost.exe"));
        Check("non-WindowsApps paths rejected", !LegacyEnvironment.IsWindowsAppsPath(@"C:\Program Files\Starpost\Starpost.exe") && !LegacyEnvironment.IsWindowsAppsPath(@"C:\Program Files\WindowsAppsOld\Starpost.exe") && !LegacyEnvironment.IsWindowsAppsPath(@"C:\Starpost\Starpost.exe") && !LegacyEnvironment.IsWindowsAppsPath("") && !LegacyEnvironment.IsWindowsAppsPath(null));

        int currentPid = 105;
        List<LegacyProcessSnapshot> snaps = new List<LegacyProcessSnapshot>();
        snaps.Add(new LegacyProcessSnapshot { ProcessId = 100, ExecutablePath = @"C:\Program Files\Starpost\Starpost.exe", PathKnown = true });
        snaps.Add(new LegacyProcessSnapshot { ProcessId = 101, ExecutablePath = @"C:\Program Files\WindowsApps\Publisher.Starpost_1.0.0.0_x64__abc\Starpost.exe", PathKnown = true });
        snaps.Add(new LegacyProcessSnapshot { ProcessId = 102, ExecutablePath = null, PathKnown = false });
        snaps.Add(new LegacyProcessSnapshot { ProcessId = 103, ExecutablePath = "", PathKnown = true });
        snaps.Add(new LegacyProcessSnapshot { ProcessId = 104, ExecutablePath = @"c:\program files\windowsapps\Publisher.Starpost_2.0.0.0_x64__abc\Starpost.exe", PathKnown = true });
        snaps.Add(new LegacyProcessSnapshot { ProcessId = currentPid, ExecutablePath = @"C:\Old\Starpost.exe", PathKnown = true });
        snaps.Add(null);

        LegacyEnvironmentReport packagedReport = LegacyEnvironment.Classify(true, null, snaps, currentPid);
        Check("packaged process classification counts", packagedReport.MustBlock && packagedReport.ForeignProcesses.Count == 1 && packagedReport.UnknownPathProcesses.Count == 2, "foreign=" + packagedReport.ForeignProcesses.Count + " unknown=" + packagedReport.UnknownPathProcesses.Count);
        Check("foreign legacy process recognized by pid", packagedReport.ForeignProcesses.Count == 1 && packagedReport.ForeignProcesses[0].ProcessId == 100);
        Check("WindowsApps processes and current pid excluded; unreadable path kept conservatively", packagedReport.UnknownPathProcesses.Count == 2 && packagedReport.UnknownPathProcesses[0].ProcessId == 102 && packagedReport.UnknownPathProcesses[1].ProcessId == 103);
        Check("packaged with only own/WindowsApps processes is not blocked", !LegacyEnvironment.Classify(true, null, new List<LegacyProcessSnapshot> { snaps[1], snaps[4], snaps[5] }, currentPid).MustBlock);
        Check("packaged with no issues is not blocked", !LegacyEnvironment.Classify(true, null, null, currentPid).MustBlock);

        LegacyEnvironmentReport withMsi = LegacyEnvironment.Classify(true, selected, snaps, currentPid);
        Check("packaged classification collects MSI entries and processes", withMsi.MustBlock && withMsi.LegacyMsi.Count == 2 && withMsi.ForeignProcesses.Count == 1 && withMsi.UnknownPathProcesses.Count == 2);
        LegacyEnvironmentReport unpackagedReport = LegacyEnvironment.Classify(false, selected, snaps, currentPid);
        Check("unpackaged never blocks on legacy MSI or processes", !unpackagedReport.MustBlock && unpackagedReport.LegacyMsi.Count == 0 && unpackagedReport.ForeignProcesses.Count == 0 && unpackagedReport.UnknownPathProcesses.Count == 0 && !unpackagedReport.PackagedMode);
        LegacyEnvironmentReport msiOnly = LegacyEnvironment.Classify(true, selected, null, currentPid);
        Check("packaged with legacy MSI only is blocked", msiOnly.MustBlock && msiOnly.LegacyMsi.Count == 2);

        RuntimeMode.ResetForTests();
        LegacyEnvironmentReport realUnpackaged = LegacyEnvironment.Detect();
        Check("Detect() unpackaged returns empty non-blocking report", !realUnpackaged.PackagedMode && !realUnpackaged.MustBlock && realUnpackaged.LegacyMsi.Count == 0 && realUnpackaged.ForeignProcesses.Count == 0 && realUnpackaged.UnknownPathProcesses.Count == 0);
        RuntimeMode.SetOverrideForTests(true);
        LegacyEnvironmentReport realPackagedReadOnly = LegacyEnvironment.Detect();
        Check("Detect() packaged performs read-only ARP/process scan and reports consistently", realPackagedReadOnly.PackagedMode && realPackagedReadOnly.MustBlock == (realPackagedReadOnly.LegacyMsi.Count > 0 || realPackagedReadOnly.ForeignProcesses.Count > 0 || realPackagedReadOnly.UnknownPathProcesses.Count > 0), "msi=" + realPackagedReadOnly.LegacyMsi.Count + " foreign=" + realPackagedReadOnly.ForeignProcesses.Count + " unknown=" + realPackagedReadOnly.UnknownPathProcesses.Count);
        RuntimeMode.ResetForTests();

        string msg = LegacyEnvironment.BlockingMessage(withMsi);
        Check("blocking message explains parallel-use block", msg.Contains("已阻止") && msg.Contains("避免两个版本同时使用同一份数据"));
        Check("blocking message lists MSI display name/scope/product code", msg.Contains("群星驿站") && msg.Contains("HKLM") && msg.Contains("{11111111-1111-1111-1111-111111111111}") && msg.Contains("HKCU"));
        Check("blocking message lists foreign process and unknown-path process", msg.Contains("PID 100") && msg.Contains(@"C:\Program Files\Starpost\Starpost.exe") && msg.Contains("PID 102") && msg.Contains("无法读取程序路径，按旧版进程保守处理"));
        Check("blocking message gives manual steps: backup, exit, uninstall, App Installer, migrate", msg.Contains("1. 备份旧数据") && msg.Contains("2. 退出正在运行的旧版") && msg.Contains("3. 手动卸载旧 MSI") && msg.Contains("4. 从 App Installer 安装 MSIX 版") && msg.Contains("5. 手动迁移数据"));
        Check("blocking message mentions both data roots and no silent migration", msg.Contains(expectedLegacy) && msg.Contains(expectedHome) && msg.Contains("应用不会静默迁移或删除旧 MSI 数据") && msg.Contains("不会结束旧进程"));
        Check("blocking message mentions no auto delete/uninstall", msg.Contains("不会结束旧进程、卸载旧版") && msg.Contains("不会改动或删除任何旧数据"));
        string msiOnlyMsg = LegacyEnvironment.BlockingMessage(msiOnly);
        Check("MSI-only message has no process section", msiOnlyMsg.Contains("已安装的旧版 MSI") && !msiOnlyMsg.Contains("正在运行的旧版群星驿站进程"));
    }

    // ---------- 5. 静态源码检查 ----------
    static void TestStaticSources(string root) {
        string runtime = ReadSource(root, "Engine/RuntimeMode.cs");
        string startup = ReadSource(root, "Engine/StartupManager.cs");
        string legacy = ReadSource(root, "Engine/LegacyEnvironment.cs");
        string installer = ReadSource(root, "Engine/InstallerDefaults.cs");
        string appUpdates = ReadSource(root, "Engine/AppUpdates.cs");
        string window = ReadSource(root, "UI/Window.cs");
        string updatesUi = ReadSource(root, "UI/UpdatesUI.cs");
        string settingsCenter = ReadSource(root, "UI/SettingsCenter.cs");
        string settingsPro = ReadSource(root, "UI/SettingsPro.cs");
        string prefs360 = ReadSource(root, "UI/Preferences360.cs");
        string buildPy = ReadSource(root, "Build.py");
        string manifest = ReadSource(root, "Installer/Msix/AppxManifest.template.xml");

        Match task = Regex.Match(manifest, "<desktop:StartupTask[^>]*TaskId=\"([^\"]+)\"[^>]*>");
        Check("MSIX manifest declares a desktop:StartupTask", task.Success);
        Check("StartupManager.TaskId matches MSIX manifest TaskId", task.Success && task.Groups[1].Value == StartupManager.TaskId, task.Success ? task.Groups[1].Value : "not found");
        string taskTag = task.Success ? task.Value : "";
        Check("MSIX manifest StartupTask stays Enabled=false by default", taskTag.Contains("Enabled=\"false\""), taskTag);
        Check("WinRT StartupTask type is referenced by StartupManager", startup.Contains("\"Windows.ApplicationModel.StartupTask, Windows.ApplicationModel, ContentType=WindowsRuntime\"") && startup.Contains("RequestEnableAsync") && startup.Contains(".Disable"));
        Check("WinRT async reflection uses declared interface return type", startup.Contains("AwaitOperation(operation, getAsync.ReturnType, action)") && startup.Contains("operationType.GetMethod(\"GetResults\"") && !startup.Contains("operation.GetType().GetInterfaces()"));

        Check("Build.py includes RuntimeMode.cs and LegacyEnvironment.cs", buildPy.Contains("Engine/RuntimeMode.cs") && buildPy.Contains("Engine/LegacyEnvironment.cs"));
        Check("Build.py still includes AppUpdates/UpdatesUI/StartupManager sources", buildPy.Contains("Engine/AppUpdates.cs") && buildPy.Contains("UI/UpdatesUI.cs") && buildPy.Contains("Engine/StartupManager.cs"));

        int rawApiFiles = 0;
        foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories)) {
            string rel = file.Substring(root.Length).TrimStart('\\', '/');
            if (rel.StartsWith("Tests", StringComparison.OrdinalIgnoreCase)) continue;
            if (File.ReadAllText(file, Encoding.UTF8).Contains("GetCurrentPackageFullName")) rawApiFiles++;
        }
        Check("GetCurrentPackageFullName appears only in Engine/RuntimeMode.cs", rawApiFiles == 1 && runtime.Contains("GetCurrentPackageFullName") && !legacy.Contains("GetCurrentPackageFullName") && !appUpdates.Contains("GetCurrentPackageFullName") && !startup.Contains("GetCurrentPackageFullName"), "files=" + rawApiFiles);
        Check("RuntimeMode uses kernel32 P/Invoke and caches state", runtime.Contains("[DllImport(\"kernel32.dll\"") && runtime.Contains("cachedState"));
        Check("RuntimeMode exposes test-only override/hook", runtime.Contains("internal static void SetOverrideForTests") && runtime.Contains("internal static void SetDetectionHookForTests") && runtime.Contains("internal static RuntimePackageState InterpretPackageResult"));
        Check("AppUpdates guards check/download/installer paths", CountOccurrences(appUpdates, "RequireUnpackaged();") >= 4 && appUpdates.Contains("if (IsPackagedRuntime()) return null;") && appUpdates.Contains("PackagedUpdateMessage"));
        Check("AppUpdates production manifest URL is unchanged", appUpdates.Contains("public const string ProductionManifestUrl = \"https://raw.githubusercontent.com/VestFur/Starpost/main/updates/stable.json\";"));

        Check("UpdatesUI has packaged guard and managed notice helper", updatesUi.Contains("RuntimeMode.IsUnpackaged") && updatesUi.Contains("ManagedUpdatesNotice") && updatesUi.Contains("ShowManagedUpdateNotice"));
        Check("SettingsCenter has packaged managed-update entries and data note", settingsCenter.Contains("RuntimeMode.IsUnpackaged") && settingsCenter.Contains("PackagedDataNote") && settingsCenter.Contains("ManagedUpdatesNotice") && settingsCenter.Contains("打包版（MSIX）"));
        Check("SettingsCenter data note says no silent migration", settingsCenter.Contains("也不会自动迁移旧 MSI 数据"));
        Check("SettingsPro has packaged update/data branches", settingsPro.Contains("RuntimeMode.IsUnpackaged") && settingsPro.Contains("ManagedUpdatesNotice") && settingsPro.Contains("PackagedDataNote"));
        Check("Preferences360 has packaged startup and update notes", prefs360.Contains("RuntimeMode.IsUnpackaged") && prefs360.Contains("StartupManager.DetailText") && prefs360.Contains("ManagedUpdatesNotice"));
        Check("InstallerDefaults returns null before reading legacy DataDir when not unpackaged", installer.Contains("if (!RuntimeMode.IsUnpackaged) return null;"));

        Check("Window launch argument validation exists", window.Contains("internal static bool ValidLaunchArguments(string[] args)") && window.Contains("if(!ValidLaunchArguments(args))return 4;"));
        Check("Window no longer rejects missing --autostart", !window.Contains("args[0]!=\"--autostart\"") && !window.Contains("Environment.GetCommandLineArgs"));
        Check("Window runs the main window without requiring --autostart", window.Contains("app.Run(new MainWindow(false,startupFile))"));
        int legacyBlock = window.IndexOf("LegacyEnvironmentReport legacy=LegacyEnvironment.Detect();", StringComparison.Ordinal);
        int mutexPos = window.IndexOf("using(var gate=new Mutex(false,GateName))", StringComparison.Ordinal);
        int runPos = window.IndexOf("app.Run(new MainWindow(false,startupFile))", StringComparison.Ordinal);
        Check("Window checks legacy environment only inside packaged guard", window.Contains("if(RuntimeMode.IsPackaged){") && legacyBlock > 0 && legacyBlock > window.IndexOf("if(RuntimeMode.IsPackaged){", StringComparison.Ordinal));
        Check("Window legacy check runs before single-instance mutex and main window", legacyBlock > 0 && mutexPos > legacyBlock && runPos > mutexPos);
        Check("Window legacy block shows manual instructions and returns without launching", window.Contains("LegacyEnvironment.BlockingMessage(legacy)") && window.Contains("MessageBox.Show(LegacyEnvironment.BlockingMessage(legacy),\"群星驿站\",MessageBoxButton.OK,MessageBoxImage.Warning);return 0;"));

        Check("LegacyEnvironment has no process kill/start, registry write, or file deletion calls", !legacy.Contains(".Kill(") && !legacy.Contains("Process.Start(") && !legacy.Contains("SetValue(") && !legacy.Contains(".DeleteValue(") && !legacy.Contains(".DeleteSubKey") && !legacy.Contains("File.Delete(") && !legacy.Contains("Directory.Delete(") && !legacy.Contains("File.Move(") && !legacy.Contains("Directory.Move("));
        Check("LegacyEnvironment detects ARP under HKCU and HKLM views", legacy.Contains("Registry.CurrentUser") && legacy.Contains("RegistryView.Registry64") && legacy.Contains("RegistryView.Registry32") && legacy.Contains("UninstallPath"));
        Check("LegacyEnvironment process filter uses WindowsApps and conservative unknown", legacy.Contains("GetProcessesByName(\"Starpost\")") && legacy.Contains("IsWindowsAppsPath") && legacy.Contains("UnknownPathProcesses"));

    }

    // ---------- 6. 打包 --autostart 动态/静态验证 ----------
    static void TestWindowLaunchRules(string root) {
        string window = ReadSource(root, "UI/Window.cs");
        // 通过反射调用源码中的真实方法，而不是复制实现。
        Type windowType = typeof(MainWindow);
        MethodInfo method = windowType.GetMethod("ValidLaunchArguments", BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
        Check("real ValidLaunchArguments is reachable for dynamic checks", method != null);
        if (method != null) {
            Func<string[], bool> valid = delegate(string[] a) { return (bool)method.Invoke(null, new object[] { a }); };
            Check("dynamic real ValidLaunchArguments: null/empty accepted", valid(null) && valid(new string[0]));
            Check("dynamic real ValidLaunchArguments: --autostart accepted", valid(new string[] { "--autostart" }));
            Check("dynamic real ValidLaunchArguments: no arguments accepted (StartupTask activation)", valid(new string[0]));
            Check("dynamic real ValidLaunchArguments: pack path accepted", valid(new string[] { @"C:\packs\pack.zip" }));
            Check("dynamic real ValidLaunchArguments: unknown switch rejected", !valid(new string[] { "--bogus" }));
            Check("dynamic real ValidLaunchArguments: multiple args rejected", !valid(new string[] { "--autostart", "x" }));
        }
        Check("Window.cs --autostart references are limited to comment and launch-rule validator", CountOccurrences(window, "--autostart") == 2, "count=" + CountOccurrences(window, "--autostart"));
    }

    // ---------- 7. UI（WPF 真实控件） ----------
    static void TestUi(MainWindow w, string sandbox) {
        RuntimeMode.ResetForTests();
        StartupManager.ClearBackendForTests();
        string dummyPath = Path.Combine(Path.GetTempPath(), "StarpostPackagedRuntimeTest", "ui-not-downloaded.exe");
        UpdateInfo dummy = DummyUpdate();
        int beforeDirs = CountUpdateDirs();

        RuntimeMode.SetOverrideForTests(true);
        try {
            // SettingsCenter 条目
            string entriesBehavior = w.PackTestEntriesText("behavior");
            string entriesUpdate = w.PackTestEntriesText("update");
            string entriesData = w.PackTestEntriesText("data");
            Check("SC packaged behavior lists startup and managed update (no auto-update toggle)", entriesBehavior.Contains("开机自启动") && entriesBehavior.Contains("由 Windows 启动任务（StarpostStartup）管理") && entriesBehavior.Contains("更新由 Windows 管理") && entriesBehavior.Contains("App Installer") && !entriesBehavior.Contains("启动时自动检查并下载更新"), entriesBehavior);
            Check("SC packaged update replaces manual check with managed notice", entriesUpdate.Contains("当前版本") && entriesUpdate.Contains("更新由 Windows 管理") && entriesUpdate.Contains("App Installer") && !entriesUpdate.Contains("手动检查更新") && !w.PackTestEntryHasAction("update", "更新由 Windows 管理"), entriesUpdate);
            Check("SC packaged data keeps roots and adds package data note", entriesData.Contains("游戏数据目录") && entriesData.Contains("启动器数据目录") && entriesData.Contains("打包版数据位置") && entriesData.Contains("打包版（MSIX）") && entriesData.Contains("StarpostLocalFiles330") && entriesData.Contains("也不会自动迁移旧 MSI 数据") && entriesData.Contains(sandbox), entriesData);
            Check("SC packaged data note keeps legacy MSI default explicit", entriesData.Contains(InstallerDefaults.LegacyMsiDefaultGameFolder()), entriesData);

            // SettingsPro 页面
            string proUpdate = w.PackTestSettingsProText("update");
            Check("SP packaged update page explains Windows/App Installer management", proUpdate.Contains("更新由 Windows 管理") && proUpdate.Contains("App Installer") && proUpdate.Contains("应用内不下载、不运行安装包") && proUpdate.Contains("启动器") && !proUpdate.Contains("启动时自动检查并下载更新"), proUpdate);
            string proData = w.PackTestSettingsProText("data");
            Check("SP packaged data page adds package data note and keeps legacy path", proData.Contains("游戏数据目录") && proData.Contains("启动器数据目录") && proData.Contains("打包版（MSIX）") && proData.Contains("StarpostLocalFiles330") && proData.Contains("也不会自动迁移旧 MSI 数据") && proData.Contains(sandbox), proData);
            string proBehavior = w.PackTestSettingsProText("behavior");
            Check("SP packaged behavior page shows StartupTask detail and managed update notice", proBehavior.Contains("登录 Windows 后打开主窗口") && proBehavior.Contains("由 Windows 启动任务（StarpostStartup）管理") && proBehavior.Contains("暂时无法读取") && proBehavior.Contains("App Installer"), proBehavior);

            // 更新状态文本与入口拦截
            w.PackTestSettingsProText("update");
            Check("packaged update page creates the status block", w.PackTestUpdateStatusBlockText() != null && w.PackTestUpdateStatusBlockText().Contains("App Installer"), w.PackTestUpdateStatusBlockText());
            string statusText = w.PackTestUpdateAutoStatus();
            Check("packaged UpdateAutoStatusText returns managed notice", statusText.Contains("App Installer") && statusText.Contains("Windows 设置"));
            w.PackTestStartupUpdateCheck();
            Check("packaged StartupUpdateCheck does nothing visible", !w.PackTestOverlayVisible() && !w.PackTestUpdateChecking() && !w.PackTestDownloadActive() && w.PackTestUpdateAutoStage() == "idle", "stage=" + w.PackTestUpdateAutoStage());
            Check("packaged StartupUpdateCheck keeps status block on managed notice", w.PackTestUpdateStatusBlockText() != null && w.PackTestUpdateStatusBlockText().Contains("App Installer"), w.PackTestUpdateStatusBlockText());
            w.PackTestSetUpdateAutoStage("ready", "9.9.9", "");
            Check("packaged UpdateAutoStatusText stays managed even with stale stage", w.PackTestUpdateAutoStatus().Contains("App Installer") && !w.PackTestUpdateAutoStatus().Contains("9.9.9") && w.PackTestUpdateStatusBlockText().Contains("App Installer"));
            w.PackTestSetUpdateAutoStage("idle", "", "");

            w.PackTestCheckForUpdates();
            string dialog1 = w.PackTestDialogText();
            Check("packaged CheckForUpdates shows managed notice and never checks", w.PackTestOverlayVisible() && dialog1.Contains("更新由 Windows 管理") && dialog1.Contains("App Installer") && !w.PackTestUpdateChecking() && !w.PackTestDownloadActive(), dialog1);
            w.PackTestDismiss();

            w.PackTestStartUpdateDownload(dummy);
            string dialog2 = w.PackTestDialogText();
            Check("packaged StartUpdateDownload shows managed notice and starts nothing", w.PackTestOverlayVisible() && dialog2.Contains("App Installer") && !w.PackTestDownloadActive(), dialog2);
            w.PackTestDismiss();

            w.PackTestShowVerifiedDialog(dummy, dummyPath);
            string dialog3 = w.PackTestDialogText();
            Check("packaged ShowVerifiedDialog shows managed notice instead of installer prompt", w.PackTestOverlayVisible() && dialog3.Contains("App Installer") && !dialog3.Contains("打开安装向导"), dialog3);
            w.PackTestDismiss();

            w.PackTestLaunchVerifiedInstaller(dummy, dummyPath);
            string dialog4 = w.PackTestDialogText();
            Check("packaged LaunchVerifiedInstaller shows managed notice without launching", w.PackTestOverlayVisible() && dialog4.Contains("App Installer") && !w.PackTestDownloadActive(), dialog4);
            w.PackTestDismiss();

            bool beforePref = w.PackTestCheckUpdatesPreference();
            w.PackTestToggleCheckUpdates();
            string dialog5 = w.PackTestDialogText();
            Check("packaged ToggleCheckUpdates shows notice and leaves preference unchanged", w.PackTestOverlayVisible() && dialog5.Contains("App Installer") && w.PackTestCheckUpdatesPreference() == beforePref, dialog5);
            w.PackTestDismiss();
            Check("packaged UI update attempts left no cache directory", CountUpdateDirs() == beforeDirs && !File.Exists(dummyPath));

            // 打包 ToggleStartup 使用注入 fake：用户禁用必须如实提示失败
            FakeStartupBackend fake = new FakeStartupBackend();
            fake.QueryStatus = StartupStatus.DisabledByUser;
            fake.RequestResult = StartupStatus.DisabledByUser;
            StartupManager.SetBackendForTests(fake);
            w.PackTestToggleStartup();
            string dialog6 = w.PackTestDialogText();
            Check("packaged ToggleStartup surfaces user-disabled error in dialog", w.PackTestOverlayVisible() && dialog6.Contains("未能修改启动项") && dialog6.Contains("禁用") && dialog6.Contains("Windows 设置") && fake.RequestCalls == 1, dialog6);
            w.PackTestDismiss();
            StartupManager.ClearBackendForTests();
        } finally {
            StartupManager.ClearBackendForTests();
            w.PackTestDismiss();
            RuntimeMode.SetOverrideForTests(false);
        }

        // 非打包：原有更新设置/入口文案保持
        string legacyEntriesUpdate = w.PackTestEntriesText("update");
        Check("SC unpackaged update keeps manual check entry and original detail", legacyEntriesUpdate.Contains("手动检查更新") && legacyEntriesUpdate.Contains("读取签名更新清单") && legacyEntriesUpdate.Contains("|action") && !legacyEntriesUpdate.Contains("更新由 Windows 管理"), legacyEntriesUpdate);
        string legacyEntriesBehavior = w.PackTestEntriesText("behavior");
        Check("SC unpackaged behavior keeps auto-update toggle and legacy startup text", legacyEntriesBehavior.Contains("启动时自动检查并下载更新") && legacyEntriesBehavior.Contains("开机自启动") && legacyEntriesBehavior.Contains("当前：") && legacyEntriesBehavior.Contains("登录 Windows 后打开主窗口，默认关闭。") && !legacyEntriesBehavior.Contains("更新由 Windows 管理"), legacyEntriesBehavior);
        string legacyProUpdate = w.PackTestSettingsProText("update");
        Check("SP unpackaged update page keeps auto-update switch/manual check", legacyProUpdate.Contains("启动时自动检查并下载更新") && legacyProUpdate.Contains("手动检查更新") && !legacyProUpdate.Contains("应用内不下载、不运行安装包"), legacyProUpdate);
        string legacyProData = w.PackTestSettingsProText("data");
        Check("SP unpackaged data page has no packaged-only note", legacyProData.Contains("游戏数据目录") && legacyProData.Contains("启动器数据目录") && !legacyProData.Contains("打包版（MSIX）"), legacyProData);
        string legacyProBehavior = w.PackTestSettingsProText("behavior");
        Check("SP unpackaged behavior page has no packaged startup/update notes", legacyProBehavior.Contains("登录 Windows 后打开主窗口") && !legacyProBehavior.Contains("由 Windows 启动任务（StarpostStartup）管理") && !legacyProBehavior.Contains("App Installer"), legacyProBehavior);
        string legacyStatus = w.PackTestUpdateAutoStatus();
        Check("unpackaged UpdateAutoStatusText is original status, not managed notice", !legacyStatus.Contains("Windows 应用安装程序") && !legacyStatus.Contains("App Installer"), legacyStatus);
        RuntimeMode.ResetForTests();
    }

    [STAThread]
    public static int Main(string[] args) {
        try {
            Console.OutputEncoding = new UTF8Encoding(false);
            if (args.Length < 1) { Console.Error.WriteLine("usage: CheckPackagedRuntime.exe <starpost-root> [sandbox]"); return 2; }
            string root = Path.GetFullPath(args[0]);
            string sandbox = args.Length > 1 ? Path.GetFullPath(args[1]) : Path.Combine(Path.GetTempPath(), "StarpostPackagedRuntimeTest", "home");
            Directory.CreateDirectory(sandbox);
            string beforeRun = ReadStartupRunValue();
            try {
                Section("RuntimeMode", TestRuntimeMode);
                Section("AppUpdates", TestAppUpdates);
                Section("StartupManager", TestStartupManager);
                Section("InstallerDefaults and LegacyEnvironment", TestInstallerDefaultsAndLegacy);
                Section("Static sources", delegate { TestStaticSources(root); });
                Section("Window launch rules", delegate { TestWindowLaunchRules(root); });
                Section("WPF UI", delegate {
                    new Application();
                    SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
                    Grid shell;
                    using (FileStream f = File.OpenRead(Path.Combine(root, "UI", "Shell.xaml"))) shell = (Grid)XamlReader.Load(f);
                    MainWindow w = new MainWindow(shell, sandbox);
                    try {
                        shell.Measure(new Size(1240, 760)); shell.Arrange(new Rect(0, 0, 1240, 760)); shell.UpdateLayout();
                        TestUi(w, sandbox);
                    } finally {
                        try { w.PackTestDismiss(); } catch { }
                        try { w.Close(); } catch { }
                    }
                });
            } finally {
                RuntimeMode.ResetForTests();
                StartupManager.ClearBackendForTests();
            }
            string afterRun = ReadStartupRunValue();
            Check("HKCU Run\\Starpost unchanged after all tests", beforeRun == afterRun, beforeRun + " -> " + afterRun);
            int total = passed + failed;
            Console.WriteLine("Total " + total + " checks: passed=" + passed + " failed=" + failed);
            return failed == 0 ? 0 : 1;
        } catch (Exception ex) {
            Console.Error.WriteLine(ex.ToString());
            return 1;
        }
    }
}
}
