using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

internal sealed class Template
{
	internal Pixels P;

	internal Template(string name)
	{
		using (Bitmap b = new Bitmap(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", name + ".png")))
		{
			P = new Pixels(b);
		}
	}

	internal Template(string name, Rectangle region) : this(name)
	{
		using (Bitmap core = P.Crop(region))
		{
			P = new Pixels(core);
		}
	}

	internal bool Matches(Pixels f, int x, int y)
	{
		if (x < 0 || y < 0 || x + P.W > f.W || y + P.H > f.H)
		{
			return false;
		}
		int num = 0;
		int num2 = 0;
		for (int i = 2; i < P.H; i += 3)
		{
			for (int j = 2; j < P.W; j += 3)
			{
				int num3 = Math.Abs(P.R(j, i) - f.R(x + j, y + i)) + Math.Abs(P.G(j, i) - f.G(x + j, y + i)) + Math.Abs(P.B(j, i) - f.B(x + j, y + i));
				if (num3 > 50)
				{
					return false;
				}
				num += num3;
				num2++;
			}
		}
		return num <= num2 * 9;
	}

	internal Point? Find(Pixels f)
	{
		return Find(f, new Rectangle(0, 0, f.W, f.H), CancellationToken.None);
	}

	internal Point? Find(Pixels f, Rectangle searchArea, CancellationToken cancellation)
	{
		return FindCandidate(f, searchArea, cancellation, 0, 0, null, false);
	}

	internal Point? FindCandidate(Pixels f, Rectangle searchArea, CancellationToken cancellation, int left, int top, string kind, [Optional] bool wideLid)
	{
		cancellation.ThrowIfCancellationRequested();
		Rectangle rectangle = Rectangle.Intersect(new Rectangle(0, 0, f.W, f.H), searchArea);
		if (rectangle.Width < P.W || rectangle.Height < P.H)
		{
			return null;
		}
		int[] array = new int[4]
		{
			P.W / 2,
			3,
			P.W - 4,
			P.W / 3
		};
		int[] array2 = new int[4]
		{
			P.H / 2,
			3,
			P.H - 4,
			P.H / 3
		};
		for (int i = rectangle.Top; i <= rectangle.Bottom - P.H; i++)
		{
			if ((i & 0x1F) == 0)
			{
				cancellation.ThrowIfCancellationRequested();
			}
			for (int j = rectangle.Left; j <= rectangle.Right - P.W; j++)
			{
				bool flag = true;
				for (int k = 0; k < 4; k++)
				{
					if (Math.Abs(P.R(array[k], array2[k]) - f.R(j + array[k], i + array2[k])) + Math.Abs(P.G(array[k], array2[k]) - f.G(j + array[k], i + array2[k])) + Math.Abs(P.B(array[k], array2[k]) - f.B(j + array[k], i + array2[k])) > 35)
					{
						flag = false;
						break;
					}
				}
				if (flag && Matches(f, j, i) && (kind == null || ChestLocator.IsBattleBubble(f, new ChestTarget(this, new Point(j, i), left, top, kind, wideLid).Bounds, wideLid)))
				{
					return new Point(j, i);
				}
			}
		}
		return null;
	}
}
