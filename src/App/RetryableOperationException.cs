using System;

internal sealed class RetryableOperationException : InvalidOperationException
{
	internal RetryableOperationException(string message)
		: base(message)
	{
	}
}
