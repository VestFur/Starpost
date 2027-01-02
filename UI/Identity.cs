using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
namespace Starpost {
sealed partial class MainWindow {
    // A new-instance suggestion never becomes the physical directory identity.
    sealed class TitleDraft {
        readonly HashSet<string> titles;
        readonly string suffix=Guid.NewGuid().ToString("N").Substring(0,4).ToUpperInvariant();
        readonly TextBox box;
        bool editing,owned;
        public TitleDraft(TextBox name,HashSet<string> known){
            titles=known;box=name;
            name.TextChanged+=(s,e)=>{if(!editing)owned=true;};
        }
        public void Update(string mc,string platform,string loader){
            if(owned)return;
            string baseName=mc.Trim()==""?"Minecraft":mc.Trim();string kind=(platform??"").Trim();string loaderText=(loader??"").Trim();
            bool plain=kind.Length==0||kind.Equals("Vanilla",StringComparison.OrdinalIgnoreCase)||kind.Equals("原版",StringComparison.OrdinalIgnoreCase);
            string stem=plain?baseName:baseName+"-"+((kind+" "+loaderText).Trim().Replace(" ","-"));
            string value=Library.SuggestTitle(titles,stem,suffix);
            if(box.Text==value)return;
            editing=true;
            try{box.Text=value;}finally{editing=false;}
        }
    }
    static bool MatchesInstance(GameProfile p,string query){
        if(String.IsNullOrWhiteSpace(query))return true;
        string text=p.name+" "+p.mc+" "+p.Label+" "+p.Platform+" "+p.memo+" "+p.category+(p.favorite?" ★ 收藏 favorite":"");
        return query.Split(new[]{' ','　'},StringSplitOptions.RemoveEmptyEntries)
            .All(part=>text.IndexOf(part,StringComparison.OrdinalIgnoreCase)>=0);
    }
    void ClearShelfQuery(){
        if(UI<TextBox>("ShelfQuery").Text!="")UI<TextBox>("ShelfQuery").Clear();
    }
    Border ProfileTile(GameProfile p,int size){
        string fg="#DDFFF4",bg="#265650",label="V";
        switch(p.Platform){
            case "fabric":bg="#5C4732";fg="#FFE2A9";label="F";break;
            case "forge":bg="#334664";fg="#CCE4FF";label="F";break;
            case "neoforge":bg="#693F37";fg="#FFD5BF";label="N";break;
            case "quilt":bg="#493761";fg="#ECDEFF";label="Q";break;
            case "other":bg="#354465";fg="#C8DCF7";label="+";break;
        }
        var b=new Border{Width=size,Height=size,CornerRadius=new CornerRadius(size*.24),VerticalAlignment=VerticalAlignment.Center,
            Margin=new Thickness(0,0,size<44?9:15,0),Background=Ink(bg)};
        if(p.thumbnail!=null)try{
            var data=Library.ReadIcon(GameRoot,p);
            if(data!=null){b.Background=new ImageBrush(LocalThumb(data));return b;}
        }catch{}
        var t=I18n.Raw(Copy(label,size*.47,fg,true));
        t.VerticalAlignment=VerticalAlignment.Center;t.HorizontalAlignment=HorizontalAlignment.Center;b.Child=t;
        return b;
    }
    void InstanceHeading(Panel parent,GameProfile p){
        var line=new DockPanel{Margin=new Thickness(0,13,0,0)};
        Add(line,ProfileTile(p,58));
        var text=new StackPanel();
        Add(text,I18n.Raw(Trimmed(p.name,28,"#FFF4DA",true)));
        Add(text,Trimmed("Minecraft   "+p.Label,16,"#C1D8F4"));
        Add(line,text);Add(parent,line);
        if(!String.IsNullOrWhiteSpace(p.memo))I18n.Raw(TextLine(parent,p.memo,15,"#DFEBF3",11));
    }
    void EditIdentity(GameProfile p){
        DialogStart("版本资料","名称、备注和图标只在本机显示。修改后保留原来的游戏目录。");
        var name=Field("版本名称",p.name,48);
        var note=Field("备注（可选）",p.memo,72);
        var category=Field("分类（可选，最多 24 字符）",p.category??"",24);
        var favorite=new CheckBox{Content=I18n.T("标记为收藏"),IsChecked=p.favorite,Foreground=Palette.Text(),Margin=new Thickness(0,8,0,6)};
        Add(Dialog,favorite);
        string selected=null;bool changed=false;
        string existing=null;
        try{var bytes=Library.ReadIcon(GameRoot,p);if(bytes!=null)existing=Convert.ToBase64String(bytes);}catch{}
        AddIconPicker(existing,s=>{selected=s;changed=true;});
        var warning=TextLine(Dialog,"",14,"#FFCA97",4);
        DialogActions(ActionButton("取消",Dismiss),ActionButton("保存",()=>{
            try{
                Library.EditMeta(GameRoot,p,name.Text,note.Text,category.Text,favorite.IsChecked==true,changed,selected);
                Dismiss();manageId=null;ClearShelfQuery();SetProfile(p.id,false);
            }catch(Exception e){warning.Text=FriendlyConfigError(e);}
        },true));
        name.Focus();name.SelectAll();
    }
}
}
