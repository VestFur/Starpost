using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using IO=System.IO.Path;
using Picker=Microsoft.Win32.OpenFileDialog;

namespace Starpost {
sealed partial class MainWindow {
    ContentPackType ccType=ContentPackType.ResourcePack;
    string ccProfileId,ccWorld=null,ccQuery="";
    int ccOffset;
    ContentSearchPage ccPage;
    string ccStatusZh,ccErrorZh;
    bool ccDialogActive,ccSearching;
    CancellationTokenSource ccSearchCancel;
    int ccSearchGeneration;
    static readonly HashSet<string> ccReservedNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9","LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"};

    static string ContentSize(long bytes){
        if(bytes<0)return "—";
        if(bytes<1024)return bytes.ToString(CultureInfo.InvariantCulture)+" B";
        double kb=bytes/1024.0;
        if(kb<1024)return kb.ToString("0.#",CultureInfo.InvariantCulture)+" KB";
        double mb=kb/1024.0;
        if(mb<1024)return mb.ToString("0.#",CultureInfo.InvariantCulture)+" MB";
        return (mb/1024.0).ToString("0.##",CultureInfo.InvariantCulture)+" GB";
    }
    string ContentError(Exception ex){
        if(ex==null)return "内容操作未完成，请检查文件和网络后重试。";
        if(ex is OperationCanceledException)return "已取消。";
        string m=ex.Message??"";
        if(m.IndexOf("游戏库",StringComparison.Ordinal)>=0)return "版本信息已变化，请重新打开内容中心。";
        if((ex is InvalidDataException||ex is IOException||ex is UnauthorizedAccessException||ex is InvalidOperationException)&&m.Length>0&&m.Length<=200&&m.IndexOf("://",StringComparison.Ordinal)<0)return m;
        return "内容操作未完成，请检查文件和网络后重试。";
    }
    Action<string,int> ContentProgress(CancellationToken ct){
        Action<string,int> raw=UpdateLibrary(ct);
        return (text,value)=>raw(I18n.T(text),value);
    }
    static bool ContentFolderNameOk(string name){
        if(String.IsNullOrEmpty(name)||name.Length>170)return false;
        if(name.StartsWith(".",StringComparison.Ordinal)||name.EndsWith(".",StringComparison.Ordinal)||name.EndsWith(" ",StringComparison.Ordinal))return false;
        if(name.IndexOfAny(IO.GetInvalidFileNameChars())>=0)return false;
        return !ccReservedNames.Contains(name.Split('.')[0]);
    }

    void ContentCenter(GameProfile p){
        ccStatusZh=null;ccErrorZh=null;
        ContentCenterView(p);
    }
    void ContentCenterView(GameProfile p){
        if(p==null){Notice("内容中心","版本信息无效。");return;}
        if(ccProfileId!=p.id){
            ContentStopSearch();
            ccProfileId=p.id;ccType=ContentPackType.ResourcePack;ccWorld=null;ccQuery="";ccOffset=0;ccPage=null;
        }
        DialogStart("内容中心  ·  "+p.name,"管理此版本的资源包、光影与数据包。更改前请关闭正在使用该版本的游戏。");
        ccDialogActive=true;
        string lockZh=null;
        if(p.archived)lockZh="版本已归档，内容仅供查看。恢复版本后才能更改。";
        else if(Running(p))lockZh="版本正在运行，内容仅供查看。请先关闭游戏。";
        else{
            try{Library.RequireClosed(GameRoot,p);}
            catch(Exception ex){lockZh=ContentError(ex);}
        }
        string[] worlds=new string[0];
        if(ccType==ContentPackType.DataPack){
            try{worlds=ContentPacks.Worlds(GameRoot,p);}
            catch(Exception ex){if(lockZh==null)lockZh=ContentError(ex);}
            if(ccWorld==null||!worlds.Contains(ccWorld))ccWorld=worlds.Length>0?worlds[0]:null;
        }
        if(lockZh!=null){
            var box=new Border{Background=Ink("#33291F"),BorderBrush=Ink("#8A6A3A"),BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(8),Padding=new Thickness(11,9,11,9),Margin=new Thickness(0,0,0,6)};
            box.Child=Copy(lockZh,13,"#FFD79A");Add(Dialog,box);
        }
        var tabs=new WrapPanel{Margin=new Thickness(0,8,0,2)};Add(Dialog,tabs);
        ContentPackType[] kinds={ContentPackType.ResourcePack,ContentPackType.ShaderPack,ContentPackType.DataPack};
        string[] kindLabels={"资源包","光影","数据包"};
        for(int i=0;i<kinds.Length;i++){
            ContentPackType kind=kinds[i];bool active=ccType==kind;
            var tab=new Button{Content=kindLabels[i],FontSize=14,Padding=new Thickness(16,7,16,7),Margin=new Thickness(0,0,7,0),Background=Ink(active?"#2A5B67":"#182A45"),Foreground=Ink(active?"#FFE1A4":"#D3E0F2")};
            tab.Click+=(s,e)=>{
                if(ccType!=kind){ContentStopSearch();ccType=kind;ccOffset=0;ccPage=null;ccQuery="";ccStatusZh=null;ccErrorZh=null;ContentCenterView(p);}
            };
            Add(tabs,tab);
        }
        if(ccType==ContentPackType.DataPack){
            TextLine(Dialog,"目标世界",14,"#D0E3F9",8,true);
            var picker=new ComboBox{FontSize=14,Height=30,Margin=new Thickness(0,5,0,0),MaxDropDownHeight=180};
            picker.ItemsSource=worlds;picker.SelectedItem=ccWorld;picker.IsEnabled=worlds.Length>0;
            Add(Dialog,picker);
            picker.SelectionChanged+=(s,e)=>{
                string value=picker.SelectedItem as string;
                if(value!=null&&value!=ccWorld){ccWorld=value;ccStatusZh=null;ccErrorZh=null;ContentCenterView(p);}
            };
            if(worlds.Length==0)TextLine(Dialog,"未找到单人世界。请先创建单人世界，或将数据包加入其他版本。",13,"#FFD291",4);
            else TextLine(Dialog,"数据包加入所选世界的 datapacks 目录。",13,"#B8CBDF",4);
        }
        if(!String.IsNullOrEmpty(ccStatusZh))TextLine(Dialog,ccStatusZh,13,"#A9DFD5",5);
        if(!String.IsNullOrEmpty(ccErrorZh)&&ccErrorZh!=lockZh)TextLine(Dialog,ccErrorZh,13,"#FFCC97",5);
        bool editable=lockZh==null&&(ccType!=ContentPackType.DataPack||!String.IsNullOrEmpty(ccWorld));
        string worldArg=ccType==ContentPackType.DataPack?ccWorld:null;
        TextLine(Dialog,"本地内容",14,"#ABE2EE",12,true);
        var localActions=new WrapPanel{Margin=new Thickness(0,6,0,0)};Add(Dialog,localActions);
        var addFiles=Chip(localActions,"添加 ZIP 文件",()=>ContentPickAddFiles(p),true);
        addFiles.IsEnabled=editable;
        var addFolder=Chip(localActions,"添加文件夹",()=>ContentPickAddFolder(p));
        addFolder.IsEnabled=editable;
        var openFolder=Chip(localActions,"打开目录",()=>ContentOpenFolder(p,editable));
        openFolder.IsEnabled=ccType!=ContentPackType.DataPack||!String.IsNullOrEmpty(ccWorld);
        ContentPackEntry[] entries=new ContentPackEntry[0];
        string listError=null;
        if(ccType!=ContentPackType.DataPack||!String.IsNullOrEmpty(ccWorld)){
            try{entries=ContentPacks.List(GameRoot,p,ccType,worldArg);}
            catch(Exception ex){listError=ContentError(ex);}
        }
        if(listError!=null)TextLine(Dialog,listError,13,"#FFCC97",6);
        else if(entries.Length==0)TextLine(Dialog,"尚无此类本地内容。",13,"#B0C8DE",6);
        foreach(var item in entries){
            ContentPackEntry entry=item;bool on=entry.Enabled;string fileName=entry.File;string entryName=entry.Name;
            var row=new DockPanel{LastChildFill=true};
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
            var toggle=ActionButton(on?"停用":"启用",()=>ContentToggle(p,entry,worldArg));
            toggle.MinWidth=0;toggle.Padding=new Thickness(10,5,10,5);toggle.Margin=new Thickness(0,0,6,0);toggle.IsEnabled=editable;
            var remove=ActionButton("移除",()=>ContentRemoveConfirm(p,entry,worldArg));
            remove.MinWidth=0;remove.Padding=new Thickness(10,5,10,5);remove.IsEnabled=editable;
            Add(buttons,toggle);Add(buttons,remove);
            DockPanel.SetDock(buttons,Dock.Right);Add(row,buttons);
            var info=new StackPanel{Margin=new Thickness(0,0,10,0)};
            Add(info,Copy(entryName,14,on?"#E3F1FF":"#97A9C0",true));
            Add(info,Copy((entry.Directory?"文件夹":"ZIP")+"  ·  "+ContentSize(entry.Bytes)+"  ·  "+(on?"已启用":"已停用"),12,"#AFC7DF"));
            Add(row,info);
            var line=new Border{BorderThickness=new Thickness(0,1,0,0),BorderBrush=Ink("#334461"),Padding=new Thickness(0,6,0,6)};
            line.Child=row;Add(Dialog,line);
        }
        if(ccType!=ContentPackType.DataPack){
            TextLine(Dialog,"在线搜索  ·  Modrinth",14,"#ABE2EE",14,true);
            TextLine(Dialog,"查找适用于 Minecraft "+p.mc+" 的资源包与光影。每个项目提供适用的推荐版本，文件写入前核对大小与摘要。",13,"#B8CBDF",3);
            var searchRow=new WrapPanel{Margin=new Thickness(0,7,0,0)};Add(Dialog,searchRow);
            var box=new TextBox{Text=ccQuery,FontSize=14,Width=350,Padding=new Thickness(7,6,7,6),Background=Ink("#0B1529"),Foreground=Brushes.White,CaretBrush=Brushes.White,BorderBrush=Ink("#576C8E"),MaxLength=80};
            Add(searchRow,box);
            Button search=ActionButton("搜索",()=>{
                string q=(box.Text??"").Trim();ccQuery=q;
                if(q.Length<1||q.Length>80){ccStatusZh=null;ccErrorZh="请输入 1 至 80 个字符的名称或关键词。";ContentCenterView(p);return;}
                ContentStartSearch(p,q,0);
            },true);
            search.Margin=new Thickness(8,0,0,0);Add(searchRow,search);
            box.KeyDown+=(s,e)=>{
                if(e.Key==Key.Enter){e.Handled=true;search.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));}
            };
            if(ccPage!=null){
                ContentSearchPage page=ccPage;
                if(page.Hits==null||page.Hits.Length==0)TextLine(Dialog,"没有找到匹配内容。请更换关键词后重试。",13,"#B0C8DE",8);
                else{
                    TextLine(Dialog,"搜索结果  ·  共 "+page.Total+" 项",13,"#ABE2EE",8,true);
                    foreach(var item in page.Hits)ContentHitCard(p,item,editable);
                    int prev=page.Offset-ContentPacks.PageSize;
                    int next=page.Offset+ContentPacks.PageSize;
                    bool canNext=next>=0&&next<=10000&&next<page.Total;
                    var pager=new WrapPanel{Margin=new Thickness(0,7,0,0)};Add(Dialog,pager);
                    var prevButton=ActionButton("上一页",()=>{if(prev>=0)ContentStartSearch(p,ccQuery,prev);});prevButton.IsEnabled=prev>=0;
                    var nextButton=ActionButton("下一页",()=>{if(canNext)ContentStartSearch(p,ccQuery,next);});nextButton.IsEnabled=canNext;
                    Add(pager,prevButton);Add(pager,nextButton);
                    var pageLabel=Copy("第 "+(page.Offset/ContentPacks.PageSize+1)+" 页",13,"#B8CBDF");pageLabel.Margin=new Thickness(12,8,0,0);Add(pager,pageLabel);
                }
            }else if(ccSearching)TextLine(Dialog,"正在搜索 Modrinth…",13,"#9DB2D4",8);
            else if(String.IsNullOrEmpty(ccErrorZh))TextLine(Dialog,"输入名称或关键词后点击搜索。",13,"#9DB2D4",8);
        }
        I18n.Apply(view);
    }
    void ContentToggle(GameProfile p,ContentPackEntry entry,string world){
        try{
            if(ccType==ContentPackType.ShaderPack){
                var target=Collect(p,"shaders").Single(x=>!x.Removed&&IO.GetFileName(x.Asset)==entry.File);
                ChangeFiles(p,new List<EntryRow>{target},target.Enabled?"disable":"enable");
            }else ContentPacks.SetEnabled(GameRoot,p,ccType,entry.File,!entry.Enabled,world);
            if(tab==7)RefreshShelf();
            ccStatusZh=(entry.Enabled?"已停用 ":"已启用 ")+entry.Name;ccErrorZh=null;
        }catch(Exception ex){ccStatusZh=null;ccErrorZh=ContentError(ex);}
        ContentCenterView(p);
    }
    void ContentRemoveConfirm(GameProfile p,ContentPackEntry entry,string world){
        string name=entry.Name;string file=entry.File;ContentPackType type=ccType;
        DialogStart("移除「"+name+"」？","内容会移至版本的 removed 子目录，不会覆盖其他文件。");
        DialogActions(ActionButton("取消",()=>ContentCenterView(p)),ActionButton("确认移除",()=>{
            if(work!=null)return;
            try{
                ContentPacks.Remove(GameRoot,p,type,file,world);RefreshShelf();
                ccStatusZh="已移除 "+name;ccErrorZh=null;
            }catch(Exception ex){ccStatusZh=null;ccErrorZh=ContentError(ex);}
            ContentCenterView(p);
        },true));
    }
    void ContentOpenFolder(GameProfile p,bool canCreate){
        string world=ccType==ContentPackType.DataPack?ccWorld:null;
        try{
            string dir=canCreate?ContentPacks.EnsureFolder(GameRoot,p,ccType,world):ContentPacks.FolderPath(GameRoot,p,ccType,world);
            if(!Directory.Exists(dir)){ccStatusZh=null;ccErrorZh="内容目录尚未建立。";ContentCenterView(p);return;}
            Process.Start(new ProcessStartInfo(dir){UseShellExecute=true});
        }catch(Exception ex){ccStatusZh=null;ccErrorZh=ContentError(ex);ContentCenterView(p);}
    }
    void ContentPickAddFiles(GameProfile p){
        var pick=new Picker{Title=I18n.IsEnglish?"Choose ZIP content":"选择 ZIP 内容包",Filter=I18n.IsEnglish?"ZIP archives (*.zip)|*.zip":"ZIP 压缩包 (*.zip)|*.zip",Multiselect=true,CheckFileExists=true};
        if(pick.ShowDialog(this)!=true)return;
        string[] files=pick.FileNames;if(files==null||files.Length==0)return;
        ContentConfirmAddFiles(p,files);
    }
    void ContentConfirmAddFiles(GameProfile p,string[] files){
        if(files==null||files.Length==0)return;
        string[] names=(string[])files.Clone();
        ContentAddFilesRun(p,names);
    }
    void ContentAddFilesRun(GameProfile p,string[] names){
        ContentPackType type=ccType;string root=GameRoot;string world=type==ContentPackType.DataPack?ccWorld:null;string[] files=names;
        if(ccDialogActive)Dismiss();
        RunTask("正在加入内容",async ct=>{
            bool proceed=await TaskConfirm("加入本地内容","原文件保留。已停用或同名的内容不会被覆盖。",delegate(StackPanel panel){
                for(int i=0;i<files.Length&&i<8;i++)TextLine(panel,IO.GetFileName(files[i]),13,"#D0E3F9",3);
                if(files.Length>8)TextLine(panel,"另有 "+(files.Length-8)+" 个文件。",13,"#9DB2D4",3);
            },"确认添加","取消","等待确认加入内容",ct);
            if(!proceed){
                if(ccProfileId==p.id&&ccType==type)ContentCenterView(p);
                throw new OperationCanceledException(ct);
            }
            ct.ThrowIfCancellationRequested();
            Progress("正在加入内容",0);
            Action<string,int> progress=ContentProgress(ct);
            var added=await Task.Run(()=>ContentPacks.AddLocal(root,p,type,files,world,progress,ct),ct);
            ccErrorZh=null;ccStatusZh="已加入 "+added.Length+" 项"+ContentPacks.KindLabel(type);
        },false,true,()=>{if(ccProfileId==p.id&&ccType==type)ContentCenterView(p);},true,"content-add",p.id,"content-add:"+p.id+":"+type+":"+String.Join("|",files));
    }
    void ContentPickAddFolder(GameProfile p){
        using(var picker=new System.Windows.Forms.FolderBrowserDialog{Description=I18n.IsEnglish?"Choose a folder to add as a content pack":"选择要作为内容包加入的文件夹",ShowNewFolderButton=false}){
            if(picker.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
            ContentConfirmAddFolder(p,picker.SelectedPath);
        }
    }
    void ContentConfirmAddFolder(GameProfile p,string folder){
        if(String.IsNullOrEmpty(folder))return;
        string leaf=IO.GetFileName(folder.TrimEnd('\\','/'));if(leaf==null)leaf="";
        if(!ContentFolderNameOk(leaf)){ccStatusZh=null;ccErrorZh="文件夹名称不能用作内容包名称，请重命名后重试。";if(ccDialogActive)ContentCenterView(p);return;}
        string picked=folder;string cleanLeaf=leaf;
        ContentAddFolderRun(p,picked,cleanLeaf);
    }
    void ContentAddFolderRun(GameProfile p,string folder,string leaf){
        ContentPackType type=ccType;string root=GameRoot;string world=type==ContentPackType.DataPack?ccWorld:null;
        string stage=IO.Combine(IO.GetTempPath(),"StarpostPack-"+Guid.NewGuid().ToString("N"));
        string zip=IO.Combine(stage,leaf+".zip");
        int count=0;
        if(ccDialogActive)Dismiss();
        RunTask("正在加入文件夹",async ct=>{
            bool proceed=await TaskConfirm("加入文件夹「"+leaf+"」？","文件夹会打包为 ZIP 后加入当前版本，原文件夹保留。",delegate(StackPanel panel){
                TextLine(panel,folder,12,"#9DB2D4",4);
            },"确认添加","取消","等待确认加入内容",ct);
            if(!proceed){
                if(ccProfileId==p.id&&ccType==type)ContentCenterView(p);
                throw new OperationCanceledException(ct);
            }
            ct.ThrowIfCancellationRequested();
            Progress("正在加入文件夹",0);
            Action<string,int> progress=ContentProgress(ct);
            await Task.Run(()=>{
                try{
                    try{Directory.CreateDirectory(stage);}
                    catch(IOException){throw new IOException("写入暂存文件失败，请检查磁盘空间与文件占用。");}
                    catch(UnauthorizedAccessException){throw new IOException("写入暂存文件失败，请检查磁盘空间与文件占用。");}
                    try{
                        Library.Check(folder);
                        ContentPacks.ValidatePackDirectory(folder,type);
                        ContentPackFolder(folder,zip,leaf,progress,ct);
                    }catch(InvalidDataException){throw;}
                    catch(OperationCanceledException){throw;}
                    catch(IOException){ct.ThrowIfCancellationRequested();throw new IOException("文件夹读取失败，请关闭占用并检查磁盘空间后重试。");}
                    catch(UnauthorizedAccessException){ct.ThrowIfCancellationRequested();throw new IOException("文件夹无法读取，请检查访问权限。");}
                    ct.ThrowIfCancellationRequested();
                    var added=ContentPacks.AddLocal(root,p,type,new[]{zip},world,(text,value)=>progress(text,40+value*60/100),ct);
                    count=added.Length;
                }finally{try{Directory.Delete(stage,true);}catch{}}
            },ct);
            ccErrorZh=null;ccStatusZh=count>0?"文件夹已打包并加入。":"未加入任何内容。";
        },false,true,()=>{if(ccProfileId==p.id&&ccType==type)ContentCenterView(p);},true,"content-add",p.id,"content-folder:"+p.id+":"+type+":"+folder);
    }
    static void ContentPackFolder(string folder,string zip,string leaf,Action<string,int> progress,CancellationToken ct){
        string baseDir=folder.TrimEnd('\\','/');
        var files=new List<string>();long total=0;
        foreach(string path in Directory.EnumerateFileSystemEntries(folder,"*",SearchOption.AllDirectories)){
            ct.ThrowIfCancellationRequested();
            FileAttributes attr=File.GetAttributes(path);
            if((attr&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("文件夹包含链接，请移除链接后再添加。");
            if((attr&FileAttributes.Directory)!=0)continue;
            files.Add(path);total+=new FileInfo(path).Length;
            if(files.Count>99999)throw new InvalidDataException("ZIP 内文件数量过多。");
            if(total>ContentPacks.MaxLocalBytes)throw new InvalidDataException("文件夹内容超过 1 GiB，未加入。");
        }
        if(files.Count==0)throw new InvalidDataException("文件夹为空，未加入。");
        using(var archive=ZipFile.Open(zip,ZipArchiveMode.Create)){
            for(int i=0;i<files.Count;i++){
                ct.ThrowIfCancellationRequested();
                string rel=files[i].Substring(baseDir.Length+1).Replace('\\','/');
                var entry=archive.CreateEntry(rel,CompressionLevel.Optimal);
                using(var output=entry.Open())using(var input=File.OpenRead(files[i])){
                    byte[] buffer=new byte[65536];int read;
                    while((read=input.Read(buffer,0,buffer.Length))>0){ct.ThrowIfCancellationRequested();output.Write(buffer,0,read);}
                }
                if(i%8==0||i==files.Count-1)progress("正在打包 "+leaf,(i+1)*40/files.Count);
            }
        }
    }
    void ContentStartSearch(GameProfile p,string query,int offset){
        ContentPackType type=ccType;string q=query;int at=offset;int generation;
        if(ccSearchCancel!=null){try{ccSearchCancel.Cancel();}catch{}ccSearchCancel=null;}
        var cts=new CancellationTokenSource();generation=++ccSearchGeneration;ccSearchCancel=cts;ccSearching=true;
        ccQuery=q;ccOffset=at;ccPage=null;ccStatusZh=null;ccErrorZh=null;
        if(ccDialogActive&&ccProfileId==p.id&&ccType==type)ContentCenterView(p);
        ContentSearchAsync(p,type,q,at,cts,generation);
    }
    async Task ContentSearchAsync(GameProfile p,ContentPackType type,string q,int at,CancellationTokenSource cts,int generation){
        try{
            var page=await Task.Run(()=>ContentPacks.Search(p,type,q,at,cts.Token),cts.Token);
            if(cts.Token.IsCancellationRequested||ccSearchGeneration!=generation)return;
            ccPage=page;ccOffset=page.Offset;
        }catch(OperationCanceledException){return;}
        catch(Exception ex){if(ccSearchGeneration==generation)ccErrorZh=ContentError(ex);}
        finally{if(ccSearchGeneration==generation){ccSearching=false;if(ReferenceEquals(ccSearchCancel,cts))ccSearchCancel=null;}cts.Dispose();}
        if(ccSearchGeneration==generation&&ccDialogActive&&ccProfileId==p.id&&ccType==type)ContentCenterView(p);
    }
    void ContentStopSearch(){
        ccSearchGeneration++;
        if(ccSearchCancel!=null){try{ccSearchCancel.Cancel();}catch{}ccSearchCancel=null;}
        ccSearching=false;
    }
    void ContentHitCard(GameProfile p,ContentSearchHit hit,bool canDownload){
        var line=new Border{BorderThickness=new Thickness(0,1,0,0),BorderBrush=Ink("#334461"),Padding=new Thickness(0,8,0,8)};
        var stack=new StackPanel();line.Child=stack;Add(Dialog,line);
        Add(stack,Copy(hit.Title??"",15,"#F6F8FF",true));
        Add(stack,Copy("作者："+(String.IsNullOrEmpty(hit.Author)?"未注明":hit.Author),12,"#9DB2D4"));
        Add(stack,Copy(String.IsNullOrEmpty(hit.Description)?"暂无简介。":hit.Description,13,"#C3D0E8"));
        if(hit.Ready){
            Add(stack,Copy("版本 "+(hit.VersionNumber??"")+"  ·  加载器 "+(String.IsNullOrEmpty(hit.Loader)?"未注明":hit.Loader),13,"#B8CBDF"));
            Add(stack,Copy("文件 "+(hit.FileName??"")+"  ·  大小 "+ContentSize(hit.Size),13,"#B8CBDF"));
        }else{
            Add(stack,Copy("不可用："+(String.IsNullOrEmpty(hit.Issue)?"当前游戏版本没有可用文件。":hit.Issue),13,"#FFD291"));
        }
        var foot=new DockPanel{LastChildFill=true,Margin=new Thickness(0,5,0,0)};
        if(hit.Ready){
            ContentSearchHit selected=hit;
            var download=ActionButton("下载此版本",()=>ContentDownloadConfirm(p,selected),true);
            download.MinWidth=0;download.Padding=new Thickness(10,5,10,5);download.IsEnabled=canDownload;
            DockPanel.SetDock(download,Dock.Right);Add(foot,download);
        }
        var digest=Copy(hit.Ready?"SHA-512 摘要：已就绪":"SHA-512 摘要：未提供",12,hit.Ready?"#A9DFD5":"#9DB2D4");digest.VerticalAlignment=VerticalAlignment.Center;
        Add(foot,digest);Add(stack,foot);
    }
    void ContentDownloadConfirm(GameProfile p,ContentSearchHit hit){
        if(hit==null||!hit.Ready)return;
        ContentSearchHit selected=hit;ContentPackType type=ccType;
        if(ccDialogActive)Dismiss();
        ContentDownloadRun(p,type,selected);
    }
    void ContentDownloadRun(GameProfile p,ContentPackType type,ContentSearchHit hit){
        string root=GameRoot;ContentSearchHit selected=hit;
        RunTask("正在下载 "+hit.FileName,async ct=>{
            bool proceed=await TaskConfirm("下载此版本",(hit.Title??"")+"  ·  "+(hit.VersionNumber??""),delegate(StackPanel panel){
                TextLine(panel,"作者："+(String.IsNullOrEmpty(hit.Author)?"未注明":hit.Author),13,"#B8CBDF",4);
                TextLine(panel,"版本 "+(hit.VersionNumber??"")+"  ·  加载器 "+(String.IsNullOrEmpty(hit.Loader)?"未注明":hit.Loader),13,"#D0E3F9",6);
                TextLine(panel,"文件 "+(hit.FileName??"")+"  ·  大小 "+ContentSize(hit.Size),13,"#D0E3F9",4);
                TextLine(panel,"SHA-512 摘要：已就绪",13,"#A9DFD5",4);
                TextLine(panel,"下载完成后核对大小与 SHA-512 摘要，再写入当前版本。已有同名文件时会另存新名称。",13,"#B8CBDF",6);
            },"确认下载","取消","等待确认下载内容",ct);
            if(!proceed){
                if(ccProfileId==p.id&&ccType==type)ContentCenterView(p);
                throw new OperationCanceledException(ct);
            }
            ct.ThrowIfCancellationRequested();
            Progress("正在下载 "+hit.FileName,0);
            Action<string,int> progress=ContentProgress(ct);
            var result=await Task.Run(()=>ContentPacks.Download(root,p,type,selected,progress,ct),ct);
            ccErrorZh=null;ccStatusZh=result.Message;
        },false,true,()=>{if(ccProfileId==p.id&&ccType==type)ContentCenterView(p);},true,"content-download",p.id,"content-download:"+p.id+":"+type+":"+hit.ProjectId+":"+hit.VersionId);
    }
}
}
