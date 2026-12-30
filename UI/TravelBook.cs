using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Starpost {
sealed class Footprint {
    public string Id {get;set;}
    public string Book {get;set;}
    public string Label {get;set;}
    public string Day {get;set;}
    public string Place {get;set;}
    public string Note {get;set;}
    public string Point {get;set;}

    public static string Format(DateTime day){return day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
    static bool Key(string key){return Regex.IsMatch(key??"",@"\A[a-f0-9]{32}\z");}
    static bool Text(string s,int limit){
        return s!=null&&s.Length<=limit&&!Regex.IsMatch(s,@"[\x00-\x09\x0B\x0C\x0E-\x1F\u202A-\u202E\u2066-\u2069]");
    }
    public string Validate(){
        if(!Key(Id)||(Book!="default"&&!Key(Book))||!Text(Label,36)||String.IsNullOrWhiteSpace(Label))
            return "手札已变化，请重新选择。";
        if(!Text(Place,48)||String.IsNullOrWhiteSpace(Place)||Place.Contains("\n")||Place.Contains("\r"))
            return "请写下地名，最多 48 个字。";
        DateTime d;
        if(!DateTime.TryParseExact(Day,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out d))
            return "请按年-月-日填写正确的日期，例如 "+Format(DateTime.Today)+"。";
        if(!Text(Note,600))return "请检查留言内容，最多 600 个字。";
        if(Point==null||Point.Length>48)return "请检查坐标。";
        if(Point!=""){
            var xyz=Regex.Split(Point,@"[\s,，]+");
            int number;
            if(xyz.Length!=3||xyz.Any(n=>!Int32.TryParse(n,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out number)
                  ||number < -30000000 || number > 30000000))
                return "坐标请写三个整数，用空格或逗号分隔，也可以留空。";
            Point=String.Join("  ",xyz);
        }
        return null;
    }
}

// One protected snapshot for this Windows user. Only an explicit save or
// confirmed deletion can write it. Server addresses are never storage keys.
sealed class TravelBook {
    const int Limit=8388608;
    static readonly byte[] Context=Encoding.UTF8.GetBytes("Starpost.Footprints.v1");
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=8};}
    readonly string file;
    readonly byte[] snapshot;
    public readonly Footprint[] Items;
    static byte[] Read(string file){
        try{
            if((File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0||new FileInfo(file).Length>Limit)
                throw new InvalidDataException();
            return File.ReadAllBytes(file);
        }catch(FileNotFoundException){return null;}
        catch(DirectoryNotFoundException){return null;}
    }
    public TravelBook(string directory){
        file=Path.Combine(directory,"footprints-v1.dat");
        snapshot=Read(file);
        if(snapshot==null){Items=new Footprint[0];return;}
        var clear=ProtectedData.Unprotect(snapshot,Context,DataProtectionScope.CurrentUser);
        Items=Json().Deserialize<Footprint[]>(Utf8.GetString(clear));
        if(Items==null||Items.Length>1200||Items.Any(e=>e==null||e.Validate()!=null)||
            Items.Select(e=>e.Id).Distinct().Count()!=Items.Length)throw new InvalidDataException();
    }
    public void Commit(Footprint previous,Footprint replacement){
        if(previous!=null&&!Items.Contains(previous))throw new InvalidOperationException();
        if(previous==null&&replacement==null)throw new InvalidOperationException();
        var next=Items.ToList();
        if(previous!=null)next.Remove(previous);
        if(replacement!=null){
            if(replacement.Validate()!=null||next.Any(e=>e.Id==replacement.Id)
                ||(previous!=null&&(previous.Id!=replacement.Id||previous.Book!=replacement.Book)))
                throw new InvalidDataException();
            next.Insert(0,replacement);
        }
        if(next.Count>1200)throw new InvalidOperationException();
        byte[] data=ProtectedData.Protect(Utf8.GetBytes(Json().Serialize(next)),Context,DataProtectionScope.CurrentUser);
        if(data.Length>Limit)throw new InvalidDataException();
        string directory=Path.GetDirectoryName(file);
        Directory.CreateDirectory(directory);
        if((File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)throw new IOException();
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        using(var s=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            try{s.Write(data,0,data.Length);s.Flush(true);}
            catch{s.Dispose();File.Delete(temp);throw;}
        }
        try{
            if(snapshot==null)File.Move(temp,file);
            else{
                var current=Read(file);
                if(current==null||!snapshot.SequenceEqual(current))throw new IOException();
                File.Replace(temp,file,null);
            }
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
}
}
