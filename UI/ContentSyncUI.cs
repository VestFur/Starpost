using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;

namespace Starpost {
sealed partial class MainWindow {
    // Offline test hooks: when null the real HTTPS download path runs.
    internal Func<string,byte[]> contentTestFetch;
    internal Func<ContentSync.ContentItem,byte[]> contentTestItemFetch;

    internal sealed class ContentSyncPlan {
        internal string ServerId,Release;
        internal ContentSync.ContentIndex Index;
        internal ContentSync.ContentChange[] Changes=new ContentSync.ContentChange[0];
        internal ContentSync.ContentChange[] Selected=new ContentSync.ContentChange[0];
    }
    internal sealed class ContentApplyReport {
        internal int Ok,Failed;
        internal bool Cancelled;
        internal string[] Failures=new string[0];
        internal string BackupDir;
        internal string Summary="";
    }

    internal static string ContentGroupFor(ContentSync.ContentItem item){
        if(item==null)return "其他";
        string kind=(item.Kind??"").Trim().ToLowerInvariant();
        string target=(item.Target??"").Replace('\\','/');
        if(kind=="mod"||kind=="mods"||target.StartsWith("mods/",StringComparison.OrdinalIgnoreCase))return "模组";
        if(kind=="config")return "配置";
        if(kind=="resourcepack")return "资源包";
        if(kind=="shaderpack")return "光影包";
        return "其他";
    }
    internal static string ContentKindLabel(string kind){
        string k=(kind??"").Trim().ToLowerInvariant();
        if(k=="mod"||k=="mods")return "模组";
        if(k=="config")return "配置";
        if(k=="resourcepack")return "资源包";
        if(k=="shaderpack")return "光影包";
        if(k=="files")return "其他";
        return "其他";
    }
    internal static string ContentStateLabel(string state){
        if(state==ContentSync.StateAdded)return "新增";
        if(state==ContentSync.StateUpdate)return "更新";
        if(state==ContentSync.StateMissing)return "缺失";
        if(state==ContentSync.StateLocalModified)return "本地已修改";
        return state??"";
    }
    static string ContentEnvelopeForSource(string source){
        try{
            if(String.IsNullOrEmpty(source))return null;
            string name=Path.GetFileName(source)??"";
            if(name.StartsWith("station-",StringComparison.Ordinal)&&name.EndsWith(".json",StringComparison.Ordinal))
                return Path.Combine(Path.GetDirectoryName(source),"envelope-"+name.Substring("station-".Length));
            if(name.StartsWith("envelope-",StringComparison.Ordinal)&&name.EndsWith(".json",StringComparison.Ordinal))return source;
        }catch{}
        return null;
    }
    static string ReadEnvelopeSchema(string json){
        try{
            var map=new JavaScriptSerializer{MaxJsonLength=ServerManifestChannel.Limit}.DeserializeObject(json) as Dictionary<string,object>;
            if(map==null)return null;
            object value;
            return map.TryGetValue("schema",out value)?value as string:null;
        }catch{return null;}
    }
    static Dictionary<string,string> ReadAppliedFlat(string gameRoot,string serverId,string release){
        try{
            string file=Path.Combine(gameRoot,"server-manifests",serverId,"applied-"+release+".json");
            if(!File.Exists(file))return null;
            var map=new JavaScriptSerializer{MaxJsonLength=ContentSync.MaxIndexBytes+65536}.DeserializeObject(File.ReadAllText(file,Encoding.UTF8)) as Dictionary<string,object>;
            if(map==null)return null;
            var result=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var pair in map){
                string hash=pair.Value as string;
                if(hash==null)return null;
                result[pair.Key]=hash;
            }
            return result;
        }catch{return null;}
    }
    // First sync (no library profile yet): preview against the last applied baseline, if any.
    internal static ContentSync.ContentChange[] PreviewContentChanges(string gameRoot,string serverId,ContentSync.ContentIndex index){
        Dictionary<string,string> baseline=ReadAppliedFlat(gameRoot,serverId,index.Release);
        var changes=new List<ContentSync.ContentChange>();
        ContentSync.ContentItem[] items=index.Items??new ContentSync.ContentItem[0];
        foreach(var item in items){
            bool known=baseline!=null&&baseline.ContainsKey(item.Id);
            changes.Add(new ContentSync.ContentChange{Item=item,State=known?ContentSync.StateMissing:ContentSync.StateAdded,Selected=true,LocalPath=null});
        }
        return changes.ToArray();
    }

    // v3 server manifest: verify, download and validate starpost.content/1, then diff.
    // Returns null for v1/v2 envelopes, so the existing flow stays untouched.
    internal async Task<ContentSyncPlan> PrepareContentSync(ServerEntry item,string directory,GameProfile profile,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if(item==null||String.IsNullOrEmpty(item.source))return null;
        string envelope=ContentEnvelopeForSource(item.source);
        if(envelope==null||!File.Exists(envelope))return null;
        string json;
        try{json=File.ReadAllText(envelope,Encoding.UTF8);}
        catch(IOException){return null;}
        catch(UnauthorizedAccessException){return null;}
        string schema=ReadEnvelopeSchema(json);
        if(schema!=ServerManifestChannel.Schema3)return null;
        string endpoint=item.address??"";
        ServerManifestChannel.Verified verified=String.IsNullOrEmpty(manifestTestKey)
            ? ServerManifestChannel.Verify(json,endpoint,0,true)
            : ServerManifestChannel.Verify(json,endpoint,0,true,manifestTestKey);
        if(verified==null||verified.Schema!=ServerManifestChannel.Schema3||String.IsNullOrEmpty(verified.ContentUrl))return null;
        ct.ThrowIfCancellationRequested();
        ContentSync.ContentIndex index=await Task.Run(()=>ContentSync.FetchIndex(verified.ContentUrl,verified.ContentSha256,verified.ContentSize,verified.Seq,verified.Release,ct,contentTestFetch),ct);
        ct.ThrowIfCancellationRequested();
        ContentSync.ContentChange[] changes=profile!=null
            ? ContentSync.Diff(directory,item.id,profile,index)
            : PreviewContentChanges(directory,item.id,index);
        var plan=new ContentSyncPlan{ServerId=item.id,Release=index.Release,Index=index,Changes=changes};
        plan.Selected=changes.Where(c=>c.Selected).ToArray();
        return plan;
    }

    internal Task<bool> ConfirmContentSync(ContentSyncPlan plan,string serverName,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        return ConfirmContentSyncCore(plan,serverName,ct);
    }
    async Task<bool> ConfirmContentSyncCore(ContentSyncPlan plan,string serverName,CancellationToken ct){
        TaskWaiting("等待确认随服内容");
        foreach(var opening in plan.Changes)opening.Selected=opening.State!=ContentSync.StateLocalModified;
        plan.Selected=plan.Changes.Where(c=>c.Selected).ToArray();
        var done=new TaskCompletionSource<bool>();
        ShowUI("PlanOverlay",true);
        UI<Grid>("Header").IsEnabled=false;UI<Grid>("PlayView").IsEnabled=false;UI<Border>("ContentView").IsEnabled=false;
        var head=UI<StackPanel>("PlanHeader");var body=UI<StackPanel>("PlanBody");var foot=UI<StackPanel>("PlanFooter");
        var scroll=UI<ScrollViewer>("PlanScroll");
        var closed=ct.Register(()=>done.TrySetCanceled());
        Action<bool> finish=delegate(bool yes){closed.Dispose();Dismiss();done.TrySetResult(yes);};

        var heading=Trimmed(I18n.T("随服内容同步")+"   ·   "+(serverName??""),24,Palette.Text(),true);
        Add(head,heading);
        var intro=Copy(I18n.T("服主的随服清单列出了以下内容变更。请核对后选择要应用的项目；取消不会下载所选内容，也不会写入任何文件。"),14,Palette.Muted());
        intro.Margin=new Thickness(0,3,0,8);Add(head,intro);

        var countBlock=Copy("",15,Palette.Text(),true);
        Action recount=delegate{
            int chosen=0;
            foreach(var change in plan.Changes)if(change.Selected)chosen++;
            countBlock.Text=I18n.T("已选")+" "+chosen+" / "+plan.Changes.Length+" "+I18n.T("项");
        };
        string[] order={"模组","配置","资源包","光影包","其他"};
        bool any=false;
        foreach(string group in order){
            ContentSync.ContentChange[] items=plan.Changes.Where(c=>ContentGroupFor(c.Item)==group).ToArray();
            if(items.Length==0)continue;
            var title=Copy(I18n.T(group)+"  ·  "+items.Length+" "+I18n.T("项"),16,Palette.Accent(),true);
            title.Margin=new Thickness(0,any?16:2,0,4);any=true;
            Add(body,title);
            foreach(ContentSync.ContentChange change in items){
                ContentSync.ContentChange ch=change;
                ContentSync.ContentItem it=ch.Item;
                bool local=ch.State==ContentSync.StateLocalModified;
                var row=new Border{BorderThickness=new Thickness(0,0,0,1),BorderBrush=Palette.Border(),Padding=new Thickness(2,9,2,9)};
                var stack=new StackPanel();
                var box=new CheckBox{IsChecked=ch.Selected};
                box.Content=Trimmed(it.Name??"",15,local?Palette.Warn():Palette.Text(),local);
                box.Checked+=(s,e)=>{ch.Selected=true;recount();};
                box.Unchecked+=(s,e)=>{ch.Selected=false;recount();};
                Add(stack,box);
                string detail=I18n.T("目标")+"："+it.Target+"    ·    "+I18n.T("类别")+"："+I18n.T(ContentKindLabel(it.Kind))+"    ·    "+I18n.T("大小")+"："+FileSize(it.Size)+"    ·    "+I18n.T("状态")+"："+I18n.T(ContentStateLabel(ch.State));
                var line=Copy(detail,12,local?Palette.Warn():Palette.Muted());
                line.Margin=new Thickness(22,3,0,0);Add(stack,line);
                if(local){
                    var note=Copy(I18n.T("本地已修改：默认不选；勾选后会以服务端版本覆盖，覆盖前会先备份原文件。"),12,Palette.Warn(),true);
                    note.Margin=new Thickness(22,2,0,0);Add(stack,note);
                }
                row.Child=stack;Add(body,row);
            }
        }
        if(!any)Add(body,Copy(I18n.T("没有需要确认的内容变更。"),14,Palette.Muted()));

        var tip=Copy(I18n.T("确认后只下载并写入所选项目；未选项目不下载、不删除。不会写入 options，也不会自动启用资源包或光影包。"),13,Palette.Warn());
        tip.Margin=new Thickness(0,0,0,7);Add(foot,tip);
        var actions=new DockPanel();
        var confirm=ActionButton("确认继续",delegate{
            plan.Selected=plan.Changes.Where(c=>c.Selected).ToArray();
            finish(true);
        },true);
        modalBack=()=>finish(false);
        var cancel=ActionButton("取消",modalBack);
        Right(actions,confirm);Right(actions,cancel);
        countBlock.VerticalAlignment=VerticalAlignment.Center;
        Add(actions,countBlock);
        Add(foot,actions);
        recount();
        I18n.Apply(head);I18n.Apply(body);I18n.Apply(foot);
        scroll.ScrollToTop();
        confirm.Focus();
        try{return await done.Task;}
        finally{TaskResume();}
    }

    static string ContentEntryLabel(ContentSync.ContentChange change){
        if(change==null||change.Item==null)return "?";
        string name=change.Item.Name;
        if(!String.IsNullOrEmpty(name))return name;
        return String.IsNullOrEmpty(change.Item.Id)?"?":change.Item.Id;
    }
    static void FinishReport(ContentApplyReport r){
        if(r.Cancelled){r.Summary=I18n.T("随服内容：已取消")+"（"+I18n.T("成功")+" "+r.Ok+" "+I18n.T("项")+"）";return;}
        if(r.Ok==0&&r.Failed==0){r.Summary="";return;}
        var sb=new StringBuilder();
        sb.Append(I18n.T("随服内容")).Append("：").Append(I18n.T("成功")).Append(" ").Append(r.Ok).Append(" ").Append(I18n.T("项"));
        if(r.Failed>0){
            sb.Append("，").Append(I18n.T("失败")).Append(" ").Append(r.Failed).Append(" ").Append(I18n.T("项")).Append("：");
            sb.Append(String.Join("；",r.Failures.Take(5).ToArray()));
            if(r.Failures.Length>5)sb.Append("；…");
        }
        if(!String.IsNullOrEmpty(r.BackupDir))sb.Append(" · ").Append(I18n.T("原文件已备份至")).Append(" ").Append(r.BackupDir);
        r.Summary=sb.ToString();
    }

    // Applies only the confirmed selection. Any failure is captured in the report instead of throwing,
    // so a successful mod sync is never reported as failed. Cancellation requested by the caller rethrows.
    internal ContentApplyReport ApplyContentSyncPlan(ContentSyncPlan plan,GameProfile profile,string directory,CancellationToken ct,Action<string,int> progress=null){
        var report=new ContentApplyReport();
        if(plan==null||plan.Index==null)return report;
        ContentSync.ContentChange[] chosen=plan.Selected??new ContentSync.ContentChange[0];
        if(chosen.Length==0)return report;
        if(profile==null){
            report.Failed=chosen.Length;
            var missing=new List<string>();
            foreach(var c in chosen)missing.Add(ContentEntryLabel(c)+"："+I18n.T("没有可写入随服内容的游戏版本。"));
            report.Failures=missing.ToArray();
            report.Summary=I18n.T("随服内容未应用")+"："+I18n.T("没有可写入随服内容的游戏版本。");
            return report;
        }
        string history=null;
        HashSet<string> existed=null;
        try{
            history=Path.Combine(Library.Folder(directory,profile.id),"history");
            existed=Directory.Exists(history)
                ? new HashSet<string>(Directory.GetFiles(history,"*",SearchOption.AllDirectories).Select(Path.GetFullPath),StringComparer.OrdinalIgnoreCase)
                : new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }catch{history=null;existed=null;}
        try{
            ContentSync.ApplyResult[] results;
            if(contentTestItemFetch==null)results=ContentSync.Apply(directory,plan.ServerId,profile,plan.Index,chosen,ct,progress);
            else results=ContentSync.Apply(directory,plan.ServerId,profile,plan.Index,chosen,ct,progress,contentTestItemFetch);
            var failures=new List<string>();
            int ok=0;
            for(int i=0;i<chosen.Length;i++){
                ContentSync.ApplyResult r=results!=null&&i<results.Length?results[i]:null;
                if(r!=null&&r.Ok){ok++;continue;}
                ContentSync.ContentChange change=r!=null&&r.Change!=null?r.Change:chosen[i];
                string why=r!=null&&!String.IsNullOrEmpty(r.Error)?r.Error:I18n.T("未知原因。");
                failures.Add(ContentEntryLabel(change)+"："+why);
            }
            report.Ok=ok;report.Failures=failures.ToArray();report.Failed=failures.Count;
        }catch(OperationCanceledException){
            if(ct.IsCancellationRequested)throw;
            report.Cancelled=true;report.Ok=0;report.Failed=0;
        }catch(Exception ex){
            report.Ok=0;
            var failures=new List<string>();
            foreach(var c in chosen)failures.Add(ContentEntryLabel(c)+"："+I18n.T("随服内容写入失败：")+ex.Message);
            report.Failures=failures.ToArray();report.Failed=failures.Count;
        }finally{
            try{
                if(history!=null&&existed!=null&&Directory.Exists(history)){
                    string found=null;
                    foreach(string f in Directory.GetFiles(history,"*",SearchOption.AllDirectories)){
                        if(existed.Contains(Path.GetFullPath(f)))continue;
                        string rel=f.Substring(history.Length).TrimStart(Path.DirectorySeparatorChar,'/');
                        int cut=rel.IndexOfAny(new char[]{Path.DirectorySeparatorChar,'/'});
                        string top=cut>=0?rel.Substring(0,cut):rel;
                        if(!String.IsNullOrEmpty(top)){found=Path.Combine(history,top);break;}
                    }
                    report.BackupDir=found;
                }
            }catch{}
        }
        FinishReport(report);
        return report;
    }

    void ShowContentFailures(ContentApplyReport report,GameProfile profile,string address,bool canLaunch){
        if(report==null||report.Failed<=0)return;
        DialogStart("随服内容未全部完成","随服内容中有项目未能写入。已成功的项目不受影响，模组同步结果仍以已完成的同步为准；可稍后重新同步补齐。");
        int shown=0;
        foreach(string fail in report.Failures){
            if(shown>=12)break;
            var line=Copy(fail,13,Palette.Warn());
            line.Margin=new Thickness(0,3,0,0);Add(Dialog,line);shown++;
        }
        if(report.Failures.Length>shown){
            var more=Copy(I18n.T("其余失败项请查看任务记录。"),12,Palette.Muted());
            more.Margin=new Thickness(0,4,0,0);Add(Dialog,more);
        }
        if(!String.IsNullOrEmpty(report.BackupDir)){
            var backup=Copy(I18n.T("覆盖前已备份原文件至：")+report.BackupDir,12,Palette.Muted());
            backup.Margin=new Thickness(0,10,0,0);Add(Dialog,backup);
        }
        var note=Copy(I18n.T("随服内容不会自动删除本地文件，也不会写入 options 或自动启用资源包与光影包。"),13,Palette.Muted());
        note.Margin=new Thickness(0,10,0,0);Add(Dialog,note);
        if(canLaunch&&profile!=null){
            DialogActions(ActionButton("关闭",Dismiss),ActionButton("仍然启动",delegate{Dismiss();LaunchProfile(profile,address);},true));
        }else{
            DialogActions(ActionButton("关闭",Dismiss,true));
        }
    }
}
}
