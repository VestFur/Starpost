using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
namespace Starpost {
public static partial class Engine {
    static int ModCost(string name){
        string id=Regex.Replace((name??"").ToLowerInvariant(),@"[^a-z0-9]","");
        if(Regex.IsMatch(id,"^(distanthorizons|terralith|biomesoplenty|tectonic|worldgen|distantpaths|betterend|betternether)"))return 384;
        if(Regex.IsMatch(id,"^(create|allthebiomes|alexsmobs|journeymap|xaerosworldmap|railwaymap|twilightforest|lakeside|islandlife|forestambience|railcraft)"))return 192;
        if(Regex.IsMatch(id,"^(iris|dynamiclights|lambdynamiclights|autumnleaves|snowfall|raillights|continuity|entitytexturefeatures|indium|skytrails)"))return 96;
        if(Regex.IsMatch(id,"^(fabricapi|clothconfig|architectury|modmenu|sodium|lithium|ferritecore|entityculling|appleskin|kotlin|fabriclanguagekotlin)"))return 16;
        return 48;
    }
    // The estimate never takes a machine budget. Execution policy is applied separately.
    internal static int SuggestHeap(IEnumerable<string> enabledIds){
        long mb=2560;
        foreach(string id in enabledIds)mb+=ModCost(id);
        return checked((int)mb);
    }
    internal static int ExecutableHeap(int estimate){return Math.Max(1024,Math.Min(32768,estimate));}
    static string WorkloadId(string file){
        try{
            using(var z=new ZipArchive(new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite),ZipArchiveMode.Read)){
                var entry=z.GetEntry("fabric.mod.json");
                if(entry!=null&&entry.Length<=131072){
                    using(var sr=new StreamReader(entry.Open())){
                        var chars=new char[131073];int n=sr.ReadBlock(chars,0,chars.Length);
                        if(n<chars.Length){
                            var m=new JavaScriptSerializer{MaxJsonLength=131072,RecursionLimit=20}.Deserialize<Dictionary<string,object>>(new string(chars,0,n));
                            object id;if(m!=null&&m.TryGetValue("id",out id)&&id is string&&!String.IsNullOrWhiteSpace((string)id))return (string)id;
                        }
                    }
                }
            }
        }catch(IOException){}catch(InvalidDataException){}catch(InvalidOperationException){}catch(ArgumentException){}catch(UnauthorizedAccessException){}
        return Path.GetFileNameWithoutExtension(file);
    }
    internal static int AutoFor(string root,GameProfile g){
        return SuggestHeap(g!=null&&g.Mods?Starpost.Library.Files(root,g,true).Where(f=>f.EndsWith(".jar",StringComparison.OrdinalIgnoreCase)).Select(WorkloadId):Enumerable.Empty<string>());
    }
}
}
