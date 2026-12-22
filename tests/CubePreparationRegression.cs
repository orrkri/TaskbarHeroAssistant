using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using Mono.Cecil;
using Mono.Cecil.Cil;
public static class CubePreparationRegression {
 const BindingFlags A=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
 static Assembly app,route;static object robot,session,vision;static Type robotType,sceneType,pixelsType;
 static bool equipment,mode,menuKnown,occupied,returnFails,selectionFails,menuOpen;static int clicks,returns,checks;
 static readonly Point cube=new Point(20,20);
 static object New(Type t,params object[] args){return args.Length==0?Activator.CreateInstance(t,true):Activator.CreateInstance(t,A,null,args,null);}
 static void Set(object o,string name,object value){o.GetType().GetField(name,A).SetValue(o,value);}
 static void Check(bool value,string message){if(!value)throw new Exception(message);checks++;Console.WriteLine("PASS "+message);}
 public static object See() {
  using(var bmp=new Bitmap(440,640)) {
   using(var g=Graphics.FromImage(bmp)) {
    g.Clear(Color.Black);
    if(mode)using(var icon=new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets/synthesis.png")))g.DrawImageUnscaled(icon,cube.X+72,cube.Y+59);
    if(equipment)using(var icon=new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets/equipment.png")))g.DrawImageUnscaled(icon,cube.X+48,cube.Y+281);
    if(menuOpen)using(var icon=new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets/cube_category_menu_corner.png")))g.DrawImageUnscaled(icon,cube.X+38,cube.Y+308);
    if(occupied)g.FillRectangle(Brushes.Purple,(Rectangle)sceneType.GetMethod("Material",A).Invoke(null,new object[]{cube,0}));
   }
   object s=New(sceneType,New(pixelsType,bmp));Set(s,"Cube",cube);return s;
  }
 }
 public static void Click(Point p,bool right,Func<bool> guard){if(right)throw new Exception("configuration must not right click");if(!guard())throw new Exception("guard refused");clicks++;if(p==new Point(cube.X+162,cube.Y+291))menuOpen=!menuOpen;else if(!selectionFails&&menuKnown){equipment=true;menuOpen=false;}}
 public static void ReturnItems(){returns++;if(!returnFails)occupied=false;}
 public static Rectangle? Menu(Bitmap b,CancellationToken token){token.ThrowIfCancellationRequested();return menuKnown?(Rectangle?)new Rectangle(35,12,26,13):null;}
 static void Stub(TypeDefinition t,string name,string callback,params int[] args){var m=t.Methods.Single(x=>x.Name==name);m.Body=new Mono.Cecil.Cil.MethodBody(m);var il=m.Body.GetILProcessor();foreach(int i in args)il.Emit(OpCodes.Ldarg,m.Parameters[i]);if(callback!=null)il.Emit(OpCodes.Call,m.Module.ImportReference(typeof(CubePreparationRegression).GetMethod(callback)));if(name=="See")il.Emit(OpCodes.Castclass,m.ReturnType);il.Emit(OpCodes.Ret);}
 static void Reset(){equipment=occupied=returnFails=selectionFails=menuOpen=false;mode=menuKnown=true;clicks=returns=0;robot=FormatterServices.GetUninitializedObject(robotType);session=New(app.GetType("WorkSession"));Set(robot,"session",session);Set(robot,"vision",vision);Set(robot,"token",CancellationToken.None);}
 static bool Run(){try{route.GetType("CubePreparation").GetMethod("EnsureEquipment",A).Invoke(null,new[]{robot});return true;}catch(TargetInvocationException ex){if(ex.InnerException.GetType().Name=="RetryableOperationException"||ex.InnerException is OperationCanceledException)return false;throw;}}
 static int Main(string[] args){try{Replay(args);return 0;}catch(Exception ex){while(ex!=null){Console.WriteLine(ex.GetType().FullName+" "+ex.Message+" "+ex.StackTrace);ex=ex.InnerException;}return 1;}}
 static void Replay(string[] args){
  string temp=AppDomain.CurrentDomain.BaseDirectory;
  using(var a=AssemblyDefinition.ReadAssembly(Path.Combine(args[0],"TaskbarHero挂机助手.exe"))){var r=a.MainModule.GetType("GameRobot");foreach(string n in new[]{"Wait","Say"})Stub(r,n,null);Stub(r,"See","See");Stub(r,"ReturnCubeItems","ReturnItems");Stub(r,"Click","Click",0,1,2);Stub(a.MainModule.GetType("CubeMenuText"),"FindEquipment","Menu",0,1);a.Write(Path.Combine(temp,"ReplayApp.exe"));}
  app=Assembly.LoadFrom(Path.Combine(temp,"ReplayApp.exe"));AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){return new AssemblyName(e.Name).Name==app.GetName().Name?app:null;};
  route=app;robotType=app.GetType("GameRobot");sceneType=app.GetType("Scene");pixelsType=app.GetType("Pixels");vision=New(app.GetType("Recognition"));
  Reset();equipment=true;Check(Run()&&clicks==0,"correct equipment category makes no input");
  Reset();Check(Run()&&clicks==2&&equipment,"wrong category is selected through recognized menu then verified");
  Reset();equipment=menuOpen=true;Check(Run()&&clicks==1&&!menuOpen,"already correct category dismisses an open menu");
  Reset();menuOpen=true;Check(Run()&&clicks==1&&equipment&&!menuOpen,"an already open menu is used without toggling it closed");
  var defaults=(bool[])app.GetType("Recognition").GetMethod("DefaultGrades",A).Invoke(null,null);Check(defaults.Length==9&&defaults.Take(3).All(v=>v)&&defaults.Skip(3).All(v=>!v),"high-quality synthesis defaults remain off");
  Reset();mode=false;Check(!Run()&&clicks==0,"wrong mode cannot trigger category input");
  Reset();session.GetType().GetProperty("PendingCraft",A).SetValue(session,FormatterServices.GetUninitializedObject(app.GetType("CraftAttempt")),null);Check(!Run()&&clicks==0,"pending craft blocks configuration");
  Reset();session.GetType().GetProperty("PendingCorrosion",A).SetValue(session,FormatterServices.GetUninitializedObject(app.GetType("CorrosionAttempt")),null);Check(!Run()&&clicks==0,"pending corrosion blocks configuration");
  Reset();occupied=true;Check(Run()&&returns==1&&clicks==2,"occupied cube is returned before category change");
  Reset();occupied=returnFails=true;Check(!Run()&&returns==1&&clicks==0,"unreturned cube item blocks category change");
  Reset();menuKnown=false;Check(!Run()&&clicks==2&&!equipment,"unreadable menu closes without selecting or filling");
  Reset();selectionFails=true;Check(!Run()&&clicks==2,"unconfirmed category change never continues");
  Reset();Set(robot,"token",new CancellationToken(true));Check(!Run()&&clicks==0,"cancellation sends no input");
  Console.WriteLine(checks+" cube preparation checks passed");
 }
}
