using System;
using System.Threading;

internal static class ClickSequence
{
	internal static void Run(Action<bool> button, Action<int> wait, Action park, CancellationToken token)
	{
		token.ThrowIfCancellationRequested();
		bool flag = false;
		try
		{
			flag = true;
			button(true);
			wait(120);
		}
		finally
		{
			if (flag)
			{
				button(false);
			}
		}
		wait(120);
		token.ThrowIfCancellationRequested();
		park();
	}
}
