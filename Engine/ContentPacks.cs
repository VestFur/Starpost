using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace Starpost {
    internal enum ContentPackType { ResourcePack, ShaderPack, DataPack }

    internal sealed class ContentPackEntry {
        internal string File;
        internal string Name;
        internal bool Enabled;
        internal bool Directory;
        internal long Bytes;
    }

    internal sealed class ContentSearchHit {
        internal string ProjectId, Title, Author, Description;
        internal string VersionId, VersionNumber, Loader, FileName, Url, Sha512, Issue;
        internal int Size;
        internal bool Ready { get { return Issue==null && Url!=null; } }
    }

    internal sealed class ContentSearchPage {
        internal ContentSearchHit[] Hits=new ContentSearchHit[0];
        internal int Offset, Limit, Total;
    }

    internal sealed class ContentDownloadResult {
        internal string FileName, OriginalName, Message;
        internal bool Reused, Renamed;
    }

    // Local content management stays inside one instance. Online files are pinned to Modrinth's CDN,
    // a single primary ZIP, exact size and SHA-512 before entering the game directory.
    internal static class ContentPacks {
        internal const int MaxLocalBytes=1073741824;
        internal const int MaxOnlineBytes=536870912;
        internal const int PageSize=6;
        internal const int MaxJsonBytes=8*1024*1024;
        const string ApiRoot="https://api.modrinth.com/v2/";
        const string CdnHost="cdn.modrinth.com";
        static readonly char[] BadFileNameChars=Path.GetInvalidFileNameChars();
        static readonly UTF8Encoding StrictUtf8=new UTF8Encoding(false,true);
        static readonly Regex IdPattern=new Regex(@"\A[A-Za-z0-9]{8}\z",RegexOptions.CultureInvariant);
        static readonly Regex McPattern=new Regex(@"\A[a-zA-Z0-9_.+-]{1,40}\z",RegexOptions.CultureInvariant);
        static readonly Regex HashPattern=new Regex(@"\A[a-f0-9]{128}\z",RegexOptions.CultureInvariant);
        static readonly Regex ReservedPattern=new Regex(@"\A(?:CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])\z",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

        sealed class PackProblem:Exception { internal PackProblem(string message):base(message){} }

        static void Need(bool ok,string message){if(!ok)throw new InvalidDataException(message);}
        static void Bad(bool ok,string message){if(!ok)throw new PackProblem(message);}
        static string S(Map m,string key){object v;return m!=null&&m.TryGetValue(key,out v)?v as string:null;}
        static object[] Arr(Map m,string key){object v;return m!=null&&m.TryGetValue(key,out v)?v as object[]:null;}
        static string[] Strings(Map m,string key){
            object[] a=Arr(m,key);
            return a==null?new string[0]:a.Select(x=>x as string).Where(x=>x!=null).ToArray();
        }
        static int IntValue(Map m,string key,int fallback){
            object v;if(m==null||!m.TryGetValue(key,out v)||v==null)return fallback;
            try{return Convert.ToInt32(v,System.Globalization.CultureInfo.InvariantCulture);}catch{return fallback;}
        }
        static bool ReadSize(Map m,out int size){
            size=0;object raw;if(m==null||!m.TryGetValue("size",out raw)||raw==null)return false;
            try{long n=Convert.ToInt64(raw,System.Globalization.CultureInfo.InvariantCulture);if(n<=0||n>Int32.MaxValue)return false;size=(int)n;return true;}
            catch{return false;}
        }
        static bool IsNumber(object v){
            if(v==null)return false;
            return v is int||v is long||v is short||v is byte||v is uint||v is ulong||v is ushort||v is sbyte||v is decimal||v is double||v is float;
        }
        static bool IsNumberArray(object v){
            object[] a=v as object[];if(a==null||a.Length==0||a.Length>8)return false;
            foreach(object x in a)if(!IsNumber(x))return false;return true;
        }
        internal static string Clean(string value,int limit){
            if(String.IsNullOrEmpty(value))return "";
            string s=Regex.Replace(value,@"[\p{C}\s]+"," ").Trim();
            if(s.Length>limit)s=s.Substring(0,limit).Trim();return s;
        }
        internal static string TypeName(ContentPackType type){
            if(type==ContentPackType.ResourcePack)return "resourcepack";
            if(type==ContentPackType.ShaderPack)return "shader";
            if(type==ContentPackType.DataPack)return "data";
            throw new InvalidDataException("内容类型无效。");
        }
        internal static string KindLabel(ContentPackType type){
            if(type==ContentPackType.ResourcePack)return "资源包";
            if(type==ContentPackType.ShaderPack)return "光影包";
            if(type==ContentPackType.DataPack)return "数据包";
            throw new InvalidDataException("内容类型无效。");
        }
        internal static bool Id8(string value){return value!=null && IdPattern.IsMatch(value);}
        static bool SafeLeaf(string name){
            if(String.IsNullOrWhiteSpace(name)||name.Length>170)return false;
            if(name!=name.Trim()||name.StartsWith(".")||name.EndsWith("."))return false;
            for(int i=0;i<name.Length;i++){char c=name[i];if(Char.IsControl(c)||Array.IndexOf(BadFileNameChars,c)>=0)return false;}
            string stem=name;int dot=stem.IndexOf('.');if(dot>=0)stem=stem.Substring(0,dot);
            return !ReservedPattern.IsMatch(stem.Trim());
        }
        static bool IsDisabledName(string name){
            return !String.IsNullOrEmpty(name)&&name.EndsWith(".disabled",StringComparison.OrdinalIgnoreCase);
        }
        static bool IsZipLeaf(string name){
            return !String.IsNullOrEmpty(name)&&name.Length>4&&name.EndsWith(".zip",StringComparison.OrdinalIgnoreCase)&&
                !IsDisabledName(name)&&SafeLeaf(name);
        }
        static bool PathTaken(string path){return File.Exists(path)||Directory.Exists(path);}
        static bool TryAttributes(string path,out FileAttributes attr){
            attr=0;try{attr=File.GetAttributes(path);return true;}
            catch(FileNotFoundException){return false;}catch(DirectoryNotFoundException){return false;}
        }
        static string CheckedGame(string root,GameProfile p){
            Need(p!=null&&!String.IsNullOrWhiteSpace(p.id),"版本信息无效。");
            try{return Library.Game(root,p);}
            catch(InvalidDataException e){
                if((e.Message??"").Contains("游戏库"))throw new InvalidDataException("版本信息已变化，请重新打开内容中心。");
                throw;
            }
        }
        internal static string FolderPath(string root,GameProfile p,ContentPackType type,string world=null){
            string game=CheckedGame(root,p);string dir;
            if(type==ContentPackType.DataPack){
                Need(!String.IsNullOrEmpty(world)&&SafeLeaf(world),"请选择有效世界。");
                string saves=Path.Combine(game,"saves");Library.Check(saves);
                string w=Path.Combine(saves,world);Library.Check(w);FileAttributes attr;
                Need(TryAttributes(w,out attr)&&(attr&FileAttributes.Directory)!=0&&(attr&FileAttributes.ReparsePoint)==0,"所选世界不存在，请刷新世界列表。");
                dir=Path.Combine(w,"datapacks");
            }else if(type==ContentPackType.ResourcePack)dir=Path.Combine(game,"resourcepacks");
            else if(type==ContentPackType.ShaderPack)dir=Path.Combine(game,"shaderpacks");
            else throw new InvalidDataException("内容类型无效。");
            Library.Check(dir);return dir;
        }
        internal static string EnsureFolder(string root,GameProfile p,ContentPackType type,string world=null){
            Need(!p.archived,"版本已归档，仅可查看内容。");
            string dir=FolderPath(root,p,type,world);
            Library.RequireClosed(root,p);
            Directory.CreateDirectory(dir);Library.Check(dir);return dir;
        }
        internal static string[] Worlds(string root,GameProfile p){
            string game=CheckedGame(root,p);string saves=Path.Combine(game,"saves");Library.Check(saves);
            if(!Directory.Exists(saves))return new string[0];
            var list=new List<string>();
            foreach(string dir in Directory.EnumerateDirectories(saves)){
                try{
                    FileAttributes attr;if(!TryAttributes(dir,out attr)||(attr&FileAttributes.ReparsePoint)!=0)continue;
                    string name=Path.GetFileName(dir);if(SafeLeaf(name))list.Add(name);
                }catch(IOException){}catch(UnauthorizedAccessException){}
            }
            return list.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n=>n,StringComparer.CurrentCultureIgnoreCase).ToArray();
        }
        internal static ContentPackEntry[] List(string root,GameProfile p,ContentPackType type,string world=null){
            string dir=FolderPath(root,p,type,world);
            if(!Directory.Exists(dir))return new ContentPackEntry[0];
            var entries=new List<ContentPackEntry>();
            foreach(string full in Directory.EnumerateFileSystemEntries(dir)){
                FileAttributes attr;if(!TryAttributes(full,out attr)||(attr&FileAttributes.ReparsePoint)!=0)continue;
                bool isDir=(attr&FileAttributes.Directory)!=0;string leaf=Path.GetFileName(full);
                bool disabled=IsDisabledName(leaf);string baseName=disabled?leaf.Substring(0,leaf.Length-9):leaf;
                if(baseName.Length==0)continue;
                if(isDir){if(!SafeLeaf(baseName)||IsDisabledName(baseName))continue;}
                else{if(!IsZipLeaf(baseName))continue;}
                long bytes=-1;if(!isDir){try{bytes=new FileInfo(full).Length;}catch{bytes=-1;}}
                entries.Add(new ContentPackEntry{File=leaf,Name=baseName,Enabled=!disabled,Directory=isDir,Bytes=bytes});
            }
            return entries.OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenByDescending(e=>e.Enabled).ToArray();
        }

        internal static void ValidatePackFile(string file,ContentPackType type){
            Library.Check(file);FileAttributes attr;
            Need(TryAttributes(file,out attr)&&(attr&FileAttributes.Directory)==0&&(attr&FileAttributes.ReparsePoint)==0,"文件不存在或类型不符。");
            var info=new FileInfo(file);Need(info.Length>0&&info.Length<=MaxLocalBytes,"ZIP 文件为空或超过 1 GiB。");
            try{using(var zip=ZipFile.OpenRead(file))CheckZip(zip,type);}
            catch(PackProblem e){throw new InvalidDataException(e.Message);}
            catch(InvalidDataException){throw new InvalidDataException("文件不是有效的 ZIP 压缩包。");}
            catch(NotSupportedException){throw new InvalidDataException("文件不是有效的 ZIP 压缩包。");}
            catch(IOException){throw new IOException("文件正在被其他程序使用，请关闭后重试。");}
        }
        internal static void ValidatePackDirectory(string path,ContentPackType type){
            Library.Check(path);FileAttributes attr;
            Need(TryAttributes(path,out attr)&&(attr&FileAttributes.Directory)!=0&&(attr&FileAttributes.ReparsePoint)==0,"文件夹不存在或类型不符。");
            if(type==ContentPackType.ShaderPack)return;
            string meta=Path.Combine(path,"pack.mcmeta");Library.Check(meta);FileAttributes ma;
            Need(TryAttributes(meta,out ma)&&(ma&FileAttributes.Directory)==0&&(ma&FileAttributes.ReparsePoint)==0,"文件夹根目录缺少 pack.mcmeta。");
            Need(new FileInfo(meta).Length<=1048576,"pack.mcmeta 过大。");
            try{CheckMcmeta(File.ReadAllBytes(meta));}catch(PackProblem e){throw new InvalidDataException(e.Message);}
        }
        static void CheckZip(ZipArchive zip,ContentPackType type){
            int count=zip.Entries.Count;Bad(count>0&&count<=100000,count==0?"ZIP 文件为空。":"ZIP 内文件数量过多。");
            foreach(ZipArchiveEntry e in zip.Entries){
                string n=e.FullName??"";Bad(n.Length>0,"ZIP 内存在空路径。");
                Bad(!n.StartsWith("/")&&!n.StartsWith("\\")&&n.IndexOf('\\')<0&&n.IndexOf(':')<0,"ZIP 内存在不安全的路径。");
                string[] parts=n.Split('/');for(int i=0;i<parts.Length;i++)Bad(parts[i]!=".."&&parts[i]!=".","ZIP 内存在不安全的路径。");
            }
            if(type==ContentPackType.ShaderPack)return;
            ZipArchiveEntry meta=null;foreach(ZipArchiveEntry e in zip.Entries){if(e.FullName=="pack.mcmeta"){meta=e;break;}}
            Bad(meta!=null,"ZIP 根目录缺少 pack.mcmeta。");
            const int limit=1048576;byte[] data;
            using(var input=meta.Open())using(var buffer=new MemoryStream()){
                byte[] chunk=new byte[8192];int n;
                while((n=input.Read(chunk,0,chunk.Length))>0){Bad(buffer.Length+n<=limit,"pack.mcmeta 过大。");buffer.Write(chunk,0,n);}
                data=buffer.ToArray();
            }
            CheckMcmeta(data);
        }
        static void CheckMcmeta(byte[] data){
            string text;try{text=StrictUtf8.GetString(data);}catch(ArgumentException){throw new PackProblem("pack.mcmeta 不是有效的 UTF-8 文本。");}
            if(text.Length>0&&text[0]=='\uFEFF')text=text.Substring(1);
            object parsed;
            try{parsed=new JavaScriptSerializer{MaxJsonLength=1048576,RecursionLimit=16}.DeserializeObject(text);}
            catch(ArgumentException){throw new PackProblem("pack.mcmeta 不是有效的 JSON。");}
            catch(InvalidOperationException){throw new PackProblem("pack.mcmeta 不是有效的 JSON。");}
            Map root=parsed as Map;Bad(root!=null&&root.ContainsKey("pack"),"pack.mcmeta 缺少 pack 描述。");
            Map pack=root["pack"] as Map;Bad(pack!=null,"pack.mcmeta 的 pack 描述无效。");
            bool has=false;object v;
            if(pack.TryGetValue("pack_format",out v))has=IsNumber(v);
            if(!has&&pack.TryGetValue("min_format",out v))has=IsNumber(v)||IsNumberArray(v);
            if(!has&&pack.TryGetValue("max_format",out v))has=IsNumber(v)||IsNumberArray(v);
            Bad(has,"pack.mcmeta 缺少有效的 pack_format 或 min_format、max_format。");
        }

        internal static void SetEnabled(string root,GameProfile p,ContentPackType type,string fileName,bool enabled,string world=null){
            Need(!p.archived,"版本已归档，仅可查看内容。");
            string dir=FolderPath(root,p,type,world);
            Need(!String.IsNullOrEmpty(fileName)&&SafeLeaf(fileName),"文件名无效，请刷新列表。");
            string file=Path.Combine(dir,fileName);Library.Check(file);FileAttributes attr;
            Need(TryAttributes(file,out attr)&&(attr&FileAttributes.ReparsePoint)==0,"文件不存在，请刷新列表。");
            bool isDir=(attr&FileAttributes.Directory)!=0,disabled=IsDisabledName(fileName);
            string baseName=disabled?fileName.Substring(0,fileName.Length-9):fileName;
            Need(baseName.Length>0,"文件名无效，请刷新列表。");
            if(isDir)Need(SafeLeaf(baseName)&&!IsDisabledName(baseName),"文件名无效，请刷新列表。");
            else Need(IsZipLeaf(baseName),"只管理 ZIP 压缩包。");
            if(disabled!=enabled)return;
            string target=Path.Combine(dir,enabled?baseName:fileName+".disabled");Library.Check(target);
            Need(!PathTaken(target),"已有同名文件，未覆盖。");
            if(enabled){if(isDir)ValidatePackDirectory(file,type);else ValidatePackFile(file,type);}
            Library.RequireClosed(root,p);
            FolderPath(root,p,type,world);Need(!PathTaken(target),"已有同名文件，未覆盖。");
            if(isDir)Directory.Move(file,target);else File.Move(file,target);
        }
        internal static void Remove(string root,GameProfile p,ContentPackType type,string fileName,string world=null){
            Need(!p.archived,"版本已归档，仅可查看内容。");
            string dir=FolderPath(root,p,type,world);
            Need(!String.IsNullOrEmpty(fileName)&&SafeLeaf(fileName),"文件名无效，请刷新列表。");
            string file=Path.Combine(dir,fileName);Library.Check(file);FileAttributes attr;
            Need(TryAttributes(file,out attr)&&(attr&FileAttributes.ReparsePoint)==0,"文件不存在，请刷新列表。");
            bool isDir=(attr&FileAttributes.Directory)!=0,disabled=IsDisabledName(fileName);
            string baseName=disabled?fileName.Substring(0,fileName.Length-9):fileName;
            Need(baseName.Length>0,"文件名无效，请刷新列表。");
            if(isDir)Need(SafeLeaf(baseName)&&!IsDisabledName(baseName),"文件名无效，请刷新列表。");
            else Need(IsZipLeaf(baseName),"只管理 ZIP 压缩包。");
            Library.RequireClosed(root,p);FolderPath(root,p,type,world);
            string removed=Path.Combine(Library.Folder(root,p.id),"removed");Library.Check(removed);
            string trash=null;int attempts=0;
            do{trash=Path.Combine(removed,Guid.NewGuid().ToString("N").Substring(0,8));}while(PathTaken(trash)&&++attempts<8);
            Need(!PathTaken(trash),"移出目录暂不可用，请稍后再试。");Library.Check(trash);
            Directory.CreateDirectory(trash);string target=Path.Combine(trash,fileName);Library.Check(target);
            try{if(isDir)Directory.Move(file,target);else File.Move(file,target);}
            catch{try{Directory.Delete(trash,false);}catch{}throw;}
        }
        internal static string[] AddLocal(string root,GameProfile p,ContentPackType type,string[] sources,string world,Action<string,int> progress,CancellationToken ct){
            Need(!p.archived,"版本已归档，仅可查看内容。");
            Need(sources!=null&&sources.Length>0&&sources.Length<=64,"每次请选择 1 至 64 个 ZIP 文件。");
            if(progress==null)progress=(s,v)=>{};
            string dir=FolderPath(root,p,type,world);Library.RequireClosed(root,p);
            string stage=Path.Combine(Library.Folder(root,p.id),"content-"+Guid.NewGuid().ToString("N"));Library.Check(stage);
            var files=new List<string>();var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);bool keep=false;
            try{
                Directory.CreateDirectory(stage);
                for(int i=0;i<sources.Length;i++){
                    ct.ThrowIfCancellationRequested();
                    string src=sources[i];Need(!String.IsNullOrWhiteSpace(src),"请选择要加入的 ZIP 文件。");Library.Check(src);
                    string name=Path.GetFileName(src);Need(IsZipLeaf(name),"只可加入 ZIP 压缩包："+name);
                    Need(names.Add(name),"本次选择包含同名文件："+name);
                    string dest=Path.Combine(dir,name),staged=Path.Combine(stage,name);Library.Check(dest);Library.Check(staged);
                    progress("正在核对 "+name,100*i/sources.Length);
                    Need(!PathTaken(dest)&&!PathTaken(dest+".disabled"),"已有同名文件，请先移出或停用后再添加："+name);
                    ValidatePackFile(src,type);File.Copy(src,staged,false);ValidatePackFile(staged,type);
                    files.Add(name);
                }
                ct.ThrowIfCancellationRequested();Library.RequireClosed(root,p);
                string liveDir=FolderPath(root,p,type,world);
                Need(String.Equals(liveDir,dir,StringComparison.OrdinalIgnoreCase),"版本信息已变化，请重新打开内容中心。");
                Directory.CreateDirectory(dir);
                var moved=new List<string>();
                try{
                    foreach(string name in files){
                        string dest=Path.Combine(dir,name);Library.Check(dest);
                        Need(!PathTaken(dest)&&!PathTaken(dest+".disabled"),"已有同名文件，请先移出或停用后再添加："+name);
                    }
                    foreach(string name in files){
                        string from=Path.Combine(stage,name),dest=Path.Combine(dir,name);File.Move(from,dest);moved.Add(dest);
                    }
                }catch{
                    bool rollbackOk=true;
                    foreach(string dest in moved){try{File.Move(dest,Path.Combine(stage,Path.GetFileName(dest)));}catch{rollbackOk=false;}}
                    if(!rollbackOk){keep=true;throw new IOException("文件未能全部加入，请检查版本目录中的暂存文件夹。");}
                    throw;
                }
                progress("已加入 "+files.Count+" 项"+KindLabel(type),100);
                return files.ToArray();
            }finally{if(!keep)try{Directory.Delete(stage,true);}catch{}}
        }

        internal static string SearchUrl(ContentPackType type,string mc,string query,int offset){
            Need(type==ContentPackType.ResourcePack||type==ContentPackType.ShaderPack,"在线仅支持资源包与光影包。");
            Need(McPattern.IsMatch(mc??""),"游戏版本无效。");
            string q=(query??"").Trim();Need(q.Length>0&&q.Length<=80,"请输入 1 至 80 个字符的名称或关键词。");
            Need(offset>=0&&offset<=10000&&offset%PageSize==0,"翻页位置无效。");
            var filter=new object[]{new object[]{"project_type:"+TypeName(type)},new object[]{"versions:"+mc}};
            string facets=Uri.EscapeDataString(new JavaScriptSerializer().Serialize(filter));
            return ApiRoot+"search?limit="+PageSize+"&offset="+offset+"&query="+Uri.EscapeDataString(q)+"&facets="+facets;
        }
        internal static string VersionsUrl(string projectId,string mc){
            Need(Id8(projectId)&&McPattern.IsMatch(mc??""),"项目编号或游戏版本无效。");
            return ApiRoot+"project/"+projectId+"/version?game_versions="+Uri.EscapeDataString(new JavaScriptSerializer().Serialize(new[]{mc}));
        }
        internal static ContentSearchPage Search(GameProfile p,ContentPackType type,string query,int offset,CancellationToken ct){
            Need(p!=null,"版本信息无效。");
            string url=SearchUrl(type,p.mc,query,offset);ct.ThrowIfCancellationRequested();
            Map obj=GetJson(url,ct) as Map;Need(obj!=null,"Modrinth 返回内容格式异常。");
            object raw;Need(obj.TryGetValue("hits",out raw),"Modrinth 返回内容格式异常。");
            object[] rows=raw as object[];Need(rows!=null,"Modrinth 返回内容格式异常。");
            ContentSearchHit[] hits=ParseHits(rows,type).Take(PageSize).ToArray();
            foreach(ContentSearchHit hit in hits){
                ct.ThrowIfCancellationRequested();
                try{ApplyParsedVersions(hit,GetJson(VersionsUrl(hit.ProjectId,p.mc),ct),type,p.mc);}
                catch(OperationCanceledException){throw;}
                catch(InvalidDataException e){hit.Issue=e.Message;}
                catch(IOException){hit.Issue="暂时读不到该项目的版本资料。";}
            }
            return new ContentSearchPage{Hits=hits,Offset=offset,Limit=PageSize,Total=IntValue(obj,"total_hits",rows.Length)};
        }
        static ContentSearchHit[] ParseHits(object[] rows,ContentPackType type){
            string expected=TypeName(type);var list=new List<ContentSearchHit>();var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(object raw in rows){
                Map row=raw as Map;if(row==null||S(row,"project_type")!=expected)continue;
                string id=S(row,"project_id");if(!Id8(id)||!seen.Add(id))continue;
                string title=Clean(S(row,"title"),72);if(title.Length==0)title=id;
                list.Add(new ContentSearchHit{ProjectId=id,Title=title,Author=Clean(S(row,"author"),48),Description=Clean(S(row,"description"),160)});
            }
            return list.ToArray();
        }
        internal static ContentSearchHit[] ParseSearchJson(string json,ContentPackType type){
            Map obj=Deserialize(json) as Map;Need(obj!=null,"Modrinth 返回内容格式异常。");
            object raw;Need(obj.TryGetValue("hits",out raw),"Modrinth 返回内容格式异常。");
            object[] rows=raw as object[];Need(rows!=null,"Modrinth 返回内容格式异常。");
            return ParseHits(rows,type);
        }
        internal static void ApplyVersionJson(ContentSearchHit hit,string json,ContentPackType type,string mc){
            Need(hit!=null,"版本信息无效。");ApplyParsedVersions(hit,Deserialize(json),type,mc);
        }
        static int VersionTypeRank(string value){return value=="release"?0:value=="beta"?1:value=="alpha"?2:9;}
        static int LoaderRank(Map version,ContentPackType type){
            if(type!=ContentPackType.ShaderPack)return 0;
            foreach(string name in Strings(version,"loaders")){string s=name.ToLowerInvariant();if(s=="iris"||s=="optifine")return 0;}return 1;
        }
        static void ApplyParsedVersions(ContentSearchHit hit,object parsed,ContentPackType type,string mc){
            object[] rows=parsed as object[];if(rows==null){hit.Issue="版本信息格式异常。";return;}
            var matches=new List<Map>();
            foreach(object row in rows){
                Map v=row as Map;if(v==null||S(v,"project_id")!=hit.ProjectId)continue;
                if(!Id8(S(v,"id"))||!Strings(v,"game_versions").Contains(mc,StringComparer.Ordinal))continue;
                if(VersionTypeRank(S(v,"version_type"))>2)continue;matches.Add(v);
            }
            if(matches.Count==0){hit.Issue="当前游戏版本没有可用文件。";return;}
            hit.Issue=null;
            foreach(Map v in matches.OrderBy(x=>LoaderRank(x,type)).ThenBy(x=>VersionTypeRank(S(x,"version_type"))).ThenByDescending(x=>S(x,"date_published")??"",StringComparer.Ordinal)){
                string problem;if(TryFill(hit,v,type,out problem))return;if(problem!=null)hit.Issue=problem;
            }
            if(hit.Issue==null)hit.Issue="当前游戏版本没有可用文件。";
        }
        static bool TryFill(ContentSearchHit hit,Map v,ContentPackType type,out string problem){
            problem=null;object[] files=Arr(v,"files");if(files==null){problem="发布文件信息缺失。";return false;}
            Map primary=null;int primaryCount=0;
            foreach(object raw in files){
                Map file=raw as Map;if(file==null)continue;object flag;
                if(file.TryGetValue("primary",out flag)&&flag is bool&&(bool)flag){primary=file;primaryCount++;}
            }
            if(primary==null||primaryCount!=1){problem="发布文件缺少唯一主文件。";return false;}
            string name=S(primary,"filename");if(!IsZipLeaf(name)){problem="发布文件名无效。";return false;}
            object rawHashes;Map hashes=(primary.TryGetValue("hashes",out rawHashes)?rawHashes:null) as Map;string sha=S(hashes,"sha512");
            if(String.IsNullOrEmpty(sha)||!HashPattern.IsMatch(sha)){problem="发布文件缺少有效的 SHA-512 摘要。";return false;}
            int size;if(!ReadSize(primary,out size)||size>MaxOnlineBytes){problem="发布文件大小无效。";return false;}
            string url=S(primary,"url");
            try{ValidateDownloadUrl(url,hit.ProjectId,S(v,"id"),name);}
            catch(InvalidDataException e){problem=e.Message;return false;}
            string versionNumber=Clean(S(v,"version_number"),60);if(versionNumber.Length==0)versionNumber=Clean(S(v,"name"),60);if(versionNumber.Length==0)versionNumber=S(v,"id");
            string loader=Clean(String.Join(" / ",Strings(v,"loaders").Take(3)),40);
            hit.VersionId=S(v,"id");hit.VersionNumber=versionNumber;hit.Loader=loader;hit.FileName=name;hit.Url=url;hit.Sha512=sha;hit.Size=size;hit.Issue=null;
            return true;
        }
        internal static void ValidateDownloadUrl(string url,string projectId,string versionId,string fileName){
            Need(Id8(projectId)&&Id8(versionId)&&IsZipLeaf(fileName),"资源信息无效。");
            Uri u=null;
            Need(!String.IsNullOrWhiteSpace(url)&&Uri.TryCreate(url,UriKind.Absolute,out u)&&u.Scheme==Uri.UriSchemeHttps&&
                String.Equals(u.Host,CdnHost,StringComparison.OrdinalIgnoreCase)&&u.IsDefaultPort&&u.UserInfo.Length==0&&u.Query.Length==0&&u.Fragment.Length==0,"资源下载地址无效。");
            string prefix="/data/"+projectId+"/versions/"+versionId+"/";string path=u.AbsolutePath;
            Need(path.StartsWith(prefix,StringComparison.Ordinal),"资源下载地址与发行信息不符。");
            string tail=path.Substring(prefix.Length);Need(tail.Length>0&&tail.IndexOf('/')<0,"资源下载地址无效。");
            string decoded;try{decoded=Uri.UnescapeDataString(tail);}catch{throw new InvalidDataException("资源下载地址无效。");}
            Need(decoded==fileName,"资源下载地址与文件名不符。");
        }
        internal static object Deserialize(string text){
            Need(!String.IsNullOrEmpty(text)&&text.Length<=MaxJsonBytes,"Modrinth 返回内容无效。");
            Need(!text.Contains("\"__type\""),"不支持的元数据。");
            try{return new JavaScriptSerializer{MaxJsonLength=MaxJsonBytes,RecursionLimit=36}.DeserializeObject(text);}
            catch(ArgumentException){throw new InvalidDataException("Modrinth 返回内容格式异常。");}
            catch(InvalidOperationException){throw new InvalidDataException("Modrinth 返回内容格式异常。");}
        }
        internal static object GetJson(string url,CancellationToken ct){
            Need(url!=null&&url.StartsWith(ApiRoot,StringComparison.Ordinal),"接口地址无效。");ct.ThrowIfCancellationRequested();
            try{
                ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
                var req=(HttpWebRequest)WebRequest.Create(url);
                req.UserAgent="Starpost/3.7.0 (Windows; content pack browser)";
                req.AllowAutoRedirect=false;req.UseDefaultCredentials=false;req.CookieContainer=null;
                req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
                req.Timeout=req.ReadWriteTimeout=12000;
                using(ct.Register(req.Abort))using(var response=(HttpWebResponse)req.GetResponse())using(var input=response.GetResponseStream())using(var buffer=new MemoryStream()){
                    Need(response.StatusCode==HttpStatusCode.OK&&response.ContentLength<=MaxJsonBytes,"Modrinth 返回内容不完整。");
                    byte[] chunk=new byte[8192];int n;
                    while((n=input.Read(chunk,0,chunk.Length))>0){ct.ThrowIfCancellationRequested();Need(buffer.Length+n<=MaxJsonBytes,"Modrinth 返回内容过大。");buffer.Write(chunk,0,n);}
                    return Deserialize(StrictUtf8.GetString(buffer.ToArray()));
                }
            }catch(InvalidDataException){throw;}
            catch(WebException){ct.ThrowIfCancellationRequested();throw new InvalidDataException("暂时读不到 Modrinth 资料，请稍后再试。");}
            catch(IOException){ct.ThrowIfCancellationRequested();throw new InvalidDataException("暂时读不到 Modrinth 资料，请稍后再试。");}
            catch(ArgumentException){ct.ThrowIfCancellationRequested();throw new InvalidDataException("Modrinth 返回内容格式异常。");}
            catch(NotSupportedException){throw new InvalidDataException("暂时读不到 Modrinth 资料，请稍后再试。");}
        }
        static void ValidateOnlineRequest(GameProfile p,ContentPackType type,ContentSearchHit hit){
            Need(p!=null,"版本信息无效。");
            Need(type==ContentPackType.ResourcePack||type==ContentPackType.ShaderPack,"在线下载仅支持资源包与光影包。");
            Need(hit!=null&&hit.Ready,"下载信息不完整，请重新搜索。");
            Need(Id8(hit.ProjectId)&&Id8(hit.VersionId),"资源编号无效，请重新搜索。");
            Need(IsZipLeaf(hit.FileName),"资源文件名无效。");
            Need(hit.Size>0&&hit.Size<=MaxOnlineBytes,"资源大小无效。");
            Need(!String.IsNullOrEmpty(hit.Sha512)&&HashPattern.IsMatch(hit.Sha512),"资源摘要无效。");
            ValidateDownloadUrl(hit.Url,hit.ProjectId,hit.VersionId,hit.FileName);
        }
        internal static string Sha512Of(string file){
            using(var sha=SHA512.Create())using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read))
                return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","").ToLowerInvariant();
        }
        static bool SameFile(string file,ContentSearchHit hit){
            if(!File.Exists(file))return false;var info=new FileInfo(file);if(info.Length!=hit.Size)return false;
            return String.Equals(Sha512Of(file),hit.Sha512,StringComparison.OrdinalIgnoreCase);
        }
        static ContentDownloadResult MakeReuse(string fileName,string message){
            return new ContentDownloadResult{FileName=fileName,OriginalName=fileName,Reused=true,Renamed=false,Message=message};
        }
        internal static ContentDownloadResult ReusableDownload(string dir,ContentSearchHit hit){
            Need(hit!=null&&IsZipLeaf(hit.FileName),"资源文件名无效。");
            string active=Path.Combine(dir,hit.FileName),disabled=active+".disabled";Library.Check(active);Library.Check(disabled);
            if(SameFile(active,hit))return MakeReuse(hit.FileName,"已存在相同文件，未重复下载："+hit.FileName);
            if(SameFile(disabled,hit))return MakeReuse(hit.FileName,"已存在内容相同的停用文件，未重复下载："+hit.FileName);
            return null;
        }
        internal static string FreeDownloadName(string dir,string fileName){
            Need(IsZipLeaf(fileName),"资源文件名无效。");if(FreeSlot(dir,fileName))return fileName;
            string stem=fileName.Substring(0,fileName.Length-4),ext=fileName.Substring(fileName.Length-4);
            for(int i=2;i<=999;i++){
                string candidate=stem+" ("+i+")"+ext;if(!IsZipLeaf(candidate))continue;if(FreeSlot(dir,candidate))return candidate;
            }
            throw new InvalidDataException("同名文件过多，请先整理内容目录后再下载。");
        }
        static bool FreeSlot(string dir,string name){
            string file=Path.Combine(dir,name),disabled=file+".disabled";Library.Check(file);Library.Check(disabled);
            return !PathTaken(file)&&!PathTaken(disabled);
        }
        static void FetchToFile(ContentSearchHit hit,string dest,Action<string,int> progress,CancellationToken ct){
            ValidateDownloadUrl(hit.Url,hit.ProjectId,hit.VersionId,hit.FileName);
            var uri=new Uri(hit.Url);var req=(HttpWebRequest)WebRequest.Create(uri);
            req.AllowAutoRedirect=false;req.Timeout=30000;req.ReadWriteTimeout=30000;req.UserAgent="Starpost/3.7.0";
            try{
                using(ct.Register(req.Abort))using(var response=(HttpWebResponse)req.GetResponse()){
                    Need(response.StatusCode==HttpStatusCode.OK,"下载源返回异常状态。");
                    Need(String.Equals(response.ResponseUri.Host,CdnHost,StringComparison.OrdinalIgnoreCase),"下载来源不符，已停止。");
                    Need(response.ContentLength<0||response.ContentLength==hit.Size,"文件大小与发布信息不符，已停止。");
                    using(var input=response.GetResponseStream())using(var output=new FileStream(dest,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                        byte[] buffer=new byte[65536];int n,total=0,last=-1;
                        while((n=input.Read(buffer,0,buffer.Length))>0){
                            ct.ThrowIfCancellationRequested();total+=n;
                            Need(total<=hit.Size,"文件大小与发布信息不符，已停止。");
                            output.Write(buffer,0,n);
                            int pct=(int)Math.Min(99L,(long)total*100/hit.Size);
                            if(pct!=last){last=pct;progress("正在下载 "+hit.FileName,pct);}
                        }
                        output.Flush(true);Need(total==hit.Size,"文件大小与发布信息不符，已停止。");
                    }
                }
            }catch(InvalidDataException){throw;}
            catch(WebException){ct.ThrowIfCancellationRequested();throw new InvalidDataException("下载未完成，请检查网络后重试。");}
            catch(IOException){ct.ThrowIfCancellationRequested();throw new IOException("写入暂存文件失败，请检查磁盘空间与文件占用。");}
        }
        internal static ContentDownloadResult CommitPrepared(string root,GameProfile p,ContentPackType type,ContentSearchHit hit,string preparedFile,string targetName,Action<string,int> progress,CancellationToken ct){
            ValidateOnlineRequest(p,type,hit);Need(IsZipLeaf(targetName),"保存文件名无效。");
            if(progress==null)progress=(s,v)=>{};ct.ThrowIfCancellationRequested();
            Library.Check(preparedFile);FileAttributes attr;Need(TryAttributes(preparedFile,out attr)&&(attr&FileAttributes.Directory)==0,"暂存文件缺失。");
            Need(new FileInfo(preparedFile).Length==hit.Size,"文件大小与发布信息不符，未写入内容目录。");
            string hash=Sha512Of(preparedFile);Need(String.Equals(hash,hit.Sha512,StringComparison.OrdinalIgnoreCase),"文件摘要不符，未写入内容目录。");
            ValidatePackFile(preparedFile,type);Need(!p.archived,"版本已归档，仅可查看内容。");
            string dir=FolderPath(root,p,type,null);Library.RequireClosed(root,p);
            ContentDownloadResult reuse=ReusableDownload(dir,hit);if(reuse!=null)return reuse;
            bool renamed=!String.Equals(targetName,hit.FileName,StringComparison.Ordinal);
            string final=Path.Combine(dir,targetName),disabled=final+".disabled";Library.Check(final);Library.Check(disabled);
            Need(!PathTaken(final)&&!PathTaken(disabled),"目标位置已有同名文件，请重试。");
            string liveDir=FolderPath(root,p,type,null);
            Need(String.Equals(liveDir,dir,StringComparison.OrdinalIgnoreCase),"版本信息已变化，请重新打开内容中心。");
            Directory.CreateDirectory(dir);Need(!PathTaken(final)&&!PathTaken(disabled),"目标位置已有同名文件，请重试。");
            File.Move(preparedFile,final);progress("已保存 "+targetName,100);
            return new ContentDownloadResult{FileName=targetName,OriginalName=hit.FileName,Renamed=renamed,Reused=false,
                Message=renamed?"同名文件已保留，已另存为 "+targetName:"已下载并校验 "+targetName};
        }
        internal static ContentDownloadResult Download(string root,GameProfile p,ContentPackType type,ContentSearchHit hit,Action<string,int> progress,CancellationToken ct){
            ValidateOnlineRequest(p,type,hit);if(progress==null)progress=(s,v)=>{};
            Need(!p.archived,"版本已归档，仅可查看内容。");
            string dir=FolderPath(root,p,type,null);Library.RequireClosed(root,p);
            ContentDownloadResult reuse=ReusableDownload(dir,hit);if(reuse!=null){progress(reuse.Message,100);return reuse;}
            string targetName=FreeDownloadName(dir,hit.FileName);
            string stage=Path.Combine(Library.Folder(root,p.id),"content-"+Guid.NewGuid().ToString("N"));Library.Check(stage);
            try{
                Directory.CreateDirectory(stage);string staged=Path.Combine(stage,hit.FileName);Library.Check(staged);
                ct.ThrowIfCancellationRequested();FetchToFile(hit,staged,progress,ct);
                return CommitPrepared(root,p,type,hit,staged,targetName,progress,ct);
            }finally{try{Directory.Delete(stage,true);}catch{}}
        }
    }
}
