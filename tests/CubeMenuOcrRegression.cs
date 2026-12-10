using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
internal static class CubeMenuOcrRegression {
 const BindingFlags A=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static;
 [STAThread]static int Main(string[] args){try {
  var app=Assembly.LoadFrom(args[0]);AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){return new AssemblyName(e.Name).Name==app.GetName().Name?app:null;};
  var route=app;var method=route.GetType("CubeMenuText").GetMethod("FindEquipment",A);
  using(var original=new Bitmap(args[1]))for(int scenario=0;scenario<4;scenario++)using(var image=(Bitmap)original.Clone()) {
   if(scenario==1)for(int y=4;y<28;y++)for(int x=27;x<153;x++){var c=image.GetPixel(x,y);if(c.G<110)image.SetPixel(x,y,Color.FromArgb(64,22,0));}
   if(scenario==2)using(var g=Graphics.FromImage(image))g.FillRectangle(Brushes.Black,23,3,135,27);
   if(scenario==3)using(var g=Graphics.FromImage(image))g.DrawImage(original,new Rectangle(23,81,135,27),new Rectangle(23,3,135,27),GraphicsUnit.Pixel);
   object result=method.Invoke(null,new object[]{image,CancellationToken.None});
   if((result!=null)!=(scenario<2))throw new Exception("menu scenario "+scenario+" result="+result);
   if(result!=null){var r=(Rectangle)result;if(r.Left<78||r.Right>116||r.Top<5||r.Bottom>28)throw new Exception("Equipment text coordinates are wrong");}
  }
  Console.WriteLine("PASS 4 captured-menu OCR checks: selected, unselected, absent, ambiguous");return 0;
 }catch(Exception e){while(e!=null){Console.WriteLine(e.GetType().FullName+" "+e.Message);e=e.InnerException;}return 1;}}
}
