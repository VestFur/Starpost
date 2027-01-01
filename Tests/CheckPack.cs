using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace Starpost {
    internal static class CheckPack {
        static int passed=0, failed=0;
        static string sha512a=new string('a',128);
        static void That(bool ok,string what){if(ok)passed++;else{failed++;Console.WriteLine("FAIL "+what);}}
        static bool Bad(Action run){try{run();return false;}catch(InvalidDataException){return true;}}
        static PackSearchPage Parse(string json,int offset){return PackDiscovery.ParseSearchJson(json,offset);}
        static string SearchFixture(){
            return "{\"hits\":["+
                "{\"project_id\":\"A1b2C3d4\",\"project_type\":\"modpack\",\"title\":\"Test Pack\",\"description\":\"desc\",\"author\":\"maker\",\"downloads\":123,\"follows\":4,\"date_modified\":\"2026-01-01T00:00:00Z\",\"icon_url\":\"https://cdn.modrinth.com/data/A1b2C3d4/icon.png\",\"categories\":[\"fabric\",\"adventure\"]},"+
                "{\"project_id\":\"EvilHost\",\"project_type\":\"modpack\",\"title\":\"Other\",\"icon_url\":\"http://evil.invalid/x.png\"},"+
                "{\"project_id\":\"Mod12345\",\"project_type\":\"mod\",\"title\":\"Not a pack\"},"+
                "{\"project_id\":\"Bad Id!!\",\"project_type\":\"modpack\",\"title\":\"Bad id\"}"+
            "],\"total_hits\":2,\"offset\":0,\"limit\":6}";
        }
        static string Version(string id,string kind,string filename,string url,string date){
            return "{\"id\":\""+id+"\",\"project_id\":\"A1b2C3d4\",\"version_number\":\""+id+"\",\"name\":\"Name "+id+"\",\"version_type\":\""+kind+"\",\"date_published\":\""+date+"\",\"game_versions\":[\"26.4.1\"],\"loaders\":[\"fabric\"],\"files\":[{\"primary\":true,\"filename\":\""+filename+"\",\"url\":\""+url+"\",\"hashes\":{\"sha512\":\""+sha512a+"\"},\"size\":1024}]}";
        }
        static string VersionFixture(){
            string good="https://cdn.modrinth.com/data/A1b2C3d4/versions/V1a2B3c4/My%20Pack.mrpack";
            return "["+
                Version("V1a2B3c4","beta","My Pack.mrpack",good,"2026-01-02T00:00:00Z")+","+
                Version("V2a2B3c4","release","pack.mrpack","https://cdn.modrinth.com/data/A1b2C3d4/versions/V2a2B3c4/pack.mrpack","2026-01-01T00:00:00Z")+","+
                Version("V3a2B3c4","release","evil.mrpack","https://evil.invalid/data/A1b2C3d4/versions/V3a2B3c4/evil.mrpack","2026-01-03T00:00:00Z")+","+
                Version("V4a2B3c4","release","edge.zip","https://cdn.modrinth.com/data/A1b2C3d4/versions/V4a2B3c4/edge.zip","2026-01-03T00:00:00Z")+","+
                Version("V5a2B3c4","release","wrong.mrpack","https://cdn.modrinth.com/data/A1b2C3d4/versions/V5a2B3c4/actual.mrpack","2026-01-03T00:00:00Z")+","+
                Version("V6a2B3c4","release","trav.mrpack","https://cdn.modrinth.com/data/A1b2C3d4/versions/V6a2B3c4/../x.mrpack","2026-01-03T00:00:00Z")+
            "]";
        }
        public static int Main(string[] args){
            string cache=args.Length>0?args[0]:Path.Combine(Path.GetTempPath(),"StarpostPackCheck");
            try{
                string url=PackDiscovery.SearchUrl("sky pack","26.4.1","fabric","downloads",12);
                That(url.Contains("project_type%3Amodpack")&&url.Contains("versions%3A26.4.1")&&url.Contains("categories%3Afabric"),"search facets for pack, game and loader");
                That(url.Contains("limit=6")&&url.Contains("offset=12")&&url.Contains("index=downloads")&&url.Contains("query=sky%20pack"),"search query, sort and pagination");
                That(Bad(()=>PackDiscovery.SearchUrl("","", "","bad",0)),"unknown sort rejected");
                That(Bad(()=>PackDiscovery.SearchUrl("","../x", "","relevance",0)),"invalid game filter rejected");
                That(Bad(()=>PackDiscovery.SearchUrl("","", "neo-forge","relevance",0)),"unknown loader rejected");
                That(Bad(()=>PackDiscovery.SearchUrl("","", "","relevance",1)),"unaligned offset rejected");
                That(Bad(()=>PackDiscovery.SearchUrl("","", "","relevance",10006)),"oversized offset rejected");
                var page=Parse(SearchFixture(),0);
                That(page.Hits.Length==2,"search keeps only valid modpacks");
                That(page.Total==2&&page.Offset==0&&page.Limit==6,"search paging metadata");
                That(page.Hits[0].Title=="Test Pack"&&page.Hits[0].Author=="maker"&&page.Hits[0].Downloads==123&&page.Hits[0].Categories.Length==2,"search metadata fields");
                That(page.Hits[0].IconUrl!=null&&page.Hits[0].IconUrl.StartsWith("https://cdn.modrinth.com/"),"trusted icon URL kept");
                That(page.Hits.Length>1&&page.Hits[1].IconUrl==null,"untrusted icon URL omitted");
                That(Bad(()=>Parse("{}",0)),"malformed search JSON rejected");
                That(Bad(()=>Parse("{\"hits\":{}}",0)),"wrong hits type rejected");
                string vurl=PackDiscovery.VersionsUrl("A1b2C3d4","26.4.1","fabric");
                That(vurl.Contains("project/A1b2C3d4/version?")&&vurl.Contains("game_versions=")&&vurl.Contains("loaders="),"version URL carries both filters");
                That(Bad(()=>PackDiscovery.VersionsUrl("../bad","","")),"invalid project id rejected");
                var versions=PackDiscovery.ParseVersionsJson(VersionFixture(),"A1b2C3d4","26.4.1","fabric");
                That(versions.Length==2,"versions keep valid primary .mrpack files");
                That(versions[0].Id=="V2a2B3c4"&&versions[0].Type=="release"&&versions[0].Size==1024&&versions[0].Sha512==sha512a,"release is sorted before beta");
                That(versions.Any(v=>v.FileName=="My Pack.mrpack"),"encoded filename accepted");
                That(versions.All(v=>v.FileName!="evil.mrpack"&&v.FileName!="edge.zip"&&v.FileName!="trav.mrpack"),"unsafe URLs and names filtered");
                That(PackDiscovery.ParseVersionsJson(VersionFixture(),"A1b2C3d4","1.21.1","fabric").Length==0,"game filter excludes nonmatching versions");
                That(PackDiscovery.ParseVersionsJson(VersionFixture(),"A1b2C3d4","26.4.1","forge").Length==0,"loader filter excludes nonmatching versions");
                That(Bad(()=>PackDiscovery.ParseVersionsJson("{}","A1b2C3d4","","")),"malformed version JSON rejected");
                string good="https://cdn.modrinth.com/data/A1b2C3d4/versions/V1a2B3c4/pack.mrpack";
                PackDiscovery.ValidateFileUrl(good,"A1b2C3d4","V1a2B3c4","pack.mrpack");
                That(Bad(()=>PackDiscovery.ValidateFileUrl("http://cdn.modrinth.com/data/A1b2C3d4/versions/V1a2B3c4/pack.mrpack","A1b2C3d4","V1a2B3c4","pack.mrpack")),"HTTP URL rejected");
                That(Bad(()=>PackDiscovery.ValidateFileUrl("https://cdn.modrinth.com.evil.invalid/data/A1b2C3d4/versions/V1a2B3c4/pack.mrpack","A1b2C3d4","V1a2B3c4","pack.mrpack")),"lookalike host rejected");
                That(Bad(()=>PackDiscovery.ValidateFileUrl("https://u@cdn.modrinth.com/data/A1b2C3d4/versions/V1a2B3c4/pack.mrpack","A1b2C3d4","V1a2B3c4","pack.mrpack")),"userinfo rejected");
                That(Bad(()=>PackDiscovery.ValidateFileUrl(good+"?x=1","A1b2C3d4","V1a2B3c4","pack.mrpack")),"query rejected");
                That(Bad(()=>PackDiscovery.ValidateFileUrl(good+"#x","A1b2C3d4","V1a2B3c4","pack.mrpack")),"fragment rejected");
                That(Bad(()=>PackDiscovery.ValidateFileUrl(good,"OtherId1","V1a2B3c4","pack.mrpack")),"wrong project path rejected");
                That(Bad(()=>PackDiscovery.ValidateFileUrl(good,"A1b2C3d4","V1a2B3c4","pack.txt")),"non-mrpack extension rejected");
                That(Bad(()=>PackDiscovery.ValidateFileUrl(good,"A1b2C3d4","V1a2B3c4","Pack.mrpack")),"filename mismatch rejected");
                if(args.Length>1&&args[1]=="--live"){
                    var live=PackDiscovery.Search("sky","1.21.1","fabric","downloads",0,CancellationToken.None);
                    That(live.Total>0&&live.Hits.Length>0,"live Modrinth search returns compatible packs");
                    Console.WriteLine("LIVE_SEARCH total="+live.Total+" first="+(live.Hits.Length>0?live.Hits[0].Title:"-"));
                    PackSearchHit small=null;PackVersion chosen=null;
                    foreach(var hit in live.Hits){
                        var vs=PackDiscovery.Versions(hit.ProjectId,"1.21.1","fabric",CancellationToken.None);
                        Console.WriteLine("LIVE_VERSIONS "+hit.Title+" count="+vs.Length+" sizes="+String.Join(",",vs.Select(x=>x.Size.ToString()).ToArray())); foreach(var v in vs.OrderBy(x=>x.Size))if(v.Size>0&&v.Size<20*1024*1024){small=hit;chosen=v;break;}
                        if(chosen!=null)break;
                    }
                    if(chosen==null)That(true,"no pack under 20 MiB among first six; download not exercised");
                    else{
                        Directory.CreateDirectory(cache);
                        string file=PackDiscovery.Download(cache,small,chosen,(a,b)=>{},CancellationToken.None);
                        That(File.Exists(file)&&new FileInfo(file).Length==chosen.Size,"live pack downloaded with exact size");
                        using(var zip=System.IO.Compression.ZipFile.OpenRead(file))That(zip.Entries.Any(e=>e.FullName=="modrinth.index.json"),"downloaded mrpack contains modrinth.index.json");
                        string again=PackDiscovery.Download(cache,small,chosen,(a,b)=>{},CancellationToken.None);
                        That(again==file,"second download reuses verified cache file");
                        Console.WriteLine("LIVE_DOWNLOAD pack="+small.Title+" id="+chosen.Id+" bytes="+chosen.Size);
                    }
                }
            }catch(Exception e){failed++;Console.WriteLine("FAIL unexpected "+e.GetType().Name+": "+e.Message);}
            Console.WriteLine("TOTAL="+(passed+failed)+" PASS="+passed+" FAIL="+failed);
            return failed==0?0:1;
        }
    }
}
