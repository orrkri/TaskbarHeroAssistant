using System;
using System.Drawing;
using System.IO;

internal static class TabsRegression
{
    // Fixture origin relative to Scene.Stash, in client coordinates.
    static readonly Point Stash = new Point(-12,-50);
    static int checkedCases;

    static byte[] Bgra(Bitmap image)
    {
        var pixels = new byte[4*image.Width*image.Height];
        for (int y=0; y<image.Height; y++) for (int x=0; x<image.Width; x++)
        {
            Color c = image.GetPixel(x,y); int i=4*(y*image.Width+x);
            pixels[i]=c.B; pixels[i+1]=c.G; pixels[i+2]=c.R; pixels[i+3]=c.A;
        }
        return pixels;
    }
    static void Check(bool ok,string name) { if (!ok) throw new Exception(name); checkedCases++; Console.WriteLine("PASS " + name); }
    static int Active(Bitmap b) { return WarehouseTabs.ActivePage(Bgra(b),b.Width,b.Height,Stash); }
    static bool Can(Bitmap b, int n) { return WarehouseTabs.CanSelect(Bgra(b),b.Width,b.Height,Stash,n); }

    static void Main(string[] args)
    {
        using(var real = new Bitmap(Path.Combine(args[0],"numbered-tabs.png")))
        using(var covered = new Bitmap(Path.Combine(args[0],"covered-tabs.png")))
        {
            Check(Active(real)==1,"page one selected in saved deposit frame");
            Check(Can(real,1) && Can(real,2),"both existing numbered pages targetable");
            Check(!Can(real,0) && !Can(real,3),"unlock and invalid indexes rejected");
            Check(WarehouseTabs.TabPoint(Stash,1)==new Point(20,20) && WarehouseTabs.TabPoint(Stash,2)==new Point(56,20), "click points inside numbered tabs");
            Check(!Can(covered,2),"tooltip covering second tab rejected");
            Check(WarehouseTabs.ActivePage(new byte[4],1,1,Stash)==0 && !WarehouseTabs.CanSelect(null,0,0,Stash,2),"truncated frames rejected");
            using(var immutable=(Bitmap)real.Clone())
            using(var wrong=(Bitmap)real.Clone())
            using(var unlock=(Bitmap)real.Clone())
            using(var second=new Bitmap(Path.Combine(args[0],"numbered-tabs-page2.png")))
            using(var third=new Bitmap(Path.Combine(args[0],"numbered-tabs-page3.png")))
            {
                Check(Active(third)==3 && Can(third,1) && Can(third,2) && Can(third,3),"unlocked page three is a verified destination");
                using(var wrongThird=(Bitmap)third.Clone())
                using(var selectedTwo=second.Clone(new Rectangle(38,2,36,35),second.PixelFormat))
                using(var g=Graphics.FromImage(wrongThird)) {
                    g.DrawImageUnscaled(selectedTwo,74,2);
                    Check(Active(wrongThird)==0,"selected two in third position cannot masquerade as three");
                }
                using(var conflict=(Bitmap)third.Clone())
                using(var selectedOne=real.Clone(new Rectangle(2,2,36,35),real.PixelFormat))
                using(var g=Graphics.FromImage(conflict)) {
                    g.DrawImageUnscaled(selectedOne,2,2);
                    Check(Active(conflict)==0,"simultaneous selected first and third tabs rejected");
                }
                using(var tile=immutable.Clone(new Rectangle(2,2,36,35),immutable.PixelFormat))
                using(var g=Graphics.FromImage(wrong)) g.DrawImageUnscaled(tile,38,2);
                Check(!Can(wrong,2),"misplaced one cannot masquerade as page two");
                using(var plus=immutable.Clone(new Rectangle(74,2,36,35),immutable.PixelFormat))
                using(var g=Graphics.FromImage(unlock)) g.DrawImageUnscaled(plus,38,2);
                Check(!Can(unlock,2),"actual grey plus cannot be clicked as page two");
                Check(Active(second)==2 && Can(second,1) && Can(second,2),"page two selected in saved deposit frame; both numbered pages recognized");
                using(var gold=second.Clone(new Rectangle(38,2,36,35),second.PixelFormat))
                using(var g=Graphics.FromImage(immutable)) g.DrawImageUnscaled(gold,38,2);
                Check(Active(immutable)==0,"two conflicting selected tabs rejected");
            }
        }
        using(var live=new Bitmap(Path.Combine(args[0],"three-pages-second-live.png")))Check(Active(live)==2 && Can(live,3),"live three-page warehouse has selectable inactive third page");
        string fourth = Path.Combine(args[0],"v140-four-pages-fourth.png");
        if (!File.Exists(fourth)) Console.WriteLine("SKIP missing local v140-four-pages-fourth");
        else using (var live = new Bitmap(fourth))
        using (var second = new Bitmap(Path.Combine(args[0],"numbered-tabs-page2.png")))
        using (var selectedTwo = second.Clone(new Rectangle(38,2,36,35),second.PixelFormat))
        {
            Check(Active(live)==4 && Can(live,1) && Can(live,2) && Can(live,3),
                "selected fourth page allows a switch to the saved numbered destination");
            bool rejected = false;
            try { WarehouseTabs.TabPoint(Stash,4); } catch (ArgumentOutOfRangeException) { rejected = true; }
            Check(!Can(live,4) && rejected && WarehouseTabs.MaxPage==3,"fourth page is not a transfer destination");
            using (var hidden=(Bitmap)live.Clone())
            {
                using (var g=Graphics.FromImage(hidden)) g.FillRectangle(Brushes.Black,38,2,36,35);
                Check(Active(hidden)==4 && !Can(hidden,2),"missing second tab stays blocked from page four");
            }
            using (var wrong=(Bitmap)live.Clone())
            {
                using (var g=Graphics.FromImage(wrong)) g.DrawImage(selectedTwo,new Rectangle(110,2,36,35),0,0,36,35,GraphicsUnit.Pixel);
                Check(Active(wrong)==0,"selected two in fourth position cannot masquerade as four");
            }
            using (var g=Graphics.FromImage(live)) g.DrawImage(selectedTwo,new Rectangle(38,2,36,35),0,0,36,35,GraphicsUnit.Pixel);
            Check(Can(live,2) && Active(live)==0,"simultaneous selected second and fourth tabs rejected");
        }
        Console.WriteLine(checkedCases + " checks passed");
    }
}
