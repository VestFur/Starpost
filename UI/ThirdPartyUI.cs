using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Starpost {
sealed partial class MainWindow {
    void ThirdPartySection(){
        var list=ThirdParty.List(Home);
        Section("第三方认证账户");
        Row("authlib-injector 兼容服务",
            list.Length==0?"尚未添加。适用于提供 Yggdrasil 认证的第三方服务器；账号密码只用于本次认证，不会保存。":"已保存 "+list.Length+" 个第三方账户，当前选用「"+CurrentThirdPartyName(list)+"」。",
            ActionButton("添加账户",()=>AddThirdPartyDialog(null,null),list.Length==0));
        foreach(var entry in list){
            var a=entry;
            Row(a.Name+(a.Current?"   ·   "+I18n.T("当前"):""),"认证服务器  ·  "+a.Server,ActionButton("管理",()=>ManageThirdParty(a)),true);
        }
    }
    string CurrentThirdPartyName(ThirdParty.Label[] list){
        for(int i=0;i<list.Length;i++)if(list[i].Current)return list[i].Name;
        return "";
    }
    void ThirdPartyLaunch(GameProfile p,string address){
        var list=ThirdParty.List(Home);
        if(list.Length==0){
            DialogStart("第三方认证账户","尚未添加第三方认证账户。请先准备 HTTPS 认证服务器地址与账号；密码仅用于本次认证，不会写入本机。");
            DialogActions(ActionButton("返回",Dismiss),ActionButton("添加账户",()=>{Dismiss();AddThirdPartyDialog(p,address);},true));
            return;
        }
        DialogStart("选择第三方认证账户",p.name+"  ·  "+p.Label+"。启动前会保存本次选择的账户，并准备经过摘要校验的 authlib-injector。");
        foreach(var entry in list){
            var a=entry;
            var line=new DockPanel{LastChildFill=true,Margin=new Thickness(0,8,0,2)};
            var pick=ActionButton(a.Current?"使用当前账户":"使用此账户",()=>{
                Dismiss();PrepareNow(p,true,GameRoot,null,false,address,"thirdparty",a.Key);
            },a.Current);
            DockPanel.SetDock(pick,Dock.Right);Add(line,pick);
            var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,12,0)};
            Add(text,I18n.Raw(Copy(a.Name+(a.Current?"   ·   "+I18n.T("当前"):""),15,"#F6F8FF",true)));
            Add(text,Copy(a.Server,13,"#B9CCE8"));Add(line,text);Add(Dialog,line);
        }
        TextLine(Dialog,"第三方认证令牌在本机加密保存，有效期约 12 小时；到期后请重新添加或认证。",13,"#FFDB8A",10);
        DialogActions(ActionButton("返回",Dismiss),ActionButton("管理账户",()=>{Dismiss();AddThirdPartyDialog(p,address);},true));
    }
    void ManageThirdParty(ThirdParty.Label a){
        DialogStart("管理 "+a.Name,"认证服务器  ·  "+a.Server+"。可切换当前账户，或移除本机保存的令牌。");
        DialogActions(ActionButton("返回",Dismiss),ActionButton("移除记录",()=>{
            Dismiss();
            RunTask("移除第三方账户",async ct=>{
                await Task.Run(()=>ThirdParty.Forget(Home,a.Key,ct),ct);
                report="已移除第三方账户 "+a.Name;
            },true);
        }),ActionButton(a.Current?"已选用":"设为当前",()=>{
            Dismiss();
            RunTask("切换第三方账户",async ct=>{
                await Task.Run(()=>ThirdParty.Select(Home,a.Key,ct),ct);
                report="已选用第三方账户 "+a.Name;
            },true);
        },!a.Current));
    }
    void AddThirdPartyDialog(GameProfile p,string address){
        DialogStart("添加第三方认证账户","填写认证服务器根地址与账号。密码只用于本次认证并被立即丢弃；返回的访问令牌由当前 Windows 账户加密保存。");
        var server=Field("认证服务器地址  ·  HTTPS，例如 https://auth.example.net", "",240);
        var name=Field("账号", "",254);
        Add(Dialog,Copy("密码",14,"#D3E2F8"));
        var pass=new PasswordBox{MaxLength=1024,FontSize=15,Padding=new Thickness(9,5,9,5),Margin=new Thickness(0,3,0,4),Background=Ink("#0B1529"),Foreground=Ink("#FFFFFF"),CaretBrush=Ink("#FFFFFF"),BorderBrush=Ink("#556583")};
        Add(Dialog,pass);
        TextLine(Dialog,"不保存密码。部分第三方服务要求专用密码或开启游戏登录权限，请以该服务说明为准。",13,"#B9CCE8",4);
        var warning=TextLine(Dialog,"",13,"#FFCB91",3);
        DialogActions(ActionButton("取消",()=>{Dismiss();if(p!=null)ThirdPartyLaunch(p,address);}),ActionButton("认证并保存",()=>{
            if(preview){ShowInfoInline(warning,"预览模式不会连接认证服务。");return;}
            string s=server.Text.Trim(),u=name.Text.Trim(),pw=pass.Password;
            if(s.Length==0||u.Length==0||pw.Length==0){ShowInfoInline(warning,"请填写认证服务器地址、账号和密码。");return;}
            pass.Password="";
            Dismiss();
            RunTask("第三方账户认证",async ct=>{
                await Task.Run(()=>ThirdParty.Add(Home,s,u,pw,ct),ct);pw=null;
                report="已认证并保存第三方账户";
            },true);
        },true));
        server.Focus();
    }
    static void ShowInfoInline(System.Windows.Controls.TextBlock target,string text){target.Text=I18n.T(text);}
}
}
