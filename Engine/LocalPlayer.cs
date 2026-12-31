using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace Starpost {
public static partial class Engine {
    // The checked 26.4.1 client derives its offline profile from the exact name.
    // No account object, UUID, user type, launch address or login material is accepted.
    internal static bool LocalVersion(GameProfile g){
        return g!=null && !g.handoff && !g.archived && g.mc=="26.4.1" &&
               String.IsNullOrEmpty(g.external) && ((g.Platform=="vanilla" && g.Runtime=="") || (g.Platform=="fabric" && g.Runtime=="0.20.1"));
    }
    internal static bool LocalName(string name){
        return Regex.IsMatch(name??"", @"\A[A-Za-z0-9_]{1,16}\z");
    }
    internal static Process LaunchLocal(string root,GameProfile expected,string name,CancellationToken ct){
        Need(LocalName(name),"角色名只能用 1 到 16 个英文字母、数字或下划线。");
        Need(LocalVersion(expected),"本机离线启动目前支持 26.4.1 原版或 Fabric 0.20.1。");
        try{
            ct.ThrowIfCancellationRequested();
            using(Lock(Base(root,expected.mc))){
                var g=Starpost.Library.SettingsFor(root,expected.id);
                Need(LocalVersion(g) && g.Runtime==expected.Runtime && g.serverId==expected.serverId,
                     "实例信息已变化，请刷新后重新选择。");
                Starpost.Library.Game(root,expected);
                Starpost.Library.RequireClosed(root,g);
                if(g.serverId!=null)Starpost.Library.CheckManaged(root,g);
                var p=LibraryPlan(root,g.id,g.mc,g.Runtime,false,ct);
                Need(p.Library && p.Forge==null && Installed(p) && (AudioPending(root,g)==0 || p.DeferMusic),
                     "请先核对本实例并完成准备，或明确选择稍后补齐可选音频。");
                p.Load(ct,false);p.CheckMods();p.Audit();p.Runtime(ct,false);
                Need(p.Jars.Any(j=>j.FileName==p.Client && j.Hash=="c51ee711a01fe08367403248f57ab6be85b372ac") &&
                    p.LoaderGame.Count==0, "当前本体或加载器与已核离线版本不一致。");
                foreach(var f in p.Jars.Concat(p.Mods).Concat(new[]{p.LogFile}).Concat(p.Objects))
                    if(!p.DeferMusic||!f.Music||File.Exists(f.FileName))f.Ensure(ct,false);

                var args=VM(p);
                // Main declares accessToken as a required option even with its native
                // offline flag. Supply an empty value. Never synthesize a credential.
                args.AddRange(new[]{"--offlineDeveloperMode","--username",name,
                    "--version",p.LaunchVersion??p.Version,"--gameDir",p.Game,
                    "--assetsDir",p.Assets,"--assetIndex",p.Index,
                    "--accessToken",String.Empty,"--versionType","release"});
                var info=new ProcessStartInfo(p.Java,String.Join(" ",args.Select(Quote))){
                    UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=p.Game
                };
                foreach(string key in new[]{"_JAVA_OPTIONS","JAVA_TOOL_OPTIONS","JDK_JAVA_OPTIONS","CLASSPATH"})
                    info.EnvironmentVariables.Remove(key);
                info.EnvironmentVariables["JAVA_HOME"]=Path.GetDirectoryName(Path.GetDirectoryName(p.Java));
                Need(info.Arguments.Length<32000,"启动路径过长，请选择较短的本机游戏目录。");
                ct.ThrowIfCancellationRequested();
                return Process.Start(info);
            }
        }catch(OperationCanceledException){throw;}
         catch(InvalidDataException){throw;}
         catch{throw new IOException("本地游戏未能启动。请核对运行环境或修复该实例。");}
    }

    // Plain names only. An explicit selection is required for each instance.
    // Storage stays in the launcher's own local profile, outside games and exports.
    internal sealed class LocalRoster {
        public readonly List<string> Names=new List<string>();
        public readonly Dictionary<string,string> Selected=new Dictionary<string,string>();
        internal string Choice(string id){
            string s;return id!=null&&Selected.TryGetValue(id,out s)?s:"";
        }
        static readonly UTF8Encoding Strict=new UTF8Encoding(false,true);
        static string PathFor(string home){
            string f=Path.Combine(home,"local-characters-v1.txt");
            Plan.Ordinary(f);return f;
        }
        internal static LocalRoster Read(string home){
            string file=PathFor(home);
            var r=new LocalRoster();
            if(!File.Exists(file))return r;
            const string err="离线角色记录格式异常，原件已保留。";
            Need(new FileInfo(file).Length<=65536,err);
            foreach(string line in File.ReadAllLines(file,Strict)){
                if(LocalName(line)){
                    Need(!r.Names.Contains(line)&&r.Names.Count<64,err);
                    r.Names.Add(line);
                }else{
                    var kv=line.Split(':');
                    Need(kv.Length==2 && Regex.IsMatch(kv[0],@"\A[0-9a-f]{32}\z") &&
                         r.Names.Contains(kv[1])&&!r.Selected.ContainsKey(kv[0]),err);
                    r.Selected.Add(kv[0],kv[1]);
                }
            }
            return r;
        }
        internal static void Choose(string home,string id,string name){
            Need(LocalName(name),"请输入 1 到 16 个英文字母、数字或下划线。");
            var r=Read(home);
            r.Names.Remove(name);r.Names.Insert(0,name);
            Need(r.Names.Count<=64,"已保存 64 个角色，请选择已有角色。");
            if(id!=null){
                Need(Regex.IsMatch(id,@"\A[0-9a-f]{32}\z"),"请重新选择实例。");
                r.Selected[id]=name;
            }
            string text=String.Join("\n",r.Names.Concat(r.Selected.Select(x=>x.Key+":"+x.Value)));
            Need(text.Length<=65536,"已达到本机角色记录上限。");
            string file=PathFor(home),next=file+"."+Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(home);
            try{
                using(var stream=new FileStream(next,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    var bytes=Strict.GetBytes(text);
                    stream.Write(bytes,0,bytes.Length);stream.Flush(true);
                }
                if(File.Exists(file))File.Replace(next,file,null);else File.Move(next,file);
            }finally{try{if(File.Exists(next))File.Delete(next);}catch{}}
        }
    }
}
}
