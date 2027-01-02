using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace StarpostSetup {
// Setup keeps its own bilingual copy so the installer remains a single-file WPF executable.
// A preference is written only to Starpost\Setup\language.ini; it never touches installation data.
static class SetupLanguage {
    internal static bool English;
    const string PrefEnv = "STARPOST_SETUP_LANGUAGE_FILE";
    internal static string PreferenceFile() {
        string overridden = Environment.GetEnvironmentVariable(PrefEnv);
        if (!String.IsNullOrEmpty(overridden)) return overridden;
        return IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Starpost\Setup\language.ini");
    }
    internal static void Load() {
        string saved = "";
        try { string path = PreferenceFile(); if (File.Exists(path)) saved = File.ReadAllText(path, Encoding.UTF8).Trim().TrimStart('\uFEFF').ToLowerInvariant(); } catch { }
        if (saved == "en") { English = true; return; }
        if (saved == "zh") { English = false; return; }
        string iso = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        English = !String.Equals(iso, "zh", StringComparison.OrdinalIgnoreCase);
    }
    internal static void Set(bool english) { English = english; Save(); }
    internal static void Save() {
        try {
            string path = PreferenceFile();
            string dir = IOPath.GetDirectoryName(path);
            if (!String.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(path, English ? "en" : "zh", new UTF8Encoding(false));
        } catch { }
    }
}

public sealed class SetupWindow : Window {
    // Fresh install: Directory -> Progress -> Done.
    // Existing install: ManageChoice -> ManageConfirm -> Progress -> Done.
    enum Step { Directory, Progress, Done, ManageChoice, ManageConfirm }
    enum Kind { Primary, Secondary, Ghost, Danger }
    class StepView { internal string Title; internal string State; }

    const string MissingPayload = "STARPOST_INSTALLER_PAYLOAD_MISSING";
    const string LicenseZh = "Starpost 群星驿站\n\n1. 本程序用于下载、配置与启动 Minecraft Java 版版本，并连接经服主提供的服务器。\n2. Minecraft 游戏本体、模组、资源包及其商标归各自权利人所有。请遵守对应的许可与使用规则。\n3. 请勿使用本程序破坏服务器秩序、绕开正版验证或分发未获授权的文件。\n4. 程序按现状提供，存档与配置建议定期自行备份。\n5. 下载与安装过程中，第三方网站按其自身条款提供内容。";
    const string LicenseEn = "Starpost\n\n1. This program downloads, configures, and launches Minecraft: Java Edition installations and connects to servers provided by server operators.\n2. Minecraft, mods, resource packs, and their trademarks belong to their respective rights holders. Follow the applicable licenses and terms of use.\n3. Do not use this program to disrupt server order, bypass official account verification, or distribute files without authorization.\n4. The program is provided as-is. Back up worlds and configuration files regularly.\n5. During downloads and installation, third-party sites provide content under their own terms.";

    // Fixed header and footer; only the middle page scrolls.
    readonly StackPanel host = new StackPanel();
    readonly StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    readonly Dictionary<string, Control> named = new Dictionary<string, Control>();
    Button back, next, cancel, languageToggle;
    TextBlock statusLine, stageTitle, stageDetail, stageCounter;
    TextBlock brandTitle, brandSub, versionText, stepCaption;
    StackPanel stepBar;
    TextBox logPathBox;
    TextBlock installErrorText, dataErrorText, licenseErrorText;
    ScrollViewer bodyScroll;
    Step step;
    Kind nextKind = Kind.Primary;
    string pendingFocus;
    bool busy, accepted, repairMode, uninstallMode, rebootRequired, finishClose, repairUpgrade;
    bool existingInstall, existingMachine;
    bool desktop, startup, mrpack, machine;
    bool advancedOpen, licenseOpen;
    bool installInvalid, dataInvalid, licenseInvalid;
    string manageChoice = "";
    int stagePhase, exitCode;
    string installDir, msiPath, logPath, errorDetail = "";
    string dataDir = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StarpostLocalFiles330");
    readonly string userInstallDir = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Starpost-Local-3.4.0");
    readonly string machineInstallDir = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Starpost");

    static readonly Color InkColor = Color.FromArgb(255, 243, 246, 252);
    readonly SolidColorBrush ink = Frozen(243, 246, 252), muted = Frozen(180, 196, 218), subtle = Frozen(142, 163, 192);
    readonly SolidColorBrush accent = Frozen(255, 207, 119), accentInk = Frozen(43, 32, 18);
    readonly SolidColorBrush surface = Frozen(19, 33, 57), line = Frozen(45, 63, 91), field = Frozen(12, 24, 44);
    readonly SolidColorBrush focusBorder = Frozen(156, 199, 255), borderStrong = Frozen(110, 139, 181), inputBorder = Frozen(64, 88, 122);
    readonly SolidColorBrush good = Frozen(119, 221, 191), goodSoft = Frozen(22, 59, 55);
    readonly SolidColorBrush bad = Frozen(244, 160, 160), badSoft = Frozen(62, 34, 40), dangerLine = Frozen(112, 58, 70), dangerBg = Frozen(34, 24, 36), dangerHead = Frozen(255, 180, 186);
    readonly SolidColorBrush warn = Frozen(242, 199, 125), warnBg = Frozen(60, 48, 32), warnLine = Frozen(120, 96, 56);
    Style inputStyle;
    ControlTemplate contentOnlyTemplate;

    static SolidColorBrush Frozen(byte r, byte g, byte b) { var b2 = new SolidColorBrush(Color.FromArgb(255, r, g, b)); b2.Freeze(); return b2; }
    static Color RGB(byte r, byte g, byte b) { return Color.FromArgb(255, r, g, b); }
    static string L(string zh, string en) { return SetupLanguage.English ? en : zh; }

    public SetupWindow() {
        SetupLanguage.Load();
        Width = 820; Height = 620; MinWidth = 740; MinHeight = 540;
        ResizeMode = ResizeMode.CanResizeWithGrip; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Frozen(9, 15, 31); Foreground = ink; FontFamily = new FontFamily("Microsoft YaHei UI");
        UseLayoutRounding = true; SnapsToDevicePixels = true;
        var iconSource = LoadIconSource(32); if (iconSource != null) Icon = iconSource;
        AutomationProperties.SetAutomationId(this, "StarpostSetupWindow");

        var root = new Grid { Background = Background };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(BuildHeader());

        bodyScroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = new Border { Padding = new Thickness(28, 20, 28, 24), Child = host } };
        AutomationProperties.SetAutomationId(bodyScroll, "BodyScroll");
        root.Resources.Add(typeof(ScrollBar), DarkScrollBarStyle());
        Grid.SetRow(bodyScroll, 1); root.Children.Add(bodyScroll);

        var footer = new Border { Background = Frozen(13, 23, 43), BorderBrush = Frozen(42, 60, 90), BorderThickness = new Thickness(0, 1, 0, 0), MinHeight = 64 };
        Grid.SetRow(footer, 2); root.Children.Add(footer);
        var bottom = new Grid { Margin = new Thickness(28, 0, 28, 0) };
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.Child = bottom;
        statusLine = Txt("", 12.5, false, muted); statusLine.VerticalAlignment = VerticalAlignment.Center; statusLine.Margin = new Thickness(0, 0, 16, 0); statusLine.TextTrimming = TextTrimming.CharacterEllipsis; statusLine.TextWrapping = TextWrapping.NoWrap; bottom.Children.Add(statusLine);
        buttons.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(buttons, 1); bottom.Children.Add(buttons);
        back = Btn(L("上一步", "Back"), GoBack, Kind.Secondary); back.Margin = new Thickness(0, 0, 8, 0); back.MinWidth = 92;
        next = Btn(L("下一步", "Next"), Advance, Kind.Primary); next.Margin = new Thickness(0, 0, 8, 0); next.MinWidth = 112;
        cancel = Btn(L("取消", "Cancel"), CancelClick, Kind.Ghost); cancel.MinWidth = 84; cancel.IsCancel = true;
        buttons.Children.Add(back); buttons.Children.Add(next); buttons.Children.Add(cancel);
        Content = root;
        Closing += OnClosing;
        PreviewKeyDown += OnPreviewKeyDown;

        installDir = userInstallDir;
        existingMachine = HasStateIn(Registry.LocalMachine);
        existingInstall = Installed();
        bool stateDir = false;
        if (existingInstall) {
            try {
                using (var k = OpenState()) {
                    if (k != null) {
                        desktop = IsOne(k.GetValue("DesktopShortcut")); startup = IsOne(k.GetValue("StartupEntry")); mrpack = IsOne(k.GetValue("MrpackAssociation"));
                        var iv = k.GetValue("InstallDir") as string; var dv = k.GetValue("DataDir") as string;
                        if (ValidDir(iv)) { installDir = IOPath.GetFullPath(iv).TrimEnd('\\'); stateDir = true; }
                        if (ValidDir(dv)) dataDir = IOPath.GetFullPath(dv).TrimEnd('\\');
                    }
                }
            } catch { }
        }
        if (existingMachine) { machine = true; if (!stateDir) installDir = machineInstallDir; }
        step = existingInstall ? Step.ManageChoice : Step.Directory;
        pendingFocus = existingInstall ? null : "InstallDirBox";
        Render();
        Loaded += OnLoaded;
    }

    Border BuildHeader() {
        var b = new Border { BorderBrush = Frozen(46, 66, 99), BorderThickness = new Thickness(0, 0, 0, 1) };
        b.Background = new LinearGradientBrush(Color.FromArgb(255, 19, 35, 63), Color.FromArgb(255, 13, 25, 48), 20);
        var outer = new Grid { Margin = new Thickness(28, 14, 28, 12) };
        outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        outer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var top = new Grid();
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var logo = new Border { Width = 38, Height = 38, VerticalAlignment = VerticalAlignment.Center };
        var headerIcon = LoadIconSource(64);
        if (headerIcon != null) logo.Child = new Image { Source = headerIcon, Width = 34, Height = 34, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        else logo.Child = StarMark(22);
        top.Children.Add(logo);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        brandTitle = Txt("", 18, true); titles.Children.Add(brandTitle);
        brandSub = Txt("", 11.5, false, muted); brandSub.Margin = new Thickness(0, 1, 0, 0); titles.Children.Add(brandSub);
        Grid.SetColumn(titles, 1); top.Children.Add(titles);
        var badge = new Border { VerticalAlignment = VerticalAlignment.Center, Background = Frozen(27, 44, 73), BorderBrush = Frozen(64, 86, 120), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(11, 4, 11, 4), Margin = new Thickness(0, 0, 10, 0) };
        versionText = Txt("", 12, true, accent); badge.Child = versionText;
        Grid.SetColumn(badge, 2); top.Children.Add(badge);
        languageToggle = Btn(L("EN", "中文"), ToggleLanguage, Kind.Secondary);
        languageToggle.MinWidth = 0; languageToggle.MinHeight = 32; languageToggle.Padding = new Thickness(12, 0, 12, 0); languageToggle.FontSize = 12.5; languageToggle.VerticalAlignment = VerticalAlignment.Center;
        Remember("LanguageToggle", languageToggle);
        Grid.SetColumn(languageToggle, 3); top.Children.Add(languageToggle);
        outer.Children.Add(top);

        var stepArea = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        stepArea.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        stepArea.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        stepBar = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAutomationId(stepBar, "WizardSteps");
        stepArea.Children.Add(stepBar);
        stepCaption = Txt("", 11.5, false, subtle); stepCaption.VerticalAlignment = VerticalAlignment.Center; stepCaption.Margin = new Thickness(12, 0, 0, 0); stepCaption.TextWrapping = TextWrapping.NoWrap;
        AutomationProperties.SetAutomationId(stepCaption, "StepCaption");
        Grid.SetColumn(stepCaption, 1); stepArea.Children.Add(stepCaption);
        Grid.SetRow(stepArea, 1); outer.Children.Add(stepArea);
        b.Child = outer; return b;
    }

    static ImageSource LoadIconSource(int preferredWidth) {
        try {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Starpost.ico")) {
                if (s == null) return null;
                var dec = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad); BitmapFrame best = null, largest = null;
                foreach (BitmapFrame frame in dec.Frames) {
                    if (largest == null || frame.PixelWidth > largest.PixelWidth) largest = frame;
                    if (frame.PixelWidth >= preferredWidth && (best == null || frame.PixelWidth < best.PixelWidth)) best = frame;
                }
                var chosen = best ?? largest; if (chosen == null) return null; chosen.Freeze(); return chosen;
            }
        } catch { return null; }
    }

    static Canvas StarMark(double size) {
        var c = new Canvas { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var p = new Polygon { Points = new PointCollection(new[] { new Point(size * .5, 1), new Point(size * .63, size * .37), new Point(size - 1, size * .5), new Point(size * .63, size * .63), new Point(size * .5, size - 1), new Point(size * .37, size * .63), new Point(1, size * .5), new Point(size * .37, size * .37) }), Fill = new LinearGradientBrush(Color.FromArgb(255, 255, 236, 184), Color.FromArgb(255, 255, 180, 72), 90) };
        c.Children.Add(p); return c;
    }

    void RefreshChrome() {
        Title = L("群星驿站 · 安装向导", "Starpost · Setup");
        AutomationProperties.SetName(this, L("群星驿站安装向导", "Starpost Setup"));
        brandTitle.Text = L("群星驿站", "Starpost");
        brandSub.Text = L("安装向导", "Setup");
        versionText.Text = L("版本 " + BuildInfo.Version, "Version " + BuildInfo.Version);
        languageToggle.Content = L("EN", "中文");
        languageToggle.ToolTip = L("切换界面语言为 English", "Switch interface language to 中文");
        AutomationProperties.SetName(languageToggle, L("切换界面语言为 English", "Switch interface language to 中文"));
        AutomationProperties.SetHelpText(languageToggle, L("当前语言：简体中文", "Current language: English"));
        RefreshSteps();
    }

    void RefreshSteps() {
        if (stepBar == null) return;
        List<StepView> views = StepViews();
        stepBar.Children.Clear();
        int total = views.Count;
        int active = 0;
        for (int i = 0; i < views.Count; i++) {
            if (views[i].State == "current" || views[i].State == "failed") active = i;
            if (i > 0) stepBar.Children.Add(new Border { Width = 18, Height = 1, Background = inputBorder, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7, 0, 7, 0) });
            string st = views[i].State;
            Brush bg, brd, fg, labelBrush; string glyph; string stateWord; string statusValue;
            if (st == "done") { bg = goodSoft; brd = good; fg = good; labelBrush = muted; glyph = "\u2713"; stateWord = L("已完成", "Completed"); statusValue = L("已完成", "Completed"); }
            else if (st == "current") { bg = accent; brd = accent; fg = accentInk; labelBrush = ink; glyph = (i + 1).ToString(CultureInfo.InvariantCulture); stateWord = L("当前", "Current"); statusValue = L("当前", "Current"); }
            else if (st == "failed") { bg = badSoft; brd = bad; fg = bad; labelBrush = bad; glyph = "\u00D7"; stateWord = L("未完成", "Failed"); statusValue = L("未完成", "Failed"); }
            else { bg = field; brd = line; fg = subtle; labelBrush = subtle; glyph = (i + 1).ToString(CultureInfo.InvariantCulture); stateWord = L("待进行", "Pending"); statusValue = L("待进行", "Pending"); }
            var circle = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = bg, BorderBrush = brd, BorderThickness = new Thickness(1.5), VerticalAlignment = VerticalAlignment.Center };
            circle.Child = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = 10.5, FontWeight = FontWeights.Bold, Foreground = fg, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var label = new TextBlock { Text = views[i].Title, FontSize = 12, Foreground = labelBrush, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), FontWeight = (st == "current" || st == "failed") ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.NoWrap };
            var item = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            item.Children.Add(circle); item.Children.Add(label);
            var holder = new ContentControl { Content = item, Focusable = false, IsTabStop = false, Template = ContentOnlyTemplate(), Padding = new Thickness(0) };
            AutomationProperties.SetName(holder, L("步骤 ", "Step ") + (i + 1) + L(" / ", " of ") + total + L("，", ", ") + stateWord + L("：", ": ") + views[i].Title);
            AutomationProperties.SetItemStatus(holder, statusValue);
            Remember("WizardStep" + i, holder);
            stepBar.Children.Add(holder);
        }
        if (step == Step.Done && exitCode == 0) stepCaption.Text = L("全部完成", "All steps complete");
        else stepCaption.Text = L("步骤 ", "Step ") + (active + 1) + L(" / ", " of ") + total;
        AutomationProperties.SetName(stepCaption, stepCaption.Text);
    }

    List<StepView> StepViews() {
        string[] titles; int current;
        if (existingInstall) {
            titles = new string[] { L("选择操作", "Choose action"), L("确认", "Confirm"), L("进度", "Progress"), L("完成", "Finish") };
            if (step == Step.ManageConfirm) current = 1; else if (step == Step.Progress) current = 2; else if (step == Step.Done) current = 3; else current = 0;
        } else {
            titles = new string[] { L("选择位置", "Choose location"), L("安装", "Install"), L("完成", "Finish") };
            if (step == Step.Progress) current = 1; else if (step == Step.Done) current = 2; else current = 0;
        }
        var views = new List<StepView>();
        for (int i = 0; i < titles.Length; i++) {
            string st;
            if (step == Step.Done) {
                if (exitCode == 0) st = "done";
                else { int failedIndex = existingInstall ? 2 : 1; st = i < failedIndex ? "done" : (i == failedIndex ? "failed" : "todo"); }
            } else if (i < current) st = "done";
            else if (i == current) st = "current";
            else st = "todo";
            views.Add(new StepView { Title = titles[i], State = st });
        }
        return views;
    }

    ControlTemplate ContentOnlyTemplate() {
        if (contentOnlyTemplate != null) return contentOnlyTemplate;
        var td = new ControlTemplate(typeof(ContentControl));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, false);
        td.VisualTree = cp;
        contentOnlyTemplate = td;
        return td;
    }

    static bool IsOne(object v) { if (v is int) return (int)v == 1; if (v is string) return (string)v == "1"; return false; }
    TextBlock Txt(string text, double size, bool bold = false, Brush fg = null) { return new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = fg ?? ink, TextWrapping = TextWrapping.Wrap }; }
    Border Card(UIElement child, double pad = 16) { return new Border { Background = surface, BorderBrush = line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(pad), Margin = new Thickness(0, 0, 0, 12), Child = child }; }
    Border Divider() { return new Border { Height = 1, Background = line, Margin = new Thickness(0, 12, 0, 12) }; }
    Border Pill(string text) { return new Border { Background = goodSoft, BorderBrush = Frozen(60, 126, 111), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 2, 9, 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = Txt(text, 11.5, true, Frozen(114, 224, 181)) }; }

    T Remember<T>(string id, T control) where T : Control {
        if (!String.IsNullOrEmpty(id)) { AutomationProperties.SetAutomationId(control, id); named[id] = control; }
        return control;
    }

    Button Btn(string text, Action click, Kind kind = Kind.Secondary) {
        var b = new Button { Content = text, FontSize = 13.5, MinHeight = 36, MinWidth = 86, Padding = new Thickness(16, 0, 16, 0), Cursor = Cursors.Hand, SnapsToDevicePixels = true, Focusable = true, FocusVisualStyle = null, VerticalContentAlignment = VerticalAlignment.Center };
        ApplyKind(b, kind);
        AutomationProperties.SetName(b, text);
        b.Click += (s, e) => click();
        return b;
    }

    // Solid primary, outline secondary, text ghost, solid red danger.
    // Hover, pressed, disabled, and keyboard focus each have a distinct visual.
    void ApplyKind(Button b, Kind kind) {
        b.Tag = kind;
        Color bg, hover, press, fg, border, hoverBorder, pressBorder;
        if (kind == Kind.Primary) { bg = RGB(255, 207, 119); hover = RGB(255, 224, 164); press = RGB(231, 183, 90); fg = RGB(43, 32, 18); border = RGB(255, 207, 119); hoverBorder = RGB(255, 233, 194); pressBorder = RGB(231, 183, 90); }
        else if (kind == Kind.Danger) { bg = RGB(201, 72, 84); hover = RGB(220, 93, 105); press = RGB(168, 58, 69); fg = RGB(255, 255, 255); border = RGB(222, 120, 130); hoverBorder = RGB(255, 160, 168); pressBorder = RGB(238, 138, 146); }
        else if (kind == Kind.Ghost) { bg = RGB(0, 0, 0); hover = RGB(27, 44, 73); press = RGB(19, 34, 59); fg = RGB(215, 226, 242); border = RGB(0, 0, 0); hoverBorder = RGB(0, 0, 0); pressBorder = RGB(0, 0, 0); }
        else { bg = RGB(27, 44, 73); hover = RGB(36, 58, 94); press = RGB(20, 37, 63); fg = RGB(243, 246, 252); border = RGB(64, 88, 122); hoverBorder = RGB(110, 139, 181); pressBorder = RGB(64, 88, 122); }
        b.Foreground = new SolidColorBrush(fg);
        b.FontWeight = (kind == Kind.Primary || kind == Kind.Danger) ? FontWeights.SemiBold : FontWeights.Normal;
        var td = new ControlTemplate(typeof(Button));
        var bd = new FrameworkElementFactory(typeof(Border)); bd.Name = "bd";
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(8)); bd.SetValue(Border.BackgroundProperty, new SolidColorBrush(bg)); bd.SetValue(Border.BorderBrushProperty, new SolidColorBrush(border)); bd.SetValue(Border.BorderThicknessProperty, new Thickness(1)); bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty)); bd.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter)); cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center); cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center); cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true);
        bd.AppendChild(cp); td.VisualTree = bd;
        var t1 = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true }; t1.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(hover)) { TargetName = "bd" }); t1.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(hoverBorder)) { TargetName = "bd" }); td.Triggers.Add(t1);
        var t2 = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true }; t2.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(press)) { TargetName = "bd" }); t2.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(pressBorder)) { TargetName = "bd" }); td.Triggers.Add(t2);
        var t3 = new Trigger { Property = UIElement.IsEnabledProperty, Value = false }; t3.Setters.Add(new Setter(UIElement.OpacityProperty, 0.38)); td.Triggers.Add(t3);
        var t4 = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true }; t4.Setters.Add(new Setter(Border.BorderBrushProperty, focusBorder) { TargetName = "bd" }); t4.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2)) { TargetName = "bd" }); td.Triggers.Add(t4);
        b.Template = td;
    }

    ControlTemplate BuildCheckTemplate() {
        var td = new ControlTemplate(typeof(CheckBox));
        var dock = new FrameworkElementFactory(typeof(DockPanel)); dock.SetValue(DockPanel.LastChildFillProperty, true);
        var box = new FrameworkElementFactory(typeof(Border)); box.Name = "box"; box.SetValue(FrameworkElement.WidthProperty, 17.0); box.SetValue(FrameworkElement.HeightProperty, 17.0); box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Top); box.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 2, 0, 0)); box.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left); box.SetValue(DockPanel.DockProperty, Dock.Left); box.SetValue(Border.CornerRadiusProperty, new CornerRadius(4)); box.SetValue(Border.BackgroundProperty, new SolidColorBrush(RGB(12, 24, 44))); box.SetValue(Border.BorderBrushProperty, new SolidColorBrush(RGB(99, 128, 159))); box.SetValue(Border.BorderThicknessProperty, new Thickness(1.5)); box.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
        var tick = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path)); tick.Name = "tick"; tick.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 3.5,8.5 L 6.8,11.8 L 12.5,4.8")); tick.SetValue(System.Windows.Shapes.Path.StrokeProperty, new SolidColorBrush(RGB(43, 32, 18))); tick.SetValue(System.Windows.Shapes.Path.StrokeThicknessProperty, 2.0); tick.SetValue(System.Windows.Shapes.Path.StrokeStartLineCapProperty, PenLineCap.Round); tick.SetValue(System.Windows.Shapes.Path.StrokeEndLineCapProperty, PenLineCap.Round); tick.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed); tick.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center); tick.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        box.AppendChild(tick); dock.AppendChild(box);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter)); cp.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0)); cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center); cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, false); dock.AppendChild(cp);
        td.VisualTree = dock;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true }; hover.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(RGB(143, 176, 216))) { TargetName = "box" }); td.Triggers.Add(hover);
        var t1 = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true }; t1.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible) { TargetName = "tick" }); t1.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(RGB(255, 207, 119))) { TargetName = "box" }); t1.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(RGB(255, 207, 119))) { TargetName = "box" }); td.Triggers.Add(t1);
        var t3 = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true }; t3.Setters.Add(new Setter(Border.BorderBrushProperty, focusBorder) { TargetName = "box" }); t3.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2)) { TargetName = "box" }); td.Triggers.Add(t3);
        var t4 = new Trigger { Property = UIElement.IsEnabledProperty, Value = false }; t4.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42)); td.Triggers.Add(t4);
        var t5 = new DataTrigger { Value = "invalid" }; t5.Binding = new Binding("Tag") { RelativeSource = RelativeSource.TemplatedParent }; t5.Setters.Add(new Setter(Border.BorderBrushProperty, bad) { TargetName = "box" }); td.Triggers.Add(t5);
        return td;
    }

    CheckBox Check(string text, bool value, Action<bool> changed, string id = null) {
        var label = Txt(text, 13, false, ink); label.LineHeight = 19;
        var c = new CheckBox { Content = label, IsChecked = value, Foreground = ink, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch, Cursor = Cursors.Hand, Focusable = true, FocusVisualStyle = null, Margin = new Thickness(0, 4, 0, 4) };
        c.Template = BuildCheckTemplate();
        AutomationProperties.SetName(c, text);
        if (changed != null) { c.Checked += (s, e) => changed(true); c.Unchecked += (s, e) => changed(false); }
        return Remember(id, c);
    }

    // Slim dark scrollbar so the body scrolls without a bright system track.
    Style DarkScrollBarStyle() {
        string[] x = new string[] {
            "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type ScrollBar}'>",
            "  <Setter Property='Width' Value='11'/>",
            "  <Setter Property='MinWidth' Value='11'/>",
            "  <Setter Property='Background' Value='Transparent'/>",
            "  <Setter Property='Template'>",
            "    <Setter.Value>",
            "      <ControlTemplate TargetType='{x:Type ScrollBar}'>",
            "        <Grid Background='Transparent'>",
            "          <Track x:Name='PART_Track' IsDirectionReversed='True' Margin='0,2,0,2'>",
            "            <Track.DecreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageUpCommand}' Focusable='False' Opacity='0'/></Track.DecreaseRepeatButton>",
            "            <Track.Thumb>",
            "              <Thumb MinHeight='28' Background='#40587A'>",
            "                <Thumb.Template>",
            "                  <ControlTemplate TargetType='{x:Type Thumb}'>",
            "                    <Border x:Name='tb' CornerRadius='4' Margin='2,0' Background='{TemplateBinding Background}'/>",
            "                    <ControlTemplate.Triggers>",
            "                      <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='tb' Property='Background' Value='#6E8BB5'/></Trigger>",
            "                      <Trigger Property='IsDragging' Value='True'><Setter TargetName='tb' Property='Background' Value='#9CC7FF'/></Trigger>",
            "                    </ControlTemplate.Triggers>",
            "                  </ControlTemplate>",
            "                </Thumb.Template>",
            "              </Thumb>",
            "            </Track.Thumb>",
            "            <Track.IncreaseRepeatButton><RepeatButton Command='{x:Static ScrollBar.PageDownCommand}' Focusable='False' Opacity='0'/></Track.IncreaseRepeatButton>",
            "          </Track>",
            "        </Grid>",
            "      </ControlTemplate>",
            "    </Setter.Value>",
            "  </Setter>",
            "</Style>"
        };
        return (Style)System.Windows.Markup.XamlReader.Parse(String.Join("\n", x));
    }

    Style InputStyle() {
        if (inputStyle != null) return inputStyle;
        var st = new Style(typeof(TextBox));
        var td = new ControlTemplate(typeof(TextBox));
        var bd = new FrameworkElementFactory(typeof(Border)); bd.Name = "bd";
        bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(7)); bd.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty)); bd.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty)); bd.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty)); bd.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
        var sv = new FrameworkElementFactory(typeof(ScrollViewer)); sv.Name = "PART_ContentHost";
        sv.SetValue(UIElement.FocusableProperty, false); sv.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden); sv.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Hidden); sv.SetValue(Control.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        bd.AppendChild(sv); td.VisualTree = bd;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true }; hover.Setters.Add(new Setter(Border.BorderBrushProperty, borderStrong) { TargetName = "bd" }); td.Triggers.Add(hover);
        var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true }; focus.Setters.Add(new Setter(Border.BorderBrushProperty, focusBorder) { TargetName = "bd" }); focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2)) { TargetName = "bd" }); td.Triggers.Add(focus);
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false }; disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.5)); td.Triggers.Add(disabled);
        var invalid = new DataTrigger { Value = "invalid" }; invalid.Binding = new Binding("Tag") { RelativeSource = RelativeSource.TemplatedParent }; invalid.Setters.Add(new Setter(Border.BorderBrushProperty, bad) { TargetName = "bd" }); invalid.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2)) { TargetName = "bd" }); td.Triggers.Add(invalid);
        st.Setters.Add(new Setter(Control.TemplateProperty, td));
        inputStyle = st;
        return st;
    }

    TextBox BaseInput(string value, bool readOnly) {
        var box = new TextBox {
            Text = value ?? "", MaxLength = 1000, FontSize = 13.5,
            Background = field, Foreground = readOnly ? muted : ink, CaretBrush = ink,
            BorderBrush = inputBorder, BorderThickness = new Thickness(1), Padding = new Thickness(10, 3, 10, 3),
            IsReadOnly = readOnly, IsReadOnlyCaretVisible = false, FocusVisualStyle = null,
            SnapsToDevicePixels = true, UseLayoutRounding = true, VerticalContentAlignment = VerticalAlignment.Center
        };
        box.Style = InputStyle();
        return box;
    }
    TextBox Input(string value, bool readOnly = false, double height = 36) {
        var box = BaseInput(value, readOnly); box.Height = height; box.VerticalContentAlignment = VerticalAlignment.Center; box.TextWrapping = TextWrapping.NoWrap;
        return box;
    }

    TextBlock ErrorText(string id) {
        var t = Txt("", 12, false, bad); t.LineHeight = 18; t.Margin = new Thickness(0, 6, 0, 0); t.Visibility = Visibility.Collapsed;
        AutomationProperties.SetAutomationId(t, id);
        return t;
    }

    void ApplyFieldError(TextBlock t, string id, string msg) {
        if (t != null) { t.Text = msg; t.Visibility = msg.Length > 0 ? Visibility.Visible : Visibility.Collapsed; AutomationProperties.SetName(t, msg); }
        Control c;
        if (named.TryGetValue(id, out c)) {
            c.Tag = msg.Length > 0 ? "invalid" : null;
            AutomationProperties.SetHelpText(c, msg);
        }
    }
    void UpdateInlineErrors() {
        ApplyFieldError(installErrorText, "InstallDirBox", installInvalid ? InstallInvalidMessage() : "");
        ApplyFieldError(dataErrorText, "DataDirBox", dataInvalid ? DataInvalidMessage() : "");
        ApplyFieldError(licenseErrorText, "AcceptLicense", licenseInvalid ? LicenseInvalidMessage() : "");
    }
    string InstallInvalidMessage() { return L("安装位置需是固定盘上的绝对路径，且不能是盘符根目录。", "Install location must be an absolute path on a fixed drive, not a drive root."); }
    string DataInvalidMessage() { return L("数据位置需是固定盘上的绝对路径，且不能是盘符根目录。", "Data location must be an absolute path on a fixed drive, not a drive root."); }
    string LicenseInvalidMessage() { return L("请先阅读并同意许可说明。", "Read and accept the license terms before installing."); }

    StackPanel PathRow(string value, string boxId, string browseId, string label, string browseName, Action<string> change, Action browse) {
        var row = new StackPanel();
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var box = Remember(boxId, Input(value));
        AutomationProperties.SetName(box, label);
        box.TextChanged += (s, e) => { if (!box.IsReadOnly) change(box.Text); };
        g.Children.Add(box);
        var bb = Remember(browseId, Btn(L("浏览…", "Browse…"), browse, Kind.Secondary));
        AutomationProperties.SetName(bb, browseName);
        bb.Margin = new Thickness(8, 0, 0, 0); bb.MinWidth = 84; Grid.SetColumn(bb, 1); g.Children.Add(bb);
        row.Children.Add(g);
        return row;
    }

    string Suggested(string picked, string own) { try { var full = IOPath.GetFullPath(picked); var trimmed = full.TrimEnd('\\'); var leaf = IOPath.GetFileName(trimmed); if (String.IsNullOrEmpty(leaf)) return IOPath.Combine(full, own); if (String.Equals(leaf, own, StringComparison.OrdinalIgnoreCase)) return trimmed; return IOPath.Combine(trimmed, own); } catch { return picked; } }
    string PickFolder(string start) { using (var d = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = Directory.Exists(start) ? start : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ShowNewFolderButton = true, Description = L("选择目录", "Choose a folder") }) { return d.ShowDialog() == System.Windows.Forms.DialogResult.OK ? d.SelectedPath : null; } }
    bool ValidDir(string p) { try { if (String.IsNullOrWhiteSpace(p) || p.IndexOf('"') >= 0) return false; var full = IOPath.GetFullPath(p).TrimEnd('\\'); return IOPath.IsPathRooted(p) && full.Length > 3 && !p.StartsWith(@"\\") && new DriveInfo(IOPath.GetPathRoot(full)).DriveType == DriveType.Fixed; } catch { return false; } }

    RegistryKey OpenState() { var order = existingMachine ? new[] { Registry.LocalMachine, Registry.CurrentUser } : new[] { Registry.CurrentUser, Registry.LocalMachine }; foreach (var hive in order) { try { var k = hive.OpenSubKey(BuildInfo.StateKey); if (k != null) return k; } catch { } } return null; }
    static bool HasStateIn(RegistryKey hive) { try { using (var k = hive.OpenSubKey(BuildInfo.StateKey)) return k != null && k.GetValue("Installed") != null; } catch { return false; } }
    bool Installed() { return HasStateIn(Registry.LocalMachine) || HasStateIn(Registry.CurrentUser); }
    bool HasUpdate() { return Installed() && !String.Equals(InstalledVersion(), BuildInfo.Version, StringComparison.OrdinalIgnoreCase); }
    string InstalledVersion() { try { using (var k = OpenState()) { if (k != null) { var v = k.GetValue("Installed") as string; if (!String.IsNullOrEmpty(v)) return v; v = k.GetValue("DisplayVersion") as string; if (!String.IsNullOrEmpty(v)) return v; } } } catch { } return BuildInfo.Version; }
    string InstalledProductCode() {
        try { using (var k = OpenState()) { if (k != null) { var v = k.GetValue("ProductCode") as string; Guid g; if (!String.IsNullOrEmpty(v) && Guid.TryParse(v, out g)) return "{" + g.ToString("D").ToUpperInvariant() + "}"; } } } catch { }
        string version = InstalledVersion();
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser }) {
            try { using (var root = hive.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall")) { if (root == null) continue; foreach (var name in root.GetSubKeyNames()) { Guid g; if (!Guid.TryParse(name.Trim('{', '}'), out g)) continue; try { using (var sk = root.OpenSubKey(name)) { if (sk == null) continue; var dn = sk.GetValue("DisplayName") as string; var dv = sk.GetValue("DisplayVersion") as string; if (dn != null && String.Equals(dn, "Starpost 群星驿站 " + version, StringComparison.OrdinalIgnoreCase) && (String.IsNullOrEmpty(dv) || String.Equals(dv, version, StringComparison.OrdinalIgnoreCase))) return "{" + g.ToString("D").ToUpperInvariant() + "}"; } } catch { } } } } catch { }
        }
        return BuildInfo.ProductCode;
    }

    void FocusNamed(string id) {
        if (String.IsNullOrEmpty(id)) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { Control c; if (named.TryGetValue(id, out c) && c != null && c.IsVisible && c.IsEnabled) c.Focus(); }));
    }
    void FocusField(string id) { Control c; if (named.TryGetValue(id, out c) && c != null) c.Focus(); }
    void OnLoaded(object sender, RoutedEventArgs e) {
        if (step == Step.Directory) FocusNamed("InstallDirBox");
        else if (step == Step.ManageChoice) FocusNamed("ChoiceRepair");
        else if (step == Step.ManageConfirm) FocusNamed(manageChoice == "uninstall" ? "FooterBack" : "FooterPrimary");
        else if (step == Step.Done) FocusNamed("FooterPrimary");
    }
    void OnClosing(object sender, System.ComponentModel.CancelEventArgs e) { if (busy) e.Cancel = true; }
    void OnPreviewKeyDown(object sender, KeyEventArgs e) {
        if (e.Key != Key.Escape) return;
        if (busy) { e.Handled = true; return; }
        e.Handled = true;
        if (step == Step.Done) { Close(); return; }
        CancelClick();
    }

    void ToggleLanguage() {
        SetupLanguage.Set(!SetupLanguage.English);
        pendingFocus = "LanguageToggle";
        Render();
    }

    void GoBack() {
        if (busy) return;
        if (step == Step.ManageConfirm) { step = Step.ManageChoice; pendingFocus = manageChoice == "uninstall" ? "ChoiceUninstall" : "ChoiceRepair"; Render(); }
    }

    void CancelClick() {
        if (busy) return;
        if (step == Step.ManageConfirm) { if (MessageBox.Show(this, L("确定要退出安装向导吗？", "Exit Starpost Setup?"), L("退出安装向导", "Exit Setup"), MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return; }
        Close();
    }

    void Advance() {
        if (busy) return;
        if (step == Step.Directory) { TryStartInstall(); return; }
        if (step == Step.ManageChoice) { if (manageChoice.Length == 0) return; step = Step.ManageConfirm; pendingFocus = manageChoice == "uninstall" ? "FooterBack" : "FooterPrimary"; Render(); return; }
        if (step == Step.ManageConfirm) { if (manageChoice == "uninstall") StartUninstall(); else StartInstall(true); return; }
        if (step == Step.Done) Finish();
    }

    void Render() {
        host.Children.Clear(); named.Clear();
        installErrorText = null; dataErrorText = null; licenseErrorText = null; logPathBox = null;
        stageTitle = null; stageDetail = null; stageCounter = null;
        Remember("LanguageToggle", languageToggle);
        Remember("FooterBack", back); Remember("FooterPrimary", next); Remember("FooterCancel", cancel);
        statusLine.Text = ""; statusLine.Foreground = muted;
        back.Visibility = Visibility.Collapsed; next.Visibility = Visibility.Visible; cancel.Visibility = Visibility.Visible;
        back.Content = L("上一步", "Back"); cancel.Content = L("取消", "Cancel"); next.Content = L("下一步", "Next");
        back.IsEnabled = !busy; next.IsEnabled = !busy; cancel.IsEnabled = !busy; languageToggle.IsEnabled = true;
        nextKind = Kind.Primary; bool nextDefault = true; string nextText = L("下一步", "Next"); string cancelText = L("取消", "Cancel");
        RefreshChrome();
        switch (step) {
            case Step.Directory:
                RenderDirectory(); nextText = L("安装", "Install"); next.IsEnabled = accepted && !busy; break;
            case Step.ManageChoice:
                RenderManageChoice(); nextText = L("继续", "Continue"); cancelText = L("关闭", "Close"); next.IsEnabled = manageChoice.Length > 0 && !busy; break;
            case Step.ManageConfirm:
                RenderManageConfirm(); back.Visibility = Visibility.Visible; back.IsEnabled = !busy; next.IsEnabled = !busy;
                nextText = manageChoice == "uninstall" ? L("确认卸载", "Uninstall") : (HasUpdate() ? L("确认更新", "Update") : L("确认修复", "Repair"));
                if (manageChoice == "uninstall") { nextKind = Kind.Danger; nextDefault = false; }
                break;
            case Step.Progress:
                RenderProgress(); nextText = L("请稍候", "Please wait"); cancel.IsEnabled = false; next.IsEnabled = false; nextDefault = false;
                statusLine.Text = L("正在由 Windows 安装服务处理，请稍候…", "Windows Installer is processing. Please wait…"); break;
            case Step.Done:
                RenderDone(); cancel.Visibility = Visibility.Collapsed; nextText = exitCode == 0 ? L("完成", "Finish") : L("关闭", "Close"); next.IsEnabled = !busy;
                statusLine.Text = exitCode == 0 ? L("操作已完成。", "Operation completed.") : L("操作未完成，请查看日志。", "Operation did not complete. See the log.");
                statusLine.Foreground = exitCode == 0 ? good : bad; break;
        }
        next.Content = nextText; cancel.Content = cancelText;
        ApplyKind(next, nextKind); next.IsDefault = nextDefault;
        AutomationProperties.SetName(next, nextText); AutomationProperties.SetName(cancel, cancelText);
        AutomationProperties.SetName(back, (string)back.Content);
        UpdateInlineErrors();
        FocusNamed(pendingFocus); pendingFocus = null;
    }

    void AddTitle(string title, string subtitle) {
        host.Children.Add(Txt(title, 22, true));
        if (!String.IsNullOrEmpty(subtitle)) { var s = Txt(subtitle, 13, false, muted); s.Margin = new Thickness(0, 6, 0, 16); s.LineHeight = 20; host.Children.Add(s); }
    }
    TextBlock FieldLabel(string text) { return Txt(text, 14, true); }

    string AdvancedSummary() {
        string scope = machine ? L("所有账户（需要管理员批准）", "all accounts (administrator approval required)") : L("当前账户", "current account");
        string data = machine ? L("各账户默认目录", "each account's default folder") : dataDir;
        string line3 = L("桌面快捷方式：", "Desktop shortcut: ") + (desktop ? L("创建", "yes") : L("不创建", "no"))
            + L("  ·  开机启动：", "  ·  Startup entry: ") + ((startup && !machine) ? L("开启", "on") : L("关闭", "off"))
            + L("  ·  .mrpack 关联：", "  ·  .mrpack association: ") + (mrpack ? L("关联", "on") : L("不关联", "off"));
        return L("安装范围：", "Scope: ") + scope + "\n" + L("游戏数据：", "Game data: ") + data + "\n" + line3;
    }

    void BrowseInstall() { var p = PickFolder(installDir); if (p != null) { installDir = Suggested(p, "Starpost"); installInvalid = false; pendingFocus = "InstallDirBox"; Render(); } }
    void BrowseData() { var p = PickFolder(dataDir); if (p != null) { dataDir = Suggested(p, "StarpostData"); dataInvalid = false; pendingFocus = "DataDirBox"; Render(); } }

    void RenderDirectory() {
        AddTitle(L("选择安装位置", "Choose install location"), L("确认群星驿站本体的存放位置。配置、存档与截图保存在独立的个人数据目录。", "Choose where the Starpost application is stored. Configuration, worlds, and screenshots stay in a separate personal data folder."));
        if (existingInstall) {
            var wb = new Border { Background = warnBg, BorderBrush = warnLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(12), Margin = new Thickness(0, 0, 0, 12) };
            wb.Child = Txt(L("检测到已安装版本。此页用于全新安装；要保留现有数据，请关闭向导后从已安装的程序启动修复或更新。", "An existing installation was detected. This page is for a new installation; to keep existing data, close Setup and repair or update from the installed app."), 12.5, false, warn);
            host.Children.Add(wb);
        }
        var paths = new StackPanel();
        paths.Children.Add(FieldLabel(L("安装位置", "Install location")));
        var ih = Txt(L("程序文件写入此目录。浏览选择父目录时，会自动追加 Starpost 文件夹。", "Program files are written here. Browsing to a parent folder appends the Starpost folder automatically."), 12.5, false, muted); ih.Margin = new Thickness(0, 3, 0, 8); paths.Children.Add(ih);
        paths.Children.Add(PathRow(installDir, "InstallDirBox", "BrowseInstall", L("安装位置", "Install location"), L("浏览安装位置", "Browse install location"), delegate(string v) { installDir = v; installInvalid = false; UpdateInlineErrors(); }, BrowseInstall));
        installErrorText = ErrorText("InstallError"); paths.Children.Add(installErrorText);
        host.Children.Add(Card(paths));

        var adv = new StackPanel();
        var advToggle = Remember("AdvancedToggle", Btn(advancedOpen ? L("高级选项（游戏数据、快捷方式与安装范围）▴", "Advanced options: data, shortcuts, and scope ▴") : L("高级选项（游戏数据、快捷方式与安装范围）▾", "Advanced options: data, shortcuts, and scope ▾"), delegate { advancedOpen = !advancedOpen; pendingFocus = "AdvancedToggle"; Render(); }, Kind.Ghost));
        advToggle.HorizontalAlignment = HorizontalAlignment.Left; advToggle.Padding = new Thickness(0); advToggle.MinHeight = 28; advToggle.MinWidth = 0; advToggle.FontSize = 13; advToggle.Margin = new Thickness(0, 0, 0, 2);
        adv.Children.Add(advToggle);
        if (!advancedOpen) {
            var summary = Txt(AdvancedSummary(), 12.5, false, muted); summary.LineHeight = 20; summary.Margin = new Thickness(0, 6, 0, 0); adv.Children.Add(summary);
        } else {
            var dh = Txt(L("游戏数据", "Game data"), 14, true); dh.Margin = new Thickness(0, 10, 0, 0); adv.Children.Add(dh);
            var dnote = Txt(machine ? L("所有账户安装不为单个账户指定目录。每个 Windows 账户首次启动时使用自己的本机默认位置，卸载时保留。", "All-accounts installations do not use one folder for every account. Each Windows account uses its own local default location on first launch, and it is kept on uninstall.") : L("版本、模组、资源包、存档与日志保存在此目录。浏览选择父目录时，会自动追加 StarpostData 文件夹。", "Versions, mods, resource packs, worlds, and logs are kept in this folder. Browsing to a parent folder appends the StarpostData folder automatically."), 12.5, false, muted);
            dnote.Margin = new Thickness(0, 3, 0, 8); adv.Children.Add(dnote);
            if (!machine) {
                adv.Children.Add(PathRow(dataDir, "DataDirBox", "BrowseData", L("游戏数据位置", "Game data location"), L("浏览游戏数据位置", "Browse game data location"), delegate(string v) { dataDir = v; dataInvalid = false; UpdateInlineErrors(); }, BrowseData));
                dataErrorText = ErrorText("DataError"); adv.Children.Add(dataErrorText);
            }
            adv.Children.Add(Divider());
            adv.Children.Add(Txt(L("快捷方式与关联", "Shortcuts and associations"), 14, true));
            var sh = Txt(L("开始菜单快捷方式始终创建，卸载时由 Windows 安装服务清理。", "A Start menu shortcut is always created and removed by Windows Installer on uninstall."), 12.5, false, muted); sh.Margin = new Thickness(0, 3, 0, 4); adv.Children.Add(sh);
            adv.Children.Add(Check(L("创建桌面快捷方式", "Create a desktop shortcut"), desktop, delegate(bool v) { desktop = v; }, "DesktopCheck"));
            var st = Check(L("开机后自动打开主窗口（默认关闭，不常驻后台）", "Open the main window at sign-in (off by default; no background process)"), startup && !machine, delegate(bool v) { startup = v; }, "StartupCheck"); st.IsEnabled = !machine; adv.Children.Add(st);
            adv.Children.Add(Check(L("关联 .mrpack 整合包（双击时用群星驿站打开预览）", "Associate .mrpack modpacks (double-click opens them in Starpost)"), mrpack, delegate(bool v) { mrpack = v; }, "MrpackCheck"));
            if (machine) { var mh = Txt(L("所有账户安装不会写入当前账户的开机启动项；安装后可在设置中单独启用。", "All-accounts installations do not add a startup entry for the current account; enable it later in Settings."), 12, false, muted); mh.Margin = new Thickness(0, 2, 0, 0); adv.Children.Add(mh); }
            adv.Children.Add(Divider());
            adv.Children.Add(Txt(L("安装范围", "Installation scope"), 14, true));
            var scope = Check(L("为这台电脑上的所有账户安装（需要管理员批准；不写入开机自启动）", "Install for all accounts on this computer (requires administrator approval; no startup entry)"), machine, delegate(bool v) {
                if (v == machine) return;
                machine = v; if (machine) { startup = false; if (installDir == userInstallDir || String.IsNullOrEmpty(installDir)) installDir = machineInstallDir; } else { if (installDir == machineInstallDir) installDir = userInstallDir; }
                pendingFocus = "AllUsersCheck"; Render();
            }, "AllUsersCheck");
            scope.IsEnabled = !existingMachine; scope.Margin = new Thickness(0, 6, 0, 0); adv.Children.Add(scope);
            if (existingMachine) { var eh = Txt(L("已检测到所有账户范围的安装，安装范围保持不变。", "An all-accounts installation was detected. The installation scope stays unchanged."), 12, false, muted); eh.Margin = new Thickness(0, 2, 0, 0); adv.Children.Add(eh); }
        }
        host.Children.Add(Card(adv));

        var lic = new StackPanel();
        var licRow = new StackPanel { Orientation = Orientation.Horizontal };
        var cb = Check(L("我已阅读并同意许可说明", "I have read and accept the license terms"), accepted, delegate(bool v) { accepted = v; if (v) licenseInvalid = false; UpdateInlineErrors(); if (step == Step.Directory) next.IsEnabled = v && !busy; }, "AcceptLicense");
        cb.Margin = new Thickness(0); cb.VerticalAlignment = VerticalAlignment.Center; licRow.Children.Add(cb);
        var licLink = Remember("ToggleLicense", Btn(licenseOpen ? L("收起许可说明 ▴", "Hide license terms ▴") : L("查看许可说明 ▾", "View license terms ▾"), delegate { licenseOpen = !licenseOpen; pendingFocus = "ToggleLicense"; Render(); }, Kind.Ghost));
        licLink.FontSize = 12.5; licLink.MinHeight = 30; licLink.MinWidth = 0; licLink.Padding = new Thickness(8, 0, 8, 0); licLink.Margin = new Thickness(4, 0, 0, 0); licRow.Children.Add(licLink);
        lic.Children.Add(licRow);
        var licError = ErrorText("LicenseError"); licError.Margin = new Thickness(0, 2, 0, 0); lic.Children.Add(licError); licenseErrorText = licError;
        host.Children.Add(lic);
        if (licenseOpen) {
            var lp = new StackPanel(); lp.Children.Add(Txt(L("许可说明", "License terms"), 13.5, true));
            var body = Txt(SetupLanguage.English ? LicenseEn : LicenseZh, 12.5, false, muted); body.LineHeight = 20; body.Margin = new Thickness(0, 6, 0, 0); lp.Children.Add(body);
            var lc = Card(lp, 14); lc.Margin = new Thickness(0, 4, 0, 10); host.Children.Add(lc);
        }
    }

    RadioButton ChoiceCard(string id, string title, string desc, string group, bool isChecked, Action onChecked) {
        var content = new StackPanel(); content.Children.Add(Txt(title, 14.5, true));
        var d = Txt(desc, 12.5, false, muted); d.Margin = new Thickness(0, 3, 0, 0); d.LineHeight = 19; content.Children.Add(d);
        var rb = new RadioButton { GroupName = group, IsChecked = isChecked, Content = content, Foreground = ink, FontSize = 13, Cursor = Cursors.Hand, Focusable = true, FocusVisualStyle = null, Margin = new Thickness(0, 0, 0, 10), HorizontalContentAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(rb, title + L("：", ": ") + desc);
        var td = new ControlTemplate(typeof(RadioButton));
        var bd = new FrameworkElementFactory(typeof(Border)); bd.Name = "bd"; bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(10)); bd.SetValue(Border.BackgroundProperty, new SolidColorBrush(RGB(19, 33, 57))); bd.SetValue(Border.BorderBrushProperty, new SolidColorBrush(RGB(45, 63, 91))); bd.SetValue(Border.BorderThicknessProperty, new Thickness(1)); bd.SetValue(Border.PaddingProperty, new Thickness(16, 13, 16, 13)); bd.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
        var dock = new FrameworkElementFactory(typeof(DockPanel)); dock.SetValue(DockPanel.LastChildFillProperty, true);
        var dotBox = new FrameworkElementFactory(typeof(Border)); dotBox.Name = "dotBox"; dotBox.SetValue(FrameworkElement.WidthProperty, 18.0); dotBox.SetValue(FrameworkElement.HeightProperty, 18.0); dotBox.SetValue(Border.CornerRadiusProperty, new CornerRadius(9)); dotBox.SetValue(Border.BackgroundProperty, new SolidColorBrush(RGB(12, 24, 44))); dotBox.SetValue(Border.BorderBrushProperty, new SolidColorBrush(RGB(93, 120, 152))); dotBox.SetValue(Border.BorderThicknessProperty, new Thickness(1.5)); dotBox.SetValue(DockPanel.DockProperty, Dock.Left); dotBox.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center); dotBox.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 12, 0));
        var dot = new FrameworkElementFactory(typeof(Ellipse)); dot.Name = "dot"; dot.SetValue(FrameworkElement.WidthProperty, 8.0); dot.SetValue(FrameworkElement.HeightProperty, 8.0); dot.SetValue(Shape.FillProperty, new SolidColorBrush(RGB(255, 207, 119))); dot.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed); dot.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center); dot.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        dotBox.AppendChild(dot); dock.AppendChild(dotBox);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter)); cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center); cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, false); dock.AppendChild(cp);
        bd.AppendChild(dock); td.VisualTree = bd;
        var t1 = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        t1.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(RGB(255, 207, 119))) { TargetName = "bd" });
        t1.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(RGB(27, 45, 74))) { TargetName = "bd" });
        t1.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible) { TargetName = "dot" });
        t1.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(RGB(255, 207, 119))) { TargetName = "dotBox" });
        td.Triggers.Add(t1);
        var t2 = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true }; t2.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(RGB(107, 134, 173))) { TargetName = "bd" }); td.Triggers.Add(t2);
        var t3 = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true }; t3.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(RGB(156, 199, 255))) { TargetName = "bd" }); t3.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(2)) { TargetName = "bd" }); td.Triggers.Add(t3);
        var t4 = new Trigger { Property = UIElement.IsEnabledProperty, Value = false }; t4.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42)); td.Triggers.Add(t4);
        rb.Template = td;
        if (onChecked != null) rb.Checked += (s, e) => onChecked();
        return Remember(id, rb);
    }

    void RenderManageChoice() {
        bool up = HasUpdate();
        if (up) AddTitle(L("更新、修复或卸载群星驿站", "Update, repair, or uninstall Starpost"), L("检测到较旧的 " + InstalledVersion() + "。选择要执行的操作，再点「继续」。", "Version " + InstalledVersion() + " is installed. Choose an action, then select Continue."));
        else AddTitle(L("修复或卸载群星驿站", "Repair or uninstall Starpost"), L("检测到本机已安装群星驿站。选择要执行的操作，再点「继续」。", "Starpost is installed on this computer. Choose an action, then select Continue."));
        var p = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(Pill(L("已安装", "Installed")));
        var ver = Txt(L("当前版本  ", "Installed version  ") + InstalledVersion(), 13, true); ver.Margin = new Thickness(10, 0, 0, 0); ver.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(ver);
        p.Children.Add(head);
        var loc = Txt(L("安装位置  ", "Install location  ") + installDir, 12.5, false, muted); loc.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(loc);
        host.Children.Add(Card(p, 14));
        host.Children.Add(ChoiceCard("ChoiceRepair", up ? L("更新到 " + BuildInfo.Version, "Update to " + BuildInfo.Version) : L("修复安装", "Repair installation"), up ? L("将程序更新到 " + BuildInfo.Version + "，保留游戏存档、版本与个人设置。", "Update the program to " + BuildInfo.Version + " and keep worlds, versions, and personal settings.") : L("重新写入程序文件并恢复缺失的安装内容，保留游戏存档与个人设置。", "Rewrite program files and restore missing installation content while keeping worlds and personal settings."), "manageAction", manageChoice == "repair", delegate { manageChoice = "repair"; if (step == Step.ManageChoice) { next.IsEnabled = true; statusLine.Text = ""; } }));
        host.Children.Add(ChoiceCard("ChoiceUninstall", L("卸载程序", "Uninstall Starpost"), L("移除程序文件与快捷方式，保留游戏存档、版本与个人设置。", "Remove program files and shortcuts while keeping worlds, versions, and personal settings."), "manageAction", manageChoice == "uninstall", delegate { manageChoice = "uninstall"; if (step == Step.ManageChoice) { next.IsEnabled = true; statusLine.Text = ""; } }));
    }

    StackPanel KeyValue(string label, string value) {
        var s = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
        s.Children.Add(Txt(label, 12, false, muted));
        var v = Txt(value, 13.5, true); v.Margin = new Thickness(0, 2, 0, 0); v.LineHeight = 20; s.Children.Add(v); return s;
    }

    void RenderManageConfirm() {
        bool un = manageChoice == "uninstall"; bool up = !un && HasUpdate();
        if (un) AddTitle(L("确认卸载", "Confirm uninstall"), L("确认要移除的程序。此操作不会删除游戏数据。", "Confirm the program to remove. Game data is not deleted."));
        else if (up) AddTitle(L("确认更新到 " + BuildInfo.Version, "Confirm update to " + BuildInfo.Version), L("确认要更新的程序。更新后游戏数据会保留。", "Confirm the program to update. Game data is kept after updating."));
        else AddTitle(L("确认修复安装", "Confirm repair"), L("确认要修复的安装。游戏数据会保留。", "Confirm the installation to repair. Game data is kept."));
        var p = new StackPanel();
        p.Children.Add(KeyValue(L("操作", "Action"), un ? L("卸载程序（保留游戏数据）", "Uninstall Starpost (keep game data)") : (up ? L("更新到 " + BuildInfo.Version + "（保留游戏数据）", "Update to " + BuildInfo.Version + " (keep game data)") : L("修复安装（保留游戏数据）", "Repair installation (keep game data)"))));
        p.Children.Add(KeyValue(L("当前版本", "Installed version"), InstalledVersion()));
        var loc = KeyValue(L("安装位置", "Install location"), installDir); loc.Margin = new Thickness(0); p.Children.Add(loc);
        host.Children.Add(Card(p));
        var info = new StackPanel();
        if (un) {
            info.Children.Add(Txt(L("卸载后会发生什么", "What uninstalling does"), 14, true, dangerHead));
            var t = Txt(L("• 移除程序文件、开始菜单快捷方式及由安装程序创建的其他快捷方式。\n• 不会删除游戏存档、版本、模组与个人设置。\n• 点击「确认卸载」后才会开始卸载。", "• Removes program files, the Start menu shortcut, and other shortcuts created by Setup.\n• Keeps worlds, versions, mods, and personal settings.\n• Nothing is removed until Uninstall is selected."), 13, false, muted); t.LineHeight = 22; t.Margin = new Thickness(0, 5, 0, 0); info.Children.Add(t);
        } else {
            info.Children.Add(Txt(up ? L("更新会做什么", "What updating does") : L("修复会做什么", "What repairing does"), 14, true));
            var t = Txt(up ? L("• 安装 " + BuildInfo.Version + " 程序文件并更新安装信息。\n• 游戏存档、版本、模组与个人设置保留。\n• 点击「确认更新」后才会开始更新。", "• Installs " + BuildInfo.Version + " program files and updates installation records.\n• Keeps worlds, versions, mods, and personal settings.\n• Nothing changes until Update is selected.") : L("• 重新写入程序文件，并恢复缺失的安装内容。\n• 游戏存档、版本、模组与个人设置保留。\n• 点击「确认修复」后才会开始修复。", "• Rewrites program files and restores missing installation content.\n• Keeps worlds, versions, mods, and personal settings.\n• Nothing changes until Repair is selected."), 13, false, muted); t.LineHeight = 22; t.Margin = new Thickness(0, 5, 0, 0); info.Children.Add(t);
        }
        if (existingMachine) { var mh = Txt(L("此安装位于所有账户范围，Windows 可能请求管理员批准。", "This is an all-accounts installation. Windows may request administrator approval."), 12.5, false, subtle); mh.Margin = new Thickness(0, 8, 0, 0); info.Children.Add(mh); }
        var card = new Border { Background = un ? dangerBg : surface, BorderBrush = un ? dangerLine : line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 12), Child = info };
        host.Children.Add(card);
    }

    void RenderProgress() {
        if (uninstallMode) AddTitle(L("正在卸载群星驿站", "Uninstalling Starpost"), L("正在移除程序文件与快捷方式，游戏数据会保留。", "Removing program files and shortcuts while keeping game data."));
        else if (repairUpgrade) AddTitle(L("正在更新群星驿站", "Updating Starpost"), L("Windows 安装服务正在处理文件与快捷方式，完成前请不要关闭此窗口。", "Windows Installer is processing files and shortcuts. Do not close this window before it finishes."));
        else if (repairMode) AddTitle(L("正在修复群星驿站", "Repairing Starpost"), L("Windows 安装服务正在处理文件与快捷方式，完成前请不要关闭此窗口。", "Windows Installer is processing files and shortcuts. Do not close this window before it finishes."));
        else AddTitle(L("正在安装群星驿站", "Installing Starpost"), L("Windows 安装服务正在处理文件与快捷方式，完成前请不要关闭此窗口。", "Windows Installer is processing files and shortcuts. Do not close this window before it finishes."));
        var p = new StackPanel();
        stageCounter = Txt("", 12, true, accent); AutomationProperties.SetAutomationId(stageCounter, "StageCounter"); p.Children.Add(stageCounter);
        stageTitle = Txt("", 15, true); stageTitle.Margin = new Thickness(0, 4, 0, 0); AutomationProperties.SetAutomationId(stageTitle, "StageTitle"); p.Children.Add(stageTitle);
        stageDetail = Txt("", 12.5, false, muted); stageDetail.Margin = new Thickness(0, 4, 0, 14); stageDetail.LineHeight = 19; AutomationProperties.SetAutomationId(stageDetail, "StageDetail"); p.Children.Add(stageDetail);
        var pb = new ProgressBar { Height = 6, IsIndeterminate = true, Foreground = accent, Background = Frozen(27, 47, 79), BorderThickness = new Thickness(0) };
        AutomationProperties.SetAutomationId(pb, "InstallProgress"); AutomationProperties.SetName(pb, L("安装进度（不确定进度）", "Setup progress (indeterminate)")); p.Children.Add(pb);
        host.Children.Add(Card(p));
        UpdateProgressStage();

        var lp = new StackPanel(); lp.Children.Add(Txt(L("安装日志（只读）", "Setup log (read-only)"), 13.5, true));
        var lh = Txt(L("详细过程写入以下日志文件。遇到问题时请先查看此日志。", "Details are written to this log file. Review it first if something goes wrong."), 12, false, muted); lh.Margin = new Thickness(0, 3, 0, 8); lp.Children.Add(lh);
        logPathBox = BaseInput(logPath ?? "", true); logPathBox.TextWrapping = TextWrapping.Wrap; logPathBox.AcceptsReturn = true; logPathBox.MaxLines = 3; logPathBox.FontSize = 12.5; logPathBox.Focusable = true; logPathBox.IsTabStop = true; logPathBox.MinHeight = 36;
        AutomationProperties.SetName(logPathBox, L("安装日志路径", "Setup log path")); Remember("LogPathBox", logPathBox); lp.Children.Add(logPathBox);
        host.Children.Add(Card(lp));
        var open = Remember("OpenLogButton", Btn(L("打开日志所在文件夹", "Open log folder"), OpenLog, Kind.Secondary)); open.HorizontalAlignment = HorizontalAlignment.Left; open.MinWidth = 0; host.Children.Add(open);
    }

    void UpdateProgressStage() {
        if (stageTitle == null || stageDetail == null) return;
        if (stagePhase == 0) {
            stageTitle.Text = uninstallMode ? L("正在准备卸载…", "Preparing to uninstall…") : repairUpgrade ? L("正在准备更新…", "Preparing to update…") : repairMode ? L("正在准备修复…", "Preparing to repair…") : L("正在准备安装…", "Preparing to install…");
            stageDetail.Text = L("正在解压安装包资源并检查本机环境。", "Extracting the installer payload and checking the local environment.");
        } else {
            stageTitle.Text = uninstallMode ? L("正在卸载，请稍候…", "Uninstalling. Please wait…") : repairUpgrade ? L("正在更新，请稍候…", "Updating. Please wait…") : repairMode ? L("正在修复，请稍候…", "Repairing. Please wait…") : L("正在安装，请稍候…", "Installing. Please wait…");
            stageDetail.Text = L("Windows 安装服务正在处理文件与快捷方式，完成前请不要关闭此窗口。", "Windows Installer is processing files and shortcuts. Do not close this window before it finishes.");
        }
        if (stageCounter != null) stageCounter.Text = stagePhase == 0 ? L("阶段 1 / 2 · 准备", "Phase 1 of 2 · Preparing") : L("阶段 2 / 2 · Windows 安装服务处理中", "Phase 2 of 2 · Windows Installer running");
    }

    string OperationName() { return uninstallMode ? L("卸载", "Uninstall") : repairUpgrade ? L("更新", "Update") : repairMode ? L("修复", "Repair") : L("安装", "Install"); }

    string FailureSummary() {
        if (errorDetail == MissingPayload) return L("内嵌安装包资源缺失，请重新获取完整的安装程序。", "The embedded installer payload is missing. Obtain a complete copy of Setup and try again.");
        if (exitCode == 1602) return L("操作已取消，Windows 安装服务未完成更改。", "The operation was cancelled and Windows Installer made no further changes.");
        if (exitCode == 1223) return L("管理员批准已取消，安装未开始。", "Administrator approval was cancelled and setup did not start.");
        if (exitCode == -1) return L("无法启动 Windows 安装服务。", "Windows Installer could not be started.") + (String.IsNullOrEmpty(errorDetail) ? "" : " " + errorDetail);
        if (exitCode > 0) return L("Windows 安装服务返回代码 " + exitCode + "。请查看日志，或重试。", "Windows Installer returned code " + exitCode + ". Check the log or try again.");
        return String.IsNullOrEmpty(errorDetail) ? L("Windows 安装服务未能完成操作，请查看安装日志了解详情。", "Windows Installer did not complete the operation. See the log for details.") : errorDetail;
    }

    void RenderDone() {
        bool ok = exitCode == 0;
        string head = uninstallMode ? (ok ? L("卸载完成", "Uninstall complete") : L("卸载未完成", "Uninstall did not complete")) : repairUpgrade ? (ok ? L("更新完成", "Update complete") : L("更新未完成", "Update did not complete")) : repairMode ? (ok ? L("修复完成", "Repair complete") : L("修复未完成", "Repair did not complete")) : (ok ? L("安装完成", "Installation complete") : L("安装未完成", "Installation did not complete"));
        host.Children.Add(Txt(head, 24, true, ok ? good : bad));
        var intro = Txt(ok ? L("以下为本次操作的结果与位置。", "Here is the outcome and location for this operation.") : L("操作没有完成。请查看摘要，并按需打开日志排查。", "The operation did not finish. Review the summary and open the log if needed."), 13, false, muted);
        intro.Margin = new Thickness(0, 6, 0, 14); host.Children.Add(intro);

        if (ok) {
            string resultLine, programLine, dataLine, nextLine;
            if (uninstallMode) {
                resultLine = L("群星驿站已从本机移除。", "Starpost was removed from this computer.");
                programLine = L("已移除：", "Removed from: ") + installDir;
                dataLine = (machine ? L("各账户默认目录", "each account's default folder") : dataDir) + L("（保留在原位置）", " (kept in place)");
                nextLine = L("可随时重新运行安装程序再次安装。", "Run Setup again at any time to reinstall.");
            } else if (repairUpgrade) {
                resultLine = L("程序已更新到 " + BuildInfo.Version + "。", "Starpost was updated to " + BuildInfo.Version + ".");
                programLine = installDir; dataLine = machine ? L("各账户默认目录", "each account's default folder") : dataDir;
                nextLine = L("原有版本、存档与个人设置保持不变，可继续使用群星驿站。", "Existing versions, worlds, and personal settings were kept. You can continue using Starpost.");
            } else if (repairMode) {
                resultLine = L("程序文件与安装信息已恢复。", "Program files and installation records were restored.");
                programLine = installDir; dataLine = machine ? L("各账户默认目录", "each account's default folder") : dataDir;
                nextLine = L("可继续使用群星驿站；原有版本、存档与个人设置保持不变。", "You can continue using Starpost. Existing versions, worlds, and personal settings were kept.");
            } else {
                resultLine = L("群星驿站 " + BuildInfo.Version + " 已安装。", "Starpost " + BuildInfo.Version + " was installed.");
                programLine = installDir; dataLine = machine ? L("各账户默认目录", "each account's default folder") : dataDir;
                nextLine = L("启动后可在首页新建版本，或到「下载」获取整合包与模组。", "After launch, create a version on Home or get modpacks and mods from Downloads.");
            }
            var sum = new StackPanel(); sum.Children.Add(Txt(L("结果摘要", "Result"), 14, true));
            var sp = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            sp.Children.Add(KeyValue(L("结果", "Outcome"), resultLine));
            sp.Children.Add(KeyValue(L("程序位置", "Program location"), programLine));
            sp.Children.Add(KeyValue(L("数据位置", "Data location"), dataLine));
            var nk = KeyValue(L("下一步", "Next step"), nextLine); nk.Margin = new Thickness(0); sp.Children.Add(nk);
            sum.Children.Add(sp);
            host.Children.Add(Card(sum));
        } else {
            var fail = new Border { Background = dangerBg, BorderBrush = dangerLine, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 12) };
            var fp = new StackPanel(); fp.Children.Add(Txt(L("失败摘要", "Failure summary"), 14, true, dangerHead));
            var frows = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
            frows.Children.Add(KeyValue(L("操作", "Operation"), OperationName()));
            frows.Children.Add(KeyValue(L("原因", "Reason"), FailureSummary()));
            frows.Children.Add(KeyValue(L("退出代码", "Exit code"), exitCode >= 0 ? exitCode.ToString(CultureInfo.InvariantCulture) : L("未能启动", "not started")));
            var last = KeyValue(L("下一步", "Next step"), L("请查看下方日志后重试；如仍失败，请保留日志文件。", "Check the log below and try again. If it still fails, keep the log file.")); last.Margin = new Thickness(0); frows.Children.Add(last);
            fp.Children.Add(frows); fail.Child = fp; host.Children.Add(fail);
        }
        if (rebootRequired) { var r = Txt(L("更改已生效，重启 Windows 后可完成收尾。", "Changes are in place. Restart Windows to finish the remaining steps."), 13, false, accent); r.Margin = new Thickness(0, 0, 0, 10); host.Children.Add(r); }
        if (ok && !uninstallMode) {
            var plan = new StackPanel();
            var open = Check(L("完成后打开群星驿站", "Open Starpost when finished"), !finishClose, delegate(bool v) { finishClose = !v; }, "OpenAfterCheck");
            open.Margin = new Thickness(0); plan.Children.Add(open);
            var hint = Txt(L("关闭向导后将启动已安装的程序。", "Closing this wizard launches the installed program."), 12, false, muted); hint.Margin = new Thickness(0, 4, 0, 0); plan.Children.Add(hint);
            var pc = Card(plan, 14); host.Children.Add(pc);
        }
        var logPanel = new StackPanel(); logPanel.Children.Add(Txt(L("安装日志", "Setup log"), 13, true));
        var lp = Txt(String.IsNullOrEmpty(logPath) ? L("（未生成日志）", "(no log file)") : logPath, 12, false, muted); lp.Margin = new Thickness(0, 4, 0, 8); lp.LineHeight = 18; logPanel.Children.Add(lp);
        var openLog = Remember("OpenLogButton", Btn(ok ? L("查看安装日志", "View setup log") : L("打开日志所在位置", "Open log location"), OpenLog, Kind.Secondary)); openLog.MinWidth = 0; openLog.HorizontalAlignment = HorizontalAlignment.Left; logPanel.Children.Add(openLog);
        var lc = Card(logPanel, 14); host.Children.Add(lc);
    }

    void OpenLog() {
        try {
            if (String.IsNullOrEmpty(logPath)) return;
            if (File.Exists(logPath)) Process.Start("explorer.exe", "/select,\"" + logPath + "\"");
            else { string dir = IOPath.GetDirectoryName(logPath); if (!String.IsNullOrEmpty(dir) && Directory.Exists(dir)) Process.Start("explorer.exe", "\"" + dir + "\""); }
        } catch { }
    }
    void Finish() { if (exitCode == 0 && !uninstallMode && !finishClose && Installed()) { try { string dir = installDir; var exe = IOPath.Combine(dir, "Starpost.exe"); if (File.Exists(exe)) Process.Start(exe); } catch { } } Close(); }

    string ResourceFile() {
        string dir = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Starpost\\InstallerCache");
        Directory.CreateDirectory(dir);
        string path = IOPath.Combine(dir, "StarpostSetup-" + ProductCode.Trim('{', '}') + ".msi");
        string tmp = path + ".tmp";
        using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("StarpostInstaller.msi")) {
            if (s == null) throw new InvalidOperationException(MissingPayload);
            using (var f = File.Create(tmp)) s.CopyTo(f);
        }
        File.Copy(tmp, path, true); try { File.Delete(tmp); } catch { } return path;
    }
    string ProductCode { get { return BuildInfo.ProductCode; } }

    // Command-line contracts consumed by BuildMsi.ps1 and the MSI property table.
    internal string InstallExtra(bool repair) {
        bool same = String.Equals(InstalledVersion(), BuildInfo.Version, StringComparison.OrdinalIgnoreCase);
        string extra = (repair && same ? " REINSTALL=ALL REINSTALLMODE=amus" : "") + " INSTALLDIR=\"" + installDir.TrimEnd('\\') + "\" OPT_DESKTOP=" + (desktop ? "1" : "0") + " OPT_STARTUP=" + ((startup && !machine) ? "1" : "0") + " OPT_MRPACK=" + (mrpack ? "1" : "0");
        if (!machine) extra += " DATADIR=\"" + dataDir.TrimEnd('\\') + "\"";
        if (machine) extra += " ALLUSERS=1 MSIINSTALLPERUSER=0";
        return extra;
    }
    internal string MsiCommandLine(bool uninstall, string target, string msi, string extra, string logFile) {
        string args = uninstall ? "/x \"" + target + "\" /qn /norestart" : "/i \"" + msi + "\" /qn /norestart" + extra;
        return args + " /L*v \"" + logFile + "\"";
    }

    void TryStartInstall() {
        installInvalid = !ValidDir(installDir);
        dataInvalid = !machine && !ValidDir(dataDir);
        licenseInvalid = !accepted;
        if (dataInvalid && !advancedOpen) { advancedOpen = true; pendingFocus = "DataDirBox"; Render(); }
        else UpdateInlineErrors();
        if (installInvalid) FocusField("InstallDirBox");
        else if (dataInvalid) FocusField("DataDirBox");
        else if (licenseInvalid) FocusField("AcceptLicense");
        if (!installInvalid && !dataInvalid && !licenseInvalid) StartInstall(false);
    }

    void StartInstall(bool repair) {
        if (!repair && !accepted) { licenseInvalid = true; UpdateInlineErrors(); return; }
        if (!repair && (!ValidDir(installDir) || (!machine && !ValidDir(dataDir)))) { installInvalid = !ValidDir(installDir); dataInvalid = !machine && !ValidDir(dataDir); UpdateInlineErrors(); return; }
        string extra = InstallExtra(repair);
        repairMode = repair; repairUpgrade = (repair && !String.Equals(InstalledVersion(), BuildInfo.Version, StringComparison.OrdinalIgnoreCase)); uninstallMode = false; rebootRequired = false; finishClose = false; exitCode = 0;
        Run(false, extra);
    }
    void StartUninstall() { uninstallMode = true; repairMode = false; rebootRequired = false; finishClose = true; exitCode = 0; Run(true, ""); }

    async void Run(bool uninstall, string extra) {
        busy = true; errorDetail = ""; logPath = IOPath.Combine(IOPath.GetTempPath(), "StarpostSetup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
        stagePhase = 0; step = Step.Progress; Render();
        try {
            msiPath = ResourceFile(); stagePhase = 1; UpdateProgressStage();
            string target = uninstall ? InstalledProductCode() : ProductCode;
            string args = MsiCommandLine(uninstall, target, msiPath, extra, logPath);
            bool elevate = machine || existingMachine;
            exitCode = await Task.Run(() => { var psi = new ProcessStartInfo("msiexec.exe", args); if (elevate) { psi.UseShellExecute = true; psi.Verb = "runas"; } else { psi.UseShellExecute = false; psi.CreateNoWindow = true; } using (var p = Process.Start(psi)) { p.WaitForExit(); return p.ExitCode; } });
            if (exitCode == 3010) rebootRequired = true;
            if (exitCode == 0 || exitCode == 3010) exitCode = 0;
        } catch (Exception ex) { exitCode = -1; errorDetail = (ex is InvalidOperationException && ex.Message == MissingPayload) ? MissingPayload : ex.Message; }
        finally { try { if (uninstall && exitCode == 0 && !String.IsNullOrEmpty(msiPath) && File.Exists(msiPath)) File.Delete(msiPath); } catch { } busy = false; step = Step.Done; pendingFocus = "FooterPrimary"; Render(); }
    }
}
public static class Program {
    [STAThread] public static int Main() {
        SetupLanguage.Load();
        var app = new Application();
        app.DispatcherUnhandledException += (s, e) => { MessageBox.Show(e.Exception.Message, SetupLanguage.English ? "Starpost Setup" : "群星驿站安装向导"); e.Handled = true; };
        return app.Run(new SetupWindow());
    }
}
}
