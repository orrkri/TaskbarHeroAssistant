using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

internal sealed class VirtualInput : IDisposable
{
	private struct NativeRect
	{
		internal int Left;

		internal int Top;

		internal int Right;

		internal int Bottom;
	}

	private const string Prefix = "Local\\TaskbarHeroInput_v1";

	private readonly object sync = new object();

	private readonly IntPtr gameWindow;

	private readonly int gamePid;

	private readonly int ownerPid;

	private readonly string prefix;

	private readonly CancellationToken operationToken;

	private readonly ManualResetEvent stop = new ManualResetEvent(false);

	private readonly TaskCompletionSource<bool> initialized = new TaskCompletionSource<bool>();

	private readonly TaskCompletionSource<bool> ended = new TaskCompletionSource<bool>();

	private Thread leaseThread;

	private MemoryMappedFile mapping;

	private MemoryMappedViewAccessor view;

	private Exception leaseError;

	private int disposed;

	private Size size;

	private Point position;

	private int buttons;

	private int wheelDelta;

	private uint wheelSequence;

	private bool enabled;

	private string lastDiagnostic = "后台输入尚未连接。";

	internal string Diagnostic
	{
		get
		{
			lock (sync)
			{
				return (view == null) ? lastDiagnostic : ReadDiagnostic();
			}
		}
	}

	[DllImport("user32.dll")]
	private static extern bool IsWindow(IntPtr window);

	[DllImport("user32.dll")]
	private static extern bool IsIconic(IntPtr window);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

	[DllImport("user32.dll", SetLastError = true)]
	private static extern bool GetClientRect(IntPtr window, out NativeRect rect);

	private VirtualInput(IntPtr window, int pid, Size initialSize, string mappingPrefix, CancellationToken token)
	{
		gameWindow = window;
		gamePid = pid;
		size = initialSize;
		prefix = mappingPrefix;
		operationToken = token;
		using (Process process = Process.GetCurrentProcess())
		{
			ownerPid = process.Id;
		}
	}

	internal static VirtualInput Attach(IntPtr gameWindow, CancellationToken token)
	{
		return Attach(gameWindow, token, Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "native", "bin", "TaskbarHeroInputBridge.dll")));
	}

	internal static VirtualInput Attach(IntPtr gameWindow, CancellationToken token, string library)
	{
		token.ThrowIfCancellationRequested();
		uint processId;
		if (gameWindow == IntPtr.Zero || !IsWindow(gameWindow) || GetWindowThreadProcessId(gameWindow, out processId) == 0 || processId == 0 || processId > int.MaxValue)
		{
			throw new InvalidOperationException("没有有效的 TaskbarHero 游戏窗口，未连接后台输入。");
		}
		using (Process process = Process.GetProcessById((int)processId))
		{
			if (!string.Equals(process.ProcessName, "TaskBarHero", StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidOperationException("后台输入只支持 TaskBarHero 游戏窗口。");
			}
		}
		Size size = ReadClientSize(gameWindow, (int)processId);
		Point parkingPoint;
		using (Bitmap bitmap = BackgroundControl.Capture(gameWindow, token))
		{
			Scene scene = new Recognition(token).Inspect(bitmap);
			if (!scene.Hero.HasValue && Recognition.TooltipBodies(scene.Frame, token).Count == 0 && !HeroEntry.FindClosed(scene.Frame, token).HasValue)
			{
				throw new InvalidOperationException("请先展开英雄背包，再连接后台输入。");
			}
			parkingPoint = scene.ParkingPoint;
		}
		VirtualInput virtualInput = CreateLease(gameWindow, (int)processId, size, "Local\\TaskbarHeroInput_v1", token);
		try
		{
			lock (virtualInput.sync)
			{
				virtualInput.position = parkingPoint;
				virtualInput.Publish();
			}
			NativeLoader.Load((int)processId, library, token);
			virtualInput.WaitReady(token);
			lock (virtualInput.sync)
			{
				virtualInput.CheckLease();
				token.ThrowIfCancellationRequested();
				virtualInput.enabled = true;
				virtualInput.Publish();
			}
			return virtualInput;
		}
		catch
		{
			virtualInput.Dispose();
			throw;
		}
	}

	internal static VirtualInput CreateLease(IntPtr window, int pid, Size size, string mappingPrefix, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		if (pid <= 0)
		{
			throw new ArgumentOutOfRangeException("pid");
		}
		if (string.IsNullOrWhiteSpace(mappingPrefix))
		{
			throw new ArgumentException("Missing mapping prefix", "mappingPrefix");
		}
		VirtualInputProtocol.ValidateSize(size);
		VirtualInput virtualInput = new VirtualInput(window, pid, size, mappingPrefix, token);
		virtualInput.leaseThread = new Thread(virtualInput.LeaseLoop);
		virtualInput.leaseThread.Name = "TaskbarHero virtual-input lease";
		virtualInput.leaseThread.IsBackground = true;
		try
		{
			virtualInput.leaseThread.Start();
		}
		catch
		{
			virtualInput.stop.Dispose();
			throw;
		}
		try
		{
			WaitTask(virtualInput.initialized.Task, 5000, token, "后台输入租约初始化超时。");
			return virtualInput;
		}
		catch
		{
			virtualInput.Dispose();
			throw;
		}
	}

	private void LeaseLoop()
	{
		Mutex mutex = null;
		bool flag = false;
		try
		{
			mutex = new Mutex(false, prefix + "_client_" + gamePid);
			try
			{
				flag = mutex.WaitOne(0);
			}
			catch (AbandonedMutexException)
			{
				flag = true;
			}
			if (!flag)
			{
				throw new InvalidOperationException("另一个助手正在使用该游戏的后台输入。");
			}
			lock (sync)
			{
				mapping = MemoryMappedFile.CreateOrOpen(prefix + "_" + gamePid, 464L, MemoryMappedFileAccess.ReadWrite);
				view = mapping.CreateViewAccessor(0L, 464L, MemoryMappedFileAccess.ReadWrite);
				VirtualInputProtocol.Initialize(view, ownerPid, gamePid, size, Tick());
			}
			initialized.TrySetResult(true);
			while (!stop.WaitOne(500))
			{
				lock (sync)
				{
					view.Write(44L, Tick());
					Thread.MemoryBarrier();
				}
			}
		}
		catch (Exception exception)
		{
			lock (sync)
			{
				leaseError = exception;
			}
			initialized.TrySetException(exception);
		}
		finally
		{
			try
			{
				ReleaseSharedInput();
			}
			finally
			{
				lock (sync)
				{
					if (view != null)
					{
						try
						{
							view.Dispose();
						}
						catch (Exception ex2)
						{
							if (leaseError == null)
							{
								leaseError = ex2;
							}
						}
						view = null;
					}
					if (mapping != null)
					{
						try
						{
							mapping.Dispose();
						}
						catch (Exception ex3)
						{
							if (leaseError == null)
							{
								leaseError = ex3;
							}
						}
						mapping = null;
					}
				}
				try
				{
					if (flag)
					{
						mutex.ReleaseMutex();
					}
				}
				catch (Exception ex4)
				{
					lock (sync)
					{
						if (leaseError == null)
						{
							leaseError = ex4;
						}
					}
				}
				finally
				{
					try
					{
						if (mutex != null)
						{
							mutex.Dispose();
						}
					}
					finally
					{
						stop.Dispose();
						ended.TrySetResult(true);
					}
				}
			}
		}
	}

	private void ReleaseSharedInput()
	{
		bool flag = false;
		try
		{
			lock (sync)
			{
				if (view == null || view.ReadUInt32(0L) != 1413630002 || view.ReadInt32(4L) != 1 || view.ReadInt32(48L) != ownerPid || view.ReadInt32(52L) != gamePid)
				{
					return;
				}
				flag = view.ReadInt32(12L) != 0 && view.ReadInt32(56L) == 2;
				buttons = 0;
				wheelDelta = 0;
				wheelSequence++;
				enabled = flag;
				Publish();
			}
			if (flag)
			{
				Thread.Sleep(120);
			}
		}
		catch (Exception ex)
		{
			lock (sync)
			{
				if (leaseError == null)
				{
					leaseError = ex;
				}
			}
		}
		finally
		{
			lock (sync)
			{
				if (view != null)
				{
					try
					{
						if (view.ReadUInt32(0L) == 1413630002 && view.ReadInt32(4L) == 1 && view.ReadInt32(48L) == ownerPid && view.ReadInt32(52L) == gamePid)
						{
							enabled = false;
							buttons = 0;
							Publish();
							lastDiagnostic = ReadDiagnostic();
						}
					}
					catch (Exception ex2)
					{
						if (leaseError == null)
						{
							leaseError = ex2;
						}
					}
				}
			}
		}
	}

	private void WaitReady(CancellationToken token)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		do
		{
			token.ThrowIfCancellationRequested();
			lock (sync)
			{
				CheckLease();
				int num = view.ReadInt32(56L);
				Thread.MemoryBarrier();
				if (num < 0)
				{
					string text = VirtualInputProtocol.ReadAscii(view, 80, 256);
					throw new InvalidOperationException("后台输入组件未能启用：" + ((text.Length == 0) ? ("状态 " + num) : text));
				}
				if (num == 2)
				{
					int num2 = view.ReadInt32(60L);
					if (num2 != 1 && num2 != 2)
					{
						throw new InvalidOperationException("该游戏输入后端尚未受支持，未启用后台。");
					}
					return;
				}
			}
			if (token.WaitHandle.WaitOne(25))
			{
				token.ThrowIfCancellationRequested();
			}
		}
		while (stopwatch.ElapsedMilliseconds < 5000);
		throw new InvalidOperationException("后台输入组件连接超时，未启用后台；请查看组件诊断或重启游戏后重试。");
	}

	internal void Move(Point point)
	{
		Update(point, 0);
	}

	internal void Button(Point point, bool down, bool right)
	{
		if (!down)
		{
			int frame;
			bool flag;
			lock (sync)
			{
				CheckLease();
				buttons &= ~((!right) ? 1 : 2);
				if (view.ReadInt32(56L) != 2)
				{
					enabled = false;
				}
				frame = view.ReadInt32(64L);
				flag = enabled && !operationToken.IsCancellationRequested;
				Publish();
			}
			if (flag)
			{
				WaitUntilProcessed(frame);
			}
		}
		else
		{
			operationToken.ThrowIfCancellationRequested();
			Size size = ReadClientSize(gameWindow, gamePid);
			VirtualInputProtocol.ValidatePoint(size, point);
			int frame2;
			lock (sync)
			{
				CheckReady();
				int num = ((!right) ? 1 : 2);
				buttons |= num;
				position = point;
				this.size = size;
				frame2 = view.ReadInt32(64L);
				Publish();
			}
			WaitUntilProcessed(frame2);
		}
	}

	internal void ScrollUp(Point point)
	{
		Update(point, 10);
	}

	internal void Scroll(Point point, int ticks)
	{
		if (ticks == 0 || ticks < -10 || ticks > 10)
		{
			throw new ArgumentOutOfRangeException("ticks");
		}
		Update(point, ticks);
	}

	private void Update(Point point, int scroll)
	{
		operationToken.ThrowIfCancellationRequested();
		Size size = ReadClientSize(gameWindow, gamePid);
		VirtualInputProtocol.ValidatePoint(size, point);
		int frame;
		lock (sync)
		{
			CheckReady();
			position = point;
			this.size = size;
			if (scroll != 0)
			{
				wheelDelta = scroll;
				wheelSequence++;
			}
			frame = view.ReadInt32(64L);
			Publish();
		}
		if (scroll != 0)
		{
			WaitUntilProcessed(frame);
		}
	}

	private void WaitUntilProcessed(int frame)
	{
		VirtualInputProtocol.WaitForFrames(delegate
		{
			lock (sync)
			{
				CheckReady();
				return view.ReadInt32(64L);
			}
		}, frame, delegate(int ms)
		{
			operationToken.WaitHandle.WaitOne(ms);
		}, operationToken);
	}

	private void CheckLease()
	{
		if (Interlocked.CompareExchange(ref disposed, 0, 0) != 0 || view == null)
		{
			throw new ObjectDisposedException("VirtualInput", "后台输入连接已关闭。");
		}
		if (leaseError != null)
		{
			throw new InvalidOperationException("后台输入心跳中断。", leaseError);
		}
	}

	private void CheckReady()
	{
		CheckLease();
		operationToken.ThrowIfCancellationRequested();
		if (!enabled || view.ReadInt32(56L) != 2)
		{
			throw new InvalidOperationException("后台输入组件未就绪，未发送操作。");
		}
	}

	private void Publish()
	{
		VirtualInputProtocol.WriteCommand(view, position, size, buttons, wheelDelta, wheelSequence, enabled, Tick());
	}

	private string ReadDiagnostic()
	{
		return "module=" + VirtualInputProtocol.ReadAscii(view, 336, 128) + " status=" + view.ReadInt32(56L) + " backend=" + view.ReadInt32(60L) + " frame=" + view.ReadInt32(64L) + " positionReads=" + view.ReadInt32(68L) + " buttonReads=" + view.ReadInt32(72L) + " focusWrites=" + view.ReadInt32(76L) + " error=" + VirtualInputProtocol.ReadAscii(view, 80, 256);
	}

	public void Dispose()
	{
		Interlocked.Exchange(ref disposed, 1);
		try
		{
			stop.Set();
		}
		catch (ObjectDisposedException)
		{
		}
		if (Thread.CurrentThread != leaseThread && !ended.Task.Wait(2500))
		{
			throw new InvalidOperationException("后台输入仍在停用，心跳到期后会自动恢复游戏输入。");
		}
	}

	private static uint Tick()
	{
		return (uint)Environment.TickCount;
	}

	private static void WaitTask(Task task, int timeout, CancellationToken token, string message)
	{
		try
		{
			if (!task.Wait(timeout, token))
			{
				throw new InvalidOperationException(message);
			}
		}
		catch (AggregateException ex)
		{
			ExceptionDispatchInfo.Capture(ex.Flatten().InnerException).Throw();
			throw;
		}
	}

	private static Size ReadClientSize(IntPtr window, int expectedPid)
	{
		uint processId;
		if (window == IntPtr.Zero || !IsWindow(window) || GetWindowThreadProcessId(window, out processId) == 0 || processId != (uint)expectedPid)
		{
			throw new InvalidOperationException("游戏窗口已经变化，未发送后台输入。");
		}
		NativeRect rect;
		if (IsIconic(window) || !GetClientRect(window, out rect))
		{
			throw new InvalidOperationException("请保持游戏窗口非最小化。");
		}
		Size result = new Size(rect.Right - rect.Left, rect.Bottom - rect.Top);
		VirtualInputProtocol.ValidateSize(result);
		return result;
	}
}
