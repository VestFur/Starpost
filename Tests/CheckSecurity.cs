using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace Starpost {
static class CheckSecurity {
    static int fail=0,pass=0;
    static void Ok(bool cond,string name){
        if(cond){pass++;Console.WriteLine("PASS "+name);}
        else{fail++;Console.WriteLine("FAIL "+name);}
    }
    static void Throws<T>(Action action,string name) where T:Exception {
        try{action();fail++;Console.WriteLine("FAIL "+name+" (no exception)");}
        catch(T){pass++;Console.WriteLine("PASS "+name+" ("+typeof(T).Name+")");}
        catch(Exception ex){fail++;Console.WriteLine("FAIL "+name+" ("+ex.GetType().Name+": "+ex.Message+")");}
    }
    static void Zip(string path,IDictionary<string,string> entries){
        if(File.Exists(path))File.Delete(path);
        using(var fs=new FileStream(path,FileMode.CreateNew))using(var z=new ZipArchive(fs,ZipArchiveMode.Create)){
            foreach(var pair in entries){
                var e=z.CreateEntry(pair.Key);
                if(pair.Key.EndsWith("/"))continue;
                using(var w=new StreamWriter(e.Open(),new UTF8Encoding(false)))w.Write(pair.Value);
            }
        }
    }
    static Dictionary<string,string> Evil(string name){
        var d=new Dictionary<string,string>();
        d["level.dat"]="NEW";
        d[name]="PWNED";
        return d;
    }
    static int Main(string[] args){
        string temp=args[0];
        var p=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="SecurityTest",mc="26.4.1",loader=""};
        string root=Path.Combine(temp,"instances");Library.Save(root,p);
        string saves=Path.Combine(root,"library",p.id,"game","saves");Directory.CreateDirectory(saves);

        string[] badNames={"abc.","abc ","abc...","..",".hidden","CON","con.txt","CON .txt","NUL","COM1","com9.log","LPT²","aux.foo","bad/name","bad\\name","bad:name","bad*name","bad?name","bad|name","bad\u0001name"};
        foreach(string n in badNames)Ok(!WorldVault.ValidName(n),"ValidName rejects ["+n.Replace("\u0001","<Ctl>")+"]");
        string[] goodNames={"abc","世界","survival_2026","A.B","conifer","console","lpt","COM10","my world"};
        foreach(string n in goodNames)Ok(WorldVault.ValidName(n),"ValidName accepts "+n);

        string escaped=Path.Combine(temp,"escaped-by-va.txt");
        if(File.Exists(escaped))File.Delete(escaped);
        string[] evilPaths={
            ".. \\.. \\.. \\escaped-by-va.txt",
            "../evil.txt",
            ".. /evil.txt",
            "safe/../../evil.txt",
            "safe/.. /evil.txt",
            "safe/evil.txt.",
            "safe/evil.txt ",
            "safe/CON.txt",
            "safe/COM1",
            "/absolute.txt",
            "C:/drive.txt",
            "foo\\..\\evil.txt",
            "safe//double.txt"
        };
        int idx=0;
        foreach(string rel in evilPaths){
            idx++;
            string zip=Path.Combine(temp,"evil"+idx+".zip");
            Zip(zip,Evil(rel));
            string z=zip;
            Throws<InvalidDataException>(delegate{WorldVault.Restore(root,p,z,"victim"+idx,null,CancellationToken.None);},"Restore rejects entry ["+rel.Replace("\\","\\\\")+"]");
        }
        Ok(!File.Exists(escaped),"No file escaped the restore stage");
        Ok(!File.Exists(Path.Combine(saves,"evil.txt")),"No relative traversal into saves");

        Directory.CreateDirectory(Path.Combine(saves,"abc"));
        File.WriteAllText(Path.Combine(saves,"abc","level.dat"),"OLD");
        string normal=Path.Combine(temp,"normal.zip");var normalMap=new Dictionary<string,string>();normalMap["level.dat"]="NEW";Zip(normal,normalMap);
        Throws<InvalidDataException>(delegate{WorldVault.Restore(root,p,normal,"abc.",null,CancellationToken.None);},"Restore rejects trailing-dot world name");
        Ok(File.ReadAllText(Path.Combine(saves,"abc","level.dat"))=="OLD","Existing world abc is untouched");
        Ok(Array.IndexOf(WorldVault.Worlds(root,p),"abc.")<0,"Worlds hides invalid abc.");

        string noLevel=Path.Combine(temp,"nolevel.zip");var noMap=new Dictionary<string,string>();noMap["region/r.0.0.mca"]="DATA";Zip(noLevel,noMap);
        Throws<InvalidDataException>(delegate{WorldVault.Restore(root,p,noLevel,"abc",null,CancellationToken.None);},"Restore rejects archive without level.dat");
        Ok(File.ReadAllText(Path.Combine(saves,"abc","level.dat"))=="OLD","Incomplete archive leaves existing world untouched");

        string valid=Path.Combine(temp,"valid.zip");var vm=new Dictionary<string,string>();vm["level.dat"]="NEW";vm["region/r.0.0.mca"]="MCA";vm["data/level.dat_old"]="OLDCOPY";vm["folder/"]="";vm["folder/nested.txt"]="TXT";Zip(valid,vm);
        var seen=new List<int>();int last=0;
        string dest=WorldVault.Restore(root,p,valid,"abc",delegate(string s,int percent){seen.Add(percent);last=percent;},CancellationToken.None);
        Ok(dest==Path.Combine(saves,"abc")&&File.ReadAllText(Path.Combine(saves,"abc","level.dat"))=="NEW","Valid archive replaces world abc");
        Ok(File.ReadAllText(Path.Combine(saves,"abc","region","r.0.0.mca"))=="MCA"&&File.ReadAllText(Path.Combine(saves,"abc","folder","nested.txt"))=="TXT","Nested paths and files restored");
        bool mono=true;for(int i=1;i<seen.Count;i++)if(seen[i]<seen[i-1])mono=false;
        Ok(mono&&last==100&&seen.Count>=2,"Restore progress is monotonic and finishes at 100");

        string valid2=Path.Combine(temp,"valid2.zip");var v2=new Dictionary<string,string>();v2["level.dat"]="世界2";v2["region/r.0.0.mca"]="MCA2";Zip(valid2,v2);
        WorldVault.Restore(root,p,valid2,"安全世界",null,CancellationToken.None);
        Ok(File.ReadAllText(Path.Combine(saves,"安全世界","level.dat"))=="世界2","Chinese world name restores");
        Ok(!Directory.EnumerateDirectories(Path.Combine(root,"library",p.id)).Any(x=>Path.GetFileName(x).StartsWith("restore-")),"Restore staging directories cleaned");
        Ok(WorldVault.Worlds(root,p).Contains("安全世界")&&WorldVault.Worlds(root,p).Contains("abc"),"Worlds lists valid worlds");

        var wbSeen=new List<int>();int wbLast=0;
        var wb=WorldVault.Backup(root,p,"abc","check",delegate(string s,int percent){wbSeen.Add(percent);wbLast=percent;},CancellationToken.None);
        bool wbMono=true;for(int i=1;i<wbSeen.Count;i++)if(wbSeen[i]<wbSeen[i-1])wbMono=false;
        Ok(wbMono&&wbLast>0&&wbLast<=99,"Backup progress advances monotonically");
        Ok(File.Exists(wb.File),"Backup archive created");
        Throws<InvalidDataException>(delegate{WorldVault.Backup(root,p,"abc.","",null,CancellationToken.None);},"Backup rejects trailing-dot world name");

        string S="S3cr3tValue9";
        string dp="AQAAANCMnd8BFdERjHoAwE/Cl+"+new string('A',200);
        string[] cases=new string[]{
            "proxy_password="+S,"proxyPassword="+S,"\"proxyPassword\":\""+S+"\"","\"proxy_password\":\""+S+"\"","\"proxySecret\":\""+S+"\"","proxySecret="+S,
            "-Dhttp.proxyPassword="+S,"-Dhttps.proxyPassword="+S,"-Dhttp.proxyUser=alice -Dhttp.proxyPassword="+S,"socksPassword="+S,
            "https://alice:"+S+"@example.com/path","proxy=http://alice:"+S+"@proxy.local:8080",
            "oauth_token="+S,"refreshToken="+S,"clientToken="+S,"accessToken="+S,
            "SPRING_DATASOURCE_PASSWORD="+S,"SUDO_PASSWORD="+S,"keystorePassword="+S,"-Djavax.net.ssl.keyStorePassword="+S,"-Djavax.net.ssl.trustStorePassword="+S,
            "https://example.com/cb?code="+S+"&state=x","https://example.com/cb?access_token="+S+"&x=1",
            "Authorization: Bearer "+S,"Proxy-Authorization: Basic U0VDUkVUU0VDUkVU","password="+S,"密码："+S,"--password "+S,"--access-token="+S,"X-Auth-Token: "+S,
            dp,dp.Substring(0,40)+"\n"+dp.Substring(40),
            "-----BEGIN PRIVATE KEY-----\nMIIEvQIBADANBgkqhkiG9w0BAQEFAASCBKcwggSjAgEAAoIBAQC7"+S+"\n-----END PRIVATE KEY-----"
        };
        for(int i=0;i<cases.Length;i++){
            string o=Diagnostics.Redact(cases[i]);
            bool leaked=o.Contains(S)||o.Contains(dp.Substring(40,40));
            Ok(!leaked&&o.Contains("[已脱敏]"),"Redact case "+i+" | "+cases[i].Replace("\n","\\n"));
        }
        string known=Diagnostics.Redact("hello mysecretvalue world",new string[]{"mysecretvalue"});
        Ok(known=="hello [已脱敏] world","Known secret replacement");
        Ok(Diagnostics.Redact("tokenizer: ready; description=normal").Contains("tokenizer: ready")&&Diagnostics.Redact("tokenizer: ready; description=normal").Contains("description=normal"),"Ordinary text is not over-redacted");
        Ok(Diagnostics.Redact("token=abcdef123456").Contains("[已脱敏]")&&!Diagnostics.Redact("token=abcdef123456").Contains("abcdef123456"),"token key still redacted");
        string pemTrunc="-----BEGIN RSA PRIVATE KEY-----\r\nMIIEow"+S+"\r\n";
        string po=Diagnostics.Redact(pemTrunc);
        Ok(!po.Contains(S)&&po.Contains("[已脱敏]"),"Unterminated private key block is redacted");

        Directory.CreateDirectory(Path.Combine(saves,"exportable"));
        File.WriteAllText(Path.Combine(saves,"exportable","level.dat"),"export-data");
        string exportOut=Path.Combine(temp,"world-export.zip");
        WorldVault.Export(root,p,"exportable",exportOut,null,CancellationToken.None);
        bool exportOk=false;try{using(var ez=ZipFile.OpenRead(exportOut))exportOk=ez.GetEntry("level.dat")!=null;}catch{}
        Ok(exportOk,"World export creates archive outside world directory");
        Throws<InvalidDataException>(delegate{WorldVault.Export(root,p,"abc.",Path.Combine(temp,"bad-name.zip"),null,CancellationToken.None);},"Export rejects invalid world name");
        string insideWorld=Path.Combine(saves,"exportable","inside.zip");
        Throws<InvalidDataException>(delegate{WorldVault.Export(root,p,"exportable",insideWorld,null,CancellationToken.None);},"Export refuses destination inside world directory");
        Ok(!File.Exists(insideWorld),"Rejected export leaves no file inside world");
        string failedOut=Path.Combine(temp,"export-failed.zip");bool interrupted=false;
        try{WorldVault.Export(root,p,"exportable",failedOut,delegate(string s,int percent){throw new InvalidOperationException("stop");},CancellationToken.None);}catch(InvalidOperationException){interrupted=true;}
        Ok(interrupted&&!File.Exists(failedOut)&&Directory.GetFiles(temp,"export-failed.zip.part-*").Length==0,"Interrupted export removes temporary file and final path");
        string vaultRoot=Path.Combine(temp,"vault-root");Directory.CreateDirectory(Path.Combine(vaultRoot,"auth"));
        string brokenVault=Path.Combine(vaultRoot,"auth","third-party-v1.dat");File.WriteAllText(brokenVault,"broken");
        Throws<Auth.LoginError>(delegate{ThirdParty.Forget(vaultRoot,"some-key",CancellationToken.None);},"Corrupt vault rejects selective account removal");
        Ok(File.Exists(brokenVault),"Corrupt vault stays until explicit full reset");
        ThirdParty.Forget(vaultRoot,null,CancellationToken.None);
        Ok(!File.Exists(brokenVault),"Corrupt vault full reset removes unreadable record");
        Console.WriteLine("TOTAL="+(pass+fail)+" PASS="+pass+" FAIL="+fail);
        return fail==0?0:1;
    }
}
}
