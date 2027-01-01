using System;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using IO=System.IO.Path;
namespace Starpost {
sealed partial class MainWindow {
    static string FriendlyConfigError(Exception ex){
        return I18n.T(ex is InvalidDataException&&ex.Message.Length<166?ex.Message:
            "未能打开或保存，请先退出游戏，并检查格式、权限及文件是否已被改动。");
    }
    CheckBox AudioChoice(){
        var box=new CheckBox{Content="稍后补齐缺少的音乐和唱片",Foreground=Brushes.White,FontSize=15,Margin=new Thickness(0,8,0,6)};
        Add(Dialog,box);TextLine(Dialog,"先复用本机相同的官方文件。选择稍后仅允许缺少可选音频，不会跳过其他文件或账号核验。",13,"#BCD6EC");
        return box;
    }
    WrapPanel ManageGroup(Panel panel,string name){
        TextLine(panel,name,14,"#ABE2EE",20,true);
        var row=new WrapPanel{Margin=new Thickness(0,8,0,0)};Add(panel,row);return row;
    }
    string manageTab="run",manageProfile="";
    void RenderManagement(GameProfile p,Panel panel){
        if(manageProfile!=p.id){manageProfile=p.id;manageTab="run";}
        var top=new DockPanel();Add(panel,top);
        Right(top,ActionButton("返回版本",()=>{manageId=null;RefreshShelf();}));
        Add(top,Trimmed("管理  ·  "+p.name,22,"#FFF4D8",true));
        int heap=p.heapMiB==0?(prefs.defaultHeapMiB==0?3072:prefs.defaultHeapMiB):p.heapMiB;
        TextLine(panel,p.Label+"   /   "+(String.IsNullOrEmpty(p.java)?"自动 Java":"本机 Java")+"   /   "+heap+" MiB",14,"#CBDDF6",7);
        var tabs=new WrapPanel{Margin=new Thickness(0,4,0,14)};Add(panel,tabs);
        foreach(var pair in new[]{new[]{"run","运行"},new[]{"content","内容"},new[]{"instance","版本与数据"}}){
            string key=pair[0];bool active=manageTab==key;
            var b=new Button{Content=pair[1],FontSize=14,Padding=new Thickness(16,8,16,8),Margin=new Thickness(0,0,7,0),Background=Ink(active?"#2A5B67":"#182A45"),Foreground=Ink(active?"#FFE1A4":"#D3E0F2")};
            b.Click+=(s,e)=>{manageTab=key;RefreshShelf();};Add(tabs,b);
        }
        if(manageTab=="run"){
            var settings=ManageGroup(panel,"版本与运行");
            if(p.serverId==null)Chip(settings,"游戏版本",()=>ConfigureNew(null,false,p,true));
            else Chip(settings,"服务器与更新",()=>OpenServerById(p.serverId));
            if(!p.handoff)Chip(settings,"Java 与启动",()=>RuntimeOptions(p));
            Chip(settings,"配置文件",()=>EditSettings(p));
            if(!p.handoff)Chip(settings,"核对与修复",()=>PrepareProfile(p,false));
            TextLine(panel,"Java、内存、JVM 参数、游戏参数、窗口尺寸与全屏均在「Java 与启动」中设置。受管版本的版本与模组保持锁定。",13,"#BBD2E9",2);
        }else if(manageTab=="content"){
            var content=ManageGroup(panel,"游戏内容");
            if(p.Mods)Chip(content,"模组",()=>ManageFiles(p,true));
            else Chip(content,"选择加载器",()=>ConfigureNew(null,true,p,true));
            Chip(content,"内容中心",()=>ContentCenter(p),true);
            if(p.packProof!=null)Chip(content,"核对原包",()=>ComparePack(p));
            Chip(content,"复用本机资源",LocalAssets);
            TextLine(panel,"查看或编辑文件前，请先关闭正在使用此版本的游戏。",13,"#BBD2E9",2);
        }else{
            var more=ManageGroup(panel,"版本与数据");
            Chip(more,"打开目录",()=>OpenGame(p));Chip(more,"世界与备份",()=>WorldDialog(p));Chip(more,"日志与诊断",()=>DiagnosticsDialog(p));Chip(more,"名称与图标",()=>EditIdentity(p));
            Chip(more,"另存副本",()=>CopyInstance(p));Chip(more,"归档",()=>{manageId=null;ChangeProfile(p,p.name,true);});
            Chip(more,"正版启动器接力",()=>Relay(p));
            if(Engine.LocalVersion(p))Chip(more,"离线角色",()=>LocalPicker(p,false));
            TextLine(panel,p.serverId==null?"版本拥有独立目录；归档或移出列表不会删除原文件。":"跟随服务器清单的内容请在多人联机中调整。",13,"#BBD2E9",2);
        }
    }
    void CopyInstance(GameProfile p){
        DialogStart("另存副本","只复制导入预览中的文件，不继承服务器绑定、运行时与已停用项目。空白版本可直接新建。");
        var saves=new CheckBox{Content="复制支持的单人存档",Foreground=Brushes.White,FontSize=14};Add(Dialog,saves);
        var options=new CheckBox{Content="复制常用画面、声音与按键设置",Foreground=Brushes.White,FontSize=14};Add(Dialog,options);
        DialogActions(ActionButton("取消",Dismiss),ActionButton("预览文件",()=>{
            Dismiss();try{Library.RequireClosed(GameRoot,p);InspectInstance(Library.Game(GameRoot,p),saves.IsChecked==true,p,options.IsChecked==true);}
            catch(Exception e){Notice("无法复制",FriendlyConfigError(e));}
        },true));
    }
    void LocalAssets(){
        DialogStart("复用本机游戏资源","适用于本启动器内的全部版本。按官方索引读取 assets\\objects 中名称、大小与摘要一致的文件，不读取账号、存档或其他启动器的设置；仅复制，不建立关联删除。");
        var selected=Field("额外来源",prefs.assetObjects??"仅使用默认资源库",260);selected.IsReadOnly=true;
        Action<string> save=path=>{
            var before=prefs.assetObjects;
            try{prefs.assetObjects=path;SavePreferences();Engine.UserAssetObjects=path;Dismiss();shelfReport="已更新资源来源。下次准备或修复时复用。";RefreshUI();}
            catch{prefs.assetObjects=before;Notice("未保存","请检查启动器目录写入权限。");}
        };
        DialogActions(ActionButton("返回",Dismiss),ActionButton("恢复默认",()=>save(null)),ActionButton("选择资源目录",()=>{
            using(var picker=new System.Windows.Forms.FolderBrowserDialog{Description="选择游戏主目录、assets 或 assets\\objects",ShowNewFolderButton=false}){
                if(picker.ShowDialog()==System.Windows.Forms.DialogResult.OK)
                    try{save(Engine.AssetObjects(picker.SelectedPath));}catch(Exception e){Notice("目录不可用",FriendlyConfigError(e));}
            }
        },true));
    }
    void RuntimeOptions(GameProfile p){
        DialogStart("Java 与内存",p.name+"  ·  Java "+Engine.MajorFor(p.mc)+" x64。使用外部启动器接力时，请在外部启动器中设置。");
        string file=p.java;bool picked=false;
        var java=Field("Java 运行环境",file??I18n.T("自动准备匹配版本"),260);java.IsReadOnly=true;
        var row=new WrapPanel{Margin=new Thickness(0,8,0,0)};Add(Dialog,row);
        Chip(row,"自动准备",()=>{file=null;picked=true;java.Text="自动准备匹配版本";});
        Chip(row,"选择 javaw.exe",()=>{
            var pick=new Microsoft.Win32.OpenFileDialog{CheckFileExists=true,Filter="Java · 请选择 bin 下的 javaw.exe|javaw.exe"};
            if(pick.ShowDialog(this)==true){file=pick.FileName;java.Text=file;picked=true;}
        });
        TextLine(Dialog,"请选择可信的本机 Java。",13,"#EAD2A3",1);
        var ram=Field("最大内存（MiB）  ·  请给系统留出空间",(p.heapMiB==0?(prefs.defaultHeapMiB>0?prefs.defaultHeapMiB:3072):p.heapMiB).ToString(),5);
        var presets=new WrapPanel{Margin=new Thickness(0,8,0,0)};Add(Dialog,presets);
        foreach(int value in new[]{2,3,4,6,8}){
            var preset=Chip(presets,value+" GiB",()=>ram.Text=(value*1024).ToString());
            preset.MinWidth=0;preset.Width=84;preset.Padding=new Thickness(6,8,6,8);
            Action mark=()=>{preset.Background=Ink(ram.Text==(value*1024).ToString()?"#236761":"#304360");};
            ram.TextChanged+=(s,e)=>mark();mark();
        }
        var warning=TextLine(Dialog,"",14,"#FFCB91",3);
        TextLine(Dialog,"启动参数",16,"#F3F7FF",4,true);
        TextLine(Dialog,"每项以空格分隔，含空格时用双引号包裹。内存、类路径、账户令牌与游戏目录由启动器管理。",13,"#B8CBDF",0);
        TextLine(Dialog,"JVM 参数模板",14,"#D0E3F9",6);
        var templateRow=new WrapPanel{Margin=new Thickness(0,4,0,0)};Add(Dialog,templateRow);
        var warning2=TextLine(Dialog,"",13,"#FFCB91",3);
        TextBox jvm=null;
        foreach(var preset in Engine.LaunchPresets){var current=preset;Chip(templateRow,I18n.T(current.Title),()=>{if(jvm!=null)jvm.Text=current.Jvm;warning2.Text=I18n.T(current.Detail)+" "+I18n.T("保存后生效。");});}
        jvm=Field("额外 JVM 参数  ·  留空沿用全局默认",p.jvmArgs??"",2000);
        jvm.AcceptsReturn=true;jvm.TextWrapping=TextWrapping.Wrap;jvm.Height=66;
        var gameArgs=Field("额外游戏参数  ·  留空沿用全局默认",p.gameArgs??"",2000);
        gameArgs.AcceptsReturn=true;gameArgs.TextWrapping=TextWrapping.Wrap;gameArgs.Height=66;
        var ww=Field("窗口宽度  ·  留空或 0 使用游戏默认",p.windowWidth>0?p.windowWidth.ToString():"",5);
        var wh=Field("窗口高度  ·  留空或 0 使用游戏默认",p.windowHeight>0?p.windowHeight.ToString():"",5);
        var full=new CheckBox{Content="全屏启动",IsChecked=p.fullscreen,Foreground=Brushes.White,FontSize=14,Margin=new Thickness(0,6,0,4)};
        Add(Dialog,full);
        DialogActions(ActionButton("取消",Dismiss),ActionButton("恢复默认",()=>{ram.Text=(prefs.defaultHeapMiB==0?3072:prefs.defaultHeapMiB).ToString();jvm.Text="";gameArgs.Text="";ww.Text="";wh.Text="";full.IsChecked=false;file=null;picked=true;java.Text=I18n.T("自动准备匹配版本");warning2.Text=I18n.T("已填入全局默认值，保存后生效。");}),ActionButton("保存",()=>{
            try{
                int n;if(!int.TryParse(ram.Text.Trim(),out n)||n<1024||n>32768)throw new InvalidDataException("请输入 1024 到 32768 之间的整数。");
                int width,height;
                if(!int.TryParse(ww.Text.Trim(),out width)||!int.TryParse(wh.Text.Trim(),out height))throw new InvalidDataException("窗口尺寸需同时留空，或填写有效整数。");
                Engine.ValidateLaunchOptions(jvm.Text,gameArgs.Text,width,height);
                var change=p.Clone();change.heapMiB=n;
                change.jvmArgs=jvm.Text.Trim();change.gameArgs=gameArgs.Text.Trim();change.windowWidth=width;change.windowHeight=height;change.fullscreen=full.IsChecked==true;
                if(picked)Engine.SelectJava(change,file);
                Library.Configure(GameRoot,p,change);Dismiss();shelfReport="已保存 Java、内存与启动参数。启动前将再次核验。";RefreshUI();
            }catch(Exception e){warning2.Text=FriendlyConfigError(e);}
        },true));
    }
    void EditSettings(GameProfile p){
        try{
            var names=Library.ConfigNames(GameRoot,p);
            DialogStart("配置文件","可编辑 options.txt 与 config 下的常用 UTF-8 文本。替换已有文件时保留上一版，请在游戏关闭时使用。");
            var list=new ListBox{ItemsSource=names,SelectedIndex=0,FontSize=15,MaxHeight=232,MinHeight=90,Padding=new Thickness(6),Margin=new Thickness(0,8,0,4)};
            Add(Dialog,list);
            DialogActions(ActionButton("返回",Dismiss),ActionButton("打开目录",()=>OpenGame(p)),ActionButton("查看与编辑",()=>TextSettings(p,(string)list.SelectedItem),true));
        }catch(Exception e){Notice("设置不可用",FriendlyConfigError(e));}
    }
    void TextSettings(GameProfile p,string name){
        try{
            var snapshot=Library.ReadConfig(GameRoot,p,name);var history=Library.ConfigHistory(GameRoot,p,name);
            DialogStart(name,snapshot.Stamp==null?"此版本尚无 options.txt，确认保存后新建。":"保存前会备份原件；文件被其他程序改动时停止保存。");
            var editor=new TextBox{Text=snapshot.Text,AcceptsReturn=true,AcceptsTab=true,MinHeight=136,MaxHeight=235,
                FontFamily=new FontFamily("Consolas"),FontSize=15,Foreground=Brushes.White,Background=Ink("#0E1E35"),
                MaxLength=262144,Padding=new Thickness(9),HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            Add(Dialog,editor);
            var feedback=TextLine(Dialog,"",13,"#FFE09A",5);
            if(history.Length>0){
                TextLine(Dialog,"选择备份后先预览，确认保存即可恢复。",13,"#B5E0EF",5);
                var versions=new ComboBox{ItemsSource=history,MaxDropDownHeight=135,FontSize=14,Margin=new Thickness(0,5,0,0)};
                Add(Dialog,versions);
                versions.SelectionChanged+=(s,e)=>{
                    try{editor.Text=Library.ReadConfig(GameRoot,p,name,(string)versions.SelectedItem).Text;feedback.Text="正在预览备份。尚未写入。";}
                    catch(Exception ex){feedback.Text=FriendlyConfigError(ex);}
                };
            }
            Action<bool> save=backup=>{
                try{
                    Library.SaveConfig(GameRoot,p,snapshot,editor.Text,backup);
                    if(backup){TextSettings(p,name);return;}
                    Dismiss();shelfReport="已保存 "+name+(snapshot.Stamp==null?"":" · 已备份原件");RefreshUI();
                }catch(Exception e){feedback.Text=FriendlyConfigError(e);}
            };
            var copy=ActionButton("备份现有文件",()=>save(true));copy.IsEnabled=snapshot.Stamp!=null;
            DialogActions(ActionButton("返回列表",()=>EditSettings(p)),copy,ActionButton("保存",()=>save(false),true));
        }catch(Exception e){Notice("未打开设置",FriendlyConfigError(e));}
    }
}
}
