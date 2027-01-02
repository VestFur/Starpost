using System.Text;
using System.Web.Script.Serialization;
using IO=System.IO.Path;
using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Starpost {
sealed partial class MainWindow {
    sealed class SkinCopy {
        public string Owner,Name,Info,Data;
        public bool Slim;
        internal BitmapSource Image(){using(var m=new MemoryStream(Convert.FromBase64String(Data)))return Picture(m,true);}
    }
    SkinCopy staged;
    string activeActor;
    void AccountRail(){
        BeginSide(L("账户与角色","Accounts"));
        Choices("account",new[]{"microsoft","offline","thirdparty"},new[]{L("微软正版","Microsoft"),L("离线角色","Offline players"),L("第三方账户","Third party")},accountTab350,SetAccountTab350);
    }
    bool showLayers=true;
    static BitmapSource GuideSkin(){
        var pixels=new uint[64*64];
        Action<int,int,int,int,uint> fill=(x,y,w,h,color)=>{
            for(int row=y;row<y+h;row++)for(int col=x;col<x+w;col++)pixels[row*64+col]=color;
        };
        const uint hair=0xff523943,face=0xffffcd9d,coat=0xff438384,trim=0xfff4af55,shoe=0xff593e38,pants=0xff364963;
        fill(0,0,32,16,hair);fill(8,10,8,6,face);fill(8,10,3,1,hair);fill(14,10,2,2,hair);
        fill(9,12,2,1,0xff403645);fill(13,12,2,1,0xff403645);fill(11,14,2,1,0xffdf9378);
        fill(32,0,32,10,coat);fill(32,9,32,1,trim);fill(0,16,16,16,pants);fill(0,30,16,2,shoe);
        fill(16,48,16,16,pants);fill(16,62,16,2,shoe);fill(16,16,40,16,coat);fill(32,48,16,16,coat);
        fill(40,30,16,2,face);fill(32,62,16,2,face);fill(40,29,16,1,trim);fill(32,61,16,1,trim);
        fill(16,36,24,2,trim);fill(25,38,2,4,trim);fill(16,29,24,1,shoe);fill(23,29,2,1,trim);
        fill(34,24,4,2,0xff72adaa);fill(35,23,2,4,0xff72adaa);
        var bmp=BitmapSource.Create(64,64,96,96,PixelFormats.Bgra32,null,pixels,256);bmp.Freeze();return bmp;
    }
    static Image Pixel(BitmapSource image){
        var art=new Image{Source=image,Stretch=Stretch.Fill};
        RenderOptions.SetBitmapScalingMode(art,BitmapScalingMode.NearestNeighbor);return art;
    }
    static FrameworkElement Figure(BitmapSource atlas,bool back,bool slim,bool outer){
        var canvas=new Canvas{Width=16,Height=32};
        int k=atlas.PixelWidth/64;bool old=atlas.PixelHeight!=atlas.PixelWidth;
        Action<int,int,int,int,int,int,bool> part=(x,y,w,h,u,v,mirror)=>{
            var art=Pixel(new CroppedBitmap(atlas,new Int32Rect(u*k,v*k,w*k,h*k)));
            art.Width=w;art.Height=h;
            if(mirror){art.RenderTransformOrigin=new Point(.5,.5);art.RenderTransform=new ScaleTransform(-1,1);}
            Canvas.SetLeft(art,x);Canvas.SetTop(art,y);canvas.Children.Add(art);
        };
        for(int layer=0;layer<=(outer?1:0);layer++){
            part(4,0,8,8,(back?24:8)+layer*32,8,false);
            if(old&&layer==1)break;
            part(4,8,8,12,back?32:20,20+layer*16,false);
            int w=slim?3:4;
            int arm=back?48+w:44,leg=back?12:4;
            part(back?12:4-w,8,w,12,arm,20+layer*16,false);
            part(back?4-w:12,8,w,12,old?arm:(back?40+w:36)+16*layer,old?20:52,old);
            part(back?8:4,20,4,12,leg,20+layer*16,false);
            part(back?4:8,20,4,12,old?leg:(back?28:20)-16*layer,old?20:52,old);
        }
        return new Viewbox{Child=canvas,Stretch=Stretch.Uniform,Margin=new Thickness(4,0,4,0)};
    }
    static int Dimension(byte[] a,int i){return a[i]*16777216+a[i+1]*65536+a[i+2]*256+a[i+3];}
    internal static BitmapSource Picture(Stream stream,bool skin){
        if(stream.Length<45||stream.Length>(skin?4194304:33554432))throw new InvalidDataException();
        var header=new byte[24];stream.Position=0;
        if(stream.Read(header,0,24)!=24||!header.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})||Encoding.ASCII.GetString(header,12,4)!="IHDR")throw new InvalidDataException();
        int w=Dimension(header,16),h=Dimension(header,20);
        if(w<1||h<1||w>8192||h>8192||(long)w*h>24000000)throw new InvalidDataException();
        if(skin&&(w%64!=0||w>1024||(w!=h&&w!=2*h)))throw new InvalidDataException();
        stream.Position=0;
        var decoder=new PngBitmapDecoder(stream,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
        var bmp=decoder.Frames[0];if(bmp.PixelWidth!=w||bmp.PixelHeight!=h)throw new InvalidDataException();
        var copy=new WriteableBitmap(bmp);copy.Freeze();return copy;
    }
    static string SkinPath(string name){
        if(!Engine.LocalName(name))throw new InvalidDataException();
        string path=IO.Combine(Home,"player-previews","skin-"+BitConverter.ToString(Encoding.ASCII.GetBytes(name))+".json");
        Library.Check(path);return path;
    }
    static JavaScriptSerializer SkinSerializer(){return new JavaScriptSerializer{MaxJsonLength=6000000,RecursionLimit=6};}
    static SkinCopy ReadSkin(string name){
        string file=SkinPath(name);if(!File.Exists(file))return null;
        if(new FileInfo(file).Length>6000000)throw new InvalidDataException();
        var skin=SkinSerializer().Deserialize<SkinCopy>(File.ReadAllText(file));
        if(skin!=null&&skin.Owner!=name)throw new InvalidDataException();
        return skin;
    }
    static BitmapSource SkinFor(string name){
        try{var skin=ReadSkin(name);if(skin!=null)return skin.Image();}catch{}
        return GuideSkin();
    }
    void StageSkin(string name){
        var pick=new Microsoft.Win32.OpenFileDialog{Filter="PNG|*.png",CheckFileExists=true};
        if(pick.ShowDialog(this)==true)ReadPreview(name,pick.FileName);
    }
    void ReadPreview(string name,string file){
        try{
            if(!IO.GetExtension(file).Equals(".png",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException();
            using(var stream=File.OpenRead(file)){
                var image=Picture(stream,true);stream.Position=0;
                using(var ms=new MemoryStream()){
                    stream.CopyTo(ms);
                    staged=new SkinCopy{Owner=name,Name=IO.GetFileName(file),Data=Convert.ToBase64String(ms.ToArray()),Info=image.PixelWidth+" × "+image.PixelHeight};
                }
            }
            RefreshUI();
        }catch{Notice(L("无法使用皮肤","Invalid skin"),L("请选择 64×64 或 64×32 的整数倍 PNG，最大宽度 1024，最多 4 MiB。","Use a multiple of 64×64 or 64×32, up to 1024 px and 4 MiB."));}
    }
    void DropStage(){staged=null;}
    void SaveSkin(SkinCopy current,bool reset){
        try{
            string path=SkinPath(activeActor);Directory.CreateDirectory(IO.GetDirectoryName(path));
            string next=path+"."+Guid.NewGuid().ToString("N"),bak=path+".bak";
            Library.Check(bak);var skin=reset?null:staged??current;
            if(skin!=null){if(skin.Owner!=activeActor)throw new InvalidDataException();skin.Image();}
            try{
                File.WriteAllText(next,SkinSerializer().Serialize(skin));
                if(File.Exists(path))File.Replace(next,path,bak);else File.Move(next,path);
            }finally{if(File.Exists(next))File.Delete(next);}
            DropStage();RefreshUI();
        }catch{RefreshUI();Notice(L("未保存皮肤","Skin not saved"),L("请检查目录权限。","Check folder permissions."));}
    }
    void Wardrobe(GameProfile p,Engine.LocalRoster roster){
        var players=roster.Names;string selected=p==null?"":roster.Choice(p.id);
        string actor=activeActor=players.Contains(activeActor)?activeActor:players.Contains(selected)?selected:players.First();
        if(staged!=null&&staged.Owner!=actor)DropStage();
        SkinCopy current=null;bool unreadable=false;try{current=ReadSkin(actor);}catch{unreadable=true;}
        var item=staged??current;bool assigned=p!=null&&selected==actor&&HomeMode(p)=="offline";
        ObjectHeader(actor,L("离线角色","Offline player"),Avatar(actor,64),
            staged==null?Act("skin.pick",L("选择皮肤","Choose skin"),()=>StageSkin(actor),"primary"):
                Act("skin.save",L("保存皮肤","Save skin"),()=>SaveSkin(current,false),"primary"));
        ObjectSide(true,L("账户与角色","Players"),players.ToArray(),"actor."+actor,i=>"actor."+players[i],
            i=>Avatar(players[i],36),i=>players[i]==selected?L("当前版本","Assigned"):
                L("本机角色","Local player"),i=>{activeActor=players[i];DropStage();RefreshUI();});
        var providers=Choice("account.provider",new[]{L("微软正版","Microsoft"),L("离线角色","Offline players"),L("第三方账户","Third party")},1,155,
             i=>{DropStage();SetAccountTab350(new[]{"microsoft","offline","thirdparty"}[i]);});
        providers.Width=Double.NaN;providers.MinWidth=100;providers.Margin=new Thickness(0,0,0,8);
        UI<StackPanel>("PageSideTitle").Children.Insert(1,providers);
        if(unreadable)Add(Body,HomeText(L("原预览不可读","Preview unavailable"),13,Palette.Warn()));
        var create=Act("actor.new",L("＋ 新建角色","+ New player"),AddOfflineDialog350,"secondary");
        create.Margin=new Thickness(0,8,0,0);Add(UI<StackPanel>("PageSideFoot"),create);
        BitmapSource atlas=null,active=null;
        try{active=current==null?GuideSkin():current.Image();}
        catch{Add(Body,HomeText(L("当前副本不可读，可重新选择或还原。","Unreadable copy. Replace or reset it."),13,Palette.Warn()));}
        atlas=staged==null?active:staged.Image();
        var label=TagAs(Line((staged!=null?L("待保存  ·  ","Unsaved  ·  "):L("当前皮肤  ·  ","Current  ·  "))+
            (item==null?L("驿站向导","Station guide"):item.Name+"   "+item.Info),14,staged!=null?Palette.Warn():Palette.Text(),true),"skin.label");
        label.ToolTip=label.Text;label.Margin=new Thickness(0,1,0,10);Add(Body,label);
        if(atlas!=null){
            bool slim=item!=null&&item.Slim;
            var preview=new Grid{Margin=new Thickness(0,14,0,12)};
            for(int j=0;j<3;j++){
                preview.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(j==2?1.45:1,GridUnitType.Star)});
                var lane=new DockPanel{Margin=new Thickness(6,0,6,0)};
                var bottom=Line(j==0?L("正面","Front"):j==1?L("背面","Back"):L("源贴图","Texture"),12,Palette.Muted());
                bottom.HorizontalAlignment=HorizontalAlignment.Center;bottom.Margin=new Thickness(0,10,0,0);
                DockPanel.SetDock(bottom,Dock.Bottom);Add(lane,bottom);
                FrameworkElement view;
                if(j==2){var flat=Pixel(atlas);flat.Stretch=Stretch.Uniform;view=flat;}
                else view=Figure(atlas,j==1,slim,showLayers);
                TagAs(view,"skin."+j);Add(lane,view);Grid.SetColumn(lane,j);Add(preview,lane);
            }
            preview.Height=205;preview.SizeChanged+=(s,e)=>preview.Height=e.NewSize.Width<480?166:282;
            Add(Body,new Border{Background=Palette.CardAlt(),CornerRadius=new CornerRadius(9),Child=preview});
        }
        if(staged!=null){
            var buttons=Tools(Act("skin.discard",L("放弃","Discard"),()=>{DropStage();RefreshUI();}),
                Act("skin.pick",L("重选","Replace"),()=>StageSkin(actor),"secondary"));
            var row=new DockPanel{Margin=new Thickness(0,10,0,0)};AtRight(row,buttons);
            if(active!=null){var existing=Figure(active,false,current!=null&&current.Slim,true);existing.Height=56;existing.Width=38;Add(row,existing);}
            var hint=Line(L("当前  ·  ","Current  ·  ")+(current==null?L("默认","Default"):current.Name),13,Palette.Muted());
            hint.ToolTip=hint.Text;hint.VerticalAlignment=VerticalAlignment.Center;Add(row,hint);Add(Body,row);
        }
        var controls=new WrapPanel{Margin=new Thickness(0,14,0,8)};
        var model=Choice("skin.model",new[]{L("标准手臂","Classic"),L("细手臂","Slim")},item!=null&&item.Slim?1:0,122,i=>{
            if(staged==null&&current!=null){
                current.Slim=i==1;SaveSkin(current,false);
            }else if(staged!=null){staged.Slim=i==1;RefreshUI();}
        });
        model.IsEnabled=item!=null&&atlas!=null&&atlas.PixelWidth==atlas.PixelHeight;Add(controls,model);
        var layer=Switch("skin.layer",L("外层","Outer layer"),showLayers,v=>{showLayers=v;RefreshUI();});layer.Margin=new Thickness(20,0,16,0);Add(controls,layer);
        if(current!=null&&staged==null)Add(controls,Act("skin.reset",L("恢复默认","Reset skin"),()=>{
            DialogStart(L("还原默认皮肤？","Reset skin?"),actor+"  ·  "+current.Name);
            DialogActions(ActionButton("取消",Dismiss),Act("skin.confirm",L("还原","Reset"),()=>{Dismiss();SaveSkin(current,true);},"primary"));
        }));
        Add(Body,Rule(controls,4));
        if(p!=null){
            var status=new DockPanel{Margin=new Thickness(0,15,0,0)};
            var apply=Act("actor.assign",assigned?L("使用中","Assigned"):L("用于此版本","Assign"),()=>{
                UseOfflineForVersion350(actor);
            },"secondary");
            apply.IsEnabled=!assigned;AtRight(status,apply);
            var tile=ProfileTile(p,36);StationTile(tile,p);Add(status,tile);
            var summary=new StackPanel();Add(summary,Line(p.name,14,Palette.Text(),true));Add(summary,Line(p.Label,12,Palette.Muted()));Add(status,summary);Add(Body,status);
        }
        var note=HomeText(staged==null?L("本地预览，不上传或写入游戏。","Local preview only. No upload or game changes."):L("切换角色会放弃未保存的预览。","Switching players discards the preview."),12,Palette.Muted());note.Margin=new Thickness(0,14,0,0);Add(Body,note);
    }
}
}

