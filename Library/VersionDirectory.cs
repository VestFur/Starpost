using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace Starpost {
internal static partial class Importer {
    const string Options="options.txt";
    // Transfer a deliberately small subset. Never import server history, URL lists, scripts or JVM options.
    static readonly Regex NumericOption=new Regex(@"\A(?:version|renderDistance|simulationDistance|entityDistanceScaling|entityShadows|graphicsMode|particles|clouds|renderClouds|ao|mipmapLevels|biomeBlendRadius|gamma|fov|fovEffectScale|darknessEffectScale|screenEffectScale|guiScale|fullscreen|enableVsync|maxFps|useVbo|mouseSensitivity|invertYMouse|rawMouseInput|bobView|toggleCrouch|toggleSprint|autoJump|touchscreen|discrete_mouse_scroll|mouseWheelSensitivity|showSubtitles|directionalAudio|soundCategory_(?:master|music|record|weather|block|hostile|neutral|player|ambient|voice)):(?:-?[0-9]{1,10}(?:\.[0-9]{1,18})?|true|false|fast|fancy|off)\z");
    static readonly Regex InputOption=new Regex(@"\A(?:lang:[a-z]{2,3}_[a-z0-9]{2,8}|key_key\.[a-zA-Z0-9_.-]{1,56}:(?:key\.(?:keyboard|mouse)\.[a-z0-9_.-]{1,40}|-?[0-9]{1,4}))\z");
    static byte[] CleanOptions(byte[] bytes){
        try{
            string text=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\uFEFF');
            var rows=text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)
                .Where(v=>v.Length<=128&&(NumericOption.IsMatch(v)||InputOption.IsMatch(v))).ToArray();
            return rows.Length==0?new byte[0]:Encoding.UTF8.GetBytes(String.Join("\n",rows)+"\n");
        }catch(DecoderFallbackException){return new byte[0];}
    }
    static string KeyString(Map part,string field){
        object val;return part!=null&&part.TryGetValue(field,out val)?val as string:null;
    }
    static void VersionInfo(Plan p,Map doc){
        // Only canonical game fields and loader Maven coordinates. No command-line or inherited paths are followed.
        string[] games=new[]{"inheritsFrom","clientVersion","jar"}.Select(x=>KeyString(doc,x))
            .Where(x=>x!=null&&Regex.IsMatch(x,@"\A[1-9][0-9]?(?:\.[0-9]{1,3}){1,2}\z")).Distinct().ToArray();
        if(games.Length>1){p.VersionUnclear=true;return;}
        string game=games.SingleOrDefault();
        string id=KeyString(doc,"id");
        if(game==null&&KeyString(doc,"inheritsFrom")==null&&KeyString(doc,"type")=="release"&&
           Regex.IsMatch(id??"",@"\A[1-9][0-9]?(?:\.[0-9]{1,3}){1,2}\z"))game=id;
        var kinds=new Dictionary<string,string>{
            {"net.fabricmc:fabric-loader","Fabric"},{"org.quiltmc:quilt-loader","Quilt"},
            {"net.minecraftforge:forge","Forge"},{"net.neoforged:neoforge","NeoForge"}};
        var loaders=new HashSet<string>();
        object raw;
        if(doc.TryGetValue("libraries",out raw)&&raw is object[]){
            foreach(var entry in (object[])raw){
                var coordinate=KeyString(entry as Map,"name");if(coordinate==null)continue;
                var parts=coordinate.Split(':');string label;
                if(parts.Length<3||!kinds.TryGetValue(parts[0]+":"+parts[1],out label))continue;
                var version=parts[2];
                if(label=="Forge"){
                    var m=Regex.Match(version,@"\A([0-9]+(?:\.[0-9]+){1,2})-(.+)\z");
                    if(!m.Success)continue;
                    if(game!=null&&game!=m.Groups[1].Value){p.VersionUnclear=true;return;}
                    game=m.Groups[1].Value;version=m.Groups[2].Value;
                }
                if(Regex.IsMatch(version,@"\A[a-zA-Z0-9][a-zA-Z0-9_.+-]{0,39}\z")&&!version.Contains(".."))loaders.Add(label+" "+version);
            }
        }
        if(loaders.Count>1){p.VersionUnclear=true;return;}
        p.Game=game;
        if(loaders.Count==1){
            p.Label=loaders.Single();
            if(p.Label.StartsWith("Fabric ",StringComparison.Ordinal))p.Loader=p.Label.Substring(7);
        }else if(game!=null&&game==KeyString(doc,"id")&&KeyString(doc,"type")=="release"&&
            KeyString(doc,"mainClass")=="net.minecraft.client.main.Main"&&KeyString(doc,"inheritsFrom")==null&&
            !p.Files.Keys.Any(k=>k.StartsWith("mods/",StringComparison.Ordinal))){
            p.Label="原版";p.Loader="";
        }
        if(p.Game==null||p.Label==null)p.VersionUnclear=true;
    }
    static void ReadVersionFile(Plan p,string root,CancellationToken ct){
        string name=Path.GetFileName(root);
        if(Private.IsMatch(name)||name.StartsWith(".")||!String.Equals(Path.GetFileName(Path.GetDirectoryName(root)),"versions",StringComparison.OrdinalIgnoreCase))return;
        var path=Path.Combine(root,name+".json");
        if(!File.Exists(path))return;
        using(var stream=Open(path))using(var data=new MemoryStream()){
            Need(stream.Length>0&&stream.Length<=4*MiB,"版本说明文件大小异常，请先核对。");
            p.MetadataPath=path;p.MetadataHash=Transfer(stream,data,stream.Length,null,ct);
            try{VersionInfo(p,Metadata(data.ToArray()));}
            catch(Exception ex){
                if(!(ex is InvalidDataException||ex is ArgumentException||ex is InvalidOperationException||ex is InvalidCastException))throw;
                p.VersionUnclear=true;p.Game=p.Loader=p.Label=null;
            }
            p.Kind="本地版本目录";
        }
    }
}
}
