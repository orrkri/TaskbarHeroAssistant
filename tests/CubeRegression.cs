using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;

internal static class CubeRegression
{
    const BindingFlags Members = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance;
    static Type recognition, sceneType;
    static object vision;
    static string fixtures;
    static Point cube;
    static int passed;

    static object Inspect(Bitmap bitmap) { return recognition.GetMethod("Inspect", Members).Invoke(vision, new object[]{bitmap}); }
    static Rectangle Slot(int index) { return (Rectangle)sceneType.GetMethod("Material", Members).Invoke(null,new object[]{cube,index-1}); }
    static Bitmap ImageFile(string name) { return new Bitmap(Path.Combine(fixtures, name + ".png")); }
    static void Assert(bool test,string label) { if(!test) throw new Exception(label); passed++; Console.WriteLine("PASS " + label); }
    static string Guard(Bitmap bitmap,bool[] enabled,out ulong hash)
    {
        object scene = Inspect(bitmap);
        object[] args = {scene,enabled,null,null};
        string reason=(string)recognition.GetMethod("CubeGuard",Members).Invoke(vision,args);
        hash=(ulong)args[3];
        return reason;
    }
    static void Main(string[] args)
    {
        bool current=args[2]=="fixed";
        bool patched=current || args[2]=="previous";
        var app=Assembly.LoadFrom(args[0]); recognition=app.GetType("Recognition"); sceneType=app.GetType("Scene");
        vision=Activator.CreateInstance(recognition,true); fixtures=args[1];
        var low=new bool[9]; low[0]=low[1]=low[2]=true;
        ulong hash;
        using(var stalled=ImageFile("stalled")) using(var success=ImageFile("success")) using(var result=ImageFile("result"))
        {
            object scene=Inspect(stalled); cube=(Point)sceneType.GetField("Cube",Members).GetValue(scene);
            var frame=sceneType.GetField("Frame",Members).GetValue(scene);
            var qual=recognition.GetMethod("Quality",Members);
            string[] grades=Enumerable.Range(1,9).Select(i=>qual.Invoke(null,new object[]{frame,Slot(i)}).ToString()).ToArray();
            Console.WriteLine(String.Join(",",grades));
            Assert(grades[6]=="Unknown" && grades[8]=="Unknown", "raw slots 7 and 9 are ambiguous");
            Assert((bool)recognition.GetMethod("RecipeAgrees",Members).Invoke(vision,new object[]{scene,Enum.ToObject(app.GetType("Grade"),1)}), "game recipe is common");
            var reason=Guard(stalled,low,out hash);
            Console.WriteLine("stalled verdict: " + (reason ?? "accepted"));
            Assert(patched ? reason==null : reason=="材料品质未获允许（槽 7）", "captured failure frame");
            if(patched) { ulong second; Assert(Guard(stalled,low,out second)==null && second==hash, "same batch has stable confirmation hash"); }
            Assert(Guard(success,low,out hash)==null, "prior successful batch");
            Assert(Guard(result,low,out hash)=="材料不足 9 件", "single result cannot be submitted");
            var disabled=(bool[])low.Clone(); disabled[0]=false;
            Assert(Guard(stalled,disabled,out hash)=="材料品质未获允许（槽 1）", "common disabled");
            foreach(string sample in new[]{"high","rare"})
            using(var mixed=(Bitmap)stalled.Clone()) using(var tile=ImageFile(sample))
            {
                using(var g=Graphics.FromImage(mixed)) g.DrawImageUnscaled(tile,Slot(1).Location);
                string rejected=Guard(mixed,low,out hash);
                Assert(rejected==(sample=="high"?"高品质合成未开启":"材料品质不一致"), "reject substituted " + sample + " item: " + rejected);
            }
            using(var damaged=(Bitmap)stalled.Clone())
            {
                Rectangle slot=Slot(7); damaged.SetPixel(slot.X+33,slot.Y+4,Color.Black);
                damaged.SetPixel(slot.X+5,slot.Y+34,Color.Black);
                Assert(Guard(damaged,low,out hash)==(patched?"未识别材料品质（槽 7）":"材料品质未获允许（槽 7）"), "unconfirmed background stays blocked");
            }
            using(var noRecipe=(Bitmap)stalled.Clone())
            {
                using(var g=Graphics.FromImage(noRecipe)) g.FillRectangle(Brushes.Black,cube.X+125,cube.Y+368,120,40);
                Assert(Guard(noRecipe,low,out hash)!=null, "missing game recipe stays blocked");
            }
            using(var afternoon=ImageFile("nov19-stalled")) using(var noon=ImageFile("nov19-success"))
            {
                object afternoonScene=Inspect(afternoon);
                Assert(cube.Equals(sceneType.GetField("Cube",Members).GetValue(afternoonScene)), "Nov 19 cube origin matches fixtures");
                var afternoonFrame=sceneType.GetField("Frame",Members).GetValue(afternoonScene);
                Assert(qual.Invoke(null,new object[]{afternoonFrame,Slot(1)}).ToString()=="Unknown", "Nov 19 first item is ambiguous to the original recognizer");
                Assert((bool)recognition.GetMethod("RecipeAgrees",Members).Invoke(vision,new object[]{afternoonScene,Enum.ToObject(app.GetType("Grade"),1)}), "Nov 19 game shows common recipe");
                string deniedFirst=patched ? "未识别材料品质（槽 1）" : "材料品质未获允许（槽 1）";
                string verdict=Guard(afternoon,low,out hash);
                Console.WriteLine("Nov 19 19:16 verdict: " + (verdict ?? "accepted"));
                Assert(verdict==(current ? null : deniedFirst), "Nov 19 complete white batch");
                if(current)
                {
                    ulong second;
                    Assert(Guard(afternoon,low,out second)==null && second==hash,"Nov 19 repeated frame confirms same batch");
                    Assert(Guard(afternoon,disabled,out second)=="材料品质未获允许（槽 1）", "Nov 19 common unchecked");
                    Assert(Guard(noon,low,out second)==null && hash!=second, "Nov 19 noon batch accepted with different materials hash");
                }
                using(var missingRecipe=(Bitmap)afternoon.Clone())
                {
                    using(var g=Graphics.FromImage(missingRecipe)) g.FillRectangle(Brushes.Black,cube.X+125,cube.Y+368,120,40);
                    Assert(Guard(missingRecipe,low,out hash)==deniedFirst,"Nov 19 ambiguous item without recipe");
                    using(var tile=result.Clone(Slot(9),result.PixelFormat))
                    using(var g=Graphics.FromImage(missingRecipe)) g.DrawImageUnscaled(tile,Slot(9).Location);
                    Assert(Guard(missingRecipe,low,out hash)==(current ? "材料不足 9 件" : deniedFirst), "eight items and no recipe, empty last cell");
                }
                if(current)
                {
                    using(var high=ImageFile("high")) using(var mixed=(Bitmap)afternoon.Clone())
                    {
                        using(var g=Graphics.FromImage(mixed)) g.DrawImageUnscaled(high,Slot(9).Location);
                        Assert(Guard(mixed,low,out hash)=="高品质合成未开启", "high item in last cell after ambiguous first cell");
                    }
                    using(var unconfirmed=(Bitmap)afternoon.Clone())
                    {
                        Rectangle first=Slot(1); unconfirmed.SetPixel(first.X+35,first.Y+10,Color.Black);
                        Assert(Guard(unconfirmed,low,out hash)==deniedFirst,"damaged outside frame on Nov 19 sample");
                    }
                }
            }
        }
        if(current) using(var full=ImageFile("dec03-full"))
        {
            var scene=Inspect(full);
            cube=(Point)sceneType.GetField("Cube",Members).GetValue(scene);
            var frame=sceneType.GetField("Frame",Members).GetValue(scene);
            var slot=Slot(6);
            Assert(recognition.GetMethod("Quality",Members).Invoke(null,new object[]{frame,slot}).ToString()=="Unknown","Dec 3 raw slot 6 reproduces the failure");
            ulong second;
            Assert(Guard(full,low,out hash)==null && Guard(full,low,out second)==null && second==hash,"full bag, stable nine-item batch");
            var disabled=(bool[])low.Clone(); disabled[0]=false;
            Assert(Guard(full,disabled,out second)!=null,"full bag respects disabled common");
            using(var broken=(Bitmap)full.Clone())
            {
                broken.SetPixel(slot.X+35,slot.Y+10,Color.Black);
                Assert(Guard(broken,low,out second)!=null,"damaged sixth frame");
            }
            using(var obscured=(Bitmap)full.Clone())
            {
                using(var g=Graphics.FromImage(obscured)) g.FillRectangle(Brushes.Black,cube.X+125,cube.Y+368,120,40);
                Assert(Guard(obscured,low,out second)!=null,"no common recipe at full capacity");
            }
            using(var colored=(Bitmap)full.Clone())
            {
                using(var g=Graphics.FromImage(colored)) g.FillRectangle(Brushes.Purple,slot.X+12,slot.Y+2,10,4);
                var coloredFrame=sceneType.GetField("Frame",Members).GetValue(Inspect(colored));
                Assert(recognition.GetMethod("Quality",Members).Invoke(null,new object[]{coloredFrame,slot}).ToString()=="Higher","icon colour can mimic a high grade");
                Assert(Guard(colored,low,out second)==null,"common texture and recipe resolve colourful icon");
            }
            foreach(string sample in new[]{"high","rare"})
            using(var mixed=(Bitmap)full.Clone()) using(var tile=ImageFile(sample))
            {
                using(var g=Graphics.FromImage(mixed)) g.DrawImageUnscaled(tile,slot.Location);
                Assert(Guard(mixed,low,out second)!=null,"reject actual "+sample+" in slot 6");
            }
        }
        Console.WriteLine(passed + " checks passed");
    }
}
