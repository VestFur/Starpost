using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace Starpost {
public static partial class Engine {
    public static int DefaultHeapMiB=3072;
    public static string DefaultJvmArgs="",DefaultGameArgs="";
    static readonly string[] JvmBlocked={"-Xmx","-Xms","-cp","-classpath","--class-path","-p","--module-path","--upgrade-module-path","-javaagent","-agentlib","-agentpath","-Xrun","-splash","-jar","@","-XX:OnError","-XX:OnOutOfMemoryError","-XX:OnInternalError","-XX:ErrorHandler","-XX:ErrorFile","-XX:HeapDumpPath","-XX:+StartAttachListener","-Djava.class.path","-Djava.library.path","-Djna.tmpdir","-Dorg.lwjgl.system.SharedLibraryExtractPath","-Dio.netty.native.workdir","-Dlog4j.configurationFile","-Dminecraft.launcher","-Djava.system.class.loader","-Djava.ext.dirs","-Dfabric.addMods"};
    internal sealed class LaunchPreset {public string Id,Title,Detail,Jvm;}
    internal static readonly LaunchPreset[] LaunchPresets={
        new LaunchPreset{Id="default",Title="默认",Detail="沿用启动器默认参数与游戏自身配置。",Jvm=""},
        new LaunchPreset{Id="balanced",Title="均衡",Detail="G1 垃圾收集器，单次停顿目标 50 毫秒。",Jvm="-XX:+UseG1GC -XX:MaxGCPauseMillis=50"},
        new LaunchPreset{Id="lowlatency",Title="低延迟",Detail="G1 并行引用处理，单次停顿目标 30 毫秒，适合内存余量充足时。",Jvm="-XX:+UseG1GC -XX:+ParallelRefProcEnabled -XX:MaxGCPauseMillis=30"},
        new LaunchPreset{Id="throughput",Title="高吞吐",Detail="G1 较大堆区与区域大小，优先减少垃圾收集频率。",Jvm="-XX:+UseG1GC -XX:G1HeapRegionSize=8M -XX:MaxGCPauseMillis=100"}
    };
    internal static string PresetJvm(string id){foreach(var p in LaunchPresets)if(p.Id==id)return p.Jvm;return "";}
    static readonly string[] GameBlocked={"--username","--uuid","--accessToken","--clientId","--xuid","--userType","--gameDir","--assetsDir","--assetIndex","--version","--session","--quickPlayMultiplayer","--width","--height","--fullscreen"};
    internal static List<string> SplitArguments(string text,bool jvm){
        var list=new List<string>();if(String.IsNullOrWhiteSpace(text))return list;
        Need(text.Length<=2000,"参数内容过长，请控制在 2000 个字符以内。");
        foreach(char c in text)Need(c!='\r'&&c!='\n'&&!Char.IsControl(c),"参数中不能包含换行或控制字符。");
        var part=new System.Text.StringBuilder();bool quote=false,any=false;
        for(int i=0;i<text.Length;i++){
            char c=text[i];
            if(c=='"'){quote=!quote;any=true;continue;}
            if(!quote&&Char.IsWhiteSpace(c)){if(part.Length>0||any){list.Add(part.ToString());part.Length=0;any=false;}continue;}
            part.Append(c);
        }
        Need(!quote,"引号没有配对，请检查参数。");
        if(part.Length>0||any)list.Add(part.ToString());
        Need(list.Count<=96,"参数条目过多，请精简后再保存。");
        foreach(string token in list){
            Need(token.Length>0&&token.Length<=600,"单条参数长度需在 1 到 600 个字符之间。");
            string lower=token.ToLowerInvariant();
            if(jvm)foreach(string bad in JvmBlocked)Need(!lower.StartsWith(bad.ToLowerInvariant()),"以下 JVM 参数由启动器管理，不能覆盖："+bad);
            else foreach(string bad in GameBlocked)Need(!lower.StartsWith(bad.ToLowerInvariant()),"身份、目录与窗口参数由启动器管理："+bad);
        }
        return list;
    }
    internal static void ValidateLaunchOptions(string jvm,string game,int width,int height){
        SplitArguments(jvm,true);SplitArguments(game,false);
        Need((width==0&&height==0)||(width>=320&&width<=7680&&height>=240&&height<=4320),"窗口尺寸需同时留空，或填写 320–7680 × 240–4320 之间的整数。");
    }
    internal static bool QuickPlaySupported(string mc){
        if(String.IsNullOrEmpty(mc))return false;
        return mc.StartsWith("1.20.",StringComparison.Ordinal)||mc=="1.20"||mc.StartsWith("1.21",StringComparison.Ordinal)||mc.StartsWith("26.",StringComparison.Ordinal);
    }
}
}