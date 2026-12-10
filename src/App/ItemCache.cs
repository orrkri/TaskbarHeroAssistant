using System;
using System.Collections.Generic;

internal sealed class ItemCache
{
	private sealed class Entry
	{
		internal string Text;

		internal DateTime Until;

		internal int lootGeneration;
	}

	private readonly Dictionary<ulong, Entry> entries = new Dictionary<ulong, Entry>();

	internal int lootGeneration;

	internal bool TryGet(ulong hash, DateTime now, out string text)
	{
		text = null;
		Entry value;
		if (!entries.TryGetValue(hash, out value) || now >= value.Until)
		{
			return false;
		}
		text = value.Text;
		return text != null;
	}

	internal bool ShouldRead(ulong hash, DateTime now)
	{
		Entry value;
		if (entries.TryGetValue(hash, out value) && (value.Text != null || value.lootGeneration == lootGeneration))
		{
			return now >= value.Until;
		}
		return true;
	}

	internal void Record(ulong hash, string text, DateTime now)
	{
		if (string.IsNullOrWhiteSpace(text))
		{
			throw new ArgumentException("Empty classification");
		}
		Put(hash, text, now.AddMinutes(10.0), now);
	}

	internal void RecordFailure(ulong hash, DateTime now)
	{
		Put(hash, null, now.AddSeconds(180.0), now);
	}

	private void Put(ulong hash, string text, DateTime until, DateTime now)
	{
		if (entries.Count >= 2048)
		{
			List<ulong> list = new List<ulong>();
			foreach (KeyValuePair<ulong, Entry> entry in entries)
			{
				if (entry.Value.Until <= now)
				{
					list.Add(entry.Key);
				}
			}
			foreach (ulong item in list)
			{
				entries.Remove(item);
			}
			if (entries.Count >= 2048)
			{
				ulong key = 0uL;
				DateTime dateTime = DateTime.MaxValue;
				foreach (KeyValuePair<ulong, Entry> entry2 in entries)
				{
					if (entry2.Value.Until < dateTime)
					{
						key = entry2.Key;
						dateTime = entry2.Value.Until;
					}
				}
				entries.Remove(key);
			}
		}
		entries[hash] = new Entry
		{
			Text = text,
			Until = until,
			lootGeneration = lootGeneration
		};
	}

	internal void Clear()
	{
		entries.Clear();
	}
}
