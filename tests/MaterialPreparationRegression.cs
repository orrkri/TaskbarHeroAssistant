using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Replay the real category and source checks, replacing only game input and frames.
public static class MaterialPreparationRegression
{
    const BindingFlags All=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static Assembly app;
    static Type preparation;
    static string folder;
    static object robot, session, vision, scene, gear, menu, hover, bag, both, selected, filled;
    static object onHover;
    static Point cube=new Point(650,240);
    static int checks, clicks, reads;
    static bool noSelection, noSource;

    static object Field(object value,string name) { return value.GetType().GetField(name,All).GetValue(value); }
    static object Frame(string name,Action<Bitmap> change=null)
    {
        using(var b=new Bitmap(Path.Combine(folder,"v140-"+name+".png"))) {
            if(change!=null)change(b);
            return vision.GetType().GetMethod("Inspect",All).Invoke(vision,new object[]{b});
        }
    }
    static void Check(bool ok,string name)
    {
        if(!ok)throw new Exception(name);
        checks++; Console.WriteLine("PASS "+name);
    }
    static void Stub(TypeDefinition robotType,string name,string action,params int[] args)
    {
        var method=robotType.Methods.Single(m=>m.Name==name);
        method.Body=new Mono.Cecil.Cil.MethodBody(method);
        var il=method.Body.GetILProcessor();
        foreach(int i in args)il.Emit(OpCodes.Ldarg,method.Parameters[i]);
        if(action!=null)il.Emit(OpCodes.Call,method.Module.ImportReference(typeof(MaterialPreparationRegression).GetMethod(action)));
        if(name=="See")il.Emit(OpCodes.Castclass,method.ReturnType);
        il.Emit(OpCodes.Ret);
    }
    public static object See()
    {
        if(++reads>40)throw new Exception("unbounded material setup");
        return scene;
    }
    public static void Click(Point p,bool right,Func<bool> guard,bool beforeMove)
    {
        if(right || beforeMove || guard==null)throw new Exception("missing post-hover guard");
        if(p==new Point(755,591) && scene==menu)scene=hover;
        if(onHover!=null)scene=onHover;
        if(!guard())throw new Exception("unexpected unguarded rejection");
        clicks++;
        if(p==new Point(812,531))scene=scene==selected ? bag : menu;
        else if(p==new Point(755,591)) { if(!noSelection)scene=bag; }
        else if(p==new Point(716,569)) { if(!noSource)scene=both; }
        else throw new Exception("unexpected click, fill or submit "+p);
    }
    static void Reset(object start)
    {
        clicks=reads=0;noSource=noSelection=false;scene=start;onHover=null;
        session=Activator.CreateInstance(app.GetType("WorkSession"),true);
        robot=FormatterServices.GetUninitializedObject(app.GetType("GameRobot"));
        robot.GetType().GetField("session",All).SetValue(robot,session);
        robot.GetType().GetField("vision",All).SetValue(robot,vision);
    }
    static bool Ready(object s)
    {
        return (bool)preparation.GetMethod("MaterialReady",All).Invoke(null,new[]{robot,s,cube});
    }
    static bool AccessoryReady(object s)
    {
        return (bool)preparation.GetMethod("AccessoryReady",All).Invoke(null,new[]{robot,s,cube});
    }
    static void Overlay(Bitmap b,string sample,Rectangle area)
    {
        using(var original=new Bitmap(Path.Combine(folder,"v140-"+sample+".png")))
        for(int y=area.Top;y<area.Bottom;y++)
        for(int x=area.Left;x<area.Right;x++)b.SetPixel(x,y,original.GetPixel(x,y));
    }
    static void BrightIcons()
    {
        var source=new Rectangle(686,555,61,28);
        var tooltip=new Rectangle(675,529,82,22);
        var accessory=Frame("acc-bright");
        var material=Frame("material-bright");
        Reset(accessory);
        Check(AccessoryReady(accessory)&&AccessoryReady(Frame("acc-bag"))&&!AccessoryReady(material),
            "bright and normal rings accepted with bag only, ingot rejected");
        preparation.GetMethod("ConfigureAccessories",All).Invoke(null,new[]{robot});
        Check(clicks==0,"bright accessory already configured");
        Check(!AccessoryReady(Frame("acc-bright",b=>Overlay(b,"material-both",source))),
            "bright accessory with warehouse source rejected");
        Check(!AccessoryReady(Frame("acc-bright",b=>b.SetPixel(707,530,Color.Magenta))),
            "damaged bright ring rejected");
        var brightBoth=Frame("material-bright",b=>Overlay(b,"material-both",source));
        Check(!Ready(accessory)&&!Ready(material)&&Ready(brightBoth),"bright ingot still needs combined source");
        Check(!Ready(Frame("material-bright",b=>{Overlay(b,"material-both",source);b.SetPixel(708,529,Color.Magenta);})),
            "damaged bright ingot rejected even with correct source");
        Reset(material);
        onHover=Frame("material-bright",b=>Overlay(b,"source-hover",tooltip));
        Check(!Ready(onHover)&&Configure()&&clicks==1&&scene==both,
            "bright ingot under tooltip changes source once and accepts normal icon after parking");
        Reset(material);
        onHover=Frame("material-bright",b=>{Overlay(b,"source-hover",tooltip);b.SetPixel(707,525,Color.Magenta);});
        Check(!Configure()&&clicks==0,"damaged visible tip of bright ingot blocks warehouse switch");
        Reset(material);
        onHover=Frame("material-bag",b=>Overlay(b,"source-hover",tooltip));
        Check(Configure()&&clicks==1&&scene==both,"bright ingot can dim before source hover");
    }
    static bool Configure()
    {
        try { preparation.GetMethod("ConfigureMaterials",All).Invoke(null,new[]{robot}); return true; }
        catch(TargetInvocationException ex) {
            if(ex.InnerException.GetType().Name=="RetryableOperationException" || ex.InnerException is OperationCanceledException)return false;
            throw;
        }
    }
    static void Run(string source)
    {
        string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MaterialReplay.exe");
        using(var copy=AssemblyDefinition.ReadAssembly(source)) {
            var type=copy.MainModule.GetType("GameRobot");
            Stub(type,"See","See"); Stub(type,"Wait",null); Stub(type,"Say",null);
            Stub(type,"Click","Click",0,1,2,3);
            copy.Write(exe);
        }
        app=Assembly.LoadFrom(exe);
        preparation=app.GetType("CubePreparation");
        Check(preparation.GetMethod("ConfigureMaterials",All)!=null,"material configuration is available");
        vision=Activator.CreateInstance(app.GetType("Recognition"),true);
        gear=Frame("only-bag"); menu=Frame("mat-menu"); hover=Frame("mat-menu-hover");
        bag=Frame("material-bag"); both=Frame("material-both"); selected=Frame("category-menu"); filled=Frame("material-filled");
        Reset(gear);
        Check(!Ready(gear) && !Ready(menu) && !Ready(selected) && !Ready(bag),"gear, open menus and backpack-only rejected");
        Check(Ready(both) && Ready(Frame("material-hover")) && Ready(filled),"ingot idle, bright hover and filled backgrounds");
        Check(!Ready(Frame("material-both",b=>b.SetPixel(708,529,Color.Black))),"damaged ingot rejected");
        Check(!Ready(Frame("material-both",b=>b.SetPixel(716,568,Color.Black))),"damaged combined source rejected");
        Check(Configure() && clicks==3 && scene==both,"equipment to materials then include warehouses");
        Reset(menu); Check(Configure() && clicks==2,"already open menu handles hovered material row");
        Reset(selected); Check(Configure() && clicks==2,"already selected material menu closes before source change");
        Reset(bag); Check(Configure() && clicks==1,"bag changes to combined once");
        Reset(both); Check(Configure() && clicks==0,"ready materials receive no clicks");
        Reset(filled); Check(!Configure() && clicks==0,"occupied cube never changed");
        Reset(menu);noSelection=true;Check(!Configure() && clicks==1,"unconfirmed material change never enables warehouse");
        Reset(bag);noSource=true;Check(!Configure() && clicks==1,"unconfirmed warehouse not clicked again");
        Reset(bag);onHover=filled;Check(!Configure() && clicks==0,"late items cancel source change");
        Reset(bag);onHover=gear;Check(!Configure() && clicks==0,"late sword cancels source change");
        Reset(menu);onHover=Frame("mat-menu-hover",b=>b.SetPixel(760,590,Color.Black));
        Check(!Configure() && clicks==0,"changed material label on hover cancels selection");
        Reset(Frame("material-bag",b=>{using(var g=Graphics.FromImage(b))g.FillRectangle(Brushes.Black,686,555,61,28);}));
        Check(!Configure() && clicks==0,"hidden source never enables warehouse");
        Reset(Frame("material-bag",b=>{using(var g=Graphics.FromImage(b))g.FillRectangle(Brushes.Black,722,299,60,22);}));
        Check(!Configure() && clicks==0,"unreadable mode cannot switch source");
        foreach(var name in new[]{"PendingCraft","PendingCorrosion","CubeReturnPending"}) {
            Reset(bag);
            var property=session.GetType().GetProperty(name,All);
            property.SetValue(session,property.PropertyType==typeof(bool)?(object)true:FormatterServices.GetUninitializedObject(property.PropertyType),null);
            Check(!Configure() && clicks==0 && Ready(filled),"setup guards "+name+" without blocking result checks");
        }
        Reset(gear);robot.GetType().GetField("token",All).SetValue(robot,new CancellationToken(true));
        Check(!Configure() && clicks==0,"cancellation prevents configuration");
        if(File.Exists(Path.Combine(folder,"v140-acc-bright.png"))&&File.Exists(Path.Combine(folder,"v140-material-bright.png")))
            BrightIcons();
        else Console.WriteLine("SKIP missing bright accessory and material captures");
        Console.WriteLine(checks+" material preparation checks passed");
    }
    static int Main(string[] args)
    {
        folder=args[1];
        if(!File.Exists(Path.Combine(folder,"v140-material-both.png"))) {
            Console.WriteLine("SKIP missing local material captures");return 0;
        }
        try { Run(args[0]);return 0; }
        catch(Exception e){Console.Error.WriteLine(e.GetBaseException());return 1;}
    }
}
