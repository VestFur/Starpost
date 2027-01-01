using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using ContentIndex = Starpost.ContentSync.ContentIndex;
using ContentItem = Starpost.ContentSync.ContentItem;
using ContentChange = Starpost.ContentSync.ContentChange;
using ApplyResult = Starpost.ContentSync.ApplyResult;

namespace Starpost {
static class CheckContentSync {
    static int n;
    static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static string Work,Root;
    static byte[] Station;
    static byte[] SampleIndexRaw;
    static string SampleIndexSha;
    static long SampleIndexSize;
    const string Release="r2-all";
    const string IndexUrl="https://github.com/VestFur/starpost-r2-mods/releases/download/r2-all-20270102/content-index.json";

    static void That(bool ok,string what){
        if(!ok)throw new Exception("CHECK FAILED: "+what);
        n++;Console.WriteLine("PASS "+what);
    }
    static void Section(string name){Console.WriteLine("== "+name+" ==");}
    static string Hex(byte[] b){var sb=new StringBuilder(b.Length*2);for(int i=0;i<b.Length;i++)sb.Append(b[i].ToString("x2",Inv));return sb.ToString();}
    static string Sha256(byte[] b){using(var h=SHA256.Create())return Hex(h.ComputeHash(b));}
    static string Sha1(byte[] b){using(var h=SHA1.Create())return Hex(h.ComputeHash(b));}
    static string Sha512(byte[] b){using(var h=SHA512.Create())return Hex(h.ComputeHash(b));}
    static byte[] B(string s){return Utf.GetBytes(s);}
    static byte[] ReadBytes(string p){return File.ReadAllBytes(p);}
    static void WriteBytes(string p,byte[] data){
        string d=Path.GetDirectoryName(p);
        if(!String.IsNullOrEmpty(d))Directory.CreateDirectory(d);
        File.WriteAllBytes(p,data);
    }
    static string Json(object o){return new JavaScriptSerializer{MaxJsonLength=16*1024*1024,RecursionLimit=32}.Serialize(o);}
    static Dictionary<string,object> Decode(string json){return (Dictionary<string,object>)new JavaScriptSerializer{MaxJsonLength=16*1024*1024}.DeserializeObject(json);}
    static string SetField(string json,string key,object value){var m=Decode(json);m[key]=value;return Json(m);}
    static string RemoveField(string json,string key){var m=Decode(json);m.Remove(key);return Json(m);}
    static string FlipSignature(string json){
        var m=Decode(json);byte[] sig=Convert.FromBase64String((string)m["signature"]);sig[sig.Length-1]^=1;m["signature"]=Convert.ToBase64String(sig);return Json(m);
    }
    static bool Rejects(Action run,string fragment){
        try{run();}
        catch(InvalidDataException e){
            if(fragment==null||(e.Message??"").Contains(fragment))return true;
            Console.WriteLine("REJECT-DETAIL "+e.Message);return false;
        }catch(Exception e){Console.WriteLine("REJECT-TYPE "+e.GetType().FullName+": "+e.Message);return false;}
        return false;
    }
    static bool RejectsOce(Action run){
        try{run();}catch(OperationCanceledException){return true;}
        catch(Exception e){Console.WriteLine("CANCEL-TYPE "+e.GetType().FullName+": "+e.Message);return false;}
        return false;
    }
    static RSACng NewKey(out string pub){var r=new RSACng(3072);pub=Convert.ToBase64String(r.Key.Export(CngKeyBlobFormat.GenericPublicBlob));return r;}
    static byte[] Gzip(byte[] data){
        using(var ms=new MemoryStream()){
            using(var gz=new GZipStream(ms,CompressionLevel.Optimal,true))gz.Write(data,0,data.Length);
            return ms.ToArray();
        }
    }

    static Dictionary<string,object> ItemMapAt(string id,string kind,string target,byte[] data,string url){
        var m=new Dictionary<string,object>();
        m["kind"]=kind;m["id"]=id;m["name"]=id+" file";m["target"]=target;m["url"]=url;
        m["size"]=(long)data.Length;m["sha256"]=Sha256(data);
        return m;
    }
    static Dictionary<string,object> ItemMap(string id,string kind,string target,byte[] data){
        return ItemMapAt(id,kind,target,data,"https://github.com/VestFur/starpost-r2-mods/releases/download/r2-all-20270102/"+id+".bin");
    }
    static Dictionary<string,object> CopyMap(Dictionary<string,object> m){var c=new Dictionary<string,object>();foreach(KeyValuePair<string,object> kv in m)c[kv.Key]=kv.Value;return c;}
    static Dictionary<string,object> IdxMap(string release,long seq,object[] items){
        var m=new Dictionary<string,object>();
        m["schema"]="starpost.content/1";m["release"]=release;m["seq"]=seq;m["generatedAt"]=0;m["items"]=items;
        return m;
    }
    static string IdxJson(string release,long seq,params Dictionary<string,object>[] items){
        var objs=new object[items.Length];for(int i=0;i<items.Length;i++)objs[i]=items[i];
        return Json(IdxMap(release,seq,objs));
    }
    static ContentIndex MakeIndex(string release,long seq,params Dictionary<string,object>[] items){
        byte[] raw=B(IdxJson(release,seq,items));
        return ContentSync.VerifyIndex(raw,Sha256(raw),raw.LongLength,seq,release);
    }
    static bool BadIndex(string json,string fragment,long seq,string release){
        byte[] raw=B(json);
        return Rejects(delegate{ContentSync.VerifyIndex(raw,Sha256(raw),raw.LongLength,seq,release);},fragment);
    }
    static bool BadDefault(string json,string fragment){return BadIndex(json,fragment,7,Release);}
    static bool BadItems(string fragment,params Dictionary<string,object>[] items){return BadIndex(IdxJson(Release,7,items),fragment,7,Release);}
    static bool BadItem(Dictionary<string,object> item,string fragment){return BadItems(fragment,item);}
    static bool UrlOk(string url){try{ContentSync.ValidateUrl(url);return true;}catch(InvalidDataException){return false;}}
    static bool UrlBad(string url,string fragment){return Rejects(delegate{ContentSync.ValidateUrl(url);},fragment);}

    static string Envelope(RSACng key,int version,long seq,long issued,long until,string release,string url,string idxSha,long idxSize){
        string schema=version==3?ServerManifestChannel.Schema3:(version==2?ServerManifestChannel.Schema2:ServerManifestChannel.Schema);
        string payload;
        if(version==1)payload=Utf.GetString(Station);
        else payload=Convert.ToBase64String(Gzip(Station));
        string digest=Sha256(Station);
        byte[] sig;
        if(version==3)sig=key.SignData(ServerManifestChannel.SigningText(schema,release,seq,issued,until,digest,url,idxSha,idxSize),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        else sig=key.SignData(ServerManifestChannel.SigningText(schema,release,seq,issued,until,digest),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
        var m=new Dictionary<string,object>();
        m["schema"]=schema;m["release"]=release;m["seq"]=seq;m["issued"]=issued;m["until"]=until;
        m["payloadSha256"]=digest;m["payload"]=payload;m["signature"]=Convert.ToBase64String(sig);
        if(version==3){m["contentUrl"]=url;m["contentSha256"]=idxSha;m["contentSize"]=idxSize;}
        return Json(m);
    }
    static string Env3(RSACng key,long seq,long issued,long until,string url,string idxSha,long idxSize){return Envelope(key,3,seq,issued,until,Release,url,idxSha,idxSize);}
    static string Env2(RSACng key,long seq,long issued,long until){return Envelope(key,2,seq,issued,until,Release,IndexUrl,SampleIndexSha,SampleIndexSize);}

    static string BaselineFile(string serverId,string release){return Path.Combine(Root,"server-manifests",serverId,"applied-"+release+".json");}
    static int profileSeq;
    static GameProfile NewProfile(string tag){
        profileSeq++;
        var p=new GameProfile();
        p.id=Guid.NewGuid().ToString("N");p.schema=1;p.mc="1.21.1";p.loader="0.16.14";p.name="CS "+tag+" "+profileSeq.ToString(Inv);
        Library.Create(Root,p,null,delegate(string s,int v){},CancellationToken.None);
        return p;
    }
    static Dictionary<string,object> ReadBaselineMap(string path){
        return (Dictionary<string,object>)new JavaScriptSerializer{MaxJsonLength=16*1024*1024}.DeserializeObject(File.ReadAllText(path,Utf));
    }
    static bool NoTemp(string dir){
        if(!Directory.Exists(dir))return true;
        foreach(string f in Directory.GetFiles(dir,"*",SearchOption.AllDirectories)){
            string name=Path.GetFileName(f);
            if(name.StartsWith(".sp-",StringComparison.Ordinal)||name.EndsWith(".tmp",StringComparison.OrdinalIgnoreCase))return false;
        }
        return true;
    }
    static string[] FindBackups(GameProfile p,string target){
        string h=Path.Combine(Library.Folder(Root,p.id),"history");
        var found=new List<string>();
        if(!Directory.Exists(h))return found.ToArray();
        string suffix="/"+target;
        foreach(string f in Directory.GetFiles(h,"*",SearchOption.AllDirectories)){
            string norm=f.Replace('\\','/');
            if(norm.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))found.Add(f);
        }
        found.Sort(StringComparer.Ordinal);
        return found.ToArray();
    }
    static string Snapshot(string dir){
        var files=Directory.GetFiles(dir,"*",SearchOption.AllDirectories);
        Array.Sort(files,StringComparer.Ordinal);
        var sb=new StringBuilder();
        foreach(string f in files)sb.Append("F:").Append(f.Substring(dir.Length).Replace('\\','/')).Append('=').Append(Sha256(ReadBytes(f))).Append(';');
        var dirs=Directory.GetDirectories(dir,"*",SearchOption.AllDirectories);
        Array.Sort(dirs,StringComparer.Ordinal);
        foreach(string d in dirs)sb.Append("D:").Append(d.Substring(dir.Length).Replace('\\','/')).Append(';');
        return sb.ToString();
    }
    static ContentItem CIAt(string id,string kind,string target,byte[] data,string url){
        return new ContentItem{Kind=kind,Id=id,Name=id+" file",Target=target,Url=url,Size=data.LongLength,Sha256=Sha256(data)};
    }
    static ContentItem CI(string id,string kind,string target,byte[] data){
        return CIAt(id,kind,target,data,"https://github.com/VestFur/starpost-r2-mods/releases/download/r2-all-20270102/"+id+".bin");
    }
    static ContentIndex ManualIndex(string release,params ContentItem[] items){
        return new ContentIndex{Release=release,Seq=1,Sha256=new string('a',64),Items=items};
    }
    static ContentChange Ch(ContentItem it,string state,bool selected,string localPath){
        return new ContentChange{Item=it,State=state,Selected=selected,LocalPath=localPath};
    }
    static int RunCmd(string arguments){
        var psi=new ProcessStartInfo("cmd.exe","/c "+arguments);
        psi.UseShellExecute=false;psi.CreateNoWindow=true;psi.RedirectStandardOutput=true;psi.RedirectStandardError=true;
        using(var p=Process.Start(psi)){
            p.StandardOutput.ReadToEnd();p.StandardError.ReadToEnd();p.WaitForExit();return p.ExitCode;
        }
    }

    static void TestManifest(){
        Section("manifest v3");
        string pub,otherPub;
        using(RSACng key=NewKey(out pub))
        using(RSACng other=NewKey(out otherPub)){
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string url=IndexUrl,sha=SampleIndexSha;long size=SampleIndexSize;
            string baseSix=Encoding.ASCII.GetString(ServerManifestChannel.SigningText(ServerManifestChannel.Schema3,Release,3,10,20,"digest"));
            string nine=Encoding.ASCII.GetString(ServerManifestChannel.SigningText(ServerManifestChannel.Schema3,Release,3,10,20,"digest",url,sha,1234));
            That(baseSix=="starpost.manifest/3\nr2-all\n3\n10\n20\ndigest\n","six-line v3 signing text keeps v2 layout");
            That(nine==baseSix+url+"\n"+sha+"\n1234\n","nine-line v3 signing text appends contentUrl, contentSha256 and contentSize");
            CultureInfo old=Thread.CurrentThread.CurrentCulture;
            try{
                var weird=(CultureInfo)CultureInfo.InvariantCulture.Clone();
                weird.NumberFormat.NumberDecimalSeparator=",";
                Thread.CurrentThread.CurrentCulture=weird;
                string s2=Encoding.ASCII.GetString(ServerManifestChannel.SigningText(ServerManifestChannel.Schema3,Release,1234567,10,20,"digest",url,sha,1234567));
                That(s2.EndsWith("\n"+url+"\n"+sha+"\n1234567\n",StringComparison.Ordinal),"v3 signing text is culture invariant");
            }finally{Thread.CurrentThread.CurrentCulture=old;}

            string env=Env3(key,3,now-10,now+3600,url,sha,size);
            That(env.Length<=ServerManifestChannel.Limit,"v3 envelope stays within status size limit");
            var v=ServerManifestChannel.Verify(env,"127.0.0.1:25565",0,true,pub);
            That(v.Schema==ServerManifestChannel.Schema3&&v.Seq==3&&v.Release==Release,"v3 envelope verifies with test key");
            That(v.ContentUrl==url&&v.ContentSha256==sha&&v.ContentSize==size,"v3 verification exposes content pointer fields");
            That(v.Pack!=null&&v.Pack.Items.Length==68&&ServerManifest.Trusted(v.Pack),"v3 verification parses 68-item station payload");

            That(Rejects(delegate{ServerManifestChannel.Verify(SetField(env,"contentUrl","https://objects.githubusercontent.com/x"),"127.0.0.1:1",0,true,pub);},"签名无效"),"tampered contentUrl rejected by signature");
            That(Rejects(delegate{ServerManifestChannel.Verify(SetField(env,"contentSha256",new string('0',64)),"127.0.0.1:1",0,true,pub);},"签名无效"),"tampered contentSha256 rejected by signature");
            That(Rejects(delegate{ServerManifestChannel.Verify(SetField(env,"contentSize",size+1),"127.0.0.1:1",0,true,pub);},"签名无效"),"tampered contentSize rejected by signature");
            That(Rejects(delegate{ServerManifestChannel.Verify(SetField(env,"payloadSha256",new string('0',64)),"127.0.0.1:1",0,true,pub);},"摘要不符"),"tampered payload digest rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(FlipSignature(env),"127.0.0.1:1",0,true,pub);},"签名无效"),"flipped v3 signature rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(env,"127.0.0.1:1",0,true,otherPub);},"签名无效"),"v3 envelope verified with wrong key rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(env,"127.0.0.1:1",4,true,pub);},"已回退"),"v3 manifest below minimum seq rejected");
            string expired=Env3(key,3,now-7200,now-60,url,sha,size);
            That(Rejects(delegate{ServerManifestChannel.Verify(expired,"127.0.0.1:1",0,true,pub);},"已过期"),"expired v3 manifest rejected");
            string future=Env3(key,3,now+600,now+3600,url,sha,size);
            That(Rejects(delegate{ServerManifestChannel.Verify(future,"127.0.0.1:1",0,true,pub);},"时间窗口"),"v3 manifest issued too far in the future rejected");

            That(Rejects(delegate{ServerManifestChannel.Verify(SetField(env,"schema","starpost.manifest/9"),"127.0.0.1:1",0,true,pub);},"版本不受支持"),"unknown manifest schema rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(RemoveField(env,"contentUrl"),"127.0.0.1:1",0,true,pub);},"缺少字段 contentUrl"),"v3 missing contentUrl rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(RemoveField(env,"contentSha256"),"127.0.0.1:1",0,true,pub);},"缺少字段 contentSha256"),"v3 missing contentSha256 rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(RemoveField(env,"contentSize"),"127.0.0.1:1",0,true,pub);},"缺少字段 contentSize"),"v3 missing contentSize rejected");
            string noPtr=RemoveField(RemoveField(RemoveField(env,"contentUrl"),"contentSha256"),"contentSize");
            That(Rejects(delegate{ServerManifestChannel.Verify(noPtr,"127.0.0.1:1",0,true,pub);},"版本不受支持"),"v3 without any content pointer rejected as unsupported");

            That(Rejects(delegate{ServerManifestChannel.Verify(Env3(key,3,now-10,now+3600,"http://github.com/x",sha,size),"127.0.0.1:1",0,true,pub);},"contentUrl 无效"),"signed v3 with http contentUrl rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(Env3(key,3,now-10,now+3600,"https://evil.example/x",sha,size),"127.0.0.1:1",0,true,pub);},"contentUrl 无效"),"signed v3 with non-whitelisted contentUrl host rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(Env3(key,3,now-10,now+3600,"https://github.com:8443/x",sha,size),"127.0.0.1:1",0,true,pub);},"contentUrl 无效"),"signed v3 with non-443 contentUrl port rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(Env3(key,3,now-10,now+3600,"https://user@github.com/x",sha,size),"127.0.0.1:1",0,true,pub);},"contentUrl 无效"),"signed v3 with userinfo contentUrl rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(Env3(key,3,now-10,now+3600,url,sha.ToUpperInvariant(),size),"127.0.0.1:1",0,true,pub);},"contentSha256 格式无效"),"v3 contentSha256 must be lowercase hex64");
            That(Rejects(delegate{ServerManifestChannel.Verify(Env3(key,3,now-10,now+3600,url,"abc",size),"127.0.0.1:1",0,true,pub);},"contentSha256 格式无效"),"v3 short contentSha256 rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(Env3(key,3,now-10,now+3600,url,sha,0),"127.0.0.1:1",0,true,pub);},"contentSize 无效"),"v3 zero contentSize rejected");
            That(Rejects(delegate{ServerManifestChannel.Verify(Env3(key,3,now-10,now+3600,url,sha,4194305),"127.0.0.1:1",0,true,pub);},"contentSize 无效"),"v3 contentSize above 4MiB rejected");
            var vMin=ServerManifestChannel.Verify(Env3(key,3,now-10,now+3600,url,sha,1),"127.0.0.1:1",0,true,pub);
            That(vMin.ContentSize==1,"v3 contentSize lower boundary 1 accepted");
            var vMax=ServerManifestChannel.Verify(Env3(key,3,now-10,now+3600,url,sha,4194304),"127.0.0.1:1",0,true,pub);
            That(vMax.ContentSize==4194304,"v3 contentSize upper boundary 4MiB accepted");
            var vHost=ServerManifestChannel.Verify(Env3(key,3,now-10,now+3600,"https://cdn.modrinth.com/data/x/file.bin",sha,16),"127.0.0.1:1",0,true,pub);
            That(vHost.ContentUrl=="https://cdn.modrinth.com/data/x/file.bin","v3 accepts another whitelisted content host");

            string env2=Env2(key,5,now-10,now+3600);
            var v2=ServerManifestChannel.Verify(env2,"127.0.0.1:25565",0,true,pub);
            That(v2.Schema==ServerManifestChannel.Schema2&&v2.Seq==5&&v2.Pack.Items.Length==68&&ServerManifest.Trusted(v2.Pack),"v2 envelope still verifies and keeps station payload");
            That(v2.ContentUrl==null&&v2.ContentSha256==null&&v2.ContentSize==0,"v2 Verified has empty v3 content fields");
        }
    }

    static void TestManifestCache(){
        Section("manifest cache");
        string pub,otherPub;
        using(RSACng key=NewKey(out pub))
        using(RSACng other=NewKey(out otherPub)){
            long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string cache=Path.Combine(Work,"cache-v3");string id="srv-cache";string dir=Path.Combine(cache,id);
            string e1=Env3(key,1,now-10,now+3600,IndexUrl,SampleIndexSha,SampleIndexSize);
            string p1=ServerManifestChannel.StoreManifest(e1,"127.0.0.1:1",cache,id,CancellationToken.None,null,pub);
            That(p1==Path.Combine(dir,"station-000000000001.json")&&File.Exists(p1),"v3 StoreManifest writes station-000000000001.json");
            That(File.ReadAllText(p1,Utf)==Utf.GetString(Station),"v3 cached station contains decompressed payload");
            That(File.Exists(Path.Combine(dir,"envelope-000000000001.json"))&&File.ReadAllText(Path.Combine(dir,"seq.last"),Utf)=="1","v3 cache writes envelope and seq.last");
            var cv=ServerManifestChannel.Verify(File.ReadAllText(Path.Combine(dir,"envelope-000000000001.json"),Utf),"127.0.0.1:1",0,true,pub);
            That(cv.Schema==ServerManifestChannel.Schema3&&cv.ContentUrl==IndexUrl&&cv.ContentSha256==SampleIndexSha&&cv.ContentSize==SampleIndexSize,"cached v3 envelope verifies with content pointer");

            string e2=Env2(key,2,now-10,now+3600);
            string p2=ServerManifestChannel.StoreManifest(e2,"127.0.0.1:1",cache,id,CancellationToken.None,null,pub);
            That(p2==Path.Combine(dir,"station-000000000002.json")&&File.ReadAllText(p2,Utf)==Utf.GetString(Station)&&File.ReadAllText(Path.Combine(dir,"seq.last"),Utf)=="2","v2 manifest shares the same cache mechanism");
            var cv2=ServerManifestChannel.Verify(File.ReadAllText(Path.Combine(dir,"envelope-000000000002.json"),Utf),"127.0.0.1:1",0,true,pub);
            That(cv2.Schema==ServerManifestChannel.Schema2&&cv2.ContentUrl==null,"v2 cached envelope keeps v2 semantics");

            string e3=Env3(key,3,now-10,now+3600,IndexUrl,SampleIndexSha,SampleIndexSize);
            string p3=ServerManifestChannel.StoreManifest(e3,"127.0.0.1:1",cache,id,CancellationToken.None,null,pub);
            That(p3==Path.Combine(dir,"station-000000000003.json")&&File.ReadAllText(Path.Combine(dir,"seq.last"),Utf)=="3","v3 seq 3 stores after v2 seq 2");
            That(File.Exists(Path.Combine(dir,"station-000000000002.json"))&&!File.Exists(Path.Combine(dir,"station-000000000001.json")),"cache keeps newest and previous generation");
            That(File.Exists(Path.Combine(dir,"envelope-000000000002.json"))&&!File.Exists(Path.Combine(dir,"envelope-000000000001.json")),"cache prunes old envelope generations");

            string before=string.Join("|",Directory.GetFiles(dir));
            Array.Sort(Directory.GetFiles(dir),StringComparer.Ordinal);
            before=string.Join("|",Directory.GetFiles(dir));
            That(Rejects(delegate{ServerManifestChannel.StoreManifest(e2,"127.0.0.1:1",cache,id,CancellationToken.None,null,pub);},"已回退"),"rollback manifest rejected by cache");
            That(string.Join("|",Directory.GetFiles(dir))==before&&File.ReadAllText(Path.Combine(dir,"seq.last"),Utf)=="3","rollback leaves cache files and seq.last untouched");

            string badSig=FlipSignature(Env3(key,4,now-10,now+3600,IndexUrl,SampleIndexSha,SampleIndexSize));
            That(Rejects(delegate{ServerManifestChannel.StoreManifest(badSig,"127.0.0.1:1",cache,id,CancellationToken.None,null,pub);},"签名无效"),"bad signature seq 4 rejected");
            That(Rejects(delegate{ServerManifestChannel.StoreManifest(Env3(key,4,now-10,now+3600,IndexUrl,SampleIndexSha,SampleIndexSize),"127.0.0.1:1",cache,id,CancellationToken.None,null,otherPub);},"签名无效"),"wrong key seq 4 rejected");
            That(Rejects(delegate{ServerManifestChannel.StoreManifest(Env3(key,4,now-10,now+3600,"https://evil.example/x",SampleIndexSha,SampleIndexSize),"127.0.0.1:1",cache,id,CancellationToken.None,null,pub);},"contentUrl 无效"),"invalid content pointer seq 4 rejected");
            That(string.Join("|",Directory.GetFiles(dir))==before&&!File.Exists(Path.Combine(dir,"station-000000000004.json"))&&!File.Exists(Path.Combine(dir,"envelope-000000000004.json"))&&File.ReadAllText(Path.Combine(dir,"seq.last"),Utf)=="3","rejected manifests never write cache entries");

            string badCache=Path.Combine(Work,"cache-bad");string badDir=Path.Combine(badCache,id);
            string badFirst=FlipSignature(Env3(key,1,now-10,now+3600,IndexUrl,SampleIndexSha,SampleIndexSize));
            That(Rejects(delegate{ServerManifestChannel.StoreManifest(badFirst,"127.0.0.1:1",badCache,id,CancellationToken.None,null,pub);},"签名无效"),"bad first manifest rejected on empty cache");
            That(!Directory.Exists(badDir),"bad first manifest does not create cache directory");
        }
    }

    static void TestUrls(){
        Section("ValidateUrl");
        That(UrlOk("https://github.com/VestFur/starpost-r2-mods/releases/download/r2-all-20270102/content-index.json"),"accept github.com release URL");
        That(UrlOk("https://objects.githubusercontent.com/github-production-release-asset-2e65be/123/456?X-Amz-Algorithm=AWS4-HMAC-SHA256&X-Amz-Signature=abc"),"accept objects.githubusercontent.com signed URL");
        That(UrlOk("https://cdn.modrinth.com/data/AANobbMI/versions/abc/file.jar"),"accept cdn.modrinth.com URL");
        That(UrlOk("https://GITHUB.com/x/y"),"accept host case-insensitively");
        That(UrlOk("https://github.com:443/x"),"accept explicit default port 443");
        That(UrlBad(null,"为空"),"reject null URL");
        That(UrlBad("","为空"),"reject empty URL");
        That(UrlBad("http://github.com/x","必须使用 HTTPS"),"reject http URL");
        That(UrlBad("http://objects.githubusercontent.com/x","必须使用 HTTPS"),"reject http objects URL");
        That(UrlBad("ftp://cdn.modrinth.com/x","必须使用 HTTPS"),"reject ftp URL");
        That(UrlBad("https://evil.example/x","主机不在白名单"),"reject unlisted host");
        That(UrlBad("https://github.com.evil.example/x","主机不在白名单"),"reject suffix-spoofed host");
        That(UrlBad("https://raw.githubusercontent.com/VestFur/x","主机不在白名单"),"reject unlisted github subdomain");
        That(UrlBad("https://sub.github.com/x","主机不在白名单"),"reject subdomain of github.com");
        That(UrlBad("https://user:pass@github.com/x","用户信息"),"reject URL userinfo");
        That(UrlBad("https://github.com/x#frag","片段"),"reject URL fragment");
        That(UrlBad("https://github.com:8443/x","默认端口"),"reject non-443 explicit port");
        That(UrlBad("https://github.com/x\\evil","反斜杠"),"reject backslash in URL");
        That(UrlBad("https://github.com/a b","无效字符"),"reject space in URL");
        That(UrlBad("https://github.com/x\n","无效字符"),"reject control char in URL");
        That(UrlBad("/relative/path","格式无效"),"reject relative URL");
        That(UrlBad("https://github.com/"+new string('a',2048),"过长"),"reject overlong URL");
    }

    static void TestIndex(){
        Section("VerifyIndex");
        byte[] d1=B("alpha-data"),d2=B("bravo-data"),d3=B("charlie-data"),d4=B("delta-data");
        var good=ItemMap("mod-a","config","config/a.toml",d1);
        string goodJson=IdxJson(Release,7,good);
        ContentIndex idx=MakeIndex(Release,7,good);
        That(idx.Release==Release&&idx.Seq==7&&idx.Items.Length==1&&idx.Items[0].Id=="mod-a","valid index verifies and parses");
        That(idx.Sha256==Sha256(B(goodJson))&&idx.Items[0].Target=="config/a.toml"&&idx.Items[0].Kind=="config"&&idx.Items[0].Size==d1.LongLength&&idx.Items[0].Sha256==Sha256(d1),"valid index exposes digest and item fields");
        ContentIndex empty=MakeIndex(Release,7);
        That(empty.Items!=null&&empty.Items.Length==0,"empty items array is valid");

        var multi=new Dictionary<string,object>[]{
            ItemMap("c1","config","config/sub/a.toml",d1),
            ItemMap("c2","config","defaultconfigs/b.cfg",d1),
            ItemMap("r1","resourcepack","resourcepacks/pack one/readme.txt",d2),
            ItemMap("s1","shaderpack","shaderpacks/shader/data.glsl",d3),
            ItemMap("f1","files","config/files-a.txt",d4),
            ItemMap("f2","files","defaultconfigs/files-b.txt",d4),
            ItemMap("f3","files","kubejs/files-c.js",d4),
            ItemMap("f4","files","scripts/files-d.zs",d4),
            ItemMap("f5","files","resourcepacks/files-e.zip",d4),
            ItemMap("f6","files","shaderpacks/files-f.zip",d4)
        };
        var multiIdx=MakeIndex("rel-multi",3,multi);
        That(multiIdx.Items.Length==10&&multiIdx.Items[4].Kind=="files"&&multiIdx.Items[4].Target=="config/files-a.txt","allowed roots and kinds all verify");

        var opt=ItemMap("opt","files","kubejs/x.js",d1);
        opt["sha1"]=Sha1(d1);opt["sha512"]=Sha512(d1);
        var optIdx=MakeIndex(Release,7,opt);
        That(optIdx.Items[0].Sha1==Sha1(d1)&&optIdx.Items[0].Sha512==Sha512(d1),"optional sha1 and sha512 are parsed");
        var noOpt=MakeIndex(Release,7,ItemMap("opt2","files","kubejs/y.js",d1));
        That(noOpt.Items[0].Sha1==null&&noOpt.Items[0].Sha512==null,"optional sha1 and sha512 default to null");

        // raw/size/digest/seq/release
        That(Rejects(delegate{ContentSync.VerifyIndex(null,SampleIndexSha,SampleIndexSize,1,Release);},"为空"),"reject null index bytes");
        That(Rejects(delegate{ContentSync.VerifyIndex(new byte[0],SampleIndexSha,0,1,Release);},"大小超出允许范围"),"reject expected size zero");
        That(Rejects(delegate{ContentSync.VerifyIndex(new byte[0],SampleIndexSha,4194305,1,Release);},"大小超出允许范围"),"reject expected size above 4MiB");
        byte[] raw=B(goodJson);
        That(Rejects(delegate{ContentSync.VerifyIndex(raw,Sha256(raw),raw.LongLength+1,7,Release);},"大小不符"),"reject actual size mismatch");
        That(Rejects(delegate{ContentSync.VerifyIndex(raw,"xyz",raw.LongLength,7,Release);},"摘要无效"),"reject malformed expected digest");
        That(Rejects(delegate{ContentSync.VerifyIndex(raw,new string('0',64),raw.LongLength,7,Release);},"摘要不符"),"reject wrong expected digest");
        That(Rejects(delegate{ContentSync.VerifyIndex(raw,Sha256(raw),raw.LongLength,0,Release);},"序号无效"),"reject expected seq zero");
        That(Rejects(delegate{ContentSync.VerifyIndex(raw,Sha256(raw),raw.LongLength,7,"bad/release");},"发布标识无效"),"reject malformed expected release");
        That(Rejects(delegate{ContentSync.VerifyIndex(raw,Sha256(raw),raw.LongLength,7,"..");},"发布标识无效"),"reject dotdot expected release");
        That(Rejects(delegate{ContentSync.VerifyIndex(raw,Sha256(raw),raw.LongLength,8,Release);},"seq 与随服清单不一致"),"reject seq mismatch");
        That(Rejects(delegate{ContentSync.VerifyIndex(raw,Sha256(raw),raw.LongLength,7,"other-rel");},"release 与随服清单不一致"),"reject release mismatch");

        byte[] utf=B("");
        byte[] badUtf=new byte[]{0xff,0xfe,0x80};
        That(Rejects(delegate{ContentSync.VerifyIndex(badUtf,Sha256(badUtf),badUtf.LongLength,7,Release);},"UTF-8"),"reject invalid UTF-8 index");
        byte[] broken=B("{not json");
        That(Rejects(delegate{ContentSync.VerifyIndex(broken,Sha256(broken),broken.LongLength,7,Release);},"格式无效"),"reject malformed JSON");
        byte[] arr=B("[]");
        That(Rejects(delegate{ContentSync.VerifyIndex(arr,Sha256(arr),arr.LongLength,7,Release);},"不是对象"),"reject JSON array root");
        byte[] scalar=B("123");
        That(Rejects(delegate{ContentSync.VerifyIndex(scalar,Sha256(scalar),scalar.LongLength,7,Release);},"不是对象"),"reject JSON scalar root");

        var m=IdxMap(Release,7,new object[]{good});
        m["schema"]="starpost.content/2";
        That(BadDefault(Json(m),"版本不受支持"),"reject unsupported index schema");
        m=IdxMap(Release,7,new object[]{good});m.Remove("schema");
        That(BadDefault(Json(m),"缺少字段或字段类型无效：schema"),"reject missing index schema");
        m=IdxMap(Release,7,new object[]{good});m["release"]="other";
        That(BadDefault(Json(m),"release 与随服清单不一致"),"reject release mismatch in JSON");
        m=IdxMap(Release,8,new object[]{good});
        That(BadDefault(Json(m),"seq 与随服清单不一致"),"reject seq mismatch in JSON");
        m=IdxMap(Release,7,new object[]{good});m["seq"]="7";
        That(BadDefault(Json(m),"数字字段无效 seq"),"reject string seq");
        m=IdxMap(Release,7,new object[]{good});m["seq"]=7.5;
        That(BadDefault(Json(m),"数字字段无效 seq"),"reject fractional seq");
        m=IdxMap(Release,7,new object[]{good});m["generatedAt"]=-1;
        That(BadDefault(Json(m),"generatedAt 无效"),"reject negative generatedAt");
        m=IdxMap(Release,7,new object[]{good});m["generatedAt"]="now";
        That(BadDefault(Json(m),"数字字段无效 generatedAt"),"reject non-numeric generatedAt");
        m=IdxMap(Release,7,new object[]{good});m.Remove("generatedAt");
        That(!BadDefault(Json(m),null),"index without optional generatedAt is accepted");
        m=IdxMap(Release,7,new object[]{good});m.Remove("items");
        That(BadDefault(Json(m),"缺少 items 数组"),"reject missing items");
        m=IdxMap(Release,7,new object[]{good});m["items"]=new Dictionary<string,object>();
        That(BadDefault(Json(m),"缺少 items 数组"),"reject non-array items");
        var bigItems=new object[1025];for(int i=0;i<bigItems.Length;i++)bigItems[i]=good;
        m=IdxMap(Release,7,bigItems);
        That(BadDefault(Json(m),"项目过多"),"reject more than 1024 items");
        var maxItems=new List<Dictionary<string,object>>();
        for(int i=0;i<1024;i++)maxItems.Add(ItemMap("cap-"+i.ToString(Inv),"files","config/cap-"+i.ToString(Inv)+".txt",d1));
        var capIdx=MakeIndex(Release,7,maxItems.ToArray());
        That(capIdx.Items.Length==1024,"accept exactly 1024 items");
        m=IdxMap(Release,7,new object[]{"not-an-object"});
        That(BadDefault(Json(m),"项目格式无效"),"reject non-object item");
        var dup=CopyMap(good);dup["target"]="config/dup.toml";
        That(BadItems("id 重复",good,dup),"reject duplicate item id");

        // schema fields
        byte[] d9=B("nine");
        var it=ItemMap("k-a","config","config/a.toml",d9);
        That(BadItem(ItemMap("","config","config/a.toml",d9),"id 无效"),"reject empty id");
        That(BadItem(ItemMap("   ","config","config/a.toml",d9),"id 无效"),"reject blank id");
        That(BadItem(ItemMap(new string('i',257),"config","config/a.toml",d9),"id 无效"),"reject overlong id");
        That(BadItem(ItemMap("bad\nid","config","config/a.toml",d9),"id 无效"),"reject control char in id");
        var bad=CopyMap(it);bad.Remove("id");
        That(BadItem(bad,"缺少字段或字段类型无效：id"),"reject missing id");
        bad=CopyMap(it);bad["kind"]="mods";
        That(BadItem(bad,"kind 无效"),"reject invalid kind");
        bad=CopyMap(it);bad.Remove("kind");
        That(BadItem(bad,"缺少字段或字段类型无效：kind"),"reject missing kind");
        bad=CopyMap(it);bad["name"]="";
        That(BadItem(bad,"name 无效"),"reject empty name");
        bad=CopyMap(it);bad["name"]="   ";
        That(BadItem(bad,"name 无效"),"reject blank name");
        bad=CopyMap(it);bad["name"]=new string('n',513);
        That(BadItem(bad,"name 无效"),"reject overlong name");
        bad=CopyMap(it);bad["name"]="bad\nname";
        That(BadItem(bad,"name 无效"),"reject control char in name");
        bad=CopyMap(it);bad.Remove("name");
        That(BadItem(bad,"缺少字段或字段类型无效：name"),"reject missing name");
        bad=CopyMap(it);bad.Remove("target");
        That(BadItem(bad,"缺少字段或字段类型无效：target"),"reject missing target");
        bad=CopyMap(it);bad["target"]="config/"+new string('t',506);
        That(BadItem(bad,"target 无效"),"reject overlong target");
        bad=CopyMap(it);bad.Remove("url");
        That(BadItem(bad,"缺少字段或字段类型无效：url"),"reject missing url");

        // target traversal and forbidden paths
        string[] badTargets=new string[]{
            "/etc/passwd","C:/Windows/win.ini","config\\a.txt","../config/a.txt","config/../a.txt",
            "config/./a.txt","../a.txt","config/android.bin/..","config/%2e%2e/a.txt","config/%2E%2E%2Fa.txt",
            "config/a%2fb.txt","config/a%5cb.txt","config//a.txt","config/","config/a.txt/","mods/a.jar",
            "libraries/a.jar","options.txt","config/options.txt","config/server.bin","config/Options.TXT",
            "config/saves/a.txt","config/logs/a.txt","config/screenshots/a.txt","config/ a.txt","config/a.txt ",
            "config/a.","config/a\tb.txt","config/a?.txt","config/a|b.txt","config/a\"b.txt","config/a<b.txt",
            "config/a>b.txt","config/a*b.txt","config/a:b.txt","config/nul.txt","config/CON","config/com1.txt",
            "config/LPT9.log","config/aux"
        };
        for(int i=0;i<badTargets.Length;i++){
            var bt=CopyMap(it);bt["target"]=badTargets[i];
            bool ok=BadItem(bt,null);
            if(!ok)Console.WriteLine("TARGET-NOT-REJECTED: "+badTargets[i]);
            That(ok,"reject target: "+badTargets[i]);
        }
        var bt2=CopyMap(it);bt2["target"]="resourcepacks/p.json";
        That(BadItem(bt2,"config 只能写入 config/ 或 defaultconfigs/"),"reject config item outside config roots");
        bt2=CopyMap(it);bt2["kind"]="resourcepack";bt2["target"]="config/p.json";
        That(BadItem(bt2,"resourcepack 只能写入 resourcepacks/"),"reject resourcepack outside resourcepacks root");
        bt2=CopyMap(it);bt2["kind"]="resourcepack";bt2["target"]="shaderpacks/p.zip";
        That(BadItem(bt2,"resourcepack 只能写入 resourcepacks/"),"reject resourcepack in shaderpacks root");
        bt2=CopyMap(it);bt2["kind"]="shaderpack";bt2["target"]="config/s.json";
        That(BadItem(bt2,"shaderpack 只能写入 shaderpacks/"),"reject shaderpack outside shaderpacks root");
        bt2=CopyMap(it);bt2["kind"]="shaderpack";bt2["target"]="resourcepacks/s.zip";
        That(BadItem(bt2,"shaderpack 只能写入 shaderpacks/"),"reject shaderpack in resourcepacks root");
        bt2=CopyMap(it);bt2["target"]="kubejs/a.js";
        That(BadItem(bt2,"config 只能写入 config/ 或 defaultconfigs/"),"reject config in kubejs root");

        // item URL / size / hashes
        That(BadItem(ItemMapAt("u-a","config","config/a.toml",d9,"http://github.com/x"),"必须使用 HTTPS"),"reject item http URL");
        That(BadItem(ItemMapAt("u-a","config","config/a.toml",d9,"https://evil.example/x"),"主机不在白名单"),"reject item unlisted host URL");
        That(BadItem(ItemMapAt("u-a","config","config/a.toml",d9,"https://github.com/x#f"),"片段"),"reject item URL fragment");
        bad=CopyMap(it);bad.Remove("size");
        That(BadItem(bad,"缺少字段 size"),"reject missing size");
        bad=CopyMap(it);bad["size"]="4";
        That(BadItem(bad,"数字字段无效 size"),"reject string size");
        bad=CopyMap(it);bad["size"]=4.5;
        That(BadItem(bad,"数字字段无效 size"),"reject fractional size");
        bad=CopyMap(it);bad["size"]=0;
        That(BadItem(bad,"size 超出允许范围"),"reject zero size");
        bad=CopyMap(it);bad["size"]=-1;
        That(BadItem(bad,"size 超出允许范围"),"reject negative size");
        bad=CopyMap(it);bad["size"]=1073741825L;
        That(BadItem(bad,"size 超出允许范围"),"reject size above 1GiB");
        bad=CopyMap(it);bad["size"]=1L;
        That(MakeIndex(Release,7,bad).Items[0].Size==1,"accept size lower boundary 1");
        bad=CopyMap(it);bad["size"]=1073741824L;
        That(MakeIndex(Release,7,bad).Items[0].Size==1073741824L,"accept size upper boundary 1GiB");
        bad=CopyMap(it);bad.Remove("sha256");
        That(BadItem(bad,"缺少字段或字段类型无效：sha256"),"reject missing sha256");
        bad=CopyMap(it);bad["sha256"]="abc";
        That(BadItem(bad,"sha256 无效"),"reject short sha256");
        bad=CopyMap(it);bad["sha256"]=new string('g',64);
        That(BadItem(bad,"sha256 无效"),"reject non-hex sha256");
        bad=CopyMap(it);bad["sha256"]=Sha256(d9).ToUpperInvariant();
        That(MakeIndex(Release,7,bad).Items[0].Sha256==Sha256(d9).ToUpperInvariant(),"accept uppercase hex sha256 in index");
        bad=CopyMap(it);bad["sha1"]="abc";
        That(BadItem(bad,"sha1 无效"),"reject short sha1");
        bad=CopyMap(it);bad["sha1"]=new string('g',40);
        That(BadItem(bad,"sha1 无效"),"reject non-hex sha1");
        bad=CopyMap(it);bad["sha1"]=Sha1(d9);
        That(MakeIndex(Release,7,bad).Items[0].Sha1==Sha1(d9),"accept valid sha1");
        bad=CopyMap(it);bad["sha1"]=123;
        That(BadItem(bad,"缺少字段或字段类型无效：sha1"),"reject non-string sha1");
        bad=CopyMap(it);bad["sha512"]=new string('a',127);
        That(BadItem(bad,"sha512 无效"),"reject short sha512");
        bad=CopyMap(it);bad["sha512"]=new string('z',128);
        That(BadItem(bad,"sha512 无效"),"reject non-hex sha512");
        bad=CopyMap(it);bad["sha512"]=Sha512(d9);
        That(MakeIndex(Release,7,bad).Items[0].Sha512==Sha512(d9),"accept valid sha512");
        bad=CopyMap(it);bad["sha512"]=true;
        That(BadItem(bad,"缺少字段或字段类型无效：sha512"),"reject non-string sha512");

        // max-size index accepted
        var bigMap=IdxMap(Release,7,new object[]{good});
        bigMap["padding"]="";
        string baseJson=Json(bigMap);
        int padLen=4194304-B(baseJson).Length;
        bigMap["padding"]=new string('x',padLen);
        byte[] bigRaw=B(Json(bigMap));
        That(bigRaw.LongLength==4194304,"constructed index of exactly 4MiB");
        var bigIdx=ContentSync.VerifyIndex(bigRaw,Sha256(bigRaw),4194304L,7,Release);
        That(bigIdx.Items.Length==1,"accept index of exactly 4MiB");
    }

    static void TestFetchIndex(){
        Section("FetchIndex override");
        byte[] d1=B("fetch-data");
        var good=ItemMap("mod-a","config","config/a.toml",d1);
        byte[] raw=B(IdxJson(Release,7,good));string sha=Sha256(raw);long size=raw.LongLength;
        int calls=0;string seen=null;
        var got=ContentSync.FetchIndex(IndexUrl,sha,size,7,Release,CancellationToken.None,delegate(string u){calls++;seen=u;return (byte[])raw.Clone();});
        That(calls==1&&seen==IndexUrl,"fetchOverride receives validated URL once");
        That(got.Items.Length==1&&got.Items[0].Id=="mod-a"&&got.Sha256==sha&&got.Seq==7&&got.Release==Release,"FetchIndex returns verified parsed index");

        calls=0;
        That(Rejects(delegate{ContentSync.FetchIndex("http://github.com/x",sha,size,7,Release,CancellationToken.None,delegate(string u){calls++;return raw;});},"必须使用 HTTPS")&&calls==0,"FetchIndex rejects http URL before fetchOverride");
        That(Rejects(delegate{ContentSync.FetchIndex("https://evil.example/x",sha,size,7,Release,CancellationToken.None,delegate(string u){calls++;return raw;});},"主机不在白名单")&&calls==0,"FetchIndex rejects unlisted host before fetchOverride");
        That(Rejects(delegate{ContentSync.FetchIndex("http://github.com/x",sha,size,7,Release,CancellationToken.None);},"必须使用 HTTPS"),"production FetchIndex rejects http URL without network");
        That(Rejects(delegate{ContentSync.FetchIndex("https://evil.example/x",sha,size,7,Release,CancellationToken.None);},"主机不在白名单"),"production FetchIndex rejects unlisted host without network");

        calls=0;
        That(Rejects(delegate{ContentSync.FetchIndex(IndexUrl,"xyz",size,7,Release,CancellationToken.None,delegate(string u){calls++;return raw;});},"摘要无效")&&calls==0,"FetchIndex rejects malformed expected digest before callback");
        That(Rejects(delegate{ContentSync.FetchIndex(IndexUrl,sha,0,7,Release,CancellationToken.None,delegate(string u){calls++;return raw;});},"大小超出允许范围")&&calls==0,"FetchIndex rejects zero expected size before callback");
        That(Rejects(delegate{ContentSync.FetchIndex(IndexUrl,sha,4194305,7,Release,CancellationToken.None,delegate(string u){calls++;return raw;});},"大小超出允许范围")&&calls==0,"FetchIndex rejects oversized expected size before callback");
        That(Rejects(delegate{ContentSync.FetchIndex(IndexUrl,sha,size,0,Release,CancellationToken.None,delegate(string u){calls++;return raw;});},"序号无效")&&calls==0,"FetchIndex rejects zero seq before callback");
        That(Rejects(delegate{ContentSync.FetchIndex(IndexUrl,sha,size,7,"bad/release",CancellationToken.None,delegate(string u){calls++;return raw;});},"发布标识无效")&&calls==0,"FetchIndex rejects malformed release before callback");

        That(Rejects(delegate{ContentSync.FetchIndex(IndexUrl,sha,size,7,Release,CancellationToken.None,delegate(string u){return null;});},"下载结果为空"),"FetchIndex rejects null fetched bytes");
        That(Rejects(delegate{ContentSync.FetchIndex(IndexUrl,sha,size-1,7,Release,CancellationToken.None,delegate(string u){return raw;});},"大小不符"),"FetchIndex rejects callback bytes with wrong size");
        That(Rejects(delegate{ContentSync.FetchIndex(IndexUrl,new string('0',64),size,7,Release,CancellationToken.None,delegate(string u){return (byte[])raw.Clone();});},"摘要不符"),"FetchIndex rejects callback bytes with wrong digest");
        byte[] badRaw=B("{not-json");
        That(Rejects(delegate{ContentSync.FetchIndex(IndexUrl,Sha256(badRaw),badRaw.LongLength,7,Release,CancellationToken.None,delegate(string u){return badRaw;});},"格式无效"),"FetchIndex re-verifies JSON structure of callback bytes");
        byte[] longRaw=new byte[raw.Length+1];Array.Copy(raw,longRaw,raw.Length);longRaw[raw.Length]=(byte)' ';
        That(Rejects(delegate{ContentSync.FetchIndex(IndexUrl,sha,size,7,Release,CancellationToken.None,delegate(string u){return longRaw;});},"大小不符"),"FetchIndex rejects callback bytes larger than expected");

        bool io=false;
        try{ContentSync.FetchIndex(IndexUrl,sha,size,7,Release,CancellationToken.None,delegate(string u){throw new IOException("simulated-read-failure");});}
        catch(IOException e){io=e.Message.Contains("simulated-read-failure");}
        catch(Exception e){Console.WriteLine("FETCH-IO-TYPE "+e.GetType().FullName+": "+e.Message);}
        That(io,"FetchIndex lets IOException from callback propagate");

        using(var cts=new CancellationTokenSource()){
            cts.Cancel();calls=0;
            bool oce=RejectsOce(delegate{ContentSync.FetchIndex(IndexUrl,sha,size,7,Release,cts.Token,delegate(string u){calls++;return raw;});});
            That(oce&&calls==0,"FetchIndex honors pre-cancelled token before callback");
        }
        using(var cts=new CancellationTokenSource()){
            calls=0;
            bool oce=RejectsOce(delegate{ContentSync.FetchIndex(IndexUrl,sha,size,7,Release,cts.Token,delegate(string u){calls++;cts.Cancel();return (byte[])raw.Clone();});});
            That(oce&&calls==1,"FetchIndex honors cancellation raised in callback");
        }
    }

    static void TestDiffAndApplyMain(){
        Section("Diff and Apply main flow");
        var p=NewProfile("Main");
        string gameDir=Library.Game(Root,p);
        string server="srv-diff";string rel="r2-test";string basePath=BaselineFile(server,rel);
        byte[] da=B("first-v1"),db=B("second-v1"),dc=B("pack-v1"),dd=B("shader-v1"),de=B("script-v1");
        var ia=ItemMap("mod-a","config","config/first.txt",da);
        var ib=ItemMap("mod-b","config","defaultconfigs/second.toml",db);
        var ic=ItemMap("mod-c","resourcepack","resourcepacks/pack/data.txt",dc);
        var idm=ItemMap("mod-d","shaderpack","shaderpacks/shader/data.glsl",dd);
        var ie=ItemMap("mod-e","files","scripts/script.zs",de);
        var idx1=MakeIndex(rel,10,ia,ib,ic,idm,ie);
        WriteBytes(Path.Combine(gameDir,"config","first.txt"),B("local-pre"));
        WriteBytes(Path.Combine(gameDir,"config","unrelated.txt"),B("unrelated"));
        WriteBytes(Path.Combine(gameDir,"options.txt"),B("options-original"));
        WriteBytes(Path.Combine(gameDir,"server.bin"),B("server-original"));
        WriteBytes(Path.Combine(gameDir,"mods","pre.jar"),B("mod-jar-original"));

        var diff1=ContentSync.Diff(Root,server,p,idx1);
        bool allAdded=true,allSelected=true,order=true;
        string[] wantIds=new string[]{"mod-a","mod-b","mod-c","mod-d","mod-e"};
        for(int i=0;i<5&&i<diff1.Length;i++){
            if(diff1[i].State!=ContentSync.StateAdded)allAdded=false;
            if(!diff1[i].Selected)allSelected=false;
            if(diff1[i].Item.Id!=wantIds[i])order=false;
        }
        That(diff1.Length==5&&allAdded,"first sync reports every item as added");
        That(allSelected,"first sync selects every item by default");
        That(order,"Diff preserves index order");
        That(diff1[0].Selected&&diff1[0].Item.Id=="mod-a","item present locally before first sync is still added and selected");
        That(diff1[0].LocalPath==Path.Combine(gameDir,"config","first.txt"),"LocalPath is the full path under profile game directory");
        That(File.ReadAllText(Path.Combine(gameDir,"config","first.txt"),Utf)=="local-pre","Diff does not modify local file");
        That(!File.Exists(basePath)&&!Directory.Exists(Path.Combine(Root,"server-manifests")),"Diff does not write a baseline");

        var fetch1=new Dictionary<string,byte[]>{{"mod-a",da},{"mod-b",db},{"mod-c",dc},{"mod-d",dd},{"mod-e",de}};
        var calls1=new Dictionary<string,int>();
        var progValues=new List<int>();var progNames=new List<string>();
        Action<string,int> prog=delegate(string s,int v){progNames.Add(s);progValues.Add(v);};
        var res1=ContentSync.Apply(Root,server,p,idx1,diff1,CancellationToken.None,prog,delegate(ContentItem it){int c;calls1.TryGetValue(it.Id,out c);calls1[it.Id]=c+1;return (byte[])fetch1[it.Id].Clone();});
        That(res1.Length==5,"Apply returns one result per chosen change");
        bool allOk=true,sameRef=true;
        for(int i=0;i<5;i++){
            if(!res1[i].Ok||res1[i].Error!=null)allOk=false;
            if(!Object.ReferenceEquals(res1[i].Change,diff1[i]))sameRef=false;
        }
        That(allOk,"Apply succeeds for all five valid items");
        That(sameRef,"ApplyResult.Change references the chosen change");
        int totalCalls=0;foreach(KeyValuePair<string,int> kv in calls1)totalCalls+=kv.Value;
        That(totalCalls==5,"Apply fetches only chosen items once each");
        That(progValues.Count==6&&progValues[progValues.Count-1]==100,"progress runs per item and ends at 100");
        bool mono=true;for(int i=1;i<progNames.Count;i++)if(progNames[i]==null||progNames[i].Length==0)mono=false;
        That(mono,"progress reports carry item names");
        That(ReadBytes(Path.Combine(gameDir,"config","first.txt")).SequenceEqual(da)&&ReadBytes(Path.Combine(gameDir,"defaultconfigs","second.toml")).SequenceEqual(db)&&ReadBytes(Path.Combine(gameDir,"resourcepacks","pack","data.txt")).SequenceEqual(dc)&&ReadBytes(Path.Combine(gameDir,"shaderpacks","shader","data.glsl")).SequenceEqual(dd)&&ReadBytes(Path.Combine(gameDir,"scripts","script.zs")).SequenceEqual(de),"Apply writes downloaded bytes to all targets");
        That(ReadBytes(Path.Combine(gameDir,"config","unrelated.txt")).SequenceEqual(B("unrelated")),"Apply leaves unrelated local files untouched");
        That(ReadBytes(Path.Combine(gameDir,"options.txt")).SequenceEqual(B("options-original"))&&ReadBytes(Path.Combine(gameDir,"server.bin")).SequenceEqual(B("server-original"))&&ReadBytes(Path.Combine(gameDir,"mods","pre.jar")).SequenceEqual(B("mod-jar-original")),"Apply never touches options.txt, server.bin or mods");
        That(!File.Exists(Path.Combine(gameDir,"config","options.txt"))&&!File.Exists(Path.Combine(gameDir,"server.bin","x")),"Apply creates no forbidden files");
        var backupsA=FindBackups(p,"config/first.txt");
        That(backupsA.Length==1&&ReadBytes(backupsA[0]).SequenceEqual(B("local-pre")),"existing file backed up verbatim before replacement");
        string normA=backupsA[0].Replace('\\','/');
        That(normA.Contains("/history/")&&normA.Contains("-config/config/first.txt"),"backup lives under history/<epoch>-config/<target>");
        That(FindBackups(p,"defaultconfigs/second.toml").Length==0,"new files without prior local copy have no backup");
        That(NoTemp(gameDir)&&NoTemp(Path.Combine(Root,"server-manifests")),"no temporary files remain after Apply");
        That(File.Exists(basePath),"Apply writes baseline file");
        var baseMap=ReadBaselineMap(basePath);
        That(baseMap.Count==5,"baseline contains all five applied ids");
        bool hashesOk=true;
        foreach(ContentItem ci in idx1.Items){
            object v;if(!baseMap.TryGetValue(ci.Id,out v)||!(v is string)||(string)v!=ci.Sha256.ToLowerInvariant())hashesOk=false;
        }
        That(hashesOk,"baseline maps each id to its applied sha256");
        That(NoTemp(Path.Combine(Root,"server-manifests")),"baseline directory contains no temporary files");

        // second server index: update mod-a, unchanged mod-b/mod-e, removed mod-c/mod-d
        byte[] da2=B("first-v2");
        var ia2=ItemMap("mod-a","config","config/first.txt",da2);
        var idx2=MakeIndex(rel,11,ia2,ib,ie);
        var diff2=ContentSync.Diff(Root,server,p,idx2);
        That(diff2.Length==1&&diff2[0].Item.Id=="mod-a"&&diff2[0].State==ContentSync.StateUpdate&&diff2[0].Selected,"Diff reports only changed item as selected update");
        var fetch2=new Dictionary<string,byte[]>{{"mod-a",da2}};var calls2=new Dictionary<string,int>();
        var res2=ContentSync.Apply(Root,server,p,idx2,diff2,CancellationToken.None,null,delegate(ContentItem it){int c;calls2.TryGetValue(it.Id,out c);calls2[it.Id]=c+1;return (byte[])fetch2[it.Id].Clone();});
        That(res2.Length==1&&res2[0].Ok&&ReadBytes(Path.Combine(gameDir,"config","first.txt")).SequenceEqual(da2),"update downloads and replaces target");
        That(ReadBytes(Path.Combine(gameDir,"resourcepacks","pack","data.txt")).SequenceEqual(dc)&&ReadBytes(Path.Combine(gameDir,"shaderpacks","shader","data.glsl")).SequenceEqual(dd),"server-removed items are not deleted locally");
        baseMap=ReadBaselineMap(basePath);
        That(baseMap.Count==3&&baseMap.ContainsKey("mod-a")&&baseMap.ContainsKey("mod-b")&&baseMap.ContainsKey("mod-e")&&!baseMap.ContainsKey("mod-c")&&!baseMap.ContainsKey("mod-d"),"baseline keeps current index ids and drops removed ids");
        That((string)baseMap["mod-a"]==Sha256(da2)&&(string)baseMap["mod-b"]==Sha256(db)&&(string)baseMap["mod-e"]==Sha256(de),"baseline merges new hash and keeps unchanged ids");
        var diff2b=ContentSync.Diff(Root,server,p,idx2);
        That(diff2b.Length==0,"Diff hides items matching baseline and ignores removed items");
        var backupsA2=FindBackups(p,"config/first.txt");
        bool origKept=false;foreach(string bf in backupsA2)if(ReadBytes(bf).SequenceEqual(B("local-pre")))origKept=true;
        That(origKept,"original pre-sync backup is preserved across updates");
    }

    static void TestLocalModifiedAndMissing(){
        Section("Diff local-modified and missing");
        var p=NewProfile("Mod");
        string gameDir=Library.Game(Root,p);
        string server="srv-mod";string rel="r2-mod";string basePath=BaselineFile(server,rel);
        byte[] m1=B("base-m"),u1=B("srv-u1");
        var idx1=MakeIndex(rel,1,ItemMap("mod-m","config","config/m.txt",m1),ItemMap("mod-u","config","config/u.txt",u1));
        var d1=ContentSync.Diff(Root,server,p,idx1);
        var fetch1=new Dictionary<string,byte[]>{{"mod-m",m1},{"mod-u",u1}};
        var res1=ContentSync.Apply(Root,server,p,idx1,d1,CancellationToken.None,null,delegate(ContentItem it){return fetch1[it.Id];});
        That(d1.Length==2&&res1[0].Ok&&res1[1].Ok,"initial apply of two items succeeds");
        string localM=Path.Combine(gameDir,"config","m.txt"),localU=Path.Combine(gameDir,"config","u.txt");
        WriteBytes(localM,B("player-edit"));
        var same=ContentSync.Diff(Root,server,p,idx1);
        That(same.Length==1&&same[0].Item.Id=="mod-m"&&same[0].State==ContentSync.StateLocalModified&&!same[0].Selected,"local-modified item is reported but not selected when server unchanged");
        That(ReadBytes(localM).SequenceEqual(B("player-edit")),"Diff never overwrites player edit");

        byte[] m2=B("srv-m2"),u2=B("srv-u2");
        var im2=ItemMap("mod-m","config","config/m.txt",m2);
        var iu2=ItemMap("mod-u","config","config/u.txt",u2);
        var idx2=MakeIndex(rel,2,im2,iu2);
        var d2=ContentSync.Diff(Root,server,p,idx2);
        That(d2.Length==2&&d2[0].Item.Id=="mod-m"&&d2[0].State==ContentSync.StateLocalModified&&!d2[0].Selected,"server update does not auto-select locally modified item");
        That(d2[1].Item.Id=="mod-u"&&d2[1].State==ContentSync.StateUpdate&&d2[1].Selected,"unmodified item with changed server hash is selected update");
        That(ReadBytes(localM).SequenceEqual(B("player-edit"))&&ReadBytes(localU).SequenceEqual(u1),"Diff leaves both local files untouched");

        File.Delete(localU);
        var d3=ContentSync.Diff(Root,server,p,idx2);
        That(d3.Length==2&&d3[0].State==ContentSync.StateLocalModified&&d3[1].Item.Id=="mod-u"&&d3[1].State==ContentSync.StateMissing&&d3[1].Selected,"deleted baseline file is missing even when server hash changed");

        var fetch2=new Dictionary<string,byte[]>{{"mod-m",m2},{"mod-u",u2}};
        var res2=ContentSync.Apply(Root,server,p,idx2,d3,CancellationToken.None,null,delegate(ContentItem it){return fetch2[it.Id];});
        That(res2.Length==2&&res2[0].Ok&&res2[1].Ok,"explicitly chosen local-modified and missing items apply");
        That(ReadBytes(localM).SequenceEqual(m2)&&ReadBytes(localU).SequenceEqual(u2),"confirmed overwrite writes server bytes and restores missing file");
        var backupsM=FindBackups(p,"config/m.txt");
        That(backupsM.Length>=1&&ReadBytes(backupsM[backupsM.Length-1]).SequenceEqual(B("player-edit")),"local-modified overwrite backs up the player edit first");
        That(FindBackups(p,"config/u.txt").Length==0,"missing baseline file produces no backup");
        var bm=ReadBaselineMap(basePath);
        That(bm.Count==2&&(string)bm["mod-m"]==Sha256(m2)&&(string)bm["mod-u"]==Sha256(u2),"baseline advances for confirmed items");

        byte[] n1=B("srv-n1");
        var idx3=MakeIndex(rel,3,im2,iu2,ItemMap("mod-n","config","config/new.txt",n1));
        WriteBytes(Path.Combine(gameDir,"config","new.txt"),B("local-old-n"));
        var d4=ContentSync.Diff(Root,server,p,idx3);
        That(d4.Length==1&&d4[0].Item.Id=="mod-n"&&d4[0].State==ContentSync.StateAdded&&d4[0].Selected,"item absent from baseline is added even when local file already exists");
        var res3=ContentSync.Apply(Root,server,p,idx3,d4,CancellationToken.None,null,delegate(ContentItem it){return n1;});
        That(res3.Length==1&&res3[0].Ok&&ReadBytes(Path.Combine(gameDir,"config","new.txt")).SequenceEqual(n1),"added item overwrites existing file after confirmation");
        var backupsN=FindBackups(p,"config/new.txt");
        That(backupsN.Length==1&&ReadBytes(backupsN[0]).SequenceEqual(B("local-old-n")),"pre-existing file of a newly added item is backed up");
        bm=ReadBaselineMap(basePath);
        That(bm.Count==3&&bm.ContainsKey("mod-n")&&(string)bm["mod-n"]==Sha256(n1),"baseline gains new item and keeps unchanged entries");
        That(ContentSync.Diff(Root,server,p,idx3).Length==0,"subsequent diff is empty");
    }

    static void TestCorruptBaseline(){
        Section("Diff corrupt baseline");
        var p=NewProfile("Corrupt");
        string gameDir=Library.Game(Root,p);
        string server="srv-corrupt";string rel="r2-corrupt";string basePath=BaselineFile(server,rel);
        byte[] data=B("corrupt-c");
        var idx=MakeIndex(rel,1,ItemMap("mod-c","config","config/c.txt",data));
        var d=ContentSync.Diff(Root,server,p,idx);
        That(d.Length==1&&d[0].State==ContentSync.StateAdded,"no baseline starts as added");
        var res=ContentSync.Apply(Root,server,p,idx,d,CancellationToken.None,null,delegate(ContentItem it){return data;});
        That(res[0].Ok&&File.Exists(basePath),"baseline created by first apply");
        string local=Path.Combine(gameDir,"config","c.txt");
        string[] bads=new string[]{"{broken","","placeholder","[]","null","{\"mod-c\":\"zz\"}","{\"mod-c\":\"abc\"}","{\"mod-c\":123}","{\"mod-c\":null}"};
        for(int i=0;i<bads.Length;i++){
            File.WriteAllText(basePath,bads[i],Utf);
            var cd=ContentSync.Diff(Root,server,p,idx);
            bool fallback=cd.Length==1&&cd[0].State==ContentSync.StateAdded&&cd[0].Selected;
            if(!fallback)Console.WriteLine("CORRUPT-BASELINE-CASE: ["+bads[i]+"]");
            That(fallback,"corrupt baseline case "+i.ToString(Inv)+" falls back to added");
            That(File.ReadAllText(basePath,Utf)==bads[i],"corrupt baseline case "+i.ToString(Inv)+" is left untouched by Diff");
        }
        File.Delete(basePath);
        var missing=ContentSync.Diff(Root,server,p,idx);
        That(missing.Length==1&&missing[0].State==ContentSync.StateAdded,"missing baseline file treated as first sync");
        var rec=ContentSync.Apply(Root,server,p,idx,missing,CancellationToken.None,null,delegate(ContentItem it){return data;});
        That(rec[0].Ok&&File.Exists(basePath)&&ReadBaselineMap(basePath).Count==1,"Apply recovers from missing baseline");
        That(ReadBytes(local).SequenceEqual(data),"Apply after baseline loss restores file content");
        File.WriteAllText(basePath,"{broken",Utf);
        var again=ContentSync.Diff(Root,server,p,idx);
        var rec2=ContentSync.Apply(Root,server,p,idx,again,CancellationToken.None,null,delegate(ContentItem it){return data;});
        That(rec2[0].Ok&&ReadBaselineMap(basePath).Count==1&&(string)ReadBaselineMap(basePath)["mod-c"]==Sha256(data),"Apply overwrites corrupt baseline with valid baseline");
    }

    static void TestHashesAndIsolation(){
        Section("Apply optional hashes and failure isolation");
        // sha1/sha512 valid
        var hp=NewProfile("Hash");
        string hGame=Library.Game(Root,hp);string hServer="srv-hash";string hRel="r2-hash";
        byte[] hd=B("payload-with-optional-hashes");
        var hi=ItemMap("hash-ok","config","config/hashes.txt",hd);
        hi["sha1"]=Sha1(hd).ToUpperInvariant();hi["sha512"]=Sha512(hd);
        hi["sha256"]=Sha256(hd).ToUpperInvariant();
        var hidx=MakeIndex(hRel,1,hi);
        var hd1=ContentSync.Diff(Root,hServer,hp,hidx);
        var hr=ContentSync.Apply(Root,hServer,hp,hidx,hd1,CancellationToken.None,null,delegate(ContentItem it){return hd;});
        That(hr.Length==1&&hr[0].Ok&&ReadBytes(Path.Combine(hGame,"config","hashes.txt")).SequenceEqual(hd),"Apply verifies matching sha256, sha1 and sha512");
        var hb=ReadBaselineMap(BaselineFile(hServer,hRel));
        That(hb.Count==1&&(string)hb["hash-ok"]==Sha256(hd).ToLowerInvariant(),"baseline normalizes sha256 to lowercase");

        // bad sha1 -> isolated failure, no file, no baseline
        var bp=NewProfile("BadSha1");
        string bGame=Library.Game(Root,bp);string bServer="srv-badsha1";string bRel="r2-badsha1";
        byte[] bd=B("bad-sha1-payload");
        var bi=ItemMap("bad-sha1","config","config/badsha1.txt",bd);
        bi["sha1"]=new string('0',40);
        var bidx=MakeIndex(bRel,1,bi);
        var bd1=ContentSync.Diff(Root,bServer,bp,bidx);
        int badCalls=0;
        var br=ContentSync.Apply(Root,bServer,bp,bidx,bd1,CancellationToken.None,null,delegate(ContentItem it){badCalls++;return bd;});
        That(br.Length==1&&!br[0].Ok&&br[0].Error!=null&&br[0].Error.Contains("sha1"),"mismatching sha1 fails the item");
        That(!File.Exists(Path.Combine(bGame,"config","badsha1.txt"))&&badCalls==1,"failed sha1 leaves no target file");
        That(!File.Exists(BaselineFile(bServer,bRel)),"failed sha1 writes no baseline");

        // bad sha512 -> isolated failure, no file, no baseline
        var sp=NewProfile("BadSha512");
        string sGame=Library.Game(Root,sp);string sServer="srv-badsha512";string sRel="r2-badsha512";
        var si=ItemMap("bad-sha512","config","config/badsha512.txt",bd);
        si["sha512"]=new string('0',128);
        var sidx=MakeIndex(sRel,1,si);
        var sd1=ContentSync.Diff(Root,sServer,sp,sidx);
        var sr=ContentSync.Apply(Root,sServer,sp,sidx,sd1,CancellationToken.None,null,delegate(ContentItem it){return bd;});
        That(sr.Length==1&&!sr[0].Ok&&sr[0].Error!=null&&sr[0].Error.Contains("sha512"),"mismatching sha512 fails the item");
        That(!File.Exists(Path.Combine(sGame,"config","badsha512.txt"))&&!File.Exists(BaselineFile(sServer,sRel)),"failed sha512 leaves no file and no baseline");

        // bad size override
        var zp=NewProfile("BadSize");
        string zGame=Library.Game(Root,zp);string zServer="srv-badsize";string zRel="r2-badsize";
        byte[] zd=B("size-data");
        var zi=ItemMap("bad-size","config","config/bad-size.txt",zd);
        var zidx=MakeIndex(zRel,1,zi);
        var zdiff=ContentSync.Diff(Root,zServer,zp,zidx);
        var zr=ContentSync.Apply(Root,zServer,zp,zidx,zdiff,CancellationToken.None,null,delegate(ContentItem it){byte[] big=new byte[zd.Length+2];Array.Copy(zd,big,zd.Length);big[zd.Length]=(byte)'x';big[zd.Length+1]=(byte)'y';return big;});
        That(zr.Length==1&&!zr[0].Ok&&zr[0].Error!=null&&zr[0].Error.Contains("大小"),"override bytes with wrong size fail the item");
        That(!File.Exists(Path.Combine(zGame,"config","bad-size.txt"))&&!File.Exists(BaselineFile(zServer,zRel))&&NoTemp(zGame),"failed size check leaves no file, temp or baseline");

        // Mixed isolation
        var p=NewProfile("Iso");
        string gameDir=Library.Game(Root,p);string server="srv-iso";string rel="r2-iso";string basePath=BaselineFile(server,rel);
        byte[] g1=B("good-one"),g2=B("good-two"),bdDecl=B("declared-data"),badShaData=B("tampered-data"),never=B("never-data");
        // declared-data and tampered-data must be same length
        That(bdDecl.Length==badShaData.Length,"test payload sizes equal");
        var good1=CI("good-1","config","config/good1.txt",g1);
        var badDl=CI("bad-download","config","config/bad.txt",B("declared-bad"));
        var good2=CI("good-2","files","scripts/good2.zs",g2);
        var badSha=CI("bad-sha","config","config/badsha.txt",bdDecl);
        var badTrav=CI("bad-trav","files","../escape.txt",B("escape-data"));
        var badUrl=CIAt("bad-url","config","config/badurl.txt",B("badurl"),"http://github.com/x");
        var badKind=CI("bad-kind","mods","mods/bad.jar",B("badkind"));
        var notChosen=CI("not-chosen","config","config/unchosen.txt",never);
        var idx=ManualIndex(rel,good1,badDl,good2,badSha,badTrav,badUrl,badKind,notChosen);
        WriteBytes(Path.Combine(gameDir,"config","bad.txt"),B("OLD-BAD"));
        WriteBytes(Path.Combine(gameDir,"config","badsha.txt"),B("OLD-SHA"));
        WriteBytes(Path.Combine(gameDir,"options.txt"),B("opt-iso"));
        WriteBytes(Path.Combine(gameDir,"mods","pre.jar"),B("mod-iso"));
        var chosen=new ContentChange[]{
            Ch(good1,ContentSync.StateAdded,true,Path.Combine(gameDir,"config","good1.txt")),
            Ch(badDl,ContentSync.StateAdded,true,Path.Combine(gameDir,"config","bad.txt")),
            Ch(good2,ContentSync.StateAdded,true,Path.Combine(gameDir,"scripts","good2.zs")),
            Ch(badSha,ContentSync.StateAdded,true,Path.Combine(gameDir,"config","badsha.txt")),
            Ch(badTrav,ContentSync.StateAdded,true,Path.Combine(gameDir,"config","bad-trav.txt")),
            Ch(badUrl,ContentSync.StateAdded,true,Path.Combine(gameDir,"config","badurl.txt")),
            Ch(badKind,ContentSync.StateAdded,true,Path.Combine(gameDir,"mods","bad.jar.txt"))
        };
        int notChosenCalls=0,urlCalls=0,travCalls=0,kindCalls=0,good1Calls=0,good2Calls=0;
        var res=ContentSync.Apply(Root,server,p,idx,chosen,CancellationToken.None,null,delegate(ContentItem it){
            if(it.Id=="good-1"){good1Calls++;return g1;}
            if(it.Id=="good-2"){good2Calls++;return g2;}
            if(it.Id=="bad-download")throw new IOException("simulated download failure");
            if(it.Id=="bad-sha")return badShaData;
            if(it.Id=="bad-trav"){travCalls++;}
            if(it.Id=="bad-url"){urlCalls++;}
            if(it.Id=="bad-kind"){kindCalls++;}
            if(it.Id=="not-chosen"){notChosenCalls++;}
            throw new IOException("unexpected fetch "+it.Id);
        });
        That(res.Length==chosen.Length,"Apply returns a result for every chosen change");
        bool refs=true;for(int i=0;i<chosen.Length;i++)if(!Object.ReferenceEquals(res[i].Change,chosen[i]))refs=false;
        That(refs,"isolation results keep chosen references");
        That(res[0].Ok&&res[0].Error==null&&ReadBytes(Path.Combine(gameDir,"config","good1.txt")).SequenceEqual(g1),"valid item before failed item succeeds");
        That(!res[1].Ok&&res[1].Error!=null&&res[1].Error.Contains("simulated download failure")&&ReadBytes(Path.Combine(gameDir,"config","bad.txt")).SequenceEqual(B("OLD-BAD")),"download failure is isolated and leaves existing target untouched");
        That(res[2].Ok&&res[2].Error==null&&ReadBytes(Path.Combine(gameDir,"scripts","good2.zs")).SequenceEqual(g2),"valid item after failed item succeeds");
        That(!res[3].Ok&&res[3].Error!=null&&res[3].Error.Contains("sha256")&&ReadBytes(Path.Combine(gameDir,"config","badsha.txt")).SequenceEqual(B("OLD-SHA")),"hash mismatch is isolated and leaves existing target untouched");
        That(!res[4].Ok&&res[4].Error!=null&&res[4].Error.Contains("穿越")&&!File.Exists(Path.Combine(Library.Folder(Root,p.id),"escape.txt")),"path traversal item rejected without writing outside game dir");
        That(!res[5].Ok&&res[5].Error!=null&&res[5].Error.Contains("必须使用 HTTPS"),"invalid item URL rejected before download");
        That(!res[6].Ok&&res[6].Error!=null&&res[6].Error.Contains("kind 无效")&&!File.Exists(Path.Combine(gameDir,"mods","bad.jar")),"invalid item kind rejected without writing");
        That(travCalls==0&&urlCalls==0&&kindCalls==0,"invalid items never reach fetchOverride");
        That(res[0].Error==null&&res[2].Error==null&&good1Calls==1&&good2Calls==1,"only valid items are fetched once");
        That(notChosenCalls==0&&!File.Exists(Path.Combine(gameDir,"config","unchosen.txt")),"unchosen items are neither fetched nor written");
        var ib=ReadBaselineMap(basePath);
        That(ib.Count==2&&ib.ContainsKey("good-1")&&ib.ContainsKey("good-2")&&!ib.ContainsKey("bad-download")&&!ib.ContainsKey("bad-sha"),"baseline records only succeeded chosen items");
        That(FindBackups(p,"config/bad.txt").Length==0&&FindBackups(p,"config/badsha.txt").Length==0,"failed items get no backup files");
        That(ReadBytes(Path.Combine(gameDir,"options.txt")).SequenceEqual(B("opt-iso"))&&ReadBytes(Path.Combine(gameDir,"mods","pre.jar")).SequenceEqual(B("mod-iso")),"isolation failure leaves options.txt and mods untouched");
        That(NoTemp(gameDir)&&NoTemp(Path.Combine(Root,"server-manifests")),"no temporary files remain after isolated failures");
    }

    static void TestBackupNoOverwrite(){
        Section("Apply backup non-overwrite");
        var p=NewProfile("BackupOnce");
        string gameDir=Library.Game(Root,p);string server="srv-bak";string rel="r2-bak";
        byte[] b1=B("new-one"),b2=B("new-two");
        var it1=CI("bak","config","config/b.txt",b1);
        var idx1=ManualIndex(rel,it1);
        string local=Path.Combine(gameDir,"config","b.txt");
        WriteBytes(local,B("orig-local"));
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string folder=Library.Folder(Root,p.id);
        var epochs=new List<string>();
        for(int k=0;k<60;k++){
            string ep=(now+k).ToString(Inv);epochs.Add(ep);
            WriteBytes(Path.Combine(folder,"history",ep+"-config","config","b.txt"),B("KEEP-"+ep));
        }
        var r1=ContentSync.Apply(Root,server,p,idx1,new ContentChange[]{Ch(it1,ContentSync.StateAdded,true,local)},CancellationToken.None,null,delegate(ContentItem it){return b1;});
        That(r1.Length==1&&r1[0].Ok&&ReadBytes(local).SequenceEqual(b1),"apply replaces existing file when backup already exists");
        bool intact=true;
        for(int k=0;k<epochs.Count;k++){
            string bp=Path.Combine(folder,"history",epochs[k]+"-config","config","b.txt");
            if(!File.Exists(bp)||!ReadBytes(bp).SequenceEqual(B("KEEP-"+epochs[k])))intact=false;
        }
        That(intact,"existing backup files are never overwritten");
        var it2=CI("bak","config","config/b.txt",b2);
        var idx2=ManualIndex(rel,it2);
        var d2=ContentSync.Diff(Root,server,p,idx2);
        That(d2.Length==1&&d2[0].State==ContentSync.StateUpdate,"second change detected as update against baseline");
        var r2=ContentSync.Apply(Root,server,p,idx2,d2,CancellationToken.None,null,delegate(ContentItem it){return b2;});
        That(r2.Length==1&&r2[0].Ok&&ReadBytes(local).SequenceEqual(b2),"second apply replaces target with new bytes");
        bool intact2=true;
        for(int k=0;k<epochs.Count;k++){
            string bp=Path.Combine(folder,"history",epochs[k]+"-config","config","b.txt");
            if(!File.Exists(bp)||!ReadBytes(bp).SequenceEqual(B("KEEP-"+epochs[k])))intact2=false;
        }
        That(intact2,"pre-existing backups remain intact after another update");
        var all=FindBackups(p,"config/b.txt");
        bool anyNew=false;
        foreach(string f in all){bool pre=false;foreach(string ep in epochs)if(f.Replace('\\','/').Contains("/"+ep+"-config/"))pre=true;if(!pre)anyNew=true;}
        That(all.Length>=epochs.Count,"backup directory still contains every pre-existing backup");
        if(anyNew)Console.WriteLine("NOTE new backup epoch created");
    }

    static void TestCancellation(){
        Section("Apply cancellation");
        var p=NewProfile("Cancel");
        string gameDir=Library.Game(Root,p);string server="srv-cancel";string rel="r2-cancel";string basePath=BaselineFile(server,rel);
        byte[] ca=B("cancel-a"),cb=B("cancel-b");
        var ia=CI("ca","config","config/a.txt",ca);
        var ib=CI("cb","config","config/b.txt",cb);
        var idx=ManualIndex(rel,ia,ib);
        WriteBytes(Path.Combine(gameDir,"options.txt"),B("opt-cancel"));
        WriteBytes(Path.Combine(gameDir,"config","existing.txt"),B("keep-cancel"));
        string seed=Snapshot(gameDir);
        var chosen=new ContentChange[]{Ch(ia,ContentSync.StateAdded,true,null),Ch(ib,ContentSync.StateAdded,true,null)};

        using(var cts=new CancellationTokenSource()){
            cts.Cancel();int calls=0;
            bool oce=RejectsOce(delegate{ContentSync.Apply(Root,server,p,idx,chosen,cts.Token,null,delegate(ContentItem it){calls++;return ca;});});
            That(oce&&calls==0,"pre-cancelled Apply throws OperationCanceledException before fetching");
            That(Snapshot(gameDir)==seed&&!File.Exists(basePath),"pre-cancelled Apply writes nothing");
        }
        using(var cts=new CancellationTokenSource()){
            int calls=0;
            bool oce=RejectsOce(delegate{ContentSync.Apply(Root,server,p,idx,chosen,cts.Token,null,delegate(ContentItem it){calls++;if(it.Id=="cb")cts.Cancel();return it.Id=="ca"?ca:cb;});});
            That(oce&&calls==2,"cancellation during second download throws OperationCanceledException");
            That(Snapshot(gameDir)==seed&&!File.Exists(basePath),"download-phase cancellation removes temps and writes no file or baseline");
        }
        using(var cts=new CancellationTokenSource()){
            int calls=0;
            bool oce=RejectsOce(delegate{ContentSync.Apply(Root,server,p,idx,chosen,cts.Token,null,delegate(ContentItem it){calls++;cts.Cancel();return ca;});});
            That(oce&&calls==1,"cancellation inside first override fetch throws OperationCanceledException");
            That(Snapshot(gameDir)==seed&&!File.Exists(basePath),"cancellation after first fetch writes nothing");
        }
        using(var cts=new CancellationTokenSource()){
            int reports=0;
            Action<string,int> prog=delegate(string s,int v){reports++;if(reports==2)cts.Cancel();};
            bool oce=RejectsOce(delegate{ContentSync.Apply(Root,server,p,idx,chosen,cts.Token,prog,delegate(ContentItem it){return it.Id=="ca"?ca:cb;});});
            That(oce&&reports==2,"cancellation in final item progress stops before commit");
            That(Snapshot(gameDir)==seed&&!File.Exists(basePath),"cancellation after all downloads removes staged temps and writes nothing");
        }
        string backupDir=Path.Combine(Library.Folder(Root,p.id),"history");
        That(!Directory.Exists(backupDir),"cancelled applies create no history backup directory");
    }

    static void TestReparse(){
        Section("Apply reparse point protection");
        var p=NewProfile("Reparse");
        string gameDir=Library.Game(Root,p);string server="srv-reparse";string rel="r2-reparse";
        string outside=Path.Combine(Work,"outside-reparse");
        Directory.CreateDirectory(outside);
        string link=Path.Combine(gameDir,"config","link");
        Directory.CreateDirectory(Path.Combine(gameDir,"config"));
        int mk=RunCmd("mklink /J \""+link+"\" \""+outside+"\"");
        That(mk==0&&Directory.Exists(link)&&(File.GetAttributes(link)&FileAttributes.ReparsePoint)!=0,"test junction created");
        bool removed=false;
        try{
            byte[] data=B("evil-data");
            var it=CI("link-item","files","config/link/evil.txt",data);
            var idx=ManualIndex(rel,it);
            var ch=Ch(it,ContentSync.StateAdded,true,Path.Combine(gameDir,"config","link","evil.txt"));
            int calls=0;
            var res=ContentSync.Apply(Root,server,p,idx,new ContentChange[]{ch},CancellationToken.None,null,delegate(ContentItem x){calls++;return data;});
            That(res.Length==1&&!res[0].Ok&&res[0].Error!=null&&res[0].Error.Contains("重解析"),"target through junction is rejected");
            That(calls==0,"junction target rejected before download");
            That(Directory.GetFileSystemEntries(outside).Length==0&&!File.Exists(Path.Combine(outside,"evil.txt")),"junction target writes nothing outside game dir");
            That(!File.Exists(BaselineFile(server,rel)),"junction failure writes no baseline");
        }finally{
            int rc=RunCmd("rmdir \""+link+"\"");
            removed=(rc==0&&!Directory.Exists(link));
        }
        That(removed,"test junction removed");
    }

    static int Main(string[] args){
        try{Console.OutputEncoding=new UTF8Encoding(false);}catch{}
        try{
            if(args.Length<2)throw new Exception("usage: CheckContentSync <temp-dir> <station-fixture>");
            Work=Path.Combine(args[0],"work");
            if(Directory.Exists(Work))Directory.Delete(Work,true);
            Directory.CreateDirectory(Work);
            Root=Path.Combine(Work,"root");Directory.CreateDirectory(Root);
            Station=File.ReadAllBytes(args[1]);
            SampleIndexRaw=B(IdxJson(Release,5));SampleIndexSha=Sha256(SampleIndexRaw);SampleIndexSize=SampleIndexRaw.LongLength;
            TestManifest();
            TestManifestCache();
            TestUrls();
            TestIndex();
            TestFetchIndex();
            TestDiffAndApplyMain();
            TestLocalModifiedAndMissing();
            TestCorruptBaseline();
            TestHashesAndIsolation();
            TestBackupNoOverwrite();
            TestCancellation();
            TestReparse();
            Console.WriteLine("TOTAL_PASS="+n.ToString(Inv));
            Console.WriteLine("RESULT=PASS");
            return 0;
        }catch(Exception ex){
            Console.WriteLine("TOTAL_PASS="+n.ToString(Inv));
            Console.WriteLine("RESULT=FAIL");
            Console.WriteLine(ex.ToString());
            return 1;
        }
    }
}
}
