using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Text.RegularExpressions;
namespace Starpost {
sealed partial class GameProfile {
    public string memo {get;set;}
    public string thumbnail {get;set;}
    public string category {get;set;}
    public bool favorite {get;set;}
}
static partial class Library {
    static void CheckDetails(GameProfile p){
        Need(p.memo==null||p.memo.Length<=72&&!p.memo.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format),
            "备注最多 72 个可见字符。");
        Need(p.thumbnail==null||Regex.IsMatch(p.thumbnail,@"\A[a-f0-9]{64}\z"),"图标信息不完整。");
        Need(p.category==null||p.category.Length<=24&&!p.category.Any(c=>Char.IsControl(c)||Char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format),"分类最多 24 个可见字符。");
    }
    static string CleanTitle(string text,int limit){
        text=(text??"").Trim();
        if(text.Length<=limit)return text;
        if(Char.IsHighSurrogate(text[limit-1]))limit--;
        return text.Substring(0,limit).TrimEnd();
    }
    static string CanonicalTitle(string title){return title.Trim().Normalize(NormalizationForm.FormKC);}
    internal static HashSet<string> Titles(string root,string except=null){
        int ignored;
        return new HashSet<string>(List(root,out ignored).Where(g=>g.id!=except).Select(g=>CanonicalTitle(g.name)),StringComparer.OrdinalIgnoreCase);
    }
    internal static string SuggestTitle(HashSet<string> titles,string stem,string suffix=null){
        for(int n=0;n<32;n++){
            string ending=String.IsNullOrEmpty(suffix)?"":"-"+suffix;
            string candidate=CleanTitle(stem,48-ending.Length)+ending;
            if(!titles.Contains(CanonicalTitle(candidate)))return candidate;
            suffix=Guid.NewGuid().ToString("N").Substring(0,4).ToUpperInvariant();
        }
        throw new InvalidDataException("请手动填写一个不同的版本名称。");
    }
    internal static void CheckTitle(string root,GameProfile p,GameProfile current=null){
        if(current!=null&&p.name==current.name)return;
        Need(!Titles(root,current==null?null:current.id).Contains(CanonicalTitle(p.name)),"已有同名版本（包括归档）。请换个名称。");
    }
    static string IconHash(byte[] bytes){
        using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
    }
    static string StoreIcon(string dir,string png){
        if(String.IsNullOrEmpty(png))return null;
        Need(png.Length<=45000,"图标过大。");
        var bytes=Convert.FromBase64String(png);
        Need(bytes.Length>=24&&bytes.Length<=32768&&bytes.Take(8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}),"图标格式不正确。");
        string hash=IconHash(bytes), icon=Path.Combine(dir,"icons",hash+".png");
        Check(icon);Directory.CreateDirectory(Path.GetDirectoryName(icon));
        if(!File.Exists(icon)){
            using(var s=new FileStream(icon,FileMode.CreateNew,FileAccess.Write,FileShare.None))s.Write(bytes,0,bytes.Length);
        }else Need(new FileInfo(icon).Length==bytes.Length&&File.ReadAllBytes(icon).SequenceEqual(bytes),"本地图标有改动，请换一张图片。");
        return hash;
    }
    internal static byte[] ReadIcon(string root,GameProfile p){
        if(p.thumbnail==null)return null;
        CheckDetails(p);
        string icon=Path.Combine(Folder(root,p.id),"icons",p.thumbnail+".png");Check(icon);
        if(!File.Exists(icon)||new FileInfo(icon).Length>32768)return null;
        var data=File.ReadAllBytes(icon);return IconHash(data)==p.thumbnail?data:null;
    }
    internal static void EditDetails(string root,GameProfile current,string name,string memo,bool iconChanged,string png){
        EditMeta(root,current,name,memo,current.category,current.favorite,iconChanged,png);
    }
    internal static void EditMeta(string root,GameProfile current,string name,string memo,string category,bool favorite,bool iconChanged,string png){
        RequireClosed(root,current);
        var p=current.Clone();p.name=name.Trim();p.memo=(memo??"").Trim();
        p.category=String.IsNullOrWhiteSpace(category)?null:category.Trim();p.favorite=favorite;
        Validate(p);CheckTitle(root,p,current);
        string dir=Folder(root,p.id);
        if(iconChanged)p.thumbnail=StoreIcon(dir,png);
        Write(dir,p);
    }
}
}
