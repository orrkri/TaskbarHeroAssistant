using System;
using System.IO;

// Save the original checkboxes, including white when temporarily masked by corrosion.
// The first 12 flags have the same order as SessionWatch, followed by background mode.
internal static class RunDefaults
{
	internal static string LocalPath
	{
		get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
			"TaskbarHeroAssistant", "run-defaults.ini"); }
	}

	private static bool Valid(string flags)
	{
		return flags != null && flags.Length == 13 && SessionWatch.ValidOptions(flags.Substring(0, 12)) &&
			(flags[12] == '0' || flags[12] == '1');
	}

	// Empty means a first run. Null means an existing file could not be trusted.
	internal static string Load(string path)
	{
		if (path == null) return "";
		try
		{
			string[] lines = File.ReadAllLines(path);
			if (lines.Length == 2 && lines[0] == "version=1" && lines[1].StartsWith("options=", StringComparison.Ordinal))
			{
				string flags = lines[1].Substring(8);
				if (Valid(flags)) return flags;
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
			File.WriteAllLines(temp, new[] { "version=1", "options=" + flags });
			if (File.Exists(path)) File.Replace(temp, path, null);
			else File.Move(temp, path);
		}
		finally { if (File.Exists(temp)) File.Delete(temp); }
	}
}
