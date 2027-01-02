using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Starpost {
sealed partial class MainWindow {
    string downloadSection = "game";
    void DownloadPageProLegacy() {
        Body.Children.Clear();
        var root = new Grid(); root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(188) }); root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var side = new StackPanel { Margin = new Thickness(0, 0, 20, 0) }; Grid.SetColumn(side, 0); root.Children.Add(side);
        var host = new StackPanel(); Grid.SetColumn(host, 1); root.Children.Add(host);
        Add(Body, root);
        var sections = new[] { Tuple.Create("game", "原版游戏"), Tuple.Create("pack", "整合包"), Tuple.Create("mod", "模组"), Tuple.Create("manifest", "服务器清单") };
        Action render = null;
        render = () => {
            side.Children.Clear(); host.Children.Clear();
            var title = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
            Add(title, HomeText(I18n.T("下载"), 28, Palette.Text(), true));
            Add(title, HomeText(I18n.T("按内容来源浏览，只显示当前分类中的可用入口。"), 13, Palette.Muted()));
            Add(side, HomeText(I18n.T("分类"), 12, Palette.Subtle(), true));
            Add(host, title);
            foreach (var sec in sections) {
                bool active = downloadSection == sec.Item1;
                var b = new Button { Content = I18n.T(sec.Item2), HorizontalContentAlignment = HorizontalAlignment.Left, FontSize = 15, Padding = new Thickness(14, 11, 14, 11), Margin = new Thickness(0, 7, 0, 0), Background = active ? Palette.AccentSoft() : Brushes.Transparent, Foreground = active ? Palette.AccentDeep() : Palette.Text(), BorderBrush = active ? Palette.B(Palette.AccentBorderHex) : Brushes.Transparent, BorderThickness = new Thickness(1), FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal };
                string key = sec.Item1; b.Click += (s, e) => { downloadSection = key; render(); }; side.Children.Add(b);
            }
            if (downloadSection == "game") {
                var actions = new WrapPanel(); actions.Children.Add(HomeButton("新建游戏版本", () => NewGame(false), true));
                Add(host, ProCard("Minecraft Java 版", "安装原版游戏，或选择 Fabric、Forge、NeoForge、Quilt 加载器创建版本。版本以官方列表为准，创建前不自动下载文件。", actions, HomeText(I18n.T("支持 1.19 至 1.20.6、1.21 系列与 26 系列；26 快照仅支持原版启动。"), 12, Palette.Subtle())));
            } else if (downloadSection == "pack") {
                RenderPackBrowser(host);
            } else if (downloadSection == "mod") {
                var actions = new WrapPanel(); actions.Children.Add(HomeButton("为版本添加模组", ChooseModTarget, true));
                Add(host, ProCard("模组", "只向已选版本添加；下载前核对加载器、游戏版本、前置与摘要，不覆盖手动文件。", actions));
            } else {
                var actions = new WrapPanel(); actions.Children.Add(HomeButton("选择服务器清单 JSON", () => { var pick = new Microsoft.Win32.OpenFileDialog { Filter = "服务器清单 JSON|*.json", CheckFileExists = true }; if (pick.ShowDialog(this) == true) ImportStation(pick.FileName); }, true));
                Add(host, ProCard("服务器清单", "导入经核对的清单文件，预览内容、来源和变更后，再同步到独立版本。", actions));
            }
            var footnote = HomeText(I18n.T("模组与整合包可能包含可执行代码，请确认来源可信。"), 12, Palette.Subtle()); footnote.Margin = new Thickness(0, 5, 0, 0); Add(host, footnote);
        };
        render();
    }
    void NewInstanceWizard(bool requireLoader) {StartWizard(requireLoader,null);}
    void StartWizard(bool requireLoader,string initial) {
        int stage = 0, loadGen = 0, optionGen = 0; bool closed = false;
        string selectedMc = "", platform = "", loaderVersion = "", query = "", loaderError = "", catalogError = "";
        Engine.LibraryVersionInfo[] versions = null; string[] loaderOptions = null; bool loadingLoaders = false;
        Action render = null; Action loadVersions = null; Action paint = null;
        ControlTemplate rowTemplate = (ControlTemplate)System.Windows.Markup.XamlReader.Parse("<ControlTemplate xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\" TargetType=\"Button\"><Border x:Name=\"Face\" BorderBrush=\"{TemplateBinding BorderBrush}\" BorderThickness=\"{TemplateBinding BorderThickness}\" Padding=\"{TemplateBinding Padding}\" CornerRadius=\"10\" Background=\"{TemplateBinding Background}\"><ContentPresenter RecognizesAccessKey=\"False\" HorizontalAlignment=\"{TemplateBinding HorizontalContentAlignment}\" VerticalAlignment=\"Center\"/></Border><ControlTemplate.Triggers><Trigger Property=\"IsMouseOver\" Value=\"True\"><Setter TargetName=\"Face\" Property=\"Opacity\" Value=\".86\"/></Trigger><Trigger Property=\"IsPressed\" Value=\"True\"><Setter TargetName=\"Face\" Property=\"Opacity\" Value=\".70\"/></Trigger></ControlTemplate.Triggers></ControlTemplate>");
        TextBox nameBox = new TextBox { Name = "WizardNameBox", MaxLength = 48, FontSize = 15, Padding = new Thickness(9, 7, 9, 7), Background = Palette.Field(), Foreground = Palette.Text(), CaretBrush = Palette.Text(), BorderBrush = Palette.Border(), BorderThickness = new Thickness(1) };
        TitleDraft draft = new TitleDraft(nameBox, Library.Titles(GameRoot, null));
        var handoff = new CheckBox { Content = I18n.T("只管理本地文件，使用其他正版启动器接力"), Foreground = Palette.Text(), FontSize = 14, Margin = new Thickness(0, 6, 0, 4) };
        var feedback = HomeText("", 13, Palette.Bad());
        ShowUI("PlanOverlay", true);
        UI<Grid>("Header").IsEnabled = false; UI<Grid>("PlayView").IsEnabled = false; UI<Border>("ContentView").IsEnabled = false; UI<Grid>("LibraryView").IsEnabled = false;
        var head = UI<StackPanel>("PlanHeader"); var body = UI<StackPanel>("PlanBody"); var foot = UI<StackPanel>("PlanFooter"); var scroll = UI<ScrollViewer>("PlanScroll");
        Action cancel = () => { if (closed) return; closed = true; loadGen++; optionGen++; Dismiss(); };
        Action<UIElement[]> footerButtons = buttons => { foot.Children.Clear(); var row = new DockPanel(); var right = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(right, Dock.Right); foreach (var b in buttons) { if (b is FrameworkElement) ((FrameworkElement)b).Margin = new Thickness(8, 0, 0, 0); right.Children.Add(b); } row.Children.Add(new TextBlock { Text = I18n.T("第 " + (stage + 1) + " / 3 步"), Foreground = Palette.Muted(), VerticalAlignment = VerticalAlignment.Center }); row.Children.Add(right); Add(foot, row); };
        Func<string, Action, bool, Button> stepButton = (label, click, primary) => ActionButton(label, click, primary);
        Func<bool> fullAccess = () => !closed && UI<ScrollViewer>("PlanScroll").Visibility == Visibility.Visible;
        Action resetLoaderVersion = () => { loaderVersion = ""; loaderOptions = null; loaderError = ""; optionGen++; };
        Func<Engine.LibraryVersionInfo, string> versionKeywords = v => {
            string k = (v.Type ?? "") + " " + (v.Category ?? "");
            if (v.Category == "latest") k += " 最新正式 latest release stable";
            else if (v.Category == "release") k += " 正式 release stable";
            else if (v.Category == "preview") k += " 预览 快照 preview snapshot snapshot preview";
            else if (v.Category == "legacy") k += " 远古 经典 old_alpha old_beta alpha beta";
            else if (v.Category == "aprilfools") k += " 愚人节 april fools aprilfools 快照 preview snapshot";
            return k;
        };
        Func<Engine.LibraryVersionInfo, string> versionTypeText = v => {
            if (v.Category == "aprilfools") return "愚人节版本";
            if (v.Category == "preview") return v.Type == "snapshot" ? "预览快照" : "预览版本";
            if (v.Type == "old_alpha") return "Alpha 旧版";
            if (v.Type == "old_beta") return "Beta 旧版";
            return "正式发行";
        };
        Func<Engine.LibraryVersionInfo, string> versionBadge = v => {
            if (v.Category == "latest") return "最新";
            if (v.Category == "preview") return "预览";
            if (v.Category == "legacy") return v.Type == "old_beta" ? "Beta" : "Alpha";
            if (v.Category == "aprilfools") return "愚人节";
            return "正式";
        };
        Action<string> chooseLoader = null;
        Action<Panel, string> renderVersionRows = (list, search) => {
            list.Children.Clear(); if (versions == null) return;
            string q = (search ?? "").Trim();
            var matched = versions.Where(v => q.Length == 0 || v.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || versionKeywords(v).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            if (matched.Length == 0) { Add(list, HomeText(I18n.T("没有匹配的版本。可调整关键词，或在版本号完整匹配时继续。"), 13, Palette.Muted())); return; }
            var groups = new List<Tuple<string, string, string, Engine.LibraryVersionInfo[]>> {
                Tuple.Create("latest", "最新正式版", "当前默认稳定版本", matched.Where(v => v.Category == "latest").ToArray()),
                Tuple.Create("release", "正式版", "按发布时间由新到旧排列", matched.Where(v => v.Category == "release").ToArray()),
                Tuple.Create("preview", "预览版", "Mojang 快照与预发布版本；仅支持 26 系列，超出范围的项目不可创建", matched.Where(v => v.Category == "preview").ToArray()),
                Tuple.Create("legacy", "远古版本", "Mojang 记录的经典旧版（Alpha / Beta），仅作目录展示", matched.Where(v => v.Category == "legacy").ToArray()),
                Tuple.Create("aprilfools", "愚人节版本", "Mojang 记录的愚人节彩蛋版本，仅作目录展示", matched.Where(v => v.Category == "aprilfools").ToArray()) };
            foreach (var group in groups) {
                string key = group.Item1; string title = group.Item2; string note = group.Item3; var items = group.Item4;
                if (items.Length == 0 && q.Length > 0) continue;
                var inner = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch };
                foreach (var v in items) {
                    var item = v; bool active = v.Id == selectedMc;
                    var row = new Button { Tag = v.Id, Template = rowTemplate, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(0), Margin = new Thickness(0, 0, 0, 7), Background = Brushes.Transparent, BorderThickness = new Thickness(0), IsEnabled = v.Supported, ToolTip = v.Supported ? null : I18n.T(v.Reason) };
                    var card = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), BorderBrush = active ? Palette.B(Palette.AccentHex) : Palette.Border(), Background = active ? Palette.AccentSoft() : (v.Supported ? Palette.Card() : Palette.CardAlt()), Padding = new Thickness(14, 11, 14, 11), Opacity = v.Supported ? 1 : 0.72 };
                    var line = new DockPanel();
                    var badge = HomeText(I18n.T(versionBadge(v)), 12, v.Supported ? (active ? Palette.AccentDeep() : Palette.Muted()) : Palette.Bad(), true); DockPanel.SetDock(badge, Dock.Right); line.Children.Add(badge);
                    line.Children.Add(HomeText(v.Id, 16, Palette.Text(), true));
                    string date = v.ReleaseTime ?? ""; DateTimeOffset when; if (DateTimeOffset.TryParse(date, out when)) date = when.LocalDateTime.ToString("yyyy-MM-dd");
                    var cardText = new StackPanel(); cardText.Children.Add(line);
                    cardText.Children.Add(HomeText(date + "   ·   " + I18n.T(versionTypeText(v)), 12, Palette.Muted()));
                    if (!v.Supported) cardText.Children.Add(HomeText(I18n.T("不可用") + "：" + I18n.T(v.Reason), 12, Palette.Bad()));
                    card.Child = cardText; row.Content = card;
                    row.Click += (s, e) => { if (closed || !item.Supported) return; selectedMc = item.Id; resetLoaderVersion(); platform = ""; render(); };
                    inner.Children.Add(row);
                }
                if (items.Length == 0) Add(inner, HomeText(I18n.T(note), 12, Palette.Subtle()));
                var expander = new Expander { Tag = "group:" + key, Header = HomeText(I18n.T(title) + "   ·   " + items.Length + " " + I18n.T("项"), 14, Palette.Text(), true), IsExpanded = items.Length > 0 && (key == "latest" || key == "release" || q.Length > 0), Content = inner, Foreground = Palette.Text(), HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 0, 0, 10) };
                list.Children.Add(expander);
            }
        };
        chooseLoader = plat => {
            if (closed) return;
            string why = "";
            if (!Engine.LibraryLoaderCompatible(selectedMc, plat, out why)) return;
            if (requireLoader && plat == "Vanilla") return;
            platform = plat; resetLoaderVersion(); loadingLoaders = false;
            if (plat == "Vanilla") { draft.Update(selectedMc, "", ""); render(); return; }
            int gen = ++optionGen; loadingLoaders = true; render();
            Task.Run(() => { try { var all = Engine.Available(selectedMc, plat, CancellationToken.None); if (gen == optionGen) Dispatcher.BeginInvoke(new Action(() => { if (fullAccess() && gen == optionGen) { loaderOptions = all; loadingLoaders = false; render(); } })); } catch (Exception e) { Dispatcher.BeginInvoke(new Action(() => { if (fullAccess() && gen == optionGen) { loadingLoaders = false; loaderError = e is System.IO.InvalidDataException ? e.Message : "无法读取加载器版本，请检查网络后重试。"; render(); } })); } });
            draft.Update(selectedMc, plat, "");
        };
        loadVersions = () => {
            versions = null; catalogError = ""; int gen = ++loadGen; render();
            Task.Run(() => { try { var all = Engine.LibraryCatalog(CancellationToken.None); Dispatcher.BeginInvoke(new Action(() => { if (fullAccess() && gen == loadGen) { versions = all; render(); } })); } catch (Exception e) { Dispatcher.BeginInvoke(new Action(() => { if (fullAccess() && gen == loadGen) { catalogError = e is System.IO.InvalidDataException ? e.Message : "无法读取官方版本列表，请检查网络后重试。"; render(); } })); } });
        };
        paint = () => {
            if (closed) return; var np = nameBox.Parent as Panel; if (np != null) np.Children.Remove(nameBox); var hp = handoff.Parent as Panel; if (hp != null) hp.Children.Remove(handoff); var fp = feedback.Parent as Panel; if (fp != null) fp.Children.Remove(feedback); head.Children.Clear(); body.Children.Clear(); foot.Children.Clear();
            Add(head, HomeText(stage == 0 ? "新建游戏版本" : stage == 1 ? "选择加载器" : "确认并创建", 25, Palette.Text(), true));
            var steps = HomeText(I18n.T("选择版本   ·   加载器与名称   ·   确认创建"), 12, Palette.Muted()); steps.Margin = new Thickness(0, 3, 0, 10); Add(head, steps);
            if (stage == 0) {
                if (versions == null) {
                    if (catalogError.Length > 0) { Add(body, ProCard("无法读取版本", catalogError, HomeButton("重试", () => loadVersions()))); footerButtons(new UIElement[] { stepButton("取消", cancel, false) }); }
                    else { Add(body, ProCard("正在读取版本", "正在核对 Mojang 官方版本清单，请稍候。", HomeText(I18n.T("加载中…"), 13, Palette.Muted()))); footerButtons(new UIElement[] { stepButton("取消", cancel, false) }); }
                    return;
                }
                if (versions.Length == 0) {
                    Add(body, ProCard("版本列表为空", "官方清单没有返回任何版本，请稍后重试。", HomeButton("重试", () => loadVersions())));
                    footerButtons(new UIElement[] { stepButton("取消", cancel, false) });
                    return;
                }
                Add(body, HomeText(I18n.T("搜索版本"), 12, Palette.Subtle(), true));
                var search = new TextBox { Name = "WizardVersionSearch", Text = query, FontSize = 14, Padding = new Thickness(11, 7, 11, 7), Background = Palette.Field(), Foreground = Palette.Text(), CaretBrush = Palette.Text(), BorderBrush = Palette.Border(), ToolTip = I18n.T("输入完整版本号或关键词，例如 1.21.1、26.4-snapshot-1、24w14potato。") }; search.Margin = new Thickness(0, 4, 0, 6); Add(body, search);
                var summary = HomeText(I18n.T("版本目录") + "：" + versions.Length + " " + I18n.T("项") + "   ·   " + I18n.T("可创建") + " " + versions.Count(x => x.Supported) + " " + I18n.T("项"), 12, Palette.Muted()); summary.Margin = new Thickness(0, 0, 0, 10); Add(body, summary);
                var list = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch }; Add(body, list); renderVersionRows(list, query);
                search.TextChanged += (s, e) => { query = search.Text; renderVersionRows(list, query); };
                if (String.IsNullOrEmpty(selectedMc)) { var hint = HomeText(I18n.T("请选择一个版本，或输入关键词筛选完整列表。"), 13, Palette.Muted()); hint.Margin = new Thickness(0, 2, 0, 0); Add(body, hint); }
                var next = stepButton("下一步", () => { if (selectedMc == "") return; stage = 1; draft.Update(selectedMc, "", ""); resetLoaderVersion(); platform = ""; render(); }, true); next.IsEnabled = selectedMc != ""; footerButtons(new UIElement[] { stepButton("取消", cancel, false), next });
                return;
            }
            if (stage == 1) {
                Add(body, ProCard("已选游戏版本", "更改版本会清除当前加载器选择。", HomeText(selectedMc + "   ·   " + I18n.T("Minecraft Java 版"), 17, Palette.Text(), true)));
                Add(body, ProLine("版本名称", nameBox));
                if (platform != "" && platform != "Vanilla") {
                    var opts = new StackPanel(); Add(opts, HomeText(platform + " " + I18n.T("版本"), 16, Palette.Text(), true));
                    if (platform == "Forge" || platform == "NeoForge") Add(opts, HomeText(I18n.T("当前版本仅在下列核准组合中提供安装器；其他组合可只管理本地文件。"), 12, Palette.Muted()));
                    if (loadingLoaders) Add(opts, HomeText(I18n.T("正在读取加载器版本…"), 13, Palette.Muted()));
                    else if (loaderError.Length > 0) { Add(opts, HomeText(I18n.T(loaderError), 13, Palette.Bad())); Add(opts, ProLine("", HomeButton("重试", () => chooseLoader(platform)))); }
                    else if (loaderOptions != null) {
                        if (loaderVersion != "") { var chosen = new WrapPanel(); chosen.Children.Add(HomeText(platform + " " + loaderVersion + "   ·   " + I18n.T("已选"), 14, Palette.AccentDeep(), true)); var clear = HomeButton("清除", () => { loaderVersion = ""; draft.Update(selectedMc, platform, ""); render(); }); clear.Margin = new Thickness(10, 0, 0, 0); chosen.Children.Add(clear); Add(opts, chosen); }
                        if (loaderOptions.Length == 0) Add(opts, HomeText(I18n.T("当前游戏版本没有可用的加载器版本。可返回选择其他加载器或游戏版本。"), 13, Palette.Warn()));
                        if (loaderOptions.Length > 0) {
                            var list = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch }; foreach (var v in loaderOptions.Take(40)) { var ver = v; bool active = loaderVersion == v; var b = new Button { Tag = "loaderVersion:" + v, Content = v + (active ? "   ·   " + I18n.T("已选") : ""), Template = rowTemplate, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 4, 0, 0), Padding = new Thickness(11, 7, 11, 7), FontSize = 13, Background = active ? Palette.AccentSoft() : Palette.Card(), Foreground = active ? Palette.AccentDeep() : Palette.Text(), BorderBrush = active ? Palette.B(Palette.AccentHex) : Palette.Border(), BorderThickness = new Thickness(1) }; b.Click += (s, e) => { loaderVersion = ver; draft.Update(selectedMc, platform, ver); render(); }; list.Children.Add(b); }
                            Add(opts, new Expander { Tag = "loaderOptions", Header = HomeText(I18n.T("展开可用版本") + "   ·   " + loaderOptions.Length + " " + I18n.T("项"), 13, Palette.Text(), true), IsExpanded = true, Content = list, Foreground = Palette.Text(), HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, 0, 0) });
                        }
                    }
                    Add(body, ProCard("加载器版本", "正式版与预览标识来自服务器返回；版本号完整显示，可清除后重选。", opts));
                }
                var card = new StackPanel { HorizontalAlignment = HorizontalAlignment.Stretch }; Add(card, HomeText(I18n.T("加载器"), 16, Palette.Text(), true)); Add(card, HomeText(I18n.T("可用项取决于当前游戏版本；尚未接入的加载器会明确置灰。"), 12, Palette.Muted()));
                var loaderGrid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 }; int loaderIndex = 0; Add(card, loaderGrid);
                var choices = new[] { Tuple.Create("Vanilla", "原版", "不安装加载器，可启动官方版本。"), Tuple.Create("Fabric", "Fabric", "读取官方稳定版列表；适合大多数轻量模组组合。"), Tuple.Create("Forge", "Forge", "仅显示当前版本已核准的配对。"), Tuple.Create("NeoForge", "NeoForge", "仅显示当前版本已核准的配对。"), Tuple.Create("Quilt", "Quilt", "仅限可核对的稳定版组合。"), Tuple.Create("OptiFine", "OptiFine", "尚未接入当前版本引擎，暂不可选择。") };
                foreach (var c in choices) {
                    var choice = c; bool active = platform == c.Item1;
                    string why = "";
                    bool disabled = !Engine.LibraryLoaderCompatible(selectedMc, choice.Item1, out why);
                    if (requireLoader && choice.Item1 == "Vanilla") { disabled = true; why = "当前入口要求先选择加载器。"; }
                    var b = new Button { Tag = "loader:" + choice.Item1, Template = rowTemplate, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0, 6, loaderIndex % 2 == 0 ? 8 : 0, 2), Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), IsEnabled = !disabled };
                    var box = new Border { CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), BorderBrush = active ? Palette.B(Palette.AccentHex) : Palette.Border(), Background = active ? Palette.AccentSoft() : Palette.CardAlt(), Padding = new Thickness(13, 9, 13, 9), Opacity = disabled ? 0.68 : 1 };
                    var text = new StackPanel(); Add(text, HomeText(choice.Item2 + (active ? "   ·   " + I18n.T("已选") : ""), 14, Palette.Text(), true)); Add(text, HomeText(I18n.T(choice.Item3), 12, Palette.Muted()));
                    if (disabled && why.Length > 0) Add(text, HomeText(I18n.T("不可选：") + I18n.T(why), 12, Palette.Bad()));
                    box.Child = text; b.Content = box;
                    string key = choice.Item1; b.Click += (s, e) => chooseLoader(key); loaderGrid.Children.Add(b); loaderIndex++;
                }
                Add(body, card);

                var back = stepButton("上一步", () => { stage = 0; render(); }, false);
                var next = stepButton("下一步", () => { string guardWhy; if (platform == "" || !Engine.LibraryLoaderCompatible(selectedMc, platform, out guardWhy) || loadingLoaders || (platform == "Vanilla" ? requireLoader : loaderVersion == "")) return; stage = 2; render(); }, true);
                string nextWhy; bool allowedNext = platform != "" && Engine.LibraryLoaderCompatible(selectedMc, platform, out nextWhy);
                next.IsEnabled = allowedNext && !loadingLoaders && (platform == "Vanilla" ? !requireLoader : loaderVersion != "");
                footerButtons(new UIElement[] { stepButton("取消", cancel, false), back, next });
                return;
            }
            var confirmChildren = new List<UIElement>();
            confirmChildren.Add(ProLine("版本名称", nameBox));
            confirmChildren.Add(HomeText(I18n.T("游戏版本") + "：" + selectedMc, 14, Palette.Text()));
            confirmChildren.Add(HomeText(I18n.T("加载器") + "：" + (platform == "Vanilla" ? I18n.T("原版") : platform + " " + loaderVersion), 14, Palette.Text()));
            confirmChildren.Add(HomeText(I18n.T("每个版本使用独立目录，默认不安装模组，也不关联服务器。"), 13, Palette.Muted()));
            bool vanilla = platform == "Vanilla";
            if (vanilla) { handoff.IsChecked = false; handoff.IsEnabled = false; } else { handoff.IsEnabled = true; }
            confirmChildren.Add(handoff);
            if (vanilla) confirmChildren.Add(HomeText(I18n.T("原版版本直接使用官方版本，不启用本地文件接力。"), 12, Palette.Subtle()));
            confirmChildren.Add(HomeText(I18n.T("本地文件接力仅创建管理目录，使用其他正版启动器准备运行文件；随时可在版本设置中修改。"), 12, Palette.Subtle()));
            Add(body, ProCard("确认创建", "选择版本与加载器不会自动创建版本或下载文件。", confirmChildren.ToArray()));
            feedback.Text = ""; Add(body, feedback);
            var prev = stepButton("上一步", () => { stage = 1; render(); }, false);
            var create = stepButton("创建版本", () => {
                string nm = nameBox.Text.Trim();
                if (nm.Length == 0) { feedback.Text = I18n.T("请输入版本名称。"); nameBox.Focus(); return; }
                string why = "";
                if (!Engine.LibraryLoaderCompatible(selectedMc, platform, out why)) { feedback.Text = I18n.T(why); return; }
                if (requireLoader && platform == "Vanilla") { feedback.Text = I18n.T("当前入口要求先选择加载器。"); return; }
                if (platform != "Vanilla" && loaderVersion == "") { feedback.Text = I18n.T("请选择加载器版本。"); return; }
                var p = new GameProfile { schema = 1, id = Guid.NewGuid().ToString("N"), name = nm, mc = selectedMc, loader = platform == "Fabric" ? loaderVersion : "", external = platform == "Fabric" || platform == "Vanilla" ? "" : platform + " " + loaderVersion, handoff = platform == "Vanilla" ? false : handoff.IsChecked == true };
                try { Library.CheckTitle(GameRoot, p); Library.Validate(p); } catch (Exception ex) { feedback.Text = I18n.T(FriendlyConfigError(ex)); return; }
                closed = true; loadGen++; optionGen++; Dismiss(); var root = GameRoot;
                RunTask("正在建立独立目录", async ct => { var progress = UpdateLibrary(ct); await Task.Run(() => Library.Create(root, p, null, progress, ct, null), ct); ClearShelfQuery(); manageId = null; inArchive = false; prefs.libraryId = p.id; SavePreferences(); report = I18n.T("已创建") + " " + p.name + " · " + p.Label; }, false, true);
            }, true);
            footerButtons(new UIElement[] { stepButton("取消", cancel, false), prev, create });
        };
        render = () => { paint(); I18n.Apply(head); I18n.Apply(body); I18n.Apply(foot); };
        modalBack=cancel;
        if(initial!=null&&catalog360!=null&&catalog360.Any(x=>x.Id==initial&&x.Supported)){
            stage=1;versions=catalog360;selectedMc=initial;draft.Update(initial,"","");render();
        }else loadVersions();
    }
}
}
