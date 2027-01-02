using System;
using System.IO;
using System.Security.Cryptography;
using System.Reflection;
using System.Text;
namespace Starpost {
internal static class BuiltIn {
    static readonly string DirectoryPath=Path.Combine((Environment.GetEnvironmentVariable("STARPOST_TEST_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Starpost-Local-330")),"bundled","3.3.0");
    internal static string Station {get{return Path.Combine(DirectoryPath,"station.json");}}
    internal static string Legacy {get{return Path.Combine(DirectoryPath,"Starpost.mrpack");}}
    internal static string Sample {get{return Path.Combine(DirectoryPath,"client-v2.json");}}
    internal static byte[] Bytes(string leaf){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("BuiltIn."+leaf)){
            if(stream==null||stream.Length==0||stream.Length>524288)throw new InvalidDataException("程序内置清单不可用，请核对发行来源。");
            using(var reader=new BinaryReader(stream))return reader.ReadBytes((int)stream.Length);
        }
    }
    static string Fingerprint(string path){
        using(var f=File.OpenRead(path))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(f)).Replace("-","");
    }
    static void Regular(string file){
        for(var f=file;f!=null;f=Path.GetDirectoryName(f)){
            try{if((File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("请检查内置清单位置。");}
            catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
    }
    static void Materialize(string path){
        var data=Bytes(Path.GetFileName(path));
        string digest;
        using(var h=SHA256.Create())digest=BitConverter.ToString(h.ComputeHash(data)).Replace("-","");
        Regular(path);
        if(File.Exists(path)&&new FileInfo(path).Length==data.Length&&Fingerprint(path)==digest)return;
        Directory.CreateDirectory(DirectoryPath);
        var next=path+"."+Guid.NewGuid().ToString("N");
        using(var f=new FileStream(next,FileMode.CreateNew,FileAccess.Write,FileShare.None))f.Write(data,0,data.Length);
        if(File.Exists(path))File.Replace(next,path,null);else File.Move(next,path);
        if(Fingerprint(path)!=digest)throw new InvalidDataException("清单校验未通过。");
    }
    internal static void Prepare(){Materialize(Station);Materialize(Legacy);Materialize(Sample);}
    internal static bool Existing(string saved,ServerEntry item,ServerPack pack){
        if(String.IsNullOrEmpty(saved)||saved.Length>8192||pack.OwnerOrigin!=null)return false;
        try{return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(saved),null,DataProtectionScope.CurrentUser))==Receipt(item,pack);}
        catch{return false;}
    }
    static string Receipt(ServerEntry item,ServerPack pack){
        return String.Join("\n","Starpost.Station.Sync.1",item.id,item.address,item.source,item.releaseKey,pack.SourceStamp,pack.Digest);
    }
    internal static string ReceiptFor(ServerEntry item,ServerPack pack){
        return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(Receipt(item,pack)),null,DataProtectionScope.CurrentUser));
    }
}
}
