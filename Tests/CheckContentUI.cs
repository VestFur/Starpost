using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using IO=System.IO.Path;

namespace Starpost {
sealed partial class MainWindow {
    MainWindow(Grid shell,string sandbox){
        preview=false;view=shell;Content=shell;distribution=new Distribution();
        prefs=new Preferences{folder=sandbox,servers=new List<ServerEntry>(),bundled=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="Bundled Demo",address="",version="",source=""},standalone=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="Standalone Demo",address="",version="",source=""}};
        tab=7;Width=1240;Height=760;ConnectLibrary();
        if(GameRoot!=sandbox)throw new IOException("sandbox not selected");
    }
    static void PumpCUI(){
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
    }
    static string SnapCUI(Grid shell,string folder,string label){
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();PumpCUI();
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();
        var bmp=new RenderTargetBitmap(1240,760,96,96,PixelFormats.Pbgra32);bmp.Render(shell);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        string path=IO.Combine(folder,label+".png");
        using(var dest=File.Create(path))png.Save(dest);
        return path;
    }
    static void ShowOnlineBottomCUI(MainWindow w){
        var scroll=w.UI<ScrollViewer>("DialogScroll");
        scroll.ScrollToVerticalOffset(scroll.ScrollableHeight);PumpCUI();
    }
    static void GatherCUI(DependencyObject node,StringBuilder sb){
        if(node==null)return;
        var text=node as TextBlock;if(text!=null)sb.AppendLine(text.Text??"");
        var button=node as Button;if(button!=null){var label=button.Content as string;if(label!=null)sb.AppendLine(label);}
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)GatherCUI(child,sb);return;}
        var border=node as Border;if(border!=null){if(border.Child!=null)GatherCUI(border.Child,sb);return;}
        var content=node as ContentControl;if(content!=null){var child=content.Content as DependencyObject;if(child!=null)GatherCUI(child,sb);return;}
        var decorator=node as Decorator;if(decorator!=null&&decorator.Child!=null)GatherCUI(decorator.Child,sb);
    }
    static string TextsCUI(UIElement root){var sb=new StringBuilder();GatherCUI(root,sb);return sb.ToString();}
    static string FooterCUI(MainWindow w){return TextsCUI(w.UI<StackPanel>("DialogFooter"));}
    static string TextsAllCUI(MainWindow w){var dlg=w.Dialog;return TextsCUI(dlg)+"\n"+FooterCUI(w);}
    static void ClickFooterCUI(MainWindow w,string label){ClickCUI(w.UI<StackPanel>("DialogFooter"),label);}
    static Button ButtonCUI(DependencyObject node,string label){
        if(node==null)return null;
        var button=node as Button;if(button!=null&&(button.Content as string)==label)return button;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=ButtonCUI(child,label);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return ButtonCUI(border.Child,label);
        var content=node as ContentControl;if(content!=null)return ButtonCUI(content.Content as DependencyObject,label);
        var decorator=node as Decorator;if(decorator!=null)return ButtonCUI(decorator.Child,label);
        return null;
    }
    static TextBox TextBoxCUI(DependencyObject node){
        if(node==null)return null;
        var box=node as TextBox;if(box!=null)return box;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=TextBoxCUI(child);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return TextBoxCUI(border.Child);
        var content=node as ContentControl;if(content!=null)return TextBoxCUI(content.Content as DependencyObject);
        var decorator=node as Decorator;if(decorator!=null)return TextBoxCUI(decorator.Child);
        return null;
    }
    static void ClickCUI(DependencyObject owner,string label){
        var button=ButtonCUI(owner,label);if(button==null)throw new Exception("missing button: "+label);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));PumpCUI();
    }
    static void WaitIdleCUI(MainWindow w){
        var watch=Stopwatch.StartNew();
        while(true){
            PumpCUI();
            if(w.work==null)break;
            if(watch.ElapsedMilliseconds>20000)throw new IOException("content task timed out");
            Thread.Sleep(15);
        }
        PumpCUI();PumpCUI();
    }
    static bool CjkCUI(char c){
        return (c>=0x2E80&&c<=0x9FFF)||(c>=0xAC00&&c<=0xD7AF)||(c>=0xF900&&c<=0xFAFF)||(c>=0x3000&&c<=0x303F)||(c>=0xFF00&&c<=0xFFEF);
    }
    static void NoCjkCUI(string text,string label){
        var found=new List<string>();
        for(int i=0;i<text.Length;i++)if(CjkCUI(text[i])){
            int start=i;while(start>0&&CjkCUI(text[start-1]))start++;
            int from=Math.Max(0,start-18);int len=Math.Min(58,text.Length-from);
            found.Add(text.Substring(from,len).Replace("\r"," ").Replace("\n"," | "));
            while(i<text.Length&&CjkCUI(text[i]))i++;
            if(found.Count>=24)break;
        }
        if(found.Count>0)throw new Exception(label+" contains CJK text: "+String.Join(" ||| ",found.ToArray()));
        CheckContentUI.That(true,label+" contains no Chinese text");
    }
    static GameProfile NewProfileCUI(string name,bool archived){
        return new GameProfile{id=Guid.NewGuid().ToString("N"),schema=1,mc="1.21.1",loader="0.16.14",name=name,memo=archived?"Archive fixture":"Play fixture",archived=archived};
    }
    static void PutTextCUI(string file,string text){
        Directory.CreateDirectory(IO.GetDirectoryName(file));
        File.WriteAllText(file,text,new UTF8Encoding(false));
    }
    static void ZipTextCUI(ZipArchive zip,string name,string text){
        var entry=zip.CreateEntry(name);using(var output=entry.Open()){byte[] data=new UTF8Encoding(false).GetBytes(text);output.Write(data,0,data.Length);}
    }
    static void MakeResourceZipCUI(string path){
        string folder=IO.GetDirectoryName(path);if(folder!=null)Directory.CreateDirectory(folder);
        using(var zip=ZipFile.Open(path,ZipArchiveMode.Create)){
            ZipTextCUI(zip,"pack.mcmeta","{\"pack\":{\"pack_format\":15,\"description\":\"fixture\"}}");
            ZipTextCUI(zip,"assets/demo.txt","fixture content");
        }
    }
    static void MakeShaderZipCUI(string path){
        string folder=IO.GetDirectoryName(path);if(folder!=null)Directory.CreateDirectory(folder);
        using(var zip=ZipFile.Open(path,ZipArchiveMode.Create))ZipTextCUI(zip,"shader.txt","fixture shader");
    }

    public static void TestContentUI(string file,string root,string pictures){
        Grid shell;using(var f=File.OpenRead(file))shell=(Grid)XamlReader.Load(f);
        var w=new MainWindow(shell,root);
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();
        string baseDir=IO.GetDirectoryName(root.TrimEnd('\\'));
        string fixtures=IO.Combine(baseDir,"fixtures");Directory.CreateDirectory(fixtures);
        string zipDemo=IO.Combine(fixtures,"Demo Pack.zip");MakeResourceZipCUI(zipDemo);
        string zipGlass=IO.Combine(fixtures,"Glass Pack.zip");MakeResourceZipCUI(zipGlass);
        string zipShader=IO.Combine(fixtures,"Soft Shader.zip");MakeShaderZipCUI(zipShader);
        string zipData=IO.Combine(fixtures,"World Data.zip");MakeResourceZipCUI(zipData);
        string zipSnow=IO.Combine(fixtures,"Snow Pack.zip");MakeResourceZipCUI(zipSnow);
        string dupDir=IO.Combine(fixtures,"duplicate");MakeResourceZipCUI(IO.Combine(dupDir,"Glass Pack.zip"));
        var p=NewProfileCUI("Demo",false);
        var proof=NewProfileCUI("Proof Demo",false);proof.packProof="proof-fixture";
        var archived=NewProfileCUI("Archived Demo",true);
        CancellationToken ct=CancellationToken.None;
        Library.Create(root,p,null,(s,v)=>{},ct);
        Library.Create(root,proof,null,(s,v)=>{},ct);
        Library.Create(root,archived,null,(s,v)=>{},ct);
        string game=Library.Game(root,p);
        string packs=IO.Combine(game,"resourcepacks");
        string shaders=IO.Combine(game,"shaderpacks");
        Directory.CreateDirectory(IO.Combine(game,"saves","WorldOne"));
        Directory.CreateDirectory(IO.Combine(game,"saves","WorldTwo"));

        w.prefs.libraryId=p.id;w.manageId=p.id;w.manageProProfile=p.id;w.manageProTab="data";w.RefreshUI();PumpCUI();
        var focus=w.UI<StackPanel>("GameFocus");
        CheckContentUI.That(ButtonCUI(focus,"内容中心")!=null&&ButtonCUI(focus,"复用本机资源")!=null&&ButtonCUI(focus,"模组")!=null,"data tab exposes content center, local assets and mods tab");
        ClickCUI(focus,"模组");focus=w.UI<StackPanel>("GameFocus");
        CheckContentUI.That(ButtonCUI(focus,"选择加载器")==null,"mods version keeps mod entry instead of loader picker");
        w.prefs.libraryId=proof.id;w.manageId=proof.id;w.manageProProfile=proof.id;w.manageProTab="data";w.RefreshUI();PumpCUI();
        focus=w.UI<StackPanel>("GameFocus");
        CheckContentUI.That(ButtonCUI(focus,"核对原包")!=null&&ButtonCUI(focus,"内容中心")!=null,"imported version keeps original-pack check beside content center");
        w.prefs.libraryId=p.id;w.manageId=p.id;w.manageProProfile=p.id;w.manageProTab="data";w.RefreshUI();PumpCUI();
        focus=w.UI<StackPanel>("GameFocus");
        ClickCUI(focus,"内容中心");
        CheckContentUI.That(w.OverlayVisible&&TextsAllCUI(w).Contains("内容中心  ·  Demo"),"content center opens from the content tab");

        string all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("资源包")&&all.Contains("光影")&&all.Contains("数据包"),"content center offers all three content types");
        CheckContentUI.That(all.Contains("本地内容")&&all.Contains("添加 ZIP 文件")&&all.Contains("添加文件夹")&&all.Contains("打开目录"),"local content actions are visible");
        CheckContentUI.That(all.Contains("尚无此类本地内容。"),"empty local list is explained");
        CheckContentUI.That(all.Contains("在线搜索  ·  Modrinth")&&all.Contains("输入名称或关键词后点击搜索。"),"online search area starts with a safe hint");
        CheckContentUI.That(ButtonCUI(w.Dialog,"添加 ZIP 文件").IsEnabled&&ButtonCUI(w.Dialog,"停用")==null,"editable instance enables local actions");

        w.ContentConfirmAddFiles(p,new[]{zipDemo});PumpCUI();
        all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("加入本地内容")&&all.Contains("Demo Pack.zip")&&all.Contains("确认添加"),"local ZIP confirmation lists the chosen file");
        ClickFooterCUI(w,"确认添加");WaitIdleCUI(w);
        all=TextsAllCUI(w);
        string demoInstalled=IO.Combine(packs,"Demo Pack.zip");
        CheckContentUI.That(File.Exists(demoInstalled),"confirmed local ZIP is installed");
        CheckContentUI.That(all.Contains("已加入 1 项资源包")&&all.Contains("Demo Pack"),"local ZIP result refreshes list and status");
        CheckContentUI.That(all.Contains("ZIP  ·  "+ContentSize(new FileInfo(demoInstalled).Length)+"  ·  已启用"),"local list shows type, size and state");
        ClickCUI(w.Dialog,"停用");
        CheckContentUI.That(File.Exists(demoInstalled+".disabled")&&!File.Exists(demoInstalled),"disabling renames the ZIP to .disabled");
        all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("已停用 Demo Pack")&&all.Contains("已停用")&&ButtonCUI(w.Dialog,"启用")!=null,"disabled state and feedback are shown");
        ClickCUI(w.Dialog,"启用");
        CheckContentUI.That(File.Exists(demoInstalled)&&!File.Exists(demoInstalled+".disabled"),"enabling restores the ZIP name");
        CheckContentUI.That(TextsAllCUI(w).Contains("已启用 Demo Pack"),"enable feedback is shown");
        ClickCUI(w.Dialog,"移除");all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("移除「Demo Pack.zip」？")&&all.Contains("确认移除"),"removal asks for confirmation");
        ClickFooterCUI(w,"取消");
        CheckContentUI.That(File.Exists(demoInstalled)&&!TextsAllCUI(w).Contains("确认移除"),"cancelled removal keeps the file and returns to content center");
        ClickCUI(w.Dialog,"移除");ClickFooterCUI(w,"确认移除");
        string removedRoot=IO.Combine(Library.Folder(root,p.id),"removed");
        CheckContentUI.That(!File.Exists(demoInstalled)&&Directory.Exists(removedRoot)&&Directory.EnumerateFiles(removedRoot,"Demo Pack.zip",SearchOption.AllDirectories).Any(),"removal moves the ZIP into the instance removed folder");
        all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("已移除 Demo Pack")&&all.Contains("尚无此类本地内容。"),"removed item disappears from the refreshed list");

        w.ContentConfirmAddFiles(p,new[]{zipGlass});PumpCUI();ClickFooterCUI(w,"确认添加");WaitIdleCUI(w);
        CheckContentUI.That(File.Exists(IO.Combine(packs,"Glass Pack.zip")),"second local ZIP is installed");
        string folder=IO.Combine(fixtures,"Folder Pack");
        PutTextCUI(IO.Combine(folder,"pack.mcmeta"),"{\"pack\":{\"pack_format\":15,\"description\":\"folder fixture\"}}");
        PutTextCUI(IO.Combine(folder,"assets","deep","info.txt"),"folder content");
        w.ContentConfirmAddFolder(p,folder);PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("加入文件夹「Folder Pack」？")&&all.Contains("文件夹会打包为 ZIP 后加入当前版本，原文件夹保留。"),"folder confirmation explains packing");
        ClickFooterCUI(w,"确认添加");WaitIdleCUI(w);all=TextsAllCUI(w);
        string folderZip=IO.Combine(packs,"Folder Pack.zip");
        CheckContentUI.That(File.Exists(folderZip)&&Directory.Exists(folder)&&File.Exists(IO.Combine(folder,"assets","deep","info.txt")),"folder is packed and added while the original stays");
        CheckContentUI.That(all.Contains("文件夹已打包并加入。")&&all.Contains("Folder Pack"),"folder add feedback and refreshed list are shown");
        using(var zip=ZipFile.OpenRead(folderZip))CheckContentUI.That(zip.GetEntry("pack.mcmeta")!=null&&zip.GetEntry("assets/deep/info.txt")!=null,"packed folder preserves its relative structure");
        PutTextCUI(IO.Combine(packs,"Legacy Folder","pack.mcmeta"),"{\"pack\":{\"pack_format\":15,\"description\":\"legacy folder\"}}");
        w.ContentCenterView(p);PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("Glass Pack")&&all.Contains("Folder Pack")&&all.Contains("Legacy Folder"),"local list shows all installed resource packs");
        CheckContentUI.That(all.Contains("文件夹  ·  —  ·  已启用"),"existing content folder is shown with folder tag and no size");
        CheckContentUI.That(!all.Contains("用户")&&!all.Contains("游戏库"),"content center copy avoids user and library wording");
        SnapCUI(shell,pictures,"ContentCenterLocal");

        ClickCUI(w.Dialog,"光影");all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("尚无此类本地内容。")&&all.Contains("在线搜索  ·  Modrinth")&&!all.Contains("Glass Pack"),"shader tab starts with its own empty list and search area");
        w.ContentConfirmAddFiles(p,new[]{zipShader});PumpCUI();ClickFooterCUI(w,"确认添加");WaitIdleCUI(w);all=TextsAllCUI(w);
        CheckContentUI.That(File.Exists(IO.Combine(shaders,"Soft Shader.zip")),"shader ZIP is added to shaderpacks");
        CheckContentUI.That(all.Contains("已加入 1 项光影包")&&all.Contains("Soft Shader"),"shader add result and refreshed list are shown");
        SnapCUI(shell,pictures,"ContentCenterShader");

        ClickCUI(w.Dialog,"数据包");PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("目标世界")&&all.Contains("数据包加入所选世界的 datapacks 目录。"),"data pack tab shows world selector help");
        var combo=w.Dialog.Children.OfType<ComboBox>().FirstOrDefault();
        CheckContentUI.That(combo!=null&&combo.Items.Count==2&&combo.Items.Cast<string>().OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(new[]{"WorldOne","WorldTwo"}),"world list comes from ContentPacks.Worlds");
        string first=(string)combo.SelectedItem;string second=combo.Items.Cast<string>().First(x=>x!=first);
        CheckContentUI.That(!String.IsNullOrEmpty(first),"first world is selected by default");
        w.ContentConfirmAddFiles(p,new[]{zipData});PumpCUI();ClickFooterCUI(w,"确认添加");WaitIdleCUI(w);all=TextsAllCUI(w);
        CheckContentUI.That(File.Exists(IO.Combine(game,"saves",first,"datapacks","World Data.zip")),"data pack is added to the selected world");
        CheckContentUI.That(!Directory.Exists(IO.Combine(game,"saves",second,"datapacks")),"other worlds are untouched");
        CheckContentUI.That(all.Contains("已加入 1 项数据包")&&all.Contains("World Data"),"data pack result refreshes the selected world list");
        SnapCUI(shell,pictures,"ContentCenterDataPack");
        var combo2=w.Dialog.Children.OfType<ComboBox>().FirstOrDefault();
        CheckContentUI.That(combo2!=null,"world selector survives the refresh");
        combo2.SelectedItem=second;PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(!all.Contains("World Data")&&all.Contains("尚无此类本地内容。"),"switching world refreshes the data pack list");
        var combo3=w.Dialog.Children.OfType<ComboBox>().FirstOrDefault();
        combo3.SelectedItem=first;PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("World Data"),"switching back shows the first world data pack");

        ClickCUI(w.Dialog,"资源包");PumpCUI();
        string lockPath=IO.Combine(game,"saves","WorldOne","session.lock");
        using(var hold=new FileStream(lockPath,FileMode.Create,FileAccess.ReadWrite,FileShare.None)){
            w.ContentCenterView(p);PumpCUI();all=TextsAllCUI(w);
            CheckContentUI.That(all.Contains("单人世界正在使用。请先关闭游戏再继续。"),"locked world shows the engine read-only message");
            CheckContentUI.That(!ButtonCUI(w.Dialog,"添加 ZIP 文件").IsEnabled&&!ButtonCUI(w.Dialog,"添加文件夹").IsEnabled,"locked world disables local add buttons");
            CheckContentUI.That(!ButtonCUI(w.Dialog,"停用").IsEnabled&&!ButtonCUI(w.Dialog,"移除").IsEnabled,"locked world disables entry actions");
        }
        w.ContentCenterView(p);PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(!all.Contains("单人世界正在使用")&&ButtonCUI(w.Dialog,"添加 ZIP 文件").IsEnabled,"closing the world restores editing");

        w.ContentCenter(archived);PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("版本已归档，内容仅供查看。恢复版本后才能更改。"),"archived instance shows a read-only notice");
        CheckContentUI.That(!ButtonCUI(w.Dialog,"添加 ZIP 文件").IsEnabled&&!ButtonCUI(w.Dialog,"添加文件夹").IsEnabled,"archived instance disables local add buttons");
        SnapCUI(shell,pictures,"ContentCenterArchived");

        w.ContentCenter(p);PumpCUI();
        var self=Process.GetCurrentProcess();w.games[p.id]=self;
        w.ContentCenterView(p);PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("版本正在运行，内容仅供查看。请先关闭游戏。"),"running instance shows a read-only notice");
        CheckContentUI.That(!ButtonCUI(w.Dialog,"添加 ZIP 文件").IsEnabled&&!ButtonCUI(w.Dialog,"停用").IsEnabled&&!ButtonCUI(w.Dialog,"移除").IsEnabled,"running instance disables local and entry actions");
        SnapCUI(shell,pictures,"ContentCenterRunning");
        w.games.Remove(p.id);self.Dispose();
        w.ContentCenterView(p);PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(!all.Contains("版本正在运行")&&ButtonCUI(w.Dialog,"添加 ZIP 文件").IsEnabled,"closed game restores content editing");

        string searchJson="{\"hits\":[{\"project_id\":\"AbCd1234\",\"project_type\":\"resourcepack\",\"title\":\"Clear Glass\",\"author\":\"Demo Author\",\"description\":\"A clean glass resource pack.\"},{\"project_id\":\"EfGh5678\",\"project_type\":\"resourcepack\",\"title\":\"Old Style\",\"author\":\"Second Author\",\"description\":\"A pack without a matching version.\"}]}";
        var hits=ContentPacks.ParseSearchJson(searchJson,ContentPackType.ResourcePack);
        CheckContentUI.That(hits.Length==2,"offline search fixture parses two projects");
        string sha=new string('a',128);
        string versionJson="[{\"id\":\"Vv123456\",\"project_id\":\"AbCd1234\",\"version_number\":\"1.2.3\",\"version_type\":\"release\",\"game_versions\":[\"1.21.1\"],\"loaders\":[\"minecraft\"],\"date_published\":\"2025-01-01T00:00:00Z\",\"files\":[{\"filename\":\"ClearGlass.zip\",\"url\":\"https://cdn.modrinth.com/data/AbCd1234/versions/Vv123456/ClearGlass.zip\",\"primary\":true,\"size\":2048,\"hashes\":{\"sha512\":\""+sha+"\"}}]}]";
        ContentPacks.ApplyVersionJson(hits[0],versionJson,ContentPackType.ResourcePack,"1.21.1");
        ContentPacks.ApplyVersionJson(hits[1],"[]",ContentPackType.ResourcePack,"1.21.1");
        CheckContentUI.That(hits[0].Ready&&hits[0].FileName=="ClearGlass.zip"&&hits[0].VersionNumber=="1.2.3"&&hits[0].Loader=="minecraft","offline version fixture fills a recommended file");
        CheckContentUI.That(!hits[1].Ready&&hits[1].Issue=="当前游戏版本没有可用文件。","offline version fixture marks an unavailable project");
        var page=new ContentSearchPage{Hits=hits,Offset=0,Limit=ContentPacks.PageSize,Total=2};
        w.ccProfileId=p.id;w.ccType=ContentPackType.ResourcePack;w.ccQuery="glass";w.ccOffset=0;w.ccPage=page;w.ccErrorZh=null;w.ccStatusZh=null;w.ContentCenterView(p);PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("搜索结果  ·  共 2 项")&&all.Contains("Clear Glass")&&all.Contains("作者：Demo Author"),"search result count and card text are shown");
        CheckContentUI.That(all.Contains("版本 1.2.3  ·  加载器 minecraft"),"search result shows version and loader");
        CheckContentUI.That(all.Contains("文件 ClearGlass.zip  ·  大小 2 KB"),"search result shows file name and size");
        CheckContentUI.That(all.Contains("SHA-512 摘要：已就绪")&&all.Contains("SHA-512 摘要：未提供"),"search result shows digest readiness");
        CheckContentUI.That(all.Contains("不可用：当前游戏版本没有可用文件。"),"unavailable project shows its issue");
        CheckContentUI.That(all.Contains("第 1 页")&&!ButtonCUI(w.Dialog,"上一页").IsEnabled&&!ButtonCUI(w.Dialog,"下一页").IsEnabled,"single page disables previous and next");
        CheckContentUI.That(ButtonCUI(w.Dialog,"下载此版本")!=null&&ButtonCUI(w.Dialog,"下载此版本").IsEnabled,"ready result offers download");
        ShowOnlineBottomCUI(w);SnapCUI(shell,pictures,"ContentCenterOnline");
        var paged=new ContentSearchPage{Hits=hits,Offset=6,Limit=ContentPacks.PageSize,Total=20};
        w.ccOffset=6;w.ccPage=paged;w.ContentCenterView(p);PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("第 2 页")&&ButtonCUI(w.Dialog,"上一页").IsEnabled&&ButtonCUI(w.Dialog,"下一页").IsEnabled,"multi-page results enable paging controls");

        I18n.Configure("en");w.RefreshUI();PumpCUI();w.ccPage=null;w.ccQuery="";w.ccOffset=0;w.ccType=ContentPackType.ResourcePack;w.ContentCenter(p);PumpCUI();all=TextsAllCUI(w);
        foreach(string expected in new[]{"Content center  ·  Demo","Resource packs","Shaders","Data packs","Local content","Add ZIP files","Add folder","Open folder","Glass Pack","Folder Pack","Legacy Folder","Folder  ·  —  ·  Enabled","Online search  ·  Modrinth","Search","Enter a name or keyword, then choose Search.","Find resource packs and shaders for Minecraft 1.21.1."})CheckContentUI.That(all.Contains(expected),"English content center shows "+expected);
        NoCjkCUI(all,"English content center");
        NoCjkCUI(TextsCUI(w.view),"English content center background");
        SnapCUI(shell,pictures,"ContentCenterEnglish");
        ClickCUI(w.Dialog,"Disable");all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("Disabled Folder Pack")&&ButtonCUI(w.Dialog,"Enable")!=null,"English disable action updates the list and feedback");
        ClickCUI(w.Dialog,"Enable");all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("Enabled Folder Pack")&&File.Exists(IO.Combine(packs,"Folder Pack.zip")),"English enable action restores the item");
        NoCjkCUI(all,"English after enable");

        var searchBox=TextBoxCUI(w.Dialog);CheckContentUI.That(searchBox!=null,"search box is present");
        searchBox.Text="";int beforeTasks=w.taskLog.Count;ClickCUI(w.Dialog,"Search");all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("Enter a name or keyword of 1 to 80 characters."),"English search validation is shown");
        CheckContentUI.That(w.taskLog.Count==beforeTasks&&w.work==null,"empty search stays offline without starting a task");
        NoCjkCUI(all,"English validation state");

        w.ccQuery="glass";w.ccOffset=0;w.ccPage=page;w.ccErrorZh=null;w.ccStatusZh=null;w.ContentCenterView(p);PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("Search results  ·  2 items")&&all.Contains("Clear Glass")&&all.Contains("Author: Demo Author"),"English search result header and author are shown");
        CheckContentUI.That(all.Contains("Version 1.2.3  ·  Loader minecraft")&&all.Contains("File ClearGlass.zip  ·  Size 2 KB"),"English result metadata is shown");
        CheckContentUI.That(all.Contains("SHA-512 digest: ready")&&all.Contains("SHA-512 digest: not provided"),"English digest status is shown");
        CheckContentUI.That(all.Contains("Unavailable: No files are available for the current game version."),"English unavailable issue is shown");
        CheckContentUI.That(all.Contains("Page 1")&&!ButtonCUI(w.Dialog,"Previous").IsEnabled&&!ButtonCUI(w.Dialog,"Next").IsEnabled,"English paging labels and state are shown");
        CheckContentUI.That(all.Contains("Download this version"),"English download button is shown");
        NoCjkCUI(all,"English online results");
        ShowOnlineBottomCUI(w);SnapCUI(shell,pictures,"ContentCenterOnlineEnglish");
        ClickCUI(w.Dialog,"Download this version");all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("Confirm download")&&all.Contains("Cancel")&&all.Contains("Author: Demo Author"),"English download confirmation is shown");
        CheckContentUI.That(all.Contains("Version 1.2.3  ·  Loader minecraft")&&all.Contains("File ClearGlass.zip  ·  Size 2 KB")&&all.Contains("SHA-512 digest: ready"),"English download confirmation repeats the file details");
        CheckContentUI.That(all.Contains("After download, size and SHA-512 are verified before writing to the current version.")&&w.work==null,"download confirmation does not start a network request");
        NoCjkCUI(all,"English download confirmation");
        SnapCUI(shell,pictures,"ContentCenterDownloadEnglish");
        ClickFooterCUI(w,"Cancel");all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("Search results  ·  2 items"),"cancelling download returns to the online results");

        w.ccPage=null;w.ccOffset=0;w.ccQuery="";w.ContentCenterView(p);PumpCUI();
        w.ContentConfirmAddFiles(p,new[]{IO.Combine(dupDir,"Glass Pack.zip")});PumpCUI();ClickFooterCUI(w,"Add selected");WaitIdleCUI(w);all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("This step did not finish"),"duplicate add reports the failure dialog");
        CheckContentUI.That(all.Contains("A file with the same name already exists. Move or disable it before adding: Glass Pack.zip"),"duplicate add engine message is localized");
        CheckContentUI.That(ButtonCUI(w.UI<StackPanel>("DialogFooter"),"Back to Play")!=null,"failed long task offers the standard back action");
        NoCjkCUI(all,"English task failure dialog");
        ClickFooterCUI(w,"Back to Play");

        string broken=IO.Combine(packs,"broken.zip.disabled");File.WriteAllText(broken,"not a zip");
        w.ContentCenterView(p);PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(ButtonCUI(w.Dialog,"Enable")!=null,"disabled invalid file appears in the list");
        ClickCUI(w.Dialog,"Enable");all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("The file is not a valid ZIP archive."),"engine validation error is localized");
        CheckContentUI.That(File.Exists(broken),"failed enable keeps the disabled file in place");
        NoCjkCUI(all,"English validation error state");
        File.Delete(broken);

        w.ContentConfirmAddFiles(p,new[]{zipSnow});PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("Add local content")&&all.Contains("Add selected"),"English add confirmation is shown");
        ClickFooterCUI(w,"Add selected");WaitIdleCUI(w);all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("Added 1 resource pack")&&all.Contains("Snow Pack"),"English add result and refreshed list are shown");
        CheckContentUI.That(File.Exists(IO.Combine(packs,"Snow Pack.zip")),"English add installs the ZIP");
        NoCjkCUI(all,"English after add");
        w.Dismiss();w.ShowTasks();PumpCUI();w.RefreshUI();PumpCUI();var taskPanel=w.UI<Grid>("TaskPanelHost");string taskText=TextsCUI(taskPanel);
        CheckContentUI.That(taskText.Contains("Adding content")&&taskText.Contains("Adding folder"),"English task center localizes content task titles");
        CheckContentUI.That(taskText.Contains("Completed")&&taskText.Contains("Incomplete"),"English task center localizes task states");
        CheckContentUI.That(taskText.Contains("A file with the same name already exists. Move or disable it before adding: Glass Pack.zip"),"English task center localizes the failure detail");
        NoCjkCUI(taskText,"English task center");
        ClickCUI(taskPanel,"Close");

        I18n.Configure("zh");w.RefreshUI();PumpCUI();w.ccPage=null;w.ccQuery="";w.ccOffset=0;w.ContentCenter(p);PumpCUI();all=TextsAllCUI(w);
        CheckContentUI.That(all.Contains("内容中心  ·  Demo")&&all.Contains("本地内容")&&all.Contains("Snow Pack"),"Chinese interface is restored");
        w.Dismiss();
    }
}
static class CheckContentUI {
    static int n;
    internal static void That(bool condition,string what){
        if(!condition)throw new Exception(what);
        n++;Console.WriteLine("PASS "+what);
    }
    [STAThread] public static int Main(string[] args){
        try{
            var app=new Application();
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            app.DispatcherUnhandledException+=(sender,ev)=>{
                Console.Error.WriteLine("DISPATCHER "+ev.Exception.GetType().FullName+": "+ev.Exception.Message);
                for(var inner=ev.Exception.InnerException;inner!=null;inner=inner.InnerException)Console.Error.WriteLine("INNER "+inner.GetType().FullName+": "+inner.Message);
                Console.Error.WriteLine("STACK "+ev.Exception.StackTrace);
                ev.Handled=true;
            };
            AppDomain.CurrentDomain.UnhandledException+=(sender,ev)=>{
                var ex=ev.ExceptionObject as Exception;
                Console.Error.WriteLine("UNHANDLED "+(ex==null?"unknown":ex.GetType().FullName+": "+ex.Message));
                if(ex!=null)Console.Error.WriteLine("STACK "+ex.StackTrace);
            };
            string baseDir=args[0];string root=IO.Combine(baseDir,"StarpostLocalFiles330");Directory.CreateDirectory(root);
            MainWindow.TestContentUI(args[1],root,args[2]);
            Console.WriteLine("Total "+n);
            return 0;
        }catch(Exception ex){
            Console.Error.WriteLine("FAIL "+ex.GetType().FullName+": "+ex.Message);
            Console.Error.WriteLine("STACK "+ex.StackTrace);
            Console.WriteLine("Total "+n);
            return 1;
        }
    }
}
}