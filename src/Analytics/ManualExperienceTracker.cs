using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;

internal sealed class ManualExperienceResult
{
    public string State { get; private set; }
    public double? ExperiencePerHour { get; private set; }
    public double? MinutesToLevel { get; private set; }
    internal ManualExperienceResult(string state,double? rate=null,double? minutes=null)
    { State=state;ExperiencePerHour=rate;MinutesToLevel=minutes; }
}

// Two visible experience readings, timed and compared separately for each hero.
internal sealed class ManualExperienceTracker
{
    private sealed class Sample
    {
        internal int Level;
        internal double Experience;
        internal DateTime Timestamp;
    }
    private readonly Dictionary<string,Sample> samples=new Dictionary<string,Sample>(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int,double> curve=new Dictionary<int,double>();

    internal ManualExperienceTracker(string baseDirectory)
    {
        string path=Path.Combine(baseDirectory,"assets","analytics-current.json");
        try {
            var json=new JavaScriptSerializer { MaxJsonLength=64*1024*1024 };
            var root=json.DeserializeObject(File.ReadAllText(path)) as Dictionary<string,object>;
            object table;
            if(root==null || !root.TryGetValue("level_curve",out table)) return;
            var entries=table as Dictionary<string,object>;
            if(entries==null) return;
            foreach(var entry in entries) {
                int level;double experience;
                if(int.TryParse(entry.Key,NumberStyles.None,CultureInfo.InvariantCulture,out level) && level>0 &&
                   double.TryParse(Convert.ToString(entry.Value,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out experience) &&
                   experience>0 && !double.IsInfinity(experience))
                    curve[level]=experience;
            }
        } catch(IOException) {} catch(UnauthorizedAccessException) {} catch(ArgumentException) {} catch(InvalidOperationException) {}
        // Same-level differences remain usable without the game's level table.
    }

    internal ManualExperienceResult Record(string hero,int level,double currentXp,DateTime utcNow)
    {
        if(string.IsNullOrWhiteSpace(hero) || level<1 || currentXp<0 || double.IsInfinity(currentXp) || double.IsNaN(currentXp))
            return new ManualExperienceResult("请输入英雄、有效等级和当前经验。");
        double required;
        bool requirementKnown=curve.TryGetValue(level,out required);
        if(requirementKnown && currentXp>required)
            return new ManualExperienceResult("当前经验超过该级的升级需求，请核对等级和经验。");
        hero=hero.Trim();
        Sample last;
        var next=new Sample {Level=level,Experience=currentXp,Timestamp=utcNow};
        if(!samples.TryGetValue(hero,out last)) {
            samples[hero]=next;
            return new ManualExperienceResult("已记录起点。下次记录同一英雄即可计算经验速度。");
        }
        double seconds=(utcNow-last.Timestamp).TotalSeconds;
        if(seconds<1) return new ManualExperienceResult("两次记录至少间隔一秒。");
        if(level<last.Level || (level==last.Level && currentXp<last.Experience)) {
            samples[hero]=next;
            return new ManualExperienceResult("等级或经验回退，已按这次读数重新计时。");
        }
        double gained=currentXp-last.Experience;
        for(int crossed=last.Level;crossed<level;crossed++) {
            double cost;
            if(!curve.TryGetValue(crossed,out cost)) {
                samples[hero]=next;
                return new ManualExperienceResult("缺少跨级经验表，已按新等级重新计时。");
            }
            gained+=cost;
        }
        double rate=gained/seconds*3600;
        if(double.IsInfinity(rate) || double.IsNaN(rate))
            return new ManualExperienceResult("经验超出可计算范围，请核对读数。");
        samples[hero]=next;
        double? eta=rate>0 && requirementKnown ? (required-currentXp)/rate*60 : (double?)null;
        if(eta.HasValue && double.IsInfinity(eta.Value)) eta=null;
        return new ManualExperienceResult("按该英雄最近两次记录计算。",rate,eta);
    }
}
