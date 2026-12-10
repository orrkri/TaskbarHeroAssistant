using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading;

internal static class BackgroundControl
{
	private struct NativeRect
	{
		internal int Left;

		internal int Top;

		internal int Right;

		internal int Bottom;
	}

	private struct NativePoint
	{
		internal int X;

		internal int Y;
	}

	private const uint WmMouseMove = 512u;

	private const uint WmLeftDown = 513u;

	private const uint WmLeftUp = 514u;

	private const uint WmRightDown = 516u;

	private const uint WmRightUp = 517u;

	private const uint WmMouseWheel = 522u;

	private const uint PwClientOnly = 1u;

	private const uint PwRenderFullContent = 2u;


	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsWindow(IntPtr window);

	[DllImport("user32.dll")]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool IsIconic(IntPtr window);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetClientRect(IntPtr window, out NativeRect rect);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool ClientToScreen(IntPtr window, ref NativePoint point);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);

	[DllImport("user32.dll", EntryPoint = "PostMessageW", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);

	[DllImport("user32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetCursorPos(out NativePoint point);

	[DllImport("user32.dll")]
	private static extern IntPtr GetForegroundWindow();

	internal static Point GetCursor()
	{
		NativePoint point;
		if (!GetCursorPos(out point))
		{
			throw new InvalidOperationException("无法读取当前鼠标位置。");
		}
		return new Point(point.X, point.Y);
	}

	internal static IntPtr GetForeground()
	{
		return GetForegroundWindow();
	}

	private static Size ValidateWindow(IntPtr window)
	{
		if (window == IntPtr.Zero || window == new IntPtr(65535) || !IsWindow(window))
		{
			throw new InvalidOperationException("未找到有效的游戏窗口，后台检测未执行。");
		}
		uint processId;
		if (GetWindowThreadProcessId(window, out processId) == 0 || processId == 0)
		{
			throw new InvalidOperationException("无法确认后台检测的游戏进程。");
		}
		try
		{
			using (Process process = Process.GetProcessById(checked((int)processId)))
			{
				if (!string.Equals(process.ProcessName, "TaskBarHero", StringComparison.OrdinalIgnoreCase))
				{
					throw new InvalidOperationException("后台检测只接受 TaskBarHero 游戏窗口。");
				}
			}
		}
		catch (ArgumentException)
		{
			throw new InvalidOperationException("游戏进程已结束，后台检测未执行。");
		}
		NativeRect rect;
		if (IsIconic(window) || !GetClientRect(window, out rect) || rect.Right <= 0 || rect.Bottom <= 0)
		{
			throw new InvalidOperationException("游戏窗口已最小化或尺寸无效，无法检测后台兼容性。");
		}
		if (rect.Right > 16384 || rect.Bottom > 16384 || (long)rect.Right * (long)rect.Bottom > 16777216)
		{
			throw new InvalidOperationException("游戏窗口尺寸超出后台采集范围。");
		}
		return new Size(rect.Right, rect.Bottom);
	}

	private static void ValidatePoint(Size clientSize, Point point)
	{
		if (point.X < 0 || point.Y < 0 || point.X >= clientSize.Width || point.Y >= clientSize.Height)
		{
			throw new InvalidOperationException("后台检测坐标超出游戏客户区，未发送输入。");
		}
	}

	internal static IntPtr PackPoint(Point point)
	{
		if (point.X < -32768 || point.X > 32767 || point.Y < -32768 || point.Y > 32767)
		{
			throw new ArgumentOutOfRangeException("point", "鼠标消息坐标超出16位范围。");
		}
		int value = ((ushort)(short)point.Y << 16) | (ushort)(short)point.X;
		return new IntPtr(value);
	}

	private static void Post(IntPtr window, uint message, IntPtr wParam, Point point)
	{
		if (!PostMessage(window, message, wParam, PackPoint(point)))
		{
			throw new InvalidOperationException("系统拒绝后台消息（错误 " + Marshal.GetLastWin32Error() + "）。");
		}
	}

	internal static void Move(IntPtr window, Point clientPoint)
	{
		ValidatePoint(ValidateWindow(window), clientPoint);
		Post(window, 512u, IntPtr.Zero, clientPoint);
	}

	internal static void Button(IntPtr window, Point clientPoint, bool down, bool right)
	{
		ValidatePoint(ValidateWindow(window), clientPoint);
		uint message = ((!right) ? (down ? 513u : 514u) : (down ? 516u : 517u));
		Post(window, message, new IntPtr(down ? ((!right) ? 1 : 2) : 0), clientPoint);
	}

	internal static void ScrollUp(IntPtr window, Point clientPoint)
	{
		ValidatePoint(ValidateWindow(window), clientPoint);
		NativePoint point = new NativePoint
		{
			X = clientPoint.X,
			Y = clientPoint.Y
		};
		if (!ClientToScreen(window, ref point))
		{
			throw new InvalidOperationException("无法换算后台滚轮的屏幕坐标。");
		}
		Post(window, 522u, new IntPtr(78643200), new Point(point.X, point.Y));
	}

	internal static Bitmap Capture(IntPtr window)
	{
		return Capture(window, CancellationToken.None);
	}

	internal static Bitmap Capture(IntPtr window, CancellationToken token)
	{
		return FrameCapture.Capture(window, token, NativeLoader.Load);
	}

	private static Bitmap CaptureCore(IntPtr window, Size size)
	{
		Bitmap bitmap = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb);
		try
		{
			using (Graphics graphics = Graphics.FromImage(bitmap))
			{
				graphics.Clear(Color.Magenta);
				IntPtr hdc = graphics.GetHdc();
				try
				{
					if (!PrintWindow(window, hdc, 3u))
					{
						throw new InvalidOperationException("游戏没有提供可用的后台窗口画面。");
					}
				}
				finally
				{
					graphics.ReleaseHdc(hdc);
				}
			}
			if (ValidateWindow(window) != size)
			{
				throw new InvalidOperationException("游戏窗口尺寸在后台采集时发生变化，请重新检测。");
			}
			if (IsBlankFrame(bitmap))
			{
				throw new InvalidOperationException("后台采集返回黑屏或空白画面，后台模式不可用。");
			}
			return bitmap;
		}
		catch
		{
			bitmap.Dispose();
			throw;
		}
	}

	internal static bool IsBlankFrame(Bitmap bitmap)
	{
		if (bitmap == null)
		{
			throw new ArgumentNullException("bitmap");
		}
		int num = 255;
		int num2 = 255;
		int num3 = 255;
		int num4 = 0;
		int num5 = 0;
		int num6 = 0;
		int num7 = Math.Max(1, bitmap.Width / 80);
		int num8 = Math.Max(1, bitmap.Height / 80);
		for (int i = 0; i < bitmap.Height; i += num8)
		{
			for (int j = 0; j < bitmap.Width; j += num7)
			{
				Color pixel = bitmap.GetPixel(j, i);
				num = Math.Min(num, pixel.R);
				num4 = Math.Max(num4, pixel.R);
				num2 = Math.Min(num2, pixel.G);
				num5 = Math.Max(num5, pixel.G);
				num3 = Math.Min(num3, pixel.B);
				num6 = Math.Max(num6, pixel.B);
			}
		}
		if (Math.Max(num4, Math.Max(num5, num6)) > 8)
		{
			if (num4 - num <= 2 && num5 - num2 <= 2)
			{
				return num6 - num3 <= 2;
			}
			return false;
		}
		return true;
	}
}
