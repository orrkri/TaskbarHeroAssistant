using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal interface IAnalyticsSource : IDisposable
{
    DateTime? SaveModifiedUtc { get; }
    string ReadCatalog();
    Task<string> SnapshotAsync(CancellationToken token);
    Task<string> DiffAsync(string request,CancellationToken token);
}

// Snapshot/diff data stays in memory. This service never writes a save or raw
// decrypted JSON and has no dependency on the gameplay worker or its input lease.
internal sealed class AnalyticsService : IDisposable
{
    private readonly IAnalyticsSource source;
    private readonly Func<DateTime> utcNow;
    private readonly int timeoutMs;
    private readonly CancellationTokenSource lifetime=new CancellationTokenSource();
    private readonly JavaScriptSerializer json=new JavaScriptSerializer { MaxJsonLength=64*1024*1024,RecursionLimit=128 };
    private readonly Dictionary<int,Totals> heroTotals=new Dictionary<int,Totals>();
    private readonly Dictionary<string,StageTotals> stageTotals=new Dictionary<string,StageTotals>();
    private volatile AnalyticsView view=AnalyticsView.Empty("采样中：等待本机存档更新");
    private int refreshing,disposed;
    private DateTime? lastModified;
    private Frame previous;
    private Dictionary<string,object> catalog=new Dictionary<string,object>();
    private string catalogText;
    private double observedSeconds,netGold,goldSeconds;
    // Typical saves are three minutes apart. An extended gap with little game-clock
    // movement cannot be assigned to the current map or team.
    private const int UnobservedGapSeconds=600;
    private WaveDpsTracker waveDps=new WaveDpsTracker();
    public AnalyticsView View { get { return view; } }

    internal AnalyticsService(string baseDirectory) : this(new LocalAnalyticsSource(baseDirectory),() => DateTime.UtcNow,8000) { }
    internal AnalyticsService(IAnalyticsSource source,Func<DateTime> utcNow,int timeoutMs=8000)
    {
        if(source==null) throw new ArgumentNullException("source");
        if(utcNow==null) throw new ArgumentNullException("utcNow");
        this.source=source;this.utcNow=utcNow;this.timeoutMs=timeoutMs;
    }
    public Task RefreshAsync()
    {
        if(Volatile.Read(ref disposed)!=0 || Interlocked.CompareExchange(ref refreshing,1,0)!=0) return Task.FromResult(0);
        return Task.Run(async delegate {
            try {
                using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token)) {
                    deadline.CancelAfter(timeoutMs);
                    await RefreshCoreAsync(deadline.Token).ConfigureAwait(false);
                }
            } catch(OperationCanceledException) {
                if(Volatile.Read(ref disposed)==0) view=view.WithState("读取超时，将在下次刷新重试");
            } catch(AnalyticsAvailabilityException error) {
                if(Volatile.Read(ref disposed)==0) view=view.WithState(error.Message);
            } catch(Exception) {
                // Neither stderr nor arbitrary exception text is suitable for UI:
                // it may include a local path, request JSON, or a credential.
                if(Volatile.Read(ref disposed)==0) view=view.WithState("分析暂不可用，将在下次刷新重试");
            } finally { Interlocked.Exchange(ref refreshing,0); }
        });
    }

    private async Task RefreshCoreAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        DateTime? modified=source.SaveModifiedUtc;
        if(!modified.HasValue) { view=view.WithState("未找到本机游戏存档，等待游戏保存");return; }
        if(lastModified==modified) {
            if(view.UpdatedUtc.HasValue && (utcNow()-view.UpdatedUtc.Value).TotalSeconds>UnobservedGapSeconds &&
                view.State!="等待存档更新；速率截至上次存档")
                view=view.WithState("等待存档更新；速率截至上次存档");
            return;
        }
        string currentCatalog=source.ReadCatalog()??"{}";
        var nextCatalog=AsObject(json.DeserializeObject(currentCatalog));
        string output=await source.SnapshotAsync(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var envelope=AsObject(json.DeserializeObject(output));
        var raw=AsObject(Value(envelope,"snapshot"));
        if(raw.Count==0 || AsObject(Value(raw,"commonSaveData")).Count==0) throw new InvalidDataException("Missing mapped snapshot");
        Frame current=ReadFrame(raw,ParseTime(Value(envelope,"file_modified_at"))??modified.Value);
        bool reset=previous==null || catalogText!=currentCatalog || current.PlayTime<previous.PlayTime || current.Modified<previous.Modified;
        bool unobserved=!reset && (current.Modified-previous.Modified).TotalSeconds-
            (current.PlayTime-previous.PlayTime)>UnobservedGapSeconds;
        Dictionary<string,object> delta=null;
        if(!reset && !unobserved) {
            string request=json.Serialize(new Dictionary<string,object> {
                {"before",previous.DiffSnapshot},{"after",current.DiffSnapshot},{"level_curve",AsObject(Value(nextCatalog,"level_curve"))}
            });
            delta=AsObject(json.DeserializeObject(await source.DiffAsync(request,token).ConfigureAwait(false)));
        }
        token.ThrowIfCancellationRequested();
        catalog=nextCatalog;catalogText=currentCatalog;
        if(reset) {
            heroTotals.Clear();stageTotals.Clear();observedSeconds=0;netGold=0;goldSeconds=0;
            waveDps=new WaveDpsTracker();
        } else if(unobserved) {
            heroTotals.Clear();
            waveDps=new WaveDpsTracker();
        } else {
            double seconds=Math.Max(Number(Value(delta,"duration_seconds")),Math.Max(0,(current.Modified-previous.Modified).TotalSeconds));
            if(seconds>0) Accumulate(previous,current,delta,seconds);
            else if(previous.Stage!=current.Stage || !previous.Active.SequenceEqual(current.Active)) heroTotals.Clear();
        }
        previous=current;lastModified=modified;
        var common=AsObject(Value(raw,"commonSaveData"));
        var dps=waveDps.Observe(Text(Value(catalog,"game_version"),"未知"),current.Stage,current.Active,
            Value(common,"currentStageWave")==null ? (int?)null : Integer(Value(common,"currentStageWave")),
            Value(common,"playTime")==null ? (double?)null : current.PlayTime,current.Modified);
        view=BuildView(current,raw).WithSamplingSource(dps,Boolean(Value(envelope,"summary_report")));
    }

    private void Accumulate(Frame before,Frame after,Dictionary<string,object> diff,double seconds)
    {
        observedSeconds+=seconds;
        if(before.Gold.HasValue && after.Gold.HasValue) { netGold+=after.Gold.Value-before.Gold.Value;goldSeconds+=seconds; }
        if(before.Stage!=after.Stage || !before.Active.SequenceEqual(after.Active)) {
            heroTotals.Clear();
            return;
        }
        var gained=new Dictionary<int,double>();
        foreach(var entry in Objects(Value(diff,"heroes"))) {
            int key=Integer(Value(entry,"hero_key"));
            if(!after.Active.Contains(key)) continue;
            object xp=Value(entry,"xp_gained");
            if(!Boolean(Value(entry,"known")) || xp==null) { heroTotals.Remove(key);continue; }
            double value=Number(xp);
            if(value<0 || double.IsNaN(value) || double.IsInfinity(value)) throw new InvalidDataException("Invalid delta");
            Totals totals;
            if(!heroTotals.TryGetValue(key,out totals)) heroTotals[key]=totals=new Totals();
            totals.Seconds+=seconds;totals.Xp+=value;totals.Samples++;
            gained[key]=value;
        }
        if(after.Stage<=0 || after.Active.Length==0) return;
        if(after.Active.Any(key => !gained.ContainsKey(key))) return;
        string cohort=after.Stage+"|"+string.Join(",",after.Active);
        StageTotals stage;
        if(!stageTotals.TryGetValue(cohort,out stage)) stageTotals[cohort]=stage=new StageTotals { Key=after.Stage,Team=(int[])after.Active.Clone() };
        stage.Seconds+=seconds;stage.Xp+=after.Active.Sum(key => gained[key]);stage.Samples++;
    }

    private AnalyticsView BuildView(Frame current,Dictionary<string,object> raw)
    {
        var heroes=new List<AnalyticsHeroView>();
        foreach(var h in current.Heroes.OrderByDescending(h => current.Active.Contains(Integer(Value(h,"heroKey")))).ThenBy(h => Integer(Value(h,"heroKey")))) {
            int key=Integer(Value(h,"heroKey")),level=Integer(Value(h,"HeroLevel"));
            double xp=Number(Value(h,"HeroExp"));
            Totals total;heroTotals.TryGetValue(key,out total);
            bool unlocked=Boolean(Value(h,"IsUnLock")) || current.Active.Contains(key);
            double? rate=current.Active.Contains(key) ? Rate(total,1) : null,minutes=null;
            double required=Number(Value(AsObject(Value(catalog,"level_curve")),level.ToString(CultureInfo.InvariantCulture)));
            if(rate>0 && required>0 && required>=xp) minutes=(required-xp)/rate.Value*60;
            int? points=Value(h,"AbilityPoint")==null ? (int?)null : Math.Max(0,Integer(Value(h,"AbilityPoint")));
            heroes.Add(new AnalyticsHeroView(key,HeroName(key),level,current.Active.Contains(key),unlocked,xp,rate,minutes,points));
        }
        var stages=stageTotals.Values.OrderBy(s => s.Key).ThenBy(s => string.Join(",",s.Team)).Select(s =>
            new AnalyticsStageView(s.Key,StageName(s.Key),string.Join("、",s.Team.Select(HeroName)),s.Seconds,s.Samples,Rate(s,s.Team.Length),s.Team)).ToList();
        var items=new Dictionary<long,int>();
        foreach(var item in Objects(Value(raw,"itemSaveDatas"))) {
            long uid=Long(Value(item,"UniqueId"));if(uid!=0) items[uid]=Integer(Value(item,"ItemKey"));
        }
        var equipment=new List<AnalyticsEquipmentView>();
        foreach(var hero in current.Heroes) {
            int key=Integer(Value(hero,"heroKey")),slot=0;
            foreach(object uidValue in Values(Value(hero,"equippedItemIds"))) {
                long uid=Long(uidValue);int itemKey=0;
                if(uid!=0) items.TryGetValue(uid,out itemKey);
                var metadata=AsObject(Value(AsObject(Value(catalog,"items")),itemKey.ToString(CultureInfo.InvariantCulture)));
                string name=uid==0 ? "空" : Text(Value(metadata,"name"),itemKey>0 ? "物品 "+itemKey : "未解析物品");
                int? level=Value(metadata,"level")==null ? (int?)null : Integer(Value(metadata,"level"));
                equipment.Add(new AnalyticsEquipmentView(HeroName(key),"槽位 "+(++slot),itemKey,name,Text(Value(metadata,"grade"),"未知"),level));
            }
        }
        object rawSlots=Value(raw,"inventorySaveDatas");
        var slots=Objects(rawSlots).ToList();
        int used=slots.Count(s => Long(Value(s,"ItemUniqueId"))!=0);
        int unlockedSlots=slots.Count(s => Boolean(Value(s,"IsUnlock")) || Boolean(Value(s,"IsUnlockedByRune")));
        bool sampled=heroes.Any(h => h.ExperiencePerHour.HasValue);
        return new AnalyticsView(sampled ? "已更新：经验为实际观察速率，金币为净变化" : "采样中：至少需要两个区间和60秒",current.Modified,current.Stage,StageName(current.Stage),
            Text(Value(catalog,"game_version"),"未知"),observedSeconds,current.Gold,current.Gold.HasValue && goldSeconds>0 ? netGold : (double?)null,
            rawSlots!=null,used,unlockedSlots,slots.Count,heroes,stages,equipment,goldSeconds);
    }

    private string HeroName(int key) { return Text(Value(AsObject(Value(catalog,"hero_names")),key.ToString(CultureInfo.InvariantCulture)),"英雄 "+key); }
    private string StageName(int key) { return Text(Value(AsObject(Value(AsObject(Value(catalog,"stages")),key.ToString(CultureInfo.InvariantCulture))),"name"),"地图 "+key); }
    private static double? Rate(Totals totals,int count) { return totals!=null && totals.Samples>=2 && totals.Seconds>=60 && count>0 ? totals.Xp/totals.Seconds/count*3600 : (double?)null; }
    private static Frame ReadFrame(Dictionary<string,object> raw,DateTime modified)
    {
        var common=AsObject(Value(raw,"commonSaveData"));
        var active=Values(Value(common,"arrangedHeroKey")).Select(Integer).Where(x => x>0).Distinct().OrderBy(x => x).ToArray();
        var heroes=Objects(Value(raw,"heroSaveDatas")).Where(h => Integer(Value(h,"heroKey"))>0 && Integer(Value(h,"HeroLevel"))>=0).ToList();
        var balances=Objects(Value(raw,"currenySaveDatas")).Where(c=>Integer(Value(c,"Key"))==100001 && Value(c,"Quantity")!=null).ToArray();
        double? gold=balances.Length>0 ? balances.Sum(c=>Number(Value(c,"Quantity"))) : (double?)null;
        double playTime=Number(Value(common,"playTime"));
        return new Frame { Stage=Integer(Value(common,"currentStageKey")),PlayTime=playTime,Gold=gold,Modified=modified,Active=active,Heroes=heroes,
            DiffSnapshot=new Dictionary<string,object> { {"commonSaveData",new Dictionary<string,object>{{"playTime",playTime}}},{"heroSaveDatas",heroes.Where(h => Integer(Value(h,"HeroLevel"))>0).Select(h => new Dictionary<string,object>{{"heroKey",Integer(Value(h,"heroKey"))},{"HeroLevel",Integer(Value(h,"HeroLevel"))},{"HeroExp",Number(Value(h,"HeroExp"))}}).ToArray()} } };
    }
    private sealed class Frame { internal int Stage;internal double PlayTime;internal double? Gold;internal DateTime Modified;internal int[] Active;internal List<Dictionary<string,object>> Heroes;internal Dictionary<string,object> DiffSnapshot; }
    private class Totals { internal double Seconds,Xp;internal int Samples; }
    private sealed class StageTotals : Totals { internal int Key;internal int[] Team; }
    private static Dictionary<string,object> AsObject(object value) { return value as Dictionary<string,object>??new Dictionary<string,object>(); }
    private static object Value(Dictionary<string,object> value,string key) { object result;return value.TryGetValue(key,out result) ? result : null; }
    private static IEnumerable<object> Values(object value) { var list=value as IEnumerable;return list==null || value is string ? Enumerable.Empty<object>() : list.Cast<object>(); }
    private static IEnumerable<Dictionary<string,object>> Objects(object value) { return Values(value).Select(AsObject); }
    private static string Text(object value,string fallback) { string text=Convert.ToString(value,CultureInfo.InvariantCulture);return string.IsNullOrWhiteSpace(text) ? fallback : text; }
    private static double Number(object value) { double n;return double.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out n) && !double.IsNaN(n) && !double.IsInfinity(n) ? n : 0; }
    private static int Integer(object value) { return checked((int)Number(value)); }
    private static long Long(object value) { long n;return long.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.Integer,CultureInfo.InvariantCulture,out n) ? n : 0; }
    private static bool Boolean(object value) { return value is bool && (bool)value; }
    private static DateTime? ParseTime(object value) { DateTime date;return DateTime.TryParse(Convert.ToString(value),CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out date) ? date.ToUniversalTime() : (DateTime?)null; }
    public void Dispose()
    {
        if(Interlocked.Exchange(ref disposed,1)!=0) return;
        lifetime.Cancel();source.Dispose();
        // Refresh owns the token until its finally runs; do not dispose the CTS
        // under an in-flight registration.
    }
}

internal sealed class AnalyticsAvailabilityException : Exception
{
    internal AnalyticsAvailabilityException(string message) : base(message) { }
}

internal sealed partial class LocalAnalyticsSource : IAnalyticsSource
{
    private readonly string executable,savePath,keyPath,catalogPath;
    private readonly object sync=new object();
    private Process active;
    private bool disposed;
    internal LocalAnalyticsSource(string baseDirectory)
    {
        executable=Path.Combine(baseDirectory,"integrations","TBH-Optimizer-core","bin","tbh-core.exe");
        catalogPath=Path.Combine(baseDirectory,"assets","analytics-current.json");
        savePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"AppData","LocalLow","TesseractStudio","TaskbarHero","SaveFile_Live.es3");
        keyPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TaskbarHeroAssistant","analysis-key.dpapi");
    }
    public DateTime? SaveModifiedUtc { get { return File.Exists(savePath) ? File.GetLastWriteTimeUtc(savePath) : (DateTime?)null; } }
    public string ReadCatalog() { return File.Exists(catalogPath) ? File.ReadAllText(catalogPath,Encoding.UTF8) : "{}"; }
    public async Task<string> SnapshotAsync(CancellationToken token)
    {
        string configuredPassword=Environment.GetEnvironmentVariable("TBH_ES3_KEY");
        if(!string.IsNullOrEmpty(configuredPassword))
            return await ReadSnapshotWithPasswordAsync(configuredPassword,token).ConfigureAwait(false);
        if(!File.Exists(keyPath)) return await OptimizerReportSource.ReadAsync(Path.Combine(Path.GetDirectoryName(executable),"optimizer.exe"),savePath,token).ConfigureAwait(false);
        byte[] encrypted=File.ReadAllBytes(keyPath),plain=null;
        try {
            plain=ProtectedData.Unprotect(encrypted,null,DataProtectionScope.CurrentUser);
            return await ReadSnapshotWithPasswordAsync(Encoding.UTF8.GetString(plain),token).ConfigureAwait(false);
        } finally { Array.Clear(encrypted,0,encrypted.Length);if(plain!=null) Array.Clear(plain,0,plain.Length); }
    }
    private Task<string> ReadSnapshotWithPasswordAsync(string password,CancellationToken token)
    {
        string request=new JavaScriptSerializer().Serialize(new {save_path=savePath,password=password});
        return CallAsync("snapshot",request,token);
    }
    public Task<string> DiffAsync(string request,CancellationToken token) { return CallAsync("diff",request,token); }
    private Task<string> CallAsync(string command,string request,CancellationToken token)
    {
        return Task.Run(delegate {
            token.ThrowIfCancellationRequested();
            if(!File.Exists(executable)) throw new AnalyticsAvailabilityException("本机分析组件缺失");
            using(var process=new Process()) {
                process.StartInfo=new ProcessStartInfo(executable,command) { UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8 };
                lock(sync) { if(disposed) throw new OperationCanceledException();process.Start();active=process; }
                try {
                    Task<string> stdout=process.StandardOutput.ReadToEndAsync();
                    Task<string> stderr=process.StandardError.ReadToEndAsync();
                    byte[] data=Encoding.UTF8.GetBytes(request);
                    try {
                        using(token.Register(() => Kill(process))) {
                            process.StandardInput.BaseStream.Write(data,0,data.Length);
                            process.StandardInput.BaseStream.Flush();
                            process.StandardInput.BaseStream.Close();
                            while(!process.WaitForExit(50)) token.ThrowIfCancellationRequested();
                            token.ThrowIfCancellationRequested();
                            string output=stdout.GetAwaiter().GetResult();
                            stderr.GetAwaiter().GetResult();
                            if(process.ExitCode!=0) throw new AnalyticsAvailabilityException("分析核心未能读取本次存档，将自动重试");
                            return output;
                        }
                    } finally { Array.Clear(data,0,data.Length); }
                } finally { Kill(process);lock(sync) { if(object.ReferenceEquals(active,process)) active=null; } }
            }
        },token);
    }
    private static void Kill(Process process)
    { try { if(!process.HasExited) process.Kill(); } catch(InvalidOperationException) { } catch(System.ComponentModel.Win32Exception) { } }
    public void Dispose() { lock(sync) { disposed=true;if(active!=null) Kill(active); } }
}
