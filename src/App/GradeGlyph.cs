using System;
using System.Drawing;
using System.IO;

internal sealed class GradeGlyph
{
	private readonly Pixels pattern;

	private readonly Grade grade;

	internal GradeGlyph(string file, Grade g)
	{
		using (Bitmap b = new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", file + ".png")))
		{
			pattern = new Pixels(b);
		}
		grade = g;
	}

	private bool Ink(Pixels f, int x, int y)
	{
		int num = f.R(x, y);
		int num2 = f.G(x, y);
		int num3 = f.B(x, y);
		if (grade == Grade.Common)
		{
			if (Math.Max(num, Math.Max(num2, num3)) - Math.Min(num, Math.Min(num2, num3)) < 30)
			{
				return num > 115;
			}
			return false;
		}
		if (grade == Grade.Uncommon)
		{
			if (num2 > 75 && (double)num2 > (double)num * 1.3)
			{
				return (double)num2 > (double)num3 * 1.3;
			}
			return false;
		}
		if (grade == Grade.Legendary)
		{
			if (num > 100 && num2 > 55 && (double)num > (double)num3 * 1.5)
			{
				return (double)num2 > (double)num3 * 1.3;
			}
			return false;
		}
		if (num3 > 90 && (double)num3 > (double)num * 1.3)
		{
			return (double)num3 > (double)num2 * 1.05;
		}
		return false;
	}

	internal bool Matches(Scene scene)
	{
		if (!scene.Cube.HasValue)
		{
			return false;
		}
		Point value = scene.Cube.Value;
		Pixels frame = scene.Frame;
		for (int i = value.Y + 377; i <= value.Y + 384; i++)
		{
			for (int j = value.X + 134; j <= value.X + 155; j++)
			{
				if (!frame.Contains(new Rectangle(j, i, pattern.W, pattern.H)))
				{
					continue;
				}
				int num = 0;
				int num2 = 0;
				for (int k = 0; k < pattern.H; k++)
				{
					for (int l = 0; l < pattern.W; l++)
					{
						bool flag = Ink(pattern, l, k);
						if (flag)
						{
							num2++;
						}
						if (flag != Ink(frame, j + l, i + k))
						{
							num++;
						}
					}
				}
				if (num2 >= 25 && (double)num <= (double)num2 * 0.12)
				{
					return true;
				}
			}
		}
		return false;
	}
}
