using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Text.RegularExpressions;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

internal static class CubeMenuText
{
    // Coordinates come from recognized text, not the selected category or row order.
    internal static Rectangle? FindEquipment(Bitmap source,CancellationToken token) {
        token.ThrowIfCancellationRequested();
        OcrEngine engine=OcrEngine.TryCreateFromLanguage(new Language("zh-Hans"));
        if(engine==null)throw new InvalidOperationException("需要安装中文文字识别。");
        const int scale=3;
        using(var enlarged=new Bitmap(source.Width*scale,source.Height*scale,PixelFormat.Format32bppArgb)) {
            using(Graphics g=Graphics.FromImage(enlarged)) {g.InterpolationMode=InterpolationMode.NearestNeighbor;g.PixelOffsetMode=PixelOffsetMode.Half;g.DrawImage(source,new Rectangle(0,0,enlarged.Width,enlarged.Height));}
            byte[] bytes=new byte[enlarged.Width*enlarged.Height*4];
            BitmapData bits=enlarged.LockBits(new Rectangle(0,0,enlarged.Width,enlarged.Height),ImageLockMode.ReadOnly,PixelFormat.Format32bppArgb);
            try {for(int y=0;y<enlarged.Height;y++)Marshal.Copy(IntPtr.Add(bits.Scan0,y*bits.Stride),bytes,y*enlarged.Width*4,enlarged.Width*4);}
            finally {enlarged.UnlockBits(bits);}
            using(var writer=new DataWriter()) {
                writer.WriteBytes(bytes);
                using(var bitmap=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Bgra8,enlarged.Width,enlarged.Height,BitmapAlphaMode.Ignore)) {
                    var op=engine.RecognizeAsync(bitmap);
                    try {
                        var clock=Stopwatch.StartNew();
                        while(op.Status==AsyncStatus.Started&&clock.ElapsedMilliseconds<5000)if(token.WaitHandle.WaitOne(10))token.ThrowIfCancellationRequested();
                        token.ThrowIfCancellationRequested();
                        if(op.Status!=AsyncStatus.Completed)throw new RetryableOperationException("装备菜单文字识别尚未完成。");
                        Rectangle? found=null;
                        foreach(OcrLine line in op.GetResults().Lines) {
                            if(Regex.Replace(line.Text,@"\s","")!="装备")continue;
                            if(found.HasValue)return null;
                            Rectangle bounds=Rectangle.Empty;
                            foreach(OcrWord word in line.Words) {
                                Windows.Foundation.Rect r=word.BoundingRect;
                                Rectangle part=Rectangle.FromLTRB((int)(r.Left/scale),(int)(r.Top/scale),(int)Math.Ceiling(r.Right/scale),(int)Math.Ceiling(r.Bottom/scale));
                                bounds=bounds.IsEmpty?part:Rectangle.Union(bounds,part);
                            }
                            if(bounds.Width>=8&&bounds.Height>=7)found=bounds;
                        }
                        return found;
                    } finally {try{if(op.Status==AsyncStatus.Started)op.Cancel();}finally{op.Close();}}
                }
            }
        }
    }
}
