using System;
using System.Drawing;
using System.Threading;

internal static class HeroEntry
{
	private static readonly Template Closed = new Template("hero_toggle_closed");

	internal static Point? FindClosed(Pixels frame, CancellationToken token)
	{
		Point? point = Closed.Find(frame, new Rectangle(0, Math.Max(0, frame.H - 170), frame.W, Math.Min(170, frame.H)), token);
		if (!point.HasValue)
		{
			return null;
		}
		return new Point(point.Value.X + Closed.P.W / 2, point.Value.Y + Closed.P.H / 2);
	}

	internal static bool MatchesClosed(Pixels frame, Point center)
	{
		return Closed.Matches(frame, center.X - Closed.P.W / 2, center.Y - Closed.P.H / 2);
	}
}
