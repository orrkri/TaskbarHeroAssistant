using System;
using System.IO;
public static class RecognitionAssets
{
    public static Stream Open(string name)
    {
        string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", name);
        return File.Exists(path) ? File.OpenRead(path) : null;
    }
    public static string Missing()
    {
        string list = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets", "required-files.txt");
        if (!File.Exists(list)) return "识别素材尚未导入。请按 docs/ASSETS.md 导入本机素材后再开始。";
        int count = 0;
        foreach (string line in File.ReadAllLines(list))
        {
            string name = line.Trim();
            if (name.Length == 0 || name.StartsWith("#")) continue;
            count++;
            if (Path.GetFileName(name) != name || !File.Exists(Path.Combine(Path.GetDirectoryName(list), name)))
                return "缺少识别素材：" + name + "。请按 docs/ASSETS.md 重新导入。";
        }
        return count == 0 ? "识别素材清单为空，请重新导入。" : null;
    }
}
