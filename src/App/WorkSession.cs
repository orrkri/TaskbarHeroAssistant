using System;
using System.Collections.Generic;

internal sealed class WorkSession
{
	internal readonly ItemCache Cache = new ItemCache();

	internal readonly InventoryCapacity Capacity = new InventoryCapacity();

	internal DateTime SpaceRetryAfterUtc;

	internal int Chests;

	internal int Crafted;

	internal bool[] MaterialGrades = new bool[4];

	internal int MaterialCrafted;

	internal DateTime NextMaterialCheckUtc;

	internal bool MaterialModePending;

	internal bool AccessoryEnabled;
	internal int AccessoryCrafted;
	internal DateTime NextAccessoryCheckUtc;
	internal bool AccessoryModePending;

	internal bool SpecialModePending { get { return MaterialModePending || AccessoryModePending; } }

	internal int Stored;

	internal int StoredMaterials;

	internal int OcrReads;

	internal int CacheHits;

	internal IntPtr Window;

	internal bool AwaitingReconnect;

	internal bool InventoryHomed;

	internal bool NeedsSort = true;

	internal bool BackgroundVerified;

	private CraftAttempt pendingCraft;
	private CorrosionAttempt pendingCorrosion;
	private bool cubeReturnPending;
	internal SessionWatch Watch;

	internal CraftAttempt PendingCraft
	{
		get { return pendingCraft; }
		set { pendingCraft = value; UpdateWatch(); }
	}

	internal CorrosionAttempt PendingCorrosion
	{
		get { return pendingCorrosion; }
		set { pendingCorrosion = value; UpdateWatch(); }
	}

	internal int Corroded;
	internal CorrosionRules Corrosion;
	internal readonly int[] CorrosionCounts = new int[10];
	internal readonly long[] CorrosionGain = new long[10];

	internal DateTime CorrosionRetryAfterUtc;

	internal bool CubeReturnPending
	{
		get { return cubeReturnPending; }
		set { cubeReturnPending = value; UpdateWatch(); }
	}

	internal void UpdateWatch()
	{
		if (Watch != null)
			Watch.Block(PendingCraft != null || PendingCorrosion != null || CubeReturnPending || SpecialModePending ||
				UnverifiedCorrosionBatches != null);
	}

	internal DateTime StorageBlockedUntil;

	internal DateTime RunningSinceUtc;

	internal DateTime LastProgressUtc;

	internal int Recoveries;

	internal int UnconfirmedCrafts;

	private bool hasBag;

	private ulong bag;

	private DateTime checkedAt;

	private bool hasFullInventory;

	private ulong fullInventory;

	internal readonly DateTime StartedAt = DateTime.UtcNow;

	internal HashSet<ulong> UnverifiedCorrosionBatches;

	internal int UnverifiedCorrosionCount;

	internal void Prepare(IntPtr window)
	{
		if (Window != IntPtr.Zero && Window != window)
		{
			Cache.Clear();
			AwaitingReconnect = false;
			InventoryHomed = false;
			NeedsSort = true;
			hasBag = false;
			hasFullInventory = false;
			BackgroundVerified = false;
		}
		Window = window;
	}

	internal bool ShouldProcess(ulong fingerprint, DateTime now)
	{
		if (hasBag && bag == fingerprint)
		{
			return now - checkedAt >= TimeSpan.FromSeconds(15.0);
		}
		return true;
	}

	internal bool BagChanged(ulong fingerprint)
	{
		if (hasBag)
		{
			return bag != fingerprint;
		}
		return true;
	}

	internal void MarkProcessed(ulong fingerprint, DateTime now)
	{
		bag = fingerprint;
		hasBag = true;
		checkedAt = now;
		BoundedRecovery.BatchCompleted();
	}

	internal void InvalidateBag()
	{
		hasBag = false;
	}

	internal bool ReconcileEmptyCraft(CraftAttempt attempt)
	{
		if (attempt == null || !object.ReferenceEquals(PendingCraft, attempt) || attempt.ResultCounted || !attempt.IdleConfirmed)
		{
			return false;
		}
		PendingCraft = null;
		if (attempt.Submissions > 0)
		{
			UnconfirmedCrafts++;
		}
		Recoveries++;
		NeedsSort = true;
		Capacity.BeginScan();
		InvalidateBag();
		LastProgressUtc = DateTime.UtcNow;
		return true;
	}

	internal bool ObserveFullInventory(ulong fingerprint)
	{
		bool result = !hasFullInventory || fullInventory != fingerprint;
		fullInventory = fingerprint;
		hasFullInventory = true;
		return result;
	}
}
