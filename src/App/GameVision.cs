using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

internal static class GameVision
{
	internal struct Rect
	{
		public int Left;

		public int Top;

		public int Right;

		public int Bottom;
	}

	internal struct Point
	{
		public int X;

		public int Y;
	}

	[DllImport("user32.dll")]
	internal static extern bool SetProcessDpiAwarenessContext(IntPtr value);

	[DllImport("user32.dll")]
	internal static extern bool GetClientRect(IntPtr hwnd, out Rect rect);

	[DllImport("user32.dll")]
	internal static extern bool ClientToScreen(IntPtr hwnd, ref Point point);

	[DllImport("user32.dll")]
	internal static extern bool IsIconic(IntPtr hwnd);

	internal static IntPtr FindWindow()
	{
		Process[] processesByName = Process.GetProcessesByName("TaskBarHero");
		try
		{
			if (processesByName.Length != 1 || processesByName[0].MainWindowHandle == IntPtr.Zero)
			{
				throw new InvalidOperationException("需要且只能有一个 TaskBarHero 游戏窗口。");
			}
			return processesByName[0].MainWindowHandle;
		}
		finally
		{
			Process[] array = processesByName;
			Process[] array2 = array;
			foreach (Process process in array2)
			{
				process.Dispose();
			}
		}
	}

	internal static Bitmap Capture(IntPtr hwnd)
	{
		Point point = default(Point);
		Rect rect;
		if (IsIconic(hwnd) || !GetClientRect(hwnd, out rect) || !ClientToScreen(hwnd, ref point) || rect.Right <= 0 || rect.Bottom <= 0)
		{
			throw new InvalidOperationException("游戏窗口不可见。");
		}
		Bitmap bitmap = new Bitmap(rect.Right, rect.Bottom, PixelFormat.Format32bppArgb);
		try
		{
			using (Graphics graphics = Graphics.FromImage(bitmap))
			{
				graphics.CopyFromScreen(point.X, point.Y, 0, 0, bitmap.Size, CopyPixelOperation.SourceCopy);
				return bitmap;
			}
		}
		catch
		{
			bitmap.Dispose();
			throw;
		}
	}
}
