using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

internal static class WarmBedRunReport
{
    // WarmBed v0.9.24 RunStore writes the whole serialized report with File.WriteAllText.
    // Excluding writers lets a polling caller retry a sharing violation after close.
    internal static HeroDpsReport Load(string path)
    {
        using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read)) {
            if (input.Length == 0 || input.Length > 16 * 1024 * 1024)
                throw new InvalidDataException("WarmBed 战报为空或超过 16 MB。");
            input.Seek(-1, SeekOrigin.End);
            if (input.ReadByte() != '\n')
                throw new InvalidDataException("WarmBed 战报末行不完整。");
            input.Position = 0;
            using (var reader = new StreamReader(input, new UTF8Encoding(false, true), false)) {
                try { return Parse(reader); }
                catch (DecoderFallbackException e) { throw new InvalidDataException("WarmBed 战报编码损坏。", e); }
            }
        }
    }

    private static HeroDpsReport Parse(System.IO.TextReader reader)
    {
        var damage = new Dictionary<int, double>();
        var seenHeroes = new HashSet<int>();
        double? duration = null;
        bool startedParty = false, sawAmount = false, sawVersion = false;
        int hero = 0;
        string line;
        bool firstLine = true;
        while ((line = reader.ReadLine()) != null) {
            if (firstLine) { line = line.TrimStart('\uFEFF'); firstLine = false; }
            if (line.Length == 0) continue;
            int separator = line.IndexOf('=');
            if (separator <= 0) throw new InvalidDataException("WarmBed 战报包含不完整的字段。");
            string field = line.Substring(0, separator);
            string value = line.Substring(separator + 1);
            switch (field) {
                case "version":
                    if (sawVersion || startedParty || (value != "1" && value != "2"))
                        throw new InvalidDataException("WarmBed 战报格式版本重复或不受支持。");
                    sawVersion = true;
                    break;
                case "duration":
                    if (duration.HasValue || startedParty)
                        throw new InvalidDataException("WarmBed 战报中的整场时长重复或位置错误。");
                    duration = Number(value);
                    break;
                case "char":
                    startedParty = true;
                    sawAmount = false;
                    int tab = value.IndexOf('\t');
                    string identity = tab < 0 ? value : value.Substring(0, tab);
                    hero = HeroKey(identity);
                    if (hero != 0 && !seenHeroes.Add(hero))
                        throw new InvalidDataException("WarmBed 战报重复列出了同一英雄。");
                    break;
                case "cdmg":
                    if (!startedParty || sawAmount)
                        throw new InvalidDataException("WarmBed 战报的个人伤害缺少角色或重复出现。");
                    sawAmount = true;
                    double amount = Number(value);
                    if (hero > 0 && amount > 0) damage.Add(hero, amount);
                    break;
            }
        }
        if (!duration.HasValue || duration.Value <= 0 || damage.Count == 0)
            throw new InvalidDataException("WarmBed 战报缺少整场时长或可归属的英雄伤害。");
        return new HeroDpsReport(duration.Value, damage, "WarmBed 结算 · 已归属伤害 / 整场时长");
    }

    private static int HeroKey(string identity)
    {
        if (identity.StartsWith("Hero_", StringComparison.Ordinal)) identity = identity.Substring(5);
        int key;
        if (!int.TryParse(identity, NumberStyles.None, CultureInfo.InvariantCulture, out key)) return 0;
        return key >= 101 && key <= 601 && key % 100 == 1 ? key : 0;
    }

    private static double Number(string value)
    {
        double number;
        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
            || !(number >= 0) || double.IsInfinity(number))
            throw new InvalidDataException("WarmBed 战报包含无效的伤害或时长。");
        return number;
    }
}
