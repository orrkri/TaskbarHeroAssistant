using System;
using System.Collections.Generic;

public static class CorrosionCandidate
{
    private static readonly Queue<KeyValuePair<ulong, DateTime>> recent = new Queue<KeyValuePair<ulong, DateTime>>();
    private static readonly HashSet<ulong> pending = new HashSet<ulong>();

    public static bool IsVisualCandidate(int visualGrade)
    {
        return visualGrade == 1 || visualGrade == -1 || visualGrade == 99;
    }

    // This grants one fresh tooltip inspection only. The worker independently
    // identifies the item and verifies each occupied cube slot before submitting.
    public static bool ShouldRead(int visualGrade, ulong icon, int cachedGrade, bool material, bool knownWhite, DateTime now)
    {
        if (!IsVisualCandidate(visualGrade)) return false;
        if (material || (cachedGrade != -1 && cachedGrade != 1)) return false;
        if (knownWhite) return true;
        lock (recent)
        {
            while (recent.Count != 0 && recent.Peek().Value <= now)
                pending.Remove(recent.Dequeue().Key);
            if (pending.Count >= 2048 || !pending.Add(icon)) return false;
            recent.Enqueue(new KeyValuePair<ulong, DateTime>(icon, now.AddSeconds(45)));
            return true;
        }
    }
}
