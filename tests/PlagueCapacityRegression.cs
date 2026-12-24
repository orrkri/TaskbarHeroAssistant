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
    static object corrosionBag;
    static Point corrosionSwitch;
    static int checks, switches, chests, scans, crafts, free, reads;
    static bool ignore, swap, noSpace;
    static object hoverFrame, nextHover;
    static Action<Point,bool> returnClick;
    static object returnHover;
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
        // Retain the actual mid-batch disconnection check with only Capture and FindWindow mocked.
        if(name=="See") {
            var real=new MethodDefinition("SeeConnectionFrame",m.Attributes,m.ReturnType);
            type.Methods.Add(real);
            real.Body=m.Body;
        }
        m.Body=new Mono.Cecil.Cil.MethodBody(m);
        var il=m.Body.GetILProcessor();
        foreach(int i in args) il.Emit(OpCodes.Ldarg,m.Parameters[i]);
        if(callback!=null) il.Emit(OpCodes.Call,m.Module.ImportReference(typeof(PlagueCapacityRegression).GetMethod(callback)));
        if(name=="See" || name=="HomeInventory") il.Emit(OpCodes.Castclass,m.ReturnType);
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
        if (swap) current=corrosionBag ?? bag;
        if (returnHover!=null) current=returnHover;
        if (p==new Point(716,569) && current==both && sourceHover!=null) current=sourceHover;
        if (p==new Point(745,530) && hoverFrame!=null) current=hoverFrame;
        if (!guard()) throw new InvalidOperationException("guard declined");
        if (returnClick!=null) {
            if (sending!=null) sending();
            returnClick(p,right);
            return;
        }
        if (corrosionBag!=null) {
            if (right || beforeMove || p!=corrosionSwitch) throw new Exception("unsafe corrosion action "+p);
            switches++;
            if (!ignore) current=corrosionBag;
        } else if (right) {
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
        returnClick=null; returnHover=null;
        current=both; switches=chests=scans=crafts=free=reads=0; ignore=swap=noSpace=false;
        session=Activator.CreateInstance(app.GetType("WorkSession"),true);
        NewRobot(enabled,CancellationToken.None);
    }
    static void NewRobot(bool enabled,CancellationToken token)
    {
        var options=new bool[9]; options[0]=enabled;
        robot=Activator.CreateInstance(app.GetType("GameRobot"),All,null,
            new object[]{options,false,token,null,session,true,true,null,corrosionBag!=null},null);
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
    static void ReplayProduction(string directory)
    {
        string path=Path.Combine(directory,"v140-production.png");
        if(!File.Exists(path)) { Console.WriteLine("SKIP local 1.4.0 production capture"); return; }
        using(var frame=new Bitmap(path))
        using(var plague=new Bitmap(Path.Combine(directory,"..","chests","v140-plague-full.png"))) {
            // Preserve the actual production recipe and supply one chest outside the panels.
            CopyPixels(plague,new Rectangle(110,720,64,50),frame,110,720);
            var production=Inspect(frame);
            Reset(); current=production;
            var t=robot.GetType();
            var mode=t.GetMethod("EnsureCubeMode",All);
            Check(!(bool)mode.Invoke(robot,new object[]{false}) && !(bool)mode.Invoke(robot,new object[]{true}) &&
                  current==production && fills==0 && switches==0,"production recipe stays untouched on both mode requests");
            var hold=t.GetMethod("KeepProductionPage",All);
            Func<bool> keep=()=> (bool)hold.Invoke(robot,new[]{current});
            free=2;
            Check(keep() && chests==0 && scans==0 && crafts==0,"production, two free slots: no action");
            Reset();current=production;free=3;
            Check(keep() && chests==1 && scans==0 && crafts==0 && switches==0 && fills==0,
                  "production, three free slots: only measured chest, no item action");
            current=bag;
            Check(!keep(),"returning to synthesis ends production hold");
            Reset();current=production;free=3;
            session.GetType().GetProperty("CubeReturnPending",All).SetValue(session,true,null);
            try { keep(); throw new Exception("pending return ignored on production page"); }
            catch(TargetInvocationException e) {
                Check(e.InnerException is InvalidOperationException && chests==0 && scans==0 && crafts==0,
                      "pending return blocks production fallback");
            }
            Reset();current=production;
            try { t.GetMethod("ReturnCubeItems",All).Invoke(robot,null); throw new Exception("production treated as a normal grid"); }
            catch(TargetInvocationException e) {
                Check(e.InnerException is InvalidOperationException && current==production,"production cannot receive return clicks");
            }
            foreach(var at in new[]{new Point(703,308),new Point(746,308)}) {
                var original=frame.GetPixel(at.X,at.Y);
                frame.SetPixel(at.X,at.Y,Color.White);
                Reset();current=Inspect(frame);
                Check(!keep(),"damaged production marker does not bypass guards "+at);
                try { mode.Invoke(robot,new object[]{false});throw new Exception("unknown page accepted"); }
                catch(TargetInvocationException e) {
                    Check(e.InnerException.GetType().Name=="RetryableOperationException","unknown page stays blocked "+at);
                }
                frame.SetPixel(at.X,at.Y,original);
            }
        }
    }
    static bool Returning() { return (bool)session.GetType().GetProperty("CubeReturnPending",All).GetValue(session,null); }
    static Exception ReturnItems()
    {
        try {robot.GetType().GetMethod("ReturnCubeItems",All).Invoke(robot,null);return null;}
        catch(TargetInvocationException e) {
            if (!(e.InnerException is InvalidOperationException)) throw;
            return e.InnerException;
        }
    }
    static void ReplayReturn(string directory)
    {
        string path=Path.Combine(directory,"v142-equipment-7.png");
        if(!File.Exists(path)) {Console.WriteLine("SKIP local cube return capture");return;}
        using(var gear=new Bitmap(path))
        using(var idle=new Bitmap(Path.Combine(directory,"v140-autofill-idle.png")))
        using(var material=new Bitmap(Path.Combine(directory,"v140-material-immortal.png"))) {
            var equipment=Inspect(gear);
            // The live robot homes and calibrates the bag before opening the cube.
            // This capture has no empty visible bag slot to use as a fallback marker.
            Check((bool)vision.GetType().GetMethod("CalibrateInventoryGrid",All).Invoke(vision,new[]{equipment}),
                  "calibrate the captured full bag before returning equipment");
            var empty=Inspect(idle);
            var undo=new Rectangle(728,476,12,11);
            int clicks=0;
            string hoverPath=Path.Combine(directory,"v142-return-hover.png");
            if(File.Exists(hoverPath)) using(var hover=new Bitmap(hoverPath))
            using(var normal=(Bitmap)hover.Clone()) {
                CopyPixels(idle,new Rectangle(667,441,131,22),normal,667,441);
                CopyPixels(gear,new Rectangle(722,470,24,22),normal,722,470);
                Reset();current=Inspect(normal);returnHover=Inspect(hover);
                returnClick=(p,right)=>{
                    if(right||!undo.Contains(p))throw new Exception("wrong button on hovered accessory page");
                    clicks++;current=Capture(directory,"acc-bag");
                };
                Check(ReturnItems()==null && clicks==1 && !Returning(),"hovered withdraw and tooltip work after reconnect");
                Reset();current=Inspect(normal);hover.SetPixel(757,388,Color.White);returnHover=Inspect(hover);
                returnClick=(p,right)=>{throw new Exception("visible item changed while hovering");};
                Check(ReturnItems()!=null,"hover does not hide a change to a visible ingredient");
            }
            else Console.WriteLine("SKIP local withdraw hover capture");
            string eight=Path.Combine(directory,"v142-equipment-8.png");
            string bright=Path.Combine(directory,"v142-equipped-hover.png");
            if(File.Exists(eight) && File.Exists(bright)) using(var before=new Bitmap(eight))
            using(var glow=new Bitmap(bright)) {
                Reset(); clicks=0; current=Inspect(before); returnHover=Inspect(glow);
                returnClick=(p,right)=>{
                    if(right||!undo.Contains(p))throw new Exception("wrong button during arrow animation");
                    clicks++;current=empty;
                };
                Check(ReturnItems()==null && clicks==1 && !Returning(),"pulsing arrow withdraws eight items on first attempt");
                Reset();current=Inspect(before);
                CopyPixels(glow,new Rectangle(726,474,16,14),before,726,474);
                before.SetPixel(757,450,Color.White);returnHover=Inspect(before);
                returnClick=(p,right)=>{throw new Exception("missing tooltip must not mask changes");};
                Check(ReturnItems()!=null,"only the visible tooltip may mask the lower grid");
            }
            else Console.WriteLine("SKIP second local withdraw hover capture");
            foreach(string kind in new[]{"Equipment","Accessory","Material"}) {
                Reset(); clicks=0;
                current=kind=="Equipment"?equipment:kind=="Accessory"?Capture(directory,"acc-filled"):Inspect(material);
                var after=kind=="Equipment"?empty:Capture(directory,kind=="Accessory"?"acc-bag":"material-combined");
                if(kind!="Equipment") session.GetType().GetField(kind+"ModePending",All).SetValue(session,true);
                int sentAt=0;
                returnClick=(p,right)=>{
                    if(right || !undo.Contains(p) || !Returning()) throw new Exception(kind+" unsafe return "+p);
                    clicks++; sentAt=reads;
                    // Leave a non-empty frame after the click. Only the next frame clears.
                    hoverFrame=current; nextHover=after;
                };
                Check(ReturnItems()==null && clicks==1 && reads>=sentAt+3 && current==after && !Returning(),
                    kind+" withdraws once and verifies empty grid after a delayed response");
                Check(ReturnItems()==null && clicks==1 && !Returning(),kind+" empty grid cannot withdraw twice");
            }
            Reset();current=equipment;clicks=0;
            returnClick=(p,right)=>{
                if(right || !undo.Contains(p))throw new Exception("extra transfer after ignored withdraw");
                clicks++;
            };
            var timeout=ReturnItems();
            Check(timeout!=null && timeout.GetType().Name=="RetryableOperationException" && clicks==1 && Returning(),
                  "ignored withdraw keeps pending state and never falls through to slot clicks");
            current=empty;reads=0;
            Check(ReturnItems()==null && clicks==1 && !Returning(),"late empty result clears pending without resending");

            foreach(string name in new[]{"PendingCraft","PendingCorrosion"}) {
                Reset();current=equipment;clicks=0;
                var property=session.GetType().GetProperty(name,All);
                var type=property.PropertyType;
                object[] args=name=="PendingCraft" ? new object[]{Enum.Parse(app.GetType("Grade"),"Common"),99UL,new ulong[9]}
                                                  : new object[]{1,99UL};
                object batch=Activator.CreateInstance(type,All,null,args,null);
                if(name=="PendingCorrosion") {
                    var receipt=type.GetField("Receipt",All);
                    receipt.SetValue(batch,receipt.FieldType.GetMethod("Prepare",All)
                        .Invoke(null,new object[]{"腐蚀发动时获得污染度：1",143,Field(current,"Cube")}));
                }
                type.GetMethod("MarkSubmitted",All).Invoke(batch,new object[]{DateTime.UtcNow});
                property.SetValue(session,batch,null);
                returnClick=(p,right)=>{throw new Exception(name+" received input");};
                ReturnItems();
                Check(property.GetValue(session,null)==batch,name+" stays pending with no return input");
            }

            using(var changed=(Bitmap)gear.Clone()) {
                CopyPixels(material,new Rectangle(686,555,60,28),changed,686,555);
                Reset();current=equipment;returnHover=Inspect(changed);
                returnClick=(p,right)=>{throw new Exception("source changed under pointer");};
                Check(ReturnItems()!=null,"source change before withdraw blocks input");
                Reset();current=Inspect(changed);
                returnClick=(p,right)=>{throw new Exception("unexpected transfer with unknown source");};
                Check(ReturnItems()!=null && Returning(),"invalid initial source cannot fall through to individual transfers");
            }
            // A build without the button still supports individual guarded right-clicks.
            CopyPixels(idle,new Rectangle(720,468,27,26),gear,720,468);
            Reset();current=Inspect(gear);clicks=0;
            returnClick=(p,right)=>{
                if(!right || clicks>=7)throw new Exception("missing button must not receive left click");
                int slot=6-clicks++;
                var center=new Point(766+slot%3*40,394+slot/3*40);
                if(p!=center)throw new Exception("unexpected return slot "+p);
                var r=new Rectangle(p.X-18,p.Y-18,36,36);
                CopyPixels(idle,r,gear,r.Left,r.Top);
                current=Inspect(gear);
            };
            Check(ReturnItems()==null && clicks==7 && !Returning(),"missing button uses seven individually verified slot returns");
        }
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
            string litPath=Path.Combine(directory,"v142-single-lit.png");
            if (File.Exists(litPath))
            using(var lit=new Bitmap(litPath)) {
                var ready=Inspect(lit);
                Check(Guard(ready)=="材料不足 9 件","single toggle after returning from corrosion accepts only the empty bag recipe");
                Reset();current=idle;hoverFrame=ready;Process();
                Check(fills==1 && crafts==1 && chests==1,"lit single toggle allows one fill then next chest");
                using(var g=Graphics.FromImage(lit))g.FillRectangle(Brushes.Black,876,562,26,14);
                Check(Guard(Inspect(lit)).Contains("单次"),"lit knob without single caption cannot authorize a batch");
            }
            string singlePath=Path.Combine(directory,"v142-single.png");
            if (File.Exists(singlePath))
            using(var single=new Bitmap(singlePath))
            using(var changed=(Bitmap)frame.Clone()) {
                Check(Guard(Inspect(single))=="未能确认包含仓库物品已关闭",
                      "new single mode still rejects warehouse equipment");
                CopyPixels(single,new Rectangle(831,557,94,24),changed,831,557);
                var once=Inspect(changed);
                Reset();current=idle;hoverFrame=once;Process();
                Check(fills==1 && crafts==1 && chests==1,"single toggle allows one fill, craft and next chest");
                using(var g=Graphics.FromImage(changed))g.FillRectangle(Brushes.Black,835,561,18,16);
                var unknown=Inspect(changed);
                // A hovered bright sword is only valid at autofill. Verify the recipe
                // separately with the normal sword so the mode is the only change.
                using(var normal=new Bitmap(path)) {
                    CopyPixels(changed,new Rectangle(831,557,94,24),normal,831,557);
                    string reason=Guard(Inspect(normal));
                    Check(reason!=null && reason.Contains("单次"),"covered toggle blocks recipe confirmation: "+reason);
                }
                Reset();current=idle;hoverFrame=unknown;
                try {Process(); throw new Exception("unknown toggle accepted");}
                catch(TargetInvocationException e) {
                    Check(e.InnerException is InvalidOperationException && fills==0 && crafts==0 && chests==0,
                          "switch changed at hover blocks fill");
                }
            }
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
    // Stop at the first inventory scan. Exercise the real source guard, including
    // its post-click wait, without ever hovering or transferring an item.
    sealed class ScanStarted : Exception {}
    public static object HomeInventory() { throw new ScanStarted(); }
    static Func<int,Bitmap> reconnect;
    static int retryWaits;
    static IntPtr window;
    public static IntPtr CurrentWindow() { return window; }
    public static Bitmap ConnectionFrame()
    {
        if (reconnect==null || retryWaits>50) throw new Exception("unexpected frame request");
        return (Bitmap)reconnect(retryWaits).Clone();
    }
    public static void Wait(int ms)
    {
        if (reconnect!=null) {
            if (ms!=5000) throw new Exception("unexpected reconnect interval");
            retryWaits++;
        }
        else if (corrosionBag!=null || returnClick!=null) Thread.Sleep(ms);
    }
    static void ReplayConnection(Func<int,Bitmap> frames)
    {
        retryWaits=0;
        reconnect=frames;
        try { robot.GetType().GetMethod("WaitForConnection",All).Invoke(robot,null); }
        finally { reconnect=null; window=IntPtr.Zero; }
    }
    static void ReplayRetry(string directory)
    {
        string path=Path.Combine(directory,"v140-server-retry.png");
        if (!File.Exists(path)) { Console.WriteLine("SKIP local server retry capture"); return; }
        var retry=app.GetType("ConnectionStatus").GetMethod("IsRetrying",All);
        Func<Bitmap,bool> matches=frame=>(bool)retry.Invoke(null,new[]{Field(Inspect(frame),"Frame"),CancellationToken.None});
        using(var frame=new Bitmap(path))
        using(var ready=new Bitmap(Path.Combine(directory,"v140-autofill-idle.png")))
        using(var loading=new Bitmap(ready.Width,ready.Height))
        using(var warning=(Bitmap)ready.Clone())
        using(var changed=(Bitmap)frame.Clone()) {
            Check(matches(frame),"1.4 server retry over a full recipe is not a closed bag");
            Check(!matches(ready),"ordinary inventory never triggers reconnect");
            using(var g=Graphics.FromImage(changed)) g.FillRectangle(Brushes.Black,448,436,74,16);
            Check(!matches(changed),"first warning line alone is insufficient");
            CopyPixels(frame,new Rectangle(448,420,74,32),changed,448,420);
            using(var g=Graphics.FromImage(changed)) g.FillRectangle(Brushes.Black,448,420,74,16);
            Check(!matches(changed),"second warning line alone is insufficient");
            using(var old=new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","server_retry_message.png")))
                CopyPixels(old,new Rectangle(Point.Empty,old.Size),changed,448,431);
            Check(matches(changed),"legacy server retry offset remains supported");
            using(var heading=new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","server_retry_heading.png")))
                CopyPixels(heading,new Rectangle(Point.Empty,heading.Size),warning,452,337);
            Reset();
            ReplayConnection(n=>loading);
            Check(retryWaits==0,"an ordinary missing bag does not enter the reconnect loop");
            ReplayConnection(n=>n<20 ? frame : n<44 ? loading : n<46 ? warning : ready);
            Check(retryWaits==47 && switches==0 && fills==0 && crafts==0 && chests==0,
                  "100s of retry, 120s of loading and another alert never release input over a visible bag");
            ReplayConnection(n=>ready);
            Check(retryWaits==0,"confirmed reconnect clears the wait for the next run");
            reconnect=n=>frame;
            try {
                robot.GetType().GetMethod("SeeConnectionFrame",All).Invoke(robot,null);
                throw new Exception("mid-batch retry went unnoticed");
            } catch(TargetInvocationException e) {
                Check(e.InnerException.GetType().Name=="RetryableOperationException","retry interrupts an active batch");
            } finally { reconnect=null; }
            NewRobot(true,CancellationToken.None);
            ReplayConnection(n=>n<3 ? loading : ready);
            Check(retryWaits==4,"mid-batch alert may disappear before the first recovery frame");
            using(var stop=new CancellationTokenSource()) {
                NewRobot(true,stop.Token);
                try {
                    ReplayConnection(n=>{ if(n==2) stop.Cancel(); return n==0 ? frame : loading; });
                    throw new Exception("stop ignored while loading");
                } catch(TargetInvocationException e) {
                    Check(e.InnerException is OperationCanceledException && retryWaits==2,"stop cancels a reconnect after the alert vanishes");
                }
            }
            NewRobot(true,CancellationToken.None);
            using(var closed=(Bitmap)loading.Clone())
            using(var entry=new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","hero_toggle_closed.png"))) {
                CopyPixels(entry,new Rectangle(Point.Empty,entry.Size),closed,120,closed.Height-55);
                ReplayConnection(n=>n==1 ? ready : n<4 ? loading : closed);
                Check(retryWaits==5,"a new robot waits through a one-frame false recovery and accepts a stable closed bag entry");
            }
            try {
                ReplayConnection(n=>{ window=new IntPtr(1); return frame; });
                throw new Exception("unexpected window accepted");
            } catch(TargetInvocationException e) {
                Check(e.InnerException is InvalidOperationException && retryWaits==1,"window change ends reconnect without clicking");
            }
        }
    }
    static bool StartsCorrosionScan(object scene, bool noResponse=false, bool changeOnHover=false)
    {
        Reset(); current=scene; ignore=noResponse; swap=changeOnHover;
        try { robot.GetType().GetMethod("InspectCorrosionItems",All).Invoke(robot,null); }
        catch(TargetInvocationException e) {
            if (e.InnerException is ScanStarted) return true;
            if (e.InnerException.GetType().Name=="RetryableOperationException" ||
                e.InnerException.Message=="guard declined") return false;
            throw;
        }
        throw new Exception("corrosion inspection did not reach the source guard");
    }
    static void ReplayCorrosion(string directory)
    {
        string path=Path.Combine(directory,"v140-corrosion-bag.png");
        if (!File.Exists(path)) { Console.WriteLine("SKIP local 1.4 corrosion capture"); return; }
        using(var frame=new Bitmap(path))
        using(var mixed=new Bitmap(Path.Combine(directory,"v140-source-hover.png")))
        using(var old=new Bitmap(Path.Combine(directory,"corrosion-cube-runesword.png"))) {
            corrosionBag=Inspect(frame);
            Check(StartsCorrosionScan(corrosionBag) && switches==0,"corrosion recognises real bag-only at +92 without a click");
            corrosionSwitch=new Point(742,569);
            var combined=new Rectangle(686,555,60,28);
            using(var variant=(Bitmap)frame.Clone()) {
                CopyPixels(mixed,combined,variant,712,555);
                var stash=Inspect(variant);
                Check(StartsCorrosionScan(stash) && switches==1,"corrosion switches combined +92 once and confirms bag");
                Check(!StartsCorrosionScan(stash,true) && switches==1,"ignored corrosion source click blocks inspection");
                Check(!StartsCorrosionScan(stash,false,true) && switches==0,"changed corrosion source on hover cancels click");
                CopyPixels(frame,new Rectangle(712,555,60,28),variant,777,555);
                Check(!StartsCorrosionScan(Inspect(variant)) && switches==0,"conflicting corrosion icons cannot authorise a scan or click");
                using(var g=Graphics.FromImage(variant)) g.FillRectangle(Brushes.Black,712,555,60,28);
                corrosionBag=Inspect(variant);
                Check(StartsCorrosionScan(corrosionBag) && switches==0,"previous corrosion bag position +157 remains supported");
                CopyPixels(mixed,combined,variant,777,555);
                corrosionSwitch=new Point(807,569);
                Check(StartsCorrosionScan(Inspect(variant)) && switches==1,"corrosion combined +157 clicks the matching button");
            }
            using(var g=Graphics.FromImage(frame))
            using(var shade=new SolidBrush(Color.FromArgb(28,28,28))) g.FillRectangle(shade,712,555,125,28);
            Check(!StartsCorrosionScan(Inspect(frame)) && switches==0,"covered corrosion source cannot mimic an unchecked box");
            CopyPixels(old,new Rectangle(742,555,126,28),frame,742,555);
            corrosionBag=Inspect(frame);
            Check(StartsCorrosionScan(corrosionBag) && switches==0,"legacy unchecked corrosion checkbox");
            using(var g=Graphics.FromImage(frame)) g.FillRectangle(Brushes.LimeGreen,751,565,7,6);
            corrosionSwitch=new Point(755,569);
            Check(StartsCorrosionScan(Inspect(frame)) && switches==1,"legacy checked corrosion checkbox");
            corrosionBag=null;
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
            Stub(robotType,"See","See"); Stub(robotType,"Say",null); Stub(robotType,"Wait","Wait",0);
            Stub(robotType,"HomeInventory","HomeInventory");
            Stub(robotType,"Click","Click",0,1,2,3,4); Stub(robotType,"ScanInventory","Scan",0);
            Stub(robotType,"Proof",null);
            Stub(robotType,"Capture","ConnectionFrame");
            Stub(copy.MainModule.GetType("GameVision"),"FindWindow","CurrentWindow");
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
        ReplayProduction(fixtures);
        ReplayReturn(fixtures);
        ReplayAutofill(fixtures);
        ReplayRetry(fixtures);
        ReplayCorrosion(fixtures);
        Console.WriteLine(checks+" plague capacity checks passed");
    }
}
