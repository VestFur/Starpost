using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Cache;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Starpost {
internal sealed class StationOffer {
    internal ServerPack Pack;
    internal string Path,Note;
    internal long Published;
    internal bool Changed;
    internal Action Accept;
    internal void Commit(){if(Accept!=null)Accept();}
}

public static partial class ServerManifest {
    // No arbitrary secondary fetch, owner-hosted assets, new installer or login scope.
    internal static ServerPack ParseStation(byte[] raw,string source) {
        Need(raw.Length>0&&raw.Length<=Max,"本群更新清单长度异常。");
        var obj=Decode(raw);
        Need(obj.ContainsKey("schema")&&object.Equals(obj["schema"],4)&&!obj.ContainsKey("ownerOrigin"),
            "本群更新仅支持服主清单第 4 版，不能改为直供。");
        string printable;
        var pack=Parse(source,CancellationToken.None,out printable,raw);
        Need(pack.Minecraft=="26.4.1"&&pack.Loader=="0.20.1"&&pack.Items.All(x=>x.Origin=="modrinth"||x.Origin=="github"),
            "本群更新不能切换游戏或加载器，不支持额外下载源。");
        return pack;
    }
}

internal static class StationFeed {
    internal const string Channel="starpost.r2-all.stable";
    internal const string Address="https://node.thsown.cfd/starpost/channel/stable.json";
    internal const string BaseHash="016EBC1AF863B6BDD33EF91846BE0F587F85372D63225C25DDDEB992D4215921";
    internal const string PublicKey="UlNBMQAMAAADAAAAgAEAAAAAAAAAAAAAAQABrjoio+zGVNycBLpWE5RtHK9/qZJL5DQTejSSaJpF/SM0+ffqmUzPEKRkuHFaLzLohQNSInEM+63eF3CMRnYNwNZfyB6/wb4t30h6FXXU5AbIwfZyfNTcYA2J9En1k5dY5/hc/HDvMXTgW4Ig+bngHO+wRgblafF1t6+J0k62uWkngVOhGHoQJoMbFkaM6De7BE6/9V2bIFbYBf6jmtFrRzPylGHm/wntRZIbqfQk6P9Rc5d/CgxtTBAxK2zcnLiudCINjIVjz7sVi8+mMb/uKLl3BH2Ci7jGDHMkHYZagX35uQ81hrNghwSooYBQBa1zjv9ZSACIAI0YTSekq92nIg/+7xkGaO8/GEOmtv/vrwM2/i7z8BPBpztpgRENuqTgh+7QflQJb8jo2QfJ9WUDdYBUkE5PzVD4yIIVQz1WY2bp3pkniadyw3Hqj7XLSFboMM5coeATpwg/eyK2O5S3TuAqq80R+T5y6V+761GPJYwCpipoIx+nNJy+EWicbR/V";
    internal static string Status {get{return "本群同步时检查签名清单 · 仅手动确认后应用 · 不更新程序";}}
    const int Limit=490000;
    static readonly object Sync=new object();
    static readonly byte[] Context=Encoding.ASCII.GetBytes(Channel);
    static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    const string Hold="无法核对已确认的本群更新记录。未降级，原游戏文件保留。";
    static void Need(bool ok){if(!ok)throw new InvalidDataException(Hold);}
    internal static long Now(){return DateTimeOffset.UtcNow.ToUnixTimeSeconds();}
    internal static byte[] Payload(long seq,long issued,long until,byte[] station){
        return Encoding.ASCII.GetBytes("starpost.feed/1\n"+Channel+"\n"+Address+"\n"+BaseHash+"\n"+
            seq.ToString(Inv)+"\n"+issued.ToString(Inv)+"\n"+until.ToString(Inv)+"\n"+Convert.ToBase64String(station));
    }
    internal static byte[] Wrap(byte[] body,byte[] signature){
        return Utf.GetBytes("{\"payload\":\""+Convert.ToBase64String(body)+"\",\"signature\":\""+Convert.ToBase64String(signature)+"\"}");
    }
    class Snapshot {
        internal ServerPack Pack;
        internal long Number,Issued,Until;
        internal byte[] Wire;
    }
    static string PublicIdentity {
        get {
#if STARPOST_FEED_LAB
            return StationLab.Public;
#else
            return PublicKey;
#endif
        }
    }
    static Snapshot Verify(byte[] wire,bool fresh) {
        Need(wire.Length>0&&wire.Length<=Limit);
        var envelope=new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=3}.Deserialize<Dictionary<string,string>>(Utf.GetString(wire));
        byte[] payload=Convert.FromBase64String(envelope["payload"]),signature=Convert.FromBase64String(envelope["signature"]);
        Need(signature.Length==384&&Wrap(payload,signature).SequenceEqual(wire));
        using(var key=CngKey.Import(Convert.FromBase64String(PublicIdentity),CngKeyBlobFormat.GenericPublicBlob))
        using(var rsa=new RSACng(key))Need(rsa.KeySize==3072&&rsa.VerifyData(payload,signature,HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
        var f=Utf.GetString(payload).Split('\n');Need(f.Length==8);
        long seq=long.Parse(f[4],Inv),issued=long.Parse(f[5],Inv),until=long.Parse(f[6],Inv);
        var bytes=Convert.FromBase64String(f[7]);
        Need(Payload(seq,issued,until,bytes).SequenceEqual(payload));
        Need(seq>0&&seq<=999999999999L&&issued>0&&issued<=Now()+300&&until>issued&&until-issued<=90L*86400);
        if(fresh)Need(until>Now());
        return new Snapshot{Pack=ServerManifest.ParseStation(bytes,Address),Wire=wire,Number=seq,Issued=issued,Until=until};
    }
    internal static void CheckPublication(byte[] wire){Verify(wire,true);}
    static void Ordinary(string path) {
        for(string p=System.IO.Path.GetFullPath(path);p!=null;p=System.IO.Path.GetDirectoryName(p)){
            try{Need((File.GetAttributes(p)&FileAttributes.ReparsePoint)==0);}
            catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
    }
    static byte[] Read(string file,int max) {
        Ordinary(file);
        using(var s=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Need(s.Length>0&&s.Length<=max);
            using(var b=new BinaryReader(s)){
                var a=b.ReadBytes((int)s.Length);Need(a.Length==s.Length);return a;
            }
        }
    }
    static string Folder(string root) {
        var path=System.IO.Path.Combine(root,"station-feed","r2-all-v1");Ordinary(path);return path;
    }
    // One immutable DPAPI-wrapped signed envelope per accepted sequence. Never select
    // an older item just because the highest one cannot be read.
    static Snapshot Previous(string dir,string builtIn) {
        byte[] raw=Read(builtIn,262144);
        Need(ServerManifest.RawStamp(raw)==BaseHash);
        string last=null;
        if(Directory.Exists(dir)){
            var files=Directory.GetFiles(dir,"*.ack").OrderByDescending(x=>x,StringComparer.Ordinal).ToArray();
            Need(files.All(x=>Regex.IsMatch(System.IO.Path.GetFileName(x),@"\A\d{12}-[A-F0-9]{64}\.ack\z")));
            last=files.FirstOrDefault();
        }
        if(last==null)return new Snapshot{Pack=ServerManifest.ParseStation(raw,builtIn)};
        var saved=Verify(ProtectedData.Unprotect(Read(last,Limit+65536),Context,DataProtectionScope.CurrentUser),false);
        Need(FileName(saved)==System.IO.Path.GetFileName(last));return saved;
    }
    static string FileName(Snapshot s){return s.Number.ToString("D12",Inv)+"-"+s.Pack.SourceStamp+".ack";}
    static byte[] Download(CancellationToken ct) {
        ct.ThrowIfCancellationRequested();
#if STARPOST_FEED_LAB
        string endpoint=StationLab.Url;
        Need(Regex.IsMatch(endpoint,@"\Ahttp://127\.0\.0\.1:[0-9]{4,5}/starpost/channel/stable\.json\z"));
#else
        string endpoint=Address;
#endif
        var request=(HttpWebRequest)WebRequest.Create(endpoint);
#if STARPOST_FEED_LAB
        request.Proxy=null;
#endif
        request.UserAgent="Starpost-Station/1";request.AllowAutoRedirect=false;request.CookieContainer=null;
        request.UseDefaultCredentials=false;request.Credentials=null;request.PreAuthenticate=false;
        request.CachePolicy=new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
        request.Timeout=6000;request.ReadWriteTimeout=6000;
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct)){
            timeout.CancelAfter(9000);
            using(timeout.Token.Register(request.Abort))
            using(var response=(HttpWebResponse)request.GetResponse()){
                Need(response.StatusCode==HttpStatusCode.OK&&response.ContentLength<=Limit);
                using(var stream=response.GetResponseStream())using(var output=new MemoryStream()){
                    var buf=new byte[8192];int n;
                    while((n=stream.Read(buf,0,buf.Length))>0){
                        timeout.Token.ThrowIfCancellationRequested();Need(output.Length+n<=Limit);output.Write(buf,0,n);
                    }
                    Need(response.ContentLength<0||output.Length==response.ContentLength);
                    return output.ToArray();
                }
            }
        }
    }

    static void Newer(string dir,Snapshot prev,Snapshot next) {
        Need(next.Number>prev.Number&&next.Issued>=prev.Issued&&next.Until>Now());
        if(next.Pack.SourceStamp!=prev.Pack.SourceStamp){
            Need(next.Pack.SourceStamp!=BaseHash&&next.Pack.Release!=prev.Pack.Release);
            Need(!Directory.Exists(dir)||Directory.GetFiles(dir,"*-"+next.Pack.SourceStamp+".ack").Length==0);
        }
    }
    static void Save(string dir,string builtIn,Snapshot prev,Snapshot next) {
        lock(Sync){
            Ordinary(dir);Directory.CreateDirectory(dir);Ordinary(dir);
            var gate=System.IO.Path.Combine(dir,"channel.lock");Ordinary(gate);
            using(new FileStream(gate,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None)){
                var latest=Previous(dir,builtIn);
                if(latest.Number==next.Number&&latest.Wire!=null&&latest.Wire.SequenceEqual(next.Wire))return;
                Need(latest.Number==prev.Number&&latest.Pack.SourceStamp==prev.Pack.SourceStamp);
                var verified=Verify(next.Wire,true);
                Newer(dir,latest,verified);
                var sealedBytes=ProtectedData.Protect(verified.Wire,Context,DataProtectionScope.CurrentUser);
                var temp=System.IO.Path.Combine(dir,Guid.NewGuid().ToString("N")+".part");
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    file.Write(sealedBytes,0,sealedBytes.Length);file.Flush(true);
                }
                Need(ProtectedData.Unprotect(Read(temp,Limit+65536),Context,DataProtectionScope.CurrentUser).SequenceEqual(verified.Wire));
                File.Move(temp,System.IO.Path.Combine(dir,FileName(verified)));
            }
        }
    }
    static string Diff(ServerPack prior,ServerPack next){
        var a=prior.Items.ToDictionary(x=>x.Project);var b=next.Items.ToDictionary(x=>x.Project);
        int added=b.Keys.Except(a.Keys).Count(),removed=a.Keys.Except(b.Keys).Count();
        int modified=b.Keys.Intersect(a.Keys).Count(k=>a[k].Sha256!=b[k].Sha256||a[k].Url!=b[k].Url||a[k].Side!=b[k].Side||
            !a[k].Requires.SequenceEqual(b[k].Requires)||!a[k].Conflicts.SequenceEqual(b[k].Conflicts));
        int locked=b.Keys.Count(k=>b[k].Required&&(!a.ContainsKey(k)||!a[k].Required));
        return "新增 "+added+"，移出 "+removed+"，换件或规则变化 "+modified+"，新必装 "+locked+"。";
    }
    internal static string Content(ServerPack prior,ServerPack next){
        var a=prior.Items.ToDictionary(x=>x.Project);var b=next.Items.ToDictionary(x=>x.Project);
        var rows=new List<string>();
        Action<string,IEnumerable<string>> row=(label,names)=>{
            var all=names.ToArray();if(all.Length==0)return;
            var text=String.Join("、",all.Take(3).Select(v=>v.Length>24?v.Substring(0,23)+"…":v));
            rows.Add(label+"   ·   "+text+(all.Length>3?" 等 "+all.Length+" 项":""));
        };
        row("新增",b.Keys.Except(a.Keys).Select(k=>b[k].Name));
        row("变更",b.Keys.Intersect(a.Keys).Where(k=>a[k].Sha256!=b[k].Sha256||a[k].Version!=b[k].Version||
            a[k].Name!=b[k].Name||a[k].Side!=b[k].Side||a[k].Url!=b[k].Url||
            !a[k].Requires.SequenceEqual(b[k].Requires)||!a[k].Conflicts.SequenceEqual(b[k].Conflicts)||
            !a[k].Provides.SequenceEqual(b[k].Provides)).Select(k=>b[k].Name));
        row("移出",a.Keys.Except(b.Keys).Select(k=>a[k].Name));
        return rows.Count==0?"本次签发未改变模组版本。":String.Join("\n",rows);
    }
    internal static string Bulletin(string root,string file,StationOffer offer){
        if(offer.Published==0&&offer.Pack.SourceStamp==BaseHash&&offer.Pack.Release=="r2-all")
            return "多人探索   ·   独立宝箱、传送石碑\n田园生活   ·   森罗厨房、车万女仆\n可选体验   ·   远景、沉浸脚步声、粒子雨雪";
        string dir=Folder(root);byte[] bytes=Read(file,262144);Need(ServerManifest.RawStamp(bytes)==BaseHash);
        var earlier=ServerManifest.ParseStation(bytes,file);
        var history=Directory.Exists(dir)?Directory.GetFiles(dir,"*.ack").OrderByDescending(x=>x,StringComparer.Ordinal).ToArray():new string[0];
        if(history.Length>1){
            var prior=Verify(ProtectedData.Unprotect(Read(history[1],Limit+65536),Context,DataProtectionScope.CurrentUser),false);
            Need(FileName(prior)==System.IO.Path.GetFileName(history[1]));earlier=prior.Pack;
        }
        return "对比 "+earlier.Release+"\n"+Content(earlier,offer.Pack);
    }
    static StationOffer Open(string root,string builtIn,bool check,CancellationToken ct) {
        ct.ThrowIfCancellationRequested();
        string dir;Snapshot old;
        try{dir=Folder(root);old=Previous(dir,builtIn);}
        catch{throw new InvalidDataException(Hold);}
        string label=old.Number==0?"使用内置清单":"使用上次确认的清单 #"+old.Number;
        var prior=new StationOffer{Pack=old.Pack,Published=old.Issued,Path=builtIn,Note=label+" · 未检查线上更新。"};
        if(!check)return prior;
        try{
            var candidate=Verify(Download(ct),true);
            ct.ThrowIfCancellationRequested();
            if(candidate.Number==old.Number&&old.Wire!=null&&old.Wire.SequenceEqual(candidate.Wire)){
                prior.Note=label+" · 已核对本群签名，暂无变化。";return prior;
            }
            Newer(dir,old,candidate);
            return new StationOffer{Pack=candidate.Pack,Published=candidate.Issued,Changed=true,Path=builtIn,
                Note="本群更新 #"+candidate.Number+" · 签名已核对 · "+new Uri(Address).Host+"\n"+
                    old.Pack.Release+" → "+candidate.Pack.Release+" · "+Diff(old.Pack,candidate.Pack)+"\n"+Content(old.Pack,candidate.Pack),
                Accept=delegate{
                    try{ct.ThrowIfCancellationRequested();Save(dir,builtIn,old,candidate);}
                    catch(OperationCanceledException){throw;}
                    catch{throw new InvalidDataException("未能提交本次更新。请重新核对本群清单，未替换已确认的版本。");}
                }};
        }catch(WebException e){
            var http=e.Response as HttpWebResponse;
            var missing=http!=null&&http.StatusCode==HttpStatusCode.NotFound;
            if(e.Response!=null)e.Response.Dispose();
            ct.ThrowIfCancellationRequested();
            prior.Note=label+(missing?" · 更新尚未发布（404）":http==null?" · 网络不可用，未核对更新":" · 更新站点暂不可用");
        }catch(OperationCanceledException){
            ct.ThrowIfCancellationRequested();prior.Note=label+" · 请求超时，未核对更新";
        }catch(IOException){
            ct.ThrowIfCancellationRequested();prior.Note=label+" · 下载中断，未核对更新";
        }catch{
            ct.ThrowIfCancellationRequested();prior.Note=label+" · 更新校验失败，已保留原版。";
        }
        return prior;
    }
    internal static StationOffer Current(string root,string builtInFile,CancellationToken ct){return Open(root,builtInFile,false,ct);}
    internal static StationOffer Fetch(string root,string builtInFile,CancellationToken ct){return Open(root,builtInFile,true,ct);}
    internal static bool Matches(string root,string builtInFile,string sourceHash){
        try{return Current(root,builtInFile,CancellationToken.None).Pack.SourceStamp==sourceHash;}catch{return false;}
    }
}
}
