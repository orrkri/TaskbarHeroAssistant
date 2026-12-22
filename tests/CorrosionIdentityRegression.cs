using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;

internal static class CorrosionIdentityRegression
{
    static MethodInfo identify;
    static int count;

    static void Check(string text, int grade = -1, int kind = -1)
    {
        object[] args = { text, null, null };
        bool actual = (bool)identify.Invoke(null, args);
        if (actual != (grade > 0) || Convert.ToInt32(args[1]) != grade || (int)args[2] != kind)
            throw new Exception("unexpected corrosion identity for " + text);
        count++;
    }

    static void Read(Assembly app, string root, string name, int source, string title, int grade, int kind)
    {
        string file = Path.Combine(root, name + ".png");
        if (!File.Exists(file)) { Console.WriteLine("SKIP local corrosion identity capture " + name); return; }
        var read = app.GetType("Recognition", true).GetMethod("ReadSelectedTooltipCore", BindingFlags.Static | BindingFlags.NonPublic);
        using (var image = new Bitmap(file))
        {
            string text = (string)read.Invoke(null,new object[] { image, CancellationToken.None, false, source });
            if (text.Split('\n')[0] != title) throw new Exception("wrong item selected for " + name);
            Check(text, grade, kind);
            try
            {
                read.Invoke(null,new object[] { image, CancellationToken.None, false, 3-source });
                throw new Exception("wrong corrosion source accepted for " + name);
            }
            catch (TargetInvocationException ex)
            {
                if (!(ex.InnerException is InvalidOperationException) || !ex.InnerException.Message.StartsWith("未能读清")) throw;
                count++;
            }
        }
    }

    static int Main(string[] args)
    {
        // Recognition loads its palette files at type initialization. No visual
        // evidence or private assets are needed in this isolated test folder.
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "assets");
        Directory.CreateDirectory(dir);
        foreach (string name in new[] { "green-palette.txt", "blue-palette.txt" })
            if (!File.Exists(Path.Combine(dir,name))) File.WriteAllText(Path.Combine(dir,name), "");
        var app = Assembly.LoadFrom(args[0]);
        identify = app.GetType("CorrosionPolicy", true).GetMethod("Identify", BindingFlags.Static | BindingFlags.NonPublic);
        string[] grades = { "普通级", "罕见级", "稀有级", "传奇级", "不朽级", "至宝级", "超凡级", "天界级", "神圣级", "宇宙级" };
        for (int i=0; i<grades.Length; i++)
        {
            Check("符文剑\n"+grades[i]+"\n攻击伤害\n每秒攻击", i+1, 0);
            Check("符文板甲\n"+grades[i], i+1, 1);
            Check("以太戒指\n"+grades[i], i+1, 2);
        }
        Check("小圆盾\n罕见级", 2, 0);
        Check("深渊腕甲\n传奇级", 4, 2);
        Check("铁制手套\n稀有级\n锁定");
        Check("铁制手套\n稀有级\n已锁");
        Check("符文剑\n普通级\nEQUIPPED");
        Check("符文剑\n普通级\n已穿戴");
        Check("符文剑\n普通级\n已装备");
        Check("符文剑\n普通级\n稀有级");
        Check("符文剑\n普通级\n符文板甲\n普通级");
        Check("符文剑\n普通级\n蝙蝠翼膜");
        Check("符文剑\n普通级\n锻造材料");
        Check("严寒圣物匣\n普通级");
        Check("未知之剑\n普通级\n攻击伤害\n每秒攻击");
        Check("符文剑\n无品级\n普通级");
        Check("普通级\n攻击伤害\n每秒攻击");
        Check("蝙蝠翼膜\n稀有级");
        Check(null);
        if (args.Length > 1 && Directory.Exists(args[1]))
        {
            Read(app,args[1],"synthesis/corrosion-dual-staff",1,"彗星法杖",1,0);
            Read(app,args[1],"synthesis/corrosion-dual-gloves",1,"符文手套",1,1);
            Read(app,args[1],"synthesis/corrosion-dual-runeplate",1,"符文板甲",1,1);
            Read(app,args[1],"synthesis/corrosion-cube-runesword",2,"符文剑",1,0);
            Read(app,args[1],"warehouse/v140-common",1,"次元铠甲",1,1);
            Read(app,args[1],"warehouse/v140-rare",1,"次元之剑",3,0);
            Read(app,args[1],"warehouse/v140-bracer-gold",1,"深渊腕甲",4,2);
            Read(app,args[1],"synthesis/v140-acc-slot0",2,"深渊护符",3,2);
            Read(app,args[1],"synthesis/v140-acc-slot6",2,"深渊腕甲",3,2);
        }
        Console.WriteLine(count + " corrosion identity checks passed");
        return 0;
    }
}
