// C# 5 / .NET Framework 4.8, Windows public client. No bundled app identity.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Obj = System.Collections.Generic.Dictionary<string, object>;

namespace Starpost {
    public sealed class GameAccount {
        public string Name, Uuid, AccessToken, Xuid, ClientId;
    }

    public static class Auth {
        const string Microsoft="https://login.microsoftonline.com/consumers/oauth2/v2.0/";
        const string Scope="XboxLive.signin offline_access";
        const string Xbl="https://user.auth.xboxlive.com/user/authenticate";
        const string Xsts="https://xsts.auth.xboxlive.com/xsts/authorize";
        const string Mc="https://api.minecraftservices.com/";
        const int Limit=1048576;
        sealed class Failure:Exception { public Failure(string display):base(display) {} }
        static Failure Fail(string msg){return new Failure(msg);}
        static T Guard<T>(Func<T> operation) {
            try { return operation(); }
            catch(OperationCanceledException){throw new OperationCanceledException("登录已取消。");}
            catch(Failure e){throw new InvalidOperationException(e.Message);}
            catch(WebException){throw new InvalidOperationException("登录服务暂时无法连接，请检查网络和系统时间。");}
            catch(Exception){throw new InvalidOperationException("登录未完成。请检查网络、本地存储和账号授权。");}
        }
        static JavaScriptSerializer Json() {return new JavaScriptSerializer{MaxJsonLength=Limit,RecursionLimit=32};}
        static string Field(Obj d,string key) {
            object v;
            return d!=null && d.TryGetValue(key,out v) ? v as string ?? "" : "";
        }
        static object[] Rows(Obj d,string key) {
            object v;
            return d!=null && d.TryGetValue(key,out v) && v is object[] ? (object[])v : new object[0];
        }
        static int Number(Obj d,string key,int fallback) {
            object v;
            return d.TryGetValue(key,out v) && v is int ? (int)v : fallback;
        }
        static bool Matches(string s,string pattern) {return !String.IsNullOrEmpty(s) && Regex.IsMatch(s,@"\A(?:"+pattern+@")\z",RegexOptions.CultureInvariant);}
        static string Secret(Obj d,string key) {
            string s=Field(d,key);
            if(!Matches(s,@"[!-~]{1,65536}")) throw Fail("认证响应不完整，请重新登录。");
            return s;
        }
        static string App(string input) {
            Guid id;
            if(!Guid.TryParseExact(input??"","D",out id) || id==Guid.Empty)
                throw Fail("发行者尚未配置已获批的应用 ID。");
            return id.ToString("D");
        }
        static string Form(params string[] kv) {
            var data=new List<string>();
            for(int i=0;i<kv.Length;i+=2)data.Add(kv[i]+"="+Uri.EscapeDataString(kv[i+1]));
            return String.Join("&",data);
        }
        sealed class Response {
            public int Code; public Obj Data;
            public Response(int code,Obj data) {Code=code;Data=data??new Obj();}
        }

#if STARPOST_AUTH_TESTS
        // Test builds cannot reach the network. This block is absent in production.
        internal static Func<string,string,string,Tuple<int,string>> Mock;
        internal static long Clock;
        static Response Request(string url,string body,string bearer,CancellationToken ct) {
            ct.ThrowIfCancellationRequested();
            var reply=Mock(url,body,bearer);
            return new Response(reply.Item1,Json().DeserializeObject(reply.Item2) as Obj);
        }
        static long Seconds() {return Clock;}
        static void Wait(int seconds,CancellationToken ct) {ct.ThrowIfCancellationRequested();Clock+=seconds;}
#else
        static long Seconds() {return Stopwatch.GetTimestamp()/Stopwatch.Frequency;}
        static void Wait(int seconds,CancellationToken ct) {
            if(ct.WaitHandle.WaitOne(seconds*1000)) ct.ThrowIfCancellationRequested();
        }
        static Response Request(string url,string body,string bearer,CancellationToken ct) {
            ct.ThrowIfCancellationRequested();
            var req=(HttpWebRequest)WebRequest.Create(url);
            req.AllowAutoRedirect=false;
            req.UseDefaultCredentials=false;
            req.CachePolicy=new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            req.Timeout=20000; req.ReadWriteTimeout=20000;
            req.Method=body==null?"GET":"POST";
            req.Accept="application/json";req.UserAgent="Starpost/1.0 (Windows)";
            if(bearer!=null) req.Headers[HttpRequestHeader.Authorization]="Bearer "+bearer;
            using(ct.Register(req.Abort)) {
                try {
                    HttpWebResponse res;
                    try {
                        if(body!=null){
                            req.ContentType=url.StartsWith(Microsoft,StringComparison.Ordinal) ?
                                "application/x-www-form-urlencoded":"application/json";
                            byte[] b=Encoding.UTF8.GetBytes(body);
                            try {
                                req.ContentLength=b.Length;
                                using(var output=req.GetRequestStream()) output.Write(b,0,b.Length);
                            } finally { Array.Clear(b,0,b.Length); }
                        }
                        res=(HttpWebResponse)req.GetResponse();
                    } catch(WebException e) {
                        res=e.Response as HttpWebResponse;
                        if(res==null)throw;
                    }
                    using(res) using(var input=res.GetResponseStream()) using(var data=new MemoryStream()) {
                        int code=(int)res.StatusCode;
                        if(code>=300 && code<400) throw Fail("认证服务返回意外跳转，已停止。");
                        var buf=new byte[8192];
                        int n;
                        while((n=input.Read(buf,0,buf.Length))>0){
                            ct.ThrowIfCancellationRequested();
                            if(data.Length+n>Limit)throw Fail("认证响应过大，已停止。");
                            data.Write(buf,0,n);
                        }
                        Obj parsed=null;
                        try { parsed=Json().DeserializeObject(Encoding.UTF8.GetString(data.GetBuffer(),0,(int)data.Length)) as Obj; }
                        catch(Exception){ if(code==200)throw Fail("认证服务返回了无法识别的数据。"); }
                        return new Response(code,parsed);
                    }
                } finally {ct.ThrowIfCancellationRequested();}
            }
        }
#endif
        static Obj Accept(Response reply,string phase) {
            if(reply.Code==200 && Field(reply.Data,"error")=="")return reply.Data;
            if(reply.Code==429)throw Fail("登录请求过多，请稍后再试。");
            if(phase=="Xbox" || phase=="XSTS"){
                object x;
                if(reply.Data.TryGetValue("XErr",out x)){
                    switch(Convert.ToString(x,System.Globalization.CultureInfo.InvariantCulture)){
                        case "2148916233":throw Fail("请先在 Xbox 官网建立玩家档案。");
                        case "2148916235":throw Fail("当前地区的 Xbox 服务不可用。");
                        case "2148916238":throw Fail("请由家庭组织者检查 Xbox 家庭设置。");
                    }
                }
                throw Fail("Xbox 授权未完成，请检查玩家档案和家庭设置。");
            }
            if(phase=="游戏档案" && reply.Code==404)throw Fail("未找到 Java 版档案，请先在 Minecraft 官网设置玩家名。");
            if(reply.Code==403)throw Fail(phase+"访问被拒绝，请核对应用审批和账号权限。");
            if(reply.Code==401)throw Fail("授权已失效，请重新登录。");
            switch(Field(reply.Data,"error")){
                case "invalid_grant":throw Fail("保存的授权已失效，请重新登录。");
                case "access_denied":case "authorization_declined":throw Fail("已拒绝授权。");
                case "expired_token":case "bad_verification_code":throw Fail("设备码已失效，请重新登录。");
                case "invalid_client":case "unauthorized_client":case "invalid_scope":throw Fail("请发行者核对应用注册和 Xbox 登录权限。");
            }
            throw Fail(phase+"请求失败，请稍后重试。");
        }

        static Obj Device(string id,Action<string,string> show,CancellationToken ct) {
            long start=Seconds();
            var d=Accept(Request(Microsoft+"devicecode",Form("client_id",id,"scope",Scope),null,ct),"微软设备码");
            int life=Number(d,"expires_in",0), interval=Number(d,"interval",5);
            string code=Field(d,"user_code"),page=Field(d,"verification_uri");
            string device=Secret(d,"device_code");
            if(life<=0 || life>3600 || interval<1 || interval>300 || !Matches(code,@"[A-Za-z0-9-]{4,24}"))
                throw Fail("设备码信息无效，请重试。");
            if(!Matches(page,@"https://(?:(?:www\.)?microsoft\.com/(?:link|devicelogin)|login\.microsoftonline\.com/common/oauth2/deviceauth)/?"))
                throw Fail("登录地址未经确认，已停止。");
            ct.ThrowIfCancellationRequested();
            show(page,code);
            while(Seconds()+interval<start+life) {
                Wait(interval,ct);
                if(Seconds()>=start+life)break;
                var res=Request(Microsoft+"token",Form("client_id",id,"grant_type",
                    "urn:ietf:params:oauth:grant-type:device_code","device_code",device),null,ct);
                string err=Field(res.Data,"error");
                if(res.Code==400 && err=="authorization_pending")continue;
                if(res.Code==400 && err=="slow_down"){interval+=5;continue;}
                if(Seconds()>=start+life)break;
                return Accept(res,"微软登录");
            }
            throw Fail("设备码已过期，请重新登录。");
        }
        static Obj Claims(Obj d) {
            object raw;
            object[] arr=d.TryGetValue("DisplayClaims",out raw)?Rows(raw as Obj,"xui"):new object[0];
            if(arr.Length!=1 || !(arr[0] is Obj))throw Fail("Xbox 玩家身份无法确认。");
            return (Obj)arr[0];
        }
        static string XboxId(Obj d){
            foreach(string key in new[]{"xid","xuid"}){
                string s=Field(d,key);
                if(Matches(s,@"[1-9][0-9]{0,19}"))return s;
            }
            return "";
        }
        static string TokenHint(string access) {
            // Only a launch argument after online authorization; never evidence of entitlement.
            string[] parts=access.Split('.');
            if(parts.Length==3 && parts[1].Length<=32768){
                try {
                    string b=parts[1].Replace('-','+').Replace('_','/');
                    b=b.PadRight((b.Length+3)/4*4,'=');
                    return XboxId(Json().DeserializeObject(Encoding.UTF8.GetString(Convert.FromBase64String(b))) as Obj);
                } catch(Exception) {}
            }
            return "";
        }
        static Obj Post(string url,object body,string stage,CancellationToken ct){
            return Accept(Request(url,Json().Serialize(body),null,ct),stage);
        }
        static GameAccount Authorize(string id,Obj msa,CancellationToken ct) {
            var user=Post(Xbl,new{
                Properties=new{AuthMethod="RPS",SiteName="user.auth.xboxlive.com",RpsTicket="d="+Secret(msa,"access_token")},
                RelyingParty="http://auth.xboxlive.com",TokenType="JWT"},"Xbox",ct);
            var xsts=Post(Xsts,new{
                Properties=new{SandboxId="RETAIL",UserTokens=new[]{Secret(user,"Token")}},
                RelyingParty="rp://api.minecraftservices.com/",TokenType="JWT"},"XSTS",ct);
            Obj u=Claims(user),x=Claims(xsts);
            var hash=Field(x,"uhs");
            if(!Matches(hash,@"[0-9]{1,24}") || Field(u,"uhs")!=hash)
                throw Fail("Xbox 身份不一致，登录已停止。");
            var login=Post(Mc+"authentication/login_with_xbox",
                new{identityToken="XBL3.0 x="+hash+";"+Secret(xsts,"Token")},"Minecraft 登录",ct);
            string access=Secret(login,"access_token");
            if(Number(login,"expires_in",0)<60)throw Fail("游戏访问授权未生效，请重新登录。");
            Obj rights=Accept(Request(Mc+"entitlements/mcstore",null,access,ct),"游戏授权");
            bool allowed=false;
            foreach(object row in Rows(rights,"items")){
                string name=Field(row as Obj,"name");
                if(name=="game_minecraft"||name=="product_minecraft")allowed=true;
            }
            if(!allowed)throw Fail("未核实 Java 版游戏权益，请在 Minecraft 官网确认正版授权或订阅。");
            Obj profile=Accept(Request(Mc+"minecraft/profile",null,access,ct),"游戏档案");
            string uuid=Field(profile,"id"),player=Field(profile,"name");
            if(!Matches(uuid,@"[a-fA-F0-9]{32}") || uuid==new string('0',32) || !Matches(player,@"[A-Za-z0-9_]{1,16}"))
                throw Fail("未获得有效的 Java 版玩家档案。");
            string xid=XboxId(x);
            if(xid=="")xid=XboxId(u);
            if(xid=="")xid=TokenHint(access);
            return new GameAccount{Name=player,Uuid=uuid.ToLowerInvariant(),ClientId=id,AccessToken=access,Xuid=xid};
        }

        static string Cache(string root) {
            if(String.IsNullOrWhiteSpace(root)||!Regex.IsMatch(root,@"^[a-zA-Z]:[\\/]"))
                throw Fail("请使用本机独立数据目录。");
            string dir=Path.Combine(Path.GetFullPath(root),"auth");
            string path=Path.Combine(dir,"account.dat");
            foreach(string p in new[]{dir,path})
                if((Directory.Exists(p)||File.Exists(p)) && (File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                    throw Fail("账号存储位置异常，请检查本机数据目录。");
            return path;
        }
        static IDisposable Lease(string path) {
            string dir=Path.GetDirectoryName(path);
            Directory.CreateDirectory(dir);
            try {return new FileStream(Path.Combine(dir,"login.lock"),FileMode.CreateNew,FileAccess.Write,FileShare.None,64,FileOptions.DeleteOnClose);}
            catch(IOException){throw Fail("已有账号操作进行中，请先完成或取消。");}
        }
        static byte[] Entropy(string id){return Encoding.UTF8.GetBytes("Starpost.Auth.v1:"+id);}
        static Obj Read(string path,string id) {
            byte[] plain=null;
            try{
                if(new FileInfo(path).Length>131072)throw new InvalidDataException();
                plain=ProtectedData.Unprotect(File.ReadAllBytes(path),Entropy(id),DataProtectionScope.CurrentUser);
                var v=Json().DeserializeObject(Encoding.UTF8.GetString(plain)) as Obj;
                if(!Matches(Field(v,"uuid"),"[a-f0-9]{32}")||!Matches(Field(v,"name"),"[A-Za-z0-9_]{1,16}"))
                    throw new InvalidDataException();
                Secret(v,"refresh");
                return v;
            } catch(Exception){throw Fail("保存的授权不可用，请退出后重新登录。");}
            finally{if(plain!=null)Array.Clear(plain,0,plain.Length);}
        }
        static void Save(string path,GameAccount account,string refresh,CancellationToken ct){
            byte[] raw=Encoding.UTF8.GetBytes(Json().Serialize(new{name=account.Name,uuid=account.Uuid,refresh=refresh}));
            string part=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                byte[] blob=ProtectedData.Protect(raw,Entropy(account.ClientId),DataProtectionScope.CurrentUser);
                using(var f=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    f.Write(blob,0,blob.Length); f.Flush(true);
                }
                ct.ThrowIfCancellationRequested();
                if(File.Exists(path))File.Replace(part,path,null);else File.Move(part,path);
            } finally {Array.Clear(raw,0,raw.Length);if(File.Exists(part))File.Delete(part);}
        }

        public static GameAccount SignIn(string root,string clientId,Action<string,string> device,CancellationToken ct) {
            return Guard<GameAccount>(delegate {
                string id=App(clientId),path=Cache(root);
                if(device==null)throw Fail("登录界面尚未准备就绪。");
                ct.ThrowIfCancellationRequested();
                using(Lease(path)){
                    var msa=Device(id,device,ct);
                    string refresh=Secret(msa,"refresh_token");
                    var account=Authorize(id,msa,ct);
                    Save(path,account,refresh,ct);
                    return account;
                }
            });
        }
        public static GameAccount Refresh(string root,string clientId,CancellationToken ct) {
            return Guard<GameAccount>(delegate {
                string path=Cache(root);
                if(!File.Exists(path))return null;
                string id=App(clientId);
                ct.ThrowIfCancellationRequested();
                using(Lease(path)){
                    if(!File.Exists(path))return null;
                    var old=Read(path,id);
                    string refresh=Secret(old,"refresh");
                    var msa=Accept(Request(Microsoft+"token",Form("client_id",id,"scope",Scope,
                        "grant_type","refresh_token","refresh_token",refresh),null,ct),"微软刷新");
                    if(msa.ContainsKey("refresh_token"))refresh=Secret(msa,"refresh_token");
                    var account=Authorize(id,msa,ct);
                    if(account.Uuid!=Field(old,"uuid"))throw Fail("游戏档案已改变，请退出后重新登录。");
                    Save(path,account,refresh,ct);
                    return account;
                }
            });
        }
        public static string SavedName(string root,string clientId) {
            try{string path=Cache(root);return File.Exists(path)?Field(Read(path,App(clientId)),"name"):"";}
            catch(Exception){return "";}
        }
        public static void SignOut(string root) {
            Guard<bool>(delegate{
                string path=Cache(root);
                if(Directory.Exists(Path.GetDirectoryName(path))){
                    using(Lease(path)){
                        File.Delete(path);
                        foreach(string f in Directory.GetFiles(Path.GetDirectoryName(path),"account.dat.*.tmp")){
                            if(Matches(Path.GetFileName(f),@"account\.dat\.[a-f0-9]{32}\.tmp") &&
                               (File.GetAttributes(f)&FileAttributes.ReparsePoint)==0)File.Delete(f);
                        }
                    }
                }
                return true;
            });
        }
    }
}

