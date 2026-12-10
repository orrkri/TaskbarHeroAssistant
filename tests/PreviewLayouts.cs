using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
internal static class PreviewLayouts {
 const BindingFlags A=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 [STAThread]static int Main(string[] args){try {
  var app=Assembly.LoadFrom(args[0]);AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){return new AssemblyName(e.Name).Name==app.GetName().Name?app:null;};
  app.GetType("GameVision").GetMethod("SetProcessDpiAwarenessContext",A).Invoke(null,new object[]{new IntPtr(-4)});
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  using(var form=(Form)Activator.CreateInstance(app.GetType("AssistantV2"),A,null,new object[]{false,false,true},null)) {
      form.ShowInTaskbar=false;form.StartPosition=FormStartPosition.Manual;form.Location=new Point(-30000,-30000);form.Show();Application.DoEvents();
   foreach(string name in new[]{"overview","compact","analytics"}) {
    if(name=="compact")form.Size=form.MinimumSize;
    if(name=="analytics"){form.GetType().GetMethod("SwitchAnalyticsPage",A).Invoke(form,new object[]{true});}
    form.PerformLayout();Application.DoEvents();using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(args[1],"ui-"+name+".png"));}
   }
   form.Close();
  }
  Console.WriteLine("Rendered overview, compact and analytics layouts");return 0;
 }catch(Exception e){while(e!=null){Console.WriteLine(e.GetType().FullName+" "+e.Message);e=e.InnerException;}return 1;}}
}
