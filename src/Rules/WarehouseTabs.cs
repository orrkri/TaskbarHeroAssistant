using System;
using System.Drawing;

// Fixed-scale stash geometry relative to the anchor produced by Recognition.Inspect.
// The numbered tabs precede the grey unlock button and the green special tab.
public static class WarehouseTabs
{
    public const int MaxPage = 3;
    // A manually selected fourth page can be the starting point, never a destination.
    private const int LastVisiblePage = 4;

    public static Point TabPoint(Point stash, int page)
    {
        if (page < 1 || page > MaxPage) throw new ArgumentOutOfRangeException("page");
        return new Point(checked(stash.X + 32 + (page - 1) * 36), checked(stash.Y + 70));
    }

    private static bool Fits(byte[] data, int width, int height, Point stash, int page)
    {
        return width > 0 && height > 0 && data != null && (long)width * height == data.Length / 4 &&
            data.Length % 4 == 0 && (long)stash.X + 16 >= 0 && (long)stash.Y + 54 >= 0 &&
            (long)stash.X + 46 + (page - 1) * 36 < width && (long)stash.Y + 83 < height;
    }

    private static bool ColorAt(byte[] data, int width, int x, int y, int r, int g, int b)
    {
        int i = (y * width + x) * 4;
        return Math.Abs(data[i + 2] - r) <= 8 && Math.Abs(data[i + 1] - g) <= 8 && Math.Abs(data[i] - b) <= 8;
    }

    private static bool HasFrame(byte[] data, int width, int left, int top, bool active)
    {
        // The selected tab rises four pixels and has a bright gold border. An available
        // unselected tab has an ochre border. The plus button is grey in both positions.
        int r = active ? 198 : 145, g = active ? 130 : 88, b = active ? 29 : 17;
        return ColorAt(data,width,left+3,top,r,g,b) && ColorAt(data,width,left+27,top,r,g,b) &&
            ColorAt(data,width,left,top+6,r,g,b) && ColorAt(data,width,left+30,top+6,r,g,b) &&
            ColorAt(data,width,left,top+12,r,g,b) && ColorAt(data,width,left+30,top+12,r,g,b);
    }

    private static bool NumberPixel(byte[] data, int width, int x, int y)
    {
        int i = (y * width + x) * 4;
        return data[i + 2] > data[i + 1] && data[i + 1] >= data[i] && data[i] > 35 && data[i + 1] > 62;
    }

    private static int ReadTab(byte[] data, int width, Point stash, int page)
    {
        int left = stash.X + 16 + (page - 1) * 36;
        bool active = HasFrame(data,width,left,stash.Y+54,true);
        int top = stash.Y + (active ? 54 : 58);
        if (!active && !HasFrame(data,width,left,top,false)) return 0;
        if (page == 4) return active && HasFour(data,width,left+16,top) ? 2 : 0;
        // The numerals can shift vertically with the selected style. Match their
        // stroke layout across rows, allowing that vertical shift, before targeting a tab.
        int digit = HasThree(data,width,left+16,top) ? 3 : ReadNumber(data,width,left+16,top);
        if (digit != page) return 0;
        return active ? 2 : 1;
    }

    private static int ReadNumber(byte[] data, int width, int center, int top)
    {
        // Columns are offsets from the tab center. A one has a long vertical stroke;
        // a two has a right stroke near its top, a diagonal and a wide bottom bar.
        for (int y=top+8; y<=top+13; y++)
        {
            if (NumberPixel(data,width,center,y) && NumberPixel(data,width,center,y+3) &&
                NumberPixel(data,width,center,y+6) && NumberPixel(data,width,center,y+8) &&
                !NumberPixel(data,width,center-3,y+6) && !NumberPixel(data,width,center+3,y+6) &&
                !NumberPixel(data,width,center-3,y+8) && !NumberPixel(data,width,center+2,y+8)) return 1;
        }
        for (int y=top+8; y<=top+13; y++)
        {
            if (NumberPixel(data,width,center-2,y) && NumberPixel(data,width,center,y) &&
                NumberPixel(data,width,center+1,y+3) && !NumberPixel(data,width,center-2,y+3) &&
                NumberPixel(data,width,center-3,y+9) && NumberPixel(data,width,center,y+9) &&
                NumberPixel(data,width,center+2,y+9)) return 2;
        }
        return 0;
    }

    public static int ActivePage(byte[] data, int width, int height, Point stash)
    {
        if (!Fits(data,width,height,stash,1)) return 0;
        int selected = 0;
        for (int page=1; page<=LastVisiblePage; page++)
        {
            if (!Fits(data,width,height,stash,page) || ReadTab(data,width,stash,page) != 2) continue;
            if (selected != 0) return 0;
            selected = page;
        }
        return selected;
    }

    private static bool HasThree(byte[] data,int width,int center,int top)
    {
        // The middle bar and lower right stroke distinguish 3 from the diagonal in 2.
        for (int y=top+8; y<=top+13; y++)
        {
            if (NumberPixel(data,width,center-2,y) && NumberPixel(data,width,center+1,y) &&
                !NumberPixel(data,width,center-2,y+3) && NumberPixel(data,width,center+2,y+3) &&
                NumberPixel(data,width,center-2,y+4) && NumberPixel(data,width,center,y+4) &&
                !NumberPixel(data,width,center-2,y+7) && NumberPixel(data,width,center+2,y+7) &&
                NumberPixel(data,width,center-3,y+9) && NumberPixel(data,width,center+1,y+9)) return true;
        }
        return false;
    }

    private static bool HasFour(byte[] data,int width,int center,int top)
    {
        // Selected 4 has a right stem, sloped left stroke and wide lower crossbar.
        int y = top + 9;
        return NumberPixel(data,width,center+1,y) && !NumberPixel(data,width,center-2,y) &&
            NumberPixel(data,width,center-2,y+3) && NumberPixel(data,width,center+1,y+3) &&
            NumberPixel(data,width,center-3,y+6) && !NumberPixel(data,width,center-1,y+6) &&
            NumberPixel(data,width,center-4,y+8) && NumberPixel(data,width,center,y+8) &&
            NumberPixel(data,width,center+3,y+8) && !NumberPixel(data,width,center-2,y+11) &&
            NumberPixel(data,width,center+1,y+11);
    }

    public static bool CanSelect(byte[] data, int width, int height, Point stash, int page)
    {
        return page >= 1 && page <= MaxPage && Fits(data,width,height,stash,page) && ReadTab(data,width,stash,page) != 0;
    }
}
