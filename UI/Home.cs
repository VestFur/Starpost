using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Starpost {
sealed partial class MainWindow {
    static Border HomeCard(UIElement child, Thickness? padding = null) {
        return new Border { Background = Palette.Card(), BorderBrush = Palette.Border(), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), Padding = padding ?? new Thickness(18, 16, 18, 16), Margin = new Thickness(0, 0, 0, 14), Child = child };
    }
    static TextBlock HomeText(string text, double size, Brush fg, bool bold = false, bool wrap = true) {
        return new TextBlock { Text = text, FontSize = size, Foreground = fg, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap, LineHeight = size * 1.48, TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis };
    }
    Button HomeButton(string label, Action run, bool primary = false) {
        var b = ActionButton(label, run, primary);
        if (!primary) { b.Background = Palette.CardAlt(); b.Foreground = Palette.Text(); b.BorderBrush = Palette.Border(); b.BorderThickness = new Thickness(1); }
        b.Margin = new Thickness(0, 0, 8, 8); b.Padding = new Thickness(14, 8, 14, 8); b.FontSize = 14;
        return b;
    }
    string InstanceLoginOverride(GameProfile p) {
        if (p == null || prefs.loginModes == null) return "";
        string m; return prefs.loginModes.TryGetValue(p.id, out m) && (m == "microsoft" || m == "thirdparty" || m == "offline") ? m : "";
    }
    string HomeMode(GameProfile p) {
        string instance = InstanceLoginOverride(p);
        if (instance != "") return instance;
        if (prefs.authMode == "microsoft" || prefs.authMode == "thirdparty" || prefs.authMode == "offline") return prefs.authMode;
        if (!Configured) return "offline";
        return Engine.LocalVersion(p) ? "offline" : "microsoft";
    }
    void SaveHomeMode(string mode, GameProfile p = null) {
        string old = prefs.authMode; var oldMap = prefs.loginModes == null ? null : new Dictionary<string, string>(prefs.loginModes);
        if (prefs.loginModes == null) prefs.loginModes = new Dictionary<string, string>();
        prefs.authMode = mode; if (p != null) prefs.loginModes[p.id] = mode;
        try { SavePreferences(); } catch { prefs.authMode = old; prefs.loginModes = oldMap == null ? new Dictionary<string, string>() : oldMap; Notice("未保存身份选择", "请检查本机数据目录的写入权限。"); }
    }
    bool SaveInstanceLoginMode(GameProfile p, string mode) {
        var oldMap = prefs.loginModes == null ? null : new Dictionary<string, string>(prefs.loginModes);
        if (prefs.loginModes == null) prefs.loginModes = new Dictionary<string, string>();
        if (String.IsNullOrEmpty(mode)) prefs.loginModes.Remove(p.id); else prefs.loginModes[p.id] = mode;
        try { SavePreferences(); return true; } catch { prefs.loginModes = oldMap == null ? new Dictionary<string, string>() : oldMap; Notice("未保存身份选择", "请检查本机数据目录的写入权限。"); return false; }
    }
    Border AccountAvatar(string name, string mode, double size) {
        string text = String.IsNullOrWhiteSpace(name) ? (mode == "microsoft" ? "M" : mode == "thirdparty" ? "T" : "?") : name.Substring(0, 1).ToUpperInvariant();
        var inner = new TextBlock { Text = text, FontSize = size * 0.42, FontWeight = FontWeights.Bold, Foreground = Palette.AccentInk(),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = Palette.Accent(), Child = inner };
    }
    int ModeRank(string mode) { return mode == "microsoft" ? 0 : mode == "thirdparty" ? 1 : 2; }
    void HomeAccountPanel(Panel focus, GameProfile p) {
        string mode = HomeMode(p);
        var panel = new StackPanel();
        Add(focus, HomeCard(panel, new Thickness(18, 16, 18, 10)));
        var title = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 12) };
        var tag = HomeText("身份与启动", 13, Palette.AccentDeep(), true, false);
        tag.VerticalAlignment = VerticalAlignment.Center;
        var manage = HomeButton(mode == "offline" ? "管理离线角色" : "管理游戏账户", () => {
            if (mode == "offline") LocalPicker(null, false); else Navigate(6);
        }); manage.Margin = new Thickness(0); DockPanel.SetDock(manage, Dock.Right); Add(title, manage);
        Add(title, tag); Add(panel, title);
        string name, detail;
        if (mode == "microsoft") {
            name = Configured ? (String.IsNullOrEmpty(saved) ? I18n.T("尚未登录") : saved) : I18n.T("微软登录尚未启用");
            detail = Configured ? I18n.T("微软账户启动前在线核验；可在游戏账户页添加、重新授权或切换。") : I18n.T("当前发行包未启用微软登录，可使用离线角色、第三方账户或正版启动器接力。");
        } else if (mode == "thirdparty") {
            var tp = ThirdParty.List(Home); name = CurrentThirdPartyName(tp);
            if (name == "") name = I18n.T("尚未添加第三方账户");
            detail = I18n.T("使用第三方认证服务器；启动时准备经过摘要校验的注入组件。");
        } else {
            Engine.LocalRoster roster = null; try { roster = Engine.LocalRoster.Read(Home); } catch { }
            name = roster == null ? I18n.T("离线角色记录不可读") : roster.Choice(p.id);
            if (name == "") name = I18n.T("尚未选择离线角色");
            detail = Engine.LocalVersion(p) ? I18n.T("离线角色只在本机使用，不验证账号归属；各版本可分别选择。") : I18n.T("此版本不支持离线角色，可切换微软账户、第三方账户或使用正版启动器接力。");
        }
        var idRow = new DockPanel { LastChildFill = true };
        var avatar = AccountAvatar(name, mode, 46); avatar.Margin = new Thickness(0, 0, 13, 0); DockPanel.SetDock(avatar, Dock.Left); Add(idRow, avatar);
        var idText = new StackPanel(); Add(idText, I18n.Raw(HomeText(name, 19, Palette.Text(), true, false)));
        var sub = HomeText(detail, 13, Palette.Muted(), false, true); sub.Margin = new Thickness(0, 3, 0, 0); Add(idText, sub); Add(idRow, idText); Add(panel, idRow);
        var modes = new WrapPanel { Margin = new Thickness(0, 13, 0, 0) }; Add(panel, modes);
        foreach (var item in new[] { Tuple.Create("microsoft", "微软账户"), Tuple.Create("thirdparty", "第三方账户"), Tuple.Create("offline", "离线角色") }) {
            string value = item.Item1; var mb = HomeButton(I18n.T(item.Item2), () => { if (HomeMode(p) == value) return; SaveHomeMode(value, p); RefreshShelf(); });
            mb.FontSize = 13; mb.Padding = new Thickness(13, 6, 13, 6); mb.MinHeight = 0; mb.BorderThickness = new Thickness(0);
            mb.Background = mode == value ? Palette.Accent() : Palette.CardAlt(); mb.Foreground = mode == value ? Palette.AccentInk() : Palette.Muted();
            modes.Children.Add(mb);
        }
        var note = I18n.T(mode == "microsoft" && !Configured ? "微软登录尚未启用；请使用离线角色或第三方账户。" : detail);
        var state = HomeText(note, 13, mode == "microsoft" && !Configured ? Palette.Warn() : Palette.Muted()); state.Margin = new Thickness(0, 9, 0, 4); Add(panel, state);
        if (mode == "offline" && Engine.LocalVersion(p)) {
            Engine.LocalRoster roster = null; try { roster = Engine.LocalRoster.Read(Home); } catch { }
            if (roster != null) {
                var rosterBox = new ComboBox();
                var line = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 6, 0, 4) };
                var use = HomeButton(I18n.T("选用此角色"), () => ApplyHomeOffline(p, rosterBox)); use.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(use, Dock.Right); Add(line, use);
                rosterBox.ItemsSource = roster.Names; rosterBox.IsEditable = true; rosterBox.IsTextSearchEnabled = false; rosterBox.Text = roster.Choice(p.id); rosterBox.FontSize = 14; rosterBox.MinHeight = 34; rosterBox.MaxDropDownHeight = 190; rosterBox.Padding = new Thickness(8, 5, 8, 5); rosterBox.Background = Palette.Field(); rosterBox.Foreground = Palette.Text(); rosterBox.BorderBrush = Palette.Border();
                Add(line, rosterBox); Add(panel, line);
                var hint = HomeText(I18n.T("输入 1 至 16 位英文字母、数字或下划线；选择已有角色或保存新名称后生效。"), 12, Palette.Subtle()); hint.Margin = new Thickness(0, 0, 0, 4); Add(panel, hint);
                offlineBox = rosterBox;
            }
        }
        var savedPanel = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
        bool anySaved = false;
        if (mode == "microsoft" && Configured) {
            foreach (var a in gameAccounts) {
                var entry = a; anySaved = true;
                savedPanel.Children.Add(HomeButton(entry.Name + (entry.Current ? "  ·  " + I18n.T("当前") : ""), () => {
                    SaveHomeMode("microsoft", p); if (entry.Current) { RefreshShelf(); } else ManageGame(entry);
                }));
            }
        } else if (mode == "thirdparty") {
            foreach (var a in ThirdParty.List(Home)) {
                var entry = a; anySaved = true;
                savedPanel.Children.Add(HomeButton(entry.Name + (entry.Current ? "  ·  " + I18n.T("当前") : ""), () => {
                    if (entry.Current) { RefreshShelf(); return; }
                    RunTask("切换第三方账户", async ct => { await Task.Run(() => ThirdParty.Select(Home, entry.Key, ct), ct); }, true);
                }));
            }
        } else if (mode == "offline") {
            try { foreach (var n in Engine.LocalRoster.Read(Home).Names) { string value = n; anySaved = true; savedPanel.Children.Add(HomeButton(value, () => ApplyHomeOffline(p, value))); } } catch { }
        }
        if (anySaved) { Add(panel, HomeText(I18n.T("已保存的账户 / 角色"), 12, Palette.Subtle(), true)); Add(panel, savedPanel); }
        string actionLabel = mode == "microsoft" ? (Configured ? "添加微软账户" : "") : mode == "thirdparty" ? "添加第三方账户" : "";
        if (actionLabel != "") {
            var add = HomeButton(I18n.T(actionLabel), () => { if (mode == "microsoft") AuthorizeGame(null); else AddThirdPartyDialog(p, null); });
            add.HorizontalAlignment = HorizontalAlignment.Left; Add(panel, add);
        }
    }
    ComboBox offlineBox;
    void ApplyHomeOffline(GameProfile p, ComboBox box) { ApplyHomeOffline(p, box == null ? "" : (box.Text ?? "")); }
    void ApplyHomeOffline(GameProfile p, string raw) {
        string name = (raw ?? "").Trim();
        if (!Engine.LocalName(name)) { Notice("角色名称无效", "请使用 1 至 16 位英文字母、数字或下划线。"); return; }
        try { Engine.LocalRoster.Choose(Home, p.id, name); SaveHomeMode("offline", p); shelfReport = I18n.T("已为当前版本选择离线角色") + " · " + name; RefreshShelf(); }
        catch (Exception e) { Notice("角色未保存", e is InvalidDataException ? e.Message : "请检查本机数据目录的写入权限。"); }
    }
    void VersionPickerDialog() {
        var all = Library.List(GameRoot, out ignoredDummy).Where(x => !x.archived).ToList();
        DialogStart("选择版本", "选择后立即返回开始游戏并更新当前版本。搜索可按名称、版本、加载器或分类筛选。");
        var search = ProField("", 180);
        search.Width = 300; search.Height = 36; search.HorizontalAlignment = HorizontalAlignment.Left;
        Add(Dialog, search);
        var cat = new ComboBox { Width = 180, Height = 36, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 10) };
        foreach (var opt in new[] { "全部", "收藏", "原版", "Fabric", "Forge", "NeoForge", "Quilt", "其他" })
            cat.Items.Add(new ComboBoxItem { Content = I18n.T(opt), Tag = opt });
        cat.SelectedIndex = 0; ThemedCombo(cat); Add(Dialog, cat);
        var countLine = HomeText("", 12, Palette.Muted(), false, false); Add(Dialog, countLine);
        var wrap = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var scroll = new ScrollViewer { MaxHeight = 310, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = wrap };
        Add(Dialog, scroll);
        Action rebuild = null;
        rebuild = () => {
            wrap.Children.Clear();
            string query = (search.Text ?? "").Trim();
            string kind = cat.SelectedItem == null ? "全部" : (((ComboBoxItem)cat.SelectedItem).Tag as string ?? "全部");
            var shown = all.Where(g => {
                if (kind == "收藏" && !g.favorite) return false;
                if (kind == "原版" && g.Platform != "vanilla") return false;
                if (kind == "其他" && g.Platform != "other") return false;
                if (kind != "全部" && kind != "收藏" && kind != "原版" && kind != "其他" && g.Platform != kind.ToLowerInvariant()) return false;
                if (query.Length == 0) return true;
                string hay = (g.name + " " + g.Label + " " + g.mc + " " + (g.category ?? "") + " " + g.Platform).ToLowerInvariant();
                return hay.Contains(query.ToLowerInvariant());
            }).ToList();
            countLine.Text = I18n.T("找到版本") + " " + shown.Count + " / " + all.Count;
            if (shown.Count == 0) {
                Add(wrap, HomeText(all.Count == 0 ? I18n.T("还没有可用版本。") : I18n.T("没有符合条件的版本。"), 14, Palette.Muted()));
                var empty = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
                var make = HomeButton("新建版本", () => { Dismiss(); NewGame(false); }, true); make.Margin = new Thickness(0, 0, 8, 8); empty.Children.Add(make);
                var imp = HomeButton("导入整合包或版本", () => { Dismiss(); ImportGame(); }); imp.Margin = new Thickness(0, 0, 8, 8); empty.Children.Add(imp);
                Add(wrap, empty);
                return;
            }
            foreach (var entry in shown) {
                var g = entry; bool selected = prefs.libraryId == g.id;
                var row = HomeButton("", () => { Dismiss(); SetProfile(g.id, false); }, false);
                row.HorizontalAlignment = HorizontalAlignment.Stretch; row.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                row.Padding = new Thickness(12, 9, 12, 9); row.Margin = new Thickness(0, 0, 0, 7);
                if (selected) { row.Background = Palette.AccentSoft(); row.BorderBrush = Palette.Accent(); row.BorderThickness = new Thickness(2); }
                var inner = new DockPanel { LastChildFill = true };
                if (selected) { var cur = HomeText(I18n.T("当前"), 12, Palette.AccentDeep(), true, false); cur.VerticalAlignment = VerticalAlignment.Center; cur.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(cur, Dock.Right); Add(inner, cur); }
                var icon = ProfileTile(g, 38); icon.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(icon, Dock.Left); Add(inner, icon);
                var texts = new StackPanel();
                Add(texts, I18n.Raw(HomeText(g.name, 15, Palette.Text(), true, false)));
                string sub = "Minecraft " + g.Label + (String.IsNullOrWhiteSpace(g.category) ? "" : "  ·  " + g.category) + (g.favorite ? "  ·  ★" : "");
                Add(texts, HomeText(sub, 12, Palette.Muted(), false, false));
                Add(inner, texts);
                row.Content = inner; wrap.Children.Add(row);
            }
        };
        search.TextChanged += (s, e) => rebuild();
        cat.SelectionChanged += (s, e) => rebuild();
        rebuild();
        DialogActions(HomeButton("取消", Dismiss, true));
    }
    int ignoredDummy;
    void RenderHomeFocusLegacy(Panel focus, GameProfile p, bool running, bool prepared, bool incomplete, int audio) {
        focus.Children.Clear();
        HomeAccountPanel(focus, p);
        string mode = HomeMode(p);
        bool archived = p.archived, handoff = p.handoff;
        string top = archived ? "已归档" : running ? "正在运行" : handoff ? "仅管理文件" : prepared ? (audio > 0 ? "游戏已安装  ·  可选音频待补 " + audio + " 项" : "游戏已安装") : incomplete ? "游戏文件不完整" : "尚未安装";
        var topLine = new DockPanel { Margin = new Thickness(0, 2, 0, 9) };
        var badge = HomeText(I18n.T(top.Length > 0 ? top : ""), 13, archived ? Palette.Muted() : running ? Palette.Good() : incomplete ? Palette.Warn() : Palette.AccentDeep(), true, false);
        badge.VerticalAlignment = VerticalAlignment.Center; Add(topLine, badge);
        var launchTag = HomeText(I18n.T(mode == "microsoft" ? "微软账户" : mode == "thirdparty" ? "第三方账户" : "离线角色"), 12, Palette.Muted(), true, false);
        launchTag.Margin = new Thickness(12, 0, 0, 0); launchTag.VerticalAlignment = VerticalAlignment.Center; DockPanel.SetDock(launchTag, Dock.Right); Add(topLine, launchTag); Add(focus, topLine);
        var head = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 10) };
        var icon = ProfileTile(p, 60); icon.Margin = new Thickness(0, 0, 14, 0); DockPanel.SetDock(icon, Dock.Left); Add(head, icon);
        var title = new StackPanel(); Add(title, I18n.Raw(HomeText(p.name, 26, Palette.Text(), true)));
        var meta = HomeText("Minecraft " + p.Label, 14, Palette.Muted()); meta.Margin = new Thickness(0, 3, 0, 0); Add(title, meta); Add(head, title); Add(focus, head);
        if (!String.IsNullOrWhiteSpace(p.memo)) { var memo = I18n.Raw(HomeText(p.memo, 14, Palette.Muted())); memo.Margin = new Thickness(0, 0, 0, 11); Add(focus, memo); }
        var countLine = "Minecraft " + p.Label + "  ·  " + Library.Files(GameRoot, p, true).Count(f => f.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)) + " " + I18n.T("个模组") + "  ·  " + Library.Files(GameRoot, p, false).Count(f => f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)) + " " + I18n.T("个资源包");
        var stats = HomeText(countLine, 13, Palette.Subtle()); stats.Margin = new Thickness(0, 0, 0, 15); Add(focus, stats);
        var actions = new WrapPanel(); Add(focus, actions);
        Action manageAction = () => { manageId = p.id; RefreshShelf(); };
        if (archived) { actions.Children.Add(HomeButton("恢复版本", () => ChangeProfile(p, p.name, false), true)); actions.Children.Add(HomeButton("版本设置", manageAction)); }
        else if (running) { var busy = HomeButton("正在运行", () => { }); busy.IsEnabled = false; actions.Children.Add(busy); actions.Children.Add(HomeButton("打开游戏目录", () => OpenGame(p))); }
        else if (handoff) { actions.Children.Add(HomeButton("打开目录", () => OpenGame(p), true)); actions.Children.Add(HomeButton("版本设置", manageAction)); }
        else if (!prepared) { actions.Children.Add(HomeButton(incomplete ? "修复游戏文件" : "安装游戏", () => PrepareProfile(p, false), true)); actions.Children.Add(HomeButton("版本设置", manageAction)); actions.Children.Add(HomeButton("选择版本", VersionPickerDialog)); }
        else {
            Button launch = null;
            if (mode == "microsoft") {
                if (!Configured) { launch = HomeButton("微软登录尚未启用", () => { }, true); launch.IsEnabled = false; }
                else launch = HomeButton(String.IsNullOrEmpty(saved) ? "登录并启动" : "启动游戏", () => { if (!Configured) return; PrepareNow(p, true, GameRoot, null, false, "", "microsoft"); }, true);
            } else if (mode == "thirdparty") {
                var tp = ThirdParty.List(Home); string key = ""; for (int i = 0; i < tp.Length; i++) if (tp[i].Current) key = tp[i].Key;
                if (tp.Length == 0) launch = HomeButton("添加第三方账户", () => AddThirdPartyDialog(p, null), true);
                else launch = HomeButton("启动游戏", () => { if (key == "") { Notice("选择第三方账户", "请先选择或添加一个第三方认证账户。"); return; } PrepareNow(p, true, GameRoot, null, false, "", "thirdparty", key); }, true);
            } else {
                if (!Engine.LocalVersion(p)) { launch = HomeButton("此版本不支持离线角色", () => { }, true); launch.IsEnabled = false; }
                else {
                    string who = ""; try { who = Engine.LocalRoster.Read(Home).Choice(p.id); } catch { }
                    if (who == "") launch = HomeButton("选择离线角色", () => LocalPicker(p, true), true);
                    else launch = HomeButton("启动游戏", () => PrepareNow(p, true, GameRoot, null, false, "", "offline"), true);
                }
            }
            actions.Children.Add(launch); actions.Children.Add(HomeButton("选择版本", VersionPickerDialog)); actions.Children.Add(HomeButton("版本设置", manageAction));
        }
        string tipText = mode == "microsoft" && Configured ? (String.IsNullOrEmpty(saved) ? "尚未选择微软账户；点击登录会打开微软设备授权。" : "启动前在线核验微软权益。") : mode == "microsoft" ? "微软登录尚未启用；可切换离线角色或第三方账户，或使用正版启动器接力。" : mode == "thirdparty" ? "第三方令牌需要有效且未过期；当前账户不可用时请重新添加或认证。" : "离线角色仅用于允许离线进入的服务器，不验证账号归属。";
        var tip = HomeText(I18n.T(tipText), 13, mode == "microsoft" && !Configured ? Palette.Warn() : Palette.Subtle()); tip.Margin = new Thickness(0, 3, 0, 0); Add(focus, tip);
    }
}
}
