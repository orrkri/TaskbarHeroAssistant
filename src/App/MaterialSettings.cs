using System;
using System.IO;
using System.Linq;

// Keep the storage destination and permission to consume stock independent.
internal sealed class MaterialSettings
{
	internal static string LocalPath
	{
		get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
			"TaskbarHeroAssistant", "material-synthesis.ini"); }
	}

	internal bool Enabled { get; private set; }
	internal string Grades { get; private set; }
	internal bool Unreadable { get; private set; }

	private MaterialSettings()
	{
		Grades = "1111";
	}

	internal static MaterialSettings Load(string path)
	{
		var settings = new MaterialSettings();
		if (path == null) return settings;
		try
		{
			string[] lines = File.ReadAllLines(path);
			if (lines.Length == 3 && (lines[0] == "enabled=0" || lines[0] == "enabled=1") &&
				lines[1] == "source=bag+all" && lines[2].StartsWith("grades=", StringComparison.Ordinal))
			{
				bool enabled = lines[0] == "enabled=1";
				string grades = lines[2].Substring(7);
				if (Valid(enabled, grades))
				{
					settings.Enabled = enabled;
					settings.Grades = grades;
					return settings;
				}
			}
		}
		catch (FileNotFoundException) { return settings; }
		catch (DirectoryNotFoundException) { return settings; }
		catch (IOException) { }
		catch (UnauthorizedAccessException) { }
		settings.Unreadable = true;
		return settings;
	}

	private static bool Valid(bool enabled, string grades)
	{
		return grades != null && grades.Length == 4 && grades.All(c => c == '0' || c == '1')
			&& (!enabled || grades.Contains('1'));
	}

	internal bool[] Allowed()
	{
		return Grades.Select(c => Enabled && c == '1').ToArray();
	}

	internal void Save(string path, bool enabled, string grades)
	{
		if (!Valid(enabled, grades)) throw new ArgumentException("请勾选允许消耗的材料品质。");
		Directory.CreateDirectory(Path.GetDirectoryName(path));
		string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
		try
		{
			File.WriteAllLines(temp, new[] { enabled ? "enabled=1" : "enabled=0", "source=bag+all", "grades=" + grades });
			if (File.Exists(path)) File.Replace(temp, path, null);
			else File.Move(temp, path);
			Enabled = enabled;
			Grades = grades;
			Unreadable = false;
		}
		finally { if (File.Exists(temp)) File.Delete(temp); }
	}
}
