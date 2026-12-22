using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

internal sealed class CorrosionItem
{
	internal readonly Grade Quality;
	internal readonly int Kind;
	internal readonly string Title;
	internal readonly Rectangle Slot;

	private CorrosionItem(Grade quality, int kind, string title, Rectangle slot)
	{
		Quality = quality;
		Kind = kind;
		Title = title;
		Slot = slot;
	}

	internal static CorrosionItem Read(CorrosionRules rules, string text, Rectangle slot)
	{
		Grade grade;
		int kind;
		if (!CorrosionPolicy.Identify(text, out grade, out kind) || !rules.Allows(grade, kind)) return null;
		return new CorrosionItem(grade, kind, Recognition.Compact(text.Split('\n')[0]), slot);
	}

	internal bool Matches(CorrosionItem other)
	{
		return other != null && other.Quality == Quality && other.Kind == Kind && other.Title == Title;
	}

	internal static bool Take(List<CorrosionItem> items, CorrosionItem item)
	{
		int index = items.FindIndex(candidate => candidate.Matches(item));
		if (index < 0) return false;
		items.RemoveAt(index);
		return true;
	}
}

internal sealed partial class GameRobot
{
	private readonly CorrosionRules corrosionRules;
	private readonly ItemCache unreadableForCorrosion = new ItemCache();
	// A partial recipe grants a bounded set of matches for this return only.
	private List<CorrosionItem> corrosionRemainder;

	private bool MayInspectCorrosion(Grade visual, ulong hash)
	{
		if (visual == Grade.Empty) return false;
		if (visual >= Grade.Common && visual <= Grade.Rare && !corrosionRules.Grades[(int)visual - 1]) return false;
		if (corrosionRules.Leftovers && (corrosionRemainder == null || !corrosionRemainder.Any(x =>
			visual == Grade.Unknown || visual == Grade.Higher || visual == x.Quality))) return false;
		string cached;
		DateTime now = DateTime.UtcNow;
		if (!unreadableForCorrosion.ShouldRead(hash, now)) return false;
		if (!session.Cache.TryGet(hash, now, out cached)) return true;
		if (Recognition.IsMaterial(cached)) return false;
		Grade known = Recognition.TooltipGrade(cached);
		return known == Grade.Unknown || (known >= Grade.Common && known <= Grade.Cosmic &&
			corrosionRules.Grades[(int)known - 1]);
	}

	private CorrosionItem ReadCorrosionItem(Rectangle slot, int source)
	{
		try { return CorrosionItem.Read(corrosionRules, HoverTextCore(slot, false, source), slot); }
		catch (InvalidOperationException ex)
		{
			if (!ex.Message.StartsWith("未能读清") && !ex.Message.StartsWith("OCR 超时")) throw;
			return null;
		}
		finally { Park(); }
	}

	private List<CorrosionItem> ReadRemainder(Scene filled, Point cube, bool accessory)
	{
		if (!corrosionRules.Enabled || !corrosionRules.Leftovers || session.PendingCraft != null ||
			session.PendingCorrosion != null || filled.Cube != cube || DateTime.UtcNow < session.CorrosionRetryAfterUtc)
			return null;
		if (accessory ? !session.AccessoryEnabled || !corrosionRules.Kinds[2] :
			!corrosionRules.Kinds[0] && !corrosionRules.Kinds[1]) return null;
		var slots = CorrosionSlots(filled);
		if (slots.Count == 0 || slots.Count >= 9 || !RemainderPage(filled, cube, accessory)) return null;
		ulong fingerprint = CorrosionHash(filled);
		var result = new List<CorrosionItem>();
		foreach (Rectangle slot in slots)
		{
			var item = ReadCorrosionItem(slot, 2);
			if (item == null || (item.Kind == 2) != accessory) continue;
			if (accessory ? session.AccessoryEnabled && item.Quality < Grade.Legendary :
				Recognition.IsAllowed(allowed, item.Quality)) result.Add(item);
		}
		var fresh = See();
		if (fresh.Hero != filled.Hero || !RemainderPage(fresh, cube, accessory) || CorrosionHash(fresh) != fingerprint)
			throw new RetryableOperationException("复核余料时魔方或物品发生变化，本批未腐蚀。");
		return result;
	}

	private bool RemainderPage(Scene scene, Point cube, bool accessory)
	{
		return scene.Cube == cube && (accessory ? CubePreparation.AccessoryReady(this, scene, cube)
			: CubePreparation.EquipmentReady(this, scene, cube));
	}

	private void CorrodeReturned(List<CorrosionItem> items)
	{
		if (items == null || items.Count == 0 || !corrosionRules.Enabled || !corrosionRules.Leftovers || CubeBusy()) return;
		var scene = See();
		if (!scene.Cube.HasValue || !EmptyGrid(scene, scene.Cube.Value)) return;
		Say("本批未满 9 件，按规则核对退回的 " + items.Count + " 件装备。");
		corrosionRemainder = items;
		try { CorrodeItems(); }
		finally { corrosionRemainder = null; }
	}
}
