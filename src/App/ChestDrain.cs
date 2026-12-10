using System;
using System.Threading;

internal static class ChestDrain
{
	internal static int Run(Func<bool> openOne, CancellationToken token)
	{
		int i;
		for (i = 0; i < 64; i++)
		{
			token.ThrowIfCancellationRequested();
			if (!openOne())
			{
				break;
			}
		}
		return i;
	}
}
