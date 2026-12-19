using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Exercise the real OpenCube / EnsureStash paths. Intercept input and frames
// only in the private test assembly so an old, misplaced click fails the test.
public static class HeroToolbarRegression
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static object vision, robot, current, next;
    static Point? clicked;
    static string panel;
    static int checks;

    static void Stub(TypeDefinition type, string name, int arguments)
    {
        var method = type.Methods.Single(m => m.Name == name);
        method.Body = new Mono.Cecil.Cil.MethodBody(method);
        var il = method.Body.GetILProcessor();
        for (int i=0; i<arguments; i++) il.Emit(OpCodes.Ldarg, method.Parameters[i]);
        if (name != "Say") il.Emit(OpCodes.Call, method.Module.ImportReference(typeof(HeroToolbarRegression).GetMethod(name)));
        if (name == "See") il.Emit(OpCodes.Castclass, method.ReturnType);
        il.Emit(OpCodes.Ret);
    }

    public static object See() { return current; }
    static void Set(object target, string field, object value) { target.GetType().GetField(field,All).SetValue(target,value); }

    public static void Click(Point point, bool right, Func<bool> check, bool beforeMove)
    {
        if (beforeMove) throw new Exception("must recheck after hover");
        current = next;
        if (!check()) throw new InvalidOperationException("guard rejected");
        if (right || clicked.HasValue) throw new Exception("unexpected input");
        clicked = point;
        Set(current,panel,new Point(0,0));
    }

    static object Inspect(Bitmap frame)
    {
        object scene = vision.GetType().GetMethod("Inspect", All).Invoke(vision,new object[]{frame});
        if (scene.GetType().GetField("Hero",All).GetValue(scene)==null) throw new Exception("missing hero in fixture");
        Set(scene,panel,null);
        return scene;
    }

    static void Expect(string label, string target, Bitmap initial, Bitmap fresh, Point? expected, bool alreadyOpen=false, bool openedDuringHover=false)
    {
        panel = target;
        current = Inspect(initial);
        next = Inspect(fresh);
        if (alreadyOpen) Set(current,panel,new Point(0,0));
        if (openedDuringHover) Set(next,panel,new Point(0,0));
        clicked = null;
        try { robot.GetType().GetMethod(panel=="Cube" ? "OpenCube" : "EnsureStash",All).Invoke(robot,null); }
        catch(TargetInvocationException ex)
        {
            if (expected.HasValue || alreadyOpen || !(ex.InnerException is InvalidOperationException)) throw;
        }
        if (clicked != expected) throw new Exception(label+" expected "+expected+" but clicked "+clicked);
        Console.WriteLine("PASS " + label);
        checks++;
    }

    static int Main(string[] args)
    {
        try { Run(args); return 0; }
        catch(Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }

    static void Run(string[] args)
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ReplayToolbar.exe");
        using (var copy = AssemblyDefinition.ReadAssembly(args[0]))
        {
            var type = copy.MainModule.GetType("GameRobot");
            Stub(type,"See",0);
            Stub(type,"Say",0);
            Stub(type,"Click",4);
            copy.Write(path);
        }
        var app=Assembly.LoadFrom(path);
        vision=Activator.CreateInstance(app.GetType("Recognition"),true);
        robot=FormatterServices.GetUninitializedObject(app.GetType("GameRobot"));
        Set(robot,"vision",vision);
        Set(robot,"session",Activator.CreateInstance(app.GetType("WorkSession"),true));
        using(var old=new Bitmap(Path.Combine(args[1],"dec03-full.png")))
        using(var shifted=(Bitmap)old.Clone())
        {
            using(var g=Graphics.FromImage(shifted))
            {
                g.FillRectangle(Brushes.Black,335,615,302,55);
                foreach(var x in new[]{371,542})
                    using(var part=old.Clone(new Rectangle(x-17,626,34,34),old.PixelFormat))
                        g.DrawImageUnscaled(part,(x==371?363:510)-17,623);
            }
            Point cube=new Point(510,641), stash=new Point(363,641);
            Expect("six buttons cube","Cube",shifted,shifted,cube);
            Expect("six buttons warehouse","Stash",shifted,shifted,stash);
            Expect("legacy cube","Cube",old,old,new Point(542,644));
            Expect("legacy warehouse","Stash",old,old,new Point(371,644));
            Expect("layout changed during hover","Cube",old,shifted,null);
            Expect("warehouse moved before click","Stash",old,shifted,null);
            Expect("cube already open","Cube",shifted,shifted,null,true);
            Expect("warehouse already open","Stash",shifted,shifted,null,true);
            Expect("cube opened during hover","Cube",shifted,shifted,null,openedDuringHover:true);
            Expect("warehouse opened during hover","Stash",shifted,shifted,null,openedDuringHover:true);
            using(var covered=(Bitmap)shifted.Clone())
            {
                using(var g=Graphics.FromImage(covered)) g.FillRectangle(Brushes.Black,495,630,32,19);
                Expect("covered cube","Cube",covered,covered,null);
                Expect("covered after hover","Cube",shifted,covered,null);
            }
            using(var duplicate=(Bitmap)shifted.Clone())
            {
                using(var g=Graphics.FromImage(duplicate))
                using(var tile=shifted.Clone(new Rectangle(493,624,34,34),shifted.PixelFormat))
                    g.DrawImageUnscaled(tile,547,624);
                Expect("ambiguous cube","Cube",duplicate,duplicate,null);
            }
            string live=Path.Combine(args[1],"v140-toolbar.png");
            if (File.Exists(live)) using(var frame=new Bitmap(live))
            {
                Expect("1.4.0 captured cube","Cube",frame,frame,cube);
                Expect("1.4.0 captured warehouse","Stash",frame,frame,stash);
                var scene=Inspect(frame);
                var slot=(Rectangle?)robot.GetType().GetMethod("BackgroundHoverSlot",All).Invoke(null,new[]{scene});
                if (slot!=new Rectangle(348,476,36,36)) throw new Exception("expected first full item, got "+slot);
                Console.WriteLine("PASS background check skips clipped first row");
                checks++;
            }
            else Console.WriteLine("SKIP local 1.4.0 capture is absent");
        }
        Console.WriteLine(checks+" toolbar checks passed");
    }
}
