using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;

// Additional act-boss animation frames. Existing reward paths retain their matching rules.
internal static class BossChestFinder
{
    private sealed class Entry {
        internal Template Icon; internal int Left,Top; internal bool Wide;
        internal readonly List<Point> Samples=new List<Point>();
    }
    private static readonly List<Entry> Entries=Load();
    private static List<Entry> Load() {
        var result=new List<Entry>(); var hashes=new HashSet<ulong>();
        foreach(string row in ActBossAssets.Entries) {
            string[] parts=row.Split(',');var icon=new Template(parts[0]);
            ulong hash=icon.P.Hash(new Rectangle(0,0,icon.P.W,icon.P.H));
            if(!hashes.Add(hash))continue;
            var e=new Entry {Icon=icon,Left=Int32.Parse(parts[1]),Top=Int32.Parse(parts[2]),Wide=icon.P.W>44};
            for(int y=0;y<icon.P.H;y++)for(int x=0;x<icon.P.W;x++)
                if(icon.P.Data[(y*icon.P.W+x)*4+3]>=250)e.Samples.Add(new Point(x,y));
            if(e.Samples.Count<40)throw new InvalidOperationException("首领箱模板不完整。");
            result.Add(e);
        }
        return result;
    }
    private static bool Sample(Pixels p,Pixels f,Point at,int x,int y) {
        int a=(at.Y*p.W+at.X)*4,b=((y+at.Y)*f.W+x+at.X)*4;
        return Math.Abs(p.Data[a]-f.Data[b])+Math.Abs(p.Data[a+1]-f.Data[b+1])+Math.Abs(p.Data[a+2]-f.Data[b+2])<=35;
    }
    private static bool Match(Entry e,Pixels f,int x,int y) {
        Pixels p=e.Icon.P;
        if(f==null || !f.Contains(new Rectangle(x,y,p.W,p.H)))return false;
        int sum=0;
        foreach(Point at in e.Samples) {
            int a=(at.Y*p.W+at.X)*4,b=((y+at.Y)*f.W+x+at.X)*4;
            int delta=Math.Abs(p.Data[a]-f.Data[b])+Math.Abs(p.Data[a+1]-f.Data[b+1])+Math.Abs(p.Data[a+2]-f.Data[b+2]);
            if(delta>50)return false;sum+=delta;
        }
        return sum<=e.Samples.Count*9;
    }
    internal static bool Matches(Template icon,Pixels frame,int x,int y) {
        foreach(Entry e in Entries)if(Object.ReferenceEquals(e.Icon,icon))return Match(e,frame,x,y);
        return icon.Matches(frame,x,y);
    }
    internal static ChestTarget Find(Pixels frame,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        if(frame==null)throw new ArgumentNullException("frame");
        foreach(Entry e in Entries) {
            Pixels p=e.Icon.P;
            for(int y=Math.Max(0,frame.H-248);y<=frame.H-p.H;y++) {
                if((y&15)==0)token.ThrowIfCancellationRequested();
                for(int x=0;x<=frame.W-p.W;x++) {
                    if(!Sample(p,frame,e.Samples[e.Samples.Count/2],x,y) ||
                       !Sample(p,frame,e.Samples[e.Samples.Count/4],x,y) ||
                       !Sample(p,frame,e.Samples[e.Samples.Count*3/4],x,y))continue;
                    Rectangle button=new Rectangle(x-e.Left,y-e.Top,56,38);
                    if(!ChestLocator.IsBattleBubble(frame,button,e.Wide) || !Match(e,frame,x,y))continue;
                    return new ChestTarget(e.Icon,new Point(x,y),e.Left,e.Top,"幕首领箱",e.Wide);
                }
            }
        }
        return null;
    }
}
