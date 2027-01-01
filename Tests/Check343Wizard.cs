using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using IO=System.IO.Path;

namespace Starpost {
sealed partial class MainWindow {
    MainWindow(Grid shell,string sandbox){
        preview=true;view=shell;Content=shell;distribution=new Distribution();
        prefs=new Preferences{folder=sandbox,servers=new System.Collections.Generic.List<ServerEntry>(),bundled=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="群星驿站 · 本群",address="",version="",source=""},standalone=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="旧优化示例",address="",version="",source=""}};tab=7;
        if(GameRoot!=sandbox)throw new IOException("sandbox not selected");
        Width=1240;Height=760;ApplyAppearance();ConnectLibrary();
    }
    public static void Test343Wizard(string file,string root,string pictures){
        Grid shell;using(var f=File.OpenRead(file))shell=(Grid)XamlReader.Load(f);
        string sandbox=Path.Combine(root,"wizard343-sandbox");
        if(Directory.Exists(sandbox))Directory.Delete(sandbox,true);
        Directory.CreateDirectory(sandbox);
        Directory.CreateDirectory(pictures);
        var w=new MainWindow(shell,sandbox);w.preview=false;I18n.Configure("zh");
        var existing=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="既有实例",mc="1.19.4",loader="",external=""};
        Library.Create(sandbox,existing,null,(a,b)=>{},CancellationToken.None);
        Engine.LibraryOfflineReader=WizardFixture343.Hook;
        try{
            WizardFixture343.Reset();
            // 纯离线目录契约检查：全量目录 + 支持标记 + 旧契约 LibraryVersions/CheckLibraryVersion 保持不变。
            var all=Engine.LibraryCatalog(CancellationToken.None);
            Check343Wizard.That(all.Length==21,"catalog returns every manifest row (21), not only supported ones");
            Check343Wizard.That(all.Count(x=>x.Supported)==10,"catalog marks exactly 10 supported rows");
            Check343Wizard.That(all.Count(x=>x.Category=="latest")==1&&all.Count(x=>x.Category=="release")==9&&all.Count(x=>x.Category=="preview")==5&&all.Count(x=>x.Category=="legacy")==2&&all.Count(x=>x.Category=="aprilfools")==4,"catalog category counts latest/release/preview/legacy/aprilfools");
            Engine.LibraryVersionInfo latestInfo=all.First(x=>x.Category=="latest");
            Check343Wizard.That(latestInfo.Id=="26.4.1"&&latestInfo.Supported,"latest stable is the manifest's first release and supported");
            Engine.LibraryVersionInfo oldRel=all.First(x=>x.Id=="1.18.2");
            Check343Wizard.That(!oldRel.Supported&&oldRel.Reason=="该版本早于 Starpost 支持的 1.19，不在兼容范围内。","pre-1.19 release shows precise unsupported reason");
            Engine.LibraryVersionInfo future=all.First(x=>x.Id=="27.1");
            Check343Wizard.That(!future.Supported&&future.Reason=="该版本超出 Starpost 支持范围（1.19 至 1.20.6、1.21 系列与 26 系列）。","version beyond supported ranges is disabled with reason");
            Engine.LibraryVersionInfo snap=all.First(x=>x.Id=="26.4-snapshot-1");
            Check343Wizard.That(snap.Supported&&snap.Category=="preview"&&snap.Type=="snapshot","supported 26 snapshot is marked preview");
            Engine.LibraryVersionInfo oldAlpha=all.First(x=>x.Id=="a1.2.6");
            Check343Wizard.That(!oldAlpha.Supported&&oldAlpha.Category=="legacy"&&oldAlpha.Reason=="经典旧版（Alpha / Beta）不在 Starpost 支持范围内。","alpha entry stays visible but disabled as legacy");
            Engine.LibraryVersionInfo april=all.First(x=>x.Id=="24w14potato");
            Check343Wizard.That(!april.Supported&&april.Category=="aprilfools"&&april.Reason=="愚人节版本不在 Starpost 支持范围内，仅作目录展示。","april fools entry stays visible and is classified as aprilfools");
            string[] supported=Engine.LibraryVersions(CancellationToken.None);
            Check343Wizard.That(supported.Length==10&&supported.Contains("1.21.1")&&supported.Contains("26.4.1")&&supported.Contains("26.4.1-pre-1")&&!supported.Contains("1.18.2")&&!supported.Contains("24w14potato")&&!supported.Contains("24w14a"),"LibraryVersions still returns only supported release/snapshot ids");
            string why;
            Check343Wizard.That(Engine.LibraryLoaderCompatible("1.20.1","Forge",out why)&&Engine.LibraryLoaderCompatible("1.21.1","NeoForge",out why)&&Engine.LibraryLoaderCompatible("1.21.1","Quilt",out why)&&Engine.LibraryLoaderCompatible("1.21.1","Fabric",out why)&&Engine.LibraryLoaderCompatible("1.21.1","Vanilla",out why),"compatible Forge/NeoForge/Quilt/Fabric/Vanilla combinations are accepted");
            Check343Wizard.That(!Engine.LibraryLoaderCompatible("1.21.1","Forge",out why)&&why=="当前游戏版本没有已核准的 Forge 配对，无法创建 Forge 版本。","Forge is disabled on 1.21.1 with explicit approved-pair reason");
            Check343Wizard.That(!Engine.LibraryLoaderCompatible("1.20.1","NeoForge",out why)&&why=="当前游戏版本没有已核准的 NeoForge 配对，无法创建 NeoForge 版本。","NeoForge is disabled on 1.20.1 with explicit reason");
            Check343Wizard.That(!Engine.LibraryLoaderCompatible("26.4.1","Quilt",out why)&&why=="该版暂未开通 Quilt 准备。","Quilt remains unavailable on 26.4.1");
            Check343Wizard.That(!Engine.LibraryLoaderCompatible("26.4-snapshot-1","Fabric",out why)&&why=="26 系列快照仅支持原版启动，不支持安装加载器。","snapshots keep loaders disabled with snapshot reason");
            Check343Wizard.That(!Engine.LibraryLoaderCompatible("1.18.2","Vanilla",out why)&&why=="该游戏版本不在 Starpost 支持范围内。","unsupported game versions disable every platform");
            Check343Wizard.That(!Engine.LibraryLoaderCompatible("1.21.1","OptiFine",out why)&&why=="尚未接入当前版本引擎，暂不可选择。","OptiFine remains unavailable");
            string[] f121=Engine.Available("1.21.1","Fabric",CancellationToken.None);
            Check343Wizard.That(f121.Length==3&&f121.Contains("0.16.14")&&f121.Contains("0.17.0")&&f121.Contains("0.20.1")&&!f121.Contains("0.18.0"),"Fabric stable filter keeps 0.16-0.99 stable versions only");
            string[] f264=Engine.Available("26.4.1","Fabric",CancellationToken.None);
            Check343Wizard.That(f264.Length==1&&f264[0]=="0.20.1","Fabric 26.4.1 requires loader 0.18.0 or newer");
            string[] forge=Engine.Available("1.20.1","Forge",CancellationToken.None);
            Check343Wizard.That(forge.Length==10&&forge.Contains("47.4.0"),"Forge approved pins are listed for 1.20.1");
            string[] quilt=Engine.Available("1.21.1","Quilt",CancellationToken.None);
            Check343Wizard.That(quilt.Length==1&&quilt[0]=="0.26.4","Quilt offline list filters non 0.20+ release");
            Check343Wizard.Rejects(delegate{Engine.CheckLibraryVersion("1.18.2","");},"CheckLibraryVersion still rejects 1.18.2");
            Check343Wizard.Rejects(delegate{Engine.CheckLibraryVersion("26.4.1","0.17.0");},"CheckLibraryVersion still rejects Fabric older than 0.18 on 26.4.1");
            Check343Wizard.Rejects(delegate{Engine.CheckLibraryVersion("26.4.1-snapshot-1","0.20.1");},"CheckLibraryVersion still rejects loaders on snapshots");
            Check343Wizard.Rejects(delegate{Engine.CheckLibraryVersion("26.4.1","quilt-0.26.4");},"CheckLibraryVersion still rejects Quilt on 26 series");
            Engine.CheckLibraryVersion("1.21.1","");Engine.CheckLibraryVersion("1.21.1","0.16.14");Engine.CheckLibraryVersion("26.4.1","0.20.1");
            Check343Wizard.That(true,"existing valid CheckLibraryVersion contracts still pass");

            // Session 1: real wizard entry, gated loading, catalog groups, search, loader gating/clear/reload, manual name, confirm/cancel.
            WizardFixture343.Mode="normal";WizardFixture343.FabricMode="normal";WizardFixture343.ArmManifestGate();
            w.Navigate(8);Pump343();
            Click343(w.Body,"游戏与加载器");Click343(w.Body,"选择版本并新建");Pump343();
            var plan=w.UI<StackPanel>("PlanBody");var foot=w.UI<StackPanel>("PlanFooter");var scroll=w.UI<ScrollViewer>("PlanScroll");var overlay=w.UI<Grid>("PlanOverlay");
            Check343Wizard.That(overlay.Visibility==Visibility.Visible&&scroll.Visibility==Visibility.Visible&&Texts343(plan).Contains("正在读取版本")&&Texts343(plan).Contains("加载中…"),"wizard opens through download page and shows real loading state");
            Capture343(shell,pictures,"01-Wizard-VersionLoading");
            Check343Wizard.That(WizardFixture343.ManifestEntered.Wait(5000),"manifest task reached the offline gate");
            WizardFixture343.Mode="normal";WizardFixture343.ReleaseManifest();
            Wait343(delegate{return Texts343(plan).Contains("版本目录：21 项   ·   可创建 10 项");},6000,"catalog loaded");
            var exps=GroupExpanders343(plan);
            Check343Wizard.That(exps.Count==5&&TagOf(exps[0])=="group:latest"&&TagOf(exps[1])=="group:release"&&TagOf(exps[2])=="group:preview"&&TagOf(exps[3])=="group:legacy"&&TagOf(exps[4])=="group:aprilfools","all five catalog groups render in fixed order");
            Check343Wizard.That(Header343(exps[0]).Contains("最新正式版")&&Header343(exps[0]).Contains("1 项")&&Header343(exps[1]).Contains("正式版")&&Header343(exps[1]).Contains("9 项")&&Header343(exps[2]).Contains("预览版")&&Header343(exps[2]).Contains("5 项")&&Header343(exps[3]).Contains("远古版本")&&Header343(exps[3]).Contains("2 项")&&Header343(exps[4]).Contains("愚人节版本")&&Header343(exps[4]).Contains("4 项"),"group headers show real item counts");
            Check343Wizard.That(exps[0].IsExpanded&&exps[1].IsExpanded&&!exps[2].IsExpanded&&!exps[3].IsExpanded&&!exps[4].IsExpanded,"latest/release expand by default; preview/legacy/aprilfools are collapsible closed");
            Capture343(shell,pictures,"02-Wizard-Catalog");
            var releaseButtons=GroupButtons343(exps[1]);
            var b118=FindTagButton343(exps[1],"1.18.2");
            Check343Wizard.That(releaseButtons.Count==9&&!b118.IsEnabled&&Texts343(b118).Contains("不可用：")&&Texts343(b118).Contains("该版本早于 Starpost 支持的 1.19")&&Texts343(b118).Contains("2022-02-28")&&Texts343(b118).Contains("正式发行"),"release list shows 1.18.2 disabled with date, type and reason");
            var b271=FindTagButton343(exps[1],"27.1");
            Check343Wizard.That(!b271.IsEnabled&&Texts343(b271).Contains("该版本超出 Starpost 支持范围（1.19 至 1.20.6、1.21 系列与 26 系列）。")&&Texts343(b271).Contains("2027-05-01"),"future release 27.1 is disabled with reason");
            var b1211=FindTagButton343(exps[1],"1.21.1");
            Check343Wizard.That(b1211.IsEnabled&&Texts343(b1211).Contains("2024-08-08")&&Texts343(b1211).Contains("正式发行")&&!Texts343(b1211).Contains("不可用："),"supported release 1.21.1 is enabled with date and type");
            exps[2].IsExpanded=true;exps[3].IsExpanded=true;exps[4].IsExpanded=true;Pump343();
            Check343Wizard.That(GroupButtons343(exps[2]).Count==5,"preview expander shows five real snapshot/prerelease rows");
            var snapBtn=FindTagButton343(exps[2],"26.4-snapshot-1");
            Check343Wizard.That(snapBtn.IsEnabled&&Texts343(snapBtn).Contains("预览快照")&&Texts343(snapBtn).Contains("2026-11-20"),"supported 26 snapshot row is enabled with preview type and date");
            var snapPre=FindTagButton343(exps[2],"26.4.1-pre-1");var snapRc=FindTagButton343(exps[2],"26.4.1-rc-1");
            Check343Wizard.That(snapPre.IsEnabled&&snapRc.IsEnabled&&Texts343(snapPre).Contains("预览快照"),"26 pre/rc snapshot rows are enabled");
            var snapOld=FindTagButton343(exps[2],"24w14a");
            Check343Wizard.That(!snapOld.IsEnabled&&Texts343(snapOld).Contains("仅支持 26 系列预览快照；该快照超出 Starpost 支持范围。"),"non-26 snapshot 24w14a is disabled with explicit reason");
            var snapBadPre=FindTagButton343(exps[2],"1.21.1-pre1");
            Check343Wizard.That(!snapBadPre.IsEnabled,"1.21.1-pre1 snapshot is not enabled");
            var alpha=FindTagButton343(exps[3],"a1.2.6");var beta=FindTagButton343(exps[3],"b1.7.3");
            Check343Wizard.That(!alpha.IsEnabled&&!beta.IsEnabled&&Texts343(alpha).Contains("Alpha 旧版")&&Texts343(beta).Contains("Beta 旧版")&&Texts343(alpha).Contains("2010-12-20")&&Texts343(beta).Contains("2011-07-01")&&Texts343(alpha).Contains("经典旧版（Alpha / Beta）不在 Starpost 支持范围内。"),"legacy group shows real Alpha/Beta entries, dates and types");
            Check343Wizard.That(GroupButtons343(exps[4]).Count==4,"april fools group shows four real manifest rows");
            var potato=FindTagButton343(exps[4],"24w14potato");
            Check343Wizard.That(!potato.IsEnabled&&Texts343(potato).Contains("愚人节版本")&&Texts343(potato).Contains("2024-04-01")&&Texts343(potato).Contains("愚人节版本不在 Starpost 支持范围内，仅作目录展示。"),"april fools potato row shows real date, type and disabled reason");
            var share=FindTagButton343(exps[4],"3D Shareware v1.34");
            Check343Wizard.That(share!=null&&!share.IsEnabled,"april fools row with spaces in the version id is present and disabled");
            potato.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump343();
            Check343Wizard.That(Texts343(plan).Contains("请选择一个版本，或输入关键词筛选完整列表。")&&!Button343(foot,"下一步").IsEnabled&&!overlay.Visibility.Equals(Visibility.Collapsed),"clicking a disabled version row cannot select it or advance");

            var search=Named343<TextBox>(plan,"WizardVersionSearch");
            Check343Wizard.That(search!=null,"version search input exists");
            search.Text="24w14potato";Pump343();
            var filtered=GroupExpanders343(plan);
            Check343Wizard.That(filtered.Count==1&&TagOf(filtered[0])=="group:aprilfools"&&FindTagButton343(filtered[0],"24w14potato")!=null&&!FindTagButton343(filtered[0],"24w14potato").IsEnabled,"search by complete april fools version id shows only that row (disabled)");
            Capture343(shell,pictures,"03-Wizard-Search-Potato");
            search.Text="3D Shareware v1.34";Pump343();
            filtered=GroupExpanders343(plan);
            Check343Wizard.That(filtered.Count==1&&FindTagButton343(filtered[0],"3D Shareware v1.34")!=null,"search supports complete version ids containing spaces");
            search.Text="26.4-snapshot-1";Pump343();
            filtered=GroupExpanders343(plan);
            Check343Wizard.That(filtered.Count==1&&TagOf(filtered[0])=="group:preview"&&FindTagButton343(filtered[0],"26.4-snapshot-1").IsEnabled,"search by complete snapshot version id finds the enabled row");
            search.Text="NO-SUCH-343";Pump343();
            Check343Wizard.That(GroupExpanders343(plan).Count==0&&Texts343(plan).Contains("没有匹配的版本。可调整关键词，或在版本号完整匹配时继续。"),"unmatched search shows the real empty result message");
            search.Text="";Pump343();
            Check343Wizard.That(GroupExpanders343(plan).Count==5,"clearing the search restores all five groups");
            ClickButton343(FindTagButton343(plan,"1.21.1"));
            Check343Wizard.That(!Texts343(plan).Contains("请选择一个版本，或输入关键词筛选完整列表。")&&Button343(foot,"下一步").IsEnabled,"selecting a supported release enables next on the catalog page");
            Click343(foot,"下一步");
            Check343Wizard.That(Texts343(overlay).Contains("选择加载器")&&Texts343(plan).Contains("已选游戏版本")&&Texts343(plan).Contains("1.21.1   ·   Minecraft Java 版"),"next advances to stage 2 with selected version and stage heading");
            var nameBox=Named343<TextBox>(plan,"WizardNameBox");
            Check343Wizard.That(nameBox!=null&&nameBox.Text.StartsWith("1.21.1-")&&nameBox.Text.Length==11,"auto title follows the selected version (version-dash-tag format)");
            string suffix=nameBox.Text.Substring(nameBox.Text.Length-4);
            Check343Wizard.That(!Button343(foot,"下一步").IsEnabled,"stage 2 next is disabled until a platform and loader are chosen");
            var forgeBtn=FindTagButton343(plan,"loader:Forge");var neoBtn=FindTagButton343(plan,"loader:NeoForge");var quiltBtn=FindTagButton343(plan,"loader:Quilt");var optiBtn=FindTagButton343(plan,"loader:OptiFine");var fabricBtn=FindTagButton343(plan,"loader:Fabric");var vanillaBtn=FindTagButton343(plan,"loader:Vanilla");
            Check343Wizard.That(!forgeBtn.IsEnabled&&Texts343(forgeBtn).Contains("不可选：")&&Texts343(forgeBtn).Contains("当前游戏版本没有已核准的 Forge 配对，无法创建 Forge 版本。"),"1.21.1 Forge button is grey with explicit reason");
            Check343Wizard.That(!optiBtn.IsEnabled&&Texts343(optiBtn).Contains("尚未接入当前版本引擎，暂不可选择。"),"OptiFine button is grey with reason");
            Check343Wizard.That(neoBtn.IsEnabled&&quiltBtn.IsEnabled&&fabricBtn.IsEnabled&&vanillaBtn.IsEnabled,"1.21.1 NeoForge/Quilt/Fabric/Vanilla are enabled");
            forgeBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump343();
            Check343Wizard.That(!Button343(foot,"下一步").IsEnabled&&!Texts343(plan).Contains("Forge   ·   已选"),"programmatic click on disabled Forge cannot select it");
            WizardFixture343.ArmFabricGate();
            ClickButton343(fabricBtn);Pump343();
            Check343Wizard.That(Texts343(plan).Contains("正在读取加载器版本…")&&Texts343(plan).Contains("Fabric 版本"),"Fabric selection shows real loader loading state");
            Check343Wizard.That(WizardFixture343.FabricEntered.Wait(5000),"Fabric task reached the offline gate");
            WizardFixture343.FabricMode="normal";WizardFixture343.ReleaseFabric();
            Wait343(delegate{return FindTagExpander343(plan,"loaderOptions")!=null;},6000,"Fabric loader options loaded");
            var loadExp=FindTagExpander343(plan,"loaderOptions");
            Check343Wizard.That(Header343(loadExp).Contains("展开可用版本")&&Header343(loadExp).Contains("3 项"),"Fabric options expander reports three stable compatible versions");
            Check343Wizard.That(FindTagButton343(loadExp,"loaderVersion:0.16.14")!=null&&FindTagButton343(loadExp,"loaderVersion:0.17.0")!=null&&FindTagButton343(loadExp,"loaderVersion:0.20.1")!=null&&FindTagButton343(loadExp,"loaderVersion:0.18.0")==null,"Fabric stable list excludes unstable 0.18.0 fixture entry");
            ClickButton343(FindTagButton343(loadExp,"loaderVersion:0.16.14"));
            Check343Wizard.That(nameBox.Text=="1.21.1-Fabric-0.16.14-"+suffix&&Button343(foot,"下一步").IsEnabled,"choosing loader version updates suggested title and enables next");
            Capture343(shell,pictures,"04-Wizard-Loaders");
            Click343(plan,"清除");
            Check343Wizard.That(nameBox.Text=="1.21.1-Fabric-"+suffix&&!Button343(foot,"下一步").IsEnabled&&FindTagExpander343(plan,"loaderOptions")!=null&&GroupButtons343(FindTagExpander343(plan,"loaderOptions")).Count==3,"clearing loader keeps the fetched list and disables next");
            ClickButton343(FindTagButton343(plan,"loaderVersion:0.20.1"));
            Check343Wizard.That(nameBox.Text=="1.21.1-Fabric-0.20.1-"+suffix&&Button343(foot,"下一步").IsEnabled,"loader version can be selected again after clearing");
            nameBox.Text="我的自定义实例";Pump343();
            Click343(foot,"上一步");
            Check343Wizard.That(Texts343(plan).Contains("版本目录：21 项")&&Button343(foot,"下一步").IsEnabled,"going back keeps the chosen version and catalog loaded");
            ClickButton343(FindTagButton343(plan,"1.20.1"));
            Click343(foot,"下一步");
            Check343Wizard.That(Texts343(plan).Contains("1.20.1   ·   Minecraft Java 版")&&nameBox.Text=="我的自定义实例","manual instance name is never overwritten by version change");
            var neoBtn2=FindTagButton343(plan,"loader:NeoForge");var forgeBtn2=FindTagButton343(plan,"loader:Forge");
            Check343Wizard.That(!neoBtn2.IsEnabled&&Texts343(neoBtn2).Contains("当前游戏版本没有已核准的 NeoForge 配对，无法创建 NeoForge 版本。")&&forgeBtn2.IsEnabled,"platform reasons update for 1.20.1: NeoForge grey, Forge enabled");
            ClickButton343(forgeBtn2);
            Wait343(delegate{return FindTagExpander343(plan,"loaderOptions")!=null;},6000,"Forge pins loaded");
            loadExp=FindTagExpander343(plan,"loaderOptions");
            Check343Wizard.That(Header343(loadExp).Contains("10 项")&&FindTagButton343(loadExp,"loaderVersion:47.4.0")!=null&&nameBox.Text=="我的自定义实例","Forge approved pins load offline and manual name survives platform change");
            ClickButton343(FindTagButton343(loadExp,"loaderVersion:47.4.0"));
            Check343Wizard.That(nameBox.Text=="我的自定义实例"&&Button343(foot,"下一步").IsEnabled,"manual name survives loader selection too");
            Click343(foot,"下一步");
            string confirm=Texts343(plan);
            Check343Wizard.That(confirm.Contains("确认创建")&&confirm.Contains("游戏版本：1.20.1")&&confirm.Contains("加载器：Forge 47.4.0")&&confirm.Contains("每个版本使用独立目录，默认不安装模组，也不关联服务器。")&&confirm.Contains("我的自定义实例")&&Texts343(overlay).Contains("确认并创建")&&Button343(foot,"创建版本")!=null,"stage 3 confirms exact version, loader, name and local-only creation note");
            var handoff=FirstCheckBox343(plan);
            Check343Wizard.That(handoff!=null&&handoff.IsEnabled&&handoff.IsChecked!=true,"non-Vanilla confirm enables opt-in handoff checkbox");
            handoff.IsChecked=true;Click343(foot,"上一步");Click343(foot,"下一步");
            handoff=FirstCheckBox343(plan);
            Check343Wizard.That(handoff.IsChecked==true&&handoff.IsEnabled,"handoff checkbox state survives confirm/back navigation");
            Capture343(shell,pictures,"05-Wizard-Confirm-Forge");
            Click343(foot,"取消");
            Check343Wizard.That(overlay.Visibility!=Visibility.Visible&&Count343(sandbox)==1,"cancelling at stage 3 closes wizard without creating an instance");

            // Session 2: empty manifest -> retry succeeds; cancel at stage 1 (catalog) leaves no instance.
            WizardFixture343.Mode="empty";
            w.NewInstanceWizard(false);Pump343();
            Wait343(delegate{return Texts343(plan).Contains("版本列表为空");},5000,"empty manifest state");
            Check343Wizard.That(Texts343(plan).Contains("官方清单没有返回任何版本，请稍后重试。")&&Button343(plan,"重试")!=null,"empty manifest shows explicit empty state with retry");
            Capture343(shell,pictures,"06-Wizard-Empty");
            WizardFixture343.Mode="normal";Click343(plan,"重试");
            Wait343(delegate{return Texts343(plan).Contains("版本目录：21 项");},6000,"empty retry loaded");
            Check343Wizard.That(GroupExpanders343(plan).Count==5,"retry after empty manifest renders the full catalog");
            Click343(foot,"取消");
            Check343Wizard.That(overlay.Visibility!=Visibility.Visible&&Count343(sandbox)==1,"cancel after empty-state retry creates nothing");

            // Session 3: manifest failure -> retry succeeds; cancel at stage 2 (catalog).
            WizardFixture343.Mode="fail";
            w.NewInstanceWizard(false);Pump343();
            Wait343(delegate{return Texts343(plan).Contains("无法读取版本");},5000,"manifest failure state");
            Check343Wizard.That(Texts343(plan).Contains("无法读取官方版本列表，请检查网络后重试。")&&Button343(plan,"重试")!=null,"manifest failure shows error state with retry");
            Capture343(shell,pictures,"07-Wizard-Error");
            WizardFixture343.Mode="normal";Click343(plan,"重试");
            Wait343(delegate{return Texts343(plan).Contains("版本目录：21 项");},6000,"failure retry loaded");
            Check343Wizard.That(GroupExpanders343(plan).Count==5,"retry after manifest failure loads all groups");
            Click343(foot,"取消");
            Check343Wizard.That(overlay.Visibility!=Visibility.Visible&&Count343(sandbox)==1,"cancel at catalog creates nothing");

            // Session 4: Fabric loader failure/retry, empty loader list, cancel during in-flight loader request.
            w.NewInstanceWizard(false);Pump343();
            Wait343(delegate{return Texts343(plan).Contains("版本目录：21 项");},6000,"session4 catalog loaded");
            ClickButton343(FindTagButton343(plan,"1.21.1"));Click343(foot,"下一步");
            Wait343(delegate{return Texts343(plan).Contains("已选游戏版本");},5000,"session4 stage2");
            WizardFixture343.FabricMode="fail";
            ClickButton343(FindTagButton343(plan,"loader:Fabric"));Pump343();
            Wait343(delegate{return Texts343(plan).Contains("无法读取加载器版本，请检查网络后重试。");},5000,"Fabric failure state");
            Check343Wizard.That(Button343(plan,"重试")!=null&&!Button343(foot,"下一步").IsEnabled,"Fabric failure shows error message, retry button and keeps next disabled");
            Capture343(shell,pictures,"08-Wizard-LoaderError");
            WizardFixture343.FabricMode="normal";Click343(plan,"重试");
            Wait343(delegate{return FindTagExpander343(plan,"loaderOptions")!=null;},6000,"Fabric retry loaded");
            Check343Wizard.That(GroupButtons343(FindTagExpander343(plan,"loaderOptions")).Count==3,"Fabric retry renders the three options again");
            WizardFixture343.FabricMode="empty";
            ClickButton343(FindTagButton343(plan,"loader:Fabric"));Pump343();
            Wait343(delegate{return Texts343(plan).Contains("当前游戏版本没有可用的加载器版本。可返回选择其他加载器或游戏版本。");},5000,"Fabric empty state");
            Check343Wizard.That(!Button343(foot,"下一步").IsEnabled&&FindTagExpander343(plan,"loaderOptions")==null,"empty Fabric list shows guidance and cannot advance");
            WizardFixture343.ArmFabricGate();
            ClickButton343(FindTagButton343(plan,"loader:Fabric"));Pump343();
            Check343Wizard.That(Texts343(plan).Contains("正在读取加载器版本…"),"reloading Fabric shows loading state");
            Check343Wizard.That(WizardFixture343.FabricEntered.Wait(5000),"second Fabric request reached offline gate");
            Click343(foot,"取消");
            Check343Wizard.That(overlay.Visibility!=Visibility.Visible&&Count343(sandbox)==1,"cancel at loader step during in-flight request creates nothing");
            WizardFixture343.FabricMode="normal";WizardFixture343.ReleaseFabric();Pump343();Pump343();
            Check343Wizard.That(Count343(sandbox)==1,"late loader response after cancel is ignored");

            // Session 5: Vanilla 26.4.1 creation (no loader, handoff disabled/unchecked, local only).
            WizardFixture343.Mode="normal";WizardFixture343.FabricMode="normal";
            w.NewInstanceWizard(false);Pump343();
            Wait343(delegate{return Texts343(plan).Contains("版本目录：21 项");},6000,"session5 catalog loaded");
            ClickButton343(FindTagButton343(plan,"26.4.1"));Click343(foot,"下一步");
            Wait343(delegate{return Texts343(plan).Contains("已选游戏版本");},5000,"session5 stage2");
            nameBox=Named343<TextBox>(plan,"WizardNameBox");
            ClickButton343(FindTagButton343(plan,"loader:Vanilla"));Pump343();
            Check343Wizard.That(Button343(foot,"下一步").IsEnabled,"Vanilla platform enables next without loader version");
            Click343(foot,"下一步");
            Check343Wizard.That(Texts343(plan).Contains("游戏版本：26.4.1")&&Texts343(plan).Contains("加载器：原版")&&Texts343(plan).Contains("原版版本直接使用官方版本，不启用本地文件接力。")&&Texts343(plan).Contains("选择版本与加载器不会自动创建版本或下载文件。"),"Vanilla confirm explains local-only no-download creation and handoff off");
            handoff=FirstCheckBox343(plan);
            Check343Wizard.That(handoff!=null&&!handoff.IsEnabled&&handoff.IsChecked!=true,"Vanilla confirm disables and unchecks handoff");
            Capture343(shell,pictures,"09-Wizard-Confirm-Vanilla");
            string vanillaName=nameBox.Text.Trim();int callsBefore=WizardFixture343.Calls;int countBefore=Count343(sandbox);
            Click343(foot,"创建版本");
            Wait343(delegate{return Count343(sandbox)==countBefore+1;},10000,"Vanilla instance created");
            Wait343(delegate{return w.shelfReport!=null&&w.shelfReport.Contains(vanillaName);},5000,"Vanilla creation task finished");
            Pump343();
            var vanilla=Profiles343(sandbox).First(x=>x.id!=existing.id);
            Check343Wizard.That(vanilla.name==vanillaName&&vanilla.mc=="26.4.1"&&vanilla.loader==""&&vanilla.external==""&&vanilla.handoff==false,"created Vanilla profile stores expected name/version/loader/handoff");
            Check343Wizard.That(WizardFixture343.Calls==callsBefore&&OnlyEmptyGameFolders343(sandbox,vanilla),"Vanilla creation makes no network requests and creates only empty mods/resourcepacks folders");

            // Session 6: Fabric 26.4.1 creation with 0.20.1 and opt-in handoff.
            w.NewInstanceWizard(false);Pump343();
            Wait343(delegate{return Texts343(plan).Contains("版本目录：21 项");},6000,"session6 catalog loaded");
            ClickButton343(FindTagButton343(plan,"26.4.1"));Click343(foot,"下一步");
            Wait343(delegate{return Texts343(plan).Contains("已选游戏版本");},5000,"session6 stage2");
            ClickButton343(FindTagButton343(plan,"loader:Fabric"));
            Wait343(delegate{return FindTagExpander343(plan,"loaderOptions")!=null;},6000,"session6 Fabric loaded");
            loadExp=FindTagExpander343(plan,"loaderOptions");
            Check343Wizard.That(GroupButtons343(loadExp).Count==1&&FindTagButton343(loadExp,"loaderVersion:0.20.1")!=null,"Fabric 26.4.1 lists only loader 0.20.1 from fixture");
            ClickButton343(FindTagButton343(loadExp,"loaderVersion:0.20.1"));
            Check343Wizard.That(Button343(foot,"下一步").IsEnabled,"Fabric 26.4.1 with valid loader enables next");
            Click343(foot,"下一步");
            Check343Wizard.That(Texts343(plan).Contains("游戏版本：26.4.1")&&Texts343(plan).Contains("加载器：Fabric 0.20.1"),"Fabric confirm shows exact selected version and loader");
            handoff=FirstCheckBox343(plan);
            handoff.IsChecked=true;Pump343();
            nameBox=Named343<TextBox>(plan,"WizardNameBox");string fabricName=nameBox.Text.Trim();
            Capture343(shell,pictures,"10-Wizard-Confirm-Fabric");
            callsBefore=WizardFixture343.Calls;countBefore=Count343(sandbox);
            Click343(foot,"创建版本");
            Wait343(delegate{return Count343(sandbox)==countBefore+1;},10000,"Fabric instance created");
            Wait343(delegate{return w.shelfReport!=null&&w.shelfReport.Contains(fabricName);},5000,"Fabric creation task finished");
            Pump343();
            var fabric=Profiles343(sandbox).First(x=>x.id!=existing.id&&x.id!=vanilla.id);
            Check343Wizard.That(fabric.name==fabricName&&fabric.mc=="26.4.1"&&fabric.loader=="0.20.1"&&fabric.external==""&&fabric.handoff==true,"created Fabric profile stores loader 0.20.1 and opt-in handoff");
            Check343Wizard.That(WizardFixture343.Calls==callsBefore&&OnlyEmptyGameFolders343(sandbox,fabric),"Fabric creation makes no network requests and creates only empty mods/resourcepacks folders");
            Capture343(shell,pictures,"11-AfterCreate");

            // Session 7: entry that requires a loader greys Vanilla with reason.
            w.NewInstanceWizard(true);Pump343();
            Wait343(delegate{return Texts343(plan).Contains("版本目录：21 项");},6000,"session7 catalog loaded");
            ClickButton343(FindTagButton343(plan,"1.21.1"));Click343(foot,"下一步");
            Wait343(delegate{return Texts343(plan).Contains("已选游戏版本");},5000,"session7 stage2");
            var vanillaRequired=FindTagButton343(plan,"loader:Vanilla");
            Check343Wizard.That(!vanillaRequired.IsEnabled&&Texts343(vanillaRequired).Contains("当前入口要求先选择加载器。"),"requireLoader entry disables Vanilla with explicit reason");
            Check343Wizard.That(FindTagButton343(plan,"loader:Fabric").IsEnabled,"requireLoader entry keeps Fabric enabled");
            Click343(foot,"取消");
            Check343Wizard.That(overlay.Visibility!=Visibility.Visible&&Count343(sandbox)==3,"cancel at requireLoader step creates nothing");

            // Session 8: duplicate name and blank name validation; cancel at stage 3 leaves counts unchanged.
            w.NewInstanceWizard(false);Pump343();
            Wait343(delegate{return Texts343(plan).Contains("版本目录：21 项");},6000,"session8 catalog loaded");
            ClickButton343(FindTagButton343(plan,"1.21.1"));Click343(foot,"下一步");
            Wait343(delegate{return Texts343(plan).Contains("已选游戏版本");},5000,"session8 stage2");
            nameBox=Named343<TextBox>(plan,"WizardNameBox");nameBox.Text="既有实例";Pump343();
            ClickButton343(FindTagButton343(plan,"loader:Vanilla"));Click343(foot,"下一步");
            Check343Wizard.That(Texts343(plan).Contains("确认创建")&&Texts343(plan).Contains("加载器：原版"),"session8 confirms duplicate candidate name");
            Click343(foot,"创建版本");Pump343();
            Check343Wizard.That(Texts343(plan).Contains("已有同名版本（包括归档）。请换个名称。")&&overlay.Visibility==Visibility.Visible&&Count343(sandbox)==3,"duplicate instance name is rejected with message and no creation");
            Capture343(shell,pictures,"12-Wizard-Validation");
            nameBox.Text="   ";Pump343();
            Click343(foot,"创建版本");Pump343();
            Check343Wizard.That(Texts343(plan).Contains("请输入版本名称。")&&overlay.Visibility==Visibility.Visible&&Count343(sandbox)==3,"blank instance name is rejected with message and no creation");
            Click343(foot,"取消");
            Check343Wizard.That(overlay.Visibility!=Visibility.Visible&&Count343(sandbox)==3,"cancelling after validation failures leaves existing instances untouched");

            Check343Wizard.That(all.Any(x=>x.Id=="1.20.6"&&x.Supported)&&all.Any(x=>x.Id=="1.20.4"&&x.Supported)&&all.Any(x=>x.Id=="1.19.4"&&x.Supported),"catalog keeps the full supported 1.19-1.20.6 and 1.21 range visible");
        } finally { Engine.LibraryOfflineReader=null; WizardFixture343.Reset(); }
    }

    static void Pump343(){
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
    }
    static void Capture343(Grid shell,string folder,string label){
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();Pump343();
        var bmp=new RenderTargetBitmap(1240,760,96,96,PixelFormats.Pbgra32);bmp.Render(shell);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var dest=File.Create(IO.Combine(folder,label+".png")))png.Save(dest);
    }
    static void Gather343(DependencyObject node,StringBuilder sb){
        if(node==null)return;
        var text=node as TextBlock;if(text!=null)sb.AppendLine(text.Text??"");
        var input=node as TextBox;if(input!=null){sb.AppendLine(input.Text??"");return;}
        var button=node as Button;if(button!=null){var label=button.Content as string;if(label!=null)sb.AppendLine(label);}
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)Gather343(child,sb);return;}
        var border=node as Border;if(border!=null){if(border.Child!=null)Gather343(border.Child,sb);return;}
        var content=node as ContentControl;if(content!=null){var str=content.Content as string;if(str!=null)sb.Append(str).Append('\n');var child=content.Content as DependencyObject;if(child!=null)Gather343(child,sb);return;}
        var decorator=node as Decorator;if(decorator!=null&&decorator.Child!=null)Gather343(decorator.Child,sb);
    }
    static string Texts343(DependencyObject root){
        var sb=new StringBuilder();Gather343(root,sb);return sb.ToString();
    }
    static Button Button343(DependencyObject node,string label){
        if(node==null)return null;
        var button=node as Button;if(button!=null&&(button.Content as string)==label)return button;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=Button343(child,label);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return Button343(border.Child,label);
        var content=node as ContentControl;if(content!=null)return Button343(content.Content as DependencyObject,label);
        var decorator=node as Decorator;if(decorator!=null)return Button343(decorator.Child,label);
        return null;
    }
    static void Click343(DependencyObject owner,string label){
        var button=Button343(owner,label);if(button==null)throw new Exception("missing button: "+label);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump343();
    }
    static void ClickButton343(Button button){
        if(button==null)throw new Exception("missing button by tag");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump343();
    }
    static void Wait343(Func<bool> condition,int milliseconds,string what){
        DateTime limit=DateTime.UtcNow.AddMilliseconds(milliseconds);
        while(DateTime.UtcNow<limit){
            Pump343();
            if(condition())return;
            Thread.Sleep(15);
        }
        throw new Exception("timeout waiting for "+what);
    }
    static T RecursiveTag343<T>(DependencyObject node,object tag) where T:FrameworkElement{
        if(node==null)return null;var hit=node as T;if(hit!=null&&Object.Equals(hit.Tag,tag))return hit;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var r=RecursiveTag343<T>(child,tag);if(r!=null)return r;}return null;}
        var border=node as Border;if(border!=null)return RecursiveTag343<T>(border.Child,tag);
        var content=node as ContentControl;if(content!=null)return RecursiveTag343<T>(content.Content as DependencyObject,tag);
        var decorator=node as Decorator;if(decorator!=null)return RecursiveTag343<T>(decorator.Child,tag);
        return null;
    }
    static Button FindTagButton343(DependencyObject root,string tag){return RecursiveTag343<Button>(root,tag);}
    static Expander FindTagExpander343(DependencyObject root,string tag){return RecursiveTag343<Expander>(root,tag);}
    static void CollectTags343<T>(DependencyObject node,string[] tags,List<T> found) where T:FrameworkElement{
        if(node==null)return;var self=node as T;if(self!=null&&self.Tag is string&&Array.IndexOf(tags,(string)self.Tag)>=0)found.Add(self);
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)CollectTags343<T>(child,tags,found);return;}
        var border=node as Border;if(border!=null){CollectTags343<T>(border.Child,tags,found);return;}
        var content=node as ContentControl;if(content!=null){CollectTags343<T>(content.Content as DependencyObject,tags,found);return;}
        var decorator=node as Decorator;if(decorator!=null)CollectTags343<T>(decorator.Child,tags,found);
    }
    static List<Expander> GroupExpanders343(DependencyObject root){
        var found=new List<Expander>();var all=new List<Expander>();CollectTags343<Expander>(root,new string[]{"group:latest","group:release","group:preview","group:legacy","group:aprilfools"},all);
        foreach(var e in all)if(e.Tag is string)found.Add(e);return found;
    }
    static string TagOf(FrameworkElement e){return (string)e.Tag;}
    static string Header343(Expander e){return Texts343(e.Header as DependencyObject);}
    static List<Button> GroupButtons343(Expander e){
        var result=new List<Button>();var panel=e.Content as Panel;if(panel!=null)foreach(UIElement c in panel.Children){var b=c as Button;if(b!=null)result.Add(b);}return result;
    }
    static T Named343<T>(DependencyObject node,string name) where T:FrameworkElement{
        if(node==null)return null;var self=node as T;if(self!=null&&self.Name==name)return self;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var r=Named343<T>(child,name);if(r!=null)return r;}return null;}
        var border=node as Border;if(border!=null)return Named343<T>(border.Child,name);
        var content=node as ContentControl;if(content!=null)return Named343<T>(content.Content as DependencyObject,name);
        var decorator=node as Decorator;if(decorator!=null)return Named343<T>(decorator.Child,name);
        return null;
    }
    static CheckBox FirstCheckBox343(DependencyObject node){
        if(node==null)return null;var self=node as CheckBox;if(self!=null)return self;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var r=FirstCheckBox343(child);if(r!=null)return r;}return null;}
        var border=node as Border;if(border!=null)return FirstCheckBox343(border.Child);
        var content=node as ContentControl;if(content!=null)return FirstCheckBox343(content.Content as DependencyObject);
        var decorator=node as Decorator;if(decorator!=null)return FirstCheckBox343(decorator.Child);
        return null;
    }
    static List<GameProfile> Profiles343(string root){int ignored;return Library.List(root,out ignored);}
    static int Count343(string root){int ignored;return Library.List(root,out ignored).Count;}
    static bool OnlyEmptyGameFolders343(string root,GameProfile p){
        string game=Library.Game(root,p);
        string[] files=Directory.GetFiles(game);
        string[] dirs=Directory.GetDirectories(game);
        Array.Sort(dirs);bool same=files.Length==0&&dirs.Length==2&&IO.GetFileName(dirs[0])=="mods"&&IO.GetFileName(dirs[1])=="resourcepacks";
        return same;
    }
}

static class WizardFixture343 {
    internal const string ManifestUrl="https://piston-meta.mojang.com/mc/game/version_manifest_v2.json";
    internal const string FabricPrefix="https://meta.fabricmc.net/v2/versions/loader/";
    internal const string QuiltPrefix="https://meta.quiltmc.org/v3/versions/loader/";
    internal static string Mode="normal";
    internal static string FabricMode="normal";
    internal static ManualResetEventSlim ManifestEntered;
    internal static ManualResetEventSlim ManifestRelease;
    internal static ManualResetEventSlim FabricEntered;
    internal static ManualResetEventSlim FabricRelease;
    internal static int Calls;
    internal static string ManifestText;
    internal static string FabricText;
    internal static string QuiltText;
    static WizardFixture343(){
        var rows=new List<string>();
        rows.Add(Row("26.4.1","release","2026-12-01T12:00:00+00:00"));
        rows.Add(Row("1.21.1","release","2024-08-08T12:00:00+00:00"));
        rows.Add(Row("1.21","release","2024-06-13T12:00:00+00:00"));
        rows.Add(Row("1.20.6","release","2024-04-29T12:00:00+00:00"));
        rows.Add(Row("1.20.4","release","2023-12-07T12:00:00+00:00"));
        rows.Add(Row("1.20.1","release","2023-06-12T12:00:00+00:00"));
        rows.Add(Row("1.19.4","release","2023-03-14T12:00:00+00:00"));
        rows.Add(Row("1.18.2","release","2022-02-28T12:00:00+00:00"));
        rows.Add(Row("1.12.2","release","2017-09-18T12:00:00+00:00"));
        rows.Add(Row("27.1","release","2027-05-01T12:00:00+00:00"));
        rows.Add(Row("26.4-snapshot-1","snapshot","2026-11-20T12:00:00+00:00"));
        rows.Add(Row("26.4.1-pre-1","snapshot","2026-11-25T12:00:00+00:00"));
        rows.Add(Row("26.4.1-rc-1","snapshot","2026-11-28T12:00:00+00:00"));
        rows.Add(Row("24w14a","snapshot","2024-04-03T12:00:00+00:00"));
        rows.Add(Row("1.21.1-pre1","snapshot","2024-08-01T12:00:00+00:00"));
        rows.Add(Row("a1.2.6","old_alpha","2010-12-20T12:00:00+00:00"));
        rows.Add(Row("b1.7.3","old_beta","2011-07-01T12:00:00+00:00"));
        rows.Add(Row("24w14potato","snapshot","2024-04-01T12:00:00+00:00"));
        rows.Add(Row("25w14craftmine","snapshot","2025-04-01T12:00:00+00:00"));
        rows.Add(Row("15w14a","snapshot","2015-04-01T12:00:00+00:00"));
        rows.Add(Row("3D Shareware v1.34","snapshot","2019-04-01T12:00:00+00:00"));
        ManifestText="{\"latest\":{\"release\":\"26.4.1\",\"snapshot\":\"26.4-snapshot-1\"},\"versions\":["+String.Join(",",rows.ToArray())+"]}";
        FabricText="[{\"loader\":{\"version\":\"0.16.14\",\"stable\":true}},{\"loader\":{\"version\":\"0.17.0\",\"stable\":true}},{\"loader\":{\"version\":\"0.18.0\",\"stable\":false}},{\"loader\":{\"version\":\"0.20.1\",\"stable\":true}}]";
        QuiltText="[{\"loader\":{\"version\":\"0.26.4\"}},{\"loader\":{\"version\":\"0.19.0\"}}]";
    }
    static string Row(string id,string type,string time){
        return "{\"id\":\""+id+"\",\"type\":\""+type+"\",\"releaseTime\":\""+time+"\"}";
    }
    internal static void Reset(){Mode="normal";FabricMode="normal";ManifestEntered=null;ManifestRelease=null;FabricEntered=null;FabricRelease=null;Calls=0;}
    internal static void ArmManifestGate(){ManifestEntered=new ManualResetEventSlim(false);ManifestRelease=new ManualResetEventSlim(false);Mode="gate";}
    internal static void ReleaseManifest(){var r=ManifestRelease;if(r!=null)r.Set();ManifestEntered=null;ManifestRelease=null;}
    internal static void ArmFabricGate(){FabricEntered=new ManualResetEventSlim(false);FabricRelease=new ManualResetEventSlim(false);FabricMode="gate";}
    internal static void ReleaseFabric(){var r=FabricRelease;if(r!=null)r.Set();FabricEntered=null;FabricRelease=null;}
    internal static string Hook(string url){
        Interlocked.Increment(ref Calls);
        if(url==ManifestUrl){
            string m=Mode;
            if(m=="gate"){
                ManualResetEventSlim en=ManifestEntered;ManualResetEventSlim rel=ManifestRelease;
                if(en!=null)en.Set();if(rel!=null)rel.Wait(15000);return ManifestText;
            }
            if(m=="fail")throw new IOException("fixture manifest failure");
            if(m=="empty")return "{\"latest\":{},\"versions\":[]}";
            return ManifestText;
        }
        if(url.StartsWith(FabricPrefix,StringComparison.Ordinal)){
            string m=FabricMode;
            if(m=="gate"){
                ManualResetEventSlim en=FabricEntered;ManualResetEventSlim rel=FabricRelease;
                if(en!=null)en.Set();if(rel!=null)rel.Wait(15000);return FabricText;
            }
            if(m=="fail")throw new IOException("fixture fabric failure");
            if(m=="empty")return "[]";
            return FabricText;
        }
        if(url.StartsWith(QuiltPrefix,StringComparison.Ordinal))return QuiltText;
        throw new IOException("offline fixture has no response for "+url);
    }
}

static class Check343Wizard {
    static int n;
    internal static void That(bool condition,string what){
        if(!condition)throw new Exception(what);n++;Console.WriteLine("PASS "+what);
    }
    internal static void Rejects(Action run,string what){
        try{run();}catch(InvalidDataException){That(true,what);return;}
        throw new Exception(what+" unexpectedly accepted");
    }
    [STAThread] public static int Main(string[] args){
        try{
            var app=new Application();
            System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            app.DispatcherUnhandledException+=delegate(object s,DispatcherUnhandledExceptionEventArgs e){Console.Error.WriteLine("DISPATCHER-UNHANDLED "+e.Exception.GetType().FullName+" :: "+e.Exception.Message+"\n"+e.Exception.StackTrace);e.Handled=true;};
            AppDomain.CurrentDomain.UnhandledException+=delegate(object s,UnhandledExceptionEventArgs e){var ex=e.ExceptionObject as Exception;Console.Error.WriteLine("APP-UNHANDLED "+(ex!=null?ex.GetType().FullName:"?")+" :: "+(ex!=null?ex.Message:""));};
            TaskScheduler.UnobservedTaskException+=delegate(object s,UnobservedTaskExceptionEventArgs e){Console.Error.WriteLine("TASK-UNOBSERVED "+e.Exception.GetType().FullName+" :: "+e.Exception.Message);e.SetObserved();};
            MainWindow.Test343Wizard(args[0],args[1],args[2]);
            Console.WriteLine("Total "+n);return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
}
