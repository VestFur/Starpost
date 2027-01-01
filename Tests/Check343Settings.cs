using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Web.Script.Serialization;
using IO=System.IO.Path;

namespace Starpost {
sealed partial class MainWindow {
    MainWindow(Grid shell,string sandbox){
        preview=true;view=shell;Content=shell;distribution=new Distribution();
        prefs=new Preferences{folder=sandbox,servers=new System.Collections.Generic.List<ServerEntry>(),bundled=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="群星驿站 · 本群",address="",version="",source=""},standalone=new ServerEntry{id=Guid.NewGuid().ToString("N"),name="旧优化示例",address="",version="",source=""}};tab=7;
        if(GameRoot!=sandbox)throw new IOException("sandbox not selected");
        Width=1240;Height=760;ApplyAppearance();ConnectLibrary();
    }
    static void WriteFakeJava343(string home,string version,string arch,string os,bool complete){
        string bin=Path.Combine(home,"bin");Directory.CreateDirectory(Path.Combine(bin,"server"));
        File.WriteAllBytes(Path.Combine(bin,"javaw.exe"),new byte[]{1,2,3});
        File.WriteAllBytes(Path.Combine(bin,"java.exe"),new byte[]{4,5});
        File.WriteAllBytes(Path.Combine(bin,"server","jvm.dll"),new byte[]{6});
        if(complete)File.WriteAllBytes(Path.Combine(bin,"java.dll"),new byte[]{7});
        File.WriteAllText(Path.Combine(home,"release"),"JAVA_VERSION=\""+version+"\"\nOS_ARCH=\""+arch+"\"\nOS_NAME=\""+os+"\"\n");
    }
    static Type PlanType343S; static BindingFlags PlanFlags343S;
    static object NewPlan343S(string root,string mc){return Activator.CreateInstance(PlanType343S,PlanFlags343S,null,new object[]{root,mc,false},null);}
    static void ApplySettings343S(object plan,GameProfile g,bool online){PlanType343S.GetField("Loader").SetValue(plan,g.Runtime);if(PlanType343S.GetField("MetaLock").GetValue(plan)==null)PlanType343S.GetField("MetaLock").SetValue(plan,new System.Collections.Generic.Dictionary<string,object>());typeof(Engine).GetMethod("InstanceSettings",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public).Invoke(null,new object[]{plan,g,online});}
    static Exception RuntimeError343S(object plan){
        try{PlanType343S.GetMethod("Runtime",PlanFlags343S).Invoke(plan,new object[]{CancellationToken.None,false});}
        catch(TargetInvocationException tie){return tie.InnerException;}
        return null;
    }
    static string PlanField343S(object plan,string name){return (string)PlanType343S.GetField(name,PlanFlags343S).GetValue(plan);}
    static bool PlanBool343S(object plan,string name){return (bool)PlanType343S.GetField(name,PlanFlags343S).GetValue(plan);}
    static bool PlanLocalNotNull343S(object plan){return PlanType343S.GetField("Local",PlanFlags343S).GetValue(plan)!=null;}
    static bool HasText343S(string text,string expected,string what){Check343Settings.That(text.Contains(expected),what+" :: missing ["+expected+"]");return true;}

    public static void Test343Settings(string file,string root,string pictures){
        Grid shell;using(var f=File.OpenRead(file))shell=(Grid)XamlReader.Load(f);
        string sandbox=Path.Combine(root,"settings343-sandbox");
        if(Directory.Exists(sandbox))Directory.Delete(sandbox,true);
        Directory.CreateDirectory(sandbox);Directory.CreateDirectory(pictures);
        string fake17=Path.Combine(sandbox,"runtime","17-test","bin","javaw.exe");
        string fake21=Path.Combine(sandbox,"runtime","21-test","bin","javaw.exe");
        string fake25=Path.Combine(sandbox,"runtime","25","bin","javaw.exe");
        string fake32=Path.Combine(sandbox,"runtime","21-x86","bin","javaw.exe");
        string fakeX86=Path.Combine(sandbox,"runtime","17-x86","bin","javaw.exe");
        string fakeGlobal17=Path.Combine(sandbox,"global","17-g","bin","javaw.exe");
        string fakeGlobal21=Path.Combine(sandbox,"global","21-g","bin","javaw.exe");
        string fakeMissingGlobal=Path.Combine(sandbox,"global","missing","bin","javaw.exe");
        string fakeCustom17=Path.Combine(sandbox,"custom","17-c","bin","javaw.exe");
        string fakeIncomplete=Path.Combine(sandbox,"bad","incomplete","bin","javaw.exe");
        string fakeLinux=Path.Combine(sandbox,"bad","linux","bin","javaw.exe");
        WriteFakeJava343(Path.Combine(sandbox,"runtime","17-test"),"17.0.9","x86_64","Windows",true);
        WriteFakeJava343(Path.Combine(sandbox,"runtime","21-test"),"21.0.2","x86_64","Windows",true);
        WriteFakeJava343(Path.Combine(sandbox,"runtime","25"),"25.0.1","x86_64","Windows",true);
        WriteFakeJava343(Path.Combine(sandbox,"runtime","21-x86"),"21.0.2","x86","Windows",true);
        WriteFakeJava343(Path.Combine(sandbox,"runtime","17-x86"),"17.0.9","x86","Windows",true);
        WriteFakeJava343(Path.Combine(sandbox,"global","17-g"),"17.0.9","x86_64","Windows",true);
        WriteFakeJava343(Path.Combine(sandbox,"global","21-g"),"21.0.2","x86_64","Windows",true);
        WriteFakeJava343(Path.Combine(sandbox,"custom","17-c"),"17.0.9","x86_64","Windows",true);
        WriteFakeJava343(Path.Combine(sandbox,"bad","incomplete"),"17.0.9","x86_64","Windows",false);
        WriteFakeJava343(Path.Combine(sandbox,"bad","linux"),"17.0.9","x86_64","Linux",true);
        PlanType343S=typeof(Engine).GetNestedType("Plan",BindingFlags.NonPublic|BindingFlags.Public);
        PlanFlags343S=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        Check343Settings.That(PlanType343S!=null,"engine Plan type is reachable for launch-gate checks");
        Engine.DefaultJava="";Engine.DefaultHeapMiB=6144;

        // ---------- A. Java detection primitives ----------
        Check343Settings.That(Engine.MajorFor("1.19.4")==17&&Engine.MajorFor("1.20.1")==17&&Engine.MajorFor("1.20.6")==21&&Engine.MajorFor("1.21.1")==21&&Engine.MajorFor("26.4.1")==25,"required Java major stays 17/21/25 for the supported version ranges");
        var p17=Engine.ProbeJava(fake17);
        Check343Settings.That(p17!=null&&p17.Version=="17.0.9"&&p17.Major==17&&p17.IsX64&&p17.IsWindows,"ProbeJava reads release version, arch and OS");
        Check343Settings.That(Engine.ProbeJava(fake32)!=null&&!Engine.ProbeJava(fake32).IsX64,"ProbeJava flags x86 runtime as not x64");
        Check343Settings.That(Engine.ProbeJava(fakeMissingGlobal)==null&&Engine.ProbeJava(Path.Combine(sandbox,"runtime","17-test","bin","java.exe"))==null,"ProbeJava rejects missing file and non-javaw paths");
        Check343Settings.That(Engine.FindPreparedJava(sandbox,17)==fake17&&Engine.FindPreparedJava(sandbox,21)==fake21&&Engine.FindPreparedJava(sandbox,25)==fake25&&Engine.FindPreparedJava(sandbox,99)==null,"FindPreparedJava picks prepared x64 runtime by required major");
        var prepared=Engine.PreparedJavas(sandbox);
        Check343Settings.That(prepared.Count==3&&prepared.All(x=>x.IsX64&&x.IsWindows)&&prepared.Any(x=>x.Version=="17.0.9")&&prepared.Any(x=>x.Version=="25.0.1"),"PreparedJavas lists detected runtimes with versions");
        Check343Settings.That(Engine.JavaMajorMatches("17.0.9",17)&&Engine.JavaMajorMatches("21",21)&&Engine.JavaMajorMatches("1.8.0_401",8)&&!Engine.JavaMajorMatches("170.5",17)&&!Engine.JavaMajorMatches("21.0.2",2),"JavaMajorMatches matches full major prefix only");

        // ---------- B. backward-compatible profile migration ----------
        var ser=new JavaScriptSerializer();
        string oldJsonNoJava="{\"schema\":1,\"id\":\"0123456789abcdef0123456789abcdef\",\"name\":\"旧版实例\",\"mc\":\"1.19.4\",\"loader\":\"\"}";
        var migrated=ser.Deserialize<GameProfile>(oldJsonNoJava);
        Check343Settings.That(migrated.javaMode==null&&migrated.java==null,"old profile JSON without javaMode deserializes with null field");
        Library.Validate(migrated);
        Check343Settings.That(migrated.javaMode=="inherit"&&migrated.ResolvedJavaMode=="inherit","legacy profile with no java follows global after validation");
        var legacyPin=ser.Deserialize<GameProfile>(oldJsonNoJava.Replace("\"loader\":\"\"","\"loader\":\"\",\"java\":"+ser.Serialize(fakeCustom17)+",\"javaPin\":\"oldpin\""));
        Library.Validate(legacyPin);
        Check343Settings.That(legacyPin.javaMode=="custom"&&legacyPin.java==fakeCustom17,"legacy profile with explicit java path migrates to custom and keeps path");
        var autoStale=ser.Deserialize<GameProfile>(oldJsonNoJava.Replace("\"loader\":\"\"","\"loader\":\"\",\"javaMode\":\"auto\",\"java\":"+ser.Serialize(fakeCustom17)+",\"javaPin\":\"oldpin\""));
        Library.Validate(autoStale);
        Check343Settings.That(autoStale.javaMode=="auto"&&autoStale.java==null&&autoStale.javaPin==null,"auto mode clears stale java path and pin on normalize");
        var weirdMode=ser.Deserialize<GameProfile>(oldJsonNoJava.Replace("\"loader\":\"\"","\"loader\":\"\""));
        weirdMode.javaMode="nonsense";Library.Validate(weirdMode);
        Check343Settings.That(weirdMode.javaMode=="inherit","unknown javaMode falls back to inherit");
        var emptyCustom=ser.Deserialize<GameProfile>(oldJsonNoJava);
        emptyCustom.javaMode="custom";Library.Validate(emptyCustom);
        Check343Settings.That(emptyCustom.javaMode=="inherit","custom mode without a path normalizes to inherit instead of breaking old profiles");

        // ---------- C. selection validation ----------
        Check343Settings.That(Engine.ValidateJavaSelection(fake17)==fake17,"ValidateJavaSelection accepts a complete Windows x64 javaw.exe");
        Check343Settings.ThrowsJava343(delegate{Engine.ValidateJavaSelection("");},"请选择 Java 安装目录下的 bin","empty path rejected with clear hint");
        Check343Settings.ThrowsJava343(delegate{Engine.ValidateJavaSelection(Path.Combine(sandbox,"runtime","17-test","bin","java.exe"));},"请选择 Java 安装目录下的 bin","non-javaw executable rejected");
        Check343Settings.ThrowsJava343(delegate{Engine.ValidateJavaSelection(fakeMissingGlobal);},"无法识别所选 Java","missing javaw.exe rejected");
        Check343Settings.ThrowsJava343(delegate{Engine.ValidateJavaSelection(fake32);},"不是 Windows x64 版本","x86 Java rejected as non-x64");
        Check343Settings.ThrowsJava343(delegate{Engine.ValidateJavaSelection(fakeLinux);},"不是 Windows x64 版本","Linux Java rejected as non-Windows");
        Check343Settings.ThrowsJava343(delegate{Engine.ValidateJavaSelection(fakeIncomplete);},"目录不完整","incomplete Java directory rejected with missing file name");

        // ---------- D. three-layer resolution semantics ----------
        var gLegacy=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="解析测试",mc="1.19.4",loader=""};
        var r=Engine.ResolveJava(sandbox,gLegacy,"");
        Check343Settings.That(r.Mode=="inherit"&&r.Source=="global-auto"&&r.Ready&&r.Executable==fake17&&r.Version=="17.0.9"&&r.Problem==null,"inherit + global auto resolves to prepared Java 17 runtime");
        r=Engine.ResolveJava(sandbox,gLegacy,fakeGlobal17);
        Check343Settings.That(r.Mode=="inherit"&&r.Source=="global-custom"&&r.Ready&&r.Executable==fakeGlobal17&&r.Version=="17.0.9","inherit + global custom resolves to global javaw with detected version+path");
        r=Engine.ResolveJava(sandbox,gLegacy,fakeGlobal21);
        Check343Settings.That(!r.Ready&&!r.Pending&&r.Problem!=null&&r.Problem.Contains("全局默认 Java 版本不匹配：需要 Java 17 x64，实际为 Java 21.0.2")&&r.Problem.Contains(fakeGlobal21),"inherit + wrong-major global Java gives explicit mismatch hint");
        r=Engine.ResolveJava(sandbox,gLegacy,fakeMissingGlobal);
        Check343Settings.That(!r.Ready&&!r.Pending&&r.Problem!=null&&r.Problem.Contains("全局默认 Java 不存在或无法识别")&&r.Problem.Contains(fakeMissingGlobal),"inherit + missing global Java gives explicit missing hint");
        var gAuto=gLegacy.Clone();Engine.SetJavaMode(gAuto,"auto");
        r=Engine.ResolveJava(sandbox,gAuto,fakeGlobal21);
        Check343Settings.That(r.Mode=="auto"&&r.Source=="instance-auto"&&r.Ready&&r.Executable==fake17,"instance auto ignores global Java and picks the matching prepared runtime");
        var gCustom=gLegacy.Clone();Engine.SelectJava(gCustom,fakeCustom17);
        r=Engine.ResolveJava(sandbox,gCustom,"");
        Check343Settings.That(gCustom.javaMode=="custom"&&!String.IsNullOrEmpty(gCustom.javaPin)&&r.Mode=="custom"&&r.Source=="instance-custom"&&r.Ready&&r.Executable==fakeCustom17&&r.Version=="17.0.9","instance custom pins javaw and resolves to its detected version+path");
        var gCustomMissing=gLegacy.Clone();gCustomMissing.javaMode="custom";gCustomMissing.java=fakeMissingGlobal;
        r=Engine.ResolveJava(sandbox,gCustomMissing,"");
        Check343Settings.That(!r.Ready&&!r.Pending&&r.Problem!=null&&r.Problem.Contains("为此版本指定的 Java 不存在或无法识别"),"custom missing path gives explicit hint");
        var gCustomWrong=gLegacy.Clone();gCustomWrong.javaMode="custom";gCustomWrong.java=fakeGlobal21;
        r=Engine.ResolveJava(sandbox,gCustomWrong,"");
        Check343Settings.That(!r.Ready&&r.Problem!=null&&r.Problem.Contains("为此版本指定的 Java 版本不匹配"),"custom wrong-major path gives explicit hint");
        var gCustomX86=gLegacy.Clone();gCustomX86.javaMode="custom";gCustomX86.java=fakeX86;
        r=Engine.ResolveJava(sandbox,gCustomX86,"");
        Check343Settings.That(!r.Ready&&r.Problem!=null&&r.Problem.Contains("平台不匹配")&&r.Problem.Contains("x86"),"custom x86 runtime gives explicit platform hint");
        var gCustomIncomplete=gLegacy.Clone();gCustomIncomplete.javaMode="custom";gCustomIncomplete.java=fakeIncomplete;
        r=Engine.ResolveJava(sandbox,gCustomIncomplete,"");
        Check343Settings.That(!r.Ready&&r.Problem!=null&&r.Problem.Contains("目录不完整")&&r.Problem.Contains("java.dll"),"custom incomplete runtime gives explicit missing-file hint");
        string emptyRoot=Path.Combine(sandbox,"emptyroot");Directory.CreateDirectory(emptyRoot);
        var gPending=gLegacy.Clone();Engine.SetJavaMode(gPending,"inherit");
        r=Engine.ResolveJava(emptyRoot,gPending,"");
        Check343Settings.That(r.Pending&&!r.Ready&&r.Problem==null&&r.Mode=="inherit","inherit + auto with no prepared runtime is reported as pending preparation");
        var gPendingAuto=gLegacy.Clone();Engine.SetJavaMode(gPendingAuto,"auto");
        r=Engine.ResolveJava(emptyRoot,gPendingAuto,"");
        Check343Settings.That(r.Pending&&!r.Ready&&r.Mode=="auto","instance auto with no prepared runtime is reported as pending preparation");
        Check343Settings.ThrowsJava343(delegate{Engine.SetJavaMode(gLegacy,"bogus");},"未知的 Java 选择方式","unknown java mode rejected");
        Check343Settings.ThrowsJava343(delegate{Engine.SelectJava(gLegacy.Clone(),fakeGlobal21);},"该版本需要 Windows x64 的 Java 17","SelectJava rejects a javaw with wrong major");
        var cleared=gCustom.Clone();Engine.SetJavaMode(cleared,"inherit");
        Check343Settings.That(cleared.javaMode=="inherit"&&cleared.java==null&&cleared.javaPin==null,"switching to inherit clears instance java and pin");
        Engine.SelectJava(cleared,null);
        Check343Settings.That(cleared.javaMode=="auto"&&cleared.java==null&&cleared.javaPin==null,"SelectJava(null) maps to auto mode (runtime auto-prepare)");

        // ---------- E. engine launch gate rejects before process start ----------
        object plan=NewPlan343S(sandbox,"1.19.4");
        Engine.DefaultJava="";ApplySettings343S(plan,gLegacy,false);
        Check343Settings.That(PlanField343S(plan,"Java")==fake17&&PlanLocalNotNull343S(plan)&&!PlanBool343S(plan,"JavaPinned")&&RuntimeError343S(plan)==null,"engine plan uses prepared Java 17 for inherit+global auto and passes runtime verification");
        plan=NewPlan343S(sandbox,"1.19.4");Engine.DefaultJava=fakeGlobal17;ApplySettings343S(plan,gLegacy,false);
        Check343Settings.That(PlanField343S(plan,"Java")==fakeGlobal17&&PlanLocalNotNull343S(plan)&&!PlanBool343S(plan,"JavaPinned")&&RuntimeError343S(plan)==null,"engine plan uses global custom javaw for inherit mode");
        plan=NewPlan343S(sandbox,"1.19.4");Engine.DefaultJava=fakeGlobal21;ApplySettings343S(plan,gLegacy,false);
        Exception gateErr=RuntimeError343S(plan);
        Check343Settings.That(gateErr!=null&&gateErr.GetType()==typeof(InvalidDataException)&&gateErr.Message.Contains("需要 Windows x64 的 Java 17")&&gateErr.Message.Contains("21.0.2"),"engine rejects inherit plan when global Java major mismatches, before start");
        plan=NewPlan343S(sandbox,"1.19.4");Engine.DefaultJava=fakeMissingGlobal;ApplySettings343S(plan,gLegacy,false);
        gateErr=RuntimeError343S(plan);
        Check343Settings.That(gateErr!=null&&gateErr.GetType()==typeof(InvalidDataException)&&gateErr.Message.Contains("Java 运行时不存在")&&gateErr.Message.Contains(fakeMissingGlobal),"engine rejects inherit plan when global Java path is missing, before start");
        plan=NewPlan343S(sandbox,"1.19.4");Engine.DefaultJava=fakeGlobal21;ApplySettings343S(plan,gAuto,false);
        Check343Settings.That(PlanField343S(plan,"Java")==fake17&&RuntimeError343S(plan)==null,"engine uses prepared compatible runtime for auto even if global Java is incompatible");
        plan=NewPlan343S(sandbox,"1.19.4");Engine.DefaultJava="";ApplySettings343S(plan,gCustom,false);
        Check343Settings.That(PlanField343S(plan,"Java")==fakeCustom17&&PlanBool343S(plan,"JavaPinned")&&RuntimeError343S(plan)==null,"engine uses pinned custom javaw and verifies it");
        plan=NewPlan343S(sandbox,"1.19.4");ApplySettings343S(plan,gCustomMissing,false);
        gateErr=RuntimeError343S(plan);
        Check343Settings.That(gateErr!=null&&gateErr.GetType()==typeof(InvalidDataException)&&gateErr.Message.Contains("所选本机 Java 不存在")&&gateErr.Message.Contains(fakeMissingGlobal),"engine rejects custom plan with missing javaw before start");
        plan=NewPlan343S(sandbox,"1.19.4");ApplySettings343S(plan,gCustomX86,false);
        gateErr=RuntimeError343S(plan);
        Check343Settings.That(gateErr!=null&&gateErr.GetType()==typeof(InvalidDataException)&&gateErr.Message.Contains("所选本机 Java 不兼容")&&gateErr.Message.Contains("Windows x64"),"engine rejects custom x86 javaw before start with clear incompatibility message");
        plan=NewPlan343S(sandbox,"1.19.4");ApplySettings343S(plan,gCustomWrong,false);
        gateErr=RuntimeError343S(plan);
        Check343Settings.That(gateErr!=null&&gateErr.GetType()==typeof(InvalidDataException)&&gateErr.Message.Contains("所选本机 Java 不兼容")&&gateErr.Message.Contains("需要 Windows x64 的 Java 17"),"engine rejects custom wrong-major javaw before start");
        var gTampered=gCustom.Clone();
        string customJavaw=Path.Combine(sandbox,"custom","17-c","bin","javaw.exe");byte[] originalBytes=File.ReadAllBytes(customJavaw);
        File.WriteAllBytes(customJavaw,originalBytes.Concat(new byte[]{9}).ToArray());
        plan=NewPlan343S(sandbox,"1.19.4");ApplySettings343S(plan,gTampered,false);
        gateErr=RuntimeError343S(plan);
        Check343Settings.That(gateErr!=null&&gateErr.GetType()==typeof(InvalidDataException)&&gateErr.Message.Contains("本机 Java 与所选版本不符或文件有变化"),"engine rejects tampered pinned javaw (hash mismatch) before start");
        File.WriteAllBytes(customJavaw,originalBytes);
        plan=NewPlan343S(sandbox,"1.19.4");Engine.DefaultJava="";ApplySettings343S(plan,gLegacy,false);Check343Settings.That(RuntimeError343S(plan)==null&&PlanField343S(plan,"Java")==fake17,"fixture restore keeps prepared runtime verifying");
        plan=NewPlan343S(emptyRoot,"1.19.4");ApplySettings343S(plan,gLegacy,false);
        Check343Settings.That(!PlanLocalNotNull343S(plan)&&!PlanBool343S(plan,"JavaPinned"),"auto mode with no prepared runtime leaves Local empty so the library preparation pipeline decides Java instead of faking a passing local Java");
        Engine.DefaultJava="";

        // ---------- F. Library persistence / migration of stored profile ----------
        var legacy=new GameProfile{schema=1,id=Guid.NewGuid().ToString("N"),name="旧版实例",mc="1.19.4",loader="",external=""};
        Library.Create(sandbox,legacy,null,(a,b)=>{},CancellationToken.None);
        string profilePath=Path.Combine(Library.Folder(sandbox,legacy.id),"profile.json");
        var dict=ser.Deserialize<Dictionary<string,object>>(File.ReadAllText(profilePath));
        dict.Remove("javaMode");File.WriteAllText(profilePath,ser.Serialize(dict),new UTF8Encoding(false));
        Check343Settings.That(!File.ReadAllText(profilePath).Contains("javaMode"),"fixture: stored old profile.json has no javaMode field");
        var legacyRead=Library.SettingsFor(sandbox,legacy.id);
        Check343Settings.That(legacyRead.javaMode=="inherit"&&legacyRead.java==null,"old stored profile without javaMode reads as inherit (existing behavior kept)");
        var edit=legacyRead.Clone();Engine.SetJavaMode(edit,"auto");Library.Configure(sandbox,legacyRead,edit);
        Check343Settings.That(Library.SettingsFor(sandbox,legacy.id).javaMode=="auto"&&File.ReadAllText(profilePath).Contains("\"javaMode\":\"auto\""),"auto mode persists to profile.json through Library.Configure");
        edit=Library.SettingsFor(sandbox,legacy.id).Clone();Engine.SelectJava(edit,fakeCustom17);Library.Configure(sandbox,Library.SettingsFor(sandbox,legacy.id),edit);
        var savedCustom=Library.SettingsFor(sandbox,legacy.id);
        Check343Settings.That(savedCustom.javaMode=="custom"&&savedCustom.java==fakeCustom17&&!String.IsNullOrEmpty(savedCustom.javaPin),"custom javaw path+pin persist to profile.json");
        edit=savedCustom.Clone();Engine.SetJavaMode(edit,"inherit");Library.Configure(sandbox,savedCustom,edit);
        var savedInherit=Library.SettingsFor(sandbox,legacy.id);
        Check343Settings.That(savedInherit.javaMode=="inherit"&&savedInherit.java==null&&savedInherit.javaPin==null,"inherit mode persists and clears java path+pin");

        // ---------- G. real UI flows ----------
        var w=new MainWindow(shell,sandbox);w.preview=false;I18n.Configure("zh");
        w.prefs.language="zh";w.prefs.theme="dark";w.prefs.accent="gold";w.prefs.defaultHeapMiB=6144;w.prefs.defaultJava="";w.ApplyPreferences();
        Check343Settings.That(Engine.DefaultJava==""&&w.prefs.defaultJava=="","preferences normalize default Java to auto");
        w.settingsSection="launch";w.Navigate(2);Pump343S();
        string st=Texts343S(w.settingsHost);
        HasText343S(st,"默认 Java（全局）","settings launch section has global default Java card");
        HasText343S(st,"当前默认：自动选择","global Java card shows auto as current default");
        HasText343S(st,"本机已准备的 Java：","global Java card lists detected prepared runtimes");
        HasText343S(st,"Java 17.0.9 · "+fake17,"global Java card shows detected Java 17 version and path");
        HasText343S(st,"默认内存","settings launch section has default memory card");
        HasText343S(st,"系统物理内存：","default memory card shows system total/used/available memory");
        HasText343S(st,"6144","default memory card shows current value 6144");
        HasText343S(st,"默认 JVM 与游戏参数","settings launch section keeps JVM/game arguments group");
        HasText343S(st,"单版本覆盖","settings launch section keeps per-version override group");
        Check343Settings.That(Button343(w.settingsHost,"自动选择（按版本）")!=null&&Button343(w.settingsHost,"选择本机 javaw.exe…")!=null,"global Java card offers auto + browse javaw buttons");
        Capture343S(shell,pictures,"01-SettingsLaunch-Dark");

        TextBox heapBox=TextBox343S(w.settingsHost,"6144");
        Check343Settings.That(heapBox!=null,"default memory input shows 6144");
        heapBox.Text="999999";Click343(w.settingsHost,"保存内存");Pump343S();
        Check343Settings.That(w.prefs.defaultHeapMiB==6144&&Texts343S(w.settingsHost).Contains("内存需为 1024 到 32768 MiB。"),"invalid default memory rejected with range hint and not saved");
        heapBox.Text="8192";Click343(w.settingsHost,"保存内存");Pump343S();
        Check343Settings.That(w.prefs.defaultHeapMiB==8192&&Texts343S(w.settingsHost).Contains("默认内存已保存"),"valid default memory saved immediately with feedback");
        Check343Settings.That(File.Exists(SettingsFile)&&File.ReadAllText(SettingsFile).Contains("8192"),"default memory persisted into launcher settings file");
        Click343(w.settingsHost,"恢复默认内存");Pump343S();
        Check343Settings.That(w.prefs.defaultHeapMiB==3072&&Texts343S(w.settingsHost).Contains("默认内存已恢复为 3072 MiB"),"restore default memory resets to 3072 with feedback");
        heapBox=TextBox343S(w.settingsHost,"3072");heapBox.Text="6144";Click343(w.settingsHost,"保存内存");Pump343S();
        Check343Settings.That(w.prefs.defaultHeapMiB==6144,"default memory restored to 6144 for remaining checks");

        w.prefs.defaultJava=fakeGlobal17;w.ApplyPreferences();w.settingsSection="launch";w.Navigate(2);Pump343S();
        st=Texts343S(w.settingsHost);
        HasText343S(st,"当前默认：Java 17.0.9 · "+fakeGlobal17,"global Java card shows selected javaw version+path");
        HasText343S(st,"跟随全局的版本使用此 Java；单版本仍可选择自动或单独指定。","global Java card explains inheritance and overrides");
        Check343Settings.That(Engine.ValidateJavaSelection(fakeGlobal17)==fakeGlobal17,"selecting/validating a global javaw returns normalized path ready to save with feedback");
        string savedText=File.ReadAllText(SettingsFile);
        Check343Settings.That(savedText.Contains("\"defaultJava\"")&&savedText.Contains("17-g"),"global default Java persisted into launcher settings file");
        Capture343S(shell,pictures,"02-SettingsLaunch-GlobalJava-Dark");
        Click343(w.settingsHost,"自动选择（按版本）");Pump343S();
        Check343Settings.That(w.prefs.defaultJava==""&&Engine.DefaultJava==""&&!Texts343S(w.settingsHost).Contains("17-g"),"global Java auto button clears persisted choice and restores prepared list");
        st=Texts343S(w.settingsHost);HasText343S(st,"全局默认 Java 已设为自动选择","global Java reset shows feedback");
        Check343Settings.That(!File.ReadAllText(SettingsFile).Contains("17-g"),"auto global Java is persisted (path removed from settings file)");

        // -- per-instance launch settings: three modes --
        w.downloadSection="game";w.Navigate(7);Pump343S();
        w.manageId=legacy.id;w.RefreshShelf();Pump343S();w.manageProTab="launch";w.RefreshShelf();Pump343S();
        var fx=w.UI<StackPanel>("GameFocus");string launch=Texts343S(fx);
        HasText343S(launch,"Java 运行环境","instance launch shows Java runtime card");
        HasText343S(launch,"需要 Java 17 x64。当前实际环境：跟随全局 · Java 17.0.9  ·  "+fake17,"instance launch shows required major and actual resolved version+path for inherit");
        Check343Settings.That(Button343(fx,"跟随全局")!=null&&Button343(fx,"自动选择")!=null&&Button343(fx,"浏览 javaw.exe")!=null,"version launch exposes follow-global / auto / custom javaw controls");
        HasText343S(launch,"全局默认：自动选择（按版本）","instance launch shows current global default: auto");
        Capture343S(shell,pictures,"03-ManageLaunch-InheritAuto-Dark");
        Click343(fx,"自动选择");Pump343S();
        Check343Settings.That(Library.SettingsFor(sandbox,legacy.id).javaMode=="auto","clicking auto persists javaMode=auto");
        fx=w.UI<StackPanel>("GameFocus");launch=Texts343S(fx);
        HasText343S(launch,"需要 Java 17 x64。当前实际环境：自动选择 · Java 17.0.9  ·  "+fake17,"auto mode UI shows detected runtime version+path");
        w.prefs.defaultJava=fakeGlobal17;w.ApplyPreferences();w.manageProTab="launch";w.RefreshShelf();Pump343S();
        fx=w.UI<StackPanel>("GameFocus");launch=Texts343S(fx);
        Check343Settings.That(launch.Contains("需要 Java 17 x64。当前实际环境：自动选择 · Java 17.0.9  ·  "+fake17)&&!launch.Contains("全局默认：自动选择"),"auto mode keeps using its own matching runtime while global default is a different javaw");
        Capture343S(shell,pictures,"04-ManageLaunch-Auto-Dark");
        Click343(fx,"跟随全局");Pump343S();
        Check343Settings.That(Library.SettingsFor(sandbox,legacy.id).javaMode=="inherit","clicking follow-global persists javaMode=inherit");
        fx=w.UI<StackPanel>("GameFocus");launch=Texts343S(fx);
        HasText343S(launch,"需要 Java 17 x64。当前实际环境：跟随全局 · Java 17.0.9  ·  "+fakeGlobal17,"inherit mode UI switches to global javaw path");
        HasText343S(launch,"全局默认："+fakeGlobal17,"instance launch shows configured global default path");

        w.prefs.defaultJava=fakeGlobal21;w.ApplyPreferences();w.manageProTab="launch";w.RefreshShelf();Pump343S();
        fx=w.UI<StackPanel>("GameFocus");launch=Texts343S(fx);
        HasText343S(launch,"需要 Java 17 x64。当前实际环境：全局默认 Java 版本不匹配：需要 Java 17 x64，实际为 Java 21.0.2。路径："+fakeGlobal21,"inherit with mismatched global Java shows detected version+path and mismatch reason");
        HasText343S(launch,"当前 Java 缺失或不兼容，启动前会被拒绝；请重新选择，或改为跟随全局/自动选择。","incompatible inherit shows startup rejection warning");
        Capture343S(shell,pictures,"05-ManageLaunch-InheritMismatch-Dark");

        w.prefs.defaultJava=fakeMissingGlobal;w.ApplyPreferences();w.manageProTab="launch";w.RefreshShelf();Pump343S();
        fx=w.UI<StackPanel>("GameFocus");launch=Texts343S(fx);
        HasText343S(launch,"需要 Java 17 x64。当前实际环境：全局默认 Java 不存在或无法识别：需要 Java 17 x64。路径："+fakeMissingGlobal,"inherit with missing global javaw shows explicit missing path hint");
        HasText343S(launch,"启动前会被拒绝","missing global javaw shows startup rejection warning");

        w.prefs.defaultJava="";w.ApplyPreferences();w.manageProTab="launch";w.RefreshShelf();Pump343S();
        fx=w.UI<StackPanel>("GameFocus");Click343(fx,"跟随全局");Pump343S();
        fx=w.UI<StackPanel>("GameFocus");launch=Texts343S(fx);
        HasText343S(launch,"需要 Java 17 x64。当前实际环境：跟随全局 · Java 17.0.9  ·  "+fake17,"follow-global with auto default resolves to prepared runtime");

        // -- custom mode persisted via engine API then displayed --
        var curProfile=Library.SettingsFor(sandbox,legacy.id);
        var customEdit=curProfile.Clone();Engine.SelectJava(customEdit,fakeCustom17);Library.Configure(sandbox,curProfile,customEdit);
        w.manageProTab="launch";w.RefreshShelf();Pump343S();
        fx=w.UI<StackPanel>("GameFocus");launch=Texts343S(fx);
        HasText343S(launch,"需要 Java 17 x64。当前实际环境：Java 17.0.9  ·  "+fakeCustom17,"custom mode UI shows selected javaw detected version+path");
        var saved=Library.SettingsFor(sandbox,legacy.id);
        Check343Settings.That(saved.javaMode=="custom"&&saved.java==fakeCustom17&&!String.IsNullOrEmpty(saved.javaPin),"custom selection persisted with pin");
        Capture343S(shell,pictures,"06-ManageLaunch-Custom-Dark");

        var badCustom=curProfile.Clone();Engine.SetJavaMode(badCustom,"custom");badCustom.java=fakeGlobal21;badCustom.javaPin=null;Library.Configure(sandbox,saved,badCustom);
        w.manageProTab="launch";w.RefreshShelf();Pump343S();
        fx=w.UI<StackPanel>("GameFocus");launch=Texts343S(fx);
        HasText343S(launch,"需要 Java 17 x64。当前实际环境：为此版本指定的 Java 版本不匹配：需要 Java 17 x64，实际为 Java 21.0.2。路径："+fakeGlobal21,"custom mismatched javaw shows clear rejection reason");
        HasText343S(launch,"启动前会被拒绝","custom mismatch shows startup rejection warning");
        Capture343S(shell,pictures,"07-ManageLaunch-CustomMismatch-Dark");
        Click343(fx,"自动选择");Pump343S();
        Check343Settings.That(Library.SettingsFor(sandbox,legacy.id).javaMode=="auto","restored auto mode after custom mismatch check");

        // -- memory + login + advanced still present in launch tab (regression) --
        fx=w.UI<StackPanel>("GameFocus");launch=Texts343S(fx);
        HasText343S(launch,"游戏内存","launch tab keeps memory card");
        HasText343S(launch,"系统物理内存","launch tab keeps system memory info");
        HasText343S(launch,"默认登录方式与自动进入服务器","launch tab keeps server login card");
        HasText343S(launch,"高级选项","launch tab keeps advanced options expander");

        // -- light/dark + categories + manage tabs + home screenshots --
        string[] catLabels={"下载与网络","游戏与启动","外观与行为","安装与更新","本机数据","关于"};
        string[] catFiles={"Download","Launch","Behavior","Update","Data","About"};
        foreach(string theme in new[]{"dark","light"}){
            w.prefs.theme=theme;w.prefs.accent="gold";w.prefs.language="zh";w.ApplyPreferences();
            w.settingsSection="download";w.Navigate(2);Pump343S();
            for(int i=0;i<catLabels.Length;i++){
                if(i>0){Click343(w.Body,catLabels[i]);Pump343S();}
                string body=Texts343S(w.Body);
                Check343Settings.That(body.Contains(catLabels[i])&&body.Length>50,"settings category renders in "+theme+": "+catLabels[i]);
                Capture343S(shell,pictures,"Settings-"+catFiles[i]+"-"+theme);
            }
            w.downloadSection="game";w.Navigate(7);Pump343S();
            w.manageId=legacy.id;w.manageProTab="overview";w.RefreshShelf();Pump343S();
            string[] tabs={"overview","launch","mods","export","data"};
            foreach(string tab in tabs){
                w.manageProTab=tab;w.RefreshShelf();Pump343S();
                string body=Texts343S(w.Body);
                Check343Settings.That(body.Length>50,"manage tab renders in "+theme+": "+tab);
                Capture343S(shell,pictures,"Manage-"+tab+"-"+theme);
            }
            w.manageId=null;w.prefs.authMode=null;w.SetProfile(legacy.id,false);w.Navigate(7);Pump343S();
            Capture343S(shell,pictures,"Home-"+theme);
        }

        // -- accent presets x dark/light: primary button, selected tab, window background --
        string[] accents=new[]{"gold","sky","mint","rose"};string[] hexes=new[]{"#FFCF77","#6EC8FF","#72E0B5","#FF91AF"};
        foreach(string theme in new[]{"dark","light"})for(int i=0;i<accents.Length;i++){
            w.prefs.theme=theme;w.prefs.accent=accents[i];w.prefs.language="zh";w.ApplyPreferences();
            var gold=(Style)w.view.Resources["Gold"];
            var bg=gold.Setters.OfType<Setter>().FirstOrDefault(x=>x.Property==Control.BackgroundProperty);
            var fg=gold.Setters.OfType<Setter>().FirstOrDefault(x=>x.Property==Control.ForegroundProperty);
            var sel=(SolidColorBrush)w.UI<Border>("Selected").Background;var rb=(SolidColorBrush)w.view.Background;
            Check343Settings.That(Palette.AccentHex==hexes[i]&&bg!=null&&((SolidColorBrush)bg.Value).Color==Palette.Parse(hexes[i]),"accent drives primary buttons: "+theme+"/"+accents[i]);
            Check343Settings.That(fg!=null&&((SolidColorBrush)fg.Value).Color==Palette.Parse(Palette.AccentInkHex),"accent drives primary button ink: "+theme+"/"+accents[i]);
            Check343Settings.That(sel.Color==Palette.Parse(hexes[i]),"accent drives selected tab: "+theme+"/"+accents[i]);
            Check343Settings.That(rb.Color==Palette.Parse(Palette.BgHex),"theme drives window background: "+theme+"/"+accents[i]);
            w.settingsSection="launch";w.Navigate(2);Pump343S();
            Capture343S(shell,pictures,"AccentSettings-"+theme+"-"+accents[i]);
        }
        Check343Settings.That(true,"settings screenshot matrix complete");

        // -- English mode keeps new Java/memory controls translated --
        w.prefs.language="en";w.prefs.theme="dark";w.prefs.accent="gold";w.ApplyPreferences();
        w.settingsSection="launch";w.Navigate(2);Pump343S();
        string en=Texts343S(w.settingsHost);
        Check343Settings.That(en.Contains("Default Java (global)")&&en.Contains("Default memory")&&en.Contains("Requires Java")==false&&!en.Contains("默认 Java")&&!en.Contains("默认内存"),"settings launch section Java and memory cards render in English");
        w.downloadSection="game";w.Navigate(7);Pump343S();w.manageId=legacy.id;w.manageProTab="launch";w.RefreshShelf();Pump343S();
        string enm=Texts343S(w.UI<StackPanel>("GameFocus"));
        Check343Settings.That(enm.Contains("Java runtime")&&enm.Contains("Automatic")&&!enm.Contains("Java 运行环境")&&!enm.Contains("自动选择"),"version launch Java controls render in English");
        Capture343S(shell,pictures,"Manage-launch-English");
        w.prefs.language="zh";w.ApplyPreferences();
        Engine.DefaultJava="";
    }

    static void Pump343S(){
        var frame=new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>frame.Continue=false));
        Dispatcher.PushFrame(frame);
    }
    static void Capture343S(Grid shell,string folder,string label){
        shell.Measure(new Size(1240,760));shell.Arrange(new Rect(0,0,1240,760));shell.UpdateLayout();Pump343S();
        var bmp=new RenderTargetBitmap(1240,760,96,96,PixelFormats.Pbgra32);bmp.Render(shell);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bmp));
        using(var dest=File.Create(IO.Combine(folder,label+".png")))png.Save(dest);
    }
    static void Gather343S(DependencyObject node,StringBuilder sb){
        if(node==null)return;
        var text=node as TextBlock;if(text!=null)sb.AppendLine(text.Text??"");
        var input=node as TextBox;if(input!=null){sb.AppendLine(input.Text??"");return;}
        var button=node as Button;if(button!=null){var label=button.Content as string;if(label!=null)sb.AppendLine(label);}
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children)Gather343S(child,sb);return;}
        var border=node as Border;if(border!=null){if(border.Child!=null)Gather343S(border.Child,sb);return;}
        var content=node as ContentControl;if(content!=null){var str=content.Content as string;if(str!=null)sb.Append(str).Append('\n');var child=content.Content as DependencyObject;if(child!=null)Gather343S(child,sb);return;}
        var decorator=node as Decorator;if(decorator!=null&&decorator.Child!=null)Gather343S(decorator.Child,sb);
    }
    static string Texts343S(DependencyObject root){var sb=new StringBuilder();Gather343S(root,sb);return sb.ToString();}
    static Button Button343(DependencyObject node,string label){
        if(node==null)return null;
        var button=node as Button;if(button!=null&&(button.Content as string)==label)return button;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=Button343(child,label);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return Button343(border.Child,label);
        var content=node as ContentControl;if(content!=null)return Button343(content.Content as DependencyObject,label);
        var decorator=node as Decorator;if(decorator!=null)return Button343(decorator.Child,label);
        return null;
    }
    static void Click343(DependencyObject owner,string label){
        var button=Button343(owner,label);if(button==null)throw new Exception("missing button: "+label);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump343S();
    }
    static TextBox TextBox343S(DependencyObject node,string text){
        if(node==null)return null;var box=node as TextBox;if(box!=null&&box.Text==text)return box;
        var panel=node as Panel;if(panel!=null){foreach(UIElement child in panel.Children){var hit=TextBox343S(child,text);if(hit!=null)return hit;}return null;}
        var border=node as Border;if(border!=null)return TextBox343S(border.Child,text);
        var content=node as ContentControl;if(content!=null)return TextBox343S(content.Content as DependencyObject,text);
        var decorator=node as Decorator;if(decorator!=null)return TextBox343S(decorator.Child,text);return null;
    }
}

static class Check343Settings {
    static int n;
    internal static void That(bool condition,string what){
        if(!condition)throw new Exception(what);n++;Console.WriteLine("PASS "+what);
    }
    internal static void ThrowsJava343(Action run,string fragment,string what){
        try{run();}catch(InvalidDataException ex){if(!ex.Message.Contains(fragment))throw new Exception(what+" :: message lacked ["+fragment+"] :: "+ex.Message);That(true,what);return;}
        throw new Exception(what+" :: no InvalidDataException thrown");
    }
    [STAThread] public static int Main(string[] args){
        try{
            var app=new Application();
            System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            app.DispatcherUnhandledException+=delegate(object s,DispatcherUnhandledExceptionEventArgs e){Console.Error.WriteLine("DISPATCHER-UNHANDLED "+e.Exception.GetType().FullName+" :: "+e.Exception.Message+"\n"+e.Exception.StackTrace);e.Handled=true;};
            AppDomain.CurrentDomain.UnhandledException+=delegate(object s,UnhandledExceptionEventArgs e){var ex=e.ExceptionObject as Exception;Console.Error.WriteLine("APP-UNHANDLED "+(ex!=null?ex.GetType().FullName:"?")+" :: "+(ex!=null?ex.Message:""));};
            TaskScheduler.UnobservedTaskException+=delegate(object s,UnobservedTaskExceptionEventArgs e){Console.Error.WriteLine("TASK-UNOBSERVED "+e.Exception.GetType().FullName+" :: "+e.Exception.Message);e.SetObserved();};
            MainWindow.Test343Settings(args[0],args[1],args[2]);
            Console.WriteLine("Total "+n);return 0;
        }catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
    }
}
}