using System.Drawing;

internal static class WarehouseChoice
{
	internal static bool IsChecked(Pixels frame, Rectangle field)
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
