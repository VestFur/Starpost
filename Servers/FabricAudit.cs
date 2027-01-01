using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Starpost {
public static partial class ServerManifest {
    sealed class Module {
        internal string Key,Version,Top;
        internal bool Personal,Root;
        internal Map Data;
    }
    // Only bounded ZIP metadata is read. No class loading, no extract-to-disk.
    internal sealed class FabricAudit {
        readonly List<Module> entries=new List<Module>();
        readonly Dictionary<string,Module> index=new Dictionary<string,Module>();
        readonly List<Map> declarations=new List<Map>();
        long budget=192L*1024*1024;
        static bool Range(string version,string condition){
            var raw=version.Split('+')[0];
            if(condition=="*"||raw==condition||version==condition)return true;
            Need(!String.IsNullOrWhiteSpace(condition),"版本约束为空。");
            foreach(string term in condition.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries)){
                var m=Regex.Match(term,@"\A(>=|<=|<|>|=|~|\^)?(\d{1,8}(?:\.\d{1,8}){0,5})(?:-[a-zA-Z0-9.]*)?(?:\+[^ ]+)?\z");
                if(!m.Success||!Regex.IsMatch(raw,@"\A\d{1,8}(?:\.\d{1,8}){0,5}\z")||term.Split('+')[0].Contains("-")&&!term.Split('+')[0].EndsWith("-"))
                    throw new InvalidDataException("无法判定模组版本冲突，请停用相关自选并请服主核对。");
                int[] a=raw.Split('.').Select(Int32.Parse).ToArray(), b=m.Groups[2].Value.Split('.').Select(Int32.Parse).ToArray();
                int diff=0;
                for(int i=0;i<Math.Max(a.Length,b.Length)&&diff==0;i++)diff=a.ElementAtOrDefault(i).CompareTo(b.ElementAtOrDefault(i));
                var op=m.Groups[1].Value;
                if(op==">="?diff<0:op=="<="?diff>0:op==">"?diff<=0:op=="<"?diff>=0:
                   op=="~"?diff<0||a[0]!=b[0]||b.Length>1&&a.ElementAtOrDefault(1)!=b[1]:
                   op=="^"?diff<0||a[0]!=b[0]:diff!=0)return false;
            }
            return true;
        }
        static void CheckConflicts(Dictionary<string,Module> index,string id,Map rules){
            foreach(var kv in rules){
                Module other;if(!index.TryGetValue(kv.Key,out other))continue;
                var criteria=kv.Value as object[]??new[]{kv.Value};
                Need(criteria.Length>0&&!criteria.Any(q=>Range(other.Version,q as string??"*")),
                    id+" 与 "+kv.Key+" "+other.Version+" 冲突。请停用相关自选或联系服主。");
            }
        }
        readonly HashSet<string> shared=new HashSet<string>();
        static bool Stable(string v){return Match(v,@"[0-9]{1,8}(?:\.[0-9]{1,8}){0,5}(?:\+[A-Za-z0-9._-]+)?");}
        // Same Fabric ID may be nested in several mods. Keep one numeric stable
        // candidate and verify every declared dependency on that identity later.
        Module ResolveNested(string key,Module a,Module b){
            string duplicate=a.Top+" 与 "+b.Top+" 重复提供 "+key+"，未启用新组合。";
            Need(a.Key==b.Key&&!(a.Root&&b.Root),duplicate);
            if(!a.Personal&&!b.Personal)return b.Root?b:a;
            Need(key==a.Key&&Stable(a.Version)&&Stable(b.Version),duplicate);
            var chosen=a.Root?a:b.Root?b:Range(a.Version,">="+b.Version)?a:b;
            var alternate=chosen==a?b:a;
            // Personal additions may use, never replace, a managed provider.
            Need(!(chosen.Personal&&!alternate.Personal)&&Range(chosen.Version,">="+alternate.Version),duplicate);
            shared.Add(key);return chosen;
        }
        void Scan(ZipArchive z,string top,bool personal,int depth){
            Need(depth<=5&&entries.Count<512&&z.Entries.Count<=120000,"嵌入库过深或过多。");
            var e=z.GetEntry("fabric.mod.json");
            Need(e!=null&&e.Length<=Max&&z.Entries.Count(x=>x.FullName=="fabric.mod.json")==1,"无法核对 Fabric 嵌入库的身份。");
            Map data;
            using(var body=e.Open())data=Decode(Read(body,Max,CancellationToken.None));
            if(depth>0&&S(data,"environment")=="server")return;
            var id=S(data,"id");string version=S(data,"version");
            Need(Match(id,"[a-z][a-z0-9_-]{1,63}")&&!String.IsNullOrWhiteSpace(version),"无法识别 Fabric 模组编号。");
            var m=new Module{Key=id,Version=version,Top=top??id,Root=depth==0,Personal=personal,Data=data};
            entries.Add(m);
            var provides=data.ContainsKey("provides")?(object[])data["provides"]:new object[0];
            foreach(var key in provides.Cast<string>().Concat(new[]{id})){
                Module other;Need(Match(key,"[a-z][a-z0-9_-]{1,63}"),"Fabric 别名不合法。");
                if(index.TryGetValue(key,out other)){
                    index[key]=ResolveNested(key,other,m);
                }else index.Add(key,m);
            }
            if(data.ContainsKey("jars"))foreach(Map item in (object[])data["jars"]){
                var inner=z.GetEntry(S(item,"file"));
                Need(inner!=null&&inner.Length>0&&inner.Length<=32*1024*1024&&(budget-=inner.Length)>=0,"嵌入库缺失或过大。");
                using(var stream=inner.Open())using(var buffer=new MemoryStream(Read(stream,(int)inner.Length,CancellationToken.None)))
                using(var sub=new ZipArchive(buffer,ZipArchiveMode.Read))Scan(sub,m.Top,personal,depth+1);
            }
        }
        internal void Add(string file,Map declaration){
            using(var z=ZipFile.OpenRead(file))Scan(z,null,declaration.ContainsKey("personal")&&true.Equals(declaration["personal"]),0);
            declarations.Add(declaration);
        }
        internal void Finish(){
            foreach(var row in declarations){
                string id=S(row,"fabricId");if(id==null)continue;
                foreach(string alias in ((object[])row["provides"]).Cast<string>()){
                    Module found;
                    Need(index.TryGetValue(alias,out found)&&found.Top==id,"清单声称 "+id+" 提供 "+alias+"，文件中未找到。");
                }
                var conflicts=(Map)row["breaks"];
                foreach(string other in ((object[])row["conflicts"]).Cast<string>())
                    Need(!index.ContainsKey(other)||conflicts.ContainsKey(other),id+" 与 "+other+" 冲突。");
                CheckConflicts(index,id,conflicts);
            }
            foreach(var m in entries){
                foreach(var k in new[]{"breaks","conflicts"})if(m.Data.ContainsKey(k))CheckConflicts(index,m.Key,(Map)m.Data[k]);
                if(m.Data.ContainsKey("depends"))foreach(var dep in (Map)m.Data["depends"]){
                    if(!m.Personal&&!shared.Contains(dep.Key))continue;
                    string version;
                    if(dep.Key=="minecraft")version=Game;
                    else if(dep.Key=="fabricloader")version=Loader;
                    else if(dep.Key=="java")version="25";
                    else{
                        Module other;Need(index.TryGetValue(dep.Key,out other),m.Key+" 缺少 "+dep.Key+"。请先核对前置。");
                        version=other.Version;
                    }
                    var terms=dep.Value as object[]??new[]{dep.Value};
                    Need(terms.Any(t=>Range(version,t as string??"")),m.Key+" 需要其他版本的 "+dep.Key+"。");
                }
            }
        }
        internal string Game;
    }
}
}
