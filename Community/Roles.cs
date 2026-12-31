using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Starpost {
sealed class DisplayRole {
    public string id {get;set;}
    public string kind {get;set;}
    public string display_name {get;set;}
    public string verification {get;set;}
    public bool? visible {get;set;}
    public long revision {get;set;}
    public string Label(){
        if(kind=="offline")return "离线资料 · 未验证";
        return verification=="pending"?"微软角色申请 · 待核验":"微软角色资料 · 本端未核验";
    }
}
sealed partial class Portal {
    static void CheckRole(DisplayRole r){
        Need(r!=null && Safe(r.id) && r.id!="." && r.id!=".." && r.revision>=1 && r.visible.HasValue
            && !String.IsNullOrWhiteSpace(r.display_name) && r.display_name.Length<=128
            && ((r.kind=="offline" && r.verification=="unverified") ||
                (r.kind=="microsoft" && ((r.verification=="pending" && r.visible==false)||r.verification=="verified"))));
    }
    static void NameOk(string name){
        Need(!String.IsNullOrWhiteSpace(name) && name.Length<=32 &&
            !Regex.IsMatch(name,@"[\p{Cc}\p{Cf}]"));
    }
    internal async Task<DisplayRole[]> MyRoles(CancellationToken ct){
        PortalResult data;
        try{data=await Data("roles",null,ct).ConfigureAwait(false);}
        catch(CommunityError e){if(e.Status==0)throw new CommunityError(-3);throw;}
        if(data.roles==null)throw new CommunityError(-3);
        foreach(var r in data.roles)CheckRole(r);
        Need(data.roles.Select(r=>r.id).Distinct().Count()==data.roles.Length);
        return data.roles;
    }
    internal async Task CreateRole(string name,bool microsoft,string request,CancellationToken ct){
        NameOk(name);Need(Safe(request));
        string kind=microsoft?"microsoft":"offline";
        var result=await Data("roles",new{kind,display_name=name,request_id=request},ct).ConfigureAwait(false);
        var r=result.role;CheckRole(r);
        Need(r.visible==false && r.kind==kind && r.verification==(microsoft?"pending":"unverified"));
    }
    internal async Task UpdateRole(DisplayRole old,string name,bool visible,CancellationToken ct){
        CheckRole(old);
        if(old.kind=="offline")NameOk(name);else Need(old.display_name==name);
        Need(!visible||old.kind=="offline"||old.visible==true);
        var d=await Data("roles/"+Esc(old.id)+"/update",new{display_name=name,visible,old.revision},ct).ConfigureAwait(false);
        CheckRole(d.role);Need(d.role.id==old.id && d.role.kind==old.kind && d.role.revision>old.revision
             && d.role.visible==visible && d.role.display_name==name);
    }
    internal async Task Unlink(DisplayRole old,CancellationToken ct){
        CheckRole(old);
        await Data("roles/"+Esc(old.id)+"/unlink",new{old.revision},ct).ConfigureAwait(false);
    }
}

sealed partial class MainWindow {
    DisplayRole[] roles;
    string roleHint="";
    void LoadRoles(bool afterWrite){
        if(!afterWrite)roleHint="";
        roles=null;
        CommunityWork("读取网站角色资料",async ct=>{
            roles=await portal.MyRoles(ct);
        },()=>Navigate(5),false,false,false,true);
    }
    void RolePage(){
        Body.Children.Clear();
        CommunityBanner("角色资料","只展示网站记录，游戏账号、白名单和本地存档保持独立。","返回账号",()=>Navigate(4));
        if(!Online){Row("社区未登录","重新授权后可查看网站资料。",ActionButton("登录社区",AskPortal));return;}
        Row("本机角色","本版本没有离线游戏角色库，也不会读取现有启动器的账号。可手动填写显示资料，提交前只留在本机窗口。",ActionButton("刷新网站列表",()=>LoadRoles(false)));
        if(roleHint!="")Add(Body,Copy(roleHint,14,"#FFDC96"));
        if(roles==null){Row("尚未确认网站角色资料","请刷新列表。未读取到数据时不能提交变更。");return;}
        Row("网站资料  ·  "+roles.Length+" 条","新记录默认仅本人可见。自填名称不能证明正版归属。",ActionButton("添加显示资料",()=>RoleForm(null),true));
        foreach(var r in roles){
            string suffix=r.id.Substring(Math.Max(0,r.id.Length-6));
            Row(r.display_name+"  ·  "+(r.visible==true?"公开":"私有"),r.Label()+"    /    记录尾号 "+suffix,ActionButton("管理",()=>RoleForm(r)));
        }
    }
    void RoleForm(DisplayRole old){
        bool fresh=old==null;
        DialogStart(fresh?"添加显示资料":"管理网站资料",fresh?"请选择资料类型并填写显示名称。仅提交这两个字段及一次请求编号。":old.Label()+"。变更只影响这一条网站记录。");
        var name=Field("显示名称",fresh?"":old.display_name,32);
        var type=new ComboBox{FontSize=15,Margin=new Thickness(0,8,0,8),Padding=new Thickness(8)};
        var visible=new CheckBox{Content="公开显示这条离线资料和未验证标识",IsChecked=false,Margin=new Thickness(0,8,0,8),Foreground=Brushes.White};
        if(fresh){
            type.Items.Add("离线显示资料 · 未验证");type.Items.Add("微软角色申请 · 仅登记待核验，暂不支持验证");
            type.SelectedIndex=0;
            Add(Dialog,type);
            Add(Dialog,Copy("默认私有。申请不会登录游戏，也不证明你拥有此角色。",14,"#FFDF9D"));
        }else{
            visible.IsChecked=old.visible;
            name.IsReadOnly=old.kind!="offline";
            if(old.kind!="offline"){visible.Content="公开显示本记录（只能取消公开）";visible.IsEnabled=old.visible==true;}
            Add(Dialog,visible);
        }
        var consent=new CheckBox{Content="同意将本次选定的显示资料同步到我的 Thsown 账号",Margin=new Thickness(0,10,0,0),Foreground=Brushes.White,FontSize=14};
        Add(Dialog,consent);
        bool locked=!fresh && old.kind=="microsoft" && old.visible!=true;
        if(locked){
            consent.Visibility=Visibility.Collapsed;
            Add(Dialog,Copy("网站暂未开放正版核验。当前资料不可改名或公开，可解除关联。",14,"#FFDF9D"));
        }
        var save=ActionButton(fresh?"同步为私有":"同步修改",()=>{
            if(locked||consent.IsChecked!=true)return;
            string n=name.Text.Trim();
            if(n=="")return;
            bool ms=type.SelectedIndex==1,pub=visible.IsChecked==true;
            string request=Guid.NewGuid().ToString("N");
            CommunityWork("同步选定资料",ct=>fresh?portal.CreateRole(n,ms,request,ct):portal.UpdateRole(old,n,pub,ct),
                ()=>LoadRoles(false),false,true,false,true);
        },true);
        save.IsEnabled=false;
        if(locked)save.Visibility=Visibility.Collapsed;
        consent.Checked+=(s,e)=>save.IsEnabled=!String.IsNullOrWhiteSpace(name.Text);
        consent.Unchecked+=(s,e)=>save.IsEnabled=false;
        name.TextChanged+=(s,e)=>consent.IsChecked=false;
        type.SelectionChanged+=(s,e)=>consent.IsChecked=false;
        visible.Click+=(s,e)=>consent.IsChecked=false;
        var back=ActionButton("取消",Dismiss);
        if(fresh)DialogActions(back,save);
        else DialogActions(ActionButton("解除关联",()=>{
            DialogStart("解除「"+old.display_name+"」的关联？","网站将移除该记录的公开展示与关联。游戏角色、手札、帖子和白名单不变。");
            DialogActions(ActionButton("取消",Dismiss),ActionButton("确认解除",()=>CommunityWork("解除关联",
                ct=>portal.Unlink(old,ct),()=>LoadRoles(false),false,true,false,true)));
        }),back,save);
    }
}
}
