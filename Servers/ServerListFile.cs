using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
namespace Starpost {
// Uncompressed Java NBT. Walk bounded spans, never re-serialize an unrelated tag.
internal sealed class ServerListFile {
    const int Limit=4194304;
    byte[] data; int pos,left=120000,at=-1,count,end;
    sealed class Entry { internal string Name,Host;internal int N0,N1,H0,H1; }
    List<Entry> entries=new List<Entry>();
    static void Require(bool ok){if(!ok)throw new InvalidDataException("多人游戏列表格式不明，原文件保留。请先在游戏中核对。");}
    int Read(int n){Require(n>=0&&pos<=data.Length-n);int start=pos;pos+=n;return start;}
    int B(){return data[Read(1)];}
    int I(){int n=B()<<24|B()<<16|B()<<8|B();Require(n>=0&&n<=Limit);return n;}
    static void Int(Stream s,int n){s.WriteByte((byte)(n>>24));s.WriteByte((byte)(n>>16));s.WriteByte((byte)(n>>8));s.WriteByte((byte)n);}
    // DataInput.readUTF uses modified UTF-8, including CESU-8 surrogate pairs.
    string Text(){
        int size=B()*256+B(),stop=pos+size;Require(stop<=data.Length);
        var sb=new StringBuilder(size);
        while(pos<stop){
            int c=B();
            if(c>0&&c<128)sb.Append((char)c);
            else{
                Require(c>=192&&c<240);
                int d=B();Require((d&192)==128);
                if(c<224){int x=(c&31)*64+(d&63);Require(x==0||x>=128);sb.Append((char)x);}
                else{int e=B();Require((e&192)==128);int x=(c&15)*4096+(d&63)*64+(e&63);Require(x>=2048);sb.Append((char)x);}
            }
        }
        Require(pos==stop);return sb.ToString();
    }
    static void Put(Stream s,string text){
        var b=new MemoryStream();
        foreach(char c in text){
            if(c>0&&c<128)b.WriteByte((byte)c);
            else{
                if(c>=2048){b.WriteByte((byte)(224|(c>>12)));b.WriteByte((byte)(128|((c>>6)&63)));}
                else b.WriteByte((byte)(192|(c>>6)));
                b.WriteByte((byte)(128|(c&63)));
            }
        }
        Require(b.Length<=65535);s.WriteByte((byte)(b.Length>>8));s.WriteByte((byte)b.Length);b.WriteTo(s);
    }
    void Skip(int t,int depth){
        Require(--left>=0&&depth<64);
        switch(t){
        case 1:Read(1);break;case 2:Read(2);break;case 3:case 5:Read(4);break;case 4:case 6:Read(8);break;
        case 7:Read(I());break;case 8:Text();break;
        case 9:{int k=B(),n=I();Require(k<=12&&n<=left&&(n==0||k>0));for(int i=0;i<n;i++)Skip(k,depth+1);break;}
        case 10:{int k;while((k=B())!=0){Text();Skip(k,depth+1);}break;}
        case 11:Read(I()*4);break;case 12:Read(I()*8);break;
        default:Require(false);break;}
    }
    void Parse(byte[] raw){
        data=raw;Require(raw.Length<=Limit&&B()==10);Text();int t;
        while((t=B())!=0){
            if(Text()!="servers"){Skip(t,0);continue;}
            Require(t==9&&at<0);at=pos;int kind=B();count=I();
            Require((kind==10||kind==0&&count==0)&&count<=4096);
            for(int i=0;i<count;i++){
                var e=new Entry();int k;
                while((k=B())!=0){
                    string key=Text();
                    if(key=="name"){Require(k==8&&e.Name==null);e.N0=pos;e.Name=Text();e.N1=pos;}
                    else if(key=="ip"){Require(k==8&&e.Host==null);e.H0=pos;e.Host=Text();e.H1=pos;}
                    else Skip(k,1);
                }
                Require(e.Name!=null&&e.Host!=null);entries.Add(e);
            }
            end=pos;
        }
        Require(pos==raw.Length&&at>=0);
    }
    static bool Same(string a,string b){return String.Equals(a.Trim(),b.Trim(),StringComparison.OrdinalIgnoreCase);}
    internal static byte[] Merge(byte[] old,string lastName,string lastHost,string name,string host,out bool registered){
        registered=false;
        if(String.IsNullOrWhiteSpace(host))return old;
        Require(!String.IsNullOrWhiteSpace(name)&&name.Length<=36&&host.Length<=260&&!host.Any(Char.IsControl)&&!name.Any(Char.IsControl));
        var p=new ServerListFile();
        if(old==null){
            using(var s=new MemoryStream()){
                s.WriteByte(10);Put(s,"");s.WriteByte(9);Put(s,"servers");s.WriteByte(10);Int(s,0);s.WriteByte(0);old=s.ToArray();
            }
        }
        p.Parse(old);
        Entry own=null;
        if(!String.IsNullOrEmpty(lastHost)){
            var found=p.entries.Where(e=>Same(e.Host,lastHost)).ToList();
            if(found.Count>1||found.Count==1&&(found[0].Name!=lastName||found[0].Host!=lastHost))
                throw new InvalidDataException("原多人条目已由玩家修改，未写入。保留原条目可取消勾选后同步。");
            if(found.Count==1)own=found[0];
        }
        if(p.entries.Any(e=>e!=own&&Same(e.Host,host))){
            if(own!=null)throw new InvalidDataException("新地址已有独立条目，未覆盖。请取消写入或先在游戏里核对。");
            return old; // A player's existing entry is never adopted.
        }
        registered=true;
        using(var s=new MemoryStream()){
            if(own==null){
                Require(p.count<4096);
                s.Write(old,0,p.at);s.WriteByte(10);Int(s,p.count+1);s.Write(old,p.at+5,p.end-p.at-5);
                s.WriteByte(8);Put(s,"name");Put(s,name);s.WriteByte(8);Put(s,"ip");Put(s,host);
                s.WriteByte(1);Put(s,"hidden");s.WriteByte(0);s.WriteByte(0);
                s.Write(old,p.end,old.Length-p.end);
            }else{
                int offset=0;
                foreach(int k in new[]{own.N0,own.H0}.OrderBy(x=>x)){
                    s.Write(old,offset,k-offset);Put(s,k==own.N0?name:host);offset=k==own.N0?own.N1:own.H1;
                }
                s.Write(old,offset,old.Length-offset);
            }
            byte[] result=s.ToArray();new ServerListFile().Parse(result);return result;
        }
    }
}
}