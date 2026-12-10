using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;

// Reads only combat output belonging to the currently running game session.
internal sealed class LiveHeroDamage
{
    internal sealed class Reading
    {
        internal readonly HeroDpsReport Report;
        internal readonly string Status;
        internal Reading(string status,HeroDpsReport report=null){Status=status;Report=report;}
    }

    private string lastFile;
    private long lastLength=-1;
    private DateTime lastWrite,changedUtc;
    private HeroDpsLiveFrame frame;
    private bool wasEmpty;
    private long loaderLength=-1;
    private DateTime loaderWrite;
    private bool damageUnavailable;

    internal Reading Poll()
    {
        Process[] games=Process.GetProcessesByName("TaskBarHero");
        try {
            if(games.Length!=1) { Clear(); return new Reading(games.Length==0 ? "等待游戏启动。" : "发现多个游戏实例，等待确认唯一的游戏窗口。"); }
            var game=games[0];
            string root=Path.GetDirectoryName(game.MainModule.FileName);
            var started=game.StartTime.ToUniversalTime();
            var now=DateTime.UtcNow;
            var reading=WarmBedLive.Read(Path.Combine(root,"BepInEx","config","tbh-helper-live.tsv"),game.Id,started,now);
            return reading ?? ReadFolder(Path.Combine(root,"BepInEx","TbhCombatTracker","logs"),started,now);
        } catch (Win32Exception) {Clear();return new Reading("等待读取游戏安装位置。");}
          catch (InvalidOperationException) {Clear();return new Reading("游戏进程已退出，等待下次启动。");}
        finally {foreach(var game in games) game.Dispose();}
    }

    private void Clear(){lastFile=null;lastLength=-1;frame=null;wasEmpty=false;loaderLength=-1;}

    private Reading Waiting(FileInfo combatLog, DateTime gameStartUtc, string status)
    {
        var loader=new FileInfo(Path.Combine(combatLog.DirectoryName,"..","..","LogOutput.log"));
        try {
            if(!loader.Exists || loader.LastWriteTimeUtc<gameStartUtc) return new Reading(status);
            if(loader.Length!=loaderLength || loader.LastWriteTimeUtc!=loaderWrite) {
                damageUnavailable=StartupReportedFailure(loader.FullName,combatLog.Name);
                loaderLength=loader.Length;
                loaderWrite=loader.LastWriteTimeUtc;
            }
            if(damageUnavailable) return new Reading("本次游戏的战斗组件未能启动伤害记录，个人 DPS 不可用。");
        } catch(IOException) { }
          catch(UnauthorizedAccessException) { }
        return new Reading(status);
    }

    private static bool StartupReportedFailure(string loaderPath,string combatName)
    {
        const string binding="[Info   :TBH Combat Tracker] 战斗日志：";
        const string error="[Error  :TBH Combat Tracker] 主 hook ";
        // Startup diagnostics precede normal gameplay output. Limit reads even for long-running sessions.
        byte[] prefix;
        using(var stream=new FileStream(loaderPath,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
        using(var binary=new BinaryReader(stream)) {
            prefix=binary.ReadBytes((int)Math.Min(stream.Length,1024*1024));
        }
        bool bound=false;
        using(var reader=new StringReader(System.Text.Encoding.UTF8.GetString(prefix))) {
            string line;
            while((line=reader.ReadLine())!=null) {
                if(line.StartsWith(binding,StringComparison.Ordinal)) {
                    bound=line.EndsWith("\\"+combatName,StringComparison.OrdinalIgnoreCase) ||
                          line.EndsWith("/"+combatName,StringComparison.OrdinalIgnoreCase);
                } else if(bound && line.StartsWith(error,StringComparison.Ordinal) &&
                          line.Contains("伤害统计不会工作")) return true;
                else if(bound && line=="[Message:   BepInEx] Chainloader startup complete") return false;
            }
        }
        return false;
    }

    internal Reading ReadFolder(string folder,DateTime gameStartUtc,DateTime now)
    {
        if(!Directory.Exists(folder)) {Clear();return new Reading("等待战斗记录组件。当前游戏尚未生成带英雄归属的战斗日志。");}
        var candidate=new DirectoryInfo(folder).EnumerateFiles("tbh-*.tbhlog.gz")
            .Where(f=>f.CreationTimeUtc>=gameStartUtc.AddSeconds(-2))
            .OrderByDescending(f=>f.CreationTimeUtc).ThenByDescending(f=>f.Name,StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        if(candidate==null){Clear();return new Reading("等待本次游戏生成战斗事件。");}
        long length=candidate.Length; DateTime write=candidate.LastWriteTimeUtc;
        bool rotated=!string.Equals(candidate.FullName,lastFile,StringComparison.OrdinalIgnoreCase) || length<lastLength;
        if(rotated){Clear();lastFile=candidate.FullName;}
        if(length==0) {wasEmpty=true;return Waiting(candidate,gameStartUtc,"日志已连接，等待第一条战斗事件。");}
        if(frame==null || length!=lastLength || write!=lastWrite) {
            var next=HeroDamageLog.LoadLive(lastFile);
            bool advanced=frame!=null && next.Report!=null &&
                (frame.Report==null || next.Segment!=frame.Segment ||
                 next.Report.Seconds!=frame.Report.Seconds ||
                 !next.Report.Rows.Select(r=>r.Damage).SequenceEqual(frame.Report.Rows.Select(r=>r.Damage)) ||
                 !next.Report.Rows.Select(r=>r.HeroKey).SequenceEqual(frame.Report.Rows.Select(r=>r.HeroKey)));
            if(advanced || wasEmpty) changedUtc=now;
            else if(frame==null) changedUtc=write>now ? now : write;
            wasEmpty=false;lastLength=length;lastWrite=write;frame=next;
        }
        if(frame.Report==null) return Waiting(candidate,gameStartUtc,frame.State);
        if(now-changedUtc>TimeSpan.FromSeconds(45)) return new Reading("45 秒未收到新战斗事件，等候下一次输出。");
        return new Reading("当前战斗 · "+frame.State,frame.Report);
    }
}
