using System;
namespace Starpost {
// Progress values reported by a running task. A stage change clears stale metrics;
// speed uses a recent sampling window instead of the whole task lifetime.
public sealed class WorkProgress {
    public string Stage="";
    public bool HasPercent; public int Percent;
    public bool HasBytes; public long DoneBytes,TotalBytes;
    public bool HasFiles; public long DoneFiles,TotalFiles;
    public bool HasSpeed; public double BytesPerSecond;
    public DateTime SampleStartUtc,LastSampleUtc;
    long SampleStartBytes;
    public void Reset(){Stage="";HasPercent=false;Percent=0;HasBytes=false;DoneBytes=TotalBytes=0;HasFiles=false;DoneFiles=TotalFiles=0;HasSpeed=false;BytesPerSecond=0;SampleStartUtc=default(DateTime);LastSampleUtc=default(DateTime);SampleStartBytes=0;}
    void ClearMeasures(){HasPercent=false;Percent=0;HasBytes=false;DoneBytes=TotalBytes=0;HasFiles=false;DoneFiles=TotalFiles=0;HasSpeed=false;BytesPerSecond=0;SampleStartUtc=default(DateTime);LastSampleUtc=default(DateTime);SampleStartBytes=0;}
    void EnterStage(string stage){
        string next=stage??"";
        if(!String.Equals(Stage,next,StringComparison.Ordinal)){Stage=next;ClearMeasures();}
    }
    public void ApplyPercent(string stage,int value){
        EnterStage(stage);
        HasPercent=value>=0;
        if(value>=0)Percent=Math.Max(0,Math.Min(100,value));
    }
    public void ApplyBytes(string stage,long done,long total){
        bool same=String.Equals(Stage,stage??"",StringComparison.Ordinal);
        EnterStage(stage);
        DateTime now=DateTime.UtcNow;
        if(!same||!HasBytes||done<DoneBytes||total!=TotalBytes||SampleStartUtc==default(DateTime)){
            SampleStartUtc=now;SampleStartBytes=done;LastSampleUtc=now;HasSpeed=false;BytesPerSecond=0;
        }
        HasBytes=true;DoneBytes=done;TotalBytes=Math.Max(0,total);
        if(TotalBytes>0){HasPercent=true;Percent=(int)Math.Min(100,Math.Max(0,done)*100/TotalBytes);}
        double seconds=(now-SampleStartUtc).TotalSeconds;
        if(seconds>=0.5){
            BytesPerSecond=Math.Max(0,(done-SampleStartBytes)/seconds);
            HasSpeed=done>0&&BytesPerSecond>0;LastSampleUtc=now;
            if(seconds>=5.0){SampleStartUtc=now;SampleStartBytes=done;}
        }
    }
    public void ApplyFiles(string stage,long done,long total){
        EnterStage(stage);
        HasFiles=true;DoneFiles=done;TotalFiles=total;
        if(total>0){HasPercent=true;Percent=(int)Math.Min(100,Math.Max(0,done)*100/total);}
    }
    public bool SpeedFresh(DateTime now){return HasSpeed&&LastSampleUtc!=default(DateTime)&&(now-LastSampleUtc).TotalSeconds<=6.0;}
}
}
