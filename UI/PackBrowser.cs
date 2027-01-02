using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Starpost {
sealed partial class MainWindow {
    sealed class PackBrowserState {
        internal string Query="", Game="", Loader="", Sort="relevance";
        internal int Offset=0, Total=0;
        internal PackSearchPage Page;
        internal PackSearchHit Detail;
        internal PackVersion[] Versions;
        internal string DetailGame="", DetailLoader="", DetailError, Error;
        internal bool LoadingVersions=false;
        internal bool Searching=false;
        internal CancellationTokenSource SearchCancel, VersionCancel;
        internal int SearchGeneration=0, VersionGeneration=0;
    }
    readonly PackBrowserState packState=new PackBrowserState();
    static readonly string[] PackLoaderKeys={"","fabric","forge","neoforge","quilt"};
    static readonly string[] PackSortKeys={"relevance","downloads","follows","newest","updated"};

    static string PackBytes(long bytes){
        if(bytes>=10485760L*1024L)return (bytes/1073741824.0).ToString("0.0",CultureInfo.InvariantCulture)+" GiB";
        return (bytes/1048576.0).ToString("0.0",CultureInfo.InvariantCulture)+" MiB";
    }
    static string PackDate(string value){
        DateTimeOffset when;
        if(DateTimeOffset.TryParse(value??"",CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal,out when))return when.ToLocalTime().ToString("yyyy-MM-dd");
        return "";
    }
    static Border PackArt(string iconUrl,string title,double size){
        var grid=new Grid{Width=size,Height=size,ClipToBounds=true,Background=Palette.AccentSoft()};
        string initial="?";
        if(!String.IsNullOrEmpty(title)){initial=title.Substring(0,1).ToUpperInvariant();}
        var fallback=I18n.Raw(HomeText(initial,size*0.36,Palette.AccentDeep(),true,false)); fallback.HorizontalAlignment=HorizontalAlignment.Center;fallback.VerticalAlignment=VerticalAlignment.Center;
        grid.Children.Add(fallback);
        if(!String.IsNullOrEmpty(iconUrl)){
            try{
                var bmp=new BitmapImage();bmp.BeginInit();bmp.UriSource=new Uri(iconUrl,UriKind.Absolute);bmp.DecodePixelWidth=(int)Math.Max(32,size*2);bmp.CreateOptions=BitmapCreateOptions.IgnoreColorProfile;bmp.EndInit();
                var img=new Image{Source=bmp,Stretch=Stretch.UniformToFill};grid.Children.Add(img);
            }catch(NotSupportedException){}
            catch(UriFormatException){}
        }
        return new Border{Width=size,Height=size,CornerRadius=new CornerRadius(12),ClipToBounds=true,Child=grid};
    }
    static Border PackTag(string text){
        return new Border{Background=Palette.CardAlt(),BorderBrush=Palette.Border(),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(9),Padding=new Thickness(8,3,8,3),Margin=new Thickness(0,0,6,6),Child=I18n.Raw(HomeText(text,11,Palette.Muted()))};
    }
    void RenderPackBrowser(Panel host){
        var st=packState;
        if(st.Detail!=null){RenderPackDetail(host);return;}
        var actions=new WrapPanel();actions.Children.Add(HomeButton("浏览本地导入",()=>SetDownloadMode350("local"),true));
        Add(host,ProCard("整合包","从 Modrinth 检索公开整合包，按游戏版本和加载器筛选；也可导入本机 .mrpack、ZIP、已有版本或服主清单。下载前先确认来源、版本、大小与兼容信息。",actions));
        var filters=new WrapPanel();
        var query=new TextBox{Text=st.Query,Width=230,MinHeight=36,FontSize=14,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(9,0,9,0),Background=Palette.Field(),Foreground=Palette.Text(),CaretBrush=Palette.Text(),BorderBrush=Palette.Border(),BorderThickness=new Thickness(1),Margin=new Thickness(0,4,0,0),ToolTip=I18n.T("按名称、简介或主题搜索")};
        var queryGroup=new StackPanel{Margin=new Thickness(0,0,8,8)};Add(queryGroup,HomeText(I18n.T("搜索名称、简介或主题"),12,Palette.Muted(),true));queryGroup.Children.Add(query);
        query.KeyDown+=(s,e)=>{if(e.Key==Key.Enter)PackSearch(query.Text,"","","relevance",0);};
        filters.Children.Add(queryGroup);
        var game=ThemedCombo(new ComboBox{IsEditable=true,Text=st.Game.Length==0?I18n.T("全部版本"):st.Game,MinWidth=138,FontSize=14,MinHeight=34,Padding=new Thickness(8,5,8,5),ItemsSource=new[]{"26.4.1","26.3","26.2","1.21.5","1.21.1","1.20.6","1.20.1","1.19.4"},Margin=new Thickness(0,0,8,8),ToolTip=I18n.T("游戏版本筛选；留空或选择全部版本")});
        filters.Children.Add(game);
        var loaders=new[]{"全部加载器","Fabric","Forge","NeoForge","Quilt"};int li=Math.Max(0,Array.IndexOf(PackLoaderKeys,st.Loader??""));
        var loader=ProCombo(loaders,li,i=>{});
        filters.Children.Add(loader);
        var sorts=new[]{"相关度","下载量","关注数","最新发布","最近更新"};int si=Math.Max(0,Array.IndexOf(PackSortKeys,st.Sort??"relevance"));
        var sort=ProCombo(sorts,si,i=>{});
        filters.Children.Add(sort);
        var row=new WrapPanel();
        Action runSearch=()=>{
            string g=(game.Text??"").Trim();if(g==I18n.T("全部版本"))g="";
            int sl=loader.SelectedIndex>=0?loader.SelectedIndex:0;int so=sort.SelectedIndex>=0?sort.SelectedIndex:0;
            PackSearch((query.Text??"").Trim(),g,PackLoaderKeys[Math.Max(0,Math.Min(sl,PackLoaderKeys.Length-1))],PackSortKeys[Math.Max(0,Math.Min(so,PackSortKeys.Length-1))],0);
        };
        row.Children.Add(HomeButton("搜索",runSearch,true));
        row.Children.Add(HomeButton("重置筛选",()=>PackSearch("","","","relevance",0),false));
        Add(host,HomeCard(new StackPanel{Children={filters,row}},new Thickness(16,14,16,6)));
        var page=st.Page;
        if(st.Error!=null){
            var retry=new WrapPanel();retry.Children.Add(HomeButton("重试",()=>PackSearch(st.Query,st.Game,st.Loader,st.Sort,st.Offset),true));
            var errorPanel=new StackPanel();Add(errorPanel,HomeText(I18n.T("在线检索未完成"),15,Palette.Bad(),true));Add(errorPanel,I18n.Raw(HomeText(st.Error,13,Palette.Muted())));Add(errorPanel,retry);
            Add(host,HomeCard(errorPanel));
            return;
        }
        if(page==null){
            Add(host,HomeCard(I18n.Raw(HomeText(I18n.T("正在获取 Modrinth 整合包列表…"),14,Palette.Muted()))));
            if(!st.Searching)Dispatcher.BeginInvoke(new Action(()=>{if(tab==2&&downloadSection=="pack"&&packState.Page==null&&packState.Detail==null&&!packState.Searching)PackSearch(packState.Query,packState.Game,packState.Loader,packState.Sort,packState.Offset);}));
            return;
        }
        Add(host,HomeText(I18n.T("搜索结果")+"   ·   "+page.Total+" "+I18n.T("项"),12,Palette.Subtle(),true));
        if(page.Hits.Length==0){
            var empty=new StackPanel();Add(empty,HomeText(I18n.T("没有找到符合条件的整合包。"),15,Palette.Text(),true));Add(empty,I18n.Raw(HomeText(I18n.T("可尝试更短的关键词、较新的游戏版本或清除加载器筛选。来源仅返回公开 Modrinth 项目。"),13,Palette.Muted())));Add(host,HomeCard(empty));
        }
        foreach(var hit in page.Hits){
            var item=hit;
            var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            var art=PackArt(item.IconUrl,item.Title,64);art.Margin=new Thickness(0,0,14,0);grid.Children.Add(art);
            var text=new StackPanel();Grid.SetColumn(text,1);grid.Children.Add(text);
            Add(text,I18n.Raw(HomeText(item.Title,17,Palette.Text(),true)));
            string by=I18n.T("作者")+"   "+(String.IsNullOrEmpty(item.Author)?I18n.T("未署名"):item.Author)+"   ·   "+I18n.T("发布时间")+"   "+(String.IsNullOrEmpty(PackDate(item.Updated))?"-":PackDate(item.Updated));
            Add(text,I18n.Raw(HomeText(by,12,Palette.Muted())));
            Add(text,I18n.Raw(HomeText(item.Description,13,Palette.Text())));
            string downloads=I18n.T("下载量")+"   "+String.Format(CultureInfo.CurrentCulture,"{0:N0}",item.Downloads)+"   ·   "+I18n.T("关注数")+"   "+String.Format(CultureInfo.CurrentCulture,"{0:N0}",item.Follows);
            Add(text,I18n.Raw(HomeText(downloads,12,Palette.Muted())));
            if(item.Categories.Length>0){var tags=new WrapPanel();tags.Margin=new Thickness(0,7,0,8);for(int i=0;i<item.Categories.Length&&i<6;i++)tags.Children.Add(PackTag(item.Categories[i]));Add(text,tags);}
            var open=new WrapPanel();open.Children.Add(HomeButton("查看详情与版本",()=>OpenPackDetail(item),true));Add(text,open);
            Add(host,HomeCard(grid));
        }
        int seen=page.Offset+page.Hits.Length;
        if(page.Offset>0||seen<page.Total){
            var nav=new WrapPanel();
            var prev=HomeButton("上一页",()=>PackSearch(st.Query,st.Game,st.Loader,st.Sort,Math.Max(0,page.Offset-PackDiscovery.PageSize)),false);prev.IsEnabled=page.Offset>0;nav.Children.Add(prev);
            int currentPage=page.Offset/PackDiscovery.PageSize+1,totalPages=page.Total>0?(page.Total+PackDiscovery.PageSize-1)/PackDiscovery.PageSize:1;
            var label=HomeText(I18n.IsEnglish?"Page "+currentPage+" / "+totalPages:"第 "+currentPage+" 页   /   "+totalPages,12,Palette.Muted());label.VerticalAlignment=VerticalAlignment.Center;label.Margin=new Thickness(0,0,10,8);nav.Children.Add(label);
            var next=HomeButton("下一页",()=>PackSearch(st.Query,st.Game,st.Loader,st.Sort,page.Offset+PackDiscovery.PageSize),false);next.IsEnabled=seen<page.Total;nav.Children.Add(next);
            Add(host,nav);
        }
    }
    void PackCancelVersionRequest(){
        var st=packState;st.VersionGeneration++;
        if(st.VersionCancel!=null){try{st.VersionCancel.Cancel();}catch{}st.VersionCancel=null;}
        st.LoadingVersions=false;
    }
    async void PackSearch(string query,string game,string loader,string sort,int offset){
        var st=packState;
        if(st.SearchCancel!=null){try{st.SearchCancel.Cancel();}catch{}st.SearchCancel=null;}
        PackCancelVersionRequest();
        var cts=new CancellationTokenSource();int gen=++st.SearchGeneration;st.SearchCancel=cts;st.Searching=true;
        st.Query=query??"";st.Game=(game??"").Trim();st.Loader=loader??"";st.Sort=sort??"relevance";st.Offset=offset;st.Detail=null;st.Error=null;st.Versions=null;st.Page=null;st.Total=0;
        if(tab==2&&downloadSection=="pack"&&!OverlayVisible)DownloadPagePro();
        try{
            PackSearchPage page=await Task.Run(()=>PackDiscovery.Search(st.Query,st.Game,st.Loader,st.Sort,st.Offset,cts.Token),cts.Token);
            if(cts.Token.IsCancellationRequested||st.SearchGeneration!=gen)return;
            st.Page=page;st.Offset=page.Offset;st.Total=page.Total;
        }catch(OperationCanceledException){return;}
        catch(Exception e){
            if(st.SearchGeneration!=gen)return;
            if(e is InvalidDataException||e is IOException)st.Error=e.Message;else st.Error=I18n.T("暂时无法连接 Modrinth，请检查网络后重试。");
        }finally{
            if(st.SearchGeneration==gen){st.Searching=false;if(ReferenceEquals(st.SearchCancel,cts))st.SearchCancel=null;}
            cts.Dispose();
        }
        if(st.SearchGeneration==gen&&tab==2&&downloadSection=="pack"&&st.Detail==null&&!OverlayVisible)DownloadPagePro();
    }
    void OpenPackDetail(PackSearchHit hit){
        packState.Detail=hit;packState.Versions=null;packState.DetailError=null;packState.DetailGame=packState.Game;packState.DetailLoader=packState.Loader;
        PackLoadVersions(hit,packState.DetailGame,packState.DetailLoader);
    }
    async void PackLoadVersions(PackSearchHit hit,string game,string loader){
        if(hit==null)return;
        var st=packState;
        if(st.VersionCancel!=null){try{st.VersionCancel.Cancel();}catch{}st.VersionCancel=null;}
        var cts=new CancellationTokenSource();int gen=++st.VersionGeneration;st.VersionCancel=cts;st.LoadingVersions=true;
        st.DetailGame=(game??"").Trim();st.DetailLoader=loader??"";st.DetailError=null;st.Versions=null;
        if(tab==2&&downloadSection=="pack"&&st.Detail==hit&&!OverlayVisible)DownloadPagePro();
        try{
            PackVersion[] versions=await Task.Run(()=>PackDiscovery.Versions(hit.ProjectId,st.DetailGame,st.DetailLoader,cts.Token),cts.Token);
            if(cts.Token.IsCancellationRequested||st.VersionGeneration!=gen||st.Detail!=hit)return;
            st.Versions=versions;
        }catch(OperationCanceledException){return;}
        catch(Exception e){
            if(st.VersionGeneration!=gen||st.Detail!=hit)return;
            st.DetailError=(e is InvalidDataException||e is IOException)?e.Message:I18n.T("暂时读不到版本资料，请稍后重试。");
        }finally{
            if(st.VersionGeneration==gen){st.LoadingVersions=false;if(ReferenceEquals(st.VersionCancel,cts))st.VersionCancel=null;}
            cts.Dispose();
        }
        if(st.VersionGeneration==gen&&st.Detail==hit&&tab==2&&downloadSection=="pack"&&!OverlayVisible)DownloadPagePro();
    }
    void RenderPackDetail(Panel host){
        var st=packState;var hit=st.Detail;
        var back=new WrapPanel();back.Children.Add(HomeButton("返回整合包列表",()=>{PackCancelVersionRequest();packState.Detail=null;DownloadPagePro();},false));Add(host,back);
        var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
        var art=PackArt(hit.IconUrl,hit.Title,84);art.Margin=new Thickness(0,0,16,0);grid.Children.Add(art);
        var text=new StackPanel();Grid.SetColumn(text,1);grid.Children.Add(text);
        Add(text,I18n.Raw(HomeText(hit.Title,24,Palette.Text(),true)));
        Add(text,I18n.Raw(HomeText(hit.Description,14,Palette.Text())));
        string source=I18n.T("来源")+"   Modrinth   ·   "+I18n.T("作者")+"   "+(String.IsNullOrEmpty(hit.Author)?I18n.T("未署名"):hit.Author)+"   ·   "+I18n.T("下载量")+"   "+String.Format(CultureInfo.CurrentCulture,"{0:N0}",hit.Downloads);
        Add(text,I18n.Raw(HomeText(source,12,Palette.Muted())));
        if(hit.Categories.Length>0){var tags=new WrapPanel();tags.Margin=new Thickness(0,7,0,0);for(int i=0;i<hit.Categories.Length;i++)tags.Children.Add(PackTag(hit.Categories[i]));Add(text,tags);}
        Add(host,HomeCard(grid));
        var filters=new WrapPanel();
        var game=ThemedCombo(new ComboBox{IsEditable=true,Text=st.DetailGame.Length==0?I18n.T("全部版本"):st.DetailGame,MinWidth=138,FontSize=14,MinHeight=34,Padding=new Thickness(8,5,8,5),ItemsSource=new[]{"26.4.1","26.3","26.2","1.21.5","1.21.1","1.20.6","1.20.1","1.19.4"},Margin=new Thickness(0,0,8,8),ToolTip=I18n.T("游戏版本筛选；留空或选择全部版本")});
        filters.Children.Add(game);
        int li=Math.Max(0,Array.IndexOf(PackLoaderKeys,st.DetailLoader??""));
        var loader=ProCombo(new[]{"全部加载器","Fabric","Forge","NeoForge","Quilt"},li,i=>{});
        filters.Children.Add(loader);
        var buttons=new WrapPanel();
        Action apply=()=>{
            string g=(game.Text??"").Trim();if(g==I18n.T("全部版本"))g="";
            int index=loader.SelectedIndex>=0?loader.SelectedIndex:0;PackLoadVersions(hit,g,PackLoaderKeys[Math.Max(0,Math.Min(index,PackLoaderKeys.Length-1))]);
        };
        buttons.Children.Add(HomeButton("筛选版本",apply,true));
        buttons.Children.Add(HomeButton("清除版本筛选",()=>PackLoadVersions(hit,"",""),false));
        var detailFilters=new StackPanel();Add(detailFilters,HomeText(I18n.T("按游戏版本与加载器筛选，再选择具体版本。"),13,Palette.Muted()));Add(detailFilters,filters);Add(detailFilters,HomeText(I18n.T("只列出带完整 .mrpack 文件、大小与 SHA-512 摘要的版本。"),12,Palette.Subtle()));Add(detailFilters,buttons);Add(host,HomeCard(detailFilters,new Thickness(16,14,16,6)));
        if(st.DetailError!=null){
            var retry=new WrapPanel();retry.Children.Add(HomeButton("重试",()=>PackLoadVersions(hit,st.DetailGame,st.DetailLoader),true));
            var errorPanel=new StackPanel();Add(errorPanel,HomeText(I18n.T("版本资料读取失败"),15,Palette.Bad(),true));Add(errorPanel,I18n.Raw(HomeText(st.DetailError,13,Palette.Muted())));Add(errorPanel,retry);Add(host,HomeCard(errorPanel));return;
        }
        if(st.Versions==null){Add(host,HomeCard(I18n.Raw(HomeText(I18n.T("正在读取版本列表…"),14,Palette.Muted()))));return;}
        if(st.Versions.Length==0){
            var empty=new StackPanel();Add(empty,HomeText(I18n.T("没有符合当前筛选条件的版本。"),15,Palette.Text(),true));Add(empty,I18n.Raw(HomeText(I18n.T("可清除版本筛选查看全部可用文件，或返回列表选择其他整合包。"),13,Palette.Muted())));Add(host,HomeCard(empty));return;
        }
        foreach(var version in st.Versions){
            var item=version;
            string kind=version.Type=="release"?I18n.T("正式"):version.Type=="beta"?I18n.T("测试"):I18n.T("早期预览");
            string title=version.VersionNumber;
            if(!String.Equals(version.Name,version.VersionNumber,StringComparison.OrdinalIgnoreCase)&&version.Name.Length>0)title+="   ·   "+version.Name;
            Add(host,I18n.Raw(HomeText(title,16,Palette.Text(),true)));
            string info=kind+"   ·   "+I18n.T("发布于")+"   "+(String.IsNullOrEmpty(PackDate(version.Date))?"-":PackDate(version.Date))+"   ·   "+PackBytes(version.Size)+"   ·   "+version.FileName;
            Add(host,I18n.Raw(HomeText(info,12,Palette.Muted())));
            string games=I18n.T("游戏版本")+"   "+(version.GameVersions.Length==0?"-":String.Join(", ",version.GameVersions));
            string loaders=I18n.T("加载器")+"   "+(version.Loaders.Length==0?"-":String.Join(", ",version.Loaders));
            var meta=new StackPanel();Add(meta,I18n.Raw(HomeText(games,12,Palette.Muted())));Add(meta,I18n.Raw(HomeText(loaders,12,Palette.Muted())));
            var actions=new WrapPanel();actions.Children.Add(HomeButton("选择此版本",()=>PackConfirmInstall(hit,item),true));Add(meta,actions);
            Add(host,HomeCard(meta,new Thickness(16,11,16,4)));
        }
    }
    void PackConfirmInstall(PackSearchHit hit,PackVersion version){
        PackDownloadInstall(hit,version);
    }
    void PackDownloadInstall(PackSearchHit hit,PackVersion version){
        if(preview){
            DialogStart("确认下载此整合包？","先下载并核对文件，再进入现有导入预览；不会直接写入已有版本或自动启动游戏。");
            TextLine(Dialog,I18n.T("整合包")+"   "+hit.Title,14,"#D0E3F9",3);
            TextLine(Dialog,I18n.T("版本")+"   "+version.VersionNumber+"   ·   "+(version.Type=="release"?I18n.T("正式"):version.Type=="beta"?I18n.T("测试"):I18n.T("早期预览")),14,"#D0E3F9",3);
            TextLine(Dialog,I18n.T("文件")+"   "+version.FileName+"   ·   "+PackBytes(version.Size),13,"#D0E3F9",3);
            TextLine(Dialog,I18n.T("来源")+"   Modrinth / cdn.modrinth.com",13,"#9DB2D4",3);
            TextLine(Dialog,I18n.T("下载后会校验文件大小与 SHA-512 摘要；兼容性以包内清单为准，导入预览会列出受支持的文件与限制。"),13,"#9DB2D4",3);
            DialogActions(ActionButton("取消",()=>{Dismiss();DownloadPagePro();}),ActionButton("下载并查看导入预览",Dismiss,true));
            return;
        }
        string cache=Path.Combine(Home,"cache","packs");string downloaded=null;
        RunTask("下载整合包 · "+hit.Title,async ct=>{
            bool proceed=await TaskConfirm("确认下载此整合包？","先下载并核对文件，再进入现有导入预览；不会直接写入已有版本或自动启动游戏。",delegate(StackPanel panel){
                TextLine(panel,I18n.T("整合包")+"   "+hit.Title,14,"#D0E3F9",3);
                TextLine(panel,I18n.T("版本")+"   "+version.VersionNumber+"   ·   "+(version.Type=="release"?I18n.T("正式"):version.Type=="beta"?I18n.T("测试"):I18n.T("早期预览")),14,"#D0E3F9",3);
                TextLine(panel,I18n.T("文件")+"   "+version.FileName+"   ·   "+PackBytes(version.Size),13,"#D0E3F9",3);
                TextLine(panel,I18n.T("来源")+"   Modrinth / cdn.modrinth.com",13,"#9DB2D4",3);
                TextLine(panel,I18n.T("下载后会校验文件大小与 SHA-512 摘要；兼容性以包内清单为准，导入预览会列出受支持的文件与限制。"),13,"#9DB2D4",3);
            },"下载并查看导入预览","取消","等待确认下载整合包",ct);
            if(!proceed)throw new OperationCanceledException(ct);
            ct.ThrowIfCancellationRequested();
            Progress("正在下载整合包",0);
            downloaded=await Task.Run(()=>PackDiscovery.Download(cache,hit,version,(done,total)=>{
                Dispatcher.BeginInvoke(new Action(()=>{if(currentTask!=null&&!ct.IsCancellationRequested)ProgressBytes(I18n.T("正在下载整合包")+"   "+hit.Title,done,total);}));
            },ct),ct);
            ct.ThrowIfCancellationRequested();
        },false,false,()=>{
            if(downloaded!=null)InspectInstance(downloaded,false,null,false);
        },true,"modrinth-pack",hit.ProjectId+"|"+version.FileName,"pack:"+hit.ProjectId+":"+version.Id);
    }
}
}
