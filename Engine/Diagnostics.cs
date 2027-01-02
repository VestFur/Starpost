using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace Starpost {
internal sealed class DiagnosticLog {
    internal string Name,Entry,FilePath;
    internal long Size;
    internal DateTime Modified;
    internal bool Crash,Truncated;
    internal string Text;
}
internal sealed class DiagnosticCrash {
    internal string Name,FilePath,Excerpt;
    internal long Size;
    internal DateTime Modified;
}
internal sealed class DiagnosticReport {
    internal string InstanceName,InstanceLabel,InstanceId;
    internal DateTime Created;
    internal List<DiagnosticLog> Logs=new List<DiagnosticLog>();
    internal List<DiagnosticCrash> Crashes=new List<DiagnosticCrash>();
    internal string ErrorSummary="",LatestTail="",SummaryText="",EnvironmentText="",InstanceText="";
    internal string ExportDir="";
    internal int ErrorBlocks;
    internal bool Truncated;
}
internal static class Diagnostics {
    internal const int MaxTextBytes=2097152;
    internal const int PerLogBytes=262144;
    internal const int MaxLogFiles=24;
    internal const int MaxCrashFiles=12;
    internal const int MaxErrorChars=12000;
    internal const int MaxErrorBlocks=12;
    internal const string AppVersion="3.6.0";
    internal static string Marker{get{return L("[已脱敏]","[REDACTED]");}}
    static string L(string zh,string en){return I18n.IsEnglish?en:zh;}
    internal const string TruncNote="\n[内容已截断]\n";
    static readonly UTF8Encoding Utf8=new UTF8Encoding(false,false);
    const string KeyPattern=@"[A-Za-z0-9_.-]*(?:sessionid|session|authorization|password|passwd|pwd|passcode|passphrase|secret|credential(?:s)?|api[_-]?key|apikey|private[_-]?key|token|cookie|javapin)";
    static readonly Regex PemPrivateRule=new Regex(@"-----BEGIN [A-Z0-9 ]*PRIVATE KEY-----[\s\S]*?(?:-----END [A-Z0-9 ]*PRIVATE KEY-----|$)",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
    static readonly Regex DpapiRule=new Regex(@"AQAAANCMnd8BFdERjHoAwE/Cl\+[A-Za-z0-9+/=]{12,}(?:[ \t]*\r?\n[ \t]*[A-Za-z0-9+/=]+)*",RegexOptions.CultureInvariant);
    static readonly Regex UrlUserInfoRule=new Regex(@"(?i)\b([a-z][a-z0-9+.-]{1,15}://)[^\s/@]+@",RegexOptions.CultureInvariant);
    static readonly Regex UrlQueryRule=new Regex(@"(?i)(?<=[?&])(?<key>(?:access[_-]?token|refresh[_-]?token|id[_-]?token|oauth[_-]?token|token|code|password|passwd|pwd|passphrase|secret|api[_-]?key|apikey|auth(?:orization)?|session[_-]?id|sessionid|sig|signature))=(?<val>[^&#\s""'<>\]\)]+)",RegexOptions.CultureInvariant);
    static readonly Regex AuthHeaderRule=new Regex(@"(?i)\b(?<pre>(?:Proxy-)?Authorization\s*[:=]\s*)[^\r\n]+",RegexOptions.CultureInvariant);
    static readonly Regex CookieHeaderRule=new Regex(@"(?i)\b(?<pre>(?:Set-)?Cookie\s*:\s*)[^\r\n]+",RegexOptions.CultureInvariant);
    static readonly Regex ArgRule=new Regex(@"(?i)(?<pre>--[A-Za-z0-9_-]*(?:authorization|password|passwd|pwd|passcode|passphrase|secret|credential(?:s)?|api[_-]?key|apikey|token)\s*(?:=|\s)\s*)(?<val>""[^""\r\n]*""|'[^'\r\n]*'|[^\s""']+)",RegexOptions.CultureInvariant);
    static readonly Regex EscapedKeyRule=new Regex(@"(?i)(?<pre>\\""(?:"+KeyPattern+@")\\""\s*:\s*\\"")(?:\\.|[^""\\\r\n])*(?<post>\\"")",RegexOptions.CultureInvariant);
    static readonly Regex QuotedKeyRule=new Regex(@"(?i)(?<![A-Za-z0-9_])(?<pre>[""']?(?:"+KeyPattern+@")[""']?\s*[:=]\s*)(?<q>[""'])(?:\\.|(?!\k<q>)[^\r\n])*\k<q>",RegexOptions.CultureInvariant);
    static readonly Regex UnquotedKeyRule=new Regex(@"(?i)(?<![A-Za-z0-9_])(?<pre>[""']?(?:"+KeyPattern+@")[""']?\s*[:=]\s*)(?<val>[^\s&,;""'\[\]\{\}\(\)]+)",RegexOptions.CultureInvariant);
    static readonly Regex BearerRule=new Regex(@"(?i)\b(Bearer)\s+[A-Za-z0-9._~+/=-]{6,}",RegexOptions.CultureInvariant);
    static readonly Regex BasicRule=new Regex(@"(?i)\bBasic\s+[A-Za-z0-9+/=]{16,}={0,2}",RegexOptions.CultureInvariant);
    static readonly Regex ChineseRule=new Regex(@"(?<pre>(?:密码|口令|令牌|密钥|凭据)\s*[:：=]\s*)[^\s，。；;,]+",RegexOptions.CultureInvariant);
    static readonly Regex ErrorLine=new Regex(@"(?i)(?:\b(?:ERROR|FATAL|SEVERE)\b|Caused by:|Minecraft Crash Report|Crash report|Mixin apply failed|[A-Za-z0-9_.$]*Exception\b|[A-Za-z0-9_.$]+Error\b|\b(?:Failed|Unable) to\b)",RegexOptions.CultureInvariant);
    static readonly Regex ArgSecret=new Regex(@"(?i)--[A-Za-z0-9_-]*(?:authorization|password|passwd|pwd|passcode|passphrase|secret|credential(?:s)?|api[_-]?key|apikey|token)\s*(?:=|\s)\s*(?<v>""[^""\r\n]*""|'[^'\r\n]*'|[^\s""']+)",RegexOptions.CultureInvariant);

    internal static string Redact(string text){return Redact(text,null);}
    internal static string Redact(string text,IEnumerable<string> knownSecrets){
        if(String.IsNullOrEmpty(text))return text??"";
        if(knownSecrets!=null)foreach(string secret in knownSecrets)if(!String.IsNullOrEmpty(secret)&&secret.Length>=6)text=text.Replace(secret,Marker);
        text=PemPrivateRule.Replace(text,Marker);
        text=DpapiRule.Replace(text,Marker);
        text=UrlUserInfoRule.Replace(text,delegate(Match m){return m.Groups[1].Value+Marker+"@";});
        text=UrlQueryRule.Replace(text,delegate(Match m){return m.Groups["key"].Value+"="+Marker;});
        text=AuthHeaderRule.Replace(text,delegate(Match m){return m.Groups["pre"].Value+Marker;});
        text=CookieHeaderRule.Replace(text,delegate(Match m){return m.Groups["pre"].Value+Marker;});
        text=ArgRule.Replace(text,delegate(Match m){return m.Groups["pre"].Value+Marker;});
        text=EscapedKeyRule.Replace(text,delegate(Match m){return m.Groups["pre"].Value+Marker+m.Groups["post"].Value;});
        text=QuotedKeyRule.Replace(text,delegate(Match m){return m.Groups["pre"].Value+m.Groups["q"].Value+Marker+m.Groups["q"].Value;});
        text=UnquotedKeyRule.Replace(text,delegate(Match m){return m.Groups["pre"].Value+Marker;});
        text=BearerRule.Replace(text,delegate(Match m){return m.Groups[1].Value+" "+Marker;});
        text=BasicRule.Replace(text,"Basic "+Marker);
        text=ChineseRule.Replace(text,delegate(Match m){return m.Groups["pre"].Value+Marker;});
        return text;
    }
    internal static string RedactPath(string path){
        if(String.IsNullOrEmpty(path))return "";
        string s=Redact(path);
        try{
            string user=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if(!String.IsNullOrEmpty(user)){
                if(user.EndsWith("\\"))user=user.Substring(0,user.Length-1);
                s=Regex.Replace(s,Regex.Escape(user),"%USERPROFILE%",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
            }
        }catch{}
        return s;
    }
    static List<string> SecretValues(GameProfile p){
        var list=new List<string>();
        if(p!=null&&!String.IsNullOrEmpty(p.javaPin)&&p.javaPin.Length>=8)list.Add(p.javaPin);
        string args=(p==null?"":(p.jvmArgs??"")+" "+(p.gameArgs??""));
        foreach(Match m in ArgSecret.Matches(args)){string v=m.Groups["v"].Value.Trim('"').Trim('\'');if(v.Length>=6)list.Add(v);}
        return list;
    }
    static string FitUtf8(string s,int maxBytes){
        if(String.IsNullOrEmpty(s)||maxBytes<=0)return "";
        byte[] all=Utf8.GetBytes(s);
        if(all.Length<=maxBytes)return s;
        int n=maxBytes;
        while(n>0&&(all[n]&0xC0)==0x80)n--;
        return Utf8.GetString(all,0,n);
    }
    static string FitWithNotice(string s,int limit,string notice){
        if(Utf8.GetByteCount(s)<=limit)return s;
        int noteBytes=Utf8.GetByteCount(notice);
        if(limit<=noteBytes)return FitUtf8(s,limit);
        return FitUtf8(s,limit-noteBytes)+notice;
    }
    static string FitKeepTail(string s,int limit,string notice){
        if(Utf8.GetByteCount(s)<=limit)return s;
        int noteBytes=Utf8.GetByteCount(notice);
        int budget=limit-noteBytes;
        if(budget<=0)return FitUtf8(s,limit);
        byte[] all=Utf8.GetBytes(s);
        int start=all.Length-budget;if(start<0)start=0;
        while(start<all.Length&&(all[start]&0xC0)==0x80)start++;
        return Utf8.GetString(all,start,all.Length-start)+notice;
    }
    sealed class TextBudget {
        readonly StringBuilder text=new StringBuilder();
        readonly int limit;readonly string note;int used;
        internal bool Truncated;
        internal TextBudget(int limit,string note){this.limit=limit;this.note=note??"";}
        internal void Append(string s){
            if(String.IsNullOrEmpty(s)||Truncated)return;
            int bytes=Utf8.GetByteCount(s);
            int room=limit-used;
            if(bytes<=room){text.Append(s);used+=bytes;return;}
            int noteBytes=Utf8.GetByteCount(note);
            if(room>noteBytes){
                string part=FitUtf8(s,room-noteBytes);
                text.Append(part);used+=Utf8.GetByteCount(part);
                text.Append(note);used+=noteBytes;
            }else if(room>0){
                string part=FitUtf8(s,room);
                text.Append(part);used+=Utf8.GetByteCount(part);
            }
            Truncated=true;
        }
        internal string Value{get{return text.ToString();}}
    }
    static string ByteSize(long n){
        if(n<1024)return n+" B";
        if(n<1048576)return (n/1024.0).ToString("0.0",CultureInfo.InvariantCulture)+" KiB";
        return (n/1048576.0).ToString("0.0",CultureInfo.InvariantCulture)+" MiB";
    }
    static string CapString(string s,int maxChars,string note){
        if(s==null)return "";
        return s.Length<=maxChars?s:s.Substring(0,maxChars)+note;
    }
    static string Clean(string s){
        if(String.IsNullOrEmpty(s))return "";
        if(s[0]=='\uFEFF')s=s.Substring(1);
        s=s.Replace("\0","");
        return s.Replace("\r\n","\n").Replace('\r','\n');
    }
    sealed class Candidate {
        internal string FilePath,Name,EntryBase;
        internal bool Crash;
        internal long Size;
        internal DateTime Modified;
    }
    static void CollectCandidates(List<Candidate> list,string dir,string nameBase,string entryBase,bool crash,CancellationToken ct){
        if(!Directory.Exists(dir))return;
        try{
            if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)return;
            int added=0;
            foreach(var file in Directory.EnumerateFiles(dir)){
                ct.ThrowIfCancellationRequested();
                if(added>=400)break;
                string name=Path.GetFileName(file);
                string lower=name.ToLowerInvariant();
                bool ok=crash?(lower.EndsWith(".txt")||lower.EndsWith(".log")):(lower.EndsWith(".log")||lower.EndsWith(".log.gz")||lower.EndsWith(".txt"));
                if(!ok)continue;
                FileInfo fi;
                try{fi=new FileInfo(file);if((fi.Attributes&FileAttributes.ReparsePoint)!=0||!fi.Exists)continue;}catch{continue;}
                list.Add(new Candidate{FilePath=file,Name=nameBase+"/"+name,EntryBase=entryBase,Crash=crash,Size=fi.Length,Modified=fi.LastWriteTime});
                added++;
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    static string SafeEntryName(string name){
        var sb=new StringBuilder();
        foreach(char c in name){if(c<32||c=='/'||c=='\\'||c==':')sb.Append('_');else sb.Append(c);}
        string s=sb.ToString();return s.Length>120?s.Substring(0,120):s;
    }
    static string ReadGzip(string path,int maxBytes,out bool cut){
        cut=false;
        try{
            using(var fs=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var gz=new GZipStream(fs,CompressionMode.Decompress)){
                var ms=new MemoryStream();byte[] buffer=new byte[32768];int total=0;
                while(total<maxBytes){int n=gz.Read(buffer,0,Math.Min(buffer.Length,maxBytes-total));if(n<=0)break;ms.Write(buffer,0,n);total+=n;}
                if(total>=maxBytes){int n=gz.Read(buffer,0,1);if(n>0)cut=true;}
                return Utf8.GetString(ms.ToArray());
            }
        }catch(Exception){cut=true;return L("[压缩日志无法读取]","[Compressed log could not be read]");}
    }
    static string ReadSource(Candidate c,int maxBytes,out bool cut){
        cut=false;
        if(c.FilePath.EndsWith(".gz",StringComparison.OrdinalIgnoreCase))return ReadGzip(c.FilePath,maxBytes,out cut);
        using(var fs=new FileStream(c.FilePath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            long len=fs.Length;bool fromStart=c.Crash;long start=0;
            if(len>maxBytes){cut=true;if(!fromStart)start=len-maxBytes;}
            long want=Math.Min((long)maxBytes,len-start);
            if(want<=0)return "";
            fs.Seek(start,SeekOrigin.Begin);
            byte[] buffer=new byte[(int)want];int got=0;
            while(got<buffer.Length){int n=fs.Read(buffer,got,buffer.Length-got);if(n<=0)break;got+=n;}
            return Utf8.GetString(buffer,0,got);
        }
    }
    static bool IsStackLine(string line){
        string t=line.Trim();
        return t.StartsWith("at ",StringComparison.Ordinal)||t.StartsWith("... ",StringComparison.Ordinal)||t.StartsWith("Caused by:",StringComparison.Ordinal)||t.StartsWith("Suppressed:",StringComparison.Ordinal);
    }
    static List<string> LastBlocks(string text,int take){
        var lines=text.Split('\n');var starts=new List<int[]>();
        int i=0;
        while(i<lines.Length){
            if(!ErrorLine.IsMatch(lines[i])){i++;continue;}
            int j=i+1;
            while(j<lines.Length&&j<=i+16&&IsStackLine(lines[j]))j++;
            starts.Add(new int[]{i,j-1});
            i=j;
        }
        var result=new List<string>();
        for(int k=starts.Count-1;k>=0&&result.Count<take;k--){
            var sb=new StringBuilder();
            for(int q=starts[k][0];q<=starts[k][1];q++){
                string line=lines[q].TrimEnd();
                if(sb.Length+line.Length+1>2000){if(sb.Length==0)sb.Append(line.Substring(0,Math.Min(line.Length,2000)));break;}
                if(sb.Length>0)sb.Append('\n');sb.Append(line);
            }
            if(sb.Length>0)result.Add(sb.ToString());
        }
        return result;
    }
    static string CrashExcerpt(string text){
        if(String.IsNullOrEmpty(text))return "";
        var lines=text.Split('\n');var sb=new StringBuilder();int count=0;
        foreach(string raw in lines){
            string t=raw.Trim();
            if(t.Length==0||t.StartsWith("//",StringComparison.Ordinal))continue;
            if(sb.Length>0)sb.Append('\n');
            sb.Append(t.Length>240?t.Substring(0,240):t);
            count++;
            if(count>=10||sb.Length>=900)break;
        }
        return sb.ToString();
    }
    static string ParseJavaVersion(string release){
        try{
            var fi=new FileInfo(release);if(!fi.Exists||fi.Length>131072)return null;
            foreach(string line in File.ReadAllLines(release)){
                if(line.StartsWith("JAVA_VERSION=",StringComparison.Ordinal)){
                    string v=line.Substring("JAVA_VERSION=".Length).Trim().Trim('"');
                    return v.Length>0&&v.Length<=64?v:null;
                }
            }
        }catch{}
        return null;
    }
    static void JavaInfo(string root,GameProfile p,out string path,out string version){
        path=null;version=null;
        if(!String.IsNullOrEmpty(p.java)){
            path=p.java;
            try{
                string home=Path.GetDirectoryName(Path.GetDirectoryName(p.java));
                if(!String.IsNullOrEmpty(home))version=ParseJavaVersion(Path.Combine(home,"release"));
            }catch{}
            return;
        }
        try{
            string rt=Path.Combine(Path.GetFullPath(root),"runtime");
            if(!Directory.Exists(rt))return;
            string[] dirs=Directory.GetDirectories(rt);
            Array.Sort(dirs,StringComparer.OrdinalIgnoreCase);
            foreach(string dir in dirs){
                string exe=Path.Combine(dir,"bin","javaw.exe");
                string rel=Path.Combine(dir,"release");
                if(File.Exists(exe)&&File.Exists(rel)){path=exe;version=ParseJavaVersion(rel);return;}
            }
        }catch{}
    }
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatusEx {
        public uint Length,MemoryLoad;
        public ulong TotalPhys,AvailPhys,TotalPageFile,AvailPageFile,TotalVirtual,AvailVirtual,AvailExtendedVirtual;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
    static bool Memory(out ulong total,out ulong avail){
        total=0;avail=0;
        try{
            var m=new MemoryStatusEx();m.Length=(uint)Marshal.SizeOf(typeof(MemoryStatusEx));
            if(GlobalMemoryStatusEx(ref m)){total=m.TotalPhys;avail=m.AvailPhys;return total>0;}
        }catch{}
        return false;
    }
    static string OsName(){
        try{
            using(var k=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion")){
                if(k!=null){
                    string product=k.GetValue("ProductName") as string;
                    string display=k.GetValue("DisplayVersion") as string;
                    string build=k.GetValue("CurrentBuild") as string;
                    if(!String.IsNullOrEmpty(product)){
                        string s=product;
                        if(!String.IsNullOrEmpty(display))s+=" "+display;
                        if(!String.IsNullOrEmpty(build))s+=" (build "+build+")";
                        return s+" · "+(Environment.Is64BitOperatingSystem?"x64":"x86");
                    }
                }
            }
        }catch{}
        return Environment.OSVersion.VersionString+" · "+(Environment.Is64BitOperatingSystem?"x64":"x86");
    }
    static string FrameworkName(){
        try{
            using(var k=Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full")){
                if(k!=null){
                    object r=k.GetValue("Release");
                    if(r!=null){
                        int release=Convert.ToInt32(r,CultureInfo.InvariantCulture);
                        if(release>=533320)return "4.8.1";
                        if(release>=528040)return "4.8";
                        if(release>=461808)return "4.7.2";
                    }
                }
            }
        }catch{}
        return "4.x";
    }
    static string EnvironmentInfo(string root,GameProfile p){
        var sb=new StringBuilder();
        sb.AppendLine(L("应用: 群星驿站 ","Application: Starpost ")+AppVersion);
        sb.AppendLine(L("系统: ","OS: ")+OsName());
        sb.AppendLine(L("运行时: ","Runtime: ")+".NET Framework "+FrameworkName()+" ("+Environment.Version.ToString()+")");
        ulong total,avail;
        if(Memory(out total,out avail))sb.AppendLine(L("物理内存: ","Physical memory: ")+(total/1073741824.0).ToString("0.0",CultureInfo.InvariantCulture)+L(" GiB 总量 / "," GiB total / ")+(avail/1073741824.0).ToString("0.0",CultureInfo.InvariantCulture)+L(" GiB 可用"," GiB available"));
        else sb.AppendLine(L("物理内存: 未知","Physical memory: unknown"));
        sb.AppendLine(L("进程工作集: ","Process working set: ")+(Environment.WorkingSet/1048576.0).ToString("0.0",CultureInfo.InvariantCulture)+" MiB");
        string javaPath,javaVersion;JavaInfo(root,p,out javaPath,out javaVersion);
        if(String.IsNullOrEmpty(javaPath))sb.AppendLine(L("Java 路径: 未找到","Java path: not found"));
        else sb.AppendLine(L("Java 路径: ","Java path: ")+RedactPath(javaPath)+(File.Exists(javaPath)?"":L(" (文件不存在)"," (file missing)")));
        sb.AppendLine(L("Java 版本: ","Java version: ")+(String.IsNullOrEmpty(javaVersion)?L("未知","unknown"):javaVersion));
        return sb.ToString().TrimEnd();
    }
    static string InstanceInfo(GameProfile p){
        var map=new Dictionary<string,object>();
        map["id"]=p.id??"";
        map["name"]=p.name??"";
        map["minecraft"]=p.mc??"";
        map["loader"]=p.loader??"";
        map["runtime"]=p.Runtime??"";
        map["external"]=p.external??"";
        map["handoff"]=p.handoff;
        map["archived"]=p.archived;
        map["serverManaged"]=p.serverId!=null;
        map["heapMiB"]=p.heapMiB;
        map["windowWidth"]=p.windowWidth;
        map["windowHeight"]=p.windowHeight;
        map["fullscreen"]=p.fullscreen;
        map["java"]=String.IsNullOrEmpty(p.java)?"":RedactPath(p.java);
        map["jvmArgs"]=Redact(p.jvmArgs??"");
        map["gameArgs"]=Redact(p.gameArgs??"");
        return new JavaScriptSerializer{MaxJsonLength=1048576}.Serialize(map);
    }
    internal static string DefaultExportDir(){
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Starpost-Local-330","diagnostics");
    }
    internal static string LogFolder(string root,GameProfile p){
        try{
            if(p==null)return null;
            string lib=Library.Folder(root,p.id);string game=Path.Combine(lib,"game");
            foreach(string d in new[]{Path.Combine(game,"logs"),Path.Combine(lib,"logs"),game,lib})if(Directory.Exists(d))return d;
        }catch{}
        return null;
    }
    internal static DiagnosticReport Read(string root,GameProfile p){return Read(root,p,CancellationToken.None);}
    internal static DiagnosticReport Read(string root,GameProfile p,CancellationToken ct){
        if(p==null)throw new InvalidDataException(L("请选择有效的游戏版本。","Select a valid game instance."));
        string lib=Library.Folder(root,p.id);
        string game=Path.Combine(lib,"game");
        var report=new DiagnosticReport{InstanceName=p.name??"",InstanceLabel=p.Label??"",InstanceId=p.id,Created=DateTime.Now,ExportDir=DefaultExportDir()};
        var logC=new List<Candidate>();var crashC=new List<Candidate>();
        CollectCandidates(logC,Path.Combine(lib,"logs"),"logs","instance-logs",false,ct);
        CollectCandidates(logC,Path.Combine(game,"logs"),"game/logs","game-logs",false,ct);
        CollectCandidates(crashC,Path.Combine(lib,"crash-reports"),"crash-reports","instance-crash-reports",true,ct);
        CollectCandidates(crashC,Path.Combine(game,"crash-reports"),"game/crash-reports","game-crash-reports",true,ct);
        var logs=logC.OrderByDescending(x=>x.Modified).ThenBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).Take(MaxLogFiles).ToList();
        var crashes=crashC.OrderByDescending(x=>x.Modified).ThenBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).Take(MaxCrashFiles).ToList();
        var all=crashes.Concat(logs).OrderByDescending(x=>x.Modified).ThenBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).ToList();
        var secrets=SecretValues(p);
        int usedLogBytes=0;bool anyTruncated=false;
        foreach(var c in all){
            ct.ThrowIfCancellationRequested();
            bool cut=false;string body=null;
            try{
                bool gz=c.FilePath.EndsWith(".gz",StringComparison.OrdinalIgnoreCase);
                string raw=Clean(ReadSource(c,PerLogBytes-160,out cut));
                string prefix=cut?((c.Crash||gz)?L("[文件较大，仅读取开头部分]\n","[Large file: only the beginning was read]\n"):L("[文件较大，仅读取末尾部分]\n","[Large file: only the end was read]\n")):"";
                body=prefix+Redact(raw,secrets);
                if(Utf8.GetByteCount(body)>PerLogBytes){
                    string cutNote=L("\n[单文件输出已截断]\n","\n[Output for this file was truncated]\n");
                    body=c.Crash?FitWithNotice(body,PerLogBytes,cutNote):FitKeepTail(body,PerLogBytes,cutNote);
                    cut=true;
                }
            }catch(IOException){body=L("[无法读取此日志文件]","[This log file could not be read]");cut=true;}
            catch(UnauthorizedAccessException){body=L("[无法读取此日志文件]","[This log file could not be read]");cut=true;}
            bool trunc=cut;
            int remain=MaxTextBytes-usedLogBytes;
            string stored;
            if(remain<=0){stored="";trunc=true;}
            else{
                int bytes=Utf8.GetByteCount(body);
                if(bytes<=remain){stored=body;usedLogBytes+=bytes;}
                else{stored=FitWithNotice(body,remain,L("\n[日志输出已达 2 MiB 上限]\n","\n[Log output reached the 2 MiB limit]\n"));usedLogBytes=MaxTextBytes;trunc=true;}
            }
            report.Logs.Add(new DiagnosticLog{Name=c.Name,Entry=c.EntryBase+"/"+SafeEntryName(Path.GetFileName(c.FilePath))+".txt",FilePath=c.FilePath,Size=c.Size,Modified=c.Modified,Crash=c.Crash,Truncated=trunc,Text=stored});
            if(trunc)anyTruncated=true;
        }
        report.Crashes.Clear();
        foreach(var c in crashes){
            var log=report.Logs.FirstOrDefault(x=>x.FilePath==c.FilePath);
            string text=log==null?"":log.Text;
            report.Crashes.Add(new DiagnosticCrash{Name=c.Name,FilePath=c.FilePath,Size=c.Size,Modified=c.Modified,Excerpt=CrashExcerpt(text)});
        }
        var errorLines=new List<string>();
        foreach(var log in report.Logs.OrderByDescending(l=>l.Modified)){
            if(String.IsNullOrEmpty(log.Text))continue;
            foreach(string block in LastBlocks(log.Text,log.Crash?3:4)){
                if(report.ErrorBlocks>=MaxErrorBlocks)break;
                errorLines.Add("["+log.Name+"]\n"+block);
                report.ErrorBlocks++;
            }
            if(report.ErrorBlocks>=MaxErrorBlocks)break;
        }
        var esb=new StringBuilder();
        esb.Append(L("错误与崩溃摘要（最近优先）\n","Errors and crash summary (newest first)\n"));
        foreach(var crash in report.Crashes){
            esb.Append("\n"+L("[崩溃报告] ","[Crash report] ")+crash.Name+"  ·  "+ByteSize(crash.Size)+"  ·  "+crash.Modified.ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture)+"\n");
            if(!String.IsNullOrEmpty(crash.Excerpt))esb.Append(crash.Excerpt+"\n");
        }
        if(errorLines.Count>0){
            esb.Append("\n"+L("[日志错误片段]\n","[Error excerpts from logs]\n"));
            int idx=0;
            foreach(string item in errorLines){idx++;esb.Append("\n#"+idx+"\n"+item+"\n");}
        }else if(report.Crashes.Count==0)esb.Append(L("未发现明确的错误或崩溃记录。\n","No clear errors or crash records were found.\n"));
        report.ErrorSummary=CapString(esb.ToString(),MaxErrorChars,L("\n[错误摘要已截断]\n","\n[Error summary was truncated]\n"));
        var latest=report.Logs.Where(l=>!l.Crash&&!String.IsNullOrEmpty(l.Text)).OrderByDescending(l=>l.Modified).FirstOrDefault();
        if(latest==null)latest=report.Logs.Where(l=>!String.IsNullOrEmpty(l.Text)).OrderByDescending(l=>l.Modified).FirstOrDefault();
        if(latest!=null){
            var lines=latest.Text.Split('\n');var picked=new List<string>();
            for(int i=lines.Length-1;i>=0&&picked.Count<12;i--){
                string t=lines[i].TrimEnd();if(t.Trim().Length==0)continue;
                if(t.Length>200)t=t.Substring(0,200);
                picked.Insert(0,t);
            }
            report.LatestTail="["+latest.Name+"]\n"+String.Join("\n",picked.ToArray());
            if(report.LatestTail.Length>2000)report.LatestTail=report.LatestTail.Substring(report.LatestTail.Length-2000);
        }
        report.EnvironmentText=EnvironmentInfo(root,p);
        report.InstanceText=InstanceInfo(p);
        var budget=new TextBudget(MaxTextBytes,L("\n[输出已截断]\n","\n[Output was truncated]\n"));
        budget.Append(L("群星驿站 "+AppVersion+" 诊断摘要\n","Starpost "+AppVersion+" diagnostic summary\n"));
        budget.Append(L("生成时间: ","Generated: ")+report.Created.ToString("yyyy-MM-dd HH:mm:ss zzz",CultureInfo.InvariantCulture)+"\n");
        budget.Append(L("版本: ","Instance: ")+report.InstanceName+"   ("+report.InstanceId+")\n");
        budget.Append(L("版本: ","Version: ")+report.InstanceLabel+"\n");
        budget.Append(L("说明: 全文已脱敏，仅用于排查问题；原始日志未修改。\n","Note: All text is redacted and intended only for troubleshooting. Original logs were not modified.\n"));
        budget.Append(L("\n========== 环境信息 ==========\n","\n========== Environment ==========\n")+report.EnvironmentText+"\n");
        budget.Append(L("\n========== 版本配置 ==========\n","\n========== Instance settings ==========\n")+report.InstanceText+"\n");
        budget.Append(L("\n========== 错误与崩溃摘要 ==========\n","\n========== Errors and crash summary ==========\n")+report.ErrorSummary+"\n");
        budget.Append(L("\n========== 日志文件 ==========\n","\n========== Log files ==========\n"));
        if(report.Logs.Count==0)budget.Append(L("未发现日志文件。\n","No log files were found.\n"));
        else foreach(var log in report.Logs)budget.Append("- "+log.Name+"   ·   "+ByteSize(log.Size)+"   ·   "+log.Modified.ToString("yyyy-MM-dd HH:mm:ss",CultureInfo.InvariantCulture)+(log.Truncated?L("   ·   已截断","   ·   truncated"):"")+"\n");
        budget.Append(L("\n========== 脱敏日志 ==========\n","\n========== Redacted logs ==========\n"));
        if(report.Logs.Count==0)budget.Append(L("无日志内容。\n","No log content.\n"));
        foreach(var log in report.Logs){
            if(budget.Truncated)break;
            budget.Append("\n----- "+log.Name+" -----\n");
            if(String.IsNullOrEmpty(log.Text))budget.Append(L("[输出已截断]\n","[Output was truncated]\n"));
            else{budget.Append(log.Text);if(!log.Text.EndsWith("\n"))budget.Append("\n");}
        }
        if(budget.Truncated)anyTruncated=true;
        report.SummaryText=budget.Value;
        report.Truncated=anyTruncated;
        return report;
    }
    static void AddEntry(ZipArchive archive,string name,string text){
        var entry=archive.CreateEntry(name,CompressionLevel.Optimal);
        using(var stream=entry.Open())using(var writer=new StreamWriter(stream,new UTF8Encoding(false)))writer.Write(text??"");
    }
    internal static string Export(string root,GameProfile p,string outputDir=null,Action<string,int> progress=null,CancellationToken ct=default(CancellationToken)){
        if(p==null)throw new InvalidDataException(L("请选择有效的游戏版本。","Select a valid game instance."));
        if(progress!=null)progress(L("读取日志与错误摘要","Read logs and error summary"),5);
        ct.ThrowIfCancellationRequested();
        var report=Read(root,p,ct);
        if(progress!=null)progress(L("生成环境与版本信息","Build environment and instance details"),45);
        ct.ThrowIfCancellationRequested();
        string dir=String.IsNullOrEmpty(outputDir)?DefaultExportDir():outputDir;
        Directory.CreateDirectory(dir);
        string stamp=DateTime.Now.ToString("yyyyMMdd-HHmmss",CultureInfo.InvariantCulture);
        string zip=Path.Combine(dir,"diagnostic-"+stamp+".zip");
        int suffix=1;
        while(File.Exists(zip)){suffix++;zip=Path.Combine(dir,"diagnostic-"+stamp+"-"+suffix+".zip");if(suffix>1000)throw new IOException(L("无法生成唯一的诊断包文件名。","Could not create a unique diagnostic package name."));}
        string part=zip+".part";
        try{
            using(var fs=new FileStream(part,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var archive=new ZipArchive(fs,ZipArchiveMode.Create)){
                ct.ThrowIfCancellationRequested();
                if(progress!=null)progress(L("写入脱敏诊断包","Write redacted diagnostic package"),60);
                AddEntry(archive,"summary.txt",report.SummaryText);
                AddEntry(archive,"errors.txt",report.ErrorSummary);
                AddEntry(archive,"environment.txt",report.EnvironmentText);
                AddEntry(archive,"instance.json",report.InstanceText);
                int total=report.Logs.Count,index=0;
                foreach(var log in report.Logs){
                    ct.ThrowIfCancellationRequested();index++;
                    if(String.IsNullOrEmpty(log.Text))continue;
                    AddEntry(archive,"logs/"+log.Entry,log.Text);
                    if(progress!=null)progress(L("写入脱敏诊断包","Write redacted diagnostic package"),60+(int)(index*35/Math.Max(1,total)));
                }
            }
            if(progress!=null)progress(L("校验诊断包","Verify diagnostic package"),96);
            using(var check=ZipFile.OpenRead(part)){
                if(check.GetEntry("summary.txt")==null||check.GetEntry("environment.txt")==null||check.GetEntry("instance.json")==null)throw new IOException(L("诊断包校验未通过。","Diagnostic package verification failed."));
            }
            ct.ThrowIfCancellationRequested();
            File.Move(part,zip);
            if(progress!=null)progress(L("诊断包已导出","Diagnostic package exported"),100);
            return zip;
        }catch{
            try{if(File.Exists(part))File.Delete(part);}catch{}
            throw;
        }
    }
}
}
