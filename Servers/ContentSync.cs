using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Starpost {
// Content index (starpost.content/1) verification, per-profile difference
// calculation and confirmed atomic application. No background polling.
internal static class ContentSync {
    internal const string Schema="starpost.content/1";
    internal const string StateAdded="added";
    internal const string StateUpdate="update";
    internal const string StateMissing="missing";
    internal const string StateLocalModified="local-modified";
    internal const int MaxIndexBytes=4*1024*1024;
    internal const long MaxItemBytes=1073741824L;
    internal const int MaxItems=1024;
    internal const int MaxRedirects=3;
    static readonly string[] AllowedHosts=new string[]{"github.com","objects.githubusercontent.com","cdn.modrinth.com"};
    static readonly string[] AllowedRoots=new string[]{"config","defaultconfigs","kubejs","scripts","resourcepacks","shaderpacks"};
    static readonly string[] ReservedNames=new string[]{"con","prn","aux","nul","com1","com2","com3","com4","com5","com6","com7","com8","com9","lpt1","lpt2","lpt3","lpt4","lpt5","lpt6","lpt7","lpt8","lpt9"};
    static readonly UTF8Encoding Utf=new UTF8Encoding(false,true);
    static readonly CultureInfo Inv=CultureInfo.InvariantCulture;
    static readonly string Sep=Path.DirectorySeparatorChar.ToString();
    const int ConnectTimeoutMs=30000,ReadTimeoutMs=60000,IndexTotalTimeoutMs=60000,ItemTotalTimeoutMs=1800000;
    const int MaxBaselineBytes=4*1024*1024;

    internal sealed class ContentItem {
        internal string Kind,Id,Name,Target,Url,Sha1,Sha256,Sha512;
        internal long Size;
    }
    internal sealed class ContentIndex {
        internal string Release;
        internal long Seq;
        internal string Sha256;
        internal ContentItem[] Items;
    }
    internal sealed class ContentChange {
        internal ContentItem Item;
        internal string State;
        internal bool Selected;
        internal string LocalPath;
    }
    internal sealed class ApplyResult {
        internal ContentChange Change;
        internal bool Ok;
        internal string Error;
    }
    sealed class Staged {
        internal ContentItem Item;
        internal string Target;
        internal string Temp;
        internal ApplyResult Result;
        internal bool Moved;
    }

    static void Need(bool ok,string why){if(!ok)throw new InvalidDataException(why);}
    static string Hex(byte[] raw){
        var sb=new StringBuilder(raw.Length*2);
        for(int i=0;i<raw.Length;i++)sb.Append(raw[i].ToString("x2",Inv));
        return sb.ToString();
    }
    static bool IsHexChar(char c){return (c>='0'&&c<='9')||(c>='a'&&c<='f')||(c>='A'&&c<='F');}
    static bool IsHex(string s,int len){
        if(s==null||s.Length!=len)return false;
        for(int i=0;i<s.Length;i++)if(!IsHexChar(s[i]))return false;
        return true;
    }
    static bool SameDigest(string a,string b){
        return a!=null&&b!=null&&String.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    }
    static bool HasControl(string s){
        if(s==null)return false;
        for(int i=0;i<s.Length;i++)if(Char.IsControl(s[i]))return true;
        return false;
    }
    static bool IsKind(string kind){
        return kind=="config"||kind=="resourcepack"||kind=="shaderpack"||kind=="files";
    }
    static bool IsReleaseOk(string release){
        if(String.IsNullOrEmpty(release)||release.Length>64||release=="."||release=="..")return false;
        for(int i=0;i<release.Length;i++){
            char c=release[i];
            bool ok=(c>='A'&&c<='Z')||(c>='a'&&c<='z')||(c>='0'&&c<='9')||c=='.'||c=='_'||c=='-';
            if(!ok)return false;
        }
        return true;
    }
    static bool IsServerIdOk(string id){
        if(String.IsNullOrEmpty(id)||id.Length>128||id=="."||id=="..")return false;
        if(id[0]==' '||id[id.Length-1]==' '||id[id.Length-1]=='.')return false;
        if(id.IndexOfAny(Path.GetInvalidFileNameChars())>=0)return false;
        for(int i=0;i<id.Length;i++)if(Char.IsControl(id[i]))return false;
        return true;
    }
    static string ReqText(Dictionary<string,object> map,string key){
        object value;
        Need(map.TryGetValue(key,out value)&&value is string,"内容索引缺少字段或字段类型无效："+key+"。");
        return (string)value;
    }
    static long ReqNum(Dictionary<string,object> map,string key){
        object value;
        Need(map.TryGetValue(key,out value)&&value!=null,"内容索引缺少字段 "+key+"。");
        if(value is int)return (int)value;
        if(value is long)return (long)value;
        if(value is decimal){
            decimal d=(decimal)value;
            Need(d==Decimal.Truncate(d)&&d>=Int64.MinValue&&d<=Int64.MaxValue,"内容索引数字字段无效 "+key+"。");
            return (long)d;
        }
        if(value is double){
            double d=(double)value;
            Need(!Double.IsNaN(d)&&!Double.IsInfinity(d)&&d==Math.Truncate(d)&&d>=Int64.MinValue&&d<=Int64.MaxValue,"内容索引数字字段无效 "+key+"。");
            return (long)d;
        }
        throw new InvalidDataException("内容索引数字字段无效 "+key+"。");
    }

    internal static void ValidateUrl(string url){
        Need(!String.IsNullOrEmpty(url),"内容地址为空。");
        Need(url.Length<=2048,"内容地址过长。");
        for(int i=0;i<url.Length;i++){
            char c=url[i];
            Need(c>=0x21&&c<=0x7e,"内容地址含有无效字符。");
            Need(c!='\\',"内容地址不可包含反斜杠。");
        }
        Uri uri;
        Need(Uri.TryCreate(url,UriKind.Absolute,out uri),"内容地址格式无效。");
        Need(String.Equals(uri.Scheme,"https",StringComparison.OrdinalIgnoreCase),"内容地址必须使用 HTTPS。");
        Need(String.IsNullOrEmpty(uri.UserInfo),"内容地址不可包含用户信息。");
        Need(String.IsNullOrEmpty(uri.Fragment),"内容地址不可包含片段。");
        Need(uri.Port==443,"内容地址只允许使用 HTTPS 默认端口。");
        bool allowed=false;
        for(int i=0;i<AllowedHosts.Length;i++)if(String.Equals(uri.Host,AllowedHosts[i],StringComparison.OrdinalIgnoreCase)){allowed=true;break;}
        Need(allowed,"内容地址的主机不在白名单内。");
    }

    static void ValidateTarget(string kind,string target){
        Need(!String.IsNullOrEmpty(target)&&target.Length<=512,"内容索引项目 target 无效。");
        Need(target.IndexOf('\\')<0,"内容索引项目 target 不可包含反斜杠。");
        Need(target.IndexOf('%')<0,"内容索引项目 target 不可包含编码字符。");
        Need(target.IndexOf(':')<0,"内容索引项目 target 不可包含冒号或盘符。");
        Need(target[0]!='/',"内容索引项目 target 不可为绝对路径。");
        for(int i=0;i<target.Length;i++){
            char c=target[i];
            Need(c>=0x20&&c!=0x7f,"内容索引项目 target 含控制字符。");
            Need(c!='<'&&c!='>'&&c!='"'&&c!='|'&&c!='?'&&c!='*',"内容索引项目 target 含无效字符。");
        }
        string[] parts=target.Split('/');
        Need(parts.Length>=2,"内容索引项目 target 必须位于允许目录内的文件。");
        for(int i=0;i<parts.Length;i++){
            string seg=parts[i];
            Need(seg.Length>0,"内容索引项目 target 含空路径段。");
            Need(seg!="."&&seg!="..","内容索引项目 target 含路径穿越。");
            Need(seg[0]!=' '&&seg[seg.Length-1]!=' '&&seg[seg.Length-1]!='.',"内容索引项目 target 路径段无效。");
            string low=seg.ToLowerInvariant();
            Need(low!="options.txt"&&low!="server.bin","内容索引项目 target 指向禁止写入的文件。");
            Need(low!="saves"&&low!="logs"&&low!="screenshots","内容索引项目 target 指向禁止写入的目录。");
            string stem=low;int dot=stem.IndexOf('.');if(dot>=0)stem=stem.Substring(0,dot);
            Need(Array.IndexOf(ReservedNames,stem)<0,"内容索引项目 target 路径段为保留设备名。");
        }
        string root=parts[0].ToLowerInvariant();
        Need(Array.IndexOf(AllowedRoots,root)>=0,"内容索引项目 target 不在允许的目录内。");
        if(kind=="resourcepack")Need(root=="resourcepacks","resourcepack 只能写入 resourcepacks/。");
        else if(kind=="shaderpack")Need(root=="shaderpacks","shaderpack 只能写入 shaderpacks/。");
        else if(kind=="config")Need(root=="config"||root=="defaultconfigs","config 只能写入 config/ 或 defaultconfigs/。");
    }

    static void CheckId(string id){
        Need(!String.IsNullOrEmpty(id)&&id.Length<=256&&id.Trim().Length>0,"内容索引项目 id 无效。");
        Need(!HasControl(id),"内容索引项目 id 无效。");
    }

    static void ValidateItemFields(string kind,string id,string name,string target,string url,long size,string sha256,string sha1,string sha512){
        Need(IsKind(kind),"内容索引项目 kind 无效。");
        CheckId(id);
        Need(!String.IsNullOrWhiteSpace(name)&&name.Length<=512&&!HasControl(name),"内容索引项目 name 无效。");
        ValidateTarget(kind,target);
        ValidateUrl(url);
        Need(size>=1&&size<=MaxItemBytes,"内容索引项目 size 超出允许范围。");
        Need(IsHex(sha256,64),"内容索引项目 sha256 无效。");
        if(sha1!=null)Need(IsHex(sha1,40),"内容索引项目 sha1 无效。");
        if(sha512!=null)Need(IsHex(sha512,128),"内容索引项目 sha512 无效。");
    }
    internal static void ValidateItem(ContentItem it){
        Need(it!=null,"内容同步项为空。");
        ValidateItemFields(it.Kind,it.Id,it.Name,it.Target,it.Url,it.Size,it.Sha256,it.Sha1,it.Sha512);
    }
    static ContentItem ParseItem(Dictionary<string,object> m){
        string kind=ReqText(m,"kind"),id=ReqText(m,"id"),name=ReqText(m,"name"),target=ReqText(m,"target"),url=ReqText(m,"url");
        long size=ReqNum(m,"size");
        string sha256=ReqText(m,"sha256"),sha1=null,sha512=null;
        if(m.ContainsKey("sha1"))sha1=ReqText(m,"sha1");
        if(m.ContainsKey("sha512"))sha512=ReqText(m,"sha512");
        ValidateItemFields(kind,id,name,target,url,size,sha256,sha1,sha512);
        return new ContentItem{Kind=kind,Id=id,Name=name,Target=target,Url=url,Size=size,Sha1=sha1,Sha256=sha256,Sha512=sha512};
    }

    static string Sha256Hex(byte[] raw){
        using(var sha=SHA256.Create())return Hex(sha.ComputeHash(raw));
    }

    internal static ContentIndex VerifyIndex(byte[] raw,string expectedSha256,long expectedSize,long expectedSeq,string expectedRelease){
        Need(raw!=null,"内容索引为空。");
        Need(expectedSize>=1&&expectedSize<=MaxIndexBytes,"内容索引大小超出允许范围。");
        Need(raw.LongLength==expectedSize,"内容索引大小不符。");
        Need(IsHex(expectedSha256,64),"内容索引摘要无效。");
        Need(expectedSeq>=1,"内容索引序号无效。");
        Need(IsReleaseOk(expectedRelease),"内容索引所属群发布标识无效。");
        string actual=Sha256Hex(raw);
        Need(SameDigest(actual,expectedSha256),"内容索引摘要不符。");
        string text;
        try{text=Utf.GetString(raw);}catch(DecoderFallbackException){throw new InvalidDataException("内容索引不是有效的 UTF-8。");}
        object parsed;
        try{parsed=new JavaScriptSerializer{MaxJsonLength=MaxIndexBytes+1024,RecursionLimit=16}.DeserializeObject(text);}
        catch{throw new InvalidDataException("内容索引格式无效。");}
        var map=parsed as Dictionary<string,object>;
        Need(map!=null,"内容索引不是对象。");
        string schema=ReqText(map,"schema");
        Need(schema==Schema,"内容索引版本不受支持。");
        string release=ReqText(map,"release");
        Need(String.Equals(release,expectedRelease,StringComparison.Ordinal),"内容索引 release 与随服清单不一致。");
        long seq=ReqNum(map,"seq");
        Need(seq==expectedSeq&&seq>=1,"内容索引 seq 与随服清单不一致。");
        if(map.ContainsKey("generatedAt"))Need(ReqNum(map,"generatedAt")>=0,"内容索引 generatedAt 无效。");
        object itemsObj;
        Need(map.TryGetValue("items",out itemsObj)&&itemsObj is object[] ,"内容索引缺少 items 数组。");
        var arr=(object[])itemsObj;
        Need(arr.Length<=MaxItems,"内容索引项目过多。");
        var ids=new HashSet<string>(StringComparer.Ordinal);
        var items=new List<ContentItem>();
        foreach(object o in arr){
            var im=o as Dictionary<string,object>;
            Need(im!=null,"内容索引项目格式无效。");
            ContentItem it=ParseItem(im);
            Need(ids.Add(it.Id),"内容索引项目 id 重复："+it.Id+"。");
            items.Add(it);
        }
        return new ContentIndex{Release=release,Seq=seq,Sha256=actual,Items=items.ToArray()};
    }

    internal static ContentIndex FetchIndex(string url,string sha256,long size,long seq,string release,CancellationToken ct){
        return FetchIndex(url,sha256,size,seq,release,ct,null);
    }
    internal static ContentIndex FetchIndex(string url,string sha256,long size,long seq,string release,CancellationToken ct,Func<string,byte[]> fetchOverride){
        ValidateUrl(url);
        ct.ThrowIfCancellationRequested();
        Need(size>=1&&size<=MaxIndexBytes,"内容索引大小超出允许范围。");
        Need(IsHex(sha256,64),"内容索引摘要无效。");
        Need(seq>=1,"内容索引序号无效。");
        Need(IsReleaseOk(release),"内容索引所属群发布标识无效。");
        byte[] raw;
        if(fetchOverride!=null){
            raw=fetchOverride(url);
            Need(raw!=null,"内容索引下载结果为空。");
        }else{
            using(var ms=new MemoryStream((int)size)){
                DownloadTo(url,size,ms,ct,IndexTotalTimeoutMs);
                raw=ms.ToArray();
            }
        }
        ct.ThrowIfCancellationRequested();
        return VerifyIndex(raw,sha256,size,seq,release);
    }

    static string DescribeWebError(WebException we){
        try{
            var resp=we.Response as HttpWebResponse;
            if(resp!=null)return "HTTP "+((int)resp.StatusCode).ToString(Inv);
        }catch{}
        return we.Status.ToString();
    }
    static void DownloadTo(string url,long expectedSize,Stream dest,CancellationToken ct,int totalTimeoutMs){
        ValidateUrl(url);
        ct.ThrowIfCancellationRequested();
        string current=url;
        int redirects=0;
        using(var linked=CancellationTokenSource.CreateLinkedTokenSource(ct)){
            if(totalTimeoutMs>0)linked.CancelAfter(totalTimeoutMs);
            while(true){
                if(ct.IsCancellationRequested)throw new OperationCanceledException(ct);
                if(linked.IsCancellationRequested)throw new IOException("内容下载超时。");
                Uri currentUri=new Uri(current);
                HttpWebRequest req=(HttpWebRequest)WebRequest.Create(currentUri);
                req.Method="GET";
                req.AllowAutoRedirect=false;
                req.AutomaticDecompression=DecompressionMethods.None;
                req.UserAgent="StarpostContent/1";
                req.Timeout=ConnectTimeoutMs;
                req.ReadWriteTimeout=ReadTimeoutMs;
                req.KeepAlive=false;
                var request=req;
                using(linked.Token.Register(delegate{try{request.Abort();}catch{}})){
                    HttpWebResponse resp=null;
                    try{
                        try{resp=(HttpWebResponse)req.GetResponse();}
                        catch(WebException we){
                            if(ct.IsCancellationRequested)throw new OperationCanceledException(ct);
                            if(linked.IsCancellationRequested)throw new IOException("内容下载超时。",we);
                            try{if(we.Response!=null)we.Response.Close();}catch{}
                            throw new IOException("内容下载失败："+DescribeWebError(we),we);
                        }
                        int code=(int)resp.StatusCode;
                        if(code==301||code==302||code==303||code==307||code==308){
                            string location=resp.Headers["Location"];
                            resp.Close();resp=null;
                            if(redirects>=MaxRedirects)throw new InvalidDataException("内容下载重定向次数超过上限。");
                            if(String.IsNullOrEmpty(location))throw new InvalidDataException("内容下载重定向地址缺失。");
                            Uri next;
                            if(!Uri.TryCreate(currentUri,location,out next))throw new InvalidDataException("内容下载重定向地址无效。");
                            ValidateUrl(next.AbsoluteUri);
                            current=next.AbsoluteUri;
                            redirects++;
                            continue;
                        }
                        if(code!=200)throw new IOException("内容下载返回 HTTP "+code.ToString(Inv)+"。");
                        if(resp.ContentLength>=0&&resp.ContentLength!=expectedSize)throw new InvalidDataException("内容下载大小不符。");
                        Stream src=resp.GetResponseStream();
                        if(src==null)throw new IOException("内容下载响应为空。");
                        byte[] buf=new byte[81920];
                        long total=0;
                        try{
                            while(true){
                                if(ct.IsCancellationRequested)throw new OperationCanceledException(ct);
                                if(linked.IsCancellationRequested)throw new IOException("内容下载超时。");
                                int n;
                                try{n=src.Read(buf,0,buf.Length);}
                                catch(WebException ex){
                                    if(ct.IsCancellationRequested)throw new OperationCanceledException(ct);
                                    if(linked.IsCancellationRequested)throw new IOException("内容下载超时。",ex);
                                    throw new IOException("内容下载中断。",ex);
                                }
                                catch(IOException ex){
                                    if(ct.IsCancellationRequested)throw new OperationCanceledException(ct);
                                    if(linked.IsCancellationRequested)throw new IOException("内容下载超时。",ex);
                                    throw;
                                }
                                if(n<=0)break;
                                total+=n;
                                if(total>expectedSize)throw new InvalidDataException("内容下载超出预期大小。");
                                dest.Write(buf,0,n);
                            }
                        }finally{src.Dispose();}
                        if(ct.IsCancellationRequested)throw new OperationCanceledException(ct);
                        if(linked.IsCancellationRequested)throw new IOException("内容下载超时。");
                        if(total!=expectedSize)throw new InvalidDataException("内容下载大小不符。");
                        return;
                    }finally{
                        if(resp!=null){try{resp.Close();}catch{}}
                    }
                }
            }
        }
    }

    internal static ContentChange[] Diff(string gameRoot,string serverId,GameProfile profile,ContentIndex index){
        Need(index!=null,"内容索引为空。");
        Need(IsReleaseOk(index.Release),"内容索引所属群发布标识无效。");
        string gameDir=Library.Game(gameRoot,profile);
        string baselineFile=BaselinePath(gameRoot,serverId,index.Release);
        Dictionary<string,string> baseline=ReadBaseline(baselineFile);
        var changes=new List<ContentChange>();
        ContentItem[] items=index.Items??new ContentItem[0];
        foreach(ContentItem it in items){
            ValidateItem(it);
            string local=ResolveGameTarget(gameDir,it.Target);
            bool exists=File.Exists(local);
            string state;
            if(baseline==null){
                state=StateAdded;
            }else{
                string baseHash;
                if(!baseline.TryGetValue(it.Id,out baseHash)){
                    state=StateAdded;
                }else if(!exists){
                    state=StateMissing;
                }else{
                    string hash=null;
                    try{hash=ComputeFileSha256(local);}
                    catch(IOException){hash=null;}
                    catch(UnauthorizedAccessException){hash=null;}
                    if(hash==null||!SameDigest(hash,baseHash))state=StateLocalModified;
                    else if(!SameDigest(it.Sha256,baseHash))state=StateUpdate;
                    else continue;
                }
            }
            changes.Add(new ContentChange{Item=it,State=state,Selected=state!=StateLocalModified,LocalPath=local});
        }
        return changes.ToArray();
    }

    internal static ApplyResult[] Apply(string gameRoot,string serverId,GameProfile profile,ContentIndex index,ContentChange[] chosen,CancellationToken ct,Action<string,int> progress){
        return Apply(gameRoot,serverId,profile,index,chosen,ct,progress,null);
    }
    internal static ApplyResult[] Apply(string gameRoot,string serverId,GameProfile profile,ContentIndex index,ContentChange[] chosen,CancellationToken ct,Action<string,int> progress,Func<ContentItem,byte[]> fetchOverride){
        if(chosen==null)throw new ArgumentNullException("chosen");
        Need(index!=null,"内容索引为空。");
        Need(IsReleaseOk(index.Release),"内容索引所属群发布标识无效。");
        Need(IsServerIdOk(serverId),"服务器编号无效。");
        var results=new ApplyResult[chosen.Length];
        var staged=new List<Staged>();
        var createdDirs=new List<string>();
        try{
            string gameDir=Library.Game(gameRoot,profile);
            string baselineFile=BaselinePath(gameRoot,serverId,index.Release);
            string epoch=DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(Inv);
            for(int i=0;i<chosen.Length;i++){
                ct.ThrowIfCancellationRequested();
                ContentChange ch=chosen[i];
                var res=new ApplyResult{Change=ch};
                results[i]=res;
                if(ch==null){res.Ok=false;res.Error="同步项为空。";continue;}
                try{
                    ContentItem it=ch.Item;
                    ValidateItem(it);
                    string target=ResolveGameTarget(gameDir,it.Target);
                    ct.ThrowIfCancellationRequested();
                    string temp=StageItem(it,target,gameDir,ct,fetchOverride,createdDirs);
                    staged.Add(new Staged{Item=it,Target=target,Temp=temp,Result=res});
                    res.Ok=true;
                    Report(progress,it.Name,(int)(((i+1L)*100L)/chosen.Length));
                }catch(OperationCanceledException){throw;}
                catch(Exception ex){
                    if(ct.IsCancellationRequested)throw new OperationCanceledException(ct);
                    res.Ok=false;res.Error=MessageOf(ex);
                }
                if(ct.IsCancellationRequested)throw new OperationCanceledException(ct);
            }
            ct.ThrowIfCancellationRequested();
            Dictionary<string,string> merged=ReadBaseline(baselineFile);
            if(merged==null)merged=new Dictionary<string,string>(StringComparer.Ordinal);
            int committed=0;
            foreach(Staged st in staged){
                if(committed==0)ct.ThrowIfCancellationRequested();
                try{
                    string target=ResolveGameTarget(gameDir,st.Item.Target);
                    Need(String.Equals(target,st.Target,StringComparison.OrdinalIgnoreCase),"目标路径在同步过程中发生变化。");
                    if(Directory.Exists(target))throw new IOException("目标位置已被目录占用。");
                    if(File.Exists(target)){
                        string backup=BackupPath(gameRoot,profile,epoch,st.Item.Target);
                        if(!File.Exists(backup)){
                            string bdir=Path.GetDirectoryName(backup);
                            Directory.CreateDirectory(bdir);
                            CheckReparse(bdir,"备份路径");
                            File.Copy(target,backup,false);
                        }
                    }
                    if(File.Exists(target))File.Replace(st.Temp,target,null);
                    else File.Move(st.Temp,target);
                    st.Moved=true;committed++;
                    merged[st.Item.Id]=st.Item.Sha256.ToLowerInvariant();
                }catch(OperationCanceledException){throw;}
                catch(Exception ex){
                    st.Result.Ok=false;st.Result.Error=MessageOf(ex);
                    TryDelete(st.Temp);
                }
            }
            if(committed>0){
                var keep=new HashSet<string>(StringComparer.Ordinal);
                if(index.Items!=null)foreach(ContentItem entry in index.Items){if(entry!=null)keep.Add(entry.Id);}
                var next=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach(KeyValuePair<string,string> kv in merged)if(keep.Contains(kv.Key))next[kv.Key]=kv.Value;
                foreach(Staged st in staged){if(st.Moved)next[st.Item.Id]=st.Item.Sha256.ToLowerInvariant();}
                merged=next;
            }
            if(committed>0){
                try{WriteBaseline(baselineFile,merged);}
                catch(Exception ex){
                    string msg="内容文件已写入，但基线写入失败："+MessageOf(ex);
                    foreach(Staged st in staged){if(st.Moved){st.Result.Ok=false;st.Result.Error=msg;}}
                }
            }
            Report(progress,"随服内容同步完成",100);
            return results;
        }finally{
            foreach(Staged st in staged){if(!st.Moved)TryDelete(st.Temp);}
            CleanupEmptyDirs(createdDirs);
        }
    }

    static string StageItem(ContentItem it,string target,string gameDir,CancellationToken ct,Func<ContentItem,byte[]> fetchOverride,List<string> createdDirs){
        if(fetchOverride!=null){
            ct.ThrowIfCancellationRequested();
            byte[] data=fetchOverride(it);
            if(ct.IsCancellationRequested)throw new OperationCanceledException(ct);
            Need(data!=null,"内容文件下载结果为空。");
            Need((long)data.Length==it.Size,"内容文件大小不符。");
            VerifyBytesHashes(it,data);
            ct.ThrowIfCancellationRequested();
            string dir=Path.GetDirectoryName(target);
            EnsureDir(dir,gameDir,createdDirs);
            CheckReparse(dir,"目标路径");
            return WriteBytesTemp(dir,data,ct);
        }
        string fullDir=Path.GetDirectoryName(target);
        EnsureDir(fullDir,gameDir,createdDirs);
        CheckReparse(fullDir,"目标路径");
        return DownloadTemp(it,fullDir,ct);
    }
    static string WriteBytesTemp(string dir,byte[] data,CancellationToken ct){
        string temp=Path.Combine(dir,".sp-"+Guid.NewGuid().ToString("N")+".tmp");
        bool ok=false;
        try{
            using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                int off=0;
                while(off<data.Length){
                    ct.ThrowIfCancellationRequested();
                    int n=Math.Min(81920,data.Length-off);
                    fs.Write(data,off,n);off+=n;
                }
                fs.Flush(true);
            }
            ok=true;return temp;
        }finally{if(!ok)TryDelete(temp);}
    }
    static string DownloadTemp(ContentItem it,string dir,CancellationToken ct){
        string temp=Path.Combine(dir,".sp-"+Guid.NewGuid().ToString("N")+".tmp");
        bool ok=false;
        try{
            using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                DownloadTo(it.Url,it.Size,fs,ct,ItemTotalTimeoutMs);
                fs.Flush(true);
            }
            ct.ThrowIfCancellationRequested();
            Need(new FileInfo(temp).Length==it.Size,"内容文件大小不符。");
            VerifyFileHashes(it,temp);
            ct.ThrowIfCancellationRequested();
            ok=true;return temp;
        }finally{if(!ok)TryDelete(temp);}
    }
    static void VerifyBytesHashes(ContentItem it,byte[] data){
        string got;
        using(var sha=SHA256.Create())got=Hex(sha.ComputeHash(data));
        Need(SameDigest(got,it.Sha256),"内容文件 sha256 不符。");
        if(it.Sha1!=null){
            using(var sha=SHA1.Create())got=Hex(sha.ComputeHash(data));
            Need(SameDigest(got,it.Sha1),"内容文件 sha1 不符。");
        }
        if(it.Sha512!=null){
            using(var sha=SHA512.Create())got=Hex(sha.ComputeHash(data));
            Need(SameDigest(got,it.Sha512),"内容文件 sha512 不符。");
        }
    }
    static void VerifyFileHashes(ContentItem it,string path){
        using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
            Need(fs.Length==it.Size,"内容文件大小不符。");
            using(var h256=SHA256.Create())
            using(var h1=it.Sha1!=null?SHA1.Create():null)
            using(var h512=it.Sha512!=null?SHA512.Create():null){
                byte[] buf=new byte[81920];
                while(true){
                    int n=fs.Read(buf,0,buf.Length);if(n<=0)break;
                    h256.TransformBlock(buf,0,n,buf,0);
                    if(h1!=null)h1.TransformBlock(buf,0,n,buf,0);
                    if(h512!=null)h512.TransformBlock(buf,0,n,buf,0);
                }
                h256.TransformFinalBlock(new byte[0],0,0);
                if(h1!=null)h1.TransformFinalBlock(new byte[0],0,0);
                if(h512!=null)h512.TransformFinalBlock(new byte[0],0,0);
                Need(SameDigest(Hex(h256.Hash),it.Sha256),"内容文件 sha256 不符。");
                if(h1!=null)Need(SameDigest(Hex(h1.Hash),it.Sha1),"内容文件 sha1 不符。");
                if(h512!=null)Need(SameDigest(Hex(h512.Hash),it.Sha512),"内容文件 sha512 不符。");
            }
        }
    }

    static string ComputeFileSha256(string path){
        using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        using(var sha=SHA256.Create())return Hex(sha.ComputeHash(fs));
    }

    static string BaselinePath(string gameRoot,string serverId,string release){
        Need(!String.IsNullOrEmpty(gameRoot),"游戏根目录无效。");
        Need(IsServerIdOk(serverId),"服务器编号无效。");
        Need(IsReleaseOk(release),"内容索引所属群发布标识无效。");
        string root=Path.GetFullPath(gameRoot);
        string dir=Path.Combine(Path.Combine(root,"server-manifests"),serverId);
        string full=Path.Combine(dir,"applied-"+release+".json");
        string rootSep=root.EndsWith(Sep)?root:root+Sep;
        Need(full.StartsWith(rootSep,StringComparison.OrdinalIgnoreCase),"基线路径超出根目录。");
        return full;
    }
    static Dictionary<string,string> ReadBaseline(string file){
        try{
            if(!File.Exists(file))return null;
            var fi=new FileInfo(file);
            if((fi.Attributes&FileAttributes.ReparsePoint)!=0)return null;
            string d1=Path.GetDirectoryName(file);
            string d2=d1==null?null:Path.GetDirectoryName(d1);
            if(d1!=null){var a=File.GetAttributes(d1);if((a&FileAttributes.ReparsePoint)!=0)return null;}
            if(d2!=null){var a=File.GetAttributes(d2);if((a&FileAttributes.ReparsePoint)!=0)return null;}
            if(fi.Length>MaxBaselineBytes)return null;
            string text=File.ReadAllText(file,Utf);
            object parsed=new JavaScriptSerializer{MaxJsonLength=MaxBaselineBytes,RecursionLimit=8}.DeserializeObject(text);
            var map=parsed as Dictionary<string,object>;
            if(map==null)return null;
            var result=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(KeyValuePair<string,object> kv in map){
                string v=kv.Value as string;
                if(String.IsNullOrEmpty(kv.Key)||v==null||!IsHex(v,64))return null;
                result[kv.Key]=v.ToLowerInvariant();
            }
            return result;
        }catch{return null;}
    }
    static void WriteBaseline(string file,Dictionary<string,string> map){
        string dir=Path.GetDirectoryName(file);
        string d2=dir==null?null:Path.GetDirectoryName(dir);
        string root=d2==null?null:Path.GetDirectoryName(d2);
        if(root!=null){
            string cur=root;CheckReparse(cur,"基线路径");
            cur=Path.Combine(cur,Path.GetFileName(d2));CheckReparse(cur,"基线路径");
            cur=Path.Combine(cur,Path.GetFileName(dir));CheckReparse(cur,"基线路径");
        }
        Directory.CreateDirectory(dir);
        CheckReparse(dir,"基线路径");
        var ordered=new SortedDictionary<string,string>(StringComparer.Ordinal);
        foreach(KeyValuePair<string,string> kv in map)ordered[kv.Key]=kv.Value.ToLowerInvariant();
        string json=new JavaScriptSerializer().Serialize(ordered);
        byte[] data=Utf.GetBytes(json);
        string temp=file+".sp-"+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var fs=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                fs.Write(data,0,data.Length);fs.Flush(true);
            }
            if(File.Exists(file)){
                CheckReparse(file,"基线文件");
                File.Replace(temp,file,null);
            }else File.Move(temp,file);
        }finally{TryDelete(temp);}
    }

    static bool IsUnderOrEqual(string full,string root){
        string f=Path.GetFullPath(full),r=Path.GetFullPath(root);
        if(String.Equals(f,r,StringComparison.OrdinalIgnoreCase))return true;
        string rs=r.EndsWith(Sep)?r:r+Sep;
        return f.StartsWith(rs,StringComparison.OrdinalIgnoreCase);
    }
    static void EnsureDir(string dir,string gameRoot,List<string> created){
        string full=Path.GetFullPath(dir);
        var newly=new List<string>();
        string cur=full;
        while(!String.IsNullOrEmpty(cur)&&!Directory.Exists(cur)&&IsUnderOrEqual(cur,gameRoot)){
            newly.Add(cur);
            string parent=Path.GetDirectoryName(cur);
            if(parent==null||parent==cur)break;
            cur=parent;
        }
        Directory.CreateDirectory(full);
        for(int i=newly.Count-1;i>=0;i--)if(!created.Contains(newly[i]))created.Add(newly[i]);
    }
    static void CleanupEmptyDirs(List<string> dirs){
        for(int i=dirs.Count-1;i>=0;i--){
            try{if(Directory.Exists(dirs[i])&&Directory.GetFileSystemEntries(dirs[i]).Length==0)Directory.Delete(dirs[i],false);}catch{}
        }
    }
    static void CheckReparse(string path,string what){
        if(String.IsNullOrEmpty(path))return;
        try{
            FileAttributes a=File.GetAttributes(path);
            if((a&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException(what+"包含链接或重解析点。");
        }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
    }
    static string ResolveGameTarget(string gameDir,string target){
        string root=Path.GetFullPath(gameDir);
        string rootSep=root.EndsWith(Sep)?root:root+Sep;
        CheckReparse(root,"游戏目录");
        string cur=root;
        string[] parts=target.Split('/');
        for(int i=0;i<parts.Length;i++){
            cur=Path.Combine(cur,parts[i]);
            CheckReparse(cur,"目标路径");
        }
        string full=Path.GetFullPath(cur);
        Need(full.StartsWith(rootSep,StringComparison.OrdinalIgnoreCase),"内容目标路径超出游戏目录。");
        return full;
    }
    static string BackupPath(string gameRoot,GameProfile profile,string epoch,string target){
        string profileDir=Library.Folder(gameRoot,profile.id);
        string root=Path.GetFullPath(profileDir);
        string rootSep=root.EndsWith(Sep)?root:root+Sep;
        CheckReparse(root,"服务器版本目录");
        string cur=root;
        string[] parts=("history/"+epoch+"-config/"+target).Split('/');
        for(int i=0;i<parts.Length;i++){
            cur=Path.Combine(cur,parts[i]);
            CheckReparse(cur,"备份路径");
        }
        string full=Path.GetFullPath(cur);
        Need(full.StartsWith(rootSep,StringComparison.OrdinalIgnoreCase),"备份路径超出服务器版本目录。");
        return full;
    }
    static void TryDelete(string path){
        try{if(!String.IsNullOrEmpty(path)&&File.Exists(path))File.Delete(path);}catch{}
    }
    static string MessageOf(Exception ex){
        if(ex==null)return "未知错误。";
        string m=ex.Message??"";
        if(m.Length>240)m=m.Substring(0,240);
        return m.Length>0?m:ex.GetType().Name;
    }
    static void Report(Action<string,int> progress,string text,int value){
        if(progress==null)return;
        if(value<0)value=0;else if(value>100)value=100;
        try{progress(text,value);}catch{}
    }
}
}
