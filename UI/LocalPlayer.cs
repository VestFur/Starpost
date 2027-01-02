using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Starpost {
sealed partial class MainWindow {
    void LocalAccountRow(){
        Row("离线角色","仅使用本机名称，与微软账号相互独立；可在各版本中分别选用。",
            ActionButton("管理离线角色",()=>LocalPicker(null,false)));
    }
    void AddLocalPlayer(Panel row,GameProfile p,bool prepared){
        if(!Engine.LocalVersion(p))return;
        string name="";
        try{name=Engine.LocalRoster.Read(Home).Choice(p.id);}catch{}
        if(prepared&&name!=""){
            Chip(row,"离线启动 · "+name,()=>{
                if(p.Mods||p.serverId!=null)LocalPicker(p,true);
                else StartLocalGame(p,name);
            },!Configured);
            Chip(row,"切换角色",()=>LocalPicker(p,false));
        }else Chip(row,"离线角色",()=>LocalPicker(p,prepared),prepared&&!Configured);
    }
    void LocalPicker(GameProfile p,bool launch){
        Engine.LocalRoster roster;
        try{roster=Engine.LocalRoster.Read(Home);}
        catch{Notice("离线角色读取失败","已保留原记录，请检查本机数据目录。");return;}
        string selected=p==null?"":roster.Choice(p.id);
        DialogStart("离线角色",p==null?"保存名称后，可在各版本中选择。":
            p.name+"   ·   "+p.Label+"。所选角色仅对该版本生效。");
        TextLine(Dialog,"角色名称  ·  输入名称，或选择已保存的角色",15,"#E5EDFB",10);
        var names=new ComboBox{ItemsSource=roster.Names,IsEditable=true,IsTextSearchEnabled=false,
            Text=selected!=""?selected:roster.Names.FirstOrDefault()??"",FontSize=16,
            Margin=new Thickness(0,7,0,0),Padding=new Thickness(9,6,9,6),MaxDropDownHeight=170,
            Foreground=Ink("#101E33")};
        Add(Dialog,names);
        TextLine(Dialog,"1 至 16 个英文字母、数字或下划线；群服白名单至少 3 位。注意大小写，改名后可能无法对应原有背包与进度。",14,"#BBCEE6",10);
        TextLine(Dialog,"离线角色不验证账号归属，同名不会继承正版角色进度，仅用于允许离线登录的服务器。",15,"#FFDA91",11,true);
        
        if(p!=null&&p.Mods&&launch)TextLine(Dialog,"启动时会运行本版本中的模组，请确认来源可信。",14,"#FFCC8C",9);
        if(p==null)TextLine(Dialog,"支持引擎已纳入的原版与加载器版本；离线角色名可自行填写，仅用于允许离线进入的服务器。",14,"#9CE2D1",8);
        var error=TextLine(Dialog,"",14,"#FFBA89",4);
        Action<bool> choose=run=>{
            var name=(names.Text??"").Trim();
            if(!Engine.LocalName(name)){error.Text="请核对名字的长度和字符。";return;}
            try{
                if(p!=null&&(Running(p)||p.archived||!Engine.LocalVersion(p)))throw new InvalidDataException("请先退出游戏，再选择可用版本。");
                if(p!=null)Library.Game(GameRoot,p);
                Engine.LocalRoster.Choose(Home,p==null?null:p.id,name);
            }catch(InvalidDataException e){error.Text=e.Message;return;}
             catch{error.Text="角色未保存，请检查本机可写空间。";return;}
            Dismiss();
            if(run)StartLocalGame(p,name);
            else if(p!=null){shelfReport="已为本版本选择离线角色 · "+name;RefreshUI();}
            else Notice("已保存离线角色","请在「开始游戏」选择版本后启动。");
        };
        var back=ActionButton("取消",Dismiss);
        var save=ActionButton("保存角色",()=>choose(false),!launch);
        if(launch)DialogActions(back,save,ActionButton("保存并离线启动",()=>choose(true),true));
        else DialogActions(back,save);
        names.Focus();
    }
    void StartLocalGame(GameProfile p,string name){
        var root=GameRoot;
        RunTask("正在核对本机游戏文件",async ct=>{
            if(root!=GameRoot||Running(p)||Engine.LocalRoster.Read(Home).Choice(p.id)!=name)
                throw new InvalidDataException("请重新选择角色和版本。");
            launching=true;RefreshUI();
            var game=await Task.Run(()=>Engine.LaunchLocal(root,p,name,ct),ct);
            if(game==null)throw new IOException("未能启动游戏，请检查运行环境。");
            games[p.id]=game;MarkStarted(p);
            game.Exited+=(s,e)=>Dispatcher.BeginInvoke(new Action(()=>{
                if(tab==7&&work==null&&!OverlayVisible){
                    int code=0;try{code=game.ExitCode;}catch{}
                    shelfReport=code==0?"游戏已退出":"游戏异常退出，请检查 Java、显卡与模组兼容性。";
                    RefreshUI();
                }
            }));
            game.EnableRaisingEvents=true;
            report="已请求启动 · 本机离线角色 "+name+"，未登录微软账号";
        },false,true);
    }
}
}
