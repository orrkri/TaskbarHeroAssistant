using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

internal sealed class AnalyticsHeroView
{
    public int HeroKey { get; private set; }
    public string Name { get; private set; }
    public int Level { get; private set; }
    public bool Active { get; private set; }
    public bool Unlocked { get; private set; }
    public double Experience { get; private set; }
    public double? ExperiencePerHour { get; private set; }
    public double? MinutesToLevel { get; private set; }
    public int? UnusedSkillPoints { get; private set; }
    internal AnalyticsHeroView(int key,string name,int level,bool active,bool unlocked,double experience,double? rate,double? minutes,int? points)
    { HeroKey=key;Name=name;Level=level;Active=active;Unlocked=unlocked;Experience=experience;ExperiencePerHour=rate;MinutesToLevel=minutes;UnusedSkillPoints=points; }
}

internal sealed class AnalyticsStageView
{
    public int StageKey { get; private set; }
    public string Name { get; private set; }
    public string Team { get; private set; }
    public ReadOnlyCollection<int> TeamKeys { get; private set; }
    public double EffectiveSeconds { get; private set; }
    public int SampleCount { get; private set; }
    public double? ExperiencePerHour { get; private set; }
    internal AnalyticsStageView(int key,string name,string team,double seconds,int samples,double? rate)
        : this(key,name,team,seconds,samples,rate,null) {}
    internal AnalyticsStageView(int key,string name,string team,double seconds,int samples,double? rate,IEnumerable<int> teamKeys)
    { TeamKeys=new List<int>(teamKeys??new int[0]).AsReadOnly();StageKey=key;Name=name;Team=team;EffectiveSeconds=seconds;SampleCount=samples;ExperiencePerHour=rate; }
}

internal sealed class AnalyticsEquipmentView
{
    public string HeroName { get; private set; }
    public string SlotName { get; private set; }
    public int ItemKey { get; private set; }
    public string ItemName { get; private set; }
    public string Grade { get; private set; }
    public int? Level { get; private set; }
    internal AnalyticsEquipmentView(string hero,string slot,int key,string name,string grade,int? level)
    { HeroName=hero;SlotName=slot;ItemKey=key;ItemName=name;Grade=grade;Level=level; }
}

internal sealed class AnalyticsView
{
    public string State { get; private set; }
    public DateTime? UpdatedUtc { get; private set; }
    public string CurrentStage { get; private set; }
    public int CurrentStageKey { get; private set; }
    public string GameVersion { get; private set; }
    public double ObservedSeconds { get; private set; }
    public double? Gold { get; private set; }
    public double? NetGoldChange { get; private set; }
    public double? NetGoldPerHour { get; private set; }
    public bool InventoryKnown { get; private set; }
    public int InventoryUsed { get; private set; }
    public int InventoryUnlocked { get; private set; }
    public int InventoryTotalSlots { get; private set; }
    public ReadOnlyCollection<AnalyticsHeroView> Heroes { get; private set; }
    public ReadOnlyCollection<AnalyticsStageView> Stages { get; private set; }
    public ReadOnlyCollection<AnalyticsEquipmentView> Equipment { get; private set; }
    internal AnalyticsView(string state,DateTime? updated,int stage,string stageName,string version,double seconds,double? gold,double? netGold,
        bool inventoryKnown,int used,int unlocked,int total,IEnumerable<AnalyticsHeroView> heroes,IEnumerable<AnalyticsStageView> stages,IEnumerable<AnalyticsEquipmentView> equipment,double? observedGoldSeconds=null)
    {
        WaveDps=WaveDpsView.Empty;State=state;UpdatedUtc=updated;CurrentStageKey=stage;CurrentStage=stageName;GameVersion=version;
        ObservedSeconds=seconds;Gold=gold;NetGoldChange=netGold;
        double goldSeconds=observedGoldSeconds??seconds;
        NetGoldPerHour=goldSeconds>=60 && netGold.HasValue ? netGold.Value/goldSeconds*3600 : (double?)null;
        InventoryKnown=inventoryKnown;InventoryUsed=used;InventoryUnlocked=unlocked;InventoryTotalSlots=total;
        Heroes=new List<AnalyticsHeroView>(heroes??new AnalyticsHeroView[0]).AsReadOnly();
        Stages=new List<AnalyticsStageView>(stages??new AnalyticsStageView[0]).AsReadOnly();
        Equipment=new List<AnalyticsEquipmentView>(equipment??new AnalyticsEquipmentView[0]).AsReadOnly();
    }
    public WaveDpsView WaveDps { get; private set; }
    public bool SummaryReport { get; private set; }
    internal AnalyticsView WithSamplingSource(WaveDpsView dps,bool report)
    { WaveDps=dps??WaveDpsView.Empty;SummaryReport=report;return this; }
    internal static AnalyticsView Empty(string state)
    { return new AnalyticsView(state,null,0,"未知","未知",0,null,null,false,0,0,0,null,null,null); }
    internal AnalyticsView WithState(string state)
    { var copy=(AnalyticsView)MemberwiseClone();copy.State=state;return copy; }
}
