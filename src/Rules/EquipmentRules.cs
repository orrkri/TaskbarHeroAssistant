using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

public static class EquipmentRules
{
    // TaskbarHero 1.3.2 ItemInfoData (ITEMTYPE=GEAR), joined to localized
    // titles from analytics-current.json by ItemKey. "Gear" covers both
    // weapon slots, helmets, body armor, gloves, and boots.
    private static readonly Dictionary<string, string> Catalog = LoadCatalog();

    private static Dictionary<string, string> LoadCatalog()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        using (var reader = new StreamReader(typeof(EquipmentRules).Assembly
            .GetManifestResourceStream("EquipmentCategory.tsv"), Encoding.UTF8))
        {
            string row;
            while ((row = reader.ReadLine()) != null)
            {
                string[] columns = row.Split('\t');
                result.Add(columns[0], columns[1]);
            }
        }
        return result;
    }

    public static bool IsKnownEquipment(string title)
    {
        return Catalog.ContainsKey(title);
    }

    public static bool IsAccessory(string title)
    {
        string category;
        return Catalog.TryGetValue(title, out category) && category == "Accessory";
    }

    public static bool IsWeaponOrArmor(string title)
    {
        string category;
        if (Catalog.TryGetValue(title, out category)) return category == "Gear";
        // Preserve the existing heuristic for titles absent from this snapshot.
        return Regex.IsMatch(title, "剑|斧|弓|杖|匕首|锤|头盔|兜帽|护甲|胸甲|战甲|长袍|手套|护手|靴|鞋")
            && !Regex.IsMatch(title, "项链|吊坠|戒指|耳环|手镯|宝石|灵魂|材料");
    }
}
