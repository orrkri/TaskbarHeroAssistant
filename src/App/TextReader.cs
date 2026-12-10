using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Windows.Foundation;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

internal static class TextReader
{
	[ThreadStatic]
	private static OcrEngine engine;

	internal static string Read(Bitmap bitmap)
	{
		return Read(bitmap, CancellationToken.None);
	}

	internal static string Read(Bitmap bitmap, CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();
		if (bitmap == null)
		{
			throw new ArgumentNullException("bitmap");
		}
		if (engine == null)
		{
			engine = OcrEngine.TryCreateFromLanguage(new Language("zh-Hans"));
		}
		if (engine == null)
		{
			throw new InvalidOperationException("未安装中文 OCR。");
		}
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		byte[] array = new byte[bitmap.Width * bitmap.Height * 4];
		try
		{
			for (int i = 0; i < bitmap.Height; i++)
			{
				if ((i & 0x1F) == 0)
				{
					cancellation.ThrowIfCancellationRequested();
				}
				Marshal.Copy(IntPtr.Add(bitmapData.Scan0, i * bitmapData.Stride), array, i * bitmap.Width * 4, bitmap.Width * 4);
			}
		}
		finally
		{
			bitmap.UnlockBits(bitmapData);
		}
		using (DataWriter dataWriter = new DataWriter())
		{
			dataWriter.WriteBytes(array);
			using (SoftwareBitmap bitmap2 = SoftwareBitmap.CreateCopyFromBuffer(dataWriter.DetachBuffer(), BitmapPixelFormat.Bgra8, bitmap.Width, bitmap.Height, BitmapAlphaMode.Ignore))
			{
				cancellation.ThrowIfCancellationRequested();
				IAsyncOperation<OcrResult> asyncOperation = engine.RecognizeAsync(bitmap2);
				try
				{
					Stopwatch stopwatch = Stopwatch.StartNew();
					while (asyncOperation.Status == AsyncStatus.Started && stopwatch.ElapsedMilliseconds < 5000)
					{
						if (cancellation.WaitHandle.WaitOne(10))
						{
							cancellation.ThrowIfCancellationRequested();
						}
					}
					cancellation.ThrowIfCancellationRequested();
					if (asyncOperation.Status != AsyncStatus.Completed)
					{
						throw new InvalidOperationException("OCR 超时或失败。");
					}
					StringBuilder stringBuilder = new StringBuilder();
					foreach (OcrLine line in asyncOperation.GetResults().Lines)
					{
						cancellation.ThrowIfCancellationRequested();
						stringBuilder.AppendLine(line.Text);
					}
					return stringBuilder.ToString();
				}
				finally
				{
					try
					{
						if (asyncOperation.Status == AsyncStatus.Started)
						{
							asyncOperation.Cancel();
						}
					}
					finally
					{
						asyncOperation.Close();
					}
				}
			}
		}
	}

	private static void Main(string[] args)
	{
		using (Bitmap bitmap = new Bitmap(args[0]))
		{
			Console.WriteLine(Read(bitmap));
		}
	}
}
