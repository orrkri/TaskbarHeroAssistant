using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

internal static class WatchProgram
{
    private static void Record(string text)
    {
        TaskbarHeroRunLog.AppendAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "运行记录.txt"),
            DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz") + "  挂机守护：" + text + Environment.NewLine, Encoding.UTF8);
    }

    // Ordinary closes, manual process termination and unknown exit codes never opt in.
    internal static bool Crash(int code)
    {
        switch (unchecked((uint)code))
        {
            case 0xc0000005: // access violation
            case 0xe0434352: // unhandled CLR exception
            case 0xc00000fd: // stack overflow
            case 0xc0000409: // fail fast
                return true;
            default: return false;
        }
    }

    private static void Main(string[] args)
    {
        int pid, attempts;
        long started;
        Guid id;
        if (args.Length != 6 || !int.TryParse(args[0], out pid) || !long.TryParse(args[1], out started) ||
            !Guid.TryParseExact(args[2], "N", out id) || !SessionWatch.ValidOptions(args[4]) ||
            !int.TryParse(args[5], out attempts) || attempts < 0 || attempts > SessionWatch.Limit) return;
        string name = SessionWatch.Prefix + id.ToString("N");
        try
        {
            using (EventWaitHandle stop = EventWaitHandle.OpenExisting(name))
            using (EventWaitHandle hold = EventWaitHandle.OpenExisting(name + "_hold"))
            using (Process owner = Process.GetProcessById(pid))
            {
                string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, SessionWatch.Assistant);
                // Keep an open handle so ExitCode is available after the owner exits.
                if (owner.Handle == IntPtr.Zero) return;
                if (owner.StartTime.ToFileTimeUtc() != started ||
                    !string.Equals(owner.MainModule.FileName, exe, StringComparison.OrdinalIgnoreCase)) return;
                Stopwatch elapsed = Stopwatch.StartNew();
                Record("已接管本次后台挂机，暂停或关闭助手后自动退出。");
                while (!owner.WaitForExit(1000)) if (stop.WaitOne(0)) return;
                if (stop.WaitOne(0) || !Crash(owner.ExitCode)) return;
                Record("助手异常退出 0x" + owner.ExitCode.ToString("X8") + "。");
                if (hold.WaitOne(0)) { Record("魔方操作尚未核实，保留现场，未重启。"); return; }
                if (elapsed.Elapsed >= TimeSpan.FromMinutes(10)) attempts = 0;
                if (attempts >= SessionWatch.Limit) { Record("短时间内已恢复两次，停止重启。"); return; }
                if (stop.WaitOne(2000)) return;
                string game = SessionWatch.GameKey();
                if (game != args[3]) { Record("原游戏已退出或窗口已改变，未重启。"); return; }
                using (Process next = SessionWatch.Launch(SessionWatch.Assistant, SessionWatch.Resume + " " +
                    game + " " + args[4] + " " + (attempts + 1)))
                    Record("已请求后台恢复，第 " + (attempts + 1) + " 次。");
            }
        }
        catch (WaitHandleCannotBeOpenedException) { } // Stopped before the observer attached.
        catch (Exception error) { Record("守护退出，原因 " + error.Message); }
    }
}
