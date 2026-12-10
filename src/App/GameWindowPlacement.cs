using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Threading;
using System.Xml;

internal sealed class GameWindowPlacement
{
	private sealed class MonitorSet
	{
		internal Rectangle[] Bounds;

		internal Rectangle[] WorkAreas;

		internal int Primary;
	}

	private sealed class DpiScope : IDisposable
	{
		private IntPtr previous;

		internal DpiScope()
		{
			try
			{
				previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
			}
			catch (EntryPointNotFoundException)
			{
			}
		}

		public void Dispose()
		{
			if (previous != IntPtr.Zero)
			{
				SetThreadDpiAwarenessContext(previous);
			}
		}
	}

	private struct NativeRect
	{
		internal int Left;

		internal int Top;

		internal int Right;

		internal int Bottom;

		internal Rectangle Rectangle
		{
			get
			{
				return Rectangle.FromLTRB(Left, Top, Right, Bottom);
			}
		}
	}

	private struct MonitorInfo
	{
		internal int Size;

		internal NativeRect Monitor;

		internal NativeRect Work;

		internal uint Flags;
	}

	private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, ref NativeRect rect, IntPtr data);

	private const uint MoveOnlyFlags = 16405u;

	private readonly string statePath;

	private readonly object sync = new object();

	internal GameWindowPlacement(string baseDirectory)
	{
		if (string.IsNullOrWhiteSpace(baseDirectory))
		{
			throw new ArgumentException("缺少助手目录。", "baseDirectory");
		}
		statePath = Path.Combine(Path.GetFullPath(baseDirectory), "tools", "window-position.json");
	}

	internal string MoveOutside()
	{
		return Move(true);
	}

	internal string Restore()
	{
		return Move(false);
	}

	internal string ReadStatus()
	{
		try
		{
			using (new DpiScope())
			{
				using (Process process = FindGame())
				{
					if (process == null)
					{
						return "未运行";
					}
					IntPtr gameWindow = GetGameWindow(process);
					if (IsIconic(gameWindow))
					{
						return "最小化";
					}
					MonitorSet monitors = GetMonitors();
					return IsOnScreen(ReadBounds(gameWindow), monitors.Bounds) ? "屏内" : "屏外";
				}
			}
		}
		catch (InvalidOperationException ex)
		{
			return ex.Message;
		}
		catch (Win32Exception)
		{
			return "无法读取窗口状态";
		}
	}

	private string Move(bool outside)
	{
		lock (sync)
		{
			using (new DpiScope())
			{
				using (Process process = FindGame())
				{
					if (process == null)
					{
						throw new InvalidOperationException("游戏未运行。");
					}
					IntPtr gameWindow = GetGameWindow(process);
					if (IsIconic(gameWindow))
					{
						throw new InvalidOperationException("游戏已最小化，请先手动恢复游戏窗口。");
					}
					Rectangle rectangle = ReadBounds(gameWindow);
					MonitorSet monitors = GetMonitors();
					DateTime startedUtc = process.StartTime.ToUniversalTime();
					Point target;
					if (outside)
					{
						if (!ShouldSaveOriginal(rectangle, monitors.Bounds))
						{
							return "游戏已在屏外，原位置记录保留。";
						}
						target = OutsidePosition(rectangle.Size, monitors.Bounds);
						SaveRecord(statePath, new GameWindowPlacementRecord
						{
							Left = rectangle.Left,
							Top = rectangle.Top,
							ProcessId = process.Id,
							StartedAt = startedUtc.ToString("O", CultureInfo.InvariantCulture)
						});
					}
					else
					{
						target = RestorePosition(rectangle.Size, LoadRecord(statePath), process.Id, startedUtc, monitors.WorkAreas, monitors.Primary);
					}
					ValidateOwner(gameWindow, process.Id);
					MoveAndConfirm(gameWindow, process.Id, rectangle, target);
					return outside ? "游戏已移到屏外（未最小化）。" : "游戏已恢复到屏内。";
				}
			}
		}
	}

	internal static bool IsOnScreen(Rectangle window, Rectangle[] screens)
	{
		if (screens == null)
		{
			throw new ArgumentNullException("screens");
		}
		foreach (Rectangle b in screens)
		{
			if (IntersectionArea(window, b) > 0)
			{
				return true;
			}
		}
		return false;
	}

	internal static bool ShouldSaveOriginal(Rectangle window, Rectangle[] screens)
	{
		return IsOnScreen(window, screens);
	}

	internal static Point OutsidePosition(Size size, Rectangle[] screens)
	{
		ValidateGeometry(size, screens);
		int num = screens[0].Left;
		int num2 = screens[0].Top;
		for (int i = 0; i < screens.Length; i++)
		{
			Rectangle rectangle = screens[i];
			num = Math.Min(num, rectangle.Left);
			num2 = Math.Min(num2, rectangle.Top);
		}
		return new Point(checked(num - size.Width - 48), num2);
	}

	internal static bool MatchesProcess(GameWindowPlacementRecord saved, int pid, DateTime startedUtc)
	{
		DateTimeOffset result;
		if (saved != null && pid > 0 && saved.ProcessId == pid && DateTimeOffset.TryParse(saved.StartedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out result))
		{
			return result.UtcDateTime == startedUtc.ToUniversalTime();
		}
		return false;
	}

	internal static Point RestorePosition(Size size, GameWindowPlacementRecord saved, int pid, DateTime startedUtc, Rectangle[] workAreas, int primary)
	{
		ValidateGeometry(size, workAreas);
		if (primary < 0 || primary >= workAreas.Length)
		{
			throw new ArgumentOutOfRangeException("primary");
		}
		if (MatchesProcess(saved, pid, startedUtc))
		{
			Rectangle a = new Rectangle(saved.Left, saved.Top, size.Width, size.Height);
			long num = 0L;
			int num2 = -1;
			for (int i = 0; i < workAreas.Length; i++)
			{
				long num3 = IntersectionArea(a, workAreas[i]);
				if (num3 > num)
				{
					num = num3;
					num2 = i;
				}
			}
			if (num2 >= 0)
			{
				return ClampToWorkArea(a.Location, size, workAreas[num2]);
			}
		}
		Rectangle area = workAreas[primary];
		return ClampToWorkArea(new Point(area.Right - size.Width, area.Bottom - size.Height), size, area);
	}

	private static Point ClampToWorkArea(Point requested, Size size, Rectangle area)
	{
		int val = Math.Max(area.Left, area.Right - size.Width);
		int val2 = Math.Max(area.Top, area.Bottom - size.Height);
		return new Point(Math.Max(area.Left, Math.Min(val, requested.X)), Math.Max(area.Top, Math.Min(val2, requested.Y)));
	}

	private static long IntersectionArea(Rectangle a, Rectangle b)
	{
		long num = Math.Min((long)a.X + (long)a.Width, (long)b.X + (long)b.Width) - Math.Max(a.X, b.X);
		long num2 = Math.Min((long)a.Y + (long)a.Height, (long)b.Y + (long)b.Height) - Math.Max(a.Y, b.Y);
		if (num <= 0 || num2 <= 0 || a.Width <= 0 || a.Height <= 0 || b.Width <= 0 || b.Height <= 0)
		{
			return 0L;
		}
		return num * num2;
	}

	private static void ValidateGeometry(Size size, Rectangle[] screens)
	{
		if (size.Width <= 0 || size.Height <= 0)
		{
			throw new ArgumentOutOfRangeException("size");
		}
		if (screens == null || screens.Length == 0)
		{
			throw new ArgumentException("没有可用显示器。", "screens");
		}
		for (int i = 0; i < screens.Length; i++)
		{
			Rectangle rectangle = screens[i];
			if (rectangle.Width <= 0 || rectangle.Height <= 0)
			{
				throw new ArgumentException("显示器范围无效。", "screens");
			}
		}
	}

	internal static GameWindowPlacementRecord LoadRecord(string path)
	{
		try
		{
			byte[] bytes = Encoding.UTF8.GetBytes(File.ReadAllText(path, Encoding.UTF8));
			using (MemoryStream stream = new MemoryStream(bytes))
			{
				return (GameWindowPlacementRecord)new DataContractJsonSerializer(typeof(GameWindowPlacementRecord)).ReadObject(stream);
			}
		}
		catch (IOException)
		{
			return null;
		}
		catch (UnauthorizedAccessException)
		{
			return null;
		}
		catch (SerializationException)
		{
			return null;
		}
		catch (XmlException)
		{
			return null;
		}
	}

	internal static void SaveRecord(string path, GameWindowPlacementRecord record)
	{
		if (record == null)
		{
			throw new ArgumentNullException("record");
		}
		string fullPath = Path.GetFullPath(path);
		Directory.CreateDirectory(Path.GetDirectoryName(fullPath));
		string text = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			using (FileStream stream = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.None))
			{
				new DataContractJsonSerializer(typeof(GameWindowPlacementRecord)).WriteObject(stream, record);
			}
			if (File.Exists(fullPath))
			{
				File.Replace(text, fullPath, null);
			}
			else
			{
				File.Move(text, fullPath);
			}
		}
		finally
		{
			if (File.Exists(text))
			{
				File.Delete(text);
			}
		}
	}

	private static Process FindGame()
	{
		Process[] processesByName = Process.GetProcessesByName("TaskBarHero");
		if (processesByName.Length == 0)
		{
			return null;
		}
		if (processesByName.Length == 1)
		{
			return processesByName[0];
		}
		Process[] array = processesByName;
		foreach (Process process in array)
		{
			process.Dispose();
		}
		throw new InvalidOperationException("检测到多个游戏进程");
	}

	private static IntPtr GetGameWindow(Process game)
	{
		game.Refresh();
		IntPtr mainWindowHandle = game.MainWindowHandle;
		if (mainWindowHandle == IntPtr.Zero)
		{
			throw new InvalidOperationException("游戏窗口尚未就绪");
		}
		ValidateOwner(mainWindowHandle, game.Id);
		return mainWindowHandle;
	}

	private static void ValidateOwner(IntPtr window, int pid)
	{
		uint pid2;
		if (!IsWindow(window) || GetWindowThreadProcessId(window, out pid2) == 0 || pid2 != (uint)pid)
		{
			throw new InvalidOperationException("游戏窗口已变化，请重试。");
		}
	}

	private static Rectangle ReadBounds(IntPtr window)
	{
		NativeRect rect;
		if (!GetWindowRect(window, out rect))
		{
			throw new Win32Exception(Marshal.GetLastWin32Error(), "无法读取游戏窗口位置。");
		}
		Rectangle rectangle = rect.Rectangle;
		if (rectangle.Width <= 0 || rectangle.Height <= 0)
		{
			throw new InvalidOperationException("游戏窗口尺寸无效。");
		}
		return rectangle;
	}

	private static void MoveAndConfirm(IntPtr window, int pid, Rectangle before, Point target)
	{
		if (before.Location == target)
		{
			return;
		}
		if (!SetWindowPos(window, IntPtr.Zero, target.X, target.Y, 0, 0, 16405u))
		{
			throw new Win32Exception(Marshal.GetLastWin32Error(), "窗口移动失败。");
		}
		Stopwatch stopwatch = Stopwatch.StartNew();
		do
		{
			ValidateOwner(window, pid);
			if (IsIconic(window))
			{
				throw new InvalidOperationException("游戏已最小化，停止核对窗口位置。");
			}
			Rectangle rectangle = ReadBounds(window);
			if (rectangle.Location == target && rectangle.Size == before.Size)
			{
				return;
			}
			Thread.Sleep(25);
		}
		while (stopwatch.ElapsedMilliseconds < 1500);
		ValidateOwner(window, pid);
		throw new InvalidOperationException(SetWindowPos(window, IntPtr.Zero, before.Left, before.Top, 0, 0, 16405u) ? "游戏未接受指定位置，已请求恢复移动前位置。" : "游戏未接受指定位置，请检查游戏窗口。");
	}

	private static MonitorSet GetMonitors()
	{
		List<Rectangle> bounds = new List<Rectangle>();
		List<Rectangle> work = new List<Rectangle>();
		int primary = 0;
		int error = 0;
		MonitorCallback callback = delegate(IntPtr monitor, IntPtr dc, ref NativeRect rect, IntPtr data)
		{
			MonitorInfo info = new MonitorInfo
			{
				Size = Marshal.SizeOf(typeof(MonitorInfo))
			};
			if (!GetMonitorInfo(monitor, ref info))
			{
				error = Marshal.GetLastWin32Error();
				return false;
			}
			if ((info.Flags & 1) != 0)
			{
				primary = bounds.Count;
			}
			bounds.Add(info.Monitor.Rectangle);
			work.Add(info.Work.Rectangle);
			return true;
		};
		if (!EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, callback, IntPtr.Zero) || bounds.Count == 0)
		{
			throw new Win32Exception((error == 0) ? Marshal.GetLastWin32Error() : error, "无法读取显示器范围。");
		}
		MonitorSet monitorSet = new MonitorSet();
		monitorSet.Bounds = bounds.ToArray();
		monitorSet.WorkAreas = work.ToArray();
		monitorSet.Primary = primary;
		return monitorSet;
	}

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

	[DllImport("user32.dll")]
	private static extern bool IsIconic(IntPtr window);

	[DllImport("user32.dll")]
	private static extern bool IsWindow(IntPtr window);

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr data);

	[DllImport("user32.dll", EntryPoint = "GetMonitorInfoW", SetLastError = true)]
	private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

	[DllImport("user32.dll")]
	private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
}
