using System;
using System.Text.RegularExpressions;

public static class MaterialRecognitionFix
{
    private static string Compact(string value)
    {
        return Regex.Replace(value ?? "", @"\s+", "").Replace("級","级").Replace("傳","传").Replace("見","见").Replace("製","制").Replace("飾","饰").Replace("靈","灵").Replace("鑲","镶");
    }
    private static string TrimIcon(string value)
    {
        // OCR reads the category icon as punctuation, a digit, or one of these glyphs.
        return Regex.Replace(value, @"^[\p{P}\p{S}\d令蚯蒜]{0,6}", "");
    }
    public static bool IsKnownTitle(string title)
    {
        return MaterialCatalog.Names.Contains(title);
    }
    public static bool IsMaterial(string text)
    {
        if(String.IsNullOrWhiteSpace(text)||text.Length>16000)return false;
        string[] lines=text.Replace("\r","").Split(new char[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
        if(lines.Length==0)return false;
        string title=TrimIcon(Compact(lines[0]));
        title=Regex.Replace(title,@"(?:普通|罕见|稀有|传奇|不朽|至宝|超凡|天界|神圣|宇宙)级$","");
        // Exact title match only, never substring/fuzzy matching against equipment names.
        if(IsKnownTitle(title))return true;
        if(EquipmentRules.IsKnownEquipment(title))return false;
        string preceding="";
        for(int i=0;i<Math.Min(6,lines.Length);i++)
        {
            string line=TrimIcon(Compact(lines[i]));
            if(Regex.IsMatch(preceding,"固有属性|装备等级|需要等级|需求等级"))return false;
            if(Regex.IsMatch(line,@"^(?:类型[:：]?)?(?:制作|制造|锻造|镶嵌|装饰|雕刻|刻印|铭刻|铭文|附魔|供奉|献祭)?材料$"))return true;
            if(Regex.IsMatch(line,@"^(?:类型[:：]?)?灵魂石$"))return true;
            preceding+=line;
        }
        return false;
    }
}
