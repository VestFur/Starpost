using System;
using System.Collections.Generic;
using System.Diagnostics;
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
public sealed class SetupWindow : Window {
    // Wizard states: fresh install has only Directory -> Progress -> Done.
    // Existing install has ManageChoice -> ManageConfirm -> Progress -> Done.
    enum Step { Directory, Progress, Done, ManageChoice, ManageConfirm }
    enum Kind { Primary, Secondary, Ghost, Danger }

    const string LicenseText = "Starpost 群星驿站\n\n1. 本程序用于下载、配置与启动 Minecraft Java 版版本，并连接经服主提供的服务器。\n2. Minecraft 游戏本体、模组、资源包及其商标归各自权利人所有。请遵守对应的许可与使用规则。\n3. 请勿使用本程序破坏服务器秩序、绕开正版验证或分发未获授权的文件。\n4. 程序按现状提供，存档与配置建议定期自行备份。\n5. 下载与安装过程中，第三方网站按其自身条款提供内容。";

    // Keeps the normal-wizard layout: fixed header, one body ScrollViewer, fixed footer.
    readonly StackPanel host = new StackPanel();
    readonly StackPanel buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
    readonly Dictionary<string, Control> named = new Dictionary<string, Control>();
    Button back, next, cancel;
    TextBlock statusLine, stageTitle, stageDetail;
    TextBox logPathBox;
    Step step;
    Kind nextKind = Kind.Primary;
    string pendingFocus;
    bool busy, accepted, repairMode, uninstallMode, rebootRequired, finishClose, repairUpgrade;
    bool existingInstall, existingMachine;
    bool desktop, startup, mrpack, machine;
    bool advancedOpen, licenseOpen;
    string manageChoice = "";
    int stagePhase, exitCode;
    string installDir, msiPath, logPath, errorText = "";
    string dataDir = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StarpostLocalFiles330");
    readonly string userInstallDir = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\Starpost-Local-3.4.0");
    readonly string machineInstallDir = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Starpost");

    static readonly Color InkColor = Color.FromArgb(255, 243, 246, 252);
    readonly SolidColorBrush ink = Frozen(243, 246, 252), muted = Frozen(180, 196, 218), subtle = Frozen(142, 163, 192);
    readonly SolidColorBrush accent = Frozen(255, 207, 119), accentInk = Frozen(43, 32, 18);
    readonly SolidColorBrush surface = Frozen(19, 33, 57), line = Frozen(45, 63, 91), field = Frozen(12, 24, 44);
    readonly SolidColorBrush warn = Frozen(255, 180, 130);

    static SolidColorBrush Frozen(byte r, byte g, byte b) { var b2 = new SolidColorBrush(Color.FromArgb(255, r, g, b)); b2.Freeze(); return b2; }
    static Color RGB(byte r, byte g, byte b) { return Color.FromArgb(255, r, g, b); }
    static SolidColorBrush BrushOf(Color c) { var b = new SolidColorBrush(c); return b; }

    public SetupWindow() {
        Title = "群星驿站 · 安装向导"; Width = 820; Height = 620; MinWidth = 740; MinHeight = 540;
        ResizeMode = ResizeMode.CanResizeWithGrip; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Frozen(9, 15, 31); Foreground = ink; FontFamily = new FontFamily("Microsoft YaHei UI");
        UseLayoutRounding = true; SnapsToDevicePixels = true;
        var iconSource = LoadIconSource(32); if (iconSource != null) Icon = iconSource;
        AutomationProperties.SetAutomationId(this, "StarpostSetupWindow");

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(68) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(64) });
        root.Children.Add(BuildHeader());

        var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false, Content = new Border { Padding = new Thickness(30, 22, 30, 24), Child = host } };
        AutomationProperties.SetAutomationId(scroll, "BodyScroll");
        Grid.SetRow(scroll, 1); root.Children.Add(scroll);

        var footer = new Border { Background = Frozen(13, 23, 43), BorderBrush = Frozen(42, 60, 90), BorderThickness = new Thickness(0, 1, 0, 0) };
        Grid.SetRow(footer, 2); root.Children.Add(footer);
        var bottom = new Grid { Margin = new Thickness(30, 0, 30, 0) };
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bottom.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.Child = bottom;
        statusLine = Txt("", 12.5, false, muted); statusLine.VerticalAlignment = VerticalAlignment.Center; statusLine.Margin = new Thickness(0, 0, 16, 0); statusLine.TextTrimming = TextTrimming.CharacterEllipsis; statusLine.TextWrapping = TextWrapping.NoWrap; bottom.Children.Add(statusLine);
        buttons.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(buttons, 1); bottom.Children.Add(buttons);
        back = Btn("上一步", GoBack, Kind.Secondary); back.Margin = new Thickness(0, 0, 8, 0); back.MinWidth = 92;
        next = Btn("下一步", Advance, Kind.Primary); next.Margin = new Thickness(0, 0, 8, 0); next.MinWidth = 112;
        cancel = Btn("取消", CancelClick, Kind.Ghost); cancel.MinWidth = 84; cancel.IsCancel = true;
        buttons.Children.Add(back); buttons.Children.Add(next); buttons.Children.Add(cancel);
        Content = root;
        Closing += (s, e) => { if (busy) e.Cancel = true; };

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
        Loaded += (s, e) => { Control c; if (named.TryGetValue("InstallDirBox", out c) && c.IsVisible && c.IsEnabled) c.Focus(); };
    }

    Border BuildHeader() {
        var b = new Border { BorderBrush = Frozen(46, 66, 99), BorderThickness = new Thickness(0, 0, 0, 1) };
        b.Background = new LinearGradientBrush(Color.FromArgb(255, 19, 35, 63), Color.FromArgb(255, 13, 25, 48), 20);
        var g = new Grid { Margin = new Thickness(28, 0, 28, 0) };
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var logo = new Border { Width = 36, Height = 36, VerticalAlignment = VerticalAlignment.Center };
        var headerIcon = LoadIconSource(64);
        if (headerIcon != null) logo.Child = new Image { Source = headerIcon, Width = 34, Height = 34, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        else logo.Child = StarMark(22);
        g.Children.Add(logo);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        titles.Children.Add(Txt("群星驿站", 18, true));
        var sub = Txt("安装向导", 11.5, false, muted); sub.Margin = new Thickness(0, 1, 0, 0); titles.Children.Add(sub);
        Grid.SetColumn(titles, 1); g.Children.Add(titles);
        var badge = new Border { VerticalAlignment = VerticalAlignment.Center, Background = Frozen(27, 44, 73), BorderBrush = Frozen(64, 86, 120), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(11, 4, 11, 4) };
        badge.Child = Txt("版本 " + BuildInfo.Version, 12, true, accent);
        Grid.SetColumn(badge, 2); g.Children.Add(badge);
        b.Child = g; return b;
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

    static bool IsOne(object v) { if (v is int) return (int)v == 1; if (v is string) return (string)v == "1"; return false; }
    TextBlock Txt(string text, double size, bool bold = false, Brush fg = null) { return new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, Foreground = fg ?? ink, TextWrapping = TextWrapping.Wrap }; }
    Border Card(UIElement child, double pad = 16) { return new Border { Background = surface, BorderBrush = line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(pad), Margin = new Thickness(0, 0, 0, 12), Child = child }; }
    Border Divider() { return new Border { Height = 1, Background = line, Margin = new Thickness(0, 12, 0, 12) }; }
    Border Pill(string text) { return new Border { Background = Frozen(20, 57, 57), BorderBrush = Frozen(60, 126, 111), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 2, 9, 2), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = Txt(text, 11.5, true, Frozen(114, 224, 181)) }; }

    T Remember<T>(string id, T control) where T : Control {
        if (!String.IsNullOrEmpty(id)) { AutomationProperties.SetAutomationId(control, id); named[id] = control; }
        return control;
    }

    Button Btn(string text, Action click, Kind kind = Kind.Secondary) {
        var b = new Button { Content = text, FontSize = 13.5, MinHeight = 36, MinWidth = 86, Padding = new Thickness(16, 0, 16, 0), Cursor = Cursors.Hand, SnapsToDevicePixels = true, Focusable = true, VerticalContentAlignment = VerticalAlignment.Center };
        ApplyKind(b, kind);
        b.Click += (s, e) => click();
        return b;
    }

    // One visual language for footer and body buttons: solid primary, outline secondary, text ghost, solid red danger.
    // Hover, pressed, disabled and keyboard focus are all distinct.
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
        var t3 = new Trigger { Property = UIElement.IsEnabledProperty, Value = false }; t3.Setters.Add(new Setter(UIElement.OpacityProperty, 0.36)); td.Triggers.Add(t3);
        var t4 = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true }; t4.Setters.Add(new Setter(Border.BorderBrushProperty, Frozen(156, 199, 255)) { TargetName = "bd" }); td.Triggers.Add(t4);
        b.Template = td;
    }

    ControlTemplate BuildCheckTemplate() {
        var td = new ControlTemplate(typeof(CheckBox));
        var sp = new FrameworkElementFactory(typeof(StackPanel)); sp.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal); sp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        var box = new FrameworkElementFactory(typeof(Border)); box.Name = "box"; box.SetValue(FrameworkElement.WidthProperty, 17.0); box.SetValue(FrameworkElement.HeightProperty, 17.0); box.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center); box.SetValue(Border.CornerRadiusProperty, new CornerRadius(3.5)); box.SetValue(Border.BackgroundProperty, new SolidColorBrush(RGB(12, 24, 44))); box.SetValue(Border.BorderBrushProperty, new SolidColorBrush(RGB(99, 128, 159))); box.SetValue(Border.BorderThicknessProperty, new Thickness(1.5)); box.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
        var tick = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path)); tick.Name = "tick"; tick.SetValue(System.Windows.Shapes.Path.DataProperty, Geometry.Parse("M 3.5,8.5 L 6.8,11.8 L 12.5,4.8")); tick.SetValue(System.Windows.Shapes.Path.StrokeProperty, new SolidColorBrush(RGB(43, 32, 18))); tick.SetValue(System.Windows.Shapes.Path.StrokeThicknessProperty, 2.0); tick.SetValue(System.Windows.Shapes.Path.StrokeStartLineCapProperty, PenLineCap.Round); tick.SetValue(System.Windows.Shapes.Path.StrokeEndLineCapProperty, PenLineCap.Round); tick.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed); tick.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center); tick.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        box.AppendChild(tick); sp.AppendChild(box);
        var cp = new FrameworkElementFactory(typeof(ContentPresenter)); cp.SetValue(FrameworkElement.MarginProperty, new Thickness(8, 0, 0, 0)); cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center); cp.SetValue(ContentPresenter.RecognizesAccessKeyProperty, true); sp.AppendChild(cp);
        td.VisualTree = sp;
        var t1 = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true }; t1.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible) { TargetName = "tick" }); t1.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(RGB(255, 207, 119))) { TargetName = "box" }); t1.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(RGB(255, 207, 119))) { TargetName = "box" }); td.Triggers.Add(t1);
        var t2 = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true }; t2.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(RGB(143, 176, 216))) { TargetName = "box" }); td.Triggers.Add(t2);
        var t3 = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true }; t3.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(RGB(156, 199, 255))) { TargetName = "box" }); td.Triggers.Add(t3);
        var t4 = new Trigger { Property = UIElement.IsEnabledProperty, Value = false }; t4.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42)); td.Triggers.Add(t4);
        return td;
    }

    CheckBox Check(string text, bool value, Action<bool> changed, string id = null) {
        var c = new CheckBox { Content = text, IsChecked = value, Foreground = ink, FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand, Focusable = true, Margin = new Thickness(0, 4, 0, 4) };
        c.Template = BuildCheckTemplate();
        c.Checked += (s, e) => { if (changed != null) changed(true); };
        c.Unchecked += (s, e) => { if (changed != null) changed(false); };
        return Remember(id, c);
    }

    TextBox Input(string value, bool readOnly = false, double height = 36) {
        return new TextBox { Text = value ?? "", MaxLength = 1000, FontSize = 13.5, Height = height, VerticalContentAlignment = VerticalAlignment.Center, Background = field, Foreground = ink, CaretBrush = ink, BorderBrush = Frozen(65, 88, 122), BorderThickness = new Thickness(1), Padding = new Thickness(10, 3, 10, 3), IsReadOnly = readOnly, IsReadOnlyCaretVisible = false };
    }

    StackPanel PathRow(string value, string boxId, string browseId, Action<string> change, Action browse) {
        var row = new StackPanel(); var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var box = Remember(boxId, Input(value));
        box.TextChanged += (s, e) => { if (!box.IsReadOnly) change(box.Text); };
        g.Children.Add(box);
        var bb = Remember(browseId, Btn("浏览…", browse, Kind.Secondary)); bb.Margin = new Thickness(8, 0, 0, 0); bb.MinWidth = 84; Grid.SetColumn(bb, 1); g.Children.Add(bb);
        row.Children.Add(g); return row;
    }

    string Suggested(string picked, string own) { try { var full = IOPath.GetFullPath(picked); var trimmed = full.TrimEnd('\\'); var leaf = IOPath.GetFileName(trimmed); if (String.IsNullOrEmpty(leaf)) return IOPath.Combine(full, own); if (String.Equals(leaf, own, StringComparison.OrdinalIgnoreCase)) return trimmed; return IOPath.Combine(trimmed, own); } catch { return picked; } }
    string PickFolder(string start) { using (var d = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = Directory.Exists(start) ? start : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), ShowNewFolderButton = true, Description = "选择目录" }) { return d.ShowDialog() == System.Windows.Forms.DialogResult.OK ? d.SelectedPath : null; } }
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

    void GoBack() {
        if (busy) return;
        if (step == Step.ManageConfirm) { step = Step.ManageChoice; pendingFocus = manageChoice == "uninstall" ? "ChoiceUninstall" : "ChoiceRepair"; Render(); }
    }

    void CancelClick() {
        if (busy) return;
        if (step == Step.ManageConfirm) { if (MessageBox.Show(this, "确定要退出安装向导吗？", "取消", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return; }
        Close();
    }

    void Advance() {
        if (busy) return;
        if (step == Step.Directory) { TryStartInstall(); return; }
        if (step == Step.ManageChoice) { if (manageChoice.Length == 0) return; step = Step.ManageConfirm; pendingFocus = manageChoice == "uninstall" ? "FooterBack" : "FooterPrimary"; Render(); return; }
        if (step == Step.ManageConfirm) { if (manageChoice == "uninstall") StartUninstall(); else StartInstall(true); return; }
        if (step == Step.Done) Finish();
    }

    void TryStartInstall() {
        if (!accepted) { statusLine.Text = "请先阅读并同意许可说明。"; return; }
        if (!ValidDir(installDir)) { statusLine.Text = "安装位置需是固定盘上的绝对路径，且不能是盘符根目录。"; FocusField("InstallDirBox"); return; }
        if (!machine && !ValidDir(dataDir)) { statusLine.Text = "数据位置需是固定盘上的绝对路径，且不能是盘符根目录。"; FocusField("DataDirBox"); return; }
        StartInstall(false);
    }

    void Render() {
        host.Children.Clear(); named.Clear(); statusLine.Text = "";
        stageTitle = null; stageDetail = null; logPathBox = null;
        named["FooterBack"] = back; named["FooterPrimary"] = next; named["FooterCancel"] = cancel;
        back.Visibility = Visibility.Visible; cancel.Visibility = Visibility.Visible; next.Visibility = Visibility.Visible;
        back.Content = "上一步"; back.IsEnabled = false; next.IsEnabled = false; cancel.IsEnabled = true;
        nextKind = Kind.Primary; bool nextDefault = true; string nextText = "下一步"; string cancelText = "取消";
        switch (step) {
            case Step.Directory:
                RenderDirectory(); nextText = "安装"; next.IsEnabled = accepted; break;
            case Step.ManageChoice:
                RenderManageChoice(); nextText = "继续"; cancelText = "关闭"; next.IsEnabled = manageChoice.Length > 0; break;
            case Step.ManageConfirm:
                RenderManageConfirm(); back.IsEnabled = true; next.IsEnabled = true; nextText = manageChoice == "uninstall" ? "确认卸载" : (HasUpdate() ? "确认更新" : "确认修复");
                if (manageChoice == "uninstall") { nextKind = Kind.Danger; nextDefault = false; }
                break;
            case Step.Progress:
                RenderProgress(); nextText = "请稍候"; cancel.IsEnabled = false; nextDefault = false; statusLine.Text = "正在由 Windows 安装服务处理，请稍候…"; break;
            case Step.Done:
                RenderDone(); cancel.Visibility = Visibility.Collapsed; nextText = exitCode == 0 ? "完成" : "关闭"; next.IsEnabled = true;
                statusLine.Text = exitCode == 0 ? "操作已完成。" : "操作未完成，请查看日志。"; break;
        }
        next.Content = nextText; cancel.Content = cancelText;
        ApplyKind(next, nextKind);
        next.IsDefault = nextDefault;
        FocusNamed(pendingFocus); pendingFocus = null;
    }

    void AddTitle(string title, string subtitle) {
        host.Children.Add(Txt(title, 22, true));
        if (!String.IsNullOrEmpty(subtitle)) { var s = Txt(subtitle, 13, false, muted); s.Margin = new Thickness(0, 6, 0, 16); host.Children.Add(s); }
    }

    void RenderDirectory() {
        AddTitle("选择安装位置", "确认群星驿站程序文件的位置，然后开始安装。");
        var pathPanel = new StackPanel();
        pathPanel.Children.Add(Txt("安装位置", 14, true));
        var ph = Txt("程序文件将写入此目录。浏览选择父目录时，会自动追加 Starpost 文件夹。", 12.5, false, muted); ph.Margin = new Thickness(0, 3, 0, 8); pathPanel.Children.Add(ph);
        pathPanel.Children.Add(PathRow(installDir, "InstallDirBox", "BrowseInstall", delegate(string v) { installDir = v; }, delegate {
            var p = PickFolder(installDir);
            if (p != null) { installDir = Suggested(p, "Starpost"); pendingFocus = "InstallDirBox"; Render(); }
        }));
        host.Children.Add(Card(pathPanel));

        var licRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        var cb = Check("我已阅读并同意许可说明", accepted, delegate(bool v) {
            accepted = v;
            if (step == Step.Directory) { next.IsEnabled = v && !busy; statusLine.Text = v ? "" : "请先阅读并同意许可说明后再安装。"; }
        }, "AcceptLicense");
        cb.VerticalAlignment = VerticalAlignment.Center; licRow.Children.Add(cb);
        var link = Remember("ToggleLicense", Btn(licenseOpen ? "收起许可说明 ▴" : "查看许可说明 ▾", delegate { licenseOpen = !licenseOpen; pendingFocus = "ToggleLicense"; Render(); }, Kind.Ghost));
        link.FontSize = 12.5; link.MinHeight = 30; link.MinWidth = 0; link.Padding = new Thickness(8, 0, 8, 0); link.Margin = new Thickness(6, 0, 0, 0); licRow.Children.Add(link);
        host.Children.Add(licRow);
        if (licenseOpen) {
            var lp = new StackPanel(); lp.Children.Add(Txt("许可说明", 13.5, true));
            var body = Txt(LicenseText, 12.5, false, muted); body.LineHeight = 20; body.Margin = new Thickness(0, 6, 0, 0); lp.Children.Add(body);
            var lc = Card(lp, 14); lc.Margin = new Thickness(0, 0, 0, 10); host.Children.Add(lc);
        }

        var advToggle = Remember("ToggleAdvanced", Btn(advancedOpen ? "收起高级选项 ▴" : "高级选项（游戏数据位置、快捷方式与安装范围）▾", delegate { advancedOpen = !advancedOpen; pendingFocus = "ToggleAdvanced"; Render(); }, Kind.Ghost));
        advToggle.HorizontalAlignment = HorizontalAlignment.Left; advToggle.FontSize = 13; advToggle.MinHeight = 32; advToggle.MinWidth = 0; advToggle.Padding = new Thickness(10, 0, 10, 0); advToggle.Margin = new Thickness(-10, 0, 0, 4);
        host.Children.Add(advToggle);

        if (!advancedOpen) {
            var summary = Txt("安装范围：" + (machine ? "所有账户（需要管理员批准）" : "当前账户") + "  ·  游戏数据：" + (machine ? "各账户默认目录" : dataDir) + "\n快捷方式：开始菜单（始终创建）  ·  桌面（" + (desktop ? "创建" : "不创建") + "）  ·  开机启动（" + ((startup && !machine) ? "开启" : "关闭") + "）  ·  .mrpack（" + (mrpack ? "关联" : "不关联") + "）", 12, false, subtle);
            summary.LineHeight = 19; summary.Margin = new Thickness(0, 0, 0, 4); host.Children.Add(summary);
        } else {
            var adv = new StackPanel();
            adv.Children.Add(Txt("游戏数据位置", 14, true));
            var dh = Txt(machine ? "所有账户安装不为单个账户指定目录。每个 Windows 账户首次启动时使用自己的本机默认位置，卸载时保留。" : "版本、模组、资源包、存档与日志保存在此目录。浏览选择父目录时，会自动追加 StarpostData 文件夹。", 12.5, false, muted); dh.Margin = new Thickness(0, 3, 0, 8); adv.Children.Add(dh);
            if (!machine) {
                adv.Children.Add(PathRow(dataDir, "DataDirBox", "BrowseData", delegate(string v) { dataDir = v; }, delegate {
                    var p = PickFolder(dataDir);
                    if (p != null) { dataDir = Suggested(p, "StarpostData"); pendingFocus = "DataDirBox"; Render(); }
                }));
            }
            adv.Children.Add(Divider());
            adv.Children.Add(Txt("快捷方式与关联", 14, true));
            var sh = Txt("开始菜单快捷方式始终创建，卸载时由 Windows 安装服务清理。", 12.5, false, muted); sh.Margin = new Thickness(0, 3, 0, 2); adv.Children.Add(sh);
            adv.Children.Add(Check("创建桌面快捷方式", desktop, delegate(bool v) { desktop = v; }, "DesktopCheck"));
            var st = Check("开机后自动打开主窗口（默认关闭，不常驻后台）", startup && !machine, delegate(bool v) { startup = v; }, "StartupCheck"); st.IsEnabled = !machine; adv.Children.Add(st);
            adv.Children.Add(Check("关联 .mrpack 整合包（双击时用群星驿站打开预览）", mrpack, delegate(bool v) { mrpack = v; }, "MrpackCheck"));
            if (machine) { var mh = Txt("所有账户安装不会写入当前账户的开机启动项；安装后可在设置中单独启用。", 12, false, muted); mh.Margin = new Thickness(0, 2, 0, 0); adv.Children.Add(mh); }
            adv.Children.Add(Divider());
            adv.Children.Add(Txt("安装范围", 14, true));
            var scope = Check("为这台电脑上的所有账户安装（需要管理员批准；不写入开机自启动）", machine, delegate(bool v) {
                if (v == machine) return;
                machine = v; if (machine) { startup = false; if (installDir == userInstallDir || String.IsNullOrEmpty(installDir)) installDir = machineInstallDir; } else { if (installDir == machineInstallDir) installDir = userInstallDir; }
                pendingFocus = "AllUsersCheck"; Render();
            }, "AllUsersCheck");
            scope.IsEnabled = !existingMachine; scope.Margin = new Thickness(0, 6, 0, 0); adv.Children.Add(scope);
            if (existingMachine) { var eh = Txt("已检测到所有账户范围的安装，安装范围保持不变。", 12, false, muted); eh.Margin = new Thickness(0, 2, 0, 0); adv.Children.Add(eh); }
            host.Children.Add(Card(adv, 16));
        }
    }

    RadioButton ChoiceCard(string id, string title, string desc, string group, bool isChecked, Action onChecked) {
        var content = new StackPanel(); content.Children.Add(Txt(title, 14.5, true)); var d = Txt(desc, 12.5, false, muted); d.Margin = new Thickness(0, 3, 0, 0); content.Children.Add(d);
        var rb = new RadioButton { GroupName = group, IsChecked = isChecked, Content = content, Foreground = ink, FontSize = 13, Cursor = Cursors.Hand, Focusable = true, Margin = new Thickness(0, 0, 0, 10) };
        AutomationProperties.SetName(rb, title + "：" + desc);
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
        var t3 = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true }; t3.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(RGB(156, 199, 255))) { TargetName = "bd" }); td.Triggers.Add(t3);
        var t4 = new Trigger { Property = UIElement.IsEnabledProperty, Value = false }; t4.Setters.Add(new Setter(UIElement.OpacityProperty, 0.42)); td.Triggers.Add(t4);
        rb.Template = td;
        if (onChecked != null) rb.Checked += (s, e) => onChecked();
        return Remember(id, rb);
    }

    void RenderManageChoice() {
        bool up = HasUpdate();
        AddTitle(up ? "更新、修复或卸载群星驿站" : "修复或卸载群星驿站", up ? "已检测到较旧的 " + InstalledVersion() + "。请选择要执行的操作，再点「继续」。" : "已检测到本机安装的群星驿站。请选择要执行的操作，再点「继续」。");
        var p = new StackPanel();
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(Pill("已安装"));
        var ver = Txt("当前版本  " + InstalledVersion(), 13, true); ver.Margin = new Thickness(10, 0, 0, 0); ver.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(ver);
        p.Children.Add(head);
        var loc = Txt("安装位置  " + installDir, 12.5, false, muted); loc.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(loc);
        var sc = Card(p, 14); sc.Margin = new Thickness(0, 0, 0, 12); host.Children.Add(sc);
        host.Children.Add(ChoiceCard("ChoiceRepair", up ? "更新到 " + BuildInfo.Version : "修复安装", up ? "将程序更新到 " + BuildInfo.Version + "，并保留游戏存档、版本与个人设置。" : "重新写入程序文件并恢复缺失的安装内容，保留游戏存档与个人设置。", "manageAction", manageChoice == "repair", delegate { manageChoice = "repair"; next.IsEnabled = true; statusLine.Text = ""; }));
        host.Children.Add(ChoiceCard("ChoiceUninstall", "卸载程序", "移除程序文件与快捷方式，保留游戏存档、版本与个人设置。", "manageAction", manageChoice == "uninstall", delegate { manageChoice = "uninstall"; next.IsEnabled = true; statusLine.Text = ""; }));
    }

    StackPanel KeyValue(string label, string value) {
        var s = new StackPanel { Margin = new Thickness(0, 0, 0, 9) };
        s.Children.Add(Txt(label, 12, false, muted)); var v = Txt(value, 13.5, true); v.Margin = new Thickness(0, 2, 0, 0); s.Children.Add(v); return s;
    }

    void RenderManageConfirm() {
        bool un = manageChoice == "uninstall"; bool up = !un && HasUpdate();
        AddTitle(un ? "确认卸载" : (up ? "确认更新到 " + BuildInfo.Version : "确认修复安装"), un ? "请确认要移除的程序。此操作不会删除游戏数据。" : (up ? "请确认要更新的程序。更新后游戏数据会保留。" : "请确认要修复的安装。游戏数据会保留。"));
        var p = new StackPanel();
        p.Children.Add(KeyValue("操作", un ? "卸载程序（保留游戏数据）" : (up ? "更新到 " + BuildInfo.Version + "（保留游戏数据）" : "修复安装")));
        p.Children.Add(KeyValue("当前版本", InstalledVersion()));
        var loc = KeyValue("安装位置", installDir); loc.Margin = new Thickness(0, 0, 0, 0); p.Children.Add(loc);
        host.Children.Add(Card(p));
        var info = new StackPanel();
        if (un) {
            info.Children.Add(Txt("卸载后会发生什么", 14, true, Frozen(255, 180, 186)));
            var t = Txt("• 移除程序文件、开始菜单快捷方式及由安装程序创建的其他快捷方式。\n• 不会删除游戏存档、版本、模组与个人设置。\n• 点击「确认卸载」后才会开始卸载。", 13, false, muted); t.LineHeight = 22; t.Margin = new Thickness(0, 5, 0, 0); info.Children.Add(t);
        } else {
            info.Children.Add(Txt(up ? "更新会做什么" : "修复会做什么", 14, true));
            var t = Txt(up ? "• 安装 " + BuildInfo.Version + " 程序文件并更新安装信息。\n• 游戏存档、版本、模组与个人设置保留。\n• 点击「确认更新」后才会开始更新。" : "• 重新写入程序文件，并恢复缺失的安装内容。\n• 游戏存档、版本、模组与个人设置保留。\n• 点击「确认修复」后才会开始修复。", 13, false, muted); t.LineHeight = 22; t.Margin = new Thickness(0, 5, 0, 0); info.Children.Add(t);
        }
        if (existingMachine) { var mh = Txt("此安装位于所有账户范围，Windows 可能请求管理员批准。", 12.5, false, subtle); mh.Margin = new Thickness(0, 8, 0, 0); info.Children.Add(mh); }
        var card = new Border { Background = un ? Frozen(34, 24, 36) : surface, BorderBrush = un ? Frozen(112, 58, 70) : line, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Padding = new Thickness(16), Margin = new Thickness(0, 0, 0, 12), Child = info };
        host.Children.Add(card);
    }

    void RenderProgress() {
        string act = uninstallMode ? "卸载" : repairUpgrade ? "更新" : repairMode ? "修复" : "安装";
        AddTitle("正在" + act + "群星驿站", uninstallMode ? "正在移除程序文件与快捷方式，游戏数据会保留。" : "Windows 安装服务正在处理文件与快捷方式，请稍候。");
        var p = new StackPanel();
        stageTitle = Txt("", 14.5, true); p.Children.Add(stageTitle);
        stageDetail = Txt("", 12.5, false, muted); stageDetail.Margin = new Thickness(0, 4, 0, 14); p.Children.Add(stageDetail);
        var pb = new ProgressBar { Height = 6, IsIndeterminate = true, Foreground = accent, Background = Frozen(27, 47, 79), BorderThickness = new Thickness(0) }; p.Children.Add(pb);
        host.Children.Add(Card(p));
        UpdateProgressStage();
        var lp = new StackPanel(); lp.Children.Add(Txt("安装日志（只读）", 13.5, true));
        var lh = Txt("详细过程写入以下日志文件。遇到问题时请先查看此日志。", 12, false, muted); lh.Margin = new Thickness(0, 3, 0, 8); lp.Children.Add(lh);
        logPathBox = new TextBox { Text = logPath ?? "", IsReadOnly = true, IsReadOnlyCaretVisible = false, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MaxLines = 3, FontSize = 12.5, Foreground = ink, Background = field, BorderBrush = line, BorderThickness = new Thickness(1), Padding = new Thickness(10, 7, 10, 7), Focusable = true, IsTabStop = true };
        Remember("LogPathBox", logPathBox); lp.Children.Add(logPathBox);
        host.Children.Add(Card(lp));
        var open = Remember("OpenLogButton", Btn("打开日志所在文件夹", OpenLog, Kind.Secondary)); open.HorizontalAlignment = HorizontalAlignment.Left; open.MinWidth = 0; host.Children.Add(open);
    }

    void UpdateProgressStage() {
        if (stageTitle == null || stageDetail == null) return;
        string act = uninstallMode ? "卸载" : repairUpgrade ? "更新" : repairMode ? "修复" : "安装";
        if (stagePhase == 0) { stageTitle.Text = "正在准备" + act + "…"; stageDetail.Text = "正在解压安装包资源并检查本机环境。"; }
        else { stageTitle.Text = "正在" + act + "，请稍候…"; stageDetail.Text = "Windows 安装服务正在处理文件与快捷方式。完成前请不要关闭此窗口。"; }
    }

    void RenderDone() {
        bool ok = exitCode == 0;
        string head = uninstallMode ? (ok ? "卸载完成" : "卸载未完成") : repairUpgrade ? (ok ? "更新完成" : "更新未完成") : repairMode ? (ok ? "修复完成" : "修复未完成") : (ok ? "安装完成" : "安装未完成");
        string sub;
        if (ok) {
            if (uninstallMode) sub = "程序文件与快捷方式已移除，游戏存档、版本与个人设置已保留。";
            else if (repairUpgrade) sub = "程序已更新到 " + BuildInfo.Version + "，原有版本、存档与个人设置保持不变。";
            else if (repairMode) sub = "程序文件与安装信息已恢复，可继续使用群星驿站。";
            else sub = "群星驿站已准备好。";
        } else sub = errorText.Length > 0 ? errorText : "Windows 安装服务未能完成操作，请查看安装日志了解详情。";
        host.Children.Add(Txt(head, 24, true));
        var s = Txt(sub, 13.5, false, ok ? muted : warn); s.Margin = new Thickness(0, 6, 0, 16); host.Children.Add(s);
        if (ok) {
            var plan = new StackPanel(); plan.Children.Add(Txt(uninstallMode ? "数据已保留" : "下一步", 14, true));
            var note = Txt(uninstallMode ? "游戏存档、版本、模组与个人设置未被删除，仍保存在原数据位置。" : (repairMode ? "可以继续使用群星驿站；原有版本、存档与个人设置保持不变。" : "启动群星驿站后，可在首页新建版本，或到「下载」获取整合包与模组。"), 13, false, muted);
            note.Margin = new Thickness(0, 5, 0, 0); plan.Children.Add(note);
            if (!uninstallMode) { var open = Check("完成后打开群星驿站", !finishClose, delegate(bool v) { finishClose = !v; }, "OpenAfterCheck"); open.Margin = new Thickness(0, 12, 0, 0); plan.Children.Add(open); }
            host.Children.Add(Card(plan));
        }
        if (rebootRequired) { var r = Txt("更改已生效，重启 Windows 后可完成收尾。", 13, false, accent); r.Margin = new Thickness(0, 2, 0, 10); host.Children.Add(r); }
        var logPanel = new StackPanel(); logPanel.Children.Add(Txt("安装日志", 13, true));
        var lp = Txt(String.IsNullOrEmpty(logPath) ? "（未生成日志）" : logPath, 12, false, muted); lp.Margin = new Thickness(0, 4, 0, 8); lp.TextWrapping = TextWrapping.Wrap; logPanel.Children.Add(lp);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var openLog = Remember("OpenLogButton", Btn("查看安装日志", OpenLog, Kind.Secondary)); openLog.MinWidth = 0; row.Children.Add(openLog);
        logPanel.Children.Add(row); host.Children.Add(Card(logPanel, 14));
    }

    void OpenLog() { try { if (!String.IsNullOrEmpty(logPath)) Process.Start("explorer.exe", "/select,\"" + logPath + "\""); } catch { } }
    void Finish() { if (exitCode == 0 && !uninstallMode && !finishClose && Installed()) { try { string dir = installDir; var exe = IOPath.Combine(dir, "Starpost.exe"); if (File.Exists(exe)) Process.Start(exe); } catch { } } Close(); }

    string ResourceFile() { string dir = IOPath.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Starpost\\InstallerCache"); Directory.CreateDirectory(dir); string path = IOPath.Combine(dir, "StarpostSetup-" + ProductCode.Trim('{', '}') + ".msi"); string tmp = path + ".tmp"; using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("StarpostInstaller.msi")) { if (s == null) throw new InvalidOperationException("安装包资源缺失。"); using (var f = File.Create(tmp)) s.CopyTo(f); } File.Copy(tmp, path, true); try { File.Delete(tmp); } catch { } return path; }
    string ProductCode { get { return BuildInfo.ProductCode; } }

    void StartInstall(bool repair) {
        if (!repair && !accepted) { statusLine.Text = "请先阅读并同意许可说明。"; return; }
        string extra = "";
        if (!repair) {
            if (!ValidDir(installDir) || (!machine && !ValidDir(dataDir))) { statusLine.Text = "请检查安装位置与数据位置。"; return; }
            extra = " INSTALLDIR=\"" + installDir.TrimEnd('\\') + "\" OPT_DESKTOP=" + (desktop ? "1" : "0") + " OPT_STARTUP=" + ((startup && !machine) ? "1" : "0") + " OPT_MRPACK=" + (mrpack ? "1" : "0");
            if (!machine) extra += " DATADIR=\"" + dataDir.TrimEnd('\\') + "\"";
            if (machine) extra += " ALLUSERS=1 MSIINSTALLPERUSER=0";
        } else {
            bool same = String.Equals(InstalledVersion(), BuildInfo.Version, StringComparison.OrdinalIgnoreCase); repairUpgrade = !same;
            extra = (same ? " REINSTALL=ALL REINSTALLMODE=amus" : "") + " INSTALLDIR=\"" + installDir.TrimEnd('\\') + "\" OPT_DESKTOP=" + (desktop ? "1" : "0") + " OPT_STARTUP=" + ((startup && !machine) ? "1" : "0") + " OPT_MRPACK=" + (mrpack ? "1" : "0");
            if (!machine) extra += " DATADIR=\"" + dataDir.TrimEnd('\\') + "\"";
            if (machine) extra += " ALLUSERS=1 MSIINSTALLPERUSER=0";
        }
        repairMode = repair; repairUpgrade = (repair && !String.Equals(InstalledVersion(), BuildInfo.Version, StringComparison.OrdinalIgnoreCase)); uninstallMode = false; rebootRequired = false; finishClose = false; Run(false, extra);
    }
    void StartUninstall() { uninstallMode = true; repairMode = false; rebootRequired = false; finishClose = true; Run(true, ""); }

    async void Run(bool uninstall, string extra) {
        busy = true; errorText = ""; logPath = IOPath.Combine(IOPath.GetTempPath(), "StarpostSetup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
        stagePhase = 0; step = Step.Progress; Render();
        try {
            msiPath = ResourceFile(); stagePhase = 1; UpdateProgressStage();
            string target = uninstall ? InstalledProductCode() : ProductCode;
            string args = uninstall ? "/x \"" + target + "\" /qn /norestart" : "/i \"" + msiPath + "\" /qn /norestart" + extra;
            args += " /L*v \"" + logPath + "\"";
            bool elevate = machine || existingMachine;
            exitCode = await Task.Run(() => { var psi = new ProcessStartInfo("msiexec.exe", args); if (elevate) { psi.UseShellExecute = true; psi.Verb = "runas"; } else { psi.UseShellExecute = false; psi.CreateNoWindow = true; } using (var p = Process.Start(psi)) { p.WaitForExit(); return p.ExitCode; } });
            if (exitCode == 3010) rebootRequired = true;
            if (exitCode != 0 && exitCode != 3010) errorText = "Windows 安装服务返回代码 " + exitCode + (exitCode == 1602 ? "（操作已取消）。" : exitCode == 1223 ? "（管理员批准已取消）。" : "。请查看日志，或重试。");
            if (exitCode == 0 || exitCode == 3010) exitCode = 0;
        } catch (Exception ex) { exitCode = -1; errorText = ex.Message; }
        finally { try { if (uninstall && exitCode == 0 && !String.IsNullOrEmpty(msiPath) && File.Exists(msiPath)) File.Delete(msiPath); } catch { } busy = false; step = Step.Done; pendingFocus = "FooterPrimary"; Render(); }
    }
}
public static class Program { [STAThread] public static int Main() { var app = new Application(); app.DispatcherUnhandledException += (s, e) => { MessageBox.Show(e.Exception.Message, "群星驿站安装向导"); e.Handled = true; }; return app.Run(new SetupWindow()); } }
}
