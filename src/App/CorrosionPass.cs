using System;
using System.Threading;

internal static class CorrosionPass
{
	internal static bool Run(Action inspectOrFeed, Func<bool> hasPending, Func<bool> restoreSynthesis, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		inspectOrFeed();
		token.ThrowIfCancellationRequested();
		if (!hasPending())
		{
			return restoreSynthesis();
		}
		return false;
	}
}
