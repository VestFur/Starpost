using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace Starpost {
sealed partial class MainWindow {
    bool updateChecking;
    CancellationTokenSource updateDownload;
    TextBlock updateProgressText;
    TextBlock updateStatusBlock;
    UpdateInfo verifiedUpdate;
    string verifiedInstallerPath;
    bool updateClosed;
    bool updateHooked;
    bool updateReadyPromptPending;
    string updateAutoStage = "idle", updateAutoVersion = "", updateAutoError = "";

    void EnsureUpdateLifecycle() {
        if (updateHooked) return;
        updateHooked = true;
        Closed += delegate { updateClosed = true; CancelUpdateDownload(); };
    }

    string UpdateAutoStatusText() {
        if (!RuntimeMode.IsUnpackaged) return RuntimeMode.ManagedUpdatesNotice(I18n.IsEnglish);
        if (!prefs.checkUpdates) return I18n.T("自动更新已关闭；仍可手动检查更新。");
        if (AppUpdates.ConfigurationProblem() != null) return I18n.T("更新服务尚未配置；完成发布配置后，自动与手动检查才会生效。");
        switch (updateAutoStage) {
            case "checking": return I18n.T("正在检查更新…");
            case "downloading": return String.Format(I18n.T("正在后台下载更新 {0}…"), updateAutoVersion);
            case "ready": return String.Format(I18n.T("更新 {0} 已准备就绪，打开安装向导后由你确认安装。"), updateAutoVersion);
            case "failed": return String.Format(I18n.T("自动更新未完成：{0}。当前版本 {1} 可继续使用。"), updateAutoError, LauncherVersion());
            case "cancelled": return String.Format(I18n.T("更新下载已取消；当前版本 {0} 可继续使用。"), LauncherVersion());
            case "latest": return String.Format(I18n.T("当前已是最新版本 {0}。"), updateAutoVersion);
            default: return I18n.T("启动时自动检查并下载更新；安装前由你确认。");
        }
    }

    void SetUpdateAutoStage(string stage, string version, string error) {
        updateAutoStage = stage ?? "idle";
        updateAutoVersion = version ?? "";
        updateAutoError = error ?? "";
        if (updateStatusBlock != null) updateStatusBlock.Text = UpdateAutoStatusText();
    }

    // 启动时检查一次已配置的签名清单；开启自动更新时在后台下载并校验，完成后只提示，不自动安装。
    void StartupUpdateCheck() {
        if (!RuntimeMode.IsUnpackaged) { if (updateStatusBlock != null) updateStatusBlock.Text = RuntimeMode.ManagedUpdatesNotice(I18n.IsEnglish); return; }
        if (preview || !prefs.checkUpdates || updateChecking || updateDownload != null || AppUpdates.IsDownloading) return;
        if (AppUpdates.ConfigurationProblem() != null) return;
        EnsureUpdateLifecycle();
        RunUpdateCheck(true);
    }

    void CheckForUpdates() {
        if (!RuntimeMode.IsUnpackaged) { ShowManagedUpdateNotice(); return; }
        if (preview) { Notice("检查更新", "预览模式不发起网络请求。"); return; }
        if (updateChecking) { Notice("检查更新", "正在检查更新，请稍候。"); return; }
        if (updateDownload != null || AppUpdates.IsDownloading) { Notice("检查更新", "已有更新正在下载，请等待当前下载完成。"); return; }
        string problem = AppUpdates.ConfigurationProblem();
        if (problem != null) { Notice("检查更新", problem); return; }
        EnsureUpdateLifecycle();
        RunUpdateCheck(false);
    }

    async void RunUpdateCheck(bool startup) {
        if (!RuntimeMode.IsUnpackaged) { if (updateStatusBlock != null) updateStatusBlock.Text = RuntimeMode.ManagedUpdatesNotice(I18n.IsEnglish); return; }
        if (updateChecking) return;
        updateChecking = true;
        if (startup) SetUpdateAutoStage("checking", "", "");
        try {
            string current = LauncherVersion();
            UpdateInfo info = await Task.Run(delegate { return AppUpdates.CheckForUpdate(current, CancellationToken.None); });
            if (updateClosed) return;
            if (info == null) {
                SetUpdateAutoStage("latest", current, "");
                if (!startup) Notice("检查更新", "当前已是最新版本 " + current + "（" + AppUpdates.Channel + " 通道）。");
                return;
            }
            string cached = await Task.Run(delegate { return AppUpdates.FindVerifiedDownload(info); });
            if (updateClosed) return;
            if (cached != null) {
                verifiedUpdate = info;
                verifiedInstallerPath = cached;
                SetUpdateAutoStage("ready", info.Version, "");
                if (startup && OverlayVisible) updateReadyPromptPending = true;
                else ShowVerifiedDialog(info, cached);
                return;
            }
            if (startup) {
                SetUpdateAutoStage("downloading", info.Version, "");
                StartUpdateDownload(info, true);
                return;
            }
            if (startup && OverlayVisible) return;
            ShowUpdateDialog(info);
        } catch (Exception ex) {
            if (!updateClosed) {
                if (startup) SetUpdateAutoStage("failed", "", UpdateProblem(ex));
                else Notice("检查更新", UpdateProblem(ex));
            }
        } finally {
            updateChecking = false;
        }
    }

    static string LauncherVersion() {
        Version v = typeof(MainWindow).Assembly.GetName().Version;
        if (v == null) return "3.7.0";
        return v.Major + "." + v.Minor + "." + (v.Build < 0 ? 0 : v.Build);
    }

    void ShowUpdateDialog(UpdateInfo info) {
        if (!RuntimeMode.IsUnpackaged) { ShowManagedUpdateNotice(); return; }
        if (verifiedUpdate != null && verifiedInstallerPath != null && File.Exists(verifiedInstallerPath) &&
            String.Equals(verifiedUpdate.Version, info.Version, StringComparison.OrdinalIgnoreCase) &&
            String.Equals(verifiedUpdate.Sha256, info.Sha256, StringComparison.OrdinalIgnoreCase)) {
            ShowVerifiedDialog(verifiedUpdate, verifiedInstallerPath);
            return;
        }
        DialogStart("发现新版本", "已通过 RSA 公钥验证签名更新清单。下载后还会核对大小、SHA-256、Windows 数字签名及签名证书指纹。");
        Add(Dialog, Copy("群星驿站 " + info.Version, 26, "#FFE1A4", true));
        TextLine(Dialog, "发布通道：" + info.Channel + "    发布时间：" + info.PublishedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm"), 13, "#C3D0E8", 8);
        TextLine(Dialog, "安装包大小：" + FormatUpdateBytes(info.Size) + "    来源：" + UpdateHost(info.Url), 13, "#C3D0E8", 4);
        TextLine(Dialog, "更新说明", 14, "#8FC8E2", 14, true);
        TextLine(Dialog, String.IsNullOrEmpty(info.Notes) ? "（此版本没有附加说明）" : info.Notes, 14, "#EAF1FF", 6);
        TextLine(Dialog, "SHA-256：" + info.Sha256, 12, "#9DB2D4", 14);
        TextLine(Dialog, "不会自动安装、替换或静默升级。下载并通过校验后，由你选择是否打开安装向导。", 13, "#FFD696", 12);
        DialogActions(ActionButton("稍后", Dismiss), ActionButton("下载并校验", delegate { StartUpdateDownload(info); }, true));
    }

    void StartUpdateDownload(UpdateInfo info) { StartUpdateDownload(info, false); }

    void StartUpdateDownload(UpdateInfo info, bool background) {
        if (!RuntimeMode.IsUnpackaged) { ShowManagedUpdateNotice(); return; }
        if (updateDownload != null || AppUpdates.IsDownloading) {
            if (!background) Notice("下载更新", "已有更新正在下载，请等待当前下载完成。");
            return;
        }
        EnsureUpdateLifecycle();
        CancellationTokenSource cts = new CancellationTokenSource();
        updateDownload = cts;
        updateReadyPromptPending = false;
        SetUpdateAutoStage("downloading", info.Version, "");
        if (background) updateProgressText = null; else ShowDownloadDialog(info);
        RunUpdateDownload(info, cts, background);
    }

    void ShowDownloadDialog(UpdateInfo info) {
        if (!RuntimeMode.IsUnpackaged) { ShowManagedUpdateNotice(); return; }
        DialogStart("正在下载更新", "更新包保存到临时目录；下载完成后立即进行大小、SHA-256、Windows 数字签名和证书指纹校验。");
        Add(Dialog, Copy("群星驿站 " + info.Version, 24, "#FFE1A4", true));
        TextLine(Dialog, "安装包大小：" + FormatUpdateBytes(info.Size) + "    来源：" + UpdateHost(info.Url), 13, "#C3D0E8", 8);
        updateProgressText = TextLine(Dialog, "已下载：准备连接…", 15, "#EAF1FF", 16, true);
        TextLine(Dialog, L("按 Esc 收起窗口。下载将继续，可在任务中取消。","Esc hides this window. Cancel the download under Tasks."), 13, "#9DB2D4", 10);
        modalBack=()=>{updateProgressText=null;Dismiss();};
        DialogActions(ActionButton("取消下载", CancelUpdateDownload),Act("update.hide",L("后台下载","Continue in background"),modalBack));
    }

    void ShowDownloadFailure(UpdateInfo info, Exception ex) {
        DialogStart("更新未完成", "下载或校验未完成；当前版本可继续使用。你可以重试下载，或稍后手动检查更新。");
        TextLine(Dialog, UpdateProblem(ex), 14, "#FFD696", 12, true);
        DialogActions(ActionButton("关闭", Dismiss), ActionButton("重试下载", delegate { StartUpdateDownload(info, false); }, true));
    }

    void CancelUpdateDownload() {
        CancellationTokenSource cts = updateDownload;
        if (cts == null) return;
        try { cts.Cancel(); } catch (ObjectDisposedException) { }
    }

    async void RunUpdateDownload(UpdateInfo info, CancellationTokenSource cts, bool background) {
        if (!RuntimeMode.IsUnpackaged) { if (updateDownload == cts) updateDownload = null; try { cts.Dispose(); } catch { } ShowManagedUpdateNotice(); return; }
        try {
            string path = await Task.Run(delegate {
                return AppUpdates.DownloadAndVerify(info, cts.Token, delegate(long done, long total) { ReportUpdateProgress(cts, done, total); });
            });
            if (updateDownload == cts) updateDownload = null;
            bool visible=updateProgressText!=null&&Dialog.Children.Contains(updateProgressText);
            updateProgressText = null;
            verifiedUpdate = info;
            verifiedInstallerPath = path;
            SetUpdateAutoStage("ready", info.Version, "");
            if (updateClosed) return;
            if ((OverlayVisible && !visible) || work!=null || portalOp!=null) { updateReadyPromptPending = true; return; }
            ShowVerifiedDialog(info, path);
        } catch (OperationCanceledException) {
            if (updateDownload == cts) updateDownload = null;
            bool visible=updateProgressText!=null&&Dialog.Children.Contains(updateProgressText);
            updateProgressText = null;
            SetUpdateAutoStage("cancelled", "", "");
            if (visible && !background && !updateClosed && OverlayVisible) Notice("下载已取消", "未保存未完成的安装包，也没有运行任何安装程序。");
        } catch (Exception ex) {
            if (updateDownload == cts) updateDownload = null;
            bool visible=updateProgressText!=null&&Dialog.Children.Contains(updateProgressText);
            updateProgressText = null;
            SetUpdateAutoStage("failed", "", UpdateProblem(ex));
            if (visible && !updateClosed && !background && OverlayVisible) ShowDownloadFailure(info, ex);
        } finally {
            if (updateDownload == cts) updateDownload = null;
            cts.Dispose();if(!updateClosed)RenderTaskPanel();
        }
    }

    void ReportUpdateProgress(CancellationTokenSource cts, long done, long total) {
        if (updateDownload != cts || updateClosed) return;
        try {
            Dispatcher.BeginInvoke(new Action(delegate {
                if (updateDownload != cts || updateProgressText == null) return;
                int percent = total <= 0 ? 0 : (int)Math.Min(100, (done * 100) / total);
                updateProgressText.Text = I18n.IsEnglish ? "Downloaded " + FormatUpdateBytes(done) + " / " + FormatUpdateBytes(total) + " (" + percent + "%)" : "已下载 " + FormatUpdateBytes(done) + " / " + FormatUpdateBytes(total) + "（" + percent + "%）";
            }));
        } catch (InvalidOperationException) { }
    }

    void ShowVerifiedDialog(UpdateInfo info, string path) {
        if (!RuntimeMode.IsUnpackaged) { updateReadyPromptPending = false; ShowManagedUpdateNotice(); return; }
        updateReadyPromptPending = false;
        DialogStart("更新已校验", "安装包已下载到临时目录并通过全部校验。群星驿站不会自动运行它，也不会改动或关闭正在运行的程序。");
        Add(Dialog, Copy("群星驿站 " + info.Version + "  ·  " + info.Channel, 24, "#FFE1A4", true));
        TextLine(Dialog, "文件大小：" + FormatUpdateBytes(info.Size), 13, "#C3D0E8", 8);
        TextLine(Dialog, "SHA-256 与签名清单一致。", 14, "#BDE8C8", 12, true);
        TextLine(Dialog, "Windows 数字签名有效，签名证书指纹与签名清单一致。", 14, "#BDE8C8", 6, true);
        TextLine(Dialog, "点击「打开安装向导」后由你操作安装向导；升级前请先退出正在进行的游戏，并保存工作。", 13, "#FFD696", 14);
        DialogActions(ActionButton("关闭", Dismiss), ActionButton("打开所在文件夹", delegate { RevealUpdateFile(path); }), ActionButton("打开安装向导", delegate { LaunchVerifiedInstaller(info, path); }, true));
    }

    void RevealUpdateFile(string path) {
        try { Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + path + "\"") { UseShellExecute = true }); }
        catch (Exception) { Notice("未能打开文件夹", "请在资源管理器中手动找到更新包。"); }
    }

    void LaunchVerifiedInstaller(UpdateInfo info, string path) {
        if (!RuntimeMode.IsUnpackaged) { ShowManagedUpdateNotice(); return; }
        try {
            AppUpdates.OpenInstaller(info, path);
            Notice("安装向导已打开", "请按安装向导提示完成升级。群星驿站不会自动退出或替换正在运行的程序。");
        } catch (Exception ex) {
            Notice("未能打开安装向导", UpdateProblem(ex));
        }
    }

    // 打包版的统一提示：不启动 stable.json 下载、不打开安装包，只说明由 Windows / App Installer 管理。
    void ShowManagedUpdateNotice() {
        Notice(L("更新由 Windows 管理", "Updates managed by Windows"), RuntimeMode.ManagedUpdatesNotice(I18n.IsEnglish));
    }

    static string UpdateProblem(Exception ex) {
        if (ex is UpdateException) {
            string message = ex.Message;
            if (!String.IsNullOrEmpty(message) && message.Length <= 300) return message;
        }
        return "更新过程未完成，请稍后重试。";
    }

    static string UpdateHost(string url) {
        try { return new Uri(url).Host; } catch { return ""; }
    }

    static string FormatUpdateBytes(long bytes) {
        if (bytes >= 1048576) return ((double)bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) + " MiB";
        if (bytes >= 1024) return ((double)bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KiB";
        return bytes.ToString(CultureInfo.InvariantCulture) + " B";
    }
}
}