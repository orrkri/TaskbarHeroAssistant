using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
internal static class PreviewLayouts {
 [System.Runtime.InteropServices.DllImport("user32.dll")]static extern int GetWindowLong(IntPtr window,int index);
 static bool StartupProtected(Form form){return (GetWindowLong(form.Handle,-20)&0x08000000)!=0;}
 const BindingFlags A=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
 static object Field(object o,string key){return o.GetType().GetField(key,A).GetValue(o);}
 static void SetChoice(object control,bool value){control.GetType().GetProperty("Checked",A).SetValue(control,value,null);}
 static bool Choice(object control){return (bool)control.GetType().GetProperty("Checked",A).GetValue(control,null);}
 static void CheckDps(Form form) {
  var nav=(Control)Field(form,"analyticsNavigation");
  nav.GetType().GetMethod("PerformClick",A).Invoke(nav,null);
  Application.DoEvents();
  var page=(Panel)Field(form,"analyticsPage");
  var card=page.Controls["CombatAnalytics"];
  if(!nav.Text.Contains("DPS")||!page.Visible||card==null||!card.Visible||card.Bottom>((Control)Field(form,"analysisState")).Top)
   throw new Exception("DPS unavailable before save data or overlaps save status");
  var grid=(DataGridView)card.Controls["IndividualDps"];
  var status=card.Controls["LastManualMeasurement"];
  if(((ComboBox)card.Controls["HeroDpsSource"]).SelectedIndex!=2||!grid.Visible||grid.Rows.Count!=6||
     grid.Rows[0].Height<grid.Font.Height||!status.Visible||status.Bottom>grid.Top||status.Right>card.Width||
     grid.Bottom>card.Controls["EstimatedWaveDps"].Top)
   throw new Exception("DPS table, live source or status clipped");
  var library=card.GetType().Assembly;
  var reading=library.GetType("LiveHeroDamage+Reading");
  var show=card.GetType().GetMethod("ShowReading",A);
  Action<string,object> display=(message,report)=>show.Invoke(card,new[]{Activator.CreateInstance(reading,A,null,new[]{message,report},null)});
  var hits=new System.Collections.Generic.Dictionary<int,double>{{401,2500},{501,4200},{601,1230}};
  var sample=Activator.CreateInstance(library.GetType("HeroDpsReport"),A,null,new object[]{10d,hits,"模拟战斗"},null);
  display("模拟战斗",sample);
  if((string)grid.Rows[0].Cells[0].Value!="牧师"||(string)grid.Rows[0].Cells[1].Value!="250"||
     (string)grid.Rows[1].Cells[1].Value!="420"||(string)grid.Rows[2].Cells[1].Value!="123")
   throw new Exception("active heroes are missing or rates are wrong");
  display("等待游戏重连",null);
  if(status.Text!="等待游戏重连"||grid.Rows.Count!=6)throw new Exception("missing DPS status");
  foreach(DataGridViewRow row in grid.Rows)
   if((string)row.Cells[1].Value!="—")throw new Exception("stale DPS after disconnect");
  display("模拟战斗 · 未连接真实游戏",sample);
  Console.WriteLine("PASS DPS navigation, scaled rows, simulated per-hero damage without a save and disconnect");
 }
 static Form RunForm(Type t,string path) {
   var f=(Form)Activator.CreateInstance(t,A,null,new object[]{false,false,true},null);
   if(Field(f,"defaultsPath")!=null||Choice(Field(f,"corrosion")))throw new Exception("unexpected initial defaults");
   f.ShowInTaskbar=false;f.StartPosition=FormStartPosition.Manual;f.Location=new Point(-30000,-30000);
   f.Show();Application.DoEvents();
   t.GetMethod("LoadRunDefaults",A).Invoke(f,new object[]{path});
   return f;
 }
 static void RunOptions(Assembly app,string root) {
  var t=app.GetType("AssistantV2");
  string path=Path.Combine(root,"isolated-run.ini");
  Func<Form> preview=()=>RunForm(t,path);
  Func<Form,string> flags=f=>(string)t.GetMethod("DefaultFlags",A).Invoke(f,null);
  using(var f=preview()) {
   var save=(Button)Field(f,"saveDefaults");
   if(!save.Enabled||flags(f)!="1110000001101"||File.Exists(path))throw new Exception("bad defaults on first launch");
   var grades=(Array)Field(f,"grades");
   SetChoice(grades.GetValue(1),false);SetChoice(grades.GetValue(8),true);
   SetChoice(Field(f,"background"),false);SetChoice(Field(f,"materials"),false);
   SetChoice(Field(f,"corrosion"),true);
   if(File.Exists(path)||((bool[])t.GetMethod("Allowed",A).Invoke(f,null))[0])throw new Exception("white not masked");
   save.PerformClick();
   if(save.Enabled||File.ReadAllLines(path)[1]!="options=1010000010110")throw new Exception("save did not preserve original grades");
   SetChoice(Field(f,"corrosion"),false);
   if(!save.Enabled||!((bool[])t.GetMethod("Allowed",A).Invoke(f,null))[0])throw new Exception("white choice lost");
   f.Close();
  }
  using(var f=preview()) {
   if(flags(f)!="1010000010110"||((Button)Field(f,"saveDefaults")).Enabled)throw new Exception("temporary edits leaked into defaults");
   SetChoice(Field(f,"corrosion"),false);SetChoice(Field(f,"chests"),false);
   ((Button)Field(f,"saveDefaults")).PerformClick();
   if(flags(f)!="1010000010000")throw new Exception("turn-off failed");
   f.Close();
  }
  using(var f=preview()) {
   if(flags(f)!="1010000010000"||!((Control)((Array)Field(f,"grades")).GetValue(0)).Enabled)throw new Exception("white off not restored");
   t.GetMethod("ApplyResumeOptions",A).Invoke(f,new object[]{new[]{"--start-minimized","--resume-legendary-synthesis"}});
   if(flags(f)!="1011000010001")throw new Exception("minimized session did not override saved foreground mode");
   t.GetMethod("ApplyResumeOptions",A).Invoke(f,new object[]{new[]{"--watch-resume","42-100","111100000111","1"}});
   if(flags(f)!="1111000001111"||File.ReadAllLines(path)[1]!="options=1010000010000")throw new Exception("watch overwrote defaults");
   var session=Field(f,"session");
   session.GetType().GetField("Corroded",A).SetValue(session,3);
   session.GetType().GetField("UnverifiedCorrosionCount",A).SetValue(session,2);
   t.GetMethod("UpdateStatistics",A).Invoke(f,null);
   var label=(Label)Field(f,"corrosionStatus");
   if(!label.Visible||!label.Text.Contains("3 件")||!label.Text.Contains("2 批未核实"))throw new Exception("mixed corrosion counts");
  }
  File.WriteAllText(path,"version=1\noptions=111111111111x");
  using(var f=preview()) {
   var save=(Button)Field(f,"saveDefaults");
   var status=(Label)Field(f,"defaultsStatus");
   if(flags(f)!="0000000000001"||!status.Text.Contains("失败")||!save.Enabled)throw new Exception("invalid defaults enabled actions");
   t.GetMethod("LoadRunDefaults",A).Invoke(f,new object[]{Path.Combine(path,"blocked.ini")});
   SetChoice(Field(f,"chests"),true);save.PerformClick();
   if(!save.Enabled||!status.Text.Contains("未保存")||!File.ReadAllText(path).EndsWith("x"))throw new Exception("save failure hidden");
  }
  Console.WriteLine("PASS run defaults through save, reopen, temporary edits, overrides, damaged file and failed write");
 }
 static void Navigate(Form form,string target) {
  var nav=(Control)Field(form,target+"Navigation");
  if(!nav.Visible || !nav.Enabled)throw new Exception("navigation unavailable: "+target);
  nav.GetType().GetMethod("PerformClick",A).Invoke(nav,null);
  Application.DoEvents();
  foreach(string name in new[]{"overview","corrosion","analytics"}) {
   var page=(Control)Field(form,name=="overview"?"dashboardPage":name+"Page");
   if(page.Visible!=(target==name))throw new Exception("wrong page after navigating to "+target);
  }
 }
 static void CorrosionOptions(Assembly app,string root) {
  var t=app.GetType("AssistantV2");
  string path=Path.Combine(root,"isolated-corrosion.ini");
  Func<Form,string> flags=f=>(string)t.GetMethod("DefaultFlags",A).Invoke(f,null);
  Func<Form,string> allowed=f=>new string(Array.ConvertAll((bool[])t.GetMethod("Allowed",A).Invoke(f,null),v=>v?'1':'0'));
  const string saved="111000000111"+"0110000000"+"110"+"0"+"1";
  using(var f=RunForm(t,path)) {
   Navigate(f,"corrosion");
   var toggle=(Control)Field(f,"corrosion");
   var grades=(Control[])Field(f,"corrosionGrades");
   var kinds=(Control[])Field(f,"corrosionKinds");
   var first=(RadioButton)Field(f,"corrosionFirst");
   var leftovers=(RadioButton)Field(f,"corrosionLeftovers");
   var save=(Button)Field(f,"saveCorrosion");
   if(!toggle.Visible||Choice(toggle)||!save.Visible||grades.Length!=10||kinds.Length!=3||
      !first.Checked||leftovers.Checked||!Array.TrueForAll(kinds,Choice))
    throw new Exception("unexpected corrosion controls or first-run defaults");
   for(int i=0;i<grades.Length;i++)
    if(!grades[i].Visible||Choice(grades[i])!=(i==0))throw new Exception("initial corrosion grade "+i);
   SetChoice(toggle,true);
   SetChoice(grades[0],false);
   if(save.Enabled||((Button)Field(f,"saveDefaults")).Enabled)throw new Exception("empty corrosion grade selection accepted");
   SetChoice(grades[1],true);SetChoice(grades[2],true);
   foreach(var kind in kinds)SetChoice(kind,false);
   if(save.Enabled||((Button)Field(f,"saveDefaults")).Enabled)throw new Exception("empty corrosion type selection accepted");
   SetChoice(kinds[0],true);SetChoice(kinds[1],true);
   if(!save.Enabled||flags(f)!=saved||allowed(f)!="100000000"||File.Exists(path))
    throw new Exception("corrosion draft, priority or grade mask incorrect");
   Navigate(f,"overview");
   var craft=(Control[])Field(f,"grades");
   if(!craft[0].Enabled||craft[1].Enabled||craft[2].Enabled||!Choice(craft[1])||!Choice(craft[2]))
    throw new Exception("priority must disable conflicting grades without clearing choices");
   Navigate(f,"analytics");
   Navigate(f,"corrosion");
   save.PerformClick();
   if(save.Enabled||!File.Exists(path))throw new Exception("corrosion page did not save defaults");
   using(var image=new Bitmap(f.Width,f.Height)) {
    f.DrawToBitmap(image,new Rectangle(Point.Empty,image.Size));
    image.Save(Path.Combine(root,"ui-corrosion.png"));
   }
   leftovers.PerformClick();
   if(first.Checked||!leftovers.Checked||allowed(f)!="111000000"||!craft[1].Enabled||!save.Enabled)
    throw new Exception("leftovers must allow original equipment synthesis");
   first.PerformClick();SetChoice(kinds[2],true);SetChoice(kinds[0],false);SetChoice(kinds[1],false);
   if(allowed(f)!="111000000"||!craft[2].Enabled)throw new Exception("accessory-only rule blocked equipment");
   t.GetField("busy",A).SetValue(f,true);
   t.GetMethod("RefreshControls",A).Invoke(f,null);
   if(toggle.Enabled||save.Enabled||first.Enabled||leftovers.Enabled||
      Array.Exists(grades,c=>c.Enabled)||Array.Exists(kinds,c=>c.Enabled))
    throw new Exception("corrosion rules editable during run");
   t.GetField("busy",A).SetValue(f,false);
   t.GetMethod("RefreshControls",A).Invoke(f,null);
   if(!toggle.Enabled||!save.Enabled||!grades[1].Enabled)throw new Exception("corrosion controls locked after stop");
   f.Close();
  }
  string original=File.ReadAllText(path);
  using(var f=RunForm(t,path)) {
   Navigate(f,"corrosion");
   if(flags(f)!=saved||allowed(f)!="100000000"||((Button)Field(f,"saveCorrosion")).Enabled)
    throw new Exception("saved corrosion options lost or temporary changes persisted");
   const string resumed="111100000111"+"0011000000"+"001"+"1";
   t.GetMethod("ApplyResumeOptions",A).Invoke(f,new object[]{new[]{"--watch-resume","42-100",resumed,"1"}});
   if(flags(f)!=resumed+"1"||allowed(f)!="111100000"||!Choice(Field(f,"corrosionLeftovers"))||
      File.ReadAllText(path)!=original)throw new Exception("corrosion watcher ignored draft or changed defaults");
  }
  // Flip just one grade in the saved options. The separate verification line must reject it.
  string damaged=original.Replace("options="+saved,"options="+saved.Substring(0,19)+"1"+saved.Substring(20));
  if(damaged==original)throw new Exception("extended options absent from saved defaults");
  File.WriteAllText(path,damaged);
  using(var f=RunForm(t,path)) {
   Navigate(f,"corrosion");
   if(Choice(Field(f,"corrosion"))||allowed(f)!="000000000"||File.ReadAllText(path)!=damaged)
    throw new Exception("malformed corrosion file enabled consumption or changed user data");
  }
  Console.WriteLine("PASS corrosion navigation, grade and type priority, leftovers, run lock, save, reopen, watcher and damaged defaults");
 }
 static bool AccessoryEnabled(Form form) {
  object settings=Field(form,"accessorySettings");
  return (bool)settings.GetType().GetProperty("Enabled",A).GetValue(settings,null);
 }
 static void AccessoryOptions(Assembly app,string root) {
  var t=app.GetType("AssistantV2");
  string path=Path.Combine(root,"isolated-accessory.ini");
  Func<Form> preview=()=>{
   var form=(Form)Activator.CreateInstance(t,A,null,new object[]{false,false,true},null);
   if(Field(form,"accessoryPath")!=null || AccessoryEnabled(form))throw new Exception("preview used real accessory preferences");
   form.ShowInTaskbar=false;form.StartPosition=FormStartPosition.Manual;form.Location=new Point(-30000,-30000);
   form.Show();Application.DoEvents();
   t.GetMethod("LoadAccessorySettings",A).Invoke(form,new object[]{path});
   return form;
  };
  using(var form=preview()) {
   object toggle=Field(form,"accessorySynthesis");
   var save=(Button)Field(form,"saveAccessory");
   if(Choice(toggle)||AccessoryEnabled(form)||save.Enabled||File.Exists(path))throw new Exception("accessory synthesis default on");
   SetChoice(toggle,true);
   if(!save.Enabled||AccessoryEnabled(form)||File.Exists(path))throw new Exception("unsaved accessory option took effect");
   var session=Field(form,"session");
   session.GetType().GetField("NextAccessoryCheckUtc",A).SetValue(session,DateTime.UtcNow.AddHours(1));
   save.PerformClick();
   if(!AccessoryEnabled(form)||save.Enabled||string.Join("/",File.ReadAllLines(path))!="enabled=1/source=bag/grades=111"||
      (DateTime)Field(session,"NextAccessoryCheckUtc")!=DateTime.MinValue||AllowedMaterials(form)!="0000")
    throw new Exception("accessory opt-in failed or changed materials");
   ((ScrollableControl)Field(form,"dashboardPage")).ScrollControlIntoView(save.Parent);
   Application.DoEvents();
   using(var bitmap=new Bitmap(form.Width,form.Height)) {
    form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));
    bitmap.Save(Path.Combine(root,"ui-accessories.png"));
   }
   SetChoice(toggle,false);form.Close();
  }
  using(var form=preview()) {
   var toggle=(Control)Field(form,"accessorySynthesis");
   var save=(Button)Field(form,"saveAccessory");
   if(!Choice(toggle)||!AccessoryEnabled(form)||save.Enabled)throw new Exception("accessory opt-in did not survive reopen");
   t.GetMethod("ApplyResumeOptions",A).Invoke(form,new object[]{new[]{"--watch-resume","42-100","111100000010","1"}});
   var session=Field(form,"session");
   session.GetType().GetField("AccessoryCrafted",A).SetValue(session,8);
   t.GetField("busy",A).SetValue(form,true);
   t.GetMethod("RefreshControls",A).Invoke(form,null);
   if(!Choice(toggle)||toggle.Enabled||save.Enabled||((Control)Field(form,"accessoryCraftValue")).Text!="本轮已合成 8 次" ||
      ((Control)Field(form,"craftValue")).Text!="0"||((Control)Field(form,"materialCraftValue")).Text!="0")
    throw new Exception("accessory lock, watcher restore or count separation failed");
   t.GetField("busy",A).SetValue(form,false);
   t.GetMethod("RefreshControls",A).Invoke(form,null);
   SetChoice(toggle,false);save.PerformClick();
   if(AccessoryEnabled(form)||File.ReadAllLines(path)[0]!="enabled=0")throw new Exception("accessory opt-out failed");
   form.Close();
  }
  using(var form=preview()) {
   if(AccessoryEnabled(form))throw new Exception("accessory opt-out did not survive reopen");
   foreach(string bad in new[]{"", "enabled=1\nsource=bag+all\ngrades=111","enabled=1\nsource=bag\ngrades=1111",
                              "enabled=2\nsource=bag\ngrades=111","enabled=1\nsource=bag\ngrades=111\nextra=1"}) {
    File.WriteAllText(path,bad);
    t.GetMethod("LoadAccessorySettings",A).Invoke(form,new object[]{path});
    if(Choice(Field(form,"accessorySynthesis"))||AccessoryEnabled(form)||File.ReadAllText(path)!=bad)
     throw new Exception("malformed accessory preferences enabled synthesis or were overwritten");
   }
   // Use the isolated file as a parent directory to force a write failure.
   t.GetMethod("LoadAccessorySettings",A).Invoke(form,new object[]{Path.Combine(path,"blocked.ini")});
   SetChoice(Field(form,"accessorySynthesis"),true);
   var save=(Button)Field(form,"saveAccessory");
   save.PerformClick();
   if(AccessoryEnabled(form)||!save.Enabled||!((Control)Field(form,"accessoryStatus")).Text.Contains("未保存"))
    throw new Exception("failed write unexpectedly applied accessory preference");
   form.Close();
  }
  Console.WriteLine("PASS accessory settings opt-in, explicit save, reopen, watcher, split counts, malformed files and failed writes");
 }
 static string AllowedMaterials(Form form){
  object settings=Field(form,"materialSettings");
  bool[] mask=(bool[])settings.GetType().GetMethod("Allowed",A).Invoke(settings,null);
  return new string(Array.ConvertAll(mask,flag=>flag?'1':'0'));
 }
 static void MaterialOptions(Assembly app,string root) {
  var t=app.GetType("AssistantV2");
  string path=Path.Combine(root,"isolated-material.ini");
  Func<Form> preview=()=>{
   var form=(Form)Activator.CreateInstance(t,A,null,new object[]{false,false,true},null);
   if(Field(form,"materialPath")!=null || AllowedMaterials(form)!="0000")throw new Exception("preview used real material preferences");
   form.ShowInTaskbar=false;form.StartPosition=FormStartPosition.Manual;form.Location=new Point(-30000,-30000);
   form.Show();Application.DoEvents();
   t.GetMethod("LoadMaterialSettings",A).Invoke(form,new object[]{path});
   return form;
  };
  using(var form=preview()) {
   object toggle=Field(form,"materialSynthesis");
   var grades=(Array)Field(form,"materialGrades");
   var save=(Button)Field(form,"saveMaterial");
   if(Choice(toggle)||AllowedMaterials(form)!="0000"||save.Enabled||File.Exists(path))throw new Exception("missing config enabled material synthesis");
   SetChoice(toggle,true);
   if((string)t.GetMethod("MaterialBits",A).Invoke(form,null)!="1111"||!save.Enabled||AllowedMaterials(form)!="0000"||File.Exists(path))
    throw new Exception("unsaved material options took effect");
   var session=Field(form,"session");
   session.GetType().GetField("NextMaterialCheckUtc",A).SetValue(session,DateTime.UtcNow.AddHours(1));
   save.PerformClick();
   if(AllowedMaterials(form)!="1111"||save.Enabled||string.Join("/",File.ReadAllLines(path))!="enabled=1/source=bag+all/grades=1111")
    throw new Exception("saving common through legendary material preferences failed");
   if((DateTime)Field(session,"NextMaterialCheckUtc")!=DateTime.MinValue)
    throw new Exception("saving preferences kept the previous material cooldown");
   Application.DoEvents();
   using(var bitmap=new Bitmap(form.Width,form.Height)) {
    form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));
    bitmap.Save(Path.Combine(root,"ui-materials.png"));
   }
   foreach(var grade in grades)SetChoice(grade,false);
   if(save.Enabled||AllowedMaterials(form)!="1111")throw new Exception("empty selection permitted");
   SetChoice(grades.GetValue(1),true);SetChoice(grades.GetValue(2),true);
   save.PerformClick();
   if(AllowedMaterials(form)!="0110"||!Choice(Field(form,"materials")))throw new Exception("material mask or storage changed");
   SetChoice(toggle,false);form.Close();
  }
  using(var form=preview()) {
   var toggle=(Control)Field(form,"materialSynthesis");
   var save=(Button)Field(form,"saveMaterial");
   if(!Choice(toggle)||AllowedMaterials(form)!="0110"||save.Enabled)throw new Exception("material preferences did not survive reopen");
   t.GetMethod("ApplyResumeOptions",A).Invoke(form,new object[]{new[]{"--watch-resume","42-100","111100000010","1"}});
   if(AllowedMaterials(form)!="0110"||Choice(Field(form,"materials")))throw new Exception("watch changed material grades or forced storage");
   var session=Field(form,"session");
   session.GetType().GetField("Crafted",A).SetValue(session,17);
   session.GetType().GetField("MaterialCrafted",A).SetValue(session,9);
   t.GetField("busy",A).SetValue(form,true);
   t.GetMethod("RefreshControls",A).Invoke(form,null);
   if(toggle.Enabled || save.Enabled || ((Control)Field(form,"craftValue")).Text!="17" ||
      ((Control)Field(form,"materialCraftValue")).Text!="9")throw new Exception("busy controls or counter separation failed");
   t.GetField("busy",A).SetValue(form,false);
   t.GetMethod("RefreshControls",A).Invoke(form,null);
   SetChoice(toggle,false);save.PerformClick();
   if(AllowedMaterials(form)!="0000" || File.ReadAllLines(path)[0]!="enabled=0")throw new Exception("material opt-out failed");
   form.Close();
  }
  using(var form=preview()) {
   if(AllowedMaterials(form)!="0000")throw new Exception("opt-out did not survive reopen");
   foreach(string bad in new[]{"", "enabled=1\nsource=unknown\ngrades=1111","enabled=1\nsource=bag+all\ngrades=0000",
                               "enabled=1\nsource=bag+all\ngrades=11111","enabled=1\nsource=bag+all\ngrades=1x01"}) {
    File.WriteAllText(path,bad);
    t.GetMethod("LoadMaterialSettings",A).Invoke(form,new object[]{path});
    if(Choice(Field(form,"materialSynthesis"))||AllowedMaterials(form)!="0000"||File.ReadAllText(path)!=bad)
     throw new Exception("malformed material preferences enabled synthesis or were overwritten");
   }
   form.Close();
  }
  Console.WriteLine("PASS material settings opt-in, explicit save, reopen, watcher, split counts and malformed files");
 }
 [STAThread]static int Main(string[] args){try {
  var app=Assembly.LoadFrom(args[0]);AppDomain.CurrentDomain.AssemblyResolve+=delegate(object s,ResolveEventArgs e){return new AssemblyName(e.Name).Name==app.GetName().Name?app:null;};
  app.GetType("GameVision").GetMethod("SetProcessDpiAwarenessContext",A).Invoke(null,new object[]{new IntPtr(-4)});
  var config=Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(args[0]),"AntdUI.dll")).GetType("AntdUI.Config");
  config.GetProperty("Animation",A).SetValue(null,false,null);
  var mode=config.GetProperty("Mode",A);
  mode.SetValue(null,Enum.Parse(mode.PropertyType,"Light"),null);
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  using(var form=(Form)Activator.CreateInstance(app.GetType("AssistantV2"),A,null,new object[]{false,false,true},null)) {
      form.ShowInTaskbar=false;form.StartPosition=FormStartPosition.Manual;form.Location=new Point(-30000,-30000);form.Show();Application.DoEvents();
   foreach(string name in new[]{"overview","compact","analytics"}) {
    if(name=="compact")form.Size=form.MinimumSize;
    if(name=="analytics") CheckDps(form);
    form.PerformLayout();Application.DoEvents();using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(Point.Empty,bitmap.Size));bitmap.Save(Path.Combine(args[1],"ui-"+name+".png"));}
   }
   form.Close();
  }
  // Exercise the same startup options without registering hotkeys or starting the robot.
  using (var form=(Form)Activator.CreateInstance(app.GetType("AssistantV2"),A,null,new object[]{false,false,true,true},null)) {
   if(!StartupProtected(form))throw new Exception("unprotected initial window");
   bool activated=false;
   form.Activated+=delegate {activated=true;};
   form.ShowInTaskbar=false;
   form.StartPosition=FormStartPosition.Manual;
   form.Location=new Point(-30000,-30000);
   var t=form.GetType();
   var argsForResume=new[]{"--start-minimized","--resume-white-synthesis","--resume-legendary-synthesis"};
   t.GetMethod("ApplyResumeOptions",A).Invoke(form,new object[]{argsForResume});
   var grades=(bool[])t.GetMethod("Allowed",A).Invoke(form,null);
   for(int i=0;i<grades.Length;i++)if(grades[i]!=(i<4))throw new Exception("unexpected resume grade: "+i);
   if(form.Opacity!=0 || !StartupProtected(form))throw new Exception("startup frame could take focus");
   form.Show();Application.DoEvents();
   if(activated || form.WindowState!=FormWindowState.Minimized || form.Opacity!=1 || !StartupProtected(form))
    throw new Exception("minimized start activated the window or left it invisible");
   form.WindowState=FormWindowState.Normal;Application.DoEvents();
   if(StartupProtected(form))throw new Exception("normal activation blocked after restore");
   form.Close();
  }
  using (var form=(Form)Activator.CreateInstance(app.GetType("AssistantV2"),A,null,new object[]{false,false,true},null)) {
   var t=form.GetType();
   Func<string,bool> enabled = name => {
    var control=t.GetField(name,A).GetValue(form);
    return (bool)control.GetType().GetProperty("Checked",A).GetValue(control,null);
   };
   var watch=app.GetType("SessionWatch");
   var selected=new[]{true,false,true,false,false,true,false,false,true};
   foreach(bool corrosion in new[]{true,false}) {
    string snapshot=(string)watch.GetMethod("Options",A).Invoke(null,new object[]{selected,!corrosion,corrosion,corrosion});
    if(snapshot.Length!=12 || (bool)watch.GetMethod("ValidOptions",A).Invoke(null,new object[]{snapshot+"x"}))
     throw new Exception("invalid session options accepted");
    t.GetMethod("ApplyResumeOptions",A).Invoke(form,new object[]{new[]{"--watch-resume","42-100",snapshot,"1"}});
    var allowed=(bool[])t.GetMethod("Allowed",A).Invoke(form,null);
    for(int i=0;i<allowed.Length;i++)if(allowed[i]!=(selected[i]&&!(i==0&&corrosion)))throw new Exception("watch grade "+i);
    if(!enabled("background")||enabled("materials")==corrosion||enabled("chests")!=corrosion||
     enabled("corrosion")!=corrosion||form.Opacity!=0||!StartupProtected(form))throw new Exception("watch option mismatch");
   }
  }
  RunOptions(app,args[1]);
  CorrosionOptions(app,args[1]);
  MaterialOptions(app,args[1]);
  AccessoryOptions(app,args[1]);
  Console.WriteLine("Rendered overview, compact and analytics layouts; verified minimized resume and session choices");return 0;
 }catch(Exception e){while(e!=null){Console.WriteLine(e.GetType().FullName+" "+e.Message);e=e.InnerException;}return 1;}}
}
