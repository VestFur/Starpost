// Network opt-in. Compile separately against the player's Starpost.exe, then start a new process.
// Do not touch Engine or customize the TLS policy here. The first operation must be an HTTPS load.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using Starpost;
class ManifestHttps {
    const string Source="https://raw.githubusercontent.com/VestFur/Starpost/564a1c3e6943f120d8d79c6c3337da4e1a2064bd/Servers/Examples/client-v2.json";
    const string Pin="5F24CF42A03E2FCC81E942031F67B50E0CFDEA8C2C7F34CB6478ED9A7B93FC6E";
    static void Check(bool ok,string reason) {
        if(!ok)throw new InvalidDataException(reason);
    }
    static ServerPack Pick(ServerPack p,int count) {
        return ServerManifest.Select(p,p.Items.Where(x=>count==9||count==7&&x.Side=="adaptive").Select(x=>x.Project));
    }
    static int Main() {
        try {
            var remote=ServerManifest.Load(Source,CancellationToken.None);
            var file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,@"client\client-v2.json");
            var local=ServerManifest.Load(file,CancellationToken.None);
            var raw=(byte[])typeof(ServerPack).GetField("Catalog",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(remote);
            using(var hash=SHA256.Create()) Check(BitConverter.ToString(hash.ComputeHash(raw)).Replace("-","")==Pin,"Wrong remote digest");
            Check(raw.SequenceEqual(File.ReadAllBytes(file))&&remote.Schema==2&&remote.Digest==local.Digest,"Remote/bundled index mismatch");
            Check(remote.Items.Length==9&&remote.Items.All(x=>x.Url.StartsWith("https://cdn.modrinth.com/data/"+x.Project+"/versions/"+x.Version+"/",StringComparison.Ordinal)
                &&x.Credit.Contains("https://modrinth.com/mod/")),"Incorrect source attribution");
            Check(remote.Items.Count(x=>x.Credit.Contains("Xaero"))==2,"Missing map attribution");
            Console.WriteLine("PASS {0} cold HTTPS {1} bytes SHA256 {2}",typeof(ServerManifest).Assembly.GetName().Version,raw.Length,Pin);
            foreach(int count in new[]{5,7,9}){
                var a=Pick(remote,count);var b=Pick(local,count);
                Check(ServerManifest.Trusted(a)&&a.Count==count&&a.Digest==b.Digest&&a.Pack.SequenceEqual(b.Pack)
                    &&a.Details.SequenceEqual(b.Details)&&a.Items.Count(x=>x.Selected&&x.Required)==5
                    &&a.Items.Count(x=>x.Selected&&x.Side=="both")==4,"Selection mismatch");
                Console.WriteLine("PASS {0} mods {1} bytes {2}",count,a.Items.Where(x=>x.Selected).Sum(x=>x.Size),a.Digest);
            }
            return 0;
        }catch(Exception e){Console.Error.WriteLine("FAIL {0}: {1}",e.GetType().Name,e.Message);return 1;}
    }
}
