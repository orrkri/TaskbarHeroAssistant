using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal sealed class Pixels
{
	internal int W;

	internal int H;

	internal byte[] Data;

	internal Pixels(Bitmap b)
	{
		W = b.Width;
		H = b.Height;
		Data = new byte[W * H * 4];
		BitmapData bitmapData = b.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
		try
		{
			for (int i = 0; i < H; i++)
			{
				Marshal.Copy(IntPtr.Add(bitmapData.Scan0, i * bitmapData.Stride), Data, i * W * 4, W * 4);
			}
		}
		finally
		{
			b.UnlockBits(bitmapData);
		}
	}

	internal int R(int x, int y)
	{
		return Data[(y * W + x) * 4 + 2];
	}

	internal int G(int x, int y)
	{
		return Data[(y * W + x) * 4 + 1];
	}

	internal int B(int x, int y)
	{
		return Data[(y * W + x) * 4];
	}

	internal bool Contains(Rectangle r)
	{
		if (r.X >= 0 && r.Y >= 0 && r.Right <= W)
		{
			return r.Bottom <= H;
		}
		return false;
	}

	internal ulong Hash(Rectangle r)
	{
		if (!Contains(r))
		{
			return 0uL;
		}
		ulong num = 1469598103934665603uL;
		for (int i = r.Top; i < r.Bottom; i++)
		{
			for (int j = r.Left; j < r.Right; j++)
			{
				num = (num ^ (uint)(R(j, i) * 65536 + G(j, i) * 256 + B(j, i))) * 1099511628211L;
			}
		}
		return num;
	}

	internal Bitmap Crop(Rectangle r)
	{
		if (!Contains(r))
		{
			throw new ArgumentOutOfRangeException("r");
		}
		Bitmap bitmap = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
		BitmapData bitmapData = bitmap.LockBits(new Rectangle(0, 0, r.Width, r.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
		try
		{
			for (int i = 0; i < r.Height; i++)
			{
				Marshal.Copy(Data, ((r.Y + i) * W + r.X) * 4, IntPtr.Add(bitmapData.Scan0, i * bitmapData.Stride), r.Width * 4);
			}
		}
		finally
		{
			bitmap.UnlockBits(bitmapData);
		}
		return bitmap;
	}
}
