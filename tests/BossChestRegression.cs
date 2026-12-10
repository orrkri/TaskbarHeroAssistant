using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Threading;
internal static class BossChestRegression {
 const BindingFlags A=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.Instance;
 static Assembly app;static int checks;
 static object Pixels(Bitmap b){return Activator.CreateInstance(app.GetType("Pixels"),A,null,new object[]{b},null);}
 static object Find(Bitmap b,CancellationToken token){return app.GetType("ChestLocator").GetMethod("Find",A,null,new[]{app.GetType("Pixels"),typeof(CancellationToken)},null).Invoke(null,new[]{Pixels(b),(object)token});}
 static void Check(bool value,string msg){if(!value)throw new Exception(msg);checks++;}
 static int Main(string[] args) {try{Run(args);return 0;}catch(Exception ex){while(ex!=null){Console.WriteLine(ex.GetType().FullName+": "+ex.Message);ex=ex.InnerException;}return 1;}}
 static void Run(string[] args) {
  app=Assembly.LoadFrom(args[0]);AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs e){return new AssemblyName(e.Name).Name==app.GetName().Name?app:null;};var watch=Stopwatch.StartNew();
  Rectangle button=new Rectangle(174,162,56,38);
  foreach(string entry in ActBossAssets.Entries) {
   var parts=entry.Split(',');int dx=int.Parse(parts[1]),dy=int.Parse(parts[2]);
   using(var sprite=new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets",parts[0]+".png")))
   using(var frame=new Bitmap(400,320)) {
    using(var g=Graphics.FromImage(frame)) {g.Clear(Color.Black);g.FillRectangle(Brushes.White,button);g.DrawImageUnscaled(sprite,button.X+dx,button.Y+dy);}
    var target=Find(frame,CancellationToken.None);Check(target!=null,parts[0]+" missing");
    Check((Rectangle)target.GetType().GetField("Bounds",A).GetValue(target)==button,parts[0]+" incorrect bounds: "+target.GetType().GetField("Bounds",A).GetValue(target));
    // A same-row decoy has no reward border and must not hide the real target.
    using(var g=Graphics.FromImage(frame))g.DrawImageUnscaled(sprite,40,button.Y+dy);
    target=Find(frame,CancellationToken.None);Check(target!=null&&(Rectangle)target.GetType().GetField("Bounds",A).GetValue(target)==button,"decoy blocked "+parts[0]);
    using(var g=Graphics.FromImage(frame))g.FillRectangle(Brushes.Black,new Rectangle(160,150,100,60));
    Check(!(bool)target.GetType().GetMethod("Matches",A).Invoke(target,new[]{Pixels(frame)}),"stale target accepted");
    Check(Find(frame,CancellationToken.None)==null,"unframed chest accepted");
   }
  }
  using(var frame=new Bitmap(970,892))using(var sprite=new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"assets","act_boss_0.png"))) {
   using(var g=Graphics.FromImage(frame)){g.Clear(Color.Black);g.FillRectangle(Brushes.White,20,40,56,38);g.DrawImageUnscaled(sprite,29,38);}
   Check(Find(frame,CancellationToken.None)==null,"inventory icon outside battle area accepted");
   using(var cts=new CancellationTokenSource()){cts.Cancel();try{Find(frame,cts.Token);throw new Exception("no cancellation");}catch(TargetInvocationException e){Check(e.InnerException is OperationCanceledException,"wrong cancellation");}}
   var sw=Stopwatch.StartNew();for(int i=0;i<10;i++)Find(frame,CancellationToken.None);Console.WriteLine("empty frame avg ms="+sw.ElapsedMilliseconds/10);
  }
  Console.WriteLine("PASS "+checks+" boss chest checks in "+watch.ElapsedMilliseconds+" ms");
 }
}
