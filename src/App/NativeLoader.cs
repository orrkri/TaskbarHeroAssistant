using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

internal static class NativeLoader
{
	private const uint ProcessRights = 1082u;

	private const uint WaitObject = 0u;

	private const uint WaitTimeout = 258u;

	private const uint Infinite = uint.MaxValue;

	private static readonly SemaphoreSlim LoadGate = new SemaphoreSlim(1, 1);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool CloseHandle(IntPtr handle);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool GetProcessTimes(IntPtr process, out long created, out long exited, out long kernel, out long user);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool IsWow64Process(IntPtr process, out bool wow64);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr GetModuleHandle(string name);

	[DllImport("kernel32.dll", CharSet = CharSet.Ansi, ExactSpelling = true, SetLastError = true)]
	private static extern IntPtr GetProcAddress(IntPtr module, string name);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern IntPtr VirtualAllocEx(IntPtr process, IntPtr address, UIntPtr size, uint allocation, uint protection);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool VirtualFreeEx(IntPtr process, IntPtr address, UIntPtr size, uint freeType);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] bytes, UIntPtr size, out UIntPtr written);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern IntPtr CreateRemoteThread(IntPtr process, IntPtr attributes, UIntPtr stackSize, IntPtr start, IntPtr parameter, uint flags, out uint threadId);

	[DllImport("kernel32.dll", SetLastError = true)]
	private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

	internal static bool IsLoaded(int gamePid, string fullDllPath)
	{
		ValidatePid(gamePid);
		string path = ValidateLibraryPath(fullDllPath);
		using (Process game = OpenGame(gamePid))
		{
			return FindLoaded(game, path, false);
		}
	}

	internal static void Load(int gamePid, string fullDllPath, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		ValidatePid(gamePid);
		if (IntPtr.Size != 8)
		{
			throw new PlatformNotSupportedException("后台输入组件需要64位助手。");
		}
		if (!LoadGate.Wait(0, token))
		{
			throw new InvalidOperationException("上一次输入组件加载尚未结束，请稍后再试。");
		}
		bool flag = true;
		IntPtr intPtr = IntPtr.Zero;
		IntPtr intPtr2 = IntPtr.Zero;
		IntPtr intPtr3 = IntPtr.Zero;
		FileStream fileStream = null;
		try
		{
			string text = NormalizeLibraryPath(fullDllPath);
			fileStream = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.Read);
			ValidatePeImage(fileStream);
			using (Process process = OpenGame(gamePid))
			{
				if (!FindLoaded(process, text, true))
				{
					long num = process.StartTime.ToFileTimeUtc();
					IntPtr start = ResolveRemoteLoadLibrary(process);
					token.ThrowIfCancellationRequested();
					intPtr = OpenProcess(1082u, false, gamePid);
					if (intPtr == IntPtr.Zero)
					{
						throw NativeError("无法打开游戏进程以加载输入组件");
					}
					long created;
					long exited;
					long kernel;
					long user;
					if (!GetProcessTimes(intPtr, out created, out exited, out kernel, out user))
					{
						throw NativeError("无法核对游戏进程");
					}
					if (created != num)
					{
						throw new InvalidOperationException("游戏进程已变化，未加载输入组件。");
					}
					bool wow;
					if (!IsWow64Process(intPtr, out wow))
					{
						throw NativeError("无法核对游戏进程位数");
					}
					if (wow)
					{
						throw new InvalidOperationException("输入组件只支持64位 TaskBarHero。");
					}
					byte[] bytes = Encoding.Unicode.GetBytes(text + "\0");
					intPtr2 = VirtualAllocEx(intPtr, IntPtr.Zero, new UIntPtr((uint)bytes.Length), 12288u, 4u);
					if (intPtr2 == IntPtr.Zero)
					{
						throw NativeError("无法准备输入组件路径");
					}
					UIntPtr written;
					if (!WriteProcessMemory(intPtr, intPtr2, bytes, new UIntPtr((uint)bytes.Length), out written))
					{
						throw NativeError("无法写入完整的输入组件路径");
					}
					if (written.ToUInt64() != (ulong)bytes.Length)
					{
						throw new InvalidOperationException("输入组件路径写入不完整，未执行加载。");
					}
					token.ThrowIfCancellationRequested();
					uint threadId;
					intPtr3 = CreateRemoteThread(intPtr, IntPtr.Zero, UIntPtr.Zero, start, intPtr2, 0u, out threadId);
					if (intPtr3 == IntPtr.Zero)
					{
						throw NativeError("系统拒绝加载游戏输入组件");
					}
					WaitForLoad(intPtr3, token);
					token.ThrowIfCancellationRequested();
					process.Refresh();
					if (!FindLoaded(process, text, false))
					{
						throw new InvalidOperationException("输入组件未加载成功，后台输入没有启用。请检查组件的原生依赖。");
					}
				}
			}
		}
		finally
		{
			try
			{
				if (intPtr3 != IntPtr.Zero && WaitForSingleObject(intPtr3, 0u) != 0)
				{
					IntPtr ownedProcess = intPtr;
					IntPtr ownedPath = intPtr2;
					IntPtr ownedThread = intPtr3;
					FileStream ownedFile = fileStream;
					intPtr2 = (intPtr3 = IntPtr.Zero);
					fileStream = null;
					flag = false;
					DeferCleanup(ownedThread, delegate(bool completed)
					{
						try
						{
							Release(ownedProcess, ownedPath, ownedThread, ownedFile, completed);
						}
						finally
						{
							LoadGate.Release();
						}
					});
				}
				else
				{
					Release(intPtr, intPtr2, intPtr3, fileStream, true);
				}
			}
			finally
			{
				if (flag)
				{
					LoadGate.Release();
				}
			}
		}
	}

	private static void ValidatePid(int gamePid)
	{
		if (gamePid <= 0)
		{
			throw new ArgumentOutOfRangeException("gamePid", "需要有效的游戏进程ID。");
		}
	}

	private static Process OpenGame(int gamePid)
	{
		Process processById = Process.GetProcessById(gamePid);
		try
		{
			if (!string.Equals(processById.ProcessName, "TaskBarHero", StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidOperationException("输入组件只允许加载到 TaskBarHero 游戏进程。");
			}
			List<string> list = new List<string>();
			foreach (ProcessModule module in processById.Modules)
			{
				list.Add(module.ModuleName);
			}
			ValidateTargetIdentity(processById.ProcessName, list);
			if (processById.HasExited)
			{
				throw new InvalidOperationException("游戏进程已结束。");
			}
			return processById;
		}
		catch
		{
			processById.Dispose();
			throw;
		}
	}

	internal static void ValidateTargetIdentity(string processName, IEnumerable<string> moduleNames)
	{
		if (!string.Equals(processName, "TaskBarHero", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("输入组件只允许加载到 TaskBarHero 游戏进程。");
		}
		bool flag = false;
		bool flag2 = false;
		if (moduleNames != null)
		{
			foreach (string moduleName in moduleNames)
			{
				flag |= string.Equals(moduleName, "GameAssembly.dll", StringComparison.OrdinalIgnoreCase);
				flag2 |= string.Equals(moduleName, "UnityPlayer.dll", StringComparison.OrdinalIgnoreCase);
			}
		}
		if (!flag || !flag2)
		{
			throw new InvalidOperationException("目标不是已初始化的 TaskBarHero Unity IL2CPP 游戏，未加载组件。");
		}
	}

	internal static string ValidateLibraryPath(string fullDllPath)
	{
		string text = NormalizeLibraryPath(fullDllPath);
		using (FileStream stream = new FileStream(text, FileMode.Open, FileAccess.Read, FileShare.Read))
		{
			ValidatePeImage(stream);
			return text;
		}
	}

	private static string NormalizeLibraryPath(string value)
	{
		if (string.IsNullOrWhiteSpace(value) || value.IndexOf('\0') >= 0 || value.Length < 3 || !char.IsLetter(value[0]) || value[1] != ':' || (value[2] != '\\' && value[2] != '/') || value.IndexOf(':', 2) >= 0)
		{
			throw new ArgumentException("输入组件必须使用完整的本地文件路径。", "fullDllPath");
		}
		string fullPath = Path.GetFullPath(value);
		string fileName = Path.GetFileName(fullPath);
		if (!fileName.StartsWith("TaskbarHeroInput", StringComparison.OrdinalIgnoreCase) || !string.Equals(Path.GetExtension(fileName), ".dll", StringComparison.OrdinalIgnoreCase))
		{
			throw new ArgumentException("只允许 TaskbarHeroInput 开头的本地DLL组件。", "fullDllPath");
		}
		if (new DriveInfo(Path.GetPathRoot(fullPath)).DriveType == DriveType.Network)
		{
			throw new ArgumentException("输入组件不能从网络驱动器加载。", "fullDllPath");
		}
		return fullPath;
	}

	internal static void ValidatePeImage(Stream stream)
	{
		if (stream == null || !stream.CanRead || !stream.CanSeek)
		{
			throw new ArgumentException("需要可读的PE文件。", "stream");
		}
		if (stream.Length < 64)
		{
			throw BadImage();
		}
		BinaryReader binaryReader = new BinaryReader(stream, Encoding.UTF8, true);
		stream.Position = 0L;
		if (binaryReader.ReadUInt16() != 23117)
		{
			throw BadImage();
		}
		stream.Position = 60L;
		uint num = binaryReader.ReadUInt32();
		if (num < 64 || (long)num + 24L > stream.Length)
		{
			throw BadImage();
		}
		stream.Position = num;
		if (binaryReader.ReadUInt32() != 17744 || binaryReader.ReadUInt16() != 34404)
		{
			throw BadImage();
		}
		ushort num2 = binaryReader.ReadUInt16();
		stream.Position = (long)num + 20L;
		ushort num3 = binaryReader.ReadUInt16();
		ushort num4 = binaryReader.ReadUInt16();
		long num5 = (long)num + 24L;
		if (num2 == 0 || num3 < 112 || (num4 & 0x2002) != 8194 || num5 + num3 + (long)num2 * 40L > stream.Length)
		{
			throw BadImage();
		}
		stream.Position = num5;
		if (binaryReader.ReadUInt16() != 523)
		{
			throw BadImage();
		}
	}

	private static BadImageFormatException BadImage()
	{
		return new BadImageFormatException("输入组件不是完整的 AMD64 PE32+ DLL。");
	}

	private static bool FindLoaded(Process game, string path, bool rejectConflictingName)
	{
		string fileName = Path.GetFileName(path);
		foreach (ProcessModule module in game.Modules)
		{
			if (string.Equals(module.ModuleName, fileName, StringComparison.OrdinalIgnoreCase))
			{
				if (string.Equals(Path.GetFullPath(module.FileName), path, StringComparison.OrdinalIgnoreCase))
				{
					return true;
				}
				if (rejectConflictingName)
				{
					throw new InvalidOperationException("游戏已加载另一位置的同名输入组件。请重启游戏后再切换组件版本。");
				}
			}
		}
		return false;
	}

	private static IntPtr ResolveRemoteLoadLibrary(Process game)
	{
		IntPtr moduleHandle = GetModuleHandle("kernel32.dll");
		if (moduleHandle == IntPtr.Zero)
		{
			throw NativeError("找不到系统加载模块");
		}
		IntPtr procAddress = GetProcAddress(moduleHandle, "LoadLibraryW");
		if (procAddress == IntPtr.Zero)
		{
			throw NativeError("找不到系统加载入口");
		}
		using (Process process = Process.GetCurrentProcess())
		{
			foreach (ProcessModule module in process.Modules)
			{
				long num = procAddress.ToInt64() - module.BaseAddress.ToInt64();
				if (num < 0 || num >= module.ModuleMemorySize)
				{
					continue;
				}
				foreach (ProcessModule module2 in game.Modules)
				{
					if (string.Equals(module.ModuleName, module2.ModuleName, StringComparison.OrdinalIgnoreCase) && string.Equals(module.FileName, module2.FileName, StringComparison.OrdinalIgnoreCase))
					{
						return RelocateAddress(procAddress, module.BaseAddress, module.ModuleMemorySize, module2.BaseAddress, module2.ModuleMemorySize);
					}
				}
				throw new InvalidOperationException("游戏中未找到对应的系统加载模块，未加载输入组件。");
			}
		}
		throw new InvalidOperationException("无法确认系统加载入口的所属模块。");
	}

	internal static IntPtr RelocateAddress(IntPtr localFunction, IntPtr localBase, long localSize, IntPtr remoteBase, long remoteSize)
	{
		checked
		{
			long num = localFunction.ToInt64() - localBase.ToInt64();
			if (localBase == IntPtr.Zero || remoteBase == IntPtr.Zero || num < 0 || num >= localSize || num >= remoteSize)
			{
				throw new ArgumentOutOfRangeException("localFunction", "加载入口超出模块范围。");
			}
			return new IntPtr(remoteBase.ToInt64() + num);
		}
	}

	private static void WaitForLoad(IntPtr thread, CancellationToken token)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();
		do
		{
			token.ThrowIfCancellationRequested();
			switch (WaitForSingleObject(thread, 50u))
			{
			case 0u:
				return;
			case 258u:
				continue;
			}
			throw NativeError("等待输入组件加载失败");
		}
		while (stopwatch.ElapsedMilliseconds < 5000);
		throw new TimeoutException("输入组件加载超时；后台输入未启用，正在等待系统完成清理。");
	}

	internal static void DeferCleanup(IntPtr thread, Action<bool> cleanup)
	{
		if (cleanup == null)
		{
			throw new ArgumentNullException("cleanup");
		}
		Thread thread2 = new Thread((ThreadStart)delegate
		{
			bool obj = WaitForSingleObject(thread, uint.MaxValue) == 0;
			try
			{
				cleanup(obj);
			}
			catch (Exception)
			{
			}
		});
		thread2.IsBackground = true;
		thread2.Name = "TaskbarHero input loader cleanup";
		thread2.Start();
	}

	private static void Release(IntPtr process, IntPtr path, IntPtr thread, FileStream component, bool completed)
	{
		try
		{
			if (process != IntPtr.Zero && path != IntPtr.Zero && completed)
			{
				VirtualFreeEx(process, path, UIntPtr.Zero, 32768u);
			}
		}
		finally
		{
			if (thread != IntPtr.Zero)
			{
				CloseHandle(thread);
			}
			if (process != IntPtr.Zero)
			{
				CloseHandle(process);
			}
			if (component != null)
			{
				component.Dispose();
			}
		}
	}

	private static InvalidOperationException NativeError(string operation)
	{
		int lastWin32Error = Marshal.GetLastWin32Error();
		return new InvalidOperationException(operation + "（Windows错误 " + lastWin32Error + "）。", new Win32Exception(lastWin32Error));
	}
}
