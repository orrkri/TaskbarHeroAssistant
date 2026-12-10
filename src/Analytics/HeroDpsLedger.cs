using System;
using System.Collections.Generic;
using System.Linq;

internal sealed class HeroDpsReading
{
    internal readonly double Dps, Seconds;
    internal readonly int Samples;
    internal HeroDpsReading(double damage,double seconds,int samples)
    { Dps=damage/seconds; Seconds=seconds; Samples=samples; }
}

internal sealed class HeroDpsLedger
{
    private sealed class Fight
    {
        internal double Seconds;
        internal Dictionary<int,double> Damage;
    }
    private readonly List<Fight> fights=new List<Fight>();
    private Fight Last { get { return fights.Count==0 ? null : fights[fights.Count-1]; } }
    internal double? LastSeconds { get { return Last==null ? (double?)null : Last.Seconds; } }
    internal IDictionary<int,double> LastDamage { get { return Last==null ? new Dictionary<int,double>() : new Dictionary<int,double>(Last.Damage); } }
    internal void Record(double seconds,IDictionary<int,double> damage,bool replaceLast)
    {
        if(!(seconds>0) || double.IsInfinity(seconds)) throw new ArgumentOutOfRangeException("seconds");
        if(damage==null || damage.Count==0) throw new ArgumentException("请填写至少一名英雄的实战伤害。");
        var copy=new Dictionary<int,double>(damage);
        if(copy.Any(p=>p.Key<=0 || !(p.Value>=0) || double.IsInfinity(p.Value) || double.IsInfinity(p.Value/seconds)))
            throw new ArgumentException("英雄或伤害数值无效。");
        var fight=new Fight{Seconds=seconds,Damage=copy};
        if(!replaceLast) fights.Add(fight);
        else if(Last!=null) fights[fights.Count-1]=fight;
        else throw new InvalidOperationException("尚无可修正的上一场记录。");
    }
    internal HeroDpsReading Get(int heroKey)
    {
        int count=0;double damage=0,seconds=0;
        foreach(var fight in fights) {
            double value;
            if(!fight.Damage.TryGetValue(heroKey,out value)) continue;
            seconds+=fight.Seconds;damage+=value;count++;
        }
        return count==0 ? null : new HeroDpsReading(damage,seconds,count);
    }
}
