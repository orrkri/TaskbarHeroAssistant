using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

internal static class CorrosionPolicy
{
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
