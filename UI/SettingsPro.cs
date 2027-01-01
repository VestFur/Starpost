using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Web.Script.Serialization;

namespace Starpost {
sealed partial class MainWindow {
    TextBlock settingsNoticeBlock;
    void SettingsNotice(string message, bool error = false) {
        if (settingsNoticeBlock == null) return;
        settingsNoticeBlock.Text = I18n.T(message); settingsNoticeBlock.Foreground = error ? Palette.Bad() : Palette.Good();
    }
    TextBox ProField(string text, int max = 2000, bool readOnly = false) {
        return new TextBox { Text = text ?? "", MaxLength = max, IsReadOnly = readOnly, FontSize = 14, Padding = new Thickness(9, 7, 9, 7),
            Background = Palette.Field(), Foreground = Palette.Text(), CaretBrush = Palette.Text(), BorderBrush = Palette.Border(), BorderThickness = new Thickness(1) };
    }
    ComboBox ProCombo(string[] labels, int selected, Action<int> changed) {
        var cb = new ComboBox { FontSize = 14, MinHeight = 34, Padding = new Thickness(8, 5, 8, 5), MaxWidth = 280, MinWidth = 160,
            Background = Palette.Field(), Foreground = Palette.Text(), BorderBrush = Palette.Border() };
        foreach (var s in labels) cb.Items.Add(I18n.T(s));
        cb.SelectedIndex = selected; bool init = true;
        cb.SelectionChanged += (s, e) => { if (init || cb.SelectedIndex < 0) return; changed(cb.SelectedIndex); }; init = false;
        return ThemedCombo(cb);
    }
    Border ProCard(string title, string note, params UIElement[] children) {
        var inner = new StackPanel();
        var titleRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 8) };
        var titleBlock = HomeText(I18n.T(title), 16, Palette.Text(), true); DockPanel.SetDock(titleBlock, Dock.Left); titleRow.Children.Add(titleBlock);
        if (!String.IsNullOrEmpty(note)) {
            var help = new Expander { Header = HomeText(I18n.T("说明"), 12, Palette.Muted(), false, false), IsExpanded = false, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Foreground = Palette.Muted(), BorderThickness = new Thickness(0), Padding = new Thickness(0) };
            var n = HomeText(I18n.T(note), 12, Palette.Muted(), false, true); n.Margin = new Thickness(0, 5, 0, 2); n.MaxWidth = 520; help.Content = n; titleRow.Children.Add(help);
        }
        inner.Children.Add(titleRow);
        foreach (var c in children) { if (c is FrameworkElement) ((FrameworkElement)c).Margin = new Thickness(0, 0, 0, 8); Add(inner, c); }
        return HomeCard(inner, new Thickness(18, 15, 18, 12));
    }
    Border ProLine(string label, UIElement control) {
        var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 9) };
        var l = HomeText(I18n.T(label), 12, Palette.Subtle(), true); l.Width = I18n.IsEnglish ? 220 : 160; l.VerticalAlignment = VerticalAlignment.Center; l.Margin = new Thickness(0, 0, 12, 0); l.TextWrapping = TextWrapping.Wrap; DockPanel.SetDock(l, Dock.Left); row.Children.Add(l); row.Children.Add(control);
        return new Border { Child = row };
    }
    string pendingSettingsNotice; bool pendingSettingsNoticeError;
    void ProSave(Action change, string message, bool rerender) {
        var serializer=new JavaScriptSerializer();string backup=serializer.Serialize(prefs);
        try { change(); ApplyPreferences(); pendingSettingsNotice = message; pendingSettingsNoticeError = false; if (rerender) RefreshUI(); SettingsNotice(message); }
        catch (Exception e) { try{prefs=serializer.Deserialize<Preferences>(backup);I18n.Configure(prefs.language);ApplyAppearance();}catch{} string error = e is InvalidDataException ? e.Message : "未保存，已保留原设置，请检查启动器数据目录的写入权限。"; pendingSettingsNotice = error; pendingSettingsNoticeError = true; if (rerender) RefreshUI(); SettingsNotice(error, true); }
    }
    void RenderSettingsProHost() {
        if (settingsHost == null) return; settingsHost.Children.Clear(); settingsNoticeBlock = null; updateStatusBlock = null;
        if (!String.IsNullOrEmpty(settingsQuery)) {
            int hits = 0;
            foreach (var pair in SettingsSections) {
                bool first = true;
                foreach (var item in SettingEntries(pair[0])) {
                    if ((item.Title + " " + item.Detail).IndexOf(settingsQuery, StringComparison.CurrentCultureIgnoreCase) < 0) continue;
                    if (first) { var h = HomeText(I18n.T(pair[1]), 13, Palette.AccentDeep(), true); h.Margin = new Thickness(0, hits == 0 ? 0 : 15, 0, 5); Add(settingsHost, h); first = false; }
                    SRow(settingsHost, item); hits++;
                }
            }
            if (hits == 0) Add(settingsHost, HomeText(I18n.T("没有找到相关设置。"), 14, Palette.Muted()));
            I18n.Apply(view); return;
        }
        var notice = HomeText("", 13, Palette.Good()); notice.Margin = new Thickness(2, 4, 0, 10); settingsNoticeBlock = notice; Add(settingsHost, notice);
        if (pendingSettingsNotice != null) { notice.Text = I18n.T(pendingSettingsNotice); notice.Foreground = pendingSettingsNoticeError ? Palette.Bad() : Palette.Good(); pendingSettingsNotice = null; pendingSettingsNoticeError = false; }
        string section = settingsSection;
        if (section == "download") RenderDownloadSettings();
        else if (section == "launch") RenderLaunchSettings();
        else if (section == "behavior") RenderBehaviorSettings();
        else if (section == "update") RenderUpdateSettings();
        else if (section == "data") RenderDataSettings();
        else RenderAboutSettings();
        I18n.Apply(view);
    }
    void RenderDownloadSettings() {
        string[] channelKeys = { "auto", "official", "bmclapi", "custom" };
        int ci = Math.Max(0, Array.IndexOf(channelKeys, String.IsNullOrEmpty(prefs.channel) ? "auto" : prefs.channel));
        var chan = ProCombo(new[] { "自动选择", "官方源", "国内镜像", "自定义镜像" }, ci, i => ProSave(() => { prefs.channel = channelKeys[i]; }, "已保存", true));
        var mirror = ProField(prefs.mirrorBase, 240);
        var mirrorStatus = HomeText(I18n.T("仅在选择自定义镜像时使用；地址须为 HTTPS。"), 12, Palette.Subtle());
        var mirrorWrap = new StackPanel(); Add(mirrorWrap, ProLine("自定义镜像地址", mirror)); Add(mirrorWrap, mirrorStatus);
        mirrorWrap.Visibility = ci == 3 ? Visibility.Visible : Visibility.Collapsed;
        var saveMirror = HomeButton("保存镜像", () => { try { string m = Engine.NormalizeMirror(mirror.Text.Trim()); ProSave(() => { prefs.mirrorBase = m; }, "镜像已保存", true); } catch (Exception e) { SettingsNotice(e is InvalidDataException ? e.Message : "镜像地址无效。", true); } });
        Add(mirrorWrap, saveMirror);
        Add(settingsHost, ProCard("来源与镜像", "显示当前下载渠道；自定义镜像与自定义代理仅在选中时展开。", ProLine("下载渠道", chan), mirrorWrap));
        int threads = prefs.downloadThreads == 0 ? 6 : prefs.downloadThreads;
        var threadValue = HomeText(threads + " " + I18n.T("个并发线程"), 13, Palette.Muted());
        var slider = new Slider { Minimum = 1, Maximum = 16, TickFrequency = 1, IsSnapToTickEnabled = true, Value = threads, Width = 320, Margin = new Thickness(0, 6, 0, 2) };
        slider.ValueChanged += (s, e) => { int v = (int)Math.Round(slider.Value); threadValue.Text = v + " " + I18n.T("个并发线程"); };
        var applyThreads = HomeButton("应用并发数", () => { int v=(int)Math.Round(slider.Value); ProSave(() => { prefs.downloadThreads = v; }, "已保存", true); });
        var retry = ProCombo(Enumerable.Range(0, 6).Select(n => n.ToString()).ToArray(), Math.Max(0, Math.Min(5, prefs.downloadRetries)), i => ProSave(() => { prefs.downloadRetries = i; }, "已保存", true));
        var timeout = ProField((prefs.downloadTimeoutSec == 0 ? 45 : prefs.downloadTimeoutSec).ToString(), 3);
        var timeoutLine = new StackPanel { Orientation = Orientation.Horizontal }; timeoutLine.Children.Add(timeout); var toSave = HomeButton("应用超时", () => { int n; if (!int.TryParse(timeout.Text.Trim(), out n) || n < 10 || n > 180) { SettingsNotice("连接超时需为 10 到 180 秒。", true); return; } ProSave(() => { prefs.downloadTimeoutSec = n; }, "已保存", true); }); toSave.Margin = new Thickness(8, 0, 0, 0); timeoutLine.Children.Add(toSave);
        Add(settingsHost, ProCard("性能", "并发、重试与超时只影响下载；连接超时以秒为单位，范围 10 至 180。拖动滑块不会写入设置，点击“应用并发数”后保存。", threadValue, slider, applyThreads, ProLine("失败重试次数", retry), ProLine("连接超时（秒）", timeoutLine)));
        string[] proxyKeys = { "system", "none", "custom" }; int pi = Math.Max(0, Array.IndexOf(proxyKeys, String.IsNullOrEmpty(prefs.proxyMode) ? "system" : prefs.proxyMode));
        var proxyMode = ProCombo(new[] { "跟随系统代理", "不使用代理", "自定义代理" }, pi, i => ProSave(() => { prefs.proxyMode = proxyKeys[i]; }, "已保存", true));
        var host = ProField(prefs.proxyHost, 200); var port = ProField(prefs.proxyPort.ToString(), 5); var user = ProField(prefs.proxyUser, 120); var pass = ProField("", 120); var clear = new CheckBox { Content = I18n.T("清除已保存的代理密码"), Foreground = Palette.Text(), Margin = new Thickness(0, 6, 0, 4) };
        var customBox = new StackPanel(); Add(customBox, ProLine("代理主机（不含协议与路径）", host)); Add(customBox, ProLine("端口（1 至 65535）", port)); Add(customBox, ProLine("代理账户（可选）", user)); Add(customBox, ProLine("代理密码（留空保留已保存的值）", pass)); Add(customBox, clear);
        customBox.Visibility = pi == 2 ? Visibility.Visible : Visibility.Collapsed;
        Add(customBox, HomeButton("保存代理", () => {
            string h = host.Text.Trim(); int pt; if (h.Length == 0 || Uri.CheckHostName(h) == UriHostNameType.Unknown || h.Contains("://") || h.Contains("/") || h.Contains(" ")) { SettingsNotice("代理主机填写域名或 IP，不带协议和路径。", true); return; }
            if (!int.TryParse(port.Text.Trim(), out pt) || pt < 1 || pt > 65535) { SettingsNotice("代理端口需为 1 到 65535。", true); return; }
            string secret = prefs.proxySecret ?? ""; if (clear.IsChecked == true) secret = ""; else if (pass.Text.Length > 0) secret = ProtectPreference(pass.Text);
            ProSave(() => { prefs.proxyHost = h; prefs.proxyPort = pt; prefs.proxyUser = user.Text.Trim(); prefs.proxySecret = secret; }, "代理设置已保存", true);
        }));
        Add(settingsHost, ProCard("代理", "跟随系统代理、不使用代理或自定义 HTTP 代理；自定义输入仅在需要时展开。", ProLine("代理模式", proxyMode), customBox));
        Add(settingsHost, ProCard("连通测试", "向当前下载来源请求一份官方元数据，不登录账户，也不下载游戏文件。", HomeButton("测试当前来源", ProbeDownloadSource)));
    }
    void RenderLaunchSettings() {
        RenderGlobalJavaCard();
        RenderGlobalMemoryCard();
        var jvm = ProField(prefs.defaultJvmArgs, 2000); jvm.AcceptsReturn = true; jvm.TextWrapping = TextWrapping.Wrap; jvm.Height = 64;
        var game = ProField(prefs.defaultGameArgs, 2000); game.AcceptsReturn = true; game.TextWrapping = TextWrapping.Wrap; game.Height = 64;
        var warning = HomeText(I18n.T("参数以空格分隔；JVM 内存、类路径与账户参数由启动器管理。"), 12, Palette.Subtle());
        var launchActions = new WrapPanel(); launchActions.Children.Add(HomeButton("保存参数", () => { try { Engine.ValidateLaunchOptions(jvm.Text, game.Text, 0, 0); ProSave(() => { prefs.defaultJvmArgs = jvm.Text.Trim(); prefs.defaultGameArgs = game.Text.Trim(); }, "默认参数已保存", true); } catch (Exception e) { SettingsNotice(e is InvalidDataException ? e.Message : "参数无效，请检查格式。", true); } }));
        launchActions.Children.Add(HomeButton("恢复默认 JVM 参数", () => ProSave(() => { prefs.defaultJvmArgs = ""; }, "已恢复默认", true)));
        launchActions.Children.Add(HomeButton("恢复默认游戏参数", () => ProSave(() => { prefs.defaultGameArgs = ""; }, "已恢复默认", true)));
        Add(settingsHost, ProCard("默认 JVM 与游戏参数", "作用于尚未单独覆盖的版本；每项以空格分隔。", ProLine("JVM 参数", jvm), ProLine("游戏参数", game), warning, launchActions));
        Add(settingsHost, ProCard("单版本覆盖", "Java、内存、JVM 参数、游戏参数与窗口选项可在单版本设置中覆盖；修改一个版本不影响其他版本。", HomeButton("前往开始游戏选择版本", () => Navigate(7), true)));
    }
    void RenderGlobalJavaCard() {
        string global = prefs.defaultJava ?? "";
        var rows = new StackPanel();
        if (global.Length == 0) {
            var head = HomeText(I18n.T("当前默认：自动选择（按版本所需的 Java 主版本，使用已准备或首次安装时准备的运行时）。"), 13, Palette.Text()); head.Margin = new Thickness(0, 0, 0, 4); Add(rows, head);
            var prepared = Engine.PreparedJavas(GameRoot);
            if (prepared.Count == 0) Add(rows, HomeText(I18n.T("尚未检测到已准备的 Java 运行时。"), 12, Palette.Subtle()));
            else {
                Add(rows, HomeText(I18n.T("本机已准备的 Java："), 12, Palette.Subtle()));
                foreach (var jp in prepared) Add(rows, HomeText("Java " + jp.Version + " · " + jp.Executable, 12, Palette.Muted()));
            }
        } else {
            var info = Engine.ProbeJava(global);
            string line; Brush color = Palette.Text();
            if (!File.Exists(global)) { line = I18n.T("当前默认：指定路径不存在") + " · " + global; color = Palette.Warn(); }
            else if (info == null) { line = I18n.T("当前默认：无法识别的 Java") + " · " + global; color = Palette.Warn(); }
            else if (!info.IsX64 || !info.IsWindows) { line = I18n.T("当前默认：Java") + " " + info.Version + "（" + info.Os + " " + info.Arch + "，不是 Windows x64）· " + global; color = Palette.Warn(); }
            else line = I18n.T("当前默认：Java") + " " + info.Version + " · " + global;
            var cur = HomeText(line, 13, color); cur.Margin = new Thickness(0, 0, 0, 4); Add(rows, cur);
            Add(rows, HomeText(I18n.T("跟随全局的版本使用此 Java；单版本仍可选择自动或单独指定。"), 12, Palette.Subtle()));
        }
        var actions = new WrapPanel();
        actions.Children.Add(HomeButton("自动选择（按版本）", () => ProSave(() => { prefs.defaultJava = ""; }, "全局默认 Java 已设为自动选择", true)));
        actions.Children.Add(HomeButton("选择本机 javaw.exe…", () => {
            using (var pick = new System.Windows.Forms.OpenFileDialog { Title = I18n.T("选择本机 Java 的 javaw.exe"), Filter = "javaw.exe|javaw.exe", CheckFileExists = true }) {
                if (pick.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                string full;
                try { full = Engine.ValidateJavaSelection(pick.FileName); }
                catch (Exception e) { SettingsNotice(e is InvalidDataException ? e.Message : "所选 Java 不可用。", true); return; }
                ProSave(() => { prefs.defaultJava = full; }, "全局默认 Java 已保存", true);
            }
        }));
        Add(rows, actions);
        Add(settingsHost, ProCard("默认 Java（全局）", "全局启动设置：自动选择按版本所需主版本准备 Java；也可指定本机 javaw.exe，供“跟随全局”的版本使用。单版本可分别覆盖。", rows));
    }
    static string MemGiB(int mb) { return (mb / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " GiB"; }
    void RenderGlobalMemoryCard() {
        int heap = prefs.defaultHeapMiB <= 0 ? 3072 : prefs.defaultHeapMiB;
        int totalMb = 0, availMb = 0; Engine.MemoryInfo(out totalMb, out availMb);
        var info = HomeText(I18n.T("系统物理内存") + "：" + MemGiB(totalMb) + I18n.T("，已用 ") + MemGiB(totalMb - availMb) + I18n.T("，可用 ") + MemGiB(availMb) + "。", 12, Palette.Subtle());
        var heapBox = ProField(heap.ToString(), 5);
        var heapRow = new StackPanel { Orientation = Orientation.Horizontal }; heapRow.Children.Add(heapBox);
        var heapSave = HomeButton("保存内存", () => { int n; if (!int.TryParse(heapBox.Text.Trim(), out n) || n < 1024 || n > 32768) { SettingsNotice("内存需为 1024 到 32768 MiB。", true); return; } ProSave(() => { prefs.defaultHeapMiB = n; }, totalMb > 0 && n > totalMb ? "默认内存已保存；该值超过系统物理内存总量，可能导致卡顿或启动失败。" : n < 2048 ? "默认内存已保存；低于 2048 MiB 时大型整合包可能内存不足。" : "默认内存已保存", true); }); heapSave.Margin = new Thickness(8, 0, 0, 0); heapRow.Children.Add(heapSave);
        var reset = HomeButton("恢复默认内存", () => ProSave(() => { prefs.defaultHeapMiB = 3072; }, "默认内存已恢复为 3072 MiB", true));
        Add(settingsHost, ProCard("默认内存", "单位 MiB，范围 1024 至 32768；仅用于未单独设置内存的版本，单版本设置优先。数值过高可能拖慢系统，过低可能导致大型整合包内存不足。", info, ProLine("默认最大内存（MiB）", heapRow), reset));
    }
    void RenderBehaviorSettings() {
        var lang = ProCombo(new[] { "简体中文", "English" }, prefs.language == "en" ? 1 : 0, i => { prefs.language = i == 0 ? "zh" : "en"; ApplyPreferences(); RefreshUI(); });
        var theme = ProCombo(new[] { "深色", "浅色" }, prefs.theme == "light" ? 1 : 0, i => ProSave(() => { prefs.theme = i == 1 ? "light" : "dark"; }, "外观已应用", true));
        var accents = new WrapPanel { Margin = new Thickness(0, 4, 0, 2) };
        foreach (var a in new[] { Tuple.Create("gold", "琥珀"), Tuple.Create("sky", "天空"), Tuple.Create("mint", "薄荷"), Tuple.Create("rose", "玫瑰") }) {
            string key = a.Item1; bool current = Appearance.Accent == Appearance.NormalizeAccent(key);
            var sw = new Button { Content = I18n.T(a.Item2), Height = 32, MinWidth = 76, Padding = new Thickness(11, 5, 11, 5), FontSize = 13, Margin = new Thickness(0, 0, 8, 0),
                Background = Palette.B(Appearance.NormalizeAccent(key)), Foreground = Palette.B("#142033"), BorderBrush = current ? Palette.Text() : Palette.Border(), BorderThickness = new Thickness(current ? 2 : 1), FontWeight = current ? FontWeights.Bold : FontWeights.Normal };
            sw.Click += (s, e) => { Appearance.Accent = Appearance.NormalizeAccent(key); ProSave(() => { prefs.accent = key; }, "强调色已应用", true); };
            accents.Children.Add(sw);
        }
        var scales = new[] { 80, 90, 100, 110, 120, 130, 140 }; string[] scaleLabels = scales.Select(n => n + "%").ToArray(); int si = Math.Max(0, Array.IndexOf(scales, prefs.uiScale < 80 || prefs.uiScale > 140 ? 100 : prefs.uiScale));
        var scale = ProCombo(scaleLabels, si, i => ProSave(() => { prefs.uiScale = scales[i]; }, "界面缩放已应用", true));
        var tray = new CheckBox { Content = I18n.T("最小化到托盘"), IsChecked = prefs.trayOnMinimize, Foreground = Palette.Text(), FontSize = 14 }; bool trayInit = true; tray.Checked += (s, e) => { if (!trayInit) ToggleTray(); }; tray.Unchecked += (s, e) => { if (!trayInit) ToggleTray(); }; trayInit = false;
        var upd = new CheckBox { Content = I18n.T("启动时自动检查并下载更新"), IsChecked = prefs.checkUpdates, Foreground = Palette.Text(), FontSize = 14 }; bool updInit = true; upd.Checked += (s, e) => { if (!updInit) ToggleCheckUpdates(); }; upd.Unchecked += (s, e) => { if (!updInit) ToggleCheckUpdates(); }; updInit = false;
        var startup = new CheckBox { Content = I18n.T("登录 Windows 后打开主窗口"), IsChecked = StartupManager.IsEnabled(), Foreground = Palette.Text(), FontSize = 14 }; bool startInit = true; startup.Checked += (s, e) => { if (!startInit) ToggleStartup(); }; startup.Unchecked += (s, e) => { if (!startInit) ToggleStartup(); }; startInit = false;
        Add(settingsHost, ProCard("语言与外观", "切换后立即应用并保存；默认语言为简体中文，默认主题为深色，默认强调色为琥珀。", ProLine("界面语言", lang), ProLine("主题", theme), ProLine("强调色", accents), ProLine("界面缩放（80% 至 140%）", scale)));
        Add(settingsHost, ProCard("启动与行为", "以下开关独立保存，不改变其他设置。自动更新会在后台下载并校验，安装前由你确认。", tray, upd, startup));
    }
    void RenderUpdateSettings() {
        updateStatusBlock = HomeText(UpdateAutoStatusText(), 13, Palette.Muted());
        updateStatusBlock.Margin = new Thickness(0, 0, 0, 10);
        Add(settingsHost, ProCard("版本与更新", "当前启动器 3.5.1；安装程序 3.5.1。安装更新不会代替开始游戏或修改版本。", updateStatusBlock, HomeButton("查看关于与版本信息", () => Navigate(9)), HomeButton("手动检查更新", CheckForUpdates, true)));
    }
    void RenderAccountSettings() {
        Add(settingsHost, ProCard("游戏账户", (Configured ? I18n.T("微软登录已配置。") : I18n.T("微软登录尚未启用。")) + I18n.T("可管理微软账号、第三方认证账户、离线角色与正版启动器接力。"), HomeButton("前往游戏账户", () => Navigate(6), true)));
    }
    void RenderDataSettings() {
        var gamePath = ProField(GameRoot, 240, true);
        var browseGame = HomeButton("浏览", () => { using (var box = new System.Windows.Forms.FolderBrowserDialog()) { box.Description = I18n.T("选择游戏数据所在文件夹，新位置会自动追加 Starpost 文件夹。"); if (box.ShowDialog() != System.Windows.Forms.DialogResult.OK) return; string folder = Path.Combine(box.SelectedPath, "StarpostLocalFiles330"); if (!FolderOk(folder)) { SettingsNotice("请选择本机固定磁盘上的可写文件夹。", true); return; } ProSave(() => { prefs.folder = folder; ready = false; report = ""; }, "游戏数据路径已保存", true); ReadStateLater(); } });
        var gameRow = new DockPanel { LastChildFill = true }; DockPanel.SetDock(browseGame, Dock.Right); gameRow.Children.Add(browseGame); gamePath.Margin = new Thickness(0, 0, 8, 0); gameRow.Children.Add(gamePath);
        var dataActions = new WrapPanel(); dataActions.Children.Add(HomeButton("打开游戏数据目录", () => OpenFolder(GameRoot))); dataActions.Children.Add(HomeButton("恢复默认路径", () => { ProSave(() => { prefs.folder = null; ready = false; report = ""; }, "已恢复默认路径", true); ReadStateLater(); })); dataActions.Children.Add(HomeButton("迁移游戏数据", MigrateDataDialog));
        Add(settingsHost, ProCard("游戏数据目录", "保存版本、存档、模组与资源包。修改路径不会移动或删除旧数据；可用「迁移游戏数据」逐文件校验后再切换。", ProLine("游戏数据路径", gameRow), dataActions));
        var homePath = ProField(Home, 240, true);
        Add(settingsHost, ProCard("启动器数据目录", "保存启动器设置、缓存与当前 Windows 账户加密的登录信息；与游戏数据分离，固定于本地应用数据目录。", ProLine("启动器数据路径（只读）", homePath), HomeButton("打开启动器数据目录", () => OpenFolder(Home))));
        Add(settingsHost, ProCard("维护", "清理操作只处理启动器管理目录中的临时片段与过期更新缓存，不删除存档、模组、资源包或配置。", HomeButton("清理临时文件与更新缓存", CacheCleanupDialog), HomeButton("查看日志与诊断", () => { int skipped; var list = Library.List(GameRoot, out skipped); var prof = list.FirstOrDefault(g => g.id == prefs.libraryId) ?? list.FirstOrDefault(); if (prof != null) DiagnosticsDialog(prof); else Notice("日志与诊断", "暂无版本；请先新建或导入版本，再查看对应日志与诊断。"); })));
    }
    void RenderAboutSettings() {
        Add(settingsHost, ProCard("关于群星驿站", "查看版本信息、使用说明与群星社区入口。", HomeButton("打开关于", () => Navigate(9), true), HomeButton("查看使用说明", () => { guideFromAbout = true; showGuide = true; Navigate(1); })));
    }
    void SettingsCenterProLegacy() {
        Body.Children.Clear();
        var titleRow = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 5) };
        var title = HomeText(I18n.T("设置"), 30, Palette.Text(), true); Add(titleRow, title); Add(Body, titleRow);
        var cap = HomeText(I18n.T("按类别调整语言、外观、下载启动与数据。当前值直接显示；修改立即保存。"), 14, Palette.Muted()); cap.Margin = new Thickness(0, 0, 0, 15); Add(Body, cap);
        var search = ProField(settingsQuery, 80); search.Margin = new Thickness(0, 0, 0, 14); search.Tag = "settings-search"; Add(Body, ProLine("搜索设置", search));
        var grid = new Grid(); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(I18n.IsEnglish ? 205 : 164) }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var nav = new StackPanel { Margin = new Thickness(0, 0, 14, 0) }; Grid.SetColumn(nav, 0); Add(grid, nav);
        settingsHost = new StackPanel(); Grid.SetColumn(settingsHost, 1); Add(grid, settingsHost);
        foreach (var pair in SettingsSections) {
            string key = pair[0]; bool active = key == settingsSection && String.IsNullOrEmpty(settingsQuery);
            var b = new Button { Content = I18n.T(pair[1]), HorizontalContentAlignment = HorizontalAlignment.Left, Padding = new Thickness(13, 10, 10, 10), Margin = new Thickness(0, 0, 0, 6), FontSize = 14, BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = active ? Palette.Accent() : Brushes.Transparent, Background = active ? Palette.AccentSoft() : Palette.Card(), Foreground = active ? Palette.Text() : Palette.Muted(), FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal };
            b.Click += (s, e) => { settingsSection = key; settingsQuery = ""; SettingsCenterPro(); }; nav.Children.Add(b);
        }
        Add(Body, grid);
        bool init = true; search.TextChanged += (s, e) => { if (init) return; settingsQuery = search.Text.Trim(); RenderSettingsProHost(); }; init = false;
        RenderSettingsProHost(); I18n.Apply(view);
    }
}
}
