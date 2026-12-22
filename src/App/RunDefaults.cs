using System;
using System.IO;

// Save unmasked synthesis choices. Only the final flag (background) is not sent to the watcher.
internal static class RunDefaults
{
	internal static string LocalPath
	{
		get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
			"TaskbarHeroAssistant", "run-defaults.ini"); }
	}

	internal static bool Valid(string flags)
	{
		if (flags == null || (flags.Length != 13 && flags.Length != 27)) return false;
		int last = flags.Length - 1;
		return (flags[last] == '0' || flags[last] == '1') && SessionWatch.ValidOptions(flags.Substring(0, last));
	}

	// Empty means a first run. Null means an existing file could not be trusted.
	internal static string Load(string path)
	{
		if (path == null) return "";
		try
		{
			string[] lines = File.ReadAllLines(path);
			if (lines.Length >= 2 && lines[1].StartsWith("options=", StringComparison.Ordinal))
			{
				string flags = lines[1].Substring(8);
				if (!Valid(flags)) return null;
				if (flags.Length == 13 && lines.Length == 2 && lines[0] == "version=1") return flags;
				// A stray bit change must not authorize another grade on restart.
				if (flags.Length == 27 && lines.Length == 3 && lines[0] == "version=2" &&
					lines[2] == "verify=" + flags) return flags;
			}
		}
		catch (FileNotFoundException) { return ""; }
		catch (DirectoryNotFoundException) { return ""; }
		catch (IOException) { }
		catch (UnauthorizedAccessException) { }
		return null;
	}

	internal static void Save(string path, string flags)
	{
		if (!Valid(flags)) throw new ArgumentException("运行选项不完整。");
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			File.WriteAllLines(temp, flags.Length == 13
				? new[] { "version=1", "options=" + flags }
				: new[] { "version=2", "options=" + flags, "verify=" + flags });
			if (File.Exists(path)) File.Replace(temp, path, null);
			else File.Move(temp, path);
		}
		finally { if (File.Exists(temp)) File.Delete(temp); }
	}
}
