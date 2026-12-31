using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Starpost {
sealed class PublicProfile {
    public string id {get;set;}
    public string nickname {get;set;}
    public string bio {get;set;}
}
sealed class Story {
    public string id {get;set;}
    public string title {get;set;}
    public string body {get;set;}
    public PublicProfile author {get;set;}
    public long created_at {get;set;}
    public int reply_count {get;set;}
}
sealed class PortalResult {
    public bool ok {get;set;}
    public PublicProfile profile {get;set;}
    public Story[] posts {get;set;}
    public Story post {get;set;}
    public DisplayRole[] roles {get;set;}
    public DisplayRole role {get;set;}
    public Story reply {get;set;}
    public Story[] replies {get;set;}
    public string next {get;set;}
}
sealed class Grant {
    public string access_token {get;set;}
    public string token_type {get;set;}
    public int expires_in {get;set;}
    public string scope {get;set;}
    public string refresh_token {get;set;}
}
sealed class CommunityError:Exception {
    public readonly int Status;
    public readonly string Code;
    internal CommunityError(int status=0,string code=null){Status=status;Code=code;}
}

// No shared cookies, game login, storage or configurable endpoints.
sealed partial class Portal:IDisposable {
    internal const string Site="https://node.thsown.cfd";
    internal const string Api=Site+"/api/v1/community/";
    const string Client="starpost-desktop";
    readonly HttpClient http;
    readonly Action<string> browser;
    string bearer;
    DateTime expires;
    internal bool Active {get{return bearer!=null && DateTime.UtcNow<expires;}}
    internal static HttpClientHandler Transport(){
        return new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false,
            UseProxy=false,AutomaticDecompression=DecompressionMethods.None};
    }
    public Portal():this(Transport(),url=>Process.Start(new ProcessStartInfo(url){UseShellExecute=true})){}
    internal Portal(HttpMessageHandler handler,Action<string> open){
        browser=open;
        http=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(15),MaxResponseContentBufferSize=2097152};
    }
    internal void Manage(){browser(Site+"/me#community");}
    internal void Forget(){bearer=null;expires=DateTime.MinValue;}
    public void Dispose(){Forget();http.Dispose();}
    static void Need(bool ok){if(!ok)throw new CommunityError();}
    static string Url64(byte[] bytes){return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+','-').Replace('/','_');}
    static string Nonce(){
        var b=new byte[32];using(var random=RandomNumberGenerator.Create())random.GetBytes(b);
        return Url64(b);
    }
    internal static string S256(string value){
        using(var hash=SHA256.Create())return Url64(hash.ComputeHash(Encoding.ASCII.GetBytes(value)));
    }
    static string Esc(string s){return Uri.EscapeDataString(s);}
    static bool Safe(string s){return Regex.IsMatch(s??"",@"\A[A-Za-z0-9_.~-]{1,256}\z");}
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=2097152,RecursionLimit=12};}

    internal static string ParseReturn(string raw,string authority,string state){
        string[] lines=raw.Split(new[]{"\r\n"},StringSplitOptions.None);
        Need(lines.Length>=4 && raw.EndsWith("\r\n\r\n",StringComparison.Ordinal));
        var first=lines[0].Split(' ');
        Need(first.Length==3 && first[0]=="GET" && first[2]=="HTTP/1.1"
            && first[1].StartsWith("/callback?",StringComparison.Ordinal) && !first[1].Contains("#"));
        int hosts=0;
        foreach(var line in lines.Skip(1).Take(lines.Length-3)){
            int i=line.IndexOf(':');
            Need(i>0 && !char.IsWhiteSpace(line[0]) && !char.IsWhiteSpace(line[i-1]));
            string key=line.Substring(0,i).ToLowerInvariant();
            if(key=="host"){Need(line.Substring(i+1).Trim()==authority);hosts++;}
            Need(key!="transfer-encoding" && key!="content-length");
        }
        Need(hosts==1);
        var fields=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(string pair in first[1].Substring(10).Split('&')){
            var kv=pair.Split('=');
            Need(kv.Length==2 && (kv[0]=="code"||kv[0]=="state"||kv[0]=="error") && !fields.ContainsKey(kv[0]));
            string value=Uri.UnescapeDataString(kv[1]);
            Need(Safe(value));fields.Add(kv[0],value);
        }
        Need(fields.Count==2 && fields.ContainsKey("state") && state==fields["state"]);
        if(fields.ContainsKey("error") && fields["error"]=="access_denied")throw new CommunityError(-1);
        Need(fields.ContainsKey("code"));return fields["code"];
    }
    static string ReadCallback(TcpClient client,string authority,string state,CancellationToken ct){
        using(ct.Register(client.Close))
        using(var stream=client.GetStream()){
            stream.ReadTimeout=4000;stream.WriteTimeout=2000;
            var bytes=new byte[16384];int size=0;var clock=Stopwatch.StartNew();
            while(true){
                ct.ThrowIfCancellationRequested();
                Need(size<bytes.Length && clock.ElapsedMilliseconds<5000);
                int n=stream.Read(bytes,size,bytes.Length-size);
                Need(n>0);size+=n;
                if(size>=4 && bytes[size-4]==13 && bytes[size-3]==10 && bytes[size-2]==13 && bytes[size-1]==10)break;
            }
            string code=null;
            try{
                code=ParseReturn(Encoding.ASCII.GetString(bytes,0,size),authority,state);
                return code;
            }finally{
                string msg=code==null?"授权未完成，请返回群星驿站。":"已收到授权回执。请关闭此页，回到群星驿站查看登录结果。";
                byte[] body=Encoding.UTF8.GetBytes(msg);
                byte[] headers=Encoding.ASCII.GetBytes("HTTP/1.1 "+(code==null?"400 Bad Request":"200 OK")+
                  "\r\nContent-Type: text/plain; charset=utf-8\r\nCache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'\r\nConnection: close\r\nContent-Length: "+body.Length+"\r\n\r\n");
                stream.Write(headers,0,headers.Length);stream.Write(body,0,body.Length);
            }
        }
    }
    string Receive(string verifier,out string redirect,CancellationToken ct){
        string state=Nonce();
        var listener=new TcpListener(IPAddress.Loopback,0){ExclusiveAddressUse=true};
        try{
            ct.ThrowIfCancellationRequested();listener.Start(1);
            int port=((IPEndPoint)listener.LocalEndpoint).Port;
            Need(port>=49152 && port<=65535);
            string authority="127.0.0.1:"+port;
            redirect="http://"+authority+"/callback";
            browser(Api+"authorize?client_id="+Client+"&response_type=code&scope=community&redirect_uri="+Esc(redirect)
                    +"&state="+Esc(state)+"&code_challenge="+Esc(S256(verifier))+"&code_challenge_method=S256");
            while(!listener.Pending()){if(ct.WaitHandle.WaitOne(60))ct.ThrowIfCancellationRequested();}
            using(var client=listener.AcceptTcpClient()){
                listener.Stop();
                Need(((IPEndPoint)client.Client.RemoteEndPoint).Address.Equals(IPAddress.Loopback));
                return ReadCallback(client,authority,state,ct);
            }
        }finally{listener.Stop();}
    }
    async Task<T> Send<T>(string path,HttpContent content,bool authed,CancellationToken ct){
        using(var request=new HttpRequestMessage(content==null?HttpMethod.Get:HttpMethod.Post,Api+path)){
            request.Content=content;
            request.Headers.CacheControl=new CacheControlHeaderValue{NoStore=true,NoCache=true};
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            if(authed){
                if(!Active)throw new CommunityError(401);
                request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",bearer);
            }
            using(var response=await http.SendAsync(request,ct).ConfigureAwait(false)){
                if(!response.IsSuccessStatusCode){
                    if(authed && response.StatusCode==HttpStatusCode.Unauthorized)Forget();
                    // The UI maps fixed codes only. Never display site text or the token response.
                    string reason=null;
                    if(response.Content!=null && response.Content.Headers.ContentType!=null &&
                       response.Content.Headers.ContentType.MediaType=="application/json"){
                        var bytes=await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                        if(bytes.Length<=16384)try{
                            var values=Json().Deserialize<Dictionary<string,object>>(new UTF8Encoding(false,true).GetString(bytes));
                            object v;
                            if(values!=null && values.TryGetValue(authed?"code":"error",out v) && Safe(v as string))reason=(string)v;
                        }catch(ArgumentException){}catch(InvalidOperationException){}
                    }
                    throw new CommunityError((int)response.StatusCode,reason);
                }
                Need(response.Content!=null && response.Content.Headers.ContentType!=null &&
                    response.Content.Headers.ContentType.MediaType=="application/json");
                var raw=await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                return Json().Deserialize<T>(new UTF8Encoding(false,true).GetString(raw));
            }
        }
    }
    internal async Task Ready(CancellationToken ct){
        try{
            var r=await Send<PortalResult>("posts?limit=1",null,false,ct).ConfigureAwait(false);
            if(r==null||!r.ok||r.posts==null)throw new CommunityError(-2);
        }catch(CommunityError e){
            if(e.Status==429||e.Status>=500)throw;
            throw new CommunityError(-2);
        }catch(ArgumentException){throw new CommunityError(-2);}
        catch(InvalidOperationException){throw new CommunityError(-2);}
    }
    public async Task Login(CancellationToken ct){
        Need(!Active);
        await Ready(ct).ConfigureAwait(false);
        string verifier=Nonce(),redirect=null,code;
        using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct)){
            deadline.CancelAfter(TimeSpan.FromMinutes(3));
            code=await Task.Run(()=>Receive(verifier,out redirect,deadline.Token),deadline.Token).ConfigureAwait(false);
        }
        ct.ThrowIfCancellationRequested();
        var body=new FormUrlEncodedContent(new Dictionary<string,string>{
            {"client_id",Client},{"grant_type","authorization_code"},{"code",code},
            {"redirect_uri",redirect},{"code_verifier",verifier}});
        Grant t=await Send<Grant>("token",body,false,ct).ConfigureAwait(false);
        Need(t!=null && t.token_type=="Bearer" && t.scope=="community" && t.expires_in>0 && t.expires_in<=604800 &&
            t.refresh_token==null && Regex.IsMatch(t.access_token??"",@"\A[A-Za-z0-9_~.+/-]{20,2048}={0,2}\z"));
        expires=DateTime.UtcNow.AddSeconds(t.expires_in);bearer=t.access_token;
    }
    async Task<PortalResult> Data(string path,object body,CancellationToken ct){
        var content=body==null?null:new StringContent(Json().Serialize(body),Encoding.UTF8,"application/json");
        var result=await Send<PortalResult>(path,content,true,ct).ConfigureAwait(false);
        Need(result!=null && result.ok);
        return result;
    }
    internal Task<PortalResult> Me(CancellationToken ct){return Data("me",null,ct);}
    internal Task<PortalResult> Profile(string nickname,string bio,CancellationToken ct){
        Need(!String.IsNullOrWhiteSpace(nickname) && nickname.Length<=24 && bio!=null && bio.Length<=160);
        return Data("profile",new{nickname,bio},ct);
    }
    internal Task<PortalResult> Feed(string cursor,CancellationToken ct){
        Need(cursor==null||cursor.Length<=256);
        return Data("posts?limit=20"+(cursor==null?"":"&before="+Esc(cursor)),null,ct);
    }
    internal Task<PortalResult> Detail(string id,CancellationToken ct){
        Need(Safe(id) && id!="." && id!="..");
        return Data("posts/"+Esc(id),null,ct);
    }
    internal Task<PortalResult> Publish(string title,string body,CancellationToken ct){
        Need(!String.IsNullOrWhiteSpace(title) && title.Length<=80 && !String.IsNullOrWhiteSpace(body) && body.Length<=3000);
        return Data("posts",new{title,body},ct);
    }
    internal Task<PortalResult> Reply(string id,string body,CancellationToken ct){
        Need(Safe(id) && id!="." && id!=".." && !String.IsNullOrWhiteSpace(body) && body.Length<=1000);
        return Data("posts/"+Esc(id)+"/replies",new{body},ct);
    }
    internal Task<PortalResult> Change(bool reply,string id,string title,string body,bool remove,CancellationToken ct){
        Need(Safe(id) && id!="." && id!="..");
        object data=new object();
        if(!remove){
            Need(!String.IsNullOrWhiteSpace(body) && body.Length<=(reply?1000:3000));
            if(!reply)Need(!String.IsNullOrWhiteSpace(title) && title.Length<=80);
            data=reply?(object)new{body}:new{title,body};
        }
        return Data((reply?"replies/":"posts/")+Esc(id)+(remove?"/delete":"/edit"),data,ct);
    }
    internal async Task Logout(CancellationToken ct){
        try{if(Active)await Data("revoke",new object(),ct).ConfigureAwait(false);}
        finally{Forget();}
    }
}
}
