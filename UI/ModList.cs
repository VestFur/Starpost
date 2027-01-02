using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Starpost {
sealed partial class MainWindow {
    Task<PersonalChoice[]> BrowseMods(ServerEntry item,ServerPack host,PersonalChoice[] initial,CancellationToken ct,bool library=false){
        var done=new TaskCompletionSource<PersonalChoice[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var draft=initial.ToList();
        ShowUI("PlanOverlay",true);UI<Grid>("LibraryView").IsEnabled=false;
        UI<Grid>("Header").IsEnabled=false;UI<Grid>("PlayView").IsEnabled=false;UI<Border>("ContentView").IsEnabled=false;
        var head=UI<StackPanel>("PlanHeader");var body=UI<StackPanel>("PlanBody");var foot=UI<StackPanel>("PlanFooter");
        var scroll=UI<ScrollViewer>("PlanScroll");
        head.Children.Clear();body.Children.Clear();foot.Children.Clear();
        var top=new DockPanel();
        var result=new Discovery[0];
        var linked=CancellationTokenSource.CreateLinkedTokenSource(ct);
        CancellationTokenSource fetch=null;
        int epoch=0,offset=0;bool mine=false;
        var registration=ct.Register(()=>done.TrySetCanceled());
        Action<bool> finish=ok=>{
            if(done.Task.IsCompleted)return;
            epoch++;linked.Cancel();registration.Dispose();Dismiss();
            done.TrySetResult(ok?draft.ToArray():null);
        };
        done.Task.ContinueWith(_=>linked.Dispose(),TaskScheduler.Default);
        modalBack=()=>finish(false);
        Right(top,ActionButton("取消",modalBack));
        Add(top,Copy("在线找模组",25,"#FFF7DF",true));Add(head,top);
        Add(head,Trimmed(item.name+"    /    "+Labels(host)+"    /    Modrinth 正式版",14,"#A6C8E6"));
        var tools=new DockPanel{Margin=new Thickness(0,14,0,10)};
        var query=new TextBox{MaxLength=80,Padding=new Thickness(14,8,12,8),FontSize=16,
            Background=Palette.Field(),Foreground=Palette.Text(),CaretBrush=Palette.Text(),
            BorderBrush=Ink("#42618A"),VerticalContentAlignment=VerticalAlignment.Center,
            ToolTip="输入模组名或英文关键词，按 Enter 搜索"};
        var tip=Copy("",14,"#F3CA85");var totals=Copy("",14,"#B4D8EF",true);
        var status=Copy("输入名称，在当前游戏版本下查找。仅发送搜索词、游戏版本和项目编号。",13,"#A0BDDD");
        var bottom=new DockPanel();
        var apply=ActionButton("检查依赖与变更",()=>finish(true),true);
        Right(bottom,apply);Add(bottom,totals);Add(foot,tip);Add(foot,bottom);
        Action<int> search=null;
        Action render=null;
        Action cancelFetch=()=>{epoch++;if(fetch!=null){fetch.Cancel();fetch=null;}};
        Func<StackPanel> card=()=>{
            var col=new StackPanel();
            Add(body,new Border{Background=Ink("#172D49"),CornerRadius=new CornerRadius(10),
                Padding=new Thickness(16,12,16,12),Margin=new Thickness(0,0,3,9),Child=col});
            return col;
        };
        Action count=()=>{
            totals.Text="本机自选   "+draft.Count(x=>x.active)+" 项启用     "+draft.Count(x=>!x.active)+" 项停用";
            totals.VerticalAlignment=VerticalAlignment.Center;
            tip.Text=library?"确认后加入当前版本。已安装的文件在版本「模组」中管理。":"只改本服。下一步核对必需前置、冲突和文件，确认前不会下载 JAR。";
        };
        render=()=>{
            if(done.Task.IsCompleted||ct.IsCancellationRequested)return;
            body.Children.Clear();count();
            if(mine){
                status.Text=library?"这些是本次待加入的项目。关闭本页将放弃本次选择。":"停用保留选择，移除只从列表撤下。旧目录和个人文件保留。";
                if(draft.Count==0)Add(card(),Copy("还没有自选项目。搜索后点「加入」，即可在这里管理。",15,"#BCD8F2"));
                foreach(var entry in draft){
                    var col=card();var row=new DockPanel();
                    var remove=ActionButton("移除",()=>{draft.Remove(entry);render();});
                    remove.Margin=new Thickness(8,0,0,0);Right(row,remove);
                    bool same=entry.game==host.Minecraft&&entry.loader==host.Loader;
                    var toggle=ActionButton(entry.active?"停用":"启用",()=>{entry.active=!entry.active;render();});
                    toggle.IsEnabled=same||entry.active;Right(row,toggle);
                    Add(row,I18n.Raw(Trimmed(entry.name,17,"#F5F7FF",true)));Add(col,row);
                    Add(col,Copy((entry.active?"已选":"已停用")+"   ·   "+entry.game+"   ·   Modrinth  "+entry.id+" / "+entry.version+
                        (same?"":"   ·   版本不同，请停用后重新搜索"),13,same?"#A5D9D5":"#FFCB94"));
                }
                return;
            }
            if(result.Length==0)Add(card(),Copy("试试地图、配方或性能工具的英文名称。找不到时请核对游戏版本与加载器。",15,"#BCD8F2"));
            foreach(var entry in result){
                var col=card();var row=new DockPanel();var prev=draft.FirstOrDefault(x=>x.id==entry.Id);
                bool current=prev!=null&&prev.active&&prev.version==entry.Version&&prev.game==host.Minecraft;
                var add=ActionButton(entry.Reason!=null?"不可选":current?"已加入":prev==null?"＋ 加入":"更新选择",()=>{
                    if(prev!=null)draft.Remove(prev);
                    draft.Add(new PersonalChoice{id=entry.Id,name=entry.Name,version=entry.Version,game=host.Minecraft,loader=host.Loader,active=true});render();
                });
                add.IsEnabled=!current&&entry.Reason==null&&(prev!=null||draft.Count<32);
                add.Foreground=Ink(add.IsEnabled?"#97F3CF":"#C2CDE1");add.Background=Ink(add.IsEnabled?"#185044":"#3B4C65");Right(row,add);
                Add(row,I18n.Raw(Trimmed(entry.Name,18,"#F6FAFF",true)));Add(col,row);
                Add(col,Copy((entry.Mode??"未核实")+"   ·   "+(entry.Number??"无匹配版本")+"   ·   "+entry.Author,14,"#AFD5EC"));
                var source=Trimmed("Modrinth   ·   "+entry.Id+(entry.Version==null?"":"   /   "+entry.Version),13,"#AFCDDF");
                source.ToolTip="https://modrinth.com/mod/"+entry.Id+(entry.Version==null?"":"/version/"+entry.Version);
                Add(col,source);if(entry.Reason!=null)Add(col,Copy(entry.Reason,13,"#F1C78F"));
            }
            if(result.Length>0||offset>0){
                var pages=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Center};
                if(offset>0)Add(pages,ActionButton("上一页",()=>search(offset-6)));
                if(result.Length==6)Add(pages,ActionButton("下一页",()=>search(offset+6)));
                Add(body,pages);
            }
        };
        search=async page=>{
            string text=query.Text.Trim();
            if(text==""){status.Text="请输入模组名或关键词。";query.Focus();return;}
            cancelFetch();mine=false;int current=epoch;
            var job=CancellationTokenSource.CreateLinkedTokenSource(linked.Token);fetch=job;
            body.Children.Clear();status.Text="正在核对匹配当前版本的正式发行与运行端别…";
            try{
                var rows=await Task.Run(()=>new Modrinth(host,job.Token).Search(text,page),job.Token);
                if(current!=epoch||done.Task.IsCompleted||job.IsCancellationRequested)return;
                result=rows;offset=page;status.Text="第 "+(1+page/6)+" 页   ·   "+(library?"双端项目用于单人游戏，联机需自行核对。":"不显示快照或测试版。双端项目请让服主先纳入清单。");
                render();scroll.ScrollToTop();
            }catch(Exception e){
                if(current==epoch&&!done.Task.IsCompleted&&!job.IsCancellationRequested)
                    status.Text=e is InvalidDataException?e.Message:"搜索暂时不可用，请稍后重试。";
            }finally{if(fetch==job)fetch=null;job.Dispose();}
        };
        query.KeyDown+=(s,e)=>{if(e.Key==Key.Enter){e.Handled=true;search(0);}};
        query.TextChanged+=(s,e)=>{cancelFetch();mine=false;result=new Discovery[0];offset=0;body.Children.Clear();status.Text="按 Enter 搜索当前关键词。";};
        Right(tools,ActionButton(library?"本次选择":"我的自选",()=>{cancelFetch();mine=true;render();scroll.ScrollToTop();}));
        var find=ActionButton("搜索",()=>search(0),true);find.Margin=new Thickness(8,0,8,0);Right(tools,find);
        Add(tools,query);Add(head,tools);Add(head,status);
        mine=draft.Count>0;render();scroll.ScrollToTop();query.Focus();return done.Task;
    }
}
}
