using System;
using System.Diagnostics;
using System.Drawing;
using System.IO.MemoryMappedFiles;
using System.Text;
using System.Threading;

internal static class VirtualInputProtocol
{
	internal const int Size = 464;

	internal const uint Magic = 1413630002u;

	internal static void WaitForFrames(Func<int> readFrame, int initialFrame, Action<int> wait, CancellationToken token, int timeoutMs = 2000)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		int num = initialFrame;
		int num2 = 0;
		do
		{
			token.ThrowIfCancellationRequested();
			int num3 = readFrame();
			if (num3 != num)
			{
				num = num3;
				if (++num2 >= 2)
				{
					return;
				}
			}
			wait(10);
		}
		while (stopwatch.ElapsedMilliseconds < timeoutMs);
		token.ThrowIfCancellationRequested();
		throw new InvalidOperationException("游戏画面未及时刷新，尚未确认滚轮输入已处理；已暂停。请恢复游戏画面后重试。");
	}

	internal static void Initialize(MemoryMappedViewAccessor view, int ownerPid, int gamePid, Size size, uint heartbeat)
	{
		if (view == null)
		{
			throw new ArgumentNullException("view");
		}
		if (view.Capacity < 464)
		{
			throw new InvalidOperationException("后台输入共享区长度不匹配，请重启游戏。");
		}
		ValidateSize(size);
		if (ownerPid <= 0 || gamePid <= 0)
		{
			throw new ArgumentOutOfRangeException("gamePid");
		}
		uint num = view.ReadUInt32(0L);
		int num2 = view.ReadInt32(4L);
		int num3 = view.ReadInt32(52L);
		if ((num != 0 || num2 != 0) && (num != 1413630002 || num2 != 1))
		{
			throw new InvalidOperationException("后台输入组件协议不匹配，请重启游戏后使用同一版本助手。");
		}
		if (num3 != 0 && num3 != gamePid)
		{
			throw new InvalidOperationException("后台输入共享区属于其他游戏进程，未连接。");
		}
		int writing = BeginWrite(view);
		view.Write(12L, 0);
		view.Write(0L, 1413630002u);
		view.Write(4L, 1);
		view.Write(48L, ownerPid);
		view.Write(52L, gamePid);
		WriteFields(view, Point.Empty, size, 0, 0, 0u, false, heartbeat);
		EndWrite(view, writing);
	}

	internal static void WriteCommand(MemoryMappedViewAccessor view, Point point, Size size, int buttons, int wheelDelta, uint wheelSequence, bool enabled, uint heartbeat)
	{
		ValidateSize(size);
		ValidatePoint(size, point);
		if ((buttons & -8) != 0)
		{
			throw new ArgumentOutOfRangeException("buttons");
		}
		int writing = BeginWrite(view);
		WriteFields(view, point, size, buttons, wheelDelta, wheelSequence, enabled, heartbeat);
		EndWrite(view, writing);
	}

	private static int BeginWrite(MemoryMappedViewAccessor view)
	{
		int num = (view.ReadInt32(8L) + 1) | 1;
		view.Write(8L, num);
		Thread.MemoryBarrier();
		return num;
	}

	private static void EndWrite(MemoryMappedViewAccessor view, int writing)
	{
		Thread.MemoryBarrier();
		view.Write(8L, writing + 1);
	}

	private static void WriteFields(MemoryMappedViewAccessor view, Point point, Size size, int buttons, int wheelDelta, uint wheelSequence, bool enabled, uint heartbeat)
	{
		view.Write(12L, enabled ? 1 : 0);
		view.Write(16L, point.X);
		view.Write(20L, point.Y);
		view.Write(24L, size.Width);
		view.Write(28L, size.Height);
		view.Write(32L, buttons);
		view.Write(36L, wheelDelta);
		view.Write(40L, wheelSequence);
		view.Write(44L, heartbeat);
	}

	internal static void ValidateSize(Size size)
	{
		if (size.Width <= 0 || size.Height <= 0 || size.Width > 16384 || size.Height > 16384 || (long)size.Width * (long)size.Height > 16777216)
		{
			throw new ArgumentOutOfRangeException("size", "游戏窗口尺寸无效或超出支持范围。");
		}
	}

	internal static void ValidatePoint(Size size, Point point)
	{
		if (point.X < 0 || point.Y < 0 || point.X >= size.Width || point.Y >= size.Height)
		{
			throw new ArgumentOutOfRangeException("point", "后台输入坐标超出游戏窗口。");
		}
	}

	internal static string ReadAscii(MemoryMappedViewAccessor view, int offset, int count)
	{
		byte[] array = new byte[count];
		view.ReadArray(offset, array, 0, count);
		int num = Array.IndexOf(array, (byte)0);
		if (num < 0)
		{
			num = count;
		}
		return Encoding.ASCII.GetString(array, 0, num);
	}
}
