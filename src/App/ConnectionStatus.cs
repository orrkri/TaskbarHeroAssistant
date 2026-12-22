using System;
using System.Drawing;
using System.Threading;

internal static class ConnectionStatus
{
	private static readonly Template Heading = new Template("server_retry_heading");

	private static readonly Template Message = new Template("server_retry_message");

	internal enum Warning { None, Retrying, Other }

	internal static bool IsRetrying(Pixels frame, CancellationToken token)
	{
		return ReadWarning(frame, token) == Warning.Retrying;
	}

	internal static Warning ReadWarning(Pixels frame, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		if (frame == null)
		{
			throw new ArgumentNullException("frame");
		}
		Point? point = Heading.Find(frame, new Rectangle(0, 0, frame.W, frame.H), token);
		if (!point.HasValue)
		{
			return Warning.None;
		}
		token.ThrowIfCancellationRequested();
		int x = point.Value.X - 4;
		if (Message.Matches(frame, x, point.Value.Y + 94)) return Warning.Retrying;

		// The 1.4 dialog moves the text up 11 px and changes antialiasing.
		// Match the strokes of each line, not the dark background shared by alerts.
		int y = point.Value.Y + 83;
		Pixels text = Message.P;
		bool retry = frame.Contains(new Rectangle(x, y, text.W, text.H)) &&
			MatchesLine(frame, x, y, 0, text.H / 2) &&
			MatchesLine(frame, x, y, text.H / 2, text.H);
		return retry ? Warning.Retrying : Warning.Other;
	}

	private static bool MatchesLine(Pixels frame, int x, int y, int top, int bottom)
	{
		int expected = 0, seen = 0, common = 0;
		for (int row = top; row < bottom; row++)
		for (int col = 0; col < Message.P.W; col++)
		{
			bool a = Message.P.R(col, row) > 105;
			bool b = frame.R(x + col, y + row) > 105;
			if (a) expected++;
			if (b) seen++;
			if (a && b) common++;
		}
		return expected > 0 && common * 100 >= 88 * Math.Max(expected, seen);
	}
}
