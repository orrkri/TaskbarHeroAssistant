using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;

// A tooltip is already located by Recognition.TooltipBodies. On the game's native
// raster the small Chinese quality line often disappears from Windows OCR. Use
// the actual labels on a single panel; item art and the bag-slot colour are not evidence.
public static class CorrosionTooltipEvidence
{
    private static readonly Color[,] labels = LoadLabels();

    private static Color[,] LoadLabels()
    {
        using (Stream resource = RecognitionAssets.Open("corrosion-tooltip-labels.png"))
        {
            if (resource == null) return null;
            using (var image = new Bitmap(resource))
            {
                var pixels = new Color[image.Width, image.Height];
                for (int y = 0; y < image.Height; y++)
                    for (int x = 0; x < image.Width; x++)
                        pixels[x, y] = image.GetPixel(x, y);
                return pixels;
            }
        }
    }

    private static bool Matches(Bitmap crop, int x, int y, int row, int width, int height)
    {
        if (x < 0 || y < 0 || x + width > crop.Width || y + height > crop.Height ||
            width > labels.GetLength(0) || row * 16 + height > labels.GetLength(1)) return false;
        int allowed = width * height / 40;
        for (int dy = 0; dy < height; dy++)
        {
            for (int dx = 0; dx < width; dx++)
            {
                Color expected = labels[dx, row * 16 + dy];
                Color actual = crop.GetPixel(x + dx, y + dy);
                if (Math.Abs(expected.R - actual.R) > 20 || Math.Abs(expected.G - actual.G) > 20 ||
                    Math.Abs(expected.B - actual.B) > 20)
                {
                    if (--allowed < 0) return false;
                }
            }
        }
        return true;
    }

    private static bool HasLevelLabel(Bitmap crop)
    {
        // Right-aligned level value can be one, two or three digits.
        for (int y = crop.Height - 89; y <= crop.Height - 83; y++)
            for (int x = crop.Width - 70; x <= crop.Width - 52; x++)
                if (Matches(crop, x, y, 4, 42, 13) || Matches(crop, x, y, 7, 42, 13)) return true;
        return false;
    }

    private enum PanelRole { Unknown, Item, Equipped }

    private static PanelRole ReadPanelRole(Bitmap frame, Rectangle body, int source)
    {
        if (body.Left < 2 || body.Top < 0 || body.Width < 180 || body.Height < 80 ||
            body.Right > frame.Width || body.Bottom > frame.Height) return PanelRole.Unknown;
        // Both panels can appear on either side of the mouse. Use two spots on
        // the continuous outer frame in addition to the distinct footer label.
        bool gold = true, neutral = true;
        foreach (int dy in new int[] { 12, 64 })
        {
            Color pixel = frame.GetPixel(body.Left - 1, body.Top + dy);
            gold &= pixel.R > 150 && pixel.G > 85 && pixel.G < 165 && pixel.B < 65 && pixel.R - pixel.G > 40;
            neutral &= pixel.R >= 48 && pixel.R <= 100 && Math.Abs(pixel.R - pixel.G) < 12 && Math.Abs(pixel.R - pixel.B) < 12;
        }
        bool action = neutral && StorageAction(frame, body);
        for (int dy = -2; dy <= 2; dy++)
        {
            if (action && source == 1 && Matches(frame, body.Right - 86, body.Bottom - 60 + dy, 5, 70, 15))
                return PanelRole.Item;
            // Cube slots have their own action and keyboard hint. The action
            // identifies the source even when another panel also uses the Z key.
            if (action && source == 2 && Matches(frame, body.Left + 29, body.Bottom - 59 + dy, 8, 51, 15) &&
                Matches(frame, body.Right - 93, body.Bottom - 59 + dy, 9, 78, 15))
                return PanelRole.Item;
            if (gold && Matches(frame, body.Left + (body.Width - 86) / 2, body.Bottom - 31 + dy, 6, 86, 14))
                return PanelRole.Equipped;
            // On 1.4 the comparison card can have a grey frame and a raised
            // EQUIPPED footer. The opposite card still needs its source action.
            if (neutral && !action && Matches(frame, body.Left + (body.Width - 86) / 2, body.Bottom - 59 + dy, 6, 86, 14))
                return PanelRole.Equipped;
        }
        // Fractional placement can shift ink between adjacent rows. Still
        // require the full source-specific footer and the right-click icon.
        if (action)
        {
            if (source == 1 && CaptionColumns(frame, body.Right-86, body.Bottom-60, 70, 5, 150, 6500))
                return PanelRole.Item;
            if (source == 2 && CaptionColumns(frame, body.Left+29, body.Bottom-59, 51, 8, 150, 4500) &&
                CaptionColumns(frame, body.Right-93, body.Bottom-59, 78, 9, 150, 7000))
                return PanelRole.Item;
        }
        return PanelRole.Unknown;
    }

    public static List<Rectangle> SelectPanels(Bitmap frame, List<Rectangle> bodies)
    {
        return SelectPanelsForSource(frame, bodies, 1);
    }

    public static List<Rectangle> SelectPanelsForSource(Bitmap frame, List<Rectangle> bodies, int source)
    {
        var selected = new List<Rectangle>(1);
        if ((source != 1 && source != 2) || labels == null || frame == null || bodies == null ||
            bodies.Count < 1 || bodies.Count > 2) return selected;
        Rectangle item = Rectangle.Empty, equipped = Rectangle.Empty;
        foreach (Rectangle body in bodies)
        {
            PanelRole role = ReadPanelRole(frame, body, source);
            if (role == PanelRole.Item && item.IsEmpty) item = body;
            else if (role == PanelRole.Equipped && equipped.IsEmpty) equipped = body;
            else return selected;
        }
        if (item.IsEmpty) return selected;
        if (!equipped.IsEmpty)
        {
            int gap = Math.Max(item.Left, equipped.Left) - Math.Min(item.Right, equipped.Right);
            int overlap = Math.Min(item.Bottom, equipped.Bottom) - Math.Max(item.Top, equipped.Top);
            if (gap < 0 || gap > 16 || overlap < 64) return selected;
        }
        selected.Add(item);
        return selected;
    }

    public static string Complete(string ocr, Bitmap crop, int bodyCount)
    {
        if (labels == null || bodyCount != 1 || crop == null || string.IsNullOrWhiteSpace(ocr)) return ocr;
        string compact = Regex.Replace(ocr, @"\s+", "");
        if (Regex.IsMatch(compact, "材料|灵魂石|已装备|EQUIP|罕见级|稀有级|传奇级|不朽级|至宝级|超凡级|天界级|神圣级|宇宙级",
                          RegexOptions.IgnoreCase)) return ocr;

        string verified = OrdinaryEquipmentLabels(crop, compact);
        return verified == null ? ocr : ocr + "\n" + verified;
    }

    // Used only for the storage scan. A positive result excludes this item from
    // transfer. It cannot authorize a warehouse move, craft or corrosion.
    public static string ReadStorageExclusion(Bitmap frame, List<Rectangle> bodies)
    {
        var targets = SelectPanelsForSource(frame, bodies, 1);
        if (targets.Count != 1) return null;
        using (var crop = frame.Clone(targets[0], frame.PixelFormat))
            return OrdinaryEquipmentLabels(crop, "") == null ? null : "普通级";
    }

    // The backpack action footer has a mouse with its right button lit green.
    // These pixels stay fixed even when the adjacent [Q] hint is antialiased.
    private static bool StorageAction(Bitmap frame, Rectangle body)
    {
        int x = body.Left + 16, y = body.Bottom - 58;
        return (frame.GetPixel(x, y).ToArgb() & 0xffffff) == 0x635447 &&
               (frame.GetPixel(x + 6, y).ToArgb() & 0xffffff) == 0x21cc00 &&
               (frame.GetPixel(x + 8, y + 2).ToArgb() & 0xffffff) == 0x1fb200 &&
               (frame.GetPixel(x + 4, y + 4).ToArgb() & 0xffffff) == 0x181410 &&
               (frame.GetPixel(x + 4, y + 6).ToArgb() & 0xffffff) == 0xd0bfad &&
               (frame.GetPixel(x + 8, y + 10).ToArgb() & 0xffffff) == 0x4a4034;
    }

    // In 1.4 either panel can have a grey border. Only accept a grey pair
    // when both roles are positively identified. A clipped legacy gold
    // comparison still identifies the opposite item. Never change the
    // corrosion source rules based on a storage hover.
    public static Rectangle StoragePanel(Bitmap frame, List<Rectangle> bodies)
    {
        if (frame == null || bodies == null || bodies.Count < 1 || bodies.Count > 2)
            return Rectangle.Empty;
        Rectangle target = Rectangle.Empty, compare = Rectangle.Empty;
        foreach (Rectangle body in bodies)
        {
            if (body.Left < 1 || body.Right >= frame.Width || body.Top < 0 ||
                body.Bottom > frame.Height || body.Width < 180 || body.Height < 73)
                return Rectangle.Empty;
            bool neutral = true, gold = true;
            foreach (int x in new[] { body.Left - 1, body.Right })
            foreach (int y in new[] { body.Top + 12, body.Top + 64 })
            {
                Color c = frame.GetPixel(x, y);
                neutral &= c.R >= 48 && c.R <= 100 && Math.Abs(c.R - c.G) < 12 && Math.Abs(c.R - c.B) < 12;
                gold &= c.R > 150 && c.G > 85 && c.G < 165 && c.B < 65 && c.R - c.G > 40;
            }
            if (neutral && target.IsEmpty) target = body;
            else if (neutral && compare.IsEmpty)
            {
                if (labels == null) return Rectangle.Empty;
                bool firstAction = StorageAction(frame, target);
                if (firstAction == StorageAction(frame, body)) return Rectangle.Empty;
                compare = firstAction ? body : target;
                if (!firstAction) target = body;
                if (!Matches(frame, compare.Left + (compare.Width - 86) / 2, compare.Bottom - 59, 6, 86, 14))
                    return Rectangle.Empty;
            }
            else if (gold && compare.IsEmpty) compare = body;
            else return Rectangle.Empty;
        }
        if (target.IsEmpty || (compare.IsEmpty && !StorageAction(frame, target))) return Rectangle.Empty;
        if (!compare.IsEmpty)
        {
            int gap = Math.Max(target.Left, compare.Left) - Math.Min(target.Right, compare.Right);
            int overlap = Math.Min(target.Bottom, compare.Bottom) - Math.Max(target.Top, compare.Top);
            if (gap < 0 || gap > 16 || overlap < 64) return Rectangle.Empty;
        }
        return target;
    }

    // Fractional vertical placement redistributes ink across adjacent rows.
    // Compare the three colour totals in every column of the entire caption.
    private static bool GradeColumns(Bitmap crop, int row, int peak, int total)
    {
        return CaptionColumns(crop, 54, 36, 36, row, peak, total);
    }

    private static bool CaptionColumns(Bitmap crop, int left, int top, int width, int row, int peak, int total)
    {
        if (left < 0 || top < 0 || crop.Width < left+width || crop.Height < top+15 || labels.GetLength(0) < width ||
            labels.GetLength(1) < row * 16 + 15) return false;
        int error = 0;
        for (int x = 0; x < width; x++)
        {
            int r = 0, g = 0, b = 0;
            for (int y = 0; y < 15; y++)
            {
                Color expected = labels[x, row * 16 + y], actual = crop.GetPixel(left+x,top+y);
                r += actual.R - expected.R;
                g += actual.G - expected.G;
                b += actual.B - expected.B;
            }
            if (Math.Abs(r) > peak || Math.Abs(g) > peak || Math.Abs(b) > peak) return false;
            error += Math.Abs(r) + Math.Abs(g) + Math.Abs(b);
        }
        return error <= total;
    }

    // Additional evidence for an already selected backpack comparison. The
    // caller must verify the title and read the same grade independently.
    public static bool MatchesComparisonGrade(Bitmap crop, string grade)
    {
        int row = grade == "传奇级" ? 10 : grade == "不朽级" ? 11 : -1;
        return labels != null && row >= 0 && GradeColumns(crop, row, 130, 3200);
    }

    // Native label rows 10 and 11 are the complete 传奇级 and 不朽级
    // captions, including their colour. A red or yellow icon is insufficient.
    public static string StorageGrade(Bitmap crop)
    {
        if (labels == null) return null;
        for (int dy=-1; dy<=1; dy++)
        for (int dx=-1; dx<=1; dx++)
        {
            if (Matches(crop,54+dx,36+dy,0,36,15)) return "普通级";
            if (Matches(crop,54+dx,36+dy,10,36,15)) return "传奇级";
            if (Matches(crop,54+dx,36+dy,11,36,15)) return "不朽级";
            if (Matches(crop,54+dx,36+dy,12,36,15)) return "罕见级";
            if (Matches(crop,54+dx,36+dy,13,36,15)) return "稀有级";
        }
        if (GradeColumns(crop, 12, 100, 2800)) return "罕见级";
        if (GradeColumns(crop, 13, 100, 2800)) return "稀有级";
        return null;
    }

    private static string OrdinaryEquipmentLabels(Bitmap crop, string compact)
    {
        // Both quality and primary stats must match at the same relative offset.
        for (int dy = -1; dy <= 1; dy++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!Matches(crop, 54 + dx, 36 + dy, 0, 36, 15)) continue;
                if (Matches(crop, 54 + dx, 53 + dy, 1, 38, 16) &&
                    (compact.Contains("需要等级") || compact.Contains("固有属性") || HasLevelLabel(crop)))
                {
                    string suffix = compact.Contains("固有属性") ? "固有属性" : "需要等级";
                    return "普通级\n防御力\n" + suffix;
                }
                if (Matches(crop, 54 + dx, 53 + dy, 2, 49, 16) &&
                    Matches(crop, 54 + dx, 71 + dy, 3, 49, 16))
                    return "普通级\n攻击伤害\n每秒攻击";
            }
        }
        return null;
    }
}
