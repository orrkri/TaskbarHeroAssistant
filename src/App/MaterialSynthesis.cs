using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;

internal sealed partial class GameRobot
{
	private static bool EmptyGrid(Scene scene, Point cube)
	{
		return scene.Cube == cube && Enumerable.Range(0, 9).All(i =>
			Recognition.EmptyMaterial(scene.Frame, Scene.Material(cube, i)));
	}

	private string MaterialGuard(Scene scene, Point cube, out Grade grade, out ulong hash)
	{
		grade = Grade.Unknown;
		hash = 0;
		if (!CubePreparation.MaterialReady(this, scene, cube))
			return "未确认材料类别及背包和仓库来源";
		if (session.MaterialGrades.Length != 4) return "材料品质设置无效";
		string reason = vision.CheckIngredients(scene, session.MaterialGrades, out grade, out hash);
		if (reason != null) return reason;
		if (grade < Grade.Common || grade > Grade.Legendary || !vision.RecipeAgrees(scene, grade))
			return "配方与允许的材料品质不一致";
		return null;
	}

	private static readonly bool[] AccessoryInputs = { true, true, true };

	private string AccessoryGuard(Scene scene, Point cube, out Grade grade, out ulong hash)
	{
		grade = Grade.Unknown;
		hash = 0;
		if (!session.AccessoryEnabled || !CubePreparation.AccessoryReady(this, scene, cube))
			return "未确认饰品类别和仅背包来源";
		string reason = vision.CheckIngredients(scene, AccessoryInputs, out grade, out hash);
		if (reason != null) return reason.Replace("材料", "饰品");
		if (corrosionRules.BlocksCraft(grade, true)) return "该品质的饰品优先腐蚀";
		if (grade < Grade.Common || grade >= Grade.Legendary || !vision.RecipeAgrees(scene, grade))
			return "饰品配方未确认或已达到传奇";
		return null;
	}

	private bool SpecialReady(Scene scene, Point cube, bool accessory)
	{
		return accessory ? CubePreparation.AccessoryReady(this, scene, cube) :
			CubePreparation.MaterialReady(this, scene, cube);
	}

	private bool CheckItemTypes(Scene filled, Point cube, Grade grade, ulong[] hashes, bool accessory)
	{
		string category = accessory ? "饰品" : "材料";
		// Stacks create identical slots. Read each distinct image once per batch,
		// and check the entire grid again after closing all tooltips.
		var verified = new HashSet<ulong>();
		for (int i = 0; i < hashes.Length; i++)
		{
			token.ThrowIfCancellationRequested();
			Rectangle slot = Scene.Material(cube, i);
			hashes[i] = filled.Frame.Hash(slot);
			if (!verified.Add(hashes[i])) continue;
			string text;
			try { text = HoverTextCore(slot, false, accessory ? 5 : 4); }
			catch (InvalidOperationException ex)
			{
				if (!ex.Message.StartsWith("未能读清") && !ex.Message.StartsWith("OCR 超时")) throw;
				Say(category + "槽 " + (i + 1) + " 的物品提示未能读清。");
				return false;
			}
			finally { Park(); }
			Grade observed = Recognition.TooltipGrade(text);
			bool typeMatches = accessory ? EquipmentRules.IsAccessory(text.Split('\n')[0]) : Recognition.IsMaterial(text);
			if (!typeMatches || (observed != Grade.Unknown && observed != grade) ||
				((accessory || grade == Grade.Legendary) && observed != grade))
			{
				Say(category + "槽 " + (i + 1) + " 的品质提示为" + Recognition.GradeName(observed) +
					"，配方为" + Recognition.GradeName(grade) + "。");
				return false;
			}
		}
		return true;
	}

	private bool SameSpecialRecipe(Scene scene, Point cube, CraftAttempt batch)
	{
		Grade grade;
		ulong hash;
		string reason = batch.Kind == CraftAttempt.Category.Accessory ?
			AccessoryGuard(scene, cube, out grade, out hash) : MaterialGuard(scene, cube, out grade, out hash);
		return reason == null && grade == batch.Grade && hash == batch.MaterialsHash;
	}

	private bool FillMaterialBatch(Point cube) { return FillSpecialBatch(cube, false); }

	private bool FillAccessoryBatch(Point cube) { return FillSpecialBatch(cube, true); }

	// This runs only after rejection. A display hint must never approve a recipe.
	private static string ExplainSkippedBatch(Scene scene, Point cube, string category, string reason)
	{
		if (scene.Cube != cube) return reason;
		if (reason == "材料不足 9 件" || reason == "饰品不足 9 件")
		{
			int count = Enumerable.Range(0, 9).Count(i => !Recognition.EmptyMaterial(scene.Frame, Scene.Material(cube, i)));
			if (count < 9) return category + "已填 " + count + "/9，还差 " + (9 - count) + " 件";
		}
		if (category == "材料" && reason == "未能确认高品质材料对应的具体源配方")
		{
			// Native “相同等级 [不朽] 概率” row, excluding the changing percentage.
			if (scene.Frame.Hash(new Rectangle(cube.X + 80, cube.Y + 378, 105, 16)) == 16016078549118999802UL)
				return "配方为不朽级，按设置保留";
			return "未读清高品质配方，保留本批材料";
		}
		return reason;
	}

	private bool FillSpecialBatch(Point cube, bool accessory)
	{
		string name = accessory ? "饰品" : "材料";
		Click(new Point(cube.X + 95, cube.Y + 290), false, delegate
		{
			Scene fresh = See();
			if (fresh.Cube == cube && !Recognition.SingleBatch(fresh.Frame, cube))
				throw new RetryableOperationException(name + "自动填充前未确认单次合成模式，请检查魔方右下角开关。");
			if (!SpecialReady(fresh, cube, accessory) || !EmptyGrid(fresh, cube))
			{
				SaveCubeRejection(fresh);
				throw new RetryableOperationException(name + "自动填充前类别、来源或空格有变化，未点击。");
			}
			return true;
		}, beforeMove: false);
		Wait(450);
		Scene filled = See();
		Grade grade;
		ulong hash;
		string reason = accessory ? AccessoryGuard(filled, cube, out grade, out hash) :
			MaterialGuard(filled, cube, out grade, out hash);
		if (reason != null)
		{
			Say(name + "合成跳过：" + ExplainSkippedBatch(filled, cube, name, reason) + "，继续整理背包。");
			return false;
		}
		var hashes = new ulong[9];
		if (!CheckItemTypes(filled, cube, grade, hashes, accessory))
		{
			Say("未核实九格" + name + "身份或品质，取消本批" + name + "合成。");
			return false;
		}
		var batch = new CraftAttempt(grade, hash, hashes) {
			Kind = accessory ? CraftAttempt.Category.Accessory : CraftAttempt.Category.Material
		};
		if (!SameSpecialRecipe(See(), cube, batch))
			throw new RetryableOperationException(name + "合成前九格或配方发生变化，未提交。");
		Proof("最近" + name + "合成前");
		Click(new Point(cube.X + 229, cube.Y + 290), false,
			() => SameSpecialRecipe(See(), cube, batch), beforeMove: false, sending: delegate
			{
				batch.MarkSubmitted(DateTime.UtcNow);
				session.PendingCraft = batch;
			});
		Say("已提交" + name + "合成：" + Recognition.GradeName(grade) + " 9 件，等待结果。");
		ResolvePendingCraft();
		return true;
	}

	private void ResolveSpecialResult(CraftAttempt batch)
	{
		bool accessory = batch.Kind == CraftAttempt.Category.Accessory;
		string name = accessory ? "饰品" : "材料";
		ulong last = 0;
		var time = Stopwatch.StartNew();
		while (time.Elapsed < TimeSpan.FromSeconds(60))
		{
			token.ThrowIfCancellationRequested();
			Scene scene = See();
			if (!scene.Cube.HasValue) { OpenCube(); continue; }
			Point cube = scene.Cube.Value;
			if (!SpecialReady(scene, cube, accessory))
				throw new RetryableOperationException("等待核对上一批" + name + "合成的类别和来源，不重复提交。");
			if (batch.LastPickupUtc != DateTime.MinValue && EmptyGrid(scene, cube))
			{
				session.PendingCraft = null;
				int count = accessory ? ++session.AccessoryCrafted : ++session.MaterialCrafted;
				session.NeedsSort = true;
				session.Capacity.BeginScan();
				session.LastProgressUtc = DateTime.UtcNow;
				BoundedRecovery.ItemOperationConfirmed();
				Say("已确认" + name + "合成并取回产物，累计 " + count + " 次。");
				return;
			}
			Rectangle center = Scene.Material(cube, 4);
			bool single = !Recognition.EmptyMaterial(scene.Frame, center) && Enumerable.Range(0, 9)
				.All(i => i == 4 || Recognition.EmptyMaterial(scene.Frame, Scene.Material(cube, i)));
			ulong current = single ? scene.Frame.Hash(center) : 0;
			if (current != 0 && current == last && DateTime.UtcNow - batch.LastPickupUtc >= TimeSpan.FromSeconds(3))
			{
				Grade result = Recognition.Quality(scene.Frame, center);
				if (result == Grade.Higher || result == Grade.Unknown)
				{
					try { result = Recognition.TooltipGrade(HoverTextCore(center, false, accessory ? 5 : 4)); }
					finally { Park(); }
				}
				if (batch.MatchesResult(result, current, true))
				{
					Proof("最近" + name + "合成结果");
					Click(Center(center), true, delegate
					{
						Scene fresh = See();
						return SpecialReady(fresh, cube, accessory) && fresh.Frame.Hash(center) == current &&
							Enumerable.Range(0, 9).All(i => i == 4 || Recognition.EmptyMaterial(fresh.Frame, Scene.Material(cube, i)));
					}, sending: delegate { batch.LastPickupUtc = DateTime.UtcNow; });
				}
			}
			last = current;
			Wait(400);
		}
		throw new InvalidOperationException(name + "合成结果等待超时，已保留本批。按 F8 只核对结果，不重复提交。");
	}

	private void RestoreEquipmentMode()
	{
		if (session.PendingCraft != null || session.PendingCorrosion != null)
			throw new InvalidOperationException("合成仍有待核对操作，未切换魔方。");
		OpenCube();
		Scene scene = See();
		if (!scene.Cube.HasValue) throw new RetryableOperationException("合成后等待重新定位魔方。");
		if (!EmptyGrid(scene, scene.Cube.Value) || session.CubeReturnPending) ReturnCubeItems();
		CubePreparation.Configure(this);
		session.MaterialModePending = false;
		session.AccessoryModePending = false;
		session.UpdateWatch();
	}

	private bool SynthesizeMaterials() { return session.MaterialGrades.Any(x => x) && SynthesizeSpecial(false); }

	private bool SynthesizeAccessories() { return session.AccessoryEnabled && SynthesizeSpecial(true); }

	private bool SynthesizeSpecial(bool accessory)
	{
		if (session.PendingCraft != null || session.PendingCorrosion != null || session.CubeReturnPending ||
			session.SpecialModePending) return false;
		if (accessory) session.NextAccessoryCheckUtc = DateTime.UtcNow.AddMinutes(3);
		else session.NextMaterialCheckUtc = DateTime.UtcNow.AddMinutes(3);
		OpenCube();
		Scene scene = See();
		if (!scene.Cube.HasValue || !EmptyGrid(scene, scene.Cube.Value)) return false;
		if (!EnsureCubeMode(false)) return false;
		scene = See();
		if (!scene.Cube.HasValue || !EmptyGrid(scene, scene.Cube.Value)) return false;
		Point cube = scene.Cube.Value;
		if (!Recognition.SingleBatch(scene.Frame, cube))
		{
			Say("未确认单次合成模式，请检查魔方右下角开关，暂缓" + (accessory ? "饰品" : "材料") + "合成。");
			return false;
		}
		session.MaterialModePending = !accessory;
		session.AccessoryModePending = accessory;
		session.UpdateWatch();
		if (accessory)
		{
			Say("检查饰品合成，仅使用背包，保留传奇及以上。");
			if (!CubePreparation.AccessoryReady(this, scene, cube)) CubePreparation.Configure(this);
			CubePreparation.ConfigureAccessories(this);
		}
		else
		{
			Say("检查材料合成，来源为背包和所有仓库。");
			CubePreparation.ConfigureMaterials(this);
		}
		bool changed = false;
		for (int i = 0; i < 3; i++)
		{
			if (!(accessory ? FillAccessoryBatch(cube) : FillMaterialBatch(cube))) break;
			changed = true;
			if (collectChests && ChestLocator.Find(See().Frame, token) != null) break;
		}
		List<CorrosionItem> remainder = null;
		if (accessory && corrosionRules.Enabled && corrosionRules.Leftovers)
		{
			Scene remaining = See();
			Grade unused;
			ulong hash;
			if (AccessoryGuard(remaining, cube, out unused, out hash) == "饰品不足 9 件")
				remainder = ReadRemainder(remaining, cube, true);
		}
		RestoreEquipmentMode();
		CorrodeReturned(remainder);
		if (changed)
		{
			if (accessory) session.NextAccessoryCheckUtc = DateTime.UtcNow.AddSeconds(45);
			else session.NextMaterialCheckUtc = DateTime.UtcNow.AddSeconds(45);
		}
		Say((accessory ? "饰品" : "材料") + "检查完成，已恢复装备合成和仅背包来源。");
		return changed;
	}
}
