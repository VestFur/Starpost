using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
namespace Starpost {
public static class ThirdParty {
    internal const string InjectorVersion="1.2.8",InjectorUrl="https://github.com/yushijinhun/authlib-injector/releases/download/v1.2.8/authlib-injector-1.2.8.jar",InjectorHash="9c7f4343e6c82034958ffb48c14a2cb0c85928be7283103ce17da00c6d5a7b10";
    internal const long InjectorBytes=349681;
    internal sealed class Label { internal string Key,Name,Server; internal bool Current; }
    sealed class Stored { public string key,name,uuid,server,access,client; public long saved; }
    sealed class Vault { public string current; public List<Stored> accounts=new List<Stored>(); }
    static void Need(bool ok,string msg){if(!ok)throw new Auth.LoginError(msg);}
    static byte[] Entropy(){return Encoding.UTF8.GetBytes("Starpost.ThirdParty.v1");}
    static string VaultPath(string root){Need(!String.IsNullOrWhiteSpace(root)&&Regex.IsMatch(root,@"\A[a-zA-Z]:[\\/]"),"本机数据目录不可用。");return Path.Combine(root,"auth","third-party-v1.dat");}
    static Vault Read(string root){
        string path=VaultPath(root);if(!File.Exists(path))return new Vault();
        try{
            if(new FileInfo(path).Length>1048576)throw new Exception();
            var raw=ProtectedData.Unprotect(File.ReadAllBytes(path),Entropy(),DataProtectionScope.CurrentUser);
            var v=new JavaScriptSerializer{MaxJsonLength=1048576}.Deserialize<Vault>(Encoding.UTF8.GetString(raw));
            if(v==null||v.accounts==null||v.accounts.Count>8)throw new Exception();return v;
        }catch(Exception){throw new Auth.LoginError("第三方账户记录无法读取，文件可能已损坏。");}
    }
    static void Save(string root,Vault v,CancellationToken ct){
        ct.ThrowIfCancellationRequested();var path=VaultPath(root);Directory.CreateDirectory(Path.GetDirectoryName(path));
        if(v.accounts.Count==0){if(File.Exists(path))File.Delete(path);return;}
        var raw=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(v));
        var blob=ProtectedData.Protect(raw,Entropy(),DataProtectionScope.CurrentUser);var part=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{using(var f=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(blob,0,blob.Length);f.Flush(true);}if(File.Exists(path))File.Replace(part,path,null);else File.Move(part,path);}
        finally{if(File.Exists(part))try{File.Delete(part);}catch{}}
    }
    internal static string NormalizeServer(string input){
        Uri u=null;bool ok=!String.IsNullOrWhiteSpace(input)&&Uri.TryCreate(input.Trim(),UriKind.Absolute,out u);
        Need(ok&&u!=null&&u.Scheme=="https"&&u.IsDefaultPort&&String.IsNullOrEmpty(u.UserInfo)&&String.IsNullOrEmpty(u.Query)&&String.IsNullOrEmpty(u.Fragment),"第三方认证地址须为无查询参数的 HTTPS 地址。");
        string s=u.AbsoluteUri.TrimEnd('/');Need(s.Length<=240,"第三方认证地址过长。");return s;
    }
    internal static string InjectorPath(string root){return Path.Combine(root,"authlib","authlib-injector-"+InjectorVersion+".jar");}
    static string Sha256(string file){using(var sha=SHA256.Create())using(var f=File.OpenRead(file))return BitConverter.ToString(sha.ComputeHash(f)).Replace("-","").ToLowerInvariant();}
    internal static string EnsureInjector(string root,CancellationToken ct){
        var path=InjectorPath(root);if(File.Exists(path)){var fi=new FileInfo(path);if(fi.Length==InjectorBytes&&Sha256(path)==InjectorHash)return path;File.Delete(path);}
        Directory.CreateDirectory(Path.GetDirectoryName(path));var part=path+".part-"+Guid.NewGuid().ToString("N");
        try{
            using(var f=new FileStream(part,FileMode.CreateNew,FileAccess.Write))Engine.Read(InjectorUrl,0,InjectorBytes,ct,(s,resume)=>Engine.Copy(s,f,InjectorBytes,ct));
            Need(new FileInfo(part).Length==InjectorBytes&&Sha256(part)==InjectorHash,"authlib-injector 校验不符，未启用。");File.Move(part,path);return path;
        }catch(Exception ex){if(ct.IsCancellationRequested)throw new OperationCanceledException(ct);var le=ex as Auth.LoginError;if(le!=null)throw;throw new Auth.LoginError("无法获取 authlib-injector，请检查网络后重试。");}
        finally{if(File.Exists(part))try{File.Delete(part);}catch{}}
    }
    static string Post(string url,object payload,CancellationToken ct,out int code){
        var req=(HttpWebRequest)WebRequest.Create(url);req.Method="POST";req.ContentType="application/json; charset=utf-8";req.Accept="application/json";
        req.UserAgent="Starpost/3.5.1 (Windows; third-party account)";req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;req.CookieContainer=null;req.Timeout=req.ReadWriteTimeout=15000;
        var raw=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(payload));req.ContentLength=raw.Length;
        try{using(ct.Register(req.Abort)){using(var s=req.GetRequestStream())s.Write(raw,0,raw.Length);using(var res=(HttpWebResponse)req.GetResponse()){code=(int)res.StatusCode;if(res.ContentLength>2097152)throw new Auth.LoginError("认证服务返回过大。");using(var s=res.GetResponseStream())return ReadLimited(s,2097152);}}}
        catch(WebException we){var r=we.Response as HttpWebResponse;if(r!=null){code=(int)r.StatusCode;r.Close();}else code=0;throw new Auth.LoginError(code==401||code==403?"账号或密码未通过认证服务核验。":"无法连接第三方认证服务，请核对地址与网络。");}
        finally{ct.ThrowIfCancellationRequested();}
    }
    internal static string ReadLimited(Stream s,int limit){
        byte[] buf=new byte[8192];using(var ms=new MemoryStream()){
            int n;while((n=s.Read(buf,0,buf.Length))>0){if(limit<=0||ms.Length+n>limit)throw new Auth.LoginError("认证服务返回过大。");ms.Write(buf,0,n);}
            return Encoding.UTF8.GetString(ms.ToArray());
        }
    }
    static string Field(Dictionary<string,object> d,string key){object v;return d.TryGetValue(key,out v)?v as string:null;}
    internal static void Add(string root,string server,string username,string password,CancellationToken ct){
        Need(!String.IsNullOrWhiteSpace(username)&&username.Length<=254,"请填写第三方账号。");Need(!String.IsNullOrWhiteSpace(password)&&password.Length<=1024,"请填写账号密码。");
        string api=NormalizeServer(server);string client=Guid.NewGuid().ToString("N");
        int code;var text=Post(api+"/authserver/authenticate",new Dictionary<string,object>{{"agent",new Dictionary<string,object>{{"name","Minecraft"},{"version",1}}},{"username",username},{"password",password},{"clientToken",client},{"requestUser",true}},ct,out code);
        Need(code==200,"认证服务拒绝了登录请求。");Dictionary<string,object> data;
        try{data=new JavaScriptSerializer{MaxJsonLength=2097152}.Deserialize<Dictionary<string,object>>(text);}catch{throw new Auth.LoginError("认证服务返回了无法解析的内容。");}
        string access=Field(data,"accessToken"),checkedClient=Field(data,"clientToken");object rawProfile;data.TryGetValue("selectedProfile",out rawProfile);var profile=rawProfile as Dictionary<string,object>;
        string uuid=profile==null?null:Field(profile,"id"),name=profile==null?null:Field(profile,"name");
        Need(!String.IsNullOrEmpty(access)&&access.Length<=4096&&checkedClient==client&&!String.IsNullOrEmpty(uuid)&&Regex.IsMatch(uuid,@"\A[0-9a-fA-F]{32}\z")&&!String.IsNullOrEmpty(name)&&Regex.IsMatch(name,@"\A[A-Za-z0-9_]{1,16}\z"),"认证服务未返回有效的角色档案或令牌。");
        EnsureInjector(root,ct);var v=Read(root);var key=api+"|"+uuid.ToLowerInvariant();
        var rec=v.accounts.Find(x=>x.key==key);if(rec==null){Need(v.accounts.Count<8,"最多保存 8 个第三方账户。");rec=new Stored{key=key};v.accounts.Add(rec);}
        rec.name=name;rec.uuid=uuid.ToLowerInvariant();rec.server=api;rec.access=access;rec.client=checkedClient;rec.saved=DateTime.UtcNow.Ticks;v.current=key;Save(root,v,ct);
    }
    internal static Label[] List(string root){
        try{var v=Read(root);return v.accounts.ConvertAll(x=>new Label{Key=x.key,Name=x.name,Server=x.server,Current=x.key==v.current}).ToArray();}catch{return new Label[0];}
    }
    internal static void Select(string root,string key,CancellationToken ct){var v=Read(root);Need(v.accounts.Exists(x=>x.key==key),"账户记录不存在。");v.current=key;Save(root,v,ct);}
    internal static void Forget(string root,string key,CancellationToken ct){Vault v;try{v=Read(root);}catch(Auth.LoginError){if(key!=null)throw;ct.ThrowIfCancellationRequested();string path=VaultPath(root);if(File.Exists(path))File.Delete(path);return;}v.accounts.RemoveAll(x=>key==null||x.key==key);if(!v.accounts.Exists(x=>x.key==v.current))v.current=v.accounts.Count>0?v.accounts[0].key:"";Save(root,v,ct);}
    internal static GameAccount Active(string root,CancellationToken ct){return Active(root,null,ct);}
    internal static GameAccount Active(string root,string key,CancellationToken ct){
        var v=Read(root);var rec=v.accounts.Find(x=>x.key==(key??v.current));Need(rec!=null,"请先添加并选用第三方账户。");
        string jar=EnsureInjector(root,ct);
        return new GameAccount{Name=rec.name,Uuid=rec.uuid,AccessToken=rec.access,ThirdParty=true,ThirdPartyUrl=rec.server,AuthlibPath=jar,ValidUntil=new DateTime(rec.saved,DateTimeKind.Utc).AddHours(12)};
    }
}
}
