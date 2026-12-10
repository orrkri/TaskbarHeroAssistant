using System;

internal sealed class InventoryCapacity
{
	private bool scanning;

	private bool observed;

	private int maximumObserved;

	internal bool Known { get; private set; }

	internal int FreeSlots { get; private set; }

	internal bool CanOpenChest
	{
		get
		{
			if (Known)
			{
				return FreeSlots > 2;
			}
			return false;
		}
	}

	internal void BeginScan()
	{
		scanning = true;
		observed = false;
		maximumObserved = 0;
		Known = false;
		FreeSlots = 0;
	}

	internal void ObserveFreeSlots(int visibleEmptyCount)
	{
		if (visibleEmptyCount < 0)
		{
			throw new ArgumentOutOfRangeException("visibleEmptyCount");
		}
		if (!scanning)
		{
			throw new InvalidOperationException("BeginScan must precede inventory observations.");
		}
		observed = true;
		maximumObserved = Math.Max(maximumObserved, visibleEmptyCount);
	}

	internal void FinishScan()
	{
		if (!scanning)
		{
			throw new InvalidOperationException("No inventory scan is in progress.");
		}
		scanning = false;
		Known = observed;
		FreeSlots = (observed ? maximumObserved : 0);
	}

	internal void RecordChestClick()
	{
		if (FreeSlots > 0)
		{
			FreeSlots--;
		}
	}

	internal bool ShouldProcessFirst(bool storageBlocked)
	{
		if (Known && FreeSlots > 2)
		{
			return storageBlocked;
		}
		return true;
	}
}
