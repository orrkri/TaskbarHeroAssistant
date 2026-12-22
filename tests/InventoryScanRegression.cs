using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Exercise the real scan, grid, slot classification and session bookkeeping.
public static class InventoryScanRegression
{
    const BindingFlags A=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static Assembly app;
    static object robot,session,capacity;
    static object[] pages;
    static int index,scrolls,homes,stores,checks;
    static CancellationTokenSource cancel;
    static void Check(bool ok,string name) { if(!ok)throw new Exception(name);checks++;Console.WriteLine("PASS "+name); }
    static object New(string type,params object[] args) { return Activator.CreateInstance(app.GetType(type),A,null,args,null); }
    static void Set(object o,string name,object value) { o.GetType().GetField(name,A).SetValue(o,value); }
    static object Get(object o,string name) { return o.GetType().GetField(name,A).GetValue(o); }
    static object Cap(string name) { return capacity.GetType().GetProperty(name,A).GetValue(capacity,null); }
    static void Hook(TypeDefinition type,string method,string callback)
    {
        var m=type.Methods.Single(f=>f.Name==method);
        m.Body=new Mono.Cecil.Cil.MethodBody(m);
        var il=m.Body.GetILProcessor();
        if(method=="ScrollInventory")il.Emit(OpCodes.Ldarg_1);
        if(callback!=null)il.Emit(OpCodes.Call,m.Module.ImportReference(typeof(InventoryScanRegression).GetMethod(callback)));
        if(m.ReturnType.Name=="Scene")il.Emit(OpCodes.Castclass,m.ReturnType);
        il.Emit(OpCodes.Ret);
    }
    public static object Read() { return pages[index]; }
    public static object Home() { homes++;index=0;return Read(); }
    public static object Scroll(int ticks) { scrolls++;index-=ticks;if(cancel!=null && index==2)cancel.Cancel();return Read(); }
    public static void Store() { stores++; }
    static object Page(int i,int empty,int end)
    {
        using(var b=new Bitmap(320,350))
        using(var g=Graphics.FromImage(b)) {
            g.Clear(i%2==0?Color.Red:Color.Purple);
            for(int j=0;j<empty;j++)g.FillRectangle(Brushes.Black,21+j%7*40,216+j/7*40,36,36);
            var s=New("Scene",New("Pixels",b));
            Set(s,"Hero",Point.Empty);Set(s,"InventoryGridKnown",true);
            if(end>=0)Set(s,"InventoryExpansion",new Rectangle(21+end%7*40,216+end/7*40,36,36));
            return s;
        }
    }
    static void Reset(int third)
    {
        homes=stores=scrolls=index=0;cancel=null;
        pages=Enumerable.Range(0,11).Select(i=>Page(i,i==2?third:i==10?21:2,i==10?2:-1)).ToArray();
        robot=FormatterServices.GetUninitializedObject(app.GetType("GameRobot"));
        session=New("WorkSession");capacity=Get(session,"Capacity");Set(robot,"session",session);
    }
    static bool Scan(int mode) { return (bool)robot.GetType().GetMethod("ScanInventory",A).Invoke(robot,new object[]{mode}); }
    static void Interrupted(Type expected)
    {
        try { Scan(2);throw new Exception("invalid scan succeeded"); }
        catch(TargetInvocationException e) { if(e.InnerException.GetType()!=expected)throw; }
        Check(!(bool)Cap("Known")&&!(bool)Cap("CanOpenChest")&&!(bool)Get(session,"hasFullInventory"),expected.Name+" leaves capacity unknown");
    }
    static int Main(string[] args)
    {
        try { Replay(args[0]);return 0; }
        catch(Exception e) { Console.Error.WriteLine(e.GetBaseException());return 1; }
    }
    static void Replay(string source)
    {
        string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"ScanReplay.exe");
        using(var code=AssemblyDefinition.ReadAssembly(source)) {
            var t=code.MainModule.GetType("GameRobot");
            Hook(t,"NeedHero","Read");Hook(t,"ScrollInventory","Scroll");Hook(t,"HomeInventory","Home");
            Hook(t,"StoreVisiblePage","Store");Hook(t,"Say",null);
            code.Write(file);
        }
        app=Assembly.LoadFrom(file);
        Reset(21);bool changed=Scan(2);
        Console.WriteLine("Capacity-only pass: pages={0}, scrolls={1}, free={2}",scrolls+1,scrolls,Cap("FreeSlots"));
        Check(!changed&&scrolls==2&&stores==0&&homes==2&&index==0&&(int)Cap("FreeSlots")==21&&
              (bool)Cap("CanOpenChest")&&!(bool)Get(session,"hasFullInventory"),"full empty viewport ends capacity pass only");
        foreach(int mode in new[]{0,1}) {
            Reset(21);
            Check(Scan(mode)&&scrolls==10&&stores==11&&homes==2&&index==0&&(bool)Get(session,"hasFullInventory"),"full inspection mode "+mode);
        }
        Reset(2);Set(robot,"background",true);pages[8]=Page(8,21,-1);
        Scan(0);scrolls=stores=homes=0;Scan(2);
        Check(scrolls==1&&stores==0&&homes==2&&index==0&&(int)Cap("FreeSlots")==21,"one scroll remeasures the previous empty view");
        Scan(0);pages[8]=Page(8,2,-1);scrolls=stores=homes=0;Scan(2);
        Check(scrolls==11&&stores==0&&homes==3&&index==0&&(int)Cap("FreeSlots")==2&&!(bool)Cap("CanOpenChest"),
              "stale position discards old capacity and falls back from the top");
        Reset(21);Set(robot,"background",true);Scan(0);scrolls=stores=0;Scan(1);
        Check(scrolls==10&&stores==11,"full inspection never uses a saved position");
        using(cancel=new CancellationTokenSource()) {
            Set(robot,"token",cancel.Token);
            try {Scan(2);throw new Exception("direct check ignored cancellation");}
            catch(TargetInvocationException e){if(!(e.InnerException is OperationCanceledException))throw;}
            Check(!(bool)Cap("Known")&&!(bool)Cap("CanOpenChest"),"cancelled direct check grants no capacity");
        }
        Reset(2);Scan(2);
        Check(scrolls==10&&homes==2&&(int)Cap("FreeSlots")==2&&!(bool)Cap("CanOpenChest"),"never add overlapping views or count slots after expansion");
        Reset(20);Scan(2);
        Check(scrolls==10&&(int)Cap("FreeSlots")==20,"partial viewport keeps scanning");
        Reset(21);Set(pages[2],"InventoryGridKnown",false);Interrupted(typeof(InvalidOperationException));
        Reset(21);using(cancel=new CancellationTokenSource()) {
            Set(robot,"token",cancel.Token);Interrupted(typeof(OperationCanceledException));
        }
        Console.WriteLine(checks+" inventory scan checks passed");
    }
}
