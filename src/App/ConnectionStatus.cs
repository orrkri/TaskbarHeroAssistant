using System;
using System.Drawing;
using System.Threading;

internal static class ConnectionStatus
{
	private static readonly Template Heading = new Template("server_retry_heading");

	private static readonly Template Message = new Template("server_retry_message");

	internal static bool IsRetrying(Pixels frame, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		if (frame == null)
		{
			throw new ArgumentNullException("frame");
		}
		Point? point = Heading.Find(frame, new Rectangle(0, 0, frame.W, frame.H), token);
		if (!point.HasValue)
		{
			return false;
		}
		token.ThrowIfCancellationRequested();
		return Message.Matches(frame, point.Value.X - 4, point.Value.Y + 94);
	}
}
