using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Replay the game menu, hover comparisons, and recipe through production code.
// Game input, capture and delays are replaced in an isolated assembly.
public static class AccessorySynthesisRegression
{
    const BindingFlags All=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    static readonly Point Cube=new Point(650,240);
    static string folder;
    static Assembly app;
    static object vision, robot, session, scene, menu, hover, idle, full, sourceChanged, result;
    static int reads, clicks, fills, sends, takes, slot, checks;
    static string lastMessage;
    public static void Log(string line) { lastMessage=line; }
    static bool wrongItem, late, disconnected;

    static object Run(string name,params object[] args) { return robot.GetType().GetMethod(name,All).Invoke(robot,args); }
    static object Setup(string name,params object[] args) { return app.GetType("CubePreparation").GetMethod(name,All).Invoke(null,args); }
    static int Count(string name) { return (int)session.GetType().GetField(name,All).GetValue(session); }
    static object Pending() { return session.GetType().GetProperty("PendingCraft",All).GetValue(session,null); }
    static bool Ready(object sample) { return (bool)Setup("AccessoryReady",robot,sample,Cube); }
    static bool Approved(object sample) { return Run("AccessoryGuard",sample,Cube,null,null)==null; }
    static void Check(bool ok,string message)
    {
        if(!ok)throw new Exception(message);
        checks++; Console.WriteLine("PASS "+message);
    }
    static void Hook(TypeDefinition type,string name,string target,params int[] args)
    {
        var m=type.Methods.Single(x=>x.Name==name);
        m.Body=new Mono.Cecil.Cil.MethodBody(m);
        var il=m.Body.GetILProcessor();
        foreach(int i in args)il.Emit(OpCodes.Ldarg,m.Parameters[i]);
        if(target!=null)il.Emit(OpCodes.Call,m.Module.ImportReference(typeof(AccessorySynthesisRegression).GetMethod(target)));
        if(name=="See")il.Emit(OpCodes.Castclass,m.ReturnType);
        il.Emit(OpCodes.Ret);
    }
    static Bitmap Image(string name) { return new Bitmap(Path.Combine(folder,"v140-"+name+".png")); }
    static object Frame(string name,Action<Bitmap> edit=null)
    {
        using(var b=Image(name)){
            if(edit!=null)edit(b);
            return vision.GetType().GetMethod("Inspect",All).Invoke(vision,new[]{b});
        }
    }
    static void Copy(Bitmap b,Bitmap from,Rectangle region,int x,int y)
    {
        using(var tile=from.Clone(region,from.PixelFormat))
        using(var g=Graphics.FromImage(b))g.DrawImageUnscaled(tile,x,y);
    }
    // The original capture holds eight rare accessories. Duplicate the first in
    // slot 9 and supply the game's same-grade recipe line for a complete batch.
    static void Complete(Bitmap b)
    {
        Copy(b,b,new Rectangle(748,376,36,36),828,456);
        using(var rare=Image("material-rare"))Copy(b,rare,new Rectangle(677,617,267,23),677,617);
    }
    static void Reset(bool enabled=true)
    {
        session=Activator.CreateInstance(app.GetType("WorkSession"),true);
        session.GetType().GetField("AccessoryEnabled",All).SetValue(session,enabled);
        // Even permissive gear and material settings cannot raise the accessory limit.
        session.GetType().GetField("MaterialGrades",All).SetValue(session,new[]{true,true,true,true});
        robot=Activator.CreateInstance(app.GetType("GameRobot"),All,null,new object[]{Enumerable.Repeat(true,9).ToArray(),
            false,CancellationToken.None,new Action<string>(s=>{}),session,true,false,null,false},null);
        scene=idle;reads=clicks=fills=sends=takes=slot=0;wrongItem=late=disconnected=false;
    }
    public static object See()
    {
        if(++reads>90)throw new Exception("accessory replay stalled");
        if(disconnected && sends==1 && takes==0)
            throw (Exception)Activator.CreateInstance(app.GetType("RetryableOperationException"),All,null,
                new object[]{"游戏服务器无响应，等待游戏重连后继续核对结果。"},null);
        return scene;
    }
    public static void Move(Point p) { slot=(p.Y-394)/40*3+(p.X-766)/40; }
    public static Bitmap Capture()
    {
        return Image(wrongItem ? "material-slot0" : "acc-slot"+(slot==8 ? 0 : slot));
    }
    public static void Click(Point p,bool right,Func<bool> guard,bool before,Action sending)
    {
        if(guard==null)throw new Exception("unguarded accessory input");
        if(p==new Point(755,617) && scene==menu)scene=hover;
        if(late && p==new Point(879,530))scene=sourceChanged;
        if(!guard())throw new InvalidOperationException("click rejected");
        clicks++;
        if(!right && p==new Point(812,531)){scene=menu;return;}
        if(!right && p==new Point(755,617)){scene=idle;return;}
        if(!right && !before && p==new Point(745,530)){fills++;scene=full;return;}
        if(!right && !before && p==new Point(879,530)){sending();sends++;scene=result;return;}
        if(right && p==new Point(806,434)){sending();takes++;scene=idle;return;}
        throw new Exception("unexpected input "+p);
    }
    static bool Completed()
    {
        return fills==1 && sends==1 && takes==1 && Pending()==null &&
            Count("AccessoryCrafted")==1 && Count("Crafted")==0 && Count("MaterialCrafted")==0;
    }
    static void Replay(string source)
    {
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"AccessoryReplay.exe");
        using(var code=AssemblyDefinition.ReadAssembly(source)){
            var type=code.MainModule.GetType("GameRobot");
            Hook(type,"See","See");Hook(type,"Capture","Capture");Hook(type,"Move","Move",0);
            Hook(type,"Click","Click",0,1,2,3,4);
            Hook(type,"Say","Log",0);
            foreach(string n in new[]{"Wait","Park","Proof"})Hook(type,n,null);
            code.Write(path);
        }
        app=Assembly.LoadFrom(path);
        vision=Activator.CreateInstance(app.GetType("Recognition"),true);
        menu=Frame("acc-menu"); hover=Frame("acc-menu-hover"); idle=Frame("acc-bag");
        full=Frame("acc-filled",Complete);
        sourceChanged=Frame("acc-filled",b=>{
            Complete(b);
            using(var both=Image("material-both"))Copy(b,both,new Rectangle(686,555,61,28),686,555);
        });
        var legendary=Frame("acc-filled",b=>{
            using(var high=Image("material-legendary")){
                Copy(b,high,new Rectangle(748,376,116,116),748,376);
                Copy(b,high,new Rectangle(677,617,267,23),677,617);
            }
        });
        result=Frame("acc-bag",b=>{
            using(var items=Image("acc-filled"))Copy(b,items,new Rectangle(748,376,36,36),788,416);
            b.SetPixel(806,434,Color.Lime); // distinct from the original eight items
        });
        Reset(false);
        Check(!(bool)Run("SynthesizeAccessories")&&reads==0&&clicks==0,"disabled accessories leave the cube untouched");
        Reset();scene=Frame("only-bag");
        Check(!Ready(scene)&&!Ready(menu)&&!Ready(Frame("material-bag")),"sword, menu and materials are not accessories");
        Setup("ConfigureAccessories",robot);
        Check(scene==idle&&clicks==2&&Ready(idle)&&Ready(Frame("acc-hover")),"select accessories from equipment and verify bag source");
        Check(!Approved(Frame("acc-filled"))&&Approved(full),"eight rare accessories rejected, complete matching recipe accepted");
        Check(!Ready(sourceChanged)&&!Approved(sourceChanged),"warehouse source cannot authorize accessory consumption");
        Check(!Approved(legendary),"legendary inputs rejected even with legendary gear and materials enabled");
        Reset();var complete=full;full=Frame("acc-filled");lastMessage="";
        Check(!(bool)Run("FillAccessoryBatch",Cube)&&sends==0&&Pending()==null&&lastMessage.Contains("已填 8/9，还差 1 件"),
              "report eight filled slots and one missing without submitting");
        full=complete;
        Reset();wrongItem=true;
        Check(!(bool)Run("FillAccessoryBatch",Cube)&&sends==0&&Pending()==null,"material tooltip cannot authorize an accessory recipe");
        Reset();late=true;
        try {Run("FillAccessoryBatch",Cube);}
        catch(TargetInvocationException ex){if(ex.InnerException.Message!="click rejected")throw;}
        Check(fills==1&&sends==0&&Pending()==null,"source change at submission cancels the batch");
        Reset();
        Check((bool)Run("FillAccessoryBatch",Cube)&&Completed(),"actual rare tooltip wins over equipped higher quality, one independent pickup");
        Reset();disconnected=true;
        try {Run("FillAccessoryBatch",Cube);throw new Exception("expected server interruption");}
        catch(TargetInvocationException ex){if(ex.InnerException.GetType()!=app.GetType("RetryableOperationException"))throw;}
        Check(Pending()!=null&&sends==1&&takes==0&&Count("AccessoryCrafted")==0,"pending accessory result is not counted on send");
        Check(!(bool)Run("SynthesizeAccessories")&&fills==1,"pending result prevents a second fill");
        disconnected=false;Run("ResolvePendingCraft");
        Check(Completed(),"server recovery verifies one pickup without a second submission");
        Console.WriteLine(checks+" accessory synthesis checks passed");
    }
    static int Main(string[] args)
    {
        folder=args[1];
        if(!File.Exists(Path.Combine(folder,"v140-acc-filled.png"))){Console.WriteLine("SKIP missing accessory captures");return 0;}
        try{Replay(args[0]);return 0;}catch(Exception e){Console.Error.WriteLine(e.GetBaseException());return 1;}
    }
}
