using System;
using System.IO;

// Only an explicit opt-in to this exact source and grade range is valid.
internal sealed class AccessorySettings
{
	private const string Source = "source=bag";
	private const string Grades = "grades=111";

	internal static string LocalPath
	{
		get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
			"TaskbarHeroAssistant", "accessory-synthesis.ini"); }
	}

	internal bool Enabled { get; private set; }
	internal bool Unreadable { get; private set; }

	internal static AccessorySettings Load(string path)
	{
		var settings = new AccessorySettings();
		if (path == null) return settings;
		try
		{
			string[] lines = File.ReadAllLines(path);
			if (lines.Length == 3 && (lines[0] == "enabled=0" || lines[0] == "enabled=1") &&
				lines[1] == Source && lines[2] == Grades)
			{
				settings.Enabled = lines[0] == "enabled=1";
				return settings;
			}
		}
		catch (FileNotFoundException) { return settings; }
		catch (DirectoryNotFoundException) { return settings; }
		catch (IOException) { }
		catch (UnauthorizedAccessException) { }
		settings.Unreadable = true;
		return settings;
	}

	internal void Save(string path, bool enabled)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			File.WriteAllLines(temp, new[] { enabled ? "enabled=1" : "enabled=0", Source, Grades });
			if (File.Exists(path)) File.Replace(temp, path, null);
			else File.Move(temp, path);
			Enabled = enabled;
			Unreadable = false;
		}
		finally { if (File.Exists(temp)) File.Delete(temp); }
	}
}
