using System.Drawing;

internal static class WarehouseChoice
{
	// 1.4 shows either a single centred bag or a gold chest + white plus + bag.
	// Both variants change brightness on hover. Never infer "bag only" from
	// the absence of a checkmark, a plus sign or a chest.
	private static bool Leather(Pixels f, int x, int y)
	{
		return f.R(x,y) >= 130 && f.R(x,y) - f.G(x,y) >= 35 && f.G(x,y) - f.B(x,y) >= 25;
	}

	private static bool Bag(Pixels f, int x, int y)
	{
		// Brown handle with a hole, a solid flap and a light metal clasp.
		if (!Leather(f,x,y-7) || f.R(x,y-5) > 20 || !Leather(f,x-3,y-5) || !Leather(f,x+2,y-5))
			return false;
		for (int dx=-7; dx<=6; dx+=2)
			if (!Leather(f,x+dx,y-3) || !Leather(f,x+dx,y+5)) return false;
		return f.R(x,y+1) >= 230 && f.G(x,y+1) >= 205 && f.B(x,y+1) >= 180 &&
			Leather(f,x-3,y+1) && Leather(f,x+2,y+1);
	}

	private static bool White(Pixels f, int x, int y)
	{
		return f.R(x,y) >= 225 && f.G(x,y) >= 225 && f.B(x,y) >= 225;
	}

	internal static bool BackpackOnly(Pixels f, Point c, Template legacy, bool corrosion = false)
	{
		int x = c.X + (corrosion ? 157 : 66), y = c.Y + 329;
		if (f.Contains(new Rectangle(x-30,y-14,60,28)) && Bag(f,x,y))
		{
			// The two side positions must be free of other symbols.
			for (int dy=-5; dy<=5; dy+=2)
				for (int dx=10; dx<=22; dx+=2)
					if (f.R(x-dx,y+dy) > 110 || f.R(x+dx,y+dy) > 110) return false;
			return true;
		}
		return legacy.Matches(f, c.X + (corrosion ? 96 : 47), c.Y + (corrosion ? 320 : 322));
	}

	internal static Point? DisableTarget(Pixels f, Point c, Template legacy, bool corrosion = false)
	{
		int x = c.X + (corrosion ? 157 : 66), y = c.Y + 329;
		if (f.Contains(new Rectangle(x-30,y-14,60,28)) && Bag(f,x+15,y) &&
			White(f,x,y-1) && White(f,x,y+4) && White(f,x-2,y+1) && White(f,x+3,y+1) &&
			f.R(x-15,y-1) > 200 && f.G(x-15,y-1) > 165 && f.B(x-15,y-1) < 150)
			return new Point(x,y);
		Rectangle field = corrosion ? new Rectangle(c.X+94,c.Y+318,22,22) :
			new Rectangle(c.X+47,c.Y+322,legacy.P.W,legacy.P.H);
		if (!IsChecked(f,field)) return null;
		return new Point(field.X+field.Width/2,field.Y+field.Height/2);
	}

	private static bool IsChecked(Pixels frame, Rectangle field)
	{
		if (!frame.Contains(field) || field.Width < 10 || field.Height < 10)
		{
			return false;
		}
		int num = 0;
		int num2 = 0;
		int num3 = field.Width * field.Height;
		for (int i = field.Top; i < field.Bottom; i++)
		{
			for (int j = field.Left; j < field.Right; j++)
			{
				int num4 = frame.R(j, i);
				int num5 = frame.G(j, i);
				int num6 = frame.B(j, i);
				if (num5 >= 90 && (double)num5 > (double)num4 * 1.4 && (double)num5 > (double)num6 * 1.3)
				{
					num++;
				}
				if (num4 < 70 && num5 < 70 && num6 < 70)
				{
					num2++;
				}
			}
		}
		if (num >= 6 && (double)num < (double)num3 * 0.55)
		{
			return (double)num2 > (double)num3 * 0.25;
		}
		return false;
	}
}
