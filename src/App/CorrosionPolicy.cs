using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

internal static class CorrosionPolicy
{
	// The first two lines come from the selected item's title and grade.
	// Never accept a colour, an equipped comparison or the storage fallback.
	internal static bool Identify(string text, out Grade grade, out int kind)
	{
		grade = Grade.Unknown;
		kind = -1;
		if (string.IsNullOrWhiteSpace(text) || text.Length > 16000) return false;
		string[] lines = text.Replace("\r", "").Split('\n');
		if (lines.Length < 2) return false;
		string title = Recognition.Compact(lines[0]);
		string compact = Recognition.Compact(text);
		if (!EquipmentRules.IsKnownEquipment(title) || Recognition.IsMaterial(text) ||
			Regex.IsMatch(compact, "材料|灵魂石|已装备|已穿戴|穿戴中|装备中|已锁|锁定|鎖定|上锁|EQUIP|E[A-Z0-9]{0,8}PPED|LOCKED", RegexOptions.IgnoreCase))
			return false;
		for (int i = 2; i < lines.Length; i++)
		{
			string other = Recognition.Compact(lines[i]);
			if (other != title && (EquipmentRules.IsKnownEquipment(other) || MaterialRecognitionFix.IsKnownTitle(other))) return false;
		}
		Grade actual = Recognition.TooltipGrade(text);
		if (actual == Grade.Unknown || Recognition.Compact(lines[1]) != Recognition.GradeName(actual)) return false;
		// The catalog groups main and off hand (30–44) with armour (50–53).
		// Split only known titles. A new suffix must be reviewed explicitly.
		if (EquipmentRules.IsAccessory(title)) kind = 2;
		else if (!EquipmentRules.IsWeaponOrArmor(title)) return false;
		else if (Regex.IsMatch(title, "(头盔|甲|手套|靴子?)$")) kind = 1;
		else if (Regex.IsMatch(title, "(剑|刀|刃|斧|弓|弩|杖|盾牌?|箭|矢|法球|宝球|宝珠|魔法书|法典|魔典|典籍)$")) kind = 0;
		else return false;
		grade = actual;
		return true;
	}

	internal static bool ShouldInspect(Grade background, string knownText, ulong icon)
	{
		int cachedGrade;
		int material;
		int knownWhite;
		if (knownText != null)
		{
			cachedGrade = (int)Recognition.TooltipGrade(knownText);
			material = (Recognition.IsMaterial(knownText) ? 1 : 0);
			knownWhite = (IsWhiteEquipment(knownText) ? 1 : 0);
		}
		else
		{
			cachedGrade = -1;
			material = 0;
			knownWhite = 0;
		}
		return CorrosionCandidate.ShouldRead((int)background, icon, cachedGrade, (byte)material != 0, (byte)knownWhite != 0, DateTime.UtcNow);
	}

	internal static bool IsWhiteEquipment(string text)
	{
		string[] source = (text ?? "").Replace("\r", "").Split('\n').Take(4)
			.ToArray();
		if (source.Any((string s) => Regex.IsMatch(Recognition.Compact(s), "^(?:类型[:：]?)?(?:制作|制造|锻造|镶嵌|装饰|雕刻|刻印|铭刻|附魔|供奉|献祭)?材料$|^灵魂石$")))
		{
			return false;
		}
		if (Recognition.TooltipGrade(text) == Grade.Common && !Recognition.IsMaterial(text))
		{
			return Recognition.HasEquipmentStats(text);
		}
		return false;
	}

	internal static bool HasPositivePreview(string text)
	{
		Match match = Regex.Match(Recognition.Compact(text), "腐蚀发动时获得污染度[:：]([0-9]+(?:\\.[0-9]+)?)");
		double result;
		if (match.Success && double.TryParse(match.Groups[1].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out result))
		{
			return result > 0.0;
		}
		return false;
	}
}
