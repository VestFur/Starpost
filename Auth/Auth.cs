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
        public bool ThirdParty;
        public string ThirdPartyUrl, AuthlibPath;
        internal DateTime ValidUntil;
        internal bool Current {get{
            if(ValidUntil<=DateTime.UtcNow.AddSeconds(20)||String.IsNullOrEmpty(AccessToken))return false;
            if(ThirdParty)return !String.IsNullOrEmpty(ThirdPartyUrl)&&!String.IsNullOrEmpty(AuthlibPath);
            return !string.IsNullOrEmpty(AppRegistration.Id)&&ClientId==AppRegistration.Id;
        }}
    }

    public static class Auth {
        const string Microsoft="https://login.microsoftonline.com/consumers/oauth2/v2.0/";
        const string Scope="XboxLive.signin offline_access";
        const string Xbl="https://user.auth.xboxlive.com/user/authenticate";
        const string Xsts="https://xsts.auth.xboxlive.com/xsts/authorize";
        const string Mc="https://api.minecraftservices.com/";
        const int Limit=1048576;
        sealed class Failure:Exception { public Failure(string display):base(display) {} }
        internal sealed class LoginError:InvalidOperationException {internal LoginError(string text):base(text){}}
        static Failure Fail(string msg){return new Failure(msg);}
        static T Guard<T>(Func<T> operation) {
            try { return operation(); }
            catch(OperationCanceledException){throw new OperationCanceledException("登录已取消。");}
            catch(Failure e){throw new LoginError(e.Message);}
            catch(WebException){throw new LoginError("登录服务暂时无法连接，请检查网络和系统时间。");}
            catch(Exception){throw new LoginError("登录未完成。请检查网络、本地存储和账号授权。");}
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
            if(!Guid.TryParseExact(input??"","D",out id) || id==Guid.Empty || input!=AppRegistration.Id)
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

        static Obj Device(string id,Action<string,string,int> show,CancellationToken ct) {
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
            show(page,code,(int)Math.Max(0,start+life-Seconds()));
            while(Seconds()+interval<start+life) {
                Wait(interval,ct);
                if(Seconds()>=start+life)break;
                var res=Request(Microsoft+"token",Form("client_id",id,"grant_type",
                    "urn:ietf:params:oauth:grant-type:device_code","device_code",device),null,ct);
                string err=Field(res.Data,"error");
                if(res.Code==400 && err=="authorization_pending")continue;
                if(res.Code==400 && err=="slow_down"){interval+=5;continue;}
                if(Seconds()>=start+life)break;
                var accepted=Accept(res,"微软登录");
                show(null,null,0);
                return accepted;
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
            var started=DateTime.UtcNow;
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
            return new GameAccount{Name=player,Uuid=uuid.ToLowerInvariant(),ClientId=id,AccessToken=access,Xuid=xid,
                ValidUntil=started.AddSeconds(Number(login,"expires_in",0))};
        }

        static string Cache(string root,string id){
            if(String.IsNullOrWhiteSpace(root)||!Regex.IsMatch(root,@"^[a-zA-Z]:[\\/]"))
                throw Fail("请使用本机独立数据目录。");
            string dir=Path.Combine(Path.GetFullPath(root),"auth");
            string path=Path.Combine(dir,"java-v2-"+id+".dat");
            foreach(string p in new[]{root,dir,path})
                if((Directory.Exists(p)||File.Exists(p)) && (File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                    throw Fail("账号存储位置异常，请检查本机数据目录。");
            return path;
        }
        static IDisposable Lease(string path){
            string dir=Path.GetDirectoryName(path);
            Directory.CreateDirectory(dir);
            try{return new FileStream(Path.Combine(dir,"login.lock"),FileMode.CreateNew,FileAccess.Write,FileShare.None,64,FileOptions.DeleteOnClose);}
            catch(IOException){throw Fail("已有账号操作进行中，请先完成或取消。");}
        }
        static byte[] Entropy(string id){return Encoding.UTF8.GetBytes("Starpost.Game.v2:"+id);}

        sealed class Vault {
            public string current {get;set;}
            public List<Stored> accounts {get;set;}
            public Vault(){accounts=new List<Stored>();current="";}
            internal Stored Find(string key){return accounts.Find(a=>a.uuid==key);}
        }
        sealed class Stored {
            public Stored(){}
            public string uuid {get;set;}
            public string name {get;set;}
            public string refresh {get;set;}
        }
        static Vault Read(string path,string id){
            if(!File.Exists(path))return new Vault();
            byte[] plain=null;
            try{
                if(new FileInfo(path).Length>Limit+4096)throw new InvalidDataException();
                plain=ProtectedData.Unprotect(File.ReadAllBytes(path),Entropy(id),DataProtectionScope.CurrentUser);
                var vault=Json().Deserialize<Vault>(new UTF8Encoding(false,true).GetString(plain));
                if(vault==null||vault.accounts==null||vault.accounts.Count>8)throw new InvalidDataException();
                var seen=new HashSet<string>();
                foreach(var a in vault.accounts)
                    if(a==null||!Matches(a.uuid,"[a-f0-9]{32}")||a.uuid==new string('0',32)||!seen.Add(a.uuid)||
                       !Matches(a.name,"[A-Za-z0-9_]{1,16}")||!Matches(a.refresh,@"[!-~]{1,65536}"))
                        throw new InvalidDataException();
                if(vault.current!=""&&!seen.Contains(vault.current))throw new InvalidDataException();
                return vault;
            }catch(IOException){throw Fail("游戏账号缓存正忙，请稍后再试。");}
            catch(UnauthorizedAccessException){throw Fail("无法读取本机游戏账号目录，请检查文件权限。");}
            catch(Exception){throw Fail("本机游戏账号缓存无法读取。请到游戏账号页清除这份缓存，再重新授权。");}
            finally{if(plain!=null)Array.Clear(plain,0,plain.Length);}
        }
        static void Save(string path,string id,Vault vault,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            if(vault.accounts.Count==0){File.Delete(path);return;}
            byte[] raw=Encoding.UTF8.GetBytes(Json().Serialize(vault));
            string part=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                if(raw.Length>Limit)throw Fail("本机账号记录过大，未保存本次修改。");
                byte[] blob=ProtectedData.Protect(raw,Entropy(id),DataProtectionScope.CurrentUser);
                using(var f=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    f.Write(blob,0,blob.Length);f.Flush(true);
                }
                ct.ThrowIfCancellationRequested();
                if(File.Exists(path))File.Replace(part,path,null);else File.Move(part,path);
            }finally{Array.Clear(raw,0,raw.Length);if(File.Exists(part))File.Delete(part);}
        }
        static GameAccount Commit(string path,string id,Vault vault,GameAccount account,string refresh,string expected,CancellationToken ct){
            if(expected!=null&&account.Uuid!=expected)
                throw Fail("这次微软登录返回了其他游戏档案。未切换账号，请用原账号重新授权，或选择添加账号。");
            var record=vault.Find(account.Uuid);
            if(record==null){
                if(vault.accounts.Count>=8)throw Fail("已保存 8 个账号，请先移除不用的本机记录。");
                record=new Stored{uuid=account.Uuid};vault.accounts.Add(record);
            }
            record.name=account.Name;record.refresh=refresh;vault.current=record.uuid;
            Save(path,id,vault,ct);
            return account;
        }

        // Only labels and a local selection key cross the UI boundary. A cached name
        // or identifier never substitutes for online entitlement and profile checks.
        internal sealed class Label {
            internal string Key,Name;
            internal bool Current;
        }
        internal static Label[] Accounts(string root,string clientId){
            return Guard<Label[]>(delegate {
                var id=App(clientId);
                var v=Read(Cache(root,id),id);
                return v.accounts.ConvertAll(a=>new Label{Key=a.uuid,Name=a.name,Current=a.uuid==v.current}).ToArray();
            });
        }
        internal static GameAccount SignIn(string root,string clientId,string expected,Action<string,string,int> device,CancellationToken ct){
            return Guard<GameAccount>(delegate {
                string id=App(clientId),path=Cache(root,id);
                ct.ThrowIfCancellationRequested();
                using(Lease(path)){
                    var v=Read(path,id);
                    if(expected!=null&&v.Find(expected)==null)throw Fail("这条账号记录已移除。");
                    var msa=Device(id,device,ct);
                    string refresh=Secret(msa,"refresh_token");
                    var account=Authorize(id,msa,ct);
                    return Commit(path,id,v,account,refresh,expected,ct);
                }
            });
        }
        internal static GameAccount Refresh(string root,string clientId,string key,bool switching,CancellationToken ct){
            return Guard<GameAccount>(delegate {
                string id=App(clientId),path=Cache(root,id);
                ct.ThrowIfCancellationRequested();
                using(Lease(path)){
                    var v=Read(path,id);
                    var old=v.Find(key);
                    if(old==null||(!switching&&v.current!=key))throw Fail("选中的游戏账号已变化。请在游戏账号页重新选择。");
                    var msa=Accept(Request(Microsoft+"token",Form("client_id",id,"scope",Scope,
                        "grant_type","refresh_token","refresh_token",old.refresh),null,ct),"微软刷新");
                    string next=msa.ContainsKey("refresh_token")?Secret(msa,"refresh_token"):old.refresh;
                    var account=Authorize(id,msa,ct);
                    return Commit(path,id,v,account,next,key,ct);
                }
            });
        }
        internal static void Forget(string root,string clientId,string key,CancellationToken ct){
            Guard<bool>(delegate {
                string id=App(clientId),path=Cache(root,id);
                ct.ThrowIfCancellationRequested();
                using(Lease(path)){
                    if(key==null){
                        // Dedicated recovery action for an unreadable local vault only.
                        try{Read(path,id);}
                        catch(Failure){ct.ThrowIfCancellationRequested();File.Delete(path);return true;}
                        throw Fail("缓存可正常读取。请逐个选择要移除的游戏账号。");
                    }
                    var v=Read(path,id);
                    if(v.accounts.RemoveAll(a=>a.uuid==key)!=1)throw Fail("这条账号记录已变化，请刷新。");
                    if(v.current==key)v.current="";
                    Save(path,id,v,ct);
                    return true;
                }
            });
        }
    }
}
