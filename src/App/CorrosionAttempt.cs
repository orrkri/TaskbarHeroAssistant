using System;

internal sealed class CorrosionAttempt
{
	internal readonly int Count;

	internal readonly ulong MaterialsHash;

	private int emptyCount;

	private DateTime emptySince;

	private DateTime lastEmpty;

	internal CorrosionReceipt Receipt;

	internal bool Submitted { get; private set; }

	internal DateTime SubmittedUtc { get; private set; }

	internal bool CanSubmit
	{
		get
		{
			return !Submitted;
		}
	}

	internal CorrosionAttempt(int count, ulong hash)
	{
		if (count < 1 || count > 9)
		{
			throw new ArgumentOutOfRangeException("count");
		}
		Count = count;
		MaterialsHash = hash;
	}

	internal void MarkSubmitted(DateTime now)
	{
		Submitted = true;
		SubmittedUtc = now;
		emptyCount = 0;
	}

	internal bool ObserveEmpty(DateTime now, bool idle)
	{
		if (!Submitted || !idle)
		{
			emptyCount = 0;
			return false;
		}
		if (emptyCount == 0 || now < lastEmpty || now - lastEmpty > TimeSpan.FromSeconds(4.0))
		{
			emptySince = now;
			emptyCount = 0;
		}
		lastEmpty = now;
		emptyCount++;
		if (emptyCount >= 3)
		{
			return now - emptySince >= TimeSpan.FromSeconds(3.0);
		}
		return false;
	}
}
