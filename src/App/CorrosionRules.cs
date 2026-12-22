using System;
using System.Linq;

// A run captures the chosen grades independently of the synthesis checkboxes.
internal sealed class CorrosionRules
{
	private const string WhiteOnly = "1000000000" + "111" + "0";
	internal readonly bool Enabled;
	internal readonly bool[] Grades;
	internal readonly bool[] Kinds;
	internal readonly bool Leftovers;

	internal CorrosionRules(bool enabled, bool[] grades, bool[] kinds, bool leftovers)
	{
		if (grades == null || grades.Length != 10 || kinds == null || kinds.Length != 3)
			throw new ArgumentException("腐蚀品质或装备类型不完整。");
		Enabled = enabled;
		Grades = (bool[])grades.Clone();
		Kinds = (bool[])kinds.Clone();
		Leftovers = leftovers;
	}

	internal bool Allows(Grade grade, int kind)
	{
		return Enabled && grade >= Grade.Common && grade <= Grade.Cosmic && Grades[(int)grade - 1]
			&& kind >= 0 && kind < Kinds.Length && Kinds[kind];
	}

	internal bool BlocksCraft(Grade grade, bool accessory)
	{
		// Equipment autofill combines weapons and armor. It cannot exclude one type.
		return !Leftovers && (accessory ? Allows(grade, 2) : Allows(grade, 0) || Allows(grade, 1));
	}

	internal static CorrosionRules FromOptions(string options)
	{
		if (RunDefaults.Valid(options)) options = options.Substring(0, options.Length - 1);
		if (!SessionWatch.ValidOptions(options)) options = "000000000000";
		string extra = options.Length == 12 ? WhiteOnly : options.Substring(12);
		return new CorrosionRules(options[11] == '1',
			extra.Take(10).Select(c => c == '1').ToArray(),
			extra.Skip(10).Take(3).Select(c => c == '1').ToArray(), extra[13] == '1');
	}

	internal string WithOptions(string options)
	{
		if (!SessionWatch.ValidOptions(options) || options.Length != 12 || (options[11] == '1') != Enabled)
			throw new ArgumentException("腐蚀开关与本轮设置不一致。");
		string extra = new string(Grades.Concat(Kinds).Select(x => x ? '1' : '0').ToArray())
			+ (Leftovers ? "1" : "0");
		return extra == WhiteOnly ? options : options + extra;
	}
}
