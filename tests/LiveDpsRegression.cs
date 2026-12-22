using System;
using System.IO;
using System.Reflection;
using TbhHelper;

internal static class LiveDpsRegression
{
    const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static object Field(object item, string name) { return item.GetType().GetField(name, All).GetValue(item); }
    static void Check(bool pass, string name) { if (!pass) throw new Exception(name); Console.WriteLine("PASS "+name); }

    static int Main()
    {
        try { Run(); return 0; }
        catch(Exception error) { Console.WriteLine("FAIL " + error.GetBaseException().Message); return 1; }
    }

    static void Run()
    {
        string root = AppDomain.CurrentDomain.BaseDirectory;
        var assembly = Assembly.LoadFrom(Path.Combine(root,"TaskbarHeroAnalytics.dll"));
        var read = assembly.GetType("WarmBedLive").GetMethod("Read", All);
        string folder = Path.Combine(root,"BepInEx","config");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder,"tbh-helper-live.tsv");
        string log = Path.Combine(root,"BepInEx","LogOutput.log");
        var start = DateTime.UtcNow.AddMinutes(-1);
        Func<object> poll = () => read.Invoke(null,new object[]{file,42,start,DateTime.UtcNow});
        File.WriteAllText(log,"[Warning:TBH DPS Meter] DamageHooks: no Monster (DamageInfo,bool) method found\n");
        File.WriteAllText(file,"TBH-DPS-1\t42\t1\t0\t0\t-1\n");
        Check(Field(poll(),"Status").ToString().Contains("不兼容"),"zero hits with missing damage source explains incompatibility");
        File.AppendAllText(log,"[Info   :TBH Helper Damage Snapshot] DPS adapter ready: 1.4.2\n");
        Check(!Field(poll(),"Status").ToString().Contains("不兼容"),"adapter can supersede an earlier meter warning");
        File.AppendAllText(log,"[Warning:TBH Helper Damage Snapshot] DPS event unavailable: MissingMemberException\n");
        Check(Field(poll(),"Status").ToString().Contains("失败"),"adapter failure is visible");
        File.SetLastWriteTimeUtc(log,start.AddMinutes(-1));
        Check(!Field(poll(),"Status").ToString().Contains("失败"),"ignore old loader sessions");
        File.WriteAllText(file,"TBH-DPS-1\t42\t1\t30\t20\t0.4\n101\t9000\n301\t24000\n401\t18000\n0\t60000\n");
        var report=Field(poll(),"Report");
        var rows=(System.Collections.IList)Field(report,"Rows");
        Check(rows.Count==3 && (int)Field(rows[2],"HeroKey")==401 &&
              (double)Field(rows[1],"Damage")/(double)Field(report,"Seconds")==800,
              "three real sources share elapsed time without redistributing unknown hits");
        File.SetLastWriteTimeUtc(file,DateTime.UtcNow.AddSeconds(-12));
        Check(Field(poll(),"Report")==null,"stale snapshot cannot present old DPS");
        File.WriteAllText(file,"TBH-DPS-1\t41\t1\t30\t2\t0\n101\t20\n");
        Check(poll()==null,"another game process cannot supply DPS");
        File.WriteAllText(file,"TBH-DPS-1\t42\t1\t30\t2\t0\n101\t20\n101\t40\n");
        try { poll(); throw new Exception("duplicate hero accepted"); }
        catch(TargetInvocationException e) { Check(e.InnerException is InvalidDataException,"duplicate hero rejected"); }
        Check(DamagePolicy.HeroKey(1,true,7)==101 && DamagePolicy.HeroKey(6,true,14)==601 &&
              DamagePolicy.HeroKey(0,true,14)==0 && DamagePolicy.HeroKey(7,true,14)==0 &&
              DamagePolicy.HeroKey(2,false,14)==0 && DamagePolicy.HeroKey(3,true,0)==0 &&
              DamagePolicy.HeroKey(3,true,float.PositiveInfinity)==0 && DamagePolicy.HeroKey(4,true,float.NaN)==0,
              "only landed finite positive damage from recognized heroes is credited");
    }
}
