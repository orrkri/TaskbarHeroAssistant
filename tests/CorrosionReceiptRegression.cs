using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Real 1.4 corrosion frame, real slot and bag comparisons. Only external
// observations, the clock and output are replaced in the private test binary.
public static class CorrosionReceiptRegression
{
    const BindingFlags All=BindingFlags.Static|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    static readonly DateTime Start=new DateTime(2026,12,12,14,2,39,DateTimeKind.Utc);
    static Assembly app;
    static object robot,session,scene,loaded,attempt;
    static int total,ms,checks;
    static string message;
    static object Run(string name,params object[] args) { return robot.GetType().GetMethod(name,All).Invoke(robot,args); }
    static object Get(object o,string key) { return o.GetType().GetField(key,All).GetValue(o); }
    static void Set(object o,string key,object value) { o.GetType().GetField(key,All).SetValue(o,value); }
    static PropertyInfo Pending() { return session.GetType().GetProperty("PendingCorrosion",All); }
    static void Check(bool ok,string name)
    {
        if(!ok)throw new Exception(name+" | "+message);
        checks++;Console.WriteLine("PASS "+name);
    }
    public static DateTime Now() { return Start.AddMilliseconds(ms); }
    public static long Elapsed(Stopwatch ignored) { return ms; }
    public static void Wait(int delay) { ms+=delay; }
    public static object See() { return scene; }
    public static int Total() { return total; }
    public static void Say(string text) { message=text; }
    public static void NoClick() { throw new Exception("receipt attempted an input"); }

    static void Stub(TypeDefinition type,string method,string callback,bool first=false)
    {
        var m=type.Methods.Single(f=>f.Name==method);
        m.Body=new Mono.Cecil.Cil.MethodBody(m);
        var il=m.Body.GetILProcessor();
        if(first)il.Emit(OpCodes.Ldarg_1);
        il.Emit(OpCodes.Call,m.Module.ImportReference(typeof(CorrosionReceiptRegression).GetMethod(callback)));
        if(method=="See")il.Emit(OpCodes.Castclass,m.ReturnType);
        il.Emit(OpCodes.Ret);
    }
    static Assembly Isolate(string source)
    {
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ReceiptReplay.exe");
        using(var code=AssemblyDefinition.ReadAssembly(source)) {
            var t=code.MainModule.GetType("GameRobot");
            Stub(t,"See","See");Stub(t,"Wait","Wait",true);Stub(t,"Say","Say",true);
            Stub(t,"ReadCorrosionBalance","Total");Stub(t,"Click","NoClick");
            var resolver=t.Methods.Single(f=>f.Name=="ResolvePendingCorrosion");
            foreach(var ins in resolver.Body.Instructions) {
                var m=ins.Operand as MethodReference;
                if(m==null||!(m.Name=="get_ElapsedMilliseconds"||m.Name=="get_UtcNow"))continue;
                ins.OpCode=OpCodes.Call;
                ins.Operand=code.MainModule.ImportReference(typeof(CorrosionReceiptRegression)
                    .GetMethod(m.Name=="get_UtcNow"?"Now":"Elapsed"));
            }
            code.Write(path);
        }
        return Assembly.LoadFrom(path);
    }
    static object Sample(string file,Action<Bitmap> edit=null)
    {
        using(var bmp=new Bitmap(file)) {
            if(edit!=null)edit(bmp);
            object vision=Get(robot,"vision");
            var view=vision.GetType().GetMethod("Inspect",All).Invoke(vision,new[]{bmp});
            if(!(bool)Get(view,"InventoryGridKnown"))
                vision.GetType().GetMethod("CalibrateInventoryGrid",All).Invoke(vision,new[]{view});
            return view;
        }
    }
    static void Begin(object result,int balance)
    {
        ms=0;message="";total=balance;scene=result;
        session=Activator.CreateInstance(app.GetType("WorkSession"),true);
        Set(robot,"session",session);
        var type=app.GetType("CorrosionAttempt");
        attempt=Activator.CreateInstance(type,All,null,new object[]{1,99UL},null);
        var receipt=type.GetField("Receipt",All).FieldType.GetMethod("Prepare",All)
            .Invoke(null,new object[]{"腐蚀发动时获得污染度：1",143,Get(loaded,"Cube")});
        Set(attempt,"Receipt",receipt);
        type.GetMethod("RememberBag",All).Invoke(attempt,new[]{loaded,Run("BagHash",loaded)});
        type.GetMethod("MarkSubmitted",All).Invoke(attempt,new object[]{Start});
        Pending().SetValue(session,attempt,null);
    }
    static bool Resolve() { return (bool)Run("ResolvePendingCorrosion"); }
    static void Unverified(object result,int balance,string name)
    {
        Begin(result,balance);
        Check(!Resolve()&&ms==45000&&Pending().GetValue(session,null)==null&&(int)Get(session,"Corroded")==0&&
              (int)Get(session,"UnverifiedCorrosionCount")==1&&Get(session,"UnverifiedCorrosionBatches")!=null,name);
        Check(Resolve()&&(int)Get(session,"Corroded")==0,"retired batch cannot be counted later");
    }
    static void Replay(string source,string file)
    {
        app=Isolate(source);
        session=Activator.CreateInstance(app.GetType("WorkSession"),true);
        robot=Activator.CreateInstance(app.GetType("GameRobot"),All,null,new object[]{new bool[9],false,
            CancellationToken.None,null,session,true,true,null,true},null);
        Action<Bitmap> clear=b=>{using(var g=Graphics.FromImage(b))g.FillRectangle(Brushes.Black,347,456,36,36);};
        loaded=Sample(file,b=>{clear(b);b.SetPixel(760,387,Color.White);});
        var empty=Sample(file,clear);
        Check((bool)Run("CorrosionBackpackOnly",loaded)&&(bool)Get(loaded,"InventoryGridKnown")&&
              (bool)Get(empty,"InventoryGridKnown")&&Get(loaded,"Hero")!=null,"real corrosion source and visible grid");
        Begin(empty,145);
        Check(Resolve()&&ms>=3000&&ms<45000&&(int)Get(session,"Corroded")==1&&message.Contains("+1")&&
              message.Contains("143 → 145")&&message.Contains("关卡"),"one item credited when a stage adds extra pollution");
        Check(Resolve()&&(int)Get(session,"Corroded")==1,"a second resolve is idempotent");
        Begin(empty,144);
        Check(Resolve()&&(int)Get(session,"Corroded")==1,"exact increase still works");
        Unverified(Sample(file),144,"stage increase plus returned item is not consumption");
        var moved=Sample(file,clear);Set(moved,"InventoryOffset",10);
        Unverified(moved,145,"a moved backpack is not comparable");
        var hidden=Sample(file,clear);Set(hidden,"InventoryGridKnown",false);
        Unverified(hidden,144,"missing bag grid cannot use a stage increase");
        Unverified(empty,-1,"unreadable total retires without claiming a batch");
        Unverified(empty,143,"unchanged total does not confirm consumption");
        Begin(loaded,145);
        try { Resolve();throw new Exception("occupied slots promoted"); }
        catch(TargetInvocationException ex) { if(!(ex.InnerException is InvalidOperationException))throw; }
        Check(Pending().GetValue(session,null)==attempt&&(int)Get(session,"Corroded")==0,
              "pollution alone never resolves still occupied slots");
        Console.WriteLine(checks+" corrosion receipt checks passed");
    }
    static int Main(string[] args)
    {
        string file=Path.Combine(args[1],"v140-corrosion-bag.png");
        if(!File.Exists(file)){Console.WriteLine("SKIP local 1.4 corrosion capture");return 0;}
        try{Replay(args[0],file);return 0;}catch(Exception e){Console.Error.WriteLine(e.GetBaseException());return 1;}
    }
}
