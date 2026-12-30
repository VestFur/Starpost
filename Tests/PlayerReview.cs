#if REVIEW && !TRAIL_PREVIEW
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
namespace Starpost {
sealed partial class MainWindow {
    Button PlanButton(string label){
        return VisibleChildren<Button>(UI<Grid>("PlanOverlay")).First(x=>(string)x.Content==label);
    }
    void ContinueToDiff(){
        Click(PlanButton("核对变更"));
        var end=DateTime.UtcNow.AddSeconds(6);
        while(DateTime.UtcNow<end){
            Dispatcher.Invoke(DispatcherPriority.Background,new Action(()=>{}));
            if(VisibleChildren<Button>(UI<Grid>("PlanOverlay")).Any(x=>(string)x.Content=="信任并同步"))return;
            Thread.Sleep(15);
        }
        throw new Exception("Preview did not show changes: "+String.Join(" ",VisibleChildren<TextBlock>(UI<StackPanel>("PlanFooter")).Select(t=>t.Text)));
    }
    void ReviewPlayer(){
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher));
        ServiceChecks();
        string source=System.IO.Path.Combine(Base,@"client\client-v2.json");
        var p=ServerManifest.Load(source,CancellationToken.None);
        Require((System.Net.ServicePointManager.SecurityProtocol&System.Net.SecurityProtocolType.Tls12)!=0,
            "manifest initializes TLS 1.2 before engine, local file only");
        Require(!Configured&&distribution.version=="2.2.1"&&p.Schema==2,"public build, login gated, v2");
        var item=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="海风小镇 · 示例",address="play.example.invalid",source="https://example.invalid/client-v2.json",version=""};
        prefs.servers.Add(item);prefs.selected=item.id;NormalizeServers();
        Navigate(0);Shot("ServerHome");Shot("ServerHomeSmall",824,510);
        Require(SelectedServer==item&&item.address=="play.example.invalid"&&
            LabelOf("PrimaryText").Text=="查看整合包","selected server, no forced port");
        Navigate(3);Shot("Servers");Navigate(0);
        var choice=PlanChoice.Open(item,p);
        string root=System.IO.Path.Combine(System.IO.Path.GetPathRoot(Base),"NoGame-"+Guid.NewGuid().ToString("N"));
        Task<bool> decision=ChoosePlan(item,choice,root,CancellationToken.None);
        Action<string> press=label=>Click(PlanButton(label));
        Shot("Selection");Shot("SelectionSmall",824,510);
        Require(!decision.IsCompleted&&p.Items.Length>=5&&p.Items.All(x=>!x.Required||x.Selected),"no implicit consent");
        press("必选");Shot("Required");
        Require(VisibleChildren<Button>(UI<StackPanel>("PlanBody")).All(x=>!x.IsEnabled),"all required choices locked");
        press("自适配");Shot("Adaptive");
        press("可选");
        var option=p.Items.First(x=>x.Side=="optional");
        Click(VisibleChildren<Button>(UI<StackPanel>("PlanBody")).First(x=>(string)x.Tag==option.Project));
        Require(choice.Pack.Items.First(x=>x.Project==option.Project).Selected&&!option.Selected,"choose an optional mod explicitly");
        press("全部");ContinueToDiff();
        Shot("Changes");Shot("ChangesSmall",824,510);
        Require(!decision.IsCompleted&&item.digest==null&&!Directory.Exists(root),"inspection does not install or persist");
        press("返回调整");press("取消");
        Require(!decision.Result&&!OverlayVisible&&item.selectedMods==null,"cancel keeps previous state");
        decision=ChoosePlan(item,choice,root,CancellationToken.None);ContinueToDiff();press("信任并同步");
        Require(decision.Result&&item.releaseKey==null&&!Directory.Exists(root),"consent alone is not installation");
        var after=item.Copy();choice.Save(after);
        after.count=choice.Pack.Count;after.loader=choice.Pack.Loader;after.installed=choice.Pack.Minecraft;after.digest=choice.Pack.Digest;
        var json=new JavaScriptSerializer();
        var restored=json.Deserialize<ServerEntry>(json.Serialize(after));
        var reused=PlanChoice.Open(restored,p);
        Require(!reused.Changed(restored)&&reused.Pack.Items.First(x=>x.Project==option.Project).Selected,"per-server preference reload");
        var changed=PlanChoice.Open(restored,p);
        changed.Toggle(changed.Pack.Items.First(x=>x.Project==option.Project));
        Require(changed.Changed(restored)&&changed.Differences(restored).Contains("不再加载")&&
            changed.Differences(restored).Contains(option.File),"show exact removed files");
        decision=ChoosePlan(restored,changed,root,CancellationToken.None);ContinueToDiff();Shot("UpdateReview");
        press("取消");Require(!decision.Result&&!reused.Changed(restored),"cancel update leaves prior selection untouched");
        restored.releaseKey="changed";
        Require(reused.Changed(restored)&&!PlanChoice.Open(item,p).Pack.Items.First(x=>x.Project==option.Project).Selected,
            "catalog changes need consent, no cross-server choices");
        var old=ServerManifest.Load(System.IO.Path.Combine(Base,@"client\Starpost.mrpack"),CancellationToken.None);
        Require(old.Schema==1&&old.Items.All(x=>x.Required)&&old.Count==3,"old pack remains readable, locked");
        Navigate(2);Shot("Settings");Navigate(0);Login();Shot("NoLogin");Dismiss();
    }
    static void ServiceChecks(){
        string question=null;
        var rr=new[]{new ServerPing.Service("other.example.invalid.",1234,10),
            new ServerPing.Service("first.example.invalid.",2345,1,3),new ServerPing.Service("next.example.invalid.",3456,1,6)};
        Func<string,ServerPing.Service[]> query=name=>{question=name;return rr;};
        var first=ServerPing.Resolve("play.example.invalid",null,query,limit=>3);
        Require(question=="_minecraft._tcp.play.example.invalid."&&first.Port==2345&&first.Target=="first.example.invalid","SRV priority and target");
        Require(ServerPing.Resolve("play.example.invalid",null,query,n=>n-1).Port==3456,"SRV weighted draw");
        question=null;
        Require(ServerPing.Resolve("play.example.invalid",25565,query,n=>0).Port==25565&&
            ServerPing.Resolve("192.0.2.2",null,query,n=>0).Port==25565&&
            ServerPing.Resolve("2001:db8::1",null,query,n=>0).Port==25565&&
            ServerPing.Resolve("localhost",null,query,n=>0).Port==25565&&question==null,"explicit port, numeric addresses, local names bypass SRV");
        Require(ServerPing.Resolve("play.example.invalid",null,n=>ServerPing.ParseRecords(9501,IntPtr.Zero),n=>0).Port==25565
            &&ServerPing.ParseRecords(9003,IntPtr.Zero).Length==0,"missing SRV only falls back to default");
        Require(ServerPing.Resolve("play.example.invalid",null,n=>new[]{new ServerPing.Service(".",0)},n=>0)==null,"dot disables fallback");
        bool failed=false;
        try{ServerPing.Resolve("play.example.invalid",null,n=>ServerPing.ParseRecords(9002,IntPtr.Zero),n=>0);}
        catch(IOException){failed=true;}
        Require(failed,"DNS failure does not change to default port");
        var raw=Marshal.AllocHGlobal(48);var text=Marshal.StringToHGlobalUni("node.example.invalid.");
        try{
            for(int i=0;i<48;i++)Marshal.WriteByte(raw,i,0);
            Marshal.WriteInt16(raw,16,33);Marshal.WriteInt16(raw,18,16);Marshal.WriteInt32(raw,20,1);
            Marshal.WriteIntPtr(raw,32,text);Marshal.WriteInt16(raw,40,1);Marshal.WriteInt16(raw,42,2);
            Marshal.WriteInt16(raw,44,unchecked((short)63000));
            var record=ServerPing.ParseRecords(0,raw).Single();
            Require(record.Port==63000&&record.Priority==1&&record.Weight==2&&record.Target=="node.example.invalid.","Windows x64 synthetic DNS record");
        }finally{Marshal.FreeHGlobal(text);Marshal.FreeHGlobal(raw);}
    }
}
}
#endif
