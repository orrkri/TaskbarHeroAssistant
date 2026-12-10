using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;

internal sealed class HeroDpsLiveFrame
{
    internal readonly HeroDpsReport Report;
    internal readonly string State;
    internal readonly bool Ended;
    internal readonly int Segment;
    internal readonly long EventCount;
    internal readonly double LastEventSeconds;
    internal HeroDpsLiveFrame(HeroDpsReport report,string state,bool ended,int segment,long count,double lastEvent)
    { Report=report;State=state;Ended=ended;Segment=segment;EventCount=count;LastEventSeconds=lastEvent; }
}

// TBH Combat Tracker v1 (docs/eventlog.md). Import complete lines only.
// Timing follows the shared encounter clock used by the single-segment CSV.
internal sealed class HeroDamageLog
{
    private readonly Dictionary<int,int> units=new Dictionary<int,int>();
    private readonly Dictionary<int,double> damageByHero=new Dictionary<int,double>();
    private readonly Dictionary<int,double> pending=new Dictionary<int,double>();
    private bool unassigned;
    private HeroDpsReport latest;
    private double start,last=-1,priorTime=-1,cut=double.NegativeInfinity,idle=8;
    private bool byStage=true,cutByStart,ended;
    private bool? stageFlag;
    private string stageName;
    private int segment=1;
    private long events;

    internal static HeroDpsReport Load(string file)
    {
        var parser=Read(file);
        if(parser.latest==null) throw Bad("尚无可归属且时长有效的已结束战斗段。");
        return parser.latest;
    }

    internal static HeroDpsLiveFrame LoadLive(string file)
    {
        var parser=Read(file);
        var report=parser.ended ? null : parser.SegmentReport("实时战斗");
        string state=parser.ended ? "本次战斗日志已结束" : report!=null ? "截至最新战斗记录" :
            parser.events==0 ? "等待记录器写入战斗事件" : "等待本段可归属的英雄伤害与有效时长";
        return new HeroDpsLiveFrame(report,state,parser.ended,parser.segment,parser.events,parser.priorTime);
    }

    private static HeroDamageLog Read(string file)
    {
        using(var raw=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var zip=new GZipStream(raw,CompressionMode.Decompress))
        {
            var parser=new HeroDamageLog();
            bool header=false;
            foreach(var line in Lines(zip))
            {
                if(!header) {
                    if(line!="#TBHLOG|1" && line!="\uFEFF#TBHLOG|1") throw Bad("不是支持的 TBHLOG v1 战斗日志。");
                    header=true;
                } else parser.ReadLine(line);
            }
            return parser;
        }
    }

    private static IEnumerable<string> Lines(Stream input)
    {
        // Inflating an open gzip can stop partway through a multibyte character.
        // Decode after LF so a half-written final name never invalidates earlier events.
        var buffer=new byte[16384];
        var utf8=new UTF8Encoding(false,true);
        using(var line=new MemoryStream()) {
            long bytes=0;int count;
            while((count=input.Read(buffer,0,buffer.Length))>0) {
                bytes+=count;
                if(bytes>128L*1024*1024) throw Bad("日志解压后超过支持的大小。");
                for(int offset=0;offset<count;) {
                    int lf=Array.IndexOf(buffer,(byte)'\n',offset,count-offset);
                    int end=lf<0 ? count : lf;
                    if(line.Length+end-offset>32768) throw Bad("日志单行过长。");
                    line.Write(buffer,offset,end-offset);
                    if(lf<0) break;
                    yield return utf8.GetString(line.GetBuffer(),0,(int)line.Length).TrimEnd('\r');
                    line.SetLength(0);
                    offset=lf+1;
                }
            }
        }
        // A writer may still own the file. Never consume a partial last event.
    }

    private void ReadLine(string line)
    {
        if(line.Length==0) return;
        if(ended) throw Bad("结束标记后仍有日志内容。");
        if(line.StartsWith("#END|events=",StringComparison.Ordinal)) {
            long declared;
            if(!long.TryParse(line.Substring(12),NumberStyles.None,CultureInfo.InvariantCulture,out declared) || declared!=events)
                throw Bad("日志记录数与结束标记不一致。");
            CloseSegment();ended=true;return;
        }
        if(line[0]=='#') {
            if(line.StartsWith("#TBHLOG",StringComparison.Ordinal) || line.StartsWith("#END",StringComparison.Ordinal) ||
                line.IndexOf("丢弃了",StringComparison.Ordinal)>=0) throw Bad("日志有缺失或重复标记。");
            return;
        }
        string[] f=line.Split('|');
        if(f.Length<2) throw Bad("缺少事件类型。");
        double t=Number(f[0]);
        if(t<priorTime) throw Bad("日志时间倒退。");
        priorTime=t;events++;
        switch(f[1]) {
            case "D": case "T": case "H":
                if(f.Length<(f[1]=="H"?9:10)) throw Bad("战斗事件字段不完整。");
                int actor=Int(f[2]);Int(f[3]);double amount=Number(f[4]);
                if(amount==0) break;
                if(!byStage && idle>0) {
                    if(last<0) start=t;
                    else if(t-last>=idle) Roll(t);
                }
                last=t;
                if(f[1]=="D") RecordDamage(actor,amount);
                break;
            case "U":
                if(f.Length<7) throw Bad("单位定义不完整。");
                Define(Int(f[2]),f[3],Int(f[4]),f[5]);
                break;
            case "R": Roll(t);break;
            case "C":
                if(f.Length<4) throw Bad("切段设置不完整。");
                if(f[2]=="segmentByStage") byStage=Flag(f[3]);
                else if(f[2]=="idleSeconds") idle=Number(f[3]);
                break;
            case "S":
                if(f.Length<4) throw Bad("关卡信号不完整。");
                if(f[2]=="name") {
                    string next=f[3];
                    if(next.Length==0 || next==stageName || next.Contains("{0}") || next.Contains("{1}")) break;
                    bool changed=stageName!=null;stageName=next;
                    if(changed && byStage) StageBoundary(t,false);
                } else if(f[2]=="start") {
                    bool next=Flag(f[3]);
                    if(stageFlag==false && next && byStage) StageBoundary(t,true);
                    stageFlag=next;
                }
                break;
        }
    }

    private void Define(int id,string kind,int job,string key)
    {
        int hero=0;
        if(id!=0 && kind=="H") {
            if(job>=1 && job<=6) hero=job*100+1;
            for(int k=101;k<=601;k+=100) {
                if(key!="Hero_"+k.ToString(CultureInfo.InvariantCulture)) continue;
                if(hero!=0 && hero!=k) throw Bad("英雄职业和稳定编号不一致。");
                hero=k;break;
            }
        }
        if(id!=0 && kind=="H" && hero==0) hero=-1; // Wait for its class to resolve.
        units[id]=hero;
        double unresolved;
        if(hero>=0 && pending.TryGetValue(id,out unresolved)) {
            if(hero>0) Add(damageByHero,hero,unresolved);
            else unassigned=true;
            pending.Remove(id);
        }
    }

    private void RecordDamage(int actor,double amount)
    {
        int hero;
        if(actor==0) unassigned=true;
        else if(!units.TryGetValue(actor,out hero) || hero<0) Add(pending,actor,amount);
        else if(hero==0) unassigned=true;
        else Add(damageByHero,hero,amount);
    }

    private void StageBoundary(double t,bool fromFlag)
    {
        double since=t-cut;
        if((!fromFlag && cutByStart && since<4) || since<1.5) return;
        cut=t;cutByStart=fromFlag;
        if(last>=0) Roll(t);else start=t;
    }

    private void Roll(double t)
    {
        CloseSegment();
        damageByHero.Clear();pending.Clear();unassigned=false;
        segment++;start=t;last=-1;
    }

    private void CloseSegment()
    {
        var report=SegmentReport("战斗日志");
        if(report!=null) latest=report;
    }

    private HeroDpsReport SegmentReport(string source)
    {
        double seconds=last-start;
        // The tracker floors tiny durations for display. They are insufficient for a rate.
        if(seconds<0.05 || damageByHero.Count==0) return null;
        return new HeroDpsReport(seconds,damageByHero,source+" #"+segment+(unassigned || pending.Count>0?" · 仅已归属伤害":""));
    }

    private static void Add(Dictionary<int,double> totals,int key,double amount)
    {
        double prior;totals.TryGetValue(key,out prior);
        double sum=prior+amount;
        if(double.IsInfinity(sum)) throw Bad("伤害累计超出范围。");
        totals[key]=sum;
    }
    private static int Int(string text)
    {
        int n;
        if(!int.TryParse(text,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out n)) throw Bad("单位编号或职业无效。");
        return n;
    }
    private static bool Flag(string text)
    {
        if(text=="0") return false;
        if(text=="1") return true;
        throw Bad("日志开关值无效。");
    }
    private static double Number(string text)
    {
        double n;
        if(!double.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out n) || !(n>=0) || double.IsInfinity(n)) throw Bad("日志时间或数值无效。");
        return n;
    }
    private static InvalidDataException Bad(string message) { return new InvalidDataException(message); }
}
