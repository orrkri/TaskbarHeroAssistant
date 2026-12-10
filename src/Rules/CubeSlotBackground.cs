using System.Collections.Generic;
using System.Drawing;

public static class CubeSlotBackground
{
    // The icon overlaps the inner background. The outside bottom and right edges
    // retain the common texture even on items that cover its inner corners.
    private static readonly byte[] Bottom = { 57,56,56,56,57,60,60,60,60,60,60,61,61,61,61,61 };
    private static readonly byte[] Right = { 61,61,61,61,60,60,61,61,61,61,61,60,60,57,61,60 };

    private static int Color(byte[] data, int width, int x, int y)
    {
        int index = (y * width + x) * 4;
        return data[index + 2] << 16 | data[index + 1] << 8 | data[index];
    }

    public static bool IsCommon(byte[] data, int width, int height, Rectangle slot,
                                HashSet<int> greenPalette, HashSet<int> bluePalette)
    {
        if (slot.Width != 36 || slot.Height != 36 || slot.X < 0 || slot.Y < 0 ||
            slot.X > width - 36 || slot.Y > height - 36 || data == null ||
            (long)width * height * 4 != data.Length) return false;
        for (int i = 0; i < Bottom.Length; i++)
        {
            if (Color(data, width, slot.X + 3 + 2*i, slot.Y + 34) != Bottom[i] * 0x010101 ||
                Color(data, width, slot.X + 35, slot.Y + 2 + 2*i) != Right[i] * 0x010101) return false;
        }

        int neutral = 0, green = 0, blue = 0;
        for (int y = 2; y < 32; y++)
            for (int x = 2; x < 34; x++)
            {
                if (x >= 6 && x <= 29 && y >= 6) continue;
                int color = Color(data, width, slot.X + x, slot.Y + y);
                if (color == 0x2d2d2d || color == 0x2f2f2f) neutral++;
                if (greenPalette.Contains(color)) green++;
                if (bluePalette.Contains(color)) blue++;
            }
        if (green >= 8 || blue >= 8) return false;
        // Large icons cover the top and sides. The two inner rows below the
        // level text also expose the common background. Keep the full outer
        // texture check above and the same minimum amount of visible gray.
        for (int y = 32; neutral < 65 && y < 34; y++)
            for (int x = 2; x < 34; x++)
            {
                int color = Color(data, width, slot.X + x, slot.Y + y);
                if (color == 0x2d2d2d || color == 0x2f2f2f) neutral++;
            }
        return neutral >= 65;
    }
}
