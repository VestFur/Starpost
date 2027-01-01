using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Starpost {
// Verifies a signed manifest carried in the Minecraft status reply and caches
// the station payload per server. A missing field falls back to the existing
// source; a present but invalid manifest is rejected without replacing it.
internal static class ServerManifestChannel {
    internal const string Schema="starpost.manifest/1";
    internal const string Schema2="starpost.manifest/2";
    internal const string Release="r2-all";
    internal const string PublicKey="UlNBMQAMAAADAAAAgAEAAAAAAAAAAAAAAQAB3Iu8+0HhLe5/lov33LX+/MS9NGKjEEDuGXoFvjNT17EdOCilXwYVZzFGJ+swFSl7L1BjXvG/WZBLMN/LzK63oO74Kq+W2gmuGwSaEuOF6D4kthcoWTa3tqjN0yLfi+IcUagLsTts6RrXhX9db8HsctTb6Zkh5MNRonLhALbZN3l4RoBI3rQcVd/yu3bzC5DxQRsRXcDyXBxn1vXvDGSRx4ZkNkSgNvy7PO2yZm1UBmEUvxvhIV2mmFpuuKXLdyiZlLFUhO+9LmQJ14emKLH1xMJqmosYbfih631//1pWZQxutOT/mfXCK8SQ85ND7aftkJKXZBJNBTnahvRqd9tJ3zE5tvAQ0ntIrd8lsFHzdWk6+i+7RnUhwwJRyP1GcFZYt+JGu2LoZ69UJlLFS230P9xipST1IBfrIlhwkmh/9SLIGmq7+eH53rwpWwTjmHaDo3ntGNKX+odZCRlVWH7oJyCKAyyze3zZx2hpJif8kg0wvVWW1NsA8Oy48ng/A0cv";
    internal const int Limit=24000;
    internal const int PayloadLimit=262144;
    internal const int MaxLicense=90*86400;
    static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static void Need(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
    internal sealed class Verified {
        internal ServerPack Pack;
        internal long Seq,Issued,Until;
        internal string Release,PayloadSha256,Payload;
    }
    internal static string Hex(byte[] raw){
        var sb=new StringBuilder(raw.Length*2);
        for(int i=0;i<raw.Length;i++)sb.Append(raw[i].ToString("x2",Inv));
        return sb.ToString();
    }
    static bool Same(string a,string b){
        if(a==null||b==null||a.Length!=b.Length)return false;
        int diff=0;for(int i=0;i<a.Length;i++)diff|=a[i]^b[i];return diff==0;
    }
    internal static byte[] SigningText(string schema,string release,long seq,long issued,long until,string digest){
        return Encoding.ASCII.GetBytes(schema+"\n"+release+"\n"+seq.ToString(Inv)+"\n"+issued.ToString(Inv)+"\n"+
            until.ToString(Inv)+"\n"+digest+"\n");
    }
    static long Num(Dictionary<string,object> map,string key){
        object value;Need(map.TryGetValue(key,out value)&&value!=null,"清单缺少字段 "+key+"。");
        if(value is int)return (int)value;
        if(value is long)return (long)value;
        if(value is decimal){
            decimal d=(decimal)value;
            Need(d==Decimal.Truncate(d)&&d>=Int64.MinValue&&d<=Int64.MaxValue,"清单数字字段无效 "+key+"。");
            return (long)d;
        }
        if(value is double){
            double d=(double)value;
            Need(!Double.IsNaN(d)&&!Double.IsInfinity(d)&&d==Math.Truncate(d)&&d>=Int64.MinValue&&d<=Int64.MaxValue,"清单数字字段无效 "+key+"。");
            return (long)d;
        }
        throw new InvalidDataException("清单数字字段无效 "+key+"。");
    }
    static string Text(Dictionary<string,object> map,string key){
        object value;Need(map.TryGetValue(key,out value)&&value is string,"清单缺少字段 "+key+"。");
        return (string)value;
    }
    internal static Verified Verify(string json,string endpoint,long minSeq,bool fresh){
        return Verify(json,endpoint,minSeq,fresh,PublicKey);
    }
    // The public-key parameter lets offline tests verify test-signed envelopes.
    // Production callers use the fixed PublicKey overload above.
    internal static Verified Verify(string json,string endpoint,long minSeq,bool fresh,string publicKey){
        Need(!String.IsNullOrEmpty(json)&&json.Length<=Limit,"随服清单长度无效。");
        Need(minSeq>=0,"随服清单序号已回退。");
        Dictionary<string,object> map=null;
        try{map=new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=8}.DeserializeObject(json) as Dictionary<string,object>;}
        catch{throw new InvalidDataException("随服清单格式无效。");}
        Need(map!=null,"随服清单不是对象。");
        var schema=Text(map,"schema");
        Need(schema==Schema||schema==Schema2,"随服清单版本不受支持。");
        var release=Text(map,"release");
        Need(release==Release,"随服清单不属于当前群。");
        long seq=Num(map,"seq"),issued=Num(map,"issued"),until=Num(map,"until");
        Need(seq>0&&seq<=999999999999L&&seq>=minSeq,"随服清单序号已回退。");
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        Need(issued>0&&issued<=now+300&&until>issued&&until-issued<=MaxLicense,"随服清单时间窗口无效。");
        if(fresh)Need(until>now,"随服清单已过期。");
        string carried=Text(map,"payload"),digest=Text(map,"payloadSha256"),signature=Text(map,"signature");
        byte[] payloadBytes;
        if(schema==Schema2){
            byte[] gz;
            try{gz=Convert.FromBase64String(carried);}catch{throw new InvalidDataException("随服清单压缩载荷格式无效。");}
            var output=new MemoryStream();
            bool tooLarge=false;
            try{
                using(var input=new MemoryStream(gz))
                using(var gzip=new GZipStream(input,CompressionMode.Decompress)){
                    byte[] buf=new byte[8192];int n,total=0;
                    while((n=gzip.Read(buf,0,buf.Length))>0){
                        total+=n;if(total>PayloadLimit){tooLarge=true;break;}
                        output.Write(buf,0,n);
                    }
                }
            }catch{output.Dispose();throw new InvalidDataException("随服清单压缩载荷无法解压。");}
            if(tooLarge){output.Dispose();throw new InvalidDataException("随服清单载荷过大。");}
            payloadBytes=output.ToArray();output.Dispose();
            Need(payloadBytes.Length>0,"随服清单载荷为空。");
        }else{
            payloadBytes=Utf.GetBytes(carried);
            Need(payloadBytes.Length>0&&payloadBytes.Length<=Limit,"随服清单载荷过大。");
        }
        string payload=Utf.GetString(payloadBytes);
        string actual;using(var sha=SHA256.Create())actual=Hex(sha.ComputeHash(payloadBytes));
        Need(Same(actual,digest.ToLowerInvariant()),"随服清单摘要不符。");
        byte[] sig;try{sig=Convert.FromBase64String(signature);}catch{throw new InvalidDataException("随服清单签名格式无效。");}
        Need(sig.Length==384,"随服清单签名长度无效。");
        var text=SigningText(schema,release,seq,issued,until,actual);
        bool valid=false;
        try{
            using(var key=CngKey.Import(Convert.FromBase64String(publicKey),CngKeyBlobFormat.GenericPublicBlob))
            using(var rsa=new RSACng(key))
                valid=rsa.KeySize==3072&&rsa.VerifyData(text,sig,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        }catch{throw new InvalidDataException("随服清单签名无效。");}
        Need(valid,"随服清单签名无效。");
        ServerPack pack=ServerManifest.ParseStation(payloadBytes,endpoint??"server-manifest");
        return new Verified{Pack=pack,Seq=seq,Issued=issued,Until=until,Release=release,PayloadSha256=actual,Payload=payload};
    }
    static bool ValidId(string id){
        return !String.IsNullOrEmpty(id)&&id!="."&&id!=".."&&id.IndexOfAny(Path.GetInvalidFileNameChars())<0;
    }
    internal static bool IsAutoCachedSource(string gameRoot,string id,string source){
        if(String.IsNullOrEmpty(source)||!ValidId(id)||String.IsNullOrEmpty(gameRoot)||source.IndexOf("://",StringComparison.Ordinal)>=0)return false;
        try{
            string dir=Path.GetFullPath(Path.Combine(Path.Combine(gameRoot,"server-manifests"),id));
            if(!dir.EndsWith(Path.DirectorySeparatorChar.ToString(),StringComparison.Ordinal))dir+=Path.DirectorySeparatorChar;
            string full=Path.GetFullPath(source);
            return full.StartsWith(dir,StringComparison.OrdinalIgnoreCase);
        }catch{return false;}
    }
    static bool SamePath(string a,string b){
        if(String.IsNullOrEmpty(a)||String.IsNullOrEmpty(b))return false;
        try{return String.Equals(Path.GetFullPath(a),Path.GetFullPath(b),StringComparison.OrdinalIgnoreCase);}catch{return false;}
    }
    static string SiblingEnvelope(string path,string dir){
        try{
            string name=Path.GetFileName(path??"");
            if(name!=null&&name.StartsWith("station-",StringComparison.Ordinal)&&name.EndsWith(".json",StringComparison.Ordinal))
                return Path.Combine(dir,"envelope-"+name.Substring("station-".Length));
            if(name!=null&&name.StartsWith("envelope-",StringComparison.Ordinal)&&name.EndsWith(".json",StringComparison.Ordinal))return path;
        }catch{}
        return null;
    }
    // Keep the newest, the previous generation and the caller's active source.
    static void PruneOlder(string[] files,string newest,string keep){
        string previous=null;
        string newestName=Path.GetFileName(newest);
        foreach(string f in files){
            string n=Path.GetFileName(f);
            if(String.CompareOrdinal(n,newestName)>=0)continue;
            if(previous==null||String.CompareOrdinal(n,Path.GetFileName(previous))>0)previous=f;
        }
        foreach(string f in files){
            if(String.CompareOrdinal(Path.GetFileName(f),newestName)>=0)continue;
            if(SamePath(f,keep)||SamePath(f,previous))continue;
            try{File.Delete(f);}catch{}
        }
    }
    static void ReplaceFile(string path,byte[] data){
        string tmp=path+".tmp";
        try{
            using(var stream=new FileStream(tmp,FileMode.Create,FileAccess.Write,FileShare.None)){
                stream.Write(data,0,data.Length);stream.Flush(true);
            }
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}
    }
    internal static string FetchToCache(string endpoint,string cacheRoot,string id,CancellationToken ct){
        return FetchToCache(endpoint,cacheRoot,id,ct,null);
    }
    internal static string FetchToCache(string endpoint,string cacheRoot,string id,CancellationToken ct,string keepSource){
        return FetchToCache(endpoint,cacheRoot,id,ct,keepSource,PublicKey);
    }
    internal static string FetchToCache(string endpoint,string cacheRoot,string id,CancellationToken ct,string keepSource,string publicKey){
        Need(ValidId(id)&&!String.IsNullOrEmpty(cacheRoot),"服务器缓存位置无效。");
        string manifest;
        ServerPing.QueryWithManifest(endpoint,ct,out manifest);
        ct.ThrowIfCancellationRequested();
        if(String.IsNullOrEmpty(manifest))return null;
        string dir=Path.Combine(cacheRoot,id);
        string seqFile=Path.Combine(dir,"seq.last");
        long min=0;
        if(File.Exists(seqFile)){
            long parsed;if(!long.TryParse(File.ReadAllText(seqFile,Utf).Trim(),NumberStyles.None,Inv,out parsed)||parsed<0)
                throw new InvalidDataException("随服清单序号状态损坏。");
            min=parsed;
        }
        var v=Verify(manifest,endpoint,min,true,publicKey);
        ct.ThrowIfCancellationRequested();
        Directory.CreateDirectory(dir);
        string tag=v.Seq.ToString("D12",Inv);
        string payload=Path.Combine(dir,"station-"+tag+".json");
        string envelope=Path.Combine(dir,"envelope-"+tag+".json");
        ReplaceFile(payload,Utf.GetBytes(v.Payload));
        ReplaceFile(envelope,Utf.GetBytes(manifest));
        ReplaceFile(seqFile,Utf.GetBytes(v.Seq.ToString(Inv)));
        string keep=null;
        if(!String.IsNullOrEmpty(keepSource)){
            try{string full=Path.GetFullPath(keepSource);if(SamePath(Path.GetDirectoryName(full),dir))keep=full;}catch{}
        }
        PruneOlder(Directory.GetFiles(dir,"station-*.json"),payload,keep);
        PruneOlder(Directory.GetFiles(dir,"envelope-*.json"),envelope,keep==null?null:SiblingEnvelope(keep,dir));
        return payload;
    }
}
}
