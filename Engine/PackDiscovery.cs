using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Starpost {
    internal sealed class PackSearchHit {
        internal string ProjectId, Title, Description, Author, IconUrl, Updated;
        internal string[] Categories=new string[0];
        internal long Downloads, Follows;
    }
    internal sealed class PackSearchPage {
        internal PackSearchHit[] Hits=new PackSearchHit[0];
        internal int Offset, Limit, Total;
    }
    internal sealed class PackVersion {
        internal string Id, ProjectId, Name, VersionNumber, Type, Date, FileName, Url, Sha512;
        internal string[] GameVersions=new string[0], Loaders=new string[0];
        internal long Size;
    }

    // Public Modrinth metadata is shown without executing anything. Only a primary .mrpack on the pinned CDN,
    // with its exact length and SHA-512, is written to the launcher cache before the normal import preview.
    internal static class PackDiscovery {
        internal const int PageSize=6;
        internal const long MaxPackBytes=536870912L;
        const string ApiRoot="https://api.modrinth.com/v2/";
        const string CdnHost="cdn.modrinth.com";
        static readonly Regex McPattern=new Regex(@"\A[a-zA-Z0-9_.+-]{1,40}\z",RegexOptions.CultureInvariant);
        static readonly Regex HashPattern=new Regex(@"\A[a-fA-F0-9]{128}\z",RegexOptions.CultureInvariant);
        static readonly Regex SafeLoader=new Regex(@"\A(?:fabric|forge|neoforge|quilt)\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex SafeSort=new Regex(@"\A(?:relevance|downloads|follows|newest|updated)\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly Regex IdPattern=new Regex(@"\A[A-Za-z0-9]{8}\z",RegexOptions.CultureInvariant);
        static readonly char[] BadNameChars=Path.GetInvalidFileNameChars();
        static readonly Regex Reserved=new Regex(@"\A(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9]|CLOCK\$)\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        static readonly UTF8Encoding StrictUtf8=new UTF8Encoding(false,true);

        static void Need(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
        static string S(Map m,string key){object v;return m!=null&&m.TryGetValue(key,out v)?v as string:null;}
        static string[] Strings(Map m,string key){
            object v;object[] a=m!=null&&m.TryGetValue(key,out v)?v as object[]:null;
            if(a==null)return new string[0];
            return a.Select(x=>x as string).Where(x=>x!=null).ToArray();
        }
        static long LongValue(Map m,string key){
            object v;if(m==null||!m.TryGetValue(key,out v)||v==null)return 0;
            try{return Convert.ToInt64(v,CultureInfo.InvariantCulture);}catch{return 0;}
        }
        internal static string SearchUrl(string query,string game,string loader,string sort,int offset){
            query=(query??"").Trim();
            if(query.Length>100)query=query.Substring(0,100);
            game=(game??"").Trim();
            if(game.Length>0)Need(McPattern.IsMatch(game),"游戏版本筛选无效。");
            loader=(loader??"").Trim().ToLowerInvariant();
            if(loader.Length>0)Need(SafeLoader.IsMatch(loader),"加载器筛选无效。");
            sort=(sort??"relevance").Trim().ToLowerInvariant();
            if(!SafeSort.IsMatch(sort))throw new InvalidDataException("排序方式无效。");
            if(offset<0||offset>10000||offset%PageSize!=0)throw new InvalidDataException("分页位置无效。");
            var facets=new List<object[]>();
            facets.Add(new[]{"project_type:modpack"});
            if(game.Length>0)facets.Add(new[]{"versions:"+game});
            if(loader.Length>0)facets.Add(new[]{"categories:"+loader});
            string facet=Uri.EscapeDataString(new JavaScriptSerializer().Serialize(facets.ToArray()));
            return ApiRoot+"search?query="+Uri.EscapeDataString(query)+"&index="+sort+"&limit="+PageSize+"&offset="+offset+"&facets="+facet;
        }
        internal static string VersionsUrl(string projectId,string game,string loader){
            Need(Id8(projectId),"整合包编号无效。");
            var parts=new List<string>();
            game=(game??"").Trim();loader=(loader??"").Trim().ToLowerInvariant();
            if(game.Length>0){Need(McPattern.IsMatch(game),"游戏版本筛选无效。");parts.Add("game_versions="+Uri.EscapeDataString(new JavaScriptSerializer().Serialize(new[]{game})));}
            if(loader.Length>0){Need(SafeLoader.IsMatch(loader),"加载器筛选无效。");parts.Add("loaders="+Uri.EscapeDataString(new JavaScriptSerializer().Serialize(new[]{loader})));}
            return ApiRoot+"project/"+projectId+"/version"+(parts.Count==0?"":"?"+String.Join("&",parts.ToArray()));
        }
        static bool Id8(string v){return v!=null&&IdPattern.IsMatch(v);}
        static string SafeText(string value,int limit){return ContentPacks.Clean(value??"",limit);}
        static string SafeIcon(string url){
            if(String.IsNullOrEmpty(url))return null;Uri u;
            if(!Uri.TryCreate(url,UriKind.Absolute,out u)||u.Scheme!=Uri.UriSchemeHttps||!u.IsDefaultPort||u.UserInfo.Length>0||u.Query.Length>0||u.Fragment.Length>0||u.AbsolutePath.Length>512)return null;
            if(!String.Equals(u.Host,"cdn.modrinth.com",StringComparison.OrdinalIgnoreCase)&&!String.Equals(u.Host,"cdn-raw.modrinth.com",StringComparison.OrdinalIgnoreCase))return null;
            return u.AbsoluteUri;
        }
        static bool SafeMrpackName(string name){
            if(String.IsNullOrWhiteSpace(name)||name.Length>170||name!=name.Trim()||name.EndsWith("."))return false;
            if(!name.EndsWith(".mrpack",StringComparison.OrdinalIgnoreCase)||name.Length<=7)return false;
            for(int i=0;i<name.Length;i++){char c=name[i];if(Char.IsControl(c)||Array.IndexOf(BadNameChars,c)>=0)return false;}
            string stem=name.Substring(0,name.IndexOf('.'));
            return !Reserved.IsMatch(stem.Trim());
        }
        internal static void ValidateFileUrl(string url,string projectId,string versionId,string fileName){
            Need(Id8(projectId)&&Id8(versionId)&&SafeMrpackName(fileName),"整合包文件信息无效。");
            Uri u=null;Need(!String.IsNullOrWhiteSpace(url)&&Uri.TryCreate(url,UriKind.Absolute,out u)&&u.Scheme==Uri.UriSchemeHttps&&
                String.Equals(u.Host,CdnHost,StringComparison.OrdinalIgnoreCase)&&u.IsDefaultPort&&u.UserInfo.Length==0&&u.Query.Length==0&&u.Fragment.Length==0,"整合包下载地址无效。");
            string prefix="/data/"+projectId+"/versions/"+versionId+"/";string path=u.AbsolutePath;
            Need(path.StartsWith(prefix,StringComparison.Ordinal),"整合包下载地址与发行信息不符。");
            string tail=path.Substring(prefix.Length);Need(tail.Length>0&&tail.IndexOf('/')<0,"整合包下载地址无效。");
            string decoded;try{decoded=Uri.UnescapeDataString(tail);}catch{throw new InvalidDataException("整合包下载地址无效。");}
            Need(decoded==fileName,"整合包下载地址与文件名不符。");
        }
        static PackSearchPage ParseSearch(object parsed,int offset){
            Map obj=parsed as Map;Need(obj!=null,"Modrinth 返回内容格式异常。");
            object raw;Need(obj.TryGetValue("hits",out raw),"Modrinth 返回内容格式异常。");
            object[] rows=raw as object[];Need(rows!=null,"Modrinth 返回内容格式异常。");
            var list=new List<PackSearchHit>();var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(object item in rows){
                Map row=item as Map;if(row==null||S(row,"project_type")!="modpack")continue;
                string id=S(row,"project_id");if(!Id8(id)||!seen.Add(id))continue;
                string title=SafeText(S(row,"title"),72);if(title.Length==0)title=id;
                list.Add(new PackSearchHit{ProjectId=id,Title=title,Description=SafeText(S(row,"description"),260),Author=SafeText(S(row,"author"),48),
                    IconUrl=SafeIcon(S(row,"icon_url")),Updated=SafeText(S(row,"date_modified"),32),Downloads=LongValue(row,"downloads"),Follows=LongValue(row,"follows"),
                    Categories=Strings(row,"categories").Select(x=>SafeText(x,24)).Where(x=>x.Length>0).Take(8).ToArray()});
            }
            return new PackSearchPage{Hits=list.ToArray(),Offset=offset,Limit=PageSize,Total=Math.Max(list.Count,(int)Math.Min(Int32.MaxValue,LongValue(obj,"total_hits")))};
        }
        internal static PackSearchPage ParseSearchJson(string json,int offset){return ParseSearch(ContentPacks.Deserialize(json),offset);}
        static PackSearchPage SearchCore(string url,int offset,CancellationToken ct){return ParseSearch(ContentPacks.GetJson(url,ct),offset);}
        internal static PackSearchPage Search(string query,string game,string loader,string sort,int offset,CancellationToken ct){
            ct.ThrowIfCancellationRequested();string url=SearchUrl(query,game,loader,sort,offset);ct.ThrowIfCancellationRequested();
            return SearchCore(url,offset,ct);
        }
        static PackVersion[] ParseVersions(object parsed,string projectId,string game,string loader){
            object[] rows=parsed as object[];Need(rows!=null,"Modrinth 版本资料格式异常。");
            var list=new List<PackVersion>();var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(object item in rows){
                Map row=item as Map;if(row==null||S(row,"project_id")!=projectId)continue;
                string id=S(row,"id");if(!Id8(id)||!seen.Add(id))continue;
                string type=(S(row,"version_type")??"").ToLowerInvariant();if(type!="release"&&type!="beta"&&type!="alpha")continue;
                string[] games=Strings(row,"game_versions"),loaders=Strings(row,"loaders").Select(x=>x.ToLowerInvariant()).ToArray();
                if(game!=null&&game.Length>0&&!games.Contains(game,StringComparer.Ordinal))continue;
                if(loader!=null&&loader.Length>0&&!loaders.Contains(loader,StringComparer.OrdinalIgnoreCase))continue;
                object filesRaw;object[] files=row.TryGetValue("files",out filesRaw)?filesRaw as object[]:null;if(files==null||files.Length==0)continue;
                Map chosen=null;
                foreach(object f in files){Map fm=f as Map;if(fm!=null&&fm.ContainsKey("primary")&&Boolean.Equals(fm["primary"],true)){chosen=fm;break;}}
                if(chosen==null)chosen=files[0] as Map;if(chosen==null)continue;
                string fileName=S(chosen,"filename"),url=S(chosen,"url");long size=LongValue(chosen,"size");object hashesRaw;Map hashes=chosen.TryGetValue("hashes",out hashesRaw)?hashesRaw as Map:null;string sha=S(hashes,"sha512");
                if(!Id8(projectId)||!Id8(id)||!SafeMrpackName(fileName)||size<=0||size>MaxPackBytes)continue;
                if(String.IsNullOrEmpty(sha)||!HashPattern.IsMatch(sha))continue;
                try{ValidateFileUrl(url,projectId,id,fileName);}catch(InvalidDataException){continue;}
                string number=SafeText(S(row,"version_number"),48);if(number.Length==0)number=id;
                string name=SafeText(S(row,"name"),80);if(name.Length==0)name=number;
                list.Add(new PackVersion{Id=id,ProjectId=projectId,Name=name,VersionNumber=number,Type=type,Date=SafeText(S(row,"date_published"),32),
                    GameVersions=games.Select(x=>SafeText(x,40)).Where(x=>x.Length>0).Distinct().Take(12).ToArray(),Loaders=loaders.Distinct().Take(8).ToArray(),
                    FileName=fileName,Url=url,Sha512=sha.ToLowerInvariant(),Size=size});
            }
            return list.OrderBy(x=>x.Type=="release"?0:x.Type=="beta"?1:2).ThenByDescending(x=>x.Date,StringComparer.Ordinal).ToArray();
        }
        internal static PackVersion[] ParseVersionsJson(string json,string projectId,string game,string loader){return ParseVersions(ContentPacks.Deserialize(json),projectId,(game??"").Trim(),(loader??"").Trim());}
        internal static PackVersion[] Versions(string projectId,string game,string loader,CancellationToken ct){
            string url=VersionsUrl(projectId,game,loader);ct.ThrowIfCancellationRequested();
            return ParseVersions(ContentPacks.GetJson(url,ct),projectId,(game??"").Trim(),(loader??"").Trim().ToLowerInvariant());
        }
        static string Sha512Of(string file){using(var sha=SHA512.Create())using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();}
        static bool SameFile(string path,PackVersion v){try{if(!File.Exists(path))return false;if(new FileInfo(path).Length!=v.Size)return false;return String.Equals(Sha512Of(path),v.Sha512,StringComparison.OrdinalIgnoreCase);}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}}
        internal static string Download(string cacheDir,PackSearchHit project,PackVersion version,Action<long,long> progress,CancellationToken ct){
            Need(project!=null&&version!=null,"整合包下载信息不完整。");Need(Id8(project.ProjectId)&&Id8(version.Id)&&version.ProjectId==project.ProjectId,"整合包编号无效。");
            Need(SafeMrpackName(version.FileName)&&version.Size>0&&version.Size<=MaxPackBytes&&version.Sha512!=null&&HashPattern.IsMatch(version.Sha512),"整合包文件信息无效。");
            ValidateFileUrl(version.Url,project.ProjectId,version.Id,version.FileName);
            Need(!String.IsNullOrWhiteSpace(cacheDir)&&Path.IsPathRooted(cacheDir),"下载缓存目录无效。");
            if(progress==null)progress=(a,b)=>{};
            string dir=Path.GetFullPath(cacheDir);Directory.CreateDirectory(dir);
            string target=Path.Combine(dir,project.ProjectId+"-"+version.Id+".mrpack");
            if(SameFile(target,version)){progress(version.Size,version.Size);return target;}
            string temp=Path.Combine(dir,"pack-"+Guid.NewGuid().ToString("N")+".part");
            try{
                ct.ThrowIfCancellationRequested();
                var req=(HttpWebRequest)WebRequest.Create(new Uri(version.Url));
                req.AllowAutoRedirect=false;req.Timeout=30000;req.ReadWriteTimeout=30000;req.UserAgent="Starpost/3.6.1";
                try{
                    using(ct.Register(req.Abort))using(var response=(HttpWebResponse)req.GetResponse()){
                        Need(response.StatusCode==HttpStatusCode.OK,"下载源返回异常状态。");
                        Need(String.Equals(response.ResponseUri.Host,CdnHost,StringComparison.OrdinalIgnoreCase),"下载来源不符，已停止。");
                        Need(response.ContentLength<0||response.ContentLength==version.Size,"文件大小与发布信息不符，已停止。");
                        using(var input=response.GetResponseStream())using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,FileOptions.SequentialScan))using(var sha=SHA512.Create()){
                            byte[] buffer=new byte[65536];int n;long total=0,lastPercent=-1;
                            while((n=input.Read(buffer,0,buffer.Length))>0){
                                ct.ThrowIfCancellationRequested();total+=n;Need(total<=version.Size,"文件大小与发布信息不符，已停止。");
                                output.Write(buffer,0,n);sha.TransformBlock(buffer,0,n,null,0);long pct=total*100/version.Size;
                                if(pct!=lastPercent){lastPercent=pct;progress(total,version.Size);}
                            }
                            output.Flush(true);Need(total==version.Size,"文件大小与发布信息不符，已停止。");
                            sha.TransformFinalBlock(new byte[0],0,0);
                            string actual=BitConverter.ToString(sha.Hash).Replace("-","").ToLowerInvariant();
                            Need(String.Equals(actual,version.Sha512,StringComparison.OrdinalIgnoreCase),"文件摘要不符，已停止导入。");
                        }
                    }
                }catch(InvalidDataException){throw;}
                catch(WebException){ct.ThrowIfCancellationRequested();throw new InvalidDataException("下载未完成，请检查网络后重试。");}
                catch(IOException){ct.ThrowIfCancellationRequested();throw new IOException("写入暂存文件失败，请检查磁盘空间与文件占用。");}
                if(File.Exists(target)){Need(SameFile(target,version)==false,"文件已存在且校验有效。");File.Delete(target);}
                File.Move(temp,target);progress(version.Size,version.Size);return target;
            }finally{try{if(File.Exists(temp))File.Delete(temp);}catch{}}
        }
    }
}
