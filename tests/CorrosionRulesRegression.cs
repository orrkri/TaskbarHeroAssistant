using System;
using System.IO;
using System.Reflection;

internal static class CorrosionRulesRegression
{
	const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
	static void Check(bool condition, string message)
	{
		if (!condition) throw new Exception(message);
	}

	static void Main(string[] args)
	{
		var app = Assembly.LoadFrom(args[0]);
		var rules = app.GetType("CorrosionRules", true);
		var grade = app.GetType("Grade", true);
		var defaults = app.GetType("RunDefaults", true);
		var valid = app.GetType("SessionWatch", true).GetMethod("ValidOptions", All);
		Func<string,object> read = s => rules.GetMethod("FromOptions", All).Invoke(null, new object[]{s});
		Func<object,string,string> write = (r,s) => (string)rules.GetMethod("WithOptions", All).Invoke(r, new object[]{s});
		Func<object,int,int,bool> allows = (r,g,k) => (bool)rules.GetMethod("Allows", All).Invoke(r, new object[]{Enum.ToObject(grade,g),k});
		Func<object,int,bool,bool> blocks = (r,g,a) => (bool)rules.GetMethod("BlocksCraft", All).Invoke(r, new object[]{Enum.ToObject(grade,g),a});
		const string on = "111100000111", off = "111100000110";
		Check(write(read(on+"1"),on)==on && write(read(off),off)==off,"legacy options changed");
		for (int kind=0;kind<3;kind++)
			Check(allows(read(on),1,kind) && !allows(read(on),2,kind) && !allows(read(off),1,kind),"legacy scope changed");
		foreach (int g in new[]{-1,0,11,99}) Check(!allows(read(on),g,0),"invalid grade");
		Check(!allows(read(on),1,-1) && !allows(read(on),1,3),"invalid kind");
		for (int g=1;g<=10;g++)
		for (int k=0;k<3;k++)
		foreach (bool after in new[]{false,true})
		{
			bool[] grades = new bool[10], kinds = new bool[3];
			grades[g-1] = kinds[k] = true;
			var initial = Activator.CreateInstance(rules,All,null,new object[]{true,grades,kinds,after},null);
			grades[g-1] = kinds[k] = false;
			string snapshot = write(initial,on);
			Check(snapshot.Length==26 && (bool)valid.Invoke(null,new object[]{snapshot}),"bad observer snapshot");
			var restored = read(snapshot);
			Check(write(read(snapshot+"0"),on)==snapshot,"background flag changed rules");
			for(int i=1;i<=10;i++)
			{
				for(int j=0;j<3;j++) Check(allows(restored,i,j)==(i==g && j==k),"restored permission");
				Check(blocks(restored,i,false)==(!after && i==g && k<2),"gear priority");
				Check(blocks(restored,i,true)==(!after && i==g && k==2),"accessory priority");
			}
		}
		foreach(string bad in new[]{on+"x",on+"00000000001110",on+"11111111110001",on+"1111111111111x"})
			Check(!(bool)valid.Invoke(null,new object[]{bad}) && !allows(read(bad),1,0),"bad snapshot accepted");
		string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,Guid.NewGuid().ToString("N")+".ini");
		Action<string> save = s => defaults.GetMethod("Save", All).Invoke(null,new object[]{path,s});
		Func<string> load = () => (string)defaults.GetMethod("Load", All).Invoke(null,new object[]{path});
		try
		{
			string flags=on+"010000000000111";
			save(off+"1");
			Check(load()==off+"1","v1 defaults");
			save(flags);
			Check(load()==flags && allows(read(load()),2,2) && !allows(read(load()),2,0),"v2 defaults");
			var lines=File.ReadAllLines(path);
			lines[1]="options="+flags.Remove(12,1).Insert(12,"1");
			File.WriteAllLines(path,lines);
			Check(load()==null,"bit change authorized an extra grade");
			File.WriteAllLines(path,new[]{"version=2","options="+on+"1"});
			Check(load()==null,"truncated v2 silently became v1");
			save(off+"1");
			Check(load()==off+"1","cannot restore legacy defaults");
		}
		finally { if (File.Exists(path)) File.Delete(path); }
		Console.WriteLine("PASS corrosion grade, kind, order, legacy and extended defaults, snapshot restore and corruption");
	}
}
