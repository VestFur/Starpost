using System;
using System.Collections.Generic;
using System.IO;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IO=System.IO.Path;
using Picker=Microsoft.Win32.OpenFileDialog;

namespace Starpost {
sealed partial class MainWindow {
    void NewGame(bool requireLoader){
        Dismiss();Navigate(7);
        ConfigureNew(null,requireLoader,null);
    }
    void ImportGame(){
        DialogStart("导入游戏","选择单个实例目录（如 .minecraft\\versions\\实例名）、整合包或服主清单。仅复制预览内容，原件保留。");
        var saves=new CheckBox{Content="同时复制受支持的单人存档（请先退出游戏）",Foreground=Brushes.White,FontSize=14,Margin=new Thickness(0,6,0,5)};
        var options=new CheckBox{Content="带上 options.txt 的常用画面、声音和按键设置",Foreground=Brushes.White,FontSize=14,Margin=new Thickness(0,6,0,5)};
        Add(Dialog,options);Add(Dialog,saves);
        DialogActions(ActionButton("返回",Dismiss),ActionButton("实例目录",()=>{
            using(var pick=new System.Windows.Forms.FolderBrowserDialog{Description="选择已有实例的游戏目录，原件保留。",ShowNewFolderButton=false}){
                if(pick.ShowDialog()==System.Windows.Forms.DialogResult.OK){Dismiss();InspectInstance(pick.SelectedPath,saves.IsChecked==true,null,options.IsChecked==true);}
            }
        }),ActionButton("服主清单",()=>{
            var pick=new Picker{Filter="服主清单 JSON|*.json",CheckFileExists=true};
            if(pick.ShowDialog(this)==true){Dismiss();ImportStation(pick.FileName);}
        }),ActionButton("整合包或 JAR",()=>{
            var pick=new Picker{Filter="Modrinth 整合包、ZIP、模组|*.mrpack;*.zip;*.jar",CheckFileExists=true,Multiselect=false};
            if(pick.ShowDialog(this)==true){Dismiss();InspectInstance(pick.FileName,saves.IsChecked==true,null,options.IsChecked==true);}
        },true));
    }
    void InspectInstance(string path,bool includeSaves,GameProfile prior,bool options=false){
        ImportDescription result=null;
        RunTask("正在核对导入内容",async ct=>{
            result=await Task.Run(()=>Importer.Inspect(path,includeSaves,options,ct),ct);ct.ThrowIfCancellationRequested();
        },false,true,()=>{if(result!=null)ConfigureNew(result,false,prior);});
    }
    ComboBox VersionField(string caption,string initial,string[] options,bool locked){
        TextLine(Dialog,caption,14,"#D0E3F9",10);
        var combo=new ComboBox{FontSize=15,Padding=new Thickness(8,5,8,5),IsEditable=true,IsEnabled=!locked,
            Margin=new Thickness(0,4,0,3),Foreground=Ink("#111E34"),ItemsSource=options,Text=initial??"",MaxDropDownHeight=220};
        Add(Dialog,combo);return combo;
    }
    void ConfigureNew(ImportDescription plan,bool requireLoader,GameProfile prior,bool editing=false){
        bool importing=plan!=null;
        bool lockGame=importing&&!String.IsNullOrEmpty(plan.Minecraft);
        bool lockType=importing&&(plan.Loader!=null||plan.ExternalLoader!=null);
        string external=prior!=null?prior.external:importing?plan.ExternalLoader:null;
        string version=prior!=null?prior.mc:lockGame?plan.Minecraft:importing?"":Pin;
        string loader=prior!=null?prior.loader:lockType?(plan.Loader??""):"";
        bool preserve=prior!=null&&!editing;
        var titles=Library.Titles(GameRoot,prior!=null&&editing?prior.id:null);
        string suggestion=editing?prior.name:prior!=null?Library.SuggestTitle(titles,prior.name+" 副本"):importing?Library.SuggestTitle(titles,plan.Name):"";
        DialogStart(editing?"更改游戏版本":importing?"确认导入":requireLoader?"新建模组实例":"新建游戏实例",editing?"请先退出游戏。保留模组与设置，改动后需重新准备并核对兼容性。已有世界时请先另存不含存档的副本。":importing?"核对版本、加载器和下方文件来源。仅复制受支持内容，部分设置不会带入。":"选好版本后可直接改名。默认不装模组、不关联服务器。");
        var name=Field("实例名称",suggestion.Length>48?suggestion.Substring(0,48):suggestion,48);
        var mc=VersionField("Minecraft Java 版   ·   可选择或输入完整版本号",version,new[]{"26.4.1","26.4","26.3","26.2","26.1.2","1.21.5","1.21.1","1.20.6","1.20.5","1.20.1"},lockGame||preserve);
        var types=new List<string>{"原版","Fabric","Forge","NeoForge","Quilt","其他加载器"};
        int initial=requireLoader||importing&&!lockType&&!preserve?-1:loader==""?0:1;
        if(!String.IsNullOrEmpty(external)){
            initial=types.IndexOf(external.Split(' ')[0]);if(initial<2||external.Contains("、"))initial=5;
            if(initial==5)types[5]=external;
            else loader=external.Length>types[initial].Length?external.Substring(types[initial].Length+1):"";
        }
        bool fixedType=lockType||preserve;
        TextLine(Dialog,"加载器",14,"#D0E3F9",8);
        var kind=new ComboBox{ItemsSource=types,IsEnabled=!fixedType,SelectedIndex=initial,FontSize=15,Padding=new Thickness(8,5,8,5),Foreground=Ink("#111E34")};
        Add(Dialog,kind);
        var versionBox=VersionField("加载器版本",loader==""&&!fixedType?"0.20.1":loader,new string[0],fixedType);
        var caption=(TextBlock)Dialog.Children[Dialog.Children.IndexOf(versionBox)-1];
        var draft=prior==null&&!importing?new TitleDraft(name,titles):null;
        Action suggest=()=>{
            if(draft!=null)draft.Update(mc.Text,kind.SelectedIndex==5?"":kind.SelectedItem as string,kind.SelectedIndex>0?versionBox.Text:"");
        };
        if(draft!=null){
            name.ToolTip="标题自动随版本变化。手动输入后保留自定义名称。";
            Action delay=()=>Dispatcher.BeginInvoke(new Action(()=>{if(Dialog.Children.Contains(name))suggest();}));
            foreach(var versionInput in new[]{mc,versionBox}){
                versionInput.AddHandler(TextBox.TextChangedEvent,new TextChangedEventHandler((s,e)=>delay()),true);
                versionInput.SelectionChanged+=(s,e)=>delay();
            }
        }
        var links=new WrapPanel{Margin=new Thickness(0,7,0,0)};Add(Dialog,links);
        var description=TextLine(Dialog,"",14,"#AAE9E1",2);
        var problem=TextLine(Dialog,"",14,"#FFCC97",2);
        int cycle=0;
        var online=new CancellationTokenSource();
        name.Unloaded+=(s,e)=>online.Cancel();
        Action<bool> load=async forLoader=>{
            int n=++cycle;string game=mc.Text.Trim(),platform=kind.SelectedItem as string;problem.Text="正在读取官方版本列表…";
            try{
                var values=await Task.Run(()=>forLoader?Engine.Available(game,platform,online.Token):Engine.LibraryVersions(online.Token),online.Token);
                if(n!=cycle||!Dialog.Children.Contains(name)||forLoader&&game!=mc.Text.Trim())return;
                var combo=forLoader?versionBox:mc;
                var keep=combo.Text;combo.ItemsSource=values;combo.Text=keep;combo.IsDropDownOpen=values.Length>0;
                problem.Text=values.Length==0?"没有核准的配对，可选只管理和接力。":"请选择准确版本。准备时还会核验实际发布文件。";
            }catch{if(n==cycle&&Dialog.Children.Contains(name))problem.Text="无法读取列表，请检查网络和游戏版本。也可手动输入。";}
        };
        if(!lockGame&&!preserve)Chip(links,"查正式版",()=>load(false));
        var versions=Chip(links,"查加载器版本",()=>load(true));
        var handoff=new CheckBox{Content="只管理本地文件，使用其他正版启动器接力",IsChecked=prior!=null&&prior.handoff,
            Foreground=Brushes.White,FontSize=14,Margin=new Thickness(0,8,0,0)};
        Add(Dialog,handoff);
        Action refresh=()=>{
            int i=kind.SelectedIndex;
            versions.Visibility=!fixedType&&i>=1&&i<=4?Visibility.Visible:Visibility.Collapsed;
            versionBox.Visibility=caption.Visibility=i>=1&&(i!=5||!fixedType)?Visibility.Visible:Visibility.Collapsed;
            handoff.Visibility=i==5?Visibility.Collapsed:Visibility.Visible;
            caption.Text=i==5?"其他加载器名称及版本":(kind.SelectedItem as string)+" 版本";
            description.Text=i<0?(requireLoader?"请选择加载器。创建后，可在该实例内找模组。":"未检测到加载器，请按原实例实际类型选择。"):
                requireLoader&&i==0?"原版无法加载模组，请选择匹配的加载器。":
                i==5?"仅管理与接力。请使用匹配的正版启动器。":
                i==2||i==3?(i==2?"Forge · 1.20.1":"NeoForge · 1.21.1")+"。可准备下拉列表中核准的配对，稍后另行确认官方安装器。其他配对可只管理与接力。":
                i==4?"Quilt · 1.20.1、1.20.5、1.20.6 和 1.21 系列。仅准备可核验的稳定版组合。":
                "支持 1.20.1、1.20.5、1.20.6、1.21 及 26 系列。Fabric 需稳定版。";
            if((i==2||i==3)&&!fixedType){
                string target=i==2?"1.20.1":"1.21.1";
                var pins=Engine.Available(target,(string)kind.SelectedItem,CancellationToken.None);
                string keep=versionBox.Text;versionBox.ItemsSource=pins;versionBox.Text=keep;
            }
        };
        kind.SelectionChanged+=(s,e)=>{
            cycle++;problem.Text="";
            var i=kind.SelectedIndex;versionBox.ItemsSource=new string[0];versionBox.Text="";
            if(!importing&&!preserve&&(i==2||i==3||i==4)&&mc.Text==Pin)problem.Text=i==2?"准备 Forge 请先选游戏 1.20.1。":"推荐在游戏版本中选择 1.21.1。";
            if(i==1)versionBox.Text="0.20.1";if(i==4)versionBox.Text="0.28.1";
            refresh();suggest();
        };
        refresh();suggest();
        if(!String.IsNullOrEmpty(external)||lockGame&&lockType){
            var original=new GameProfile{mc=version,loader=String.IsNullOrEmpty(external)?loader:"",external=external};
            try{Engine.CheckLibraryVersion(version,original.Runtime);}
            catch{handoff.IsChecked=true;problem.Text="此配对不在可准备范围，将保留原版本并只管理文件。";}
        }
        if(importing){
            string summary=plan.Summary.Replace("游戏版本待选","原包未标注版本").Replace("加载器待选","原包未标注加载器");
            int start=summary.IndexOf("第三方 JAR",StringComparison.Ordinal);
            int cut=start<0?-1:summary.IndexOf('\n',start);
            var preview=Copy(cut<0?summary:summary.Substring(0,cut),13,"#CEE2F6");
            preview.Margin=new Thickness(0,10,0,0);Add(Dialog,preview);
            if(cut>=0){
                var ledger=new Expander{Header="查看导入文件和来源",Foreground=Ink("#B4D9ED"),FontSize=14,Margin=new Thickness(0,8,0,0)};
                ledger.Expanded+=(s,e)=>{if(ledger.Content==null)ledger.Content=Copy(summary.Substring(cut+1),13,"#CEE2F6");};
                Add(Dialog,ledger);
            }
            TextLine(Dialog,"仅导入可信来源。导入不启动游戏。",14,"#FFD291",8,true);
        }
        string customPng=null;TextBox note=null;
        if(!editing){
            var fields=new StackPanel{Margin=new Thickness(0,0,0,5)};
            note=Field("备注（可选）","",72,fields);
            AddIconPicker(null,s=>customPng=s,fields);
            var extra=new Expander{Header="图标与备注",Content=fields,Foreground=Ink("#B4D9ED"),FontSize=14,Margin=new Thickness(0,8,0,0)};
            Add(Dialog,extra);
        }
        var feedback=TextLine(Dialog,"",14,"#FFCA97",2);
        DialogActions(ActionButton("取消",()=>{online.Cancel();Dismiss();}),ActionButton(editing?"保存版本":importing?"确认来源并导入":"创建实例",()=>{
            if(kind.SelectedIndex<0||requireLoader&&kind.SelectedIndex==0){feedback.Text="请先为此实例选择加载器。";return;}
            suggest();var specific=versionBox.Text.Trim();
            string selected=kind.SelectedIndex>=2?(string)kind.SelectedItem:null;
            if(selected!=null&&(!fixedType||kind.SelectedIndex<5)&&specific!="")selected+=" "+specific;
            var p=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name=name.Text.Trim(),memo=note==null?null:note.Text.Trim(),mc=mc.Text.Trim(),
                loader=kind.SelectedIndex==1?specific:"",external=selected,handoff=kind.SelectedIndex==5||handoff.IsChecked==true};
            if(kind.SelectedIndex>=1&&kind.SelectedIndex<5&&specific==""&&!p.handoff){feedback.Text="请填写准确的加载器版本。";return;}
            if(kind.SelectedIndex==1&&specific==""){feedback.Text="请保留原有 Fabric 版本。";return;}
            try{Library.CheckTitle(GameRoot,p,editing?prior:null);}catch(Exception ex){feedback.Text=FriendlyConfigError(ex);return;}
            try{Library.Validate(p);}catch(Exception ex){
                feedback.Text=ex.Message+" 若需保留原版本，可勾选「只管理本地文件」。";return;
            }
            if(editing){
                var updated=prior.Clone();updated.name=p.name;updated.mc=p.mc;updated.loader=p.loader;updated.external=p.external;updated.handoff=p.handoff;
                try{Library.Configure(GameRoot,prior,updated);online.Cancel();Dismiss();SelectInLibrary(updated);}
                catch(Exception ex){feedback.Text=FriendlyConfigError(ex);}
                return;
            }
            online.Cancel();Dismiss();var root=GameRoot;
            RunTask(importing?"正在复制所选内容":"正在建立独立目录",async ct=>{
                var progress=UpdateLibrary(ct);
                await Task.Run(()=>Library.Create(root,p,plan,progress,ct,customPng),ct);
                ClearShelfQuery();manageId=null;inArchive=false;prefs.libraryId=p.id;SavePreferences();report="已创建 "+p.name+" · "+p.Label+(importing?" · 仅导入预览中的内容":"");
            },false,true);
        },true));
        name.Focus();name.SelectAll();
    }
    void ManageFiles(GameProfile p,bool mods){
        try{
            string[] files=Library.Files(GameRoot,p,mods);
            DialogStart((mods?"模组":"资源包")+"  /  "+p.name,mods?"请先关闭游戏。停用将追加 .disabled 后缀。模组是可执行代码，添加前请确认来源和依赖。":"将 ZIP 加入资源包目录，再在游戏内选择。停用可暂时移出游戏列表。");
            var top=new WrapPanel{Margin=new Thickness(0,4,0,6)};Add(Dialog,top);
            Chip(top,"＋ 添加本地文件",()=>PickContent(p,mods),true);
            if(mods&&p.Searchable)Chip(top,"在线找模组",()=>{Dismiss();FindLocal(p);});
            Chip(top,"打开目录",()=>{
                try{
                    var path=Library.Content(GameRoot,p,mods);Directory.CreateDirectory(path);
                    Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
                }catch{Notice("目录不可用","请检查游戏目录。");}
            });
            if(files.Length==0)TextLine(Dialog,"还没有"+(mods?"模组":"资源包")+"。",15,"#B0C8DE",8);
            var rows=new StackPanel();var scroll=new ScrollViewer{Content=rows,MaxHeight=285,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};Add(Dialog,scroll);
            Action<string,bool> change=(f,remove)=>{
                try{Library.Toggle(GameRoot,p,mods,f,remove);ManageFiles(p,mods);}
                catch{Notice("文件未更改","请关闭游戏，核对文件格式和同名文件后再试。");}
            };
            foreach(var file in files){
                bool disabled=file.EndsWith(".disabled",StringComparison.OrdinalIgnoreCase);
                var line=new DockPanel{Margin=new Thickness(0,4,3,4)};Add(rows,line);
                if(mods&&p.serverId!=null&&Library.ManagedMod(GameRoot,p,IO.GetFileName(file))){
                    Right(line,ActionButton("清单管理",()=>{Dismiss();OpenServerById(p.serverId);}));
                    Add(line,Trimmed(IO.GetFileName(file),14,"#A9DFD5"));continue;
                }
                var remove=ActionButton("移出",()=>{
                    DialogStart("移出「"+IO.GetFileName(file)+"」？","这会影响依赖它的内容。文件将保留在当前实例 game 同级的 removed 子目录。");
                    DialogActions(ActionButton("确认移出",()=>change(file,true)),ActionButton("取消",()=>ManageFiles(p,mods),true));
                });
                remove.MinWidth=58;remove.Padding=new Thickness(9,6,9,6);Right(line,remove);
                var state=ActionButton(disabled?"恢复":mods?"停用":"收起",()=>change(file,false));
                state.MinWidth=58;state.Padding=remove.Padding;state.Margin=new Thickness(5,0,5,0);Right(line,state);
                var info=Trimmed(IO.GetFileName(file),14,disabled?"#97A9C0":"#E3F1FF");info.VerticalAlignment=VerticalAlignment.Center;Add(line,info);
            }
            DialogActions(ActionButton("完成",()=>{Dismiss();RefreshShelf();},true));
        }catch{Notice("无法读取文件列表","请检查本机目录内是否有无法访问的文件。");}
    }
    void PickContent(GameProfile p,bool mods){
        var picker=new Picker{Filter=mods?"本地模组|*.jar":"资源包|*.zip",CheckFileExists=true,Multiselect=true};
        if(picker.ShowDialog(this)!=true)return;
        var names=picker.FileNames;
        DialogStart("加入「"+p.name+"」","原件保留，不覆盖同名文件。"+(mods?"模组会执行第三方代码，请确认版本、前置和来源。":"游戏内需手动选用资源包。"));
        TextLine(Dialog,String.Join("\n",names.Select(f=>IO.GetFileName(f))),14,"#BBDEEF",5);
        DialogActions(ActionButton("取消",()=>ManageFiles(p,mods)),ActionButton("确认添加",()=>{
            Dismiss();
            RunTask("添加本机文件",async ct=>{
                var progress=UpdateLibrary(ct);var root=GameRoot;
                await Task.Run(()=>Library.Add(root,p,mods,names,new PackItem[0],progress,ct),ct);
                report="已加入 "+names.Length+" 个文件。";
            },false,true,()=>ManageFiles(p,mods));
        },true));
    }
    void DownloadPage(){
        Heading("下载","获取游戏、整合包与模组。");
        Row("Minecraft Java 版","安装原版游戏，或选择 Fabric、Forge 等加载器创建实例。",
            ActionButton("新建实例",()=>NewGame(false),true));
        Row("整合包","导入 Modrinth 整合包、ZIP、已有实例或服主清单。服务器整合包可在「多人联机」中同步。",
            ActionButton("导入",ImportGame,true));
        Row("模组","向已有实例添加 Modrinth 模组，自动核对前置与版本。",
            ActionButton("添加模组",ChooseModTarget,true));
        var note=Copy("模组与整合包可能包含可执行代码，请确认来源可信。",13,"#9FB9D8");
        note.Margin=new Thickness(0,18,0,0);Add(Body,note);
    }
    void ChooseModTarget(){
        int skipped;
        var all=Library.List(GameRoot,out skipped).Where(g=>!g.archived&&g.Searchable&&!g.handoff).ToArray();
        if(all.Length==0){
            DialogStart("添加模组","添加模组需要带加载器的实例。可先新建模组实例，或导入已有实例。");
            DialogActions(ActionButton("取消",Dismiss),ActionButton("新建模组实例",()=>{Dismiss();ConfigureNew(null,true,null);},true));
            return;
        }
        DialogStart("选择实例","选择要添加模组的实例。操作前请退出该实例的游戏。");
        foreach(var target in all){
            var p=target;
            var line=new DockPanel{Margin=new Thickness(0,6,0,6)};
            var choose=ActionButton("选择",()=>{Dismiss();FindLocal(p);});
            DockPanel.SetDock(choose,Dock.Right);Add(line,choose);
            var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,14,0)};
            Add(text,Copy(p.name,16,"#F2F7FF",true));
            Add(text,Copy(p.Label,13,"#B4CDE7"));
            Add(line,text);Add(Dialog,line);
        }
        DialogActions(ActionButton("取消",Dismiss));
    }
    void FindLocal(GameProfile p){
        var root=GameRoot;
        RunTask("选择 Modrinth 模组",async ct=>{
            var pack=new ServerPack{LocalLibrary=true,LocalPlatform=p.Platform,Minecraft=p.mc,Loader=p.Fabric?p.loader:p.external,Name=p.name};
            var draft=await BrowseMods(new ServerEntry{name=p.name},pack,new PersonalChoice[0],ct,true);
            if(draft==null||!draft.Any(x=>x.active))return;
            Progress("正在核对前置与版本",5);
            var result=await Task.Run(()=>new Modrinth(pack,ct).Resolve(draft),ct);
            pack.Items=result.Merge(pack);
            await Task.Run(()=>Modrinth.Verify(pack,ct),ct);
            ct.ThrowIfCancellationRequested();
            var ok=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            DialogStart("加入「"+p.name+"」",p.Label+"   ·   共 "+pack.Items.Length+" 项。确认后从 Modrinth 下载并核对摘要。模组含可执行代码。联机前请核对服务端要求。");
            foreach(var row in pack.Items){
                TextLine(Dialog,(row.Side=="library"?"前置  ·  ":"自选  ·  ")+row.Name,16,"#F8E7B7",7,true);
                TextLine(Dialog,row.Environment+"\n"+row.Credit+" / "+row.Version,13,"#B4D5EE");
            }
            TextLine(Dialog,result.Describe(),13,"#ABDBD1",10);
            TextLine(Dialog,"本机已有同名同摘要文件会复用。按实例核对文件与加载器。Fabric 另查编号与声明冲突。手动文件、嵌入前置和其他加载器的依赖版本仍需自行核对。不会覆盖或更新手动文件。",14,"#E2E9F5",8);
            DialogActions(ActionButton("取消",()=>ok.TrySetResult(false)),ActionButton("确认下载",()=>ok.TrySetResult(true),true));
            using(ct.Register(()=>ok.TrySetCanceled()))if(!await ok.Task)return;
            Dismiss();ct.ThrowIfCancellationRequested();
            var progress=UpdateLibrary(ct);
            await Task.Run(()=>Library.Add(root,p,true,new string[0],pack.Items,progress,ct),ct);
            report="已核对并加入本次选择，可在「模组」中管理。";
        },false,true);
    }
}
}
