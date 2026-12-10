using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Microsoft.VisualBasic.FileIO;

internal sealed class HeroDpsReportRow
{
    internal readonly int HeroKey;
    internal readonly double Damage;
    internal HeroDpsReportRow(int heroKey,double damage){ HeroKey=heroKey;Damage=damage; }
}

// TBH Combat Tracker single-encounter export. Use the encounter's elapsed time
// for every hero. The exported "dps" column uses the hero's own active time.
internal sealed class HeroDpsReport
{
    internal readonly double Seconds;
    internal readonly string Source;
    internal readonly IReadOnlyList<HeroDpsReportRow> Rows;
    internal HeroDpsReport(double seconds,IDictionary<int,double> damage,string source)
    {
        if(!(seconds>0) || double.IsInfinity(seconds) || damage==null || damage.Count==0 ||
            damage.Any(p=>p.Key<=0 || !(p.Value>=0) || double.IsInfinity(p.Value/seconds)))
            throw new InvalidDataException("这场战斗缺少有效的英雄伤害或战斗时长。");
        Seconds=seconds;Source=source;
        Rows=new ReadOnlyCollection<HeroDpsReportRow>(damage.OrderBy(p=>p.Key).Select(p=>new HeroDpsReportRow(p.Key,p.Value)).ToList());
    }
    private static double Number(string text)
    {
        double value;
        if(!double.TryParse(text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value) ||
            !(value>=0) || double.IsInfinity(value)) throw new InvalidDataException("战报中的伤害或时长无效。");
        return value;
    }
    internal static HeroDpsReport Load(string path)
    {
        if(path.EndsWith(".tbhlog.gz",StringComparison.OrdinalIgnoreCase)) return HeroDamageLog.Load(path);
        if(path.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)) return WarmBedRunReport.Load(path);
        using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
            if(input.Length>16*1024*1024) throw new InvalidDataException("单场 CSV 超过 16 MB。");
            using(var reader=new StreamReader(input,new UTF8Encoding(false,true),true)) {
                const string marker=", duration_seconds: ";
                string first=reader.ReadLine()??"";
                int split=first.LastIndexOf(marker,StringComparison.Ordinal);
                if(!first.StartsWith("# segment: ",StringComparison.Ordinal) || split<0)
                    throw new InvalidDataException("请选择 TBH Combat Tracker 导出的单场战报 CSV。");
                double seconds=Number(first.Substring(split+marker.Length));
                using(var csv=new TextFieldParser(reader)) {
                    csv.SetDelimiters(",");csv.HasFieldsEnclosedInQuotes=true;
                    string[] header=csv.ReadFields()??new string[0];
                    string[] required={"direction","class_type","instance_id","total"};
                    if(required.Any(name=>header.Count(s=>s==name)!=1)) throw new InvalidDataException("缺少英雄输出汇总表头。");
                    int direction=Array.IndexOf(header,"direction"),type=Array.IndexOf(header,"class_type"),
                        instance=Array.IndexOf(header,"instance_id"),total=Array.IndexOf(header,"total");
                    var damage=new Dictionary<int,double>();var ids=new HashSet<long>();
                    bool unattributed=false;
                    while(!csv.EndOfData) {
                        string[] row=csv.ReadFields();
                        if(row==null || row.Length==0 || row[0].StartsWith("#",StringComparison.Ordinal)) break;
                        if(row.Length!=header.Length) throw new InvalidDataException("战报汇总行不完整。");
                        if(row[direction]!="outgoing") {
                            if(row[direction]=="incoming" || row[direction]=="healing") continue;
                            throw new InvalidDataException("战报的伤害方向无效。");
                        }
                        int job;long id;
                        if(!int.TryParse(row[type],NumberStyles.Integer,CultureInfo.InvariantCulture,out job) ||
                            !long.TryParse(row[instance],NumberStyles.Integer,CultureInfo.InvariantCulture,out id))
                            throw new InvalidDataException("英雄标识无效。");
                        double amount=Number(row[total]);
                        if(job<1 || job>6) {if(amount>0) unattributed=true;continue;}
                        if(!ids.Add(id)) throw new InvalidDataException("战报包含重复的英雄实例。");
                        int key=job*100+1;double prior;damage.TryGetValue(key,out prior);
                        damage[key]=prior+amount;
                    }
                    return new HeroDpsReport(seconds,damage,unattributed ? "战报 CSV · 仅已归属伤害" : "战报 CSV");
                }
            }
        }
    }
}
