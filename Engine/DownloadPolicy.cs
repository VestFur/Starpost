using System;
using System.IO;
using System.Net;
using System.Text.RegularExpressions;

namespace Starpost {
public static partial class Engine {
    public static string CustomMirror="";
    public static int DownloadThreads=6,DownloadRetries=2,DownloadTimeoutMs=45000;
    static readonly object ProxyGate=new object();
    public static string NormalizeMirror(string input){
        if(String.IsNullOrWhiteSpace(input))return "";
        string value=input.Trim();
        if(value.Length>240||value.IndexOfAny(new[]{' ','?','#'})>=0)throw new InvalidDataException("镜像地址需为不含查询参数的 HTTPS 地址。");
        Uri uri;
        if(!Uri.TryCreate(value,UriKind.Absolute,out uri)||uri.Scheme!="https"||uri.UserInfo!=""||uri.Fragment!=""||uri.Query!=""||
           String.IsNullOrEmpty(uri.Host)||uri.Host=="localhost"||uri.Host.IndexOf('.')<0||Uri.CheckHostName(uri.Host)!=UriHostNameType.Dns)
            throw new InvalidDataException("自定义镜像需使用有效的 HTTPS 域名。");
        string path=uri.AbsolutePath;
        if(String.IsNullOrEmpty(path))path="/";
        if(!path.EndsWith("/"))path+="/";
        return "https://"+uri.Authority+path;
    }
    public static void ApplyNetwork(string channel,string mirror,string proxyMode,string host,int port,string user,string secret,int threads,int retries,int timeoutSec){
        string mode=String.IsNullOrEmpty(channel)?"auto":channel;
        if(mode!="auto"&&mode!="official"&&mode!="bmclapi"&&mode!="custom")throw new InvalidDataException("请选择有效的下载渠道。");
        string normalized=NormalizeMirror(mirror);
        if(mode=="custom"&&normalized.Length==0)throw new InvalidDataException("使用自定义镜像前，请先填写并保存 HTTPS 镜像地址。");
        IWebProxy proxy;
        string pmode=String.IsNullOrEmpty(proxyMode)?"system":proxyMode;
        if(pmode=="none")proxy=new WebProxy();
        else if(pmode=="system")proxy=WebRequest.GetSystemWebProxy();
        else if(pmode=="custom"){
            if(String.IsNullOrEmpty(host)||!Regex.IsMatch(host,@"\A[A-Za-z0-9][A-Za-z0-9.\-]{0,252}\z"))throw new InvalidDataException("请填写有效的代理主机名或 IP 地址。");
            if(port<1||port>65535)throw new InvalidDataException("代理端口需在 1 到 65535 之间。");
            var p=new WebProxy("http://"+host+":"+port);
            if(!String.IsNullOrEmpty(user)||!String.IsNullOrEmpty(secret))p.Credentials=new NetworkCredential(user??"",secret??"");
            proxy=p;
        }else throw new InvalidDataException("请选择有效的代理方式。");
        lock(ProxyGate){
            Channel=mode;CustomMirror=mode=="custom"?normalized:"";
            DownloadThreads=Math.Max(1,Math.Min(16,threads));
            DownloadRetries=Math.Max(0,Math.Min(5,retries));
            DownloadTimeoutMs=Math.Max(10000,Math.Min(180000,timeoutSec*1000));
            WebRequest.DefaultWebProxy=proxy;
        }
    }
    internal static string ChannelLabel(string channel){
        return channel=="official"?"官方源":channel=="bmclapi"?"国内镜像":channel=="custom"?"自定义镜像":"自动";
    }
    internal static string MirrorLabel(string channel){return channel=="custom"?"自定义镜像":"BMCLAPI";}
}
}
