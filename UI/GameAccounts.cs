using System;
using System.Threading.Tasks;
namespace Starpost {
sealed partial class MainWindow {
    Auth.Label[] gameAccounts=new Auth.Label[0];
    string gameKey,vaultProblem,gameHint="";
    void GameEntry(){
        Row("游戏账户",!Configured?"微软登录尚未启用；可使用第三方认证账户、离线角色或正版启动器接力。":
            saved==""?"微软账户尚未选择；也可使用第三方认证账户或离线角色。":"微软当前选择  ·  "+saved+"，启动时在线核验。",ActionButton("游戏账户",()=>Navigate(6)));
    }
    void GamePageLegacy(){
        Heading("游戏账户","管理微软账号、第三方认证账户、离线角色与正版启动器接力。");
        Section("微软账户");
        if(!Configured){
            bool blank=String.IsNullOrEmpty(distribution.clientId)&&String.IsNullOrEmpty(AppRegistration.Id);
            Row(blank?"微软登录尚未启用":"微软登录未能启用",
                blank?"可使用离线角色，或通过正版启动器接力。":"请重新安装完整发行包。");
        }else{
            if(!String.IsNullOrEmpty(gameHint))Add(Body,Copy(gameHint,15,"#FFDB8A",true));
            if(vaultProblem!=null){
                Row("账号列表暂时不可用",vaultProblem,ActionButton("重新读取",ReadStateLater));
                if(vaultProblem.Contains("清除这份缓存"))
                    Row("清除无法读取的记录","仅限本应用当前登录配置。此操作需要再次确认。",ActionButton("清除缓存",()=>ForgetGame(null)));
            }else{
                var add=ActionButton("添加微软账号",()=>AuthorizeGame(null),true);
                add.IsEnabled=gameAccounts.Length<8;
                Row(saved==""?"尚未选择游戏账号":"当前选择  ·  "+saved,
                    gameAccounts.Length==8?"已保存 8 个账号。请先移除不用的记录再添加。":
                    "通过 Xbox、Java 版权益和档案核验后才会选用。本机已保存 "+gameAccounts.Length+" 个。",add);
                foreach(var entry in gameAccounts){
                    var a=entry;
                    Row(a.Name+(a.Current?"   ·   "+I18n.T("当前"):""),"启动前联网核验，切换仅影响之后启动的游戏。",
                        ActionButton("管理",()=>ManageGame(a)),true);
                }
                Row("本机保存范围","续期授权由当前 Windows 账户加密保护。清除记录不会撤销网站授权或关闭已运行的游戏。请勿在共用的 Windows 账户下保存账号。");
            }
        }
        ThirdPartySection();
        Section("离线与接力");
        Row("已有正版启动器","在「开始游戏」选择版本，从「管理」打开「正版启动器接力」。服务器整合包请先在「多人联机」同步。",ActionButton("前往开始游戏",()=>Navigate(7),!Configured));
        LocalAccountRow();
    }
    void ManageGame(Auth.Label a){
        DialogStart("管理 "+a.Name,"切换时重新核验正版权益。若授权过期，请重新授权同一个游戏账号。");
        var pick=ActionButton(a.Current?"在线核验":"核验并切换",()=>{
            Dismiss();
            RunTask("核对微软游戏账号",async ct=>{
                var result=await Task.Run(()=>Auth.Refresh(Home,distribution.clientId,a.Key,true,ct),ct);
                report="已核验并选用 "+result.Name;
            },true);
        },true);
        DialogActions(ActionButton("返回",Dismiss),ActionButton(a.Current?"退出并移除":"移除记录",()=>ForgetGame(a)),
            ActionButton("重新授权",()=>AuthorizeGame(a)),pick);
    }
    void AuthorizeGame(Auth.Label a){
        DialogStart(a==null?"添加并选用游戏账号":"重新授权 "+a.Name,
            (a==null?"请使用拥有 Java 版的微软账号。":"请在浏览器选择同一个账号，档案不符不会替换。")+
            "核验后保存在本 Windows 账户下。取消不会自动登录其他账号。");
        DialogActions(ActionButton("取消",Dismiss),ActionButton("继续微软登录",()=>{
            Dismiss();
            RunTask("获取微软设备码",async ct=>{
                var result=await SignIn(ct,a==null?null:a.Key);
                report="已核验并选用 "+result.Name;
            },true);
        },true));
    }
    void ForgetGame(Auth.Label a){
            DialogStart(a==null?"清除本应用未能读取的全部游戏账号记录？":"从本机移除 "+a.Name+"？",
            "仅删除当前 Windows 账户、此启动器和当前应用 ID 的"+(a==null?"全部本地游戏账号记录。":"这条游戏账号记录。")+
            "不会注销微软账号、撤销网站授权、删除存档或更改社区登录。下次使用需重新授权。");
        DialogActions(ActionButton("确认移除",()=>{
            Dismiss();
            RunTask("清除本机记录",async ct=>{
                await Task.Run(()=>Auth.Forget(Home,distribution.clientId,a==null?null:a.Key,ct),ct);
                report="已移除本机记录";
            },true);
        }),ActionButton("取消",Dismiss,true));
    }
}
}
