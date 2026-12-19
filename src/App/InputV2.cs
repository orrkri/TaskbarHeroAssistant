using System;
using System.Runtime.InteropServices;

internal static class InputV2
{
	internal struct Mouse
	{
		public int x;

		public int y;

		public uint data;

		public uint flags;

		public uint time;

		public UIntPtr extra;
	}

	internal struct Input
	{
		public uint type;

		public Mouse mouse;
	}

	[DllImport("user32.dll")]
	internal static extern bool SetCursorPos(int x, int y);

	[DllImport("user32.dll")]
	private static extern int GetSystemMetrics(int index);

	[DllImport("user32.dll")]
	internal static extern bool GetCursorPos(out GameVision.Point p);

	[DllImport("user32.dll")]
	internal static extern IntPtr WindowFromPoint(GameVision.Point p);

	[DllImport("user32.dll")]
	internal static extern IntPtr GetAncestor(IntPtr w, uint flags);

	[DllImport("user32.dll")]
	internal static extern uint SendInput(uint count, Input[] inputs, int size);

	[DllImport("user32.dll")]
	internal static extern bool SetForegroundWindow(IntPtr window);

	[DllImport("user32.dll")]
	internal static extern bool ShowWindow(IntPtr window, int command);

	[DllImport("user32.dll")]
	private static extern IntPtr GetForegroundWindow();

	[DllImport("user32.dll")]
	private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);

	[DllImport("user32.dll")]
	private static extern bool AttachThreadInput(uint from, uint to, bool attach);

	[DllImport("kernel32.dll")]
	private static extern uint GetCurrentThreadId();

	internal static void Focus(IntPtr window)
	{
		uint pid;
		uint windowThreadProcessId = GetWindowThreadProcessId(GetForegroundWindow(), out pid);
		uint currentThreadId = GetCurrentThreadId();
		bool flag = windowThreadProcessId != currentThreadId && AttachThreadInput(currentThreadId, windowThreadProcessId, true);
		try
		{
			SetForegroundWindow(window);
		}
		finally
		{
			if (flag)
			{
				AttachThreadInput(currentThreadId, windowThreadProcessId, false);
			}
		}
	}

	[DllImport("user32.dll")]
	internal static extern bool RegisterHotKey(IntPtr w, int id, uint modifiers, uint key);

	[DllImport("user32.dll")]
	internal static extern bool UnregisterHotKey(IntPtr w, int id);

	[DllImport("kernel32.dll")]
	internal static extern uint SetThreadExecutionState(uint flags);

	internal static void Button(bool down, bool right)
	{
		Input input = new Input
		{
			mouse =
			{
				flags = (right ? (down ? 8u : 16u) : (down ? 2u : 4u))
			}
		};
		if (SendInput(1u, new Input[1] { input }, Marshal.SizeOf(typeof(Input))) != 1)
		{
			throw new InvalidOperationException("系统拒绝鼠标输入。");
		}
	}

	internal static void MovePointer(int x, int y)
	{
		int systemMetrics = GetSystemMetrics(76);
		int systemMetrics2 = GetSystemMetrics(77);
		int systemMetrics3 = GetSystemMetrics(78);
		int systemMetrics4 = GetSystemMetrics(79);
		Input input = new Input
		{
			mouse =
			{
				flags = 49153u,
				x = (int)Math.Round((double)(x - systemMetrics) * 65535.0 / (double)(systemMetrics3 - 1)),
				y = (int)Math.Round((double)(y - systemMetrics2) * 65535.0 / (double)(systemMetrics4 - 1))
			}
		};
		if (SendInput(1u, new Input[1] { input }, Marshal.SizeOf(typeof(Input))) != 1)
		{
			throw new InvalidOperationException("系统拒绝鼠标移动输入。");
		}
	}

	internal static void ScrollUp()
	{
		Scroll(10);
	}

	internal static void Scroll(int ticks)
	{
		Input input = new Input
		{
			mouse =
			{
				flags = 2048u,
				data = (uint)(ticks * 120)
			}
		};
		if (SendInput(1u, new Input[1] { input }, Marshal.SizeOf(typeof(Input))) != 1)
		{
			throw new InvalidOperationException("系统拒绝背包滚动输入。");
		}
	}
}
