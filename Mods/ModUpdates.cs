// C# 5. Public Modrinth metadata and verified mod bytes only. No account access.
using System;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;
namespace Starpost {
public static class ModUpdates {
    const string Seed="f4b18447c7e517e3bc7f30efa4f4c99539d8e88508c6fc1f673a4b8e855da7a6";
    const string Readme="overrides/Starpost/README.txt",Index="modrinth.index.json";
    const string MC="26.4.1", Loader="0.20.1", CDN="https://cdn.modrinth.com/data/";
    static readonly string[] Projects={"P7dR8mSH","uXXizFIs","5ZwdcRci"};
    static readonly string[] Mods={"fabric-api","ferritecore","immediatelyfast"};
    static readonly string[] Prefix={"fabric-api-","ferritecore-","ImmediatelyFast-Fabric-"};
    static readonly HashSet<string> Verified=new HashSet<string>{Seed};
    static string Digest(byte[] b,HashAlgorithm alg){
        using(alg)return BitConverter.ToString(alg.ComputeHash(b)).Replace("-","").ToLowerInvariant();
    }
    static string Sha(byte[] b){return Digest(b,SHA256.Create());}
    public static bool Trusted(byte[] pack){
        if(pack==null||pack.Length>131072)return false;
        lock(Verified)return Verified.Contains(Sha(pack));
    }
    static void Need(bool cond){if(!cond)throw new InvalidDataException();}
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=2097152,RecursionLimit=28};}
    static object Parse(byte[] b){return Json().DeserializeObject(new UTF8Encoding(false,true).GetString(b));}
    static string S(Map m,string key){object o;return m.TryGetValue(key,out o)?(o as string??""):"";}
    static bool Rx(string val,string expr){return Regex.IsMatch(val,@"\A(?:"+expr+@")\z",RegexOptions.CultureInvariant);}
    static bool Has(Map m,string k,string target){return Array.IndexOf((object[])m[k],target)>=0;}
    static byte[] Read(Stream stream,int max,CancellationToken ct){
        using(var b=new MemoryStream()){
            byte[] buf=new byte[8192]; int n;
            while((n=stream.Read(buf,0,buf.Length))>0){
                ct.ThrowIfCancellationRequested();
                Need(b.Length+n<=max);b.Write(buf,0,n);
            }
            return b.ToArray();
        }
    }
#if STARPOST_MOD_TESTS
    internal static Func<string,byte[]> Fake;
#endif
    static byte[] Get(string url,int max,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
#if STARPOST_MOD_TESTS
        var data=Fake(url);Need(data.Length<=max);return data;
#else
        var r=(HttpWebRequest)WebRequest.Create(url);
        r.AllowAutoRedirect=false;r.UseDefaultCredentials=false;
        r.UserAgent="Starpost/1.0 (Minecraft Java client update check)";r.Timeout=12000;r.ReadWriteTimeout=12000;
        r.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
        using(ct.Register(r.Abort))using(var res=(HttpWebResponse)r.GetResponse()){
            Need(res.StatusCode==HttpStatusCode.OK && res.ContentLength<=max);
            using(var stream=res.GetResponseStream())return Read(stream,max,ct);
        }
#endif
    }
    static byte[] Extract(ZipArchive zip,string name){
        ZipArchiveEntry e=null;
        foreach(var x in zip.Entries)if(x.FullName==name){Need(e==null);e=x;}
        Need(e!=null && e.Length<=65536);
        using(var s=e.Open())return Read(s,65536,CancellationToken.None);
    }
    static void Put(ZipArchive z,string name,byte[] data){
        var e=z.CreateEntry(name,CompressionLevel.Optimal);
        e.LastWriteTime=new DateTimeOffset(2026,12,30,0,0,0,TimeSpan.Zero);
        using(var w=e.Open())w.Write(data,0,data.Length);
    }
    static Version Num(string s){
        var a=s.TrimEnd('-').Split('.');
        Need(a.Length>0 && a.Length<=4);
        var v=new int[4];
        for(int i=0;i<a.Length;i++)Need(Rx(a[i],"[0-9]{1,6}") && Int32.TryParse(a[i],out v[i]));
        return new Version(v[0],v[1],v[2],v[3]);
    }
    static string Core(string value){
        Need(Rx(value,@"[0-9]+\.[0-9]+\.[0-9]+(?:\+26\.4(?:\.1)?)?(?:-fabric)?"));
        return value.Split('+','-')[0];
    }
    static bool Fits(string v,object rule){
        if(rule is object[]){foreach(var r in (object[])rule)if(Fits(v,r))return true;return false;}
        string spec=(string)rule;
        if(spec=="*")return true;
        foreach(var term in spec.Trim().Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries)){
            var m=Regex.Match(term,@"\A(>=|<=|>|<|=|~)?([0-9.]+)(?:-|\.[x*])?\z");
            Need(m.Success);var actual=Num(v);var need=Num(m.Groups[2].Value);
            switch(m.Groups[1].Value){
                case ">=":if(actual<need)return false;break;
                case ">":if(actual<=need)return false;break;
                case "<=":if(actual>need)return false;break;
                case "<":if(actual>=need)return false;break;
                case "~":if(actual<need||actual.Major!=need.Major||actual.Minor!=need.Minor)return false;break;
                default:
                    if(term.EndsWith(".x")||term.EndsWith(".*")){
                        if(!v.StartsWith(m.Groups[2].Value+".",StringComparison.Ordinal))return false;
                    }else if(actual!=need)return false;
                    break;
            }
        }
        return spec.Trim().Length>0;
    }
    sealed class Item{
        public string Id,File,Url,Hash1,Hash512,V;
        public DateTimeOffset Date;
        public int Size;
        public object[] Dependencies;
        public Item(Map row,int i){
            Need(S(row,"project_id")==Projects[i] && S(row,"version_type")=="release" &&
                S(row,"status")=="listed" && Has(row,"game_versions",MC) && Has(row,"loaders","fabric"));
            Id=S(row,"id");Need(Rx(Id,"[A-Za-z0-9]{8}"));
            V=Core(S(row,"version_number"));
            Date=DateTimeOffset.Parse(S(row,"date_published"),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal);
            Dependencies=(object[])row["dependencies"];
            Map primary=null;
            foreach(Map f in (object[])row["files"])if((bool)f["primary"]){Need(primary==null);primary=f;}
            Need(primary!=null);
            File=S(primary,"filename");Url=S(primary,"url");
            Need(File.StartsWith(Prefix[i],StringComparison.Ordinal) && Rx(File,@"[A-Za-z0-9.+_-]{1,128}\.jar") &&
                Url==CDN+Projects[i]+"/versions/"+Id+"/"+Uri.EscapeDataString(File));
            Size=(int)primary["size"];Need(Size>0&&Size<=8388608);
            var h=(Map)primary["hashes"]; Hash1=S(h,"sha1");Hash512=S(h,"sha512");
            Need(Rx(Hash1,"[0-9a-f]{40}")&&Rx(Hash512,"[0-9a-f]{128}"));
        }
        public bool Matches(Map f){
            var urls=(object[])f["downloads"];var h=(Map)f["hashes"];
            return urls.Length==1 && (string)urls[0]==Url && S(f,"path")=="mods/"+File &&
                (int)f["fileSize"]==Size && h.Count==2 && S(h,"sha1")==Hash1 && S(h,"sha512")==Hash512;
        }
        public void Apply(Map f){
            f["downloads"]=new[]{Url};f["path"]="mods/"+File;f["fileSize"]=Size;
            f["hashes"]=new{sha1=Hash1,sha512=Hash512};
        }
    }
    static void VerifyItem(int i,Item[] items,CancellationToken ct){
        var item=items[i];
        foreach(Map dep in item.Dependencies){
            string type=S(dep,"dependency_type"),id=S(dep,"project_id"),ver=S(dep,"version_id");
            int j=Array.IndexOf(Projects,id);
            if(type=="required")Need(j>=0 && (ver==""||ver==items[j].Id));
            else if(type=="incompatible")Need(id!="" && (j<0||(ver!=""&&ver!=items[j].Id)));
            else Need(type=="optional"||type=="embedded");
        }
        byte[] b=Get(item.Url,item.Size,ct);
        Need(b.Length==item.Size && Digest(b,SHA1.Create())==item.Hash1 && Digest(b,SHA512.Create())==item.Hash512);
        Map mod;
        using(var z=new ZipArchive(new MemoryStream(b),ZipArchiveMode.Read))
            mod=(Map)Parse(Extract(z,"fabric.mod.json"));
        Need(S(mod,"id")==Mods[i] && Core(S(mod,"version"))==item.V &&
             (!mod.ContainsKey("environment") || S(mod,"environment")=="*" || S(mod,"environment")=="client"));
        var versions=new Dictionary<string,string>{{"minecraft",MC},{"fabricloader",Loader},{"java","25"}};
        for(int k=0;k<3;k++)versions.Add(Mods[k],items[k].V);
        var deps=(Map)mod["depends"];
        Need(deps.ContainsKey("minecraft")&&deps.ContainsKey("fabricloader"));
        foreach(var kv in deps)Need(versions.ContainsKey(kv.Key)&&Fits(versions[kv.Key],kv.Value));
        foreach(var field in new[]{"breaks","conflicts"})
            if(mod.ContainsKey(field))foreach(var kv in (Map)mod[field])
                Need(!versions.ContainsKey(kv.Key)||!Fits(versions[kv.Key],kv.Value));
    }
    static byte[] TryResolve(byte[] original,CancellationToken ct) {
        Need(original!=null && original.Length<=131072);
        Map index;byte[] notes;
        using(var z=new ZipArchive(new MemoryStream(original),ZipArchiveMode.Read)){
            Need(z.Entries.Count==2);index=(Map)Parse(Extract(z,Index));notes=Extract(z,Readme);
            Need(Sha(notes)=="370b9d430151e4efd358d5d73d360a14ac9f230e7b96f1b2ffa234e8b259f42c");
        }
        var deps=(Map)index["dependencies"];
        Need(index.Count==7&&S(index,"name")=="Starpost-26.4.1"&&S(index,"versionId")=="1.0.0"&&
            S(index,"game")=="minecraft"&&(int)index["formatVersion"]==1&&
            S(index,"summary")=="群星驿站 · 原版生存轻量客户端。内存与渲染优化，不需要服务端安装模组。"&&
            deps.Count==2&&S(deps,"minecraft")==MC&&S(deps,"fabric-loader")==Loader);
        var files=(object[])index["files"];Need(files.Length==3);
        bool changed=false;var items=new Item[3];
        for(int i=0;i<3;i++){
            var f=(Map)files[i];var env=(Map)f["env"];
            Need(f.Count==5&&env.Count==2&&S(env,"client")=="required"&&S(env,"server")=="unsupported");
            string url="https://api.modrinth.com/v2/project/"+Projects[i]+
                "/version?loaders=%5B%22fabric%22%5D&game_versions=%5B%2226.4.1%22%5D";
            var rows=(object[])Parse(Get(url,2097152,ct));
            Need(rows.Length>0 && rows.Length<=256);
            Item current=null;var valid=new List<Item>();
            foreach(Map row in rows){
                if(S(row,"version_type")!="release"||S(row,"status")!="listed") continue;
                var v=new Item(row,i);valid.Add(v);
                if(v.Matches(f)){Need(current==null);current=v;}
            }
            Need(current!=null);var best=current;
            foreach(var v in valid)if(v.Date>current.Date && Num(v.V)>Num(best.V))best=v;
            if(best!=current)changed=true;
            items[i]=best;
        }
        if(!changed)return null;
        for(int i=0;i<3;i++){
            VerifyItem(i,items,ct);items[i].Apply((Map)files[i]);
        }
        ct.ThrowIfCancellationRequested();
        using(var b=new MemoryStream()){
            using(var z=new ZipArchive(b,ZipArchiveMode.Create,true)){
                Put(z,Index,Encoding.UTF8.GetBytes(Json().Serialize(index)));
                Put(z,Readme,notes);
            }
            byte[] output=b.ToArray();Need(output.Length<=131072);
            lock(Verified)Verified.Add(Sha(output));
            return output;
        }
    }
    public static byte[] Resolve(string minecraft,string loader,byte[] originalPack,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if(minecraft!=MC||loader!=Loader)return null;
        try{return TryResolve(originalPack,ct);}
        catch(Exception){ct.ThrowIfCancellationRequested();return null;}
    }
}
}

