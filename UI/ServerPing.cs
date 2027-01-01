using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Starpost {
// Java Edition Server List Ping. One chosen endpoint only, no port probing.
// https://c4k3.github.io/wiki.vg/Server_List_Ping.html
static class ServerPing {
    internal sealed class Service {
        public readonly string Target;
        public readonly int Port,Priority,Weight;
        public Service(string name,int port,int priority=0,int weight=0){
            Target=name;Port=port;Priority=priority;Weight=weight;
        }
    }
    // Windows DNS_RECORDW header followed by DNS_SRV_DATAW, both pointer aligned.
    [StructLayout(LayoutKind.Sequential)]
    internal struct DnsRecord {
        internal IntPtr Next,Name;
        internal ushort Type,Length;
        internal uint Flags,Ttl,Reserved;
    }
    [StructLayout(LayoutKind.Sequential)]
    internal struct DnsService {
        internal IntPtr Target;
        internal ushort Priority,Weight,Port,Pad;
    }
    [DllImport("dnsapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int DnsQuery_W(string name,ushort type,uint options,IntPtr extra,out IntPtr records,IntPtr reserved);
    [DllImport("dnsapi.dll",ExactSpelling=true)]
    static extern void DnsFree(IntPtr records,int type);
    internal static Service[] ParseRecords(int status,IntPtr head){
        if(status==9501||status==9003)return new Service[0]; // NO_RECORDS, NAME_ERROR
        if(status!=0)throw new IOException("SRV 解析失败");
        var result=new List<Service>();
        for(int i=0;head!=IntPtr.Zero;i++){
            if(i>255)throw new InvalidDataException();
            var r=(DnsRecord)Marshal.PtrToStructure(head,typeof(DnsRecord));
            if(r.Type==33&&(r.Flags&3)==1){
                if(r.Length<Marshal.SizeOf(typeof(DnsService)))throw new InvalidDataException();
                var data=(DnsService)Marshal.PtrToStructure(IntPtr.Add(head,Marshal.SizeOf(typeof(DnsRecord))),typeof(DnsService));
                if(data.Target==IntPtr.Zero)throw new InvalidDataException();
                var target=Marshal.PtrToStringUni(data.Target);
                result.Add(new Service(target,data.Port,data.Priority,data.Weight));
            }
            head=r.Next;
        }
        return result.ToArray();
    }
    static Service[] QuerySystem(string name){
        IntPtr records=IntPtr.Zero;
        try{
            int status=DnsQuery_W(name,33,0x1880,IntPtr.Zero,out records,IntPtr.Zero);
            return ParseRecords(status,records);
        }finally{if(records!=IntPtr.Zero)DnsFree(records,1);}
    }
    static bool Domain(string host){
        return host.Length<=253&&host.Contains(".")&&Uri.CheckHostName(host)==UriHostNameType.Dns&&
            host.Split('.').All(label=>Regex.IsMatch(label,@"\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\z"));
    }
    internal static Service Resolve(string name,int? port,Func<string,Service[]> lookup,Func<int,int> draw){
        IPAddress literal;
        string dns=name.EndsWith(".",StringComparison.Ordinal)?name.Substring(0,name.Length-1):name;
        if(port.HasValue||IPAddress.TryParse(name,out literal)||!Domain(dns))
            return new Service(name,port??25565);
        var records=lookup("_minecraft._tcp."+dns+".");
        if(records.Length==0)return new Service(name,25565);
        if(records.Any(x=>x.Target=="."||x.Target==""))return null;
        int min=records.Min(x=>x.Priority);
        // RFC 2782: lowest priority, zero weights first, inclusive lottery.
        // This status check deliberately does not retry other targets.
        var pool=records.Where(x=>x.Priority==min).OrderBy(x=>x.Weight==0?0:1).ToArray();
        int total=pool.Sum(x=>x.Weight);
        var pick=pool[0];
        if(total==0)pick=pool[draw(pool.Length)];
        else{
            int remaining=draw(total+1);
            foreach(var row in pool)if((remaining-=row.Weight)<=0){pick=row;break;}
        }
        string target=pick.Target.EndsWith(".",StringComparison.Ordinal)?pick.Target.Substring(0,pick.Target.Length-1):pick.Target;
        if(!Domain(target)||pick.Port<1||pick.Port>65535)throw new InvalidDataException();
        return new Service(target,pick.Port);
    }
    static void Var(Stream s, int n) {
        uint v=unchecked((uint)n);
        while(v>=128){s.WriteByte((byte)(v|128));v>>=7;}
        s.WriteByte((byte)v);
    }
    static int Var(Stream s) {
        int v=0;
        for(int shift=0;shift<=21;shift+=7){
            int b=s.ReadByte();if(b<0)throw new EndOfStreamException();
            v|=(b&127)<<shift;if((b&128)==0)return v;
        }
        throw new InvalidDataException();
    }
    static byte[] Read(Stream s,int size){
        if(size<1||size>131072)throw new InvalidDataException();
        var data=new byte[size];
        for(int i=0;i<size;){
            int n=s.Read(data,i,size-i);
            if(n==0)throw new EndOfStreamException();
            i+=n;
        }
        return data;
    }
    internal sealed class PingInfo {
        internal string Summary="未响应";
        internal string ManifestJson;
        internal string Description;
        internal string VersionName;
        internal bool Reachable;
        internal int Online=-1,Max=-1,LatencyMs=-1;
    }
    static PingInfo Parse(Stream s){
        var info=new PingInfo();
        var packet=new MemoryStream(Read(s,Var(s)),false);
        if(Var(packet)!=0)throw new InvalidDataException();
        int size=Var(packet);
        if(size!=packet.Length-packet.Position)throw new InvalidDataException();
        info.Reachable=true;
        var json=new UTF8Encoding(false,true).GetString(Read(packet,size));
        var data=new JavaScriptSerializer{RecursionLimit=16,MaxJsonLength=131072}.DeserializeObject(json) as Dictionary<string,object>;
        object obj,online,max,manifest;
        if(data==null||!(data.ContainsKey("version")||data.ContainsKey("players")||data.ContainsKey("description")))
            throw new InvalidDataException();
        var version=data.TryGetValue("version",out obj)?obj as Dictionary<string,object>:null;
        if(version!=null&&version.TryGetValue("name",out obj)&&obj is string)info.VersionName=CleanText((string)obj,64);
        if(data.TryGetValue("description",out obj)){
            if(obj is string)info.Description=CleanText((string)obj,120);
            else{
                var desc=obj as Dictionary<string,object>;
                if(desc!=null&&desc.TryGetValue("text",out obj)&&obj is string)info.Description=CleanText((string)obj,120);
            }
        }
        if(data.TryGetValue("starpost:manifest",out manifest)&&manifest!=null){
            try{info.ManifestJson=new JavaScriptSerializer{RecursionLimit=20,MaxJsonLength=131072}.Serialize(manifest);}
            catch{info.ManifestJson=null;}
        }
        var players=data.TryGetValue("players",out obj)?obj as Dictionary<string,object>:null;
        if(players==null||!players.TryGetValue("online",out online)||!(online is int)||(int)online<0||(int)online>1000000){
            info.Summary="在线 · 人数未公开";
            return info;
        }
        info.Online=(int)online;
        bool limit=players.TryGetValue("max",out max)&&max is int&&(int)max>=0&&(int)max<=1000000;
        if(limit)info.Max=(int)max;
        info.Summary="在线 "+info.Online+(limit?" / "+info.Max:"")+" 人";
        return info;
    }
    static string CleanText(string value,int limit){
        if(String.IsNullOrEmpty(value))return null;
        var text=Regex.Replace(value,@"§.","");
        text=Regex.Replace(text,@"[\x00-\x1f\x7f]+"," ");
        text=Regex.Replace(text,@"\s+"," ").Trim();
        return text.Length>limit?text.Substring(0,limit):text;
    }
    static bool ExactHost(IPAddress ip){
        if(ip.AddressFamily==AddressFamily.InterNetworkV6)
            return !ip.IsIPv6Multicast&&!ip.Equals(IPAddress.IPv6Any)&&(!ip.IsIPv4MappedToIPv6||ExactHost(ip.MapToIPv4()));
        byte[] b=ip.GetAddressBytes();return b[0]!=0&&b[0]<224&&!ip.Equals(IPAddress.Broadcast);
    }
    public static string Query(string endpoint,CancellationToken ct){
        string ignored;return QueryWithManifest(endpoint,ct,out ignored);
    }
    internal static string QueryWithManifest(string endpoint,CancellationToken ct,out string manifestJson){
        var info=Probe(endpoint,ct);
        manifestJson=info.ManifestJson;
        return info.Summary;
    }
    internal static PingInfo Probe(string endpoint,CancellationToken ct){
        const int budget=4000;
        var info=new PingInfo();
        try{
            var m=Regex.Match(endpoint??"",@"\A(?<name>[a-zA-Z0-9][a-zA-Z0-9.\-]{0,252}|\[[0-9a-fA-F:]+\])(?::(?<port>[0-9]{1,5}))?\z");
            if(!m.Success||Uri.CheckHostName(m.Groups["name"].Value)==UriHostNameType.Unknown)throw new InvalidDataException();
            string host=m.Groups["name"].Value.Trim('[',']');
            int? specified=m.Groups["port"].Success?(int?)int.Parse(m.Groups["port"].Value):null;
            if(specified<1||specified>65535)throw new InvalidDataException();
            ct.ThrowIfCancellationRequested();
            var time=Stopwatch.StartNew();IPAddress target;
            Service selected;
            try{
                selected=Resolve(host,specified,name=>{
                    var answer=Task.Run(()=>QuerySystem(name),ct);
                    if(!answer.Wait(budget,ct))throw new TimeoutException();
                    return answer.Result;
                },new Random(Guid.NewGuid().GetHashCode()).Next);
            }catch(TimeoutException){info.Summary="SRV 查询超时";return info;}
            catch{ct.ThrowIfCancellationRequested();info.Summary="SRV 解析失败，请稍后重试";return info;}
            if(selected==null){info.Summary="SRV 标记服务不可用";return info;}
            int port=selected.Port;
            ct.ThrowIfCancellationRequested();
            if(!IPAddress.TryParse(selected.Target,out target)){
                int elapsed=(int)time.ElapsedMilliseconds;
                if(elapsed>=budget){info.Summary="地址解析超时";return info;}
                var lookup=Dns.GetHostAddressesAsync(selected.Target);
                try{if(!lookup.Wait(budget-elapsed,ct)){info.Summary="地址解析超时";return info;}}
                catch{ct.ThrowIfCancellationRequested();info.Summary="地址解析失败";return info;}
                target=Array.Find(lookup.Result,ExactHost);
            }
            if(target==null||!ExactHost(target)){info.Summary="地址不可用";return info;}
            int left=budget-(int)time.ElapsedMilliseconds;
            if(left<=0)throw new TimeoutException();
            using(var client=new TcpClient(target.AddressFamily))
            using(var timer=new Timer(o=>client.Close(),null,left,Timeout.Infinite))
            using(ct.Register(()=>client.Close())){
                client.NoDelay=true;
                client.Connect(target,port);
                using(var link=client.GetStream()){
                    var payload=new MemoryStream();
                    var hostname=Encoding.UTF8.GetBytes(host);
                    Var(payload,0);Var(payload,-1);Var(payload,hostname.Length);
                    payload.Write(hostname,0,hostname.Length);
                    payload.WriteByte((byte)(port>>8));payload.WriteByte((byte)port);Var(payload,1);
                    var send=new MemoryStream();
                    Var(send,(int)payload.Length);payload.WriteTo(send);
                    Var(send,1);Var(send,0);
                    byte[] sample=BitConverter.GetBytes(IPAddress.HostToNetworkOrder(DateTime.UtcNow.Ticks));
                    Var(send,9);Var(send,1);send.Write(sample,0,sample.Length);
                    var ping=Stopwatch.StartNew();
                    send.WriteTo(link);
                    var parsed=Parse(link);
                    parsed.LatencyMs=-1;
                    try{
                        if(Var(link)!=9||Var(link)!=1)throw new InvalidDataException();
                        var pong=Read(link,8);
                        for(int i=0;i<8;i++)if(pong[i]!=sample[i])throw new InvalidDataException();
                        parsed.LatencyMs=Math.Max(1,(int)ping.ElapsedMilliseconds);
                        parsed.Summary=parsed.Summary+"  ·  "+parsed.LatencyMs+" ms";
                    }catch{parsed.Summary=parsed.Summary+"  ·  延迟未知";}
                    return parsed;
                }
            }
        }catch{return info;}
    }
}
}
