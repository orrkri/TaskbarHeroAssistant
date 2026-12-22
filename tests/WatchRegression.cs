using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Only a test double is ever named as the restart target. It writes its
// arguments and exits. No game, hotkeys, live assistant or desktop are used.
internal static class WatchRegression
{
    const string Assistant = "TaskbarHero挂机助手.exe";
    const string Observer = "TaskbarHeroWatch.exe";
    const string Options = "010100001011";
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;
    const int Fault = unchecked((int)0xc0000005);

    static void Require(bool value, string why)
    {
        if (!value) throw new Exception(why);
    }

    static int Owner(string mode)
    {
        var app = Assembly.LoadFrom(Path.GetFullPath(Path.Combine("..", Assistant)));
        Type work = app.GetType("WorkSession"), watch = app.GetType("SessionWatch");
        object session = Activator.CreateInstance(work, true);
        var cancel = new CancellationTokenSource();
        object observer = Activator.CreateInstance(watch, Flags, null,
            new object[] { "42-100", Options, mode == "limit" ? 2 : 0, cancel.Token }, null);
        work.GetField("Watch", Flags).SetValue(session, observer);
        work.GetMethod("UpdateWatch", Flags).Invoke(session, null);
        var craft = work.GetProperty("PendingCraft", Flags);
        craft.SetValue(session, FormatterServices.GetUninitializedObject(craft.PropertyType), null);
        if (mode != "craft") craft.SetValue(session, null, null);
        if (mode == "corrosion")
        {
            var pending = work.GetProperty("PendingCorrosion", Flags);
            pending.SetValue(session, FormatterServices.GetUninitializedObject(pending.PropertyType), null);
        }
        if (mode == "return") work.GetProperty("CubeReturnPending", Flags).SetValue(session, true, null);
        Require(SpinWait.SpinUntil(() => File.Exists("运行记录.txt"), 5000), "observer did not attach");
        if (mode == "cancel") cancel.Cancel();
        if (mode == "pause") ((IDisposable)observer).Dispose();
        if (mode == "normal") return 0;
        if (mode == "kill") return 1;
        return Fault;
    }

    static void Run(string release, string mode)
    {
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, mode);
        Directory.CreateDirectory(dir);
        string fake = Path.Combine(dir, Assistant);
        File.Copy(Assembly.GetExecutingAssembly().Location, fake);
        foreach (string file in new[] {"FrameCapture.dll", "Mono.Cecil.dll"})
            File.Copy(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, file), Path.Combine(dir, file));
        // Replace only game discovery, so the production process checks, events,
        // restart executable path and bounded retry policy all run unchanged.
        using (var asm = AssemblyDefinition.ReadAssembly(Path.Combine(release, Observer)))
        {
            var key = asm.MainModule.GetType("SessionWatch").Methods;
            foreach (var method in key)
                if (method.Name == "GameKey")
                {
                    method.Body = new Mono.Cecil.Cil.MethodBody(method);
                    var il = method.Body.GetILProcessor();
                    il.Emit(OpCodes.Ldstr, mode == "different" ? "42-101" : "42-100");
                    il.Emit(OpCodes.Ret);
                }
            asm.Write(Path.Combine(dir, Observer));
        }
        using (var owner = Process.Start(new ProcessStartInfo(fake, "owner " + mode) {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir }))
        {
            Require(owner.WaitForExit(9000), "test owner timed out");
            Require(owner.ExitCode == (mode == "normal" ? 0 : mode == "kill" ? 1 : Fault), "test owner failed " + mode);
        }
        string marker = Path.Combine(dir, "resume.txt");
        string path = Path.Combine(dir, Observer);
        Require(SpinWait.SpinUntil(() => {
            try { using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return true; }
            catch (IOException) { return false; }
        }, 6500), "observer did not exit " + mode);
        if (mode == "crash")
        {
            Require(SpinWait.SpinUntil(() => File.Exists(marker), 4000), "did not restart after access violation");
            Require(File.ReadAllText(marker) == "--watch-resume 42-100 " + Options + " 1", "wrong resume options");
        }
        else Require(!File.Exists(marker), "unsafe restart " + mode);
        Console.WriteLine("PASS session observer " + mode);
    }

    static int Main(string[] args)
    {
        try
        {
            if (args[0] == "--watch-resume")
            {
                File.WriteAllText("resume.tmp", string.Join(" ", args));
                File.Move("resume.tmp","resume.txt");
                return 0;
            }
            if (args[0] == "owner") return Owner(args[1]);
            foreach (string mode in new[] { "crash", "cancel", "pause", "normal", "kill", "craft",
                                            "corrosion", "return", "different", "limit" })
                Run(args[0], mode);
            return 0;
        }
        catch (Exception error) { Console.WriteLine(error); return 2; }
    }
}
