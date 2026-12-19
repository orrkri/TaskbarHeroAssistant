using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Mono.Cecil;
using Mono.Cecil.Cil;

// Replay real decisions against the captured "INVER FULL" frame. No game input.
// Supply frames and measured space, intercept input and skip the long OCR pass.
public static class PlagueCapacityRegression
{
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    static Assembly app;
    static object robot, vision, both, bag, covered, current, session, filled, result, occupied;
    static object inscription, modeMenu, equipmentMenu, sourceHover, liveBag;
    static int checks, switches, chests, scans, crafts, free, reads;
    static bool ignore, swap, noSpace;
    static object hoverFrame, nextHover;
    static int fills;
    static object Field(object o,string key) { return o.GetType().GetField(key,All).GetValue(o); }
    static void CopyPixels(Bitmap src,Rectangle region,Bitmap dest,int left,int top)
    {
        // Captures from different machines can carry different DPI metadata.
        for(int y=0;y<region.Height;y++)
        for(int x=0;x<region.Width;x++)
            dest.SetPixel(left+x,top+y,src.GetPixel(region.X+x,region.Y+y));
    }
    static void Check(bool condition,string message)
    {
        if (!condition) throw new Exception(message);
        Console.WriteLine("PASS " + message);
        checks++;
    }
    static void Stub(TypeDefinition type,string name,string callback,params int[] args)
    {
        var m=type.Methods.Single(x=>x.Name==name);
        m.Body=new Mono.Cecil.Cil.MethodBody(m);
        var il=m.Body.GetILProcessor();
        foreach(int i in args) il.Emit(OpCodes.Ldarg,m.Parameters[i]);
        if(callback!=null) il.Emit(OpCodes.Call,m.Module.ImportReference(typeof(PlagueCapacityRegression).GetMethod(callback)));
        if(name=="See") il.Emit(OpCodes.Castclass,m.ReturnType);
        il.Emit(OpCodes.Ret);
    }
    static object Inspect(Bitmap b) { return vision.GetType().GetMethod("Inspect",All).Invoke(vision,new[]{b}); }
    public static object See() {
        if (++reads > 80) throw new Exception("unexpected wait for the game");
        if (hoverFrame!=null && current==hoverFrame && nextHover!=null) {
            var first=current; current=nextHover; nextHover=null; return first;
        }
        return current;
    }
    public static void Store() { scans++; }
    public static void Click(Point p,bool right,Func<bool> guard,bool beforeMove,Action sending)
    {
        if (guard==null) throw new Exception("missing click guard");
        if (swap) current=bag;
        if (p==new Point(716,569) && current==both && sourceHover!=null) current=sourceHover;
        if (p==new Point(745,530) && hoverFrame!=null) current=hoverFrame;
        if (!guard()) throw new InvalidOperationException("guard declined");
        if (right) {
            if (p!=new Point(806,434) || current!=result) throw new Exception("unexpected transfer "+p);
            current=bag;
            if (!noSpace) free=8;
        } else if (p==new Point(812,309) && current==inscription) {
            current=modeMenu;
        } else if (p==new Point(762,336) && current==modeMenu) {
            current=both;
        } else if (p==new Point(758,565) && current==equipmentMenu) {
            current=both;
        } else if (p==new Point(716,569)) {
            if (beforeMove) throw new Exception("source not checked after hover");
            switches++;
            if (!ignore) current=sourceHover!=null ? liveBag : bag;
        } else if (p==new Point(745,530)) {
            if (scans!=0 || chests!=0 || (current!=bag && hoverFrame==null) || beforeMove) throw new Exception("unsafe or late autofill");
            fills++;
            current=filled;
        } else if (p==new Point(879,530)) {
            if (current!=filled || sending==null) throw new Exception("unexpected submit");
            sending();
            crafts++;
            current=result;
        } else if (p==new Point(143,745)) {
            if (free<=2 || scans!=0) throw new Exception("chest before capacity or delayed by OCR");
            chests++;
            current=covered;
        } else throw new Exception("unexpected input at "+p);
    }
    static bool Configure()
    {
        try { app.GetType("CubePreparation").GetMethod("Configure",All).Invoke(null,new[]{robot}); return true; }
        catch(TargetInvocationException e) {
            if (!(e.InnerException is InvalidOperationException)) throw;
            return false;
        }
    }
    public static bool Scan(ref int mode)
    {
        object capacity=Field(session,"Capacity");
        var t=capacity.GetType();
        t.GetMethod("BeginScan",All).Invoke(capacity,null);
        t.GetMethod("ObserveFreeSlots",All).Invoke(capacity,new object[]{free});
        t.GetMethod("FinishScan",All).Invoke(capacity,null);
        if (mode==1) mode=2;
        if (mode==0) Store();
        return false;
    }
    static void Reset(bool enabled=true)
    {
        hoverFrame=nextHover=null; fills=0;
        current=both; switches=chests=scans=crafts=free=reads=0; ignore=swap=noSpace=false;
        session=Activator.CreateInstance(app.GetType("WorkSession"),true);
        var options=new bool[9]; options[0]=enabled;
        robot=Activator.CreateInstance(app.GetType("GameRobot"),All,null,
            new object[]{options,false,CancellationToken.None,null,session,true,true,null,false},null);
    }
    static void Process()
    {
        var m=robot.GetType().GetMethod("StoreWanted",All);
        m.Invoke(robot,m.GetParameters().Length==0 ? null : new object[]{true});
    }
    static object Capture(string directory,string name)
    {
        using(var b=new Bitmap(Path.Combine(directory,"v140-"+name+".png")))return Inspect(b);
    }
    static void ReplayMenus(string directory)
    {
        if (!File.Exists(Path.Combine(directory,"v140-inscription.png"))) {
            Console.WriteLine("SKIP local 1.4.0 menu captures"); return;
        }
        inscription=Capture(directory,"inscription");
        modeMenu=Capture(directory,"mode-menu");
        equipmentMenu=Capture(directory,"category-menu");
        sourceHover=Capture(directory,"source-hover");
        liveBag=Capture(directory,"only-bag");
        Reset(); current=inscription;
        var mode=robot.GetType().GetMethod("EnsureCubeMode",All);
        mode.Invoke(robot,new object[]{false});
        Check(current==both && switches==0,"empty inscription diagram changes mode without slot clicks");
        using(var changed=new Bitmap(Path.Combine(directory,"v140-inscription.png"))) {
            foreach(var at in new[]{new Point(766,394),new Point(846,394),new Point(806,474)}) {
                Color original=changed.GetPixel(at.X,at.Y);
                changed.SetPixel(at.X,at.Y,Color.White);
                current=Inspect(changed);
                try { mode.Invoke(robot,new object[]{false});throw new Exception("unexpected mode change"); }
                catch(TargetInvocationException e) {
                    Check(e.InnerException.GetType().Name=="RetryableOperationException","changed inscription slot blocks switch "+at);
                }
                changed.SetPixel(at.X,at.Y,original);
            }
        }
        Reset(); current=equipmentMenu;
        Check(Configure() && switches==1 && current==liveBag,"equipment row and real source hover covering the sword");
        Reset(); current=liveBag;
        Check(Configure() && switches==0,"real bag-only icon remains unchanged");
    }
    static string Guard(object scene)
    {
        return (string)vision.GetType().GetMethod("CubeGuard",All).Invoke(vision,
            new object[]{scene,new bool[9],null,null});
    }
    static void ReplayAutofill(string directory)
    {
        string path=Path.Combine(directory,"v140-autofill-idle.png");
        if (!File.Exists(path)) { Console.WriteLine("SKIP local bright autofill capture"); return; }
        using(var frame=new Bitmap(path))
        using(var hover=new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","equipment_ready.png"))) {
            var idle=Inspect(frame);
            Check(Guard(idle)=="材料不足 9 件","pre-hover bright equipment and bag only");
            // Simulate the hover background while retaining the captured bright sword.
            for (int y=0;y<hover.Height;y++) for(int x=0;x<hover.Width;x++) {
                Color px=frame.GetPixel(698+x,521+y);
                if (px.R>0 && px.B<50) frame.SetPixel(698+x,521+y,hover.GetPixel(x,y));
            }
            var bright=Inspect(frame);
            Reset();current=idle;hoverFrame=bright;Process();
            Check(fills==1 && crafts==1 && chests==1 && scans==1,"bright hover fills once then crafts and opens");
            using(var g=Graphics.FromImage(frame))g.FillRectangle(Brushes.Black,698,521,19,19);
            var hidden=Inspect(frame);
            Reset();current=idle;hoverFrame=hidden;nextHover=bright;Process();
            Check(fills==1 && crafts==1 && chests==1 && scans==1,"one unreadable hover frame retries without rescanning");
            foreach(var bad in new[]{hidden,covered,both,inscription}) {
                if (bad==null) continue;
                Reset(); current=idle; hoverFrame=bad;
                try {Process();throw new Exception("unsafe autofill accepted");}
                catch(TargetInvocationException e) {
                    Check(e.InnerException is InvalidOperationException && fills==0 && crafts==0 && chests==0,
                          "unreadable sword, covered source, stash or wrong mode blocks autofill");
                }
            }
        }
    }
    static int Main(string[] args)
    {
        if (!File.Exists(args[1])) { Console.WriteLine("SKIP missing local 1.4.0 plague capture"); return 0; }
        try { Replay(args); return 0; }
        catch (Exception e) {Console.Error.WriteLine(e.GetBaseException().Message); return 1;}
    }
    static void Replay(string[] args)
    {
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"PlagueReplay.exe");
        using(var copy=AssemblyDefinition.ReadAssembly(args[0])) {
            var robotType=copy.MainModule.GetType("GameRobot");
            Stub(robotType,"See","See"); Stub(robotType,"Say",null); Stub(robotType,"Wait",null);
            Stub(robotType,"Click","Click",0,1,2,3,4); Stub(robotType,"ScanInventory","Scan",0);
            Stub(robotType,"Proof",null);
            copy.Write(path);
        }
        app=Assembly.LoadFrom(path);
        vision=Activator.CreateInstance(app.GetType("Recognition"),true);
        string fixtures=Path.Combine(Path.GetDirectoryName(args[1]),"..","synthesis");
        using (var bmp=new Bitmap(args[1]))
        using (var batch=new Bitmap(Path.Combine(fixtures,"dec03-full.png")))
        using (var output=new Bitmap(Path.Combine(fixtures,"result.png"))) {
            both=Inspect(bmp);
            CopyPixels(bmp,new Rectangle(686,555,60,28),batch,686,555);
            occupied=Inspect(batch);
            // Recenter the same bag from the combined icon; remove the chest and plus sign.
            using(var tile=bmp.Clone(new Rectangle(722,560,18,18),bmp.PixelFormat))
            using(var g=Graphics.FromImage(bmp)) {
                g.FillRectangle(Brushes.DarkSlateGray,690,559,52,20);
                g.DrawImageUnscaled(tile,707,560);
            }
            bag=Inspect(bmp);
            CopyPixels(bmp,new Rectangle(686,555,60,28),batch,686,555);
            filled=Inspect(batch);
            using(var product=(Bitmap)bmp.Clone()) {
                CopyPixels(output,new Rectangle(144,210,36,36),product,788,416);
                result=Inspect(product);
            }
            using(var g=Graphics.FromImage(bmp)) {
                g.FillRectangle(Brushes.Black,711,563,10,11);
                g.FillRectangle(Brushes.Black,110,720,64,50);
            }
            covered=Inspect(bmp);
        }
        Reset(); Check(Configure() && switches==1 && current==bag,"switch from stash plus bag to bag only once");
        Reset(); current=bag; Check(Configure() && switches==0,"single bag needs no input");
        Reset(); ignore=true; Check(!Configure() && switches==1,"unconfirmed source change blocks filling");
        Reset(); swap=true; Check(!Configure() && switches==0,"changed icon prevents a second toggle");
        Reset(); current=covered; Check(!Configure() && switches==0,"covered source is not bag only");
        Reset(); current=occupied; Check(!Configure() && switches==0,"items present with stash enabled block autofill");
        Check(Guard(both)=="未能确认包含仓库物品已关闭" && Guard(covered)==Guard(both),"pre-submit checks reject stash or unknown");
        Check(Guard(bag)=="材料不足 9 件","empty cube with bag only reaches material check");
        Reset(); Process(); Check(crafts==1 && (int)Field(session,"Crafted")==1 && chests==1 && scans==1,"full bag frees space, rechecks, opens plague chest then resumes inspection");
        Reset(); noSpace=true; Process(); Check(crafts==1 && chests==0 && scans==1,"no observed space after synthesis keeps chest closed");
        Reset(false); free=2; Process(); Check(crafts==0 && chests==0 && scans==1,"disabled synthesis and last two slots protected");
        Reset(); free=3; Process(); Check(crafts==0 && chests==1,"three free slots let chest go first");
        ReplayMenus(fixtures);
        ReplayAutofill(fixtures);
        Console.WriteLine(checks+" plague capacity checks passed");
    }
}
