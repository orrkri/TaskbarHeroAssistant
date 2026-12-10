using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

// Only reads the purple balance above a recognised cube, at the game's native resolution.
public static class CorrosionPollution
{
    public const int Unknown = -1;
    private const int Width = 97, Height = 20, Left = 22, Top = 5, DigitsWidth = 70, DigitsHeight = 13;
    private static readonly string[] balances = { "304", "309", "332", "446", "447", "448", "453", "461", "472", "481", "491", "495" };
    private static readonly Color[,] reference = LoadReference();
    // Horizontal native cell boundaries in the right-aligned three-digit layout.
    // Repeated 3/4/6/7/8 across actual captures measure a 6.25-pixel advance.
    private static readonly int[] cellEdges = {48,55,61,69};
    private sealed class Glyph
    {
        internal char Digit;
        internal int Position;
        internal byte[,] Ink, Cell;
    }
    private static readonly List<Glyph> observedDigits = LoadObservedDigits();

    private static Color[,] LoadReference()
    {
        using (Stream stream = RecognitionAssets.Open("corrosion-pollution-counter.png"))
        {
            if (stream == null) return null;
            using (var bmp = new Bitmap(stream))
            {
                if (bmp.Width != Width || bmp.Height != Height*balances.Length) return null;
                var result = new Color[bmp.Height, Width];
                for (int y = 0; y < bmp.Height; y++)
                    for (int x = 0; x < Width; x++) result[y, x] = bmp.GetPixel(x, y);
                return result;
            }
        }
    }

    // Each sample retains the full native antialiasing and vertical position.
    private static List<Glyph> LoadObservedDigits()
    {
        var samples = new List<Glyph>();
        if (reference == null) return samples;
        for (int n=0; n<balances.Length; n++)
        {
            var image = new byte[DigitsHeight,DigitsWidth];
            for (int y=0; y<DigitsHeight; y++)
                for (int x=0; x<DigitsWidth; x++)
                {
                    var c = reference[n*Height+Top+y, Left+x];
                    image[y,x] = (byte)Math.Max(0, c.B-c.G);
                }
            var boxes = Glyphs(image);
            if (boxes.Count != balances[n].Length) continue;
            for (int i=0; i<boxes.Count; i++)
            {
                var box=boxes[i];
                var sample=new byte[DigitsHeight,box.Width];
                for (int y=0; y<DigitsHeight; y++)
                    for (int x=0; x<box.Width; x++) sample[y,x]=image[y,box.Left+x];
                var cell=new byte[DigitsHeight,cellEdges[i+1]-cellEdges[i]];
                for (int y=0; y<DigitsHeight; y++)
                    for (int x=0; x<cell.GetLength(1); x++) cell[y,x]=image[y,cellEdges[i]+x];
                samples.Add(new Glyph{Digit=balances[n][i],Position=i,Ink=sample,Cell=cell});
            }
        }
        return samples;
    }

    private static string NativeDigits(byte[,] image, List<Rectangle> boxes,out string projectedDigits)
    {
        var text = new char[boxes.Count];
        var projections = new char[boxes.Count];
        projectedDigits=null;
        for (int i=0; i<boxes.Count; i++)
        {
            Rectangle box=boxes[i];
            text[i]='?';
            int nearMask=0;
            foreach (var known in observedDigits)
            {
                byte[,] sample=known.Ink;
                if (sample.GetLength(1)!=box.Width) continue;
                int maxDifference=0;
                for (int y=0; y<DigitsHeight && maxDifference<=16; y++)
                    for (int x=0; x<box.Width; x++)
                        maxDifference=Math.Max(maxDifference,Math.Abs(sample[y,x]-image[y,box.Left+x]));
                if (maxDifference<=16) nearMask |= 1 << (known.Digit-'0');
                if (maxDifference>6) continue;
                if (text[i]!='?' && text[i]!=known.Digit) return null;
                text[i]=known.Digit;
            }
            if (text[i]!='?' && (nearMask & (nearMask-1))!=0) return null;
            projections[i]=text[i];
            if (text[i]=='?' && boxes.Count==3 && box.Left>=cellEdges[i] && box.Right<=cellEdges[i+1])
                text[i]=AtNativePhase(image,i,out projections[i]);
            if (text[i]=='\0') return null;
        }
        projectedDigits=new string(projections);
        return new string(text);
    }

    private static char AtNativePhase(byte[,] image, int position,out char projection)
    {
        int nearMask=0, competingMask=0;
        char match='?', near='?';
        foreach (var sample in observedDigits)
        {
            int shift=(position-sample.Position)*25; // quarter pixels of horizontal advance
            int max=0;
            for (int x=cellEdges[position]; x<cellEdges[position+1] && max<=28; x++)
            {
                int quarters=4*(x-cellEdges[sample.Position])-shift;
                int source=(int)Math.Floor(quarters/4.0), weight=quarters-4*source;
                for (int y=0; y<DigitsHeight; y++)
                {
                    int a=source>=0 && source<sample.Cell.GetLength(1) ? sample.Cell[y,source] : 0;
                    int b=source+1>=0 && source+1<sample.Cell.GetLength(1) ? sample.Cell[y,source+1] : 0;
                    int expected=(a*(4-weight)+b*weight+2)/4;
                    max=Math.Max(max,Math.Abs(expected-image[y,x]));
                }
            }
            if (max<=28) competingMask |= 1 << (sample.Digit-'0');
            if (max<=16)
            {
                nearMask |= 1 << (sample.Digit-'0');
                near=sample.Digit;
            }
            if (max<=6) match=sample.Digit;
        }
        // A less exact projection identifies a rendering candidate only. It
        // cannot supply the balance; two complete OCR readings must corroborate it.
        projection=(competingMask & (competingMask-1))==0 ? near : '?';
        if (match!='?' && (nearMask & (nearMask-1))!=0) return '\0';
        if (match!='?') projection=match;
        return match;
    }

    private static bool Disagrees(string native, string digits)
    {
        for (int i=0; i<native.Length; i++)
            if (native[i]!='?' && native[i]!=digits[i]) return true;
        return false;
    }

    // A clean, complete reading can veto the native match. A fragment or an
    // unreadable rendering cannot substitute for any of the matched glyphs.
    private static bool ConflictingNumber(string text, string native)
    {
        string compact=Regex.Replace(text ?? "", @"\s", "");
        return compact.Length>=native.Length && Regex.IsMatch(compact,@"^[0-9]+$") && compact!=native;
    }

    public static int Read(byte[] bgra, int width, int height, Point cube, Func<Bitmap,string> ocr)
    {
        if (reference == null || bgra == null || width <= 0 || height <= 0 ||
            (long)width * height * 4 != bgra.LongLength) return Unknown;
        int left = cube.X + 2, top = cube.Y - 20;
        if (left < 0 || top < 0 || left > width - Width || top > height - Height) return Unknown;
        byte[,] strength = new byte[DigitsHeight, DigitsWidth];
        int mismatches = 0;
        int changedBackground = 0;
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            int i = ((top + y) * width + left + x) * 4;
            int b = bgra[i], g = bgra[i + 1], r = bgra[i + 2];
            if (x < Left || x >= Left + DigitsWidth || y < Top || y >= Top + DigitsHeight)
            {
                // Entire icon, purple frame and blank margins must agree.
                Color target = reference[y, x];
                if (Math.Abs(target.R - r) > 16 || Math.Abs(target.G - g) > 16 || Math.Abs(target.B - b) > 16)
                    if (++mismatches > 12) return Unknown;
                continue;
            }
            // The label consists of purple text on a neutral dark bar. Reject
            // foreign colours and holes instead of interpreting an occluded number.
            int signal = b - g;
            if (g < 45 || g > 165 || signal < -3 || signal > 90 ||
                Math.Abs((r - g) - 0.58 * signal) > 7) return Unknown;
            Color original = reference[y, x];
            if (signal <= 3 && original.B - original.G <= 3 &&
                Math.Abs(g - original.G) > 5 && ++changedBackground > 1) return Unknown;
            if ((y == Top || y == Top + DigitsHeight - 1) && signal > 8) return Unknown;
            strength[y - Top, x - Left] = (byte)Math.Max(0, signal);
        }
        var glyphs = Glyphs(strength);
        if (glyphs.Count == 0 || glyphs.Count > 9) return Unknown;
        int last = glyphs[glyphs.Count - 1].Right;
        if (last < DigitsWidth - 5 || last > DigitsWidth - 1) return Unknown;
        string projectedDigits;
        string nativeDigits = NativeDigits(strength,glyphs,out projectedDigits);
        if (nativeDigits == null) return Unknown;
        bool completeNative = nativeDigits.IndexOf('?') < 0;
        int nativeValue=Unknown;
        if (completeNative && (Number(nativeDigits,glyphs.Count)==null || !int.TryParse(nativeDigits,
            NumberStyles.None,CultureInfo.InvariantCulture,out nativeValue))) return Unknown;
        if (ocr == null) return nativeValue;

        try
        {
            // Nearby native digits can share antialiased edge pixels. Present the
            // independently located glyphs with a white gutter to the OCR engine.
            byte[,] spaced = Separate(strength, glyphs);
            string text;
            // Smooth subpixel antialiasing when every glyph has an unambiguous
            // rendering candidate. Unsupported shapes retain two different filters.
            bool useProjection=projectedDigits.IndexOf('?')<0;
            using (var direct = Enlarged(spaced, useProjection, 4)) text = ocr(direct);
            if (completeNative)
            {
                if (ConflictingNumber(text,nativeDigits)) return Unknown;
                using (var contrast = Enlarged(spaced, true, 5)) text = ocr(contrast);
                if (ConflictingNumber(text,nativeDigits)) return Unknown;
                // The caller samples independent frames again before the click
                // and during the receipt. This method returns a value for one frame.
                return nativeValue;
            }
            string firstText=text;
            string first = Number(firstText, glyphs.Count);
            string evidence=useProjection ? projectedDigits : nativeDigits;
            if (first != null && Disagrees(evidence,first)) return Unknown;
            using (var contrast = Enlarged(spaced, true, 5)) text = ocr(contrast);
            string check = Number(text, glyphs.Count);
            if (check != null && Disagrees(evidence,check)) return Unknown;
            // A previously unseen subpixel shape can defeat one rendering. If just
            // one complete result survives, corroborate it using the original spacing.
            // A disagreement is final; two missing readings cannot reach consensus.
            if (first == null && check == null) return Unknown;
            if (first != null && check != null && first != check) return Unknown;
            if (first == null || check == null)
            {
                string candidate=first ?? check;
                if (ConflictingNumber(first==null ? firstText : text,candidate)) return Unknown;
                using (var original = Enlarged(strength, true, 4)) text=ocr(original);
                if (Number(text,glyphs.Count)!=candidate) return Unknown;
                first=candidate;
            }
            int result;
            return int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out result) ? result : Unknown;
        }
        catch (InvalidOperationException) { return nativeValue; } // OCR unavailable; unmatched digits still return Unknown.
    }

    private static List<Rectangle> Glyphs(byte[,] strength)
    {
        var result = new List<Rectangle>();
        int first = -1;
        for (int x = 0; x <= DigitsWidth; x++)
        {
            bool ink = false;
            if (x < DigitsWidth)
                for (int y = 0; y < DigitsHeight; y++) ink |= strength[y, x] > 35;
            if (ink && first < 0) first = x;
            if (ink || first < 0) continue;
            if (x - first < 2 || x - first > 7) return new List<Rectangle>();
            if (result.Count > 0)
            {
                // The game uses a fixed advance even for a narrow 1. Compare
                // centres to allow two thin glyphs without accepting a missing digit.
                var previous = result[result.Count-1];
                int twiceAdvance = first+x-previous.Left-previous.Right;
                if (twiceAdvance < 9 || twiceAdvance > 16) return new List<Rectangle>();
            }
            int top = DigitsHeight, bottom = -1;
            for (int bx = first; bx < x; bx++)
                for (int y = 0; y < DigitsHeight; y++)
                    if (strength[y, bx] > 35) { top = Math.Min(top, y); bottom = Math.Max(bottom, y); }
            if (bottom - top < 5 || bottom - top > 9) return new List<Rectangle>();
            result.Add(Rectangle.FromLTRB(first, top, x, bottom + 1));
            first = -1;
        }
        return result;
    }

    private static byte[,] Separate(byte[,] strength, List<Rectangle> glyphs)
    {
        const int gap = 3;
        int width = 1;
        foreach (var box in glyphs) width += box.Width + gap;
        var result = new byte[DigitsHeight, Math.Max(DigitsWidth, width)];
        int offset = 1;
        foreach (var box in glyphs)
        {
            for (int x = 0; x < box.Width; x++)
                for (int y = 0; y < DigitsHeight; y++) result[y,offset+x] = strength[y,box.Left+x];
            offset += box.Width + gap;
        }
        return result;
    }

    private static Bitmap Enlarged(byte[,] strength, bool smooth, int scale)
    {
        int width = strength.GetLength(1);
        const int pad = 20;
        var output = new Bitmap(width * scale + 2 * pad, DigitsHeight * scale + 2 * pad, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(output)) g.Clear(Color.White);
        using (var source = new Bitmap(width, DigitsHeight, PixelFormat.Format32bppArgb))
        {
            for (int y = 0; y < DigitsHeight; y++)
            for (int x = 0; x < width; x++)
            {
                int ink = Math.Min(255, Math.Max(0, strength[y, x] - 4) * 8);
                source.SetPixel(x, y, Color.FromArgb(255 - ink, 255 - ink, 255 - ink));
            }
            using (var g = Graphics.FromImage(output))
            using (var options = new ImageAttributes())
            {
                g.InterpolationMode = smooth ? System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic :
                    System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                options.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                g.DrawImage(source, new Rectangle(pad, pad, scale * width, scale * DigitsHeight),
                    0, 0, width, DigitsHeight, GraphicsUnit.Pixel, options);
            }
        }
        return output;
    }

    private static string Number(string text, int count)
    {
        string compact = Regex.Replace(text ?? "", @"\s", "");
        return compact.Length == count && Regex.IsMatch(compact, @"^(?:0|[1-9][0-9]*)$") ? compact : null;
    }
}
