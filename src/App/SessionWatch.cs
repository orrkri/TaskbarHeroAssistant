using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

// Two kernel events live only for this run. The observer keeps them alive if
// the worker process dies without running managed cleanup.
internal sealed class SessionWatch : IDisposable
{
    internal const string Resume = "--watch-resume";
    internal const string Assistant = "TaskbarHero挂机助手.exe";
    internal const string Observer = "TaskbarHeroWatch.exe";
    internal const string Prefix = @"Local\TaskbarHeroWatch_";
    internal const int Limit = 2;
    private readonly EventWaitHandle stopped;
    private readonly EventWaitHandle blocked;
    private readonly CancellationTokenRegistration cancellation;

    internal static string Options(bool[] grades, bool materials, bool chests, bool corrosion)
    {
        return new string(grades.Concat(new[] { materials, chests, corrosion }).Select(x => x ? '1' : '0').ToArray());
    }

    internal static bool ValidOptions(string value)
    {
        // Legacy options end with the white-only switch. Extended snapshots add
        // 10 grade flags, weapon/armor/accessory flags, and the order of operations.
        if (value == null || (value.Length != 12 && value.Length != 26) ||
            !value.All(c => c == '0' || c == '1')) return false;
        return value.Length == 12 || value[11] == '0' ||
            (value.IndexOf('1', 12, 10) >= 0 && value.IndexOf('1', 22, 3) >= 0);
    }

    internal static string GameKey()
    {
        Process[] games = Process.GetProcessesByName("TaskBarHero");
        try
        {
            if (games.Length != 1 || games[0].MainWindowHandle == IntPtr.Zero) return null;
            return games[0].Id + "-" + games[0].StartTime.ToFileTimeUtc();
        }
        finally { foreach (Process game in games) game.Dispose(); }
    }

    internal static Process Launch(string file, string arguments)
    {
        string folder = AppDomain.CurrentDomain.BaseDirectory;
        return Process.Start(new ProcessStartInfo(Path.Combine(folder, file), arguments) {
            WorkingDirectory = folder, CreateNoWindow = true, UseShellExecute = false
        });
    }

    internal SessionWatch(string game, string options, int attempts, CancellationToken token)
    {
        string id = Guid.NewGuid().ToString("N");
        stopped = new EventWaitHandle(false, EventResetMode.ManualReset, Prefix + id);
        try
        {
            blocked = new EventWaitHandle(true, EventResetMode.ManualReset, Prefix + id + "_hold");
            cancellation = token.Register(() => stopped.Set());
            using (Process owner = Process.GetCurrentProcess())
            using (Process observer = Launch(Observer, owner.Id + " " + owner.StartTime.ToFileTimeUtc() +
                " " + id + " " + game + " " + options + " " + attempts))
            {
                if (observer == null) throw new InvalidOperationException("无法启动挂机守护。");
            }
        }
        catch { Dispose(); throw; }
    }

    internal void Block(bool value)
    {
        if (value) blocked.Set();
        else blocked.Reset();
    }

    public void Dispose()
    {
        cancellation.Dispose();
        stopped.Set();
        stopped.Dispose();
        if (blocked != null) blocked.Dispose();
    }
}
