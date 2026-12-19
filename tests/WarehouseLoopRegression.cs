using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Run only from the sandbox created by RunWarehouseTests.ps1. The copied app has no
// game input, window capture, OCR, sleep or log writer. Its real deposit loop and
// its two pre-click guards run against synthetic scenes and the saved tab strip.
public static class WarehouseLoopRegression
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static Assembly app;
    static Type robotType, sceneType, pixelsType, routeType;
    static object robot, session;
    static Bitmap page1, page2, page3, inactiveThree;
    static bool threeAvailable;
    static readonly Point stash = new Point(0,0), hero = new Point(340,0);
    static int page, fullPage, leftClicks, blocked, checks;
    static bool hideSecond, ignoreSwitch, changeItem, switchBeforeTransfer, switchAfterTransfer;
    static bool[] occupied;
    static readonly List<string> deposits = new List<string>();
    static readonly List<string> logs = new List<string>();
    static readonly string[] texts = { "古树树液\n制作材料", "中级头盔\n传奇级\n防御力 19" };
    static Rectangle Bag(int i) { return new Rectangle(hero.X+21+i*40,216,36,36); }
    static void Set(object o,string field,object v) { o.GetType().GetField(field,Any).SetValue(o,v); }
    static object New(Type t,params object[] args) { return Activator.CreateInstance(t,Any,null,args,null); }
    static void Check(bool v,string label) { if(!v) throw new Exception(label + " | deposits=" + string.Join(",",deposits) + " | " + string.Join("; ",logs)); checks++; Console.WriteLine("PASS " + label); }

    // The real configuration implementation is used with an isolated per-run ini path.
    public static string SettingsPath() { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"warehouse-test.ini"); }
    public static object ReadScene()
    {
        using(var bmp = new Bitmap(650,420)) {
            using(var g = Graphics.FromImage(bmp)) {
                g.Clear(Color.Black);
                g.DrawImageUnscaled(page==1 ? page1 : (page==2 ? page2 : page3),12,50);
                if(threeAvailable && page!=3)g.DrawImageUnscaled(inactiveThree,86,52);
                if(hideSecond) g.FillRectangle(Brushes.Black,50,50,35,35);
                if(fullPage==page) g.FillRectangle(Brushes.DimGray,18,97,282,282);
                for(int i=0;i<occupied.Length;i++)
                    if(occupied[i]) g.FillRectangle(changeItem && leftClicks>0 ? Brushes.Plum : (i==1?Brushes.DarkRed:Brushes.DimGray),Bag(i));
            }
            object scene=New(sceneType,New(pixelsType,bmp));
            Set(scene,"Hero",hero); Set(scene,"Stash",stash); Set(scene,"InventoryGridKnown",true);
            return scene;
        }
    }
    public static string Hover(Rectangle slot) { return texts[Array.FindIndex(new[]{Bag(0),Bag(1)}, r=>r==slot)]; }
    public static void Log(string s) { logs.Add(s); }
    public static void Click(Point point,bool right,Func<bool> guard)
    {
        if(right && switchBeforeTransfer) page=3-page;
        if(guard==null) throw new Exception("No pre-click guard");
        if(!guard()) { blocked++; throw new InvalidOperationException("SIMULATED click guard declined"); }
        if(!right) {
            int target=point==new Point(32,70)?1:point==new Point(68,70)?2:point==new Point(104,70)?3:0;
            if(target==0) throw new Exception("unexpected tab click " + point);
            leftClicks++;
            if(!ignoreSwitch) page=target;
            return;
        }
        int idx=Array.FindIndex(new[]{Bag(0),Bag(1)},r=>r.Contains(point));
        if(idx<0 || !occupied[idx]) throw new Exception("unexpected inventory click " + point);
        deposits.Add(idx+"->"+page); occupied[idx]=false; if(switchAfterTransfer) page=3-page;
    }

    static void Reset(bool material,bool equip,int start=1)
    {
        page=start;fullPage=leftClicks=blocked=0;
        hideSecond=ignoreSwitch=changeItem=switchBeforeTransfer=switchAfterTransfer=false;
        occupied=new[]{material,equip};deposits.Clear();logs.Clear();
        robot=FormatterServices.GetUninitializedObject(robotType);
        session=New(app.GetType("WorkSession",true));
        Set(robot,"session",session);Set(robot,"storeMaterials",true);Set(robot,"allowed",new bool[9]);
        routeType.GetMethod("Reset",Any).Invoke(null,null);
    }
    static void RunLoop(bool allowGuardException=false)
    {
        try { robotType.GetMethod("StoreVisiblePage",Any).Invoke(robot,null); }
        catch(TargetInvocationException ex) {
            if(!allowGuardException || ex.InnerException.Message != "SIMULATED click guard declined") throw;
        }
    }
    static void Frames(string fixtures)
    {
        page1=new Bitmap(Path.Combine(fixtures,"numbered-tabs.png"));
        page2=new Bitmap(Path.Combine(fixtures,"numbered-tabs-page2.png"));
        page3=new Bitmap(Path.Combine(fixtures,"numbered-tabs-page3.png"));
        inactiveThree=new Bitmap(36,35);
        using(var g=Graphics.FromImage(inactiveThree))g.DrawImageUnscaled(page3,-74,2);
        for(int y=0;y<35;y++)for(int x=0;x<36;x++)if(Math.Abs(inactiveThree.GetPixel(x,y).R-198)<=8 && Math.Abs(inactiveThree.GetPixel(x,y).G-130)<=8 && Math.Abs(inactiveThree.GetPixel(x,y).B-29)<=8)inactiveThree.SetPixel(x,y,Color.FromArgb(145,88,17));
    }

    static void TestTooltipTargets(string fixtures, Type rules)
    {
        var locate=app.GetType("Recognition").GetMethod("TooltipBodies",Any,null,new[]{pixelsType},null);
        var select=rules.GetMethod("StoragePanel",Any);
        string material=Path.Combine(fixtures,"..","synthesis","uncommon-material-tooltip.png");
        if(File.Exists(material))
        using(var crop=new Bitmap(material))
        using(var frame=new Bitmap(crop.Width+16,crop.Height+16))
        {
            // This fixture is cropped to the tooltip body. Restore the outer border.
            using(var g=Graphics.FromImage(frame))
            {
                g.Clear(Color.FromArgb(72,75,75));
                g.DrawImageUnscaled(crop,8,8);
            }
            var body=new Rectangle(8,8,crop.Width,crop.Height);
            var panels=new List<Rectangle>{body};
            Check((Rectangle)select.Invoke(null,new object[]{frame,panels})==body,"single material action preserved");
            var text=routeType.GetMethod("ReadTarget",Any).Invoke(null,
                new object[]{frame,panels,System.Threading.CancellationToken.None});
            Check((bool)app.GetType("Recognition").GetMethod("IsMaterial",Any).Invoke(null,new[]{text}),
                "single material remains a material after reading the target");
        }
        foreach(string name in new[]{"target-left","target-right","target-helm","v140-common","v140-high","v140-rare","v140-equipped-left"})
        {
            string file=Path.Combine(fixtures,name+".png");
            if(!File.Exists(file)) { Console.WriteLine("SKIP missing local "+name);continue; }
            using(var frame=new Bitmap(file))
            {
                var bodies=(List<Rectangle>)locate.Invoke(null,new[]{New(pixelsType,frame)});
                bool right=name=="target-right" || name=="v140-equipped-left";
                var target=bodies[right ? 1 : 0];
                Func<Rectangle> selected=()=> (Rectangle)select.Invoke(null,new object[]{frame,bodies});
                Check(!target.IsEmpty && selected()==target,name+" picks the backpack tooltip");
                if(!name.StartsWith("v140-"))continue;
                var equipped=bodies[right ? 0 : 1];
                bodies.Reverse();
                Check(selected()==target,name+" ignores enumeration order");
                Check(((Rectangle)select.Invoke(null,new object[]{frame,new List<Rectangle>{equipped}})).IsEmpty,
                    name+" never treats a lone comparison as a backpack item");
                if(!right)
                {
                    var text=(string)routeType.GetMethod("ReadTarget",Any).Invoke(null,
                        new object[]{frame,bodies,System.Threading.CancellationToken.None});
                    Check(text==(name=="v140-rare" ? "稀有级" : "普通级") && !(bool)routeType.GetMethod("CachedEquipmentAllowed",Any).Invoke(null,new object[]{text}),
                        name+" low equipment excluded even when the worn item has higher grade");
                }
                var clipped=new Rectangle(equipped.X,equipped.Y,equipped.Width,equipped.Height-60);
                Check(((Rectangle)select.Invoke(null,new object[]{frame,new List<Rectangle>{target,clipped}})).IsEmpty,
                    name+" clipped comparison refused");
                using(var g=Graphics.FromImage(frame))
                    g.FillRectangle(Brushes.Black,target.Left+14,target.Bottom-60,14,16);
                Check(selected().IsEmpty,name+" missing backpack marker refused");
                using(var fresh=new Bitmap(file))
                using(var g=Graphics.FromImage(frame))
                {
                    g.DrawImageUnscaled(fresh,0,0);
                    g.FillRectangle(Brushes.Black,equipped.Left+65,equipped.Bottom-60,90,16);
                }
                Check(selected().IsEmpty,name+" obscured EQUIPPED refused");
            }
        }
    }

    static void StubRobot(TypeDefinition type,string name,string f,params int[] args)
    {
        var m=type.Methods.Single(x=>x.Name==name);
        m.Body=new Mono.Cecil.Cil.MethodBody(m);var il=m.Body.GetILProcessor();
        foreach(int i in args) il.Emit(OpCodes.Ldarg,m.Parameters[i]);
        if(f!=null) il.Emit(OpCodes.Call,m.Module.ImportReference(typeof(WarehouseLoopRegression).GetMethod(f)));
        if(name=="See" || name=="NeedHero") il.Emit(OpCodes.Castclass,m.ReturnType);
        il.Emit(OpCodes.Ret);
    }
    static void WriteCopy(string input,string output,Action<AssemblyDefinition> edit)
    {
        using(var a=AssemblyDefinition.ReadAssembly(input)) {edit(a);a.Write(output);}
    }
    static int Main(string[] args) { try { return Replay(args); } catch(Exception e) { while(e!=null) { Console.Error.WriteLine(e.GetType().Name+" "+e.Message);e=e.InnerException; } return 1; } }
    static int Replay(string[] args)
    {
        string source=args[0], fixtures=args[1], temp=AppDomain.CurrentDomain.BaseDirectory;
        string oldApp=Path.Combine(source,"TaskbarHero挂机助手.exe"), newApp=Path.Combine(temp,"ReplayApp.exe");
        WriteCopy(oldApp,newApp,delegate(AssemblyDefinition a) {
            var r=a.MainModule.Types.Single(t=>t.Name=="GameRobot");
            var run=r.Methods.Single(m=>m.Name=="Run");
            var store=r.Methods.Single(m=>m.Name=="StoreWanted");
            var runCalls=run.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>().ToList();
            var scan=r.Methods.Single(m=>m.Name=="ScanInventory");
            var visitsPage=store.Body.Instructions.Any(i=>i.Operand==scan) && scan.Body.Instructions.Where(i=>i.OpCode==OpCodes.Ldftn)
                .Select(i=>((MethodReference)i.Operand).Resolve())
                .Any(m=>m.Body.Instructions.Select(i=>i.Operand).OfType<MethodReference>()
                    .Any(c=>c.DeclaringType.FullName==r.FullName && c.Name=="StoreVisiblePage"));
            Check(visitsPage && runCalls.Any(c=>c.FullName==store.FullName) &&
                new[]{"Reset","AllDeferred"}.All(name=>runCalls.Any(c=>c.DeclaringType.Name=="WarehouseRouting" && c.Name==name)),
                "released automation entry reaches tested deposit loop and routing state checks");
            foreach (string n in new[]{"CloseCube","EnsureStash","Wait","Park","Proof"}) StubRobot(r,n,null);
            StubRobot(r,"NeedHero","ReadScene");StubRobot(r,"See","ReadScene");StubRobot(r,"Say","Log",0);
            StubRobot(r,"HoverText","Hover",0);StubRobot(r,"HoverTextCore","Hover",0);StubRobot(r,"ReadWarehouseTarget","Hover",0);StubRobot(r,"Click","Click",0,1,2);
        });
        const string rules="TaskbarHeroItemRules.dll";
        WriteCopy(Path.Combine(source,rules),Path.Combine(temp,rules),delegate(AssemblyDefinition a) {
            var s=a.MainModule.Types.Single(t=>t.Name=="WarehouseSettings");var ctor=s.Methods.Single(m=>m.Name==".cctor");
            var first=ctor.Body.Instructions.First(i=> i.OpCode==OpCodes.Newobj && ((MethodReference)i.Operand).DeclaringType.Name=="WarehousePreferences");
            var il=ctor.Body.GetILProcessor();while(ctor.Body.Instructions[0]!=first)il.Remove(ctor.Body.Instructions[0]);
            il.InsertBefore(first,il.Create(OpCodes.Call,a.MainModule.ImportReference(typeof(WarehouseLoopRegression).GetMethod("SettingsPath"))));
        });
        File.WriteAllLines(SettingsPath(),new[]{"equipment=1","materials=2"});
        app=Assembly.LoadFrom(newApp);
        AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){return new AssemblyName(e.Name).Name==app.GetName().Name?app:null;};
        robotType=app.GetType("GameRobot",true);sceneType=app.GetType("Scene",true);pixelsType=app.GetType("Pixels",true);
        routeType=app.GetType("WarehouseRouting",true);
        Frames(fixtures);
        try {
            Reset(true,true);RunLoop();
            Check(deposits.SequenceEqual(new[]{"0->2","1->1"}) && leftClicks==2,"material and equipment use separately selected pages");
            Check((int)session.GetType().GetField("StoredMaterials",Any).GetValue(session)==1 && (int)session.GetType().GetField("Stored",Any).GetValue(session)==1,"original loop confirms and counts both items");
            Reset(true,false,2);RunLoop();Check(deposits.SequenceEqual(new[]{"0->2"}) && leftClicks==0,"already on target, no tab click");
            Reset(true,false,3);RunLoop();Check(deposits.SequenceEqual(new[]{"0->2"}) && leftClicks==1,"starting on three transfers material only after switching to two");
            Reset(false,true,3);RunLoop();Check(deposits.SequenceEqual(new[]{"1->1"}) && leftClicks==1,"starting on three transfers equipment only after switching to one");
            Reset(true,false,3);ignoreSwitch=true;RunLoop();Check(deposits.Count==0 && leftClicks==1,"unconfirmed switch from page three blocks transfer");
            Reset(true,false);hideSecond=true;RunLoop();Check(deposits.Count==0 && leftClicks==0,"missing target stays in inventory");
            Reset(true,false);ignoreSwitch=true;RunLoop();Check(deposits.Count==0 && leftClicks==1,"tab click without destination confirmation never transfers");
            Reset(true,false);changeItem=true;RunLoop();Check(deposits.Count==0 && leftClicks==1,"changed source after tab click stays in inventory");
            Reset(true,false);switchBeforeTransfer=true;RunLoop(true);Check(deposits.Count==0 && blocked==1,"wrong page in final right-click guard blocks transfer");
            Reset(true,true);fullPage=2;RunLoop();Check(deposits.SequenceEqual(new[]{"1->1"}) && occupied[0],"full material page leaves material and still deposits equipment");
            Check(!(bool)routeType.GetMethod("AllDeferred",Any).Invoke(null,new object[]{true}),"outer loop is not blocked by one full page");
            Reset(true,false);switchAfterTransfer=true;
            bool uncertain=false;
            try {RunLoop();} catch(TargetInvocationException ex) {uncertain=ex.InnerException.GetType().Name=="RetryableOperationException";}
            Check(uncertain && deposits.Count==1 && (int)session.GetType().GetField("StoredMaterials",Any).GetValue(session)==0,"changed result page does not increment the confirmed count");
            var settings=AppDomain.CurrentDomain.GetAssemblies().Single(a=>a.GetName().Name=="TaskbarHeroItemRules").GetType("WarehouseSettings",true);
            TestTooltipTargets(fixtures,settings.Assembly.GetType("CorrosionTooltipEvidence",true));
            var prefs=settings.GetField("Current",Any).GetValue(null);
            prefs.GetType().GetMethod("Save",Any,null,new[]{typeof(int),typeof(int)},null).Invoke(prefs,new object[]{2,1});
            Reset(true,true,2);RunLoop();Check(deposits.SequenceEqual(new[]{"0->1","1->2"}),"swapped mapping reverses both routes");
            prefs.GetType().GetMethod("Save",Any,null,new[]{typeof(int),typeof(int)},null).Invoke(prefs,new object[]{2,2});
            Reset(true,true);RunLoop();Check(deposits.SequenceEqual(new[]{"0->2","1->2"}) && leftClicks==1,"both categories can share one warehouse");
            threeAvailable=true;
            prefs.GetType().GetMethod("Save",Any,null,new[]{typeof(int),typeof(int)},null).Invoke(prefs,new object[]{3,3});
            Reset(true,true);RunLoop();Check(deposits.SequenceEqual(new[]{"0->3","1->3"}) && leftClicks==1,"both categories can select warehouse three");
            Reset(true,false);fullPage=3;RunLoop();Check(deposits.Count==0 && occupied[0],"full third warehouse preserves backpack item");
            Reset(true,false);ignoreSwitch=true;RunLoop();Check(deposits.Count==0 && leftClicks==1,"unconfirmed switch to warehouse three blocks transfer");
            Console.WriteLine(checks+" warehouse loop scenarios passed");return 0;
        } finally {page1.Dispose();page2.Dispose();page3.Dispose();inactiveThree.Dispose();}
    }
}
