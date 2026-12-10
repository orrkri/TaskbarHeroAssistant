using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

// The upstream v1.1.4 report prints rounded hero XP; its bundled XP curve is ignored.
internal static class OptimizerReportSource
{
    private const string ReleaseHash="dc61a33aef338b2b87b92258a4a27d45fc11bec161965e9454944de605cee430";
    private static readonly Regex Common=new Regex(@"^  (currentStageKey|currentStageWave|playTime)\s+([^\s]+)\s*$");
    private static readonly Regex Team=new Regex(@"^=== heroSaveDatas: (\d+) total \| arrangedHeroKey \(ativos\): \[([0-9 -]*)\] ===$");
    private static readonly Regex Hero=new Regex(@"^    hero (\d+) -> level (\d+) \| HeroExp (\d+) \| ExpForLevelUp\(");
    private static readonly Regex FirstCurrency=new Regex(@"^  currenySaveDatas\s+\[\s*(\{[^{}]*\})");

    internal static Task<string> ReadAsync(string executable,string savePath,CancellationToken token)
    {
        return Task.Run(delegate {
            token.ThrowIfCancellationRequested();
            if(!File.Exists(executable)) throw new AnalyticsAvailabilityException("缺少开源统计组件，可连接本机存档或手动采样");
            var save=new FileInfo(savePath);
            string suffix=Path.DirectorySeparatorChar+Path.Combine("AppData","LocalLow","TesseractStudio","TaskbarHero","SaveFile_Live.es3");
            if(!save.FullName.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)) throw Incomplete();
            string profile=save.FullName.Substring(0,save.FullName.Length-suffix.Length);
            DateTime stamp=save.LastWriteTimeUtc;
            long length=save.Length;
            string folder=Path.Combine(Path.GetTempPath(),"TaskbarHero-report-"+Guid.NewGuid().ToString("N"));
            string blocker=Path.Combine(folder,"save_dump.txt");
            // An existing directory of that name makes the upstream CLI select stdout only.
            Directory.CreateDirectory(blocker);
            try {
                using(var binary=File.Open(executable,FileMode.Open,FileAccess.Read,FileShare.Read))
                using(var sha=SHA256.Create()) {
                    string hash=BitConverter.ToString(sha.ComputeHash(binary)).Replace("-","");
                    if(!hash.Equals(ReleaseHash,StringComparison.OrdinalIgnoreCase))
                        throw new AnalyticsAvailabilityException("开源统计组件版本不匹配，请重新解压完整安装包");
                    token.ThrowIfCancellationRequested();
                    var options=new ProcessStartInfo(executable,"-dump-save") {
                        UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
                        WorkingDirectory=folder,RedirectStandardOutput=true,RedirectStandardError=true,
                        StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8
                    };
                    // The upstream CLI resolves the default save from USERPROFILE.
                    options.EnvironmentVariables["USERPROFILE"]=profile;
                    using(var child=Process.Start(options))
                    using(token.Register(delegate {
                        try { if(!child.HasExited) child.Kill(); }
                        catch(InvalidOperationException) {} catch(System.ComponentModel.Win32Exception) {}
                    })) {
                        var stdout=child.StandardOutput.ReadToEndAsync();var stderr=child.StandardError.ReadToEndAsync();
                        child.WaitForExit();token.ThrowIfCancellationRequested();
                        string report=stdout.GetAwaiter().GetResult();stderr.GetAwaiter().GetResult();
                        if(child.ExitCode!=0) throw new AnalyticsAvailabilityException("开源组件本次未能读取存档，将重试。也可手动采样。");
                        save.Refresh();
                        if(!save.Exists || save.LastWriteTimeUtc!=stamp || save.Length!=length)
                            throw new AnalyticsAvailabilityException("存档正在更新，下一次刷新会重新读取");
                        return Parse(report,stamp);
                    }
                }
            } finally { Directory.Delete(blocker);Directory.Delete(folder); }
        },token);
    }

    internal static string Parse(string report,DateTime stamp)
    {
        var common=new Dictionary<string,object>();
        var heroes=new Dictionary<int,object>();
        var json=new JavaScriptSerializer();
        int expected=-1;
        double? gold=null;
        var active=new int[0];
        bool commonSection=false,heroSection=false;
        using(var lines=new StringReader(report)) {
            string line;
            while((line=lines.ReadLine())!=null) {
                if(line.StartsWith("===",StringComparison.Ordinal)) {
                    commonSection=line=="=== commonSaveData (completo) ===";
                    var team=Team.Match(line);
                    heroSection=team.Success;
                    if(heroSection) {
                        expected=int.Parse(team.Groups[1].Value,CultureInfo.InvariantCulture);
                        active=team.Groups[2].Value.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries)
                            .Select(s=>int.Parse(s,CultureInfo.InvariantCulture)).Where(k=>k>0).Distinct().ToArray();
                    }
                } else if(commonSection) {
                    var scalar=Common.Match(line);
                    double n;
                    if(scalar.Success && double.TryParse(scalar.Groups[2].Value,NumberStyles.Float,CultureInfo.InvariantCulture,out n)
                       && n>=0 && !double.IsInfinity(n))
                        common[scalar.Groups[1].Value]=n;
                } else if(heroSection) {
                    var hero=Hero.Match(line);
                    if(!hero.Success) continue;
                    int key=int.Parse(hero.Groups[1].Value,CultureInfo.InvariantCulture);
                    int level=int.Parse(hero.Groups[2].Value,CultureInfo.InvariantCulture);
                    double xp=double.Parse(hero.Groups[3].Value,CultureInfo.InvariantCulture);
                    if(key<1 || heroes.ContainsKey(key) || double.IsInfinity(xp)) throw Incomplete();
                    heroes.Add(key,new {heroKey=key,HeroLevel=level,HeroExp=xp,IsUnLock=level>0});
                } else if(!gold.HasValue && line.StartsWith("  currenySaveDatas",StringComparison.Ordinal)) {
                    var first=FirstCurrency.Match(line);
                    if(first.Success) {
                        var entry=json.Deserialize<Dictionary<string,object>>(first.Groups[1].Value);
                        object key,quantity;double value;
                        if(entry.TryGetValue("Key",out key) && Convert.ToString(key,CultureInfo.InvariantCulture)=="100001" &&
                            entry.TryGetValue("Quantity",out quantity) &&
                            double.TryParse(Convert.ToString(quantity,CultureInfo.InvariantCulture),NumberStyles.Float,CultureInfo.InvariantCulture,out value) &&
                            value>=0 && !double.IsInfinity(value)) gold=value;
                    }
                }
            }
        }
        if(heroes.Count==0 || heroes.Count!=expected || active.Any(k=>!heroes.ContainsKey(k)) ||
           !common.ContainsKey("currentStageKey") || !common.ContainsKey("playTime")) throw Incomplete();
        common.Add("arrangedHeroKey",active);
        var snapshot=new Dictionary<string,object> {{"commonSaveData",common},{"heroSaveDatas",heroes.Values.ToArray()}};
        if(gold.HasValue) snapshot.Add("currenySaveDatas",new[]{new{Key=100001,Quantity=gold.Value}});
        return json.Serialize(new {file_modified_at=stamp.ToString("O",CultureInfo.InvariantCulture),summary_report=true,snapshot=snapshot});
    }

    private static Exception Incomplete()
    { return new AnalyticsAvailabilityException("开源报告缺少完整的英雄或关卡数据，将在下次刷新重试"); }
}
