using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Run the production material checks, OCR, cancellation and result pickup
// against recorded frames, without invoking the input or game capture bridges.
public static class MaterialSynthesisRegression
{
    const BindingFlags All=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public;
    static Assembly app;
    static string folder;
    static object robot, session, vision, scene, full, idle, result, gear, bag, menu, mixed;
    static int reads, fills, sends, takes, slot, checks;
    static string lastMessage;
    public static void Log(string line) { lastMessage=line; }
    static bool cancel, late, wrongText, pauseAtPickup, serverRetry;
    static string sampleTooltip;
    static Point cube=new Point(650,240);
    static object Field(object o,string n) { return o.GetType().GetField(n,All).GetValue(o); }
    static object Pending() { return session.GetType().GetProperty("PendingCraft",All).GetValue(session,null); }
    static object Run(string name,params object[] args) { return robot.GetType().GetMethod(name,All).Invoke(robot,args); }
    static void Check(bool value,string name)
    {
        if(!value)throw new Exception(name);
        checks++;Console.WriteLine("PASS "+name);
    }
    static void Hook(TypeDefinition type,string name,string target,params int[] indexes)
    {
        var method=type.Methods.Single(m=>m.Name==name);
        method.Body=new Mono.Cecil.Cil.MethodBody(method);
        var il=method.Body.GetILProcessor();
        foreach(int index in indexes)il.Emit(OpCodes.Ldarg,method.Parameters[index]);
        if(target!=null)il.Emit(OpCodes.Call,method.Module.ImportReference(typeof(MaterialSynthesisRegression).GetMethod(target)));
        if(name=="See")il.Emit(OpCodes.Castclass,method.ReturnType);
        il.Emit(OpCodes.Ret);
    }
    static object Frame(string name,Action<Bitmap> change=null)
    {
        using(var bmp=new Bitmap(Path.Combine(folder,"v140-"+name+".png"))) {
            if(change!=null)change(bmp);
            return vision.GetType().GetMethod("Inspect",All).Invoke(vision,new[]{bmp});
        }
    }
    public static object See()
    {
        if(++reads>90)throw new Exception("results stalled");
        if(serverRetry && sends==1 && takes==0)
            throw (Exception)Activator.CreateInstance(app.GetType("RetryableOperationException"),All,null,
                new object[]{"游戏服务器无响应，等待游戏重连后继续核对结果。"},null);
        return scene;
    }
    public static void Move(Point p)
    {
        slot=(p.Y-394)/40*3+(p.X-766)/40;
    }
    public static Bitmap Capture()
    {
        if(sampleTooltip!=null)return new Bitmap(Path.Combine(folder,"v140-material-"+sampleTooltip+".png"));
        return new Bitmap(Path.Combine(folder,wrongText ? "v140-only-bag.png" : "v140-material-slot"+slot+".png"));
    }
    public static void Click(Point point,bool right,Func<bool> guard,bool before,Action sending)
    {
        if(guard==null)throw new Exception("no guard");
        if(point==new Point(745,530)) {
            if(right||before||!guard())throw new Exception("bad material fill guard");
            fills++; scene=full;return;
        }
        if(point==new Point(879,530)) {
            if(late)scene=bag;
            if(right||before||!guard())throw new InvalidOperationException("submit rejected");
            sending();sends++;scene=result;
            if(cancel)throw new OperationCanceledException();
            return;
        }
        if(point==new Point(806,434)) {
            if(!right||!guard())throw new Exception("bad material result guard");
            sending();takes++;scene=idle;
            if(pauseAtPickup)throw new OperationCanceledException();
            return;
        }
        throw new Exception("unexpected input "+point);
    }
    static void Reset()
    {
        session=Activator.CreateInstance(app.GetType("WorkSession"),true);
        session.GetType().GetField("MaterialGrades",All).SetValue(session,new[]{true,true,true,true});
        robot=Activator.CreateInstance(app.GetType("GameRobot"),All,null,new object[]{new bool[9],false,
            CancellationToken.None,new Action<string>(s=>{}),session,true,false,null,false},null);
        scene=idle;reads=fills=sends=takes=0;cancel=late=wrongText=pauseAtPickup=serverRetry=false;sampleTooltip=null;
    }
    static bool Approved(object sample)
    {
        object[] args={sample,cube,null,null};
        return Run("MaterialGuard",args)==null;
    }
    static void Replay(string file)
    {
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MaterialFlow.exe");
        using(var code=AssemblyDefinition.ReadAssembly(file)) {
            var type=code.MainModule.GetType("GameRobot");
            Hook(type,"See","See");Hook(type,"Capture","Capture");Hook(type,"Move","Move",0);
            Hook(type,"Click","Click",0,1,2,3,4);
            Hook(type,"Say","Log",0);
            foreach(var n in new[]{"Park","Proof","Wait"})Hook(type,n,null);
            code.Write(path);
        }
        app=Assembly.LoadFrom(path);
        vision=Activator.CreateInstance(app.GetType("Recognition"),true);
        idle=Frame("material-both");full=Frame("material-filled");gear=Frame("only-bag");
        bag=Frame("material-bag");menu=Frame("category-menu");
        result=Frame("material-result");
        mixed=Frame("material-filled",b=>{
            using(var tile=b.Clone(new Rectangle(25,420,36,36),b.PixelFormat))
            using(var g=Graphics.FromImage(b))g.DrawImageUnscaled(tile,748,376);
        });
        Reset();Check(Approved(full),"nine matching material slots and corresponding recipe");
        Check(!Approved(gear)&&!Approved(menu)&&!Approved(bag)&&!Approved(idle)&&!Approved(mixed),"wrong source, category, missing or mixed ingredients denied");
        var recog=app.GetType("Recognition");
        var material=recog.GetMethod("IsMaterial",All);
        Check((bool)material.Invoke(null,new object[]{"蝎子毒刺\n罕见级\n0 雌 刻 材 料"}) &&
            !(bool)material.Invoke(null,new object[]{"蝎子毒刺长剑\n罕见级\n0 雌 刻 材 料"}),
            "exact scorpion sting title survives misread category without accepting a weapon suffix");
        if(File.Exists(Path.Combine(folder,"v140-material-sting.png"))) {
            Reset();sampleTooltip="sting";
            string sting=(string)Run("HoverTextCore",new Rectangle(748,376,36,36),false,4);
            Check((bool)material.Invoke(null,new object[]{sting}) &&
                recog.GetMethod("TooltipGrade",All).Invoke(null,new object[]{sting}).ToString()=="Uncommon",
                "recorded scorpion sting is an uncommon carving material");
            Reset();
        }
        Check((bool)material.Invoke(null,new object[]{"木 乃 伊 绷 带\n传奇级\n雌刻材料"}) &&
            !(bool)material.Invoke(null,new object[]{"木乃伊绷带长剑\n传奇级\n雌刻材料"}),
            "only the exact bandage title identifies a material with a misread caption");
        string bandage=Path.Combine(folder,"v140-material-bandage.png");
        if(File.Exists(bandage)) {
            Reset();sampleTooltip="bandage";
            string text=(string)Run("HoverTextCore",new Rectangle(788,376,36,36),false,4);
            Check((bool)material.Invoke(null,new object[]{text}) &&
                recog.GetMethod("TooltipGrade",All).Invoke(null,new object[]{text}).ToString()=="Legendary",
                "slot two bandage is a legendary carving material");
            Check(!(bool)Run("FillMaterialBatch",cube)&&sends==0,"legendary bandage cannot authorize uncommon recipe");
            foreach(string change in new[]{"unknown title","wrong icon","missing caption"}) {
                using(var image=new Bitmap(bandage)) {
                    using(var g=Graphics.FromImage(image)) {
                        g.FillRectangle(Brushes.Black,681,278,28,16); // hide the last two title characters
                        if(change=="wrong icon")g.FillRectangle(Brushes.Black,624,330,1,1);
                        if(change=="missing caption")g.FillRectangle(Brushes.Black,635,325,54,15);
                    }
                    bool identified=false;
                    try {
                        string read=(string)recog.GetMethod("ReadSelectedTooltipCore",All).Invoke(null,
                            new object[]{image,CancellationToken.None,false,4});
                        identified=(bool)material.Invoke(null,new object[]{read});
                    }
                    catch(TargetInvocationException e) {
                        if(e.InnerException.Message!="未能读清材料类别。")throw;
                    }
                    Check(identified==(change=="unknown title"),"carving requires icon and exact category line: "+change);
                }
            }
            Reset();
        } else Console.WriteLine("SKIP missing material bandage fixture");
        using(var changed=new Bitmap(Path.Combine(folder,"v140-material-filled.png"))) {
            changed.SetPixel(843,569,Color.White);
            Check(!Approved(recog.GetMethod("Inspect",All).Invoke(vision,new[]{changed})),
                "a mode change after material autofill blocks the batch");
        }
        var gradeType=app.GetType("Grade");
        var allowed=recog.GetMethod("IsAllowed",All);
        Check(Enum.GetValues(gradeType).Cast<object>().All(g=>
            (bool)allowed.Invoke(null,new[]{Field(session,"MaterialGrades"),g})==
            new[]{"Common","Uncommon","Rare","Legendary"}.Contains(g.ToString())),
            "all four material choices still exclude immortal and higher grades");
        session.GetType().GetField("MaterialGrades",All).SetValue(session,Enumerable.Repeat(true,9).ToArray());
        Check(!Approved(full),"equipment permissions cannot be reused as material permissions");
        Reset();
        var rare=Frame("material-rare");
        var legendary=Frame("material-legendary");
        Check(Approved(rare)&&Approved(legendary),"captured rare and legendary material recipes accepted");
        var immortal=Frame("material-immortal");
        Check(!Approved(immortal),"real nine-slot immortal material recipe is never eligible");
        var original=full;full=immortal;lastMessage="";
        Check(!(bool)Run("FillMaterialBatch",cube)&&sends==0&&Pending()==null&&lastMessage.Contains("不朽级，按设置保留"),
            "protected recipe explains the skip without submitting");
        full=Frame("material-immortal",b=>b.SetPixel(740,622,Color.Lime));scene=idle;lastMessage="";
        Check(!(bool)Run("FillMaterialBatch",cube)&&sends==0&&lastMessage.Contains("未读清高品质配方"),
            "changed recipe cannot reuse confirmed immortal label");
        full=original;Reset();
        var grades=(bool[])Field(session,"MaterialGrades");
        grades[3]=false;
        Check(!Approved(legendary)&&Approved(rare),"deselecting legendary only blocks the legendary recipe");
        grades[2]=false;
        Check(!Approved(rare)&&Approved(full),"deselecting rare preserves uncommon");
        grades[1]=false;
        Check(!Approved(full),"unselected material quality cannot be submitted");
        Array.Clear((bool[])Field(session,"MaterialGrades"),0,4);
        Check(!(bool)Run("SynthesizeMaterials")&&reads==0,"disabled material mode does not touch the cube");
        Reset();Check((bool)Run("FillMaterialBatch",cube)&&fills==1&&sends==1&&takes==1&&Pending()==null&&
            (int)Field(session,"MaterialCrafted")==1&&(int)Field(session,"Crafted")==0,"real material OCR, one submission, one pickup, separate counts");
        Reset();late=true;
        try{Run("FillMaterialBatch",cube);throw new Exception("late source swap submitted");}
        catch(TargetInvocationException e){if(e.InnerException.Message!="submit rejected")throw;}
        Check(sends==0&&Pending()==null,"changed source under submit blocked");
        Reset();wrongText=true;
        Check(!(bool)Run("FillMaterialBatch",cube)&&sends==0,"missing material caption prevents submission");
        foreach(string item in new[]{"blood","fang"}) {
            Reset();sampleTooltip=item;
            string text=(string)Run("HoverTextCore",new Rectangle(748,376,36,36),false,4);
            Check((bool)recog.GetMethod("IsMaterial",All).Invoke(null,new object[]{text})&&
                recog.GetMethod("TooltipGrade",All).Invoke(null,new object[]{text}).ToString()=="Rare",
                "isolated title and grade identify rare material despite corrupted full OCR: "+item);
            Check(!(bool)Run("FillMaterialBatch",cube)&&sends==0,"rare tooltip cannot authorize an uncommon recipe: "+item);
        }
        Reset();sampleTooltip="inscription";
        string scroll=(string)Run("HoverTextCore",new Rectangle(748,376,36,36),false,4);
        Check((bool)recog.GetMethod("IsMaterial",All).Invoke(null,new object[]{scroll})&&
            recog.GetMethod("TooltipGrade",All).Invoke(null,new object[]{scroll}).ToString()=="Uncommon",
            "long inscription effects list preserves material identity and uncommon grade");
        foreach(string phase in new[]{"submit","pickup","server retry"}) {
            Reset();cancel=phase=="submit";pauseAtPickup=phase=="pickup";serverRetry=phase=="server retry";
            try{Run("FillMaterialBatch",cube);throw new Exception("expected interruption");}
            catch(TargetInvocationException e){
                if(serverRetry ? e.InnerException.GetType()!=app.GetType("RetryableOperationException") : !(e.InnerException is OperationCanceledException))throw;
            }
            Check(Pending()!=null&&sends==1&&takes==(pauseAtPickup?1:0)&&(int)Field(session,"MaterialCrafted")==0,phase+" retains pending material batch");
            Check(!(bool)Run("SynthesizeMaterials")&&fills==1,phase+" blocks new batches until resolved");
            cancel=pauseAtPickup=serverRetry=false;Run("ResolvePendingCraft");
            Check(sends==1&&takes==1&&Pending()==null&&(int)Field(session,"MaterialCrafted")==1,phase+" resume verifies the same batch without resubmitting");
        }
        Console.WriteLine(checks+" material synthesis checks passed");
    }
    static int Main(string[] args)
    {
        folder=args[1];
        if(!File.Exists(Path.Combine(folder,"v140-material-slot0.png"))) {Console.WriteLine("SKIP missing material OCR fixtures");return 0;}
        try {Replay(args[0]);return 0;}catch(Exception e){Console.WriteLine(e.GetBaseException());return 1;}
    }
}
