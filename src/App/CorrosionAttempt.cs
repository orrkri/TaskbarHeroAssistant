using System;
using System.Drawing;

internal sealed class CorrosionAttempt
{
	internal readonly int Count;
	internal Grade Quality = Grade.Common;

	internal readonly ulong MaterialsHash;

	private Point? hero;
	private int offset;
	private ulong bagAfterLoading;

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
		if (Submitted) throw new InvalidOperationException("本批腐蚀已经提交。");
		Submitted = true;
		SubmittedUtc = now;
		emptyCount = 0;
	}

	// The same visible slots must still be present after the cube clears.
	// Returning equipment also clears the cube, but changes the backpack.
	internal void RememberBag(Scene scene, ulong hash)
	{
		if (Submitted || !scene.Hero.HasValue || !scene.InventoryGridKnown)
			throw new InvalidOperationException("未能核实腐蚀前的背包位置。");
		hero = scene.Hero;
		offset = scene.InventoryOffset;
		bagAfterLoading = hash;
	}

	internal bool SameBag(Scene scene, ulong hash)
	{
		return hero.HasValue && scene.Hero == hero && scene.InventoryGridKnown &&
			scene.InventoryOffset == offset && bagAfterLoading == hash;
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
