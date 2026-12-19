using System;
using System.Drawing;

internal static class HeroToolbar
{
    // The 1.4 bar has six buttons instead of five. Their spacing and frames
    // changed, but the gold symbols still use the same two-pixel grid.
    // Half widths of the outer silhouette and the central gap on each row.
    private static readonly int[] CubeWidth = { 1,3,5,3,6,6,6,6,6,6,6,4,2 };
    private static readonly int[] CubeGap = { 0,0,0,0,0,3,1,1,1,1,1,1,1 };
    private static readonly int[] ChestWidth = { -1,5,6,6,6,6,6,6,5,5,5,5,-1 };

    private static bool Gold(Pixels frame, int x, int y)
    {
        int r = frame.R(x,y);
        return r >= 153 && frame.G(x,y) >= 75 && r - frame.B(x,y) > 60;
    }

    private static bool Matches(Pixels frame, int x, int y, bool cube)
    {
        if (Gold(frame,x,y) == cube || !Gold(frame,x-6,y) || !Gold(frame,x+6,y)) return false;
        int[] widths = cube ? CubeWidth : ChestWidth;
        int errors = 0;
        for (int row=0; row<13; row++)
        {
            for (int col=0; col<13; col++)
            {
                int distance = Math.Abs(col-6);
                bool expected = distance <= widths[row];
                // The lid and side faces are separated by two dark notches.
                if (cube) expected &= row==4 ? (distance<=1 || distance>=5) : distance>=CubeGap[row];
                int left = x-13+2*col, top = y-13+2*row;
                for (int dy=0; dy<2; dy++)
                for (int dx=0; dx<2; dx++)
                    if (Gold(frame,left+dx,top+dy) != expected && ++errors > 12) return false;
            }
        }
        return true;
    }

    internal static Point? Find(Scene scene, bool cube)
    {
        if (scene == null || !scene.Hero.HasValue || scene.Frame == null) return null;
        if (cube ? scene.Cube.HasValue : scene.Stash.HasValue) return null;
        Point h = scene.Hero.Value;
        if (!scene.Frame.Contains(new Rectangle(h.X+7,h.Y+378,302,46))) return null;
        Point? found = null;
        for (int y=h.Y+391; y<=h.Y+411; y++)
        for (int x=h.X+20; x<=h.X+296; x++)
        {
            if (!Matches(scene.Frame,x,y,cube)) continue;
            if (found.HasValue) return null;
            found = new Point(x,y);
        }
        return found;
    }
}
