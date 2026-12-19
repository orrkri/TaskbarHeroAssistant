using System;
using System.Drawing;
using System.Threading;

internal static class ChestLocator
{
	// The progress fill changes two columns on the left and four on the
	// right of this sprite. Keep its 28px body and check the bubble separately.
	private static readonly Template ClosedBlue = new Template("blue_chest", new Rectangle(2, 0, 28, 20));

	private static readonly Template OpenBlue = new Template("blue_chest_open");

	private static readonly Template Brown = new Template("brown_chest");

	private static readonly Template PlagueBlue = new Template("plague_blue_chest");

	private static readonly Template PlagueBrown = new Template("plague_brown_chest");

	private static readonly Template PlagueBlueOpen = new Template("plague_blue_chest_open");

	private static readonly Template PlagueBrownOpen = new Template("plague_brown_chest_open");

	private static readonly Template PlagueBoss = new Template("plague_boss_chest");

	private static readonly Template PlagueBossOpen = new Template("plague_boss_chest_open");

	internal static ChestTarget Find(Pixels frame, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		if (frame == null)
		{
			throw new ArgumentNullException("frame");
		}
		Rectangle area = new Rectangle(0, Math.Max(0, frame.H - 240), frame.W, Math.Min(240, frame.H));
		return Find(frame, ClosedBlue, 14, 4, "蓝箱", area, token)
			?? Find(frame, OpenBlue, 12, 2, "蓝箱", area, token)
			?? Find(frame, Brown, 15, 7, "棕箱", area, token)
			?? Find(frame, PlagueBlue, 12, 4, "瘟疫蓝箱", area, token)
			?? Find(frame, PlagueBrown, 15, 7, "瘟疫棕箱", area, token)
			?? Find(frame, PlagueBlueOpen, 15, 8, "瘟疫蓝箱", area, token, true)
			?? Find(frame, PlagueBrownOpen, 15, 6, "瘟疫棕箱", area, token)
			?? Find(frame, PlagueBoss, 13, 2, "瘟疫首领箱", area, token)
			?? Find(frame, PlagueBossOpen, 15, 6, "瘟疫首领箱", area, token, true)
			?? BossChestFinder.Find(frame, token);
	}

	private static ChestTarget Find(Pixels frame, Template icon, int left, int top, string kind, Rectangle area, CancellationToken token, bool wideLid = false)
	{
		Point? point = icon.FindCandidate(frame, area, token, left, top, kind, wideLid);
		if (!point.HasValue)
		{
			return null;
		}
		ChestTarget chestTarget = new ChestTarget(icon, point.Value, left, top, kind, wideLid);
		if (!chestTarget.Matches(frame))
		{
			return null;
		}
		return chestTarget;
	}

	internal static bool IsBattleBubble(Pixels frame, Rectangle bounds, bool wideLid = false)
	{
		if (bounds.Top < Math.Max(0, frame.H - 240) || !frame.Contains(bounds))
		{
			return false;
		}
		int num = 0;
		int num2 = 0;
		Point[] array = new Point[9]
		{
			new Point(2, 8),
			new Point(2, 17),
			new Point(2, 26),
			new Point(52, 8),
			new Point(52, 17),
			new Point(52, 26),
			new Point(10, 34),
			new Point(24, 34),
			new Point(42, 34)
		};
		for (int i = 0; i < array.Length; i++)
		{
			Point point = array[i];
			if (!wideLid || point.X != 52 || point.Y >= 26)
			{
				num2++;
				int x = bounds.X + point.X;
				int y = bounds.Y + point.Y;
				if (frame.R(x, y) >= 110 && frame.G(x, y) >= 110 && frame.B(x, y) >= 110)
				{
					num++;
				}
			}
		}
		return num >= (wideLid ? num2 : 8);
	}
}
