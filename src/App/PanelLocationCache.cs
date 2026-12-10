using System.Diagnostics;
using System.Drawing;
using System.Threading;

internal sealed class PanelLocationCache
{
	private Point? lastPosition;

	private long nextFullSearch;

	private int width;

	private int height;

	internal int FullSearchCount { get; private set; }

	internal void Invalidate()
	{
		nextFullSearch = 0L;
	}

	internal Point? Locate(Template template, Pixels frame, CancellationToken cancellation)
	{
		cancellation.ThrowIfCancellationRequested();
		if (width != frame.W || height != frame.H)
		{
			width = frame.W;
			height = frame.H;
			nextFullSearch = 0L;
		}
		if (lastPosition.HasValue && template.Matches(frame, lastPosition.Value.X, lastPosition.Value.Y))
		{
			nextFullSearch = 0L;
			return lastPosition;
		}
		long timestamp = Stopwatch.GetTimestamp();
		if (timestamp < nextFullSearch)
		{
			return null;
		}
		if (lastPosition.HasValue)
		{
			Point value = lastPosition.Value;
			Point? result = template.Find(frame, new Rectangle(value.X - 16, value.Y - 16, template.P.W + 32, template.P.H + 32), cancellation);
			if (result.HasValue)
			{
				lastPosition = result;
				return result;
			}
		}
		FullSearchCount++;
		Point? result2 = template.Find(frame, new Rectangle(0, 0, frame.W, frame.H), cancellation);
		if (result2.HasValue)
		{
			lastPosition = result2;
			nextFullSearch = 0L;
		}
		else
		{
			nextFullSearch = Stopwatch.GetTimestamp() + Stopwatch.Frequency * 1200 / 1000;
		}
		return result2;
	}
}
