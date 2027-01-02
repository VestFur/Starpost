using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
namespace Starpost {
sealed partial class MainWindow {
    Engine.LibraryVersionInfo[] catalog360;
    string catalogError="",catalogQuery="",catalogPick="";
    bool catalogReverse,catalogLoading;
    int catalogPage,catalogFilter;
    async void LoadCatalog(){
        if(catalogLoading)return;
        catalogLoading=true;catalogError="";
        try{catalog360=await Task.Run(()=>Engine.LibraryCatalog(CancellationToken.None));}
        catch{catalogError=L("版本列表读取失败，请检查网络。","Could not load the catalog. Check your connection.");}
        finally{catalogLoading=false;}
        if(IsLoaded&&!OverlayVisible&&work==null&&tab==8&&downloadSection=="game"&&downloadMode350!="local")DownloadPagePro();
    }
    void Catalog360(){
        if(catalog360==null){
            if(catalogError==""){
                Add(Body,Line(L("正在读取版本…","Loading versions…"),15,Palette.Muted()));LoadCatalog();
            }else Setting(Body,catalogError,null,Act("catalog.retry",L("重试","Retry"),()=>{catalogError="";DownloadPagePro();},"secondary"));
            return;
        }
        int skipped;var installed=Library.List(GameRoot,out skipped).Where(x=>!x.archived).ToList();
        var panel=new StackPanel();Add(Body,ListPlate(panel));
        var header=new DockPanel{Margin=new Thickness(4,8,4,4)};Add(panel,header);
        var rows=new StackPanel();
        var footer=new DockPanel{Margin=new Thickness(3,7,3,6)};
        const int pageSize=12;
        Action render=null;
        var count=Line("",13,Palette.Muted());count.VerticalAlignment=VerticalAlignment.Center;
        var next=Act("catalog.next",L("下一页","Next"),()=>{catalogPage++;render();});
        var prev=Act("catalog.prev",L("上一页","Back"),()=>{catalogPage--;render();});
        AtRight(footer,Tools(prev,next));Add(footer,count);
        var choose=Act("catalog.create",L("选择加载器并新建","Loader & create"),()=>StartWizard(false,catalogPick),"primary");
        var detail=Line("",14,Palette.Text(),true);detail.VerticalAlignment=VerticalAlignment.Center;
        var bar=new DockPanel{Margin=new Thickness(6,8,6,6)};AtRight(bar,choose);Add(bar,detail);
        var order=Act("catalog.order",catalogReverse?"↑":"↓",()=>{catalogReverse=!catalogReverse;catalogPage=0;render();});
        AtRight(header,order);
        AtRight(header,Choice("catalog.type",new[]{L("正式版","Releases"),L("快照","Snapshots"),L("全部","All")},catalogFilter,109,i=>{catalogFilter=i;catalogPage=0;render();}));
        var search=SearchField("catalog",catalogQuery,L("版本号或 Java","Version or Java"),q=>{catalogQuery=q;catalogPage=0;render();},out objectQuery);
        search.Margin=new Thickness(0,0,9,0);Add(header,search);Add(panel,Rule(bar,5));Add(panel,rows);Add(panel,footer);
        render=()=>{
            order.Content=catalogReverse?"↑":"↓";order.ToolTip=catalogReverse?L("旧版在前","Oldest first"):L("新版在前","Newest first");
            rows.Children.Clear();
            var filtered=catalog360.Where(x=>catalogFilter==2||catalogFilter==0&&x.Type=="release"&&x.Supported||catalogFilter==1&&x.Snapshot)
                .Where(x=>(x.Id+(x.Supported?" Java "+Engine.MajorFor(x.Id):"")).IndexOf(catalogQuery.Trim(),StringComparison.OrdinalIgnoreCase)>=0)
                .OrderByDescending(x=>x.ReleaseTime,StringComparer.Ordinal).ToArray();
            if(catalogReverse)Array.Reverse(filtered);
            int pages=Math.Max(1,(filtered.Length+pageSize-1)/pageSize);
            catalogPage=Math.Max(0,Math.Min(pages-1,catalogPage));prev.IsEnabled=catalogPage>0;next.IsEnabled=catalogPage+1<pages;
            count.Text=(catalogPage+1)+" / "+pages+"   ·   "+filtered.Length+L(" 项"," items");
            if(catalogPick==""&&filtered.Length>0)catalogPick=filtered.Where(x=>x.Supported).Select(x=>x.Id).FirstOrDefault()??"";
            choose.IsEnabled=filtered.Any(x=>x.Id==catalogPick&&x.Supported);
            detail.Text=choose.IsEnabled?"Minecraft  "+catalogPick:L("请选择版本","Select a version");
            foreach(var v in filtered.Skip(pageSize*catalogPage).Take(pageSize)){
                var pick=v;var row=Act("version."+v.Id,v.Id,()=>{catalogPick=pick.Id;render();});
                row.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                var inner=new DockPanel{Margin=new Thickness(5,5,4,5)};
                int n=installed.Count(x=>x.mc==v.Id);
                AtRight(inner,Line(!v.Supported?L("不支持","Unsupported"):n==0?L("未安装","Not installed"):n+L(" 个版本"," in library"),13,Palette.Muted()));
                if(v.Supported){var java=Line("Java "+Engine.MajorFor(v.Id),13,Palette.Muted());java.Width=83;AtRight(inner,java);}
                Add(inner,Line((catalogPick==v.Id?"✓   ":"")+v.Id,15,catalogPick==v.Id?Palette.AccentText():Palette.Text(),true));
                row.Content=inner;row.IsEnabled=v.Supported;row.ToolTip=v.Supported?v.Id:I18n.T(v.Reason);
                Add(rows,Rule(row,2));
            }
            if(filtered.Length==0)Add(rows,Rule(Line(L("没有匹配的版本","No matching versions"),14,Palette.Muted()),14));
        };
        render();
    }
}
}
