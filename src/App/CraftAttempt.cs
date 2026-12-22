using System;

internal sealed class CraftAttempt
{
	internal readonly Grade Grade;

	internal enum Category { Equipment, Material, Accessory }
	internal Category Kind;

	internal readonly ulong MaterialsHash;

	internal DateTime LastPickupUtc;

	private readonly ulong[] originalItems;

	private DateTime idleSinceUtc;

	private DateTime lastIdleUtc;

	private ulong idleFingerprint;

	private int idleObservations;

	internal DateTime LastSubmittedUtc { get; private set; }

	internal int Submissions { get; private set; }

	internal bool ResultCounted { get; private set; }

	internal bool IdleConfirmed
	{
		get
		{
			if (idleObservations >= 3)
			{
				return lastIdleUtc - idleSinceUtc >= TimeSpan.FromSeconds(3.0);
			}
			return false;
		}
	}

	internal CraftAttempt(Grade grade, ulong materialsHash, ulong[] itemHashes)
	{
		Grade = grade;
		MaterialsHash = materialsHash;
		originalItems = (ulong[])itemHashes.Clone();
	}

	internal void MarkSubmitted(DateTime now)
	{
		LastSubmittedUtc = now;
		Submissions++;
		ResetIdleObservation();
	}

	internal void ResetIdleObservation()
	{
		idleObservations = 0;
		idleSinceUtc = (lastIdleUtc = DateTime.MinValue);
	}

	internal bool ObserveIdle(DateTime now, bool idle, ulong fingerprint)
	{
		if (!idle || ResultCounted || (Submissions > 0 && now - LastSubmittedUtc < TimeSpan.FromSeconds(30.0)))
		{
			ResetIdleObservation();
			return false;
		}
		if (idleObservations == 0 || fingerprint != idleFingerprint || now < lastIdleUtc || now - lastIdleUtc > TimeSpan.FromSeconds(3.0))
		{
			idleSinceUtc = now;
			idleObservations = 0;
			idleFingerprint = fingerprint;
		}
		lastIdleUtc = now;
		idleObservations++;
		return IdleConfirmed;
	}

	internal bool CanResubmit(DateTime now, bool identicalRecipe, bool serverRetry)
	{
		if (!ResultCounted && identicalRecipe && !serverRetry)
		{
			return Submissions == 0;
		}
		return false;
	}

	internal bool MatchesResult(Grade grade, ulong itemHash, bool centralSlot)
	{
		if (Submissions > 0 && centralSlot && grade >= Grade && grade >= Grade.Common && grade <= Grade.Cosmic)
		{
			return Array.IndexOf(originalItems, itemHash) < 0;
		}
		return false;
	}

	internal bool MarkResultCounted()
	{
		if (ResultCounted)
		{
			return false;
		}
		ResultCounted = true;
		return true;
	}
}
