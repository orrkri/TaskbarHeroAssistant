using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO.MemoryMappedFiles;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Windows.Forms;

internal static class RecoveryTests
{
    private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const string ScrollError = "背包滚动未响应且未找到扩容标记，无法确认已扫描到底，已暂停。";
    private static MethodInfo run;
    private static int passed;
    private static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        passed++;
    }

    private static Exception Run(Action work, List<int> delays, CancellationToken token, Action<int> wait)
    {
        Action<Exception,int,int> report = delegate(Exception error,int failures,int delay) { delays.Add(delay); };
        try { run.Invoke(null, new object[] { work, report, wait, token }); return null; }
        catch (TargetInvocationException e) { return e.InnerException; }
    }

    private static void CheckRecovery(Assembly target)
    {
        var loop = target.GetType("RecoveryLoop");
        run = loop.GetMethod("Run", All);
        var sessionType = target.GetType("WorkSession");
        var session = FormatterServices.GetUninitializedObject(sessionType);
        var mark = sessionType.GetMethod("MarkProcessed", All);
        Action batch = delegate { mark.Invoke(session, new object[] { 12UL, DateTime.UtcNow }); };
        var robotType = target.GetType("GameRobot");
        var robot = FormatterServices.GetUninitializedObject(robotType);
        robotType.GetField("session", All).SetValue(robot, session);
        var stored = robotType.GetMethod("set_storedMaterials", All);
        var none = CancellationToken.None;
        Action<int> skip = delegate {};
        var delays = new List<int>();
        int calls = 0;
        var error = Run(delegate { if (++calls == 1) throw new InvalidOperationException(ScrollError); }, delays, none, skip);
        Check(error == null && calls == 2 && string.Join(",", delays) == "2000", "single scroll error recovers");

        calls = 0; delays.Clear();
        error = Run(delegate { calls++; batch(); throw new InvalidOperationException(ScrollError); }, delays, none, skip);
        Check(calls == 6 && string.Join(",", delays) == "2000,5000,10000,30000,30000", "replayed first scan cannot refill retries");
        Check(error is InvalidOperationException && error.InnerException != null && error.Message.Contains(ScrollError), "stop reports the cause");

        foreach (bool completedCycles in new[] {false, true}) {
            calls = 0; delays.Clear();
            error = Run(delegate {
                if (++calls == 5) {
                    if (completedCycles) { batch(); batch(); }
                    else stored.Invoke(robot, new object[] { 1 });
                }
                throw new InvalidOperationException(ScrollError);
            }, delays, none, skip);
            Check(calls == 10 && delays[4] == 2000 && error != null, "confirmed progress resets consecutive failures");
        }
        calls = 0; delays.Clear();
        error = Run(delegate { calls++; throw new InvalidOperationException("配置错误"); }, delays, none, skip);
        Check(calls == 1 && delays.Count == 0 && error.Message == "配置错误", "configuration error stays terminal");
        using (var cancel = new CancellationTokenSource()) {
            calls = 0;
            error = Run(delegate { calls++; throw new TimeoutException(); }, delays, cancel.Token, delegate { cancel.Cancel(); });
            Check(calls == 1 && error is OperationCanceledException, "cancel during backoff");
        }
        calls = 0; delays.Clear();
        var callbackError = new ApplicationException("callback");
        error = Run(delegate { calls++; throw new TimeoutException(); }, delays, none, delegate { throw callbackError; });
        Check(calls == 1 && object.ReferenceEquals(callbackError, error), "errors outside work propagate");
    }

    private static void CheckFrames(Assembly target)
    {
        int pid = Process.GetCurrentProcess().Id;
        using (var window = new Control())
        using (var map = MemoryMappedFile.CreateNew("Local\\TaskbarHeroFrame_v1_" + pid, 128+2048*2048*4))
        using (var v = map.CreateViewAccessor()) {
            IntPtr hwnd = window.Handle;
            int failed = unchecked((int)0x80004005);
            v.Write(0, 0x54424631); v.Write(4, 1); v.Write(12, pid);
            v.Write(16, 2); v.Write(20, 1); v.Write(24, 8); v.Write(36, failed);
            Action<int,string,CancellationToken> noLoad = delegate { throw new Exception("Unexpected loader"); };
            var writer = new Thread(delegate() {
                if (!SpinWait.SpinUntil(delegate { return v.ReadInt32(32) != 0; }, 1000)) return;
                Thread.Sleep(80);
                v.Write(8, 1); v.WriteArray(128, new byte[]{1,2,5,255,9,8,7,255}, 0, 8);
                v.Write(28, unchecked((uint)Environment.TickCount)); v.Write(36, 1);
                Thread.MemoryBarrier(); v.Write(8, 2);
            });
            writer.Start();
            using (var image = FrameCapture.Capture(hwnd, CancellationToken.None, noLoad)) {
                Check(image.GetPixel(1, 0).B == 9, "stale HRESULT followed by a valid new frame");
            }
            writer.Join();
            v.Write(36, failed);
            var timer = Stopwatch.StartNew();
            try { using (FrameCapture.Capture(hwnd, CancellationToken.None, noLoad)) {} throw new Exception("Expected HRESULT timeout"); }
            catch (TimeoutException e) {
                Check(timer.ElapsedMilliseconds >= 2000 && e.Message.Contains("80004005"), "persistent HRESULT keeps diagnostic and full grace period");
                var classify = target.GetType("RecoveryLoop").GetMethod("IsRecoverable", All);
                Check((bool)classify.Invoke(null, new object[] { e }), "HRESULT timeout enters bounded retries");
            }
            using (var cancel = new CancellationTokenSource(80)) {
                timer.Restart();
                try { using (FrameCapture.Capture(hwnd, cancel.Token, noLoad)) {} throw new Exception("Expected cancellation"); }
                catch (OperationCanceledException) { Check(timer.ElapsedMilliseconds < 1500, "cancel pending old HRESULT promptly"); }
            }
        }
    }

    private static void Main(string[] args)
    {
        var target = Assembly.LoadFrom(args[0]);
        CheckRecovery(target);
        CheckFrames(target);
        Console.WriteLine("PASS " + passed + " bounded recovery and frame regression checks");
    }
}
